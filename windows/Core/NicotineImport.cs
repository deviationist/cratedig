// <copyright file="NicotineImport.cs" company="Robert S.">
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
using System.Linq;
using System.Text.RegularExpressions;

namespace Cratedig.Desktop;

/// <summary>
///     What Nicotine+ on this computer is set up with, for someone moving to cratedig: the account, and the shared
///     folders. As the Mac's NicotineImport.swift.
/// </summary>
/// <remarks>
///     Read, never written: Nicotine+ keeps its settings as they are. The folders are offered, not taken: each goes
///     through the same checks as one chosen by hand (<see cref="SharedFolders"/>), since Nicotine+ shares whatever it
///     is given. A class, not a record, so that nothing prints the password by accident.
/// </remarks>
public sealed partial class NicotineSettings
{
    public string? Username { get; init; }

    public string? Password { get; init; }

    /// <summary>The folders Nicotine+ shares, as whole Windows paths.</summary>
    public IReadOnlyList<string> Shares { get; init; } = [];

    /// <summary>
    ///     Where Nicotine+ keeps its settings on Windows: a file named <c>config</c>, with no extension, in a folder
    ///     named <c>config</c>, in <c>%APPDATA%\nicotine</c> (pynicotine/config.py at 3.3.11). A Nicotine+ started with
    ///     <c>--config</c> or <c>--user-data</c> keeps them elsewhere and is not found, as on the Mac.
    /// </summary>
    /// <param name="roamingAppData">The user's <c>AppData\Roaming</c>.</param>
    public static string ConfigFile(string roamingAppData) => WindowsPath.Normalize(roamingAppData) + @"\nicotine\config\config";

    /// <summary>
    ///     The settings in <paramref name="text"/>, a Nicotine+ config file, or null where it has neither an account
    ///     nor a shared folder (or there was no file to read).
    /// </summary>
    public static NicotineSettings? Read(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var settings = Parse(text);
        return settings.Username is null && settings.Shares.Count == 0 ? null : settings;
    }

    /// <summary>The settings in a Nicotine+ config file: an INI file whose values are Python literals.</summary>
    public static NicotineSettings Parse(string text)
    {
        var section = string.Empty;
        var values = new Dictionary<string, string>();

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1];
            }
            else if (line.IndexOf('=') is >= 0 and var equals)
            {
                values[$"{section}.{line[..equals].Trim()}"] = line[(equals + 1)..].Trim();
            }
        }

        static string? Set(string? value) => string.IsNullOrEmpty(value) || value == "None" ? null : value;

        return new NicotineSettings
        {
            Username = Set(values.GetValueOrDefault("server.login")),
            Password = Set(values.GetValueOrDefault("server.passw")),
            Shares = SharedFolders(values.GetValueOrDefault("transfers.shared") ?? string.Empty),
        };
    }

    /// <summary>
    ///     The folders in <c>shared</c>, a Python list of (virtual name, path) tuples, or of bare paths in old versions:
    ///     <c>[('Music', 'C:\\Users\\me\\Music'), ('Rips', "D:\\It's mine")]</c>. Python writes each backslash of a
    ///     Windows path doubled.
    /// </summary>
    public static IReadOnlyList<string> SharedFolders(string value)
    {
        var strings = Quoted().Matches(value).Select(match =>
        {
            var inner = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            return Escapes().Replace(inner, escaped => escaped.Groups[1].Value);
        });

        // tuples give the virtual name, then the path; a path is what names a place on a drive or a share, which
        // also leaves the names out
        return [.. strings.Where(text => WindowsPath.IsFullyQualified(text) && !WindowsPath.HasRelativeParts(text)).Select(WindowsPath.Normalize)];
    }

    // a quoted string, single or double, with backslash escapes
    [GeneratedRegex(@"'((?:\\.|[^'\\])*)'|""((?:\\.|[^""\\])*)""")]
    private static partial Regex Quoted();

    // the escapes Python's str() writes in such a string: a backslash, and either quote
    [GeneratedRegex(@"\\([\\'""])")]
    private static partial Regex Escapes();
}
