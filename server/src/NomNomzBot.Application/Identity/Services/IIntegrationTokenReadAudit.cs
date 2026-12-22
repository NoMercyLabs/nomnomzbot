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

namespace NomNomzBot.Application.Identity.Services;

/// <summary>
/// Records that a stored token was read: who (the current journal actor), which connection and token type, and
/// when. Never receives token text. A failure to record is logged, never thrown into the read.
/// </summary>
public interface IIntegrationTokenReadAudit
{
    Task RecordAsync(
        Guid connectionId,
        Guid? broadcasterId,
        string provider,
        string tokenType,
        CancellationToken cancellationToken = default
    );
}
