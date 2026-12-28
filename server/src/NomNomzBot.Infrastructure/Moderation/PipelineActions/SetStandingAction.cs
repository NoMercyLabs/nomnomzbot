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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Makes the bot ignore one named viewer, or lets the bot answer them again. Twitch is not told.</summary>
public sealed class SetStandingAction(
    IPipelinePersonService people,
    IPipelineViewerRecordService records
) : ICommandAction
{
    private const string Clear = "clear";

    private static readonly string[] Choices =
    [
        ModerationStanding.Muted,
        ModerationStanding.Shadowbanned,
        ModerationStanding.Blacklisted,
        Clear,
    ];

    public string ActionType => "set_standing";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_standing.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.set_standing.user_id.help")),
            new(
                "standing",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Choices,
                Description: new("pipeline.set_standing.standing.help")
            ),
            new(
                "reason",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.set_standing.reason.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? standing = ModerationStep.ReadChoice(action, "standing");
        if (standing is null || !Choices.Contains(standing))
            return ModerationStep.Invalid(
                ActionType,
                "choose muted, shadowbanned, blacklisted or clear"
            );

        if (standing == Clear)
            return await PersonStep.RunAsync(
                people,
                ctx,
                action,
                person =>
                    records.ClearStandingAsync(ctx.BroadcasterId, person, ctx.CancellationToken),
                "is no longer ignored by the bot"
            );

        return await PersonStep.RunAsync(
            people,
            ctx,
            action,
            person =>
                records.SetStandingAsync(
                    ctx.BroadcasterId,
                    person,
                    standing,
                    action.GetString("reason"),
                    ctx.CancellationToken
                ),
            $"is now {standing}"
        );
    }
}
