// <copyright file="DebugBridge.cs" company="Robert S.">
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
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Cratedig.Desktop;

/// <summary>A request to the debug bridge.</summary>
public sealed record DebugRequest(string Method, string Path, byte[] Body)
{
    public string Text => Encoding.UTF8.GetString(Body);
}

/// <summary>The bridge's answer: a status and a JSON body.</summary>
public sealed record DebugResponse(int Status, JsonNode? Json)
{
    public static DebugResponse Ok(JsonNode? json) => new(200, json);

    public static DebugResponse Error(int status, string message) => new(status, new JsonObject { ["error"] = message });
}

/// <summary>
///     A way into the running app for automated testing, as the Mac's DebugBridge.swift: off unless the app is started
///     with <c>CRATEDIG_DEBUG_PORT</c>, which no one starting it from the Start menu does.
/// </summary>
/// <remarks>
///     It listens on 127.0.0.1 only, on that port, and answers only requests that carry the token it writes, at start,
///     to <c>debug-token</c> in the app's folder (in the user's own <c>AppData</c>): <c>Authorization: Bearer
///     &lt;token&gt;</c>. One request per connection, as the Mac's.
/// </remarks>
public sealed class DebugBridge : IDisposable
{
    private const int MostBytes = 1_048_576;

    private readonly TcpListener listener;
    private readonly string token;
    private readonly Func<DebugRequest, Task<DebugResponse>> handle;
    private readonly Action<string> log;
    private readonly CancellationTokenSource stopping = new();

    private DebugBridge(TcpListener listener, string token, Func<DebugRequest, Task<DebugResponse>> handle, Action<string> log)
    {
        this.listener = listener;
        this.token = token;
        this.handle = handle;
        this.log = log;
    }

    /// <summary>The port it listens on.</summary>
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>The bridge, listening, or null where the port is taken or the token cannot be written.</summary>
    public static DebugBridge? Start(int port, string tokenFile, Func<DebugRequest, Task<DebugResponse>> handle, Action<string> log)
    {
        var token = RandomNumberGenerator.GetHexString(48, lowercase: true);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(tokenFile))!);
            File.WriteAllText(tokenFile, token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"debug bridge: could not write its token: {e.Message}");
            return null;
        }

        var listener = new TcpListener(IPAddress.Loopback, port);
        try
        {
            listener.Start();
        }
        catch (SocketException e)
        {
            log($"debug bridge: could not listen on 127.0.0.1:{port}: {e.Message}");
            return null;
        }

        var bridge = new DebugBridge(listener, token, handle, log);
        _ = bridge.AcceptAsync();
        log($"debug bridge on 127.0.0.1:{bridge.Port}, token in {tokenFile}");
        return bridge;
    }

    public void Dispose()
    {
        stopping.Cancel();
        listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!stopping.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stopping.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = AnswerAsync(client);
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var buffer = new MemoryStream();
                var chunk = new byte[65_536];
                Parsed? parsed = null;

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));

                while (parsed is null)
                {
                    var read = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false);
                    if (read == 0 || buffer.Length + read > MostBytes)
                    {
                        return;
                    }

                    buffer.Write(chunk, 0, read);
                    parsed = Parse(buffer.ToArray(), token);
                }

                DebugResponse response;
                if (!parsed.Authorized)
                {
                    log("debug bridge: refused a request without the token");
                    response = DebugResponse.Error(401, "unauthorized");
                }
                else
                {
                    try
                    {
                        response = await handle(parsed.Request).ConfigureAwait(false);
                    }
                    catch (Exception e)
                    {
                        response = DebugResponse.Error(500, e.Message);
                    }
                }

                var bytes = Response(response);
                await stream.WriteAsync(bytes, stopping.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
            {
                // the client went, or the bridge stopped
            }
        }
    }

    /// <summary>A request read in full, and whether it carried the token.</summary>
    internal sealed record Parsed(DebugRequest Request, bool Authorized);

    /// <summary>
    ///     One request from <paramref name="buffer"/>: its line, headers, and as much body as Content-Length says.
    ///     Null until all of it has arrived.
    /// </summary>
    internal static Parsed? Parse(byte[] buffer, string token)
    {
        var end = IndexOf(buffer, "\r\n\r\n"u8);
        if (end < 0)
        {
            return null;
        }

        var head = Encoding.UTF8.GetString(buffer, 0, end).Split("\r\n");
        var line = head[0].Split(' ');
        if (line.Length < 2)
        {
            return null;
        }

        string authorization = string.Empty;
        var length = 0;
        foreach (var field in head[1..])
        {
            var colon = field.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var name = field[..colon].Trim();
            var value = field[(colon + 1)..].Trim();
            if (name.Equals("content-length", StringComparison.OrdinalIgnoreCase))
            {
                _ = int.TryParse(value, out length);
            }
            else if (name.Equals("authorization", StringComparison.OrdinalIgnoreCase))
            {
                authorization = value;
            }
        }

        var bodyStart = end + 4;
        if (length < 0 || buffer.Length - bodyStart < length)
        {
            return null;
        }

        // compared in full whatever differs, so the time taken says nothing about the token
        var authorized = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(authorization),
            Encoding.UTF8.GetBytes($"Bearer {token}"));

        return new Parsed(new DebugRequest(line[0], line[1], buffer[bodyStart..(bodyStart + length)]), authorized);
    }

    internal static byte[] Response(DebugResponse response)
    {
        var body = Encoding.UTF8.GetBytes(response.Json?.ToJsonString() ?? "null");
        var reason = response.Status switch
        {
            200 => "OK",
            400 => "Bad Request",
            401 => "Unauthorized",
            404 => "Not Found",
            501 => "Not Implemented",
            _ => "Error",
        };

        var head = $"HTTP/1.1 {response.Status} {reason}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        return [.. Encoding.ASCII.GetBytes(head), .. body];
    }

    /// <summary>A value from the page as JSON can carry it: as it is, or as text.</summary>
    public static JsonNode? JsonValueOf(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return JsonValue.Create(json);
        }
    }

    private static int IndexOf(byte[] buffer, ReadOnlySpan<byte> value) => buffer.AsSpan().IndexOf(value);
}
