// <copyright file="SharedMusicTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Shares;

using System.Linq;
using slskd.Shares;
using Xunit;

public class SharedMusicTests
{
    [Fact]
    public void An_album_folder_shares_its_audio_and_its_cover()
    {
        var shared = SharedMusic.Shared(["01 Track.flac", "02 Track.FLAC", "cover.jpg", "folder.PNG"]).ToList();

        Assert.Equal(["01 Track.flac", "02 Track.FLAC", "cover.jpg", "folder.PNG"], shared);
    }

    [Fact]
    public void A_folder_without_audio_shares_nothing_not_even_its_pictures()
    {
        // the photo folder a share was pointed at by mistake
        Assert.Empty(SharedMusic.Shared(["IMG_0001.jpg", "IMG_0002.png", "passport.pdf"]));
    }

    [Fact]
    public void Everything_but_audio_and_artwork_stays_private()
    {
        var shared = SharedMusic.Shared(
            ["track.mp3", "rip.log", "album.cue", "playlist.m3u", "notes.txt", "taxes.pdf", "id_rsa", "track.mp3.part", "backup.zip"]).ToList();

        // a playlist names absolute paths, a rip log can name the machine and the user: not music, not shared
        Assert.Equal(["track.mp3"], shared);
    }

    [Theory]
    [InlineData("a.mp3", true)]
    [InlineData("a.AIFF", true)]
    [InlineData("a.dsf", true)]
    [InlineData("a.jpg", false)]
    [InlineData("a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Audio_is_known_by_its_extension(string name, bool audio)
    {
        Assert.Equal(audio, SharedMusic.IsAudio(name));
    }
}
