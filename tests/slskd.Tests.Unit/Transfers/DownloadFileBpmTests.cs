// <copyright file="DownloadFileBpmTests.cs" company="Robert S.">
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

namespace slskd.Tests.Unit.Transfers;

using System;
using System.IO;
using System.Threading.Tasks;
using slskd.Player;
using slskd.Tests.Unit.Player;
using slskd.Transfers;
using Xunit;

/// <summary>
///     The list's memory of what each file's own tags say of its tempo: never read on the request that asks, read again
///     only once a file's size or time has moved.
/// </summary>
public sealed class DownloadFileBpmTests : IDisposable
{
    public DownloadFileBpmTests()
    {
        Temp = Path.Combine(Path.GetTempPath(), $"slskd.filebpm.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Temp);
    }

    private string Temp { get; }
    private DateTime Now { get; set; } = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    [Fact]
    public async Task The_first_ask_is_answered_with_nothing_and_a_later_one_with_the_tag()
    {
        var file = AudioFiles.Make(Temp, "tagged.wav");
        AudioFiles.SetId3Bpm(file, "124");
        var cache = new DownloadFileBpm(() => Now);

        Assert.Null(cache.Of(file));

        var tag = await Until(() => cache.Of(file));

        Assert.Equal(new FileBpm(124, true, null), tag);
    }

    [Fact]
    public async Task A_tag_written_elsewhere_shows_once_the_answer_is_old_enough_to_look_again()
    {
        var file = AudioFiles.Make(Temp, "changing.wav");
        var cache = new DownloadFileBpm(() => Now);
        Assert.Equal(FileBpm.None, await cache.OfAsync(file));

        AudioFiles.SetId3Bpm(file, "130");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));

        // within the time an answer stands, the old one, and the file is not opened
        Assert.Equal(FileBpm.None, cache.Of(file));

        Now += DownloadFileBpm.FreshFor;
        Assert.Equal(130, (await cache.OfAsync(file)).Bpm);
    }

    [Fact]
    public async Task What_a_writer_records_is_the_answer_at_once()
    {
        var file = AudioFiles.Make(Temp, "written.wav");
        var cache = new DownloadFileBpm(() => Now);
        Assert.Equal(FileBpm.None, await cache.OfAsync(file));

        BpmTags.Write(file, 128, 127.98);
        cache.Set(file, new FileBpm(128, true, 127.98));

        Assert.True(cache.Of(file).Measured);
    }

    [Fact]
    public void Nothing_is_asked_of_a_download_with_no_file_recorded()
    {
        var cache = new DownloadFileBpm(() => Now);

        Assert.Null(cache.Of(null));
        Assert.Null(cache.Of(" "));
    }

    private static async Task<T> Until<T>(Func<T> read)
        where T : class
    {
        for (var i = 0; i < 200; i++)
        {
            if (read() is { } value)
            {
                return value;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("the tags were not read within 5 seconds");
    }
}

