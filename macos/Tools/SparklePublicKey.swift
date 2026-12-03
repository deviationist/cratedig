// Prints the public half of a Sparkle update key read from standard input: the base64 of the 32-byte seed that
// generate_keys -x writes and the SPARKLE_PRIVATE_KEY secret holds. bin/release-macos checks it against
// macos/sparkle-public-key.txt before it signs anything: an update signed with another key is refused by every app.
//
// usage: swift macos/Tools/SparklePublicKey.swift < key

import CryptoKit
import Foundation

let input = String(decoding: FileHandle.standardInput.readDataToEndOfFile(), as: UTF8.self)
    .trimmingCharacters(in: .whitespacesAndNewlines)

guard let seed = Data(base64Encoded: input), seed.count == 32,
    let key = try? Curve25519.Signing.PrivateKey(rawRepresentation: seed)
else {
    FileHandle.standardError.write("error: not a Sparkle update key (the base64 of a 32-byte seed)\n".data(using: .utf8)!)
    exit(1)
}

print(key.publicKey.rawRepresentation.base64EncodedString())
