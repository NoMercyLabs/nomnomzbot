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

namespace NomNomzBot.Infrastructure.Identity.Persistence;

public class ChannelConfiguration : IEntityTypeConfiguration<Channel>
{
    public void Configure(EntityTypeBuilder<Channel> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id).IsRequired();

        builder.Property(e => e.OwnerUserId).IsRequired();

        // Not unique: one owner has a channel per platform. The platform id indexes below stop duplicates.
        builder.HasIndex(e => e.OwnerUserId).HasDatabaseName("IX_Channel_OwnerUserId");

        builder.Property(e => e.TwitchChannelId).HasMaxLength(50);

        builder
            .HasIndex(e => e.TwitchChannelId)
            .IsUnique()
            .HasDatabaseName("IX_Channel_TwitchChannelId");

        builder.Property(e => e.Provider).IsRequired().HasMaxLength(20);

        builder.Property(e => e.ExternalChannelId).IsRequired().HasMaxLength(100);

        builder
            .HasIndex(e => new { e.Provider, e.ExternalChannelId })
            .IsUnique()
            .HasDatabaseName("IX_Channel_Provider_ExternalChannelId");

        builder.Property(e => e.Name).IsRequired().HasMaxLength(25);

        builder.Property(e => e.NameNormalized).IsRequired().HasMaxLength(25);

        builder.HasIndex(e => e.NameNormalized).HasDatabaseName("IX_Channel_NameNormalized");

        builder.Property(e => e.SongRequestPageToken).HasMaxLength(64);
        builder
            .HasIndex(e => e.SongRequestPageToken)
            .IsUnique()
            .HasDatabaseName("IX_Channel_SongRequestPageToken");

        builder.Property(e => e.Status).IsRequired().HasMaxLength(20);

        builder.Property(e => e.SuspendedReason).HasMaxLength(500);

        builder.Property(e => e.DeploymentMode).IsRequired().HasMaxLength(20);

        builder.Property(e => e.BillingTierKey).IsRequired().HasMaxLength(20);

        builder.Property(e => e.BotChoice).HasMaxLength(20);

        builder.Property(e => e.Enabled).HasDefaultValue(true);

        builder.Property(e => e.ShoutoutTemplate).HasMaxLength(Channel.ShoutoutTemplateMaxLength);

        builder.Property(e => e.ShoutoutInterval).HasDefaultValue(10);

        builder.Property(e => e.AutoShoutoutEnabled).HasDefaultValue(false);
        builder.Property(e => e.AcceptsModeratorMassBans).HasDefaultValue(false);
        builder.Property(e => e.AcceptsNetworkBlocks).HasDefaultValue(false);

        builder.Property(e => e.UsernamePronunciation).HasMaxLength(100);

        // Built-in-command voice ([VC:enum] PersonalityTone). Store default = Informative so existing rows
        // backfill to the polite default on migration and a new row never carries a null tone.
        builder
            .Property(e => e.Personality)
            .IsRequired()
            .HasMaxLength(20)
            .HasDefaultValue(Domain.Identity.Enums.PersonalityTone.Informative);

        // Command prefix (e.g. "!"). Store default = "!" so existing rows backfill to the conventional prefix
        // on migration and a new row never carries an empty prefix (which would match every chat message).
        builder.Property(e => e.CommandPrefix).IsRequired().HasMaxLength(5).HasDefaultValue("!");

        builder.Property(e => e.IsOnboarded).IsRequired();

        builder.Property(e => e.OverlayToken).IsRequired().HasMaxLength(36);

        builder.Property(e => e.IsLive).IsRequired();

        builder.Property(e => e.Language).HasMaxLength(50);

        builder.Property(e => e.GameId).HasMaxLength(50);

        builder.Property(e => e.GameName).HasMaxLength(255);

        builder.Property(e => e.Title).HasMaxLength(255);

        builder.Property(e => e.StreamDelay).IsRequired();

        builder.Property(e => e.Tags).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");

        builder
            .Property(e => e.ContentLabels)
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb");

        builder.Property(e => e.IsBrandedContent).IsRequired();

        builder.HasIndex(e => e.OverlayToken).IsUnique().HasDatabaseName("IX_Channel_OverlayToken");
    }
}
