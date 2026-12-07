// <copyright file="SteadyClock.cs" company="Robert S.">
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

using System;

namespace Cratedig.Desktop;

/// <summary>
///     A clock for the shell's own schedules (the router port's retries and renewals, the server's restarts, how often a
///     notification may repeat): the time it was started at, plus the time that has passed since. It never jumps.
/// </summary>
/// <remarks>
///     Windows sets its clock while the app runs: a computer that starts with the wrong time corrects it minutes later,
///     by hours in either direction. A schedule kept in the clock's own time then waits for hours (the clock went
///     back, and "retry in two minutes" is eight hours away) or fires all at once (it went forward). Time that has
///     passed does neither. Its readings are for comparing with each other, never for showing: after a correction
///     they differ from the time of day by as much as the clock was moved.
/// </remarks>
public sealed class SteadyClock
{
    private readonly Func<long> milliseconds;
    private readonly DateTimeOffset startedAt;
    private readonly long startedOn;

    /// <param name="milliseconds">
    ///     A count of milliseconds that only goes up, whatever the clock is set to, time asleep included: Windows' count
    ///     since it started.
    /// </param>
    /// <param name="startedAt">The time to count from.</param>
    public SteadyClock(Func<long> milliseconds, DateTimeOffset startedAt)
    {
        this.milliseconds = milliseconds;
        this.startedAt = startedAt;
        startedOn = milliseconds();
    }

    /// <summary>
    ///     The app's clock: Windows' milliseconds since it started (<see cref="Environment.TickCount64"/>, which counts
    ///     the time the computer sleeps, as a router's lease of a port does), from the time the app started.
    /// </summary>
    public static SteadyClock App { get; } = new(() => Environment.TickCount64, DateTimeOffset.UtcNow);

    /// <summary>The time the clock was started at, plus the time that has passed since.</summary>
    public DateTimeOffset Now => startedAt + TimeSpan.FromMilliseconds(milliseconds() - startedOn);
}
