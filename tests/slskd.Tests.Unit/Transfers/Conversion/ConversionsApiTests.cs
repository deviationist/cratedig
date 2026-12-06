// <copyright file="ConversionsApiTests.cs" company="Robert S.">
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
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using slskd.Transfers.Conversion;
using slskd.Transfers.Conversion.API;
using Xunit;

/// <summary>
///     The conversions API through its controller: what each route answers, in what shape (as the application's JSON
///     writes it), and the conversion state a download's row carries.
/// </summary>
public class ConversionsApiTests : ConversionTestBase
{
    // as the application writes its JSON: camel case, enums as words, nulls left out
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private ConversionsController Controller(slskd.Options.TransfersOptions.ConversionOptions options = null, ConversionService service = null)
        => new(service ?? Service(options ?? new() { Enabled = true }));

    private static JsonElement Shape(object value) => JsonSerializer.SerializeToElement(value, Json);

    [Fact]
    public void A_listed_file_says_whether_its_original_and_its_copy_are_still_there()
    {
        System.IO.Directory.CreateDirectory(Root);
        var original = System.IO.Path.Combine(Root, "one.flac");
        var copy = System.IO.Path.Combine(Root, "one.aiff");
        System.IO.File.WriteAllText(original, "a");
        System.IO.File.WriteAllText(copy, "b");
        var file = new ConversionFile(Guid.NewGuid(), original, "one.flac");
        var done = new ConversionStatus { State = ConversionStates.Done, Output = copy };

        var there = ConversionFileResponse.Of(file, done);

        Assert.True(there.OriginalExists);
        Assert.True(there.CopyExists);

        System.IO.File.Delete(copy);
        System.IO.File.Delete(original);
        var gone = ConversionFileResponse.Of(file, done);

        Assert.False(gone.OriginalExists);
        Assert.False(gone.CopyExists);
        Assert.Null(ConversionFileResponse.Of(file, new ConversionStatus { State = ConversionStates.Queued }).CopyExists);

        var json = Shape(gone);
        Assert.False(json.GetProperty("originalExists").GetBoolean());
        Assert.False(json.GetProperty("copyExists").GetBoolean());
    }

    [Fact]
    public async Task Every_route_that_converts_answers_404_while_conversion_is_off()
    {
        var off = Controller(new());
        var request = new ConversionRequest { Ids = [Guid.NewGuid()] };

        Assert.IsType<NotFoundResult>(off.Convert(request));
        Assert.IsType<NotFoundResult>(await off.PreviewAsync(request));

        // off wins over a body that would be refused: nothing about conversion is said while it is off
        Assert.IsType<NotFoundResult>(off.Convert(null));
        Assert.IsType<NotFoundResult>(await off.PreviewAsync(null));
    }

    [Fact]
    public void The_list_of_device_profiles_is_answered_even_while_conversion_is_off()
    {
        var result = Assert.IsType<OkObjectResult>(Controller(new()).GetProfiles());
        var profiles = Shape(result.Value);

        Assert.True(profiles.GetArrayLength() > 0);
        Assert.Contains(profiles.EnumerateArray(), p => p.GetProperty("name").GetString() == "pioneer-xdj-rx2");
    }

    [Fact]
    public void A_profile_in_the_list_carries_its_name_label_source_and_what_it_plays()
    {
        var result = Assert.IsType<OkObjectResult>(Controller().GetProfiles());
        var profile = Shape(result.Value).EnumerateArray().First(p => p.GetProperty("name").GetString() == "pioneer-xdj-rx2");

        Assert.Equal("Pioneer DJ XDJ-RX2", profile.GetProperty("label").GetString());
        Assert.False(string.IsNullOrWhiteSpace(profile.GetProperty("covers").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(profile.GetProperty("source").GetString()));
        Assert.True(profile.GetProperty("plays").GetArrayLength() > 0);
    }

    [Fact]
    public void Convert_answers_400_for_a_body_that_names_no_downloads()
    {
        var controller = Controller();

        Assert.Equal("Send the downloads to convert as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(controller.Convert(null)).Value);
        Assert.Equal("Send the downloads to convert as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(controller.Convert(new ConversionRequest())).Value);
        Assert.Equal("Send the downloads to convert as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(controller.Convert(new ConversionRequest { Ids = [] })).Value);
    }

    [Fact]
    public async Task Preview_answers_400_for_a_body_that_names_no_downloads()
    {
        var controller = Controller();

        Assert.Equal("Send the downloads to preview as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(null)).Value);
        Assert.Equal("Send the downloads to preview as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(new ConversionRequest())).Value);
        Assert.Equal("Send the downloads to preview as { \"ids\": [ ... ] }", Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = [] })).Value);
    }

    [Fact]
    public void Convert_takes_a_thousand_downloads_and_refuses_a_thousand_and_one()
    {
        var controller = Controller();

        var thousand = Assert.IsType<ObjectResult>(controller.Convert(new ConversionRequest { Ids = Ids(ConversionsController.MaximumIds) }));
        Assert.Equal(202, thousand.StatusCode);

        var more = Assert.IsType<BadRequestObjectResult>(controller.Convert(new ConversionRequest { Ids = Ids(ConversionsController.MaximumIds + 1) }));
        Assert.Equal("At most 1000 downloads may be converted in one request", more.Value);
    }

    [Fact]
    public async Task Preview_takes_a_hundred_downloads_and_refuses_a_hundred_and_one()
    {
        var controller = Controller();

        Assert.IsType<OkObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = Ids(ConversionsController.MaximumPreviews) }));

        var more = Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = Ids(ConversionsController.MaximumPreviews + 1) }));
        Assert.Equal("At most 100 downloads may be previewed in one request", more.Value);
    }

    [Fact]
    public async Task A_target_that_names_both_a_device_and_a_format_or_neither_is_refused_by_both_routes()
    {
        var controller = Controller();
        var both = new ConversionRequest { Ids = Ids(1), Target = new() { Profile = "pioneer-xdj-rx2", Format = "aiff" } };
        var neither = new ConversionRequest { Ids = Ids(1), Target = new() };

        Assert.Equal("Name either a device profile or a format in the target, not both and not neither", Assert.IsType<BadRequestObjectResult>(controller.Convert(both)).Value);
        Assert.Equal("Name either a device profile or a format in the target, not both and not neither", Assert.IsType<BadRequestObjectResult>(controller.Convert(neither)).Value);
        Assert.Equal("Name either a device profile or a format in the target, not both and not neither", Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(both)).Value);
        Assert.Equal("Name either a device profile or a format in the target, not both and not neither", Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(neither)).Value);
    }

    [Theory]
    [InlineData("flac", null, 32, null, "The target's bit depth must be one of 16, 24 for flac, or unset")]
    [InlineData("mp3", 96000, null, null, "The target's sample rate must be one of 32000, 44100, 48000 for mp3, or unset")]
    [InlineData("mp3", null, null, 64, "The target's bitrate must be from 96 to 320 kbps")]
    public async Task A_target_with_a_value_the_format_does_not_take_is_refused_with_why_by_both_routes(string format, int? rate, int? depth, int? bitrate, string message)
    {
        var controller = Controller();
        var request = new ConversionRequest { Ids = Ids(1), Target = new() { Format = format, SampleRate = rate, BitDepth = depth, Bitrate = bitrate } };

        Assert.Equal(message, Assert.IsType<BadRequestObjectResult>(controller.Convert(request)).Value);
        Assert.Equal(message, Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(request)).Value);
    }

    [Fact]
    public async Task A_device_that_does_not_exist_is_refused_with_the_names_there_are_by_both_routes()
    {
        var controller = Controller();
        var request = new ConversionRequest { Ids = Ids(1), Target = new() { Profile = "a-toaster" } };

        var convert = Assert.IsType<BadRequestObjectResult>(controller.Convert(request));
        var preview = Assert.IsType<BadRequestObjectResult>(await controller.PreviewAsync(request));

        Assert.StartsWith("There is no device profile 'a-toaster'; the profiles are ", (string)convert.Value);
        Assert.Contains("pioneer-xdj-rx2", (string)convert.Value);
        Assert.Equal(convert.Value, preview.Value);
    }

    [Fact]
    public async Task A_good_convert_answer_is_202_with_what_is_queued_and_what_is_refused_and_why()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var good = Finished(Flac("01 Tone.flac"));
        var running = Finished(Flac("02 Tone.flac"));
        running.State = Soulseek.TransferStates.InProgress;
        var stranger = Guid.NewGuid();
        var service = Service(new() { Enabled = true });
        var controller = Controller(service: service);

        var answer = Assert.IsType<ObjectResult>(controller.Convert(new ConversionRequest { Ids = [good.Id, running.Id, stranger] }));
        var shape = Shape(answer.Value);

        Assert.Equal(202, answer.StatusCode);
        Assert.Equal(good.Id, Assert.Single(shape.GetProperty("queued").EnumerateArray()).GetGuid());

        var refused = shape.GetProperty("refused").EnumerateArray().ToList();
        Assert.Equal(2, refused.Count);
        Assert.Equal("it has not finished downloading", refused.Single(r => r.GetProperty("id").GetGuid() == running.Id).GetProperty("reason").GetString());
        Assert.Equal("there is no such download", refused.Single(r => r.GetProperty("id").GetGuid() == stranger).GetProperty("reason").GetString());

        await Until(() => service.StatusOf(good.Id), Over);
    }

    [Fact]
    public async Task A_convert_without_a_target_converts_for_the_configured_one_and_with_one_for_that()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var configured = Finished(Flac("01 Tone.flac"));
        var asked = Finished(Flac("02 Tone.flac"));
        var service = Service(new() { Enabled = true });
        var controller = Controller(service: service);

        controller.Convert(new ConversionRequest { Ids = [configured.Id] });
        controller.Convert(new ConversionRequest { Ids = [asked.Id], Target = new() { Format = "wav" } });

        var one = await Until(() => service.StatusOf(configured.Id), Over);
        var two = await Until(() => service.StatusOf(asked.Id), Over);

        Assert.EndsWith("01 Tone.aiff", one.Output);
        Assert.EndsWith("02 Tone.wav", two.Output);
    }

    [Fact]
    public async Task A_good_preview_answer_carries_each_downloads_outcome_source_copy_and_the_copys_name()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var flac = Finished(Tone("Album/01 Tone.flac", 96000, ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"]));
        var mp3 = Finished(Tone("02 Tone.mp3", 44100, ["-c:a", "libmp3lame", "-b:a", "192k"]));
        var stranger = Guid.NewGuid();
        var controller = Controller();

        var answer = Assert.IsType<OkObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = [flac.Id, mp3.Id, stranger], Target = new() { Profile = "pioneer-xdj-rx2" } }));
        var previews = Shape(answer.Value).EnumerateArray().ToList();

        Assert.Equal(3, previews.Count);

        var converts = previews[0];
        Assert.Equal(flac.Id, converts.GetProperty("id").GetGuid());
        Assert.Equal("convert", converts.GetProperty("outcome").GetString());
        Assert.Equal("01 Tone.aiff", converts.GetProperty("copyName").GetString());
        Assert.False(string.IsNullOrWhiteSpace(converts.GetProperty("reason").GetString()));

        var source = converts.GetProperty("source");
        Assert.Equal("flac", source.GetProperty("format").GetString());
        Assert.True(source.GetProperty("lossless").GetBoolean());
        Assert.Equal(96000, source.GetProperty("sampleRate").GetInt32());
        Assert.Equal(24, source.GetProperty("bitDepth").GetInt32());
        Assert.Equal("FLAC, lossless, 24-bit, 96 kHz", source.GetProperty("description").GetString());

        var copy = converts.GetProperty("copy");
        Assert.Equal("aiff", copy.GetProperty("format").GetString());
        Assert.Equal(48000, copy.GetProperty("sampleRate").GetInt32());
        Assert.Equal("AIFF, lossless, 24-bit, 48 kHz", copy.GetProperty("description").GetString());

        // a file the device plays: left, a source and no copy, so no name for one
        var left = previews[1];
        Assert.Equal("leave", left.GetProperty("outcome").GetString());
        Assert.Equal(192, left.GetProperty("source").GetProperty("bitrate").GetInt32());
        Assert.False(left.TryGetProperty("copy", out _));
        Assert.False(left.TryGetProperty("copyName", out _));

        // a download that is not there: no outcome, only why
        var none = previews[2];
        Assert.Equal(stranger, none.GetProperty("id").GetGuid());
        Assert.False(none.TryGetProperty("outcome", out _));
        Assert.Equal("there is no such download", none.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task A_preview_that_refuses_says_so_and_names_no_copy()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var mp3 = Finished(Tone("01 Tone.mp3", 44100, ["-c:a", "libmp3lame", "-b:a", "128k"]));
        var controller = Controller();

        var answer = Assert.IsType<OkObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = [mp3.Id], Target = new() { Format = "flac" } }));
        var preview = Assert.Single(Shape(answer.Value).EnumerateArray());

        Assert.Equal("refuse", preview.GetProperty("outcome").GetString());
        Assert.Equal("MP3 is lossy, and a FLAC made from it would pass for lossless", preview.GetProperty("reason").GetString());
        Assert.False(preview.TryGetProperty("copyName", out _));
    }

    [Fact]
    public async Task A_preview_of_a_file_whose_audio_cannot_be_read_says_it_is_left_and_why()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var broken = Path.Combine(Downloads, "01 Broken.flac");
        File.WriteAllBytes(broken, [1, 2, 3, 4]);
        var download = Finished(broken);
        var controller = Controller();

        var answer = Assert.IsType<OkObjectResult>(await controller.PreviewAsync(new ConversionRequest { Ids = [download.Id] }));
        var preview = Assert.Single(Assert.IsType<List<ConversionPreview>>(answer.Value));

        Assert.Equal(ConversionOutcomes.Leave, preview.Outcome);
        Assert.Equal("its audio could not be read", preview.Reason);
        Assert.Null(preview.Copy);
        Assert.Null(preview.CopyName);
    }

    [Fact]
    public async Task A_preview_of_a_file_whose_audio_cannot_be_read_shows_no_source()
    {
        var broken = Path.Combine(Downloads, "01 Broken.flac");
        File.WriteAllBytes(broken, [1, 2, 3, 4]);
        var download = Finished(broken);

        var answer = Assert.IsType<OkObjectResult>(await Controller().PreviewAsync(new ConversionRequest { Ids = [download.Id] }));

        Assert.Null(Assert.Single(Assert.IsType<List<ConversionPreview>>(answer.Value)).Source);
    }

    [Fact]
    public void A_download_nothing_was_asked_of_has_no_conversion_state()
    {
        var download = Finished(Path.Combine(Downloads, "01 Tone.flac"));
        var service = Service(new() { Enabled = true });

        Assert.Null(service.StatusOf(download.Id));
        Assert.Null(service.StatusOf(Guid.NewGuid()));

        // and its row, as the list writes it, carries no conversion
        var row = Shape(new slskd.Transfers.Transfer { Id = download.Id, Conversion = service.StatusOf(download.Id) });
        Assert.False(row.TryGetProperty("conversion", out _));
    }

    [Fact]
    public async Task A_converted_downloads_row_carries_its_state_message_copy_and_both_audio_summaries()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Flac("01 Tone.flac");
        var download = Finished(source);
        var service = Service(new() { Enabled = true, OnCompletion = false });

        var status = await service.ConvertAsync(download.Id);

        var row = Shape(new slskd.Transfers.Transfer { Id = download.Id, Conversion = service.StatusOf(download.Id) });
        var conversion = row.GetProperty("conversion");

        Assert.Equal("done", conversion.GetProperty("state").GetString());
        Assert.Equal(status.Output, conversion.GetProperty("output").GetString());
        Assert.False(conversion.GetProperty("automatic").GetBoolean());
        Assert.Contains("the original is kept", conversion.GetProperty("message").GetString());
        Assert.True(conversion.TryGetProperty("at", out _));
        Assert.Equal("FLAC, lossless, 16-bit, 44.1 kHz", conversion.GetProperty("source").GetProperty("description").GetString());
        Assert.Equal("AIFF, lossless, 16-bit, 44.1 kHz", conversion.GetProperty("copy").GetProperty("description").GetString());
    }

    [Fact]
    public async Task A_failed_conversion_shows_failed_with_its_message_and_no_copy_path()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var tool = new HookedTool { OnConvert = (real, input, output, arguments, token) => throw new slskd.Player.MediaToolException("ffmpeg exited with code 1") };
        var download = Finished(Flac("01 Tone.flac"));
        var service = Service(new() { Enabled = true }, tool);

        await service.ConvertAsync(download.Id);

        var conversion = Shape(new slskd.Transfers.Transfer { Id = download.Id, Conversion = service.StatusOf(download.Id) }).GetProperty("conversion");

        Assert.Equal("failed", conversion.GetProperty("state").GetString());
        Assert.Equal("ffmpeg exited with code 1", conversion.GetProperty("message").GetString());
        Assert.False(conversion.TryGetProperty("output", out _));
    }

    [Fact]
    public async Task A_conversion_goes_from_queued_through_converting_to_done_on_the_row()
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

        service.Enqueue([first.Id, second.Id], automatic: true);
        await started.Task;

        var converting = service.StatusOf(first.Id);
        var queued = service.StatusOf(second.Id);

        Assert.Equal(ConversionStates.Converting, converting.State);
        Assert.Equal("converting", converting.Message);
        Assert.Equal(ConversionStates.Queued, queued.State);
        Assert.True(queued.Automatic);
        Assert.Equal("waiting for the conversion before it", queued.Message);
        Assert.Null(queued.Output);

        release.SetResult();
        var done = await Until(() => service.StatusOf(second.Id), Over);

        Assert.Equal(ConversionStates.Done, done.State);
        Assert.NotNull(done.Output);
    }

    [Fact]
    public async Task A_file_a_rule_leaves_shows_left_with_the_reason_and_its_source()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Tone("01 Tone.mp3", 44100, ["-c:a", "libmp3lame", "-b:a", "192k"]));
        var service = Service(new() { Enabled = true });

        await service.ConvertAsync(download.Id);

        var conversion = Shape(new slskd.Transfers.Transfer { Id = download.Id, Conversion = service.StatusOf(download.Id) }).GetProperty("conversion");

        Assert.Equal("left", conversion.GetProperty("state").GetString());
        Assert.StartsWith("left as it is: ", conversion.GetProperty("message").GetString());
        Assert.Equal("MP3, lossy, 192 kbps, 44.1 kHz", conversion.GetProperty("source").GetProperty("description").GetString());
        Assert.False(conversion.TryGetProperty("output", out _));
    }

    private static List<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
}
