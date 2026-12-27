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
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Rewards.PipelineActions;

/// <summary>
/// Pipeline action <c>reward_update</c>: switches one channel point reward on or off, pauses or resumes it, or
/// changes its price, through the same service as the dashboard and the script call. Parameters: <c>reward</c>,
/// <c>state</c> (<c>on</c>, <c>off</c>, <c>paused</c> or <c>resumed</c>) and <c>cost</c> (from 1); at least one of
/// the last two. A reward that is right already is not written. Writes <c>{reward_update.title}</c> and
/// <c>{reward_update.cost}</c>.
///
/// Usage example:
///   { "type": "reward_update", "reward": "&lt;reward id&gt;", "state": "paused" }
/// </summary>
public sealed class RewardUpdateAction(IChannelRegistry channels, IRewardService rewards)
    : ICommandAction
{
    private const string TitleVariable = "reward_update.title";
    private const string CostVariable = "reward_update.cost";
    private const string On = "on";
    private const string Off = "off";
    private const string Paused = "paused";
    private const string Resumed = "resumed";

    private static readonly string[] States = [On, Off, Paused, Resumed];

    public string ActionType => "reward_update";

    public LocalizedText Category => new("pipeline.category.rewards");

    public LocalizedText Description => new("pipeline.reward_update.description");

    public IReadOnlyList<string> OutputVariables => [TitleVariable, CostVariable];

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "reward",
                PipelineActionFieldKind.Reward,
                Required: true,
                Description: new("pipeline.reward_update.reward.help")
            ),
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Options: States,
                Description: new("pipeline.reward_update.state.help")
            ),
            new(
                "cost",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.reward_update.cost.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!OwnedIdCodec.TryDecode(action.GetString("reward"), out Guid rewardId))
            return ActionResult.Failure("This step has no reward yet. Choose one in the step.");

        Result<UpdateRewardRequest> asked = ReadRequest(action);
        if (asked.IsFailure)
            return ActionResult.Failure(asked.ErrorMessage!, asked.ErrorCode);

        string channel = PipelineConfigChannel.Of(channels, ctx).ToString();
        Result<RewardDetail> found = await rewards.GetAsync(
            channel,
            rewardId.ToString(),
            ctx.CancellationToken
        );
        if (found.IsFailure)
            return Failed(found);

        RewardDetail reward = found.Value;
        UpdateRewardRequest change = OnlyWhatDiffers(asked.Value, reward);
        if (change != new UpdateRewardRequest())
        {
            Result<RewardDetail> updated = await rewards.UpdateAsync(
                channel,
                reward.Id,
                change,
                ctx.CancellationToken
            );
            if (updated.IsFailure)
                return Failed(updated);
            reward = updated.Value;
        }

        ctx.Variables[TitleVariable] = reward.Title;
        ctx.Variables[CostVariable] = reward.Cost.ToString();
        return ActionResult.Success($"reward '{reward.Title}' is up to date");
    }

    private static Result<UpdateRewardRequest> ReadRequest(ActionDefinition action)
    {
        string state = (action.GetString("state") ?? string.Empty).Trim().ToLowerInvariant();
        string costText = (action.GetString("cost") ?? string.Empty).Trim();
        if (state.Length == 0 && costText.Length == 0)
            return Invalid("This step changes nothing yet. Choose a state or fill in a price.");
        if (state.Length > 0 && !States.Contains(state))
            return Invalid(
                $"A reward can be on, off, paused or resumed, but this step says '{state}'."
            );

        int cost = 0;
        if (costText.Length > 0 && (!int.TryParse(costText, out cost) || cost < 1))
            return Invalid(
                $"The price of a reward is a whole number from 1, but this step gives '{costText}'."
            );

        return Result.Success(
            new UpdateRewardRequest
            {
                IsEnabled = state switch
                {
                    On => true,
                    Off => false,
                    _ => null,
                },
                IsPaused = state switch
                {
                    Paused => true,
                    Resumed => false,
                    _ => null,
                },
                Cost = cost > 0 ? cost : null,
            }
        );
    }

    private static UpdateRewardRequest OnlyWhatDiffers(
        UpdateRewardRequest asked,
        RewardDetail reward
    ) =>
        new()
        {
            IsEnabled = asked.IsEnabled == reward.IsEnabled ? null : asked.IsEnabled,
            IsPaused = asked.IsPaused == reward.IsPaused ? null : asked.IsPaused,
            Cost = asked.Cost == reward.Cost ? null : asked.Cost,
        };

    private static Result<UpdateRewardRequest> Invalid(string message) =>
        Result.Failure<UpdateRewardRequest>(message, "VALIDATION_FAILED");

    private static ActionResult Failed(Result result) =>
        result.ErrorCode switch
        {
            "NOT_FOUND" => ActionResult.Failure(
                "The reward of this step no longer exists. Choose another one in the step.",
                result.ErrorCode
            ),
            // The failed call already asked for the permission on the dashboard, as start_raid does.
            TwitchErrorCodes.MissingScope => ActionResult.Failure(
                "The bot may not change channel point rewards yet. Allow it on the dashboard, under the connection status.",
                result.ErrorCode
            ),
            _ => ActionResult.Failure(
                result.ErrorMessage ?? "The reward could not be changed.",
                result.ErrorCode
            ),
        };
}
