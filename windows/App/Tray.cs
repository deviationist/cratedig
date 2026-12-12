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
///     menu has the status line, Open, Settings, Network, Check for Updates (an installed copy) and Quit. Windows 11
///     puts a new icon in the overflow at first.
/// </summary>
internal sealed class Tray : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly ToolStripMenuItem status = new("Starting…") { Enabled = false };
    private int unread;
    private readonly ToolStripMenuItem router = new(string.Empty) { Enabled = false, Visible = false };
    private readonly ToolStripMenuItem firewall = new(string.Empty) { Enabled = false, Visible = false };
    private readonly ToolStripMenuItem updates;

    public Tray(Action open, Action quit, Action? settings = null)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(status);
        menu.Items.Add(router);
        menu.Items.Add(firewall);
        menu.Items.Add(new ToolStripSeparator());

        var openItem = new ToolStripMenuItem("Open cratedig", null, (_, _) => open());
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        menu.Items.Add(openItem);
        if (settings is not null)
        {
            menu.Items.Add(new ToolStripMenuItem("Settings\u2026", null, (_, _) => settings()));
        }

        menu.Items.Add(new ToolStripMenuItem("Network…", null, (_, _) => NetworkClicked?.Invoke()));
        updates = new ToolStripMenuItem("Check for Updates…", null, (_, _) => CheckForUpdatesClicked?.Invoke()) { Visible = false };
        menu.Items.Add(updates);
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

    /// <summary>The router port's line under the status, as the Mac's menu has it; hidden when null.</summary>
    public string? RouterLine
    {
        set => Line(router, value);
    }

    /// <summary>Windows Firewall's line under the router's; hidden when null.</summary>
    public string? FirewallLine
    {
        set => Line(firewall, value);
    }

    /// <summary>"Network…" in the menu: whether others can connect, and the firewall's fix.</summary>
    public Action? NetworkClicked { get; set; }

    /// <summary>"Check for Updates…" in the menu, shown only where it is set: an installed copy (Updater.cs).</summary>
    public Action? CheckForUpdatesClicked
    {
        get => checkForUpdates;
        set
        {
            checkForUpdates = value;
            updates.Visible = value is not null;
        }
    }

    private Action? checkForUpdates;

    private static void Line(ToolStripMenuItem item, string? text)
    {
        item.Text = text ?? string.Empty;
        item.Visible = text is not null;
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
