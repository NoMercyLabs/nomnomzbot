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

namespace NomNomzBot.Infrastructure.Platform.Persistence.Configurations;

public class IntegrationTokenReadLogConfiguration
    : IEntityTypeConfiguration<IntegrationTokenReadLog>
{
    public void Configure(EntityTypeBuilder<IntegrationTokenReadLog> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Provider).IsRequired().HasMaxLength(30);
        builder.Property(e => e.TokenType).IsRequired().HasMaxLength(20);
        builder.Property(e => e.ActorKind).IsRequired().HasMaxLength(20);
        builder.Property(e => e.ActorTokenId).HasMaxLength(100);

        builder.HasIndex(e => new { e.ConnectionId, e.OccurredAt });
        builder.HasIndex(e => e.OccurredAt);
    }
}
