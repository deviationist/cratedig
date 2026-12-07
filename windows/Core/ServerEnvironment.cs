// <copyright file="ServerEnvironment.cs" company="Robert S.">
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
using System.Globalization;
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>
///     The server's environment: the desktop's folders and login, the same <c>SLSKD_*</c> settings the Mac app sends
///     (<c>ServerController.environment</c> in the Mac's ServerController.swift), and of what the shell has, only what
///     a Windows process needs.
/// </summary>
public static class ServerEnvironment
{
    /// <summary>
    ///     What WebView2 plays as it is (docs/plans/windows-app.md, "Measured in W0"): the desktop preset's AIFF and
    ///     M4A are left out, as WebView2 refuses AIFF and ALAC, and the server sends those as Opus in WebM.
    /// </summary>
    public const string PlayerOriginals = "flac,wav,mp3,ogg,opus";

    /// <summary>
    ///     What a process on Windows needs from its parent: without <c>SystemRoot</c> sockets and cryptography fail;
    ///     the rest are its temporary and user folders.
    /// </summary>
    public static readonly IReadOnlyList<string> Inherited = ["SystemRoot", "TEMP", "TMP", "USERPROFILE", "APPDATA", "LOCALAPPDATA"];

    /// <summary>The server's environment, in full: nothing else of the shell's reaches it.</summary>
    /// <param name="settings">The settings it starts with.</param>
    /// <param name="paths">The app's folders and what it carries.</param>
    /// <param name="downloads">Where finished downloads go (<see cref="Downloads"/>).</param>
    /// <param name="inherited">The shell's own environment.</param>
    /// <param name="timeZone">The computer's time zone as an IANA name, or null where it has none.</param>
    /// <param name="exists">Whether a file is there: the tempo helper, where a build carries one.</param>
    public static Dictionary<string, string> Build(
        DesktopSettings settings,
        Paths paths,
        string downloads,
        IReadOnlyDictionary<string, string> inherited,
        string? timeZone,
        Func<string, bool> exists)
    {
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var given = new Dictionary<string, string>(inherited, StringComparer.OrdinalIgnoreCase);

        foreach (var name in Inherited)
        {
            if (given.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value))
            {
                environment[name] = value;
            }
        }

        // the system's own folders only: nothing a user or another program put on PATH is run by the server
        var systemRoot = environment.GetValueOrDefault("SystemRoot", @"C:\Windows");
        environment["PATH"] = $@"{systemRoot}\System32;{systemRoot}";

        // a developer's SLSKD_ settings, when the app is started from a terminal; the ones below take precedence
        foreach (var (name, value) in given.Where(pair => pair.Key.StartsWith("SLSKD_", StringComparison.OrdinalIgnoreCase)))
        {
            environment[name.ToUpperInvariant()] = value;
        }

        environment["SLSKD_APP_DIR"] = paths.Home;
        environment["SLSKD_HTTP_PORT"] = Number(settings.Port);
        environment["SLSKD_DOWNLOADS_DIR"] = downloads;
        environment["SLSKD_INCOMPLETE_DIR"] = paths.Incomplete;
        environment["SLSKD_PLAYER_FFMPEG"] = paths.Ffmpeg;
        environment["SLSKD_PLAYER_FFPROBE"] = paths.Ffprobe;

        // the tempo helper, where the app carries one: without it the server measures no tempo
        if (exists(paths.TempoTool))
        {
            environment["SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL"] = paths.TempoTool;
        }

        // Windows only: names Windows refuses or trims (a trailing dot, CON, NUL) are replaced, and what WebView2
        // plays as it is
        environment["SLSKD_DOWNLOAD_WINDOWS_NAMES"] = "true";
        environment["SLSKD_PLAYER_ORIGINALS"] = PlayerOriginals;

        // the account the user signed in with; without one the server runs signed out, and the window says so
        if (settings.HasAccount)
        {
            environment["SLSKD_SLSK_USERNAME"] = settings.SoulseekUsername!;
            environment["SLSKD_SLSK_PASSWORD"] = settings.SoulseekPassword!;
        }

        // what the user shares: their folders, and their downloads if they chose to
        var shared = settings.Shares.Where(folder => !string.IsNullOrWhiteSpace(folder)).ToList();
        if (settings.ShareDownloads)
        {
            shared.Add(downloads);
        }

        if (shared.Count > 0)
        {
            environment["SLSKD_SHARED_DIR"] = SharedFolders.ServerValue(shared);
        }

        if (settings.ListenPort is int listen)
        {
            environment["SLSKD_SLSK_LISTEN_PORT"] = Number(listen);
        }

        // the choices Settings makes beyond the account, folders and speed (conversion, searching, downloads, the
        // profile, rooms, how long lists keep their entries), and the computer's time zone, which a search watch's
        // schedule is read in: DesktopSettings.Environment
        foreach (var (name, value) in settings.Environment(timeZone, exists))
        {
            environment[name] = value;
        }

        if (settings.UploadSlots is int slots)
        {
            environment["SLSKD_UPLOAD_SLOTS"] = Number(slots);
        }

        if (settings.UploadSpeedLimit is int up)
        {
            environment["SLSKD_UPLOAD_SPEED_LIMIT"] = Number(up);
        }

        if (settings.DownloadSpeedLimit is int down)
        {
            environment["SLSKD_DOWNLOAD_SPEED_LIMIT"] = Number(down);
        }

        environment["SLSKD_USERNAME"] = settings.WebUsername;
        environment["SLSKD_PASSWORD"] = settings.WebPassword;
        environment["SLSKD_JWT_KEY"] = settings.JwtKey;

        // the update check compares against slskd's own releases, which say nothing about this app
        environment["SLSKD_NO_VERSION_CHECK"] = "true";

        return environment;
    }

    /// <summary>
    ///     Where finished downloads go: the folder chosen in the settings, or Downloads\cratedig;
    ///     <c>SLSKD_DOWNLOADS_DIR</c> when the app is started with one, for testing.
    /// </summary>
    public static string Downloads(DesktopSettings settings, Paths paths, Func<string, string?> environment)
    {
        var overridden = environment("SLSKD_DOWNLOADS_DIR");
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return overridden;
        }

        return string.IsNullOrWhiteSpace(settings.DownloadsFolder) ? paths.Downloads : settings.DownloadsFolder;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Time zones as the server reads them.</summary>
public static class TimeZones
{
    /// <summary>
    ///     <paramref name="zone"/>'s IANA name (<c>Europe/Oslo</c>), which the server expects: Windows names its zones
    ///     its own way (<c>W. Europe Standard Time</c>). Null where there is none.
    /// </summary>
    /// <param name="zone">The computer's time zone.</param>
    /// <param name="region">
    ///     The computer's region, as two letters (<c>NO</c>), where known: a Windows zone covers several countries, and
    ///     with the region the name is the one for that country (<c>Europe/Oslo</c>, not <c>Europe/Berlin</c>).
    /// </param>
    public static string? Iana(TimeZoneInfo zone, string? region = null)
    {
        if (zone.HasIanaId)
        {
            return zone.Id;
        }

        if (region is { Length: 2 } && TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, region, out var regional))
        {
            return regional;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : null;
    }
}
