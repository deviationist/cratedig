// <copyright file="SendController.cs" company="Robert S.">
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

namespace slskd.Transfers.Send.API;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
///     Downloads to send, and where.
/// </summary>
public class SendRequest
{
    /// <summary>
    ///     Gets or sets the downloads, each with the name it is to have at the destination (extension included; absent,
    ///     its own).
    /// </summary>
    public List<SendRequestItem> Items { get; set; }

    /// <summary>
    ///     Gets or sets the downloads by id alone, each under its own name: the short form of <see cref="Items"/>.
    /// </summary>
    public List<Guid> Ids { get; set; }

    /// <summary>
    ///     Gets or sets the destinations' names.
    /// </summary>
    public List<string> Destinations { get; set; }

    /// <summary>
    ///     Gets or sets what becomes of the download's file, <c>copy</c> or <c>move</c>, where a destination offers it;
    ///     absent, each destination's default.
    /// </summary>
    public string Mode { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether a different file with a name may be replaced, where a destination
    ///     offers it.
    /// </summary>
    public bool Replace { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether each download's row is removed once it is sent; absent, each
    ///     destination's default.
    /// </summary>
    public bool? RemoveRow { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether a download already sent to a destination is sent again.
    /// </summary>
    public bool Again { get; set; }
}

/// <summary>
///     A send queued again, optionally with another name, or allowed to replace a different file with its name.
/// </summary>
public class SendRetryRequest
{
    /// <summary>
    ///     Gets or sets the name it is to have now, extension included; absent, the one it had.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether a different file with the name may be replaced; absent, as before.
    /// </summary>
    public bool? Replace { get; set; }
}

/// <summary>
///     Downloads to suggest names for, from their tags.
/// </summary>
public class SendSuggestRequest
{
    /// <summary>
    ///     Gets or sets the downloads.
    /// </summary>
    public List<Guid> Ids { get; set; }
}

/// <summary>
///     What became of a request to send.
/// </summary>
/// <param name="Queued">The sends queued, or already queued.</param>
/// <param name="Refused">The downloads that will not be sent to a destination, and why.</param>
public record SendResponse(List<SendQueued> Queued, List<SendRefusal> Refused);

/// <summary>
///     What a destination offers a send, as the Send dialog reads it to show only what applies.
/// </summary>
/// <param name="Names">Whether a send may name the file.</param>
/// <param name="Modes">What a send may do with the download's file; the first is the default.</param>
/// <param name="Replace">Whether a send may replace a different file with its name.</param>
/// <param name="Formats">The extensions taken as they are, or null for any.</param>
/// <param name="MaxBatch">The most files taken in one go.</param>
public record SendCapabilitiesResponse(bool Names, IReadOnlyList<string> Modes, bool Replace, IReadOnlyList<string> Formats, int MaxBatch);

/// <summary>
///     A destination, as the Send dialog lists it.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Label">The name shown.</param>
/// <param name="Connector">Its connector's kind.</param>
/// <param name="Ready">Whether it can take files now.</param>
/// <param name="Reason">Why not, when it cannot.</param>
/// <param name="Convert">The device profile files are converted for first, or null.</param>
/// <param name="OnCompletion">Whether each download is sent here as it finishes.</param>
/// <param name="RemoveRow">Whether a sent download's row is removed, unless a send says otherwise.</param>
/// <param name="Capabilities">What it offers a send.</param>
public record SendDestinationResponse(
    string Name,
    string Label,
    string Connector,
    bool Ready,
    string Reason,
    string Convert,
    bool OnCompletion,
    bool RemoveRow,
    SendCapabilitiesResponse Capabilities);

/// <summary>
///     Send: finished downloads sent on to named destinations. See docs/send.md.
/// </summary>
/// <remarks>
///     Downloads are named by id and each file is the one its download recorded, so the browser never names a path.
///     A request queues and answers at once; the delivery runs on the server, and where each send stands is read
///     back from <c>GET /send</c>, or from the downloads list, where each row carries <c>sends</c>.
/// </remarks>
[Route("api/v{version:apiVersion}/send")]
[ApiVersion("0")]
[ApiController]
[Produces("application/json")]
public class SendController : ControllerBase
{
    /// <summary>
    ///     The most downloads one request may name.
    /// </summary>
    public const int MaximumIds = 1000;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SendController"/> class.
    /// </summary>
    /// <param name="sendService">The send service.</param>
    public SendController(SendService sendService)
    {
        Sends = sendService;
    }

    private SendService Sends { get; }

    /// <summary>
    ///     The destinations configured: what each offers, and whether it can take files now.
    /// </summary>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The destinations.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="404">Send is off.</response>
    [HttpGet("destinations")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(List<SendDestinationResponse>), 200)]
    [ProducesResponseType(404)]
    public async Task<IActionResult> Destinations(CancellationToken cancellationToken = default)
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        var all = await Sends.DestinationsAsync(cancellationToken);

        return Ok(all.Select(each =>
        {
            var (resolved, readiness) = each;
            var d = resolved.Destination;
            var c = resolved.Capabilities;

            return new SendDestinationResponse(
                d.Name,
                d.Label,
                d.Connector,
                resolved.Usable && readiness.Ready,
                resolved.Usable ? readiness.Reason : c.Reason,
                d.Convert,
                d.OnCompletion,
                d.RemoveRow,
                new SendCapabilitiesResponse(c.Names, c.Modes, c.Replace, c.Formats, c.MaxBatch));
        }).ToList());
    }

    /// <summary>
    ///     Queues finished downloads to be sent to destinations, and answers at once: the files go on the server.
    /// </summary>
    /// <param name="request">The downloads, the destinations and the choices.</param>
    /// <returns>The sends queued, and the downloads refused with why.</returns>
    /// <response code="202">The downloads that can be sent are queued; see <c>refused</c> for the rest.</response>
    /// <response code="400">No downloads, too many, no destinations, or a mode that is not copy or move.</response>
    /// <response code="404">Send is off.</response>
    [HttpPost]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(SendResponse), 202)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(404)]
    public IActionResult Send([FromBody] SendRequest request)
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        var items = (request?.Items ?? [])
            .Concat((request?.Ids ?? []).Select(id => new SendRequestItem(id)))
            .Where(i => i is not null)
            .ToList();

        if (items.Count == 0)
        {
            return BadRequest("Send the downloads as { \"items\": [ { \"id\": ..., \"name\": ... } ] } or { \"ids\": [ ... ] }");
        }

        if (items.Count > MaximumIds)
        {
            return BadRequest($"At most {MaximumIds} downloads may be sent in one request");
        }

        if (request.Destinations is not { Count: > 0 })
        {
            return BadRequest("Name the destinations as { \"destinations\": [ ... ] }");
        }

        var choices = new SendChoices
        {
            Mode = request.Mode?.Trim().ToLowerInvariant(),
            Replace = request.Replace,
            RemoveRow = request.RemoveRow,
            Again = request.Again,
        };

        if (SendService.Problem(choices) is { } problem)
        {
            return BadRequest(problem);
        }

        var (queued, refused) = Sends.Enqueue(items, request.Destinations, choices);
        return StatusCode(202, new SendResponse(queued, refused));
    }

    /// <summary>
    ///     A name for each download built from its file's own tags (<c>Artist - Title</c>), with the tags it was built
    ///     from, or why there is none. Reads tags; writes nothing.
    /// </summary>
    /// <param name="request">The downloads.</param>
    /// <returns>One suggestion per download.</returns>
    /// <response code="200">Each download's suggestion, or the reason it has none.</response>
    /// <response code="400">No downloads, or too many.</response>
    /// <response code="404">Send is off.</response>
    [HttpPost("suggest")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(List<SendNameSuggestion>), 200)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(404)]
    public IActionResult Suggest([FromBody] SendSuggestRequest request)
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        var ids = request?.Ids ?? [];

        if (ids.Count == 0)
        {
            return BadRequest("Name the downloads as { \"ids\": [ ... ] }");
        }

        if (ids.Count > MaximumIds)
        {
            return BadRequest($"At most {MaximumIds} downloads may be named in one request");
        }

        return Ok(Sends.SuggestNames(ids));
    }

    /// <summary>
    ///     The sends not ended, and those ended in the last hour, with where each stands.
    /// </summary>
    /// <returns>The sends.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="404">Send is off.</response>
    [HttpGet]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(List<SendStatus>), 200)]
    [ProducesResponseType(404)]
    public IActionResult List()
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        return Ok(Sends.Recent());
    }

    /// <summary>
    ///     Queues an ended send again, from the start: with another name, or allowed to replace the different file
    ///     that has its name.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <param name="request">The new name or choice; absent, as before.</param>
    /// <returns>The send, queued.</returns>
    /// <response code="200">The send is queued again.</response>
    /// <response code="400">The name cannot be used.</response>
    /// <response code="404">Send is off, or there is no such send.</response>
    /// <response code="409">The send has not ended.</response>
    [HttpPost("{id:long}/retry")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(SendStatus), 200)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(404)]
    [ProducesResponseType(typeof(string), 409)]
    public IActionResult Retry([FromRoute] long id, [FromBody] SendRetryRequest request = null)
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        var status = Sends.Retry(id, request?.Name, request?.Replace, out var problem);

        if (status is not null)
        {
            return Ok(status);
        }

        return problem switch
        {
            "there is no such send" => NotFound(),
            "it has not ended" => Conflict("The send has not ended"),
            _ => BadRequest(problem),
        };
    }

    /// <summary>
    ///     Cancels a send that has not started.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <returns>Nothing.</returns>
    /// <response code="204">The send is cancelled.</response>
    /// <response code="404">Send is off, or there is no such send.</response>
    /// <response code="409">The send has started or ended.</response>
    [HttpDelete("{id:long}")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(204)]
    [ProducesResponseType(404)]
    [ProducesResponseType(typeof(string), 409)]
    public IActionResult Cancel([FromRoute] long id)
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        if (Sends.Cancel(id))
        {
            return NoContent();
        }

        return Sends.Find(id) is null ? NotFound() : Conflict("The send has started or ended, and cannot be cancelled");
    }

    /// <summary>
    ///     Asks every destination with sends waiting again now: for a caller that knows one has become ready.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <response code="204">The destinations are being asked.</response>
    /// <response code="404">Send is off.</response>
    [HttpPost("check")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(204)]
    [ProducesResponseType(404)]
    public IActionResult Check()
    {
        if (Sends is null || !Sends.Enabled)
        {
            return NotFound();
        }

        Sends.CheckNow();
        return NoContent();
    }
}
