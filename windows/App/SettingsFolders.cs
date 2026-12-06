// <copyright file="SettingsFolders.cs" company="Robert S.">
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
using System.Windows;
using System.Windows.Interop;
using Cratedig.Desktop;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>
///     Windows' folders and the disk, as the folder rules ask about them (<see cref="SharedFolders"/>): the thin
///     Windows half, with the rules themselves in Core.
/// </summary>
internal sealed class WindowsFolders : IFolderProbe
{
    public static readonly WindowsFolders Disk = new();

    /// <summary>
    ///     The folders Windows knows by role, wherever the user moved them. <c>Environment.GetFolderPath</c> asks
    ///     Windows for each (the redirected path); Downloads, which it does not know, is given.
    /// </summary>
    /// <param name="downloads">The user's Downloads folder (<c>SHGetKnownFolderPath</c>).</param>
    public static KnownFolders Known(string downloads)
    {
        static string Of(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

        // set by OneDrive's sync client; a hint, checked beside the files' own attributes
        var oneDrive = new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .OfType<string>()
            .Where(WindowsPath.IsFullyQualified)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new KnownFolders(
            UserProfile: Of(Environment.SpecialFolder.UserProfile),
            Windows: Of(Environment.SpecialFolder.Windows),
            ProgramFiles: Of(Environment.SpecialFolder.ProgramFiles),
            ProgramFilesX86: Of(Environment.SpecialFolder.ProgramFilesX86),
            ProgramData: Of(Environment.SpecialFolder.CommonApplicationData),
            RoamingAppData: Of(Environment.SpecialFolder.ApplicationData),
            LocalAppData: Of(Environment.SpecialFolder.LocalApplicationData),
            Documents: Of(Environment.SpecialFolder.MyDocuments),
            Desktop: Of(Environment.SpecialFolder.DesktopDirectory),
            Downloads: downloads,
            Pictures: Of(Environment.SpecialFolder.MyPictures),
            Videos: Of(Environment.SpecialFolder.MyVideos),
            Music: Of(Environment.SpecialFolder.MyMusic),
            OneDrive: oneDrive);
    }

    public string? LinkTarget(string path)
    {
        try
        {
            return Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // not there, not ours to read, or a link that leads nowhere: taken as it stands
            return null;
        }
    }

    public FileAttributes? Attributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The first few hundred entries' attributes: reading them never downloads a file.</summary>
    public bool HoldsCloudFiles(string path)
    {
        try
        {
            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };
            return new DirectoryInfo(path)
                .EnumerateFileSystemInfos("*", options)
                .Take(300)
                .Any(entry => (entry.Attributes & SharedFolders.CloudAttributes) != 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }
}

/// <summary>
///     Choosing folders to share, with the checks in <see cref="SharedFolders"/>: used by the setup and by Settings. As
///     the Mac's <c>FolderPicker</c>; Windows' dialog takes several folders at once.
/// </summary>
internal static class FolderPicker
{
    /// <summary>
    ///     Asks for folders and adds to <paramref name="folders"/> those that may be shared. Returns why not, for those
    ///     that may not; null when there is nothing to say.
    /// </summary>
    public static string? Add(Window? owner, List<string> folders, Paths paths, string downloads, KnownFolders known)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose the folder your music is in",
            Multiselect = true,
        };
        if (Directory.Exists(known.Music))
        {
            dialog.InitialDirectory = known.Music;
        }

        if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true)
        {
            return null;
        }

        var chosen = dialog.FolderNames;
        var refused = Offer(owner, chosen, folders, paths, downloads, known, decline: chosen.Length > 1 ? "Skip It" : "Cancel");
        if (refused.Count == 0)
        {
            return null;
        }

        return chosen.Length == 1 ? refused[0].Reason : string.Join(" ", refused.Select(each => $"“{each.Name}”: {each.Reason}"));
    }

    /// <summary>
    ///     Puts each of <paramref name="offered"/> through the rules: added, asked about first, or refused. Returns the
    ///     refused, each with why.
    /// </summary>
    public static IReadOnlyList<(string Name, string Reason)> Offer(
        Window? owner,
        IEnumerable<string> offered,
        List<string> folders,
        Paths paths,
        string downloads,
        KnownFolders known,
        string decline)
    {
        var refused = new List<(string Name, string Reason)>();
        var handle = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;

        foreach (var each in offered)
        {
            var folder = Whole(each);
            var name = SharedFolders.DisplayName(folder);

            switch (SharedFolders.Check(folder, folders, paths, downloads, known, WindowsFolders.Disk))
            {
                case FolderVerdict.Ok:
                    folders.Add(folder);
                    break;
                case FolderVerdict.Confirm confirm:
                    if (Dialogs.Ask(handle, $"Share “{name}”?", confirm.Reason, "Share It", decline) == 0)
                    {
                        folders.Add(folder);
                    }

                    break;
                case FolderVerdict.Refuse refuse:
                    refused.Add((name, refuse.Reason));
                    break;
            }
        }

        return refused;
    }

    /// <summary>One folder, for downloads or for converted copies; null when none was chosen.</summary>
    public static string? One(Window? owner, string title, string? start)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
        {
            dialog.InitialDirectory = start;
        }

        return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true ? Whole(dialog.FolderName) : null;
    }

    /// <summary>The path in full, as Windows reads it; as it was given where Windows cannot say.</summary>
    private static string Whole(string path)
    {
        try
        {
            return WindowsPath.Normalize(Path.GetFullPath(path));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return path;
        }
    }
}
