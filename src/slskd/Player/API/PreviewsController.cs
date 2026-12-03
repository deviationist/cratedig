// <copyright file="PreviewsController.cs" company="Robert S.">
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

namespace slskd.Player.API;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using slskd.Player.Previews;

/// <summary>
///     Previews: the first seconds of a file in a search result, fetched from the user who has it and played by the
///     player before anything is downloaded.
/// </summary>
/// <remarks>
///     <para>
///         Starting one asks another user for the file, so it needs read/write access, as a download does. The
///         audio is fetched by the player's <c>&lt;audio&gt;</c>, which cannot send an Authorization header, so it is
///         admitted by the player's <see cref="StreamTickets">stream ticket</see>, as a download's audio is.
///     </para>
///     <para>
///         A preview is named by the id it was given when it started. Nothing a caller sends names a local path: the
///         bytes are kept under a name made from that id, in the preview directory.
///     </para>
/// </remarks>
[Route("api/v{version:apiVersion}/player/previews")]
[ApiVersion("0")]
[Produces("application/json")]
public class PreviewsController : ControllerBase
{
    /// <summary>
    ///     The longest a status request is held with <c>wait</c>.
    /// </summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(25);

    /// <summary>
    ///     Initializes a new instance of the <see cref="PreviewsController"/> class.
    /// </summary>
    /// <param name="previews">The preview service.</param>
    /// <param name="tickets">The stream tickets.</param>
    public PreviewsController(PreviewService previews, StreamTickets tickets)
    {
        Previews = previews;
        Tickets = tickets;
    }

    private PreviewService Previews { get; }
    private StreamTickets Tickets { get; }

    /// <summary>
    ///     Starts a preview of a file in a search result, or returns the one already made or under way for it.
    /// </summary>
    /// <param name="request">The file, as the search reported it, and the encoding the browser plays.</param>
    /// <returns>Where the preview stands.</returns>
    /// <response code="202">Started, or already under way; poll its status.</response>
    /// <response code="400">The request names no file, or not an audio file the player reads.</response>
    /// <response code="404">Previews are off.</response>
    /// <response code="409">The file is already being downloaded.</response>
    /// <response code="503">Not connected to the Soulseek network, or nowhere safe to keep previews.</response>
    [HttpPost]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(PreviewStatus), 202)]
    public IActionResult Start([FromBody] PreviewRequest request)
    {
        try
        {
            return StatusCode(202, Previews.Start(request));
        }
        catch (PreviewRefusedException ex)
        {
            return ex.Refusal switch
            {
                PreviewRefusal.Off => NotFound(),
                PreviewRefusal.Invalid => BadRequest(ex.Message),
                PreviewRefusal.Conflict => Conflict(ex.Message),
                _ => StatusCode(503, ex.Message),
            };
        }
    }

    /// <summary>
    ///     Where a preview stands.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <param name="wait">Seconds to hold the request until the preview is ready, has failed or was cancelled (at most 25).</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The status.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="404">No such preview, or it has expired.</response>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthPolicy.Any)]
    [ProducesResponseType(typeof(PreviewStatus), 200)]
    public async Task<IActionResult> GetAsync([FromRoute] Guid id, [FromQuery] int wait = 0, CancellationToken cancellationToken = default)
    {
        if (!Previews.Enabled)
        {
            return NotFound();
        }

        var status = wait > 0
            ? await Previews.WaitAsync(id, TimeSpan.FromSeconds(Math.Min(wait, MaxWait.TotalSeconds)), cancellationToken)
            : Previews.Find(id);

        return status is null ? NotFound() : Ok(status);
    }

    /// <summary>
    ///     Stops a preview if it is still under way, and deletes it.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <returns>The operation context.</returns>
    /// <response code="204">Stopped and deleted.</response>
    /// <response code="404">No such preview.</response>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    public async Task<IActionResult> CancelAsync([FromRoute] Guid id)
        => await Previews.CancelAsync(id) ? NoContent() : NotFound();

    /// <summary>
    ///     A ready preview's audio, honouring byte ranges.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <param name="ticket">A stream ticket, from the player's ticket route.</param>
    /// <returns>The audio.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="206">A range of the audio.</response>
    /// <response code="403">The ticket was not issued here, or has expired.</response>
    /// <response code="404">No such preview, or it failed, was cancelled or has expired.</response>
    /// <response code="409">Not ready yet; ask again shortly.</response>
    [HttpGet("{id:guid}/audio")]
    [AllowAnonymous]
    public IActionResult GetAudio([FromRoute] Guid id, [FromQuery] string ticket)
    {
        if (!Previews.Enabled)
        {
            return NotFound();
        }

        // checked before the preview is looked up, so a bad ticket learns nothing about which ids exist
        if (!Tickets.Admits(ticket))
        {
            return StatusCode(403, "The ticket is not one this server issued, or it has expired");
        }

        var (status, path, contentType) = Previews.Audio(id);

        if (status is null || status.State is PreviewState.Failed or PreviewState.Cancelled)
        {
            return NotFound(status?.Reason);
        }

        if (path is null)
        {
            return Conflict("The preview is not ready yet");
        }

        var info = new FileInfo(path);

        Response.Headers.CacheControl = "private, max-age=300";

        return PhysicalFile(
            path,
            contentType,
            lastModified: info.LastWriteTimeUtc,
            entityTag: new EntityTagHeaderValue("\"" + id.ToString("N") + "\""),
            enableRangeProcessing: true);
    }
}
