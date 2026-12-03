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
import Security

/// Where the app keeps things, and the few values it decides once and remembers.
struct Paths {
    /// The app's own folder: the server's application directory (its settings, database, logs, partial downloads) and
    /// the app's settings beside it. `~/Library/Application Support/cratedig`, or `CRATEDIG_HOME` for testing.
    let home: URL

    /// Where finished downloads go: `~/Downloads/cratedig`.
    let downloads: URL

    /// Inside the app bundle: the server and the ffmpeg it plays with.
    let server: URL
    let ffmpeg: URL
    let ffprobe: URL

    var incomplete: URL { home.appendingPathComponent("incomplete", isDirectory: true) }
    var logs: URL { home.appendingPathComponent("logs", isDirectory: true) }
    var settingsFile: URL { home.appendingPathComponent("desktop.json") }
    var pidFile: URL { home.appendingPathComponent("server.pid") }

    static func current() -> Paths {
        let fm = FileManager.default
        let environment = ProcessInfo.processInfo.environment

        let home = environment["CRATEDIG_HOME"].map { URL(fileURLWithPath: $0, isDirectory: true) }
            ?? fm.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
                .appendingPathComponent("cratedig", isDirectory: true)

        let downloads = fm.urls(for: .downloadsDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("cratedig", isDirectory: true)

        let resources = Bundle.main.resourceURL ?? URL(fileURLWithPath: ".")

        return Paths(
            home: home,
            downloads: downloads,
            server: resources.appendingPathComponent("server/slskd"),
            ffmpeg: resources.appendingPathComponent("ffmpeg/ffmpeg"),
            ffprobe: resources.appendingPathComponent("ffmpeg/ffprobe"))
    }
}

/// What the app decides on its first run and keeps: the port the UI is served on, the login the window uses, and what
/// the user set up: their Soulseek account and the folders they share.
///
/// Nobody types the web login: it exists so that the UI is not open to other programs on the same Mac, the way a
/// server's UI is protected by a password. All of it is kept in a file only the user can read, as a server keeps its
/// configuration file.
struct DesktopSettings: Codable {
    /// The UI's port, on 127.0.0.1. Kept, not chosen per launch: the UI keeps its own settings (sort orders, columns,
    /// views) per address, and a new port would lose them.
    var port: Int

    var webUsername: String
    var webPassword: String

    /// The key the server signs the window's login with, kept so that a login survives a restart of the server.
    var jwtKey: String

    /// The Soulseek account, once the user has signed in with it.
    var soulseekUsername: String?
    var soulseekPassword: String?

    /// The folders the user shares, by path, and whether what they download is shared too.
    var shares: [String] = []
    var shareDownloads = true

    /// Whether first-run setup has been finished (or skipped where it can be).
    var setupComplete = false

    /// Where finished downloads go, when the user chose somewhere other than `~/Downloads/cratedig`.
    var downloadsFolder: String?

    /// How many people can download from the user at once; the server's own default (10) when not set.
    var uploadSlots: Int?

    /// Speed limits in KiB/s; none when not set.
    var uploadSpeedLimit: Int?
    var downloadSpeedLimit: Int?

    /// The port other Soulseek users connect to, kept once chosen: one of `Port.listenRange`, at random.
    var listenPort: Int?

    /// Whether the app asks the router to open `listenPort` (UPnP, NAT-PMP or PCP).
    var openPort = true

    /// How the app looks, its windows and the page alike: as the Mac is set, or light or dark whatever it is set to.
    var appearance: Appearance = .system

    enum Appearance: String, Codable, CaseIterable {
        case system
        case light
        case dark
    }

    var hasAccount: Bool { !(soulseekUsername ?? "").isEmpty && !(soulseekPassword ?? "").isEmpty }

    init(port: Int, webUsername: String, webPassword: String, jwtKey: String) {
        self.port = port
        self.webUsername = webUsername
        self.webPassword = webPassword
        self.jwtKey = jwtKey
    }

    // settings written before a field existed still read: a missing field takes its default
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        port = try c.decode(Int.self, forKey: .port)
        webUsername = try c.decode(String.self, forKey: .webUsername)
        webPassword = try c.decode(String.self, forKey: .webPassword)
        jwtKey = try c.decode(String.self, forKey: .jwtKey)
        soulseekUsername = try c.decodeIfPresent(String.self, forKey: .soulseekUsername)
        soulseekPassword = try c.decodeIfPresent(String.self, forKey: .soulseekPassword)
        shares = try c.decodeIfPresent([String].self, forKey: .shares) ?? []
        shareDownloads = try c.decodeIfPresent(Bool.self, forKey: .shareDownloads) ?? true
        setupComplete = try c.decodeIfPresent(Bool.self, forKey: .setupComplete) ?? false
        downloadsFolder = try c.decodeIfPresent(String.self, forKey: .downloadsFolder)
        uploadSlots = try c.decodeIfPresent(Int.self, forKey: .uploadSlots)
        uploadSpeedLimit = try c.decodeIfPresent(Int.self, forKey: .uploadSpeedLimit)
        downloadSpeedLimit = try c.decodeIfPresent(Int.self, forKey: .downloadSpeedLimit)
        listenPort = try c.decodeIfPresent(Int.self, forKey: .listenPort)
        openPort = try c.decodeIfPresent(Bool.self, forKey: .openPort) ?? true
        // a value this version does not know is the Mac's own, rather than settings that do not read
        appearance = (try? c.decodeIfPresent(Appearance.self, forKey: .appearance)) ?? .system
    }

    static func loadOrCreate(at file: URL) throws -> DesktopSettings {
        if let data = try? Data(contentsOf: file),
           var settings = try? JSONDecoder().decode(DesktopSettings.self, from: data) {
            // a port that something else has taken since is given up for another, and the change kept
            if !Port.isFree(settings.port) {
                settings.port = Port.free()
                try settings.save(to: file)
            }

            if settings.chooseListenPort() {
                try settings.save(to: file)
            }

            return settings
        }

        let settings = DesktopSettings(
            port: Port.isFree(Port.preferred) ? Port.preferred : Port.free(),
            webUsername: "cratedig",
            webPassword: Secret.make(bytes: 24),
            jwtKey: Secret.make(bytes: 48))

        var created = settings
        _ = created.chooseListenPort()
        try created.save(to: file)
        return created
    }

    /// Settles the port Soulseek listens on: the one kept, while nothing else holds it; else a free one of
    /// `Port.listenRange`, at random. True when it changed.
    mutating func chooseListenPort() -> Bool {
        if let kept = listenPort, Port.isFree(kept, anywhere: true) {
            return false
        }

        let chosen = Port.listenRange.shuffled().first { Port.isFree($0, anywhere: true) } ?? Port.listenRange.lowerBound

        defer { listenPort = chosen }
        return chosen != listenPort
    }

    /// The settings as saved, read as they are: no port check, since the server this app runs holds the port.
    static func load(from file: URL) -> DesktopSettings? {
        guard let data = try? Data(contentsOf: file) else { return nil }
        return try? JSONDecoder().decode(DesktopSettings.self, from: data)
    }

    func save(to file: URL) throws {
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        let data = try JSONEncoder().encode(self)
        try data.write(to: file, options: .atomic)
        try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: file.path)
    }
}

enum Secret {
    /// Random bytes, as URL-safe base64.
    static func make(bytes count: Int) -> String {
        var bytes = [UInt8](repeating: 0, count: count)
        let status = SecRandomCopyBytes(kSecRandomDefault, count, &bytes)
        precondition(status == errSecSuccess, "no randomness available")

        return Data(bytes).base64EncodedString()
            .replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_")
            .replacingOccurrences(of: "=", with: "")
    }
}

enum Port {
    /// slskd's own port, when it is free: the one anyone who has run slskd expects.
    static let preferred = 5030

    /// slskd's own port for Soulseek's peers.
    static let soulseek = 50300

    /// Where the app's Soulseek port is chosen from, at random, and never slskd's own 50300. Everyone behind one
    /// router shares its address, and a port forwarded there reaches one computer only: another Soulseek client in the
    /// house, such as a cratedig or slskd server, has most likely been given 50300. Listening on the same port, the app
    /// would have others' connections, and with them its search results, delivered to that one, and it cannot tell.
    /// A port nobody forwards just fails, and others then reach the app the other way round, through Soulseek's server.
    static let listenRange = (soulseek + 1)...(soulseek + 99)

    /// Whether nothing is listening on `port`: on 127.0.0.1, or on every interface when `anywhere`.
    static func isFree(_ port: Int, anywhere: Bool = false) -> Bool {
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        guard fd >= 0 else { return false }
        defer { close(fd) }

        // as a server's socket does: connections still closing on the port do not make it taken
        var yes: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &yes, socklen_t(MemoryLayout<Int32>.size))

        var address = sockaddr_in()
        address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = in_port_t(UInt16(port).bigEndian)
        address.sin_addr = in_addr(s_addr: anywhere ? INADDR_ANY : inet_addr("127.0.0.1"))

        return withUnsafePointer(to: &address) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                bind(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) == 0
            }
        }
    }

    /// A free port from a range nothing well-known uses.
    static func free() -> Int {
        for _ in 0..<200 {
            let port = Int.random(in: 40000...49000)
            if isFree(port) { return port }
        }

        return 40000
    }
}
