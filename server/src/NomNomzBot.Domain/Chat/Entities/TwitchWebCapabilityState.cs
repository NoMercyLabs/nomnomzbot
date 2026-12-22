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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Chat.Entities;

/// <summary>
/// The health of one chat capability built on Twitch's web API, for one channel owner. No row means the
/// capability was never checked. <see cref="ChangedAt"/> marks when the state last changed, so a notice
/// about one broken spell keeps one key however many re-checks fail.
/// </summary>
public class TwitchWebCapabilityState : ITenantScoped
{
    public long Id { get; set; }
    public Guid BroadcasterId { get; set; }
    public string Capability { get; set; } = null!;
    public string State { get; set; } = null!;
    public string? Reason { get; set; }
    public DateTime ChangedAt { get; set; }

    /// <summary>When the timed re-check runs next; null when no re-check can fix it.</summary>
    public DateTime? NextCheckAt { get; set; }

    /// <summary>Failed calls in a row since the state became broken; sets the re-check backoff.</summary>
    public int FailedChecks { get; set; }
}
