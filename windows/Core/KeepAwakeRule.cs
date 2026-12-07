// <copyright file="KeepAwakeRule.cs" company="Robert S.">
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

using System.Text.Json;

namespace Cratedig.Desktop;

/// <summary>
///     When the PC is kept from sleeping on its own: while files are transferring, and no longer.
/// </summary>
/// <remarks>
///     Only idle sleep is held off, the kind that would cut a download off half way while nobody is at the keyboard:
///     the display still sleeps, and closing a laptop's lid still puts it to sleep. Held for files in progress only,
///     downloads or uploads; a queue can wait hours for the other side, and holding the PC awake for it would empty a
///     battery. As the Mac's KeepAwake.swift.
/// </remarks>
public static class KeepAwakeRule
{
    /// <summary>The reason Windows shows for the request (<c>powercfg /requests</c>).</summary>
    public const string Reason = "Transferring files";

    /// <summary>
    ///     Whether the server's transfer metrics (<c>GET /api/v0/telemetry/metrics/transfers</c>) show a file in
    ///     progress. A server that cannot be asked moves nothing.
    /// </summary>
    public static bool Moving(string? metrics)
    {
        if (string.IsNullOrEmpty(metrics))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(metrics);
            return InProgress(document.RootElement, "downloads") > 0 || InProgress(document.RootElement, "uploads") > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static long InProgress(JsonElement metrics, string direction)
        => metrics.ValueKind == JsonValueKind.Object
            && metrics.TryGetProperty(direction, out var transfers) && transfers.ValueKind == JsonValueKind.Object
            && transfers.TryGetProperty("inProgress", out var inProgress) && inProgress.ValueKind == JsonValueKind.Object
            && inProgress.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Number
            && files.TryGetInt64(out var count)
                ? count
                : 0;
}
