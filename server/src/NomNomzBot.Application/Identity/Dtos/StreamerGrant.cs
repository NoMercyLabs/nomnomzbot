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
/// The tokens of a sign-in that gave every streamer permission of its platform. It exists only between the
/// platform's answer and the vault.
/// </summary>
/// <param name="Tokens">The tokens the platform gave.</param>
/// <param name="Scopes">Every permission the person gave.</param>
/// <param name="ClientId">The app of this installation the person gave them to.</param>
public sealed record StreamerGrant(
    StoreTokensDto Tokens,
    IReadOnlyList<string> Scopes,
    string ClientId
);
