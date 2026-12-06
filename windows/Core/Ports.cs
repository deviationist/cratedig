// <copyright file="Ports.cs" company="Robert S.">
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
using System.Net;
using System.Net.Sockets;

namespace Cratedig.Desktop;

/// <summary>The UI's port and Soulseek's, as the Mac app chooses them (<c>Port</c> in Settings.swift).</summary>
public static class Ports
{
    /// <summary>slskd's own UI port, when it is free: the one anyone who has run slskd expects.</summary>
    public const int Preferred = 5030;

    /// <summary>slskd's own port for Soulseek's peers, never chosen (see <see cref="ListenFirst"/>).</summary>
    public const int Soulseek = 50300;

    /// <summary>
    ///     Where the app's Soulseek port is chosen from, at random: 50301 to 50399. Another Soulseek client in the house
    ///     has most likely been given 50300 on the router, and listening there too would hand it this app's connections.
    /// </summary>
    public const int ListenFirst = Soulseek + 1;

    public const int ListenLast = Soulseek + 99;

    /// <summary>
    ///     Whether nothing holds <paramref name="port"/>: on 127.0.0.1, or on every interface when
    ///     <paramref name="anywhere"/>. It binds as the server would, so a port Windows keeps for Hyper-V or WSL counts
    ///     as taken although nothing listens on it.
    /// </summary>
    public static bool IsFree(int port, bool anywhere = false)
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

            if (OperatingSystem.IsWindows())
            {
                // on Windows a shared bind could succeed beside a listener that did not ask for exclusive use
                socket.ExclusiveAddressUse = true;
            }
            else
            {
                // as a server's socket does: connections still closing on the port do not make it taken
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            }

            socket.Bind(new IPEndPoint(anywhere ? IPAddress.Any : IPAddress.Loopback, port));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>A free port from a range nothing well-known uses, for a UI whose port is taken.</summary>
    public static int Free(Func<int, bool, bool> isFree)
    {
        for (var i = 0; i < 200; i++)
        {
            var port = Random.Shared.Next(40000, 49001);
            if (isFree(port, false))
            {
                return port;
            }
        }

        return 40000;
    }
}
