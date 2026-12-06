// <copyright file="Tray.cs" company="Robert S.">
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
using System.Drawing;
using System.Windows.Forms;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     The notification area icon, Windows' equivalent of the Mac's menu bar item: a click opens the window, and its
///     menu has the status line, Open and Quit. Windows 11 puts a new icon in the overflow at first.
/// </summary>
internal sealed class Tray : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly ToolStripMenuItem status = new("Starting…") { Enabled = false };
    private int unread;

    public Tray(Action open, Action quit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());

        var openItem = new ToolStripMenuItem("Open cratedig", null, (_, _) => open());
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        menu.Items.Add(openItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit cratedig", null, (_, _) => quit()));

        using var stream = AppIcon.Open();
        icon = new NotifyIcon
        {
            Icon = new Icon(stream, SystemInformation.SmallIconSize),
            Text = "cratedig",
            ContextMenuStrip = menu,
            Visible = true,
        };

        icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                open();
            }
        };
    }

    /// <summary>The menu's first line and the icon's tooltip.</summary>
    public string Status
    {
        get => status.Text ?? string.Empty;
        set
        {
            status.Text = value;
            icon.Text = TaskbarBadge.Tooltip(value, unread);
        }
    }

    /// <summary>
    ///     Private messages not yet read, in the icon's tooltip: the taskbar button's number shows only while the
    ///     window has a button.
    /// </summary>
    public int Unread
    {
        get => unread;
        set
        {
            if (unread != value)
            {
                unread = value;
                icon.Text = TaskbarBadge.Tooltip(Status, unread);
            }
        }
    }

    /// <summary>A note from the icon, where a toast cannot say it: Soulseek signed the app out while its window is closed.</summary>
    public void Note(string title, string text) => icon.ShowBalloonTip(10_000, title, text, ToolTipIcon.Info);

    public void Dispose()
    {
        icon.Visible = false;
        icon.ContextMenuStrip?.Dispose();
        icon.Dispose();
    }
}
