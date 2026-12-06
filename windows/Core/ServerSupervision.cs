// <copyright file="ServerSupervision.cs" company="Robert S.">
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

namespace Cratedig.Desktop;

/// <summary>
///     The last lines of the server's output, kept as they arrive, for when it fails. Its output is read all the time
///     anyway: a pipe nobody reads fills, and stops the process that writes to it.
/// </summary>
public sealed class OutputTail(int lines)
{
    private readonly Queue<string> kept = new();
    private readonly object gate = new();

    public void Add(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (gate)
        {
            kept.Enqueue(line);
            while (kept.Count > lines)
            {
                kept.Dequeue();
            }
        }
    }

    public string Text
    {
        get
        {
            lock (gate)
            {
                return string.Join('\n', kept);
            }
        }
    }

    /// <summary>The last <paramref name="count"/> lines.</summary>
    public string Last(int count)
    {
        lock (gate)
        {
            return string.Join('\n', kept.Skip(Math.Max(0, kept.Count - count)));
        }
    }
}

/// <summary>
///     When a server that ran, then stopped, is started again: a second later the first time, two the second, three
///     the third, three times in five minutes; after that the app says so rather than loop. As the Mac's
///     <c>ServerController.exited</c>.
/// </summary>
public sealed class RestartPolicy
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public const int Most = 3;

    private readonly List<DateTimeOffset> restarts = [];

    /// <summary>How long to wait before starting it again, or null when it has stopped too often.</summary>
    public TimeSpan? Next(DateTimeOffset now)
    {
        restarts.RemoveAll(time => time <= now - Window);
        restarts.Add(now);
        return restarts.Count <= Most ? TimeSpan.FromSeconds(restarts.Count) : null;
    }
}
