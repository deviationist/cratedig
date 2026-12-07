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
using System.IO;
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
    ///     Show in folder: the file selected in Explorer, or, when the file has gone, the folder it was in, selected in
    ///     the folder that is in. Only ever shown, never opened: Explorer is handed an item to select, not a path to
    ///     run, so a path that names a program starts nothing, and a comma, an ampersand or spaces in a name need no
    ///     quoting (<c>explorer.exe /select,</c> splits on commas).
    /// </summary>
    /// <param name="target">What to show.</param>
    /// <param name="stopAt">
    ///     The downloads folder: where Explorer does not find a download (a path longer than its shell takes, say), the
    ///     folders above it are tried in turn, as far as this one.
    /// </param>
    public static void Show(FolderTarget target, string? stopAt = null)
    {
        foreach (var candidate in ShowInFolder.Candidates(target.Path, stopAt))
        {
            if (Select(candidate))
            {
                return;
            }
        }

        ShellLog.Write("could not find a file, or a folder above it, to show");
    }

    /// <summary>A file or folder selected in the folder it is in, in an Explorer window. False where Explorer does not find it.</summary>
    public static bool Select(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (Native.SHParseDisplayName(full, IntPtr.Zero, out var item, 0, out _) != 0 || item == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            // no items named: Windows opens the item's own folder with the item selected
            return Native.SHOpenFolderAndSelectItems(item, 0, null, 0) == 0;
        }
        finally
        {
            Native.ILFree(item);
        }
    }
}
