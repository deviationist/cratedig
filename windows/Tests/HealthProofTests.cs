// <copyright file="HealthProofTests.cs" company="Robert S.">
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
using System.Linq;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class HealthProofTests
{
    // the same known answer as the server's (tests/slskd.Tests.Unit/Common/Middleware/HealthProofMiddlewareTests.cs)
    private static readonly byte[] Key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    private const string Challenge = "00112233445566778899aabbccddeeff";
    private const string KnownProof = "17622443d9817c8dffff17b3f10d9b0d6559ba06d0bfa95c23916af8e9b00129";

    [Fact]
    public void The_app_header_is_the_servers_known_answer()
    {
        // the same as tests/slskd.Tests.Unit/Common/DesktopAppTests.cs
        Assert.Equal("e53b12d913cfe179a2d04af7296e6c69ce433cc9039ea47bc7a6c1fccbce7f4e", HealthProof.AppHeaderValue(Key));
    }

    [Fact]
    public void The_proof_is_the_servers_known_answer()
    {
        Assert.Equal(KnownProof, HealthProof.Proof(Key, Challenge, "127.0.0.1:5030"));
        Assert.True(HealthProof.Holds(Key, Challenge, "127.0.0.1:5030", KnownProof));
        Assert.True(HealthProof.Holds(Key, Challenge, "127.0.0.1:5030", KnownProof.ToUpperInvariant()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("17622443d9817c8dffff17b3f10d9b0d6559ba06d0bfa95c23916af8e9b00128")]
    [InlineData("1762")]
    public void Anything_else_is_not_the_proof(string? proof)
    {
        Assert.False(HealthProof.Holds(Key, Challenge, "127.0.0.1:5030", proof));
    }

    [Fact]
    public void The_proof_is_for_one_challenge_one_address_and_one_key()
    {
        Assert.False(HealthProof.Holds(Key, "ffeeddccbbaa99887766554433221100", "127.0.0.1:5030", KnownProof));
        Assert.False(HealthProof.Holds(Key, Challenge, "127.0.0.1:5031", KnownProof));
        Assert.False(HealthProof.Holds(HealthProof.NewKey(), Challenge, "127.0.0.1:5030", KnownProof));
    }

    [Fact]
    public void A_key_is_32_random_bytes_given_as_64_hexadecimal_digits()
    {
        var key = HealthProof.NewKey();

        Assert.Equal(32, key.Length);
        Assert.NotEqual(key, HealthProof.NewKey());
        Assert.Matches("^[0-9a-f]{64}$", HealthProof.KeyText(key));
        Assert.Equal(key, Convert.FromHexString(HealthProof.KeyText(key)));
    }
}
