// <copyright file="Badge.cs" company="Robert S.">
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
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     The unread count over the window's taskbar button, Windows' equivalent of the Mac's Dock badge, and the
///     button's flash when something needs a look. Windows shows the number only while the window has a taskbar
///     button (minimized included), so the notification area icon's tooltip carries the count too (<see cref="Tray"/>).
/// </summary>
internal static class Badge
{
    private const double Size = 16;
    private const uint FlashTray = 0x2;
    private const uint FlashTimerNoForeground = 0xC;

    private static readonly Brush Fill = Frozen(new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)));
    private static string? drawnLabel;
    private static double drawnScale;
    private static ImageSource? drawn;

    /// <summary>Shows <paramref name="unread"/> over <paramref name="window"/>'s taskbar button, or nothing for none.</summary>
    public static void Show(Window window, int unread)
    {
        var label = TaskbarBadge.Label(unread);
        var info = window.TaskbarItemInfo ??= new TaskbarItemInfo();
        var description = TaskbarBadge.Description(unread) ?? string.Empty;
        if (info.Description != description)
        {
            info.Description = description;
        }

        var overlay = label is null ? null : Draw(label, VisualTreeHelper.GetDpi(window).PixelsPerDip);
        if (!ReferenceEquals(info.Overlay, overlay))
        {
            info.Overlay = overlay;
        }
    }

    /// <summary>
    ///     Flashes the window's taskbar button until the window comes to the front: Windows' way of asking for a look
    ///     without taking the keyboard, as the Mac's Dock icon bounces.
    /// </summary>
    public static void Flash(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle,
            Flags = FlashTray | FlashTimerNoForeground,
            Count = 3,
            Timeout = 0,
        };
        _ = FlashWindowEx(ref info);
    }

    /// <summary>A filled circle with the count in it, at the screen's scale; the same picture again while nothing changes.</summary>
    private static ImageSource Draw(string label, double scale)
    {
        if (drawn is not null && drawnLabel == label && drawnScale == scale)
        {
            return drawn;
        }

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawEllipse(Fill, null, new Point(Size / 2, Size / 2), Size / 2, Size / 2);

            var text = new FormattedText(
                label,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                label.Length switch { 1 => 10.5, 2 => 9, _ => 7 },
                Brushes.White,
                scale);
            context.DrawText(text, new Point((Size - text.Width) / 2, (Size - text.Height) / 2));
        }

        var pixels = (int)Math.Ceiling(Size * scale);
        var bitmap = new RenderTargetBitmap(pixels, pixels, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        drawnLabel = label;
        drawnScale = scale;
        drawn = bitmap;
        return bitmap;
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);
}
