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
/// Ends the poll this run started, else the poll that runs now, and gives its result to the next steps. A poll
/// of this run that already ended gives its result too.
/// Usage: { "type": "end_poll", "hide_result": false }
/// </summary>
public sealed class EndPollAction(ITwitchPollsApi polls) : ICommandAction
{
    private const string EndAndShow = "TERMINATED";
    private const string EndAndHide = "ARCHIVED";

    public string ActionType => "end_poll";

    public IReadOnlyList<string> OutputVariables =>
        [
            PollVariables.Id,
            "poll.title",
            PollVariables.Status,
            PollVariables.Winner,
            "poll.winner.votes",
            PollVariables.Outcome,
            "poll.results",
        ];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.end_poll.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "hide_result",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.end_poll.hide_result.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        ctx.Variables.TryGetValue(PollVariables.Id, out string? ownId);
        IReadOnlyList<string>? ids = string.IsNullOrEmpty(ownId) ? null : [ownId];
        Result<TwitchPage<TwitchPoll>> found = await polls.GetPollsAsync(
            ctx.BroadcasterId,
            ids,
            new(PageSize: 1),
            ctx.CancellationToken
        );
        if (found.IsFailure)
            return LiveOpsStep.Failed(found, "polls");

        TwitchPoll? poll = found.Value.Items.FirstOrDefault();
        bool isRunning = string.Equals(
            poll?.Status,
            PollVariables.ActiveStatus,
            StringComparison.OrdinalIgnoreCase
        );
        if (poll is null || (!isRunning && ids is null))
            return ActionResult.Failure("No poll is running, so there is nothing to end.");

        if (isRunning)
        {
            Result<TwitchPoll> ended = await polls.EndPollAsync(
                ctx.BroadcasterId,
                poll.Id,
                action.GetBool("hide_result") ? EndAndHide : EndAndShow,
                ctx.CancellationToken
            );
            if (ended.IsFailure)
                return LiveOpsStep.Failed(ended, "polls");
            poll = ended.Value;
        }

        foreach ((string key, string value) in PollVariables.EndedForRun(poll))
            ctx.Variables[key] = value;
        return ActionResult.Success($"poll ended: {poll.Title}");
    }
}
