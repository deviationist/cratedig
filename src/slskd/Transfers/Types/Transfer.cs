// <copyright file="Transfer.cs" company="JP Dillingham">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) JP Dillingham.
//   │ Copyright (c) 2026 Robert S.
//   │ Modified: where a download's file now is, its play length, its analysis and its conversion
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
//   │ SPDX-FileCopyrightText: JP Dillingham
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd.Transfers;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using Soulseek;

/// <summary>
///     A file Transfer between network peers.
/// </summary>
public class Transfer
{
    /// <summary>
    ///     Gets the associated <see cref="Batch.Id"/>, if one was specified when the Transfer was created.
    /// </summary>
    public Guid? BatchId { get; init; } = null;

    /// <summary>
    ///     Gets the unique identifier for the Transfer.
    /// </summary>
    [Key]
    public Guid Id { get; init; }

    /// <summary>
    ///     Gets the remote username associated with the Transfer.
    /// </summary>
    public string Username { get; init; }

    /// <summary>
    ///     Gets the Transfer direction (Upload, Download).
    /// </summary>
    public TransferDirection Direction { get; init; }

    /// <summary>
    ///     Gets the remote filename of the file.
    /// </summary>
    /// <remarks>
    ///     Exactly as it appeared in the originating Search, Browse, or file directory contents response.
    /// </remarks>
    public string Filename { get; init; }

    /// <summary>
    ///     Gets or sets the fully qualified path of this transfer's bytes on the local filesystem, or
    ///     null if they are not (or are no longer known to be) there.
    /// </summary>
    /// <remarks>
    ///     Where the bytes are *now*, not where they will end up: it is the incomplete file while the
    ///     download is running or after it was cancelled, and the final file once it has been moved. Set
    ///     for downloads only.
    ///
    ///     Recorded at each of those two moments because they are the only moments the path is known.
    ///     The destination subdirectory is derived from options that may since have changed and a name
    ///     collision may have renamed the file, so deriving either path after the fact would be a guess
    ///     -- and a guess is not something to hand to a delete.
    /// </remarks>
    public string LocalFilename { get; set; } = null;

    /// <summary>
    ///     Gets or sets the remote size of the file.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    ///     Gets or sets the state of the Transfer.
    /// </summary>
    public TransferStates State { get; set; } = TransferStates.None;

    /// <summary>
    ///     Gets or sets the string representation of the transfer <see cref="State"/>.
    /// </summary>
    /// <remarks>
    ///     This is a hack to get the string into the database. *DO NOT* use this property in code
    ///     and especially **DO NOT** set the value. The getter and setter can't be protected because
    ///     EF Core needs them to be public.
    /// </remarks>
    [Obsolete("Use State isntead; this is a hack for EF")]
    [JsonIgnore]
    public string StateDescription { get; set; }

    /// <summary>
    ///     Gets or sets the time at which the Transfer was requested from the remote peer.
    /// </summary>
    public DateTime RequestedAt { get; set; }

    /// <summary>
    ///     Gets or sets the time at which the Transfer was enqueued, or null if the Transfer has not yet been enqueued.
    /// </summary>
    /// <remarks>
    ///     For downloads, this is the time at which the remote peer responded to our enqueue request. For uploads this
    ///     is the time at which the transfer was made available for scheduling by the upload queue, after we have
    ///     responded to the remote peer's request to enqueue.
    /// </remarks>
    public DateTime? EnqueuedAt { get; set; }

    /// <summary>
    ///     Gets or sets the time at which the Transfer connection was established and data transfer began, or null if the
    ///     Transfer has not yet been started.
    /// </summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>
    ///     Gets or sets the time at which the Transfer ended, or null if the Transfer has not yet started or is still in progress.
    /// </summary>
    /// <remarks>
    ///     Guaranteed to be set for transfers in a terminal state.
    /// </remarks>
    public DateTime? EndedAt { get; set; }

    /// <summary>
    ///     Gets or sets the number of bytes transferred.
    /// </summary>
    public long BytesTransferred { get; set; }

    /// <summary>
    ///     Gets or sets the average speed of the Transfer over the duration.
    /// </summary>
    public double AverageSpeed { get; set; }

    /// <summary>
    ///     Gets or sets the current place in line in the remote peer's queue, if place has been requested.
    /// </summary>
    /// <remarks>
    ///     May be wildly innacurate to the point of uselessness.
    /// </remarks>
    public int? PlaceInQueue { get; set; }

    /// <summary>
    ///     Gets or sets the associated Exception, if the Transfer did not end successfully, or null if it did.
    /// </summary>
    public string Exception { get; set; }

    /// <summary>
    ///     Gets or sets the number of attempts.  Incremented each time the Transfer is retried.
    /// </summary>
    /// <remarks>
    ///     Applicable to downloads only.
    /// </remarks>
    public int Attempts { get; set; } = 0;

    /// <summary>
    ///     Gets or sets the time at which the next retry attempt will be made, if applicable.
    /// </summary>
    public DateTime? NextAttemptAt { get; set; } = null;

    /// <summary>
    ///     Gets or sets a value indicating whether the Transfer has been removed from the UI.
    /// </summary>
    public bool Removed { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the file this download produced is still on disk, or null where
    ///     the question does not apply or was not asked.
    /// </summary>
    /// <remarks>
    ///     Not persisted, and not derivable from anything that is: the record keeps the path it wrote whether or not
    ///     anything is still there. Filled in when a list is served, so a row that cannot be fetched can say so
    ///     before anyone clicks it.
    /// </remarks>
    [NotMapped]
    public bool? LocalFileExists { get; set; }

    /// <summary>
    ///     Gets or sets how long the audio in the file this download produced plays for, in whole seconds, or null
    ///     where that is not known.
    /// </summary>
    /// <remarks>
    ///     Not persisted: it is read from the file, and only once the file is complete and still there. Null for a
    ///     file that is not audio, and for one not measured yet -- the measurement runs in the background, so a
    ///     download that has just finished gains its length a poll or two later. See
    ///     <see cref="DownloadFileDuration"/>.
    /// </remarks>
    [NotMapped]
    public int? Length { get; set; }

    /// <summary>
    ///     Gets or sets the tempo measured for the file this download produced, in beats per minute, or null where
    ///     none is known.
    /// </summary>
    /// <remarks>
    ///     Not persisted here: the analysis is the <see cref="slskd.Player.AnalysisStore"/>'s, and this is its tempo
    ///     read back when a list is served. Null for a download not analysed yet, one analysed without the tempo
    ///     helper, and one where no beat was found. Listing never measures anything.
    /// </remarks>
    [NotMapped]
    public double? Bpm { get; set; }

    /// <summary>
    ///     Gets or sets the lowest tempo among the segments of the tempo in <see cref="Bpm"/>, or null where that
    ///     tempo is constant, has fewer than two segments, or is absent.
    /// </summary>
    [NotMapped]
    public double? BpmLow { get; set; }

    /// <summary>
    ///     Gets or sets the highest tempo among the segments, set with <see cref="BpmLow"/>. The page marks a tempo
    ///     as changing only where the two differ at the two decimals it shows.
    /// </summary>
    [NotMapped]
    public double? BpmHigh { get; set; }

    /// <summary>
    ///     Gets or sets the tempo the file this download produced holds in its own BPM tag, or null where it holds none
    ///     or has not been read yet.
    /// </summary>
    /// <remarks>
    ///     Not persisted: read from the file in the background and kept in memory (see
    ///     <see cref="DownloadFileBpm"/>), like <see cref="Length"/>.
    /// </remarks>
    [NotMapped]
    public double? BpmTag { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the tag in <see cref="BpmTag"/> is a measurement: a
    ///     <c>BPM_MEASURED</c> marker beside it agrees with it. Null where there is no tag.
    /// </summary>
    [NotMapped]
    public bool? BpmTagMeasured { get; set; }

    /// <summary>
    ///     Gets or sets which tempo the list shows for this download: <c>tag</c> (<see cref="BpmTag"/>) or
    ///     <c>measured</c> (<see cref="Bpm"/>), or null where there is neither.
    /// </summary>
    /// <remarks>
    ///     The file's own tag wins; the measured tempo is shown only where the file has none, or where the tag is the
    ///     measurement itself, written by cratedig (see <see cref="slskd.Player.FileBpm.Shown"/>).
    /// </remarks>
    [NotMapped]
    public string BpmFrom { get; set; }

    /// <summary>
    ///     Gets or sets the <see cref="slskd.Search.Search.Id"/> this download was started from, or null where
    ///     it did not come from a search.
    /// </summary>
    /// <remarks>
    ///     Not persisted here: the association is the Batch's, and this is it read back. Filled in when a list is
    ///     served, so a row can say where it came from without the caller resolving a batch per row.
    /// </remarks>
    [NotMapped]
    public Guid? SearchId { get; set; }

    /// <summary>
    ///     Gets or sets the verdict of the analysis kept for the file this download produced, or null where none is
    ///     kept.
    /// </summary>
    /// <remarks>
    ///     Not persisted here: the analysis is the <see cref="slskd.Player.AnalysisStore"/>'s, and this is its verdict
    ///     read back. Filled in when a list is served, so a row draws its badge without asking for it.
    /// </remarks>
    [NotMapped]
    public slskd.Player.AnalysisVerdict Analysis { get; set; }

    /// <summary>
    ///     Gets or sets where the conversion of the file this download produced stands, or null where none has been
    ///     asked for since the application started.
    /// </summary>
    /// <remarks>
    ///     Not persisted: it is the <see cref="slskd.Transfers.Conversion.ConversionService"/>'s, held in memory, and
    ///     this is it read back. Filled in when a list is served, so a row shows its conversion without asking.
    /// </remarks>
    [NotMapped]
    public slskd.Transfers.Conversion.ConversionStatus Conversion { get; set; }

    /// <summary>
    ///     Gets or sets each conversion that replaced the file this download produced, oldest first: empty where none
    ///     has, and null where it was not asked for.
    /// </summary>
    /// <remarks>
    ///     Not persisted here: the steps are the <see cref="slskd.Transfers.Conversion.ConversionHistory"/>'s, and this is
    ///     them read back. Filled in when the downloads list is served, so a row can name the file it is now, and the
    ///     first step's <c>from</c> names what was downloaded.
    /// </remarks>
    [NotMapped]
    public IReadOnlyList<slskd.Transfers.Conversion.ConversionHistoryStep> ConversionHistory { get; set; }

    /// <summary>
    ///     Gets or sets this download's latest send to each destination: empty where it was never sent, and null where
    ///     Send is off or it was not asked for.
    /// </summary>
    /// <remarks>
    ///     Not persisted here: the sends are the <see cref="slskd.Transfers.Send.SendService"/>'s, and this is them read
    ///     back. Filled in when the downloads list is served, so a row shows where it was sent without asking.
    /// </remarks>
    [NotMapped]
    public IReadOnlyList<slskd.Transfers.Send.SendStatus> Sends { get; set; }

    /// <summary>
    ///     Gets or sets the text of the search this download was started from, as it was at the time.
    /// </summary>
    /// <remarks>
    ///     Recorded on the Batch rather than resolved through <see cref="SearchId"/>, so it survives the search
    ///     being deleted or pruned. The id may therefore point at a search that no longer exists while this still
    ///     says what was searched for -- which is the answer the question wanted; the link is the convenience.
    /// </remarks>
    [NotMapped]
    public string SearchText { get; set; }

    [NotMapped]
    public long BytesRemaining => Size - BytesTransferred;
    [NotMapped]
    public TimeSpan? ElapsedTime => StartedAt == null ? null : (EndedAt ?? DateTime.UtcNow) - StartedAt.Value;
    [NotMapped]
    public double PercentComplete => Size == 0 ? 0 : (BytesTransferred / (double)Size) * 100;
    [NotMapped]
    public TimeSpan? RemainingTime => AverageSpeed == 0 ? null : TimeSpan.FromSeconds(BytesRemaining / AverageSpeed);
}