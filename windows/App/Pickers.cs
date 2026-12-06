// <copyright file="Pickers.cs" company="Robert S.">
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

using System.Collections.Generic;
using System.Windows;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>
///     Windows' own pickers for what the page asks to have chosen: files to convert, and a folder for the copies.
///     Windows has no picker that offers files and folders at once, so Choose Files offers files; a folder of them
///     is dropped on the window.
/// </summary>
internal static class Pickers
{
    /// <summary>The files to convert, or none where the dialog was closed.</summary>
    public static IReadOnlyList<string> FilesToConvert(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose audio files to convert. The originals are kept.",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "All files|*.*",
        };

        return Shown(dialog, owner) ? dialog.FileNames : [];
    }

    /// <summary>The folder the copies go in, or null where none was chosen.</summary>
    public static string? FolderForCopies(Window owner)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose the folder the copies go in.",
            Multiselect = false,
        };

        return Shown(dialog, owner) && dialog.FolderName is { Length: > 0 } folder ? folder : null;
    }

    private static bool Shown(CommonDialog dialog, Window owner)
        => (owner.IsVisible ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;
}
