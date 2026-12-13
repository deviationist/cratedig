// <copyright file="ConnectivityPanel.cs" company="Robert S.">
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
using System.Globalization;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Whether other people can connect to this computer: the router port and Windows Firewall, held together for
///     the app. It starts and stops the port mapping as the settings say, reads the firewall now and then, and tells
///     the notification area's menu and any <see cref="ConnectivityPanel"/> on show.
/// </summary>
internal sealed class Connectivity : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly Paths paths;
    private readonly Tray tray;
    private readonly PortMapper mapper;
    private readonly DispatcherTimer watch;
    private Window? window;
    private int listenPort;
    private bool reading;
    private FirewallState? lastState;
    private DateTimeOffset askingUntil;
    private bool disposed;

    /// <param name="dispatcher">The app's thread.</param>
    /// <param name="paths">Where the server is.</param>
    /// <param name="tray">The notification area's menu, for its two lines.</param>
    /// <param name="move">Moves the port Soulseek listens on, when the router will not give the one asked (<see cref="RouterPort"/>).</param>
    public Connectivity(Dispatcher dispatcher, Paths paths, Tray tray, Func<int?, int?> move)
    {
        this.dispatcher = dispatcher;
        this.paths = paths;
        this.tray = tray;

        mapper = new PortMapper(dispatcher, move);
        mapper.Changed += status =>
        {
            tray.RouterLine = status is RouterStatus.Off ? null : RouterWords.Describe(status, brief: true);
            Changed?.Invoke();
        };

        // the user answers Windows' own question whenever they do: looked at again every minute
        watch = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => _ = ReadFirewallAsync(), dispatcher);
        watch.Stop();
    }

    /// <summary>The router port or the firewall has something new to say.</summary>
    public event Action? Changed;

    public RouterStatus Router => mapper.Status;

    /// <summary>The firewall as last read; null until it has been.</summary>
    public FirewallView? Firewall { get; private set; }

    /// <summary>The port other Soulseek users connect to.</summary>
    public int ListenPort => listenPort;

    /// <summary>
    ///     Holds the listening port open on the router, or lets it go, as <paramref name="settings"/> say, and reads
    ///     the firewall for that port. Called when the server starts, and again whenever it starts with new settings.
    /// </summary>
    public void Apply(DesktopSettings settings)
    {
        if (disposed)
        {
            return;
        }

        listenPort = settings.ListenPort ?? 0;
        if (settings.OpenPort && settings.ListenPort is int port)
        {
            mapper.Start(port);
        }
        else
        {
            _ = mapper.StopAsync();
        }

        watch.Start();
        _ = ReadFirewallAsync();

        // and once more when the server has had time to listen, and Windows to ask
        _ = dispatcher.InvokeAsync(
            async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(15));
                await ReadFirewallAsync();
            },
            DispatcherPriority.Background);
    }

    /// <summary>On Quit: the router is asked to remove the mapping, and given two seconds to.</summary>
    public async Task StopAsync()
    {
        watch.Stop();
        window?.Close();
        await mapper.StopAsync();
    }

    /// <summary>Reads the firewall's rules again, off the app's thread, and tells what they say.</summary>
    public async Task ReadFirewallAsync()
    {
        if (reading || disposed)
        {
            return;
        }

        reading = true;
        try
        {
            var server = paths.Server;
            var read = await Task.Run(() => Shell.Firewall.Read(server));
            var state = FirewallCheck.State(read, server, listenPort, Environment.ExpandEnvironmentVariables);

            // block rules that were not there a moment ago are Windows' question, still open: not "blocked" yet
            if (FirewallCheck.JustAsked(lastState, state))
            {
                askingUntil = SteadyClock.App.Now + FirewallCheck.AskingFor;
            }

            lastState = state;
            var asking = state == FirewallState.Blocked && SteadyClock.App.Now < askingUntil;
            var view = FirewallCheck.Describe(asking ? FirewallState.Asking : state, read is not null && (read.CurrentProfiles & FirewallCheck.Public) != 0);
            if (view != Firewall)
            {
                if (view.State != Firewall?.State)
                {
                    ShellLog.Write($"firewall: {view.Brief} [{view.Key}{(view.PublicNetwork ? ", public network" : string.Empty)}, {read?.Rules.Count ?? 0} rules for the server]");
                }

                Firewall = view;
                tray.FirewallLine = view.Brief;
                Changed?.Invoke();
            }
        }
        finally
        {
            reading = false;
        }
    }

    /// <summary>
    ///     The fix: a UAC prompt for each of netsh's commands (one where there are no rules for the server yet, two
    ///     where old ones are removed first), then the rules read again. What to tell the user, or null when others
    ///     can now connect.
    /// </summary>
    public async Task<string?> AllowAsync()
    {
        var answer = await Shell.Firewall.AllowAsync(paths.Server, listenPort);
        await ReadFirewallAsync();
        return FirewallFix.Outcome(answer, Firewall?.State ?? FirewallState.Unknown);
    }

    /// <summary>A panel of its own for Settings' Network tab.</summary>
    public ConnectivityPanel Panel() => new(this);

    /// <summary>The panel in a small window of its own, from the notification area's menu.</summary>
    public void ShowWindow()
    {
        if (window is not null)
        {
            window.Activate();
            return;
        }

        window = new Window
        {
            Title = "cratedig: Network",
            Icon = AppIcon.Image,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Panel() },
            Width = 520,
            SizeToContent = SizeToContent.Height,
            MaxHeight = 640,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = true,
        };

        // a window made in code is not given the theme's window style on its own
        if (window.TryFindResource(typeof(Window)) is Style style)
        {
            window.Style = style;
        }

        window.Closed += (_, _) => window = null;
        window.Show();
        window.Activate();
    }

    /// <summary>For the debug bridge's <c>GET /connectivity</c>.</summary>
    public JsonObject Describe() => new()
    {
        ["listenPort"] = listenPort,
        ["router"] = new JsonObject
        {
            ["status"] = Router.Key,
            ["line"] = RouterWords.Describe(Router, brief: true),
            ["text"] = RouterWords.Describe(Router),
        },
        ["firewall"] = Firewall is { } view
            ? new JsonObject
            {
                ["state"] = view.Key,
                ["publicNetwork"] = view.PublicNetwork,
                ["line"] = view.Brief,
                ["text"] = view.Text,
                ["fix"] = view.Fix,
            }
            : null,
    };

    public void Dispose()
    {
        disposed = true;
        watch.Stop();
        mapper.Dispose();
    }
}

/// <summary>
///     Settings' Network, as far as this computer's surroundings go: whether the router opened Soulseek's port, and
///     whether Windows Firewall lets others in, with the button that allows it after one UAC prompt. It keeps itself
///     current while it is on show, and holds nothing once it is not.
/// </summary>
internal sealed class ConnectivityPanel : StackPanel
{
    private readonly Connectivity connectivity;
    private readonly TextBlock router = Text();
    private readonly TextBlock port = Text();
    private readonly TextBlock firewall = Text();
    private readonly TextBlock outcome = Text();
    private readonly Button allow = new()
    {
        Padding = new Thickness(14, 5, 14, 5),
        Margin = new Thickness(0, 10, 0, 0),
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private readonly DispatcherTimer watch;

    public ConnectivityPanel(Connectivity connectivity)
    {
        this.connectivity = connectivity;
        Margin = new Thickness(20);

        Children.Add(Heading("Router"));
        Children.Add(router);
        Children.Add(port);
        Children.Add(Heading("Windows Firewall", top: 20));
        Children.Add(firewall);
        Children.Add(allow);
        Children.Add(outcome);

        port.Opacity = 0.75;
        outcome.Margin = new Thickness(0, 8, 0, 0);
        outcome.Visibility = Visibility.Collapsed;
        allow.Click += async (_, _) => await AllowAsync();

        // while someone looks: the answer to Windows' own question shows within seconds
        watch = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background, (_, _) => _ = connectivity.ReadFirewallAsync(), Dispatcher);
        watch.Stop();

        Loaded += (_, _) =>
        {
            connectivity.Changed += Show;
            watch.Start();
            Show();
            _ = connectivity.ReadFirewallAsync();
        };
        Unloaded += (_, _) =>
        {
            connectivity.Changed -= Show;
            watch.Stop();
        };
    }

    private static TextBlock Text() => new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };

    private static TextBlock Heading(string text, double top = 0) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        FontSize = 15,
        Margin = new Thickness(0, top, 0, 2),
    };

    private void Show()
    {
        router.Text = RouterWords.Describe(connectivity.Router);
        port.Text = connectivity.ListenPort > 0
            ? $"Other people connect to you on port {connectivity.ListenPort.ToString(CultureInfo.InvariantCulture)}."
            : string.Empty;

        var view = connectivity.Firewall;
        firewall.Text = view?.Text ?? "Reading Windows Firewall’s rules…";
        allow.Content = view?.Fix;
        allow.Visibility = view?.Fix is null ? Visibility.Collapsed : Visibility.Visible;

        // what the last try came to is of no interest once others can connect
        if (view?.State == FirewallState.Open)
        {
            outcome.Visibility = Visibility.Collapsed;
        }
    }

    private async Task AllowAsync()
    {
        allow.IsEnabled = false;
        outcome.Visibility = Visibility.Collapsed;
        try
        {
            var said = await connectivity.AllowAsync();
            outcome.Text = said ?? string.Empty;
            outcome.Visibility = said is null ? Visibility.Collapsed : Visibility.Visible;
        }
        finally
        {
            allow.IsEnabled = true;
            Show();
        }
    }
}
