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

namespace NomNomzBot.Domain.Identity.Entities;

/// <summary>
/// An append-only record that a stored OAuth token was read: which connection and token type, who asked (person,
/// API key or the system) and when. Never holds token text. A row stands for every read by the same actor in
/// that minute. A plain entity keyed by a <c>long</c> identity, with no soft delete and no foreign key, so the
/// record outlives the connection it names.
/// </summary>
public class IntegrationTokenReadLog
{
    public long Id { get; set; }
    public Guid ConnectionId { get; set; }
    public Guid? BroadcasterId { get; set; }
    public string Provider { get; set; } = null!;
    public string TokenType { get; set; } = null!;

    /// <summary>One of <c>person</c>, <c>api_key</c>, <c>system</c> (the journal actor kinds).</summary>
    public string ActorKind { get; set; } = null!;
    public Guid? ActorUserId { get; set; }
    public string? ActorTokenId { get; set; }
    public DateTime OccurredAt { get; set; }
}
