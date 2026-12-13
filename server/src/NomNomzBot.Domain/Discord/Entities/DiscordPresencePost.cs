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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Discord.Entities;

/// <summary>
/// One row per streaming guild member whose go-live was handled from the Discord presence feed
/// (S-DISCORD-LIVE-PRESENCE). The unique <c>(GuildConnectionId, DiscordUserId, StreamKey)</c> index is the
/// one-post-per-member-per-stream guard; <see cref="PostedAt"/> drives the 10-minute per-member limit;
/// <see cref="RoleApplied"/> records that the live role must be taken back when the stream ends.
/// </summary>
public class DiscordPresencePost : ITenantScoped
{
    public Guid Id { get; set; }

    /// <summary>The guild owner's channel (the tenant whose go-live rule was used).</summary>
    public Guid BroadcasterId { get; set; }

    public Guid GuildConnectionId { get; set; }

    [MaxLength(50)]
    public string DiscordUserId { get; set; } = null!;

    [MaxLength(50)]
    public string TwitchLogin { get; set; } = null!;

    /// <summary>Stream URL plus the instant Discord started the activity: one value per stream.</summary>
    [MaxLength(255)]
    public string StreamKey { get; set; } = null!;

    /// <summary><c>sent</c> | <c>failed</c> | <c>skipped</c>: the dispatcher outcome of the post.</summary>
    [MaxLength(20)]
    public string Status { get; set; } = null!;

    public bool RoleApplied { get; set; }

    public DateTime PostedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;

    [ForeignKey(nameof(GuildConnectionId))]
    public virtual DiscordGuildConnection GuildConnection { get; set; } = null!;
}
