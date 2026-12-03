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

/// First run: sign in to Soulseek (or make an account, which is the same thing), then choose what to share.
@MainActor
final class SetupModel: ObservableObject {
    enum Step {
        /// "I have an account" or "I'm new": signing in and making an account are one act to Soulseek, not to people.
        case choose
        case account
        case sharing
    }

    @Published var step: Step
    @Published var folders: [URL]
    @Published var shareDownloads: Bool
    @Published var notice: String?

    let account: AccountSignIn

    /// Nicotine+'s account and shared folders, when it is set up on this Mac.
    let nicotine = NicotineSettings.find()

    private let server: ServerController
    private let paths: Paths
    private var settings: DesktopSettings
    private let finished: (DesktopSettings) -> Void
    private let dismissed: () -> Void

    init(
        server: ServerController,
        paths: Paths,
        settings: DesktopSettings,
        finished: @escaping (DesktopSettings) -> Void,
        dismissed: @escaping () -> Void
    ) {
        self.server = server
        self.paths = paths
        self.settings = settings
        self.finished = finished
        self.dismissed = dismissed

        account = AccountSignIn(server: server, paths: paths, settings: settings)

        // an account already signed in with (the app was quit at the sharing step) is not asked for again
        step = settings.hasAccount ? .sharing : .choose
        folders = settings.shares.map { URL(fileURLWithPath: $0, isDirectory: true) }
        shareDownloads = settings.shareDownloads

        account.signedIn = { [weak self] settings in
            self?.settings = settings
            self?.created = self?.account.intent == .create
            self?.step = .sharing
        }
    }

    /// Whether the account was made just now, for the sharing step to say so.
    @Published private(set) var created = false

    var signedInAs: String { settings.soulseekUsername ?? "" }

    func choose(_ intent: AccountSignIn.Intent) {
        account.intent = intent
        step = .account
    }

    /// The account Nicotine+ signs in with, filled in: Sign In is still the user's to press, once Nicotine+ is quit.
    func useNicotineAccount() {
        account.intent = .signIn
        account.username = nicotine?.username ?? ""
        account.password = nicotine?.password ?? ""
        step = .account
    }

    /// Nicotine+'s shared folders, each through the same checks as one chosen by hand.
    func shareNicotineFolders() {
        var refused: [String] = []

        for folder in nicotine?.shares ?? [] {
            switch SharedFolders.check(folder, against: folders, paths: paths, downloads: server.downloads) {
            case .ok:
                folders.append(folder)
            case let .confirm(reason):
                let alert = NSAlert()
                alert.messageText = "Share \u{201C}\(folder.lastPathComponent)\u{201D}?"
                alert.informativeText = reason
                alert.addButton(withTitle: "Share It")
                alert.addButton(withTitle: "Skip It")
                if alert.runModal() == .alertFirstButtonReturn {
                    folders.append(folder)
                }
            case let .refuse(reason):
                refused.append("\u{201C}\(folder.lastPathComponent)\u{201D}: \(reason)")
            }
        }

        notice = refused.isEmpty ? nil : "Not shared from Nicotine+: " + refused.joined(separator: " ")
    }

    func back() {
        step = .choose
    }

    /// Leaves the setup for now: the app opens without an account, and Settings can sign in later. Asked again at the
    /// next launch while there is still no account.
    func notNow() {
        dismissed()
    }

    // MARK: - Sharing

    func addFolder() {
        notice = FolderPicker.add(to: &folders, paths: paths, downloads: server.downloads)
    }

    func remove(_ folder: URL) {
        folders.removeAll { $0 == folder }
    }

    func finish() {
        settings.shares = folders.map(\.path)
        settings.shareDownloads = shareDownloads
        settings.setupComplete = true
        save()
        finished(settings)
    }

    private func save() {
        try? settings.save(to: paths.settingsFile)
    }
}

/// Choosing a folder to share, with the checks in `SharedFolders`: used by the setup and by Settings.
@MainActor
enum FolderPicker {
    /// Asks for a folder and adds it to `folders` if it may be shared. Returns why not, when it may not.
    static func add(to folders: inout [URL], paths: Paths, downloads: URL) -> String? {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.prompt = "Share"
        panel.message = "Choose the folder your music is in."
        panel.directoryURL = FileManager.default.urls(for: .musicDirectory, in: .userDomainMask).first

        guard panel.runModal() == .OK, let folder = panel.url else { return nil }

        switch SharedFolders.check(folder, against: folders, paths: paths, downloads: downloads) {
        case .ok:
            folders.append(folder)
        case let .confirm(reason):
            let alert = NSAlert()
            alert.messageText = "Share \u{201C}\(folder.lastPathComponent)\u{201D}?"
            alert.informativeText = reason
            alert.addButton(withTitle: "Share It")
            alert.addButton(withTitle: "Cancel")
            if alert.runModal() == .alertFirstButtonReturn {
                folders.append(folder)
            }
        case let .refuse(reason):
            return reason
        }

        return nil
    }
}

/// The setup's screens, in the main window, before the UI.
struct SetupView: View {
    @ObservedObject var model: SetupModel

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                Image(nsImage: NSApp.applicationIconImage)
                    .resizable()
                    .frame(width: 72, height: 72)

                switch model.step {
                case .choose:
                    ChooseStep(model: model)
                case .account:
                    AccountStep(model: model)
                case .sharing:
                    SharingStep(model: model)
                }
            }
            .frame(maxWidth: 520, alignment: .leading)
            .padding(40)
            .frame(maxWidth: .infinity)
        }
    }
}

private struct ChooseStep: View {
    @ObservedObject var model: SetupModel

    var body: some View {
        Text("Welcome to cratedig")
            .font(.largeTitle.weight(.semibold))

        Text("cratedig finds music on Soulseek, a network of people sharing their collections, and downloads it. You need a Soulseek account to use it. It is free.")
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

        VStack(spacing: 12) {
            if let name = model.nicotine?.username {
                Choice(
                    symbol: "arrow.right.circle",
                    title: "Use my Nicotine+ account",
                    detail: "Nicotine+ on this Mac signs in as \u{201C}\(name)\u{201D}. cratedig can use the same account, and offer to share the same folders."
                ) { model.useNicotineAccount() }
            }

            Choice(
                symbol: "person.crop.circle.badge.checkmark",
                title: "I have a Soulseek account",
                detail: "Sign in with the username and password you use in Nicotine+, SoulseekQt or another Soulseek app."
            ) { model.choose(.signIn) }

            Choice(
                symbol: "person.crop.circle.badge.plus",
                title: "I\u{2019}m new to Soulseek",
                detail: "Create a free account here, in a moment. There is no website to sign up on and no email: cratedig makes it for you."
            ) { model.choose(.create) }
        }

        HStack {
            Spacer()
            Button("Not Now") { model.notNow() }
                .help("Open cratedig without signing in. You can sign in later in Settings.")
        }
    }
}

private struct Choice: View {
    let symbol: String
    let title: String
    let detail: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(alignment: .top, spacing: 14) {
                Image(systemName: symbol)
                    .font(.system(size: 28))
                    .foregroundStyle(.tint)
                    .frame(width: 36)

                VStack(alignment: .leading, spacing: 4) {
                    Text(title).font(.headline)
                    Text(detail)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }

                Spacer(minLength: 0)

                Image(systemName: "chevron.right").foregroundStyle(.tertiary)
            }
            .padding(16)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(.quaternary.opacity(0.5), in: RoundedRectangle(cornerRadius: 10))
            .contentShape(RoundedRectangle(cornerRadius: 10))
        }
        .buttonStyle(.plain)
    }
}

private struct AccountStep: View {
    @ObservedObject var model: SetupModel
    @ObservedObject var account: AccountSignIn

    init(model: SetupModel) {
        self.model = model
        account = model.account
    }

    var body: some View {
        Text(account.intent == .create ? "Create your Soulseek account" : "Sign in to Soulseek")
            .font(.largeTitle.weight(.semibold))

        Text(account.intent == .create
            ? "Soulseek has no sign-up page. cratedig creates your account the first time it signs in with a name nobody else has."
            : "Use the username and password of your Soulseek account.")
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

        AccountFields(account: account)

        HStack {
            Button("Back") { model.back() }
                .disabled(account.busy)

            Spacer()

            SignInButton(account: account)
        }

        if account.intent == .signIn {
            Text("Using Nicotine+ or SoulseekQt with this account? Quit it first: an account can only be signed in once at a time.")
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

private struct SharingStep: View {
    @ObservedObject var model: SetupModel

    var body: some View {
        Label(
            model.created
                ? "Your account \u{201C}\(model.signedInAs)\u{201D} is ready, and you are signed in."
                : "Signed in as \u{201C}\(model.signedInAs)\u{201D}.",
            systemImage: "checkmark.circle.fill")
            .foregroundStyle(.green)

        Text("Share your music")
            .font(.largeTitle.weight(.semibold))

        Text("Soulseek works because everyone shares. Many people only let you download from them if you share something back.")
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

        VStack(alignment: .leading, spacing: 8) {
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

            HStack {
                Button {
                    model.addFolder()
                } label: {
                    Label(model.folders.isEmpty ? "Choose Your Music Folder…" : "Add Another Folder…", systemImage: "plus")
                }

                if let shares = model.nicotine?.shares, !shares.isEmpty, !shares.allSatisfy({ model.folders.contains($0) }) {
                    Button("Share What Nicotine+ Shares") { model.shareNicotineFolders() }
                        .help(shares.map(\.path).joined(separator: "\n"))
                }
            }

            if let notice = model.notice {
                Label(notice, systemImage: "hand.raised.fill")
                    .foregroundStyle(.orange)
                    .fixedSize(horizontal: false, vertical: true)
            }

            Toggle("Share your downloads with others on Soulseek", isOn: $model.shareDownloads)
                .padding(.top, 4)
        }

        OnlyMusicNote()

        HStack {
            Spacer()

            Button("Skip for Now") { model.finish() }
                .disabled(!model.folders.isEmpty)

            Button(model.folders.isEmpty && !model.shareDownloads ? "Finish" : "Start Sharing") { model.finish() }
                .keyboardShortcut(.defaultAction)
        }

        Text("You can change what you share later, in Settings.")
            .font(.callout)
            .foregroundStyle(.secondary)
    }
}


/// What sharing does and does not send, said where the user chooses what to share.
struct OnlyMusicNote: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Label("Only music leaves your Mac", systemImage: "lock.shield.fill")
                .font(.headline)
            Text("cratedig shares audio files, and the cover pictures beside them. Documents, photos, playlists, hidden files and everything else in these folders stay private, and folders with no music in them are not shown at all. Others see the names of the folders from the one you chose downward, never where it is on your Mac.")
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(14)
        .background(.quaternary.opacity(0.5), in: RoundedRectangle(cornerRadius: 10))
    }
}
