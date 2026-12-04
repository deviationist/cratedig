// <copyright file="DefaultDirectoriesTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Core;

using System.IO;
using Xunit;

/// <summary>
///     Which default downloads and incomplete directories startup makes: only those the configuration uses, so none
///     is left empty in the application directory where both are set elsewhere (as the Mac app sets them).
/// </summary>
public class DefaultDirectoriesTests
{
    private static readonly string App = Path.Combine(Path.GetTempPath(), "slskd-app");
    private static readonly string DefaultDownloads = Path.Combine(App, "downloads");
    private static readonly string DefaultIncomplete = Path.Combine(App, "incomplete");

    [Fact]
    public void Both_defaults_are_made_where_the_configuration_uses_them()
    {
        var inUse = Program.DefaultDirectoriesInUse(DefaultDownloads, DefaultIncomplete, DefaultDownloads, DefaultIncomplete);

        Assert.Equal(new[] { DefaultDownloads, DefaultIncomplete }, inUse);
    }

    [Fact]
    public void Neither_is_made_where_both_are_set_elsewhere()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), "Music", "cratedig");

        var inUse = Program.DefaultDirectoriesInUse(
            Path.Combine(elsewhere, "Downloads"), Path.Combine(elsewhere, "Incomplete"), DefaultDownloads, DefaultIncomplete);

        Assert.Empty(inUse);
    }

    [Fact]
    public void Only_the_one_in_use_is_made_where_one_is_set_elsewhere()
    {
        var inUse = Program.DefaultDirectoriesInUse(
            Path.Combine(Path.GetTempPath(), "Downloads"), DefaultIncomplete, DefaultDownloads, DefaultIncomplete);

        Assert.Equal(new[] { DefaultIncomplete }, inUse);
    }

    [Fact]
    public void An_unset_directory_falls_back_to_its_default_and_is_made()
    {
        var inUse = Program.DefaultDirectoriesInUse(null, string.Empty, DefaultDownloads, DefaultIncomplete);

        Assert.Equal(new[] { DefaultDownloads, DefaultIncomplete }, inUse);
    }

    [Fact]
    public void The_same_directory_written_differently_is_the_default()
    {
        var written = Path.Combine(App, "data", "..", "downloads");

        var inUse = Program.DefaultDirectoriesInUse(written, Path.Combine(Path.GetTempPath(), "x"), DefaultDownloads, DefaultIncomplete);

        Assert.Equal(new[] { DefaultDownloads }, inUse);
    }
}
