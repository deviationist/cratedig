// <copyright file="ConversionRule.cs" company="Robert S.">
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
using System.Globalization;
using System.Linq;

/// <summary>
///     A target asked for with one request: a device profile by name, or a format with its sample rate, bit depth and
///     bitrate. Every field is optional on the wire, and checked by <see cref="ConversionTarget.FromRequest"/>.
/// </summary>
public class ConversionTargetRequest
{
    /// <summary>
    ///     Gets or sets the device profile's name, for a device target.
    /// </summary>
    public string Profile { get; set; }

    /// <summary>
    ///     Gets or sets the format, for an exact-format target: aiff, wav, flac, alac, mp3 or aac.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    ///     Gets or sets the highest sample rate in Hz, a ceiling a file below keeps its own under; null keeps the source's.
    /// </summary>
    public int? SampleRate { get; set; }

    /// <summary>
    ///     Gets or sets the highest bit depth of a lossless copy, a ceiling as the rate is; null keeps the source's.
    /// </summary>
    public int? BitDepth { get; set; }

    /// <summary>
    ///     Gets or sets the highest bitrate of a lossy copy in kbps, or null for the configured one.
    /// </summary>
    public int? Bitrate { get; set; }
}

/// <summary>
///     One rule of a custom target: the source formats it applies to, the format their copies are written in, and that
///     format's ceilings.
/// </summary>
/// <param name="From">The source formats it applies to.</param>
/// <param name="Format">The format a copy is written in.</param>
/// <param name="SampleRate">The highest sample rate of a copy, or null to keep the source's.</param>
/// <param name="BitDepth">The highest bit depth of a lossless copy, or null to keep the source's.</param>
/// <param name="Bitrate">The highest bitrate of a lossy copy, in kbps.</param>
public record CustomRule(IReadOnlyList<string> From, string Format, int? SampleRate, int? BitDepth, int Bitrate);

/// <summary>
///     What files are converted for, resolved from the options: a device profile, or the custom target's rules.
/// </summary>
/// <remarks>
///     A custom target is either <see cref="Rules"/>, a rule per group of source formats as configured, or the single
///     rule <see cref="Format"/>, <see cref="From"/>, <see cref="SampleRate"/>, <see cref="BitDepth"/> and
///     <see cref="Bitrate"/> make, as an exact format asked for with one request is.
/// </remarks>
public record ConversionTarget
{
    /// <summary>
    ///     Gets the device profile, or null for the custom target.
    /// </summary>
    public DeviceProfile Profile { get; init; }

    /// <summary>
    ///     Gets the custom target's rules, or null for the single rule the properties below make.
    /// </summary>
    public IReadOnlyList<CustomRule> Rules { get; init; }

    /// <summary>
    ///     Gets the format a copy is written in, for the single rule.
    /// </summary>
    public string Format { get; init; } = AudioFormats.Aiff;

    /// <summary>
    ///     Gets the source formats the single rule applies to.
    /// </summary>
    public IReadOnlyList<string> From { get; init; } = [AudioFormats.Flac];

    /// <summary>
    ///     Gets the highest sample rate the single rule allows, or null to keep the source's.
    /// </summary>
    public int? SampleRate { get; init; }

    /// <summary>
    ///     Gets the highest bit depth the single rule allows, or null to keep the source's.
    /// </summary>
    public int? BitDepth { get; init; }

    /// <summary>
    ///     Gets the bitrate of a lossy copy, in kbps, for the single rule; and the default of a request that names none.
    /// </summary>
    public int Bitrate { get; init; } = 320;

    /// <summary>
    ///     Gets a value indicating whether tags are carried over.
    /// </summary>
    public bool Tags { get; init; } = true;

    /// <summary>
    ///     Gets a value indicating whether the cover is carried over.
    /// </summary>
    public bool Artwork { get; init; } = true;

    /// <summary>
    ///     The target the options describe.
    /// </summary>
    /// <param name="options">The conversion options.</param>
    /// <returns>The target.</returns>
    public static ConversionTarget Of(Options.TransfersOptions.ConversionOptions options) => new()
    {
        Profile = options.UsesProfile ? DeviceProfiles.Find(options.Target) : null,
        Rules = options.RulesInEffect
            .Select(rule => new CustomRule(rule.From, rule.Format, rule.SampleRate, rule.BitDepth, rule.Bitrate ?? options.Bitrate))
            .ToList(),
        Format = options.Custom.Format,
        From = options.Custom.FromInEffect,
        SampleRate = options.Custom.SampleRate,
        BitDepth = options.Custom.BitDepth,
        Bitrate = options.Bitrate,
        Tags = options.Tags,
        Artwork = options.Artwork,
    };

    /// <summary>
    ///     The target one request asks for, or the configured one when it asks for none; checked as the options are.
    /// </summary>
    /// <remarks>
    ///     A format chosen for a request applies to every file sent with it: the files were picked for it, so there
    ///     is no list of source formats to hold them to. Tags and covers follow the options either way. Nothing here
    ///     can ask for more than a source has: the rule refuses that per file, whoever chose the target.
    /// </remarks>
    /// <param name="request">The target asked for, or null.</param>
    /// <param name="options">The conversion options.</param>
    /// <param name="problem">What is wrong with it, in words for the caller, when something is.</param>
    /// <returns>The target, or null when there is a problem.</returns>
    public static ConversionTarget FromRequest(ConversionTargetRequest request, Options.TransfersOptions.ConversionOptions options, out string problem)
    {
        problem = null;

        if (request is null)
        {
            return Of(options);
        }

        var profile = request.Profile?.Trim();
        var format = request.Format?.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(profile) == string.IsNullOrEmpty(format))
        {
            problem = "Name either a device profile or a format in the target, not both and not neither";
            return null;
        }

        if (request.Bitrate is int kbps && (kbps < 96 || kbps > 320))
        {
            problem = "The target's bitrate must be from 96 to 320 kbps";
            return null;
        }

        var target = Of(options) with { Bitrate = request.Bitrate ?? options.Bitrate };

        if (!string.IsNullOrEmpty(profile))
        {
            var found = DeviceProfiles.Find(profile);

            if (found is null)
            {
                problem = $"There is no device profile '{profile}'; the profiles are {string.Join(", ", DeviceProfiles.All.Select(p => p.Name))}";
                return null;
            }

            return target with { Profile = found };
        }

        problem = Problems(format, AudioFormats.Readable, request.SampleRate, request.BitDepth).FirstOrDefault();

        if (problem is not null)
        {
            // the options' words name the options' fields; a request names the target's
            problem = problem.Replace("The Format field", "The target's format", StringComparison.Ordinal)
                .Replace("The SampleRate field", "The target's sample rate", StringComparison.Ordinal)
                .Replace("The BitDepth field", "The target's bit depth", StringComparison.Ordinal);
            return null;
        }

        return target with
        {
            Profile = null,
            Rules = null,
            Format = format,
            From = AudioFormats.Readable,
            SampleRate = request.SampleRate,
            BitDepth = request.BitDepth,
        };
    }

    /// <summary>
    ///     The target in a few words: "for Pioneer DJ XDJ-RX2", "to AIFF", or, for rules writing more than one format,
    ///     "by the rule for its format".
    /// </summary>
    /// <returns>The words.</returns>
    public string Describe()
    {
        if (Profile is not null)
        {
            return $"for {Profile.Label}";
        }

        var formats = Rules?.Select(rule => rule.Format).Distinct().ToList() ?? [Format];
        return formats.Count == 1 ? $"to {(formats[0] == AudioFormats.Alac ? "ALAC" : formats[0]?.ToUpperInvariant())}" : "by the rule for its format";
    }

    /// <summary>
    ///     The rule a source format is converted by, or null when it is in none and is left as it is.
    /// </summary>
    /// <param name="format">The source's format.</param>
    /// <returns>The rule, or null.</returns>
    public CustomRule RuleFor(string format)
    {
        if (Rules is not null)
        {
            return Rules.FirstOrDefault(rule => rule.From?.Contains(format) ?? false);
        }

        return (From?.Contains(format) ?? false) ? new CustomRule(From, Format, SampleRate, BitDepth, Bitrate) : null;
    }

    /// <summary>
    ///     What is wrong with a plain format choice, in words for the operator; empty when nothing is.
    /// </summary>
    /// <param name="format">The format to write.</param>
    /// <param name="from">The formats it applies to.</param>
    /// <param name="sampleRate">The sample rate asked for, if any.</param>
    /// <param name="bitDepth">The bit depth asked for, if any.</param>
    /// <returns>The problems.</returns>
    public static IEnumerable<string> Problems(string format, IReadOnlyList<string> from, int? sampleRate, int? bitDepth)
    {
        if (!AudioFormats.Writable.Contains(format))
        {
            yield return $"The Format field must be one of {string.Join(", ", AudioFormats.Writable)}";
            yield break;
        }

        if (from is null || from.Count == 0)
        {
            yield return "The From field must name at least one format";
        }

        foreach (var name in (from ?? []).Where(name => !AudioFormats.Readable.Contains(name)))
        {
            yield return $"The From field contains '{name}', which is not one of {string.Join(", ", AudioFormats.Readable)}";
        }

        if (sampleRate is int rate)
        {
            var rates = AudioFormats.RatesOf(format) ?? AudioFormats.StandardRates;

            if (!rates.Contains(rate) || !AudioFormats.StandardRates.Contains(rate))
            {
                var allowed = AudioFormats.StandardRates.Where(r => rates.Contains(r));
                yield return $"The SampleRate field must be one of {string.Join(", ", allowed)} for {format}, or unset";
            }
        }

        if (bitDepth is int depth)
        {
            if (!AudioFormats.HasDepth(format))
            {
                yield return $"The BitDepth field does not apply to {format}, which is written at a bitrate; leave it unset";
            }
            else if (!AudioFormats.DepthsOf(format).Contains(depth))
            {
                yield return $"The BitDepth field must be one of {string.Join(", ", AudioFormats.DepthsOf(format))} for {format}, or unset";
            }
        }
    }
}


/// <summary>
///     What a file's audio is, in the terms the page shows: its format, whether it is lossless, and its rate and depth
///     or bitrate.
/// </summary>
/// <param name="Format">The format.</param>
/// <param name="Lossless">
///     Whether it is lossless. For a copy, only when its source was: a lossless container around a lossy source would
///     not be lossless, and conversion never makes one.
/// </param>
/// <param name="SampleRate">The sample rate, in Hz.</param>
/// <param name="BitDepth">The bit depth, for lossless audio.</param>
/// <param name="Bitrate">The bitrate in kbps, for lossy audio, where it is known.</param>
/// <param name="Description">All of it in a few words: "FLAC, lossless, 24-bit, 96 kHz".</param>
public record AudioSummary(string Format, bool Lossless, int SampleRate, int? BitDepth, int? Bitrate, string Description)
{
    /// <summary>
    ///     Gets the file's size in bytes: a source's as it was probed, and a copy's once it is made. Null for a copy
    ///     only planned, whose size the page estimates from the rest.
    /// </summary>
    public long? Size { get; init; }

    /// <summary>
    ///     Gets the length in seconds, where the file says; a planned copy's is its source's.
    /// </summary>
    public double? Duration { get; init; }

    /// <summary>
    ///     Gets the number of channels.
    /// </summary>
    public int? Channels { get; init; }

    /// <summary>
    ///     Gets a value indicating whether it carries a cover: a source's own, and for a copy whether the source's is
    ///     carried over.
    /// </summary>
    public bool Artwork { get; init; }

    /// <summary>
    ///     The summary of a probed file.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <returns>The summary, or null when there is nothing to summarise.</returns>
    public static AudioSummary Of(SourceAudio source)
    {
        if (source is null)
        {
            return null;
        }

        var format = source.Format ?? source.Codec ?? "unknown";
        int? depth = source.Lossless ? source.BitDepth : null;
        int? bitrate = source.Lossless ? null : source.Bitrate;

        return new AudioSummary(format, source.Lossless, source.SampleRate, depth, bitrate, ConversionRule.Describe(format, source.Lossless, depth, bitrate, source.SampleRate, source.FloatingPoint))
        {
            Size = source.Size,
            Duration = source.Duration,
            Channels = source.Channels > 0 ? source.Channels : null,
            Artwork = source.Artwork is not null,
        };
    }
}

/// <summary>
///     The three ways a decision ends.
/// </summary>
public static class ConversionOutcomes
{
    /// <summary>The file is converted.</summary>
    public const string Convert = "convert";

    /// <summary>The file is left as it is: the target plays it, or the rule does not apply to it.</summary>
    public const string Leave = "leave";

    /// <summary>
    ///     The file is not converted although the target cannot play it: the only copy it could play would claim more
    ///     than the source has -- a higher rate, depth or bitrate, or a lossless format around lossy audio.
    /// </summary>
    public const string Refuse = "refuse";
}

/// <summary>
///     What becomes of one file: left as it is, refused, or converted, and to what.
/// </summary>
public record ConversionPlan
{
    /// <summary>
    ///     Gets the outcome, one of <see cref="ConversionOutcomes"/>.
    /// </summary>
    public string Outcome { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the file is converted.
    /// </summary>
    public bool Convert => Outcome == ConversionOutcomes.Convert;

    /// <summary>
    ///     Gets why, in words for the download's row.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    ///     Gets the format of the copy.
    /// </summary>
    public string Format { get; init; }

    /// <summary>
    ///     Gets the sample rate of the copy, in Hz.
    /// </summary>
    public int SampleRate { get; init; }

    /// <summary>
    ///     Gets the bit depth of a lossless copy, or null for a lossy one.
    /// </summary>
    public int? BitDepth { get; init; }

    /// <summary>
    ///     Gets the bitrate of a lossy copy, in kbps, or null for a lossless one.
    /// </summary>
    public int? Bitrate { get; init; }

    /// <summary>
    ///     Gets the number of channels of the copy.
    /// </summary>
    public int Channels { get; init; }

    /// <summary>
    ///     Gets a value indicating whether tags are carried over.
    /// </summary>
    public bool Tags { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the cover is carried over.
    /// </summary>
    public bool Artwork { get; init; }

    /// <summary>
    ///     Gets the largest a carried cover may be, in pixels on its longer side, or null for no limit.
    /// </summary>
    public int? MaxArtwork { get; init; }

    /// <summary>
    ///     Gets a value indicating whether a carried cover must be a JPEG.
    /// </summary>
    public bool JpegArtworkOnly { get; init; }

    /// <summary>
    ///     Gets the ID3v2 version tags are written in, where the format carries ID3.
    /// </summary>
    public int Id3Version { get; init; } = 3;

    /// <summary>
    ///     Gets the copy's file extension.
    /// </summary>
    public string Extension => AudioFormats.ExtensionOf(Format);

    /// <summary>
    ///     Gets the copy, as the page shows it, or null when there is to be none. Lossless only in a lossless format,
    ///     which a plan only ever chooses for a lossless source.
    /// </summary>
    public AudioSummary Copy => Convert
        ? new AudioSummary(Format, AudioFormats.HasDepth(Format), SampleRate, BitDepth, Bitrate, ConversionRule.Describe(Format, AudioFormats.HasDepth(Format), BitDepth, Bitrate, SampleRate))
        : null;

    /// <summary>
    ///     The copy planned for a source, with what the page estimates its size from: the source's length, the copy's
    ///     channels, and whether the source's cover goes with it.
    /// </summary>
    /// <param name="source">The source, as probed.</param>
    /// <returns>The copy, or null when there is to be none.</returns>
    public AudioSummary CopyOf(SourceAudio source)
        => Copy is null
            ? null
            : Copy with
            {
                Duration = source?.Duration,
                Channels = Channels > 0 ? Channels : null,
                Artwork = CarriesCover(source),
            };

    /// <summary>
    ///     Whether the copy carries the source's cover: the plan carries covers, the source has one, and the copy's
    ///     format holds one.
    /// </summary>
    /// <param name="source">The source, as probed.</param>
    /// <returns>Whether it does.</returns>
    public bool CarriesCover(SourceAudio source)
        => Convert && Artwork && source?.Artwork is not null && AudioFormats.HoldsArtwork(Format);

    /// <summary>
    ///     A plan to leave the file as it is.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <returns>The plan.</returns>
    public static ConversionPlan Leave(string reason) => new() { Outcome = ConversionOutcomes.Leave, Reason = reason };

    /// <summary>
    ///     A plan to refuse the file: it would need a copy that claims more than it has.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <returns>The plan.</returns>
    public static ConversionPlan Refuse(string reason) => new() { Outcome = ConversionOutcomes.Refuse, Reason = reason };
}

/// <summary>
///     The decision: which files are converted and to what, and the ffmpeg arguments that do it. Pure, so every case
///     is a test rather than a conversion.
/// </summary>
/// <remarks>
///     <para>
///         <b>Never upwards.</b> A copy never has a higher sample rate or bit depth than its source, a lossy source never
///         becomes a lossless format, and a lossy copy of a lossy source is never at a higher bitrate than the source's.
///         Each would make a file that claims more than it has. Where the target cannot play a file without one of
///         these, the file is refused, with the reason, rather than converted; nothing a custom choice or a device
///         profile says can ask for one.
///     </para>
///     <para>
///         A lossy file is re-encoded only when the target cannot play it as it is, since every lossy encode loses
///         something more.
///     </para>
/// </remarks>
public static class ConversionRule
{
    /// <summary>
    ///     How far a copy's length may stray from its source's, in seconds. A resample or a lossy encoder's padding moves
    ///     it by milliseconds; a copy that stopped early or was never finalised is off by far more.
    /// </summary>
    public const double DurationSlack = 1.0;

    /// <summary>
    ///     The highest bitrate MPEG-2 Layer III (an MP3 at 16, 22.05 or 24 kHz) is made at, in kbps.
    /// </summary>
    public const int Mpeg2Layer3MaxBitrate = 160;

    /// <summary>
    ///     The bitrates a lossy copy is made at, in kbps: MPEG-1 Layer III's own steps, used for AAC as well so the two
    ///     read alike.
    /// </summary>
    public static readonly IReadOnlyList<int> LossyBitrates = [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    /// <summary>
    ///     Decides what becomes of a file.
    /// </summary>
    /// <param name="source">The file, as probed.</param>
    /// <param name="target">What files are converted for.</param>
    /// <returns>The plan.</returns>
    public static ConversionPlan Decide(SourceAudio source, ConversionTarget target)
    {
        if (source is null || source.SampleRate <= 0 || source.Channels <= 0)
        {
            return ConversionPlan.Leave("its audio could not be read");
        }

        if (source.Format is null)
        {
            return ConversionPlan.Leave($"its format ({source.Codec}) is not one conversion reads");
        }

        var plan = target.Profile is null ? DecideCustom(source, target) : DecideForDevice(source, target.Profile, target);

        // held here once more, whatever decided: a plan that would claim more than the source has is refused
        var upscale = plan.Convert ? Upscale(plan, source) : null;
        return upscale is null ? plan : ConversionPlan.Refuse(upscale);
    }

    /// <summary>
    ///     Why a plan would claim more than its source has, or null when it would not. The rule itself, kept apart so
    ///     it holds over every way a plan is made.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="source">The source.</param>
    /// <returns>A reason, or null.</returns>
    public static string Upscale(ConversionPlan plan, SourceAudio source)
    {
        if (!source.Lossless && AudioFormats.HasDepth(plan.Format))
        {
            return $"{Name(source.Format)} is lossy, and {Article(Name(plan.Format))} made from it would pass for lossless";
        }

        if (plan.SampleRate > source.SampleRate)
        {
            return $"it would be raised from {Khz(source.SampleRate)} to {Khz(plan.SampleRate)}, which adds nothing but size";
        }

        if (plan.BitDepth is int depth && depth > SourceDepth(source))
        {
            return $"it would be raised from {SourceDepth(source)}-bit to {depth}-bit, which adds nothing but size";
        }

        if (!source.Lossless && plan.Bitrate is int kbps && (source.Bitrate is null || kbps > source.Bitrate))
        {
            return source.Bitrate is null
                ? "its bitrate cannot be read, so a lossy copy could not be held at or below it"
                : $"a {kbps} kbps copy of a {source.Bitrate} kbps file would claim more than it has";
        }

        return null;
    }

    /// <summary>
    ///     The ffmpeg output arguments for a plan: what to take from the source, how to encode it, and the muxer.
    /// </summary>
    /// <param name="plan">The plan; it must convert.</param>
    /// <param name="source">The file, as probed.</param>
    /// <returns>The arguments, to go after the input and before the output path.</returns>
    public static IReadOnlyList<string> Arguments(ConversionPlan plan, SourceAudio source)
    {
        if (!plan.Convert)
        {
            throw new ArgumentException("A plan that does not convert has no arguments", nameof(plan));
        }

        var arguments = new List<string> { "-map", "0:a:0" };

        // the cover by its own index: the first video stream is not always the attached picture
        var cover = plan.CarriesCover(source) ? source.Artwork : null;

        if (cover is not null)
        {
            arguments.AddRange(["-map", $"0:{cover.Index}"]);
        }

        arguments.AddRange(["-map_metadata", plan.Tags ? "0" : "-1", "-threads", "1"]);
        arguments.AddRange(Encoder(plan));
        arguments.AddRange(["-ar", Invariant(plan.SampleRate)]);

        if (plan.Channels != source.Channels)
        {
            arguments.AddRange(["-ac", Invariant(plan.Channels)]);
        }

        if (cover is not null)
        {
            var max = plan.MaxArtwork;
            var tooLarge = max is int limit && (cover.Width > limit || cover.Height > limit);
            var unreadable = cover.Codec is not ("mjpeg" or "png") || (plan.JpegArtworkOnly && cover.Codec != "mjpeg");

            if (tooLarge || unreadable)
            {
                // made again as a JPEG, scaled down to the device's limit where it has one, aspect kept; never up
                var size = Invariant(max ?? Math.Max(cover.Width, cover.Height));
                arguments.AddRange(["-c:v", "mjpeg", "-q:v", "2", "-vf", $"scale='min({size},iw)':'min({size},ih)':force_original_aspect_ratio=decrease"]);
            }
            else
            {
                arguments.AddRange(["-c:v", "copy"]);
            }

            arguments.AddRange(["-disposition:v:0", "attached_pic"]);
        }

        arguments.AddRange(Muxer(plan, carriesId3: plan.Tags || cover is not null));
        return arguments;
    }

    /// <summary>
    ///     Why a finished copy is not to be kept, or null when it is: it must be the format, rate and depth planned, no
    ///     more than its source, and as long as it.
    /// </summary>
    /// <param name="plan">The plan it was made to.</param>
    /// <param name="source">The source, as probed.</param>
    /// <param name="copy">The copy, as probed, or null when it could not be read.</param>
    /// <returns>A reason, or null.</returns>
    public static string Refusal(ConversionPlan plan, SourceAudio source, SourceAudio copy)
    {
        if (copy is null)
        {
            return "the copy cannot be read";
        }

        if (copy.Format != plan.Format)
        {
            return $"the copy is {copy.Format ?? copy.Codec ?? "unknown"}, not {plan.Format}";
        }

        if (copy.SampleRate != plan.SampleRate)
        {
            return $"the copy is at {copy.SampleRate} Hz, not {plan.SampleRate} Hz";
        }

        if (plan.BitDepth is int depth && copy.BitDepth != depth)
        {
            return $"the copy is {copy.BitDepth}-bit, not {depth}-bit";
        }

        if (copy.Lossless && !source.Lossless)
        {
            return "the copy is lossless and its source is not";
        }

        // what the plan promised, checked on the file itself: nothing in it is above its source
        if (copy.SampleRate > source.SampleRate)
        {
            return $"the copy is at {copy.SampleRate} Hz, above its source's {source.SampleRate} Hz";
        }

        // not the bitrate: an AAC encoder's measured average strays a little either side of what it was set to, and the
        // setting, which the plan holds to the source's, is the promise
        if (copy.BitDepth is int copied && copied > SourceDepth(source) && source.Lossless)
        {
            return $"the copy is {copied}-bit, above its source's {SourceDepth(source)}-bit";
        }

        if (copy.Duration is null)
        {
            return "the copy carries no duration -- it did not finish";
        }

        if (source.Duration is double want && Math.Abs(copy.Duration.Value - want) > DurationSlack)
        {
            return $"the copy is {copy.Duration:0.0}s long, its source {want:0.0}s";
        }

        return null;
    }

    /// <summary>
    ///     Audio described in a few words, lossless or lossy always among them.
    /// </summary>
    /// <param name="format">Its format.</param>
    /// <param name="lossless">Whether it is lossless.</param>
    /// <param name="bitDepth">Its bit depth, if lossless.</param>
    /// <param name="bitrate">Its bitrate, if lossy and known.</param>
    /// <param name="sampleRate">Its sample rate.</param>
    /// <param name="floatingPoint">Whether its samples are floating point.</param>
    /// <returns>The words: "AIFF, lossless, 24-bit, 48 kHz", or "MP3, lossy, 320 kbps, 44.1 kHz".</returns>
    public static string Describe(string format, bool lossless, int? bitDepth, int? bitrate, int sampleRate, bool floatingPoint = false)
    {
        var parts = new List<string> { Name(format), lossless ? "lossless" : "lossy" };

        if (lossless && bitDepth is int depth)
        {
            parts.Add(floatingPoint ? $"{depth}-bit float" : $"{depth}-bit");
        }

        if (!lossless && bitrate is int kbps)
        {
            parts.Add($"{kbps} kbps");
        }

        parts.Add(Khz(sampleRate));
        return string.Join(", ", parts);
    }

    /// <summary>
    ///     The highest of <paramref name="allowed"/> at or below <paramref name="value"/>, or null when every one is
    ///     above it: a copy may come down to what its target takes, never up.
    /// </summary>
    /// <param name="value">The source's value.</param>
    /// <param name="allowed">The values allowed.</param>
    /// <returns>The value to use, or null.</returns>
    public static int? HighestAtMost(int value, IEnumerable<int> allowed)
    {
        var below = allowed.Where(a => a <= value).ToList();
        return below.Count > 0 ? below.Max() : null;
    }

    private static ConversionPlan DecideForDevice(SourceAudio source, DeviceProfile profile, ConversionTarget target)
    {
        var playing = profile.Playing(source.Format);

        if (playing is not null && playing.Takes(source, profile.MaxChannels))
        {
            return ConversionPlan.Leave($"{profile.Label} plays it as it is");
        }

        // the format it already is, where the device plays that format and only the rate, depth, bitrate or channels
        // are out of reach; otherwise the device's own choice for a lossless or a lossy file. a lossy file's choice is
        // lossy, so it never becomes a lossless one
        var format = playing is not null && AudioFormats.Writable.Contains(source.Format)
            ? source.Format
            : source.Lossless ? profile.LosslessTarget : profile.LossyTarget;

        var why = playing is null
            ? $"{profile.Label} does not play {Name(source.Format)}"
            : $"{profile.Label} plays {Name(source.Format)} only at {Limits(playing, profile)}";

        // within what the device plays and what the encoder writes: a device with no stated limit still gets an MP3 at
        // a rate MP3 has, and a FLAC at a depth ffmpeg's encoder makes
        var into = profile.Playing(format);
        var rates = into.SampleRates ?? AudioFormats.RatesOf(format);
        var cap = Math.Min(target.Bitrate, into.MaxBitrate ?? target.Bitrate);

        return Shape(source, target, format, rates, into.BitDepths, cap, why, $"for {profile.Label}") with
        {
            Channels = Math.Min(source.Channels, profile.MaxChannels),
            MaxArtwork = profile.MaxArtwork,
            JpegArtworkOnly = profile.JpegArtworkOnly,
            Id3Version = profile.Id3Version,
        };
    }

    private static ConversionPlan DecideCustom(SourceAudio source, ConversionTarget target)
    {
        // each format by its own rule; a format in none is left as it is
        var rule = target.RuleFor(source.Format);

        if (rule is null)
        {
            return ConversionPlan.Leave($"{Name(source.Format)} is not one of the formats conversion applies to");
        }

        var format = rule.Format;

        // a rate or depth asked for is a ceiling, as a bitrate is: a source above it comes down to it, and one at or
        // below it keeps its own, so a selection of 96 and 44.1 kHz files asked for 48 kHz becomes 48 and 44.1. the
        // rates and depths the format takes are held to the ceiling, and Shape takes the highest of them at or below
        // the source's, which never raises anything
        var rates = AudioFormats.RatesOf(format);

        if (rule.SampleRate is int ceiling)
        {
            rates = rates is not null
                ? rates.Where(r => r <= ceiling).ToList()
                : source.SampleRate > ceiling ? [ceiling] : null;
        }

        IReadOnlyList<int> depths = rule.BitDepth is int deepest ? AudioFormats.DepthsOf(format).Where(d => d <= deepest).ToList() : null;
        var plan = Shape(source, target, format, rates, depths, rule.Bitrate,$"{Name(source.Format)} is converted to {Name(format)}", "to " + Name(format));

        if (!plan.Convert)
        {
            return plan;
        }

        // a file already what was asked for is not made again, and a lossy one already within the bitrate asked for is
        // not re-encoded: the same audio under a second name helps nobody, and a second lossy encode loses more
        var same = format == source.Format && plan.SampleRate == source.SampleRate && plan.Channels == source.Channels
            && (source.Lossless
                ? plan.BitDepth == source.BitDepth && !source.FloatingPoint
                : source.Bitrate is int kbps && kbps <= rule.Bitrate);

        return same ? ConversionPlan.Leave($"it is already {AudioSummary.Of(source).Description}") : plan;
    }

    /// <summary>
    ///     The plan for a copy in <paramref name="format"/>, or the refusal where the copy could only be made by raising
    ///     something.
    /// </summary>
    private static ConversionPlan Shape(SourceAudio source, ConversionTarget target, string format, IReadOnlyList<int> rates, IReadOnlyList<int> depths, int bitrateCap, string why, string purpose)
    {
        if (!source.Lossless && AudioFormats.HasDepth(format))
        {
            return ConversionPlan.Refuse($"{Name(source.Format)} is lossy, and {Article(Name(format))} made from it would pass for lossless");
        }

        int? rate = rates is null ? source.SampleRate : HighestAtMost(source.SampleRate, rates);

        if (rate is null)
        {
            return ConversionPlan.Refuse($"{Name(format)} {purpose} is made at {string.Join("/", rates.Select(Khz))} only, all above its own {Khz(source.SampleRate)}; a copy is never raised");
        }

        int? depth = null;

        if (AudioFormats.HasDepth(format))
        {
            var takes = AudioFormats.DepthsOf(format).Where(d => depths?.Contains(d) ?? true).ToList();
            depth = HighestAtMost(SourceDepth(source), takes);

            if (depth is null)
            {
                return ConversionPlan.Refuse($"{Name(format)} {purpose} is made at {string.Join("/", takes)}-bit only, above its own {SourceDepth(source)}-bit; a copy is never raised");
            }
        }

        int? bitrate = null;

        if (AudioFormats.IsLossy(format))
        {
            // a lossy source's own bitrate is a ceiling too: a copy is never at more than it had
            if (!source.Lossless && source.Bitrate is null)
            {
                return ConversionPlan.Refuse("its bitrate cannot be read, so a lossy copy could not be held at or below it");
            }

            var ceiling = source.Lossless ? bitrateCap : Math.Min(bitrateCap, source.Bitrate.Value);

            // an MP3 below 32 kHz is MPEG-2 Layer III, which goes no higher than 160 kbps
            if (format == AudioFormats.Mp3 && rate < 32000)
            {
                ceiling = Math.Min(ceiling, Mpeg2Layer3MaxBitrate);
            }

            bitrate = HighestAtMost(ceiling, LossyBitrates);

            if (bitrate is null)
            {
                return ConversionPlan.Refuse($"its {source.Bitrate} kbps is below the lowest bitrate a copy is made at");
            }
        }

        return new ConversionPlan
        {
            Outcome = ConversionOutcomes.Convert,
            Reason = why,
            Format = format,
            SampleRate = rate.Value,
            BitDepth = depth,
            Bitrate = bitrate,
            Channels = source.Channels,
            Tags = target.Tags,
            Artwork = target.Artwork,
        };
    }

    // a lossless source's depth, a floating-point one counted as the integer depth below it (24 for 32-bit float);
    // a lossy source has none, and is never given one, since it never becomes a lossless format
    private static int SourceDepth(SourceAudio source)
        => source.FloatingPoint ? Math.Min(24, source.BitDepth ?? 24) : source.BitDepth ?? 16;

    private static IEnumerable<string> Encoder(ConversionPlan plan)
    {
        var depth = plan.BitDepth ?? 16;

        return plan.Format switch
        {
            AudioFormats.Aiff => ["-c:a", $"pcm_s{depth}be"],
            AudioFormats.Wav => ["-c:a", $"pcm_s{depth}le"],
            AudioFormats.Flac => depth > 16 ? ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"] : ["-c:a", "flac", "-sample_fmt", "s16"],
            AudioFormats.Alac => ["-c:a", "alac", "-sample_fmt", depth > 16 ? "s32p" : "s16p"],
            AudioFormats.Mp3 => ["-c:a", "libmp3lame", "-b:a", $"{plan.Bitrate}k"],
            AudioFormats.Aac => ["-c:a", "aac", "-b:a", $"{plan.Bitrate}k"],
            _ => throw new ArgumentException($"'{plan.Format}' is not a format a copy is written in"),
        };
    }

    private static IEnumerable<string> Muxer(ConversionPlan plan, bool carriesId3)
    {
        var id3 = Invariant(plan.Id3Version);

        return plan.Format switch
        {
            AudioFormats.Aiff => carriesId3 ? ["-write_id3v2", "1", "-id3v2_version", id3, "-f", "aiff"] : ["-f", "aiff"],
            AudioFormats.Wav => ["-f", "wav"],
            AudioFormats.Flac => ["-f", "flac"],
            AudioFormats.Alac or AudioFormats.Aac => ["-f", "ipod"],
            AudioFormats.Mp3 => ["-id3v2_version", id3, "-write_id3v1", "0", "-f", "mp3"],
            _ => throw new ArgumentException($"'{plan.Format}' is not a format a copy is written in"),
        };
    }

    private static string Limits(PlayableFormat playing, DeviceProfile profile)
    {
        var parts = new List<string>();

        if (playing.SampleRates is not null)
        {
            parts.Add(string.Join("/", playing.SampleRates.Select(r => (r / 1000d).ToString("0.###", CultureInfo.InvariantCulture))) + " kHz");
        }

        if (playing.BitDepths is not null && AudioFormats.HasDepth(playing.Format))
        {
            parts.Add(string.Join("/", playing.BitDepths) + "-bit");
        }

        if (playing.MinBitrate is int least && playing.MaxBitrate is int most)
        {
            parts.Add($"{least} to {most} kbps");
        }
        else if (playing.MaxBitrate is int kbps)
        {
            parts.Add($"up to {kbps} kbps");
        }

        parts.Add(profile.MaxChannels == 1 ? "mono" : $"up to {profile.MaxChannels} channels");
        return string.Join(", ", parts);
    }

    private static string Khz(int rate) => (rate / 1000d).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";

    // the format names are read letter by letter or as a word, and both AIFF and ALAC begin with a vowel sound
    private static string Article(string name) => ("AEIOU".Contains(name[0], StringComparison.Ordinal) ? "an " : "a ") + name;

    internal static string Name(string format) => format switch
    {
        AudioFormats.Alac => "ALAC",
        AudioFormats.WavPack => "WavPack",
        null => "unknown",
        _ => format.ToUpperInvariant(),
    };

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
