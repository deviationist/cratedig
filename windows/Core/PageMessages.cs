// <copyright file="PageMessages.cs" company="Robert S.">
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
using System.Text.Json;

namespace Cratedig.Desktop;

/// <summary>
///     A section of the page's own menu, as the page lists it (<c>sections</c>), for Ctrl+1 to Ctrl+9. As the Mac's
///     PageSection.swift.
/// </summary>
public sealed record PageSection(string Title, string Path)
{
    /// <summary>
    ///     The sections the page sent: each a title and a path of the page's own, such as <c>/downloads</c>. Anything
    ///     else is left out, as is all past the first twenty: the page's word goes, as a path, back into the page.
    /// </summary>
    public static IReadOnlyList<PageSection> From(JsonElement items)
    {
        if (items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var sections = new List<PageSection>();
        foreach (var item in items.EnumerateArray().Take(20))
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("path", out var path) || path.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var text = title.GetString()!.Trim();
            var where = path.GetString()!;
            if (text.Length is > 0 and <= 40 && IsSectionPath(where))
            {
                sections.Add(new PageSection(text, where));
            }
        }

        return sections;
    }

    /// <summary>A path of the page's own: a slash, then lowercase letters, such as <c>/downloads</c>.</summary>
    public static bool IsSectionPath(string? path)
        => path is { Length: > 1 and <= 40 } && path[0] == '/' && path[1..].All(c => c is >= 'a' and <= 'z');
}

/// <summary>What the page asks of the app (src/web/src/lib/desktopApp.js), once read and checked.</summary>
public abstract record PageRequest
{
    /// <summary>The menu's sections, for the shortcuts.</summary>
    public sealed record Sections(IReadOnlyList<PageSection> Items) : PageRequest;

    /// <summary>Show in folder: a download's file selected in Explorer. The message keeps the Mac's name.</summary>
    public sealed record ShowInFolder(string Path) : PageRequest;

    /// <summary>Settings, in the page's menu: the app's own, where the account, sharing and the rest are set.</summary>
    public sealed record OpenSettings : PageRequest;

    /// <summary>Log Out, in place of the server's Shut Down: the account forgotten, the server signed out.</summary>
    public sealed record LogOut : PageRequest;

    /// <summary>A restart for an option that needs one, done by the app rather than by the server itself.</summary>
    public sealed record RestartServer : PageRequest;

    /// <summary>
    ///     Files dropped on the page, to convert: the page sends the <c>File</c> objects with
    ///     <c>postMessageWithAdditionalObjects</c>, and their paths come with the message, not in it.
    /// </summary>
    public sealed record DropFiles : PageRequest;

    /// <summary>A press on a finished download's name: the file a drag out of the window would carry.</summary>
    public sealed record DragFile(string Path) : PageRequest;

    /// <summary>Convert's Choose Files: the app's file picker.</summary>
    public sealed record ChooseFiles : PageRequest;

    /// <summary>Convert's "Save to": a folder for the copies, chosen in the app's picker and answered to the page.</summary>
    public sealed record ChooseFolder : PageRequest;

    /// <summary>
    ///     Files that are not downloads have all been converted, or have failed: a notification, unless the window is
    ///     being looked at. With an id, the page shows its own toast only when told the notification was not sent.
    /// </summary>
    public sealed record ConversionsEnded(Note.ConversionsEnded Note, string? Id) : PageRequest;

    /// <summary>One of the page's messages (a toast), as a notification in its place: the page is told whether it was sent.</summary>
    public sealed record Notify(string Id, Note Note) : PageRequest;

    /// <summary>The page asks whether Windows lets the app's notifications through.</summary>
    public sealed record NotificationsAsked : PageRequest;

    /// <summary>
    ///     The server refused the page's login (it expired, or the computer's clock moved): the page asks for a new one,
    ///     which the app answers with (<see cref="PageLoginGuard"/>). The page shows no login form of its own here.
    /// </summary>
    public sealed record Login : PageRequest;
}

/// <summary>The page's messages: which the app takes, and from whom.</summary>
public static class PageMessages
{
    /// <summary>
    ///     The requests this shell takes, which it tells the page at document start (<c>window.cratedigShell</c>). The
    ///     contract is the whole of docs/plans/windows-app.md, "The page's contract", as of W5 to W7.
    /// </summary>
    public static readonly IReadOnlyList<string> Offers =
    [
        "sections", "showInFinder", "logOut", "restartServer", "dropFiles", "openSettings",
        "dragFile", "chooseFiles", "chooseFolder", "conversionsEnded", "notify", "notifications", "login",
    ];

    /// <summary>
    ///     The request in <paramref name="json"/> (the message as WebView2 hands it over), or null for anything this
    ///     shell does not offer or that does not read as one.
    /// </summary>
    public static PageRequest? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 1_000_000)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object
                || !body.TryGetProperty("action", out var action)
                || action.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            switch (action.GetString())
            {
                case "sections":
                    return new PageRequest.Sections(body.TryGetProperty("items", out var items) ? PageSection.From(items) : []);
                case "showInFinder":
                    return body.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String
                        ? new PageRequest.ShowInFolder(path.GetString()!)
                        : null;
                case "openSettings":
                    return new PageRequest.OpenSettings();
                case "logOut":
                    return new PageRequest.LogOut();
                case "restartServer":
                    return new PageRequest.RestartServer();
                case "dropFiles":
                    return new PageRequest.DropFiles();
                case "dragFile":
                    return body.TryGetProperty("path", out var dragged) && dragged.ValueKind == JsonValueKind.String
                        ? new PageRequest.DragFile(dragged.GetString()!)
                        : null;
                case "chooseFiles":
                    return new PageRequest.ChooseFiles();
                case "chooseFolder":
                    return new PageRequest.ChooseFolder();
                case "conversionsEnded":
                    var ended = Notifications.ConversionsEnded(body);
                    return new PageRequest.ConversionsEnded(ended.Note, ended.Id);
                case "notify":
                    return Notifications.FromPage(body) is { } asked ? new PageRequest.Notify(asked.Id, asked.Note) : null;
                case "notifications":
                    return new PageRequest.NotificationsAsked();
                case "login":
                    return new PageRequest.Login();
                default:
                    return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Whether <paramref name="source"/>, the address of the document that sent a message, is the server's page:
    ///     its scheme, host and port. A page navigated elsewhere is not listened to.
    /// </summary>
    public static bool IsFromServer(string? source, Uri server)
        => Uri.TryCreate(source, UriKind.Absolute, out var uri) && Navigation.IsServer(uri, server);
}

/// <summary>Where the window goes when the page asks to go somewhere.</summary>
public enum NavigationVerdict
{
    /// <summary>The UI: it opens in the window.</summary>
    Allow,

    /// <summary>Another site, or an e-mail address: the default browser or mail app, never this window.</summary>
    OpenOutside,

    /// <summary>Anything else (<c>data:</c>, <c>blob:</c>, <c>file:</c>, <c>javascript:</c>): not opened at all.</summary>
    Refuse,
}

/// <summary>
///     Only the UI opens in the window, so that no other page ever shares a window with its login. As the Mac's
///     <c>decidePolicyFor</c> in MainWindow.swift.
/// </summary>
public static class Navigation
{
    /// <summary>
    ///     Where <paramref name="address"/> goes: the window's own page or a new window when <paramref name="frame"/> is
    ///     false, a frame inside the page when it is true. The API's files (<see cref="IsApi"/>) are never the window's
    ///     page, only a frame's.
    /// </summary>
    public static NavigationVerdict Decide(string? address, Uri server, bool frame = false)
    {
        if (address is "about:blank" or "about:srcdoc")
        {
            return NavigationVerdict.Allow;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            return NavigationVerdict.Refuse;
        }

        if (IsServer(uri, server))
        {
            return frame || !IsApi(uri) ? NavigationVerdict.Allow : NavigationVerdict.Refuse;
        }

        return uri.Scheme is "http" or "https" or "mailto" ? NavigationVerdict.OpenOutside : NavigationVerdict.Refuse;
    }

    /// <summary>
    ///     Whether <paramref name="uri"/> is the server's API (<c>/api/...</c>). What it serves came from other users (a
    ///     download, the cover in a file's tags), so it is never the window's page, which holds the UI's login: opened
    ///     as one (an image's Open in new window, a link), it would run on the UI's origin. A frame may still load it,
    ///     as the archive download does. The server answers every path whatever its case, and decodes <c>%61pi</c>
    ///     before routing, so the test is on the decoded path, in any case. As <c>PageAddress</c> in the Mac app.
    /// </summary>
    public static bool IsApi(Uri uri)
    {
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        var first = path.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.Equals(first, "api", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether <paramref name="uri"/> is at the server's own address: its scheme, host and port.</summary>
    public static bool IsServer(Uri uri, Uri server)
        => uri.IsAbsoluteUri
            && string.Equals(uri.Scheme, server.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(uri.Host, server.Host, StringComparison.OrdinalIgnoreCase)
            && uri.Port == server.Port;
}

/// <summary>What the shell puts into the page before any of the page's own script runs.</summary>
public static class ShellScript
{
    /// <summary>
    ///     The page's login, under the key the page keeps it (src/web/src/config.js), in session storage, so that it
    ///     goes with the web view; and what the shell is and takes (<c>window.cratedigShell</c>). Only in the main
    ///     frame and only on the server's page: WebView2 runs a document-start script in every frame and on every
    ///     page, so the script checks where it is itself.
    /// </summary>
    public static string Inject(string token, Uri server, IEnumerable<string> offers)
    {
        var origin = server.GetLeftPart(UriPartial.Authority);
        var list = string.Join(", ", offers.Select(Quote));

        return "(() => {\n"
            + $"  if (window !== window.top || location.origin !== {Quote(origin)}) return;\n"
            + $"  try {{ sessionStorage.setItem('slskd-token', {Quote(token)}); }} catch {{}}\n"
            + $"  window.cratedigShell = {{ platform: 'windows', offers: [{list}] }};\n"
            + "})();";
    }

    /// <summary>A string as JavaScript reads it: quoted, and with nothing in it that could end the script early.</summary>
    public static string Quote(string value) => JsonSerializer.Serialize(value);
}
