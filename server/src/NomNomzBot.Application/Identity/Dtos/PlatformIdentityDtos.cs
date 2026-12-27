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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>
/// One external identity linked to the caller's account (platform-identity §4). Never carries tokens — those
/// live in the vault. Returned by <c>GET auth/identities</c>, primary first.
/// </summary>
public sealed record UserIdentityDto(
    Guid Id,
    string Provider,
    string ProviderUserId,
    string ProviderUsername,
    string? ProviderDisplayName,
    string? ProviderAvatarUrl,
    bool IsPrimary,
    DateTime LinkedAt,
    DateTime? LastLoginAt
);

/// <summary>
/// A login provider the client may offer on the login screen (platform-identity §4). <see cref="Enabled"/> is
/// the descriptor being registered AND its feature flag resolving true for this deployment — the login screen
/// renders only enabled providers, so there are never dead buttons. <see cref="Flows"/> are wire tokens
/// (<c>device_code</c> | <c>auth_code_pkce</c> | <c>auth_code</c>) telling the client which handshake to run.
/// </summary>
public sealed record LoginProviderDto(
    string Key,
    string DisplayName,
    IReadOnlyList<string> Flows,
    bool Enabled
);
