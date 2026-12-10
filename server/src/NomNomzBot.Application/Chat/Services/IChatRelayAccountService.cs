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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Chat.Services;

/// <summary>One chat account the streamer marked as a relay: a bot that copies chat from another platform.</summary>
public sealed record ChatRelayAccountDto(string Provider, string UserId, string DisplayName);

/// <summary>
/// The relay accounts of a channel. Lines from them are relayed copies: they show in the chat, marked,
/// and never count for commands, currency, metrics or first messages.
/// </summary>
public interface IChatRelayAccountService
{
    /// <summary>True when this chatter is a relay account of the channel. Cached: safe on the chat hot path.</summary>
    Task<bool> IsRelayAsync(
        Guid tenantId,
        string provider,
        string userId,
        CancellationToken ct = default
    );

    /// <summary>The channel's relay accounts.</summary>
    Task<IReadOnlyList<ChatRelayAccountDto>> ListAsync(
        Guid tenantId,
        CancellationToken ct = default
    );

    /// <summary>Marks or unmarks one chatter as a relay account, and returns the new list.</summary>
    Task<Result<IReadOnlyList<ChatRelayAccountDto>>> SetAsync(
        Guid tenantId,
        ChatRelayAccountDto account,
        bool isRelay,
        CancellationToken ct = default
    );
}
