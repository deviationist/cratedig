// <copyright file="BpmTagWriterTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Player;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using slskd.Files;
using slskd.Migrations;
using slskd.Player;
using slskd.Transfers;
using slskd.Transfers.Conversion;
using slskd.Transfers.Downloads;
using slskd.Transfers.Uploads;
using Xunit;
using TransferDirection = Soulseek.TransferDirection;
using TransferStates = Soulseek.TransferStates;

/// <summary>
///     Writing the measured BPM into a downloaded file that has none: the rules, the safety around the write, and what
///     the write leaves for everything else that knows the file. Every file is a generated tone in the test's own folder.
/// </summary>
public sealed class BpmTagWriterTests : IDisposable
{
    private readonly string connectionString = $"Data Source=bpmtags_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection anchor;
    private readonly DbContextOptions<TransfersDbContext> dbOptions;
    private readonly List<Transfer> downloads = [];

    public BpmTagWriterTests()
    {
        anchor = new SqliteConnection(connectionString);
        anchor.Open();

        dbOptions = new DbContextOptionsBuilder<TransfersDbContext>().UseSqlite(connectionString).Options;
        using var context = new TransfersDbContext(dbOptions);
        context.Database.EnsureCreated();

        Root = Path.Combine(AudioFiles.RealTemp(), $"slskd.bpmwrite.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Downloads);
    }

    private string Root { get; }
    private string Downloads => Path.Combine(Root, "downloads");
    private string Work => Path.Combine(Root, "work");
    private string Cache => Path.Combine(Root, "cache");

    public void Dispose()
    {
        anchor.Dispose();

        // a read-only file left by a test cannot be deleted with its folder on every system
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }

    [Fact]
    public async Task A_measured_bpm_goes_into_a_file_without_one_in_place_and_once()
    {
        var (download, file) = Downloaded("track.wav");
        Analysed(download, file, 127.98);
        var inode = AudioFiles.Inode(file);
        var link = HardLink(file);
        var writer = Writer();

        var result = await writer.WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Written, result.State);
        Assert.True(BpmTags.TryRead(file, out var tag));
        Assert.Equal(new FileBpm(128, true, 127.98), tag);

        // the same file, not a new one renamed over it: a hard link another tool made sees the tag too
        Assert.Equal(inode, AudioFiles.Inode(file));

        if (link is not null)
        {
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(link));
        }

        // recorded, and no copy left behind
        using (var context = new TransfersDbContext(dbOptions))
        {
            var write = Assert.Single(context.BpmTagWrites);
            Assert.Equal((download.Id, 128, 127.98), (write.TransferId, write.Bpm, write.Measured));
        }

        Assert.Empty(Directory.GetFiles(Work));

        // and never twice, whatever is in the file by then
        var bytes = File.ReadAllBytes(file);
        var again = await writer.WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Skipped, again.State);
        Assert.Equal("its BPM was written once already", again.Reason);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("124")]
    [InlineData("0")]
    public async Task A_file_with_a_bpm_field_is_left_as_it_is(string text)
    {
        var (download, file) = Downloaded("tagged.wav");
        AudioFiles.SetId3Bpm(file, text);
        Analysed(download, file, 127.98);
        var bytes = File.ReadAllBytes(file);

        var result = await Writer().WriteAsync(download.Id);

        Assert.Equal((BpmWriteState.Skipped, "it has a BPM tag"), (result.State, result.Reason));
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task A_marker_with_no_bpm_beside_it_is_not_written_to_either()
    {
        // a measured tag whose BPM someone removed, leaving the marker
        var (download, file) = Downloaded("cleared.wav");
        BpmTags.Write(file, 128, 127.98);
        Edit(file, f => ((TagLib.Id3v2.Tag)f.GetTag(TagLib.TagTypes.Id3v2)).RemoveFrames("TBPM"));
        Analysed(download, file, 127.98);
        var bytes = File.ReadAllBytes(file);

        var result = await Writer().WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Skipped, result.State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task A_tempo_that_changes_is_not_written_and_a_drift_within_one_whole_beat_is()
    {
        var (changing, first) = Downloaded("changing.wav");
        var (drifting, second) = Downloaded("drifting.wav");
        Analysed(changing, first, 120, constant: false, segments: [120, 126]);
        Analysed(drifting, second, 127.98, constant: false, segments: [127.98, 128.03]);
        var writer = Writer();

        var refused = await writer.WriteAsync(changing.Id);
        var written = await writer.WriteAsync(drifting.Id);

        Assert.Equal((BpmWriteState.Skipped, "its tempo changes"), (refused.State, refused.Reason));
        Assert.Equal(BpmWriteState.Written, written.State);
        Assert.True(BpmTags.TryRead(first, out var none));
        Assert.False(none.Present);
    }

    [Theory]
    [InlineData("cratedig-v1")]
    [InlineData("other-analyser-v6")]
    public async Task Only_a_tempo_the_helper_measured_here_is_written(string version)
    {
        // the quality-only label has no tempo of the helper's, and a provider's tempo is not this server's measurement
        var (download, file) = Downloaded("elsewhere.wav");
        Analysed(download, file, 128, version: version);

        var result = await Writer().WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Skipped, result.State);
        Assert.True(BpmTags.TryRead(file, out var none));
        Assert.False(none.Present);
    }

    [Fact]
    public async Task A_file_that_is_not_the_audio_measured_is_not_written_to()
    {
        // another file put at the same path since: the overwrite strategy, or a person
        var (download, file) = Downloaded("replaced.wav");
        Analysed(download, file, 128, checksum: new string('0', 64));

        var result = await Writer().WriteAsync(download.Id);

        Assert.Equal((BpmWriteState.Skipped, "it is not the audio that was measured"), (result.State, result.Reason));
    }

    [Fact]
    public async Task Nothing_is_written_with_the_option_off_which_is_the_default_except_on_the_desktop()
    {
        var (download, file) = Downloaded("off.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);

        var result = await Writer(writeBpm: false).WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Skipped, result.State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.False(new slskd.Options().Player.Analysis.Builtin.WriteBpm);
        Assert.Equal("true", slskd.Profiles.Preset("desktop", "slskd")["slskd:player:analysis:builtin:writebpm"]);
        Assert.DoesNotContain(slskd.Profiles.Preset("server", "slskd").Keys, k => k.Contains("writebpm"));
    }

    [Fact]
    public async Task Nothing_is_written_while_the_file_is_being_uploaded()
    {
        var (download, file) = Downloaded("shared.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);
        var uploads = new Mock<IUploadService>();
        uploads.Setup(u => u.IsUploading(file)).Returns(true);

        var result = await Writer(uploads: uploads.Object).WriteAsync(download.Id);

        Assert.Equal((BpmWriteState.Later, "it is being uploaded"), (result.State, result.Reason));
        Assert.Equal(bytes, File.ReadAllBytes(file));

        // and once the upload has ended, it is
        uploads.Setup(u => u.IsUploading(file)).Returns(false);
        Assert.Equal(BpmWriteState.Written, (await Writer(uploads: uploads.Object).WriteAsync(download.Id)).State);
    }

    [Fact]
    public async Task Nothing_is_written_while_the_file_is_queued_for_conversion_or_converting()
    {
        var (download, file) = Downloaded("converting.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);

        // a conversion that never finishes, so it stays queued or converting while the writer looks
        var tool = new Mock<IConversionTool>();
        tool.Setup(t => t.ProbeAsync(It.IsAny<string>(), default)).Returns(new TaskCompletionSource<string>().Task);
        var conversions = new ConversionService(Monitor(), DownloadService(), new FileService(Monitor()), tool.Object);
        Assert.Single(conversions.Enqueue([download.Id]).Queued);

        var result = await Writer(conversions: conversions).WriteAsync(download.Id);

        Assert.Equal((BpmWriteState.Later, "it is being converted"), (result.State, result.Reason));
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Nothing_is_written_while_the_player_has_been_serving_the_file()
    {
        var (download, file) = Downloaded("playing.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);
        var player = new PlayerService(Monitor(), new PcmChecksumTool());
        player.Serving(new FileInfo(file));

        var result = await Writer(player: player).WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Later, result.State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.True(player.InUse(file));
        Assert.Equal(TimeSpan.FromMinutes(30), PlayerService.InUseFor);
    }

    [Fact]
    public async Task Nothing_is_written_while_another_reader_holds_the_file_open()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // an upload's stream and the player's are opened shared; the write opens exclusive, so it waits for them
        var (download, file) = Downloaded("open.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);

        BpmWriteResult result;

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            result = await Writer().WriteAsync(download.Id);
        }

        Assert.Equal(BpmWriteState.Later, result.State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.Empty(Directory.GetFiles(Work));
    }

    [Fact]
    public async Task A_write_that_fails_part_way_leaves_the_file_as_it_was_and_says_why()
    {
        var (download, file) = Downloaded("failing.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);
        var link = HardLink(file);
        var writer = Writer();

        // the disk fills after a few bytes of the tagged copy are over the file
        writer.WrapWrite = stream => new FailingStream(stream, after: 6);

        var result = await writer.WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Failed, result.State);
        Assert.Contains("the file is as it was", result.Reason);
        Assert.Equal(bytes, File.ReadAllBytes(file));

        if (link is not null)
        {
            Assert.Equal(bytes, File.ReadAllBytes(link));
        }

        Assert.Empty(Directory.GetFiles(Work));
        using var context = new TransfersDbContext(dbOptions);
        Assert.Empty(context.BpmTagWrites);
    }

    [Fact]
    public async Task A_file_that_cannot_be_written_is_left_as_it_was()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var (download, file) = Downloaded("readonly.wav");
        Analysed(download, file, 128);
        var bytes = File.ReadAllBytes(file);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        var result = await Writer().WriteAsync(download.Id);

        Assert.Equal(BpmWriteState.Failed, result.State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.Empty(Directory.GetFiles(Work));
    }

    [Fact]
    public async Task A_tag_another_tool_writes_later_is_never_touched()
    {
        var (download, file) = Downloaded("retagged.wav");
        Analysed(download, file, 127.98);
        var writer = Writer();
        Assert.Equal(BpmWriteState.Written, (await writer.WriteAsync(download.Id)).State);

        // a tag store writes its own BPM over ours, and the marker no longer agrees: the tag is the store's now
        AudioFiles.SetId3Bpm(file, "64");
        var bytes = File.ReadAllBytes(file);
        Assert.True(BpmTags.TryRead(file, out var tag));
        Assert.False(tag.Measured);
        Assert.Equal("tag", FileBpm.Shown(tag, 127.98));

        Assert.Equal(BpmWriteState.Skipped, (await writer.WriteAsync(download.Id)).State);
        Assert.Equal(bytes, File.ReadAllBytes(file));

        // and a person who strips every tag from it gets no BPM back either
        Edit(file, f => f.RemoveTags(TagLib.TagTypes.AllTags));
        bytes = File.ReadAllBytes(file);

        Assert.Equal(BpmWriteState.Skipped, (await Writer().WriteAsync(download.Id)).State);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task A_write_starts_no_analysis_again_and_moves_the_players_cache_with_the_file()
    {
        var (download, file) = Downloaded("cached.wav");
        var checksum = Analysed(download, file, 127.98);
        var tool = new PcmChecksumTool();
        var player = new PlayerService(Monitor(), tool);
        var before = PlayerService.Identity(new FileInfo(file));
        Directory.CreateDirectory(Cache);
        File.WriteAllText(Path.Combine(Cache, $"{before}.peaks.json"), "{\"Duration\":1,\"Peaks\":[0.5]}");
        var store = Store();

        Assert.Equal(BpmWriteState.Written, (await Writer(player: player, tool: tool).WriteAsync(download.Id)).State);

        // the analysis is kept by download and named by a checksum of the audio alone: the write changes neither, so
        // the list and the player still find it, and an analysis made again would be the same one
        Assert.True(store.TryGet(download.Id, out var document));
        Assert.Equal($"{checksum}-cratedig-v1+t1", document.GetProperty("id").GetString());
        Assert.Equal(checksum, await tool.HashAudioAsync(file));
        Assert.Equal(127.98, store.TempoOf([download.Id])[download.Id].Bpm, 6);

        // the waveform follows the file to its new identity rather than being made again, and nothing is left behind
        var after = PlayerService.Identity(new FileInfo(file));
        Assert.NotEqual(before, after);
        Assert.True(File.Exists(Path.Combine(Cache, $"{after}.peaks.json")));
        Assert.False(File.Exists(Path.Combine(Cache, $"{before}.peaks.json")));
    }

    [Fact]
    public async Task An_offered_download_is_written_in_the_background_and_one_offered_with_the_option_off_is_not()
    {
        var (on, first) = Downloaded("offered.wav");
        var (off, second) = Downloaded("ignored.wav");
        Analysed(on, first, 128);
        Analysed(off, second, 128);

        Writer(writeBpm: false).Offer(off.Id);
        Writer().Offer(on.Id);

        for (var i = 0; i < 200 && !(BpmTags.TryRead(first, out var read) && read.Bpm == 128); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(BpmTags.TryRead(first, out var written));
        Assert.Equal(128, written.Bpm);
        Assert.True(BpmTags.TryRead(second, out var none));
        Assert.False(none.Present);
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".ogg")]
    [InlineData(".opus")]
    [InlineData(".m4a")]
    [InlineData(".wav")]
    [InlineData(".aiff")]
    public async Task Each_format_is_written_in_place_with_its_audio_unchanged_by_ffmpegs_own_checksum(string extension)
    {
        if (!AudioFiles.Has("ffmpeg"))
        {
            return;
        }

        var file = AudioFiles.Encode(Downloads, "tone" + extension);
        var download = Download(file);
        var tool = new MediaTool(Monitor());
        var checksum = await tool.HashAudioAsync(file);
        Analysed(download, file, 127.98, checksum: checksum);
        var inode = AudioFiles.Inode(file);
        var link = HardLink(file);

        var result = await Writer(tool: tool).WriteAsync(download.Id);

        Assert.True(result.State == BpmWriteState.Written, result.Reason);
        Assert.True(BpmTags.TryRead(file, out var tag));
        Assert.Equal(new FileBpm(128, true, 127.98), tag);
        Assert.Equal(checksum, await tool.HashAudioAsync(file));
        Assert.Equal(inode, AudioFiles.Inode(file));

        if (link is not null)
        {
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(link));
        }

        // and it still decodes to the length it had
        Assert.InRange((await tool.ProbeDurationAsync(file)).Value, 1.9, 2.2);
    }

    [Fact]
    public void A_write_a_crash_interrupted_is_put_back_at_the_next_start()
    {
        var (_, file) = Downloaded("interrupted.wav");
        var bytes = File.ReadAllBytes(file);
        Directory.CreateDirectory(Work);
        var original = Path.Combine(Work, "abc.original.wav");
        File.WriteAllBytes(original, bytes);
        Note("abc", file, original, DateTime.UtcNow);

        // half of a write: some bytes changed, and then nothing more
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Write))
        {
            stream.Position = 100;
            stream.Write(new byte[64]);
        }

        Assert.Equal(1, Writer().Recover());
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.Empty(Directory.GetFiles(Work));
    }

    [Fact]
    public void An_interrupted_write_to_a_file_written_since_by_something_else_is_left_and_its_copy_kept()
    {
        var (_, file) = Downloaded("since.wav");
        Directory.CreateDirectory(Work);
        var original = Path.Combine(Work, "def.original.wav");
        File.WriteAllBytes(original, File.ReadAllBytes(file));
        Note("def", file, original, DateTime.UtcNow.AddHours(-2));

        AudioFiles.SetId3Bpm(file, "99");
        var bytes = File.ReadAllBytes(file);

        Assert.Equal(0, Writer().Recover());
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.True(File.Exists(original));
    }

    [Fact]
    public void The_migration_makes_the_table_on_a_database_from_before_it()
    {
        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Database.ExecuteSqlRaw("DROP TABLE BpmTagWrites");
        }

        var migration = new Z2026_12_04_BpmTagWritesMigration(
            new ConnectionStringDictionary(new Dictionary<Database, ConnectionString> { [Database.Transfers] = connectionString }));

        Assert.True(migration.NeedsToBeApplied());
        migration.Apply();
        Assert.False(migration.NeedsToBeApplied());

        using var after = new TransfersDbContext(dbOptions);
        after.BpmTagWrites.Add(new BpmTagWrite { TransferId = Guid.NewGuid(), Filename = "x.wav", Bpm = 128, Measured = 127.98, WrittenAt = DateTime.UtcNow });
        after.SaveChanges();
        Assert.Single(after.BpmTagWrites);
    }

    private static void Edit(string path, Action<TagLib.File> change)
    {
        using var file = TagLib.File.Create(path);
        change(file);
        file.Save();
    }

    private static string HardLink(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        var link = Path.Combine(Path.GetDirectoryName(file), "link-" + Path.GetFileName(file));
        AudioFiles.Run("ln", file, link);
        return link;
    }

    private void Note(string name, string file, string original, DateTime at)
    {
        var info = new FileInfo(file);
        var json = JsonSerializer.Serialize(new
        {
            File = file,
            Original = original,
            Tagged = Path.Combine(Work, $"{name}.tagged.wav"),
            Length = info.Length,
            Time = info.LastWriteTimeUtc,
            At = at,
        });

        File.WriteAllText(Path.Combine(Work, $"{name}.json"), json);
    }

    private (Transfer Download, string File) Downloaded(string name)
    {
        var file = AudioFiles.Make(Downloads, name);
        return (Download(file), file);
    }

    private Transfer Download(string file)
    {
        var download = new Transfer
        {
            Id = Guid.NewGuid(),
            Direction = TransferDirection.Download,
            Username = "somebody",
            Filename = "remote\\" + Path.GetFileName(file),
            LocalFilename = file,
            State = TransferStates.Completed | TransferStates.Succeeded,
            RequestedAt = DateTime.UtcNow,
        };

        // in the database too: the analysis store keeps analyses only for downloads still listed there
        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Transfers.Add(download);
            context.SaveChanges();
        }

        downloads.Add(download);
        return download;
    }

    // stores an analysis of the file as the built-in analyser with its tempo helper would, and returns its checksum
    private string Analysed(Transfer download, string file, double bpm, bool constant = true, double[] segments = null, string version = "cratedig-v1+t1", string checksum = null)
    {
        checksum ??= AudioFiles.PcmChecksum(file);

        var document = new Dictionary<string, object>
        {
            ["contract"] = 1,
            ["id"] = $"{checksum}-{version}",
            ["provider"] = new { name = "cratedig", version },
            ["verdict"] = new { level = "ok", headline = "Fine" },
            ["tempo"] = new
            {
                bpm,
                constant,
                confidence = 0.97,
                segments = (segments ?? [bpm]).Select((s, i) => new { from = i * 30.0, to = (i + 1) * 30.0, bpm = s }).ToArray(),
            },
        };

        using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(document));
        Store().Save(download.Id, parsed.RootElement.Clone());

        return checksum;
    }

    private AnalysisStore Store()
    {
        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(dbOptions));

        return new AnalysisStore(factory.Object);
    }

    private TestOptionsMonitor<slskd.Options> Monitor(bool writeBpm = true) => new(new slskd.Options
    {
        Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Path.Combine(Root, "incomplete") },
        Player = new slskd.Options.PlayerOptions
        {
            Cache = new slskd.Options.PlayerOptions.PlayerCacheOptions { Directory = Cache },
            Analysis = new slskd.Options.PlayerOptions.PlayerAnalysisOptions
            {
                Source = "builtin",
                Builtin = new slskd.Options.PlayerOptions.PlayerAnalysisBuiltinOptions { WriteBpm = writeBpm },
            },
        },
        Transfers = new slskd.Options.TransfersOptions { Conversion = new slskd.Options.TransfersOptions.ConversionOptions { Enabled = true } },
    });

    private IDownloadService DownloadService()
    {
        var service = new Mock<IDownloadService>();
        service
            .Setup(d => d.Find(It.IsAny<Expression<Func<Transfer, bool>>>()))
            .Returns((Expression<Func<Transfer, bool>> e) => downloads.FirstOrDefault(e.Compile()));

        return service.Object;
    }

    private BpmTagWriter Writer(bool writeBpm = true, IMediaTool tool = null, PlayerService player = null, ConversionService conversions = null, IUploadService uploads = null)
    {
        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(dbOptions));
        var monitor = Monitor(writeBpm);

        return new BpmTagWriter(
            monitor,
            factory.Object,
            Store(),
            DownloadService(),
            new FileService(monitor),
            tool ?? new PcmChecksumTool(),
            new DownloadFileBpm(),
            player,
            conversions,
            uploads,
            Work);
    }

    /// <summary>
    ///     A stream that writes the first few bytes it is given and then fails, as a full disk would part way through.
    /// </summary>
    private sealed class FailingStream : Stream
    {
        public FailingStream(Stream inner, int after)
        {
            Inner = inner;
            Left = after;
        }

        public override bool CanRead => Inner.CanRead;
        public override bool CanSeek => Inner.CanSeek;
        public override bool CanWrite => true;
        public override long Length => Inner.Length;
        public override long Position { get => Inner.Position; set => Inner.Position = value; }

        private Stream Inner { get; }
        private int Left { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            var take = Math.Min(Left, count);
            Inner.Write(buffer, offset, take);
            Inner.Flush();
            Left -= take;

            if (take < count)
            {
                throw new IOException("No space left on device (a test)");
            }
        }

        public override void Flush() => Inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => Inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => Inner.Seek(offset, origin);
        public override void SetLength(long value) => Inner.SetLength(value);
    }
}

