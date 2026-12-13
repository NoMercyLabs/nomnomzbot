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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The operator-scoped blocked-term fan-out. It resolves the actor's channel set from Twitch's authority — Get
/// Moderated Channels for the operator, not the local DB — and acts in each AS THE OPERATOR (their own token).
/// Best-effort: a channel that fails (rate-limit, no longer a mod, missing scope) is recorded in the result, never
/// aborts the rest. The ban and unban fan-out was removed (S-MASSBAN-P1-REMOVE).
/// </summary>
public interface IOperatorNetworkBanService
{
    /// <summary>
    /// Adds <paramref name="text"/> to the Twitch blocked-terms list of the operator's own channel and of every
    /// channel Twitch says they moderate, AS THE OPERATOR, best-effort per channel. Twitch returns the existing term
    /// when it is already blocked, so a repeat is harmless. Text must be 2–500 characters after trimming.
    /// </summary>
    Task<Result<NetworkBanResult>> BlockTermAcrossModeratedAsync(
        Guid operatorUserId,
        string text,
        CancellationToken ct = default
    );

    /// <summary>
    /// The reversal of <see cref="BlockTermAcrossModeratedAsync"/>: in each of the same channels, finds the term by
    /// its text (case-insensitive) and removes it. A channel that does not hold the term counts as done.
    /// </summary>
    Task<Result<NetworkBanResult>> UnblockTermAcrossModeratedAsync(
        Guid operatorUserId,
        string text,
        CancellationToken ct = default
    );
}

/// <summary>The outcome of a network ban: how many channels were attempted, how many succeeded, and per-channel detail.</summary>
public sealed record NetworkBanResult(
    int Attempted,
    int Succeeded,
    IReadOnlyList<ChannelBanOutcome> Channels
);

/// <summary>One channel's ban outcome — its login, whether the ban landed, and the error when it did not.</summary>
public sealed record ChannelBanOutcome(string BroadcasterLogin, bool Succeeded, string? Error);
