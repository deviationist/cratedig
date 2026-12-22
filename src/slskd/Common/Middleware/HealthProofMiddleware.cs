// <copyright file="HealthProofMiddleware.cs" company="Robert S.">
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
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

/// <summary>
///     Adds the <see cref="HealthProofMiddleware"/>.
/// </summary>
public static class HealthProofMiddlewareExtensions
{
    /// <summary>
    ///     Answers a challenge on <c>/health</c> with a proof made with <paramref name="key"/>
    ///     (<see cref="HealthProofMiddleware"/>); nothing when there is no key.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="key">The key the app that started the server gave it, or null.</param>
    /// <returns>The builder.</returns>
    public static IApplicationBuilder UseHealthProof(this IApplicationBuilder builder, byte[] key)
        => key is null ? builder : builder.UseMiddleware<HealthProofMiddleware>(key);
}

/// <summary>
///     Lets the desktop app tell its own server from another program on the same port.
/// </summary>
/// <remarks>
///     <para>
///         The app starts the server on a port of this computer, then logs its window in with the web password and
///         shows its page. It does both only with the server it started: at each start the app makes a key, gives it
///         to the server in <see cref="KeyVariable"/>, and before it sends the password asks <c>/health</c> with a
///         fresh <see cref="ChallengeHeader"/>; the server answers with <see cref="ProofHeader"/>, which only a holder
///         of the key can make (<see cref="Proof"/>).
///     </para>
///     <para>
///         The proof covers the address the request arrived at, so it holds only for the address the app asked. The
///         key is taken out of the
///         server's environment as it starts (<see cref="TakeKey"/>), so nothing the server runs inherits it. A server
///         started without a key, as the Docker image is, answers <c>/health</c> as it always has.
///     </para>
/// </remarks>
public class HealthProofMiddleware
{
    /// <summary>
    ///     The environment variable the app gives the key in: 32 bytes as 64 hexadecimal digits.
    /// </summary>
    public const string KeyVariable = "CRATEDIG_HEALTH_KEY";

    /// <summary>
    ///     The request header with the app's challenge: 32 to 128 hexadecimal digits.
    /// </summary>
    public const string ChallengeHeader = "X-Cratedig-Challenge";

    /// <summary>
    ///     The response header with the proof.
    /// </summary>
    public const string ProofHeader = "X-Cratedig-Proof";

    /// <summary>
    ///     Initializes a new instance of the <see cref="HealthProofMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="key">The key.</param>
    public HealthProofMiddleware(RequestDelegate next, byte[] key)
    {
        Next = next;
        Key = key;
    }

    private RequestDelegate Next { get; }

    private byte[] Key { get; }

    /// <summary>
    ///     The key in <see cref="KeyVariable"/>, taken out of the environment so that nothing the server starts
    ///     inherits it; null when there is none, or it is not 64 hexadecimal digits.
    /// </summary>
    /// <returns>The key, or null.</returns>
    public static byte[] TakeKey()
    {
        var value = Environment.GetEnvironmentVariable(KeyVariable);
        Environment.SetEnvironmentVariable(KeyVariable, null);
        return ParseKey(value);
    }

    /// <summary>
    ///     A key given as 64 hexadecimal digits; null for anything else.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The key, or null.</returns>
    public static byte[] ParseKey(string value)
        => value is { Length: 64 } && IsHex(value) ? Convert.FromHexString(value) : null;

    /// <summary>
    ///     Whether <paramref name="challenge"/> is one the server answers: 32 to 128 hexadecimal digits.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <returns>True when it is.</returns>
    public static bool IsChallenge(string challenge)
        => challenge is { Length: >= 32 and <= 128 } && IsHex(challenge);

    /// <summary>
    ///     The proof for <paramref name="challenge"/> asked at <paramref name="endpoint"/>: HMAC-SHA256 with the key
    ///     over <c>cratedig-health</c>, the challenge and the endpoint (<c>127.0.0.1:5030</c>), one per line, in
    ///     lowercase hexadecimal. The app makes the same (windows/Core/HealthProof.cs,
    ///     macos/Sources/cratedig/HealthProof.swift).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="challenge">The challenge.</param>
    /// <param name="endpoint">The address and port the request arrived at.</param>
    /// <returns>The proof.</returns>
    public static string Proof(byte[] key, string challenge, string endpoint)
        => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"cratedig-health\n{challenge}\n{endpoint}"))).ToLowerInvariant();

    /// <summary>
    ///     The address and port a request arrived at, as the proof names them: <c>127.0.0.1:5030</c>,
    ///     <c>[::1]:5030</c>; null when unknown.
    /// </summary>
    /// <param name="connection">The request's connection.</param>
    /// <returns>The endpoint, or null.</returns>
    public static string Endpoint(ConnectionInfo connection)
    {
        if (connection.LocalIpAddress is not { } address)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return new IPEndPoint(address, connection.LocalPort).ToString();
    }

    /// <summary>
    ///     Executes this middleware.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The operation context.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase)
            && context.Request.Headers[ChallengeHeader].ToString() is var challenge
            && IsChallenge(challenge)
            && Endpoint(context.Connection) is { } endpoint)
        {
            context.Response.Headers[ProofHeader] = Proof(Key, challenge, endpoint);
        }

        return Next(context);
    }

    private static bool IsHex(string value)
    {
        foreach (var c in value)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
