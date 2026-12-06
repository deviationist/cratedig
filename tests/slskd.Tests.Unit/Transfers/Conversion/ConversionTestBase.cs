// <copyright file="ConversionTestBase.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Conversion;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using slskd.Files;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;
using Xunit;
using Transfer = slskd.Transfers.Transfer;
using TransferDirection = Soulseek.TransferDirection;
using TransferStates = Soulseek.TransferStates;

/// <summary>
///     What the tests of the conversion service on real files share: a temporary downloads directory, tones made with
///     ffmpeg (a generated sine, never anyone's music), finished downloads for them, and a service over both.
/// </summary>
public abstract class ConversionTestBase : IDisposable
{
    protected ConversionTestBase()
    {
        Root = Path.Combine(Path.GetTempPath(), $"slskd.conversion.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Downloads);
    }

    protected List<Transfer> DownloadList { get; } = [];
    protected List<Transfer> Updated { get; } = [];
    protected string Root { get; }
    protected string Downloads => Path.Combine(Root, "downloads");

    public void Dispose() => Directory.Delete(Root, recursive: true);

    protected static bool Has(string executable)
    {
        try
        {
            Run(executable, "-version");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    protected static bool HaveFfmpeg() => Has("ffmpeg") && Has("ffprobe");

    protected static string Run(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(error);
        }

        return output;
    }

    // the queue runs in the background; a conversion of a five-second tone takes well under a second. bounded, and
    // returns as soon as it is true
    protected static async Task<T> Until<T>(Func<T> read, Func<T, bool> done)
    {
        for (var i = 0; i < 300; i++)
        {
            var value = read();

            if (value is not null && done(value))
            {
                return value;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("the conversion did not finish within 15 seconds");
    }

    protected static bool Over(ConversionStatus status)
        => status.State is not (ConversionStates.Queued or ConversionStates.Converting);

    /// <summary>
    ///     The first audio stream of a file and its container, as ffprobe itself reads them.
    /// </summary>
    protected static (JsonElement Audio, JsonElement Format) Probe(string path)
    {
        var root = JsonDocument.Parse(Run(
            "ffprobe",
            "-v",
            "error",
            "-show_entries",
            "stream=codec_type,codec_name,sample_rate,bit_rate,bits_per_raw_sample,bits_per_sample:format=duration,format_name,bit_rate",
            "-of",
            "json",
            path)).RootElement;
        var audio = root.GetProperty("streams").EnumerateArray().First(s => s.GetProperty("codec_type").GetString() == "audio");

        return (audio, root.GetProperty("format"));
    }

    // a five-second stereo tone, with a title and an artist; the codec arguments say what it is encoded as
    protected string Tone(string relative, int rate, string[] codec)
    {
        var path = Path.Combine(Downloads, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        var arguments = new List<string> { "-v", "error", "-y", "-f", "lavfi", "-i", $"sine=frequency=440:duration=5:sample_rate={rate}", "-ac", "2", "-metadata", "title=Test Tone", "-metadata", "artist=Test Artist" };
        arguments.AddRange(codec);
        arguments.Add(path);
        Run("ffmpeg", [.. arguments]);

        return path;
    }

    protected string Flac(string relative, int rate = 44100) => Tone(relative, rate, ["-c:a", "flac"]);

    protected Transfer Finished(string localFilename)
    {
        var download = new Transfer
        {
            Id = Guid.NewGuid(),
            Direction = TransferDirection.Download,
            Username = "somebody",
            Filename = "remote\\" + Path.GetFileName(localFilename),
            LocalFilename = localFilename,
            State = TransferStates.Completed | TransferStates.Succeeded,
        };

        DownloadList.Add(download);
        return download;
    }

    protected ConversionService Service(slskd.Options.TransfersOptions.ConversionOptions conversion, IConversionTool tool = null, slskd.Events.EventBus bus = null, ConversionHistory history = null, ConversionFiles files = null)
    {
        var options = new slskd.Options
        {
            Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Path.Combine(Root, "incomplete") },
            Transfers = new slskd.Options.TransfersOptions { Conversion = conversion },
        };

        var monitor = new TestOptionsMonitor<slskd.Options>(options);
        var downloadService = new Mock<IDownloadService>();

        downloadService
            .Setup(d => d.Find(It.IsAny<Expression<Func<Transfer, bool>>>()))
            .Returns((Expression<Func<Transfer, bool>> e) => DownloadList.FirstOrDefault(e.Compile()));
        downloadService
            .Setup(d => d.Update(It.IsAny<Transfer>()))
            .Callback((Transfer t) => Updated.Add(t));

        return new ConversionService(monitor, downloadService.Object, new FileService(monitor), tool ?? new ConversionTool(monitor), bus, history: history, files: files);
    }

    /// <summary>
    ///     The real ffmpeg and ffprobe, with a hook before each conversion and one after it, for what a test wants to
    ///     go wrong or to watch.
    /// </summary>
    protected sealed class HookedTool : IConversionTool
    {
        public HookedTool()
        {
            var monitor = new TestOptionsMonitor<slskd.Options>(new slskd.Options());
            Real = new ConversionTool(monitor);
        }

        /// <summary>
        ///     Gets or sets what runs in place of the real conversion: it is given the real one to call, the source, the
        ///     destination, the arguments and the token.
        /// </summary>
        public Func<Func<Task>, string, string, IReadOnlyList<string>, CancellationToken, Task> OnConvert { get; set; }

        public List<string> Converted { get; } = [];

        private ConversionTool Real { get; }

        public Task<string> ProbeAsync(string path, CancellationToken cancellationToken = default) => Real.ProbeAsync(path, cancellationToken);

        public Task ConvertAsync(string source, string destination, IReadOnlyList<string> arguments, Action<double> progress = null, CancellationToken cancellationToken = default)
        {
            lock (Converted)
            {
                Converted.Add(source);
            }

            Task Real_() => Real.ConvertAsync(source, destination, arguments, progress, cancellationToken);
            return OnConvert is null ? Real_() : OnConvert(Real_, source, destination, arguments, cancellationToken);
        }
    }
}
