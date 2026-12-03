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
import Network
import OSLog

/// A way into the running app for automated testing: off unless the app is started with `CRATEDIG_DEBUG_PORT`
/// (`open --env CRATEDIG_DEBUG_PORT=5099 cratedig.app`), which no one starting it from Finder does.
///
/// It listens on 127.0.0.1 only, on that port, and answers only requests that carry the token it writes, at start, to
/// `debug-token` in the app's folder, readable by the user alone: `Authorization: Bearer <token>`. What it offers is in
/// `AppDelegate.debugRequest`: running script in the page and returning its result, passing a media command to the
/// player as macOS would, reading what the app last told Now Playing.
final class DebugBridge {
    static let log = Logger(subsystem: "io.github.deviationist.cratedig", category: "debug")

    struct Request {
        let method: String
        let path: String
        let body: Data
    }

    typealias Respond = (_ status: Int, _ json: Any) -> Void

    private let listener: NWListener
    private let token: String
    private let handle: (Request, @escaping Respond) -> Void

    private init(listener: NWListener, token: String, handle: @escaping (Request, @escaping Respond) -> Void) {
        self.listener = listener
        self.token = token
        self.handle = handle
    }

    /// The bridge, listening, or nil where the port is taken or the token cannot be written.
    static func start(port: UInt16, tokenFile: URL, handle: @escaping (Request, @escaping Respond) -> Void) -> DebugBridge? {
        var bytes = [UInt8](repeating: 0, count: 24)
        guard SecRandomCopyBytes(kSecRandomDefault, bytes.count, &bytes) == errSecSuccess else { return nil }
        let token = bytes.map { String(format: "%02x", $0) }.joined()

        do {
            try Data(token.utf8).write(to: tokenFile, options: .atomic)
            try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: tokenFile.path)
        } catch {
            log.error("debug bridge: could not write its token: \(error.localizedDescription, privacy: .public)")
            return nil
        }

        let parameters = NWParameters.tcp
        parameters.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: port) ?? .any)

        guard let listener = try? NWListener(using: parameters) else {
            log.error("debug bridge: could not listen on 127.0.0.1:\(port, privacy: .public)")
            return nil
        }

        let bridge = DebugBridge(listener: listener, token: token, handle: handle)
        listener.newConnectionHandler = { [weak bridge] connection in bridge?.accept(connection) }
        listener.start(queue: .main)
        log.notice("debug bridge on 127.0.0.1:\(port, privacy: .public), token in \(tokenFile.path, privacy: .public)")
        return bridge
    }

    private func accept(_ connection: NWConnection) {
        connection.start(queue: .main)
        receive(connection, buffer: Data())
    }

    /// Reads one request (headers, then as much body as Content-Length says), at most a megabyte.
    private func receive(_ connection: NWConnection, buffer: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 65_536) { [weak self] data, _, done, error in
            guard let self else { return }
            var buffer = buffer
            if let data { buffer.append(data) }

            if let request = self.parse(buffer) {
                self.answer(request, on: connection)
            } else if done || error != nil || buffer.count > 1_048_576 {
                connection.cancel()
            } else {
                self.receive(connection, buffer: buffer)
            }
        }
    }

    private struct Parsed {
        let request: Request
        let authorized: Bool
    }

    private func parse(_ buffer: Data) -> Parsed? {
        guard let end = buffer.range(of: Data("\r\n\r\n".utf8)) else { return nil }

        let head = String(decoding: buffer[..<end.lowerBound], as: UTF8.self).components(separatedBy: "\r\n")
        let line = head.first?.split(separator: " ") ?? []
        guard line.count >= 2 else { return nil }

        var headers: [String: String] = [:]
        for field in head.dropFirst() {
            guard let colon = field.firstIndex(of: ":") else { continue }
            headers[field[..<colon].lowercased()] = field[field.index(after: colon)...].trimmingCharacters(in: .whitespaces)
        }

        let length = Int(headers["content-length"] ?? "0") ?? 0
        let body = buffer[end.upperBound...]
        guard body.count >= length else { return nil }

        let given = Array((headers["authorization"] ?? "").utf8)
        let expected = Array("Bearer \(token)".utf8)
        // compared in full whatever differs, so the time taken says nothing about the token
        let authorized = given.count == expected.count && zip(given, expected).reduce(0) { $0 | ($1.0 ^ $1.1) } == 0

        return Parsed(
            request: Request(method: String(line[0]), path: String(line[1]), body: Data(body.prefix(length))),
            authorized: authorized)
    }

    private func answer(_ parsed: Parsed, on connection: NWConnection) {
        let send: Respond = { status, json in
            let body = (try? JSONSerialization.data(withJSONObject: json, options: [.fragmentsAllowed]))
                ?? Data("{\"error\":\"not JSON\"}".utf8)
            let reason = status == 200 ? "OK" : status == 401 ? "Unauthorized" : status == 404 ? "Not Found" : "Error"
            var response = Data("HTTP/1.1 \(status) \(reason)\r\nContent-Type: application/json\r\n".utf8)
            response.append(Data("Content-Length: \(body.count)\r\nConnection: close\r\n\r\n".utf8))
            response.append(body)
            connection.send(content: response, completion: .contentProcessed { _ in connection.cancel() })
        }

        guard parsed.authorized else {
            DebugBridge.log.notice("debug bridge: refused a request without the token")
            send(401, ["error": "unauthorized"])
            return
        }

        handle(parsed.request, send)
    }

    /// A value from the page as JSON can carry it.
    static func jsonValue(_ value: Any?) -> Any {
        guard let value else { return NSNull() }
        if JSONSerialization.isValidJSONObject([value]) { return value }
        return String(describing: value)
    }
}
