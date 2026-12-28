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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Dashboard.PipelineActions;

/// <summary>
/// Pipeline action <c>replay_activity</c>: shows the channel's newest activity again (its chat reply, speech and
/// overlay alerts), like the replay button on the dashboard. One chat message or redemption replays only once.
/// Usage example: { "type": "replay_activity" }
/// </summary>
public sealed class ReplayActivityAction(
    IApplicationDbContext db,
    IServiceProvider services,
    TimeProvider clock
) : ICommandAction
{
    private const string ClaimScope = "replay-activity";
    private const int NewestRowsRead = 50;
    private static readonly TimeSpan ClaimKept = TimeSpan.FromDays(1);

    public string ActionType => "replay_activity";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.replay_activity.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? newest = await NewestActivityAsync(ctx);
        if (newest is null)
            return ActionResult.Failure("There is no activity to replay yet.", "NOT_FOUND");

        IdempotencyKey claim = IdempotencyClaims.Of(
            ClaimScope,
            $"{ctx.TriggerId}:{ctx.CurrentStepId}",
            ctx.BroadcasterId,
            clock.GetUtcNow().UtcDateTime,
            ClaimKept
        );
        if (!await db.TryClaimAsync(claim, ctx.CancellationToken))
            return ActionResult.Failure("This was replayed already.", "ALREADY_RECORDED");

        // Found when the step runs: the replay reaches the pipeline engine, which is made from every step.
        IActivityReplayService replays = services.GetRequiredService<IActivityReplayService>();
        Result<ActivityReplayResult> replayed = await replays.ReplayAsync(
            ctx.BroadcasterId,
            newest,
            ctx.CancellationToken
        );
        if (replayed.IsSuccess)
            return ActionResult.Success("The last activity is shown again");

        await db.ReleaseClaimAsync(claim, ctx.CancellationToken);
        return ActionResult.Failure(
            replayed.ErrorMessage ?? "The activity could not be replayed.",
            replayed.ErrorCode
        );
    }

    // Chat lines are no activity, and only a row with a journal event id can be replayed.
    private async Task<string?> NewestActivityAsync(PipelineExecutionContext ctx)
    {
        List<string> ids = await db
            .ChannelEvents.Where(row =>
                row.ChannelId == ctx.BroadcasterId && row.Type != "channel.chat.message"
            )
            .OrderByDescending(row => row.CreatedAt)
            .Take(NewestRowsRead)
            .Select(row => row.Id)
            .ToListAsync(ctx.CancellationToken);
        return ids.FirstOrDefault(id => Guid.TryParse(id, out _));
    }
}
