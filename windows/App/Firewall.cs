// <copyright file="Firewall.cs" company="Robert S.">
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
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Windows Defender Firewall, for the server: its rules read (no administrator needed), and the fix, which is
///     this app started again as an administrator after one UAC prompt (docs/plans/windows-app.md, "Firewall").
///     What the rules mean, and the words for it, are windows/Core's <see cref="FirewallCheck"/>.
/// </summary>
internal static class Firewall
{
    private static readonly int[] Kinds = [FirewallCheck.Domain, FirewallCheck.Private, FirewallCheck.Public];

    /// <summary>
    ///     The firewall as it is now, with the rules for <paramref name="server"/>; null where it could not be read.
    ///     Through <c>HNetCfg.FwPolicy2</c> (<c>INetFwPolicy2</c>), late bound: no interop package. Call it off the
    ///     app's thread: it goes through every rule Windows has.
    /// </summary>
    public static FirewallReading? Read(string server)
    {
        try
        {
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (type is null || Activator.CreateInstance(type) is not { } instance)
            {
                return null;
            }

            try
            {
                dynamic policy = instance;
                var current = (int)policy.CurrentProfileTypes;
                var enabled = 0;
                var blockAll = 0;

                foreach (var kind in Kinds)
                {
                    if ((current & kind) == 0)
                    {
                        continue;
                    }

                    // properties that take the kind of network: asked by name, which late binding always takes
                    if (Indexed(type, instance, "FirewallEnabled", kind))
                    {
                        enabled |= kind;
                    }

                    if (Indexed(type, instance, "BlockAllInboundTraffic", kind))
                    {
                        blockAll |= kind;
                    }
                }

                var rules = new List<FirewallRule>();
                foreach (dynamic rule in policy.Rules)
                {
                    try
                    {
                        var program = rule.ApplicationName as string;
                        if (!FirewallCheck.SameProgram(program, server, Environment.ExpandEnvironmentVariables))
                        {
                            continue;
                        }

                        rules.Add(new FirewallRule(
                            Name: rule.Name as string ?? string.Empty,
                            Program: program,
                            Enabled: (bool)rule.Enabled,
                            Inbound: (int)rule.Direction == 1,
                            Allow: (int)rule.Action == 1,
                            Profiles: (int)rule.Profiles,
                            Protocol: (int)rule.Protocol,
                            LocalPorts: rule.LocalPorts as string));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(rule);
                    }
                }

                return new FirewallReading(current, enabled, blockAll, rules);
            }
            finally
            {
                Marshal.ReleaseComObject(instance);
            }
        }
        catch (Exception e)
        {
            // whatever COM or the binder raises: the firewall then reads as "could not be read", and the log says why
            ShellLog.Write($"firewall: could not be read: {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    private static bool Indexed(Type type, object policy, string property, int kind)
        => type.InvokeMember(property, BindingFlags.GetProperty, null, policy, [kind]) is true;

    /// <summary>
    ///     Starts this app again as an administrator with <see cref="FirewallFix.Argument"/>, which Windows asks the
    ///     user about (UAC), and waits for it. Its exit code; <see cref="FirewallFix.UacRefused"/> where the user
    ///     said no; null where it could not be started.
    /// </summary>
    public static async Task<int?> AllowAsync()
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            start.ArgumentList.Add(FirewallFix.Argument);

            using var elevated = Process.Start(start);
            if (elevated is null)
            {
                return null;
            }

            await elevated.WaitForExitAsync();
            ShellLog.Write($"firewall: the elevated copy answered {elevated.ExitCode}");
            return elevated.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == FirewallFix.UacRefused)
        {
            ShellLog.Write("firewall: the UAC prompt was refused");
            return FirewallFix.UacRefused;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            ShellLog.Write($"firewall: the elevated copy could not be started: {e.Message}");
            return null;
        }
    }

    /// <summary>
    ///     What the elevated copy does, and all it does: removes every inbound rule for the server beside it and for
    ///     the app itself, then adds the server's allow rules, with <c>netsh</c> run directly. It takes no input: the server's path comes from its
    ///     own folder, which also holds when another account's administrator answered the prompt. Its exit code.
    /// </summary>
    public static int AllowServer()
    {
        var server = Path.GetFullPath(Paths.Resolve(_ => null, string.Empty, string.Empty, string.Empty, AppContext.BaseDirectory).Server);
        if (!File.Exists(server))
        {
            return FirewallFix.NoServer;
        }

        try
        {
            // "no rules match" is fine: its exit code is not looked at
            Netsh(FirewallFix.Delete(server));

            // the app itself listens for nothing and needs no rule; block rules an earlier version's question left
            // for it are removed, and nothing is added in their place
            if (Environment.ProcessPath is { } app)
            {
                Netsh(FirewallFix.Delete(Path.GetFullPath(app)));
            }

            foreach (var protocol in FirewallFix.Protocols)
            {
                if (Netsh(FirewallFix.Add(server, protocol)) != 0)
                {
                    return FirewallFix.RuleRefused;
                }
            }

            return FirewallFix.Allowed;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException)
        {
            return FirewallFix.RuleRefused;
        }
    }

    private static int Netsh(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var netsh = Process.Start(start) ?? throw new InvalidOperationException("netsh did not start");
        if (!netsh.WaitForExit(30_000))
        {
            netsh.Kill();
            return -1;
        }

        return netsh.ExitCode;
    }
}
