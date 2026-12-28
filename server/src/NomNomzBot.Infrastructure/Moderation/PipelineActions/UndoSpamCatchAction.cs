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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>
/// Undoes a wrong spam catch: the newest one of the channel, or the newest one of a named viewer. The step says
/// which of the two, so a name that was not filled in never frees somebody else.
/// </summary>
public sealed class UndoSpamCatchAction(IPipelinePersonService people, IPipelineSpamService spam)
    : ICommandAction
{
    private const string Last = "last";
    private const string OfViewer = "viewer";

    public string ActionType => "undo_spam_catch";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.undo_spam_catch.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "catch",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Last, OfViewer],
                Description: new("pipeline.undo_spam_catch.catch.help")
            ),
            new(
                PersonStep.UserIdField,
                PipelineActionFieldKind.TwitchUser,
                Templated: true,
                Description: new("pipeline.undo_spam_catch.user_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? choice = ModerationStep.ReadChoice(action, "catch");
        if (choice is not (Last or OfViewer))
            return ModerationStep.Invalid(ActionType, "choose the last catch or a viewer");

        PipelinePerson? viewer = null;
        if (choice == OfViewer)
        {
            Result<PipelinePerson> found = await people.FindAsync(
                ctx,
                action.GetString(PersonStep.UserIdField),
                ctx.CancellationToken
            );
            if (found.IsFailure)
                return ModerationStepFailure.From(ActionType, found);
            viewer = found.Value;
        }

        Result<PipelinePerson> undone = await spam.UndoCatchAsync(
            ctx.BroadcasterId,
            viewer,
            ctx.CancellationToken
        );
        if (undone.IsFailure)
            return ModerationStepFailure.From(ActionType, undone);

        PersonStep.Store(ctx, undone.Value);
        return ActionResult.Success($"the spam catch of {undone.Value.DisplayName} is undone");
    }
}
