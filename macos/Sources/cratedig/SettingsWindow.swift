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

/// Settings (Command-comma): the account, what is shared, and where downloads go. The same choices the first-run setup
/// makes, to change later.
@MainActor
final class SettingsModel: ObservableObject {
    @Published var folders: [URL]
    @Published var shareDownloads: Bool
    @Published var notice: String?
    @Published var username: String
    @Published var changingAccount: Bool
    @Published var downloads: URL
    @Published var downloadsNotice: String?

    /// Speed and slots, as the form edits them: a limit is on or off, and a number while on.
    @Published var uploadSlots: Int
    @Published var limitUploads: Bool
    @Published var uploadLimit: Int
    @Published var limitDownloads: Bool
    @Published var downloadLimit: Int
    @Published var openPort: Bool
    @Published var portStatus: String

    /// Applied as it is chosen, not with Apply: it changes how the app looks, and nothing the server does.
    @Published var appearance: DesktopSettings.Appearance {
        didSet {
            guard appearance != oldValue else { return }
            saved.appearance = appearance
            appearanceChanged(appearance)
        }
    }

    let openAdvanced: () -> Void
    let logOut: () -> Void
    private let appearanceChanged: (DesktopSettings.Appearance) -> Void

    let listenPort: Int

    let account: AccountSignIn
    private let defaultDownloads: URL
    private let paths: Paths
    private var saved: DesktopSettings
    private let apply: (DesktopSettings) -> Void

    init(
        settings: DesktopSettings,
        server: ServerController,
        mapper: PortMapper,
        paths: Paths,
        apply: @escaping (DesktopSettings) -> Void,
        accountChanged: @escaping (DesktopSettings) -> Void,
        appearanceChanged: @escaping (DesktopSettings.Appearance) -> Void,
        openAdvanced: @escaping () -> Void,
        logOut: @escaping () -> Void
    ) {
        saved = settings
        self.paths = paths
        // the setting, not where the server writes this moment: a testing override would read as a change
        downloads = settings.downloadsFolder.map { URL(fileURLWithPath: $0, isDirectory: true) } ?? paths.downloads
        defaultDownloads = paths.downloads
        uploadSlots = settings.uploadSlots ?? 10
        limitUploads = settings.uploadSpeedLimit != nil
        uploadLimit = settings.uploadSpeedLimit ?? 1000
        limitDownloads = settings.downloadSpeedLimit != nil
        downloadLimit = settings.downloadSpeedLimit ?? 5000
        openPort = settings.openPort
        appearance = settings.appearance
        self.appearanceChanged = appearanceChanged
        self.openAdvanced = openAdvanced
        self.logOut = logOut
        listenPort = settings.listenPort ?? Port.listenRange.lowerBound
        portStatus = PortMapper.describe(mapper.status)
        self.apply = apply
        username = settings.soulseekUsername ?? ""
        changingAccount = !settings.hasAccount
        folders = settings.shares.map { URL(fileURLWithPath: $0, isDirectory: true) }
        shareDownloads = settings.shareDownloads

        account = AccountSignIn(server: server, paths: paths, settings: settings)
        account.username = ""

        // signing in here is choosing to run the app without the setup: it is not asked for again
        account.signedIn = { [weak self] signedIn in
            guard let self else { return }

            var settings = signedIn
            settings.setupComplete = true
            try? settings.save(to: paths.settingsFile)

            saved.soulseekUsername = settings.soulseekUsername
            saved.soulseekPassword = settings.soulseekPassword
            saved.setupComplete = true
            username = settings.soulseekUsername ?? ""
            changingAccount = false
            account.update(saved)
            accountChanged(saved)
        }
    }

    /// The settings as the form has them.
    private var edited: DesktopSettings {
        var settings = saved
        settings.shares = folders.map(\.path)
        settings.shareDownloads = shareDownloads
        settings.downloadsFolder = downloads.standardizedFileURL == defaultDownloads.standardizedFileURL ? nil : downloads.path
        settings.uploadSlots = uploadSlots == 10 ? nil : uploadSlots
        settings.uploadSpeedLimit = limitUploads ? max(uploadLimit, 1) : nil
        settings.downloadSpeedLimit = limitDownloads ? max(downloadLimit, 1) : nil
        settings.openPort = openPort
        return settings
    }

    var changed: Bool {
        let now = edited
        return now.shares != saved.shares || now.shareDownloads != saved.shareDownloads
            || now.downloadsFolder != saved.downloadsFolder || now.uploadSlots != saved.uploadSlots
            || now.uploadSpeedLimit != saved.uploadSpeedLimit || now.downloadSpeedLimit != saved.downloadSpeedLimit
            || now.openPort != saved.openPort
    }

    func chooseDownloads() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "Use for Downloads"
        panel.message = "Choose where finished downloads go."
        panel.directoryURL = downloads.deletingLastPathComponent()

        guard panel.runModal() == .OK, let folder = panel.url else { return }

        switch SharedFolders.checkDownloads(folder, shares: folders, paths: paths) {
        case let .refuse(reason), let .confirm(reason):
            downloadsNotice = reason
        case .ok:
            downloadsNotice = nil
            downloads = folder
        }
    }

    func defaultDownloadsFolder() {
        downloadsNotice = nil
        downloads = defaultDownloads
    }

    var downloadsMoved: Bool {
        downloads.standardizedFileURL != (saved.downloadsFolder.map { URL(fileURLWithPath: $0) } ?? defaultDownloads).standardizedFileURL
    }

    func addFolder() {
        notice = FolderPicker.add(to: &folders, paths: paths, downloads: downloads)
    }

    func remove(_ folder: URL) {
        folders.removeAll { $0 == folder }
    }

    func save() {
        saved = edited
        try? saved.save(to: paths.settingsFile)
        account.update(saved)
        apply(saved)
    }

    func revert() {
        folders = saved.shares.map { URL(fileURLWithPath: $0, isDirectory: true) }
        shareDownloads = saved.shareDownloads
        downloads = saved.downloadsFolder.map { URL(fileURLWithPath: $0, isDirectory: true) } ?? defaultDownloads
        uploadSlots = saved.uploadSlots ?? 10
        limitUploads = saved.uploadSpeedLimit != nil
        uploadLimit = saved.uploadSpeedLimit ?? 1000
        limitDownloads = saved.downloadSpeedLimit != nil
        downloadLimit = saved.downloadSpeedLimit ?? 5000
        openPort = saved.openPort
        notice = nil
        downloadsNotice = nil
    }

}

struct SettingsView: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        Form {
            Section("Account") {
                if model.changingAccount {
                    IntentPicker(account: model.account)
                    AccountFields(account: model.account)

                    HStack {
                        if !model.username.isEmpty {
                            Button("Cancel") { model.changingAccount = false }
                        }

                        Spacer()

                        SignInButton(account: model.account)
                    }

                } else {
                    LabeledContent("Signed in to Soulseek as", value: model.username)
                    HStack {
                        Button("Sign In with a Different Account…") { model.changingAccount = true }
                        Button("Log Out…") { model.logOut() }
                    }
                }
            }

            Section("Appearance") {
                Picker("Appearance", selection: $model.appearance) {
                    Text("Same as Mac").tag(DesktopSettings.Appearance.system)
                    Text("Light").tag(DesktopSettings.Appearance.light)
                    Text("Dark").tag(DesktopSettings.Appearance.dark)
                }
                .pickerStyle(.segmented)
            }

            Section("Sharing") {
                ForEach(model.folders, id: \.self) { folder in
                    HStack {
                        Image(systemName: "folder.fill").foregroundStyle(.secondary)
                        Text(folder.lastPathComponent)
                        Text(folder.deletingLastPathComponent().path)
                            .foregroundStyle(.tertiary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                        Spacer()
                        Button {
                            model.remove(folder)
                        } label: {
                            Image(systemName: "minus.circle")
                        }
                        .buttonStyle(.borderless)
                        .help("Stop sharing this folder")
                    }
                }

                Button {
                    model.addFolder()
                } label: {
                    Label("Add a Folder…", systemImage: "plus")
                }

                if let notice = model.notice {
                    Label(notice, systemImage: "hand.raised.fill")
                        .foregroundStyle(.orange)
                        .fixedSize(horizontal: false, vertical: true)
                }

                Toggle("Share your downloads with others on Soulseek", isOn: $model.shareDownloads)

                OnlyMusicNote()
            }

            Section("Downloads") {
                LabeledContent("Finished downloads go to") {
                    Text(model.downloads.path.replacingOccurrences(of: NSHomeDirectory(), with: "~"))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }

                HStack {
                    Button("Change…") { model.chooseDownloads() }
                    Button("Use Downloads \u{25B8} cratedig") { model.defaultDownloadsFolder() }
                    Spacer()
                    Button("Show in Finder") { NSWorkspace.shared.open(model.downloads) }
                }

                if let notice = model.downloadsNotice {
                    Label(notice, systemImage: "hand.raised.fill")
                        .foregroundStyle(.orange)
                        .fixedSize(horizontal: false, vertical: true)
                }

                if model.downloadsMoved {
                    Text("New downloads go to the new folder. Downloads already finished stay where they are.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
            }

            Section("Connection") {
                Toggle("Open Soulseek\u{2019}s port on my router automatically", isOn: $model.openPort)

                Text(model.portStatus)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)

                Text("Other people connect to you on port \(model.listenPort). With it open, you find more and more people can download from you. cratedig asks the router with UPnP, NAT-PMP or PCP, and closes the port again when it quits.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            Section("Speed") {
                // the number beside its stepper, both at the right, as System Settings has them: inside the
                // stepper's label it followed the label's text instead, far from the arrows that change it
                LabeledContent("People who can download from you at once") {
                    HStack(spacing: 6) {
                        Text("\(model.uploadSlots)")
                            .monospacedDigit()
                        Stepper("People who can download from you at once", value: $model.uploadSlots, in: 1...30)
                            .labelsHidden()
                    }
                }

                Toggle("Limit upload speed", isOn: $model.limitUploads)
                if model.limitUploads {
                    SpeedField(title: "Upload at most", kib: $model.uploadLimit)
                }

                Toggle("Limit download speed", isOn: $model.limitDownloads)
                if model.limitDownloads {
                    SpeedField(title: "Download at most", kib: $model.downloadLimit)
                }

                Text("Sharing generously keeps Soulseek working, and many people only let you download if you do. Limit uploads only if they slow your connection down.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            // the server's own settings page, for troubleshooting: what the menu called System before Settings was
            // this window
            Section("Advanced") {
                HStack {
                    Text("The server\u{2019}s own settings, its files, events and logs.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                    Spacer()
                    Button("Open Advanced\u{2026}") { model.openAdvanced() }
                }
            }
        }
        .formStyle(.grouped)
        .safeAreaInset(edge: .bottom) {
            HStack {
                if model.changed {
                    Text("cratedig reconnects for a moment to apply this.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }

                Spacer()

                Button("Revert") { model.revert() }
                    .disabled(!model.changed)
                Button("Apply") { model.save() }
                    .keyboardShortcut(.defaultAction)
                    .disabled(!model.changed)
            }
            .padding(14)
            .background(.bar)
        }
        .frame(minWidth: 560, minHeight: 520)
    }
}

/// A speed limit in KiB/s, shown with what that is in the units people know.
private struct SpeedField: View {
    let title: String
    @Binding var kib: Int

    var body: some View {
        LabeledContent(title) {
            HStack(spacing: 6) {
                TextField("", value: $kib, format: .number)
                    .textFieldStyle(.roundedBorder)
                    .multilineTextAlignment(.trailing)
                    .frame(width: 90)
                Text("KB/s")
                Text("(\(String(format: "%.1f", Double(kib) * 8 * 1.024 / 1000)) Mbit/s)")
                    .foregroundStyle(.secondary)
            }
        }
    }
}

/// Sign in with an account, or make one: the same choice the setup starts with.
private struct IntentPicker: View {
    @ObservedObject var account: AccountSignIn

    var body: some View {
        Picker("", selection: $account.intent) {
            Text("I have an account").tag(AccountSignIn.Intent.signIn)
            Text("Create an account").tag(AccountSignIn.Intent.create)
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        .disabled(account.busy)
    }
}

/// The window around `SettingsView`, made afresh each time it is opened so it shows the settings as they are.
@MainActor
final class SettingsWindow {
    private var window: NSWindow?

    func show(model: SettingsModel) {
        let window = self.window ?? NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 600, height: 620),
            styleMask: [.titled, .closable, .resizable],
            backing: .buffered,
            defer: false)

        window.title = "cratedig Settings"
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: SettingsView(model: model))

        if self.window == nil {
            window.center()
            self.window = window
        }

        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)

        if let path = Snapshot.path, let content = window.contentView {
            Snapshot.write(content, to: path.replacingOccurrences(of: ".png", with: "-settings.png"), after: 2)
        }
    }

    func close() {
        window?.close()
    }
}
