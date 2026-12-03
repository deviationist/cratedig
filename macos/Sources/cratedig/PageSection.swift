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

/// A section of the page's own menu, as the page lists it for the app's Go menu (src/web/src/lib/desktopApp.js).
struct PageSection: Equatable {
    let title: String
    let path: String

    /// The sections the page sent: each a title and a path of the page's own, such as "/downloads". Anything else is
    /// left out, as is all past the first twenty: the page's word goes into a menu and, as a path, back into the page.
    static func sections(from items: Any?) -> [PageSection] {
        guard let items = items as? [[String: Any]] else { return [] }

        return items.prefix(20).compactMap { item in
            guard let title = (item["title"] as? String)?.trimmingCharacters(in: .whitespaces),
                  !title.isEmpty, title.count <= 40,
                  let path = item["path"] as? String, isSectionPath(path) else { return nil }
            return PageSection(title: title, path: path)
        }
    }

    /// A path of the page's own: a slash, then lowercase letters, such as "/downloads".
    static func isSectionPath(_ path: String) -> Bool {
        path.count > 1 && path.count <= 40 && path.hasPrefix("/")
            && path.dropFirst().allSatisfy { ("a"..."z").contains($0) }
    }
}
