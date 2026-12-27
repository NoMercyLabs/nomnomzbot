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
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Adds a word or phrase to Twitch's blocked terms, or takes it off.</summary>
public sealed class SetBlockedTermAction(IPipelineRoomService room) : ICommandAction
{
    private const string Add = "add";
    private const string Remove = "remove";

    private static readonly string[] Changes = [Add, Remove];

    public string ActionType => "set_blocked_term";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_blocked_term.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "term",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.set_blocked_term.term.help")
            ),
            new(
                "change",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Changes,
                Description: new("pipeline.set_blocked_term.change.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string term = (action.GetString("term") ?? string.Empty).Trim();
        // A variable nobody filled in stays in the text as written, for example {args}.
        if (term.Length == 0 || term.Contains('{'))
            return ModerationStep.Invalid(
                ActionType,
                "no word was given. Type the word after the command, or fill it in in the step"
            );

        string? change = ModerationStep.ReadChoice(action, "change");
        if (change is not (Add or Remove))
            return ModerationStep.Invalid(ActionType, "choose add or remove");

        Result changed = await room.SetBlockedTermAsync(
            ctx.BroadcasterId,
            term,
            blocked: change == Add,
            ctx.CancellationToken
        );
        // The word itself stays out of the result: a next step could post it in chat.
        return changed.IsSuccess switch
        {
            true => ActionResult.Success(
                change == Add ? "blocked term added" : "blocked term removed"
            ),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }
}
