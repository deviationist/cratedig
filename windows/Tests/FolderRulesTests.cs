// <copyright file="FolderRulesTests.cs" company="Robert S.">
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
using Xunit;

namespace Cratedig.Desktop.Tests;

/// <summary>What macos/Checks checks of SharedFolders, with Windows' folders.</summary>
public sealed class FolderRulesTests
{
    private const string Home = @"C:\Users\someone";

    private static readonly Paths Paths = Paths.Resolve(
        _ => null,
        roamingAppData: Home + @"\AppData\Roaming",
        localAppData: Home + @"\AppData\Local",
        downloadsFolder: Home + @"\Downloads",
        appFolder: Home + @"\AppData\Local\cratedig\current");

    private static readonly string Downloads = Home + @"\Downloads\cratedig";

    private static readonly KnownFolders Known = new(
        UserProfile: Home,
        Windows: @"C:\Windows",
        ProgramFiles: @"C:\Program Files",
        ProgramFilesX86: @"C:\Program Files (x86)",
        ProgramData: @"C:\ProgramData",
        RoamingAppData: Home + @"\AppData\Roaming",
        LocalAppData: Home + @"\AppData\Local",
        Documents: Home + @"\Documents",
        Desktop: Home + @"\Desktop",
        Downloads: Home + @"\Downloads",
        Pictures: Home + @"\Pictures",
        Videos: Home + @"\Videos",
        Music: Home + @"\Music",
        OneDrive: [Home + @"\OneDrive"]);

    /// <summary>A disk as a test describes it.</summary>
    private sealed class Disk : IFolderProbe
    {
        public Dictionary<string, string> Links { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, FileAttributes> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Cloud { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? LinkTarget(string path) => Links.GetValueOrDefault(path);

        public FileAttributes? Attributes(string path) => Folders.TryGetValue(path, out var attributes) ? attributes : null;

        public bool HoldsCloudFiles(string path) => Cloud.Contains(path);
    }

    private static readonly IFolderProbe Plain = new PlainFolders();

    private static FolderVerdict Verdict(string folder, string[]? chosen = null, IFolderProbe? disk = null, KnownFolders? known = null, string? downloads = null)
        => SharedFolders.Check(folder, chosen ?? [], Paths, downloads ?? Downloads, known ?? Known, disk ?? Plain);

    private static FolderVerdict DownloadsVerdict(string folder, string[]? shares = null, IFolderProbe? disk = null)
        => SharedFolders.CheckDownloads(folder, shares ?? [], Paths, Known, disk ?? Plain);

    [Theory]
    [InlineData(@"C:\Users\someone\Music")]
    [InlineData(@"C:\Users\someone\Music\Collection\Techno")]
    [InlineData(@"D:\Albums")]
    [InlineData(@"C:\Music")]
    [InlineData(@"\\nas\media\Music")]
    [InlineData(@"c:/users/someone/music/")]
    public void A_music_folder_is_shared_without_a_question(string folder)
        => Assert.IsType<FolderVerdict.Ok>(Verdict(folder));

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"c:\")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\WINDOWS\Media")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Program Files\Some App\Sounds")]
    [InlineData(@"C:\Program Files (x86)\Some App")]
    [InlineData(@"C:\ProgramData")]
    [InlineData(@"C:\ProgramData\Some App")]
    [InlineData(@"C:\Users\someone")]
    [InlineData(@"C:\USERS\SOMEONE\")]
    [InlineData(@"C:\Users\someone\AppData")]
    [InlineData(@"C:\Users\someone\AppData\Roaming\Some App")]
    [InlineData(@"C:\Users\someone\AppData\Local\Temp")]
    [InlineData(@"C:\Users\someone\AppData\LocalLow\Some App")]
    [InlineData(@"C:\Users\someone\.ssh")]
    [InlineData(@"C:\Users\someone\Music\.secret")]
    public void What_is_plainly_not_a_music_folder_is_refused(string folder)
        => Assert.IsType<FolderVerdict.Refuse>(Verdict(folder));

    [Theory]
    [InlineData(@"\\?\C:\Users\someone\Music")]
    [InlineData(@"\\.\C:\Music")]
    [InlineData(@"Music")]
    [InlineData(@"C:Music")]
    [InlineData(@"\\nas")]
    [InlineData(@"C:\Users\someone\Music\..\..")]
    [InlineData("")]
    public void A_path_that_is_not_a_whole_one_or_a_device_path_is_refused(string folder)
    {
        Assert.IsType<FolderVerdict.Refuse>(Verdict(folder));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(folder));
    }

    [Fact]
    public void Cratedigs_own_folders_are_refused()
    {
        Assert.IsType<FolderVerdict.Refuse>(Verdict(Paths.Home));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(Paths.Incomplete));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(Paths.WebViewData));

        // a test's own home, outside AppData
        var elsewhere = Paths.Resolve(name => name == "CRATEDIG_HOME" ? @"D:\cratedig-home" : null, @"C:\r", @"C:\l", @"C:\d", @"C:\app");
        var refused = Assert.IsType<FolderVerdict.Refuse>(SharedFolders.Check(@"D:\cratedig-home\incomplete", [], elsewhere, Downloads, Known, Plain));
        Assert.Contains("own files", refused.Reason);
        Assert.IsType<FolderVerdict.Refuse>(SharedFolders.Check(@"D:\", [], elsewhere, Downloads, Known, Plain));
    }

    [Fact]
    public void The_downloads_folder_and_one_that_holds_it_are_refused()
    {
        var refused = Assert.IsType<FolderVerdict.Refuse>(Verdict(Downloads));
        Assert.Contains("downloads folder", refused.Reason);
        Assert.IsType<FolderVerdict.Refuse>(Verdict(Home + @"\Downloads"));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(Downloads + @"\Albums"));
    }

    [Fact]
    public void A_folder_shared_already_or_inside_or_around_one_is_refused()
    {
        var music = Home + @"\Music";
        Assert.Contains("already", Assert.IsType<FolderVerdict.Refuse>(Verdict(music, [music])).Reason);
        Assert.IsType<FolderVerdict.Refuse>(Verdict(@"C:\USERS\SOMEONE\MUSIC", [music]));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(music + @"\Techno", [music]));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(music, [music + @"\Techno"]));

        // a name that only starts the same is another folder
        Assert.IsType<FolderVerdict.Ok>(Verdict(Home + @"\Music 2", [music]));
    }

    [Theory]
    [InlineData(@"C:\Users\someone\Documents")]
    [InlineData(@"C:\Users\someone\Desktop")]
    [InlineData(@"C:\Users\someone\Pictures")]
    [InlineData(@"C:\Users\someone\Videos")]
    [InlineData(@"D:\")]
    [InlineData(@"\\nas\media")]
    public void A_folder_that_holds_more_than_music_is_shared_only_once_confirmed(string folder)
    {
        var asked = Assert.IsType<FolderVerdict.Confirm>(Verdict(folder));
        Assert.Contains("more than music", asked.Reason);
    }

    [Fact]
    public void Downloads_is_asked_about_once_cratedigs_downloads_are_elsewhere()
        => Assert.IsType<FolderVerdict.Confirm>(Verdict(Home + @"\Downloads", downloads: @"D:\New"));

    [Fact]
    public void A_moved_documents_folder_is_still_documents()
    {
        var moved = Known with { Documents = @"D:\Papers" };
        Assert.IsType<FolderVerdict.Confirm>(Verdict(@"D:\Papers", known: moved));
        Assert.IsType<FolderVerdict.Ok>(Verdict(Home + @"\Documents", known: moved));
    }

    [Fact]
    public void A_onedrive_folder_is_asked_about_and_the_question_says_what_may_happen()
    {
        var asked = Assert.IsType<FolderVerdict.Confirm>(Verdict(Home + @"\OneDrive\Music"));
        Assert.Contains("OneDrive", asked.Reason);
        Assert.Contains("Always keep on this device", asked.Reason);
        Assert.DoesNotContain("more than music", asked.Reason);

        // Documents moved into OneDrive by its folder backup: both said
        var backedUp = Known with { Documents = Home + @"\OneDrive\Documents" };
        var both = Assert.IsType<FolderVerdict.Confirm>(Verdict(Home + @"\OneDrive\Documents", known: backedUp));
        Assert.Contains("more than music", both.Reason);
        Assert.Contains("OneDrive", both.Reason);
    }

    [Fact]
    public void A_folder_with_a_cloud_attribute_or_cloud_files_in_it_is_onedrives_too()
    {
        var disk = new Disk();
        disk.Folders[@"D:\Synced"] = FileAttributes.Directory | (FileAttributes)0x400000;
        disk.Folders[@"D:\Pinned"] = FileAttributes.Directory | (FileAttributes)0x80000;
        disk.Folders[@"D:\Local"] = FileAttributes.Directory | FileAttributes.ReparsePoint;
        disk.Cloud.Add(@"D:\Mixed");

        Assert.True(SharedFolders.IsOneDrive(@"D:\Synced", Known, disk));
        Assert.True(SharedFolders.IsOneDrive(@"D:\Pinned", Known, disk));
        Assert.True(SharedFolders.IsOneDrive(@"D:\Mixed", Known, disk));
        Assert.False(SharedFolders.IsOneDrive(@"D:\Local", Known, disk));
        Assert.False(SharedFolders.IsOneDrive(Home + @"\Music", Known, disk));
        Assert.IsType<FolderVerdict.Confirm>(Verdict(@"D:\Synced", disk: disk));
    }

    [Fact]
    public void A_hidden_or_system_folder_is_refused_and_so_is_one_inside_it_but_not_a_drives_root()
    {
        var disk = new Disk();
        disk.Folders[@"D:\"] = FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System;
        disk.Folders[@"D:\Vault"] = FileAttributes.Directory | FileAttributes.Hidden;
        disk.Folders[@"D:\$RECYCLE.BIN"] = FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System;
        disk.Folders[@"D:\Music"] = FileAttributes.Directory;

        Assert.Contains("hidden", Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\Vault", disk: disk)).Reason);
        Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\Vault\Music", disk: disk));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\$Recycle.Bin\S-1-5", disk: disk));
        Assert.IsType<FolderVerdict.Ok>(Verdict(@"D:\Music", disk: disk));
        Assert.IsType<FolderVerdict.Confirm>(Verdict(@"D:\", disk: disk));
        Assert.Contains("Explorer", Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(@"D:\Vault", disk: disk)).Reason);
    }

    [Fact]
    public void Links_are_followed_the_folders_own_and_those_above_it()
    {
        var disk = new Disk();
        disk.Links[@"D:\Shortcut"] = @"C:\Windows\Media";
        disk.Links[@"D:\Library"] = Home + @"\Music";
        disk.Links[@"D:\Loop"] = @"D:\Loop";

        // a junction to a part of Windows is a part of Windows
        Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\Shortcut", disk: disk));

        // a link above the folder: D:\Library\Techno is Music\Techno, inside what is shared
        Assert.Equal(Home + @"\Music\Techno", SharedFolders.Resolved(@"D:\Library\Techno", disk));
        Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\Library\Techno", [Home + @"\Music"], disk));
        Assert.IsType<FolderVerdict.Ok>(Verdict(@"D:\Library\Techno", disk: disk));

        // a link that leads to itself ends where it stands
        Assert.Equal(@"D:\Loop\Music", SharedFolders.Resolved(@"D:\Loop\Music", disk));
    }

    [Fact]
    public void A_folder_with_a_semicolon_is_refused_in_plain_words()
    {
        var refused = Assert.IsType<FolderVerdict.Refuse>(Verdict(@"D:\Music; rips"));
        Assert.Contains("semicolon", refused.Reason);
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(@"D:\New; downloads"));
    }

    [Fact]
    public void Where_downloads_may_go()
    {
        Assert.IsType<FolderVerdict.Ok>(DownloadsVerdict(Downloads));
        Assert.IsType<FolderVerdict.Ok>(DownloadsVerdict(Home + @"\Music\New"));
        Assert.IsType<FolderVerdict.Ok>(DownloadsVerdict(@"D:\New"));
        Assert.IsType<FolderVerdict.Ok>(DownloadsVerdict(Home + @"\OneDrive\Music\New"));

        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Home));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(@"C:\"));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(@"C:\Users"));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(@"C:\Program Files\Some App"));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Home + @"\.downloads"));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Home + @"\AppData\Local\Downloads"));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Paths.Home));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Home + @"\Music\New", [Home + @"\Music"]));
        Assert.IsType<FolderVerdict.Refuse>(DownloadsVerdict(Home + @"\Music", [Home + @"\music\Techno"]));
    }

    [Fact]
    public void Shares_get_aliases_numbered_where_two_are_the_same_whatever_their_case()
    {
        Assert.Equal(
            @"[Music]C:\Users\someone\Music;[Music (2)]D:\Music;[music (3)]E:\music",
            SharedFolders.ServerValue([Home + @"\Music", @"D:\Music", @"E:\music\"]));
        Assert.Equal(@"[(weird) name]D:\[weird] name", SharedFolders.ServerValue([@"D:\[weird] name"]));
        Assert.Equal(@"[Drive D]D:\;[media]\\nas\media", SharedFolders.ServerValue([@"D:\", @"\\nas\media"]));
    }

    [Fact]
    public void A_folder_is_called_by_its_own_name_and_a_drive_by_its_root()
    {
        Assert.Equal("Music", SharedFolders.DisplayName(Home + @"\Music\"));
        Assert.Equal(@"D:\", SharedFolders.DisplayName(@"D:\"));
        Assert.Equal(@"\\nas\media", SharedFolders.DisplayName(@"\\nas\media\"));
    }
}
