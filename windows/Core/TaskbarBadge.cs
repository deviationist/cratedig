// <copyright file="TaskbarBadge.cs" company="Robert S.">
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
using System.Text.Json;

namespace Cratedig.Desktop;

/// <summary>
///     The number over the taskbar button: private messages not yet read, as the page's Chat badge counts them, so a
///     message is seen to arrive with the window in the background. Room messages are left out: one busy room would
///     keep a number on the button all day, where a message to the user is the thing worth a look. As the Mac's
///     DockBadge.swift.
/// </summary>
public static class TaskbarBadge
{
    /// <summary>The longest tooltip the notification area icon takes.</summary>
    public const int LongestTooltip = 127;

    /// <summary>The unread private messages in the server's application state (<c>GET /api/v0/application</c>).</summary>
    public static int Unread(JsonElement application)
        => application.ValueKind == JsonValueKind.Object
            && application.TryGetProperty("conversations", out var conversations)
            && conversations.ValueKind == JsonValueKind.Object
            && conversations.TryGetProperty("unAcknowledgedMessages", out var count)
            && count.ValueKind == JsonValueKind.Number
            && count.TryGetInt32(out var number)
                ? Math.Max(number, 0)
                : 0;

    /// <summary>What the badge shows for <paramref name="count"/>: nothing for none, and no more than two digits.</summary>
    public static string? Label(int count) => count <= 0 ? null : count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The badge in words, for a screen reader and the notification area icon's tooltip; null for none.</summary>
    public static string? Description(int count) => count <= 0 ? null : count == 1 ? "1 unread message" : $"{count} unread messages";

    /// <summary>
    ///     The notification area icon's tooltip: the status, and the unread count, which the taskbar button shows only
    ///     while the window exists. No longer than Windows takes.
    /// </summary>
    public static string Tooltip(string status, int unread)
    {
        var count = Description(unread) is { } words ? $", {words}" : string.Empty;
        var tip = $"cratedig: {status}";
        var room = LongestTooltip - count.Length;
        return (tip.Length > room ? tip[..room] : tip) + count;
    }
}
