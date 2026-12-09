// <copyright file="SendModel.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
///     The states a send goes through, as the API names them.
/// </summary>
public static class SendStates
{
    /// <summary>Waiting for its turn, or for its next attempt after a failure.</summary>
    public const string Queued = "queued";

    /// <summary>The destination is not ready (its folder is not there, its program is open); costs no attempt.</summary>
    public const string Waiting = "waiting";

    /// <summary>Being converted, where the destination asks for it, and delivered.</summary>
    public const string Sending = "sending";

    /// <summary>Delivered, or found at the destination already (see <see cref="SendStatus.Already"/>).</summary>
    public const string Sent = "sent";

    /// <summary>Will not work as asked; the reason says why, and a retry with another name or choice may.</summary>
    public const string Refused = "refused";

    /// <summary>Failed after every attempt; a retry starts again.</summary>
    public const string Failed = "failed";

    /// <summary>Cancelled before it started.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>The states a send can be left in: retried, but not cancelled.</summary>
    public static readonly IReadOnlySet<string> Ended = new HashSet<string> { Sent, Refused, Failed, Cancelled };

    /// <summary>The states of a send that has not started yet, and so can be cancelled.</summary>
    public static readonly IReadOnlySet<string> Pending = new HashSet<string> { Queued, Waiting };
}

/// <summary>
///     What a send does with the file it delivers. Which of these a destination offers is its connector's to say
///     (<see cref="SendCapabilities.Modes"/>).
/// </summary>
public static class SendModes
{
    /// <summary>The download keeps its file.</summary>
    public const string Copy = "copy";

    /// <summary>The download's file is removed once the destination holds it.</summary>
    public const string Move = "move";
}

/// <summary>
///     Kinds of answer a connector gives for one item.
/// </summary>
public static class SendResultKinds
{
    /// <summary>Delivered.</summary>
    public const string Sent = "sent";

    /// <summary>The destination holds this file already; nothing was written.</summary>
    public const string Already = "already";

    /// <summary>The destination is not ready after all; tried again later, at no cost.</summary>
    public const string Waiting = "waiting";

    /// <summary>Will never work as asked: tried no more until someone changes something.</summary>
    public const string Refused = "refused";

    /// <summary>Might work later: tried again after a delay, a few times.</summary>
    public const string Failed = "failed";
}

/// <summary>
///     Codes a page can act on, beside the reason in words.
/// </summary>
public static class SendCodes
{
    /// <summary>A different file already has the name: the page offers another name, or replacing it.</summary>
    public const string Exists = "exists";

    /// <summary>The file to send is gone, or never finished.</summary>
    public const string Gone = "gone";

    /// <summary>The destination does not take this kind of file, and converts nothing first.</summary>
    public const string Format = "format";

    /// <summary>The destination is not configured, or its connector is not in this build.</summary>
    public const string Destination = "destination";

    /// <summary>Sent to the destination before: sent again only when asked to.</summary>
    public const string Sent = "sent";
}

/// <summary>
///     A destination: a connector configured, with its name and what is done before a file goes.
/// </summary>
/// <param name="Name">The name it is configured and asked for by.</param>
/// <param name="Label">The name a page shows.</param>
/// <param name="Connector">The connector's kind.</param>
/// <param name="Convert">The device profile a file is converted for first, or null.</param>
/// <param name="OnCompletion">Whether each download is sent here as it finishes.</param>
/// <param name="RemoveRow">Whether a download's row is removed once it has been sent here, unless a send says otherwise.</param>
/// <param name="Settings">The connector's own settings, which the connector checks; keys compared without case.</param>
public record SendDestination(
    string Name,
    string Label,
    string Connector,
    string Convert,
    bool OnCompletion,
    bool RemoveRow,
    IReadOnlyDictionary<string, string> Settings)
{
    /// <summary>
    ///     One of the connector's settings, or null.
    /// </summary>
    /// <param name="key">The setting's name.</param>
    /// <returns>Its value, or null.</returns>
    public string Setting(string key) => Settings is not null && Settings.TryGetValue(key, out var value) ? value : null;
}

/// <summary>
///     What a connector does for a destination: what a page may offer, and what the core may ask of it.
/// </summary>
public record SendCapabilities
{
    /// <summary>
    ///     Gets a value indicating whether the destination can be used at all on this machine and in this build.
    /// </summary>
    public bool Available { get; init; } = true;

    /// <summary>
    ///     Gets why not, when it cannot.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    ///     Gets the file extensions taken as they are, with their dots, or null for any. A file of another kind is
    ///     refused unless the destination converts first.
    /// </summary>
    public IReadOnlyList<string> Formats { get; init; }

    /// <summary>
    ///     Gets the most items the connector takes in one go: a folder takes one, a library may take many in one
    ///     write.
    /// </summary>
    public int MaxBatch { get; init; } = 1;

    /// <summary>
    ///     Gets a value indicating whether a send may name the file at the destination.
    /// </summary>
    public bool Names { get; init; }

    /// <summary>
    ///     Gets what a send may do with the download's file, one of <see cref="SendModes"/> each; the first is the
    ///     destination's default.
    /// </summary>
    public IReadOnlyList<string> Modes { get; init; } = [SendModes.Copy];

    /// <summary>
    ///     Gets a value indicating whether a send may replace a different file that has its name.
    /// </summary>
    public bool Replace { get; init; }
}

/// <summary>
///     Whether a destination can take files now.
/// </summary>
/// <param name="Ready">Whether it can.</param>
/// <param name="Reason">Why not, in words a user can act on; null when it can.</param>
public record SendReadiness(bool Ready, string Reason)
{
    /// <summary>Gets the answer for a destination that can take files now.</summary>
    public static SendReadiness Yes { get; } = new(true, null);

    /// <summary>
    ///     The answer for a destination that cannot yet.
    /// </summary>
    /// <param name="reason">Why, in words a user can act on.</param>
    /// <returns>The answer.</returns>
    public static SendReadiness Wait(string reason) => new(false, reason);
}

/// <summary>
///     One file for a connector to deliver.
/// </summary>
/// <remarks>
///     The connector is never told where the file came from (the peer, the peer's path): a destination gets the file
///     and the name it is to have.
/// </remarks>
public record SendItem
{
    /// <summary>Gets the send's id.</summary>
    public long SendId { get; init; }

    /// <summary>Gets the download's id.</summary>
    public Guid DownloadId { get; init; }

    /// <summary>Gets the file to deliver: the download's own, or the copy converted for the destination.</summary>
    public string Path { get; init; }

    /// <summary>Gets its size in bytes, as it was when the send started.</summary>
    public long Size { get; init; }

    /// <summary>Gets the name it is to have at the destination, extension included.</summary>
    public string Name { get; init; }

    /// <summary>Gets what becomes of the download's file: one of the connector's <see cref="SendCapabilities.Modes"/>.</summary>
    public string Mode { get; init; } = SendModes.Copy;

    /// <summary>Gets a value indicating whether a different file with the name may be replaced.</summary>
    public bool Replace { get; init; }

    /// <summary>Gets a value indicating whether the user asked to send this again.</summary>
    public bool Again { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Path"/> is a copy converted for the destination.</summary>
    public bool Converted { get; init; }

    /// <summary>
    ///     Gets what removes the download's own file, for a connector that has delivered with
    ///     <see cref="SendModes.Move"/>: through slskd's file service, which deletes only inside its own directories.
    ///     Answers null when the file is gone, or why it could not be removed.
    /// </summary>
    public Func<CancellationToken, Task<string>> RemoveOriginal { get; init; }
}

/// <summary>
///     How far a delivery has got.
/// </summary>
/// <param name="SendId">The send.</param>
/// <param name="Fraction">From 0 to 1.</param>
public record SendProgress(long SendId, double Fraction);

/// <summary>
///     A connector's answer for one item.
/// </summary>
/// <param name="Kind">One of <see cref="SendResultKinds"/>.</param>
/// <param name="Reason">What happened, in words; for a refusal or a failure, why.</param>
public record SendResult(string Kind, string Reason)
{
    /// <summary>Gets a code a page can act on, one of <see cref="SendCodes"/>, or null.</summary>
    public string Code { get; init; }

    /// <summary>Gets where the file is now at the destination: a path, or the destination's own id for it.</summary>
    public string Ref { get; init; }

    /// <summary>Gets the name it landed under.</summary>
    public string Name { get; init; }

    /// <summary>Gets a value indicating whether the download's own file was removed (a move).</summary>
    public bool OriginalRemoved { get; init; }

    /// <summary>The answer for an item delivered.</summary>
    /// <param name="reference">Where it is now.</param>
    /// <param name="name">The name it landed under.</param>
    /// <param name="reason">What happened, in words.</param>
    /// <returns>The answer.</returns>
    public static SendResult Sent(string reference, string name, string reason = null)
        => new(SendResultKinds.Sent, reason) { Ref = reference, Name = name };

    /// <summary>The answer for an item the destination holds already.</summary>
    /// <param name="reference">Where it is.</param>
    /// <param name="name">Its name there.</param>
    /// <param name="reason">What was found, in words.</param>
    /// <returns>The answer.</returns>
    public static SendResult Already(string reference, string name, string reason = null)
        => new(SendResultKinds.Already, reason) { Ref = reference, Name = name };

    /// <summary>The answer for an item the destination cannot take yet.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>The answer.</returns>
    public static SendResult Waiting(string reason) => new(SendResultKinds.Waiting, reason);

    /// <summary>The answer for an item that will not work as asked.</summary>
    /// <param name="reason">Why.</param>
    /// <param name="code">A code a page can act on, or null.</param>
    /// <returns>The answer.</returns>
    public static SendResult Refused(string reason, string code = null) => new(SendResultKinds.Refused, reason) { Code = code };

    /// <summary>The answer for an item that might work later.</summary>
    /// <param name="reason">Why it failed this time.</param>
    /// <returns>The answer.</returns>
    public static SendResult Failed(string reason) => new(SendResultKinds.Failed, reason);
}

/// <summary>
///     A send, as the transfers database keeps it: one download for one destination. The queue lives here, so it
///     outlives a restart.
/// </summary>
public class SendJob
{
    /// <summary>Gets or sets the send's id.</summary>
    [Key]
    public long Id { get; set; }

    /// <summary>Gets or sets the download's id.</summary>
    public Guid TransferId { get; set; }

    /// <summary>Gets or sets the destination's name.</summary>
    [Required]
    public string Destination { get; set; }

    /// <summary>Gets or sets the state, one of <see cref="SendStates"/>.</summary>
    [Required]
    public string State { get; set; } = SendStates.Queued;

    /// <summary>Gets or sets a code a page can act on, one of <see cref="SendCodes"/>, or null.</summary>
    public string Code { get; set; }

    /// <summary>Gets or sets a value indicating whether the destination held the file already when it was sent.</summary>
    public bool Already { get; set; }

    /// <summary>Gets or sets a value indicating whether the send was started as the download finished.</summary>
    public bool Automatic { get; set; }

    /// <summary>Gets or sets how many times delivery has been tried and failed.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets when it is next tried, or null for as soon as its turn comes.</summary>
    public DateTime? NextAttemptAt { get; set; }

    /// <summary>Gets or sets what happened, or why it waits, in words.</summary>
    public string Message { get; set; }

    /// <summary>Gets or sets when it was queued.</summary>
    public DateTime QueuedAt { get; set; }

    /// <summary>Gets or sets when it last started.</summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>Gets or sets when it ended, or null until it has.</summary>
    public DateTime? EndedAt { get; set; }

    /// <summary>Gets or sets the name asked for at the destination, extension included, or null for the file's own.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets what becomes of the download's file, one of <see cref="SendModes"/>.</summary>
    [Required]
    public string Mode { get; set; } = SendModes.Copy;

    /// <summary>Gets or sets a value indicating whether a different file with the name may be replaced.</summary>
    public bool Replace { get; set; }

    /// <summary>Gets or sets a value indicating whether the download's row is removed once it is sent.</summary>
    public bool RemoveRow { get; set; }

    /// <summary>Gets or sets a value indicating whether the user asked to send it again.</summary>
    public bool Again { get; set; }

    /// <summary>Gets or sets the size of the file delivered.</summary>
    public long? Size { get; set; }

    /// <summary>Gets or sets where it landed at the destination.</summary>
    public string Ref { get; set; }

    /// <summary>Gets or sets the name it landed under.</summary>
    public string LandedName { get; set; }

    /// <summary>
    ///     The send as the API shows it.
    /// </summary>
    /// <param name="progress">How far a delivery in progress has got, or null.</param>
    /// <returns>The status.</returns>
    public SendStatus ToStatus(double? progress = null) => new()
    {
        Id = Id,
        DownloadId = TransferId,
        Destination = Destination,
        State = State,
        Code = Code,
        Already = Already,
        Automatic = Automatic,
        Attempts = Attempts,
        Message = Message,
        Name = LandedName ?? Name,
        Mode = Mode,
        Replace = Replace,
        RemoveRow = RemoveRow,
        Ref = Ref,
        QueuedAt = QueuedAt,
        NextAttemptAt = NextAttemptAt,
        EndedAt = EndedAt,
        At = EndedAt ?? StartedAt ?? QueuedAt,
        Progress = State == SendStates.Sending ? progress : null,
    };
}

/// <summary>
///     Where a send stands, as the API and the downloads list show it.
/// </summary>
public record SendStatus
{
    /// <summary>Gets the send's id.</summary>
    public long Id { get; init; }

    /// <summary>Gets the download's id.</summary>
    public Guid DownloadId { get; init; }

    /// <summary>Gets the destination's name.</summary>
    public string Destination { get; init; }

    /// <summary>Gets the state, one of <see cref="SendStates"/>.</summary>
    public string State { get; init; }

    /// <summary>Gets a code a page can act on, or null.</summary>
    public string Code { get; init; }

    /// <summary>Gets a value indicating whether the destination held the file already.</summary>
    public bool Already { get; init; }

    /// <summary>Gets a value indicating whether it was sent as the download finished.</summary>
    public bool Automatic { get; init; }

    /// <summary>Gets how many attempts have failed.</summary>
    public int Attempts { get; init; }

    /// <summary>Gets what happened, or why it waits.</summary>
    public string Message { get; init; }

    /// <summary>Gets the name it has, or is to have, at the destination.</summary>
    public string Name { get; init; }

    /// <summary>Gets what becomes of the download's file.</summary>
    public string Mode { get; init; }

    /// <summary>Gets a value indicating whether a different file with the name may be replaced.</summary>
    public bool Replace { get; init; }

    /// <summary>Gets a value indicating whether the download's row is removed once it is sent.</summary>
    public bool RemoveRow { get; init; }

    /// <summary>Gets where it landed.</summary>
    public string Ref { get; init; }

    /// <summary>Gets when it was queued.</summary>
    public DateTime QueuedAt { get; init; }

    /// <summary>Gets when it is next tried, while it waits.</summary>
    public DateTime? NextAttemptAt { get; init; }

    /// <summary>Gets when it ended.</summary>
    public DateTime? EndedAt { get; init; }

    /// <summary>Gets when it last changed state, roughly: ended, started or queued.</summary>
    public DateTime At { get; init; }

    /// <summary>Gets how far a delivery in progress has got, from 0 to 1, or null.</summary>
    public double? Progress { get; init; }
}

/// <summary>
///     Checks on the name a send asks for at a destination, the same for every connector that takes one.
/// </summary>
public static class SendNames
{
    /// <summary>The longest name, in characters.</summary>
    public const int MaximumLength = 240;

    private static readonly char[] Forbidden = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>
    ///     What is wrong with a name, or null: a plain file name, no folders, no hidden name, nothing a Windows or
    ///     Mac folder refuses.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The problem, or null.</returns>
    public static string Problem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "a name is empty";
        }

        if (name.Length > MaximumLength)
        {
            return $"a name is longer than {MaximumLength} characters";
        }

        if (name != name.Trim())
        {
            return "a name starts or ends with a space";
        }

        if (name.StartsWith('.'))
        {
            return "a name starts with a dot, which hides the file";
        }

        if (name.EndsWith('.'))
        {
            return "a name ends with a dot";
        }

        if (name.IndexOfAny(Forbidden) >= 0 || name.Any(char.IsControl))
        {
            return $"a name holds one of {string.Join(' ', Forbidden)} or a control character";
        }

        if (SendNameSuggestions.IsDevice(name))
        {
            return "a name is a device name on Windows (CON, NUL, COM1 and the like)";
        }

        return null;
    }

    /// <summary>
    ///     The name a file is given: the one asked for, or its own, with the extension of the file actually sent, since
    ///     a conversion first may change it. The name asked for loses its extension only where it is the download's or
    ///     the sent file's, so "Mr. Brown" stays whole.
    /// </summary>
    /// <param name="asked">The name asked for, or null.</param>
    /// <param name="original">The download's own file name.</param>
    /// <param name="sent">The path of the file sent.</param>
    /// <returns>The name.</returns>
    public static string For(string asked, string original, string sent)
    {
        var extension = System.IO.Path.GetExtension(sent);
        var name = string.IsNullOrWhiteSpace(asked) ? System.IO.Path.GetFileName(original) : asked.Trim();
        var own = System.IO.Path.GetExtension(name);

        if (own.Length > 0
            && (own.Equals(System.IO.Path.GetExtension(original), StringComparison.OrdinalIgnoreCase)
                || own.Equals(extension, StringComparison.OrdinalIgnoreCase)))
        {
            name = name[..^own.Length];
        }

        return name + extension;
    }
}
