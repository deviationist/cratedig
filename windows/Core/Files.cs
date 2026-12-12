// <copyright file="Files.cs" company="Robert S.">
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

/// <summary>What Show in folder shows: a file selected in its folder, or the folder alone.</summary>
public abstract record FolderTarget(string Path)
{
    /// <summary>The file (or folder) is there: selected in the folder it is in.</summary>
    public sealed record Select(string Path) : FolderTarget(Path);

    /// <summary>The file has gone since (moved, renamed, deleted): the folder it was in.</summary>
    public sealed record Open(string Path) : FolderTarget(Path);

    /// <summary>
    ///     What to show for <paramref name="path"/>, which the page sent: nil for a path that is not a whole one, that
    ///     reads other than it leads, or whose folder is gone too. As the Mac's ShowInFinder.swift: only ever shown,
    ///     never opened, so a path naming a program starts nothing. A path on another computer's share, or a device
    ///     path, is refused before anything on disk is asked, unless it is inside the downloads folder
    ///     (<see cref="WindowsPath.MayTouch"/>): looking at a share signs in to its computer with the user's account.
    /// </summary>
    /// <param name="path">The path the page sent.</param>
    /// <param name="downloads">The downloads folder, or null where there is none.</param>
    /// <param name="exists">Whether a file or folder is there.</param>
    /// <param name="isFolder">Whether a folder is there.</param>
    public static FolderTarget? For(string? path, string? downloads, Func<string, bool> exists, Func<string, bool> isFolder)
    {
        if (!WindowsPath.MayTouch(path, downloads))
        {
            return null;
        }

        var normalized = WindowsPath.Normalize(path!);
        if (exists(normalized))
        {
            return new Select(normalized);
        }

        var folder = WindowsPath.Parent(normalized);
        return folder is not null && isFolder(folder) ? new Open(folder) : null;
    }
}

/// <summary>Files and folders dropped on the page, to convert.</summary>
public static class DroppedFiles
{
    /// <summary>
    ///     The paths that are files or folders on this computer, each once: a whole path, reading as it leads, that is
    ///     there. The server checks each again when they are registered (docs/audio-conversion.md).
    /// </summary>
    public static IReadOnlyList<string> Taken(IEnumerable<string?> paths, Func<string, bool> exists)
        => paths
            .Where(path => WindowsPath.IsFullyQualified(path) && !WindowsPath.HasRelativeParts(path!))
            .Select(path => WindowsPath.Normalize(path!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(exists)
            .Take(10_000)
            .ToList();
}
