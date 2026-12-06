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
using System.Windows;

namespace Cratedig.Shell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // the firewall's fix: this app started as an administrator, to add the server's rule and nothing else
        // (Firewall.cs). First, before the single instance and any window; no other argument is taken with it
        if (args.Length == 1 && args[0] == Cratedig.Desktop.FirewallFix.Argument)
        {
            return Firewall.AllowServer();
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
}
