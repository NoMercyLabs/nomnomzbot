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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Entities;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Cancels the viewer's channel point redemptions that still wait in the queue. Twitch gives the points
/// back, and the reward service updates the local queue.
/// </summary>
public sealed class RedemptionPurge(IApplicationDbContext db, IRewardService rewards)
    : IViewerContentPurge
{
    private const string Unfulfilled = "unfulfilled";
    private const string Canceled = "CANCELED";

    public string Place => "redemption-queue";

    public bool AppliesToTimeout => true;

    public async Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
    {
        // The refund is a Twitch call, so it can only cancel a redemption made on Twitch.
        if (viewer.Provider != AuthEnums.Platform.Twitch)
            return 0;

        List<Redemption> waiting = await db
            .Redemptions.Where(r =>
                r.BroadcasterId == viewer.BroadcasterId
                && r.Provider == viewer.Provider
                && r.UserId == viewer.UserId
                && r.Status == Unfulfilled
            )
            .AsNoTracking()
            .ToListAsync(ct);

        int canceled = 0;
        foreach (Redemption row in waiting)
        {
            bool done = (
                await rewards.SetRedemptionStatusAsync(
                    viewer.BroadcasterId.ToString(),
                    row.RedemptionId,
                    Canceled,
                    row.RewardId,
                    ct
                )
            ).IsSuccess;
            if (done)
                canceled++;
        }
        return canceled;
    }
}
