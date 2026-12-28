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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Giveaways.PipelineActions;

/// <summary>
/// Pipeline action <c>close_giveaway</c>: stops the entries of the named giveaway, or of the active one. The
/// winners can still be drawn.
/// </summary>
public sealed class CloseGiveawayAction(IGiveawayService giveaways, IApplicationDbContext db)
    : ICommandAction
{
    public string ActionType => "close_giveaway";

    public IReadOnlyList<string> OutputVariables => ["giveaway.title"];

    public LocalizedText Category => new("pipeline.category.giveaways");

    public LocalizedText Description => new("pipeline.close_giveaway.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "giveaway_id",
                PipelineActionFieldKind.Giveaway,
                Description: new("pipeline.close_giveaway.giveaway_id.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid channel = await ConfigOwner.ResolveAsync(db, ctx.BroadcasterId, ctx.CancellationToken);
        Guid? giveawayId = await GiveawayActionSupport.ResolveGiveawayAsync(
            db,
            channel,
            action.GetString("giveaway_id"),
            ctx.CancellationToken
        );
        if (giveawayId is null)
            return ActionResult.Failure("There is no active giveaway to close.", "NOT_FOUND");

        Result<GiveawayDto> closed = await giveaways.CloseAsync(
            channel,
            giveawayId.Value,
            ctx.CancellationToken
        );
        if (closed.IsFailure)
            return ActionResult.Failure(
                closed.ErrorMessage ?? "The giveaway could not be closed.",
                closed.ErrorCode
            );

        ctx.Variables["giveaway.title"] = closed.Value.Title;
        return ActionResult.Success(closed.Value.Title);
    }
}
