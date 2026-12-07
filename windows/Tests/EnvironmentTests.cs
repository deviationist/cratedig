// <copyright file="EnvironmentTests.cs" company="Robert S.">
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

public sealed class EnvironmentTests
{
    private static readonly Paths Paths = Paths.Resolve(
        _ => null,
        roamingAppData: @"C:\Users\someone\AppData\Roaming",
        localAppData: @"C:\Users\someone\AppData\Local",
        downloadsFolder: @"D:\Downloads",
        appFolder: @"C:\Users\someone\AppData\Local\cratedig\current");

    private static readonly Dictionary<string, string> Shell = new()
    {
        ["SystemRoot"] = @"C:\Windows",
        ["TEMP"] = @"C:\Users\someone\AppData\Local\Temp",
        ["TMP"] = @"C:\Users\someone\AppData\Local\Temp",
        ["USERPROFILE"] = @"C:\Users\someone",
        ["APPDATA"] = @"C:\Users\someone\AppData\Roaming",
        ["LOCALAPPDATA"] = @"C:\Users\someone\AppData\Local",
        ["PATH"] = @"C:\Windows\System32;C:\Tools\evil;C:\Python",
        ["OneDrive"] = @"C:\Users\someone\OneDrive",
        ["slskd_slsk_listen_port"] = "1",
        ["SLSKD_LOGGER_DISK"] = "true",
    };

    private static DesktopSettings Settings(string extra = "")
        => DesktopSettings.Parse("""{"port": 5031, "webUsername": "cratedig", "webPassword": "pw", "jwtKey": "key", "listenPort": 50345""" + extra + "}");

    private static Dictionary<string, string> Build(DesktopSettings settings, Func<string, bool>? exists = null)
        => ServerEnvironment.Build(settings, Paths, @"D:\Downloads\cratedig", Shell, "Europe/Oslo", exists ?? (_ => false));

    [Fact]
    public void Only_what_a_windows_process_needs_is_inherited_and_path_is_the_systems()
    {
        var environment = Build(Settings());

        foreach (var name in ServerEnvironment.Inherited)
        {
            Assert.Equal(Shell[name], environment[name]);
        }

        Assert.Equal(@"C:\Windows\System32;C:\Windows", environment["PATH"]);
        Assert.False(environment.ContainsKey("OneDrive"));
    }

    [Fact]
    public void The_desktop_folders_login_and_tools_are_given()
    {
        var environment = Build(Settings());

        Assert.Equal(Paths.Home, environment["SLSKD_APP_DIR"]);
        Assert.Equal("5031", environment["SLSKD_HTTP_PORT"]);
        Assert.Equal(@"D:\Downloads\cratedig", environment["SLSKD_DOWNLOADS_DIR"]);
        Assert.Equal(Paths.Incomplete, environment["SLSKD_INCOMPLETE_DIR"]);
        Assert.Equal(Paths.Ffmpeg, environment["SLSKD_PLAYER_FFMPEG"]);
        Assert.Equal(Paths.Ffprobe, environment["SLSKD_PLAYER_FFPROBE"]);
        Assert.Equal("cratedig", environment["SLSKD_USERNAME"]);
        Assert.Equal("pw", environment["SLSKD_PASSWORD"]);
        Assert.Equal("key", environment["SLSKD_JWT_KEY"]);
        Assert.Equal("true", environment["SLSKD_NO_VERSION_CHECK"]);
        Assert.Equal("Europe/Oslo", environment["SLSKD_WATCH_TIMEZONE"]);
    }

    [Fact]
    public void Windows_names_are_on_and_the_player_sends_only_what_webview2_plays()
    {
        var environment = Build(Settings());

        Assert.Equal("true", environment["SLSKD_DOWNLOAD_WINDOWS_NAMES"]);
        Assert.Equal("flac,wav,mp3,ogg,opus", environment["SLSKD_PLAYER_ORIGINALS"]);
        Assert.DoesNotContain("aif", environment["SLSKD_PLAYER_ORIGINALS"]);
        Assert.DoesNotContain("m4a", environment["SLSKD_PLAYER_ORIGINALS"]);
    }

    [Fact]
    public void A_developers_slskd_settings_pass_and_the_apps_own_win()
    {
        var environment = Build(Settings());

        Assert.Equal("true", environment["SLSKD_LOGGER_DISK"]);
        Assert.Equal("50345", environment["SLSKD_SLSK_LISTEN_PORT"]);
    }

    [Fact]
    public void Without_an_account_the_server_starts_signed_out()
    {
        var environment = Build(Settings());

        Assert.False(environment.ContainsKey("SLSKD_SLSK_USERNAME"));
        Assert.False(environment.ContainsKey("SLSKD_SLSK_PASSWORD"));
    }

    [Fact]
    public void An_account_and_shares_are_given_with_the_downloads_shared_too()
    {
        var environment = Build(Settings(""", "soulseekUsername": "someone", "soulseekPassword": "secret", "shares": ["E:\\Music", "F:\\music"]"""));

        Assert.Equal("someone", environment["SLSKD_SLSK_USERNAME"]);
        Assert.Equal("secret", environment["SLSKD_SLSK_PASSWORD"]);
        Assert.Equal(@"[Music]E:\Music;[music (2)]F:\music;[cratedig]D:\Downloads\cratedig", environment["SLSKD_SHARED_DIR"]);
    }

    [Fact]
    public void Downloads_are_shared_only_when_chosen()
    {
        Assert.False(Build(Settings(""", "shareDownloads": false""")).ContainsKey("SLSKD_SHARED_DIR"));
    }

    [Fact]
    public void Speeds_and_slots_are_sent_only_when_set()
    {
        var unset = Build(Settings());
        Assert.False(unset.ContainsKey("SLSKD_UPLOAD_SLOTS"));
        Assert.False(unset.ContainsKey("SLSKD_UPLOAD_SPEED_LIMIT"));
        Assert.False(unset.ContainsKey("SLSKD_DOWNLOAD_SPEED_LIMIT"));

        var set = Build(Settings(""", "uploadSlots": 4, "uploadSpeedLimit": 500, "downloadSpeedLimit": 2000"""));
        Assert.Equal("4", set["SLSKD_UPLOAD_SLOTS"]);
        Assert.Equal("500", set["SLSKD_UPLOAD_SPEED_LIMIT"]);
        Assert.Equal("2000", set["SLSKD_DOWNLOAD_SPEED_LIMIT"]);
    }

    [Fact]
    public void The_tempo_helper_is_given_only_where_the_build_carries_it()
    {
        Assert.False(Build(Settings()).ContainsKey("SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL"));
        Assert.Equal(Paths.TempoTool, Build(Settings(), path => path == Paths.TempoTool)["SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL"]);
    }

    [Fact]
    public void Downloads_go_to_the_chosen_folder_or_downloads_cratedig_or_a_tests_own()
    {
        Assert.Equal(Paths.Downloads, ServerEnvironment.Downloads(Settings(), Paths, _ => null));
        Assert.Equal(@"E:\New", ServerEnvironment.Downloads(Settings(""", "downloadsFolder": "E:\\New" """), Paths, _ => null));
        Assert.Equal(@"T:\test", ServerEnvironment.Downloads(Settings(), Paths, name => name == "SLSKD_DOWNLOADS_DIR" ? @"T:\test" : null));
    }

    [Fact]
    public void Paths_live_in_appdata_and_webview2_in_localappdata()
    {
        Assert.Equal(Path.Combine(@"C:\Users\someone\AppData\Roaming", "cratedig"), Paths.Home);
        Assert.Equal(Path.Combine(@"C:\Users\someone\AppData\Local", "cratedig", "WebView2"), Paths.WebViewData);
        Assert.Equal(Path.Combine(@"D:\Downloads", "cratedig"), Paths.Downloads);
        Assert.Equal(Path.Combine(Paths.Home, "desktop.json"), Paths.SettingsFile);
        Assert.Equal(Path.Combine(Paths.Home, "debug-token"), Paths.DebugTokenFile);
        Assert.EndsWith("slskd.exe", Paths.Server);
        Assert.EndsWith("ffmpeg.exe", Paths.Ffmpeg);
    }

    [Fact]
    public void A_tests_own_appdata_localappdata_and_home_win_over_the_known_folders()
    {
        var variables = new Dictionary<string, string> { ["APPDATA"] = @"T:\roaming", ["LOCALAPPDATA"] = @"T:\local" };
        var paths = Paths.Resolve(name => variables.GetValueOrDefault(name), @"C:\r", @"C:\l", @"C:\d", @"C:\app");

        Assert.Equal(Path.Combine(@"T:\roaming", "cratedig"), paths.Home);
        Assert.Equal(Path.Combine(@"T:\local", "cratedig", "WebView2"), paths.WebViewData);

        variables["CRATEDIG_HOME"] = @"T:\home";
        Assert.Equal(@"T:\home", Paths.Resolve(name => variables.GetValueOrDefault(name), @"C:\r", @"C:\l", @"C:\d", @"C:\app").Home);
    }

    [Fact]
    public void Windows_time_zones_are_sent_by_their_iana_name()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("W. Europe Standard Time", TimeSpan.FromHours(1), "W. Europe", "W. Europe");
        Assert.Equal("Europe/Berlin", TimeZones.Iana(zone));

        Assert.Null(TimeZones.Iana(TimeZoneInfo.CreateCustomTimeZone("Nowhere Standard Time", TimeSpan.Zero, "x", "x")));
    }
}
