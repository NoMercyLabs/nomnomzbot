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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Quotes.PipelineActions;

/// <summary>
/// Pipeline action <c>add_quote</c>: saves a new quote, dated now, once per trigger.
/// Usage example: { "type": "add_quote", "quote_text": "{args}", "quoted_person": "{channel}" }
/// </summary>
public sealed class AddQuoteAction(
    IQuoteService quotes,
    IUserService users,
    IApplicationDbContext db,
    TimeProvider clock
) : ICommandAction
{
    public string ActionType => "add_quote";

    public IReadOnlyList<string> OutputVariables => QuoteStep.Outputs;

    public LocalizedText Category => new("pipeline.category.quotes");

    public LocalizedText Description => new("pipeline.add_quote.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                QuoteStep.TextField,
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.add_quote.quote_text.help")
            ),
            new(
                QuoteStep.PersonField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.add_quote.quoted_person.help")
            ),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)
    {
        string text = action.GetText(QuoteStep.TextField);
        string person = action.GetText(QuoteStep.PersonField);
        return db.RunOncePerTriggerAsync(
            clock,
            ctx,
            ActionType,
            text,
            () => AddAsync(ctx, text, person)
        );
    }

    private async Task<ActionResult> AddAsync(
        PipelineExecutionContext ctx,
        string text,
        string person
    )
    {
        // A timer starts a run without a person, so then nobody is named as the one who added it.
        Result<Guid> adder = await users.ResolveTriggeringUserIdAsync(ctx, ActionType);
        AddQuoteRequest request = new(
            text,
            QuotedDisplayName: person.Length > 0 ? person : null,
            ContextGame: null,
            QuotedAt: null,
            CreatedByUserId: adder.IsSuccess ? adder.Value : null
        );
        Result<QuoteDto> added = await quotes.AddAsync(
            ctx.BroadcasterId,
            request,
            ctx.CancellationToken
        );
        return added.IsSuccess switch
        {
            true => QuoteStep.Done(ctx, added.Value),
            false => QuoteStep.Failed(ActionType, added),
        };
    }
}
