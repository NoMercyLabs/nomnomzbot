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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pipeline action <c>snooze_ad</c>: moves the next scheduled ad of the streamer's Twitch channel back by five
/// minutes. Twitch allows only a few snoozes; <c>ad.snoozes_left</c> tells how many remain.
/// </summary>
public sealed class SnoozeAdAction(ITwitchAdsApi ads, IApplicationDbContext db) : ICommandAction
{
    public string ActionType => "snooze_ad";

    public IReadOnlyList<string> OutputVariables => ["ad.snoozes_left"];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.snooze_ad.description");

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
        Result<TwitchAdSnooze> snoozed = await ads.SnoozeNextAdAsync(
            channelId,
            ctx.CancellationToken
        );
        if (snoozed.IsFailure)
            return TwitchStepFailure.From(snoozed, "The next ad was not moved");

        ctx.Variables["ad.snoozes_left"] = snoozed.Value.SnoozeCount.ToString(
            CultureInfo.InvariantCulture
        );
        return ActionResult.Success($"next ad moved, {snoozed.Value.SnoozeCount} snoozes left");
    }
}
