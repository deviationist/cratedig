// <copyright file="Notifications.cs" company="Robert S.">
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Cratedig.Desktop;

/// <summary>What the app is to Windows: one value, the same wherever Windows asks who a window or a toast belongs to.</summary>
public static class AppIdentity
{
    /// <summary>
    ///     The AppUserModelID: set on the process, written on the Start menu shortcut by the installer
    ///     (<c>vpk pack --aumid</c>), named in the registry for toasts, and given to the toast notifier
    ///     (docs/plans/windows-app.md, "The app's identity").
    /// </summary>
    public const string AppUserModelId = "cratedig.desktop";

    /// <summary>The name toasts carry.</summary>
    public const string DisplayName = "cratedig";
}

/// <summary>What one round of the status says, to compare with the round before.</summary>
/// <param name="FinishedDownloads">Downloads finished since the server started, from its metrics; null when they could not be read.</param>
/// <param name="UnreadByUser">Unread private messages, by who sent them.</param>
public sealed record NotificationReading(int? FinishedDownloads, IReadOnlyDictionary<string, int> UnreadByUser);

/// <summary>What kind of message the page's is, as its toast shows it.</summary>
public enum PageNoteKind
{
    Error,
    Warning,
    Success,
    Info,
}

/// <summary>
///     Something worth a notification: its words, what a click on it opens, and which others it is grouped with. As
///     the Mac's <c>Notifier.Note</c> (Notifications.swift), in the same words.
/// </summary>
public abstract record Note
{
    /// <summary>What a click on "signed out" opens: the account, in Settings once the app has its own.</summary>
    public const string AccountSettings = "settings:account";

    /// <summary>The longest page message taken, in characters: a toast is a line or two, and Windows shows no more.</summary>
    public const int LongestPageText = 300;

    /// <summary>Downloads that finished since the last look.</summary>
    public sealed record DownloadsFinished(int Count) : Note;

    /// <summary>Private messages that arrived since the last look.</summary>
    public sealed record Messages(IReadOnlyList<string> From, int Count) : Note
    {
        public bool Equals(Messages? other) => other is not null && Count == other.Count && From.SequenceEqual(other.From);

        public override int GetHashCode() => HashCode.Combine(Count, From.Count);
    }

    /// <summary>Soulseek signed the app out, and why.</summary>
    public sealed record SignedOut(string Reason) : Note;

    /// <summary>Files that are not downloads, converted: how many were made, and how many failed (the page says when).</summary>
    public sealed record ConversionsEnded(int Converted, int Failed) : Note;

    /// <summary>One of the page's messages (a toast), said while the window is not in focus.</summary>
    public sealed record Page(PageNoteKind Kind, string Text) : Note;

    /// <summary>The page had more to say in a short time than is worth a notification each: the rest wait in the window.</summary>
    public sealed record MoreFromPage : Note;

    /// <summary>Said once, the first time the window is closed: the app carries on in the notification area.</summary>
    public sealed record StillRunning : Note;

    public string Title => this switch
    {
        ConversionsEnded { Failed: 0, Converted: 1 } => "File converted",
        ConversionsEnded { Failed: 0 } ended => $"{ended.Converted} files converted",
        ConversionsEnded ended => $"{ended.Converted} converted, {ended.Failed} failed",
        DownloadsFinished { Count: 1 } => "Download finished",
        DownloadsFinished finished => $"{finished.Count} downloads finished",
        Messages { From.Count: 1, Count: 1 } one => $"Message from {one.From[0]}",
        Messages { From.Count: 1 } one => $"{one.Count} messages from {one.From[0]}",
        Messages several => $"{several.Count} messages from {several.From.Count} people",
        SignedOut => "Signed out of Soulseek",
        Page { Kind: PageNoteKind.Error } => "Error",
        Page { Kind: PageNoteKind.Warning } => "Warning",
        Page { Kind: PageNoteKind.Success } => "Done",
        Page => "Note",
        MoreFromPage => "More messages in cratedig",
        StillRunning => "cratedig is still running",
        _ => "cratedig",
    };

    public string? Body => this switch
    {
        DownloadsFinished => "In your downloads folder.",
        Messages { From.Count: > 1 } several => string.Join(", ", several.From.Order(StringComparer.Ordinal)),
        Messages => null,
        SignedOut signedOut => signedOut.Reason,
        ConversionsEnded { Failed: 0 } => "The originals are kept.",
        ConversionsEnded { Failed: 1 } => "Open Convert to see why one failed.",
        ConversionsEnded => "Open Convert to see why they failed.",
        Page page => page.Text,
        MoreFromPage => "Open the window to read them.",
        StillRunning => "Find it under the arrow next to the clock. Quit from there.",
        _ => null,
    };

    /// <summary>What clicking it opens: a section of the page, <see cref="AccountSettings"/>, or (empty) the window as it was.</summary>
    public string Opens => this switch
    {
        DownloadsFinished => "/downloads",
        Messages => "/chat",
        SignedOut => AccountSettings,
        ConversionsEnded => "/convert",
        _ => string.Empty,
    };

    /// <summary>Notes of a kind are grouped together in the notification centre.</summary>
    public string Thread => this switch
    {
        DownloadsFinished => "downloads",
        Messages => "messages",
        SignedOut => "account",
        ConversionsEnded => "conversions",
        StillRunning => "app",
        _ => "page",
    };
}

/// <summary>
///     What the app tells Windows' notifications while nobody is looking at its window, worked out from what the
///     shell already asks the server every five seconds (the application state and the transfer metrics), so the
///     server needs nothing new. As the Mac's <c>Notifier</c>'s static half.
/// </summary>
public static class Notifications
{
    /// <summary>
    ///     What <paramref name="now"/> brings since <paramref name="before"/>. The first reading brings nothing: what
    ///     was unread or finished before the app looked is not news. A count that went down (the server started again,
    ///     a message was read) brings nothing either.
    /// </summary>
    public static IReadOnlyList<Note> Notes(NotificationReading? before, NotificationReading now)
    {
        if (before is null)
        {
            return [];
        }

        var notes = new List<Note>();

        if (now.FinishedDownloads is int finished && before.FinishedDownloads is int earlier && finished > earlier)
        {
            notes.Add(new Note.DownloadsFinished(finished - earlier));
        }

        var arrived = now.UnreadByUser
            .Select(entry => (User: entry.Key, New: entry.Value - before.UnreadByUser.GetValueOrDefault(entry.Key)))
            .Where(entry => entry.New > 0)
            .OrderBy(entry => entry.User, StringComparer.Ordinal)
            .ToList();
        if (arrived.Count > 0)
        {
            notes.Add(new Note.Messages([.. arrived.Select(entry => entry.User)], arrived.Sum(entry => entry.New)));
        }

        return notes;
    }

    /// <summary>
    ///     Downloads finished since the server started, from its transfer metrics
    ///     (<c>GET /api/v0/telemetry/metrics/transfers</c>, which <see cref="KeepAwakeRule"/> reads too); null where they
    ///     do not say.
    /// </summary>
    public static int? FinishedDownloads(string? metrics)
    {
        if (string.IsNullOrEmpty(metrics))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(metrics);
            return Child(Child(Child(document.RootElement, "downloads"), "completed"), "succeeded") is { ValueKind: JsonValueKind.Number } count
                && count.TryGetInt32(out var number)
                    ? number
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Unread private messages by sender, from the application state (<c>conversations.byUser</c>).</summary>
    public static IReadOnlyDictionary<string, int> UnreadByUser(JsonElement application)
    {
        var unread = new Dictionary<string, int>(StringComparer.Ordinal);
        if (Child(Child(application, "conversations"), "byUser") is not { ValueKind: JsonValueKind.Array } list)
        {
            return unread;
        }

        foreach (var entry in list.EnumerateArray())
        {
            if (Child(entry, "username") is { ValueKind: JsonValueKind.String } user
                && Child(entry, "count") is { ValueKind: JsonValueKind.Number } count
                && count.TryGetInt32(out var number) && number > 0)
            {
                unread[user.GetString()!] = number;
            }
        }

        return unread;
    }

    /// <summary>
    ///     The note for Soulseek signing the app out, when the refusal is new since the round before: the account
    ///     signed in elsewhere, or its password is no longer taken. Null for anything else, and for a refusal already
    ///     told.
    /// </summary>
    public static Note? SignedOut(bool hasAccount, string? refusal, string? refusalBefore, string name)
    {
        if (!hasAccount || refusal == refusalBefore)
        {
            return null;
        }

        return refusal switch
        {
            "kicked" => new Note.SignedOut($"{name} signed in somewhere else, perhaps in Nicotine+ or SoulseekQt."),
            "login" => new Note.SignedOut($"Soulseek no longer accepts the password for {name}."),
            _ => null,
        };
    }

    /// <summary>
    ///     A page message from what the page posted (<c>{ action: "notify", id, kind, text }</c>), with the id its
    ///     answer goes back with: null for anything else, an unknown kind, or no words.
    /// </summary>
    public static (string Id, Note Note)? FromPage(JsonElement body)
    {
        if (PageId(body) is not { } id
            || Child(body, "kind") is not { ValueKind: JsonValueKind.String } kindValue
            || Child(body, "text") is not { ValueKind: JsonValueKind.String } textValue)
        {
            return null;
        }

        PageNoteKind? kind = kindValue.GetString() switch
        {
            "error" => PageNoteKind.Error,
            "warning" => PageNoteKind.Warning,
            "success" => PageNoteKind.Success,
            "info" => PageNoteKind.Info,
            _ => null,
        };

        var text = textValue.GetString()!.Trim();
        if (kind is null || text.Length == 0)
        {
            return null;
        }

        if (text.Length > Note.LongestPageText)
        {
            var kept = text[..(Note.LongestPageText - 1)];

            // never half of a character that takes two
            text = (char.IsHighSurrogate(kept[^1]) ? kept[..^1] : kept) + "\u2026";
        }

        return (id, new Note.Page(kind.Value, text));
    }

    /// <summary>
    ///     What the page posted when its conversions ended (<c>{ action: "conversionsEnded", converted, failed, id }</c>):
    ///     the note, and the id where the page waits for an answer before showing its own toast.
    /// </summary>
    public static (string? Id, Note.ConversionsEnded Note) ConversionsEnded(JsonElement body)
        => (PageId(body), new Note.ConversionsEnded(Count(body, "converted"), Count(body, "failed")));

    /// <summary>The id a page message carries for its answer: a short string, or null.</summary>
    private static string? PageId(JsonElement body)
        => Child(body, "id") is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 and <= 64 } id ? id : null;

    private static int Count(JsonElement body, string name)
        => Child(body, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? Math.Max(number, 0) : 0;

    private static JsonElement? Child(JsonElement? element, string name)
        => element is { ValueKind: JsonValueKind.Object } parent && parent.TryGetProperty(name, out var value) ? value : null;
}
