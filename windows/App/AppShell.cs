// <copyright file="AppShell.cs" company="Robert S.">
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
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     The app: starts the server, shows its UI, and stops the server when it quits. Closing the window leaves it
///     running in the notification area, so downloads and the user's shares carry on; Quit, from the icon's menu,
///     stops everything. As the Mac's AppDelegate.swift.
/// </summary>
internal sealed partial class AppShell
{
    private readonly Application app;
    private readonly PageLoginGuard loginGuard = new();
    private Paths paths = null!;
    private MainWindow window = null!;
    private Tray tray = null!;
    private ServerController? server;
    private DesktopSettings settings = null!;
    private DebugBridge? bridge;
    private Connectivity? connectivity;
    private Updater? updater;
    private Action? afterQuit;
    private DispatcherTimer? watch;
    private IReadOnlyList<PageSection> sections = [];
    private bool quitting;
    private bool explaining;

    public AppShell(Application app)
    {
        this.app = app;
    }

    private Dispatcher Dispatcher => app.Dispatcher;

    public void Start(SingleInstance instance)
    {
        // before any window: Windows ties a window and a toast to the app by this
        Toasts.Identify();

        var appFolder = AppContext.BaseDirectory;
        paths = Paths.Resolve(
            Environment.GetEnvironmentVariable,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            KnownDownloads(),
            appFolder);
        Directory.CreateDirectory(paths.Home);
        ShellLog.Start(paths.ShellLog);
        ShellLog.Write($"cratedig starting from {appFolder}");

        window = new MainWindow(paths);
        window.PageAsked += PageAsked;
        window.ShortcutPressed += ShortcutPressed;
        window.BannerClicked += BannerClicked;
        window.PageLost += () => OpenPage();
        window.Closing += WindowClosing;
        window.ShowAndActivate();

        tray = new Tray(open: ShowMainWindow, quit: Quit, settings: () => ShowSettings(null));
        StartIntegration();
        StartUpdates();
        instance.Listen(() => Dispatcher.InvokeAsync(ShowMainWindow));

        // for automated testing only: see DebugBridge
        if (int.TryParse(Environment.GetEnvironmentVariable("CRATEDIG_DEBUG_PORT"), NumberStyles.None, CultureInfo.InvariantCulture, out var debugPort)
            && debugPort is > 0 and < 65535)
        {
            var devTools = int.TryParse(Environment.GetEnvironmentVariable("CRATEDIG_DEVTOOLS_PORT"), NumberStyles.None, CultureInfo.InvariantCulture, out var given)
                ? given
                : debugPort + 1;
            window.DevToolsPort = devTools;
            bridge = DebugBridge.Start(debugPort, paths.DebugTokenFile, DebugRequestAsync, ShellLog.Write);
            ShellLog.Write($"WebView2's DevTools Protocol on 127.0.0.1:{devTools}");
        }

        // before the settings: a server left running still holds the port, and the settings would move the UI off it
        ServerController.StopLeftoverServer(paths);

        try
        {
            settings = DesktopSettings.LoadOrCreate(paths.SettingsFile, Ports.IsFree);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShellLog.Write($"settings: {e.Message}");
            window.ShowStatus($"cratedig could not read or keep its settings, {paths.SettingsFile}: {e.Message}", busy: false);
            tray.Status = "Settings could not be read";
            return;
        }

        SettingsTheme.Apply(settings.AppearanceChosen);
        setupPending = !settings.SetupComplete;

        try
        {
            server = new ServerController(paths, settings, Dispatcher);
        }
        catch (Win32Exception e)
        {
            window.ShowStatus($"cratedig could not start its server: {e.Message}", busy: false);
            return;
        }

        server.StateChanged += ServerChanged;
        server.Start();
        StartWatching();

        connectivity = new Connectivity(Dispatcher, paths, tray, MoveListenPort);
        tray.NetworkClicked = connectivity.ShowWindow;

        // Settings' Network tab shows the router port and the firewall, with the fix, from the same service
        var network = connectivity;
        SettingsWindow.NetworkPanel = () => network.Panel();
        connectivity.Apply(settings);
    }

    private static string KnownDownloads()
    {
        try
        {
            return Native.KnownFolder(Native.Downloads);
        }
        catch (Win32Exception)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    private IntPtr Owner => window.IsVisible ? new WindowInteropHelper(window).Handle : IntPtr.Zero;

    // ---- the server ----

    private void ServerChanged(ServerState state)
    {
        switch (state)
        {
            case ServerState.Starting:
                // the setup stays on screen while the server restarts under it
                if (setup is null && window.IsVisible)
                {
                    window.ShowStatus("Starting cratedig…");
                }

                tray.Status = "Starting…";
                break;
            case ServerState.Running:
                if (setupPending)
                {
                    // the first run: the setup, once, when the server first answers
                    setupPending = false;
                    ShowSetup();
                }
                else if (setup is null && window.IsVisible)
                {
                    OpenPage();
                }

                break;
            case ServerState.Failed:
                setup = null;
                window.ShowStatus(server!.Failure ?? "cratedig's server stopped.", busy: false);
                window.ShowAndActivate();
                tray.Status = "Stopped";

                // not from inside the state change: a dialog there would hold up what follows it
                _ = Dispatcher.InvokeAsync(Explain, DispatcherPriority.Background);
                break;
        }
    }

    private async void OpenPage()
    {
        if (server is not { State: ServerState.Running } running || quitting)
        {
            return;
        }

        try
        {
            var token = await running.Api.LoginAsync();
            await window.ShowPageAsync(running.Api.Server, token);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            window.ShowStatus($"cratedig could not log its window in: {e.Message}", busy: false);
        }
    }

    /// <summary>
    ///     The server refused the page's login (it expired, or the computer's clock moved) and the page asks for a new
    ///     one: the app logs in again and hands the page the token, and the page carries on with no login form and
    ///     without loading again. A page that keeps asking is shown afresh (<see cref="PageLoginGuard"/>); a login the
    ///     server refuses is said in the window, in place of the page.
    /// </summary>
    private async void LogPageInAgain()
    {
        if (server is not { State: ServerState.Running } running || quitting)
        {
            // the server is starting or has stopped: the window says so itself, in place of the page
            ShellLog.Write("the page asked for a new login while the server is not running");
            window.NotLoggedInAgain();
            return;
        }

        if (loginGuard.Asked(SteadyClock.App.Now) == PageLoginVerdict.ShowAfresh)
        {
            ShellLog.Write("the page asked for a new login three times within a minute: showing the page afresh");
            OpenPage();
            return;
        }

        try
        {
            var token = await running.Api.LoginAsync();
            await window.LoggedInAgainAsync(token);
            ShellLog.Write("the page asked for a new login: logged in again");
        }
        catch (System.Net.Http.HttpRequestException e) when (e.StatusCode is not null)
        {
            ShellLog.Write($"the page asked for a new login: {e.Message}");
            window.ShowStatus($"cratedig could not log its window in: {e.Message}", busy: false);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // the server does not answer: if it has stopped, the window says so as soon as that is noticed
            ShellLog.Write($"the page asked for a new login, and the server did not answer: {e.Message}");
            window.NotLoggedInAgain();
        }
    }

    /// <summary>Says what went wrong, with the server's last words, and where to look.</summary>
    private void Explain()
    {
        if (explaining || quitting || server is null)
        {
            return;
        }

        explaining = true;
        try
        {
            var text = server.FolderRefused
                ? "Windows did not allow cratedig to use a folder it needs. If Controlled folder access is on, allow cratedig under Windows Security, Virus & threat protection, Ransomware protection, Allow an app through Controlled folder access."
                : server.LastOutput(8) is { Length: > 0 } tail ? tail : "The server said nothing.";

            var answer = Dialogs.Ask(Owner, server.Failure ?? "cratedig's server stopped.", text, "Show Logs", "Quit");
            if (answer == 0)
            {
                Directory.CreateDirectory(paths.Logs);
                Explorer.Show(new FolderTarget.Open(paths.Logs));
            }
            else if (answer == 1)
            {
                Quit();
            }
        }
        finally
        {
            explaining = false;
        }
    }

    // ---- status ----

    /// <summary>Every five seconds while the server runs: one request to the server on this computer.</summary>
    private void StartWatching()
    {
        watch = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background, async (_, _) => await CheckStatusAsync(), Dispatcher);
        watch.Start();
    }

    private async Task CheckStatusAsync()
    {
        // not while the setup is on screen: it watches the sign-in itself
        if (server is not { State: ServerState.Running } running || setup is not null)
        {
            keepAwake.Hold(false);
            return;
        }

        var status = await running.Api.StatusAsync();
        if (quitting)
        {
            return;
        }

        await WatchTransfersAsync(running, status);
        if (status is null || quitting || setup is not null)
        {
            return;
        }

        var view = StatusView.Describe(running.Settings.HasAccount, running.Settings.SoulseekUsername, status);
        tray.Status = view.StatusLine;
        window.SetBanner(view.Banner);
        NoteStatus(running, status);
    }

    private async void BannerClicked(BannerAction action)
    {
        switch (action)
        {
            case BannerAction.OpenAccountSettings:
                ShowSettings(SettingsTab.Account);
                break;
            case BannerAction.UseAnotherAccount:
                UseAnotherAccount();
                break;
            case BannerAction.SignInAgain when server is not null:
                await server.Api.ReconnectAsync();
                break;
        }
    }

    // ---- what the page asks for ----

    private void PageAsked(PageRequest request, IReadOnlyList<string> files)
    {
        switch (request)
        {
            case PageRequest.Sections given:
                sections = given.Items;
                break;
            case PageRequest.ShowInFolder show:
                if (FolderTarget.For(show.Path, server?.Downloads, path => File.Exists(path) || Directory.Exists(path), Directory.Exists) is { } target)
                {
                    Explorer.Show(target, server?.Downloads);
                }

                break;
            case PageRequest.OpenSettings:
                ShowSettings(null);
                break;
            case PageRequest.LogOut:
                ConfirmLogOut();
                break;
            case PageRequest.RestartServer:
                Restart("Restarting cratedig…");
                break;
            case PageRequest.Login:
                LogPageInAgain();
                break;
            case PageRequest.DropFiles when !IsOwnDrag(files):
                Convert(DroppedFiles.Taken(files, path => File.Exists(path) || Directory.Exists(path)));
                break;
            default:
                IntegrationAsked(request);
                break;
        }
    }

    /// <summary>Starts the server again, with the settings as saved.</summary>
    private async void Restart(string message)
    {
        if (server is null)
        {
            return;
        }

        settings = DesktopSettings.Load(paths.SettingsFile) ?? settings;
        window.ShowStatus(message);
        await server.RestartAsync(settings);
        connectivity?.Apply(settings);
    }

    /// <summary>
    ///     The router will not give the port Soulseek listens on: listen on <paramref name="wanted"/>, the one it gave,
    ///     or on any other of the range when null (another computer holds the port). The port now listened on, or null
    ///     where it stays. As the Mac's <c>portChanged</c>.
    /// </summary>
    private int? MoveListenPort(int? wanted)
    {
        if (server is null || quitting)
        {
            return null;
        }

        var moved = (DesktopSettings.Load(paths.SettingsFile) ?? settings).Copy();
        var before = moved.ListenPort;
        if (wanted is int given)
        {
            if (!Ports.IsFree(given, true))
            {
                return null;
            }

            moved.ListenPort = given;
        }
        else
        {
            for (var tries = 0; tries < 5 && moved.ListenPort == before; tries++)
            {
                moved.ListenPort = null;
                moved.ChooseListenPort(Ports.IsFree);
            }
        }

        if (moved.ListenPort is not int port || port == before)
        {
            return null;
        }

        try
        {
            moved.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShellLog.Write($"could not keep Soulseek's new port: {e.Message}");
            return null;
        }

        // not from inside the router's answer: the server starts again once that is done with
        _ = Dispatcher.InvokeAsync(() => Restart("Moving Soulseek’s port for your router…"), DispatcherPriority.Background);
        return port;
    }

    private void ConfirmLogOut()
    {
        var answer = Dialogs.Ask(
            Owner,
            "Log out of Soulseek?",
            "cratedig forgets the account on this computer and goes back to its first screen, where you can sign in again or create an account. Your downloads and shared folders stay as they are.",
            "Log Out",
            "Cancel");

        if (answer != 0 || server is null)
        {
            return;
        }

        var signedOut = (DesktopSettings.Load(paths.SettingsFile) ?? settings).Copy();
        signedOut.SoulseekUsername = null;
        signedOut.SoulseekPassword = null;
        signedOut.SetupComplete = false;

        try
        {
            signedOut.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Tell(Owner, "cratedig could not forget the account", e.Message);
            return;
        }

        LoggedOut(signedOut);
    }

    /// <summary>
    ///     Files dropped on the page: registered with the server, then handed to the page, which opens the Convert
    ///     dialog with them (docs/audio-conversion.md, "Files that are not downloads").
    /// </summary>
    private async void Convert(IReadOnlyList<string> files)
    {
        if (files.Count == 0 || server is not { State: ServerState.Running } running)
        {
            return;
        }

        var registered = running.Settings.ConversionEnabled ? await running.Api.RegisterFilesToConvertAsync(files) : null;
        if (registered is null)
        {
            Dialogs.Tell(Owner, "These files can't be converted now", "Converting files needs conversion turned on.");
            return;
        }

        window.ConvertFiles(registered);
    }

    // ---- shortcuts ----

    private void ShortcutPressed(Shortcut shortcut)
    {
        switch (shortcut.Action)
        {
            case ShortcutAction.Section when shortcut.Section < sections.Count:
                window.OpenSection(sections[shortcut.Section].Path);
                break;
            case ShortcutAction.Find:
                window.Find();
                break;
            case ShortcutAction.Settings:
                ShowSettings(null);
                break;
            case ShortcutAction.Reload:
                window.Reload();
                break;
            case ShortcutAction.Back:
                window.GoBack();
                break;
        }
    }

    // ---- the window ----

    private void ShowMainWindow()
    {
        if (quitting)
        {
            return;
        }

        var reopening = !window.IsVisible;
        window.ShowAndActivate();
        if (setup is not null)
        {
            // closing the window let go of the setup's screen with the rest
            window.ShowView(setup);
        }
        else if (reopening && server is { State: ServerState.Running })
        {
            OpenPage();
        }
    }

    /// <summary>
    ///     Closing the window ends the page, not the app; the first time, the notification area says so. With
    ///     "Keep running in the notification area" turned off in Settings, it quits instead, as Quit does.
    /// </summary>
    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (quitting)
        {
            return;
        }

        e.Cancel = true;
        if (settings is { KeepRunning: false })
        {
            Quit();
            return;
        }

        window.HideAndRelease();
        ShellLog.Write("window closed; the page is released");

        if (settings is { TrayNoticeShown: false })
        {
            SayStillRunning();
            settings.TrayNoticeShown = true;
            var saved = DesktopSettings.Load(paths.SettingsFile);
            if (saved is not null)
            {
                saved.TrayNoticeShown = true;
                try
                {
                    saved.Save(paths.SettingsFile);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    ShellLog.Write($"could not keep the note shown: {error.Message}");
                }
            }
        }
    }

    // ---- updates ----

    /// <summary>The updater, where this copy was installed by Setup.exe: Check for Updates… and the daily look.</summary>
    private void StartUpdates()
    {
        updater = Updater.Create(Dispatcher, paths.SettingsFile, () => Owner, QuitThen, change =>
        {
            if (settings is not null)
            {
                change(settings);
            }
        });

        if (updater is { } found)
        {
            tray.CheckForUpdatesClicked = () => _ = found.LookAsync(asked: true);
            found.Start();
        }
    }

    /// <summary>Quits as Quit does, and runs <paramref name="then"/> once the server has stopped: an update's install.</summary>
    private void QuitThen(Action then)
    {
        afterQuit = then;
        Quit();
    }

    // ---- quitting ----

    /// <summary>Stops the server (its own Shut Down, ten seconds, then its job), then the app.</summary>
    public async void Quit()
    {
        if (quitting)
        {
            return;
        }

        quitting = true;
        ShellLog.Write("quitting");
        watch?.Stop();
        StopIntegration();

        if (window.IsVisible)
        {
            window.ShowStatus("Stopping cratedig…");
        }

        try
        {
            // the router is asked to close the port while the server stops; it has two seconds
            var closed = connectivity?.StopAsync() ?? Task.CompletedTask;
            if (server is not null)
            {
                await server.StopAsync(TimeSpan.FromSeconds(10));
            }

            await closed;
        }
        catch (Exception e)
        {
            // whatever went wrong, the app still quits: closing the job below ends the server with it
            ShellLog.Write($"stopping the server: {e}");
        }
        finally
        {
            server?.Dispose();
            connectivity?.Dispose();
            updater?.Dispose();
            bridge?.Dispose();
            tray.Dispose();
            window.Close();

            // an update: Velopack's Update.exe waits for this process to exit, then installs it and starts the app
            if (afterQuit is { } then)
            {
                try
                {
                    then();
                }
                catch (Exception e)
                {
                    ShellLog.Write($"the update could not be started: {e}");
                }
            }

            ShellLog.Write("quit");
            app.Shutdown();
        }
    }

    // ---- the debug bridge ----

    /// <summary>
    ///     What the debug bridge offers, on the UI thread. The Mac's endpoints, where this version has what they read:
    /// </summary>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item><c>POST /eval</c>, script as the body: run in the page as an async function's body.</item>
    ///         <item><c>POST /snapshot</c>, a CSS selector as the body: that element as PNG, in base64.</item>
    ///         <item><c>POST /media</c>: passed to the page's <c>cratedigMedia</c> where it listens (it does only where the shell takes Now Playing, which this one does not).</item>
    ///         <item><c>GET /nowplaying</c>: the shell has no Now Playing; the page keeps its own Media Session.</item>
    ///         <item><c>GET /window</c>, <c>POST /window</c> (<c>close</c> or <c>open</c>): the window, its page, WebView2's browser process.</item>
    ///         <item><c>GET</c> and <c>POST /setup</c>, <c>GET</c> and <c>POST /settings</c>: the setup and Settings (SettingsWiring.cs).</item>
    ///         <item><c>POST /notify</c>, <c>downloads</c>, <c>message</c>, <c>signedout</c> or <c>running</c>: a notification of that kind sent as if it had happened, and what Windows says about the app's notifications.</item>
    ///         <item>Windows only: <c>GET /server</c>, the server's state, process and job; <c>GET /desktop</c>, the app's identity, notifications, keeping awake and unread count; <c>POST /quit</c>, Quit as the icon's menu does.</item>
    ///         <item>Windows only: <c>GET /connectivity</c>, the router port's status and Windows Firewall's state, as the menu and Settings say them.</item>
    ///         <item>Windows only, an installed copy: <c>GET /update</c>, where updates come from and what was found; <c>POST /update</c>, <c>check</c> or <c>install</c> (Updater.cs).</item>
    ///     </list>
    /// </remarks>
    private async Task<DebugResponse> DebugRequestAsync(DebugRequest request)
        => await await Dispatcher.InvokeAsync(() => AnswerDebugAsync(request));

    private async Task<DebugResponse> AnswerDebugAsync(DebugRequest request)
    {
        var body = request.Text.Trim();

        switch (request.Method, request.Path)
        {
            case ("POST", "/eval"):
                return DebugResponse.Ok(await window.EvaluateAsync(request.Text));
            case ("POST", "/snapshot"):
                return await window.SnapshotAsync(body) is { } png
                    ? DebugResponse.Ok(new JsonObject { ["png"] = png })
                    : DebugResponse.Ok(new JsonObject { ["error"] = "nothing on the page matches, or it has no size" });
            case ("POST", "/media"):
                var words = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var action = words.FirstOrDefault() ?? string.Empty;
                var value = words.Length > 1 && double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    ? $", {number.ToString(CultureInfo.InvariantCulture)}"
                    : string.Empty;
                var heard = await window.EvaluateAsync(
                    $"if (!window.cratedigMedia) return 'not offered'; window.cratedigMedia({ShellScript.Quote(action)}{value}); return 'success';");
                return DebugResponse.Ok(new JsonObject { ["status"] = heard["result"]?.DeepClone() ?? "no page" });
            case ("GET", "/nowplaying"):
                return DebugResponse.Ok(new JsonObject { ["offered"] = false });
            case ("GET", "/window"):
                return DebugResponse.Ok(DescribeWindow());
            case ("POST", "/window"):
                if (body.StartsWith("close", StringComparison.Ordinal))
                {
                    window.Close();
                }
                else
                {
                    ShowMainWindow();
                }

                return DebugResponse.Ok(DescribeWindow());
            case ("GET", "/server"):
                return DebugResponse.Ok(DescribeServer());
            case ("GET", "/connectivity"):
                return DebugResponse.Ok(connectivity?.Describe() ?? new JsonObject());
            case ("POST", "/quit"):
                _ = Dispatcher.InvokeAsync(Quit, DispatcherPriority.Background);
                return DebugResponse.Ok(new JsonObject { ["quitting"] = true, ["server"] = DescribeServer() });
            case ("GET", "/update"):
                return updater is null
                    ? DebugResponse.Error(404, "no updater: this copy was not installed by Setup.exe")
                    : DebugResponse.Ok(updater.Describe());
            case ("POST", "/update"):
                return updater is null
                    ? DebugResponse.Error(404, "no updater: this copy was not installed by Setup.exe")
                    : body is "check" or "install"
                        ? DebugResponse.Ok(await updater.DebugAsync(body))
                        : DebugResponse.Error(400, "check or install");
            case ("POST", "/notify"):
                return DebugResponse.Ok(DebugNotify(body));
            case ("GET", "/desktop"):
                return DebugResponse.Ok(DescribeDesktop());
            case ("GET", "/setup"):
            case ("POST", "/setup"):
                return DebugSetup(request.Method, body);
            case ("GET", "/settings"):
            case ("POST", "/settings"):
                return DebugSettings(request.Method, body);
            default:
                return DebugResponse.Error(404, $"unknown: {request.Method} {request.Path}");
        }
    }

    private JsonObject DescribeWindow() => new()
    {
        ["open"] = window.IsVisible,
        ["minimized"] = window.WindowState == System.Windows.WindowState.Minimized,
        ["page"] = window.HasPage,
        ["webProcess"] = window.BrowserProcessId is uint id ? id : null,
        ["banner"] = window.BannerMessage,
        ["setup"] = setup?.StepName,
        ["devToolsPort"] = window.DevToolsPort,
        ["status"] = tray.Status,
    };

    private JsonObject DescribeServer() => new()
    {
        ["state"] = server?.State.ToString().ToLowerInvariant() ?? "none",
        ["pid"] = server?.ProcessId,
        ["inJob"] = server?.InJob,
        ["port"] = server?.Settings.Port,
        ["listenPort"] = server?.Settings.ListenPort,
        ["failure"] = server?.Failure,
    };
}
