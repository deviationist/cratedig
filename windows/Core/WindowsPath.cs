// <copyright file="WindowsPath.cs" company="Robert S.">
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
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>
///     Windows paths read the same on any OS, so that what decides about them is tested on Linux and a Mac too:
///     .NET's own <see cref="System.IO.Path"/> reads paths as the OS it runs on does.
/// </summary>
public static class WindowsPath
{
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    ///     Whether <paramref name="path"/> names a place on its own, not relative to anything: a drive's
    ///     (<c>C:\Music</c>) or a share's (<c>\\server\share\Music</c>). Device paths (<c>\\?\</c>, <c>\\.\</c>) are
    ///     not taken: nothing the page sends needs one.
    /// </summary>
    public static bool IsFullyQualified(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Contains('\0'))
        {
            return false;
        }

        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && IsSeparator(path[2]))
        {
            return true;
        }

        if (path.Length > 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            if (path[2] == '?' || path[2] == '.')
            {
                return false;
            }

            var parts = path[2..].Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2;
        }

        return false;
    }

    /// <summary>
    ///     Whether <paramref name="path"/> starts with two separators: another computer's share (<c>\\server\share</c>)
    ///     or a device path (<c>\\?\</c>, <c>\\.\</c>). Windows signs in to a share's computer with the user's account
    ///     as soon as anything there is looked at, so a path like this from the page is never touched unless it is
    ///     inside the downloads folder the user chose (<see cref="MayTouch"/>).
    /// </summary>
    public static bool IsShareOrDevice(string? path)
        => path is { Length: >= 2 } && IsSeparator(path[0]) && IsSeparator(path[1]);

    /// <summary>
    ///     Whether a path the page sent may be looked at on disk at all, before anything else is asked of it: a whole
    ///     path that reads as it leads, on one of this computer's drives, or on a share only inside
    ///     <paramref name="downloads"/>, the downloads folder the user chose (which may itself be on a share). Never a
    ///     device path. Read from the text alone: nothing on disk is asked.
    /// </summary>
    /// <param name="path">The path the page sent.</param>
    /// <param name="downloads">The downloads folder, or null where there is none.</param>
    public static bool MayTouch(string? path, string? downloads)
    {
        if (!IsFullyQualified(path) || HasRelativeParts(path!))
        {
            return false;
        }

        if (!IsShareOrDevice(path))
        {
            return true;
        }

        if (!IsFullyQualified(downloads) || HasRelativeParts(downloads!) || !IsShareOrDevice(downloads))
        {
            return false;
        }

        var inside = Normalize(path!);
        var around = Normalize(downloads!);
        return string.Equals(inside, around, StringComparison.OrdinalIgnoreCase)
            || inside.StartsWith(around.EndsWith('\\') ? around : around + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Whether any part of <paramref name="path"/> is <c>.</c> or <c>..</c>: a path that leads somewhere other than
    ///     it reads.
    /// </summary>
    public static bool HasRelativeParts(string path)
        => path.Split(Separators).Any(part => part == "." || part == "..");

    /// <summary>Backslashes only, and no separator at the end except a drive's root's (<c>C:\</c>).</summary>
    public static string Normalize(string path)
    {
        var normalized = path.Replace('/', '\\');
        while (normalized.Length > 3 && normalized.EndsWith('\\'))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }

    /// <summary>The folder <paramref name="path"/> is in, or null for a drive's or a share's root.</summary>
    public static string? Parent(string path)
    {
        var normalized = Normalize(path);
        var last = normalized.LastIndexOf('\\');
        if (last < 0 || last == normalized.Length - 1)
        {
            return null;
        }

        var parent = normalized[..last];

        // C:\Music's folder is C:\, not C:
        if (parent.Length == 2 && parent[1] == ':')
        {
            return parent + "\\";
        }

        // \\server\share is a root; \\server alone names nothing
        return IsFullyQualified(parent) ? parent : null;
    }

    /// <summary>The last part of <paramref name="path"/>: a folder's or a file's own name.</summary>
    public static string LastPart(string path)
    {
        var trimmed = path.TrimEnd(Separators);
        var last = trimmed.LastIndexOfAny(Separators);
        return last < 0 ? trimmed : trimmed[(last + 1)..];
    }

    private static bool IsSeparator(char c) => c == '\\' || c == '/';
}
