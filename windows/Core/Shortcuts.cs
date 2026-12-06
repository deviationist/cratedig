// <copyright file="Shortcuts.cs" company="Robert S.">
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

/// <summary>What a keyboard shortcut does.</summary>
public enum ShortcutAction
{
    /// <summary>Ctrl+1 to Ctrl+9: one of the page's sections, in the menu's order.</summary>
    Section,

    /// <summary>Ctrl+F: the list of searches, with the caret in its field.</summary>
    Find,

    /// <summary>Ctrl+comma: Settings.</summary>
    Settings,

    /// <summary>F5 and Ctrl+R: the page loaded again.</summary>
    Reload,

    /// <summary>Alt+Left, and the keyboard's Back key: the page before.</summary>
    Back,
}

/// <summary>A shortcut, and for <see cref="ShortcutAction.Section"/> which one, counted from 0.</summary>
public readonly record struct Shortcut(ShortcutAction Action, int Section = 0);

/// <summary>
///     The window's keyboard shortcuts (docs/plans/windows-app.md, "The server and the window"): the Mac's menu keys
///     with Ctrl for Command, and no menu. The browser's own shortcuts are off in the web view (no print, no find of
///     its own, no developer tools), so these are all the keys the window takes; every other key is the page's.
/// </summary>
public static class Shortcuts
{
    private const int KeyLeft = 0x25;
    private const int Key1 = 0x31;
    private const int Key9 = 0x39;
    private const int KeyF = 0x46;
    private const int KeyR = 0x52;
    private const int Numpad1 = 0x61;
    private const int Numpad9 = 0x69;
    private const int KeyF5 = 0x74;
    private const int BrowserBack = 0xA6;
    private const int OemComma = 0xBC;

    /// <summary>The shortcut for a key, by its Windows virtual-key code, and the modifiers held; null for none.</summary>
    public static Shortcut? For(int virtualKey, bool control, bool alt, bool shift)
    {
        if (control && !alt && !shift)
        {
            return virtualKey switch
            {
                >= Key1 and <= Key9 => new Shortcut(ShortcutAction.Section, virtualKey - Key1),
                >= Numpad1 and <= Numpad9 => new Shortcut(ShortcutAction.Section, virtualKey - Numpad1),
                KeyF => new Shortcut(ShortcutAction.Find),
                OemComma => new Shortcut(ShortcutAction.Settings),
                KeyR => new Shortcut(ShortcutAction.Reload),
                _ => null,
            };
        }

        if (!control && !alt && !shift)
        {
            return virtualKey switch
            {
                KeyF5 => new Shortcut(ShortcutAction.Reload),
                BrowserBack => new Shortcut(ShortcutAction.Back),
                _ => null,
            };
        }

        if (alt && !control && !shift && virtualKey == KeyLeft)
        {
            return new Shortcut(ShortcutAction.Back);
        }

        return null;
    }
}
