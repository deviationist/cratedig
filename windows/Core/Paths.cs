// <copyright file="Paths.cs" company="Robert S.">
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

namespace Cratedig.Desktop;

/// <summary>
///     Where the app keeps things (docs/plans/windows-app.md, "Where things live"), and where it finds what it carries.
/// </summary>
/// <param name="Home">
///     The app's own folder: <c>desktop.json</c>, the server's application folder (its settings, database, logs),
///     partial downloads, the player cache, the debug token. <c>%APPDATA%\cratedig</c>, or <c>CRATEDIG_HOME</c> for
///     testing.
/// </param>
/// <param name="WebViewData">
///     WebView2's user data (the page's storage, caches): <c>%LOCALAPPDATA%\cratedig\WebView2</c>. Set, never left to
///     WebView2's default, which is beside the program and would go with every update.
/// </param>
/// <param name="Downloads">Where finished downloads go: <c>cratedig</c> in the user's Downloads folder.</param>
/// <param name="Server">The server, <c>server\slskd.exe</c> beside the app.</param>
/// <param name="Ffmpeg">ffmpeg, <c>ffmpeg\ffmpeg.exe</c> beside the app.</param>
/// <param name="Ffprobe">ffprobe, beside ffmpeg.</param>
/// <param name="TempoTool">The tempo helper, where a build carries one (<c>rbx\rbx-analyze.exe</c>).</param>
public sealed record Paths(
    string Home,
    string WebViewData,
    string Downloads,
    string Server,
    string Ffmpeg,
    string Ffprobe,
    string TempoTool)
{
    public string Incomplete => Path.Combine(Home, "incomplete");

    public string Logs => Path.Combine(Home, "logs");

    public string SettingsFile => Path.Combine(Home, "desktop.json");

    public string PidFile => Path.Combine(Home, "server.pid");

    public string DebugTokenFile => Path.Combine(Home, "debug-token");

    /// <summary>The shell's own log, beside the server's.</summary>
    public string ShellLog => Path.Combine(Logs, "cratedig-shell.log");

    /// <summary>
    ///     The paths for this user and this copy of the app.
    /// </summary>
    /// <param name="environment">Reads an environment variable: <c>CRATEDIG_HOME</c>, <c>APPDATA</c>, <c>LOCALAPPDATA</c>.</param>
    /// <param name="roamingAppData">The known folder for <c>APPDATA</c>, where the variable is not set.</param>
    /// <param name="localAppData">The known folder for <c>LOCALAPPDATA</c>, where the variable is not set.</param>
    /// <param name="downloadsFolder">The user's Downloads folder, wherever they moved it.</param>
    /// <param name="appFolder">The folder the app runs from.</param>
    /// <remarks>
    ///     The variables come first, so that a test can start the app with folders of its own: the known folders
    ///     Windows reports do not follow them.
    /// </remarks>
    public static Paths Resolve(
        Func<string, string?> environment,
        string roamingAppData,
        string localAppData,
        string downloadsFolder,
        string appFolder)
    {
        static string? Given(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

        var roaming = Given(environment("APPDATA")) ?? roamingAppData;
        var local = Given(environment("LOCALAPPDATA")) ?? localAppData;
        var home = Given(environment("CRATEDIG_HOME")) ?? Path.Combine(roaming, "cratedig");

        return new Paths(
            Home: home,
            WebViewData: Path.Combine(local, "cratedig", "WebView2"),
            Downloads: Path.Combine(downloadsFolder, "cratedig"),
            Server: Path.Combine(appFolder, "server", "slskd.exe"),
            Ffmpeg: Path.Combine(appFolder, "ffmpeg", "ffmpeg.exe"),
            Ffprobe: Path.Combine(appFolder, "ffmpeg", "ffprobe.exe"),
            TempoTool: Path.Combine(appFolder, "rbx", "rbx-analyze.exe"));
    }
}
