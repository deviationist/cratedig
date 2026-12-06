// <copyright file="NotificationsAllowed.cs" company="Robert S.">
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

namespace Cratedig.Desktop;

/// <summary>
///     Whether Windows lets the app's toasts through, worked out from what the user's own switches say. An app with
///     no package identity cannot rely on <c>ToastNotifier.Setting</c>: measured on Windows 11, reading it fails
///     although toasts under the same identity show. So the switches are read where Windows keeps them, and
///     <c>Setting</c> is taken only where it can be read, as a second opinion.
/// </summary>
public static class NotificationsAllowed
{
    /// <summary>Toasts show.</summary>
    public const string Enabled = "Enabled";

    /// <summary>The user switched cratedig's notifications off, in Settings, System, Notifications.</summary>
    public const string DisabledForUser = "DisabledForUser";

    /// <summary>The user switched every app's notifications off.</summary>
    public const string DisabledForApplication = "DisabledForApplication";

    /// <summary>
    ///     Windows' word for where the app's toasts stand.
    /// </summary>
    /// <param name="toastEnabled">
    ///     <c>HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications</c>, <c>ToastEnabled</c>: 0 means every
    ///     app's toasts are off. Null where the value is not there.
    /// </param>
    /// <param name="appEnabled">
    ///     <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\&lt;id&gt;</c>, <c>Enabled</c>: 0 means
    ///     the user switched the app off. The key appears once Windows has shown one of the app's toasts. Null where the
    ///     value is not there.
    /// </param>
    /// <param name="setting">What <c>ToastNotifier.Setting</c> said, or null where it could not be read.</param>
    /// <returns>
    ///     <see cref="Enabled"/> unless a switch says otherwise: a value that is missing means allowed, as a new app
    ///     is until the user switches it off. A <paramref name="setting"/> that was read and says no is believed.
    /// </returns>
    public static string Decide(int? toastEnabled, int? appEnabled, string? setting)
    {
        if (toastEnabled == 0)
        {
            return DisabledForApplication;
        }

        if (appEnabled == 0)
        {
            return DisabledForUser;
        }

        return string.IsNullOrEmpty(setting) ? Enabled : setting;
    }

    /// <summary>Whether <paramref name="decided"/> means toasts show: only <see cref="Enabled"/> is yes.</summary>
    public static bool Allows(string decided) => decided == Enabled;
}
