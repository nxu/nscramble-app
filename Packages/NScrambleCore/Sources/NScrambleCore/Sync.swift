import Dispatch
import Foundation
import Storage

struct SyncResponseBody: Codable, Equatable {
    /// Local changes accepted by the server.
    let pushed: Int
    /// Solves added or updated locally from the server.
    let pulled: Int
}

/// The sync server URL as entered in settings, if acceptable: https, or http for localhost only.
/// (Same rule as `AppModel.validSyncURL` in the Apple app.)
func validSyncURL(_ string: String) -> URL? {
    guard let url = URL(string: string), let host = url.host(), !host.isEmpty else { return nil }
    switch url.scheme {
    case "https": return url
    case "http" where host == "localhost" || host == "127.0.0.1": return url
    default: return nil
    }
}

private let invalidURLMessage = "Enter an https:// URL (http:// only for localhost)."

/// Checks a sync server URL from the settings form: the trimmed URL, or an error to show.
@_cdecl("ns_validate_sync_url")
public func ns_validate_sync_url(_ url: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond {
        let url = try string(url, "url").trimmingCharacters(in: .whitespacesAndNewlines)
        guard validSyncURL(url) != nil else { throw CoreError.invalidArgument(invalidURLMessage) }
        return url
    }
}

/// Pushes local changes to the sync server at `url` and pulls remote ones: `{"pushed": 3, "pulled": 5}`.
/// Blocks until done (up to the network timeout); call it off the UI thread.
@_cdecl("ns_sync")
public func ns_sync(_ db: Int64, _ url: UnsafePointer<CChar>?, _ apiKey: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond {
        let database = try Handles.shared.get(db, as: AppDatabase.self)
        guard let baseURL = validSyncURL(try string(url, "url")) else {
            throw CoreError.invalidArgument(invalidURLMessage)
        }
        let transport = HTTPSyncTransport(baseURL: baseURL, apiKey: try string(apiKey, "API key"))
        let result = try blocking { try await database.sync(using: transport, serverID: transport.serverID) }
        return SyncResponseBody(pushed: result.pushed, pulled: result.pulled)
    }
}

private final class ResultBox<Value>: @unchecked Sendable {
    // Written once by the task, read after the semaphore says it's done.
    var result: Result<Value, any Error>?
}

/// Runs async work to completion from a synchronous C call. Never call it from a Swift concurrency thread.
private func blocking<Value: Sendable>(_ operation: @escaping @Sendable () async throws -> Value) throws -> Value {
    let box = ResultBox<Value>()
    let done = DispatchSemaphore(value: 0)
    Task.detached {
        do {
            box.result = .success(try await operation())
        } catch {
            box.result = .failure(error)
        }
        done.signal()
    }
    done.wait()
    return try box.result!.get()
}
