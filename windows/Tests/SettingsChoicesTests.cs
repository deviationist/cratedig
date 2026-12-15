// <copyright file="SettingsChoicesTests.cs" company="Robert S.">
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

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Cratedig.Desktop.Tests;

/// <summary>
///     Every Settings choice as the server reads it, and as the settings file keeps it: what macos/Checks checks of
///     <c>DesktopSettings.environment</c>, <c>Conversion</c> and <c>overridden(by:)</c>.
/// </summary>
public sealed class SettingsChoicesTests
{
    private const string Base = """{"port": 5030, "webUsername": "u", "webPassword": "p", "jwtKey": "k" """;

    private static DesktopSettings Settings(string extra = "") => DesktopSettings.Parse(Base + extra + "}");

    private static ConversionRule Rule(string[] from, string format = "aiff", int? bitDepth = null, int? sampleRate = null, int bitrate = 320)
        => new() { From = [.. from], Format = format, BitDepth = bitDepth, SampleRate = sampleRate, Bitrate = bitrate };

    // ---- settings brought over from Advanced ----

    [Fact]
    public void With_nothing_chosen_only_the_time_zone_is_sent()
    {
        Assert.Equal(new Dictionary<string, string> { ["SLSKD_WATCH_TIMEZONE"] = "Europe/Oslo" }, Settings().Environment("Europe/Oslo", _ => true));
        Assert.Empty(Settings().Environment(null, _ => true));
        Assert.Empty(Settings().Environment(string.Empty, _ => true));
    }

    [Fact]
    public void Each_choice_is_sent_as_the_server_reads_it()
    {
        var promoted = Settings();
        promoted.HelpOthersSearch = true;
        promoted.DownloadSlots = 4;
        promoted.DeleteFileOnRemoval = true;
        promoted.DownloadRetries = 6;
        promoted.ProfileDescription = "House and disco";
        promoted.ProfilePicture = @"C:\gone\picture.jpg";
        promoted.Rooms = ["house", " ", "disco", "a;b"];

        var sent = promoted.Environment(null, _ => false);
        Assert.Equal("false", sent["SLSKD_SLSK_DNET_NO_CHILDREN"]);
        Assert.Equal("4", sent["SLSKD_DOWNLOAD_SLOTS"]);
        Assert.Equal("true", sent["SLSKD_DELETE_FILE_ON_REMOVAL"]);
        Assert.Equal("6", sent["SLSKD_DOWNLOAD_RETRY_ATTEMPTS"]);
        Assert.Equal("House and disco", sent["SLSKD_SLSK_DESCRIPTION"]);

        // a picture that is gone is not sent: the server would refuse to start
        Assert.False(sent.ContainsKey("SLSKD_SLSK_PICTURE"));
        Assert.Equal(@"C:\gone\picture.jpg", promoted.Environment(null, _ => true)["SLSKD_SLSK_PICTURE"]);

        // rooms in one variable, without empty names or ones the separator would split
        Assert.Equal("house;disco", sent["SLSKD_ROOMS"]);
        Assert.False(sent.ContainsKey("SLSKD_WATCH_TIMEZONE"));
    }

    [Fact]
    public void The_search_filter_is_the_presets_until_chosen_and_empty_is_sent_as_no_filter()
    {
        var settings = Settings();
        Assert.Null(settings.SearchDefaultFilter);
        Assert.False(settings.Environment(null, _ => true).ContainsKey("SLSKD_SEARCH_DEFAULT_FILTER"));

        settings.SearchDefaultFilter = "islossless -.jpg";
        Assert.Equal("islossless -.jpg", settings.Environment(null, _ => true)["SLSKD_SEARCH_DEFAULT_FILTER"]);
        Assert.Equal("islossless -.jpg", DesktopSettings.Parse(settings.ToJson()).SearchDefaultFilter);

        // an empty variable reaches the server as empty, and replaces the preset's filter there
        settings.SearchDefaultFilter = string.Empty;
        Assert.Equal(string.Empty, settings.Environment(null, _ => true)["SLSKD_SEARCH_DEFAULT_FILTER"]);
        Assert.Equal(string.Empty, DesktopSettings.Parse(settings.ToJson()).SearchDefaultFilter);
    }

    [Fact]
    public void Writing_the_measured_bpm_is_on_and_only_off_is_said()
    {
        var settings = Settings();
        Assert.True(settings.WriteBpm);
        Assert.False(settings.Environment(null, _ => true).ContainsKey("SLSKD_PLAYER_ANALYSIS_WRITE_BPM"));

        settings.WriteBpm = false;
        Assert.Equal("false", settings.Environment(null, _ => true)["SLSKD_PLAYER_ANALYSIS_WRITE_BPM"]);
        Assert.False(DesktopSettings.Parse(settings.ToJson()).WriteBpm);
    }

    [Fact]
    public void Lists_keep_their_entries_for_days_sent_in_minutes_for_every_finished_state()
    {
        var tidy = Settings();
        tidy.KeepDownloadsDays = 7;
        tidy.KeepSearchesDays = 1;

        var sent = tidy.Environment(null, _ => true);
        foreach (var state in new[] { "SUCCEEDED", "ERRORED", "CANCELLED", "FAILED" })
        {
            Assert.Equal("10080", sent[$"SLSKD_RETENTION_DOWNLOAD_{state}"]);
        }

        Assert.False(sent.ContainsKey("SLSKD_RETENTION_UPLOAD_SUCCEEDED"));
        Assert.Equal("1440", sent["SLSKD_RETENTION_SEARCH"]);
    }

    [Fact]
    public void The_servers_environment_carries_settings_choices_and_the_speeds_beside_them()
    {
        var paths = Paths.Resolve(_ => null, @"C:\r", @"C:\l", @"C:\d", @"C:\app");
        var settings = Settings(""", "uploadSlots": 4, "downloadSlots": 2, "rooms": ["house"], "conversion": {"enabled": false}, "keepUploadsDays": 30""");
        var environment = ServerEnvironment.Build(settings, paths, @"D:\dl", new Dictionary<string, string>(), "Europe/Oslo", _ => false);

        Assert.Equal("4", environment["SLSKD_UPLOAD_SLOTS"]);
        Assert.Equal("2", environment["SLSKD_DOWNLOAD_SLOTS"]);
        Assert.Equal("house", environment["SLSKD_ROOMS"]);
        Assert.Equal("false", environment["SLSKD_CONVERSION"]);
        Assert.Equal("43200", environment["SLSKD_RETENTION_UPLOAD_FAILED"]);
        Assert.Equal("Europe/Oslo", environment["SLSKD_WATCH_TIMEZONE"]);
    }

    // ---- the file ----

    [Fact]
    public void Offering_the_last_phrase_back_is_on_and_only_off_is_said()
    {
        var settings = Settings();
        Assert.True(settings.RecallLastPhrase);
        Assert.False(settings.Environment(null, _ => true).ContainsKey("SLSKD_SEARCH_RECALL_LAST_PHRASE"));

        settings.RecallLastPhrase = false;
        Assert.Equal("false", settings.Environment(null, _ => true)["SLSKD_SEARCH_RECALL_LAST_PHRASE"]);
        Assert.False(DesktopSettings.Parse(settings.ToJson()).RecallLastPhrase);
    }

    [Fact]
    public void Settings_saved_before_the_recall_switch_existed_read_it_as_on()
    {
        using var saved = JsonDocument.Parse(Settings().ToJson());
        var without = saved.RootElement.EnumerateObject()
            .Where(property => property.Name != "recallLastPhrase")
            .ToDictionary(property => property.Name, property => property.Value);

        Assert.True(DesktopSettings.Parse(JsonSerializer.Serialize(without)).RecallLastPhrase);
    }

    [Fact]
    public void Every_choice_is_kept_in_the_file_under_the_macs_names_and_read_back()
    {
        var settings = Settings();
        settings.HelpOthersSearch = true;
        settings.DownloadSlots = 3;
        settings.DeleteFileOnRemoval = true;
        settings.DownloadRetries = 5;
        settings.WriteBpm = false;
        settings.RecallLastPhrase = false;
        settings.ProfileDescription = "Hello";
        settings.ProfilePicture = @"C:\p.png";
        settings.Rooms = ["house"];
        settings.KeepDownloadsDays = 7;
        settings.KeepUploadsDays = 30;
        settings.KeepSearchesDays = 1;
        settings.Appearance = "dark";
        settings.Conversion.Rules = [Rule(["aac"], "mp3", bitrate: 192), Rule(["wav"], "flac", bitDepth: 16)];
        settings.Conversion.Folder = @"D:\Copies";
        settings.Conversion.Destination = "folder";

        using var saved = JsonDocument.Parse(settings.ToJson());
        var root = saved.RootElement;
        foreach (var name in new[]
        {
            "helpOthersSearch", "downloadSlots", "deleteFileOnRemoval", "downloadRetries", "writeBpm", "recallLastPhrase", "profileDescription",
            "profilePicture", "rooms", "keepDownloadsDays", "keepUploadsDays", "keepSearchesDays", "appearance", "conversion",
        })
        {
            Assert.True(root.TryGetProperty(name, out _), name);
        }

        var conversion = root.GetProperty("conversion");
        foreach (var name in new[] { "enabled", "onCompletion", "target", "rules", "tags", "artwork", "destination", "folder", "original" })
        {
            Assert.True(conversion.TryGetProperty(name, out _), name);
        }

        Assert.False(conversion.TryGetProperty("format", out _));
        Assert.False(conversion.TryGetProperty("bitrate", out _));
        Assert.False(conversion.GetProperty("rules")[0].TryGetProperty("id", out _));
        Assert.Equal(16, conversion.GetProperty("rules")[1].GetProperty("bitDepth").GetInt32());

        var again = DesktopSettings.Parse(settings.ToJson());
        Assert.True(again.SameAs(settings));
        Assert.Equal(["aac to mp3 bitrate=192", "wav to flac bit_depth=16"], again.Conversion.Rules.Select(rule => rule.Line));
    }

    [Fact]
    public void Settings_from_before_conversion_existed_take_its_defaults_and_offer_convert()
    {
        var conversion = Settings().Conversion;
        Assert.True(conversion.Enabled);
        Assert.Equal("flac to aiff", conversion.RulesLine);
        Assert.Empty(conversion.Environment);
        Assert.False(Settings(""", "conversion": {"enabled": false}""").Conversion.Enabled);
        Assert.True(Settings(""", "conversion": null, "rooms": null""").Conversion.Enabled);
    }

    [Theory]
    [InlineData("""{"format": "mp3", "bitrate": 256}""", "flac to mp3 bitrate=256")]
    [InlineData("""{"format": "wav", "target": "custom"}""", "flac to wav")]
    [InlineData("""{"format": "opus"}""", "flac to aiff")]
    [InlineData("""{"format": "mp3"}""", "flac to mp3 bitrate=320")]
    public void A_single_format_from_before_rules_becomes_the_one_rule_and_is_saved_as_rules(string stored, string line)
    {
        var settings = Settings($", \"conversion\": {stored}");
        Assert.Equal(line, settings.Conversion.RulesLine);

        using var saved = JsonDocument.Parse(settings.ToJson());
        var conversion = saved.RootElement.GetProperty("conversion");
        Assert.True(conversion.TryGetProperty("rules", out _));
        Assert.False(conversion.TryGetProperty("format", out _));
        Assert.False(conversion.TryGetProperty("bitrate", out _));
        Assert.Equal(line, DesktopSettings.Parse(settings.ToJson()).Conversion.RulesLine);
    }

    // ---- conversion ----

    [Fact]
    public void A_conversion_choice_is_sent_only_where_it_differs()
    {
        var choice = new ConversionSettings { Enabled = false, OnCompletion = true };
        Assert.Equal(new Dictionary<string, string> { ["SLSKD_CONVERSION"] = "false" }, choice.Environment);

        // a bitrate means nothing to AIFF: rules that do what the server's default does send nothing
        choice = new ConversionSettings { Rules = [Rule(["flac"], "aiff", bitrate: 192)] };
        Assert.Empty(choice.Environment);

        choice = new ConversionSettings { Rules = [Rule(["flac"], "mp3", bitrate: 256)], Tags = false };
        Assert.Equal(
            new Dictionary<string, string> { ["SLSKD_CONVERSION_RULES"] = "flac to mp3 bitrate=256", ["SLSKD_CONVERSION_TAGS"] = "false" },
            choice.Environment);

        choice = new ConversionSettings { Target = "pioneer-xdj-rx2", OnCompletion = true };
        Assert.Equal(
            new Dictionary<string, string> { ["SLSKD_CONVERSION_TARGET"] = "pioneer-xdj-rx2", ["SLSKD_CONVERSION_ON_COMPLETION"] = "true" },
            choice.Environment);
    }

    [Fact]
    public void Rules_are_sent_on_one_line_with_types_in_settings_order()
    {
        var choice = new ConversionSettings
        {
            Rules =
            [
                Rule(["wav", "flac"], "aiff", bitDepth: 24),
                Rule(["aac"], "mp3", bitrate: 256),
                Rule(["alac"], "aiff", sampleRate: 48_000),
            ],
        };

        Assert.Equal("flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256; alac to aiff sample_rate=48000", choice.Environment["SLSKD_CONVERSION_RULES"]);
        Assert.False(choice.Environment.ContainsKey("SLSKD_CONVERSION_FORMAT"));

        choice.Rules = [];
        Assert.Equal("none", choice.Environment["SLSKD_CONVERSION_RULES"]);
    }

    [Fact]
    public void Nothing_the_server_would_refuse_is_sent()
    {
        // no rule without a type, no type twice, no lossy type to a lossless format (it goes to MP3), no depth or rate
        // the format has not got
        var choice = new ConversionSettings
        {
            Rules =
            [
                Rule([], "wav"),
                Rule(["flac", "wav"], "mp3", bitDepth: 24, sampleRate: 96_000, bitrate: 400),
                Rule(["wav", "ogg"], "flac", bitDepth: 32),
            ],
        };
        Assert.Equal("flac,wav to mp3 bitrate=320; ogg to mp3 bitrate=320", choice.RulesLine);

        // a folder of their own only once one is chosen, and replace never with a folder
        choice = new ConversionSettings { Destination = "folder" };
        Assert.False(choice.Environment.ContainsKey("SLSKD_CONVERSION_DESTINATION"));
        choice.Folder = @"D:\Converted";
        choice.Original = "replace";
        Assert.Equal(@"D:\Converted", choice.Environment["SLSKD_CONVERSION_DIR"]);
        Assert.Equal("folder", choice.Environment["SLSKD_CONVERSION_DESTINATION"]);
        Assert.False(choice.Environment.ContainsKey("SLSKD_CONVERSION_ORIGINAL"));

        choice = new ConversionSettings { Original = "replace" };
        Assert.Equal("replace", choice.Environment["SLSKD_CONVERSION_ORIGINAL"]);
    }

    [Fact]
    public void A_type_is_in_one_rule_at_most()
    {
        var choice = new ConversionSettings();
        var first = choice.Rules[0].Id;
        choice.AddRule();
        var second = choice.Rules[1].Id;

        Assert.Equal(["wav"], choice.Rules[1].From);
        Assert.Equal(1, choice.RuleNumberHolding("flac", second));
        Assert.Null(choice.RuleNumberHolding("flac", first));

        choice.SetType("flac", true, second);
        Assert.Equal(["wav"], choice.Rules[1].From);
        Assert.Equal(ConversionSettings.Formats, choice.Rules[1].OfferedFormats);

        // ticking a lossy type in a rule to AIFF turns it to MP3, and only MP3 and AAC are offered
        choice.SetType("aac", true, second);
        Assert.Equal("mp3", choice.Rules[1].Format);
        Assert.Equal(["mp3", "aac"], choice.Rules[1].OfferedFormats);
        Assert.Equal(second, choice.Rules[1].Id);

        choice.SetType("flac", false, first);
        choice.SetType("flac", true, second);
        Assert.Equal(["flac", "wav", "aac"], choice.Rules[1].From);
        Assert.Empty(choice.Rules[0].From);
    }

    [Fact]
    public void A_new_rule_starts_with_the_first_type_no_rule_has()
    {
        var lossyLeft = new ConversionSettings { Rules = [Rule(["flac", "wav", "aiff", "alac", "ape", "wv"])] };
        lossyLeft.AddRule();
        Assert.Equal(["aac"], lossyLeft.Rules[1].From);
        Assert.Equal("mp3", lossyLeft.Rules[1].Format);

        var full = new ConversionSettings { Rules = [Rule([.. ConversionSettings.SourceTypes.Select(type => type.Name)])] };
        full.AddRule();
        Assert.Equal(2, full.Rules.Count);
        Assert.Empty(full.Rules[1].From);

        full.RemoveRule(full.Rules[0].Id);
        Assert.Single(full.Rules);
        Assert.Empty(full.Rules[0].From);
    }

    [Fact]
    public void A_rule_reads_in_words()
    {
        Assert.Equal("FLAC and WAV to AIFF, at most 24-bit", Rule(["flac", "wav"], "aiff", bitDepth: 24).Summary);
        Assert.Equal("M4A (AAC) to MP3, at most 320 kbps", Rule(["aac"], "mp3").Summary);
        Assert.Equal("FLAC, WAV and AIFF to FLAC, at most 16-bit, 44.1 kHz", Rule(["aiff", "flac", "wav"], "flac", bitDepth: 16, sampleRate: 44_100).Summary);
        Assert.Equal("48 kHz", ConversionRule.Kilohertz(48_000));
        Assert.Equal("176.4 kHz", ConversionRule.Kilohertz(176_400));
    }

    [Fact]
    public void Dj_players_are_read_as_the_server_lists_them_and_grouped_by_brand()
    {
        var listed = ConversionProfile.List("""
            [{"name": "pioneer-cdj-3000", "label": "Pioneer DJ CDJ-3000", "brand": "Pioneer DJ", "model": "CDJ-3000", "maker": "AlphaTheta", "kind": "hardware"},
             {"label": "no name"},
             {"name": "acme-one", "label": "Acme One", "maker": "Acme", "kind": "hardware"},
             {"name": "serato-dj-pro", "label": "Serato DJ Pro", "kind": "software"}]
            """);

        Assert.Equal(3, listed.Count);
        Assert.Equal(("Pioneer DJ", "CDJ-3000"), (listed[0].Brand, listed[0].Model));
        Assert.Equal(("Acme", "Acme One"), (listed[1].Brand, listed[1].Model));
        Assert.Equal("Software", listed[2].Brand);
        Assert.Empty(ConversionProfile.List("not json"));
        Assert.Empty(ConversionProfile.List(null));

        (string Brand, string Model)[] devices =
        [
            ("Software", "Traktor Pro"), ("Pioneer DJ", "XDJ-RX"), ("Software", "rekordbox"), ("Denon DJ", "SC6000"),
            ("Pioneer DJ", "CDJ-3000"), ("AlphaTheta", "XDJ-AZ"), ("Software", "Serato DJ Pro"), ("Pioneer DJ", "CDJ-2000"),
        ];
        var grouped = ConversionProfile.Grouped(devices.Select(device => new ConversionProfile($"{device.Brand}-{device.Model}", device.Model, device.Brand, device.Model)));

        Assert.Equal(["AlphaTheta", "Denon DJ", "Pioneer DJ", "Software"], grouped.Select(group => group.Brand));
        Assert.Equal(["CDJ-2000", "CDJ-3000", "XDJ-RX"], grouped[2].Profiles.Select(profile => profile.Model));
        Assert.Equal(["rekordbox", "Serato DJ Pro", "Traktor Pro"], grouped[3].Profiles.Select(profile => profile.Model));
        Assert.Empty(ConversionProfile.Grouped([]));
    }

    // ---- what slskd.yml overrides ----

    private const string AsSent = """
        {"transfers": {
            "upload": {"slots": 10, "speedLimit": 2147483647},
            "download": {"slots": 2147483647, "speedLimit": 2147483647, "deleteFileOnRemoval": false, "retry": {"attempts": 3}},
            "conversion": {"enabled": true, "onCompletion": false}},
         "soulseek": {"distributedNetwork": {"disableChildren": true}, "description": "A cratedig user."},
         "rooms": []}
        """;

    private static Dictionary<string, string> Overridden(DesktopSettings settings, string options)
    {
        using var document = JsonDocument.Parse(options);
        return settings.Overridden(document.RootElement);
    }

    [Fact]
    public void Where_the_server_has_what_settings_shows_nothing_is_flagged()
        => Assert.Empty(Overridden(Settings(), AsSent));

    [Fact]
    public void Where_slskd_yml_sets_otherwise_it_is_flagged_with_its_value()
    {
        var fromFile = AsSent.Replace("\"slots\": 10", "\"slots\": 25").Replace("\"rooms\": []", "\"rooms\": [\"house\"]");
        Assert.Equal(new Dictionary<string, string> { ["uploadSlots"] = "25", ["rooms"] = "house" }, Overridden(Settings(), fromFile));

        var limited = Settings();
        limited.DownloadSlots = 3;
        Assert.Equal(new Dictionary<string, string> { ["downloadSlots"] = "no limit" }, Overridden(limited, AsSent));

        var bpmOff = AsSent.Replace("\"rooms\": []", "\"rooms\": [], \"player\": {\"analysis\": {\"builtin\": {\"writeBpm\": false}}}");
        Assert.Equal(new Dictionary<string, string> { ["writeBpm"] = "off" }, Overridden(Settings(), bpmOff));

        var recallOff = AsSent.Replace("\"rooms\": []", "\"rooms\": [], \"searches\": {\"recallLastPhrase\": false}");
        Assert.Equal(new Dictionary<string, string> { ["recallLastPhrase"] = "off" }, Overridden(Settings(), recallOff));
    }

    [Fact]
    public void A_search_filter_otherwise_than_settings_shows_is_flagged()
    {
        string With(string filter) => AsSent.Replace("\"rooms\": []", $"\"rooms\": [], \"searches\": {{\"defaultFilter\": \"{filter}\"}}");

        Assert.Empty(Overridden(Settings(), With(DesktopSettings.PresetSearchFilter)));
        Assert.Equal(new Dictionary<string, string> { ["searchDefaultFilter"] = "no filter" }, Overridden(Settings(), With(string.Empty)));

        var none = Settings();
        none.SearchDefaultFilter = string.Empty;
        Assert.Empty(Overridden(none, With(string.Empty)));
        Assert.Equal(new Dictionary<string, string> { ["searchDefaultFilter"] = "islossless" }, Overridden(none, With("islossless")));
    }

    [Fact]
    public void How_long_lists_are_kept_is_compared_in_days()
    {
        var tidy = Settings();
        tidy.KeepDownloadsDays = 7;
        tidy.KeepSearchesDays = 1;

        var kept = AsSent.Replace("\"rooms\": []", "\"rooms\": [], \"retention\": {\"transfers\": {\"download\": {\"succeeded\": 10080}, \"upload\": {\"succeeded\": null}}, \"search\": 1440}");
        Assert.Empty(Overridden(tidy, kept));

        var otherwise = AsSent.Replace("\"rooms\": []", "\"rooms\": [], \"retention\": {\"transfers\": {\"download\": {\"succeeded\": 2880}, \"upload\": {\"succeeded\": null}}, \"search\": null}");
        Assert.Equal(
            new Dictionary<string, string> { ["keepDownloadsDays"] = "2 days", ["keepSearchesDays"] = "until removed" },
            Overridden(tidy, otherwise));
    }

    [Fact]
    public void The_servers_rules_are_an_override_only_when_they_do_something_else()
    {
        string With(string rules) => AsSent.Replace("\"onCompletion\": false", $"\"onCompletion\": false, \"rulesInEffect\": {rules}");

        var owned = Settings();
        owned.Conversion.Rules = [Rule(["flac", "wav"], "aiff", bitDepth: 24), Rule(["aac"], "mp3", bitrate: 256)];

        // the same in another order is no override
        Assert.Empty(Overridden(owned, With("""[{"from": ["aac"], "format": "mp3", "bitrate": 256, "bitDepth": null}, {"from": ["wav", "flac"], "format": "aiff", "bitDepth": 24, "bitrate": null}]""")));
        Assert.Equal("FLAC to WAV", Overridden(owned, With("""[{"from": ["flac"], "format": "wav", "bitrate": null}]"""))["conversionRules"]);
        Assert.Equal(
            "FLAC and WAV to AIFF, at most 24-bit; M4A (AAC) to MP3, at most 320 kbps",
            Overridden(owned, With("""[{"from": ["flac", "wav"], "format": "aiff", "bitDepth": 24}, {"from": ["aac"], "format": "mp3", "bitrate": 320}]"""))["conversionRules"]);
        Assert.Equal("no rules", Overridden(owned, With("[]"))["conversionRules"]);

        // rules are not compared while a player is chosen
        owned.Conversion.Target = "pioneer-xdj-rx2";
        Assert.False(Overridden(owned, With("""[{"from": ["flac"], "format": "wav"}]""")).ContainsKey("conversionRules"));
    }

    // ---- the form ----

    [Fact]
    public void A_choice_at_the_servers_default_is_not_kept_as_a_choice()
    {
        var form = Settings();
        form.UploadSlots = 10;
        form.DownloadRetries = 3;
        form.DownloadsFolder = @"c:\users\someone\downloads\cratedig\";
        form.ProfileDescription = "  \n ";
        form.UploadSpeedLimit = 0;
        form.DownloadSlots = 0;
        form.Shares = [@"D:\Music", " "];

        var tidy = form.Tidied(@"C:\Users\someone\Downloads\cratedig");
        Assert.Null(tidy.UploadSlots);
        Assert.Null(tidy.DownloadRetries);
        Assert.Null(tidy.DownloadsFolder);
        Assert.Null(tidy.ProfileDescription);
        Assert.Equal(1, tidy.UploadSpeedLimit);
        Assert.Equal(1, tidy.DownloadSlots);
        Assert.Equal([@"D:\Music"], tidy.Shares);
        Assert.True(Settings().Tidied(@"C:\x").SameAs(Settings()));

        form.DownloadsFolder = @"E:\New";
        form.UploadSlots = 4;
        Assert.Equal(@"E:\New", form.Tidied(@"C:\Users\someone\Downloads\cratedig").DownloadsFolder);
        Assert.Equal(4, form.Tidied(@"C:\x").UploadSlots);
        Assert.False(form.Tidied(@"C:\x").SameAs(Settings()));
    }

    [Fact]
    public void The_search_filter_field_at_the_presets_is_no_choice_and_empty_is_kept()
    {
        var form = Settings();
        form.SearchDefaultFilter = $" {DesktopSettings.PresetSearchFilter} ";
        Assert.Null(form.Tidied(@"C:\x").SearchDefaultFilter);
        Assert.True(form.Tidied(@"C:\x").SameAs(Settings()));

        form.SearchDefaultFilter = "  ";
        Assert.Equal(string.Empty, form.Tidied(@"C:\x").SearchDefaultFilter);

        form.SearchDefaultFilter = " islossless ";
        Assert.Equal("islossless", form.Tidied(@"C:\x").SearchDefaultFilter);
    }

    [Fact]
    public void A_rules_id_does_not_make_two_settings_differ()
    {
        var one = Settings();
        var other = one.Copy();
        Assert.NotEqual(one.Conversion.Rules[0].Id, other.Conversion.Rules[0].Id);
        Assert.True(one.SameAs(other));
    }

    // ---- the account, and words ----

    [Fact]
    public void A_refusal_is_worded_for_what_the_user_meant()
    {
        var taken = new SignInOutcome.Refused("INVALIDPASS");
        Assert.Equal("Someone already has the name \u201Cana\u201D. Choose another.", Account.Explain(taken, AccountIntent.Create, "ana"));
        Assert.StartsWith("The account \u201Cana\u201D exists, but that is not its password.", Account.Explain(taken, AccountIntent.SignIn, "ana"));
        Assert.StartsWith("Soulseek does not allow that name.", Account.Explain(new SignInOutcome.Refused("INVALIDUSERNAME"), AccountIntent.Create, "a"));
        Assert.Equal("Soulseek needs a password.", Account.Explain(new SignInOutcome.Refused("EMPTYPASSWORD"), AccountIntent.SignIn, "a"));
        Assert.Contains("newer one", Account.Explain(new SignInOutcome.Refused("INVALIDVERSION"), AccountIntent.SignIn, "a"));
        Assert.Contains("not taking sign-ins", Account.Explain(new SignInOutcome.Refused("SVRFULL"), AccountIntent.SignIn, "a"));
        Assert.Contains("not taking sign-ins", Account.Explain(new SignInOutcome.Refused("SVRPRIVATE"), AccountIntent.SignIn, "a"));
        Assert.Equal("Soulseek did not accept that name and password (ODD).", Account.Explain(new SignInOutcome.Refused("ODD"), AccountIntent.SignIn, "a"));
        Assert.Equal("Soulseek did not accept that name and password.", Account.Explain(new SignInOutcome.Refused(null), AccountIntent.SignIn, "a"));
        Assert.Contains("Quit Nicotine+ or SoulseekQt", Account.Explain(new SignInOutcome.SignedInElsewhere(), AccountIntent.SignIn, "a"));
        Assert.Contains("could not reach Soulseek", Account.Explain(new SignInOutcome.Unreachable(), AccountIntent.SignIn, "a"));
    }

    [Fact]
    public void The_sign_in_is_read_from_the_servers_state()
    {
        Assert.IsType<SignInOutcome.SignedIn>(SignInOutcome.From(new ServerStatus(true, false, null, null, "ana")));
        Assert.Equal(new SignInOutcome.Refused("INVALIDPASS"), SignInOutcome.From(new ServerStatus(false, false, "login", "INVALIDPASS", null)));
        Assert.IsType<SignInOutcome.SignedInElsewhere>(SignInOutcome.From(new ServerStatus(false, false, "kicked", null, null)));
        Assert.Null(SignInOutcome.From(new ServerStatus(false, true, null, null, null)));
        Assert.Null(SignInOutcome.From(null));
    }

    [Fact]
    public void Making_an_account_needs_the_password_twice()
    {
        Assert.True(Account.CanSignIn(AccountIntent.SignIn, "ana", "pw", string.Empty, busy: false));
        Assert.False(Account.CanSignIn(AccountIntent.SignIn, "  ", "pw", string.Empty, busy: false));
        Assert.False(Account.CanSignIn(AccountIntent.SignIn, "ana", "pw", string.Empty, busy: true));
        Assert.False(Account.CanSignIn(AccountIntent.Create, "ana", "pw", "pv", busy: false));
        Assert.True(Account.CanSignIn(AccountIntent.Create, "ana", "pw", "pw", busy: false));
        Assert.True(Account.PasswordsDiffer(AccountIntent.Create, "pw", "pv"));
        Assert.False(Account.PasswordsDiffer(AccountIntent.Create, "pw", string.Empty));
        Assert.False(Account.PasswordsDiffer(AccountIntent.SignIn, "pw", "pv"));
    }

    [Fact]
    public void Tabs_are_found_by_name_and_choices_are_worded()
    {
        Assert.Equal(SettingsTab.Account, SettingsTabs.Named("account"));
        Assert.Equal(SettingsTab.Network, SettingsTabs.Named(" Network "));
        Assert.Null(SettingsTabs.Named("7"));
        Assert.Null(SettingsTabs.Named("about"));
        Assert.Null(SettingsTabs.Named(null));

        Assert.Equal(["Until I remove them", "1 day", "1 week", "1 month"], DesktopSettings.KeepDays.Select(SettingsWords.Keep));
        Assert.Equal("3 days", SettingsWords.Keep(3));
        Assert.Equal("8.2 Mbit/s", SettingsWords.Megabits(1000));
        Assert.Contains("slskd.yml sets this to 25", SettingsWords.Override("25"));
    }

    [Fact]
    public void A_windows_time_zone_is_named_for_the_computers_region()
    {
        var zone = System.TimeZoneInfo.CreateCustomTimeZone("W. Europe Standard Time", System.TimeSpan.FromHours(1), "W. Europe", "W. Europe");
        Assert.Equal("Europe/Oslo", TimeZones.Iana(zone, "NO"));
        Assert.Equal("Europe/Berlin", TimeZones.Iana(zone, "ZZ"));
        Assert.Equal("Europe/Berlin", TimeZones.Iana(zone));
    }
}
