// <copyright file="ISendConnector.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
///     A kind of destination: an adapter between Send's core and one place files go (a folder; later a DJ library).
/// </summary>
/// <remarks>
///     <para>
///         The core keeps the queue, the states, the retries, the conversion first, the on-completion rule, the API and
///         the dialog; it knows nothing of any connector. A connector checks its own settings, says what it can do
///         (<see cref="Capabilities"/>), whether it can take files now (<see cref="CheckAsync"/>), and delivers
///         (<see cref="SendAsync"/>). Nothing here assumes a destination is a directory.
///     </para>
///     <para>
///         A connector is added by registering it in dependency injection as an <see cref="ISendConnector"/>; the
///         <see cref="SendConnectors"/> registry finds it by its <see cref="Kind"/>, which is what a destination's
///         <c>connector</c> names. See docs/send.md, "Connectors".
///     </para>
/// </remarks>
public interface ISendConnector
{
    /// <summary>
    ///     Gets the kind a destination names to use this connector: <c>folder</c>.
    /// </summary>
    string Kind { get; }

    /// <summary>
    ///     What is wrong with a destination's settings, in words; none when they are right.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <returns>The problems.</returns>
    IEnumerable<string> Validate(SendDestination destination);

    /// <summary>
    ///     What the connector does for a destination whose settings are right.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <returns>Its capabilities.</returns>
    SendCapabilities Capabilities(SendDestination destination);

    /// <summary>
    ///     Whether the destination can take files now. Not ready is not a failure: the sends wait, at no cost.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    /// <returns>The answer.</returns>
    Task<SendReadiness> CheckAsync(SendDestination destination, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Forgets what the connector keeps of a destination's last check, so the next <see cref="CheckAsync"/> looks
    ///     afresh: what "check now" asks. A connector that keeps nothing has nothing to forget.
    /// </summary>
    /// <param name="destination">The destination.</param>
    void ForgetReadiness(SendDestination destination)
    {
    }

    /// <summary>
    ///     Delivers a batch, at most <see cref="SendCapabilities.MaxBatch"/> items, and answers for each, in order.
    /// </summary>
    /// <remarks>
    ///     Each delivery must be safe to do twice: a restart may hand over again an item whose delivery was cut short.
    ///     An exception fails the whole batch, as a <see cref="SendResultKinds.Failed"/> for each item.
    /// </remarks>
    /// <param name="destination">The destination.</param>
    /// <param name="batch">The items.</param>
    /// <param name="progress">Where to report how far each item has got.</param>
    /// <param name="cancellationToken">A token to cancel the delivery.</param>
    /// <returns>One result per item, in the batch's order.</returns>
    Task<IReadOnlyList<SendResult>> SendAsync(SendDestination destination, IReadOnlyList<SendItem> batch, IProgress<SendProgress> progress, CancellationToken cancellationToken = default);
}

/// <summary>
///     The connectors in this build, by kind: the registry a destination's <c>connector</c> is looked up in.
/// </summary>
public class SendConnectors
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SendConnectors"/> class.
    /// </summary>
    /// <param name="connectors">Every connector registered.</param>
    public SendConnectors(IEnumerable<ISendConnector> connectors)
    {
        ByKind = (connectors ?? [])
            .GroupBy(c => c.Kind, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Gets the kinds there are connectors for.
    /// </summary>
    public IReadOnlyCollection<string> Kinds => ByKind.Keys;

    private Dictionary<string, ISendConnector> ByKind { get; }

    /// <summary>
    ///     The connector of a kind, or null where this build has none.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The connector, or null.</returns>
    public ISendConnector Find(string kind)
        => !string.IsNullOrWhiteSpace(kind) && ByKind.TryGetValue(kind.Trim(), out var connector) ? connector : null;
}
