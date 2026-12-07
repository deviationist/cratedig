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
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cratedig.Desktop;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>
///     Opens Soulseek's port on the home router, so other people can connect to this computer: the Mac's
///     PortMapper.swift, where the Mac has the system's own port mapping.
/// </summary>
/// <remarks>
///     <para>
///         What to ask and when is <see cref="RouterPort"/>'s, in windows/Core, tested there. This is the thin part:
///         it passes each request to the router and each answer back, on the app's own thread, tells the time every
///         second, and says when the network changes or the computer wakes.
///     </para>
///     <para>
///         The app must never listen for anything: a program that does makes Windows Firewall ask about it, and the
///         app would then put a second question beside the server's (measured; docs/plans/windows-app.md, "W6, as
///         built"). So no library that searches by listening:
///     </para>
///     <list type="bullet">
///         <item>
///             UPnP goes through Windows' own UPnP NAT interface (<c>HNetCfg.NATUPnP</c>,
///             <c>IStaticPortMappingCollection</c>): Windows' SSDP service does the search. It knows no leases: its
///             mappings stay until removed, and are asked for again every half hour all the same.
///         </item>
///         <item>
///             NAT-PMP is spoken here (<see cref="NatPmp"/>), from a UDP socket connected to the gateway's port 5351
///             alone: answers come back on the flow the request opened. No announcements are listened for.
///         </item>
///     </list>
/// </remarks>
internal sealed class PortMapper : IRouter, IDisposable
{
    /// <summary>How long Quit waits for the router to remove the mapping.</summary>
    private static readonly TimeSpan RemoveLimit = TimeSpan.FromSeconds(2);

    /// <summary>When Windows is asked for a UPnP router again, in seconds from the start: its search takes a moment.</summary>
    private static readonly int[] UpnpTries = [0, 3, 7, 12];

    /// <summary>UPnP's "no such entry", told when the router does not hold the mapping it took.</summary>
    private const int NoSuchEntry = 714;

    // Windows' UPnP interface, one call at a time, off the app's thread
    private static readonly SemaphoreSlim Upnp = new(1, 1);

    private readonly Dispatcher dispatcher;
    private readonly RouterPort machine;
    private readonly DispatcherTimer clock;
    private Task removal = Task.CompletedTask;

    // each search has a number: what an earlier one finds is not passed on
    private int search;

    /// <param name="dispatcher">The app's thread.</param>
    /// <param name="move">Moves the port Soulseek listens on, as <see cref="RouterPort"/> asks.</param>
    public PortMapper(Dispatcher dispatcher, Func<int?, int?> move)
    {
        this.dispatcher = dispatcher;
        machine = new RouterPort(this, MainRouteVpn, move, ShellLog.Write);
        machine.Changed += status => Changed?.Invoke(status);
        clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => machine.Advance(Now), dispatcher);
        clock.Stop();

        NetworkChange.NetworkAddressChanged += NetworkChanged;
        SystemEvents.PowerModeChanged += PowerChanged;
    }

    /// <summary>Called on the app's thread as the status changes.</summary>
    public event Action<RouterStatus>? Changed;

    public RouterStatus Status => machine.Status;

    /// <summary>The port held open, or asked for; null when off.</summary>
    public int? Port => machine.Port;

    /// <summary>
    ///     The time the schedule runs on: the time that has passed, not Windows' clock, which is set while the app runs.
    ///     A clock put back eight hours would otherwise hold every retry and renewal for eight hours.
    /// </summary>
    private static DateTimeOffset Now => SteadyClock.App.Now;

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
            ShellLog.Write("router port: the router did not remove the mapping in time");
        }
    }

    public void Dispose()
    {
        clock.Stop();
        search += 1;
        NetworkChange.NetworkAddressChanged -= NetworkChanged;
        SystemEvents.PowerModeChanged -= PowerChanged;
    }

    // ---- what RouterPort asks ----

    void IRouter.Discover()
    {
        search += 1;
        var mine = search;

        // NAT-PMP: every gateway is asked its address outside; one that answers speaks it
        foreach (var gateway in Gateways())
        {
            _ = LookAsync(mine, new RouterDevice(RouterProtocol.NatPmp, gateway.ToString()), async () =>
                await ExchangeAsync(gateway, NatPmp.AddressRequest(), NatPmp.AddressOp).ConfigureAwait(false) is NatPmp.Answer.Address);
        }

        // UPnP: Windows has a list of mappings when its own search has found a router that takes them
        _ = LookAsync(mine, new RouterDevice(RouterProtocol.Upnp, "Windows"), async () =>
        {
            var started = Now;
            foreach (var second in UpnpTries)
            {
                var wait = started.AddSeconds(second) - Now;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait).ConfigureAwait(false);
                }

                if (mine != Volatile.Read(ref search))
                {
                    return false;
                }

                if (await UpnpAsync(mappings => mappings is not null, RouterPort.Patience).ConfigureAwait(false))
                {
                    return true;
                }
            }

            return false;
        });
    }

    void IRouter.StopDiscovery() => search += 1;

    void IRouter.Map(int request, RouterDevice device, int port, int lifetime) => Ask(request, async () =>
    {
        if (device.Protocol == RouterProtocol.NatPmp)
        {
            return await ExchangeAsync(IPAddress.Parse(device.Address), NatPmp.MapRequest(port, port, lifetime), NatPmp.MapTcpOp) switch
            {
                NatPmp.Answer.Mapped mapped => () => machine.Mapped(request, mapped.External, mapped.Lifetime, Now),
                NatPmp.Answer.Refused refused => () => machine.Failed(request, RouterFailure.Refused, refused.Code, Now),
                _ => () => machine.Failed(request, RouterFailure.Transport, 0, Now),
            };
        }

        var here = LocalAddress();
        var conflict = await UpnpAsync(mappings =>
        {
            if (mappings is null || here is null)
            {
                throw new InvalidOperationException("no UPnP router, or no address of this computer's");
            }

            if (Entry(mappings, port) is { } held)
            {
                dynamic entry = held;
                if (!string.Equals(entry.InternalClient as string, here, StringComparison.OrdinalIgnoreCase))
                {
                    // another computer holds the port
                    return true;
                }

                if ((int)entry.InternalPort == port && (bool)entry.Enabled)
                {
                    return false;
                }

                Invoke(mappings, "Remove", port, "TCP");
            }

            Invoke(mappings, "Add", port, "TCP", port, here, true, "cratedig");
            return false;
        });

        // Windows' interface takes no lease: the mapping stays until removed (lifetime 0)
        return conflict
            ? () => machine.Failed(request, RouterFailure.Refused, RouterPort.Conflict, Now)
            : () => machine.Mapped(request, port, 0, Now);
    });

    void IRouter.Confirm(int request, RouterDevice device, int port) => Ask(request, async () =>
    {
        var here = LocalAddress();
        var held = await UpnpAsync(mappings => mappings is not null
            && Entry(mappings, port) is { } entry
            && string.Equals(((dynamic)entry).InternalClient as string, here, StringComparison.OrdinalIgnoreCase));

        return held
            ? () => machine.Confirmed(request, Now)
            : () => machine.Failed(request, RouterFailure.Refused, NoSuchEntry, Now);
    });

    void IRouter.AskAddress(int request, RouterDevice device) => Ask(request, async () =>
    {
        string? address;
        if (device.Protocol == RouterProtocol.NatPmp)
        {
            address = await ExchangeAsync(IPAddress.Parse(device.Address), NatPmp.AddressRequest(), NatPmp.AddressOp) is NatPmp.Answer.Address answer
                ? answer.Ip
                : null;
        }
        else
        {
            var port = machine.Port ?? 0;
            address = await UpnpAsync(mappings => mappings is not null && Entry(mappings, port) is { } entry
                ? ((dynamic)entry).ExternalIPAddress as string
                : null);
        }

        return IPAddress.TryParse(address, out _)
            ? () => machine.Address(request, address, Now)
            : () => machine.Failed(request, RouterFailure.Transport, 0, Now);
    });

    void IRouter.Unmap(RouterDevice device, int port, int external) => removal = RemoveAsync(device, port, external);

    private static async Task RemoveAsync(RouterDevice device, int port, int external)
    {
        try
        {
            if (device.Protocol == RouterProtocol.NatPmp)
            {
                // lifetime 0, and 0 for the port outside: the mapping of this port is removed
                await ExchangeAsync(IPAddress.Parse(device.Address), NatPmp.MapRequest(port, 0, 0), NatPmp.MapTcpOp).ConfigureAwait(false);
            }
            else
            {
                await UpnpAsync(
                    mappings =>
                    {
                        if (mappings is not null)
                        {
                            Invoke(mappings, "Remove", external, "TCP");
                        }

                        return true;
                    },
                    RemoveLimit).ConfigureAwait(false);
            }

            ShellLog.Write($"router port: mapping of {external} removed");
        }
        catch (Exception e)
        {
            ShellLog.Write($"router port: mapping of {external} not removed: {e.Message}");
        }
    }

    /// <summary>One request to the router, with its answer, or what became of it, passed back on the app's thread.</summary>
    private async void Ask(int request, Func<Task<Action>> call)
    {
        Action answer;
        try
        {
            answer = await call().WaitAsync(RouterPort.CallLimit).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            answer = () => machine.Failed(request, RouterFailure.TimedOut, 0, Now);
        }
        catch (COMException e)
        {
            // the router's refusal, as Windows passes it on: the number is the end of its error code
            ShellLog.Write($"router port: Windows' UPnP: 0x{e.HResult:X8}: {e.Message}");
            answer = () => machine.Failed(request, RouterFailure.Refused, e.HResult & 0xFFFF, Now);
        }
        catch (Exception e)
        {
            ShellLog.Write($"router port: {e.GetType().Name}: {e.Message}");
            answer = () => machine.Failed(request, RouterFailure.Transport, 0, Now);
        }

        _ = dispatcher.InvokeAsync(answer);
    }

    /// <summary>One way of finding a router: when it finds one, and the search is still the current one, the router is told of.</summary>
    private async Task LookAsync(int mine, RouterDevice device, Func<Task<bool>> look)
    {
        try
        {
            if (!await Task.Run(look).ConfigureAwait(false))
            {
                return;
            }
        }
        catch (Exception e)
        {
            // no answer, no socket, no UPnP service: this way found nothing, and the status says so in time
            ShellLog.Write($"router port: no router by {device.Protocol}: {e.GetType().Name}: {e.Message}");
            return;
        }

        _ = dispatcher.InvokeAsync(() =>
        {
            if (mine == search && machine.Port is not null)
            {
                machine.Found(device, Now);
            }
        });
    }

    // ---- NAT-PMP ----

    /// <summary>
    ///     Sends <paramref name="request"/> to the gateway's NAT-PMP port and waits for its answer, asking again as
    ///     the protocol says to. The socket is connected to the gateway alone and bound to nothing by name: it
    ///     takes only the gateway's answers to what it sent, which is not listening, and Windows Firewall does not
    ///     ask about it.
    /// </summary>
    /// <returns>The answer; null where the gateway said it has no such port (it does not speak NAT-PMP).</returns>
    /// <exception cref="TimeoutException">No answer in about eight seconds.</exception>
    private static async Task<NatPmp.Answer?> ExchangeAsync(IPAddress gateway, byte[] request, byte op)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        await socket.ConnectAsync(new IPEndPoint(gateway, NatPmp.Port)).ConfigureAwait(false);
        var buffer = new byte[64];

        foreach (var wait in NatPmp.Waits)
        {
            try
            {
                await socket.SendAsync(request, SocketFlags.None).ConfigureAwait(false);
                using var limit = new CancellationTokenSource(wait);
                while (true)
                {
                    var read = await socket.ReceiveAsync(buffer, SocketFlags.None, limit.Token).ConfigureAwait(false);
                    if (NatPmp.Parse(buffer.AsSpan(0, read), op) is { } answer)
                    {
                        return answer;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // no answer yet: asked again, with twice the wait
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
            {
                return null;
            }
        }

        throw new TimeoutException();
    }

    /// <summary>The gateways of the networks the computer is on, IPv4.</summary>
    private static List<IPAddress> Gateways()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().GatewayAddresses)
                .Select(gateway => gateway.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any))
                .Distinct()
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    // ---- UPnP, through Windows ----

    /// <summary>
    ///     Runs <paramref name="use"/> with Windows' list of the router's port mappings
    ///     (<c>IStaticPortMappingCollection</c>), or with null where Windows knows no UPnP router that takes them. Off
    ///     the app's thread, one call at a time, with a time limit: Windows asks the router while it is called.
    /// </summary>
    private static async Task<T> UpnpAsync<T>(Func<object?, T> use, TimeSpan? limit = null)
    {
        await Upnp.WaitAsync().ConfigureAwait(false);
        var call = Task.Run(() =>
        {
            try
            {
                var type = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
                if (type is null || Activator.CreateInstance(type) is not { } nat)
                {
                    return use(null);
                }

                try
                {
                    return use(type.InvokeMember("StaticPortMappingCollection", BindingFlags.GetProperty, null, nat, null));
                }
                finally
                {
                    Marshal.ReleaseComObject(nat);
                }
            }
            finally
            {
                Upnp.Release();
            }
        });

        return await call.WaitAsync(limit ?? RouterPort.CallLimit).ConfigureAwait(false);
    }

    /// <summary>The router's mapping of TCP <paramref name="port"/> (<c>IStaticPortMapping</c>), or null where it has none.</summary>
    private static object? Entry(object mappings, int port)
    {
        try
        {
            return Invoke(mappings, "Item", port, "TCP", BindingFlags.GetProperty);
        }
        catch (Exception)
        {
            // "not found", in whichever exception Windows' error becomes
            return null;
        }
    }

    /// <summary>A late-bound call; the COM error itself is raised, not its wrapper.</summary>
    private static object? Invoke(object target, string member, params object[] arguments)
    {
        var flags = BindingFlags.InvokeMethod;
        if (arguments.Length > 0 && arguments[^1] is BindingFlags given)
        {
            flags = given;
            arguments = arguments[..^1];
        }

        try
        {
            return target.GetType().InvokeMember(member, flags, null, target, arguments);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    // ---- what the computer tells ----

    private void NetworkChanged(object? sender, EventArgs e) => _ = dispatcher.InvokeAsync(() => machine.NetworkChanged(Now));

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _ = dispatcher.InvokeAsync(() => machine.NetworkChanged(Now));
        }
    }

    // ---- the main route ----

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destination, out uint index);

    /// <summary>
    ///     The adapter the computer's main route uses: Windows' routing table is asked which adapter a public address
    ///     would leave by; nothing is sent.
    /// </summary>
    private static NetworkInterface? MainAdapter()
    {
        try
        {
            // 1.1.1.1, the same in either byte order
            if (GetBestInterface(0x01010101, out var index) != 0)
            {
                return null;
            }

            return NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(candidate =>
                candidate.Supports(NetworkInterfaceComponent.IPv4) && candidate.GetIPProperties().GetIPv4Properties()?.Index == index);
        }
        catch (Exception e) when (e is NetworkInformationException or EntryPointNotFoundException or DllNotFoundException)
        {
            return null;
        }
    }

    /// <summary>The VPN the main route goes through, by its adapter's name, or null when it is none.</summary>
    private static string? MainRouteVpn()
        => MainAdapter() is { } adapter && RouterAddress.IsVpn(adapter.NetworkInterfaceType, adapter.Description) ? adapter.Name : null;

    /// <summary>This computer's address on the main route's network: where the router sends the port.</summary>
    private static string? LocalAddress()
    {
        try
        {
            return MainAdapter()?.GetIPProperties().UnicastAddresses
                .Select(unicast => unicast.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork)?
                .ToString();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }
}
