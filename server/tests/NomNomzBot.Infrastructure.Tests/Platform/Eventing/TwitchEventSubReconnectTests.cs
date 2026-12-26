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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// Proves the reconnect / re-subscribe hardening in <see cref="TwitchEventSubHostedService"/> (the
/// stale-session-409 storm fix). A recording <see cref="IEventSubTransport"/> captures the exact create order
/// and every delete id, and an InMemory <see cref="IApplicationDbContext"/> holds the registry, so every
/// assertion is on an actual consequence — a Twitch call made or skipped, or a persisted registry-row status —
/// never a log line:
/// <list type="bullet">
///   <item>a session welcome deletes the dead session's subscriptions before re-registering;</item>
///   <item>an already-enabled row on the current session is adopted (no duplicate create);</item>
///   <item>a create 409 parks the row <c>pending</c> and a 429 parks it <c>deferred</c> — never a terminal
///   <c>failed</c> — and a deferred row is not re-created on the next pass;</item>
///   <item>a stale-session cleanup racing a create never overwrites the fresh id, and a row that lost its id
///   adopts the live subscription on the current session (on a 409 and in reconcile) instead of re-POSTing
///   it every tick — while a same-key subscription on a dead session or with another condition is never
///   adopted;</item>
///   <item>cost-0 chat topics are subscribed first;</item>
///   <item>reconcile deletes the tenant's stale subscription and reports it in the revoked count;</item>
///   <item>a missing-scope failure holds the topic (no re-POST) until the stored grant set actually
///   contains the scope, and a repeated identical failure journals no new status event — the fixes for
///   the 403 retry storm (~84k no-op journal rows/day);</item>
///   <item>the platform tenant (Guid.Empty) subscribes the bot's whisper inbox once on the bot session with
///   the bot's own id as the condition, and an inbound whisper that resolves to no channel is dispatched
///   attributed to the platform sentinel — while unknown-channel skips and single-account per-channel
///   attribution both stay intact.</item>
/// </list>
/// </summary>
public sealed class TwitchEventSubReconnectTests
{
    private const string TwitchChannelId = "twitch-channel-123";

    internal static (TwitchEventSubHostedService Service, EventSubTestDbContext Db) Build(
        IEventSubTransport transport,
        IEventBus? eventBus = null,
        INotificationDispatcher? dispatcher = null,
        bool scopedContexts = false,
        TimeProvider? clock = null
    )
    {
        // scopedContexts: one context per DI scope over one shared database, so two service paths that run at
        // once (welcome work vs. a subscribe) each track their own copy of a row, as in production.
        string database = $"eventsub-reconnect-{Guid.NewGuid():N}";
        EventSubTestDbContext db = scopedContexts switch
        {
            true => EventSubTestDbContext.Shared(database),
            false => EventSubTestDbContext.New(),
        };

        // By default the context is a single shared instance (singleton): the hosted service opens a fresh DI
        // scope per call, so a per-scope private in-memory context would lose the registry between calls.
        ServiceCollection services = new();
        if (scopedContexts)
            services.AddScoped<IApplicationDbContext>(_ => EventSubTestDbContext.Shared(database));
        else
            services.AddSingleton<IApplicationDbContext>(db);

        return (CreateService(services, transport, eventBus, clock, dispatcher), db);
    }

    /// <summary>The live service over any database that maps the EventSub registry and the connections.</summary>
    internal static TwitchEventSubHostedService CreateService(
        IApplicationDbContext db,
        IEventSubTransport transport,
        IEventBus eventBus,
        TimeProvider clock
    ) => CreateService(new ServiceCollection().AddSingleton(db), transport, eventBus, clock);

    private static TwitchEventSubHostedService CreateService(
        IServiceCollection services,
        IEventSubTransport transport,
        IEventBus? eventBus,
        TimeProvider? clock,
        INotificationDispatcher? dispatcher = null
    )
    {
        ITwitchIdentityResolver resolver = Substitute.For<ITwitchIdentityResolver>();
        resolver
            .GetTwitchChannelIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(TwitchChannelId);

        IPlatformBotReadinessGate gate = Substitute.For<IPlatformBotReadinessGate>();
        gate.IsPlatformBotConfiguredAsync(Arg.Any<CancellationToken>()).Returns(true);

        IEventSubGapBackfillService backfill = Substitute.For<IEventSubGapBackfillService>();
        backfill
            .BackfillGapAsync(
                Arg.Any<Guid>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));

        ServiceProvider provider = services
            .AddScoped<ITwitchIdentityResolver>(_ => resolver)
            .AddScoped<IPlatformBotReadinessGate>(_ => gate)
            .AddScoped<IEventSubGapBackfillService>(_ => backfill)
            .AddScoped<INotificationDispatcher>(_ =>
                dispatcher ?? Substitute.For<INotificationDispatcher>()
            )
            .BuildServiceProvider();

        TwitchEventSubHostedService service = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            transport,
            new EventSubConditionBuilder(),
            eventBus ?? Substitute.For<IEventBus>(),
            clock ?? TimeProvider.System,
            NullLogger<TwitchEventSubHostedService>.Instance
        );
        // These tests drive the registry directly as the live instance; the lease decision is covered by
        // the dormancy and conduit-handover tests.
        service.AssumeLeaseHolderForTests();
        return service;
    }

    [Fact]
    public async Task OnSessionWelcome_deletes_this_owners_dead_session_subs_before_reregister()
    {
        // The bot owner's chat-read row is stranded on the dead session "old"; the fresh welcome is "new". Only
        // the dead-session row must be deleted at Twitch so its (type+condition) 409 key stops blocking the
        // re-create on the new session. Cleanup is registry-driven: it only ever touches our OWN rows for THIS
        // owner, never another owner's live subscription.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "new");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(
            db,
            tenant,
            "channel.chat.message",
            version: "1",
            status: "enabled",
            twitchSubscriptionId: "sub-old",
            sessionId: "old"
        );

        await service.OnSessionWelcomeAsync(
            "new",
            EventSubOwnerKeys.Bot,
            null,
            CancellationToken.None
        );
        await service.WhenWelcomeWorkIdleAsync();

        transport.Deletes.Should().Contain("sub-old");
    }

    [Fact]
    public async Task A_session_reconnect_handoff_deletes_nothing_and_creates_nothing()
    {
        // Twitch migrates a session's subscriptions across a session_reconnect. The owner has welcomed before,
        // so a FRESH welcome here would delete the rows on "old" and re-POST them; the handoff must do neither
        // and only move this owner's rows to the new session id.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "new");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(db, tenant, "channel.follow", "2", "enabled", "sub-follow", sessionId: "old");
        Seed(db, tenant, "channel.cheer", "1", "enabled", "sub-cheer", sessionId: "old");
        // The bot owner's row on its own session "old" is not part of this owner's handoff.
        Seed(db, tenant, "channel.chat.message", "1", "enabled", "sub-chat", sessionId: "old");

        await service.OnSessionWelcomeAsync("old", tenant.ToString(), null, CancellationToken.None);
        await service.WhenWelcomeWorkIdleAsync();
        transport.Deletes.Clear();
        transport.CreatedTypes.Clear();

        await service.OnSessionWelcomeAsync(
            "new",
            tenant.ToString(),
            "old",
            CancellationToken.None
        );
        await service.WhenWelcomeWorkIdleAsync();

        transport.Deletes.Should().BeEmpty();
        transport.CreatedTypes.Should().BeEmpty();
        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.AsNoTracking()
            .OrderBy(r => r.EventType)
            .ToListAsync();
        rows.Select(r => (r.EventType, r.SessionId, r.TwitchSubscriptionId))
            .Should()
            .Equal(
                ("channel.chat.message", "old", "sub-chat"),
                ("channel.cheer", "new", "sub-cheer"),
                ("channel.follow", "new", "sub-follow")
            );
    }

    [Fact]
    public async Task SubscribeAsync_adopts_enabled_row_on_current_session_without_creating()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "sess-current");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(
            db,
            tenant,
            "channel.chat.message",
            version: "1",
            status: "enabled",
            twitchSubscriptionId: "adopted-1",
            sessionId: "sess-current"
        );

        // Bring the handle up so the current session id is "sess-current" (StartAsync returns it).
        await service.ReconnectAsync();

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.chat.message"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("enabled");
        result.Value.TwitchSubscriptionId.Should().Be("adopted-1");
        // The row was live on the current session — no duplicate create hit Twitch.
        transport.CreatedTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task SubscribeAsync_on_409_marks_pending_not_failed()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>("duplicate", TwitchErrorCodes.Conflict)
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        // Pre-parked as "failed" so recovering it to "pending" can only come from the 409 mapping.
        Seed(db, tenant, "channel.follow", version: "2", status: "failed");

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.Conflict);

        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync(s =>
            s.BroadcasterId == tenant
        );
        row.Status.Should().Be("pending");
        row.LastError.Should().Be("duplicate");
        transport.CreatedTypes.Should().ContainSingle(); // the create was attempted
    }

    [Fact]
    public async Task A_channel_suspended_and_unsuspended_gets_its_topics_back_on_the_same_rows()
    {
        // Suspend retires every row (revoked, disabled, soft-deleted). The unique index on (broadcaster,
        // provider, type, version) ignores DeletedAt, so the unsuspend re-subscribe must revive the retired
        // row: inserting a second one violates the index (Postgres 23505) and the channel stays deaf.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "sess-current");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        Seed(db, tenant, "channel.chat.message", "1", "enabled", "sub-chat", "sess-old");
        Seed(db, tenant, "channel.follow", "2", "enabled", "sub-follow", "sess-old");
        Dictionary<string, Guid> idsBefore = db.EventSubSubscriptions.ToDictionary(
            s => s.EventType,
            s => s.Id
        );

        Result suspended = await service.UnsubscribeAllAsync(tenant);
        suspended.IsSuccess.Should().BeTrue();
        db.ChangeTracker.Clear();
        (await db.EventSubSubscriptions.IgnoreQueryFilters().ToListAsync())
            .Should()
            .OnlyContain(s => s.DeletedAt != null && s.Status == "revoked" && !s.Enabled);

        Result<EventSubSubscriptionDto> chat = await service.SubscribeAsync(
            tenant,
            "channel.chat.message"
        );
        Result<EventSubSubscriptionDto> follow = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        chat.IsSuccess.Should().BeTrue(chat.ErrorMessage);
        follow.IsSuccess.Should().BeTrue(follow.ErrorMessage);
        db.ChangeTracker.Clear();
        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .ToListAsync();
        rows.Should().HaveCount(2, "the retired rows are revived, never duplicated");
        rows.Should().OnlyContain(s => s.DeletedAt == null && s.DeletedBy == null && s.Enabled);
        rows.Should().OnlyContain(s => s.Status == "enabled" && s.SessionId == "sess-current");
        rows.ToDictionary(s => s.EventType, s => s.Id).Should().BeEquivalentTo(idsBefore);
        rows.Should()
            .OnlyContain(s =>
                s.TwitchSubscriptionId != "sub-chat" && s.TwitchSubscriptionId != "sub-follow"
            );
        transport.CreatedTypes.Should().BeEquivalentTo("channel.chat.message", "channel.follow");
    }

    [Fact]
    public async Task Stale_cleanup_racing_a_successful_create_keeps_the_new_id_and_session()
    {
        // The production 409 storm: a fresh welcome's stale-session cleanup loads the owner's rows on the dead
        // session, awaits one Helix DELETE per row, and only THEN clears their ids. Meanwhile the reconcile tick
        // re-creates the same topic on the new session and saves the fresh id. The cleanup must never overwrite
        // that fresh binding — otherwise the row sits `pending` with no id while the sub is live at Twitch, and
        // every later create 409s forever. One DbContext per scope, exactly as production runs the two paths.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "new");
        transport.GateDeletes();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(
            transport,
            scopedContexts: true
        );
        Seed(db, tenant, "channel.follow", "2", "enabled", "sub-old", sessionId: "old");

        await service.OnSessionWelcomeAsync("new", tenant.ToString(), null, CancellationToken.None);
        await transport.DeleteStarted.WaitAsync(TimeSpan.FromSeconds(10));

        Result<EventSubSubscriptionDto> created = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);

        transport.ReleaseDeletes();
        await service.WhenWelcomeWorkIdleAsync();

        transport.Deletes.Should().Equal("sub-old");
        EventSubSubscription row = await db
            .EventSubSubscriptions.AsNoTracking()
            .SingleAsync(s => s.BroadcasterId == tenant);
        row.TwitchSubscriptionId.Should().Be(created.Value.TwitchSubscriptionId);
        row.SessionId.Should().Be("new");
        row.Status.Should().Be("enabled");
    }

    [Fact]
    public async Task SubscribeAsync_on_409_adopts_the_matching_live_sub_and_stops_posting()
    {
        // The registry lost the id (the race above) but Twitch still holds the sub on the CURRENT session: a
        // 409 must heal by adopting the live sub, not park the row pending and re-POST it every tick.
        Guid tenant = Guid.CreateVersion7();
        IReadOnlyDictionary<string, string> condition =
            new EventSubConditionBuilder().BuildCondition("channel.follow", TwitchChannelId);
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>("duplicate", TwitchErrorCodes.Conflict),
            list: [Sub("live-1", "channel.follow", "sess-1", "2", condition: condition)],
            startSessionId: "sess-1"
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        Seed(db, tenant, "channel.follow", version: "2", status: "pending");

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TwitchSubscriptionId.Should().Be("live-1");
        EventSubSubscription row = await db
            .EventSubSubscriptions.AsNoTracking()
            .SingleAsync(s => s.BroadcasterId == tenant);
        row.Status.Should().Be("enabled");
        row.TwitchSubscriptionId.Should().Be("live-1");
        row.SessionId.Should().Be("sess-1");
        row.LastError.Should().BeNull();

        // Healed: the next ensure pass adopts the enabled row and never reaches Twitch.
        transport.CreatedTypes.Clear();
        Result next = await service.EnsureSubscribedAsync(tenant, ["channel.follow"]);
        next.IsSuccess.Should().BeTrue(next.ErrorMessage);
        transport.CreatedTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task SubscribeAsync_on_409_without_a_matching_live_sub_stays_pending()
    {
        // A live sub on a DEAD session (Twitch GCs it within a minute) or one with another condition is not
        // ours to adopt: the row keeps the transient-409 behaviour and retries on the next pass.
        Guid tenant = Guid.CreateVersion7();
        IReadOnlyDictionary<string, string> condition =
            new EventSubConditionBuilder().BuildCondition("channel.follow", TwitchChannelId);
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>("duplicate", TwitchErrorCodes.Conflict),
            list:
            [
                Sub("dead-1", "channel.follow", "dead-sess", "2", condition: condition),
                Sub(
                    "other-1",
                    "channel.follow",
                    "sess-1",
                    "2",
                    condition: new Dictionary<string, string>
                    {
                        ["broadcaster_user_id"] = "someone-else",
                        ["moderator_user_id"] = "someone-else",
                    }
                ),
            ],
            startSessionId: "sess-1"
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        Seed(db, tenant, "channel.follow", version: "2", status: "pending");

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.Conflict);
        EventSubSubscription row = await db
            .EventSubSubscriptions.AsNoTracking()
            .SingleAsync(s => s.BroadcasterId == tenant);
        row.Status.Should().Be("pending");
        row.LastError.Should().Be("duplicate");
        row.TwitchSubscriptionId.Should().BeNull();
        row.SessionId.Should().BeNull();
        transport.CreatedTypes.Should().ContainSingle();
    }

    [Fact]
    public async Task ReconcileAsync_adopts_a_live_sub_for_an_id_less_row_instead_of_recreating()
    {
        // The 5-minute tick reconciles before it subscribes. A row that lost its id while its sub is live on
        // the current session must be re-bound from the listing — zero POSTs, no 409.
        Guid tenant = Guid.CreateVersion7();
        IReadOnlyDictionary<string, string> condition =
            new EventSubConditionBuilder().BuildCondition("channel.follow", TwitchChannelId);
        RecordingEventSubTransport transport = new(
            list: [Sub("live-1", "channel.follow", "sess-1", "2", condition: condition)],
            startSessionId: "sess-1"
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        Seed(db, tenant, "channel.follow", version: "2", status: "pending");

        Result<EventSubReconcileReportDto> report = await service.ReconcileAsync(tenant);

        report.IsSuccess.Should().BeTrue(report.ErrorMessage);
        report.Value.Repaired.Should().Be(1);
        report.Value.Created.Should().Be(0);
        transport.CreatedTypes.Should().BeEmpty();
        EventSubSubscription row = await db
            .EventSubSubscriptions.AsNoTracking()
            .SingleAsync(s => s.BroadcasterId == tenant);
        row.Status.Should().Be("enabled");
        row.TwitchSubscriptionId.Should().Be("live-1");
        row.SessionId.Should().Be("sess-1");
    }

    [Fact]
    public async Task SubscribeAsync_on_429_marks_pending_and_retries_next_pass()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "too many requests",
                    TwitchErrorCodes.RateLimited
                )
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Result<EventSubSubscriptionDto> first = await service.SubscribeAsync(
            tenant,
            "channel.cheer"
        );

        // A 429 is a transient burst limit (per-broadcaster sessions removed the permanent cost-cap), so it parks
        // the row "pending" — retryable — not "deferred".
        first.IsFailure.Should().BeTrue();
        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync(s =>
            s.BroadcasterId == tenant
        );
        row.Status.Should().Be("pending");
        transport.CreatedTypes.Should().ContainSingle();

        // The next reconcile pass retries the create (a pending row is never parked).
        await service.SubscribeAsync(tenant, "channel.cheer");
        transport.CreatedTypes.Should().HaveCount(2);
    }

    [Fact]
    public async Task ReconnectAsync_reopens_every_owner_session_not_just_the_bot()
    {
        // S033: a full transport reconnect previously only re-opened the bot's default session
        // (_transport.StartAsync() == EnsureSessionAsync(Bot)) — a broadcaster's OWN session (per
        // twitch-eventsub §3.3, one WS session per token owner) was silently left closed. Prove that with MORE
        // THAN ONE owner already known, ReconnectAsync re-opens EACH one, not only the bot's.
        Guid tenantA = Guid.CreateVersion7();
        Guid tenantB = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");
        SeedChannel(db, tenantA, "shared");

        // Establish sessions for the bot AND two distinct broadcaster owners before the reconnect.
        await service.SubscribeAsync(tenantA, "channel.subscribe"); // broadcaster-owned session for tenantA
        await service.SubscribeAsync(tenantB, "channel.cheer"); // broadcaster-owned session for tenantB
        await service.SubscribeAsync(tenantA, "channel.chat.message"); // bot-owned session
        transport.EnsuredOwners.Clear();

        Result reconnected = await service.ReconnectAsync();

        reconnected.IsSuccess.Should().BeTrue(reconnected.ErrorMessage);
        transport.EnsuredOwners.Should().Contain(EventSubOwnerKeys.Bot);
        transport.EnsuredOwners.Should().Contain(tenantA.ToString());
        transport.EnsuredOwners.Should().Contain(tenantB.ToString());
    }

    [Fact]
    public async Task OnSessionWelcome_reconnect_records_a_correct_per_owner_subscription_count()
    {
        // S033: a single process-wide _activeSubscriptionCount could not tell one tenant's healthy
        // re-registration apart from another's silent failure. Two owners, two different enabled-topic counts —
        // GetOwnerSubscriptionCount must report each owner's OWN count, not a shared/aggregate number.
        Guid tenantA = Guid.CreateVersion7();
        Guid tenantB = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(startSessionId: "sess-1");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        // tenantA: two broadcaster-owned topics. tenantB: one.
        Seed(db, tenantA, "channel.subscribe", version: "1", status: "enabled");
        Seed(db, tenantA, "channel.follow", version: "2", status: "enabled");
        Seed(db, tenantB, "channel.cheer", version: "1", status: "enabled");

        // A first welcome per owner is a no-op re-register (startup reconcile's job); only a RECONNECT welcome
        // (owner already seen) drives ReRegisterOwnerAsync — so welcome each owner twice.
        await service.OnSessionWelcomeAsync("s1", tenantA.ToString(), null, CancellationToken.None);
        await service.OnSessionWelcomeAsync("s1", tenantA.ToString(), null, CancellationToken.None);
        // Drained per owner: this harness shares ONE DbContext, which two owners' queued work would race on.
        await service.WhenWelcomeWorkIdleAsync();
        await service.OnSessionWelcomeAsync("s1", tenantB.ToString(), null, CancellationToken.None);
        await service.OnSessionWelcomeAsync("s1", tenantB.ToString(), null, CancellationToken.None);
        await service.WhenWelcomeWorkIdleAsync();

        service.GetOwnerSubscriptionCount(tenantA.ToString()).Should().Be(2);
        service.GetOwnerSubscriptionCount(tenantB.ToString()).Should().Be(1);
        service.GetOwnerSubscriptionCount("some-owner-never-welcomed").Should().Be(0);
    }

    [Fact]
    public async Task EnsureSubscribedAsync_subscribes_chat_message_first()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, _) = Build(transport);

        // Unordered on purpose, with the cost-0 chat topic in the middle.
        List<string> types = ["channel.follow", "channel.chat.message", "channel.subscribe"];

        Result result = await service.EnsureSubscribedAsync(tenant, types);

        result.IsSuccess.Should().BeTrue();
        transport.CreatedTypes.Should().HaveCount(3);
        transport.CreatedTypes[0].Should().Be("channel.chat.message");
        transport
            .CreatedTypes.IndexOf("channel.chat.message")
            .Should()
            .BeLessThan(transport.CreatedTypes.IndexOf("channel.follow"));
    }

    [Fact]
    public async Task SubscribeAsync_routes_each_topic_to_its_token_owners_session()
    {
        // The whole point of per-broadcaster sessions: a broadcaster-authorized topic must ride THAT
        // broadcaster's own session (Twitch forbids different users' subs on one WS session), while a bot-owned
        // chat-read topic rides the shared bot session. Prove the routing by the owner key each create is
        // ensured against.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");
        SeedChannel(db, tenant, "shared");

        await service.SubscribeAsync(tenant, "channel.subscribe"); // broadcaster-authorized
        await service.SubscribeAsync(tenant, "channel.chat.message"); // bot-owned (chat-read)

        transport.EnsuredOwners.Should().Contain(tenant.ToString());
        transport.EnsuredOwners.Should().Contain(EventSubOwnerKeys.Bot);
    }

    [Fact]
    public async Task ReconcileAsync_deletes_stale_tenant_sub_and_reports_count()
    {
        Guid tenant = Guid.CreateVersion7();
        List<TwitchSubscriptionResult> live =
        [
            Sub("s1", "channel.follow", session: "old", version: "2"),
        ];
        RecordingEventSubTransport transport = new(list: live, startSessionId: "new");
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(
            db,
            tenant,
            "channel.follow",
            version: "2",
            status: "enabled",
            twitchSubscriptionId: "s1",
            sessionId: "old"
        );

        // Current session is "new"; the tenant's live "s1" is stranded on the dead "old" session.
        await service.ReconnectAsync();

        Result<EventSubReconcileReportDto> report = await service.ReconcileAsync(tenant);

        report.IsSuccess.Should().BeTrue();
        report.Value.Revoked.Should().BeGreaterThanOrEqualTo(1);
        transport.Deletes.Should().Contain("s1");
    }

    [Fact]
    public async Task SubscribeAsync_holds_a_scope_blocked_topic_without_rePOSTing()
    {
        // channel.follow previously 403'd on moderator:read:followers and the grant STILL lacks it: the
        // reconcile must not re-POST a guaranteed 403 to Twitch every 5 minutes (the retry storm).
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(db, tenant, "channel.follow", version: "2", status: "failed");
        EventSubSubscription seeded = db.EventSubSubscriptions.Single();
        seeded.LastError = "Missing required scope moderator:read:followers";
        SeedConnection(db, tenant, scopes: ["user:read:email"]);
        db.SaveChanges();

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CreatedTypes.Should().BeEmpty("a still-unsatisfiable topic must not hit Twitch");
    }

    [Fact]
    public async Task SubscribeAsync_retries_a_scope_blocked_topic_once_the_scope_is_granted()
    {
        // The self-heal: the stored grant set is reconciled on every token store/refresh, so the moment the
        // re-grant lands the next reconcile passes the gate and the create proceeds to enabled.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(db, tenant, "channel.follow", version: "2", status: "failed");
        EventSubSubscription seeded = db.EventSubSubscriptions.Single();
        seeded.LastError = "Missing required scope moderator:read:followers";
        SeedConnection(db, tenant, scopes: ["user:read:email", "moderator:read:followers"]);
        db.SaveChanges();

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("enabled");
        transport.CreatedTypes.Should().ContainSingle();
    }

    [Fact]
    public async Task A_403_missing_scope_failure_stores_the_parseable_scope_message()
    {
        // The stored LastError is what the pre-create gate parses on the next pass — it must carry the scope,
        // not just Twitch's generic "request failed" message.
        Guid tenant = Guid.CreateVersion7();
        // TwitchHelixTransport.SafeReadBodyAsync reduces the Twitch error envelope to just its "message" field
        // before ErrorDetail ever reaches the caller — the fake must produce that same plain-text shape, not
        // the raw JSON envelope, or it proves nothing about the real path (this fake used to feed raw JSON,
        // which masked ExtractMissingScope silently returning null against the real transport's output).
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "Twitch request failed (403).",
                    TwitchErrorCodes.TwitchError,
                    "Missing required scope moderator:read:followers"
                )
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedConnection(db, tenant, scopes: ["user:read:email"]);
        db.SaveChanges();

        await service.SubscribeAsync(tenant, "channel.follow");

        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync(s =>
            s.BroadcasterId == tenant
        );
        row.Status.Should().Be("failed");
        row.LastError.Should().Be("Missing required scope moderator:read:followers");

        // And the very next pass is held by the gate — the create is never re-attempted.
        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().ContainSingle();
    }

    [Fact]
    public async Task A_repeated_identical_failure_journals_no_new_status_event()
    {
        // failed→failed with the same error is a no-op fact — publishing it every reconcile was the journal
        // flood. Only the FIRST discovery is a transition worth journaling.
        Guid tenant = Guid.CreateVersion7();
        IEventBus bus = Substitute.For<IEventBus>();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "Twitch request failed (400).",
                    TwitchErrorCodes.TwitchError
                )
        );
        (TwitchEventSubHostedService service, _) = Build(transport, bus);

        await service.SubscribeAsync(tenant, "channel.cheer");
        await service.SubscribeAsync(tenant, "channel.cheer");

        await bus.Received(1)
            .PublishAsync(
                Arg.Any<Domain.Twitch.Events.EventSubSubscriptionStatusChangedEvent>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_403_missing_proper_authorization_failure_is_terminal_and_stores_a_grant_fingerprint()
    {
        // Twitch's OTHER terminal 403 for a create names no scope at all ("subscription missing proper
        // authorization") — it must be classified terminal the same as a named missing scope, not re-POSTed
        // forever because ExtractMissingScope never matches it.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "Twitch request failed (403).",
                    TwitchErrorCodes.TwitchError,
                    "subscription missing proper authorization"
                )
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedConnection(db, tenant, scopes: ["user:read:email"]);
        db.SaveChanges();

        await service.SubscribeAsync(tenant, "channel.follow");

        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync(s =>
            s.BroadcasterId == tenant
        );
        row.Status.Should().Be("failed");
        row.LastError.Should().Contain("subscription missing proper authorization");
        row.LastError.Should().Contain("[grants:");

        // The very next pass is held by the gate — the create is never re-attempted while the grant set
        // (user:read:email only) stays unchanged.
        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().ContainSingle();
    }

    [Fact]
    public async Task SubscribeAsync_retries_an_authorization_blocked_topic_once_the_grant_set_changes()
    {
        // The grant-fingerprint self-heal: an unnamed authorization failure cannot be checked against a single
        // scope, so it is gated on the whole grant set changing — any re-grant (add or remove) is enough.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Seed(db, tenant, "channel.follow", version: "2", status: "failed");
        EventSubSubscription seeded = db.EventSubSubscriptions.Single();
        seeded.LastError = "subscription missing proper authorization [grants:user:read:email]";
        SeedConnection(db, tenant, scopes: ["user:read:email", "moderator:read:followers"]);
        db.SaveChanges();

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            tenant,
            "channel.follow"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("enabled");
        transport.CreatedTypes.Should().ContainSingle();
    }

    private const string AuthorizationRefusal = "subscription missing proper authorization";

    private static Result<TwitchSubscriptionResult> RefuseOnly(
        Func<string, bool> refused,
        EventSubSubscriptionRequest request,
        EventSubTransportHandle handle
    ) =>
        refused(request.EventType) switch
        {
            true => Result.Failure<TwitchSubscriptionResult>(
                "Twitch request failed (403).",
                TwitchErrorCodes.TwitchError,
                AuthorizationRefusal
            ),
            false => Result.Success(
                Sub(
                    $"sub-{request.EventType}-{Guid.NewGuid():N}",
                    request.EventType,
                    handle.SessionId,
                    request.Version
                )
            ),
        };

    [Fact]
    public async Task A_refused_beta_topic_is_attempted_once_across_reconnects_and_never_prompts_the_streamer()
    {
        // Twitch refuses every channel.guest_star_* create (beta, every channel). The loop POSTed it again on
        // every reconnect. It must be tried once, then skipped, while a permitted topic still subscribes on
        // every connect — and the streamer must not be asked to re-grant for an operator-side beta gap.
        Guid tenant = Guid.CreateVersion7();
        IEventBus bus = Substitute.For<IEventBus>();
        RecordingEventSubTransport transport = new(
            onCreate: (request, handle) =>
                RefuseOnly(t => t.StartsWith("channel.guest_star_"), request, handle)
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport, bus);
        SeedConnection(db, tenant, scopes: ["user:read:email", "bits:read"]);

        for (int connect = 0; connect < 3; connect++)
        {
            foreach (
                EventSubSubscription live in db.EventSubSubscriptions.Where(s =>
                    s.Status == "enabled"
                )
            )
            {
                live.Status = "pending";
                live.TwitchSubscriptionId = null;
                live.SessionId = null;
            }
            db.SaveChanges();

            await service.SubscribeAsync(tenant, "channel.guest_star_session.begin");
            await service.SubscribeAsync(tenant, "channel.cheer");
        }

        transport
            .CreatedTypes.Count(t => t == "channel.guest_star_session.begin")
            .Should()
            .Be(1, "a refused beta topic is remembered, not re-POSTed on every connect");
        transport.CreatedTypes.Count(t => t == "channel.cheer").Should().Be(3);
        await bus.DidNotReceive()
            .PublishAsync(
                Arg.Any<Domain.Twitch.Events.TwitchHelixReauthRequiredEvent>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_unknown_grant_set_holds_a_refused_topic_until_the_back_off_ends()
    {
        // No IntegrationConnection row ⇒ the grant set is unknown. A refusal there must still be remembered —
        // re-POSTing it on every reconcile and reconnect is the loop — and tried again only after the back-off.
        Guid tenant = Guid.CreateVersion7();
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        RecordingEventSubTransport transport = new(
            onCreate: (request, handle) => RefuseOnly(_ => true, request, handle)
        );
        (TwitchEventSubHostedService service, _) = Build(transport, clock: clock);

        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().ContainSingle("the refusal is remembered");

        clock.Advance(TimeSpan.FromHours(13));
        await service.SubscribeAsync(tenant, "channel.follow");
        transport
            .CreatedTypes.Should()
            .HaveCount(2, "the 12 hour back-off ended, so it is retried once");
    }

    [Fact]
    public async Task A_refusal_with_unchanged_grants_is_retried_only_after_the_back_off()
    {
        Guid tenant = Guid.CreateVersion7();
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        RecordingEventSubTransport transport = new(
            onCreate: (request, handle) => RefuseOnly(_ => true, request, handle)
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(
            transport,
            clock: clock
        );
        SeedConnection(db, tenant, scopes: ["user:read:email"]);

        await service.SubscribeAsync(tenant, "channel.follow");
        clock.Advance(TimeSpan.FromHours(11));
        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().ContainSingle("11 hours is inside the back-off");

        clock.Advance(TimeSpan.FromHours(2));
        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().HaveCount(2, "13 hours is past the back-off");

        await service.SubscribeAsync(tenant, "channel.follow");
        transport.CreatedTypes.Should().HaveCount(2, "the back-off starts again after the retry");
    }

    [Fact]
    public async Task An_unnamed_refusal_of_a_scope_gated_topic_records_the_scope_it_needs_once()
    {
        // Twitch refuses channel.subscribe with the unnamed "missing proper authorization". The stored grant
        // set lacks channel:read:subscriptions, so the refusal is recorded under that scope: the inbox can then
        // tell the streamer exactly what to grant, once.
        Guid tenant = Guid.CreateVersion7();
        IEventBus bus = Substitute.For<IEventBus>();
        RecordingEventSubTransport transport = new(
            onCreate: (request, handle) => RefuseOnly(_ => true, request, handle)
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport, bus);
        SeedConnection(db, tenant, scopes: ["user:read:email"]);

        await service.SubscribeAsync(tenant, "channel.subscribe");
        await service.SubscribeAsync(tenant, "channel.subscribe");

        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync();
        row.Status.Should().Be("failed");
        row.LastError.Should().Be("Missing required scope channel:read:subscriptions");
        transport.CreatedTypes.Should().ContainSingle();
        await bus.Received(1)
            .PublishAsync(
                Arg.Is<Domain.Twitch.Events.TwitchHelixReauthRequiredEvent>(e =>
                    e.Reason == "missing_scope" && e.MissingScope == "channel:read:subscriptions"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task One_reauth_event_is_published_across_N_welcomes_not_N_for_a_missing_scope_failure()
    {
        // The reconcile-driven re-POST used to publish TwitchHelixReauthRequiredEvent on every welcome that
        // re-hit the same 403 — once per welcome, forever. Only the FIRST discovery is a transition worth
        // publishing.
        Guid tenant = Guid.CreateVersion7();
        IEventBus bus = Substitute.For<IEventBus>();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "Twitch request failed (403).",
                    TwitchErrorCodes.TwitchError,
                    "Missing required scope moderator:read:followers"
                )
        );
        (TwitchEventSubHostedService service, _) = Build(transport, bus);

        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");

        await bus.Received(1)
            .PublishAsync(
                Arg.Any<Domain.Twitch.Events.TwitchHelixReauthRequiredEvent>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task One_reauth_event_is_published_across_N_welcomes_not_N_for_an_authorization_failure()
    {
        Guid tenant = Guid.CreateVersion7();
        IEventBus bus = Substitute.For<IEventBus>();
        RecordingEventSubTransport transport = new(
            onCreate: (_, _) =>
                Result.Failure<TwitchSubscriptionResult>(
                    "Twitch request failed (403).",
                    TwitchErrorCodes.TwitchError,
                    "subscription missing proper authorization"
                )
        );
        (TwitchEventSubHostedService service, _) = Build(transport, bus);

        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");
        await service.SubscribeAsync(tenant, "channel.follow");

        await bus.Received(1)
            .PublishAsync(
                Arg.Any<Domain.Twitch.Events.TwitchHelixReauthRequiredEvent>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SubscribeAsync_platform_tenant_subscribes_the_bot_whisper_inbox_once_on_the_bot_session()
    {
        // user.whisper.message is a PLATFORM-plane topic: tenant Guid.Empty, condition = the bot's own user id,
        // riding the shared bot session. Prove the exact condition that went to Twitch and the persisted
        // platform registry row — this is the subscribe-once replacement for the old per-channel 409 parade.
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            Guid.Empty,
            "user.whisper.message"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("enabled");

        EventSubSubscriptionRequest created = transport
            .CreatedRequests.Should()
            .ContainSingle()
            .Subject;
        created
            .Condition.Should()
            .Equal(new Dictionary<string, string> { ["user_id"] = "bot-999" });
        transport.EnsuredOwners.Should().ContainSingle().Which.Should().Be(EventSubOwnerKeys.Bot);

        EventSubSubscription row = await db.EventSubSubscriptions.SingleAsync();
        row.BroadcasterId.Should().Be(Guid.Empty);
        row.Status.Should().Be("enabled");
    }

    [Fact]
    public async Task SubscribeAsync_platform_tenant_without_a_platform_bot_fails_without_hitting_twitch()
    {
        // No bot identity → nothing to subscribe AS. The per-channel broadcaster-id fallback must not kick in
        // for the platform tenant (there is no broadcaster), and Twitch must not see a malformed create.
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);

        Result<EventSubSubscriptionDto> result = await service.SubscribeAsync(
            Guid.Empty,
            "user.whisper.message"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        transport.CreatedTypes.Should().BeEmpty();
        (await db.EventSubSubscriptions.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task OnNotification_attributes_an_unresolvable_whisper_to_the_platform_sentinel()
    {
        // A dedicated bot's inbound whisper carries only to_user_id = the bot's account, which is not a channel
        // → the resolver misses. The fact must still be journaled/dispatched, attributed to Guid.Empty — never
        // dropped and never guessed onto a first-channel winner.
        INotificationDispatcher dispatcher = Substitute.For<INotificationDispatcher>();
        EventSubNotification? dispatched = null;
        dispatcher
            .DispatchAsync(Arg.Any<EventSubNotification>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                dispatched = call.Arg<EventSubNotification>();
                return Result.Success(
                    new NotificationDispatchResult(Guid.CreateVersion7(), 1, false)
                );
            });
        (TwitchEventSubHostedService service, _) = Build(
            new RecordingEventSubTransport(),
            dispatcher: dispatcher
        );

        using JsonDocument payload = JsonDocument.Parse("""{"to_user_id":"bot-999"}""");
        await service.OnNotificationAsync(
            "msg-1",
            DateTimeOffset.UtcNow,
            "user.whisper.message",
            "1",
            "test-subscription",
            "bot-999",
            payload.RootElement,
            CancellationToken.None
        );

        dispatched.Should().NotBeNull();
        dispatched!.BroadcasterId.Should().Be(Guid.Empty);
        dispatched.SubscriptionType.Should().Be("user.whisper.message");
    }

    [Fact]
    public async Task OnNotification_still_skips_channel_plane_topics_for_unknown_channels()
    {
        // The sentinel is whisper-only: a channel-plane notification for a Twitch id we don't serve stays
        // skipped (it genuinely belongs to no tenant of ours), so the unknown-channel guard is not weakened.
        INotificationDispatcher dispatcher = Substitute.For<INotificationDispatcher>();
        (TwitchEventSubHostedService service, _) = Build(
            new RecordingEventSubTransport(),
            dispatcher: dispatcher
        );

        using JsonDocument payload = JsonDocument.Parse("""{"broadcaster_user_id":"stranger"}""");
        await service.OnNotificationAsync(
            "msg-2",
            DateTimeOffset.UtcNow,
            "channel.follow",
            "2",
            "test-subscription",
            "stranger",
            payload.RootElement,
            CancellationToken.None
        );

        await dispatcher
            .DidNotReceive()
            .DispatchAsync(Arg.Any<EventSubNotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnNotification_keeps_per_channel_attribution_when_the_whisper_recipient_is_a_channel()
    {
        // Single-account self-host: the bot IS the streamer, so the recipient resolves to that channel and the
        // whisper stays channel-attributed — the sentinel only catches the genuinely unresolvable case.
        Guid tenant = Guid.CreateVersion7();
        INotificationDispatcher dispatcher = Substitute.For<INotificationDispatcher>();
        EventSubNotification? dispatched = null;
        dispatcher
            .DispatchAsync(Arg.Any<EventSubNotification>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                dispatched = call.Arg<EventSubNotification>();
                return Result.Success(
                    new NotificationDispatchResult(Guid.CreateVersion7(), 1, false)
                );
            });
        EventSubTestDbContext db = EventSubTestDbContext.New();
        ITwitchIdentityResolver resolver = Substitute.For<ITwitchIdentityResolver>();
        resolver.GetBroadcasterIdAsync("streamer-1", Arg.Any<CancellationToken>()).Returns(tenant);
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(db)
            .AddScoped<ITwitchIdentityResolver>(_ => resolver)
            .AddScoped<INotificationDispatcher>(_ => dispatcher)
            .BuildServiceProvider();
        TwitchEventSubHostedService service = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new RecordingEventSubTransport(),
            new EventSubConditionBuilder(),
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            NullLogger<TwitchEventSubHostedService>.Instance
        );

        using JsonDocument payload = JsonDocument.Parse("""{"to_user_id":"streamer-1"}""");
        await service.OnNotificationAsync(
            "msg-3",
            DateTimeOffset.UtcNow,
            "user.whisper.message",
            "1",
            "test-subscription",
            "streamer-1",
            payload.RootElement,
            CancellationToken.None
        );

        dispatched.Should().NotBeNull();
        dispatched!.BroadcasterId.Should().Be(tenant);
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    internal static void SeedPlatformBot(EventSubTestDbContext db, string botTwitchUserId)
    {
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = null,
                Provider = "twitch_bot",
                ProviderAccountId = botTwitchUserId,
                Status = "connected",
                Scopes = ["user:read:whispers"],
            }
        );
        db.SaveChanges();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("streamer")]
    public async Task Chat_is_read_by_the_streamer_until_the_shared_bot_is_picked(string? botChoice)
    {
        // A chat subscription in the shared bot's name puts that bot in the channel's viewer list.
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");
        SeedChannel(db, tenant, botChoice);

        await service.SubscribeAsync(tenant, "channel.chat.message");

        EventSubSubscriptionRequest created = transport
            .CreatedRequests.Should()
            .ContainSingle()
            .Subject;
        created.Condition["user_id"].Should().Be(TwitchChannelId);
        created.UserAccessTokenOwner.Should().Be(EventSubTokenOwnerKind.Broadcaster);
        transport.EnsuredOwners.Should().Equal(tenant.ToString());
    }

    [Fact]
    public async Task The_picked_shared_bot_reads_the_chat()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");
        SeedChannel(db, tenant, "shared");

        await service.SubscribeAsync(tenant, "channel.chat.message");

        EventSubSubscriptionRequest created = transport
            .CreatedRequests.Should()
            .ContainSingle()
            .Subject;
        created.Condition["user_id"].Should().Be("bot-999");
        created.UserAccessTokenOwner.Should().Be(EventSubTokenOwnerKind.Bot);
        transport.EnsuredOwners.Should().Equal(EventSubOwnerKeys.Bot);
    }

    [Fact]
    public async Task Taking_the_shared_bot_out_ends_its_reading_and_the_streamer_reads_on()
    {
        Guid tenant = Guid.CreateVersion7();
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = Build(transport);
        SeedPlatformBot(db, botTwitchUserId: "bot-999");
        Channel channel = SeedChannel(db, tenant, "shared");
        await service.SubscribeAsync(tenant, "channel.chat.message");
        string botSubscription = db.EventSubSubscriptions.Single().TwitchSubscriptionId!;

        channel.BotChoice = "streamer";
        await db.SaveChangesAsync();
        await service.SubscribeAsync(tenant, "channel.chat.message");

        // Deleted with the bot's own token: Twitch answers another user's token with "not found".
        transport.Deletes.Should().Equal(botSubscription);
        transport.DeleteOwners.Should().Equal((Guid?)null);
        transport.CreatedRequests.Should().HaveCount(2);
        transport.CreatedRequests[1].Condition["user_id"].Should().Be(TwitchChannelId);
    }

    internal static Channel SeedChannel(EventSubTestDbContext db, Guid tenant, string? botChoice)
    {
        Channel channel = new()
        {
            Id = tenant,
            OwnerUserId = Guid.CreateVersion7(),
            TwitchChannelId = $"channel-{tenant:N}",
            Name = "streamer",
            NameNormalized = "streamer",
            IsOnboarded = true,
            BotChoice = botChoice,
        };
        db.Channels.Add(channel);
        db.SaveChanges();
        return channel;
    }

    internal static void SeedConnection(
        EventSubTestDbContext db,
        Guid tenant,
        IReadOnlyList<string> scopes
    )
    {
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = tenant,
                Provider = "twitch",
                Status = "connected",
                Scopes = [.. scopes],
            }
        );
        db.SaveChanges();
    }

    private static TwitchSubscriptionResult Sub(
        string id,
        string type,
        string? session = null,
        string version = "1",
        string status = "enabled",
        IReadOnlyDictionary<string, string>? condition = null
    ) =>
        new()
        {
            TwitchSubscriptionId = id,
            Type = type,
            Version = version,
            Status = status,
            Cost = 0,
            SessionId = session,
            Condition = condition,
        };

    private static void Seed(
        EventSubTestDbContext db,
        Guid tenant,
        string eventType,
        string version,
        string status,
        string? twitchSubscriptionId = null,
        string? sessionId = null,
        bool enabled = true
    )
    {
        EventSubSubscription row = new()
        {
            BroadcasterId = tenant,
            Provider = "twitch",
            EventType = eventType,
            Version = version,
            Transport = "websocket",
            Status = status,
            Enabled = enabled,
            TwitchSubscriptionId = twitchSubscriptionId,
            SessionId = sessionId,
            CreatedAt = DateTime.UtcNow,
        };
        db.EventSubSubscriptions.Add(row);
        db.SaveChanges();
    }

    /// <summary>
    /// A hand-written <see cref="IEventSubTransport"/> that records the ordered create types and every delete id,
    /// and replays a configured create outcome + subscription list — so a test asserts on the actual wire calls
    /// (created / adopted / deleted), fully deterministic and with no network.
    /// </summary>
    internal sealed class RecordingEventSubTransport(
        Func<
            EventSubSubscriptionRequest,
            EventSubTransportHandle,
            Result<TwitchSubscriptionResult>
        >? onCreate = null,
        IReadOnlyList<TwitchSubscriptionResult>? list = null,
        string startSessionId = "sess-1"
    ) : IEventSubTransport
    {
        public EventSubTransportKind Kind => EventSubTransportKind.WebSocket;

        /// <summary>Every create's event type, in issue order (proves the cost-0-first ordering).</summary>
        public List<string> CreatedTypes { get; } = [];

        /// <summary>Every create request verbatim (proves the exact condition that went to Twitch).</summary>
        public List<EventSubSubscriptionRequest> CreatedRequests { get; } = [];

        /// <summary>Every subscription id passed to delete (proves stale-session cleanup / reconcile pruning).</summary>
        public List<string> Deletes { get; } = [];

        /// <summary>
        /// The owner passed alongside each delete, in the same order as <see cref="Deletes"/>. Twitch scopes
        /// DELETE to the calling token's user, so a broadcaster-owned subscription deleted as the bot 404s
        /// instead of deleting — recording the owner is what lets a test see that.
        /// </summary>
        public List<Guid?> DeleteOwners { get; } = [];

        /// <summary>Every owner key a create was routed to, in issue order (proves per-owner session routing).</summary>
        public List<string> EnsuredOwners { get; } = [];

        // Distinct from EnsuredOwners (an ORDERED log a test may .Clear() to isolate a later phase): this is the
        // durable "every owner ever ensured" set ITwitchEventSubService.ReconnectAsync reads via KnownOwnerKeys,
        // and it must survive a log clear the same way the real transport's session dictionary does.
        private readonly HashSet<string> _knownOwners = [];

        public IReadOnlyCollection<string> KnownOwnerKeys => _knownOwners;

        private readonly TaskCompletionSource _deleteStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private readonly TaskCompletionSource _deleteRelease = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private bool _gateDeletes;

        /// <summary>Completes when the first delete reaches the transport (the caller is now parked in it).</summary>
        public Task DeleteStarted => _deleteStarted.Task;

        /// <summary>Holds every delete open until <see cref="ReleaseDeletes"/>, modelling a slow Helix DELETE.</summary>
        public void GateDeletes() => _gateDeletes = true;

        public void ReleaseDeletes() => _deleteRelease.TrySetResult();

        public Task<Result<EventSubTransportHandle>> StartAsync(CancellationToken ct = default) =>
            Task.FromResult(
                Result.Success(
                    new EventSubTransportHandle { Kind = Kind, SessionId = startSessionId }
                )
            );

        public Task<Result<EventSubTransportHandle>> EnsureSessionAsync(
            string ownerKey,
            CancellationToken ct = default
        )
        {
            EnsuredOwners.Add(ownerKey);
            _knownOwners.Add(ownerKey);
            return Task.FromResult(
                Result.Success(
                    new EventSubTransportHandle { Kind = Kind, SessionId = startSessionId }
                )
            );
        }

        public string? CurrentSessionId(string ownerKey) => startSessionId;

        public Task<Result<TwitchSubscriptionResult>> CreateSubscriptionAsync(
            EventSubSubscriptionRequest request,
            EventSubTransportHandle handle,
            CancellationToken ct = default
        )
        {
            CreatedTypes.Add(request.EventType);
            CreatedRequests.Add(request);
            Result<TwitchSubscriptionResult> result = (onCreate is not null) switch
            {
                true => onCreate(request, handle),
                false => DefaultCreate(request, handle),
            };
            return Task.FromResult(result);
        }

        public async Task<Result> DeleteSubscriptionAsync(
            string twitchSubscriptionId,
            Guid? ownerBroadcasterId = null,
            CancellationToken ct = default
        )
        {
            Deletes.Add(twitchSubscriptionId);
            DeleteOwners.Add(ownerBroadcasterId);
            _deleteStarted.TrySetResult();
            if (_gateDeletes)
                await _deleteRelease.Task.WaitAsync(ct);
            return Result.Success();
        }

        public Task<Result> DeleteConduitSubscriptionAsync(
            string twitchSubscriptionId,
            CancellationToken ct = default
        )
        {
            Deletes.Add(twitchSubscriptionId);
            DeleteOwners.Add(null);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<TwitchSubscriptionResult?>> GetSubscriptionAsync(
            string twitchSubscriptionId,
            Guid? ownerBroadcasterId = null,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                Result.Success(
                    (list ?? []).FirstOrDefault(s => s.TwitchSubscriptionId == twitchSubscriptionId)
                )
            );

        public Task<Result<TwitchSubscriptionResult?>> GetConduitSubscriptionAsync(
            string twitchSubscriptionId,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success<TwitchSubscriptionResult?>(null));

        public Task<Result<IReadOnlyList<TwitchSubscriptionResult>>> ListSubscriptionsAsync(
            Guid broadcasterId,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success(list ?? []));

        public Task<Result<IReadOnlyList<TwitchSubscriptionResult>>> ListConduitSubscriptionsAsync(
            string twitchUserId,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success<IReadOnlyList<TwitchSubscriptionResult>>([]));

        public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;

        private static Result<TwitchSubscriptionResult> DefaultCreate(
            EventSubSubscriptionRequest request,
            EventSubTransportHandle handle
        ) =>
            Result.Success(
                new TwitchSubscriptionResult
                {
                    TwitchSubscriptionId = $"tw-{Guid.NewGuid():N}",
                    Type = request.EventType,
                    Version = request.Version,
                    Status = "enabled",
                    Cost = 0,
                    SessionId = handle.SessionId ?? "sess-1",
                }
            );
    }
}
