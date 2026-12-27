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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// S-ADMIN-6a — the first half of the 2am operator tools. Proves <see cref="AdminService"/>'s EventSub health
/// reads the REAL registry rows <c>TwitchEventSubHostedService</c> maintains (never a fabricated list) and
/// distinguishes tenants by their actual subscription state, and that its webhook delivery log + replay
/// genuinely append a new attempt, audit the acting operator, and refuse outright when the endpoint can no
/// longer receive a send.
/// </summary>
public sealed class AdminServiceEventSubAndWebhookTests
{
    private static readonly DateTime Now = new(2026, 9, 4, 12, 0, 0, DateTimeKind.Utc);

    private static (
        AdminService Sut,
        AuthDbContext Db,
        IOutboundWebhookDispatcher Dispatcher
    ) Build(IProcessCpuSampler? cpu = null)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddHealthChecks();
        ServiceProvider provider = services.BuildServiceProvider();
        IOutboundWebhookDispatcher dispatcher = Substitute.For<IOutboundWebhookDispatcher>();

        AdminService sut = new(
            db,
            new FakeTimeProvider(Now),
            provider.GetRequiredService<HealthCheckService>(),
            cpu ?? Substitute.For<IProcessCpuSampler>(),
            Substitute.For<IPlatformBotReadinessGate>(),
            dispatcher,
            Substitute.For<IScheduledPipelineService>(),
            [],
            new EventUpcasterRegistry([]),
            Substitute.For<IEventBus>()
        );
        return (sut, db, dispatcher);
    }

    private static Channel SeedChannel(AuthDbContext db, string login)
    {
        Guid ownerId = Guid.NewGuid();
        db.Users.Add(
            new User
            {
                Id = ownerId,
                Username = login,
                UsernameNormalized = login.ToLowerInvariant(),
                DisplayName = login,
                CreatedAt = Now,
                UpdatedAt = Now,
            }
        );
        Channel channel = new()
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerId,
            Name = login,
            NameNormalized = login.ToLowerInvariant(),
            BotChoice = "shared",
            CreatedAt = Now,
            UpdatedAt = Now,
        };
        db.Channels.Add(channel);
        return channel;
    }

    private static EventSubSubscription SeedSubscription(
        AuthDbContext db,
        Guid broadcasterId,
        string status,
        string? lastError = null
    )
    {
        EventSubSubscription row = new()
        {
            BroadcasterId = broadcasterId,
            EventType = "channel.follow",
            Version = "2",
            Status = status,
            Enabled = status != "revoked",
            LastError = lastError,
            CreatedAt = Now,
            UpdatedAt = Now,
        };
        db.EventSubSubscriptions.Add(row);
        return row;
    }

    [Fact]
    public async Task GetEventSubHealth_distinguishes_a_healthy_tenant_from_a_revoked_one()
    {
        (AdminService sut, AuthDbContext db, _) = Build();
        Channel healthyTenant = SeedChannel(db, "healthy_streamer");
        Channel revokedTenant = SeedChannel(db, "revoked_streamer");
        SeedSubscription(db, healthyTenant.Id, "enabled");
        SeedSubscription(db, revokedTenant.Id, "revoked", lastError: "authorization revoked");
        await db.SaveChangesAsync();

        Result<PagedList<AdminEventSubTenantHealthDto>> result = await sut.GetEventSubHealthAsync(
            new PaginationParams()
        );

        result.IsSuccess.Should().BeTrue();
        AdminEventSubTenantHealthDto healthy = result.Value.Items.Single(t =>
            t.BroadcasterId == healthyTenant.Id
        );
        AdminEventSubTenantHealthDto revoked = result.Value.Items.Single(t =>
            t.BroadcasterId == revokedTenant.Id
        );
        healthy.Topics.Single().Status.Should().Be("enabled");
        revoked.Topics.Single().Status.Should().Be("revoked");
        revoked.Topics.Single().LastError.Should().Be("authorization revoked");
    }

    [Fact]
    public async Task GetEventSubHealth_changes_when_the_underlying_subscription_state_changes()
    {
        (AdminService sut, AuthDbContext db, _) = Build();
        Channel tenant = SeedChannel(db, "flaky_streamer");
        EventSubSubscription row = SeedSubscription(db, tenant.Id, "enabled");
        await db.SaveChangesAsync();

        Result<PagedList<AdminEventSubTenantHealthDto>> before = await sut.GetEventSubHealthAsync(
            new PaginationParams()
        );
        before.Value.Items.Single().Topics.Single().Status.Should().Be("enabled");

        // Twitch revokes the subscription (TwitchEventSubHostedService.OnRevocationAsync's real write shape:
        // Status flips, Enabled clears, LastError is set — no soft delete).
        row.Status = "revoked";
        row.Enabled = false;
        row.LastError = "user_removed";
        await db.SaveChangesAsync();

        Result<PagedList<AdminEventSubTenantHealthDto>> after = await sut.GetEventSubHealthAsync(
            new PaginationParams()
        );

        after.Value.Items.Single().Topics.Single().Status.Should().Be("revoked");
        after.Value.Items.Single().Topics.Single().Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task Overview_system_and_eventsub_pages_name_the_same_eight_broken_channels()
    {
        const string twitchRefusal = "subscription missing proper authorization";
        (AdminService sut, AuthDbContext db, _) = Build();
        for (int i = 1; i <= 7; i++)
        {
            Channel refused = SeedChannel(db, $"refused_{i}");
            SeedSubscription(db, refused.Id, "failed", $"{twitchRefusal} [grants:abc] [at:1]");
        }
        // Its topics still read as fine; only the dead sign-in breaks it.
        Channel signedOut = SeedChannel(db, "signed_out");
        signedOut.IsLive = true;
        SeedSubscription(db, signedOut.Id, "enabled");
        SeedSignIn(db, signedOut.Id, "tw-out", AuthEnums.IntegrationStatus.NeedsReauth);
        Channel healthy = SeedChannel(db, "a_healthy_one");
        healthy.Status = AuthEnums.ChannelStatus.Suspended;
        SeedSubscription(db, healthy.Id, "enabled");
        SeedSignIn(db, healthy.Id, "tw-healthy");
        await db.SaveChangesAsync();

        Result<AdminStatsDto> overview = await sut.GetStatsAsync();
        Result<AdminSystemDto> system = await sut.GetSystemHealthAsync();
        Result<PagedList<AdminEventSubTenantHealthDto>> firstPage =
            await sut.GetEventSubHealthAsync(new PaginationParams(1, 8));
        Result<PagedList<AdminEventSubTenantHealthDto>> lastPage = await sut.GetEventSubHealthAsync(
            new PaginationParams(2, 8)
        );

        overview.Value.BrokenChannels.Should().Be(8);
        overview.Value.SystemStatus.Should().NotBe("healthy");
        overview.Value.LiveChannels.Should().Be(1);
        overview.Value.ActiveChannels.Should().Be(8, "a suspended channel is not active");
        system.Value.BrokenChannels.Should().Be(8);
        system.Value.Services.Single(s => s.Name == "channels").Status.Should().Be("degraded");
        firstPage.Value.Items.Should().HaveCount(8).And.OnlyContain(c => c.IsBroken);
        firstPage.Value.Items[0].Reason.Should().Be(twitchRefusal);
        firstPage.Value.Items[^1].IsDisconnected.Should().BeTrue();
        lastPage.Value.Items.Single().BroadcasterId.Should().Be(healthy.Id);
        lastPage.Value.Items.Single().IsBroken.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetEventSubHealth_names_the_channel_that_banned_and_disconnected_the_bot(
        bool banFirst
    )
    {
        (AdminService sut, AuthDbContext db, _) = Build();
        Channel lost = SeedChannel(db, "lost_streamer");
        Channel healthy = SeedChannel(db, "healthy_streamer");
        SeedSubscription(db, healthy.Id, "enabled");
        SeedSignIn(db, healthy.Id, "tw-healthy");
        SeedSignIn(db, lost.Id, "tw-lost");
        SeedPlatformBot(db);
        await db.SaveChangesAsync();
        FakeTimeProvider clock = new(Now);
        EventSubRevokedEventHandler handler = new(
            db,
            new CapturingEventBus(),
            clock,
            NullLogger<EventSubRevokedEventHandler>.Instance
        );

        await RevocationReplay.SendAsync(db, lost.Id, PlatformBotId, handler, clock, banFirst);

        Result<PagedList<AdminEventSubTenantHealthDto>> result = await sut.GetEventSubHealthAsync(
            new PaginationParams()
        );
        result
            .Value.Items.Select(c => (c.BroadcasterId, c.IsDisconnected, c.BannedBotUsername))
            .Should()
            .BeEquivalentTo([
                (lost.Id, true, (string?)PlatformBotLogin),
                (healthy.Id, false, null),
            ]);
    }

    private const string PlatformBotId = "900";
    private const string PlatformBotLogin = "the_platform_bot";

    private static void SeedSignIn(
        AuthDbContext db,
        Guid channelId,
        string twitchId,
        string status = AuthEnums.IntegrationStatus.Connected
    ) =>
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = channelId,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = twitchId,
                Status = status,
            }
        );

    private static void SeedPlatformBot(AuthDbContext db)
    {
        db.IntegrationConnections.Add(
            new()
            {
                Provider = "twitch_bot",
                ProviderAccountId = PlatformBotId,
                Status = AuthEnums.IntegrationStatus.Connected,
            }
        );
        db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = PlatformBotId,
                BotUsername = PlatformBotLogin,
                ConnectionId = Guid.NewGuid(),
            }
        );
    }

    private static (
        OutboundWebhookEndpoint Endpoint,
        OutboundWebhookDelivery Delivery
    ) SeedDelivery(AuthDbContext db, Guid broadcasterId)
    {
        OutboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = broadcasterId,
            Name = "ops-endpoint",
            Fqdn = "api.example.com",
            SigningSecretEnvelope = "sealed",
            EncryptionKeyId = Guid.NewGuid(),
            IsEnabled = true,
            CreatedAt = Now,
            UpdatedAt = Now,
        };
        db.OutboundWebhookEndpoints.Add(endpoint);

        OutboundWebhookDelivery delivery = new()
        {
            BroadcasterId = broadcasterId,
            EndpointId = endpoint.Id,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.Failed,
            ResponseCode = 500,
            CreatedAt = Now,
        };
        db.OutboundWebhookDeliveries.Add(delivery);
        return (endpoint, delivery);
    }

    [Fact]
    public async Task GetWebhookDeliveryLog_labels_a_delivery_whose_endpoint_was_since_deleted()
    {
        (AdminService sut, AuthDbContext db, _) = Build();
        Channel tenant = SeedChannel(db, "streamer_one");
        (OutboundWebhookEndpoint endpoint, OutboundWebhookDelivery delivery) = SeedDelivery(
            db,
            tenant.Id
        );
        await db.SaveChangesAsync();
        endpoint.DeletedAt = Now;
        await db.SaveChangesAsync();

        Result<PagedList<AdminWebhookDeliveryDto>> result = await sut.GetWebhookDeliveryLogAsync(
            new PaginationParams()
        );

        AdminWebhookDeliveryDto dto = result.Value.Items.Single(d => d.Id == delivery.Id);
        dto.EndpointName.Should().Be("(deleted endpoint)");
        dto.EndpointCanReplay.Should().BeFalse();
    }

    [Fact]
    public async Task ReplayWebhookDelivery_appends_a_new_row_and_audits_the_acting_operator()
    {
        (AdminService sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) = Build();
        Channel tenant = SeedChannel(db, "streamer_two");
        (_, OutboundWebhookDelivery original) = SeedDelivery(db, tenant.Id);
        await db.SaveChangesAsync();

        OutboundWebhookDelivery replayRow = new()
        {
            Id = 999,
            BroadcasterId = original.BroadcasterId,
            EndpointId = original.EndpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = original.EventType,
            RenderedBody = original.RenderedBody,
            Attempt = 1,
            Status = WebhookDeliveryStatus.Delivered,
            ResponseCode = 200,
            CreatedAt = Now,
        };
        dispatcher
            .ReplayDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(replayRow));

        Guid actorUserId = Guid.NewGuid();
        Result<AdminWebhookReplayResultDto> result = await sut.ReplayWebhookDeliveryAsync(
            original.Id,
            actorUserId
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.OriginalDeliveryId.Should().Be(original.Id);
        result.Value.NewDeliveryId.Should().Be(999);
        result.Value.Status.Should().Be("Delivered");

        IamAuditLog audit = db.IamAuditLogs.Single();
        audit.PrincipalId.Should().Be(actorUserId);
        audit.Permission.Should().Be("webhook:replay");
        audit.TargetBroadcasterId.Should().Be(original.BroadcasterId);
        audit.Justification.Should().Contain(actorUserId.ToString());
        audit.Justification.Should().Contain(original.Id.ToString());
        audit.Justification.Should().Contain("999");
    }

    [Fact]
    public async Task ReplayWebhookDelivery_is_rejected_and_writes_no_audit_entry_when_the_dispatcher_refuses()
    {
        (AdminService sut, AuthDbContext db, IOutboundWebhookDispatcher dispatcher) = Build();
        Channel tenant = SeedChannel(db, "streamer_three");
        (_, OutboundWebhookDelivery original) = SeedDelivery(db, tenant.Id);
        await db.SaveChangesAsync();

        dispatcher
            .ReplayDeliveryAsync(Arg.Any<OutboundWebhookDelivery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<OutboundWebhookDelivery>("Endpoint not found.", "NOT_FOUND"));

        Result<AdminWebhookReplayResultDto> result = await sut.ReplayWebhookDeliveryAsync(
            original.Id,
            Guid.NewGuid()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        db.IamAuditLogs.Should().BeEmpty();
        db.OutboundWebhookDeliveries.Count().Should().Be(1); // no new row was appended
    }

    [Fact]
    public async Task ReplayWebhookDelivery_fails_NOT_FOUND_for_an_unknown_delivery_id()
    {
        (AdminService sut, _, _) = Build();

        Result<AdminWebhookReplayResultDto> result = await sut.ReplayWebhookDeliveryAsync(
            123456,
            Guid.NewGuid()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task GetSystemHealth_reports_the_sampled_cpu_share_not_a_placeholder()
    {
        IProcessCpuSampler cpu = Substitute.For<IProcessCpuSampler>();
        cpu.SamplePercent().Returns(37.5);
        (AdminService sut, _, _) = Build(cpu);

        Result<AdminSystemDto> system = await sut.GetSystemHealthAsync();

        system.IsSuccess.Should().BeTrue(system.ErrorMessage);
        system.Value.CpuPercent.Should().Be(37.5);
    }
}
