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

/// <summary>
/// One account restricted from another channel. <see cref="DisplayName"/> is null when nobody knows the name.
/// <see cref="RequestedBy"/> and <see cref="RequestedAt"/> are null once the list is deleted (after 90 days).
/// </summary>
public sealed record SharedRestrictionDto(
    string TwitchUserId,
    string? DisplayName,
    string? RequestedBy,
    DateTime? RequestedAt
);
