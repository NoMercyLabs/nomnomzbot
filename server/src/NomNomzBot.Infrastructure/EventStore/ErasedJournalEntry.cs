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

using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.EventStore;

/// <summary>The mark on a journal payload whose main person was erased: a read model makes no row about them.</summary>
public static class ErasedJournalEntry
{
    public const string Key = "Erased";

    public static bool IsErased(JObject? payload) => payload?[Key]?.Value<bool?>() == true;
}
