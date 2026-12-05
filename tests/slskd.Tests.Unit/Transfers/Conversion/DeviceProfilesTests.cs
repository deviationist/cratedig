// <copyright file="DeviceProfilesTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Conversion;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using slskd.Transfers.Conversion;
using slskd.Transfers.Conversion.API;
using Xunit;

public class DeviceProfilesTests
{
    public static IEnumerable<object[]> Names => DeviceProfiles.All.Select(p => new object[] { p.Name });

    [Fact]
    public void Every_profile_converts_into_formats_it_plays_lossless_into_lossless_and_lossy_into_lossy()
    {
        foreach (var profile in DeviceProfiles.All)
        {
            Assert.NotNull(profile.Playing(profile.LosslessTarget));
            Assert.NotNull(profile.Playing(profile.LossyTarget));
            Assert.True(AudioFormats.HasDepth(profile.LosslessTarget), profile.Name);
            Assert.True(AudioFormats.IsLossy(profile.LossyTarget), profile.Name);
            Assert.Contains(profile.LosslessTarget, AudioFormats.Writable);
            Assert.Contains(profile.LossyTarget, AudioFormats.Writable);
        }
    }

    [Fact]
    public void Every_profile_is_grouped_under_the_brand_its_label_names_and_software_under_one_heading()
    {
        foreach (var profile in DeviceProfiles.All)
        {
            if (profile.Kind == DeviceKinds.Software)
            {
                Assert.Equal(DeviceKinds.SoftwareBrand, profile.Brand);
                Assert.Equal(profile.Label, profile.Model);
            }
            else
            {
                // the label is the brand and the model, so a menu's heading and item read as the label does
                Assert.Equal(profile.Label, $"{profile.Brand} {profile.Model}");
            }
        }

        Assert.Equal(
            new[] { "AlphaTheta", "Denon DJ", "Pioneer DJ", DeviceKinds.SoftwareBrand },
            DeviceProfiles.All.Select(p => p.Brand).Distinct().Order(StringComparer.Ordinal));

        // the brand on the product, not the company: AlphaTheta makes Pioneer DJ's players
        var cdj = DeviceProfiles.Find("pioneer-cdj-3000");
        Assert.Equal("Pioneer DJ", cdj.Brand);
        Assert.Equal("CDJ-3000", cdj.Model);
        Assert.Equal("AlphaTheta", cdj.Maker);
    }

    [Fact]
    public void Every_profile_names_its_device_its_version_its_maker_and_a_makers_source_with_the_day_it_was_read()
    {
        Assert.Equal(DeviceProfiles.All.Count, DeviceProfiles.All.Select(p => p.Name).Distinct().Count());

        foreach (var profile in DeviceProfiles.All)
        {
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", profile.Name);
            Assert.False(string.IsNullOrWhiteSpace(profile.Label));
            Assert.False(string.IsNullOrWhiteSpace(profile.Maker));
            Assert.False(string.IsNullOrWhiteSpace(profile.Covers));
            Assert.Contains(profile.Kind, new[] { DeviceKinds.Hardware, DeviceKinds.Software });
            Assert.NotEmpty(profile.Sources);
            Assert.Equal(profile.Sources[0].Url, profile.Source);
            Assert.All(profile.Sources, s =>
            {
                Assert.StartsWith("https://", s.Url, StringComparison.Ordinal);
                Assert.False(string.IsNullOrWhiteSpace(s.Title));
                Assert.True(DateOnly.TryParseExact(s.Checked, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), s.Checked);
            });
            Assert.All(profile.Plays, p => Assert.Contains(p.Format, AudioFormats.Readable));
            Assert.Equal(profile.Plays.Count, profile.Plays.Select(p => p.Format).Distinct().Count());
            Assert.All(profile.Plays, p => Assert.True(p.MinBitrate is null || p.MaxBitrate is null || p.MinBitrate <= p.MaxBitrate, profile.Name));
        }
    }

    [Fact]
    public void Profiles_are_listed_by_label_alphabetically_case_ignored()
    {
        var labels = DeviceProfiles.All.Select(p => p.Label).ToList();

        Assert.Equal(labels.Order(StringComparer.OrdinalIgnoreCase), labels);

        // "rekordbox" is written in lowercase and still sorts between the P and S labels
        Assert.True(labels.IndexOf("rekordbox") > labels.IndexOf("Pioneer DJ XDJ-RX3"));
        Assert.True(labels.IndexOf("rekordbox") < labels.IndexOf("Serato DJ Pro"));
    }

    [Fact]
    public void The_list_the_server_sends_is_in_the_same_order()
    {
        var sent = new ConversionsController(null).GetProfiles();
        var list = Assert.IsType<OkObjectResult>(sent).Value as IEnumerable<DeviceProfileResponse>;

        Assert.Equal(DeviceProfiles.All.Select(p => p.Name), list.Select(p => p.Name));
    }

    [Fact]
    public void The_xdj_rx2_is_what_its_manual_says()
    {
        var profile = DeviceProfiles.Find("Pioneer-XDJ-RX2");

        Assert.Equal(new[] { "mp3", "aac", "wav", "aiff" }, profile.Plays.Select(p => p.Format));
        Assert.Equal(new[] { 44100, 48000 }, profile.Playing(AudioFormats.Aiff).SampleRates);
        Assert.Equal(new[] { 16, 24 }, profile.Playing(AudioFormats.Aiff).BitDepths);
        Assert.Equal(new[] { 32000, 44100, 48000 }, profile.Playing(AudioFormats.Mp3).SampleRates);
        Assert.Equal(320, profile.Playing(AudioFormats.Mp3).MaxBitrate);
        Assert.Equal(32, profile.Playing(AudioFormats.Mp3).MinBitrate);
        Assert.Equal(16, profile.Playing(AudioFormats.Aac).MinBitrate);
        Assert.Equal(800, profile.MaxArtwork);
        Assert.True(profile.JpegArtworkOnly);
        Assert.Null(profile.Playing(AudioFormats.Flac));
    }

    [Theory]
    [InlineData("alphatheta-omnis-duo", "mp3 aac wav aiff alac flac")]
    [InlineData("alphatheta-xdj-az", "mp3 aac wav aiff alac flac")]
    [InlineData("alphatheta-cdj-3000x", "mp3 aac wav aiff alac flac")]
    [InlineData("pioneer-opus-quad", "mp3 aac wav aiff alac flac")]
    [InlineData("pioneer-xdj-rx3", "mp3 aac wav aiff flac")]
    [InlineData("pioneer-cdj-3000", "mp3 aac wav aiff alac flac")]
    [InlineData("pioneer-xdj-xz", "mp3 aac wav aiff flac")]
    [InlineData("pioneer-xdj-rr", "mp3 aac wav aiff")]
    [InlineData("pioneer-xdj-rx2", "mp3 aac wav aiff")]
    [InlineData("pioneer-xdj-1000mk2", "mp3 aac wav aiff alac flac")]
    [InlineData("pioneer-cdj-2000nxs2", "mp3 aac wav aiff alac flac")]
    [InlineData("pioneer-xdj-700", "mp3 aac wav aiff")]
    [InlineData("pioneer-cdj-900nxs", "mp3 aac wav aiff")]
    [InlineData("pioneer-cdj-2000nxs", "mp3 aac wav aiff")]
    [InlineData("pioneer-xdj-rx", "mp3 aac wav aiff")]
    [InlineData("pioneer-xdj-r1", "mp3 aac wav aiff")]
    [InlineData("pioneer-xdj-1000", "mp3 aac wav aiff")]
    [InlineData("pioneer-cdj-850", "mp3 aac wav aiff")]
    [InlineData("pioneer-cdj-2000", "mp3 aac wav aiff")]
    [InlineData("alphatheta-rekordbox", "mp3 aac wav aiff alac flac")]
    [InlineData("denon-engine-os", "aac mp3 alac flac aiff ogg wav")]
    [InlineData("engine-dj-desktop", "aac mp3 alac flac aiff ogg wav")]
    [InlineData("algoriddim-djay-pro-mac", "mp3 aac alac wav aiff flac ogg")]
    [InlineData("algoriddim-djay-pro-windows", "mp3 aac wav aiff flac ogg wma")]
    [InlineData("native-instruments-traktor-pro", "mp3 aac wav aiff flac ogg")]
    [InlineData("serato-dj-pro", "mp3 ogg alac flac aiff wav aac")]
    public void Each_profile_plays_the_formats_its_maker_lists(string name, string formats)
    {
        Assert.Equal(formats.Split(' '), DeviceProfiles.Find(name).Plays.Select(p => p.Format));
    }

    [Fact]
    public void Every_profile_is_tested_by_name()
    {
        // the table above names each profile once; a profile added without a row fails here
        var tested = typeof(DeviceProfilesTests).GetMethod(nameof(Each_profile_plays_the_formats_its_maker_lists))
            .GetCustomAttributes(typeof(InlineDataAttribute), false)
            .Cast<InlineDataAttribute>()
            .Select(a => (string)a.GetData(null).Single()[0]);

        Assert.Equal(DeviceProfiles.All.Select(p => p.Name).Order(), tested.Order());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_file_each_profile_plays_is_left_as_it_is(string name)
    {
        var target = For(name);

        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Lossless(AudioFormats.Aiff, "pcm_s16be", 44100, 16), target).Outcome);
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Lossless(AudioFormats.Wav, "pcm_s24le", 48000, 24), target).Outcome);
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 44100, 320), target).Outcome);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_format_no_profile_plays_becomes_its_lossless_or_lossy_target_without_raising_anything(string name)
    {
        var profile = DeviceProfiles.Find(name);

        // Monkey's Audio: lossless, played by none
        var ape = ConversionRule.Decide(Lossless(AudioFormats.Ape, "ape", 44100, 16), For(name));
        Assert.Equal(ConversionOutcomes.Convert, ape.Outcome);
        Assert.Equal(profile.LosslessTarget, ape.Format);
        Assert.Equal(44100, ape.SampleRate);
        Assert.Equal(16, ape.BitDepth);

        // Opus: lossy, played by none; never made lossless, never above its own bitrate
        var opus = ConversionRule.Decide(Lossy(AudioFormats.Opus, "opus", 48000, 128), For(name));
        Assert.Equal(ConversionOutcomes.Convert, opus.Outcome);
        Assert.Equal(profile.LossyTarget, opus.Format);
        Assert.Equal(48000, opus.SampleRate);
        Assert.Equal(128, opus.Bitrate);
    }

    [Theory]
    [InlineData("alphatheta-omnis-duo", "flac", 48000, 24)]
    [InlineData("alphatheta-xdj-az", "flac", 96000, 24)]
    [InlineData("alphatheta-cdj-3000x", "flac", 96000, 24)]
    [InlineData("pioneer-opus-quad", "flac", 96000, 24)]
    [InlineData("pioneer-xdj-rx3", "flac", 48000, 24)]
    [InlineData("pioneer-cdj-3000", "flac", 96000, 24)]
    [InlineData("pioneer-xdj-xz", "flac", 48000, 24)]
    [InlineData("pioneer-xdj-rr", "aiff", 48000, 24)]
    [InlineData("pioneer-xdj-rx2", "aiff", 48000, 24)]
    [InlineData("pioneer-xdj-1000mk2", "flac", 48000, 24)]
    [InlineData("pioneer-cdj-2000nxs2", "flac", 96000, 24)]
    [InlineData("pioneer-xdj-700", "aiff", 48000, 24)]
    [InlineData("pioneer-cdj-900nxs", "aiff", 48000, 24)]
    [InlineData("pioneer-cdj-2000nxs", "aiff", 48000, 24)]
    [InlineData("pioneer-xdj-rx", "aiff", 48000, 24)]
    [InlineData("pioneer-xdj-r1", "aiff", 48000, 24)]
    [InlineData("pioneer-xdj-1000", "aiff", 48000, 24)]
    [InlineData("pioneer-cdj-850", "aiff", 48000, 24)]
    [InlineData("pioneer-cdj-2000", "aiff", 48000, 24)]
    [InlineData("alphatheta-rekordbox", null, 0, 0)]
    [InlineData("denon-engine-os", null, 0, 0)]
    [InlineData("engine-dj-desktop", null, 0, 0)]
    [InlineData("algoriddim-djay-pro-mac", null, 0, 0)]
    [InlineData("algoriddim-djay-pro-windows", null, 0, 0)]
    [InlineData("native-instruments-traktor-pro", null, 0, 0)]
    [InlineData("serato-dj-pro", null, 0, 0)]
    public void A_24_bit_192_kHz_flac_comes_down_to_what_each_profile_takes(string name, string format, int rate, int depth)
    {
        var plan = ConversionRule.Decide(Lossless(AudioFormats.Flac, "flac", 192000, 24), For(name));

        if (format is null)
        {
            Assert.Equal(ConversionOutcomes.Leave, plan.Outcome);
            return;
        }

        Assert.Equal(ConversionOutcomes.Convert, plan.Outcome);
        Assert.Equal(format, plan.Format);
        Assert.Equal(rate, plan.SampleRate);
        Assert.Equal(depth, plan.BitDepth);
    }

    [Theory]
    [InlineData("alphatheta-rekordbox", "flac", 96000)] // rekordbox lists 192 kHz but not 176.4
    [InlineData("denon-engine-os", null, 0)] // 44.1 to 192 kHz
    [InlineData("pioneer-cdj-3000", "flac", 96000)]
    [InlineData("pioneer-xdj-1000mk2", "flac", 48000)]
    [InlineData("serato-dj-pro", null, 0)]
    public void A_176_4_kHz_flac_comes_down_to_the_highest_rate_below_it(string name, string format, int rate)
    {
        var plan = ConversionRule.Decide(Lossless(AudioFormats.Flac, "flac", 176400, 24), For(name));

        Assert.Equal(format is null ? ConversionOutcomes.Leave : ConversionOutcomes.Convert, plan.Outcome);

        if (format is not null)
        {
            Assert.Equal(format, plan.Format);
            Assert.Equal(rate, plan.SampleRate);
            Assert.Equal(24, plan.BitDepth);
        }
    }

    [Theory]
    [InlineData("pioneer-cdj-3000", 24)]
    [InlineData("pioneer-xdj-rx2", 24)]
    [InlineData("pioneer-xdj-rx", 24)]
    [InlineData("pioneer-cdj-850", 24)]
    [InlineData("alphatheta-rekordbox", 24)]
    [InlineData("denon-engine-os", null)] // 16 to 32 bit
    [InlineData("native-instruments-traktor-pro", null)]
    public void A_32_bit_wav_comes_down_to_the_deepest_each_profile_takes(string name, int? depth)
    {
        var plan = ConversionRule.Decide(Lossless(AudioFormats.Wav, "pcm_s32le", 48000, 32), For(name));

        Assert.Equal(depth is null ? ConversionOutcomes.Leave : ConversionOutcomes.Convert, plan.Outcome);
        Assert.Equal(depth, plan.BitDepth);
    }

    [Theory]
    [InlineData("pioneer-xdj-rx2", "wav")]
    [InlineData("pioneer-cdj-3000", "flac")]
    [InlineData("alphatheta-omnis-duo", "flac")]
    [InlineData("alphatheta-rekordbox", "flac")]
    [InlineData("denon-engine-os", "flac")]
    public void A_22_05_kHz_lossless_file_is_refused_where_every_rate_taken_is_above_it(string name, string format)
    {
        var plan = ConversionRule.Decide(Lossless(format, format == "wav" ? "pcm_s16le" : "flac", 22050, 16), For(name));

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Contains("a copy is never raised", plan.Reason);
    }

    [Theory]
    [InlineData("pioneer-xdj-1000mk2", ConversionOutcomes.Leave)] // MPEG-2 Layer III, 16/22.05/24 kHz
    [InlineData("pioneer-cdj-2000nxs2", ConversionOutcomes.Leave)]
    [InlineData("pioneer-xdj-700", ConversionOutcomes.Leave)]
    [InlineData("alphatheta-rekordbox", ConversionOutcomes.Leave)]
    [InlineData("denon-engine-os", ConversionOutcomes.Leave)] // no MP3 rates stated
    [InlineData("pioneer-xdj-rx3", ConversionOutcomes.Refuse)] // 32/44.1/48 kHz only
    [InlineData("pioneer-xdj-xz", ConversionOutcomes.Refuse)]
    [InlineData("pioneer-cdj-3000", ConversionOutcomes.Refuse)] // 44.1/48 kHz only
    [InlineData("alphatheta-cdj-3000x", ConversionOutcomes.Refuse)]
    [InlineData("pioneer-xdj-r1", ConversionOutcomes.Leave)]
    [InlineData("pioneer-xdj-1000", ConversionOutcomes.Leave)]
    [InlineData("pioneer-cdj-2000", ConversionOutcomes.Leave)]
    [InlineData("pioneer-xdj-rx", ConversionOutcomes.Refuse)]
    [InlineData("pioneer-cdj-850", ConversionOutcomes.Refuse)]
    public void A_22_05_kHz_mp3_is_left_where_mpeg_2_layer_iii_is_listed_and_never_raised_where_it_is_not(string name, string outcome)
    {
        Assert.Equal(outcome, ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 22050, 64), For(name)).Outcome);
    }

    [Fact]
    public void An_mp3_below_the_lowest_bitrate_a_player_lists_is_not_taken_as_playable()
    {
        // the CDJ-3000 lists MP3 from 32 kbps; a copy is never raised to it, so the file is refused
        var plan = ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 44100, 24), For("pioneer-cdj-3000"));

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.False(DeviceProfiles.Find("pioneer-cdj-3000").Playing(AudioFormats.Mp3).Takes(Lossy(AudioFormats.Mp3, "mp3", 44100, 24), 2));
        Assert.True(DeviceProfiles.Find("pioneer-cdj-3000").Playing(AudioFormats.Mp3).Takes(Lossy(AudioFormats.Mp3, "mp3", 44100, 32), 2));
    }

    [Fact]
    public void A_lossy_copy_below_32_kHz_is_held_to_what_mpeg_2_layer_iii_carries()
    {
        // an Ogg the XDJ-1000MK2 does not play, at 24 kHz: an MP3 at 24 kHz, which goes no higher than 160 kbps
        var plan = ConversionRule.Decide(Lossy(AudioFormats.Ogg, "vorbis", 24000, 192), For("pioneer-xdj-1000mk2"));

        Assert.Equal(ConversionOutcomes.Convert, plan.Outcome);
        Assert.Equal(AudioFormats.Mp3, plan.Format);
        Assert.Equal(24000, plan.SampleRate);
        Assert.Equal(160, plan.Bitrate);
    }

    [Fact]
    public void An_alac_file_is_converted_for_software_that_does_not_list_it_and_left_for_software_that_does()
    {
        var alac = Lossless(AudioFormats.Alac, "alac", 44100, 16);

        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(alac, For("algoriddim-djay-pro-mac")).Outcome);
        Assert.Equal(AudioFormats.Aiff, ConversionRule.Decide(alac, For("algoriddim-djay-pro-windows")).Format);
        Assert.Equal(AudioFormats.Aiff, ConversionRule.Decide(alac, For("native-instruments-traktor-pro")).Format);
        Assert.Equal(AudioFormats.Aiff, ConversionRule.Decide(alac, For("pioneer-xdj-xz")).Format);
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(alac, For("pioneer-xdj-1000mk2")).Outcome);
    }

    [Fact]
    public void A_wma_file_is_left_only_for_software_that_lists_it()
    {
        var wma = Lossy(AudioFormats.Wma, "wmav2", 44100, 192);

        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(wma, For("algoriddim-djay-pro-windows")).Outcome);

        var mac = ConversionRule.Decide(wma, For("algoriddim-djay-pro-mac"));
        Assert.Equal(AudioFormats.Mp3, mac.Format);
        Assert.Equal(192, mac.Bitrate);
    }

    [Fact]
    public void An_unknown_name_finds_nothing()
    {
        Assert.Null(DeviceProfiles.Find("a-toaster"));
        Assert.Null(DeviceProfiles.Find(null));
    }

    [Fact]
    public void The_profiles_list_sends_every_profile_in_one_stable_shape()
    {
        // as the server writes it: camelCase, and nulls left out unless a field says otherwise
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        options.Converters.Add(new JsonStringEnumConverter());

        var json = JsonSerializer.Serialize(DeviceProfiles.All.Select(DeviceProfileResponse.From), options);
        using var document = JsonDocument.Parse(json);
        var profiles = document.RootElement.EnumerateArray().ToList();

        Assert.Equal(DeviceProfiles.All.Count, profiles.Count);

        string[] profileKeys = ["name", "label", "brand", "model", "covers", "source", "plays", "maker", "kind", "sources", "losslessTarget", "lossyTarget", "maxChannels", "id3Version", "maxArtwork", "jpegArtworkOnly"];
        string[] formatKeys = ["format", "lossless", "sampleRates", "bitDepths", "minBitrate", "maxBitrate", "note"];
        string[] sourceKeys = ["url", "title", "checked"];

        foreach (var profile in profiles)
        {
            Assert.Equal(profileKeys.Order(), profile.EnumerateObject().Select(p => p.Name).Order());
            Assert.All(profile.GetProperty("plays").EnumerateArray(), f => Assert.Equal(formatKeys.Order(), f.EnumerateObject().Select(p => p.Name).Order()));
            Assert.All(profile.GetProperty("sources").EnumerateArray(), s => Assert.Equal(sourceKeys.Order(), s.EnumerateObject().Select(p => p.Name).Order()));
        }

        var cdj = profiles.Single(p => p.GetProperty("name").GetString() == "pioneer-cdj-3000");
        Assert.Equal("Pioneer DJ CDJ-3000", cdj.GetProperty("label").GetString());
        Assert.Equal("Pioneer DJ", cdj.GetProperty("brand").GetString());
        Assert.Equal("CDJ-3000", cdj.GetProperty("model").GetString());
        Assert.Equal("AlphaTheta", cdj.GetProperty("maker").GetString());
        Assert.Equal("hardware", cdj.GetProperty("kind").GetString());
        Assert.Equal("aiff", cdj.GetProperty("losslessTarget").GetString());
        Assert.Equal("mp3", cdj.GetProperty("lossyTarget").GetString());
        Assert.Equal(JsonValueKind.Null, cdj.GetProperty("maxArtwork").ValueKind);
        Assert.Equal("2026-12-05", cdj.GetProperty("sources")[0].GetProperty("checked").GetString());

        var flac = cdj.GetProperty("plays").EnumerateArray().Single(f => f.GetProperty("format").GetString() == "flac");
        Assert.True(flac.GetProperty("lossless").GetBoolean());
        Assert.Equal(new[] { 44100, 48000, 88200, 96000 }, flac.GetProperty("sampleRates").EnumerateArray().Select(r => r.GetInt32()));
        Assert.Equal(new[] { 16, 24 }, flac.GetProperty("bitDepths").EnumerateArray().Select(r => r.GetInt32()));
        Assert.Equal(JsonValueKind.Null, flac.GetProperty("maxBitrate").ValueKind);

        var mp3 = cdj.GetProperty("plays").EnumerateArray().Single(f => f.GetProperty("format").GetString() == "mp3");
        Assert.False(mp3.GetProperty("lossless").GetBoolean());
        Assert.Equal(JsonValueKind.Null, mp3.GetProperty("bitDepths").ValueKind);
        Assert.Equal(32, mp3.GetProperty("minBitrate").GetInt32());
        Assert.Equal(320, mp3.GetProperty("maxBitrate").GetInt32());

        var serato = profiles.Single(p => p.GetProperty("name").GetString() == "serato-dj-pro");
        Assert.Equal("software", serato.GetProperty("kind").GetString());
        var ogg = serato.GetProperty("plays").EnumerateArray().Single(f => f.GetProperty("format").GetString() == "ogg");
        Assert.Equal(JsonValueKind.Null, ogg.GetProperty("sampleRates").ValueKind);
    }

    private static ConversionTarget For(string name) => new() { Profile = DeviceProfiles.Find(name) ?? throw new ArgumentException(name) };

    private static SourceAudio Lossy(string format, string codec, int rate, int kbps)
        => new() { Format = format, Codec = codec, Lossless = false, SampleRate = rate, Channels = 2, Bitrate = kbps, Duration = 300 };

    private static SourceAudio Lossless(string format, string codec, int rate, int depth)
        => new() { Format = format, Codec = codec, Lossless = true, SampleRate = rate, BitDepth = depth, Channels = 2, Duration = 300 };
}
