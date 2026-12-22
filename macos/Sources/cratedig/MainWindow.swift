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
import SwiftUI
import WebKit

/// A line across the top of the page: something the user should know, and what to do about it.
struct Banner: Equatable {
    var symbol: String
    var message: String
    var action: String
    /// A second way on, left of the first, where there is one.
    var other: String?

    /// Compared by what it says; the handlers are the same for the same banner.
    static func == (lhs: Banner, rhs: Banner) -> Bool {
        lhs.symbol == rhs.symbol && lhs.message == rhs.message && lhs.action == rhs.action && lhs.other == rhs.other
    }
}

private struct BannerView: View {
    let banner: Banner
    let act: () -> Void
    let actOther: () -> Void

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: banner.symbol)
                .foregroundStyle(.orange)
            Text(banner.message)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 12)
            if let other = banner.other {
                Button(other, action: actOther)
            }
            Button(banner.action, action: act)
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(.bar)
        .overlay(alignment: .bottom) { Divider() }
    }
}

/// What the page asks of the app, as `{ action, ... }` posted to `window.webkit.messageHandlers.cratedig`.
///
/// Only the window's own page is listened to: the main frame, from the server's address. A page it navigated
/// elsewhere, or a frame inside it, is not.
private final class PageMessages: NSObject, WKScriptMessageHandler {
    static let name = "cratedig"

    /// The actions below that the page may ask for, which it is told at document start (`window.cratedigShell`,
    /// src/web/src/lib/desktopApp.js) and checks one by one. `console` is the debug bridge's own, not offered.
    static let offers = [
        "showInFinder", "dragFile", "sections", "nowPlaying", "audio", "window", "chooseFiles", "chooseFolder",
        "conversionsEnded", "notify", "notifications", "openSettings", "logOut", "restartServer", "login",
    ]

    private weak var window: MainWindow?

    init(_ window: MainWindow) {
        self.window = window
    }

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        guard let window, message.frameInfo.isMainFrame, window.isOwnPage(message.frameInfo.securityOrigin),
              let body = message.body as? [String: Any] else { return }

        switch body["action"] as? String {
        case "showInFinder":
            if let path = body["path"] as? String, let target = ShowInFinder.target(for: path) {
                ShowInFinder.show(target)
            }
        case "dragFile":
            window.armFileDrag(body["path"] as? String)
        case "sections":
            window.onSections?(PageSection.sections(from: body["items"]))
        case "nowPlaying":
            window.onNowPlaying?(NowPlaying.State(body["state"], isOwn: window.isOwnPage))
        case "audio":
            window.audio.handle(body, isOwn: window.isOwnPage, downloads: window.downloadsFolder())
        case "window":
            window.header.handle(body)
        case "console" where window.debugging:
            let level = body["level"] as? String ?? "log"
            let text = body["text"] as? String ?? ""
            DebugBridge.log.notice("page \(level, privacy: .public): \(text, privacy: .public)")
        case "chooseFiles":
            window.chooseFilesToConvert()
        case "chooseFolder":
            window.chooseFolderForCopies()
        case "conversionsEnded":
            let converted = body["converted"] as? Int ?? 0
            let failed = body["failed"] as? Int ?? 0
            let id = (body["id"] as? String).flatMap { $0.isEmpty || $0.count > 64 ? nil : $0 }
            window.onRequest?(.conversionsEnded(converted: converted, failed: failed, id: id))
        case "notify":
            if let (id, note) = Notifier.Note.fromPage(body) {
                window.onRequest?(.notify(id: id, note: note))
            }
        case "notifications":
            window.onRequest?(.notificationsAsked)
        case "openSettings":
            window.onRequest?(.openSettings)
        case "logOut":
            window.onRequest?(.logOut)
        case "restartServer":
            window.onRequest?(.restartServer)
        case "login":
            window.onRequest?(.logIn)
        default:
            break
        }
    }
}

/// The window: the server's own web UI, logged in, in Safari's engine.
///
/// The web view exists only while the window is open. Closing the window destroys it, so nothing polls, draws or holds
/// memory while nobody is looking; the server carries on. Opening the window again makes a new one.
final class MainWindow: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate {
    private let window: NSWindow
    private var webView: WKWebView?
    private let page = NSView()
    private var banner: Banner?
    private var bannerAction: (() -> Void)?
    private var bannerOtherAction: (() -> Void)?
    private var bannerHost: NSView?
    private var webViewTop: NSLayoutConstraint?
    private var base: URL?

    /// The page's own sections, each time the page lists them: for the Go menu.
    var onSections: (([PageSection]) -> Void)?

    /// What else the page asks of the app (src/web/src/lib/desktopApp.js).
    enum PageRequest {
        /// The menu's Settings, in the app: the app's own window.
        case openSettings
        /// Log Out, in place of the server's Shut Down: back to the first screen.
        case logOut
        /// A restart for an option that needs one, done by the app rather than by the server itself.
        case restartServer
        /// Files that are not downloads have all been converted, or have failed: a notification, unless the window
        /// is being looked at, where the page says so itself. With an id, the page shows its own toast only when told
        /// the notification was not sent (`tellPageNotified`).
        case conversionsEnded(converted: Int, failed: Int, id: String?)
        /// One of the page's messages (a toast), as a notification in its place: the page is told whether it was sent.
        case notify(id: String, note: Notifier.Note)
        /// The page asks whether the Mac allows the app's notifications (`tellPageNotificationsAllowed`).
        case notificationsAsked
        /// The server refused the page's login (it expired, or the Mac's clock moved): the page asks for a new one,
        /// which the app answers with (`loggedInAgain`, `PageLoginGuard`). The page shows no login form of its own.
        case logIn
    }

    var onRequest: ((PageRequest) -> Void)?

    /// What the page plays, each time it reports it (nil: nothing), for macOS's Now Playing.
    var onNowPlaying: ((NowPlaying.State?) -> Void)?

    /// What plays the page's tracks: the app, rather than the web view (see `NativeAudio`).
    fileprivate lazy var audio = NativeAudio(send: { [weak self] message in self?.sendAudio(message) })

    /// The page's menu as the window's title bar, while the page is what the window shows.
    fileprivate lazy var header = WindowHeader(window: window)

    /// Where finished downloads go: the only folder a file can be dragged out of (`FileDrag`).
    var downloadsFolder: () -> URL? = { nil }

    /// Whether files dropped on the window, or chosen with Convert Files, are taken now: conversion is on and the
    /// page is there to show them.
    var takesFiles: () -> Bool = { false }

    /// Files and folders dropped on the window or chosen with Convert Files, to be registered with the server and
    /// handed to the page (docs/audio-conversion.md, "Files that are not downloads").
    var onFiles: (([URL]) -> Void)?

    /// The folder chosen for the copies, to be registered with the server before the page is handed it.
    var onFolderForCopies: ((String) async -> Void)?

    /// File > Convert Files, and the page's own button for it: the files and folders to convert, chosen in a sheet.
    func chooseFilesToConvert() {
        guard webView != nil, takesFiles() else { return }

        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = true
        panel.canChooseFiles = true
        panel.canChooseDirectories = true
        panel.prompt = "Convert"
        panel.message = "Choose audio files, or folders of them, to convert. The originals are kept."
        panel.beginSheetModal(for: window) { [weak self] answer in
            guard answer == .OK, !panel.urls.isEmpty else { return }
            self?.onFiles?(panel.urls)
        }
    }

    /// The Convert dialog's "Save to": a folder for the copies, chosen in a sheet, or nil where none was.
    fileprivate func chooseFolderForCopies() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.canCreateDirectories = true
        panel.prompt = "Save Here"
        panel.message = "Choose the folder the copies go in."
        panel.beginSheetModal(for: window) { [weak self] answer in
            let path = answer == .OK ? panel.url?.path : nil
            Task { @MainActor in
                if let path { await self?.onFolderForCopies?(path) }
                self?.tellPageFolderChosen(path)
            }
        }
    }

    /// The folder chosen for the copies, handed to the page; nil where none was.
    private func tellPageFolderChosen(_ path: String?) {
        webView?.callAsyncJavaScript(
            "window.cratedigFolderChosen && window.cratedigFolderChosen(path)",
            arguments: ["path": path ?? NSNull()],
            in: nil,
            in: .page)
    }

    /// The server's answer for files to convert, `{ files, refused }`, handed to the page, which opens the Convert
    /// dialog with them.
    func convertFiles(_ registered: [String: Any]) {
        webView?.callAsyncJavaScript(
            "window.cratedigConvertFiles && window.cratedigConvertFiles(registered)",
            arguments: ["registered": registered],
            in: nil,
            in: .page)
    }

    /// Whether the Mac allows the app's notifications, for the page: it sends its toasts as notifications only while
    /// they are, and the window is not in focus (src/web/src/lib/toast.js).
    func tellPageNotificationsAllowed(_ allowed: Bool) {
        webView?.evaluateJavaScript("window.cratedigNotifications && window.cratedigNotifications(\(allowed));")
    }

    /// Whether the notification the page asked for in place of a toast went out: when it did not, the page shows
    /// the toast.
    func tellPageNotified(_ id: String, sent: Bool) {
        webView?.callAsyncJavaScript(
            "window.cratedigNotified && window.cratedigNotified(id, sent)",
            arguments: ["id": id, "sent": sent],
            in: nil,
            in: .page)
    }

    /// The page asked for a new login and the app has one: the page is handed `token` and carries on where it was, and
    /// the script that logs the page in before it loads is replaced, so that loading the page again starts with this
    /// token and not the one the server refused. WebKit takes user scripts away only all at once, so the others are
    /// put back with it.
    func loggedInAgain(token: String) {
        guard let webView else { return }

        tellPageLogin(token)

        let controller = webView.configuration.userContentController
        controller.removeAllUserScripts()
        userScripts(token: token).forEach(controller.addUserScript)
    }

    /// The page asked for a new login and the app has none to give: the page is told, and waits.
    func notLoggedInAgain() {
        tellPageLogin(nil)
    }

    /// The answer to the page's `login`: the new token, or nil. Only to the server's page, as the token is the
    /// server's login.
    private func tellPageLogin(_ token: String?) {
        guard let webView, let url = webView.url, isOwnPage(url) else { return }

        webView.callAsyncJavaScript(
            "window.cratedigLogin && window.cratedigLogin(token)",
            arguments: ["token": token ?? NSNull()],
            in: nil,
            in: .page)
    }

    /// What runs in the page before any of its own script, in the main frame only.
    private func userScripts(token: String) -> [WKUserScript] {
        // the page keeps its login under this key (src/web/src/config.js); session storage, as a login that is not
        // remembered is, so it goes with the web view. And the app plays the page's tracks
        // (src/web/src/lib/player/nativeAudio.js; `cratedigNativeAudio` for a page from before `cratedigShell`). And
        // what the app is and takes (src/web/src/lib/desktopApp.js)
        let offers = PageMessages.offers.map { javaScriptString($0) }.joined(separator: ", ")
        let inject = "sessionStorage.setItem('slskd-token', \(javaScriptString(token))); window.cratedigNativeAudio = true; "
            + "window.cratedigShell = { platform: 'mac', offers: [\(offers)] };"

        // the page's menu as the window's title bar (WindowHeader): marked on <html> before the page draws, so the
        // menu never shows without its room for the window's buttons
        let ownHeader = """
            window.cratedigHeader = (on, inset) => {
              const root = document.documentElement;
              root.classList.toggle('cratedig-header', on);
              root.style.setProperty('--cratedig-header-inset', `${inset}px`);
            };
            window.cratedigHeader(\(banner == nil), \(Int(header.inset)));
            """

        return ([inject, ownHeader] + (debugging ? [Self.consoleForwarding] : [])).map {
            WKUserScript(source: $0, injectionTime: .atDocumentStart, forMainFrameOnly: true)
        }
    }

    /// The page's drop target, shown while files are dragged over the window.
    private func tellPageFilesOver(_ over: Bool) {
        webView?.evaluateJavaScript("window.cratedigFilesOver && window.cratedigFilesOver(\(over));")
    }

    /// The page's press is on a download's name: the file, if `FileDrag` allows it, goes with a drag that follows.
    /// Only while the button is still down: the page says so after the web view has had the press, and a press let go
    /// of before then must not leave the file for the next one.
    fileprivate func armFileDrag(_ path: String?) {
        guard let pageView = webView as? PageWebView else { return }
        guard NSEvent.pressedMouseButtons & 1 == 1 else {
            pageView.armed = nil
            return
        }
        pageView.armed = path.flatMap { path in downloadsFolder().flatMap { FileDrag.file(for: path, inside: $0) } }
    }

    /// For the debug bridge: the title bar and its buttons, whether the window is open, and the page's web process
    /// (WebKit's own count of it, not public API, so asked only if it answers), to see it end when the window closes.
    var headerState: [String: Any] {
        var state = header.state
        state["open"] = window.isVisible
        let selector = NSSelectorFromString("_webProcessIdentifier")
        if let webView, webView.responds(to: selector), let pid = webView.value(forKey: "_webProcessIdentifier") as? Int {
            state["webProcess"] = pid
        }
        return state
    }

    /// For the debug bridge: closes the window as its close button does.
    func close() {
        window.performClose(nil)
    }

    /// For the debug bridge: what the app's player is doing.
    var audioState: [String: Any] { audio.state }

    /// Started with the debug bridge (`CRATEDIG_DEBUG_PORT`): the page's console goes to the system log, and Safari's
    /// Develop menu can inspect the window.
    var debugging = false

    /// A section to open once the page loads, asked for while there was none (the window closed, or the server
    /// starting).
    private var pendingSection: String?
    private let status = NSTextField(labelWithString: "")
    private let spinner = NSProgressIndicator()

    /// Where to write a picture of the page once it has loaded, for testing: `CRATEDIG_SNAPSHOT`.
    private let snapshotPath = ProcessInfo.processInfo.environment["CRATEDIG_SNAPSHOT"]

    override init() {
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1280, height: 820),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false)

        super.init()

        window.title = "cratedig"
        window.minSize = NSSize(width: 900, height: 600)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.center()
        window.setFrameAutosaveName("cratedig.main")

        showStatus("Starting cratedig…")
    }

    /// Whether the page has somewhere to go back to: for View, Back (the page's own back link is
    /// src/web/src/components/Shared/BackLink.jsx).
    var canGoBack: Bool { webView?.canGoBack ?? false }

    var isVisible: Bool { window.isVisible }

    /// On screen to be looked at: open, and not in the Dock.
    var isOnScreen: Bool { window.isVisible && !window.isMiniaturized }

    func show() {
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    // MARK: - Content

    /// A message in place of the page, with a spinner while something is on its way.
    func showStatus(_ message: String, busy: Bool = true) {
        tearDownWebView()

        let content = NSView()
        status.stringValue = message
        status.alignment = .center
        status.font = .systemFont(ofSize: 15)
        status.textColor = .secondaryLabelColor
        status.translatesAutoresizingMaskIntoConstraints = false
        status.maximumNumberOfLines = 0
        status.preferredMaxLayoutWidth = 520

        spinner.style = .spinning
        spinner.translatesAutoresizingMaskIntoConstraints = false
        spinner.isHidden = !busy
        busy ? spinner.startAnimation(nil) : spinner.stopAnimation(nil)

        content.addSubview(spinner)
        content.addSubview(status)
        header.use(false)

        NSLayoutConstraint.activate([
            spinner.centerXAnchor.constraint(equalTo: content.centerXAnchor),
            spinner.centerYAnchor.constraint(equalTo: content.centerYAnchor, constant: -24),
            status.centerXAnchor.constraint(equalTo: content.centerXAnchor),
            status.topAnchor.constraint(equalTo: spinner.bottomAnchor, constant: 16),
        ])

        window.contentView = content
    }

    /// A view of the app's own in place of the page, such as the first-run setup.
    func showView(_ view: NSView) {
        tearDownWebView()
        header.use(false)
        window.contentView = view

        // for testing, as for the page: a picture of what is on screen
        if let snapshotPath {
            Snapshot.write(view, to: snapshotPath, after: 2)
        }
    }

    /// The UI at `base`, logged in with `token` before any of the page's own script runs.
    func showPage(base: URL, token: String) {
        tearDownWebView()
        self.base = base

        let configuration = WKWebViewConfiguration()

        // the page's login, what the app is and takes, and its menu as the title bar (`userScripts`)
        userScripts(token: token).forEach(configuration.userContentController.addUserScript)

        // the player starts a track on a click, and that click is the user's: nothing to ask again
        configuration.mediaTypesRequiringUserActionForPlayback = []

        // what the page can ask of the app (src/web/src/lib/desktopApp.js); a browser has no such channel, which is how
        // the page knows to offer these only here. Held weakly, as the web view would otherwise keep the window alive
        configuration.userContentController.add(PageMessages(self), name: PageMessages.name)

        let webView = PageWebView(frame: .zero, configuration: configuration)
        webView.takesFiles = { [weak self] in self?.takesFiles() ?? false }
        webView.onFilesOver = { [weak self] over in self?.tellPageFilesOver(over) }
        webView.onFilesDropped = { [weak self] files in self?.onFiles?(files) }
        webView.navigationDelegate = self
        webView.uiDelegate = self
        webView.allowsBackForwardNavigationGestures = true
        webView.translatesAutoresizingMaskIntoConstraints = false
        webView.isInspectable = debugging

        page.subviews.forEach { $0.removeFromSuperview() }
        page.addSubview(webView)
        NSLayoutConstraint.activate([
            webView.leadingAnchor.constraint(equalTo: page.leadingAnchor),
            webView.trailingAnchor.constraint(equalTo: page.trailingAnchor),
            webView.bottomAnchor.constraint(equalTo: page.bottomAnchor),
        ])

        window.contentView = page
        self.webView = webView
        bannerHost = nil
        layOutBanner()

        // straight into the section asked for while there was no page, if one was
        var start = URLComponents(url: base, resolvingAgainstBaseURL: false)
        if let section = pendingSection {
            start?.path = section
            pendingSection = nil
        }
        webView.load(URLRequest(url: start?.url ?? base))
    }

    /// Runs `body` in the page as the body of an async function (so it may `await` and `return`), for the debug bridge.
    func evaluate(_ body: String, completion: @escaping (Result<Any?, Error>) -> Void) {
        guard let webView else {
            completion(.failure(NSError(domain: "cratedig", code: 1, userInfo: [NSLocalizedDescriptionKey: "no page"])))
            return
        }

        webView.callAsyncJavaScript(body, arguments: [:], in: nil, in: .page) { result in
            completion(result.map { $0 as Any? })
        }
    }

    /// A picture of one element of the page (the first `selector` finds) as WebKit draws it, as PNG, for the debug
    /// bridge: no screen recording needed. One element rather than the page, which shows the account and the peers'
    /// names.
    func snapshot(of selector: String, completion: @escaping (Data?) -> Void) {
        guard let webView else {
            completion(nil)
            return
        }

        let measure = "const box = document.querySelector(selector)?.getBoundingClientRect(); "
            + "return box && box.width > 0 && box.height > 0 ? [box.x, box.y, box.width, box.height] : null;"
        webView.callAsyncJavaScript(measure, arguments: ["selector": selector], in: nil, in: .page) { result in
            guard case let .success(value) = result, let box = value as? [Double], box.count == 4 else {
                completion(nil)
                return
            }
            let configuration = WKSnapshotConfiguration()
            configuration.rect = CGRect(x: box[0], y: box[1], width: box[2], height: box[3])
            self.picture(webView, configuration, completion)
        }
    }

    private func picture(_ webView: WKWebView, _ configuration: WKSnapshotConfiguration,
                         _ completion: @escaping (Data?) -> Void) {
        webView.takeSnapshot(with: configuration) { image, _ in
            guard let image, let tiff = image.tiffRepresentation,
                  let png = NSBitmapImageRep(data: tiff)?.representation(using: .png, properties: [:]) else {
                completion(nil)
                return
            }
            completion(png)
        }
    }

    /// In debug starts only: the page's console and uncaught errors, passed to the app for the system log.
    private static let consoleForwarding = """
        (() => {
          const post = (level, args) => {
            try {
              const text = args.map((a) => {
                if (typeof a === 'string') return a;
                try { return JSON.stringify(a); } catch { return String(a); }
              }).join(' ').slice(0, 2000);
              window.webkit.messageHandlers.cratedig.postMessage({ action: 'console', level, text });
            } catch {}
          };
          for (const level of ['log', 'info', 'warn', 'error']) {
            const original = console[level].bind(console);
            console[level] = (...args) => { post(level, args); original(...args); };
          }
          window.addEventListener('error', (e) => post('error', [e.message, `${e.filename}:${e.lineno}`]));
          window.addEventListener('unhandledrejection', (e) => post('error', ['unhandled rejection', String(e.reason)]));
        })();
        """

    /// Passes a media command from macOS (the play/pause key, Control Center) to the page's player: true when there is
    /// a page to take it.
    func mediaCommand(_ action: String, value: Double? = nil) -> Bool {
        guard let webView else { return false }

        let argument = value.flatMap { $0.isFinite ? ", \($0)" : nil } ?? ""
        webView.evaluateJavaScript("window.cratedigMedia && window.cratedigMedia(\(javaScriptString(action))\(argument));")
        return true
    }

    /// What the app's player says happened, to the page's player (`window.cratedigAudio`).
    private func sendAudio(_ message: [String: Any]) {
        webView?.callAsyncJavaScript(
            "window.cratedigAudio && window.cratedigAudio(message);", arguments: ["message": message], in: nil,
            in: .page, completionHandler: nil)
    }

    /// Opens a section of the page, such as "/downloads": in the page, without loading it again, where there is one;
    /// once it loads, where there is none yet.
    func open(section path: String) {
        guard PageSection.isSectionPath(path) else { return }

        if let webView {
            webView.evaluateJavaScript("window.cratedigGo && window.cratedigGo(\(javaScriptString(path)));")
        } else {
            pendingSection = path
        }
    }

    /// Edit > Find: the list of searches with the caret in its field (src/web/src/lib/desktopApp.js); once the page
    /// loads, where there is none yet, which opens with the caret there.
    func find() {
        if let webView {
            webView.evaluateJavaScript(
                "window.cratedigFind ? window.cratedigFind() : window.cratedigGo && window.cratedigGo('/searches');")
        } else {
            pendingSection = "/searches"
        }
    }

    /// Shows `banner` above the page, or takes it away when nil. Kept across page loads until changed.
    func setBanner(_ banner: Banner?, action: (() -> Void)? = nil, other: (() -> Void)? = nil) {
        guard banner != self.banner || (banner != nil && bannerHost == nil) else { return }

        self.banner = banner
        bannerAction = action
        bannerOtherAction = other
        layOutBanner()

        // for testing: the window as the banner changes it
        if let path = Snapshot.path {
            Snapshot.write(page, to: path.replacingOccurrences(of: ".png", with: "-banner.png"), after: 1)
        }
    }

    private func layOutBanner() {
        guard let webView, webView.superview === page else { return }

        webViewTop?.isActive = false
        bannerHost?.removeFromSuperview()
        bannerHost = nil

        if let banner {
            let host = NSHostingView(rootView: BannerView(
                banner: banner,
                act: { [weak self] in self?.bannerAction?() },
                actOther: { [weak self] in self?.bannerOtherAction?() }))
            host.translatesAutoresizingMaskIntoConstraints = false
            page.addSubview(host)
            NSLayoutConstraint.activate([
                host.topAnchor.constraint(equalTo: page.topAnchor),
                host.leadingAnchor.constraint(equalTo: page.leadingAnchor),
                host.trailingAnchor.constraint(equalTo: page.trailingAnchor),
            ])
            webViewTop = webView.topAnchor.constraint(equalTo: host.bottomAnchor)
            bannerHost = host
        } else {
            webViewTop = webView.topAnchor.constraint(equalTo: page.topAnchor)
        }

        webViewTop?.isActive = true

        // the banner takes the top of the window, so with one the window keeps its ordinary title bar
        header.use(banner == nil)
        tellPageAboutHeader()
    }

    /// Whether the page's menu is the header now, and the room it leaves for the window's buttons: none in full
    /// screen, where macOS shows its own title bar over the page.
    private func tellPageAboutHeader() {
        let on = header.isOn && !window.styleMask.contains(.fullScreen)
        webView?.evaluateJavaScript("window.cratedigHeader && window.cratedigHeader(\(on), \(Int(header.inset)));")
    }

    private func tearDownWebView() {
        guard let webView else { return }

        // the page and its player go with the web view: nothing plays any more
        audio.stop()
        onNowPlaying?(nil)

        webView.stopLoading()
        webView.navigationDelegate = nil
        webView.uiDelegate = nil
        webView.configuration.userContentController.removeScriptMessageHandler(forName: PageMessages.name)
        webView.removeFromSuperview()
        self.webView = nil
    }

    func reload() {
        webView?.reload()
    }

    /// Whether `url` is at the server's own address: its scheme, host and port.
    fileprivate func isOwnPage(_ url: URL) -> Bool {
        guard let base else { return false }
        return url.scheme == base.scheme && url.host == base.host && url.port == base.port
    }

    /// Whether `origin` is the server's page: its scheme, host and port.
    fileprivate func isOwnPage(_ origin: WKSecurityOrigin) -> Bool {
        guard let base else { return false }
        return origin.protocol == base.scheme && origin.host == base.host && origin.port == (base.port ?? 0)
    }

    func goBack() {
        webView?.goBack()
    }


    // MARK: - Window

    // macOS lays the title bar out again on each of these, and the window's buttons go back to where it puts them
    func windowDidResize(_ notification: Notification) {
        header.placeButtons()
    }

    func windowDidBecomeKey(_ notification: Notification) {
        header.placeButtons()
    }

    func windowDidResignKey(_ notification: Notification) {
        header.placeButtons()
    }

    func windowDidChangeBackingProperties(_ notification: Notification) {
        header.placeButtons()
    }

    func windowWillEnterFullScreen(_ notification: Notification) {
        webView?.evaluateJavaScript("window.cratedigHeader && window.cratedigHeader(false, 0);")
    }

    func windowDidExitFullScreen(_ notification: Notification) {
        header.placeButtons()
        tellPageAboutHeader()
    }

    /// Closing the window ends the page, not the app.
    func windowWillClose(_ notification: Notification) {
        tearDownWebView()
        window.contentView = NSView()
        NotificationCenter.default.post(name: .mainWindowClosed, object: nil)
    }

    // MARK: - Navigation

    /// Pages of the UI open here; anything else opens in the browser.
    func webView(
        _ webView: WKWebView,
        decidePolicyFor navigationAction: WKNavigationAction,
        decisionHandler: @escaping (WKNavigationActionPolicy) -> Void
    ) {
        guard let url = navigationAction.request.url else {
            decisionHandler(.cancel)
            return
        }

        // the UI, and an empty frame; nothing else runs in this window. A page that is not the UI never shares a
        // window with the UI's login: other sites open in the browser, and anything that is not a web address at all
        // (data:, blob:, file:) is not opened
        if isOwn(url) {
            // the API's files are never the window's page, only a frame's (PageAddress)
            let mainFrame = navigationAction.targetFrame?.isMainFrame ?? true
            decisionHandler(mainFrame && PageAddress.isAPI(url) ? .cancel : .allow)
            return
        }

        if url.absoluteString == "about:blank" || url.absoluteString == "about:srcdoc" {
            decisionHandler(.allow)
            return
        }

        if url.scheme == "https" || url.scheme == "http" || url.scheme == "mailto" {
            NSWorkspace.shared.open(url)
        }

        decisionHandler(.cancel)
    }

    /// A link that asks for a new window: one of the UI's own pages opens here, anything else in the browser. The
    /// API's files (an image's Open in New Window) open nowhere (PageAddress).
    func webView(
        _ webView: WKWebView,
        createWebViewWith configuration: WKWebViewConfiguration,
        for navigationAction: WKNavigationAction,
        windowFeatures: WKWindowFeatures
    ) -> WKWebView? {
        if let url = navigationAction.request.url {
            if isOwn(url) {
                if !PageAddress.isAPI(url) {
                    webView.load(URLRequest(url: url))
                }
            } else if url.scheme == "https" || url.scheme == "http" || url.scheme == "mailto" {
                NSWorkspace.shared.open(url)
            }
        }

        return nil
    }

    /// A new page (a reload, the server restarted): the last one's track stops with it, as it would in a browser.
    func webView(_ webView: WKWebView, didCommit navigation: WKNavigation!) {
        audio.stop()
        onNowPlaying?(nil)
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        guard let snapshotPath else { return }

        DispatchQueue.main.asyncAfter(deadline: .now() + 6) { [weak webView] in
            webView?.takeSnapshot(with: nil) { image, _ in
                guard let image,
                      let tiff = image.tiffRepresentation,
                      let png = NSBitmapImageRep(data: tiff)?.representation(using: .png, properties: [:]) else { return }

                try? png.write(to: URL(fileURLWithPath: snapshotPath))
            }
        }

        // the window as well: the page is drawn by another process and comes out blank here, but the banner does not
        Snapshot.write(page, to: snapshotPath.replacingOccurrences(of: ".png", with: "-window.png"), after: 6)
    }

    /// The page's process ended (it ran out of memory, or crashed): load it again rather than show a blank window.
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        audio.stop()
        onNowPlaying?(nil)
        webView.reload()
    }

    // MARK: - Dialogs the page asks for

    func webView(
        _ webView: WKWebView,
        runJavaScriptAlertPanelWithMessage message: String,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping () -> Void
    ) {
        let alert = NSAlert()
        alert.messageText = message
        alert.beginSheetModal(for: window) { _ in completionHandler() }
    }

    func webView(
        _ webView: WKWebView,
        runJavaScriptConfirmPanelWithMessage message: String,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping (Bool) -> Void
    ) {
        let alert = NSAlert()
        alert.messageText = message
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: "Cancel")
        alert.beginSheetModal(for: window) { completionHandler($0 == .alertFirstButtonReturn) }
    }

    func webView(
        _ webView: WKWebView,
        runOpenPanelWith parameters: WKOpenPanelParameters,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping ([URL]?) -> Void
    ) {
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = parameters.allowsMultipleSelection
        panel.canChooseDirectories = parameters.allowsDirectories
        panel.beginSheetModal(for: window) { completionHandler($0 == .OK ? panel.urls : nil) }
    }

    // MARK: -

    private func isOwn(_ url: URL) -> Bool {
        guard let base else { return false }
        return url.scheme == base.scheme && url.host == base.host && url.port == base.port
    }

    private func javaScriptString(_ value: String) -> String {
        let data = try? JSONSerialization.data(withJSONObject: [value])
        let array = data.flatMap { String(data: $0, encoding: .utf8) } ?? "[\"\"]"
        return String(array.dropFirst().dropLast())
    }
}

/// Pictures of what is on screen, for testing: `CRATEDIG_SNAPSHOT` names the file. Not used otherwise.
enum Snapshot {
    static let path = ProcessInfo.processInfo.environment["CRATEDIG_SNAPSHOT"]

    /// `view` as drawn, over its window's background, to `file`, after `delay` seconds.
    static func write(_ view: NSView, to file: String, after delay: TimeInterval) {
        DispatchQueue.main.asyncAfter(deadline: .now() + delay) { [weak view] in
            guard let view else { return }
            try? png(of: view)?.write(to: URL(fileURLWithPath: file))
        }
    }

    /// `view` as drawn, over its window's background, as PNG: drawn by the app itself, so no screen recording.
    static func png(of view: NSView) -> Data? {
        guard let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return nil }

        // the window draws the background, not the view: put it in, in the window's own appearance
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
        view.effectiveAppearance.performAsCurrentDrawingAppearance {
            NSColor.windowBackgroundColor.setFill()
            view.bounds.fill()
        }
        NSGraphicsContext.restoreGraphicsState()

        view.cacheDisplay(in: view.bounds, to: bitmap)
        return bitmap.representation(using: .png, properties: [:])
    }
}

extension Notification.Name {
    static let mainWindowClosed = Notification.Name("cratedig.mainWindowClosed")
}
