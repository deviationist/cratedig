// <copyright file="UpdatesTests.cs" company="Robert S.">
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
using System.IO;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class UpdatesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_the_variable_updates_come_from_the_repos_releases(string? variable)
    {
        Assert.Equal(UpdateFeed.GitHub, UpdateFeed.From(variable));
        Assert.Equal(UpdateFeedKind.GitHub, UpdateFeed.GitHub.Kind);
        Assert.Equal("https://github.com/deviationist/cratedig", UpdateFeed.GitHub.Location);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080/feed", "http://127.0.0.1:8080/feed")]
    [InlineData(" https://example.com/releases/ ", "https://example.com/releases/")]
    public void An_address_is_read_over_the_web(string variable, string location)
    {
        Assert.Equal(new UpdateFeed(UpdateFeedKind.Web, location), UpdateFeed.From(variable));
    }

    [Theory]
    [InlineData(@"C:\Users\someone\AppData\Local\Temp\cratedig-try\feed")]
    [InlineData("d:/feed")]
    public void A_drives_path_is_read_as_a_folder(string variable)
    {
        Assert.Equal(new UpdateFeed(UpdateFeedKind.Folder, variable), UpdateFeed.From(variable));
    }

    [Theory]
    [InlineData("feed")]
    [InlineData(@"..\feed")]
    [InlineData(@"\\server\share\feed")]
    [InlineData("ftp://example.com/feed")]
    [InlineData("file:///C:/feed")]
    [InlineData("C:feed")]
    public void Anything_else_means_no_updates_rather_than_the_real_feed(string variable)
    {
        Assert.Null(UpdateFeed.From(variable));
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_look_is_due_once_a_day()
    {
        Assert.True(UpdateSchedule.Due(null, Now));
        Assert.False(UpdateSchedule.Due(Now.AddHours(-23), Now));
        Assert.True(UpdateSchedule.Due(Now.AddDays(-1), Now));
        Assert.True(UpdateSchedule.Due(Now.AddDays(-40), Now));
    }

    [Fact]
    public void A_last_look_in_the_future_means_the_clock_went_back_and_a_look_is_due()
    {
        Assert.False(UpdateSchedule.Due(Now.AddMinutes(1), Now));
        Assert.True(UpdateSchedule.Due(Now.AddDays(3), Now));
    }

    [Fact]
    public void A_skipped_version_is_offered_only_when_asked_for()
    {
        Assert.True(UpdateSchedule.Offer("0.1.5", null, asked: false));
        Assert.False(UpdateSchedule.Offer("0.1.5", "0.1.5", asked: false));
        Assert.True(UpdateSchedule.Offer("0.1.5", "0.1.5", asked: true));
        Assert.True(UpdateSchedule.Offer("0.1.6", "0.1.5", asked: false));
    }
    [Fact]
    public void The_choices_about_updates_are_kept_in_the_settings_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"cratedig-tests-{Guid.NewGuid():N}");
        var file = Path.Combine(folder, "desktop.json");
        try
        {
            var settings = DesktopSettings.LoadOrCreate(file, (_, _) => true);
            Assert.True(settings.CheckForUpdates);
            Assert.Null(settings.SkippedVersion);
            Assert.Null(settings.LastUpdateCheck);

            settings.CheckForUpdates = false;
            settings.SkippedVersion = "0.1.5";
            settings.LastUpdateCheck = Now;
            settings.Save(file);

            var read = DesktopSettings.Load(file)!;
            Assert.False(read.CheckForUpdates);
            Assert.Equal("0.1.5", read.SkippedVersion);
            Assert.Equal(Now, read.LastUpdateCheck);
            Assert.Equal(Now, read.Copy().LastUpdateCheck);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
