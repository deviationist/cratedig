// <copyright file="DownloadFileBpm.cs" company="Robert S.">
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

namespace slskd.Transfers;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using slskd.Player;

/// <summary>
///     Answers what a completed download's file says of its tempo in its own tags.
/// </summary>
/// <remarks>
///     <para>
///         Never read on the request that asks, as <see cref="DownloadFileDuration"/> is not: the list is polled once a
///         second, and a question not answered yet starts a read in the background and is answered with null.
///     </para>
///     <para>
///         Unlike a length, a tag changes: a tagger, a library or cratedig itself may write one. So an answer is looked
///         at again once it is <see cref="FreshFor"/> old, by the file's size and modification time alone, and the tags
///         are read again only where one of those has moved. A file is opened once per change rather than once per
///         poll, and an edit made elsewhere shows within minutes.
///     </para>
/// </remarks>
public class DownloadFileBpm
{
    /// <summary>
    ///     How long an answer stands before the file's size and time are looked at again.
    /// </summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(10);

    // a header read each; a hundred at once off a network mount on the first poll after a restart is what this limits
    private const int Concurrency = 2;

    /// <summary>
    ///     Initializes a new instance of the <see cref="DownloadFileBpm"/> class.
    /// </summary>
    /// <param name="now">The clock, for tests; the system clock otherwise.</param>
    public DownloadFileBpm(Func<DateTime> now = null)
    {
        Now = now ?? (() => DateTime.UtcNow);
    }

    private Func<DateTime> Now { get; }
    private ConcurrentDictionary<string, Entry> Read { get; } = new();
    private ConcurrentDictionary<string, Lazy<Task>> Reading { get; } = new();
    private SemaphoreSlim Limiter { get; } = new SemaphoreSlim(Concurrency, Concurrency);
    private ILogger Log { get; } = Serilog.Log.ForContext<DownloadFileBpm>();

    /// <summary>
    ///     Gets what the file at <paramref name="filename"/> says of its tempo, or null if it has not been read yet.
    /// </summary>
    /// <remarks>Returns at once. A file not read yet, or not looked at for a while, is read in the background.</remarks>
    /// <param name="filename">The fully qualified filename.</param>
    /// <returns>The tags' tempo, or null.</returns>
    public FileBpm Of(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
        {
            return null;
        }

        Read.TryGetValue(filename, out var entry);

        if (entry is null || Now() - entry.CheckedAt >= FreshFor)
        {
            _ = ReadAsync(filename, entry);
        }

        return entry?.Bpm;
    }

    /// <summary>
    ///     Gets what the file at <paramref name="filename"/> says of its tempo, reading it first where it has not been
    ///     read, or not for a while.
    /// </summary>
    /// <param name="filename">The fully qualified filename.</param>
    /// <returns>The tags' tempo, or null where the file could not be read.</returns>
    public async Task<FileBpm> OfAsync(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
        {
            return null;
        }

        Read.TryGetValue(filename, out var entry);

        if (entry is null || Now() - entry.CheckedAt >= FreshFor)
        {
            await ReadAsync(filename, entry);
            Read.TryGetValue(filename, out entry);
        }

        return entry?.Bpm;
    }

    /// <summary>
    ///     Records what the file at <paramref name="filename"/> says now, for a caller that has just written it.
    /// </summary>
    /// <param name="filename">The fully qualified filename.</param>
    /// <param name="bpm">The tags' tempo.</param>
    public void Set(string filename, FileBpm bpm)
    {
        var info = new FileInfo(filename);
        Read[filename] = new Entry(bpm, info.Exists ? info.Length : -1, info.Exists ? info.LastWriteTimeUtc : default, Now());
    }

    // reads the file's tags, or only looks at its size and time where an answer from before still matches them; one
    // read per file at a time
    private Task ReadAsync(string filename, Entry previous)
    {
        Lazy<Task> read = null;
        read = new Lazy<Task>(() => Task.Run(async () =>
        {
            await Limiter.WaitAsync();

            try
            {
                var info = new FileInfo(filename);
                var size = info.Exists ? info.Length : -1;
                var time = info.Exists ? info.LastWriteTimeUtc : default;

                if (previous is not null && previous.Size == size && previous.Time == time)
                {
                    Read[filename] = previous with { CheckedAt = Now() };
                    return;
                }

                if (BpmTags.TryRead(filename, out var bpm))
                {
                    Read[filename] = new Entry(bpm, size, time, Now());
                }
                else
                {
                    Log.Debug("Could not read the tags of {Filename}, will ask again", filename);
                }
            }
            catch (Exception ex)
            {
                Log.Debug("Could not read the tags of {Filename}, will ask again: {Message}", filename, ex.Message);
            }
            finally
            {
                Limiter.Release();
                Reading.TryRemove(KeyValuePair.Create(filename, read));
            }
        }));

        return Reading.GetOrAdd(filename, read).Value;
    }

    private sealed record Entry(FileBpm Bpm, long Size, DateTime Time, DateTime CheckedAt);
}
