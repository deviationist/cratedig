// <copyright file="SendFoldersLine.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static slskd.Options.TransfersOptions;

/// <summary>
///     Folder destinations written on one line, for the environment and the command line, where a map cannot be:
///     <c>ingress: /ingress mode=copy; usb: "/media/usb stick/inbox" convert=pioneer-xdj-rx2 label="USB stick"</c>.
/// </summary>
/// <remarks>
///     Destinations are separated by <c>;</c>, each <c>name: folder</c> followed by any of <c>label=</c>,
///     <c>convert=</c>, <c>mode=</c>, <c>on_completion=</c> and <c>remove_row=</c>. A folder or a value with spaces is
///     put in double quotes. Read strictly: anything it cannot read refuses the whole line, with why.
/// </remarks>
public static class SendFoldersLine
{
    private static readonly HashSet<string> Keys = ["label", "convert", "mode", "on_completion", "remove_row"];

    /// <summary>
    ///     Reads the line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="problem">What could not be read, when something could not.</param>
    /// <returns>The destinations in the order written, or null when the line cannot be read.</returns>
    public static List<(string Name, SendDestinationOptions Destination)> Parse(string line, out string problem)
    {
        problem = null;
        var parsed = new List<(string, SendDestinationOptions)>();

        if (string.IsNullOrWhiteSpace(line) || line.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return parsed;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in Split(line, ';'))
        {
            var part = raw.Trim();

            if (part.Length == 0)
            {
                problem = "a destination is empty (two ';' in a row, or one at the end)";
                return null;
            }

            var colon = part.IndexOf(':');

            if (colon <= 0)
            {
                problem = $"'{part}' does not start with a name and ':'";
                return null;
            }

            var name = part[..colon].Trim();

            if (!SendDestinations.NamePattern.IsMatch(name))
            {
                problem = $"the name '{name}' must be 1 to 64 letters, digits, '-' or '_'";
                return null;
            }

            if (!names.Add(name))
            {
                problem = $"the name '{name}' is used twice";
                return null;
            }

            var tokens = Tokens(part[(colon + 1)..], out var unclosed);

            if (unclosed)
            {
                problem = $"a quote is not closed in '{name}'";
                return null;
            }

            if (tokens.Count == 0 || IsSetting(tokens[0]))
            {
                problem = $"'{name}' names no folder";
                return null;
            }

            var settings = new Dictionary<string, string> { ["directory"] = tokens[0] };
            var values = new Dictionary<string, string>();

            foreach (var token in tokens.Skip(1))
            {
                var equals = token.IndexOf('=');

                if (equals <= 0)
                {
                    problem = $"'{token}' in '{name}' is not a setting: a folder with spaces is written in double quotes";
                    return null;
                }

                var key = token[..equals].Trim().ToLowerInvariant();
                var value = token[(equals + 1)..].Trim();

                if (!Keys.Contains(key))
                {
                    problem = $"'{key}' in '{name}' is not a setting; the settings are {string.Join(", ", Keys)}";
                    return null;
                }

                if (!values.TryAdd(key, value))
                {
                    problem = $"'{key}' is set twice in '{name}'";
                    return null;
                }
            }

            bool? Flag(string key)
            {
                if (!values.TryGetValue(key, out var value))
                {
                    return false;
                }

                return bool.TryParse(value, out var flag) ? flag : null;
            }

            var onCompletion = Flag("on_completion");
            var removeRow = Flag("remove_row");

            if (onCompletion is null || removeRow is null)
            {
                problem = $"on_completion and remove_row in '{name}' must be true or false";
                return null;
            }

            if (values.TryGetValue("mode", out var mode))
            {
                settings["mode"] = mode;
            }

            parsed.Add((name, new SendDestinationOptions
            {
                Connector = FolderConnector.KindName,
                Label = values.GetValueOrDefault("label"),
                Convert = values.GetValueOrDefault("convert"),
                OnCompletion = onCompletion.Value,
                RemoveRow = removeRow.Value,
                Settings = settings,
            }));
        }

        return parsed;
    }

    private static bool IsSetting(string token)
    {
        var equals = token.IndexOf('=');
        return equals > 0 && Keys.Contains(token[..equals].Trim().ToLowerInvariant());
    }

    // split on a separator outside double quotes
    private static IEnumerable<string> Split(string line, char separator)
    {
        var current = new StringBuilder();
        var quoted = false;

        foreach (var c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }

            if (c == separator && !quoted)
            {
                yield return current.ToString();
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        yield return current.ToString();
    }

    // words separated by spaces; a double-quoted stretch is part of its word, without its quotes
    private static List<string> Tokens(string text, out bool unclosed)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var any = false;

        foreach (var c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
                continue;
            }

            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    any = false;
                }

                continue;
            }

            current.Append(c);
            any = true;
        }

        if (any)
        {
            tokens.Add(current.ToString());
        }

        unclosed = quoted;
        return tokens;
    }
}
