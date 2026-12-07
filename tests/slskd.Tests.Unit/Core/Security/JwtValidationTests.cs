// <copyright file="JwtValidationTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Core.Security;

using System;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Xunit;

public class JwtValidationTests
{
    private const string Issuer = "issuer";

    private static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes("a key long enough for HMAC SHA-256, for tests only"));

    [Fact]
    public void A_token_that_starts_hours_from_now_is_accepted()
    {
        // issued by a clock eight hours fast, which was then corrected
        var token = Token(notBefore: DateTime.UtcNow.AddHours(8), expires: DateTime.UtcNow.AddDays(7));

        var principal = new JwtSecurityTokenHandler().ValidateToken(token, JwtValidation.Parameters(Key, Issuer), out _);

        Assert.True(principal.Identity.IsAuthenticated);
    }

    [Fact]
    public void An_expired_token_is_refused()
    {
        var token = Token(notBefore: DateTime.UtcNow.AddHours(-2), expires: DateTime.UtcNow.AddHours(-1));

        Assert.Throws<SecurityTokenInvalidLifetimeException>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, JwtValidation.Parameters(Key, Issuer), out _));
    }

    [Fact]
    public void A_token_expired_within_the_clock_skew_is_accepted()
    {
        var token = Token(notBefore: DateTime.UtcNow.AddHours(-1), expires: DateTime.UtcNow.AddMinutes(-1));

        new JwtSecurityTokenHandler().ValidateToken(token, JwtValidation.Parameters(Key, Issuer), out _);
    }

    [Fact]
    public void A_token_with_no_expiry_is_refused()
    {
        var token = Token(notBefore: DateTime.UtcNow.AddHours(-1), expires: null);

        Assert.ThrowsAny<SecurityTokenException>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, JwtValidation.Parameters(Key, Issuer), out _));
    }

    [Fact]
    public void A_token_signed_with_another_key_is_refused()
    {
        var other = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("another key, as long, that the server does not hold"));
        var token = Token(notBefore: DateTime.UtcNow, expires: DateTime.UtcNow.AddDays(7), key: other);

        Assert.ThrowsAny<SecurityTokenException>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, JwtValidation.Parameters(Key, Issuer), out _));
    }

    [Fact]
    public void Only_the_expiry_decides_the_lifetime()
    {
        var parameters = JwtValidation.Parameters(Key, Issuer);

        Assert.True(JwtValidation.HasNotExpired(DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(2), null, parameters));
        Assert.True(JwtValidation.HasNotExpired(null, DateTime.UtcNow.AddMinutes(-4), null, parameters));
        Assert.False(JwtValidation.HasNotExpired(null, DateTime.UtcNow.AddMinutes(-6), null, parameters));
        Assert.False(JwtValidation.HasNotExpired(DateTime.UtcNow.AddDays(-1), null, null, parameters));
    }

    private static string Token(DateTime notBefore, DateTime? expires, SecurityKey key = null)
        => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: Issuer,
            notBefore: notBefore,
            expires: expires,
            signingCredentials: new SigningCredentials(key ?? Key, SecurityAlgorithms.HmacSha256)));
}
