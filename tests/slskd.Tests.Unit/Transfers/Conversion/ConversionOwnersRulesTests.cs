// <copyright file="ConversionOwnersRulesTests.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using slskd.Transfers.Conversion;
using Xunit;

/// <summary>
///     One configuration end to end on real files: <c>flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256</c>, as the
///     environment would give it. Each file is converted by the rule for its type, and each result read back with
///     ffprobe, not with anything of ours.
/// </summary>
public class ConversionOwnersRulesTests : ConversionTestBase
{
    private const string RulesLine = "flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256";

    private ConversionService Rules(string original = "keep")
        => Service(new() { Enabled = true, Original = original, Custom = new() { RulesLine = RulesLine } });

    [Fact]
    public async Task A_24_bit_96_kHz_flac_becomes_a_24_bit_96_kHz_aiff()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone("Album/01 Tone.flac", 96000, ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"]);
        var download = Finished(source);

        var status = await Rules().ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Downloads, "Album", "01 Tone.aiff"), status.Output);

        var (audio, format) = Probe(status.Output);
        Assert.Equal("aiff", format.GetProperty("format_name").GetString());
        Assert.Equal("pcm_s24be", audio.GetProperty("codec_name").GetString());
        Assert.Equal("96000", audio.GetProperty("sample_rate").GetString());
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task A_16_bit_wav_becomes_a_16_bit_aiff_never_a_24_bit_one()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Tone("02 Tone.wav", 44100, ["-c:a", "pcm_s16le"]));

        var status = await Rules().ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Downloads, "02 Tone.aiff"), status.Output);

        var (audio, format) = Probe(status.Output);
        Assert.Equal("aiff", format.GetProperty("format_name").GetString());
        Assert.Equal("pcm_s16be", audio.GetProperty("codec_name").GetString());
        Assert.Equal("44100", audio.GetProperty("sample_rate").GetString());
    }

    [Fact]
    public async Task An_m4a_of_aac_at_320_kbps_becomes_an_mp3_at_256_kbps()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone("04 Tone.m4a", 44100, ["-c:a", "aac", "-b:a", "320k"]);
        var download = Finished(source);

        // the rule's 256, or the source's own where its encoder fell short of 320: ffmpeg's AAC encoder measures
        // about 320 kbps on one build and under 256 on another, and a copy is never raised above its source
        var sourceKbps = int.Parse(Probe(source).Audio.GetProperty("bit_rate").GetString()) / 1000;
        int[] steps = [320, 256, 224, 192, 160, 128, 112, 96, 80, 64, 56, 48, 40, 32];
        var expected = steps.First(step => step <= Math.Min(256, sourceKbps)) * 1000;

        var status = await Rules().ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Downloads, "04 Tone.mp3"), status.Output);
        Assert.False(status.Copy.Lossless);

        var (audio, format) = Probe(status.Output);
        Assert.Equal("mp3", audio.GetProperty("codec_name").GetString());
        Assert.Equal("mp3", format.GetProperty("format_name").GetString());
        Assert.Equal(expected, int.Parse(audio.GetProperty("bit_rate").GetString()));
    }

    [Fact]
    public async Task An_m4a_of_aac_at_128_kbps_becomes_an_mp3_at_no_more_than_its_own_and_never_256()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Tone("05 Tone.m4a", 44100, ["-c:a", "aac", "-b:a", "128k"]));

        var status = await Rules().ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);

        // the encoder's 128k setting measures a little under it (about 124 kbps), and a copy is made at the highest
        // standard step at or below the source's own: 112
        var own = Probe(download.LocalFilename).Audio.GetProperty("bit_rate").GetString();
        var (audio, _) = Probe(status.Output);
        Assert.Equal("mp3", audio.GetProperty("codec_name").GetString());
        Assert.True(int.Parse(own) < 128000);
        Assert.Equal(112000, int.Parse(audio.GetProperty("bit_rate").GetString()));
        Assert.True(status.Copy.Bitrate <= status.Source.Bitrate);
    }

    [Fact]
    public async Task An_m4a_of_alac_is_in_no_rule_and_is_left_as_it_is()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone("06 Tone.m4a", 44100, ["-c:a", "alac"]);
        var before = File.ReadAllBytes(source);
        var download = Finished(source);

        var status = await Rules(original: "replace").ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Left, status.State);
        Assert.Null(status.Output);
        Assert.Null(status.Copy);
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
        Assert.Empty(Updated);
    }

    [Fact]
    public async Task An_mp3_is_in_no_rule_and_is_left_as_it_is()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone("07 Tone.mp3", 44100, ["-c:a", "libmp3lame", "-b:a", "192k"]);
        var before = File.ReadAllBytes(source);
        var download = Finished(source);

        var status = await Rules(original: "replace").ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Left, status.State);
        Assert.Null(status.Output);
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
        Assert.Empty(Updated);
    }

    [Fact]
    public async Task A_mixed_selection_is_converted_each_file_by_its_own_rule_through_the_queue()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var flac = Finished(Tone("a.flac", 96000, ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"]));
        var wav = Finished(Tone("b.wav", 44100, ["-c:a", "pcm_s16le"]));
        var aac320 = Finished(Tone("c.m4a", 44100, ["-c:a", "aac", "-b:a", "320k"]));
        var aac128 = Finished(Tone("d.m4a", 44100, ["-c:a", "aac", "-b:a", "128k"]));
        var alac = Finished(Tone("e.m4a", 44100, ["-c:a", "alac"]));
        var mp3 = Finished(Tone("f.mp3", 44100, ["-c:a", "libmp3lame", "-b:a", "192k"]));
        var all = new[] { flac, wav, aac320, aac128, alac, mp3 };
        var service = Rules();

        var previews = await service.PreviewAsync(all.Select(d => d.Id));

        Assert.Equal(
            new[] { "convert", "convert", "convert", "convert", "leave", "leave" },
            previews.Select(p => p.Outcome));
        Assert.Equal(
            new[] { "a.aiff", "b.aiff", "c.mp3", "d.mp3", null, null },
            previews.Select(p => p.CopyName));

        service.Enqueue(all.Select(d => d.Id));

        foreach (var download in all)
        {
            await Until(() => service.StatusOf(download.Id), Over);
        }

        Assert.Equal(
            new[] { ConversionStates.Done, ConversionStates.Done, ConversionStates.Done, ConversionStates.Done, ConversionStates.Left, ConversionStates.Left },
            all.Select(d => service.StatusOf(d.Id).State));

        // six originals, four copies
        Assert.Equal(10, Directory.GetFiles(Downloads).Length);
    }
}
