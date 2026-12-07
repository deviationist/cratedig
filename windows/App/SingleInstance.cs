// <copyright file="SingleInstance.cs" company="Robert S.">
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
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

namespace Cratedig.Shell;

/// <summary>
///     One cratedig per signed-in user: a second launch tells the first to show its window, and exits. macOS gives
///     this for free; Windows does not, and a second copy fails anyway, on WebView2's user data (W0 measured
///     <c>0x8007139F</c>) and on the server's own single-instance lock.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly CancellationTokenSource stopping = new();

    private SingleInstance(Mutex mutex)
    {
        this.mutex = mutex;
    }

    /// <summary>Per session: two users signed in at once each have their own.</summary>
    private static string PipeName => $"cratedig.shell.{Process.GetCurrentProcess().SessionId}";

    /// <summary>This copy, the first in the session; or null when another runs, which has been told to show itself.</summary>
    public static SingleInstance? Claim()
    {
        var mutex = new Mutex(initiallyOwned: true, @"Local\cratedig.shell", out var first);
        if (first)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        TellFirst("show");
        return null;
    }

    /// <summary>Listens for later launches, calling <paramref name="show"/> for each.</summary>
    public void Listen(Action show) => _ = ListenAsync(show);

    private async Task ListenAsync(Action show)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await pipe.WaitForConnectionAsync(stopping.Token).ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                var line = await reader.ReadLineAsync(stopping.Token).ConfigureAwait(false);
                if (line == "show")
                {
                    show();
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException e)
            {
                ShellLog.Write($"single instance: {e.Message}");
                await Task.Delay(500).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Tells the copy already running; first allowing it to come to the front, which Windows lets only the app the user started do.</summary>
    private static void TellFirst(string what)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(5000);

            if (Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var first))
            {
                Native.AllowSetForegroundWindow(first);
            }

            using var writer = new StreamWriter(pipe);
            writer.WriteLine(what);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // the first is starting or stopping: nothing more this copy can do
        }
    }

    public void Dispose()
    {
        stopping.Cancel();
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
