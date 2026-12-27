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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Dashboard;

/// <summary>
/// One streamer live on Twitch and YouTube at the same time. The request belongs to the Twitch channel, so the
/// real tenant filter is on, as it is when the dashboard or a raid builds the recap.
/// </summary>
public sealed class StreamStatsPlatformsTests : IDisposable
{
    private const string Twitch = AuthEnums.Platform.Twitch;
    private const string YouTube = AuthEnums.Platform.YouTube;

    private static readonly Guid Owner = Guid.Parse("0192f000-0000-7000-8000-0000000000a0");
    private static readonly Guid TwitchChannel = Guid.Parse("0192f000-0000-7000-8000-0000000000a1");
    private static readonly Guid YouTubeChannel = Guid.Parse(
        "0192f000-0000-7000-8000-0000000000a2"
    );
    private static readonly DateTimeOffset Started = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ended = Started.AddHours(3);

    private readonly OneTestDatabase _database = new(checksForeignKeys: false);
    private readonly AppDbContext _db;
    private int _messages;

    public StreamStatsPlatformsTests()
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(TwitchChannel);
        _db = new(
            _database.OptionsFor<AppDbContext>(new AuditableEntityInterceptor(TimeProvider.System)),
            tenant
        );
        _db.Database.EnsureCreated();
    }

    [Fact]
    public async Task The_recap_adds_both_platforms_and_counts_a_linked_person_once()
    {
        SeedStreamer();
        AddPerson("Linked", "100", "UC-linked");
        AddPerson("Alex", "200", youTubeId: null);
        Guid hidden = AddPerson("Hidden", "300", "UC-hidden");
        // The opt-out was made on YouTube; the person also chats on Twitch.
        _db.LeaderboardOptOuts.Add(
            new()
            {
                BroadcasterId = YouTubeChannel,
                ViewerUserId = hidden,
                ViewerTwitchUserId = "300",
                OptedOutAt = Started.UtcDateTime,
            }
        );
        _db.ModerationHistoryEntries.Add(
            new()
            {
                BroadcasterId = YouTubeChannel,
                Provider = YouTube,
                SubjectUserId = Guid.NewGuid(),
                SubjectTwitchUserId = "UC-banned",
                ActionType = ModerationHistoryEntryKinds.Ban,
                OccurredAt = Started.UtcDateTime,
            }
        );
        Say(TwitchChannel, Twitch, "100", "Linked", times: 2);
        Say(YouTubeChannel, YouTube, "UC-linked", "Linked", times: 1);
        Say(TwitchChannel, Twitch, "200", "Alex", times: 1);
        Say(YouTubeChannel, YouTube, "UC-alex", "Alex", times: 1);
        Say(TwitchChannel, Twitch, "300", "Hidden", times: 5);
        Say(YouTubeChannel, YouTube, "UC-banned", "Banned", times: 1);
        await _db.SaveChangesAsync();

        Result<StreamRecapDto> recap = await Recaps()
            .BuildAsync(TwitchChannel, "tw-1", ["chat", "topChatters"]);

        recap.IsSuccess.Should().BeTrue();
        StreamStatsDto stats = recap.Value.Stats;
        stats
            .Chat!.Messages.Should()
            .Be(10, "8 on Twitch and 2 on YouTube; the banned line is out");
        stats
            .Chat.UniqueChatters.Should()
            .Be(4, "Linked is one person, the two people named Alex are not");
        stats
            .TopChatters!.Select(chatter => (chatter.Name, chatter.Count))
            .Should()
            .Equal(("Linked", 3), ("Alex", 1), ("Alex", 1));
    }

    private void SeedStreamer()
    {
        _db.Channels.AddRange(
            new Channel
            {
                Id = TwitchChannel,
                OwnerUserId = Owner,
                Provider = Twitch,
                ExternalChannelId = "900",
                Name = "samplechannel",
                NameNormalized = "samplechannel",
            },
            new Channel
            {
                Id = YouTubeChannel,
                OwnerUserId = Owner,
                Provider = YouTube,
                ExternalChannelId = "UC-sample",
                Name = "samplechannel",
                NameNormalized = "samplechannel",
            }
        );
        _db.Streams.AddRange(
            new Domain.Stream.Entities.Stream
            {
                Id = "tw-1",
                ChannelId = TwitchChannel,
                StartedAt = Started,
                EndedAt = Ended,
            },
            new Domain.Stream.Entities.Stream
            {
                Id = "yt-1",
                ChannelId = YouTubeChannel,
                StartedAt = Started,
                EndedAt = Ended,
            }
        );
    }

    private Guid AddPerson(string name, string twitchId, string? youTubeId)
    {
        User person = new()
        {
            TwitchUserId = twitchId,
            Username = name.ToLowerInvariant(),
            UsernameNormalized = name.ToLowerInvariant(),
            DisplayName = name,
        };
        _db.Users.Add(person);
        if (youTubeId is not null)
            _db.UserIdentities.Add(
                new()
                {
                    UserId = person.Id,
                    Provider = YouTube,
                    ProviderUserId = youTubeId,
                    ProviderUsername = name,
                    LinkedAt = Started.UtcDateTime,
                }
            );
        return person.Id;
    }

    private void Say(Guid channel, string platform, string userId, string name, int times)
    {
        for (int i = 0; i < times; i++)
            _db.ChatMessages.Add(
                new()
                {
                    Id = $"m-{++_messages}",
                    BroadcasterId = channel,
                    Provider = platform,
                    UserId = userId,
                    Username = name,
                    DisplayName = name,
                    UserType = "viewer",
                    Message = "hi",
                    CreatedAt = Started.AddMinutes(_messages).UtcDateTime,
                }
            );
    }

    private StreamRecapService Recaps()
    {
        StreamBanFilter bans = new(_db);
        return new(
            _db,
            new StreamStatsService(
                _db,
                TimeProvider.System,
                [new ChatMetric(_db, bans), new TopChattersMetric(_db, bans)]
            ),
            TimeProvider.System
        );
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }
}
