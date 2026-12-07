// <copyright file="SetupAccount.cs" company="Robert S.">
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
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Signing in to Soulseek, or making an account, in the setup and in Settings alike. The server reads the account
///     when it starts, so either is starting it again with the account and watching what Soulseek says. As the Mac's
///     <c>AccountSignIn</c>; the words are in Core (<see cref="Account"/>).
/// </summary>
internal sealed class AccountSignIn
{
    private readonly ServerController server;
    private readonly Paths paths;
    private DesktopSettings settings;

    public AccountSignIn(ServerController server, Paths paths, DesktopSettings settings)
    {
        this.server = server;
        this.paths = paths;
        this.settings = settings;
        Username = settings.SoulseekUsername ?? string.Empty;
    }

    /// <summary>Busy or not, or a problem to say: the fields are drawn again.</summary>
    public event Action? Changed;

    /// <summary>Called with the saved settings once Soulseek has accepted the account.</summary>
    public Action<DesktopSettings>? SignedIn { get; set; }

    public AccountIntent Intent { get; set; } = AccountIntent.SignIn;

    public string Username { get; set; }

    public string Password { get; set; } = string.Empty;

    public string Confirmation { get; set; } = string.Empty;

    public bool Busy { get; private set; }

    public string? Problem { get; private set; }

    public bool PasswordsDiffer => Account.PasswordsDiffer(Intent, Password, Confirmation);

    public bool CanSignIn => Account.CanSignIn(Intent, Username, Password, Confirmation, Busy);

    private string Name => Username.Trim();

    /// <summary>The settings to start from, when they have changed since (Settings applied something meanwhile).</summary>
    public void Update(DesktopSettings current) => settings = current;

    public async Task SignInAsync()
    {
        if (!CanSignIn)
        {
            return;
        }

        Busy = true;
        Problem = null;
        Changed?.Invoke();

        try
        {
            // from the settings as saved: what the app kept in the file meanwhile (the appearance, a note shown) stays
            var before = DesktopSettings.Load(paths.SettingsFile) ?? settings;
            var candidate = before.Copy();
            candidate.SoulseekUsername = Name;
            candidate.SoulseekPassword = Password;

            // a restart on its way (a log out a moment ago, an earlier try given up) is let finish first
            await SettledAsync();
            await server.RestartAsync(candidate);

            if (!await SettledAsync())
            {
                Problem = "cratedig’s server did not start. Quit cratedig and open it again.";
                return;
            }

            var outcome = await WaitForSignInAsync(TimeSpan.FromSeconds(30));
            if (outcome is not SignInOutcome.SignedIn)
            {
                Problem = Account.Explain(outcome, Intent, Name);

                // back to what it had: an account that worked before is not given up for one that did not, and a
                // refused one is not left in the server for the window to complain about
                _ = server.RestartAsync(before);
                return;
            }

            settings = candidate;
            try
            {
                settings.Save(paths.SettingsFile);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShellLog.Write($"could not keep the account: {e.Message}");
            }

            Password = string.Empty;
            Confirmation = string.Empty;
            Busy = false;
            SignedIn?.Invoke(settings);
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    ///     Waits while the server is starting: true once it answers, false if it failed or never did. Stopped is on the
    ///     way to starting while a restart is under way (the old server gone, the new one not yet started), so it is
    ///     given a moment before it counts.
    /// </summary>
    private async Task<bool> SettledAsync()
    {
        var deadline = SteadyClock.App.Now.AddMinutes(3);
        DateTimeOffset? stopped = null;

        while (SteadyClock.App.Now < deadline)
        {
            switch (server.State)
            {
                case ServerState.Running:
                    return true;
                case ServerState.Failed:
                    return false;
                case ServerState.Stopped:
                    stopped ??= SteadyClock.App.Now;
                    if (SteadyClock.App.Now - stopped > TimeSpan.FromSeconds(2))
                    {
                        return false;
                    }

                    break;
                default:
                    stopped = null;
                    break;
            }

            await Task.Delay(100);
        }

        return false;
    }

    /// <summary>
    ///     Watches the server sign in to Soulseek with the account it was started with. Until
    ///     <paramref name="timeout"/>, a server that says nothing yet is asked again: only Soulseek not answering in
    ///     that time is unreachable.
    /// </summary>
    private async Task<SignInOutcome> WaitForSignInAsync(TimeSpan timeout)
    {
        var deadline = SteadyClock.App.Now + timeout;
        while (SteadyClock.App.Now < deadline)
        {
            if (SignInOutcome.From(await server.Api.StatusAsync()) is { } outcome)
            {
                return outcome;
            }

            await Task.Delay(250);
        }

        return new SignInOutcome.Unreachable();
    }
}

/// <summary>
///     The fields for the intent chosen, what is wrong, why it matters, and Sign In or Create Account with what it is
///     doing while it does it. As the Mac's <c>AccountFields</c>, <c>SignInButton</c> and <c>IntentPicker</c>.
/// </summary>
internal sealed class AccountPanel : StackPanel
{
    private readonly AccountSignIn account;
    private readonly bool choice;
    private readonly Func<FrameworkElement?>? leading;
    private Button? signIn;
    private FrameworkElement? differ;
    private TextBox? nameBox;
    private PasswordBox? passwordBox;

    /// <param name="account">The sign-in the fields edit.</param>
    /// <param name="choice">Whether "I have an account" and "Create an account" are offered above the fields (Settings).</param>
    /// <param name="leading">What stands at the left of the line Sign In is on: Back, or Cancel.</param>
    public AccountPanel(AccountSignIn account, bool choice, Func<FrameworkElement?>? leading = null)
    {
        this.account = account;
        this.choice = choice;
        this.leading = leading;

        Draw();

        // drawn again when it comes back on screen: a tab not open hears nothing of a sign-in that ended meanwhile
        var shown = false;
        Loaded += (_, _) =>
        {
            account.Changed -= Draw;
            account.Changed += Draw;
            if (shown)
            {
                Draw();
            }

            shown = true;

            // in setup, the step after "I have an account" or "I'm new to Soulseek": the first empty field takes the
            // keyboard, so typing starts at once (Settings' Account tab leaves the focus where it is)
            if (!choice)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusFirstEmpty);
            }
        };
        Unloaded += (_, _) => account.Changed -= Draw;
    }

    private bool Creating => account.Intent == AccountIntent.Create;

    /// <summary>The username, or the password when the username is already there, takes the keyboard.</summary>
    private void FocusFirstEmpty()
    {
        Control? target = string.IsNullOrEmpty(nameBox?.Text) || passwordBox is null || !string.IsNullOrEmpty(passwordBox.Password)
            ? nameBox
            : passwordBox;
        if (target is { IsEnabled: true })
        {
            target.Focus();
            Keyboard.Focus(target);
        }
    }

    private void Draw()
    {
        Children.Clear();

        if (choice)
        {
            Children.Add(Spaced(0, Ui.Radios(
                "cratedig-account-intent",
                [("I have an account", AccountIntent.SignIn), ("Create an account", AccountIntent.Create)],
                account.Intent,
                intent =>
                {
                    account.Intent = intent;
                    Draw();
                },
                enabled: !account.Busy)));
        }

        var name = new TextBox { Text = account.Username, IsEnabled = !account.Busy, MaxLength = 64 };
        nameBox = name;
        name.TextChanged += (_, _) =>
        {
            account.Username = name.Text;
            Refresh();
        };
        Children.Add(Spaced(choice ? 12 : 0, Labelled(Creating ? "Choose a username" : "Username", name)));

        if (Creating)
        {
            Children.Add(Spaced(6, Ui.Explanation("The name others see when you share and chat. Up to 30 characters.")));
        }

        var password = new PasswordBox { Password = account.Password, IsEnabled = !account.Busy };
        passwordBox = password;
        password.PasswordChanged += (_, _) =>
        {
            account.Password = password.Password;
            Refresh();
        };
        Children.Add(Spaced(10, Labelled(Creating ? "Choose a password" : "Password", password)));

        differ = null;
        if (Creating)
        {
            var again = new PasswordBox { Password = account.Confirmation, IsEnabled = !account.Busy };
            again.PasswordChanged += (_, _) =>
            {
                account.Confirmation = again.Password;
                Refresh();
            };
            Children.Add(Spaced(10, Labelled("Type the password again", again)));

            differ = Spaced(6, Ui.Marked(Ui.Warning, "The two passwords are not the same.", Ui.Red));
            Children.Add(differ);
        }

        if (account.Problem is { } problem)
        {
            Children.Add(Spaced(12, Ui.Marked(Ui.Warning, problem, Ui.Red)));
        }

        Children.Add(Spaced(12, Ui.Explanation(Creating
            ? "Write the password down. Soulseek accounts have no email address, so a forgotten password cannot be reset."
            : "Check the spelling of your username. Soulseek takes a name it does not know as a new account, so a misspelled name signs you in to an empty new account rather than yours.")));

        signIn = Ui.Button(Creating ? "Create Account" : "Sign In", () => _ = account.SignInAsync(), isDefault: true);

        FrameworkElement right = signIn;
        if (account.Busy)
        {
            var bar = new ProgressBar { IsIndeterminate = true, Width = 60, Height = 4, VerticalAlignment = VerticalAlignment.Center };
            right = Ui.Across(10, bar, Ui.Secondary(Creating ? "Creating your account…" : "Signing in…"), signIn);
        }

        Children.Add(Spaced(16, Ui.Ends(leading?.Invoke(), right)));
        Refresh();
    }

    /// <summary>What depends on what is typed, without drawing the fields again (which would take the caret).</summary>
    private void Refresh()
    {
        if (signIn is not null)
        {
            signIn.IsEnabled = account.CanSignIn;
        }

        if (differ is not null)
        {
            differ.Visibility = account.PasswordsDiffer ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static FrameworkElement Labelled(string label, Control field)
    {
        System.Windows.Automation.AutomationProperties.SetName(field, label);
        var words = Ui.Text(label, 13);
        words.Margin = new Thickness(0, 0, 0, 4);
        return Ui.Down(0, words, field);
    }

    private static FrameworkElement Spaced(double above, FrameworkElement element)
        => new Border { Child = element, Margin = new Thickness(0, above, 0, 0) };
}
