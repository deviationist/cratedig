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
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
///     Downloads to convert, or files that are not downloads, by the ids <c>POST /conversions/files</c> gave them.
/// </summary>
public class ConversionRequest
{
    /// <summary>
    ///     Gets or sets the downloads, and files that are not downloads, by id.
    /// </summary>
    [Required]
    public List<Guid> Ids { get; set; }

    /// <summary>
    ///     Gets or sets, for files that are not downloads, the folder their copies go in, flat; absent, beside each
    ///     file. An absolute path to a folder that exists. Not used for downloads.
    /// </summary>
    public string Directory { get; set; }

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
///     Files that are not downloads, and folders of them, to register for conversion.
/// </summary>
public class ConversionFilesRequest
{
    /// <summary>
    ///     Gets or sets their absolute paths.
    /// </summary>
    [Required]
    public List<string> Paths { get; set; }
}

/// <summary>
///     A folder chosen in the app for the copies of files that are not downloads.
/// </summary>
public class ConversionFolderRequest
{
    /// <summary>
    ///     Gets or sets its absolute path.
    /// </summary>
    [Required]
    public string Path { get; set; }
}

/// <summary>
///     What became of a request to register files: each file's id, and the paths refused.
/// </summary>
/// <param name="Files">The files registered, a folder's in name order.</param>
/// <param name="Refused">The paths refused, and why.</param>
public record ConversionFilesResponse(List<ConversionFile> Files, List<ConversionFileRefusal> Refused);

/// <summary>
///     A registered file that is not a download, and where its conversion stands.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Path">Its absolute path.</param>
/// <param name="Name">Its name.</param>
/// <param name="Conversion">Where its conversion stands, or null when none was asked for.</param>
/// <param name="OriginalExists">Whether the file is still at its path, as it was when the list was answered.</param>
/// <param name="CopyExists">Whether the copy made is still at its path; null while there is no copy.</param>
public record ConversionFileResponse(Guid Id, string Path, string Name, ConversionStatus Conversion, bool OriginalExists, bool? CopyExists)
{
    /// <summary>
    ///     Gets the file's size in bytes, as it was when it was registered, or null where it could not be read.
    /// </summary>
    public long? Size { get; init; }

    /// <summary>
    ///     The file's entry, with whether its original and its copy are still there.
    /// </summary>
    /// <param name="file">The registered file.</param>
    /// <param name="status">Where its conversion stands, or null.</param>
    /// <returns>The entry.</returns>
    public static ConversionFileResponse Of(ConversionFile file, ConversionStatus status)
        => new(
            file.Id,
            file.Path,
            file.Name,
            status,
            System.IO.File.Exists(file.Path),
            string.IsNullOrEmpty(status?.Output) ? null : System.IO.File.Exists(status.Output))
        {
            Size = file.Size,
        };
}

/// <summary>
///     A format a device plays, and its limits, as the page lists it. Every field is always sent, null where it does
///     not apply or the maker states no limit, so a page can lay the profiles side by side.
/// </summary>
/// <param name="Format">The format, one of <see cref="AudioFormats.Readable"/>.</param>
/// <param name="Lossless">Whether the format is lossless (so has bit depths) or lossy (so has a bitrate range).</param>
/// <param name="SampleRates">The sample rates it plays, in Hz, or null where no limit is stated.</param>
/// <param name="BitDepths">The bit depths it plays, for a lossless format, or null.</param>
/// <param name="MinBitrate">The lowest bitrate it plays, in kbps, for a lossy format, or null.</param>
/// <param name="MaxBitrate">The highest bitrate it plays, in kbps, for a lossy format, or null.</param>
/// <param name="Note">Where a limit is not the maker's own statement, what was chosen and why, or null.</param>
public record PlayableFormatResponse(
    string Format,
    bool Lossless,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] IReadOnlyList<int> SampleRates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] IReadOnlyList<int> BitDepths,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? MinBitrate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? MaxBitrate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string Note)
{
    /// <summary>
    ///     The entry for a profile's format.
    /// </summary>
    /// <param name="playing">The format.</param>
    /// <returns>The entry.</returns>
    public static PlayableFormatResponse From(PlayableFormat playing)
    {
        var lossless = !AudioFormats.IsLossySource(playing.Format);

        return new(
            playing.Format,
            lossless,
            playing.SampleRates,
            lossless ? playing.BitDepths : null,
            lossless ? null : playing.MinBitrate,
            lossless ? null : playing.MaxBitrate,
            playing.Note);
    }
}

/// <summary>
///     A device profile, as the page lists it: the fields the Convert dialog and the Mac app read (<c>name</c>,
///     <c>label</c>, <c>brand</c>, <c>model</c>, <c>covers</c>, <c>source</c>, <c>plays</c>), and the rest of the profile, for a page that shows
///     every device's formats and limits together. Every field is always sent, null where it does not apply.
/// </summary>
/// <param name="Name">The name it is configured by.</param>
/// <param name="Label">The device's name.</param>
/// <param name="Covers">The model, firmware or version its limits are for.</param>
/// <param name="Source">The main maker's document its limits were taken from.</param>
/// <param name="Plays">The formats it plays, and their limits.</param>
/// <param name="Brand">The brand on the product, which device menus group it under; <c>Software</c> for software.</param>
/// <param name="Model">The name shown under its brand in a grouped menu.</param>
/// <param name="Maker">The maker.</param>
/// <param name="Kind"><c>hardware</c> or <c>software</c>.</param>
/// <param name="Sources">Every maker's document its limits were taken from, with the day each was last read.</param>
/// <param name="LosslessTarget">The format a lossless file it cannot play becomes.</param>
/// <param name="LossyTarget">The format a lossy file it cannot play becomes.</param>
/// <param name="MaxChannels">The most channels it plays.</param>
/// <param name="Id3Version">The ID3v2 version tags are written in, in MP3 and AIFF.</param>
/// <param name="MaxArtwork">The largest cover it shows, in pixels on the longer side, or null where none is stated.</param>
/// <param name="JpegArtworkOnly">Whether it shows JPEG covers only.</param>
public record DeviceProfileResponse(
    string Name,
    string Label,
    string Covers,
    string Source,
    IReadOnlyList<PlayableFormatResponse> Plays,
    string Brand,
    string Model,
    string Maker,
    string Kind,
    IReadOnlyList<ProfileSource> Sources,
    string LosslessTarget,
    string LossyTarget,
    int MaxChannels,
    int Id3Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? MaxArtwork,
    bool JpegArtworkOnly)
{
    /// <summary>
    ///     The entry for a profile.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The entry.</returns>
    public static DeviceProfileResponse From(DeviceProfile profile) => new(
        profile.Name,
        profile.Label,
        profile.Covers,
        profile.Source,
        profile.Plays.Select(PlayableFormatResponse.From).ToList(),
        profile.Brand,
        profile.Model,
        profile.Maker,
        profile.Kind,
        profile.Sources,
        profile.LosslessTarget,
        profile.LossyTarget,
        profile.MaxChannels,
        profile.Id3Version,
        profile.MaxArtwork,
        profile.JpegArtworkOnly);
}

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
    /// <param name="conversionFiles">The files that are not downloads registered to be converted.</param>
    /// <param name="desktopApp">The app that started the server, where one gave it a key.</param>
    public ConversionsController(ConversionService conversionService, ConversionFiles conversionFiles = null, DesktopApp desktopApp = null)
    {
        Conversions = conversionService;
        Files = conversionFiles;
        App = desktopApp ?? new DesktopApp();
    }

    private ConversionService Conversions { get; }
    private ConversionFiles Files { get; }
    private DesktopApp App { get; }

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
        problem ??= DirectoryProblem(request.Directory);

        if (problem is not null)
        {
            return BadRequest(problem);
        }

        // the configured target is read when each file's turn comes; one asked for is held with the file
        var (queued, refused) = Conversions.Enqueue(request.Ids, target: request.Target is null ? null : target, directory: request.Directory);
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
        problem ??= DirectoryProblem(request.Directory);

        if (problem is not null)
        {
            return BadRequest(problem);
        }

        return Ok(await Conversions.PreviewAsync(request.Ids, target, request.Directory, cancellationToken));
    }

    /// <summary>
    ///     Registers files that are not downloads, and the audio files in folders, to be converted: each gets an id to
    ///     convert and preview it by. For the Mac app, which sends what was dropped on its window or chosen in its file
    ///     picker; see docs/audio-conversion.md, "Files that are not downloads".
    /// </summary>
    /// <param name="request">The absolute paths.</param>
    /// <returns>The files registered, and the paths refused.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="400">The body names no paths.</response>
    /// <response code="403">The server was started by an app that gave it a key, and this request is not the app's
    /// (<see cref="DesktopApp"/>).</response>
    /// <response code="404">Conversion, or the conversion of files that are not downloads, is off.</response>
    [HttpPost("files")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.AdministratorOnly)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ConversionFilesResponse), 200)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(typeof(string), 403)]
    [ProducesResponseType(404)]
    public IActionResult RegisterFiles([FromBody] ConversionFilesRequest request)
    {
        if (Conversions is null || Files is null || !Conversions.FilesEnabled)
        {
            return NotFound();
        }

        if (!App.Allows(Request))
        {
            return StatusCode(403, "Files to convert are sent by the desktop app: drop them on its window, or choose them in it");
        }

        if (request?.Paths is null || request.Paths.Count == 0)
        {
            return BadRequest("Send the files and folders to convert as { \"paths\": [ ... ] }");
        }

        var (files, refused) = Files.Register(request.Paths, MaximumIds);
        return Ok(new ConversionFilesResponse(files, refused));
    }

    /// <summary>
    ///     Registers a folder chosen in the app for the copies of files that are not downloads. On a server started by an
    ///     app that gave it a key, a conversion or preview names only a folder registered here (<see cref="DesktopApp"/>).
    /// </summary>
    /// <param name="request">The folder's absolute path.</param>
    /// <returns>Nothing.</returns>
    /// <response code="204">The folder is registered.</response>
    /// <response code="400">The path is not an absolute path to a folder that exists.</response>
    /// <response code="403">The server was started by an app that gave it a key, and this request is not the app's.</response>
    /// <response code="404">Conversion, or the conversion of files that are not downloads, is off.</response>
    [HttpPost("folders")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.AdministratorOnly)]
    [Consumes("application/json")]
    [ProducesResponseType(204)]
    [ProducesResponseType(typeof(string), 400)]
    [ProducesResponseType(typeof(string), 403)]
    [ProducesResponseType(404)]
    public IActionResult RegisterFolder([FromBody] ConversionFolderRequest request)
    {
        if (Conversions is null || Files is null || !Conversions.FilesEnabled)
        {
            return NotFound();
        }

        if (!App.Allows(Request))
        {
            return StatusCode(403, "The folder for the copies is chosen in the desktop app");
        }

        return Files.RegisterFolder(request?.Path) is { } problem ? BadRequest(problem) : NoContent();
    }

    /// <summary>
    ///     The files that are not downloads registered to be converted, and where each one's conversion stands.
    /// </summary>
    /// <returns>The files, in the order they were registered.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="404">Conversion, or the conversion of files that are not downloads, is off.</response>
    [HttpGet("files")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(List<ConversionFileResponse>), 200)]
    [ProducesResponseType(404)]
    public IActionResult ListFiles()
    {
        if (Conversions is null || Files is null || !Conversions.FilesEnabled)
        {
            return NotFound();
        }

        return Ok(Files.All().Select(f => ConversionFileResponse.Of(f, Conversions.StatusOf(f.Id))).ToList());
    }

    /// <summary>
    ///     Clears the list of converted files that are not downloads: those whose conversion has ended are forgotten.
    ///     Their copies stay where they are; those still waiting or converting stay on the list.
    /// </summary>
    /// <returns>How many were forgotten.</returns>
    /// <response code="200">The request completed successfully.</response>
    /// <response code="404">Conversion, or the conversion of files that are not downloads, is off.</response>
    [HttpDelete("files")]
    [Authorize(Policy = AuthPolicy.Any, Roles = AuthRole.ReadWriteOrAdministrator)]
    [ProducesResponseType(typeof(int), 200)]
    [ProducesResponseType(404)]
    public IActionResult ClearFiles()
    {
        if (Conversions is null || Files is null || !Conversions.FilesEnabled)
        {
            return NotFound();
        }

        return Ok(Conversions.ForgetEndedFiles());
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
        => Ok(DeviceProfiles.All.Select(DeviceProfileResponse.From));

    // a folder for the copies of files that are not downloads: only where those can be converted, absolute, and there
    private string DirectoryProblem(string directory)
    {
        if (directory is null)
        {
            return null;
        }

        if (!Conversions.FilesEnabled)
        {
            return "A folder for the copies applies to files that are not downloads, which cannot be converted here";
        }

        if (!System.IO.Path.IsPathFullyQualified(directory) || !System.IO.Directory.Exists(directory))
        {
            return $"'{directory}' is not an absolute path to a folder that exists";
        }

        // started by an app that gave a key: only a folder chosen in the app (RegisterFolder)
        if (App.Started && Files?.HasFolder(directory) != true)
        {
            return $"'{directory}' was not chosen in the desktop app: choose the folder for the copies there";
        }

        return null;
    }
}
