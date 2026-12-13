// <copyright file="ConnectivityTests.cs" company="Robert S.">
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
using Xunit;

namespace Cratedig.Desktop.Tests;

public sealed class ConnectivityTests
{
    private const int Port = 50342;
    private const string Server = @"C:\Users\someone\AppData\Local\cratedig\current\server\slskd.exe";

    private static readonly RouterDevice Upnp = new(RouterProtocol.Upnp, "192.168.1.1");
    private static readonly RouterDevice Pmp = new(RouterProtocol.NatPmp, "192.168.1.1");
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

    /// <summary>A router that only records what it is asked; a test answers, or does not.</summary>
    private sealed class FakeRouter : IRouter
    {
        public List<string> Asked { get; } = [];

        public int Last { get; private set; }

        public void Discover() => Asked.Add("discover");

        public void StopDiscovery() => Asked.Add("stop");

        public void Map(int request, RouterDevice device, int port, int lifetime) => Ask(request, $"map {device.Protocol} {port} {lifetime}");

        public void Confirm(int request, RouterDevice device, int port) => Ask(request, $"confirm {device.Protocol} {port}");

        public void AskAddress(int request, RouterDevice device) => Ask(request, $"address {device.Protocol}");

        public void Unmap(RouterDevice device, int port, int external) => Asked.Add($"unmap {device.Protocol} {port} {external}");

        /// <summary>What was asked since the last call.</summary>
        public string[] Take()
        {
            var taken = Asked.ToArray();
            Asked.Clear();
            return taken;
        }

        private void Ask(int request, string what)
        {
            Last = request;
            Asked.Add(what);
        }
    }

    private sealed class Rig
    {
        public Rig(Func<int?, int?>? move = null)
        {
            Machine = new RouterPort(Router, () => Vpn, move);
            Machine.Changed += status => Statuses.Add(status);
        }

        public FakeRouter Router { get; } = new();

        public RouterPort Machine { get; }

        public List<RouterStatus> Statuses { get; } = [];

        public string? Vpn { get; set; }

        public DateTimeOffset Now { get; private set; } = Start;

        public string Line => RouterWords.Describe(Machine.Status, brief: true);

        public void Pass(double seconds)
        {
            // second by second, as the app's clock does
            var until = Now.AddSeconds(seconds);
            while (Now < until)
            {
                Now = Now.AddSeconds(Math.Min(1, (until - Now).TotalSeconds));
                Machine.Advance(Now);
            }
        }

        /// <summary>Started, one router found by UPnP, chosen and asked to map.</summary>
        public Rig Asked(params RouterDevice[] devices)
        {
            Machine.Start(Port, Now);
            foreach (var device in devices)
            {
                Machine.Found(device, Now);
            }

            Pass(2);
            return this;
        }

        /// <summary>The router answers a UPnP mapping in full: taken, confirmed, its address.</summary>
        public Rig Opens(string address = "203.0.113.7")
        {
            Machine.Mapped(Router.Last, Machine.Port!.Value, RouterPort.Lifetime, Now);
            Machine.Confirmed(Router.Last, Now);
            Machine.Address(Router.Last, address, Now);
            return this;
        }
    }

    // ---- the router port ----

    [Fact]
    public void A_router_that_answers_by_UPnP_is_mapped_confirmed_and_asked_its_address()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);

        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
        Assert.Equal(["stop", "discover"], rig.Router.Take());

        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(1);
        Assert.Empty(rig.Router.Take());

        rig.Pass(1);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());

        rig.Machine.Mapped(rig.Router.Last, Port, 3600, rig.Now);
        Assert.Equal([$"confirm Upnp {Port}"], rig.Router.Take());

        rig.Machine.Confirmed(rig.Router.Last, rig.Now);
        Assert.Equal(["address Upnp"], rig.Router.Take());
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);

        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        Assert.Equal(new RouterStatus.Open("203.0.113.7", Port, Port), rig.Machine.Status);
        Assert.Equal($"Router port {Port}: open", rig.Line);
    }

    [Fact]
    public void A_router_that_speaks_both_is_asked_once_by_NAT_PMP()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);
        rig.Router.Take();

        // UPnP's answer first, NAT-PMP's within the two seconds; and UPnP's again, from another adapter
        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(1);
        rig.Machine.Found(Pmp, rig.Now);
        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(1);

        Assert.Equal([$"map NatPmp {Port} 3600"], rig.Router.Take());
        Assert.Equal(Pmp, rig.Machine.Device);

        // NAT-PMP's answer carries the port and the lease: no confirmation asked
        rig.Machine.Mapped(rig.Router.Last, Port, 7200, rig.Now);
        Assert.Equal(["address NatPmp"], rig.Router.Take());
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);

        // the other protocol's answer, late, changes nothing
        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(5);
        Assert.Empty(rig.Router.Take());
    }

    [Fact]
    public void The_mapping_is_renewed_at_half_the_lease()
    {
        var rig = new Rig().Asked(Upnp).Opens();
        rig.Router.Take();

        rig.Pass(1799);
        Assert.Empty(rig.Router.Take());

        rig.Pass(1);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());

        // the status stands while it is renewed, and after
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);
        rig.Opens();
        Assert.Single(rig.Statuses.OfType<RouterStatus.Open>());
        rig.Router.Take();

        // and again, half a lease later
        rig.Pass(1800);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());
    }

    [Fact]
    public void A_NAT_PMP_lease_is_renewed_at_half_of_what_the_router_gave()
    {
        var rig = new Rig().Asked(Pmp);
        rig.Machine.Mapped(rig.Router.Last, Port, 600, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        rig.Router.Take();

        rig.Pass(299);
        Assert.Empty(rig.Router.Take());
        rig.Pass(1);
        Assert.Equal([$"map NatPmp {Port} 3600"], rig.Router.Take());
    }

    [Fact]
    public void A_very_short_lease_is_not_renewed_more_often_than_every_half_minute()
    {
        var rig = new Rig().Asked(Pmp);
        rig.Machine.Mapped(rig.Router.Last, Port, 10, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        rig.Router.Take();

        rig.Pass(29);
        Assert.Empty(rig.Router.Take());
        rig.Pass(1);
        Assert.Single(rig.Router.Take());
    }

    [Fact]
    public void A_router_that_takes_only_permanent_leases_is_asked_again_with_none()
    {
        var rig = new Rig().Asked(Upnp);
        Assert.Equal(["stop", "discover", $"map Upnp {Port} 3600"], rig.Router.Take());

        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 725, rig.Now);
        Assert.Equal([$"map Upnp {Port} 0"], rig.Router.Take());

        // the router hands the request back: lifetime 0
        rig.Machine.Mapped(rig.Router.Last, Port, 0, rig.Now);
        rig.Machine.Confirmed(rig.Router.Last, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);
        rig.Router.Take();

        // still looked after every half hour, with no lease again: a router that was restarted has forgotten it
        rig.Pass(1800);
        Assert.Equal([$"map Upnp {Port} 0"], rig.Router.Take());
    }

    [Fact]
    public void A_second_725_is_a_failure_not_a_loop()
    {
        var rig = new Rig().Asked(Upnp);
        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 725, rig.Now);
        rig.Router.Take();

        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 725, rig.Now);
        Assert.Empty(rig.Router.Take());
        Assert.Equal(new RouterStatus.Failed(725), rig.Machine.Status);
        Assert.Equal("Router port: could not open (725)", rig.Line);
    }

    [Fact]
    public void A_request_with_no_answer_in_ten_seconds_has_timed_out()
    {
        var rig = new Rig().Asked(Upnp);
        var asked = rig.Router.Last;

        rig.Pass(9);
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);

        rig.Pass(1);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
        Assert.Equal("Router port: the router did not answer", rig.Line);

        // its answer, should it ever come, is no longer heard
        rig.Router.Take();
        rig.Machine.Mapped(asked, Port, 3600, rig.Now);
        Assert.Empty(rig.Router.Take());
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
    }

    [Fact]
    public void When_one_protocol_times_out_the_other_is_tried()
    {
        var rig = new Rig().Asked(Upnp, Pmp);
        Assert.Equal(["stop", "discover", $"map NatPmp {Port} 3600"], rig.Router.Take());

        rig.Pass(10);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());

        rig.Opens();
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);
    }

    [Fact]
    public void Each_step_has_its_own_time_limit()
    {
        var rig = new Rig().Asked(Upnp);
        rig.Pass(9);
        rig.Machine.Mapped(rig.Router.Last, Port, 3600, rig.Now);

        // the confirmation was asked at nine seconds: it has until nineteen
        rig.Pass(9);
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
        rig.Pass(1);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
    }

    [Fact]
    public void A_router_that_will_not_say_its_address_still_has_the_port_open()
    {
        var rig = new Rig().Asked(Upnp);
        rig.Machine.Mapped(rig.Router.Last, Port, 3600, rig.Now);
        rig.Machine.Confirmed(rig.Router.Last, rig.Now);
        rig.Pass(10);

        Assert.Equal(new RouterStatus.Open(null, Port, Port), rig.Machine.Status);
        Assert.Equal($"Open: other people can connect to you, on port {Port}.", RouterWords.Describe(rig.Machine.Status));
    }

    [Fact]
    public void No_router_in_twenty_seconds_is_no_answer_or_a_VPN()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);

        rig.Pass(19);
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
        rig.Pass(1);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);

        var vpn = new Rig { Vpn = "WireGuard Tunnel" };
        vpn.Machine.Start(Port, vpn.Now);
        vpn.Pass(20);
        Assert.Equal(new RouterStatus.Vpn("WireGuard Tunnel"), vpn.Machine.Status);
        Assert.Equal("Router port: not possible through a VPN", vpn.Line);
    }

    [Fact]
    public void A_router_that_answers_late_replaces_the_silence()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);
        rig.Pass(60);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
        rig.Router.Take();

        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(2);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());
        rig.Opens();
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);
    }

    [Fact]
    public void After_silence_the_routers_are_looked_for_again_every_ten_minutes_quietly()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);
        rig.Pass(20);
        rig.Router.Take();
        rig.Statuses.Clear();

        rig.Pass(600);
        Assert.Equal(["stop", "discover"], rig.Router.Take());

        // still silent: the status never left "did not answer"
        rig.Pass(30);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
        Assert.Empty(rig.Statuses);
    }

    [Fact]
    public void A_network_change_starts_over_once_it_has_settled()
    {
        var rig = new Rig().Asked(Upnp).Opens();
        rig.Router.Take();

        // Windows tells of a change several times over
        rig.Machine.NetworkChanged(rig.Now);
        rig.Pass(2);
        rig.Machine.NetworkChanged(rig.Now);
        rig.Pass(2);
        Assert.Empty(rig.Router.Take());
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);

        rig.Pass(1);
        Assert.Equal(["stop", "discover"], rig.Router.Take());
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
        Assert.Null(rig.Machine.Device);

        // the same router is found again and mapped again
        rig.Machine.Found(Upnp, rig.Now);
        rig.Pass(2);
        Assert.Equal([$"map Upnp {Port} 3600"], rig.Router.Take());
        rig.Opens();
        Assert.IsType<RouterStatus.Open>(rig.Machine.Status);

        // on a network with no router, silence after twenty seconds
        rig.Machine.NetworkChanged(rig.Now);
        rig.Pass(23);
        Assert.IsType<RouterStatus.NoAnswer>(rig.Machine.Status);
    }

    [Fact]
    public void An_answer_to_a_request_from_before_a_network_change_is_not_heard()
    {
        var rig = new Rig().Asked(Upnp);
        var before = rig.Router.Last;

        rig.Machine.NetworkChanged(rig.Now);
        rig.Pass(3);
        rig.Router.Take();

        rig.Machine.Mapped(before, Port, 3600, rig.Now);
        Assert.Empty(rig.Router.Take());
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
    }

    [Fact]
    public void A_renewal_that_fails_starts_over()
    {
        var rig = new Rig().Asked(Upnp).Opens();
        rig.Pass(1800);
        rig.Router.Take();

        rig.Pass(10);
        Assert.Equal(["stop", "discover"], rig.Router.Take());
        Assert.IsType<RouterStatus.Opening>(rig.Machine.Status);
    }

    [Fact]
    public void Quit_removes_the_mapping()
    {
        var rig = new Rig().Asked(Upnp).Opens();
        rig.Router.Take();

        rig.Machine.Stop();
        Assert.Equal([$"unmap Upnp {Port} {Port}", "stop"], rig.Router.Take());
        Assert.IsType<RouterStatus.Off>(rig.Machine.Status);
        Assert.Null(rig.Machine.Port);

        // nothing is asked or heard afterwards
        rig.Machine.Found(Pmp, rig.Now);
        rig.Machine.NetworkChanged(rig.Now);
        rig.Pass(4000);
        Assert.Empty(rig.Router.Take());
    }

    [Fact]
    public void Quit_while_the_router_is_being_asked_removes_what_it_may_have_taken()
    {
        var rig = new Rig().Asked(Upnp);
        rig.Router.Take();

        rig.Machine.Stop();
        Assert.Equal([$"unmap Upnp {Port} {Port}", "stop"], rig.Router.Take());
    }

    [Fact]
    public void Quit_with_nothing_mapped_asks_the_router_nothing()
    {
        var rig = new Rig();
        rig.Machine.Start(Port, rig.Now);
        rig.Pass(30);
        rig.Router.Take();

        rig.Machine.Stop();
        Assert.Equal(["stop"], rig.Router.Take());
    }

    [Fact]
    public void Starting_again_with_the_same_port_changes_nothing_and_another_port_moves_the_mapping()
    {
        var rig = new Rig().Asked(Upnp).Opens();
        rig.Router.Take();

        rig.Machine.Start(Port, rig.Now);
        Assert.Empty(rig.Router.Take());

        rig.Machine.Start(Port + 1, rig.Now);
        Assert.Equal([$"unmap Upnp {Port} {Port}", "stop", "stop", "discover"], rig.Router.Take());
        Assert.Equal(Port + 1, rig.Machine.Port);
    }

    [Fact]
    public void A_router_behind_another_is_told_as_one()
    {
        foreach (var address in new[] { "10.0.0.5", "172.16.4.1", "172.31.255.1", "192.168.0.2", "100.64.0.1", "100.127.9.9" })
        {
            Assert.True(RouterAddress.IsBehindAnotherRouter(address), address);
        }

        foreach (var address in new[] { "203.0.113.7", "172.32.0.1", "100.128.0.1", "11.0.0.1", "2001:db8::1", "nonsense" })
        {
            Assert.False(RouterAddress.IsBehindAnotherRouter(address), address);
        }

        var rig = new Rig().Asked(Upnp).Opens("100.72.3.4");
        Assert.IsType<RouterStatus.DoubleNat>(rig.Machine.Status);
        Assert.Equal("Router port: behind a second router", rig.Line);

        // the mapping is kept and renewed all the same
        rig.Router.Take();
        rig.Pass(1800);
        Assert.Single(rig.Router.Take());
    }

    [Fact]
    public void NAT_PMP_not_authorised_is_switched_off_in_the_router()
    {
        var rig = new Rig().Asked(Pmp);
        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 2, rig.Now);

        Assert.IsType<RouterStatus.Disabled>(rig.Machine.Status);
        Assert.Equal("Router port: switched off in the router", rig.Line);
    }

    [Fact]
    public void A_refusal_is_told_with_its_number_and_outlasts_the_other_protocols_silence()
    {
        var rig = new Rig().Asked(Upnp, Pmp);

        // NAT-PMP first: refused; then UPnP: no answer
        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 3, rig.Now);
        rig.Pass(10);

        Assert.Equal(new RouterStatus.Failed(3), rig.Machine.Status);
        Assert.Equal("The port could not be opened (error 3). You can still search and download, but fewer people can connect to you.", RouterWords.Describe(rig.Machine.Status));
    }

    [Fact]
    public void A_port_another_computer_holds_moves_the_listening_port_twice_at_most()
    {
        var asked = new List<int?>();
        var next = Port;
        var rig = new Rig(wanted =>
        {
            asked.Add(wanted);
            next += 1;
            return next;
        }).Asked(Upnp);
        rig.Router.Take();

        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 718, rig.Now);
        Assert.Equal([$"map Upnp {Port + 1} 3600"], rig.Router.Take());

        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 718, rig.Now);
        Assert.Equal([$"map Upnp {Port + 2} 3600"], rig.Router.Take());

        rig.Machine.Failed(rig.Router.Last, RouterFailure.Refused, 718, rig.Now);
        Assert.Empty(rig.Router.Take());
        Assert.Equal(new RouterStatus.Failed(718), rig.Machine.Status);
        Assert.Equal([null, null], asked);
    }

    [Fact]
    public void A_router_that_gives_another_port_moves_the_listening_port_to_it()
    {
        var rig = new Rig(wanted => wanted).Asked(Pmp);
        rig.Router.Take();

        rig.Machine.Mapped(rig.Router.Last, 50399, 3600, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);

        Assert.Equal([ "address NatPmp", $"unmap NatPmp {Port} 50399", "map NatPmp 50399 3600"], rig.Router.Take());
        Assert.Equal(50399, rig.Machine.Port);

        rig.Machine.Mapped(rig.Router.Last, 50399, 3600, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);
        Assert.Equal(new RouterStatus.Open("203.0.113.7", 50399, 50399), rig.Machine.Status);
    }

    [Fact]
    public void Where_the_listening_port_cannot_move_the_port_outside_is_told_as_it_is()
    {
        var rig = new Rig(_ => null).Asked(Pmp);
        rig.Machine.Mapped(rig.Router.Last, 50399, 3600, rig.Now);
        rig.Machine.Address(rig.Router.Last, "203.0.113.7", rig.Now);

        Assert.Equal(new RouterStatus.Open("203.0.113.7", Port, 50399), rig.Machine.Status);
        Assert.Equal("Router port 50399: open", rig.Line);
    }

    [Fact]
    public void The_router_ports_words_are_the_Macs()
    {
        const string still = "You can still search and download, but fewer people can connect to you.";

        Assert.Equal("Router port: off", RouterWords.Describe(new RouterStatus.Off(), brief: true));
        Assert.Equal($"Off. {still}", RouterWords.Describe(new RouterStatus.Off()));
        Assert.Equal("Router port: asking the router…", RouterWords.Describe(new RouterStatus.Opening(), brief: true));
        Assert.Equal("Asking your router to open Soulseek’s port…", RouterWords.Describe(new RouterStatus.Opening()));
        Assert.Equal("Router port 50301: open", RouterWords.Describe(new RouterStatus.Open("203.0.113.7", 50301, 50301), brief: true));
        Assert.Equal("Open: other people can connect to you, at 203.0.113.7 port 50301.", RouterWords.Describe(new RouterStatus.Open("203.0.113.7", 50301, 50301)));
        Assert.Equal("Router port: not supported by the router", RouterWords.Describe(new RouterStatus.Unsupported(), brief: true));
        Assert.Equal("Router port: switched off in the router", RouterWords.Describe(new RouterStatus.Disabled(), brief: true));
        Assert.Equal("Router port: behind a second router", RouterWords.Describe(new RouterStatus.DoubleNat(), brief: true));
        Assert.Equal("Router port: the router did not answer", RouterWords.Describe(new RouterStatus.NoAnswer(), brief: true));
        Assert.Equal(
            $"Your router did not answer. It may not open ports for apps, or have that switched off in its settings (look for UPnP or NAT-PMP). {still}",
            RouterWords.Describe(new RouterStatus.NoAnswer()));
        Assert.Equal("Router port: not possible through a VPN", RouterWords.Describe(new RouterStatus.Vpn("x"), brief: true));
        Assert.Equal("Router port: could not open (501)", RouterWords.Describe(new RouterStatus.Failed(501), brief: true));

        Assert.Equal("noAnswer", new RouterStatus.NoAnswer().Key);
        Assert.Equal("doubleNat", new RouterStatus.DoubleNat().Key);
        Assert.Equal("vpn", new RouterStatus.Vpn("WireGuard Tunnel").Key);
    }

    [Fact]
    public void A_VPN_is_known_by_its_adapters_kind_or_name()
    {
        Assert.True(RouterAddress.IsVpn(NetworkInterfaceType.Ppp, "WAN Miniport (PPPOE)"));
        Assert.True(RouterAddress.IsVpn(NetworkInterfaceType.Tunnel, null));
        Assert.True(RouterAddress.IsVpn(NetworkInterfaceType.Ethernet, "TAP-Windows Adapter V9"));
        Assert.True(RouterAddress.IsVpn(NetworkInterfaceType.Unknown, "WireGuard Tunnel"));
        Assert.False(RouterAddress.IsVpn(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet Connection"));
        Assert.False(RouterAddress.IsVpn(NetworkInterfaceType.Wireless80211, null));
    }

    // ---- the firewall ----

    private static string Expand(string text) => text.Replace("%LOCALAPPDATA%", @"C:\Users\someone\AppData\Local", StringComparison.OrdinalIgnoreCase);

    private static FirewallRule Rule(bool allow, int profiles, int protocol = FirewallCheck.Tcp, string? ports = "*", string program = Server, bool enabled = true, bool inbound = true)
        => new("cratedig server", program, enabled, inbound, allow, profiles, protocol, ports);

    private static FirewallState State(int current, params FirewallRule[] rules)
        => FirewallCheck.State(new FirewallReading(current, current, 0, rules), Server, Port, Expand);

    [Fact]
    public void With_no_rule_for_the_server_Windows_has_not_been_answered()
    {
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private));

        // another program's rule is not the server's
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private, program: @"C:\Program Files\slskd\slskd.exe")));
    }

    [Fact]
    public void An_allow_rule_for_the_network_in_use_is_open()
    {
        Assert.Equal(FirewallState.Open, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private)));
        Assert.Equal(FirewallState.Open, State(FirewallCheck.Public, Rule(allow: true, int.MaxValue, FirewallCheck.AnyProtocol, null)));
        Assert.Equal(FirewallState.Open, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private, ports: "50300-50399")));
        Assert.Equal(FirewallState.Open, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private, ports: $"80, {Port}")));
    }

    [Fact]
    public void What_Cancel_leaves_is_blocked_and_block_wins_over_allow()
    {
        // Cancel: one block rule for TCP and one for UDP
        var cancelled = new[]
        {
            Rule(allow: false, FirewallCheck.Private | FirewallCheck.Public),
            Rule(allow: false, FirewallCheck.Private | FirewallCheck.Public, protocol: 17),
        };

        Assert.Equal(FirewallState.Blocked, State(FirewallCheck.Private, cancelled));
        Assert.Equal(FirewallState.Blocked, State(FirewallCheck.Public, [.. cancelled, Rule(allow: true, int.MaxValue)]));
    }

    [Fact]
    public void Rules_that_do_not_decide_a_connection_to_the_port_are_not_counted()
    {
        // off, outbound, UDP only, other ports, another kind of network
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: false, FirewallCheck.Private, enabled: false)));
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: false, FirewallCheck.Private, inbound: false)));
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: false, FirewallCheck.Private, protocol: 17)));
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private, protocol: 17)));
        Assert.Equal(FirewallState.NotAsked, State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private, ports: "80,443")));
        Assert.Equal(
            FirewallState.Open,
            State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private), Rule(allow: false, FirewallCheck.Public)));

        // what Windows' own Allow leaves, as measured: one rule for TCP and one for UDP, for the network in use
        Assert.Equal(
            FirewallState.Open,
            State(FirewallCheck.Private, Rule(allow: true, FirewallCheck.Private), Rule(allow: true, FirewallCheck.Private, protocol: 17)));
    }

    [Fact]
    public void Allowed_on_private_networks_only_is_not_open_on_a_public_one()
    {
        Assert.Equal(FirewallState.OtherNetworks, State(FirewallCheck.Public, Rule(allow: true, FirewallCheck.Private)));

        // as measured: Windows' question makes its rules for the kind of network in use then, whatever was pressed;
        // Cancel's, on another kind of network, is blocked on this network too, not "not asked"
        Assert.Equal(FirewallState.OtherNetworks, State(FirewallCheck.Public, Rule(allow: false, FirewallCheck.Private), Rule(allow: false, FirewallCheck.Private, protocol: 17)));
        Assert.Equal("Windows Firewall: blocked on this network", FirewallCheck.Describe(FirewallState.OtherNetworks, true).Brief);

        // on two networks at once, both must be covered
        Assert.Equal(FirewallState.OtherNetworks, State(FirewallCheck.Private | FirewallCheck.Public, Rule(allow: true, FirewallCheck.Private)));
        Assert.Equal(
            FirewallState.Open,
            State(FirewallCheck.Private | FirewallCheck.Public, Rule(allow: true, FirewallCheck.Private), Rule(allow: true, FirewallCheck.Public)));
    }

    [Fact]
    public void A_firewall_that_is_off_blocks_all_or_cannot_be_read_is_told_as_such()
    {
        var blocked = new[] { Rule(allow: false, FirewallCheck.Private) };

        Assert.Equal(FirewallState.Off, FirewallCheck.State(new FirewallReading(FirewallCheck.Private, 0, 0, blocked), Server, Port, Expand));
        Assert.Equal(
            FirewallState.BlocksEverything,
            FirewallCheck.State(new FirewallReading(FirewallCheck.Public, FirewallCheck.Public, FirewallCheck.Public, [Rule(allow: true, int.MaxValue)]), Server, Port, Expand));
        Assert.Equal(FirewallState.Unknown, FirewallCheck.State(null, Server, Port, Expand));

        // on for one of two networks in use: that one decides
        Assert.Equal(
            FirewallState.Blocked,
            FirewallCheck.State(new FirewallReading(FirewallCheck.Private | FirewallCheck.Public, FirewallCheck.Private, 0, blocked), Server, Port, Expand));
    }

    [Fact]
    public void The_servers_path_is_matched_in_any_case_and_however_Windows_wrote_it()
    {
        Assert.True(FirewallCheck.SameProgram(Server.ToUpperInvariant(), Server, Expand));
        Assert.True(FirewallCheck.SameProgram(@"%LocalAppData%\cratedig\current\server\slskd.exe", Server, Expand));
        Assert.True(FirewallCheck.SameProgram("\"" + Server + "\"", Server, Expand));
        Assert.True(FirewallCheck.SameProgram(Server.Replace('\\', '/'), Server, Expand));
        Assert.True(FirewallCheck.SameProgram(@"\\?\" + Server, Server, Expand));

        Assert.False(FirewallCheck.SameProgram(null, Server, Expand));
        Assert.False(FirewallCheck.SameProgram(string.Empty, Server, Expand));
        Assert.False(FirewallCheck.SameProgram(Server + ".bak", Server, Expand));
        Assert.False(FirewallCheck.SameProgram(@"C:\Users\someone\AppData\Local\cratedig\current\cratedig.exe", Server, Expand));
    }

    [Fact]
    public void The_firewalls_words_say_what_others_can_do_and_offer_the_fix_only_where_it_helps()
    {
        var open = FirewallCheck.Decide(new FirewallReading(FirewallCheck.Private, FirewallCheck.Private, 0, [Rule(allow: true, FirewallCheck.Private)]), Server, Port, Expand);
        Assert.Equal(FirewallState.Open, open.State);
        Assert.Equal("Windows Firewall: open", open.Brief);
        Assert.Equal("Open: Windows Firewall lets other people connect to you.", open.Text);
        Assert.Null(open.Fix);
        Assert.False(open.PublicNetwork);
        Assert.Equal("open", open.Key);

        var blocked = FirewallCheck.Decide(new FirewallReading(FirewallCheck.Public, FirewallCheck.Public, 0, [Rule(allow: false, int.MaxValue)]), Server, Port, Expand);
        Assert.Equal("Windows Firewall: blocking cratedig", blocked.Brief);
        Assert.Equal("Allow cratedig…", blocked.Fix);
        Assert.True(blocked.PublicNetwork);
        Assert.Contains("answered with Cancel", blocked.Text);
        Assert.EndsWith("Windows has this network marked as public.", blocked.Text);

        Assert.Equal("Allow cratedig…", FirewallCheck.Describe(FirewallState.NotAsked, false).Fix);
        Assert.Contains("“cratedig server”", FirewallCheck.Describe(FirewallState.NotAsked, false).Text);
        Assert.DoesNotContain("public", FirewallCheck.Describe(FirewallState.NotAsked, false).Text);
        Assert.Equal("Allow cratedig…", FirewallCheck.Describe(FirewallState.OtherNetworks, true).Fix);
        Assert.Equal("notAsked", FirewallCheck.Describe(FirewallState.NotAsked, false).Key);

        // nothing the app's rule would change
        Assert.Null(FirewallCheck.Describe(FirewallState.Off, false).Fix);
        Assert.Null(FirewallCheck.Describe(FirewallState.BlocksEverything, true).Fix);
        Assert.Null(FirewallCheck.Describe(FirewallState.Unknown, false).Fix);
        Assert.Equal("Windows Firewall: could not be read", FirewallCheck.Describe(FirewallState.Unknown, false).Brief);
    }

    private static readonly string[] Delete = ["advfirewall", "firewall", "delete", "rule", "name=all", "dir=in", $"program={Server}"];

    private static readonly string[] Add =
    [
        "advfirewall", "firewall", "add", "rule", "name=cratedig server", "dir=in", "action=allow",
        $"program={Server}", "protocol=TCP", "localport=50342", "profile=private,public", "enable=yes",
    ];

    private static IReadOnlyList<IReadOnlyList<string>> Steps(params FirewallRule[] rules)
        => FirewallFix.Steps(new FirewallReading(FirewallCheck.Private, FirewallCheck.Private, 0, rules), Server, Port, Expand);

    private static void StepsAre(IReadOnlyList<IReadOnlyList<string>> steps, params string[][] expected)
        => Assert.Equal(expected.Select(step => string.Join('|', step)), steps.Select(step => string.Join('|', step)));

    [Fact]
    public void The_fix_adds_one_rule_for_the_server_on_the_soulseek_port_over_tcp_only()
    {
        // not the whole program on every port and protocol: only what Soulseek listens on
        Assert.Equal(Add, FirewallFix.Add(Server, Port));
        Assert.Equal("private,public", FirewallFix.Profiles);
        Assert.DoesNotContain(FirewallFix.Add(Server, Port), argument => argument == "name=all" || argument.Contains("UDP", StringComparison.OrdinalIgnoreCase));

        Assert.Throws<ArgumentException>(() => FirewallFix.Add(Server, 0));
        Assert.Throws<ArgumentException>(() => FirewallFix.Add(Server, 65536));
    }

    [Fact]
    public void Where_there_are_no_rules_for_the_server_the_fix_only_adds_its_own_one_prompt()
    {
        StepsAre(Steps(), Add);

        // another program's rules are not looked at
        StepsAre(Steps(Rule(allow: false, FirewallCheck.Private, program: @"C:\Program Files\slskd\slskd.exe")), Add);

        // nor the server's outgoing ones
        StepsAre(Steps(Rule(allow: false, FirewallCheck.Private, inbound: false)), Add);
    }

    [Fact]
    public void Old_rules_for_the_server_are_removed_before_the_rule_is_added()
    {
        // Windows' block rules after Cancel, which win over any allow rule
        StepsAre(Steps(Rule(allow: false, FirewallCheck.Private | FirewallCheck.Public), Rule(allow: false, FirewallCheck.Private | FirewallCheck.Public, protocol: 17)), Delete, Add);

        // an earlier version's fix (TCP and UDP, every port), or Windows' own Allow: replaced by the one rule
        StepsAre(Steps(Rule(allow: true, FirewallCheck.Private | FirewallCheck.Public), Rule(allow: true, FirewallCheck.Private | FirewallCheck.Public, protocol: 17)), Delete, Add);

        // a rule for a port no longer listened on
        StepsAre(Steps(Rule(allow: true, FirewallCheck.Private | FirewallCheck.Public, ports: "50300")), Delete, Add);

        // the path as Windows may keep it
        StepsAre(Steps(Rule(allow: false, FirewallCheck.Private, program: @"%LOCALAPPDATA%\cratedig\current\server\slskd.exe")), Delete, Add);

        // and where the rules could not be read
        StepsAre(FirewallFix.Steps(null, Server, Port, Expand), Delete, Add);
    }

    [Fact]
    public void The_fixs_own_rule_is_left_in_place_and_added_again_only()
    {
        var own = Rule(allow: true, FirewallCheck.Private | FirewallCheck.Public, ports: "50342");
        StepsAre(Steps(own), Add);

        // but not when it is switched off
        StepsAre(Steps(own with { Enabled = false }), Delete, Add);
    }

    [Fact]
    public void The_fixs_rule_opens_the_port_it_was_made_for_and_no_other()
    {
        var own = Rule(allow: true, FirewallCheck.Private | FirewallCheck.Public, ports: "50342");

        Assert.Equal(FirewallState.Open, State(FirewallCheck.Private, own));
        Assert.Equal(FirewallState.NotAsked, FirewallCheck.State(new FirewallReading(FirewallCheck.Private, FirewallCheck.Private, 0, [own]), Server, 50343, Expand));
    }

    [Fact]
    public void The_fix_takes_only_a_full_Windows_path_on_a_drive()
    {
        Assert.Throws<ArgumentException>(() => FirewallFix.Add(@"server\slskd.exe", Port));
        Assert.Throws<ArgumentException>(() => FirewallFix.Add("C:\\a\" dir=out \"\\slskd.exe", Port));
        Assert.Throws<ArgumentException>(() => FirewallFix.Add(@"\\other-pc\share\slskd.exe", Port));
        Assert.Throws<ArgumentException>(() => FirewallFix.Delete(@"C:\app\..\Windows\slskd.exe"));
        Assert.Throws<ArgumentException>(() => FirewallFix.Delete(string.Empty));
    }

    [Fact]
    public void Block_rules_that_have_just_appeared_are_Windows_question_still_open()
    {
        // measured: Windows adds the block rules when it asks, before the answer
        Assert.True(FirewallCheck.JustAsked(FirewallState.NotAsked, FirewallState.Blocked));
        Assert.True(FirewallCheck.JustAsked(FirewallState.OtherNetworks, FirewallState.Blocked));

        // rules that were there at the first reading are an answer given before; and anything but blocked is not a question
        Assert.False(FirewallCheck.JustAsked(null, FirewallState.Blocked));
        Assert.False(FirewallCheck.JustAsked(FirewallState.Blocked, FirewallState.Blocked));
        Assert.False(FirewallCheck.JustAsked(FirewallState.Open, FirewallState.Blocked));
        Assert.False(FirewallCheck.JustAsked(FirewallState.NotAsked, FirewallState.Open));
        Assert.False(FirewallCheck.JustAsked(FirewallState.NotAsked, FirewallState.NotAsked));

        var asking = FirewallCheck.Describe(FirewallState.Asking, false);
        Assert.Equal("Windows Firewall: waiting for your answer to Windows", asking.Brief);
        Assert.Contains("Choose Allow", asking.Text);
        Assert.Null(asking.Fix);
        Assert.Equal(TimeSpan.FromMinutes(1), FirewallCheck.AskingFor);
    }

    // ---- NAT-PMP's messages ----

    [Fact]
    public void NAT_PMP_requests_are_the_protocols_bytes()
    {
        Assert.Equal(5351, NatPmp.Port);
        Assert.Equal(new byte[] { 0, 0 }, NatPmp.AddressRequest());

        // version 0, map TCP, reserved, port 50342 (0xC4A6) inside and outside, 3600 seconds (0x0E10)
        Assert.Equal(
            new byte[] { 0, 2, 0, 0, 0xC4, 0xA6, 0xC4, 0xA6, 0, 0, 0x0E, 0x10 },
            NatPmp.MapRequest(Port, Port, 3600));

        // removal: lifetime 0, and 0 for the port outside
        Assert.Equal(new byte[] { 0, 2, 0, 0, 0xC4, 0xA6, 0, 0, 0, 0, 0, 0 }, NatPmp.MapRequest(Port, 0, 0));

        Assert.Throws<ArgumentOutOfRangeException>(() => NatPmp.MapRequest(0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => NatPmp.MapRequest(70000, 1, 0));
    }

    [Fact]
    public void NAT_PMP_answers_are_read_and_anything_else_is_not_one()
    {
        // the address: version 0, op 128, success, seconds since the router started, 203.0.113.7
        byte[] address = [0, 128, 0, 0, 0, 0, 1, 0, 203, 0, 113, 7];
        Assert.Equal(new NatPmp.Answer.Address("203.0.113.7"), NatPmp.Parse(address, NatPmp.AddressOp));

        // a mapping: op 130, port 50342 here, 50399 (0xC4DF) given outside, 7200 seconds (0x1C20)
        byte[] mapped = [0, 130, 0, 0, 0, 0, 1, 0, 0xC4, 0xA6, 0xC4, 0xDF, 0, 0, 0x1C, 0x20];
        Assert.Equal(new NatPmp.Answer.Mapped(Port, 50399, 7200), NatPmp.Parse(mapped, NatPmp.MapTcpOp));

        // not authorised: what a router with NAT-PMP switched off answers
        byte[] refused = [0, 130, 0, 2, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        Assert.Equal(new NatPmp.Answer.Refused(2), NatPmp.Parse(refused, NatPmp.MapTcpOp));
        Assert.Equal(RouterPort.NotAuthorised, ((NatPmp.Answer.Refused)NatPmp.Parse(refused, NatPmp.MapTcpOp)!).Code);

        // an answer to another request, another version's, a short one, a request echoed back
        Assert.Null(NatPmp.Parse(address, NatPmp.MapTcpOp));
        Assert.Null(NatPmp.Parse(mapped, NatPmp.AddressOp));
        Assert.Null(NatPmp.Parse([2, 128, 0, 0, 0, 0, 1, 0, 203, 0, 113, 7], NatPmp.AddressOp));
        Assert.Null(NatPmp.Parse(address.AsSpan(0, 10), NatPmp.AddressOp));
        Assert.Null(NatPmp.Parse(mapped.AsSpan(0, 12), NatPmp.MapTcpOp));
        Assert.Null(NatPmp.Parse(NatPmp.AddressRequest(), NatPmp.AddressOp));
        Assert.Null(NatPmp.Parse([], NatPmp.AddressOp));

        // the waits double, about eight seconds in all: inside the ten a request is given
        Assert.Equal([250, 500, 1000, 2000, 4000], NatPmp.Waits);
        Assert.True(NatPmp.Waits.Sum() < RouterPort.CallLimit.TotalMilliseconds);
    }

    [Fact]
    public void After_the_fix_the_rules_say_what_came_of_it()
    {
        // open: nothing to add, whatever the copy answered
        Assert.Null(FirewallFix.Outcome(FirewallFix.Allowed, FirewallState.Open));
        Assert.Null(FirewallFix.Outcome(FirewallFix.RuleRefused, FirewallState.Open));

        Assert.Equal("The rule was not added: the change needs an administrator’s yes.", FirewallFix.Outcome(FirewallFix.UacRefused, FirewallState.Blocked));
        Assert.StartsWith("The rule was not added", FirewallFix.Outcome(null, FirewallState.Blocked));
        Assert.StartsWith("Nothing was changed", FirewallFix.Outcome(FirewallFix.NoServer, FirewallState.NotAsked));
        Assert.Equal("Windows Firewall did not take the rule.", FirewallFix.Outcome(FirewallFix.RuleRefused, FirewallState.Blocked));
        Assert.StartsWith("The rule is in place, but", FirewallFix.Outcome(FirewallFix.Allowed, FirewallState.BlocksEverything));
        Assert.StartsWith("The rule is in place, but", FirewallFix.Outcome(FirewallFix.Allowed, FirewallState.OtherNetworks));
    }
}
