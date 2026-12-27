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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pipeline action <c>cancel_raid</c>: stops a raid of the streamer's Twitch channel that has not left yet.
/// </summary>
public sealed class CancelRaidAction(
    ITwitchRaidsApi raids,
    IApplicationDbContext db,
    IOutgoingRaidStreamGate raidGate
) : ICommandAction
{
    public string ActionType => "cancel_raid";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.cancel_raid.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Guid channelId = await ConfigOwner.ResolveAsync(
            db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        Result cancelled = await raids.CancelRaidAsync(channelId, ctx.CancellationToken);
        if (cancelled is { IsFailure: true, ErrorCode: TwitchErrorCodes.NotFound })
            return ActionResult.Failure(
                "The raid was not cancelled: no raid is waiting to leave.",
                cancelled.ErrorCode
            );
        if (cancelled.IsFailure)
            return TwitchStepFailure.From(cancelled, "The raid was not cancelled");

        // Twitch reports the cancel only to a channel with the moderation feed, so it is recorded here too. Every
        // run that waits for this raid ends on it.
        raidGate.RaidCancelled(channelId);

        // A later wait_until_raid_fires step must not wait for a raid that is gone.
        ctx.Variables.Remove("raid.fires_at_utc_ticks");
        return ActionResult.Success("raid cancelled");
    }
}
