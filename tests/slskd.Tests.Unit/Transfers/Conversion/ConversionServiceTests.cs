// <copyright file="ConversionServiceTests.cs" company="Robert S.">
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
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Moq;
using slskd.Files;
using slskd.Transfers.Conversion;
using slskd.Transfers.Conversion.API;
using slskd.Transfers.Downloads;
using Xunit;
using Transfer = slskd.Transfers.Transfer;
using TransferDirection = Soulseek.TransferDirection;
using TransferStates = Soulseek.TransferStates;

/// <summary>
///     The service end to end, with the real ffmpeg where this machine has one: a generated tone, never anyone's music.
/// </summary>
public class ConversionServiceTests : IDisposable
{
    private readonly List<Transfer> downloads = [];
    private readonly List<Transfer> updated = [];

    public ConversionServiceTests()
    {
        Root = Path.Combine(Path.GetTempPath(), $"slskd.conversion.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Downloads);
    }

    private string Root { get; }
    private string Downloads => Path.Combine(Root, "downloads");

    public void Dispose() => Directory.Delete(Root, recursive: true);

    [Fact]
    public async Task A_24_bit_96_kHz_flac_becomes_a_checked_24_bit_48_kHz_aiff_for_the_xdj_rx2_with_its_tags_and_a_smaller_cover()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var source = Tone("01 Tone.flac", rate: 96000, codec: ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"], cover: true);
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Target = "pioneer-xdj-rx2" });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(source), "01 Tone.aiff"), status.Output);
        Assert.Equal("FLAC, lossless, 24-bit, 96 kHz", status.Source.Description);
        Assert.Equal("AIFF, lossless, 24-bit, 48 kHz", status.Copy.Description);
        Assert.StartsWith("AIFF, lossless, 24-bit, 48 kHz, Pioneer DJ XDJ-RX2 does not play FLAC; the original is kept", status.Message);

        // read back with ffprobe itself, not with anything of ours
        var probe = Probe(status.Output);
        var audio = probe.GetProperty("streams").EnumerateArray().First(s => s.GetProperty("codec_type").GetString() == "audio");
        var cover = probe.GetProperty("streams").EnumerateArray().First(s => s.GetProperty("codec_type").GetString() == "video");
        var tags = probe.GetProperty("format").GetProperty("tags");

        Assert.Equal("pcm_s24be", audio.GetProperty("codec_name").GetString());
        Assert.Equal("48000", audio.GetProperty("sample_rate").GetString());
        Assert.Equal("Test Tone", tags.GetProperty("title").GetString());
        Assert.Equal("Test Artist", tags.GetProperty("artist").GetString());
        Assert.Equal("mjpeg", cover.GetProperty("codec_name").GetString());
        Assert.Equal(800, cover.GetProperty("width").GetInt32());

        // the original is untouched, and nothing half-made is left behind
        Assert.True(File.Exists(source));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(source)).Length);
        Assert.Empty(updated);
    }

    [Fact]
    public async Task Replace_deletes_the_original_only_once_the_copy_is_checked_and_records_the_copy()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var source = Tone("02 Tone.flac", rate: 44100, codec: ["-c:a", "flac"]);
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Original = "replace" });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(status.Output));
        Assert.EndsWith("02 Tone.aiff", status.Output);
        Assert.Equal(status.Output, Assert.Single(updated).LocalFilename);
        Assert.Contains("the original was replaced", status.Message);
    }

    [Fact]
    public async Task A_folder_of_its_own_keeps_the_subfolders_and_an_mp3_the_device_plays_is_left()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var converted = Path.Combine(Root, "converted");
        var flac = Finished(Tone(Path.Combine("Peer", "Album", "03 Tone.flac"), rate: 44100, codec: ["-c:a", "flac"]));
        var mp3 = Finished(Tone("04 Tone.mp3", rate: 44100, codec: ["-c:a", "libmp3lame", "-b:a", "192k"]));
        var service = Service(new() { Enabled = true, Target = "pioneer-xdj-rx2", Destination = "folder", Directory = converted });

        var done = await service.ConvertAsync(flac.Id);
        var left = await service.ConvertAsync(mp3.Id);

        Assert.Equal(Path.Combine(converted, "Peer", "Album", "03 Tone.aiff"), done.Output);
        Assert.True(File.Exists(done.Output));
        Assert.Equal(ConversionStates.Left, left.State);
        Assert.Equal("left as it is: Pioneer DJ XDJ-RX2 plays it as it is", left.Message);
        Assert.Equal("MP3, lossy, 192 kbps, 44.1 kHz", left.Source.Description);
        Assert.Null(left.Copy);
    }

    [Fact]
    public async Task A_configured_rate_above_a_file_is_a_ceiling_it_keeps_its_own_and_the_copy_proves_it()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var source = Tone("05 Tone.flac", rate: 44100, codec: ["-c:a", "flac"]);
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Custom = new() { Format = "aiff", From = ["flac"], SampleRate = 96000 } });

        var preview = Assert.Single(await service.PreviewAsync([download.Id]));
        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionOutcomes.Convert, preview.Outcome);
        Assert.Equal("FLAC, lossless, 16-bit, 44.1 kHz", preview.Source.Description);
        Assert.Equal("AIFF, lossless, 16-bit, 44.1 kHz", preview.Copy.Description);
        // the preview names the copy as converting then does
        Assert.Equal("05 Tone.aiff", preview.CopyName);
        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(preview.CopyName, Path.GetFileName(status.Output));

        // what a size is estimated from, before; and the copy's real size, once it is made
        Assert.Equal(new FileInfo(source).Length, preview.Source.Size);
        Assert.True(preview.Source.Duration > 0);
        Assert.Equal(preview.Source.Duration, preview.Copy.Duration);
        Assert.Equal(preview.Source.Channels, preview.Copy.Channels);
        Assert.Null(preview.Copy.Size);
        Assert.Equal(new FileInfo(status.Output).Length, status.Copy.Size);
        Assert.Equal(preview.Source.Size, status.Source.Size);

        // asked again, that name is taken: the next copy's name says so
        Assert.Equal("05 Tone (converted).aiff", Assert.Single(await service.PreviewAsync([download.Id])).CopyName);

        // the file itself, read back by ffprobe: not raised to 96 kHz
        var audio = Probe(status.Output).GetProperty("streams").EnumerateArray().First(s => s.GetProperty("codec_type").GetString() == "audio");
        Assert.Equal("44100", audio.GetProperty("sample_rate").GetString());
    }

    [Fact]
    public async Task A_lossy_source_is_never_made_lossless_even_when_asked()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var download = Finished(Tone("06 Tone.mp3", rate: 44100, codec: ["-c:a", "libmp3lame", "-b:a", "128k"]));
        var service = Service(new() { Enabled = true, Custom = new() { Format = "flac", From = ["mp3"] } });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Refused, status.State);
        Assert.Equal("not converted: MP3 is lossy, and a FLAC made from it would pass for lossless", status.Message);
        Assert.False(status.Source.Lossless);
    }

    [Fact]
    public async Task A_target_asked_for_with_the_request_is_the_one_its_queued_conversion_uses()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var download = Finished(Tone("09 Tone.flac", rate: 48000, codec: ["-c:a", "flac"]));

        // configured for the XDJ-RX2, asked for a WAV at 44.1 kHz
        var service = Service(new() { Enabled = true, Target = "pioneer-xdj-rx2" });
        var target = service.TargetFor(new ConversionTargetRequest { Format = "wav", SampleRate = 44100 }, out var problem);

        Assert.Null(problem);
        Assert.Equal(new[] { download.Id }, service.Enqueue([download.Id], target: target).Queued);

        var status = await Until(() => service.StatusOf(download.Id), s => s.State is not (ConversionStates.Queued or ConversionStates.Converting));

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.EndsWith("09 Tone.wav", status.Output);
        Assert.Equal("WAV, lossless, 16-bit, 44.1 kHz", status.Copy.Description);
    }

    [Fact]
    public async Task The_api_takes_a_target_per_request_and_refuses_one_that_cannot_be_met_with_its_reason()
    {
        var controller = new ConversionsController(Service(new() { Enabled = true }));
        var ids = new List<Guid> { Guid.NewGuid() };

        var unknown = Assert.IsType<BadRequestObjectResult>(controller.Convert(new ConversionRequest { Ids = ids, Target = new() { Profile = "a-toaster" } }));
        Assert.StartsWith("There is no device profile 'a-toaster'", (string)unknown.Value);

        var invalid = Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = ids, Target = new() { Format = "mp3", SampleRate = 96000 } }));
        Assert.Equal("The target's sample rate must be one of 32000, 44100, 48000 for mp3, or unset", invalid.Value);

        var accepted = Assert.IsType<ObjectResult>(controller.Convert(new ConversionRequest { Ids = ids, Target = new() { Profile = "pioneer-cdj-3000" } }));
        Assert.Equal(202, accepted.StatusCode);
    }

    [Fact]
    public async Task A_requested_rate_is_a_ceiling_over_a_mixed_selection_each_file_at_its_own_or_the_ceiling()
    {
        if (!Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var low = Finished(Tone("10 Tone.flac", rate: 44100, codec: ["-c:a", "flac"]));
        var high = Finished(Tone("11 Tone.flac", rate: 96000, codec: ["-c:a", "flac"]));
        var lossy = Finished(Tone("12 Tone.mp3", rate: 44100, codec: ["-c:a", "libmp3lame", "-b:a", "128k"]));
        var controller = new ConversionsController(Service(new() { Enabled = true }));

        var result = Assert.IsType<OkObjectResult>(await controller.PreviewAsync(new ConversionRequest
        {
            Ids = [low.Id, high.Id, lossy.Id],
            Target = new() { Format = "aiff", SampleRate = 88200 },
        }));
        var previews = Assert.IsType<List<ConversionPreview>>(result.Value);

        // the 44.1 kHz file keeps 44.1, the 96 kHz file comes down to 88.2
        Assert.Equal(ConversionOutcomes.Convert, previews[0].Outcome);
        Assert.Equal("AIFF, lossless, 16-bit, 44.1 kHz", previews[0].Copy.Description);
        Assert.Equal(ConversionOutcomes.Convert, previews[1].Outcome);
        Assert.Equal("AIFF, lossless, 16-bit, 88.2 kHz", previews[1].Copy.Description);

        // and what lowering cannot meet is still refused: lossy audio into a lossless format
        Assert.Equal(ConversionOutcomes.Refuse, previews[2].Outcome);
        Assert.Equal("MP3 is lossy, and an AIFF made from it would pass for lossless", previews[2].Reason);
    }

    [Fact]
    public void Queuing_refuses_what_cannot_be_converted_and_queues_the_rest_once()
    {
        var file = Path.Combine(Downloads, "07.flac");
        File.WriteAllBytes(file, [1, 2, 3]);
        var finished = Finished(file);
        var running = Finished(file);
        running.State = TransferStates.InProgress;
        var cover = Finished(Path.Combine(Downloads, "cover.jpg"));
        File.WriteAllBytes(cover.LocalFilename, [1]);
        var stranger = Guid.NewGuid();

        // a tool that never finishes, so what was queued stays queued or converting while it is looked at
        var tool = new Mock<IConversionTool>();
        tool.Setup(t => t.ProbeAsync(It.IsAny<string>(), default)).Returns(new TaskCompletionSource<string>().Task);
        var service = Service(new() { Enabled = true }, tool.Object);

        var (queued, refused) = service.Enqueue([finished.Id, finished.Id, running.Id, cover.Id, stranger]);

        Assert.Equal(new[] { finished.Id }, queued);
        Assert.Equal("it has not finished downloading", refused.Single(r => r.Id == running.Id).Reason);
        Assert.Equal("it is not an audio file in the downloads directory", refused.Single(r => r.Id == cover.Id).Reason);
        Assert.Equal("there is no such download", refused.Single(r => r.Id == stranger).Reason);
        Assert.Contains(service.StatusOf(finished.Id).State, new[] { ConversionStates.Queued, ConversionStates.Converting });
        Assert.Null(service.StatusOf(running.Id));

        // asked again while it waits: still one entry, not two
        Assert.Equal(new[] { finished.Id }, service.Enqueue([finished.Id]).Queued);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public void A_finished_download_is_queued_by_the_rule_only_when_it_is_on(bool enabled, bool onCompletion, bool expectQueued)
    {
        var file = Path.Combine(Downloads, "08.flac");
        File.WriteAllBytes(file, [1, 2, 3]);
        var download = Finished(file);

        Action<slskd.Events.DownloadFileCompleteEvent> heard = null;
        var bus = new Mock<slskd.Events.EventBus>(new object[] { null });
        bus.Setup(b => b.Subscribe(It.IsAny<string>(), It.IsAny<Action<slskd.Events.DownloadFileCompleteEvent>>()))
            .Callback((string _, Action<slskd.Events.DownloadFileCompleteEvent> callback) => heard = callback);

        var tool = new Mock<IConversionTool>();
        tool.Setup(t => t.ProbeAsync(It.IsAny<string>(), default)).Returns(new TaskCompletionSource<string>().Task);
        var service = Service(new() { Enabled = enabled, OnCompletion = onCompletion }, tool.Object, bus.Object);

        heard(new slskd.Events.DownloadFileCompleteEvent { LocalFilename = file, RemoteFilename = download.Filename, Transfer = download });

        Assert.Equal(expectQueued, service.StatusOf(download.Id) is not null);
        Assert.True(!expectQueued || service.StatusOf(download.Id).Automatic);
    }

    [Fact]
    public void A_copy_goes_beside_its_original_under_its_name_unless_that_is_taken()
    {
        var options = new slskd.Options.TransfersOptions.ConversionOptions();
        var original = Path.Combine(Downloads, "Album", "01 Track.flac");
        var taken = new HashSet<string>();

        Assert.Equal(Path.Combine(Downloads, "Album", "01 Track.aiff"), ConversionService.Place(original, Downloads, options, ".aiff", taken.Contains));

        taken.Add(Path.Combine(Downloads, "Album", "01 Track.aiff"));
        Assert.Equal(Path.Combine(Downloads, "Album", "01 Track (converted).aiff"), ConversionService.Place(original, Downloads, options, ".aiff", taken.Contains));

        // a FLAC made again is never written over the FLAC it was made from
        Assert.Equal(Path.Combine(Downloads, "Album", "01 Track (converted).flac"), ConversionService.Place(original, Downloads, options, ".flac", _ => false));
    }

    [Fact]
    public void The_api_answers_404_while_conversion_is_off_and_400_for_a_body_that_is_not_ids()
    {
        var off = new ConversionsController(Service(new()));
        var on = new ConversionsController(Service(new() { Enabled = true }));

        Assert.IsType<NotFoundResult>(off.Convert(new ConversionRequest { Ids = [Guid.NewGuid()] }));
        Assert.IsType<BadRequestObjectResult>(on.Convert(null));
        Assert.IsType<BadRequestObjectResult>(on.Convert(new ConversionRequest { Ids = [] }));

        var accepted = Assert.IsType<ObjectResult>(on.Convert(new ConversionRequest { Ids = [Guid.NewGuid()] }));
        Assert.Equal(202, accepted.StatusCode);
        Assert.Single(Assert.IsType<ConversionResponse>(accepted.Value).Refused);
    }

    private static bool Has(string executable)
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

    private static string Run(string executable, params string[] arguments)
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

    // the queue runs in the background; a conversion of a five-second tone takes well under a second
    private static async Task<T> Until<T>(Func<T> read, Func<T, bool> done)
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

    private static JsonElement Probe(string path)
        => JsonDocument.Parse(Run("ffprobe", "-v", "error", "-show_entries", "stream=codec_type,codec_name,sample_rate,width:format_tags=title,artist", "-of", "json", path)).RootElement;

    // a five-second stereo tone with a title and an artist, and optionally a 1200 x 1200 PNG cover
    private string Tone(string relative, int rate, string[] codec, bool cover = false)
    {
        var path = Path.Combine(Downloads, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        var arguments = new List<string> { "-v", "error", "-y", "-f", "lavfi", "-i", $"sine=frequency=440:duration=5:sample_rate={rate}" };

        if (cover)
        {
            var png = Path.Combine(Root, "cover.png");
            Run("ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=red:s=1200x1200:d=1", "-frames:v", "1", png);
            arguments.AddRange(["-i", png, "-map", "0:a", "-map", "1:v", "-c:v", "png", "-disposition:v", "attached_pic"]);
        }

        arguments.AddRange(["-ac", "2", "-metadata", "title=Test Tone", "-metadata", "artist=Test Artist"]);
        arguments.AddRange(codec);
        arguments.Add(path);
        Run("ffmpeg", [.. arguments]);

        return path;
    }

    private Transfer Finished(string localFilename)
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

        downloads.Add(download);
        return download;
    }

    private ConversionService Service(slskd.Options.TransfersOptions.ConversionOptions conversion, IConversionTool tool = null, slskd.Events.EventBus bus = null)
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
            .Returns((Expression<Func<Transfer, bool>> e) => downloads.FirstOrDefault(e.Compile()));
        downloadService
            .Setup(d => d.Update(It.IsAny<Transfer>()))
            .Callback((Transfer t) => updated.Add(t));

        return new ConversionService(monitor, downloadService.Object, new FileService(monitor), tool ?? new ConversionTool(monitor), bus);
    }
}
