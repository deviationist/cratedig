// <copyright file="SendDestinations.cs" company="Robert S.">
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

using Microsoft.Extensions.Options;

namespace slskd.Transfers.Send;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static slskd.Options.TransfersOptions;

/// <summary>
///     A destination as it is now: the destination, its connector (null where this build has none), what the connector
///     does for it, and why it cannot be used, where it cannot.
/// </summary>
/// <param name="Destination">The destination.</param>
/// <param name="Connector">Its connector, or null.</param>
/// <param name="Capabilities">What its connector does for it; unavailable with the reason where it cannot be used.</param>
public record ResolvedDestination(SendDestination Destination, ISendConnector Connector, SendCapabilities Capabilities)
{
    /// <summary>
    ///     Gets a value indicating whether it can be used: a connector that takes its settings, available here.
    /// </summary>
    public bool Usable => Connector is not null && Capabilities.Available;
}

/// <summary>
///     The destinations configured, read from the options each time they are asked for, so a change to slskd.yml
///     applies from the next send.
/// </summary>
public class SendDestinations
{
    /// <summary>
    ///     What a destination's name may be.
    /// </summary>
    public static readonly Regex NamePattern = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);

    /// <summary>
    ///     Initializes a new instance of the <see cref="SendDestinations"/> class.
    /// </summary>
    /// <param name="optionsMonitor">The options monitor.</param>
    /// <param name="connectors">The connectors in this build.</param>
    public SendDestinations(IOptionsMonitor<Options> optionsMonitor, SendConnectors connectors)
    {
        OptionsMonitor = optionsMonitor;
        Connectors = connectors;
    }

    private IOptionsMonitor<Options> OptionsMonitor { get; }
    private SendConnectors Connectors { get; }

    /// <summary>
    ///     What is wrong with a destination as configured, apart from its connector's own settings, which only the
    ///     connector can judge.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="destination">Its options.</param>
    /// <returns>The problems, each naming the destination.</returns>
    public static IEnumerable<string> Problems(string name, SendDestinationOptions destination)
    {
        if (string.IsNullOrWhiteSpace(name) || !NamePattern.IsMatch(name))
        {
            yield return $"The send destination name '{name}' must be 1 to 64 letters, digits, '-' or '_'";
        }

        if (destination is null)
        {
            yield break;
        }

        if (string.IsNullOrWhiteSpace(destination.Connector))
        {
            yield return $"The send destination '{name}' names no connector";
        }

        if (!string.IsNullOrWhiteSpace(destination.Convert) && slskd.Transfers.Conversion.DeviceProfiles.Find(destination.Convert.Trim()) is null)
        {
            var names = string.Join(", ", slskd.Transfers.Conversion.DeviceProfiles.All.Select(p => p.Name));
            yield return $"The send destination '{name}' converts for '{destination.Convert}', which is not a device profile: {names}";
        }
    }

    /// <summary>
    ///     The destinations as configured, without their connectors: the map in slskd.yml, and the one-line folders
    ///     where the map does not have their names. In name order.
    /// </summary>
    /// <param name="options">The Send options.</param>
    /// <returns>The destinations.</returns>
    public static IReadOnlyList<SendDestination> Configured(SendOptions options)
    {
        var all = new Dictionary<string, SendDestination>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(options?.FoldersLine))
        {
            // checked at startup; a line that cannot be read here has none of its destinations, and the log says why
            foreach (var (name, destination) in SendFoldersLine.Parse(options.FoldersLine, out _) ?? [])
            {
                all[name] = Of(name, destination);
            }
        }

        foreach (var (name, destination) in options?.Destinations ?? [])
        {
            if (destination is not null && NamePattern.IsMatch(name ?? string.Empty))
            {
                all[name] = Of(name, destination);
            }
        }

        return all.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Every destination configured, with its connector and what it does, in name order.
    /// </summary>
    /// <returns>The destinations.</returns>
    public IReadOnlyList<ResolvedDestination> All()
        => Configured(OptionsMonitor.CurrentValue.Transfers.Send).Select(Resolve).ToList();

    /// <summary>
    ///     The destination with a name, or null where none has it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The destination, or null.</returns>
    public ResolvedDestination Find(string name)
        => All().FirstOrDefault(d => string.Equals(d.Destination.Name, name, StringComparison.OrdinalIgnoreCase));

    private static SendDestination Of(string name, SendDestinationOptions options)
        => new(
            name,
            string.IsNullOrWhiteSpace(options.Label) ? name : options.Label.Trim(),
            options.Connector?.Trim().ToLowerInvariant(),
            string.IsNullOrWhiteSpace(options.Convert) ? null : options.Convert.Trim(),
            options.OnCompletion,
            options.RemoveRow,
            new Dictionary<string, string>(options.Settings ?? [], StringComparer.OrdinalIgnoreCase));

    private ResolvedDestination Resolve(SendDestination destination)
    {
        var connector = Connectors.Find(destination.Connector);

        if (connector is null)
        {
            return new(destination, null, new SendCapabilities
            {
                Available = false,
                Reason = $"there is no '{destination.Connector}' connector in this build",
            });
        }

        var problems = connector.Validate(destination).ToList();

        if (problems.Count > 0)
        {
            return new(destination, connector, new SendCapabilities
            {
                Available = false,
                Reason = string.Join("; ", problems),
            });
        }

        return new(destination, connector, connector.Capabilities(destination));
    }
}
