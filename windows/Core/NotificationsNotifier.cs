// <copyright file="NotificationsNotifier.cs" company="Robert S.">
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
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>Windows' toasts, as the notifier needs them: whether the user lets them through, and one shown.</summary>
public interface IToasts
{
    /// <summary>
    ///     Whether Windows lets the app's toasts through now. Windows asks no permission question: a new app is
    ///     allowed until the user switches it off.
    /// </summary>
    bool Allowed { get; }

    /// <summary>Shows <paramref name="note"/> as a toast.</summary>
    void Show(Note note);
}

/// <summary>What happens to one of the page's messages asked as a notification.</summary>
public enum PageVerdict
{
    /// <summary>Send it.</summary>
    Send,

    /// <summary>The same words went out a moment ago: nothing new to send, and nothing for the window to show either.</summary>
    AlreadySaid,

    /// <summary>Too many, and the first past the most: the window shows it, and one note says there is more.</summary>
    TooManySayMore,

    /// <summary>Too many: the window shows it.</summary>
    TooMany,
}

/// <summary>
///     How many of the page's messages become notifications in a while: a burst of errors (the server gone, say) is
///     not a notification each. The same words again within the while are not sent twice; past the most, one note says
///     there is more, and the rest stay toasts in the window, waiting to be read. As the Mac's <c>PageLimit</c>.
/// </summary>
public sealed class PageLimit
{
    public static readonly TimeSpan Span = TimeSpan.FromSeconds(60);

    public const int Most = 3;

    private readonly List<(string Text, DateTimeOffset At)> sent = [];
    private bool saidMore;

    public PageVerdict Admit(string text, DateTimeOffset now)
    {
        sent.RemoveAll(entry => now - entry.At >= Span);
        if (sent.Count == 0)
        {
            saidMore = false;
        }

        if (sent.Any(entry => entry.Text == text))
        {
            return PageVerdict.AlreadySaid;
        }

        if (sent.Count >= Most)
        {
            var first = !saidMore;
            saidMore = true;
            return first ? PageVerdict.TooManySayMore : PageVerdict.TooMany;
        }

        sent.Add((text, now));
        return PageVerdict.Send;
    }
}

/// <summary>
///     Decides what becomes a toast: downloads that finished, a private message, Soulseek signing the app out, and
///     the page's own messages, all only while nobody is looking at the window and Windows lets the app's toasts
///     through. As the Mac's <c>Notifier</c>, without its question to the user: Windows has none.
/// </summary>
/// <param name="toasts">Windows' toasts.</param>
/// <param name="isLooking">Whether someone is looking at the window now: nothing is sent while they are.</param>
/// <param name="clock">The time, for the page's burst limit.</param>
public sealed class Notifier(IToasts toasts, Func<bool> isLooking, Func<DateTimeOffset> clock)
{
    private readonly PageLimit pageLimit = new();
    private NotificationReading? last;

    /// <summary>Whether Windows lets the app's toasts through, asked afresh: it can change in Settings at any time.</summary>
    public bool Allowed => toasts.Allowed;

    /// <summary>One round of the status: the notes it brings, sent.</summary>
    public void Read(NotificationReading reading)
    {
        var notes = Notifications.Notes(last, reading);
        last = reading;
        foreach (var note in notes)
        {
            Send(note);
        }
    }

    /// <summary>Sends <paramref name="note"/>, unless someone is looking at the window or toasts are off. True when it went out.</summary>
    public bool Send(Note note)
    {
        if (isLooking() || !toasts.Allowed)
        {
            return false;
        }

        toasts.Show(note);
        return true;
    }

    /// <summary>
    ///     Sends a note the page asked for in place of its toast, and answers whether it went out: when it did not, the
    ///     page shows the toast. The page's own messages are limited (<see cref="PageLimit"/>); the same words a moment
    ///     later count as said.
    /// </summary>
    public bool SendForPage(Note note)
    {
        if (isLooking() || !toasts.Allowed)
        {
            return false;
        }

        if (note is Note.Page page)
        {
            switch (pageLimit.Admit(page.Text, clock()))
            {
                case PageVerdict.AlreadySaid:
                    return true;
                case PageVerdict.TooManySayMore:
                    toasts.Show(new Note.MoreFromPage());
                    return false;
                case PageVerdict.TooMany:
                    return false;
            }
        }

        toasts.Show(note);
        return true;
    }
}
