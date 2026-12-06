// <copyright file="DesktopSettings.cs" company="Robert S.">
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
using System.Buffers.Text;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cratedig.Desktop;

/// <summary>
///     What the app decides on its first run and keeps in <c>desktop.json</c>: the UI's port, the login the window
///     uses, and what the user set up. The same file and the same names as the Mac app's (<c>DesktopSettings</c> in
///     Settings.swift).
/// </summary>
/// <remarks>
///     Nobody types the web login: it exists so that the UI is not open to other programs on the same computer. The
///     file is readable by its user only by where it lives (a user's <c>AppData</c>), as on the Mac. Settings this
///     version does not know yet (the Mac's conversion rules, rooms, retention, which Settings brings in a later
///     slice) are kept as they are when the file is written again.
/// </remarks>
public sealed class DesktopSettings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <summary>The UI's port, on 127.0.0.1: kept, since the page keeps its own settings per address.</summary>
    public int Port { get; set; }

    public string WebUsername { get; set; } = string.Empty;

    public string WebPassword { get; set; } = string.Empty;

    /// <summary>The key the server signs the window's login with, kept so a login survives a restart.</summary>
    public string JwtKey { get; set; } = string.Empty;

    /// <summary>The Soulseek account, once the user has signed in with it.</summary>
    public string? SoulseekUsername { get; set; }

    public string? SoulseekPassword { get; set; }

    /// <summary>The folders the user shares, by path.</summary>
    public List<string> Shares { get; set; } = [];

    /// <summary>Whether what the user downloads is shared too.</summary>
    public bool ShareDownloads { get; set; } = true;

    public bool SetupComplete { get; set; }

    /// <summary>Where finished downloads go, when the user chose somewhere other than Downloads\cratedig.</summary>
    public string? DownloadsFolder { get; set; }

    public int? UploadSlots { get; set; }

    /// <summary>Speed limits in KiB/s; none when not set.</summary>
    public int? UploadSpeedLimit { get; set; }

    public int? DownloadSpeedLimit { get; set; }

    /// <summary>The port other Soulseek users connect to, kept once chosen.</summary>
    public int? ListenPort { get; set; }

    /// <summary>Whether the app asks the router to open <see cref="ListenPort"/>.</summary>
    public bool OpenPort { get; set; } = true;

    /// <summary><c>system</c>, <c>light</c> or <c>dark</c>; anything else reads as <c>system</c>.</summary>
    public string? Appearance { get; set; }

    /// <summary>
    ///     Windows only: whether the notification area's note, that cratedig keeps running there when its window is
    ///     closed, has been shown. It is shown once.
    /// </summary>
    public bool TrayNoticeShown { get; set; }

    /// <summary>Everything in the file this version does not read itself, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Other { get; set; }

    [JsonIgnore]
    public bool HasAccount => !string.IsNullOrEmpty(SoulseekUsername) && !string.IsNullOrEmpty(SoulseekPassword);

    /// <summary>The appearance chosen, as one of the three the app knows.</summary>
    [JsonIgnore]
    public string AppearanceChosen => Appearance is "light" or "dark" ? Appearance : "system";

    /// <summary>
    ///     Whether Convert is offered: on, as the desktop preset has it, unless the Mac's Settings (or an edited file)
    ///     turned it off (<c>conversion.enabled</c>).
    /// </summary>
    [JsonIgnore]
    public bool ConversionEnabled
    {
        get
        {
            if (Other is not null
                && Other.TryGetValue("conversion", out var conversion)
                && conversion.ValueKind == JsonValueKind.Object
                && conversion.TryGetProperty("enabled", out var enabled)
                && enabled.ValueKind == JsonValueKind.False)
            {
                return false;
            }

            return true;
        }
    }

    /// <summary>A fresh copy, so a change made for a save does not reach the settings in use.</summary>
    public DesktopSettings Copy() => Parse(ToJson());

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>The settings in <paramref name="json"/>, or an exception that says what is wrong with them.</summary>
    public static DesktopSettings Parse(string json)
    {
        var settings = JsonSerializer.Deserialize<DesktopSettings>(json, Json)
            ?? throw new InvalidDataException("The settings are empty.");

        var missing = new List<string>();
        if (settings.Port is <= 0 or > 65535)
        {
            missing.Add("port");
        }

        if (string.IsNullOrEmpty(settings.WebUsername))
        {
            missing.Add("webUsername");
        }

        if (string.IsNullOrEmpty(settings.WebPassword))
        {
            missing.Add("webPassword");
        }

        if (string.IsNullOrEmpty(settings.JwtKey))
        {
            missing.Add("jwtKey");
        }

        if (missing.Count > 0)
        {
            throw new InvalidDataException($"The settings have no valid {string.Join(", ", missing)}.");
        }

        settings.Shares ??= [];
        return settings;
    }

    /// <summary>The settings as saved, read as they are (no port check), or null where there are none to read.</summary>
    public static DesktopSettings? Load(string file)
    {
        try
        {
            return Parse(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The settings in <paramref name="file"/>, made on the first run. A UI port something else has taken since is
    ///     given up for another, and the Soulseek port is settled; either change is saved.
    /// </summary>
    /// <param name="file">desktop.json.</param>
    /// <param name="isFree">Whether a port is free: on 127.0.0.1, or on every interface when the second argument is true.</param>
    /// <exception cref="InvalidDataException">
    ///     The file is there but cannot be read as settings. Unlike the Mac, which starts over, it is left alone and the
    ///     app says so: until the app's Settings exists the file is edited by hand, and starting over would lose the
    ///     account in it.
    /// </exception>
    public static DesktopSettings LoadOrCreate(string file, Func<int, bool, bool> isFree)
    {
        if (File.Exists(file))
        {
            DesktopSettings settings;
            try
            {
                settings = Parse(File.ReadAllText(file));
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{file} is not valid JSON: {e.Message}", e);
            }

            var changed = false;
            if (!isFree(settings.Port, false))
            {
                settings.Port = Ports.Free(isFree);
                changed = true;
            }

            changed |= settings.ChooseListenPort(isFree);
            if (changed)
            {
                settings.Save(file);
            }

            return settings;
        }

        var created = new DesktopSettings
        {
            Port = isFree(Ports.Preferred, false) ? Ports.Preferred : Ports.Free(isFree),
            WebUsername = "cratedig",
            WebPassword = Secret.Make(24),
            JwtKey = Secret.Make(48),
        };

        created.ChooseListenPort(isFree);
        created.Save(file);
        return created;
    }

    /// <summary>
    ///     Settles the port Soulseek listens on: the one kept, while nothing else holds it; else a free one of
    ///     50301-50399, at random. True when it changed.
    /// </summary>
    public bool ChooseListenPort(Func<int, bool, bool> isFree)
    {
        if (ListenPort is int kept && isFree(kept, true))
        {
            return false;
        }

        var range = Enumerable.Range(Ports.ListenFirst, Ports.ListenLast - Ports.ListenFirst + 1).ToArray();
        Random.Shared.Shuffle(range);
        var chosen = range.Cast<int?>().FirstOrDefault(port => isFree(port!.Value, true)) ?? Ports.ListenFirst;

        var changed = chosen != ListenPort;
        ListenPort = chosen;
        return changed;
    }

    /// <summary>Writes the settings: whole or not at all.</summary>
    public void Save(string file)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        Directory.CreateDirectory(folder);

        var temporary = Path.Combine(folder, $".{Path.GetFileName(file)}.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(temporary, ToJson());
        File.Move(temporary, file, overwrite: true);
    }
}

/// <summary>Random values for the web login and the JWT key.</summary>
public static class Secret
{
    /// <summary><paramref name="bytes"/> random bytes, as URL-safe base64 without padding.</summary>
    public static string Make(int bytes) => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(bytes));
}
