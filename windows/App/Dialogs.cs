// <copyright file="Dialogs.cs" company="Robert S.">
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
using System.Linq;
using System.Windows.Forms;

namespace Cratedig.Shell;

/// <summary>The shell's questions and messages, as Windows' own task dialogs.</summary>
internal static class Dialogs
{
    /// <summary>
    ///     Asks <paramref name="heading"/>, with <paramref name="text"/> below it and <paramref name="buttons"/> to
    ///     answer with: the index of the one chosen, or -1 where the dialog was closed.
    /// </summary>
    public static int Ask(IntPtr owner, string heading, string text, params string[] buttons)
    {
        var page = new TaskDialogPage
        {
            Caption = "cratedig",
            Heading = heading,
            Text = text,
            AllowCancel = true,
        };

        var choices = buttons.Select(label => new TaskDialogButton(label)).ToList();
        foreach (var choice in choices)
        {
            page.Buttons.Add(choice);
        }

        var answer = owner == IntPtr.Zero
            ? TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen)
            : TaskDialog.ShowDialog(owner, page, TaskDialogStartupLocation.CenterOwner);
        return choices.IndexOf(answer as TaskDialogButton ?? TaskDialogButton.Cancel);
    }

    /// <summary>Says <paramref name="heading"/> and <paramref name="text"/>, with OK.</summary>
    public static void Tell(IntPtr owner, string heading, string text) => Ask(owner, heading, text, "OK");
}
