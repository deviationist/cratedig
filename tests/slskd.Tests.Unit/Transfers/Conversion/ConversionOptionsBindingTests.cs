// <copyright file="ConversionOptionsBindingTests.cs" company="Robert S.">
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
using Xunit;
using static slskd.Options.TransfersOptions;

/// <summary>
///     Each conversion option read from where docs/config.md says it can be set -- slskd.yml, its environment variable and
///     its command-line argument -- and what validation says of a bad value once it has been read.
/// </summary>
public class ConversionOptionsBindingTests
{
    private const string Prefix = "CONVERSION_BINDING_TEST_";

    private static readonly string Copies = Path.Combine(Path.GetTempPath(), "conversion-binding-copies");

    [Fact]
    public void Every_option_with_a_key_in_the_yaml_file_is_read_from_it()
    {
        var conversion = FromYaml($"""
            transfers:
              conversion:
                enabled: true
                on_completion: true
                target: pioneer-cdj-3000
                bitrate: 256
                tags: false
                artwork: false
                destination: folder
                directory: {Copies}
                original: remove
            """);

        Assert.True(conversion.Enabled);
        Assert.True(conversion.OnCompletion);
        Assert.Equal("pioneer-cdj-3000", conversion.Target);
        Assert.Equal(256, conversion.Bitrate);
        Assert.False(conversion.Tags);
        Assert.False(conversion.Artwork);
        Assert.Equal("folder", conversion.Destination);
        Assert.Equal(Copies, conversion.Directory);
        Assert.Equal("remove", conversion.Original);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void The_single_rules_keys_are_read_from_the_yaml_file()
    {
        var conversion = FromYaml("""
            transfers:
              conversion:
                bitrate: 192
                custom:
                  format: flac
                  from: [wav, aiff]
                  sample_rate: 48000
                  bit_depth: 24
            """);

        Assert.Equal("flac", conversion.Custom.Format);
        Assert.Equal(48000, conversion.Custom.SampleRate);
        Assert.Equal(24, conversion.Custom.BitDepth);
        Assert.Empty(Validate(conversion));

        Assert.Equal("flac", Assert.Single(conversion.RulesInEffect).Format);
    }

    [Fact]
    public void The_single_rules_from_in_the_yaml_file_replaces_the_default_rather_than_adding_to_it()
    {
        var conversion = FromYaml("""
            transfers:
              conversion:
                custom:
                  from: [wav, aiff]
            """);

        Assert.Equal(["wav", "aiff"], conversion.Custom.From);
        Assert.Equal(["wav", "aiff"], Assert.Single(conversion.RulesInEffect).From);
    }

    [Fact]
    public void A_list_of_rules_is_read_from_the_yaml_file_key_by_key()
    {
        var conversion = FromYaml("""
            transfers:
              conversion:
                custom:
                  rules:
                    - from: [flac, wav]
                      format: aiff
                      bit_depth: 24
                      sample_rate: 96000
                    - from: [aac]
                      format: mp3
                      bitrate: 256
            """);

        var rules = conversion.Custom.Rules;
        Assert.Equal(2, rules.Length);
        Assert.Equal(["flac", "wav"], rules[0].From);
        Assert.Equal("aiff", rules[0].Format);
        Assert.Equal(24, rules[0].BitDepth);
        Assert.Equal(96000, rules[0].SampleRate);
        Assert.Null(rules[0].Bitrate);
        Assert.Equal(["aac"], rules[1].From);
        Assert.Equal("mp3", rules[1].Format);
        Assert.Equal(256, rules[1].Bitrate);
        Assert.Null(rules[1].BitDepth);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void The_rules_on_one_line_are_read_from_the_yaml_file()
    {
        var conversion = FromYaml("""
            transfers:
              conversion:
                custom:
                  rules_line: "flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256"
            """);

        Assert.Equal("flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256", conversion.Custom.RulesLine);
        Assert.Equal(2, conversion.RulesInEffect.Length);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void Every_option_with_an_environment_variable_is_read_from_it()
    {
        var conversion = FromEnvironment(new()
        {
            ["CONVERSION"] = "true",
            ["CONVERSION_ON_COMPLETION"] = "true",
            ["CONVERSION_TARGET"] = "serato-dj-pro",
            ["CONVERSION_FORMAT"] = "wav",
            ["CONVERSION_BITRATE"] = "224",
            ["CONVERSION_TAGS"] = "false",
            ["CONVERSION_ARTWORK"] = "false",
            ["CONVERSION_DESTINATION"] = "folder",
            ["CONVERSION_DIR"] = Copies,
            ["CONVERSION_ORIGINAL"] = "remove",
        });

        Assert.True(conversion.Enabled);
        Assert.True(conversion.OnCompletion);
        Assert.Equal("serato-dj-pro", conversion.Target);
        Assert.Equal("wav", conversion.Custom.Format);
        Assert.Equal(224, conversion.Bitrate);
        Assert.False(conversion.Tags);
        Assert.False(conversion.Artwork);
        Assert.Equal("folder", conversion.Destination);
        Assert.Equal(Copies, conversion.Directory);
        Assert.Equal("remove", conversion.Original);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void The_rules_on_one_line_are_read_from_their_environment_variable()
    {
        var conversion = FromEnvironment(new() { ["CONVERSION_RULES"] = "flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256" });

        Assert.Equal("flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256", conversion.Custom.RulesLine);

        var rules = conversion.RulesInEffect;
        Assert.Equal(2, rules.Length);
        Assert.Equal(["flac", "wav"], rules[0].From);
        Assert.Equal(24, rules[0].BitDepth);
        Assert.Equal(["aac"], rules[1].From);
        Assert.Equal(256, rules[1].Bitrate);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void None_is_read_from_the_environment_as_no_rules_at_all()
    {
        var conversion = FromEnvironment(new() { ["CONVERSION_RULES"] = "none" });

        Assert.Empty(conversion.RulesInEffect);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void Every_option_with_a_command_line_argument_is_read_from_it()
    {
        var conversion = FromCommandLine($"--conversion --conversion-on-completion --conversion-target pioneer-xdj-rx2 --conversion-format wav --conversion-bitrate 160 --conversion-tags false --conversion-artwork false --conversion-destination folder --conversion-dir \"{Copies}\" --conversion-original remove");

        Assert.True(conversion.Enabled);
        Assert.True(conversion.OnCompletion);
        Assert.Equal("pioneer-xdj-rx2", conversion.Target);
        Assert.Equal("wav", conversion.Custom.Format);
        Assert.Equal(160, conversion.Bitrate);
        Assert.False(conversion.Tags);
        Assert.False(conversion.Artwork);
        Assert.Equal("folder", conversion.Destination);
        Assert.Equal(Copies, conversion.Directory);
        Assert.Equal("remove", conversion.Original);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void The_rules_on_one_line_are_read_from_their_command_line_argument()
    {
        var conversion = FromCommandLine("--conversion --conversion-rules \"flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256\"");

        Assert.Equal("flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256", conversion.Custom.RulesLine);
        Assert.Equal(2, conversion.RulesInEffect.Length);
        Assert.Empty(Validate(conversion));
    }

    [Fact]
    public void The_command_line_wins_over_the_environment_and_the_environment_over_the_defaults()
    {
        var conversion = FromEnvironment(new() { ["CONVERSION"] = "true", ["CONVERSION_ORIGINAL"] = "remove", ["CONVERSION_BITRATE"] = "224" }, "--conversion-original replace --conversion-bitrate 128");

        Assert.True(conversion.Enabled);
        Assert.Equal("replace", conversion.Original);
        Assert.Equal(128, conversion.Bitrate);
        Assert.True(conversion.Tags);
    }

    [Fact]
    public void With_nothing_set_the_conversion_is_off_and_convert_for_the_defaults()
    {
        var conversion = FromEnvironment(new());

        Assert.False(conversion.Enabled);
        Assert.False(conversion.OnCompletion);
        Assert.Equal("custom", conversion.Target);
        Assert.Equal(320, conversion.Bitrate);
        Assert.True(conversion.Tags);
        Assert.True(conversion.Artwork);
        Assert.Equal("beside", conversion.Destination);
        Assert.Null(conversion.Directory);
        Assert.Equal("keep", conversion.Original);
        Assert.Null(conversion.Custom.Rules);
        Assert.Null(conversion.Custom.RulesLine);
        Assert.Empty(Validate(conversion));

        var rule = Assert.Single(conversion.RulesInEffect);
        Assert.Equal(["flac"], rule.From);
        Assert.Equal("aiff", rule.Format);
    }

    [Fact]
    public void A_list_in_the_yaml_file_wins_over_the_line_in_the_environment_and_the_line_over_the_single_rules_keys()
    {
        var listed = FromYaml("""
            transfers:
              conversion:
                custom:
                  format: wav
                  rules:
                    - from: [flac]
                      format: mp3
            """);
        var lined = FromEnvironment(new() { ["CONVERSION_RULES"] = "aiff to flac", ["CONVERSION_FORMAT"] = "wav" });

        Assert.Equal("mp3", Assert.Single(listed.RulesInEffect).Format);
        Assert.Equal("flac", Assert.Single(lined.RulesInEffect).Format);
        Assert.Equal(["aiff"], Assert.Single(lined.RulesInEffect).From);
    }

    [Theory]
    [InlineData(95)]
    [InlineData(321)]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_bitrate_outside_96_to_320_is_refused(int bitrate)
    {
        var conversion = FromEnvironment(new() { ["CONVERSION_BITRATE"] = bitrate.ToString() });

        Assert.Equal(["The field Bitrate must be between 96 and 320."], Validate(conversion));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(320)]
    public void A_bitrate_at_either_end_of_96_to_320_is_valid(int bitrate)
    {
        Assert.Empty(Validate(FromEnvironment(new() { ["CONVERSION_BITRATE"] = bitrate.ToString() })));
    }

    [Fact]
    public void The_rule_on_completion_without_conversion_on_is_refused_from_the_environment()
    {
        var conversion = FromEnvironment(new() { ["CONVERSION_ON_COMPLETION"] = "true" });

        Assert.Equal(["The OnCompletion field needs Enabled: conversion is off"], Validate(conversion));
    }

    [Fact]
    public void An_unknown_device_is_refused_with_the_names_there_are()
    {
        var conversion = FromCommandLine("--conversion --conversion-target a-toaster");

        var problem = Assert.Single(Validate(conversion));
        Assert.StartsWith("The Target field must be custom or one of the device profiles: ", problem);
        Assert.Contains("pioneer-xdj-rx2", problem);
        Assert.Contains("serato-dj-pro", problem);
    }

    [Fact]
    public void A_folder_without_a_directory_and_a_replace_into_a_folder_are_refused_from_the_command_line()
    {
        Assert.Equal(
            ["The Directory field must be an absolute path when Destination is folder"],
            Validate(FromCommandLine("--conversion --conversion-destination folder")));

        Assert.Equal(
            ["The Original field may be replace only when Destination is beside"],
            Validate(FromCommandLine($"--conversion --conversion-destination folder --conversion-dir \"{Copies}\" --conversion-original replace")));
    }

    [Fact]
    public void A_destination_and_an_original_outside_their_values_are_refused_with_their_values()
    {
        var problems = Validate(FromEnvironment(new() { ["CONVERSION_DESTINATION"] = "nowhere", ["CONVERSION_ORIGINAL"] = "shred" }));

        Assert.Contains("The Destination field must be beside or folder", problems);
        Assert.Contains("The Original field must be keep, replace or remove", problems);
    }

    [Fact]
    public void A_format_outside_the_list_is_refused_from_the_environment()
    {
        var problems = Validate(FromEnvironment(new() { ["CONVERSION_FORMAT"] = "ogg" }));

        Assert.Equal(["The Format field must be one of aiff, wav, flac, alac, mp3, aac"], problems);
    }

    [Fact]
    public void A_line_that_cannot_be_read_is_refused_with_where_it_went_wrong()
    {
        var problem = Assert.Single(Validate(FromEnvironment(new() { ["CONVERSION_RULES"] = "flac aiff" })));

        Assert.StartsWith("The RulesLine field (SLSKD_CONVERSION_RULES, --conversion-rules) cannot be read: ", problem);
    }

    [Fact]
    public void A_line_with_a_trailing_semicolon_or_a_repeated_setting_is_refused()
    {
        Assert.StartsWith("The RulesLine field (SLSKD_CONVERSION_RULES, --conversion-rules) cannot be read: ", Assert.Single(Validate(FromEnvironment(new() { ["CONVERSION_RULES"] = "flac to aiff;" }))));
        Assert.StartsWith("The RulesLine field (SLSKD_CONVERSION_RULES, --conversion-rules) cannot be read: ", Assert.Single(Validate(FromEnvironment(new() { ["CONVERSION_RULES"] = "flac to aiff bit_depth=16 bit_depth=24" }))));
    }

    [Fact]
    public void A_source_format_in_two_rules_is_refused_naming_both_rules()
    {
        var yaml = FromYaml("""
            transfers:
              conversion:
                custom:
                  rules:
                    - from: [flac, wav]
                      format: aiff
                    - from: [aac]
                      format: mp3
                    - from: [flac]
                      format: mp3
            """);
        var line = FromEnvironment(new() { ["CONVERSION_RULES"] = "flac,wav to aiff; aac to mp3; flac to mp3" });

        Assert.Equal("The Rules field puts 'flac' in rule 1 (flac, wav to aiff) and in rule 3 (flac to mp3); a source format may be in one rule only", Assert.Single(Validate(yaml)));
        Assert.Equal("The RulesLine field puts 'flac' in rule 1 (flac, wav to aiff) and in rule 3 (flac to mp3); a source format may be in one rule only", Assert.Single(Validate(line)));
    }

    [Fact]
    public void A_lossy_type_sent_to_a_lossless_format_is_refused_from_both_the_list_and_the_line()
    {
        var yaml = FromYaml("""
            transfers:
              conversion:
                custom:
                  rules:
                    - from: [mp3]
                      format: flac
            """);
        var line = FromEnvironment(new() { ["CONVERSION_RULES"] = "mp3 to flac" });

        Assert.Single(Validate(yaml));
        Assert.Single(Validate(line));
        Assert.Contains("mp3", Validate(yaml).Single());
        Assert.Contains("mp3", Validate(line).Single());
    }

    [Fact]
    public void A_ceiling_the_format_does_not_take_in_a_rule_is_refused_with_which_rule()
    {
        var problems = Validate(FromEnvironment(new() { ["CONVERSION_RULES"] = "flac to aiff bitrate=256; wav to mp3 bit_depth=24; aiff to flac bit_depth=32" }));

        Assert.Equal(3, problems.Count);
        Assert.All(problems, p => Assert.Contains("RulesLine", p));
    }

    private static slskd.Options Bind(IConfigurationBuilder builder)
    {
        var options = new slskd.Options();
        builder.Build().GetSection("slskd").Bind(options, o => o.BindNonPublicProperties = true);
        return options;
    }

    private static ConversionOptions FromYaml(string yaml)
    {
        var folder = Path.Combine(Path.GetTempPath(), "conversion-binding-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            File.WriteAllText(Path.Combine(folder, "slskd.yml"), yaml);

            return Bind(new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddYamlFile(path: "slskd.yml", targetType: typeof(slskd.Options), optional: false, provider: new PhysicalFileProvider(folder))).Transfers.Conversion;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // set under a prefix of this test's own, so no other test sees them, and put back
    private static ConversionOptions FromEnvironment(Dictionary<string, string> values, string commandLine = null)
    {
        foreach (var (name, value) in values)
        {
            Environment.SetEnvironmentVariable(Prefix + name, value);
        }

        try
        {
            var builder = new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddEnvironmentVariables(typeof(slskd.Options), Prefix);

            if (commandLine is not null)
            {
                builder.AddCommandLine(typeof(slskd.Options), commandLine: "slskd " + commandLine);
            }

            return Bind(builder).Transfers.Conversion;
        }
        finally
        {
            foreach (var name in values.Keys)
            {
                Environment.SetEnvironmentVariable(Prefix + name, null);
            }
        }
    }

    private static ConversionOptions FromCommandLine(string commandLine)
        => Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddCommandLine(typeof(slskd.Options), commandLine: "slskd " + commandLine)).Transfers.Conversion;

    private static List<string> Validate(ConversionOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);

        // the nested custom choice is validated by the options' own [Validate], which names it as one composite result;
        // its messages are the ones asked for here
        var messages = results.Where(r => r.ErrorMessage != nameof(ConversionOptions.Custom)).Select(r => r.ErrorMessage).ToList();
        results.Clear();
        Validator.TryValidateObject(options.Custom, new ValidationContext(options.Custom), results, validateAllProperties: true);
        messages.AddRange(results.Select(r => r.ErrorMessage));

        return messages;
    }
}
