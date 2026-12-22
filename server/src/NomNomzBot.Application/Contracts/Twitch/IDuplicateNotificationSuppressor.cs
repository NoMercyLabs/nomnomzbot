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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Second-layer EventSub dedupe guard (S-DUPE). The journal dedupe only collapses a redelivery of the SAME
/// message-id. The same real event can also arrive under two message ids through TWO subscriptions: the blue
/// and green colour of a zero-downtime deploy (<c>scripts/switchover.ps1</c>) each hold their own, and a
/// WebSocket re-subscribe leaves the old one live for about a minute.
/// <para>
/// A real repeat arrives again on the SAME subscription. Topics such as <c>channel.cheer</c> carry no
/// per-occurrence field, so four identical cheers have identical bytes. The guard therefore counts per
/// subscription: within the window, each subscription's deliveries of one (broadcaster, type, payload) are
/// numbered 1, 2, 3, …, and delivery number N fans out only when no subscription fanned out an N-th copy yet.
/// The fan-out count is the highest count any one subscription has seen.
/// </para>
/// <para>
/// The claims live in the database every process of a deployment shares, so the second live colour sees them.
/// </para>
/// </summary>
public interface IDuplicateNotificationSuppressor
{
    /// <summary>
    /// Records one delivery of the (<paramref name="broadcasterId"/>, <paramref name="subscriptionType"/>,
    /// <paramref name="rawPayloadJson"/>) triple by <paramref name="subscriptionId"/> as of
    /// <paramref name="now"/>. Returns <c>true</c> when the caller should fan it out: this subscription has
    /// now delivered the triple more often than it was fanned out within <paramref name="window"/>. Returns
    /// <c>false</c> for a copy another subscription already fanned out. Every claim is a unique-constrained
    /// insert, so two processes racing on one triple still fan out each occurrence exactly once.
    /// </summary>
    Task<bool> TryClaimAsync(
        Guid broadcasterId,
        string subscriptionType,
        string subscriptionId,
        string rawPayloadJson,
        DateTimeOffset now,
        TimeSpan window,
        CancellationToken ct = default
    );
}
