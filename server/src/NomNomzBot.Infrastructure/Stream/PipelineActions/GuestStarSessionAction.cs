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
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Starts a Guest Star session, or ends the one that runs. A start while a session runs keeps that session.
/// Usage: { "type": "guest_star_session", "command": "start" }
/// </summary>
public sealed class GuestStarSessionAction(ITwitchGuestStarApi guestStar) : ICommandAction
{
    private const string Start = "start";
    private const string Stop = "stop";

    public string ActionType => "guest_star_session";

    public IReadOnlyList<string> OutputVariables => [GuestStarStep.SessionIdVariable];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.guest_star_session.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "command",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Start, Stop],
                Description: new("pipeline.guest_star_session.command.help")
            ),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        ModerationStep.ReadChoice(action, "command") switch
        {
            Start => StartAsync(ctx),
            Stop => StopAsync(ctx),
            _ => Task.FromResult(
                ModerationStep.Invalid(ActionType, "choose start or stop for the session")
            ),
        };

    private async Task<ActionResult> StartAsync(PipelineExecutionContext ctx)
    {
        const string what = "The Guest Star session did not start";
        Result<TwitchGuestStarSession> session = await GuestStarStep.FindSessionAsync(
            guestStar,
            ctx
        );
        bool isRunning = session.IsSuccess;
        if (session.ErrorCode == TwitchErrorCodes.NotFound)
            session = await guestStar.CreateSessionAsync(ctx.BroadcasterId, ctx.CancellationToken);
        if (session.IsFailure)
            return TwitchStepFailure.From(session, what);

        ctx.Variables[GuestStarStep.SessionIdVariable] = session.Value.Id;
        return ActionResult.Success(
            isRunning switch
            {
                true => "Guest Star session was already running",
                false => "Guest Star session started",
            }
        );
    }

    private async Task<ActionResult> StopAsync(PipelineExecutionContext ctx)
    {
        const string what = "The Guest Star session did not end";
        Result<TwitchGuestStarSession> session = await GuestStarStep.FindSessionAsync(
            guestStar,
            ctx
        );
        if (session.ErrorCode == TwitchErrorCodes.NotFound)
            return ActionResult.Failure(
                "No Guest Star session is running, so there is nothing to end.",
                session.ErrorCode
            );
        if (session.IsFailure)
            return TwitchStepFailure.From(session, what);

        Result<TwitchGuestStarSession> ended = await guestStar.EndSessionAsync(
            ctx.BroadcasterId,
            session.Value.Id,
            ctx.CancellationToken
        );
        if (ended.IsFailure)
            return TwitchStepFailure.From(ended, what);

        ctx.Variables[GuestStarStep.SessionIdVariable] = session.Value.Id;
        return ActionResult.Success("Guest Star session ended");
    }
}
