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

namespace NomNomzBot.Application.Integrations.Dtos;

/// <summary>
/// What the channel kill switch did: how many connections it removed locally, and which providers did not
/// confirm the revoke on their side. Those connections are ended here only.
/// </summary>
public sealed record ChannelTokenRevocationDto(
    int ConnectionsRevoked,
    IReadOnlyList<string> ProviderRevokeFailures
)
{
    /// <summary>Services that confirmed they took the access back.</summary>
    public IReadOnlyList<string> EndedAtService { get; init; } = [];

    /// <summary>Ended here, but the service offers no way to tell it: the streamer removes the app or key there.</summary>
    public IReadOnlyList<string> RemoveByHand { get; init; } = [];

    /// <summary>Parts that could not be ended and may still be on (see <see cref="ChannelAccessParts"/>).</summary>
    public IReadOnlyList<string> NotEnded { get; init; } = [];

    /// <summary>Everything that was on and is off now: what the streamer connects again to get it back.</summary>
    public IReadOnlyList<string> Disconnected { get; init; } = [];
}
