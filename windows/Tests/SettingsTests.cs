// <copyright file="SettingsTests.cs" company="Robert S.">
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
using System.Text.Json;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"cratedig-tests-{Guid.NewGuid():N}");

    private string File => Path.Combine(folder, "desktop.json");

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static bool AllFree(int port, bool anywhere) => true;

    [Fact]
    public void First_run_makes_settings_with_the_preferred_port_and_secrets()
    {
        var settings = DesktopSettings.LoadOrCreate(File, AllFree);

        Assert.Equal(Ports.Preferred, settings.Port);
        Assert.Equal("cratedig", settings.WebUsername);
        Assert.True(settings.WebPassword.Length >= 32);
        Assert.True(settings.JwtKey.Length >= 64);
        Assert.DoesNotContain('=', settings.JwtKey);
        Assert.DoesNotContain('+', settings.JwtKey);
        Assert.DoesNotContain('/', settings.JwtKey);
        Assert.True(System.IO.File.Exists(File));
        Assert.False(settings.HasAccount);
    }

    [Fact]
    public void A_second_run_reads_what_the_first_kept()
    {
        var first = DesktopSettings.LoadOrCreate(File, AllFree);
        var second = DesktopSettings.LoadOrCreate(File, AllFree);

        Assert.Equal(first.WebPassword, second.WebPassword);
        Assert.Equal(first.JwtKey, second.JwtKey);
        Assert.Equal(first.ListenPort, second.ListenPort);
    }

    [Fact]
    public void A_taken_ui_port_is_given_up_for_another_and_kept()
    {
        DesktopSettings.LoadOrCreate(File, AllFree);
        var moved = DesktopSettings.LoadOrCreate(File, (port, _) => port != Ports.Preferred);

        Assert.NotEqual(Ports.Preferred, moved.Port);
        Assert.InRange(moved.Port, 40000, 49000);
        Assert.Equal(moved.Port, DesktopSettings.Load(File)!.Port);
    }

    [Fact]
    public void The_preferred_port_taken_on_the_first_run_means_another()
    {
        var settings = DesktopSettings.LoadOrCreate(File, (port, _) => port != Ports.Preferred);
        Assert.NotEqual(Ports.Preferred, settings.Port);
    }

    [Fact]
    public void A_new_listening_port_is_in_50301_to_50399_and_chosen_at_random()
    {
        var picks = new HashSet<int>();
        for (var i = 0; i < 20; i++)
        {
            var settings = new DesktopSettings();
            Assert.True(settings.ChooseListenPort(AllFree));
            Assert.InRange(settings.ListenPort!.Value, 50301, 50399);
            picks.Add(settings.ListenPort.Value);
        }

        Assert.True(picks.Count > 1, "two computers in one house should differ");
        Assert.DoesNotContain(Ports.Soulseek, picks);
    }

    [Fact]
    public void A_listening_port_once_chosen_is_kept_while_free_and_replaced_when_taken()
    {
        var settings = new DesktopSettings { ListenPort = 50342 };
        Assert.False(settings.ChooseListenPort(AllFree));
        Assert.Equal(50342, settings.ListenPort);

        Assert.True(settings.ChooseListenPort((port, _) => port != 50342));
        Assert.NotEqual(50342, settings.ListenPort);
    }

    [Fact]
    public void The_listening_port_is_checked_on_every_interface()
    {
        var asked = new List<bool>();
        new DesktopSettings().ChooseListenPort((_, anywhere) =>
        {
            asked.Add(anywhere);
            return true;
        });

        Assert.All(asked, Assert.True);
    }

    private const string Base = """{"port": 5030, "webUsername": "cratedig", "webPassword": "p", "jwtKey": "k" """;

    [Fact]
    public void The_macs_file_reads_and_what_this_version_does_not_know_is_written_back()
    {
        var json = Base + """
            , "soulseekUsername": "someone", "soulseekPassword": "secret",
            "shares": ["D:\\Music"], "shareDownloads": false, "listenPort": 50320,
            "conversion": {"enabled": false, "rules": [{"from": ["flac"], "format": "aiff"}]},
            "rooms": ["one", "two"], "keepDownloadsDays": 7}
            """;
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(File, json);

        var settings = DesktopSettings.LoadOrCreate(File, AllFree);
        Assert.True(settings.HasAccount);
        Assert.Equal(["D:\\Music"], settings.Shares);
        Assert.False(settings.ShareDownloads);
        Assert.False(settings.ConversionEnabled);

        settings.TrayNoticeShown = true;
        settings.Save(File);

        using var saved = JsonDocument.Parse(System.IO.File.ReadAllText(File));
        var root = saved.RootElement;
        Assert.Equal(7, root.GetProperty("keepDownloadsDays").GetInt32());
        Assert.Equal(2, root.GetProperty("rooms").GetArrayLength());
        Assert.False(root.GetProperty("conversion").GetProperty("enabled").GetBoolean());
        Assert.True(root.GetProperty("trayNoticeShown").GetBoolean());
        Assert.Equal("someone", root.GetProperty("soulseekUsername").GetString());
    }

    [Fact]
    public void Settings_from_before_a_field_existed_take_its_default()
    {
        var settings = DesktopSettings.Parse(Base + "}");

        Assert.True(settings.ShareDownloads);
        Assert.True(settings.OpenPort);
        Assert.True(settings.ConversionEnabled);
        Assert.Empty(settings.Shares);
        Assert.Equal("system", settings.AppearanceChosen);
        Assert.True(settings.KeepRunning);
    }

    [Fact]
    public void Keeping_the_app_running_is_on_until_turned_off_and_stays_off_through_the_file()
    {
        var settings = DesktopSettings.LoadOrCreate(File, AllFree);
        Assert.True(settings.KeepRunning);

        settings.KeepRunning = false;
        settings.Save(File);

        using (var saved = JsonDocument.Parse(System.IO.File.ReadAllText(File)))
        {
            Assert.False(saved.RootElement.GetProperty("keepRunning").GetBoolean());
        }

        Assert.False(DesktopSettings.Load(File)!.KeepRunning);
        Assert.False(DesktopSettings.Parse(Base + ", \"keepRunning\": false}").KeepRunning);
        Assert.True(DesktopSettings.Parse(Base + ", \"keepRunning\": true}").KeepRunning);
    }

    [Theory]
    [InlineData("\"dark\"", "dark")]
    [InlineData("\"light\"", "light")]
    [InlineData("\"sepia\"", "system")]
    public void An_appearance_is_read_and_one_this_version_does_not_know_is_the_systems(string value, string expected)
        => Assert.Equal(expected, DesktopSettings.Parse(Base + $", \"appearance\": {value}}}").AppearanceChosen);

    [Fact]
    public void A_file_that_does_not_read_is_left_alone_and_said_so()
    {
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(File, Base + ", \"soulseekUsername\": \"someone\"");

        var error = Assert.Throws<InvalidDataException>(() => DesktopSettings.LoadOrCreate(File, AllFree));
        Assert.Contains("not valid JSON", error.Message);
        Assert.Equal(Base + ", \"soulseekUsername\": \"someone\"", System.IO.File.ReadAllText(File));
    }

    [Fact]
    public void A_file_without_the_login_is_refused()
    {
        var error = Assert.Throws<InvalidDataException>(() => DesktopSettings.Parse("""{"port": 5030}"""));
        Assert.Contains("webUsername", error.Message);
        Assert.Contains("jwtKey", error.Message);
    }

    [Fact]
    public void Nothing_to_load_is_null()
        => Assert.Null(DesktopSettings.Load(File));

    [Fact]
    public void An_account_needs_both_name_and_password()
    {
        Assert.False(DesktopSettings.Parse(Base + ", \"soulseekUsername\": \"someone\"}").HasAccount);
        Assert.False(DesktopSettings.Parse(Base + ", \"soulseekUsername\": \"\", \"soulseekPassword\": \"x\"}").HasAccount);
    }

    [Fact]
    public void A_copy_is_its_own()
    {
        var settings = DesktopSettings.Parse(Base + ", \"soulseekUsername\": \"someone\", \"soulseekPassword\": \"x\"}");
        var copy = settings.Copy();
        copy.SoulseekUsername = null;

        Assert.Equal("someone", settings.SoulseekUsername);
    }
}
