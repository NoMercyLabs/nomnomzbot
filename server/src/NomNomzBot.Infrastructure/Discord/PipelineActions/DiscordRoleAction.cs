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
/// Gives a member of a linked Discord server one of the roles from the channel's Discord page, or takes it away.
/// Only those roles: a step can never hand out a role the streamer did not put there, such as a moderator role.
/// </summary>
public sealed class DiscordRoleAction(
    IChannelRegistry channels,
    IDiscordNotificationRoleService roles
) : ICommandAction
{
    private const string Give = "give";
    private const string Take = "take";
    private const string Source = "command";

    public string ActionType => "discord_role";

    public LocalizedText Category => new("pipeline.category.discord");

    public LocalizedText Description => new("pipeline.discord_role.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "change",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Give, Take],
                Description: new("pipeline.discord_role.change.help")
            ),
            new(
                "server",
                PipelineActionFieldKind.DiscordServer,
                Required: true,
                Description: new("pipeline.discord_role.server.help")
            ),
            new(
                "role",
                PipelineActionFieldKind.DiscordRole,
                Required: true,
                Description: new("pipeline.discord_role.role.help")
            ),
            new(
                "member",
                PipelineActionFieldKind.DiscordUser,
                Required: true,
                Templated: true,
                Description: new("pipeline.discord_role.member.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string change = action.GetText("change");
        if (change is not (Give or Take))
            return ActionResult.Failure(
                "discord_role: choose give or take in the step.",
                "VALIDATION_FAILED"
            );

        string member = action.GetText("member");
        if (member.Length == 0)
            return ActionResult.Failure(
                "discord_role: the step has no Discord member. Choose one in the step.",
                "VALIDATION_FAILED"
            );

        Guid channel = PipelineConfigChannel.Of(channels, ctx);
        Result<Guid> role = await roles.FindRoleIdAsync(
            channel,
            action.GetText("server"),
            action.GetText("role"),
            ctx.CancellationToken
        );
        if (role.IsFailure)
            return ActionResult.Failure($"discord_role: {role.ErrorMessage}", role.ErrorCode);

        return change switch
        {
            Give => await GiveAsync(channel, role.Value, member, ctx.CancellationToken),
            _ => await TakeAsync(channel, role.Value, member, ctx.CancellationToken),
        };
    }

    private async Task<ActionResult> GiveAsync(
        Guid channel,
        Guid roleId,
        string member,
        CancellationToken ct
    )
    {
        Result given = await roles.OptInMemberAsync(channel, roleId, member, Source, ct);
        return given.IsSuccess switch
        {
            true => ActionResult.Success("the Discord role is given"),
            false => ActionResult.Failure($"discord_role: {given.ErrorMessage}", given.ErrorCode),
        };
    }

    private async Task<ActionResult> TakeAsync(
        Guid channel,
        Guid roleId,
        string member,
        CancellationToken ct
    )
    {
        Result taken = await roles.OptOutMemberAsync(channel, roleId, member, Source, ct);
        return taken switch
        {
            { IsSuccess: true } => ActionResult.Success("the Discord role is taken away"),
            { ErrorCode: "NOT_FOUND" } => ActionResult.Failure(
                "discord_role: this member did not get the role through the bot, so the bot cannot take it away. "
                    + "Take it away in Discord.",
                taken.ErrorCode
            ),
            _ => ActionResult.Failure($"discord_role: {taken.ErrorMessage}", taken.ErrorCode),
        };
    }
}
