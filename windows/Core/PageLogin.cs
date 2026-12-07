// <copyright file="PageLogin.cs" company="Robert S.">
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
using System.Collections.Generic;

namespace Cratedig.Desktop;

/// <summary>What the app does when the page asks to be logged in again (<c>login</c>).</summary>
public enum PageLoginVerdict
{
    /// <summary>Log in to the server again and hand the page the new token: it carries on where it was.</summary>
    Answer,

    /// <summary>The page keeps asking, so a new token does not help it: show the page afresh.</summary>
    ShowAfresh,
}

/// <summary>
///     The page's login, given again when the server refuses the one it has (it expired, or the computer's clock
///     moved): the page asks (<c>login</c>, src/web/src/lib/appLogin.js), the app logs in to the server and answers
///     with the new token, so the page never shows the server's login form. This decides when answering is no use.
/// </summary>
/// <remarks>
///     A page that is given a token and asks again at once is not helped by a third: something else is wrong with it,
///     and the two would go round for as long as the window is open. So the third request within a minute is not
///     answered; the page is shown afresh, as when the window is opened, and the count starts again. Should the server
///     refuse the app's own login then, the window says so in place of the page.
/// </remarks>
public sealed class PageLoginGuard
{
    /// <summary>How many requests within <see cref="Within"/> it takes: the last of them is not answered.</summary>
    public const int Limit = 3;

    /// <summary>The time the requests are counted over.</summary>
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(1);

    private readonly Queue<DateTimeOffset> asked = new();

    /// <summary>
    ///     The page asked for a login at <paramref name="now"/>, a reading of a clock that does not jump
    ///     (<see cref="SteadyClock"/>): what to do about it.
    /// </summary>
    public PageLoginVerdict Asked(DateTimeOffset now)
    {
        while (asked.Count > 0 && now - asked.Peek() >= Within)
        {
            asked.Dequeue();
        }

        asked.Enqueue(now);
        if (asked.Count < Limit)
        {
            return PageLoginVerdict.Answer;
        }

        asked.Clear();
        return PageLoginVerdict.ShowAfresh;
    }

    /// <summary>
    ///     The script that answers the page: the new token, or null where the app could not log in. Only on the
    ///     server's page, as the token is the server's login.
    /// </summary>
    public static string Answer(string? token, Uri server)
    {
        var origin = server.GetLeftPart(UriPartial.Authority);
        var given = token is null ? "null" : ShellScript.Quote(token);

        return $"location.origin === {ShellScript.Quote(origin)} && window.cratedigLogin && window.cratedigLogin({given});";
    }
}
