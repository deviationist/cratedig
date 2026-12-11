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


import AppKit
import Sparkle

/// Updates from GitHub Releases, through Sparkle.
///
/// Once a day Sparkle reads the appcast at `SUFeedURL` (the latest release's `appcast.xml`), and when there is a newer
/// version it asks: Install Update, Remind Me Later, or Skip This Version. It never installs on its own
/// (`SUAutomaticallyUpdate` off, and not offered). An update is installed only if it is signed with the key whose
/// public half is `SUPublicEDKey`, which bin/build-macos puts into the app from `macos/sparkle-public-key.txt`.
///
/// A build without that key (a developer's) has no updater at all, rather than one that fails each day.
@MainActor
final class Updater {
    private let controller: SPUStandardUpdaterController?

    init() {
        let info = Bundle.main.infoDictionary ?? [:]
        let key = (info["SUPublicEDKey"] as? String ?? "").trimmingCharacters(in: .whitespaces)
        let feed = (info["SUFeedURL"] as? String ?? "").trimmingCharacters(in: .whitespaces)

        controller = key.isEmpty || feed.isEmpty
            ? nil
            : SPUStandardUpdaterController(startingUpdater: true, updaterDelegate: nil, userDriverDelegate: nil)
    }

    var isAvailable: Bool { controller != nil }

    /// Whether Sparkle checks once a day on its own; nil where this build has no updater. Settings' General tab sets it,
    /// and Sparkle keeps the choice in the app's user defaults, where it wins over Info.plist's `SUEnableAutomaticChecks`.
    var checksAutomatically: Bool? {
        get { controller?.updater.automaticallyChecksForUpdates }
        set {
            guard let newValue else { return }
            controller?.updater.automaticallyChecksForUpdates = newValue
        }
    }

    /// A menu item that checks now, or none when this build has no updater.
    func menuItem() -> NSMenuItem? {
        guard let controller else { return nil }

        let item = NSMenuItem(
            title: "Check for Updates…",
            action: #selector(SPUStandardUpdaterController.checkForUpdates(_:)),
            keyEquivalent: "")
        item.target = controller
        return item
    }
}
