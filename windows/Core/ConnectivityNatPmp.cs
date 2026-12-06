// <copyright file="ConnectivityNatPmp.cs" company="Robert S.">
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
using System.Buffers.Binary;
using System.Net;

namespace Cratedig.Desktop;

/// <summary>
///     NAT-PMP's messages (RFC 6886), as bytes: what is sent to the router's UDP port 5351 and what comes back. The
///     app sends them itself, from a socket connected to the router alone, so that it never listens for anything and
///     Windows Firewall never asks about the app (docs/plans/windows-app.md, "W6, as built").
/// </summary>
public static class NatPmp
{
    /// <summary>The router's UDP port.</summary>
    public const int Port = 5351;

    /// <summary>The request for the router's address outside.</summary>
    public const byte AddressOp = 0;

    /// <summary>The request to map a TCP port.</summary>
    public const byte MapTcpOp = 2;

    /// <summary>How long each try waits for the answer, in milliseconds: doubled every time, about eight seconds in all.</summary>
    public static readonly int[] Waits = [250, 500, 1000, 2000, 4000];

    /// <summary>What the router answered.</summary>
    public abstract record Answer
    {
        private Answer()
        {
        }

        /// <summary>The router's address outside.</summary>
        public sealed record Address(string Ip) : Answer;

        /// <summary>The mapping as the router made it: the port outside it gave, and the lease in seconds.</summary>
        public sealed record Mapped(int Port, int External, int Lifetime) : Answer;

        /// <summary>The router's result code, when not success: 2 is not authorised, which a router with it switched off answers.</summary>
        public sealed record Refused(int Code) : Answer;
    }

    /// <summary>Asks the router's address outside; a router that speaks NAT-PMP answers, which is how one is found.</summary>
    public static byte[] AddressRequest() => [0, AddressOp];

    /// <summary>
    ///     Asks for TCP <paramref name="external"/> outside to be sent to <paramref name="port"/> here for
    ///     <paramref name="lifetime"/> seconds. Lifetime 0, with 0 for the port outside, removes the mapping.
    /// </summary>
    public static byte[] MapRequest(int port, int external, int lifetime)
    {
        if (port is < 1 or > 65535 || external is < 0 or > 65535 || lifetime < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        var request = new byte[12];
        request[1] = MapTcpOp;
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(4), (ushort)port);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(6), (ushort)external);
        BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(8), (uint)lifetime);
        return request;
    }

    /// <summary>
    ///     The router's answer to the request <paramref name="op"/>, or null where <paramref name="data"/> is not
    ///     one: too short, another version's, or an answer to something else.
    /// </summary>
    public static Answer? Parse(ReadOnlySpan<byte> data, byte op)
    {
        if (data.Length < 8 || data[0] != 0 || data[1] != 128 + op)
        {
            return null;
        }

        var result = BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
        if (result != 0)
        {
            return new Answer.Refused(result);
        }

        if (op == AddressOp && data.Length >= 12)
        {
            return new Answer.Address(new IPAddress(data.Slice(8, 4)).ToString());
        }

        if (op == MapTcpOp && data.Length >= 16)
        {
            var lifetime = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
            return new Answer.Mapped(
                BinaryPrimitives.ReadUInt16BigEndian(data[8..]),
                BinaryPrimitives.ReadUInt16BigEndian(data[10..]),
                (int)Math.Min(lifetime, int.MaxValue));
        }

        return null;
    }
}
