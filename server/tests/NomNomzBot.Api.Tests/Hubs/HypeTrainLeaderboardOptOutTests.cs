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

using System.Data.Common;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a viewer who opted out of a channel's leaderboards is not named in its hype train: not on the overlay
/// feed, in the alert queue, on a subscribed widget, or in the live channel event. The others and the total stay.
/// </summary>
public sealed class HypeTrainLeaderboardOptOutTests
{
    private const int TrainTotal = 1500;

    private static readonly DateTimeOffset At = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private static readonly HypeTrainContribution[] Contributions =
    [
        new("u1", "bramble", "Bramble", "bits", 900),
        new("u2", "clover", "Clover", "bits", 500),
        new("u3", "fern", "Fern", "subscription", 100),
    ];

    [Theory]
    [InlineData("hype_train_begin", false)]
    [InlineData("hype_train_begin", true)]
    [InlineData("hype_train_progress", false)]
    [InlineData("hype_train_progress", true)]
    [InlineData("hype_train_end", false)]
    [InlineData("hype_train_end", true)]
    public async Task An_opted_out_viewer_is_not_named_and_the_others_and_the_total_stay(
        string eventType,
        bool everyChannel
    )
    {
        Guid channel = Guid.CreateVersion7();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await OptOutAsync(db, channel, "u1", everyChannel);

        Sent sent = await SendAsync(db, channel, eventType, Contributions);

        sent.ShouldAllName("Clover", "Fern");
    }

    [Theory]
    [InlineData("hype_train_begin")]
    [InlineData("hype_train_progress")]
    [InlineData("hype_train_end")]
    public async Task An_opt_out_in_another_channel_hides_nobody_here(string eventType)
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await OptOutAsync(db, Guid.CreateVersion7(), "u1", everyChannel: false);

        Sent sent = await SendAsync(db, Guid.CreateVersion7(), eventType, Contributions);

        sent.ShouldAllName("Bramble", "Clover", "Fern");
    }

    [Fact]
    public async Task A_longer_list_reads_the_opt_outs_with_the_same_number_of_queries()
    {
        HypeTrainContribution[] longer =
        [
            .. Enumerable
                .Range(1, 25)
                .Select(number => new HypeTrainContribution(
                    $"u{number}",
                    $"viewer{number}",
                    $"Viewer{number}",
                    "bits",
                    number
                )),
        ];

        int shortReads = await CountReadsAsync(Contributions);
        int longReads = await CountReadsAsync(longer);

        longReads.Should().Be(shortReads);
    }

    private static async Task<int> CountReadsAsync(HypeTrainContribution[] contributions)
    {
        ReadCounter counter = new();
        Guid channel = Guid.CreateVersion7();
        await using WidgetTestDbContext db = WidgetTestDbContext.New(counter);
        await OptOutAsync(db, channel, "u1", everyChannel: false);
        counter.Reads = 0;

        await SendAsync(db, channel, "hype_train_begin", contributions);

        return counter.Reads;
    }

    private static async Task OptOutAsync(
        WidgetTestDbContext db,
        Guid channel,
        string twitchUserId,
        bool everyChannel
    )
    {
        User person = new()
        {
            TwitchUserId = twitchUserId,
            Username = "bramble",
            UsernameNormalized = "bramble",
            DisplayName = "Bramble",
            PrivacyOptOutEverywhere = everyChannel,
        };
        db.Users.Add(person);
        if (!everyChannel)
            db.LeaderboardOptOuts.Add(
                new()
                {
                    BroadcasterId = channel,
                    ViewerUserId = person.Id,
                    ViewerTwitchUserId = twitchUserId,
                    OptedOutAt = At.UtcDateTime,
                }
            );
        await db.SaveChangesAsync();
    }

    private static async Task<Sent> SendAsync(
        WidgetTestDbContext db,
        Guid channel,
        string eventType,
        IReadOnlyList<HypeTrainContribution> contributions
    )
    {
        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Hype train meter",
                IsEnabled = true,
                EventSubscriptions = [eventType],
            }
        );
        await db.SaveChangesAsync();

        Sent sent = new();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        await notifier.NotifyChannelAsync(
            channel.ToString(),
            eventType,
            Arg.Do<object>(sent.Live.Add),
            Arg.Any<CancellationToken>(),
            source: Arg.Any<IDomainEvent?>()
        );
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await widgets.BroadcastOverlayEventAsync(
            channel.ToString(),
            Arg.Do<OverlayEventDto>(sent.Feed.Add),
            Arg.Any<CancellationToken>()
        );
        await widgets.SendWidgetEventAsync(
            channel.ToString(),
            Arg.Any<string>(),
            Arg.Do<WidgetEventDto>(sent.Widget.Add),
            Arg.Any<CancellationToken>()
        );
        IAlertQueueService alerts = Substitute.For<IAlertQueueService>();
        await alerts.EnqueueAsync(
            channel,
            Arg.Any<string>(),
            eventType,
            Arg.Do<object>(sent.Alerts.Add),
            Arg.Any<CancellationToken>()
        );
        IWidgetService widgetService = Substitute.For<IWidgetService>();

        await (
            eventType switch
            {
                "hype_train_begin" => new HypeTrainBeganBroadcastHandler(
                    notifier,
                    db,
                    widgets,
                    alerts,
                    widgetService
                ).HandleAsync(
                    new()
                    {
                        BroadcasterId = channel,
                        HypeTrainId = "ht-1",
                        Level = 2,
                        Total = TrainTotal,
                        Progress = 300,
                        Goal = 5000,
                        TopContributions = contributions,
                        ExpiresAt = At.AddMinutes(5),
                    }
                ),
                "hype_train_progress" => new HypeTrainProgressBroadcastHandler(
                    notifier,
                    db,
                    widgets,
                    alerts,
                    widgetService
                ).HandleAsync(
                    new()
                    {
                        BroadcasterId = channel,
                        HypeTrainId = "ht-1",
                        Level = 2,
                        Total = TrainTotal,
                        Progress = 300,
                        Goal = 5000,
                        TopContributions = contributions,
                        ExpiresAt = At.AddMinutes(5),
                    }
                ),
                "hype_train_end" => new HypeTrainEndedBroadcastHandler(
                    notifier,
                    db,
                    widgets,
                    alerts,
                    widgetService
                ).HandleAsync(
                    new()
                    {
                        BroadcasterId = channel,
                        HypeTrainId = "ht-1",
                        Level = 2,
                        Total = TrainTotal,
                        TopContributions = contributions,
                        EndedAt = At,
                    }
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, null),
            }
        );

        return sent;
    }

    /// <summary>What one hype train event put on each road out.</summary>
    private sealed class Sent
    {
        public List<object> Live { get; } = [];
        public List<OverlayEventDto> Feed { get; } = [];
        public List<object> Alerts { get; } = [];
        public List<WidgetEventDto> Widget { get; } = [];

        public void ShouldAllName(params string[] names)
        {
            ShouldName(JsonSerializer.Serialize(Live.Single(), OverlayWireJson.Options), names);
            ShouldName(Feed.Single().Payload, names);
            ShouldName(JsonSerializer.Serialize(Alerts.Single(), OverlayWireJson.Options), names);
            ShouldName(
                JsonSerializer.Serialize(Widget.Single().Data, OverlayWireJson.Options),
                names
            );
        }

        private static void ShouldName(string payload, string[] names)
        {
            using JsonDocument document = JsonDocument.Parse(payload);
            JsonElement root = document.RootElement;
            root.GetProperty("topContributions")
                .EnumerateArray()
                .Select(contribution => contribution.GetProperty("userDisplayName").GetString())
                .Should()
                .Equal(names);
            root.GetProperty("total").GetInt32().Should().Be(TrainTotal);
        }
    }

    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Reads { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Reads++;
            return new(result);
        }
    }
}
