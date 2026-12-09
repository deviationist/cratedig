// <copyright file="SendOptionsBindingTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers.Send;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using slskd.Configuration;
using slskd.Transfers.Send;
using Xunit;
using static slskd.Options.TransfersOptions;

/// <summary>
///     Send's options read from where docs/config.md says they can be set -- slskd.yml, the environment and the command
///     line -- the one-line folder form, and what validation says of a bad value.
/// </summary>
public class SendOptionsBindingTests
{
    private const string Prefix = "SEND_BINDING_TEST_";

    [Fact]
    public void Destinations_are_read_from_the_yaml_file_with_their_connectors_settings()
    {
        var send = FromYaml("""
            transfers:
              send:
                enabled: true
                destinations:
                  ingress:
                    connector: folder
                    label: Ingress folder
                    convert: pioneer-xdj-rx2
                    on_completion: true
                    remove_row: true
                    settings:
                      directory: /ingress
                      mode: move
            """);

        Assert.True(send.Enabled);
        var ingress = send.Destinations["ingress"];
        Assert.Equal("folder", ingress.Connector);
        Assert.Equal("Ingress folder", ingress.Label);
        Assert.Equal("pioneer-xdj-rx2", ingress.Convert);
        Assert.True(ingress.OnCompletion);
        Assert.True(ingress.RemoveRow);
        Assert.Equal("/ingress", ingress.Settings["directory"]);
        Assert.Equal("move", ingress.Settings["mode"]);
        Assert.Empty(Validate(send));

        var destination = Assert.Single(SendDestinations.Configured(send));
        Assert.Equal("ingress", destination.Name);
        Assert.Equal("/ingress", destination.Setting("DIRECTORY"));
    }

    [Fact]
    public void Send_and_its_folders_are_read_from_their_environment_variables()
    {
        var send = FromEnvironment(new()
        {
            ["SEND"] = "true",
            ["SEND_FOLDERS"] = "ingress: /ingress; usb: \"/media/usb stick/inbox\" mode=move label=\"USB stick\" convert=pioneer-xdj-rx2",
        });

        Assert.True(send.Enabled);
        Assert.Empty(Validate(send));

        var all = SendDestinations.Configured(send);
        Assert.Equal(["ingress", "usb"], all.Select(d => d.Name));
        Assert.All(all, d => Assert.Equal("folder", d.Connector));
        Assert.Equal("/ingress", all[0].Setting("directory"));
        Assert.Equal("ingress", all[0].Label);
        Assert.Equal("/media/usb stick/inbox", all[1].Setting("directory"));
        Assert.Equal("move", all[1].Setting("mode"));
        Assert.Equal("USB stick", all[1].Label);
        Assert.Equal("pioneer-xdj-rx2", all[1].Convert);
    }

    [Fact]
    public void The_folders_line_is_read_from_the_command_line()
    {
        var send = FromCommandLine("--send --send-folders \"ingress: /ingress\"");

        Assert.True(send.Enabled);
        Assert.Equal("/ingress", Assert.Single(SendDestinations.Configured(send)).Setting("directory"));
    }

    [Fact]
    public void A_destination_in_the_yaml_file_wins_over_the_same_name_on_one_line()
    {
        var send = new SendOptions
        {
            FoldersLine = "ingress: /from-the-line; other: /other",
            Destinations = new()
            {
                ["ingress"] = new SendDestinationOptions { Connector = "folder", Settings = new() { ["directory"] = "/from-yaml" } },
            },
        };

        var all = SendDestinations.Configured(send);
        Assert.Equal("/from-yaml", all.Single(d => d.Name == "ingress").Setting("directory"));
        Assert.Equal("/other", all.Single(d => d.Name == "other").Setting("directory"));
    }

    [Fact]
    public void Send_is_off_with_no_destinations_by_default()
    {
        var send = FromEnvironment(new());

        Assert.False(send.Enabled);
        Assert.Empty(send.Destinations);
        Assert.Null(send.FoldersLine);
        Assert.Empty(SendDestinations.Configured(send));
    }

    [Theory]
    [InlineData("ingress /ingress", "does not start with a name")]
    [InlineData("in gress: /ingress", "must be 1 to 64")]
    [InlineData("ingress: /a; ingress: /b", "used twice")]
    [InlineData("ingress:", "names no folder")]
    [InlineData("ingress: mode=copy", "names no folder")]
    [InlineData("ingress: /ingress colour=red", "'colour' in 'ingress' is not a setting")]
    [InlineData("ingress: /media/usb stick", "'stick' in 'ingress' is not a setting")]
    [InlineData("ingress: /ingress mode=copy mode=move", "set twice")]
    [InlineData("ingress: /ingress on_completion=yes", "must be true or false")]
    [InlineData("ingress: \"/ingress", "quote is not closed")]
    [InlineData("ingress: /ingress;", "is empty")]
    public void A_folders_line_that_cannot_be_read_is_refused_with_why(string line, string expected)
    {
        Assert.Null(SendFoldersLine.Parse(line, out var problem));
        Assert.Contains(expected, problem);

        var messages = Validate(new SendOptions { FoldersLine = line });
        Assert.Contains(messages, m => m.Contains("SLSKD_SEND_FOLDERS") && m.Contains(expected));
    }

    [Fact]
    public void A_bad_name_a_missing_connector_and_an_unknown_profile_are_refused()
    {
        var messages = Validate(new SendOptions
        {
            Destinations = new()
            {
                ["bad name"] = new SendDestinationOptions { Connector = "folder" },
                ["none"] = new SendDestinationOptions(),
                ["odd"] = new SendDestinationOptions { Connector = "folder", Convert = "a-device-nobody-makes" },
            },
        });

        Assert.Contains(messages, m => m.Contains("'bad name'"));
        Assert.Contains(messages, m => m.Contains("'none' names no connector"));
        Assert.Contains(messages, m => m.Contains("a-device-nobody-makes"));
    }

    [Fact]
    public void The_connectors_own_settings_are_left_to_the_connector()
    {
        // an unknown connector, and a folder with no directory, pass the options' checks: the destination is listed as
        // not usable with its connector's reason instead (SendDestinationsTests)
        var messages = Validate(new SendOptions
        {
            Destinations = new()
            {
                ["later"] = new SendDestinationOptions { Connector = "library", Settings = new() { ["anything"] = "x" } },
                ["empty"] = new SendDestinationOptions { Connector = "folder" },
            },
        });

        Assert.Empty(messages);
    }

    private static slskd.Options Bind(IConfigurationBuilder builder)
    {
        var options = new slskd.Options();
        builder.Build().GetSection("slskd").Bind(options, o => o.BindNonPublicProperties = true);
        return options;
    }

    private static SendOptions FromYaml(string yaml)
    {
        var folder = Path.Combine(Path.GetTempPath(), "send-binding-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            File.WriteAllText(Path.Combine(folder, "slskd.yml"), yaml);

            return Bind(new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddYamlFile(path: "slskd.yml", targetType: typeof(slskd.Options), optional: false, provider: new PhysicalFileProvider(folder))).Transfers.Send;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // set under a prefix of this test's own, so no other test sees them, and put back
    private static SendOptions FromEnvironment(Dictionary<string, string> values)
    {
        foreach (var (name, value) in values)
        {
            Environment.SetEnvironmentVariable(Prefix + name, value);
        }

        try
        {
            return Bind(new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddEnvironmentVariables(typeof(slskd.Options), Prefix)).Transfers.Send;
        }
        finally
        {
            foreach (var name in values.Keys)
            {
                Environment.SetEnvironmentVariable(Prefix + name, null);
            }
        }
    }

    private static SendOptions FromCommandLine(string commandLine)
        => Bind(new ConfigurationBuilder()
            .AddDefaultValues(typeof(slskd.Options))
            .AddCommandLine(typeof(slskd.Options), commandLine: "slskd " + commandLine)).Transfers.Send;

    private static List<string> Validate(SendOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results.Select(r => r.ErrorMessage).ToList();
    }
}
