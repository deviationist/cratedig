// <copyright file="FolderConnector.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

/// <summary>
///     The <c>folder</c> connector: files copied (or moved) into a folder, such as one another program watches, inside
///     the server, so it works in the Docker image with the folder mounted.
/// </summary>
/// <remarks>
///     <para>
///         Settings: <c>directory</c>, an absolute path, required; <c>mode</c>, <c>copy</c> (the default) or
///         <c>move</c>, the destination's default, which a send can change.
///     </para>
///     <para>
///         <b>Safe landing.</b> A file is written under a hidden temporary name in the folder (<c>.name.id.partial</c>,
///         which a watcher ignores), flushed to the disk, checked by size, and only then renamed to its name. A program
///         watching the folder never sees half a file under the final name.
///     </para>
///     <para>
///         <b>Already there.</b> Before anything is written, a file with the name is compared: the same size and
///         content (SHA-256) is <see cref="SendResultKinds.Already"/>, nothing written; anything else is refused with
///         <see cref="SendCodes.Exists"/>, unless the send asked to replace it. Never a silent "(2)" copy.
///     </para>
///     <para>
///         <b>Move</b> is a copy landed as above and then the download's file removed, so it works across disks and
///         mounts, and the download's file is never removed before its copy is whole.
///     </para>
/// </remarks>
public class FolderConnector : ISendConnector
{
    /// <summary>
    ///     The kind a destination names to use this connector.
    /// </summary>
    public const string KindName = "folder";

    private const int BufferSize = 1024 * 1024;

    // how long since its last write a hidden file in the making is taken to be one a crash left
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    public string Kind => KindName;

    private ILogger Log { get; } = Serilog.Log.ForContext<FolderConnector>();

    /// <summary>
    ///     The name of the hidden file a delivery is written to before it is renamed into place.
    /// </summary>
    /// <param name="name">The name it is to have.</param>
    /// <returns>The hidden name.</returns>
    public static string PartialName(string name) => $".{name}.{Guid.NewGuid():N}.partial";

    /// <summary>
    ///     Whether a name is one of this connector's hidden files in the making.
    /// </summary>
    /// <param name="name">A file name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsPartial(string name) => name.StartsWith('.') && name.EndsWith(".partial", StringComparison.Ordinal);

    /// <summary>
    ///     The SHA-256 of a file's content, read from start to end.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The hash.</returns>
    public static async Task<byte[]> HashAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        return await SHA256.HashDataAsync(stream, cancellationToken);
    }

    /// <inheritdoc/>
    public IEnumerable<string> Validate(SendDestination destination)
    {
        var directory = destination.Setting("directory");

        if (string.IsNullOrWhiteSpace(directory))
        {
            yield return $"the folder destination '{destination.Name}' has no directory";
        }
        else if (!Path.IsPathFullyQualified(directory) || FileSafety.ContainsTraversalSegments(directory))
        {
            yield return $"the folder destination '{destination.Name}' has a directory that is not an absolute path: {directory}";
        }

        var mode = destination.Setting("mode")?.Trim().ToLowerInvariant();

        if (mode is not null and not (SendModes.Copy or SendModes.Move))
        {
            yield return $"the folder destination '{destination.Name}' has mode '{mode}': copy or move";
        }

        foreach (var key in destination.Settings?.Keys ?? [])
        {
            if (!key.Equals("directory", StringComparison.OrdinalIgnoreCase) && !key.Equals("mode", StringComparison.OrdinalIgnoreCase))
            {
                yield return $"the folder destination '{destination.Name}' has a setting '{key}' the folder connector does not know: directory, mode";
            }
        }
    }

    /// <inheritdoc/>
    public SendCapabilities Capabilities(SendDestination destination)
    {
        var move = destination.Setting("mode")?.Trim().ToLowerInvariant() == SendModes.Move;

        return new SendCapabilities
        {
            Names = true,
            Replace = true,
            MaxBatch = 1,
            Modes = move ? [SendModes.Move, SendModes.Copy] : [SendModes.Copy, SendModes.Move],
        };
    }

    /// <inheritdoc/>
    public Task<SendReadiness> CheckAsync(SendDestination destination, CancellationToken cancellationToken = default)
    {
        // a folder on a drive that is not connected, or a mount that is not there: waiting, never written elsewhere
        var directory = destination.Setting("directory");
        return Task.FromResult(Directory.Exists(directory) ? SendReadiness.Yes : SendReadiness.Wait(NotThere(directory)));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SendResult>> SendAsync(SendDestination destination, IReadOnlyList<SendItem> batch, IProgress<SendProgress> progress, CancellationToken cancellationToken = default)
    {
        var results = new List<SendResult>();

        foreach (var item in batch)
        {
            results.Add(await DeliverAsync(destination, item, progress, cancellationToken));
        }

        return results;
    }

    private static string NotThere(string directory) => $"the folder {directory} is not there: is its drive connected, or its volume mounted?";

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

    // the same size and content: the same file
    private static async Task<bool> SameAsync(string source, string target, CancellationToken cancellationToken)
    {
        if (new FileInfo(source).Length != new FileInfo(target).Length)
        {
            return false;
        }

        var a = await HashAsync(source, cancellationToken);
        var b = await HashAsync(target, cancellationToken);
        return a.AsSpan().SequenceEqual(b);
    }

    // written under the hidden name, flushed to the disk, and checked by size
    private static async Task CopyAsync(SendItem item, string partial, IProgress<SendProgress> progress, CancellationToken cancellationToken)
    {
        await using (var source = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true))
        await using (var target = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
        {
            var buffer = new byte[BufferSize];
            var length = source.Length;
            long written = 0;
            var shown = -1;
            int read;

            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                written += read;

                var percent = length > 0 ? (int)(written * 100 / length) : 100;

                if (percent != shown)
                {
                    shown = percent;
                    progress?.Report(new SendProgress(item.SendId, percent / 100d));
                }
            }

            await target.FlushAsync(cancellationToken);

            // to the disk, not only to the system's cache: what the rename makes visible must be there after a crash
            target.Flush(flushToDisk: true);
        }

        var made = new FileInfo(partial).Length;
        var expected = new FileInfo(item.Path).Length;

        if (made != expected)
        {
            throw new IOException($"the copy is {made} bytes, and its file {expected}");
        }
    }

    // the download's own file removed, where the send moves it, once its copy is in place
    private static async Task<SendResult> Landed(SendResult result, SendItem item, CancellationToken cancellationToken)
    {
        if (item.Mode != SendModes.Move || item.RemoveOriginal is null)
        {
            return result;
        }

        var problem = await item.RemoveOriginal(cancellationToken);

        return problem is null
            ? result with { OriginalRemoved = true, Reason = $"{result.Reason}; the download's file was removed" }
            : result with { Reason = $"{result.Reason}; the download's file could not be removed: {problem}" };
    }

    private static SendResult DifferentFile(SendItem item, SendDestination destination)
        => SendResult.Refused($"a different file named {item.Name} is in {destination.Label} already", SendCodes.Exists);

    private static SendResult AlreadyThere(string target, SendItem item, SendDestination destination)
        => SendResult.Already(target, item.Name, $"{item.Name} was in {destination.Label} already");

    private async Task<SendResult> DeliverAsync(SendDestination destination, SendItem item, IProgress<SendProgress> progress, CancellationToken cancellationToken)
    {
        var directory = destination.Setting("directory");
        var problem = SendNames.Problem(item.Name);

        if (problem is not null)
        {
            return SendResult.Refused($"not sent: {problem}");
        }

        if (!Directory.Exists(directory))
        {
            return SendResult.Waiting(NotThere(directory));
        }

        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var target = Path.GetFullPath(Path.Combine(folder, item.Name));

        // a name is a plain file name (SendNames), so this holds; checked all the same, as everywhere a path is made
        if (!string.Equals(Path.GetDirectoryName(target), folder, StringComparison.Ordinal))
        {
            return SendResult.Refused($"not sent: the name {item.Name} leaves the folder");
        }

        if (!File.Exists(item.Path))
        {
            return SendResult.Refused("not sent: its file is gone", SendCodes.Gone);
        }

        var existing = new FileInfo(target);

        // a link in the destination could send the copy anywhere: never written through, never replaced
        if (existing.LinkTarget is not null || Directory.Exists(target))
        {
            return SendResult.Refused($"not sent: {item.Name} in {destination.Label} is a link or a folder", SendCodes.Exists);
        }

        var replacing = existing.Exists;

        if (replacing)
        {
            if (await SameAsync(item.Path, target, cancellationToken))
            {
                return await Landed(AlreadyThere(target, item, destination), item, cancellationToken);
            }

            if (!item.Replace)
            {
                return DifferentFile(item, destination);
            }
        }

        // a hidden file a crash left for this name is this connector's own, and goes. One still being written (by
        // another destination with the same folder) has been written to within the last minutes, and stays
        foreach (var stale in Directory.EnumerateFiles(folder, $".{item.Name}.*.partial"))
        {
            if (File.GetLastWriteTimeUtc(stale) < DateTime.UtcNow - StaleAfter)
            {
                TryDelete(stale);
            }
        }

        var partial = Path.Combine(folder, PartialName(item.Name));

        try
        {
            await CopyAsync(item, partial, progress, cancellationToken);

            try
            {
                // the rename is the moment the file appears under its name: whole, or not at all
                File.Move(partial, target, overwrite: item.Replace);
            }
            catch (IOException) when (!item.Replace && File.Exists(target))
            {
                // another file took the name while this one was written
                return await SameAsync(item.Path, target, cancellationToken)
                    ? await Landed(AlreadyThere(target, item, destination), item, cancellationToken)
                    : DifferentFile(item, destination);
            }

            Log.Information("Sent {Name} to {Destination}", item.Name, destination.Name);

            var words = replacing ? $"replaced {item.Name} in {destination.Label}" : $"sent to {destination.Label} as {item.Name}";
            return await Landed(SendResult.Sent(target, item.Name, words), item, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("Could not send {Name} to {Destination}: {Message}", item.Name, destination.Name, ex.Message);
            return SendResult.Failed(ex.Message);
        }
        finally
        {
            TryDelete(partial);
        }
    }
}
