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
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Approves or denies the one message of a named viewer that is held for review.</summary>
public sealed class AnswerHeldMessageAction(
    IPipelinePersonService people,
    IPipelineHeldAnswerService answers
) : ICommandAction
{
    public string ActionType => "answer_held_message";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.answer_held_message.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.answer_held_message.user_id.help")),
            HeldAnswerStep.Field(new("pipeline.answer_held_message.answer.help")),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        HeldAnswerStep.RunAsync(
            people,
            ctx,
            action,
            (person, approve) =>
                answers.AnswerHeldMessageAsync(
                    ctx.BroadcasterId,
                    person,
                    approve,
                    ctx.CancellationToken
                ),
            "held message"
        );
}
