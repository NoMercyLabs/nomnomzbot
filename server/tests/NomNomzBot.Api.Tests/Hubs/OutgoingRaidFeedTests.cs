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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A streamer saw nothing in the dashboard while a raid was going out. These tests run the real gate and the real
/// raid handler and read the raid the way a dashboard does.
/// </summary>
public sealed class OutgoingRaidFeedTests
{
    private const string TargetId = "100000013";
    private const string TargetPicture = "https://static-cdn.jtvnw.net/fox.png";

    private static readonly Guid Channel = Guid.Parse("019f2b00-4444-7000-8000-000000000002");
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 20, 3, 23, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Start);
    private readonly OutgoingRaidStreamGate _gate;
    private readonly OutgoingRaidLifecycleHandler _lifecycle;
    private readonly OutgoingRaidFeed _feed;

    public OutgoingRaidFeedTests()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([TargetUser()]));
        _gate = new(_clock, NullLogger<OutgoingRaidStreamGate>.Instance);
        _lifecycle = new(_gate);
        _feed = new(
            _gate,
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            users
        );
    }

    [Fact]
    public async Task ReadAsync_OneRaidReportedTwice_IsOneRaidThatKeepsItsCountdown()
    {
        await ReportByBotAsync();
        _clock.Advance(TimeSpan.FromSeconds(1));
        await ReportByTwitchAsync();

        OutgoingRaidDto? raid = await _feed.ReadAsync(Channel);

        raid.Should()
            .Be(
                new OutgoingRaidDto(
                    "started",
                    TargetId,
                    "FriendlyFox",
                    TargetPicture,
                    ViewerCount: 18,
                    Start,
                    Start.AddSeconds(90),
                    Start.AddSeconds(116)
                )
            );
    }

    [Fact]
    public async Task ReadAsync_CancelledRaid_SaysSoForAMomentAndThenNothing()
    {
        await ReportByBotAsync();
        await _lifecycle.HandleAsync(
            new ModerationActionTakenEvent
            {
                BroadcasterId = Channel,
                ChannelId = "100000001",
                ModeratorId = "100000001",
                TargetUserId = TargetId,
                ActionType = "unraid",
                Reason = null,
            }
        );

        OutgoingRaidDto? justAfter = await _feed.ReadAsync(Channel);
        _clock.Advance(TimeSpan.FromSeconds(10));
        OutgoingRaidDto? later = await _feed.ReadAsync(Channel);

        justAfter?.Status.Should().Be("cancelled");
        later.Should().BeNull();
    }

    [Fact]
    public async Task ReadAsync_RaidThatLeft_IsGoneWithTheFinalViewerCountAndThenNothing()
    {
        await ReportByTwitchAsync();
        _clock.Advance(TimeSpan.FromSeconds(90));
        _gate.RaidCommitted(Channel, new(TargetId, "FriendlyFox", Viewers: 21));

        OutgoingRaidDto? justAfter = await _feed.ReadAsync(Channel);
        _clock.Advance(TimeSpan.FromSeconds(10));
        OutgoingRaidDto? later = await _feed.ReadAsync(Channel);

        justAfter?.Status.Should().Be("gone");
        justAfter?.ViewerCount.Should().Be(21);
        later.Should().BeNull();
    }

    private Task ReportByBotAsync() =>
        _lifecycle.HandleAsync(
            new RaidSentEvent
            {
                BroadcasterId = Channel,
                ToUserId = TargetId,
                ToDisplayName = "FriendlyFox",
            }
        );

    private Task ReportByTwitchAsync() =>
        _lifecycle.HandleAsync(
            new OutgoingRaidStartedEvent
            {
                BroadcasterId = Channel,
                ToUserId = TargetId,
                ToDisplayName = "FriendlyFox",
                ToLogin = "friendlyfox",
                ViewerCount = 18,
            }
        );

    private static TwitchUser TargetUser() =>
        new(
            TargetId,
            "friendlyfox",
            "FriendlyFox",
            Type: string.Empty,
            BroadcasterType: "affiliate",
            Description: string.Empty,
            TargetPicture,
            OfflineImageUrl: string.Empty,
            ViewCount: 0,
            Start
        );
}
