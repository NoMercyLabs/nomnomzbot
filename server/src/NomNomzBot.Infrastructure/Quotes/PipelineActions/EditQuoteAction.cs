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
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;

namespace NomNomzBot.Infrastructure.Quotes.PipelineActions;

/// <summary>
/// Pipeline action <c>edit_quote</c>: changes the text or the person of one quote. An empty field keeps what is saved.
/// Usage example: { "type": "edit_quote", "number": "{args.1}", "quote_text": "{args.2+}" }
/// </summary>
public sealed class EditQuoteAction(IQuoteService quotes) : ICommandAction
{
    public string ActionType => "edit_quote";

    public IReadOnlyList<string> OutputVariables => QuoteStep.Outputs;

    public LocalizedText Category => new("pipeline.category.quotes");

    public LocalizedText Description => new("pipeline.edit_quote.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            QuoteStep.Number(new("pipeline.edit_quote.number.help")),
            new(
                QuoteStep.TextField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.edit_quote.quote_text.help")
            ),
            new(
                QuoteStep.PersonField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.edit_quote.quoted_person.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (QuoteStep.ReadNumber(action) is not int number)
            return QuoteStep.NoNumber(ActionType);

        string text = action.GetText(QuoteStep.TextField);
        string person = action.GetText(QuoteStep.PersonField);
        if (text.Length == 0 && person.Length == 0)
            return ActionResult.Failure(
                $"{ActionType}: give the new text, the new person, or both",
                "VALIDATION_FAILED"
            );

        Result<QuoteDto> edited = await quotes.RewordAsync(
            ctx.BroadcasterId,
            number,
            text.Length > 0 ? text : null,
            person.Length > 0 ? person : null,
            ctx.CancellationToken
        );
        return edited.IsSuccess switch
        {
            true => QuoteStep.Done(ctx, edited.Value),
            false => QuoteStep.Failed(ActionType, edited),
        };
    }
}
