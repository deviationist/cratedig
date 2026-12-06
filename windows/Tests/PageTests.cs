// <copyright file="PageTests.cs" company="Robert S.">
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
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class PageTests
{
    private static readonly Uri Server = ServerApi.Address(5030);

    [Fact]
    public void Only_the_pages_own_sections_titled_are_taken()
    {
        var sent = JsonDocument.Parse("""
            [
              {"title": "Downloads", "path": "/downloads"},
              {"title": "Elsewhere", "path": "https://example.com/"},
              {"title": "Up", "path": "/../etc"},
              {"title": "Script", "path": "javascript:alert(1)"},
              {"title": " ", "path": "/search"},
              {"title": "Upper", "path": "/Search"},
              {"title": 4, "path": "/four"},
              {"title": "System", "path": "/system"}
            ]
            """).RootElement;

        Assert.Equal(
            [new PageSection("Downloads", "/downloads"), new PageSection("System", "/system")],
            PageSection.From(sent));
    }

    [Fact]
    public void Anything_but_a_list_of_sections_is_none_and_twenty_at_most()
    {
        Assert.Empty(PageSection.From(JsonDocument.Parse("\"not a list\"").RootElement));

        var many = "[" + string.Join(',', Enumerable.Repeat("""{"title": "A", "path": "/a"}""", 30)) + "]";
        Assert.Equal(20, PageSection.From(JsonDocument.Parse(many).RootElement).Count);
    }

    [Fact]
    public void The_requests_this_shell_offers_are_read()
    {
        var sections = Assert.IsType<PageRequest.Sections>(PageMessages.Parse("""{"action": "sections", "items": [{"title": "Search", "path": "/searches"}]}"""));
        Assert.Equal("/searches", sections.Items.Single().Path);

        var show = Assert.IsType<PageRequest.ShowInFolder>(PageMessages.Parse("""{"action": "showInFinder", "path": "D:\\Music\\a.flac"}"""));
        Assert.Equal(@"D:\Music\a.flac", show.Path);

        Assert.IsType<PageRequest.LogOut>(PageMessages.Parse("""{"action": "logOut"}"""));
        Assert.IsType<PageRequest.RestartServer>(PageMessages.Parse("""{"action": "restartServer"}"""));
        Assert.IsType<PageRequest.DropFiles>(PageMessages.Parse("""{"action": "dropFiles"}"""));
        Assert.IsType<PageRequest.OpenSettings>(PageMessages.Parse("""{"action": "openSettings"}"""));
    }

    [Theory]
    [InlineData("""{"action": "nowPlaying", "state": null}""")]
    [InlineData("""{"action": "audio"}""")]
    [InlineData("""{"action": "showInFinder"}""")]
    [InlineData("""{"action": "showInFinder", "path": 4}""")]
    [InlineData("""{"action": 4}""")]
    [InlineData("""["logOut"]""")]
    [InlineData("""not json""")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_not_a_request(string? json)
        => Assert.Null(PageMessages.Parse(json));

    [Fact]
    public void The_offers_are_what_this_shell_implements()
    {
        Assert.Equal(
            [
                "sections", "showInFinder", "logOut", "restartServer", "dropFiles", "openSettings",
                "dragFile", "chooseFiles", "chooseFolder", "conversionsEnded", "notify", "notifications",
            ],
            PageMessages.Offers);

        // every offer is read back as a request: none is declared that the shell would drop
        foreach (var offer in PageMessages.Offers)
        {
            var extra = offer switch
            {
                "showInFinder" or "dragFile" => """, "path": "C:\\x" """,
                "notify" => """, "id": "note-1", "kind": "error", "text": "The disk is full" """,
                _ => string.Empty,
            };
            Assert.NotNull(PageMessages.Parse($$"""{"action": "{{offer}}"{{extra}}}"""));
        }
    }

    [Theory]
    [InlineData("http://127.0.0.1:5030/searches", true)]
    [InlineData("http://127.0.0.1:5030/", true)]
    [InlineData("http://127.0.0.1:5031/", false)]
    [InlineData("https://127.0.0.1:5030/", false)]
    [InlineData("http://localhost:5030/", false)]
    [InlineData("http://evil@127.0.0.1:5030/", true)]
    [InlineData("https://example.com/", false)]
    [InlineData("null", false)]
    [InlineData(null, false)]
    public void Messages_are_heard_from_the_servers_page_only(string? source, bool heard)
        => Assert.Equal(heard, PageMessages.IsFromServer(source, Server));

    [Theory]
    [InlineData("http://127.0.0.1:5030/downloads", NavigationVerdict.Allow)]
    [InlineData("about:blank", NavigationVerdict.Allow)]
    [InlineData("about:srcdoc", NavigationVerdict.Allow)]
    [InlineData("https://www.discogs.com/release/1", NavigationVerdict.OpenOutside)]
    [InlineData("http://example.com/", NavigationVerdict.OpenOutside)]
    [InlineData("mailto:someone@example.com", NavigationVerdict.OpenOutside)]
    [InlineData("http://127.0.0.1:5031/", NavigationVerdict.OpenOutside)]
    [InlineData("data:text/html,hello", NavigationVerdict.Refuse)]
    [InlineData("blob:http://127.0.0.1:5030/1234", NavigationVerdict.Refuse)]
    [InlineData("file:///C:/Windows/notepad.exe", NavigationVerdict.Refuse)]
    [InlineData("javascript:alert(1)", NavigationVerdict.Refuse)]
    [InlineData("ms-settings:privacy", NavigationVerdict.Refuse)]
    [InlineData("not a link", NavigationVerdict.Refuse)]
    public void Only_the_ui_opens_in_the_window(string address, NavigationVerdict verdict)
        => Assert.Equal(verdict, Navigation.Decide(address, Server));

    [Fact]
    public void The_injected_script_logs_in_and_declares_the_shell_on_the_servers_page_only()
    {
        var script = ShellScript.Inject("tok'en\"</script>", Server, PageMessages.Offers);

        Assert.Contains("location.origin !== \"http://127.0.0.1:5030\"", script);
        Assert.Contains("window !== window.top", script);
        Assert.Contains("sessionStorage.setItem('slskd-token', ", script);
        Assert.Contains("platform: 'windows'", script);
        Assert.Contains("offers: [\"sections\", \"showInFinder\", \"logOut\", \"restartServer\", \"dropFiles\", \"openSettings\", \"dragFile\", ", script);

        // the token cannot end its string, nor the script
        Assert.DoesNotContain("tok'en\"", script);
        Assert.DoesNotContain("</script>", script);
    }
}
