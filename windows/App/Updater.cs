// <copyright file="Updater.cs" company="Robert S.">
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
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cratedig.Desktop;
using Velopack;
using Velopack.Sources;

namespace Cratedig.Shell;

/// <summary>
///     Updates for the installed app, through Velopack (docs/plans/windows-app.md, <i>Installer and updates</i>). As
///     the Mac's Updater.swift does with Sparkle: once a day on its own, unless Settings turned that off, and whenever
///     Check for Updates… is chosen in the notification area's menu; it never installs without asking. The dialog
///     Sparkle draws on the Mac is drawn here: Install and Restart, Later, Skip This Version.
/// </summary>
/// <remarks>
///     Installing downloads the update (a delta package where there is one), stops the server as Quit does, and
///     leaves the rest to Velopack's <c>Update.exe</c>, which waits for the app to exit, replaces <c>current\</c> and
///     starts it again. A copy run from a folder (a zip, the smoke run) has no updater, and nor does one whose
///     <c>CRATEDIG_UPDATE_FEED</c> names nothing usable: a mistyped test feed never falls back to the real one.
/// </remarks>
internal sealed class Updater : IDisposable
{
    private readonly UpdateManager manager;
    private readonly Dispatcher dispatcher;
    private readonly string settingsFile;
    private readonly Func<IntPtr> owner;
    private readonly Action<Action> quitThen;
    private readonly Action<Action<DesktopSettings>> remembered;
    private readonly DispatcherTimer timer;
    private bool busy;

    private Updater(
        UpdateManager manager,
        UpdateFeed feed,
        Dispatcher dispatcher,
        string settingsFile,
        Func<IntPtr> owner,
        Action<Action> quitThen,
        Action<Action<DesktopSettings>> remembered)
    {
        this.manager = manager;
        Feed = feed;
        this.dispatcher = dispatcher;
        this.settingsFile = settingsFile;
        this.owner = owner;
        this.quitThen = quitThen;
        this.remembered = remembered;

        // the first look a minute after the start, so that it never slows the start down; then each hour, whether a
        // day has passed since the last look (kept in desktop.json, so that a day is counted across restarts)
        timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(1);
            _ = LookAsync(asked: false);
        };
    }

    /// <summary>Where updates come from.</summary>
    public UpdateFeed Feed { get; }

    /// <summary>The version installed, as Velopack has it.</summary>
    public string Installed => manager.CurrentVersion?.ToString() ?? "?";

    /// <summary>The newer version the last look found, if any.</summary>
    public string? Found { get; private set; }

    /// <summary>What went wrong the last time, if anything.</summary>
    public string? Failure { get; private set; }

    /// <summary>
    ///     The updater for this copy, or null where it has none: one not installed by Velopack's Setup.exe, or one
    ///     whose <c>CRATEDIG_UPDATE_FEED</c> names nothing usable.
    /// </summary>
    /// <param name="dispatcher">The UI's dispatcher.</param>
    /// <param name="settingsFile"><c>desktop.json</c>, where the choices about updates are kept.</param>
    /// <param name="owner">The window a dialog belongs to, or none.</param>
    /// <param name="quitThen">Quits the app as Quit does, and runs what it is given once the server has stopped.</param>
    /// <param name="remembered">A change to the settings this kept in the file, for the app's own copy of them.</param>
    public static Updater? Create(
        Dispatcher dispatcher,
        string settingsFile,
        Func<IntPtr> owner,
        Action<Action> quitThen,
        Action<Action<DesktopSettings>> remembered)
    {
        if (!Program.Installed())
        {
            return null;
        }

        var feed = UpdateFeed.From(Environment.GetEnvironmentVariable(UpdateFeed.Variable));
        if (feed is null)
        {
            ShellLog.Write($"updates: {UpdateFeed.Variable} names neither an address nor a folder with its drive, so there are none");
            return null;
        }

        IUpdateSource source = feed.Kind switch
        {
            UpdateFeedKind.Folder => new SimpleFileSource(new DirectoryInfo(feed.Location)),
            UpdateFeedKind.Web => new SimpleWebSource(feed.Location),
            _ => new GithubSource(feed.Location, accessToken: null, prerelease: false),
        };

        try
        {
            var manager = new UpdateManager(source);
            if (!manager.IsInstalled)
            {
                return null;
            }

            ShellLog.Write($"updates: {manager.CurrentVersion} installed, updates from {feed.Location}");
            return new Updater(manager, feed, dispatcher, settingsFile, owner, quitThen, remembered);
        }
        catch (InvalidOperationException e)
        {
            ShellLog.Write($"updates: none, {e.Message}");
            return null;
        }
    }

    /// <summary>Starts the looks on its own; whether each one looks is the settings' to say.</summary>
    public void Start() => timer.Start();

    /// <summary>
    ///     Looks for a newer version and offers it. <paramref name="asked"/>: Check for Updates… was chosen, so the
    ///     look happens whatever the settings say, a skipped version is offered too, and the answer is said even when
    ///     there is nothing new or the look failed.
    /// </summary>
    public async Task LookAsync(bool asked)
    {
        if (busy)
        {
            return;
        }

        var settings = DesktopSettings.Load(settingsFile);
        if (!asked && (settings is not { CheckForUpdates: true } || !UpdateSchedule.Due(settings.LastUpdateCheck, DateTimeOffset.Now)))
        {
            return;
        }

        busy = true;
        try
        {
            var update = await CheckAsync();
            if (update is null)
            {
                if (asked)
                {
                    if (Failure is { } failure)
                    {
                        Dialogs.Tell(owner(), "cratedig could not look for a new version", $"{failure}\n\nCheck the connection, and try again later.");
                    }
                    else
                    {
                        Dialogs.Tell(owner(), "You have the newest version", $"cratedig {Installed} is the newest version.");
                    }
                }

                return;
            }

            var version = update.TargetFullRelease.Version.ToString();
            if (!UpdateSchedule.Offer(version, settings?.SkippedVersion, asked))
            {
                ShellLog.Write($"updates: {version} is the one skipped");
                return;
            }

            await OfferAsync(update, version);
        }
        finally
        {
            busy = false;
        }
    }

    /// <summary>The newer version, or null where there is none or the look failed (<see cref="Failure"/> says why).</summary>
    private async Task<UpdateInfo?> CheckAsync()
    {
        try
        {
            var update = await Task.Run(manager.CheckForUpdatesAsync);
            Failure = null;
            Found = update?.TargetFullRelease.Version.ToString();
            Remember(settings => settings.LastUpdateCheck = DateTimeOffset.Now);
            ShellLog.Write(Found is null ? $"updates: {Installed} is the newest" : $"updates: {Found} found");
            return update;
        }
        catch (Exception e)
        {
            // whatever the feed or the network did: the next look is in an hour, and nothing else depends on this
            Failure = e.Message;
            ShellLog.Write($"updates: the look failed, {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    private async Task OfferAsync(UpdateInfo update, string version)
    {
        var notes = update.TargetFullRelease.NotesMarkdown?.Trim();
        var answer = Dialogs.AskWithDetails(
            owner(),
            $"cratedig {version} is available",
            $"You have {Installed}. To install it, cratedig stops for a moment and opens again.",
            string.IsNullOrEmpty(notes) ? null : notes,
            "Install and Restart",
            "Later",
            "Skip This Version");

        switch (answer)
        {
            case 0:
                await InstallAsync(update, version, interactive: true);
                break;
            case 2:
                Remember(settings => settings.SkippedVersion = version);
                ShellLog.Write($"updates: {version} skipped");
                break;
            default:
                // Later, or the dialog closed: offered again at the next day's look
                break;
        }
    }

    /// <summary>
    ///     Downloads <paramref name="update"/>, then quits and has Velopack install it and start the app again. With
    ///     <paramref name="interactive"/>, the download shows its progress and can be cancelled, and a failure is said.
    /// </summary>
    private async Task InstallAsync(UpdateInfo update, string version, bool interactive)
    {
        ShellLog.Write($"updates: downloading {version}");
        try
        {
            if (interactive)
            {
                var downloaded = Dialogs.Run(
                    owner(),
                    $"Downloading cratedig {version}…",
                    "cratedig keeps running while it downloads, and then opens again with the new version.",
                    (progress, cancel) => manager.DownloadUpdatesAsync(update, progress.Report, cancel));
                if (!downloaded)
                {
                    ShellLog.Write("updates: the download was cancelled");
                    return;
                }
            }
            else
            {
                await Task.Run(() => manager.DownloadUpdatesAsync(update));
            }
        }
        catch (Exception e)
        {
            Failure = e.Message;
            ShellLog.Write($"updates: the download failed, {e.GetType().Name}: {e.Message}");
            if (interactive)
            {
                Dialogs.Tell(owner(), $"cratedig could not download {version}", $"{e.Message}\n\nTry again later, from Check for Updates… in the menu of cratedig's icon.");
            }

            return;
        }

        ShellLog.Write($"updates: installing {version}");
        var target = update.TargetFullRelease;
        quitThen(() => manager.WaitExitThenApplyUpdates(target, silent: false, restart: true));
    }

    /// <summary>A change kept in desktop.json at once, as it is on disk, and in the app's own copy.</summary>
    private void Remember(Action<DesktopSettings> change)
    {
        dispatcher.Invoke(() =>
        {
            try
            {
                if (DesktopSettings.Load(settingsFile) is { } saved)
                {
                    change(saved);
                    saved.Save(settingsFile);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShellLog.Write($"updates: could not keep the choice, {e.Message}");
            }

            remembered(change);
        });
    }

    // ---- the debug bridge ----

    /// <summary>For the debug bridge's <c>GET /update</c>: where updates come from and what was found.</summary>
    public JsonObject Describe() => new()
    {
        ["feed"] = Feed.Location,
        ["kind"] = Feed.Kind.ToString().ToLowerInvariant(),
        ["installed"] = Installed,
        ["found"] = Found,
        ["failure"] = Failure,
        ["busy"] = busy,
    };

    /// <summary>
    ///     For the debug bridge's <c>POST /update</c>: <c>check</c> looks without offering anything; <c>install</c>
    ///     looks, and installs what it finds as Install and Restart does, without the dialogs, for the VM's scripted
    ///     run (bin/try-windows). The dialogs themselves are tried by hand.
    /// </summary>
    public async Task<JsonObject> DebugAsync(string what)
    {
        if (busy)
        {
            return new JsonObject { ["error"] = "a look or an install is under way" };
        }

        busy = true;
        try
        {
            var update = await CheckAsync();
            if (what == "install" && update is not null)
            {
                await InstallAsync(update, update.TargetFullRelease.Version.ToString(), interactive: false);
            }

            var answer = Describe();
            answer["installing"] = what == "install" && update is not null && Failure is null;
            return answer;
        }
        finally
        {
            busy = false;
        }
    }

    public void Dispose() => timer.Stop();
}
