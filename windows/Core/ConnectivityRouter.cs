// <copyright file="ConnectivityRouter.cs" company="Robert S.">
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
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Cratedig.Desktop;

/// <summary>How a router is asked to open a port: UPnP IGD or NAT-PMP.</summary>
public enum RouterProtocol
{
    Upnp,
    NatPmp,
}

/// <summary>
///     A router that answered, by one of its protocols. One that speaks both is found twice, once for each.
/// </summary>
/// <param name="Protocol">The protocol it answered with.</param>
/// <param name="Address">Where it answered from, as text.</param>
public sealed record RouterDevice(RouterProtocol Protocol, string Address);

/// <summary>Why a request to the router came to nothing.</summary>
public enum RouterFailure
{
    /// <summary>The router answered, with an error code.</summary>
    Refused,

    /// <summary>The request did not get to the router, or its answer did not read as one.</summary>
    Transport,

    /// <summary>No answer in the time allowed.</summary>
    TimedOut,
}

/// <summary>
///     What came of asking the router to open Soulseek's port. The Mac's <c>PortMapper.Status</c>.
/// </summary>
public abstract record RouterStatus
{
    private RouterStatus()
    {
    }

    public sealed record Off : RouterStatus;

    /// <summary>Asked; no answer from the router yet.</summary>
    public sealed record Opening : RouterStatus;

    /// <summary>
    ///     Open: people reach this computer at <paramref name="Address"/>:<paramref name="External"/>, which the
    ///     router forwards to <paramref name="Local"/>. The address is null where the router would not say it.
    /// </summary>
    public sealed record Open(string? Address, int Local, int External) : RouterStatus;

    /// <summary>
    ///     The router speaks none of the protocols. The Mac's system can tell; here a router that speaks neither is
    ///     silent, and reads as <see cref="NoAnswer"/>.
    /// </summary>
    public sealed record Unsupported : RouterStatus;

    /// <summary>The router has port mapping switched off, and said so.</summary>
    public sealed record Disabled : RouterStatus;

    /// <summary>
    ///     The router opened the port, but it is itself behind another network address translation, such as an
    ///     internet provider's: nothing on the user's side can open that one.
    /// </summary>
    public sealed record DoubleNat : RouterStatus;

    /// <summary>
    ///     No answer in the time allowed. A router with UPnP and NAT-PMP switched off says nothing at all, so silence
    ///     is the answer, and is told as one. Still asked: an answer that comes later replaces this.
    /// </summary>
    public sealed record NoAnswer : RouterStatus;

    /// <summary>
    ///     No answer, and the computer's main route is a VPN: others reach the user at the VPN's address, which no
    ///     home router can open a port on.
    /// </summary>
    public sealed record Vpn(string Name) : RouterStatus;

    public sealed record Failed(int Code) : RouterStatus;

    /// <summary>The status's name as the debug bridge gives it: <c>open</c>, <c>noAnswer</c>.</summary>
    public string Key
    {
        get
        {
            var name = GetType().Name;
            return char.ToLowerInvariant(name[0]) + name[1..];
        }
    }
}

/// <summary>What the router is asked, one request at a time. The app's side asks Windows' UPnP interface or speaks NAT-PMP; a test's records.</summary>
/// <remarks>
///     Nothing here waits: each request's answer comes back later through <see cref="RouterPort"/>'s
///     <c>Mapped</c>, <c>Confirmed</c>, <c>Address</c> or <c>Failed</c>, with the request's number, or never.
/// </remarks>
public interface IRouter
{
    /// <summary>Starts looking for routers on the networks as they are now. Each found is told to <see cref="RouterPort.Found"/>.</summary>
    void Discover();

    void StopDiscovery();

    /// <summary>
    ///     Asks for TCP <paramref name="port"/> outside to be sent to the same port here, for
    ///     <paramref name="lifetime"/> seconds; 0 is until removed.
    /// </summary>
    void Map(int request, RouterDevice device, int port, int lifetime);

    /// <summary>Asks whether the router holds a mapping of <paramref name="port"/> (UPnP's answer to Map says nothing).</summary>
    void Confirm(int request, RouterDevice device, int port);

    /// <summary>Asks the router's address outside.</summary>
    void AskAddress(int request, RouterDevice device);

    /// <summary>Removes the mapping. No answer is waited for.</summary>
    void Unmap(RouterDevice device, int port, int external);
}

/// <summary>
///     Holds Soulseek's port open on the home router, and says what came of it: the Windows side of the Mac's
///     <c>PortMapper</c>.
/// </summary>
/// <remarks>
///     <para>
///         On the Mac the system discovers the router, renews the mapping, follows the network and removes the
///         mapping when the app ends. Windows has no such thing for apps, so this does: it waits for routers to answer, picks
///         one where a router answers twice, maps, renews at half the lease, starts over when the network changes,
///         and removes the mapping on Quit. Every request has a time limit of its own, since a router that does not
///         answer raises nothing.
///     </para>
///     <para>
///         It holds no clock and no thread: it is told the time with every event and by <see cref="Advance"/>, which
///         the app calls every second. All of it is called on one thread.
///     </para>
/// </remarks>
/// <param name="router">Where requests go.</param>
/// <param name="vpn">The VPN the computer's main route goes through, by name, or null when it is none.</param>
/// <param name="move">
///     Moves the port Soulseek listens on, when the router will not give the one asked: to the port given, or to any
///     other of the range when null. The port now listened on, or null where it stays.
/// </param>
/// <param name="log">Takes a line for the app's log.</param>
public sealed class RouterPort(IRouter router, Func<string?> vpn, Func<int?, int?>? move = null, Action<string>? log = null)
{
    /// <summary>How long routers have to answer before their silence is taken as one. The Mac's.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>How long after the first router answers the others have: one that speaks both protocols answers twice.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    /// <summary>How long one request to the router may take.</summary>
    public static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(10);

    /// <summary>How long the network has to settle after a change before the routers are looked for again.</summary>
    public static readonly TimeSpan NetworkSettle = TimeSpan.FromSeconds(3);

    /// <summary>How long after silence or a refusal the routers are looked for again, quietly.</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromMinutes(10);

    /// <summary>The lease asked for, in seconds: an hour, renewed every half hour.</summary>
    public const int Lifetime = 3600;

    /// <summary>The fewest seconds between renewals, whatever lease the router gave.</summary>
    public const int ShortestRenewal = 30;

    /// <summary>How often the listening port moves for the router, at most. The Mac's.</summary>
    public const int MostMoves = 2;

    /// <summary>UPnP: the router takes only leases that do not end.</summary>
    public const int OnlyPermanentLeases = 725;

    /// <summary>UPnP: another computer holds the port.</summary>
    public const int Conflict = 718;

    /// <summary>NAT-PMP: not authorised, which is what a router with it switched off answers.</summary>
    public const int NotAuthorised = 2;

    private readonly List<RouterDevice> found = [];
    private readonly HashSet<RouterDevice> tried = [];
    private RouterStatus status = new RouterStatus.Off();
    private int? port;
    private RouterDevice? device;
    private Pending? pending;
    private RouterStatus? refusal;
    private DateTimeOffset? chooseAt;
    private DateTimeOffset? silentAt;
    private DateTimeOffset? renewAt;
    private DateTimeOffset? settleAt;
    private DateTimeOffset? retryAt;
    private int requests;
    private int lifetime = Lifetime;
    private int granted;
    private int external;
    private int moves;
    private bool held;
    private bool renewing;

    private enum Step
    {
        Map,
        Confirm,
        Address,
    }

    /// <summary>Called as the status changes.</summary>
    public event Action<RouterStatus>? Changed;

    public RouterStatus Status
    {
        get => status;
        private set
        {
            if (status == value)
            {
                return;
            }

            status = value;
            log?.Invoke($"router port: {RouterWords.Describe(value, brief: true)} [{value}]");
            Changed?.Invoke(value);
        }
    }

    /// <summary>The port held open, or asked for; null when off.</summary>
    public int? Port => port;

    /// <summary>The router in use, once one is chosen.</summary>
    public RouterDevice? Device => device;

    /// <summary>Holds a mapping of TCP <paramref name="wanted"/>, asking the router for the same port outside.</summary>
    public void Start(int wanted, DateTimeOffset now)
    {
        if (port == wanted)
        {
            return;
        }

        Stop();
        port = wanted;
        moves = 0;
        Look(now, quietly: false);
    }

    /// <summary>Lets the mapping go: the router is asked to remove it.</summary>
    public void Stop()
    {
        if (port is not int mapped)
        {
            return;
        }

        if (device is not null && (held || pending is { Step: Step.Map }))
        {
            router.Unmap(device, mapped, held ? external : mapped);
        }

        router.StopDiscovery();
        Forget();
        port = null;
        Status = new RouterStatus.Off();
    }

    /// <summary>A router answered the search.</summary>
    public void Found(RouterDevice answered, DateTimeOffset now)
    {
        if (port is null || found.Contains(answered))
        {
            return;
        }

        found.Add(answered);
        log?.Invoke($"router port: a router answered by {answered.Protocol} at {answered.Address}");

        if (device is null && pending is null)
        {
            chooseAt ??= now + Settle;
        }
    }

    /// <summary>The router took the mapping: the port it gave outside, and for how many seconds (0 is until removed).</summary>
    public void Mapped(int request, int publicPort, int seconds, DateTimeOffset now)
    {
        if (!Answers(request, Step.Map))
        {
            return;
        }

        held = true;
        external = publicPort;
        granted = seconds;

        // UPnP's answer is the request handed back: ask what the router holds
        if (device!.Protocol == RouterProtocol.Upnp)
        {
            Ask(Step.Confirm, now, id => router.Confirm(id, device, port!.Value));
        }
        else
        {
            Ask(Step.Address, now, id => router.AskAddress(id, device));
        }
    }

    /// <summary>The router holds the mapping.</summary>
    public void Confirmed(int request, DateTimeOffset now)
    {
        if (Answers(request, Step.Confirm))
        {
            Ask(Step.Address, now, id => router.AskAddress(id, device!));
        }
    }

    /// <summary>The router's address outside.</summary>
    public void Address(int request, string? address, DateTimeOffset now)
    {
        if (Answers(request, Step.Address))
        {
            Settled(address, now);
        }
    }

    /// <summary>A request came to nothing; <paramref name="code"/> is the router's where it <see cref="RouterFailure.Refused"/>.</summary>
    public void Failed(int request, RouterFailure failure, int code, DateTimeOffset now)
    {
        if (pending is not { } asked || asked.Id != request || device is not { } current)
        {
            return;
        }

        pending = null;
        log?.Invoke($"router port: {asked.Step} by {current.Protocol} {failure}{(failure == RouterFailure.Refused ? $" ({code})" : string.Empty)}");

        // the port is open all the same; only where others reach it is not known
        if (asked.Step == Step.Address)
        {
            Settled(null, now);
            return;
        }

        if (asked.Step == Step.Map && failure == RouterFailure.Refused && current.Protocol == RouterProtocol.Upnp)
        {
            if (code == OnlyPermanentLeases && lifetime != 0)
            {
                lifetime = 0;
                Map(now);
                return;
            }

            if (code == Conflict && Move(null) is int other)
            {
                port = other;
                held = false;
                Map(now);
                return;
            }
        }

        // a mapping that was held and cannot be renewed: the router may be another, or gone
        if (renewing)
        {
            Look(now, quietly: false);
            return;
        }

        if (failure == RouterFailure.Refused)
        {
            refusal ??= current.Protocol == RouterProtocol.NatPmp && code == NotAuthorised
                ? new RouterStatus.Disabled()
                : new RouterStatus.Failed(code);
        }

        held = false;
        device = null;
        Choose(now);
    }

    /// <summary>The computer's network addresses changed, or it woke from sleep: the router may be another.</summary>
    public void NetworkChanged(DateTimeOffset now)
    {
        if (port is not null)
        {
            settleAt = now + NetworkSettle;
        }
    }

    /// <summary>Time has passed: what was due by <paramref name="now"/> is done.</summary>
    public void Advance(DateTimeOffset now)
    {
        if (port is null)
        {
            return;
        }

        if (settleAt <= now)
        {
            Look(now, quietly: false);
            return;
        }

        if (pending is { } asked && asked.Deadline <= now)
        {
            Failed(asked.Id, RouterFailure.TimedOut, 0, now);
        }

        if (chooseAt <= now && device is null && pending is null)
        {
            chooseAt = null;
            Choose(now);
        }

        if (silentAt <= now)
        {
            silentAt = null;
            if (found.Count == 0)
            {
                Status = Silence();
                retryAt = now + Retry;
            }
        }

        if (renewAt <= now && held && pending is null)
        {
            renewAt = null;
            renewing = true;
            Map(now);
        }

        if (retryAt <= now && device is null && pending is null)
        {
            Look(now, quietly: true);
        }
    }

    /// <summary>Looks for routers from the start. Quietly: what was said last stands until there is something new to say.</summary>
    private void Look(DateTimeOffset now, bool quietly)
    {
        Forget();
        router.StopDiscovery();
        router.Discover();
        silentAt = now + Patience;

        if (!quietly)
        {
            Status = new RouterStatus.Opening();
        }
    }

    private void Forget()
    {
        found.Clear();
        tried.Clear();
        device = null;
        pending = null;
        refusal = null;
        chooseAt = silentAt = renewAt = settleAt = retryAt = null;
        lifetime = Lifetime;
        held = false;
        renewing = false;
    }

    /// <summary>
    ///     Takes the next router to ask: NAT-PMP before UPnP, since its answer carries the lease and the port the
    ///     router really gave. When none is left, says what the first refusal was, or that none answered.
    /// </summary>
    private void Choose(DateTimeOffset now)
    {
        var next = found
            .Where(candidate => !tried.Contains(candidate))
            .OrderBy(candidate => candidate.Protocol == RouterProtocol.NatPmp ? 0 : 1)
            .FirstOrDefault();

        if (next is null)
        {
            Status = refusal ?? Silence();
            retryAt = now + Retry;
            return;
        }

        tried.Add(next);
        device = next;
        lifetime = Lifetime;
        Map(now);
    }

    private void Map(DateTimeOffset now) => Ask(Step.Map, now, id => router.Map(id, device!, port!.Value, lifetime));

    private void Ask(Step step, DateTimeOffset now, Action<int> send)
    {
        requests += 1;
        pending = new Pending(requests, step, now + CallLimit);
        send(requests);
    }

    private bool Answers(int request, Step step) => port is not null && pending is { } asked && asked.Id == request && asked.Step == step;

    /// <summary>The mapping is held, and the router's own address outside is known or not.</summary>
    private void Settled(string? address, DateTimeOffset now)
    {
        pending = null;
        renewing = false;
        renewAt = now + TimeSpan.FromSeconds(Math.Max(ShortestRenewal, (granted > 0 ? granted : Lifetime) / 2));

        // the router chose another port outside than was asked for: Soulseek tells others the port this computer
        // listens on, so listen on the one the router gave, and map that
        if (external != port && Move(external) is int given)
        {
            router.Unmap(device!, port!.Value, external);
            port = given;
            held = false;
            renewAt = null;
            Status = new RouterStatus.Opening();
            Map(now);
            return;
        }

        Status = address is not null && RouterAddress.IsBehindAnotherRouter(address)
            ? new RouterStatus.DoubleNat()
            : new RouterStatus.Open(address, port!.Value, external);
    }

    /// <summary>Moves the listening port, twice at most: the port now listened on, or null where it stays.</summary>
    private int? Move(int? wanted)
    {
        if (move is null || moves >= MostMoves)
        {
            return null;
        }

        if (move(wanted) is not int moved || moved == port)
        {
            return null;
        }

        moves += 1;
        log?.Invoke($"router port: Soulseek's port moves from {port} to {moved}");
        return moved;
    }

    private RouterStatus Silence() => vpn() is { } name ? new RouterStatus.Vpn(name) : new RouterStatus.NoAnswer();

    private sealed record Pending(int Id, Step Step, DateTimeOffset Deadline);
}

/// <summary>What a router's address outside tells.</summary>
public static class RouterAddress
{
    /// <summary>
    ///     Whether the address a router has outside is itself a private one (<c>10/8</c>, <c>172.16/12</c>,
    ///     <c>192.168/16</c>) or a provider's shared one (<c>100.64/10</c>): the router is behind another.
    /// </summary>
    public static bool IsBehindAnotherRouter(string address)
    {
        if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = parsed.GetAddressBytes();
        return bytes[0] == 10
            || (bytes[0] == 172 && (bytes[1] & 0xF0) == 16)
            || (bytes[0] == 192 && bytes[1] == 168)
            || (bytes[0] == 100 && (bytes[1] & 0xC0) == 64);
    }

    /// <summary>
    ///     Whether a network adapter is a VPN's, by its kind or by what it calls itself. Asked of the adapter the
    ///     computer's main route uses.
    /// </summary>
    public static bool IsVpn(NetworkInterfaceType type, string? description)
    {
        if (type is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel)
        {
            return true;
        }

        string[] known = ["vpn", "wireguard", "wintun", "tap-windows", "openvpn", "nordlynx", "tailscale"];
        return description is not null && known.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>The router port's status in words: the Mac's (<c>PortMapper.describe</c>).</summary>
public static class RouterWords
{
    private const string Still = "You can still search and download, but fewer people can connect to you.";

    /// <summary>
    ///     What <paramref name="status"/> means for the user: whether others can connect, and if not, why and what
    ///     still works. Brief: one line for the notification area's menu.
    /// </summary>
    public static string Describe(RouterStatus status, bool brief = false) => status switch
    {
        RouterStatus.Off => brief ? "Router port: off" : $"Off. {Still}",
        RouterStatus.Opening => brief ? "Router port: asking the router…" : "Asking your router to open Soulseek’s port…",
        RouterStatus.Open open => brief
            ? $"Router port {Number(open.External)}: open"
            : open.Address is null
                ? $"Open: other people can connect to you, on port {Number(open.External)}."
                : $"Open: other people can connect to you, at {open.Address} port {Number(open.External)}.",
        RouterStatus.Unsupported => brief
            ? "Router port: not supported by the router"
            : $"Your router does not open ports for apps (it has neither UPnP nor NAT-PMP). {Still}",
        RouterStatus.Disabled => brief
            ? "Router port: switched off in the router"
            : $"Your router can open ports for apps, but that is switched off in its settings (look for UPnP or NAT-PMP). {Still}",
        RouterStatus.DoubleNat => brief
            ? "Router port: behind a second router"
            : $"Your router is itself behind another one, such as your internet provider’s, and that one cannot be asked to open a port. {Still}",
        RouterStatus.NoAnswer => brief
            ? "Router port: the router did not answer"
            : $"Your router did not answer. It may not open ports for apps, or have that switched off in its settings (look for UPnP or NAT-PMP). {Still}",
        RouterStatus.Vpn => brief
            ? "Router port: not possible through a VPN"
            : $"Your internet goes through a VPN, so other people reach you at the VPN’s address, and no router at home can open a port there. {Still} Some VPNs can forward a port themselves; Soulseek’s is the one below.",
        RouterStatus.Failed failed => brief
            ? $"Router port: could not open ({Number(failed.Code)})"
            : $"The port could not be opened (error {Number(failed.Code)}). {Still}",
        _ => string.Empty,
    };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
