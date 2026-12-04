// <copyright file="AppSettingsEnvironmentTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Core.Options;

using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using slskd.Configuration;
using Xunit;

/// <summary>
///     The Mac app hands its Settings to the server as environment variables (DesktopSettings.environment in
///     macos/Sources/cratedig/Settings.swift): each one it sends must reach the option it means. Set here under a prefix
///     of the test's own, so no other test sees them.
/// </summary>
public class AppSettingsEnvironmentTests
{
    [Fact]
    public void Every_setting_the_app_sends_reaches_its_option()
    {
        const string prefix = "APP_SETTINGS_ENV_TEST_";
        var values = new Dictionary<string, string>
        {
            ["SLSK_DNET_NO_CHILDREN"] = "false",
            ["DOWNLOAD_SLOTS"] = "4",
            ["DELETE_FILE_ON_REMOVAL"] = "true",
            ["DOWNLOAD_RETRY_ATTEMPTS"] = "6",
            ["SLSK_DESCRIPTION"] = "Selector, house and disco",
            ["ROOMS"] = "house;disco",
            ["WATCH_TIMEZONE"] = "Europe/Oslo",
            ["RETENTION_SEARCH"] = "1440",
            ["RETENTION_DOWNLOAD_SUCCEEDED"] = "10080",
            ["RETENTION_DOWNLOAD_FAILED"] = "10080",
            ["RETENTION_UPLOAD_SUCCEEDED"] = "43200",
        };

        foreach (var (name, value) in values)
        {
            Environment.SetEnvironmentVariable(prefix + name, value);
        }

        try
        {
            var options = new slskd.Options();
            new ConfigurationBuilder()
                .AddEnvironmentVariables(typeof(slskd.Options), prefix)
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            Assert.False(options.Soulseek.DistributedNetwork.DisableChildren);
            Assert.Equal(4, options.Transfers.Download.Slots);
            Assert.True(options.Transfers.Download.DeleteFileOnRemoval);
            Assert.Equal(6, options.Transfers.Download.Retry.Attempts);
            Assert.Equal("Selector, house and disco", options.Soulseek.Description);
            Assert.Equal(new[] { "house", "disco" }, options.Rooms);
            Assert.Equal("Europe/Oslo", options.Searches.Watches.TimeZone);

            // uploads and downloads each have their own names: setting one leaves the other alone
            Assert.Equal(1440, options.Retention.Search);
            Assert.Equal(10080, options.Retention.Transfers.Download.Succeeded);
            Assert.Equal(10080, options.Retention.Transfers.Download.Failed);
            Assert.Null(options.Retention.Transfers.Download.Cancelled);
            Assert.Equal(43200, options.Retention.Transfers.Upload.Succeeded);
            Assert.Null(options.Retention.Transfers.Upload.Failed);
        }
        finally
        {
            foreach (var name in values.Keys)
            {
                Environment.SetEnvironmentVariable(prefix + name, null);
            }
        }
    }
}
