// <copyright file="ShowInFolder.cs" company="Robert S.">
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

namespace Cratedig.Desktop;

/// <summary>Show in folder, when Explorer cannot find what it is asked to select.</summary>
public static class ShowInFolder
{
    /// <summary>
    ///     What to select in turn for <paramref name="path"/>: the path itself, then the folder it is in, then that
    ///     folder's parents, as far as <paramref name="stopAt"/> (the downloads folder) and no further. A path outside
    ///     <paramref name="stopAt"/> gets its own folder only. Windows' shell does not find every path the file system
    ///     holds (a very long one, say), and the nearest folder it does find is still where the file is.
    /// </summary>
    public static IReadOnlyList<string> Candidates(string path, string? stopAt)
    {
        var first = WindowsPath.Normalize(path);
        var candidates = new List<string> { first };

        var within = stopAt is not null && WindowsPath.IsFullyQualified(stopAt) && FileDrag.IsInside(first, stopAt);
        var folder = WindowsPath.Parent(first);
        while (folder is not null && candidates.Count < 64)
        {
            candidates.Add(folder);
            if (!within || !FileDrag.IsInside(folder, stopAt!))
            {
                break;
            }

            folder = WindowsPath.Parent(folder);
        }

        return candidates;
    }
}
