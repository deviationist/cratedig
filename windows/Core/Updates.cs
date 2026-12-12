// <copyright file="Updates.cs" company="Robert S.">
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
using System.Text.RegularExpressions;

namespace Cratedig.Desktop;

/// <summary>What <see cref="UpdateFeed"/> reads updates from.</summary>
public enum UpdateFeedKind
{
    /// <summary>The repo's GitHub releases, each with its <c>releases.win.json</c>.</summary>
    GitHub,

    /// <summary>A folder on this computer holding a <c>releases.win.json</c> and its packages.</summary>
    Folder,

    /// <summary>An <c>http</c> or <c>https</c> address serving the same.</summary>
    Web,
}

/// <summary>
///     Where the installed app looks for a new version: the repo's GitHub releases, or, for testing only,
///     <c>CRATEDIG_UPDATE_FEED</c>, a folder or an address holding the files bin/publish-windows packs (as
///     bin/try-windows sets it). docs/plans/windows-app.md, <i>Installer and updates</i>.
/// </summary>
public sealed partial record UpdateFeed(UpdateFeedKind Kind, string Location)
{
    /// <summary>The testing variable: like <c>CRATEDIG_DEBUG_PORT</c>, nothing a user sets.</summary>
    public const string Variable = "CRATEDIG_UPDATE_FEED";

    /// <summary>The repo whose releases carry the updates, as the Mac's <c>SUFeedURL</c> names it.</summary>
    public const string Repository = "https://github.com/deviationist/cratedig";

    public static readonly UpdateFeed GitHub = new(UpdateFeedKind.GitHub, Repository);

    /// <summary>
    ///     The feed <paramref name="variable"/> names: GitHub where it is not set, an address where it is one, a
    ///     folder where it is a full path with its drive. Null where it names none of these, and then there are no
    ///     updates: a mistyped test feed never falls back to the real one.
    /// </summary>
    public static UpdateFeed? From(string? variable)
    {
        if (string.IsNullOrWhiteSpace(variable))
        {
            return GitHub;
        }

        var value = variable.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps))
        {
            return new UpdateFeed(UpdateFeedKind.Web, address.AbsoluteUri);
        }

        // a drive's path only: never one relative to wherever the app was started, and never a share
        return DrivePath().IsMatch(value) ? new UpdateFeed(UpdateFeedKind.Folder, value) : null;
    }

    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex DrivePath();
}

/// <summary>
///     When the installed app looks for a new version, and which it offers. As the Mac's Sparkle: once a day on its
///     own (Settings can turn that off), and whenever Check for Updates… is chosen; a version the user chose to skip
///     is offered again only when asked for, and a newer one is offered as usual.
/// </summary>
public static class UpdateSchedule
{
    /// <summary>How often the app looks on its own: Sparkle's <c>SUScheduledCheckInterval</c> on the Mac.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>
    ///     Whether a look is due at <paramref name="now"/>: never looked, a day since <paramref name="last"/>, or a
    ///     last look in the future, which means the clock was set back.
    /// </summary>
    public static bool Due(DateTimeOffset? last, DateTimeOffset now)
        => last is not { } at || now - at >= Interval || at - now > TimeSpan.FromMinutes(5);

    /// <summary>
    ///     Whether <paramref name="version"/>, found newer than the one installed, is offered: always when the user
    ///     asked (<paramref name="asked"/>), and otherwise unless it is the version they chose to skip.
    /// </summary>
    public static bool Offer(string version, string? skipped, bool asked)
        => asked || !string.Equals(version, skipped, StringComparison.OrdinalIgnoreCase);
}
