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
/// A dashboard ban request. <see cref="Scope"/> is only <c>"this_channel"</c> (default); any other value is refused
/// with a 400. A <see cref="DurationSeconds"/> turns the ban into a timeout.
/// </summary>
public sealed record BanUserRequest(
    string TargetTwitchUserId,
    string? Reason = null,
    int? DurationSeconds = null,
    string Scope = "this_channel"
);

/// <summary>
/// A dashboard unban request — the reversal of <see cref="BanUserRequest"/>. <see cref="Scope"/> is only
/// <c>"this_channel"</c> (default); any other value is refused with a 400.
/// </summary>
public sealed record UnbanUserRequest(string TargetTwitchUserId, string Scope = "this_channel");

/// <summary>
/// The outcome of a ban, unban or blocked-term sweep: one <see cref="ChannelBanOutcomeDto"/> per channel touched.
/// </summary>
public sealed record NetworkBanResultDto(
    int Attempted,
    int Succeeded,
    IReadOnlyList<ChannelBanOutcomeDto> Channels
);

/// <summary>One channel's ban outcome — its login, whether the ban landed, and the error when it did not.</summary>
public sealed record ChannelBanOutcomeDto(string BroadcasterLogin, bool Succeeded, string? Error);
