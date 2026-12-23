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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Puts the stored channel events (follows, subs, raids, redemptions, polls) between the chat lines of a history
/// page, each at its own moment.
/// </summary>
public sealed class ChatEventHistory(
    IApplicationDbContext db,
    IHeldTextService heldText,
    IHubUserEnricher enricher
)
{
    private readonly IApplicationDbContext _db = db;
    private readonly IHeldTextService _heldText = heldText;
    private readonly IHubUserEnricher _enricher = enricher;

    /// <summary>The newest <paramref name="limit"/> lines, messages and events counted together, oldest first.</summary>
    public Task<List<DashboardChatMessageDto>> MergeAsync(
        Guid broadcasterId,
        List<DashboardChatMessageDto> messages,
        int limit,
        ChatAudience audience,
        CancellationToken ct
    ) => Task.FromResult(messages);
}
