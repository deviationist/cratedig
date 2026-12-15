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
import UniformTypeIdentifiers

/// Settings (Command-comma): the account, what is shared, where downloads go, conversion and the network, a tab each
/// (`SettingsTab`). The same choices the first-run setup makes, and more, to change later; one set of changes across the
/// tabs, applied together.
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

    /// The port other Soulseek users connect to, as the Network tab edits it, and why Apply refused one.
    @Published var listenPort: Int {
        didSet { portNotice = nil }
    }
    @Published var portNotice: String?

    /// Conversion, as the Conversion tab edits it, and the DJ players the server knows to offer there.
    @Published var conversion: DesktopSettings.Conversion
    @Published var profiles: [ConversionProfile] = []

    /// Searching, downloads, the profile and rooms, as their tabs edit them (`DesktopSettings`).
    @Published var helpOthersSearch: Bool
    @Published var limitDownloadSlots: Bool
    @Published var downloadSlots: Int
    @Published var deleteFileOnRemoval: Bool
    @Published var downloadRetries: Int
    @Published var writeBpm: Bool
    @Published var profileDescription: String
    @Published var profilePicture: String?
    @Published var rooms: [String]
    @Published var newRoom = ""
    @Published var searchDefaultFilter: String
    @Published var recallLastPhrase: Bool
    @Published var keepDownloadsDays: Int?
    @Published var keepUploadsDays: Int?
    @Published var keepSearchesDays: Int?

    /// The settings shown here that `slskd.yml` overrides, with the value the server has: keyed by setting.
    @Published var overrides: [String: String] = [:]

    /// Applied as it is chosen, not with Apply: it changes how the app looks, and nothing the server does.
    @Published var appearance: DesktopSettings.Appearance {
        didSet {
            guard appearance != oldValue else { return }
            saved.appearance = appearance
            appearanceChanged(appearance)
        }
    }

    /// Applied as it is chosen too: it is about the app's window, and nothing the server does.
    @Published var keepRunning: Bool {
        didSet {
            guard keepRunning != oldValue else { return }
            saved.keepRunning = keepRunning
            keepRunningChanged(keepRunning)
        }
    }

    /// Applied as it is chosen too: Sparkle keeps it, apart from the server's settings. Shown only where this build has
    /// an updater (`hasUpdater`); a developer's build has none.
    @Published var checkForUpdates: Bool {
        didSet {
            guard checkForUpdates != oldValue else { return }
            checkForUpdatesChanged(checkForUpdates)
        }
    }

    let hasUpdater: Bool

    let openAdvanced: () -> Void
    let logOut: () -> Void
    private let appearanceChanged: (DesktopSettings.Appearance) -> Void
    private let keepRunningChanged: (Bool) -> Void
    private let checkForUpdatesChanged: (Bool) -> Void

    let account: AccountSignIn
    private let defaultDownloads: URL
    private let paths: Paths

    /// Whether this copy of the app carries the tempo helper, without which no BPM is measured or written.
    var measuresTempo: Bool { FileManager.default.isExecutableFile(atPath: paths.tempoTool.path) }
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
        keepRunningChanged: @escaping (Bool) -> Void,
        checksForUpdates: Bool?,
        checkForUpdatesChanged: @escaping (Bool) -> Void,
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
        conversion = settings.conversion
        helpOthersSearch = settings.helpOthersSearch
        limitDownloadSlots = settings.downloadSlots != nil
        downloadSlots = settings.downloadSlots ?? 3
        deleteFileOnRemoval = settings.deleteFileOnRemoval
        downloadRetries = settings.downloadRetries ?? 3
        writeBpm = settings.writeBpm
        profileDescription = settings.profileDescription ?? ""
        profilePicture = settings.profilePicture
        rooms = settings.rooms
        searchDefaultFilter = settings.searchDefaultFilter ?? DesktopSettings.presetSearchFilter
        recallLastPhrase = settings.recallLastPhrase
        keepDownloadsDays = settings.keepDownloadsDays
        keepUploadsDays = settings.keepUploadsDays
        keepSearchesDays = settings.keepSearchesDays
        appearance = settings.appearance
        self.appearanceChanged = appearanceChanged
        keepRunning = settings.keepRunning
        self.keepRunningChanged = keepRunningChanged
        hasUpdater = checksForUpdates != nil
        checkForUpdates = checksForUpdates ?? false
        self.checkForUpdatesChanged = checkForUpdatesChanged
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

        // the players from the server, which keeps the list: one place to add one; and what the server has now, to say
        // where slskd.yml overrides a setting shown here
        Task { [weak self] in
            let profiles = await server.conversionProfiles()
            self?.profiles = profiles
            if let options = await server.currentOptions(), let self {
                overrides = saved.overridden(by: options)
            }
        }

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
        // unchanged stays as saved, none included: the form shows the range's first port where none is kept yet
        settings.listenPort = listenPort == shownListenPort ? saved.listenPort : listenPort
        settings.conversion = conversion
        settings.helpOthersSearch = helpOthersSearch
        settings.downloadSlots = limitDownloadSlots ? max(downloadSlots, 1) : nil
        settings.deleteFileOnRemoval = deleteFileOnRemoval
        settings.downloadRetries = downloadRetries == 3 ? nil : downloadRetries
        settings.writeBpm = writeBpm
        let description = profileDescription.trimmingCharacters(in: .whitespacesAndNewlines)
        settings.profileDescription = description.isEmpty ? nil : description
        settings.profilePicture = profilePicture
        settings.rooms = rooms
        settings.searchDefaultFilter = DesktopSettings.searchFilterChoice(searchDefaultFilter)
        settings.recallLastPhrase = recallLastPhrase
        settings.keepDownloadsDays = keepDownloadsDays
        settings.keepUploadsDays = keepUploadsDays
        settings.keepSearchesDays = keepSearchesDays
        return settings
    }

    var changed: Bool {
        edited != saved
    }

    /// The listening port as the form shows it before any edit.
    private var shownListenPort: Int {
        saved.listenPort ?? Port.listenRange.lowerBound
    }

    /// A free port of the app's own range, at random, as the app chose the first one.
    func chooseRandomListenPort() {
        listenPort = Port.listenRange.shuffled().first { $0 != listenPort && Port.isFree($0, anywhere: true) } ?? listenPort
    }

    /// The router moved the port (it gave another outside one, and the app now listens on that): what is saved follows,
    /// and so does the form, unless the user is changing it.
    func listenPortMoved(to port: Int) {
        let editing = listenPort != shownListenPort
        saved.listenPort = port
        if !editing {
            listenPort = port
        }
    }

    /// Why `port` cannot be the listening port, or nil when it can.
    private func listenPortProblem(_ port: Int) -> String? {
        if !Port.listenAllowed.contains(port) {
            return "Choose a port from \(Port.listenAllowed.lowerBound) to \(Port.listenAllowed.upperBound)."
        }
        if port == saved.port {
            return "Port \(port) is the one cratedig\u{2019}s window uses. Choose another."
        }
        if !Port.isFree(port, anywhere: true) {
            return "Another app on this Mac is using port \(port). Choose another."
        }
        return nil
    }

    /// What `slskd.yml` has for `setting`, where it overrides what is shown here.
    func override(_ setting: String) -> String? {
        overrides[setting]
    }

    /// A picture for the profile, copied into the app's folder: the original can then move or go.
    func chooseProfilePicture() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowedContentTypes = [.jpeg, .png, .gif]
        panel.prompt = "Use as Picture"
        panel.message = "Choose the picture other Soulseek users see on your profile."

        guard panel.runModal() == .OK, let picture = panel.url else { return }

        let copy = paths.home.appendingPathComponent("profile-picture.\(picture.pathExtension.lowercased())")
        let fileManager = FileManager.default
        for old in ["jpg", "jpeg", "png", "gif"].map({ paths.home.appendingPathComponent("profile-picture.\($0)") }) {
            try? fileManager.removeItem(at: old)
        }
        guard (try? fileManager.copyItem(at: picture, to: copy)) != nil else { return }
        profilePicture = copy.path
    }

    func addRoom() {
        let room = newRoom.trimmingCharacters(in: .whitespaces)
        guard !room.isEmpty, !room.contains(";"), !rooms.contains(room) else { return }
        rooms.append(room)
        newRoom = ""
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

    /// A folder of their own for converted copies.
    func chooseConversionFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "Use for Copies"
        panel.message = "Choose where converted copies go."
        panel.directoryURL = conversion.folder.map { URL(fileURLWithPath: $0, isDirectory: true) } ?? downloads

        guard panel.runModal() == .OK, let folder = panel.url else { return }
        conversion.folder = folder.path
        conversion.destination = "folder"
        // the original stays where it is when the copy goes elsewhere: replacing it needs the copy beside it
        if conversion.original == "replace" {
            conversion.original = "keep"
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
        // the server holds the port it listens on now, so only a new one is checked
        if listenPort != shownListenPort, let problem = listenPortProblem(listenPort) {
            portNotice = problem
            return
        }
        portNotice = nil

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
        listenPort = shownListenPort
        portNotice = nil
        conversion = saved.conversion
        helpOthersSearch = saved.helpOthersSearch
        limitDownloadSlots = saved.downloadSlots != nil
        downloadSlots = saved.downloadSlots ?? 3
        deleteFileOnRemoval = saved.deleteFileOnRemoval
        downloadRetries = saved.downloadRetries ?? 3
        writeBpm = saved.writeBpm
        profileDescription = saved.profileDescription ?? ""
        profilePicture = saved.profilePicture
        rooms = saved.rooms
        newRoom = ""
        searchDefaultFilter = saved.searchDefaultFilter ?? DesktopSettings.presetSearchFilter
        recallLastPhrase = saved.recallLastPhrase
        keepDownloadsDays = saved.keepDownloadsDays
        keepUploadsDays = saved.keepUploadsDays
        keepSearchesDays = saved.keepSearchesDays
        notice = nil
        downloadsNotice = nil
    }

}

/// Settings' tabs, in the order the toolbar shows them.
enum SettingsTab: String, CaseIterable {
    case general
    case account
    case sharing
    case downloads
    case conversion
    case network

    var title: String {
        switch self {
        case .general: "General"
        case .account: "Account"
        case .sharing: "Sharing"
        case .downloads: "Downloads"
        case .conversion: "Conversion"
        case .network: "Network"
        }
    }

    var symbol: String {
        switch self {
        case .general: "gearshape"
        case .account: "person.crop.circle"
        case .sharing: "folder"
        case .downloads: "arrow.down.circle"
        case .conversion: "waveform"
        case .network: "network"
        }
    }
}

/// One tab's page: its sections in a form, and the bar that applies what changed, on every tab, since a change made on
/// one is applied with those made on the others.
private struct SettingsPage<Content: View>: View {
    @ObservedObject var model: SettingsModel
    @ViewBuilder let content: () -> Content

    var body: some View {
        Form {
            content()
        }
        .formStyle(.grouped)
        .safeAreaInset(edge: .bottom) {
            HStack {
                // a refusal is said here, beside Apply, which is on every tab while the port is on one
                if let notice = model.portNotice {
                    Label(notice, systemImage: "hand.raised.fill")
                        .font(.callout)
                        .foregroundStyle(.orange)
                } else if model.changed {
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
        .frame(minWidth: 560, minHeight: 440)
    }
}

/// How long a list keeps its entries: until removed, or a number of days.
private struct KeepPicker: View {
    let title: String
    @Binding var days: Int?

    var body: some View {
        Picker(title, selection: $days) {
            ForEach(DesktopSettings.keepDays, id: \.self) { choice in
                Text(Self.label(choice)).tag(choice)
            }
        }
    }

    static func label(_ days: Int?) -> String {
        switch days {
        case nil: "Until I remove them"
        case 1: "1 day"
        case 7: "1 week"
        case 30: "1 month"
        case let days?: "\(days) days"
        }
    }
}

/// A line under a setting that says what it does.
private struct Explanation: View {
    let text: String

    init(_ text: String) {
        self.text = text
    }

    var body: some View {
        Text(text)
            .font(.callout)
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// Under a setting `slskd.yml` overrides: what the server has instead, and that it wins. Nothing otherwise.
private struct OverrideNote: View {
    @ObservedObject var model: SettingsModel
    let setting: String

    var body: some View {
        if let value = model.override(setting) {
            Label("slskd.yml sets this to \(value), and that wins over the setting here. Change it there, in Advanced, or remove it from the file.",
                  systemImage: "exclamationmark.triangle.fill")
                .font(.callout)
                .foregroundStyle(.orange)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// The page for `tab`.
@MainActor @ViewBuilder
func settingsPage(_ tab: SettingsTab, model: SettingsModel) -> some View {
    switch tab {
    case .general: GeneralSettings(model: model)
    case .account: AccountSettings(model: model)
    case .sharing: SharingSettings(model: model)
    case .downloads: DownloadsSettings(model: model)
    case .conversion: ConversionSettings(model: model)
    case .network: NetworkSettings(model: model)
    }
}

private struct GeneralSettings: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        SettingsPage(model: model) {
            Section("Appearance") {
                Picker("Appearance", selection: $model.appearance) {
                    Text("Same as Mac").tag(DesktopSettings.Appearance.system)
                    Text("Light").tag(DesktopSettings.Appearance.light)
                    Text("Dark").tag(DesktopSettings.Appearance.dark)
                }
                .pickerStyle(.segmented)
            }

            // what closing the window does: the app stays in the menu bar, or quits
            Section("Window") {
                Toggle("Keep running in the menu bar when the window is closed", isOn: $model.keepRunning)
                Explanation("Downloads, uploads and watched searches carry on while the window is closed. Turned off, closing the window quits cratedig.")
            }

            if model.hasUpdater {
                Section("Updates") {
                    Toggle("Check for updates automatically", isOn: $model.checkForUpdates)
                    Explanation("Once a day cratedig looks for a new version, and asks before installing one. Turned off, Check for Updates in the cratedig menu still looks when you ask.")
                }
            }

            // how long the lists keep what is finished: only the lists, no file is deleted
            Section("Lists") {
                KeepPicker(title: "Keep finished downloads", days: $model.keepDownloadsDays)
                OverrideNote(model: model, setting: "keepDownloadsDays")
                KeepPicker(title: "Keep finished uploads", days: $model.keepUploadsDays)
                OverrideNote(model: model, setting: "keepUploadsDays")
                KeepPicker(title: "Keep searches", days: $model.keepSearchesDays)
                OverrideNote(model: model, setting: "keepSearchesDays")
                Explanation("How long each stays in its list before it is taken off. Only the list: a downloaded file stays where it is.")
            }

            // the box a search is typed in: emptied by each search, and whether it offers the last phrase back
            Section("Search box") {
                Toggle("Offer the last search back, with Tab", isOn: $model.recallLastPhrase)
                OverrideNote(model: model, setting: "recallLastPhrase")
                Explanation(model.recallLastPhrase
                    ? "A search empties the box. The emptied box shows the last search in grey, and Tab puts it back, to search again with a word changed."
                    : "A search empties the box, and nothing is offered back.")
            }

            // the filter search results open with: a starting value, which the page's filter box changes for the search
            // on screen, and its Save as default for this app's page
            Section("Search results") {
                // a field's title in a grouped form is drawn as a label beside it, and the field itself has no
                // outline: the prompt goes inside a bordered field instead, as greyed text that typing replaces
                LabeledContent("Default search filter") {
                    TextField("Default search filter", text: $model.searchDefaultFilter, prompt: Text("No filter, when left empty"))
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .font(.body.monospaced())
                        .multilineTextAlignment(.leading)
                }
                OverrideNote(model: model, setting: "searchDefaultFilter")
                HStack {
                    Explanation("The filter new searches open with, in the filter box\u{2019}s own words: -.jpg hides files ending in .jpg, islossless keeps lossless files only. Empty opens them unfiltered. Save as default beside the filter box, in the window, wins over this.")
                    Spacer()
                    Button("Hide Images") { model.searchDefaultFilter = DesktopSettings.presetSearchFilter }
                        .disabled(model.searchDefaultFilter == DesktopSettings.presetSearchFilter)
                        .help("Go back to cratedig\u{2019}s own: images hidden")
                }
            }

            // whether they show, and how, is the Mac's to say: its own page for the app, a click away
            Section("Notifications") {
                HStack {
                    Text("Downloads that finish, messages, and being signed out of Soulseek, while the window is closed or in the background.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer()
                    Button("Notification Settings\u{2026}") {
                        let id = Bundle.main.bundleIdentifier ?? ""
                        if let url = URL(string: "x-apple.systempreferences:com.apple.Notifications-Settings.extension?id=\(id)") {
                            NSWorkspace.shared.open(url)
                        }
                    }
                }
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
    }
}

private struct AccountSettings: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        SettingsPage(model: model) {
            Section("Soulseek") {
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

            Section("Your profile") {
                LabeledContent("Description") {
                    TextField("Description", text: $model.profileDescription, prompt: Text("cratedig\u{2019}s own, when left empty"), axis: .vertical)
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .lineLimit(3...6)
                        .multilineTextAlignment(.leading)
                }
                OverrideNote(model: model, setting: "profileDescription")

                LabeledContent("Picture") {
                    HStack {
                        if let path = model.profilePicture, let image = NSImage(contentsOfFile: path) {
                            Image(nsImage: image)
                                .resizable()
                                .scaledToFill()
                                .frame(width: 40, height: 40)
                                .clipShape(RoundedRectangle(cornerRadius: 6))
                            Button("Remove") { model.profilePicture = nil }
                        } else {
                            Text("None").foregroundStyle(.secondary)
                        }
                        Button("Choose\u{2026}") { model.chooseProfilePicture() }
                    }
                }
                Explanation("What other Soulseek users see when they look at your profile. A small picture is best: it is sent to everyone who looks.")
            }

            Section("Rooms") {
                ForEach(model.rooms, id: \.self) { room in
                    HStack {
                        Image(systemName: "bubble.left.and.bubble.right").foregroundStyle(.secondary)
                        Text(room)
                        Spacer()
                        Button {
                            model.rooms.removeAll { $0 == room }
                        } label: {
                            Image(systemName: "minus.circle")
                        }
                        .buttonStyle(.borderless)
                        .help("Stop joining this room")
                    }
                }
                HStack {
                    TextField("Room name", text: $model.newRoom, prompt: Text("Room name"))
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .onSubmit { model.addRoom() }
                    Button("Add") { model.addRoom() }
                        .disabled(model.newRoom.trimmingCharacters(in: .whitespaces).isEmpty)
                }
                OverrideNote(model: model, setting: "rooms")
                Explanation("Chat rooms joined each time cratedig starts.")
            }
        }
    }
}

private struct SharingSettings: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        SettingsPage(model: model) {
            Section("Shared folders") {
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
        }
    }
}

private struct DownloadsSettings: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        SettingsPage(model: model) {
            Section("Finished downloads") {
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
                    Explanation("New downloads go to the new folder. Downloads already finished stay where they are.")
                }
            }

            Section("Removing downloads") {
                Toggle("Delete the file when a download is removed", isOn: $model.deleteFileOnRemoval)
                OverrideNote(model: model, setting: "deleteFileOnRemoval")
                Explanation(model.deleteFileOnRemoval
                    ? "Removing a download from the list deletes its file from your downloads folder too, after asking, naming the files. A file you moved elsewhere is not touched."
                    : "Removing a download only takes it off the list: its file stays where it is.")
            }

            Section("When a download fails") {
                LabeledContent("Try again up to") {
                    HStack(spacing: 6) {
                        Text(model.downloadRetries == 1 ? "1 time" : "\(model.downloadRetries) times")
                            .monospacedDigit()
                        Stepper("Try again up to", value: $model.downloadRetries, in: 1...10)
                            .labelsHidden()
                    }
                }
                OverrideNote(model: model, setting: "downloadRetries")
                Explanation("A download that fails, because the other user went away or the connection dropped, is tried again, waiting longer each time.")
            }

            if model.measuresTempo {
                Section("BPM") {
                    Toggle("Write the measured BPM into downloads that have none", isOn: $model.writeBpm)
                    OverrideNote(model: model, setting: "writeBpm")
                    Explanation(model.writeBpm
                        ? "A download whose file has no BPM tag gets the measured tempo, in whole beats, for DJ software that reads it. A BPM tag already there is never changed, and nothing is written while the file is being uploaded, converted or played."
                        : "The measured BPM is shown in cratedig only. Files are left as they are.")
                }
            }
        }
    }
}

/// Converting finished downloads (docs/audio-conversion.md): whether Convert is offered, what it converts for (a DJ
/// player, or rules of the user's own: which file types become which format), and what becomes of the copies and the
/// originals. That a copy is never better than its source is said once, at the top.
private struct ConversionSettings: View {
    @ObservedObject var model: SettingsModel

    private typealias Conversion = DesktopSettings.Conversion

    private var choice: Conversion { model.conversion }

    private static let customLabel = "A format of my choosing"

    /// What "Convert for" offers: each brand's players under its heading, by model, then a format of one's own.
    @ViewBuilder private var targets: some View {
        ForEach(ConversionProfileGroup.grouped(model.profiles)) { group in
            Section(group.brand) {
                ForEach(group.profiles) { profile in
                    Text(profile.model).tag(profile.name)
                }
            }
        }
        // a player chosen before, which the server no longer lists, still shows as it was chosen
        if choice.target != Conversion.custom,
           !model.profiles.contains(where: { $0.name == choice.target }) {
            Text(choice.target).tag(choice.target)
        }
        Divider()
        Text(Self.customLabel).tag(Conversion.custom)
    }

    /// The chosen target as the closed picker shows it: a player by its full label.
    private var chosenLabel: String {
        if choice.target == Conversion.custom { return Self.customLabel }
        return model.profiles.first(where: { $0.name == choice.target })?.label ?? choice.target
    }

    var body: some View {
        SettingsPage(model: model) {
            Section {
                Toggle("Offer to convert finished downloads", isOn: $model.conversion.enabled)
                OverrideNote(model: model, setting: "conversionEnabled")
                Explanation("Convert, on a finished download or a selection, makes a copy in another format, or in one a DJ player plays.")
                Explanation("A copy is never better than the file it comes from: never at a higher sample rate, bit depth or bitrate, and a lossy file (MP3, AAC, OGG, Opus, WMA) never becomes a lossless one. Every limit below is a ceiling: a file already under it keeps its own.")
            }

            Section("Convert for") {
                // closed, the picker names the whole device ("Pioneer DJ XDJ-RX"), where macOS lets it; open, a
                // heading per brand and its models under it
                if #available(macOS 15, *) {
                    Picker("Convert for", selection: $model.conversion.target) {
                        targets
                    } currentValueLabel: {
                        Text(chosenLabel)
                    }
                } else {
                    Picker("Convert for", selection: $model.conversion.target) {
                        targets
                    }
                }

                if choice.target == Conversion.custom {
                    Explanation("Each rule converts the file types ticked in it. A type can be in one rule only, and a type in no rule is left as it is.")
                    OverrideNote(model: model, setting: "conversionRules")
                } else {
                    Explanation("Only what the player cannot play is converted, to the best it takes.")
                }
            }
            .disabled(!choice.enabled)

            if choice.target == Conversion.custom {
                ForEach(Array(choice.rules.enumerated()), id: \.element.id) { offset, rule in
                    RuleSection(model: model, number: offset + 1, id: rule.id)
                }
                .disabled(!choice.enabled)

                Section {
                    HStack {
                        Spacer()
                        Button("Add Rule") { model.conversion.addRule() }
                    }
                }
                .disabled(!choice.enabled)
            }

            Section("As downloads finish") {
                Toggle("Convert each download as it finishes", isOn: $model.conversion.onCompletion)
                OverrideNote(model: model, setting: "conversionOnCompletion")
                Explanation(choice.target == Conversion.custom
                    ? "By the rule for its type. The Convert dialog starts each file from that rule too, and each conversion can make its own choice."
                    : "For the player above. The Convert dialog starts with it too, and each conversion can make its own choice.")
            }
            .disabled(!choice.enabled)

            Section("Copies") {
                Picker("Copies go", selection: $model.conversion.destination) {
                    Text("Beside the original").tag("beside")
                    Text("In a folder of their own").tag("folder")
                }

                if choice.destination == "folder" {
                    LabeledContent("Folder") {
                        HStack {
                            Text(choice.folder?.replacingOccurrences(of: NSHomeDirectory(), with: "~") ?? "None chosen")
                                .foregroundStyle(.secondary)
                                .lineLimit(1)
                                .truncationMode(.middle)
                            Button("Choose\u{2026}") { model.chooseConversionFolder() }
                        }
                    }
                    if choice.folder == nil {
                        Explanation("Until a folder is chosen, copies go beside the original.")
                    }
                }

                Picker("The original", selection: $model.conversion.original) {
                    Text("Is kept").tag("keep")
                    if choice.destination == "beside" {
                        Text("Is replaced by the copy").tag("replace")
                    }
                    Text("Is deleted").tag("remove")
                }
                Explanation("Only once the copy is checked. Replaced, the copy takes the original\u{2019}s place in your downloads; deleted, the download stays listed without its file.")

                Toggle("Keep tags", isOn: $model.conversion.tags)
                Toggle("Keep cover art", isOn: $model.conversion.artwork)
            }
            .disabled(!choice.enabled)
        }
        // a folder of their own cannot have the original replaced: the copy is not where the original was
        .onChange(of: model.conversion.destination) { _, destination in
            if destination == "folder", model.conversion.original == "replace" {
                model.conversion.original = "keep"
            }
        }
    }
}

/// One of the user's conversion rules: "When a file is [types], convert to [format]", with that format's ceilings, and
/// a way to remove it. A type another rule has cannot be ticked, and says which rule has it.
private struct RuleSection: View {
    @ObservedObject var model: SettingsModel
    let number: Int
    let id: UUID

    private typealias Conversion = DesktopSettings.Conversion

    private var rule: Conversion.Rule {
        model.conversion.rules.first { $0.id == id } ?? Conversion.Rule()
    }

    // looked up by id, not by place, so removing a rule above never points this one at another
    private var edited: Binding<Conversion.Rule> {
        Binding(
            get: { rule },
            set: { changed in
                guard let index = model.conversion.rules.firstIndex(where: { $0.id == id }) else { return }
                model.conversion.rules[index] = changed.fitted()
            })
    }

    private func ticked(_ type: String) -> Binding<Bool> {
        Binding(
            get: { rule.from.contains(type) },
            set: { on in model.conversion.setType(type, on: on, inRule: id) })
    }

    var body: some View {
        Section("Rule \(number)") {
            LabeledContent("When a file is") {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 150), alignment: .leading)], alignment: .leading, spacing: 6) {
                    ForEach(Conversion.sourceTypes, id: \.name) { type in
                        let holder = model.conversion.ruleNumber(holding: type.name, except: id)
                        Toggle(isOn: ticked(type.name)) {
                            Text(holder.map { "\(type.label), in rule \($0)" } ?? type.label)
                        }
                        .toggleStyle(.checkbox)
                        .disabled(holder != nil)
                    }
                }
            }

            Picker("Convert to", selection: edited.format) {
                ForEach(rule.offeredFormats, id: \.self) { format in
                    Text(format.uppercased()).tag(format)
                }
            }

            if !rule.isLossy {
                Picker("Bit depth, at most", selection: edited.bitDepth) {
                    Text("Keep the file\u{2019}s own").tag(Int?.none)
                    ForEach(Conversion.Rule.bitDepths(for: rule.format), id: \.self) { depth in
                        Text("\(depth)-bit").tag(Int?.some(depth))
                    }
                }
            }

            Picker("Sample rate, at most", selection: edited.sampleRate) {
                Text("Keep the file\u{2019}s own").tag(Int?.none)
                ForEach(Conversion.Rule.sampleRates(for: rule.format), id: \.self) { rate in
                    Text(Conversion.Rule.kilohertz(rate)).tag(Int?.some(rate))
                }
            }

            if rule.isLossy {
                Picker("Bitrate, at most", selection: edited.bitrate) {
                    ForEach(Conversion.bitrates, id: \.self) { bitrate in
                        Text("\(bitrate) kbps").tag(bitrate)
                    }
                }
            }

            if rule.hasLossySource {
                Explanation("With a lossy type ticked, a rule converts to MP3 or AAC.")
            }

            if rule.from.isEmpty {
                Explanation("Tick a file type for this rule to convert anything.")
            }

            HStack {
                Spacer()
                Button("Remove Rule", role: .destructive) { model.conversion.removeRule(id) }
            }
        }
    }
}

private struct NetworkSettings: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        SettingsPage(model: model) {
            Section("Connection") {
                Toggle("Open Soulseek\u{2019}s port on my router automatically", isOn: $model.openPort)

                Explanation(model.portStatus)

                Explanation("With the port open, you find more and more people can download from you. cratedig asks the router with UPnP, NAT-PMP or PCP, and closes the port again when it quits.")

                LabeledContent("Listening port") {
                    HStack(spacing: 6) {
                        TextField("", value: $model.listenPort, format: .number.grouping(.never))
                            .textFieldStyle(.roundedBorder)
                            .multilineTextAlignment(.trailing)
                            .frame(width: 80)
                        Button("Choose Another") { model.chooseRandomListenPort() }
                    }
                }

                if model.listenPort == Port.soulseek {
                    Explanation("\(Port.soulseek) is the port other Soulseek apps use. If one in your home has it already, often a server with the port forwarded to it, searches here bring back fewer results. Choose Another picks one nobody else is likely to have.")
                } else {
                    Explanation("The port other people connect to you on. cratedig chose it at random; change it only if your router has a port forwarded for it, or another app needs this one.")
                }
            }

            Section("Searching") {
                Toggle("Help other users search", isOn: $model.helpOthersSearch)
                OverrideNote(model: model, setting: "helpOthersSearch")
                Explanation("Passes other users\u{2019} searches on to people connected through you, as Soulseek asks of every app. It costs a laptop some battery and traffic; off, your own files are still searched by everyone.")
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

                OverrideNote(model: model, setting: "uploadSlots")

                Toggle("Limit downloads at once", isOn: $model.limitDownloadSlots)
                if model.limitDownloadSlots {
                    LabeledContent("Download at most") {
                        HStack(spacing: 6) {
                            Text("\(model.downloadSlots) at once")
                                .monospacedDigit()
                            Stepper("Download at most", value: $model.downloadSlots, in: 1...30)
                                .labelsHidden()
                        }
                    }
                }
                OverrideNote(model: model, setting: "downloadSlots")

                Toggle("Limit upload speed", isOn: $model.limitUploads)
                if model.limitUploads {
                    SpeedField(title: "Upload at most", kib: $model.uploadLimit)
                }

                OverrideNote(model: model, setting: "uploadSpeedLimit")

                Toggle("Limit download speed", isOn: $model.limitDownloads)
                if model.limitDownloads {
                    SpeedField(title: "Download at most", kib: $model.downloadLimit)
                }
                OverrideNote(model: model, setting: "downloadSpeedLimit")

                Explanation("Sharing generously keeps Soulseek working, and many people only let you download if you do. Limit uploads only if they slow your connection down.")
            }
        }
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

/// The window around Settings' tabs: the tabs along its toolbar, as a Mac's settings have them, its title the open tab's.
/// The window and its tabs are made once; each opening gives every page the settings as they are now. Tabs made afresh
/// each time would not do: toolbars with the same identifier are kept in step, so new tabs took the old ones' selection.
@MainActor
final class SettingsWindow {
    private var window: NSWindow?
    private var tabs: SettingsTabs?
    private var pages: [SettingsTab: NSHostingController<AnyView>] = [:]

    /// The tab last open, to open again: Settings reopens where it was left.
    private var lastTab: SettingsTab = .general

    func show(model: SettingsModel, tab: SettingsTab? = nil) {
        let window = self.window ?? makeWindow()

        for (page, host) in pages {
            host.rootView = AnyView(settingsPage(page, model: model))
        }

        let selected = tab ?? lastTab
        tabs?.selectedTabViewItemIndex = SettingsTab.allCases.firstIndex(of: selected) ?? 0
        window.title = selected.title

        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)

        if let path = Snapshot.path, let content = window.contentView {
            Snapshot.write(content, to: path.replacingOccurrences(of: ".png", with: "-settings.png"), after: 2)
        }
    }

    private func makeWindow() -> NSWindow {
        let tabs = SettingsTabs()
        tabs.tabStyle = .toolbar
        // the open tab's name as the window's title, as a Mac's settings have it
        tabs.onSelect = { [weak self] tab in
            self?.lastTab = tab
            self?.window?.title = tab.title
        }

        for page in SettingsTab.allCases {
            let host = NSHostingController(rootView: AnyView(EmptyView()))
            // one size for every tab, the window's: a tab's own size would make the window jump as tabs change
            host.sizingOptions = []
            // what the window's title shows while this tab is open
            host.title = page.title
            pages[page] = host

            let item = NSTabViewItem(viewController: host)
            item.label = page.title
            item.image = NSImage(systemSymbolName: page.symbol, accessibilityDescription: page.title)
            item.identifier = page.rawValue
            tabs.addTabViewItem(item)
        }

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 620, height: 560),
            styleMask: [.titled, .closable, .resizable],
            backing: .buffered,
            defer: false)
        window.isReleasedWhenClosed = false
        window.contentViewController = tabs
        window.setContentSize(NSSize(width: 620, height: 560))
        window.minSize = NSSize(width: 580, height: 480)
        window.toolbarStyle = .preference
        window.center()

        self.tabs = tabs
        self.window = window
        return window
    }

    func close() {
        window?.close()
    }

    /// For the debug bridge: the window's title, its tabs, and the open tab's page as PNG.
    var state: [String: Any] {
        guard let window, let tabs else { return [:] }
        return [
            "title": window.title,
            "tabs": tabs.tabViewItems.map(\.label),
            "size": [Double(window.frame.width), Double(window.frame.height)],
            "png": window.contentView.flatMap(Snapshot.png(of:))?.base64EncodedString() ?? "",
            // the frame around the content: the title bar and the toolbar's tabs
            "frame": window.contentView?.superview.flatMap(Snapshot.png(of:))?.base64EncodedString() ?? "",
        ]
    }
}

/// The tab controller, telling which tab is open as it changes.
private final class SettingsTabs: NSTabViewController {
    var onSelect: ((SettingsTab) -> Void)?

    /// Every tab as wide as the widest: the toolbar sizes an item for the longest label it may show, so each is given
    /// all of them. Sized to its own label, each was a different width, and the row looked uneven.
    override func toolbar(
        _ toolbar: NSToolbar,
        itemForItemIdentifier itemIdentifier: NSToolbarItem.Identifier,
        willBeInsertedIntoToolbar flag: Bool
    ) -> NSToolbarItem? {
        let item = super.toolbar(toolbar, itemForItemIdentifier: itemIdentifier, willBeInsertedIntoToolbar: flag)
        item?.possibleLabels = Set(SettingsTab.allCases.map(\.title))
        return item
    }

    override func tabView(_ tabView: NSTabView, didSelect tabViewItem: NSTabViewItem?) {
        super.tabView(tabView, didSelect: tabViewItem)
        if let name = tabViewItem?.identifier as? String, let tab = SettingsTab(rawValue: name) {
            onSelect?(tab)
        }
    }
}
