namespace slskd.Tests.Unit.Player;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using slskd.Migrations;
using slskd.Player;
using slskd.Player.Builtin;
using slskd.Transfers;
using Xunit;

/// <summary>
///     The analyses kept for good, by download: what lets the downloads list carry each row's verdict, and a restart
///     lose none of them.
/// </summary>
public sealed class AnalysisStoreTests : IDisposable
{
    private readonly string connectionString = $"Data Source=analyses_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection anchor;
    private readonly DbContextOptions<TransfersDbContext> dbOptions;

    public AnalysisStoreTests()
    {
        anchor = new SqliteConnection(connectionString);
        anchor.Open();

        dbOptions = new DbContextOptionsBuilder<TransfersDbContext>().UseSqlite(connectionString).Options;

        using var context = new TransfersDbContext(dbOptions);
        context.Database.EnsureCreated();
    }

    public void Dispose() => anchor.Dispose();

    [Fact]
    public void A_saved_analysis_is_there_after_a_restart()
    {
        var download = Download();
        Store().Save(download, Document("abc-v5", "analysis-v5", "warn", "Clipped"));

        // a new instance reads it from the database, as slskd does after a restart
        var store = Store();

        Assert.True(store.TryGet(download, out var document));
        Assert.Equal("Clipped", document.GetProperty("verdict").GetProperty("headline").GetString());
        Assert.Equal(new AnalysisVerdict("warn", "Clipped"), store.VerdictsOf([download])[download]);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void A_list_reads_the_database_so_it_sees_what_was_saved_after_it_was_first_asked()
    {
        // nothing is held in memory: an analysis saved by one instance is in the next list another serves
        var download = Download();
        var reader = Store();
        Assert.Empty(reader.VerdictsOf([download]));

        Store().Save(download, Document("abc-v5", "analysis-v5", "bad", "Upsampled"));

        Assert.Equal(new AnalysisVerdict("bad", "Upsampled"), reader.VerdictsOf([download])[download]);
        Assert.Equal(1, reader.Count);
    }

    [Fact]
    public void Only_the_downloads_with_one_have_a_verdict()
    {
        var analysed = Download();
        var store = Store();
        store.Save(analysed, Document("abc-v5", "analysis-v5"));

        var verdicts = store.VerdictsOf([analysed, Guid.NewGuid()]);

        Assert.Equal([analysed], verdicts.Keys);
        Assert.False(store.TryGet(Guid.NewGuid(), out _));
    }

    [Fact]
    public void Two_downloads_of_the_same_audio_share_one_analysis()
    {
        var store = Store();
        store.Save(Download(), Document("same-audio-v5", "analysis-v5"));
        store.Save(Download(), Document("same-audio-v5", "analysis-v5"));

        using var context = new TransfersDbContext(dbOptions);
        Assert.Single(context.Analyses);
        Assert.Equal(2, context.DownloadAnalyses.Count());
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void A_provider_that_gives_no_id_gets_one_made_per_download()
    {
        var download = Download();
        Store().Save(download, Document(id: null, "analysis-v5"));

        using var context = new TransfersDbContext(dbOptions);
        Assert.Equal($"{download}-analysis-v5", Assert.Single(context.Analyses).Id);
    }

    [Fact]
    public void A_new_version_of_the_analyser_drops_what_the_old_one_made()
    {
        // the rules changed -- what counts as a gap, or as clipping -- and the provider says so with its version
        var old = Download();
        var fresh = Download();
        Store().Save(old, Document("abc-v5", "analysis-v5"));

        var store = Store();
        store.Save(fresh, Document("def-v6", "analysis-v6"));

        Assert.False(store.TryGet(old, out _));
        Assert.True(store.TryGet(fresh, out _));
        Assert.Equal([fresh], store.VerdictsOf([old, fresh]).Keys);

        using var context = new TransfersDbContext(dbOptions);
        Assert.Equal(["def-v6"], context.Analyses.Select(a => a.Id));
    }

    [Fact]
    public void Clearing_deletes_everything_saved()
    {
        var download = Download();
        var store = Store();
        store.Save(download, Document("abc-v5", "analysis-v5"));
        store.Save(Download(), Document("def-v5", "analysis-v5"));

        Assert.Equal(2, store.Clear());

        Assert.Equal(0, store.Count);
        Assert.False(store.TryGet(download, out _));
        Assert.Equal(0, Store().Count);
    }

    [Fact]
    public void Reanalysing_a_download_points_it_at_the_new_analysis()
    {
        var download = Download();
        var store = Store();
        store.Save(download, Document("abc-v5", "analysis-v5", "ok", "Fine"));
        store.Save(download, Document("xyz-v5", "analysis-v5", "bad", "Upsampled"));

        Assert.Equal("bad", store.VerdictsOf([download])[download].Level);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void The_migration_makes_the_tables_on_a_database_from_before_them()
    {
        using (var context = new TransfersDbContext(dbOptions))
        {
            context.Database.ExecuteSqlRaw("DROP TABLE DownloadAnalyses");
            context.Database.ExecuteSqlRaw("DROP TABLE Analyses");
        }

        var migration = new Z2026_10_30_AnalysisCacheMigration(
            new ConnectionStringDictionary(new Dictionary<Database, ConnectionString> { [Database.Transfers] = connectionString }));

        Assert.True(migration.NeedsToBeApplied());
        migration.Apply();
        Assert.False(migration.NeedsToBeApplied());

        var download = Download();
        Store().Save(download, Document("abc-v5", "analysis-v5"));
        Assert.True(Store().TryGet(download, out _));
    }

    [Fact]
    public void With_the_builtin_analyser_on_whatever_another_version_made_is_dropped_on_first_use()
    {
        // slskd knows its own analyser's version, so a bump of it -- or a switch from a provider -- clears at once,
        // rather than when the first new answer happens to arrive
        var provider = Download();
        var older = Download();
        var previous = Download();
        var current = Download();
        var store = Store();
        store.Save(provider, Document("abc-v6", "analysis-v6"));
        store.Save(older, Document("abc-slskd-v0", "slskd-v0"));
        store.Save(previous, Document("abc-cratedig-v1", "cratedig-v1"));
        store.Save(current, Document("def-cratedig-v2", "cratedig-v2"));

        var builtin = Store(source: "builtin");

        Assert.Equal([current], builtin.VerdictsOf([provider, older, previous, current]).Keys);
        Assert.False(builtin.TryGet(provider, out _));
    }

    [Fact]
    public void With_a_tempo_helper_answers_without_a_tempo_are_dropped_on_first_use()
    {
        // the label carries the tempo's part, so the analyses made before the helper was there, under slskd's old name
        // or without a tempo, are made again with one
        var old = Download();
        var quality = Download();
        var tempo = Download();
        var store = Store();
        store.Save(old, Document("abc-slskd-v1", "slskd-v1"));
        store.Save(quality, Document("abc-cratedig-v2", "cratedig-v2"));
        store.Save(tempo, Document("def-cratedig-v2+t1", "cratedig-v2+t1"));

        var builtin = Store(source: "builtin", tempo: new FakeTempoTool([]) { IsAvailable = true });

        Assert.Equal([tempo], builtin.VerdictsOf([old, quality, tempo]).Keys);
    }

    [Fact]
    public void A_label_that_changes_while_running_drops_the_other_labels_answers_on_next_use()
    {
        var helper = new FakeTempoTool([]) { IsAvailable = true };
        var store = Store(source: "builtin", tempo: helper);
        var first = Download();
        store.Save(first, Document("abc-cratedig-v2+t1", "cratedig-v2+t1"));
        Assert.Equal(1, store.Count);

        // the helper is gone after a setting change: what it labelled is no longer the analyser's answer
        helper.IsAvailable = false;
        Assert.Equal(0, store.Count);

        var second = Download();
        store.Save(second, Document("def-cratedig-v2", "cratedig-v2"));

        helper.IsAvailable = true;
        Assert.Empty(store.VerdictsOf([first, second]));
    }

    [Fact]
    public void With_a_provider_nothing_is_dropped_until_it_answers_under_another_version()
    {
        var download = Download();
        Store().Save(download, Document("abc-v6", "analysis-v6"));

        Assert.Equal(1, Store(source: "provider").Count);
    }

    [Fact]
    public void A_removed_download_loses_its_analysis_and_one_still_listed_keeps_a_shared_one()
    {
        var kept = Download();
        var removed = Download();
        var alone = Download();
        var store = Store();
        store.Save(kept, Document("shared-v5", "analysis-v5"));
        store.Save(removed, Document("shared-v5", "analysis-v5"));
        store.Save(alone, Document("only-v5", "analysis-v5"));

        Remove(removed, alone);

        Assert.Equal(2, store.Sweep());

        Assert.Equal([kept], store.VerdictsOf([kept, removed, alone]).Keys);
        using var context = new TransfersDbContext(dbOptions);
        Assert.Equal(["shared-v5"], context.Analyses.Select(a => a.Id));
    }

    [Fact]
    public void What_was_removed_while_slskd_was_down_is_dropped_on_first_use()
    {
        var removed = Download();
        Store().Save(removed, Document("abc-v5", "analysis-v5"));
        Remove(removed);

        Assert.Equal(0, Store().Count);
    }

    [Fact]
    public void A_listing_gets_the_tempo_of_each_download_that_has_one()
    {
        var steady = Download();
        var changing = Download();
        var store = Store();
        store.Save(steady, Document("abc-v5", "analysis-v5", tempo: new { bpm = 128.0, constant = true, segments = new[] { new { from = 0.0, to = 30.0, bpm = 128.0 } } }));
        store.Save(changing, Document("def-v5", "analysis-v5", tempo: new { bpm = 126.5, constant = false, segments = new[] { new { from = 0.0, to = 10.0, bpm = 126.5 }, new { from = 10.0, to = 30.0, bpm = 140.0 } } }));

        var tempos = store.TempoOf([steady, changing]);

        Assert.Equal(new AnalysisTempo(128.0), tempos[steady]);
        Assert.Equal(new AnalysisTempo(126.5, 126.5, 140.0), tempos[changing]);
    }

    [Fact]
    public void A_tempo_is_sent_with_its_segment_range_only_where_it_says_it_changes()
    {
        var flagged = Download();
        var single = Download();
        var store = Store();

        // the helper flags a drift of a thousandth: the range is sent as it is, and the page judges it
        store.Save(flagged, Document("abc-v5", "analysis-v5", tempo: new { bpm = 128.0, constant = false, segments = new[] { new { from = 0.0, to = 10.0, bpm = 128.0 }, new { from = 10.0, to = 20.0, bpm = 128.001 } } }));
        store.Save(single, Document("def-v5", "analysis-v5", tempo: new { bpm = 128.0, constant = false, segments = new[] { new { from = 0.0, to = 10.0, bpm = 128.0 } } }));

        var tempos = store.TempoOf([flagged, single]);

        Assert.Equal(new AnalysisTempo(128.0, 128.0, 128.001), tempos[flagged]);
        Assert.Equal(new AnalysisTempo(128.0), tempos[single]);
    }

    [Fact]
    public void A_download_with_no_analysis_or_no_tempo_has_none()
    {
        var withoutTempo = Download();
        var broken = Download();
        var zero = Download();
        var store = Store();
        store.Save(withoutTempo, Document("abc-v5", "analysis-v5"));
        store.Save(broken, Document("def-v5", "analysis-v5", tempo: new { bpm = "fast" }));
        store.Save(zero, Document("ghi-v5", "analysis-v5", tempo: new { bpm = 0.0, constant = true }));

        Assert.Empty(store.TempoOf([withoutTempo, broken, zero, Guid.NewGuid()]));
        Assert.Empty(store.TempoOf([]));
    }

    [Fact]
    public void Two_downloads_of_the_same_audio_share_one_tempo_and_a_new_answer_is_seen()
    {
        var first = Download();
        var second = Download();
        var store = Store();
        store.Save(first, Document("same-v5", "analysis-v5", tempo: new { bpm = 100.0, constant = true }));
        store.Save(second, Document("same-v5", "analysis-v5", tempo: new { bpm = 100.0, constant = true }));
        Assert.Equal(2, store.TempoOf([first, second]).Count);

        // re-analysed under a new id: the next listing reads the new document, not what it remembered
        store.Save(first, Document("new-v5", "analysis-v5", tempo: new { bpm = 90.0, constant = true }));

        var tempos = store.TempoOf([first, second]);
        Assert.Equal(90.0, tempos[first].Bpm);
        Assert.Equal(100.0, tempos[second].Bpm);
    }

    [Fact]
    public void Listing_tempos_never_runs_the_helper()
    {
        var calls = new List<string>();
        var helper = new FakeTempoTool(calls) { IsAvailable = true, Tempo = new Tempo(140.0, true, 0.9, []) };
        var download = Download();
        var store = Store(source: "builtin", tempo: helper);
        store.Save(download, Document("abc-cratedig-v2+t1", "cratedig-v2+t1", tempo: new { bpm = 128.0, constant = true }));

        // an analysed download, one never analysed, and a repeat: only what is stored is read
        Assert.Equal(128.0, store.TempoOf([download, Download()])[download].Bpm);
        Assert.Single(store.TempoOf([download]));
        Assert.Empty(calls);
    }

    [Fact]
    public void A_removed_download_has_no_tempo_after_the_sweep()
    {
        var removed = Download();
        var store = Store();
        store.Save(removed, Document("abc-v5", "analysis-v5", tempo: new { bpm = 128.0, constant = true }));
        Assert.Single(store.TempoOf([removed]));

        Remove(removed);
        store.Sweep();

        Assert.Empty(store.TempoOf([removed]));
    }

    private Guid Download()
    {
        using var context = new TransfersDbContext(dbOptions);
        var transfer = new Transfer
        {
            Id = Guid.NewGuid(),
            Direction = Soulseek.TransferDirection.Download,
            Username = "someone",
            Filename = "@@x\\Artist\\01 Track.flac",
            State = Soulseek.TransferStates.Completed | Soulseek.TransferStates.Succeeded,
            RequestedAt = DateTime.UtcNow,
        };
        context.Transfers.Add(transfer);
        context.SaveChanges();
        return transfer.Id;
    }

    private void Remove(params Guid[] downloads)
    {
        using var context = new TransfersDbContext(dbOptions);
        context.Transfers.Where(t => downloads.Contains(t.Id)).ExecuteUpdate(t => t.SetProperty(x => x.Removed, true));
    }

    private static JsonElement Document(string id, string version, string level = "ok", string headline = "Fine", object tempo = null)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["contract"] = 1,
            ["id"] = id,
            ["provider"] = new { name = "t", version },
            ["verdict"] = new { level, headline },
        });

        if (tempo is not null)
        {
            json = json[..^1] +",\"tempo\":" + JsonSerializer.Serialize(tempo) + "}";
        }

        if (id is null)
        {
            json = json.Replace("\"id\":null,", string.Empty);
        }

        using var parsed = JsonDocument.Parse(json);
        return parsed.RootElement.Clone();
    }

    private AnalysisStore Store(string source = null, ITempoTool tempo = null)
    {
        var factory = new Mock<IDbContextFactory<TransfersDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(() => new TransfersDbContext(dbOptions));

        var options = source is null
            ? null
            : new TestOptionsMonitor<slskd.Options>(new slskd.Options
            {
                Player = new slskd.Options.PlayerOptions
                {
                    Analysis = new slskd.Options.PlayerOptions.PlayerAnalysisOptions { Source = source },
                },
            });

        return new AnalysisStore(factory.Object, options, tempo is null ? null : new BuiltinAnalyser(new FakeMediaTool(), tempo));
    }
}
