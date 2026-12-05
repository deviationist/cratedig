// <copyright file="SourceAudioTests.cs" company="Robert S.">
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

using slskd.Transfers.Conversion;
using Xunit;

public class SourceAudioTests
{
    [Fact]
    public void A_24_bit_flac_with_a_cover_reads_as_lossless_24_bit_with_its_cover()
    {
        // as ffprobe 9.1 wrote it for a generated tone
        var audio = SourceAudio.Parse("""
            {"streams":[
              {"index":0,"codec_name":"flac","codec_type":"audio","sample_fmt":"s32","sample_rate":"96000","channels":2,"bits_per_sample":0,"bits_per_raw_sample":"24","disposition":{"attached_pic":0}},
              {"index":1,"codec_name":"mjpeg","codec_type":"video","width":1200,"height":1200,"bits_per_raw_sample":"8","disposition":{"attached_pic":1}}],
             "format":{"format_name":"flac","duration":"5.000000","bit_rate":"1800000"}}
            """);

        Assert.Equal(AudioFormats.Flac, audio.Format);
        Assert.True(audio.Lossless);
        Assert.Equal(96000, audio.SampleRate);
        Assert.Equal(24, audio.BitDepth);
        Assert.False(audio.FloatingPoint);
        Assert.Equal(2, audio.Channels);
        Assert.Null(audio.Bitrate);
        Assert.Equal(5.0, audio.Duration);
        Assert.Equal(new Artwork(1, "mjpeg", 1200, 1200), audio.Artwork);
    }

    [Fact]
    public void The_container_its_bitrate_and_the_files_size_are_read_for_the_record_even_with_a_cover()
    {
        var audio = SourceAudio.Parse("""
            {"streams":[
              {"index":0,"codec_name":"flac","codec_type":"audio","sample_rate":"96000","channels":2,"bits_per_raw_sample":"24","disposition":{"attached_pic":0}},
              {"index":1,"codec_name":"mjpeg","codec_type":"video","width":1200,"height":1200,"disposition":{"attached_pic":1}}],
             "format":{"format_name":"flac","duration":"5.000000","bit_rate":"1800000","size":"1125000"}}
            """);

        Assert.Equal("flac", audio.Container);
        Assert.Equal(1125000, audio.Size);
        Assert.Equal(1800, audio.ContainerBitrate);

        // the ceiling a decision uses still leaves the cover's bytes out
        Assert.Null(audio.Bitrate);
    }

    [Fact]
    public void Pcm_in_aiff_and_float_in_wav_read_their_sample_size()
    {
        var aiff = SourceAudio.Parse("""
            {"streams":[{"index":0,"codec_name":"pcm_s24be","codec_type":"audio","sample_fmt":"s32","sample_rate":"48000","channels":2,"bits_per_sample":24}],
             "format":{"format_name":"aiff","duration":"5.0"}}
            """);
        var wav = SourceAudio.Parse("""
            {"streams":[{"index":0,"codec_name":"pcm_f32le","codec_type":"audio","sample_fmt":"flt","sample_rate":"44100","channels":2,"bits_per_sample":32,"bits_per_raw_sample":"N/A"}],
             "format":{"format_name":"wav","duration":"3.0"}}
            """);

        Assert.Equal(AudioFormats.Aiff, aiff.Format);
        Assert.Equal(24, aiff.BitDepth);
        Assert.Equal(AudioFormats.Wav, wav.Format);
        Assert.Equal(32, wav.BitDepth);
        Assert.True(wav.FloatingPoint);
    }

    [Fact]
    public void An_mp3_reads_as_lossy_with_its_bitrate_and_no_depth()
    {
        var audio = SourceAudio.Parse("""
            {"streams":[{"index":0,"codec_name":"mp3","codec_type":"audio","sample_fmt":"fltp","sample_rate":"44100","channels":2,"bit_rate":"320000"}],
             "format":{"format_name":"mp3","duration":"200.1","bit_rate":"321000"}}
            """);

        Assert.Equal(AudioFormats.Mp3, audio.Format);
        Assert.False(audio.Lossless);
        Assert.Null(audio.BitDepth);
        Assert.Equal(320, audio.Bitrate);
    }

    [Fact]
    public void An_m4a_is_alac_or_aac_by_what_is_inside_it()
    {
        static string M4a(string codec) => $$$"""
            {"streams":[{"index":0,"codec_name":"{{{codec}}}","codec_type":"audio","sample_rate":"44100","channels":2,"bits_per_raw_sample":"16","bit_rate":"256000"}],
             "format":{"format_name":"mov,mp4,m4a,3gp,3g2,mj2","duration":"10"}}
            """;

        Assert.Equal(AudioFormats.Alac, SourceAudio.Parse(M4a("alac")).Format);
        Assert.True(SourceAudio.Parse(M4a("alac")).Lossless);
        Assert.Equal(AudioFormats.Aac, SourceAudio.Parse(M4a("aac")).Format);
        Assert.False(SourceAudio.Parse(M4a("aac")).Lossless);
    }

    [Fact]
    public void An_opus_without_a_stream_bitrate_takes_the_containers_unless_a_cover_would_inflate_it()
    {
        const string bare = """
            {"streams":[{"index":0,"codec_name":"opus","codec_type":"audio","sample_rate":"48000","channels":2}],
             "format":{"format_name":"ogg","duration":"10","bit_rate":"128500"}}
            """;
        const string covered = """
            {"streams":[{"index":0,"codec_name":"opus","codec_type":"audio","sample_rate":"48000","channels":2},
                        {"index":1,"codec_name":"mjpeg","codec_type":"video","width":500,"height":500,"disposition":{"attached_pic":1}}],
             "format":{"format_name":"ogg","duration":"10","bit_rate":"428500"}}
            """;

        Assert.Equal(AudioFormats.Opus, SourceAudio.Parse(bare).Format);
        Assert.Equal(128, SourceAudio.Parse(bare).Bitrate);
        Assert.Null(SourceAudio.Parse(covered).Bitrate);
    }

    [Fact]
    public void A_pairing_that_fits_no_format_has_none_and_nonsense_reads_as_nothing()
    {
        var mp3InWav = SourceAudio.Parse("""
            {"streams":[{"index":0,"codec_name":"mp3","codec_type":"audio","sample_rate":"44100","channels":2}],"format":{"format_name":"wav"}}
            """);

        Assert.Null(mp3InWav.Format);
        Assert.Null(SourceAudio.Parse("not json"));
        Assert.Null(SourceAudio.Parse("{}"));
        Assert.Null(SourceAudio.Parse("""{"streams":[{"codec_type":"video"}]}"""));
        Assert.Null(SourceAudio.Parse(string.Empty));
    }
}
