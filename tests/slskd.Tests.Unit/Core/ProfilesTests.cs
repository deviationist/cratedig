// <copyright file="ProfilesTests.cs" company="Robert S.">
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

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using slskd.Configuration;
using slskd.Core.API;
using slskd.Player;
using slskd.Search.API;
using slskd.Transfers.ShareLinks.API;
using Xunit;

/// <summary>
///     The profiles: that <c>server</c> changes nothing, so a deployment that names none behaves as it always did; that
///     <c>desktop</c> is configuration beneath the user's and locks above it; and that every controller has been
///     decided on.
/// </summary>
public class ProfilesTests
{
    private const string Section = "slskd";

    /// <summary>
    ///     Every controller that exists in both profiles. A controller in neither this list nor
    ///     <see cref="Profiles.ServerOnlyControllers"/> fails <see cref="Every_controller_is_decided_on"/>: whoever adds
    ///     one decides whether a machine that is only sometimes on, and that nobody else can reach, can have it.
    /// </summary>
    private static readonly string[] BothProfiles =
    [
        "ApplicationController",
        "CompareController",
        "ConversationsController",
        "ConversionsController",
        "DebugController",
        "EventsController",
        "FilesController",
        "LogsController",
        "MailController",
        "MetricsController",
        "NotificationsController",
        "OneTaggerController",
        "OptionsController",
        "PlayerController",
        "ReportsController",
        "RoomsController",
        "SearchesController",
        "SendController",
        "ServerController",
        "SessionController",
        "SharesController",
        "TransfersController",
        "UsersController",
        "WatchesController",
    ];

    public static IEnumerable<object[]> Controllers()
        => typeof(Program).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .Select(type => new object[] { type });

    [Theory]
    [MemberData(nameof(Controllers))]
    public void Every_controller_is_decided_on(Type controller)
    {
        var serverOnly = Profiles.ServerOnlyControllers.Contains(controller);
        var both = BothProfiles.Contains(controller.Name);

        Assert.True(serverOnly ^ both, $"{controller.Name} must be in exactly one of Profiles.ServerOnlyControllers and {nameof(ProfilesTests)}.{nameof(BothProfiles)}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("server")]
    [InlineData(" Server ")]
    public void The_server_profile_changes_nothing(string profile)
    {
        Assert.Equal(Profiles.Server, Profiles.Normalize(profile));
        Assert.Empty(Profiles.Preset(profile, Section));
        Assert.Empty(Profiles.Locks(profile, Section));
        Assert.All(Controllers().Select(c => (Type)c[0]), c => Assert.True(Profiles.Has(c, profile)));
    }

    [Fact]
    public void The_server_profile_adds_no_configuration_at_all()
    {
        var root = (IConfigurationRoot)new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Server, Section)
            .AddProfileLocks(Profiles.Server, Section)
            .Build();

        var added = root.Providers.OfType<MemoryConfigurationProvider>().ToList();

        Assert.Equal(2, added.Count);
        Assert.All(added, provider => Assert.Empty(provider.GetChildKeys([], null)));
    }

    [Fact]
    public void Everything_this_adds_defaults_to_how_it_was_before()
    {
        // the backwards-compatibility promise, in one place: with no profile named, every option the desktop work added
        // or extended behaves as it did before it existed. A change to any of these defaults changes the Docker image
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Normalize(null), Section)
            .AddProfileLocks(Profiles.Normalize(null), Section));

        Assert.Equal(Profiles.Server, Profiles.Normalize(null));
        Assert.Equal("flac,wav,mp3,ogg,opus", options.Player.Originals);
        Assert.True(options.Metrics.RuntimeStats);
        Assert.Equal("rename", options.Transfers.Download.Destination.Exists);
        Assert.False(options.Transfers.Download.Destination.FinderNames);
        Assert.False(options.Transfers.Download.Destination.WindowsNames);
        Assert.False(options.Web.AlwaysWide);
        Assert.False(options.Web.HideLogOut);
        Assert.False(options.Web.DefaultTableView);
        Assert.False(options.Shares.MusicOnly);
        Assert.Null(options.Web.IpAddress);
        Assert.False(options.Web.Https.Disabled);
        Assert.False(options.Soulseek.DistributedNetwork.DisableChildren);
        Assert.Equal(Environment.ProcessorCount, options.Shares.Cache.Workers);
        Assert.False(options.Player.Analysis.Enabled);
        Assert.Equal(string.Empty, options.Searches.DefaultFilter);
    }

    [Theory]
    [InlineData("desktop", true)]
    [InlineData("DESKTOP", true)]
    [InlineData("server", true)]
    [InlineData("laptop", false)]
    public void Only_named_profiles_are_known(string profile, bool known)
    {
        Assert.Equal(known, Profiles.IsKnown(profile));
    }

    [Fact]
    public void Every_desktop_value_is_an_option()
    {
        // a key that names no option binds to nothing and changes nothing, silently; this is where a typo shows
        static bool IsOption(string key)
        {
            var type = typeof(slskd.Options);

            foreach (var segment in key.Split(':').Skip(1))
            {
                var property = type.GetProperty(segment, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

                if (property is null || !property.CanWrite)
                {
                    return false;
                }

                type = property.PropertyType;
            }

            return true;
        }

        var desktop = Profiles.Preset(Profiles.Desktop, Section).Concat(Profiles.Locks(Profiles.Desktop, Section)).ToList();

        Assert.NotEmpty(desktop);
        Assert.All(desktop, pair => Assert.True(IsOption(pair.Key), $"{pair.Key} is not an option"));
    }

    [Fact]
    public void The_desktop_preset_sets_its_values()
    {
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section));

        Assert.True(options.Web.Https.Disabled);
        Assert.True(options.Soulseek.DistributedNetwork.DisableChildren);
        Assert.Equal(2, options.Shares.Cache.Workers);
        Assert.Equal("number", options.Transfers.Download.Destination.Exists);
        Assert.True(options.Transfers.Download.Destination.FinderNames);
        Assert.False(options.Transfers.Download.Destination.WindowsNames);
        Assert.True(options.Web.AlwaysWide);
        Assert.True(options.Web.HideLogOut);
        Assert.True(options.Web.DefaultTableView);
        Assert.True(options.Shares.MusicOnly);
        Assert.False(options.Metrics.RuntimeStats);
        Assert.Equal("audio/aiff", Codecs.OriginalType(".aiff", options.Player.Originals));
        Assert.Equal("audio/mp4", Codecs.OriginalType(".m4a", options.Player.Originals));
        Assert.True(options.Player.Analysis.UsesBuiltin);
        Assert.Equal(1, options.Player.Analysis.Builtin.Concurrency);
        Assert.True(options.Transfers.Conversion.Enabled);
        Assert.False(options.Transfers.Conversion.OnCompletion);

        // Send offered, with no destination: nothing is sent anywhere until one is configured
        Assert.True(options.Transfers.Send.Enabled);
        Assert.Empty(options.Transfers.Send.Destinations);
        Assert.Null(options.Transfers.Send.FoldersLine);
        Assert.False(new slskd.Options().Transfers.Send.Enabled);
        Assert.Equal("builtin", options.Transfers.Compare.Source);
        Assert.True(options.Transfers.Compare.UsesBuiltin);
        Assert.False(options.Transfers.Compare.UsesProvider);
        Assert.Equal(Profiles.ImageFilter, options.Searches.DefaultFilter);
    }

    [Fact]
    public void The_desktop_options_the_page_is_sent_open_search_results_with_images_hidden()
    {
        // what GET /api/v0/options and the hub send, as the page reads it: options.searches.defaultFilter
        var desktop = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddProfileLocks(Profiles.Desktop, Section));

        var json = System.Text.Json.JsonSerializer.SerializeToElement(desktop.Redact(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        });
        var filter = json.GetProperty("searches").GetProperty("defaultFilter").GetString();

        Assert.Equal(Profiles.ImageFilter, filter);
        Assert.All(new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic" }, extension =>
            Assert.Contains($"-{extension}", filter.Split(' ')));
    }

    [Theory]
    [InlineData("islossless", "islossless")]
    [InlineData("", "")]
    public void The_apps_settings_replace_the_desktop_filter_and_empty_means_none(string set, string expected)
    {
        // the apps send SLSKD_SEARCH_DEFAULT_FILTER, empty for no filter. A variable set to nothing reaches the server
        // as an empty string, not as a missing one, and the environment provider keeps it (it skips only a missing
        // variable): an empty value at the environment's level has to win over the preset beneath it. In memory here,
        // since a process cannot give itself an empty variable (setting one to empty removes it)
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:searches:defaultfilter"] = set }));

        Assert.Equal(expected, options.Searches.DefaultFilter);
    }

    [Fact]
    public void The_docker_image_hides_the_same_images()
    {
        // the Dockerfile's ENV and the desktop preset say the same thing in two places; this keeps them together
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "Dockerfile")))
        {
            directory = directory.Parent;
        }

        // the image's own build runs these tests without the Dockerfile beside them; a checkout (CI, a developer's
        // machine) always has it, and that is where the two are kept together
        if (directory is null)
        {
            return;
        }

        var dockerfile = System.IO.File.ReadAllText(System.IO.Path.Combine(directory.FullName, "Dockerfile"));

        Assert.Contains($"SLSKD_SEARCH_DEFAULT_FILTER=\"{Profiles.ImageFilter}\"", dockerfile);
    }

    [Fact]
    public void Compare_is_off_on_a_server_that_does_not_ask_for_it_and_can_be_turned_off_on_the_desktop()
    {
        var server = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Server, Section));

        Assert.Null(server.Transfers.Compare.Source);
        Assert.Equal("off", server.Transfers.Compare.EffectiveSource);

        var asked = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Server, Section)
            .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:transfers:compare:source"] = "builtin" }));

        Assert.True(asked.Transfers.Compare.UsesBuiltin);

        var desktop = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:transfers:compare:source"] = "off" }));

        Assert.False(desktop.Transfers.Compare.UsesBuiltin);
        Assert.False(desktop.Transfers.Compare.UsesProvider);
    }

    [Fact]
    public void The_desktop_options_the_page_is_sent_offer_Compare_by_the_builtin_comparer()
    {
        // what GET /api/v0/options and the hub send: the options redacted, then serialised as the API does. The page
        // draws Compare from transfers.compare.usesBuiltin or usesProvider (src/web/src/lib/compare.js), which are
        // worked out on the server, so they must survive both
        var desktop = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddProfileLocks(Profiles.Desktop, Section));

        var json = System.Text.Json.JsonSerializer.SerializeToElement(desktop.Redact(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        });
        var compare = json.GetProperty("transfers").GetProperty("compare");

        Assert.Equal("builtin", compare.GetProperty("source").GetString());
        Assert.False(compare.GetProperty("enabled").GetBoolean());
        Assert.True(compare.GetProperty("usesBuiltin").GetBoolean());
        Assert.False(compare.GetProperty("usesProvider").GetBoolean());
    }

    [Fact]
    public void The_desktop_preset_lies_beneath_the_users_configuration()
    {
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["slskd:soulseek:distributednetwork:disablechildren"] = "false",
                ["slskd:shares:cache:workers"] = "4",
            }));

        Assert.False(options.Soulseek.DistributedNetwork.DisableChildren);
        Assert.Equal(4, options.Shares.Cache.Workers);
    }

    [Fact]
    public void Nothing_the_desktop_leaves_listening_on_the_network_but_soulseek()
    {
        // every address the web UI can be reached at is loopback, HTTPS included, which has an address of its own and
        // listens everywhere without one; turning HTTPS back on keeps it there
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:web:https:disabled"] = "false" })
            .AddProfileLocks(Profiles.Desktop, Section));

        Assert.Equal("127.0.0.1", options.Web.IpAddress);
        Assert.False(options.Web.Https.Disabled);
        Assert.Equal("127.0.0.1", options.Web.Https.IpAddress);
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("192.168.1.20")]
    public void No_configuration_widens_where_the_desktops_ui_listens(string address)
    {
        // a slskd.yml, an SLSKD_HTTP_IP_ADDRESS the app inherited, or the overlay: all lie beneath the locks
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["slskd:web:ipaddress"] = address,
                ["slskd:web:https:ipaddress"] = address,
                ["slskd:web:https:disabled"] = "false",
            })
            .AddProfileLocks(Profiles.Desktop, Section));

        Assert.Equal("127.0.0.1", options.Web.IpAddress);
        Assert.Equal("127.0.0.1", options.Web.Https.IpAddress);
    }

    [Fact]
    public void A_server_still_listens_where_it_is_told()
    {
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Server, Section)
            .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:web:ipaddress"] = "192.168.1.20" })
            .AddProfileLocks(Profiles.Server, Section));

        Assert.Equal("192.168.1.20", options.Web.IpAddress);
    }

    [Fact]
    public void The_desktop_locks_hold_against_everything()
    {
        var options = Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddProfilePreset(Profiles.Desktop, Section)
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["slskd:transfers:sharelinks:enabled"] = "true",
                ["slskd:relay:enabled"] = "true",
                ["slskd:metrics:enabled"] = "true",
                ["slskd:integrations:vpn:enabled"] = "true",
                ["slskd:integrations:notifications:events:connectionlost:enabled"] = "true",
                ["slskd:remotefileretrieval"] = "true",
            })
            .AddProfileLocks(Profiles.Desktop, Section));

        Assert.False(options.Transfers.ShareLinks.Enabled);
        Assert.False(options.Relay.Enabled);
        Assert.False(options.Metrics.Enabled);
        Assert.False(options.Integrations.Vpn.Enabled);
        Assert.False(options.Integrations.Notifications.Events.ConnectionLost.Enabled);
        Assert.False(options.RemoteFileRetrieval);
    }

    [Fact]
    public void The_desktop_leaves_out_server_only_controllers()
    {
        static ControllerFeature Feature(string profile)
        {
            var feature = new ControllerFeature();
            feature.Controllers.Add(typeof(ShareLinksController).GetTypeInfo());
            feature.Controllers.Add(typeof(SearchesController).GetTypeInfo());
            feature.Controllers.Add(typeof(OptionsController).GetTypeInfo());

            new Profiles.ControllerFilter(profile).PopulateFeature([], feature);
            return feature;
        }

        var desktop = Feature(Profiles.Desktop).Controllers.Select(c => c.AsType()).ToList();
        var server = Feature(Profiles.Server).Controllers.Select(c => c.AsType()).ToList();

        Assert.DoesNotContain(typeof(ShareLinksController), desktop);
        Assert.Contains(typeof(SearchesController), desktop);
        Assert.Contains(typeof(ShareLinksController), server);
        Assert.Equal(3, server.Count);
    }

    [Fact]
    public void Originals_default_to_what_every_browser_may_play()
    {
        var offered = new slskd.Options().Player.Originals;

        Assert.Equal(Codecs.DefaultOriginals, offered);
        Assert.Equal("audio/flac", Codecs.OriginalType(".flac", offered));
        Assert.Null(Codecs.OriginalType(".aiff", offered));
        Assert.Null(Codecs.OriginalType(".aif", offered));
        Assert.Null(Codecs.OriginalType(".m4a", offered));
    }

    [Theory]
    [InlineData("flac,wav", true)]
    [InlineData(" .FLAC , aiff ", true)]
    [InlineData("", true)]
    [InlineData("flac,wma", false)]
    [InlineData("exe", false)]
    public void Originals_name_only_formats_that_can_be_sent_as_they_are(string originals, bool valid)
    {
        var player = new slskd.Options.PlayerOptions { Originals = originals };

        var results = player.Validate(new ValidationContext(player)).ToList();

        Assert.Equal(valid, results.Count == 0);
    }

    private static slskd.Options Bind(IConfigurationBuilder builder)
    {
        var options = new slskd.Options();
        builder.Build().GetSection(Section).Bind(options, o => o.BindNonPublicProperties = true);
        return options;
    }
}
