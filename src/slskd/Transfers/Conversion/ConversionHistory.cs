// <copyright file="ConversionHistory.cs" company="Robert S.">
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
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Serilog;

/// <summary>
///     How the target of a conversion was chosen.
/// </summary>
public static class ConversionChoices
{
    /// <summary>A device profile, configured or chosen in the dialog.</summary>
    public const string Profile = "profile";

    /// <summary>The configured rule for the file's format.</summary>
    public const string Rule = "rule";

    /// <summary>An exact format, chosen in the dialog.</summary>
    public const string Format = "format";
}

/// <summary>
///     What a step of a download's conversion history made.
/// </summary>
public static class ConversionKinds
{
    /// <summary>A copy that took the place of the download's file, which is gone.</summary>
    public const string Replace = "replace";

    /// <summary>A copy beside the download's file, or in a folder of its own, the original kept.</summary>
    public const string Copy = "copy";
}

/// <summary>
///     One file in a step of a download's conversion history, as ffprobe read it.
/// </summary>
/// <param name="Name">The file's name, without its folder.</param>
/// <param name="Size">Its size in bytes, where ffprobe says.</param>
/// <param name="Container">The container, as ffprobe names it.</param>
/// <param name="Codec">The audio codec, as ffprobe names it.</param>
/// <param name="Format">The format, as conversion names it (<c>flac</c>, <c>alac</c>, <c>aiff</c>).</param>
/// <param name="Lossless">Whether its audio is lossless.</param>
/// <param name="SampleRate">The sample rate, in Hz.</param>
/// <param name="BitDepth">The bit depth of lossless audio, or null.</param>
/// <param name="FloatingPoint">Whether the samples are floating point.</param>
/// <param name="Bitrate">The bitrate in kbps: the audio stream's, or the container's where the stream gives none.</param>
/// <param name="Channels">The number of channels.</param>
/// <param name="Duration">The length in seconds, where ffprobe says.</param>
public record ConversionHistoryFile(
    string Name,
    long? Size,
    string Container,
    string Codec,
    string Format,
    bool Lossless,
    int SampleRate,
    int? BitDepth,
    bool FloatingPoint,
    int? Bitrate,
    int Channels,
    double? Duration)
{
    /// <summary>
    ///     The file, from its name and its probe.
    /// </summary>
    /// <param name="name">The file's name.</param>
    /// <param name="audio">Its audio, as probed.</param>
    /// <returns>The file.</returns>
    public static ConversionHistoryFile Of(string name, SourceAudio audio) => new(
        name,
        audio?.Size,
        audio?.Container,
        audio?.Codec,
        audio?.Format ?? audio?.Codec ?? "unknown",
        audio?.Lossless ?? false,
        audio?.SampleRate ?? 0,
        audio?.BitDepth,
        audio?.FloatingPoint ?? false,
        audio?.Bitrate ?? audio?.ContainerBitrate,
        audio?.Channels ?? 0,
        audio?.Duration);
}

/// <summary>
///     What a conversion was made for: how its target was chosen, and the target's settings for the file.
/// </summary>
/// <param name="Chosen">How the target was chosen, one of <see cref="ConversionChoices"/>.</param>
/// <param name="Name">Which: the profile's label, or the rule in words ("FLAC, WAV to AIFF"); null for a format.</param>
/// <param name="Profile">The profile's name, for a profile; null otherwise.</param>
/// <param name="Format">The format written.</param>
/// <param name="SampleRate">The sample-rate ceiling, in Hz, or null for none.</param>
/// <param name="BitDepth">The bit-depth ceiling, or null for none and for a lossy format.</param>
/// <param name="Bitrate">The bitrate ceiling in kbps, for a lossy format; null for a lossless one.</param>
/// <param name="Tags">Whether tags were carried over.</param>
/// <param name="Artwork">Whether the cover was carried over.</param>
public record ConversionHistoryTarget(
    string Chosen,
    string Name,
    string Profile,
    string Format,
    int? SampleRate,
    int? BitDepth,
    int? Bitrate,
    bool Tags,
    bool Artwork)
{
    /// <summary>
    ///     The target a file was converted for, as its plan resolved it.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="source">The file converted.</param>
    /// <param name="plan">The plan made for it.</param>
    /// <returns>The target.</returns>
    public static ConversionHistoryTarget Of(ConversionTarget target, SourceAudio source, ConversionPlan plan)
    {
        var lossless = AudioFormats.HasDepth(plan.Format);

        if (target.Profile is DeviceProfile profile)
        {
            // the device's own limits in the format it is written in, as DecideForDevice holds the copy to them
            var into = profile.Playing(plan.Format);
            int? rate = into?.SampleRates is { Count: > 0 } rates ? rates.Max() : null;
            int? depth = lossless && into?.BitDepths is { Count: > 0 } depths ? depths.Max() : null;
            int? kbps = lossless ? null : Math.Min(target.Bitrate, into?.MaxBitrate ?? target.Bitrate);

            return new(ConversionChoices.Profile, profile.Label, profile.Name, plan.Format, rate, depth, kbps, plan.Tags, plan.Artwork);
        }

        // a target with no rules of its own is a format chosen for the request (ConversionTarget.FromRequest)
        var rule = target.RuleFor(source.Format);
        var chosen = target.Rules is null ? ConversionChoices.Format : ConversionChoices.Rule;
        var words = chosen == ConversionChoices.Rule && rule is not null
            ? $"{string.Join(", ", rule.From.Select(ConversionRule.Name))} to {ConversionRule.Name(rule.Format)}"
            : null;

        return new(
            chosen,
            words,
            null,
            plan.Format,
            rule?.SampleRate,
            lossless ? rule?.BitDepth : null,
            lossless ? null : rule?.Bitrate,
            plan.Tags,
            plan.Artwork);
    }
}

/// <summary>
///     One step of a download's conversion history: a conversion that replaced the download's file, or made a copy of
///     it and kept it.
/// </summary>
/// <param name="At">When.</param>
/// <param name="Target">What it was converted for.</param>
/// <param name="From">
///     The file converted: for a replacement, the file it replaced (the first replacement's is what was downloaded);
///     for a copy, the download's file as it was then.
/// </param>
/// <param name="To">The file made.</param>
public record ConversionHistoryStep(DateTime At, ConversionHistoryTarget Target, ConversionHistoryFile From, ConversionHistoryFile To)
{
    /// <summary>
    ///     Gets the step's id, once it is recorded: what a copy is fetched by.
    /// </summary>
    public long Id { get; init; }

    /// <summary>
    ///     Gets what it made, one of <see cref="ConversionKinds"/>.
    /// </summary>
    public string Kind { get; init; } = ConversionKinds.Replace;

    /// <summary>
    ///     Gets a copy's path on the server; null for a replacement, whose file is the download's own.
    /// </summary>
    public string Path { get; init; }

    /// <summary>
    ///     Gets whether a copy's file is still there, as the list found it when it was served; null for a replacement.
    /// </summary>
    public bool? Exists { get; init; }
}

/// <summary>
///     A conversion that replaced a download's file, as the <c>ConversionSteps</c> table holds it: a row per step, with
///     the target and the two files each a JSON document in a column of its own.
/// </summary>
public class ConversionStep
{
    /// <summary>
    ///     Gets or sets the step's id, which also orders a download's steps.
    /// </summary>
    [Key]
    public long Id { get; set; }

    /// <summary>
    ///     Gets or sets the download's id.
    /// </summary>
    public Guid TransferId { get; set; }

    /// <summary>
    ///     Gets or sets when the file was converted.
    /// </summary>
    public DateTime ConvertedAt { get; set; }

    /// <summary>
    ///     Gets or sets what it made, one of <see cref="ConversionKinds"/>.
    /// </summary>
    [Required]
    public string Kind { get; set; } = ConversionKinds.Replace;

    /// <summary>
    ///     Gets or sets a copy's path on the server; null for a replacement.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    ///     Gets or sets what it was converted for (column <c>Target</c>).
    /// </summary>
    [Required]
    public ConversionHistoryTarget Target { get; set; }

    /// <summary>
    ///     Gets or sets the file converted (column <c>FromFile</c>).
    /// </summary>
    [Required]
    public ConversionHistoryFile From { get; set; }

    /// <summary>
    ///     Gets or sets the file it became (column <c>ToFile</c>).
    /// </summary>
    [Required]
    public ConversionHistoryFile To { get; set; }

    /// <summary>
    ///     The step as the API gives it.
    /// </summary>
    /// <returns>The step.</returns>
    public ConversionHistoryStep ToStep() => new(ConvertedAt, Target, From, To) { Id = Id, Kind = Kind, Path = Path };
}

/// <summary>
///     The conversions that replaced each download's file or made a copy of it, kept in the transfers database so they
///     outlive a restart.
/// </summary>
/// <remarks>
///     <c>original: replace</c> records a replacement: the download's file is the copy now. A copy kept beside its
///     original (<c>keep</c>, or a replace or remove whose original could not be deleted) records a copy, with its path,
///     so the page can find it again. <c>remove</c> records nothing: the record still names the deleted original, which
///     its row already marks as missing. A download's steps go when the download is removed; its copies' files never
///     do, being the user's own.
/// </remarks>
public class ConversionHistory
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ConversionHistory"/> class.
    /// </summary>
    /// <param name="contextFactory">The transfers database.</param>
    public ConversionHistory(IDbContextFactory<TransfersDbContext> contextFactory)
    {
        ContextFactory = contextFactory;
    }

    private IDbContextFactory<TransfersDbContext> ContextFactory { get; }
    private ILogger Log { get; } = Serilog.Log.ForContext<ConversionHistory>();

    /// <summary>
    ///     Deletes the steps of every download that is removed, or no longer there at all.
    /// </summary>
    /// <param name="context">The transfers database, open.</param>
    /// <returns>The number of steps deleted.</returns>
    public static int DropRemoved(TransfersDbContext context)
        => context.ConversionSteps
            .Where(s => !context.Transfers.Any(t => t.Id == s.TransferId && !t.Removed))
            .ExecuteDelete();

    /// <summary>
    ///     Records a conversion of a download's file: a replacement or a copy.
    /// </summary>
    /// <param name="download">The download's id.</param>
    /// <param name="step">The step.</param>
    /// <returns>The step's id.</returns>
    public virtual long Record(Guid download, ConversionHistoryStep step)
    {
        using var context = ContextFactory.CreateDbContext();

        var row = new ConversionStep
        {
            TransferId = download,
            ConvertedAt = step.At,
            Kind = step.Kind,
            Path = step.Kind == ConversionKinds.Copy ? step.Path : null,
            Target = step.Target,
            From = step.From,
            To = step.To,
        };

        context.ConversionSteps.Add(row);
        context.SaveChanges();
        Log.Debug("Recorded a {Kind} of download {Id}: {To}", step.Kind, download, step.To.Name);

        return row.Id;
    }

    /// <summary>
    ///     A download's recorded copy, by its step's id, or null where the download has no such copy.
    /// </summary>
    /// <param name="download">The download's id.</param>
    /// <param name="step">The step's id.</param>
    /// <returns>The copy's step, or null.</returns>
    public virtual ConversionHistoryStep CopyOf(Guid download, long step)
    {
        using var context = ContextFactory.CreateDbContext();

        return context.ConversionSteps
            .AsNoTracking()
            .Where(s => s.Id == step && s.TransferId == download && s.Kind == ConversionKinds.Copy)
            .AsEnumerable()
            .Select(s => s.ToStep())
            .FirstOrDefault();
    }

    /// <summary>
    ///     The history of each of <paramref name="downloads"/> that has one, in one query.
    /// </summary>
    /// <param name="downloads">The downloads' ids.</param>
    /// <returns>The steps, oldest first, by download. A download never replaced is left out.</returns>
    public virtual IReadOnlyDictionary<Guid, IReadOnlyList<ConversionHistoryStep>> Of(IEnumerable<Guid> downloads)
    {
        var ids = downloads.Distinct().ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ConversionHistoryStep>>();
        }

        using var context = ContextFactory.CreateDbContext();

        return context.ConversionSteps
            .AsNoTracking()
            .Where(s => ids.Contains(s.TransferId))
            .OrderBy(s => s.Id)
            .AsEnumerable()
            .GroupBy(s => s.TransferId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ConversionHistoryStep>)g.Select(s => s.ToStep()).ToList());
    }
}
