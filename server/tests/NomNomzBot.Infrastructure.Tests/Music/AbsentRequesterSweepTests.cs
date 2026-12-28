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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves a waiting song leaves the real queue once its requester has been out of Twitch chat for the channel's
/// limit, and stays for everyone who came back, spoke, or was never a Twitch chatter.
/// </summary>
public sealed class AbsentRequesterSweepTests
{
    private static readonly Guid ChannelId = MusicServiceQueueRefundTests.ChannelId;
    private static readonly DateTime Start = new(2026, 12, 6, 18, 0, 0, DateTimeKind.Utc);
    private static readonly TwitchChatter Kana = new("111", "kana", "Kana");

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly IChatProvider _chat = Substitute.For<IChatProvider>();
    private readonly BotMessageTagLedger _tags = new(TimeProvider.System);
    private readonly ISongRequestQueueStore _store;
    private readonly MusicConfigService _config;
    private readonly AbsentRequesterSweep _sut;

    public AbsentRequesterSweepTests()
    {
        (MusicService music, _, ISongRequestQueueStore store) =
            MusicServiceQueueRefundTests.Build();
        _store = store;
        _config = new(_db, Substitute.For<IEventBus>());
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(_db);
        services.AddSingleton<IMusicConfigService>(_config);
        services.AddSingleton<IMusicService>(music);
        services.AddSingleton(_chat);
        services.AddSingleton<IBotMessageTagLedger>(_tags);
        services.AddScoped<MusicChat>();
        _sut = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            store,
            NullLogger<AbsentRequesterSweep>.Instance
        );
    }

    [Fact]
    public async Task Songs_of_a_requester_away_for_fifteen_minutes_leave_the_queue_and_chat_hears_it()
    {
        await AddViewerAsync("111", "Kana");
        await AddViewerAsync("222", "Other");
        Queue("a1", "Kana");
        Queue("b1", "Other");
        Queue("a2", "Kana");
        TwitchChatter other = new("222", "other", "Other");

        (await ReadAsync(0, other)).Should().Be(0);
        (await ReadAsync(5, other)).Should().Be(0);
        (await ReadAsync(10, other)).Should().Be(0);
        (await ReadAsync(15, other)).Should().Be(2);

        Requesters().Should().Equal("Other");
        await _chat
            .Received(1)
            .SendMessageAsync(
                ChannelId,
                "Kana left the chat, so their 2 songs are out of the queue.",
                Arg.Any<CancellationToken>()
            );
        _tags
            .Find(ChannelId, "Kana left the chat, so their 2 songs are out of the queue.")
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.Fun, AnswersMessageId: null));
    }

    [Fact]
    public async Task A_requester_who_returns_in_time_gets_a_fresh_fifteen_minutes()
    {
        await AddViewerAsync("111", "Kana");
        Queue("a1", "Kana");

        await ReadAsync(0);
        await ReadAsync(5);
        await ReadAsync(10, Kana);
        await ReadAsync(15);
        await ReadAsync(20);
        (await ReadAsync(25)).Should().Be(0);
        Requesters().Should().Equal("Kana");

        (await ReadAsync(30)).Should().Be(1);
    }

    [Fact]
    public async Task A_message_between_two_reads_restarts_the_clock()
    {
        ViewerProfile kana = await AddViewerAsync("111", "Kana");
        Queue("a1", "Kana");

        await ReadAsync(0);
        await ReadAsync(5);
        await ReadAsync(10);
        kana.LastSeenAt = Start.AddMinutes(12);
        await _db.SaveChangesAsync();

        (await ReadAsync(15)).Should().Be(0);
        Requesters().Should().Equal("Kana");
    }

    [Fact]
    public async Task Requesters_who_were_never_in_this_twitch_chat_keep_their_songs()
    {
        await AddViewerAsync("kick-9", "KickFan", onTwitch: false);
        Queue("a1", "KickFan");
        Queue("b1", "PageGuest");

        await ReadEveryFiveMinutesAsync(30);

        Requesters().Should().BeEquivalentTo("KickFan", "PageGuest");
    }

    [Fact]
    public async Task A_request_asked_on_kick_stays_when_the_twitch_person_of_that_name_leaves()
    {
        await AddViewerAsync("111", "Kana");
        foreach (string platform in new[] { "kick", "twitch" })
            _store
                .GetOrCreate(ChannelId.ToString())
                .Enqueue(
                    $"kana-on-{platform}",
                    new(
                        $"spotify:track:{platform}",
                        platform,
                        "Artist",
                        null,
                        200_000,
                        "Kana",
                        0,
                        null,
                        "",
                        RequesterPlatform: platform
                    )
                );

        await ReadEveryFiveMinutesAsync(30);

        _store
            .TryGet(ChannelId.ToString())!
            .GetSnapshot()
            .Select(queued => queued.Item.RequesterPlatform)
            .Should()
            .Equal("kick");
    }

    [Fact]
    public async Task The_streamer_keeps_their_songs()
    {
        ViewerProfile owner = await AddViewerAsync("999", "Streamer");
        _db.Channels.Add(
            new()
            {
                Id = ChannelId,
                OwnerUserId = owner.ViewerUserId,
                Name = "streamer",
                NameNormalized = "streamer",
            }
        );
        await _db.SaveChangesAsync();
        Queue("a1", "Streamer");

        await ReadEveryFiveMinutesAsync(30);

        Requesters().Should().Equal("Streamer");
    }

    [Fact]
    public async Task The_song_already_handed_to_the_player_stays()
    {
        await AddViewerAsync("111", "Kana");
        Queue("a1", "Kana");
        string key = ChannelId.ToString();
        _store.SetInFlight(key, _store.TryGet(key)!.GetSnapshot()[0].Item);

        await ReadEveryFiveMinutesAsync(30);

        Requesters().Should().Equal("Kana");
    }

    [Fact]
    public async Task A_long_gap_without_chat_reads_does_not_count_as_time_away()
    {
        await AddViewerAsync("111", "Kana");
        Queue("a1", "Kana");

        await ReadAsync(0);
        (await ReadAsync(40)).Should().Be(0);

        Requesters().Should().Equal("Kana");
    }

    [Fact]
    public async Task Zero_turns_the_removal_off()
    {
        await AddViewerAsync("111", "Kana");
        Queue("a1", "Kana");
        await _config.UpdateConfigAsync(ChannelId.ToString(), new() { RemoveAfterAwayMinutes = 0 });

        await ReadEveryFiveMinutesAsync(30);

        Requesters().Should().Equal("Kana");
    }

    private Task<int> ReadAsync(int minute, params TwitchChatter[] chatters) =>
        _sut.RunAsync(ChannelId, chatters, Start.AddMinutes(minute));

    private async Task ReadEveryFiveMinutesAsync(int untilMinute)
    {
        for (int minute = 0; minute <= untilMinute; minute += 5)
            await ReadAsync(minute);
    }

    private void Queue(string track, string requestedBy) =>
        MusicServiceQueueRefundTests.SeedPaidEntry(
            _store,
            $"spotify:track:{track}",
            cost: 0,
            requesterUserId: null,
            requestedBy
        );

    private List<string> Requesters() =>
        [.. _store.TryGet(ChannelId.ToString())!.GetSnapshot().Select(e => e.Item.RequestedBy)];

    private async Task<ViewerProfile> AddViewerAsync(
        string platformId,
        string name,
        bool onTwitch = true
    )
    {
        Guid userId = Guid.NewGuid();
        _db.Users.Add(
            new()
            {
                Id = userId,
                TwitchUserId = onTwitch ? platformId : null,
                Username = name.ToLowerInvariant(),
                UsernameNormalized = name.ToLowerInvariant(),
                DisplayName = name,
            }
        );
        ViewerProfile profile = new()
        {
            BroadcasterId = ChannelId,
            ViewerUserId = userId,
            ViewerTwitchUserId = platformId,
            UsernameSnapshot = name.ToLowerInvariant(),
            DisplayNameSnapshot = name,
            LastSeenAt = Start.AddMinutes(-1),
        };
        _db.ViewerProfiles.Add(profile);
        await _db.SaveChangesAsync();
        return profile;
    }
}
