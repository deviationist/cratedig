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

import AppKit

/// Show in Finder, asked for by the page for a download: the file selected in its folder, or, when the file has gone
/// since (moved, renamed, deleted), the folder it was in.
///
/// Only ever shown, never opened. What the page sends is a path, and the page is the server's, so it is treated as
/// such: Finder is asked to show it, which selects it in a window and starts nothing, where opening it would launch an
/// app or run a script that a path could name.
enum ShowInFinder {
    enum Target: Equatable {
        case file(URL)
        case folder(URL)
    }

    /// What to show for `path`; nil for a path that is not absolute, or whose folder is gone too.
    static func target(for path: String, fileManager: FileManager = .default) -> Target? {
        guard path.hasPrefix("/") else { return nil }

        let url = URL(fileURLWithPath: path).standardizedFileURL
        if fileManager.fileExists(atPath: url.path) {
            return .file(url)
        }

        var isFolder: ObjCBool = false
        let folder = url.deletingLastPathComponent()
        if fileManager.fileExists(atPath: folder.path, isDirectory: &isFolder), isFolder.boolValue {
            return .folder(folder)
        }

        return nil
    }

    static func show(_ target: Target) {
        switch target {
        case let .file(url):
            NSWorkspace.shared.activateFileViewerSelecting([url])
        case let .folder(url):
            NSWorkspace.shared.selectFile(nil, inFileViewerRootedAtPath: url.path)
        }
    }
}
