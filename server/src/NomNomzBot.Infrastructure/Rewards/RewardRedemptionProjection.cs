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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Rewards;

/// <summary>
/// Folds the journal into the channel-points redemption queue (<see cref="Redemption"/>, rewards.md): a
/// <c>RewardRedeemedEvent</c> upserts the redemption as <c>unfulfilled</c>; a <c>RewardRedemptionUpdatedEvent</c>
/// moves it to the new status (<c>fulfilled</c> / <c>canceled</c>). Both events carry the real Twitch redemption
/// id, so the queue entry and its later status change land on the SAME row. This is the read model behind the
/// Rewards page's queue + fulfil/refund actions. A reset hard-clears the channel's rows (pure read model).
/// </summary>
public sealed class RewardRedemptionProjection(IApplicationDbContext db) : IProjection
{
    private static readonly HashSet<string> Subscribed = new(StringComparer.Ordinal)
    {
        "RewardRedeemedEvent",
        "RewardRedemptionUpdatedEvent",
    };

    public string Name => "reward-redemption";
    public bool IsGlobal => false;
    public IReadOnlySet<string> SubscribedEventTypes => Subscribed;

    public async Task<Result> ApplyAsync(
        EventRecord @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId is not { } broadcasterId)
            return Result.Success();

        JObject? payload = TryParse(@event.PayloadJson);
        string? redemptionId = payload?["RedemptionId"]?.Value<string>();
        if (string.IsNullOrEmpty(redemptionId))
            return Result.Success();

        // The viewer was erased, and their row with them.
        if (ErasedJournalEntry.IsErased(payload))
            return Result.Success();

        Redemption? row = await db.Redemptions.FirstOrDefaultAsync(
            r => r.BroadcasterId == broadcasterId && r.RedemptionId == redemptionId,
            cancellationToken
        );
        if (row is null)
        {
            // The status update can arrive before the add was journaled (or after a partial import) — create the
            // row either way so a fulfilled/canceled redemption is never lost just because its add is missing.
            row = new()
            {
                BroadcasterId = broadcasterId,
                RedemptionId = redemptionId,
                // An old journal event can miss any identity field; the columns are NOT NULL.
                RewardId = string.Empty,
                RewardTitle = string.Empty,
                UserId = string.Empty,
                UserDisplayName = string.Empty,
                Status = "unfulfilled",
                RedeemedAt = @event.OccurredAt,
            };
            await db.Redemptions.AddAsync(row, cancellationToken);
        }

        // The identity fields ride BOTH events — keep them current.
        row.RewardId = payload!["RewardId"]?.Value<string>() ?? row.RewardId;
        row.RewardTitle = payload["RewardTitle"]?.Value<string>() ?? row.RewardTitle;
        row.UserId = payload["UserId"]?.Value<string>() ?? row.UserId;
        // Only the status update names its platform; the add comes from Twitch alone.
        row.Provider = payload["Provider"]?.Value<string>() ?? row.Provider;
        row.UserDisplayName = payload["UserDisplayName"]?.Value<string>() ?? row.UserDisplayName;
        row.UpdatedAt = @event.OccurredAt;

        switch (@event.EventType)
        {
            case "RewardRedeemedEvent":
                // The queued redemption. Cost + UserInput ride only the add; the redeem time is authoritative here.
                row.Cost = payload["Cost"]?.Value<int?>() ?? row.Cost;
                row.UserInput = payload["UserInput"]?.Value<string>() ?? row.UserInput;
                row.RedeemedAt = @event.OccurredAt;
                break;
            case "RewardRedemptionUpdatedEvent":
                // The status transition — the whole point of the queue (fulfilled/canceled leaves the pending view).
                row.Status = payload["Status"]?.Value<string>() ?? row.Status;
                break;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<Redemption> rows = await (
            broadcasterId switch
            {
                { } id => db.Redemptions.Where(r => r.BroadcasterId == id),
                _ => db.Redemptions,
            }
        ).ToListAsync(cancellationToken);

        // Pure read model — a rebuild hard-clears the channel's rows; the replay re-folds them from the journal.
        db.Redemptions.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static JObject? TryParse(string json)
    {
        try
        {
            return JObject.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
