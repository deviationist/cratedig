// <copyright file="FilesTests.cs" company="Robert S.">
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
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class FilesTests
{
    private static readonly HashSet<string> Files = new(System.StringComparer.OrdinalIgnoreCase)
    {
        @"D:\Downloads\cratedig\Artist\track.flac",
        @"\\nas\music\Album\a.mp3",
    };

    private static readonly HashSet<string> Folders = new(System.StringComparer.OrdinalIgnoreCase)
    {
        @"D:\Downloads\cratedig\Artist",
        @"D:\Downloads\cratedig",
        @"\\nas\music\Album",
        @"C:\",
    };

    private static bool Exists(string path) => Files.Contains(path) || Folders.Contains(path);

    private const string Downloads = @"D:\Downloads\cratedig";

    private static bool IsFolder(string path) => Folders.Contains(path);

    [Fact]
    public void A_download_that_is_there_is_shown_selected()
        => Assert.Equal(
            new FolderTarget.Select(@"D:\Downloads\cratedig\Artist\track.flac"),
            FolderTarget.For(@"D:\Downloads\cratedig\Artist\track.flac", Downloads, Exists, IsFolder));

    [Fact]
    public void A_download_that_has_gone_shows_the_folder_it_was_in()
        => Assert.Equal(
            new FolderTarget.Open(@"D:\Downloads\cratedig\Artist"),
            FolderTarget.For(@"D:\Downloads\cratedig\Artist\gone.flac", Downloads, Exists, IsFolder));

    [Fact]
    public void A_file_on_a_drive_outside_the_downloads_is_still_shown()
        => Assert.Equal(
            new FolderTarget.Open(@"C:\"),
            FolderTarget.For(@"C:\gone.flac", Downloads, Exists, IsFolder));

    [Fact]
    public void Forward_slashes_and_a_share_read_as_windows_paths()
    {
        Assert.Equal(
            new FolderTarget.Select(@"D:\Downloads\cratedig\Artist\track.flac"),
            FolderTarget.For("D:/Downloads/cratedig/Artist/track.flac", Downloads, Exists, IsFolder));

        // a share, where the downloads folder the user chose is on it
        Assert.Equal(
            new FolderTarget.Open(@"\\nas\music\Album"),
            FolderTarget.For(@"\\nas\music\Album\gone.mp3", @"\\nas\music", Exists, IsFolder));
    }

    [Theory]
    [InlineData(@"\\nas\music\Album\a.mp3", Downloads)]
    [InlineData(@"\\nas\music\Album\a.mp3", null)]
    [InlineData(@"\\nas\music\Album\a.mp3", @"\\nas\musicals")]
    [InlineData(@"//other-pc/share/x.flac", Downloads)]
    [InlineData(@"\\other-pc\share\x.flac", @"\\nas\music")]
    [InlineData(@"\\?\UNC\nas\music\Album\a.mp3", @"\\nas\music")]
    [InlineData(@"\\.\pipe\x", @"\\nas\music")]
    public void A_share_outside_the_downloads_or_a_device_path_is_refused_before_anything_on_disk_is_asked(string path, string? downloads)
    {
        // a share is signed in to with the user's account as soon as it is looked at: not even a look
        var asked = new List<string>();
        var target = FolderTarget.For(path, downloads, p => { asked.Add(p); return Exists(p); }, p => { asked.Add(p); return IsFolder(p); });

        Assert.Null(target);
        Assert.Empty(asked);
    }

    [Theory]
    [InlineData(@"Music\track.flac")]
    [InlineData(@"\Music\track.flac")]
    [InlineData(@"C:track.flac")]
    [InlineData(@"D:\Downloads\cratedig\..\..\Windows\notepad.exe")]
    [InlineData(@"\\?\C:\Windows\notepad.exe")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData(@"\\nas")]
    [InlineData(@"D:\Gone\too\track.flac")]
    [InlineData("")]
    [InlineData(null)]
    public void Nothing_is_shown_for_a_path_that_is_not_whole_reads_otherwise_or_whose_folder_has_gone(string? path)
        => Assert.Null(FolderTarget.For(path, Downloads, Exists, IsFolder));

    [Fact]
    public void Dropped_files_are_those_that_are_there_each_once()
    {
        var taken = DroppedFiles.Taken(
            [
                @"D:\Downloads\cratedig\Artist\track.flac",
                @"d:\downloads\cratedig\artist\TRACK.flac",
                @"D:\Downloads\cratedig\Artist",
                @"D:\Downloads\cratedig\Artist\gone.flac",
                @"relative\a.flac",
                @"D:\Downloads\cratedig\..\cratedig\Artist\track.flac",
                null,
            ],
            Exists);

        Assert.Equal([@"D:\Downloads\cratedig\Artist\track.flac", @"D:\Downloads\cratedig\Artist"], taken);
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData(@"c:/Music", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\server\share\Music", true)]
    [InlineData(@"\\server", false)]
    [InlineData(@"C:", false)]
    [InlineData(@"C:Music", false)]
    [InlineData(@"/Users/x/Music", false)]
    [InlineData("C:\\Mu\0sic", false)]
    public void Whole_windows_paths_are_told_apart_on_any_os(string path, bool whole)
        => Assert.Equal(whole, WindowsPath.IsFullyQualified(path));

    [Theory]
    [InlineData(@"C:\Music\Album", @"C:\Music")]
    [InlineData(@"C:\Music", @"C:\")]
    [InlineData(@"C:\", null)]
    [InlineData(@"\\nas\music\Album", @"\\nas\music")]
    [InlineData(@"\\nas\music", null)]
    [InlineData(@"C:\Music\Album\", @"C:\Music")]
    public void A_paths_folder(string path, string? parent)
        => Assert.Equal(parent, WindowsPath.Parent(path));

    [Fact]
    public void Shares_with_the_same_name_get_numbered_aliases_case_ignored()
    {
        Assert.Equal(
            @"[Music]C:\Users\someone\Music;[Music (2)]E:\Music;[music (3)]\\nas\share\music",
            SharedFolders.ServerValue([@"C:\Users\someone\Music", @"E:\Music\", @"\\nas\share\music"]));
    }

    [Fact]
    public void Brackets_cannot_close_an_alias_early_and_a_drive_is_named_for_its_letter()
    {
        Assert.Equal(@"[(weird) name]D:\x\[weird] name", SharedFolders.ServerValue([@"D:\x\[weird] name"]));
        Assert.Equal(@"[Drive E]E:\", SharedFolders.ServerValue([@"E:\"]));
    }
}
