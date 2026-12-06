// <copyright file="NicotineTests.cs" company="Robert S.">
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

using Xunit;

namespace Cratedig.Desktop.Tests;

/// <summary>What macos/Checks checks of the Nicotine+ reader, with Windows paths as Python writes them.</summary>
public sealed class NicotineTests
{
    private const string Config = """
        [server]
        server = ('server.slsknet.org', 2242)
        login = some user
        passw = p@ss=word
        autoreply =

        [transfers]
        downloaddir = C:\Users\me\Downloads\Nicotine
        shared = [('Music', 'C:\\Users\\me\\Music'), ('Rips', "D:\\It's mine"), ('Odd', 'D:\\it\'s escaped'), ('NAS', '\\\\nas\\media\\Music'), ('C:\\not a share', 'relative\\path')]
        buddyshared = [('Private', 'C:\\Users\\me\\Private')]
        """;

    [Fact]
    public void The_account_is_read_with_an_equals_sign_in_the_password()
    {
        var nicotine = NicotineSettings.Parse(Config);

        Assert.Equal("some user", nicotine.Username);
        Assert.Equal("p@ss=word", nicotine.Password);
    }

    [Fact]
    public void Shared_folders_are_windows_paths_with_their_doubled_backslashes_undone()
    {
        var nicotine = NicotineSettings.Parse(Config.ReplaceLineEndings("\r\n"));

        // the last tuple's virtual name looks like a path and is one: it is the folder rules that then refuse or take it
        Assert.Equal(
            [@"C:\Users\me\Music", @"D:\It's mine", @"D:\it's escaped", @"\\nas\media\Music", @"C:\not a share"],
            nicotine.Shares);
    }

    [Fact]
    public void Virtual_names_and_paths_that_are_not_whole_are_left_out()
    {
        Assert.Equal([@"E:\Music"], NicotineSettings.SharedFolders(@"[('Music', 'E:\\Music'), ('Unix', '/home/me/Music'), ('Dots', 'E:\\Music\\..\\..')]"));
        Assert.Empty(NicotineSettings.SharedFolders("[]"));
        Assert.Empty(NicotineSettings.SharedFolders(string.Empty));
    }

    [Fact]
    public void Old_shares_as_bare_paths_are_read()
        => Assert.Equal([@"C:\Users\me\Old"], NicotineSettings.SharedFolders(@"['C:\\Users\\me\\Old']"));

    [Fact]
    public void An_unset_account_is_no_account_and_nothing_at_all_is_no_nicotine()
    {
        Assert.Null(NicotineSettings.Parse("[server]\nlogin = None\n").Username);
        Assert.Null(NicotineSettings.Read("[server]\nlogin = None\n[transfers]\nshared = []\n"));
        Assert.Null(NicotineSettings.Read(null));
        Assert.NotNull(NicotineSettings.Read("[transfers]\nshared = [('Music', 'E:\\\\Music')]\n"));
    }

    [Fact]
    public void The_file_is_config_in_a_folder_config_in_appdata()
        => Assert.Equal(@"C:\Users\me\AppData\Roaming\nicotine\config\config", NicotineSettings.ConfigFile(@"C:\Users\me\AppData\Roaming\"));

    [Fact]
    public void The_password_is_not_printed_by_accident()
        => Assert.DoesNotContain("p@ss", NicotineSettings.Parse(Config).ToString());
}
