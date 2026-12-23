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

public class ModerationQueueItemConfiguration : IEntityTypeConfiguration<ModerationQueueItem>
{
    public void Configure(EntityTypeBuilder<ModerationQueueItem> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.BroadcasterId).IsRequired();
        builder.Property(e => e.TargetTwitchUserId).HasMaxLength(50);
        builder.Property(e => e.Provider).IsRequired().HasMaxLength(20).HasDefaultValue("twitch");
        builder.Property(e => e.TargetUsernameSnapshot).HasMaxLength(50);
        builder.Property(e => e.AutoModMessageId).HasMaxLength(100);
        builder.Property(e => e.MessageContentSnapshot).HasMaxLength(500);
        builder.Property(e => e.AutoModCategory).HasMaxLength(50);
        builder.Property(e => e.ResolutionAction).HasMaxLength(20);

        // The queue panel lists pending items for a channel; the update-event handler looks a held row up by
        // its Twitch message id to resolve it when Twitch reports the verdict.
        builder.HasIndex(e => new { e.BroadcasterId, e.Status });
        // One row per held message per channel; rows with no held message (flags) are not constrained.
        builder
            .HasIndex(e => new { e.BroadcasterId, e.AutoModMessageId })
            .IsUnique()
            .HasFilter("\"AutoModMessageId\" IS NOT NULL AND \"DeletedAt\" IS NULL");
    }
}
