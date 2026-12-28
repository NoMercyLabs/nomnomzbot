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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.ViewerData.PipelineActions;

namespace NomNomzBot.Infrastructure.Giveaways.PipelineActions;

/// <summary>
/// Pipeline action <c>redraw_giveaway</c>: replaces one winner who did not show up with a new one, once per
/// trigger. Without a winner in the step it replaces the winner who was drawn last.
/// </summary>
public sealed class RedrawGiveawayAction(
    IGiveawayService giveaways,
    IApplicationDbContext db,
    IUserService users,
    IMentionTargetResolver mentionTargets,
    TimeProvider clock
) : ICommandAction
{
    private const string ClaimScope = "redraw-giveaway";
    private const string TargetField = "target";
    private static readonly TimeSpan ClaimKept = TimeSpan.FromDays(1);

    public string ActionType => "redraw_giveaway";

    public IReadOnlyList<string> OutputVariables => ["giveaway.winner"];

    public LocalizedText Category => new("pipeline.category.giveaways");

    public LocalizedText Description => new("pipeline.redraw_giveaway.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "giveaway_id",
                PipelineActionFieldKind.Giveaway,
                Description: new("pipeline.redraw_giveaway.giveaway_id.help")
            ),
            new(
                TargetField,
                PipelineActionFieldKind.TwitchUser,
                Description: new("pipeline.redraw_giveaway.target.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid channel = await ConfigOwner.ResolveAsync(db, ctx.BroadcasterId, ctx.CancellationToken);
        Result<GiveawayWinner> replaced = await FindWinnerAsync(channel, ctx, action);
        if (replaced.IsFailure)
            return ActionResult.Failure(replaced.ErrorMessage!, replaced.ErrorCode);

        // The same trigger again would replace the new winner too.
        IdempotencyKey claim = IdempotencyClaims.Of(
            ClaimScope,
            $"{ctx.TriggerId}:{ctx.CurrentStepId}",
            channel,
            clock.GetUtcNow().UtcDateTime,
            ClaimKept
        );
        if (!await db.TryClaimAsync(claim, ctx.CancellationToken))
            return ActionResult.Failure(
                "This trigger already drew a new winner.",
                "ALREADY_RECORDED"
            );

        Result<GiveawayWinnerDto> drawn = await giveaways.RedrawAsync(
            channel,
            replaced.Value.GiveawayId,
            replaced.Value.Id,
            ctx.CancellationToken
        );
        if (drawn.IsFailure)
        {
            await db.ReleaseClaimAsync(claim, ctx.CancellationToken);
            return ActionResult.Failure(
                drawn.ErrorMessage ?? "No new winner could be drawn.",
                drawn.ErrorCode
            );
        }

        ctx.Variables["giveaway.winner"] = drawn.Value.ViewerDisplayName;
        return ActionResult.Success(drawn.Value.ViewerDisplayName);
    }

    private async Task<Result<GiveawayWinner>> FindWinnerAsync(
        Guid channel,
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        IQueryable<GiveawayWinner> winners = db
            .GiveawayWinners.AsNoTracking()
            .Where(w => w.BroadcasterId == channel && w.Status != GiveawayWinnerStatus.Redrawn);
        if (OwnedIdCodec.TryDecode(action.GetString("giveaway_id"), out Guid giveawayId))
            winners = winners.Where(w => w.GiveawayId == giveawayId);

        if (action.GetText(TargetField).Length > 0)
        {
            Result<Guid> viewer = await ViewerDataActionSupport.ResolveSubjectAsync(
                users,
                db,
                mentionTargets,
                ctx,
                action,
                ActionType
            );
            if (viewer.IsFailure)
                return viewer.ToTyped<GiveawayWinner>();
            winners = winners.Where(w => w.ViewerUserId == viewer.Value);
        }

        GiveawayWinner? last = await winners
            .OrderByDescending(w => w.DrawnAt)
            .ThenByDescending(w => w.Id)
            .FirstOrDefaultAsync(ctx.CancellationToken);
        return last switch
        {
            null => Result.Failure<GiveawayWinner>(
                "There is no winner to replace. Draw a winner first.",
                "NOT_FOUND"
            ),
            _ => Result.Success(last),
        };
    }
}
