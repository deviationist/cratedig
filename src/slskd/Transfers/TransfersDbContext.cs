// <copyright file="TransfersDbContext.cs" company="JP Dillingham">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) JP Dillingham.
//   │ Copyright (c) 2026 Robert S.
//   │ Modified: share link and analysis tables, and every transfer timestamp read back as UTC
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
//   │ SPDX-FileCopyrightText: JP Dillingham
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd.Transfers
{
    using System;
    using System.Text.Json;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
    using slskd.Transfers.ShareLinks;

    public class TransfersDbContext : DbContext
    {
        public TransfersDbContext(DbContextOptions<TransfersDbContext> options)
            : base(options)
        {
        }

        public DbSet<Batch> Batches { get; set; }
        public DbSet<Transfer> Transfers { get; set; }
        public DbSet<ShareLink> ShareLinks { get; set; }
        public DbSet<ShareLinkFile> ShareLinkFiles { get; set; }
        public DbSet<ShareLinkAccess> ShareLinkAccesses { get; set; }
        public DbSet<ShareLinkRecipient> ShareLinkRecipients { get; set; }
        public DbSet<slskd.Player.StoredAnalysis> Analyses { get; set; }
        public DbSet<slskd.Player.DownloadAnalysis> DownloadAnalyses { get; set; }
        public DbSet<slskd.Player.BpmTagWrite> BpmTagWrites { get; set; }
        public DbSet<slskd.Transfers.Conversion.ConversionStep> ConversionSteps { get; set; }
        public DbSet<slskd.Transfers.Send.SendJob> Sends { get; set; }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            // this is absolutely NOT IDEAL and will accellerate the move away from EF
            // we have to do this to store both the integer and the string value in the database
            // well, we don't *HAVE* to, but storing the string allows external apps to understand transfer history
            // and not need to work out the flags. storing the integer allows us to use bitwise operations in queries,
            // which is the main driver for this.
            foreach (var entry in ChangeTracker.Entries<Transfer>())
            {
                if (entry.State == EntityState.Added || entry.State == EntityState.Modified)
                {
#pragma warning disable CS0618 // Type or member is obsolete
                    entry.Entity.StateDescription = entry.Entity.State.ToString();
#pragma warning restore CS0618 // Type or member is obsolete
                }
            }

            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ConfigureTransfers(modelBuilder);
            ConfigureBatches(modelBuilder);
            ConfigureShareLinks(modelBuilder);
            ConfigureAnalyses(modelBuilder);
            ConfigureConversionSteps(modelBuilder);
            ConfigureSends(modelBuilder);
        }

        private void ConfigureSends(ModelBuilder modelBuilder)
        {
            var send = modelBuilder.Entity<slskd.Transfers.Send.SendJob>();

            send.ToTable("Sends");

            send.Property(s => s.QueuedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            send.Property(s => s.StartedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            send.Property(s => s.EndedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            send.Property(s => s.NextAttemptAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            // the downloads list reads the sends of the downloads it lists; the workers, what is due per destination
            send.HasIndex(s => s.TransferId).HasDatabaseName("IDX_Sends_TransferId");
            send.HasIndex(s => new { s.Destination, s.State }).HasDatabaseName("IDX_Sends_DestinationState");
        }

        private void ConfigureConversionSteps(ModelBuilder modelBuilder)
        {
            modelBuilder
                .Entity<slskd.Transfers.Conversion.ConversionStep>()
                .Property(e => e.ConvertedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            // the target and the two files are documents: what ffprobe reads may grow, and a reader wants a whole step
            var step = modelBuilder.Entity<slskd.Transfers.Conversion.ConversionStep>();

            step.Property(s => s.Target)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, new JsonSerializerOptions().WithStandardOptions()),
                    v => JsonSerializer.Deserialize<slskd.Transfers.Conversion.ConversionHistoryTarget>(v, new JsonSerializerOptions().WithStandardOptions()))
                .HasColumnName("Target")
                .HasColumnType("TEXT");

            step.Property(s => s.From)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, new JsonSerializerOptions().WithStandardOptions()),
                    v => JsonSerializer.Deserialize<slskd.Transfers.Conversion.ConversionHistoryFile>(v, new JsonSerializerOptions().WithStandardOptions()))
                .HasColumnName("FromFile")
                .HasColumnType("TEXT");

            step.Property(s => s.To)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, new JsonSerializerOptions().WithStandardOptions()),
                    v => JsonSerializer.Deserialize<slskd.Transfers.Conversion.ConversionHistoryFile>(v, new JsonSerializerOptions().WithStandardOptions()))
                .HasColumnName("ToFile")
                .HasColumnType("TEXT");

            // the downloads list reads the steps of the downloads it lists
            modelBuilder
                .Entity<slskd.Transfers.Conversion.ConversionStep>()
                .HasIndex(s => s.TransferId)
                .HasDatabaseName("IDX_ConversionSteps_TransferId");
        }

        private void ConfigureAnalyses(ModelBuilder modelBuilder)
        {
            modelBuilder
                .Entity<slskd.Player.StoredAnalysis>()
                .Property(e => e.StoredAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            // a new version of the analyser drops everything made by the others
            modelBuilder
                .Entity<slskd.Player.StoredAnalysis>()
                .HasIndex(a => a.Version)
                .HasDatabaseName("IDX_Analyses_Version");

            modelBuilder
                .Entity<slskd.Player.DownloadAnalysis>()
                .HasIndex(d => d.AnalysisId)
                .HasDatabaseName("IDX_DownloadAnalyses_AnalysisId");

            modelBuilder
                .Entity<slskd.Player.BpmTagWrite>()
                .Property(e => e.WrittenAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        }

        private void ConfigureShareLinks(ModelBuilder modelBuilder)
        {
            modelBuilder
                .Entity<ShareLink>()
                .Property(e => e.CreatedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<ShareLink>()
                .Property(e => e.ExpiresAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<ShareLink>()
                .HasMany(l => l.Files)
                .WithOne()
                .HasForeignKey(f => f.ShareLinkId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder
                .Entity<ShareLink>()
                .HasMany(l => l.Accesses)
                .WithOne()
                .HasForeignKey(a => a.ShareLinkId)
                .OnDelete(DeleteBehavior.Cascade);

            // the sweep starts with this lookup
            modelBuilder
                .Entity<ShareLink>()
                .HasIndex(l => l.ExpiresAt)
                .HasDatabaseName("IDX_ShareLinks_ExpiresAt");

            modelBuilder
                .Entity<ShareLinkFile>()
                .HasIndex(f => f.ShareLinkId)
                .HasDatabaseName("IDX_ShareLinkFiles_ShareLinkId");

            modelBuilder
                .Entity<ShareLinkAccess>()
                .Property(e => e.CreatedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<ShareLinkAccess>()
                .Property(e => e.SentAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<ShareLinkAccess>()
                .Property(e => e.RevokedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<ShareLinkAccess>()
                .Property(e => e.LastDownloadedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            // and every public request with this one
            modelBuilder
                .Entity<ShareLinkAccess>()
                .HasIndex(a => a.Token)
                .IsUnique()
                .HasDatabaseName("IDX_ShareLinkAccesses_Token");

            modelBuilder
                .Entity<ShareLinkAccess>()
                .HasIndex(a => a.ShareLinkId)
                .HasDatabaseName("IDX_ShareLinkAccesses_ShareLinkId");

            modelBuilder
                .Entity<ShareLinkRecipient>()
                .Property(e => e.FirstSentAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<ShareLinkRecipient>()
                .Property(e => e.LastSentAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        }

        private void ConfigureTransfers(ModelBuilder modelBuilder)
        {
            // SQLite drops DateTimeKind; every transfer timestamp is written as UTC, so read each one back as UTC
            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.RequestedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.EnqueuedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.StartedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.EndedAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.NextAttemptAt)
                .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);

            modelBuilder
                .Entity<Transfer>()
                .Property(d => d.Direction)
                .HasConversion(new EnumToStringConverter<Soulseek.TransferDirection>());

            modelBuilder
                .Entity<Transfer>()
                .HasIndex(t => t.Direction)
                .HasDatabaseName("IDX_Transfers_Direction");

            modelBuilder
                .Entity<Transfer>()
                .HasIndex(t => t.State)
                .HasDatabaseName("IDX_Transfers_State");

            modelBuilder
                .Entity<Transfer>()
                .HasIndex(t => t.Removed)
                .HasDatabaseName("IDX_Transfers_Removed");

            modelBuilder
                .Entity<Transfer>()
                .Property(e => e.Attempts)
                .HasDefaultValue(0); // force EF to match the migration

            modelBuilder
                .Entity<Transfer>()
                .HasIndex(t => t.BatchId)
                .HasDatabaseName("IDX_Transfers_BatchId");

            // covers the check for existing records when enqueueing uploads and downloads
            modelBuilder
                .Entity<Transfer>()
                .HasIndex(t => new { t.Username, t.Filename })
                .HasDatabaseName("IDX_Transfers_UsernameFilename");

            // covers the GetUserStatistics method that backs limit checks
            // check every so often with EXPLAIN to make sure it's being shown as a covering index
            modelBuilder
                .Entity<Transfer>()
                .HasIndex(e => new { e.Username, e.Direction, e.EndedAt, e.StartedAt, e.State, e.Size })
                .HasDatabaseName("IDX_Transfers_UserUploadStatistics");
        }

        private void ConfigureBatches(ModelBuilder modelBuilder)
        {
            modelBuilder
                .Entity<Batch>()
                .Property(e => e.CreatedAt)
                .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            modelBuilder
                .Entity<Batch>()
                .HasMany(b => b.Transfers)
                .WithOne()
                .HasForeignKey(t => t.BatchId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder
                .Entity<Batch>()
                .Property(b => b.Options)
                .HasConversion(
                    convertToProviderExpression: v => JsonSerializer.Serialize(v, new JsonSerializerOptions().WithStandardOptions()),
                    convertFromProviderExpression: v => JsonSerializer.Deserialize<BatchOptions>(v, new JsonSerializerOptions().WithStandardOptions()))
                .HasColumnType("TEXT");

            modelBuilder
                .Entity<Batch>()
                .HasIndex(b => b.SearchId)
                .HasDatabaseName("IDX_Batches_SearchId");
        }
    }
}
