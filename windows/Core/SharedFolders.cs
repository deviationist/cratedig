// <copyright file="SharedFolders.cs" company="Robert S.">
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
using System.Collections.Generic;
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>
///     The shares as the server reads them. Which folders may be shared at all is Settings' to decide, in a later
///     slice (docs/plans/windows-app.md, W5).
/// </summary>
public static class SharedFolders
{
    /// <summary>
    ///     The server's form of the shares (<c>SLSKD_SHARED_DIR</c>): each with an alias, its folder's own name,
    ///     numbered where two would be the same (case ignored), since the server refuses shares that collide. Others
    ///     see the alias, never where the folder is. As the Mac's <c>SharedFolders.serverValue</c>.
    /// </summary>
    public static string ServerValue(IEnumerable<string> folders)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return string.Join(';', folders.Select(WindowsPath.Normalize).Select(folder =>
        {
            var name = WindowsPath.LastPart(folder);
            if (name.Length == 0 || name.EndsWith(':'))
            {
                // a drive's root: named after its letter
                name = "Drive " + name.TrimEnd(':');
            }

            var basis = name.Replace(']', ')').Replace('[', '(');
            var alias = basis;
            for (var n = 2; taken.Contains(alias); n++)
            {
                alias = $"{basis} ({n})";
            }

            taken.Add(alias);
            return $"[{alias}]{folder}";
        }));
    }
}
