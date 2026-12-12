import Foundation
import StatsKit
import Synchronization
import TimerKit

/// A `SpeedTimer` behind a handle. Times are seconds on a monotonic clock of the caller's choice (on Windows,
/// `Stopwatch.GetTimestamp() / Stopwatch.Frequency`), the same clock for every call.
private final class TimerBox: Sendable {
    let timer: Mutex<SpeedTimer>

    init(holdDuration: TimeInterval) {
        timer = Mutex(SpeedTimer(holdDuration: holdDuration))
    }
}

struct TimerStatus: Codable, Equatable {
    /// `idle`, `holding`, `running` or `stopped` (just stopped, waiting for release).
    let state: String
    /// Held long enough that releasing starts the timer.
    let ready: Bool
    /// Time so far while running.
    let elapsedMs: Int?
    /// `elapsedMs` formatted (`0.00` when not running), for the running display.
    let text: String
    /// From ns_timer_press: the solve time, if this press stopped the timer.
    let stoppedMs: Int?
    /// From ns_timer_release: whether this release started the timer.
    let started: Bool?

    init(_ timer: SpeedTimer, at time: TimeInterval, stoppedMs: Int? = nil, started: Bool? = nil) {
        state = switch timer.state {
        case .idle: "idle"
        case .holding: "holding"
        case .running: "running"
        case .stopped: "stopped"
        }
        ready = timer.isReady(at: time)
        elapsedMs = timer.elapsedMilliseconds(at: time)
        text = TimeFormat.string(ms: elapsedMs ?? 0)
        self.stoppedMs = stoppedMs
        self.started = started
    }
}

private func withTimer(_ handle: Int64, _ body: (inout SpeedTimer) -> TimerStatus) throws -> TimerStatus {
    try Handles.shared.get(handle, as: TimerBox.self).timer.withLock { body(&$0) }
}

/// A new timer that arms after holding for `holdDuration` seconds (0.3 in the Apple app): `{"handle": 2}`.
@_cdecl("ns_timer_new")
public func ns_timer_new(_ holdDuration: Double) -> UnsafeMutablePointer<CChar>? {
    respond {
        guard holdDuration.isFinite, holdDuration >= 0 else {
            throw CoreError.invalidArgument("Invalid hold duration \(holdDuration).")
        }
        return HandleResponse(handle: Handles.shared.insert(TimerBox(holdDuration: holdDuration)))
    }
}

/// Key down at `time`. `stoppedMs` is set if this stopped the timer: record that solve.
@_cdecl("ns_timer_press")
public func ns_timer_press(_ handle: Int64, _ time: Double) -> UnsafeMutablePointer<CChar>? {
    respond {
        try withTimer(handle) { timer in
            let stoppedMs = timer.press(at: time)
            return TimerStatus(timer, at: time, stoppedMs: stoppedMs)
        }
    }
}

/// Key up at `time`. `started` says whether this started the timer.
@_cdecl("ns_timer_release")
public func ns_timer_release(_ handle: Int64, _ time: Double) -> UnsafeMutablePointer<CChar>? {
    respond {
        try withTimer(handle) { timer in
            let started = timer.release(at: time)
            return TimerStatus(timer, at: time, started: started)
        }
    }
}

/// Abandons a hold, e.g. when the window loses focus. A running timer keeps running.
@_cdecl("ns_timer_cancel_hold")
public func ns_timer_cancel_hold(_ handle: Int64, _ time: Double) -> UnsafeMutablePointer<CChar>? {
    respond {
        try withTimer(handle) { timer in
            timer.cancelHold()
            return TimerStatus(timer, at: time)
        }
    }
}

/// The timer's state at `time`, for drawing: whether a hold is ready, the running time.
@_cdecl("ns_timer_status")
public func ns_timer_status(_ handle: Int64, _ time: Double) -> UnsafeMutablePointer<CChar>? {
    respond { try withTimer(handle) { TimerStatus($0, at: time) } }
}
