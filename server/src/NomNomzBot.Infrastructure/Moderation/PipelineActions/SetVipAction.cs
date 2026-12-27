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

/// <summary>Makes one named viewer a VIP, or takes the role away. Twitch only.</summary>
public sealed class SetVipAction(IPipelinePersonService people) : ICommandAction
{
    public string ActionType => "set_vip";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_vip.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.set_vip.user_id.help")),
            PersonStep.OnOffField(new("pipeline.set_vip.state.help")),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        PersonStep.RunRoleAsync(
            people,
            ctx,
            action,
            (person, on) =>
                people.SetVipAsync(ctx.BroadcasterId, person, on, ctx.CancellationToken),
            "VIP"
        );
}
