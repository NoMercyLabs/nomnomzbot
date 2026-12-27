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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Webhooks;

/// <summary>
/// Proves the retry drain (webhooks.md §3.7): it re-attempts a failed delivery whose NextRetryAt is now due (bumping
/// the attempt), but leaves a not-yet-due delivery and an already-delivered one untouched. A pending delivery that a
/// crash left behind is sent again under its own message id, unless it is older than a day.
/// </summary>
public sealed class WebhookRetryProcessorTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e01");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static (
        WebhookRetryProcessor Sut,
        AuthDbContext Db,
        IOutboundWebhookDispatcher Dispatcher
    ) Build()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IOutboundWebhookDispatcher dispatcher = Substitute.For<IOutboundWebhookDispatcher>();
        dispatcher
            .AttemptDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(WebhookDeliveryStatus.Delivered));
        return (new(db, dispatcher, new FakeTimeProvider(Now)), db, dispatcher);
    }

    private static async Task SeedAsync(
        AuthDbContext db,
        WebhookDeliveryStatus status,
        DateTime? nextRetryAt,
        TimeSpan age = default
    )
    {
        db.OutboundWebhookDeliveries.Add(
            new()
            {
                BroadcasterId = Channel,
                EndpointId = Guid.Parse("0192a000-0000-7000-8000-0000000000ee"),
                WebhookMessageId = Guid.Parse("0192a000-0000-7000-8000-0000000000ef"),
                EventType = "test.event",
                RenderedBody = "{}",
                Attempt = 1,
                Status = status,
                NextRetryAt = nextRetryAt,
                CreatedAt = Now.UtcDateTime - age,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Re_attempts_a_due_failed_delivery_and_bumps_the_attempt()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) =
            Build();
        await SeedAsync(db, WebhookDeliveryStatus.Failed, Now.UtcDateTime.AddMinutes(-1));

        int processed = await sut.ProcessDueAsync(50);

        processed.Should().Be(1);
        await dispatcher
            .Received()
            .AttemptDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>());
        db.OutboundWebhookDeliveries.Single().Attempt.Should().Be(2);
    }

    [Fact]
    public async Task Leaves_a_not_yet_due_delivery_untouched()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) =
            Build();
        await SeedAsync(db, WebhookDeliveryStatus.Failed, Now.UtcDateTime.AddMinutes(10));

        (await sut.ProcessDueAsync(50)).Should().Be(0);
        await dispatcher
            .DidNotReceive()
            .AttemptDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ignores_an_already_delivered_delivery()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, _) = Build();
        await SeedAsync(db, WebhookDeliveryStatus.Delivered, null);

        (await sut.ProcessDueAsync(50)).Should().Be(0);
    }

    [Fact]
    public async Task Sends_a_delivery_a_crash_left_behind_again_under_the_same_message_id()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) =
            Build();
        await SeedAsync(db, WebhookDeliveryStatus.Pending, null, TimeSpan.FromMinutes(6));

        (await sut.ProcessDueAsync(50)).Should().Be(1);

        await dispatcher
            .Received(1)
            .AttemptDeliveryAsync(
                Arg.Is<OutboundWebhookDelivery>(delivery =>
                    delivery.Attempt == 2
                    && delivery.WebhookMessageId
                        == Guid.Parse("0192a000-0000-7000-8000-0000000000ef")
                ),
                Arg.Any<CancellationToken>()
            );
        // The claim is in the database before the send, so a second instance does not send it too.
        OutboundWebhookDelivery stored = await db
            .OutboundWebhookDeliveries.AsNoTracking()
            .SingleAsync();
        stored.Attempt.Should().Be(2);
        stored.NextRetryAt.Should().BeAfter(Now.UtcDateTime);
    }

    [Fact]
    public async Task Leaves_a_delivery_that_may_still_be_on_its_way_alone()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) =
            Build();
        await SeedAsync(db, WebhookDeliveryStatus.Pending, null, TimeSpan.FromMinutes(1));

        (await sut.ProcessDueAsync(50)).Should().Be(0);
        await dispatcher
            .DidNotReceive()
            .AttemptDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Marks_a_delivery_left_behind_more_than_a_day_ago_as_failed_without_sending_it()
    {
        (WebhookRetryProcessor sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) =
            Build();
        await SeedAsync(db, WebhookDeliveryStatus.Pending, null, TimeSpan.FromHours(25));

        (await sut.ProcessDueAsync(50)).Should().Be(0);

        await dispatcher
            .DidNotReceive()
            .AttemptDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>());
        OutboundWebhookDelivery stored = await db
            .OutboundWebhookDeliveries.AsNoTracking()
            .SingleAsync();
        stored.Status.Should().Be(WebhookDeliveryStatus.Failed);
        stored.NextRetryAt.Should().BeNull();
        stored.Error.Should().Contain("24 hours");
    }
}
