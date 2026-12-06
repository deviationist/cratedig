// <copyright file="PortMapper.cs" company="Robert S.">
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
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cratedig.Desktop;
using Microsoft.Win32;
using Mono.Nat;

namespace Cratedig.Shell;

/// <summary>
///     Opens Soulseek's port on the home router, so other people can connect to this computer: the Mac's
///     PortMapper.swift, with Mono.Nat (UPnP IGD and NAT-PMP) where the Mac has the system's own.
/// </summary>
/// <remarks>
///     What to ask and when is <see cref="RouterPort"/>'s, in windows/Core, tested there. This is the thin part: it
///     passes each request to Mono.Nat and each answer back, on the app's own thread, tells the time every second,
///     and says when the network changes or the computer wakes. Mono.Nat neither renews nor times out
///     (docs/plans/windows-app.md, "Implementation notes for W5 to W7").
/// </remarks>
internal sealed class PortMapper : IRouter, IDisposable
{
    /// <summary>How long Quit waits for the router to remove the mapping.</summary>
    private static readonly TimeSpan RemoveLimit = TimeSpan.FromSeconds(2);

    private readonly Dispatcher dispatcher;
    private readonly RouterPort machine;
    private readonly DispatcherTimer clock;
    private readonly Dictionary<RouterDevice, INatDevice> devices = [];

    // Mono.Nat's discovery is started and stopped off the app's thread, one call after the other
    private Task discovery = Task.CompletedTask;
    private Task removal = Task.CompletedTask;

    /// <param name="dispatcher">The app's thread.</param>
    /// <param name="move">Moves the port Soulseek listens on, as <see cref="RouterPort"/> asks.</param>
    public PortMapper(Dispatcher dispatcher, Func<int?, int?> move)
    {
        this.dispatcher = dispatcher;
        machine = new RouterPort(this, MainRouteVpn, move, ShellLog.Write);
        machine.Changed += status => Changed?.Invoke(status);
        clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => machine.Advance(Now), dispatcher);
        clock.Stop();

        NatUtility.DeviceFound += DeviceFound;
        NetworkChange.NetworkAddressChanged += NetworkChanged;
        SystemEvents.PowerModeChanged += PowerChanged;
    }

    /// <summary>Called on the app's thread as the status changes.</summary>
    public event Action<RouterStatus>? Changed;

    public RouterStatus Status => machine.Status;

    /// <summary>The port held open, or asked for; null when off.</summary>
    public int? Port => machine.Port;

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    /// <summary>Holds a mapping of TCP <paramref name="port"/> on this computer, asking the router for the same port outside.</summary>
    public void Start(int port)
    {
        machine.Start(port, Now);
        clock.Start();
    }

    /// <summary>Lets the mapping go, and waits a moment for the router to remove it: Quit never waits on a router for long.</summary>
    public async Task StopAsync()
    {
        clock.Stop();
        machine.Stop();

        try
        {
            await removal.WaitAsync(RemoveLimit);
        }
        catch (TimeoutException)
        {
            ShellLog.Write("router port: the router did not remove the mapping in time; its lease ends it");
        }
    }

    public void Dispose()
    {
        clock.Stop();
        NatUtility.DeviceFound -= DeviceFound;
        NetworkChange.NetworkAddressChanged -= NetworkChanged;
        SystemEvents.PowerModeChanged -= PowerChanged;
        Off(NatUtility.StopDiscovery);
    }

    // ---- what RouterPort asks ----

    void IRouter.Discover()
    {
        devices.Clear();

        // no arguments: UPnP and NAT-PMP. It reads the adapters once, here
        Off(() => NatUtility.StartDiscovery());
    }

    void IRouter.StopDiscovery()
    {
        // a mapping being removed goes first: the request may use what the search holds open
        var removing = removal;
        Off(() =>
        {
            removing.Wait(RemoveLimit);
            NatUtility.StopDiscovery();
        });
    }

    void IRouter.Map(int request, RouterDevice device, int port, int lifetime) => Ask(request, device, async router =>
    {
        var mapping = await router.CreatePortMapAsync(new Mapping(Protocol.Tcp, port, port, lifetime, "cratedig")).WaitAsync(RouterPort.CallLimit);

        // NAT-PMP's answer is the router's own: the port and the lease it gave. UPnP's is the request handed back
        return () => machine.Mapped(request, mapping.PublicPort, mapping.Lifetime, Now);
    });

    void IRouter.Confirm(int request, RouterDevice device, int port) => Ask(request, device, async router =>
    {
        var held = await router.GetSpecificMappingAsync(Protocol.Tcp, port).WaitAsync(RouterPort.CallLimit);
        return held.PublicPort == port
            ? () => machine.Confirmed(request, Now)
            : () => machine.Failed(request, RouterFailure.Transport, 0, Now);
    });

    void IRouter.AskAddress(int request, RouterDevice device) => Ask(request, device, async router =>
    {
        var address = await router.GetExternalIPAsync().WaitAsync(RouterPort.CallLimit);
        return () => machine.Address(request, address?.ToString(), Now);
    });

    void IRouter.Unmap(RouterDevice device, int port, int external)
    {
        if (devices.TryGetValue(device, out var router))
        {
            removal = RemoveAsync(router, port, external);
        }
    }

    private static async Task RemoveAsync(INatDevice router, int port, int external)
    {
        try
        {
            await router.DeletePortMapAsync(new Mapping(Protocol.Tcp, port, external)).ConfigureAwait(false);
            ShellLog.Write($"router port: mapping of {external} removed");
        }
        catch (Exception e)
        {
            ShellLog.Write($"router port: mapping of {external} not removed: {e.Message}");
        }
    }

    /// <summary>One request to the router, with its answer, or what became of it, passed back on the app's thread.</summary>
    private async void Ask(int request, RouterDevice device, Func<INatDevice, Task<Action>> call)
    {
        Action answer;
        try
        {
            if (!devices.TryGetValue(device, out var router))
            {
                answer = () => machine.Failed(request, RouterFailure.Transport, 0, Now);
            }
            else
            {
                answer = await call(router);
            }
        }
        catch (MappingException e) when (Code(e) is int code)
        {
            answer = () => machine.Failed(request, RouterFailure.Refused, code, Now);
        }
        catch (TimeoutException)
        {
            answer = () => machine.Failed(request, RouterFailure.TimedOut, 0, Now);
        }
        catch (Exception e)
        {
            // Mono.Nat's own "unknown", a socket's, a web request's
            ShellLog.Write($"router port: {e.GetType().Name}: {e.Message}");
            answer = () => machine.Failed(request, RouterFailure.Transport, 0, Now);
        }

        // the answer of a request made on the app's thread comes back on it; this holds whatever Mono.Nat does
        _ = dispatcher.InvokeAsync(answer);
    }

    /// <summary>
    ///     The router's error code, or null where the failure was not the router's answer. Mono.Nat's enum has no 725
    ///     (only permanent leases): the number is read as it came, and by its name where the number was lost.
    /// </summary>
    private static int? Code(MappingException e)
    {
        if (e.ErrorCode != ErrorCode.Unknown && e.ErrorCode != ErrorCode.Success)
        {
            return (int)e.ErrorCode;
        }

        return e.ErrorText?.Contains("OnlyPermanentLeases", StringComparison.OrdinalIgnoreCase) == true
            ? RouterPort.OnlyPermanentLeases
            : null;
    }

    // ---- what the computer tells ----

    /// <summary>A router answered: on the caller's context for NAT-PMP, on a pool thread for UPnP.</summary>
    private void DeviceFound(object? sender, DeviceEventArgs e)
    {
        var router = e.Device;
        var device = new RouterDevice(
            router.NatProtocol == NatProtocol.Pmp ? RouterProtocol.NatPmp : RouterProtocol.Upnp,
            router.DeviceEndpoint.Address.ToString());

        _ = dispatcher.InvokeAsync(() =>
        {
            if (machine.Port is null)
            {
                return;
            }

            devices[device] = router;
            machine.Found(device, Now);
        });
    }

    private void NetworkChanged(object? sender, EventArgs e) => _ = dispatcher.InvokeAsync(() => machine.NetworkChanged(Now));

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _ = dispatcher.InvokeAsync(() => machine.NetworkChanged(Now));
        }
    }

    private void Off(Action call)
    {
        discovery = discovery.ContinueWith(
            _ =>
            {
                try
                {
                    call();
                }
                catch (Exception e)
                {
                    // no socket to search with: the routers stay silent, and the status says so
                    ShellLog.Write($"router port: discovery: {e.GetType().Name}: {e.Message}");
                }
            },
            TaskScheduler.Default);
    }

    // ---- a VPN ----

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destination, out uint index);

    /// <summary>
    ///     The VPN the computer's main route goes through, by its adapter's name, or null when it is none. Windows'
    ///     routing table is asked which adapter a public address would leave by; nothing is sent.
    /// </summary>
    private static string? MainRouteVpn()
    {
        try
        {
            // 1.1.1.1, the same in either byte order
            if (GetBestInterface(0x01010101, out var index) != 0)
            {
                return null;
            }

            var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(candidate =>
                candidate.Supports(NetworkInterfaceComponent.IPv4) && candidate.GetIPProperties().GetIPv4Properties()?.Index == index);

            return adapter is not null && RouterAddress.IsVpn(adapter.NetworkInterfaceType, adapter.Description) ? adapter.Name : null;
        }
        catch (Exception e) when (e is NetworkInformationException or EntryPointNotFoundException or DllNotFoundException)
        {
            return null;
        }
    }
}
