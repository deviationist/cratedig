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
using System.Threading;
using System.Threading.Tasks;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Windows Defender Firewall, for the server: its rules read (no administrator needed), and the fix, which is
///     Windows' own <c>netsh.exe</c> started as an administrator with fixed arguments, after a UAC prompt for each
///     command (docs/plans/windows-app.md, "Firewall"). Never this app's own program, which sits in a folder the user
///     can write to. What the rules mean, and the words for it, are windows/Core's <see cref="FirewallCheck"/> and
///     <see cref="FirewallFix"/>.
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
    ///     The fix for the server at <paramref name="server"/>, listening on TCP <paramref name="port"/>: the rules read
    ///     again, then each of <see cref="FirewallFix.Steps"/> run by Windows' own <c>netsh.exe</c> as an administrator,
    ///     which Windows asks the user about (UAC) each time. <see cref="FirewallFix.Allowed"/> when the rule was added;
    ///     <see cref="FirewallFix.UacRefused"/> where the user said no; another of <see cref="FirewallFix"/>'s answers,
    ///     or null where netsh could not be started.
    /// </summary>
    public static async Task<int?> AllowAsync(string server, int port)
    {
        if (!File.Exists(server))
        {
            return FirewallFix.NoServer;
        }

        IReadOnlyList<IReadOnlyList<string>> steps;
        try
        {
            var reading = await Task.Run(() => Read(server));
            steps = FirewallFix.Steps(reading, server, port, Environment.ExpandEnvironmentVariables);
        }
        catch (ArgumentException e)
        {
            ShellLog.Write($"firewall: no rule for this server or port: {e.Message}");
            return FirewallFix.RuleRefused;
        }

        int? answer = null;
        foreach (var step in steps)
        {
            answer = await ElevatedNetshAsync(step);
            if (answer is null or FirewallFix.UacRefused)
            {
                return answer;
            }
        }

        // the last step adds the rule; a delete before it answers 1 where no rule matched, which is fine
        return answer == 0 ? FirewallFix.Allowed : FirewallFix.RuleRefused;
    }

    /// <summary>
    ///     <c>%SystemRoot%\System32\netsh.exe</c> started as an administrator with <paramref name="arguments"/>, and
    ///     waited for. Its exit code; <see cref="FirewallFix.UacRefused"/> where the user said no; null where it could
    ///     not be started or did not finish in a minute. The path is the system folder's, from Windows
    ///     (<see cref="Environment.SystemDirectory"/>), and the arguments are fixed before the prompt shows them.
    /// </summary>
    private static async Task<int?> ElevatedNetshAsync(IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var netsh = Process.Start(start);
            if (netsh is null)
            {
                return null;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            try
            {
                await netsh.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                ShellLog.Write("firewall: netsh did not finish in a minute");
                return null;
            }

            ShellLog.Write($"firewall: netsh {arguments[2]} answered {netsh.ExitCode}");
            return netsh.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == FirewallFix.UacRefused)
        {
            ShellLog.Write("firewall: the UAC prompt was refused");
            return FirewallFix.UacRefused;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            ShellLog.Write($"firewall: netsh could not be started as an administrator: {e.Message}");
            return null;
        }
    }

}
