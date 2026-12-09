// <copyright file="SendService.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using slskd.Events;
using slskd.Files;
using slskd.Player;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;

/// <summary>
///     One download in a request to send, with the name asked for at the destination.
/// </summary>
/// <param name="Id">The download's id.</param>
/// <param name="Name">The name it is to have, extension included; null for its own.</param>
public record SendRequestItem(Guid Id, string Name = null);

/// <summary>
///     The choices a request to send makes, for each destination that offers them; a destination that does not
///     offer one uses its own default, which is never the riskier choice.
/// </summary>
public record SendChoices
{
    /// <summary>Gets what becomes of the download's file, one of <see cref="SendModes"/>; null for the destination's default.</summary>
    public string Mode { get; init; }

    /// <summary>Gets a value indicating whether a different file with the name may be replaced.</summary>
    public bool Replace { get; init; }

    /// <summary>Gets a value indicating whether the download's row is removed once it is sent; null for the destination's default.</summary>
    public bool? RemoveRow { get; init; }

    /// <summary>Gets a value indicating whether a download already sent to a destination is sent again.</summary>
    public bool Again { get; init; }

    /// <summary>Gets a value indicating whether the send is started as the download finished, rather than asked for.</summary>
    public bool Automatic { get; init; }
}

/// <summary>
///     A send queued: its id, the download and the destination.
/// </summary>
/// <param name="SendId">The send's id.</param>
/// <param name="Id">The download's id.</param>
/// <param name="Destination">The destination's name.</param>
public record SendQueued(long SendId, Guid Id, string Destination);

/// <summary>
///     A download that will not be sent to a destination, and why.
/// </summary>
/// <param name="Id">The download's id.</param>
/// <param name="Destination">The destination's name.</param>
/// <param name="Reason">Why, in words.</param>
/// <param name="Code">A code a page can act on, one of <see cref="SendCodes"/>, or null.</param>
public record SendRefusal(Guid Id, string Destination, string Reason, string Code = null);

/// <summary>
///     Sends finished downloads to destinations: a queue of sends kept in the transfers database, a worker per
///     destination, retries, a conversion first where a destination asks for one, and the on-completion rule. See
///     docs/send.md.
/// </summary>
/// <remarks>
///     Nothing here knows a connector: each destination's connector is found in the <see cref="SendConnectors"/>
///     registry, and asked what it does, whether it is ready, and to deliver.
/// </remarks>
public class SendService
{
    /// <summary>
    ///     How long after each failed attempt the next is made; after the last, the send ends failed.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromMinutes(120),
    ];

    /// <summary>
    ///     How long a send waits before a destination that was not ready is asked again.
    /// </summary>
    public static readonly TimeSpan WaitDelay = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     How long a send waits for the download's own conversion to end.
    /// </summary>
    public static readonly TimeSpan ConversionDelay = TimeSpan.FromSeconds(15);

    /// <summary>
    ///     How long an ended send is listed, and kept for a download that is gone.
    /// </summary>
    public static readonly TimeSpan Kept = TimeSpan.FromHours(1);

    /// <summary>
    ///     Initializes a new instance of the <see cref="SendService"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    /// <param name="destinations">The destinations configured.</param>
    /// <param name="store">The sends.</param>
    /// <param name="downloadService">The downloads.</param>
    /// <param name="fileService">The file service, which deletes only inside slskd's own directories.</param>
    /// <param name="conversionService">The conversion service, for a destination that converts first.</param>
    /// <param name="eventBus">The event bus, for the on-completion rule.</param>
    /// <param name="playerService">The player, whose cached copies of a moved file are dropped with it.</param>
    /// <param name="availability">The cache of which downloads still have their file.</param>
    /// <param name="background">Whether sends are worked through in the background; off in tests, which drive the queue.</param>
    public SendService(
        IOptionsMonitor<Options> optionsMonitor,
        SendDestinations destinations,
        SendStore store,
        IDownloadService downloadService,
        FileService fileService,
        ConversionService conversionService = null,
        EventBus eventBus = null,
        PlayerService playerService = null,
        DownloadFileAvailability availability = null,
        bool background = true)
    {
        OptionsMonitor = optionsMonitor;
        Destinations = destinations;
        Store = store;
        Downloads = downloadService;
        Files = fileService;
        Conversions = conversionService;
        Player = playerService;
        Availability = availability;
        Background = background;

        eventBus?.Subscribe<DownloadFileCompleteEvent>(nameof(SendService), OnDownloadComplete);

        if (Background)
        {
            Start();
        }
    }

    /// <summary>
    ///     Gets a value indicating whether Send is on.
    /// </summary>
    public bool Enabled => !Program.IsRelayAgent && OptionsMonitor.CurrentValue.Transfers.Send.Enabled;

    /// <summary>
    ///     Gets or sets the folder copies converted for a destination are made in, each send's in a folder of its own
    ///     that is removed once it is delivered.
    /// </summary>
    public string StagingRoot { get; set; } = Path.Combine(Program.DataDirectory ?? Path.GetTempPath(), "send", "staging");

    /// <summary>
    ///     Gets or sets the clock the queue reads the time from where no time is handed to it: when a send is queued or
    ///     cancelled, which ended sends are still listed, and which are pruned. Tests set it to the time they drive the
    ///     queue at.
    /// </summary>
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private SendDestinations Destinations { get; }
    private SendStore Store { get; }
    private IDownloadService Downloads { get; }
    private FileService Files { get; }
    private ConversionService Conversions { get; }
    private PlayerService Player { get; }
    private DownloadFileAvailability Availability { get; }
    private bool Background { get; }
    private ConcurrentDictionary<long, double> Progress { get; } = new();
    private object WorkersLock { get; } = new();
    private HashSet<string> Working { get; } = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> Dirty { get; } = new(StringComparer.OrdinalIgnoreCase);
    private object EnqueueLock { get; } = new();
    private ILogger Log { get; } = Serilog.Log.ForContext<SendService>();

    /// <summary>
    ///     What is wrong with a request's choices as a whole, or null: a mode that no connector knows.
    /// </summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The problem, or null.</returns>
    public static string Problem(SendChoices choices)
        => choices?.Mode is null or SendModes.Copy or SendModes.Move ? null : $"The mode must be {SendModes.Copy} or {SendModes.Move}";

    /// <summary>
    ///     Every destination configured, with what its connector does and whether it is ready now.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the checks.</param>
    /// <returns>Each destination and its readiness.</returns>
    public async Task<List<(ResolvedDestination Destination, SendReadiness Readiness)>> DestinationsAsync(CancellationToken cancellationToken = default)
    {
        var all = new List<(ResolvedDestination, SendReadiness)>();

        foreach (var destination in Destinations.All())
        {
            all.Add((destination, await ReadinessAsync(destination, cancellationToken)));
        }

        return all;
    }

    /// <summary>
    ///     Queues downloads for destinations, each pair once: a send already queued, waiting or in progress is
    ///     answered as queued and not queued again, and one already sent is refused unless asked to send again.
    /// </summary>
    /// <param name="items">The downloads, with the name each is to have.</param>
    /// <param name="destinations">The destinations' names.</param>
    /// <param name="choices">The choices, for the destinations that offer them.</param>
    /// <returns>The sends queued, and the pairs refused with why.</returns>
    public (List<SendQueued> Queued, List<SendRefusal> Refused) Enqueue(IEnumerable<SendRequestItem> items, IEnumerable<string> destinations, SendChoices choices = null)
    {
        choices ??= new SendChoices();
        var queued = new List<SendQueued>();
        var refused = new List<SendRefusal>();
        var list = items.GroupBy(i => i.Id).Select(g => g.First()).ToList();
        var now = UtcNow();

        foreach (var name in destinations.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var destination = Destinations.Find(name);

            if (destination is null || !destination.Usable)
            {
                var why = destination is null ? $"there is no destination named {name}" : $"{destination.Destination.Label} cannot be used: {destination.Capabilities.Reason}";
                refused.AddRange(list.Select(i => new SendRefusal(i.Id, name, why, SendCodes.Destination)));
                continue;
            }

            var capabilities = destination.Capabilities;
            var mode = choices.Mode is not null && capabilities.Modes.Contains(choices.Mode) ? choices.Mode : capabilities.Modes.FirstOrDefault() ?? SendModes.Copy;

            foreach (var item in list)
            {
                var why = WhyNot(item.Id, out _, out _, out var code);

                if (why is null && capabilities.Names && item.Name is not null && SendNames.Problem(item.Name) is { } problem)
                {
                    why = problem;
                }

                if (why is not null)
                {
                    refused.Add(new SendRefusal(item.Id, destination.Destination.Name, why, code));
                    continue;
                }

                lock (EnqueueLock)
                {
                    var earlier = Store.Of(item.Id, destination.Destination.Name);
                    var active = earlier.FirstOrDefault(s => !SendStates.Ended.Contains(s.State));

                    if (active is not null)
                    {
                        queued.Add(new SendQueued(active.Id, item.Id, destination.Destination.Name));
                        continue;
                    }

                    var sent = earlier.FirstOrDefault(s => s.State == SendStates.Sent);

                    if (sent is not null && !choices.Again)
                    {
                        refused.Add(new SendRefusal(item.Id, destination.Destination.Name, $"sent to {destination.Destination.Label} already, on {sent.EndedAt:d MMMM}", SendCodes.Sent));
                        continue;
                    }

                    var job = Store.Add(new SendJob
                    {
                        TransferId = item.Id,
                        Destination = destination.Destination.Name,
                        State = SendStates.Queued,
                        Automatic = choices.Automatic,
                        QueuedAt = now,
                        Message = "waiting for its turn",
                        Name = capabilities.Names ? item.Name?.Trim() : null,
                        Mode = mode,
                        Replace = capabilities.Replace && choices.Replace,
                        RemoveRow = choices.RemoveRow ?? destination.Destination.RemoveRow,
                        Again = choices.Again,
                    });

                    queued.Add(new SendQueued(job.Id, item.Id, destination.Destination.Name));
                }
            }
        }

        if (queued.Count > 0)
        {
            Kick();
        }

        return (queued, refused);
    }

    /// <summary>
    ///     Queues an ended send again, from the start, optionally with another name or allowed to replace a different
    ///     file: what the page offers when a name is taken.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <param name="name">The name it is to have now, or null to keep the one it had.</param>
    /// <param name="replace">Whether a different file with the name may be replaced, or null to keep the choice it had.</param>
    /// <param name="problem">Why it cannot be, when it cannot.</param>
    /// <returns>The send, queued; null when there is no such send or it cannot be.</returns>
    public SendStatus Retry(long id, string name, bool? replace, out string problem)
    {
        problem = null;
        var job = Store.Get(id);

        if (job is null)
        {
            problem = "there is no such send";
            return null;
        }

        if (!SendStates.Ended.Contains(job.State))
        {
            problem = "it has not ended";
            return null;
        }

        var destination = Destinations.Find(job.Destination);

        if (name is not null)
        {
            problem = destination?.Capabilities.Names == true ? SendNames.Problem(name) : "its destination does not take a name";

            if (problem is not null)
            {
                return null;
            }

            job.Name = name.Trim();
        }

        if (replace is not null)
        {
            job.Replace = replace.Value && destination?.Capabilities.Replace == true;
        }

        job.State = SendStates.Queued;
        job.Code = null;
        job.Already = false;
        job.Attempts = 0;
        job.NextAttemptAt = null;
        job.EndedAt = null;
        job.Again = true;
        job.Ref = null;
        job.LandedName = null;
        job.Message = "waiting for its turn";
        Store.Update(job);
        Kick();

        return job.ToStatus();
    }

    /// <summary>
    ///     A name for each download built from its file's own tags, for the dialog to offer: only for a download whose
    ///     file Send would send, found by the same rules. Tags are read, never written.
    /// </summary>
    /// <param name="ids">The downloads.</param>
    /// <returns>One suggestion per download, in order, each with a name or why there is none.</returns>
    public List<SendNameSuggestion> SuggestNames(IEnumerable<Guid> ids)
        => (ids ?? []).Distinct().Select(id =>
        {
            var why = WhyNot(id, out _, out var file, out _);

            if (why is not null)
            {
                return new SendNameSuggestion(id, null, null, why);
            }

            var tags = SendNameSuggestions.Read(file.FullName);
            var (stem, reason) = SendNameSuggestions.Suggest(tags, file.Extension);

            return new SendNameSuggestion(id, stem is null ? null : stem + file.Extension, tags, reason);
        }).ToList();

    /// <summary>
    ///     Cancels a send that has not started.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <returns>Whether it was cancelled.</returns>
    public bool Cancel(long id) => Store.TryCancel(id, UtcNow());

    /// <summary>
    ///     A send by its id, or null.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>Where it stands, or null.</returns>
    public SendStatus Find(long id) => Store.Get(id) is { } job ? job.ToStatus(ProgressOf(job.Id)) : null;

    /// <summary>
    ///     Asks every destination with sends waiting again now, rather than at the next minute, and afresh: what a
    ///     connector keeps of its last check is forgotten.
    /// </summary>
    /// <returns>How many sends were waiting.</returns>
    public int CheckNow()
    {
        foreach (var destination in Destinations.All().Where(d => d.Usable))
        {
            try
            {
                destination.Connector.ForgetReadiness(destination.Destination);
            }
            catch (Exception ex)
            {
                Log.Warning("Could not ask {Destination} to check afresh: {Message}", destination.Destination.Name, ex.Message);
            }
        }

        var woken = Store.WakeWaiting();
        Kick();
        return woken;
    }

    /// <summary>
    ///     The sends not ended, and those ended in the last hour.
    /// </summary>
    /// <returns>Where each stands.</returns>
    public List<SendStatus> Recent()
        => Store.Recent(UtcNow() - Kept).Select(j => j.ToStatus(ProgressOf(j.Id))).ToList();

    /// <summary>
    ///     Each download's latest send to each destination, for the downloads list: read for the whole list in one
    ///     query.
    /// </summary>
    /// <param name="downloads">The downloads.</param>
    /// <returns>Each download's sends; a download never sent is not in it.</returns>
    public Dictionary<Guid, List<SendStatus>> StatusesOf(IEnumerable<Guid> downloads)
        => Store.Of(downloads).ToDictionary(
            pair => pair.Key,
            pair => pair.Value
                .GroupBy(j => j.Destination, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(j => j.Id).Last().ToStatus(ProgressOf(g.Last().Id)))
                .ToList());

    /// <summary>
    ///     Picks the queue up where a restart left it: a send that was being delivered when the server stopped is
    ///     queued again, which each connector makes safe. Run as the service starts.
    /// </summary>
    /// <returns>How many sends were queued again.</returns>
    public int Recover()
    {
        var recovered = Store.Recover();

        if (recovered > 0)
        {
            Log.Information("Queued {Count} sends again that a restart cut short", recovered);
        }

        return recovered;
    }

    /// <summary>
    ///     Works one batch for every destination with sends due, one after the other: the queue's step, as the
    ///     background workers take it, for a test to drive.
    /// </summary>
    /// <param name="now">The time the queue is worked at.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many sends were worked.</returns>
    public async Task<int> RunOnceAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        var worked = 0;

        foreach (var name in Store.DestinationsDue(now))
        {
            worked += await RunDestinationOnceAsync(name, now, cancellationToken);
        }

        return worked;
    }

    /// <summary>
    ///     Works one batch of a destination's sends due now: checks it is ready, resolves each download's file,
    ///     converts it first where the destination asks, hands the batch to the connector, and records each answer.
    /// </summary>
    /// <param name="name">The destination's name.</param>
    /// <param name="now">The time the queue is worked at.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many sends were worked.</returns>
    public async Task<int> RunDestinationOnceAsync(string name, DateTime now, CancellationToken cancellationToken = default)
    {
        var destination = Destinations.Find(name);
        var jobs = Store.Due(name, now, destination?.Capabilities.MaxBatch ?? 100);

        if (jobs.Count == 0)
        {
            return 0;
        }

        if (destination is null)
        {
            // taken out of the configuration while sends were queued for it: they will never go
            foreach (var job in jobs)
            {
                End(job, SendStates.Refused, $"there is no destination named {name} any more", SendCodes.Destination, now);
            }

            return jobs.Count;
        }

        if (!destination.Usable)
        {
            // a configuration being put right: waits, as a destination that is not ready does
            foreach (var job in jobs)
            {
                Wait(job, $"{destination.Destination.Label} cannot be used: {destination.Capabilities.Reason}", now + WaitDelay);
            }

            return jobs.Count;
        }

        var readiness = await ReadinessAsync(destination, cancellationToken);

        if (!readiness.Ready)
        {
            foreach (var job in jobs)
            {
                Wait(job, readiness.Reason, now + WaitDelay);
            }

            return jobs.Count;
        }

        var prepared = new List<(SendJob Job, SendItem Item, string Staging)>();

        foreach (var job in jobs)
        {
            if (await PrepareAsync(destination, job, now, cancellationToken) is { } item)
            {
                prepared.Add(item);
            }
        }

        if (prepared.Count == 0)
        {
            return jobs.Count;
        }

        IReadOnlyList<SendResult> results;

        try
        {
            var progress = new Reporter(p => Progress[p.SendId] = Math.Clamp(p.Fraction, 0, 1));
            results = await destination.Connector.SendAsync(destination.Destination, prepared.Select(p => p.Item).ToList(), progress, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warning(ex, "Sending to {Destination} failed: {Message}", name, ex.Message);
            results = prepared.Select(_ => SendResult.Failed(ex.Message)).ToList();
        }
        finally
        {
            foreach (var (_, _, staging) in prepared)
            {
                RemoveStaging(staging);
            }
        }

        for (var i = 0; i < prepared.Count; i++)
        {
            var result = i < results?.Count ? results[i] : SendResult.Failed("the connector gave no answer for it");
            Record(prepared[i].Job, result, now, prepared[i].Item.Size);
        }

        return jobs.Count;
    }

    private static void RemoveStaging(string staging)
    {
        if (staging is null)
        {
            return;
        }

        try
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.ForContext<SendService>().Warning("Could not remove the staging folder {Folder}: {Message}", staging, ex.Message);
        }
    }

    private static bool Takes(SendCapabilities capabilities, string path)
        => capabilities.Formats is null || capabilities.Formats.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private double? ProgressOf(long id) => Progress.TryGetValue(id, out var fraction) ? fraction : null;

    private async Task<SendReadiness> ReadinessAsync(ResolvedDestination destination, CancellationToken cancellationToken)
    {
        if (!destination.Usable)
        {
            return SendReadiness.Wait(destination.Capabilities.Reason);
        }

        try
        {
            return await destination.Connector.CheckAsync(destination.Destination, cancellationToken) ?? SendReadiness.Yes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return SendReadiness.Wait($"it could not be checked: {ex.Message}");
        }
    }

    // why a download cannot be sent now, or null; with the download and its file
    private string WhyNot(Guid id, out Transfer download, out FileInfo file, out string code)
    {
        file = null;
        code = SendCodes.Gone;
        download = Downloads.Find(t => t.Id == id);

        if (download is null || download.Removed)
        {
            return "there is no such download";
        }

        file = PlayableFile.Resolve(download, OptionsMonitor.CurrentValue.Directories.Downloads, Files, out var reason);

        if (file is not null)
        {
            code = null;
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

    // one send made ready to hand over: its download's file resolved again, converted where the destination asks; null
    // where it cannot go now, its state recorded
    private async Task<(SendJob Job, SendItem Item, string Staging)?> PrepareAsync(ResolvedDestination destination, SendJob job, DateTime now, CancellationToken cancellationToken)
    {
        var why = WhyNot(job.TransferId, out var download, out var file, out var code);

        if (why is not null)
        {
            End(job, SendStates.Refused, $"not sent: {why}", code, now);
            return null;
        }

        // the download's own conversion, as it finishes, may replace its file: sent once it has
        if (Conversions?.StatusOf(job.TransferId)?.State is ConversionStates.Queued or ConversionStates.Converting)
        {
            Wait(job, "waiting for its conversion to end", now + ConversionDelay);
            return null;
        }

        var capabilities = destination.Capabilities;
        var convert = destination.Destination.Convert;

        if (convert is null && !Takes(capabilities, file.FullName))
        {
            End(job, SendStates.Refused, $"{destination.Destination.Label} does not take {file.Extension} files", SendCodes.Format, now);
            return null;
        }

        job.Message = convert is null ? "sending" : "converting, then sending";

        // cancelled since it was read: left as it is
        if (!Store.TryStart(job.Id, now, job.Message))
        {
            return null;
        }

        job.State = SendStates.Sending;
        job.StartedAt = now;
        Progress[job.Id] = 0;

        var path = file.FullName;
        string staging = null;

        if (convert is not null)
        {
            var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Profile = convert }, OptionsMonitor.CurrentValue.Transfers.Conversion, out var problem);

            if (target is null || Conversions is null)
            {
                End(job, SendStates.Refused, $"not converted for {convert}: {problem ?? "conversion is not available"}", null, now);
                return null;
            }

            staging = Path.Combine(StagingRoot, job.Id.ToString());

            try
            {
                var copy = await Conversions.ConvertCopyAsync(path, target, staging, cancellationToken);

                if (copy.Outcome == ConversionOutcomes.Refuse)
                {
                    RemoveStaging(staging);
                    End(job, SendStates.Refused, copy.Reason, SendCodes.Format, now);
                    return null;
                }

                if (copy.Outcome == ConversionOutcomes.Convert)
                {
                    path = copy.Path;
                }
            }
            catch (Exception ex) when (ex is MediaToolException or IOException or UnauthorizedAccessException)
            {
                RemoveStaging(staging);
                Record(job, SendResult.Failed($"it could not be converted: {ex.Message}"), now);
                return null;
            }

            if (!Takes(capabilities, path))
            {
                RemoveStaging(staging);
                End(job, SendStates.Refused, $"{destination.Destination.Label} does not take {Path.GetExtension(path)} files", SendCodes.Format, now);
                return null;
            }
        }

        var item = new SendItem
        {
            SendId = job.Id,
            DownloadId = job.TransferId,
            Path = path,
            Size = new FileInfo(path).Length,
            Name = SendNames.For(job.Name, file.Name, path),
            Mode = job.Mode,
            Replace = job.Replace,
            Again = job.Again,
            Converted = !string.Equals(path, file.FullName, StringComparison.Ordinal),
            RemoveOriginal = ct => RemoveOriginalAsync(download, file),
        };

        return (job, item, staging);
    }

    // the download's own file removed once a move has landed: through the file service, which deletes only inside
    // slskd's own directories, with the player's and the list's caches of it
    private async Task<string> RemoveOriginalAsync(Transfer download, FileInfo file)
    {
        Player?.Forget(file);
        var recorded = download.LocalFilename;

        try
        {
            var results = await Files.DeleteFilesAsync(recorded);
            var failure = results[recorded].Match(success => (Exception)null, failure => failure);
            return failure?.Message;
        }
        catch (Exception ex) when (ex is UnauthorizedException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
        finally
        {
            Availability?.Forget(recorded);
        }
    }

    private void Record(SendJob job, SendResult result, DateTime now, long? size = null)
    {
        Progress.TryRemove(job.Id, out _);

        switch (result?.Kind)
        {
            case SendResultKinds.Sent:
            case SendResultKinds.Already:
                job.Already = result.Kind == SendResultKinds.Already;
                job.Ref = result.Ref;
                job.LandedName = result.Name;
                job.Size = size ?? job.Size;
                End(job, SendStates.Sent, result.Reason ?? (job.Already ? "there already" : "sent"), null, now);

                if (job.RemoveRow)
                {
                    RemoveRow(job);
                }

                break;

            case SendResultKinds.Waiting:
                Wait(job, result.Reason, now + WaitDelay);
                break;

            case SendResultKinds.Refused:
                End(job, SendStates.Refused, result.Reason, result.Code, now);
                break;

            default:
                job.Attempts++;
                var reason = result?.Reason ?? "the connector gave no answer for it";

                if (job.Attempts <= RetryDelays.Count)
                {
                    var next = now + RetryDelays[job.Attempts - 1];
                    job.State = SendStates.Queued;
                    job.NextAttemptAt = next;
                    job.Code = null;
                    job.Message = $"failed: {reason}; tried again at {next:HH:mm} UTC";
                    Store.Update(job);
                }
                else
                {
                    End(job, SendStates.Failed, $"failed {job.Attempts} times: {reason}", null, now);
                }

                break;
        }
    }

    // the download's row taken off the downloads list once its file is at the destination; the record of the send stays
    private void RemoveRow(SendJob job)
    {
        try
        {
            Downloads.Remove(job.TransferId);
        }
        catch (Exception ex)
        {
            Log.Warning("Sent download {Id}, but could not remove its row: {Message}", job.TransferId, ex.Message);
        }
    }

    private void End(SendJob job, string state, string message, string code, DateTime now)
    {
        Progress.TryRemove(job.Id, out _);
        job.State = state;
        job.Message = message;
        job.Code = code;
        job.EndedAt = now;
        job.NextAttemptAt = null;
        Store.Update(job);
    }

    private void Wait(SendJob job, string reason, DateTime until)
    {
        Progress.TryRemove(job.Id, out _);
        job.State = SendStates.Waiting;
        job.Message = reason;
        job.NextAttemptAt = until;
        Store.Update(job);
    }

    // the queue picked up where a restart left it, and the minute's checks of waiting destinations
    private void Start()
    {
        try
        {
            Recover();

            if (Enabled)
            {
                foreach (var destination in Destinations.All().Where(d => !d.Usable))
                {
                    Log.Warning("Send destination {Name} cannot be used: {Reason}", destination.Destination.Name, destination.Capabilities.Reason);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read the send queue at startup: {Message}", ex.Message);
        }

        Clock.EveryMinute += (_, _) => Kick();
        Clock.EveryHour += (_, _) => Prune();
        Kick();
    }

    private void Prune()
    {
        try
        {
            Store.Prune(UtcNow() - Kept);
        }
        catch (Exception ex)
        {
            Log.Warning("Could not prune sends: {Message}", ex.Message);
        }
    }

    // a worker for each destination with sends due and none working it; one working it is told to look again
    private void Kick()
    {
        if (!Background || !Enabled)
        {
            return;
        }

        List<string> due;

        try
        {
            due = Store.DestinationsDue(UtcNow());
        }
        catch (Exception ex)
        {
            Log.Warning("Could not read the send queue: {Message}", ex.Message);
            return;
        }

        foreach (var name in due)
        {
            lock (WorkersLock)
            {
                if (!Working.Add(name))
                {
                    Dirty.Add(name);
                    continue;
                }
            }

            _ = Task.Run(() => WorkAsync(name));
        }
    }

    private async Task WorkAsync(string name)
    {
        while (true)
        {
            int worked;

            try
            {
                worked = await RunDestinationOnceAsync(name, UtcNow());
            }
            catch (Exception ex)
            {
                // one batch's failure is that batch's; its sends stay as they were recorded, and the worker stops
                Log.Error(ex, "Sending to {Destination} failed: {Message}", name, ex.Message);
                worked = 0;
            }

            if (worked > 0)
            {
                continue;
            }

            lock (WorkersLock)
            {
                if (!Dirty.Remove(name))
                {
                    Working.Remove(name);
                    return;
                }
            }
        }
    }

    private void OnDownloadComplete(DownloadFileCompleteEvent completed)
    {
        // read as each download finishes, so a destination's rule applies from the next one
        if (!Enabled || completed.Transfer is null)
        {
            return;
        }

        var automatic = Destinations.All().Where(d => d.Destination.OnCompletion && d.Usable).Select(d => d.Destination.Name).ToList();

        if (automatic.Count == 0)
        {
            return;
        }

        // a refusal here is nearly always a file that is not audio -- a cover, a cue sheet -- which is no news
        Enqueue([new SendRequestItem(completed.Transfer.Id)], automatic, new SendChoices { Automatic = true });
    }

    // progress reported where it happens, not posted to a context that may have none
    private sealed class Reporter(Action<SendProgress> report) : IProgress<SendProgress>
    {
        public void Report(SendProgress value) => report(value);
    }
}
