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

/// What Nicotine+ on this Mac is set up with, for someone moving to cratedig: the account, and the shared folders.
///
/// Read, never written: Nicotine+ keeps its settings as they are. The folders are offered, not taken: each goes through
/// the same checks as one chosen by hand (`SharedFolders`), since Nicotine+ shares whatever it is given.
struct NicotineSettings: Equatable {
    var username: String?
    var password: String?
    var shares: [URL]

    /// Nicotine+ keeps its settings where XDG says, on a Mac as elsewhere: `~/.config/nicotine/config`, or
    /// `$XDG_CONFIG_HOME`. Older versions used `~/.nicotine/config`.
    static func find() -> NicotineSettings? {
        let home = FileManager.default.homeDirectoryForCurrentUser
        var candidates: [URL] = []

        if let xdg = ProcessInfo.processInfo.environment["XDG_CONFIG_HOME"]?.split(separator: ":").first {
            candidates.append(URL(fileURLWithPath: String(xdg)).appendingPathComponent("nicotine/config"))
        }

        candidates += [
            home.appendingPathComponent(".config/nicotine/config"),
            home.appendingPathComponent(".nicotine/config"),
            home.appendingPathComponent("Library/Application Support/nicotine/config"),
        ]

        for file in candidates {
            if let text = try? String(contentsOf: file, encoding: .utf8) {
                let settings = parse(text)
                if settings.username != nil || !settings.shares.isEmpty {
                    return settings
                }
            }
        }

        return nil
    }

    /// The settings in a Nicotine+ config file: an INI file whose values are Python literals.
    static func parse(_ text: String) -> NicotineSettings {
        var section = ""
        var values: [String: String] = [:]

        for raw in text.components(separatedBy: .newlines) {
            let line = raw.trimmingCharacters(in: .whitespaces)

            if line.hasPrefix("[") && line.hasSuffix("]") {
                section = String(line.dropFirst().dropLast())
            } else if let equals = line.firstIndex(of: "=") {
                let key = line[..<equals].trimmingCharacters(in: .whitespaces)
                let value = line[line.index(after: equals)...].trimmingCharacters(in: .whitespaces)
                values["\(section).\(key)"] = value
            }
        }

        let username = values["server.login"].flatMap { $0.isEmpty || $0 == "None" ? nil : $0 }
        let password = values["server.passw"].flatMap { $0.isEmpty || $0 == "None" ? nil : $0 }

        return NicotineSettings(
            username: username,
            password: password,
            shares: sharedFolders(values["transfers.shared"] ?? ""))
    }

    /// The folders in `shared`, a Python list of (alias, path) tuples, or of bare paths in old versions:
    /// `[('Music', '/Users/me/Music'), ('Rips', "/Volumes/Drive/It's mine")]`.
    static func sharedFolders(_ value: String) -> [URL] {
        // a quoted string, single or double, with backslash escapes
        let quoted = #"'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)""#
        guard let pattern = try? NSRegularExpression(pattern: quoted) else { return [] }

        let strings = pattern.matches(in: value, range: NSRange(value.startIndex..., in: value)).compactMap { match -> String? in
            for group in 1...2 {
                if let range = Range(match.range(at: group), in: value) {
                    return String(value[range]).replacingOccurrences(of: #"\'"#, with: "'").replacingOccurrences(of: #"\""#, with: "\"").replacingOccurrences(of: #"\\"#, with: #"\"#)
                }
            }

            return nil
        }

        // tuples give alias then path; a path is what starts with a slash, which is all that matters here
        return strings.filter { $0.hasPrefix("/") }.map { URL(fileURLWithPath: $0, isDirectory: true) }
    }
}
