// <copyright file="Z2026_12_05_ConversionStepsMigration.cs" company="Robert S.">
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
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Serilog;

/// <summary>
///     Creates the table that records each conversion that replaced a download's file or made a copy of it, in the
///     Transfers database, so a download's history and its copies outlive a restart.
/// </summary>
/// <remarks>
///     A migration rather than a model change alone: EnsureCreated does nothing to a database that already exists.
/// </remarks>
public class Z2026_12_05_ConversionStepsMigration : IMigration
{
    public Z2026_12_05_ConversionStepsMigration(ConnectionStringDictionary connectionStrings)
    {
        ConnectionString = connectionStrings[Database.Transfers];
    }

    private ILogger Log { get; } = Serilog.Log.ForContext<Z2026_12_05_ConversionStepsMigration>();
    private string ConnectionString { get; }

    // the columns a first form of the table, made before copies were recorded, lacks
    private static readonly string[] Later = ["Kind", "Path"];

    public bool NeedsToBeApplied()
    {
        var schema = SchemaInspector.GetDatabaseSchema(ConnectionString);

        return !schema.TryGetValue("ConversionSteps", out var columns)
            || Later.Any(name => !columns.Any(column => column.Name == name));
    }

    public void Apply()
    {
        if (!NeedsToBeApplied())
        {
            Log.Information("> Migration {Name} is not necessary or has already been applied", nameof(Z2026_12_05_ConversionStepsMigration));
            return;
        }

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        try
        {
            Log.Information("> Creating the conversion steps table...");

            void Exec(string sql)
            {
                using var command = new SqliteCommand(sql, connection, transaction);
                command.ExecuteNonQuery();
            }

            Exec(@"
            CREATE TABLE IF NOT EXISTS ConversionSteps (
                Id INTEGER NOT NULL CONSTRAINT PK_ConversionSteps PRIMARY KEY AUTOINCREMENT,
                TransferId TEXT NOT NULL,
                ConvertedAt TEXT NOT NULL,
                Kind TEXT NOT NULL DEFAULT 'replace',
                Path TEXT NULL,
                Target TEXT NOT NULL,
                FromFile TEXT NOT NULL,
                ToFile TEXT NOT NULL
            );");

            // a table made in its first form gets the columns it lacks; a new one has them already
            var columns = new HashSet<string>();

            using (var info = new SqliteCommand("PRAGMA table_info(ConversionSteps);", connection, transaction))
            using (var reader = info.ExecuteReader())
            {
                while (reader.Read())
                {
                    columns.Add(reader.GetString(1));
                }
            }

            if (!columns.Contains("Kind"))
            {
                Exec(@"ALTER TABLE ConversionSteps ADD COLUMN Kind TEXT NOT NULL DEFAULT 'replace';");
            }

            if (!columns.Contains("Path"))
            {
                Exec(@"ALTER TABLE ConversionSteps ADD COLUMN Path TEXT NULL;");
            }

            Exec(@"CREATE INDEX IF NOT EXISTS IDX_ConversionSteps_TransferId ON ConversionSteps (TransferId);");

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
