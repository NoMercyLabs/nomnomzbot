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
using NomNomzBot.Domain.Chat.Entities;

namespace NomNomzBot.Infrastructure.Platform.Persistence.Configurations;

public class TwitchWebCapabilityStateConfiguration
    : IEntityTypeConfiguration<TwitchWebCapabilityState>
{
    public void Configure(EntityTypeBuilder<TwitchWebCapabilityState> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Capability).IsRequired().HasMaxLength(50);
        builder.Property(e => e.State).IsRequired().HasMaxLength(20);
        builder.Property(e => e.Reason).HasMaxLength(30);

        builder.HasIndex(e => new { e.BroadcasterId, e.Capability }).IsUnique();
        builder.HasIndex(e => e.NextCheckAt);
    }
}
