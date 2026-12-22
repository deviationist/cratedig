// <copyright file="AppShell.Integration.cs" company="Robert S.">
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
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     The app's place on the desktop (docs/plans/windows-app.md, W7): toasts, the unread count on the taskbar button,
///     the PC kept awake while files transfer, a download dragged out, and the page's file pickers. As the Mac's
///     AppDelegate.swift does with <c>Notifier</c>, <c>DockBadge</c>, <c>KeepAwake</c> and <c>FileDrag</c>.
/// </summary>
internal sealed partial class AppShell
{
    private readonly DragGuard dragGuard = new();
    private readonly KeepAwake keepAwake = new();
    private Toasts toasts = null!;
    private Notifier notifier = null!;
    private string? lastRefusal;
    private bool? toldAllowed;
    private int unread;

    /// <summary>Once the window and the notification area icon are there: the app's name for toasts, and what sends them.</summary>
    private void StartIntegration()
    {
        Toasts.Register(Path.Combine(paths.Home, "cratedig.png"));
        toasts = new Toasts(Dispatcher, OpenFromNotification);
        notifier = new Notifier(toasts, () => window.IsLookedAt, () => SteadyClock.App.Now);
    }

    /// <summary>On Quit: the PC may sleep again, and no toast is left behind that nothing would answer.</summary>
    private void StopIntegration()
    {
        keepAwake.Dispose();
        toasts?.Clear();
    }

    /// <summary>
    ///     Each round of the status: the PC stays awake while a file is in progress, and only then; and what finished
    ///     and what arrived since the last round becomes a notification.
    /// </summary>
    private async Task WatchTransfersAsync(ServerController running, ServerStatus? status)
    {
        var transfers = await running.Api.TransfersAsync();
        if (quitting)
        {
            return;
        }

        keepAwake.Hold(KeepAwakeRule.Moving(transfers));

        if (status is not null)
        {
            notifier.Read(new NotificationReading(Notifications.FinishedDownloads(transfers), status.UnreadByUser));
        }
    }

    /// <summary>
    ///     Each status: the unread count on the taskbar button and in the icon's tooltip; and a refusal that happens
    ///     while nobody is looking is a notification or, where Windows has those off, the taskbar button flashes, or
    ///     the icon says so when the window is closed. Once per refusal.
    /// </summary>
    private void NoteStatus(ServerController running, ServerStatus status)
    {
        unread = status.UnreadMessages;
        Badge.Show(window, unread);
        tray.Unread = unread;

        var name = status.Username ?? running.Settings.SoulseekUsername ?? string.Empty;
        var signedOut = Notifications.SignedOut(running.Settings.HasAccount, status.Refusal, lastRefusal, name);
        lastRefusal = status.Refusal;

        if (signedOut is null || notifier.Send(signedOut) || window.IsLookedAt)
        {
            return;
        }

        if (window.IsVisible)
        {
            Badge.Flash(window);
        }
        else
        {
            tray.Note(signedOut.Title, signedOut.Body ?? string.Empty);
        }
    }

    /// <summary>What a clicked notification is about: a section of the page, in the window, or the window as it was.</summary>
    private void OpenFromNotification(string target)
    {
        // the account's own page comes with Settings (W5); until then the window, whose banner says what to do
        if (target.Length > 0 && target != Note.AccountSettings)
        {
            // first: with the window closed there is no page, and the one it opens goes straight there
            window.OpenSection(target);
        }

        ShowMainWindow();
    }

    /// <summary>The first time the window is closed with the app still running: once, where to find it.</summary>
    private void SayStillRunning() => notifier.Send(new Note.StillRunning());

    /// <summary>Whether files dropped on the page are a download's own drag coming back, which is not a drop to convert.</summary>
    private bool IsOwnDrag(System.Collections.Generic.IReadOnlyList<string> files)
    {
        if (!dragGuard.Refuses(files, SteadyClock.App.Now))
        {
            return false;
        }

        ShellLog.Write("a download dragged out came back as a drop: not taken");
        return true;
    }

    /// <summary>The page's requests that this part takes.</summary>
    private void IntegrationAsked(PageRequest request)
    {
        switch (request)
        {
            // the pickers and the drag run their own message loops: started after the page's message has been
            // answered, not from inside it
            case PageRequest.DragFile drag:
                _ = Dispatcher.InvokeAsync(() => DragOut(drag.Path));
                break;
            case PageRequest.ChooseFiles:
                _ = Dispatcher.InvokeAsync(ChooseFiles);
                break;
            case PageRequest.ChooseFolder:
                _ = Dispatcher.InvokeAsync(ChooseFolderAsync);
                break;
            case PageRequest.ConversionsEnded { Id: null } ended:
                notifier.Send(ended.Note);
                break;
            case PageRequest.ConversionsEnded ended:
                AnswerPage(ended.Id!, notifier.SendForPage(ended.Note));
                break;
            case PageRequest.Notify notify:
                AnswerPage(notify.Id, notifier.SendForPage(notify.Note));
                break;
            case PageRequest.NotificationsAsked:
                toldAllowed = notifier.Allowed;
                window.TellNotificationsAllowed(toldAllowed.Value);
                break;
        }
    }

    /// <summary>
    ///     The folder for the copies of files that are not downloads, chosen in the picker: registered with the server,
    ///     which takes no folder for them the page names alone, then handed to the page.
    /// </summary>
    private async Task ChooseFolderAsync()
    {
        var chosen = window.HasPage && !quitting ? Pickers.FolderForCopies(window) : null;

        if (chosen is not null && server is { } running && !await running.Api.RegisterFolderForCopiesAsync(chosen))
        {
            ShellLog.Write($"the server did not take {chosen} as the folder for the copies");
        }

        window.FolderChosen(chosen);
    }

    /// <summary>
    ///     Tells the page whether its notification went out; and, when Windows' answer has changed since the page was
    ///     told (the user switched the app's notifications off, or on again), that too.
    /// </summary>
    private void AnswerPage(string id, bool sent)
    {
        var allowed = notifier.Allowed;
        if (toldAllowed != allowed)
        {
            toldAllowed = allowed;
            window.TellNotificationsAllowed(allowed);
        }

        window.TellNotified(id, sent);
    }

    /// <summary>A press on a download's name: its file dragged out, where it is one inside the downloads folder.</summary>
    private void DragOut(string asked)
    {
        if (server is null || quitting)
        {
            return;
        }

        if (FileDrag.For(asked, server.Downloads, File.Exists, Shell.DragOut.LinkTarget) is not { } file)
        {
            ShellLog.Write("a drag was asked for something that is not a file in the downloads folder: not started");
            return;
        }

        window.DragFileOut(file, asked, dragGuard);
    }

    /// <summary>The page's Choose Files: files to convert, chosen in Windows' picker, then as files dropped are.</summary>
    private void ChooseFiles()
    {
        if (!window.HasPage || quitting)
        {
            return;
        }

        var chosen = Pickers.FilesToConvert(window);
        if (chosen.Count > 0)
        {
            Convert(DroppedFiles.Taken(chosen, path => File.Exists(path) || Directory.Exists(path)));
        }
    }

    /// <summary>
    ///     <c>POST /notify</c> for the debug bridge, <c>downloads</c>, <c>message</c>, <c>signedout</c> or <c>running</c>
    ///     as the body: a notification of that kind sent as if it had happened (so not while the window is looked at),
    ///     and what Windows says about the app's notifications.
    /// </summary>
    private JsonObject DebugNotify(string body)
    {
        Note note = body switch
        {
            _ when body.StartsWith("message", StringComparison.Ordinal) => new Note.Messages(["cratedig"], 1),
            _ when body.StartsWith("signedout", StringComparison.Ordinal) => new Note.SignedOut("A test of the notification."),
            _ when body.StartsWith("running", StringComparison.Ordinal) => new Note.StillRunning(),
            _ => new Note.DownloadsFinished(1),
        };

        var description = DescribeDesktop();
        description["sent"] = notifier.Send(note);
        return description;
    }

    /// <summary><c>GET /desktop</c> for the debug bridge: where the app stands with Windows.</summary>
    private JsonObject DescribeDesktop() => new()
    {
        ["appId"] = AppIdentity.AppUserModelId,
        ["notifications"] = toasts.Setting,
        ["toastsRemembered"] = toasts.Remembered,
        ["lookedAt"] = window.IsLookedAt,
        ["keepingAwake"] = keepAwake.IsHolding,
        ["unread"] = unread,
        ["dragging"] = dragGuard.Dragging,
    };
}
