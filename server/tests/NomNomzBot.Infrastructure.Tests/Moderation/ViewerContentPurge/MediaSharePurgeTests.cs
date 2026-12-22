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
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.MediaShare;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban clears the banned viewer's media share requests: waiting ones are rejected, the playing one is skipped.</summary>
public sealed class MediaSharePurgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000f001");
    private static readonly Guid Troll = Guid.Parse("0192d000-0000-7000-8000-00000000f0a1");
    private static readonly Guid Friend = Guid.Parse("0192d000-0000-7000-8000-00000000f0a2");

    private static MediaShareRequest Row(Guid owner, string twitchId, string status) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Channel,
            RequesterUserId = owner,
            RequesterTwitchUserId = twitchId,
            SourceType = "twitch_clip",
            SourceUrl = "https://clips.twitch.tv/MadeUpSlug",
            MediaRef = "MadeUpSlug",
            Title = "A made-up clip",
            DurationSeconds = 20,
            Status = status,
        };

    [Fact]
    public async Task A_ban_rejects_waiting_requests_and_skips_the_playing_one_and_leaves_everybody_else()
    {
        MediaShareTestDbContext db = MediaShareTestDbContext.New();
        db.Users.AddRange(
            new User
            {
                Id = Troll,
                TwitchUserId = "troll-1",
                Username = "troll",
                UsernameNormalized = "troll",
                DisplayName = "Troll",
            },
            new User
            {
                Id = Friend,
                TwitchUserId = "friend-1",
                Username = "friend",
                UsernameNormalized = "friend",
                DisplayName = "Friend",
            }
        );
        MediaShareRequest pending = Row(Troll, "troll-1", MediaShareStatus.Pending);
        MediaShareRequest approved = Row(Troll, "troll-1", MediaShareStatus.Approved);
        MediaShareRequest playing = Row(Troll, "troll-1", MediaShareStatus.Playing);
        MediaShareRequest played = Row(Troll, "troll-1", MediaShareStatus.Played);
        MediaShareRequest friendPending = Row(Friend, "friend-1", MediaShareStatus.Pending);
        db.MediaShareRequests.AddRange(pending, approved, playing, played, friendPending);
        await db.SaveChangesAsync();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        MediaShareService service = new(
            db,
            Substitute.For<IMediaSourceResolver>(),
            Substitute.For<ICurrencyAccountService>(),
            bus,
            clock
        );
        MediaSharePurge sut = new(db, service, bus, clock);

        int removed = await sut.PurgeAsync(
            new(Channel, "twitch", "troll-1", "Troll", "troll", "mod-1")
        );

        removed.Should().Be(3);
        Dictionary<Guid, string> status = await db.MediaShareRequests.ToDictionaryAsync(
            r => r.Id,
            r => r.Status
        );
        status[pending.Id].Should().Be(MediaShareStatus.Rejected);
        status[approved.Id].Should().Be(MediaShareStatus.Rejected);
        status[playing.Id].Should().Be(MediaShareStatus.Skipped);
        status[played.Id].Should().Be(MediaShareStatus.Played);
        status[friendPending.Id].Should().Be(MediaShareStatus.Pending);
        Dictionary<Guid, Guid?> decidedBy = await db.MediaShareRequests.ToDictionaryAsync(
            r => r.Id,
            r => r.DecidedByUserId
        );
        decidedBy[pending.Id].Should().Be(SystemModerator.Id);
        decidedBy[approved.Id].Should().Be(SystemModerator.Id);

        Dictionary<Guid, string> announced = bus
            .Published.OfType<MediaSharePlaybackChangedEvent>()
            .ToDictionary(e => e.RequestId, e => e.Status);
        announced
            .Should()
            .BeEquivalentTo(
                new Dictionary<Guid, string>
                {
                    [pending.Id] = MediaShareStatus.Rejected,
                    [approved.Id] = MediaShareStatus.Rejected,
                    [playing.Id] = MediaShareStatus.Skipped,
                }
            );
        bus.Published.OfType<MediaSharePlaybackChangedEvent>()
            .Should()
            .OnlyContain(e => e.BroadcasterId == Channel);
    }
}
