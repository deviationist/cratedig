namespace slskd.Tests.Unit.Player;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using slskd.Player;
using slskd.Player.Builtin;
using Xunit;

/// <summary>
///     The tempo helper as the server runs it (docs/tempo-helper.md): the reading of its line, the version check, the
///     invocation, the timeout and the kill, against a fake helper this test writes. The tests that need the real
///     <c>rbx-analyze</c> run only where <c>CRATEDIG_TEST_TEMPO_TOOL</c> names one, as the ffmpeg tests run only where
///     there is an ffmpeg; they feed it click tracks generated here, at a known tempo.
/// </summary>
public sealed class TempoToolTests : IDisposable
{
    private const string GoodVersion = "rbx-analyze 0.4.2 (rbx-sdk 0.4.2, upstream v1.11.0)";

    public TempoToolTests()
    {
        Temp = Path.Combine(Path.GetTempPath(), $"cratedig.tempo.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Temp);
    }

    private string Temp { get; }

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    [Fact]
    public void A_valid_line_is_mapped_with_the_contracts_rounding()
    {
        var reading = TempoTool.Parse(Line(Bpm(confidence: "0.966", segments: """[{ "from_ms": 0.4, "to_ms": 30000.6, "bpm": 127.996, "first_beat_ms": 12.5 }]""")), 0);

        Assert.Equal(TempoOutcome.Measured, reading.Outcome);
        Assert.Equal(128.0, reading.Tempo.Bpm);
        Assert.True(reading.Tempo.Constant);
        Assert.Equal(0.97, reading.Tempo.Confidence);
        Assert.Equal(new TempoSegment(0.0, 30.001, 128.0), Assert.Single(reading.Tempo.Segments));
    }

    [Fact]
    public void The_bpm_is_rekordboxs_hundredths_not_the_float()
    {
        // bpm_x100 is authoritative; the float beside it may differ by rounding
        var reading = TempoTool.Parse(Line(Bpm(bpm: "171.996", x100: "17200")), 0);

        Assert.Equal(172.0, reading.Tempo.Bpm);
    }

    [Fact]
    public void A_tempo_that_changes_keeps_its_segments_in_order()
    {
        var reading = TempoTool.Parse(Line(Bpm(constant: "false", segments: """[{ "from_ms": 0, "to_ms": 30000, "bpm": 120 }, { "from_ms": 30000, "to_ms": 60000, "bpm": 126.004 }]""")), 0);

        Assert.Equal(TempoOutcome.Measured, reading.Outcome);
        Assert.False(reading.Tempo.Constant);
        Assert.Equal([new TempoSegment(0, 30, 120), new TempoSegment(30, 60, 126)], reading.Tempo.Segments);
    }

    [Fact]
    public void No_beat_found_is_no_tempo()
    {
        var reading = TempoTool.Parse(Line("""{ "status": "not_found", "reason": "no beat found" }"""), 0);

        Assert.Equal(TempoOutcome.NotFound, reading.Outcome);
        Assert.Null(reading.Tempo);
    }

    [Fact]
    public void A_file_it_cannot_decode_is_no_tempo_with_the_error_kind()
    {
        var reading = TempoTool.Parse("""{ "schema_version": 1, "status": "failed", "path": "/x/a.mp3", "error": { "kind": "unsupported", "message": "no codec" } }""", 1);

        Assert.Equal(TempoOutcome.Undecodable, reading.Outcome);
        Assert.Equal("unsupported", reading.Detail);
        Assert.Null(reading.Tempo);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(137)]
    [InlineData(-1)]
    public void Any_other_exit_is_no_tempo_whatever_it_printed(int exitCode)
    {
        var reading = TempoTool.Parse(Line(Bpm()), exitCode);

        Assert.Equal(TempoOutcome.Rejected, reading.Outcome);
        Assert.Null(reading.Tempo);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData("\"1\"")]
    [InlineData("1.5")]
    public void A_schema_version_it_does_not_know_is_no_tempo_not_a_guess(string schema)
    {
        var line = Line(Bpm()).Replace("\"schema_version\": 1", $"\"schema_version\": {schema}");
        var reading = TempoTool.Parse(line, 0);

        Assert.Equal(TempoOutcome.UnknownSchema, reading.Outcome);
        Assert.Null(reading.Tempo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    public void Output_that_is_not_one_json_object_is_no_tempo(string stdout)
    {
        Assert.Null(TempoTool.Parse(stdout, 0).Tempo);
    }

    [Fact]
    public void Two_lines_are_no_tempo()
    {
        Assert.Null(TempoTool.Parse(Line(Bpm()) + "\n" + Line(Bpm()), 0).Tempo);
    }

    [Theory]
    [InlineData("\"bpm_x100\": 12800,", "")]
    [InlineData("\"bpm_x100\": 12800,", "\"bpm_x100\": 0,")]
    [InlineData("\"bpm_x100\": 12800,", "\"bpm_x100\": 128.5,")]
    [InlineData("\"confidence\": 0.97,", "")]
    [InlineData("\"confidence\": 0.97,", "\"confidence\": 1.5,")]
    [InlineData("\"confidence\": 0.97,", "\"confidence\": -0.01,")]
    [InlineData("\"constant_tempo\": true,", "")]
    [InlineData("\"constant_tempo\": true,", "\"constant_tempo\": false,")]
    [InlineData("\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 128 }]", "\"segments\": []")]
    [InlineData("\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 128 }]", "\"segments\": [{ \"from_ms\": 31000, \"to_ms\": 30000, \"bpm\": 128 }]")]
    [InlineData("\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 128 }]", "\"segments\": [{ \"from_ms\": -5, \"to_ms\": 30000, \"bpm\": 128 }]")]
    [InlineData("\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 128 }]", "\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 0 }]")]
    [InlineData("\"segments\": [{ \"from_ms\": 0, \"to_ms\": 30000, \"bpm\": 128 }]", "\"segments\": [{ \"from_ms\": 0, \"bpm\": 128 }]")]
    public void A_missing_or_out_of_range_field_is_no_tempo(string field, string replacement)
    {
        var line = Line(Bpm());
        Assert.Contains(field, line);

        var reading = TempoTool.Parse(line.Replace(field, replacement), 0);

        Assert.Equal(TempoOutcome.Rejected, reading.Outcome);
        Assert.Null(reading.Tempo);
    }

    [Fact]
    public void Segments_out_of_order_are_no_tempo()
    {
        var line = Line(Bpm(constant: "false", segments: """[{ "from_ms": 30000, "to_ms": 60000, "bpm": 126 }, { "from_ms": 0, "to_ms": 30000, "bpm": 120 }]"""));

        Assert.Null(TempoTool.Parse(line, 0).Tempo);
    }

    [Fact]
    public void Exit_0_with_a_failed_line_or_without_the_bpm_step_is_no_tempo()
    {
        Assert.Null(TempoTool.Parse("""{ "schema_version": 1, "status": "failed", "error": { "kind": "internal" } }""", 0).Tempo);
        Assert.Null(TempoTool.Parse("""{ "schema_version": 1, "status": "analyzed", "path": "/x/a.mp3" }""", 0).Tempo);
        Assert.Null(TempoTool.Parse(Line("""{ "status": "failed", "message": "panicked" }"""), 0).Tempo);
    }

    [Fact]
    public void A_path_that_differs_from_the_argument_keeps_its_tempo()
    {
        // the echoed path is lossy UTF-8; a file name that is not valid UTF-8 comes back changed
        var line = Line(Bpm()).Replace("/music/a track.flac", "/music/a � track.flac");

        Assert.Equal(128.0, TempoTool.Parse(line, 0).Tempo.Bpm);
    }

    [Fact]
    public void Unknown_fields_are_ignored()
    {
        var line = Line(Bpm()).Replace("\"status\": \"analyzed\",", "\"status\": \"analyzed\", \"key\": { \"status\": \"ok\", \"name\": \"Am\" }, \"novel\": [1],");

        Assert.Equal(128.0, TempoTool.Parse(line, 0).Tempo.Bpm);
    }

    [Fact]
    public async Task With_no_helper_set_nothing_is_measured_or_run()
    {
        var tool = new TempoTool(Options(helper: string.Empty));

        Assert.False(tool.Available);
        Assert.Null(await tool.MeasureAsync(Path.Combine(Temp, "a.flac")));
        Assert.Equal("cratedig-v2", new BuiltinAnalyser(new FakeMediaTool(), tool).Version);
    }

    [Fact]
    public void The_server_makes_it_and_the_analyser_with_it_as_Program_registers_them()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOptionsMonitor<slskd.Options>>(Options(helper: string.Empty));
        services.AddSingleton<IMediaTool, MediaTool>();
        services.AddSingleton<ITempoTool, TempoTool>();
        services.AddSingleton<BuiltinAnalyser>();

        using var provider = services.BuildServiceProvider();
        var analyser = provider.GetRequiredService<BuiltinAnalyser>();

        Assert.Equal("cratedig-v2", analyser.Version);
    }

    [Fact]
    public void A_helper_set_while_another_source_answers_is_not_used()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake("exit 0"), source: "off"));

        Assert.False(tool.Available);
    }

    [Fact]
    public void A_helper_that_answers_its_version_check_is_available_and_labels_the_answers()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake("exit 0")));

        Assert.True(tool.Available);
        Assert.Equal("cratedig-v2+t1", new BuiltinAnalyser(new FakeMediaTool(), tool).Version);
    }

    [Theory]
    [InlineData("echo 'rbx-analyze 0.4.2'")]
    [InlineData("echo 'ffmpeg version 9.1'")]
    [InlineData("printf '%s\\n%s\\n' 'rbx-analyze 0.4.2 (rbx-sdk 0.4.2, upstream v1.11.0)' 'extra'")]
    [InlineData("echo 'rbx-analyze 0.4.2 (rbx-sdk 0.4.2, upstream v1.11.0)'; exit 1")]
    public void A_helper_that_does_not_answer_its_version_check_is_no_helper(string version)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake("exit 0", version)));

        Assert.False(tool.Available);
        Assert.Equal("cratedig-v2", new BuiltinAnalyser(new FakeMediaTool(), tool).Version);
    }

    [Fact]
    public void A_missing_helper_is_no_helper()
    {
        var tool = new TempoTool(Options(helper: Path.Combine(Temp, "no-such-helper")));

        Assert.False(tool.Available);
    }

    [Fact]
    public void A_helper_that_hangs_on_its_version_check_is_no_helper()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var watch = Stopwatch.StartNew();
        var tool = new TempoTool(Options(helper: Fake("exit 0", "exec sleep 30")), checkTimeout: TimeSpan.FromSeconds(1));

        Assert.False(tool.Available);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void A_changed_setting_is_checked_again()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var monitor = Options(helper: string.Empty);
        var tool = new TempoTool(monitor);
        Assert.False(tool.Available);

        monitor.Set(Options(helper: Fake("exit 0")).CurrentValue);
        Assert.True(tool.Available);

        monitor.Set(Options(helper: string.Empty).CurrentValue);
        Assert.False(tool.Available);
    }

    [Fact]
    public async Task The_helper_is_given_exactly_the_invocation_at_the_lowest_priority()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake($"echo '{Line(Bpm())}'")));

        // a name that starts with -, which only the -- keeps a file rather than an option
        var file = Path.Combine(Temp, "-x; rm -rf $HOME 'a'.flac");
        var tempo = await tool.MeasureAsync(file);

        Assert.Equal(128.0, tempo.Bpm);
        Assert.Equal(["--steps", "bpm", "--preset", "rekordbox", "--", file], File.ReadAllLines(Path.Combine(Temp, "args")));

        // nice is used where it exists, at a fixed path; without it the process is lowered once started. nice -n 19
        // lowers it by 19 from where this process runs, as far as the system's lowest (19, or 20 on macOS): 19 where
        // the tests run at 0, but 9 on a CI runner that runs them at -10. Either way, 19 below the server
        var nice = new[] { "/usr/bin/nice", "/bin/nice" }.FirstOrDefault(File.Exists);
        if (nice is not null)
        {
            var own = NicenessOf(Environment.ProcessId);
            var helper = int.Parse(File.ReadAllText(Path.Combine(Temp, "nice")).Trim());
            Assert.True(helper >= Math.Min(own + 19, 19), $"the helper ran at niceness {helper}, from {own}");
        }
    }

    /// <summary>
    ///     The niceness process <paramref name="id"/> runs at, read as the fake helper reads its own (ps).
    /// </summary>
    private static int NicenessOf(int id)
    {
        var info = new ProcessStartInfo("ps") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in new[] { "-o", "nice=", "-p", id.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        var printed = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return int.Parse(printed.Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task A_path_that_is_not_fully_qualified_is_not_measured()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake($"echo '{Line(Bpm())}'")));

        Assert.Null(await tool.MeasureAsync("a.flac"));
        Assert.Null(await tool.MeasureAsync("../a.flac"));
        Assert.False(File.Exists(Path.Combine(Temp, "args")));
    }

    [Theory]
    [InlineData("echo '{\"schema_version\": 1, \"status\": \"failed\", \"error\": {\"kind\": \"unreadable\"}}'; echo 'rbx-analyze: x: bad' >&2; exit 1")]
    [InlineData("echo 'usage' >&2; exit 2")]
    [InlineData("exit 3")]
    [InlineData("kill -9 $$")]
    [InlineData("echo 'not json'")]
    [InlineData("echo '{\"schema_version\": 2, \"status\": \"analyzed\"}'")]
    public async Task A_helper_that_fails_gives_no_tempo_and_no_exception(string measure)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake(measure)));

        Assert.Null(await tool.MeasureAsync(Path.Combine(Temp, "a.flac")));
    }

    [Fact]
    public async Task A_helper_past_its_timeout_gives_no_tempo_and_is_killed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake("exec sleep 30")), timeout: TimeSpan.FromSeconds(1));
        var watch = Stopwatch.StartNew();

        Assert.Null(await tool.MeasureAsync(Path.Combine(Temp, "a.flac")));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
        Assert.True(await GoneAsync(int.Parse(File.ReadAllText(Path.Combine(Temp, "pid")).Trim())));
    }

    [Fact]
    public async Task A_cancelled_measurement_throws_and_the_helper_is_killed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tool = new TempoTool(Options(helper: Fake("exec sleep 30")));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tool.MeasureAsync(Path.Combine(Temp, "a.flac"), cancel.Token));
        Assert.True(await GoneAsync(int.Parse(File.ReadAllText(Path.Combine(Temp, "pid")).Trim())));
    }

    [Fact]
    public async Task The_real_helper_measures_a_click_track_at_its_tempo()
    {
        if (RealHelper() is not { } helper)
        {
            return;
        }

        var tool = new TempoTool(Options(helper: helper));
        Assert.True(tool.Available);

        foreach (var bpm in new[] { 100, 128, 140 })
        {
            var file = Path.Combine(Temp, $"click-{bpm}.wav");
            WriteClickTrack(file, bpm, seconds: 30);

            var tempo = await tool.MeasureAsync(file);

            Assert.NotNull(tempo);
            Assert.InRange(tempo.Bpm, bpm - 0.05, bpm + 0.05);
            Assert.True(tempo.Constant);
            Assert.InRange(tempo.Confidence, 0, 1);
            Assert.Equal(0, Assert.Single(tempo.Segments).From);
        }
    }

    [Fact]
    public async Task The_real_helper_gives_no_tempo_for_a_file_it_cannot_decode_or_for_silence()
    {
        if (RealHelper() is not { } helper)
        {
            return;
        }

        var tool = new TempoTool(Options(helper: helper));

        var text = Path.Combine(Temp, "not-audio.mp3");
        File.WriteAllText(text, "this is not audio\n");
        Assert.Null(await tool.MeasureAsync(text));

        var silence = Path.Combine(Temp, "silence.wav");
        WriteClickTrack(silence, bpm: 0, seconds: 10);
        Assert.Null(await tool.MeasureAsync(silence));
    }

    [Fact]
    public async Task The_real_helpers_answer_under_an_unknown_schema_version_is_no_tempo()
    {
        if (RealHelper() is not { } helper || OperatingSystem.IsWindows())
        {
            return;
        }

        // the real helper's own line, with only its schema_version changed: a later SDK this code does not know
        var wrapper = Fake($"'{helper}' \"$@\" | sed 's/\"schema_version\":1/\"schema_version\":2/'", $"exec '{helper}' --version");
        var file = Path.Combine(Temp, "click-128.wav");
        WriteClickTrack(file, 128, seconds: 30);

        var real = new TempoTool(Options(helper: helper));
        var changed = new TempoTool(Options(helper: wrapper));

        Assert.Equal(128.0, (await real.MeasureAsync(file)).Bpm);
        Assert.True(changed.Available);
        Assert.Null(await changed.MeasureAsync(file));
    }

    [Fact]
    public async Task The_built_in_analyser_puts_the_real_helpers_tempo_in_its_answer()
    {
        if (RealHelper() is not { } helper || !Has("ffmpeg") || !Has("ffprobe"))
        {
            return;
        }

        var options = Options(helper: helper);
        var analyser = new BuiltinAnalyser(new MediaTool(options), new TempoTool(options));
        var file = Path.Combine(Temp, "click-128.wav");
        WriteClickTrack(file, 128, seconds: 30);

        var document = await analyser.AnalyseAsync(new FileInfo(file));

        Assert.Equal("cratedig", document.GetProperty("provider").GetProperty("name").GetString());
        Assert.Equal("cratedig-v2+t1", document.GetProperty("provider").GetProperty("version").GetString());
        Assert.EndsWith("-cratedig-v2+t1", document.GetProperty("id").GetString());
        Assert.InRange(document.GetProperty("tempo").GetProperty("bpm").GetDouble(), 127.95, 128.05);

        // and a file the analyser itself cannot decode fails as before, with no tempo asked for
        var text = Path.Combine(Temp, "not-audio.mp3");
        File.WriteAllText(text, "this is not audio\n");
        await Assert.ThrowsAnyAsync<Exception>(() => analyser.AnalyseAsync(new FileInfo(text)));
    }

    // a bpm step's line as the helper writes it, with the parts a test changes
    private static string Bpm(string bpm = "128.0", string x100 = "12800", string confidence = "0.97", string constant = "true", string segments = """[{ "from_ms": 0, "to_ms": 30000, "bpm": 128 }]""")
        => $$"""{ "status": "ok", "bpm": {{bpm}}, "bpm_x100": {{x100}}, "confidence": {{confidence}}, "constant_tempo": {{constant}}, "first_beat_ms": 12.5, "segments": {{segments}}, "beats": null }""";

    private static string Line(string bpm)
        => $$"""{ "schema_version": 1, "status": "analyzed", "path": "/music/a track.flac", "audio": { "sample_rate": 44100, "source_channels": 2, "duration_ms": 30000, "analyzed_ms": 30000, "truncated": false }, "provenance": { "sdk_version": "0.4.2", "upstream_tag": "v1.11.0", "preset": "rekordbox" }, "bpm": {{bpm}} }""";

    private static TestOptionsMonitor<slskd.Options> Options(string helper, string source = "builtin")
        => new(new slskd.Options
        {
            Player = new slskd.Options.PlayerOptions
            {
                Analysis = new slskd.Options.PlayerOptions.PlayerAnalysisOptions
                {
                    Source = source,
                    Builtin = new slskd.Options.PlayerOptions.PlayerAnalysisBuiltinOptions { TempoTool = helper },
                },
            },
        });

    // the real helper, where the environment names one
    private static string RealHelper()
        => Environment.GetEnvironmentVariable("CRATEDIG_TEST_TEMPO_TOOL") is { Length: > 0 } helper && File.Exists(helper) ? helper : null;

    private static bool Has(string executable)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(executable, "-version") { RedirectStandardOutput = true, RedirectStandardError = true });
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    // whether a process has gone, within a few seconds of being killed
    private static async Task<bool> GoneAsync(int pid)
    {
        for (var i = 0; i < 50; i++)
        {
            using var probe = Process.Start(new ProcessStartInfo("/bin/kill", ["-0", pid.ToString()]) { RedirectStandardError = true });
            await probe.WaitForExitAsync();

            if (probe.ExitCode != 0)
            {
                return true;
            }

            await Task.Delay(100);
        }

        return false;
    }

    // a click track as rbx-sdk's own build check makes one: a decaying 60 Hz thump on every beat. 44.1 kHz, 16-bit,
    // stereo WAV; a bpm of 0 is silence
    private static void WriteClickTrack(string path, int bpm, int seconds)
    {
        const int rate = 44100;
        var total = seconds * rate;
        var samples = new double[total];
        var thump = (int)(0.08 * rate);

        for (var beat = 0; bpm > 0; beat++)
        {
            var start = (int)Math.Round(beat * 60.0 / bpm * rate, MidpointRounding.ToEven);

            if (start >= total)
            {
                break;
            }

            for (var i = 0; i < Math.Min(thump, total - start); i++)
            {
                var t = i / (double)rate;
                samples[start + i] += 0.9 * Math.Exp(-t * 45.0) * Math.Sin(2 * Math.PI * 60.0 * t);
            }
        }

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        var data = total * 2 * 2;

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + data);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(rate);
        writer.Write(rate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(data);

        foreach (var sample in samples)
        {
            var value = (short)Math.Clamp((int)(sample * 32767), short.MinValue, short.MaxValue);
            writer.Write(value);
            writer.Write(value);
        }
    }

    // a fake helper: a shell script that answers --version as told, and otherwise records its arguments, its priority
    // and its process id in the test's folder, then does as told
    private string Fake(string measure, string version = $"echo '{GoodVersion}'")
    {
        var path = Path.Combine(Temp, $"fake-{Guid.NewGuid():N}");
        var script = new StringBuilder()
            .Append("#!/bin/sh\n")
            .Append("if [ \"$1\" = --version ]; then\n").Append(version).Append("\nexit 0\nfi\n")
            .Append($"printf '%s\\n' \"$@\" > '{Temp}/args'\n")
            .Append($"ps -o nice= -p $$ > '{Temp}/nice'\n")
            .Append($"echo $$ > '{Temp}/pid'\n")
            .Append(measure).Append('\n')
            .ToString();

        WriteExecutable(path, script);
        return path;
    }

    // Linux refuses to run a file that any process holds open for writing ("text file busy"), and a child that another
    // test starts while this process writes the file holds that handle for a moment. so cp writes the file that is run:
    // this process never has it open, and no child of it can
    private static void WriteExecutable(string path, string content)
    {
        var source = path + ".src";
        File.WriteAllText(source, content);

        using var copy = Process.Start(new ProcessStartInfo("/bin/cp", [source, path]));
        Assert.True(copy.WaitForExit(TimeSpan.FromSeconds(10)), "cp did not finish");
        Assert.Equal(0, copy.ExitCode);

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
