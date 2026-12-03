// <copyright file="Preview.cs" company="Robert S.">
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

namespace slskd.Player.Previews;

using System;

/// <summary>
///     Where a preview stands.
/// </summary>
public enum PreviewState
{
    /// <summary>
    ///     Asking the other user for the file.
    /// </summary>
    Requested,

    /// <summary>
    ///     The other user has queued the request and has not started sending.
    /// </summary>
    Queued,

    /// <summary>
    ///     The first bytes are arriving.
    /// </summary>
    Fetching,

    /// <summary>
    ///     Enough has arrived and is being made into something the browser plays.
    /// </summary>
    Preparing,

    /// <summary>
    ///     Playable.
    /// </summary>
    Ready,

    /// <summary>
    ///     It will not be playable; <see cref="PreviewStatus.Reason"/> says why.
    /// </summary>
    Failed,

    /// <summary>
    ///     Stopped before it was ready: by the caller, by a newer preview, or by a download of the same file.
    /// </summary>
    Cancelled,
}

/// <summary>
///     Why a preview was refused before it started.
/// </summary>
public enum PreviewRefusal
{
    /// <summary>
    ///     Previews are off.
    /// </summary>
    Off,

    /// <summary>
    ///     The request is not one a preview can be made from.
    /// </summary>
    Invalid,

    /// <summary>
    ///     The file is already being downloaded.
    /// </summary>
    Conflict,

    /// <summary>
    ///     Previews cannot be made right now: not connected, or nowhere safe to keep them.
    /// </summary>
    Unavailable,
}

/// <summary>
///     A request for a preview of a file in a search result. The size and what the search said of the file's
///     encoding decide how many bytes are fetched (<see cref="PreviewBudget"/>); none of it names a local path.
/// </summary>
public record PreviewRequest
{
    /// <summary>
    ///     Gets the user the file is on.
    /// </summary>
    public string Username { get; init; }

    /// <summary>
    ///     Gets the file, as the user reported it.
    /// </summary>
    public string Filename { get; init; }

    /// <summary>
    ///     Gets the file's size in bytes, as the search reported it.
    /// </summary>
    public long Size { get; init; }

    /// <summary>
    ///     Gets the file's length in seconds, if the search reported one.
    /// </summary>
    public int? Length { get; init; }

    /// <summary>
    ///     Gets the file's bitrate in kbps, if the search reported one.
    /// </summary>
    public int? BitRate { get; init; }

    /// <summary>
    ///     Gets the file's sample rate in Hz, if the search reported one.
    /// </summary>
    public int? SampleRate { get; init; }

    /// <summary>
    ///     Gets the file's bit depth, if the search reported one.
    /// </summary>
    public int? BitDepth { get; init; }

    /// <summary>
    ///     Gets the encoding the browser plays: <c>opus</c> (the default), <c>aac</c> or <c>mp3</c>, as for the player.
    /// </summary>
    public string Codec { get; init; }
}

/// <summary>
///     What a preview is doing, as the API reports it.
/// </summary>
public record PreviewStatus
{
    /// <summary>
    ///     Gets the preview's id.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    ///     Gets the user the file is on.
    /// </summary>
    public string Username { get; init; }

    /// <summary>
    ///     Gets the file, as the user reported it.
    /// </summary>
    public string Filename { get; init; }

    /// <summary>
    ///     Gets the state.
    /// </summary>
    public PreviewState State { get; init; }

    /// <summary>
    ///     Gets the file's size in bytes.
    /// </summary>
    public long Size { get; init; }

    /// <summary>
    ///     Gets the bytes the preview asks for.
    /// </summary>
    public long Wanted { get; init; }

    /// <summary>
    ///     Gets the bytes that have arrived.
    /// </summary>
    public long Received { get; init; }

    /// <summary>
    ///     Gets the seconds of audio the preview holds, once ready.
    /// </summary>
    public double? Seconds { get; init; }

    /// <summary>
    ///     Gets why it failed or was cancelled, or a note on a preview that is ready with less than was asked for.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    ///     Gets the time the preview was asked for.
    /// </summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>
    ///     Gets the time a finished preview's file will be deleted.
    /// </summary>
    public DateTime? ExpiresAt { get; init; }
}

/// <summary>
///     A preview refused before it started.
/// </summary>
public class PreviewRefusedException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="PreviewRefusedException"/> class.
    /// </summary>
    /// <param name="refusal">Why.</param>
    /// <param name="message">What to tell the caller.</param>
    public PreviewRefusedException(PreviewRefusal refusal, string message)
        : base(message)
    {
        Refusal = refusal;
    }

    /// <summary>
    ///     Gets why.
    /// </summary>
    public PreviewRefusal Refusal { get; }
}
