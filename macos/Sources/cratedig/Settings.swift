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

    /// Inside the app bundle too, where the build put one: the helper that measures a download's tempo
    /// (`rbx/rbx-analyze`, laid out by bin/build-rbx-analyze). A build made with `--no-tempo` has none, and the server
    /// then measures no tempo.
    let tempoTool: URL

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
            ffprobe: resources.appendingPathComponent("ffmpeg/ffprobe"),
            tempoTool: resources.appendingPathComponent("rbx/rbx-analyze"))
    }
}

/// What the app decides on its first run and keeps: the port the UI is served on, the login the window uses, and what
/// the user set up: their Soulseek account and the folders they share.
///
/// Nobody types the web login: it exists so that the UI is not open to other programs on the same Mac, the way a
/// server's UI is protected by a password. All of it is kept in a file only the user can read, as a server keeps its
/// configuration file.
struct DesktopSettings: Codable, Equatable {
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

    /// Converting finished downloads (docs/audio-conversion.md), as Settings' Conversion tab sets it.
    var conversion = Conversion()

    /// Whether the Mac passes other users' searches on (Soulseek's distributed network). Off, as the desktop preset has
    /// it: it costs wakeups and traffic on a laptop, and the user's own files are searched either way.
    var helpOthersSearch = false

    /// How many downloads run at once; no limit when not set.
    var downloadSlots: Int?

    /// Whether removing a download from the list deletes its file too (the page asks first).
    var deleteFileOnRemoval = false

    /// How many times a failed download is tried again; the server's own (3) when not set.
    var downloadRetries: Int?

    /// Whether the measured BPM is written into the tags of downloads that have no BPM tag: in whole beats, with a
    /// marker beside it, never over a tag that is there (docs/tempo-helper.md). On, as the desktop preset has it; only
    /// where the app carries the tempo helper.
    var writeBpm = true

    /// What other users see on the user's Soulseek profile: the text (the server's own when not set), and a picture,
    /// kept in the app's folder so that moving the original does not lose it.
    var profileDescription: String?
    var profilePicture: String?

    /// Chat rooms joined each time the server starts.
    var rooms: [String] = []

    /// How many days finished downloads, finished uploads and searches stay in their lists before they are taken off;
    /// kept until removed when not set. Only the lists: no file is deleted.
    var keepDownloadsDays: Int?
    var keepUploadsDays: Int?
    var keepSearchesDays: Int?

    /// The choices offered for how long a list keeps its entries, in days: none is until they are removed.
    static let keepDays: [Int?] = [nil, 1, 7, 30]

    /// The server's environment for the choices above, and the Mac's time zone, which a search watch's schedule is
    /// read in (the server's own is UTC, wrong for everyone). A value at the server's default is left out, so its own
    /// configuration still has the say there; and nothing the server would refuse at startup is sent (a picture that
    /// is gone, an empty room name), since a server that refuses its configuration does not start.
    func environment(timeZone: String, fileExists: (String) -> Bool = { FileManager.default.fileExists(atPath: $0) }) -> [String: String] {
        var environment = conversion.environment

        if !timeZone.isEmpty { environment["SLSKD_WATCH_TIMEZONE"] = timeZone }
        if helpOthersSearch { environment["SLSKD_SLSK_DNET_NO_CHILDREN"] = "false" }
        if let downloadSlots { environment["SLSKD_DOWNLOAD_SLOTS"] = String(max(downloadSlots, 1)) }
        if deleteFileOnRemoval { environment["SLSKD_DELETE_FILE_ON_REMOVAL"] = "true" }
        if let downloadRetries { environment["SLSKD_DOWNLOAD_RETRY_ATTEMPTS"] = String(max(downloadRetries, 1)) }
        if !writeBpm { environment["SLSKD_PLAYER_ANALYSIS_WRITE_BPM"] = "false" }
        if let profileDescription { environment["SLSKD_SLSK_DESCRIPTION"] = profileDescription }
        if let profilePicture, fileExists(profilePicture) { environment["SLSKD_SLSK_PICTURE"] = profilePicture }

        // how long finished transfers and searches stay listed, in the minutes the server counts in; a transfer's every
        // finished state alike: succeeded, errored, cancelled and failed
        let minutesPerDay = 24 * 60
        for (direction, days) in [("DOWNLOAD", keepDownloadsDays), ("UPLOAD", keepUploadsDays)] {
            guard let days, days > 0 else { continue }
            for state in ["SUCCEEDED", "ERRORED", "CANCELLED", "FAILED"] {
                environment["SLSKD_RETENTION_\(direction)_\(state)"] = String(days * minutesPerDay)
            }
        }
        if let keepSearchesDays, keepSearchesDays > 0 {
            environment["SLSKD_RETENTION_SEARCH"] = String(keepSearchesDays * minutesPerDay)
        }

        // a list in one variable, separated by semicolons, as the server reads it
        let rooms = rooms.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty && !$0.contains(";") }
        if !rooms.isEmpty { environment["SLSKD_ROOMS"] = rooms.joined(separator: ";") }

        return environment
    }

    /// The settings Settings shows that the server has otherwise, with the value it has: those `slskd.yml` (or anything
    /// else above the environment) overrides, which win over what Settings sent. Read from the server's current
    /// options (`GET /api/v0/options`), keyed by the setting's name in Settings.
    func overridden(by options: [String: Any]) -> [String: String] {
        func value(_ path: String) -> Any? {
            path.split(separator: ".").reduce(options as Any?) { ($0 as? [String: Any])?[String($1)] }
        }

        let unlimited = Int(Int32.max)
        var differ: [String: String] = [:]

        func compare(_ name: String, _ path: String, _ shown: Int) {
            if let actual = value(path) as? Int, actual != shown {
                differ[name] = actual == unlimited ? "no limit" : String(actual)
            }
        }

        func compare(_ name: String, _ path: String, _ shown: Bool) {
            if let actual = value(path) as? Bool, actual != shown {
                differ[name] = actual ? "on" : "off"
            }
        }

        compare("uploadSlots", "transfers.upload.slots", uploadSlots ?? 10)
        compare("uploadSpeedLimit", "transfers.upload.speedLimit", uploadSpeedLimit ?? unlimited)
        compare("downloadSpeedLimit", "transfers.download.speedLimit", downloadSpeedLimit ?? unlimited)
        compare("downloadSlots", "transfers.download.slots", downloadSlots ?? unlimited)
        compare("deleteFileOnRemoval", "transfers.download.deleteFileOnRemoval", deleteFileOnRemoval)
        compare("downloadRetries", "transfers.download.retry.attempts", downloadRetries ?? 3)
        compare("writeBpm", "player.analysis.builtin.writeBpm", writeBpm)
        compare("helpOthersSearch", "soulseek.distributedNetwork.disableChildren", !helpOthersSearch)
        compare("conversionEnabled", "transfers.conversion.enabled", conversion.enabled)
        if conversion.enabled {
            compare("conversionOnCompletion", "transfers.conversion.onCompletion", conversion.onCompletion)
        }

        if let profileDescription, let actual = value("soulseek.description") as? String, actual != profileDescription {
            differ["profileDescription"] = actual
        }

        // how long lists keep their entries: minutes on the server, days here, and none for until removed
        func compareDays(_ name: String, _ path: String, _ shown: Int?) {
            let actual = value(path) as? Int
            if actual != shown.map({ $0 * 24 * 60 }) {
                differ[name] = actual.map { $0 % (24 * 60) == 0 ? "\($0 / (24 * 60)) days" : "\($0) minutes" } ?? "until removed"
            }
        }
        compareDays("keepDownloadsDays", "retention.transfers.download.succeeded", keepDownloadsDays)
        compareDays("keepUploadsDays", "retention.transfers.upload.succeeded", keepUploadsDays)
        compareDays("keepSearchesDays", "retention.search", keepSearchesDays)

        if let actual = value("rooms") as? [String], Set(actual) != Set(rooms) {
            differ["rooms"] = actual.isEmpty ? "none" : actual.joined(separator: ", ")
        }

        return differ
    }

    /// What Settings' Conversion tab chooses. Each value starts at the server's own default, except `enabled`, which
    /// the desktop preset turns on; only a choice that differs reaches the server (`environment`).
    struct Conversion: Codable, Equatable {
        /// Convert offered on finished downloads.
        var enabled = true
        /// Each download converted as it finishes, as well.
        var onCompletion = false
        /// A DJ player's profile, by its name on the server, or `custom` for `format`.
        var target = Self.custom
        /// The format for `custom`: one of `formats`.
        var format = "aiff"
        /// The highest bitrate of an MP3 or AAC copy, in kbps.
        var bitrate = 320
        var tags = true
        var artwork = true
        /// `beside` the original, or `folder`: in `folder`.
        var destination = "beside"
        var folder: String?
        /// What becomes of the original once its copy is checked: `keep`, `replace` or `remove`.
        var original = "keep"

        static let custom = "custom"
        static let formats = ["aiff", "wav", "flac", "alac", "aac", "mp3"]
        static let lossy: Set<String> = ["aac", "mp3"]
        static let bitrates = [128, 192, 256, 320]

        init() {}

        // a field this version did not write yet takes its default
        init(from decoder: Decoder) throws {
            let c = try decoder.container(keyedBy: CodingKeys.self)
            let fallback = Conversion()
            enabled = try c.decodeIfPresent(Bool.self, forKey: .enabled) ?? fallback.enabled
            onCompletion = try c.decodeIfPresent(Bool.self, forKey: .onCompletion) ?? fallback.onCompletion
            target = try c.decodeIfPresent(String.self, forKey: .target) ?? fallback.target
            format = try c.decodeIfPresent(String.self, forKey: .format) ?? fallback.format
            bitrate = try c.decodeIfPresent(Int.self, forKey: .bitrate) ?? fallback.bitrate
            tags = try c.decodeIfPresent(Bool.self, forKey: .tags) ?? fallback.tags
            artwork = try c.decodeIfPresent(Bool.self, forKey: .artwork) ?? fallback.artwork
            destination = try c.decodeIfPresent(String.self, forKey: .destination) ?? fallback.destination
            folder = try c.decodeIfPresent(String.self, forKey: .folder)
            original = try c.decodeIfPresent(String.self, forKey: .original) ?? fallback.original
        }

        /// Copies go to a folder of their own, and one is chosen.
        var usesFolder: Bool { destination == "folder" && !(folder ?? "").isEmpty }

        /// The server's environment for these choices. A value at the server's default is left out, so its own
        /// configuration (Advanced) still has the say there; and a combination the server would refuse at startup is
        /// never sent, since a server that refuses its configuration does not start: each download converted as it
        /// finishes only while Convert is offered, a folder only once one is chosen, `replace` only beside the original.
        var environment: [String: String] {
            var environment: [String: String] = [:]
            let defaults = Conversion()

            guard enabled else {
                environment["SLSKD_CONVERSION"] = "false"
                return environment
            }

            if onCompletion { environment["SLSKD_CONVERSION_ON_COMPLETION"] = "true" }
            if !target.isEmpty, target != defaults.target { environment["SLSKD_CONVERSION_TARGET"] = target }
            if Self.formats.contains(format), format != defaults.format { environment["SLSKD_CONVERSION_FORMAT"] = format }
            let bitrate = min(max(self.bitrate, 96), 320)
            if bitrate != defaults.bitrate { environment["SLSKD_CONVERSION_BITRATE"] = String(bitrate) }
            if !tags { environment["SLSKD_CONVERSION_TAGS"] = "false" }
            if !artwork { environment["SLSKD_CONVERSION_ARTWORK"] = "false" }

            if usesFolder, let folder {
                environment["SLSKD_CONVERSION_DESTINATION"] = "folder"
                environment["SLSKD_CONVERSION_DIR"] = folder
            }

            if original == "remove" || (original == "replace" && !usesFolder) {
                environment["SLSKD_CONVERSION_ORIGINAL"] = original
            }

            return environment
        }
    }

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
        conversion = try c.decodeIfPresent(Conversion.self, forKey: .conversion) ?? Conversion()
        helpOthersSearch = try c.decodeIfPresent(Bool.self, forKey: .helpOthersSearch) ?? false
        downloadSlots = try c.decodeIfPresent(Int.self, forKey: .downloadSlots)
        deleteFileOnRemoval = try c.decodeIfPresent(Bool.self, forKey: .deleteFileOnRemoval) ?? false
        downloadRetries = try c.decodeIfPresent(Int.self, forKey: .downloadRetries)
        writeBpm = try c.decodeIfPresent(Bool.self, forKey: .writeBpm) ?? true
        profileDescription = try c.decodeIfPresent(String.self, forKey: .profileDescription)
        profilePicture = try c.decodeIfPresent(String.self, forKey: .profilePicture)
        rooms = try c.decodeIfPresent([String].self, forKey: .rooms) ?? []
        keepDownloadsDays = try c.decodeIfPresent(Int.self, forKey: .keepDownloadsDays)
        keepUploadsDays = try c.decodeIfPresent(Int.self, forKey: .keepUploadsDays)
        keepSearchesDays = try c.decodeIfPresent(Int.self, forKey: .keepSearchesDays)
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

/// A DJ player a download can be converted for, as the server lists it (`DeviceProfile` there): its name, which
/// `transfers.conversion.target` takes, and how a person would call it.
struct ConversionProfile: Identifiable, Equatable {
    let name: String
    let label: String

    var id: String { name }

    init(name: String, label: String) {
        self.name = name
        self.label = label
    }

    init?(_ json: [String: Any]) {
        guard let name = json["name"] as? String, !name.isEmpty else { return nil }
        self.init(name: name, label: (json["label"] as? String).flatMap { $0.isEmpty ? nil : $0 } ?? name)
    }
}
