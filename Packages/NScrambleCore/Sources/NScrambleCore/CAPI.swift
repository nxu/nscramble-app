import Foundation
import Synchronization

// C API for the Windows app.
//
// Conventions, for every exported function:
// - Results are UTF-8 JSON: `{"ok": <value>}` on success, `{"error": "<message>"}` on failure. The string is a
//   NUL-terminated copy allocated here; the caller must release it with ns_free. (nil only if out of memory.)
// - Databases and timers are integer handles from ns_db_open / ns_timer_new, released with ns_close. A stale
//   or wrong handle is an error, not a crash.
// - Penalties are the integers used in the database and by the sync server: 0 none, 1 +2, 2 DNF.
// - Times shown to users come back formatted (`text`), so every platform displays them the same way.
// - Calls block. Run slow ones (ns_sync, the first ns_random_scramble) off the UI thread.

/// Releases a string returned by any other ns_ function. Passing nil is allowed.
@_cdecl("ns_free")
public func ns_free(_ string: UnsafeMutablePointer<CChar>?) {
    free(string)
}

/// Releases a database or timer handle: `{"ok": true}`.
@_cdecl("ns_close")
public func ns_close(_ handle: Int64) -> UnsafeMutablePointer<CChar>? {
    respond {
        guard Handles.shared.remove(handle) else { throw CoreError.invalidHandle }
        return true
    }
}

// MARK: Responses

enum CoreError: LocalizedError, Equatable {
    case invalidHandle
    case invalidArgument(String)

    var errorDescription: String? {
        switch self {
        case .invalidHandle: "Invalid handle."
        case .invalidArgument(let message): message
        }
    }
}

private struct Success<Value: Encodable>: Encodable {
    let ok: Value

    enum CodingKeys: CodingKey { case ok }

    func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        // Explicit, so that a nil optional is written as `"ok": null` rather than left out.
        try container.encode(ok, forKey: .ok)
    }
}

private struct Failure: Encodable {
    let error: String
}

/// Runs `body` and returns its value, or the error it throws, as a response string.
func respond<Value: Encodable>(_ body: () throws -> Value) -> UnsafeMutablePointer<CChar>? {
    do {
        return encode(Success(ok: try body()))
    } catch {
        return encode(Failure(error: message(for: error)))
    }
}

func message(for error: any Error) -> String {
    if let error = error as? LocalizedError, let description = error.errorDescription {
        return description
    }
    return String(describing: error)
}

private func encode(_ value: some Encodable) -> UnsafeMutablePointer<CChar>? {
    let data = (try? JSONEncoder().encode(value)) ?? Data(#"{"error":"Couldn't encode the response."}"#.utf8)
    return String(decoding: data, as: UTF8.self).withCString { duplicate($0) }
}

private func duplicate(_ string: UnsafePointer<CChar>) -> UnsafeMutablePointer<CChar>? {
    #if os(Windows)
    _strdup(string)
    #else
    strdup(string)
    #endif
}

// MARK: Arguments

func string(_ pointer: UnsafePointer<CChar>?, _ name: String) throws -> String {
    guard let pointer else { throw CoreError.invalidArgument("Missing \(name).") }
    return String(cString: pointer)
}

func optionalString(_ pointer: UnsafePointer<CChar>?) -> String? {
    pointer.map { String(cString: $0) }
}

// MARK: Handles

/// Objects owned by the caller through integer handles.
final class Handles: Sendable {
    static let shared = Handles()

    private struct State {
        var next: Int64 = 1
        var objects: [Int64: any AnyObject & Sendable] = [:]
    }

    private let state = Mutex(State())

    func insert(_ object: any AnyObject & Sendable) -> Int64 {
        state.withLock { state in
            let handle = state.next
            state.next += 1
            state.objects[handle] = object
            return handle
        }
    }

    func get<T>(_ handle: Int64, as type: T.Type) throws -> T {
        guard let object = state.withLock({ $0.objects[handle] }) as? T else { throw CoreError.invalidHandle }
        return object
    }

    /// Returns false if there was no such handle.
    func remove(_ handle: Int64) -> Bool {
        state.withLock { $0.objects.removeValue(forKey: handle) != nil }
    }
}

struct HandleResponse: Encodable {
    let handle: Int64
}
