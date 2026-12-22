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

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>One capability's health as the dashboard reads it.</summary>
public sealed record TwitchWebCapabilityDto(
    string Name,
    string State,
    string? Reason,
    DateTime? ChangedAt
);

/// <summary>A broken capability that is due for its timed re-check.</summary>
public sealed record TwitchWebDueCheck(Guid BroadcasterId, string Capability);

/// <summary>Whether a token is saved, and the health of every capability. Never the token itself.</summary>
public sealed record TwitchWebAccessDto(
    bool HasToken,
    IReadOnlyList<TwitchWebCapabilityDto> Capabilities
);

/// <summary>The token the owner pastes. Write-only.</summary>
public sealed record SaveTwitchWebTokenDto(string Token);

/// <summary>The badges the owner may wear in the channel, and the one worn now (none when both are null).</summary>
public sealed record TwitchBadgeChoiceDto(
    IReadOnlyList<TwitchWearableBadgeDto> Badges,
    string? SelectedSetId,
    string? SelectedVersion
);

public sealed record TwitchWearableBadgeDto(
    string SetId,
    string Version,
    string Title,
    string ImageUrl
);

public sealed record SelectTwitchBadgeDto(string SetId, string Version);
