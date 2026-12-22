// <copyright file="HealthProof.cs" company="Robert S.">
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
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

using System;
using System.Security.Cryptography;
using System.Text;

namespace Cratedig.Desktop;

/// <summary>
///     How the app tells its own server from another program on the same port. At each start the app makes a key and
///     gives it to the server in <see cref="KeyVariable"/>; before it sends the web password it asks <c>/health</c> with
///     a fresh challenge, and only the server it started can answer with the proof. The server's half, and why:
///     src/slskd/Common/Middleware/HealthProofMiddleware.cs.
/// </summary>
public static class HealthProof
{
    /// <summary>The environment variable the server takes the key from: 64 hexadecimal digits.</summary>
    public const string KeyVariable = "CRATEDIG_HEALTH_KEY";

    /// <summary>The request header with the challenge.</summary>
    public const string ChallengeHeader = "X-Cratedig-Challenge";

    /// <summary>The response header with the proof.</summary>
    public const string ProofHeader = "X-Cratedig-Proof";

    /// <summary>
    ///     The request header the app sends on its own requests to the server, so that the server tells them from the
    ///     page's: what only the app may ask, files to convert and the folder for their copies, it takes only with it.
    /// </summary>
    public const string AppHeader = "X-Cratedig-App";

    /// <summary>
    ///     The value of <see cref="AppHeader"/>: HMAC-SHA256 with the key over <c>cratedig-app</c>, in lowercase
    ///     hexadecimal, as the server makes it (src/slskd/Common/DesktopApp.cs).
    /// </summary>
    public static string AppHeaderValue(byte[] key)
        => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("cratedig-app"))).ToLowerInvariant();

    /// <summary>A new key, 32 random bytes.</summary>
    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(32);

    /// <summary>The key as the server takes it.</summary>
    public static string KeyText(byte[] key) => Convert.ToHexString(key).ToLowerInvariant();

    /// <summary>A new challenge, 16 random bytes in lowercase hexadecimal.</summary>
    public static string NewChallenge() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    /// <summary>
    ///     The proof for <paramref name="challenge"/> asked at <paramref name="endpoint"/> (<c>127.0.0.1:5030</c>):
    ///     HMAC-SHA256 with the key over <c>cratedig-health</c>, the challenge and the endpoint, one per line, in
    ///     lowercase hexadecimal, as the server makes it.
    /// </summary>
    public static string Proof(byte[] key, string challenge, string endpoint)
        => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"cratedig-health\n{challenge}\n{endpoint}"))).ToLowerInvariant();

    /// <summary>Whether <paramref name="proof"/>, as the server gave it, is the one for this challenge; in constant time.</summary>
    public static bool Holds(byte[] key, string challenge, string endpoint, string? proof)
    {
        if (string.IsNullOrEmpty(proof))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Proof(key, challenge, endpoint));
        var given = Encoding.ASCII.GetBytes(proof.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }
}
