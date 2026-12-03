// <copyright file="LoginRefusal.cs" company="Robert S.">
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

namespace slskd;

/// <summary>
///     Soulseek's reason for refusing a login, out of the message the client library raises with it.
/// </summary>
/// <remarks>
///     The server answers a refused login with a word: <c>INVALIDPASS</c> when the name exists and the password is
///     wrong, <c>INVALIDUSERNAME</c> when the name is not allowed, <c>EMPTYPASSWORD</c>, <c>INVALIDVERSION</c>, or
///     <c>SVRFULL</c> and <c>SVRPRIVATE</c> when the server is not taking logins. The library puts it at the end of
///     "The server rejected login attempt: ". Since Soulseek makes an account for any name it does not know, the first of
///     these is also how a new user learns that the name they chose is taken.
/// </remarks>
public static class LoginRefusal
{
    private const string Prefix = "The server rejected login attempt:";

    /// <summary>
    ///     The reason in <paramref name="message"/>, or null when it carries none.
    /// </summary>
    /// <param name="message">The message of the exception the library raised.</param>
    /// <returns>The reason, as the server gave it.</returns>
    public static string Reason(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var at = message.IndexOf(Prefix, System.StringComparison.Ordinal);
        var reason = (at >= 0 ? message[(at + Prefix.Length)..] : message).Trim();

        return reason.Length == 0 ? null : reason;
    }
}
