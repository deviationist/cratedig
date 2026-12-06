// <copyright file="WindowsNames.cs" company="Robert S.">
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

using System;
using System.IO;
using System.Linq;

/// <summary>
///     Names for downloaded files and folders that Windows accepts, when
///     <c>transfers.download.destination.windows_names</c> asks for them.
/// </summary>
/// <remarks>
///     <para>
///         Three things Windows refuses or silently changes. A name that ends in a dot or a space loses it, so the file
///         is then found under another name than the one recorded. A reserved device name (<c>CON</c>, <c>PRN</c>,
///         <c>AUX</c>, <c>NUL</c>, <c>COM1</c> to <c>COM9</c>, <c>LPT1</c> to <c>LPT9</c>), with or without an extension
///         and in any case, is a device and not a file. And the characters <c>&lt;&gt;:"/\|?*</c> and control characters
///         are not allowed in a name at all.
///     </para>
///     <para>
///         Each becomes the replacement the rest of the name cleaning uses. Off by default, so a deployment that never
///         sets it names things as it always has; it applies on any machine, since a Windows machine reading the
///         downloads folder over a network share sees the same.
///     </para>
/// </remarks>
public static class WindowsNames
{
    /// <summary>
    ///     What a refused character, a trailing dot or space, or a reserved name's first character becomes: the same
    ///     character the rest of the name cleaning substitutes.
    /// </summary>
    public const char Replacement = '_';

    private const string ForbiddenCharacters = "<>:\"/\\|?*";

    private static readonly string[] Reserved =
        new[] { "CON", "PRN", "AUX", "NUL" }
            .Concat(Enumerable.Range(1, 9).Select(n => $"COM{n}"))
            .Concat(Enumerable.Range(1, 9).Select(n => $"LPT{n}"))
            .ToArray();

    /// <summary>
    ///     <paramref name="name"/> as Windows accepts it.
    /// </summary>
    /// <param name="name">A file or folder name, without separators.</param>
    /// <returns>The name.</returns>
    public static string Name(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var chars = name.Select(c => char.IsControl(c) || ForbiddenCharacters.Contains(c) ? Replacement : c).ToArray();

        // each trailing dot or space, not only the last: Windows trims them all
        for (var i = chars.Length - 1; i >= 0 && (chars[i] == '.' || chars[i] == ' '); i--)
        {
            chars[i] = Replacement;
        }

        var named = new string(chars);

        // the device is named by what comes before the first dot, and trailing spaces before it do not matter
        var stem = named.Split('.')[0].TrimEnd(' ');

        return Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase) ? Replacement + named : named;
    }

    /// <summary>
    ///     Each segment of the relative <paramref name="path"/> as Windows accepts it; see <see cref="Name"/>.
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
