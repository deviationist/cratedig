// <copyright file="PreviewBudget.cs" company="Robert S.">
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

/// <summary>
///     How many bytes of a remote file a preview asks for.
/// </summary>
/// <remarks>
///     <para>
///         Soulseek sends a file from an offset to its end and has no way to ask for less, so a preview takes the
///         bytes it needs and then stops the transfer. How many that is comes from what the search said of the file:
///         its size over its length is the bytes in a second, which holds for any constant-rate encoding and is near
///         enough for a variable one.
///     </para>
///     <para>
///         Tags and cover art come first in most files and can run to a megabyte or more, so an allowance for them is
///         added. Without a length, the bitrate or the sample format stands in; without any of those, the cap does.
///     </para>
/// </remarks>
public static class PreviewBudget
{
    /// <summary>
    ///     What is added for the tags and cover art at the start of a file, in bytes.
    /// </summary>
    public const long HeadAllowance = 1024 * 1024;

    // a variable bitrate's average says little about its first seconds; a tenth more covers most of the difference
    private const double Margin = 1.1;

    /// <summary>
    ///     The bytes to fetch for <paramref name="seconds"/> of a file.
    /// </summary>
    /// <param name="size">The file's size in bytes, as the search reported it.</param>
    /// <param name="seconds">The seconds of audio wanted.</param>
    /// <param name="cap">The most to fetch, in bytes.</param>
    /// <param name="length">The file's length in seconds, if the search reported one.</param>
    /// <param name="bitRate">The file's bitrate in kbps, if the search reported one.</param>
    /// <param name="sampleRate">The file's sample rate in Hz, if the search reported one.</param>
    /// <param name="bitDepth">The file's bit depth, if the search reported one.</param>
    /// <returns>The bytes, never more than the file holds or than the cap.</returns>
    public static long Bytes(long size, int seconds, long cap, int? length = null, int? bitRate = null, int? sampleRate = null, int? bitDepth = null)
    {
        double? perSecond = null;

        if (length > 0)
        {
            perSecond = (double)size / length.Value;
        }
        else if (bitRate > 0)
        {
            perSecond = bitRate.Value * 1000d / 8;
        }
        else if (sampleRate > 0 && bitDepth > 0)
        {
            // stereo assumed; more channels are rare, and cost only the margin
            perSecond = sampleRate.Value * (bitDepth.Value / 8d) * 2;
        }

        var wanted = perSecond is null
            ? cap
            : HeadAllowance + (long)Math.Ceiling(perSecond.Value * Math.Max(seconds, 0) * Margin);

        var bounded = Math.Min(wanted, cap);

        return size > 0 ? Math.Min(size, bounded) : bounded;
    }
}
