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
import UserNotifications

/// What the app tells Notification Center while nobody is looking at its window: downloads that finished, a private
/// message, and Soulseek signing the app out. Worked out from what the shell already asks the server every 5 seconds,
/// the application state and the transfer metrics, so the server needs nothing new. Clicking one opens the page it is
/// about. Whether they show at all, and how, is the Mac's to say (System Settings, Notifications).
final class Notifier: NSObject, UNUserNotificationCenterDelegate {
    /// What one round of the status says, to compare with the round before.
    struct Reading: Equatable {
        /// Downloads finished since the server started, from its metrics; nil when they could not be read.
        var finishedDownloads: Int?
        /// Unread private messages, by who sent them.
        var unreadByUser: [String: Int]
    }

    /// Something worth a notification.
    enum Note: Equatable {
        case downloadsFinished(Int)
        case messages(from: [String], count: Int)
        case signedOut(String)
        /// Files that are not downloads, converted: how many were made, and how many failed (the page says when).
        case conversionsEnded(converted: Int, failed: Int)

        var title: String {
            switch self {
            case let .conversionsEnded(converted, 0):
                converted == 1 ? "File converted" : "\(converted) files converted"
            case let .conversionsEnded(converted, failed):
                "\(converted) converted, \(failed) failed"
            case let .downloadsFinished(count): count == 1 ? "Download finished" : "\(count) downloads finished"
            case let .messages(from, count) where from.count == 1:
                count == 1 ? "Message from \(from[0])" : "\(count) messages from \(from[0])"
            case let .messages(from, count): "\(count) messages from \(from.count) people"
            case .signedOut: "Signed out of Soulseek"
            }
        }

        var body: String? {
            switch self {
            case .downloadsFinished: "In your downloads folder."
            case let .messages(from, _) where from.count > 1: from.sorted().joined(separator: ", ")
            case .messages: nil
            case let .signedOut(reason): reason
            case .conversionsEnded(_, 0): "The originals are kept."
            case let .conversionsEnded(_, failed):
                failed == 1 ? "Open Convert to see why one failed." : "Open Convert to see why they failed."
            }
        }

        /// What clicking it opens: a section of the page, or Settings' Account.
        var opens: String {
            switch self {
            case .downloadsFinished: "/downloads"
            case .messages: "/chat"
            case .signedOut: Notifier.accountSettings
            case .conversionsEnded: "/convert"
            }
        }

        /// Notes of a kind are grouped together in Notification Center.
        var thread: String {
            switch self {
            case .downloadsFinished: "downloads"
            case .messages: "messages"
            case .signedOut: "account"
            case .conversionsEnded: "conversions"
            }
        }
    }

    static let accountSettings = "settings:account"

    /// What `now` brings since `before`. The first reading brings nothing: what was unread or finished before the app
    /// looked is not news. A count that went down (the server started again, a message was read) brings nothing either.
    static func notes(before: Reading?, now: Reading) -> [Note] {
        guard let before else { return [] }

        var notes: [Note] = []

        if let finished = now.finishedDownloads, let earlier = before.finishedDownloads, finished > earlier {
            notes.append(.downloadsFinished(finished - earlier))
        }

        let arrived = now.unreadByUser.compactMap { user, count -> (String, Int)? in
            let new = count - (before.unreadByUser[user] ?? 0)
            return new > 0 ? (user, new) : nil
        }
        if !arrived.isEmpty {
            notes.append(.messages(from: arrived.map(\.0).sorted(), count: arrived.map(\.1).reduce(0, +)))
        }

        return notes
    }

    /// Downloads finished since the server started, from its transfer metrics (`KeepAwake` reads the same).
    static func finishedDownloads(_ metrics: [String: Any]?) -> Int? {
        ((metrics?["downloads"] as? [String: Any])?["completed"] as? [String: Any])?["succeeded"] as? Int
    }

    /// Unread private messages by sender, from the application state (`conversations.byUser`).
    static func unreadByUser(_ application: [String: Any]) -> [String: Int] {
        let list = (application["conversations"] as? [String: Any])?["byUser"] as? [[String: Any]] ?? []
        return list.reduce(into: [:]) { unread, entry in
            if let user = entry["username"] as? String, let count = entry["count"] as? Int, count > 0 {
                unread[user] = count
            }
        }
    }

    private var last: Reading?
    private var asked = false
    private(set) var allowed = false

    /// Whether someone is looking at the window now: nothing is sent while they are.
    var isLooking: () -> Bool = { false }

    /// Opens what a clicked notification is about: a section of the page, or `accountSettings`.
    var open: (String) -> Void = { _ in }

    override init() {
        super.init()
        UNUserNotificationCenter.current().delegate = self
        UNUserNotificationCenter.current().getNotificationSettings { [weak self] settings in
            let allowed = settings.authorizationStatus == .authorized || settings.authorizationStatus == .provisional
            DispatchQueue.main.async { self?.allowed = allowed }
        }
    }

    /// One round of the status: the notes it brings, sent.
    func read(_ reading: Reading) {
        defer { last = reading }
        Self.notes(before: last, now: reading).forEach(send)
    }

    /// Sends `note`, unless someone is looking at the window. The Mac is asked once whether the app may notify, the
    /// first time there is something to say rather than at launch, so the question comes with a reason.
    func send(_ note: Note) {
        guard !isLooking() else { return }

        let center = UNUserNotificationCenter.current()
        let post = {
            let content = UNMutableNotificationContent()
            content.title = note.title
            if let body = note.body { content.body = body }
            content.threadIdentifier = note.thread
            content.userInfo = ["opens": note.opens]
            center.add(UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil))
        }

        if allowed {
            post()
            return
        }

        // asked once; a no stays a no, until it is changed in System Settings
        guard !asked else { return }
        asked = true
        center.requestAuthorization(options: [.alert, .sound]) { [weak self] granted, _ in
            DispatchQueue.main.async {
                self?.allowed = granted
                if granted { post() }
            }
        }
    }

    // MARK: - UNUserNotificationCenterDelegate

    /// With the app in front but its window closed, a notification still shows.
    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        completionHandler([.banner, .list])
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        let opens = response.notification.request.content.userInfo["opens"] as? String
        DispatchQueue.main.async { [weak self] in
            if let opens { self?.open(opens) }
            completionHandler()
        }
    }
}
