// <copyright file="FinderNamesTests.cs" company="Robert S.">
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

public class FinderNamesTests
{
    [Theory]
    [InlineData("Artist: Album", "Artist_ Album")]
    [InlineData("a:b:c", "a_b_c")]
    [InlineData(".Album", "_Album")]
    [InlineData("..Album", "_.Album")]
    [InlineData("Album.", "Album.")]
    [InlineData("Track 01.flac", "Track 01.flac")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void A_name_is_one_Finder_shows_as_it_is(string name, string expected)
    {
        Assert.Equal(expected, FinderNames.Name(name));
    }

    [Fact]
    public void Every_segment_of_a_path_is_named_for_Finder()
    {
        var path = string.Join(Path.DirectorySeparatorChar, ".user", "Artist: Album", "CD1");

        Assert.Equal(string.Join(Path.DirectorySeparatorChar, "_user", "Artist_ Album", "CD1"), FinderNames.RelativePath(path));
    }
}
