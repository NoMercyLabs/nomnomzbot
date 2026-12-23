// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform.Persistence.Configurations;

public class RecordConfiguration : IEntityTypeConfiguration<Record>
{
    public void Configure(EntityTypeBuilder<Record> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.BroadcasterId).IsRequired();

        builder.Property(e => e.RecordType).IsRequired().HasMaxLength(50);

        // Portable text, not "jsonb": a Postgres-only column type breaks string.Contains() substring
        // scans (translates to LIKE, which the jsonb ~~ operator doesn't support) and violates the
        // provider-agnostic model (deployment-profile.md "Data layer" — no Postgres-only jsonb/array
        // columns in the shared model).
        builder.Property(e => e.Data).IsRequired();

        builder.Property(e => e.UserId).IsRequired().HasMaxLength(50);
        builder.Property(e => e.Provider).IsRequired().HasMaxLength(20).HasDefaultValue("twitch");

        builder
            .HasOne(e => e.Channel)
            .WithMany()
            .HasForeignKey(e => e.BroadcasterId)
            .OnDelete(DeleteBehavior.Cascade);

        // UserId is the Twitch user id (indexed attribute), not an FK to Users.Id.
        builder.HasIndex(e => e.UserId).HasDatabaseName("IX_Record_UserId");

        builder
            .HasIndex(e => new { e.BroadcasterId, e.RecordType })
            .HasDatabaseName("IX_Record_BroadcasterId_RecordType");
    }
}
