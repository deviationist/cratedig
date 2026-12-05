// <copyright file="DeviceProfilesFileTests.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using slskd.Transfers.Conversion;
using Xunit;

/// <summary>
///     The profiles file: that the one built in loads and passes every check, and that a file with each kind of mistake
///     is refused with a message naming the profile and field.
/// </summary>
public class DeviceProfilesFileTests
{
    [Fact]
    public void The_built_in_file_loads_and_every_profile_in_it_passes_the_checks()
    {
        using var stream = typeof(DeviceProfiles).Assembly.GetManifestResourceStream(DeviceProfiles.ResourceName);
        Assert.NotNull(stream);

        var json = new StreamReader(stream).ReadToEnd();
        var count = JsonNode.Parse(json)["profiles"].AsArray().Count;

        // loading checks every profile, and throws at the first that fails
        var loaded = DeviceProfiles.Load(json);

        Assert.Equal(count, loaded.Count);
        Assert.Equal(loaded.Select(p => p.Name), DeviceProfiles.All.Select(p => p.Name));
        Assert.True(count >= 20);
    }

    [Fact]
    public void A_minimal_profile_loads_with_what_it_says()
    {
        var profile = Assert.Single(DeviceProfiles.Load(File(Valid())));

        Assert.Equal("acme-player", profile.Name);
        Assert.Equal("Acme", profile.Brand);
        Assert.Equal("Player", profile.Model);
        Assert.Equal(DeviceKinds.Hardware, profile.Kind);
        Assert.Equal("https://example.com/manual.pdf", profile.Source);
        Assert.Equal(new[] { 44100, 48000 }, profile.Playing(AudioFormats.Aiff).SampleRates);
        Assert.Equal(32, profile.Playing(AudioFormats.Mp3).MinBitrate);
        Assert.Null(profile.Playing(AudioFormats.Mp3).SampleRates);
        Assert.Null(profile.MaxArtwork);
    }

    [Fact]
    public void Profiles_are_sorted_by_label_whatever_their_order_in_the_file()
    {
        var b = Valid();
        b["name"] = "b-player";
        b["label"] = "beta Player";
        var a = Valid();
        a["name"] = "a-player";
        a["label"] = "Alpha Player";
        var c = Valid();
        c["name"] = "c-player";
        c["label"] = "Charlie Player";

        var loaded = DeviceProfiles.Load(File(c, b, a));

        Assert.Equal(new[] { "Alpha Player", "beta Player", "Charlie Player" }, loaded.Select(p => p.Label));
    }

    [Theory]
    // unknown fields
    [InlineData("colour", "\"red\"", "Device profile 'acme-player': field 'colour' is not one")]
    [InlineData("plays[0].maxRate", "96000", "Device profile 'acme-player': field 'plays[0]': field 'maxRate' is not one")]
    [InlineData("sources[0].date", "\"2026-12-05\"", "Device profile 'acme-player': field 'sources[0]': field 'date' is not one")]
    // missing required fields
    [InlineData("-label", null, "Device profile 'acme-player': field 'label' is required")]
    [InlineData("-lossyTarget", null, "Device profile 'acme-player': field 'lossyTarget' is required")]
    [InlineData("-sources[0].checked", null, "Device profile 'acme-player': field 'sources[0]': field 'checked' is required")]
    [InlineData("-plays[0].format", null, "Device profile 'acme-player': field 'plays[0]': field 'format' is required")]
    [InlineData("-name", null, "Device profile 1: field 'name' is required")]
    [InlineData("-brand", null, "Device profile 'acme-player': field 'brand' is required")]
    [InlineData("-model", null, "Device profile 'acme-player': field 'model' is required")]
    [InlineData("brand", "\"\"", "Device profile 'acme-player': field 'brand' must be text, not empty")]
    [InlineData("model", "\"  \"", "Device profile 'acme-player': field 'model' must be text, not empty")]
    [InlineData("brand", "null", "Device profile 'acme-player': field 'brand' must be text, not empty")]
    // values it does not know
    [InlineData("plays[0].format", "\"mp4a\"", "Device profile 'acme-player': field 'plays[0]': field 'format' is 'mp4a', which is not a format")]
    [InlineData("brand", "\"software\"", "Device profile 'acme-player': field 'brand' is 'software', which only software profiles use")]
    [InlineData("kind", "\"firmware\"", "Device profile 'acme-player': field 'kind' must be 'hardware' or 'software'")]
    [InlineData("name", "\"Acme Player\"", "Device profile 'Acme Player': field 'name' must be lowercase")]
    [InlineData("sources[0].url", "\"http://example.com/manual.pdf\"", "Device profile 'acme-player': field 'sources[0]': field 'url' must be an https address")]
    [InlineData("sources[0].checked", "\"5 December 2026\"", "Device profile 'acme-player': field 'sources[0]': field 'checked' must be the day it was read")]
    [InlineData("sources", "[]", "Device profile 'acme-player': field 'sources' must name at least one")]
    [InlineData("maxChannels", "\"two\"", "Device profile 'acme-player': field 'maxChannels' must be a whole number")]
    // limits conversion cannot keep to
    [InlineData("plays[1].bitDepths", "[16, 24]", "Device profile 'acme-player': field 'plays[1]': field 'bitDepths' does not apply to mp3")]
    [InlineData("plays[0].maxBitrate", "320", "Device profile 'acme-player': field 'plays[0]': fields 'minBitrate' and 'maxBitrate' do not apply to aiff")]
    [InlineData("plays[1].minBitrate", "400", "Device profile 'acme-player': field 'plays[1]': fields 'minBitrate' and 'maxBitrate' must be kbps above 0")]
    [InlineData("plays[0].sampleRates", "[]", "Device profile 'acme-player': field 'plays[0]': field 'sampleRates' must list rates")]
    [InlineData("plays[0].bitDepths", "[16, 64]", "Device profile 'acme-player': field 'plays[0]': field 'bitDepths' must list depths from 8 to 32")]
    [InlineData("plays[0].bitDepths", "[8]", "Device profile 'acme-player': field 'losslessTarget' is 'aiff', but none of its bit depths (8) is one a copy is written at")]
    [InlineData("losslessTarget", "\"ape\"", "Device profile 'acme-player': field 'losslessTarget' must be a lossless format a copy is written in")]
    [InlineData("losslessTarget", "\"flac\"", "Device profile 'acme-player': field 'losslessTarget' is 'flac', which is not in its 'plays'")]
    [InlineData("lossyTarget", "\"aiff\"", "Device profile 'acme-player': field 'lossyTarget' must be a lossy format a copy is written in")]
    [InlineData("plays[1]", "{\"format\": \"mp3\", \"maxBitrate\": 16}", "Device profile 'acme-player': field 'lossyTarget' is 'mp3', whose maxBitrate 16 is below the lowest")]
    [InlineData("plays[1].sampleRates", "[22050]", "Device profile 'acme-player': field 'lossyTarget' is 'mp3', but none of its sample rates is one a copy is written at")]
    [InlineData("id3Version", "2", "Device profile 'acme-player': field 'id3Version' must be 3 or 4")]
    public void A_file_with_a_mistake_is_refused_naming_the_profile_and_field(string path, string value, string expected)
    {
        var profile = Valid();
        Set(profile, path, value);

        var ex = Assert.Throws<InvalidDataException>(() => DeviceProfiles.Load(File(profile)));

        Assert.StartsWith(expected, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_software_profile_under_a_hardware_brand_is_refused()
    {
        var profile = Valid();
        profile["kind"] = DeviceKinds.Software;

        var ex = Assert.Throws<InvalidDataException>(() => DeviceProfiles.Load(File(profile)));

        Assert.Equal("Device profile 'acme-player': field 'brand' must be 'Software' for a software profile, not 'Acme'", ex.Message);
    }

    [Fact]
    public void A_name_used_twice_is_refused()
    {
        var other = Valid();
        other["label"] = "Acme Player Two";

        var ex = Assert.Throws<InvalidDataException>(() => DeviceProfiles.Load(File(Valid(), other)));

        Assert.Equal("Device profile 'acme-player': field 'name' is used by another profile", ex.Message);
    }

    [Fact]
    public void A_format_listed_twice_is_refused()
    {
        var profile = Valid();
        profile["plays"].AsArray().Add(JsonNode.Parse("{\"format\": \"mp3\"}"));

        var ex = Assert.Throws<InvalidDataException>(() => DeviceProfiles.Load(File(profile)));

        Assert.Equal("Device profile 'acme-player': field 'plays' lists 'mp3' more than once", ex.Message);
    }

    [Theory]
    [InlineData("not json", "Device profiles: not valid JSON")]
    [InlineData("[]", "Device profiles: the file must be an object")]
    [InlineData("{\"profiles\": []}", "Device profiles: 'profiles' must be a list of at least one profile")]
    [InlineData("{\"profiles\": [], \"extra\": 1}", "Device profiles: the file: field 'extra' is not one")]
    public void A_file_that_is_not_a_profiles_file_is_refused(string json, string expected)
    {
        var ex = Assert.Throws<InvalidDataException>(() => DeviceProfiles.Load(json));

        Assert.StartsWith(expected, ex.Message, StringComparison.Ordinal);
    }

    private static JsonObject Valid() => JsonNode.Parse("""
        {
          "name": "acme-player",
          "label": "Acme Player",
          "brand": "Acme",
          "model": "Player",
          "maker": "Acme",
          "kind": "hardware",
          "covers": "Acme Player, per its manual",
          "sources": [{"url": "https://example.com/manual.pdf", "title": "Acme Player manual, page 1", "checked": "2026-12-05"}],
          "plays": [
            {"format": "aiff", "sampleRates": [44100, 48000], "bitDepths": [16, 24]},
            {"format": "mp3", "minBitrate": 32, "maxBitrate": 320}
          ],
          "losslessTarget": "aiff",
          "lossyTarget": "mp3",
          "maxChannels": 2,
          "id3Version": 3,
          "maxArtwork": null,
          "jpegArtworkOnly": false
        }
        """).AsObject();

    private static string File(params JsonObject[] profiles)
        => new JsonObject { ["profiles"] = new JsonArray(profiles.Select(p => p.DeepClone()).ToArray()) }.ToJsonString();

    // sets the field at a path such as "plays[0].format" to a JSON value, or removes it where the path starts with "-"
    private static void Set(JsonObject profile, string path, string value)
    {
        var parts = path.TrimStart('-').Split('.');
        JsonNode node = profile;

        foreach (var part in parts[..^1])
        {
            var bracket = part.IndexOf('[', StringComparison.Ordinal);
            node = bracket < 0 ? node[part] : node[part[..bracket]][int.Parse(part[(bracket + 1)..^1])];
        }

        // a whole list entry, as "plays[1]"
        if (parts[^1].IndexOf('[', StringComparison.Ordinal) is var at and > 0)
        {
            node[parts[^1][..at]][int.Parse(parts[^1][(at + 1)..^1])] = JsonNode.Parse(value);
            return;
        }

        if (path.StartsWith('-'))
        {
            node.AsObject().Remove(parts[^1]);
        }
        else
        {
            node.AsObject()[parts[^1]] = JsonNode.Parse(value);
        }
    }
}
