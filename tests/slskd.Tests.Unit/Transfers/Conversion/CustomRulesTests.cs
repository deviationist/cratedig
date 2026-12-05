// <copyright file="CustomRulesTests.cs" company="Robert S.">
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
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using slskd.Configuration;
using slskd.Transfers.Conversion;
using Xunit;
using static slskd.Options.TransfersOptions;

/// <summary>
///     The custom target as rules: read from slskd.yml, from the environment's one line, and from the older single
///     rule; checked, a source format in one rule only; and the decision taking each file's own rule.
/// </summary>
public class CustomRulesTests
{
    // a DJ's rules: FLAC and WAV to AIFF at no more than 24 bits, an M4A of AAC to MP3, an M4A of ALAC apart
    private const string DjLine = "flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256; alac to aiff";

    [Fact]
    public void Rules_are_read_from_a_list_in_slskd_yml()
    {
        var options = FromYaml("""
            transfers:
              conversion:
                enabled: true
                bitrate: 320
                custom:
                  rules:
                    - from: [flac, wav]
                      format: aiff
                      bit_depth: 24
                    - from: [aac]
                      format: mp3
                      bitrate: 256
                    - from: [alac]
                      format: aiff
                      sample_rate: 48000
            """);

        var conversion = options.Transfers.Conversion;
        Assert.Empty(Validate(conversion.Custom));
        Assert.Equal(3, conversion.Custom.Rules.Length);

        var rules = conversion.RulesInEffect;
        Assert.Equal(["flac", "wav"], rules[0].From);
        Assert.Equal("aiff", rules[0].Format);
        Assert.Equal(24, rules[0].BitDepth);
        Assert.Null(rules[0].Bitrate);
        Assert.Equal(["aac"], rules[1].From);
        Assert.Equal("mp3", rules[1].Format);
        Assert.Equal(256, rules[1].Bitrate);
        Assert.Equal(48000, rules[2].SampleRate);

        // the single rule's keys keep their defaults and are not used
        Assert.Equal(["flac"], conversion.Custom.FromInEffect);
    }

    [Fact]
    public void Rules_are_read_from_the_environment_on_one_line()
    {
        const string prefix = "CUSTOM_RULES_TEST_";
        Environment.SetEnvironmentVariable(prefix + "CONVERSION_RULES", DjLine);

        try
        {
            var options = new slskd.Options();
            new ConfigurationBuilder()
                .AddEnvironmentVariables(typeof(slskd.Options), prefix)
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            var conversion = options.Transfers.Conversion;
            Assert.Equal(DjLine, conversion.Custom.RulesLine);
            Assert.Empty(Validate(conversion.Custom));

            var rules = conversion.RulesInEffect;
            Assert.Equal(3, rules.Length);
            Assert.Equal(["flac", "wav"], rules[0].From);
            Assert.Equal(24, rules[0].BitDepth);
            Assert.Equal("mp3", rules[1].Format);
            Assert.Equal(256, rules[1].Bitrate);
            Assert.Equal(["alac"], rules[2].From);
            Assert.Null(rules[2].BitDepth);
        }
        finally
        {
            Environment.SetEnvironmentVariable(prefix + "CONVERSION_RULES", null);
        }
    }

    [Fact]
    public void A_list_in_slskd_yml_wins_over_the_line_and_the_line_over_the_single_rule()
    {
        var list = new ConversionCustomOptions
        {
            Rules = [new ConversionRuleOptions { From = ["wav"], Format = "flac" }],
            RulesLine = "flac to mp3",
            Format = "alac",
        };
        Assert.Equal("flac", Assert.Single(CustomRules.InEffect(list, 320)).Format);

        var line = new ConversionCustomOptions { RulesLine = "flac to mp3", Format = "alac" };
        var rule = Assert.Single(CustomRules.InEffect(line, 192));
        Assert.Equal("mp3", rule.Format);
        Assert.Equal(192, rule.Bitrate);

        Assert.Empty(CustomRules.InEffect(new ConversionCustomOptions { RulesLine = "none" }, 320));
    }

    [Fact]
    public void The_line_is_read_strictly()
    {
        var rules = CustomRules.Parse("  FLAC , Wav to AIFF  bit_depth = 16 sample_rate=48000 ;aac to mp3 bitrate=128", out var problem);
        Assert.Null(problem);
        Assert.Equal(2, rules.Length);
        Assert.Equal(["flac", "wav"], rules[0].From);
        Assert.Equal("aiff", rules[0].Format);
        Assert.Equal(16, rules[0].BitDepth);
        Assert.Equal(48000, rules[0].SampleRate);
        Assert.Equal(128, rules[1].Bitrate);

        Assert.Empty(CustomRules.Parse("none", out problem));
        Assert.Null(problem);

        foreach (var (line, words) in new[]
        {
            ("flac to aiff;", "rule 2 is empty"),
            ("flac to aiff;;wav to flac", "rule 2 is empty"),
            ("flac aiff", "rule 1, 'flac aiff', is not written as <formats> to <format>"),
            ("flac wav to aiff", "is not written as"),
            ("flac to aiff depth=24", "rule 1 has 'depth', which is not one of sample_rate, bit_depth, bitrate"),
            ("flac to aiff bit_depth=24 bit_depth=16", "rule 1 has bit_depth twice"),
            ("aac to mp3 bitrate=256k", "rule 1 has bitrate=256k, which is not a whole number"),
            ("flac to aiff bit_depth=-24", "not a whole number"),
            ("   ", "it is empty; write none for no rules"),
        })
        {
            Assert.Null(CustomRules.Parse(line, out problem));
            Assert.Contains(words, problem);
        }
    }

    [Fact]
    public void A_line_that_cannot_be_read_is_refused_with_its_variable_named()
    {
        var problems = Validate(new ConversionCustomOptions { RulesLine = "flac to aiff bit_depth=24 sample_rate" });
        Assert.Contains(problems, p => p.StartsWith("The RulesLine field (SLSKD_CONVERSION_RULES, --conversion-rules) cannot be read: rule 1"));
    }

    [Fact]
    public void A_lossy_type_in_a_rule_to_a_lossless_format_is_refused()
    {
        var problems = Validate(new ConversionCustomOptions
        {
            Rules =
            [
                new ConversionRuleOptions { From = ["flac", "mp3", "aac"], Format = "aiff" },
                new ConversionRuleOptions { From = ["ogg"], Format = "mp3" },
            ],
        });

        Assert.Contains(
            "Rule 1 of the Rules field (flac, mp3, aac to aiff): mp3, aac are lossy and cannot become aiff, which is lossless; convert lossy types to mp3 or aac, or leave them",
            problems);
        Assert.Single(problems);

        // lossy to lossy, and lossless to lossy, are rules like any other
        Assert.Empty(Validate(new ConversionCustomOptions { RulesLine = "mp3,ogg,opus,wma to aac; flac to mp3" }));
        Assert.Contains(
            "Rule 1 of the RulesLine field (opus to flac): opus is lossy and cannot become flac, which is lossless; convert lossy types to mp3 or aac, or leave them",
            Validate(new ConversionCustomOptions { RulesLine = "opus to flac" }));
    }

    [Fact]
    public void A_source_format_in_two_rules_is_refused_naming_it_and_both_rules()
    {
        var yaml = Validate(new ConversionCustomOptions
        {
            Rules =
            [
                new ConversionRuleOptions { From = ["flac", "wav"], Format = "aiff" },
                new ConversionRuleOptions { From = ["aac"], Format = "mp3" },
                new ConversionRuleOptions { From = ["flac"], Format = "mp3" },
            ],
        });
        Assert.Contains("The Rules field puts 'flac' in rule 1 (flac, wav to aiff) and in rule 3 (flac to mp3); a source format may be in one rule only", yaml);

        var line = Validate(new ConversionCustomOptions { RulesLine = "flac,wav to aiff; wav to flac" });
        Assert.Contains("The RulesLine field puts 'wav' in rule 1 (flac, wav to aiff) and in rule 2 (wav to flac); a source format may be in one rule only", line);

        Assert.Contains(
            "Rule 1 of the RulesLine field (flac, flac to aiff): The From field names 'flac' twice",
            Validate(new ConversionCustomOptions { RulesLine = "flac,flac to aiff" }));
    }

    [Fact]
    public void Each_rule_is_checked_as_the_single_rule_is_and_its_bitrate_besides()
    {
        var problems = Validate(new ConversionCustomOptions
        {
            RulesLine = "flac to opus; wav to mp3 sample_rate=96000; aiff to flac bit_depth=32; alac to aiff bitrate=256; aac to mp3 bitrate=500; m4a to aiff",
        });

        Assert.Contains("Rule 1 of the RulesLine field (flac to opus): The Format field must be one of aiff, wav, flac, alac, mp3, aac", problems);
        Assert.Contains("Rule 2 of the RulesLine field (wav to mp3): The SampleRate field must be one of 32000, 44100, 48000 for mp3, or unset", problems);
        Assert.Contains("Rule 3 of the RulesLine field (aiff to flac): The BitDepth field must be one of 16, 24 for flac, or unset", problems);
        Assert.Contains("Rule 4 of the RulesLine field (alac to aiff): The Bitrate field does not apply to aiff, which is lossless; leave it unset", problems);
        Assert.Contains("Rule 5 of the RulesLine field (aac to mp3): The Bitrate field must be from 96 to 320 kbps", problems);
        Assert.Contains(problems, p => p.StartsWith("Rule 6 of the RulesLine field (m4a to aiff): The From field contains 'm4a'"));

        Assert.Contains(
            "Rule 1 of the Rules field ( to aiff): The From field must name at least one format",
            Validate(new ConversionCustomOptions { Rules = [new ConversionRuleOptions { Format = "aiff" }] }));
    }

    [Fact]
    public void The_older_single_rule_is_read_as_one_rule()
    {
        var conversion = new ConversionOptions
        {
            Bitrate = 256,
            Custom = new ConversionCustomOptions { Format = "mp3", From = ["flac", "wav"], SampleRate = 44100 },
        };

        var rule = Assert.Single(conversion.RulesInEffect);
        Assert.Equal(["flac", "wav"], rule.From);
        Assert.Equal("mp3", rule.Format);
        Assert.Equal(44100, rule.SampleRate);
        Assert.Equal(256, rule.Bitrate);

        // and the defaults are the one rule they always were: FLAC to AIFF
        var defaults = Assert.Single(new ConversionOptions().RulesInEffect);
        Assert.Equal(["flac"], defaults.From);
        Assert.Equal("aiff", defaults.Format);
        Assert.Null(defaults.BitDepth);
        Assert.Null(defaults.Bitrate);
        Assert.Empty(Validate(new ConversionCustomOptions()));
    }

    [Fact]
    public void The_older_environment_variables_still_make_the_one_rule()
    {
        const string prefix = "CUSTOM_RULES_OLD_TEST_";
        var values = new Dictionary<string, string> { ["CONVERSION_FORMAT"] = "mp3", ["CONVERSION_BITRATE"] = "192" };

        foreach (var (name, value) in values)
        {
            Environment.SetEnvironmentVariable(prefix + name, value);
        }

        try
        {
            var options = new slskd.Options();
            new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddEnvironmentVariables(typeof(slskd.Options), prefix)
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            var rule = Assert.Single(options.Transfers.Conversion.RulesInEffect);
            Assert.Equal(["flac"], rule.From);
            Assert.Equal("mp3", rule.Format);
            Assert.Equal(192, rule.Bitrate);

            var plan = ConversionRule.Decide(Lossless(AudioFormats.Flac, "flac", 44100, 16), ConversionTarget.Of(options.Transfers.Conversion));
            Assert.Equal(AudioFormats.Mp3, plan.Format);
            Assert.Equal(192, plan.Bitrate);
        }
        finally
        {
            foreach (var name in values.Keys)
            {
                Environment.SetEnvironmentVariable(prefix + name, null);
            }
        }
    }

    [Fact]
    public void Each_file_is_converted_by_the_rule_for_its_format()
    {
        var target = ConversionTarget.Of(new ConversionOptions
        {
            Enabled = true,
            Custom = new ConversionCustomOptions { RulesLine = "flac,wav to aiff bit_depth=16; aac to mp3 bitrate=256; alac to wav sample_rate=48000" },
        });

        // FLAC and WAV share a rule: AIFF, no deeper than 16 bits
        var flac = ConversionRule.Decide(Lossless(AudioFormats.Flac, "flac", 96000, 24), target);
        Assert.Equal(ConversionOutcomes.Convert, flac.Outcome);
        Assert.Equal(AudioFormats.Aiff, flac.Format);
        Assert.Equal(16, flac.BitDepth);
        Assert.Equal(96000, flac.SampleRate);

        var wav = ConversionRule.Decide(Lossless(AudioFormats.Wav, "pcm_s24le", 48000, 24), target);
        Assert.Equal(AudioFormats.Aiff, wav.Format);
        Assert.Equal(16, wav.BitDepth);

        // an M4A of AAC becomes an MP3 at no more than the rule's bitrate
        var aac = ConversionRule.Decide(Lossy(AudioFormats.Aac, "aac", 44100, 320), target);
        Assert.Equal(ConversionOutcomes.Convert, aac.Outcome);
        Assert.Equal(AudioFormats.Mp3, aac.Format);
        Assert.Equal(256, aac.Bitrate);

        // an M4A of ALAC has a rule of its own
        var alac = ConversionRule.Decide(Lossless(AudioFormats.Alac, "alac", 96000, 24), target);
        Assert.Equal(AudioFormats.Wav, alac.Format);
        Assert.Equal(48000, alac.SampleRate);
        Assert.Equal(24, alac.BitDepth);

        // a format in no rule is left as it is
        var mp3 = ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 44100, 320), target);
        Assert.Equal(ConversionOutcomes.Leave, mp3.Outcome);
        Assert.Equal("MP3 is not one of the formats conversion applies to", mp3.Reason);
        Assert.Equal(ConversionOutcomes.Leave, ConversionRule.Decide(Lossy(AudioFormats.Ogg, "vorbis", 44100, 192), target).Outcome);
    }

    [Fact]
    public void Never_upwards_holds_inside_a_rule()
    {
        var target = ConversionTarget.Of(new ConversionOptions
        {
            Custom = new ConversionCustomOptions
            {
                Rules =
                [
                    new ConversionRuleOptions { From = ["wav"], Format = "aiff", BitDepth = 24, SampleRate = 96000 },
                    new ConversionRuleOptions { From = ["aac"], Format = "mp3", Bitrate = 320 },
                    new ConversionRuleOptions { From = ["mp3"], Format = "flac" },
                ],
            },
        });

        // a ceiling above the file keeps the file's own: never raised to 24-bit or 96 kHz
        var wav = ConversionRule.Decide(Lossless(AudioFormats.Wav, "pcm_s16le", 44100, 16), target);
        Assert.Equal(ConversionOutcomes.Convert, wav.Outcome);
        Assert.Equal(16, wav.BitDepth);
        Assert.Equal(44100, wav.SampleRate);

        // a lossy copy of a lossy file is never above the file's own bitrate
        var aac = ConversionRule.Decide(Lossy(AudioFormats.Aac, "aac", 44100, 192), target);
        Assert.Equal(192, aac.Bitrate);

        // and a lossy file never becomes a lossless format, whatever its rule says
        var mp3 = ConversionRule.Decide(Lossy(AudioFormats.Mp3, "mp3", 44100, 320), target);
        Assert.Equal(ConversionOutcomes.Refuse, mp3.Outcome);
        Assert.Equal("MP3 is lossy, and a FLAC made from it would pass for lossless", mp3.Reason);
    }

    [Fact]
    public void A_format_asked_for_with_one_request_applies_to_every_file_whatever_the_rules()
    {
        var options = new ConversionOptions { Enabled = true, Custom = new ConversionCustomOptions { RulesLine = "flac to aiff" } };
        var target = ConversionTarget.FromRequest(new ConversionTargetRequest { Format = "wav" }, options, out var problem);

        Assert.Null(problem);
        Assert.Null(target.Rules);
        Assert.Equal(AudioFormats.Wav, ConversionRule.Decide(Lossless(AudioFormats.Aiff, "pcm_s16be", 44100, 16), target).Format);
        Assert.Equal(AudioFormats.Wav, ConversionRule.Decide(Lossless(AudioFormats.Flac, "flac", 44100, 16), target).Format);
    }

    private static slskd.Options FromYaml(string yaml)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cratedig-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            File.WriteAllText(Path.Combine(folder, "slskd.yml"), yaml);

            var options = new slskd.Options();
            new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddYamlFile(path: "slskd.yml", targetType: typeof(slskd.Options), optional: false, provider: new PhysicalFileProvider(folder))
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            return options;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static List<string> Validate(object options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results.Select(r => r.ErrorMessage).ToList();
    }

    private static SourceAudio Lossy(string format, string codec, int rate, int? kbps)
        => new() { Format = format, Codec = codec, Lossless = false, SampleRate = rate, Channels = 2, Bitrate = kbps, Duration = 300 };

    private static SourceAudio Lossless(string format, string codec, int rate, int? depth)
        => new() { Format = format, Codec = codec, Lossless = true, SampleRate = rate, BitDepth = depth, Channels = 2, Duration = 300 };
}
