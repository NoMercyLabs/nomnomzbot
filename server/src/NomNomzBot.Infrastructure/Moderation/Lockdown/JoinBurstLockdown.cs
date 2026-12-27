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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation.Lockdown;

/// <summary>
/// Starts a lockdown when a wave of new chatters arrives, and takes it back when a raid turns out to
/// explain the wave. It only opens and closes windows through <see cref="ILockdownService"/>, so the
/// restore worker ends an automatic lockdown the same way as one a moderator started.
/// </summary>
public sealed class JoinBurstLockdown(
    IApplicationDbContext db,
    ILockdownService lockdown,
    IEnumerable<IPlatformLockdownAdapter> adapters,
    TimeProvider time,
    ILogger<JoinBurstLockdown> logger
)
{
    /// <summary>What the window records as its reason.</summary>
    public const string Trigger = "automatic: join burst";

    /// <summary>After somebody ended a lockdown, the bot does not start one on its own for this long.</summary>
    internal static readonly TimeSpan HandsOff = TimeSpan.FromMinutes(30);

    /// <summary>How far back a raid can explain a wave whose first voices were faster than the raid notice.</summary>
    internal static readonly TimeSpan RaidGrace = TimeSpan.FromMinutes(5);

    /// <summary>The same controls the dashboard's Start lockdown button asks for.</summary>
    private static readonly IReadOnlyList<LockdownControl> Controls =
    [
        LockdownControl.ShieldMode,
        LockdownControl.FollowersOnly,
        LockdownControl.SlowMode,
        LockdownControl.UniqueChat,
    ];

    public async Task StartAsync(Guid broadcasterId, string platform, CancellationToken ct)
    {
        // Without an adapter the chat stays open: silencing the stream alone would protect nobody.
        if (adapters.All(adapter => adapter.Platform != platform))
            return;

        DateTime handsOffSince = time.GetUtcNow().UtcDateTime - HandsOff;
        bool endedByHand = await db
            .LockdownWindows.IgnoreQueryFilters()
            .AnyAsync(
                window =>
                    window.BroadcasterId == broadcasterId
                    && window.Platform == platform
                    && window.EndedAt != null
                    && window.EndedAt >= handsOffSince
                    && window.DeletedAt == null,
                ct
            );
        if (endedByHand)
            return;

        Result<LockdownWindowStatus> engaged = await lockdown.EngageAsync(
            broadcasterId,
            platform,
            Trigger,
            Controls,
            ct
        );
        if (engaged.IsFailure)
            logger.LogWarning(
                "A join burst could not start a lockdown for {BroadcasterId}: {Error}",
                broadcasterId,
                engaged.ErrorMessage
            );
    }

    /// <summary>A raid arrived: end the automatic lockdown its own viewers just set off.</summary>
    public async Task LiftForRaidAsync(Guid broadcasterId, CancellationToken ct)
    {
        DateTimeOffset since = time.GetUtcNow() - RaidGrace;
        IReadOnlyList<LockdownWindowStatus> open = await lockdown.GetActiveAsync(broadcasterId, ct);
        foreach (
            LockdownWindowStatus window in open.Where(window =>
                window.Trigger == Trigger && window.EndedAt is null && window.StartedAt >= since
            )
        )
            await lockdown.EndAsync(broadcasterId, window.Platform, ct);
    }
}
