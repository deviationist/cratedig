// <copyright file="BpmTagsTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Player;

using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using slskd.Player;
using Xunit;

/// <summary>
///     Reading a file's BPM tag and writing a measured one, on real small files of each format the tempo is written to:
///     WAV and AIFF made here byte by byte, the rest made with ffmpeg where this machine has it. A generated tone, never
///     anyone's music, in the test's own folder.
/// </summary>
public sealed class BpmTagsTests : IDisposable
{
    public BpmTagsTests()
    {
        Temp = Path.Combine(Path.GetTempPath(), $"slskd.bpm.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Temp);
    }

    private string Temp { get; }

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    [Theory]
    [InlineData(".wav")]
    [InlineData(".aiff")]
    [InlineData(".aif")]
    public void A_file_with_no_tag_reads_as_none_and_takes_the_bpm_and_the_marker(string extension)
    {
        var file = AudioFiles.Make(Temp, "tone" + extension);

        Assert.True(BpmTags.TryRead(file, out var before));
        Assert.Equal(FileBpm.None, before);

        BpmTags.Write(file, 128, 127.98);

        Assert.True(BpmTags.TryRead(file, out var after));
        Assert.Equal(128, after.Bpm);
        Assert.True(after.Present);
        Assert.Equal(127.98, after.Marker);
        Assert.True(after.Measured);

        // the field and the marker under the names other tools read: ID3 TBPM and TXXX:BPM_MEASURED
        using var tagged = TagLib.File.Create(file);
        var id3 = (TagLib.Id3v2.Tag)tagged.GetTag(TagLib.TagTypes.Id3v2);
        Assert.Equal("128", TagLib.Id3v2.TextInformationFrame.Get(id3, "TBPM", false).Text.Single());
        Assert.Equal("127.98", TagLib.Id3v2.UserTextInformationFrame.Get(id3, "BPM_MEASURED", false).Text.Single());
        Assert.Equal(3, id3.Version);

        // and the container's own size covers the tag, so readers other than TagLib find it inside the file
        var bytes = File.ReadAllBytes(file);
        var size = extension == ".wav"
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4))
            : BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4));
        Assert.Equal(bytes.Length - 8, (int)size);
    }

    [Theory]
    [InlineData(".mp3", "id3")]
    [InlineData(".flac", "xiph")]
    [InlineData(".ogg", "xiph")]
    [InlineData(".opus", "xiph")]
    [InlineData(".m4a", "mp4")]
    [InlineData(".wav", "id3")]
    [InlineData(".aiff", "id3")]
    public void Each_format_written_to_takes_its_own_bpm_field_and_marker(string extension, string kind)
    {
        if (!AudioFiles.Has("ffmpeg"))
        {
            return;
        }

        var file = AudioFiles.Encode(Temp, "tone" + extension);

        Assert.True(BpmTags.TryRead(file, out var before));
        Assert.False(before.Present);
        Assert.True(BpmTags.CanWrite(file));

        BpmTags.Write(file, 174, 174.02);

        Assert.True(BpmTags.TryRead(file, out var after));
        Assert.Equal(new FileBpm(174, true, 174.02), after);

        using var tagged = TagLib.File.Create(file);

        switch (kind)
        {
            case "xiph":
                var xiph = (TagLib.Ogg.XiphComment)tagged.GetTag(TagLib.TagTypes.Xiph);
                Assert.Equal("174", xiph.GetFirstField("BPM"));
                Assert.Equal("174.02", xiph.GetFirstField("BPM_MEASURED"));
                break;
            case "mp4":
                var apple = (TagLib.Mpeg4.AppleTag)tagged.GetTag(TagLib.TagTypes.Apple);
                Assert.Equal(174u, apple.BeatsPerMinute);
                Assert.Equal("174.02", apple.GetDashBox("com.apple.iTunes", "BPM_MEASURED"));
                break;
            default:
                var id3 = (TagLib.Id3v2.Tag)tagged.GetTag(TagLib.TagTypes.Id3v2);
                Assert.Equal("174", TagLib.Id3v2.TextInformationFrame.Get(id3, "TBPM", false).Text.Single());
                break;
        }

        // and ffmpeg, which is what a library reading the tag would be closer to, sees the BPM too
        Assert.Contains("174", AudioFiles.Run("ffprobe", "-v", "error", "-show_entries", "format_tags:stream_tags", "-of", "json", file));
    }

    [Fact]
    public void The_container_is_made_to_cover_its_chunks_and_nothing_after_them()
    {
        // a chunk added after the others with the RIFF size left as it was, then bytes that are no chunk at all
        var file = AudioFiles.Make(Temp, "fit.wav");
        var before = File.ReadAllBytes(file);
        var chunk = new byte[] { (byte)'i', (byte)'d', (byte)'3', (byte)' ', 3, 0, 0, 0, 1, 2, 3, 0 };
        File.WriteAllBytes(file, [.. before, .. chunk, 0, 0xFF, 0x10]);

        BpmTags.FitContainer(file);

        var after = File.ReadAllBytes(file);
        Assert.Equal(before.Length + chunk.Length - 8, (int)BinaryPrimitives.ReadUInt32LittleEndian(after.AsSpan(4)));
        Assert.Equal(before.Length + chunk.Length + 3, after.Length);

        // and a file that is neither is not touched
        var text = Path.Combine(Temp, "notes.txt");
        File.WriteAllText(text, "RIFF is not here");
        BpmTags.FitContainer(text);
        Assert.Equal("RIFF is not here", File.ReadAllText(text));
    }

    [Fact]
    public void A_tag_another_tool_wrote_is_read_with_its_decimals_and_is_not_a_measurement()
    {
        var file = AudioFiles.Make(Temp, "tagged.wav");
        AudioFiles.SetId3Bpm(file, "124.5");

        Assert.True(BpmTags.TryRead(file, out var bpm));
        Assert.Equal(new FileBpm(124.5, true, null), bpm);
        Assert.False(bpm.Measured);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("fast")]
    [InlineData("12000")]
    public void A_bpm_field_that_holds_no_tempo_is_still_a_field(string text)
    {
        // never shown as a tempo, and never written over: another tool put it there
        var file = AudioFiles.Make(Temp, "odd.wav");
        AudioFiles.SetId3Bpm(file, text);

        Assert.True(BpmTags.TryRead(file, out var bpm));
        Assert.Null(bpm.Bpm);
        Assert.True(bpm.Present);
    }

    [Fact]
    public void A_vorbis_comment_bpm_is_read_from_BPM_or_TEMPO_and_a_comma_is_a_decimal_point()
    {
        if (!AudioFiles.Has("ffmpeg"))
        {
            return;
        }

        var bpm = AudioFiles.Encode(Temp, "bpm.flac");
        var tempo = AudioFiles.Encode(Temp, "tempo.flac");

        Edit(bpm, f => ((TagLib.Ogg.XiphComment)f.GetTag(TagLib.TagTypes.Xiph, true)).SetField("BPM", "127,5"));
        Edit(tempo, f => ((TagLib.Ogg.XiphComment)f.GetTag(TagLib.TagTypes.Xiph, true)).SetField("TEMPO", "96"));

        Assert.True(BpmTags.TryRead(bpm, out var first));
        Assert.True(BpmTags.TryRead(tempo, out var second));
        Assert.Equal(127.5, first.Bpm);
        Assert.Equal(96, second.Bpm);
    }

    [Fact]
    public void A_marker_that_no_longer_agrees_with_the_tag_makes_it_a_tag_again()
    {
        // another tool wrote 130 over the measured 128 and left the marker: the tag is that tool's now
        var file = AudioFiles.Make(Temp, "retagged.wav");
        BpmTags.Write(file, 128, 127.98);
        AudioFiles.SetId3Bpm(file, "130");

        Assert.True(BpmTags.TryRead(file, out var bpm));
        Assert.Equal(130, bpm.Bpm);
        Assert.Equal(127.98, bpm.Marker);
        Assert.False(bpm.Measured);
    }

    [Fact]
    public void Not_audio_and_gone_are_answers_with_no_tag()
    {
        var text = Path.Combine(Temp, "notes.txt");
        File.WriteAllText(text, "not audio");

        Assert.True(BpmTags.TryRead(text, out var none));
        Assert.Equal(FileBpm.None, none);
        Assert.True(BpmTags.TryRead(Path.Combine(Temp, "gone.mp3"), out var gone));
        Assert.Equal(FileBpm.None, gone);
    }

    [Theory]
    [InlineData(127.98, 128, "127.98")]
    [InlineData(127.5, 128, "127.5")]
    [InlineData(127.49, 127, "127.49")]
    [InlineData(86, 86, "86")]
    [InlineData(174.004, 174, "174")]
    public void Whole_beats_round_to_the_nearest_and_the_marker_keeps_two_decimals(double measured, int whole, string marker)
    {
        Assert.Equal(whole, BpmTags.WholeBeats(measured));
        Assert.Equal(marker, BpmTags.MarkerText(measured));
    }

    [Theory]
    [InlineData("a.mp3", true)]
    [InlineData("a.FLAC", true)]
    [InlineData("a.m4a", true)]
    [InlineData("a.opus", true)]
    [InlineData("a.wma", false)]
    [InlineData("a.ape", false)]
    [InlineData("a.aac", false)]
    [InlineData("a.dsf", false)]
    public void Only_the_formats_with_a_named_field_and_marker_are_written(string name, bool writable)
    {
        Assert.Equal(writable, BpmTags.CanWrite(name));

        if (!writable)
        {
            Assert.Throws<NotSupportedException>(() => BpmTags.Write(Path.Combine(Temp, name), 128, 128));
        }
    }

    [Fact]
    public void The_tag_is_shown_where_there_is_one_and_the_measured_tempo_only_where_there_is_none()
    {
        var tag = new FileBpm(124, true, null);
        var ours = new FileBpm(128, true, 127.98);
        var unusable = new FileBpm(null, true, null);

        Assert.Equal("tag", FileBpm.Shown(tag, 98.4));
        Assert.Equal("tag", FileBpm.Shown(tag, null));

        // a tag that is the measurement itself gives way to the measurement, with its hundredths, where it is stored
        Assert.Equal("measured", FileBpm.Shown(ours, 127.98));
        Assert.Equal("tag", FileBpm.Shown(ours, null));

        Assert.Equal("measured", FileBpm.Shown(unusable, 98.4));
        Assert.Equal("measured", FileBpm.Shown(FileBpm.None, 98.4));
        Assert.Equal("measured", FileBpm.Shown(null, 98.4));
        Assert.Null(FileBpm.Shown(FileBpm.None, null));
    }

    private static void Edit(string path, Action<TagLib.File> change)
    {
        using var file = TagLib.File.Create(path);
        change(file);
        file.Save();
    }
}

/// <summary>
///     Small real audio files for the BPM tests, and the tools around them.
/// </summary>
internal static class AudioFiles
{
    /// <summary>
    ///     The system's temporary folder by its real path, links followed (on macOS, /var is a link to /private/var), so
    ///     a path a test builds is the path the server resolves the file to.
    /// </summary>
    public static string RealTemp()
    {
        // Windows has no realpath of its own, and one from a Unix toolset on the path answers in its own notation
        if (OperatingSystem.IsWindows())
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        }

        try
        {
            return Run("realpath", Path.GetTempPath()).Trim();
        }
        catch (Exception)
        {
            return Path.GetTempPath();
        }
    }

    /// <summary>
    ///     A second of 16-bit mono 44.1 kHz tone as WAV or AIFF, written byte by byte, with no tag. Its pitch comes from
    ///     the name, so two files of different names are different audio, as two downloads would be: the analysis store
    ///     keeps one analysis for the same audio however many downloads have it.
    /// </summary>
    public static string Make(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var pitch = 300 + name.Sum(c => c) % 500;
        var samples = Enumerable.Range(0, 44100).Select(i => (short)(Math.Sin(i * 2 * Math.PI * pitch / 44100) * 8000)).ToArray();

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        if (Path.GetExtension(name).Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + (samples.Length * 2));
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(44100);
            writer.Write(44100 * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(samples.Length * 2);

            foreach (var sample in samples)
            {
                writer.Write(sample);
            }

            return path;
        }

        // AIFF is big-endian throughout, and its rate an 80-bit extended float: 44100 is 0x400E AC44 then zeros
        void Big(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            writer.Write(bytes);
        }

        void Big16(short value)
        {
            Span<byte> bytes = stackalloc byte[2];
            BinaryPrimitives.WriteInt16BigEndian(bytes, value);
            writer.Write(bytes);
        }

        writer.Write(Encoding.ASCII.GetBytes("FORM"));
        Big(4 + 26 + 16 + (samples.Length * 2));
        writer.Write(Encoding.ASCII.GetBytes("AIFFCOMM"));
        Big(18);
        Big16(1);
        Big(samples.Length);
        Big16(16);
        writer.Write(new byte[] { 0x40, 0x0E, 0xAC, 0x44, 0, 0, 0, 0, 0, 0 });
        writer.Write(Encoding.ASCII.GetBytes("SSND"));
        Big(8 + (samples.Length * 2));
        Big(0);
        Big(0);

        foreach (var sample in samples)
        {
            Big16(sample);
        }

        return path;
    }

    /// <summary>
    ///     Two seconds of tone in the format the extension names, made by ffmpeg with no tags at all.
    /// </summary>
    public static string Encode(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var codec = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".mp3" => new[] { "-c:a", "libmp3lame", "-b:a", "128k" },
            ".flac" => new[] { "-c:a", "flac" },
            // ffmpeg's own Vorbis encoder, which every build has; libvorbis is not in every one
            ".ogg" => new[] { "-c:a", "vorbis", "-strict", "experimental" },
            ".opus" => new[] { "-c:a", "libopus" },
            ".m4a" => new[] { "-c:a", "aac", "-b:a", "128k" },
            ".aiff" => new[] { "-c:a", "pcm_s16be" },
            _ => new[] { "-c:a", "pcm_s16le" },
        };

        Run("ffmpeg", [.. new[] { "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-ac", "2", "-map_metadata", "-1", "-fflags", "+bitexact" }, .. codec, path]);

        return path;
    }

    /// <summary>
    ///     A BPM written into the file's ID3v2 tag as another tool would: the field alone, no marker.
    /// </summary>
    public static void SetId3Bpm(string path, string text)
    {
        using var file = TagLib.File.Create(path);
        var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
        id3.SetTextFrame("TBPM", text);
        file.Save();
    }

    /// <summary>
    ///     A stand-in for ffmpeg's checksum of the coded audio: the SHA-256 of a WAV's or AIFF's sample data, which a tag
    ///     anywhere else in the file leaves as it is.
    /// </summary>
    public static string PcmChecksum(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var wav = Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF";
        var id = wav ? "data" : "SSND";
        var at = 12;

        while (at + 8 <= bytes.Length)
        {
            var name = Encoding.ASCII.GetString(bytes, at, 4);
            var size = wav ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at + 4)) : BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at + 4));

            if (name == id)
            {
                return Convert.ToHexString(SHA256.HashData(bytes.AsSpan(at + 8, size))).ToLowerInvariant();
            }

            at += 8 + size + (size % 2);
        }

        throw new InvalidDataException($"no {id} chunk in {path}");
    }

    /// <summary>
    ///     The file's inode, by the system's stat; null where there is no stat to ask (Windows).
    /// </summary>
    public static string Inode(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        return OperatingSystem.IsMacOS() ? Run("stat", "-f", "%i", path).Trim() : Run("stat", "-c", "%i", path).Trim();
    }

    public static bool Has(string executable)
    {
        try
        {
            Run(executable, "-version");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string Run(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(error);
        }

        return output.Result;
    }
}

/// <summary>
///     An <see cref="IMediaTool"/> whose audio checksum is <see cref="AudioFiles.PcmChecksum"/>, for WAV and AIFF on a
///     machine with no ffmpeg. Nothing else is asked of it here.
/// </summary>
internal sealed class PcmChecksumTool : IMediaTool
{
    public int Hashes { get; private set; }

    public Task<string> HashAudioAsync(string source, CancellationToken cancellationToken = default)
    {
        Hashes++;
        return Task.FromResult(AudioFiles.PcmChecksum(source));
    }

    public Task<byte[]> DecodeAsync(string source, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TranscodeAsync(string source, string destination, Codec codec, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<double?> ProbeDurationAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<string> ProbeAsync(string source, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task DecodeToAsync(string source, int rate, int channels, string format, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

