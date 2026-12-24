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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Stored rows of two people who share one external id: what the Kick chatter does, or what happens to them,
/// must never read, change or remove the rows of the Twitch person with the same number.
/// </summary>
public sealed class SharedPlatformIdRowTests
{
    private const string Track = "spotify:track:twitch-pick";

    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private static PurgedViewer KickViewer() =>
        new(
            SharedPlatformIdFixture.Channel,
            AuthEnums.Platform.Kick,
            SharedPlatformIdFixture.SharedId,
            "Kick Person",
            SharedPlatformIdFixture.KickLogin,
            "mod-1"
        );

    private static Record TwitchSong(string recordType) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            UserId = SharedPlatformIdFixture.SharedId,
            RecordType = recordType,
            Data = JsonSerializer.Serialize(
                new SongRequestHistory(Track, "Twitch Pick", "Artist", null, "spotify"),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
            ),
        };

    [Fact]
    public async Task A_kick_ban_leaves_the_twitch_persons_waiting_speech_line()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.TtsApprovalQueueEntries.Add(
            new TtsApprovalQueueEntry
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RequestedByUserId = people.TwitchPerson,
                RequestedByTwitchUserId = SharedPlatformIdFixture.SharedId,
                RequestedByDisplayName = "Twitch Person",
                OriginalText = "hello",
                CensoredText = "hello",
                VoiceId = "voice",
                Provider = "edge",
                Status = "pending",
                ExpiresAt = Now.AddHours(1),
            }
        );
        await people.Db.SaveChangesAsync();
        TtsApprovalPurge purge = new(people.Db, people.Bus, TimeProvider.System);

        int removed = await purge.PurgeAsync(KickViewer());

        removed.Should().Be(0);
        (await people.Db.TtsApprovalQueueEntries.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be("pending");
    }

    [Fact]
    public async Task A_kick_ban_leaves_the_twitch_persons_redemption()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Redemptions.Add(
            new Redemption
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RedemptionId = "redemption-1",
                RewardId = "reward-1",
                RewardTitle = "Made-up reward",
                UserId = SharedPlatformIdFixture.SharedId,
                UserDisplayName = "Twitch Person",
                Cost = 100,
                Status = "unfulfilled",
                RedeemedAt = Now,
                UpdatedAt = Now,
            }
        );
        await people.Db.SaveChangesAsync();
        IRewardService rewards = Substitute.For<IRewardService>();
        RedemptionPurge purge = new(people.Db, rewards);

        await purge.PurgeAsync(KickViewer());

        rewards.ReceivedCalls().Should().BeEmpty("the redemption belongs to the Twitch person");
    }

    [Fact]
    public async Task Wrong_song_of_the_kick_chatter_keeps_the_twitch_persons_history()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Records.Add(TwitchSong(SongRequestHistory.PendingRecordType));
        await people.Db.SaveChangesAsync();
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [new("Twitch Pick", "Artist", null, 100, "Kick Person", 0, "K7QM")]
                )
            );
        music
            .RetractRequestAsync(Arg.Any<string>(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        SongWrongAction action = new(
            music,
            people.Db,
            TestMusicChat.Over(Substitute.For<IChatProvider>()),
            people.Composer,
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(SharedPlatformIdFixture.KickRun(), new() { Type = "song_wrong" });

        (await people.Db.Records.AsNoTracking().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task The_favorite_song_of_the_kick_chatter_is_not_the_twitch_persons()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Records.Add(TwitchSong(SongRequestHistory.RecordType));
        await people.Db.SaveChangesAsync();
        IMusicService music = Substitute.For<IMusicService>();
        SongRequestFavoriteAction action = new(
            people.Db,
            music,
            NullLogger<SongRequestFavoriteAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            SharedPlatformIdFixture.KickRun(),
            new()
            {
                Type = "song_request_favorite",
                Parameters = new() { ["user_id"] = JsonSerializer.SerializeToElement("{user.id}") },
            }
        );

        result.Output.Should().Be("no request history for this viewer");
        music.ReceivedCalls().Should().BeEmpty();
    }
}
