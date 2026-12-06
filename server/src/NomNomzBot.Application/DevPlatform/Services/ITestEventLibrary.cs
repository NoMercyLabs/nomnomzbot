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

using NomNomzBot.Application.DevPlatform.Dtos;

namespace NomNomzBot.Application.DevPlatform.Services;

/// <summary>
/// The one library of test events: for every event in the <see cref="IEventCatalog"/>, its category, platform and
/// named sample variants. Variant 0 is the official sample the SDK declares; the others change named fields of it,
/// so every variant keeps the official shape.
/// </summary>
public interface ITestEventLibrary
{
    /// <summary>Every event a script may see, ordered by event type.</summary>
    IReadOnlyList<TestEventEntryDto> Entries();
}
