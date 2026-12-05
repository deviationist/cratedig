// <copyright file="ConversionTool.cs" company="Robert S.">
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

namespace slskd.Transfers.Conversion;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using slskd.Player;

/// <summary>
///     What conversion needs from ffmpeg and ffprobe.
/// </summary>
public interface IConversionTool
{
    /// <summary>
    ///     What ffprobe says of a file's streams -- its audio and its cover -- and its container, as its JSON.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">A token to cancel the probe.</param>
    /// <returns>The JSON.</returns>
    Task<string> ProbeAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Converts a whole file, at the lowest CPU priority.
    /// </summary>
    /// <param name="source">The source file.</param>
    /// <param name="destination">Where to write the copy.</param>
    /// <param name="arguments">The output arguments, from <see cref="ConversionRule.Arguments"/>.</param>
    /// <param name="cancellationToken">A token to cancel the conversion.</param>
    /// <returns>The operation context.</returns>
    Task ConvertAsync(string source, string destination, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
}

/// <summary>
///     ffmpeg and ffprobe for conversion, as child processes, with the executables the player is configured with.
/// </summary>
/// <remarks>
///     Not the player's transcode: that one stops at <see cref="Codecs.MaxSeconds"/>, which would cut a two-hour set in
///     half, and it is in a hurry, where a conversion is work nobody is waiting on. So it runs on one thread, under the
///     lowest priority, with a timeout long enough for the longest file on a slow disk.
/// </remarks>
public class ConversionTool : IConversionTool
{
    /// <summary>
    ///     How long one conversion gets before it is taken to be wedged.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

    /// <summary>
    ///     Initializes a new instance of the <see cref="ConversionTool"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    public ConversionTool(IOptionsMonitor<Options> optionsMonitor)
    {
        OptionsMonitor = optionsMonitor;
    }

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private string Ffmpeg => OptionsMonitor.CurrentValue.Player.Ffmpeg;
    private string Ffprobe => OptionsMonitor.CurrentValue.Player.Ffprobe;

    /// <inheritdoc/>
    public async Task<string> ProbeAsync(string path, CancellationToken cancellationToken = default)
    {
        var (_, stdout) = await MediaTool.RunAsync(Ffprobe, new[]
        {
            "-v", "error",
        }.Concat(MediaTool.InputGuard).Concat(new[]
        {
            "-show_entries",
            "stream=index,codec_type,codec_name,sample_rate,sample_fmt,channels,bits_per_raw_sample,bits_per_sample,bit_rate,width,height"
                + ":stream_disposition=attached_pic:format=format_name,duration,bit_rate,size",
            "-of", "json", path,
        }), MediaTool.ProbeTimeout, capture: true, cancellationToken);

        return Encoding.UTF8.GetString(stdout);
    }

    /// <inheritdoc/>
    public Task ConvertAsync(string source, string destination, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        => MediaTool.RunAsync(Ffmpeg, new[]
        {
            // one thread to decode as well as to encode: a laptop converting a folder in the background should not
            // spin up its fans for it
            "-v", "error", "-nostdin", "-y", "-threads", "1",
        }.Concat(MediaTool.InputGuard).Concat(new[]
        {
            "-i", source,
        }).Concat(arguments).Append(destination), Timeout, capture: false, cancellationToken, lowPriority: true);
}
