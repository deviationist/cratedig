// <copyright file="JobObject.cs" company="Robert S.">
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
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cratedig.Shell;

/// <summary>
///     The job the server runs in. Windows ends every process in it when the job's last handle closes, which happens
///     when the shell ends in any way, Task Manager included: the server, and every ffmpeg it started, go with it.
/// </summary>
internal sealed class JobObject : IDisposable
{
    private readonly SafeFileHandle handle;

    public JobObject()
    {
        handle = Native.CreateJobObject(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "could not make a job for the server");
        }

        var limits = new Native.JobObjectExtendedLimitInformationStruct
        {
            BasicLimitInformation = new Native.JobObjectBasicLimitInformation
            {
                LimitFlags = Native.JobObjectLimitKillOnJobClose,
            },
        };

        if (!Native.SetInformationJobObject(
            handle,
            Native.JobObjectExtendedLimitInformation,
            ref limits,
            (uint)Marshal.SizeOf<Native.JobObjectExtendedLimitInformationStruct>()))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "could not set the server's job to end with the app");
        }
    }

    /// <summary>Puts <paramref name="process"/> in the job: the processes it starts from then on are in it too.</summary>
    public void Assign(Process process)
    {
        if (!Native.AssignProcessToJobObject(handle, process.Handle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "could not put the server in its job");
        }
    }

    /// <summary>Whether <paramref name="process"/> is in the job.</summary>
    public bool Holds(Process process)
        => Native.IsProcessInJob(process.Handle, handle, out var result) && result;

    /// <summary>Ends every process in the job, now. The job stays, for the next server.</summary>
    public void Terminate() => Native.TerminateJobObject(handle, 1);

    public void Dispose() => handle.Dispose();
}
