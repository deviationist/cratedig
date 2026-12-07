// <copyright file="SharedFolders.cs" company="Robert S.">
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
using System.IO;
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>Whether a folder may be shared, or take downloads.</summary>
public abstract record FolderVerdict
{
    public sealed record Ok : FolderVerdict;

    /// <summary>Allowed, after the user confirms: the folder is likely to hold more than music, or is kept in the cloud.</summary>
    public sealed record Confirm(string Reason) : FolderVerdict;

    public sealed record Refuse(string Reason) : FolderVerdict;
}

/// <summary>
///     The folders Windows knows by role, wherever the user moved them: read by the app (Windows' own calls) and
///     handed to the rules, so the rules run and are tested on any OS. A moved Documents folder is still Documents.
/// </summary>
/// <param name="UserProfile">The user's own folder, <c>C:\Users\name</c>.</param>
/// <param name="Windows">Windows' folder; its drive is the system drive.</param>
/// <param name="ProgramFiles">Program Files.</param>
/// <param name="ProgramFilesX86">Program Files (x86).</param>
/// <param name="ProgramData">ProgramData.</param>
/// <param name="RoamingAppData">The user's <c>AppData\Roaming</c>.</param>
/// <param name="LocalAppData">The user's <c>AppData\Local</c>.</param>
/// <param name="Documents">Documents.</param>
/// <param name="Desktop">Desktop.</param>
/// <param name="Downloads">Downloads.</param>
/// <param name="Pictures">Pictures.</param>
/// <param name="Videos">Videos.</param>
/// <param name="Music">Music: where the folder picker starts.</param>
/// <param name="OneDrive">
///     OneDrive's folders, as its sync client names them in the environment (<c>OneDrive</c>,
///     <c>OneDriveConsumer</c>, <c>OneDriveCommercial</c>). A hint, since Microsoft documents none of them.
/// </param>
public sealed record KnownFolders(
    string UserProfile,
    string Windows,
    string ProgramFiles,
    string ProgramFilesX86,
    string ProgramData,
    string RoamingAppData,
    string LocalAppData,
    string Documents,
    string Desktop,
    string Downloads,
    string Pictures,
    string Videos,
    string Music,
    IReadOnlyList<string> OneDrive);

/// <summary>What the rules ask of the disk. The app answers with Windows' own calls; a test answers from a list.</summary>
public interface IFolderProbe
{
    /// <summary>Where <paramref name="path"/> leads when it is itself a link or a junction; null when it is not one.</summary>
    string? LinkTarget(string path);

    /// <summary>The attributes of the folder at <paramref name="path"/>; null when it cannot be read.</summary>
    FileAttributes? Attributes(string path);

    /// <summary>
    ///     Whether anything directly in <paramref name="path"/> carries a cloud attribute
    ///     (<see cref="SharedFolders.CloudAttributes"/>). Reading attributes never downloads a file.
    /// </summary>
    bool HoldsCloudFiles(string path);
}

/// <summary>A disk with no links, no hidden folders and nothing in the cloud.</summary>
public sealed class PlainFolders : IFolderProbe
{
    public string? LinkTarget(string path) => null;

    public FileAttributes? Attributes(string path) => null;

    public bool HoldsCloudFiles(string path) => false;
}

/// <summary>
///     Which folders may be shared, and how they are named to others.
/// </summary>
/// <remarks>
///     The server shares only music under the desktop profile, and never hidden files or links that lead out of a
///     share. This is the first line, before any of that: a folder that is plainly not a music folder is refused
///     before anything in it is looked at, and one that holds more than music is shared only once the user has said so
///     knowing that. As the Mac's SharedFolders.swift, with Windows' folders (docs/plans/windows-app.md, "Settings and
///     setup"). Paths are compared with case ignored, after links are followed.
/// </remarks>
public static class SharedFolders
{
    /// <summary>
    ///     The attributes Windows puts on files and folders a sync app (OneDrive, and others built on the same
    ///     feature) keeps in the cloud: offline, recall on open, recall on data access, pinned and unpinned. .NET
    ///     names only the first.
    /// </summary>
    public const FileAttributes CloudAttributes = (FileAttributes)(0x1000 | 0x40000 | 0x400000 | 0x80000 | 0x100000);

    /// <summary>Whether <paramref name="folder"/> may be shared, beside those <paramref name="chosen"/> already.</summary>
    /// <param name="folder">The folder, as a whole path.</param>
    /// <param name="chosen">The folders shared already.</param>
    /// <param name="paths">The app's own folders, which are never shared.</param>
    /// <param name="downloads">Where finished downloads go: shared by its own switch.</param>
    /// <param name="known">Windows' folders.</param>
    /// <param name="probe">The disk.</param>
    public static FolderVerdict Check(string folder, IEnumerable<string> chosen, Paths paths, string downloads, KnownFolders known, IFolderProbe probe)
    {
        if (!WindowsPath.IsFullyQualified(folder) || WindowsPath.HasRelativeParts(folder))
        {
            return new FolderVerdict.Refuse("That is not a folder cratedig can share. Choose a folder on a drive or a network share.");
        }

        var path = Resolved(folder, probe);

        // the server takes its shares as one list separated by semicolons
        if (path.Contains(';') || WindowsPath.Normalize(folder).Contains(';'))
        {
            return new FolderVerdict.Refuse("That folder has a semicolon (;) in its path, which cratedig cannot share. Rename it, or choose another folder.");
        }

        if (IsWholeComputer(path, known, probe))
        {
            return new FolderVerdict.Refuse("That is the whole computer, not a music folder.");
        }

        if (IsPartOfWindows(path, known, probe))
        {
            return new FolderVerdict.Refuse("That is a part of Windows, not a music folder.");
        }

        if (Same(path, Resolved(known.UserProfile, probe)))
        {
            return new FolderVerdict.Refuse("That is your whole user folder, with your documents and settings in it. Choose the folder your music is in, such as Music.");
        }

        if (IsInAppData(path, known, probe))
        {
            return new FolderVerdict.Refuse("That is inside AppData, where apps keep their data, not a music folder.");
        }

        if (IsHidden(path, probe))
        {
            return new FolderVerdict.Refuse("That folder is hidden. Hidden folders hold settings and keys, not music.");
        }

        if (OwnFolders(paths).Select(own => Resolved(own, probe)).Any(own => Overlap(path, own)))
        {
            return new FolderVerdict.Refuse("That folder holds cratedig\u2019s own files.");
        }

        foreach (var other in chosen.Where(WindowsPath.IsFullyQualified).Select(other => Resolved(other, probe)))
        {
            if (Same(other, path))
            {
                return new FolderVerdict.Refuse("That folder is shared already.");
            }

            if (Overlap(path, other))
            {
                return new FolderVerdict.Refuse("That folder is inside one already shared, or holds one. Share one or the other.");
            }
        }

        if (WindowsPath.IsFullyQualified(downloads) && Overlap(path, Resolved(downloads, probe)))
        {
            return new FolderVerdict.Refuse("That is cratedig\u2019s downloads folder, or holds it. Use \u201CShare your downloads\u201D for that.");
        }

        var name = DisplayName(folder);
        var reasons = new List<string>();

        var broad = new[] { known.Documents, known.Desktop, known.Downloads, known.Pictures, known.Videos }
            .Where(WindowsPath.IsFullyQualified)
            .Select(each => Resolved(each, probe));
        if (broad.Any(each => Same(each, path)) || WindowsPath.Parent(path) is null)
        {
            reasons.Add($"\u201C{name}\u201D probably holds more than music. Only music files, and the cover pictures beside them, will be shared, and nothing else in it is seen. A folder just for music is still the safer choice.");
        }

        if (IsOneDrive(path, known, probe))
        {
            reasons.Add($"\u201C{name}\u201D is kept by OneDrive. Files kept only in the cloud may not be shared, or may be downloaded to this PC when the folder is scanned. Choosing \u201CAlways keep on this device\u201D for the folder in Explorer avoids both.");
        }

        return reasons.Count > 0 ? new FolderVerdict.Confirm(string.Join(" ", reasons)) : new FolderVerdict.Ok();
    }

    /// <summary>
    ///     Whether <paramref name="folder"/> may take finished downloads: somewhere the user can find them, that is not
    ///     Windows', an app's or a hidden folder, and that does not overlap a shared folder (the downloads are shared
    ///     on their own, when they are, and the server refuses shares that overlap).
    /// </summary>
    public static FolderVerdict CheckDownloads(string folder, IEnumerable<string> shares, Paths paths, KnownFolders known, IFolderProbe probe)
    {
        if (!WindowsPath.IsFullyQualified(folder) || WindowsPath.HasRelativeParts(folder))
        {
            return new FolderVerdict.Refuse("That is not a folder cratedig can use. Choose a folder on a drive or a network share.");
        }

        var path = Resolved(folder, probe);

        // shared, when it is, in the same list as the shares
        if (path.Contains(';') || WindowsPath.Normalize(folder).Contains(';'))
        {
            return new FolderVerdict.Refuse("That folder has a semicolon (;) in its path, which cratedig cannot use. Rename it, or choose another folder.");
        }

        if (IsWholeComputer(path, known, probe) || Same(path, Resolved(known.UserProfile, probe)))
        {
            return new FolderVerdict.Refuse("Choose a folder of its own for downloads, such as one inside Downloads or Music.");
        }

        if (IsPartOfWindows(path, known, probe))
        {
            return new FolderVerdict.Refuse("That is a part of Windows.");
        }

        if (IsHidden(path, probe))
        {
            return new FolderVerdict.Refuse("That folder is hidden, so you would not find your downloads in Explorer.");
        }

        if (IsInAppData(path, known, probe))
        {
            return new FolderVerdict.Refuse("That is inside AppData, where apps keep their data.");
        }

        if (OwnFolders(paths).Select(own => Resolved(own, probe)).Any(own => Overlap(path, own)))
        {
            return new FolderVerdict.Refuse("That folder holds cratedig\u2019s own files.");
        }

        if (shares.Where(WindowsPath.IsFullyQualified).Select(share => Resolved(share, probe)).Any(share => Overlap(path, share)))
        {
            return new FolderVerdict.Refuse("That folder is inside a shared folder, or holds one. Choose one apart from what you share.");
        }

        return new FolderVerdict.Ok();
    }

    /// <summary>
    ///     Whether <paramref name="folder"/> is OneDrive's, or another sync app's of the same kind: inside a folder the
    ///     sync client names, or carrying a cloud attribute itself, or holding something that does.
    /// </summary>
    public static bool IsOneDrive(string folder, KnownFolders known, IFolderProbe probe)
    {
        var path = Resolved(folder, probe);
        if (known.OneDrive.Where(WindowsPath.IsFullyQualified).Any(root => Within(path, Resolved(root, probe))))
        {
            return true;
        }

        return (probe.Attributes(path) is { } attributes && (attributes & CloudAttributes) != 0) || probe.HoldsCloudFiles(path);
    }

    /// <summary>
    ///     The server's form of the shares (<c>SLSKD_SHARED_DIR</c>): each with an alias, its folder's own name,
    ///     numbered where two would be the same (case ignored), since the server refuses shares that collide. Others
    ///     see the alias, never where the folder is. As the Mac's <c>SharedFolders.serverValue</c>.
    /// </summary>
    public static string ServerValue(IEnumerable<string> folders)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return string.Join(';', folders.Select(WindowsPath.Normalize).Select(folder =>
        {
            var name = WindowsPath.LastPart(folder);
            if (name.Length == 0 || name.EndsWith(':'))
            {
                // a drive's root: named after its letter
                name = "Drive " + name.TrimEnd(':');
            }

            var basis = name.Replace(']', ')').Replace('[', '(');
            var alias = basis;
            for (var n = 2; taken.Contains(alias); n++)
            {
                alias = $"{basis} ({n})";
            }

            taken.Add(alias);
            return $"[{alias}]{folder}";
        }));
    }

    /// <summary>
    ///     <paramref name="path"/> with backslashes only, no separator at its end, and every link and junction on the
    ///     way followed: each part from the drive down is asked about in turn, since Windows' own call follows only
    ///     the last.
    /// </summary>
    public static string Resolved(string path, IFolderProbe probe)
    {
        var normalized = WindowsPath.Normalize(path);
        var parts = new List<string>();
        var root = normalized;
        while (WindowsPath.Parent(root) is { } parent)
        {
            parts.Insert(0, WindowsPath.LastPart(root));
            root = parent;
        }

        var current = root;

        // each link followed once: one that leads back into itself ends where it stands
        var followed = 0;
        foreach (var part in parts)
        {
            var next = current.EndsWith('\\') ? current + part : current + "\\" + part;
            if (followed < 32 && probe.LinkTarget(next) is { } target && WindowsPath.IsFullyQualified(target))
            {
                followed++;
                next = WindowsPath.Normalize(target);
            }

            current = next;
        }

        return current;
    }

    /// <summary>What a folder is called in a question: its own name, or the whole of a drive's or a share's root.</summary>
    public static string DisplayName(string folder)
    {
        var normalized = WindowsPath.Normalize(folder);
        return WindowsPath.Parent(normalized) is null ? normalized : WindowsPath.LastPart(normalized);
    }

    private static IEnumerable<string> OwnFolders(Paths paths)
    {
        yield return paths.Home;
        yield return paths.Incomplete;

        // WebView2's data, and the folder the app is installed in beside it
        if (WindowsPath.Parent(paths.WebViewData) is { } local)
        {
            yield return local;
        }
    }

    /// <summary>The system drive's root, or the folder every user's folder is in.</summary>
    private static bool IsWholeComputer(string path, KnownFolders known, IFolderProbe probe)
    {
        var windows = Resolved(known.Windows, probe);
        if (WindowsPath.Parent(path) is null && Same(path, Root(windows)))
        {
            return true;
        }

        return WindowsPath.Parent(Resolved(known.UserProfile, probe)) is { } users && WindowsPath.Parent(users) is not null && Same(path, users);
    }

    private static bool IsPartOfWindows(string path, KnownFolders known, IFolderProbe probe)
        => new[] { known.Windows, known.ProgramFiles, known.ProgramFilesX86, known.ProgramData }
            .Where(WindowsPath.IsFullyQualified)
            .Any(system => Within(path, Resolved(system, probe)));

    private static bool IsInAppData(string path, KnownFolders known, IFolderProbe probe)
    {
        var folders = new List<string> { known.RoamingAppData, known.LocalAppData };

        // AppData itself, and LocalLow beside the two
        if (WindowsPath.IsFullyQualified(known.UserProfile))
        {
            folders.Add(WindowsPath.Normalize(known.UserProfile) + "\\AppData");
        }

        return folders.Where(WindowsPath.IsFullyQualified).Any(data => Within(path, Resolved(data, probe)));
    }

    /// <summary>
    ///     Hidden or a system folder, itself or any folder it is in, below the drive's root (which has both attributes
    ///     and is not hidden); or named with a leading dot, as the folders that hold keys and settings are.
    /// </summary>
    private static bool IsHidden(string path, IFolderProbe probe)
    {
        for (var at = path; WindowsPath.Parent(at) is { } parent; at = parent)
        {
            if (WindowsPath.LastPart(at).StartsWith('.'))
            {
                return true;
            }

            if (probe.Attributes(at) is { } attributes && (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string Root(string path)
    {
        var root = path;
        while (WindowsPath.Parent(root) is { } parent)
        {
            root = parent;
        }

        return root;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    private static bool Within(string path, string folder)
        => Same(path, folder) || path.StartsWith(folder.EndsWith('\\') ? folder : folder + "\\", StringComparison.OrdinalIgnoreCase);

    private static bool Overlap(string a, string b) => Within(a, b) || Within(b, a);
}
