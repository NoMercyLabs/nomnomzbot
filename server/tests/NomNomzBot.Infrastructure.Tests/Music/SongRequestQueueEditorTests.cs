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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// A moderator clicks a song while the queue moves: the clicked song is changed, never its neighbor, and an
/// undo puts a removed or banned song back.
/// </summary>
public sealed class SongRequestQueueEditorTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-00000000ab17");
    private static readonly Guid ViewerId = Guid.Parse("0192a000-0000-7000-8000-00000000ab18");
    private static readonly string Channel = ChannelId.ToString();

    private readonly MusicTestDbContext _db = MusicTestDbContext.New();
    private readonly SongRequestQueueStore _store = new();
    private readonly RemovedSongRequestStore _removedSongs = new();
    private readonly RecordingEventBus _bus = new();
    private readonly ICurrencyAccountService _accounts = Substitute.For<ICurrencyAccountService>();
    private readonly BlockedTrackService _blockedTracks;
    private readonly MusicService _music;
    private readonly SongRequestQueueEditor _sut;

    public SongRequestQueueEditorTests()
    {
        IMusicProvider provider = Substitute.For<IMusicProvider>();
        provider.Provider.Returns("spotify");
        _blockedTracks = new(_db);
        MusicService music = new(
            [provider],
            _db,
            _bus,
            _blockedTracks,
            _store,
            new NoOpSongRequestQueuePersistence(),
            NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            PermissiveMusicConfigService.Instance,
            _accounts,
            new NowPlayingCache(),
            new OutboundSanctionAccessor(),
            Substitute.For<IUserIdentityService>(),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(_store).Registry,
            DirectorRig.Of(_store).Registry,
            removed: _removedSongs
        );
        _music = music;
        _sut = new(
            music,
            _store,
            new NoOpSongRequestQueuePersistence(),
            _blockedTracks,
            _removedSongs,
            _bus
        );
    }

    [Fact]
    public async Task Undoing_a_cleared_requester_puts_all_their_songs_back_at_their_places()
    {
        QueueSongs("AAAA", "CCCC", "DDDD", "EEEE");
        QueueSong("FFFF", cost: 0, requestedBy: "viewer-CCCC");
        List<string> before = QueuedCodes();
        await _music.RemoveAllFromRequesterAsync(Channel, "viewer-CCCC");

        Result<int> restored = await _sut.RestoreNewestAsync(Channel);

        restored.Value.Should().Be(2);
        QueuedCodes().Should().Equal(before);
    }

    [Fact]
    public async Task No_undo_brings_back_the_songs_of_a_banned_viewer()
    {
        User banned = new()
        {
            TwitchUserId = "troll-1",
            Username = "viewer-cccc",
            UsernameNormalized = "viewer-cccc",
            DisplayName = "viewer-CCCC",
        };
        _db.Users.Add(banned);
        await _db.SaveChangesAsync();
        QueueSong("AAAA", cost: 0);
        QueueSong("CCCC", cost: 0, requesterUserId: banned.Id);
        QueueSong("FFFF", cost: 0, requestedBy: "viewer-CCCC", requesterUserId: banned.Id);
        // One song went before the ban, the other goes with it.
        await _sut.RemoveAsync(Channel, new(1, "CCCC"));
        MainChannel mainChannel = new(
            _db,
            Substitute.For<IChannelRegistry>(),
            new CurrentTenantService()
        );

        int purged = await new SongRequestPurge(_music, _removedSongs, mainChannel).PurgeAsync(
            new(ChannelId, "twitch", "troll-1", "viewer-CCCC", "viewer-CCCC", "moderator")
        );
        Result<int> restored = await _sut.RestoreNewestAsync(Channel);

        purged.Should().Be(1);
        restored.IsFailure.Should().BeTrue();
        (await _sut.RestoreAsync(Channel, "CCCC")).IsFailure.Should().BeTrue();
        QueuedCodes().Should().Equal("AAAA");
    }

    [Fact]
    public async Task A_ban_takes_no_song_from_a_viewer_with_the_same_name()
    {
        User banned = await AddUserAsync("troll-1", "viewer-CCCC");
        QueueSong("CCCC", cost: 0, requesterUserId: banned.Id);
        // Another person, shown with the same name.
        QueueSong("DDDD", cost: 0, requestedBy: "viewer-CCCC");
        QueueSong("FFFF", cost: 0, requestedBy: "viewer-CCCC");
        await _sut.RemoveAsync(Channel, new(2, "FFFF"));

        int purged = await PurgeAsync(ChannelId, "troll-1", Substitute.For<IChannelRegistry>());
        Result restored = await _sut.RestoreAsync(Channel, "FFFF");

        purged.Should().Be(1);
        restored.IsSuccess.Should().BeTrue();
        QueuedCodes().Should().Equal("DDDD", "FFFF");
    }

    [Fact]
    public async Task A_ban_in_a_linked_chat_ends_the_undo_on_the_main_channel()
    {
        User banned = await AddUserAsync("troll-1", "viewer-CCCC");
        QueueSong("CCCC", cost: 0, requesterUserId: banned.Id);
        await _sut.RemoveAsync(Channel, new(0, "CCCC"));
        Guid linkedChannelId = Guid.Parse("0192a000-0000-7000-8000-00000000ab19");
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(linkedChannelId)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = linkedChannelId,
                    TwitchChannelId = string.Empty,
                    ChannelName = "streamer",
                    ConfigBroadcasterId = ChannelId,
                }
            );

        await PurgeAsync(linkedChannelId, "troll-1", registry);
        Result restored = await _sut.RestoreAsync(Channel, "CCCC");

        restored.IsFailure.Should().BeTrue();
        QueuedCodes().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(RemovalsFromAChat))]
    public async Task A_removal_asked_from_a_chat_takes_the_song_of_the_main_channel(
        bool byTheEditor,
        Guid chat,
        Guid owner
    )
    {
        using LinkedChannelsDatabase database = new();
        await using AppDbContext db = database.NewContext();
        MainChannel mainChannel = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new CurrentTenantService()
        );
        QueueSong("AAAA", cost: 0, channel: LinkedChannelsDatabase.Twitch.ToString());
        QueueSong("CCCC", cost: 0, channel: LinkedChannelsDatabase.UnlinkedYouTube.ToString());

        (string code, Guid other) = (owner == LinkedChannelsDatabase.Twitch) switch
        {
            true => ("AAAA", LinkedChannelsDatabase.UnlinkedYouTube),
            false => ("CCCC", LinkedChannelsDatabase.Twitch),
        };
        bool removed = byTheEditor switch
        {
            true => (
                await new MainChannelSongRequestQueueEditor(_sut, mainChannel).RemoveAsync(
                    chat.ToString(),
                    new(0, code)
                )
            ).IsSuccess,
            false => await new MainChannelMusicService(_music, mainChannel).RemoveFromQueueAsync(
                chat.ToString(),
                0
            ),
        };

        removed.Should().BeTrue();
        QueuedCodes(owner.ToString()).Should().BeEmpty();
        QueuedCodes(other.ToString()).Should().ContainSingle();
    }

    public static TheoryData<bool, Guid, Guid> RemovalsFromAChat
    {
        get
        {
            TheoryData<bool, Guid, Guid> data = [];
            foreach (bool byTheEditor in (bool[])[true, false])
            {
                data.Add(
                    byTheEditor,
                    LinkedChannelsDatabase.YouTube,
                    LinkedChannelsDatabase.Twitch
                );
                data.Add(
                    byTheEditor,
                    LinkedChannelsDatabase.UnlinkedYouTube,
                    LinkedChannelsDatabase.UnlinkedYouTube
                );
            }
            return data;
        }
    }

    [Fact]
    public async Task Removing_a_song_after_the_queue_moved_up_removes_the_clicked_song()
    {
        QueueSongs("AAAA", "CCCC", "DDDD");
        _store.TryGet(Channel)!.Dequeue();

        Result removed = await _sut.RemoveAsync(Channel, new(1, "CCCC"));

        removed.IsSuccess.Should().BeTrue();
        QueuedCodes().Should().Equal("DDDD");
    }

    [Fact]
    public async Task A_clicked_song_that_already_left_the_queue_changes_no_other_song()
    {
        QueueSongs("AAAA", "CCCC", "DDDD");
        _store.TryGet(Channel)!.Dequeue();

        Result removed = await _sut.RemoveAsync(Channel, new(0, "AAAA"));

        removed.ErrorCode.Should().Be("NOT_FOUND");
        QueuedCodes().Should().Equal("CCCC", "DDDD");
    }

    [Fact]
    public async Task Moving_a_song_after_the_queue_became_shorter_puts_the_clicked_song_last()
    {
        QueueSongs("AAAA", "CCCC", "DDDD", "EEEE");
        _store.TryGet(Channel)!.Dequeue();

        Result moved = await _sut.MoveAsync(Channel, new(1, "CCCC"), toPosition: 3);

        moved.IsSuccess.Should().BeTrue();
        QueuedCodes().Should().Equal("DDDD", "EEEE", "CCCC");
    }

    [Fact]
    public async Task Undoing_a_removal_puts_the_song_back_at_its_place_and_tells_every_view()
    {
        QueueSongs("AAAA", "CCCC", "DDDD");
        await _sut.RemoveAsync(Channel, new(1, "CCCC"));

        Result restored = await _sut.RestoreAsync(Channel, "CCCC");

        restored.IsSuccess.Should().BeTrue();
        QueuedCodes().Should().Equal("AAAA", "CCCC", "DDDD");
        _bus.Published.OfType<SongRequestQueueChangedEvent>().Last().Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task Undoing_a_ban_puts_the_song_back_and_lifts_the_ban()
    {
        QueueSongs("AAAA", "CCCC");
        Result<BlockedTrackDto> banned = await _sut.BanAsync(Channel, new(0, "CCCC"), "moderator");

        Result restored = await _sut.RestoreAsync(Channel, "CCCC");

        banned.Value.TrackUri.Should().Be(TrackUriOf("CCCC"));
        restored.IsSuccess.Should().BeTrue();
        QueuedCodes().Should().Equal("AAAA", "CCCC");
        (await _blockedTracks.IsBlockedAsync(ChannelId, TrackUriOf("CCCC"))).Should().BeFalse();
    }

    [Fact]
    public async Task Undoing_a_ban_leaves_an_older_ban_of_the_same_song_alone()
    {
        QueueSongs("CCCC");
        await _blockedTracks.BlockAsync(
            ChannelId,
            new("spotify", TrackUriOf("CCCC"), "Song CCCC", "Older ban", "owner")
        );
        await _sut.BanAsync(Channel, new(0, "CCCC"), "moderator");

        await _sut.RestoreAsync(Channel, "CCCC");

        (await _blockedTracks.IsBlockedAsync(ChannelId, TrackUriOf("CCCC"))).Should().BeTrue();
    }

    [Fact]
    public async Task A_restored_song_the_player_still_holds_is_not_skipped_when_it_starts()
    {
        QueueSongs("AAAA", "CCCC");
        _store.SetInFlight(Channel, _store.TryGet(Channel)!.Peek());
        await _sut.RemoveAsync(Channel, new(0, "AAAA"));

        await _sut.RestoreAsync(Channel, "AAAA");

        QueuedCodes().Should().Equal("AAAA", "CCCC");
        _store.TryConsumeRetraction(Channel, TrackUriOf("AAAA")).Should().BeFalse();
        _store.GetInFlight(Channel)!.Code.Should().Be("AAAA");
    }

    [Fact]
    public async Task The_ban_step_bans_the_named_paid_song_refunds_it_and_leaves_the_others()
    {
        _accounts
            .PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<CurrencyLedgerEntryDto>("not needed here"));
        QueueSong("AAAA", cost: 0);
        QueueSong("CCCC", cost: 150);
        SongBanAction step = new(
            _music,
            _blockedTracks,
            _sut,
            TestMusicChat.Over(Substitute.For<IChatProvider>()),
            NullLogger<SongBanAction>.Instance
        );

        ActionResult result = await step.ExecuteAsync(
            new()
            {
                BroadcasterId = ChannelId,
                TriggeredByUserId = "moderator",
                TriggeredByDisplayName = "Moderator",
                MessageId = "msg-1",
                RawMessage = "!ban CCCC",
            },
            new()
            {
                Type = "song_ban",
                Parameters = new() { ["song"] = JsonSerializer.SerializeToElement("CCCC") },
            }
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        QueuedCodes().Should().Equal("AAAA");
        (await _blockedTracks.IsBlockedAsync(ChannelId, TrackUriOf("CCCC"))).Should().BeTrue();
        await _accounts
            .Received(1)
            .PostLedgerEntryAsync(
                ChannelId,
                Arg.Is<PostLedgerEntryCommand>(command => command.Amount == 150),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_paid_song_that_is_removed_restored_and_removed_again_is_refunded_once()
    {
        _accounts
            .PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<CurrencyLedgerEntryDto>("The ledger answer is not used."));
        QueueSong("CCCC", cost: 150);

        await _sut.RemoveAsync(Channel, new(0, "CCCC"));
        await _sut.RestoreAsync(Channel, "CCCC");
        await _sut.RemoveAsync(Channel, new(0, "CCCC"));

        QueuedCodes().Should().BeEmpty();
        await _accounts
            .Received(1)
            .PostLedgerEntryAsync(
                ChannelId,
                Arg.Is<PostLedgerEntryCommand>(command => command.Amount == 150),
                Arg.Any<CancellationToken>()
            );
    }

    private void QueueSongs(params string[] codes)
    {
        foreach (string code in codes)
            QueueSong(code, cost: 0);
    }

    private async Task<User> AddUserAsync(string twitchUserId, string name)
    {
        User user = new()
        {
            TwitchUserId = twitchUserId,
            Username = name.ToLowerInvariant(),
            UsernameNormalized = name.ToLowerInvariant(),
            DisplayName = name,
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private Task<int> PurgeAsync(Guid channelId, string twitchUserId, IChannelRegistry registry) =>
        new SongRequestPurge(
            _music,
            _removedSongs,
            new MainChannel(_db, registry, new CurrentTenantService())
        ).PurgeAsync(
            new(channelId, "twitch", twitchUserId, "viewer-CCCC", "viewer-CCCC", "moderator")
        );

    private void QueueSong(
        string code,
        int cost,
        string? requestedBy = null,
        Guid? requesterUserId = null,
        string? channel = null
    ) =>
        _store
            .GetOrCreate(channel ?? Channel)
            .Enqueue(
                requestedBy ?? $"viewer-{code}",
                new(
                    TrackUriOf(code),
                    $"Song {code}",
                    "Artist",
                    null,
                    200_000,
                    requestedBy ?? $"viewer-{code}",
                    cost,
                    requesterUserId ?? ViewerId,
                    code,
                    Provider: "spotify"
                )
            );

    private List<string> QueuedCodes(string? channel = null) =>
        [
            .. _store
                .GetOrCreate(channel ?? Channel)
                .GetSnapshot()
                .Select(queued => queued.Item.Code),
        ];

    private static string TrackUriOf(string code) => $"spotify:track:{code}";
}
