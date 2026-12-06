namespace slskd.Tests.Unit.Player;

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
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

    [DocFact]
    public void The_tempo_block_in_the_doc_is_the_example()
    {
        using var example = LoadExample();
        using var doc = ParseFence(FirstFenceAfter("## Tempo"), wrapInObject: true);

        AssertSame(example.RootElement, doc.RootElement.GetProperty("tempo"), "Tempo section");
    }

    [DocFact]
    public void The_tempo_in_the_docs_full_response_example_is_the_example()
    {
        using var example = LoadExample();
        using var doc = ParseFence(FirstFenceAfter("## Body"), wrapInObject: false);

        AssertSame(example.RootElement, doc.RootElement.GetProperty("tempo"), "full response example");
    }

    [DocFact]
    public void The_schema_requires_exactly_the_four_tempo_keys()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(DocFile("player-analysis-provider.schema.json")));
        var tempo = schema.RootElement.GetProperty("properties").GetProperty("tempo");

        var required = tempo.GetProperty("required").EnumerateArray().Select(e => e.GetString()).OrderBy(k => k, StringComparer.Ordinal);

        Assert.Equal(TempoKeys, required);
        Assert.DoesNotContain("tempo", schema.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>
    ///     A fact that needs docs/, which the Docker build does not copy next to the tests: skipped there, with the reason.
    /// </summary>
    public sealed class DocFactAttribute : FactAttribute
    {
        public DocFactAttribute()
        {
            if (DocsDirectory() is null)
            {
                Skip = "the docs folder is not next to tests/ (the Docker build copies tests/ only); this check runs in the repository";
            }
        }
    }

    private static string DocsDirectory()
    {
        var root = RepositoryRoot();
        var docs = root is null ? null : Path.Combine(root, "docs");

        // only a missing docs folder (the Docker build) skips; a missing file inside it must fail the tests
        return docs is not null && Directory.Exists(docs) ? docs : null;
    }

    private static string DocFile(string name)
    {
        var path = Path.Combine(DocsDirectory()!, name);

        Assert.True(File.Exists(path), $"docs/{name} is missing: the tempo doc checks need it (renamed or moved?)");

        return path;
    }

    private static string RepositoryRoot()
    {
        // walk up to the repository root, as the other fixture tests do
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "fixtures")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName;
    }

    private static string FirstFenceAfter(string heading)
    {
        // a checkout may use CRLF line endings
        var text = File.ReadAllText(DocFile("player-analysis-provider.md")).Replace("\r\n", "\n");
        var start = text.IndexOf("\n" + heading + "\n", StringComparison.Ordinal);

        Assert.True(start >= 0, $"the doc has no '{heading}' heading");

        var match = Regex.Match(text[start..], "```jsonc?\\r?\\n(?<body>.*?)```", RegexOptions.Singleline);

        Assert.True(match.Success, $"no json block after '{heading}'");

        return match.Groups["body"].Value;
    }

    private static JsonDocument ParseFence(string body, bool wrapInObject)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        return JsonDocument.Parse(wrapInObject ? "{" + body + "}" : body, options);
    }

    private static void AssertSame(JsonElement expected, JsonElement actual, string where)
    {
        Assert.True(expected.ValueKind == actual.ValueKind, $"{where}: expected {expected.ValueKind}, found {actual.ValueKind}");

        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                Assert.Equal(
                    expected.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal),
                    actual.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal));

                foreach (var property in expected.EnumerateObject())
                {
                    AssertSame(property.Value, actual.GetProperty(property.Name), $"{where}.{property.Name}");
                }

                break;
            case JsonValueKind.Array:
                Assert.True(expected.GetArrayLength() == actual.GetArrayLength(), $"{where}: array lengths differ");

                var pairs = expected.EnumerateArray().Zip(actual.EnumerateArray());
                var index = 0;

                foreach (var (e, a) in pairs)
                {
                    AssertSame(e, a, $"{where}[{index++}]");
                }

                break;
            case JsonValueKind.Number:
                Assert.True(expected.GetDouble() == actual.GetDouble(), $"{where}: {expected.GetDouble()} != {actual.GetDouble()}");
                break;
            case JsonValueKind.String:
                Assert.Equal(expected.GetString(), actual.GetString());
                break;
        }
    }

    private static void AssertHundredths(double value) => Assert.Equal(Math.Round(value, 2, MidpointRounding.ToEven), value);

    private static void AssertMilliseconds(double value) => Assert.Equal(Math.Round(value, 3, MidpointRounding.ToEven), value);

    private static JsonDocument LoadExample()
    {
        var root = RepositoryRoot();

        Assert.True(root is not null, "tests/fixtures was not found above the test binaries");

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests", "fixtures", "analysis", "tempo-example.json")));
    }
}
