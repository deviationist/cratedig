// <copyright file="BpmTags.cs" company="Robert S.">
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

namespace slskd.Player;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

/// <summary>
///     What a file's own tags say of its tempo.
/// </summary>
/// <param name="Bpm">The tempo the tag holds, or null where there is none, or none that reads as a tempo.</param>
/// <param name="Present">
///     Whether the file has a BPM field at all. True for one that holds nothing usable too (blank, 0, not a number): a
///     measurement is never written over a field another tool put there, whatever it holds.
/// </param>
/// <param name="Marker">The value of a <c>BPM_MEASURED</c> marker beside it, or null where there is none.</param>
public record FileBpm(double? Bpm, bool Present, double? Marker)
{
    /// <summary>
    ///     A file with no BPM field and no marker.
    /// </summary>
    public static readonly FileBpm None = new(null, false, null);

    /// <summary>
    ///     Gets a value indicating whether the tag is a measurement written under the shared rule: a marker whose value
    ///     rounds to the tag. Once anything writes another BPM, the two no longer agree, and the tag is a tag again.
    /// </summary>
    public bool Measured => Bpm is { } bpm && Marker is { } marker && Math.Abs(bpm - marker) <= 0.5;

    /// <summary>
    ///     Which tempo a list shows for a download: the file's own tag where it has one, and the measured tempo only
    ///     where it has none. A tag that is itself a measurement (<see cref="Measured"/>) gives way to the measured
    ///     tempo it was written from, which has the hundredths the tag cannot hold.
    /// </summary>
    /// <param name="tag">The file's tag, or null where it has not been read.</param>
    /// <param name="measured">The measured tempo, or null where there is none.</param>
    /// <returns><c>tag</c>, <c>measured</c>, or null where there is neither.</returns>
    public static string Shown(FileBpm tag, double? measured)
    {
        if (tag?.Bpm is not null && !(tag.Measured && measured is not null))
        {
            return "tag";
        }

        return measured is not null ? "measured" : null;
    }
}

/// <summary>
///     Reading a file's BPM tag, and writing a measured one into a file that has none.
/// </summary>
/// <remarks>
///     <para>
///         The rule any BPM writer on the same files can share (docs/tempo-helper.md, <i>The BPM tag</i>): a tempo is
///         written only where the file has no BPM field; in whole beats, since ID3 <c>TBPM</c> and MP4 <c>tmpo</c> hold
///         integers; and with a marker beside it holding the measured value, so a reader can tell a measured tag from
///         one a tag store supplied.
///     </para>
///     <para>
///         The marker is <c>TXXX:BPM_MEASURED</c> in ID3, a <c>BPM_MEASURED</c> field in a Vorbis comment, and the
///         freeform <c>----:com.apple.iTunes:BPM_MEASURED</c> in MP4, which is where MP4 taggers keep fields of their
///         own. Its value is the measured tempo with up to two decimals, as the helper gives it.
///     </para>
///     <para>
///         Written here into whatever file it is given. <see cref="BpmTagWriter"/> gives it a copy, never the download
///         itself, and puts the result in place only once it has been read back.
///     </para>
/// </remarks>
public static class BpmTags
{
    /// <summary>
    ///     The name of the marker.
    /// </summary>
    public const string MarkerName = "BPM_MEASURED";

    /// <summary>
    ///     The namespace of the marker in an MP4, the one MP4 taggers use for fields of their own.
    /// </summary>
    public const string AppleMean = "com.apple.iTunes";

    /// <summary>
    ///     The formats a measured BPM is written to, by extension: those whose BPM field and marker are named above.
    /// </summary>
    /// <remarks>
    ///     The others the player plays (WMA, APE, WavPack, Musepack, DSD, TTA, Matroska, raw AAC) have their BPM read
    ///     and shown, and are never written: few of the tools a DJ uses read a tag of theirs, and a raw AAC stream has
    ///     no container a tag can sit in.
    /// </remarks>
    public static readonly IReadOnlySet<string> Writable = new HashSet<string>(
        [".mp3", ".aiff", ".aif", ".wav", ".flac", ".ogg", ".oga", ".opus", ".m4a"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Whether a measured BPM is written to the file named <paramref name="filename"/>, by its format.
    /// </summary>
    /// <param name="filename">The file name or path.</param>
    /// <returns>True when it is.</returns>
    public static bool CanWrite(string filename) => Writable.Contains(Path.GetExtension(filename ?? string.Empty));

    /// <summary>
    ///     A measured tempo in whole beats, as it is written: rounded to the nearest, a half rounded up.
    /// </summary>
    /// <param name="bpm">The measured tempo.</param>
    /// <returns>The whole beats.</returns>
    public static int WholeBeats(double bpm) => (int)Math.Round(bpm, MidpointRounding.AwayFromZero);

    /// <summary>
    ///     The marker's text for a measured tempo: up to two decimals, a point, never a comma.
    /// </summary>
    /// <param name="bpm">The measured tempo.</param>
    /// <returns>The text.</returns>
    public static string MarkerText(double bpm) => Math.Round(bpm, 2, MidpointRounding.ToEven).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    ///     Reads the BPM tag of the file named <paramref name="filename"/>.
    /// </summary>
    /// <remarks>
    ///     A file TagLib does not know, or cannot make sense of, has no tag: that is an answer. A file that cannot be
    ///     opened is not, since a network mount may be away for a moment.
    /// </remarks>
    /// <param name="filename">The file.</param>
    /// <param name="bpm">What its tags say; <see cref="FileBpm.None"/> for a file with none.</param>
    /// <returns>Whether <paramref name="bpm"/> is an answer about the file, rather than a failure to read it.</returns>
    public static bool TryRead(string filename, out FileBpm bpm)
    {
        bpm = FileBpm.None;

        try
        {
            using var file = TagLib.File.Create(filename, TagLib.ReadStyle.None);
            bpm = Of(file);
            return true;
        }
        catch (Exception ex) when (ex is TagLib.UnsupportedFormatException or TagLib.CorruptFileException)
        {
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // gone is an answer too; a file put back at the path later is read again when its size or time is seen to
            // have changed
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     What the tags of an open file say of its tempo: ID3v2 <c>TBPM</c>, a Vorbis comment's <c>BPM</c> (or
    ///     <c>TEMPO</c>, which some taggers use), MP4 <c>tmpo</c>, APE <c>BPM</c>, ASF <c>WM/BeatsPerMinute</c>, and
    ///     whatever else TagLib reads as one, in that order.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The tempo.</returns>
    public static FileBpm Of(TagLib.File file)
    {
        var present = false;
        string text = null;
        string marker = null;

        void Take(string value, bool exists)
        {
            present |= exists;
            text ??= string.IsNullOrWhiteSpace(value) ? null : value;
        }

        if (file.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3)
        {
            var frame = TagLib.Id3v2.TextInformationFrame.Get(id3, "TBPM", false);
            Take(frame?.Text?.FirstOrDefault(), frame is not null);
            marker ??= TagLib.Id3v2.UserTextInformationFrame.Get(id3, MarkerName, TagLib.StringType.UTF8, false, false)?.Text?.FirstOrDefault();
        }

        if (file.GetTag(TagLib.TagTypes.Xiph, false) is TagLib.Ogg.XiphComment xiph)
        {
            foreach (var name in new[] { "BPM", "TEMPO" })
            {
                var values = xiph.GetField(name) ?? [];
                Take(values.FirstOrDefault(), values.Length > 0);
            }

            marker ??= xiph.GetFirstField(MarkerName);
        }

        if (file.GetTag(TagLib.TagTypes.Apple, false) is TagLib.Mpeg4.AppleTag apple)
        {
            var boxes = apple.DataBoxes([(TagLib.ByteVector)"tmpo"]).Any();
            Take(boxes ? apple.BeatsPerMinute.ToString(CultureInfo.InvariantCulture) : null, boxes);
            marker ??= apple.GetDashBox(AppleMean, MarkerName);
        }

        if (file.GetTag(TagLib.TagTypes.Ape, false) is TagLib.Ape.Tag ape)
        {
            var item = ape.GetItem("BPM");
            Take(item?.ToString(), item is not null);
            marker ??= ape.GetItem(MarkerName)?.ToString();
        }

        if (file.GetTag(TagLib.TagTypes.Asf, false) is TagLib.Asf.Tag asf)
        {
            var value = asf.GetDescriptorString("WM/BeatsPerMinute");
            Take(value, value is not null);
        }

        // Matroska, RIFF INFO and the rest: what TagLib makes of them, which is a whole number or nothing
        if (!present && file.Tag?.BeatsPerMinute is > 0 and var other)
        {
            Take(other.ToString(CultureInfo.InvariantCulture), true);
        }

        return new FileBpm(Parse(text), present, Parse(marker));
    }

    /// <summary>
    ///     Writes <paramref name="bpm"/> and the marker into the file named <paramref name="filename"/>, saving it with
    ///     TagLib.
    /// </summary>
    /// <remarks>
    ///     Saved where it is, which may move its audio when the tag outgrows the room it had. Give it a copy.
    /// </remarks>
    /// <param name="filename">The file, of a format in <see cref="Writable"/>.</param>
    /// <param name="bpm">The whole beats.</param>
    /// <param name="measured">The measured tempo, for the marker.</param>
    /// <exception cref="NotSupportedException">The format is not one written to.</exception>
    public static void Write(string filename, int bpm, double measured)
    {
        if (!CanWrite(filename))
        {
            throw new NotSupportedException($"a BPM is not written to {Path.GetExtension(filename)} files");
        }

        var whole = bpm.ToString(CultureInfo.InvariantCulture);
        var marker = MarkerText(measured);

        using var file = TagLib.File.Create(filename, TagLib.ReadStyle.None);

        switch (file)
        {
            case TagLib.Flac.File or TagLib.Ogg.File:
                var xiph = (TagLib.Ogg.XiphComment)file.GetTag(TagLib.TagTypes.Xiph, true);
                xiph.SetField("BPM", whole);
                xiph.SetField(MarkerName, marker);
                break;

            case TagLib.Mpeg4.File:
                var apple = (TagLib.Mpeg4.AppleTag)file.GetTag(TagLib.TagTypes.Apple, true);
                apple.BeatsPerMinute = (uint)bpm;
                apple.SetDashBox(AppleMean, MarkerName, marker);
                break;

            default:
                // MP3, AIFF and WAV: an ID3v2 tag, in the file's own version where it has one, and in 2.3 where it gets
                // one, which is what DJ software reads (TagLib's own choice is 2.2 in an AIFF and 2.4 in a WAV). A 2.2
                // tag is lifted to 2.3 too: its three-letter frames are the ones few readers still know
                var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);

                // an empty tag is a new one, whatever version TagLib gave it: a WAV's comes back empty even with no
                // ID3 chunk in the file
                if (!id3.GetFrames().Any() || id3.Version < 3)
                {
                    id3.Version = 3;
                }

                id3.SetTextFrame("TBPM", whole);
                var frame = TagLib.Id3v2.UserTextInformationFrame.Get(id3, MarkerName, TagLib.StringType.UTF8, true, false);
                frame.Text = [marker];
                break;
        }

        file.Save();

        if (file is TagLib.Aiff.File or TagLib.Riff.File)
        {
            FitContainer(filename);
        }
    }

    /// <summary>
    ///     Sets the size of an AIFF's <c>FORM</c> chunk, or a WAV's <c>RIFF</c> chunk, to cover every chunk in it.
    /// </summary>
    /// <remarks>
    ///     TagLib (2.3.0) adds the <c>ID3 </c> chunk after the others without growing the chunk around them, so to a
    ///     reader that keeps to the container's size the tag is outside the file and not there. The chunks are walked
    ///     from the start, and the size is made to end where the last whole one does; anything after that which is not
    ///     a chunk is left outside, as it was. A container of any other kind (RF64, for one) is left alone.
    /// </remarks>
    /// <param name="filename">The AIFF or WAV.</param>
    public static void FitContainer(string filename)
    {
        using var stream = new FileStream(filename, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var head = new byte[12];

        if (stream.ReadAtLeast(head, 12, throwOnEndOfStream: false) != 12)
        {
            return;
        }

        var kind = System.Text.Encoding.ASCII.GetString(head, 0, 4);
        var form = System.Text.Encoding.ASCII.GetString(head, 8, 4);

        // AIFF's sizes are big-endian, WAV's little-endian
        bool big;

        if (kind == "FORM" && form is ("AIFF" or "AIFC"))
        {
            big = true;
        }
        else if (kind == "RIFF" && form == "WAVE")
        {
            big = false;
        }
        else
        {
            return;
        }

        uint Read(ReadOnlySpan<byte> bytes) => big
            ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes)
            : System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes);

        var chunk = new byte[8];
        long at = 12;

        while (at + 8 <= stream.Length)
        {
            stream.Position = at;
            stream.ReadExactly(chunk);

            // a chunk's id is four printable characters; anything else is not a chunk, but what follows the last one
            if (chunk.Take(4).Any(b => b < 0x20 || b > 0x7E))
            {
                break;
            }

            var size = Read(chunk.AsSpan(4));
            var end = at + 8 + size;

            if (end > stream.Length)
            {
                break;
            }

            // a chunk of odd size is followed by a pad byte, where there is one
            at = end + (size % 2 == 1 && end < stream.Length ? 1 : 0);
        }

        var fitted = at - 8;

        if (fitted != Read(head.AsSpan(4)) && fitted <= uint.MaxValue)
        {
            var bytes = new byte[4];

            if (big)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)fitted);
            }
            else
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)fitted);
            }

            stream.Position = 4;
            stream.Write(bytes);
        }
    }

    // a tag's text as a tempo: a decimal point or comma, and nothing outside what a tempo can be. a field of 0, or of
    // thousands, says nothing about the track
    private static double? Parse(string text)
    {
        const double Highest = 999;

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var normal = text.Trim().Replace(',', '.');

        return double.TryParse(normal, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value > 0 && value <= Highest
            ? value
            : null;
    }
}
