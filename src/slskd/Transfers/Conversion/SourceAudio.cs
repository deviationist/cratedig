// <copyright file="SourceAudio.cs" company="Robert S.">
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

namespace slskd.Transfers.Conversion;

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;

/// <summary>
///     A cover carried in a file, as ffprobe sees it.
/// </summary>
/// <param name="Index">The stream's index in the file, which is how ffmpeg is told to take it.</param>
/// <param name="Codec">Its codec: <c>mjpeg</c> for a JPEG, <c>png</c>.</param>
/// <param name="Width">Its width, in pixels.</param>
/// <param name="Height">Its height, in pixels.</param>
public record Artwork(int Index, string Codec, int Width, int Height);

/// <summary>
///     What a file's audio is, as far as deciding a conversion needs: its format, rate, depth, channels and bitrate,
///     its length, and its cover.
/// </summary>
public record SourceAudio
{
    /// <summary>
    ///     Gets the format, one of <see cref="AudioFormats.Readable"/>, or null when it is none of them.
    /// </summary>
    public string Format { get; init; }

    /// <summary>
    ///     Gets the codec of the first audio stream, as ffprobe names it.
    /// </summary>
    public string Codec { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the codec loses nothing.
    /// </summary>
    public bool Lossless { get; init; }

    /// <summary>
    ///     Gets the sample rate, in Hz.
    /// </summary>
    public int SampleRate { get; init; }

    /// <summary>
    ///     Gets the bit depth of a lossless file, or null for a lossy one, which has none.
    /// </summary>
    public int? BitDepth { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the samples are floating point, as some WAVs are.
    /// </summary>
    public bool FloatingPoint { get; init; }

    /// <summary>
    ///     Gets the number of channels.
    /// </summary>
    public int Channels { get; init; }

    /// <summary>
    ///     Gets the bitrate, in kbps, where the file says.
    /// </summary>
    public int? Bitrate { get; init; }

    /// <summary>
    ///     Gets the length, in seconds, where the file says.
    /// </summary>
    public double? Duration { get; init; }

    /// <summary>
    ///     Gets the cover, or null when the file carries none.
    /// </summary>
    public Artwork Artwork { get; init; }

    /// <summary>
    ///     Gets the container, as ffprobe names it (<c>flac</c>, <c>aiff</c>, <c>mov,mp4,m4a,3gp,3g2,mj2</c>).
    /// </summary>
    public string Container { get; init; }

    /// <summary>
    ///     Gets the container's bitrate, in kbps, where it says: the file's size over its length, cover included.
    /// </summary>
    /// <remarks>
    ///     A reading for the record, never a ceiling: see <see cref="Bitrate"/> for the one a decision uses.
    /// </remarks>
    public int? ContainerBitrate { get; init; }

    /// <summary>
    ///     Gets the file's size in bytes, where ffprobe says.
    /// </summary>
    public long? Size { get; init; }

    /// <summary>
    ///     Reads ffprobe's JSON for a file's streams and container (see <see cref="IConversionTool.ProbeAsync"/>).
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The audio, or null when the file has no audio stream ffprobe could read.</returns>
    public static SourceAudio Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;

            if (!root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var all = streams.EnumerateArray().ToList();
            var audio = all.FirstOrDefault(s => Text(s, "codec_type") == "audio");

            if (audio.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var format = root.TryGetProperty("format", out var f) ? f : default;
            var container = format.ValueKind == JsonValueKind.Object ? Text(format, "format_name") : null;
            var codec = Text(audio, "codec_name");
            var lossless = AudioFormats.IsLosslessCodec(codec);

            // a lossless file's depth is its raw sample size where the codec keeps one (FLAC and ALAC hold 24 bits in
            // 32-bit samples), and the sample size where it does not (PCM). a lossy file has no depth to speak of
            var raw = Number(audio, "bits_per_raw_sample");
            var sample = Number(audio, "bits_per_sample");
            int? depth = lossless ? (raw > 0 ? raw : sample > 0 ? sample : null) : null;

            var cover = all.FirstOrDefault(s => Text(s, "codec_type") == "video"
                && s.TryGetProperty("disposition", out var d) && Number(d, "attached_pic") == 1);

            // the audio stream's own bitrate. failing that (Opus in Ogg gives none), the container's, which is the
            // file's size over its length -- but only where no cover is in it, since a cover's bytes would count as
            // audio and read the bitrate high, and a lossy copy is held to never more than this
            var bitrate = Number(audio, "bit_rate")
                ?? (format.ValueKind == JsonValueKind.Object && cover.ValueKind != JsonValueKind.Object ? Number(format, "bit_rate") : null);

            return new SourceAudio
            {
                Format = AudioFormats.Identify(container, codec),
                Codec = codec,
                Lossless = lossless,
                SampleRate = Number(audio, "sample_rate") ?? 0,
                BitDepth = depth,
                FloatingPoint = codec is not null && (codec.StartsWith("pcm_f", StringComparison.Ordinal) || Text(audio, "sample_fmt") is "flt" or "fltp" or "dbl" or "dblp") && lossless,
                Channels = Number(audio, "channels") ?? 0,
                // rounded down: it is a ceiling for a lossy copy, and rounding up would let one in a hair above it
                Bitrate = bitrate is > 0 ? bitrate.Value / 1000 : null,
                Duration = format.ValueKind == JsonValueKind.Object ? Seconds(format, "duration") : null,
                Artwork = cover.ValueKind == JsonValueKind.Object
                    ? new Artwork(Number(cover, "index") ?? 0, Text(cover, "codec_name"), Number(cover, "width") ?? 0, Number(cover, "height") ?? 0)
                    : null,
                Container = container,
                ContainerBitrate = format.ValueKind == JsonValueKind.Object && Number(format, "bit_rate") is > 0 and var total ? total / 1000 : null,
                Size = format.ValueKind == JsonValueKind.Object ? Long(format, "size") : null,
            };
        }
    }

    private static string Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // ffprobe writes some numbers as numbers and some as strings ("96000", "N/A"), depending on the field
    private static int? Number(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return (int)Math.Clamp(number, int.MinValue, int.MaxValue);
        }

        return value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? (int)Math.Clamp(parsed, int.MinValue, int.MaxValue)
            : null;
    }

    private static long? Long(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        return value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static double? Seconds(JsonElement element, string name)
    {
        var text = Text(element, name);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0 ? seconds : null;
    }
}
