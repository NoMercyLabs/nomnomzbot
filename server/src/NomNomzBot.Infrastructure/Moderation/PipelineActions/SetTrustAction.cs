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

/// <summary>Sets the trust level the People page shows for one named viewer. It gives no role on the platform.</summary>
public sealed class SetTrustAction(
    IPipelinePersonService people,
    IPipelineViewerRecordService records
) : ICommandAction
{
    private static readonly string[] Levels = ["viewer", "subscriber", "vip", "moderator"];

    public string ActionType => "set_trust";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_trust.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.set_trust.user_id.help")),
            new(
                "level",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Levels,
                Description: new("pipeline.set_trust.level.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? level = ModerationStep.ReadChoice(action, "level");
        if (level is null || !Levels.Contains(level))
            return ModerationStep.Invalid(
                ActionType,
                "choose viewer, subscriber, vip or moderator"
            );

        return await PersonStep.RunAsync(
            people,
            ctx,
            action,
            person =>
                records.SetTrustAsync(ctx.BroadcasterId, person, level, ctx.CancellationToken),
            $"now has the trust level {level}"
        );
    }
}
