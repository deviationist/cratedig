// <copyright file="Conversion.cs" company="Robert S.">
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cratedig.Desktop;

/// <summary>
///     A type of file a conversion rule converts, as the server names it and as a person reads it. An M4A is two: the
///     server tells ALAC from AAC by what the file holds.
/// </summary>
public sealed record SourceType(string Name, string Label);

/// <summary>
///     One rule of "a format of my choosing": the file types it converts, the format their copies are written in, and
///     that format's ceilings. A ceiling a file is already under leaves the file's own. As the Mac's
///     <c>DesktopSettings.Conversion.Rule</c>, and saved the same.
/// </summary>
public sealed class ConversionRule
{
    /// <summary>Tells the rules apart in Settings' list; neither saved nor compared.</summary>
    [JsonIgnore]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The types it converts, by the server's names (<see cref="ConversionSettings.SourceTypes"/>).</summary>
    public List<string> From { get; set; } = ["flac"];

    /// <summary>One of <see cref="ConversionSettings.Formats"/>.</summary>
    public string Format { get; set; } = "aiff";

    /// <summary>For a lossless format: the deepest a copy is, or null to keep the file's own.</summary>
    public int? BitDepth { get; set; }

    /// <summary>The highest sample rate of a copy, in Hz, or null to keep the file's own.</summary>
    public int? SampleRate { get; set; }

    /// <summary>For MP3 or AAC: the highest bitrate of a copy, in kbps.</summary>
    public int Bitrate { get; set; } = 320;

    [JsonIgnore]
    public bool IsLossy => ConversionSettings.Lossy.Contains(Format);

    /// <summary>Whether any type it converts is lossy: then only MP3 and AAC are formats it can write.</summary>
    [JsonIgnore]
    public bool HasLossySource => (From ?? []).Any(ConversionSettings.LossySources.Contains);

    /// <summary>
    ///     The formats "Convert to" offers: all of them, or with a lossy type ticked only the lossy ones, since a lossy
    ///     file never becomes lossless.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> OfferedFormats
        => HasLossySource ? [.. ConversionSettings.Formats.Where(ConversionSettings.Lossy.Contains)] : ConversionSettings.Formats;

    /// <summary>The depths a copy in <paramref name="format"/> is written at: none for MP3 and AAC.</summary>
    public static IReadOnlyList<int> BitDepths(string format) => format switch
    {
        "aiff" or "wav" => [16, 24, 32],
        "flac" or "alac" => [16, 24],
        _ => [],
    };

    /// <summary>The sample rates offered as a ceiling for <paramref name="format"/>: MP3 goes no higher than 48 kHz, AAC than 96.</summary>
    public static IReadOnlyList<int> SampleRates(string format)
    {
        int[] rates = [44_100, 48_000, 88_200, 96_000, 176_400, 192_000];
        return format switch
        {
            "mp3" => [.. rates.Where(rate => rate <= 48_000)],
            "aac" => [.. rates.Where(rate => rate <= 96_000)],
            _ => rates,
        };
    }

    /// <summary>A sample rate as Settings shows it: "44.1 kHz".</summary>
    public static string Kilohertz(int rate) => (rate / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";

    /// <summary>A rule as the server lists it in <c>transfers.conversion.rulesInEffect</c>; null for anything else.</summary>
    public static ConversionRule? FromServer(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object
            || !json.TryGetProperty("from", out var from) || from.ValueKind != JsonValueKind.Array
            || !json.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        static int? Number(JsonElement json, string name)
            => json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

        return new ConversionRule
        {
            From = [.. from.EnumerateArray().Where(type => type.ValueKind == JsonValueKind.String).Select(type => type.GetString()!)],
            Format = format.GetString()!,
            BitDepth = Number(json, "bitDepth"),
            SampleRate = Number(json, "sampleRate"),
            Bitrate = Number(json, "bitrate") ?? 320,
        };
    }

    public ConversionRule Copy() => new()
    {
        Id = Id,
        From = [.. From ?? []],
        Format = Format,
        BitDepth = BitDepth,
        SampleRate = SampleRate,
        Bitrate = Bitrate,
    };

    /// <summary>
    ///     The rule with every value one its format takes: a depth or rate the format has not got is dropped (the
    ///     file's own is kept), the bitrate held to 96-320 kbps, and its types known ones, each once, in Settings'
    ///     order.
    /// </summary>
    public ConversionRule Fitted()
    {
        var rule = Copy();
        if (!ConversionSettings.Formats.Contains(rule.Format))
        {
            rule.Format = "aiff";
        }

        rule.From = [.. ConversionSettings.SourceTypes.Select(type => type.Name).Where(rule.From.Contains)];

        // a lossy file never becomes lossless: with a lossy type ticked, a lossless format gives way to MP3
        if (rule.HasLossySource && !rule.IsLossy)
        {
            rule.Format = "mp3";
        }

        if (rule.BitDepth is int depth && !BitDepths(rule.Format).Contains(depth))
        {
            rule.BitDepth = null;
        }

        if (rule.SampleRate is int rate && !SampleRates(rule.Format).Contains(rate))
        {
            rule.SampleRate = null;
        }

        rule.Bitrate = Math.Clamp(rule.Bitrate, 96, 320);
        return rule;
    }

    /// <summary>
    ///     The rule as <c>SLSKD_CONVERSION_RULES</c> writes one: <c>flac,wav to aiff bit_depth=24</c>,
    ///     <c>aac to mp3 bitrate=256</c>. A lossless rule has no bitrate and a lossy one always has one, so two rules
    ///     that do the same read the same.
    /// </summary>
    [JsonIgnore]
    public string Line
    {
        get
        {
            var rule = Fitted();
            var words = new List<string> { $"{string.Join(',', rule.From)} to {rule.Format}" };
            if (rule.BitDepth is int depth)
            {
                words.Add(string.Create(CultureInfo.InvariantCulture, $"bit_depth={depth}"));
            }

            if (rule.SampleRate is int rate)
            {
                words.Add(string.Create(CultureInfo.InvariantCulture, $"sample_rate={rate}"));
            }

            if (rule.IsLossy)
            {
                words.Add(string.Create(CultureInfo.InvariantCulture, $"bitrate={rule.Bitrate}"));
            }

            return string.Join(' ', words);
        }
    }

    /// <summary>The rule in words: "FLAC and WAV to AIFF, at most 24-bit".</summary>
    [JsonIgnore]
    public string Summary
    {
        get
        {
            var rule = Fitted();
            var types = rule.From.Select(name => ConversionSettings.SourceTypes.FirstOrDefault(type => type.Name == name)?.Label ?? name).ToList();
            var named = types.Count > 1 ? string.Join(", ", types.Take(types.Count - 1)) + " and " + types[^1] : types.FirstOrDefault() ?? "nothing";

            var limits = new List<string>();
            if (rule.BitDepth is int depth)
            {
                limits.Add(string.Create(CultureInfo.InvariantCulture, $"{depth}-bit"));
            }

            if (rule.SampleRate is int rate)
            {
                limits.Add(Kilohertz(rate));
            }

            if (rule.IsLossy)
            {
                limits.Add(string.Create(CultureInfo.InvariantCulture, $"{rule.Bitrate} kbps"));
            }

            var format = $"{named} to {rule.Format.ToUpperInvariant()}";
            return limits.Count == 0 ? format : $"{format}, at most {string.Join(", ", limits)}";
        }
    }
}

/// <summary>
///     What Settings' Conversion tab chooses (docs/audio-conversion.md). Each value starts at the server's own default,
///     except <see cref="Enabled"/>, which the desktop preset turns on; only a choice that differs reaches the server
///     (<see cref="Environment"/>). As the Mac's <c>DesktopSettings.Conversion</c>, and saved the same.
/// </summary>
public sealed class ConversionSettings
{
    public const string Custom = "custom";

    public static readonly IReadOnlyList<string> Formats = ["aiff", "wav", "flac", "alac", "mp3", "aac"];

    public static readonly IReadOnlySet<string> Lossy = new HashSet<string> { "aac", "mp3" };

    /// <summary>
    ///     The source types that are lossy, which a rule never sends to a lossless format: the server refuses one that
    ///     does.
    /// </summary>
    public static readonly IReadOnlySet<string> LossySources = new HashSet<string> { "mp3", "aac", "ogg", "opus", "wma" };

    public static readonly IReadOnlyList<int> Bitrates = [320, 256, 224, 192, 160, 128, 96];

    /// <summary>Every type a rule can convert, in the order Settings shows them.</summary>
    public static readonly IReadOnlyList<SourceType> SourceTypes =
    [
        new("flac", "FLAC"),
        new("wav", "WAV"),
        new("aiff", "AIFF"),
        new("alac", "M4A (ALAC)"),
        new("aac", "M4A (AAC)"),
        new("mp3", "MP3"),
        new("ogg", "OGG"),
        new("opus", "Opus"),
        new("wma", "WMA"),
        new("ape", "APE"),
        new("wv", "WavPack"),
    ];

    /// <summary>Convert offered on finished downloads.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Each download converted as it finishes, as well.</summary>
    public bool OnCompletion { get; set; }

    /// <summary>A DJ player's profile, by its name on the server, or <see cref="Custom"/> for <see cref="Rules"/>.</summary>
    public string Target { get; set; } = Custom;

    /// <summary>
    ///     The rules for <see cref="Custom"/>: each converts the file types ticked in it. A type is in one rule at
    ///     most, and a type in none is left as it is. The server's own default is the one rule FLAC to AIFF.
    /// </summary>
    public List<ConversionRule> Rules { get; set; } = [new ConversionRule()];

    public bool Tags { get; set; } = true;

    public bool Artwork { get; set; } = true;

    /// <summary><c>beside</c> the original, or <c>folder</c>: in <see cref="Folder"/>.</summary>
    public string Destination { get; set; } = "beside";

    public string? Folder { get; set; }

    /// <summary>What becomes of the original once its copy is checked: <c>keep</c>, <c>replace</c> or <c>remove</c>.</summary>
    public string Original { get; set; } = "keep";

    /// <summary>
    ///     Settings written before rules existed had one format, which the app sent for FLAC files only, and the
    ///     bitrate beside it. Read, turned into the one rule (<see cref="Settle"/>), and not written again.
    /// </summary>
    [JsonPropertyName("format")]
    public string? EarlierFormat { get; set; }

    [JsonPropertyName("bitrate")]
    public int? EarlierBitrate { get; set; }

    /// <summary>Copies go to a folder of their own, and one is chosen.</summary>
    [JsonIgnore]
    public bool UsesFolder => Destination == "folder" && !string.IsNullOrEmpty(Folder);

    /// <summary>
    ///     The rules as they are sent: each type in the first rule that has it only, a rule left with none dropped, and
    ///     every value one its format takes. Settings never lets a type into two rules; this holds it whatever.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<ConversionRule> SentRules
    {
        get
        {
            var taken = new HashSet<string>();
            var sent = new List<ConversionRule>();
            foreach (var each in Rules)
            {
                var rule = each.Fitted();
                rule.From = [.. rule.From.Where(taken.Add)];
                if (rule.From.Count > 0)
                {
                    sent.Add(rule);
                }
            }

            return sent;
        }
    }

    /// <summary><c>SLSKD_CONVERSION_RULES</c>: the rules on one line, separated by semicolons, or <c>none</c>.</summary>
    [JsonIgnore]
    public string RulesLine
    {
        get
        {
            var sent = SentRules;
            return sent.Count == 0 ? "none" : string.Join("; ", sent.Select(rule => rule.Line));
        }
    }

    /// <summary>
    ///     The server's environment for these choices. A value at the server's default is left out, so its own
    ///     configuration (Advanced) still has the say there; and a combination the server would refuse at startup is
    ///     never sent, since a server that refuses its configuration does not start: each download converted as it
    ///     finishes only while Convert is offered, a folder only once one is chosen, <c>replace</c> only beside the
    ///     original.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, string> Environment
    {
        get
        {
            var environment = new Dictionary<string, string>();
            var defaults = new ConversionSettings();

            if (!Enabled)
            {
                environment["SLSKD_CONVERSION"] = "false";
                return environment;
            }

            if (OnCompletion)
            {
                environment["SLSKD_CONVERSION_ON_COMPLETION"] = "true";
            }

            if (!string.IsNullOrEmpty(Target) && Target != defaults.Target)
            {
                environment["SLSKD_CONVERSION_TARGET"] = Target;
            }

            // compared as sent: rules that do what the server's default does are the default
            if (RulesLine != defaults.RulesLine)
            {
                environment["SLSKD_CONVERSION_RULES"] = RulesLine;
            }

            if (!Tags)
            {
                environment["SLSKD_CONVERSION_TAGS"] = "false";
            }

            if (!Artwork)
            {
                environment["SLSKD_CONVERSION_ARTWORK"] = "false";
            }

            if (UsesFolder)
            {
                environment["SLSKD_CONVERSION_DESTINATION"] = "folder";
                environment["SLSKD_CONVERSION_DIR"] = Folder!;
            }

            if (Original == "remove" || (Original == "replace" && !UsesFolder))
            {
                environment["SLSKD_CONVERSION_ORIGINAL"] = Original;
            }

            return environment;
        }
    }

    /// <summary>
    ///     After reading: the earlier single format becomes the one rule, and a value the file had as nothing takes its
    ///     default.
    /// </summary>
    public void Settle()
    {
        if (EarlierFormat is not null || EarlierBitrate is not null)
        {
            Rules =
            [
                new ConversionRule
                {
                    From = ["flac"],
                    Format = EarlierFormat is not null && Formats.Contains(EarlierFormat) ? EarlierFormat : "aiff",
                    Bitrate = EarlierBitrate ?? 320,
                },
            ];
            EarlierFormat = null;
            EarlierBitrate = null;
        }

        Rules ??= [];
        foreach (var rule in Rules)
        {
            rule.From ??= [];
            rule.Format ??= "aiff";
        }

        Target ??= Custom;
        Destination ??= "beside";
        Original ??= "keep";
    }

    /// <summary>The number, counted from 1, of the rule other than <paramref name="id"/> that converts <paramref name="type"/>; null when none does.</summary>
    public int? RuleNumberHolding(string type, Guid id)
    {
        var index = Rules.FindIndex(rule => rule.Id != id && rule.From.Contains(type));
        return index < 0 ? null : index + 1;
    }

    /// <summary>Ticks or unticks <paramref name="type"/> in the rule <paramref name="id"/>: never into a second rule.</summary>
    public void SetType(string type, bool on, Guid id)
    {
        var index = Rules.FindIndex(rule => rule.Id == id);
        if (index < 0)
        {
            return;
        }

        if (!on)
        {
            Rules[index].From.Remove(type);
            return;
        }

        if (RuleNumberHolding(type, id) is not null || Rules[index].From.Contains(type))
        {
            return;
        }

        Rules[index].From.Add(type);
        Rules[index] = Rules[index].Fitted();
    }

    /// <summary>
    ///     A new rule with the first type no rule has ticked (to AIFF, or to MP3 for a lossy one); none ticked when
    ///     every type has its rule.
    /// </summary>
    public void AddRule()
    {
        var used = Rules.SelectMany(rule => rule.From).ToHashSet();
        var free = SourceTypes.Select(type => type.Name).FirstOrDefault(name => !used.Contains(name));
        Rules.Add(new ConversionRule { From = free is null ? [] : [free] }.Fitted());
    }

    public void RemoveRule(Guid id) => Rules.RemoveAll(rule => rule.Id == id);
}

/// <summary>
///     A DJ player a download can be converted for, as the server lists it: its name, which
///     <c>transfers.conversion.target</c> takes, how a person would call it, and the brand and model a grouped menu
///     shows it by (<c>Software</c> for all DJ software). As the Mac's <c>ConversionProfile</c>.
/// </summary>
public sealed record ConversionProfile(string Name, string Label, string Brand, string Model)
{
    /// <summary>The heading every software profile is listed under, after the brands.</summary>
    public const string SoftwareBrand = "Software";

    /// <summary>The profiles in the server's answer (<c>GET /api/v0/conversions/profiles</c>); none where it does not read as a list.</summary>
    public static IReadOnlyList<ConversionProfile> List(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(From).OfType<ConversionProfile>()]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>One profile as the server lists it, or null for one without a name.</summary>
    public static ConversionProfile? From(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? Text(string key)
            => json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

        if (Text("name") is not { } name)
        {
            return null;
        }

        var label = Text("label") ?? name;

        // a server from before brands: software under Software, hardware under its maker
        var brand = Text("brand") ?? (Text("kind") == "software" ? SoftwareBrand : Text("maker") ?? "Other");
        return new ConversionProfile(name, label, brand, Text("model") ?? label);
    }

    /// <summary>
    ///     The profiles as the menu lists them: brands A to Z with Software last, and each brand's models A to Z, case
    ///     ignored: the order the web Convert dialog uses.
    /// </summary>
    public static IReadOnlyList<(string Brand, IReadOnlyList<ConversionProfile> Profiles)> Grouped(IEnumerable<ConversionProfile> profiles)
        => [.. profiles
            .GroupBy(profile => profile.Brand)
            .OrderBy(group => group.Key == SoftwareBrand)
            .ThenBy(group => group.Key.ToLowerInvariant(), StringComparer.Ordinal)
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (
                group.Key,
                (IReadOnlyList<ConversionProfile>)[.. group
                    .OrderBy(profile => profile.Model.ToLowerInvariant(), StringComparer.Ordinal)
                    .ThenBy(profile => profile.Name, StringComparer.Ordinal)]))];
}
