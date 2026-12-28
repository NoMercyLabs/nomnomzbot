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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.Lockdown;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A line from a linked Kick chat plays on the main channel's page. A lockdown of either channel, or the removal of
/// its message in its own chat, keeps it quiet.
/// </summary>
public sealed class LinkedChannelSpeechSafetyTests : IDisposable
{
    private static readonly Guid Main = Guid.Parse("0199c000-0000-7000-8000-000000001601");
    private static readonly Guid Kick = Guid.Parse("0199c000-0000-7000-8000-000000001602");
    private static readonly Guid Stranger = Guid.Parse("0199c000-0000-7000-8000-000000001603");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly LockdownService _lockdown;
    private readonly IWidgetNotifier _pages = Substitute.For<IWidgetNotifier>();

    public LinkedChannelSpeechSafetyTests()
    {
        _connection.Open();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        ISpamDefenseService spam = Substitute.For<ISpamDefenseService>();
        spam.GetSettingsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new SpamDefenseSettings());
        _lockdown = new(
            _db,
            spam,
            [],
            TimeProvider.System,
            Substitute.For<IEventBus>(),
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            ),
            NullLogger<LockdownService>.Instance
        );
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    public static TheoryData<Guid, bool> Lockdowns =>
        new()
        {
            { Kick, false },
            { Main, false },
            { Stranger, true },
        };

    [Theory]
    [MemberData(nameof(Lockdowns))]
    public async Task A_lockdown_of_its_chat_or_of_the_main_channel_keeps_the_line_quiet(
        Guid lockedChannel,
        bool isHeard
    )
    {
        (await _lockdown.EngageAsync(lockedChannel, "kick", "raid", [LockdownControl.SlowMode]))
            .IsSuccess.Should()
            .BeTrue();

        await SpeakFromKickAsync();

        HeardOn().Contains(Main).Should().Be(isHeard);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_message_deleted_in_its_own_chat_is_never_read_out(
        bool isDeleted,
        bool isHeard
    )
    {
        DateTime sentAt = new(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc);
        _db.ChatMessages.Add(
            new()
            {
                Id = "kick-message-1",
                BroadcasterId = Kick,
                UserId = "viewer-1",
                Username = "viewer",
                DisplayName = "Viewer",
                UserType = "viewer",
                Message = "say this",
                Fragments = [],
                Badges = [],
                CreatedAt = sentAt,
                DeletedAt = isDeleted ? sentAt : null,
            }
        );
        await _db.SaveChangesAsync();

        await SpeakFromKickAsync();

        HeardOn().Contains(Main).Should().Be(isHeard);
    }

    [Fact]
    public async Task A_removal_in_the_linked_chat_reaches_its_own_pages_and_those_of_the_main_channel()
    {
        await RetractAsync(Kick);

        RetractedOn().Should().BeEquivalentTo([Kick, Main]);
    }

    [Fact]
    public async Task A_removal_on_the_main_channel_reaches_its_pages_once()
    {
        await RetractAsync(Main);

        RetractedOn().Should().Equal(Main);
    }

    private Task RetractAsync(Guid channelId)
    {
        IChannelRegistry channels = Substitute.For<IChannelRegistry>();
        channels
            .Get(Kick)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Kick,
                    TwitchChannelId = string.Empty,
                    ChannelName = "streamer",
                    ConfigBroadcasterId = Main,
                }
            );
        return new OverlayRetractionNotifierAdapter(_pages, channels).RetractAsync(
            channelId,
            "kick-message-1",
            "kick",
            "viewer-1",
            "deleted"
        );
    }

    private Task SpeakFromKickAsync() =>
        new TtsSpeakBroadcastHandler(
            _db,
            _pages,
            Substitute.For<IOverlayPresenceRegistry>(),
            new ChannelAudioMixService(_db),
            Substitute.For<IMusicDuckScheduler>(),
            new OverlayAudioLane(TimeProvider.System),
            NullLogger<TtsSpeakBroadcastHandler>.Instance,
            _lockdown
        ).HandleAsync(
            new()
            {
                BroadcasterId = Main,
                OriginChannelId = Kick,
                Text = "say this",
                VoiceId = "en-US-AvaNeural",
                Provider = "edge",
                CharacterCount = 8,
                DurationMs = 1500,
                RequestedByTwitchUserId = "viewer-1",
                RequesterPlatform = "kick",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
                SourceMessageId = "kick-message-1",
            }
        );

    private List<Guid> HeardOn() => [.. Sent<TtsSpeakPayload>().Select(line => line.BroadcasterId)];

    private List<Guid> RetractedOn() =>
        [.. Sent<RetractPayload>().Select(removal => removal.BroadcasterId)];

    private IEnumerable<TPayload> Sent<TPayload>() =>
        _pages.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<TPayload>();
}
