// <copyright file="FolderConnectorTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Send;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using slskd.Transfers.Send;
using Xunit;

/// <summary>
///     The folder connector on real files in a temporary folder: safe landing, already there, a different file with the
///     name, replacing, naming, moving, and a folder that is not there.
/// </summary>
public sealed class FolderConnectorTests : IDisposable
{
    public FolderConnectorTests()
    {
        Root = Path.Combine(Path.GetTempPath(), $"slskd.send.folder.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Ingress);
    }

    private string Root { get; }
    private string Source => Path.Combine(Root, "downloads");
    private string Ingress => Path.Combine(Root, "ingress");
    private FolderConnector Connector { get; } = new();

    public void Dispose() => Directory.Delete(Root, recursive: true);

    [Fact]
    public async Task A_file_lands_under_its_name_with_the_same_content()
    {
        var file = Make("01 Track.flac", 3000);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.Equal("01 Track.flac", result.Name);
        var landed = Path.Combine(Ingress, "01 Track.flac");
        Assert.Equal(landed, result.Ref);
        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(landed));
        Assert.True(File.Exists(file), "a copy leaves the download's file where it is");
    }

    [Fact]
    public async Task No_part_of_a_file_is_ever_visible_under_its_final_name()
    {
        // a file of several write buffers, so progress is reported while it is still being written
        var file = Make("big.flac", 5 * 1024 * 1024);
        var target = Path.Combine(Ingress, "big.flac");
        var seen = new List<(bool Final, string[] Hidden)>();

        var progress = new Recorder(_ =>
            seen.Add((File.Exists(target), Directory.GetFiles(Ingress).Select(Path.GetFileName).Where(FolderConnector.IsPartial).ToArray())));

        var result = (await Connector.SendAsync(Destination(), [Item(file)], progress)).Single();

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.NotEmpty(seen);

        // while it was written: never under its name, always under a hidden one a watcher ignores
        Assert.All(seen, s => Assert.False(s.Final));
        Assert.All(seen, s => Assert.Single(s.Hidden));
        Assert.All(seen, s => Assert.StartsWith(".big.flac.", s.Hidden[0]));

        // and once it is done, only the file itself is left
        Assert.Equal(["big.flac"], Directory.GetFiles(Ingress).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_hidden_file_a_crash_left_for_the_name_is_removed_and_a_fresh_one_kept()
    {
        var file = Make("01 Track.flac", 1000);
        var crashed = Path.Combine(Ingress, ".01 Track.flac.0123456789abcdef.partial");
        var writing = Path.Combine(Ingress, ".01 Track.flac.fedcba9876543210.partial");
        File.WriteAllBytes(crashed, [1]);
        File.SetLastWriteTimeUtc(crashed, DateTime.UtcNow.AddHours(-1));
        File.WriteAllBytes(writing, [2]);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.False(File.Exists(crashed));
        Assert.True(File.Exists(writing));
    }

    [Fact]
    public async Task A_send_cut_short_removes_its_own_hidden_file_and_lands()
    {
        // a restart cut this send short seconds ago: its hidden file is recent, and still goes
        var file = Make("01 Track.flac", 3000);
        var own = Path.Combine(Ingress, FolderConnector.PartialName("01 Track.flac", 1));
        File.WriteAllBytes(own, [1, 2, 3]);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.False(File.Exists(own));
        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
        Assert.Equal(["01 Track.flac"], Directory.GetFiles(Ingress).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_folder_it_can_write_to_is_ready_and_the_probe_leaves_nothing()
    {
        var readiness = await Connector.CheckAsync(Destination());

        Assert.True(readiness.Ready);
        Assert.Null(readiness.Reason);
        Assert.Empty(Directory.GetFiles(Ingress));
    }

    [Fact]
    public async Task A_folder_it_cannot_write_to_is_not_ready_with_why_and_the_probe_leaves_nothing()
    {
        if (CannotTakeWritingAway)
        {
            return;
        }

        try
        {
            ReadOnly(Ingress);

            var readiness = await Connector.CheckAsync(Destination());

            Assert.False(readiness.Ready);
            Assert.Contains($"cannot write to the folder {Ingress}: permission denied", readiness.Reason);
            Assert.Empty(Directory.GetFiles(Ingress));
        }
        finally
        {
            Writable(Ingress);
        }
    }

    [Fact]
    public async Task The_answer_is_kept_briefly_and_forgetting_it_probes_afresh()
    {
        if (CannotTakeWritingAway)
        {
            return;
        }

        var destination = Destination();

        try
        {
            Assert.True((await Connector.CheckAsync(destination)).Ready);

            ReadOnly(Ingress);
            Assert.True((await Connector.CheckAsync(destination)).Ready, "kept, not probed on every check");

            Connector.ForgetReadiness(destination);
            Assert.False((await Connector.CheckAsync(destination)).Ready);

            Writable(Ingress);
            Assert.False((await Connector.CheckAsync(destination)).Ready, "kept, not probed on every check");

            Connector.ForgetReadiness(destination);
            Assert.True((await Connector.CheckAsync(destination)).Ready);
            Assert.Empty(Directory.GetFiles(Ingress));
        }
        finally
        {
            Writable(Ingress);
        }
    }

    [Fact]
    public async Task The_same_file_already_there_is_already_and_nothing_is_written()
    {
        var file = Make("01 Track.flac", 2000);
        var there = Path.Combine(Ingress, "01 Track.flac");
        File.Copy(file, there);
        var written = File.GetLastWriteTimeUtc(there);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Already, result.Kind);
        Assert.Equal(there, result.Ref);
        Assert.Equal(written, File.GetLastWriteTimeUtc(there));
        Assert.Single(Directory.GetFiles(Ingress));
    }

    [Fact]
    public async Task A_different_file_with_the_name_is_refused_and_left_alone()
    {
        var file = Make("01 Track.flac", 2000);
        var there = Path.Combine(Ingress, "01 Track.flac");
        File.WriteAllBytes(there, [1, 2, 3]);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Refused, result.Kind);
        Assert.Equal(SendCodes.Exists, result.Code);
        Assert.Contains("different file named 01 Track.flac", result.Reason);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(there));

        // never a second copy beside it
        Assert.Single(Directory.GetFiles(Ingress));
    }

    [Fact]
    public async Task A_different_file_of_the_same_size_is_told_apart_by_its_content()
    {
        var file = Make("01 Track.flac", 2000);
        var there = Path.Combine(Ingress, "01 Track.flac");
        File.WriteAllBytes(there, new byte[2000]);

        var result = await SendOne(Item(file));

        Assert.Equal(SendResultKinds.Refused, result.Kind);
        Assert.Equal(SendCodes.Exists, result.Code);
    }

    [Fact]
    public async Task Replace_puts_the_file_in_place_of_a_different_one()
    {
        var file = Make("01 Track.flac", 2000);
        var there = Path.Combine(Ingress, "01 Track.flac");
        File.WriteAllBytes(there, [1, 2, 3]);

        var result = await SendOne(Item(file) with { Replace = true });

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.Contains("replaced", result.Reason);
        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(there));
        Assert.Single(Directory.GetFiles(Ingress));
    }

    [Fact]
    public async Task A_name_given_is_the_name_it_lands_under()
    {
        var file = Make("track01.flac", 1000);

        var result = await SendOne(Item(file) with { Name = "Artist - Title (Extended Mix).flac" });

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.True(File.Exists(Path.Combine(Ingress, "Artist - Title (Extended Mix).flac")));
        Assert.False(File.Exists(Path.Combine(Ingress, "track01.flac")));
    }

    [Theory]
    [InlineData("../escape.flac")]
    [InlineData("sub/dir.flac")]
    [InlineData(".hidden.flac")]
    [InlineData("")]
    public async Task A_name_that_is_not_a_plain_file_name_is_refused(string name)
    {
        var file = Make("track01.flac", 1000);

        var result = await SendOne(Item(file) with { Name = name });

        Assert.Equal(SendResultKinds.Refused, result.Kind);
        Assert.Empty(Directory.GetFiles(Ingress));
        Assert.Empty(Directory.GetFiles(Root, "escape.flac", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_move_removes_the_downloads_file_once_its_copy_is_in_place()
    {
        var file = Make("01 Track.flac", 2000);
        var bytes = File.ReadAllBytes(file);
        var landedFirst = false;

        var result = await SendOne(Item(file) with
        {
            Mode = SendModes.Move,
            RemoveOriginal = _ =>
            {
                landedFirst = File.Exists(Path.Combine(Ingress, "01 Track.flac"));
                File.Delete(file);
                return Task.FromResult<string>(null);
            },
        });

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.True(result.OriginalRemoved);
        Assert.True(landedFirst, "the download's file is removed only once its copy is in place");
        Assert.False(File.Exists(file));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
    }

    [Fact]
    public async Task A_copy_never_removes_the_downloads_file()
    {
        var file = Make("01 Track.flac", 2000);
        var asked = false;

        var result = await SendOne(Item(file) with { Mode = SendModes.Copy, RemoveOriginal = _ => { asked = true; return Task.FromResult<string>(null); } });

        Assert.Equal(SendResultKinds.Sent, result.Kind);
        Assert.False(result.OriginalRemoved);
        Assert.False(asked);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task A_folder_that_is_not_there_waits_and_writes_nothing_elsewhere()
    {
        var gone = Path.Combine(Root, "unplugged");
        var destination = Destination(gone);
        var file = Make("01 Track.flac", 1000);

        var readiness = await Connector.CheckAsync(destination);
        var result = (await Connector.SendAsync(destination, [Item(file)], null)).Single();

        Assert.False(readiness.Ready);
        Assert.Contains("is not there", readiness.Reason);
        Assert.Equal(SendResultKinds.Waiting, result.Kind);
        Assert.False(Directory.Exists(gone));
    }

    [Fact]
    public async Task A_file_gone_before_its_turn_is_refused()
    {
        var result = await SendOne(Item(Path.Combine(Source, "never.flac")));

        Assert.Equal(SendResultKinds.Refused, result.Kind);
        Assert.Equal(SendCodes.Gone, result.Code);
    }

    [Fact]
    public async Task A_link_with_the_name_is_never_written_through()
    {
        var file = Make("01 Track.flac", 1000);
        var elsewhere = Path.Combine(Root, "elsewhere.flac");
        File.WriteAllBytes(elsewhere, [9]);

        try
        {
            File.CreateSymbolicLink(Path.Combine(Ingress, "01 Track.flac"), elsewhere);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Windows makes links only with a privilege a test run may not have
            return;
        }

        var result = await SendOne(Item(file) with { Replace = true });

        Assert.Equal(SendResultKinds.Refused, result.Kind);
        Assert.Equal([9], File.ReadAllBytes(elsewhere));
    }

    [Theory]
    [InlineData(null, null, "has no directory")]
    [InlineData("relative/path", null, "not an absolute path")]
    [InlineData("/ingress/../etc", null, "not an absolute path")]
    [InlineData("/ingress", "teleport", "copy or move")]
    public void Settings_the_connector_cannot_use_are_its_to_refuse(string directory, string mode, string expected)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (directory is not null)
        {
            settings["directory"] = directory;
        }

        if (mode is not null)
        {
            settings["mode"] = mode;
        }

        var problems = Connector.Validate(new SendDestination("ingress", "Ingress", "folder", null, false, false, settings)).ToList();

        Assert.Contains(problems, p => p.Contains(expected));
    }

    [Fact]
    public void It_offers_names_replacing_and_both_modes_with_its_own_default_first()
    {
        var copy = Connector.Capabilities(Destination());
        var move = Connector.Capabilities(Destination(mode: "move"));

        Assert.True(copy.Names);
        Assert.True(copy.Replace);
        Assert.Equal(1, copy.MaxBatch);
        Assert.Null(copy.Formats);
        Assert.Equal([SendModes.Copy, SendModes.Move], copy.Modes);
        Assert.Equal([SendModes.Move, SendModes.Copy], move.Modes);
    }

    // the mode bits cannot take writing away on Windows, nor from root
    private static bool CannotTakeWritingAway => OperatingSystem.IsWindows() || Environment.UserName == "root";

    private static void ReadOnly(string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }
    }

    private static void Writable(string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private SendDestination Destination(string directory = null, string mode = null)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["directory"] = directory ?? Ingress };

        if (mode is not null)
        {
            settings["mode"] = mode;
        }

        return new SendDestination("ingress", "Ingress", "folder", null, false, false, settings);
    }

    private SendItem Item(string path) => new()
    {
        SendId = 1,
        DownloadId = Guid.NewGuid(),
        Path = path,
        Size = File.Exists(path) ? new FileInfo(path).Length : 0,
        Name = Path.GetFileName(path),
    };

    private async Task<SendResult> SendOne(SendItem item)
        => (await Connector.SendAsync(Destination(), [item], null, CancellationToken.None)).Single();

    // a file of made-up bytes, never anyone's music
    private string Make(string name, int size)
    {
        var path = Path.Combine(Source, name);
        var bytes = new byte[size];
        new Random(size).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private sealed class Recorder(Action<SendProgress> report) : IProgress<SendProgress>
    {
        public void Report(SendProgress value) => report(value);
    }
}
