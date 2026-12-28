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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;

namespace NomNomzBot.Infrastructure.Quotes;

/// <summary>Changes a part of a quote. The service replaces the whole quote, so the rest is carried along.</summary>
internal static class QuoteRewording
{
    /// <summary>A null <paramref name="text"/> or <paramref name="person"/> keeps the saved one.</summary>
    public static async Task<Result<QuoteDto>> RewordAsync(
        this IQuoteService quotes,
        Guid broadcasterId,
        int number,
        string? text,
        string? person,
        CancellationToken ct
    )
    {
        Result<QuoteDto> saved = await quotes.GetAsync(broadcasterId, number, ct);
        if (saved.IsFailure)
            return saved;

        EditQuoteRequest change = new(
            text ?? saved.Value.Text,
            person ?? saved.Value.QuotedDisplayName,
            saved.Value.ContextGame
        );
        return await quotes.EditAsync(broadcasterId, number, change, ct);
    }
}
