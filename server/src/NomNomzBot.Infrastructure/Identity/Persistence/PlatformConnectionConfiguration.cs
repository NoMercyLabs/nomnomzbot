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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity.Persistence;

public class PlatformConnectionConfiguration : IEntityTypeConfiguration<PlatformConnection>
{
    public void Configure(EntityTypeBuilder<PlatformConnection> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id).IsRequired();

        builder.Property(e => e.ChannelId).IsRequired();

        builder.Property(e => e.Provider).IsRequired().HasMaxLength(20);

        builder.Property(e => e.ExternalChannelId).IsRequired().HasMaxLength(100);

        builder
            .HasIndex(e => new { e.Provider, e.ExternalChannelId })
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_PlatformConnection_Provider_ExternalChannelId");

        builder.HasIndex(e => e.ChannelId).HasDatabaseName("IX_PlatformConnection_ChannelId");

        builder
            .HasIndex(e => new { e.ChannelId, e.Provider })
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_PlatformConnection_ChannelId_Provider");

        // The previous version adds rows without these columns while both run, so each has a default.
        builder.Property(e => e.Login).HasDefaultValue("");
        builder.Property(e => e.State).HasDefaultValue(AuthEnums.PlatformConnectionState.Connected);
        builder.Property(e => e.Tags).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        builder
            .Property(e => e.ContentLabels)
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb");

        builder.Property(e => e.DisplayName).IsRequired().HasMaxLength(255);

        builder.Property(e => e.IsPrimary).IsRequired();

        builder.Property(e => e.IsLive).IsRequired();

        builder
            .HasOne(e => e.Channel)
            .WithMany(c => c.PlatformConnections)
            .HasForeignKey(e => e.ChannelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
