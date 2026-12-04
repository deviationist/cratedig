// <copyright file="TempoTool.cs" company="Robert S.">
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

namespace slskd.Player.Builtin;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Serilog;

/// <summary>
///     How one run of the helper ended.
/// </summary>
public enum TempoOutcome
{
    /// <summary>A tempo, mapped and in range.</summary>
    Measured,

    /// <summary>The file decoded and no beat was found: silence, a sound effect.</summary>
    NotFound,

    /// <summary>The helper could not decode the file (exit 1, a <c>failed</c> line).</summary>
    Undecodable,

    /// <summary>A <c>schema_version</c> this code does not know.</summary>
    UnknownSchema,

    /// <summary>Anything else: a usage or output failure, a line that is not the contract's, a value out of range.</summary>
    Rejected,
}

/// <summary>
///     Measures a track's tempo.
/// </summary>
public interface ITempoTool
{
    /// <summary>
    ///     Gets a value indicating whether a working helper is set: its version check passed. Waits for a check that is
    ///     still running, which is bounded by <see cref="TempoTool.CheckTimeout"/>.
    /// </summary>
    bool Available { get; }

    /// <summary>
    ///     Measures the tempo of <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The file, by its full path.</param>
    /// <param name="cancellationToken">A token to cancel the measurement.</param>
    /// <returns>The tempo, or null when there is none: no helper, no beat found, or any failure.</returns>
    /// <exception cref="OperationCanceledException">Only when <paramref name="cancellationToken"/> is cancelled.</exception>
    Task<Tempo> MeasureAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
///     A track's tempo, as the analysis contract's <c>tempo</c> block holds it (docs/player-analysis-provider.md).
/// </summary>
/// <param name="Bpm">The tempo at the start, in hundredths.</param>
/// <param name="Constant">Whether the tempo stays the same: one segment.</param>
/// <param name="Confidence">The measurer's own confidence, 0 to 1, in hundredths.</param>
/// <param name="Segments">The parts of the track with one tempo each, in order.</param>
public sealed record Tempo(double Bpm, bool Constant, double Confidence, IReadOnlyList<TempoSegment> Segments);

/// <summary>
///     A part of a track with one tempo.
/// </summary>
/// <param name="From">Where it starts, in seconds.</param>
/// <param name="To">Where it ends, in seconds.</param>
/// <param name="Bpm">Its tempo, in hundredths.</param>
public sealed record TempoSegment(double From, double To, double Bpm);

/// <summary>
///     What one run of the helper gave: a tempo, or why there is none.
/// </summary>
/// <param name="Tempo">The tempo, when <paramref name="Outcome"/> is <see cref="TempoOutcome.Measured"/>.</param>
/// <param name="Outcome">How the run ended.</param>
/// <param name="Detail">What went wrong, for the log: an error kind, a schema version, a field.</param>
public sealed record TempoReading(Tempo Tempo, TempoOutcome Outcome, string Detail = null);

/// <summary>
///     The <c>rbx-analyze</c> helper, built from rbx-sdk, run as a child process one file at a time.
/// </summary>
/// <remarks>
///     <para>
///         docs/tempo-helper.md is the one description of the setting, the version check, the invocation, the exit
///         codes and the mapping from the helper's line to the <c>tempo</c> block; this class follows it.
///     </para>
///     <para>
///         The file was chosen by a Soulseek peer and reaches a native decoder, so: an argument list, never a command
///         line, with the path after <c>--</c>; only a fully qualified path; the lowest CPU priority; a timeout, after
///         which the process is killed; and nothing it says is taken unless it is exactly the contract's shape. A
///         failure of any kind costs the answer its tempo and nothing else.
///     </para>
/// </remarks>
public class TempoTool : ITempoTool
{
    /// <summary>
    ///     The version of the tempo expectations: the <c>t</c> of the analyser's label (<c>cratedig-v1+t1</c>).
    /// </summary>
    /// <remarks>
    ///     Raise it whenever the same audio could get a different tempo: a new upstream release of the measurer, a
    ///     changed invocation, a changed mapping. Every answer kept under the old label is then dropped and made again.
    /// </remarks>
    public const int Version = 1;

    /// <summary>
    ///     The only analysis schema this code reads.
    /// </summary>
    public const int SchemaVersion = 1;

    /// <summary>
    ///     How long one measurement gets, from the helper's start. It runs after the decode, so the file is warm in the
    ///     page cache, and analyses the head of it: well under a second for a track.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>
    ///     How long the version check gets.
    /// </summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     The arguments before the file. The step and the preset are the helper's defaults, named anyway so a later
    ///     default cannot move the numbers unnoticed; <c>--</c> keeps a file whose name starts with <c>-</c> a file.
    /// </summary>
    public static readonly IReadOnlyList<string> Invocation = ["--steps", "bpm", "--preset", "rekordbox", "--"];

    private static readonly Regex VersionLine = new(@"^rbx-analyze \S+ \(rbx-sdk \S+, upstream \S+\)$", RegexOptions.CultureInvariant);

    /// <summary>
    ///     Initializes a new instance of the <see cref="TempoTool"/> class, and starts the version check of the helper
    ///     the options name.
    /// </summary>
    /// <param name="optionsMonitor">The options: the helper, and whether the built-in analyser answers.</param>
    /// <param name="timeout">How long a measurement gets; <see cref="Timeout"/> unless a test says otherwise.</param>
    /// <param name="checkTimeout">How long the version check gets; <see cref="CheckTimeout"/> unless a test says otherwise.</param>
    public TempoTool(IOptionsMonitor<slskd.Options> optionsMonitor, TimeSpan? timeout = null, TimeSpan? checkTimeout = null)
    {
        MeasureTimeout = timeout ?? Timeout;
        VersionTimeout = checkTimeout ?? CheckTimeout;

        var helper = HelperOf(optionsMonitor.CurrentValue);
        Checked = (helper, CheckAsync(helper));

        // checked again only when the helper itself changes; a measurement already running finishes with the one it had
        optionsMonitor.OnChange((options, _) =>
        {
            var next = HelperOf(options);

            lock (Lock)
            {
                if (next != Checked.Helper)
                {
                    Checked = (next, CheckAsync(next));
                }
            }
        });
    }

    /// <inheritdoc/>
    public bool Available => Current().GetAwaiter().GetResult() is not null;

    private (string Helper, Task<string> Working) Checked { get; set; }
    private object Lock { get; } = new();
    private ILogger Log { get; } = Serilog.Log.ForContext<TempoTool>();
    private TimeSpan MeasureTimeout { get; }
    private TimeSpan VersionTimeout { get; }

    // each unknown schema version is warned about once, not once per file
    private ConcurrentDictionary<string, bool> WarnedSchemas { get; } = new();

    /// <summary>
    ///     Reads one run of the helper: its exit code and what it wrote to stdout.
    /// </summary>
    /// <remarks>
    ///     A tempo only from exit 0 with exactly one line, <c>schema_version</c> 1, <c>status</c> <c>analyzed</c> and
    ///     <c>bpm.status</c> <c>ok</c>; any missing or out-of-range field means none. The echoed <c>path</c> is not
    ///     compared: one file per run makes it redundant, and it is lossy UTF-8, so a name that is not valid UTF-8 would
    ///     lose its tempo for nothing. No octave correction: half and double time are recorded as measured.
    /// </remarks>
    /// <param name="stdout">What the helper wrote to stdout.</param>
    /// <param name="exitCode">Its exit code.</param>
    /// <returns>The reading.</returns>
    public static TempoReading Parse(string stdout, int exitCode)
    {
        if (exitCode is not (0 or 1))
        {
            return new(null, TempoOutcome.Rejected, $"exit {exitCode}");
        }

        var lines = (stdout ?? string.Empty).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();

        if (lines.Count != 1)
        {
            return new(null, TempoOutcome.Rejected, $"exit {exitCode} with {lines.Count} lines");
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(lines[0]);
        }
        catch (JsonException)
        {
            return new(null, TempoOutcome.Rejected, "a line that is not JSON");
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema_version", out var schema))
            {
                return new(null, TempoOutcome.Rejected, "no schema_version");
            }

            if (schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != SchemaVersion)
            {
                return new(null, TempoOutcome.UnknownSchema, schema.GetRawText());
            }

            var status = String(root, "status");

            if (exitCode == 1)
            {
                // the file could not be decoded: a peer's broken or mislabelled file, not a fault here. the error's kind
                // may be one this code has not heard of, which is fine: it is only logged
                return status == "failed"
                    ? new(null, TempoOutcome.Undecodable, root.TryGetProperty("error", out var error) ? String(error, "kind") ?? "unknown" : "unknown")
                    : new(null, TempoOutcome.Rejected, $"exit 1 with status {status ?? "missing"}");
            }

            if (status != "analyzed")
            {
                return new(null, TempoOutcome.Rejected, $"exit 0 with status {status ?? "missing"}");
            }

            if (!root.TryGetProperty("bpm", out var bpm) || bpm.ValueKind != JsonValueKind.Object)
            {
                return new(null, TempoOutcome.Rejected, "no bpm step");
            }

            return String(bpm, "status") switch
            {
                "ok" => Map(bpm),
                "not_found" => new(null, TempoOutcome.NotFound, String(bpm, "reason")),
                var other => new(null, TempoOutcome.Rejected, $"bpm status {other ?? "missing"}"),
            };
        }
    }

    /// <inheritdoc/>
    public async Task<Tempo> MeasureAsync(string path, CancellationToken cancellationToken = default)
    {
        var helper = await Current();

        if (helper is null)
        {
            return null;
        }

        // the helper's own working directory would decide what a relative path means
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path))
        {
            Log.Warning("Not measuring the tempo of {File}: not a full path", path);
            return null;
        }

        int exitCode;
        byte[] stdout;

        try
        {
            (exitCode, stdout) = await MediaTool.RunAsync(helper, Invocation.Append(path), MeasureTimeout, capture: true, cancellationToken, lowPriority: true, check: false);
        }
        catch (MediaToolException ex)
        {
            // could not start, or did not finish in time and was killed
            Log.Warning("Could not measure the tempo of {File}: {Message}", Path.GetFileName(path), ex.Message);
            return null;
        }

        var reading = Parse(Encoding.UTF8.GetString(stdout), exitCode);

        switch (reading.Outcome)
        {
            case TempoOutcome.Measured:
                return reading.Tempo;
            case TempoOutcome.NotFound:
                Log.Debug("No tempo found in {File}: {Reason}", Path.GetFileName(path), reading.Detail);
                break;
            case TempoOutcome.Undecodable:
                Log.Debug("The tempo helper could not decode {File}: {Kind}", Path.GetFileName(path), reading.Detail);
                break;
            case TempoOutcome.UnknownSchema:
                if (WarnedSchemas.TryAdd(reading.Detail, true))
                {
                    Log.Warning("The tempo helper answers in schema_version {Schema}, which this version does not read (it reads {Expected}); no tempo is measured", reading.Detail, SchemaVersion);
                }

                break;
            default:
                Log.Warning("The tempo helper's answer for {File} was not used: {Detail}", Path.GetFileName(path), reading.Detail);
                break;
        }

        return null;
    }

    // the helper the options name, or null for none: only the built-in analyser measures a tempo
    private static string HelperOf(slskd.Options options)
    {
        var analysis = options.Player.Analysis;
        return analysis.UsesBuiltin && !string.IsNullOrWhiteSpace(analysis.Builtin.TempoTool) ? analysis.Builtin.TempoTool : null;
    }

    private static string String(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : null;

    // round-half-to-even on the scaled value, then one division: the rule docs/tempo-helper.md gives for both sides
    private static double Scaled(double value, double scale) => Math.Round(value * scale, MidpointRounding.ToEven) / scale;

    // the bpm step's fields onto the contract's, each checked
    private static TempoReading Map(JsonElement bpm)
    {
        if (!bpm.TryGetProperty("bpm_x100", out var x100) || x100.ValueKind != JsonValueKind.Number || !x100.TryGetInt64(out var hundredths) || hundredths <= 0)
        {
            return new(null, TempoOutcome.Rejected, "bpm_x100 missing or not above 0");
        }

        if (!bpm.TryGetProperty("constant_tempo", out var constantElement) || constantElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return new(null, TempoOutcome.Rejected, "constant_tempo missing");
        }

        // the range is checked on the raw value, before rounding
        if (Number(bpm, "confidence") is not { } confidence || confidence < 0 || confidence > 1)
        {
            return new(null, TempoOutcome.Rejected, "confidence missing or not within 0 to 1");
        }

        if (!bpm.TryGetProperty("segments", out var segmentsElement) || segmentsElement.ValueKind != JsonValueKind.Array || segmentsElement.GetArrayLength() == 0)
        {
            return new(null, TempoOutcome.Rejected, "no segments");
        }

        var segments = new List<TempoSegment>();
        var previousTo = 0.0;

        foreach (var segment in segmentsElement.EnumerateArray())
        {
            if (segment.ValueKind != JsonValueKind.Object
                || Number(segment, "from_ms") is not { } fromMs
                || Number(segment, "to_ms") is not { } toMs
                || Number(segment, "bpm") is not { } segmentBpm)
            {
                return new(null, TempoOutcome.Rejected, "a segment without from_ms, to_ms or bpm");
            }

            var from = Scaled(fromMs, 1) / 1000;
            var to = Scaled(toMs, 1) / 1000;
            var tempo = Scaled(segmentBpm, 100);

            if (from < 0 || from > to || from < previousTo || tempo <= 0)
            {
                return new(null, TempoOutcome.Rejected, "a segment out of order or out of range");
            }

            segments.Add(new TempoSegment(from, to, tempo));
            previousTo = to;
        }

        var constant = constantElement.GetBoolean();

        // the contract's constant is one segment; a helper that says otherwise is not speaking the contract
        if (constant != (segments.Count == 1))
        {
            return new(null, TempoOutcome.Rejected, "constant_tempo does not match the segments");
        }

        return new(new Tempo(hundredths / 100.0, constant, Scaled(confidence, 100), segments), TempoOutcome.Measured);
    }

    private Task<string> Current()
    {
        lock (Lock)
        {
            return Checked.Working;
        }
    }

    // the helper, if it answers its version check, else null. the check is all that makes a path a helper: a path that
    // fails it is no helper, said once in the log
    private async Task<string> CheckAsync(string helper)
    {
        if (helper is null)
        {
            return null;
        }

        try
        {
            var (exitCode, stdout) = await MediaTool.RunAsync(helper, ["--version"], VersionTimeout, capture: true, CancellationToken.None, check: false);
            var line = Encoding.UTF8.GetString(stdout).TrimEnd('\r', '\n');

            if (exitCode == 0 && !line.Contains('\n') && VersionLine.IsMatch(line))
            {
                Log.Information("Tempo helper {Helper}: {Line}. Analyses are labelled {Label}", helper, line, BuiltinAnalyser.Label(tempo: true));
                return helper;
            }

            Log.Warning("The tempo helper {Helper} did not answer its version check (exit {ExitCode}: {Line}); no tempo is measured", helper, exitCode, line.Length > 200 ? line[..200] : line);
        }
        catch (MediaToolException ex)
        {
            Log.Warning("The tempo helper {Helper} did not answer its version check ({Message}); no tempo is measured", helper, ex.Message);
        }

        return null;
    }
}
