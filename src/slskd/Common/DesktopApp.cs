// <copyright file="DesktopApp.cs" company="Robert S.">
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

namespace slskd;

using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

/// <summary>
///     The desktop app that started this server, where one gave it a key (<see cref="HealthProofMiddleware.KeyVariable"/>):
///     tells the app's own requests from the page's.
/// </summary>
/// <remarks>
///     A few things are only the app's to ask, because they name places on the computer the user chose in the app:
///     files and folders to convert that are not downloads, and the folder their copies go to. The app sends
///     <see cref="Header"/> on its own requests, made with the key; the page never sees it. A server started without a
///     key, as the Docker image is, takes those requests as before.
/// </remarks>
public sealed class DesktopApp
{
    /// <summary>
    ///     The request header the app sends on its own requests.
    /// </summary>
    public const string Header = "X-Cratedig-App";

    /// <summary>
    ///     Initializes a new instance of the <see cref="DesktopApp"/> class.
    /// </summary>
    /// <param name="key">The key the app gave the server, or null.</param>
    public DesktopApp(byte[] key = null)
    {
        Key = key;
    }

    /// <summary>
    ///     Gets a value indicating whether an app that gives a key started the server.
    /// </summary>
    public bool Started => Key is not null;

    private byte[] Key { get; }

    /// <summary>
    ///     The value of <see cref="Header"/> for <paramref name="key"/>: HMAC-SHA256 with the key over
    ///     <c>cratedig-app</c>, in lowercase hexadecimal. The app makes the same (windows/Core/HealthProof.cs,
    ///     macos/Sources/cratedig/HealthProof.swift).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The value.</returns>
    public static string HeaderValue(byte[] key)
        => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("cratedig-app"))).ToLowerInvariant();

    /// <summary>
    ///     Whether <paramref name="request"/> may ask what only the app may: always on a server started without a key;
    ///     with one, only when it carries <see cref="Header"/> made with it.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>True when it may.</returns>
    public bool Allows(HttpRequest request)
    {
        if (Key is null)
        {
            return true;
        }

        var sent = request?.Headers[Header].ToString();

        if (string.IsNullOrEmpty(sent))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(sent.Trim().ToLowerInvariant()),
            Encoding.ASCII.GetBytes(HeaderValue(Key)));
    }
}
