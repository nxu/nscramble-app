import Foundation
@testable import NScrambleCore
import Testing

/// A decoded response: exactly one of `ok` and `error` is set (`ok` is also nil for `"ok": null`).
struct Response<Value: Decodable>: Decodable {
    let ok: Value?
    let error: String?
}

func call<Value: Decodable>(_ type: Value.Type, _ function: () -> UnsafeMutablePointer<CChar>?) throws -> Response<Value> {
    let pointer = try #require(function())
    defer { ns_free(pointer) }
    return try JSONDecoder().decode(Response<Value>.self, from: Data(String(cString: pointer).utf8))
}

func ok<Value: Decodable>(_ type: Value.Type, _ function: () -> UnsafeMutablePointer<CChar>?) throws -> Value {
    let response = try call(type, function)
    #expect(response.error == nil)
    return try #require(response.ok)
}

func error(_ function: () -> UnsafeMutablePointer<CChar>?) throws -> String? {
    try call(Bool.self, function).error
}

func inMemoryDatabase() throws -> Int64 {
    try ok(HandleResponse.self) { ns_db_open_in_memory() }.handle
}

extension HandleResponse: Decodable {
    enum CodingKeys: CodingKey { case handle }

    public init(from decoder: any Decoder) throws {
        self.init(handle: try decoder.container(keyedBy: CodingKeys.self).decode(Int64.self, forKey: .handle))
    }
}

@Suite struct GeneralTests {
    @Test func randomScramble() throws {
        let response = try ok(ScrambleResponse.self) { ns_random_scramble() }
        #expect((1...21).contains(response.moves.count))
        #expect(response.scramble == response.moves.joined(separator: " "))
    }

    @Test func freeAcceptsNil() {
        ns_free(nil)
    }

    @Test func closeTwiceIsAnError() throws {
        let db = try inMemoryDatabase()
        #expect(try ok(Bool.self) { ns_close(db) })
        #expect(try error { ns_close(db) } == "Invalid handle.")
    }
}

@Suite struct DatabaseTests {
    @Test func solveLifecycle() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }

        let added = try ok(SolveResponse.self) { "R U F".withCString { ns_add_solve(db, 12345, $0, 0) } }
        #expect(added.timeMs == 12345)
        #expect(added.scramble == "R U F")
        #expect(added.text == "12.34")
        #expect(added.penalty == 0 && !added.deleted)

        let plusTwo = try ok(SolveResponse.self) { added.id.withCString { ns_set_penalty(db, $0, 1) } }
        #expect(plusTwo.penalty == 1 && plusTwo.text == "14.34+" && plusTwo.timeText == "14.34")

        let deleted = try ok(SolveResponse.self) { added.id.withCString { ns_delete_solve(db, $0) } }
        #expect(deleted.deleted)
        #expect(try ok([SolveResponse].self) { ns_solves_on_day(db, nil) }.isEmpty)

        let restored = try ok(SolveResponse.self) { added.id.withCString { ns_mark_ok(db, $0) } }
        #expect(!restored.deleted && restored.penalty == 0)
        #expect(try ok([SolveResponse].self) { ns_solves_on_day(db, nil) } == [restored])
        #expect(try ok([SolveResponse].self) { added.date.withCString { ns_solves_on_day(db, $0) } } == [restored])
        #expect(try ok(SolveResponse.self) { added.id.withCString { ns_solve(db, $0) } } == restored)
    }

    @Test func stats() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }

        let empty = try ok(StatsResponse.self) { ns_stats_summary(db) }
        #expect(empty.ao5.kind == "none" && empty.ao5.text == "–")

        for timeMs in [10000, 11000, 12000, 13000, 14000] {
            _ = try ok(SolveResponse.self) { "R".withCString { ns_add_solve(db, Int64(timeMs), $0, 0) } }
        }
        let stats = try ok(StatsResponse.self) { ns_stats_summary(db) }
        #expect(stats.ao5 == StatResponse(.time(ms: 12000)))
        #expect(stats.ao5.text == "12.00")
        #expect(stats.today.kind == "time")
        #expect(stats.ao12.kind == "none")

        _ = try ok(SolveResponse.self) { "R".withCString { ns_add_solve(db, 9000, $0, 2) } }
        _ = try ok(SolveResponse.self) { "R".withCString { ns_add_solve(db, 9000, $0, 2) } }
        #expect(try ok(StatsResponse.self) { ns_stats_summary(db) }.ao5 == StatResponse(.dnf))
    }

    @Test func missingSolveIsNull() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }
        let id = UUID().uuidString
        let response = try call(SolveResponse.self) { id.withCString { ns_mark_ok(db, $0) } }
        #expect(response.ok == nil && response.error == nil)
    }

    @Test func invalidArguments() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }
        #expect(try error { "nope".withCString { ns_solve(db, $0) } } == "Invalid solve id.")
        #expect(try error { "R".withCString { ns_add_solve(db, 1000, $0, 7) } } == "Invalid penalty 7.")
        #expect(try error { "R".withCString { ns_add_solve(db, -1, $0, 0) } } == "Invalid time -1.")
        #expect(try error { ns_add_solve(db, 1000, nil, 0) } == "Missing scramble.")
        #expect(try error { ns_stats_summary(db + 1000) } == "Invalid handle.")
    }

    @Test func fileDatabaseKeepsSolves() throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "NScrambleCoreTests-\(UUID())")
        defer { try? FileManager.default.removeItem(at: directory) }
        // A native path (backslashes on Windows), as the app passes it.
        let path = directory.appending(path: "sub/nscramble.sqlite").withUnsafeFileSystemRepresentation { String(cString: $0!) }

        let first = try ok(HandleResponse.self) { path.withCString { ns_db_open($0) } }.handle
        let added = try ok(SolveResponse.self) { "R2".withCString { ns_add_solve(first, 9870, $0, 0) } }
        _ = try ok(Bool.self) { ns_close(first) }

        let second = try ok(HandleResponse.self) { path.withCString { ns_db_open($0) } }.handle
        defer { _ = try? ok(Bool.self) { ns_close(second) } }
        #expect(try ok(SolveResponse.self) { added.id.withCString { ns_solve(second, $0) } } == added)
    }
}

@Suite struct SyncTests {
    @Test func validateURL() throws {
        #expect(try ok(String.self) { " https://sync.example.com ".withCString { ns_validate_sync_url($0) } } == "https://sync.example.com")
        #expect(try ok(String.self) { "http://localhost:8788".withCString { ns_validate_sync_url($0) } } == "http://localhost:8788")
        #expect(try error { "http://example.com".withCString { ns_validate_sync_url($0) } } != nil)
        #expect(try error { "nonsense".withCString { ns_validate_sync_url($0) } } != nil)
    }

    @Test func syncRejectsBadURL() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }
        let message = try error { "ftp://x".withCString { url in "key".withCString { ns_sync(db, url, $0) } } }
        #expect(message == "Enter an https:// URL (http:// only for localhost).")
    }
}

@Suite struct TimerTests {
    @Test func fullSolve() throws {
        let timer = try ok(HandleResponse.self) { ns_timer_new(0.3) }.handle
        defer { _ = try? ok(Bool.self) { ns_close(timer) } }

        let holding = try ok(TimerStatus.self) { ns_timer_press(timer, 10) }
        #expect(holding.state == "holding" && !holding.ready && holding.stoppedMs == nil && holding.text == "0.00")
        #expect(try ok(TimerStatus.self) { ns_timer_status(timer, 10.2) }.ready == false)
        #expect(try ok(TimerStatus.self) { ns_timer_status(timer, 10.3) }.ready == true)

        let started = try ok(TimerStatus.self) { ns_timer_release(timer, 10.5) }
        #expect(started.state == "running" && started.started == true)
        let running = try ok(TimerStatus.self) { ns_timer_status(timer, 71.5) }
        #expect(running.elapsedMs == 61000 && running.text == "1:01.00")

        let stopped = try ok(TimerStatus.self) { ns_timer_press(timer, 22.75) }
        #expect(stopped.state == "stopped" && stopped.stoppedMs == 12250)

        let idle = try ok(TimerStatus.self) { ns_timer_release(timer, 23) }
        #expect(idle.state == "idle" && idle.started == false)
    }

    @Test func shortHoldDoesNotStart() throws {
        let timer = try ok(HandleResponse.self) { ns_timer_new(0.3) }.handle
        defer { _ = try? ok(Bool.self) { ns_close(timer) } }
        _ = try ok(TimerStatus.self) { ns_timer_press(timer, 1) }
        let released = try ok(TimerStatus.self) { ns_timer_release(timer, 1.1) }
        #expect(released.state == "idle" && released.started == false)
    }

    @Test func cancelHold() throws {
        let timer = try ok(HandleResponse.self) { ns_timer_new(0.3) }.handle
        defer { _ = try? ok(Bool.self) { ns_close(timer) } }
        _ = try ok(TimerStatus.self) { ns_timer_press(timer, 1) }
        #expect(try ok(TimerStatus.self) { ns_timer_cancel_hold(timer, 2) }.state == "idle")
    }

    @Test func invalidHoldDuration() throws {
        #expect(try error { ns_timer_new(-1) } != nil)
        #expect(try error { ns_timer_new(.nan) } != nil)
    }

    @Test func databaseHandleIsNotATimer() throws {
        let db = try inMemoryDatabase()
        defer { _ = try? ok(Bool.self) { ns_close(db) } }
        #expect(try error { ns_timer_status(db, 0) } == "Invalid handle.")
    }
}
