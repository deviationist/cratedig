// <copyright file="WindowsNamesTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Downloads;

using System.IO;
using slskd.Transfers.Downloads;
using Xunit;

public class WindowsNamesTests
{
    [Theory]
    [InlineData("Live.", "Live_")]
    [InlineData("Album...", "Album___")]
    [InlineData("Album ", "Album_")]
    [InlineData("Album. .", "Album___")]
    [InlineData("Live.flac", "Live.flac")]
    [InlineData(".Album", ".Album")]
    public void A_name_that_ends_in_a_dot_or_a_space_loses_them(string name, string expected)
    {
        Assert.Equal(expected, WindowsNames.Name(name));
    }

    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("con", "_con")]
    [InlineData("Nul.txt", "_Nul.txt")]
    [InlineData("aux.tar.gz", "_aux.tar.gz")]
    [InlineData("COM1", "_COM1")]
    [InlineData("com9.flac", "_com9.flac")]
    [InlineData("LPT1", "_LPT1")]
    [InlineData("lpt9.mp3", "_lpt9.mp3")]
    [InlineData("PRN", "_PRN")]
    public void A_reserved_device_name_is_prefixed_with_or_without_an_extension_in_any_case(string name, string expected)
    {
        Assert.Equal(expected, WindowsNames.Name(name));
    }

    [Theory]
    [InlineData("CONSOLE")]
    [InlineData("Console.flac")]
    [InlineData("COM0")]
    [InlineData("COM10")]
    [InlineData("LPT")]
    [InlineData("Track CON.flac")]
    public void A_name_that_only_starts_like_a_device_is_left_alone(string name)
    {
        Assert.Equal(name, WindowsNames.Name(name));
    }

    [Theory]
    [InlineData("a<b", "a_b")]
    [InlineData("a>b", "a_b")]
    [InlineData("Artist: Album", "Artist_ Album")]
    [InlineData("say \"hi\"", "say _hi_")]
    [InlineData("a/b", "a_b")]
    [InlineData("a\\b", "a_b")]
    [InlineData("a|b", "a_b")]
    [InlineData("What?", "What_")]
    [InlineData("a*b", "a_b")]
    public void The_characters_Windows_forbids_are_replaced(string name, string expected)
    {
        Assert.Equal(expected, WindowsNames.Name(name));
    }

    [Fact]
    public void Control_characters_are_replaced()
    {
        Assert.Equal("a_b_c", WindowsNames.Name("a\tb\u0001c"));
    }

    [Theory]
    [InlineData("Track 01.flac")]
    [InlineData("Artist - Album (2020)")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_names_are_left_alone(string name)
    {
        Assert.Equal(name, WindowsNames.Name(name));
    }

    [Fact]
    public void Every_segment_of_a_path_is_named_for_Windows()
    {
        var path = string.Join(Path.DirectorySeparatorChar, "user", "Live.", "NUL", "01?.flac");

        Assert.Equal(string.Join(Path.DirectorySeparatorChar, "user", "Live_", "_NUL", "01_.flac"), WindowsNames.RelativePath(path));
    }
}
