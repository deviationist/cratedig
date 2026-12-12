// <copyright file="SettingsWiring.cs" company="Robert S.">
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
using System.Linq;
using System.Text.Json.Nodes;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     The app's half of the setup and Settings: when each is shown, and what they ask of the app. As the Mac's
///     AppDelegate.swift, "Setup", "Settings", "Appearance" and "Log Out".
/// </summary>
internal sealed partial class AppShell
{
    /// <summary>
    ///     The first-run setup, while it is on screen: the server restarts under it (signing in is a restart), and the
    ///     window keeps showing the setup through that rather than the usual "Starting".
    /// </summary>
    private SetupView? setup;

    /// <summary>Whether the setup is still to be shown this launch: once, when the server first answers.</summary>
    private bool setupPending;

    private SettingsWindow? settingsWindow;
    private KnownFolders? knownFolders;

    /// <summary>Windows' folders, for the folder rules: read once.</summary>
    private KnownFolders Known => knownFolders ??= WindowsFolders.Known(KnownDownloads());

    // ---- setup ----

    private void ShowSetup()
    {
        if (server is null || quitting)
        {
            return;
        }

        // as saved: an account the setup signed in with a moment ago is in the file before it is anywhere else
        settings = DesktopSettings.Load(paths.SettingsFile) ?? settings;

        setup = new SetupView(server, paths, settings, Known, SetupFinished, LeaveSetup);
        window.SetBanner(null);
        window.ShowView(setup);
        window.ShowAndActivate();
        ShellLog.Write("setup shown");
    }

    /// <summary>Not Now, or Settings opened from the setup: the app as it is, without an account if none was signed in.</summary>
    private void LeaveSetup()
    {
        if (setup is null)
        {
            return;
        }

        setup = null;
        settings = DesktopSettings.Load(paths.SettingsFile) ?? settings;

        if (!window.IsVisible)
        {
            return;
        }

        if (server is { State: ServerState.Running })
        {
            OpenPage();
        }
        else
        {
            window.ShowStatus("Starting cratedig…");
        }
    }

    private void SetupFinished(DesktopSettings finished)
    {
        settings = finished;
        setup = null;
        window.ShowStatus("Starting cratedig…");

        // the shares are read when the server starts; once it answers, the page opens
        _ = server?.RestartAsync(finished);
    }

    // ---- Settings ----

    /// <summary>Settings, on <paramref name="tab"/>, or the tab it was last left on.</summary>
    private void ShowSettings(SettingsTab? tab)
    {
        if (server is null || quitting)
        {
            return;
        }

        // Settings is the way out of the setup as much as Not Now is: it can sign in and choose shares itself
        LeaveSetup();

        if (settingsWindow is null)
        {
            // as saved: a sign-in the setup finished a moment ago is in the file before it is anywhere else
            settings = DesktopSettings.Load(paths.SettingsFile) ?? settings;

            var host = new SettingsHost(
                paths,
                server,
                Known,
                Apply: _ => Restart("Applying your settings…"),
                AccountChanged: changed =>
                {
                    settings = changed;

                    // signed in with nothing shared: Settings gives way to the setup's sharing step (SetupView starts
                    // there for an account already signed in), as the setup itself would have gone on to it
                    // after Settings' own handler has finished with the window
                    if (!changed.SetupComplete)
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            settingsWindow?.Close();
                            ShowSetup();
                        });
                    }
                },
                AppearanceChanged: SetAppearance,
                KeepRunningChanged: SetKeepRunning,
                OpenAdvanced: OpenAdvanced,
                LogOut: ConfirmLogOut,
                CheckForUpdatesChanged: updater is null ? null : SetCheckForUpdates);

            var opened = new SettingsWindow(host, settings);
            opened.Closed += (_, _) =>
            {
                if (settingsWindow == opened)
                {
                    settingsWindow = null;
                }
            };
            settingsWindow = opened;
        }

        settingsWindow.ShowTab(tab);
    }

    /// <summary>
    ///     Settings, with the account's choice open (I have an account, or create one): from the banner shown when the
    ///     account signed in somewhere else.
    /// </summary>
    private void UseAnotherAccount()
    {
        ShowSettings(SettingsTab.Account);
        settingsWindow?.ChangeAccount();
    }

    /// <summary>The server's own settings page (the web UI's System), from Settings' Advanced.</summary>
    private void OpenAdvanced()
    {
        settingsWindow?.Close();
        window.OpenSection("/system");
        ShowMainWindow();
    }

    // ---- appearance ----

    private void SetAppearance(string appearance)
    {
        // as saved, so only this changes: Settings may hold edits not applied yet
        var saved = DesktopSettings.Load(paths.SettingsFile) ?? settings.Copy();
        saved.Appearance = appearance;
        try
        {
            saved.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShellLog.Write($"could not keep the appearance: {e.Message}");
        }

        settings.Appearance = appearance;
        SettingsTheme.Apply(appearance);
    }

    // ---- closing the window ----

    private void SetKeepRunning(bool keep)
    {
        // as saved, so only this changes: Settings may hold edits not applied yet
        var saved = DesktopSettings.Load(paths.SettingsFile) ?? settings.Copy();
        saved.KeepRunning = keep;
        try
        {
            saved.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShellLog.Write($"could not keep the choice to keep running: {e.Message}");
        }

        settings.KeepRunning = keep;
    }

    // ---- updates ----

    private void SetCheckForUpdates(bool check)
    {
        // as saved, so only this changes: Settings may hold edits not applied yet
        var saved = DesktopSettings.Load(paths.SettingsFile) ?? settings.Copy();
        saved.CheckForUpdates = check;
        try
        {
            saved.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShellLog.Write($"could not keep the choice to check for updates: {e.Message}");
        }

        settings.CheckForUpdates = check;
    }

    // ---- log out ----

    /// <summary>
    ///     The account is forgotten (<paramref name="signedOut"/> is saved): the server starts again without it, which
    ///     signs it out of Soulseek, and the setup's first screen is shown.
    /// </summary>
    private void LoggedOut(DesktopSettings signedOut)
    {
        settings = signedOut;
        settingsWindow?.Close();
        setup = null;
        ShowSetup();
        _ = server?.RestartAsync(signedOut);
    }

    // ---- the debug bridge ----

    /// <summary>
    ///     <c>GET /setup</c>: whether the setup is on screen, and its step. <c>POST /setup</c>: <c>notnow</c> leaves it,
    ///     as Not Now does; <c>show choose</c>, <c>signin</c>, <c>create</c> or <c>sharing</c> draws that screen (and
    ///     opens the setup where it is not on screen), so a test sees each without an account.
    /// </summary>
    private DebugResponse DebugSetup(string method, string body)
    {
        if (method == "POST")
        {
            var words = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (words.FirstOrDefault())
            {
                case "notnow":
                    LeaveSetup();
                    break;
                case "show" when words.Length > 1:
                    if (setup is null)
                    {
                        ShowSetup();
                    }

                    if (setup is null || !setup.Show(words[1]))
                    {
                        return DebugResponse.Error(400, "no such screen, or no server to set up with");
                    }

                    break;
                default:
                    return DebugResponse.Error(400, "notnow, or show choose|signin|create|sharing");
            }
        }

        return DebugResponse.Ok(new JsonObject { ["shown"] = setup is not null, ["step"] = setup?.StepName });
    }

    /// <summary>
    ///     <c>GET /settings</c>: whether Settings is open, its title, tabs and open tab. <c>POST /settings</c>, a tab's
    ///     name as the body: Settings opened on it (or where it was left, for no name); <c>close</c> closes it.
    /// </summary>
    private DebugResponse DebugSettings(string method, string body)
    {
        if (method == "POST")
        {
            if (body == "close")
            {
                settingsWindow?.Close();
            }
            else if (body.Length > 0 && SettingsTabs.Named(body) is null)
            {
                return DebugResponse.Error(400, "no such tab");
            }
            else
            {
                ShowSettings(SettingsTabs.Named(body));
            }
        }

        if (settingsWindow is not { } open)
        {
            return DebugResponse.Ok(new JsonObject { ["open"] = false });
        }

        return DebugResponse.Ok(new JsonObject
        {
            ["open"] = open.IsVisible,
            ["title"] = open.Title,
            ["tabs"] = new JsonArray([.. Enum.GetNames<SettingsTab>().Select(name => (JsonNode?)JsonValue.Create(name))]),
            ["tab"] = open.Tab.ToString(),
            ["changed"] = open.HasChanges,
            ["networkPanel"] = SettingsWindow.NetworkPanel is not null,
        });
    }
}
