// <copyright file="DragOut.cs" company="Robert S.">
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
using System.Runtime.InteropServices;
using System.Windows;
using Cratedig.Desktop;
using Microsoft.Web.WebView2.Wpf;

namespace Cratedig.Shell;

/// <summary>
///     Dragging a finished download out of the window to Explorer, or to any app that takes files: a copy, the
///     download stays where it is. The page says which file a press is on (src/web/src/lib/desktopApp.js);
///     <see cref="FileDrag"/> says whether that file may be carried; this starts Windows' drag while the button is
///     still down, and keeps the drag from coming back to the page as a drop (<see cref="DragGuard"/>).
/// </summary>
internal static class DragOut
{
    private const int LeftButton = 0x01;
    private const int RightButton = 0x02;
    private const int SwapButtons = 23;

    /// <summary>
    ///     Whether the button that drags is down now. Asked of Windows itself: at the page's message WPF's own
    ///     <c>Mouse.LeftButton</c> still reads Released (measured in W0), the press having gone to WebView2.
    ///     <c>GetAsyncKeyState</c> reads the physical buttons, so a mouse set up for the left hand drags with the right one.
    /// </summary>
    public static bool ButtonIsDown
        => (GetAsyncKeyState(GetSystemMetrics(SwapButtons) != 0 ? RightButton : LeftButton) & 0x8000) != 0;

    /// <summary>
    ///     Drags <paramref name="file"/> out of <paramref name="view"/>, and returns when the button is let go of.
    ///     Nothing starts once the button is up: a click on a name is not a drag.
    /// </summary>
    /// <param name="view">The page's web view, where the drag starts.</param>
    /// <param name="file">The file to carry, as <see cref="FileDrag.For"/> allowed it.</param>
    /// <param name="asked">The path as the page named it.</param>
    /// <param name="guard">Told what is dragged and when it ends, so the same file dropped on the page is not taken.</param>
    public static void Run(WebView2 view, string file, string asked, DragGuard guard)
    {
        if (!ButtonIsDown || guard.Dragging)
        {
            return;
        }

        guard.Began(file, asked);
        var takesDrops = view.AllowExternalDrop;
        try
        {
            // while the drag is the app's own, the page is no place to drop: it sees no drag, and shows no drop target
            view.AllowExternalDrop = false;
            DragDrop.DoDragDrop(view, new DataObject(DataFormats.FileDrop, new[] { file }), DragDropEffects.Copy);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException)
        {
            ShellLog.Write($"a drag out did not start: {e.Message}");
        }
        finally
        {
            guard.Ended(DateTimeOffset.UtcNow);
            try
            {
                view.AllowExternalDrop = takesDrops;
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException)
            {
                // the window was closed during the drag: its next page takes drops as any new one does
            }
        }
    }

    /// <summary>
    ///     Where <paramref name="path"/> leads when it is itself a link or a junction; null when it is neither. A link
    ///     that cannot be read leads nowhere whole, which <see cref="FileDrag"/> refuses.
    /// </summary>
    public static string? LinkTarget(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            if (!info.Exists || !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            // null for a reparse point that is not a link (a file kept by OneDrive, say)
            return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return string.Empty;
        }
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
