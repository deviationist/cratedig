// <copyright file="ConversionServiceEndToEndTests.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using slskd.Events;
using slskd.Transfers.Conversion;
using Xunit;
using Transfer = slskd.Transfers.Transfer;

/// <summary>
///     The service's paths that <see cref="ConversionServiceTests"/> does not walk, on real files made with ffmpeg: as a
///     download finishes, what becomes of the original, where copies go, what a failure leaves behind, cancelling, and
///     the one-at-a-time queue.
/// </summary>
public class ConversionServiceEndToEndTests : ConversionTestBase
{
    // the real bus, with its database stubbed out, so a finished event reaches the service the way it does
    private static EventBus Bus() => new(new Mock<EventService>(new object[] { null }).Object);

    private static DownloadFileCompleteEvent Completed(Transfer download)
        => new() { LocalFilename = download.LocalFilename, RemoteFilename = download.Filename, Transfer = download };

    private static ConversionTool RealTool() => new(new TestOptionsMonitor<slskd.Options>(new slskd.Options()));

    [Fact]
    public async Task A_download_that_finishes_is_converted_by_the_rule_as_it_finishes()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac(Path.Combine("Peer", "Album", "01 Tone.flac"));
        var download = Finished(source);
        var bus = Bus();
        var service = Service(new() { Enabled = true, OnCompletion = true }, bus: bus);

        Assert.Null(service.StatusOf(download.Id));

        bus.Raise(Completed(download));

        var status = await Until(() => service.StatusOf(download.Id), Over);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.True(status.Automatic);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(source), "01 Tone.aiff"), status.Output);
        Assert.True(File.Exists(source));
        Assert.Equal("aiff", Probe(status.Output).Format.GetProperty("format_name").GetString());
    }

    [Fact]
    public async Task Every_download_that_finishes_is_converted_each_in_its_own_turn()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var first = Finished(Flac("01 Tone.flac"));
        var second = Finished(Flac("02 Tone.flac"));
        var bus = Bus();
        var service = Service(new() { Enabled = true, OnCompletion = true }, bus: bus);

        bus.Raise(Completed(first));
        bus.Raise(Completed(second));

        var one = await Until(() => service.StatusOf(first.Id), Over);
        var two = await Until(() => service.StatusOf(second.Id), Over);

        Assert.Equal(ConversionStates.Done, one.State);
        Assert.Equal(ConversionStates.Done, two.State);
        Assert.True(File.Exists(Path.Combine(Downloads, "01 Tone.aiff")));
        Assert.True(File.Exists(Path.Combine(Downloads, "02 Tone.aiff")));
    }

    [Fact]
    public async Task A_download_that_finishes_is_left_alone_when_the_rule_is_off()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac"));
        var bus = Bus();
        var service = Service(new() { Enabled = true, OnCompletion = false }, bus: bus);

        bus.Raise(Completed(download));
        await Task.Delay(300);

        Assert.Null(service.StatusOf(download.Id));
        Assert.Single(Directory.GetFiles(Downloads));
    }

    [Fact]
    public async Task A_file_that_finishes_and_is_not_audio_is_not_news()
    {
        var cover = Path.Combine(Downloads, "cover.jpg");
        File.WriteAllBytes(cover, [1, 2, 3]);
        var download = Finished(cover);
        var bus = Bus();
        var service = Service(new() { Enabled = true, OnCompletion = true }, bus: bus);

        bus.Raise(Completed(download));
        await Task.Delay(300);

        Assert.Null(service.StatusOf(download.Id));
    }

    [Fact]
    public async Task Remove_deletes_the_original_and_leaves_the_downloads_record_as_it_was()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Original = "remove" });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(status.Output));
        Assert.Equal(source, download.LocalFilename);
        Assert.Empty(Updated);
        Assert.EndsWith("the original was deleted", status.Message);
    }

    [Fact]
    public async Task Remove_with_a_folder_of_its_own_deletes_the_original_and_keeps_the_copy_in_the_folder()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var converted = Path.Combine(Root, "converted");
        var source = Flac(Path.Combine("Peer", "01 Tone.flac"));
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Original = "remove", Destination = "folder", Directory = converted });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(converted, "Peer", "01 Tone.aiff"), status.Output);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(status.Output));
    }

    [Fact]
    public async Task Replace_with_a_name_clash_leaves_the_file_already_there_and_records_the_copy_under_its_new_name()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var taken = Path.Combine(Downloads, "01 Tone.aiff");
        File.WriteAllBytes(taken, [9, 8, 7]);
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Original = "replace" });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Downloads, "01 Tone (converted).aiff"), status.Output);
        Assert.False(File.Exists(source));
        Assert.Equal(new byte[] { 9, 8, 7 }, File.ReadAllBytes(taken));
        Assert.Equal(status.Output, Assert.Single(Updated).LocalFilename);
        Assert.Equal("aiff", Probe(status.Output).Format.GetProperty("format_name").GetString());
    }

    [Fact]
    public async Task Replace_gives_the_copy_the_originals_name_where_a_rule_keeps_the_format()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac", rate: 96000);
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Original = "replace", Custom = new() { Format = "flac", From = ["flac"], SampleRate = 44100 } });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(source, status.Output);
        Assert.Equal(source, Assert.Single(Updated).LocalFilename);
        Assert.Equal("44100", Probe(source).Audio.GetProperty("sample_rate").GetString());
        Assert.Single(Directory.GetFiles(Downloads));
    }

    [Fact]
    public async Task A_folder_of_its_own_keeps_every_level_of_a_deep_tree_and_a_file_at_the_top_goes_to_the_top()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var converted = Path.Combine(Root, "converted");
        var deep = Finished(Flac(Path.Combine("Peer", "Label", "Album", "Disc 1", "01 Tone.flac")));
        var shallow = Finished(Flac(Path.Combine("Peer", "02 Tone.flac")));
        var top = Finished(Flac("03 Tone.flac"));
        var service = Service(new() { Enabled = true, Destination = "folder", Directory = converted });

        var one = await service.ConvertAsync(deep.Id);
        var two = await service.ConvertAsync(shallow.Id);
        var three = await service.ConvertAsync(top.Id);

        Assert.Equal(Path.Combine(converted, "Peer", "Label", "Album", "Disc 1", "01 Tone.aiff"), one.Output);
        Assert.Equal(Path.Combine(converted, "Peer", "02 Tone.aiff"), two.Output);
        Assert.Equal(Path.Combine(converted, "03 Tone.aiff"), three.Output);
        Assert.All(new[] { one, two, three }, s => Assert.True(File.Exists(s.Output)));

        // nothing is written beside the originals, and all three originals are kept
        Assert.Equal(3, Directory.GetFiles(Downloads, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task A_failed_ffmpeg_run_leaves_the_original_and_no_partial_file()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var before = File.ReadAllBytes(source);
        var download = Finished(source);

        // the real ffmpeg, refused an option it does not have
        var tool = new HookedTool { OnConvert = (real, input, output, arguments, token) => RealTool().ConvertAsync(input, output, [.. arguments, "-no-such-option"], cancellationToken: token) };
        var service = Service(new() { Enabled = true, Original = "replace" }, tool);

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Failed, status.State);
        Assert.False(string.IsNullOrWhiteSpace(status.Message));
        Assert.Null(status.Output);
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
        Assert.Empty(Updated);
        Assert.Equal(source, download.LocalFilename);
    }

    [Fact]
    public async Task A_run_that_dies_half_way_leaves_no_partial_file_and_the_original_untouched()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac(Path.Combine("Album", "01 Tone.flac"));
        var before = File.ReadAllBytes(source);
        var download = Finished(source);
        var converted = Path.Combine(Root, "converted");

        // writes part of a file where it was told to, then dies
        var tool = new HookedTool
        {
            OnConvert = (real, input, output, arguments, token) =>
            {
                File.WriteAllBytes(output, [1, 2, 3, 4]);
                throw new slskd.Player.MediaToolException("ffmpeg exited with code 1: disk full");
            },
        };
        var service = Service(new() { Enabled = true, Original = "remove", Destination = "folder", Directory = converted }, tool);

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Failed, status.State);
        Assert.Equal("ffmpeg exited with code 1: disk full", status.Message);
        Assert.Equal(before, File.ReadAllBytes(source));

        // the folder it made for the copy holds nothing
        Assert.Empty(Directory.GetFiles(converted, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_copy_that_fails_its_check_is_never_put_in_place_and_the_original_is_untouched()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var before = File.ReadAllBytes(source);
        var download = Finished(source);

        // ffmpeg is asked for one second, so it exits 0 with a copy far shorter than its source
        var tool = new HookedTool { OnConvert = (real, input, output, arguments, token) => RealTool().ConvertAsync(input, output, [.. arguments, "-t", "1"], cancellationToken: token) };
        var service = Service(new() { Enabled = true, Original = "replace" }, tool);

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Failed, status.State);
        Assert.Contains("long, its source", status.Message);
        Assert.Null(status.Output);
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
        Assert.Empty(Updated);
    }

    [Fact]
    public async Task A_copy_in_the_wrong_format_fails_its_check_and_nothing_is_deleted()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var download = Finished(source);

        // a WAV where an AIFF was planned: the right sample rate, the wrong format
        var tool = new HookedTool
        {
            OnConvert = (real, input, output, arguments, token) =>
            {
                Run("ffmpeg", "-v", "error", "-y", "-i", input, "-f", "wav", output);
                return Task.CompletedTask;
            },
        };
        var service = Service(new() { Enabled = true, Original = "remove" }, tool);

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Failed, status.State);
        Assert.Contains("not aiff", status.Message);
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
    }

    [Fact]
    public async Task Cancelling_stops_the_conversion_and_leaves_no_partial_file_and_the_original_untouched()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var before = File.ReadAllBytes(source);
        var download = Finished(source);
        var started = new TaskCompletionSource();
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                File.WriteAllBytes(output, [1, 2, 3]);
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
        };
        var service = Service(new() { Enabled = true, Original = "replace" }, tool);
        using var cancel = new CancellationTokenSource();

        var converting = service.ConvertAsync(download.Id, cancellationToken: cancel.Token);
        await started.Task;
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => converting);
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(source, Assert.Single(Directory.GetFiles(Downloads)));
        Assert.Empty(Updated);
    }

    [Fact]
    public async Task A_conversion_that_is_cancelled_does_not_stay_converting_for_ever()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac"));
        var started = new TaskCompletionSource();
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
        };
        var service = Service(new() { Enabled = true }, tool);
        using var cancel = new CancellationTokenSource();

        var converting = service.ConvertAsync(download.Id, cancellationToken: cancel.Token);
        await started.Task;
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => converting);

        // a row stuck on converting cannot be queued again: Enqueue skips what is queued or converting
        Assert.NotEqual(ConversionStates.Converting, service.StatusOf(download.Id).State);
    }

    [Fact]
    public async Task One_conversion_runs_at_a_time_and_in_the_order_the_downloads_were_queued()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var downloads = Enumerable.Range(1, 4).Select(n => Finished(Flac($"0{n} Tone.flac"))).ToList();
        var running = 0;
        var most = 0;
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                var now = Interlocked.Increment(ref running);
                most = Math.Max(most, now);

                // long enough for a second conversion to overlap this one, if the queue allowed it
                await Task.Delay(150, token);
                await real();
                Interlocked.Decrement(ref running);
            },
        };
        var service = Service(new() { Enabled = true }, tool);

        var (queued, refused) = service.Enqueue(downloads.Select(d => d.Id));

        Assert.Empty(refused);
        Assert.Equal(downloads.Select(d => d.Id), queued);

        foreach (var download in downloads)
        {
            await Until(() => service.StatusOf(download.Id), Over);
        }

        Assert.Equal(1, most);
        // the file as the service resolved it, which may be spelled through a symbolic link of the temporary folder
        Assert.Equal(downloads.Select(d => Path.GetFileName(d.LocalFilename)), tool.Converted.Select(Path.GetFileName));
        Assert.All(downloads, d => Assert.Equal(ConversionStates.Done, service.StatusOf(d.Id).State));
    }

    [Fact]
    public async Task A_download_waiting_its_turn_is_queued_until_the_one_before_it_is_done()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var first = Finished(Flac("01 Tone.flac"));
        var second = Finished(Flac("02 Tone.flac"));
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                started.TrySetResult();
                await release.Task;
                await real();
            },
        };
        var service = Service(new() { Enabled = true }, tool);

        service.Enqueue([first.Id, second.Id]);
        await started.Task;

        Assert.Equal(ConversionStates.Converting, service.StatusOf(first.Id).State);
        Assert.Equal(ConversionStates.Queued, service.StatusOf(second.Id).State);

        release.SetResult();
        await Until(() => service.StatusOf(second.Id), Over);

        Assert.Equal(ConversionStates.Done, service.StatusOf(first.Id).State);
        Assert.Equal(ConversionStates.Done, service.StatusOf(second.Id).State);
    }

    [Fact]
    public async Task A_failure_in_one_download_does_not_stop_the_queue()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var bad = Finished(Flac("01 Tone.flac"));
        var good = Finished(Flac("02 Tone.flac"));
        var tool = new HookedTool
        {
            OnConvert = (real, input, output, arguments, token) => input.EndsWith("01 Tone.flac") ? throw new slskd.Player.MediaToolException("no") : real(),
        };
        var service = Service(new() { Enabled = true }, tool);

        service.Enqueue([bad.Id, good.Id]);

        await Until(() => service.StatusOf(good.Id), Over);

        Assert.Equal(ConversionStates.Failed, service.StatusOf(bad.Id).State);
        Assert.Equal(ConversionStates.Done, service.StatusOf(good.Id).State);
    }

    /// <summary>
    ///     The name a preview gives the copy is the name converting then writes, for each place a copy goes and each
    ///     way the original is dealt with.
    /// </summary>
    [Theory]
    [InlineData("beside", "keep")]
    [InlineData("beside", "remove")]
    [InlineData("beside", "replace")]
    [InlineData("folder", "keep")]
    [InlineData("folder", "remove")]
    public async Task The_copy_name_in_the_preview_is_the_file_converting_then_writes(string destination, string original)
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac(Path.Combine("Peer", "Album", "01 Tone.flac")));
        var service = Service(new() { Enabled = true, Destination = destination, Directory = destination == "folder" ? Path.Combine(Root, "converted") : null, Original = original });

        var preview = Assert.Single(await service.PreviewAsync([download.Id]));
        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal("01 Tone.aiff", preview.CopyName);
        Assert.Equal(preview.CopyName, Path.GetFileName(status.Output));
    }

    [Theory]
    [InlineData("beside", "keep")]
    [InlineData("beside", "remove")]
    [InlineData("beside", "replace")]
    [InlineData("folder", "keep")]
    [InlineData("folder", "remove")]
    public async Task The_copy_name_in_the_preview_is_the_file_converting_then_writes_where_the_name_is_taken(string destination, string original)
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var converted = Path.Combine(Root, "converted");
        var taken = destination == "folder" ? Path.Combine(converted, "Album") : Path.Combine(Downloads, "Album");
        Directory.CreateDirectory(taken);
        File.WriteAllBytes(Path.Combine(taken, "01 Tone.aiff"), [1]);
        File.WriteAllBytes(Path.Combine(taken, "01 Tone (converted).aiff"), [1]);
        var download = Finished(Flac(Path.Combine("Album", "01 Tone.flac")));
        var service = Service(new() { Enabled = true, Destination = destination, Directory = destination == "folder" ? converted : null, Original = original });

        var preview = Assert.Single(await service.PreviewAsync([download.Id]));
        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal("01 Tone (converted 2).aiff", preview.CopyName);
        Assert.Equal(preview.CopyName, Path.GetFileName(status.Output));
    }

    [Theory]
    [InlineData("beside", "keep")]
    [InlineData("beside", "remove")]
    [InlineData("folder", "keep")]
    [InlineData("folder", "remove")]
    public async Task The_copy_name_in_the_preview_is_the_file_converting_then_writes_where_the_format_is_kept(string destination, string original)
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac", rate: 96000));
        var service = Service(new() { Enabled = true, Destination = destination, Directory = destination == "folder" ? Path.Combine(Root, "converted") : null, Original = original, Custom = new() { Format = "flac", From = ["flac"], SampleRate = 44100 } });

        var preview = Assert.Single(await service.PreviewAsync([download.Id]));
        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(destination == "folder" ? "01 Tone.flac" : "01 Tone (converted).flac", preview.CopyName);
        Assert.Equal(preview.CopyName, Path.GetFileName(status.Output));
    }

    [Fact]
    public async Task The_copy_name_in_the_preview_is_the_file_converting_then_writes_where_replace_keeps_the_format()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac", rate: 96000));
        var service = Service(new() { Enabled = true, Original = "replace", Custom = new() { Format = "flac", From = ["flac"], SampleRate = 44100 } });

        var preview = Assert.Single(await service.PreviewAsync([download.Id]));
        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(preview.CopyName, Path.GetFileName(status.Output));
    }
}
