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

/// Which folders may be shared, and how they are named to others.
///
/// The server shares only music under the desktop profile (`shares.music_only`), and never hidden files or links that
/// lead out of a share. This is the first line, before any of that: a folder that is plainly not a music folder is
/// refused before anything in it is looked at, and one that holds more than music is shared only once the user has said
/// so knowing that.
enum SharedFolders {
    enum Verdict: Equatable {
        case ok
        /// Allowed, after the user confirms: the folder is likely to hold more than music.
        case confirm(String)
        case refuse(String)
    }

    static func check(_ folder: URL, against chosen: [URL], paths: Paths, downloads: URL) -> Verdict {
        let path = resolved(folder)
        let home = resolved(FileManager.default.homeDirectoryForCurrentUser)
        let parts = path.split(separator: "/").map(String.init)

        if path == "/" || path == "/Users" || path == "/Volumes" {
            return .refuse("That is the whole computer, not a music folder.")
        }

        for system in ["/System", "/Library", "/Applications", "/private", "/usr", "/bin", "/sbin", "/etc", "/var", "/tmp", "/opt", "/cores", "/dev", "/Network"]
            where path == system || path.hasPrefix(system + "/") {
            return .refuse("That is a part of macOS, not a music folder.")
        }

        if path == home {
            return .refuse("That is your whole home folder, with your documents and settings in it. Choose the folder your music is in, such as Music.")
        }

        if parts.contains(where: { $0.hasPrefix(".") }) {
            return .refuse("That folder is hidden. Hidden folders hold settings and keys, not music.")
        }

        for own in [paths.home, paths.incomplete] where isWithin(path, resolved(own)) || isWithin(resolved(own), path) {
            return .refuse("That folder holds cratedig's own files.")
        }

        let library = home + "/Library"
        let iCloud = library + "/Mobile Documents/com~apple~CloudDocs"
        if path == library || (isWithin(path, library) && !isWithin(path, iCloud)) {
            return .refuse("That is inside Library, where apps keep their data, not a music folder.")
        }

        for other in chosen.map(resolved) {
            if other == path {
                return .refuse("That folder is shared already.")
            }

            if isWithin(path, other) || isWithin(other, path) {
                return .refuse("That folder is inside one already shared, or holds one. Share one or the other.")
            }
        }

        if isWithin(path, resolved(downloads)) || isWithin(resolved(downloads), path) {
            return .refuse("That is cratedig's downloads folder, or holds it. Use \u{201C}Share what I download\u{201D} for that.")
        }

        let broad = [home + "/Documents", home + "/Desktop", home + "/Downloads", home + "/Pictures", home + "/Movies", iCloud]
        if broad.contains(path) || (parts.count == 2 && parts[0] == "Volumes") {
            return .confirm("\u{201C}\(folder.lastPathComponent)\u{201D} probably holds more than music. Only music files, and the cover pictures beside them, will be shared, and nothing else in it is seen. A folder just for music is still the safer choice.")
        }

        return .ok
    }

    /// Whether `folder` may take finished downloads: somewhere the user can find them, that is not macOS's, an app's
    /// or a hidden folder, and that does not overlap a shared folder (the downloads are shared on their own, when they
    /// are, and the server refuses shares that overlap).
    static func checkDownloads(_ folder: URL, shares: [URL], paths: Paths) -> Verdict {
        let path = resolved(folder)
        let home = resolved(FileManager.default.homeDirectoryForCurrentUser)

        if path == "/" || path == "/Users" || path == "/Volumes" || path == home {
            return .refuse("Choose a folder of its own for downloads, such as one inside Downloads or Music.")
        }

        for system in ["/System", "/Library", "/Applications", "/private", "/usr", "/bin", "/sbin", "/etc", "/var", "/tmp", "/opt", "/cores", "/dev", "/Network"]
            where path == system || path.hasPrefix(system + "/") {
            return .refuse("That is a part of macOS.")
        }

        if path.split(separator: "/").contains(where: { $0.hasPrefix(".") }) {
            return .refuse("That folder is hidden, so you would not find your downloads in Finder.")
        }

        let library = home + "/Library"
        let iCloud = library + "/Mobile Documents/com~apple~CloudDocs"
        if path == library || (isWithin(path, library) && !isWithin(path, iCloud)) {
            return .refuse("That is inside Library, where apps keep their data.")
        }

        for own in [paths.home, paths.incomplete] where isWithin(path, resolved(own)) || isWithin(resolved(own), path) {
            return .refuse("That folder holds cratedig's own files.")
        }

        for share in shares.map(resolved) where isWithin(path, share) || isWithin(share, path) {
            return .refuse("That folder is inside a shared folder, or holds one. Choose one apart from what you share.")
        }

        return .ok
    }

    /// The server's form of the shares: each with an alias, its folder's own name, numbered where two would be the
    /// same, since the server refuses shares that collide. Others see the alias, never where the folder is.
    static func serverValue(_ folders: [URL]) -> String {
        var taken = Set<String>()

        return folders.map { folder -> String in
            let base = folder.lastPathComponent.replacingOccurrences(of: "]", with: ")").replacingOccurrences(of: "[", with: "(")
            var alias = base
            var n = 2

            while taken.contains(alias.lowercased()) {
                alias = "\(base) (\(n))"
                n += 1
            }

            taken.insert(alias.lowercased())
            return "[\(alias)]\(folder.path)"
        }
        .joined(separator: ";")
    }

    static func resolved(_ url: URL) -> String {
        var path = url.standardizedFileURL.resolvingSymlinksInPath().path
        while path.count > 1 && path.hasSuffix("/") {
            path.removeLast()
        }

        return path
    }

    private static func isWithin(_ path: String, _ folder: String) -> Bool {
        path == folder || path.hasPrefix(folder + "/")
    }
}
