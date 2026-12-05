// <copyright file="ConversionOptionsTests.cs" company="Robert S.">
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
using slskd.Configuration;
using Xunit;
using static slskd.Options.TransfersOptions;

public class ConversionOptionsTests
{
    /// <summary>
    ///     Every choice the Mac app's Settings makes reaches the server as an environment variable, as the app hands its
    ///     settings over. Set here under a prefix of the test's own, so no other test sees them.
    /// </summary>
    [Fact]
    public void Every_choice_the_app_makes_can_be_set_from_the_environment()
    {
        const string prefix = "CONVERSION_OPTIONS_TEST_";
        var copies = Path.Combine(Path.GetTempPath(), "copies");
        var values = new Dictionary<string, string>
        {
            ["CONVERSION"] = "true",
            ["CONVERSION_ON_COMPLETION"] = "true",
            ["CONVERSION_TARGET"] = "custom",
            ["CONVERSION_FORMAT"] = "mp3",
            ["CONVERSION_BITRATE"] = "256",
            ["CONVERSION_TAGS"] = "false",
            ["CONVERSION_ARTWORK"] = "false",
            ["CONVERSION_DESTINATION"] = "folder",
            ["CONVERSION_DIR"] = copies,
            ["CONVERSION_ORIGINAL"] = "remove",
        };

        foreach (var (name, value) in values)
        {
            Environment.SetEnvironmentVariable(prefix + name, value);
        }

        try
        {
            var options = new slskd.Options();
            new ConfigurationBuilder()
                .AddEnvironmentVariables(typeof(slskd.Options), prefix)
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            var conversion = options.Transfers.Conversion;
            Assert.True(conversion.Enabled);
            Assert.True(conversion.OnCompletion);
            Assert.Equal("custom", conversion.Target);
            Assert.Equal("mp3", conversion.Custom.Format);
            Assert.Equal(256, conversion.Bitrate);
            Assert.False(conversion.Tags);
            Assert.False(conversion.Artwork);
            Assert.Equal("folder", conversion.Destination);
            Assert.Equal(copies, conversion.Directory);
            Assert.Equal("remove", conversion.Original);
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
    public void The_defaults_are_valid_and_convert_nothing()
    {
        var options = new ConversionOptions();

        Assert.Empty(Validate(options));
        Assert.False(options.Enabled);
        Assert.False(options.OnCompletion);
        Assert.Equal("custom", options.Target);
        Assert.Equal("keep", options.Original);
        Assert.Equal("beside", options.Destination);

        // and the whole configuration's defaults carry them
        Assert.False(new slskd.Options().Transfers.Conversion.Enabled);
    }

    [Fact]
    public void A_device_profile_by_name_is_valid_and_an_unknown_one_is_not()
    {
        Assert.Empty(Validate(new ConversionOptions { Target = "pioneer-xdj-rx2" }));
        Assert.True(new ConversionOptions { Target = "pioneer-xdj-rx2" }.UsesProfile);
        Assert.False(new ConversionOptions().UsesProfile);

        var problems = Validate(new ConversionOptions { Target = "a-toaster" });
        Assert.Contains(problems, p => p.StartsWith("The Target field must be custom or one of the device profiles: " + string.Join(", ", global::slskd.Transfers.Conversion.DeviceProfiles.All.Select(d => d.Name))));
    }

    [Fact]
    public void The_rule_on_completion_needs_conversion_on()
    {
        Assert.Contains("The OnCompletion field needs Enabled: conversion is off", Validate(new ConversionOptions { OnCompletion = true }));
        Assert.Empty(Validate(new ConversionOptions { Enabled = true, OnCompletion = true }));
    }

    [Fact]
    public void A_folder_of_its_own_needs_an_absolute_path_and_replace_needs_beside()
    {
        Assert.Contains("The Directory field must be an absolute path when Destination is folder", Validate(new ConversionOptions { Destination = "folder" }));
        Assert.Contains("The Directory field must be an absolute path when Destination is folder", Validate(new ConversionOptions { Destination = "folder", Directory = "relative/path" }));
        Assert.Contains("The Destination field must be beside or folder", Validate(new ConversionOptions { Destination = "elsewhere" }));
        Assert.Contains("The Original field must be keep, replace or remove", Validate(new ConversionOptions { Original = "shred" }));

        var absolute = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "converted");
        Assert.Contains("The Original field may be replace only when Destination is beside", Validate(new ConversionOptions { Destination = "folder", Directory = absolute, Original = "replace" }));
        Assert.Empty(Validate(new ConversionOptions { Destination = "folder", Directory = absolute, Original = "remove" }));
    }

    [Fact]
    public void The_custom_choice_is_checked_format_by_format()
    {
        Assert.Contains("The Format field must be one of aiff, wav, flac, alac, mp3, aac", Validate(new ConversionCustomOptions { Format = "opus" }));
        // none named is the default, FLAC, as unset is: a list in slskd.yml arrives empty or not at all
        Assert.Empty(Validate(new ConversionCustomOptions { From = [] }));
        Assert.Equal(["flac"], new ConversionCustomOptions { From = [] }.FromInEffect);
        Assert.Contains(Validate(new ConversionCustomOptions { From = ["flac", "midi"] }), p => p.StartsWith("The From field contains 'midi'"));
        Assert.Contains("The SampleRate field must be one of 32000, 44100, 48000 for mp3, or unset", Validate(new ConversionCustomOptions { Format = "mp3", SampleRate = 96000 }));
        Assert.Contains("The BitDepth field does not apply to mp3, which is written at a bitrate; leave it unset", Validate(new ConversionCustomOptions { Format = "mp3", BitDepth = 24 }));
        Assert.Contains("The BitDepth field must be one of 16, 24 for flac, or unset", Validate(new ConversionCustomOptions { Format = "flac", BitDepth = 32 }));
        Assert.Empty(Validate(new ConversionCustomOptions { Format = "wav", From = ["flac", "aiff"], SampleRate = 48000, BitDepth = 24 }));
    }

    private static List<string> Validate(object options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);

        // the nested custom choice too, as the options' own [Validate] does it
        if (options is ConversionOptions conversion)
        {
            Validator.TryValidateObject(conversion.Custom, new ValidationContext(conversion.Custom), results, validateAllProperties: true);
        }

        return results.Select(r => r.ErrorMessage).ToList();
    }
}
