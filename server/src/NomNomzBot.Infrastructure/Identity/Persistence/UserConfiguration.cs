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

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id).IsRequired();

        builder.Property(e => e.TwitchUserId).HasMaxLength(50);

        builder.HasIndex(e => e.TwitchUserId).IsUnique().HasDatabaseName("IX_User_TwitchUserId");

        builder.Property(e => e.Platform).IsRequired().HasMaxLength(20);

        builder.Property(e => e.Username).IsRequired().HasMaxLength(255);

        builder.Property(e => e.UsernameNormalized).IsRequired().HasMaxLength(255);

        builder.HasIndex(e => e.UsernameNormalized).HasDatabaseName("IX_User_UsernameNormalized");

        builder.Property(e => e.EmailCipher).HasMaxLength(512);

        builder.Property(e => e.DisplayName).IsRequired().HasMaxLength(255);

        builder.Property(e => e.NickName).HasMaxLength(255);

        builder.Property(e => e.Timezone).HasMaxLength(50);

        builder.Property(e => e.Description).HasMaxLength(500);

        builder.Property(e => e.ProfileImageUrl).HasMaxLength(2048);

        builder.Property(e => e.OfflineImageUrl).HasMaxLength(2048);

        builder.Property(e => e.Color).HasMaxLength(7);

        builder.Property(e => e.BroadcasterType).IsRequired().HasMaxLength(50).HasDefaultValue("");

        builder.Property(e => e.IsYouTubeChannelVerified).HasDefaultValue(false);

        builder.Property(e => e.Enabled).HasDefaultValue(true);

        builder.Property(e => e.PronounManualOverride).IsRequired();

        builder.Property(e => e.ArrivalIntent).HasMaxLength(20);

        // Unused: lurking lives on ViewerProfile. The version still running during a deploy reads this
        // column, so it stays mapped until a later release drops it.
        builder.Property<bool>("IsLurking").HasDefaultValue(false);

        builder.Property(e => e.PronounId);

        builder
            .HasOne(e => e.Pronoun)
            .WithMany()
            .HasForeignKey(e => e.PronounId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(e => e.AltPronounId);

        builder
            .HasOne(e => e.AltPronoun)
            .WithMany()
            .HasForeignKey(e => e.AltPronounId)
            .OnDelete(DeleteBehavior.SetNull);

        // Inverse of Channel.User: one owner, one channel per platform.
        builder
            .HasMany<Channel>()
            .WithOne(c => c.User)
            .HasForeignKey(c => c.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
