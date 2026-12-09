// <copyright file="SendStore.cs" company="Robert S.">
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
using Microsoft.EntityFrameworkCore;

/// <summary>
///     The sends, in the transfers database's <c>Sends</c> table: the queue, kept across a restart.
/// </summary>
public class SendStore
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SendStore"/> class.
    /// </summary>
    /// <param name="contextFactory">The transfers database.</param>
    public SendStore(IDbContextFactory<TransfersDbContext> contextFactory)
    {
        ContextFactory = contextFactory;
    }

    private IDbContextFactory<TransfersDbContext> ContextFactory { get; }

    /// <summary>
    ///     Adds a send.
    /// </summary>
    /// <param name="job">The send; its id is filled in.</param>
    /// <returns>The send.</returns>
    public virtual SendJob Add(SendJob job)
    {
        using var context = ContextFactory.CreateDbContext();
        context.Sends.Add(job);
        context.SaveChanges();
        return job;
    }

    /// <summary>
    ///     Writes a send back as it is now.
    /// </summary>
    /// <param name="job">The send.</param>
    public virtual void Update(SendJob job)
    {
        using var context = ContextFactory.CreateDbContext();
        context.Sends.Update(job);
        context.SaveChanges();
    }

    /// <summary>
    ///     A send by its id, or null.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>The send, or null.</returns>
    public virtual SendJob Get(long id)
    {
        using var context = ContextFactory.CreateDbContext();
        return context.Sends.AsNoTracking().FirstOrDefault(s => s.Id == id);
    }

    /// <summary>
    ///     The sends of some downloads to a destination, newest first.
    /// </summary>
    /// <param name="download">The download.</param>
    /// <param name="destination">The destination's name.</param>
    /// <returns>The sends.</returns>
    public virtual List<SendJob> Of(Guid download, string destination)
    {
        using var context = ContextFactory.CreateDbContext();

        return context.Sends
            .AsNoTracking()
            .Where(s => s.TransferId == download && s.Destination == destination)
            .OrderByDescending(s => s.Id)
            .ToList();
    }

    /// <summary>
    ///     The sends of some downloads, oldest first, by download: read for a whole list in one query.
    /// </summary>
    /// <param name="downloads">The downloads.</param>
    /// <returns>Each download's sends; a download never sent is not in it.</returns>
    public virtual Dictionary<Guid, List<SendJob>> Of(IEnumerable<Guid> downloads)
    {
        var ids = downloads.Distinct().ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        using var context = ContextFactory.CreateDbContext();

        return context.Sends
            .AsNoTracking()
            .Where(s => ids.Contains(s.TransferId))
            .OrderBy(s => s.Id)
            .AsEnumerable()
            .GroupBy(s => s.TransferId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>
    ///     The sends not ended, and those that ended since a time, oldest first.
    /// </summary>
    /// <param name="since">The earliest end shown.</param>
    /// <returns>The sends.</returns>
    public virtual List<SendJob> Recent(DateTime since)
    {
        using var context = ContextFactory.CreateDbContext();
        var ended = SendStates.Ended.ToList();

        return context.Sends
            .AsNoTracking()
            .Where(s => !ended.Contains(s.State) || s.EndedAt >= since)
            .OrderBy(s => s.Id)
            .ToList();
    }

    /// <summary>
    ///     The sends due now for a destination, oldest first: queued or waiting, and with no later attempt set.
    /// </summary>
    /// <param name="destination">The destination's name.</param>
    /// <param name="now">The time.</param>
    /// <param name="limit">The most to return.</param>
    /// <returns>The sends.</returns>
    public virtual List<SendJob> Due(string destination, DateTime now, int limit)
    {
        using var context = ContextFactory.CreateDbContext();
        var pending = SendStates.Pending.ToList();

        return context.Sends
            .AsNoTracking()
            .Where(s => s.Destination == destination && pending.Contains(s.State))
            .Where(s => s.NextAttemptAt == null || s.NextAttemptAt <= now)
            .OrderBy(s => s.Id)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    /// <summary>
    ///     The destinations that have a send due now.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <returns>Their names.</returns>
    public virtual List<string> DestinationsDue(DateTime now)
    {
        using var context = ContextFactory.CreateDbContext();
        var pending = SendStates.Pending.ToList();

        return context.Sends
            .AsNoTracking()
            .Where(s => pending.Contains(s.State))
            .Where(s => s.NextAttemptAt == null || s.NextAttemptAt <= now)
            .Select(s => s.Destination)
            .Distinct()
            .ToList();
    }

    /// <summary>
    ///     Marks a send as started, only if it has not started, ended or been cancelled meanwhile: one step, so a
    ///     cancel that comes as its turn comes either wins or loses, never both.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <param name="now">When it starts.</param>
    /// <param name="message">What it is doing, in words.</param>
    /// <returns>Whether it was marked.</returns>
    public virtual bool TryStart(long id, DateTime now, string message)
    {
        using var context = ContextFactory.CreateDbContext();
        var pending = SendStates.Pending.ToList();

        return context.Sends
            .Where(s => s.Id == id && pending.Contains(s.State))
            .ExecuteUpdate(r => r
                .SetProperty(s => s.State, SendStates.Sending)
                .SetProperty(s => s.StartedAt, (DateTime?)now)
                .SetProperty(s => s.Message, message)) == 1;
    }

    /// <summary>
    ///     Cancels a send, only if it has not started.
    /// </summary>
    /// <param name="id">The send.</param>
    /// <param name="now">When.</param>
    /// <returns>Whether it was cancelled.</returns>
    public virtual bool TryCancel(long id, DateTime now)
    {
        using var context = ContextFactory.CreateDbContext();
        var pending = SendStates.Pending.ToList();

        return context.Sends
            .Where(s => s.Id == id && pending.Contains(s.State))
            .ExecuteUpdate(r => r
                .SetProperty(s => s.State, SendStates.Cancelled)
                .SetProperty(s => s.EndedAt, (DateTime?)now)
                .SetProperty(s => s.NextAttemptAt, (DateTime?)null)
                .SetProperty(s => s.Message, "cancelled")) == 1;
    }

    /// <summary>
    ///     Makes every waiting send due now: a destination may be ready.
    /// </summary>
    /// <returns>How many.</returns>
    public virtual int WakeWaiting()
    {
        using var context = ContextFactory.CreateDbContext();

        return context.Sends
            .Where(s => s.State == SendStates.Waiting)
            .ExecuteUpdate(r => r.SetProperty(s => s.NextAttemptAt, (DateTime?)null));
    }

    /// <summary>
    ///     Puts sends a restart cut short back in the queue: a delivery in progress when the server stopped is tried
    ///     again, which each connector makes safe.
    /// </summary>
    /// <returns>How many.</returns>
    public virtual int Recover()
    {
        using var context = ContextFactory.CreateDbContext();

        return context.Sends
            .Where(s => s.State == SendStates.Sending)
            .ExecuteUpdate(r => r
                .SetProperty(s => s.State, SendStates.Queued)
                .SetProperty(s => s.NextAttemptAt, (DateTime?)null)
                .SetProperty(s => s.Message, "queued again after a restart"));
    }

    /// <summary>
    ///     Forgets the ended sends of downloads that are removed or gone, once they ended before a time. Nothing at a
    ///     destination is touched.
    /// </summary>
    /// <param name="before">Sends that ended before this go.</param>
    /// <returns>How many.</returns>
    public virtual int Prune(DateTime before)
    {
        using var context = ContextFactory.CreateDbContext();
        var ended = SendStates.Ended.ToList();

        return context.Sends
            .Where(s => ended.Contains(s.State) && s.EndedAt < before)
            .Where(s => !context.Transfers.Any(t => t.Id == s.TransferId && !t.Removed))
            .ExecuteDelete();
    }
}
