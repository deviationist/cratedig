// <copyright file="Toasts.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cratedig.Desktop;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Cratedig.Shell;

/// <summary>
///     Windows' toast notifications, through the WinRT API the target framework brings: no package. The app has no
///     package identity, so every call names its AppUserModelID (<see cref="AppIdentity.AppUserModelId"/>), the same
///     value the process, the Start menu shortcut and the registry carry. What becomes a toast, and when, is
///     <see cref="Notifier"/>'s to say; this shows one, hears a click on it, and says whether Windows lets them through.
/// </summary>
internal sealed class Toasts : IToasts
{
    /// <summary>The most toasts remembered for a click: older ones still show, and a click on one opens the window as it was.</summary>
    private const int MostRemembered = 40;

    private readonly Dispatcher dispatcher;
    private readonly Action<string> open;
    private readonly Dictionary<string, Shown> shown = [];
    private ToastNotifier? notifier;
    private int next;
    private bool settingUnreadable;

    /// <param name="dispatcher">The UI thread's: Windows raises a toast's events on threads of its own.</param>
    /// <param name="open">Opens what a clicked toast is about (<see cref="Note.Opens"/>).</param>
    public Toasts(Dispatcher dispatcher, Action<string> open)
    {
        this.dispatcher = dispatcher;
        this.open = open;
    }

    /// <summary>
    ///     Windows' word for whether the app's toasts show (<c>Enabled</c>, <c>DisabledForUser</c>,
    ///     <c>DisabledForApplication</c>), from the user's switches in the registry (<see cref="NotificationsAllowed"/>).
    ///     Read each time: it changes in Windows' settings at any moment.
    /// </summary>
    public string Setting
        => NotificationsAllowed.Decide(
            Switch(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled"),
            Switch($@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\{AppIdentity.AppUserModelId}", "Enabled"),
            NotifierSetting());

    /// <summary>Whether Windows lets the app's toasts through: only <c>Enabled</c> is yes.</summary>
    public bool Allowed => NotificationsAllowed.Allows(Setting);

    /// <summary>
    ///     What the notifier itself says, or null where it cannot be asked: measured on Windows 11, it cannot for an
    ///     app without a package identity, although its toasts show. The reason is logged once, not at every look.
    /// </summary>
    private string? NotifierSetting()
    {
        if (settingUnreadable)
        {
            return null;
        }

        try
        {
            return Notifier.Setting.ToString();
        }
        catch (Exception e)
        {
            // WinRT fails as COM does, with whatever HRESULT the notification platform has
            settingUnreadable = true;
            ShellLog.Write($"the notifier does not say whether notifications are on (0x{e.HResult:X8} {e.Message}); the user's switches in the registry decide");
            return null;
        }
    }

    /// <summary>One of the user's switches: its number, or null where it is not there or cannot be read.</summary>
    private static int? Switch(string key, string name)
    {
        try
        {
            using var opened = Registry.CurrentUser.OpenSubKey(key);
            return opened?.GetValue(name) is int value ? value : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>How many toasts are remembered for a click, for the debug bridge.</summary>
    public int Remembered => shown.Count;

    private ToastNotifier Notifier => notifier ??= ToastNotificationManager.CreateToastNotifier(AppIdentity.AppUserModelId);

    /// <summary>
    ///     Tells Windows that this process is the app, before it has any window: its taskbar button, and its toasts,
    ///     then belong to the same identity as the installed shortcut. A build run from a folder has no installer to
    ///     do it.
    /// </summary>
    public static void Identify()
    {
        var result = SetCurrentProcessExplicitAppUserModelID(AppIdentity.AppUserModelId);
        if (result != 0)
        {
            ShellLog.Write($"the app's identity could not be set: 0x{result:X8}");
        }
    }

    /// <summary>
    ///     Gives the identity its name and icon for toasts (<c>HKCU\Software\Classes\AppUserModelId\&lt;id&gt;</c>), at
    ///     each start: with it, toasts show from a build that has no Start menu shortcut too.
    /// </summary>
    /// <param name="iconFile">Where the icon is kept as a PNG, which is what Windows reads for a toast.</param>
    public static void Register(string iconFile)
    {
        try
        {
            using (var stream = AppIcon.Open())
            {
                var largest = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                    .Frames.OrderByDescending(frame => frame.PixelWidth).First();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(largest));

                Directory.CreateDirectory(Path.GetDirectoryName(iconFile)!);
                using var file = File.Create(iconFile);
                encoder.Save(file);
            }

            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppIdentity.AppUserModelId}");
            key.SetValue("DisplayName", AppIdentity.DisplayName);
            key.SetValue("IconUri", iconFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or InvalidOperationException)
        {
            ShellLog.Write($"the app's name for notifications could not be kept: {e.Message}");
        }
    }

    /// <summary>Shows <paramref name="note"/> as a toast, remembered until it is clicked or dismissed.</summary>
    public void Show(Note note)
    {
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(ToastContent.Xml(note));

            var tag = $"n{++next}";
            var toast = new ToastNotification(xml) { Tag = tag, Group = note.Thread };
            toast.Activated += (_, _) => dispatcher.InvokeAsync(() => Clicked(tag));
            toast.Dismissed += (_, e) =>
            {
                var reason = e.Reason;
                dispatcher.InvokeAsync(() => Dismissed(tag, reason));
            };
            toast.Failed += (_, e) =>
            {
                var error = e.ErrorCode?.Message;
                dispatcher.InvokeAsync(() =>
                {
                    shown.Remove(tag);
                    ShellLog.Write($"a notification failed: {error}");
                });
            };

            // the toast itself is kept, or its events would go with it when it is collected
            shown[tag] = new Shown(toast, note.Opens, note.Thread, next);
            foreach (var old in shown.Where(entry => entry.Value.Order <= next - MostRemembered).Select(entry => entry.Key).ToList())
            {
                shown.Remove(old);
            }

            Notifier.Show(toast);
            ShellLog.Write($"notification sent: {note.Thread}");
        }
        catch (Exception e)
        {
            // as Setting: the notification platform fails in ways it does not list, and a toast is never worth a crash
            ShellLog.Write($"a notification could not be sent: {e.Message}");
        }
    }

    /// <summary>Takes every toast of the app's out of the notification centre: on Quit, so none is left that nothing answers.</summary>
    public void Clear()
    {
        shown.Clear();
        try
        {
            ToastNotificationManager.History.Clear(AppIdentity.AppUserModelId);
        }
        catch (Exception e)
        {
            ShellLog.Write($"notifications could not be cleared: {e.Message}");
        }
    }

    /// <summary>A click: the window opens at what the toast is about, and the others of its kind go, now seen there.</summary>
    private void Clicked(string tag)
    {
        if (!shown.Remove(tag, out var clicked))
        {
            return;
        }

        foreach (var same in shown.Where(entry => entry.Value.Group == clicked.Group).Select(entry => entry.Key).ToList())
        {
            shown.Remove(same);
        }

        try
        {
            ToastNotificationManager.History.RemoveGroup(clicked.Group, AppIdentity.AppUserModelId);
        }
        catch (Exception e)
        {
            ShellLog.Write($"notifications could not be removed: {e.Message}");
        }

        open(clicked.Opens);
    }

    /// <summary>
    ///     A toast went from the screen. One the user closed is done with; one that timed out waits in the
    ///     notification centre, where it may still be clicked, so it stays remembered.
    /// </summary>
    private void Dismissed(string tag, ToastDismissalReason reason)
    {
        if (reason != ToastDismissalReason.TimedOut)
        {
            shown.Remove(tag);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    private sealed record Shown(ToastNotification Toast, string Opens, string Group, int Order);
}
