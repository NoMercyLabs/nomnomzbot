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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Analytics;

/// <summary>
/// Proves the watch-session presence derivation (analytics.md §1.1, M.2): activity inside a live window opens then
/// extends a per-(viewer, stream) session; presence confirms only once an activity lands ≥60s after the start;
/// activity outside any live window opens no session; a reset clears the rollup for replay.
/// </summary>
public sealed class WatchSessionProjectionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000006001");
    private static readonly DateTime T0 = new(2026, 6, 22, 20, 0, 0, DateTimeKind.Utc);
    private static int _seq;

    private static (WatchSessionProjection Sut, AuthDbContext Db) Build(
        string? streamId = "stream1",
        AuthDbContext? context = null,
        ILiveWindowResolver? liveWindow = null
    )
    {
        AuthDbContext db = context ?? AuthTestBuilder.NewContext();
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        ServiceProvider provider = services.BuildServiceProvider();
        IServiceScopeFactory scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        IUserService userService = AuthTestBuilder.UserService(db, currentUser, scopeFactory);
        ILiveWindowResolver live = liveWindow ?? Substitute.For<ILiveWindowResolver>();
        if (liveWindow is null)
            live.GetCoveringStreamIdAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<DateTime>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(streamId);
        return (new(db, new(db, userService), live), db);
    }

    private static EventRecord Chat(string twitchId, DateTime at) =>
        new(
            ++_seq,
            Guid.NewGuid(),
            Channel,
            _seq,
            "ChatMessageReceivedEvent",
            1,
            "domain",
            JsonConvert.SerializeObject(
                new
                {
                    UserId = twitchId,
                    UserLogin = twitchId + "u",
                    UserDisplayName = twitchId,
                }
            ),
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            "{}",
            at,
            at
        );

    /// <summary>The journal row of a chat message: a reset removes only sessions the journal can make again.</summary>
    private static async Task JournalChatAsync(AuthDbContext db, DateTime at)
    {
        db.EventJournals.Add(
            new()
            {
                EventId = Guid.NewGuid(),
                BroadcasterId = Channel,
                StreamPosition = ++_seq,
                EventType = "ChatMessageReceivedEvent",
                EventVersion = 1,
                Source = "domain",
                Payload = "{}",
                Metadata = "{}",
                OccurredAt = at,
                RecordedAt = at,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Live_activity_spans_survive_offline_gap_and_projection_restart()
    {
        FakeTimeProvider clock = new(T0);
        string databaseName = $"watch-session-restart-{Guid.NewGuid():N}";
        ILiveWindowResolver live = Substitute.For<ILiveWindowResolver>();
        live.GetCoveringStreamIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                DateTime at = call.ArgAt<DateTime>(1);
                return at < T0.AddMinutes(5) ? "stream-one"
                    : at >= T0.AddMinutes(10) && at < T0.AddMinutes(20) ? "stream-two"
                    : null;
            });

        AuthDbContext firstDb = AuthTestBuilder.NewContext(databaseName);
        (WatchSessionProjection first, _) = Build(context: firstDb, liveWindow: live);
        await first.ApplyAsync(Chat("viewer-one", clock.GetUtcNow().UtcDateTime));
        clock.Advance(TimeSpan.FromSeconds(30));
        await first.ApplyAsync(Chat("viewer-two", clock.GetUtcNow().UtcDateTime));
        clock.Advance(TimeSpan.FromSeconds(60));
        await first.ApplyAsync(Chat("viewer-two", clock.GetUtcNow().UtcDateTime));
        clock.Advance(TimeSpan.FromSeconds(30));
        await first.ApplyAsync(Chat("viewer-one", clock.GetUtcNow().UtcDateTime));
        clock.Advance(TimeSpan.FromMinutes(6));
        await first.ApplyAsync(Chat("viewer-one", clock.GetUtcNow().UtcDateTime)); // offline

        AuthDbContext secondDb = AuthTestBuilder.NewContext(databaseName);
        (WatchSessionProjection second, _) = Build(context: secondDb, liveWindow: live);
        clock.Advance(TimeSpan.FromMinutes(2));
        await second.ApplyAsync(Chat("viewer-one", clock.GetUtcNow().UtcDateTime));
        clock.Advance(TimeSpan.FromMinutes(3));
        await second.ApplyAsync(Chat("viewer-one", clock.GetUtcNow().UtcDateTime));

        secondDb
            .ViewerProfiles.Single(p => p.ViewerTwitchUserId == "viewer-one")
            .TotalWatchSeconds.Should()
            .Be(300);
        secondDb
            .ViewerProfiles.Single(p => p.ViewerTwitchUserId == "viewer-two")
            .TotalWatchSeconds.Should()
            .Be(60);
        secondDb
            .WatchSessions.Select(s => s.DurationSeconds)
            .OrderBy(s => s)
            .Should()
            .Equal(60, 120, 180);
    }

    [Fact]
    public async Task Opens_and_extends_a_session_and_confirms_presence_after_60s()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();

        await sut.ApplyAsync(Chat("t1", T0));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(90)));

        WatchSession session = db.WatchSessions.Single();
        session.StreamId.Should().Be("stream1");
        session.StartedAt.Should().Be(T0);
        session.EndedAt.Should().Be(T0.AddSeconds(90));
        session.DurationSeconds.Should().Be(90);
        session.MessageCountInSession.Should().Be(2);
        session.PresenceConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task Folds_the_session_watch_time_into_the_viewer_profile_total()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();

        await sut.ApplyAsync(Chat("t1", T0));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(90)));

        // The per-viewer profile total — what !stats, {user.watchtime}, and the community hours-watched read — must
        // equal the session span. This is the fold that was missing, so watch time always read 0.
        ViewerProfile profile = db.ViewerProfiles.Single();
        profile.TotalWatchSeconds.Should().Be(90);
    }

    [Fact]
    public async Task Watch_time_accumulates_across_multiple_events_in_the_session()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();

        await sut.ApplyAsync(Chat("t1", T0));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(30)));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(300)));

        // The running deltas telescope to the final first→last span, so the profile total matches the session.
        db.ViewerProfiles.Single().TotalWatchSeconds.Should().Be(300);
        db.WatchSessions.Single().DurationSeconds.Should().Be(300);
    }

    [Theory]
    [InlineData(0, 90, 300)]
    [InlineData(300, 90, 0)]
    [InlineData(90, 300, 0)]
    [InlineData(300, 0, 90)]
    public async Task The_same_events_give_the_same_session_in_any_order(params int[] seconds)
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();

        foreach (int second in seconds)
            await sut.ApplyAsync(Chat("t1", T0.AddSeconds(second)));

        WatchSession session = db.WatchSessions.Single();
        session.StartedAt.Should().Be(T0);
        session.EndedAt.Should().Be(T0.AddSeconds(300));
        session.DurationSeconds.Should().Be(300);
        session.PresenceConfirmed.Should().BeTrue();
        session.MessageCountInSession.Should().Be(3);
        db.ViewerProfiles.Single().TotalWatchSeconds.Should().Be(300);
    }

    [Fact]
    public async Task Reset_zeroes_the_folded_watch_time_on_the_profile()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();
        await sut.ApplyAsync(Chat("t1", T0));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(120)));
        db.ViewerProfiles.Single().TotalWatchSeconds.Should().Be(120);
        await JournalChatAsync(db, T0);

        await sut.ResetAsync(Channel);

        // WatchSessionProjection owns the field end to end, so its reset must zero it (for a clean rebuild refold).
        db.ViewerProfiles.Single().TotalWatchSeconds.Should().Be(0);
    }

    [Fact]
    public async Task Does_not_confirm_presence_for_a_quick_burst()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();

        await sut.ApplyAsync(Chat("t1", T0));
        await sut.ApplyAsync(Chat("t1", T0.AddSeconds(10)));

        WatchSession session = db.WatchSessions.Single();
        session.MessageCountInSession.Should().Be(2);
        session.PresenceConfirmed.Should().BeFalse();
    }

    [Fact]
    public async Task Opens_no_session_outside_a_live_window()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build(streamId: null);

        await sut.ApplyAsync(Chat("t1", T0));

        db.WatchSessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Reset_clears_the_sessions_for_replay()
    {
        (WatchSessionProjection sut, AuthDbContext db) = Build();
        await sut.ApplyAsync(Chat("t1", T0));
        db.WatchSessions.Should().ContainSingle();
        await JournalChatAsync(db, T0);

        await sut.ResetAsync(Channel);

        db.WatchSessions.Should().BeEmpty();
    }
}
