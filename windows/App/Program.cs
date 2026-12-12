// <copyright file="Program.cs" company="Robert S.">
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
using System.Windows;
using Cratedig.Desktop;
using Microsoft.Win32;
using Velopack;

namespace Cratedig.Shell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // the firewall's fix: this app started as an administrator, to add the server's rule and nothing else
        // (Firewall.cs). First, before Velopack, so that the elevated copy never applies an update; no other argument
        // is taken with it
        if (args.Length == 1 && args[0] == FirewallFix.Argument)
        {
            return Firewall.AllowServer();
        }

        // installed by Velopack's Setup.exe: its hooks (an install, an update, an uninstall) run this with an argument
        // and end here, and an update downloaded before is applied. Before the single instance and any window, as
        // Velopack asks
        if (Installed())
        {
            VelopackApp.Build()
                .SetAppUserModelId(AppIdentity.AppUserModelId)
                .OnBeforeUninstallFastCallback(_ => Forget())
                .Run();
        }

        using var instance = SingleInstance.Claim();
        if (instance is null)
        {
            return 0;
        }

        // Windows' own dialogs and the notification area's menu, as Windows draws them today
        System.Windows.Forms.Application.EnableVisualStyles();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
#pragma warning disable WPF0001 // Fluent, following Windows' light or dark: marked experimental, and what Settings will use
            app.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
            ShellLog.Write($"the Fluent theme is not available: {e.Message}");
        }

        var shell = new AppShell(app);
        app.DispatcherUnhandledException += (_, e) =>
        {
            ShellLog.Write($"unhandled: {e.Exception}");
            e.Handled = true;
        };
        app.Startup += (_, _) => shell.Start(instance);
        app.SessionEnding += (_, _) => shell.Quit();
        return app.Run();
    }

    /// <summary>
    ///     Whether this copy was installed by Velopack: its <c>Update.exe</c> beside the app's folder, as Velopack
    ///     itself finds it. A copy run from a folder (a zip, the smoke run) leaves Velopack out, which would otherwise
    ///     keep a log in the user's own <c>%LOCALAPPDATA%\velopack</c> folder for a copy it does not manage.
    /// </summary>
    internal static bool Installed()
        => File.Exists(Path.Combine(AppContext.BaseDirectory, "..", "Update.exe"));

    /// <summary>
    ///     Before Velopack removes the app: the name and icon written for its toasts (<see cref="Toasts.Register"/>).
    ///     Nothing in <c>%APPDATA%\cratedig</c>, which is the user's and stays, and not the firewall's rules, which
    ///     need an administrator (docs/plans/windows-app.md, Firewall). No window: Velopack ends a hook after 30 s.
    /// </summary>
    private static void Forget()
    {
        try
        {
            var key = $@"Software\Classes\AppUserModelId\{AppIdentity.AppUserModelId}";
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        }
        catch (Exception e)
            when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // nothing to tell anyone: the uninstall goes on without it
        }
    }
}
