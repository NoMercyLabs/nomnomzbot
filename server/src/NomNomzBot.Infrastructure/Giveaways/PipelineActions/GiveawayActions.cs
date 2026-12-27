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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Giveaways.PipelineActions;

/// <summary>
/// Pipeline action <c>open_giveaway</c> (giveaways.md §5): opens a prepared giveaway — a command or
/// timer can kick a campaign off. Params: <c>giveaway_id</c>. Fails closed when another giveaway is
/// already active (D2).
/// </summary>
public sealed class OpenGiveawayAction(IGiveawayService giveaways, IApplicationDbContext db)
    : ICommandAction
{
    public string ActionType => "open_giveaway";

    public LocalizedText Category => new("pipeline.category.giveaways");

    public LocalizedText Description => new("pipeline.open_giveaway.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "giveaway_id",
                PipelineActionFieldKind.Giveaway,
                Required: true,
                Description: new("pipeline.open_giveaway.giveaway_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!OwnedIdCodec.TryDecode(action.GetString("giveaway_id"), out Guid giveawayId))
            return ActionResult.Failure("open_giveaway requires a 'giveaway_id'.");

        Result<GiveawayDto> opened = await giveaways.OpenAsync(
            await ConfigOwner.ResolveAsync(db, ctx.BroadcasterId, ctx.CancellationToken),
            giveawayId,
            ctx.CancellationToken
        );
        return opened.IsSuccess switch
        {
            true => ActionResult.Success(opened.Value.Title),
            false => ActionResult.Failure(opened.ErrorMessage ?? "open_giveaway failed."),
        };
    }
}

/// <summary>
/// Pipeline action <c>draw_giveaway</c> (giveaways.md §5): draws the given giveaway, or the channel's
/// ACTIVE one when <c>giveaway_id</c> is omitted.
/// </summary>
public sealed class DrawGiveawayAction(IGiveawayService giveaways, IApplicationDbContext db)
    : ICommandAction
{
    public string ActionType => "draw_giveaway";

    public IReadOnlyList<string> OutputVariables => ["giveaway.winners"];

    public LocalizedText Category => new("pipeline.category.giveaways");

    public LocalizedText Description => new("pipeline.draw_giveaway.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "giveaway_id",
                PipelineActionFieldKind.Giveaway,
                Description: new("pipeline.draw_giveaway.giveaway_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        Guid? giveawayId = await GiveawayActionSupport.ResolveGiveawayAsync(
            db,
            ownerChannelId,
            action.GetString("giveaway_id"),
            ctx.CancellationToken
        );
        if (giveawayId is null)
            return ActionResult.Failure("No active giveaway to draw.");

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await giveaways.DrawAsync(
            ownerChannelId,
            giveawayId.Value,
            ctx.CancellationToken
        );
        if (drawn.IsFailure)
            return ActionResult.Failure(drawn.ErrorMessage ?? "draw_giveaway failed.");

        string winners = string.Join(", ", drawn.Value.Select(w => w.ViewerDisplayName));
        ctx.Variables["giveaway.winners"] = winners;
        return ActionResult.Success(winners);
    }
}

/// <summary>
/// Pipeline action <c>enter_giveaway</c> (giveaways.md §5): enters the TRIGGERING viewer — so a
/// channel-point redemption can be "redeem to enter". Fails closed when no giveaway is open or the
/// viewer is ineligible.
/// </summary>
public sealed class EnterGiveawayAction(
    IGiveawayService giveaways,
    IApplicationDbContext db,
    IUserService users
) : ICommandAction
{
    public string ActionType => "enter_giveaway";

    public LocalizedText Category => new("pipeline.category.giveaways");

    public LocalizedText Description => new("pipeline.enter_giveaway.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "giveaway_id",
                PipelineActionFieldKind.Giveaway,
                Description: new("pipeline.enter_giveaway.giveaway_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        // Some events start a run without a person, so there is nobody to enter.
        if (string.IsNullOrWhiteSpace(ctx.TriggeredByUserId))
            return ActionResult.Failure("enter_giveaway requires a valid triggering viewer.");

        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        Guid? giveawayId = await GiveawayActionSupport.ResolveGiveawayAsync(
            db,
            ownerChannelId,
            action.GetString("giveaway_id"),
            ctx.CancellationToken
        );
        if (giveawayId is null)
            return ActionResult.Failure("No active giveaway to enter.");

        Result<Guid> viewer = await users.ResolveTriggeringUserIdAsync(ctx, ActionType);
        if (viewer.IsFailure)
            return ActionResult.Failure(viewer.ErrorMessage ?? "enter_giveaway failed.");

        Result<GiveawayEntryDto> entered = await EnterViewerAsync(
            ctx,
            ownerChannelId,
            giveawayId.Value,
            viewer.Value
        );
        return entered.IsSuccess switch
        {
            true => ActionResult.Success(entered.Value.TicketCount.ToString()),
            false => ActionResult.Failure(entered.ErrorMessage ?? "enter_giveaway failed."),
        };
    }

    // A redemption carries our own user id, which names no platform account; a chat message carries one.
    private Task<Result<GiveawayEntryDto>> EnterViewerAsync(
        PipelineExecutionContext ctx,
        Guid ownerChannelId,
        Guid giveawayId,
        Guid viewerUserId
    ) =>
        Guid.TryParse(ctx.TriggeredByUserId, out _) switch
        {
            true => giveaways.EnterAsync(
                ownerChannelId,
                giveawayId,
                viewerUserId,
                ctx.CancellationToken
            ),
            false => giveaways.EnterAsync(
                ownerChannelId,
                giveawayId,
                viewerUserId,
                new EntrantAccount(ctx.PlatformOfTriggeringUser(), ctx.TriggeredByUserId),
                ctx.CancellationToken
            ),
        };
}

/// <summary>The giveaway a step works on: the one it names, else the channel's active one.</summary>
internal static class GiveawayActionSupport
{
    public static async Task<Guid?> ResolveGiveawayAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string? giveawayId,
        CancellationToken ct
    )
    {
        if (OwnedIdCodec.TryDecode(giveawayId, out Guid named))
            return named;

        Guid id = await db
            .Giveaways.AsNoTracking()
            .Where(g =>
                g.BroadcasterId == broadcasterId
                && (g.Status == GiveawayStatus.Open || g.Status == GiveawayStatus.Closed)
            )
            .Select(g => g.Id)
            .FirstOrDefaultAsync(ct);
        return id == Guid.Empty ? null : id;
    }
}
