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

using Microsoft.Extensions.Logging;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Community.EventHandlers;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>Every channel event the chat draws, by its live type.</summary>
internal static class ChatEventCases
{
    public static readonly IReadOnlyDictionary<string, ChatEventCase> ByType = new Dictionary<
        string,
        ChatEventCase
    >
    {
        ["follow"] = new(FollowAsync, new("follow"), "u1", "Ana"),
        ["subscription"] = new(SubscribeAsync, new("subscription", Tier: "1"), "u1", "Ana"),
        ["resub"] = new(ResubscribeAsync, new("resub", Tier: "2", Months: 14), "u1", "Ana"),
        ["gift"] = new(GiftAsync, new("gift", Amount: 5, Tier: "1"), "u1", "Ana"),
        ["cheer"] = new(CheerAsync, new("cheer", Amount: 500), "u1", "Ana"),
        ["raid"] = new(RaidAsync, new("raid", Amount: 42), "u1", "Ana"),
        ["hype_train_begin"] = new(HypeTrainBeginAsync, new("hype_train_begin", Amount: 1)),
        ["hype_train_end"] = new(HypeTrainEndAsync, new("hype_train_end", Amount: 4)),
        ["poll_begin"] = new(PollBeginAsync, new("poll_begin", Title: "Next game?")),
        ["poll_end"] = new(PollEndAsync, new("poll_end", Title: "Next game?")),
        ["prediction_begin"] = new(
            PredictionBeginAsync,
            new("prediction_begin", Title: "Do we win?")
        ),
        ["prediction_lock"] = new(PredictionLockAsync, new("prediction_lock", Title: "Do we win?")),
        ["prediction_end"] = new(PredictionEndAsync, new("prediction_end", Title: "Do we win?")),
        ["ad_break_begin"] = new(AdBreakAsync, new("ad_break_begin", Amount: 180)),
        ["shoutout_sent"] = new(ShoutoutSentAsync, new("shoutout_sent"), "u1", "Ana"),
        ["shoutout_received"] = new(
            ShoutoutReceivedAsync,
            new("shoutout_received", Amount: 77),
            "u1",
            "Ana"
        ),
        ["moderator_added"] = new(ModeratorAddedAsync, new("moderator_added"), "u1", "Ana"),
        ["moderator_removed"] = new(ModeratorRemovedAsync, new("moderator_removed"), "u1", "Ana"),
        ["vip_added"] = new(VipAddedAsync, new("vip_added"), "u1", "Ana"),
        ["vip_removed"] = new(VipRemovedAsync, new("vip_removed"), "u1", "Ana"),
        ["hype_train_progress"] = new(
            HypeTrainProgressAsync,
            new("hype_train_progress", Amount: 3)
        ),
        ["stream_online"] = new(StreamOnlineAsync, new("stream_online", Title: "Building a bot")),
        ["stream_offline"] = new(StreamOfflineAsync, new("stream_offline")),
        ["goal_begin"] = new(GoalBeginAsync, new("goal_begin", Amount: 500, Title: "Road to 500")),
        ["goal_end"] = new(GoalEndAsync, new("goal_end", Amount: 510, Title: "Road to 500")),
        ["charity_start"] = new(CharityStartAsync, new("charity_start", Title: "Save the Trees")),
        ["charity_stop"] = new(CharityStopAsync, new("charity_stop", Title: "Save the Trees")),
    };

    private static Task HypeTrainProgressAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new HypeTrainProgressBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                HypeTrainId = "train-1",
                Level = 3,
                Total = 4000,
                Progress = 200,
                Goal = 2000,
                TopContributions = [],
                ExpiresAt = at.AddMinutes(5),
            }
        );

    private static Task StreamOnlineAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new StreamOnlineLineBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                Provider = "twitch",
                BroadcasterDisplayName = "Streamer",
                StreamTitle = "Building a bot",
                GameName = "Software and Game Development",
                StartedAt = at,
            }
        );

    private static Task StreamOfflineAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new StreamOfflineLineBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                Provider = "twitch",
                BroadcasterDisplayName = "Streamer",
                StreamDuration = TimeSpan.FromHours(3),
                StreamStartedAt = at.AddHours(-3),
            }
        );

    private static Task GoalBeginAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        new GoalBeganBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                GoalId = "goal-1",
                Type = "follower",
                Description = "Road to 500",
                CurrentAmount = 480,
                TargetAmount = 500,
                StartedAt = at,
            }
        );

    private static Task GoalEndAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        new GoalEndedBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                GoalId = "goal-1",
                Type = "follower",
                Description = "Road to 500",
                CurrentAmount = 510,
                TargetAmount = 500,
                IsAchieved = true,
                StartedAt = at.AddDays(-3),
                EndedAt = at,
            }
        );

    private static Task CharityStartAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new CharityStartedBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                CampaignId = "campaign-1",
                CharityName = "Save the Trees",
                CurrentAmountValue = 0,
                CurrentAmountDecimalPlaces = 2,
                CurrentAmountCurrency = "EUR",
                TargetAmountValue = 100000,
                TargetAmountDecimalPlaces = 2,
                TargetAmountCurrency = "EUR",
                StartedAt = at,
            }
        );

    private static Task CharityStopAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        new CharityStoppedBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                CampaignId = "campaign-1",
                CharityName = "Save the Trees",
                CurrentAmountValue = 100000,
                CurrentAmountDecimalPlaces = 2,
                CurrentAmountCurrency = "EUR",
                TargetAmountValue = 100000,
                TargetAmountDecimalPlaces = 2,
                TargetAmountCurrency = "EUR",
                StoppedAt = at,
            }
        );

    private static Task FollowAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new FollowEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                UserLogin = "ana",
                FollowedAt = at,
            }
        );

    private static Task SubscribeAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new NewSubscriptionEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                Tier = "1000",
            }
        );

    private static Task ResubscribeAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new ResubscriptionEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                Tier = "2000",
                CumulativeMonths = 14,
                StreakMonths = 3,
            }
        );

    private static Task GiftAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new GiftSubscriptionEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                GifterUserId = "u1",
                GifterDisplayName = "Ana",
                Tier = "1000",
                GiftCount = 5,
                IsAnonymous = false,
                Recipients = [],
            }
        );

    private static Task CheerAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new CheerEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                Bits = 500,
                Message = "Cheer500 nice",
                IsAnonymous = false,
            }
        );

    private static Task RaidAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Journal(
            db,
            new RaidEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                FromUserId = "u1",
                FromDisplayName = "Ana",
                FromLogin = "ana",
                ViewerCount = 42,
            }
        );

    private static Task HypeTrainBeginAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        ChatEventWriters.Alert(
            db,
            new HypeTrainBeganEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                HypeTrainId = "train-1",
                Level = 1,
                Total = 100,
                Progress = 100,
                Goal = 1000,
                TopContributions = [],
                ExpiresAt = at.AddMinutes(5),
            },
            (scopes, pipeline, loggers) =>
                new HypeTrainBeganHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<HypeTrainBeganHandler>()
                )
        );

    private static Task HypeTrainEndAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        ChatEventWriters.Alert(
            db,
            new HypeTrainEndedEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                HypeTrainId = "train-1",
                Level = 4,
                Total = 9000,
                TopContributions = [],
                EndedAt = at,
            },
            (scopes, pipeline, loggers) =>
                new HypeTrainEndedHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<HypeTrainEndedHandler>()
                )
        );

    private static Task PollBeginAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Alert(
            db,
            new PollBeganEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                PollId = "poll-1",
                Title = "Next game?",
                Choices = [],
                DurationSeconds = 60,
                EndsAt = at.AddMinutes(1),
            },
            (scopes, pipeline, loggers) =>
                new PollBeganHandler(scopes, pipeline, loggers.CreateLogger<PollBeganHandler>())
        );

    private static Task PollEndAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Alert(
            db,
            new PollEndedEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                PollId = "poll-1",
                Title = "Next game?",
                Status = "completed",
                Choices = [],
            },
            (scopes, pipeline, loggers) =>
                new PollEndedHandler(scopes, pipeline, loggers.CreateLogger<PollEndedHandler>())
        );

    private static Task PredictionBeginAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        ChatEventWriters.Alert(
            db,
            new PredictionBeganEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                PredictionId = "prediction-1",
                Title = "Do we win?",
                Outcomes = [],
                WindowSeconds = 60,
                LocksAt = at.AddMinutes(1),
            },
            (scopes, pipeline, loggers) =>
                new PredictionBeganHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<PredictionBeganHandler>()
                )
        );

    private static Task PredictionLockAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        ChatEventWriters.Alert(
            db,
            new PredictionLockedEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                PredictionId = "prediction-1",
                Title = "Do we win?",
                Outcomes = [],
            },
            (scopes, pipeline, loggers) =>
                new PredictionLockedHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<PredictionLockedHandler>()
                )
        );

    private static Task PredictionEndAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        ChatEventWriters.Alert(
            db,
            new PredictionEndedEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                PredictionId = "prediction-1",
                Title = "Do we win?",
                Status = "resolved",
                Outcomes = [],
            },
            (scopes, pipeline, loggers) =>
                new PredictionEndedHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<PredictionEndedHandler>()
                )
        );

    private static Task AdBreakAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        ChatEventWriters.Alert(
            db,
            new AdBreakBeganEvent
            {
                BroadcasterId = channel,
                OccurredAt = at,
                DurationSeconds = 180,
                IsAutomatic = false,
                StartedAt = at,
                RequesterUserId = "mod-1",
                RequesterDisplayName = "Mod",
            },
            (scopes, pipeline, loggers) =>
                new AdBreakBeganAlertHandler(
                    scopes,
                    pipeline,
                    loggers.CreateLogger<AdBreakBeganAlertHandler>()
                )
        );

    private static Task ShoutoutSentAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new ShoutoutSentBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                ToUserId = "u1",
                ToDisplayName = "Ana",
            }
        );

    private static Task ShoutoutReceivedAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new ShoutoutReceivedBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                FromBroadcasterId = "u1",
                FromBroadcasterDisplayName = "Ana",
                FromBroadcasterLogin = "ana",
                ViewerCount = 77,
            }
        );

    private static Task ModeratorAddedAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new ModeratorAddedBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                UserLogin = "ana",
            }
        );

    private static Task ModeratorRemovedAsync(
        WidgetTestDbContext db,
        Guid channel,
        DateTimeOffset at
    ) =>
        new ModeratorRemovedBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                UserLogin = "ana",
            }
        );

    private static Task VipAddedAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        new VipAddedBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                UserLogin = "ana",
            }
        );

    private static Task VipRemovedAsync(WidgetTestDbContext db, Guid channel, DateTimeOffset at) =>
        new VipRemovedBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                OccurredAt = at,
                UserId = "u1",
                UserDisplayName = "Ana",
                UserLogin = "ana",
            }
        );
}
