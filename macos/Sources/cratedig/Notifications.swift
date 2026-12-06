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
///
/// The page's own messages (its toasts) come here too, while the window is not in focus and the Mac allows the app's
/// notifications (src/web/src/lib/toast.js): the page asks, and shows the toast itself when the answer is no.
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
        /// One of the page's messages (a toast), said while the window is not in focus.
        case page(PageKind, String)
        /// The page had more to say in a short time than is worth a notification each: the rest wait in the window.
        case moreFromPage

        /// What kind of message the page's is, as its toast shows it.
        enum PageKind: String, Equatable {
            case error, warning, success, info
        }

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
            case .page(.error, _): "Error"
            case .page(.warning, _): "Warning"
            case .page(.success, _): "Done"
            case .page(.info, _): "Note"
            case .moreFromPage: "More messages in cratedig"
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
            case let .page(_, text): text
            case .moreFromPage: "Open the window to read them."
            }
        }

        /// What clicking it opens: a section of the page, Settings' Account, or (empty) the window as it was.
        var opens: String {
            switch self {
            case .downloadsFinished: "/downloads"
            case .messages: "/chat"
            case .signedOut: Notifier.accountSettings
            case .conversionsEnded: "/convert"
            case .page, .moreFromPage: ""
            }
        }

        /// Notes of a kind are grouped together in Notification Center.
        var thread: String {
            switch self {
            case .downloadsFinished: "downloads"
            case .messages: "messages"
            case .signedOut: "account"
            case .conversionsEnded: "conversions"
            case .page, .moreFromPage: "page"
            }
        }

        /// The longest page message taken, in characters: a toast is a line or two, and Notification Center shows
        /// no more.
        static let longestPageText = 300

        /// A page message from what the page posted (`{ action: "notify", id, kind, text }`), with the id its answer
        /// goes back with: nil for anything else, an unknown kind, or no words.
        static func fromPage(_ body: [String: Any]) -> (id: String, note: Note)? {
            guard let id = body["id"] as? String, !id.isEmpty, id.count <= 64,
                  let kind = (body["kind"] as? String).flatMap(PageKind.init(rawValue:)),
                  let text = (body["text"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty
            else { return nil }

            let shown = text.count > longestPageText ? String(text.prefix(longestPageText - 1)) + "\u{2026}" : text
            return (id, .page(kind, shown))
        }
    }

    static let accountSettings = "settings:account"

    /// Whether the Mac lets the app's notifications through: allowed (or allowed quietly), and shown somewhere, as a
    /// banner or alert or in Notification Center. Never asked is not allowed.
    static func allows(_ status: UNAuthorizationStatus, alerts: UNNotificationSetting, center: UNNotificationSetting) -> Bool {
        (status == .authorized || status == .provisional) && (alerts == .enabled || center == .enabled)
    }

    /// How many of the page's messages become notifications in a while: a burst of errors (the server gone, say) is
    /// not a notification each. The same words again within the while are not sent twice; past the most, one note says
    /// there is more, and the rest stay toasts in the window, waiting to be read.
    struct PageLimit {
        static let span: TimeInterval = 60
        static let most = 3

        enum Verdict: Equatable {
            /// Send it.
            case send
            /// The same words went out a moment ago: nothing new to send, and nothing for the window to show either.
            case alreadySaid
            /// Too many: the window shows it. The first one past the most also sends one note that there is more.
            case tooMany(sayMore: Bool)
        }

        private var sent: [(text: String, at: Date)] = []
        private var saidMore = false

        mutating func admit(_ text: String, at now: Date) -> Verdict {
            sent.removeAll { now.timeIntervalSince($0.at) >= Self.span }
            if sent.isEmpty { saidMore = false }

            if sent.contains(where: { $0.text == text }) { return .alreadySaid }

            guard sent.count < Self.most else {
                defer { saidMore = true }
                return .tooMany(sayMore: !saidMore)
            }

            sent.append((text, now))
            return .send
        }
    }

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
    private var pageLimit = PageLimit()

    /// Whether the Mac allows the app's notifications, each time it is asked: for the page, which routes its toasts
    /// here only while they are.
    var onAllowed: (Bool) -> Void = { _ in }

    /// Whether someone is looking at the window now: nothing is sent while they are.
    var isLooking: () -> Bool = { false }

    /// Opens what a clicked notification is about: a section of the page, or `accountSettings`.
    var open: (String) -> Void = { _ in }

    override init() {
        super.init()
        UNUserNotificationCenter.current().delegate = self
        refresh()
    }

    /// Asks the Mac again whether it allows the app's notifications (it can change in System Settings at any time),
    /// and passes the answer on with `onAllowed`.
    func refresh() {
        UNUserNotificationCenter.current().getNotificationSettings { [weak self] settings in
            let allowed = Self.allows(
                settings.authorizationStatus, alerts: settings.alertSetting, center: settings.notificationCenterSetting)
            DispatchQueue.main.async {
                self?.allowed = allowed
                self?.onAllowed(allowed)
            }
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

        if allowed {
            post(note)
            return
        }

        // asked once; a no stays a no, until it is changed in System Settings
        guard !asked else { return }
        asked = true
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { [weak self] granted, _ in
            DispatchQueue.main.async {
                self?.allowed = granted
                self?.onAllowed(granted)
                if granted { self?.post(note) }
            }
        }
    }

    /// Sends a note the page asked for in place of its toast, and answers whether it went out: when it did not, the
    /// page shows the toast. The Mac is asked afresh, as its answer may have changed since the page was told, and the
    /// user is never asked to allow them from here: the page asks only once told they are allowed. The page's own
    /// messages are limited (`PageLimit`).
    func sendForPage(_ note: Note, answer: @escaping (Bool) -> Void) {
        UNUserNotificationCenter.current().getNotificationSettings { [weak self] settings in
            let allowed = Self.allows(
                settings.authorizationStatus, alerts: settings.alertSetting, center: settings.notificationCenterSetting)
            DispatchQueue.main.async {
                guard let self else { return answer(false) }
                if self.allowed != allowed {
                    self.allowed = allowed
                    self.onAllowed(allowed)
                }
                guard allowed, !self.isLooking() else { return answer(false) }

                if case let .page(_, text) = note {
                    switch self.pageLimit.admit(text, at: Date()) {
                    case .send:
                        break
                    case .alreadySaid:
                        return answer(true)
                    case let .tooMany(sayMore):
                        if sayMore { self.post(.moreFromPage) }
                        return answer(false)
                    }
                }

                self.post(note)
                answer(true)
            }
        }
    }

    private func post(_ note: Note) {
        let content = UNMutableNotificationContent()
        content.title = note.title
        if let body = note.body { content.body = body }
        content.threadIdentifier = note.thread
        content.userInfo = ["opens": note.opens]
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil))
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
