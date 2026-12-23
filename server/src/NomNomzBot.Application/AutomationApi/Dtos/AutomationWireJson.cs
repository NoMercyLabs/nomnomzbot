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

using System.Text.Json;
using System.Text.Json.Serialization;

namespace NomNomzBot.Application.AutomationApi.Dtos;

/// <summary>
/// The JSON settings of the automation stream. The API hands in its REST settings, so both surfaces read and
/// write ids in the same way.
/// </summary>
public sealed class AutomationWireJson(JsonSerializerOptions rest)
{
    /// <summary>Exactly what REST uses: for request bodies and for the data of an answer.</summary>
    public JsonSerializerOptions Rest { get; } = rest;

    /// <summary>For the frame itself and for events: the same, but an empty field stays visible as null.</summary>
    public JsonSerializerOptions Frames { get; } =
        new(rest) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };
}
