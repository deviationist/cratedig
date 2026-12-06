// <copyright file="SettingsTheme.cs" company="Robert S.">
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
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>
///     How the app looks, its windows and the page alike: as Windows is set, or light or dark whatever it is set to
///     (Settings' General, Appearance). As the Mac's <c>applyAppearance</c>.
/// </summary>
/// <remarks>
///     The windows take WPF's Fluent theme through <c>Application.ThemeMode</c>, which .NET 10 still marks
///     experimental (WPF0001): every use of it is here, so that a .NET that changes or drops it changes this class
///     alone (docs/plans/windows-app.md, "Implementation notes for W5 to W7", Appearance). The page follows through
///     WebView2's preferred colour scheme, and the title bar through <c>DwmSetWindowAttribute</c>, which WPF does
///     itself only on Windows 11.
/// </remarks>
internal static class SettingsTheme
{
    private static string chosen = "system";
    private static bool listening;

    /// <summary>The appearance changed: by Settings, or by Windows while the app follows it.</summary>
    public static event Action? Changed;

    /// <summary>Whether the app's windows are dark now.</summary>
    public static bool IsDark => chosen switch
    {
        "dark" => true,
        "light" => false,
        _ => WindowsIsDark(),
    };

    /// <summary>What the page is told the system prefers, which it follows in a shell.</summary>
    public static CoreWebView2PreferredColorScheme PageScheme => chosen switch
    {
        "dark" => CoreWebView2PreferredColorScheme.Dark,
        "light" => CoreWebView2PreferredColorScheme.Light,
        _ => CoreWebView2PreferredColorScheme.Auto,
    };

    /// <summary>The text colour for the app's own windows, where a control does not bring its own.</summary>
    public static Brush Text => IsDark ? Brushes.White : Brushes.Black;

    /// <summary>The background of the app's own windows.</summary>
    public static Brush Background => new SolidColorBrush(IsDark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF9, 0xF9, 0xF9));

    /// <summary>
    ///     Takes <paramref name="appearance"/> (<c>system</c>, <c>light</c> or <c>dark</c>) for the whole app: at
    ///     startup from the settings, and again when Settings changes it.
    /// </summary>
    public static void Apply(string appearance)
    {
        chosen = appearance is "light" or "dark" ? appearance : "system";

        if (!listening)
        {
            listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                // Windows went light or dark: it matters only while the app follows it
                if (e.Category == UserPreferenceCategory.General && chosen == "system")
                {
                    Application.Current?.Dispatcher.InvokeAsync(() => Changed?.Invoke());
                }
            };
        }

        try
        {
            // never ThemeMode.None after another value: WPF refuses the way back
            Application.Current.ThemeMode = chosen switch
            {
                "light" => ThemeMode.Light,
                "dark" => ThemeMode.Dark,
                _ => ThemeMode.System,
            };
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            ShellLog.Write($"the Fluent theme is not available: {e.Message}");
        }

        Changed?.Invoke();
    }

    /// <summary>
    ///     Dresses a window of the app's own, made in code: the theme's window style, its colours, and a title bar that
    ///     is dark in the dark appearance; kept so until the window closes.
    /// </summary>
    public static void Dress(Window window)
    {
        // a window made in code is not given the theme's window style on its own
        if (window.TryFindResource(typeof(Window)) is Style style)
        {
            window.Style = style;
        }

        void Colour()
        {
            window.Background = Background;
            TextElement.SetForeground(window, Text);
            TitleBar(window);
        }

        Colour();
        Changed += Colour;
        window.SourceInitialized += (_, _) => TitleBar(window);
        window.Closed += (_, _) => Changed -= Colour;
    }

    /// <summary>The title bar of <paramref name="window"/>, dark in the dark appearance. Harmless where WPF does it too.</summary>
    public static void TitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dark = IsDark ? 1 : 0;
        _ = Native.DwmSetWindowAttribute(handle, Native.DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    /// <summary>Whether Windows is set to dark for apps: what WPF reads for its own "system".</summary>
    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }
}
