// <copyright file="JwtValidation.cs" company="Robert S.">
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
using Microsoft.IdentityModel.Tokens;

/// <summary>
///     How the web UI's login tokens are checked.
/// </summary>
public static class JwtValidation
{
    /// <summary>
    ///     How far the clock that issued a token and the clock that checks it may differ.
    /// </summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     The parameters a token is checked against: signed with <paramref name="signingKey"/>, issued by
    ///     <paramref name="issuer"/>, and not expired.
    /// </summary>
    /// <remarks>
    ///     Of a token's two times only the expiry is checked, not the time it starts to be valid (<c>nbf</c>). A token
    ///     is valid from the moment it is issued, so <c>nbf</c> is the issuing clock's reading; when that clock is
    ///     then set back (a computer that started with the wrong time and corrected it), a check of <c>nbf</c> would
    ///     refuse the server's own token until the clock caught up with it again.
    /// </remarks>
    /// <param name="signingKey">The key the server signs its tokens with.</param>
    /// <param name="issuer">The issuer the server names in its tokens.</param>
    /// <returns>The parameters.</returns>
    public static TokenValidationParameters Parameters(SecurityKey signingKey, string issuer)
        => new()
        {
            ClockSkew = ClockSkew,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            LifetimeValidator = HasNotExpired,
            ValidIssuer = issuer,
            ValidateIssuer = true,
            ValidateAudience = false,
            IssuerSigningKey = signingKey,
            ValidateIssuerSigningKey = true,
        };

    /// <summary>
    ///     Whether a token is still within its lifetime: it has an expiry, and that is not more than the clock skew
    ///     behind the clock. The time it starts to be valid is not looked at.
    /// </summary>
    /// <param name="notBefore">The token's <c>nbf</c>, not checked.</param>
    /// <param name="expires">The token's expiry.</param>
    /// <param name="token">The token.</param>
    /// <param name="parameters">The parameters the token is checked against, for the clock skew.</param>
    /// <returns>True for a token that has not expired.</returns>
    public static bool HasNotExpired(DateTime? notBefore, DateTime? expires, SecurityToken token, TokenValidationParameters parameters)
        => expires is DateTime expiry
            && DateTime.UtcNow <= expiry.ToUniversalTime().Add(parameters?.ClockSkew ?? ClockSkew);
}
