// <copyright file="PreviewFormat.cs" company="Robert S.">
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

namespace slskd.Player.Previews;

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;

/// <summary>
///     What the first bytes of a file say about whether its start can be played on its own.
/// </summary>
public enum HeadVerdict
{
    /// <summary>
    ///     Not enough has arrived to say.
    /// </summary>
    NeedMore,

    /// <summary>
    ///     Nothing in the first bytes stands in the way; the decoder has the last word.
    /// </summary>
    Playable,

    /// <summary>
    ///     An MP4 file whose index (the <c>moov</c> box) comes after its audio, so no decoder can read its start
    ///     without its end.
    /// </summary>
    IndexAtEnd,
}

/// <summary>
///     Which remote files a preview is offered for, and the one layout that rules a preview out early.
/// </summary>
/// <remarks>
///     <para>
///         Every format in <see cref="Codecs.Playable"/> but one family is read front to back: MP3 and AAC frames,
///         FLAC and WavPack blocks, Ogg pages, and WAV, AIFF, APE and WMA headers that come before the audio. The
///         exception is MP4 (M4A, ALAC, AAC in MP4): its index can sit at the end of the file, after the audio, which
///         is how most encoders write it unless told otherwise. Without the index the start is unreadable.
///     </para>
///     <para>
///         That is decided from the first boxes, so a transfer that could only waste the peer's upload is stopped
///         after a few kilobytes rather than after the whole budget.
///     </para>
/// </remarks>
public static class PreviewFormat
{
    /// <summary>
    ///     The bytes kept from the start of a transfer to judge it by.
    /// </summary>
    public const int HeadSize = 64 * 1024;

    // top-level MP4 boxes a file may open with
    private static readonly string[] Mp4Openers = ["ftyp", "moov", "mdat", "free", "skip", "wide", "pdin"];

    /// <summary>
    ///     The extension of a remote filename, which is a Windows path as often as not.
    /// </summary>
    /// <param name="filename">The remote filename.</param>
    /// <returns>The extension with its dot, or empty.</returns>
    public static string Extension(string filename)
    {
        var name = (filename ?? string.Empty).Split('/', '\\').Last();
        var dot = name.LastIndexOf('.');

        return dot > 0 ? name[dot..] : string.Empty;
    }

    /// <summary>
    ///     Whether a preview is offered for a remote file: one the player reads, by its name. Its bytes are judged
    ///     again as they arrive, and by ffmpeg.
    /// </summary>
    /// <param name="filename">The remote filename.</param>
    /// <returns>A value indicating whether it may be previewed.</returns>
    public static bool IsPreviewable(string filename) => Codecs.Playable.Contains(Extension(filename));

    /// <summary>
    ///     Judges the first bytes of a file.
    /// </summary>
    /// <param name="head">The bytes from the start of the file, as many as have arrived.</param>
    /// <param name="complete">True when no more of the head is coming: it is full, or the file ended.</param>
    /// <returns>The verdict.</returns>
    public static HeadVerdict Inspect(ReadOnlySpan<byte> head, bool complete)
    {
        if (head.Length < 8)
        {
            return complete ? HeadVerdict.Playable : HeadVerdict.NeedMore;
        }

        // by content, not by name: a peer chooses the name
        if (!Mp4Openers.Contains(Encoding.ASCII.GetString(head.Slice(4, 4))))
        {
            return HeadVerdict.Playable;
        }

        long offset = 0;

        while (true)
        {
            if (offset + 8 > head.Length)
            {
                // past what was kept with neither box seen -- a large padding box, say. the decoder decides
                return complete ? HeadVerdict.Playable : HeadVerdict.NeedMore;
            }

            var at = (int)offset;
            long size = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(at, 4));
            var type = Encoding.ASCII.GetString(head.Slice(at + 4, 4));

            if (type == "moov")
            {
                return HeadVerdict.Playable;
            }

            if (type == "mdat")
            {
                return HeadVerdict.IndexAtEnd;
            }

            if (size == 1)
            {
                // a 64-bit size follows the type
                if (offset + 16 > head.Length)
                {
                    return complete ? HeadVerdict.Playable : HeadVerdict.NeedMore;
                }

                size = (long)Math.Min(BinaryPrimitives.ReadUInt64BigEndian(head.Slice(at + 8, 8)), long.MaxValue);
            }

            if (size < 8)
            {
                // 0 runs to the end of the file; anything else under a header's length is malformed. either way the
                // decoder decides
                return HeadVerdict.Playable;
            }

            offset += size;
        }
    }
}
