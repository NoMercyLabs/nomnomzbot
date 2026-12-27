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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// Proves the Kick webhook translation onto the ONE substrate. Chat: a verified
/// <c>chat.message.sent</c> resolves the kick-provider tenant and publishes the canonical
/// <see cref="ChatMessageReceivedEvent"/> with the exact identity, role flags, and provider key; a
/// redelivered id publishes nothing; unknown broadcasters and malformed bodies are skipped, never
/// thrown. Community/monetization: follows, subs (new/renewal/gifts), reward-redemption updates,
/// moderation bans/timeouts, and kicks gifts publish the SAME canonical domain events their Twitch
/// EventSub twins do. Livestream: status stamps the tenant's <c>IsLive</c> (+ title) behind
/// <c>platformsLive</c>; metadata rides the canonical <see cref="ChannelUpdatedEvent"/>. An event type
/// without a consumer is a silent no-op.
/// </summary>
public sealed class KickWebhookIngestTests
{
    private static readonly Guid Tenant = Guid.Parse("0192d000-0000-7000-8000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("0192d000-0000-7000-8000-0000000000a9");

    private const string Broadcaster = """
        { "user_id": 12345, "username": "StreamerGal", "channel_slug": "streamergal" }
        """;

    private const string ChatBody = $$"""
        {
          "message_id": "kick-msg-1",
          "broadcaster": {{Broadcaster}},
          "sender": {
            "user_id": 678,
            "username": "ChatterBoi",
            "channel_slug": "chatterboi",
            "identity": { "username_color": "#FF0000", "badges": [ { "text": "Moderator", "type": "moderator" }, { "text": "Sub", "type": "subscriber", "count": 3 } ] }
          },
          "content": "hello kick [emote:37226:EZ]",
          "emotes": [ { "emote_id": "37226", "positions": [ { "s": 11, "e": 26 } ] } ],
          "created_at": "2026-07-11T12:34:56Z"
        }
        """;

    /// <param name="databaseName">
    /// Pass the SAME name to two <see cref="Build"/> calls to put both ingests on ONE shared store — the test
    /// analogue of two processes (a blue/green deploy overlap, or two instances behind a load balancer) racing
    /// the same Kick redelivery. Omit it and each test gets its own isolated database, as before.
    /// </param>
    private static (KickWebhookIngest Ingest, AuthDbContext Db, RecordingEventBus Bus) Build(
        IBotSelfEchoGuard? guard = null,
        string? databaseName = null,
        bool throwOnPublish = false,
        NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry? registry = null,
        TimeProvider? clock = null
    )
    {
        AuthDbContext db = (databaseName is null) switch
        {
            true => AuthTestBuilder.NewContext(),
            false => AuthTestBuilder.NewContext(databaseName),
        };
        // A second ingest on the same store must not re-seed the channel the first one already wrote.
        if (db.Channels.Any(c => c.Id == Tenant))
        {
            RecordingEventBus existingBus = new() { ThrowOnPublish = throwOnPublish };
            return (BuildIngest(db, existingBus, guard, registry, clock), db, existingBus);
        }
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Kick,
                ExternalChannelId = "12345",
                Name = "streamergal",
                NameNormalized = "streamergal",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.SaveChanges();

        RecordingEventBus bus = new() { ThrowOnPublish = throwOnPublish };
        return (BuildIngest(db, bus, guard, registry, clock), db, bus);
    }

    private static KickWebhookIngest BuildIngest(
        AuthDbContext db,
        RecordingEventBus bus,
        IBotSelfEchoGuard? guard,
        NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry? registry = null,
        TimeProvider? clock = null
    ) =>
        new(
            db,
            bus,
            registry ?? Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            clock ?? TimeProvider.System,
            NullLogger<KickWebhookIngest>.Instance,
            new(
                new(TimeProvider.System),
                guard ?? Substitute.For<IBotSelfEchoGuard>(),
                Substitute.For<IBotIdentityCacheInvalidation>(),
                db
            ),
            Platform.Eventing.Translators.PassThroughChatColors.Create()
        );

    /// <summary>The real guard's database with this suite's channel; its own Kick account is 12345.</summary>
    private static SelfEchoGuardDatabase GuardDatabase()
    {
        SelfEchoGuardDatabase guards = new();
        guards.AddChannel(Tenant, AuthEnums.Platform.Kick, "12345");
        return guards;
    }

    // ─── chat.message.sent ───────────────────────────────────────────────────

    [Fact]
    public async Task A_chat_message_publishes_the_canonical_event_with_kick_identity_and_roles()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.BroadcasterId.Should().Be(Tenant);
        published.Provider.Should().Be(AuthEnums.Platform.Kick);
        published.MessageId.Should().Be("kick-msg-1");
        published.UserId.Should().Be("678");
        published.UserDisplayName.Should().Be("ChatterBoi");
        published.UserLogin.Should().Be("chatterboi", "the channel slug is the stable handle");
        published.Message.Should().Be("hello kick [emote:37226:EZ]");
        published.OccurredAt.Should().Be(DateTimeOffset.Parse("2026-07-11T12:34:56Z"));
    }

    [Fact]
    public async Task A_kick_identity_username_color_comes_through_as_the_chat_line_color()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.ColorHex.Should().Be("#FF0000");
    }

    [Fact]
    public async Task A_chat_message_with_an_inline_emote_splits_into_text_and_emote_fragments()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published
            .Fragments.Should()
            .SatisfyRespectively(
                text =>
                {
                    text.Type.Should().Be("text");
                    text.Text.Should().Be("hello kick ");
                },
                emote =>
                {
                    emote.Type.Should().Be("emote");
                    emote.Text.Should().Be("[emote:37226:EZ]");
                    emote.EmoteId.Should().Be("37226");
                }
            );
    }

    [Fact]
    public async Task A_chat_message_with_no_emotes_degrades_to_one_flat_text_fragment()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "message_id": "kick-msg-plain",
              "broadcaster": {{Broadcaster}},
              "sender": { "user_id": 678, "username": "ChatterBoi", "channel_slug": "chatterboi" },
              "content": "just plain text",
              "created_at": "2026-07-11T12:34:56Z"
            }
            """;

        await ingest.HandleAsync("chat.message.sent", body);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Single();
        published.Fragments.Should().ContainSingle();
        published.Fragments[0].Type.Should().Be("text");
        published.Fragments[0].Text.Should().Be("just plain text");
    }

    // ─── S009 — the bot cannot trigger itself ─────────────────────────────────

    [Fact]
    public async Task A_dedicated_bot_accounts_line_is_published_only_as_a_bot_line()
    {
        using SelfEchoGuardDatabase guards = GuardDatabase();
        // the SAME sender id ChatBody carries, on Kick — the connected dedicated bot's identity.
        guards.AddKickBotConnection(Tenant, "678");
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build(guards.Guard);

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty("the connected bot's own line must never re-enter as a fresh trigger");
        bus.Published.OfType<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.Line.UserId.Should()
            .Be("678");
    }

    [Fact]
    public async Task A_bot_line_on_another_platform_does_not_suppress_this_kick_line()
    {
        // The bot account's sender id "678" is registered as a TWITCH bot, not a Kick one — the guard must
        // key its identity match on (provider, senderId) together, never senderId alone, or a numeric-id
        // collision across platforms would cross-amplify the suppression.
        using SelfEchoGuardDatabase guards = GuardDatabase();
        guards.AddSharedBot(AuthEnums.Platform.Twitch, "678");
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build(guards.Guard);
        await ingest.HandleAsync("chat.message.sent", ChatBody);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle("a Twitch-registered bot identity must not suppress a Kick chatter");
    }

    [Fact]
    public async Task A_viewers_marked_line_arrives_as_typed_as_a_normal_chat_message()
    {
        using SelfEchoGuardDatabase guards = GuardDatabase();
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build(guards.Guard);

        await ingest.HandleAsync(
            "chat.message.sent",
            $$"""
            {
              "message_id": "kick-msg-marked",
              "broadcaster": {{Broadcaster}},
              "sender": { "user_id": 678, "username": "ChatterBoi", "channel_slug": "chatterboi" },
              "content": "{{BotEmittedLine.Marker}}!cmd",
              "created_at": "2026-07-11T12:34:56Z"
            }
            """
        );

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle("the mark means nothing from an account the bot never sends from")
            .Which.Message.Should()
            .Be(BotEmittedLine.Marker + "!cmd", "the spam check needs to see the hidden character");
        bus.Published.OfType<BotChatLineReceivedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Self_host_owner_typing_a_command_is_honoured_with_no_dedicated_bot_connected()
    {
        // D5: before a dedicated bot is connected the bot types as the streamer's OWN account, so the
        // owner's real human line — sender id equals the broadcaster's own kick id — must still publish.
        using SelfEchoGuardDatabase guards = GuardDatabase();
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build(guards.Guard);
        const string ownerChatBody = """
            {
              "message_id": "kick-msg-owner",
              "broadcaster": { "user_id": 12345, "username": "StreamerGal", "channel_slug": "streamergal" },
              "sender": {
                "user_id": 12345,
                "username": "StreamerGal",
                "channel_slug": "streamergal",
                "identity": { "username_color": "#FF0000", "badges": [] }
              },
              "content": "!cmd",
              "created_at": "2026-07-11T12:35:00Z"
            }
            """;

        await ingest.HandleAsync("chat.message.sent", ownerChatBody);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle("a self-host streamer typing a command themselves is a real trigger")
            .Which.Message.Should()
            .Be("!cmd");
    }

    [Fact]
    public async Task A_marked_line_on_the_self_hosted_owner_account_does_not_retrigger()
    {
        // Same account as above, but this time the line carries the bot-emitted marker (as a bot-sent
        // reply would) — on the owner's own account the marker tells the two apart, with no dedicated bot.
        using SelfEchoGuardDatabase guards = GuardDatabase();
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build(guards.Guard);
        string ownerChatBody = $$"""
            {
              "message_id": "kick-msg-owner-echo",
              "broadcaster": { "user_id": 12345, "username": "StreamerGal", "channel_slug": "streamergal" },
              "sender": {
                "user_id": 12345,
                "username": "StreamerGal",
                "channel_slug": "streamergal",
                "identity": { "username_color": "#FF0000", "badges": [] }
              },
              "content": "{{BotEmittedLine.Marker}}Try !cmd again",
              "created_at": "2026-07-11T12:36:00Z"
            }
            """;

        await ingest.HandleAsync("chat.message.sent", ownerChatBody);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty(
                "the marker identifies this as the bot's own emitted line, not a human command"
            );
    }

    /// <summary>
    /// S009b round trip: a line sent through the REAL router → real <see cref="KickChatPlatform"/> seam
    /// carries the marker on the wire, and feeding that EXACT captured text back through the real
    /// <see cref="KickWebhookIngest"/> (self-host: sender id = the owner's own kick id, no dedicated bot)
    /// is suppressed — proving the send path and the ingest path agree on the marker, not two unrelated
    /// assertions each trusting a hardcoded literal.
    /// </summary>
    [Fact]
    public async Task A_line_the_router_actually_sent_does_not_retrigger_on_kicks_own_ingest()
    {
        using SelfEchoGuardDatabase guards = GuardDatabase();
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build(guards.Guard);
        db.Channels.Single(channel => channel.Id == Tenant).BotChoice = AuthEnums
            .BotChoice
            .Streamer;
        db.SaveChanges();

        IKickAccessTokenProvider tokens = Substitute.For<IKickAccessTokenProvider>();
        tokens
            .GetAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(new KickAccess("kick-bearer-1", 12345));
        IKickApiClient client = Substitute.For<IKickApiClient>();
        string capturedMessage = null!;
        client
            .SendMessageAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                KickChatSender.Account,
                Arg.Do<string>(m => capturedMessage = m),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("m-echo"));
        KickChatPlatform platform = new(
            tokens,
            client,
            db,
            Substitute.For<IBotChatSendRefusalReporter>(),
            new(TimeProvider.System),
            new BotModerationMarks(TimeProvider.System),
            Substitute.For<ICurrentUserService>(),
            NullLogger<KickChatPlatform>.Instance
        );
        ChatPlatformRouter router = new(
            [platform],
            db,
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [],
            NullLogger<ChatPlatformRouter>.Instance
        );

        bool sent = await router.SendMessageAsync(Tenant, "Try !cmd again");
        sent.Should().BeTrue();

        capturedMessage
            .Should()
            .StartWith(
                BotEmittedLine.Marker,
                "the router must stamp every line before Kick sends it"
            );

        string echoedBody = $$"""
            {
              "message_id": "kick-msg-echo",
              "broadcaster": { "user_id": 12345, "username": "StreamerGal", "channel_slug": "streamergal" },
              "sender": {
                "user_id": 12345,
                "username": "StreamerGal",
                "channel_slug": "streamergal",
                "identity": { "username_color": "#FF0000", "badges": [] }
              },
              "content": {{System.Text.Json.JsonSerializer.Serialize(capturedMessage)}},
              "created_at": "2026-07-11T12:38:00Z"
            }
            """;

        await ingest.HandleAsync("chat.message.sent", echoedBody);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty(
                "the exact line KickChatPlatform sent must not retrigger on Kick's own ingest, self-host, no dedicated bot"
            );
        ChatMessageReceivedEvent line = bus
            .Published.OfType<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject.Line;
        line.MessageId.Should().Be("kick-msg-echo");
        line.Message.Should().Be("Try !cmd again");
        line.Fragments.Should().ContainSingle().Which.Text.Should().Be("Try !cmd again");
    }

    [Fact]
    public async Task A_chat_message_carries_the_moderator_and_subscriber_role_flags_from_badges()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.IsModerator.Should().BeTrue("the moderator badge is present");
        published.IsSubscriber.Should().BeTrue("the subscriber badge is present");
        published.IsBroadcaster.Should().BeFalse();
        published.IsVip.Should().BeFalse();
    }

    [Fact]
    public async Task A_chat_message_wears_its_kick_badges_as_kick_badge_sets()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        ChatMessageReceivedEvent published = bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published
            .Badges.Select(b => b.SetId)
            .Should()
            .Equal(PlatformChatBadges.KickModerator, PlatformChatBadges.KickSubscriber);
        published.Badges[1].Info.Should().Be("3", "Kick sends the subscribed months as count");
    }

    [Fact]
    public async Task The_broadcasters_own_message_flags_is_broadcaster_by_identity_match()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = ChatBody.Replace("\"user_id\": 678", "\"user_id\": 12345");

        await ingest.HandleAsync("chat.message.sent", body);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Single()
            .IsBroadcaster.Should()
            .BeTrue("sender.user_id equals broadcaster.user_id");
    }

    [Fact]
    public async Task An_unknown_broadcaster_is_skipped()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = ChatBody.Replace("12345", "99999");

        await ingest.HandleAsync("chat.message.sent", body);

        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task A_redelivered_message_id_publishes_nothing()
    {
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build();
        db.ChatMessages.Add(
            new()
            {
                Id = "kick-msg-1",
                BroadcasterId = Tenant,
                UserId = "678",
                Username = "chatterboi",
                DisplayName = "ChatterBoi",
                UserType = "viewer",
                Message = "hello kick [emote:37226:EZ]",
            }
        );
        db.SaveChanges();

        await ingest.HandleAsync("chat.message.sent", ChatBody);

        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task A_malformed_body_is_swallowed_not_thrown()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("chat.message.sent", "not json at all");
        await ingest.HandleAsync("chat.message.sent", """{"message_id":"x"}""");
        await ingest.HandleAsync("channel.followed", "not json at all");
        await ingest.HandleAsync("kicks.gifted", """{"gift":{"amount":5}}""");

        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task An_event_type_without_a_consumer_is_a_silent_no_op()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("some.future.event", """{"anything":true}""");

        bus.Published.Should().BeEmpty();
    }

    // ─── livestream.status.updated — Kick's live tracker behind platformsLive ───

    private const string LiveBody = $$"""
        {
          "broadcaster": {{Broadcaster}},
          "is_live": true,
          "title": "Bird up!",
          "started_at": "2026-07-16T09:00:00Z",
          "ended_at": null
        }
        """;

    [Fact]
    public async Task A_livestream_going_live_stamps_the_tenant_live_with_its_title()
    {
        (KickWebhookIngest ingest, AuthDbContext db, _) = Build();

        await ingest.HandleAsync("livestream.status.updated", LiveBody);

        Channel tenant = db.Channels.Single(c => c.Id == Tenant);
        tenant.IsLive.Should().BeTrue();
        tenant.Title.Should().Be("Bird up!");
    }

    [Fact]
    public async Task A_livestream_ending_clears_the_tenant_live_flag()
    {
        (KickWebhookIngest ingest, AuthDbContext db, _) = Build();
        db.Channels.Single(c => c.Id == Tenant).IsLive = true;
        db.SaveChanges();
        string body = LiveBody
            .Replace("\"is_live\": true", "\"is_live\": false")
            .Replace("\"ended_at\": null", "\"ended_at\": \"2026-07-16T11:00:00Z\"");

        await ingest.HandleAsync("livestream.status.updated", body);

        db.Channels.Single(c => c.Id == Tenant).IsLive.Should().BeFalse();
    }

    [Fact]
    public async Task A_livestream_going_live_publishes_the_SAME_canonical_online_event_twitch_publishes()
    {
        // S027: without this, no live alert fires, no Discord go-live, no stream session starts, and
        // ChannelRegistry never marks the channel live for a Kick-only streamer — the exact gap this
        // slice closes, proven on the emitted event, not merely on Channel.IsLive.
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("livestream.status.updated", LiveBody);

        ChannelOnlineEvent online = bus
            .Published.OfType<ChannelOnlineEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        online.BroadcasterId.Should().Be(Tenant);
        online.BroadcasterDisplayName.Should().Be("StreamerGal");
        online.StreamTitle.Should().Be("Bird up!");
    }

    [Fact]
    public async Task A_livestream_ending_publishes_the_canonical_offline_event()
    {
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build();
        db.Channels.Single(c => c.Id == Tenant).IsLive = true;
        db.SaveChanges();
        string body = LiveBody
            .Replace("\"is_live\": true", "\"is_live\": false")
            .Replace("\"ended_at\": null", "\"ended_at\": \"2026-07-16T11:00:00Z\"");

        await ingest.HandleAsync("livestream.status.updated", body);

        ChannelOfflineEvent offline = bus
            .Published.OfType<ChannelOfflineEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        offline.BroadcasterId.Should().Be(Tenant);
        bus.Published.OfType<ChannelOnlineEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_livestream_ending_publishes_the_real_duration_since_the_channel_went_live()
    {
        NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry registry =
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>();
        registry
            .Get(Tenant)
            .Returns(
                new NomNomzBot.Domain.Platform.Interfaces.ChannelContext
                {
                    BroadcasterId = Tenant,
                    TwitchChannelId = "12345",
                    ChannelName = "streamergal",
                    WentLiveAt = new DateTimeOffset(2026, 7, 16, 9, 0, 0, TimeSpan.Zero),
                }
            );
        Microsoft.Extensions.Time.Testing.FakeTimeProvider clock = new(
            new DateTimeOffset(2026, 7, 16, 11, 0, 0, TimeSpan.Zero)
        );
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build(
            registry: registry,
            clock: clock
        );
        db.Channels.Single(c => c.Id == Tenant).IsLive = true;
        db.SaveChanges();
        string body = LiveBody
            .Replace("\"is_live\": true", "\"is_live\": false")
            .Replace("\"ended_at\": null", "\"ended_at\": \"2026-07-16T11:00:00Z\"");

        await ingest.HandleAsync("livestream.status.updated", body);

        bus.Published.OfType<ChannelOfflineEvent>()
            .Should()
            .ContainSingle()
            .Subject.StreamDuration.Should()
            .Be(TimeSpan.FromHours(2));
    }

    [Fact]
    public async Task A_repeated_still_live_delivery_never_refires_the_canonical_online_event()
    {
        // Kick retries undelivered webhooks — a redelivery of the SAME state must never double-fire a
        // go-live alert / Discord notification / a second stream session.
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build();
        db.Channels.Single(c => c.Id == Tenant).IsLive = true;
        db.SaveChanges();

        await ingest.HandleAsync("livestream.status.updated", LiveBody);

        bus.Published.OfType<ChannelOnlineEvent>()
            .Should()
            .BeEmpty("the tenant was already live — this is a redelivery, not a transition");
    }

    [Fact]
    public async Task A_livestream_status_for_an_unknown_broadcaster_is_skipped()
    {
        (KickWebhookIngest ingest, AuthDbContext db, _) = Build();
        string body = LiveBody.Replace("12345", "99999");

        await ingest.HandleAsync("livestream.status.updated", body);

        db.Channels.Single(c => c.Id == Tenant).IsLive.Should().BeFalse();
    }

    // ─── livestream.metadata.updated → canonical ChannelUpdatedEvent ─────────

    [Fact]
    public async Task A_metadata_update_publishes_the_canonical_channel_updated_event()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "metadata": {
                "title": "New title!",
                "language": "en",
                "has_mature_content": false,
                "category": { "id": 5, "name": "Just Chatting", "thumbnail": "https://x/t.png" }
              }
            }
            """;

        await ingest.HandleAsync("livestream.metadata.updated", body);

        ChannelUpdatedEvent updated = bus
            .Published.OfType<ChannelUpdatedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        updated.BroadcasterId.Should().Be(Tenant);
        updated.BroadcasterDisplayName.Should().Be("StreamerGal");
        updated.NewTitle.Should().Be("New title!");
        updated.NewGameName.Should().Be("Just Chatting");
    }

    // ─── channel.followed → canonical FollowEvent ────────────────────────────

    [Fact]
    public async Task A_follow_publishes_the_canonical_follow_event()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "follower": { "user_id": 777, "username": "NewFan", "channel_slug": "newfan" }
            }
            """;

        await ingest.HandleAsync("channel.followed", body);

        FollowEvent followed = bus.Published.OfType<FollowEvent>().Should().ContainSingle().Subject;
        followed.BroadcasterId.Should().Be(Tenant);
        followed.UserId.Should().Be("777");
        followed.UserDisplayName.Should().Be("NewFan");
        followed.UserLogin.Should().Be("newfan");
        followed.Provider.Should().Be(AuthEnums.Platform.Kick);
    }

    // ─── channel.subscription.* → canonical sub events ───────────────────────

    [Fact]
    public async Task A_new_subscription_publishes_the_canonical_event_at_the_base_tier()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "subscriber": { "user_id": 888, "username": "SubGuy", "channel_slug": "subguy" },
              "duration": 1,
              "created_at": "2026-07-16T10:00:00Z",
              "expires_at": "2026-08-16T10:00:00Z"
            }
            """;

        await ingest.HandleAsync("channel.subscription.new", body);

        NewSubscriptionEvent subscribed = bus
            .Published.OfType<NewSubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        subscribed.BroadcasterId.Should().Be(Tenant);
        subscribed.UserId.Should().Be("888");
        subscribed.UserDisplayName.Should().Be("SubGuy");
        subscribed.Tier.Should().Be("1000", "Kick subs are untiered — mapped to the base tier");
        subscribed.OccurredAt.Should().Be(DateTimeOffset.Parse("2026-07-16T10:00:00Z"));
        subscribed.Provider.Should().Be(AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task A_renewal_publishes_the_canonical_resubscription_with_honest_months()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "subscriber": { "user_id": 888, "username": "SubGuy", "channel_slug": "subguy" },
              "duration": 7,
              "created_at": "2026-07-16T10:00:00Z",
              "expires_at": "2026-08-16T10:00:00Z"
            }
            """;

        await ingest.HandleAsync("channel.subscription.renewal", body);

        ResubscriptionEvent resubscribed = bus
            .Published.OfType<ResubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        resubscribed.BroadcasterId.Should().Be(Tenant);
        resubscribed.UserId.Should().Be("888");
        resubscribed.CumulativeMonths.Should().Be(7, "Kick's duration is months subscribed");
        resubscribed.StreakMonths.Should().BeNull("Kick reports no streak — never invent one");
        resubscribed.Message.Should().BeNull("Kick renewals carry no resub message");
        resubscribed.Provider.Should().Be(AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task A_gift_drop_publishes_the_canonical_gift_event_with_its_recipients()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "gifter": { "is_anonymous": false, "user_id": 900, "username": "GenerousGal", "channel_slug": "generousgal" },
              "giftees": [
                { "user_id": 901, "username": "LuckyOne", "channel_slug": "luckyone" },
                { "user_id": 902, "username": "LuckyTwo", "channel_slug": "luckytwo" }
              ],
              "created_at": "2026-07-16T10:00:00Z",
              "expires_at": "2026-08-16T10:00:00Z"
            }
            """;

        await ingest.HandleAsync("channel.subscription.gifts", body);

        GiftSubscriptionEvent gifted = bus
            .Published.OfType<GiftSubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        gifted.BroadcasterId.Should().Be(Tenant);
        gifted.GifterUserId.Should().Be("900");
        gifted.GifterDisplayName.Should().Be("GenerousGal");
        gifted.GiftCount.Should().Be(2);
        gifted.IsAnonymous.Should().BeFalse();
        gifted
            .Recipients.Should()
            .Equal(
                [new("901", "LuckyOne"), new("902", "LuckyTwo")],
                "Kick enumerates the recipients on the event itself"
            );
        gifted.Provider.Should().Be(AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task An_anonymous_gift_drop_carries_the_flag_and_empty_gifter_identity()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "gifter": { "is_anonymous": true, "user_id": null, "username": null, "channel_slug": null },
              "giftees": [ { "user_id": 901, "username": "LuckyOne", "channel_slug": "luckyone" } ],
              "created_at": "2026-07-16T10:00:00Z"
            }
            """;

        await ingest.HandleAsync("channel.subscription.gifts", body);

        GiftSubscriptionEvent gifted = bus.Published.OfType<GiftSubscriptionEvent>().Single();
        gifted.IsAnonymous.Should().BeTrue();
        gifted.GifterUserId.Should().BeEmpty("the Twitch translator convention for anonymous");
        gifted.GifterDisplayName.Should().BeEmpty();
        gifted.GiftCount.Should().Be(1);
    }

    // ─── redelivery dedupe (non-chat events) ─────────────────────────────────

    [Fact]
    public async Task A_redelivered_gift_drop_credits_the_gift_exactly_once()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "gifter": { "is_anonymous": false, "user_id": 900, "username": "GenerousGal", "channel_slug": "generousgal" },
              "giftees": [ { "user_id": 901, "username": "LuckyOne", "channel_slug": "luckyone" } ],
              "created_at": "2026-07-16T10:00:00Z"
            }
            """;

        // Kick redelivers the SAME message id when it does not see the delivery acknowledged in time.
        await ingest.HandleAsync("channel.subscription.gifts", body, "kick-evt-gift-1");
        await ingest.HandleAsync("channel.subscription.gifts", body, "kick-evt-gift-1");

        bus.Published.OfType<GiftSubscriptionEvent>()
            .Should()
            .ContainSingle("a redelivery must not double-credit the gift");
    }

    [Fact]
    public async Task A_delivery_whose_dispatch_throws_is_not_re_dispatched_on_retry()
    {
        // This is the test that actually separates claim-first from check-then-act, and it is deterministic
        // where a Task.WhenAll race is not (two EF calls over one SQLite store do not reliably interleave —
        // an earlier version of this test passed against BOTH shapes and therefore proved nothing).
        //
        // Old shape: read, dispatch, THEN write the claim. If dispatch throws, the claim is never written, so
        // Kick's next redelivery of that same id dispatches again — the double side effect the guard exists
        // to prevent. New shape: the claim is written FIRST, so the id is spent whatever dispatch does, which
        // is exactly the "processed at most once" contract this code documents.
        string database = Guid.NewGuid().ToString();
        (KickWebhookIngest ingest, AuthDbContext db, RecordingEventBus bus) = Build(
            databaseName: database,
            throwOnPublish: true
        );

        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "follower": { "user_id": 778, "username": "RacingFan", "channel_slug": "racingfan" }
            }
            """;

        await Assert.ThrowsAnyAsync<Exception>(() =>
            ingest.HandleAsync("channel.followed", body, "kick-evt-throw-1")
        );

        db.IdempotencyKeys.Count(k => k.Key == "kick-evt-throw-1")
            .Should()
            .Be(
                1,
                "the delivery id must be claimed before dispatch, so a failed dispatch still spends it"
            );

        // Kick redelivers. A second ingest over the SAME store is the redelivery arriving anywhere.
        (KickWebhookIngest retry, _, RecordingEventBus retryBus) = Build(databaseName: database);
        await retry.HandleAsync("channel.followed", body, "kick-evt-throw-1");

        retryBus
            .Published.OfType<FollowEvent>()
            .Should()
            .BeEmpty("the id was already claimed, so the redelivery must not dispatch again");
        bus.Published.OfType<FollowEvent>()
            .Should()
            .BeEmpty("the first dispatch threw before publishing");
    }

    [Fact]
    public async Task Two_deliveries_with_DIFFERENT_ids_both_fire()
    {
        // The guard that stops the fix becoming a worse bug: suppressing genuinely distinct events would be
        // more damaging than the duplicate it replaces.
        string database = Guid.NewGuid().ToString();
        (KickWebhookIngest first, _, RecordingEventBus firstBus) = Build(databaseName: database);
        (KickWebhookIngest second, _, RecordingEventBus secondBus) = Build(databaseName: database);

        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "follower": { "user_id": 779, "username": "SecondFan", "channel_slug": "secondfan" }
            }
            """;

        await first.HandleAsync("channel.followed", body, "kick-evt-distinct-a");
        await second.HandleAsync("channel.followed", body, "kick-evt-distinct-b");

        int fired =
            firstBus.Published.OfType<FollowEvent>().Count()
            + secondBus.Published.OfType<FollowEvent>().Count();
        fired.Should().Be(2, "two separate Kick deliveries are two real events, not a redelivery");
    }

    [Fact]
    public async Task A_redelivered_follow_fires_its_alert_exactly_once()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "follower": { "user_id": 777, "username": "NewFan", "channel_slug": "newfan" }
            }
            """;

        await ingest.HandleAsync("channel.followed", body, "kick-evt-follow-1");
        await ingest.HandleAsync("channel.followed", body, "kick-evt-follow-1");

        bus.Published.OfType<FollowEvent>()
            .Should()
            .ContainSingle("a redelivery must not double-fire the follow alert");
    }

    [Fact]
    public async Task A_redelivered_ban_is_applied_exactly_once()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "banned_user": { "user_id": 950, "username": "Troublemaker", "channel_slug": "troublemaker" },
              "moderator": { "user_id": 12345, "username": "StreamerGal", "channel_slug": "streamergal" },
              "metadata": { "reason": "spam", "created_at": "2026-07-16T10:00:00Z" }
            }
            """;

        await ingest.HandleAsync("moderation.banned", body, "kick-evt-ban-1");
        await ingest.HandleAsync("moderation.banned", body, "kick-evt-ban-1");

        bus.Published.OfType<UserBannedEvent>()
            .Should()
            .ContainSingle("a redelivery must not double-fire the ban");
    }

    [Fact]
    public async Task A_different_message_id_is_NOT_deduped_against_a_prior_delivery()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "follower": { "user_id": 777, "username": "NewFan", "channel_slug": "newfan" }
            }
            """;

        await ingest.HandleAsync("channel.followed", body, "kick-evt-follow-a");
        await ingest.HandleAsync("channel.followed", body, "kick-evt-follow-b");

        bus.Published.OfType<FollowEvent>()
            .Should()
            .HaveCount(2, "two genuinely distinct deliveries are not a redelivery");
    }

    // ─── channel.reward.redemption.updated → canonical redemption update ─────

    [Fact]
    public async Task An_accepted_redemption_publishes_the_canonical_fulfilled_update()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("channel.reward.redemption.updated", RedemptionBody("accepted"));

        RewardRedemptionUpdatedEvent updated = bus
            .Published.OfType<RewardRedemptionUpdatedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        updated.BroadcasterId.Should().Be(Tenant);
        updated.RedemptionId.Should().Be("red-1");
        updated.RewardId.Should().Be("rew-1");
        updated.RewardTitle.Should().Be("Hydrate!");
        updated.UserId.Should().Be("678");
        updated.Status.Should().Be("fulfilled", "Kick's accepted maps to the canonical fulfilled");
    }

    [Fact]
    public async Task A_rejected_redemption_publishes_the_canonical_canceled_update()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("channel.reward.redemption.updated", RedemptionBody("rejected"));

        bus.Published.OfType<RewardRedemptionUpdatedEvent>()
            .Single()
            .Status.Should()
            .Be("canceled");
    }

    [Fact]
    public async Task A_still_pending_redemption_publishes_nothing()
    {
        // pending is the queued state, not a completed transition — the canonical event models only
        // fulfilled/canceled.
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();

        await ingest.HandleAsync("channel.reward.redemption.updated", RedemptionBody("pending"));

        bus.Published.Should().BeEmpty();
    }

    private static string RedemptionBody(string status) =>
        $$"""
            {
              "id": "red-1",
              "user_input": "with ice please",
              "status": "{{status}}",
              "redeemed_at": "2026-07-16T10:00:00Z",
              "reward": { "id": "rew-1", "title": "Hydrate!", "cost": 100, "description": "drink" },
              "redeemer": { "user_id": 678, "username": "ChatterBoi", "channel_slug": "chatterboi" },
              "broadcaster": {{Broadcaster}}
            }
            """;

    // ─── moderation.banned → canonical ban / timeout ─────────────────────────

    [Fact]
    public async Task A_permanent_ban_publishes_the_canonical_banned_event()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "moderator": { "user_id": 555, "username": "ModMan", "channel_slug": "modman" },
              "banned_user": { "user_id": 666, "username": "BadActor", "channel_slug": "badactor" },
              "metadata": { "reason": "spam", "created_at": "2026-07-16T10:00:00Z", "expires_at": null }
            }
            """;

        await ingest.HandleAsync("moderation.banned", body);

        UserBannedEvent banned = bus
            .Published.OfType<UserBannedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        banned.BroadcasterId.Should().Be(Tenant);
        banned.TargetUserId.Should().Be("666");
        banned.TargetDisplayName.Should().Be("BadActor");
        banned.ModeratorUserId.Should().Be("555");
        banned.ModeratorDisplayName.Should().Be("ModMan");
        banned.Reason.Should().Be("spam");
        bus.Published.OfType<UserTimedOutEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_temporary_ban_publishes_the_canonical_timeout_with_its_real_duration()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "moderator": { "user_id": 555, "username": "ModMan", "channel_slug": "modman" },
              "banned_user": { "user_id": 666, "username": "BadActor", "channel_slug": "badactor" },
              "metadata": { "reason": "cool off", "created_at": "2026-07-16T10:00:00Z", "expires_at": "2026-07-16T10:10:00Z" }
            }
            """;

        await ingest.HandleAsync("moderation.banned", body);

        UserTimedOutEvent timedOut = bus
            .Published.OfType<UserTimedOutEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        timedOut.TargetUserId.Should().Be("666");
        timedOut.ModeratorDisplayName.Should().Be("ModMan");
        timedOut.DurationSeconds.Should().Be(600, "expires_at minus created_at is the timeout");
        timedOut.Reason.Should().Be("cool off");
        bus.Published.OfType<UserBannedEvent>().Should().BeEmpty();
    }

    // ─── kicks.gifted → canonical CheerEvent ─────────────────────────────────

    [Fact]
    public async Task A_kicks_gift_publishes_the_canonical_cheer_with_the_kicks_amount()
    {
        (KickWebhookIngest ingest, _, RecordingEventBus bus) = Build();
        string body = $$"""
            {
              "broadcaster": {{Broadcaster}},
              "sender": { "user_id": 678, "username": "ChatterBoi", "channel_slug": "chatterboi" },
              "gift": { "amount": 250, "name": "Rocket", "type": "fun", "tier": "gold", "message": "great stream!", "pinned_time_seconds": 60 },
              "created_at": "2026-07-16T10:00:00Z"
            }
            """;

        await ingest.HandleAsync("kicks.gifted", body);

        CheerEvent cheered = bus.Published.OfType<CheerEvent>().Should().ContainSingle().Subject;
        cheered.BroadcasterId.Should().Be(Tenant);
        cheered.UserId.Should().Be("678");
        cheered.UserDisplayName.Should().Be("ChatterBoi");
        cheered.Bits.Should().Be(250, "kicks are Kick's bits analog — the amount carries as-is");
        cheered.Message.Should().Be("great stream!");
        cheered.IsAnonymous.Should().BeFalse();
        cheered.Provider.Should().Be(AuthEnums.Platform.Kick);
    }
}
