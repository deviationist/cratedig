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
    /// <param name="progress">Called with how far into the source the copy has got, in seconds, as ffmpeg says; or null.</param>
    /// <param name="cancellationToken">A token to cancel the conversion.</param>
    /// <returns>The operation context.</returns>
    Task ConvertAsync(string source, string destination, IReadOnlyList<string> arguments, Action<double> progress = null, CancellationToken cancellationToken = default);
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
    public Task ConvertAsync(string source, string destination, IReadOnlyList<string> arguments, Action<double> progress = null, CancellationToken cancellationToken = default)
        => MediaTool.RunAsync(Ffmpeg, new[]
        {
            // one thread to decode as well as to encode: a laptop converting a folder in the background should not
            // spin up its fans for it
            "-v", "error", "-nostdin", "-y", "-threads", "1",
        }.Concat(progress is null ? [] : ["-progress", "pipe:1", "-nostats"]).Concat(MediaTool.InputGuard).Concat(new[]
        {
            "-i", source,
        }).Concat(arguments).Append(destination), Timeout, capture: false, cancellationToken, sink: progress is null ? null : new ProgressLines(progress), lowPriority: true);
}

/// <summary>
///     ffmpeg's <c>-progress</c> output, read as it is written: each block's time reached in the source, in seconds.
/// </summary>
public sealed class ProgressLines : System.IO.Stream
{
    private readonly StringBuilder line = new();

    /// <summary>
    ///     Initializes a new instance of the <see cref="ProgressLines"/> class.
    /// </summary>
    /// <param name="report">Called with each time reached, in seconds.</param>
    public ProgressLines(Action<double> report)
    {
        Report = report;
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    private Action<double> Report { get; }

    /// <summary>
    ///     The time reached that a line of ffmpeg's progress gives, in seconds, or null for any other line.
    /// </summary>
    /// <remarks>
    ///     <c>out_time_us</c>, and the older <c>out_time_ms</c>, which despite its name is in microseconds too; before
    ///     the first packet ffmpeg writes <c>N/A</c>.
    /// </remarks>
    /// <param name="text">The line.</param>
    /// <returns>The seconds, or null.</returns>
    public static double? SecondsIn(string text)
    {
        var at = text.IndexOf('=');

        if (at < 0 || text[..at] is not ("out_time_us" or "out_time_ms"))
        {
            return null;
        }

        return long.TryParse(text[(at + 1)..].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var micro) && micro >= 0
            ? micro / 1_000_000d
            : null;
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        foreach (var b in buffer)
        {
            if (b == '\n')
            {
                if (SecondsIn(line.ToString()) is { } seconds)
                {
                    Report(seconds);
                }

                line.Clear();
            }
            else if (b != '\r')
            {
                line.Append((char)b);
            }
        }
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Write(buffer, offset, count);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override System.Threading.Tasks.ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Write(buffer.Span);
        return default;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();
}
