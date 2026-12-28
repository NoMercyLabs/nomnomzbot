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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Domain.Webhooks.Events;
using NomNomzBot.Infrastructure.Tests.Discord;
using NomNomzBot.Infrastructure.Tests.Egress;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Webhooks;

/// <summary>
/// Proves outbound webhook delivery (webhooks.md §3.6): a subscribed endpoint receives a signed POST and a 2xx
/// marks it delivered (resetting the failure counter); a non-2xx fails and schedules a retry; the endpoint
/// auto-disables (dead-letter) at the failure threshold; an unsubscribed endpoint is skipped; and the single-
/// endpoint path delivers directly. A test send is one request that is stored and never retried.
/// </summary>
public sealed class OutboundWebhookDispatcherTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000d01");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private sealed class StubHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(status));
    }

    private static (OutboundWebhookDispatcher Sut, AuthDbContext Db, RecordingEventBus Bus) Build(
        HttpStatusCode status = HttpStatusCode.OK,
        bool throwOnPublish = false
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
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
            .Returns(ci => Task.FromResult(ci.ArgAt<string?>(0) ?? string.Empty));
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new(new StubHandler(status)));
        RecordingEventBus bus = new() { ThrowOnPublish = throwOnPublish };
        OutboundWebhookDispatcher sut = new(
            db,
            protector,
            new OutboundWebhookSigner(),
            template,
            factory,
            bus,
            new FakeTimeProvider(Now)
        );
        return (sut, db, bus);
    }

    private static async Task<Guid> SeedEndpointAsync(
        AuthDbContext db,
        int failureCount = 0,
        string subscribed = "*"
    )
    {
        OutboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = Channel,
            Name = "ep",
            Fqdn = "api.example.com",
            SubscribedEventTypesJson = JsonConvert.SerializeObject(new[] { subscribed }),
            SigningSecretEnvelope = "sealed",
            EncryptionKeyId = Guid.Parse("0192a000-0000-7000-8000-0000000000dd"),
            IsEnabled = true,
            ConsecutiveFailureCount = failureCount,
            CreatedAt = Now.UtcDateTime,
            UpdatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookEndpoints.Add(endpoint);
        db.HttpEgressAllowlists.Add(ApprovedHosts.Row(Channel, endpoint.Fqdn));
        await db.SaveChangesAsync();
        return endpoint.Id;
    }

    [Theory]
    [InlineData(nameof(OutboundWebhookEnqueuedEvent))]
    [InlineData(nameof(OutboundWebhookAttemptedEvent))]
    [InlineData(nameof(OutboundWebhookAutoDisabledEvent))]
    [InlineData(nameof(InboundWebhookReceivedEvent))]
    [InlineData(nameof(InboundWebhookRejectedEvent))]
    public async Task The_wildcard_never_delivers_a_webhook_lifecycle_event(string eventType)
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedEndpointAsync(db);

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                eventType,
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        results.Should().BeEmpty();
        db.OutboundWebhookDeliveries.Should().BeEmpty();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task The_wildcard_does_not_deliver_an_event_outside_the_catalogue()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedEndpointAsync(db);

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                "BillingChangedEvent",
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        results.Should().BeEmpty();
        db.OutboundWebhookDeliveries.Should().BeEmpty();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task An_event_that_was_chosen_by_name_is_delivered_as_before()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build();
        await SeedEndpointAsync(db, subscribed: "BillingChangedEvent");

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                "BillingChangedEvent",
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        results.Should().ContainSingle();
        db.OutboundWebhookDeliveries.Single().Status.Should().Be(WebhookDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task EnqueueForEvent_delivers_to_a_subscribed_endpoint_on_2xx()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedEndpointAsync(db);

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                "FollowEvent",
                new Dictionary<string, string> { ["x"] = "1" },
                null
            )
        ).Value;

        results.Should().ContainSingle();
        results[0].Status.Should().Be(WebhookDeliveryStatus.Delivered);
        db.OutboundWebhookDeliveries.Single().Status.Should().Be(WebhookDeliveryStatus.Delivered);
        db.OutboundWebhookEndpoints.Single().ConsecutiveFailureCount.Should().Be(0);
        bus.Published.OfType<OutboundWebhookEnqueuedEvent>().Should().ContainSingle();
        bus.Published.OfType<OutboundWebhookAttemptedEvent>()
            .Should()
            .ContainSingle(e => e.Status == WebhookDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task A_failed_delivery_schedules_a_retry()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build(
            HttpStatusCode.InternalServerError
        );
        await SeedEndpointAsync(db);

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                "FollowEvent",
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        results[0].Status.Should().Be(WebhookDeliveryStatus.Failed);
        OutboundWebhookDelivery delivery = db.OutboundWebhookDeliveries.Single();
        delivery.NextRetryAt.Should().NotBeNull();
        db.OutboundWebhookEndpoints.Single().ConsecutiveFailureCount.Should().Be(1);
    }

    [Fact]
    public async Task The_endpoint_auto_disables_at_the_failure_threshold()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, RecordingEventBus bus) = Build(
            HttpStatusCode.InternalServerError
        );
        await SeedEndpointAsync(db, failureCount: 19);

        await sut.EnqueueForEventAsync(
            Channel,
            "FollowEvent",
            new Dictionary<string, string>(),
            null
        );

        OutboundWebhookEndpoint endpoint = db.OutboundWebhookEndpoints.Single();
        endpoint.ConsecutiveFailureCount.Should().Be(20);
        endpoint.IsEnabled.Should().BeFalse();
        endpoint.DisabledAt.Should().NotBeNull();
        db.OutboundWebhookDeliveries.Single().Status.Should().Be(WebhookDeliveryStatus.DeadLetter);
        bus.Published.OfType<OutboundWebhookAutoDisabledEvent>().Should().ContainSingle();
    }

    /// <summary>Fails the test if the dispatcher ever sends a request through it — proves a skipped delivery
    /// never reaches the transport at all, not merely that its recorded outcome happens to match.</summary>
    private sealed class UnreachableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            throw new InvalidOperationException(
                "Delivery must not be attempted for a disabled endpoint."
            );
    }

    // S099b: a delivery can still be sitting Failed/due-for-retry at the moment its endpoint crosses the
    // auto-disable threshold (e.g. a sibling delivery tipped the counter first). The retry drain must not
    // keep POSTing to an endpoint the auto-disable already turned off — it dead-letters the straggler instead.
    [Fact]
    public async Task AttemptDelivery_dead_letters_a_stale_retry_without_sending_when_the_endpoint_is_disabled()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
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
            .Returns(ci => Task.FromResult(ci.ArgAt<string?>(0) ?? string.Empty));
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new(new UnreachableHandler()));
        OutboundWebhookDispatcher sut = new(
            db,
            protector,
            new OutboundWebhookSigner(),
            template,
            factory,
            new RecordingEventBus(),
            new FakeTimeProvider(Now)
        );

        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.IsEnabled = false;
        endpoint.DisabledAt = Now.UtcDateTime;
        endpoint.DisabledReason = "Too many consecutive delivery failures.";
        await db.SaveChangesAsync();

        OutboundWebhookDelivery delivery = new()
        {
            BroadcasterId = Channel,
            EndpointId = endpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 3,
            Status = WebhookDeliveryStatus.Failed,
            NextRetryAt = Now.UtcDateTime.AddMinutes(-1),
            CreatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync();

        Result<WebhookDeliveryStatus> result = await sut.AttemptDeliveryAsync(delivery);

        result.Value.Should().Be(WebhookDeliveryStatus.DeadLetter);
        db.OutboundWebhookDeliveries.Single().Status.Should().Be(WebhookDeliveryStatus.DeadLetter);
        db.OutboundWebhookDeliveries.Single().NextRetryAt.Should().BeNull();
    }

    [Fact]
    public async Task EnqueueForEvent_skips_an_unsubscribed_endpoint()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build();
        await SeedEndpointAsync(db, subscribed: "other.event");

        IReadOnlyList<OutboundEnqueueResult> results = (
            await sut.EnqueueForEventAsync(
                Channel,
                "test.event",
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        results.Should().BeEmpty();
        db.OutboundWebhookDeliveries.Should().BeEmpty();
    }

    [Fact]
    public async Task EnqueueForEndpoint_delivers_to_the_single_endpoint()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build();
        Guid endpointId = await SeedEndpointAsync(db);

        OutboundEnqueueResult result = (
            await sut.EnqueueForEndpointAsync(
                Channel,
                endpointId,
                "test.event",
                new Dictionary<string, string>(),
                null
            )
        ).Value;

        result.Status.Should().Be(WebhookDeliveryStatus.Delivered);
    }

    /// <summary>Captures the body actually put on the wire, so a test can assert what the receiver gets.</summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }

        public string? ContentType { get; private set; }

        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;
            Body = (request.Content is null) switch
            {
                true => null,
                false => await request.Content.ReadAsStringAsync(cancellationToken),
            };
            ContentType = request.Content?.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    /// <summary>
    /// Builds the dispatcher with the REAL <see cref="WebhookBodyTemplateRenderer"/> and a handler that
    /// captures the outgoing body. The other overload substitutes the renderer, so those tests can never
    /// see whether the real one is wired in or what it emits — the JSON-safety proof has to enter here,
    /// on the path a real delivery takes.
    /// </summary>
    private static (
        OutboundWebhookDispatcher Sut,
        AuthDbContext Db,
        CapturingHandler Handler
    ) BuildWithRealRenderer()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .TryUnprotectAsync(
                Arg.Any<string>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("whsec_secret");
        CapturingHandler handler = new();
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler));
        OutboundWebhookDispatcher sut = new(
            db,
            protector,
            new OutboundWebhookSigner(),
            new WebhookBodyTemplateRenderer(DiscordTemplateTestSupport.CreateResolver()),
            factory,
            new RecordingEventBus(),
            new FakeTimeProvider(Now)
        );
        return (sut, db, handler);
    }

    // The renderer's own tests prove JSON-aware substitution in isolation. This proves it on the path a
    // real webhook takes: a template saved on the endpoint, rendered by the REAL renderer, with the body
    // read back off the outgoing HTTP request. A viewer display name carrying a quote, a backslash, a
    // newline and an emoji must not be able to break the payload the receiver parses.
    [Fact]
    public async Task A_delivered_body_is_valid_JSON_with_a_hostile_viewer_name_escaped()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, CapturingHandler handler) =
            BuildWithRealRenderer();
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.BodyTemplate = """{"who":"{user.name}","nested":{"kind":"raid"}}""";
        await db.SaveChangesAsync();

        const string hostile = "ev\"il\\ \n \U0001F389";
        Dictionary<string, string> variables = new() { ["user.name"] = hostile };

        OutboundEnqueueResult result = (
            await sut.EnqueueForEndpointAsync(Channel, endpointId, "test.event", variables, null)
        ).Value;

        result.Status.Should().Be(WebhookDeliveryStatus.Delivered);
        handler.Body.Should().NotBeNull();

        // Parsing IS the assertion: a corrupted payload throws here rather than merely looking wrong.
        JObject parsed = JObject.Parse(handler.Body!);
        parsed["who"]!.Value<string>().Should().Be(hostile);
        parsed["nested"]!["kind"]!.Value<string>().Should().Be("raid");
    }

    // A JSON-declared template is validated at save time (OutboundWebhookEndpointServiceTests), so this path
    // should be unreachable in practice — but proves the honest fallback if a bad template somehow reaches
    // storage anyway (S-WEBHOOK-JSON-FALLBACK): the delivery fails with a recorded reason instead of silently
    // rendering through the unescaped plain-text path, and no HTTP request is ever sent.
    [Fact]
    public async Task A_stored_JSON_declared_template_that_fails_to_parse_fails_delivery_honestly_without_sending()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, CapturingHandler handler) =
            BuildWithRealRenderer();
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.BodyTemplate = /*lang=json,strict*/
            """{"who" "{user.name}"}"""; // missing colon — bypasses save-time validation by direct seeding
        endpoint.BodyIsJson = true;
        await db.SaveChangesAsync();

        OutboundEnqueueResult result = (
            await sut.EnqueueForEndpointAsync(
                Channel,
                endpointId,
                "test.event",
                new Dictionary<string, string> { ["user.name"] = "Stoney_Eagle" },
                null
            )
        ).Value;

        result.Status.Should().Be(WebhookDeliveryStatus.Failed);
        OutboundWebhookDelivery delivery = await db.OutboundWebhookDeliveries.SingleAsync(d =>
            d.Id == result.DeliveryId
        );
        delivery.Error.Should().Contain("line"); // names the parse position
        delivery.RenderedBody.Should().BeEmpty();
        handler.Body.Should().BeNull(); // never sent — no HTTP request left the process
    }

    // A non-JSON endpoint renders through the plain-text path, so labelling its body "application/json"
    // would be a lie the receiver acts on: it would try to parse plain text as JSON and fail.
    [Fact]
    public async Task A_non_JSON_endpoint_is_not_labelled_as_JSON_to_the_receiver()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, CapturingHandler handler) =
            BuildWithRealRenderer();
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.BodyIsJson = false;
        endpoint.BodyTemplate = "plain body for {user.name}";
        await db.SaveChangesAsync();

        await sut.EnqueueForEndpointAsync(
            Channel,
            endpointId,
            "test.event",
            new Dictionary<string, string> { ["user.name"] = "qtkitte" },
            null
        );

        handler.ContentType.Should().Be("text/plain");
        handler.Body.Should().Be("plain body for qtkitte");
    }

    // S-ADMIN-6a: an admin replay must genuinely re-send — a NEW row, a NEW attempt — never mutate the
    // delivery being replayed. Mutating the old row (as the pre-existing tenant RetryDeliveryAsync did) would
    // erase the original's history the moment it is "retried".
    [Fact]
    public async Task ReplayDelivery_creates_a_new_row_and_leaves_the_original_attempt_untouched()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, RecordingEventBus bus) = Build();
        Guid endpointId = await SeedEndpointAsync(db);

        OutboundWebhookDelivery original = new()
        {
            BroadcasterId = Channel,
            EndpointId = endpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{\"original\":true}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.Failed,
            ResponseCode = 500,
            Error = "Non-success status 500.",
            CreatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(original);
        await db.SaveChangesAsync();

        Result<OutboundWebhookDelivery> result = await sut.ReplayDeliveryAsync(original);

        result.IsSuccess.Should().BeTrue();
        OutboundWebhookDelivery replay = result.Value;
        replay.Id.Should().NotBe(original.Id);
        replay.WebhookMessageId.Should().NotBe(original.WebhookMessageId);
        replay.RenderedBody.Should().Be(original.RenderedBody);
        replay.Attempt.Should().Be(1);
        replay.Status.Should().Be(WebhookDeliveryStatus.Delivered);

        // The original row's own fields — status, response code, error — are exactly as they were.
        OutboundWebhookDelivery originalReloaded = await db.OutboundWebhookDeliveries.SingleAsync(
            d => d.Id == original.Id
        );
        originalReloaded.Status.Should().Be(WebhookDeliveryStatus.Failed);
        originalReloaded.ResponseCode.Should().Be(500);
        originalReloaded.Error.Should().Be("Non-success status 500.");

        db.OutboundWebhookDeliveries.Count().Should().Be(2);
        bus.Published.OfType<OutboundWebhookAttemptedEvent>()
            .Should()
            .ContainSingle(e => e.WebhookMessageId == replay.WebhookMessageId);
    }

    [Fact]
    public async Task ReplayDelivery_is_rejected_when_the_endpoint_has_since_been_deleted()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build();
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.DeletedAt = Now.UtcDateTime;
        await db.SaveChangesAsync();

        OutboundWebhookDelivery original = new()
        {
            BroadcasterId = Channel,
            EndpointId = endpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.Delivered,
            CreatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(original);
        await db.SaveChangesAsync();

        Result<OutboundWebhookDelivery> result = await sut.ReplayDeliveryAsync(original);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        db.OutboundWebhookDeliveries.Count().Should().Be(1); // no new row was appended
    }

    [Fact]
    public async Task ReplayDelivery_is_rejected_when_the_endpoint_is_disabled()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build();
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookEndpoint endpoint = await db.OutboundWebhookEndpoints.FirstAsync(e =>
            e.Id == endpointId
        );
        endpoint.IsEnabled = false;
        endpoint.DisabledAt = Now.UtcDateTime;
        await db.SaveChangesAsync();

        OutboundWebhookDelivery original = new()
        {
            BroadcasterId = Channel,
            EndpointId = endpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.DeadLetter,
            CreatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(original);
        await db.SaveChangesAsync();

        Result<OutboundWebhookDelivery> result = await sut.ReplayDeliveryAsync(original);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("ENDPOINT_DISABLED");
        db.OutboundWebhookDeliveries.Count().Should().Be(1); // no new row was appended
    }

    [Fact]
    public async Task SendTest_sends_one_request_and_stores_it_as_delivered()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, CapturingHandler handler) =
            BuildWithRealRenderer();
        Guid endpointId = await SeedEndpointAsync(db, failureCount: 5);

        Result<OutboundWebhookDelivery> result = await sut.SendTestAsync(Channel, endpointId);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        handler.Requests.Should().Be(1);
        JObject.Parse(handler.Body!)["event.type"]!.Value<string>().Should().Be("webhook.test");
        OutboundWebhookDelivery stored = await db
            .OutboundWebhookDeliveries.AsNoTracking()
            .SingleAsync();
        stored.Status.Should().Be(WebhookDeliveryStatus.Delivered);
        stored.EventType.Should().Be("webhook.test");
        stored.ResponseCode.Should().Be(200);
        db.OutboundWebhookEndpoints.AsNoTracking().Single().ConsecutiveFailureCount.Should().Be(5);
    }

    [Fact]
    public async Task A_failed_test_is_never_retried_and_does_not_count_as_a_failure()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build(
            HttpStatusCode.InternalServerError
        );
        Guid endpointId = await SeedEndpointAsync(db, failureCount: 19);

        Result<OutboundWebhookDelivery> result = await sut.SendTestAsync(Channel, endpointId);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        OutboundWebhookDelivery stored = await db
            .OutboundWebhookDeliveries.AsNoTracking()
            .SingleAsync();
        stored.Status.Should().Be(WebhookDeliveryStatus.Failed);
        stored.ResponseCode.Should().Be(500);
        stored.NextRetryAt.Should().BeNull();
        OutboundWebhookEndpoint endpoint = await db
            .OutboundWebhookEndpoints.AsNoTracking()
            .SingleAsync();
        endpoint.ConsecutiveFailureCount.Should().Be(19);
        endpoint.IsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task SendTest_to_a_host_that_is_not_approved_sends_nothing()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, CapturingHandler handler) =
            BuildWithRealRenderer();
        Guid endpointId = await SeedEndpointAsync(db);
        db.HttpEgressAllowlists.Single().IsEnabled = false;
        await db.SaveChangesAsync();

        Result<OutboundWebhookDelivery> result = await sut.SendTestAsync(Channel, endpointId);

        result.ErrorCode.Should().Be("EGRESS_NOT_ALLOWED");
        handler.Requests.Should().Be(0);
        db.OutboundWebhookDeliveries.Should().BeEmpty();
    }

    // A row that still looks unsent after a 2xx is sent again by the retry drain, so the receiver gets it twice.
    [Fact]
    public async Task A_delivery_that_arrived_stays_delivered_when_the_step_after_it_fails()
    {
        (OutboundWebhookDispatcher sut, AuthDbContext db, _) = Build(throwOnPublish: true);
        Guid endpointId = await SeedEndpointAsync(db);
        OutboundWebhookDelivery delivery = new()
        {
            BroadcasterId = Channel,
            EndpointId = endpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            EventType = "test.event",
            RenderedBody = "{}",
            Attempt = 1,
            Status = WebhookDeliveryStatus.Pending,
            CreatedAt = Now.UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync();

        Func<Task> attempt = () => sut.AttemptDeliveryAsync(delivery);

        await attempt.Should().ThrowAsync<InvalidOperationException>();
        OutboundWebhookDelivery stored = await db
            .OutboundWebhookDeliveries.AsNoTracking()
            .SingleAsync();
        stored.Status.Should().Be(WebhookDeliveryStatus.Delivered);
        stored.NextRetryAt.Should().BeNull();
    }
}
