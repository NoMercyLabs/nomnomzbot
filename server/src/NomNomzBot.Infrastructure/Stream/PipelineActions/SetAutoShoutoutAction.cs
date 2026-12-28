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
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Turns the automatic shoutouts of the main channel on or off: the shoutout a known streamer gets on their first
/// chat of a stream.
/// </summary>
public sealed class SetAutoShoutoutAction(
    IChannelRegistry channels,
    IAutoShoutoutSwitchService autoShoutout
) : ICommandAction
{
    public string ActionType => "set_auto_shoutout";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.set_auto_shoutout.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ModerationStep.States,
                Description: new("pipeline.set_auto_shoutout.state.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (ModerationStep.ReadState(action) is not bool on)
            return ModerationStep.Invalid(ActionType, "choose on or off");

        Result changed = await autoShoutout.SetAsync(
            PipelineConfigChannel.Of(channels, ctx),
            on,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"automatic shoutouts are {(on ? "on" : "off")}"),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }
}
