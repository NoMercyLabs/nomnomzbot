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

namespace NomNomzBot.Application.Chat.Services;

/// <summary>
/// Who chatted in a channel lately, found by name. Twitch marks only an <c>@name</c> as a mention, so a name typed
/// without the @ is recognized here.
/// </summary>
public interface IChatterNameMemory
{
    /// <summary>Records the sender of a chat line.</summary>
    void Remember(Guid broadcasterId, KnownChatter chatter);

    /// <summary>The recent chatters of a channel by login and display name; the lookup ignores case.</summary>
    Task<IReadOnlyDictionary<string, KnownChatter>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}

/// <summary>A person who chatted lately, with the chat color of their last line that had one.</summary>
public sealed record KnownChatter(
    string UserId,
    string Login,
    string DisplayName,
    string? ColorHex
);
