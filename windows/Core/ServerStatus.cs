// <copyright file="ServerStatus.cs" company="Robert S.">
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

using System.Collections.Generic;
using System.Text.Json;

namespace Cratedig.Desktop;

/// <summary>Where the server stands with Soulseek, as its application state says (<c>GET /api/v0/application</c>).</summary>
public sealed record ServerStatus(bool LoggedIn, bool Connecting, string? Refusal, string? RefusalReason, string? Username)
{
    private static readonly IReadOnlyDictionary<string, int> NoneUnread = new Dictionary<string, int>();

    /// <summary>Private messages not yet read, for the taskbar button's number (<see cref="TaskbarBadge"/>).</summary>
    public int UnreadMessages { get; init; }

    /// <summary>Unread private messages by who sent them, for notifications (<see cref="Notifications"/>).</summary>
    public IReadOnlyDictionary<string, int> UnreadByUser { get; init; } = NoneUnread;

    /// <summary>The status in the server's answer, or null where it does not read as one.</summary>
    public static ServerStatus? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("server", out var server)
                || server.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? username = null;
            if (root.TryGetProperty("user", out var user) && user.ValueKind == JsonValueKind.Object)
            {
                username = Text(user, "username");
            }

            return new ServerStatus(
                LoggedIn: True(server, "isLoggedIn"),
                Connecting: True(server, "isConnecting") || True(server, "isLoggingIn"),
                Refusal: Text(server, "refusal"),
                RefusalReason: Text(server, "refusalReason"),
                Username: username)
            {
                UnreadMessages = TaskbarBadge.Unread(root),
                UnreadByUser = Notifications.UnreadByUser(root),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool True(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>What a banner's button does.</summary>
public enum BannerAction
{
    /// <summary>Settings, on its Account tab.</summary>
    OpenAccountSettings,

    /// <summary>Asks the server to sign in to Soulseek again with the account it has.</summary>
    SignInAgain,

    /// <summary>Settings' Account tab, with the choice of account open: sign in with another, or make one.</summary>
    UseAnotherAccount,
}

/// <summary>
///     A line across the top of the page: something the user should know, and what to do about it. A second button
///     where there are two ways out.
/// </summary>
public sealed record Banner(string Message, string Action, BannerAction Does, string? Other = null, BannerAction? OtherDoes = null);

/// <summary>What the window and the notification area say about the server.</summary>
/// <param name="StatusLine">The notification area menu's first line.</param>
/// <param name="Trouble">Whether something needs the user: the icon's tooltip says so.</param>
/// <param name="Banner">The banner above the page, or null for none.</param>
public sealed record StatusView(string StatusLine, bool Trouble, Banner? Banner)
{
    /// <summary>What to say for <paramref name="status"/>, in the Mac app's words (AppDelegate.statusChanged).</summary>
    public static StatusView Describe(bool hasAccount, string? accountName, ServerStatus status)
    {
        var name = status.Username ?? accountName ?? string.Empty;

        if (!hasAccount)
        {
            return new StatusView(
                "Not signed in to Soulseek",
                true,
                new Banner(
                    "You are not signed in to Soulseek, so you cannot search or download.",
                    "Sign In\u2026",
                    BannerAction.OpenAccountSettings));
        }

        if (status.Refusal == "kicked")
        {
            // signing in again here signs the other client out, and it may sign back in: the two take turns. Another
            // name ends that
            return new StatusView(
                $"Signed out: {name} signed in elsewhere",
                true,
                new Banner(
                    $"Soulseek signed you out because {name} signed in somewhere else, perhaps in Nicotine+ or SoulseekQt. Quit it and sign in again here, or use another account.",
                    "Sign In Again",
                    BannerAction.SignInAgain,
                    "Use Another Account\u2026",
                    BannerAction.UseAnotherAccount));
        }

        if (status.Refusal == "login")
        {
            return new StatusView(
                $"Signed out: Soulseek refused {name}",
                true,
                new Banner(
                    $"Soulseek no longer accepts the password for {name}. Sign in again in Settings.",
                    "Open Settings",
                    BannerAction.OpenAccountSettings));
        }

        if (status.LoggedIn)
        {
            return new StatusView($"Signed in as {name}", false, null);
        }

        return new StatusView("Connecting to Soulseek\u2026", false, null);
    }
}
