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

namespace NomNomzBot.Domain.Platform;

/// <summary>
/// A soft-deletable row that stores a sealed secret. The secret does not outlive the row: the soft-delete
/// interceptor empties it at the moment the row is deleted.
/// </summary>
public interface ISealedSecretHolder
{
    /// <summary>Empties every stored secret of this row.</summary>
    void ShredSecrets();
}
