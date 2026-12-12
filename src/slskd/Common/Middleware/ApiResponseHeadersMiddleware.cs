// <copyright file="ApiResponseHeadersMiddleware.cs" company="Robert S.">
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
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

/// <summary>
///     Adds the <see cref="ApiResponseHeadersMiddleware"/>.
/// </summary>
public static class ApiResponseHeadersMiddlewareExtensions
{
    /// <summary>
    ///     Marks every response under <c>/api/</c> as one that never runs as a page (<see cref="ApiResponseHeadersMiddleware"/>).
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The builder.</returns>
    public static IApplicationBuilder UseApiResponseHeaders(this IApplicationBuilder builder)
        => builder.UseMiddleware<ApiResponseHeadersMiddleware>();
}

/// <summary>
///     Keeps what the API serves from ever running as a page on the server's address.
/// </summary>
/// <remarks>
///     <para>
///         The API serves files that came from other users -- a download, its converted copies, the cover in its tags
///         -- at the UI's own address. Opened on its own (a new window from an image's menu, a link), such a file
///         would be a page with the UI's origin, and its script could reach the UI's login.
///     </para>
///     <para>
///         So every response under <c>/api/</c> says <c>X-Content-Type-Options: nosniff</c>, which holds a browser to
///         the declared type, and every one that is not an attachment says <c>Content-Security-Policy: sandbox</c>,
///         which makes whatever is rendered from it a page of no origin that runs no script. An attachment is saved,
///         never rendered, and goes without the policy so that no browser takes it as a reason to refuse the
///         download. A policy a route set for itself is kept.
///     </para>
/// </remarks>
public class ApiResponseHeadersMiddleware
{
    /// <summary>
    ///     The policy for API responses that are not attachments.
    /// </summary>
    public const string Policy = "sandbox";

    /// <summary>
    ///     Initializes a new instance of the <see cref="ApiResponseHeadersMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    public ApiResponseHeadersMiddleware(RequestDelegate next)
    {
        Next = next;
    }

    private RequestDelegate Next { get; }

    /// <summary>
    ///     Whether <paramref name="path"/>, the request's path after the URL base, is the API's.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True when it is.</returns>
    public static bool IsApi(PathString path) => path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Puts the headers on <paramref name="response"/>, as it is about to start.
    /// </summary>
    /// <param name="response">The response.</param>
    public static void Apply(HttpResponse response)
    {
        var headers = response.Headers;

        headers.XContentTypeOptions = "nosniff";

        var attachment = ContentDispositionHeaderValue.TryParse(headers.ContentDisposition.ToString(), out var disposition)
            && disposition.DispositionType.Equals("attachment", StringComparison.OrdinalIgnoreCase);

        if (!attachment && string.IsNullOrEmpty(headers.ContentSecurityPolicy))
        {
            headers.ContentSecurityPolicy = Policy;
        }
    }

    /// <summary>
    ///     Executes this middleware.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The operation context.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        if (IsApi(context.Request.Path))
        {
            var response = context.Response;

            response.OnStarting(() =>
            {
                Apply(response);
                return Task.CompletedTask;
            });
        }

        return Next(context);
    }
}
