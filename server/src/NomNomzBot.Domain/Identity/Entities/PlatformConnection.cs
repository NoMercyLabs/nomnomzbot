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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Identity.Entities;

/// <summary>
/// One streaming-platform presence attached to a <see cref="Channel"/> (product decision D1/D2 —
/// PRODUCT-ALIGNMENT.md: one channel, many platform connections, not one channel per platform). This
/// is the S019a data-model foundation only — no provisioner wiring, no reads/writes elsewhere in the
/// app yet fold through this entity.
/// </summary>
public class PlatformConnection : SoftDeletableEntity
{
    // Surrogate UUIDv7 PK, matching Channel's own id convention (schema §1.1, A.2).
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ChannelId { get; set; }

    // Streaming platform this connection is on ([VC:enum] AuthEnums.Platform) — the same string-constant
    // set Channel.Provider already uses; not a new enum.
    [MaxLength(20)]
    public string Provider { get; set; } = AuthEnums.Platform.Twitch;

    // The platform's own channel/broadcaster id for this connection.
    [MaxLength(100)]
    public string ExternalChannelId { get; set; } = "";

    [MaxLength(255)]
    public string DisplayName { get; set; } = "";

    // Whether this is the channel's primary/original platform connection.
    public bool IsPrimary { get; set; }

    /// <summary>The login name on this platform.</summary>
    [MaxLength(255)]
    public string Login { get; set; } = "";

    /// <summary>[VC:enum] <see cref="AuthEnums.PlatformConnectionState"/>.</summary>
    [MaxLength(20)]
    public string State { get; set; } = AuthEnums.PlatformConnectionState.Connected;

    /// <summary>
    /// The id of the linked <see cref="Channel"/> row this platform had before it hung under the main channel.
    /// Old addresses, keys and links carry that id. No foreign key: it outlives the row.
    /// </summary>
    public Guid? FormerChannelId { get; set; }

    /// <summary>When the streamer connected this platform; null while only a moderator opened it.</summary>
    public DateTime? ConnectedAt { get; set; }

    // From here on: the platform columns of Channel. ChannelConnectionWriter keeps both in step.
    public bool IsLive { get; set; }

    [MaxLength(255)]
    public string? Title { get; set; }

    [MaxLength(50)]
    public string? GameId { get; set; }

    [MaxLength(255)]
    public string? GameName { get; set; }

    [MaxLength(50)]
    public string? Language { get; set; }

    public int StreamDelay { get; set; }

    public List<string> Tags { get; set; } = [];

    public List<string> ContentLabels { get; set; } = [];

    public bool IsBrandedContent { get; set; }

    public DateTime? BotJoinedAt { get; set; }

    public bool? BotIsModerator { get; set; }

    [MaxLength(50)]
    public string? BotModeratorStatusBotUserId { get; set; }

    public DateTime? BotModeratorStatusChangedAt { get; set; }

    public DateTime? BotModeratorRemovedAt { get; set; }

    [MaxLength(20)]
    public string? BotChoice { get; set; }

    public DateTime? RewardsSyncedAt { get; set; }

    [ForeignKey(nameof(ChannelId))]
    public virtual Channel Channel { get; set; } = null!;
}
