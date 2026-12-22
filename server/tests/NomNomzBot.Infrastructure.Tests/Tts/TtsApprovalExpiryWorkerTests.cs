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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// Proves the approval queue expiry: a pending line past its time flips to <c>expired</c>, a paid one is refunded
/// once and a second sweep refunds nothing; a line still inside its time and one without a redemption are left or
/// closed without a refund.
/// </summary>
public sealed class TtsApprovalExpiryWorkerTests
{
    private static readonly Guid Tenant = Guid.Parse("019f2a00-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static (
        TtsApprovalExpiryWorker Worker,
        TtsTestDbContext Db,
        IRewardService Rewards,
        IEventBus Events
    ) Build(bool leaseHeldElsewhere = false)
    {
        TtsTestDbContext db = TtsTestDbContext.New();
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IEventBus events = Substitute.For<IEventBus>();
        IRunOnceGuard guard = Substitute.For<IRunOnceGuard>();
        guard
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(leaseHeldElsewhere ? null : Substitute.For<IAsyncDisposable>());
        ServiceProvider provider = new ServiceCollection()
            // An instance registration: the container does not dispose it with the sweep's scope.
            .AddSingleton<IApplicationDbContext>(db)
            .AddScoped(_ => rewards)
            .AddScoped(_ => events)
            .AddScoped(_ => guard)
            .BuildServiceProvider();
        TtsApprovalExpiryWorker worker = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FakeTimeProvider(Now),
            NullLogger<TtsApprovalExpiryWorker>.Instance
        );
        return (worker, db, rewards, events);
    }

    private static TtsApprovalQueueEntry Pending(
        DateTimeOffset expiresAt,
        string? redemptionId = "redemption-1"
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Tenant,
            RequestedByTwitchUserId = "viewer-123",
            OriginalText = "read my reward",
            VoiceId = "voice",
            Status = "pending",
            ExpiresAt = expiresAt.UtcDateTime,
            RewardId = redemptionId is null ? null : "reward-1",
            RedemptionId = redemptionId,
        };

    private static async Task AssertRefundsAsync(IRewardService rewards, int times)
    {
        await rewards
            .Received(times)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-1",
                "CANCELED",
                "reward-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_expired_paid_line_is_closed_and_refunded_once_even_when_swept_twice()
    {
        (
            TtsApprovalExpiryWorker worker,
            TtsTestDbContext db,
            IRewardService rewards,
            IEventBus events
        ) = Build();
        TtsApprovalQueueEntry stale = Pending(Now.AddMinutes(-1));
        db.TtsApprovalQueueEntries.Add(stale);
        await db.SaveChangesAsync();

        await worker.SweepAsync(CancellationToken.None);
        await worker.SweepAsync(CancellationToken.None);

        TtsApprovalQueueEntry closed = await db.TtsApprovalQueueEntries.SingleAsync();
        closed.Status.Should().Be("expired");
        closed.ReviewedAt.Should().NotBeNull();
        await AssertRefundsAsync(rewards, 1);
        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceReviewedEvent>(reviewed =>
                    reviewed.QueueEntryId == stale.Id && reviewed.Decision == "expired"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_line_still_inside_its_time_stays_pending_and_is_not_refunded()
    {
        (TtsApprovalExpiryWorker worker, TtsTestDbContext db, IRewardService rewards, _) = Build();
        db.TtsApprovalQueueEntries.Add(Pending(Now.AddMinutes(5)));
        await db.SaveChangesAsync();

        await worker.SweepAsync(CancellationToken.None);

        (await db.TtsApprovalQueueEntries.SingleAsync()).Status.Should().Be("pending");
        await AssertRefundsAsync(rewards, 0);
    }

    [Fact]
    public async Task An_expired_chat_line_is_closed_without_a_refund()
    {
        (TtsApprovalExpiryWorker worker, TtsTestDbContext db, IRewardService rewards, _) = Build();
        db.TtsApprovalQueueEntries.Add(Pending(Now.AddMinutes(-1), redemptionId: null));
        await db.SaveChangesAsync();

        await worker.SweepAsync(CancellationToken.None);

        (await db.TtsApprovalQueueEntries.SingleAsync()).Status.Should().Be("expired");
        await AssertRefundsAsync(rewards, 0);
    }

    [Fact]
    public async Task A_sweep_while_another_instance_holds_the_lease_changes_nothing()
    {
        (TtsApprovalExpiryWorker worker, TtsTestDbContext db, IRewardService rewards, _) = Build(
            leaseHeldElsewhere: true
        );
        db.TtsApprovalQueueEntries.Add(Pending(Now.AddMinutes(-1)));
        await db.SaveChangesAsync();

        await worker.SweepAsync(CancellationToken.None);

        (await db.TtsApprovalQueueEntries.SingleAsync()).Status.Should().Be("pending");
        await AssertRefundsAsync(rewards, 0);
    }
}
