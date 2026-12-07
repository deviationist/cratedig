// <copyright file="Account.cs" company="Robert S.">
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
// </copyright>

using System;

namespace Cratedig.Desktop;

/// <summary>What the user means to do with a name and a password.</summary>
public enum AccountIntent
{
    /// <summary>The user has an account already.</summary>
    SignIn,

    /// <summary>The user is new to Soulseek.</summary>
    Create,
}

/// <summary>How the server's sign-in to Soulseek went, with the account it was started with.</summary>
public abstract record SignInOutcome
{
    public sealed record SignedIn : SignInOutcome;

    /// <summary>
    ///     Soulseek refused the account, with its reason: <c>INVALIDPASS</c> (the name exists and the password is
    ///     wrong), <c>INVALIDUSERNAME</c> (the name is not allowed), and a few more; see the server's
    ///     <c>LoginRefusal</c>.
    /// </summary>
    public sealed record Refused(string? Reason) : SignInOutcome;

    /// <summary>The same account signed in from another client.</summary>
    public sealed record SignedInElsewhere : SignInOutcome;

    /// <summary>No answer from the Soulseek server.</summary>
    public sealed record Unreachable : SignInOutcome;

    /// <summary>What <paramref name="status"/> says of the sign-in, or null while it says nothing yet.</summary>
    public static SignInOutcome? From(ServerStatus? status)
    {
        if (status is null)
        {
            return null;
        }

        if (status.LoggedIn)
        {
            return new SignedIn();
        }

        return status.Refusal switch
        {
            "login" => new Refused(status.RefusalReason),
            "kicked" => new SignedInElsewhere(),
            _ => null,
        };
    }
}

/// <summary>
///     Signing in to Soulseek, or making an account, in the setup and in Settings alike. As the Mac's Account.swift.
/// </summary>
/// <remarks>
///     The two are one act. Soulseek has no sign-up: it makes an account the first time a name it does not know signs
///     in, with the password given. So the app asks which the user means, and words what follows for that: a name
///     taken is a problem when making an account and a wrong password when signing in, and a misspelled name, which
///     silently makes a new account, is warned about before signing in.
/// </remarks>
public static class Account
{
    /// <summary>Making an account asks for the password twice: it cannot be recovered, so a typo in it is an account lost.</summary>
    public static bool PasswordsDiffer(AccountIntent intent, string password, string confirmation)
        => intent == AccountIntent.Create && confirmation.Length > 0 && password != confirmation;

    public static bool CanSignIn(AccountIntent intent, string username, string password, string confirmation, bool busy)
        => !busy && username.Trim().Length > 0 && password.Length > 0 && (intent == AccountIntent.SignIn || password == confirmation);

    /// <summary>Why the sign-in did not work, in words for what the user meant to do.</summary>
    public static string Explain(SignInOutcome outcome, AccountIntent intent, string name)
    {
        switch (outcome)
        {
            case SignInOutcome.Refused { Reason: "INVALIDPASS" }:
                // the name exists: taken, when making an account; when signing in, the password is wrong
                return intent == AccountIntent.Create
                    ? $"Someone already has the name “{name}”. Choose another."
                    : $"The account “{name}” exists, but that is not its password. Check the password, and the spelling of the name.";
            case SignInOutcome.Refused { Reason: "INVALIDUSERNAME" }:
                return "Soulseek does not allow that name. Use up to 30 letters, digits and simple punctuation, with no space at the start or the end.";
            case SignInOutcome.Refused { Reason: "EMPTYPASSWORD" }:
                return "Soulseek needs a password.";
            case SignInOutcome.Refused { Reason: "INVALIDVERSION" }:
                return "Soulseek no longer accepts this version of cratedig. A newer one is needed.";
            case SignInOutcome.Refused { Reason: "SVRFULL" or "SVRPRIVATE" }:
                return "Soulseek is not taking sign-ins at the moment. Try again in a while.";
            case SignInOutcome.Refused refused:
                return "Soulseek did not accept that name and password" + (refused.Reason is null ? "." : $" ({refused.Reason}).");
            case SignInOutcome.SignedInElsewhere:
                return "This account just signed in somewhere else. Quit Nicotine+ or SoulseekQt, then sign in again here.";
            default:
                return "cratedig could not reach Soulseek. Check that you are online, then try again.";
        }
    }
}

/// <summary>Settings' tabs, in the order the tab row shows them. As the Mac's <c>SettingsTab</c>.</summary>
public enum SettingsTab
{
    General,
    Account,
    Sharing,
    Downloads,
    Conversion,
    Network,
}

public static class SettingsTabs
{
    /// <summary>The tab named <paramref name="name"/> (case ignored), or null for no such tab.</summary>
    public static SettingsTab? Named(string? name)
        => Enum.TryParse<SettingsTab>(name?.Trim(), ignoreCase: true, out var tab) && Enum.IsDefined(tab) ? tab : null;
}

/// <summary>How Settings words its choices.</summary>
public static class SettingsWords
{
    /// <summary>How long a list keeps its entries: until removed, or a number of days.</summary>
    public static string Keep(int? days) => days switch
    {
        null => "Until I remove them",
        1 => "1 day",
        7 => "1 week",
        30 => "1 month",
        _ => FormattableString.Invariant($"{days} days"),
    };

    /// <summary>A speed limit in KiB/s, in the units people know: "8.2 Mbit/s".</summary>
    public static string Megabits(int kib)
        => (kib * 8 * 1.024 / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mbit/s";

    /// <summary>Under a setting <c>slskd.yml</c> overrides: what the server has instead, and that it wins.</summary>
    public static string Override(string value)
        => $"slskd.yml sets this to {value}, and that wins over the setting here. Change it there, in Advanced, or remove it from the file.";
}
