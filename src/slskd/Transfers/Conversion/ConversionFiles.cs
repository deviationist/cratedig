// <copyright file="ConversionFiles.cs" company="Robert S.">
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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using slskd.Player;

/// <summary>
///     A file that is not a download, registered to be converted.
/// </summary>
/// <param name="Id">The id it is converted by, in place of a download's.</param>
/// <param name="Path">Its absolute path.</param>
/// <param name="Name">Its name.</param>
public record ConversionFile(Guid Id, string Path, string Name)
{
    /// <summary>
    ///     Gets its size in bytes, as it was when it was registered, or null where it could not be read.
    /// </summary>
    public long? Size { get; init; }
}

/// <summary>
///     A path that was not registered, and why.
/// </summary>
/// <param name="Path">The path, as it was sent.</param>
/// <param name="Reason">Why, as a clause ("there is no such file or folder").</param>
public record ConversionFileRefusal(string Path, string Reason);

/// <summary>
///     The files that are not downloads that may be converted: those the Mac app was handed, by a drop on its window
///     or its file picker, and registered here by path. See docs/audio-conversion.md, "Files that are not downloads".
/// </summary>
/// <remarks>
///     <para>
///         A conversion names a file by the id it was given here, never by a path, so it converts only what was
///         registered. A folder brings the audio files under it, in its subfolders too, but not hidden ones or those
///         behind a link.
///     </para>
///     <para>
///         Held in memory, each for <see cref="Lifetime"/> after it was last used: long enough for a dialog left open,
///         and a file registered again keeps its id.
///     </para>
/// </remarks>
public class ConversionFiles
{
    /// <summary>
    ///     How long a file stays registered after it was last used.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    // the order files were registered in, for All
    private long registered;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ConversionFiles"/> class.
    /// </summary>
    /// <param name="clock">The time now, in UTC; the system's when not given.</param>
    public ConversionFiles(Func<DateTime> clock = null)
    {
        Clock = clock ?? (() => DateTime.UtcNow);
    }

    private Func<DateTime> Clock { get; }
    private ConcurrentDictionary<Guid, Entry> Entries { get; } = new();
    private ConcurrentDictionary<string, Guid> Ids { get; } = new(StringComparer.Ordinal);

    // the folders the app's picker chose for copies; Windows names a folder in any case
    private ConcurrentDictionary<string, bool> Folders { get; } = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>
    ///     Registers a folder chosen in the app for the copies of files that are not downloads.
    /// </summary>
    /// <param name="path">The folder's absolute path.</param>
    /// <returns>Null when it is registered, or else why not.</returns>
    public string RegisterFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !Directory.Exists(path))
        {
            return $"'{path}' is not an absolute path to a folder that exists";
        }

        Folders[Normal(path)] = true;
        return null;
    }

    /// <summary>
    ///     Whether <paramref name="path"/> is a folder registered with <see cref="RegisterFolder"/>.
    /// </summary>
    /// <param name="path">The folder's absolute path.</param>
    /// <returns>True when it is.</returns>
    public bool HasFolder(string path)
        => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && Folders.ContainsKey(Normal(path));

    /// <summary>
    ///     Registers files and the audio files under folders, up to a number of files.
    /// </summary>
    /// <param name="paths">Absolute paths of files and folders.</param>
    /// <param name="limit">The most files registered; those past it are refused.</param>
    /// <returns>The files registered, in the order given (a folder's in name order), and the paths refused.</returns>
    public (List<ConversionFile> Files, List<ConversionFileRefusal> Refused) Register(IEnumerable<string> paths, int limit)
    {
        Prune();

        var files = new List<ConversionFile>();
        var refused = new List<ConversionFileRefusal>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string path)
        {
            if (!seen.Add(path))
            {
                return;
            }

            if (files.Count >= limit)
            {
                refused.Add(new ConversionFileRefusal(path, $"more than {limit} files were sent at once"));
                return;
            }

            files.Add(Enter(path));
        }

        foreach (var sent in paths ?? [])
        {
            if (string.IsNullOrWhiteSpace(sent) || !Path.IsPathFullyQualified(sent))
            {
                refused.Add(new ConversionFileRefusal(sent, "it is not an absolute path"));
                continue;
            }

            var path = Path.GetFullPath(sent);

            if (Directory.Exists(path))
            {
                var inside = AudioUnder(path);

                if (inside.Count == 0)
                {
                    refused.Add(new ConversionFileRefusal(sent, "there are no audio files in it"));
                }

                inside.ForEach(Add);
                continue;
            }

            if (!File.Exists(path))
            {
                refused.Add(new ConversionFileRefusal(sent, "there is no such file or folder"));
                continue;
            }

            if (!Codecs.Playable.Contains(Path.GetExtension(path)))
            {
                refused.Add(new ConversionFileRefusal(sent, "it is not an audio file conversion reads"));
                continue;
            }

            Add(path);
        }

        return (files, refused);
    }

    /// <summary>
    ///     A registered file, which stays registered for <see cref="Lifetime"/> from now; or null.
    /// </summary>
    /// <param name="id">Its id.</param>
    /// <returns>The file, or null when no file has that id, or it has expired.</returns>
    public ConversionFile Find(Guid id)
    {
        if (!Entries.TryGetValue(id, out var entry))
        {
            return null;
        }

        var now = Clock();

        if (now - entry.Used > Lifetime)
        {
            Forget(entry.File);
            return null;
        }

        Entries[id] = entry with { Used = now };
        return entry.File;
    }

    /// <summary>
    ///     The files registered and not expired, in the order they were registered.
    /// </summary>
    /// <returns>The files.</returns>
    public List<ConversionFile> All()
    {
        Prune();
        return Entries.Values.OrderBy(e => e.Order).Select(e => e.File).ToList();
    }

    /// <summary>
    ///     Forgets the files for which <paramref name="ended"/> says yes: their ids name nothing from now on.
    /// </summary>
    /// <param name="ended">Whether a file is done with.</param>
    /// <returns>The files forgotten.</returns>
    public List<ConversionFile> Forget(Func<ConversionFile, bool> ended)
    {
        var gone = Entries.Values.Select(e => e.File).Where(ended).ToList();
        gone.ForEach(Forget);
        return gone;
    }

    // the audio files under a folder and its subfolders, sorted, leaving out hidden files and folders and links, which
    // could lead anywhere, out of the folder or round in a loop
    private static List<string> AudioUnder(string folder)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };

        // a name that starts with a dot is hidden on Unix, where the enumeration skips it; Windows hides by attribute
        // only, so a folder named for the dot is skipped here, not left to the enumeration
        return Directory.EnumerateFiles(folder, "*", options)
            .Where(path => !Path.GetRelativePath(folder, path).Split(Path.DirectorySeparatorChar).Any(segment => segment.StartsWith('.'))
                && Codecs.Playable.Contains(Path.GetExtension(path)))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private ConversionFile Enter(string path)
    {
        var now = Clock();

        // registered again, the same id: a dialog still open on it goes on naming the same file
        if (Ids.TryGetValue(path, out var known) && Entries.TryGetValue(known, out var entry) && now - entry.Used <= Lifetime)
        {
            Entries[known] = entry with { Used = now };
            return entry.File;
        }

        var file = new ConversionFile(Guid.NewGuid(), path, Path.GetFileName(path)) { Size = SizeOf(path) };
        Entries[file.Id] = new Entry(file, now, Interlocked.Increment(ref registered));
        Ids[path] = file.Id;
        return file;
    }

    private static string Normal(string folder)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    private static long? SizeOf(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Forget(ConversionFile file)
    {
        Entries.TryRemove(file.Id, out _);
        Ids.TryRemove(new KeyValuePair<string, Guid>(file.Path, file.Id));
    }

    private void Prune()
    {
        var now = Clock();

        foreach (var entry in Entries.Values.Where(e => now - e.Used > Lifetime).ToList())
        {
            Forget(entry.File);
        }
    }

    private sealed record Entry(ConversionFile File, DateTime Used, long Order);
}
