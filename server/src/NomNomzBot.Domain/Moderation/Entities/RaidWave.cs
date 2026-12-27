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
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Entities;

/// <summary>
/// A window in which a wave of strangers may be a hate raid. It opens on a raid or on a burst of strangers
/// and stays "watching" until the strangers share an attack pattern ("suspected"). The bot only restricts
/// the marked strangers; it never bans in this flow. A person releases them, or the wave closes by itself.
/// </summary>
public class RaidWave : BaseEntity, ITenantScoped
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BroadcasterId { get; set; }

    /// <summary>The platform key the wave happens on (the Twitch key for a Twitch channel).</summary>
    [MaxLength(20)]
    public string Provider { get; set; } = null!;

    public DateTime OpenedAt { get; set; }

    /// <summary>What opened the wave. One of <see cref="RaidWaveTriggers"/>.</summary>
    [MaxLength(20)]
    public string Trigger { get; set; } = null!;

    /// <summary>The raid assessment of the raider when the wave opened on a raid.</summary>
    public Guid? RaidAssessmentId { get; set; }

    /// <summary>One of <see cref="RaidWaveStates"/>.</summary>
    [MaxLength(20)]
    public string State { get; set; } = RaidWaveStates.Watching;

    /// <summary>Who released the wave. Null while a person has not decided.</summary>
    [MaxLength(100)]
    public string? DecidedBy { get; set; }

    public DateTime? ClosedAt { get; set; }

    /// <summary>When a stranger was last marked, or a marked one last wrote. The quiet-close timer counts from here.</summary>
    public DateTime? LastMarkedAt { get; set; }

    /// <summary>True when the bot turned Shield Mode on for this wave, so the bot turns it off again.</summary>
    public bool ShieldStartedByBot { get; set; }

    public List<RaidWaveMember> Members { get; set; } = [];
}

/// <summary>What opened a <see cref="RaidWave"/>.</summary>
public static class RaidWaveTriggers
{
    public const string Raid = "raid";
    public const string Burst = "burst";
}

/// <summary>Where a <see cref="RaidWave"/> stands.</summary>
public static class RaidWaveStates
{
    public const string Watching = "watching";
    public const string Suspected = "suspected";
    public const string Released = "released";
    public const string Closed = "closed";

    /// <summary>A wave in one of these states still looks at new chatters.</summary>
    public static bool IsOpen(string state) => state is Watching or Suspected;
}
