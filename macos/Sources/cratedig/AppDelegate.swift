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
import SwiftUI

/// The app: starts the server, shows its UI, and stops the server when it quits.
///
/// Closing the window leaves the app running in the menu bar, so downloads and the user's shares carry on; Quit, from
/// the menu bar or with Command-Q, stops everything. With that turned off in Settings, closing the window quits too.
@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var paths: Paths!
    private var settings: DesktopSettings!
    private var server: ServerController!

    /// The first-run setup, while it is on screen: the server restarts under it as the user signs in, and the window
    /// keeps showing the setup through that rather than the usual "Starting".
    private var setup: SetupModel?

    /// Watches where the server stands with Soulseek, for the banner and the menu bar.
    private var watching: Task<Void, Never>?

    /// Idle sleep held off while files transfer (`KeepAwake`).
    private let keepAwake = KeepAwake()

    /// Notifications while nobody is looking: finished downloads, messages, signing out (`Notifier`).
    private let notifier = Notifier()
    private var lastStatus: ServerController.Status?
    private let statusLine = NSMenuItem(title: "Starting…", action: nil, keyEquivalent: "")
    private let portLine = NSMenuItem(title: "", action: nil, keyEquivalent: "")

    /// Soulseek's port on the router: held while the app runs and the user has not switched it off.
    private let mapper = PortMapper()
    private var portMovedForRouter = 0

    /// Whether the setup is still to be shown this launch: once, when the server first answers, if it has not been
    /// finished. Not again after it is left with Not Now or for Settings, however often the server restarts.
    private var setupPending = false

    /// How often the page has asked to be logged in again (`logPageInAgain`).
    private var loginGuard = PageLoginGuard()
    private var shownSettingsForTesting = false
    private let window = MainWindow()
    private let settingsWindow = SettingsWindow()
    private let updater = Updater()

    /// Settings while it is open, to hear the router's answer as it comes.
    private weak var settingsModel: SettingsModel?
    private var statusItem: NSStatusItem?
    private var quitting = false
    private var signalSource: DispatchSourceSignal?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.mainMenu = makeMainMenu()
        window.onSections = { [weak self] sections in self?.sectionsChanged(sections) }
        window.onRequest = { [weak self] request in self?.pageAsked(request) }
        window.onNowPlaying = { [weak self] state in self?.nowPlaying.update(state) }
        notifier.isLooking = { [weak self] in self?.window.isOnScreen == true && NSApp.isActive }
        notifier.open = { [weak self] target in self?.openFromNotification(target) }
        notifier.onAllowed = { [weak self] allowed in self?.window.tellPageNotificationsAllowed(allowed) }
        window.downloadsFolder = { [weak self] in self?.server?.downloads }
        window.takesFiles = { [weak self] in
            guard let self, let server = self.server, case .running = server.state else { return false }
            return self.settings?.conversion.enabled ?? false
        }
        window.onFiles = { [weak self] files in self?.convert(files) }
        window.onFolderForCopies = { [weak self] path in
            guard let server = self?.server else { return }
            if await !server.registerFolderForCopies(path) {
                ServerController.log.error("the server did not take the folder chosen for the copies")
            }
        }
        makeStatusItem()
        handleTerminationSignal()
        quitWhenWindowClosesIfChosen()

        window.show()

        paths = Paths.current()

        // for automated testing only: see DebugBridge
        if let port = ProcessInfo.processInfo.environment["CRATEDIG_DEBUG_PORT"].flatMap(UInt16.init) {
            window.debugging = true
            debugBridge = DebugBridge.start(port: port, tokenFile: paths.home.appendingPathComponent("debug-token")) {
                [weak self] request, respond in self?.debugRequest(request, respond)
            }
        }

        // before the settings: a server left running by a session that ended without stopping it still holds the port,
        // and the settings would move the UI off a port it is about to give up
        ServerController.stopLeftoverServer(paths: paths)

        do {
            settings = try DesktopSettings.loadOrCreate(at: paths.settingsFile)
        } catch {
            window.showStatus("cratedig could not keep its settings in \(paths.home.path): \(error.localizedDescription)", busy: false)
            return
        }

        setupPending = !settings.setupComplete
        applyAppearance(settings.appearance)
        server = ServerController(paths: paths, settings: settings)
        server.onStateChange = { [weak self] state in self?.serverChanged(state) }
        mapper.onChange = { [weak self] status in self?.portChanged(status) }
        server.start()
        watch()
        mapPort()
    }

    // MARK: - Server

    private func serverChanged(_ state: ServerController.State) {
        switch state {
        case .stopped:
            break
        case .starting:
            if setup == nil && window.isVisible { window.showStatus("Starting cratedig…") }
        case .running:
            if setupPending {
                setupPending = false
                showSetup()
            } else if setup == nil && window.isVisible {
                openPage()
            }

            // for testing: Settings at launch, to see it (CRATEDIG_SHOW_SETTINGS)
            if ProcessInfo.processInfo.environment["CRATEDIG_SHOW_SETTINGS"] == "1", !shownSettingsForTesting {
                shownSettingsForTesting = true
                showSettings(nil)
            }
        case let .failed(message, folderAccess):
            window.showStatus(message, busy: false)
            window.show()

            // not from here: this runs inside a block on the main queue, and a modal dialog (or quitting, which waits
            // for the server to stop) run from inside one blocks every other block on that queue until it returns
            RunLoop.main.perform { MainActor.assumeIsolated { self.explain(failure: message, folderAccess: folderAccess) } }
        }
    }

    private func openPage() {
        Task { @MainActor in
            do {
                let token = try await server.login()
                window.showPage(base: server.baseURL, token: token)
            } catch {
                window.showStatus("cratedig could not log its window in: \(error.localizedDescription)", busy: false)
            }
        }
    }

    /// Says what went wrong, with the server's last words, and where to look.
    private func explain(failure message: String, folderAccess refused: Bool) {
        let output = server.lastOutput
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = message

        // macOS refused a folder: the one thing the user can fix, and only in System Settings
        if refused {
            alert.informativeText = "macOS did not allow cratedig to use a folder it needs, such as Downloads. Allow it under "
                + "System Settings, Privacy & Security, Files and Folders, then open cratedig again."
            alert.addButton(withTitle: "Open System Settings")
        } else {
            let tail = output.split(separator: "\n").suffix(8).joined(separator: "\n")
            alert.informativeText = tail.isEmpty ? "The server said nothing." : tail
            alert.addButton(withTitle: "Show Logs")
        }

        alert.addButton(withTitle: "Quit")

        if alert.runModal() == .alertFirstButtonReturn {
            if refused {
                NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders")!)
            } else {
                NSWorkspace.shared.open(paths.logs)
            }
        } else {
            AppDelegate.quit()
        }
    }

    /// Quits from the run loop rather than from wherever this is called. Quitting waits for the server to stop, and
    /// hears that it has on the main queue: called from inside a block on that queue, it would wait forever.
    static func quit() {
        RunLoop.main.perform { MainActor.assumeIsolated { NSApp.terminate(nil) } }
    }

    // MARK: - Status

    /// Every few seconds, while the server runs and the setup is not on screen: one request to the server on this Mac.
    private func watch() {
        watching?.cancel()
        watching = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                var status: ServerController.Status?
                if let self, case .running = self.server.state, self.setup == nil {
                    status = await self.server.status()
                    if let status { self.statusChanged(status) }
                }

                if let self {
                    if case .running = self.server.state {
                        let transfers = await self.server.transfers()

                        // the Mac stays awake while a file is in progress, and only then
                        self.keepAwake.hold(KeepAwake.moving(transfers))

                        // what finished and what arrived since the last round, for a notification
                        if let status {
                            self.notifier.read(Notifier.Reading(
                                finishedDownloads: Notifier.finishedDownloads(transfers),
                                unreadByUser: status.unreadByUser))
                        }
                    } else {
                        self.keepAwake.hold(false)
                    }
                }

                self?.mapper.recheck()

                try? await Task.sleep(nanoseconds: 5_000_000_000)
            }
        }
    }

    private func statusChanged(_ status: ServerController.Status) {
        defer { lastStatus = status }

        let name = status.username ?? settings.soulseekUsername ?? ""
        let trouble: Bool
        var signedOut: String?

        if !settings.hasAccount {
            statusLine.title = "Not signed in to Soulseek"
            window.setBanner(
                Banner(symbol: "person.crop.circle.badge.questionmark", message: "You are not signed in to Soulseek, so you cannot search or download.", action: "Sign In…"),
                action: { [weak self] in self?.showSettings(tab: .account) })
            trouble = true
        } else if status.refusal == "kicked" {
            statusLine.title = "Signed out: \(name) signed in elsewhere"
            signedOut = "\(name) signed in somewhere else, perhaps in Nicotine+ or SoulseekQt."
            window.setBanner(
                Banner(
                    symbol: "person.2.slash",
                    message: "Soulseek signed you out because \(name) signed in somewhere else, perhaps in Nicotine+ or SoulseekQt. Quit it and sign in again here, or use another account.",
                    action: "Sign In Again", other: "Use Another Account\u{2026}"),
                action: { [weak self] in Task { await self?.server.reconnect() } },
                // signing in again here signs the other client out, and it may sign back in: the two take turns. Another
                // name ends that
                other: { [weak self] in self?.useAnotherAccount() })
            trouble = true
        } else if status.refusal == "login" {
            statusLine.title = "Signed out: Soulseek refused \(name)"
            signedOut = "Soulseek no longer accepts the password for \(name)."
            window.setBanner(
                Banner(symbol: "key.slash", message: "Soulseek no longer accepts the password for \(name). Sign in again in Settings.", action: "Open Settings"),
                action: { [weak self] in self?.showSettings(tab: .account) })
            trouble = true
        } else if status.loggedIn {
            statusLine.title = "Signed in as \(name)"
            window.setBanner(nil)
            trouble = false
        } else {
            statusLine.title = "Connecting to Soulseek…"
            window.setBanner(nil)
            trouble = false
        }

        statusItem?.button?.image = statusImage(trouble: trouble)
        NSApp.dockTile.badgeLabel = DockBadge.label(status.unreadMessages)

        // a refusal that happens while nobody is looking: a notification, or where the Mac does not allow them, the Dock
        // icon asks for a look, once
        if trouble, let signedOut, status.refusal != lastStatus?.refusal {
            notifier.send(.signedOut(signedOut))
            if !notifier.allowed, !window.isOnScreen || !NSApp.isActive {
                NSApp.requestUserAttention(.informationalRequest)
            }
        }
    }

    private func statusImage(trouble: Bool) -> NSImage? {
        let image = NSImage(
            systemSymbolName: trouble ? "exclamationmark.circle" : "opticaldisc",
            accessibilityDescription: trouble ? "cratedig: not signed in" : "cratedig")
        image?.isTemplate = true
        return image
    }

    // MARK: - Router

    /// Holds the listening port open on the router, or lets it go, as the settings say.
    private func mapPort() {
        if settings.openPort, let port = settings.listenPort {
            if case let .open(_, local, _) = mapper.status, local == port { return }
            mapper.start(port: port)
        } else {
            mapper.stop()
        }
    }

    private func portChanged(_ status: PortMapper.Status) {
        // in the app's console output too: where to look when a friend's router will not open the port
        print("cratedig: \(PortMapper.describe(status, short: true)) [\(status)]")
        fflush(stdout)

        portLine.title = PortMapper.describe(status, short: true)
        portLine.isHidden = status == .off
        settingsModel?.portStatus = PortMapper.describe(status)

        // the router chose another port outside than was asked for: Soulseek tells others the port this Mac listens on,
        // so listen on the one the router gave, and map that. Twice at most, should the router keep moving it
        if case let .open(_, local, external) = status, local != external, portMovedForRouter < 2 {
            portMovedForRouter += 1
            settings.listenPort = external
            try? settings.save(to: paths.settingsFile)
            settingsModel?.listenPortMoved(to: external)
            server.restart(with: settings)
            mapper.start(port: external)
        }
    }

    // MARK: - Setup

    private func showSetup() {
        let model = SetupModel(
            server: server,
            paths: paths,
            settings: settings,
            finished: { [weak self] settings in self?.setupFinished(settings) },
            dismissed: { [weak self] in self?.leaveSetup() })

        setup = model
        window.showView(NSHostingView(rootView: SetupView(model: model)))
        window.show()
    }

    /// Not Now, or Settings opened from the setup: the app as it is, without an account if none was signed in.
    private func leaveSetup() {
        guard setup != nil else { return }

        setup = nil
        if case .running = server.state {
            openPage()
        } else {
            window.showStatus("Starting cratedig…")
        }
    }

    private func setupFinished(_ settings: DesktopSettings) {
        self.settings = settings
        setup = nil
        window.showStatus("Starting cratedig…")

        // the shares are read when the server starts; once it answers, the page opens
        server.restart(with: settings)
    }

    // MARK: - Settings

    @objc func showSettings(_ sender: Any?) {
        showSettings(tab: nil)
    }

    /// Settings, on `tab`, or the tab it was last left on.
    func showSettings(tab: SettingsTab?) {
        guard let server else { return }

        // Settings is the way out of the setup as much as Not Now is: it can sign in and choose shares itself
        leaveSetup()

        // as saved: a sign-in the setup finished a moment ago is in the file before it is anywhere else
        settings = DesktopSettings.load(from: paths.settingsFile) ?? settings

        let model = SettingsModel(
            settings: settings,
            server: server,
            mapper: mapper,
            paths: paths,
            apply: { [weak self] settings in self?.apply(settings) },
            accountChanged: { [weak self] settings in self?.settings = settings },
            appearanceChanged: { [weak self] appearance in self?.setAppearance(appearance) },
            keepRunningChanged: { [weak self] keep in self?.setKeepRunning(keep) },
            checksForUpdates: updater.checksAutomatically,
            checkForUpdatesChanged: { [weak self] on in self?.updater.checksAutomatically = on },
            openAdvanced: { [weak self] in self?.openAdvanced() },
            logOut: { [weak self] in self?.confirmLogOut() })

        settingsModel = model
        settingsWindow.show(model: model, tab: tab)
    }

    /// What a clicked notification is about: a section of the page, in the window, or Settings' Account.
    private func openFromNotification(_ target: String) {
        if target == Notifier.accountSettings {
            showSettings(tab: .account)
            return
        }

        // first: with the window closed there is no page, and the one it opens goes straight there
        window.open(section: target)
        showMainWindow(nil)
    }

    /// Settings, with the account's choice open (I have an account, or create one): from the banner shown when the
    /// account signed in somewhere else.
    private func useAnotherAccount() {
        showSettings(tab: .account)
        settingsModel?.changingAccount = true
    }

    // MARK: - What the page asks for

    private func pageAsked(_ request: MainWindow.PageRequest) {
        switch request {
        case .openSettings:
            showSettings(nil)
        case .logOut:
            confirmLogOut()
        case .restartServer:
            window.showStatus("Restarting cratedig\u{2026}")
            server?.restart(with: settings)
        case let .conversionsEnded(converted, failed, nil):
            notifier.send(.conversionsEnded(converted: converted, failed: failed))
        case let .conversionsEnded(converted, failed, id?):
            notifier.sendForPage(.conversionsEnded(converted: converted, failed: failed)) { [weak self] sent in
                self?.window.tellPageNotified(id, sent: sent)
            }
        case let .notify(id, note):
            notifier.sendForPage(note) { [weak self] sent in self?.window.tellPageNotified(id, sent: sent) }
        case .notificationsAsked:
            notifier.refresh()
        case .logIn:
            logPageInAgain()
        }
    }

    /// The server refused the page's login (it expired, or the Mac's clock moved) and the page asks for a new one: the
    /// app logs in again and hands the page the token, and the page carries on with no login form and without loading
    /// again. A page that keeps asking is shown afresh (`PageLoginGuard`); a login the server refuses is said in the
    /// window, in place of the page.
    private func logPageInAgain() {
        guard !quitting, let server, case .running = server.state else {
            // the server is starting or has stopped: the window says so itself, in place of the page
            window.notLoggedInAgain()
            return
        }

        if loginGuard.asked(at: ProcessInfo.processInfo.systemUptime) == .showAfresh {
            PageLoginGuard.log.notice("the page asked for a new login three times within a minute: showing the page afresh")
            openPage()
            return
        }

        Task { @MainActor in
            do {
                let token = try await server.login()
                window.loggedInAgain(token: token)
                PageLoginGuard.log.notice("the page asked for a new login: logged in again")
            } catch let error as URLError where error.code == .userAuthenticationRequired {
                PageLoginGuard.log.error("the page asked for a new login, which the server refused")
                window.showStatus("cratedig could not log its window in: \(error.localizedDescription)", busy: false)
            } catch {
                // the server does not answer: if it has stopped, the window says so as soon as that is noticed
                window.notLoggedInAgain()
            }
        }
    }

    /// The server's own settings page (the web UI's System), from Settings' Advanced.
    private func openAdvanced() {
        settingsWindow.close()
        window.open(section: "/system")
        showMainWindow(nil)
    }

    // MARK: - Appearance

    private func setAppearance(_ appearance: DesktopSettings.Appearance) {
        // as saved, so only this changes: Settings may hold edits not applied yet
        guard var saved = DesktopSettings.load(from: paths.settingsFile) ?? settings else { return }
        saved.appearance = appearance
        try? saved.save(to: paths.settingsFile)
        settings.appearance = appearance
        applyAppearance(appearance)
    }

    /// The whole app's look: its windows, and the page, which follows it as the system's light or dark.
    private func applyAppearance(_ appearance: DesktopSettings.Appearance) {
        switch appearance {
        case .system:
            NSApp.appearance = nil
        case .light:
            NSApp.appearance = NSAppearance(named: .aqua)
        case .dark:
            NSApp.appearance = NSAppearance(named: .darkAqua)
        }
    }

    // MARK: - Log Out

    private func confirmLogOut() {
        let alert = NSAlert()
        alert.messageText = "Log out of Soulseek?"
        alert.informativeText = "cratedig forgets the account on this Mac and goes back to its first screen, where you "
            + "can sign in again or create an account. Your downloads and shared folders stay as they are."
        let logOut = alert.addButton(withTitle: "Log Out")
        logOut.hasDestructiveAction = true
        alert.addButton(withTitle: "Cancel")

        NSApp.activate(ignoringOtherApps: true)
        if alert.runModal() == .alertFirstButtonReturn {
            self.logOut()
        }
    }

    /// Forgets the account, restarts the server without one (which signs it out of Soulseek), and shows the setup's
    /// first screen.
    private func logOut() {
        guard var signedOut = DesktopSettings.load(from: paths.settingsFile) ?? settings else { return }
        signedOut.soulseekUsername = nil
        signedOut.soulseekPassword = nil
        signedOut.setupComplete = false
        try? signedOut.save(to: paths.settingsFile)
        settings = signedOut

        settingsWindow.close()
        server?.restart(with: signedOut)
        showSetup()
    }

    private func apply(_ settings: DesktopSettings) {
        // a port chosen in Settings: the router may move this one too
        if settings.listenPort != self.settings?.listenPort {
            portMovedForRouter = 0
        }
        self.settings = settings
        window.showStatus("Applying your settings…")
        server.restart(with: settings)
        mapPort()
    }

    // MARK: - Window

    @objc func showMainWindow(_ sender: Any?) {
        let reopening = !window.isVisible
        window.show()

        if let setup {
            window.showView(NSHostingView(rootView: SetupView(model: setup)))
        } else if reopening, case .running = server?.state {
            openPage()
        }
    }

    // never by AppKit's own rule, which counts Settings and About as windows: see `quitWhenWindowClosesIfChosen`
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    /// With "Keep running in the menu bar" turned off in Settings, closing the main window quits, the way Quit does.
    private func quitWhenWindowClosesIfChosen() {
        NotificationCenter.default.addObserver(forName: .mainWindowClosed, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                // settings that could not be read keep the app running, as a missing value does
                guard let self, self.settings?.keepRunning == false else { return }
                AppDelegate.quit()
            }
        }
    }

    private func setKeepRunning(_ keep: Bool) {
        // as saved, so only this changes: Settings may hold edits not applied yet
        guard var saved = DesktopSettings.load(from: paths.settingsFile) ?? settings else { return }
        saved.keepRunning = keep
        try? saved.save(to: paths.settingsFile)
        settings.keepRunning = keep
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if !flag { showMainWindow(nil) }
        return true
    }

    /// Notifications may have been allowed or turned off in System Settings meanwhile: the page is told, coming
    /// back and going away, so it knows where its toasts go while the window is not in focus.
    func applicationDidBecomeActive(_ notification: Notification) {
        notifier.refresh()
    }

    func applicationDidResignActive(_ notification: Notification) {
        notifier.refresh()
    }

    // MARK: - Quitting

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard let server, !quitting else { return .terminateNow }

        quitting = true

        // the router is told the port is free again; it would also let it lapse at the end of its lease
        mapper.stop()
        window.showStatus("Stopping cratedig…")
        server.stop { NSApp.reply(toApplicationShouldTerminate: true) }
        return .terminateLater
    }

    /// Quit when asked to by a signal too (a logout, `kill`), so the server is stopped rather than left behind.
    private func handleTerminationSignal() {
        signal(SIGTERM, SIG_IGN)
        let source = DispatchSource.makeSignalSource(signal: SIGTERM, queue: .main)
        source.setEventHandler { AppDelegate.quit() }
        source.resume()
        signalSource = source
    }

    // MARK: - Menus

    private func makeStatusItem() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = statusImage(trouble: false)

        let menu = NSMenu()
        statusLine.isEnabled = false
        menu.addItem(statusLine)
        portLine.isEnabled = false
        portLine.isHidden = true
        menu.addItem(portLine)
        menu.addItem(.separator())
        menu.addItem(withTitle: "Open cratedig", action: #selector(showMainWindow(_:)), keyEquivalent: "")
        menu.addItem(withTitle: "Settings…", action: #selector(showSettings(_:)), keyEquivalent: "")
        if let check = updater.menuItem() {
            menu.addItem(check)
        }
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit cratedig", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "")
        item.menu = menu

        statusItem = item
    }

    private func makeMainMenu() -> NSMenu {
        let main = NSMenu()

        let app = NSMenu()
        app.addItem(withTitle: "About cratedig", action: #selector(showAbout(_:)), keyEquivalent: "")
        if let check = updater.menuItem() {
            app.addItem(check)
        }
        app.addItem(.separator())
        app.addItem(withTitle: "Settings…", action: #selector(showSettings(_:)), keyEquivalent: ",")
        app.addItem(.separator())
        app.addItem(withTitle: "Hide cratedig", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        let others = app.addItem(withTitle: "Hide Others", action: #selector(NSApplication.hideOtherApplications(_:)), keyEquivalent: "h")
        others.keyEquivalentModifierMask = [.command, .option]
        app.addItem(withTitle: "Show All", action: #selector(NSApplication.unhideAllApplications(_:)), keyEquivalent: "")
        app.addItem(.separator())
        app.addItem(withTitle: "Quit cratedig", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        main.addItem(submenu: app, title: "cratedig")

        let file = NSMenu(title: "File")
        file.addItem(withTitle: "Convert Files\u{2026}", action: #selector(convertFiles(_:)), keyEquivalent: "o")
        main.addItem(submenu: file, title: "File")

        // without these, copy and paste do nothing in a web view: the page gets the keys only through the menu
        let edit = NSMenu(title: "Edit")
        edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
        let redo = edit.addItem(withTitle: "Redo", action: Selector(("redo:")), keyEquivalent: "z")
        redo.keyEquivalentModifierMask = [.command, .shift]
        edit.addItem(.separator())
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        edit.addItem(.separator())
        // the search field, from anywhere: what ⌘F is in a Mac app
        edit.addItem(withTitle: "Find\u{2026}", action: #selector(find(_:)), keyEquivalent: "f")
        main.addItem(submenu: edit, title: "Edit")

        let view = NSMenu(title: "View")
        view.addItem(withTitle: "Reload", action: #selector(reload(_:)), keyEquivalent: "r")
        view.addItem(withTitle: "Back", action: #selector(goBack(_:)), keyEquivalent: "[")
        main.addItem(submenu: view, title: "View")

        // filled by the page: its own sections, when it lists them
        goMenuItem.submenu = goMenu
        goMenuItem.isHidden = true
        main.addItem(goMenuItem)

        let windowMenu = NSMenu(title: "Window")
        windowMenu.addItem(withTitle: "cratedig", action: #selector(showMainWindow(_:)), keyEquivalent: "0")
        windowMenu.addItem(withTitle: "Minimize", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        windowMenu.addItem(withTitle: "Zoom", action: #selector(NSWindow.performZoom(_:)), keyEquivalent: "")
        windowMenu.addItem(withTitle: "Close", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        main.addItem(submenu: windowMenu, title: "Window")
        NSApp.windowsMenu = windowMenu

        return main
    }

    @objc private func reload(_ sender: Any?) { window.reload() }

    /// File > Convert Files: the window, and a sheet to choose them in.
    @objc private func convertFiles(_ sender: Any?) {
        showMainWindow(sender)
        window.chooseFilesToConvert()
    }

    /// Files dropped on the window or chosen to convert: registered with the server, then handed to the page, which
    /// opens the Convert dialog with them (docs/audio-conversion.md, "Files that are not downloads").
    private func convert(_ files: [URL]) {
        guard let server else { return }

        Task { @MainActor [weak self] in
            guard let registered = await server.registerFilesToConvert(files) else {
                let alert = NSAlert()
                alert.messageText = "These files can't be converted now"
                alert.informativeText = "Converting files needs conversion turned on, in Settings, under Conversion."
                alert.runModal()
                return
            }
            self?.window.convertFiles(registered)
        }
    }

    /// Edit > Find: the window, on the list of searches, with the caret in the search field.
    @objc private func find(_ sender: Any?) {
        // first: with the window closed there is no page, and the one it opens goes straight to the searches
        window.find()
        showMainWindow(sender)
    }

    // MARK: - Go

    /// Go: the page's own sections, the first nine on ⌘1 to ⌘9, so the keyboard reaches each without the page's
    /// menu. The page says which there are (src/web/src/lib/desktopApp.js), so the app keeps no list of its own.
    private var debugBridge: DebugBridge?

    /// What the debug bridge offers:
    /// - `POST /eval`, script as the body: run in the page as an async function's body; `{ "result": … }` or `{ "error" }`.
    /// - `POST /media`, `play`, `pause`, `toggle` or `seek 42` as the body: passed to the player as macOS would.
    /// - `GET /nowplaying`: what the app last told macOS's Now Playing.
    /// - `GET /window`: the window's title bar and its buttons, as `WindowHeader` placed them, whether it is open, and the
    ///   page's web process.
    /// - `POST /window`, `close` or `open` as the body: the window closed as its close button does, or opened again.
    /// - `POST /notify`, `downloads` or `message` as the body: a notification of that kind sent as if it had happened,
    ///   and what the Mac says about notifications from the app (`authorization`: 0 not asked, 1 denied, 2 allowed).
    /// - `POST /settings`, a tab's name as the body: Settings opened on it; its title, tabs and that page as PNG. Not
    ///   the Account tab, which shows the account.
    private func debugRequest(_ request: DebugBridge.Request, _ respond: @escaping DebugBridge.Respond) {
        let body = String(decoding: request.body, as: UTF8.self)

        switch (request.method, request.path) {
        case ("POST", "/eval"):
            window.evaluate(body) { result in
                switch result {
                case let .success(value):
                    respond(200, ["result": DebugBridge.jsonValue(value)])
                case let .failure(error):
                    respond(200, ["error": error.localizedDescription])
                }
            }
        case ("POST", "/media"):
            let words = body.split(separator: " ").map(String.init)
            let status = nowPlaying.command(words.first ?? "", words.count > 1 ? Double(words[1]) : nil)
            respond(200, ["status": status == .success ? "success" : "no page"])
        case ("POST", "/snapshot"):
            window.snapshot(of: body) { png in
                if let png {
                    respond(200, ["png": png.base64EncodedString()])
                } else {
                    respond(200, ["error": "nothing on the page matches, or it has no size"])
                }
            }
        case ("GET", "/nowplaying"):
            respond(200, nowPlaying.published.merging(["audio": window.audioState]) { current, _ in current })
        case ("GET", "/window"):
            respond(200, window.headerState)
        case ("POST", "/window"):
            if body.hasPrefix("close") {
                window.close()
            } else {
                showMainWindow(nil)
            }
            respond(200, window.headerState)
        case ("POST", "/notify"):
            notifier.send(body.hasPrefix("message") ? .messages(from: ["cratedig"], count: 1) : .downloadsFinished(1))
            // the Mac's answer, once it has had a moment to ask
            DispatchQueue.main.asyncAfter(deadline: .now() + 2) {
                UNUserNotificationCenter.current().getNotificationSettings { settings in
                    respond(200, [
                        "authorization": settings.authorizationStatus.rawValue,
                        "alerts": settings.alertSetting.rawValue,
                    ])
                }
            }
        case ("POST", "/settings"):
            guard let tab = SettingsTab(rawValue: body.trimmingCharacters(in: .whitespacesAndNewlines)), tab != .account else {
                respond(400, ["error": "a tab other than account: general, sharing, downloads, conversion or network"])
                return
            }
            showSettings(tab: tab)
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
                respond(200, self?.settingsWindow.state ?? [:])
            }
        default:
            respond(404, ["error": "unknown: \(request.method) \(request.path)"])
        }
    }

    /// The track in macOS's Now Playing, and the media keys: passed to the page's player.
    private lazy var nowPlaying = NowPlaying(send: { [weak self] action, value in
        self?.window.mediaCommand(action, value: value) ?? false
    })

    private let goMenu = NSMenu(title: "Go")
    private let goMenuItem = NSMenuItem(title: "Go", action: nil, keyEquivalent: "")

    private func sectionsChanged(_ sections: [PageSection]) {
        goMenu.removeAllItems()
        for (index, section) in sections.enumerated() {
            let item = goMenu.addItem(
                withTitle: section.title, action: #selector(goTo(_:)), keyEquivalent: index < 9 ? "\(index + 1)" : "")
            item.representedObject = section.path
        }
        goMenuItem.isHidden = sections.isEmpty
    }

    @objc private func goTo(_ sender: NSMenuItem) {
        guard let path = sender.representedObject as? String else { return }

        window.open(section: path)
        if !window.isVisible {
            showMainWindow(nil)
        }
    }
    @objc private func goBack(_ sender: Any?) { window.goBack() }

    /// The licence's terms, where the app says what it is: a modified version of slskd, and where its source is.
    @objc private func showAbout(_ sender: Any?) {
        let credits = NSMutableAttributedString(
            string: "cratedig is a modified version of slskd. It is not maintained by, endorsed by, or affiliated with the "
                + "slskd project or its author(s).\n\nFree software under the GNU Affero General Public License v3.0, "
                + "with Additional Terms. Source: ",
            attributes: [.font: NSFont.systemFont(ofSize: 11)])
        credits.append(NSAttributedString(
            string: "https://github.com/deviationist/cratedig",
            attributes: [.font: NSFont.systemFont(ofSize: 11), .link: URL(string: "https://github.com/deviationist/cratedig")!]))
        credits.append(NSAttributedString(
            string: "\n\nIncludes FFmpeg, under the LGPL v2.1 or later.",
            attributes: [.font: NSFont.systemFont(ofSize: 11)]))
        // the tempo helper, in a build that carries it: its licence, and where its source is: the "Source: " line of
        // Resources/rbx/SOURCE.txt (bin/build-rbx-analyze), rbx-sdk's public repository at the tag it was built from
        if Bundle.main.url(forResource: "rbx-analyze", withExtension: nil, subdirectory: "rbx") != nil {
            credits.append(NSAttributedString(
                string: "\n\nIncludes rbx-analyze, built from rbx-sdk and rbxport, under the GNU GPL v3 or later.",
                attributes: [.font: NSFont.systemFont(ofSize: 11)]))
            if let source = Self.helperSource() {
                credits.append(NSAttributedString(string: " Source: ", attributes: [.font: NSFont.systemFont(ofSize: 11)]))
                credits.append(NSAttributedString(
                    string: source.absoluteString,
                    attributes: [.font: NSFont.systemFont(ofSize: 11), .link: source]))
            }
        }

        NSApp.activate(ignoringOtherApps: true)
        NSApp.orderFrontStandardAboutPanel(options: [.credits: credits])
    }

    /// The helper's source, from the first "Source: https://…" line of its SOURCE.txt; nil where there is none.
    private static func helperSource() -> URL? {
        guard let file = Bundle.main.url(forResource: "SOURCE", withExtension: "txt", subdirectory: "rbx"),
              let text = try? String(contentsOf: file, encoding: .utf8) else { return nil }
        for line in text.split(separator: "\n") where line.hasPrefix("Source: https://") {
            return URL(string: String(line.dropFirst("Source: ".count)).trimmingCharacters(in: .whitespaces))
        }
        return nil
    }
}

private extension NSMenu {
    func addItem(submenu: NSMenu, title: String) {
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        item.submenu = submenu
        addItem(item)
    }
}

extension AppDelegate: NSMenuItemValidation {
    /// View, Back: greyed out where the page has nowhere to go back to; Go, while the setup is showing; File, Convert
    /// Files, while files cannot be converted.
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        switch menuItem.action {
        case #selector(goBack(_:)):
            return window.canGoBack
        case #selector(goTo(_:)):
            // not over the first-run setup, which has its own way on
            return setup == nil
        case #selector(convertFiles(_:)):
            // with the page there, and conversion on
            return setup == nil && window.takesFiles()
        default:
            return true
        }
    }
}
