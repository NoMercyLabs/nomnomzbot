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

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>
/// One command run as it is kept on the chat message that asked for it, so the chat history shows the same
/// command line as the live feed.
/// </summary>
/// <param name="CommandName">The canonical command name.</param>
/// <param name="Arguments">The text after the command trigger.</param>
/// <param name="Succeeded">True when the run ended without an error.</param>
/// <param name="Outcome">What the run did.</param>
public sealed record StoredCommandRun(
    string CommandName,
    string Arguments,
    bool Succeeded,
    CommandOutcome Outcome
)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>The run stored in <paramref name="json"/>; null when nothing is stored or it cannot be read.</summary>
    public static StoredCommandRun? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<StoredCommandRun>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
