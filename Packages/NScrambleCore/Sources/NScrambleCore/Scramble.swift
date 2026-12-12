import ScrambleKit

// Builds the solver tables on first use (a fraction of a second in release builds).
private let scrambler = Scrambler()

struct ScrambleResponse: Codable, Equatable {
    let scramble: String
    let moves: [String]
}

/// A random-state 3x3x3 scramble: `{"scramble": "R U2 F' ...", "moves": ["R", "U2", "F'", ...]}`.
/// The first call builds the solver tables, so make it off the UI thread.
@_cdecl("ns_random_scramble")
public func ns_random_scramble() -> UnsafeMutablePointer<CChar>? {
    respond {
        let scramble = scrambler.randomScramble()
        return ScrambleResponse(scramble: scramble.description, moves: scramble.moves.map(\.description))
    }
}
