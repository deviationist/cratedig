// <copyright file="ServerTests.cs" company="Robert S.">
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
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class ServerTests
{
    [Fact]
    public void The_last_lines_are_kept_and_no_more()
    {
        var tail = new OutputTail(3);
        foreach (var line in new[] { "a", "b", "c", "d", null, "e" })
        {
            tail.Add(line);
        }

        Assert.Equal("c\nd\ne", tail.Text);
        Assert.Equal("d\ne", tail.Last(2));
    }

    [Fact]
    public void A_server_that_stops_is_started_again_three_times_in_five_minutes()
    {
        var policy = new RestartPolicy();
        var start = DateTimeOffset.UnixEpoch;

        Assert.Equal(TimeSpan.FromSeconds(1), policy.Next(start));
        Assert.Equal(TimeSpan.FromSeconds(2), policy.Next(start.AddMinutes(1)));
        Assert.Equal(TimeSpan.FromSeconds(3), policy.Next(start.AddMinutes(2)));
        Assert.Null(policy.Next(start.AddMinutes(3)));
    }

    [Fact]
    public void Restarts_older_than_five_minutes_no_longer_count()
    {
        var policy = new RestartPolicy();
        var start = DateTimeOffset.UnixEpoch;

        policy.Next(start);
        policy.Next(start.AddMinutes(1));
        policy.Next(start.AddMinutes(2));

        // the first has left the five minutes: this is the third within them
        Assert.Equal(TimeSpan.FromSeconds(3), policy.Next(start.AddMinutes(5.5)));
        Assert.Null(policy.Next(start.AddMinutes(5.6)));
    }

    [Fact]
    public void The_servers_state_is_read()
    {
        var status = ServerStatus.Parse("""
            {"server": {"isLoggedIn": false, "isConnecting": true, "refusal": "kicked", "refusalReason": null}, "user": {"username": "someone"}}
            """)!;

        Assert.False(status.LoggedIn);
        Assert.True(status.Connecting);
        Assert.Equal("kicked", status.Refusal);
        Assert.Null(status.RefusalReason);
        Assert.Equal("someone", status.Username);

        Assert.Null(ServerStatus.Parse("{}"));
        Assert.Null(ServerStatus.Parse("not json"));
    }

    private static ServerStatus Status(bool loggedIn = false, string? refusal = null)
        => new(loggedIn, false, refusal, null, "someone");

    [Fact]
    public void Without_an_account_the_banner_says_so_and_leads_to_settings_account()
    {
        var view = StatusView.Describe(hasAccount: false, null, Status());

        Assert.Equal("Not signed in to Soulseek", view.StatusLine);
        Assert.True(view.Trouble);
        Assert.Equal(BannerAction.OpenAccountSettings, view.Banner!.Does);
        Assert.StartsWith("You are not signed in to Soulseek", view.Banner.Message);
    }

    [Fact]
    public void Signed_in_elsewhere_offers_to_sign_in_again()
    {
        var view = StatusView.Describe(true, "someone", Status(refusal: "kicked"));

        Assert.Equal("Signed out: someone signed in elsewhere", view.StatusLine);
        Assert.Equal(BannerAction.SignInAgain, view.Banner!.Does);
        Assert.Contains("Nicotine+ or SoulseekQt", view.Banner.Message);
        Assert.Equal(BannerAction.UseAnotherAccount, view.Banner.OtherDoes);
    }

    [Fact]
    public void A_refused_password_says_so()
    {
        var view = StatusView.Describe(true, "someone", Status(refusal: "login"));

        Assert.Equal("Signed out: Soulseek refused someone", view.StatusLine);
        Assert.Equal(BannerAction.OpenAccountSettings, view.Banner!.Does);
    }

    [Fact]
    public void Signed_in_and_connecting_show_no_banner()
    {
        var signedIn = StatusView.Describe(true, "someone", Status(loggedIn: true));
        Assert.Equal("Signed in as someone", signedIn.StatusLine);
        Assert.False(signedIn.Trouble);
        Assert.Null(signedIn.Banner);

        var connecting = StatusView.Describe(true, "someone", Status());
        Assert.Equal("Connecting to Soulseek\u2026", connecting.StatusLine);
        Assert.Null(connecting.Banner);
    }

    [Fact]
    public void A_port_something_listens_on_is_taken()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Assert.False(Ports.IsFree(port));
        listener.Stop();
        Assert.True(Ports.IsFree(port));
    }

    [Fact]
    public void A_free_ui_port_comes_from_40000_to_49000()
    {
        var port = Ports.Free((candidate, _) => candidate % 2 == 0);
        Assert.InRange(port, 40000, 49000);
        Assert.Equal(0, port % 2);
    }
}

public sealed class ServerApiTests
{
    private static readonly byte[] Key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();

    /// <summary>A server that answers as slskd would, and keeps what it was asked.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string? Authorization, string? Body)> Asked { get; } = [];

        /// <summary>The app header on each request, as <see cref="Asked"/> lists them; null where there was none.</summary>
        public List<string?> AppHeaders { get; } = [];

        /// <summary>The key it proves itself with on /health; null for a program that does not know it.</summary>
        public byte[]? Key { get; set; } = ServerApiTests.Key;

        /// <summary>The address it names in its proof, as the server names the one a request arrived at.</summary>
        public string Endpoint { get; set; } = "127.0.0.1:5030";

        public string Token { get; set; } = "token-1";

        public HttpStatusCode Login { get; set; } = HttpStatusCode.OK;

        public Func<HttpRequestMessage, HttpResponseMessage>? Answer { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Asked.Add((request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), body));
            AppHeaders.Add(request.Headers.TryGetValues(HealthProof.AppHeader, out var app) ? app.Single() : null);

            if (request.RequestUri.AbsolutePath == "/api/v0/session" && request.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(Login) { Content = new StringContent($$"""{"token": "{{Token}}"}""") };
            }

            if (request.RequestUri.AbsolutePath == "/health")
            {
                var healthy = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("Healthy") };
                if (Key is not null && request.Headers.TryGetValues(HealthProof.ChallengeHeader, out var challenge))
                {
                    healthy.Headers.Add(HealthProof.ProofHeader, HealthProof.Proof(Key, challenge.Single(), Endpoint));
                }

                return healthy;
            }

            if (request.Headers.Authorization?.Parameter != Token)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return Answer?.Invoke(request) ?? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }
    }

    private static (ServerApi Api, FakeServer Server) Make()
    {
        var server = new FakeServer();
        return (new ServerApi(new HttpClient(server), ServerApi.Address(5030), "cratedig", "pw", Key), server);
    }

    [Fact]
    public async Task The_window_is_logged_in_as_the_login_page_would()
    {
        var (api, server) = Make();

        Assert.Equal("token-1", await api.LoginAsync());
        Assert.Equal(["GET /health", "POST /api/v0/session"], server.Asked.Select(a => $"{a.Method} {a.Path}"));
        var (method, path, _, body) = server.Asked.Last();
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/api/v0/session", path);
        Assert.Equal("""{"username":"cratedig","password":"pw"}""", body);
    }

    [Fact]
    public async Task A_refused_login_throws()
    {
        var (api, server) = Make();
        server.Login = HttpStatusCode.Unauthorized;

        await Assert.ThrowsAsync<HttpRequestException>(() => api.LoginAsync());
    }

    [Fact]
    public async Task A_login_the_server_forgot_is_made_again_once()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"server": {"isLoggedIn": true}, "user": {"username": "someone"}}"""),
        };

        await api.LoginAsync();
        server.Token = "token-2";

        var status = await api.StatusAsync();
        Assert.True(status!.LoggedIn);
        Assert.Equal(
            ["GET /health", "POST /api/v0/session", "GET /api/v0/application", "GET /health", "POST /api/v0/session", "GET /api/v0/application"],
            server.Asked.Select(a => $"{a.Method} {a.Path}"));
        Assert.Equal("Bearer token-2", server.Asked.Last().Authorization);
    }

    [Fact]
    public async Task Quit_asks_the_server_to_shut_down_with_the_windows_login()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        Assert.True(await api.ShutDownAsync());
        var asked = server.Asked.Last();
        Assert.Equal(HttpMethod.Delete, asked.Method);
        Assert.Equal("/api/v0/application", asked.Path);
        Assert.Equal("Bearer token-1", asked.Authorization);
    }

    [Fact]
    public async Task The_apps_own_requests_carry_the_app_header_made_with_its_key()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        Assert.True(await api.ShutDownAsync());

        Assert.Equal("/api/v0/application", server.Asked.Last().Path);
        Assert.Equal(HealthProof.AppHeaderValue(Key), server.AppHeaders.Last());
    }

    [Fact]
    public async Task The_folder_for_the_copies_is_registered_with_the_server()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        Assert.True(await api.RegisterFolderForCopiesAsync(@"D:\Copies"));

        var asked = server.Asked.Last();
        Assert.Equal(HttpMethod.Post, asked.Method);
        Assert.Equal("/api/v0/conversions/folders", asked.Path);
        Assert.Equal(@"D:\Copies", System.Text.Json.Nodes.JsonNode.Parse(asked.Body!)!["path"]!.GetValue<string>());
        Assert.Equal(HealthProof.AppHeaderValue(Key), server.AppHeaders.Last());
    }

    [Fact]
    public async Task A_folder_the_server_does_not_take_is_false()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);

        Assert.False(await api.RegisterFolderForCopiesAsync(@"D:\Copies"));
    }

    [Fact]
    public async Task A_server_that_does_not_answer_is_no_status_and_no_shutdown()
    {
        var api = new ServerApi(new HttpClient(new Unreachable()), ServerApi.Address(5030), "cratedig", "pw", Key);

        Assert.Null(await api.StatusAsync());
        Assert.False(await api.ShutDownAsync());
        Assert.False(await api.IsHealthyAsync());
    }

    [Fact]
    public async Task Files_to_convert_are_registered_and_the_answer_handed_back()
    {
        var (api, server) = Make();
        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"files": [{"id": "1", "path": "D:\\a.flac", "name": "a.flac"}], "refused": []}"""),
        };

        var answer = await api.RegisterFilesToConvertAsync([@"D:\a.flac"]);
        Assert.Equal("1", answer!["files"]![0]!["id"]!.GetValue<string>());
        Assert.Equal("""{"paths":["D:\\a.flac"]}""", server.Asked.Last().Body);

        server.Answer = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        Assert.Null(await api.RegisterFilesToConvertAsync([@"D:\a.flac"]));
    }

    [Fact]
    public async Task Health_is_an_ok_from_health_with_the_proof()
    {
        var (api, server) = Make();
        Assert.True(await api.IsHealthyAsync());
        Assert.Equal("/health", server.Asked.Single().Path);
        Assert.Equal(ServerAnswer.Ours, await api.CheckAsync());
    }

    [Fact]
    public async Task A_program_without_the_key_is_not_ours_and_gets_no_password()
    {
        var (api, server) = Make();
        server.Key = null;

        Assert.False(await api.IsHealthyAsync());
        Assert.Equal(ServerAnswer.NotOurs, await api.CheckAsync());
        var refused = await Assert.ThrowsAsync<HttpRequestException>(() => api.LoginAsync());
        Assert.Contains("port 5030", refused.Message);

        // nothing but health checks: the password was never sent, nor by a request that logs in again
        Assert.Null(await api.StatusAsync());
        Assert.All(server.Asked, asked => Assert.Equal("/health", asked.Path));
    }

    [Fact]
    public async Task A_proof_made_with_another_key_is_not_ours()
    {
        var (api, server) = Make();
        server.Key = HealthProof.NewKey();

        Assert.Equal(ServerAnswer.NotOurs, await api.CheckAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() => api.LoginAsync());
        Assert.DoesNotContain(server.Asked, asked => asked.Path == "/api/v0/session");
    }

    [Fact]
    public async Task A_proof_for_another_address_is_not_ours()
    {
        // the proof holds only for the address the app asked
        var (api, server) = Make();
        server.Endpoint = "[::1]:5030";

        Assert.Equal(ServerAnswer.NotOurs, await api.CheckAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() => api.LoginAsync());
        Assert.DoesNotContain(server.Asked, asked => asked.Path == "/api/v0/session");
    }

    [Fact]
    public async Task Each_check_is_a_new_challenge()
    {
        var challenges = new List<string>();
        var handler = new Recording(request =>
        {
            challenges.Add(request.Headers.GetValues(HealthProof.ChallengeHeader).Single());
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var api = new ServerApi(new HttpClient(handler), ServerApi.Address(5030), "cratedig", "pw", Key);

        await api.CheckAsync();
        await api.CheckAsync();

        Assert.Equal(2, challenges.Distinct().Count());
        Assert.All(challenges, challenge => Assert.Matches("^[0-9a-f]{32}$", challenge));
    }

    [Fact]
    public async Task A_health_check_that_fails_is_no_answer()
    {
        var api = new ServerApi(new HttpClient(new Recording(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))), ServerApi.Address(5030), "cratedig", "pw", Key);

        Assert.Equal(ServerAnswer.None, await api.CheckAsync());
    }

    private sealed class Recording(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(answer(request));
    }

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("connection refused");
    }
}
