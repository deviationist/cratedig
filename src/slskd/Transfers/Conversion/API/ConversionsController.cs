// <copyright file="ConversionsController.cs" company="Robert S.">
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

namespace slskd.Transfers.Conversion.API;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
///     Downloads to convert.
/// </summary>
public class ConversionRequest
{
    /// <summary>
    ///     Gets or sets the downloads, by id.
    /// </summary>
    [Required]
    public List<Guid> Ids { get; set; }

    /// <summary>
    ///     Gets or sets what they are converted for: <c>{ "profile": "pioneer-xdj-rx2" }</c>, or <c>{ "format":
    ///     "aiff", "sampleRate": null, "bitDepth": 16, "bitrate": null }</c>. Absent, the configured target.
    /// </summary>
    public ConversionTargetRequest Target { get; set; }
}

/// <summary>
///     What became of a request to convert.
/// </summary>
/// <param name="Queued">The downloads queued, or already queued or converting.</param>
/// <param name="Refused">The downloads that will not be converted, and why.</param>
public record ConversionResponse(List<Guid> Queued, List<ConversionRefusal> Refused);

/// <summary>
///     A device profile, as the page lists it.
/// </summary>
/// <param name="Name">The name it is configured by.</param>
/// <param name="Label">The device's name.</param>
/// <param name="Covers">The model, firmware or version its limits are for.</param>
/// <param name="Source">The maker's document its limits were taken from.</param>
/// <param name="Plays">The formats it plays, and their limits.</param>
public record DeviceProfileResponse(string Name, string Label, string Covers, string Source, IReadOnlyList<PlayableFormat> Plays);

/// <summary>
///     Conversion of finished downloads with ffmpeg, to a chosen format or for a device.
/// </summary>
/// <remarks>
///     Downloads are named by id and each file is the one its download recorded, so the browser never names a path --
///     the same rule the player's routes keep. Where a conversion stands travels with the downloads list, on each row
///     as <c>conversion</c>, so there is nothing here to poll.
/// </remarks>
[Route("api/v{version:apiVersion}/conversions")]
[ApiVersion("0")]
[ApiController]
[Produces("application/json")]
public class ConversionsController : ControllerBase
{
    /// <summary>
    ///     The most downloads one request may name.
    /// </summary>
    public const int MaximumIds = 1000;

    /// <summary>
    ///     The most downloads one preview may name.
    /// </summary>
    public const int MaximumPreviews = 100;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ConversionsController"/> class.
    /// </summary>
    /// <param name="conversionService">The conversion service.</param>
    public ConversionsController(ConversionService conversionService)
    {
        Conversions = conversionService;
    }

    private ConversionService Conversions { get; }

    /// <summary>
    ///     Queues finished downloads for conversion, for the target asked for or the configured one.
    /// </summary>
    /// <remarks>
    ///     A file the target could only be met for by raising its rate, depth or bitrate, or by putting lossy audio in a
    ///     lossless format, is still queued: it is refused when its turn comes, with the reason on its row, as it would
    ///     be for the configured target. Ask for a preview first to see which.
    /// </remarks>
    /// <param name="request">The downloads, and optionally the target.</param>
    /// <returns>The downloads queued, and those refused with why.</returns>
    /// <response code="202">The downloads that can be converted are queued; see <c>refused</c> for the rest.</response>
    /// <response code="400">The body is not a list of download ids, or its target is not one that can be met.</response>
    /// <response code="404">Conversion is off.</response>
    [HttpPost]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ConversionResponse), 202)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(404)]
    public IActionResult Convert([FromBody] ConversionRequest request)
    {
        if (Conversions is null || !Conversions.Enabled)
        {
            return NotFound();
        }

        // a body that did not bind arrives as null rather than as a model error; it is the caller's mistake
        if (request?.Ids is null || request.Ids.Count == 0)
        {
            return BadRequest("Send the downloads to convert as { \"ids\": [ ... ] }");
        }

        if (request.Ids.Count > MaximumIds)
        {
            return BadRequest($"At most {MaximumIds} downloads may be converted in one request");
        }

        var target = Conversions.TargetFor(request.Target, out var problem);

        if (problem is not null)
        {
            return BadRequest(problem);
        }

        // the configured target is read when each file's turn comes; one asked for is held with the file
        var (queued, refused) = Conversions.Enqueue(request.Ids, target: request.Target is null ? null : target);
        return StatusCode(202, new ConversionResponse(queued, refused));
    }

    /// <summary>
    ///     What converting each download would do, without converting anything: its source, lossless or lossy, and the
    ///     copy it would get, or why it would get none.
    /// </summary>
    /// <param name="request">The downloads, and optionally the target.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>One preview per download.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="400">The body is not a list of download ids, names too many, or its target is not one that can be met.</response>
    /// <response code="404">Conversion is off.</response>
    [HttpPost("preview")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(List<ConversionPreview>), 200)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(404)]
    public async Task<IActionResult> PreviewAsync([FromBody] ConversionRequest request, CancellationToken cancellationToken = default)
    {
        if (Conversions is null || !Conversions.Enabled)
        {
            return NotFound();
        }

        if (request?.Ids is null || request.Ids.Count == 0)
        {
            return BadRequest("Send the downloads to preview as { \"ids\": [ ... ] }");
        }

        // a probe per file: a preview is for what a person is about to look at, not for the whole list
        if (request.Ids.Count > MaximumPreviews)
        {
            return BadRequest($"At most {MaximumPreviews} downloads may be previewed in one request");
        }

        var target = Conversions.TargetFor(request.Target, out var problem);

        if (problem is not null)
        {
            return BadRequest(problem);
        }

        return Ok(await Conversions.PreviewAsync(request.Ids, target, cancellationToken));
    }

    /// <summary>
    ///     The device profiles a file can be converted for.
    /// </summary>
    /// <returns>The profiles.</returns>
    /// <response code="200">The request completed successfully.</response>
    [HttpGet("profiles")]
    [Authorize(Policy = AuthPolicy.Any)]
    [ProducesResponseType(typeof(IEnumerable<DeviceProfileResponse>), 200)]
    public IActionResult GetProfiles()
        => Ok(DeviceProfiles.All.Select(p => new DeviceProfileResponse(p.Name, p.Label, p.Covers, p.Source, p.Plays)));
}
