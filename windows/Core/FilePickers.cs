// <copyright file="FilePickers.cs" company="Robert S.">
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

using System;
using System.Collections.Generic;
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>What the app's file pickers offer: the kinds of file, and the folder they open in.</summary>
public static class FilePickers
{
    /// <summary>
    ///     The extensions of the audio the server converts: the formats it reads (<c>AudioFormats.Readable</c> in
    ///     src/slskd/Transfers/Conversion/AudioFormats.cs: AIFF, WAV, FLAC, ALAC, MP3, AAC, Ogg Vorbis, Opus, WMA,
    ///     Monkey's Audio, WavPack), by the names their files carry. The server decides by what a file holds, not by
    ///     its name, so the picker's "All files" stays for a file named otherwise. The app does not share code with
    ///     the server: when a format joins that list, its extensions join this one.
    /// </summary>
    public static readonly IReadOnlyList<string> AudioExtensions =
    [
        "aiff", "aif", "aifc", "wav", "flac", "m4a", "alac", "mp3", "aac", "ogg", "oga", "opus", "wma", "ape", "wv",
    ];

    /// <summary>
    ///     The picker's kinds of file, as Windows' dialog reads them (<c>name|pattern|name|pattern</c>): audio files
    ///     first, so that a folder shows what can be converted, then all files.
    /// </summary>
    public static string ConvertFilter
        => $"Audio files|{string.Join(";", AudioExtensions.Select(extension => $"*.{extension}"))}|All files|*.*";

    /// <summary>
    ///     The folder a picker opens in: the one last chosen from in this run, while it is still there; failing that,
    ///     the user's Music folder; failing that, null, which leaves it to Windows. Never the process's working
    ///     folder, which is Windows' own when the app is started by a shortcut or a task.
    /// </summary>
    /// <param name="last">The folder last chosen from in this run, or null.</param>
    /// <param name="music">The user's Music folder, wherever they moved it; empty where Windows names none.</param>
    /// <param name="isFolder">Whether a folder is there.</param>
    public static string? StartFolder(string? last, string? music, Func<string, bool> isFolder)
    {
        foreach (var folder in new[] { last, music })
        {
            if (!string.IsNullOrWhiteSpace(folder) && isFolder(folder))
            {
                return folder;
            }
        }

        return null;
    }
}
