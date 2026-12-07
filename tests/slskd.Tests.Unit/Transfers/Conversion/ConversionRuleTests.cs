// <copyright file="ConversionRuleTests.cs" company="Robert S.">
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

public class ConversionRuleTests
{
    private static readonly ConversionTarget XdjRx2 = new() { Profile = DeviceProfiles.Find("pioneer-xdj-rx2") };
    private static readonly ConversionTarget Cdj3000 = new() { Profile = DeviceProfiles.Find("pioneer-cdj-3000") };
    private static readonly ConversionTarget Serato = new() { Profile = DeviceProfiles.Find("serato-dj-pro") };

    [Fact]
    public void A_24_bit_96_kHz_flac_becomes_a_24_bit_48_kHz_aiff_for_a_player_that_tops_out_at_48()
    {
        var plan = ConversionRule.Decide(Flac(96000, 24), XdjRx2);

        Assert.Equal(ConversionOutcomes.Convert, plan.Outcome);
        Assert.Equal(AudioFormats.Aiff, plan.Format);
        Assert.Equal(48000, plan.SampleRate);
        Assert.Equal(24, plan.BitDepth);
        Assert.Null(plan.Bitrate);
        Assert.Equal("Pioneer DJ XDJ-RX2 does not play FLAC", plan.Reason);
        Assert.Equal("AIFF, lossless, 24-bit, 48 kHz", plan.Copy.Description);
        Assert.True(plan.Copy.Lossless);
    }

    [Fact]
    public void An_88_2_kHz_source_comes_down_to_the_highest_rate_below_it_not_the_nearest()
    {
        var plan = ConversionRule.Decide(Flac(88200, 24), XdjRx2);

        Assert.Equal(48000, plan.SampleRate);
    }

    [Fact]
    public void An_mp3_the_player_plays_is_left_alone()
    {
        var plan = ConversionRule.Decide(Mp3(44100, 320), XdjRx2);

        Assert.Equal(ConversionOutcomes.Leave, plan.Outcome);
        Assert.Equal("Pioneer DJ XDJ-RX2 plays it as it is", plan.Reason);
        Assert.Null(plan.Copy);
    }

    [Fact]
    public void A_flac_the_cdj_3000_plays_is_left_alone_and_one_above_96_kHz_stays_flac()
    {
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Flac(96000, 24), Cdj3000).Outcome);

        var plan = ConversionRule.Decide(Flac(192000, 24), Cdj3000);

        // the format it plays is kept; only the rate it does not take is changed
        Assert.Equal(AudioFormats.Flac, plan.Format);
        Assert.Equal(96000, plan.SampleRate);
        Assert.Equal(24, plan.BitDepth);
    }

    [Fact]
    public void A_32_bit_float_wav_becomes_24_bit_for_a_player_that_lists_no_float()
    {
        var plan = ConversionRule.Decide(Source(AudioFormats.Wav, "pcm_f32le", 44100, depth: 32, floatingPoint: true), XdjRx2);

        Assert.Equal(AudioFormats.Wav, plan.Format);
        Assert.Equal(24, plan.BitDepth);
        Assert.Equal(44100, plan.SampleRate);
    }

    [Fact]
    public void Surround_comes_down_to_stereo()
    {
        var plan = ConversionRule.Decide(Flac(44100, 16) with { Channels = 6 }, XdjRx2);

        Assert.Equal(2, plan.Channels);
        Assert.Contains("-ac", ConversionRule.Arguments(plan, Flac(44100, 16) with { Channels = 6 }));
    }

    [Fact]
    public void Serato_reads_flac_at_any_rate_and_leaves_it_but_not_opus()
    {
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Flac(192000, 24), Serato).Outcome);

        var plan = ConversionRule.Decide(Lossy(AudioFormats.Opus, "opus", 48000, 160), Serato);

        Assert.Equal(AudioFormats.Mp3, plan.Format);
        Assert.Equal(160, plan.Bitrate);
        Assert.Equal(48000, plan.SampleRate);
        Assert.False(plan.Copy.Lossless);
        Assert.Equal("MP3, lossy, 160 kbps, 48 kHz", plan.Copy.Description);
    }

    // never upwards: rate, depth, lossless, bitrate

    [Fact]
    public void A_lossy_file_a_device_does_not_play_never_becomes_a_lossless_format()
    {
        // the XDJ-RX2 plays no Opus: it becomes an MP3, at no more than its own bitrate, and never an AIFF
        var plan = ConversionRule.Decide(Lossy(AudioFormats.Opus, "opus", 48000, 128), XdjRx2);

        Assert.Equal(AudioFormats.Mp3, plan.Format);
        Assert.Equal(128, plan.Bitrate);
        Assert.False(plan.Copy.Lossless);
    }

    [Fact]
    public void A_lossy_copy_is_never_at_a_higher_bitrate_than_its_lossy_source()
    {
        // 150 kbps Vorbis: the setting allows 320, the source has 150, so the copy is at the step below 150
        var plan = ConversionRule.Decide(Lossy(AudioFormats.Ogg, "vorbis", 44100, 150), XdjRx2);

        Assert.Equal(128, plan.Bitrate);
    }

    [Fact]
    public void A_lossy_file_whose_bitrate_cannot_be_read_is_refused_rather_than_guessed_at()
    {
        var plan = ConversionRule.Decide(Lossy(AudioFormats.Opus, "opus", 48000, null), XdjRx2);

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Equal("its bitrate cannot be read, so a lossy copy could not be held at or below it", plan.Reason);
    }

    [Fact]
    public void A_rate_the_device_takes_only_by_raising_it_is_refused_not_upsampled()
    {
        // a 22.05 kHz MP3: the XDJ-RX2 takes 32, 44.1 and 48 kHz only, every one above it
        var plan = ConversionRule.Decide(Mp3(22050, 64), XdjRx2);

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Contains("all above its own 22.05 kHz; a copy is never raised", plan.Reason);
        Assert.Null(plan.Copy);
    }

    [Fact]
    public void A_depth_the_device_takes_only_by_raising_it_is_refused()
    {
        // 8-bit PCM: the XDJ-RX2 takes 16 and 24 only
        var plan = ConversionRule.Decide(Source(AudioFormats.Wav, "pcm_u8", 44100, depth: 8), XdjRx2);

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Contains("above its own 8-bit; a copy is never raised", plan.Reason);
    }

    [Fact]
    public void A_custom_choice_of_a_lossless_format_for_a_lossy_source_is_refused()
    {
        var target = new ConversionTarget { Format = AudioFormats.Flac, From = [AudioFormats.Mp3] };

        var plan = ConversionRule.Decide(Mp3(44100, 320), target);

        Assert.Equal(ConversionOutcomes.Refuse, plan.Outcome);
        Assert.Equal("MP3 is lossy, and a FLAC made from it would pass for lossless", plan.Reason);
    }

    [Fact]
    public void A_custom_sample_rate_is_a_ceiling_a_source_above_comes_down_to_and_one_below_keeps_its_own()
    {
        var target = new ConversionTarget { Format = AudioFormats.Aiff, From = [AudioFormats.Flac], SampleRate = 48000 };

        // a mixed selection: each file at its own rate or the ceiling, whichever is lower, and never raised
        Assert.Equal(48000, ConversionRule.Decide(Flac(96000, 24), target).SampleRate);
        Assert.Equal(48000, ConversionRule.Decide(Flac(48000, 24), target).SampleRate);
        Assert.Equal(44100, ConversionRule.Decide(Flac(44100, 16), target).SampleRate);
        Assert.Equal(32000, ConversionRule.Decide(Flac(32000, 16), target).SampleRate);
    }

    [Fact]
    public void A_custom_bit_depth_is_a_ceiling_a_deeper_source_comes_down_to_and_a_shallower_keeps_its_own()
    {
        var target = new ConversionTarget { Format = AudioFormats.Aiff, From = [AudioFormats.Flac], BitDepth = 24 };

        Assert.Equal(16, ConversionRule.Decide(Flac(44100, 16), target).BitDepth);
        Assert.Equal(24, ConversionRule.Decide(Flac(44100, 24), target).BitDepth);

        var sixteen = new ConversionTarget { Format = AudioFormats.Wav, From = [AudioFormats.Aiff], BitDepth = 16 };
        Assert.Equal(16, ConversionRule.Decide(Source(AudioFormats.Aiff, "pcm_s32be", 44100, depth: 32), sixteen).BitDepth);
    }

    [Fact]
    public void A_ceiling_on_a_format_with_its_own_rates_takes_the_highest_of_them_under_both()
    {
        // MP3 has 32, 44.1 and 48 kHz: asked for 44.1, a 48 kHz file comes down to 44.1 and a 32 kHz one stays
        var target = new ConversionTarget { Format = AudioFormats.Mp3, From = [AudioFormats.Flac], SampleRate = 44100 };

        Assert.Equal(44100, ConversionRule.Decide(Flac(48000, 24), target).SampleRate);
        Assert.Equal(32000, ConversionRule.Decide(Flac(32000, 16), target).SampleRate);

        // and a file below every rate it has is refused, since meeting it would mean raising it
        var low = ConversionRule.Decide(Flac(22050, 16), target);
        Assert.Equal(ConversionOutcomes.Refuse, low.Outcome);
        Assert.Contains("all above its own 22.05 kHz; a copy is never raised", low.Reason);
    }

    [Fact]
    public void A_custom_rate_and_depth_at_or_below_the_source_are_met()
    {
        var target = new ConversionTarget { Format = AudioFormats.Aiff, From = [AudioFormats.Flac], SampleRate = 44100, BitDepth = 16 };

        var plan = ConversionRule.Decide(Flac(96000, 24), target);

        Assert.Equal(ConversionOutcomes.Convert, plan.Outcome);
        Assert.Equal(44100, plan.SampleRate);
        Assert.Equal(16, plan.BitDepth);
    }

    [Fact]
    public void A_custom_mp3_of_a_lossy_source_is_held_to_the_sources_bitrate_and_one_already_within_it_is_left()
    {
        var target = new ConversionTarget { Format = AudioFormats.Mp3, From = [AudioFormats.Aac, AudioFormats.Mp3], Bitrate = 320 };

        // a 192 kbps AAC never becomes a 320 kbps MP3
        Assert.Equal(192, ConversionRule.Decide(Lossy(AudioFormats.Aac, "aac", 44100, 192), target).Bitrate);

        // and a 192 kbps MP3 is not re-encoded at all: it is already an MP3 within what was asked
        var same = ConversionRule.Decide(Mp3(44100, 192), target);
        Assert.Equal(ConversionOutcomes.Leave, same.Outcome);
        Assert.Equal("it is already MP3, lossy, 192 kbps, 44.1 kHz", same.Reason);
    }

    [Fact]
    public void A_custom_flac_to_aiff_keeps_the_sources_rate_and_depth()
    {
        var plan = ConversionRule.Decide(Flac(96000, 24), new ConversionTarget());

        Assert.Equal(AudioFormats.Aiff, plan.Format);
        Assert.Equal(96000, plan.SampleRate);
        Assert.Equal(24, plan.BitDepth);
    }

    [Fact]
    public void A_custom_rule_leaves_formats_it_does_not_name_and_files_already_what_it_asks()
    {
        Assert.Equal("MP3 is not one of the formats conversion applies to", ConversionRule.Decide(Mp3(44100, 320), new ConversionTarget()).Reason);

        var aiff = new ConversionTarget { Format = AudioFormats.Aiff, From = [AudioFormats.Aiff] };
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Source(AudioFormats.Aiff, "pcm_s16be", 44100, depth: 16), aiff).Outcome);
    }

    [Fact]
    public void A_custom_mp3_of_a_96_kHz_flac_comes_down_to_48_kHz_mp3_takes()
    {
        var target = new ConversionTarget { Format = AudioFormats.Mp3, From = [AudioFormats.Flac], Bitrate = 320 };

        var plan = ConversionRule.Decide(Flac(96000, 24), target);

        Assert.Equal(48000, plan.SampleRate);
        Assert.Equal(320, plan.Bitrate);
        Assert.Null(plan.BitDepth);
        Assert.False(plan.Copy.Lossless);
    }

    [Fact]
    public void The_upscale_rule_holds_over_any_plan_however_it_was_made()
    {
        var lossy = Mp3(44100, 192);
        var flac = Flac(44100, 16);

        Assert.Contains("would pass for lossless", ConversionRule.Upscale(new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Wav, SampleRate = 44100, BitDepth = 16 }, lossy));
        Assert.Contains("raised from 44.1 kHz to 48 kHz", ConversionRule.Upscale(new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Aiff, SampleRate = 48000, BitDepth = 16 }, flac));
        Assert.Contains("raised from 16-bit to 24-bit", ConversionRule.Upscale(new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Aiff, SampleRate = 44100, BitDepth = 24 }, flac));
        Assert.Contains("a 320 kbps copy of a 192 kbps file", ConversionRule.Upscale(new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Mp3, SampleRate = 44100, Bitrate = 320 }, lossy));
        Assert.Null(ConversionRule.Upscale(new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Mp3, SampleRate = 44100, Bitrate = 128 }, lossy));
    }

    [Fact]
    public void A_source_too_odd_to_read_is_left()
    {
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(null, XdjRx2).Outcome);
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Source(null, "dts", 48000, depth: null) with { Lossless = false }, XdjRx2).Outcome);
    }

    [Fact]
    public void The_aiff_arguments_carry_tags_as_id3v2_3_and_the_cover_scaled_to_the_devices_limit()
    {
        var source = Flac(96000, 24) with { Artwork = new Artwork(1, "png", 1200, 1200) };
        var plan = ConversionRule.Decide(source, XdjRx2);
        var arguments = string.Join(' ', ConversionRule.Arguments(plan, source));

        Assert.Contains("-map 0:a:0 -map 0:1 -map_metadata 0", arguments);
        Assert.Contains("-c:a pcm_s24be", arguments);
        Assert.Contains("-ar 48000", arguments);

        // a PNG for a player that shows JPEG only, and larger than it shows: made again as a JPEG, scaled to 800
        Assert.Contains("-c:v mjpeg", arguments);
        Assert.Contains("scale='min(800,iw)':'min(800,ih)'", arguments);
        Assert.EndsWith("-write_id3v2 1 -id3v2_version 3 -f aiff", arguments);
    }

    [Fact]
    public void A_cover_the_device_shows_as_it_is_is_copied_and_a_wav_gets_none()
    {
        var source = Flac(96000, 24) with { Artwork = new Artwork(1, "mjpeg", 500, 500) };

        var aiff = string.Join(' ', ConversionRule.Arguments(ConversionRule.Decide(source, XdjRx2), source));
        Assert.Contains("-c:v copy", aiff);

        var wav = new ConversionTarget { Format = AudioFormats.Wav, From = [AudioFormats.Flac] };
        var arguments = string.Join(' ', ConversionRule.Arguments(ConversionRule.Decide(source, wav), source));
        Assert.DoesNotContain("-map 0:1", arguments);
        Assert.EndsWith("-f wav", arguments);
    }

    [Fact]
    public void Tags_left_behind_when_asked()
    {
        var target = new ConversionTarget { Tags = false, Artwork = false };
        var plan = ConversionRule.Decide(Flac(44100, 16), target);

        Assert.Contains("-map_metadata -1", string.Join(' ', ConversionRule.Arguments(plan, Flac(44100, 16))));
    }

    [Fact]
    public void Each_format_is_written_with_its_own_encoder_and_muxer()
    {
        // from 96 kHz to 48 kHz, so that even a FLAC of a FLAC has something to do
        string Args(string format, int? depth = null)
        {
            var plan = ConversionRule.Decide(Flac(96000, 24), new ConversionTarget { Format = format, BitDepth = depth, SampleRate = 48000 });
            return string.Join(' ', ConversionRule.Arguments(plan, Flac(96000, 24)));
        }

        Assert.Contains("-c:a pcm_s16le", Args(AudioFormats.Wav, 16));
        Assert.Contains("-c:a flac -sample_fmt s32 -bits_per_raw_sample 24", Args(AudioFormats.Flac));
        Assert.Contains("-c:a alac -sample_fmt s32p", Args(AudioFormats.Alac));
        Assert.EndsWith("-f ipod", Args(AudioFormats.Alac));
        Assert.Contains("-c:a libmp3lame -b:a 320k", Args(AudioFormats.Mp3));
        Assert.Contains("-id3v2_version 3 -write_id3v1 0 -f mp3", Args(AudioFormats.Mp3));
        Assert.Contains("-c:a aac -b:a 320k", Args(AudioFormats.Aac));
    }

    [Fact]
    public void A_copy_that_is_not_what_was_planned_is_refused()
    {
        var source = Flac(96000, 24) with { Duration = 300 };
        var plan = ConversionRule.Decide(source, XdjRx2);
        var good = Source(AudioFormats.Aiff, "pcm_s24be", 48000, depth: 24) with { Duration = 300.02 };

        Assert.Null(ConversionRule.Refusal(plan, source, good));
        Assert.Equal("the copy cannot be read", ConversionRule.Refusal(plan, source, null));
        Assert.Equal("the copy is at 44100 Hz, not 48000 Hz", ConversionRule.Refusal(plan, source, good with { SampleRate = 44100 }));
        Assert.Equal("the copy is 16-bit, not 24-bit", ConversionRule.Refusal(plan, source, good with { BitDepth = 16 }));
        Assert.Equal("the copy carries no duration -- it did not finish", ConversionRule.Refusal(plan, source, good with { Duration = null }));
        Assert.Equal("the copy is 150.0s long, its source 300.0s", ConversionRule.Refusal(plan, source, good with { Duration = 150 }));
        Assert.Equal("the copy is flac, not aiff", ConversionRule.Refusal(plan, source, good with { Format = AudioFormats.Flac }));
    }

    [Fact]
    public void A_copy_raised_above_its_source_is_refused_even_if_a_plan_asked_for_it()
    {
        // a plan that should never exist, held to the file the encoder actually wrote
        var source = Flac(44100, 16) with { Duration = 300 };
        var forged = new ConversionPlan { Outcome = ConversionOutcomes.Convert, Format = AudioFormats.Aiff, SampleRate = 48000, BitDepth = 24 };
        var copy = Source(AudioFormats.Aiff, "pcm_s24be", 48000, depth: 24) with { Duration = 300 };

        Assert.Equal("the copy is at 48000 Hz, above its source's 44100 Hz", ConversionRule.Refusal(forged, source, copy));
        Assert.Equal(
            "the copy is 24-bit, above its source's 16-bit",
            ConversionRule.Refusal(forged with { SampleRate = 44100 }, source, copy with { SampleRate = 44100 }));
    }

    [Fact]
    public void Highest_at_most_never_goes_up()
    {
        Assert.Equal(48000, ConversionRule.HighestAtMost(96000, [44100, 48000]));
        Assert.Equal(44100, ConversionRule.HighestAtMost(44100, [44100, 48000]));
        Assert.Null(ConversionRule.HighestAtMost(22050, [44100, 48000]));
    }

    [Fact]
    public void A_summary_always_says_lossless_or_lossy()
    {
        Assert.Equal("FLAC, lossless, 24-bit, 96 kHz", AudioSummary.Of(Flac(96000, 24)).Description);
        Assert.Equal("MP3, lossy, 320 kbps, 44.1 kHz", AudioSummary.Of(Mp3(44100, 320)).Description);
        Assert.Equal("WAV, lossless, 32-bit float, 44.1 kHz", AudioSummary.Of(Source(AudioFormats.Wav, "pcm_f32le", 44100, depth: 32, floatingPoint: true)).Description);
        Assert.False(AudioSummary.Of(Mp3(44100, 320)).Lossless);
    }

    [Fact]
    public void No_profiles_plan_ever_raises_anything_over_a_spread_of_sources()
    {
        var sources = new[]
        {
            Flac(44100, 16), Flac(48000, 24), Flac(96000, 24), Flac(192000, 24), Flac(22050, 16),
            Source(AudioFormats.Wav, "pcm_f32le", 96000, depth: 32, floatingPoint: true),
            Mp3(44100, 128), Mp3(48000, 320), Mp3(22050, 64),
            Lossy(AudioFormats.Opus, "opus", 48000, 96), Lossy(AudioFormats.Aac, "aac", 96000, 256), Lossy(AudioFormats.Wma, "wmav2", 44100, 192),
            Source(AudioFormats.Ape, "ape", 44100, depth: 16), Source(AudioFormats.Alac, "alac", 88200, depth: 24),
        };

        foreach (var profile in DeviceProfiles.All)
        {
            foreach (var source in sources)
            {
                var plan = ConversionRule.Decide(source, new ConversionTarget { Profile = profile });

                if (!plan.Convert)
                {
                    continue;
                }

                Assert.True(plan.SampleRate <= source.SampleRate, $"{profile.Name}: {AudioSummary.Of(source).Description} raised to {plan.SampleRate}");
                Assert.False(!source.Lossless && plan.Copy.Lossless, $"{profile.Name}: lossy {source.Format} made lossless");
                Assert.True(source.Lossless || plan.Bitrate <= source.Bitrate, $"{profile.Name}: bitrate raised");
                Assert.True(plan.BitDepth is null || plan.BitDepth <= (source.BitDepth ?? 0), $"{profile.Name}: depth raised");
            }
        }
    }

    [Fact]
    public void A_summary_carries_what_a_size_is_estimated_from()
    {
        var source = Flac(96000, 24) with { Size = 115_000_000, Artwork = new Artwork(1, "mjpeg", 600, 600) };
        var plan = ConversionRule.Decide(source, XdjRx2);

        var before = AudioSummary.Of(source);
        var after = plan.CopyOf(source);

        // the source: its own size, length, channels, and that it has a cover
        Assert.Equal(115_000_000, before.Size);
        Assert.Equal(300, before.Duration);
        Assert.Equal(2, before.Channels);
        Assert.True(before.Artwork);

        // the copy planned: no size yet, the source's length, its own channels, and the cover an AIFF carries
        Assert.Null(after.Size);
        Assert.Equal(300, after.Duration);
        Assert.Equal(2, after.Channels);
        Assert.True(after.Artwork);
        Assert.Equal(plan.Copy.Description, after.Description);

        // a WAV holds no cover, and a source without one carries none
        var wav = ConversionRule.Decide(source, new ConversionTarget { Format = AudioFormats.Wav });
        Assert.False(wav.CopyOf(source).Artwork);
        Assert.False(plan.CopyOf(source with { Artwork = null }).Artwork);

        // a file left as it is has no copy
        Assert.Null(ConversionRule.Decide(Mp3(44100, 320), XdjRx2).CopyOf(Mp3(44100, 320)));
    }

    private static SourceAudio Flac(int rate, int depth) => Source(AudioFormats.Flac, "flac", rate, depth);

    private static SourceAudio Mp3(int rate, int? kbps) => Lossy(AudioFormats.Mp3, "mp3", rate, kbps);

    private static SourceAudio Lossy(string format, string codec, int rate, int? kbps)
        => new() { Format = format, Codec = codec, Lossless = false, SampleRate = rate, Channels = 2, Bitrate = kbps, Duration = 300 };

    private static SourceAudio Source(string format, string codec, int rate, int? depth, bool floatingPoint = false)
        => new() { Format = format, Codec = codec, Lossless = true, SampleRate = rate, BitDepth = depth, FloatingPoint = floatingPoint, Channels = 2, Duration = 300 };
}
