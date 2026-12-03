// <copyright file="FinderNames.cs" company="Robert S.">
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

namespace slskd.Transfers.Downloads;

using System.IO;
using System.Linq;

/// <summary>
///     Names for downloaded files and folders that Finder shows as they are, when
///     <c>transfers.download.destination.finder_names</c> asks for them.
/// </summary>
/// <remarks>
///     <para>
///         Two things a Mac does not forbid but Finder shows differently. A colon is allowed in a name on disk, and
///         Finder shows it as a slash, because the colon was the Mac's path separator before macOS; a peer's folder
///         named <c>Artist: Album</c> appears as <c>Artist/ Album</c>. A name that starts with a dot is hidden, so a
///         download into <c>.Album</c> seems never to arrive.
///     </para>
///     <para>
///         Both become the replacement the rest of the name cleaning uses. Off by default, so a deployment that never
///         sets it names things as it always has; it applies on any machine, since a Mac reading the downloads folder
///         over a network share sees the same.
///     </para>
/// </remarks>
public static class FinderNames
{
    /// <summary>
    ///     What a colon or a leading dot becomes: the same character the rest of the name cleaning substitutes.
    /// </summary>
    public const char Replacement = '_';

    /// <summary>
    ///     <paramref name="name"/> as Finder shows it: a colon and a leading dot replaced.
    /// </summary>
    /// <param name="name">A file or folder name, without separators.</param>
    /// <returns>The name.</returns>
    public static string Name(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var named = name.Replace(':', Replacement);

        return named[0] == '.' ? Replacement + named[1..] : named;
    }

    /// <summary>
    ///     Each segment of the relative <paramref name="path"/> as Finder shows it; see <see cref="Name"/>.
    /// </summary>
    /// <param name="path">A relative path, separated as the local system separates them.</param>
    /// <returns>The path.</returns>
    public static string RelativePath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return path;
        }

        return string.Join(Path.DirectorySeparatorChar, path.Split('/', '\\').Select(Name));
    }
}
