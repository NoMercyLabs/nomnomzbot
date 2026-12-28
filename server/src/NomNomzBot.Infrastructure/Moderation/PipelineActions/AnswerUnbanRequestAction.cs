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

/// <summary>Approves or denies the open unban request of one named viewer on Twitch.</summary>
public sealed class AnswerUnbanRequestAction(
    IPipelinePersonService people,
    IPipelineHeldAnswerService answers
) : ICommandAction
{
    public string ActionType => "answer_unban_request";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.answer_unban_request.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.answer_unban_request.user_id.help")),
            HeldAnswerStep.Field(new("pipeline.answer_unban_request.answer.help")),
            new(
                "note",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.answer_unban_request.note.help")
            ),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        HeldAnswerStep.RunAsync(
            people,
            ctx,
            action,
            (person, approve) =>
                answers.AnswerUnbanRequestAsync(
                    ctx.BroadcasterId,
                    person,
                    approve,
                    ReadNote(action),
                    ctx.CancellationToken
                ),
            "unban request"
        );

    // The viewer reads the note, so a variable nobody filled in, for example {args.2+}, is left out.
    private static string? ReadNote(ActionDefinition action)
    {
        string note = (action.GetString("note") ?? string.Empty).Trim();
        return note.Length == 0 || note.Contains('{') ? null : note;
    }
}
