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

import Foundation
import os

/// The page's login, given again when the server refuses the one it has (it expired, or the Mac's clock moved): the
/// page asks (`login`, src/web/src/lib/appLogin.js), the app logs in to the server and answers with the new token, so
/// the page never shows the server's login form. This decides when answering is no use. As the Windows app's
/// `PageLoginGuard` (windows/Core/PageLogin.cs).
///
/// A page that is given a token and asks again at once is not helped by a third: something else is wrong with it, and
/// the two would go round for as long as the window is open. So the third request within a minute is not answered; the
/// page is shown afresh, as when the window is opened, and the count starts again. Should the server refuse the app's
/// own login then, the window says so in place of the page.
struct PageLoginGuard {
    enum Verdict {
        /// Log in to the server again and hand the page the new token: it carries on where it was.
        case answer
        /// The page keeps asking, so a new token does not help it: show the page afresh.
        case showAfresh
    }

    static let log = Logger(subsystem: "io.github.deviationist.cratedig", category: "page")

    /// How many requests within `within` it takes: the last of them is not answered.
    static let limit = 3

    /// The time the requests are counted over, in seconds.
    static let within: TimeInterval = 60

    private var asked: [TimeInterval] = []

    /// The page asked for a login at `now`, in seconds on a clock that does not jump when the Mac's is set
    /// (`ProcessInfo.systemUptime`): what to do about it.
    mutating func asked(at now: TimeInterval) -> Verdict {
        asked.removeAll { now - $0 >= Self.within }
        asked.append(now)
        guard asked.count >= Self.limit else { return .answer }

        asked.removeAll()
        return .showAfresh
    }
}
