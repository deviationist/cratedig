// <copyright file="IntegrationTests.cs" company="Robert S.">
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
using System.Text.Json;
using Xunit;

namespace Cratedig.Desktop.Tests;

/// <summary>The taskbar number, keeping the PC awake, dragging a download out, and Show in folder's fallbacks.</summary>
public sealed class IntegrationTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // ---- the taskbar number ----

    [Fact]
    public void The_taskbar_counts_the_unread_private_messages_and_not_room_messages()
    {
        Assert.Equal(3, TaskbarBadge.Unread(Json("""{"conversations": {"unAcknowledgedMessages": 3}}""")));
        Assert.Equal(0, TaskbarBadge.Unread(Json("""{"roomsUnread": {"unreadMessages": 500}}""")));
        Assert.Equal(0, TaskbarBadge.Unread(Json("""{"conversations": {"unAcknowledgedMessages": -4}}""")));
        Assert.Equal(0, TaskbarBadge.Unread(Json("""{"conversations": {"unAcknowledgedMessages": "3"}}""")));
        Assert.Equal(0, TaskbarBadge.Unread(Json("[]")));
    }

    [Fact]
    public void No_number_for_none_and_no_more_than_two_digits()
    {
        Assert.Null(TaskbarBadge.Label(0));
        Assert.Null(TaskbarBadge.Label(-1));
        Assert.Equal("7", TaskbarBadge.Label(7));
        Assert.Equal("99", TaskbarBadge.Label(99));
        Assert.Equal("99+", TaskbarBadge.Label(100));
        Assert.Equal("99+", TaskbarBadge.Label(250));
    }

    [Fact]
    public void The_number_in_words()
    {
        Assert.Null(TaskbarBadge.Description(0));
        Assert.Equal("1 unread message", TaskbarBadge.Description(1));
        Assert.Equal("250 unread messages", TaskbarBadge.Description(250));
    }

    [Fact]
    public void The_tooltip_has_the_status_and_the_count_and_is_never_longer_than_windows_takes()
    {
        Assert.Equal("cratedig: Signed in as ana", TaskbarBadge.Tooltip("Signed in as ana", 0));
        Assert.Equal("cratedig: Signed in as ana, 3 unread messages", TaskbarBadge.Tooltip("Signed in as ana", 3));

        var tip = TaskbarBadge.Tooltip(new string('x', 300), 12);
        Assert.Equal(TaskbarBadge.LongestTooltip, tip.Length);
        Assert.EndsWith(", 12 unread messages", tip);
        Assert.Equal(TaskbarBadge.LongestTooltip, TaskbarBadge.Tooltip(new string('x', 300), 0).Length);
    }

    // ---- keeping the PC awake ----

    private static string Metrics(int downloading, int uploading, int queued = 0)
        => JsonSerializer.Serialize(new
        {
            downloads = new { inProgress = new { files = downloading }, queued = new { files = queued } },
            uploads = new { inProgress = new { files = uploading }, queued = new { files = 0 } },
        });

    [Fact]
    public void A_download_in_progress_keeps_the_pc_awake_and_so_does_an_upload()
    {
        Assert.True(KeepAwakeRule.Moving(Metrics(downloading: 1, uploading: 0)));
        Assert.True(KeepAwakeRule.Moving(Metrics(downloading: 0, uploading: 2)));
    }

    [Fact]
    public void A_queue_alone_does_not_nothing_moves()
        => Assert.False(KeepAwakeRule.Moving(Metrics(downloading: 0, uploading: 0, queued: 40)));

    [Fact]
    public void Nor_does_a_server_that_cannot_be_asked()
    {
        Assert.False(KeepAwakeRule.Moving(null));
        Assert.False(KeepAwakeRule.Moving(string.Empty));
        Assert.False(KeepAwakeRule.Moving("not json"));
        Assert.False(KeepAwakeRule.Moving("[]"));
        Assert.False(KeepAwakeRule.Moving("""{"downloads": {"inProgress": {"files": "1"}}}"""));
    }

    [Fact]
    public void The_reason_windows_shows_is_the_macs()
        => Assert.Equal("Transferring files", KeepAwakeRule.Reason);

    // ---- dragging a download out ----

    private const string Root = @"D:\Downloads\cratedig";

    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        @"D:\Downloads\cratedig\Album\01 Track.flac",
        @"D:\Elsewhere\secret.txt",
        @"E:\Music\cratedig\Album\02 Track.flac",
    };

    private static readonly Dictionary<string, string> Links = new(StringComparer.OrdinalIgnoreCase)
    {
        // a link in the folder that leads out of it, a junction above a file that leads out, and a moved downloads folder
        [@"D:\Downloads\cratedig\Album\link.txt"] = @"D:\Elsewhere\secret.txt",
        [@"D:\Downloads\cratedig\Out"] = @"D:\Elsewhere",
        [@"C:\Users\someone\Downloads"] = @"E:\Music",
        [@"D:\Downloads\cratedig\Loop"] = @"D:\Downloads\cratedig\Loop",
        [@"D:\Downloads\cratedig\Odd"] = @"..\Elsewhere",
    };

    private static bool IsFile(string path) => Files.Contains(path);

    private static string? LinkTarget(string path) => Links.GetValueOrDefault(path);

    private static string? Drag(string? path, string? root = Root) => FileDrag.For(path, root, IsFile, LinkTarget);

    [Fact]
    public void A_download_in_the_folder_can_be_dragged_out()
    {
        Assert.Equal(@"D:\Downloads\cratedig\Album\01 Track.flac", Drag(@"D:\Downloads\cratedig\Album\01 Track.flac"));

        // names compare as Windows compares them, and the path comes back with backslashes
        Assert.Equal(@"d:\downloads\CRATEDIG\Album\01 Track.flac", Drag("d:/downloads/CRATEDIG/Album/01 Track.flac", @"D:\Downloads\cratedig\"));
    }

    [Fact]
    public void A_folder_cannot()
    {
        Assert.Null(Drag(@"D:\Downloads\cratedig\Album"));
        Assert.Null(Drag(Root));
    }

    [Fact]
    public void Nor_a_file_elsewhere_on_the_pc()
    {
        Assert.Null(Drag(@"D:\Elsewhere\secret.txt"));
        Assert.Null(Drag(@"D:\Downloads\cratedig-other\x.flac"));
    }

    [Fact]
    public void Nor_a_link_in_the_folder_that_leads_out_of_it()
        => Assert.Null(Drag(@"D:\Downloads\cratedig\Album\link.txt"));

    [Fact]
    public void Nor_a_file_below_a_junction_that_leads_out()
        => Assert.Null(Drag(@"D:\Downloads\cratedig\Out\secret.txt"));

    [Fact]
    public void Nor_a_path_that_climbs_out()
    {
        Assert.Null(Drag(@"D:\Downloads\cratedig\..\..\Elsewhere\secret.txt"));
        Assert.Null(Drag(@"D:\Downloads\cratedig\Album\.\01 Track.flac"));
    }

    [Fact]
    public void Nor_a_file_that_is_gone()
        => Assert.Null(Drag(@"D:\Downloads\cratedig\Album\gone.flac"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"Album\01 Track.flac")]
    [InlineData(@"\Downloads\cratedig\Album\01 Track.flac")]
    [InlineData(@"\\?\D:\Downloads\cratedig\Album\01 Track.flac")]
    public void And_a_path_must_be_whole(string? path)
        => Assert.Null(Drag(path));

    [Fact]
    public void Without_a_downloads_folder_nothing_is_dragged()
    {
        Assert.Null(Drag(@"D:\Downloads\cratedig\Album\01 Track.flac", null));
        Assert.Null(Drag(@"D:\Downloads\cratedig\Album\01 Track.flac", "Downloads"));
    }

    [Fact]
    public void A_downloads_folder_reached_through_a_link_is_the_folder_it_leads_to()
        => Assert.Equal(
            @"E:\Music\cratedig\Album\02 Track.flac",
            Drag(@"C:\Users\someone\Downloads\cratedig\Album\02 Track.flac", @"C:\Users\someone\Downloads\cratedig"));

    [Fact]
    public void Links_that_go_round_or_lead_nowhere_whole_are_refused()
    {
        Assert.Null(Drag(@"D:\Downloads\cratedig\Loop\x.flac"));
        Assert.Null(Drag(@"D:\Downloads\cratedig\Odd\secret.txt"));
    }

    [Theory]
    [InlineData(@"\\other-pc\share\x.flac")]
    [InlineData(@"//other-pc/share/x.flac")]
    [InlineData(@"\\?\UNC\other-pc\share\x.flac")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData(@"\\?\D:\Downloads\cratedig\Album\01 Track.flac")]
    [InlineData(@"D:\Elsewhere\secret.txt")]
    public void A_path_outside_the_folder_is_refused_before_anything_on_disk_is_asked(string path)
    {
        // a share is signed in to with the user's account as soon as it is looked at: not even a look
        var asked = new List<string>();
        var file = FileDrag.For(path, Root, p => { asked.Add(p); return IsFile(p); }, p => { asked.Add(p); return LinkTarget(p); });

        Assert.Null(file);
        Assert.DoesNotContain(asked, p => p.StartsWith(@"\\", StringComparison.Ordinal) || p.Contains("Elsewhere", StringComparison.Ordinal));
    }

    [Fact]
    public void A_link_in_the_folder_that_leads_to_a_share_is_not_followed_there()
    {
        var asked = new List<string>();
        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [@"D:\Downloads\cratedig\Remote"] = @"\\other-pc\share",
        };

        var file = FileDrag.For(
            @"D:\Downloads\cratedig\Remote\x.flac",
            Root,
            p => { asked.Add(p); return true; },
            p => { asked.Add(p); return links.GetValueOrDefault(p); });

        Assert.Null(file);
        Assert.DoesNotContain(asked, p => p.StartsWith(@"\\", StringComparison.Ordinal));
    }

    [Fact]
    public void A_downloads_folder_on_a_share_still_gives_its_own_files()
    {
        const string share = @"\\nas\music\cratedig";
        Assert.Equal(
            @"\\nas\music\cratedig\Album\01.flac",
            FileDrag.For(@"\\nas\music\cratedig\Album\01.flac", share, p => p == @"\\nas\music\cratedig\Album\01.flac", _ => null));
        Assert.Null(FileDrag.For(@"\\nas\other\x.flac", share, _ => true, _ => null));
    }

    [Fact]
    public void A_path_reads_as_inside_a_folder_only_below_it()
    {
        Assert.True(FileDrag.IsInside(@"C:\a\b", @"C:\a"));
        Assert.True(FileDrag.IsInside(@"C:\a\b", @"c:\A\"));
        Assert.True(FileDrag.IsInside(@"C:\a", @"C:\"));
        Assert.False(FileDrag.IsInside(@"C:\a", @"C:\a"));
        Assert.False(FileDrag.IsInside(@"C:\ab", @"C:\a"));
    }

    // ---- the drag's own file coming back ----

    private const string Dragged = @"D:\Downloads\cratedig\Album\01 Track.flac";

    [Fact]
    public void A_drop_of_the_dragged_file_is_refused_during_the_drag_and_two_seconds_after()
    {
        var guard = new DragGuard();
        var start = DateTimeOffset.UnixEpoch;

        Assert.False(guard.Refuses([Dragged], start));

        guard.Began(Dragged);
        Assert.True(guard.Dragging);
        Assert.True(guard.Refuses([Dragged], start.AddSeconds(30)));
        Assert.True(guard.Refuses(["d:/downloads/cratedig/album/01 TRACK.flac"], start.AddSeconds(30)));

        guard.Ended(start.AddSeconds(40));
        Assert.False(guard.Dragging);
        Assert.True(guard.Refuses([Dragged], start.AddSeconds(40)));
        Assert.True(guard.Refuses([Dragged], start.AddSeconds(42)));
        Assert.False(guard.Refuses([Dragged], start.AddSeconds(42.1)));
    }

    [Fact]
    public void Another_file_dropped_meanwhile_is_taken()
    {
        var guard = new DragGuard();
        guard.Began(Dragged);

        Assert.False(guard.Refuses([@"C:\Music\other.flac", null], DateTimeOffset.UnixEpoch));
        Assert.False(guard.Refuses([], DateTimeOffset.UnixEpoch));

        // a drop that carries the dragged file among others is the drag's own
        Assert.True(guard.Refuses([@"C:\Music\other.flac", Dragged], DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void The_file_is_known_by_the_path_asked_and_the_path_it_leads_to()
    {
        var guard = new DragGuard();
        guard.Began(@"C:\Users\someone\Downloads\cratedig\a.flac", @"E:\Music\cratedig\a.flac");

        Assert.True(guard.Refuses([@"E:\Music\cratedig\a.flac"], DateTimeOffset.UnixEpoch));
        Assert.True(guard.Refuses([@"C:\Users\someone\Downloads\cratedig\a.flac"], DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void A_new_drag_forgets_the_one_before()
    {
        var guard = new DragGuard();
        guard.Began(Dragged);
        guard.Ended(DateTimeOffset.UnixEpoch);
        guard.Began(@"D:\Downloads\cratedig\Album\02.flac");

        Assert.False(guard.Refuses([Dragged], DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void A_drag_is_a_request_with_its_path()
    {
        Assert.Equal(new PageRequest.DragFile(Dragged), PageMessages.Parse(JsonSerializer.Serialize(new { action = "dragFile", path = Dragged })));
        Assert.Null(PageMessages.Parse("""{"action": "dragFile"}"""));
        Assert.Null(PageMessages.Parse("""{"action": "dragFile", "path": 4}"""));
        Assert.IsType<PageRequest.ChooseFiles>(PageMessages.Parse("""{"action": "chooseFiles"}"""));
        Assert.IsType<PageRequest.ChooseFolder>(PageMessages.Parse("""{"action": "chooseFolder"}"""));
    }

    // ---- the file pickers ----

    [Fact]
    public void The_picker_offers_audio_files_first_then_all_files()
    {
        var parts = FilePickers.ConvertFilter.Split('|');

        Assert.Equal(4, parts.Length);
        Assert.Equal("Audio files", parts[0]);
        Assert.Equal("All files", parts[2]);
        Assert.Equal("*.*", parts[3]);
        Assert.Equal(FilePickers.AudioExtensions.Count, parts[1].Split(';').Length);
        Assert.All(parts[1].Split(';'), pattern => Assert.Matches(@"^\*\.[a-z0-9]+$", pattern));
    }

    [Fact]
    public void The_audio_files_are_the_formats_the_server_converts()
    {
        // one or more extensions for each of the server's AudioFormats.Readable, and each named once
        foreach (var extension in new[] { "aiff", "aif", "wav", "flac", "m4a", "mp3", "aac", "ogg", "opus", "wma", "ape", "wv" })
        {
            Assert.Contains(extension, FilePickers.AudioExtensions);
        }

        Assert.Equal(FilePickers.AudioExtensions.Count, new HashSet<string>(FilePickers.AudioExtensions, StringComparer.OrdinalIgnoreCase).Count);
        Assert.DoesNotContain("exe", FilePickers.AudioExtensions);
    }

    [Fact]
    public void A_picker_opens_where_the_last_one_was_used_else_in_music_and_never_just_anywhere()
    {
        static bool There(string folder) => folder is @"D:\Rips" or @"C:\Users\someone\Music";

        Assert.Equal(@"D:\Rips", FilePickers.StartFolder(@"D:\Rips", @"C:\Users\someone\Music", There));
        Assert.Equal(@"C:\Users\someone\Music", FilePickers.StartFolder(null, @"C:\Users\someone\Music", There));

        // the folder chosen before has gone since (a drive unplugged)
        Assert.Equal(@"C:\Users\someone\Music", FilePickers.StartFolder(@"E:\Gone", @"C:\Users\someone\Music", There));

        // no Music folder either: left to Windows
        Assert.Null(FilePickers.StartFolder(null, string.Empty, There));
        Assert.Null(FilePickers.StartFolder(@"E:\Gone", @"F:\Music", There));
    }

    // ---- Show in folder, when Explorer does not find the file ----

    [Fact]
    public void A_download_explorer_cannot_find_falls_back_to_its_folders_as_far_as_the_downloads_folder()
        => Assert.Equal(
            [
                @"D:\Downloads\cratedig\Artist\Album\track.flac",
                @"D:\Downloads\cratedig\Artist\Album",
                @"D:\Downloads\cratedig\Artist",
                @"D:\Downloads\cratedig",
            ],
            ShowInFolder.Candidates(@"D:\Downloads\cratedig\Artist\Album\track.flac", Root));

    [Fact]
    public void A_file_elsewhere_falls_back_to_its_own_folder_only()
    {
        Assert.Equal([@"C:\Music\Album\a.mp3", @"C:\Music\Album"], ShowInFolder.Candidates(@"C:\Music\Album\a.mp3", Root));
        Assert.Equal([@"C:\Music\Album\a.mp3", @"C:\Music\Album"], ShowInFolder.Candidates(@"C:\Music\Album\a.mp3", null));
        Assert.Equal([@"C:\"], ShowInFolder.Candidates(@"C:\", Root));
    }

    [Fact]
    public void The_downloads_folder_itself_falls_back_to_the_folder_it_is_in()
        => Assert.Equal([Root, @"D:\Downloads"], ShowInFolder.Candidates(Root, Root));
}
