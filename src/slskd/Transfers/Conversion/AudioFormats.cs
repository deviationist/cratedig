// <copyright file="AudioFormats.cs" company="Robert S.">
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
using System.Collections.Generic;
using System.Linq;

/// <summary>
///     The audio formats conversion knows by name: what a source can be read as, and what a copy can be written as.
/// </summary>
/// <remarks>
///     A format here is what a player's manual lists -- AIFF, FLAC, MP3 -- which is a container and a codec together:
///     an M4A is ALAC or AAC depending on what is inside it, and a WAV holding MP3 is neither a WAV nor an MP3 to a
///     player that reads one of them. So a file is named from both, and a pairing that fits no name is no format at all.
/// </remarks>
public static class AudioFormats
{
    /// <summary>AIFF: uncompressed PCM, big-endian, with ID3 tags in a chunk of its own.</summary>
    public const string Aiff = "aiff";

    /// <summary>WAV: uncompressed PCM, little-endian; tags only as RIFF INFO, and no cover.</summary>
    public const string Wav = "wav";

    /// <summary>FLAC: lossless.</summary>
    public const string Flac = "flac";

    /// <summary>Apple Lossless, in an M4A.</summary>
    public const string Alac = "alac";

    /// <summary>MP3.</summary>
    public const string Mp3 = "mp3";

    /// <summary>AAC, in an M4A or as a raw ADTS stream.</summary>
    public const string Aac = "aac";

    /// <summary>Ogg Vorbis.</summary>
    public const string Ogg = "ogg";

    /// <summary>Opus, in Ogg.</summary>
    public const string Opus = "opus";

    /// <summary>Windows Media Audio, lossy or lossless.</summary>
    public const string Wma = "wma";

    /// <summary>Monkey's Audio: lossless.</summary>
    public const string Ape = "ape";

    /// <summary>WavPack: lossless.</summary>
    public const string WavPack = "wv";

    /// <summary>
    ///     The formats a source can be, by name. A file in none of them is left alone.
    /// </summary>
    public static readonly IReadOnlyList<string> Readable = [Aiff, Wav, Flac, Alac, Mp3, Aac, Ogg, Opus, Wma, Ape, WavPack];

    /// <summary>
    ///     The formats a copy can be written in. Each is an encoder every ffmpeg build has, except MP3, which needs LAME
    ///     (<c>libmp3lame</c>); see docs/audio-conversion.md for which builds have it.
    /// </summary>
    public static readonly IReadOnlyList<string> Writable = [Aiff, Wav, Flac, Alac, Mp3, Aac];

    /// <summary>
    ///     The sample rates MP3 takes. MPEG-1 Layer III only: the lower MPEG-2 rates are for speech, and no source
    ///     worth converting is resampled down to them.
    /// </summary>
    public static readonly IReadOnlyList<int> Mp3Rates = [32000, 44100, 48000];

    /// <summary>
    ///     The sample rates AAC is written at: the encoder's own list, up to 96 kHz.
    /// </summary>
    public static readonly IReadOnlyList<int> AacRates = [8000, 11025, 12000, 16000, 22050, 24000, 32000, 44100, 48000, 64000, 88200, 96000];

    /// <summary>
    ///     The sample rates a custom rule may ask for.
    /// </summary>
    public static readonly IReadOnlyList<int> StandardRates = [32000, 44100, 48000, 88200, 96000, 176400, 192000];

    /// <summary>
    ///     Whether a format is written with a bit depth: the lossless ones.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>Whether it is.</returns>
    public static bool HasDepth(string format) => format is Aiff or Wav or Flac or Alac;

    /// <summary>
    ///     Whether a format is lossy, and so written at a bitrate.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsLossy(string format) => format is Mp3 or Aac;

    /// <summary>
    ///     Whether a source type a rule names is lossy: MP3, AAC, Ogg, Opus and WMA (a WMA Lossless file, which is rare,
    ///     goes with them, as a type is one choice). A rule never sends one to a lossless format.
    /// </summary>
    /// <param name="type">The source type, as <see cref="Readable"/> names it.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsLossySource(string type) => type is Mp3 or Aac or Ogg or Opus or Wma;

    /// <summary>
    ///     Whether a format's file can carry a cover. ffmpeg writes none into a WAV.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>Whether it can.</returns>
    public static bool HoldsArtwork(string format) => format is Aiff or Flac or Alac or Mp3 or Aac;

    /// <summary>
    ///     The bit depths a copy in <paramref name="format"/> can be written at. ffmpeg's FLAC and ALAC encoders write
    ///     24 bits from 32-bit samples and go no higher.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The depths; empty for a lossy format.</returns>
    public static IReadOnlyList<int> DepthsOf(string format) => format switch
    {
        Aiff or Wav => [16, 24, 32],
        Flac or Alac => [16, 24],
        _ => [],
    };

    /// <summary>
    ///     The sample rates a copy in <paramref name="format"/> can be written at, or null when it takes any.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The rates, or null.</returns>
    public static IReadOnlyList<int> RatesOf(string format) => format switch
    {
        Mp3 => Mp3Rates,
        Aac => AacRates,
        _ => null,
    };

    /// <summary>
    ///     The file extension a copy in <paramref name="format"/> is given.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The extension, with its dot.</returns>
    public static string ExtensionOf(string format) => format switch
    {
        Aiff => ".aiff",
        Wav => ".wav",
        Flac => ".flac",
        Alac or Aac => ".m4a",
        Mp3 => ".mp3",
        _ => throw new ArgumentException($"'{format}' is not a format a copy is written in", nameof(format)),
    };

    /// <summary>
    ///     The format a file is, from the container ffprobe named and the codec of its first audio stream; null when
    ///     the pairing is not one of <see cref="Readable"/>.
    /// </summary>
    /// <param name="container">ffprobe's <c>format_name</c>, which may list several names.</param>
    /// <param name="codec">ffprobe's <c>codec_name</c> for the first audio stream.</param>
    /// <returns>The format, or null.</returns>
    public static string Identify(string container, string codec)
    {
        if (string.IsNullOrWhiteSpace(container) || string.IsNullOrWhiteSpace(codec))
        {
            return null;
        }

        var names = container.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Is(string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);
        var pcm = codec.StartsWith("pcm_", StringComparison.Ordinal);

        if (Is("aiff"))
        {
            return pcm ? Aiff : null;
        }

        if (Is("wav") || Is("w64"))
        {
            return pcm ? Wav : null;
        }

        if (Is("mov") || Is("mp4") || Is("m4a"))
        {
            return codec switch { "alac" => Alac, "aac" => Aac, _ => null };
        }

        if (Is("ogg"))
        {
            return codec switch { "vorbis" => Ogg, "opus" => Opus, _ => null };
        }

        if (Is("asf"))
        {
            return codec.StartsWith("wma", StringComparison.Ordinal) ? Wma : null;
        }

        return names.FirstOrDefault() switch
        {
            "flac" when codec == "flac" => Flac,
            "mp3" when codec == "mp3" => Mp3,
            "aac" when codec == "aac" => Aac,
            "ape" when codec == "ape" => Ape,
            "wv" when codec == "wavpack" => WavPack,
            _ => null,
        };
    }

    /// <summary>
    ///     Whether a codec loses nothing: PCM, FLAC, ALAC, Monkey's Audio, WavPack and WMA Lossless.
    /// </summary>
    /// <param name="codec">ffprobe's <c>codec_name</c>.</param>
    /// <returns>Whether it is lossless.</returns>
    public static bool IsLosslessCodec(string codec)
        => codec is not null
            && (codec.StartsWith("pcm_", StringComparison.Ordinal) || codec is "flac" or "alac" or "ape" or "wavpack" or "wmalossless");
}
