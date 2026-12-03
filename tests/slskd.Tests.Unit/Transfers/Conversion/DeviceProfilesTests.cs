// <copyright file="DeviceProfilesTests.cs" company="Robert S.">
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
using System.Linq;
using slskd.Transfers.Conversion;
using Xunit;

public class DeviceProfilesTests
{
    [Fact]
    public void Every_profile_converts_into_formats_it_plays_lossless_into_lossless_and_lossy_into_lossy()
    {
        foreach (var profile in DeviceProfiles.All)
        {
            Assert.NotNull(profile.Playing(profile.LosslessTarget));
            Assert.NotNull(profile.Playing(profile.LossyTarget));
            Assert.True(AudioFormats.HasDepth(profile.LosslessTarget), profile.Name);
            Assert.True(AudioFormats.IsLossy(profile.LossyTarget), profile.Name);
            Assert.Contains(profile.LosslessTarget, AudioFormats.Writable);
            Assert.Contains(profile.LossyTarget, AudioFormats.Writable);
        }
    }

    [Fact]
    public void Every_profile_names_its_device_its_version_and_a_makers_source()
    {
        Assert.Equal(DeviceProfiles.All.Count, DeviceProfiles.All.Select(p => p.Name).Distinct().Count());

        foreach (var profile in DeviceProfiles.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(profile.Label));
            Assert.False(string.IsNullOrWhiteSpace(profile.Covers));
            Assert.StartsWith("https://", profile.Source, StringComparison.Ordinal);
            Assert.All(profile.Plays, p => Assert.Contains(p.Format, AudioFormats.Readable));
        }
    }

    [Fact]
    public void The_xdj_rx2_is_what_its_manual_says()
    {
        var profile = DeviceProfiles.Find("Pioneer-XDJ-RX2");

        Assert.Equal(new[] { "mp3", "aac", "wav", "aiff" }, profile.Plays.Select(p => p.Format));
        Assert.Equal(new[] { 44100, 48000 }, profile.Playing(AudioFormats.Aiff).SampleRates);
        Assert.Equal(new[] { 16, 24 }, profile.Playing(AudioFormats.Aiff).BitDepths);
        Assert.Equal(320, profile.Playing(AudioFormats.Mp3).MaxBitrate);
        Assert.Equal(800, profile.MaxArtwork);
        Assert.True(profile.JpegArtworkOnly);
        Assert.Null(profile.Playing(AudioFormats.Flac));
    }

    [Fact]
    public void An_unknown_name_finds_nothing()
    {
        Assert.Null(DeviceProfiles.Find("a-toaster"));
        Assert.Null(DeviceProfiles.Find(null));
    }
}
