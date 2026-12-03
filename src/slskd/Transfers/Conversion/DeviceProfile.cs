// <copyright file="DeviceProfile.cs" company="Robert S.">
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
///     One format a device plays, and the limits within which it plays it.
/// </summary>
/// <param name="Format">The format, one of <see cref="AudioFormats.Readable"/>.</param>
/// <param name="SampleRates">The sample rates it plays, in Hz, or null where the maker states no limit.</param>
/// <param name="BitDepths">
///     The bit depths it plays, for a lossless format, or null where the maker states no limit; ignored for a lossy one.
/// </param>
/// <param name="MaxBitrate">The highest bitrate it plays, in kbps, for a lossy format where the maker states one.</param>
public record PlayableFormat(string Format, IReadOnlyList<int> SampleRates = null, IReadOnlyList<int> BitDepths = null, int? MaxBitrate = null)
{
    /// <summary>
    ///     Whether a file plays in this format as it is.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="maxChannels">The most channels the device plays.</param>
    /// <returns>Whether it plays.</returns>
    public bool Takes(SourceAudio source, int maxChannels)
    {
        if (source.Format != Format || source.Channels > maxChannels)
        {
            return false;
        }

        if (SampleRates is not null && !SampleRates.Contains(source.SampleRate))
        {
            return false;
        }

        // no maker's table that lists depths lists floating point, so a float file is taken to be one such a device
        // does not play
        if (source.Lossless && BitDepths is not null && (source.FloatingPoint || source.BitDepth is not int depth || !BitDepths.Contains(depth)))
        {
            return false;
        }

        return MaxBitrate is null || source.Bitrate is null || source.Bitrate <= MaxBitrate;
    }
}

/// <summary>
///     What a device plays, from its maker's specification: the formats, the rates and depths of each, the tags and
///     cover it reads, and what a file it cannot play becomes.
/// </summary>
public record DeviceProfile
{
    /// <summary>
    ///     Gets the name it is configured by, as <c>transfers.conversion.target</c>.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    ///     Gets the device's name, as a person would say it.
    /// </summary>
    public string Label { get; init; }

    /// <summary>
    ///     Gets which model, firmware or software version the limits are for.
    /// </summary>
    public string Covers { get; init; }

    /// <summary>
    ///     Gets the maker's document the limits were taken from.
    /// </summary>
    public string Source { get; init; }

    /// <summary>
    ///     Gets the formats it plays.
    /// </summary>
    public IReadOnlyList<PlayableFormat> Plays { get; init; } = [];

    /// <summary>
    ///     Gets the format a lossless file it cannot play becomes; it must be one of <see cref="Plays"/>.
    /// </summary>
    public string LosslessTarget { get; init; } = AudioFormats.Aiff;

    /// <summary>
    ///     Gets the format a lossy file it cannot play becomes; it must be one of <see cref="Plays"/>.
    /// </summary>
    /// <remarks>
    ///     Lossy, not lossless: an Opus decoded into an AIFF would lose nothing more, but it would then pass for a
    ///     lossless file -- to the operator, and to this fork's own analyser, which flags exactly that.
    /// </remarks>
    public string LossyTarget { get; init; } = AudioFormats.Mp3;

    /// <summary>
    ///     Gets the most channels it plays.
    /// </summary>
    public int MaxChannels { get; init; } = 2;

    /// <summary>
    ///     Gets the ID3v2 version its tags are written in, 3 or 4, in the formats that carry ID3 (MP3, AIFF).
    /// </summary>
    public int Id3Version { get; init; } = 3;

    /// <summary>
    ///     Gets the largest cover it shows, in pixels on the longer side, or null where the maker states no limit.
    /// </summary>
    public int? MaxArtwork { get; init; }

    /// <summary>
    ///     Gets a value indicating whether it shows JPEG covers only, so any other cover is made again as a JPEG.
    /// </summary>
    public bool JpegArtworkOnly { get; init; }

    /// <summary>
    ///     The entry for a format, or null when the device does not play it.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The entry, or null.</returns>
    public PlayableFormat Playing(string format) => Plays.FirstOrDefault(p => p.Format == format);
}

/// <summary>
///     The device profiles conversion knows. Each one's limits are its maker's, cited in docs/audio-conversion.md and
///     in <see cref="DeviceProfile.Source"/>, for the model and firmware it names.
/// </summary>
public static class DeviceProfiles
{
    private static readonly int[] Mpeg1Rates = [32000, 44100, 48000];
    private static readonly int[] UpTo48 = [44100, 48000];
    private static readonly int[] UpTo96 = [44100, 48000, 88200, 96000];
    private static readonly int[] Depths16And24 = [16, 24];

    /// <summary>
    ///     Gets every profile.
    /// </summary>
    public static IReadOnlyList<DeviceProfile> All { get; } =
    [
        // Operating Instructions DRI1479-A, "Playable music files", printed page 5: MP3 32/44.1/48 kHz at 32 to 320
        // kbps; AAC (.m4a, .aac, .mp4) 32/44.1/48 kHz at 16 to 320 kbps; WAV and AIFF 16 or 24 bit at 44.1/48 kHz.
        // Tags: ID3 v1 to v2.4. Artwork: JPEG only, and nothing larger than 800 x 800 is shown. No FLAC or ALAC
        new DeviceProfile
        {
            Name = "pioneer-xdj-rx2",
            Label = "Pioneer DJ XDJ-RX2",
            Covers = "XDJ-RX2 playing from USB, per its Operating Instructions (DRI1479-A, 2017)",
            Source = "https://docs.pioneerdj.com/Manuals/XDJ_RX2_DRI1479A_manual/",
            Plays =
            [
                new(AudioFormats.Mp3, Mpeg1Rates, MaxBitrate: 320),
                new(AudioFormats.Aac, Mpeg1Rates, MaxBitrate: 320),
                new(AudioFormats.Wav, UpTo48, Depths16And24),
                new(AudioFormats.Aiff, UpTo48, Depths16And24),
            ],
            LosslessTarget = AudioFormats.Aiff,
            LossyTarget = AudioFormats.Mp3,
            Id3Version = 3,
            MaxArtwork = 800,
            JpegArtworkOnly = true,
        },

        // Instruction Manual, "Supported file formats", printed page 13: MP3 44.1/48 kHz at 32 to 320 kbps; AAC
        // 44.1/48 kHz at 16 to 320 kbps; WAV, AIFF, ALAC and FLAC 16 or 24 bit at 44.1/48/88.2/96 kHz. It states no
        // tag or artwork limits: a rekordbox export carries its own database, which is where the player reads them
        new DeviceProfile
        {
            Name = "pioneer-cdj-3000",
            Label = "Pioneer DJ CDJ-3000",
            Covers = "CDJ-3000 playing a USB device exported by rekordbox, per its Instruction Manual (2020)",
            Source = "https://www.pioneerdj.com/en-us/product/player/cdj-3000/white/specifications/",
            Plays =
            [
                new(AudioFormats.Mp3, UpTo48, MaxBitrate: 320),
                new(AudioFormats.Aac, UpTo48, MaxBitrate: 320),
                new(AudioFormats.Wav, UpTo96, Depths16And24),
                new(AudioFormats.Aiff, UpTo96, Depths16And24),
                new(AudioFormats.Alac, UpTo96, Depths16And24),
                new(AudioFormats.Flac, UpTo96, Depths16And24),
            ],
            LosslessTarget = AudioFormats.Aiff,
            LossyTarget = AudioFormats.Mp3,
            Id3Version = 3,
        },

        // Serato support, "Supported File Types" (article 228119608, updated 2026-08-03): .mp3, .ogg, .alac, .flac,
        // .aif/.aiff, .wav, .wl.mp3, .mp4, .m4a, and .aac on macOS only. It states no rate, depth or bitrate limits,
        // so only a format it does not read at all (Opus, WMA, Monkey's Audio, WavPack) is converted
        new DeviceProfile
        {
            Name = "serato-dj-pro",
            Label = "Serato DJ Pro",
            Covers = "Serato DJ Pro, per Serato's Supported File Types article (2026-08-03), which names no version",
            Source = "https://support.serato.com/hc/en-us/articles/228119608-Supported-File-Types",
            Plays =
            [
                new(AudioFormats.Mp3),
                new(AudioFormats.Ogg),
                new(AudioFormats.Alac),
                new(AudioFormats.Flac),
                new(AudioFormats.Aiff),
                new(AudioFormats.Wav),
                new(AudioFormats.Aac),
            ],
            LosslessTarget = AudioFormats.Aiff,
            LossyTarget = AudioFormats.Mp3,
            Id3Version = 3,
        },
    ];

    /// <summary>
    ///     The profile with this name, or null when there is none.
    /// </summary>
    /// <param name="name">The name, as configured; case is ignored.</param>
    /// <returns>The profile, or null.</returns>
    public static DeviceProfile Find(string name)
        => All.FirstOrDefault(p => string.Equals(p.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
