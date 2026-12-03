// <copyright file="PreviewService.cs" company="Robert S.">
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

namespace slskd.Player.Previews;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using slskd.Shares;
using slskd.Transfers.Downloads;
using Soulseek;
using Directory = System.IO.Directory;
using File = System.IO.File;

/// <summary>
///     Previews: the first seconds of a file on another user's computer, heard before it is downloaded.
/// </summary>
/// <remarks>
///     <para>
///         Soulseek has no preview. Any bytes of a remote file come by a transfer, queued and sent like any download,
///         and a transfer runs from an offset to the end of the file. So a preview starts a transfer into a stream of
///         its own (<see cref="CappedStream"/>), stops it once <see cref="PreviewBudget"/>'s bytes have arrived, and
///         transcodes what it has for the browser.
///     </para>
///     <para>
///         None of it goes through the download service: there is no transfer record, nothing in the downloads or
///         incomplete directories, and nothing that could be shared. The bytes are kept in the preview directory, the
///         received part only until it is transcoded and the transcode until <c>keep</c> runs out.
///     </para>
///     <para>
///         The Soulseek client allows one transfer per user and file, so a preview still fetching a file that is
///         then asked for as a download gives way to it (<see cref="IYieldsToDownloads"/>).
///     </para>
/// </remarks>
public class PreviewService : IYieldsToDownloads
{
    /// <summary>
    ///     The most finished previews kept at once, whatever <c>keep</c> says. Each is a few hundred kilobytes.
    /// </summary>
    public const int MaxKept = 20;

    /// <summary>
    ///     The bytes that must have arrived before a transfer that ended early is played anyway.
    /// </summary>
    public const long PlayableMinimum = 64 * 1024;

    /// <summary>
    ///     The least audio a preview must hold, in seconds, to be offered.
    /// </summary>
    public const double MinimumSeconds = 1;

    /// <summary>
    ///     How long a caller waits for a preview to let go of its transfer, or to finish being cancelled.
    /// </summary>
    public static readonly TimeSpan YieldWait = TimeSpan.FromSeconds(10);

    private const string IndexAtEnd = "this file keeps its index at its end, so its start cannot be played without the rest of it";

    /// <summary>
    ///     Initializes a new instance of the <see cref="PreviewService"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    /// <param name="soulseekClient">The Soulseek client.</param>
    /// <param name="mediaTool">ffmpeg and ffprobe.</param>
    public PreviewService(IOptionsMonitor<Options> optionsMonitor, ISoulseekClient soulseekClient, IMediaTool mediaTool)
    {
        OptionsMonitor = optionsMonitor;
        Client = soulseekClient;
        MediaTool = mediaTool;

        ClearLeftovers();

        Clock.EveryMinute += (_, _) => Task.Run(() => Sweep(DateTime.UtcNow));
    }

    // why a transfer was stopped from this side; the first reason given is the one that counts
    private enum Stop
    {
        None,
        Enough,
        IndexAtEnd,
        QueueTimeout,
        Timeout,
    }

    // why a preview was abandoned altogether
    private enum Abandon
    {
        None,
        Cancelled,
        Superseded,
        Yielded,
    }

    /// <summary>
    ///     Gets a value indicating whether previews are offered.
    /// </summary>
    public bool Enabled
    {
        get
        {
            var player = OptionsMonitor.CurrentValue.Player;
            return !Program.IsRelayAgent && player.Enabled && player.Preview.Enabled;
        }
    }

    /// <summary>
    ///     Gets the directory previews are kept in.
    /// </summary>
    public string Folder
    {
        get
        {
            var configured = OptionsMonitor.CurrentValue.Player.Preview.Directory;
            return string.IsNullOrWhiteSpace(configured) ? Path.Combine(Program.DataDirectory, "player-previews") : configured;
        }
    }

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private ISoulseekClient Client { get; }
    private IMediaTool MediaTool { get; }
    private ConcurrentDictionary<Guid, Entry> Entries { get; } = new();
    private object Sync { get; } = new();
    private ILogger Log { get; } = Serilog.Log.ForContext<PreviewService>();

    /// <summary>
    ///     Why <paramref name="folder"/> may not hold previews, or null when it may: it must not be, or be inside, the
    ///     downloads, incomplete or a shared directory, where a partial file could be taken for a download or offered
    ///     to other users.
    /// </summary>
    /// <param name="folder">The preview directory.</param>
    /// <param name="options">The options naming the other directories.</param>
    /// <returns>The reason, or null.</returns>
    public static string DirectoryRefusal(string folder, Options options)
    {
        string full;

        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "The preview directory is not a valid path";
        }

        var guarded = new List<(string Name, string Path)>
        {
            ("the downloads", options?.Directories?.Downloads),
            ("the incomplete", options?.Directories?.Incomplete),
        };

        guarded.AddRange((options?.Shares?.Directories ?? [])
            .Select(raw => new Share(raw))
            .Where(share => !share.IsExcluded)
            .Select(share => ("a shared", share.LocalPath)));

        foreach (var (name, path) in guarded)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            string root;

            try
            {
                root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            // without regard to case: refusing a folder that only differs in case is the safe mistake on a
            // filesystem that ignores it
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return $"The preview directory is inside {name} directory, where previews are never kept";
            }
        }

        return null;
    }

    /// <summary>
    ///     Starts a preview, or returns the one already made or under way for the same file.
    /// </summary>
    /// <param name="request">What to preview.</param>
    /// <returns>Where it stands.</returns>
    /// <exception cref="PreviewRefusedException">Thrown when it cannot be started.</exception>
    public PreviewStatus Start(PreviewRequest request)
    {
        if (!Enabled)
        {
            throw new PreviewRefusedException(PreviewRefusal.Off, "Previews are off");
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Filename) || request.Size <= 0)
        {
            throw new PreviewRefusedException(PreviewRefusal.Invalid, "A preview needs the user, the file and its size");
        }

        // a name outside the table becomes neither an ffmpeg argument list nor a file name
        var codec = Codecs.Find(request.Codec)
            ?? throw new PreviewRefusedException(PreviewRefusal.Invalid, $"Unknown codec '{request.Codec}'");

        if (!PreviewFormat.IsPreviewable(request.Filename))
        {
            throw new PreviewRefusedException(PreviewRefusal.Invalid, "Not an audio file the player reads");
        }

        if (!Client.State.HasFlag(SoulseekClientStates.LoggedIn))
        {
            throw new PreviewRefusedException(PreviewRefusal.Unavailable, "Not connected to the Soulseek network");
        }

        var folder = Folder;
        var refusal = DirectoryRefusal(folder, OptionsMonitor.CurrentValue);

        if (refusal is not null)
        {
            Log.Error("Previews refused: {Reason} ({Folder})", refusal, folder);
            throw new PreviewRefusedException(PreviewRefusal.Unavailable, refusal);
        }

        Sweep(DateTime.UtcNow);

        var options = OptionsMonitor.CurrentValue.Player.Preview;

        lock (Sync)
        {
            // the same file again joins what is already there: a second press, or a second tab. not one being stopped,
            // which is about to be cancelled
            var same = Entries.Values.FirstOrDefault(e => e.Username == request.Username && e.Filename == request.Filename
                && e.Codec.Name == codec.Name && e.Abandoned == (int)Abandon.None
                && e.State is not (PreviewState.Failed or PreviewState.Cancelled));

            if (same is not null)
            {
                return Status(same);
            }

            if (Client.Downloads.Any(d => d.Username == request.Username && d.Filename == request.Filename))
            {
                throw new PreviewRefusedException(
                    PreviewRefusal.Conflict,
                    Holds(request.Username, request.Filename)
                        ? "A preview of this file is still stopping; try again in a moment"
                        : "This file is already being downloaded");
            }

            // someone who starts another preview has moved on from the oldest one still fetching
            var fetching = Entries.Values.Where(e => !e.TransferEnded.Task.IsCompleted).OrderBy(e => e.CreatedAt).ToList();

            foreach (var old in fetching.Take(Math.Max(0, fetching.Count - options.Concurrency + 1)))
            {
                Give(old, Abandon.Superseded);
            }

            var entry = new Entry
            {
                Username = request.Username,
                Filename = request.Filename,
                Size = request.Size,
                Codec = codec,
                Wanted = PreviewBudget.Bytes(
                    request.Size,
                    options.Seconds,
                    options.MaxSize * 1024L * 1024L,
                    request.Length,
                    request.BitRate,
                    request.SampleRate,
                    request.BitDepth),
            };

            Entries[entry.Id] = entry;
            entry.Work = Task.Run(() => RunAsync(entry, folder, options));

            Log.Information("Preview of {Filename} from {Username} started: first {Wanted} of {Size} bytes", entry.Filename, entry.Username, entry.Wanted, entry.Size);

            return Status(entry);
        }
    }

    /// <summary>
    ///     Where a preview stands.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <returns>The status, or null when there is no such preview, or it has expired.</returns>
    public PreviewStatus Find(Guid id) => Entries.TryGetValue(id, out var entry) ? Status(entry) : null;

    /// <summary>
    ///     Where a preview stands once it is ready, has failed or was cancelled, or after <paramref name="max"/>,
    ///     whichever comes first.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <param name="max">The longest to wait.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The status, or null when there is no such preview.</returns>
    public async Task<PreviewStatus> WaitAsync(Guid id, TimeSpan max, CancellationToken cancellationToken = default)
    {
        if (!Entries.TryGetValue(id, out var entry))
        {
            return null;
        }

        try
        {
            await entry.Work.WaitAsync(max, cancellationToken);
        }
        catch (TimeoutException)
        {
            // still under way, which is an answer too
        }

        return Status(entry);
    }

    /// <summary>
    ///     The file a ready preview plays, and its content type.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <returns>The status (null when there is no such preview), and the path and type when it is ready.</returns>
    public (PreviewStatus Status, string Path, string ContentType) Audio(Guid id)
    {
        if (!Entries.TryGetValue(id, out var entry))
        {
            return (null, null, null);
        }

        lock (entry)
        {
            return entry.State == PreviewState.Ready && File.Exists(entry.AudioPath)
                ? (Status(entry), entry.AudioPath, entry.Codec.ContentType)
                : (Status(entry), null, null);
        }
    }

    /// <summary>
    ///     Stops a preview if it is still under way, and deletes it.
    /// </summary>
    /// <param name="id">The preview's id.</param>
    /// <returns>True when there was such a preview.</returns>
    public async Task<bool> CancelAsync(Guid id)
    {
        if (!Entries.TryGetValue(id, out var entry))
        {
            return false;
        }

        Give(entry, Abandon.Cancelled);

        try
        {
            await entry.Work.WaitAsync(YieldWait);
        }
        catch (TimeoutException)
        {
            Log.Warning("Preview of {Filename} from {Username} did not stop within {Seconds} s of being cancelled", entry.Filename, entry.Username, YieldWait.TotalSeconds);
        }

        Entries.TryRemove(id, out _);
        TryDelete(entry.AudioPath);

        return true;
    }

    /// <inheritdoc/>
    public async Task YieldAsync(string username, IEnumerable<string> filenames, CancellationToken cancellationToken = default)
    {
        var names = (filenames ?? []).ToHashSet(StringComparer.Ordinal);

        var holding = Entries.Values
            .Where(e => e.Username == username && names.Contains(e.Filename) && !e.TransferEnded.Task.IsCompleted)
            .ToList();

        if (holding.Count == 0)
        {
            return;
        }

        foreach (var entry in holding)
        {
            Log.Information("Preview of {Filename} from {Username} gives way to a download of it", entry.Filename, entry.Username);
            Give(entry, Abandon.Yielded);
        }

        try
        {
            await Task.WhenAll(holding.Select(e => e.TransferEnded.Task)).WaitAsync(YieldWait, cancellationToken);
        }
        catch (TimeoutException)
        {
            // the download goes ahead and, at worst, is refused as a duplicate, which says so
            Log.Warning("A preview of {Username}'s files did not let go of its transfer within {Seconds} s", username, YieldWait.TotalSeconds);
        }
    }

    /// <inheritdoc/>
    public bool Holds(string username, string filename)
        => Entries.Values.Any(e => e.Username == username && e.Filename == filename && !e.TransferEnded.Task.IsCompleted);

    /// <summary>
    ///     Deletes the finished previews older than <c>keep</c>, and those past <see cref="MaxKept"/>.
    /// </summary>
    /// <param name="now">The time now.</param>
    /// <returns>The number deleted.</returns>
    public int Sweep(DateTime now)
    {
        var keep = TimeSpan.FromMinutes(OptionsMonitor.CurrentValue.Player.Preview.Keep);

        var settled = Entries.Values
            .Where(e => e.Settled)
            .OrderByDescending(e => e.FinishedAt)
            .ToList();

        var dropped = 0;

        foreach (var (entry, index) in settled.Select((e, i) => (e, i)))
        {
            if (index >= MaxKept || now - entry.FinishedAt > keep)
            {
                Entries.TryRemove(entry.Id, out _);
                TryDelete(entry.AudioPath);
                dropped++;
            }
        }

        return dropped;
    }

    // named by the preview's id, with a leading dot while staged: 32 hex digits, then a dot or nothing
    private static bool IsOurs(string name)
    {
        var bare = name.StartsWith('.') ? name[1..] : name;
        return bare.Length >= 32 && bare[..32].All(Uri.IsHexDigit) && (bare.Length == 32 || bare[32] == '.');
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // swept again with the folder at the next start
        }
    }

    private static string Without(string message, string prefix)
        => message is not null && message.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? message[prefix.Length..] : message;

    private static void Halt(Entry entry, Stop reason)
    {
        if (Interlocked.CompareExchange(ref entry.Stopped, (int)reason, (int)Stop.None) == (int)Stop.None)
        {
            // not from inside the write that noticed: the transfer's read loop is the caller
            _ = Task.Run(entry.Transfer.Cancel);
        }
    }

    private static void Give(Entry entry, Abandon reason)
    {
        if (Interlocked.CompareExchange(ref entry.Abandoned, (int)reason, (int)Abandon.None) == (int)Abandon.None)
        {
            _ = Task.Run(entry.Life.Cancel);
        }
    }

    // a stopped or broken transfer is still played when enough of it came: the bytes asked for, or anything worth
    // playing from a transfer that ended early for any reason but one that rules the file out
    private static bool Keeps(Entry entry, CappedStream stream)
        => (Abandon)entry.Abandoned == Abandon.None
            && (Stop)entry.Stopped != Stop.IndexAtEnd
            && ((Stop)entry.Stopped == Stop.Enough || stream.Written >= PlayableMinimum);

    private static void Wrote(Entry entry, CappedStream stream)
    {
        if (!entry.Judged)
        {
            switch (PreviewFormat.Inspect(stream.Head, complete: stream.HeadFull || stream.Full))
            {
                case HeadVerdict.IndexAtEnd:
                    Halt(entry, Stop.IndexAtEnd);
                    return;
                case HeadVerdict.Playable:
                    entry.Judged = true;
                    break;
            }
        }

        // a file no larger than the budget is left to finish, so the other user sees an upload that completed
        // rather than one stopped at its last byte
        if (stream.Full && entry.Wanted < entry.Size)
        {
            Halt(entry, Stop.Enough);
        }
    }

    private static void Changed(Entry entry, TransferStates state, Timer queued, int queueTimeout)
    {
        PreviewState? next = null;

        if (state.HasFlag(TransferStates.Queued) && state.HasFlag(TransferStates.Remotely))
        {
            next = PreviewState.Queued;
            Arm(queued, TimeSpan.FromSeconds(queueTimeout));
        }
        else if (state.HasFlag(TransferStates.Initializing) || state.HasFlag(TransferStates.InProgress))
        {
            next = PreviewState.Fetching;
            Arm(queued, Timeout.InfiniteTimeSpan);
        }

        if (next is null)
        {
            return;
        }

        lock (entry)
        {
            if (entry.State is PreviewState.Requested or PreviewState.Queued or PreviewState.Fetching)
            {
                entry.State = next.Value;
            }
        }
    }

    private static void Arm(Timer timer, TimeSpan due)
    {
        try
        {
            timer.Change(due, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // the transfer is over; there is nothing left to time
        }
    }

    private async Task RunAsync(Entry entry, string folder, Options.PlayerOptions.PlayerPreviewOptions options)
    {
        // the remote extension kept, validated as one of Codecs.Playable, so ffmpeg's probe has it to go on as well
        var partial = Path.Combine(folder, $"{entry.Key}.part{PreviewFormat.Extension(entry.Filename).ToLowerInvariant()}");
        string staged = null;
        string note = null;

        var whole = new Timer(_ => Halt(entry, Stop.Timeout), null, TimeSpan.FromSeconds(options.Timeout), Timeout.InfiniteTimeSpan);
        var queued = new Timer(_ => Halt(entry, Stop.QueueTimeout), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        try
        {
            Directory.CreateDirectory(folder);

            var stream = new CappedStream(
                new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.Read),
                entry.Wanted,
                written: s => Wrote(entry, s));

            lock (entry)
            {
                entry.Stream = stream;
            }

            await using (stream)
            {
                try
                {
                    await Client.DownloadAsync(
                        username: entry.Username,
                        remoteFilename: entry.Filename,
                        outputStreamFactory: () => Task.FromResult<Stream>(stream),
                        size: entry.Size,
                        startOffset: 0,
                        token: null,
                        options: new TransferOptions(
                            stateChanged: args => Changed(entry, args.Transfer.State, queued, options.QueueTimeout),
                            disposeOutputStreamOnCompletion: false),
                        cancellationToken: entry.Transfer.Token);
                }
                catch (Exception ex) when (Keeps(entry, stream))
                {
                    if ((Stop)entry.Stopped != Stop.Enough)
                    {
                        note = (Stop)entry.Stopped == Stop.Timeout
                            ? $"stopped after {options.Timeout} s; this is what had arrived"
                            : $"the transfer ended early ({Describe(entry, ex)}); this is what had arrived";
                    }
                }
            }

            entry.TransferEnded.TrySetResult();
            whole.Dispose();
            queued.Dispose();

            lock (entry)
            {
                // the count is all that is wanted of the stream from here; its head goes with it
                entry.Received = stream.Written;
                entry.Stream = null;
                entry.State = PreviewState.Preparing;
            }

            var kbps = entry.Codec.BitrateAt(OptionsMonitor.CurrentValue.Player.Bitrate);
            var destination = Path.Combine(folder, entry.Key + entry.Codec.Suffix);
            staged = Path.Combine(folder, $".{entry.Key}.{Guid.NewGuid():N}.part{entry.Codec.Suffix}");

            // always transcoded, never sent as it is: a cut-off file's header still claims the whole track, which a
            // browser shows as the length and then fails to reach. the transcode's header says what is really there
            await MediaTool.TranscodeAsync(partial, staged, entry.Codec with { Arguments = entry.Codec.ArgumentsAt(kbps) }, entry.Life.Token);

            var seconds = await MediaTool.ProbeDurationAsync(staged, entry.Life.Token);

            if (seconds is null || seconds < MinimumSeconds)
            {
                throw new MediaToolException("nothing in what arrived could be played");
            }

            File.Move(staged, destination, overwrite: true);

            lock (entry)
            {
                entry.AudioPath = destination;
                entry.Seconds = seconds;
                entry.Reason = note;
                entry.State = PreviewState.Ready;
                entry.FinishedAt = DateTime.UtcNow;
            }

            Log.Information("Preview of {Filename} from {Username} ready: {Seconds:0.#} s from {Bytes} bytes", entry.Filename, entry.Username, seconds, entry.Received);
        }
        catch (Exception ex)
        {
            var (state, reason) = Outcome(entry, ex, options);

            lock (entry)
            {
                entry.State = state;
                entry.Reason = reason;
                entry.FinishedAt = DateTime.UtcNow;
            }

            Log.Information("Preview of {Filename} from {Username} {State}: {Reason}", entry.Filename, entry.Username, state, reason);
        }
        finally
        {
            entry.TransferEnded.TrySetResult();
            whole.Dispose();
            queued.Dispose();

            lock (entry)
            {
                if (entry.Stream is not null)
                {
                    entry.Received = entry.Stream.Written;
                    entry.Stream = null;
                }
            }

            // the received part is never kept past its transcode
            TryDelete(partial);
            TryDelete(staged);
        }
    }

    private (PreviewState State, string Reason) Outcome(Entry entry, Exception ex, Options.PlayerOptions.PlayerPreviewOptions options)
    {
        switch ((Abandon)entry.Abandoned)
        {
            case Abandon.Cancelled:
                return (PreviewState.Cancelled, "cancelled");
            case Abandon.Superseded:
                return (PreviewState.Cancelled, "another preview took its place");
            case Abandon.Yielded:
                return (PreviewState.Cancelled, "a download of this file took its place");
        }

        switch ((Stop)entry.Stopped)
        {
            case Stop.IndexAtEnd:
                return (PreviewState.Failed, IndexAtEnd);
            case Stop.QueueTimeout:
                return (PreviewState.Failed, $"{entry.Username} queued it, and no upload slot came free within {options.QueueTimeout} s");
            case Stop.Timeout when ex is OperationCanceledException:
                return (PreviewState.Failed, $"nothing playable arrived within {options.Timeout} s");
        }

        return (PreviewState.Failed, Describe(entry, ex));
    }

    private string Describe(Entry entry, Exception ex) => ex switch
    {
        TransferRejectedException rejected => $"{entry.Username} refused it: {Without(rejected.Message, "Transfer rejected: ")}",
        TransferSizeMismatchException => "the file has changed since the search",
        UserOfflineException => $"{entry.Username} is offline",
        DuplicateTransferException => "this file is already being downloaded",
        MediaToolException media when media.Message.Contains("moov atom not found", StringComparison.OrdinalIgnoreCase) => IndexAtEnd,
        MediaToolException media => $"could not be played: {media.Message}",
        InvalidOperationException when !Client.State.HasFlag(SoulseekClientStates.LoggedIn) => "not connected to the Soulseek network",
        SoulseekClientException { InnerException: not null } wrapped => $"could not fetch it: {wrapped.InnerException.Message}",
        _ => $"could not fetch it: {ex.Message}",
    };

    private PreviewStatus Status(Entry entry)
    {
        var keep = TimeSpan.FromMinutes(OptionsMonitor.CurrentValue.Player.Preview.Keep);

        lock (entry)
        {
            return new PreviewStatus
            {
                Id = entry.Id,
                Username = entry.Username,
                Filename = entry.Filename,
                State = entry.State,
                Size = entry.Size,
                Wanted = entry.Wanted,
                Received = entry.Stream?.Written ?? entry.Received,
                Seconds = entry.Seconds,
                Reason = entry.Reason,
                CreatedAt = entry.CreatedAt,
                ExpiresAt = entry.State == PreviewState.Ready ? entry.FinishedAt + keep : null,
            };
        }
    }

    // whatever an earlier run left: previews do not outlive the process that made them
    private void ClearLeftovers()
    {
        try
        {
            var folder = Folder;

            if (!Directory.Exists(folder) || DirectoryRefusal(folder, OptionsMonitor.CurrentValue) is not null)
            {
                return;
            }

            // only files this service names, so a folder that holds anything else keeps it
            foreach (var file in new DirectoryInfo(folder).GetFiles().Where(f => IsOurs(f.Name)))
            {
                TryDelete(file.FullName);
            }
        }
        catch (Exception ex)
        {
            Log.Warning("Could not clear the preview directory: {Message}", ex.Message);
        }
    }

    private sealed class Entry
    {
#pragma warning disable SA1401 // Fields should be private -- Interlocked needs fields
        public int Stopped;
        public int Abandoned;
#pragma warning restore SA1401

        public Entry()
        {
            Transfer = CancellationTokenSource.CreateLinkedTokenSource(Life.Token);
        }

        public Guid Id { get; } = Guid.NewGuid();
        public string Key => Id.ToString("N");
        public string Username { get; init; }
        public string Filename { get; init; }
        public long Size { get; init; }
        public long Wanted { get; init; }
        public Codec Codec { get; init; }
        public DateTime CreatedAt { get; } = DateTime.UtcNow;
        public PreviewState State { get; set; } = PreviewState.Requested;
        public string Reason { get; set; }
        public double? Seconds { get; set; }
        public string AudioPath { get; set; }
        public DateTime? FinishedAt { get; set; }
        public CappedStream Stream { get; set; }
        public long Received { get; set; }
        public bool Judged { get; set; }
        public Task Work { get; set; } = Task.CompletedTask;

        // the preview as a whole: cancelled by the caller, a newer preview or a download
        public CancellationTokenSource Life { get; } = new();

        // the transfer alone, inside the preview's life: stopped once enough has arrived, which is not a failure
        public CancellationTokenSource Transfer { get; }

        public TaskCompletionSource TransferEnded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Settled
        {
            get
            {
                lock (this)
                {
                    return State is PreviewState.Ready or PreviewState.Failed or PreviewState.Cancelled;
                }
            }
        }
    }
}
