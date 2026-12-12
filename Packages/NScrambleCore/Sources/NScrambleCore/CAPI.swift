import Foundation
import ScrambleKit

// C API for the Windows app. Data crosses the boundary as UTF-8 JSON: every function that returns a
// string returns a NUL-terminated copy allocated here (nil on failure), which the caller must release
// with ns_free.

private let scrambler = Scrambler()

struct ScrambleResponse: Codable, Equatable {
    let scramble: String
    let moves: [String]
}

/// A random-state 3x3x3 scramble: `{"scramble": "R U2 F' ...", "moves": ["R", "U2", "F'", ...]}`.
@_cdecl("ns_random_scramble")
public func ns_random_scramble() -> UnsafeMutablePointer<CChar>? {
    let scramble = scrambler.randomScramble()
    return encode(ScrambleResponse(scramble: scramble.description, moves: scramble.moves.map(\.description)))
}

/// Releases a string returned by any other ns_ function. Passing nil is allowed.
@_cdecl("ns_free")
public func ns_free(_ string: UnsafeMutablePointer<CChar>?) {
    free(string)
}

func encode<T: Encodable>(_ value: T) -> UnsafeMutablePointer<CChar>? {
    guard let data = try? JSONEncoder().encode(value) else { return nil }
    return String(decoding: data, as: UTF8.self).withCString { duplicate($0) }
}

private func duplicate(_ string: UnsafePointer<CChar>) -> UnsafeMutablePointer<CChar>? {
    #if os(Windows)
    _strdup(string)
    #else
    strdup(string)
    #endif
}
