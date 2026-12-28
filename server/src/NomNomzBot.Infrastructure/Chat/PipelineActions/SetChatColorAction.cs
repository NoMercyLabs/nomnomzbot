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
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Chat.PipelineActions;

/// <summary>
/// Changes the color of the streamer's own name in Twitch chat, through Twitch's official API. Takes a named color
/// of Twitch or a hex value; Twitch allows a hex value only for Turbo and Prime members.
/// </summary>
public sealed class SetChatColorAction(IChannelRegistry channels, IChatIdentityService identity)
    : ICommandAction
{
    public string ActionType => "set_chat_color";

    public LocalizedText Category => new("pipeline.category.chat");

    public LocalizedText Description => new("pipeline.set_chat_color.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "color",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.set_chat_color.color.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string color = action.GetText("color");
        Result<ChatIdentityDto> changed = await identity.SetColorAsync(
            PipelineConfigChannel.Of(channels, ctx),
            color,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"your chat color is now {color}"),
            false => ModerationStepFailure.From(ActionType, changed),
        };
    }
}
