// <copyright file="DeviceProfile.cs" company="Robert S.">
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

namespace slskd.Transfers.Conversion;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
///     One format a device plays, and the limits within which it plays it.
/// </summary>
/// <param name="Format">The format, one of <see cref="AudioFormats.Readable"/>.</param>
/// <param name="SampleRates">The sample rates it plays, in Hz, or null where the maker states no limit.</param>
/// <param name="BitDepths">
///     The bit depths it plays, for a lossless format, or null where the maker states no limit; ignored for a lossy one.
/// </param>
/// <param name="MaxBitrate">The highest bitrate it plays, in kbps, for a lossy format where the maker states one.</param>
/// <param name="MinBitrate">The lowest bitrate it plays, in kbps, for a lossy format where the maker states one.</param>
/// <param name="Note">
///     Where a limit here is not the maker's own statement, what was chosen instead and why; null where every limit is
///     the maker's.
/// </param>
public record PlayableFormat(
    string Format,
    IReadOnlyList<int> SampleRates = null,
    IReadOnlyList<int> BitDepths = null,
    int? MaxBitrate = null,
    int? MinBitrate = null,
    string Note = null)
{
    /// <summary>
    ///     Whether a file plays in this format as it is.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="maxChannels">The most channels the device plays.</param>
    /// <returns>Whether it plays.</returns>
    public bool Takes(SourceAudio source, int maxChannels)
    {
        if (source.Format != Format || source.Channels > maxChannels)
        {
            return false;
        }

        if (SampleRates is not null && !SampleRates.Contains(source.SampleRate))
        {
            return false;
        }

        // no maker's table that lists depths lists floating point, so a float file is taken to be one such a device
        // does not play
        if (source.Lossless && BitDepths is not null && (source.FloatingPoint || source.BitDepth is not int depth || !BitDepths.Contains(depth)))
        {
            return false;
        }

        if (MinBitrate is int least && source.Bitrate is int kbps && kbps < least)
        {
            return false;
        }

        return MaxBitrate is null || source.Bitrate is null || source.Bitrate <= MaxBitrate;
    }
}

/// <summary>
///     A maker's document a profile's limits were taken from, and when it was last read.
/// </summary>
/// <param name="Url">Where it is.</param>
/// <param name="Title">What it is, with the section or page the limits are on.</param>
/// <param name="Checked">The day it was last read against the profile, as yyyy-MM-dd.</param>
public record ProfileSource(string Url, string Title, string Checked);

/// <summary>
///     Whether a profile is for a device or for software on a computer.
/// </summary>
public static class DeviceKinds
{
    /// <summary>A player, an all-in-one or another device that reads files itself.</summary>
    public const string Hardware = "hardware";

    /// <summary>DJ software on a computer.</summary>
    public const string Software = "software";

    /// <summary>The brand every software profile is grouped under in device menus.</summary>
    public const string SoftwareBrand = "Software";
}

/// <summary>
///     What a device plays, from its maker's specification: the formats, the rates and depths of each, the tags and
///     cover it reads, and what a file it cannot play becomes.
/// </summary>
public record DeviceProfile
{
    /// <summary>
    ///     Gets the name it is configured by, as <c>transfers.conversion.target</c>.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    ///     Gets the device's name, as a person would say it.
    /// </summary>
    public string Label { get; init; }

    /// <summary>
    ///     Gets the brand on the product, which device menus group it under: the brand its label starts with for
    ///     hardware ("Pioneer DJ", even though AlphaTheta makes it), and <c>Software</c> for every software profile.
    /// </summary>
    public string Brand { get; init; }

    /// <summary>
    ///     Gets the name shown under its brand in a grouped menu: the label without the brand for hardware
    ///     ("CDJ-3000"), and the full product name for software ("Serato DJ Pro").
    /// </summary>
    public string Model { get; init; }

    /// <summary>
    ///     Gets the maker's name: the company, where it sells under more than one brand (AlphaTheta makes Pioneer DJ).
    /// </summary>
    public string Maker { get; init; }

    /// <summary>
    ///     Gets whether it is hardware or software, one of <see cref="DeviceKinds"/>.
    /// </summary>
    public string Kind { get; init; } = DeviceKinds.Hardware;

    /// <summary>
    ///     Gets which model, firmware or software version the limits are for.
    /// </summary>
    public string Covers { get; init; }

    /// <summary>
    ///     Gets the maker's documents the limits were taken from, the main one first.
    /// </summary>
    public IReadOnlyList<ProfileSource> Sources { get; init; } = [];

    /// <summary>
    ///     Gets the main maker's document the limits were taken from.
    /// </summary>
    public string Source => Sources.FirstOrDefault()?.Url;

    /// <summary>
    ///     Gets the formats it plays.
    /// </summary>
    public IReadOnlyList<PlayableFormat> Plays { get; init; } = [];

    /// <summary>
    ///     Gets the format a lossless file it cannot play becomes; it must be one of <see cref="Plays"/>.
    /// </summary>
    public string LosslessTarget { get; init; } = AudioFormats.Aiff;

    /// <summary>
    ///     Gets the format a lossy file it cannot play becomes; it must be one of <see cref="Plays"/>.
    /// </summary>
    /// <remarks>
    ///     Lossy, not lossless: an Opus decoded into an AIFF would lose nothing more, but it would then pass for a
    ///     lossless file -- to the operator, and to this fork's own analyser, which flags exactly that.
    /// </remarks>
    public string LossyTarget { get; init; } = AudioFormats.Mp3;

    /// <summary>
    ///     Gets the most channels it plays.
    /// </summary>
    public int MaxChannels { get; init; } = 2;

    /// <summary>
    ///     Gets the ID3v2 version its tags are written in, 3 or 4, in the formats that carry ID3 (MP3, AIFF).
    /// </summary>
    public int Id3Version { get; init; } = 3;

    /// <summary>
    ///     Gets the largest cover it shows, in pixels on the longer side, or null where the maker states no limit.
    /// </summary>
    public int? MaxArtwork { get; init; }

    /// <summary>
    ///     Gets a value indicating whether it shows JPEG covers only, so any other cover is made again as a JPEG.
    /// </summary>
    public bool JpegArtworkOnly { get; init; }

    /// <summary>
    ///     The entry for a format, or null when the device does not play it.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The entry, or null.</returns>
    public PlayableFormat Playing(string format) => Plays.FirstOrDefault(p => p.Format == format);
}

/// <summary>
///     The device profiles conversion knows, read from <c>device-profiles.json</c> beside this file (built into the
///     assembly, so every build carries it). Each one's limits are its maker's, cited in its sources and in
///     docs/audio-conversion.md, for the model and firmware it names.
/// </summary>
public static class DeviceProfiles
{
    /// <summary>
    ///     The name the profiles file is built into the assembly under.
    /// </summary>
    public const string ResourceName = "slskd.Transfers.Conversion.device-profiles.json";

    private static readonly string[] ProfileFields =
    [
        "name", "label", "brand", "model", "maker", "kind", "covers", "sources", "plays", "losslessTarget", "lossyTarget",
        "maxChannels", "id3Version", "maxArtwork", "jpegArtworkOnly",
    ];

    private static readonly string[] SourceFields = ["url", "title", "checked"];
    private static readonly string[] FormatFields = ["format", "sampleRates", "bitDepths", "minBitrate", "maxBitrate", "note"];

    /// <summary>
    ///     Gets every profile, by label, as the Convert dialog and the Mac app list them.
    /// </summary>
    public static IReadOnlyList<DeviceProfile> All { get; } = Load(ReadResource());

    /// <summary>
    ///     The profile with this name, or null when there is none.
    /// </summary>
    /// <param name="name">The name, as configured; case is ignored.</param>
    /// <returns>The profile, or null.</returns>
    public static DeviceProfile Find(string name)
        => All.FirstOrDefault(p => string.Equals(p.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Reads a profiles file, strictly: a field it does not know, a required field missing, a format it does not
    ///     know, a name used twice, or a limit conversion could not keep to is refused, naming the profile and field.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <returns>The profiles, sorted by label (case ignored).</returns>
    /// <exception cref="InvalidDataException">The file is not a valid profiles file; the message says where.</exception>
    public static IReadOnlyList<DeviceProfile> Load(string json)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Device profiles: not valid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Device profiles: the file must be an object with a 'profiles' list");
            }

            Fields(root, ["profiles"], ["profiles"], "Device profiles: the file");

            var list = root.GetProperty("profiles");

            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
            {
                throw new InvalidDataException("Device profiles: 'profiles' must be a list of at least one profile");
            }

            var profiles = new List<DeviceProfile>();
            var index = 0;

            foreach (var element in list.EnumerateArray())
            {
                var profile = Profile(element, index++);

                if (profiles.Any(p => string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException($"Device profile '{profile.Name}': field 'name' is used by another profile");
                }

                profiles.Add(profile);
            }

            return profiles.OrderBy(p => p.Label, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        }
    }

    private static string ReadResource()
    {
        using var stream = typeof(DeviceProfiles).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException($"Device profiles: the resource '{ResourceName}' is not in the assembly");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static DeviceProfile Profile(JsonElement element, int index)
    {
        var where = $"Device profile {index + 1}";

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{where}: must be an object");
        }

        // the name first, so every later message can say which profile it is about
        if (element.TryGetProperty("name", out var named) && named.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(named.GetString()))
        {
            where = $"Device profile '{named.GetString()}'";
        }

        Fields(element, ProfileFields, ProfileFields, where);

        var name = Text(element, "name", where);

        if (!Regex.IsMatch(name, "^[a-z0-9]+(-[a-z0-9]+)*$"))
        {
            throw new InvalidDataException($"{where}: field 'name' must be lowercase letters and digits in words joined by '-'");
        }

        var kind = Text(element, "kind", where);

        if (kind is not (DeviceKinds.Hardware or DeviceKinds.Software))
        {
            throw new InvalidDataException($"{where}: field 'kind' must be '{DeviceKinds.Hardware}' or '{DeviceKinds.Software}', not '{kind}'");
        }

        var brand = Text(element, "brand", where);

        if (kind == DeviceKinds.Software && brand != DeviceKinds.SoftwareBrand)
        {
            throw new InvalidDataException($"{where}: field 'brand' must be '{DeviceKinds.SoftwareBrand}' for a software profile, not '{brand}'");
        }

        if (kind == DeviceKinds.Hardware && string.Equals(brand, DeviceKinds.SoftwareBrand, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{where}: field 'brand' is '{brand}', which only software profiles use");
        }

        var sources = List(element, "sources", where).Select((s, i) => Source(s, $"{where}: field 'sources[{i}]'")).ToList();

        if (sources.Count == 0)
        {
            throw new InvalidDataException($"{where}: field 'sources' must name at least one maker's document");
        }

        var plays = List(element, "plays", where).Select((f, i) => Format(f, $"{where}: field 'plays[{i}]'")).ToList();

        if (plays.Count == 0)
        {
            throw new InvalidDataException($"{where}: field 'plays' must list at least one format");
        }

        var repeated = plays.GroupBy(p => p.Format).FirstOrDefault(g => g.Count() > 1);

        if (repeated is not null)
        {
            throw new InvalidDataException($"{where}: field 'plays' lists '{repeated.Key}' more than once");
        }

        var profile = new DeviceProfile
        {
            Name = name,
            Label = Text(element, "label", where),
            Brand = brand,
            Model = Text(element, "model", where),
            Maker = Text(element, "maker", where),
            Kind = kind,
            Covers = Text(element, "covers", where),
            Sources = sources,
            Plays = plays,
            LosslessTarget = Text(element, "losslessTarget", where),
            LossyTarget = Text(element, "lossyTarget", where),
            MaxChannels = Whole(element, "maxChannels", where) ?? throw Missing(where, "maxChannels"),
            Id3Version = Whole(element, "id3Version", where) ?? throw Missing(where, "id3Version"),
            MaxArtwork = Whole(element, "maxArtwork", where),
            JpegArtworkOnly = Flag(element, "jpegArtworkOnly", where),
        };

        Check(profile, where);
        return profile;
    }

    // what conversion could not keep to: a target it cannot write or the device cannot take, limits on the wrong kind
    // of format, and limits under which no copy could ever be made
    private static void Check(DeviceProfile profile, string where)
    {
        if (profile.MaxChannels < 1)
        {
            throw new InvalidDataException($"{where}: field 'maxChannels' must be 1 or more");
        }

        if (profile.Id3Version is not (3 or 4))
        {
            throw new InvalidDataException($"{where}: field 'id3Version' must be 3 or 4");
        }

        if (profile.MaxArtwork is < 1)
        {
            throw new InvalidDataException($"{where}: field 'maxArtwork' must be a size in pixels, or null for no limit");
        }

        var lossless = profile.Playing(profile.LosslessTarget);

        if (!AudioFormats.Writable.Contains(profile.LosslessTarget) || !AudioFormats.HasDepth(profile.LosslessTarget))
        {
            throw new InvalidDataException($"{where}: field 'losslessTarget' must be a lossless format a copy is written in ({string.Join(", ", AudioFormats.Writable.Where(AudioFormats.HasDepth))}), not '{profile.LosslessTarget}'");
        }

        if (lossless is null)
        {
            throw new InvalidDataException($"{where}: field 'losslessTarget' is '{profile.LosslessTarget}', which is not in its 'plays'");
        }

        if (lossless.BitDepths is not null && !AudioFormats.DepthsOf(lossless.Format).Intersect(lossless.BitDepths).Any())
        {
            throw new InvalidDataException($"{where}: field 'losslessTarget' is '{lossless.Format}', but none of its bit depths ({string.Join(", ", lossless.BitDepths)}) is one a copy is written at ({string.Join(", ", AudioFormats.DepthsOf(lossless.Format))})");
        }

        var lossy = profile.Playing(profile.LossyTarget);

        if (!AudioFormats.Writable.Contains(profile.LossyTarget) || !AudioFormats.IsLossy(profile.LossyTarget))
        {
            throw new InvalidDataException($"{where}: field 'lossyTarget' must be a lossy format a copy is written in ({string.Join(", ", AudioFormats.Writable.Where(AudioFormats.IsLossy))}), not '{profile.LossyTarget}'");
        }

        if (lossy is null)
        {
            throw new InvalidDataException($"{where}: field 'lossyTarget' is '{profile.LossyTarget}', which is not in its 'plays'");
        }

        if (lossy.SampleRates is not null && AudioFormats.RatesOf(lossy.Format) is { } written && !written.Intersect(lossy.SampleRates).Any())
        {
            throw new InvalidDataException($"{where}: field 'lossyTarget' is '{lossy.Format}', but none of its sample rates is one a copy is written at");
        }

        if (lossy.MaxBitrate is int most && most < ConversionRule.LossyBitrates.Min())
        {
            throw new InvalidDataException($"{where}: field 'lossyTarget' is '{lossy.Format}', whose maxBitrate {most} is below the lowest a copy is written at ({ConversionRule.LossyBitrates.Min()} kbps)");
        }
    }

    private static ProfileSource Source(JsonElement element, string where)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{where} must be an object");
        }

        Fields(element, SourceFields, SourceFields, where);

        var url = Text(element, "url", where);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException($"{where}: field 'url' must be an https address, not '{url}'");
        }

        var day = Text(element, "checked", where);

        if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidDataException($"{where}: field 'checked' must be the day it was read, as yyyy-MM-dd, not '{day}'");
        }

        return new ProfileSource(url, Text(element, "title", where), day);
    }

    private static PlayableFormat Format(JsonElement element, string where)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{where} must be an object");
        }

        Fields(element, FormatFields, ["format"], where);

        var format = Text(element, "format", where);

        if (!AudioFormats.Readable.Contains(format))
        {
            throw new InvalidDataException($"{where}: field 'format' is '{format}', which is not a format conversion knows ({string.Join(", ", AudioFormats.Readable)})");
        }

        var rates = Wholes(element, "sampleRates", where);
        var depths = Wholes(element, "bitDepths", where);
        var least = Whole(element, "minBitrate", where);
        var most = Whole(element, "maxBitrate", where);
        var note = element.TryGetProperty("note", out var noted) && noted.ValueKind != JsonValueKind.Null ? Text(element, "note", where) : null;
        var lossy = AudioFormats.IsLossySource(format);

        if (rates is { Count: 0 } || rates?.Any(r => r < 8000) == true)
        {
            throw new InvalidDataException($"{where}: field 'sampleRates' must list rates in Hz (8000 or more), or be left out for no limit");
        }

        if (depths is not null && lossy)
        {
            throw new InvalidDataException($"{where}: field 'bitDepths' does not apply to {format}, which is lossy");
        }

        if (depths is { Count: 0 } || depths?.Any(d => d is < 8 or > 32) == true)
        {
            throw new InvalidDataException($"{where}: field 'bitDepths' must list depths from 8 to 32, or be left out for no limit");
        }

        if ((least is not null || most is not null) && !lossy)
        {
            throw new InvalidDataException($"{where}: fields 'minBitrate' and 'maxBitrate' do not apply to {format}, which is lossless");
        }

        if (least is < 1 || most is < 1 || (least is int low && most is int high && low > high))
        {
            throw new InvalidDataException($"{where}: fields 'minBitrate' and 'maxBitrate' must be kbps above 0, the lowest no more than the highest");
        }

        return new PlayableFormat(format, rates, depths, most, least, note);
    }

    // every field must be one the object may have, and every required one there
    private static void Fields(JsonElement element, IReadOnlyCollection<string> allowed, IReadOnlyCollection<string> required, string where)
    {
        var unknown = element.EnumerateObject().Select(p => p.Name).FirstOrDefault(n => !allowed.Contains(n));

        if (unknown is not null)
        {
            throw new InvalidDataException($"{where}: field '{unknown}' is not one a profile file has ({string.Join(", ", allowed)})");
        }

        var missing = required.FirstOrDefault(r => !element.TryGetProperty(r, out _));

        if (missing is not null)
        {
            throw Missing(where, missing);
        }
    }

    private static InvalidDataException Missing(string where, string field) => new($"{where}: field '{field}' is required");

    private static string Text(JsonElement element, string field, string where)
    {
        var value = element.TryGetProperty(field, out var found) ? found : throw Missing(where, field);

        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"{where}: field '{field}' must be text, not empty");
        }

        return value.GetString();
    }

    private static bool Flag(JsonElement element, string field, string where)
    {
        var value = element.TryGetProperty(field, out var found) ? found : throw Missing(where, field);

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException($"{where}: field '{field}' must be true or false"),
        };
    }

    private static int? Whole(JsonElement element, string field, string where)
    {
        if (!element.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new InvalidDataException($"{where}: field '{field}' must be a whole number, or null");
    }

    private static IReadOnlyList<int> Wholes(JsonElement element, string field, string where)
    {
        if (!element.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out _)))
        {
            throw new InvalidDataException($"{where}: field '{field}' must be a list of whole numbers, or null");
        }

        var numbers = value.EnumerateArray().Select(v => v.GetInt32()).ToList();

        if (numbers.Distinct().Count() != numbers.Count)
        {
            throw new InvalidDataException($"{where}: field '{field}' lists a value more than once");
        }

        return numbers;
    }

    private static List<JsonElement> List(JsonElement element, string field, string where)
    {
        var value = element.TryGetProperty(field, out var found) ? found : throw Missing(where, field);

        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().ToList()
            : throw new InvalidDataException($"{where}: field '{field}' must be a list");
    }
}
