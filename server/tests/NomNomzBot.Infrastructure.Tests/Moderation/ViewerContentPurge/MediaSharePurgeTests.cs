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
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.MediaShare.Playback;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Economy;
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

    private static void SeedViewer(
        MediaShareTestDbContext db,
        Guid id,
        string name,
        string twitchId
    )
    {
        db.Users.Add(
            new User
            {
                Id = id,
                TwitchUserId = twitchId,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
            }
        );
        db.UserIdentities.Add(
            new UserIdentity
            {
                UserId = id,
                Provider = "twitch",
                ProviderUserId = twitchId,
                ProviderUsername = name,
            }
        );
    }

    /// <summary>A request as a viewer really makes it: through the media share service.</summary>
    private static async Task<Guid> SubmitAsync(MediaShareService service, Guid viewer)
    {
        Result<MediaShareRequestDto> submitted = await service.SubmitAsync(
            Channel,
            viewer,
            new SubmitMediaRequest("https://clips.twitch.tv/MadeUpSlug")
        );
        submitted.IsSuccess.Should().BeTrue(submitted.ErrorMessage);
        return submitted.Value.Id;
    }

    [Fact]
    public async Task A_ban_rejects_waiting_requests_and_skips_the_playing_one_and_leaves_everybody_else()
    {
        MediaShareTestDbContext db = MediaShareTestDbContext.New();
        SeedViewer(db, Troll, "troll", "troll-1");
        SeedViewer(db, Friend, "friend", "friend-1");
        db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                IsEnabled = true,
                RequireApproval = true,
                MaxDurationSeconds = 180,
                MaxQueueLength = 20,
                PerUserCooldownSeconds = 0,
            }
        );
        await db.SaveChangesAsync();
        IMediaSourceResolver resolver = Substitute.For<IMediaSourceResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ResolvedMedia(
                        MediaShareSourceType.TwitchClip,
                        "MadeUpSlug",
                        "A made-up clip",
                        20,
                        "https://thumb"
                    )
                )
            );
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        MediaShareService service = new(
            db,
            resolver,
            Substitute.For<ICurrencyAccountService>().RunningSteps<MediaShareRequest>(),
            bus,
            clock
        );
        Guid pending = await SubmitAsync(service, Troll);
        Guid approved = await SubmitAsync(service, Troll);
        Guid playing = await SubmitAsync(service, Troll);
        Guid played = await SubmitAsync(service, Troll);
        Guid friendPending = await SubmitAsync(service, Friend);
        Dictionary<Guid, MediaShareRequest> rows = await db.MediaShareRequests.ToDictionaryAsync(
            r => r.Id
        );
        rows[approved].Status = MediaShareStatus.Approved;
        rows[playing].Status = MediaShareStatus.Playing;
        rows[played].Status = MediaShareStatus.Played;
        await db.SaveChangesAsync();
        MediaSharePlaybackService playback = new(service, new MediaPlayerStateStore(), bus, clock);
        MediaSharePurge sut = new(db, service, playback, bus, clock);

        int removed = await sut.PurgeAsync(
            new(Channel, "twitch", "troll-1", "Troll", "troll", "mod-1")
        );

        removed.Should().Be(3);
        Dictionary<Guid, string> status = await db.MediaShareRequests.ToDictionaryAsync(
            r => r.Id,
            r => r.Status
        );
        status[pending].Should().Be(MediaShareStatus.Rejected);
        status[approved].Should().Be(MediaShareStatus.Rejected);
        status[playing].Should().Be(MediaShareStatus.Skipped);
        status[played].Should().Be(MediaShareStatus.Played);
        status[friendPending].Should().Be(MediaShareStatus.Pending);
        Dictionary<Guid, Guid?> decidedBy = await db.MediaShareRequests.ToDictionaryAsync(
            r => r.Id,
            r => r.DecidedByUserId
        );
        decidedBy[pending].Should().Be(SystemModerator.Id);
        decidedBy[approved].Should().Be(SystemModerator.Id);

        Dictionary<Guid, string> announced = bus
            .Published.OfType<MediaSharePlaybackChangedEvent>()
            .ToDictionary(e => e.RequestId, e => e.Status);
        announced
            .Should()
            .BeEquivalentTo(
                new Dictionary<Guid, string>
                {
                    [pending] = MediaShareStatus.Rejected,
                    [approved] = MediaShareStatus.Rejected,
                    [playing] = MediaShareStatus.Skipped,
                }
            );
        bus.Published.OfType<MediaSharePlaybackChangedEvent>()
            .Should()
            .OnlyContain(e => e.BroadcasterId == Channel);
        // The player leaves the banned viewer's clip and takes nothing else of theirs: nothing of a friend
        // is approved here, so it stops.
        bus.Published.OfType<MediaPlayerCommandIssuedEvent>()
            .Should()
            .ContainSingle()
            .Which.Command.Should()
            .Be("stop");
    }
}
