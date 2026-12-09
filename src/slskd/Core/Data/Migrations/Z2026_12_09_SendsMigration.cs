// <copyright file="Z2026_12_09_SendsMigration.cs" company="Robert S.">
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

namespace slskd.Migrations;

using System;
using Microsoft.Data.Sqlite;
using Serilog;

/// <summary>
///     Creates the table that holds Send's queue -- each download for each destination, with its state -- in the
///     Transfers database, so a send waiting for its destination outlives a restart (docs/send.md).
/// </summary>
/// <remarks>
///     A migration rather than a model change alone: EnsureCreated does nothing to a database that already exists.
/// </remarks>
public class Z2026_12_09_SendsMigration : IMigration
{
    public Z2026_12_09_SendsMigration(ConnectionStringDictionary connectionStrings)
    {
        ConnectionString = connectionStrings[Database.Transfers];
    }

    private ILogger Log { get; } = Serilog.Log.ForContext<Z2026_12_09_SendsMigration>();
    private string ConnectionString { get; }

    public bool NeedsToBeApplied()
    {
        var schema = SchemaInspector.GetDatabaseSchema(ConnectionString);
        return !schema.ContainsKey("Sends");
    }

    public void Apply()
    {
        if (!NeedsToBeApplied())
        {
            Log.Information("> Migration {Name} is not necessary or has already been applied", nameof(Z2026_12_09_SendsMigration));
            return;
        }

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        try
        {
            Log.Information("> Creating the sends table...");

            void Exec(string sql)
            {
                using var command = new SqliteCommand(sql, connection, transaction);
                command.ExecuteNonQuery();
            }

            Exec(@"
            CREATE TABLE IF NOT EXISTS Sends (
                Id INTEGER NOT NULL CONSTRAINT PK_Sends PRIMARY KEY AUTOINCREMENT,
                TransferId TEXT NOT NULL,
                Destination TEXT NOT NULL,
                State TEXT NOT NULL,
                Code TEXT NULL,
                Already INTEGER NOT NULL DEFAULT 0,
                Automatic INTEGER NOT NULL DEFAULT 0,
                Attempts INTEGER NOT NULL DEFAULT 0,
                NextAttemptAt TEXT NULL,
                Message TEXT NULL,
                QueuedAt TEXT NOT NULL,
                StartedAt TEXT NULL,
                EndedAt TEXT NULL,
                Name TEXT NULL,
                Mode TEXT NOT NULL DEFAULT 'copy',
                Replace INTEGER NOT NULL DEFAULT 0,
                RemoveRow INTEGER NOT NULL DEFAULT 0,
                Again INTEGER NOT NULL DEFAULT 0,
                Size INTEGER NULL,
                Ref TEXT NULL,
                LandedName TEXT NULL
            );");

            Exec(@"CREATE INDEX IF NOT EXISTS IDX_Sends_TransferId ON Sends (TransferId);");
            Exec(@"CREATE INDEX IF NOT EXISTS IDX_Sends_DestinationState ON Sends (Destination, State);");

            transaction.Commit();
            Log.Information("> Done!");
        }
        catch (Exception)
        {
            transaction.Rollback();
            throw;
        }
    }
}
