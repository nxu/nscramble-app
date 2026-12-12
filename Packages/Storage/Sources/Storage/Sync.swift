import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif
import GRDB
import StatsKit

// Sync protocol (implemented by the sync server):
//
//   POST {baseURL}/sync
//   Authorization: Bearer <API key>
//   { "since": <rev>, "changes": [SyncSolve] }
//   -> 200 { "rev": <rev>, "more": <bool>, "changes": [SyncSolve] }   401 on a bad key, 4xx { "error" } otherwise
//
// The server stores each pushed solve unless it already has one with the same id and an equal or newer
// `updated_at` (last write wins), giving every stored change the next value of a server-wide revision
// counter. It then returns the solves with a revision above `since`, in revision order, at most one page;
// `rev` is the revision of the last one returned (or `since` if none) and `more` says whether to ask again.
// The client saves `rev` and sends it as `since` next time, so clock differences between devices don't matter.

/// A solve as sent to and received from the sync server: snake_case, epoch milliseconds.
public struct SyncSolve: Codable, Equatable, Sendable {
    public var id: String
    public var created_at: Int64
    public var date: String
    public var time_ms: Int
    public var scramble: String
    public var penalty: Int
    public var updated_at: Int64
    public var deleted_at: Int64?

    init(_ solve: Solve) {
        id = solve.id.databaseString
        created_at = solve.createdAt.milliseconds
        date = solve.date
        time_ms = solve.timeMs
        scramble = solve.scramble
        penalty = solve.penalty.rawValue
        updated_at = solve.updatedAt.milliseconds
        deleted_at = solve.deletedAt?.milliseconds
    }

    private enum CodingKeys: String, CodingKey {
        case id, created_at, date, time_ms, scramble, penalty, updated_at, deleted_at
    }

    /// Always writes `deleted_at`, as `null` when not deleted (synthesized Codable would omit it).
    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(id, forKey: .id)
        try c.encode(created_at, forKey: .created_at)
        try c.encode(date, forKey: .date)
        try c.encode(time_ms, forKey: .time_ms)
        try c.encode(scramble, forKey: .scramble)
        try c.encode(penalty, forKey: .penalty)
        try c.encode(updated_at, forKey: .updated_at)
        try c.encode(deleted_at, forKey: .deleted_at)
    }
}

public struct SyncRequest: Codable, Sendable {
    public var since: Int64
    public var changes: [SyncSolve]
}

public struct SyncResponse: Codable, Sendable {
    public var rev: Int64
    public var more: Bool
    public var changes: [SyncSolve]
}

/// Sends one sync round trip. `HTTPSyncTransport` talks to the sync server; tests can fake it.
public protocol SyncTransport: Sendable {
    func send(_ request: SyncRequest) async throws -> SyncResponse
}

public enum SyncError: LocalizedError, Equatable {
    case unauthorized
    case server(status: Int, message: String?)
    case invalidResponse

    public var errorDescription: String? {
        switch self {
        case .unauthorized: "The API key was rejected."
        case .server(let status, let message): "Server error \(status)\(message.map { ": \($0)" } ?? "")."
        case .invalidResponse: "Unexpected response from the server."
        }
    }
}

public struct HTTPSyncTransport: SyncTransport {
    public let baseURL: URL
    public let apiKey: String
    public let session: URLSession

    public init(baseURL: URL, apiKey: String, session: URLSession = .shared) {
        self.baseURL = baseURL
        self.apiKey = apiKey
        self.session = session
    }

    /// The server's identity for `AppDatabase.sync(using:serverID:)`: the base URL without a trailing
    /// slash and with a lowercase scheme and host, so trivially different spellings count as one server.
    public var serverID: String {
        var string = baseURL.absoluteString
        if var components = URLComponents(url: baseURL, resolvingAgainstBaseURL: false) {
            components.scheme = components.scheme?.lowercased()
            components.host = components.host?.lowercased()
            string = components.string ?? string
        }
        return string.hasSuffix("/") ? String(string.dropLast()) : string
    }

    public func send(_ request: SyncRequest) async throws -> SyncResponse {
        var urlRequest = URLRequest(url: baseURL.appending(path: "sync"))
        urlRequest.httpMethod = "POST"
        urlRequest.setValue("Bearer \(apiKey)", forHTTPHeaderField: "Authorization")
        urlRequest.setValue("application/json", forHTTPHeaderField: "Content-Type")
        urlRequest.httpBody = try JSONEncoder().encode(request)
        urlRequest.timeoutInterval = 30

        let (data, response) = try await session.data(for: urlRequest)
        guard let http = response as? HTTPURLResponse else { throw SyncError.invalidResponse }
        switch http.statusCode {
        case 200:
            do {
                return try JSONDecoder().decode(SyncResponse.self, from: data)
            } catch {
                throw SyncError.invalidResponse
            }
        case 401:
            throw SyncError.unauthorized
        default:
            let message = (try? JSONDecoder().decode([String: String].self, from: data))?["error"]
            throw SyncError.server(status: http.statusCode, message: message)
        }
    }
}

public struct SyncResult: Equatable, Sendable {
    /// Local changes accepted by the server.
    public var pushed: Int
    /// Solves added or updated locally from the server.
    public var pulled: Int
}

extension AppDatabase {
    /// Pushes local changes and pulls remote ones until both sides are up to date.
    /// Conflicts resolve by last write wins (`updated_at`), on the server and locally.
    ///
    /// `serverID` identifies the server (e.g. its URL). Sync state belongs to one server: syncing with a
    /// different one starts over, pushing every solve and pulling from the beginning.
    @discardableResult
    public func sync(using transport: some SyncTransport, serverID: String, batchSize: Int = 500) async throws -> SyncResult {
        try await writer.write { try Self.switchServer(to: serverID, $0) }
        var result = SyncResult(pushed: 0, pulled: 0)
        while true {
            let (pending, since) = try await writer.read { db in
                (try Self.pendingSyncSolves(db, limit: batchSize), try Self.syncCursor(db))
            }
            let response = try await transport.send(SyncRequest(since: since, changes: pending))
            result.pulled += try await writer.write { db in
                try Self.apply(response, pushed: pending, db)
            }
            result.pushed += pending.count
            if pending.count < batchSize && !response.more {
                return result
            }
        }
    }

    /// Resets the sync state if it belongs to a different server (or none yet).
    static func switchServer(to serverID: String, _ db: Database) throws {
        let current = try String.fetchOne(db, sql: "SELECT value FROM sync_state WHERE key = 'server'")
        guard current != serverID else { return }
        try db.execute(sql: "UPDATE solves SET needs_push = 1")
        try db.execute(sql: "DELETE FROM sync_state")
        try db.execute(sql: "INSERT INTO sync_state (key, value) VALUES ('server', ?)", arguments: [serverID])
    }

    static func pendingSyncSolves(_ db: Database, limit: Int) throws -> [SyncSolve] {
        // No ORDER BY: push order doesn't matter, and sorting every pending solve per batch is quadratic
        // when there are many (e.g. the first sync with a new server).
        try Solve.fetchAll(db, sql: "SELECT * FROM solves WHERE needs_push = 1 LIMIT ?", arguments: [limit])
            .map(SyncSolve.init)
    }

    static func syncCursor(_ db: Database) throws -> Int64 {
        try String.fetchOne(db, sql: "SELECT value FROM sync_state WHERE key = 'cursor'").flatMap { Int64($0) } ?? 0
    }

    /// Returns the number of solves changed locally.
    static func apply(_ response: SyncResponse, pushed: [SyncSolve], _ db: Database) throws -> Int {
        // Accepted pushes are clean, unless edited again while the request was in flight.
        let markPushed = try db.cachedStatement(sql: "UPDATE solves SET needs_push = 0 WHERE id = ? AND updated_at = ?")
        for solve in pushed {
            try markPushed.execute(arguments: [solve.id, solve.updated_at])
        }

        // Insert new solves; replace ours only with a newer edit (so our own pushes coming back are no-ops).
        let upsert = try db.cachedStatement(sql: """
            INSERT INTO solves (id, created_at, date, time_ms, scramble, penalty, updated_at, deleted_at, needs_push)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0)
            ON CONFLICT (id) DO UPDATE SET
                created_at = excluded.created_at, date = excluded.date, time_ms = excluded.time_ms,
                scramble = excluded.scramble, penalty = excluded.penalty, updated_at = excluded.updated_at,
                deleted_at = excluded.deleted_at, needs_push = 0
            WHERE excluded.updated_at > solves.updated_at
            """)
        var changed = 0
        for remote in response.changes {
            // Skip anything this app can't store.
            guard let id = UUID(uuidString: remote.id), Penalty(rawValue: remote.penalty) != nil else { continue }
            try upsert.execute(arguments: [
                id.databaseString, remote.created_at, remote.date, remote.time_ms, remote.scramble,
                remote.penalty, remote.updated_at, remote.deleted_at,
            ])
            changed += db.changesCount
        }

        try db.execute(
            sql: """
                INSERT INTO sync_state (key, value) VALUES ('cursor', ?)
                ON CONFLICT (key) DO UPDATE SET value = excluded.value
                """,
            arguments: [String(response.rev)])
        return changed
    }
}
