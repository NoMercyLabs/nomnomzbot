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
/// What is true about one sign-in of a channel. <see cref="Connected"/> means it works now;
/// <see cref="NeedsReauth"/> means it is stored but only a new sign-in makes it work again. Both are never
/// true together. <see cref="LoginOnly"/> means the owner only signs in to the dashboard with it.
/// </summary>
public sealed record ConnectionStateDto(
    string Provider,
    bool Connected,
    bool NeedsReauth,
    bool DecryptFailed,
    bool LoginOnly,
    string? AccountName,
    IReadOnlyList<string> Scopes,
    Guid? ConnectionId
);
