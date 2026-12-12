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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.Persistence;

public class RaidWaveConfiguration : IEntityTypeConfiguration<RaidWave>
{
    public void Configure(EntityTypeBuilder<RaidWave> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Provider).IsRequired().HasMaxLength(20);
        builder.Property(e => e.Trigger).IsRequired().HasMaxLength(20);
        builder.Property(e => e.State).IsRequired().HasMaxLength(20);
        builder.Property(e => e.DecidedBy).HasMaxLength(100);

        builder
            .HasMany(e => e.Members)
            .WithOne(m => m.Wave)
            .HasForeignKey(m => m.WaveId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasIndex(e => new { e.BroadcasterId, e.State })
            .HasDatabaseName("IX_RaidWave_Broadcaster_State");
    }
}

public class RaidWaveMemberConfiguration : IEntityTypeConfiguration<RaidWaveMember>
{
    public void Configure(EntityTypeBuilder<RaidWaveMember> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.PlatformUserId).IsRequired().HasMaxLength(50);
        builder.Property(e => e.Login).IsRequired().HasMaxLength(100);
        builder.Property(e => e.Mark).IsRequired().HasMaxLength(30);
        builder.Property(e => e.Sample).IsRequired().HasMaxLength(500);
        builder.Property(e => e.ReleasedBy).HasMaxLength(100);

        builder
            .HasIndex(e => new { e.WaveId, e.PlatformUserId })
            .IsUnique()
            .HasDatabaseName("IX_RaidWaveMember_Wave_User");
    }
}
