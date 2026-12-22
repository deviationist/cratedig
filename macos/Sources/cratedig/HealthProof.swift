//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) 2026 Robert S.
//   │
//   │ This program is free software: you can redistribute it and/or modify
//   │ it under the terms of the GNU Affero General Public License as published
//   │ by the Free Software Foundation, version 3.
//   │
//   │ This program is distributed in the hope that it will be useful,
//   │ but WITHOUT ANY WARRANTY; without even the implied warranty of
//   │ MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   │ GNU Affero General Public License for more details.
//   │
//   │ You should have received a copy of the GNU Affero General Public License
//   │ along with this program.  If not, see https://www.gnu.org/licenses/.
//   │
//   │ This program is distributed with Additional Terms pursuant to Section 7
//   │ of the AGPLv3.  See the LICENSE file in the root directory of this
//   │ project for the complete terms and conditions.
//   │
//   │ https://slskd.org
//   │
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only


import CryptoKit
import Foundation

/// How the app tells its own server from another program on the same port. At each start the app makes a key and gives
/// it to the server in `keyVariable`; before it sends the web password it asks `/health` with a fresh challenge, and
/// only the server it started can answer with the proof. The server's half, and why:
/// src/slskd/Common/Middleware/HealthProofMiddleware.cs. As the Windows app's (windows/Core/HealthProof.cs).
enum HealthProof {
    /// The environment variable the server takes the key from: 64 hexadecimal digits.
    static let keyVariable = "CRATEDIG_HEALTH_KEY"

    /// The request header with the challenge.
    static let challengeHeader = "X-Cratedig-Challenge"

    /// The response header with the proof.
    static let proofHeader = "X-Cratedig-Proof"

    /// The request header the app sends on its own requests to the server, so that the server tells them from the
    /// page's: what only the app may ask, files to convert and the folder for their copies, it takes only with it.
    static let appHeader = "X-Cratedig-App"

    /// A new key, 32 random bytes.
    static func newKey() -> SymmetricKey { SymmetricKey(size: .bits256) }

    /// The key as the server takes it.
    static func keyText(_ key: SymmetricKey) -> String { key.withUnsafeBytes { hex($0) } }

    /// A new challenge, 16 random bytes in lowercase hexadecimal.
    static func newChallenge() -> String {
        var random = SystemRandomNumberGenerator()
        return hex((0..<16).map { _ in UInt8.random(in: .min ... .max, using: &random) })
    }

    /// The proof for `challenge` asked at `endpoint` (`127.0.0.1:5030`): HMAC-SHA256 with the key over
    /// `cratedig-health`, the challenge and the endpoint, one per line, in lowercase hexadecimal, as the server makes it.
    static func proof(_ key: SymmetricKey, challenge: String, endpoint: String) -> String {
        code(key, over: "cratedig-health\n\(challenge)\n\(endpoint)")
    }

    /// The value of `appHeader`: HMAC-SHA256 with the key over `cratedig-app`, in lowercase hexadecimal, as the server
    /// makes it (src/slskd/Common/DesktopApp.cs).
    static func appHeaderValue(_ key: SymmetricKey) -> String { code(key, over: "cratedig-app") }

    /// Whether `proof`, as the server gave it, is the one for this challenge; compared in constant time.
    static func holds(_ key: SymmetricKey, challenge: String, endpoint: String, proof given: String?) -> Bool {
        guard let given else { return false }

        let expected = Array(proof(key, challenge: challenge, endpoint: endpoint).utf8)
        let answered = Array(given.utf8)
        return answered.count == expected.count && timingsafe_bcmp(answered, expected, expected.count) == 0
    }

    private static func code(_ key: SymmetricKey, over text: String) -> String {
        hex(HMAC<SHA256>.authenticationCode(for: Data(text.utf8), using: key))
    }

    private static func hex(_ bytes: some Sequence<UInt8>) -> String {
        bytes.map { String(format: "%02x", $0) }.joined()
    }
}
