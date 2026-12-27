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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.ViewerData.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.ViewerData.Entities;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.ViewerData;
using NSubstitute;
using InfraViewerDataService = NomNomzBot.Infrastructure.ViewerData.ViewerDataService;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating;

/// <summary>
/// Proves the new template groups resolve real stored state (per-viewer-data.md D3):
/// <c>{viewer.data.*}</c> for the triggering viewer — identity-first for non-Twitch chatters —
/// <c>{target.data.*}</c> for the @mention, <c>{count.*}</c> for the G.4 counters (unset renders 0),
/// the M.1 stat helpers, and that caller seeds always win over auto-resolution.
/// </summary>
public sealed class TemplateResolverViewerDataTests
{
    private static readonly Guid Channel = Guid.Parse("0192b400-0000-7000-8000-00000000c001");
    private static readonly Guid KickChannel = Guid.Parse("0192b400-0000-7000-8000-00000000c002");
    private static readonly Guid Alice = Guid.Parse("0192b400-0000-7000-8000-00000000a001");
    private static readonly Guid Bob = Guid.Parse("0192b400-0000-7000-8000-00000000a002");
    private static readonly Guid YtViewer = Guid.Parse("0192b400-0000-7000-8000-00000000a003");

    private readonly IViewerAnalyticsService _analytics;
    private readonly TemplateResolver _resolver;

    public TemplateResolverViewerDataTests()
    {
        ViewerDataTestDbContext db = ViewerDataTestDbContext.New();
        db.Users.Add(
            new()
            {
                Id = Alice,
                TwitchUserId = "111",
                Username = "alice",
                UsernameNormalized = "alice",
                DisplayName = "Alice",
            }
        );
        db.Users.Add(
            new()
            {
                Id = Bob,
                TwitchUserId = "222",
                Username = "bob",
                UsernameNormalized = "bob",
                DisplayName = "Bob",
            }
        );
        db.Users.Add(
            new()
            {
                Id = YtViewer,
                TwitchUserId = null,
                Username = "ytcarol",
                UsernameNormalized = "ytcarol",
                DisplayName = "Carol",
            }
        );
        db.UserIdentities.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = YtViewer,
                Provider = "youtube",
                ProviderUserId = "yt-555",
                ProviderUsername = "ytcarol",
            }
        );
        db.ViewerData.AddRange(
            new ViewerDatum
            {
                BroadcasterId = Channel,
                ViewerUserId = Alice,
                Key = "deaths",
                Value = "12",
            },
            new ViewerDatum
            {
                BroadcasterId = Channel,
                ViewerUserId = Bob,
                Key = "deaths",
                Value = "99",
            },
            new ViewerDatum
            {
                BroadcasterId = Channel,
                ViewerUserId = YtViewer,
                Key = "quest",
                Value = "started",
            }
        );
        db.NamedCounters.Add(
            new()
            {
                BroadcasterId = Channel,
                Key = "wins",
                Value = 7,
            }
        );
        db.SaveChanges();

        _analytics = Substitute.For<IViewerAnalyticsService>();
        _analytics
            .GetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ViewerProfileDto>("never seen", "NOT_FOUND"));

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddScoped<IMentionTargetResolver, MentionTargetResolver>();
        services.AddSingleton<IViewerDataService>(
            new InfraViewerDataService(db, TimeProvider.System)
        );
        services.AddSingleton<INamedCounterService>(new NamedCounterService(db));
        services.AddSingleton(_analytics);
        ServiceProvider provider = services.BuildServiceProvider();

        IChannelRegistry channels = Substitute.For<IChannelRegistry>();
        channels
            .Get(KickChannel)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = KickChannel,
                    ConfigBroadcasterId = Channel,
                    TwitchChannelId = "654321",
                    ChannelName = "sample-on-kick",
                }
            );
        _resolver = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            channels,
            NullLogger<TemplateResolver>.Instance,
            TimeProvider.System
        );
    }

    private static Dictionary<string, string> TwitchSeeds(
        string userId = "111",
        string? target = null
    )
    {
        Dictionary<string, string> seeds = new(StringComparer.OrdinalIgnoreCase)
        {
            ["user.id"] = userId,
            ["user.provider"] = "twitch",
        };
        if (target is not null)
            seeds["target"] = target;
        return seeds;
    }

    [Fact]
    public async Task ViewerData_ResolvesTheTriggeringViewersStoredValue()
    {
        string resolved = await _resolver.ResolveAsync(
            "You died {viewer.data.deaths} times.",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("You died 12 times.");
    }

    [Fact]
    public async Task ViewerData_ResolvesIdentityFirst_ForANonTwitchChatter()
    {
        Dictionary<string, string> seeds = new(StringComparer.OrdinalIgnoreCase)
        {
            ["user.id"] = "yt-555",
            ["user.provider"] = "youtube",
        };

        string resolved = await _resolver.ResolveAsync(
            "Quest: {viewer.data.quest}",
            seeds,
            Channel
        );

        resolved.Should().Be("Quest: started");
    }

    [Fact]
    public async Task ViewerData_UnsetKeyRendersEmpty()
    {
        string resolved = await _resolver.ResolveAsync(
            "[{viewer.data.never_set}]",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("[]");
    }

    [Fact]
    public async Task TargetData_ResolvesTheMentionedViewersValue_NotTheCallers()
    {
        string resolved = await _resolver.ResolveAsync(
            "{viewer.data.deaths} vs {target.data.deaths}",
            TwitchSeeds(target: "Bob"),
            Channel
        );

        resolved.Should().Be("12 vs 99");
    }

    [Fact]
    public async Task Count_ResolvesStoredCounters_AndUnsetRendersZero()
    {
        string resolved = await _resolver.ResolveAsync(
            "wins {count.wins}, losses {count.losses}",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("wins 7, losses 0");
    }

    [Fact]
    public async Task A_counter_in_a_kick_line_is_the_counter_of_the_main_channel()
    {
        string resolved = await _resolver.ResolveAsync(
            "wins {count.wins}",
            TwitchSeeds(),
            KickChannel
        );

        resolved.Should().Be("wins 7");
    }

    [Fact]
    public async Task ViewerStats_ResolveFromTheM1Profile()
    {
        _analytics
            .GetProfileAsync(Channel, Alice, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new ViewerProfileDto(
                        Alice,
                        "111",
                        "Alice",
                        new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc),
                        null,
                        TotalWatchSeconds: 7260,
                        TotalMessages: 42,
                        TotalCommandsUsed: 5,
                        TotalRedemptions: 2,
                        TotalSongRequests: 1,
                        IsFollower: true,
                        IsSubscriber: false,
                        SubTier: null,
                        IsAnalyticsOptedOut: false
                    )
                )
            );

        string resolved = await _resolver.ResolveAsync(
            "{viewer.messages} msgs, {viewer.watchtime}, since {viewer.firstseen}, "
                + "{viewer.redemptions} redeems, {viewer.songrequests} songs",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("42 msgs, 2h 1m, since 2026-01-05, 2 redeems, 1 songs");
    }

    private void SeedProfile(
        Guid user,
        string twitchId,
        long messages,
        long commands,
        DateTime? firstSeen
    ) =>
        _analytics
            .GetProfileAsync(Channel, user, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new ViewerProfileDto(
                        user,
                        twitchId,
                        "Seeded",
                        firstSeen,
                        null,
                        TotalWatchSeconds: 0,
                        TotalMessages: messages,
                        TotalCommandsUsed: commands,
                        TotalRedemptions: 0,
                        TotalSongRequests: 0,
                        IsFollower: false,
                        IsSubscriber: false,
                        SubTier: null,
                        IsAnalyticsOptedOut: false
                    )
                )
            );

    [Fact]
    public async Task TargetStats_ExposeCommandsDaysAndAveragePerDay()
    {
        SeedProfile(Bob, "222", 100, 7, DateTime.UtcNow.AddDays(-10).AddHours(-1));

        string resolved = await _resolver.ResolveAsync(
            "{target.commands} {target.days} {target.avgperday}",
            TwitchSeeds(target: "Bob"),
            Channel
        );

        resolved.Should().Be("7 10 10");
    }

    [Fact]
    public async Task ViewerStats_ExposeCommandsDaysAndAveragePerDay()
    {
        SeedProfile(Alice, "111", 100, 7, DateTime.UtcNow.AddDays(-10).AddHours(-1));

        string resolved = await _resolver.ResolveAsync(
            "{viewer.commands} {viewer.days} {viewer.avgperday}",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("7 10 10");
    }

    [Fact]
    public async Task TargetDays_ForAProfileFirstSeenToday_IsOneNotZero()
    {
        SeedProfile(Bob, "222", 30, 0, DateTime.UtcNow);

        string resolved = await _resolver.ResolveAsync(
            "{target.days} {target.avgperday}",
            TwitchSeeds(target: "Bob"),
            Channel
        );

        resolved.Should().Be("1 30");
    }

    [Fact]
    public async Task TargetBotPercent_IsCommandsOverMessagesLikeTheOldSus()
    {
        SeedProfile(Alice, "111", 100, 7, DateTime.UtcNow.AddDays(-3));
        SeedProfile(Bob, "222", 3, 2, DateTime.UtcNow.AddDays(-3));

        string bob = await _resolver.ResolveAsync(
            "{target.botpercent}",
            TwitchSeeds(target: "Bob"),
            Channel
        );
        string alice = await _resolver.ResolveAsync(
            "{target.botpercent} {viewer.botpercent}",
            TwitchSeeds(target: "Alice"),
            Channel
        );

        bob.Should().Be("66");
        alice.Should().Be("7 7");
    }

    [Fact]
    public async Task BotPercent_WithNoMessages_IsZeroAndDaysWithNoFirstSeenIsZero()
    {
        string resolved = await _resolver.ResolveAsync(
            "{target.botpercent} {target.days} {target.avgperday} {target.commands}",
            TwitchSeeds(target: "Bob"),
            Channel
        );

        resolved.Should().Be("0 0 0 0");
    }

    [Fact]
    public async Task ViewerStats_ForANeverSeenViewer_RenderHonestZeros()
    {
        string resolved = await _resolver.ResolveAsync(
            "{viewer.messages} msgs, {viewer.watchtime}, since {viewer.firstseen}",
            TwitchSeeds(),
            Channel
        );

        resolved.Should().Be("0 msgs, 0m, since unknown");
    }

    [Fact]
    public async Task CallerSeeds_AlwaysWinOverAutoResolution()
    {
        Dictionary<string, string> seeds = TwitchSeeds();
        seeds["viewer.data.deaths"] = "OVERRIDDEN";
        seeds["count.wins"] = "OVERRIDDEN";

        string resolved = await _resolver.ResolveAsync(
            "{viewer.data.deaths} {count.wins}",
            seeds,
            Channel
        );

        resolved.Should().Be("OVERRIDDEN OVERRIDDEN");
    }
}
