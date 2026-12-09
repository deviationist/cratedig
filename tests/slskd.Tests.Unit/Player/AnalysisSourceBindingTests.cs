// <copyright file="AnalysisSourceBindingTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Player;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using slskd.Configuration;
using Xunit;
using static slskd.Options.PlayerOptions;

/// <summary>
///     The analysis source and the tempo helper as the Docker image sets them: in its own environment, which the YAML and
///     the command line still replace (docs/config.md, Audio Analysis).
/// </summary>
public class AnalysisSourceBindingTests
{
    private const string Prefix = "ANALYSIS_SOURCE_BINDING_TEST_";

    // what the Dockerfile's ENV sets
    private static readonly Dictionary<string, string> Image = new()
    {
        ["PLAYER_ANALYSIS_SOURCE"] = "builtin",
        ["PLAYER_ANALYSIS_TEMPO_TOOL"] = "/slskd/rbx/rbx-analyze",
    };

    [Fact]
    public void Without_the_image_analysis_is_off_and_measures_no_tempo()
    {
        var analysis = Bind(new Dictionary<string, string>());

        Assert.Equal("off", analysis.Source);
        Assert.Equal(string.Empty, analysis.Builtin.TempoTool);
        Assert.False(analysis.Enabled);
    }

    [Fact]
    public void The_images_environment_turns_on_the_builtin_analyser_with_its_helper()
    {
        var analysis = Bind(Image);

        Assert.Equal("builtin", analysis.Source);
        Assert.True(analysis.UsesBuiltin);
        Assert.Equal("/slskd/rbx/rbx-analyze", analysis.Builtin.TempoTool);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("provider")]
    public void A_variable_given_to_the_container_replaces_the_images(string source)
        => Assert.Equal(source, Bind(new(Image) { ["PLAYER_ANALYSIS_SOURCE"] = source }).Source);

    [Fact]
    public void An_empty_tempo_tool_variable_keeps_the_analyser_and_measures_no_tempo()
    {
        // what the environment source reads from SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL= given to the container: an empty
        // value is kept, not skipped. .NET cannot set an empty variable in this process (it removes it), so the value
        // goes in under the key the environment source gives it
        var analysis = Bind(Image, after: new() { ["slskd:player:analysis:builtin:tempotool"] = string.Empty });

        Assert.True(analysis.UsesBuiltin);
        Assert.True(string.IsNullOrWhiteSpace(analysis.Builtin.TempoTool));
    }

    [Fact]
    public void The_yaml_replaces_the_images_environment()
    {
        var analysis = Bind(Image, yaml: """
            player:
              analysis:
                source: off
            """);

        Assert.Equal("off", analysis.Source);
        Assert.False(analysis.Enabled);
    }

    [Fact]
    public void The_command_line_replaces_the_images_environment()
        => Assert.Equal("off", Bind(Image, commandLine: "--player-analysis-source off").Source);

    [Theory]
    [InlineData("Builtin")]
    [InlineData("BUILTIN")]
    [InlineData("Off")]
    public void The_source_is_valid_in_any_case(string source)
    {
        var analysis = Bind(new(Image) { ["PLAYER_ANALYSIS_SOURCE"] = source });

        Assert.Empty(analysis.Validate(new ValidationContext(analysis)));
    }

    [Fact]
    public void An_unknown_source_is_refused()
    {
        var analysis = Bind(new(Image) { ["PLAYER_ANALYSIS_SOURCE"] = "elsewhere" });

        Assert.Single(analysis.Validate(new ValidationContext(analysis)));
    }

    // the image's variables under a prefix of this test's own, so no other test sees them, and put back
    private static PlayerAnalysisOptions Bind(Dictionary<string, string> environment, string yaml = null, string commandLine = null, Dictionary<string, string> after = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "analysis-source-binding-" + Guid.NewGuid().ToString("N"));

        foreach (var (name, value) in environment)
        {
            Environment.SetEnvironmentVariable(Prefix + name, value);
        }

        try
        {
            var builder = new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddEnvironmentVariables(typeof(slskd.Options), Prefix);

            if (after is not null)
            {
                builder.AddInMemoryCollection(after);
            }

            if (yaml is not null)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "slskd.yml"), yaml);
                builder.AddYamlFile(path: "slskd.yml", targetType: typeof(slskd.Options), optional: false, provider: new PhysicalFileProvider(folder));
            }

            if (commandLine is not null)
            {
                builder.AddCommandLine(typeof(slskd.Options), commandLine: "slskd " + commandLine);
            }

            var options = new slskd.Options();
            builder.Build().GetSection("slskd").Bind(options, o => o.BindNonPublicProperties = true);
            return options.Player.Analysis;
        }
        finally
        {
            foreach (var name in environment.Keys)
            {
                Environment.SetEnvironmentVariable(Prefix + name, null);
            }

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
