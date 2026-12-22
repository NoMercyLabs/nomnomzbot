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
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A moderator reads the chat of the channels they moderate, on their own token: the coordinator subscribes the
/// eight chat-read topics per channel with the moderator as user_id, forwards the frames to the bot pipeline,
/// holds one reader per channel, and reports why a channel is not read.
/// </summary>
public sealed class ModeratorChatCoordinatorTests
{
    private static readonly string[] ChatReadTopics =
    [
        "channel.chat.message",
        "channel.chat.notification",
        "channel.chat.message_delete",
        "channel.chat.clear",
        "channel.chat.clear_user_messages",
        "channel.chat_settings.update",
        "channel.chat.user_message_hold",
        "channel.chat.user_message_update",
    ];

    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();
    private readonly FakeSessions _sessions = new();
    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 11, 4, 15, 0, 0, TimeSpan.Zero)
    );
    private readonly CapturingPipeline _pipeline = new();
    private readonly Dictionary<Guid, Moderator> _moderators = [];
    private readonly Dictionary<string, Guid> _tenants = [];
    private readonly HashSet<string> _onboarded = [];
    private readonly IChannelService _channels = Substitute.For<IChannelService>();
    private readonly IUserService _users = Substitute.For<IUserService>();
    private readonly IMembershipService _memberships = Substitute.For<IMembershipService>();
    private readonly List<(string TwitchId, Guid OwnerUserId)> _ensured = [];
    private readonly Dictionary<string, ProvisionStep> _provisionFailures = [];

    /// <summary>The place where provisioning a moderated channel's tenant can break.</summary>
    public enum ProvisionStep
    {
        OwnerUser,
        OwnerIdMalformed,
        Tenant,
        TenantRead,
    }

    private sealed class Moderator
    {
        public required string TwitchId { get; init; }
        public List<string> Channels { get; set; } = [];
        public bool HasScope { get; set; } = true;
        public string? ListErrorCode { get; set; }
    }

    private ModeratorChatCoordinator NewCoordinator()
    {
        ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
        ITwitchTokenResolver tokens = Substitute.For<ITwitchTokenResolver>();
        IOperatorModeratedChannelResolver moderated =
            Substitute.For<IOperatorModeratedChannelResolver>();
        foreach ((Guid userId, Moderator mod) in _moderators)
        {
            identity
                .GetTwitchUserIdAsync(userId, Arg.Any<CancellationToken>())
                .Returns(mod.TwitchId);
            tokens
                .HasUserScopeAsync(userId, TwitchScopes.UserReadChat, Arg.Any<CancellationToken>())
                .Returns(_ => mod.HasScope);
            moderated
                .ResolveCompleteAsync(userId, Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(ListFor(mod)));
        }
        _memberships
            .RemoveLostTwitchModerationAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlySet<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        _users
            .GetOrCreateAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult(UserFor(call.ArgAt<string>(0))));
        _channels
            .EnsureModeratedTenantAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string twitchId = call.ArgAt<string>(0);
                _ensured.Add((twitchId, call.ArgAt<Guid>(3)));
                return Task.FromResult(
                    FailsAt(twitchId, ProvisionStep.Tenant) switch
                    {
                        true => Result.Failure<Guid>(
                            "tenant insert failed",
                            "TENANT_INSERT_FAILED"
                        ),
                        false => Result.Success(TenantOf(twitchId)),
                    }
                );
            });
        _channels
            .GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(RowFor(call.ArgAt<string>(0))));

        IServiceScopeFactory scopes = new ServiceCollection()
            .AddScoped(_ => identity)
            .AddScoped(_ => tokens)
            .AddScoped(_ => moderated)
            .AddScoped(_ => _users)
            .AddScoped(_ => _channels)
            .AddScoped(_ => _memberships)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        return new(
            _sessions,
            _pipeline,
            scopes,
            NullLogger<ModeratorChatCoordinator>.Instance,
            _time
        );
    }

    private static Result<IReadOnlyList<TwitchModeratedChannel>> ListFor(Moderator mod)
    {
        if (mod.ListErrorCode is not null)
            return Result.Failure<IReadOnlyList<TwitchModeratedChannel>>(
                "listing failed",
                mod.ListErrorCode
            );

        // The operator's own channel always comes first (IOperatorModeratedChannelResolver).
        List<TwitchModeratedChannel> list = [new(mod.TwitchId, "own", "Own")];
        list.AddRange(
            mod.Channels.Select(id => new TwitchModeratedChannel(id, $"login-{id}", $"Name {id}"))
        );
        return Result.Success<IReadOnlyList<TwitchModeratedChannel>>(list);
    }

    private bool FailsAt(string twitchId, ProvisionStep step) =>
        _provisionFailures.TryGetValue(twitchId, out ProvisionStep failing) && failing == step;

    private Result<UserDto> UserFor(string twitchId)
    {
        if (FailsAt(twitchId, ProvisionStep.OwnerUser))
            return Result.Failure<UserDto>("user insert failed", "USER_INSERT_FAILED");

        UserDto owner = OwnerOf(twitchId);
        return Result.Success(
            FailsAt(twitchId, ProvisionStep.OwnerIdMalformed) switch
            {
                true => owner with { Id = "not-a-guid" },
                false => owner,
            }
        );
    }

    private Result<ChannelDto> RowFor(string tenantId)
    {
        string twitchId = _tenants.First(t => t.Value.ToString() == tenantId).Key;
        return FailsAt(twitchId, ProvisionStep.TenantRead) switch
        {
            true => Result.Failure<ChannelDto>("channel row unreadable", "CHANNEL_READ_FAILED"),
            false => Result.Success(ChannelOf(tenantId)),
        };
    }

    private static UserDto OwnerOf(string twitchId) =>
        new(
            Guid.Parse($"00000000-0000-0000-0000-{int.Parse(twitchId.Replace("ch-", "0")):D12}")
                .ToString(),
            $"login-{twitchId}",
            $"Name {twitchId}",
            null,
            null,
            DateTime.UtcNow,
            DateTime.UtcNow
        );

    private Guid TenantOf(string twitchId)
    {
        if (!_tenants.TryGetValue(twitchId, out Guid tenant))
            _tenants[twitchId] = tenant = Guid.NewGuid();
        return tenant;
    }

    private ChannelDto ChannelOf(string tenantId)
    {
        string twitchId = _tenants.First(t => t.Value.ToString() == tenantId).Key;
        return new(
            tenantId,
            $"login-{twitchId}",
            $"Name {twitchId}",
            null,
            false,
            _onboarded.Contains(twitchId),
            null,
            null,
            null,
            null,
            "free",
            null,
            DateTime.UtcNow
        );
    }

    private Guid AddModerator(string twitchId, params string[] channels)
    {
        Guid userId = twitchId == "alice-tw" ? _alice : _bob;
        _moderators[userId] = new() { TwitchId = twitchId, Channels = [.. channels] };
        return userId;
    }

    private static Task Notify(IEventSubNotificationSink sink, string type, string channel) =>
        sink.OnNotificationAsync(
            "n-1",
            new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero),
            type,
            "1",
            "test-subscription",
            channel,
            JsonDocument.Parse("{}").RootElement,
            CancellationToken.None
        );

    [Fact]
    public async Task A_requested_sync_starts_reading_the_moderated_channel()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.RequestSyncAsync(alice);

        _sessions
            .Opened.Should()
            .ContainSingle()
            .Which.Should()
            .Be(EventSubOwnerKeys.Moderator(alice));
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(ModeratorChatReaderState.Reading);
    }

    [Fact]
    public async Task A_second_request_within_five_minutes_does_not_sync_again_and_a_later_one_does()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.RequestSyncAsync(alice);
        _moderators[alice].Channels.Add("ch-2");

        _time.Advance(TimeSpan.FromMinutes(4));
        await coordinator.RequestSyncAsync(alice);
        coordinator.Snapshot().Select(s => s.TwitchBroadcasterId).Should().BeEquivalentTo(["ch-1"]);

        _time.Advance(TimeSpan.FromMinutes(1));
        await coordinator.RequestSyncAsync(alice);
        coordinator
            .Snapshot()
            .Select(s => s.TwitchBroadcasterId)
            .Should()
            .BeEquivalentTo(["ch-1", "ch-2"]);
    }

    [Fact]
    public async Task A_moderated_channel_gets_all_eight_chat_read_topics_with_the_moderator_as_user_id()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        _sessions
            .Opened.Should()
            .ContainSingle()
            .Which.Should()
            .Be(EventSubOwnerKeys.Moderator(alice));
        _sessions.Subscriptions.Select(s => s.EventType).Should().BeEquivalentTo(ChatReadTopics);
        foreach (CapturedSubscription sub in _sessions.Subscriptions)
        {
            sub.ViewerUserId.Should().Be(alice, "the moderator's own token creates it");
            sub.Version.Should().Be("1");
            sub.Condition.Should()
                .BeEquivalentTo(
                    new Dictionary<string, string>
                    {
                        ["broadcaster_user_id"] = "ch-1",
                        ["user_id"] = "alice-tw",
                    }
                );
        }

        _ensured.Should().ContainSingle().Which.TwitchId.Should().Be("ch-1");
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                new ModeratorChatReaderStatus("ch-1", ModeratorChatReaderState.Reading, alice, null)
            );
    }

    [Fact]
    public async Task A_frame_of_a_held_channel_reaches_the_pipeline_and_a_frame_of_another_channel_does_not()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);

        await Notify(
            _sessions.SinkFor(EventSubOwnerKeys.Moderator(alice)),
            "channel.chat.message",
            "ch-1"
        );
        await Notify(
            _sessions.SinkFor(EventSubOwnerKeys.Moderator(alice)),
            "channel.chat.message",
            "ch-9"
        );

        _pipeline
            .Notifications.Should()
            .ContainSingle()
            .Which.Should()
            .Be(("channel.chat.message", "ch-1"));
    }

    [Fact]
    public async Task Two_moderators_of_one_channel_share_one_reader_and_eight_subscriptions()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        Guid bob = AddModerator("bob-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);
        await coordinator.SyncUserAsync(bob);

        _sessions
            .Opened.Should()
            .ContainSingle()
            .Which.Should()
            .Be(EventSubOwnerKeys.Moderator(alice));
        _sessions.Subscriptions.Should().HaveCount(8);
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle(s => s.TwitchBroadcasterId == "ch-1")
            .Which.ModeratorUserId.Should()
            .Be(alice);
    }

    // One reader holds the channel, but each moderator Twitch lists there can have said yes to spam removal.
    [Fact]
    public async Task Every_listed_moderator_counts_for_a_channel_even_when_another_ones_reader_holds_it()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        Guid bob = AddModerator("bob-tw", "ch-1", "ch-2");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);
        await coordinator.SyncUserAsync(bob);

        coordinator.ModeratorsOf("ch-1").Should().BeEquivalentTo([alice, bob]);
        coordinator.ModeratorsOf("ch-2").Should().BeEquivalentTo([bob]);
        coordinator.ModeratorsOf("bob-tw").Should().BeEmpty();
    }

    // Banning needs no chat-read permission, so a moderator without it still counts.
    [Fact]
    public async Task A_listed_moderator_without_the_chat_scope_still_counts_for_the_channel()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        _moderators[alice].HasScope = false;
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        coordinator.ModeratorsOf("ch-1").Should().BeEquivalentTo([alice]);
    }

    [Fact]
    public async Task A_moderator_stops_counting_once_twitch_drops_the_channel_or_the_token_is_gone()
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);

        _moderators[alice].Channels = ["ch-2"];
        await coordinator.SyncUserAsync(alice);
        coordinator.ModeratorsOf("ch-1").Should().BeEmpty();

        _moderators[alice].ListErrorCode = "SERVICE_UNAVAILABLE";
        await coordinator.SyncUserAsync(alice);
        coordinator.ModeratorsOf("ch-2").Should().BeEquivalentTo([alice]);

        _moderators[alice].ListErrorCode = TwitchErrorCodes.NoToken;
        await coordinator.SyncUserAsync(alice);
        coordinator.ModeratorsOf("ch-2").Should().BeEmpty();
    }

    [Fact]
    public async Task A_channel_the_moderator_lost_is_released_marked_unmodded_and_its_session_closed()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);
        IEventSubNotificationSink sink = _sessions.SinkFor(EventSubOwnerKeys.Moderator(alice));

        _moderators[alice].Channels = [];
        await coordinator.SyncUserAsync(alice);
        await Notify(sink, "channel.chat.message", "ch-1");

        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                new ModeratorChatReaderStatus(
                    "ch-1",
                    ModeratorChatReaderState.Unmodded,
                    alice,
                    "Twitch no longer lists you as a moderator of this channel."
                )
            );
        _pipeline.Notifications.Should().BeEmpty("a released channel is no longer forwarded");
        _sessions
            .Closed.Should()
            .ContainSingle()
            .Which.Should()
            .Be(EventSubOwnerKeys.Moderator(alice));
    }

    // Stoney, 2026-11-18: made VIP on geennoob, the bot kept him a moderator there.
    [Fact]
    public async Task A_channel_the_moderator_lost_has_its_role_removed_from_the_complete_twitch_list()
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        _moderators[alice].Channels = ["ch-2"];
        await coordinator.SyncUserAsync(alice);

        await _memberships
            .Received(1)
            .RemoveLostTwitchModerationAsync(
                alice,
                Arg.Is<IReadOnlySet<string>>(set => set.SetEquals(new[] { "alice-tw", "ch-2" })),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_failed_moderated_channel_list_removes_no_role()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        _moderators[alice].ListErrorCode = "TWITCH_ERROR";
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        await _memberships
            .DidNotReceiveWithAnyArgs()
            .RemoveLostTwitchModerationAsync(default, default!, default);
    }

    [Fact]
    public async Task A_moderator_removed_revocation_drops_the_channel_and_sets_unmodded()
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);
        IEventSubNotificationSink sink = _sessions.SinkFor(EventSubOwnerKeys.Moderator(alice));

        await sink.OnRevocationAsync(
            "sub-1",
            "channel.chat.message",
            "moderator_removed",
            "ch-1",
            CancellationToken.None
        );
        await Notify(sink, "channel.chat.message", "ch-1");
        await Notify(sink, "channel.chat.message", "ch-2");

        IReadOnlyList<ModeratorChatReaderStatus> snapshot = coordinator.Snapshot();
        snapshot
            .Single(s => s.TwitchBroadcasterId == "ch-1")
            .State.Should()
            .Be(ModeratorChatReaderState.Unmodded);
        snapshot
            .Single(s => s.TwitchBroadcasterId == "ch-2")
            .State.Should()
            .Be(ModeratorChatReaderState.Reading);
        _pipeline.Notifications.Should().ContainSingle().Which.Channel.Should().Be("ch-2");
        coordinator.ModeratorsOf("ch-1").Should().BeEmpty();
        coordinator.ModeratorsOf("ch-2").Should().BeEquivalentTo([alice]);
    }

    [Fact]
    public async Task An_authorization_revoked_revocation_sets_no_token()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);

        await _sessions
            .SinkFor(EventSubOwnerKeys.Moderator(alice))
            .OnRevocationAsync(
                "sub-1",
                "channel.chat.message",
                "authorization_revoked",
                "ch-1",
                CancellationToken.None
            );

        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(ModeratorChatReaderState.NoToken);
    }

    [Fact]
    public async Task More_channels_than_one_session_can_carry_are_over_cap_with_a_reason()
    {
        string[] many = [.. Enumerable.Range(1, 38).Select(i => $"ch-{i}")];
        Guid alice = AddModerator("alice-tw", many);
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        IReadOnlyList<ModeratorChatReaderStatus> snapshot = coordinator.Snapshot();
        snapshot.Count(s => s.State == ModeratorChatReaderState.Reading).Should().Be(37);
        ModeratorChatReaderStatus over = snapshot.Single(s =>
            s.State == ModeratorChatReaderState.OverCap
        );
        over.TwitchBroadcasterId.Should().Be("ch-38");
        over.Reason.Should().Contain("37");
        _sessions
            .Subscriptions.Should()
            .HaveCount(37 * 8, "8 subscriptions per channel, 296 of 300");
    }

    [Fact]
    public async Task A_moderator_without_a_token_marks_the_held_channels_no_token_and_forwards_nothing()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);
        IEventSubNotificationSink sink = _sessions.SinkFor(EventSubOwnerKeys.Moderator(alice));

        _moderators[alice].ListErrorCode = TwitchErrorCodes.NoToken;
        await coordinator.SyncUserAsync(alice);
        await Notify(sink, "channel.chat.message", "ch-1");

        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(ModeratorChatReaderState.NoToken);
        _pipeline.Notifications.Should().BeEmpty();
        _sessions.Closed.Should().ContainSingle();
    }

    [Fact]
    public async Task A_moderator_without_the_chat_scope_gets_missing_scope_per_channel_and_no_session()
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        _moderators[alice].HasScope = false;
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        _sessions.Opened.Should().BeEmpty();
        _sessions.Subscriptions.Should().BeEmpty();
        coordinator
            .Snapshot()
            .Should()
            .OnlyContain(s =>
                s.State == ModeratorChatReaderState.MissingScope
                && s.Reason!.Contains(TwitchScopes.UserReadChat)
            )
            .And.HaveCount(2);
    }

    [Fact]
    public async Task The_moderators_own_channel_and_onboarded_channels_are_not_read()
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        _onboarded.Add("ch-2");
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        _sessions
            .Subscriptions.Select(s => s.Condition["broadcaster_user_id"])
            .Distinct()
            .Should()
            .BeEquivalentTo(["ch-1"]);
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.TwitchBroadcasterId.Should()
            .Be("ch-1");
        _ensured
            .Should()
            .NotContain(e => e.TwitchId == "alice-tw", "the own channel is never provisioned here");
    }

    [Theory]
    [InlineData(ProvisionStep.OwnerUser)]
    [InlineData(ProvisionStep.OwnerIdMalformed)]
    [InlineData(ProvisionStep.Tenant)]
    [InlineData(ProvisionStep.TenantRead)]
    public async Task A_channel_whose_tenant_cannot_be_provisioned_is_tenant_failed_with_a_reason_and_not_read(
        ProvisionStep failingStep
    )
    {
        Guid alice = AddModerator("alice-tw", "ch-1", "ch-2");
        _provisionFailures["ch-1"] = failingStep;
        ModeratorChatCoordinator coordinator = NewCoordinator();

        await coordinator.SyncUserAsync(alice);

        IReadOnlyList<ModeratorChatReaderStatus> snapshot = coordinator.Snapshot();
        ModeratorChatReaderStatus failed = snapshot.Single(s => s.TwitchBroadcasterId == "ch-1");
        failed.State.Should().Be(ModeratorChatReaderState.TenantFailed);
        failed.ModeratorUserId.Should().Be(alice);
        failed.Reason.Should().NotBeNullOrWhiteSpace("the moderator is told why the chat is empty");
        snapshot
            .Single(s => s.TwitchBroadcasterId == "ch-2")
            .State.Should()
            .Be(ModeratorChatReaderState.Reading, "one broken channel never stops the others");
        _sessions
            .Subscriptions.Select(s => s.Condition["broadcaster_user_id"])
            .Distinct()
            .Should()
            .BeEquivalentTo(["ch-2"], "the failed channel is not subscribed");
    }

    [Fact]
    public async Task A_tenant_failed_channel_is_read_on_the_next_sync_once_provisioning_works()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        _provisionFailures["ch-1"] = ProvisionStep.Tenant;
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(ModeratorChatReaderState.TenantFailed);

        _provisionFailures.Clear();
        await coordinator.SyncUserAsync(alice);

        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                new ModeratorChatReaderStatus("ch-1", ModeratorChatReaderState.Reading, alice, null)
            );
        _sessions.Subscriptions.Should().HaveCount(8);
    }

    [Fact]
    public async Task A_tenant_failed_channel_the_bot_has_since_onboarded_loses_its_failure_status()
    {
        Guid alice = AddModerator("alice-tw", "ch-1");
        _provisionFailures["ch-1"] = ProvisionStep.Tenant;
        ModeratorChatCoordinator coordinator = NewCoordinator();
        await coordinator.SyncUserAsync(alice);
        coordinator
            .Snapshot()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(ModeratorChatReaderState.TenantFailed);

        _provisionFailures.Clear();
        _onboarded.Add("ch-1");
        await coordinator.SyncUserAsync(alice);

        coordinator.Snapshot().Should().BeEmpty("the bot reads an onboarded channel itself");
        _sessions.Subscriptions.Should().BeEmpty();
    }

    private sealed record CapturedSubscription(
        Guid ViewerUserId,
        string SessionId,
        string EventType,
        string Version,
        IReadOnlyDictionary<string, string> Condition
    );

    private sealed class FakeSessions : IViewerEventSubSessions
    {
        private readonly ConcurrentQueue<CapturedSubscription> _subscriptions = new();
        private readonly ConcurrentQueue<string> _opened = new();
        private readonly ConcurrentQueue<string> _closed = new();
        private readonly ConcurrentDictionary<string, IEventSubNotificationSink> _sinks = new();

        public IReadOnlyList<CapturedSubscription> Subscriptions => [.. _subscriptions];
        public IReadOnlyList<string> Opened => [.. _opened];
        public IReadOnlyList<string> Closed => [.. _closed];

        public IEventSubNotificationSink SinkFor(string ownerKey) => _sinks[ownerKey];

        public Task<Result<string>> OpenAsync(
            string ownerKey,
            IEventSubNotificationSink sink,
            CancellationToken ct = default
        )
        {
            _sinks[ownerKey] = sink;
            _opened.Enqueue(ownerKey);
            return Task.FromResult(Result.Success($"session-{ownerKey}"));
        }

        public Task<Result<string>> SubscribeAsViewerAsync(
            Guid viewerUserId,
            string sessionId,
            string eventType,
            string version,
            IReadOnlyDictionary<string, string> condition,
            CancellationToken ct = default
        )
        {
            _subscriptions.Enqueue(new(viewerUserId, sessionId, eventType, version, condition));
            return Task.FromResult(Result.Success($"sub-{eventType}"));
        }

        public Task CloseAsync(string ownerKey)
        {
            _sinks.TryRemove(ownerKey, out _);
            _closed.Enqueue(ownerKey);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingPipeline : IEventSubNotificationSink
    {
        private readonly ConcurrentQueue<(string Type, string Channel)> _notifications = new();

        public IReadOnlyList<(string Type, string Channel)> Notifications => [.. _notifications];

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
            _notifications.Enqueue((subscriptionType, twitchBroadcasterUserId));
            return Task.CompletedTask;
        }

        public Task OnRevocationAsync(
            string twitchSubscriptionId,
            string subscriptionType,
            string status,
            string twitchBroadcasterUserId,
            CancellationToken ct
        ) => Task.CompletedTask;

        public Task OnSessionWelcomeAsync(
            string sessionId,
            string ownerKey,
            string? handoffFromSessionId,
            CancellationToken ct
        ) => Task.CompletedTask;

        public Task<bool> ShouldReconnectAsync(string ownerKey, CancellationToken ct) =>
            Task.FromResult(true);

        public Task OnSessionDisconnectedAsync(
            string ownerKey,
            string? sessionId,
            string reason,
            TimeSpan nextRetryIn,
            CancellationToken ct
        ) => Task.CompletedTask;
    }
}
