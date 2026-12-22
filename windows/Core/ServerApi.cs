// <copyright file="ServerApi.cs" company="Robert S.">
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
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Cratedig.Desktop;

/// <summary>What answered on the server's port.</summary>
public enum ServerAnswer
{
    /// <summary>Nothing, or nothing healthy.</summary>
    None,

    /// <summary>The server the app started: it proved it holds this start's key (<see cref="HealthProof"/>).</summary>
    Ours,

    /// <summary>Something healthy that did not prove it holds the key: not the server the app started.</summary>
    NotOurs,
}

/// <summary>
///     The server's API, as the window's login uses it: its health, the login, its state, and the few things the app
///     asks of it. As the HTTP half of the Mac's ServerController.swift. The web password goes only to a server that
///     has just proved it is the one the app started, with <paramref name="healthKey"/> (<see cref="HealthProof"/>).
/// </summary>
public sealed class ServerApi(HttpClient http, Uri server, string username, string password, byte[] healthKey)
{
    private string? token;

    /// <summary>The server's address: <c>http://127.0.0.1:&lt;port&gt;/</c>.</summary>
    public Uri Server { get; } = server;

    /// <summary>The UI's address for a port on this computer.</summary>
    public static Uri Address(int port) => new($"http://127.0.0.1:{port}/");

    /// <summary>Whether the server the app started answers its health check.</summary>
    public async Task<bool> IsHealthyAsync(CancellationToken cancellation = default)
        => await CheckAsync(cancellation).ConfigureAwait(false) == ServerAnswer.Ours;

    /// <summary>
    ///     What answers <c>/health</c> on the server's port: the app's own server only when it answers a fresh
    ///     challenge with the proof for this start's key, at the address asked.
    /// </summary>
    public async Task<ServerAnswer> CheckAsync(CancellationToken cancellation = default)
    {
        var challenge = HealthProof.NewChallenge();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Server, "health"));
            request.Headers.Add(HealthProof.ChallengeHeader, challenge);
            using var response = await http.SendAsync(request, cancellation).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return ServerAnswer.None;
            }

            var proof = response.Headers.TryGetValues(HealthProof.ProofHeader, out var values) ? values.FirstOrDefault() : null;
            return HealthProof.Holds(healthKey, challenge, Endpoint, proof) ? ServerAnswer.Ours : ServerAnswer.NotOurs;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return ServerAnswer.None;
        }
    }

    /// <summary>
    ///     Logs in to the UI as the login page would, for the window to use: the token. The password is sent only once
    ///     the server has proved it is the one the app started (<see cref="CheckAsync"/>).
    /// </summary>
    /// <exception cref="HttpRequestException">The server did not prove itself, or did not log the window in.</exception>
    public async Task<string> LoginAsync(CancellationToken cancellation = default)
    {
        var answer = await CheckAsync(cancellation).ConfigureAwait(false);
        if (answer != ServerAnswer.Ours)
        {
            throw new HttpRequestException(answer == ServerAnswer.NotOurs
                ? $"something other than cratedig's server answers on port {Server.Port}"
                : "the server did not answer");
        }

        var body = JsonSerializer.Serialize(new Dictionary<string, string> { ["username"] = username, ["password"] = password });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(new Uri(Server, "api/v0/session"), content, cancellation).ConfigureAwait(false);

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"the server refused the window's login ({(int)response.StatusCode})", null, response.StatusCode);
        }

        var login = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false));
        var given = login?["token"]?.GetValueKind() == JsonValueKind.String ? login["token"]!.GetValue<string>() : null;
        token = string.IsNullOrEmpty(given) ? throw new HttpRequestException("the server's login had no token") : given;
        return token;
    }

    /// <summary>Where the server stands with Soulseek; null when it cannot be asked.</summary>
    public async Task<ServerStatus?> StatusAsync(CancellationToken cancellation = default)
        => ServerStatus.Parse(await TryAsync(HttpMethod.Get, "api/v0/application", null, cancellation).ConfigureAwait(false));

    /// <summary>
    ///     What is transferring, as the server's metrics say (<see cref="KeepAwakeRule"/>, <see cref="Notifications"/>);
    ///     null when it cannot be asked.
    /// </summary>
    public Task<string?> TransfersAsync(CancellationToken cancellation = default)
        => TryAsync(HttpMethod.Get, "api/v0/telemetry/metrics/transfers", null, cancellation);

    /// <summary>
    ///     Asks the server to sign in to Soulseek again with the account it has: after the account was signed in
    ///     elsewhere, the server waits for this rather than take it back from the other app.
    /// </summary>
    public Task ReconnectAsync(CancellationToken cancellation = default)
        => TryAsync(HttpMethod.Put, "api/v0/server", null, cancellation);

    /// <summary>
    ///     The server's own Shut Down (<c>DELETE /api/v0/application</c>): it stops what it does and exits within half
    ///     a second. Windows has no SIGTERM for a process without a console. True when the server took it.
    /// </summary>
    public async Task<bool> ShutDownAsync(CancellationToken cancellation = default)
        => await TryAsync(HttpMethod.Delete, "api/v0/application", null, cancellation).ConfigureAwait(false) is not null;

    /// <summary>
    ///     Files and folders to convert, registered with the server (<c>POST /api/v0/conversions/files</c>): its answer,
    ///     <c>{ files, refused }</c>, or null where it could not be asked or refused (conversion off).
    /// </summary>
    public async Task<JsonNode?> RegisterFilesToConvertAsync(IReadOnlyList<string> paths, CancellationToken cancellation = default)
    {
        var body = new JsonObject { ["paths"] = new JsonArray([.. paths.Select(path => (JsonNode?)JsonValue.Create(path))]) };
        var answer = await TryAsync(HttpMethod.Post, "api/v0/conversions/files", body.ToJsonString(), cancellation).ConfigureAwait(false);

        try
        {
            return answer is null ? null : JsonNode.Parse(answer);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The folder chosen in the app for the copies of files that are not downloads, registered with the server
    ///     (<c>POST /api/v0/conversions/folders</c>), which takes no other for them: true when it took it.
    /// </summary>
    public async Task<bool> RegisterFolderForCopiesAsync(string path, CancellationToken cancellation = default)
    {
        var body = new JsonObject { ["path"] = path };
        return await TryAsync(HttpMethod.Post, "api/v0/conversions/folders", body.ToJsonString(), cancellation).ConfigureAwait(false) is not null;
    }

    /// <summary>
    ///     The server's options as it has them now (<c>GET /api/v0/options</c>), for Settings to say where
    ///     <c>slskd.yml</c> overrides a setting it shows; null when it cannot be asked.
    /// </summary>
    public Task<string?> OptionsAsync(CancellationToken cancellation = default)
        => TryAsync(HttpMethod.Get, "api/v0/options", null, cancellation);

    /// <summary>
    ///     The DJ players a download can be converted for, as the server knows them
    ///     (<c>GET /api/v0/conversions/profiles</c>, answered whether conversion is on or not): none when it cannot be
    ///     asked.
    /// </summary>
    public async Task<IReadOnlyList<ConversionProfile>> ConversionProfilesAsync(CancellationToken cancellation = default)
        => ConversionProfile.List(await TryAsync(HttpMethod.Get, "api/v0/conversions/profiles", null, cancellation).ConfigureAwait(false));

    /// <summary>
    ///     A request with the window's login, logging in again once if the server has forgotten it (it restarted): the
    ///     answer's body, or null where the server could not be asked or refused.
    /// </summary>
    private async Task<string?> TryAsync(HttpMethod method, string path, string? json, CancellationToken cancellation)
    {
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (token is null || attempt == 1)
                {
                    await LoginAsync(cancellation).ConfigureAwait(false);
                }

                using var request = new HttpRequestMessage(method, new Uri(Server, path));
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                request.Headers.Add(HealthProof.AppHeader, HealthProof.AppHeaderValue(healthKey));
                if (json is not null)
                {
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }

                using var response = await http.SendAsync(request, cancellation).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                return await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }

        return null;
    }

    /// <summary>The address and port asked, as the proof names them: <c>127.0.0.1:5030</c>.</summary>
    private string Endpoint => $"{Server.Host}:{Server.Port}";
}
