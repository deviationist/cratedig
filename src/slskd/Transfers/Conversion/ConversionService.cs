// <copyright file="ConversionService.cs" company="Robert S.">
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

using Microsoft.Extensions.Options;

namespace slskd.Transfers.Conversion;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Serilog;
using slskd.Events;
using slskd.Files;
using slskd.Player;
using slskd.Transfers.Downloads;

/// <summary>
///     The states a download's conversion goes through, as the API names them.
/// </summary>
public static class ConversionStates
{
    /// <summary>Waiting for the conversion before it to finish.</summary>
    public const string Queued = "queued";

    /// <summary>Being probed, decided and converted.</summary>
    public const string Converting = "converting";

    /// <summary>Converted, the copy checked, and the original dealt with as configured.</summary>
    public const string Done = "done";

    /// <summary>Left as it is: the target plays it, or the rule does not apply to it.</summary>
    public const string Left = "left";

    /// <summary>
    ///     Not converted although the target cannot play it: the only copy it could play would claim more than the
    ///     source has. The original is untouched.
    /// </summary>
    public const string Refused = "refused";

    /// <summary>Not converted, for the reason given; the original is untouched.</summary>
    public const string Failed = "failed";
}

/// <summary>
///     Where a download's conversion stands, as its row reports it.
/// </summary>
public record ConversionStatus
{
    /// <summary>
    ///     Gets the state, one of <see cref="ConversionStates"/>.
    /// </summary>
    public string State { get; init; }

    /// <summary>
    ///     Gets what happened, in words: the copy made, why the file was left, or why it failed.
    /// </summary>
    public string Message { get; init; }

    /// <summary>
    ///     Gets the copy's path, once it is made.
    /// </summary>
    public string Output { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the conversion was started by the rule run as downloads finish, rather than
    ///     asked for.
    /// </summary>
    public bool Automatic { get; init; }

    /// <summary>
    ///     Gets when it reached this state.
    /// </summary>
    public DateTime At { get; init; }

    /// <summary>
    ///     Gets when the conversion started, that is when the state became converting; null until it has.
    /// </summary>
    public DateTime? StartedAt { get; init; }

    /// <summary>
    ///     Gets when the conversion ended, that is when the state became done or failed; null until it has.
    /// </summary>
    public DateTime? EndedAt { get; init; }

    /// <summary>
    ///     Gets the source as it was probed, lossless or lossy, once it has been.
    /// </summary>
    public AudioSummary Source { get; init; }

    /// <summary>
    ///     Gets the copy, lossless or lossy, once there is one, or the copy planned while it is being made.
    /// </summary>
    public AudioSummary Copy { get; init; }

    /// <summary>
    ///     Gets how far the copy has got, from 0 to 1, while it is being made and the source's length is known; null
    ///     otherwise.
    /// </summary>
    public double? Progress { get; init; }
}

/// <summary>
///     A download that will not be converted, and why.
/// </summary>
/// <param name="Id">The download's id.</param>
/// <param name="Reason">Why, in words that follow its name.</param>
public record ConversionRefusal(Guid Id, string Reason);

/// <summary>
///     What converting a download would do, asked before it is done: its source, lossless or lossy, and the copy it
///     would get, or why it would get none.
/// </summary>
/// <param name="Id">The download's id.</param>
/// <param name="Outcome">One of <see cref="ConversionOutcomes"/>, or null where the download cannot be converted at all.</param>
/// <param name="Reason">Why: what the decision rests on, or why the download cannot be converted.</param>
/// <param name="Source">The source, or null where it could not be probed.</param>
/// <param name="Copy">The copy it would get, or null where it would get none.</param>
public record ConversionPreview(Guid Id, string Outcome, string Reason, AudioSummary Source, AudioSummary Copy)
{
    /// <summary>
    ///     The copy's file name, where it would be converted: the original's with the copy's extension, or with
    ///     " (converted)" added where that is taken, as <see cref="ConversionService.Place(string, string, string, System.Func{string, bool})"/> chooses it.
    /// </summary>
    public string CopyName { get; init; }
}

/// <summary>
///     A copy made for another feature by <see cref="ConversionService.ConvertCopyAsync"/>.
/// </summary>
/// <param name="Outcome">One of <see cref="ConversionOutcomes"/>: converted, left as it is, or refused.</param>
/// <param name="Path">The copy's path, where one was made; null otherwise.</param>
/// <param name="Reason">What was done, or why not, in words.</param>
public record ConvertedCopy(string Outcome, string Path, string Reason);

/// <summary>
///     Converts finished downloads with ffmpeg: one at a time, at the lowest priority, each copy checked before the
///     original is touched.
/// </summary>
/// <remarks>
///     <para>
///         A download is named by its id and its file is the one it recorded, resolved as the player resolves it
///         (<see cref="PlayableFile"/>), so no caller ever names a path. The copy is written under a hidden name beside
///         where it will go, probed, and only renamed into place once it is the format, rate and depth planned and as
///         long as its source; only then is the original kept, replaced or removed.
///     </para>
///     <para>
///         Where each download stands is held in memory, for the downloads list to carry on its rows: a restart forgets
///         it, and the copies it made stay where they are. Each copy made is also recorded in the download's history
///         (<see cref="ConversionHistory"/>), which a restart keeps: one that replaced the download's file, or one kept
///         beside it with its path.
///     </para>
/// </remarks>
public class ConversionService
{
    // 1 once the queue's worker has been started, which is on the first download queued
    private int started;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ConversionService"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    /// <param name="downloadService">The downloads.</param>
    /// <param name="fileService">The file service, which deletes only inside slskd's own directories.</param>
    /// <param name="tool">ffmpeg and ffprobe.</param>
    /// <param name="eventBus">The event bus, for the rule run as downloads finish.</param>
    /// <param name="playerService">The player, whose cached copies of a deleted original are dropped with it.</param>
    /// <param name="availability">The cache of which downloads still have their file.</param>
    /// <param name="history">Where each conversion that replaces a download's file is recorded.</param>
    /// <param name="files">The files that are not downloads registered to be converted.</param>
    public ConversionService(
        IOptionsMonitor<Options> optionsMonitor,
        IDownloadService downloadService,
        FileService fileService,
        IConversionTool tool,
        EventBus eventBus = null,
        PlayerService playerService = null,
        DownloadFileAvailability availability = null,
        ConversionHistory history = null,
        ConversionFiles files = null)
    {
        OptionsMonitor = optionsMonitor;
        Downloads = downloadService;
        Files = fileService;
        Tool = tool;
        Player = playerService;
        Availability = availability;
        History = history;
        Others = files;

        eventBus?.Subscribe<DownloadFileCompleteEvent>(nameof(ConversionService), OnDownloadComplete);
    }

    /// <summary>
    ///     Gets a value indicating whether conversion is on.
    /// </summary>
    public bool Enabled => !Program.IsRelayAgent && OptionsMonitor.CurrentValue.Transfers.Conversion.Enabled;

    /// <summary>
    ///     Gets a value indicating whether files that are not downloads can be converted (by the id
    ///     <see cref="ConversionFiles"/> gave them).
    /// </summary>
    public bool FilesEnabled => Enabled && Others is not null && OptionsMonitor.CurrentValue.Transfers.Conversion.Files;

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private IDownloadService Downloads { get; }
    private FileService Files { get; }
    private IConversionTool Tool { get; }
    private PlayerService Player { get; }
    private DownloadFileAvailability Availability { get; }
    private ConversionHistory History { get; }
    private ConversionFiles Others { get; }
    private ConcurrentDictionary<Guid, ConversionStatus> Statuses { get; } = new();
    private Channel<Queued> Queue { get; } = Channel.CreateUnbounded<Queued>(new UnboundedChannelOptions { SingleReader = true });
    private object QueueLock { get; } = new();

    // one ffmpeg conversion at a time, whether the queue's or another feature's (ConvertCopyAsync)
    private SemaphoreSlim ToolGate { get; } = new(1, 1);
    private ILogger Log { get; } = Serilog.Log.ForContext<ConversionService>();

    /// <summary>
    ///     Where a copy goes: beside the original, or in the same subfolders under a folder of its own, under the
    ///     original's name with the copy's extension -- or, where that is taken, with " (converted)" added.
    /// </summary>
    /// <param name="recorded">The original's path, as the download recorded it.</param>
    /// <param name="downloads">The downloads directory, as configured.</param>
    /// <param name="options">The conversion options.</param>
    /// <param name="extension">The copy's extension, with its dot.</param>
    /// <param name="exists">Whether a path is taken.</param>
    /// <returns>The copy's path.</returns>
    public static string Place(string recorded, string downloads, Options.TransfersOptions.ConversionOptions options, string extension, Func<string, bool> exists)
    {
        var folder = Path.GetDirectoryName(recorded);

        if (options.Destination == "folder")
        {
            // the same subfolders, so a peer's album folder arrives as one folder rather than loose files
            var relative = Path.GetRelativePath(Path.TrimEndingDirectorySeparator(downloads), folder);
            folder = relative == "." ? options.Directory : FileSafety.CombineSafely(options.Directory, relative);
        }

        return Place(recorded, folder, extension, exists);
    }

    /// <summary>
    ///     Where a copy goes in a folder: under the original's name with the copy's extension, or, where that is taken,
    ///     with " (converted)" added.
    /// </summary>
    /// <param name="recorded">The original's path.</param>
    /// <param name="folder">The folder the copy goes in.</param>
    /// <param name="extension">The copy's extension, with its dot.</param>
    /// <param name="exists">Whether a path is taken.</param>
    /// <returns>The copy's path.</returns>
    public static string Place(string recorded, string folder, string extension, Func<string, bool> exists)
    {
        var stem = Path.GetFileNameWithoutExtension(recorded);
        var candidate = Path.Combine(folder, stem + extension);

        // the original itself counts as taken: a FLAC made again at another rate is a second FLAC, not the first one
        // written over before it is checked
        for (var n = 1; exists(candidate) || string.Equals(candidate, recorded, StringComparison.OrdinalIgnoreCase); n++)
        {
            candidate = Path.Combine(folder, n == 1 ? $"{stem} (converted){extension}" : $"{stem} (converted {n}){extension}");
        }

        return candidate;
    }

    /// <summary>
    ///     Where a download's conversion stands, or null when none has been asked for since slskd started.
    /// </summary>
    /// <param name="id">The download's id.</param>
    /// <returns>The status, or null.</returns>
    public ConversionStatus StatusOf(Guid id) => Statuses.TryGetValue(id, out var status) ? status : null;

    /// <summary>
    ///     Forgets the files that are not downloads whose conversion has ended, and their statuses: the list of what
    ///     was converted, cleared. Those waiting or converting, and those never asked about, stay.
    /// </summary>
    /// <returns>How many were forgotten.</returns>
    public int ForgetEndedFiles()
    {
        if (Others is null)
        {
            return 0;
        }

        var gone = Others.Forget(file => StatusOf(file.Id)?.State is { } state
            && state is not (ConversionStates.Queued or ConversionStates.Converting));

        foreach (var file in gone)
        {
            Statuses.TryRemove(file.Id, out _);
        }

        return gone.Count;
    }

    /// <summary>
    ///     The target a request asks for, checked, or the configured one when it asks for none.
    /// </summary>
    /// <param name="request">The target asked for, or null.</param>
    /// <param name="problem">What is wrong with it, when something is.</param>
    /// <returns>The target, or null when there is a problem.</returns>
    public ConversionTarget TargetFor(ConversionTargetRequest request, out string problem)
        => ConversionTarget.FromRequest(request, OptionsMonitor.CurrentValue.Transfers.Conversion, out problem);

    /// <summary>
    ///     Queues downloads for conversion, each once: one already queued or converting is not queued again.
    /// </summary>
    /// <param name="ids">The downloads.</param>
    /// <param name="automatic">True when the rule run as downloads finish asks, rather than someone.</param>
    /// <param name="target">What they are converted for, or null for the configured target, read when each one's turn comes.</param>
    /// <param name="directory">
    ///     For files that are not downloads: the folder their copies go in, or null for beside each one. Not used for
    ///     downloads, whose copies go where the options say.
    /// </param>
    /// <returns>The downloads queued, and those refused with why.</returns>
    public (List<Guid> Queued, List<ConversionRefusal> Refused) Enqueue(IEnumerable<Guid> ids, bool automatic = false, ConversionTarget target = null, string directory = null)
    {
        var queued = new List<Guid>();
        var refused = new List<ConversionRefusal>();

        foreach (var id in ids.Distinct())
        {
            var why = WhyNot(id, out _, out _, out _);

            if (why is not null)
            {
                refused.Add(new ConversionRefusal(id, why));
                continue;
            }

            lock (QueueLock)
            {
                if (StatusOf(id)?.State is not (ConversionStates.Queued or ConversionStates.Converting))
                {
                    Statuses[id] = new ConversionStatus
                    {
                        State = ConversionStates.Queued,
                        Message = "waiting for the conversion before it",
                        Automatic = automatic,
                        At = DateTime.UtcNow,
                    };

                    Queue.Writer.TryWrite(new Queued(id, target, directory));
                }
            }

            queued.Add(id);
        }

        if (queued.Count > 0 && Interlocked.Exchange(ref started, 1) == 0)
        {
            _ = Task.Run(WorkAsync);
        }

        return (queued, refused);
    }

    /// <summary>
    ///     Converts one download now: probes its file, decides, converts, checks the copy, and deals with the original.
    /// </summary>
    /// <remarks>
    ///     The queue's one step, and so never run twice at once by it. Everything about the download is looked up again
    ///     here rather than when it was queued: its file may have gone, or the options changed, while it waited.
    /// </remarks>
    /// <param name="id">The download's id.</param>
    /// <param name="target">What it is converted for, or null for the configured target as it is now.</param>
    /// <param name="directory">For a file that is not a download: the folder its copy goes in, or null for beside it.</param>
    /// <param name="cancellationToken">A token to cancel the conversion.</param>
    /// <returns>Where it ended.</returns>
    public async Task<ConversionStatus> ConvertAsync(Guid id, ConversionTarget target = null, string directory = null, CancellationToken cancellationToken = default)
    {
        var automatic = StatusOf(id)?.Automatic ?? false;
        var why = WhyNot(id, out var download, out var file, out var original);

        if (why is not null)
        {
            return Set(id, new ConversionStatus { State = ConversionStates.Failed, Message = why, Automatic = automatic });
        }

        var options = OptionsMonitor.CurrentValue;
        var conversion = options.Transfers.Conversion;
        var status = Set(id, new ConversionStatus { State = ConversionStates.Converting, Message = "converting", Automatic = automatic });

        try
        {
            var source = SourceAudio.Parse(await Tool.ProbeAsync(file.FullName, cancellationToken));
            target ??= ConversionTarget.Of(conversion);
            var plan = ConversionRule.Decide(source, target);

            status = Set(id, status with { Source = AudioSummary.Of(source), Copy = plan.CopyOf(source) });

            if (plan.Outcome == ConversionOutcomes.Leave)
            {
                return Set(id, status with { State = ConversionStates.Left, Message = $"left as it is: {plan.Reason}" });
            }

            if (plan.Outcome == ConversionOutcomes.Refuse)
            {
                return Set(id, status with { State = ConversionStates.Refused, Message = $"not converted: {plan.Reason}" });
            }

            var destination = PlaceFor(download, original, directory, plan.Extension);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(destination));

            var staged = Path.Combine(Path.GetDirectoryName(destination), $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.part{plan.Extension}");
            SourceAudio made;

            try
            {
                // how far it has got, from ffmpeg's progress against the source's length, in whole percent: the
                // status changes as often as a page could show it, not at every block ffmpeg writes
                var shown = -1;

                void Reached(double seconds)
                {
                    if (source.Duration is not > 0)
                    {
                        return;
                    }

                    var part = Math.Clamp(seconds / source.Duration.Value, 0, 1);
                    var percent = (int)(part * 100);

                    if (percent != shown)
                    {
                        shown = percent;
                        Set(id, status with { Progress = part });
                    }
                }

                await Tool.ConvertAsync(file.FullName, staged, ConversionRule.Arguments(plan, source), Reached, cancellationToken);

                // before the rename, and before the original is touched: ffmpeg's exit code alone has passed a file
                // that stopped half way before now
                made = SourceAudio.Parse(await Tool.ProbeAsync(staged, cancellationToken));
                var refusal = ConversionRule.Refusal(plan, source, made);

                if (refusal is not null)
                {
                    throw new MediaToolException(refusal);
                }

                File.Move(staged, destination, overwrite: false);
            }
            finally
            {
                TryDelete(staged);
            }

            ApplyMode(destination, options);

            // both files as ffprobe read them, and what the copy was made for: the download's history, if it replaces
            var step = new Made(ConversionHistoryTarget.Of(target, source, plan), source, made);

            // a file that is not a download is the user's own, and always kept: the copy is all that was asked for
            var (output, settled) = download is null
                ? (destination, "the original is kept")
                : await SettleOriginalAsync(id, download, file, destination, conversion.Original, step);
            var message = $"{plan.Copy.Description}, {plan.Reason}; {settled}";

            Log.Information("Converted {What} {Id} to {Output}: {Message}", download is null ? "file" : "download", id, output, message);

            // the copy's real size, from the probe that checked it, in place of the page's estimate
            return Set(id, status with { State = ConversionStates.Done, Message = message, Output = output, Copy = status.Copy with { Size = made.Size } });
        }
        catch (Exception ex) when (ex is MediaToolException or IOException or UnauthorizedAccessException or UnauthorizedException or ArgumentException)
        {
            Log.Warning("Could not convert download {Id}: {Message}", id, ex.Message);
            return Set(id, status with { State = ConversionStates.Failed, Message = ex.Message, Output = null });
        }
        catch (OperationCanceledException)
        {
            // never left as converting: a row stuck there could not be queued again, since Enqueue skips what is
            // queued or converting
            Log.Information("Conversion of download {Id} was cancelled", id);
            Set(id, status with { State = ConversionStates.Failed, Message = "cancelled", Output = null });
            throw;
        }
    }

    /// <summary>
    ///     What converting each download would do, without converting anything: its source, lossless or lossy, and the
    ///     copy it would get, or why it would get none.
    /// </summary>
    /// <remarks>
    ///     A probe per file, which reads its header: quick, and done one at a time, so a long selection takes a moment
    ///     rather than the machine.
    /// </remarks>
    /// <param name="ids">The downloads.</param>
    /// <param name="target">What they would be converted for, or null for the configured target.</param>
    /// <param name="directory">For files that are not downloads: the folder their copies would go in, or null for beside each one.</param>
    /// <param name="cancellationToken">A token to cancel the probes.</param>
    /// <returns>One preview per download, in the order asked.</returns>
    public async Task<List<ConversionPreview>> PreviewAsync(IEnumerable<Guid> ids, ConversionTarget target = null, string directory = null, CancellationToken cancellationToken = default)
    {
        target ??= ConversionTarget.Of(OptionsMonitor.CurrentValue.Transfers.Conversion);
        var previews = new List<ConversionPreview>();

        foreach (var id in ids.Distinct())
        {
            var why = WhyNot(id, out var download, out var file, out var original);

            if (why is not null)
            {
                previews.Add(new ConversionPreview(id, null, why, null, null));
                continue;
            }

            try
            {
                var source = SourceAudio.Parse(await Tool.ProbeAsync(file.FullName, cancellationToken));
                var plan = ConversionRule.Decide(source, target);
                var options = OptionsMonitor.CurrentValue;

                // the name the copy would be given, as converting would choose it now: where it replaces an original of
                // its own format, the original's own name, which is free once the original is deleted (SettleOriginalAsync)
                var placed = plan.Copy is null ? null : PlaceFor(download, original, directory, plan.Extension);
                var keepsName = placed is not null
                    && download is not null
                    && options.Transfers.Conversion.Original == "replace"
                    && string.Equals(Path.GetExtension(original), plan.Extension, StringComparison.OrdinalIgnoreCase);
                var name = placed is null ? null : Path.GetFileName(keepsName ? original : placed);

                // audio the decision could not read (no rate or channels) has no summary worth showing: "0 kHz" is not a reading
                var readable = source is not null && source.SampleRate > 0 && source.Channels > 0;

                previews.Add(new ConversionPreview(id, plan.Outcome, plan.Reason, readable ? AudioSummary.Of(source) : null, plan.CopyOf(source)) { CopyName = name });
            }
            catch (MediaToolException ex)
            {
                previews.Add(new ConversionPreview(id, null, $"its file could not be read: {ex.Message}", null, null));
            }
        }

        return previews;
    }

    /// <summary>
    ///     Converts a file for another feature (Send) into a folder of that feature's own: outside the download's
    ///     history, its original never touched, and in turn with the queue's conversions, one at a time.
    /// </summary>
    /// <remarks>
    ///     The same decision, ffmpeg call and checks as <see cref="ConvertAsync"/>: a copy is written under a hidden name,
    ///     probed, and renamed into place only once it is what was planned. A file the target plays as it is is left,
    ///     and one it could only be made for by claiming more than it has is refused; neither is an error.
    /// </remarks>
    /// <param name="source">The file to convert.</param>
    /// <param name="target">What it is converted for.</param>
    /// <param name="folder">The folder the copy goes in; made if it is not there.</param>
    /// <param name="cancellationToken">A token to cancel the conversion.</param>
    /// <returns>What happened: the copy's path, or why there is none.</returns>
    public virtual async Task<ConvertedCopy> ConvertCopyAsync(string source, ConversionTarget target, string folder, CancellationToken cancellationToken = default)
    {
        await ToolGate.WaitAsync(cancellationToken);

        try
        {
            var audio = SourceAudio.Parse(await Tool.ProbeAsync(source, cancellationToken));
            var plan = ConversionRule.Decide(audio, target);

            if (plan.Outcome == ConversionOutcomes.Leave)
            {
                return new ConvertedCopy(ConversionOutcomes.Leave, null, $"left as it is: {plan.Reason}");
            }

            if (plan.Outcome == ConversionOutcomes.Refuse)
            {
                return new ConvertedCopy(ConversionOutcomes.Refuse, null, $"not converted: {plan.Reason}");
            }

            System.IO.Directory.CreateDirectory(folder);

            static bool Taken(string path) => File.Exists(path) || System.IO.Directory.Exists(path);
            var destination = Place(source, folder, plan.Extension, Taken);
            var staged = Path.Combine(folder, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.part{plan.Extension}");

            try
            {
                await Tool.ConvertAsync(source, staged, ConversionRule.Arguments(plan, audio), _ => { }, cancellationToken);

                var made = SourceAudio.Parse(await Tool.ProbeAsync(staged, cancellationToken));
                var refusal = ConversionRule.Refusal(plan, audio, made);

                if (refusal is not null)
                {
                    throw new MediaToolException(refusal);
                }

                File.Move(staged, destination, overwrite: false);
            }
            finally
            {
                TryDelete(staged);
            }

            return new ConvertedCopy(ConversionOutcomes.Convert, destination, $"{plan.Copy.Description}, {plan.Reason}");
        }
        finally
        {
            ToolGate.Release();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // the permissions a download is given, where they are configured, given to its copy too
    private static void ApplyMode(string path, Options options)
    {
        var mode = options.Transfers.Download.Destination.Permissions.Mode;

        if (string.IsNullOrEmpty(mode) || OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(path, mode.ToUnixFileMode());
    }

    // where a copy goes: a download's where the options say; a file that is not a download's beside it, or flat in the
    // folder the request named
    private string PlaceFor(Transfer download, string original, string directory, string extension)
    {
        static bool Taken(string path) => File.Exists(path) || System.IO.Directory.Exists(path);

        if (download is null)
        {
            return Place(original, directory ?? Path.GetDirectoryName(original), extension, Taken);
        }

        var options = OptionsMonitor.CurrentValue;
        return Place(original, options.Directories.Downloads, options.Transfers.Conversion, extension, Taken);
    }

    // why a download, or a registered file that is not one, cannot be converted now, or null; with the download (null
    // for a file that is not one), its file, and the path the copy is named after
    private string WhyNot(Guid id, out Transfer download, out FileInfo file, out string original)
    {
        file = null;
        original = null;
        download = Downloads.Find(t => t.Id == id);

        if ((download is null || download.Removed) && FilesEnabled && Others.Find(id) is { } other)
        {
            download = null;
            original = other.Path;

            if (!File.Exists(other.Path))
            {
                return "its file is gone";
            }

            file = new FileInfo(other.Path);
            return null;
        }

        if (download is null || download.Removed)
        {
            return "there is no such download";
        }

        original = download.LocalFilename;

        file = PlayableFile.Resolve(download, OptionsMonitor.CurrentValue.Directories.Downloads, Files, out var reason);

        if (file is not null)
        {
            return null;
        }

        return reason switch
        {
            Unplayable.NotYet => "it has not finished downloading",
            Unplayable.Gone => "its file is gone",
            Unplayable.Refused => "it is not an audio file in the downloads directory",
            _ => "there is no such download",
        };
    }

    private async Task<(string Output, string Words)> SettleOriginalAsync(Guid id, Transfer download, FileInfo original, string copy, string mode, Made made)
    {
        if (mode is not ("replace" or "remove"))
        {
            // a copy beside the download's file, or in a folder of its own: recorded with its path, or nothing would
            // know where it went once the status held in memory is forgotten
            Remember(id, ConversionKinds.Copy, download.LocalFilename, copy, made);
            return (copy, "the original is kept");
        }

        // the player's waveform and transcodes of the original first: they are named by its identity, which can only
        // be worked out while it is there
        Player?.Forget(original);

        var recorded = download.LocalFilename;
        Exception deleted;

        try
        {
            // through the file service, which deletes only inside slskd's own directories
            var results = await Files.DeleteFilesAsync(recorded);
            deleted = results[recorded].Match(success => (Exception)null, failure => failure);
        }
        catch (Exception ex) when (ex is UnauthorizedException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            deleted = ex;
        }

        Availability?.Forget(recorded);

        if (deleted is not null)
        {
            // the copy is good and stays; only the clean-up failed, and the row says so
            Log.Warning("Converted download {Id}, but could not delete its original: {Message}", id, deleted.Message);

            // the original is still the download's file, so the copy is a copy beside it
            Remember(id, ConversionKinds.Copy, recorded, copy, made);
            return (copy, $"the original could not be deleted: {deleted.Message}");
        }

        if (mode == "remove")
        {
            return (copy, "the original was deleted");
        }

        // the copy takes the original's place: its name, where only the extension differed, and the download's record
        var output = copy;
        var natural = Path.Combine(Path.GetDirectoryName(recorded), Path.GetFileNameWithoutExtension(recorded) + Path.GetExtension(copy));

        if (!string.Equals(natural, copy, StringComparison.Ordinal) && !File.Exists(natural))
        {
            try
            {
                File.Move(copy, natural);
                output = natural;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the copy is good under the name it has; the record follows it there
                Log.Warning("Could not give the copy of download {Id} its original's name: {Message}", id, ex.Message);
            }
        }

        var current = Downloads.Find(t => t.Id == id);

        if (current is not null)
        {
            current.LocalFilename = output;
            Downloads.Update(current);
        }

        Remember(id, ConversionKinds.Replace, recorded, output, made);

        return (output, "the original was replaced");
    }

    // the conversion, in the download's history: a replacement, or a copy and where it is. the copy is in place whether
    // or not this is written, so a failure here is logged and is not the conversion's
    private void Remember(Guid id, string kind, string converted, string output, Made made)
    {
        if (History is null)
        {
            return;
        }

        try
        {
            History.Record(id, new ConversionHistoryStep(
                DateTime.UtcNow,
                made.Target,
                ConversionHistoryFile.Of(Path.GetFileName(converted), made.Source),
                ConversionHistoryFile.Of(Path.GetFileName(output), made.Copy))
            {
                Kind = kind,
                Path = kind == ConversionKinds.Copy ? output : null,
            });
        }
        catch (Exception ex)
        {
            Log.Warning("Converted download {Id}, but could not record it in its history: {Message}", id, ex.Message);
        }
    }

    private ConversionStatus Set(Guid id, ConversionStatus status)
    {
        var now = DateTime.UtcNow;
        status = status with { At = now };

        if (status.State == ConversionStates.Converting && status.StartedAt is null)
        {
            status = status with { StartedAt = now };
        }

        if (status.State is ConversionStates.Done or ConversionStates.Failed)
        {
            status = status with { EndedAt = now };
        }

        Statuses[id] = status;
        return status;
    }

    private async Task WorkAsync()
    {
        await foreach (var (id, target, directory) in Queue.Reader.ReadAllAsync())
        {
            await ToolGate.WaitAsync();

            try
            {
                await ConvertAsync(id, target, directory);
            }
            catch (Exception ex)
            {
                // one download's failure is that download's, and the queue goes on to the next
                Log.Error(ex, "Conversion of download {Id} failed: {Message}", id, ex.Message);
                Set(id, (StatusOf(id) ?? new ConversionStatus()) with { State = ConversionStates.Failed, Message = ex.Message, Output = null });
            }
            finally
            {
                ToolGate.Release();
            }
        }
    }

    private void OnDownloadComplete(DownloadFileCompleteEvent completed)
    {
        var options = OptionsMonitor.CurrentValue.Transfers.Conversion;

        // read as each download finishes, so turning the rule on or off applies from the next one
        if (Program.IsRelayAgent || !options.Enabled || !options.OnCompletion || completed.Transfer is null)
        {
            return;
        }

        // a refusal here is nearly always a file that is not audio -- a cover, a cue sheet -- which is no news, so
        // nothing is recorded for it. no target: the configured one is what the rule converts for
        Enqueue([completed.Transfer.Id], automatic: true);
    }

    // one download, or file that is not one, waiting its turn; what it was asked to be converted for (null: the
    // configured target); and, for a file that is not a download, the folder its copy goes in (null: beside it)
    private sealed record Queued(Guid Id, ConversionTarget Target, string Directory);

    // a copy made and checked: what it was made for, and both files as ffprobe read them
    private sealed record Made(ConversionHistoryTarget Target, SourceAudio Source, SourceAudio Copy);
}
