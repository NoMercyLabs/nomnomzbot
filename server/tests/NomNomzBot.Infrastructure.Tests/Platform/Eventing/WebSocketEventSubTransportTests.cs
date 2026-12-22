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

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Platform.Security;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// Behavior tests for the WebSocket EventSub transport lifecycle, driven over an in-memory channel (no real
/// socket, no Twitch). Each test proves a consequence: welcome captures the session id and signals the sink to
/// (re)register; a server reconnect swaps to the new channel and signals a fresh welcome without losing the
/// subscription intent; a keepalive timeout (virtual time) tears down and reconnects with backoff; a revocation
/// frame reaches the sink with the subscription id + status.
/// </summary>
public sealed class WebSocketEventSubTransportTests
{
    private static string Welcome(string sessionId, int keepaliveSeconds = 30) =>
        "{\"metadata\":{\"message_id\":\"w-"
        + sessionId
        + "\",\"message_type\":\"session_welcome\",\"message_timestamp\":\"2026-06-20T12:00:00Z\"},"
        + "\"payload\":{\"session\":{\"id\":\""
        + sessionId
        + "\",\"status\":\"connected\",\"keepalive_timeout_seconds\":"
        + keepaliveSeconds
        + "}}}";

    private static string ReconnectFrame(string url) =>
        "{\"metadata\":{\"message_id\":\"r-1\",\"message_type\":\"session_reconnect\",\"message_timestamp\":\"2026-06-20T12:01:00Z\"},"
        + "\"payload\":{\"session\":{\"id\":\"sess\",\"status\":\"reconnecting\",\"reconnect_url\":\""
        + url
        + "\"}}}";

    private const string NotificationFrame = """
        {"metadata":{"message_id":"n-1","message_type":"notification","message_timestamp":"2026-06-20T12:02:00Z"},
         "payload":{"subscription":{"id":"sub-1","type":"channel.follow","version":"2","status":"enabled"},
                    "event":{"broadcaster_user_id":"twitch-9","user_id":"42"}}}
        """;

    // user.update carries no broadcaster_user_id at all — only user_id, the subscribed user's own identity.
    private const string UserUpdateNotificationFrame = """
        {"metadata":{"message_id":"n-2","message_type":"notification","message_timestamp":"2026-06-20T12:02:30Z"},
         "payload":{"subscription":{"id":"sub-2","type":"user.update","version":"1","status":"enabled"},
                    "event":{"user_id":"twitch-user-42","user_login":"someone","user_name":"Someone","description":""}}}
        """;

    // user.whisper.message names the recipient to_user_id (not user_id) — the transport must fall back to it too.
    private const string WhisperNotificationFrame = """
        {"metadata":{"message_id":"n-3","message_type":"notification","message_timestamp":"2026-06-20T12:02:45Z"},
         "payload":{"subscription":{"id":"sub-3","type":"user.whisper.message","version":"1","status":"enabled"},
                    "event":{"whisper_id":"w-1","from_user_id":"twitch-9","to_user_id":"twitch-recipient-7",
                             "whisper":{"text":"hi"}}}}
        """;

    private const string RevocationFrame = """
        {"metadata":{"message_id":"v-1","message_type":"revocation","message_timestamp":"2026-06-20T12:03:00Z"},
         "payload":{"subscription":{"id":"sub-1","type":"channel.follow","version":"2","status":"authorization_revoked"},
                    "event":{"broadcaster_user_id":"twitch-9"}}}
        """;

    private static WebSocketEventSubTransport NewTransport(
        ScriptedChannelFactory factory,
        FakeTimeProvider clock,
        CapturingSink sink
    )
    {
        WebSocketEventSubTransport transport = new(
            factory,
            new SingleServiceScopeFactory(new NoopHelixTransport()),
            new EventSubConditionBuilder(),
            clock,
            NullLogger<WebSocketEventSubTransport>.Instance,
            TestSanction.Held()
        );
        transport.BindSink(sink);
        return transport;
    }

    [Fact]
    public async Task SessionWelcome_CapturesSessionId_AndSignalsSinkToRegister()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        // idleAfterScript: this test proves welcome capture, not the post-welcome close/backoff behavior (S033
        // covers that separately) — an idle channel keeps the session alive so SessionId stays "session-A"
        // instead of the connection immediately cycling into its next (unexpectedly-closed) reconnect attempt.
        ScriptedChannel channel = new([Welcome("session-A")], idleAfterScript: true);
        ScriptedChannelFactory factory = new(channel);
        WebSocketEventSubTransport transport = NewTransport(factory, clock, sink);

        Result<EventSubTransportHandle> handle = await transport.StartAsync();

        handle.IsSuccess.Should().BeTrue(handle.ErrorMessage);
        handle.Value.SessionId.Should().Be("session-A", "the welcome's session id is captured");
        transport.SessionId.Should().Be("session-A");

        // The fresh welcome triggers exactly one re-registration signal carrying the new session id.
        await sink.WaitForWelcomesAsync(1);
        sink.Welcomes.Should().ContainSingle().Which.Should().Be("session-A");

        await transport.StopAsync();
    }

    [Fact]
    public async Task Notification_IsForwardedToSink_WithTypeAndBroadcasterAndEvent()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        ScriptedChannel channel = new([Welcome("session-A"), NotificationFrame]);
        WebSocketEventSubTransport transport = NewTransport(new(channel), clock, sink);

        await transport.StartAsync();
        await sink.WaitForNotificationsAsync(1);

        CapturedNotification notification = sink.Notifications.Should().ContainSingle().Subject;
        notification.SubscriptionType.Should().Be("channel.follow");
        notification.SubscriptionVersion.Should().Be("2");
        notification
            .TwitchBroadcasterUserId.Should()
            .Be("twitch-9", "the broadcaster id is read from the event");
        notification.Event.GetProperty("user_id").GetString().Should().Be("42");

        await transport.StopAsync();
    }

    [Fact]
    public async Task Notification_UserUpdate_ResolvesTenantFromUserId_NotBroadcasterUserId()
    {
        // user.update's event has no broadcaster_user_id — the transport must fall back to user_id so the
        // notification still resolves to a tenant instead of being silently dropped as "unknown channel".
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        ScriptedChannel channel = new([Welcome("session-A"), UserUpdateNotificationFrame]);
        WebSocketEventSubTransport transport = NewTransport(new(channel), clock, sink);

        await transport.StartAsync();
        await sink.WaitForNotificationsAsync(1);

        CapturedNotification notification = sink.Notifications.Should().ContainSingle().Subject;
        notification.SubscriptionType.Should().Be("user.update");
        notification.TwitchBroadcasterUserId.Should().Be("twitch-user-42");

        await transport.StopAsync();
    }

    [Fact]
    public async Task Notification_Whisper_ResolvesTenantFromToUserId()
    {
        // user.whisper.message names the recipient to_user_id (neither user_id nor broadcaster_user_id) — the
        // transport's fallback chain must reach it too.
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        ScriptedChannel channel = new([Welcome("session-A"), WhisperNotificationFrame]);
        WebSocketEventSubTransport transport = NewTransport(new(channel), clock, sink);

        await transport.StartAsync();
        await sink.WaitForNotificationsAsync(1);

        CapturedNotification notification = sink.Notifications.Should().ContainSingle().Subject;
        notification.SubscriptionType.Should().Be("user.whisper.message");
        notification.TwitchBroadcasterUserId.Should().Be("twitch-recipient-7");

        await transport.StopAsync();
    }

    [Fact]
    public async Task SessionReconnect_SwapsChannel_AndReRegistersOnTheNewSession()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();

        // First channel: welcome (A) then a reconnect pointing at the second channel's URL.
        ScriptedChannel first = new([
            Welcome("session-A"),
            ReconnectFrame("wss://reconnect.example/ws"),
        ]);
        // Second channel: a fresh welcome (B) — the swapped connection. Idle after so the test's SessionId
        // assertion below observes the settled session, not an immediately-following unexpected-close cycle.
        ScriptedChannel second = new([Welcome("session-B")], idleAfterScript: true);
        ScriptedChannelFactory factory = new(first, second);
        WebSocketEventSubTransport transport = NewTransport(factory, clock, sink);

        await transport.StartAsync();

        // The transport must connect the reconnect URL (the swap) and surface the new session's welcome.
        await sink.WaitForWelcomesAsync(2);
        sink.Welcomes.Should().Equal("session-A", "session-B");
        // Only the welcome on the reconnect URL is a handoff, and it names the session it replaces — the sink
        // relies on that to skip delete-all + re-create-all (Twitch migrates the subscriptions itself).
        sink.Handoffs.Should().Equal(null, "session-A");
        factory.ConnectedUrls.Should().Contain(u => u.AbsoluteUri.Contains("reconnect.example"));
        transport
            .SessionId.Should()
            .Be("session-B", "the swapped session is now active — no subscription gap");

        await transport.StopAsync();
    }

    [Fact]
    public async Task KeepaliveTimeout_TearsDownAndReconnects_WithBackoff()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();

        // First channel: welcome then go silent (idle) so the keepalive timer fires.
        ScriptedChannel first = new(
            [Welcome("session-A", keepaliveSeconds: 10)],
            idleAfterScript: true
        );
        // Second channel: a fresh welcome after the reconnect.
        ScriptedChannel second = new([Welcome("session-B")]);
        ScriptedChannelFactory factory = new(first, second);
        WebSocketEventSubTransport transport = NewTransport(factory, clock, sink);

        await transport.StartAsync();
        await sink.WaitForWelcomesAsync(1);

        // Drive virtual time forward in steps until the keepalive timer fires, the channel is torn down, the
        // backoff elapses, and the transport reconnects to a fresh welcome. Stepping (rather than one big jump)
        // is robust to whether the idle receive's keepalive timer was armed before or after a given advance.
        for (int i = 0; i < 40 && sink.Welcomes.Count < 2; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(25);
        }

        sink.Welcomes.Should().Equal("session-A", "session-B");
        first.WasDisposed.Should().BeTrue("the timed-out channel is torn down");
        factory
            .ConnectedUrls.Count.Should()
            .BeGreaterThanOrEqualTo(2, "a reconnect opened a second channel");

        await transport.StopAsync();
    }

    [Fact]
    public async Task UnexpectedClose_AppliesExponentialBackoff_AndForwardsADisconnectedNotice()
    {
        // The S033 bug: a server-side Close frame (e.g. Twitch code 4003 "connection unused" / 4004 "reconnect
        // grace expired") was treated identically to a clean "script ended, swap URL" return, resetting backoff
        // to 1s and reconnecting immediately — a tight spin against Twitch. Four successive channels, each
        // delivering one welcome then closing, must now be separated by a DOUBLING backoff (1s, 2s, 4s) — proven
        // by the transport's recorded pre-jitter schedule, not merely "it retried".
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        ScriptedChannelFactory factory = new(
            new ScriptedChannel([Welcome("session-A")]),
            new ScriptedChannel([Welcome("session-B")]),
            new ScriptedChannel([Welcome("session-C")]),
            // Idle after D's welcome: the assertions below read the schedule right after the 4th welcome, and
            // an idle channel keeps that from racing a 4th close/backoff cycle that starts before the read.
            new ScriptedChannel([Welcome("session-D")], idleAfterScript: true)
        );
        WebSocketEventSubTransport transport = NewTransport(factory, clock, sink);

        await transport.StartAsync();

        // Full jitter makes the ACTUAL delay <= the scheduled base backoff, so stepping the virtual clock by 1s
        // at a time — well past the 1+2+4=7s worst case — always crosses whatever fraction was actually drawn.
        for (int i = 0; i < 60 && sink.Welcomes.Count < 4; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(15);
        }

        sink.Welcomes.Should().Equal("session-A", "session-B", "session-C", "session-D");
        sink.Handoffs.Should()
            .OnlyContain(h => h == null, "a reconnect after a drop is a fresh session");

        IReadOnlyList<TimeSpan> schedule = transport.GetBackoffScheduleForOwner(
            EventSubOwnerKeys.Bot
        );
        schedule
            .Should()
            .Equal(
                [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)],
                "each successive unexpected close must double the backoff, never reset it to 1s"
            );

        // The sink learns about the drop (dashboard "degraded" diagnostic) — not just Twitch.
        await sink.WaitForDisconnectsAsync(3);
        sink.Disconnects.Should().HaveCount(3);
        sink.Disconnects.Should().OnlyContain(d => d.OwnerKey == EventSubOwnerKeys.Bot);

        await transport.StopAsync();
    }

    [Fact]
    public async Task A_drop_the_sink_declines_parks_the_session_until_it_is_ensured_again()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new() { KeepReconnecting = false };
        ScriptedChannel first = new([Welcome("session-A")]);
        ScriptedChannelFactory factory = new(
            first,
            new ScriptedChannel([Welcome("session-B")], idleAfterScript: true)
        );
        WebSocketEventSubTransport transport = NewTransport(factory, clock, sink);

        await transport.StartAsync();
        await sink.WaitUntilAsync(() => sink.ReconnectChecks >= 1 && first.WasDisposed);

        // Several full backoff windows pass; a parked session never dials Twitch again on its own.
        for (int i = 0; i < 200; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);
        }

        factory.ConnectedUrls.Should().ContainSingle();
        sink.ReconnectChecks.Should().Be(1);
        sink.Disconnects.Should().BeEmpty("a parked session announces no retry");
        transport.CurrentSessionId(EventSubOwnerKeys.Bot).Should().BeNull();

        // Ensuring it again opens exactly one fresh connection and returns its new session.
        Result<EventSubTransportHandle> reopened = await transport.EnsureSessionAsync(
            EventSubOwnerKeys.Bot
        );

        reopened.IsSuccess.Should().BeTrue(reopened.ErrorMessage);
        reopened.Value.SessionId.Should().Be("session-B");
        factory.ConnectedUrls.Should().HaveCount(2);

        await transport.StopAsync();
    }

    [Fact]
    public async Task Revocation_IsForwardedToSink_WithSubscriptionIdAndStatus()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink sink = new();
        ScriptedChannel channel = new([Welcome("session-A"), RevocationFrame]);
        WebSocketEventSubTransport transport = NewTransport(new(channel), clock, sink);

        await transport.StartAsync();
        await sink.WaitForRevocationsAsync(1);

        CapturedRevocation revocation = sink.Revocations.Should().ContainSingle().Subject;
        revocation.TwitchSubscriptionId.Should().Be("sub-1");
        revocation.SubscriptionType.Should().Be("channel.follow");
        revocation.Status.Should().Be("authorization_revoked");

        await transport.StopAsync();
    }

    private const string ViewerChatFrame = """
        {"metadata":{"message_id":"n-v","message_type":"notification","message_timestamp":"2026-06-20T12:04:00Z"},
         "payload":{"subscription":{"id":"sub-v","type":"channel.chat.message","version":"1","status":"enabled"},
                    "event":{"broadcaster_user_id":"off-bot-7","chatter_user_id":"55","message_id":"m-1",
                             "message":{"text":"hello","fragments":[]}}}}
        """;

    [Fact]
    public async Task A_viewer_session_frame_reaches_only_the_viewer_sink_never_the_bot_pipeline()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink pipeline = new();
        CapturingSink viewerSink = new();
        ScriptedChannel channel = new(
            [Welcome("viewer-session"), ViewerChatFrame],
            idleAfterScript: true
        );
        WebSocketEventSubTransport transport = NewTransport(new(channel), clock, pipeline);
        string ownerKey = EventSubOwnerKeys.Viewer(Guid.NewGuid());

        Result<string> opened = await transport.OpenAsync(ownerKey, viewerSink);
        await viewerSink.WaitForNotificationsAsync(1);

        opened.IsSuccess.Should().BeTrue(opened.ErrorMessage);
        opened.Value.Should().Be("viewer-session");
        viewerSink.Welcomes.Should().ContainSingle().Which.Should().Be("viewer-session");
        CapturedNotification line = viewerSink.Notifications.Should().ContainSingle().Subject;
        line.SubscriptionType.Should().Be("channel.chat.message");
        line.TwitchBroadcasterUserId.Should().Be("off-bot-7");
        pipeline.Welcomes.Should().BeEmpty("a viewer session never registers bot topics");
        pipeline.Notifications.Should().BeEmpty("a viewer's chat never feeds the bot pipeline");

        await transport.StopAsync();
    }

    [Fact]
    public async Task Closing_a_viewer_session_stops_only_that_session()
    {
        FakeTimeProvider clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        CapturingSink pipeline = new();
        CapturingSink viewerSink = new();
        ScriptedChannel botChannel = new([Welcome("bot-session")], idleAfterScript: true);
        ScriptedChannel viewerChannel = new([Welcome("viewer-session")], idleAfterScript: true);
        WebSocketEventSubTransport transport = NewTransport(
            new(botChannel, viewerChannel),
            clock,
            pipeline
        );
        string ownerKey = EventSubOwnerKeys.Viewer(Guid.NewGuid());

        await transport.StartAsync();
        await transport.OpenAsync(ownerKey, viewerSink);
        await transport.CloseAsync(ownerKey);

        viewerChannel.WasDisposed.Should().BeTrue("the viewer's socket is closed");
        transport.CurrentSessionId(ownerKey).Should().BeNull();
        transport.KnownOwnerKeys.Should().NotContain(ownerKey, "a full restart must not reopen it");
        botChannel.WasDisposed.Should().BeFalse("the bot session keeps running");
        transport.CurrentSessionId(EventSubOwnerKeys.Bot).Should().Be("bot-session");

        await transport.StopAsync();
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    private sealed record CapturedNotification(
        string MessageId,
        string SubscriptionType,
        string SubscriptionVersion,
        string TwitchBroadcasterUserId,
        JsonElement Event
    );

    private sealed record CapturedRevocation(
        string TwitchSubscriptionId,
        string SubscriptionType,
        string Status
    );

    private sealed record CapturedDisconnect(
        string OwnerKey,
        string? SessionId,
        string Reason,
        TimeSpan NextRetryIn
    );

    private sealed class CapturingSink : IEventSubNotificationSink
    {
        private readonly ConcurrentQueue<string> _welcomes = new();
        private readonly ConcurrentQueue<string?> _handoffs = new();
        private int _reconnectChecks;
        private readonly ConcurrentQueue<CapturedNotification> _notifications = new();
        private readonly ConcurrentQueue<CapturedRevocation> _revocations = new();
        private readonly ConcurrentQueue<CapturedDisconnect> _disconnects = new();

        public IReadOnlyList<string> Welcomes => [.. _welcomes];

        /// <summary>Each welcome's handoff-from session id, in welcome order (null = fresh session).</summary>
        public IReadOnlyList<string?> Handoffs => [.. _handoffs];

        /// <summary>The answer every post-drop reconnect check gets; false parks the session.</summary>
        public bool KeepReconnecting { get; set; } = true;

        public int ReconnectChecks => Volatile.Read(ref _reconnectChecks);
        public IReadOnlyList<CapturedNotification> Notifications => [.. _notifications];
        public IReadOnlyList<CapturedRevocation> Revocations => [.. _revocations];
        public IReadOnlyList<CapturedDisconnect> Disconnects => [.. _disconnects];

        public Task OnSessionWelcomeAsync(
            string sessionId,
            string ownerKey,
            string? handoffFromSessionId,
            CancellationToken ct
        )
        {
            _welcomes.Enqueue(sessionId);
            _handoffs.Enqueue(handoffFromSessionId);
            return Task.CompletedTask;
        }

        public Task<bool> ShouldReconnectAsync(string ownerKey, CancellationToken ct)
        {
            Interlocked.Increment(ref _reconnectChecks);
            return Task.FromResult(KeepReconnecting);
        }

        public Task OnNotificationAsync(
            string messageId,
            DateTimeOffset messageTimestamp,
            string subscriptionType,
            string subscriptionVersion,
            string subscriptionId,
            string twitchBroadcasterUserId,
            JsonElement @event,
            CancellationToken ct
        )
        {
            _notifications.Enqueue(
                new(
                    messageId,
                    subscriptionType,
                    subscriptionVersion,
                    twitchBroadcasterUserId,
                    @event.Clone()
                )
            );
            return Task.CompletedTask;
        }

        public Task OnRevocationAsync(
            string twitchSubscriptionId,
            string subscriptionType,
            string status,
            string twitchBroadcasterUserId,
            CancellationToken ct
        )
        {
            _revocations.Enqueue(new(twitchSubscriptionId, subscriptionType, status));
            return Task.CompletedTask;
        }

        public Task OnSessionDisconnectedAsync(
            string ownerKey,
            string? sessionId,
            string reason,
            TimeSpan nextRetryIn,
            CancellationToken ct
        )
        {
            _disconnects.Enqueue(new(ownerKey, sessionId, reason, nextRetryIn));
            return Task.CompletedTask;
        }

        public Task WaitForWelcomesAsync(int count) => WaitUntil(() => _welcomes.Count >= count);

        public Task WaitForNotificationsAsync(int count) =>
            WaitUntil(() => _notifications.Count >= count);

        public Task WaitForRevocationsAsync(int count) =>
            WaitUntil(() => _revocations.Count >= count);

        public Task WaitForDisconnectsAsync(int count) =>
            WaitUntil(() => _disconnects.Count >= count);

        public Task WaitUntilAsync(Func<bool> predicate) => WaitUntil(predicate);

        private static async Task WaitUntil(Func<bool> predicate)
        {
            for (int i = 0; i < 200 && !predicate(); i++)
                await Task.Delay(25);
            predicate().Should().BeTrue("the awaited condition was reached within the timeout");
        }
    }

    private sealed class ScriptedChannelFactory : IWebSocketChannelFactory
    {
        private readonly Queue<ScriptedChannel> _channels;
        private readonly ConcurrentQueue<Uri> _connected = new();
        private int _connections;

        public ScriptedChannelFactory(params ScriptedChannel[] channels) =>
            _channels = new(channels);

        public IReadOnlyList<Uri> ConnectedUrls => [.. _connected];

        public Task<IWebSocketChannel> ConnectAsync(Uri uri, CancellationToken cancellationToken)
        {
            _connected.Enqueue(uri);
            Interlocked.Increment(ref _connections);
            ScriptedChannel channel =
                _channels.Count > 0 ? _channels.Dequeue() : new([], idleAfterScript: true);
            return Task.FromResult<IWebSocketChannel>(channel);
        }

        public async Task WaitForConnectionsAsync(int count)
        {
            for (int i = 0; i < 200 && Volatile.Read(ref _connections) < count; i++)
                await Task.Delay(25);
        }
    }

    /// <summary>
    /// An in-memory <see cref="IWebSocketChannel"/> that yields a fixed script of frames, then either closes
    /// the connection (default — drives a clean reconnect) or blocks forever (idle — lets the keepalive timer
    /// fire). Records disposal so a test can assert the channel was torn down.
    /// </summary>
    private sealed class ScriptedChannel(IReadOnlyList<string> frames, bool idleAfterScript = false)
        : IWebSocketChannel
    {
        private readonly Queue<string> _frames = new(frames);
        private readonly TaskCompletionSource _idle = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public bool WasDisposed { get; private set; }

        public async Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer,
            CancellationToken cancellationToken
        )
        {
            if (_frames.Count > 0)
            {
                byte[] payload = Encoding.UTF8.GetBytes(_frames.Dequeue());
                payload.CopyTo(buffer.Array!, buffer.Offset);
                return new(payload.Length, WebSocketMessageType.Text, true);
            }

            if (!idleAfterScript)
                return new(0, WebSocketMessageType.Close, true);

            // Idle: block until the keepalive timer cancels the token (or shutdown cancels it).
            await using (cancellationToken.Register(() => _idle.TrySetResult()))
                await _idle.Task;
            cancellationToken.ThrowIfCancellationRequested();
            return new(0, WebSocketMessageType.Close, true);
        }

        public ValueTask DisposeAsync()
        {
            WasDisposed = true;
            _idle.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A no-op Helix transport — the lifecycle tests exercise the receive loop, not subscription HTTP.</summary>
    private sealed class NoopHelixTransport : ITwitchHelixTransport
    {
        public Task<Result<T>> GetSingleAsync<T>(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Failure<T>("not used", "NOT_FOUND"));

        public Task<Result<IReadOnlyList<T>>> GetListAsync<T>(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success<IReadOnlyList<T>>([]));

        public Task<Result<TwitchPage<T>>> GetPageAsync<T>(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success(new TwitchPage<T>([], null, 0)));

        public Task<Result<int>> GetTotalAsync(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success(0));

        public Task<Result<string>> GetRawAsync(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success(""));

        public Task<Result> SendAsync(TwitchHelixRequest request, CancellationToken ct = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<T>> SendWithResultAsync<T>(
            TwitchHelixRequest request,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Failure<T>("not used", "NOT_FOUND"));
    }

    /// <summary>
    /// A real <see cref="IServiceScopeFactory"/> over a one-binding container, mirroring how the singleton
    /// transport resolves the scoped Helix client per call in production (it never captures a scoped service).
    /// </summary>
    private sealed class SingleServiceScopeFactory : IServiceScopeFactory
    {
        private readonly IServiceProvider _provider;

        public SingleServiceScopeFactory(ITwitchHelixTransport helix) =>
            _provider = new ServiceCollection()
                .AddScoped<ITwitchHelixTransport>(_ => helix)
                .BuildServiceProvider();

        public IServiceScope CreateScope() => _provider.CreateScope();
    }
}
