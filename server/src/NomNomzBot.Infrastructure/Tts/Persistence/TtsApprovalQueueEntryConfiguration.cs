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
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Converters;

namespace NomNomzBot.Infrastructure.Tts.Persistence;

public class TtsApprovalQueueEntryConfiguration : IEntityTypeConfiguration<TtsApprovalQueueEntry>
{
    public void Configure(EntityTypeBuilder<TtsApprovalQueueEntry> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.BroadcasterId).IsRequired();
        builder.Property(e => e.RequestedByTwitchUserId).IsRequired().HasMaxLength(50);
        builder
            .Property(e => e.RequesterPlatform)
            .IsRequired()
            .HasMaxLength(20)
            .HasDefaultValue("twitch");
        builder.Property(e => e.RequestedByDisplayName).HasMaxLength(255);
        builder.Property(e => e.OriginalText).IsRequired();
        builder.Property(e => e.VoiceId).IsRequired().HasMaxLength(255);
        builder.Property(e => e.Provider).HasMaxLength(20);
        builder.Property(e => e.Status).IsRequired().HasMaxLength(20);
        builder.Property(e => e.SourceMessageId).HasMaxLength(255);
        builder.Property(e => e.RewardId).HasMaxLength(64);
        builder.Property(e => e.RedemptionId).HasMaxLength(64);

        // [VC:JSON] TEXT-as-JSON on both Postgres and SQLite.
        builder
            .Property(e => e.SpokenNames)
            .HasConversion(
                JsonValueConverter.Converter<List<string>>(),
                JsonValueConverter.Comparer<List<string>>()
            );

        // The mod queue reads pending entries for a channel, newest-first (P.1a index).
        builder.HasIndex(e => new
        {
            e.BroadcasterId,
            e.Status,
            e.CreatedAt,
        });

        // Reference FK is Restrict: the entry is an audit row that outlives the channel delete (a soft delete
        // anyway), and Restrict keeps the migration free of multiple-cascade-path ambiguity. RequestedByUserId /
        // ReviewedByUserId are stored as bare guids (no nav): a pipeline/system utterance carries Guid.Empty, which
        // a hard Users FK would reject — the truthful key is the snapshotted Twitch id, as on TtsUsageRecord.
        builder
            .HasOne(e => e.Channel)
            .WithMany()
            .HasForeignKey(e => e.BroadcasterId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
