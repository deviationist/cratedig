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
        Assert.IsType<PageRequest.Login>(PageMessages.Parse("""{"action": "login"}"""));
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
                "dragFile", "chooseFiles", "chooseFolder", "conversionsEnded", "notify", "notifications", "login",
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

    [Theory]
    [InlineData("http://127.0.0.1:5030/api/v0/player/1/art?ticket=t")]
    [InlineData("http://127.0.0.1:5030/api")]
    [InlineData("http://127.0.0.1:5030/API/v0/player/1/art")]
    [InlineData("http://127.0.0.1:5030/Api/v0/transfers/downloads/u/1/file")]
    [InlineData("http://127.0.0.1:5030/%61pi/v0/player/1/art")]
    [InlineData("http://127.0.0.1:5030//api/v0/player/1/art")]
    [InlineData("http://127.0.0.1:5030/x/../api/v0/player/1/art")]
    public void The_apis_files_are_never_the_windows_page_but_a_frame_may_load_them(string address)
    {
        // a cover from another user's file opened in a window of its own would run on the UI's origin; the archive
        // download is a hidden frame, and stays one
        Assert.Equal(NavigationVerdict.Refuse, Navigation.Decide(address, Server));
        Assert.Equal(NavigationVerdict.Allow, Navigation.Decide(address, Server, frame: true));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5030/apidocs")]
    [InlineData("http://127.0.0.1:5030/searches/api")]
    [InlineData("http://127.0.0.1:5030/static/js/main.js")]
    public void A_page_of_the_ui_that_only_looks_like_the_api_still_opens(string address)
        => Assert.Equal(NavigationVerdict.Allow, Navigation.Decide(address, Server));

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

    [Fact]
    public void A_page_that_asks_for_a_login_is_answered()
    {
        var guard = new PageLoginGuard();
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start));
        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start.AddSeconds(59)));
    }

    [Fact]
    public void A_page_that_asks_a_third_time_within_a_minute_is_shown_afresh()
    {
        var guard = new PageLoginGuard();
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start));
        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start.AddSeconds(1)));
        Assert.Equal(PageLoginVerdict.ShowAfresh, guard.Asked(start.AddSeconds(59)));

        // the count starts again with the new page
        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start.AddSeconds(60)));
        Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start.AddSeconds(61)));
        Assert.Equal(PageLoginVerdict.ShowAfresh, guard.Asked(start.AddSeconds(62)));
    }

    [Fact]
    public void Requests_a_minute_apart_are_each_answered()
    {
        var guard = new PageLoginGuard();
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        // the page asks every half minute while the app has no login to give: never three within a minute
        for (var asked = 0; asked < 20; asked++)
        {
            Assert.Equal(PageLoginVerdict.Answer, guard.Asked(start.AddSeconds(30 * asked)));
        }
    }

    [Fact]
    public void The_answer_to_the_page_is_the_token_on_the_servers_page_only()
    {
        var script = PageLoginGuard.Answer("tok'en\"</script>", Server);

        Assert.StartsWith("location.origin === \"http://127.0.0.1:5030\" && window.cratedigLogin && window.cratedigLogin(", script);
        Assert.DoesNotContain("tok'en\"", script);
        Assert.DoesNotContain("</script>", script);

        Assert.EndsWith("window.cratedigLogin(null);", PageLoginGuard.Answer(null, Server));
    }

    [Fact]
    public void The_shells_clock_counts_the_time_passed_and_never_jumps()
    {
        var ticks = 5_000L;
        var start = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var clock = new SteadyClock(() => ticks, start);

        Assert.Equal(start, clock.Now);

        // two minutes pass, during which Windows sets its own clock back eight hours: this one does not follow
        ticks += 120_000;

        Assert.Equal(start.AddMinutes(2), clock.Now);
    }
}
