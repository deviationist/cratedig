// <copyright file="KeepAwake.cs" company="Robert S.">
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
using System.ComponentModel;
using System.Runtime.InteropServices;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Keeps the PC from sleeping on its own while files are transferring, and lets it again as soon as nothing
///     moves (<see cref="KeepAwakeRule"/>): a power request, which any thread may set and clear and which carries a
///     reason that <c>powercfg /requests</c> shows. <c>SetThreadExecutionState</c> belongs to one thread and gives no
///     reason. Only the system is asked for, never the display.
/// </summary>
/// <remarks>
///     The numbers are the Windows SDK's (<c>winnt.h</c>: <c>POWER_REQUEST_CONTEXT_VERSION</c> 0,
///     <c>POWER_REQUEST_CONTEXT_SIMPLE_STRING</c> 1, and <c>POWER_REQUEST_TYPE</c>, whose second member is
///     <c>PowerRequestSystemRequired</c>; <c>REASON_CONTEXT</c> is in <c>minwinbase.h</c>), read in the headers
///     mingw-w64 ships, 2026-12-06.
/// </remarks>
internal sealed class KeepAwake : IDisposable
{
    private const uint ContextVersion = 0;
    private const uint ContextSimpleString = 0x1;
    private const int SystemRequired = 1;
    private static readonly IntPtr InvalidHandle = new(-1);

    private IntPtr request = IntPtr.Zero;
    private bool failed;

    /// <summary>Whether the PC is being held awake now.</summary>
    public bool IsHolding { get; private set; }

    /// <summary>Holds the PC awake (true) or lets it sleep again (false); asking for what is already so does nothing.</summary>
    public void Hold(bool on)
    {
        if (on == IsHolding || (on && !Create()))
        {
            return;
        }

        var done = on ? PowerSetRequest(request, SystemRequired) : PowerClearRequest(request, SystemRequired);
        if (!done)
        {
            ShellLog.Write($"the PC could not be {(on ? "kept awake" : "let sleep again")}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
            return;
        }

        IsHolding = on;
        ShellLog.Write(on ? "keeping the PC awake: a file is transferring" : "no longer keeping the PC awake");
    }

    public void Dispose()
    {
        Hold(false);
        if (request != IntPtr.Zero)
        {
            CloseHandle(request);
            request = IntPtr.Zero;
        }

        // nothing is held after this, whatever is asked
        failed = true;
    }

    /// <summary>One request for the app's life, made the first time a file moves.</summary>
    private bool Create()
    {
        if (request != IntPtr.Zero)
        {
            return true;
        }

        if (failed)
        {
            return false;
        }

        var reason = Marshal.StringToHGlobalUni(KeepAwakeRule.Reason);
        try
        {
            var context = new ReasonContext { Version = ContextVersion, Flags = ContextSimpleString, SimpleReasonString = reason };
            var handle = PowerCreateRequest(ref context);
            if (handle == IntPtr.Zero || handle == InvalidHandle)
            {
                failed = true;
                ShellLog.Write($"no power request: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
                return false;
            }

            request = handle;
            return true;
        }
        finally
        {
            // Windows copies the reason when the request is made
            Marshal.FreeHGlobal(reason);
        }
    }

    /// <summary>
    ///     <c>REASON_CONTEXT</c> with its simple string: the union's other member (a module, an id, a count and a
    ///     pointer) is larger, so the struct is padded to the size Windows knows.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ReasonContext
    {
        public uint Version;
        public uint Flags;
        public IntPtr SimpleReasonString;
        public uint Unused1;
        public uint Unused2;
        public IntPtr Unused3;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr PowerCreateRequest(ref ReasonContext context);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PowerSetRequest(IntPtr request, int type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PowerClearRequest(IntPtr request, int type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
