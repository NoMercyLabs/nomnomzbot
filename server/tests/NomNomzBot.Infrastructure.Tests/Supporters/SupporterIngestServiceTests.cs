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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Domain.Supporters.Events;
using NomNomzBot.Infrastructure.Supporters;
using NomNomzBot.Infrastructure.Supporters.Adapters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Supporters;

/// <summary>
/// Proves the single ingest path (supporter-events.md §3): a verified Ko-fi payload against an ENABLED
/// connection persists exactly one <see cref="SupporterEvent"/> with the normalized fields and publishes one
/// <see cref="SupporterEventReceived"/>; a disabled/absent connection ingests nothing; a redelivered
/// transaction inserts once; an unknown source fails. Every assertion is on persisted state + the emitted event.
/// </summary>
public sealed class SupporterIngestServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("019f2900-1111-7000-8000-000000000001");

    private const string Donation = """
        { "type": "Donation", "from_name": "Alice", "amount": "5.00", "currency": "USD", "kofi_transaction_id": "tx-1", "message": "gg" }
        """;

    private static async Task<(
        SupporterIngestService Service,
        SupporterTestDbContext Db,
        IEventBus Bus
    )> BuildAsync(
        bool withEnabledConnection,
        string sourceKey = "kofi",
        IUserIdentityService? identities = null
    )
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = "1001",
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        if (withEnabledConnection)
            db.SupporterConnections.Add(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = Tenant,
                    SourceKey = sourceKey,
                    ConnectionMode = "webhook",
                    IsEnabled = true,
                    Status = "idle",
                }
            );
        await db.SaveChangesAsync();

        IEventBus bus = Substitute.For<IEventBus>();
        SupporterIngestService service = new(
            db,
            [new KofiSupporterSource(), new PatreonSupporterSource()],
            bus,
            identities ?? Substitute.For<IUserIdentityService>(),
            TimeProvider.System,
            NullLogger<SupporterIngestService>.Instance
        );
        return (service, db, bus);
    }

    [Fact]
    public async Task IngestAsync_EnabledConnection_PersistsEventAndPublishesOnce()
    {
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(withEnabledConnection: true);

        Result result = await service.IngestAsync(Tenant, "kofi", Donation);

        result.IsSuccess.Should().BeTrue();

        SupporterEvent stored = await db.SupporterEvents.SingleAsync();
        stored.Kind.Should().Be("tip");
        stored.SourceKey.Should().Be("kofi");
        stored.AmountMinor.Should().Be(500);
        stored.Currency.Should().Be("USD");
        stored.SupporterDisplayName.Should().Be("Alice");
        stored.ProviderTransactionId.Should().Be("tx-1");

        // The connection is stamped active on a real event.
        SupporterConnection connection = await db.SupporterConnections.SingleAsync();
        connection.Status.Should().Be("active");
        connection.LastEventAt.Should().NotBeNull();

        await bus.Received(1)
            .PublishAsync(
                Arg.Is<SupporterEventReceived>(e =>
                    e.Kind == "tip" && e.AmountMinor == 500 && e.SupporterEventId == stored.Id
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task IngestAsync_NoConnection_IsANoOp()
    {
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(withEnabledConnection: false);

        Result result = await service.IngestAsync(Tenant, "kofi", Donation);

        result.IsSuccess.Should().BeTrue();
        (await db.SupporterEvents.CountAsync()).Should().Be(0);
        await bus.DidNotReceive()
            .PublishAsync(Arg.Any<SupporterEventReceived>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IngestAsync_DisabledConnection_IsANoOp()
    {
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(withEnabledConnection: true);
        SupporterConnection connection = await db.SupporterConnections.SingleAsync();
        connection.IsEnabled = false;
        await db.SaveChangesAsync();

        Result result = await service.IngestAsync(Tenant, "kofi", Donation);

        result.IsSuccess.Should().BeTrue();
        (await db.SupporterEvents.CountAsync()).Should().Be(0);
        await bus.DidNotReceive()
            .PublishAsync(Arg.Any<SupporterEventReceived>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IngestAsync_RedeliveredTransaction_InsertsOnce()
    {
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(withEnabledConnection: true);

        await service.IngestAsync(Tenant, "kofi", Donation);
        Result second = await service.IngestAsync(Tenant, "kofi", Donation);

        second.IsSuccess.Should().BeTrue();
        (await db.SupporterEvents.CountAsync()).Should().Be(1); // deduped on the transaction id
        await bus.Received(1)
            .PublishAsync(Arg.Any<SupporterEventReceived>(), Arg.Any<CancellationToken>());
    }

    // The campaign creator is an included user too, listed first: paying them would pay the streamer.
    private const string LinkedPledge = """
        {
          "patreon.event": "members:pledge:create",
          "data": {
            "id": "member-1",
            "attributes": { "full_name": "Alice", "currently_entitled_amount_cents": 500, "currency": "USD", "last_charge_date": "2026-12-01" },
            "relationships": { "user": { "data": { "id": "patron-7", "type": "user" } } }
          },
          "included": [
            { "type": "user", "id": "creator-1", "attributes": { "social_connections": { "twitch": { "user_id": "111" } } } },
            { "type": "user", "id": "patron-7", "attributes": { "social_connections": { "discord": { "user_id": "333" }, "twitch": { "user_id": "222" } } } }
          ]
        }
        """;

    [Fact]
    public async Task IngestAsync_ProviderProvenAccount_CreditsTheMatchingViewer()
    {
        Guid viewer = Guid.CreateVersion7();
        IUserIdentityService identities = Substitute.For<IUserIdentityService>();
        identities
            .ResolveUserAsync("twitch", "222", false, Arg.Any<CancellationToken>())
            .Returns(Result.Success(viewer));
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(true, "patreon", identities);

        Result result = await service.IngestAsync(Tenant, "patreon", LinkedPledge);

        result.IsSuccess.Should().BeTrue();
        (await db.SupporterEvents.SingleAsync()).SupporterUserId.Should().Be(viewer);
        await bus.Received(1)
            .PublishAsync(
                Arg.Is<SupporterEventReceived>(e => e.SupporterUserId == viewer),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task IngestAsync_TypedNameOnly_NeverLooksUpAViewer()
    {
        IUserIdentityService identities = Substitute.For<IUserIdentityService>();
        (SupporterIngestService service, SupporterTestDbContext db, _) = await BuildAsync(
            true,
            identities: identities
        );

        await service.IngestAsync(Tenant, "kofi", Donation);

        (await db.SupporterEvents.SingleAsync()).SupporterUserId.Should().BeNull();
        identities.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task RecordBacklogAsync_StoresTheDonation_AndNeverAnnouncesIt()
    {
        (SupporterIngestService service, SupporterTestDbContext db, IEventBus bus) =
            await BuildAsync(withEnabledConnection: true);

        await service.RecordBacklogAsync(Tenant, "kofi", Donation);
        await service.IngestAsync(Tenant, "kofi", Donation);

        (await db.SupporterEvents.CountAsync()).Should().Be(1);
        (await db.SupporterConnections.SingleAsync()).LastEventAt.Should().BeNull();
        await bus.DidNotReceive()
            .PublishAsync(Arg.Any<SupporterEventReceived>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IngestAsync_UnknownSource_Fails()
    {
        (SupporterIngestService service, _, _) = await BuildAsync(withEnabledConnection: true);

        Result result = await service.IngestAsync(Tenant, "bogus", Donation);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }
}
