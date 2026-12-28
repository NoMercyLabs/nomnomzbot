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
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Discord.PipelineActions;

/// <summary>
/// Posts the button with which Discord members give themselves one of the roles from the channel's Discord page.
/// </summary>
public sealed class DiscordRoleButtonAction(
    IChannelRegistry channels,
    IDiscordNotificationRoleService roles
) : ICommandAction
{
    public string ActionType => "discord_role_button";

    public LocalizedText Category => new("pipeline.category.discord");

    public LocalizedText Description => new("pipeline.discord_role_button.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "server",
                PipelineActionFieldKind.DiscordServer,
                Required: true,
                Description: new("pipeline.discord_role_button.server.help")
            ),
            new(
                "role",
                PipelineActionFieldKind.DiscordRole,
                Required: true,
                Description: new("pipeline.discord_role_button.role.help")
            ),
            new(
                "channel",
                PipelineActionFieldKind.DiscordChannel,
                Required: true,
                Description: new("pipeline.discord_role_button.channel.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid channel = PipelineConfigChannel.Of(channels, ctx);
        Result<Guid> role = await roles.FindRoleIdAsync(
            channel,
            action.GetText("server"),
            action.GetText("role"),
            ctx.CancellationToken
        );
        if (role.IsFailure)
            return Failed(role);

        Result<DiscordNotificationRoleDto> posted = await roles.PostOptInButtonAsync(
            channel,
            role.Value,
            action.GetText("channel"),
            ctx.CancellationToken
        );
        return posted.IsSuccess switch
        {
            true => ActionResult.Success("the Discord role button is posted"),
            false => Failed(posted),
        };
    }

    private ActionResult Failed(Result refused) =>
        ActionResult.Failure($"{ActionType}: {refused.ErrorMessage}", refused.ErrorCode);
}
