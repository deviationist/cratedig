// <copyright file="SendServiceTests.cs" company="Robert S.">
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
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using slskd.Files;
using slskd.Migrations;
using slskd.Tests.Unit.Player;
using slskd.Transfers;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;
using slskd.Transfers.Send;
using slskd.Transfers.Send.API;
using Xunit;
using static slskd.Options.TransfersOptions;
using Transfer = slskd.Transfers.Transfer;
using TransferDirection = Soulseek.TransferDirection;
using TransferStates = Soulseek.TransferStates;

/// <summary>
///     Send's core over a real transfers database and real files: the queue and its states across a restart, retries,
///     waiting, refusals, cancel and send again, the row removed, the conversion first, and -- with a second connector
///     registered beside the folder one -- that the core knows no connector.
/// </summary>
public sealed class SendServiceTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private readonly string connectionString = $"Data Source=sends_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection anchor;
    private readonly DbContextOptions<TransfersDbContext> dbOptions;

    public SendServiceTests()
    {
        // keep the shared-cache in-memory database alive for the life of the test
        anchor = new SqliteConnection(connectionString);
        anchor.Open();
        dbOptions = new DbContextOptionsBuilder<TransfersDbContext>().UseSqlite(connectionString).Options;

        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Database.EnsureCreated();
        }

        Root = Path.Combine(Path.GetTempPath(), $"slskd.send.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Downloads);
        Directory.CreateDirectory(Ingress);

        Library = new FakeConnector("library");
        Send = new SendOptions
        {
            Enabled = true,
            Destinations = new()
            {
                ["ingress"] = new SendDestinationOptions { Connector = "folder", Label = "Ingress", Settings = new() { ["directory"] = Ingress } },
                ["library"] = new SendDestinationOptions { Connector = "library", Label = "A library" },
            },
        };

        DownloadService
            .Setup(d => d.Find(It.IsAny<Expression<Func<Transfer, bool>>>()))
            .Returns((Expression<Func<Transfer, bool>> e) => DownloadList.FirstOrDefault(e.Compile()));
        DownloadService
            .Setup(d => d.Remove(It.IsAny<Guid>()))
            .Returns((Guid id) =>
            {
                Removed.Add(id);
                return true;
            });
    }

    private string Root { get; }
    private string Downloads => Path.Combine(Root, "downloads");
    private string Ingress => Path.Combine(Root, "ingress");
    private List<Transfer> DownloadList { get; } = [];
    private List<Guid> Removed { get; } = [];
    private Mock<IDownloadService> DownloadService { get; } = new();
    private FakeConnector Library { get; }
    private SendOptions Send { get; set; }

    // the service's clock: the time the queue is driven at, never the wall clock, so what is still listed does not
    // depend on the hour the tests run
    private DateTime Now { get; set; } = T0;

    public void Dispose()
    {
        anchor.Dispose();
        Directory.Delete(Root, recursive: true);
    }

    [Fact]
    public async Task A_download_queued_for_a_folder_is_sent_and_its_row_says_so()
    {
        var download = Finished("01 Track.flac");
        var service = Service();

        var (queued, refused) = service.Enqueue([new SendRequestItem(download.Id)], ["ingress"]);

        Assert.Empty(refused);
        var sendId = Assert.Single(queued).SendId;
        Assert.Equal(SendStates.Queued, service.Find(sendId).State);

        Assert.Equal(1, await service.RunOnceAsync(T0));

        var status = Assert.Single(service.StatusesOf([download.Id])[download.Id]);
        Assert.Equal(SendStates.Sent, status.State);
        Assert.False(status.Already);
        Assert.Equal("01 Track.flac", status.Name);
        Assert.True(File.Exists(Path.Combine(Ingress, "01 Track.flac")));
        Assert.True(File.Exists(download.LocalFilename), "copy is the default");
        Assert.Empty(Removed);
    }

    [Fact]
    public async Task The_queue_outlives_a_restart_and_a_send_cut_short_is_queued_again()
    {
        var first = Finished("01 Track.flac");
        var second = Finished("02 Track.flac");
        var before = Service();

        var queued = before.Enqueue([new SendRequestItem(first.Id), new SendRequestItem(second.Id)], ["ingress"]).Queued;

        // the server stops while the first is being delivered
        var store = new SendStore(Factory());
        var cut = store.Get(queued[0].SendId);
        cut.State = SendStates.Sending;
        store.Update(cut);

        // with half its file written under its hidden name, seconds ago
        var left = Path.Combine(Ingress, FolderConnector.PartialName("01 Track.flac", cut.Id));
        File.WriteAllBytes(left, [1, 2, 3]);

        // a new service over the same database, as after a restart
        var after = Service();

        Assert.Equal(1, after.Recover());
        Assert.All(after.Recent(), s => Assert.Equal(SendStates.Queued, s.State));
        Assert.Equal(2, after.Recent().Count);

        await after.RunOnceAsync(T0);
        await after.RunOnceAsync(T0);

        Assert.All(after.Recent(), s => Assert.Equal(SendStates.Sent, s.State));
        Assert.Equal(File.ReadAllBytes(first.LocalFilename), File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
        Assert.True(File.Exists(Path.Combine(Ingress, "02 Track.flac")));

        // the resumed send removed the hidden file its first attempt left
        Assert.Equal(["01 Track.flac", "02 Track.flac"], Directory.GetFiles(Ingress).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task A_folder_the_server_cannot_write_to_makes_sends_wait_until_it_can()
    {
        // the mode bits cannot take writing away on Windows, nor from root
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var download = Finished("01 Track.flac");
        var service = Service();

        try
        {
            File.SetUnixFileMode(Ingress, UnixFileMode.UserRead | UnixFileMode.UserExecute);

            var id = service.Enqueue([new SendRequestItem(download.Id)], ["ingress"]).Queued.Single().SendId;
            Assert.Equal(1, await service.RunOnceAsync(T0));

            // waiting, with why, and no attempt spent
            var status = service.Find(id);
            Assert.Equal(SendStates.Waiting, status.State);
            Assert.Contains("cannot write to the folder", status.Message);
            Assert.Contains("permission denied", status.Message);
            Assert.Equal(0, status.Attempts);

            var (_, readiness) = (await service.DestinationsAsync()).Single(d => d.Destination.Destination.Name == "ingress");
            Assert.False(readiness.Ready);
            Assert.Contains("permission denied", readiness.Reason);

            // the folder made writable, and "check now": probed afresh, and the send goes
            File.SetUnixFileMode(Ingress, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Equal(1, service.CheckNow());
            Assert.Equal(1, await service.RunOnceAsync(T0));

            Assert.Equal(SendStates.Sent, service.Find(id).State);
            Assert.True((await service.DestinationsAsync()).Single(d => d.Destination.Destination.Name == "ingress").Readiness.Ready);
            Assert.Equal(["01 Track.flac"], Directory.GetFiles(Ingress).Select(Path.GetFileName));
        }
        finally
        {
            File.SetUnixFileMode(Ingress, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task A_failure_is_retried_after_each_delay_then_ends_failed()
    {
        Library.Answer = _ => SendResult.Failed("the disk is full");
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;
        var now = T0;

        for (var attempt = 1; attempt <= SendService.RetryDelays.Count; attempt++)
        {
            Assert.Equal(1, await service.RunOnceAsync(now));

            var status = service.Find(id);
            Assert.Equal(SendStates.Queued, status.State);
            Assert.Equal(attempt, status.Attempts);
            Assert.Equal(now + SendService.RetryDelays[attempt - 1], status.NextAttemptAt);
            Assert.Contains("the disk is full", status.Message);

            // not before its time
            Assert.Equal(0, await service.RunOnceAsync(status.NextAttemptAt.Value.AddSeconds(-1)));
            now = status.NextAttemptAt.Value;
        }

        Assert.Equal(1, await service.RunOnceAsync(now));

        var ended = service.Find(id);
        Assert.Equal(SendStates.Failed, ended.State);
        Assert.Equal(SendService.RetryDelays.Count + 1, ended.Attempts);
        Assert.NotNull(ended.EndedAt);
        Assert.Equal(SendService.RetryDelays.Count + 1, Library.Batches.Count);

        // and nothing more is tried
        Assert.Equal(0, await service.RunOnceAsync(now.AddDays(1)));
    }

    [Fact]
    public async Task A_failure_then_a_success_ends_sent()
    {
        var calls = 0;
        Library.Answer = item => ++calls == 1 ? SendResult.Failed("busy") : SendResult.Sent("library:42", item.Name);
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);
        await service.RunOnceAsync(T0 + SendService.RetryDelays[0]);

        var status = service.Find(id);
        Assert.Equal(SendStates.Sent, status.State);
        Assert.Equal("library:42", status.Ref);
        Assert.Equal(1, status.Attempts);
    }

    [Fact]
    public async Task A_destination_that_is_not_ready_makes_its_sends_wait_at_no_cost()
    {
        Library.Readiness = SendReadiness.Wait("the library's program is open");
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);

        var waiting = service.Find(id);
        Assert.Equal(SendStates.Waiting, waiting.State);
        Assert.Equal("the library's program is open", waiting.Message);
        Assert.Equal(0, waiting.Attempts);
        Assert.Empty(Library.Batches);

        // ready again, and asked again at once rather than at the next minute
        Library.Readiness = SendReadiness.Yes;
        Assert.Equal(1, service.CheckNow());
        await service.RunOnceAsync(T0.AddSeconds(1));

        Assert.Equal(SendStates.Sent, service.Find(id).State);
        Assert.Equal(0, service.Find(id).Attempts);
    }

    [Fact]
    public async Task A_refusal_ends_the_send_with_its_code_and_is_not_retried()
    {
        Library.Answer = _ => SendResult.Refused("a different file has the name", SendCodes.Exists);
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);

        var status = service.Find(id);
        Assert.Equal(SendStates.Refused, status.State);
        Assert.Equal(SendCodes.Exists, status.Code);
        Assert.Equal(0, await service.RunOnceAsync(T0.AddDays(1)));
    }

    [Fact]
    public async Task A_refused_send_retried_with_another_name_lands_under_it()
    {
        var download = Finished("01 Track.flac");
        File.WriteAllBytes(Path.Combine(Ingress, "01 Track.flac"), [1, 2, 3]);
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["ingress"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);
        Assert.Equal(SendCodes.Exists, service.Find(id).Code);

        Assert.NotNull(service.Retry(id, "01 Track (other).flac", null, out var problem));
        Assert.Null(problem);
        await service.RunOnceAsync(T0);

        var status = service.Find(id);
        Assert.Equal(SendStates.Sent, status.State);
        Assert.Equal("01 Track (other).flac", status.Name);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
        Assert.True(File.Exists(Path.Combine(Ingress, "01 Track (other).flac")));
    }

    [Fact]
    public async Task A_refused_send_retried_to_replace_replaces()
    {
        var download = Finished("01 Track.flac");
        File.WriteAllBytes(Path.Combine(Ingress, "01 Track.flac"), [1, 2, 3]);
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["ingress"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);
        service.Retry(id, null, true, out _);
        await service.RunOnceAsync(T0);

        Assert.Equal(SendStates.Sent, service.Find(id).State);
        Assert.Equal(File.ReadAllBytes(download.LocalFilename), File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
    }

    [Fact]
    public async Task The_same_file_already_at_the_destination_ends_sent_and_marked_already()
    {
        var download = Finished("01 Track.flac");
        File.Copy(download.LocalFilename, Path.Combine(Ingress, "01 Track.flac"));
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["ingress"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);

        var status = service.Find(id);
        Assert.Equal(SendStates.Sent, status.State);
        Assert.True(status.Already);
    }

    [Fact]
    public async Task A_name_asked_for_is_the_name_it_lands_under()
    {
        var download = Finished("track01.flac");
        var service = Service();

        service.Enqueue([new SendRequestItem(download.Id, "Artist - Title.flac")], ["ingress"]);
        await service.RunOnceAsync(T0);

        Assert.True(File.Exists(Path.Combine(Ingress, "Artist - Title.flac")));
        Assert.False(File.Exists(Path.Combine(Ingress, "track01.flac")));
    }

    [Fact]
    public void A_name_that_cannot_be_a_file_name_is_refused_at_once()
    {
        var download = Finished("track01.flac");

        var (queued, refused) = Service().Enqueue([new SendRequestItem(download.Id, "up/../../up.flac")], ["ingress"]);

        Assert.Empty(queued);
        Assert.Contains("a name holds", Assert.Single(refused).Reason);
    }

    [Fact]
    public async Task A_move_removes_the_downloads_file_once_it_is_at_the_destination()
    {
        var download = Finished("01 Track.flac");
        var bytes = File.ReadAllBytes(download.LocalFilename);
        var service = Service();

        service.Enqueue([new SendRequestItem(download.Id)], ["ingress"], new SendChoices { Mode = SendModes.Move });
        await service.RunOnceAsync(T0);

        var status = Assert.Single(service.StatusesOf([download.Id])[download.Id]);
        Assert.Equal(SendStates.Sent, status.State);
        Assert.Equal(SendModes.Move, status.Mode);
        Assert.Contains("the download's file was removed", status.Message);
        Assert.False(File.Exists(download.LocalFilename));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(Ingress, "01 Track.flac")));
    }

    [Fact]
    public async Task The_row_is_removed_once_sent_when_asked_and_kept_when_the_send_fails()
    {
        var sent = Finished("01 Track.flac");
        var refused = Finished("02 Track.flac");
        File.WriteAllBytes(Path.Combine(Ingress, "02 Track.flac"), [1]);
        var service = Service();

        service.Enqueue([new SendRequestItem(sent.Id), new SendRequestItem(refused.Id)], ["ingress"], new SendChoices { RemoveRow = true });
        await service.RunOnceAsync(T0);
        await service.RunOnceAsync(T0);

        Assert.Equal([sent.Id], Removed);
    }

    [Fact]
    public async Task A_destination_can_remove_rows_by_default_and_a_send_can_say_otherwise()
    {
        Send.Destinations["ingress"] = new SendDestinationOptions { Connector = "folder", RemoveRow = true, Settings = new() { ["directory"] = Ingress } };
        var first = Finished("01 Track.flac");
        var second = Finished("02 Track.flac");
        var service = Service();

        service.Enqueue([new SendRequestItem(first.Id)], ["ingress"]);
        service.Enqueue([new SendRequestItem(second.Id)], ["ingress"], new SendChoices { RemoveRow = false });
        await service.RunOnceAsync(T0);
        await service.RunOnceAsync(T0);

        Assert.Equal([first.Id], Removed);
    }

    [Fact]
    public async Task A_send_already_sent_is_refused_unless_sent_again()
    {
        var download = Finished("01 Track.flac");
        var service = Service();

        service.Enqueue([new SendRequestItem(download.Id)], ["library"]);
        await service.RunOnceAsync(T0);

        var (queued, refused) = service.Enqueue([new SendRequestItem(download.Id)], ["library"]);
        Assert.Empty(queued);
        Assert.Equal(SendCodes.Sent, Assert.Single(refused).Code);

        var again = service.Enqueue([new SendRequestItem(download.Id)], ["library"], new SendChoices { Again = true });
        Assert.Single(again.Queued);
        await service.RunOnceAsync(T0);
        Assert.Equal(2, Library.Batches.Count);
        Assert.True(Library.Batches[1].Single().Again);
    }

    [Fact]
    public void A_send_in_the_queue_is_not_queued_twice()
    {
        var download = Finished("01 Track.flac");
        var service = Service();

        var first = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single();
        var second = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single();

        Assert.Equal(first.SendId, second.SendId);
        Assert.Single(service.Recent());
    }

    [Fact]
    public async Task A_queued_send_can_be_cancelled_and_is_never_delivered()
    {
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        Assert.True(service.Cancel(id));
        Assert.False(service.Cancel(id));
        await service.RunOnceAsync(T0);

        Assert.Equal(SendStates.Cancelled, service.Find(id).State);
        Assert.Empty(Library.Batches);
    }

    [Fact]
    public void A_cancel_and_a_start_at_the_same_moment_never_both_win()
    {
        var store = new SendStore(Factory());
        var cancelled = store.Add(new SendJob { TransferId = Guid.NewGuid(), Destination = "library", QueuedAt = T0 });
        var started = store.Add(new SendJob { TransferId = Guid.NewGuid(), Destination = "library", QueuedAt = T0 });

        Assert.True(store.TryCancel(cancelled.Id, T0));
        Assert.False(store.TryStart(cancelled.Id, T0, "sending"));
        Assert.Equal(SendStates.Cancelled, store.Get(cancelled.Id).State);

        Assert.True(store.TryStart(started.Id, T0, "sending"));
        Assert.False(store.TryCancel(started.Id, T0));
        Assert.Equal(SendStates.Sending, store.Get(started.Id).State);
    }

    [Fact]
    public void Downloads_that_cannot_be_sent_are_refused_with_why()
    {
        var running = Finished("01 Track.flac");
        running.State = TransferStates.InProgress;
        var gone = Finished("02 Track.flac");
        File.Delete(gone.LocalFilename);
        var cover = Finished("cover.jpg");

        var (queued, refused) = Service().Enqueue(
            [new SendRequestItem(running.Id), new SendRequestItem(gone.Id), new SendRequestItem(cover.Id), new SendRequestItem(Guid.NewGuid())],
            ["ingress"]);

        Assert.Empty(queued);
        Assert.Equal(
            ["it has not finished downloading", "its file is gone", "it is not an audio file in the downloads directory", "there is no such download"],
            refused.Select(r => r.Reason));
    }

    [Fact]
    public void An_unknown_destination_or_one_its_connector_refuses_is_refused_for_every_download()
    {
        Send.Destinations["broken"] = new SendDestinationOptions { Connector = "folder", Settings = new() { ["directory"] = "relative" } };
        Send.Destinations["later"] = new SendDestinationOptions { Connector = "nothing-yet" };
        var download = Finished("01 Track.flac");

        var refused = Service().Enqueue([new SendRequestItem(download.Id)], ["nowhere", "broken", "later"]).Refused;

        Assert.Equal(3, refused.Count);
        Assert.All(refused, r => Assert.Equal(SendCodes.Destination, r.Code));
        Assert.Contains("there is no destination named nowhere", refused[0].Reason);
        Assert.Contains("not an absolute path", refused[1].Reason);
        Assert.Contains("no 'nothing-yet' connector", refused[2].Reason);
    }

    [Fact]
    public async Task A_destination_taken_out_of_the_configuration_refuses_what_was_queued_for_it()
    {
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        Send.Destinations.Remove("library");
        await service.RunOnceAsync(T0);

        Assert.Equal(SendStates.Refused, service.Find(id).State);
        Assert.Equal(SendCodes.Destination, service.Find(id).Code);
    }

    [Fact]
    public async Task The_core_knows_no_connector_a_second_one_registered_beside_the_folder_takes_a_batch()
    {
        // a connector that takes many files in one go, names none itself, and only copies: what a library would be
        Library.Capabilities = new SendCapabilities { MaxBatch = 10, Names = false, Modes = [SendModes.Copy], Formats = [".flac"] };
        Library.Answer = item => SendResult.Sent($"library:{item.SendId}", item.Name);
        var downloads = new[] { Finished("01 A.flac"), Finished("02 B.flac"), Finished("03 C.flac") };
        var service = Service();

        // a move and names asked for: the library offers neither, so its own defaults apply
        var (queued, refused) = service.Enqueue(downloads.Select(d => new SendRequestItem(d.Id, "renamed.flac")), ["library"], new SendChoices { Mode = SendModes.Move });

        Assert.Equal(3, queued.Count);
        Assert.Empty(refused);
        Assert.Equal(3, await service.RunOnceAsync(T0));

        var batch = Assert.Single(Library.Batches);
        Assert.Equal(3, batch.Count);
        Assert.Equal(["01 A.flac", "02 B.flac", "03 C.flac"], batch.Select(i => i.Name));
        Assert.All(batch, i => Assert.Equal(SendModes.Copy, i.Mode));
        Assert.All(downloads, d => Assert.True(File.Exists(d.LocalFilename)));
        Assert.All(service.Recent(), s => Assert.Equal(SendStates.Sent, s.State));
        Assert.Equal(queued.Select(q => $"library:{q.SendId}"), service.Recent().Select(s => s.Ref));

        // and the folder connector beside it is untouched
        Assert.Empty(Directory.GetFiles(Ingress));
    }

    [Fact]
    public async Task A_file_the_connector_does_not_take_is_refused_when_nothing_converts_it()
    {
        Library.Capabilities = new SendCapabilities { Formats = [".aiff"] };
        var download = Finished("01 Track.flac");
        var service = Service();
        var id = service.Enqueue([new SendRequestItem(download.Id)], ["library"]).Queued.Single().SendId;

        await service.RunOnceAsync(T0);

        Assert.Equal(SendStates.Refused, service.Find(id).State);
        Assert.Equal(SendCodes.Format, service.Find(id).Code);
        Assert.Empty(Library.Batches);
    }

    [Fact]
    public async Task A_destination_that_converts_first_is_sent_the_copy_and_the_copy_is_cleaned_up()
    {
        Send.Destinations["library"] = new SendDestinationOptions { Connector = "library", Convert = "pioneer-xdj-rx2" };
        Library.Capabilities = new SendCapabilities { Formats = [".aiff"], Names = true };
        string seen = null;
        Library.Answer = item =>
        {
            seen = File.Exists(item.Path) ? item.Path : null;
            return SendResult.Sent("library:1", item.Name);
        };
        var download = Finished("01 Track.flac");
        var conversions = Conversions((source, folder) =>
        {
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, Path.GetFileNameWithoutExtension(source) + ".aiff");
            File.WriteAllBytes(copy, [7, 7, 7]);
            return new ConvertedCopy(ConversionOutcomes.Convert, copy, "AIFF");
        });
        var service = Service(conversions);

        service.Enqueue([new SendRequestItem(download.Id, "Renamed.flac")], ["library"]);
        await service.RunOnceAsync(T0);

        var item = Assert.Single(Assert.Single(Library.Batches));
        Assert.True(item.Converted);
        Assert.Equal("Renamed.aiff", item.Name);
        Assert.NotNull(seen);
        Assert.EndsWith(".aiff", seen);
        Assert.False(File.Exists(seen), "the copy made for the destination is removed once it is delivered");
        Assert.True(File.Exists(download.LocalFilename));
        Assert.Equal(SendStates.Sent, Assert.Single(service.Recent()).State);
    }

    [Fact]
    public async Task A_file_the_device_plays_as_it_is_is_sent_as_it_is()
    {
        Send.Destinations["library"] = new SendDestinationOptions { Connector = "library", Convert = "pioneer-xdj-rx2" };
        var download = Finished("01 Track.flac");
        var service = Service(Conversions((_, _) => new ConvertedCopy(ConversionOutcomes.Leave, null, "left as it is")));

        service.Enqueue([new SendRequestItem(download.Id)], ["library"]);
        await service.RunOnceAsync(T0);

        var item = Assert.Single(Assert.Single(Library.Batches));
        Assert.False(item.Converted);
        Assert.Equal(Path.GetFileName(download.LocalFilename), Path.GetFileName(item.Path));
        Assert.Equal(File.ReadAllBytes(download.LocalFilename), File.ReadAllBytes(item.Path));
    }

    [Fact]
    public async Task An_ended_send_is_listed_for_an_hour_and_one_not_ended_for_as_long_as_it_waits()
    {
        Library.Readiness = SendReadiness.Wait("the library's program is open");
        var sent = Finished("01 Track.flac");
        var waiting = Finished("02 Track.flac");
        var service = Service();

        var sentId = service.Enqueue([new SendRequestItem(sent.Id)], ["ingress"]).Queued.Single().SendId;
        var waitingId = service.Enqueue([new SendRequestItem(waiting.Id)], ["library"]).Queued.Single().SendId;
        await service.RunOnceAsync(T0);

        Assert.Equal(SendStates.Sent, service.Find(sentId).State);
        Assert.Equal(SendStates.Waiting, service.Find(waitingId).State);

        Now = T0 + SendService.Kept;
        Assert.Equal([sentId, waitingId], service.Recent().Select(s => s.Id));

        Now = T0 + SendService.Kept + TimeSpan.FromSeconds(1);
        Assert.Equal([waitingId], service.Recent().Select(s => s.Id));
    }

    [Fact]
    public void The_migration_makes_a_table_the_store_reads_and_writes()
    {
        var file = Path.Combine(Root, "transfers.db");
        var connection = $"Data Source={file}";
        var migration = new Z2026_12_09_SendsMigration(new ConnectionStringDictionary(new Dictionary<Database, ConnectionString> { [Database.Transfers] = connection }));

        Assert.True(migration.NeedsToBeApplied());
        migration.Apply();
        Assert.False(migration.NeedsToBeApplied());
        migration.Apply();

        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(new DbContextOptionsBuilder<TransfersDbContext>().UseSqlite(connection).Options));
        var store = new SendStore(factory.Object);

        var job = store.Add(new SendJob { TransferId = Guid.NewGuid(), Destination = "ingress", QueuedAt = T0, State = SendStates.Sending, Name = "a.flac" });
        Assert.Equal(1, store.Recover());

        var read = store.Get(job.Id);
        Assert.Equal(SendStates.Queued, read.State);
        Assert.Equal("a.flac", read.Name);
        Assert.Equal(T0, read.QueuedAt);
        Assert.Equal(DateTimeKind.Utc, read.QueuedAt.Kind);

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void The_api_is_not_there_while_send_is_off()
    {
        Send = new SendOptions { Enabled = false };
        var controller = new SendController(Service());

        Assert.IsType<NotFoundResult>(controller.Send(new SendRequest { Ids = [Guid.NewGuid()], Destinations = ["ingress"] }));
        Assert.IsType<NotFoundResult>(controller.List());
        Assert.IsType<NotFoundResult>(controller.Check());
    }

    [Fact]
    public void The_api_queues_and_answers_at_once()
    {
        var download = Finished("01 Track.flac");
        var controller = new SendController(Service());

        Assert.IsType<BadRequestObjectResult>(controller.Send(new SendRequest { Destinations = ["ingress"] }));
        Assert.IsType<BadRequestObjectResult>(controller.Send(new SendRequest { Ids = [download.Id] }));
        Assert.IsType<BadRequestObjectResult>(controller.Send(new SendRequest { Ids = [download.Id], Destinations = ["ingress"], Mode = "teleport" }));

        var accepted = Assert.IsType<ObjectResult>(controller.Send(new SendRequest { Items = [new SendRequestItem(download.Id, "New.flac")], Destinations = ["ingress"] }));
        Assert.Equal(202, accepted.StatusCode);
        var response = Assert.IsType<SendResponse>(accepted.Value);
        Assert.Single(response.Queued);

        // not delivered by the request: the queue does that
        Assert.Empty(Directory.GetFiles(Ingress));
        Assert.Equal(SendStates.Queued, Assert.Single(Assert.IsType<List<SendStatus>>(Assert.IsType<OkObjectResult>(controller.List()).Value)).State);
    }

    [Fact]
    public void The_api_suggests_a_name_from_a_downloads_tags_and_writes_nothing()
    {
        var download = Downloaded(AudioFiles.Make(Downloads, "01 Track.aiff"));

        using (var file = TagLib.File.Create(download.LocalFilename))
        {
            file.Tag.Performers = ["Artist feat. Other"];
            file.Tag.Title = "Title: Part 2";
            file.Tag.Subtitle = "Extended Mix";
            file.Save();
        }

        var before = File.ReadAllBytes(download.LocalFilename);
        var controller = new SendController(Service());

        var ok = Assert.IsType<OkObjectResult>(controller.Suggest(new SendSuggestRequest { Ids = [download.Id] }));
        var suggestion = Assert.Single(Assert.IsType<List<SendNameSuggestion>>(ok.Value));

        Assert.Equal(download.Id, suggestion.Id);
        Assert.Equal("Artist feat. Other - Title - Part 2 (Extended Mix).aiff", suggestion.Name);
        Assert.Equal(new SendNameTags("Artist feat. Other", "Title: Part 2", "Extended Mix"), suggestion.Tags);
        Assert.Null(suggestion.Reason);
        Assert.Equal(before, File.ReadAllBytes(download.LocalFilename));
    }

    [Fact]
    public void The_api_suggests_nothing_for_a_download_it_does_not_have_or_one_without_tags()
    {
        var bare = Downloaded(AudioFiles.Make(Downloads, "02 Track.wav"));
        var noise = Finished("03 Track.flac");
        var outside = Downloaded(AudioFiles.Make(Root, "elsewhere.wav"));
        var unknown = Guid.NewGuid();
        var controller = new SendController(Service());

        var ok = Assert.IsType<OkObjectResult>(controller.Suggest(new SendSuggestRequest { Ids = [unknown, bare.Id, noise.Id, outside.Id, bare.Id] }));
        var all = Assert.IsType<List<SendNameSuggestion>>(ok.Value);

        Assert.Equal([unknown, bare.Id, noise.Id, outside.Id], all.Select(s => s.Id));
        Assert.All(all, s => Assert.Null(s.Name));
        Assert.Equal("there is no such download", all[0].Reason);
        Assert.Null(all[0].Tags);
        Assert.Equal("it has no title tag", all[1].Reason);
        Assert.Equal(new SendNameTags(null, null, null), all[1].Tags);
        Assert.Equal("its tags could not be read", all[2].Reason);
        Assert.Equal("it is not an audio file in the downloads directory", all[3].Reason);
        Assert.Null(all[3].Tags);
    }

    [Fact]
    public void The_api_suggests_for_some_downloads_only_while_send_is_on()
    {
        var controller = new SendController(Service());

        Assert.IsType<BadRequestObjectResult>(controller.Suggest(new SendSuggestRequest()));
        Assert.IsType<BadRequestObjectResult>(controller.Suggest(new SendSuggestRequest { Ids = Enumerable.Range(0, SendController.MaximumIds + 1).Select(_ => Guid.NewGuid()).ToList() }));

        Send = new SendOptions { Enabled = false };

        Assert.IsType<NotFoundResult>(new SendController(Service()).Suggest(new SendSuggestRequest { Ids = [Guid.NewGuid()] }));
    }

    [Theory]
    [InlineData(null, "01 Track.flac", "01 Track.flac", "01 Track.flac")]
    [InlineData("New Name.flac", "01 Track.flac", "01 Track.flac", "New Name.flac")]
    [InlineData("New Name.flac", "01 Track.flac", "01 Track.aiff", "New Name.aiff")]
    [InlineData("Mr. Brown", "01 Track.flac", "01 Track.flac", "Mr. Brown.flac")]
    [InlineData("Mr. Brown.aiff", "01 Track.flac", "x.aiff", "Mr. Brown.aiff")]
    public void A_name_keeps_the_extension_of_the_file_sent(string asked, string original, string sent, string expected)
    {
        Assert.Equal(expected, SendNames.For(asked, original, sent));
    }

    private SendService Service(ConversionService conversions = null)
    {
        var options = new slskd.Options
        {
            Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Path.Combine(Root, "incomplete") },
            Transfers = new slskd.Options.TransfersOptions { Send = Send },
        };

        var monitor = new TestOptionsMonitor<slskd.Options>(options);
        var connectors = new SendConnectors([new FolderConnector(), Library]);

        return new SendService(
            monitor,
            new SendDestinations(monitor, connectors),
            new SendStore(Factory()),
            DownloadService.Object,
            new FileService(monitor),
            conversions,
            background: false)
        {
            StagingRoot = Path.Combine(Root, "staging"),
            UtcNow = () => Now,
        };
    }

    private ConversionService Conversions(Func<string, string, ConvertedCopy> convert)
    {
        var monitor = new TestOptionsMonitor<slskd.Options>(new slskd.Options());
        var mock = new Mock<ConversionService>(monitor, DownloadService.Object, new FileService(monitor), Mock.Of<IConversionTool>(), null, null, null, null, null);

        mock.Setup(c => c.ConvertCopyAsync(It.IsAny<string>(), It.IsAny<ConversionTarget>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string source, ConversionTarget _, string folder, CancellationToken _) => Task.FromResult(convert(source, folder)));

        return mock.Object;
    }

    private IDbContextFactory<TransfersDbContext> Factory()
    {
        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(dbOptions));
        return factory.Object;
    }

    // a finished download of made-up bytes, never anyone's music: Send reads no audio, only the file
    private Transfer Finished(string name)
    {
        var path = Path.Combine(Downloads, name);
        var bytes = new byte[4096];
        new Random(name.GetHashCode()).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);

        return Downloaded(path);
    }

    // a finished download of a file already made
    private Transfer Downloaded(string path)
    {
        var download = new Transfer
        {
            Id = Guid.NewGuid(),
            Direction = TransferDirection.Download,
            Username = "somebody",
            Filename = "remote\\" + Path.GetFileName(path),
            LocalFilename = path,
            State = TransferStates.Completed | TransferStates.Succeeded,
        };

        DownloadList.Add(download);
        return download;
    }

    /// <summary>
    ///     A second connector, as a library's would be: it records what it is handed and answers as told.
    /// </summary>
    private sealed class FakeConnector(string kind) : ISendConnector
    {
        public string Kind { get; } = kind;
        public SendCapabilities Capabilities { get; set; } = new() { MaxBatch = 10 };
        public SendReadiness Readiness { get; set; } = SendReadiness.Yes;
        public Func<SendItem, SendResult> Answer { get; set; } = item => SendResult.Sent($"fake:{item.SendId}", item.Name);
        public List<List<SendItem>> Batches { get; } = [];

        public IEnumerable<string> Validate(SendDestination destination) => [];

        SendCapabilities ISendConnector.Capabilities(SendDestination destination) => Capabilities;

        public Task<SendReadiness> CheckAsync(SendDestination destination, CancellationToken cancellationToken = default) => Task.FromResult(Readiness);

        public Task<IReadOnlyList<SendResult>> SendAsync(SendDestination destination, IReadOnlyList<SendItem> batch, IProgress<SendProgress> progress, CancellationToken cancellationToken = default)
        {
            Batches.Add(batch.ToList());
            return Task.FromResult<IReadOnlyList<SendResult>>(batch.Select(Answer).ToList());
        }
    }
}
