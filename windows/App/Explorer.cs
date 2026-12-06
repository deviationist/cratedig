// <copyright file="Explorer.cs" company="Robert S.">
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
using System.ComponentModel;
using System.Diagnostics;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>Explorer, the browser and the mail app: where the window sends what it does not open itself.</summary>
internal static class Explorer
{
    /// <summary>
    ///     A web or e-mail address, in the default browser or mail app. Only those: the address comes from the page, and
    ///     anything else could name a program to run.
    /// </summary>
    public static void OpenOutside(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto"))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception e)
        {
            ShellLog.Write($"could not open an address outside: {e.Message}");
        }
    }

    /// <summary>
    ///     Show in folder: the file selected in Explorer, or the folder alone when the file has gone. Only ever shown,
    ///     never opened: a path that names a program starts nothing.
    /// </summary>
    public static void Show(FolderTarget target)
    {
        switch (target)
        {
            case FolderTarget.Select select:
                Select(select.Path);
                break;
            case FolderTarget.Open open:
                try
                {
                    // the "explore" verb belongs to folders: a path that is not one opens nothing
                    Process.Start(new ProcessStartInfo(open.Path) { UseShellExecute = true, Verb = "explore" })?.Dispose();
                }
                catch (Win32Exception e)
                {
                    ShellLog.Write($"could not show a folder: {e.Message}");
                }

                break;
        }
    }

    /// <summary>A file or folder selected in the folder it is in, in an Explorer window.</summary>
    public static void Select(string path)
    {
        if (Native.SHParseDisplayName(path, IntPtr.Zero, out var item, 0, out _) != 0 || item == IntPtr.Zero)
        {
            ShellLog.Write("could not find a file to show in its folder");
            return;
        }

        try
        {
            _ = Native.SHOpenFolderAndSelectItems(item, 0, null, 0);
        }
        finally
        {
            Native.ILFree(item);
        }
    }
}
