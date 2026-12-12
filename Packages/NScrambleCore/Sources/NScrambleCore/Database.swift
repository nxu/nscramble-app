import Foundation
import StatsKit
import Storage

struct SolveResponse: Codable, Equatable {
    /// Lowercase UUID.
    let id: String
    /// When the solve finished, in milliseconds since 1970.
    let createdAt: Int64
    /// Local calendar day, `YYYY-MM-DD`.
    let date: String
    /// Raw time, without the +2 penalty.
    let timeMs: Int
    let scramble: String
    let penalty: Int
    let deleted: Bool
    /// `12.34`, `14.34+` (penalty included) or `DNF`.
    let text: String
    /// The time with any +2 included but unmarked (`14.34`), for layouts that show the penalty separately.
    let timeText: String

    init(_ solve: Solve) {
        id = solve.id.uuidString.lowercased()
        createdAt = Int64((solve.createdAt.timeIntervalSince1970 * 1000).rounded())
        date = solve.date
        timeMs = solve.timeMs
        scramble = solve.scramble
        penalty = solve.penalty.rawValue
        deleted = solve.isDeleted
        text = solve.result.formatted
        timeText = TimeFormat.string(ms: solve.timeMs + (solve.penalty == .plusTwo ? 2000 : 0))
    }
}

struct StatResponse: Codable, Equatable {
    /// `time`, `dnf` or `none` (not enough solves).
    let kind: String
    let ms: Int?
    /// `12.34`, `DNF` or `–`.
    let text: String

    init(_ stat: Stat) {
        switch stat {
        case .time(let ms): (kind, self.ms) = ("time", ms)
        case .dnf: (kind, ms) = ("dnf", nil)
        case .none: (kind, ms) = ("none", nil)
        }
        text = stat.formatted
    }
}

struct StatsResponse: Codable, Equatable {
    let today: StatResponse
    let last7Days: StatResponse
    let last30Days: StatResponse
    let ao5: StatResponse
    let ao12: StatResponse
    let ao100: StatResponse
}

private func database(_ handle: Int64) throws -> AppDatabase {
    try Handles.shared.get(handle, as: AppDatabase.self)
}

private func solveID(_ pointer: UnsafePointer<CChar>?) throws -> UUID {
    guard let id = UUID(uuidString: try string(pointer, "solve id")) else {
        throw CoreError.invalidArgument("Invalid solve id.")
    }
    return id
}

private func penalty(_ value: Int32) throws -> Penalty {
    guard let penalty = Penalty(rawValue: Int(value)) else {
        throw CoreError.invalidArgument("Invalid penalty \(value).")
    }
    return penalty
}

/// Opens (creating if needed) the database at `path`: `{"handle": 1}`.
@_cdecl("ns_db_open")
public func ns_db_open(_ path: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond {
        let database = try AppDatabase.open(at: URL(fileURLWithPath: try string(path, "path")))
        return HandleResponse(handle: Handles.shared.insert(database))
    }
}

/// A database that lives only as long as its handle (for tests): `{"handle": 1}`.
@_cdecl("ns_db_open_in_memory")
public func ns_db_open_in_memory() -> UnsafeMutablePointer<CChar>? {
    respond { HandleResponse(handle: Handles.shared.insert(try AppDatabase.inMemory())) }
}

/// Records a solve finished now: the new solve.
@_cdecl("ns_add_solve")
public func ns_add_solve(
    _ db: Int64, _ timeMs: Int64, _ scramble: UnsafePointer<CChar>?, _ penaltyValue: Int32
) -> UnsafeMutablePointer<CChar>? {
    respond {
        guard timeMs >= 0, let timeMs = Int(exactly: timeMs) else {
            throw CoreError.invalidArgument("Invalid time \(timeMs).")
        }
        let solve = try database(db).addSolve(
            timeMs: timeMs, scramble: try string(scramble, "scramble"), penalty: try penalty(penaltyValue))
        return SolveResponse(solve)
    }
}

/// Sets a solve's penalty: the updated solve, or null if there is no such solve.
@_cdecl("ns_set_penalty")
public func ns_set_penalty(_ db: Int64, _ id: UnsafePointer<CChar>?, _ penaltyValue: Int32) -> UnsafeMutablePointer<CChar>? {
    respond {
        try database(db).setPenalty(try penalty(penaltyValue), forSolve: try solveID(id)).map(SolveResponse.init)
    }
}

/// Clears a solve's penalty and restores it if deleted: the updated solve, or null.
@_cdecl("ns_mark_ok")
public func ns_mark_ok(_ db: Int64, _ id: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond { try database(db).markOK(try solveID(id)).map(SolveResponse.init) }
}

/// Soft-deletes a solve (ns_mark_ok restores it): the updated solve, or null.
@_cdecl("ns_delete_solve")
public func ns_delete_solve(_ db: Int64, _ id: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond { try database(db).deleteSolve(try solveID(id)).map(SolveResponse.init) }
}

/// One solve, deleted or not, or null.
@_cdecl("ns_solve")
public func ns_solve(_ db: Int64, _ id: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond { try database(db).solve(id: try solveID(id)).map(SolveResponse.init) }
}

/// Non-deleted solves of a local calendar day (`YYYY-MM-DD`; nil for today), newest first.
@_cdecl("ns_solves_on_day")
public func ns_solves_on_day(_ db: Int64, _ day: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    respond {
        let day = optionalString(day) ?? Solve.day(of: Date())
        return try database(db).solves(onDay: day).map(SolveResponse.init)
    }
}

/// Averages for the stats panel: today, last 7 and 30 days, ao5, ao12, ao100.
@_cdecl("ns_stats_summary")
public func ns_stats_summary(_ db: Int64) -> UnsafeMutablePointer<CChar>? {
    respond {
        let summary = try database(db).statsSummary()
        return StatsResponse(
            today: StatResponse(summary.today), last7Days: StatResponse(summary.last7Days),
            last30Days: StatResponse(summary.last30Days), ao5: StatResponse(summary.ao5),
            ao12: StatResponse(summary.ao12), ao100: StatResponse(summary.ao100))
    }
}
