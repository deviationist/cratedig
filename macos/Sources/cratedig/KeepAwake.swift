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

import Foundation

/// Keeps the Mac from sleeping on its own while files are transferring, and lets it again as soon as nothing moves.
///
/// Only idle sleep is held off, the kind that would cut a download off half way while nobody is at the keyboard: the
/// display still sleeps, and closing the lid still puts the Mac to sleep. Held for files in progress only, downloads
/// or uploads; a queue can wait hours for the other side, and holding the Mac awake for it would empty a battery.
final class KeepAwake {
    private var activity: NSObjectProtocol?

    var isHolding: Bool { activity != nil }

    /// Whether the server's transfer metrics (`GET /api/v0/telemetry/metrics/transfers`) show a file in progress.
    static func moving(_ metrics: [String: Any]?) -> Bool {
        ["downloads", "uploads"].contains { direction in
            let inProgress = (metrics?[direction] as? [String: Any])?["inProgress"] as? [String: Any]
            return (inProgress?["files"] as? Int ?? 0) > 0
        }
    }

    /// Holds the Mac awake (true) or lets it sleep again (false); asking for what is already so does nothing.
    func hold(_ on: Bool) {
        if on, activity == nil {
            // idle sleep held off, and App Nap with it, so the server is not slowed while it transfers
            activity = ProcessInfo.processInfo.beginActivity(
                options: [.idleSystemSleepDisabled, .userInitiatedAllowingIdleSystemSleep],
                reason: "Transferring files")
        } else if !on, let activity {
            ProcessInfo.processInfo.endActivity(activity)
            self.activity = nil
        }
    }
}
