// <copyright file="DevTools.cs" company="Robert S.">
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

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cratedig.Desktop;

/// <summary>
///     Script run in the page for the debug bridge, through WebView2's own DevTools Protocol (no port needed for
///     that): <c>Runtime.evaluate</c>, awaited, its value returned as JSON.
/// </summary>
public static class DevTools
{
    /// <summary>The parameters for <c>Runtime.evaluate</c>: <paramref name="body"/> as an async function's body.</summary>
    public static string Evaluate(string body)
        => new JsonObject
        {
            ["expression"] = $"(async () => {{\n{body}\n}})()",
            ["awaitPromise"] = true,
            ["returnByValue"] = true,
        }.ToJsonString();

    /// <summary>
    ///     What <c>Runtime.evaluate</c> answered: <c>{ "result": value }</c>, or <c>{ "error": text }</c> where the
    ///     script threw, as the Mac's bridge answers.
    /// </summary>
    public static JsonObject Answer(string json)
    {
        JsonNode? answer;
        try
        {
            answer = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return new JsonObject { ["error"] = "the page's answer is not JSON" };
        }

        if (answer?["exceptionDetails"] is JsonObject details)
        {
            var text = details["exception"]?["description"]?.ToString() ?? details["text"]?.ToString() ?? "the script threw";
            return new JsonObject { ["error"] = text };
        }

        var value = answer?["result"]?["value"];
        return new JsonObject { ["result"] = value?.DeepClone() };
    }
}
