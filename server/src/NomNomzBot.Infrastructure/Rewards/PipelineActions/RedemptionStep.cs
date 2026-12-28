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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Infrastructure.Stream.PipelineActions;

namespace NomNomzBot.Infrastructure.Rewards.PipelineActions;

/// <summary>
/// The shared part of the steps that finish or refund a redemption: find it, settle it, report. The redemption is
/// the one with the given id, else the newest one of the named viewer that waits, else the one that started the run.
/// </summary>
internal static class RedemptionStep
{
    public const string ViewerField = "viewer";
    public const string RedemptionIdField = "redemption_id";
    private const string SettledIdVariable = "redemption.settled_id";

    public static IReadOnlyList<string> OutputVariables => [SettledIdVariable];

    /// <summary>The two optional fields that name a redemption.</summary>
    public static IReadOnlyList<PipelineActionFieldDescriptor> Fields(
        LocalizedText viewerHelp,
        LocalizedText redemptionIdHelp
    ) =>
        [
            new(
                ViewerField,
                PipelineActionFieldKind.TwitchUser,
                Templated: true,
                Description: viewerHelp
            ),
            new(
                RedemptionIdField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: redemptionIdHelp,
                Group: PipelineFieldGroups.More
            ),
        ];

    /// <summary>The trimmed text of a field; empty when the field is not filled in.</summary>
    public static string ReadText(ActionDefinition action, string field) =>
        (action.GetString(field) ?? string.Empty).Trim();

    /// <summary>The typed redemption id; empty when the field is not filled in.</summary>
    public static Result<string> ReadRedemptionId(ActionDefinition action)
    {
        string typed = ReadText(action, RedemptionIdField);
        // A variable nobody filled in stays in the text as written, for example {args.1}.
        return typed.Contains('{') switch
        {
            true => Result.Failure<string>(
                $"the redemption id was not filled in: {typed}. Check the value in the step",
                "VALIDATION_FAILED"
            ),
            false => Result.Success(typed),
        };
    }

    /// <summary>Sets the redemption to <paramref name="twitchStatus"/>; <paramref name="done"/> says so in the log.</summary>
    public static async Task<ActionResult> SettleAsync(
        RedemptionStepServices services,
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string twitchStatus,
        string done
    )
    {
        Result<RedemptionTarget> found = await FindAsync(services, ctx, action);
        if (found.IsFailure)
            return ActionResult.Failure($"{action.Type}: {found.ErrorMessage}", found.ErrorCode);

        RedemptionTarget target = found.Value;
        Result settled = await services.Rewards.SetRedemptionStatusAsync(
            ctx.BroadcasterId.ToString(),
            target.RedemptionId,
            twitchStatus,
            target.RewardId,
            ctx.CancellationToken
        );
        if (settled.IsFailure)
            return LiveOpsStep.Failed(settled, "channel points");

        ctx.Variables[SettledIdVariable] = target.RedemptionId;
        return new()
        {
            Succeeded = true,
            Output = $"redemption {target.RedemptionId} {done}",
            SettledRedemptionId = target.RedemptionId,
        };
    }

    private static async Task<Result<RedemptionTarget>> FindAsync(
        RedemptionStepServices services,
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<string> redemptionId = ReadRedemptionId(action);
        if (redemptionId.IsFailure)
            return Result.Failure<RedemptionTarget>(
                redemptionId.ErrorMessage,
                redemptionId.ErrorCode
            );
        if (redemptionId.Value.Length > 0)
            return Result.Success(FromId(ctx, redemptionId.Value));

        string viewer = ReadText(action, ViewerField);
        if (viewer.Length > 0)
            return await OfViewerAsync(services, ctx, viewer);

        return RedemptionContext.ResolveRedemptionId(ctx) switch
        {
            null => Result.Failure<RedemptionTarget>(
                "no viewer is named, and this is not a redemption-triggered pipeline. Pick a viewer in the step, or type {args.1} there to use the name after the command",
                "VALIDATION_FAILED"
            ),
            { } own => Result.Success(
                new RedemptionTarget(own, RedemptionContext.ResolveRewardId(ctx))
            ),
        };
    }

    // The reward of the run belongs to the redemption that started it, so another id never gets it.
    private static RedemptionTarget FromId(PipelineExecutionContext ctx, string typed)
    {
        bool startedTheRun = typed == RedemptionContext.ResolveRedemptionId(ctx);
        string? rewardId = startedTheRun switch
        {
            true => RedemptionContext.ResolveRewardId(ctx),
            false => null,
        };
        return new(typed, rewardId);
    }

    private static async Task<Result<RedemptionTarget>> OfViewerAsync(
        RedemptionStepServices services,
        PipelineExecutionContext ctx,
        string viewer
    )
    {
        Result<PipelinePerson> person = await services.People.FindAsync(
            ctx,
            viewer,
            ctx.CancellationToken
        );
        if (person.IsFailure)
            return Result.Failure<RedemptionTarget>(person.ErrorMessage!, person.ErrorCode);

        Result<WaitingRedemption> waiting = await services.Rewards.FindWaitingRedemptionAsync(
            ctx.BroadcasterId,
            person.Value.UserId,
            person.Value.Provider,
            ctx.CancellationToken
        );
        return waiting.IsSuccess switch
        {
            true => Result.Success(
                new RedemptionTarget(waiting.Value.RedemptionId, waiting.Value.RewardId)
            ),
            false => Result.Failure<RedemptionTarget>(
                $"{person.Value.DisplayName} has no redemption that waits",
                waiting.ErrorCode
            ),
        };
    }

    private sealed record RedemptionTarget(string RedemptionId, string? RewardId);
}

/// <summary>What a redemption step needs to find a redemption and settle it.</summary>
internal sealed record RedemptionStepServices(
    IRewardService Rewards,
    IPipelinePersonService People
);
