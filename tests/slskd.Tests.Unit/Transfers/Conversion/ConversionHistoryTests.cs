// <copyright file="ConversionHistoryTests.cs" company="Robert S.">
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
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Moq;
using slskd.Files;
using slskd.Migrations;
using slskd.Transfers;
using slskd.Transfers.API;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;
using slskd.Users;
using Xunit;
using Transfer = slskd.Transfers.Transfer;
using TransferDirection = Soulseek.TransferDirection;
using TransferStates = Soulseek.TransferStates;

/// <summary>
///     The history of a download's file: each conversion that replaced it, recorded in the transfers database with what
///     it was made for and both files as ffprobe read them, carried on the downloads list, and gone with the download.
/// </summary>
public sealed class ConversionHistoryTests : ConversionTestBase, IDisposable
{
    private static readonly string[] Flac24 = ["-c:a", "flac", "-sample_fmt", "s32", "-bits_per_raw_sample", "24"];

    private readonly string connectionString = $"Data Source=history_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection anchor;
    private readonly DbContextOptions<TransfersDbContext> dbOptions;
    private readonly CountingInterceptor queries = new();

    public ConversionHistoryTests()
    {
        // keep the shared-cache in-memory database alive for the life of the test
        anchor = new SqliteConnection(connectionString);
        anchor.Open();

        dbOptions = new DbContextOptionsBuilder<TransfersDbContext>().UseSqlite(connectionString).AddInterceptors(queries).Options;

        using var context = new TransfersDbContext(dbOptions);
        context.Database.EnsureCreated();
    }

    public new void Dispose()
    {
        anchor.Dispose();
        base.Dispose();
    }

    [Fact]
    public async Task A_replace_for_a_profile_records_the_profile_and_both_files_as_ffprobe_reads_them()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone("01 Tone.flac", rate: 96000, codec: Flac24);
        var size = new FileInfo(source).Length;
        var download = Finished(source);
        var service = Service(new() { Enabled = true, Target = "pioneer-xdj-rx2", Original = "replace" }, history: History());
        var before = DateTime.UtcNow;

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);

        // read back through a store of its own, as after a restart
        var step = Assert.Single(History().Of([download.Id])[download.Id]);

        Assert.InRange(step.At, before, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, step.At.Kind);

        Assert.Equal(ConversionChoices.Profile, step.Target.Chosen);
        Assert.Equal("pioneer-xdj-rx2", step.Target.Profile);
        Assert.Equal("Pioneer DJ XDJ-RX2", step.Target.Name);
        Assert.Equal("aiff", step.Target.Format);
        Assert.Equal(48000, step.Target.SampleRate);
        Assert.Null(step.Target.Bitrate);
        Assert.True(step.Target.Tags);
        Assert.True(step.Target.Artwork);

        Assert.Equal("01 Tone.flac", step.From.Name);
        Assert.Equal(size, step.From.Size);
        Assert.Equal(("flac", "flac", "flac", true, 96000, 24, 2), (step.From.Container, step.From.Codec, step.From.Format, step.From.Lossless, step.From.SampleRate, step.From.BitDepth, step.From.Channels));

        // a lossless file's bitrate too: FLAC's stream gives none, so the container's
        Assert.True(step.From.Bitrate > 0);
        Assert.InRange(step.From.Duration.Value, 4.9, 5.1);

        Assert.Equal("01 Tone.aiff", step.To.Name);
        Assert.Equal(new FileInfo(status.Output).Length, step.To.Size);
        Assert.Equal(("aiff", "pcm_s24be", "aiff", true, 48000, 24, 2), (step.To.Container, step.To.Codec, step.To.Format, step.To.Lossless, step.To.SampleRate, step.To.BitDepth, step.To.Channels));
        Assert.Equal(48000 * 24 * 2 / 1000, step.To.Bitrate);
        Assert.False(step.To.FloatingPoint);

        // the record names the copy now, and the peer's name for the file is as it was
        Assert.Equal(status.Output, download.LocalFilename);
        Assert.Equal("remote\\01 Tone.flac", download.Filename);
    }

    [Fact]
    public async Task Flac_to_alac_to_aiff_is_two_steps_listed_in_order_and_removing_the_download_takes_file_record_and_history()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone(Path.Combine("Peer", "Album", "02 Tone.flac"), rate: 96000, codec: Flac24);
        var download = Insert("02 Tone.flac", source);
        var other = Insert("other.flac", null);
        Step(other.Id, "other.flac", "other.aiff");

        var options = Options(new() { Enabled = true, Custom = new() { Format = "alac", From = ["flac"] }, Original = "replace" });
        var monitor = new TestOptionsMonitor<slskd.Options>(options);
        var files = new FileService(monitor);
        var downloads = RealDownloads(monitor);
        var service = new ConversionService(monitor, downloads, files, new ConversionTool(monitor), history: History());

        // by the configured rule, FLAC to ALAC; then AIFF at 48 kHz, chosen in the dialog
        Assert.Equal(ConversionStates.Done, (await service.ConvertAsync(download.Id)).State);

        var aiff = service.TargetFor(new ConversionTargetRequest { Format = "aiff", SampleRate = 48000 }, out var problem);
        Assert.Null(problem);
        Assert.Equal(ConversionStates.Done, (await service.ConvertAsync(download.Id, aiff)).State);

        // the list, from the database
        var controller = Controller(downloads, files, options, service);
        var result = Assert.IsType<OkObjectResult>(await controller.GetDownloadsAsync(includeRemoved: false));
        var listed = ((IEnumerable<UserResponse>)result.Value).SelectMany(u => u.Directories).SelectMany(d => d.Files).Single(f => f.Id == download.Id);
        var steps = listed.ConversionHistory;

        Assert.Equal(2, steps.Count);
        Assert.Equal(Path.Combine(Downloads, "Peer", "Album", "02 Tone.aiff"), listed.LocalFilename);
        Assert.Equal("@@peer\\Album\\02 Tone.flac", listed.Filename);

        Assert.Equal(new ConversionHistoryTarget(ConversionChoices.Rule, "FLAC to ALAC", null, "alac", null, null, null, true, true), steps[0].Target);
        Assert.Equal(("02 Tone.flac", "flac", 96000, 24), (steps[0].From.Name, steps[0].From.Codec, steps[0].From.SampleRate, steps[0].From.BitDepth));
        Assert.Equal(("02 Tone.m4a", "alac", "alac", 96000, 24), (steps[0].To.Name, steps[0].To.Codec, steps[0].To.Format, steps[0].To.SampleRate, steps[0].To.BitDepth));

        Assert.Equal(new ConversionHistoryTarget(ConversionChoices.Format, null, null, "aiff", 48000, null, null, true, true), steps[1].Target);
        Assert.Equal(steps[0].To, steps[1].From);
        Assert.Equal(("02 Tone.aiff", "aiff", 48000, 24), (steps[1].To.Name, steps[1].To.Format, steps[1].To.SampleRate, steps[1].To.BitDepth));
        Assert.True(steps[0].At <= steps[1].At);
        Assert.Equal(["02 Tone.aiff"], Directory.GetFiles(Path.Combine(Downloads, "Peer", "Album")).Select(Path.GetFileName));

        // removed with its file: the file, the record and the history go together, and nobody else's history
        var removal = Assert.IsType<OkObjectResult>(await controller.CancelDownloadAsync(download.Username, download.Id.ToString(), remove: true));
        var removed = Assert.IsType<RemovalResult>(removal.Value);

        Assert.True(removed.Removed);
        Assert.True(removed.Deleted);
        Assert.False(File.Exists(listed.LocalFilename));
        Assert.Null(downloads.Find(t => t.Id == download.Id && !t.Removed));
        Assert.False(History().Of([download.Id]).ContainsKey(download.Id));
        Assert.Single(History().Of([other.Id])[other.Id]);
    }

    [Fact]
    public async Task Remove_records_nothing()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("03 Tone.flac"));
        var service = Service(new() { Enabled = true, Original = "remove" }, history: History());

        Assert.Equal(ConversionStates.Done, (await service.ConvertAsync(download.Id)).State);

        Assert.Empty(History().Of([download.Id]));
        using var context = new TransfersDbContext(dbOptions);
        Assert.Empty(context.ConversionSteps);
    }

    [Fact]
    public async Task A_kept_copy_is_recorded_with_its_path_and_both_files_readings_and_the_list_says_whether_it_is_there()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone(Path.Combine("Peer", "Album", "04 Tone.flac"), rate: 96000, codec: Flac24);
        var download = Insert("04 Tone.flac", source);
        var (service, downloads, files, options) = Real(new() { Enabled = true, Target = "pioneer-xdj-rx2" });

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.True(File.Exists(source));

        // read back through a store of its own, as after a restart
        var step = Assert.Single(History().Of([download.Id])[download.Id]);

        Assert.Equal(ConversionKinds.Copy, step.Kind);
        Assert.Equal(status.Output, step.Path);
        Assert.Equal(Path.Combine(Downloads, "Peer", "Album", "04 Tone.aiff"), step.Path);
        Assert.True(step.Id > 0);
        Assert.Equal(ConversionChoices.Profile, step.Target.Chosen);
        Assert.Equal(("04 Tone.flac", "flac", 96000, 24, new FileInfo(source).Length), (step.From.Name, step.From.Codec, step.From.SampleRate, step.From.BitDepth, step.From.Size.Value));
        Assert.Equal(("04 Tone.aiff", "pcm_s24be", 48000, 24, new FileInfo(status.Output).Length), (step.To.Name, step.To.Codec, step.To.SampleRate, step.To.BitDepth, step.To.Size.Value));

        // the download's own file is untouched, and the row still names it
        Assert.Equal(source, downloads.Find(t => t.Id == download.Id).LocalFilename);

        var controller = Controller(downloads, files, options);
        Assert.True(Listed(await controller.GetDownloadsAsync(includeRemoved: false), download.Id).ConversionHistory.Single().Exists);

        File.Delete(status.Output);
        Assert.False(Listed(await controller.GetDownloadsAsync(includeRemoved: false), download.Id).ConversionHistory.Single().Exists);
    }

    [Fact]
    public async Task A_copy_in_a_folder_of_its_own_is_recorded_there_and_served_from_there_by_its_entry_and_by_nothing_else()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var converted = Path.Combine(Root, "converted");
        var download = Insert("05 Tone.flac", Tone(Path.Combine("Peer", "05 Tone.flac"), rate: 44100, codec: ["-c:a", "flac"]));
        var other = Insert("other.flac", null);
        var (service, downloads, files, options) = Real(new() { Enabled = true, Destination = "folder", Directory = converted });

        var status = await service.ConvertAsync(download.Id);
        var step = Assert.Single(History().Of([download.Id])[download.Id]);

        Assert.Equal(Path.Combine(converted, "Peer", "05 Tone.aiff"), step.Path);
        Assert.Equal(status.Output, step.Path);

        var controller = Controller(downloads, files, options);

        // served: its own bytes, under its own name
        var served = Assert.IsType<FileStreamResult>(controller.GetConvertedCopy(download.Username, download.Id.ToString(), step.Id));
        using (served.FileStream)
        {
            using var read = new MemoryStream();
            served.FileStream.CopyTo(read);
            Assert.Equal(File.ReadAllBytes(step.Path), read.ToArray());
        }

        Assert.Equal("05 Tone.aiff", served.FileDownloadName);

        // nothing else: another download's id, a step that is not a copy, a step that is not there
        var replaced = History().Record(download.Id, step with { Kind = ConversionKinds.Replace, Path = null });
        Assert.IsType<NotFoundResult>(controller.GetConvertedCopy(other.Username, other.Id.ToString(), step.Id));
        Assert.IsType<NotFoundResult>(controller.GetConvertedCopy(download.Username, download.Id.ToString(), replaced));
        Assert.IsType<NotFoundResult>(controller.GetConvertedCopy(download.Username, download.Id.ToString(), 999_999));
        Assert.IsType<BadRequestResult>(controller.GetConvertedCopy(download.Username, "not-an-id", step.Id));

        // a recorded path outside the downloads and conversion directories is refused, though the file is there
        var outside = Path.Combine(Root, "elsewhere", "05 Tone.aiff");
        Directory.CreateDirectory(Path.GetDirectoryName(outside));
        File.Copy(step.Path, outside);
        var stray = History().Record(download.Id, step with { Path = outside });
        Assert.IsType<ForbidResult>(controller.GetConvertedCopy(download.Username, download.Id.ToString(), stray));

        // a copy since moved or deleted is not found
        File.Delete(step.Path);
        Assert.IsType<NotFoundResult>(controller.GetConvertedCopy(download.Username, download.Id.ToString(), step.Id));

        // and with retrieval off, nothing is served at all
        File.Copy(outside, step.Path);
        var off = Controller(downloads, files, Options(options.Transfers.Conversion, retrieval: false));
        Assert.IsType<ForbidResult>(off.GetConvertedCopy(download.Username, download.Id.ToString(), step.Id));
    }

    [Fact]
    public async Task Removing_a_download_with_its_file_deletes_its_copies_entries_but_never_the_copies()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var source = Tone(Path.Combine("Peer", "06 Tone.flac"), rate: 44100, codec: Flac24);
        var download = Insert("06 Tone.flac", source);
        var (service, downloads, files, options) = Real(new() { Enabled = true });

        var copy = (await service.ConvertAsync(download.Id)).Output;
        var mp3 = service.TargetFor(new ConversionTargetRequest { Format = "mp3", Bitrate = 192 }, out _);
        var second = (await service.ConvertAsync(download.Id, mp3)).Output;

        Assert.Equal(2, History().Of([download.Id])[download.Id].Count);

        var controller = Controller(downloads, files, options);
        var removed = Assert.IsType<RemovalResult>(Assert.IsType<OkObjectResult>(await controller.CancelDownloadAsync(download.Username, download.Id.ToString(), remove: true)).Value);

        Assert.True(removed.Deleted);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(copy));
        Assert.True(File.Exists(second));
        Assert.Empty(History().Of([download.Id]));
    }

    [Fact]
    public void The_migration_makes_the_table_on_a_database_from_before_it()
    {
        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Database.ExecuteSqlRaw("DROP TABLE ConversionSteps");
        }

        var migration = new Z2026_12_05_ConversionStepsMigration(
            new ConnectionStringDictionary(new Dictionary<Database, ConnectionString> { [Database.Transfers] = connectionString }));

        Assert.True(migration.NeedsToBeApplied());
        migration.Apply();
        Assert.False(migration.NeedsToBeApplied());

        // and again, as every start runs it: nothing to do, and nothing lost
        var id = Guid.NewGuid();
        Step(id, "a.flac", "a.aiff");
        migration.Apply();

        var step = Assert.Single(History().Of([id])[id]);
        Assert.Equal("a.flac", step.From.Name);
        Assert.Equal("a.aiff", step.To.Name);
        Assert.Equal("aiff", step.Target.Format);
    }

    [Fact]
    public void The_migration_gives_a_table_in_its_first_form_the_columns_copies_need_and_keeps_its_rows()
    {
        // the table as a first build made it, before copies were recorded: no Kind, no Path, and one row
        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Database.ExecuteSqlRaw("DROP TABLE ConversionSteps");
            context.Database.ExecuteSqlRaw(@"
                CREATE TABLE ConversionSteps (
                    Id INTEGER NOT NULL CONSTRAINT PK_ConversionSteps PRIMARY KEY AUTOINCREMENT,
                    TransferId TEXT NOT NULL,
                    ConvertedAt TEXT NOT NULL,
                    Target TEXT NOT NULL,
                    FromFile TEXT NOT NULL,
                    ToFile TEXT NOT NULL
                );");
            context.Database.ExecuteSqlRaw(
                "INSERT INTO ConversionSteps (TransferId, ConvertedAt, Target, FromFile, ToFile) VALUES ({0}, {1}, {2}, {3}, {4})",
                Guid.Empty.ToString(),
                "2026-12-05T00:00:00Z",
                "{\"format\":\"aiff\"}",
                "{\"name\":\"old.flac\"}",
                "{\"name\":\"old.aiff\"}");
        }

        var migration = new Z2026_12_05_ConversionStepsMigration(
            new ConnectionStringDictionary(new Dictionary<Database, ConnectionString> { [Database.Transfers] = connectionString }));

        Assert.True(migration.NeedsToBeApplied());
        migration.Apply();
        Assert.False(migration.NeedsToBeApplied());

        // the old row kept, read as a replacement; and a copy can be recorded now
        using (var context = new TransfersDbContext(dbOptions))
        {
            Assert.Equal(1, context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM ConversionSteps WHERE Kind = 'replace'").Single());
        }

        var id = Guid.NewGuid();
        Step(id, "b.flac", "b.aiff");
        Assert.Equal("b.aiff", Assert.Single(History().Of([id])[id]).To.Name);
    }

    [Fact]
    public async Task The_downloads_list_carries_each_downloads_history_read_in_one_query()
    {
        var once = Download("once.flac");
        var twice = Download("twice.flac");
        var never = Download("never.flac");
        Step(twice.Id, "twice.flac", "twice.aiff");
        Step(once.Id, "once.flac", "once.aiff");
        Step(twice.Id, "twice.aiff", "twice.wav");

        var downloads = new Mock<IDownloadService>();
        downloads.Setup(d => d.List(It.IsAny<Expression<Func<Transfer, bool>>>(), It.IsAny<bool>())).Returns(() => [once, twice, never]);
        var controller = Controller(downloads.Object, new Mock<FileService>(new Mock<IOptionsMonitor<slskd.Options>>().Object).Object, new slskd.Options());

        queries.Reset();
        var result = Assert.IsType<OkObjectResult>(await controller.GetDownloadsAsync(includeRemoved: false));
        var listed = ((IEnumerable<UserResponse>)result.Value).SelectMany(u => u.Directories).SelectMany(d => d.Files).ToDictionary(f => f.Id);

        Assert.Equal(1, queries.Count);
        Assert.Equal(["once.flac"], listed[once.Id].ConversionHistory.Select(s => s.From.Name));
        Assert.Equal(["twice.flac", "twice.aiff"], listed[twice.Id].ConversionHistory.Select(s => s.From.Name));
        Assert.Equal("twice.wav", listed[twice.Id].ConversionHistory[1].To.Name);
        Assert.Empty(listed[never.Id].ConversionHistory);
    }

    [Fact]
    public void Removing_or_pruning_a_download_removes_its_history_and_no_other()
    {
        var removed = Insert("gone.flac", null);
        var pruned = Insert("pruned.flac", null);
        var kept = Insert("kept.flac", null);
        Step(removed.Id, "gone.flac", "gone.aiff");
        Step(pruned.Id, "pruned.flac", "pruned.aiff");
        Step(kept.Id, "kept.flac", "kept.aiff");

        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Transfers.Where(t => t.Id == pruned.Id).ExecuteUpdate(t => t.SetProperty(x => x.EndedAt, DateTime.UtcNow.AddDays(-2)));
        }

        var service = RealDownloads(new TestOptionsMonitor<slskd.Options>(new slskd.Options()));

        Assert.True(service.Remove(removed.Id));
        Assert.Equal(1, service.Prune(60, TransferStates.Completed | TransferStates.Succeeded));

        var left = History().Of([removed.Id, pruned.Id, kept.Id]);
        Assert.Equal([kept.Id], left.Keys);
    }

    // a download still waiting, so the list asks nothing of its file
    private static Transfer Download(string name) => new()
    {
        Id = Guid.NewGuid(),
        Direction = TransferDirection.Download,
        Username = "somebody",
        Filename = "@@peer\\Album\\" + name,
        State = TransferStates.Queued | TransferStates.Remotely,
        RequestedAt = DateTime.UtcNow,
    };

    private static Transfer Listed(IActionResult result, Guid id)
        => ((IEnumerable<UserResponse>)Assert.IsType<OkObjectResult>(result).Value)
            .SelectMany(u => u.Directories)
            .SelectMany(d => d.Files)
            .Single(f => f.Id == id);

    private slskd.Options Options(slskd.Options.TransfersOptions.ConversionOptions conversion, bool retrieval = true) => new()
    {
        RemoteFileRetrieval = retrieval,
        Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Path.Combine(Root, "incomplete") },
        Transfers = new slskd.Options.TransfersOptions
        {
            Conversion = conversion,
            Download = new slskd.Options.TransfersOptions.GlobalDownloadOptions { DeleteFileOnRemoval = true },
        },
    };

    private ConversionHistory History() => new(Factory());

    // the conversion service over the real downloads, in the database, and the real file service
    private (ConversionService Service, DownloadService Downloads, FileService Files, slskd.Options Options) Real(slskd.Options.TransfersOptions.ConversionOptions conversion)
    {
        var options = Options(conversion);
        var monitor = new TestOptionsMonitor<slskd.Options>(options);
        var downloads = RealDownloads(monitor);
        var files = new FileService(monitor);

        return (new ConversionService(monitor, downloads, files, new ConversionTool(monitor), history: History()), downloads, files, options);
    }

    private IDbContextFactory<TransfersDbContext> Factory()
    {
        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(dbOptions));
        return factory.Object;
    }

    private DownloadService RealDownloads(IOptionsMonitor<slskd.Options> monitor) => new(
        new Mock<IBatchService>().Object,
        new Mock<slskd.Search.ISearchService>().Object,
        monitor,
        null,
        Factory(),
        null,
        null,
        null,
        null);

    private void Step(Guid download, string from, string to)
    {
        static ConversionHistoryFile File(string name)
        {
            var format = Path.GetExtension(name).TrimStart('.');
            return new(name, 1000, format, format, format, true, 44100, 16, false, 1411, 2, 5);
        }

        History().Record(download, new ConversionHistoryStep(
            DateTime.UtcNow,
            new ConversionHistoryTarget(ConversionChoices.Format, null, null, Path.GetExtension(to).TrimStart('.'), null, null, null, true, true),
            File(from),
            File(to)));
    }

    // a finished download in the database, its file where given
    private Transfer Insert(string name, string localFilename)
    {
        var download = Download(name);
        download.State = TransferStates.Completed | TransferStates.Succeeded;
        download.LocalFilename = localFilename;
        download.EndedAt = DateTime.UtcNow;

        using var context = new TransfersDbContext(dbOptions);
        context.Transfers.Add(download);
        context.SaveChanges();

        return download;
    }

    private TransfersController Controller(IDownloadService downloads, FileService files, slskd.Options options, ConversionService conversions = null)
    {
        var snapshot = new Mock<IOptionsSnapshot<slskd.Options>>();
        snapshot.SetupGet(o => o.Value).Returns(options);

        return new TransfersController(
            transferService: new TransferService(contextFactory: null, downloadService: downloads),
            userService: new Mock<IUserService>().Object,
            fileService: files,
            downloadTicketService: new DownloadTicketService(),
            downloadFileAvailability: new DownloadFileAvailability(),
            downloadFileDuration: new DownloadFileDuration(),
            searchExistence: new slskd.Search.SearchExistence(new Mock<IDbContextFactory<slskd.Search.SearchDbContext>>().Object),
            optionsSnapshot: snapshot.Object,
            conversionService: conversions,
            conversionHistory: History());
    }

    // counts the queries sent to the database
    private sealed class CountingInterceptor : DbCommandInterceptor
    {
        private int count;

        public int Count => count;

        public void Reset() => Interlocked.Exchange(ref count, 0);

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Interlocked.Increment(ref count);
            return result;
        }
    }
}
