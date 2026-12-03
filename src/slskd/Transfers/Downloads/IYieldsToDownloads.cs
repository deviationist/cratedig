// <copyright file="IYieldsToDownloads.cs" company="Robert S.">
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

namespace slskd.Transfers.Downloads;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
///     Something besides a download that may hold a transfer of a remote file, and gives it up when that file is
///     asked for as a download.
/// </summary>
/// <remarks>
///     The Soulseek client allows one transfer per user and file at a time, and refuses a second as a duplicate. A
///     preview of a file that is then asked for in full would make the download fail as "already in progress"; it
///     gives way instead, and the download goes ahead.
/// </remarks>
public interface IYieldsToDownloads
{
    /// <summary>
    ///     Stops any transfer of <paramref name="filenames"/> from <paramref name="username"/> held for something other
    ///     than a download, and waits for the client to let go of it.
    /// </summary>
    /// <param name="username">The user the files are on.</param>
    /// <param name="filenames">The remote filenames about to be downloaded.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The operation context.</returns>
    Task YieldAsync(string username, IEnumerable<string> filenames, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Whether a transfer of <paramref name="filename"/> from <paramref name="username"/> that the client lists
    ///     among its downloads is held for something other than a download, so a download need not wait for it.
    /// </summary>
    /// <param name="username">The user the file is on.</param>
    /// <param name="filename">The remote filename.</param>
    /// <returns>A value indicating whether it is held here.</returns>
    bool Holds(string username, string filename);
}
