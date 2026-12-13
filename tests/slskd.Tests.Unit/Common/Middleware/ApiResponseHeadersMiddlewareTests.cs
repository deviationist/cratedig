// <copyright file="ApiResponseHeadersMiddlewareTests.cs" company="Robert S.">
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

/// <summary>
///     What the API serves never runs as a page at the UI's address: <c>nosniff</c> on every response under
///     <c>/api/</c>, and <c>Content-Security-Policy: sandbox</c> on every one that is not an attachment.
/// </summary>
public class ApiResponseHeadersMiddlewareTests
{
    [Theory]
    [InlineData("/api/v0/player/1/art", "image/jpeg")]
    [InlineData("/api/v0/player/1/audio", "audio/flac")]
    [InlineData("/API/v0/player/1/art", "image/png")]
    [InlineData("/api/v0/options", "application/json")]
    public async Task An_api_response_is_marked_as_never_a_page(string path, string type)
    {
        var headers = await Serve(path, response => response.ContentType = type);

        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.Equal("sandbox", headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task A_cover_whatever_its_type_cannot_run_as_a_page()
    {
        // were a cover ever served as SVG, the browser takes the type as given and renders it with no origin and no script
        var headers = await Serve("/api/v0/player/1/art", response => response.ContentType = "image/svg+xml");

        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.Equal("sandbox", headers.ContentSecurityPolicy.ToString());
    }

    [Theory]
    [InlineData("attachment; filename=\"Track.flac\"")]
    [InlineData("ATTACHMENT; filename=album.zip")]
    public async Task An_attachment_is_not_sniffed_and_is_left_without_the_policy_so_it_downloads(string disposition)
    {
        var headers = await Serve("/api/v0/transfers/downloads/user/archive", response =>
        {
            response.ContentType = "application/zip";
            response.Headers.ContentDisposition = disposition;
        });

        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.True(string.IsNullOrEmpty(headers.ContentSecurityPolicy));
    }

    [Fact]
    public async Task An_inline_disposition_still_gets_the_policy()
    {
        var headers = await Serve("/api/v0/player/1/art", response => response.Headers.ContentDisposition = "inline");

        Assert.Equal("sandbox", headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task A_policy_a_route_set_for_itself_is_kept()
    {
        var headers = await Serve("/api/v0/thing", response => response.Headers.ContentSecurityPolicy = "default-src 'none'");

        Assert.Equal("default-src 'none'", headers.ContentSecurityPolicy.ToString());
        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/downloads")]
    [InlineData("/static/js/main.js")]
    [InlineData("/apidocs")]
    [InlineData("/l/abc")]
    public async Task The_ui_and_its_files_are_left_alone(string path)
    {
        var headers = await Serve(path, response => response.ContentType = "text/html");

        Assert.True(string.IsNullOrEmpty(headers.ContentSecurityPolicy));
        Assert.True(string.IsNullOrEmpty(headers.XContentTypeOptions));
    }

    /// <summary>
    ///     Runs the middleware over a request for <paramref name="path"/>, with <paramref name="route"/> as what the
    ///     route does, then starts the response as the server would, and returns its headers.
    /// </summary>
    private static async Task<IHeaderDictionary> Serve(string path, Action<HttpResponse> route)
    {
        var feature = new StartingResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(feature);
        context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(new MemoryStream()));
        context.Request.Path = path;

        var middleware = new ApiResponseHeadersMiddleware(next: ctx =>
        {
            route(ctx.Response);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        return context.Response.Headers;
    }

    /// <summary>A response feature that runs its OnStarting callbacks when told to, as Kestrel does as the response starts.</summary>
    private sealed class StartingResponseFeature : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> callbacks = [];

        public override void OnStarting(Func<object, Task> callback, object state) => callbacks.Add((callback, state));

        public async Task StartAsync()
        {
            // last registered runs first, as in Kestrel
            foreach (var (callback, state) in Enumerable.Reverse(callbacks))
            {
                await callback(state);
            }
        }
    }
}
