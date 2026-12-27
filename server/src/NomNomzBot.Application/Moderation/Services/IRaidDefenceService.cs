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
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// Defends a channel against a hate raid: a wave of strangers with a shared attack pattern. The bot only
/// restricts the marked strangers and hides them from outputs; it never bans in this flow. A person releases
/// them with <see cref="ReleaseAllAsync"/> (the "Friendly raid: release all" button) or one by one. In a
/// watch-only channel the bot records the wave and warns, and changes nothing in the channel.
/// </summary>
public interface IRaidDefenceService
{
    /// <summary>Opens a watch window for an incoming raid.</summary>
    Task OpenForRaidAsync(RaidEvent raid, CancellationToken ct = default);

    /// <summary>Looks at one chat line: records it and marks and silences strangers who share an attack pattern.</summary>
    Task ObserveChatAsync(ChatMessageReceivedEvent message, CancellationToken ct = default);

    /// <summary>Removes every restriction of the wave, and turns off Shield Mode when the bot turned it on.</summary>
    Task<Result<int>> ReleaseAllAsync(
        Guid broadcasterId,
        Guid waveId,
        string releasedBy,
        CancellationToken ct = default
    );

    /// <summary>Removes the restriction of one stranger of the wave.</summary>
    Task<Result> ReleaseAsync(
        Guid broadcasterId,
        Guid waveId,
        string platformUserId,
        string releasedBy,
        CancellationToken ct = default
    );

    /// <summary>
    /// A moderator changed the flag of a stranger on Twitch. When the restriction is gone, the outputs open
    /// for them again too. Returns how many wave rows were released.
    /// </summary>
    Task<int> ReleaseLiftedAsync(
        Guid broadcasterId,
        string platformUserId,
        string lowTrustStatus,
        string releasedBy,
        CancellationToken ct = default
    );

    /// <summary>Closes the waves that went quiet. Restrictions stay until a person releases them. Returns how many closed.</summary>
    Task<int> CloseQuietWavesAsync(CancellationToken ct = default);
}

/// <summary>Answers whether a viewer is silenced by an open or closed raid wave that nobody released.</summary>
public interface IRaidSilenceGate
{
    Task<bool> IsSilencedAsync(
        Guid broadcasterId,
        string platformUserId,
        CancellationToken ct = default
    );
}
