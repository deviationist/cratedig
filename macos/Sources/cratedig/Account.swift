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

import SwiftUI

/// Signing in to Soulseek, or making an account, in the setup and in Settings alike.
///
/// The two are one act. Soulseek has no sign-up: it makes an account the first time a name it does not know signs in,
/// with the password given. So the app asks which the user means, and words what follows for that: a name taken is a
/// problem when making an account and a wrong password when signing in, and a misspelled name, which silently makes a
/// new account, is warned about before signing in. The server reads the account when it starts, so either is starting
/// it again with the account and watching what Soulseek says.
@MainActor
final class AccountSignIn: ObservableObject {
    enum Intent: Hashable {
        /// The user has an account already.
        case signIn
        /// The user is new to Soulseek.
        case create
    }

    @Published var intent: Intent = .signIn
    @Published var username: String
    @Published var password = ""
    @Published var confirmation = ""
    @Published private(set) var busy = false
    @Published private(set) var problem: String?

    /// The settings signing in starts from. On success the account is written into them and they are saved.
    private(set) var settings: DesktopSettings

    /// Called with the saved settings once Soulseek has accepted the account.
    var signedIn: ((DesktopSettings) -> Void)?

    private let server: ServerController
    private let paths: Paths

    init(server: ServerController, paths: Paths, settings: DesktopSettings) {
        self.server = server
        self.paths = paths
        self.settings = settings
        username = settings.soulseekUsername ?? ""
    }

    private var name: String { username.trimmingCharacters(in: .whitespaces) }

    /// Making an account asks for the password twice: it cannot be recovered, so a typo in it is an account lost.
    var passwordsDiffer: Bool {
        intent == .create && !confirmation.isEmpty && password != confirmation
    }

    var canSignIn: Bool {
        !busy && !name.isEmpty && !password.isEmpty && (intent == .signIn || password == confirmation)
    }

    /// The settings to start from, when they have changed since (Settings applied something meanwhile).
    func update(_ settings: DesktopSettings) {
        self.settings = settings
    }

    func signIn() async {
        busy = true
        problem = nil
        defer { busy = false }

        var candidate = settings
        candidate.soulseekUsername = name
        candidate.soulseekPassword = password

        server.restart(with: candidate)

        guard await server.waitUntilRunning() else {
            problem = "cratedig's server did not start. Quit cratedig and open it again."
            return
        }

        let outcome = await server.waitForSignIn()

        guard outcome == .signedIn else {
            problem = explain(outcome)

            // an account that worked before is not given up for one that did not
            if settings.hasAccount {
                server.restart(with: settings)
            }

            return
        }

        settings = candidate
        try? settings.save(to: paths.settingsFile)
        password = ""
        confirmation = ""
        signedIn?(settings)
    }

    private func explain(_ outcome: ServerController.SignIn) -> String {
        switch outcome {
        case .refused("INVALIDPASS"):
            // the name exists: taken, when making an account; when signing in, the password is wrong
            return intent == .create
                ? "Someone already has the name \u{201C}\(name)\u{201D}. Choose another."
                : "The account \u{201C}\(name)\u{201D} exists, but that is not its password. Check the password, and the spelling of the name."
        case .refused("INVALIDUSERNAME"):
            return "Soulseek does not allow that name. Use up to 30 letters, digits and simple punctuation, with no space at the start or the end."
        case .refused("EMPTYPASSWORD"):
            return "Soulseek needs a password."
        case .refused("INVALIDVERSION"):
            return "Soulseek no longer accepts this version of cratedig. A newer one is needed."
        case .refused("SVRFULL"), .refused("SVRPRIVATE"):
            return "Soulseek is not taking sign-ins at the moment. Try again in a while."
        case let .refused(reason):
            return "Soulseek did not accept that name and password" + (reason.map { " (\($0))." } ?? ".")
        case .signedInElsewhere:
            return "This account just signed in somewhere else. Quit Nicotine+ or SoulseekQt, then sign in again here."
        case .unreachable, .signedIn:
            return "cratedig could not reach Soulseek. Check that you are online, then try again."
        }
    }
}

/// The fields for the intent chosen, what is wrong, and why it matters.
struct AccountFields: View {
    @ObservedObject var account: AccountSignIn

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            TextField(account.intent == .create ? "Choose a username" : "Username", text: $account.username)
                .textContentType(.username)

            if account.intent == .create {
                Text("The name others see when you share and chat. Up to 30 characters.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }

            SecureField(account.intent == .create ? "Choose a password" : "Password", text: $account.password)
                .textContentType(account.intent == .create ? .newPassword : .password)
                .onSubmit { if account.canSignIn { Task { await account.signIn() } } }

            if account.intent == .create {
                SecureField("Type the password again", text: $account.confirmation)
                    .textContentType(.newPassword)
                    .onSubmit { if account.canSignIn { Task { await account.signIn() } } }

                if account.passwordsDiffer {
                    Text("The two passwords are not the same.")
                        .font(.callout)
                        .foregroundStyle(.red)
                }
            }
        }
        .textFieldStyle(.roundedBorder)
        .disabled(account.busy)

        if let problem = account.problem {
            Label(problem, systemImage: "exclamationmark.triangle.fill")
                .foregroundStyle(.red)
                .fixedSize(horizontal: false, vertical: true)
        }

        Group {
            if account.intent == .create {
                Label("Write the password down. Soulseek accounts have no email address, so a forgotten password cannot be reset.", systemImage: "pencil.and.list.clipboard")
            } else {
                Label("Check the spelling of your username. Soulseek takes a name it does not know as a new account, so a misspelled name signs you in to an empty new account rather than yours.", systemImage: "character.cursor.ibeam")
            }
        }
        .font(.callout)
        .foregroundStyle(.secondary)
        .fixedSize(horizontal: false, vertical: true)
    }
}

/// Sign In or Create Account, with what it is doing while it does it.
struct SignInButton: View {
    @ObservedObject var account: AccountSignIn

    var body: some View {
        if account.busy {
            ProgressView().controlSize(.small)
            Text(account.intent == .create ? "Creating your account…" : "Signing in…").foregroundStyle(.secondary)
        }

        Button(account.intent == .create ? "Create Account" : "Sign In") { Task { await account.signIn() } }
            .keyboardShortcut(.defaultAction)
            .disabled(!account.canSignIn)
    }
}
