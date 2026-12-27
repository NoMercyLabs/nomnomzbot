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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Enums;
using NomNomzBot.Infrastructure.Platform.Eventing;
using RecordingEventSubTransport = NomNomzBot.Infrastructure.Tests.Platform.Eventing.TwitchEventSubReconnectTests.RecordingEventSubTransport;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// A channel that banned or disconnected the bot costs Twitch nothing while that lasts, recovers without a
/// restart, and touches no other channel and not the shared bot's own session.
/// </summary>
public sealed class BotChannelAccessEventSubTests
{
    private const string ChatMessage = "channel.chat.message";
    private const string Follow = "channel.follow";
    private const string BotId = "900";
    private static readonly string[] Scopes = ["moderator:read:followers", "channel:bot"];
    private static readonly string[] Topics =
    [
        Follow,
        "channel.cheer",
        .. EventSubConditionBuilder.ChatReadEvents,
    ];

    private readonly Guid _channel = Guid.CreateVersion7();
    private readonly Guid _otherChannel = Guid.CreateVersion7();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    [Fact]
    public async Task A_channel_the_bot_left_gets_no_topic_back_until_the_bot_returns()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await SignedOutAsync(
            transport
        );
        TwitchEventSubReconnectTests.SeedConnection(db, _otherChannel, Scopes);
        TwitchEventSubReconnectTests.SeedChannel(db, _otherChannel, AuthEnums.BotChoice.Shared);
        await db.SaveChangesAsync();
        Domain.Identity.Entities.Channel left = await db.Channels.SingleAsync(c =>
            c.Id == _otherChannel
        );
        left.Enabled = false;
        await db.SaveChangesAsync();

        await service.EnsureSubscribedAsync(_otherChannel, Topics);

        transport.CreatedRequests.Should().BeEmpty();

        left.Enabled = true;
        await db.SaveChangesAsync();
        await service.EnsureSubscribedAsync(_otherChannel, Topics);

        transport.CreatedRequests.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_signed_out_channel_opens_no_session_over_many_rounds()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await SignedOutAsync(
            transport
        );

        for (int round = 0; round < 5; round++)
        {
            await service.EnsureSubscribedAsync(_channel, Topics);
            await service.ReconcileAsync(_channel);
            await service.ReconnectAsync();
            bool reopens = await service.ShouldReconnectAsync(
                _channel.ToString(),
                CancellationToken.None
            );
            reopens.Should().BeFalse("Twitch closes a session that can carry no topic");
        }

        transport.EnsuredOwners.Should().NotContain(_channel.ToString());
        transport
            .CreatedRequests.Should()
            .NotContain(r => r.UserAccessTokenOwner == EventSubTokenOwnerKind.Broadcaster);
        db.IntegrationConnections.Single(c => c.BroadcasterId == _channel)
            .Status.Should()
            .Be(AuthEnums.IntegrationStatus.NeedsReauth);
    }

    [Fact]
    public async Task Another_channel_and_the_bots_own_session_keep_working_beside_a_signed_out_channel()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await SignedOutAsync(
            transport
        );
        TwitchEventSubReconnectTests.SeedConnection(db, _otherChannel, Scopes);
        TwitchEventSubReconnectTests.SeedChannel(db, _otherChannel, AuthEnums.BotChoice.Shared);

        Result other = await service.EnsureSubscribedAsync(_otherChannel, Topics);

        other.IsSuccess.Should().BeTrue();
        transport
            .EnsuredOwners.Should()
            .Contain([_otherChannel.ToString(), EventSubOwnerKeys.Bot])
            .And.NotContain(_channel.ToString());
        foreach (string owner in new[] { _otherChannel.ToString(), EventSubOwnerKeys.Bot })
            (await service.ShouldReconnectAsync(owner, CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public async Task A_new_sign_in_resumes_the_topics_even_when_Twitch_had_refused_them()
    {
        bool accepts = false;
        RecordingEventSubTransport transport = new(
            onCreate: (request, handle) => accepts ? Accepted(request, handle) : Refused()
        );
        (TwitchEventSubHostedService service, EventSubTestDbContext db) =
            TwitchEventSubReconnectTests.Build(transport, clock: _clock);
        TwitchEventSubReconnectTests.SeedConnection(db, _channel, Scopes);
        await service.EnsureSubscribedAsync(_channel, [Follow]);
        await SetStatusAsync(db, AuthEnums.IntegrationStatus.NeedsReauth);
        await service.EnsureSubscribedAsync(_channel, [Follow]);

        accepts = true;
        await SetStatusAsync(db, AuthEnums.IntegrationStatus.Connected);
        Result resumed = await service.EnsureSubscribedAsync(_channel, [Follow]);

        resumed.IsSuccess.Should().BeTrue();
        EventSubSubscription follow = await db.EventSubSubscriptions.SingleAsync();
        (follow.Status, follow.Enabled, follow.LastError).Should().Be(("enabled", true, null));
    }

    [Fact]
    public async Task A_banned_bot_asks_only_for_the_message_topic_and_the_ban_stays_known()
    {
        RecordingEventSubTransport transport = new(onCreate: RefuseChatMessage);
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: BotId
        );

        for (int round = 0; round < 3; round++)
        {
            await service.EnsureSubscribedAsync(_channel, Topics);
            _clock.Advance(TimeSpan.FromMinutes(5));
        }

        transport
            .CreatedTypes.Where(EventSubConditionBuilder.ChatReadEvents.Contains)
            .Should()
            .Equal(ChatMessage, ChatMessage, ChatMessage);
        List<EventSubSubscription> chatRows = await ChatRowsAsync(db);
        chatRows.Should().HaveCount(8);
        chatRows
            .Should()
            .OnlyContain(r =>
                r.Status == "revoked" && !r.Enabled && r.LastError == RevokedBotSeed.BannedReason
            );
        // The streamer's own sign-in still works, so their own topics do too.
        transport.CreatedTypes.Should().ContainSingle(t => t == Follow);
    }

    [Fact]
    public async Task A_lifted_ban_brings_every_chat_topic_back_once_the_message_topic_held()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: BotId
        );

        await service.EnsureSubscribedAsync(_channel, Topics);
        (await ChatRowsAsync(db))
            .Should()
            .OnlyContain(
                r => r.LastError == RevokedBotSeed.BannedReason,
                "Twitch may still revoke the topic it just accepted"
            );

        _clock.Advance(TimeSpan.FromMinutes(5));
        await service.EnsureSubscribedAsync(_channel, Topics);

        (await ChatRowsAsync(db))
            .Should()
            .OnlyContain(r => r.Status == "enabled" && r.Enabled && r.LastError == null);
    }

    [Fact]
    public async Task A_ban_survives_a_suspended_and_reopened_channel()
    {
        RecordingEventSubTransport transport = new(onCreate: RefuseChatMessage);
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: BotId
        );

        await service.UnsubscribeAllAsync(_channel);
        await service.EnsureSubscribedAsync(_channel, Topics);

        List<EventSubSubscription> chatRows = await ChatRowsAsync(db);
        chatRows
            .Should()
            .ContainSingle(r => r.EventType == ChatMessage && r.DeletedAt == null)
            .Which.LastError.Should()
            .Be(RevokedBotSeed.BannedReason);
        chatRows.Should().NotContain(r => r.Status == "enabled");
    }

    [Fact]
    public async Task A_ban_of_a_replaced_bot_holds_nothing()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: "old-bot"
        );

        await service.EnsureSubscribedAsync(_channel, Topics);

        (await ChatRowsAsync(db))
            .Should()
            .OnlyContain(r => r.Status == "enabled" && r.LastError == null);
    }

    [Fact]
    public async Task A_ban_in_one_channel_leaves_the_same_bot_working_in_another()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: BotId
        );
        TwitchEventSubReconnectTests.SeedConnection(db, _otherChannel, Scopes);
        TwitchEventSubReconnectTests.SeedChannel(db, _otherChannel, AuthEnums.BotChoice.Shared);

        Result other = await service.EnsureSubscribedAsync(_otherChannel, Topics);

        other.IsSuccess.Should().BeTrue();
        transport.CreatedTypes.Should().BeEquivalentTo(Topics);
    }

    [Fact]
    public async Task A_banned_bot_that_was_taken_out_leaves_the_chat_to_the_streamer_at_once()
    {
        RecordingEventSubTransport transport = new();
        (TwitchEventSubHostedService service, EventSubTestDbContext db) = await BannedAsync(
            transport,
            bannedBotId: BotId
        );
        (await db.Channels.SingleAsync()).BotChoice = AuthEnums.BotChoice.Streamer;
        await db.SaveChangesAsync();

        await service.EnsureSubscribedAsync(_channel, Topics);

        List<EventSubSubscription> chatRows = await ChatRowsAsync(db);
        chatRows.Should().HaveCount(8);
        chatRows.Should().OnlyContain(r => r.Status == "enabled" && r.LastError == null);
        transport
            .CreatedRequests.Should()
            .OnlyContain(r => r.UserAccessTokenOwner == EventSubTokenOwnerKind.Broadcaster);
    }

    private async Task<(TwitchEventSubHostedService, EventSubTestDbContext)> SignedOutAsync(
        RecordingEventSubTransport transport
    )
    {
        (TwitchEventSubHostedService service, EventSubTestDbContext db) =
            TwitchEventSubReconnectTests.Build(transport, clock: _clock);
        TwitchEventSubReconnectTests.SeedPlatformBot(db, BotId);
        TwitchEventSubReconnectTests.SeedConnection(db, _channel, Scopes);
        TwitchEventSubReconnectTests.SeedChannel(db, _channel, AuthEnums.BotChoice.Shared);
        await service.EnsureSubscribedAsync(_channel, Topics);
        await SetStatusAsync(db, AuthEnums.IntegrationStatus.NeedsReauth);
        transport.EnsuredOwners.Clear();
        transport.CreatedRequests.Clear();
        return (service, db);
    }

    private async Task<(TwitchEventSubHostedService, EventSubTestDbContext)> BannedAsync(
        RecordingEventSubTransport transport,
        string bannedBotId
    )
    {
        (TwitchEventSubHostedService service, EventSubTestDbContext db) =
            TwitchEventSubReconnectTests.Build(transport, clock: _clock);
        TwitchEventSubReconnectTests.SeedPlatformBot(db, BotId);
        TwitchEventSubReconnectTests.SeedConnection(db, _channel, Scopes);
        TwitchEventSubReconnectTests.SeedChannel(db, _channel, AuthEnums.BotChoice.Shared);
        await RevokedBotSeed.BanAsync(db, _channel, bannedBotId, _clock.GetUtcNow().UtcDateTime);
        return (service, db);
    }

    private async Task SetStatusAsync(EventSubTestDbContext db, string status)
    {
        IntegrationConnection connection = await db.IntegrationConnections.SingleAsync(c =>
            c.BroadcasterId == _channel
        );
        connection.Status = status;
        await db.SaveChangesAsync();
    }

    private async Task<List<EventSubSubscription>> ChatRowsAsync(EventSubTestDbContext db)
    {
        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .Where(r => r.BroadcasterId == _channel)
            .ToListAsync();
        return [.. rows.Where(r => EventSubConditionBuilder.ChatReadEvents.Contains(r.EventType))];
    }

    private static Result<TwitchSubscriptionResult> RefuseChatMessage(
        EventSubSubscriptionRequest request,
        EventSubTransportHandle handle
    ) =>
        (request.EventType == ChatMessage) switch
        {
            true => Refused(),
            false => Accepted(request, handle),
        };

    private static Result<TwitchSubscriptionResult> Refused() =>
        Result.Failure<TwitchSubscriptionResult>(
            "Twitch request failed (403).",
            TwitchErrorCodes.Forbidden,
            "subscription missing proper authorization"
        );

    private static Result<TwitchSubscriptionResult> Accepted(
        EventSubSubscriptionRequest request,
        EventSubTransportHandle handle
    ) =>
        Result.Success(
            new TwitchSubscriptionResult
            {
                TwitchSubscriptionId = $"tw-{request.EventType}",
                Type = request.EventType,
                Version = request.Version,
                Status = "enabled",
                Cost = 0,
                SessionId = handle.SessionId,
            }
        );
}
