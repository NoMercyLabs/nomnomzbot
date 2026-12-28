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
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>Turns media share on or off and keeps every other media share setting.</summary>
public sealed class SwitchMediaShareAction(IChannelRegistry channels, IMediaShareService media)
    : ICommandAction
{
    public string ActionType => "switch_media_share";

    public LocalizedText Category => new("pipeline.category.media");

    public LocalizedText Description => new("pipeline.switch_media_share.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ModerationStep.States,
                Description: new("pipeline.switch_media_share.state.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (ModerationStep.ReadState(action) is not bool on)
            return ModerationStep.Invalid(ActionType, "choose on or off");

        Guid channel = PipelineConfigChannel.Of(channels, ctx);
        Result<MediaShareConfigDto> current = await media.GetConfigAsync(
            channel,
            ctx.CancellationToken
        );
        if (current.IsFailure)
            return ModerationStep.Failed(ActionType, current);

        Result<MediaShareConfigDto> changed = await media.UpdateConfigAsync(
            channel,
            Switched(current.Value, on),
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"media share is {(on ? "on" : "off")}"),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }

    // A null EligibilityJson keeps the stored rules.
    private static UpdateMediaShareConfigRequest Switched(MediaShareConfigDto config, bool on) =>
        new(
            IsEnabled: on,
            config.RequireApproval,
            config.AllowTwitchClips,
            config.AllowYouTube,
            config.MaxDurationSeconds,
            config.EntryCost,
            config.MaxQueueLength,
            config.PerUserCooldownSeconds,
            EligibilityJson: null
        );
}
