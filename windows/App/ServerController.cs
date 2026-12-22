// <copyright file="ServerController.cs" company="Robert S.">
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
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cratedig.Desktop;

namespace Cratedig.Shell;

internal enum ServerState
{
    Stopped,
    Starting,
    Running,
    Failed,
}

/// <summary>
///     The server, run as the app's own child under <c>--profile desktop</c>, in a job that ends it with the app. Its
///     output is read all the time and its last lines kept; it is started again when it stops on its own, three times
///     in five minutes. As the Mac's ServerController.swift.
/// </summary>
internal sealed class ServerController : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly Paths paths;
    private readonly Dispatcher dispatcher;
    private readonly JobObject job = new();
    private readonly OutputTail output = new(200);
    private readonly RestartPolicy restarts = new();
    private Process? process;
    private bool stopping;
    private ServerState state = ServerState.Stopped;

    public ServerController(Paths paths, DesktopSettings settings, Dispatcher dispatcher)
    {
        this.paths = paths;
        this.dispatcher = dispatcher;
        Settings = settings;

        // a key no server holds, until one is started with its own (Start)
        Api = NewApi(settings, HealthProof.NewKey());
    }

    /// <summary>Called on the UI thread whenever <see cref="State"/> changes.</summary>
    public event Action<ServerState>? StateChanged;

    public DesktopSettings Settings { get; private set; }

    /// <summary>The server's API, with the window's login and the running server's key (<see cref="HealthProof"/>).</summary>
    public ServerApi Api { get; private set; }

    /// <summary>Why it failed, when it has.</summary>
    public string? Failure { get; private set; }

    /// <summary>Whether the failure looks like Windows refusing a folder (Controlled folder access).</summary>
    public bool FolderRefused { get; private set; }

    /// <summary>Only ever changed on the UI thread.</summary>
    public ServerState State
    {
        get => state;
        private set
        {
            state = value;
            StateChanged?.Invoke(value);
        }
    }

    /// <summary>Where finished downloads go.</summary>
    public string Downloads => ServerEnvironment.Downloads(Settings, paths, System.Environment.GetEnvironmentVariable);

    /// <summary>The server's last lines of output, for when it fails.</summary>
    public string LastOutput(int lines) => output.Last(lines);

    /// <summary>The running server's process id, for the debug bridge.</summary>
    public int? ProcessId => process is { HasExited: false } running ? running.Id : null;

    /// <summary>Whether the running server is in the app's job, for the debug bridge.</summary>
    public bool? InJob => process is { HasExited: false } running ? job.Holds(running) : null;

    // ---- starting ----

    public void Start()
    {
        stopping = false;
        State = ServerState.Starting;

        try
        {
            Directory.CreateDirectory(paths.Home);
            StopLeftoverServer(paths);

            // the server makes its default folders itself, but refuses one it is given that is not there
            try
            {
                Directory.CreateDirectory(Downloads);
                Directory.CreateDirectory(paths.Incomplete);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Fail($"cratedig could not make its downloads folder, {Downloads}: {e.Message}", folderRefused: e is UnauthorizedAccessException);
                return;
            }

            if (!File.Exists(paths.Server))
            {
                Fail($"cratedig's server is missing: {paths.Server}. Reinstall cratedig.", folderRefused: false);
                return;
            }

            var info = new ProcessStartInfo(paths.Server)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = paths.Home,
            };
            info.ArgumentList.Add("--profile");
            info.ArgumentList.Add("desktop");

            info.Environment.Clear();
            foreach (var (name, value) in ServerEnvironmentNow())
            {
                info.Environment[name] = value;
            }

            // a key for this start only, which the server takes out of its environment as it starts: the password goes
            // only to the server that proves it holds it (HealthProof)
            var key = HealthProof.NewKey();
            info.Environment[HealthProof.KeyVariable] = HealthProof.KeyText(key);
            Api = NewApi(Settings, key);

            var started = new Process { StartInfo = info, EnableRaisingEvents = true };
            started.OutputDataReceived += (_, e) => output.Add(e.Data);
            started.ErrorDataReceived += (_, e) => output.Add(e.Data);
            started.Exited += (_, _) => dispatcher.InvokeAsync(() => Exited(started));

            started.Start();

            // at once, before it starts anything of its own; a server that cannot be put in the job is not left running
            // outside it
            try
            {
                job.Assign(started);
            }
            catch (Win32Exception)
            {
                started.Kill(entireProcessTree: true);
                started.Dispose();
                throw;
            }
            started.BeginOutputReadLine();
            started.BeginErrorReadLine();

            process = started;
            File.WriteAllText(paths.PidFile, started.Id.ToString(CultureInfo.InvariantCulture));
            ShellLog.Write($"server started, process {started.Id}, UI on port {Settings.Port}");

            _ = WaitUntilHealthyAsync(started);
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Fail($"cratedig could not start its server: {e.Message}", folderRefused: false);
        }
    }

    /// <summary>The server's environment (<see cref="ServerEnvironment.Build"/>), from this process's own.</summary>
    private Dictionary<string, string> ServerEnvironmentNow()
    {
        var inherited = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in System.Environment.GetEnvironmentVariables())
        {
            inherited[(string)entry.Key] = entry.Value as string ?? string.Empty;
        }

        return ServerEnvironment.Build(Settings, paths, Downloads, inherited, TimeZones.Iana(TimeZoneInfo.Local, RegionInfo.CurrentRegion.TwoLetterISORegionName), File.Exists);
    }

    private static ServerApi NewApi(DesktopSettings settings, byte[] key)
        => new(Http, ServerApi.Address(settings.Port), settings.WebUsername, settings.WebPassword, key);

    private async Task WaitUntilHealthyAsync(Process started)
    {
        // by the time that has passed, not Windows' clock, which may be set meanwhile (SteadyClock)
        var deadline = SteadyClock.App.Now.AddMinutes(2);
        var api = Api;
        var other = false;

        while (SteadyClock.App.Now < deadline && !started.HasExited)
        {
            var answer = await api.CheckAsync().ConfigureAwait(false);
            if (answer == ServerAnswer.NotOurs && !other)
            {
                other = true;
                ShellLog.Write($"something other than cratedig's server answers on port {Settings.Port}");
            }

            if (answer == ServerAnswer.Ours)
            {
                await dispatcher.InvokeAsync(() =>
                {
                    if (process == started && State == ServerState.Starting)
                    {
                        State = ServerState.Running;
                    }
                });
                return;
            }

            await Task.Delay(250).ConfigureAwait(false);
        }

        if (!started.HasExited)
        {
            await dispatcher.InvokeAsync(() =>
            {
                if (process == started)
                {
                    Fail(
                        other
                            ? $"Another program answers on port {Settings.Port}, the port cratedig's server uses. Quit cratedig and open it again: it then moves to a free port."
                            : "cratedig's server started but did not answer within two minutes.",
                        folderRefused: false);
                }
            });
        }
    }

    private void Fail(string message, bool folderRefused)
    {
        Failure = message;
        FolderRefused = folderRefused;
        ShellLog.Write($"server failed: {message}");
        State = ServerState.Failed;
    }

    // ---- exiting ----

    private void Exited(Process exited)
    {
        if (exited != process)
        {
            return;
        }

        // not disposed here: a stop may still be waiting on it (StopAsync), and it holds nothing but its handle
        process = null;
        TryDelete(paths.PidFile);
        var code = exited.ExitCode;
        ShellLog.Write($"server exited with code {code}{(stopping ? ", as asked" : string.Empty)}");

        if (stopping)
        {
            State = ServerState.Stopped;
            return;
        }

        if (State == ServerState.Running)
        {
            // it ran, then stopped: start it again, a few times, then say so rather than loop
            if (restarts.Next(SteadyClock.App.Now) is TimeSpan delay)
            {
                State = ServerState.Starting;
                var timer = new DispatcherTimer(delay, DispatcherPriority.Normal, (sender, _) =>
                {
                    ((DispatcherTimer)sender!).Stop();
                    if (!stopping && process is null)
                    {
                        Start();
                    }
                }, dispatcher);
                timer.Start();
                return;
            }

            Fail($"cratedig's server keeps stopping (exit code {code}).", folderRefused: false);
            return;
        }

        var text = output.Text;
        Fail(
            $"cratedig's server stopped while starting (exit code {code}).",
            folderRefused: text.Contains("Access to the path", StringComparison.Ordinal) && text.Contains("denied", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Stops the server: its own Shut Down with the window's login, then up to <paramref name="timeout"/> for it to
    ///     exit, then the job ended, which takes the server and anything it started.
    /// </summary>
    public async Task StopAsync(TimeSpan timeout)
    {
        stopping = true;

        var running = process;
        if (running is null || running.HasExited)
        {
            State = ServerState.Stopped;
            return;
        }

        bool asked;
        using (var asking = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
        {
            asked = await Api.ShutDownAsync(asking.Token);
        }

        if (!asked)
        {
            ShellLog.Write("server did not take the shut down; ending its job");
        }
        else
        {
            ShellLog.Write("server asked to shut down");
            if (!await ExitsWithinAsync(running, timeout))
            {
                ShellLog.Write($"server still running after {timeout.TotalSeconds:0} s; ending its job");
            }
        }

        // the server, and any ffmpeg it left behind
        job.Terminate();

        // the Exited event sets the state; a moment for it to arrive
        for (var i = 0; i < 50 && process is not null; i++)
        {
            await Task.Delay(100);
        }

        if (process is null)
        {
            State = ServerState.Stopped;
        }
    }

    /// <summary>
    ///     Whether <paramref name="running"/> exits within <paramref name="timeout"/>. It may have already, and been let
    ///     go of (<see cref="Exited"/>): the server's own Shut Down is quick.
    /// </summary>
    private async Task<bool> ExitsWithinAsync(Process running, TimeSpan timeout)
    {
        if (process != running)
        {
            return true;
        }

        using var waiting = new CancellationTokenSource(timeout);
        try
        {
            await running.WaitForExitAsync(waiting.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            // it exited, and nothing is left to wait on
            return true;
        }
    }

    /// <summary>
    ///     Starts the server again with <paramref name="settings"/>: the account and the shares are read when it starts.
    ///     The state is Starting from here on, not only once the old server has gone; the old one is stopped with the
    ///     login and port it was started with.
    /// </summary>
    public async Task RestartAsync(DesktopSettings settings)
    {
        State = ServerState.Starting;
        await StopAsync(TimeSpan.FromSeconds(10));
        Settings = settings;
        Start();
    }

    /// <summary>
    ///     A server left running by a session of this app that ended without stopping it. The job sees to that in all
    ///     but the oddest cases; this is the second line. Only our own server is ended: a process id is reused once its
    ///     process is gone, so the program it runs must be ours.
    /// </summary>
    public static void StopLeftoverServer(Paths paths)
    {
        if (!File.Exists(paths.PidFile))
        {
            return;
        }

        try
        {
            if (!int.TryParse(File.ReadAllText(paths.PidFile).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid <= 0)
            {
                return;
            }

            using var leftover = Process.GetProcessById(pid);
            var program = leftover.MainModule?.FileName;
            if (program is null || !string.Equals(Path.GetFullPath(program), Path.GetFullPath(paths.Server), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ShellLog.Write($"ending a server left running, process {pid}");
            leftover.Kill(entireProcessTree: true);
            leftover.WaitForExit(10_000);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
        {
            // gone already, or not ours to see
        }
        finally
        {
            TryDelete(paths.PidFile);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // left for the next start, which checks what it names
        }
    }

    public void Dispose() => job.Dispose();
}
