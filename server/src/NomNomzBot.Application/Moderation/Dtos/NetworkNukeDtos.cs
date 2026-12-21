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

namespace NomNomzBot.Application.Moderation.Dtos;

/// <summary>One network-nuke batch (moderation.md §3.4, J.2a). <c>Status</c>: active | partial | reverted.</summary>
public sealed record NetworkNukeBatchDto(
    Guid Id,
    Guid OriginBroadcasterId,
    Guid? InitiatedByUserId,
    string? MatchTerm,
    string? Reason,
    Guid? TargetUserId,
    string? TargetTwitchUserId,
    string? TargetDisplayName,
    int ChannelCount,
    string Status,
    Guid? RevertedByUserId,
    DateTime? RevertedAt,
    DateTime CreatedAt
);

/// <summary>The nuke request; <c>ConfirmationId</c> is the one the server issued for this actor, channel and target.</summary>
public sealed record NetworkNukeRequest
{
    public required string TargetTwitchUserId { get; init; }
    public string? Reason { get; init; }
    public string? MatchTerm { get; init; }
    public required Guid ConfirmationId { get; init; }
}

/// <summary>Asks the server for a nuke confirmation: who would be banned.</summary>
public sealed record NetworkNukeConfirmationRequest
{
    public required string TargetTwitchUserId { get; init; }
}

/// <summary>
/// A server-issued, one-use nuke confirmation: the target, how many channels it reaches, and when it expires.
/// </summary>
public sealed record NetworkNukeConfirmationDto(
    Guid ConfirmationId,
    string TargetTwitchUserId,
    int ChannelCount,
    DateTime ExpiresAt
);
