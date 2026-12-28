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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Quotes.Services;

namespace NomNomzBot.Infrastructure.Quotes.PipelineActions;

/// <summary>
/// Pipeline action <c>delete_quote</c>: deletes one quote. A number is never used again, so a repeat deletes nothing else.
/// Usage example: { "type": "delete_quote", "number": "{args.1}" }
/// </summary>
public sealed class DeleteQuoteAction(IQuoteService quotes) : ICommandAction
{
    public string ActionType => "delete_quote";

    public LocalizedText Category => new("pipeline.category.quotes");

    public LocalizedText Description => new("pipeline.delete_quote.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [QuoteStep.Number(new("pipeline.delete_quote.number.help"))];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (QuoteStep.ReadNumber(action) is not int number)
            return QuoteStep.NoNumber(ActionType);

        Result deleted = await quotes.DeleteAsync(ctx.BroadcasterId, number, ctx.CancellationToken);
        return deleted.IsSuccess switch
        {
            true => ActionResult.Success($"deleted quote #{number}"),
            false => QuoteStep.Failed(ActionType, deleted),
        };
    }
}
