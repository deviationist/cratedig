// <copyright file="ConversionTargetRequestTests.cs" company="Robert S.">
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

using System.Linq;
using slskd.Transfers.Conversion;
using Xunit;
using static slskd.Options.TransfersOptions;

/// <summary>
///     A target asked for with one request: checked as the options are, and held to the same never-upwards rule.
/// </summary>
public class ConversionTargetRequestTests
{
    private static readonly ConversionOptions Configured = new() { Enabled = true, Target = "pioneer-xdj-rx2", Bitrate = 256, Tags = false };

    [Fact]
    public void No_target_asked_for_is_the_configured_one()
    {
        var target = ConversionTarget.FromRequest(null, Configured, out var problem);

        Assert.Null(problem);
        Assert.Equal("pioneer-xdj-rx2", target.Profile.Name);
        Assert.Equal(256, target.Bitrate);
    }

    [Fact]
    public void A_profile_by_name_is_that_profile_with_the_configured_tags_and_bitrate()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Profile = "Serato-DJ-Pro" }, Configured, out var problem);

        Assert.Null(problem);
        Assert.Equal("serato-dj-pro", target.Profile.Name);
        Assert.Equal(256, target.Bitrate);
        Assert.False(target.Tags);
        Assert.Equal("for Serato DJ Pro", target.Describe());
    }

    [Fact]
    public void An_exact_format_applies_to_every_file_sent_with_it()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "WAV", SampleRate = 44100, BitDepth = 16, Bitrate = 192 }, Configured, out var problem);

        Assert.Null(problem);
        Assert.Null(target.Profile);
        Assert.Equal(AudioFormats.Wav, target.Format);
        Assert.Equal(AudioFormats.Readable, target.From);
        Assert.Equal(44100, target.SampleRate);
        Assert.Equal(16, target.BitDepth);
        Assert.Equal(192, target.Bitrate);
        Assert.Equal("to WAV", target.Describe());
    }

    [Theory]
    [InlineData("pioneer-xdj-rx2", "aiff", null, null, null, "Name either a device profile or a format in the target, not both and not neither")]
    [InlineData(null, null, null, null, null, "Name either a device profile or a format in the target, not both and not neither")]
    [InlineData(null, "opus", null, null, null, "The target's format must be one of aiff, wav, flac, alac, mp3, aac")]
    [InlineData(null, "mp3", 96000, null, null, "The target's sample rate must be one of 32000, 44100, 48000 for mp3, or unset")]
    [InlineData(null, "aiff", 22050, null, null, "The target's sample rate must be one of 32000, 44100, 48000, 88200, 96000, 176400, 192000 for aiff, or unset")]
    [InlineData(null, "mp3", null, 24, null, "The target's bit depth does not apply to mp3, which is written at a bitrate; leave it unset")]
    [InlineData(null, "flac", null, 32, null, "The target's bit depth must be one of 16, 24 for flac, or unset")]
    [InlineData(null, "mp3", null, null, 512, "The target's bitrate must be from 96 to 320 kbps")]
    [InlineData("pioneer-cdj-3000", null, null, null, 64, "The target's bitrate must be from 96 to 320 kbps")]
    public void A_target_that_cannot_be_met_is_refused_with_its_reason(string profile, string format, int? rate, int? depth, int? bitrate, string expected)
    {
        var request = new ConversionTargetRequest { Profile = profile, Format = format, SampleRate = rate, BitDepth = depth, Bitrate = bitrate };

        var target = ConversionTarget.FromRequest(request, Configured, out var problem);

        Assert.Null(target);
        Assert.Equal(expected, problem);
    }

    [Fact]
    public void An_unknown_profile_is_refused_naming_every_profile_there_is()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Profile = "a-toaster" }, Configured, out var problem);

        Assert.Null(target);
        Assert.Equal($"There is no device profile 'a-toaster'; the profiles are {string.Join(", ", DeviceProfiles.All.Select(p => p.Name))}", problem);
        Assert.Contains("pioneer-xdj-rx2", problem);
    }

    // never upwards, whoever chose the target

    [Fact]
    public void A_requested_rate_is_a_ceiling_and_a_file_below_it_keeps_its_own_rate()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "aiff", SampleRate = 96000 }, Configured, out _);

        var low = ConversionRule.Decide(Flac(44100, 16), target);

        // not raised to 96 kHz, and not refused either: it keeps the rate it has
        Assert.Equal(ConversionOutcomes.Convert, low.Outcome);
        Assert.Equal(44100, low.SampleRate);
        Assert.Equal("AIFF, lossless, 16-bit, 44.1 kHz", low.Copy.Description);

        // and a file above it comes down to it
        Assert.Equal(96000, ConversionRule.Decide(Flac(192000, 24), target).SampleRate);
    }

    [Fact]
    public void A_requested_depth_is_a_ceiling_and_a_file_already_within_it_is_left()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "flac", BitDepth = 24 }, Configured, out _);

        // a 16-bit FLAC asked for FLAC at up to 24-bit is already that: left, not raised and not made again
        var plan = ConversionRule.Decide(Flac(44100, 16), target);

        Assert.Equal(ConversionOutcomes.Leave, plan.Outcome);
        Assert.Equal("it is already FLAC, lossless, 16-bit, 44.1 kHz", plan.Reason);
    }

    [Fact]
    public void A_requested_lossless_format_for_a_lossy_file_is_refused()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "alac" }, Configured, out _);

        var plan = ConversionRule.Decide(Lossy(AudioFormats.Aac, "aac", 256), target);

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Equal("AAC is lossy, and an ALAC made from it would pass for lossless", plan.Reason);
    }

    [Fact]
    public void A_requested_bitrate_above_a_lossy_sources_own_is_held_to_the_sources()
    {
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "mp3", Bitrate = 320 }, Configured, out _);

        // a 128 kbps AAC never becomes a 320 kbps MP3
        Assert.Equal(128, ConversionRule.Decide(Lossy(AudioFormats.Aac, "aac", 128), target).Bitrate);

        // and a 128 kbps MP3 asked to be an MP3 again is left as it is, not re-encoded
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 128), target).Outcome);
    }

    private static SourceAudio Flac(int rate, int depth)
        => new() { Format = AudioFormats.Flac, Codec = "flac", Lossless = true, SampleRate = rate, BitDepth = depth, Channels = 2, Duration = 300 };

    private static SourceAudio Lossy(string format, string codec, int kbps)
        => new() { Format = format, Codec = codec, Lossless = false, SampleRate = 44100, Channels = 2, Bitrate = kbps, Duration = 300 };
}
