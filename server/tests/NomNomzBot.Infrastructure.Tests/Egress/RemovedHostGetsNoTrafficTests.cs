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

using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Egress;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Egress;

/// <summary>
/// Proves a host the streamer switched off or removed gets no webhook traffic, through the real allowlist,
/// endpoint and dispatch services: what reaches the wire is counted, and the stored delivery and endpoint say why.
/// </summary>
public sealed class RemovedHostGetsNoTrafficTests
{
    private const string Host = "hooks.example.com";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000a01");
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    private sealed class CountingHandler : HttpMessageHandler
    {
        public List<string?> Hosts { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Hosts.Add(request.RequestUri?.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed record Rig(
        AuthDbContext Db,
        HttpEgressAllowlistService Hosts,
        OutboundWebhookEndpointService Endpoints,
        OutboundWebhookDispatcher Dispatcher,
        CountingHandler Wire,
        Guid HostId,
        Guid EndpointId
    );

    private static async Task<Rig> BuildAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        FakeTimeProvider clock = new(Now);
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .TryUnprotectAsync(
                Arg.Any<string>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("whsec_secret");
        IWebhookBodyTemplateRenderer template = Substitute.For<IWebhookBodyTemplateRenderer>();
        template
            .RenderAsync(
                Arg.Any<string?>(),
                Arg.Any<IReadOnlyDictionary<string, string>>(),
                Arg.Any<bool>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("{}");
        CountingHandler wire = new();
        IHttpClientFactory clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(Arg.Any<string>()).Returns(_ => new(wire));
        RecordingEventBus bus = new();
        OutboundWebhookDispatcher dispatcher = new(
            db,
            protector,
            new OutboundWebhookSigner(),
            template,
            clients,
            bus,
            clock
        );
        OutboundWebhookEndpointService endpoints = new(
            db,
            protector,
            Substitute.For<ISubjectKeyService>(),
            clock,
            bus,
            new TemplateHelperValidator(),
            dispatcher,
            Substitute.For<IPipelineStepReferenceScanner>()
        );

        HttpEgressAllowlist approved = ApprovedHosts.Row(Channel, Host);
        db.HttpEgressAllowlists.Add(approved);
        OutboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = Channel,
            Name = "Home server",
            Fqdn = Host,
            HttpEgressAllowlistId = approved.Id,
            SubscribedEventTypesJson = "[\"*\"]",
            SigningSecretEnvelope = "sealed",
            IsEnabled = true,
        };
        db.OutboundWebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync();
        return new Rig(
            db,
            new HttpEgressAllowlistService(db, clock),
            endpoints,
            dispatcher,
            wire,
            approved.Id,
            endpoint.Id
        );
    }

    private static async Task<OutboundWebhookDelivery> SeedFailedDeliveryAsync(Rig rig)
    {
        OutboundWebhookDelivery delivery = new()
        {
            BroadcasterId = Channel,
            EndpointId = rig.EndpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.Failed,
            NextRetryAt = Now.UtcDateTime,
            CreatedAt = Now.UtcDateTime,
        };
        rig.Db.OutboundWebhookDeliveries.Add(delivery);
        await rig.Db.SaveChangesAsync();
        return delivery;
    }

    private static async Task SendEventAsync(Rig rig) =>
        await rig.Dispatcher.EnqueueForEventAsync(
            Channel,
            "FollowEvent",
            new Dictionary<string, string>(),
            null
        );

    private static Task<Result<OutboundWebhookEndpointDto>> TurnOnAsync(
        Rig rig,
        bool withReenable
    ) =>
        withReenable switch
        {
            true => rig.Endpoints.ReenableAsync(Channel, rig.EndpointId),
            false => rig.Endpoints.UpdateAsync(
                Channel,
                rig.EndpointId,
                new UpdateOutboundWebhookRequest { IsEnabled = true }
            ),
        };

    private static void ShouldRecordTheRefusal(OutboundWebhookDelivery delivery)
    {
        delivery.Status.Should().Be(WebhookDeliveryStatus.DeadLetter);
        delivery.NextRetryAt.Should().BeNull();
        delivery.Error.Should().Contain(Host);
    }

    [Fact]
    public async Task An_approved_host_gets_the_event()
    {
        Rig rig = await BuildAsync();

        await SendEventAsync(rig);

        rig.Wire.Hosts.Should().Equal(Host);
    }

    [Fact]
    public async Task An_event_for_a_switched_off_host_is_not_sent_and_the_delivery_records_the_refusal()
    {
        Rig rig = await BuildAsync();
        await rig.Hosts.SetEnabledAsync(Channel, rig.HostId, false);

        await SendEventAsync(rig);

        rig.Wire.Hosts.Should().BeEmpty();
        ShouldRecordTheRefusal(await rig.Db.OutboundWebhookDeliveries.SingleAsync());
        (await rig.Db.OutboundWebhookEndpoints.SingleAsync())
            .ConsecutiveFailureCount.Should()
            .Be(0, "the receiver did nothing wrong");
    }

    [Fact]
    public async Task A_due_retry_for_a_switched_off_host_is_not_sent()
    {
        Rig rig = await BuildAsync();
        OutboundWebhookDelivery delivery = await SeedFailedDeliveryAsync(rig);
        await rig.Hosts.SetEnabledAsync(Channel, rig.HostId, false);

        await rig.Dispatcher.AttemptDeliveryAsync(delivery);

        rig.Wire.Hosts.Should().BeEmpty();
        ShouldRecordTheRefusal(await rig.Db.OutboundWebhookDeliveries.SingleAsync());
    }

    [Fact]
    public async Task A_replay_to_a_switched_off_host_is_not_sent()
    {
        Rig rig = await BuildAsync();
        OutboundWebhookDelivery original = await SeedFailedDeliveryAsync(rig);
        await rig.Hosts.SetEnabledAsync(Channel, rig.HostId, false);

        await rig.Endpoints.RetryDeliveryAsync(Channel, rig.EndpointId, original.Id);

        rig.Wire.Hosts.Should().BeEmpty();
        ShouldRecordTheRefusal(
            await rig.Db.OutboundWebhookDeliveries.SingleAsync(d => d.Id != original.Id)
        );
    }

    [Fact]
    public async Task After_the_host_is_removed_the_endpoint_answer_names_it()
    {
        Rig rig = await BuildAsync();

        await rig.Hosts.DeleteAsync(Channel, rig.HostId);

        OutboundWebhookEndpointDto endpoint = (
            await rig.Endpoints.GetAsync(Channel, rig.EndpointId)
        ).Value;
        endpoint.IsEnabled.Should().BeFalse();
        endpoint.DisabledReason.Should().Contain(Host);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_the_host_is_removed_the_endpoint_cannot_be_turned_on(bool withReenable)
    {
        Rig rig = await BuildAsync();
        await rig.Hosts.DeleteAsync(Channel, rig.HostId);

        Result<OutboundWebhookEndpointDto> result = await TurnOnAsync(rig, withReenable);
        await SendEventAsync(rig);

        rig.Wire.Hosts.Should().BeEmpty();
        result.ErrorCode.Should().Be("EGRESS_NOT_ALLOWED");
        result.ErrorMessage.Should().Contain(Host);
        OutboundWebhookEndpoint stored = await rig.Db.OutboundWebhookEndpoints.SingleAsync();
        stored.IsEnabled.Should().BeFalse();
        stored.DisabledReason.Should().Contain(Host);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Turning_on_an_endpoint_with_an_approved_host_clears_the_old_reason(
        bool withReenable
    )
    {
        Rig rig = await BuildAsync();
        OutboundWebhookEndpoint endpoint = await rig.Db.OutboundWebhookEndpoints.SingleAsync();
        endpoint.IsEnabled = false;
        endpoint.ConsecutiveFailureCount = 20;
        endpoint.DisabledAt = Now.UtcDateTime;
        endpoint.DisabledReason = "Too many consecutive delivery failures.";
        await rig.Db.SaveChangesAsync();

        Result<OutboundWebhookEndpointDto> result = await TurnOnAsync(rig, withReenable);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.IsEnabled.Should().BeTrue();
        result.Value.ConsecutiveFailureCount.Should().Be(0);
        result.Value.DisabledAt.Should().BeNull();
        result.Value.DisabledReason.Should().BeNull();
    }
}
