// <copyright file="ConnectivityFirewall.cs" company="Robert S.">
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
using System.Globalization;
using System.Linq;

namespace Cratedig.Desktop;

/// <summary>
///     One of Windows Defender Firewall's rules, as its COM interface gives it (<c>INetFwRule</c>), in plain values.
/// </summary>
/// <param name="Name">The rule's name.</param>
/// <param name="Program">The program it is for (<c>ApplicationName</c>), as Windows keeps it.</param>
/// <param name="Enabled">Whether the rule is on.</param>
/// <param name="Inbound">Whether it is about connections coming in.</param>
/// <param name="Allow">Whether it allows; a rule that does not, blocks.</param>
/// <param name="Profiles">The kinds of network it covers: <see cref="FirewallCheck.Domain"/>, <see cref="FirewallCheck.Private"/>, <see cref="FirewallCheck.Public"/>, added up.</param>
/// <param name="Protocol">6 TCP, 17 UDP, 256 any.</param>
/// <param name="LocalPorts"><c>*</c>, nothing, or a list of ports and ranges.</param>
public sealed record FirewallRule(string Name, string? Program, bool Enabled, bool Inbound, bool Allow, int Profiles, int Protocol, string? LocalPorts);

/// <summary>What the app read of Windows Defender Firewall: the networks in use and the rules for the server.</summary>
/// <param name="CurrentProfiles">The kinds of network the computer is on now, added up.</param>
/// <param name="EnabledProfiles">Those of them the firewall is on for.</param>
/// <param name="BlockAllProfiles">Those of them set to block every incoming connection, allowed apps included.</param>
/// <param name="Rules">The rules that name a program.</param>
public sealed record FirewallReading(int CurrentProfiles, int EnabledProfiles, int BlockAllProfiles, IReadOnlyList<FirewallRule> Rules);

/// <summary>Whether Windows Defender Firewall lets other people connect to the server.</summary>
public enum FirewallState
{
    /// <summary>The rules could not be read.</summary>
    Unknown,

    /// <summary>The firewall is off for the networks in use.</summary>
    Off,

    /// <summary>An allow rule covers every network in use, and nothing blocks.</summary>
    Open,

    /// <summary>No rule for the server: Windows has not asked yet, or its question was never answered.</summary>
    NotAsked,

    /// <summary>
    ///     There are rules for the server, but for another kind of network than the one in use now: Windows' question
    ///     was answered on a private network, say, and this one is public. Blocked here.
    /// </summary>
    OtherNetworks,

    /// <summary>A block rule for the server: what Cancel leaves, and it wins over any allow rule.</summary>
    Blocked,

    /// <summary>
    ///     Windows is asking now: while its question is open it has already added the block rules, which Allow then
    ///     turns into allow rules. Told for a minute after they appear, so "blocked" is not said of an open question.
    /// </summary>
    Asking,

    /// <summary>The firewall blocks every incoming connection on a network in use; no rule changes that.</summary>
    BlocksEverything,
}

/// <summary>The firewall's state in words, and what the app can do about it.</summary>
/// <param name="State">The state.</param>
/// <param name="PublicNetwork">Whether a network in use is marked public in Windows.</param>
/// <param name="Brief">One line, for the notification area's menu.</param>
/// <param name="Text">What it means for the user.</param>
/// <param name="Fix">The fix button's label, or null where there is nothing the app can fix.</param>
public sealed record FirewallView(FirewallState State, bool PublicNetwork, string Brief, string Text, string? Fix)
{
    /// <summary>The state's name as the debug bridge gives it: <c>open</c>, <c>notAsked</c>.</summary>
    public string Key
    {
        get
        {
            var name = State.ToString();
            return char.ToLowerInvariant(name[0]) + name[1..];
        }
    }
}

/// <summary>
///     Decides, from the rules as read, whether others can connect to the server (docs/plans/windows-app.md,
///     "Firewall").
/// </summary>
public static class FirewallCheck
{
    public const int Domain = 1;
    public const int Private = 2;
    public const int Public = 4;

    public const int Tcp = 6;
    public const int AnyProtocol = 256;

    private const string Still = "You can still search and download, but fewer people can connect to you.";

    /// <summary>
    ///     Whether a rule's program is the server. How Windows keeps the path is not documented, so both are compared
    ///     with their variables expanded, backslashes only, no quotation marks, and in any case.
    /// </summary>
    /// <param name="program">The rule's <c>ApplicationName</c>.</param>
    /// <param name="server">The server's full path.</param>
    /// <param name="expand">Expands <c>%NAME%</c> as Windows does (<c>Environment.ExpandEnvironmentVariables</c>).</param>
    public static bool SameProgram(string? program, string server, Func<string, string> expand)
    {
        if (string.IsNullOrWhiteSpace(program))
        {
            return false;
        }

        return string.Equals(Plain(program, expand), Plain(server, expand), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a rule's ports include <paramref name="port"/>: <c>*</c> and nothing mean every port.</summary>
    public static bool Includes(string? ports, int port)
    {
        if (string.IsNullOrWhiteSpace(ports) || ports.Trim() == "*")
        {
            return true;
        }

        foreach (var part in ports.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', 2, StringSplitOptions.TrimEntries);
            if (!int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first))
            {
                continue;
            }

            var last = first;
            if (ends.Length == 2 && !int.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out last))
            {
                continue;
            }

            if (port >= first && port <= last)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The firewall's state for the server at <paramref name="server"/>, listening on TCP <paramref name="port"/>.
    /// </summary>
    /// <param name="reading">What was read, or null where reading failed.</param>
    /// <param name="server">The server's full path.</param>
    /// <param name="port">The port Soulseek listens on.</param>
    /// <param name="expand">Expands <c>%NAME%</c> as Windows does.</param>
    public static FirewallView Decide(FirewallReading? reading, string server, int port, Func<string, string> expand)
        => Describe(State(reading, server, port, expand), reading is not null && (reading.CurrentProfiles & Public) != 0);

    /// <summary>The state alone.</summary>
    public static FirewallState State(FirewallReading? reading, string server, int port, Func<string, string> expand)
    {
        if (reading is null)
        {
            return FirewallState.Unknown;
        }

        var active = reading.CurrentProfiles & reading.EnabledProfiles;
        if (active == 0)
        {
            return FirewallState.Off;
        }

        if ((reading.BlockAllProfiles & active) != 0)
        {
            return FirewallState.BlocksEverything;
        }

        // the rules that decide a connection to the server's port: on, inbound, for the server, TCP or any protocol
        var rules = reading.Rules
            .Where(rule => rule.Enabled && rule.Inbound)
            .Where(rule => rule.Protocol is Tcp or AnyProtocol && Includes(rule.LocalPorts, port))
            .Where(rule => SameProgram(rule.Program, server, expand))
            .ToList();

        // a block rule wins over any allow rule
        if (rules.Any(rule => !rule.Allow && (rule.Profiles & active) != 0))
        {
            return FirewallState.Blocked;
        }

        var allowed = rules.Where(rule => rule.Allow).Aggregate(0, (profiles, rule) => profiles | rule.Profiles);
        if ((allowed & active) == active)
        {
            return FirewallState.Open;
        }

        // Windows' question makes rules for the kind of network in use when it was answered, and for no other:
        // rules there are, but none for here
        return rules.Count > 0 ? FirewallState.OtherNetworks : FirewallState.NotAsked;
    }

    /// <summary>How long block rules that have just appeared are taken as Windows' open question.</summary>
    public static readonly TimeSpan AskingFor = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     Whether block rules that were not there at the last reading are Windows' question, just put: measured, it
    ///     adds them before the question is answered.
    /// </summary>
    public static bool JustAsked(FirewallState? before, FirewallState now)
        => now == FirewallState.Blocked && before is FirewallState.NotAsked or FirewallState.OtherNetworks;

    /// <summary>The words for <paramref name="state"/>.</summary>
    public static FirewallView Describe(FirewallState state, bool publicNetwork)
    {
        const string allow = "Allow cratedig…";
        var marked = publicNetwork ? " Windows has this network marked as public." : string.Empty;

        return state switch
        {
            FirewallState.Open => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: open",
                "Open: Windows Firewall lets other people connect to you.",
                null),
            FirewallState.Off => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: off",
                "Windows Firewall is off for this network, so it stops no one from connecting to you.",
                null),
            FirewallState.NotAsked => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: not allowed yet",
                $"Windows Firewall has not been told to let other people connect to you. When Windows asks about “cratedig server”, choose Allow; or allow it here, which needs an administrator. {Still}{marked}",
                allow),
            FirewallState.OtherNetworks => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: blocked on this network",
                $"Windows Firewall stops other people from connecting to you on this network: its rules for “cratedig server” are for another kind of network. You can allow it here, which needs an administrator. {Still}{marked}",
                allow),
            FirewallState.Blocked => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: blocking cratedig",
                $"Windows Firewall stops other people from connecting to you: its question about “cratedig server” was answered with Cancel, or by someone who is not an administrator. Windows does not ask again, but you can allow it here, which needs an administrator. {Still}{marked}",
                allow),
            FirewallState.Asking => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: waiting for your answer to Windows",
                $"Windows is asking whether “cratedig server” may accept connections. Choose Allow, so that other people can connect to you.{marked}",
                null),
            FirewallState.BlocksEverything => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: blocking all incoming connections",
                $"Windows Firewall is set to block all incoming connections on this network, allowed apps included. That is changed in Windows Security, under Firewall & network protection. {Still}{marked}",
                null),
            _ => new FirewallView(
                state,
                publicNetwork,
                "Windows Firewall: could not be read",
                "cratedig could not read Windows Firewall’s rules, so it cannot say whether other people can connect to you.",
                null),
        };
    }

    private static string Plain(string path, Func<string, string> expand)
    {
        var plain = expand(path.Trim().Trim('"')).Replace('/', '\\');
        return plain.StartsWith(@"\\?\", StringComparison.Ordinal) ? plain[4..] : plain;
    }
}

/// <summary>
///     The fix: the app starts itself again as an administrator, after one UAC prompt, with one argument; that copy
///     removes the server's inbound rules and adds two that allow it, for TCP and for UDP as Windows' own Allow does,
///     with <c>netsh</c>, and exits.
/// </summary>
public static class FirewallFix
{
    /// <summary>The one argument the elevated copy is started with. It takes no other input.</summary>
    public const string Argument = "--allow-server";

    /// <summary>The rule's name, the server's own in Windows' question.</summary>
    public const string RuleName = "cratedig server";

    /// <summary>
    ///     The kinds of network the rule covers, as <c>netsh</c>'s <c>profile=</c> takes them.
    /// </summary>
    /// <remarks>
    ///     Measured on the test VM (Windows 11, 2026-12-06; docs/plans/windows-app.md, "W6, as built"): Windows' own
    ///     Allow makes its rules for the kind of network in use at that moment only, so the app would be closed again
    ///     on the next kind of network the user joins. The fix covers private and public, so that one answer lasts on
    ///     any home or other network; not domain, which a home PC is never on. Still to measure: the same on a network
    ///     Windows has marked public. Change it here only.
    /// </remarks>
    public const string Profiles = "private,public";

    /// <summary>What the elevated copy answers with, as its exit code.</summary>
    public const int Allowed = 0;
    public const int RuleRefused = 1;
    public const int NoServer = 2;

    /// <summary>Windows' error for a UAC prompt answered No (<c>ERROR_CANCELLED</c>).</summary>
    public const int UacRefused = 1223;

    /// <summary>
    ///     <c>netsh</c>'s arguments to remove every inbound rule for a program. For the server: block rules, and
    ///     allow rules for other kinds of network. For the app itself, which listens for nothing and needs no rule:
    ///     the block rules an earlier version's question may have left, with nothing added in their place. No
    ///     <c>profile=</c>, which would match only rules with exactly that list.
    /// </summary>
    public static IReadOnlyList<string> Delete(string program)
        => ["advfirewall", "firewall", "delete", "rule", "name=all", "dir=in", $"program={Checked(program)}"];

    /// <summary>The protocols the fix allows, one rule each, as Windows' own Allow makes them.</summary>
    public static readonly IReadOnlyList<string> Protocols = ["TCP", "UDP"];

    /// <summary>
    ///     <c>netsh</c>'s arguments to add the rule for one of <see cref="Protocols"/>. No <c>localport</c>: the
    ///     listening port can change, and the rule is tied to the program already.
    /// </summary>
    public static IReadOnlyList<string> Add(string server, string protocol)
    {
        if (!Protocols.Contains(protocol))
        {
            throw new ArgumentException("TCP or UDP", nameof(protocol));
        }

        return
        [
            "advfirewall", "firewall", "add", "rule", $"name={RuleName}", "dir=in", "action=allow",
            $"program={Checked(server)}", $"protocol={protocol}", $"profile={Profiles}", "enable=yes",
        ];
    }

    /// <summary>
    ///     What to tell the user after the fix, or null when others can now connect: what the rules say afterwards is
    ///     the result, not the exit code.
    /// </summary>
    /// <param name="exitCode">The elevated copy's exit code, <see cref="UacRefused"/> where it never started, or null where it could not be started at all.</param>
    /// <param name="after">The firewall's state, read again.</param>
    public static string? Outcome(int? exitCode, FirewallState after)
    {
        if (after == FirewallState.Open)
        {
            return null;
        }

        return exitCode switch
        {
            UacRefused => "Nothing was changed: the change needs an administrator’s yes.",
            null => "Nothing was changed: cratedig could not ask Windows for an administrator’s yes.",
            NoServer => "Nothing was changed: cratedig’s server was not found beside the app.",
            RuleRefused => "Windows Firewall did not take the rule.",
            _ => after == FirewallState.BlocksEverything
                ? "The rule is in place, but Windows Firewall still blocks all incoming connections on this network."
                : "The rule is in place, but Windows Firewall still does not let other people connect to you.",
        };
    }

    /// <summary>
    ///     A path as one <c>netsh</c> argument. A Windows path cannot hold a quotation mark; one that does is not a
    ///     path, and is refused before it reaches a command line.
    /// </summary>
    private static string Checked(string server)
    {
        if (!WindowsPath.IsFullyQualified(server) || server.Contains('"') || WindowsPath.HasRelativeParts(server))
        {
            throw new ArgumentException("not a full Windows path", nameof(server));
        }

        return server;
    }
}
