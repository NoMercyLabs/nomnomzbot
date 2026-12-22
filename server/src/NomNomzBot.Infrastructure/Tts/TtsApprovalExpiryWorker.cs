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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Closes the lines nobody reviewed: every minute, a pending approval row past its <c>ExpiresAt</c> becomes
/// <c>expired</c>, and a paid one gets its redemption refunded. The row is closed and saved first, so a second
/// sweep (or a second instance, which the run-once lease also keeps out) never refunds the same line twice.
/// </summary>
public sealed class TtsApprovalExpiryWorker : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<TtsApprovalExpiryWorker> _logger;

    public TtsApprovalExpiryWorker(
        IServiceScopeFactory scopeFactory,
        TimeProvider clock,
        ILogger<TtsApprovalExpiryWorker> logger
    )
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(TickInterval, _clock);
        try
        {
            do
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "TTS approval expiry sweep failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Host shutdown.
        }
    }

    // Internal so tests can drive one deterministic sweep (InternalsVisibleTo is already wired).
    internal async Task SweepAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IRunOnceGuard guard = scope.ServiceProvider.GetRequiredService<IRunOnceGuard>();
        await using IAsyncDisposable? lease = await guard.TryAcquireAsync(
            "tts-approval-expiry",
            LeaseTtl,
            ct
        );
        if (lease is null)
            return;

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        List<TtsApprovalQueueEntry> stale = await db
            .TtsApprovalQueueEntries.Where(entry =>
                entry.Status == "pending" && entry.ExpiresAt <= now
            )
            .ToListAsync(ct);
        if (stale.Count == 0)
            return;

        foreach (TtsApprovalQueueEntry entry in stale)
        {
            entry.Status = "expired";
            entry.ReviewedAt = now;
        }

        await db.SaveChangesAsync(ct);
        IEventBus events = scope.ServiceProvider.GetRequiredService<IEventBus>();
        IRewardService? rewards = scope.ServiceProvider.GetService<IRewardService>();
        foreach (TtsApprovalQueueEntry entry in stale)
            await CloseAsync(events, rewards, entry, ct);

        _logger.LogInformation(
            "TTS approval expiry closed {Count} unreviewed line(s)",
            stale.Count
        );
    }

    private async Task CloseAsync(
        IEventBus events,
        IRewardService? rewards,
        TtsApprovalQueueEntry entry,
        CancellationToken ct
    )
    {
        await TtsRedemptionRefund.RefundHeldLineAsync(
            rewards,
            _logger,
            entry,
            "approval expired",
            ct
        );

        await events.PublishAsync(
            new TtsUtteranceReviewedEvent
            {
                BroadcasterId = entry.BroadcasterId,
                QueueEntryId = entry.Id,
                ReviewedByUserId = Guid.Empty,
                Decision = "expired",
            },
            ct
        );
    }
}
