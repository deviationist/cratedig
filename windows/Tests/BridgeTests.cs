// <copyright file="BridgeTests.cs" company="Robert S.">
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
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class BridgeTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"cratedig-bridge-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_request_is_read_once_all_of_it_has_arrived()
    {
        var full = "POST /eval HTTP/1.1\r\nAuthorization: Bearer abc\r\nContent-Length: 6\r\n\r\nreturn";

        Assert.Null(DebugBridge.Parse(Encoding.UTF8.GetBytes(full[..20]), "abc"));
        Assert.Null(DebugBridge.Parse(Encoding.UTF8.GetBytes(full[..^2]), "abc"));

        var parsed = DebugBridge.Parse(Encoding.UTF8.GetBytes(full), "abc")!;
        Assert.True(parsed.Authorized);
        Assert.Equal("POST", parsed.Request.Method);
        Assert.Equal("/eval", parsed.Request.Path);
        Assert.Equal("return", parsed.Request.Text);
    }

    [Theory]
    [InlineData("Authorization: Bearer abd\r\n")]
    [InlineData("Authorization: Bearer ab\r\n")]
    [InlineData("Authorization: abc\r\n")]
    [InlineData("")]
    public void A_request_without_the_token_is_not_authorized(string header)
    {
        var parsed = DebugBridge.Parse(Encoding.UTF8.GetBytes($"GET /window HTTP/1.1\r\n{header}\r\n"), "abc")!;
        Assert.False(parsed.Authorized);
    }

    [Fact]
    public async Task The_bridge_answers_with_the_token_only_and_on_loopback()
    {
        var tokenFile = Path.Combine(folder, "debug-token");
        using var bridge = DebugBridge.Start(
            0,
            tokenFile,
            request => Task.FromResult(DebugResponse.Ok(new JsonObject { ["path"] = request.Path, ["body"] = request.Text })),
            _ => { })!;

        Assert.NotNull(bridge);
        var token = await File.ReadAllTextAsync(tokenFile);
        Assert.Equal(48, token.Length);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{bridge.Port}/") };

        using (var refused = await http.GetAsync("window"))
        {
            Assert.Equal(401, (int)refused.StatusCode);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "eval") { Content = new StringContent("return 1 + 1") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var answer = await http.SendAsync(request);

        Assert.Equal(200, (int)answer.StatusCode);
        var json = JsonNode.Parse(await answer.Content.ReadAsStringAsync())!;
        Assert.Equal("/eval", json["path"]!.GetValue<string>());
        Assert.Equal("return 1 + 1", json["body"]!.GetValue<string>());
    }

    [Fact]
    public void A_scripts_value_or_its_error_is_what_the_bridge_answers()
    {
        Assert.Equal("""{"result":{"a":1}}""", DevTools.Answer("""{"result": {"type": "object", "value": {"a": 1}}}""").ToJsonString());
        Assert.Equal("""{"result":null}""", DevTools.Answer("""{"result": {"type": "undefined"}}""").ToJsonString());
        Assert.Equal(
            """{"error":"Error: no"}""",
            DevTools.Answer("""{"result": {"type": "object"}, "exceptionDetails": {"text": "Uncaught", "exception": {"description": "Error: no"}}}""").ToJsonString());
    }

    [Fact]
    public void A_script_runs_as_an_async_functions_body()
    {
        var parameters = JsonNode.Parse(DevTools.Evaluate("return await 1"))!;
        Assert.Equal("(async () => {\nreturn await 1\n})()", parameters["expression"]!.GetValue<string>());
        Assert.True(parameters["awaitPromise"]!.GetValue<bool>());
        Assert.True(parameters["returnByValue"]!.GetValue<bool>());
    }
}

public sealed class ShortcutTests
{
    [Theory]
    [InlineData(0x31, 0)]
    [InlineData(0x39, 8)]
    [InlineData(0x61, 0)]
    [InlineData(0x65, 4)]
    public void Ctrl_and_a_number_opens_that_section(int key, int section)
        => Assert.Equal(new Shortcut(ShortcutAction.Section, section), Shortcuts.For(key, control: true, alt: false, shift: false));

    [Fact]
    public void The_macs_menu_keys_with_ctrl()
    {
        Assert.Equal(ShortcutAction.Find, Shortcuts.For(0x46, true, false, false)?.Action);
        Assert.Equal(ShortcutAction.Settings, Shortcuts.For(0xBC, true, false, false)?.Action);
        Assert.Equal(ShortcutAction.Reload, Shortcuts.For(0x52, true, false, false)?.Action);
        Assert.Equal(ShortcutAction.Reload, Shortcuts.For(0x74, false, false, false)?.Action);
        Assert.Equal(ShortcutAction.Back, Shortcuts.For(0x25, false, true, false)?.Action);
        Assert.Equal(ShortcutAction.Back, Shortcuts.For(0xA6, false, false, false)?.Action);
    }

    [Theory]
    [InlineData(0x43, true, false, false)] // Ctrl+C: the page's copy
    [InlineData(0x56, true, false, false)] // Ctrl+V
    [InlineData(0x31, true, false, true)] // Ctrl+Shift+1
    [InlineData(0x31, false, false, false)] // 1 typed
    [InlineData(0x46, false, false, false)] // F typed
    [InlineData(0x25, false, false, false)] // Left in a text field
    [InlineData(0x30, true, false, false)] // Ctrl+0: no tenth section
    [InlineData(0x50, true, false, false)] // Ctrl+P: no printing
    public void Every_other_key_is_the_pages(int key, bool control, bool alt, bool shift)
        => Assert.Null(Shortcuts.For(key, control, alt, shift));
}
