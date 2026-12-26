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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Adds the ban legs a network block owes in tenants the apply fan-out never saw (see
/// <see cref="INetworkBlockEnforcementService"/>). A block is enforced while it is not lifted AND no lift has
/// been attempted: once an operator asked to lift it, new bans would work against that decision, even while a
/// partial lift keeps the Gate-2 deny in force.
/// </summary>
public sealed class NetworkBlockEnforcementService(
    IApplicationDbContext db,
    ITwitchModerationApi twitchModeration,
    TimeProvider clock,
    ILogger<NetworkBlockEnforcementService> logger
) : INetworkBlockEnforcementService
{
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);

    // Scoped service, so the backoff lives in static state: a failed leg is not retried on every chat line.
    private static readonly ConcurrentDictionary<(Guid, Guid), LegBackoff> Backoffs = new();

    private readonly record struct LegBackoff(DateTimeOffset RetryAt, int Failures);

    public async Task<Result<int>> EnforceForChatterAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct = default
    )
    {
        bool optedIn = await db
            .Channels.IgnoreQueryFilters()
            .OptedIn()
            .AnyAsync(c => c.Id == broadcasterId, ct);
        if (!optedIn)
            return Result.Success(0);

        NetworkBlock? block = await EnforcedBlocks()
            .FirstOrDefaultAsync(b => b.TargetTwitchUserId == twitchUserId, ct);
        if (block is null)
            return Result.Success(0);

        return Result.Success(await AddLegsAsync(broadcasterId, [block], ct));
    }

    public async Task<Result<int>> EnforceForOnboardedChannelAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        var channel = await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == broadcasterId)
            .Select(c => new { c.CreatedAt, c.AcceptsNetworkBlocks })
            .FirstOrDefaultAsync(ct);
        if (channel is null)
            return Result.Failure<int>("Unknown channel.", "NOT_FOUND");
        if (!channel.AcceptsNetworkBlocks)
            return Result.Success(0);
        DateTime? channelCreatedAt = channel.CreatedAt;

        List<NetworkBlock> blocks = await EnforcedBlocks()
            .Where(b => b.AppliedAt <= channelCreatedAt.Value)
            .ToListAsync(ct);

        return Result.Success(await AddLegsAsync(broadcasterId, blocks, ct));
    }

    private IQueryable<NetworkBlock> EnforcedBlocks() =>
        db.NetworkBlocks.Where(b =>
            b.Status != NetworkBlockStatus.Lifted && b.LiftAttemptedAt == null
        );

    private async Task<int> AddLegsAsync(
        Guid broadcasterId,
        List<NetworkBlock> blocks,
        CancellationToken ct
    )
    {
        int added = 0;
        foreach (NetworkBlock block in blocks.DistinctBy(NetworkBlockRuling.Of))
        {
            List<NetworkBlock> copies = await NetworkBlockRuling.Of(block).CopiesAsync(db, ct);
            (Guid, Guid) key = (broadcasterId, block.Id);
            if (
                Backoffs.TryGetValue(key, out LegBackoff backoff)
                && clock.GetUtcNow() < backoff.RetryAt
            )
                continue;

            if (await HasLegAsync(broadcasterId, copies, ct))
                continue;

            Result<TwitchBanResult> banned = await twitchModeration.BanUnlessProtectedAsync(
                db,
                broadcasterId,
                block.TargetTwitchUserId,
                NetworkBlockLeg.BanReason(block),
                ct
            );
            if (banned.IsFailure)
            {
                // Recorded as partial, never as a clean block: this tenant still lets the actor chat.
                copies.ForEach(copy => copy.Status = NetworkBlockStatus.Partial);
                RecordFailure(key);
                logger.LogWarning(
                    "Network block {BlockId}: late leg failed in {ChannelId}: {Error}",
                    block.Id,
                    broadcasterId,
                    banned.ErrorMessage
                );
                continue;
            }

            Backoffs.TryRemove(key, out _);
            db.Records.Add(
                NetworkBlockLeg.Create(broadcasterId, block.AppliedByPrincipalId, block)
            );
            copies.ForEach(copy => copy.ChannelCount++);
            added++;
        }

        await db.SaveChangesAsync(ct);
        return added;
    }

    private void RecordFailure((Guid, Guid) key)
    {
        int failures = Backoffs.TryGetValue(key, out LegBackoff previous) switch
        {
            true => previous.Failures + 1,
            false => 1,
        };
        double minutes = Math.Min(
            FirstRetryDelay.TotalMinutes * Math.Pow(2, Math.Min(failures - 1, 6)),
            MaxRetryDelay.TotalMinutes
        );
        Backoffs[key] = new LegBackoff(clock.GetUtcNow().AddMinutes(minutes), failures);
    }

    private async Task<bool> HasLegAsync(
        Guid broadcasterId,
        List<NetworkBlock> copies,
        CancellationToken ct
    )
    {
        foreach (NetworkBlock copy in copies)
            if (
                await NetworkBlockLeg
                    .Of(db, copy)
                    .AnyAsync(leg => leg.BroadcasterId == broadcasterId, ct)
            )
                return true;
        return false;
    }
}
