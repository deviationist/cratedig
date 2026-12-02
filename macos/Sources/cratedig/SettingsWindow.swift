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

    let account: AccountSignIn
    let downloads: URL
    private let paths: Paths
    private var saved: DesktopSettings
    private let apply: (DesktopSettings) -> Void

    init(
        settings: DesktopSettings,
        server: ServerController,
        paths: Paths,
        apply: @escaping (DesktopSettings) -> Void,
        accountChanged: @escaping (DesktopSettings) -> Void
    ) {
        saved = settings
        self.paths = paths
        downloads = server.downloads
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

    var changed: Bool {
        folders.map(\.path) != saved.shares || shareDownloads != saved.shareDownloads
    }

    func addFolder() {
        notice = FolderPicker.add(to: &folders, paths: paths, downloads: downloads)
    }

    func remove(_ folder: URL) {
        folders.removeAll { $0 == folder }
    }

    func save() {
        saved.shares = folders.map(\.path)
        saved.shareDownloads = shareDownloads
        try? saved.save(to: paths.settingsFile)
        account.update(saved)
        apply(saved)
    }

    func revert() {
        folders = saved.shares.map { URL(fileURLWithPath: $0, isDirectory: true) }
        shareDownloads = saved.shareDownloads
        notice = nil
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
                    Button("Sign In with a Different Account…") { model.changingAccount = true }
                }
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

                Toggle("Share what you download with cratedig", isOn: $model.shareDownloads)

                OnlyMusicNote()
            }

            Section("Downloads") {
                LabeledContent("Finished downloads go to") {
                    HStack {
                        Text(model.downloads.path.replacingOccurrences(of: NSHomeDirectory(), with: "~"))
                            .foregroundStyle(.secondary)
                        Button("Show in Finder") { NSWorkspace.shared.open(model.downloads) }
                    }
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
    }

    func close() {
        window?.close()
    }
}
