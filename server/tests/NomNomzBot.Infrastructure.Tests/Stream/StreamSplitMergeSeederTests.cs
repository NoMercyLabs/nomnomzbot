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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Stream.Entities;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Services.Analytics;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream;

/// <summary>
/// One real stream stored as two rows (the 2026-02-24 24 hour stream was imported as 22:57 to 06:21 and
/// 06:22 to 23:01) is one row again: the first row keeps its start and takes the later end, the facts of the
/// second row move to it, the second row goes, and the recap is rebuilt for the merged row.
/// </summary>
public sealed class StreamSplitMergeSeederTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192f000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0192f000-0000-7000-8000-0000000000e9");
    private static readonly Guid Viewer = Guid.Parse("0192f000-0000-7000-8000-0000000000d1");
    private static readonly Guid OnlyLater = Guid.Parse("0192f000-0000-7000-8000-0000000000d2");
    private static readonly DateTimeOffset FirstStart = new(2026, 2, 24, 22, 57, 27, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstEnd = new(2026, 2, 25, 6, 21, 45, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondStart = new(2026, 2, 25, 6, 22, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondEnd = new(2026, 2, 25, 23, 1, 34, TimeSpan.Zero);

    private static Channel NewChannel() =>
        new()
        {
            Id = Broadcaster,
            OwnerUserId = Owner,
            Provider = AuthEnums.Platform.Twitch,
            ExternalChannelId = "tw-e1",
            TwitchChannelId = "tw-e1",
            Name = "streamer_e1",
            NameNormalized = "streamer_e1",
            IsOnboarded = true,
            DeploymentMode = AuthEnums.DeploymentMode.Saas,
            BillingTierKey = "free",
        };

    private static Domain.Stream.Entities.Stream Row(
        string id,
        DateTimeOffset start,
        DateTimeOffset end
    ) =>
        new()
        {
            Id = id,
            ChannelId = Broadcaster,
            StartedAt = start,
            EndedAt = end,
        };

    private static ChatMessage Chat(string id, DateTimeOffset at, string? streamId = null) =>
        new()
        {
            Id = id,
            BroadcasterId = Broadcaster,
            UserId = "u1",
            Username = "u1",
            DisplayName = "U1",
            UserType = "viewer",
            Message = "hi",
            CreatedAt = at.UtcDateTime,
            StreamId = streamId,
        };

    private static WatchSession Watch(
        Guid viewer,
        string streamId,
        DateTimeOffset start,
        DateTimeOffset end,
        int messages
    ) =>
        new()
        {
            BroadcasterId = Broadcaster,
            ViewerProfileId = viewer,
            ViewerUserId = viewer,
            StreamId = streamId,
            StartedAt = start.UtcDateTime,
            EndedAt = end.UtcDateTime,
            DurationSeconds = (long)(end - start).TotalSeconds,
            PresenceConfirmed = true,
            MessageCountInSession = messages,
        };

    private static StreamRecap Recap(string streamId, DateTimeOffset from, DateTimeOffset to) =>
        new()
        {
            ChannelId = Broadcaster,
            StreamId = streamId,
            FromAt = from.UtcDateTime,
            ToAt = to.UtcDateTime,
            DataJson = "{}",
        };

    private static IStreamRecapService RecapService()
    {
        IStreamRecapService recaps = Substitute.For<IStreamRecapService>();
        recaps
            .BuildAsync(
                Arg.Any<Guid>(),
                Arg.Any<string?>(),
                Arg.Any<IReadOnlyCollection<string>?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new StreamRecapDto
                    {
                        StreamId = "first",
                        Stats = new() { Stream = new() { Id = "first" } },
                    }
                )
            );
        return recaps;
    }

    private static StreamSplitMergeSeeder Sut(
        AuthDbContext db,
        IStreamRecapService? recaps = null
    ) => new(db, recaps ?? RecapService(), NullLogger<StreamSplitMergeSeeder>.Instance);

    private static async Task<AuthDbContext> SplitStreamAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(NewChannel());
        db.Streams.Add(Row("first", FirstStart, FirstEnd));
        db.Streams.Add(Row("second", SecondStart, SecondEnd));
        db.ChatMessages.Add(Chat("c1", FirstEnd.AddMinutes(-2)));
        db.ChatMessages.Add(Chat("c2", SecondStart.AddMinutes(3), "second"));
        db.WatchSessions.Add(Watch(Viewer, "first", FirstStart, FirstEnd, 10));
        db.WatchSessions.Add(Watch(Viewer, "second", SecondStart, SecondEnd, 5));
        db.WatchSessions.Add(Watch(OnlyLater, "second", SecondStart, SecondEnd, 2));
        db.StreamRecaps.Add(Recap("first", FirstStart, FirstEnd));
        db.StreamRecaps.Add(Recap("second", SecondStart, SecondEnd));
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Two_rows_with_chat_across_a_short_gap_become_one_row_with_the_first_start_and_the_last_end()
    {
        AuthDbContext db = await SplitStreamAsync();

        await Sut(db).SeedAsync();

        List<Domain.Stream.Entities.Stream> rows = await db
            .Streams.AsNoTracking()
            .OrderBy(s => s.StartedAt)
            .ToListAsync();
        rows.Should().ContainSingle();
        rows[0].Id.Should().Be("first");
        rows[0].StartedAt.Should().Be(FirstStart);
        rows[0].EndedAt.Should().Be(SecondEnd);
        (rows[0].EndedAt - rows[0].StartedAt).Should().BeGreaterThan(TimeSpan.FromHours(23));
    }

    [Fact]
    public async Task The_facts_of_the_second_row_move_to_the_first_and_a_shared_viewer_session_is_summed()
    {
        AuthDbContext db = await SplitStreamAsync();

        await Sut(db).SeedAsync();

        (await db.ChatMessages.AsNoTracking().SingleAsync(m => m.Id == "c2"))
            .StreamId.Should()
            .Be("first");
        List<WatchSession> sessions = await db
            .WatchSessions.AsNoTracking()
            .OrderBy(w => w.ViewerUserId)
            .ToListAsync();
        sessions.Should().OnlyContain(w => w.StreamId == "first");
        sessions.Should().HaveCount(2);
        WatchSession shared = sessions.Single(w => w.ViewerUserId == Viewer);
        shared.MessageCountInSession.Should().Be(15);
        shared.StartedAt.Should().Be(FirstStart.UtcDateTime);
        shared.EndedAt.Should().Be(SecondEnd.UtcDateTime);
        shared
            .DurationSeconds.Should()
            .Be(
                (long)(FirstEnd - FirstStart).TotalSeconds
                    + (long)(SecondEnd - SecondStart).TotalSeconds
            );
    }

    [Fact]
    public async Task The_recap_of_the_second_row_goes_and_the_merged_row_gets_a_rebuilt_recap()
    {
        AuthDbContext db = await SplitStreamAsync();
        IStreamRecapService recaps = RecapService();

        await Sut(db, recaps).SeedAsync();

        (await db.StreamRecaps.AsNoTracking().Select(r => r.StreamId).ToListAsync())
            .Should()
            .BeEquivalentTo(["first"]);
        await recaps
            .Received(1)
            .BuildAsync(
                Broadcaster,
                "first",
                Arg.Any<IReadOnlyCollection<string>?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        AuthDbContext db = await SplitStreamAsync();
        IStreamRecapService recaps = RecapService();
        await Sut(db, recaps).SeedAsync();

        await Sut(db, recaps).SeedAsync();

        (await db.Streams.CountAsync()).Should().Be(1);
        (await db.WatchSessions.SingleAsync(w => w.ViewerUserId == Viewer))
            .MessageCountInSession.Should()
            .Be(15);
        await recaps
            .Received(1)
            .BuildAsync(
                Arg.Any<Guid>(),
                Arg.Any<string?>(),
                Arg.Any<IReadOnlyCollection<string>?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Rows_with_the_same_start_become_one_stream_and_shared_watch_time_counts_once()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(NewChannel());
        db.Streams.Add(Row("b-twin", FirstStart, FirstStart.AddHours(4)));
        db.Streams.Add(Row("a-twin", FirstStart, FirstStart.AddHours(3)));
        db.Streams.Add(Row("c-twin", FirstStart, FirstStart.AddHours(2)));
        db.ChatMessages.Add(Chat("c1", FirstStart.AddHours(1), "b-twin"));
        db.WatchSessions.Add(
            Watch(Viewer, "a-twin", FirstStart, FirstStart.AddHours(2), messages: 3)
        );
        db.WatchSessions.Add(
            Watch(Viewer, "b-twin", FirstStart.AddHours(1), FirstStart.AddHours(4), messages: 4)
        );
        db.WatchSessions.Add(
            Watch(OnlyLater, "b-twin", FirstStart, FirstStart.AddHours(1), messages: 1)
        );
        db.WatchSessions.Add(
            Watch(OnlyLater, "c-twin", FirstStart, FirstStart.AddHours(2), messages: 1)
        );
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = Viewer,
                ViewerTwitchUserId = "d1",
                TotalWatchSeconds = 5 * 3600,
            }
        );
        db.StreamRecaps.Add(Recap("b-twin", FirstStart, FirstStart.AddHours(4)));
        await db.SaveChangesAsync();

        await Sut(db).SeedAsync();
        await Sut(db).SeedAsync();

        Domain.Stream.Entities.Stream kept = await db.Streams.AsNoTracking().SingleAsync();
        kept.Id.Should().Be("a-twin", "the paid watch windows carry the lowest id");
        kept.EndedAt.Should().Be(FirstStart.AddHours(4));
        (await db.ChatMessages.AsNoTracking().SingleAsync()).StreamId.Should().Be("a-twin");
        (await db.StreamRecaps.AsNoTracking().SingleAsync()).StreamId.Should().Be("a-twin");
        List<WatchSession> sessions = await db.WatchSessions.AsNoTracking().ToListAsync();
        sessions.Should().HaveCount(2).And.OnlyContain(session => session.StreamId == "a-twin");
        WatchSession shared = sessions.Single(session => session.ViewerUserId == Viewer);
        shared.DurationSeconds.Should().Be(4 * 3600);
        shared.MessageCountInSession.Should().Be(7);
        (await db.ViewerProfiles.AsNoTracking().SingleAsync())
            .TotalWatchSeconds.Should()
            .Be(4 * 3600);
    }

    [Fact]
    public async Task The_stream_list_and_the_recaps_read_a_merged_stream_once()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(NewChannel());
        db.Streams.Add(Row("a-twin", FirstStart, FirstStart.AddHours(3)));
        db.Streams.Add(Row("b-twin", FirstStart, FirstStart.AddHours(4)));
        db.ChatMessages.Add(Chat("c1", FirstStart.AddHours(1), "a-twin"));
        db.ChatMessages.Add(Chat("c2", FirstStart.AddHours(2), "b-twin"));
        db.StreamRecaps.Add(Recap("a-twin", FirstStart, FirstStart.AddHours(3)));
        db.StreamRecaps.Add(Recap("b-twin", FirstStart, FirstStart.AddHours(4)));
        await db.SaveChangesAsync();
        IStreamMetric[] metrics =
        [
            new DurationMetric(),
            new ChatMetric(db, new StreamBanFilter(db)),
        ];
        StreamRecapService recaps = new(
            db,
            new StreamStatsService(db, TimeProvider.System, metrics),
            TimeProvider.System
        );

        await Sut(db, recaps).SeedAsync();

        Result<PagedList<StreamListItemDto>> streams = await new ChannelAnalyticsService(
            db,
            TimeProvider.System
        ).ListStreamsAsync(Broadcaster, new PaginationParams());
        StreamListItemDto listed = streams.Value.Items.Should().ContainSingle().Subject;
        listed.StreamId.Should().Be("a-twin");
        listed.TotalMessages.Should().Be(2);
        listed.UniqueChatters.Should().Be(1);
        Result<PagedList<StreamRecapDto>> kept = await recaps.ListAsync(
            Broadcaster,
            new PaginationParams()
        );
        StreamRecapDto recap = kept.Value.Items.Should().ContainSingle().Subject;
        recap.Stats.Duration.Should().Be(4 * 3600);
        recap.Stats.Chat!.Messages.Should().Be(2);
        recap.Stats.Chat.UniqueChatters.Should().Be(1);
    }

    [Fact]
    public async Task A_gap_of_ten_minutes_or_more_stays_two_streams()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(NewChannel());
        db.Streams.Add(Row("first", FirstStart, FirstEnd));
        db.Streams.Add(Row("second", FirstEnd.AddMinutes(10), SecondEnd));
        db.ChatMessages.Add(Chat("c1", FirstEnd.AddMinutes(-2)));
        db.ChatMessages.Add(Chat("c2", FirstEnd.AddMinutes(12)));
        await db.SaveChangesAsync();

        await Sut(db).SeedAsync();

        (await db.Streams.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task A_short_gap_without_chat_or_samples_on_both_sides_stays_two_streams()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(NewChannel());
        db.Streams.Add(Row("first", FirstStart, FirstEnd));
        db.Streams.Add(Row("second", SecondStart, SecondEnd));
        db.ChatMessages.Add(Chat("c1", FirstEnd.AddMinutes(-2)));
        await db.SaveChangesAsync();

        await Sut(db).SeedAsync();

        (await db.Streams.CountAsync()).Should().Be(2);
        (await db.Streams.AsNoTracking().SingleAsync(s => s.Id == "first"))
            .EndedAt.Should()
            .Be(FirstEnd);
    }
}
