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

/// <summary>Unban appeals, one row per Twitch request per channel.</summary>
public class UnbanAppealConfiguration : IEntityTypeConfiguration<UnbanAppeal>
{
    public void Configure(EntityTypeBuilder<UnbanAppeal> builder)
    {
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => new { e.BroadcasterId, e.TwitchRequestId }).IsUnique();

        builder.Property(e => e.TwitchRequestId).HasMaxLength(100);
        builder.Property(e => e.RequesterTwitchId).HasMaxLength(100);
        builder.Property(e => e.RequesterLogin).HasMaxLength(100);
        builder.Property(e => e.Text).HasMaxLength(2000);
        builder.Property(e => e.VerdictReason).HasMaxLength(1000);
    }
}
