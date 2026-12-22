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

/// <summary>
/// The stored health of each web-API chat capability per channel owner. A change pushes the channel's
/// attention inbox, so the dashboard hides or shows the feature live.
/// </summary>
public interface ITwitchWebCapabilityHealth
{
    /// <summary>Every capability in the catalogue with its state; one never checked is unknown.</summary>
    Task<IReadOnlyList<TwitchWebCapabilityDto>> ListAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    Task RecordWorkingAsync(
        Guid broadcasterId,
        string capability,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Marks the capability broken. The first failure starts one notice and schedules a re-check after
    /// 15 minutes; each later failure keeps that notice and doubles the wait, at most one hour.
    /// </summary>
    Task RecordBrokenAsync(
        Guid broadcasterId,
        string capability,
        string reason,
        CancellationToken cancellationToken = default
    );

    /// <summary>Forgets every state of the channel, so all its capabilities are unknown again.</summary>
    Task ResetAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>The broken capabilities whose re-check time has come, over every channel.</summary>
    Task<IReadOnlyList<TwitchWebDueCheck>> ListDueChecksAsync(
        CancellationToken cancellationToken = default
    );
}
