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
using NomNomzBot.Infrastructure.Community;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Starts a Twitch poll. A later <c>wait_for_event</c> on <c>channel.poll.end</c> gives the result.
/// Usage: { "type": "start_poll", "title": "Who next?", "choices": ["{args.1}", "{args.2}"] }
/// </summary>
public sealed class StartPollAction(ILiveOpsService liveOps) : ICommandAction
{
    // Limits: https://dev.twitch.tv/docs/api/reference/polls
    private const int MaxTitleLength = 60;
    private const int MaxChoices = 5;
    private const int MinDurationSeconds = 15;
    private const int MaxDurationSeconds = 1800;
    private const int DefaultDurationSeconds = 120;
    private const int MaxPointsPerVote = 1_000_000;

    public string ActionType => "start_poll";

    public IReadOnlyList<string> OutputVariables =>
        [PollVariables.Id, "poll.title", PollVariables.Status];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.start_poll.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "title",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_poll.title.help")
            ),
            new(
                "choices",
                PipelineActionFieldKind.TextList,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_poll.choices.help"),
                MaxItems: MaxChoices
            ),
            new(
                "duration_seconds",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_poll.duration_seconds.help")
            ),
            new(
                "points_per_vote",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_poll.points_per_vote.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string title = action.GetString("title")?.Trim() ?? string.Empty;
        IReadOnlyList<string> choices = LiveOpsStep.Options(action, "choices");
        string? problem = LiveOpsStep.TextProblem(title, MaxTitleLength, choices, MaxChoices);
        if (problem is not null)
            return ActionResult.Failure(problem);

        int duration = Math.Clamp(
            action.GetInt("duration_seconds", DefaultDurationSeconds),
            MinDurationSeconds,
            MaxDurationSeconds
        );
        int pointsPerVote = Math.Clamp(action.GetInt("points_per_vote"), 0, MaxPointsPerVote);
        CreatePollRequest request = new(
            title,
            [.. choices.Select(choice => new CreatePollChoiceRequest(choice))],
            duration,
            pointsPerVote > 0 ? true : null,
            pointsPerVote > 0 ? pointsPerVote : null
        );

        Result<TwitchPoll> poll = await liveOps.CreatePollAsync(
            ctx.BroadcasterId,
            request,
            ctx.CancellationToken
        );
        if (poll.IsFailure)
            return LiveOpsStep.Failed(poll, "polls");

        foreach ((string key, string value) in PollVariables.Started(poll.Value))
            ctx.Variables[key] = value;
        return ActionResult.Success($"poll started: {poll.Value.Title}");
    }
}
