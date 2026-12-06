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

/// The server, run as this app's own child process.
///
/// A child rather than a separate background service, so that macOS asks for folder access (Downloads, external drives)
/// in this app's name and the permission belongs to it. Its output is read continuously, because a pipe nobody reads
/// fills and stops the process that writes to it; the last lines are kept for when it fails.
final class ServerController {
    enum State {
        case stopped
        case starting
        case running
        /// `folderAccess`: macOS refused a folder the server needs, which only the user can allow.
        case failed(String, folderAccess: Bool)
    }

    private let paths: Paths
    private(set) var settings: DesktopSettings
    private var process: Process?
    private var stopping = false
    private var restarts: [Date] = []
    private let output = OutputTail(lines: 200)

    /// Called on the main queue whenever the state changes.
    var onStateChange: ((State) -> Void)?

    /// Only ever changed on the main queue.
    private(set) var state: State = .stopped {
        didSet { onStateChange?(state) }
    }

    init(paths: Paths, settings: DesktopSettings) {
        self.paths = paths
        self.settings = settings
    }

    var baseURL: URL { URL(string: "http://127.0.0.1:\(settings.port)")! }

    /// Where finished downloads go: the folder the user chose in Settings, or `~/Downloads/cratedig`;
    /// `SLSKD_DOWNLOADS_DIR` when the app is started with one, for testing.
    var downloads: URL {
        if let override = ProcessInfo.processInfo.environment["SLSKD_DOWNLOADS_DIR"] {
            return URL(fileURLWithPath: override, isDirectory: true)
        }

        return settings.downloadsFolder.map { URL(fileURLWithPath: $0, isDirectory: true) } ?? paths.downloads
    }

    /// Whether `error` is macOS refusing access, rather than anything else going wrong.
    static func isRefusal(_ error: Error) -> Bool {
        let error = error as NSError
        let underlying = error.userInfo[NSUnderlyingErrorKey] as? NSError

        return error.code == NSFileWriteNoPermissionError
            || error.code == NSFileReadNoPermissionError
            || [Int(EPERM), Int(EACCES)].contains(underlying?.code ?? 0)
    }

    /// The server's last lines of output, for when it fails.
    var lastOutput: String { output.text }

    // MARK: - Starting

    func start() {
        stopping = false
        state = .starting

        do {
            try FileManager.default.createDirectory(at: paths.home, withIntermediateDirectories: true)
            ServerController.stopLeftoverServer(paths: paths)

            // the server makes its default folders itself, but refuses one it is given that is not there; and this is
            // the moment for macOS to ask for Downloads, in this app's name, with nothing else on screen
            do {
                try FileManager.default.createDirectory(at: downloads, withIntermediateDirectories: true)
                try FileManager.default.createDirectory(at: paths.incomplete, withIntermediateDirectories: true)
            } catch {
                state = .failed(
                    "cratedig could not make its downloads folder, \(downloads.path).",
                    folderAccess: ServerController.isRefusal(error))
                return
            }

            let process = Process()
            process.executableURL = paths.server
            process.arguments = ["--profile", "desktop"]
            process.environment = environment()
            process.currentDirectoryURL = paths.home

            let pipe = Pipe()
            process.standardOutput = pipe
            process.standardError = pipe
            pipe.fileHandleForReading.readabilityHandler = { [output] handle in
                let data = handle.availableData
                if !data.isEmpty { output.append(data) }
            }

            process.terminationHandler = { [weak self] process in
                pipe.fileHandleForReading.readabilityHandler = nil
                DispatchQueue.main.async { self?.exited(process) }
            }

            try process.run()
            self.process = process
            try? String(process.processIdentifier).write(to: paths.pidFile, atomically: true, encoding: .utf8)

            Task { await self.waitUntilHealthy(process) }
        } catch {
            state = .failed("cratedig could not start its server: \(error.localizedDescription)", folderAccess: false)
        }
    }

    /// The server's environment: the desktop's folders and login, and nothing inherited but what a process needs.
    private func environment() -> [String: String] {
        let inherited = ProcessInfo.processInfo.environment
        var environment: [String: String] = [
            "HOME": inherited["HOME"] ?? NSHomeDirectory(),
            "TMPDIR": inherited["TMPDIR"] ?? NSTemporaryDirectory(),
            "PATH": "/usr/bin:/bin:/usr/sbin:/sbin",
            "LANG": inherited["LANG"] ?? "en_US.UTF-8",
        ]

        // a developer's SLSKD_ settings, when the app is started from a terminal; the ones below take precedence
        for (key, value) in inherited where key.hasPrefix("SLSKD_") {
            environment[key] = value
        }

        environment["SLSKD_APP_DIR"] = paths.home.path
        environment["SLSKD_HTTP_PORT"] = String(settings.port)
        environment["SLSKD_DOWNLOADS_DIR"] = downloads.path
        environment["SLSKD_INCOMPLETE_DIR"] = paths.incomplete.path
        environment["SLSKD_PLAYER_FFMPEG"] = paths.ffmpeg.path
        environment["SLSKD_PLAYER_FFPROBE"] = paths.ffprobe.path
        // the tempo helper, where the app carries one: without it the server measures no tempo
        if FileManager.default.isExecutableFile(atPath: paths.tempoTool.path) {
            environment["SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL"] = paths.tempoTool.path
        }
        // the account the user signed in with, and what they share: their folders, and their downloads if they chose to
        if settings.hasAccount {
            environment["SLSKD_SLSK_USERNAME"] = settings.soulseekUsername
            environment["SLSKD_SLSK_PASSWORD"] = settings.soulseekPassword
        }

        var shared = settings.shares.map { URL(fileURLWithPath: $0, isDirectory: true) }
        if settings.shareDownloads {
            shared.append(downloads)
        }

        if !shared.isEmpty {
            environment["SLSKD_SHARED_DIR"] = SharedFolders.serverValue(shared)
        }

        // the port other Soulseek users connect to, and that the router is asked to open
        if let port = settings.listenPort {
            environment["SLSKD_SLSK_LISTEN_PORT"] = String(port)
        }

        // how much the user gives and takes; the server's own defaults where they set nothing
        // the choices Settings made beyond the account, folders and speed (conversion, searching, downloads, the
        // profile, rooms), and the Mac's time zone for search watches: DesktopSettings.environment
        environment.merge(settings.environment(timeZone: TimeZone.current.identifier)) { _, chosen in chosen }

        if let slots = settings.uploadSlots {
            environment["SLSKD_UPLOAD_SLOTS"] = String(slots)
        }

        if let limit = settings.uploadSpeedLimit {
            environment["SLSKD_UPLOAD_SPEED_LIMIT"] = String(limit)
        }

        if let limit = settings.downloadSpeedLimit {
            environment["SLSKD_DOWNLOAD_SPEED_LIMIT"] = String(limit)
        }

        environment["SLSKD_USERNAME"] = settings.webUsername
        environment["SLSKD_PASSWORD"] = settings.webPassword
        environment["SLSKD_JWT_KEY"] = settings.jwtKey

        // the update check compares against slskd's own releases, which say nothing about this app; the app updates
        // itself (docs/desktop-app-plan.md, Phase 6)
        environment["SLSKD_NO_VERSION_CHECK"] = "true"

        return environment
    }

    private func waitUntilHealthy(_ process: Process) async {
        let health = baseURL.appendingPathComponent("health")
        let deadline = Date().addingTimeInterval(120)

        while Date() < deadline, process.isRunning {
            if let (_, response) = try? await URLSession.shared.data(from: health),
               (response as? HTTPURLResponse)?.statusCode == 200 {
                await MainActor.run { self.state = .running }
                return
            }

            try? await Task.sleep(nanoseconds: 250_000_000)
        }

        if process.isRunning {
            await MainActor.run { self.state = .failed("cratedig's server started but did not answer within two minutes.", folderAccess: false) }
        }
    }

    /// Logs in to the UI the way the login page would, for the window to use.
    func login() async throws -> String {
        var request = URLRequest(url: baseURL.appendingPathComponent("api/v0/session"))
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try JSONSerialization.data(withJSONObject: [
            "username": settings.webUsername,
            "password": settings.webPassword,
        ])

        let (data, response) = try await URLSession.shared.data(for: request)

        guard (response as? HTTPURLResponse)?.statusCode == 200,
              let body = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              let token = body["token"] as? String else {
            throw URLError(.userAuthenticationRequired)
        }

        return token
    }

    // MARK: - Settings

    /// Starts the server again with `settings`: the account and the shares are read when it starts.
    ///
    /// The state is `starting` from here on, not only once the old server has gone: until then it would still say
    /// `running`, and whoever waits for the new server (`waitUntilRunning`) would take the old one, on its way out, for
    /// it.
    func restart(with settings: DesktopSettings) {
        self.settings = settings
        state = .starting
        stop { self.start() }
    }

    /// Waits for the server to answer after a start: true once it does, false if it failed.
    func waitUntilRunning() async -> Bool {
        while true {
            switch await MainActor.run(body: { self.state }) {
            case .running:
                return true
            case .failed:
                return false
            default:
                try? await Task.sleep(nanoseconds: 100_000_000)
            }
        }
    }

    enum SignIn: Equatable {
        case signedIn
        /// Soulseek refused the account, with its reason: `INVALIDPASS` (the name exists and the password is wrong),
        /// `INVALIDUSERNAME` (the name is not allowed), and a few more; see the server's `LoginRefusal`.
        case refused(String?)
        /// The same account signed in from another client.
        case signedInElsewhere
        /// No answer from the Soulseek server.
        case unreachable
    }

    /// Watches the server sign in to Soulseek with the account it was started with.
    ///
    /// Until `timeout`, a server that does not answer yet is asked again: only Soulseek not answering in that time is
    /// `unreachable`.
    func waitForSignIn(timeout: TimeInterval = 30) async -> SignIn {
        let deadline = Date().addingTimeInterval(timeout)
        var request: URLRequest?

        while Date() < deadline {
            if request == nil, let token = try? await login() {
                var authorized = URLRequest(url: baseURL.appendingPathComponent("api/v0/application"))
                authorized.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
                request = authorized
            }

            if let request,
               let (data, _) = try? await URLSession.shared.data(for: request),
               let body = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let server = body["server"] as? [String: Any] {
                if server["isLoggedIn"] as? Bool == true { return .signedIn }

                switch server["refusal"] as? String {
                case "login": return .refused(server["refusalReason"] as? String)
                case "kicked": return .signedInElsewhere
                default: break
                }
            }

            try? await Task.sleep(nanoseconds: 250_000_000)
        }

        return .unreachable
    }

    // MARK: - Status

    /// Where the server stands with Soulseek, as its application state says.
    struct Status: Equatable {
        var loggedIn: Bool
        var connecting: Bool
        var refusal: String?
        var refusalReason: String?
        var username: String?
        /// Private messages not yet read, for the Dock icon.
        var unreadMessages = 0
        /// And by who sent them, for a notification.
        var unreadByUser: [String: Int] = [:]
    }

    private var token: String?

    /// The server's state, or nil when it cannot be asked.
    func status() async -> Status? {
        guard let body = try? await authorized("api/v0/application", method: "GET"),
              let json = try? JSONSerialization.jsonObject(with: body) as? [String: Any],
              let server = json["server"] as? [String: Any] else { return nil }

        let user = json["user"] as? [String: Any]
        return Status(
            loggedIn: server["isLoggedIn"] as? Bool == true,
            connecting: server["isConnecting"] as? Bool == true || server["isLoggingIn"] as? Bool == true,
            refusal: server["refusal"] as? String,
            refusalReason: server["refusalReason"] as? String,
            username: user?["username"] as? String,
            unreadMessages: DockBadge.unread(json),
            unreadByUser: Notifier.unreadByUser(json))
    }

    /// The server's options as they are now, all sources merged (`GET /api/v0/options`): for Settings, to say where
    /// `slskd.yml` overrides one of its own. Nil when it cannot be asked.
    func currentOptions() async -> [String: Any]? {
        guard let body = try? await authorized("api/v0/options", method: "GET") else { return nil }
        return try? JSONSerialization.jsonObject(with: body) as? [String: Any]
    }

    /// The DJ players a download can be converted for, as the server knows them (`GET /api/v0/conversions/profiles`,
    /// answered whether conversion is on or not): empty when it cannot be asked.
    func conversionProfiles() async -> [ConversionProfile] {
        guard let body = try? await authorized("api/v0/conversions/profiles", method: "GET"),
              let list = try? JSONSerialization.jsonObject(with: body) as? [[String: Any]] else { return [] }
        return list.compactMap(ConversionProfile.init)
    }

    /// What is transferring, as the server's metrics say (`KeepAwake.moving`); nil when it cannot be asked.
    func transfers() async -> [String: Any]? {
        guard let body = try? await authorized("api/v0/telemetry/metrics/transfers", method: "GET") else { return nil }
        return try? JSONSerialization.jsonObject(with: body) as? [String: Any]
    }

    /// Asks the server to sign in to Soulseek again with the account it has: after the account was signed in
    /// elsewhere, the server waits for this rather than taking it back from the other app.
    func reconnect() async {
        _ = try? await authorized("api/v0/server", method: "PUT")
    }

    /// A request with the window's login, logging in again once if the server has forgotten it (it restarted).
    /// Files and folders to convert, registered with the server (`POST /api/v0/conversions/files`): its answer,
    /// `{ files: [{ id, path, name }], refused: [{ path, reason }] }`, or nil where it could not be asked or refused
    /// (conversion off).
    func registerFilesToConvert(_ files: [URL]) async -> [String: Any]? {
        let paths = files.map { $0.standardizedFileURL.path }
        guard let body = try? JSONSerialization.data(withJSONObject: ["paths": paths]),
              let answer = try? await authorized("api/v0/conversions/files", method: "POST", body: body) else { return nil }
        return try? JSONSerialization.jsonObject(with: answer) as? [String: Any]
    }

    private func authorized(_ path: String, method: String, body: Data? = nil) async throws -> Data {
        for attempt in 0..<2 {
            if token == nil || attempt == 1 {
                token = try await login()
            }

            var request = URLRequest(url: baseURL.appendingPathComponent(path))
            request.httpMethod = method
            request.setValue("Bearer \(token ?? "")", forHTTPHeaderField: "Authorization")
            if let body {
                request.httpBody = body
                request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            }

            let (data, response) = try await URLSession.shared.data(for: request)
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0

            if code == 401 { continue }
            guard (200..<300).contains(code) else { throw URLError(.badServerResponse) }
            return data
        }

        throw URLError(.userAuthenticationRequired)
    }

    // MARK: - Exiting

    private func exited(_ process: Process) {
        guard process === self.process else { return }

        self.process = nil
        try? FileManager.default.removeItem(at: paths.pidFile)

        if stopping {
            state = .stopped
            return
        }

        if case .running = state {
            // it ran, then stopped: start it again, a few times, then say so rather than looping
            restarts = restarts.filter { $0 > Date().addingTimeInterval(-300) } + [Date()]

            if restarts.count <= 3 {
                let delay = Double(restarts.count)
                DispatchQueue.main.asyncAfter(deadline: .now() + delay) { self.start() }
                state = .starting
                return
            }

            state = .failed("cratedig's server keeps stopping (exit code \(process.terminationStatus)).", folderAccess: false)
            return
        }

        state = .failed(
            "cratedig's server stopped while starting (exit code \(process.terminationStatus)).",
            folderAccess: output.text.contains("Operation not permitted") || output.text.contains("Access to the path"))
    }

    /// Stops the server: asks first, then insists after `timeout` seconds. Calls `done` on the main queue.
    func stop(timeout: TimeInterval = 10, done: @escaping () -> Void) {
        stopping = true

        guard let process, process.isRunning else {
            DispatchQueue.main.async(execute: done)
            return
        }

        process.terminate()

        DispatchQueue.global().async {
            let deadline = Date().addingTimeInterval(timeout)
            while process.isRunning, Date() < deadline {
                Thread.sleep(forTimeInterval: 0.1)
            }

            if process.isRunning {
                kill(process.processIdentifier, SIGKILL)
            }

            DispatchQueue.main.async(execute: done)
        }
    }

    /// A server left running by a session of this app that ended without stopping it (a crash, a forced quit). It
    /// holds the port, the database and the server's single-instance lock, so a new one cannot start beside it.
    static func stopLeftoverServer(paths: Paths) {
        guard let text = try? String(contentsOf: paths.pidFile, encoding: .utf8),
              let pid = pid_t(text.trimmingCharacters(in: .whitespacesAndNewlines)),
              pid > 0 else { return }

        defer { try? FileManager.default.removeItem(at: paths.pidFile) }

        // only if it is still our server: a pid is reused once its process is gone
        var buffer = [CChar](repeating: 0, count: Int(MAXPATHLEN) * 4)
        guard proc_pidpath(pid, &buffer, UInt32(buffer.count)) > 0,
              String(cString: buffer) == paths.server.resolvingSymlinksInPath().path
                || String(cString: buffer) == paths.server.path else { return }

        kill(pid, SIGTERM)

        for _ in 0..<100 where kill(pid, 0) == 0 {
            Thread.sleep(forTimeInterval: 0.1)
        }

        if kill(pid, 0) == 0 {
            kill(pid, SIGKILL)
        }
    }
}

/// The last lines of a stream, kept as they arrive.
final class OutputTail: @unchecked Sendable {
    private let limit: Int
    private var lines: [String] = []
    private var partial = ""
    private let lock = NSLock()

    init(lines: Int) {
        limit = lines
    }

    func append(_ data: Data) {
        lock.lock()
        defer { lock.unlock() }

        partial += String(decoding: data, as: UTF8.self)
        var parts = partial.components(separatedBy: "\n")
        partial = parts.removeLast()
        lines.append(contentsOf: parts)

        if lines.count > limit {
            lines.removeFirst(lines.count - limit)
        }
    }

    var text: String {
        lock.lock()
        defer { lock.unlock() }

        return (lines + [partial]).joined(separator: "\n")
    }
}
