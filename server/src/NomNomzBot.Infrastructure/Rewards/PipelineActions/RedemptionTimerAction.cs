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
using NomNomzBot.Domain.Rewards.Entities;

namespace NomNomzBot.Infrastructure.Rewards.PipelineActions;

/// <summary>
/// Pipeline action <c>redemption_timer</c>: pauses, resumes, completes or stops the countdown of a redemption,
/// like the buttons on the Rewards page. The timer is the one of the given redemption id, else the oldest one of
/// the named viewer, else the one of the redemption that started the run, else the only one the command fits.
///
/// Usage examples:
///   { "type": "redemption_timer", "command": "pause" }
///   { "type": "redemption_timer", "command": "stop", "viewer": "{args.1}" }
/// </summary>
public sealed class RedemptionTimerAction(
    IRedemptionTimerService timers,
    IPipelinePersonService people
) : ICommandAction
{
    private const string CommandField = "command";
    private const string Pause = "pause";
    private const string Resume = "resume";
    private const string Complete = "complete";

    // Not "cancel": the editor shows that choice as "Cancel and give the points back", and this gives none back.
    private const string Stop = "stop";

    private static readonly IReadOnlyList<string> Commands = [Pause, Resume, Complete, Stop];

    public string ActionType => "redemption_timer";

    public LocalizedText Category => new("pipeline.category.rewards");

    public LocalizedText Description => new("pipeline.redemption_timer.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                CommandField,
                PipelineActionFieldKind.Enum,
                Required: true,
                Description: new("pipeline.redemption_timer.command.help"),
                Options: Commands
            ),
            .. RedemptionStep.Fields(
                new("pipeline.redemption_timer.viewer.help"),
                new("pipeline.redemption_timer.redemption_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string command = RedemptionStep.ReadText(action, CommandField);
        if (!Commands.Contains(command))
            return ActionResult.Failure(
                $"Choose what to do with the timer: {string.Join(", ", Commands)}."
            );

        Result<RedemptionTimerDto> found = await FindAsync(ctx, action, command);
        if (found.IsFailure)
            return Failed(found);

        Result<RedemptionTimerDto> changed = await ApplyAsync(ctx, command, found.Value.Id);
        if (changed.IsFailure)
            return Failed(changed);

        RedemptionTimerDto timer = changed.Value;
        return new()
        {
            Succeeded = true,
            Output = $"{command}: {timer.RewardTitle} of {timer.RedeemedBy}",
            // Completing also finishes the redemption on Twitch, so the run must not finish it again.
            SettledRedemptionId = command switch
            {
                Complete => timer.RedemptionId,
                _ => null,
            },
        };
    }

    private Task<Result<RedemptionTimerDto>> ApplyAsync(
        PipelineExecutionContext ctx,
        string command,
        Guid timerId
    )
    {
        string channelId = ctx.BroadcasterId.ToString();
        return command switch
        {
            Pause => timers.PauseAsync(channelId, timerId, ctx.CancellationToken),
            Resume => timers.ResumeAsync(channelId, timerId, ctx.CancellationToken),
            Complete => timers.CompleteAsync(channelId, timerId, ctx.CancellationToken),
            _ => timers.CancelAsync(channelId, timerId, ctx.CancellationToken),
        };
    }

    private async Task<Result<RedemptionTimerDto>> FindAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string command
    )
    {
        Result<string> redemptionId = RedemptionStep.ReadRedemptionId(action);
        if (redemptionId.IsFailure)
            return Result.Failure<RedemptionTimerDto>(
                redemptionId.ErrorMessage!,
                redemptionId.ErrorCode
            );

        Result<IReadOnlyList<RedemptionTimerDto>> listed = await timers.ListAsync(
            ctx.BroadcasterId.ToString(),
            ctx.CancellationToken
        );
        if (listed.IsFailure)
            return Result.Failure<RedemptionTimerDto>(listed.ErrorMessage!, listed.ErrorCode);

        List<RedemptionTimerDto> fitting = [.. listed.Value.Where(timer => Fits(timer, command))];

        if (redemptionId.Value.Length > 0)
            return Found(
                fitting.Find(timer => timer.RedemptionId == redemptionId.Value),
                $"redemption {redemptionId.Value} has no timer to {command}"
            );

        string viewer = RedemptionStep.ReadText(action, RedemptionStep.ViewerField);
        if (viewer.Length > 0)
            return await OfViewerAsync(ctx, fitting, viewer, command);

        string? own = RedemptionContext.ResolveRedemptionId(ctx);
        RedemptionTimerDto? ofTheRun = fitting.Find(timer => timer.RedemptionId == own);
        if (ofTheRun is null && fitting.Count > 1)
            return Result.Failure<RedemptionTimerDto>(
                $"there are {fitting.Count} timers to {command}. Pick a viewer in the step, or type {{args.1}} there to use the name after the command",
                "VALIDATION_FAILED"
            );

        return Found(
            ofTheRun ?? fitting.FirstOrDefault(),
            $"there is no redemption timer to {command}"
        );
    }

    private async Task<Result<RedemptionTimerDto>> OfViewerAsync(
        PipelineExecutionContext ctx,
        List<RedemptionTimerDto> fitting,
        string viewer,
        string command
    )
    {
        Result<PipelinePerson> person = await people.FindAsync(ctx, viewer, ctx.CancellationToken);
        if (person.IsFailure)
            return Result.Failure<RedemptionTimerDto>(person.ErrorMessage!, person.ErrorCode);

        // A timer keeps only the display name of the viewer.
        string name = person.Value.DisplayName;
        return Found(
            fitting.Find(timer =>
                string.Equals(timer.RedeemedBy, name, StringComparison.OrdinalIgnoreCase)
            ),
            $"{name} has no redemption timer to {command}"
        );
    }

    /// <summary>Whether the command can act on this timer: a finished one never, and only a paused one resumes.</summary>
    private static bool Fits(RedemptionTimerDto timer, string command) =>
        timer.Status switch
        {
            RedemptionTimerStatus.Running => command != Resume,
            RedemptionTimerStatus.Paused => command != Pause,
            _ => false,
        };

    private static Result<RedemptionTimerDto> Found(RedemptionTimerDto? timer, string missing) =>
        timer switch
        {
            null => Result.Failure<RedemptionTimerDto>(missing, "NOT_FOUND"),
            _ => Result.Success(timer),
        };

    private ActionResult Failed(Result failure) =>
        ActionResult.Failure($"{ActionType}: {failure.ErrorMessage}", failure.ErrorCode);
}
