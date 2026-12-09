// <copyright file="SendNameSuggestionsTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Send;

using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using slskd.Tests.Unit.Player;
using slskd.Transfers.Send;
using Xunit;

/// <summary>
///     The rules a name is suggested by from a file's tags: what is taken, how it is put together, and how it is made
///     safe for every file system; then the tags read from real small files.
/// </summary>
public sealed class SendNameSuggestionsTests : IDisposable
{
    public SendNameSuggestionsTests()
    {
        Temp = Path.Combine(Path.GetTempPath(), $"slskd.names.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Temp);
    }

    private string Temp { get; }

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    [Theory]
    [InlineData("Artist", "Title", null, "Artist - Title")]
    [InlineData("Artist", "Title (Extended Mix)", null, "Artist - Title (Extended Mix)")]
    [InlineData("Artist", "Title", "Extended Mix", "Artist - Title (Extended Mix)")]
    [InlineData("Artist", "Title", "(Extended Mix)", "Artist - Title (Extended Mix)")]
    [InlineData("Artist", "Title (Extended Mix)", "extended mix", "Artist - Title (Extended Mix)")]
    [InlineData("  Artist  ", "  Title   Two ", "  ", "Artist - Title Two")]
    public void A_name_is_the_artist_then_the_title_with_the_mix_where_the_title_lacks_it(string artist, string title, string mix, string expected)
    {
        var (stem, reason) = SendNameSuggestions.Suggest(new SendNameTags(artist, title, mix), ".flac");

        Assert.Null(reason);
        Assert.Equal(expected, stem);
    }

    [Theory]
    [InlineData("Artist feat. Other", "Title", "Artist feat. Other - Title")]
    [InlineData("Artist", "Title (feat. Other) [Someone Remix]", "Artist - Title (feat. Other) [Someone Remix]")]
    [InlineData("artist FT. other", "tITLE", "artist FT. other - tITLE")]
    public void A_featured_artist_and_the_case_stay_as_the_tags_have_them(string artist, string title, string expected)
    {
        Assert.Equal(expected, SendNameSuggestions.Suggest(new SendNameTags(artist, title, null), ".flac").Stem);
    }

    [Theory]
    [InlineData("Artist", null, "it has no title tag")]
    [InlineData(null, "Title", "it has no artist tag")]
    [InlineData("Artist", "???", "its title tag holds nothing a file name can")]
    [InlineData("<*>", "Title", "its artist tag holds nothing a file name can")]
    public void Thin_tags_suggest_nothing_and_say_why(string artist, string title, string expected)
    {
        var (stem, reason) = SendNameSuggestions.Suggest(new SendNameTags(artist, title, null), ".flac");

        Assert.Null(stem);
        Assert.Equal(expected, reason);
    }

    [Fact]
    public void Tags_that_cannot_be_read_suggest_nothing()
    {
        Assert.Equal((null, "its tags could not be read"), SendNameSuggestions.Suggest(null, ".flac"));
    }

    [Theory]
    [InlineData("AC/DC", "AC-DC")]
    [InlineData("A / B", "A - B")]
    [InlineData("Back\\Slash|Pipe", "Back-Slash-Pipe")]
    [InlineData("Title: The Sequel", "Title - The Sequel")]
    [InlineData("12:34", "12-34")]
    [InlineData("Why? <Because> *", "Why Because")]
    [InlineData("Say \"Hello\"", "Say 'Hello'")]
    [InlineData("Line\nBreak\tTab", "Line Break Tab")]
    [InlineData("Café", "Café")]
    [InlineData("Björk", "Björk")]
    public void Characters_a_file_name_cannot_hold_are_replaced_or_dropped(string text, string expected)
    {
        Assert.Equal(expected, SendNameSuggestions.Clean(text));
    }

    [Fact]
    public void Every_suggestion_passes_the_names_send_takes()
    {
        var (stem, _) = SendNameSuggestions.Suggest(new SendNameTags(".hidden/Artist:", "Title?...", "  "), ".flac");

        Assert.Equal("hidden-Artist - Title", stem);
        Assert.Null(SendNames.Problem(stem + ".flac"));
    }

    [Theory]
    [InlineData("CON.flac")]
    [InlineData("nul.flac")]
    [InlineData("COM1.flac")]
    [InlineData("LPT9.mp3")]
    [InlineData("CON.tar.flac")]
    public void A_typed_name_that_is_a_Windows_device_is_refused(string name)
    {
        Assert.Contains("device name", SendNames.Problem(name));
    }

    [Theory]
    [InlineData("CONTROL.flac")]
    [InlineData("Console - Title.flac")]
    [InlineData("COM10.flac")]
    public void A_typed_name_that_only_starts_like_a_device_is_taken(string name)
    {
        Assert.Null(SendNames.Problem(name));
    }

    [Theory]
    [InlineData("CON", "CON_")]
    [InlineData("con", "con_")]
    [InlineData("NUL.remix", "NUL_.remix")]
    [InlineData("COM1", "COM1_")]
    [InlineData("LPT9 ", "LPT9_")]
    [InlineData("Console", "Console")]
    [InlineData("CON - Title", "CON - Title")]
    [InlineData("...Hidden", "Hidden")]
    [InlineData("Ends with a dot.", "Ends with a dot")]
    public void Windows_device_names_and_dots_at_the_ends_are_made_safe(string stem, string expected)
    {
        Assert.Equal(expected, SendNameSuggestions.Fit(stem, ".flac"));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("å")]
    [InlineData("漢")]
    [InlineData("\U0001D11E")]
    public void A_very_long_name_is_cut_to_fit_with_its_extension_never_inside_a_character(string unit)
    {
        var artist = string.Concat(Enumerable.Repeat(unit, 300));
        var (stem, reason) = SendNameSuggestions.Suggest(new SendNameTags(artist, "Title", null), ".aiff");

        Assert.Null(reason);
        Assert.True(Encoding.UTF8.GetByteCount(stem + ".aiff") <= SendNameSuggestions.MaximumBytes);
        Assert.True(Encoding.UTF8.GetByteCount(stem + ".aiff") > SendNameSuggestions.MaximumBytes - 8, "cut as late as it can be");
        Assert.StartsWith(unit, stem);
        Assert.Equal(stem, string.Concat(Enumerable.Repeat(unit, stem.Length / unit.Length)));
        Assert.Null(SendNames.Problem(stem + ".aiff"));
    }

    [Fact]
    public void A_name_cut_short_does_not_end_on_a_separator()
    {
        var artist = new string('a', SendNameSuggestions.MaximumBytes - ".flac".Length - 2);

        Assert.Equal(artist, SendNameSuggestions.Suggest(new SendNameTags(artist, "Title", null), ".flac").Stem);
    }

    [Fact]
    public void The_artist_title_and_mix_are_read_from_the_file_and_nothing_is_written()
    {
        var path = AudioFiles.Make(Temp, "tagged.aiff");

        using (var file = TagLib.File.Create(path))
        {
            file.Tag.Performers = ["First", "Second", "first"];
            file.Tag.Title = "Title";
            file.Tag.Subtitle = "Dub Mix";
            file.Save();
        }

        var before = File.ReadAllBytes(path);
        var tags = SendNameSuggestions.Read(path);

        Assert.Equal(new SendNameTags("First, Second", "Title", "Dub Mix"), tags);
        Assert.Equal("First, Second - Title (Dub Mix)", SendNameSuggestions.Suggest(tags, ".aiff").Stem);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void A_file_with_no_tags_has_none_to_read()
    {
        var path = AudioFiles.Make(Temp, "bare.wav");

        Assert.Equal(new SendNameTags(null, null, null), SendNameSuggestions.Read(path));
    }

    [Fact]
    public void A_file_that_is_not_audio_has_no_tags_that_can_be_read()
    {
        var path = Path.Combine(Temp, "noise.flac");
        File.WriteAllBytes(path, Enumerable.Range(0, 4096).Select(i => (byte)(i * 7)).ToArray());

        Assert.Null(SendNameSuggestions.Read(path));
    }

    [Fact]
    public void An_aiff_that_keeps_its_title_and_artist_in_its_own_chunks_is_read()
    {
        var path = AudioFiles.Make(Temp, "chunks.aiff");
        AppendChunk(path, "NAME", "Chunk Title");
        AppendChunk(path, "AUTH", "Chunk Artist");

        var tags = SendNameSuggestions.Read(path);

        Assert.Equal("Chunk Artist", tags.Artist);
        Assert.Equal("Chunk Title", tags.Title);
    }

    // an IFF text chunk added at the end, padded to an even length, with the FORM's length made to count it
    private static void AppendChunk(string path, string id, string text)
    {
        var bytes = File.ReadAllBytes(path).ToList();
        var data = Encoding.ASCII.GetBytes(text);
        var head = new byte[8];
        Encoding.ASCII.GetBytes(id).CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), (uint)data.Length);

        bytes.AddRange(head);
        bytes.AddRange(data);

        if (data.Length % 2 == 1)
        {
            bytes.Add(0);
        }

        var all = bytes.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(4), (uint)(all.Length - 8));
        File.WriteAllBytes(path, all);
    }
}
