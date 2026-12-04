// <copyright file="BpmTagWriter.cs" company="Robert S.">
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

namespace slskd.Player;

using System;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Serilog;
using slskd.Files;
using slskd.Transfers;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;
using slskd.Transfers.Uploads;

/// <summary>
///     How an attempt to write a download's BPM ended.
/// </summary>
public enum BpmWriteState
{
    /// <summary>Written, and read back.</summary>
    Written,

    /// <summary>Not written, and not to be: the file has a tag, the tempo changes, the format is not written, and so on.</summary>
    Skipped,

    /// <summary>Not written yet: the file is in use, and is tried again later.</summary>
    Later,

    /// <summary>Not written: the write failed, and the file is as it was.</summary>
    Failed,
}

/// <summary>
///     A measured BPM written into a download's file, recorded so that it is never written twice.
/// </summary>
public class BpmTagWrite
{
    /// <summary>
    ///     Gets or sets the download's id.
    /// </summary>
    [Key]
    public Guid TransferId { get; set; }

    /// <summary>
    ///     Gets or sets the file written, as it was then.
    /// </summary>
    [Required]
    public string Filename { get; set; }

    /// <summary>
    ///     Gets or sets the whole beats written.
    /// </summary>
    public int Bpm { get; set; }

    /// <summary>
    ///     Gets or sets the measured tempo, as the marker holds it.
    /// </summary>
    public double Measured { get; set; }

    /// <summary>
    ///     Gets or sets when it was written.
    /// </summary>
    public DateTime WrittenAt { get; set; }
}

/// <summary>
///     How an attempt to write a download's BPM ended, and why.
/// </summary>
/// <param name="State">How it ended.</param>
/// <param name="Reason">Why, in words that follow the file's name.</param>
public record BpmWriteResult(BpmWriteState State, string Reason);

/// <summary>
///     Writes the measured BPM into the tags of downloaded files that have none, when <c>player.analysis.builtin.write_bpm</c>
///     is on.
/// </summary>
/// <remarks>
///     <para>
///         The rules (docs/tempo-helper.md, <i>The BPM tag</i>): only into a file with no BPM field and no marker; only
///         from a tempo the helper measured, under the built-in analyser's <c>+t</c> label, that does not change by a
///         whole beat anywhere in the track; in whole beats, with the marker beside it; once per download, ever, which
///         the <c>BpmTagWrites</c> table records.
///     </para>
///     <para>
///         The file is written in place, never copied over and renamed, because another tool may have hard-linked it.
///         Two copies are made first in a folder of cratedig's own: one is tagged, read back and its audio checked
///         against the checksum the analysis was made of; the other is the file as it was. Only then is the file
///         itself opened, exclusively, and the bytes that differ written over it, and the whole of it compared with the
///         tagged copy. Anything that goes wrong on the way puts the file back from the second copy. A note beside the
///         copies, kept until the end, lets the next start put back a file whose write a crash interrupted.
///     </para>
///     <para>
///         Never while the file is in use: while it is being uploaded to someone, while its conversion is queued or
///         running, or for <see cref="PlayerService.InUseFor"/> after the player last served it. A write the moment
///         finds busy is tried again a minute later, for as long as the process runs.
///     </para>
///     <para>
///         A download is offered when its analysis is saved, and again by the downloads list for any row with a
///         measured tempo and no tag, so what was analysed before the option was on, or before a restart, is written
///         too. Offering costs nothing; the checks are made when its turn comes, one file at a time.
///     </para>
/// </remarks>
public partial class BpmTagWriter
{
    /// <summary>
    ///     How long a write that found the file in use waits before it is tried again.
    /// </summary>
    public static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(1);

    // a crash between the note and the end of the write leaves the file's time within this of the note; a file whose
    // time is later was written by something else since, and is not put back over
    private static readonly TimeSpan InterruptedWithin = TimeSpan.FromMinutes(1);

    // 1 once the worker has been started, which is on the first download offered
    private int started;

    /// <summary>
    ///     Initializes a new instance of the <see cref="BpmTagWriter"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    /// <param name="contextFactory">The transfers database, where each write is recorded.</param>
    /// <param name="store">The stored analyses, which hold the measured tempo and the audio's checksum.</param>
    /// <param name="downloadService">The downloads.</param>
    /// <param name="fileService">The file service, which resolves a download's file.</param>
    /// <param name="mediaTool">ffmpeg, for the audio's checksum.</param>
    /// <param name="tags">The list's cache of the files' tags, brought up to date after a write.</param>
    /// <param name="playerService">The player, which says which files it serves and whose cache follows a write.</param>
    /// <param name="conversionService">The conversions, which say which downloads are being converted.</param>
    /// <param name="uploadService">The uploads, which say which files are being uploaded.</param>
    /// <param name="workDirectory">Where the copies are made; under the application's data directory by default.</param>
    public BpmTagWriter(
        IOptionsMonitor<Options> optionsMonitor,
        IDbContextFactory<TransfersDbContext> contextFactory,
        AnalysisStore store,
        IDownloadService downloadService,
        FileService fileService,
        IMediaTool mediaTool,
        DownloadFileBpm tags = null,
        PlayerService playerService = null,
        ConversionService conversionService = null,
        IUploadService uploadService = null,
        string workDirectory = null)
    {
        OptionsMonitor = optionsMonitor;
        ContextFactory = contextFactory;
        Store = store;
        Downloads = downloadService;
        Files = fileService;
        MediaTool = mediaTool;
        Tags = tags;
        Player = playerService;
        Conversions = conversionService;
        Uploads = uploadService;
        WorkDirectory = workDirectory ?? Path.Combine(Program.DataDirectory ?? Path.GetTempPath(), "bpm-tags");

        Recovered = new Lazy<Task>(() => Task.Run(() =>
        {
            try
            {
                Recover();
            }
            catch (Exception ex)
            {
                Log.Warning("Could not look for interrupted BPM writes: {Message}", ex.Message);
            }
        }));
    }

    /// <summary>
    ///     Gets a value indicating whether measured BPMs are written: the option is on, and the built-in analyser is the
    ///     one answering.
    /// </summary>
    public bool Enabled
    {
        get
        {
            var analysis = OptionsMonitor.CurrentValue.Player.Analysis;
            return !Program.IsRelayAgent && analysis.UsesBuiltin && analysis.Builtin.WriteBpm;
        }
    }

    /// <summary>
    ///     Gets the folder the copies are made in.
    /// </summary>
    public string WorkDirectory { get; }

    /// <summary>
    ///     Gets the look for interrupted writes (<see cref="Recover"/>), started on first use: by the server as it starts,
    ///     whether or not the option is on, and awaited before the first write.
    /// </summary>
    public Task Recovery => Recovered.Value;

    /// <summary>
    ///     Gets or sets a wrapper put around the file while the tagged copy is written over it, for tests that need the
    ///     write to fail part way. Putting the file back never goes through it.
    /// </summary>
    public Func<Stream, Stream> WrapWrite { get; set; }

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private IDbContextFactory<TransfersDbContext> ContextFactory { get; }
    private AnalysisStore Store { get; }
    private IDownloadService Downloads { get; }
    private FileService Files { get; }
    private IMediaTool MediaTool { get; }
    private DownloadFileBpm Tags { get; }
    private PlayerService Player { get; }
    private ConversionService Conversions { get; }
    private IUploadService Uploads { get; }
    private Lazy<Task> Recovered { get; }
    private ConcurrentDictionary<Guid, DateTime> Pending { get; } = new();
    private ConcurrentDictionary<Guid, BpmWriteState> Settled { get; } = new();
    private SemaphoreSlim Wake { get; } = new(0);
    private ILogger Log { get; } = Serilog.Log.ForContext<BpmTagWriter>();

    /// <summary>
    ///     Offers a download whose file may want its measured BPM written. Returns at once; the work, and every check,
    ///     happens in the background when its turn comes.
    /// </summary>
    /// <param name="download">The download's id.</param>
    public void Offer(Guid download)
    {
        if (!Enabled || Settled.ContainsKey(download) || !Pending.TryAdd(download, DateTime.MinValue))
        {
            return;
        }

        if (Interlocked.Exchange(ref started, 1) == 0)
        {
            _ = Task.Run(WorkAsync);
        }

        if (Wake.CurrentCount == 0)
        {
            Wake.Release();
        }
    }

    /// <summary>
    ///     Writes the measured BPM of <paramref name="download"/> into its file, if every rule allows it now.
    /// </summary>
    /// <param name="download">The download's id.</param>
    /// <param name="cancellationToken">A token to cancel the checks; the write itself, once begun, is not cancelled.</param>
    /// <returns>How it ended.</returns>
    public async Task<BpmWriteResult> WriteAsync(Guid download, CancellationToken cancellationToken = default)
    {
        if (!Enabled)
        {
            return Skip("writing measured BPMs is off");
        }

        if (WrittenBefore(download))
        {
            return Skip("its BPM was written once already");
        }

        var record = Downloads.Find(t => t.Id == download);
        var file = record is null ? null : PlayableFile.Resolve(record, OptionsMonitor.CurrentValue.Directories.Downloads, Files, out _);

        if (file is null)
        {
            return Skip("it has no finished audio file in the downloads directory");
        }

        if (!BpmTags.CanWrite(file.Name))
        {
            return Skip($"{file.Extension} files are not written to");
        }

        if (!Store.TryGet(download, out var document))
        {
            return Skip("it has no analysis");
        }

        var measured = Measurement.From(document, out var unmeasured);

        if (measured is null)
        {
            return Skip(unmeasured);
        }

        if (BusyBecause(record, file) is { } busy)
        {
            return new BpmWriteResult(BpmWriteState.Later, busy);
        }

        if (!BpmTags.TryRead(file.FullName, out var tag))
        {
            return new BpmWriteResult(BpmWriteState.Later, "its tags could not be read just now");
        }

        Tags?.Set(record.LocalFilename, tag);

        // a marker with no BPM beside it is a measured tag someone removed: not written again either
        if (tag.Present || tag.Marker is not null)
        {
            return Skip("it has a BPM tag");
        }

        try
        {
            // the file at the path is the audio that was measured: not another file the overwrite strategy put there
            if (await MediaTool.HashAudioAsync(file.FullName, cancellationToken) != measured.Checksum)
            {
                return Skip("it is not the audio that was measured");
            }
        }
        catch (MediaToolException ex)
        {
            return Skip($"its audio could not be read: {ex.Message}");
        }

        var key = Player is null ? null : PlayerService.Identity(file);
        var result = await WriteInPlaceAsync(record, file, measured, cancellationToken);

        if (result.State == BpmWriteState.Failed)
        {
            Log.Warning("Could not write the measured BPM into {File}: {Reason}", file.FullName, result.Reason);
        }

        if (result.State != BpmWriteState.Written)
        {
            return result;
        }

        Remember(download, file.FullName, measured);

        if (BpmTags.TryRead(file.FullName, out var written))
        {
            Tags?.Set(record.LocalFilename, written);
        }

        // the waveform and the transcodes are of audio that has not changed: they follow the file to its new identity
        // rather than being made again on its next play
        if (key is not null)
        {
            Player.Carry(key, file);
        }

        Log.Information("Wrote {Bpm} BPM (measured {Measured}) into the tags of {File}", measured.Whole, BpmTags.MarkerText(measured.Bpm), file.FullName);
        return result;
    }

    /// <summary>
    ///     Puts back any file a write was interrupted in, by a crash or a kill, from the copy of it as it was; and clears
    ///     away the copies nothing needs.
    /// </summary>
    /// <remarks>
    ///     A file that reads as either copy needs nothing: the write never began, or it finished. One whose time is later
    ///     than the write could have left it has been written by something else since, and is left alone; its copy as it
    ///     was is kept, and named in the log.
    /// </remarks>
    /// <returns>The number of interrupted writes settled: put back, or found to need nothing.</returns>
    public int Recover()
    {
        if (!Directory.Exists(WorkDirectory))
        {
            return 0;
        }

        var settled = 0;
        var noted = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(WorkDirectory, "*.json").ToList())
        {
            Journal journal;

            try
            {
                journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                Log.Warning("Could not read the note of an interrupted BPM write, {Path}: {Message}", path, ex.Message);
                continue;
            }

            if (journal?.File is null || journal.Original is null)
            {
                continue;
            }

            noted.Add(Path.GetFileName(journal.Original));
            noted.Add(Path.GetFileName(journal.Tagged ?? string.Empty));

            if (RecoverOne(journal))
            {
                settled++;
                TryDelete(journal.Original);
                TryDelete(journal.Tagged);
                TryDelete(path);
            }
            else if (!File.Exists(journal.Original))
            {
                TryDelete(path);
            }
        }

        // copies with no note: made before a write that never reached the file
        foreach (var path in Directory.EnumerateFiles(WorkDirectory).Where(p => !p.EndsWith(".json", StringComparison.Ordinal)).ToList())
        {
            if (!noted.Contains(Path.GetFileName(path)))
            {
                TryDelete(path);
            }
        }

        return settled;
    }

    // writes source over target from the first byte at which they differ to the last, and sets target's length to
    // source's. in the common case, a tag that fits the room it had, that is a few hundred bytes
    private static void Overwrite(Stream write, FileStream target, string source)
    {
        using var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);

        var (start, end) = Difference(target, from);

        if (start < end)
        {
            var buffer = new byte[81920];
            from.Position = start;
            write.Position = start;

            for (var at = start; at < end;)
            {
                var read = from.Read(buffer, 0, (int)Math.Min(buffer.Length, end - at));

                if (read == 0)
                {
                    throw new IOException($"{source} ended early");
                }

                write.Write(buffer, 0, read);
                at += read;
            }

            write.Flush();
        }

        if (target.Length != from.Length)
        {
            target.SetLength(from.Length);
        }

        target.Flush(flushToDisk: true);
    }

    // the range of b to write over a to make them the same: from the first byte that differs, to the last that differs
    // where the lengths agree, or to b's end where they do not. empty where they are the same
    private static (long Start, long End) Difference(Stream a, Stream b)
    {
        var x = new byte[81920];
        var y = new byte[81920];
        long first = -1;
        long last = -1;
        long at = 0;

        a.Position = 0;
        b.Position = 0;

        while (true)
        {
            var n = a.ReadAtLeast(x, x.Length, throwOnEndOfStream: false);
            var m = b.ReadAtLeast(y, y.Length, throwOnEndOfStream: false);
            var common = Math.Min(n, m);

            for (var i = 0; i < common; i++)
            {
                if (x[i] != y[i])
                {
                    if (first < 0)
                    {
                        first = at + i;
                    }

                    last = at + i;
                }
            }

            if (n != m || n == 0)
            {
                if (n != m && first < 0)
                {
                    first = at + common;
                }

                break;
            }

            at += n;
        }

        if (a.Length != b.Length)
        {
            return (first < 0 ? Math.Min(a.Length, b.Length) : first, b.Length);
        }

        return first < 0 ? (0, 0) : (first, last + 1);
    }

    private static bool Same(Stream target, string path)
    {
        using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        if (target.Length != other.Length)
        {
            return false;
        }

        var (start, end) = Difference(target, other);
        return start >= end;
    }

    private static BpmWriteResult Skip(string reason) => new(BpmWriteState.Skipped, reason);

    private static BpmWriteResult Fail(string reason) => new(BpmWriteState.Failed, reason);

    private static void TryDelete(string path)
    {
        try
        {
            if (path is not null && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a copy left behind is cleared by the next start's Recover
        }
    }

    // the moment's reason a file must not be written, or null where nothing is using it
    private string BusyBecause(Transfer download, FileInfo file)
    {
        if (Uploads?.IsUploading(file.FullName) == true)
        {
            return "it is being uploaded";
        }

        if (Conversions?.StatusOf(download.Id)?.State is ConversionStates.Queued or ConversionStates.Converting)
        {
            return "it is being converted";
        }

        if (Player?.InUse(file.FullName) == true)
        {
            return "the player has been serving it";
        }

        return null;
    }

    private async Task<BpmWriteResult> WriteInPlaceAsync(Transfer download, FileInfo file, Measurement measured, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(WorkDirectory);

        var name = Guid.NewGuid().ToString("N");
        var original = Path.Combine(WorkDirectory, $"{name}.original{file.Extension}");
        var tagged = Path.Combine(WorkDirectory, $"{name}.tagged{file.Extension}");
        var note = Path.Combine(WorkDirectory, $"{name}.json");
        var keep = false;

        file.Refresh();
        var length = file.Length;
        var time = file.LastWriteTimeUtc;

        try
        {
            File.Copy(file.FullName, original);
            File.Copy(file.FullName, tagged);

            file.Refresh();

            if (file.Length != length || file.LastWriteTimeUtc != time)
            {
                return new BpmWriteResult(BpmWriteState.Later, "it changed while it was being copied");
            }

            BpmTags.Write(tagged, measured.Whole, measured.Bpm);

            // the tagged copy, before the file is touched: the tag reads back as written, and the audio is the audio
            // that was measured, packet for packet
            if (!BpmTags.TryRead(tagged, out var back) || back.Bpm != measured.Whole || !back.Measured)
            {
                return Fail("the tag did not read back from the tagged copy; the file is as it was");
            }

            if (await MediaTool.HashAudioAsync(tagged, cancellationToken) != measured.Checksum)
            {
                return Fail("tagging a copy changed its audio; the file is as it was");
            }

            // again, the moment before: an upload or a play may have begun while the copies were made
            if (BusyBecause(download, file) is { } busy)
            {
                return new BpmWriteResult(BpmWriteState.Later, busy);
            }

            File.WriteAllText(note, JsonSerializer.Serialize(new Journal(file.FullName, original, tagged, length, time, DateTime.UtcNow)));

            // kept unless the write says otherwise: should it throw part way, the copy as it was and the note stay for
            // the next start to put the file back from
            keep = true;
            var result = PutInPlace(file.FullName, tagged, original, length, time, out var kept);
            keep = kept;

            return result;
        }
        catch (Exception ex) when (!keep && ex is not OperationCanceledException)
        {
            // only the copies were touched before the note: TagLib or ffmpeg failing on the tagged copy, a full disk
            return Fail($"{ex.Message}; the file is as it was");
        }
        finally
        {
            TryDelete(tagged);

            if (!keep)
            {
                TryDelete(original);
                TryDelete(note);
            }
        }
    }

    // writes the tagged copy over the file, in place, and checks every byte; puts the file back from the original copy
    // on any failure. keep is set only where even that failed, so the copy as it was is all there is
    private BpmWriteResult PutInPlace(string path, string tagged, string original, long length, DateTime time, out bool keep)
    {
        keep = false;
        FileStream target;

        try
        {
            // exclusive: on macOS and Linux this is a lock every other reader in this server takes a shared one of (an
            // upload's stream, the player's), so a file one of them has open is not opened here, and is tried later
            target = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            return new BpmWriteResult(BpmWriteState.Later, $"it is open elsewhere ({ex.Message})");
        }
        catch (UnauthorizedAccessException ex)
        {
            return Fail($"it cannot be written ({ex.Message}); the file is as it was");
        }

        using (target)
        {
            if (target.Length != length || File.GetLastWriteTimeUtc(path) != time)
            {
                return new BpmWriteResult(BpmWriteState.Later, "it changed since it was copied");
            }

            try
            {
                Overwrite(WrapWrite?.Invoke(target) ?? target, target, tagged);

                if (Same(target, tagged))
                {
                    return new BpmWriteResult(BpmWriteState.Written, null);
                }

                throw new IOException("the file did not read back as the tagged copy");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                try
                {
                    Overwrite(target, target, original);

                    if (Same(target, original))
                    {
                        return Fail($"{ex.Message}; the file is as it was");
                    }
                }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException)
                {
                    Log.Error("Could not put {File} back as it was after a failed BPM write: {Message}", path, again.Message);
                }

                keep = true;
                return Fail($"{ex.Message}, and it could not be put back; the file as it was is kept at {original}");
            }
        }
    }

    private bool RecoverOne(Journal journal)
    {
        try
        {
            if (!File.Exists(journal.File) || !File.Exists(journal.Original))
            {
                Log.Warning("An interrupted BPM write of {File} cannot be undone: the file or its copy is gone", journal.File);
                return false;
            }

            using var target = new FileStream(journal.File, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            if (Same(target, journal.Original) || (File.Exists(journal.Tagged) && Same(target, journal.Tagged)))
            {
                return true;
            }

            if (File.GetLastWriteTimeUtc(journal.File) > journal.At + InterruptedWithin)
            {
                Log.Warning("A BPM write of {File} was interrupted, and the file has been written since; it is left as it is, and as it was before the write it is kept at {Original}", journal.File, journal.Original);
                return false;
            }

            Overwrite(target, target, journal.Original);

            if (Same(target, journal.Original))
            {
                Log.Warning("A BPM write of {File} was interrupted; the file is put back as it was", journal.File);
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("Could not undo an interrupted BPM write of {File}: {Message}; as it was, it is kept at {Original}", journal.File, ex.Message, journal.Original);
        }

        return false;
    }

    private bool WrittenBefore(Guid download)
    {
        using var context = ContextFactory.CreateDbContext();
        return context.BpmTagWrites.Any(w => w.TransferId == download);
    }

    private void Remember(Guid download, string filename, Measurement measured)
    {
        using var context = ContextFactory.CreateDbContext();

        context.BpmTagWrites.Add(new BpmTagWrite
        {
            TransferId = download,
            Filename = filename,
            Bpm = measured.Whole,
            Measured = measured.Bpm,
            WrittenAt = DateTime.UtcNow,
        });

        context.SaveChanges();
    }

    private async Task WorkAsync()
    {
        // before the first write: the look clears away copies it finds no note for, which a write under way has
        await Recovery;

        while (true)
        {
            // woken by an offer, and once a minute for the writes that were put off
            await Wake.WaitAsync(RetryEvery);

            if (!Enabled)
            {
                Pending.Clear();
                continue;
            }

            foreach (var (download, due) in Pending.Where(p => p.Value <= DateTime.UtcNow).ToList())
            {
                BpmWriteResult result;

                try
                {
                    result = await WriteAsync(download);
                }
                catch (Exception ex)
                {
                    // the copy as it was and its note are kept where this happened part way through a write
                    Log.Warning("Could not write the measured BPM of download {Id}: {Message}", download, ex.Message);
                    result = Fail(ex.Message);
                }

                if (result.State == BpmWriteState.Later)
                {
                    Pending[download] = DateTime.UtcNow + RetryEvery;
                    Log.Debug("Not writing the BPM of download {Id} yet: {Reason}", download, result.Reason);
                    continue;
                }

                // written and failed are logged by the write, with the file's name
                Pending.TryRemove(download, out _);
                Settled[download] = result.State;

                if (result.State == BpmWriteState.Skipped)
                {
                    Log.Debug("Not writing the BPM of download {Id}: {Reason}", download, result.Reason);
                }
            }
        }
    }

    /// <summary>
    ///     The measured tempo of a stored analysis, as far as writing it goes.
    /// </summary>
    /// <param name="Bpm">The measured tempo.</param>
    /// <param name="Whole">The whole beats written.</param>
    /// <param name="Checksum">The checksum of the audio that was measured.</param>
    internal sealed partial record Measurement(double Bpm, int Whole, string Checksum)
    {
        /// <summary>
        ///     The measurement in <paramref name="document"/>, or null with why it is not one to write.
        /// </summary>
        /// <remarks>
        ///     Only the built-in analyser's answer under a <c>+t</c> label, whose id is the audio's checksum and its
        ///     label: a provider's tempo, or one from no helper at all, is not a measurement this server made. A tempo
        ///     the helper calls changing is written only where every segment rounds to the same whole beat as the
        ///     whole: the helper calls any drift a change, and a tag of whole beats is then true of the whole track.
        ///     Anything more is a tempo one number cannot hold, and is left to a person.
        /// </remarks>
        /// <param name="document">The stored analysis.</param>
        /// <param name="why">Why there is none, where there is none.</param>
        /// <returns>The measurement, or null.</returns>
        public static Measurement From(JsonElement document, out string why)
        {
            why = null;

            var version = Text(document, "provider", "version");
            var id = Text(document, "id");

            if (version is null || !Label().IsMatch(version) || id is null || !id.EndsWith($"-{version}", StringComparison.Ordinal))
            {
                why = "its analysis is not one with a tempo measured here";
                return null;
            }

            var checksum = id[..^(version.Length + 1)];

            if (document.ValueKind != JsonValueKind.Object
                || !document.TryGetProperty("tempo", out var tempo)
                || tempo.ValueKind != JsonValueKind.Object
                || !tempo.TryGetProperty("bpm", out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetDouble(out var bpm)
                || !double.IsFinite(bpm)
                || bpm <= 0)
            {
                why = "no tempo was measured";
                return null;
            }

            var whole = BpmTags.WholeBeats(bpm);
            var constant = tempo.TryGetProperty("constant", out var flag) && flag.ValueKind == JsonValueKind.True;

            if (!constant)
            {
                var segments = tempo.TryGetProperty("segments", out var list) && list.ValueKind == JsonValueKind.Array
                    ? list.EnumerateArray()
                        .Select(s => s.ValueKind == JsonValueKind.Object && s.TryGetProperty("bpm", out var b) && b.ValueKind == JsonValueKind.Number && b.TryGetDouble(out var d) ? (double?)d : null)
                        .ToList()
                    : [];

                if (segments.Count == 0 || segments.Any(s => s is null || BpmTags.WholeBeats(s.Value) != whole))
                {
                    why = "its tempo changes";
                    return null;
                }
            }

            return new Measurement(bpm, whole, checksum);
        }

        private static string Text(JsonElement element, params string[] path)
        {
            foreach (var name in path)
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                {
                    return null;
                }
            }

            return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        }

        [GeneratedRegex(@"^cratedig-v\d+\+t\d+$")]
        private static partial Regex Label();
    }

    // what lets the next start put back a file whose write was interrupted
    private sealed record Journal(string File, string Original, string Tagged, long Length, DateTime Time, DateTime At);
}
