import Foundation
@testable import NScrambleCore
import Testing

@Test func randomScrambleReturnsJSON() throws {
    let pointer = try #require(ns_random_scramble())
    defer { ns_free(pointer) }

    let response = try JSONDecoder().decode(ScrambleResponse.self, from: Data(String(cString: pointer).utf8))
    #expect((1...21).contains(response.moves.count))
    #expect(response.scramble == response.moves.joined(separator: " "))
}

@Test func freeAcceptsNil() {
    ns_free(nil)
}
