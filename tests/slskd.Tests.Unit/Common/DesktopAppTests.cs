// <copyright file="DesktopAppTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Common;

using System.Linq;
using Microsoft.AspNetCore.Http;
using Xunit;

public class DesktopAppTests
{
    // the same key the app's tests use (windows/Tests/HealthProofTests.cs), so both make the same header
    private static readonly byte[] TestKey = Enumerable.Range(0, 32).Select(b => (byte)b).ToArray();

    [Fact]
    public void The_header_value_is_the_known_answer()
    {
        Assert.Equal("e53b12d913cfe179a2d04af7296e6c69ce433cc9039ea47bc7a6c1fccbce7f4e", DesktopApp.HeaderValue(TestKey));
    }

    [Fact]
    public void Without_a_key_every_request_is_allowed()
    {
        var app = new DesktopApp();

        Assert.False(app.Started);
        Assert.True(app.Allows(Request(null)));
        Assert.True(app.Allows(null));
    }

    [Fact]
    public void With_a_key_only_a_request_with_the_header_made_with_it_is_allowed()
    {
        var app = new DesktopApp(TestKey);
        var other = Enumerable.Range(1, 32).Select(b => (byte)b).ToArray();

        Assert.True(app.Started);
        Assert.True(app.Allows(Request(DesktopApp.HeaderValue(TestKey))));
        Assert.True(app.Allows(Request(" " + DesktopApp.HeaderValue(TestKey).ToUpperInvariant() + " ")));
        Assert.False(app.Allows(Request(null)));
        Assert.False(app.Allows(Request(string.Empty)));
        Assert.False(app.Allows(Request("nonsense")));
        Assert.False(app.Allows(Request(DesktopApp.HeaderValue(other))));
        Assert.False(app.Allows(null));
    }

    private static HttpRequest Request(string header)
    {
        var context = new DefaultHttpContext();

        if (header is not null)
        {
            context.Request.Headers[DesktopApp.Header] = header;
        }

        return context.Request;
    }
}
