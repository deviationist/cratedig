// <copyright file="HealthProofMiddlewareTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Common.Middleware;

using System;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Xunit;

/// <summary>
///     The desktop app tells its own server from another program on its port: <c>/health</c> answers the app's
///     challenge with a proof only a holder of the app's key can make, over the address the request arrived at.
/// </summary>
public class HealthProofMiddlewareTests
{
    // the same known answer as windows/Tests/HealthProofTests.cs: the server and the app must make the same proof
    private static readonly byte[] Key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    private const string Challenge = "00112233445566778899aabbccddeeff";
    private const string KnownProof = "17622443d9817c8dffff17b3f10d9b0d6559ba06d0bfa95c23916af8e9b00129";

    [Fact]
    public void The_proof_is_the_known_answer()
    {
        Assert.Equal(KnownProof, HealthProofMiddleware.Proof(Key, Challenge, "127.0.0.1:5030"));
    }

    [Fact]
    public async Task A_challenge_on_health_is_answered_with_the_proof()
    {
        var context = await Ask("/health", Challenge, IPAddress.Loopback, 5030);

        Assert.Equal(KnownProof, context.Response.Headers[HealthProofMiddleware.ProofHeader].ToString());
    }

    [Fact]
    public async Task The_proof_names_the_address_the_request_arrived_at()
    {
        // a proof for another address or port is not the one the app expects for the address it asked
        var other = await Ask("/health", Challenge, IPAddress.IPv6Loopback, 5030);
        var otherPort = await Ask("/health", Challenge, IPAddress.Loopback, 5031);

        Assert.NotEqual(KnownProof, other.Response.Headers[HealthProofMiddleware.ProofHeader].ToString());
        Assert.Equal(HealthProofMiddleware.Proof(Key, Challenge, "[::1]:5030"), other.Response.Headers[HealthProofMiddleware.ProofHeader].ToString());
        Assert.NotEqual(KnownProof, otherPort.Response.Headers[HealthProofMiddleware.ProofHeader].ToString());
    }

    [Fact]
    public async Task An_ipv4_address_seen_through_ipv6_is_named_as_ipv4()
    {
        var context = await Ask("/health", Challenge, IPAddress.Loopback.MapToIPv6(), 5030);

        Assert.Equal(KnownProof, context.Response.Headers[HealthProofMiddleware.ProofHeader].ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0011")]
    [InlineData("not hexadecimal, but thirty-two characters or more")]
    public async Task Without_a_usable_challenge_health_answers_as_it_always_has(string challenge)
    {
        var context = await Ask("/health", challenge, IPAddress.Loopback, 5030);

        Assert.False(context.Response.Headers.ContainsKey(HealthProofMiddleware.ProofHeader));
        Assert.True(context.Items.ContainsKey("next"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/v0/session")]
    [InlineData("/health/other")]
    public async Task Other_paths_get_no_proof(string path)
    {
        var context = await Ask(path, Challenge, IPAddress.Loopback, 5030);

        Assert.False(context.Response.Headers.ContainsKey(HealthProofMiddleware.ProofHeader));
    }

    [Fact]
    public void Without_a_key_nothing_is_added()
    {
        var builder = new Microsoft.AspNetCore.Builder.ApplicationBuilder(new EmptyServices());

        Assert.Same(builder, builder.UseHealthProof(null));
    }

    [Theory]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", true)]
    [InlineData("000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F", true)]
    [InlineData("000102030405060708090a0b0c0d0e0f", false)]
    [InlineData("zz0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_key_is_64_hexadecimal_digits(string value, bool usable)
    {
        var key = HealthProofMiddleware.ParseKey(value);

        Assert.Equal(usable, key is not null);
        if (usable)
        {
            Assert.Equal(Key, key);
        }
    }

    [Fact]
    public void The_key_is_taken_out_of_the_environment()
    {
        var name = HealthProofMiddleware.KeyVariable;
        var before = Environment.GetEnvironmentVariable(name);
        try
        {
            Environment.SetEnvironmentVariable(name, Convert.ToHexString(Key));

            Assert.Equal(Key, HealthProofMiddleware.TakeKey());
            Assert.Null(Environment.GetEnvironmentVariable(name));
            Assert.Null(HealthProofMiddleware.TakeKey());
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, before);
        }
    }

    private static async Task<HttpContext> Ask(string path, string challenge, IPAddress local, int port)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Connection.LocalIpAddress = local;
        context.Connection.LocalPort = port;
        if (challenge is not null)
        {
            context.Request.Headers[HealthProofMiddleware.ChallengeHeader] = challenge;
        }

        var middleware = new HealthProofMiddleware(
            next: ctx =>
            {
                ctx.Items["next"] = true;
                return Task.CompletedTask;
            },
            key: Key);

        await middleware.InvokeAsync(context);
        return context;
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object GetService(Type serviceType) => null;
    }
}
