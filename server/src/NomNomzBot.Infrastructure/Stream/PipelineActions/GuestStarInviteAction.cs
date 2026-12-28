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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Invites a named person to the Guest Star session that runs, or takes their invite back.
/// Usage: { "type": "guest_star_invite", "command": "invite", "user_id": "{args.1}" }
/// </summary>
public sealed class GuestStarInviteAction(
    ITwitchGuestStarApi guestStar,
    IPipelinePersonService people
) : ICommandAction
{
    private const string Invite = "invite";
    private const string TakeBack = "take_back";
    private const string Failed = "The invite did not change";

    public string ActionType => "guest_star_invite";

    public IReadOnlyList<string> OutputVariables =>
        [GuestStarStep.GuestIdVariable, GuestStarStep.GuestNameVariable];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.guest_star_invite.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "command",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Invite, TakeBack],
                Description: new("pipeline.guest_star_invite.command.help")
            ),
            GuestStarStep.GuestField(new("pipeline.guest_star_invite.user_id.help")),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? command = ModerationStep.ReadChoice(action, "command");
        if (command is not (Invite or TakeBack))
            return ModerationStep.Invalid(ActionType, "choose to invite or take the invite back");

        Result<GuestStarTarget> target = await GuestStarStep.FindTargetAsync(
            guestStar,
            people,
            ctx,
            action.GetString("user_id")
        );
        if (target.IsFailure)
            return TwitchStepFailure.From(target, Failed);

        PipelinePerson guest = target.Value.Guest;
        Result changed = await ChangeAsync(ctx, command, target.Value.Session.Id, guest.UserId);
        if (changed.IsFailure)
            return TwitchStepFailure.From(changed, Failed);

        GuestStarStep.RememberGuest(ctx, guest);
        return ActionResult.Success($"{command}: {guest.DisplayName}");
    }

    private Task<Result> ChangeAsync(
        PipelineExecutionContext ctx,
        string command,
        string sessionId,
        string guestId
    ) =>
        command switch
        {
            Invite => guestStar.SendInviteAsync(
                ctx.BroadcasterId,
                sessionId,
                guestId,
                ctx.CancellationToken
            ),
            _ => guestStar.DeleteInviteAsync(
                ctx.BroadcasterId,
                sessionId,
                guestId,
                ctx.CancellationToken
            ),
        };
}
