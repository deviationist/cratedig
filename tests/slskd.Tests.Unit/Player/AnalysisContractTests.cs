namespace slskd.Tests.Unit.Player;

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

/// <summary>
///     The example <c>tempo</c> block of the analysis contract (docs/player-analysis-provider.md), the one copy the doc
///     quotes. Plain assertions on its shape: the keys, the types and the ranges the contract states.
/// </summary>
public class AnalysisContractTests
{
    private static readonly string[] TempoKeys = { "bpm", "confidence", "constant", "segments" };

    [Fact]
    public void The_tempo_example_has_exactly_the_four_keys()
    {
        using var document = LoadExample();

        var keys = document.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal);

        Assert.Equal(TempoKeys, keys);
    }

    [Fact]
    public void The_tempo_example_has_the_types_and_ranges_of_the_contract()
    {
        using var document = LoadExample();
        var tempo = document.RootElement;

        Assert.Equal(JsonValueKind.Number, tempo.GetProperty("bpm").ValueKind);
        Assert.True(tempo.GetProperty("bpm").GetDouble() > 0);
        AssertHundredths(tempo.GetProperty("bpm").GetDouble());

        Assert.True(tempo.GetProperty("constant").ValueKind is JsonValueKind.True or JsonValueKind.False);

        Assert.Equal(JsonValueKind.Number, tempo.GetProperty("confidence").ValueKind);
        var confidence = tempo.GetProperty("confidence").GetDouble();
        Assert.InRange(confidence, 0, 1);
        AssertHundredths(confidence);
    }

    [Fact]
    public void The_tempo_example_has_segments_in_order()
    {
        using var document = LoadExample();
        var segments = document.RootElement.GetProperty("segments");

        Assert.Equal(JsonValueKind.Array, segments.ValueKind);
        Assert.True(segments.GetArrayLength() >= 1);

        var previousTo = 0.0;

        foreach (var segment in segments.EnumerateArray())
        {
            Assert.Equal(new[] { "bpm", "from", "to" }, segment.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal));

            var from = segment.GetProperty("from").GetDouble();
            var to = segment.GetProperty("to").GetDouble();

            Assert.True(from >= 0);
            Assert.True(from <= to);
            Assert.True(from >= previousTo);
            Assert.True(segment.GetProperty("bpm").GetDouble() > 0);
            AssertMilliseconds(from);
            AssertMilliseconds(to);
            AssertHundredths(segment.GetProperty("bpm").GetDouble());

            previousTo = to;
        }
    }

    [Fact]
    public void The_tempo_example_is_constant_only_with_one_segment()
    {
        using var document = LoadExample();
        var tempo = document.RootElement;

        Assert.Equal(tempo.GetProperty("segments").GetArrayLength() == 1, tempo.GetProperty("constant").GetBoolean());
    }

    private static void AssertHundredths(double value) => Assert.Equal(Math.Round(value, 2, MidpointRounding.ToEven), value);

    private static void AssertMilliseconds(double value) => Assert.Equal(Math.Round(value, 3, MidpointRounding.ToEven), value);

    private static JsonDocument LoadExample()
    {
        // walk up to the repository root, as the other fixture tests do
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "fixtures")))
        {
            directory = directory.Parent;
        }

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "tests", "fixtures", "analysis", "tempo-example.json")));
    }
}
