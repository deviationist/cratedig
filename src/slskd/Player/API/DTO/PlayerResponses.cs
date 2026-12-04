// <copyright file="PlayerResponses.cs" company="Robert S.">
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

namespace slskd.Player.API;

using System.Text.Json;

/// <summary>
///     A stream ticket.
/// </summary>
public record StreamTicketResponse
{
    /// <summary>
    ///     Gets the ticket, for the <c>ticket</c> query parameter of the audio and art routes.
    /// </summary>
    public string Ticket { get; init; }

    /// <summary>
    ///     Gets a value indicating whether an analysis provider is configured, so the page knows whether to draw any
    ///     analysis at all without asking about a file to find out.
    /// </summary>
    public bool Analysis { get; init; }
}

/// <summary>
///     Where a download's analysis stands.
/// </summary>
public record AnalysisResponse
{
    /// <summary>
    ///     Gets the state: <c>off</c>, <c>ready</c>, <c>pending</c>, <c>none</c> or <c>unavailable</c>.
    /// </summary>
    public string State { get; init; }

    /// <summary>
    ///     Gets the provider's document, when ready. Its shape is docs/player-analysis-provider.schema.json.
    /// </summary>
    public JsonElement? Analysis { get; init; }

    /// <summary>
    ///     Gets the seconds to wait before asking again, when pending.
    /// </summary>
    public int? RetryAfter { get; init; }

    /// <summary>
    ///     Gets why there is nothing to show, when there is not.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    ///     Gets the BPM the file's own tag holds, when ready and the file has one. Beside the document rather than in
    ///     it: the document is the analyser's, and the tag is the file's.
    /// </summary>
    public FileTagResponse FileTag { get; init; }

    /// <summary>
    ///     The response for an answer.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The response.</returns>
    public static AnalysisResponse From(AnalysisAnswer answer) => new()
    {
        State = answer.State.ToString().ToLowerInvariant(),
        Analysis = answer.Analysis,
        RetryAfter = answer.RetryAfter,
        Reason = answer.Reason,
    };
}

/// <summary>
///     The BPM a file's own tag holds.
/// </summary>
public record FileTagResponse
{
    /// <summary>
    ///     Gets the tempo the tag holds.
    /// </summary>
    public double Bpm { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the tag is a measurement: a <c>BPM_MEASURED</c> marker beside it agrees with it.
    /// </summary>
    public bool Measured { get; init; }
}

/// <summary>
///     The saved analyses.
/// </summary>
public record SavedAnalysesResponse
{
    /// <summary>
    ///     Gets a value indicating whether analysis is on, so a page can leave the saved analyses out where
    ///     none are made.
    /// </summary>
    public bool Configured { get; init; }

    /// <summary>
    ///     Gets the number of downloads with an analysis saved, or, from a delete, the number whose analysis was deleted.
    /// </summary>
    public int Downloads { get; init; }
}
