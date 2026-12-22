// <copyright file="ConversionFilesTests.cs" company="Robert S.">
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
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using slskd.Transfers.Conversion;
using slskd.Transfers.Conversion.API;
using Xunit;

/// <summary>
///     Files that are not downloads: registered by path, converted by id, always as copies (docs/audio-conversion.md,
///     "Files that are not downloads").
/// </summary>
public class ConversionFilesTests : ConversionTestBase
{
    private string Library => Path.Combine(Root, "library");

    [Fact]
    public void A_folder_brings_its_audio_files_in_name_order_subfolders_too_but_not_hidden_ones_or_other_files()
    {
        Touch("b/2 Two.flac", "b/1 One.mp3", "b/sub/3 Three.aiff", "b/cover.jpg", "b/.hidden.flac", "b/.dot/4 Four.flac", "loose.wav");

        var (files, refused) = new ConversionFiles().Register([Path.Combine(Library, "b"), Path.Combine(Library, "loose.wav")], 1000);

        Assert.Equal(["1 One.mp3", "2 Two.flac", "3 Three.aiff", "loose.wav"], files.Select(f => f.Name));
        Assert.Empty(refused);
    }

    [Fact]
    public void A_registered_file_says_its_size_and_the_list_carries_it()
    {
        Touch("sized.wav");
        var path = Path.Combine(Library, "sized.wav");
        File.WriteAllBytes(path, new byte[1234]);

        var file = new ConversionFiles().Register([path], 1000).Files.Single();

        Assert.Equal(1234, file.Size);
        Assert.Equal(1234, ConversionFileResponse.Of(file, null).Size);
    }

    [Fact]
    public void A_path_that_is_not_an_absolute_one_to_audio_or_a_folder_with_some_is_refused_with_why()
    {
        Touch("notes.txt", "empty/cover.jpg");

        var (files, refused) = new ConversionFiles().Register(
            ["relative/a.flac", Path.Combine(Library, "missing.flac"), Path.Combine(Library, "notes.txt"), Path.Combine(Library, "empty")],
            1000);

        Assert.Empty(files);
        Assert.Equal(
            ["it is not an absolute path", "there is no such file or folder", "it is not an audio file conversion reads", "there are no audio files in it"],
            refused.Select(r => r.Reason));
    }

    [Fact]
    public void A_file_registered_again_keeps_its_id_and_files_past_the_limit_are_refused()
    {
        Touch("1.flac", "2.flac", "3.flac");
        var registry = new ConversionFiles();

        var first = registry.Register([Path.Combine(Library, "1.flac")], 1000).Files.Single();
        var (files, refused) = registry.Register([Library], 2);

        Assert.Equal(first.Id, files[0].Id);
        Assert.Equal(["1.flac", "2.flac"], files.Select(f => f.Name));
        Assert.Equal("more than 2 files were sent at once", Assert.Single(refused).Reason);
    }

    [Fact]
    public void A_file_stays_registered_for_an_hour_after_it_was_last_used()
    {
        Touch("a.flac", "b.flac");
        var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var registry = new ConversionFiles(() => now);
        var files = registry.Register([Library], 1000).Files;

        now = now.AddMinutes(50);
        Assert.NotNull(registry.Find(files[0].Id));

        now = now.AddMinutes(50);
        Assert.NotNull(registry.Find(files[0].Id));
        Assert.Null(registry.Find(files[1].Id));
        Assert.Single(registry.All());
    }

    [Fact]
    public async Task A_file_that_is_not_a_download_gets_a_copy_beside_it_and_is_kept_even_where_downloads_are_replaced()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var original = Flac(Path.Combine(Library, "Album", "01 Tone.flac"));
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true, Original = "replace" }, files: registry);
        var id = registry.Register([original], 1000).Files.Single().Id;

        var preview = Assert.Single(await service.PreviewAsync([id], service.TargetFor(new() { Format = "aiff" }, out _)));
        var status = await service.ConvertAsync(id, service.TargetFor(new() { Format = "aiff" }, out _));

        Assert.Equal("01 Tone.aiff", preview.CopyName);
        Assert.Equal(ConversionStates.Done, status.State);
        Assert.Equal(Path.Combine(Library, "Album", "01 Tone.aiff"), status.Output);
        Assert.EndsWith("the original is kept", status.Message);
        Assert.True(File.Exists(original));
        Assert.True(File.Exists(status.Output));
        Assert.Empty(Updated);
    }

    [Fact]
    public async Task A_folder_named_for_the_copies_takes_them_flat()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var original = Flac(Path.Combine(Library, "Album", "Disc 1", "01 Tone.flac"));
        var stick = Directory.CreateDirectory(Path.Combine(Root, "stick")).FullName;
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true }, files: registry);
        var id = registry.Register([Path.Combine(Library, "Album")], 1000).Files.Single().Id;

        var status = await service.ConvertAsync(id, service.TargetFor(new() { Format = "wav" }, out _), directory: stick);

        Assert.Equal(Path.Combine(stick, "01 Tone.wav"), status.Output);
        Assert.True(File.Exists(original));
    }

    [Fact]
    public async Task Without_the_option_or_once_the_file_is_gone_a_registered_file_is_not_converted()
    {
        Touch("a.flac");
        var registry = new ConversionFiles();
        var id = registry.Register([Path.Combine(Library, "a.flac")], 1000).Files.Single().Id;

        var off = Service(new() { Enabled = true }, files: registry);
        Assert.Equal("there is no such download", Assert.Single(off.Enqueue([id]).Refused).Reason);

        File.Delete(Path.Combine(Library, "a.flac"));
        var on = Service(new() { Enabled = true, Files = true }, files: registry);
        Assert.Equal("its file is gone", (await on.ConvertAsync(id)).Message);
    }

    [Fact]
    public void The_api_registers_files_only_where_the_option_is_on_and_takes_a_folder_for_the_copies_only_then()
    {
        Touch("a.flac");
        var registry = new ConversionFiles();
        var paths = new ConversionFilesRequest { Paths = [Path.Combine(Library, "a.flac")] };

        var off = new ConversionsController(Service(new() { Enabled = true }, files: registry), registry);
        Assert.IsType<NotFoundResult>(off.RegisterFiles(paths));
        Assert.IsType<NotFoundResult>(off.ListFiles());
        var folderOff = Assert.IsType<BadRequestObjectResult>(off.Convert(new ConversionRequest { Ids = [Guid.NewGuid()], Directory = Root }));
        Assert.StartsWith("A folder for the copies applies to files that are not downloads", (string)folderOff.Value);

        var on = new ConversionsController(Service(new() { Enabled = true, Files = true }, files: registry), registry);
        var registered = Assert.IsType<ConversionFilesResponse>(Assert.IsType<OkObjectResult>(on.RegisterFiles(paths)).Value);
        var listed = Assert.IsType<List<ConversionFileResponse>>(Assert.IsType<OkObjectResult>(on.ListFiles()).Value);
        var relative = Assert.IsType<BadRequestObjectResult>(on.Convert(new ConversionRequest { Ids = [registered.Files[0].Id], Directory = "stick" }));

        Assert.Equal(registered.Files[0].Id, Assert.Single(listed).Id);
        Assert.Null(listed[0].Conversion);
        Assert.Equal("'stick' is not an absolute path to a folder that exists", relative.Value);
    }

    [Fact]
    public void On_a_server_an_app_started_with_a_key_only_the_app_registers_files_and_folders()
    {
        Touch("a.flac");
        var key = Key();
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true }, files: registry);
        var paths = new ConversionFilesRequest { Paths = [Path.Combine(Library, "a.flac")] };
        var folder = new ConversionFolderRequest { Path = Root };

        var page = Controller(service, registry, key, header: null);
        var forged = Controller(service, registry, key, header: DesktopApp.HeaderValue(Key(7)));
        var app = Controller(service, registry, key, header: DesktopApp.HeaderValue(key));

        Assert.Equal(403, Assert.IsType<ObjectResult>(page.RegisterFiles(paths)).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(page.RegisterFolder(folder)).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(forged.RegisterFiles(paths)).StatusCode);
        Assert.Empty(registry.All());
        Assert.False(registry.HasFolder(Root));

        Assert.Single(Assert.IsType<ConversionFilesResponse>(Assert.IsType<OkObjectResult>(app.RegisterFiles(paths)).Value).Files);
        Assert.IsType<NoContentResult>(app.RegisterFolder(folder));
        Assert.True(registry.HasFolder(Root));
    }

    [Fact]
    public void On_a_server_an_app_started_with_a_key_the_copies_go_only_to_a_folder_chosen_in_the_app()
    {
        Touch("a.flac");
        var key = Key();
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true }, files: registry);
        var app = Controller(service, registry, key, header: DesktopApp.HeaderValue(key));
        var page = Controller(service, registry, key, header: null);
        var id = registry.Register([Path.Combine(Library, "a.flac")], 1000).Files[0].Id;

        var unchosen = Assert.IsType<BadRequestObjectResult>(page.Convert(new ConversionRequest { Ids = [id], Directory = Root }));
        Assert.Equal($"'{Root}' was not chosen in the desktop app: choose the folder for the copies there", unchosen.Value);

        Assert.IsType<NoContentResult>(app.RegisterFolder(new ConversionFolderRequest { Path = Root }));
        Assert.False(page.Convert(new ConversionRequest { Ids = [id], Directory = Root }) is BadRequestObjectResult);
    }

    [Fact]
    public void Without_a_key_files_and_a_folder_for_the_copies_are_taken_as_before()
    {
        Touch("a.flac");
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true }, files: registry);
        var page = Controller(service, registry, key: null, header: null);

        var registered = Assert.IsType<ConversionFilesResponse>(Assert.IsType<OkObjectResult>(page.RegisterFiles(new ConversionFilesRequest { Paths = [Path.Combine(Library, "a.flac")] })).Value);

        Assert.False(page.Convert(new ConversionRequest { Ids = [registered.Files[0].Id], Directory = Root }) is BadRequestObjectResult);
        Assert.IsType<NoContentResult>(page.RegisterFolder(new ConversionFolderRequest { Path = Root }));
    }

    [Fact]
    public void A_folder_for_the_copies_is_registered_only_where_it_exists_and_is_found_with_or_without_a_trailing_separator()
    {
        var registry = new ConversionFiles();

        Assert.Equal("'stick' is not an absolute path to a folder that exists", registry.RegisterFolder("stick"));
        Assert.NotNull(registry.RegisterFolder(Path.Combine(Root, "gone")));
        Assert.NotNull(registry.RegisterFolder(null));
        Assert.Null(registry.RegisterFolder(Root + Path.DirectorySeparatorChar));

        Assert.True(registry.HasFolder(Root));
        Assert.True(registry.HasFolder(Root + Path.DirectorySeparatorChar));
        Assert.False(registry.HasFolder(Path.Combine(Root, "other")));
        Assert.False(registry.HasFolder("stick"));
    }

    [Fact]
    public async Task Clearing_forgets_the_files_whose_conversion_ended_and_keeps_the_rest_and_the_copies()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var converted = Flac(Path.Combine(Library, "01 Tone.flac"));
        Touch("02 Waiting.flac");
        var registry = new ConversionFiles();
        var service = Service(new() { Enabled = true, Files = true }, files: registry);
        var files = registry.Register([Library], 1000).Files;
        var status = await service.ConvertAsync(files[0].Id, service.TargetFor(new() { Format = "wav" }, out _));

        var controller = new ConversionsController(service, registry);
        var cleared = Assert.IsType<OkObjectResult>(controller.ClearFiles());

        Assert.Equal(1, cleared.Value);
        Assert.Equal(["02 Waiting.flac"], registry.All().Select(f => f.Name));
        Assert.Null(service.StatusOf(files[0].Id));
        Assert.True(File.Exists(status.Output));
        Assert.True(File.Exists(converted));
    }

    private static byte[] Key(byte start = 0)
        => Enumerable.Range(start, 32).Select(b => (byte)b).ToArray();

    // a controller as a request reaches it: from the page (no header), or from the app with the header it sends
    private static ConversionsController Controller(ConversionService service, ConversionFiles registry, byte[] key, string header)
    {
        var context = new DefaultHttpContext();

        if (header is not null)
        {
            context.Request.Headers[DesktopApp.Header] = header;
        }

        return new ConversionsController(service, registry, new DesktopApp(key))
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
    }

    // empty files under the library folder: enough for registering, which goes by name
    private void Touch(params string[] relatives)
    {
        foreach (var relative in relatives)
        {
            var path = Path.Combine(Library, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, []);
        }
    }
}
