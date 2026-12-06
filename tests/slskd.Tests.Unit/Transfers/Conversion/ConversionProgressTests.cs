// <copyright file="ConversionProgressTests.cs" company="Robert S.">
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
using System.Text;
using System.Threading.Tasks;
using slskd.Transfers.Conversion;
using Xunit;

/// <summary>
///     How far a conversion has got: ffmpeg's progress, read as it is written, and the status it moves.
/// </summary>
public class ConversionProgressTests : ConversionTestBase
{
    [Theory]
    [InlineData("out_time_us=2500000", 2.5)]
    [InlineData("out_time_ms=1000000", 1.0)]
    [InlineData("out_time_us=N/A", null)]
    [InlineData("out_time=00:00:02.500000", null)]
    [InlineData("progress=continue", null)]
    public void A_line_gives_the_time_reached_in_seconds_only_where_it_is_one(string line, double? seconds)
        => Assert.Equal(seconds, ProgressLines.SecondsIn(line));

    [Fact]
    public void Lines_split_across_writes_are_read_whole()
    {
        var reached = new List<double>();
        using var lines = new ProgressLines(reached.Add);

        lines.Write(Encoding.ASCII.GetBytes("frame=0\nout_time_us=10"));
        lines.Write(Encoding.ASCII.GetBytes("00000\r\nprogress=continue\nout_time_us=2000000\n"));

        Assert.Equal([1.0, 2.0], reached);
    }

    [Fact]
    public async Task A_conversion_reports_how_far_it_has_got_on_its_status_up_to_the_whole()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac"));
        double? reached = null;
        ConversionService service = null;
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                await real();

                // after ffmpeg, before the status says done: the last progress it reported
                reached = service.StatusOf(download.Id).Progress;
            },
        };
        service = Service(new() { Enabled = true, Custom = new() { Format = "wav" } }, tool);

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.InRange(reached ?? 0, 0.9, 1.0);
        Assert.Null(status.Progress);
    }

    [Fact]
    public async Task A_conversion_stamps_when_it_started_and_ended_and_keeps_both()
    {
        if (!HaveFfmpeg())
        {
            return;
        }

        var download = Finished(Flac("01 Tone.flac"));
        DateTime? started = null;
        DateTime? endedBefore = null;
        ConversionService service = null;
        var tool = new HookedTool
        {
            OnConvert = async (real, input, output, arguments, token) =>
            {
                await real();
                started = service.StatusOf(download.Id).StartedAt;
                endedBefore = service.StatusOf(download.Id).EndedAt;
            },
        };
        service = Service(new() { Enabled = true, Custom = new() { Format = "wav" } }, tool);
        var before = DateTime.UtcNow;

        var status = await service.ConvertAsync(download.Id);

        Assert.Equal(ConversionStates.Done, status.State);
        Assert.NotNull(started);
        Assert.Null(endedBefore);
        Assert.Equal(started, status.StartedAt);
        Assert.InRange(status.StartedAt.Value, before, status.EndedAt.Value);
        Assert.Equal(status.At, status.EndedAt);
    }

    [Fact]
    public async Task A_conversion_that_cannot_start_has_an_end_but_no_start()
    {
        var service = Service(new() { Enabled = true });

        var status = await service.ConvertAsync(System.Guid.NewGuid());

        Assert.Equal(ConversionStates.Failed, status.State);
        Assert.Null(status.StartedAt);
        Assert.NotNull(status.EndedAt);
    }
}
