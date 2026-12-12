// <copyright file="FileDrag.cs" company="Robert S.">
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
///     Dragging a finished download out of the window to Explorer, or to any app that takes files.
/// </summary>
/// <remarks>
///     What the page names is a path from the server's page, so only an existing file inside the downloads folder is
///     carried, never a folder or anything elsewhere on the PC. The file is copied where it is dropped; the download
///     stays as it was. As the Mac's FileDrag.swift.
/// </remarks>
public static class FileDrag
{
    /// <summary>
    ///     The file a drag may carry for <paramref name="path"/>: an existing file, not a folder, inside
    ///     <paramref name="root"/>, with links resolved so that one cannot lead outside it; null otherwise.
    /// </summary>
    /// <param name="path">The path the page sent.</param>
    /// <param name="root">The downloads folder.</param>
    /// <param name="isFile">Whether a file, and not a folder, is there.</param>
    /// <param name="linkTarget">Where a path leads when it is a link or a junction itself, or null when it is neither.</param>
    public static string? For(string? path, string? root, Func<string, bool> isFile, Func<string, string?> linkTarget)
    {
        if (!WindowsPath.IsFullyQualified(path) || WindowsPath.HasRelativeParts(path!)
            || !WindowsPath.IsFullyQualified(root) || WindowsPath.HasRelativeParts(root!))
        {
            return null;
        }

        // the folder is the user's own choice, and is looked at first
        var folder = Resolve(root!, linkTarget);
        if (folder is null)
        {
            return null;
        }

        // then, before anything on disk is asked about the path: as it reads, it is inside the folder (as chosen, or
        // where that leads). One elsewhere, another computer's share above all, which Windows would sign in to with the
        // user's account, is never looked at
        if (!IsInside(path!, root!) && !IsInside(path!, folder))
        {
            return null;
        }

        // and a link on the way that leads to a share outside the folder is not followed there either
        var file = Resolve(path!, target => !WindowsPath.IsShareOrDevice(target) || IsInside(target, folder), linkTarget, 0);
        if (file is null || !IsInside(file, folder))
        {
            return null;
        }

        return isFile(file) ? file : null;
    }

    /// <summary>Whether <paramref name="path"/> is below <paramref name="folder"/>, read as Windows compares names.</summary>
    public static bool IsInside(string path, string folder)
    {
        var inside = WindowsPath.Normalize(path);
        var around = WindowsPath.Normalize(folder);
        var prefix = around.EndsWith('\\') ? around : around + "\\";
        return inside.Length > prefix.Length && inside.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     <paramref name="path"/> with every link and junction on the way followed, the folder's own and each one
    ///     above it: where the path really leads. Null for links that go round in circles, or that lead to something
    ///     that is not a whole path.
    /// </summary>
    public static string? Resolve(string path, Func<string, string?> linkTarget) => Resolve(path, _ => true, linkTarget, 0);

    private static string? Resolve(string path, Func<string, bool> mayFollow, Func<string, string?> linkTarget, int depth)
    {
        if (depth > 16)
        {
            return null;
        }

        // from the root down: C:\, C:\a, C:\a\b
        var steps = new List<string>();
        for (var step = WindowsPath.Normalize(path); step is not null; step = WindowsPath.Parent(step))
        {
            steps.Add(step);
        }

        steps.Reverse();

        var resolved = steps[0];
        foreach (var step in steps.Skip(1))
        {
            var next = (resolved.EndsWith('\\') ? resolved : resolved + "\\") + WindowsPath.LastPart(step);
            if (linkTarget(next) is { } target)
            {
                if (!WindowsPath.IsFullyQualified(target) || WindowsPath.HasRelativeParts(target) || !mayFollow(target))
                {
                    return null;
                }

                // the target may itself be reached through a link
                var led = Resolve(target, mayFollow, linkTarget, depth + 1);
                if (led is null)
                {
                    return null;
                }

                next = led;
            }

            resolved = next;
        }

        return resolved;
    }
}

/// <summary>
///     Keeps a download's own drag from coming back as a drop: the drag starts over the page, the page takes dropped
///     files to convert, and a download let go of over the window would otherwise be registered for conversion. The
///     shell remembers what it is dragging, and refuses a drop that names it during the drag or shortly after.
/// </summary>
public sealed class DragGuard
{
    /// <summary>How long after a drag ends a drop of its file is still the drag's own.</summary>
    public static readonly TimeSpan After = TimeSpan.FromSeconds(2);

    private readonly HashSet<string> dragged = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? ended;
    private bool dragging;

    /// <summary>Whether a drag out is under way.</summary>
    public bool Dragging => dragging;

    /// <summary>A drag out begins, carrying a file known by these <paramref name="paths"/> (as asked, and as resolved).</summary>
    public void Began(params string[] paths)
    {
        dragged.Clear();
        foreach (var path in paths)
        {
            dragged.Add(WindowsPath.Normalize(path));
        }

        dragging = true;
        ended = null;
    }

    /// <summary>The drag ended: dropped somewhere, or let go of.</summary>
    public void Ended(DateTimeOffset now)
    {
        dragging = false;
        ended = now;
    }

    /// <summary>
    ///     Whether a drop of <paramref name="dropped"/> on the page is the drag's own file coming back, and so not
    ///     taken: it names the dragged file while the drag lasts or within <see cref="After"/> of its end.
    /// </summary>
    public bool Refuses(IEnumerable<string?> dropped, DateTimeOffset now)
    {
        if (!dragging && (ended is not { } at || now - at > After || now < at))
        {
            return false;
        }

        return dropped.Any(path => path is not null && dragged.Contains(WindowsPath.Normalize(path)));
    }
}
