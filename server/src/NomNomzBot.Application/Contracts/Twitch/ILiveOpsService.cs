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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Puts text of the channel on Twitch as a poll, a prediction or a stream marker. The dashboard and the
/// pipeline steps both go through here, so the text filter holds for both.
/// </summary>
public interface ILiveOpsService
{
    /// <summary>Starts a poll; fails with <see cref="TwitchErrorCodes.TextFlagged"/> on a blocked word.</summary>
    Task<Result<TwitchPoll>> CreatePollAsync(
        Guid broadcasterId,
        CreatePollRequest request,
        CancellationToken ct = default
    );

    /// <summary>Starts a prediction; fails with <see cref="TwitchErrorCodes.TextFlagged"/> on a blocked word.</summary>
    Task<Result<TwitchPrediction>> CreatePredictionAsync(
        Guid broadcasterId,
        CreatePredictionRequest request,
        CancellationToken ct = default
    );

    /// <summary>Marks the live position; fails with <see cref="TwitchErrorCodes.TextFlagged"/> on a blocked word.</summary>
    Task<Result<TwitchStreamMarker>> CreateMarkerAsync(
        Guid broadcasterId,
        string? description,
        CancellationToken ct = default
    );

    /// <summary>
    /// The outbound text gate: fails with <see cref="TwitchErrorCodes.TextFlagged"/> and
    /// <paramref name="flaggedMessage"/> when the light profanity filter flags any of the texts.
    /// </summary>
    Result CheckText(IEnumerable<string?> texts, string flaggedMessage);
}
