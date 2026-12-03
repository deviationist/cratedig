// <copyright file="SharedMusic.cs" company="Robert S.">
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

namespace slskd.Shares;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

/// <summary>
///     What is shared when <c>shares.music_only</c> is on: music, and the pictures that sit beside it.
/// </summary>
/// <remarks>
///     <para>
///         A share is a folder the user chose, and everything in it goes to anyone who asks. Pointed at the right folder
///         that is a music collection; pointed a level too high, or at a folder that holds more than music, it is also
///         someone's documents and photos. With this on, a file is shared only if it is audio, or a picture in a folder
///         that also holds audio, which is where cover art lives; a photo with no music beside it stays private. A folder
///         that ends up with nothing shared is left out altogether, so its name is not seen either.
///     </para>
///     <para>
///         Decided by extension, as the rest of Soulseek is: what a peer is offered is a file name. Off by default, so
///         a server shares what it always has.
///     </para>
/// </remarks>
public static class SharedMusic
{
    /// <summary>
    ///     Audio, by extension: what the player plays, and the lossless and older formats collections hold besides.
    /// </summary>
    public static readonly IReadOnlySet<string> Audio = new HashSet<string>(
        [
            ".mp3", ".flac", ".aiff", ".aif", ".aifc", ".wav", ".m4a", ".alac", ".aac", ".ogg", ".oga", ".opus",
            ".wma", ".ape", ".wv", ".dsf", ".dff", ".mpc", ".tta", ".mka",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Pictures, by extension: shared only beside audio, as cover art.
    /// </summary>
    public static readonly IReadOnlySet<string> Artwork = new HashSet<string>(
        [".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Whether the file named <paramref name="filename"/> is audio.
    /// </summary>
    /// <param name="filename">A file name or path.</param>
    /// <returns>True when it is.</returns>
    public static bool IsAudio(string filename) => Audio.Contains(Path.GetExtension(filename ?? string.Empty));

    /// <summary>
    ///     The files of one folder that are shared: its audio, and its pictures if it has any audio.
    /// </summary>
    /// <param name="filenames">The folder's files, by name or path.</param>
    /// <returns>The ones shared, in the order given.</returns>
    public static IEnumerable<string> Shared(IReadOnlyCollection<string> filenames)
    {
        var withAudio = filenames.Any(IsAudio);

        return filenames.Where(name =>
            IsAudio(name) || (withAudio && Artwork.Contains(Path.GetExtension(name ?? string.Empty))));
    }
}
