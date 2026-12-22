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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Common;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Tests.Chat.YouTube;

/// <summary>
/// Proves the YouTube chat ingest end to end at the worker seam (combined-chat item 6): a connected
/// streamer going live gets their YouTube presence provisioned as its OWN tenant <c>Channel</c> row, the
/// first page only bootstraps the paging cursor (history never floods the feed), every subsequent message
/// is published as the canonical <see cref="ChatMessageReceivedEvent"/> with <c>Provider = youtube</c> and
/// the author's role flags mapped, already-persisted messages are not re-published, a dead chat id drops
/// the channel back to cheap liveness probing, and the offline cadence honors the 2-minute probe gate.
/// </summary>
public sealed class YouTubeLiveChatPollWorkerTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0199b000-0000-7000-8000-0000000000b1");
    private static readonly Guid Owner = Guid.Parse("0199b000-0000-7000-8000-0000000000a1");
    private static readonly DateTimeOffset Start = new(2026, 7, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Going_live_provisions_the_youtube_tenant_and_publishes_live_messages_after_the_bootstrap_page()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        // Page 1 = history bootstrap: its items must NOT reach the feed; only the cursor is kept.
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        // Page 2 = live traffic: the owner speaks, then a channel member.
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [
                        Message("m-1", "hello chat", isOwner: true),
                        Message("m-2", "hi!", isMember: true),
                    ],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None); // liveness → live, tenant provisioned
        await worker.TickAsync(CancellationToken.None); // bootstrap page (cursor only)
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // live page → publishes

        // The platform presence is its own tenant row keyed by the streamer's YouTube channel id.
        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        tenant.OwnerUserId.Should().Be(Owner);
        tenant.ExternalChannelId.Should().Be("UCstreamer");
        tenant.TwitchChannelId.Should().BeNull();
        tenant
            .IsLive.Should()
            .BeTrue("going live stamps the row the dashboard's platformsLive reads");

        // Going live also opens the SEND path: the session registry carries the active chat + the
        // primary channel whose token authorizes writes (slice-3 YouTubeChatPlatform reads this).
        YouTubeLiveChatSession? session = sessions.Get(tenant.Id);
        session.Should().NotBeNull();
        session.LiveChatId.Should().Be("chat-1");
        session.PrimaryBroadcasterId.Should().Be(Broadcaster);

        // Paging: bootstrap read with no token, the live read continues from the bootstrap cursor.
        client.PageTokensSeen.Should().Equal(null, "tok-1");

        List<ChatMessageReceivedEvent> published =
        [
            .. bus.Published.OfType<ChatMessageReceivedEvent>(),
        ];
        published.Should().HaveCount(2, "history must bootstrap silently; only live lines publish");
        published.Select(e => e.MessageId).Should().Equal("m-1", "m-2");

        ChatMessageReceivedEvent ownerLine = published[0];
        ownerLine.Provider.Should().Be(AuthEnums.Platform.YouTube);
        ownerLine.BroadcasterId.Should().Be(tenant.Id);
        ownerLine.TwitchBroadcasterId.Should().Be("UCstreamer");
        ownerLine.UserId.Should().Be("UCauthor-m-1");
        ownerLine.Message.Should().Be("hello chat");
        ownerLine.Fragments.Should().ContainSingle(f => f.Type == "text" && f.Text == "hello chat");
        ownerLine.IsBroadcaster.Should().BeTrue();
        ownerLine.OccurredAt.Should().Be(Start); // the API's publishedAt, not "now"
        ownerLine.ColorHex.Should().Be("assigned-youtube-UCauthor-m-1");

        published[1].IsSubscriber.Should().BeTrue("a channel member maps to the subscriber flag");
        published[1].IsBroadcaster.Should().BeFalse();
    }

    [Fact]
    public async Task Two_concurrent_active_broadcasts_are_both_tracked_not_just_the_first()
    {
        // A channel CAN run more than one concurrent live broadcast (simultaneous multi-encoder streams) —
        // both must be tracked and paged, never just the first one YouTube happens to list.
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([
                new("b1", "chat-1", "Main"),
                new("b2", "chat-2", "Backup"),
            ])
        );
        // Bootstrap pages for both tracked broadcasts (order matches Dictionary enumeration = insertion).
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1a", 1000)));
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-2a", 1000)));

        await worker.TickAsync(CancellationToken.None); // liveness → live, both broadcasts registered
        await worker.TickAsync(CancellationToken.None); // bootstrap both chats' cursors

        client
            .PageCalls.Should()
            .Be(2, "both concurrent active broadcasts must be tracked and paged independently");

        // Live traffic on the SECOND broadcast only — proves it is genuinely polled, not just registered.
        time.Advance(TimeSpan.FromSeconds(6));
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage([Message("m-1", "hi from main")], "tok-1b", 1000)
            )
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage([Message("m-2", "hi from backup")], "tok-2b", 1000)
            )
        );
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Select(e => e.MessageId)
            .Should()
            .BeEquivalentTo(
                ["m-1", "m-2"],
                "both tracked broadcasts must publish their own live traffic"
            );
    }

    [Fact]
    public async Task Only_the_lease_holding_colour_polls_youtube_and_the_successor_takes_over_after_the_handover()
    {
        // Two colours polling the same chat would answer every command twice and spend the quota twice.
        TwoColourDeployment deployment = await TwoColourDeployment.StartAsync();
        (YouTubeLiveChatPollWorker blue, ScriptedLiveChatClient blueClient, _, _, _, _) =
            await BuildConnectedAsync(instanceGate: deployment.Blue);
        (
            YouTubeLiveChatPollWorker green,
            ScriptedLiveChatClient greenClient,
            _,
            _,
            FakeTimeProvider greenTime,
            _
        ) = await BuildConnectedAsync(instanceGate: deployment.Green);

        await blue.TickAsync(CancellationToken.None);
        await green.TickAsync(CancellationToken.None);

        blueClient.LivenessCalls.Should().Be(1);
        greenClient.LivenessCalls.Should().Be(0, "a standby never calls the YouTube API");

        await deployment.HandOverAsync();
        greenTime.Advance(TimeSpan.FromMinutes(3));
        await blue.TickAsync(CancellationToken.None);
        await green.TickAsync(CancellationToken.None);

        blueClient.LivenessCalls.Should().Be(1, "the outgoing colour stopped with its lease");
        greenClient.LivenessCalls.Should().Be(1);

        await deployment.StopAsync();
    }

    [Fact]
    public async Task GetOwnChannel_is_resolved_at_most_once_across_repeated_liveness_transitions()
    {
        // The streamer's own channel identity cannot change mid-connection — re-fetching it on every
        // liveness transition would burn quota for nothing. Go live → offline → live again within the
        // cache window and prove only ONE GetOwnChannelAsync call happened.
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            _,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        // First live cycle.
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        await worker.TickAsync(CancellationToken.None); // → live (1st own-channel resolution)

        // Chat ends → back to liveness probing.
        client.PageResults.Enqueue(Result.Failure<YouTubeLiveChatPage>("gone", "NOT_FOUND"));
        await worker.TickAsync(CancellationToken.None); // → offline

        time.Advance(TimeSpan.FromMinutes(3));
        // Second live cycle, well within the 12h own-channel cache window.
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b3", "chat-3", "Live again!")])
        );
        await worker.TickAsync(CancellationToken.None); // → live again (should reuse the cached identity)

        client
            .OwnChannelCalls.Should()
            .Be(
                1,
                "the own-channel identity is stable for the connection's lifetime and must be cached"
            );
    }

    [Fact]
    public async Task The_concurrent_viewer_sampler_publishes_a_sample_per_tracked_broadcast_once_due()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([
                new("b1", "chat-1", "Live!", ConcurrentViewers: 42),
            ])
        );
        await worker.TickAsync(CancellationToken.None); // → live; initial sample published from this read

        bus.Published.OfType<StreamViewerCountSampledEvent>()
            .Should()
            .ContainSingle(e => e.ViewerCount == 42 && e.StreamId == "b1");

        // Bootstrap page, then advance past the sampler's 2-minute cadence and re-sample with a fresh count.
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        await worker.TickAsync(CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(2).Add(TimeSpan.FromSeconds(1)));
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-2", 1000)));
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([
                new("b1", "chat-1", "Live!", ConcurrentViewers: 99),
            ])
        );
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<StreamViewerCountSampledEvent>()
            .Should()
            .ContainSingle(e => e.ViewerCount == 99 && e.StreamId == "b1");
    }

    [Fact]
    public async Task A_message_already_persisted_is_not_republished()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        // The overlap victim: m-1 already reached the ChatMessages table on an earlier page.
        db.ChatMessages.Add(
            new()
            {
                Id = "m-1",
                BroadcasterId = Broadcaster,
                UserId = "UCauthor-m-1",
                Username = "someone",
                DisplayName = "Someone",
                UserType = "viewer",
                Message = "hello chat",
            }
        );
        await db.SaveChangesAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [Message("m-1", "hello chat"), Message("m-3", "fresh line")],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Select(e => e.MessageId)
            .Should()
            .Equal("m-3");
    }

    [Fact]
    public async Task A_dead_chat_id_drops_the_channel_back_to_liveness_probing()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>(
                "The YouTube live chat is no longer available.",
                "NOT_FOUND"
            )
        );
        client.LivenessResults.Enqueue(Result.Success<IReadOnlyList<YouTubeActiveChat>>([]));

        await worker.TickAsync(CancellationToken.None); // → live
        await worker.TickAsync(CancellationToken.None); // page read → NOT_FOUND → offline
        time.Advance(TimeSpan.FromMinutes(3));
        await worker.TickAsync(CancellationToken.None); // due again → probes liveness, not messages

        client.LivenessCalls.Should().Be(2, "the ended chat must fall back to liveness probing");
        client.PageCalls.Should().Be(1);
        bus.Published.OfType<ChatMessageReceivedEvent>().Should().BeEmpty();
        // The send path's session cleared with the chat — a send after the end must not target a dead id.
        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        sessions.Get(tenant.Id).Should().BeNull();
        tenant
            .IsLive.Should()
            .BeFalse("the ended chat must clear the live flag platformsLive reads");
    }

    [Fact]
    public async Task A_stale_live_flag_from_a_crash_is_swept_on_the_first_confirmed_offline_probe()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            _,
            AuthDbContext db,
            _,
            _
        ) = await BuildConnectedAsync();

        // The crash artifact: a tenant row left IsLive=true by a mid-stream shutdown.
        db.Channels.Add(
            new()
            {
                Id = Guid.Parse("0199b000-0000-7000-8000-0000000000c1"),
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCstreamer",
                Name = "Streamer YT",
                NameNormalized = "streamer yt",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
                IsLive = true,
            }
        );
        await db.SaveChangesAsync();

        client.LivenessResults.Enqueue(Result.Success<IReadOnlyList<YouTubeActiveChat>>([]));

        await worker.TickAsync(CancellationToken.None); // confirmed offline → sweep

        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        tenant.IsLive.Should().BeFalse("a channel we observe as offline must not claim to be live");
    }

    [Fact]
    public async Task A_disconnect_mid_stream_clears_the_live_flag_we_can_no_longer_track()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            _,
            AuthDbContext db,
            _,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        await worker.TickAsync(CancellationToken.None); // → live, IsLive stamped

        db.IntegrationConnections.Remove(db.IntegrationConnections.Single());
        await db.SaveChangesAsync();
        await worker.TickAsync(CancellationToken.None); // connection gone → drop + un-stamp

        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        tenant.IsLive.Should().BeFalse("a tenant we stopped tracking must not keep claiming live");
        sessions.Get(tenant.Id).Should().BeNull();
    }

    [Fact]
    public async Task An_offline_channel_is_probed_on_the_liveness_cadence_not_every_tick()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            _,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(Result.Success<IReadOnlyList<YouTubeActiveChat>>([]));
        client.LivenessResults.Enqueue(Result.Success<IReadOnlyList<YouTubeActiveChat>>([]));

        await worker.TickAsync(CancellationToken.None); // first probe: offline
        time.Advance(TimeSpan.FromSeconds(30));
        await worker.TickAsync(CancellationToken.None); // inside the 2-min gate → no call
        client.LivenessCalls.Should().Be(1, "probes are quota-billed — one per liveness window");

        time.Advance(TimeSpan.FromMinutes(2));
        await worker.TickAsync(CancellationToken.None);
        client.LivenessCalls.Should().Be(2);
    }

    [Fact]
    public async Task A_channel_without_a_usable_token_never_reaches_the_api()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            _,
            _
        ) = await BuildConnectedAsync(accessToken: null);

        await worker.TickAsync(CancellationToken.None);

        client.LivenessCalls.Should().Be(0);
        client.PageCalls.Should().Be(0);
        bus.Published.Should().BeEmpty();
    }

    // ── S009 — the bot cannot trigger itself ────────────────────────────────

    [Fact]
    public async Task A_relay_accounts_line_is_published_as_relayed_and_never_as_a_chat_message()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync(relayAuthorId: "UCauthor-m-1");

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [Message("m-1", "[Twitch] viewer: !points"), Message("m-2", "hi")],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None); // liveness → live
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // live page → one relayed, one real line

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Select(e => e.MessageId)
            .Should()
            .Equal(["m-2"], "a relayed copy must never reach commands, currency or metrics");
        RelayedChatMessageReceivedEvent relayed = bus
            .Published.OfType<RelayedChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        // The relayed copy stays on the same YouTube tenant row as the real line beside it.
        relayed
            .BroadcasterId.Should()
            .Be(bus.Published.OfType<ChatMessageReceivedEvent>().Single().BroadcasterId);
        relayed.Provider.Should().Be(AuthEnums.Platform.YouTube);
        relayed.Line.MessageId.Should().Be("m-1");
        relayed.Line.UserId.Should().Be("UCauthor-m-1");
        relayed.Line.Message.Should().Be("[Twitch] viewer: !points");
    }

    [Fact]
    public async Task Moderation_and_poll_notices_never_become_chat_lines_and_moderation_reaches_the_bus()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [
                        Message("m-1", "!points"),
                        Message("m-2", "Message removed") with
                        {
                            SnippetType = "messageDeletedEvent",
                            MessageDeletedDetails = new("m-1"),
                        },
                        Message("m-3", "Troll was banned") with
                        {
                            SnippetType = "userBannedEvent",
                            UserBannedDetails = new("UCtroll", "Troll", "permanent", null),
                        },
                        Message("m-4", "Which game next?") with
                        {
                            SnippetType = "pollEvent",
                        },
                    ],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None); // liveness → live
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // live page

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Select(e => e.MessageId)
            .Should()
            .Equal(["m-1"], "a notice YouTube writes is not a line a viewer typed");
        bus.Published.OfType<ChatMessageDeletedEvent>()
            .Should()
            .ContainSingle()
            .Which.MessageId.Should()
            .Be("m-1");
        bus.Published.OfType<NomNomzBot.Domain.Moderation.Events.UserBannedEvent>()
            .Should()
            .ContainSingle()
            .Which.TargetUserId.Should()
            .Be("UCtroll");
    }

    [Fact]
    public async Task A_dedicated_bots_line_is_published_only_as_a_bot_line()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync(
            selfEchoGuard: new()
            {
                DedicatedBotIdentity = (AuthEnums.Platform.YouTube, "UCauthor-m-1"),
            }
        );

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage([Message("m-1", "!cmd", isOwner: true)], "tok-2", 1000)
            )
        );

        await worker.TickAsync(CancellationToken.None); // liveness → live
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // live page → the bot's own line

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty("the connected bot's own line must never re-enter as a fresh trigger");
        bus.Published.OfType<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.Line.MessageId.Should()
            .Be("m-1");
    }

    [Fact]
    public async Task A_bot_line_on_another_platform_does_not_suppress_this_youtube_line()
    {
        // The sender id "UCauthor-m-1" is registered as a TWITCH bot, not a YouTube one — the guard must
        // key its identity match on (provider, senderId) together, or an id collision across platforms
        // would cross-amplify the suppression.
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync(
            selfEchoGuard: new()
            {
                DedicatedBotIdentity = (AuthEnums.Platform.Twitch, "UCauthor-m-1"),
            }
        );

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage([Message("m-1", "!cmd", isOwner: true)], "tok-2", 1000)
            )
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle("a Twitch-registered bot identity must not suppress a YouTube chatter");
    }

    [Fact]
    public async Task A_marked_line_on_the_self_hosted_owner_account_does_not_retrigger()
    {
        // D5: with no dedicated bot connected the bot types as the streamer's own YouTube account — a
        // real command from that account (no marker) must publish, but a BOT-EMITTED line on the SAME
        // account (carrying the marker) must not.
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [
                        Message("m-1", BotEmittedLine.Marker + "Try !cmd again", isOwner: true),
                        Message("m-2", "!cmd", isOwner: true),
                    ],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle(
                "the marked line is the bot's own echo; the un-marked line is the owner's real command"
            )
            .Which.MessageId.Should()
            .Be("m-2");
    }

    /// <summary>
    /// S009b round trip: a line sent through the REAL router → real <see cref="YouTubeChatPlatform"/>
    /// seam carries the marker on the wire, and feeding that EXACT captured text back through the real
    /// poll-worker ingest (self-host: sender = the owner's own YouTube channel, no dedicated bot) is
    /// suppressed — proving the send path and the ingest path agree on the marker.
    /// </summary>
    [Fact]
    public async Task A_line_the_router_actually_sent_does_not_retrigger_on_youtubes_own_ingest()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("hist-1", "old line")], "tok-1", 1000))
        );

        await worker.TickAsync(CancellationToken.None); // liveness → live, tenant provisioned
        await worker.TickAsync(CancellationToken.None); // bootstrap page

        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);

        IYouTubeLiveChatBanLedger bans = NSubstitute.Substitute.For<IYouTubeLiveChatBanLedger>();
        YouTubeChatPlatform platform = new(
            sessions,
            new FixedTokenProvider("bearer-token"),
            client,
            bans,
            NSubstitute.Substitute.For<IYouTubeOfflineSendNotifier>(),
            NullLogger<YouTubeChatPlatform>.Instance
        );
        NomNomzBot.Infrastructure.Chat.ChatPlatformRouter router = new(
            [platform],
            db,
            new NomNomzBot.Infrastructure.Chat.OutboundChatShaper(),
            new NomNomzBot.Infrastructure.Chat.TokenBucketChatSendQueue(),
            [],
            NullLogger<NomNomzBot.Infrastructure.Chat.ChatPlatformRouter>.Instance
        );

        bool sent = await router.SendMessageAsync(tenant.Id, "Try !cmd again");

        sent.Should().BeTrue();
        string capturedMessage = client.SentMessages.Should().ContainSingle().Subject;
        capturedMessage
            .Should()
            .StartWith(
                BotEmittedLine.Marker,
                "the router must stamp every line before YouTubeChatPlatform sends it"
            );

        time.Advance(TimeSpan.FromSeconds(6));
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [Message("m-echo", capturedMessage, isOwner: true)],
                    "tok-3",
                    1000
                )
            )
        );
        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty(
                "the exact line YouTubeChatPlatform sent must not retrigger on YouTube's own ingest, self-host, no dedicated bot"
            );
        ChatMessageReceivedEvent line = bus
            .Published.OfType<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject.Line;
        line.MessageId.Should().Be("m-echo");
        line.Message.Should().Be("Try !cmd again");
        line.Fragments.Should().ContainSingle().Which.Text.Should().Be("Try !cmd again");
    }

    /// <summary>
    /// The 2026-08-25 outage shape, reproduced for the YouTube poller: the liveness HTTP call can raise
    /// <see cref="TaskCanceledException"/> on its own timeout — a subclass of
    /// <see cref="OperationCanceledException"/> that an `ex is not OperationCanceledException` filter would
    /// let straight through, aborting TickAsync and (via BackgroundServiceExceptionBehavior.StopHost)
    /// taking the whole bot down. The per-channel catch must survive it AND keep polling every other
    /// connected channel in the same tick.
    /// </summary>
    [Fact]
    public async Task A_provider_timeout_for_one_channel_is_survived_and_the_other_channel_still_polls()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus _,
            AuthDbContext db,
            FakeTimeProvider _,
            YouTubeLiveChatSessionRegistry _
        ) = await BuildConnectedAsync();

        Guid secondBroadcaster = Guid.Parse("0199b000-0000-7000-8000-0000000000c1");
        db.Channels.Add(
            new()
            {
                Id = secondBroadcaster,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                TwitchChannelId = "tw456",
                ExternalChannelId = "tw456",
                Name = "streamer2",
                NameNormalized = "streamer2",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = secondBroadcaster,
                Provider = AuthEnums.IntegrationProvider.YouTube,
                ProviderAccountId = "yt-poller-candidate-2",
                Status = AuthEnums.IntegrationStatus.Connected,
            }
        );
        await db.SaveChangesAsync();

        // The FIRST-polled channel's liveness call times out; the second must still be checked.
        client.ThrowTaskCanceledOnLivenessCallNumber = 1;

        Func<Task> act = () => worker.TickAsync(CancellationToken.None);

        await act.Should().NotThrowAsync("a timeout on one channel must not abort the tick");
        client
            .LivenessCalls.Should()
            .Be(2, "the timed-out channel must not stop the sweep from reaching the other channel");
    }

    [Fact]
    public async Task A_verified_author_publishes_with_the_verified_flag_and_an_unverified_one_does_not()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [Message("v-1", "hi", isVerified: true), Message("v-2", "hello")],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        List<ChatMessageReceivedEvent> published =
        [
            .. bus.Published.OfType<ChatMessageReceivedEvent>(),
        ];
        published.Select(e => e.IsYouTubeChannelVerified).Should().Equal(true, false);
    }

    [Fact]
    public async Task A_gift_recipient_line_names_its_gifter_and_makes_a_gifted_new_member()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        YouTubeLiveChatMessage gifting = Message("gift-batch", "") with
        {
            SnippetType = "membershipGiftingEvent",
            MembershipGiftingDetails = new(2, "Gold Member"),
        };
        YouTubeLiveChatMessage received = Message("gift-r1", "") with
        {
            SnippetType = "giftMembershipReceivedEvent",
            GiftMembershipReceivedDetails = new("Gold Member", "UCauthor-gift-batch", "gift-batch"),
        };
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([gifting, received], "tok-2", 1000))
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        GiftSubscriptionReceivedEvent recipient = bus
            .Published.OfType<GiftSubscriptionReceivedEvent>()
            .Single();
        recipient.RecipientUserId.Should().Be("UCauthor-gift-r1");
        recipient.GifterUserId.Should().Be("UCauthor-gift-batch");
        recipient.GifterDisplayName.Should().Be("Author gift-batch");
        recipient.CommunityGiftId.Should().Be("gift-batch");
        NewSubscriptionEvent gifted = bus.Published.OfType<NewSubscriptionEvent>().Single();
        gifted.UserId.Should().Be("UCauthor-gift-r1");
        gifted.IsGift.Should().BeTrue();
        bus.Published.OfType<GiftSubscriptionEvent>().Single().GiftCount.Should().Be(2);
    }

    [Fact]
    public async Task Going_live_clears_an_open_offline_send_notice_once()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>("The chat ended.", "NOT_FOUND")
        );
        await worker.TickAsync(CancellationToken.None); // → live
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // chat ended → offline
        Guid tenantId = (
            await db
                .Channels.IgnoreQueryFilters()
                .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube)
        ).Id;
        bus.Published.OfType<YouTubeChatSendResumedEvent>().Should().BeEmpty();

        // While offline, a bot line was dropped and the streamer was told.
        sessions.TryClaimOfflineSendNotice(tenantId).Should().BeTrue();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b2", "chat-2", "Back!")])
        );
        time.Advance(TimeSpan.FromHours(1));
        await worker.TickAsync(CancellationToken.None); // → live again

        YouTubeChatSendResumedEvent resumed = bus
            .Published.OfType<YouTubeChatSendResumedEvent>()
            .Single();
        resumed.BroadcasterId.Should().Be(Broadcaster);
        sessions.ReleaseOfflineSendNotice(tenantId).Should().BeFalse();
    }

    [Fact]
    public async Task A_youtube_line_wears_its_roles_as_youtube_badges_and_a_viewer_wears_none()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Success(
                new YouTubeLiveChatPage(
                    [
                        Message("r-1", "hi", isOwner: true, isMember: true, isVerified: true),
                        Message("r-2", "hello"),
                    ],
                    "tok-2",
                    1000
                )
            )
        );

        await worker.TickAsync(CancellationToken.None);
        await worker.TickAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None);

        List<ChatMessageReceivedEvent> published =
        [
            .. bus.Published.OfType<ChatMessageReceivedEvent>(),
        ];
        published[0]
            .Badges.Select(b => b.SetId)
            .Should()
            .Equal(
                PlatformChatBadges.YouTubeOwner,
                PlatformChatBadges.YouTubeMember,
                PlatformChatBadges.YouTubeVerified
            );
        published[1].Badges.Should().BeEmpty();
    }

    // ── shared scaffolding ──────────────────────────────────────────────────

    [Fact]
    public async Task Going_live_reports_the_start_time_YouTube_gives_not_the_poll_time()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            _,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();
        DateTimeOffset realStart = time.GetUtcNow().AddMinutes(-7);

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([
                new("b1", "chat-1", "Live!", null, realStart),
            ])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));

        await worker.TickAsync(CancellationToken.None);

        ChannelOnlineEvent online = bus.Published.OfType<ChannelOnlineEvent>().Single();
        online.StartedAt.Should().Be(realStart);
    }

    [Fact]
    public async Task Going_live_and_ending_publish_the_shared_stream_events_once_each()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>("The chat ended.", "NOT_FOUND")
        );

        await worker.TickAsync(CancellationToken.None); // → live
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // bootstrap page, still live
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // NOT_FOUND → offline

        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        ChannelOnlineEvent online = bus.Published.OfType<ChannelOnlineEvent>().Single();
        online.Provider.Should().Be(AuthEnums.Platform.YouTube);
        online.BroadcasterId.Should().Be(tenant.Id);
        online.StreamTitle.Should().Be("Live!");
        online.BroadcasterDisplayName.Should().Be("Streamer YT");
        ChannelOfflineEvent offline = bus.Published.OfType<ChannelOfflineEvent>().Single();
        offline.Provider.Should().Be(AuthEnums.Platform.YouTube);
        offline.BroadcasterId.Should().Be(tenant.Id);
    }

    [Fact]
    public async Task A_restart_mid_stream_does_not_announce_the_stream_a_second_time()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            _,
            _
        ) = await BuildConnectedAsync();
        db.Channels.Add(
            new()
            {
                Id = Guid.Parse("0199b000-0000-7000-8000-0000000000c2"),
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCstreamer",
                Name = "Streamer YT",
                NameNormalized = "streamer yt",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
                IsLive = true,
            }
        );
        await db.SaveChangesAsync();
        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );

        await worker.TickAsync(CancellationToken.None);

        bus.Published.OfType<ChannelOnlineEvent>()
            .Should()
            .BeEmpty("the stream was already announced before the restart");
    }

    [Fact]
    public async Task A_quota_or_server_error_keeps_the_stream_live_and_the_chat_cursor()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext db,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry sessions
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>("Quota used up.", "QUOTA_EXCEEDED")
        );
        client.PageResults.Enqueue(
            Result.Success(new YouTubeLiveChatPage([Message("m-1", "still here")], "tok-2", 1000))
        );

        await worker.TickAsync(CancellationToken.None); // → live
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // quota error
        time.Advance(TimeSpan.FromMinutes(5));
        await worker.TickAsync(CancellationToken.None); // retry from the same cursor

        Channel tenant = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        tenant.IsLive.Should().BeTrue("a quota or server error is not the end of the stream");
        sessions.Get(tenant.Id).Should().NotBeNull();
        bus.Published.OfType<ChannelOfflineEvent>().Should().BeEmpty();
        client.PageTokensSeen.Should().Equal(null, "tok-1", "tok-1");
        bus.Published.OfType<ChatMessageReceivedEvent>()
            .Select(e => e.MessageId)
            .Should()
            .Equal("m-1");
    }

    [Fact]
    public async Task A_used_up_quota_tells_the_streamer_once_waits_longer_and_clears_when_reads_work()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext _,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Success<IReadOnlyList<YouTubeActiveChat>>([new("b1", "chat-1", "Live!")])
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-1", 1000)));
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>("Quota used up.", "QUOTA_EXCEEDED")
        );
        client.PageResults.Enqueue(
            Result.Failure<YouTubeLiveChatPage>("Quota used up.", "QUOTA_EXCEEDED")
        );
        client.PageResults.Enqueue(Result.Success(new YouTubeLiveChatPage([], "tok-2", 1000)));

        await worker.TickAsync(CancellationToken.None); // → live
        await worker.TickAsync(CancellationToken.None); // bootstrap page
        time.Advance(TimeSpan.FromSeconds(6));
        await worker.TickAsync(CancellationToken.None); // quota error 1
        time.Advance(TimeSpan.FromMinutes(2));
        await worker.TickAsync(CancellationToken.None); // too soon: no call
        client.PageCalls.Should().Be(2, "a used-up quota is not retried every minute");
        time.Advance(TimeSpan.FromMinutes(3));
        await worker.TickAsync(CancellationToken.None); // quota error 2
        time.Advance(TimeSpan.FromMinutes(5));
        await worker.TickAsync(CancellationToken.None); // the quota is back

        bus.Published.OfType<YouTubeQuotaExhaustedEvent>()
            .Should()
            .ContainSingle("the streamer hears about one outage once")
            .Which.BroadcasterId.Should()
            .Be(Broadcaster);
        bus.Published.OfType<YouTubeQuotaRestoredEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(Broadcaster);
    }

    [Fact]
    public async Task A_used_up_quota_on_the_live_check_also_tells_the_streamer()
    {
        (
            YouTubeLiveChatPollWorker worker,
            ScriptedLiveChatClient client,
            RecordingEventBus bus,
            AuthDbContext _,
            FakeTimeProvider time,
            YouTubeLiveChatSessionRegistry _
        ) = await BuildConnectedAsync();

        client.LivenessResults.Enqueue(
            Result.Failure<IReadOnlyList<YouTubeActiveChat>>("Quota used up.", "QUOTA_EXCEEDED")
        );

        await worker.TickAsync(CancellationToken.None); // quota error on the live check
        time.Advance(TimeSpan.FromMinutes(2));
        await worker.TickAsync(CancellationToken.None); // too soon: no call
        client.LivenessCalls.Should().Be(1);
        time.Advance(TimeSpan.FromMinutes(3));
        await worker.TickAsync(CancellationToken.None); // offline, but the read worked

        bus.Published.OfType<YouTubeQuotaExhaustedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(Broadcaster);
        bus.Published.OfType<YouTubeQuotaRestoredEvent>().Should().ContainSingle();
    }

    private static async Task<(
        YouTubeLiveChatPollWorker Worker,
        ScriptedLiveChatClient Client,
        RecordingEventBus Bus,
        AuthDbContext Db,
        FakeTimeProvider Time,
        YouTubeLiveChatSessionRegistry Sessions
    )> BuildConnectedAsync(
        string? accessToken = "bearer-token",
        FakeBotSelfEchoGuard? selfEchoGuard = null,
        IActiveInstanceGate? instanceGate = null,
        string? relayAuthorId = null
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                TwitchChannelId = "tw123",
                ExternalChannelId = "tw123",
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        // S036c-b — the poller's candidate discovery reads the vault (IntegrationConnection), not the
        // legacy Service row; the actual token value itself is faked below via FixedTokenProvider.
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Provider = AuthEnums.IntegrationProvider.YouTube,
                ProviderAccountId = "yt-poller-candidate",
                Status = AuthEnums.IntegrationStatus.Connected,
            }
        );
        await db.SaveChangesAsync();

        ScriptedLiveChatClient client = new();
        RecordingEventBus bus = new();
        FakeTimeProvider time = new(Start);
        YouTubeLiveChatSessionRegistry sessionRegistry = new();

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<IYouTubeAccessTokenProvider>(new FixedTokenProvider(accessToken));
        services.AddScoped<IPlatformChannelProvisioner, PlatformChannelProvisioner>();
        services.AddSingleton<IEventBus>(bus);
        // The publisher's blacklist gate (J.12) resolves the registry; an empty one = nobody blacklisted.
        IChannelRegistry registry = NSubstitute.Substitute.For<IChannelRegistry>();
        NSubstitute.SubstituteExtensions.Returns(
            registry.GetOrCreateAsync(
                NSubstitute.Arg.Any<Guid>(),
                NSubstitute.Arg.Any<string>(),
                NSubstitute.Arg.Any<string>(),
                NSubstitute.Arg.Any<CancellationToken>()
            ),
            call => new ChannelContext
            {
                BroadcasterId = call.ArgAt<Guid>(0),
                TwitchChannelId = call.ArgAt<string>(1),
                ChannelName = call.ArgAt<string>(2),
            }
        );
        services.AddSingleton(registry);
        services.AddSingleton<IBotSelfEchoGuard>(selfEchoGuard ?? new FakeBotSelfEchoGuard());
        // Sticker-image resolution (S-YT-STICKER-IMAGE) is irrelevant to this worker-seam suite — a no-op
        // stand-in keeps every existing case's DI intact without pulling in the asset-upload machinery.
        services.AddSingleton<IYouTubeSuperStickerAssetResolver>(new NoOpStickerAssetResolver());
        services.AddSingleton<NomNomzBot.Application.Chat.Services.IChatColorAssignmentService>(
            new KeyedColorAssignment()
        );
        // A YouTube line belongs to the provisioned YouTube tenant row, which only exists after the first
        // tick, so the relay list is a stand-in that names the relay author on any tenant.
        NomNomzBot.Application.Chat.Services.IChatRelayAccountService relays =
            NSubstitute.Substitute.For<NomNomzBot.Application.Chat.Services.IChatRelayAccountService>();
        NSubstitute.SubstituteExtensions.Returns(
            relays.IsRelayAsync(
                NSubstitute.Arg.Any<Guid>(),
                AuthEnums.Platform.YouTube,
                relayAuthorId ?? "\0none",
                NSubstitute.Arg.Any<CancellationToken>()
            ),
            true
        );
        services.AddSingleton(relays);
        if (instanceGate is not null)
            services.AddSingleton(instanceGate);
        ServiceProvider provider = services.BuildServiceProvider();

        YouTubeLiveChatPollWorker worker = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            client,
            sessionRegistry,
            new MemoryCache(new MemoryCacheOptions()),
            time,
            NullLogger<YouTubeLiveChatPollWorker>.Instance
        );

        return (worker, client, bus, db, time, sessionRegistry);
    }

    private static YouTubeLiveChatMessage Message(
        string id,
        string text,
        bool isOwner = false,
        bool isMember = false,
        bool isVerified = false
    ) =>
        new(
            id,
            $"UCauthor-{id}",
            $"Author {id}",
            text,
            Start,
            IsModerator: false,
            IsOwner: isOwner,
            IsMember: isMember,
            IsVerified: isVerified
        );

    /// <summary>Scripted transport: queued liveness/page results plus call + cursor recording, so each
    /// test proves exactly which API surface was hit and with which paging token.</summary>
    private sealed class ScriptedLiveChatClient : IYouTubeLiveChatClient
    {
        public Queue<Result<IReadOnlyList<YouTubeActiveChat>>> LivenessResults { get; } = new();
        public Queue<Result<YouTubeLiveChatPage>> PageResults { get; } = new();
        public int LivenessCalls { get; private set; }
        public int PageCalls { get; private set; }
        public List<string?> PageTokensSeen { get; } = [];

        // 1-based liveness call number to raise a TaskCanceledException on (reproduces an HttpClient
        // timeout for exactly one channel in a multi-channel tick); null = never throw.
        public int? ThrowTaskCanceledOnLivenessCallNumber { get; set; }

        public Task<Result<IReadOnlyList<YouTubeActiveChat>>> GetActiveLiveChatsAsync(
            string accessToken,
            CancellationToken cancellationToken = default
        )
        {
            LivenessCalls++;
            if (ThrowTaskCanceledOnLivenessCallNumber == LivenessCalls)
                throw new TaskCanceledException(
                    "The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing."
                );
            return Task.FromResult(
                (LivenessResults.Count > 0) switch
                {
                    true => LivenessResults.Dequeue(),
                    false => Result.Success<IReadOnlyList<YouTubeActiveChat>>([]),
                }
            );
        }

        public Task<Result<YouTubeLiveChatPage>> ListMessagesAsync(
            string accessToken,
            string liveChatId,
            string? pageToken,
            CancellationToken cancellationToken = default
        )
        {
            PageCalls++;
            PageTokensSeen.Add(pageToken);
            return Task.FromResult(PageResults.Dequeue());
        }

        public int OwnChannelCalls { get; private set; }

        public Task<Result<IReadOnlyList<YouTubeUpcomingBroadcast>>> GetUpcomingBroadcastsAsync(
            string accessToken,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success<IReadOnlyList<YouTubeUpcomingBroadcast>>([]));

        public Task<Result<YouTubeOwnChannel>> GetOwnChannelAsync(
            string accessToken,
            CancellationToken cancellationToken = default
        )
        {
            OwnChannelCalls++;
            return Task.FromResult(
                Result.Success(new YouTubeOwnChannel("UCstreamer", "Streamer YT"))
            );
        }

        public List<string> SentMessages { get; } = [];

        public Task<Result> SendMessageAsync(
            string accessToken,
            string liveChatId,
            string text,
            CancellationToken cancellationToken = default
        )
        {
            SentMessages.Add(text);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<string>> BanUserAsync(
            string accessToken,
            string liveChatId,
            string bannedChannelId,
            int? durationSeconds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success("ban-1"));

        public Task<Result> UnbanUserAsync(
            string accessToken,
            string banId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success());

        public Task<Result<string>> UpdateActiveBroadcastTitleAsync(
            string accessToken,
            string title,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(title));

        public Task<Result> DeleteMessageAsync(
            string accessToken,
            string messageId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success());

        public Task<Result<YouTubeLiveChatModeratorPage>> ListModeratorsAsync(
            string accessToken,
            string liveChatId,
            string? pageToken,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(new YouTubeLiveChatModeratorPage([], null)));

        public Task<Result<string>> AddModeratorAsync(
            string accessToken,
            string liveChatId,
            string moderatorChannelId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success("mod-1"));

        public Task<Result> RemoveModeratorAsync(
            string accessToken,
            string moderatorId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success());
    }

    private sealed class FixedTokenProvider(string? token) : IYouTubeAccessTokenProvider
    {
        public Task<string?> GetAccessTokenAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(token);
    }

    /// <summary>
    /// This worker-seam suite proves chat-message publishing, not sticker images (S-YT-STICKER-IMAGE
    /// covers that separately) — a stand-in that never resolves keeps the DI graph complete.
    /// </summary>
    private sealed class KeyedColorAssignment
        : NomNomzBot.Application.Chat.Services.IChatColorAssignmentService
    {
        public Task<string?> ResolveAsync(
            Guid broadcasterId,
            string provider,
            string userId,
            string? lineColor,
            CancellationToken ct = default
        ) => Task.FromResult<string?>($"assigned-{provider}-{userId}");
    }

    private sealed class NoOpStickerAssetResolver : IYouTubeSuperStickerAssetResolver
    {
        public Task<string?> ResolveAssetUrlAsync(
            Guid broadcasterId,
            string stickerId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<string?>(null);
    }

    /// <summary>
    /// A hand-written <see cref="IBotSelfEchoGuard"/> double mirroring the real
    /// <c>BotSelfEchoGuard</c>'s two-signal decision (identity match on (provider, senderId), else the
    /// <see cref="BotEmittedLine"/> marker) WITHOUT touching the DB — the test fake <c>AuthDbContext</c>
    /// used across this suite deliberately does not support <c>ChannelBotAuthorizations</c>/
    /// <c>BotAccounts</c> (see <c>Identity/AuthTestContext.cs</c>); the DB-backed resolution itself is
    /// proven separately in <c>BotSelfEchoGuardTests</c>.
    /// </summary>
    private sealed class FakeBotSelfEchoGuard : IBotSelfEchoGuard
    {
        public (string Provider, string SenderId)? DedicatedBotIdentity { get; init; }

        public Task<bool> ShouldSuppressAsync(
            Guid tenantId,
            string provider,
            string senderId,
            string message,
            CancellationToken cancellationToken = default
        )
        {
            if (
                DedicatedBotIdentity is { } identity
                && string.Equals(identity.Provider, provider, StringComparison.OrdinalIgnoreCase)
                && string.Equals(identity.SenderId, senderId, StringComparison.Ordinal)
            )
                return Task.FromResult(true);

            return Task.FromResult(BotEmittedLine.IsMarked(message));
        }
    }

    /// <summary>
    /// S037 — a throwing tick used to skip its inter-tick delay (the delay sat INSIDE the try, so an
    /// exception jumped straight past it), spinning the loop hot against whatever just failed. The delay
    /// now runs whether the tick threw or not: a second attempt must NOT happen until a full
    /// <c>TickInterval</c> (5s) has elapsed on the (fake, controllable) clock.
    /// </summary>
    [Fact]
    public async Task ExecuteAsync_WhenTickThrows_StillWaitsTheFullIntervalBeforeRetrying()
    {
        TimerCountingTimeProvider clock = new(Start);
        ThrowingScopeFactory scopeFactory = new();

        YouTubeLiveChatPollWorker worker = new(
            scopeFactory,
            NSubstitute.Substitute.For<IYouTubeLiveChatClient>(),
            NSubstitute.Substitute.For<IYouTubeLiveChatSessionRegistry>(),
            new MemoryCache(new MemoryCacheOptions()),
            clock,
            NullLogger<YouTubeLiveChatPollWorker>.Instance
        );

        using CancellationTokenSource cts = new();
        await worker.StartAsync(cts.Token);
        try
        {
            await TestWait.UntilAsync(() => scopeFactory.CallCount >= 1, "the first tick");
            await clock.WaitForTimersAsync(1);
            scopeFactory.CallCount.Should().Be(1);

            // Advancing LESS than the 5s interval must not release the delay — no second tick yet.
            clock.Advance(TimeSpan.FromSeconds(4));
            await Task.Delay(50, CancellationToken.None);
            scopeFactory.CallCount.Should().Be(1, "the failing tick's delay has not elapsed yet");

            // Crossing the interval releases the delay and the loop retries exactly once more.
            clock.Advance(TimeSpan.FromSeconds(1));
            await TestWait.UntilAsync(() => scopeFactory.CallCount >= 2, "the retry tick");
            scopeFactory.CallCount.Should().Be(2);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>A scope factory that always fails to create a scope — simulates a throwing tick.</summary>
    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public int CallCount { get; private set; }

        public IServiceScope CreateScope()
        {
            CallCount++;
            throw new InvalidOperationException("scope boom");
        }
    }
}
