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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Folds <c>UnbanRequestCreatedEvent</c> into <see cref="UnbanAppeal"/> rows so an import and a rebuild
/// reach the table. It only inserts a missing row and never runs the spam check: a replay must not re-judge,
/// and a row the live handler already judged keeps its verdict.
/// </summary>
public sealed class UnbanAppealProjection(AppDbContext db) : IProjection
{
    private static readonly HashSet<string> Subscribed = new(StringComparer.Ordinal)
    {
        "UnbanRequestCreatedEvent",
    };

    public string Name => "unban-appeal";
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
        string? requestId = payload?["RequestId"]?.Value<string>();
        if (payload is null || string.IsNullOrWhiteSpace(requestId))
            return Result.Success();
        // The requester was erased, and their row with them.
        if (ErasedJournalEntry.IsErased(payload))
            return Result.Success();

        bool exists = await db
            .UnbanAppeals.IgnoreQueryFilters()
            .AnyAsync(
                a => a.BroadcasterId == broadcasterId && a.TwitchRequestId == requestId,
                cancellationToken
            );
        if (exists)
            return Result.Success();

        db.UnbanAppeals.Add(
            new UnbanAppeal
            {
                BroadcasterId = broadcasterId,
                TwitchRequestId = requestId,
                RequesterTwitchId = payload["UserId"]?.Value<string>() ?? string.Empty,
                RequesterLogin = payload["UserLogin"]?.Value<string>() ?? string.Empty,
                Text = payload["Text"]?.Value<string>() ?? string.Empty,
                CreatedAt = @event.OccurredAt,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        await (
            broadcasterId switch
            {
                { } id => db.UnbanAppeals.IgnoreQueryFilters().Where(a => a.BroadcasterId == id),
                _ => db.UnbanAppeals.IgnoreQueryFilters(),
            }
        ).ExecuteDeleteAsync(cancellationToken);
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
