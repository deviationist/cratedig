// <copyright file="MainWindow.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cratedig.Desktop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>
///     The window: the server's own web UI, logged in, in WebView2.
/// </summary>
/// <remarks>
///     The web view exists only while the window is open. Closing the window disposes it, and WebView2's processes
///     end shortly after (W0 measured about 400 MB with it, 60 MB without), so nothing polls, draws or holds memory
///     while nobody is looking; the server carries on. Opening the window again makes a new one. As the Mac's
///     MainWindow.swift.
/// </remarks>
internal sealed class MainWindow : Window
{
    private readonly Paths paths;
    private readonly Border bannerHost = new() { Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly TextBlock bannerText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button bannerOther = new() { Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly Button bannerButton = new() { Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border content = new();
    private readonly TextBlock statusText = new()
    {
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 520,
        FontSize = 15,
        Margin = new Thickness(0, 16, 0, 0),
    };

    private readonly ProgressBar spinner = new() { IsIndeterminate = true, Width = 160, Height = 4 };
    private WebView2? webView;
    private Uri? server;
    private Banner? banner;
    private string? pendingSection;
    private string? shellScript;
    private int generation;

    public MainWindow(Paths paths)
    {
        this.paths = paths;

        Title = "cratedig";
        Width = 1280;
        Height = 820;
        MinWidth = 900;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = AppIcon.Image;

        // a window made in code is not given the theme's window style on its own
        if (TryFindResource(typeof(Window)) is Style style)
        {
            Style = style;
        }

        var bannerIcon = new TextBlock
        {
            Text = "",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 16,
            Foreground = Brushes.DarkOrange,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        bannerButton.Click += (_, _) => BannerClicked?.Invoke(banner!.Does);
        bannerOther.Click += (_, _) =>
        {
            if (banner?.OtherDoes is { } does)
            {
                BannerClicked?.Invoke(does);
            }
        };

        var bannerRow = new DockPanel { Margin = new Thickness(16, 10, 16, 10) };
        DockPanel.SetDock(bannerIcon, Dock.Left);
        DockPanel.SetDock(bannerButton, Dock.Right);
        DockPanel.SetDock(bannerOther, Dock.Right);
        bannerRow.Children.Add(bannerIcon);
        bannerRow.Children.Add(bannerOther);
        bannerRow.Children.Add(bannerButton);
        bannerRow.Children.Add(bannerText);
        bannerHost.Child = bannerRow;

        var root = new DockPanel();
        DockPanel.SetDock(bannerHost, Dock.Top);
        root.Children.Add(bannerHost);
        root.Children.Add(content);
        Content = root;

        ApplyTheme();
        SettingsTheme.Changed += OnAppearanceChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SourceInitialized += (_, _) => ApplyTitleBar();
        PreviewKeyDown += OnPreviewKeyDown;

        ShowStatus("Starting cratedig…");
    }

    /// <summary>The page asked for something (src/web/src/lib/desktopApp.js), from its own page.</summary>
    public event Action<PageRequest, IReadOnlyList<string>>? PageAsked;

    /// <summary>A keyboard shortcut the window took.</summary>
    public event Action<Shortcut>? ShortcutPressed;

    /// <summary>The banner's button.</summary>
    public event Action<BannerAction>? BannerClicked;

    /// <summary>WebView2's browser went away with the page in it: the page is to be shown again.</summary>
    public event Action? PageLost;

    /// <summary>Whether WebView2's DevTools Protocol is open, on this port, on 127.0.0.1 (the debug bridge's).</summary>
    public int? DevToolsPort { get; set; }

    /// <summary>Whether the page is in the window now.</summary>
    public bool HasPage => webView?.CoreWebView2 is not null;

    /// <summary>WebView2's browser process, while there is a page, for the debug bridge.</summary>
    public uint? BrowserProcessId => webView?.CoreWebView2?.BrowserProcessId;

    /// <summary>What the banner says now, for the debug bridge.</summary>
    public string? BannerMessage => banner?.Message;

    // ---- content ----

    /// <summary>A message in place of the page, with a moving bar while something is on its way.</summary>
    public void ShowStatus(string message, bool busy = true)
    {
        TearDownWebView();

        statusText.Text = message;
        spinner.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;

        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        Detach(spinner);
        Detach(statusText);
        panel.Children.Add(spinner);
        panel.Children.Add(statusText);
        content.Child = panel;
    }

    /// <summary>A view of the app's own in place of the page: the first-run setup.</summary>
    public void ShowView(FrameworkElement view)
    {
        TearDownWebView();
        Detach(view);
        content.Child = view;
    }

    /// <summary>The UI at <paramref name="address"/>, logged in with <paramref name="token"/> before any of the page's own script runs.</summary>
    public async Task ShowPageAsync(Uri address, string token)
    {
        TearDownWebView();
        var mine = ++generation;
        server = address;

        var view = new WebView2 { DefaultBackgroundColor = IsDark() ? System.Drawing.Color.FromArgb(0x1B, 0x1C, 0x1D) : System.Drawing.Color.White };
        webView = view;
        content.Child = view;

        try
        {
            var arguments = DevToolsPort is int port ? $"--remote-debugging-port={port}" : null;
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: paths.WebViewData,
                options: new CoreWebView2EnvironmentOptions(additionalBrowserArguments: arguments));

            await view.EnsureCoreWebView2Async(environment);
            if (mine != generation || view != webView)
            {
                view.Dispose();
                return;
            }

            var core = view.CoreWebView2;
            var settings = core.Settings;

            // no print, no find of its own, no developer tools: the window's keys are the shell's (Shortcuts)
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.AreDevToolsEnabled = DevToolsPort is not null;
            settings.IsStatusBarEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;

            // the page follows the appearance chosen in Settings as the system's light or dark
            core.Profile.PreferredColorScheme = SettingsTheme.PageScheme;

            // kept by its id: replaced when the page is logged in again (LoggedInAgainAsync)
            shellScript = await core.AddScriptToExecuteOnDocumentCreatedAsync(ShellScript.Inject(token, address, PageMessages.Offers));

            core.NavigationStarting += OnNavigationStarting;
            core.FrameNavigationStarting += OnFrameNavigationStarting;
            core.NewWindowRequested += OnNewWindowRequested;
            core.WebMessageReceived += OnWebMessageReceived;
            core.ProcessFailed += OnProcessFailed;

            // straight into the section asked for while there was no page, if one was
            var start = pendingSection is null ? address : new Uri(address, pendingSection);
            pendingSection = null;
            core.Navigate(start.AbsoluteUri);
            ShellLog.Write($"page shown, WebView2 {environment.BrowserVersionString}, browser process {core.BrowserProcessId}");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowStatus("cratedig needs the Microsoft Edge WebView2 Runtime, which Windows 10 and 11 usually have. Install it from Microsoft, then open cratedig again.", busy: false);
        }
        catch (Exception e)
        {
            // WebView2 fails in more ways than it documents (COM errors, a closed window, a busy data folder); whichever,
            // the window says so rather than stay blank
            ShellLog.Write($"WebView2 did not start: {e}");
            if (mine == generation)
            {
                ShowStatus($"cratedig could not show its window: {e.Message}", busy: false);
            }
        }
    }

    private void TearDownWebView()
    {
        generation++;
        if (webView is null)
        {
            return;
        }

        var view = webView;
        webView = null;
        shellScript = null;
        if (view.CoreWebView2 is { } core)
        {
            core.NavigationStarting -= OnNavigationStarting;
            core.FrameNavigationStarting -= OnFrameNavigationStarting;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.WebMessageReceived -= OnWebMessageReceived;
            core.ProcessFailed -= OnProcessFailed;
        }

        if (content.Child == view)
        {
            content.Child = null;
        }

        view.Dispose();
    }

    private static void Detach(FrameworkElement element)
    {
        if (element.Parent is Panel panel)
        {
            panel.Children.Remove(element);
        }
        else if (element.Parent is Decorator decorator)
        {
            decorator.Child = null;
        }
    }

    // ---- what the shell asks of the page ----

    /// <summary>Opens a section of the page, such as <c>/downloads</c>: in the page where there is one, else once it loads.</summary>
    public void OpenSection(string path)
    {
        if (!PageSection.IsSectionPath(path))
        {
            return;
        }

        if (webView?.CoreWebView2 is { } core)
        {
            _ = core.ExecuteScriptAsync($"window.cratedigGo && window.cratedigGo({ShellScript.Quote(path)});");
        }
        else
        {
            pendingSection = path;
        }
    }

    /// <summary>Ctrl+F: the list of searches with the caret in its field.</summary>
    public void Find()
    {
        if (webView?.CoreWebView2 is { } core)
        {
            _ = core.ExecuteScriptAsync("window.cratedigFind ? window.cratedigFind() : window.cratedigGo && window.cratedigGo('/searches');");
        }
        else
        {
            pendingSection = "/searches";
        }
    }

    public void Reload() => webView?.CoreWebView2?.Reload();

    public void GoBack()
    {
        if (webView?.CoreWebView2 is { CanGoBack: true } core)
        {
            core.GoBack();
        }
    }

    /// <summary>The server's answer for files to convert, handed to the page, which opens the Convert dialog with them.</summary>
    public void ConvertFiles(JsonNode registered)
    {
        _ = webView?.CoreWebView2?.ExecuteScriptAsync($"window.cratedigConvertFiles && window.cratedigConvertFiles({registered.ToJsonString()});");
    }

    // ---- desktop integration ----

    /// <summary>Whether someone is looking at the window now: open, not minimized, and the one taking keys.</summary>
    public bool IsLookedAt => IsVisible && IsActive && WindowState != WindowState.Minimized;

    /// <summary>
    ///     Whether Windows lets the app's notifications through, for the page: it sends its toasts as notifications only
    ///     while it does, and the window is not in focus (src/web/src/lib/toast.js).
    /// </summary>
    public void TellNotificationsAllowed(bool allowed)
        => Run($"window.cratedigNotifications && window.cratedigNotifications({(allowed ? "true" : "false")});");

    /// <summary>Whether the notification the page asked for in place of a toast went out: when it did not, the page shows the toast.</summary>
    public void TellNotified(string id, bool sent)
        => Run($"window.cratedigNotified && window.cratedigNotified({ShellScript.Quote(id)}, {(sent ? "true" : "false")});");

    /// <summary>The folder chosen for the copies, or null where none was, answered to the page's Convert dialog.</summary>
    public void FolderChosen(string? path)
        => Run($"window.cratedigFolderChosen && window.cratedigFolderChosen({(path is null ? "null" : ShellScript.Quote(path))});");

    /// <summary>
    ///     The page asked for a new login and the app has one: the page is handed <paramref name="token"/> and carries
    ///     on where it was, and the script that logs the page in before it loads is replaced, so that loading the page
    ///     again starts with this token and not the one the server refused.
    /// </summary>
    public async Task LoggedInAgainAsync(string token)
    {
        if (server is not { } address || webView?.CoreWebView2 is not { } core)
        {
            return;
        }

        var mine = generation;
        Run(PageLoginGuard.Answer(token, address));

        try
        {
            // the new one first, so the page is never without: of two, the later added runs last and its token stays
            var added = await core.AddScriptToExecuteOnDocumentCreatedAsync(ShellScript.Inject(token, address, PageMessages.Offers));
            if (mine != generation)
            {
                return;
            }

            if (shellScript is { } replaced)
            {
                core.RemoveScriptToExecuteOnDocumentCreated(replaced);
            }

            shellScript = added;
        }
        catch (Exception e)
        {
            // the web view went away meanwhile, or WebView2 failed in one of its own ways: the page has its token
            // either way, and the next page is logged in anew
            ShellLog.Write($"the page's login script was not replaced: {e.Message}");
        }
    }

    /// <summary>The page asked for a new login and the app has none to give: the page is told, and waits.</summary>
    public void NotLoggedInAgain()
    {
        if (server is { } address)
        {
            Run(PageLoginGuard.Answer(null, address));
        }
    }

    /// <summary>Drags a download's file out of the window, from the page (<see cref="DragOut"/>).</summary>
    public void DragFileOut(string file, string asked, DragGuard guard)
    {
        if (webView is { } view)
        {
            DragOut.Run(view, file, asked, guard);
        }
    }

    private void Run(string script) => _ = webView?.CoreWebView2?.ExecuteScriptAsync(script);

    /// <summary>Runs <paramref name="body"/> in the page as an async function's body, for the debug bridge.</summary>
    public async Task<JsonObject> EvaluateAsync(string body)
    {
        if (webView?.CoreWebView2 is not { } core)
        {
            return new JsonObject { ["error"] = "no page" };
        }

        var answer = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", DevTools.Evaluate(body));
        return DevTools.Answer(answer);
    }

    /// <summary>
    ///     A picture of one element of the page (the first <paramref name="selector"/> finds), as PNG in base64, for the
    ///     debug bridge: one element rather than the page, which shows the account and the peers' names.
    /// </summary>
    public async Task<string?> SnapshotAsync(string selector)
    {
        if (webView?.CoreWebView2 is not { } core)
        {
            return null;
        }

        var measure = await EvaluateAsync(
            $"const box = document.querySelector({ShellScript.Quote(selector)})?.getBoundingClientRect(); "
            + "return box && box.width > 0 && box.height > 0 ? [box.x, box.y, box.width, box.height] : null;");
        if (measure["result"] is not JsonArray { Count: 4 } box)
        {
            return null;
        }

        var clip = new JsonObject
        {
            ["x"] = box[0]!.GetValue<double>(),
            ["y"] = box[1]!.GetValue<double>(),
            ["width"] = box[2]!.GetValue<double>(),
            ["height"] = box[3]!.GetValue<double>(),
            ["scale"] = 1,
        };
        var parameters = new JsonObject { ["format"] = "png", ["clip"] = clip, ["captureBeyondViewport"] = true };
        var shot = JsonNode.Parse(await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot", parameters.ToJsonString()));
        return shot?["data"]?.GetValue<string>();
    }

    // ---- the banner ----

    /// <summary>Shows <paramref name="shown"/> above the page, or takes it away when null. Kept across page loads.</summary>
    public void SetBanner(Banner? shown)
    {
        if (shown == banner)
        {
            return;
        }

        banner = shown;
        if (shown is null)
        {
            bannerHost.Visibility = Visibility.Collapsed;
            return;
        }

        bannerText.Text = shown.Message;
        bannerButton.Content = shown.Action;
        bannerOther.Content = shown.Other;
        bannerOther.Visibility = shown.Other is null ? Visibility.Collapsed : Visibility.Visible;
        bannerHost.Visibility = Visibility.Visible;
    }

    // ---- navigation ----

    /// <summary>Pages of the UI open here; other sites open in the browser; anything else is not opened.</summary>
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var verdict = server is null ? NavigationVerdict.Refuse : Navigation.Decide(e.Uri, server);
        if (verdict == NavigationVerdict.Allow)
        {
            return;
        }

        e.Cancel = true;
        if (verdict == NavigationVerdict.OpenOutside)
        {
            Explorer.OpenOutside(e.Uri);
        }
        else
        {
            ShellLog.Write("refused a navigation that is not the UI's nor a web address");
        }
    }

    /// <summary>
    ///     A frame inside the page: the UI's own (the API's files included, as the archive download's hidden frame) or an
    ///     empty one; never another site, nor in the browser.
    /// </summary>
    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (server is null || Navigation.Decide(e.Uri, server, frame: true) != NavigationVerdict.Allow)
        {
            e.Cancel = true;
        }
    }

    /// <summary>
    ///     A link that asks for a new window: one of the UI's pages opens here, another site in the browser, the API's
    ///     files (an image's Open in new window) nowhere.
    /// </summary>
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (server is null)
        {
            return;
        }

        switch (Navigation.Decide(e.Uri, server))
        {
            case NavigationVerdict.Allow when e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase):
                webView?.CoreWebView2?.Navigate(e.Uri);
                break;
            case NavigationVerdict.OpenOutside:
                Explorer.OpenOutside(e.Uri);
                break;
        }
    }

    /// <summary>
    ///     What the page asks: heard from the top-level document only (WebView2 raises this event for it alone; frames
    ///     have their own, never listened to), and only from the server's page.
    /// </summary>
    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (server is null || !PageMessages.IsFromServer(e.Source, server))
        {
            ShellLog.Write("ignored a page message from another address");
            return;
        }

        var request = PageMessages.Parse(e.WebMessageAsJson);
        if (request is null)
        {
            return;
        }

        var files = new List<string>();
        if (request is PageRequest.DropFiles)
        {
            foreach (var item in e.AdditionalObjects ?? (IReadOnlyList<object>)[])
            {
                if (item is CoreWebView2File file)
                {
                    files.Add(file.Path);
                }
            }
        }

        PageAsked?.Invoke(request, files);
    }

    /// <summary>The page's process ended (out of memory, a crash): loaded again rather than a blank window.</summary>
    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        ShellLog.Write($"WebView2 process failed: {e.ProcessFailedKind}, {e.Reason}");

        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                _ = Dispatcher.InvokeAsync(() =>
                {
                    TearDownWebView();
                    PageLost?.Invoke();
                });
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                webView?.CoreWebView2?.Reload();
                break;
        }
    }

    // ---- keys ----

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        var shortcut = Shortcuts.For(
            KeyInterop.VirtualKeyFromKey(key),
            control: modifiers.HasFlag(ModifierKeys.Control),
            alt: modifiers.HasFlag(ModifierKeys.Alt),
            shift: modifiers.HasFlag(ModifierKeys.Shift));

        if (shortcut is { } taken)
        {
            e.Handled = true;
            ShortcutPressed?.Invoke(taken);
        }
    }

    // ---- the window ----

    /// <summary>Brings the window to the front, open and not minimized.</summary>
    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Hides the window and ends the page, as closing it does; the app carries on.</summary>
    public void HideAndRelease()
    {
        Hide();
        TearDownWebView();
        content.Child = null;
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SettingsTheme.Changed -= OnAppearanceChanged;
        TearDownWebView();
        base.OnClosed(e);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                ApplyTheme();
                ApplyTitleBar();
            });
        }
    }

    /// <summary>The appearance chosen in Settings changed: the window, its title bar and the page follow.</summary>
    private void OnAppearanceChanged()
    {
        ApplyTheme();
        ApplyTitleBar();
        if (webView?.CoreWebView2 is { } core)
        {
            core.Profile.PreferredColorScheme = SettingsTheme.PageScheme;
        }
    }

    /// <summary>Whether the app is dark: as Settings' Appearance has it, or as Windows is set for apps.</summary>
    public static bool IsDark() => SettingsTheme.IsDark;

    /// <summary>The window's and the banner's colours, in the appearance the app has; the page follows it on its own.</summary>
    private void ApplyTheme()
    {
        var dark = IsDark();
        Background = new SolidColorBrush(dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF9, 0xF9, 0xF9));
        bannerHost.Background = new SolidColorBrush(dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xF3, 0xF3, 0xF3));
        bannerHost.BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(0x3D, 0x3D, 0x3D) : Color.FromRgb(0xE0, 0xE0, 0xE0));
        bannerText.Foreground = dark ? Brushes.White : Brushes.Black;
        statusText.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0xC8, 0xC8, 0xC8) : Color.FromRgb(0x5C, 0x5C, 0x5C));
    }

    /// <summary>An ordinary title bar, dark in the dark appearance.</summary>
    private void ApplyTitleBar()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dark = IsDark() ? 1 : 0;
        _ = Native.DwmSetWindowAttribute(handle, Native.DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }
}

/// <summary>
///     The app's icon (windows/App/cratedig.ico, made by bin/make-windows-icon from the web UI's launcher artwork, as the
///     Mac app's is), for the windows, the setup screen, toasts and the notification area. It holds sizes from 16 to 256.
/// </summary>
internal static class AppIcon
{
    public static Stream Open()
        => typeof(AppIcon).Assembly.GetManifestResourceStream("cratedig.ico")
            ?? throw new InvalidOperationException("the app's icon is missing from its build");

    /// <summary>
    ///     The largest size, scaled down where it is drawn. <see cref="BitmapFrame.Create(Stream)"/> on an icon gives its
    ///     first frame, 16 by 16, which an image of 72 pixels stretched into a blur.
    /// </summary>
    public static BitmapFrame Image { get; } = BitmapDecoder.Create(Open(), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
        .Frames.OrderByDescending(frame => frame.PixelWidth).First();
}
