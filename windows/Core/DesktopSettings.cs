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
using System.Globalization;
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
///     file is readable by its user only by where it lives (a user's <c>AppData</c>), as on the Mac. Anything in the
///     file this version does not know is kept as it is when the file is written again.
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

    /// <summary>Converting finished downloads (docs/audio-conversion.md), as Settings' Conversion tab sets it.</summary>
    public ConversionSettings Conversion { get; set; } = new();

    /// <summary>
    ///     Whether the computer passes other users' searches on (Soulseek's distributed network). Off, as the desktop
    ///     preset has it: it costs wakeups and traffic on a laptop, and the user's own files are searched either way.
    /// </summary>
    public bool HelpOthersSearch { get; set; }

    /// <summary>How many downloads run at once; no limit when not set.</summary>
    public int? DownloadSlots { get; set; }

    /// <summary>Whether removing a download from the list deletes its file too (the page asks first).</summary>
    public bool DeleteFileOnRemoval { get; set; }

    /// <summary>How many times a failed download is tried again; the server's own (3) when not set.</summary>
    public int? DownloadRetries { get; set; }

    /// <summary>
    ///     Whether the measured BPM is written into the tags of downloads that have no BPM tag
    ///     (docs/tempo-helper.md). On, as the desktop preset has it; only where the app carries the tempo helper.
    /// </summary>
    public bool WriteBpm { get; set; } = true;

    /// <summary>
    ///     What other users see on the user's Soulseek profile: the text (the server's own when not set), and a
    ///     picture, kept in the app's folder so that moving the original does not lose it.
    /// </summary>
    public string? ProfileDescription { get; set; }

    public string? ProfilePicture { get; set; }

    /// <summary>Chat rooms joined each time the server starts.</summary>
    public List<string> Rooms { get; set; } = [];

    /// <summary>
    ///     The filter search results open with, in the filter box's syntax: the desktop preset's
    ///     (<see cref="PresetSearchFilter"/>, images hidden) when not set. Empty is no filter: it is sent as it is,
    ///     and an empty variable replaces the preset. As the Mac's <c>searchDefaultFilter</c>.
    /// </summary>
    public string? SearchDefaultFilter { get; set; }

    /// <summary>
    ///     Whether the search box, emptied by a search, shows the last phrase and puts it back on Tab
    ///     (<c>searches.recall_last_phrase</c>). On, as the server has it. As the Mac's <c>recallLastPhrase</c>.
    /// </summary>
    public bool RecallLastPhrase { get; set; } = true;

    /// <summary>
    ///     How many days finished downloads, finished uploads and searches stay in their lists before they are taken
    ///     off; kept until removed when not set. Only the lists: no file is deleted.
    /// </summary>
    public int? KeepDownloadsDays { get; set; }

    public int? KeepUploadsDays { get; set; }

    public int? KeepSearchesDays { get; set; }

    /// <summary>
    ///     Whether closing the window leaves the app running in the notification area, so downloads, uploads and
    ///     watched searches carry on. Off, closing the window quits the app as Quit does.
    /// </summary>
    public bool KeepRunning { get; set; } = true;

    /// <summary>
    ///     Windows only: whether the notification area's note, that cratedig keeps running there when its window is
    ///     closed, has been shown. It is shown once.
    /// </summary>
    public bool TrayNoticeShown { get; set; }

    /// <summary>
    ///     Windows only: whether the installed app looks for a new version once a day on its own (Settings' General
    ///     tab). Check for Updates… looks when asked either way. On the Mac, Sparkle keeps this choice itself.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Windows only: the version Skip This Version was chosen for. A newer one is offered as usual.</summary>
    public string? SkippedVersion { get; set; }

    /// <summary>Windows only: when the app last looked for a new version, so that a day is counted across restarts.</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>Everything in the file this version does not read itself, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Other { get; set; }

    [JsonIgnore]
    public bool HasAccount => !string.IsNullOrEmpty(SoulseekUsername) && !string.IsNullOrEmpty(SoulseekPassword);

    /// <summary>The appearance chosen, as one of the three the app knows.</summary>
    [JsonIgnore]
    public string AppearanceChosen => Appearance is "light" or "dark" ? Appearance : "system";

    /// <summary>Whether Convert is offered: on, as the desktop preset has it, unless Settings turned it off.</summary>
    [JsonIgnore]
    public bool ConversionEnabled => Conversion.Enabled;

    /// <summary>The choices offered for how long a list keeps its entries, in days: none is until they are removed.</summary>
    public static readonly IReadOnlyList<int?> KeepDays = [null, 1, 7, 30];

    /// <summary>
    ///     The desktop preset's <c>searches.default_filter</c>: <c>Profiles.ImageFilter</c> in
    ///     src/slskd/Core/Profiles.cs, which this must match. What Settings shows while nothing else is chosen.
    /// </summary>
    public const string PresetSearchFilter = "-.jpg -.jpeg -.png -.gif -.webp -.bmp -.tif -.tiff -.heic -.jfif";

    /// <summary>
    ///     The server's environment for the choices Settings makes beyond the account, folders and speed, and the
    ///     computer's time zone, which a search watch's schedule is read in (the server's own is UTC). A value at the
    ///     server's default is left out, so its own configuration still has the say there; and nothing the server
    ///     would refuse at startup is sent (a picture that is gone, an empty room name), since a server that refuses
    ///     its configuration does not start. As the Mac's <c>DesktopSettings.environment</c>.
    /// </summary>
    /// <param name="timeZone">The computer's time zone as an IANA name, or null or empty where it has none.</param>
    /// <param name="fileExists">Whether a file is there: the profile's picture.</param>
    public Dictionary<string, string> Environment(string? timeZone, Func<string, bool> fileExists)
    {
        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        var environment = Conversion.Environment;

        if (!string.IsNullOrEmpty(timeZone))
        {
            environment["SLSKD_WATCH_TIMEZONE"] = timeZone;
        }

        if (HelpOthersSearch)
        {
            environment["SLSKD_SLSK_DNET_NO_CHILDREN"] = "false";
        }

        if (DownloadSlots is int slots)
        {
            environment["SLSKD_DOWNLOAD_SLOTS"] = Number(Math.Max(slots, 1));
        }

        if (DeleteFileOnRemoval)
        {
            environment["SLSKD_DELETE_FILE_ON_REMOVAL"] = "true";
        }

        if (DownloadRetries is int retries)
        {
            environment["SLSKD_DOWNLOAD_RETRY_ATTEMPTS"] = Number(Math.Max(retries, 1));
        }

        if (!WriteBpm)
        {
            environment["SLSKD_PLAYER_ANALYSIS_WRITE_BPM"] = "false";
        }

        if (ProfileDescription is not null)
        {
            environment["SLSKD_SLSK_DESCRIPTION"] = ProfileDescription;
        }

        if (!string.IsNullOrEmpty(ProfilePicture) && fileExists(ProfilePicture))
        {
            environment["SLSKD_SLSK_PICTURE"] = ProfilePicture;
        }

        if (SearchDefaultFilter is not null)
        {
            environment["SLSKD_SEARCH_DEFAULT_FILTER"] = SearchDefaultFilter;
        }

        if (!RecallLastPhrase)
        {
            environment["SLSKD_SEARCH_RECALL_LAST_PHRASE"] = "false";
        }

        // how long finished transfers and searches stay listed, in the minutes the server counts in; a transfer's
        // every finished state alike: succeeded, errored, cancelled and failed
        const int minutesPerDay = 24 * 60;
        foreach (var (direction, days) in new[] { ("DOWNLOAD", KeepDownloadsDays), ("UPLOAD", KeepUploadsDays) })
        {
            if (days is not int kept || kept <= 0)
            {
                continue;
            }

            foreach (var state in new[] { "SUCCEEDED", "ERRORED", "CANCELLED", "FAILED" })
            {
                environment[$"SLSKD_RETENTION_{direction}_{state}"] = Number(kept * minutesPerDay);
            }
        }

        if (KeepSearchesDays is int searches && searches > 0)
        {
            environment["SLSKD_RETENTION_SEARCH"] = Number(searches * minutesPerDay);
        }

        // a list in one variable, separated by semicolons, as the server reads it
        var rooms = Rooms.Select(room => room.Trim()).Where(room => room.Length > 0 && !room.Contains(';')).ToList();
        if (rooms.Count > 0)
        {
            environment["SLSKD_ROOMS"] = string.Join(';', rooms);
        }

        return environment;
    }

    /// <summary>
    ///     The settings Settings shows that the server has otherwise, with the value it has: those <c>slskd.yml</c>
    ///     (or anything else above the environment) overrides, which win over what Settings sent. Read from the
    ///     server's current options (<c>GET /api/v0/options</c>), keyed by the setting's name in Settings. As the
    ///     Mac's <c>overridden(by:)</c>.
    /// </summary>
    public Dictionary<string, string> Overridden(JsonElement options)
    {
        JsonElement? Value(string path)
        {
            var at = options;
            foreach (var part in path.Split('.'))
            {
                if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(part, out at))
                {
                    return null;
                }
            }

            return at;
        }

        int? Whole(string path) => Value(path) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;

        const int unlimited = int.MaxValue;
        const int minutesPerDay = 24 * 60;
        var differ = new Dictionary<string, string>();

        void Compare(string name, string path, int shown)
        {
            if (Whole(path) is int actual && actual != shown)
            {
                differ[name] = actual == unlimited ? "no limit" : actual.ToString(CultureInfo.InvariantCulture);
            }
        }

        void CompareSwitch(string name, string path, bool shown)
        {
            if (Value(path) is { ValueKind: JsonValueKind.True or JsonValueKind.False } value && value.GetBoolean() != shown)
            {
                differ[name] = value.GetBoolean() ? "on" : "off";
            }
        }

        Compare("uploadSlots", "transfers.upload.slots", UploadSlots ?? 10);
        Compare("uploadSpeedLimit", "transfers.upload.speedLimit", UploadSpeedLimit ?? unlimited);
        Compare("downloadSpeedLimit", "transfers.download.speedLimit", DownloadSpeedLimit ?? unlimited);
        Compare("downloadSlots", "transfers.download.slots", DownloadSlots ?? unlimited);
        CompareSwitch("deleteFileOnRemoval", "transfers.download.deleteFileOnRemoval", DeleteFileOnRemoval);
        Compare("downloadRetries", "transfers.download.retry.attempts", DownloadRetries ?? 3);
        CompareSwitch("writeBpm", "player.analysis.builtin.writeBpm", WriteBpm);
        CompareSwitch("recallLastPhrase", "searches.recallLastPhrase", RecallLastPhrase);
        CompareSwitch("helpOthersSearch", "soulseek.distributedNetwork.disableChildren", !HelpOthersSearch);
        CompareSwitch("conversionEnabled", "transfers.conversion.enabled", Conversion.Enabled);
        if (Conversion.Enabled)
        {
            CompareSwitch("conversionOnCompletion", "transfers.conversion.onCompletion", Conversion.OnCompletion);
        }

        // the rules the server converts by, as it reads them: a list in slskd.yml wins over the ones Settings sends.
        // Compared by what they do, so the order of the rules or of the types in one does not count
        if (Conversion.Enabled && Conversion.Target == ConversionSettings.Custom
            && Value("transfers.conversion.rulesInEffect") is { ValueKind: JsonValueKind.Array } inEffect)
        {
            var theirs = inEffect.EnumerateArray().Select(ConversionRule.FromServer).OfType<ConversionRule>().ToList();
            if (!theirs.Select(rule => rule.Line).ToHashSet().SetEquals(Conversion.SentRules.Select(rule => rule.Line)))
            {
                differ["conversionRules"] = theirs.Count == 0 ? "no rules" : string.Join("; ", theirs.Select(rule => rule.Summary));
            }
        }

        if (ProfileDescription is not null
            && Value("soulseek.description") is { ValueKind: JsonValueKind.String } description
            && description.GetString() != ProfileDescription)
        {
            differ["profileDescription"] = description.GetString()!;
        }

        if (Value("searches.defaultFilter") is { ValueKind: JsonValueKind.String } filter
            && filter.GetString() != (SearchDefaultFilter ?? PresetSearchFilter))
        {
            differ["searchDefaultFilter"] = filter.GetString() is { Length: > 0 } text ? text : "no filter";
        }

        // how long lists keep their entries: minutes on the server, days here, and none for until removed
        void CompareDays(string name, string path, int? shown)
        {
            var actual = Whole(path);
            if (actual != (shown is int days ? days * minutesPerDay : null))
            {
                differ[name] = actual is int minutes
                    ? minutes % minutesPerDay == 0
                        ? string.Create(CultureInfo.InvariantCulture, $"{minutes / minutesPerDay} days")
                        : string.Create(CultureInfo.InvariantCulture, $"{minutes} minutes")
                    : "until removed";
            }
        }

        CompareDays("keepDownloadsDays", "retention.transfers.download.succeeded", KeepDownloadsDays);
        CompareDays("keepUploadsDays", "retention.transfers.upload.succeeded", KeepUploadsDays);
        CompareDays("keepSearchesDays", "retention.search", KeepSearchesDays);

        if (Value("rooms") is { ValueKind: JsonValueKind.Array } rooms)
        {
            var actual = rooms.EnumerateArray().Where(room => room.ValueKind == JsonValueKind.String).Select(room => room.GetString()!).ToList();
            if (!actual.ToHashSet().SetEquals(Rooms))
            {
                differ["rooms"] = actual.Count == 0 ? "none" : string.Join(", ", actual);
            }
        }

        return differ;
    }

    /// <summary>
    ///     The settings as Settings' form leaves them, tidied the way the Mac's form does before it saves: a choice at
    ///     the server's default is not kept as a choice (so the server's own configuration still has the say), a limit
    ///     is at least 1, the profile's text is trimmed, and the downloads folder is kept only when it is not
    ///     <paramref name="defaultDownloads"/>.
    /// </summary>
    public DesktopSettings Tidied(string defaultDownloads)
    {
        var tidy = Copy();

        if (string.IsNullOrWhiteSpace(tidy.DownloadsFolder)
            || string.Equals(WindowsPath.Normalize(tidy.DownloadsFolder), WindowsPath.Normalize(defaultDownloads), StringComparison.OrdinalIgnoreCase))
        {
            tidy.DownloadsFolder = null;
        }

        tidy.UploadSlots = tidy.UploadSlots is null or 10 ? null : Math.Clamp(tidy.UploadSlots.Value, 1, 30);
        tidy.UploadSpeedLimit = tidy.UploadSpeedLimit is int up ? Math.Max(up, 1) : null;
        tidy.DownloadSpeedLimit = tidy.DownloadSpeedLimit is int down ? Math.Max(down, 1) : null;
        tidy.DownloadSlots = tidy.DownloadSlots is int slots ? Math.Max(slots, 1) : null;
        tidy.DownloadRetries = tidy.DownloadRetries is null or 3 ? null : Math.Clamp(tidy.DownloadRetries.Value, 1, 10);

        var description = tidy.ProfileDescription?.Trim();
        tidy.ProfileDescription = string.IsNullOrEmpty(description) ? null : description;

        // the preset's filter is no choice, so the preset keeps the say; empty is kept, as no filter
        var filter = tidy.SearchDefaultFilter?.Trim();
        tidy.SearchDefaultFilter = filter == PresetSearchFilter ? null : filter;
        tidy.Shares = [.. tidy.Shares.Where(folder => !string.IsNullOrWhiteSpace(folder))];
        return tidy;
    }

    /// <summary>
    ///     Whether these and <paramref name="other"/> are the same settings, as saved. A conversion rule's
    ///     <see cref="ConversionRule.Id"/> does not count: it is not saved.
    /// </summary>
    public bool SameAs(DesktopSettings other) => ToJson() == other.ToJson();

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
        settings.Rooms ??= [];
        settings.Conversion ??= new ConversionSettings();
        settings.Conversion.Settle();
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
    ///     app says so: starting over would lose the account and every choice in it.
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
