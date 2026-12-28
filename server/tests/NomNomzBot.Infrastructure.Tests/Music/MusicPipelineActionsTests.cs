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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Discord;
using NSubstitute;
using ContractPlaylist = NomNomzBot.Application.Contracts.Music.MusicPlaylistDto;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves the music parity pipeline actions do what their legacy commands did: <c>song_pause</c> /
/// <c>song_resume</c> / <c>song_previous</c> drive the corresponding transport member and propagate
/// its typed failure; <c>playlist_add</c> (!banger) appends the CURRENT track's exact URI to the
/// given playlist and fails typed on nothing-playing / no-provider; <c>song_wrong</c> (!wrongsong)
/// removes ONLY the caller's newest queued request; <c>song_ban</c> (!bansong) persists the block
/// row for the playing track AND skips it.
/// </summary>
public sealed class MusicPipelineActionsTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000ac001");

    private static PipelineExecutionContext Ctx(
        string userId = "twitch-42",
        string displayName = "Bamo",
        string? args = null
    )
    {
        PipelineExecutionContext context = new()
        {
            BroadcasterId = ChannelId,
            TriggeredByUserId = userId,
            TriggeredByDisplayName = displayName,
            MessageId = "msg-1",
            RawMessage = "!cmd",
        };

        // The chat handler seeds command arguments here; args.1 is the first word after the trigger.
        if (args is not null)
            context.Variables["args.1"] = args;

        return context;
    }

    private static ActionDefinition Def(
        string type,
        params (string Key, string Value)[] parameters
    ) =>
        new()
        {
            Type = type,
            Parameters = parameters.ToDictionary(
                p => p.Key,
                p => JsonSerializer.SerializeToElement(p.Value)
            ),
        };

    private static NowPlaying Playing(
        string uri = "spotify:track:current",
        string name = "Current Song"
    ) => new(name, "Artist", "Album", null, 200_000, 10_000, true, 100, null, "spotify", uri);

    // ─── music_transfer_device ────────────────────────────────────────────────

    // A Stream Deck transfer key with no device chosen sends an empty deviceId (Stoney, 2026-11-18: "spotify is
    // active ... on my desktop application so this should just work"): it moves playback to the open app.
    [Fact]
    public async Task Transfer_device_without_a_device_moves_playback_to_the_open_desktop_app()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetDevicesAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns([
                new MusicDeviceDto("phone-id", "Phone", "Smartphone", false, 50),
                new MusicDeviceDto("desktop-id", "EAGLE", "Computer", false, 80),
            ]);
        music
            .TransferPlaybackAsync(
                ChannelId.ToString(),
                "desktop-id",
                true,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        MusicTransferDeviceAction action = new(music);

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("music_transfer_device"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await music
            .Received(1)
            .TransferPlaybackAsync(
                ChannelId.ToString(),
                "desktop-id",
                true,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Transfer_device_without_a_device_and_no_open_spotify_app_says_so()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music.GetDevicesAsync(ChannelId.ToString(), Arg.Any<CancellationToken>()).Returns([]);
        MusicTransferDeviceAction action = new(music);

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("music_transfer_device"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("No Spotify app is open");
        await music.DidNotReceiveWithAnyArgs().TransferPlaybackAsync(default!, default!);
    }

    // ─── song_queue ──────────────────────────────────────────────────────────

    // Stoney 2026-12-06: "i thought i'd asked you to remove the artist from the queue command to make them
    // shorter". The pipeline queue answers like the !queue command: titles and requesters, no artists.
    [Fact]
    public async Task Song_queue_lists_the_titles_with_their_requesters_and_no_artists()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [
                        new MusicQueueItem(
                            "Peaches",
                            "Justin Bieber, Daniel Caesar",
                            null,
                            198_000,
                            "loukas11122"
                        ),
                        new MusicQueueItem("Love Bites", "Halestorm", null, 190_000, null),
                    ]
                )
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(default, default!).ReturnsForAnyArgs(true);
        SongQueueAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongQueueAction>.Instance
        );

        PipelineExecutionContext ctx = Ctx();
        ActionResult result = await action.ExecuteAsync(ctx, Def("song_queue"));

        result.Succeeded.Should().BeTrue();
        ctx.RepliedToChat.Should().BeTrue();
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "Queue: 1. Peaches (loukas11122) | 2. Love Bites",
                Arg.Any<CancellationToken>()
            );
    }

    // ─── song_pause / song_resume / song_previous ─────────────────────────────

    [Fact]
    public async Task Song_pause_invokes_PauseAsync_and_succeeds_without_chatter()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongPauseAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongPauseAction>.Instance
        );

        PipelineExecutionContext ctx = Ctx();
        ActionResult result = await action.ExecuteAsync(ctx, Def("song_pause"));

        result.Succeeded.Should().BeTrue();
        ctx.RepliedToChat.Should().BeFalse();
        await music.Received(1).PauseAsync(ChannelId.ToString(), Arg.Any<CancellationToken>());
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task Song_pause_propagates_the_typed_failure_and_tells_chat()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure("No active music provider.", "SERVICE_UNAVAILABLE"));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(default, default!).ReturnsForAnyArgs(true);
        SongPauseAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongPauseAction>.Instance
        );

        PipelineExecutionContext ctx = Ctx();
        ActionResult result = await action.ExecuteAsync(ctx, Def("song_pause"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("No active music provider.");
        ctx.RepliedToChat.Should().BeTrue();
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "No music service is set up for this channel.",
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>The silent failure this fixes: a pause with the Audio widget closed did nothing and said
    /// nothing, so the streamer could not tell why the music kept playing.</summary>
    [Fact]
    public async Task Song_pause_failure_follows_the_channel_language_and_stays_English_without_one()
    {
        string key = BuiltinResponseSlots.Pause.Key;
        string slot = BuiltinResponseSlots.PlaybackControl.NoPlayer;
        ToneTemplateCatalog.TranslatedSlots("nl").Should().Contain((key, slot));
        IReadOnlyList<string> dutch = ToneTemplateCatalog.Get(
            PersonalityTone.Informative,
            key,
            slot,
            "nl"
        );
        IReadOnlyList<string> english = ToneTemplateCatalog.Get(
            PersonalityTone.Informative,
            key,
            slot
        );
        dutch.Should().NotEqual(english);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure(
                    "Nothing is playing on any device right now.",
                    "NO_ACTIVE_DEVICE",
                    errorData: new NoActivePlayerRefusal("youtube")
                )
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(default, default!).ReturnsForAnyArgs(true);
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(ChannelId)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = ChannelId,
                    TwitchChannelId = "42",
                    ChannelName = "music-channel",
                    Language = "nl",
                }
            );
        SongPauseAction dutchAction = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongPauseAction>.Instance,
            registry
        );

        await dutchAction.ExecuteAsync(Ctx(), Def("song_pause"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(m => dutch.Contains(m) && !english.Contains(m)),
                Arg.Any<CancellationToken>()
            );

        chat.ClearReceivedCalls();
        SongPauseAction plainAction = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongPauseAction>.Instance
        );

        await plainAction.ExecuteAsync(Ctx(), Def("song_pause"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(m => english.Contains(m)),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_pause_with_no_player_open_tells_chat_the_player_isnt_open()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure(
                    "Nothing is playing on any device right now.",
                    "NO_ACTIVE_DEVICE",
                    errorData: new NoActivePlayerRefusal("youtube")
                )
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongPauseAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongPauseAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("song_pause"));

        result.Succeeded.Should().BeFalse();
        await chat.DidNotReceive()
            .SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Is<string>(m => m.Contains("Spotify")),
                Arg.Any<CancellationToken>()
            );
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "The music player isn't open — add the Audio widget to OBS.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_resume_invokes_PlayAsync_and_propagates_failure_to_chat()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PlayAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure("Spotify Premium required.", "PREMIUM_REQUIRED"));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongResumeAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongResumeAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("song_resume"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("Spotify Premium required.");
        await music.Received(1).PlayAsync(ChannelId.ToString(), Arg.Any<CancellationToken>());
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "The music service needs a Premium account for that.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_resume_on_Spotify_with_no_device_tells_chat_to_open_Spotify()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PlayAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure(
                    "Nothing is playing on any device right now.",
                    "NO_ACTIVE_DEVICE",
                    errorData: new NoActivePlayerRefusal("spotify")
                )
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongResumeAction action = new(
            music,
            TestMusicChat.Over(chat),
            NullLogger<SongResumeAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("song_resume"));

        result.Succeeded.Should().BeFalse();
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "No Spotify device is playing — open Spotify on a device.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_previous_invokes_PreviousAsync_and_succeeds()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PreviousAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        SongPreviousAction action = new(music, NullLogger<SongPreviousAction>.Instance);

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("song_previous"));

        result.Succeeded.Should().BeTrue();
        await music.Received(1).PreviousAsync(ChannelId.ToString(), Arg.Any<CancellationToken>());
    }

    // ─── playlist_add (!banger) ───────────────────────────────────────────────

    [Fact]
    public async Task Playlist_add_appends_the_current_tracks_exact_uri_to_the_playlist()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing());
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        StubNotInPlaylist(manage);
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeTrue();
        await manage
            .Received(1)
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Is<IReadOnlyList<string>>(uris =>
                    uris.Count == 1 && uris[0] == "spotify:track:current"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_with_an_explicit_track_uri_passes_it_through()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        StubNotInPlaylist(manage);
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"), ("track_uri", "spotify:track:x9"))
        );

        result.Succeeded.Should().BeTrue();
        await music
            .DidNotReceive()
            .GetNowPlayingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await manage
            .Received(1)
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Is<IReadOnlyList<string>>(uris =>
                    uris.Count == 1 && uris[0] == "spotify:track:x9"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_fails_typed_when_nothing_is_playing()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns((NowPlaying?)null);
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("nothing is currently playing");
        await manage
            .DidNotReceive()
            .AddPlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_replies_that_nothing_is_playing_when_nothing_is_playing()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns((NowPlaying?)null);
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeFalse();
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(text =>
                    text.Contains("playing", StringComparison.OrdinalIgnoreCase)
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_fails_typed_when_no_provider_is_active()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns((string?)null);
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("no active music provider");
    }

    [Fact]
    public async Task Playlist_add_uses_the_streamer_edited_message_template_instead_of_the_hardcoded_default()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing());
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        StubNotInPlaylist(manage);
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def(
                "playlist_add",
                ("playlist_id", "playlist-1"),
                ("message", "Yooo {track_name} just joined the bangers list ({playlist_id})!")
            )
        );

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Be("Yooo Current Song just joined the bangers list (playlist-1)!");
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "Yooo Current Song just joined the bangers list (playlist-1)!",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_default_message_never_exposes_the_raw_playlist_or_track_id()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing(uri: "spotify:track:37i9dQZF1DXcBWIGoYBM5M"));
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        manage
            .ListPlaylistsAsync(ChannelId, "spotify", Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ContractPlaylist>>([
                    new ContractPlaylist(
                        "playlist-1",
                        "Road Trip",
                        null,
                        false,
                        3,
                        null,
                        "spotify"
                    ),
                ])
            );
        StubNotInPlaylist(manage);
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        // No "message" parameter set — the streamer never touched this field.
        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Contain("Bamo");
        result.Output.Should().Contain("Current Song");
        result.Output.Should().Contain("Artist");
        result.Output.Should().Contain("Road Trip");
        result.Output.Should().NotContain("playlist-1");
        result.Output.Should().NotContain("spotify:track:");
    }

    private static void StubNotInPlaylist(IMusicProviderManageApi manage) =>
        manage
            .IsTrackInPlaylistAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));

    private static (
        PlaylistAddAction Action,
        IMusicProviderManageApi Manage,
        IChatProvider Chat
    ) AlreadyInPlaylistSetup(Result<bool> check)
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetActiveProviderKeyAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing());
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        manage
            .IsTrackInPlaylistAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                "spotify:track:current",
                Arg.Any<CancellationToken>()
            )
            .Returns(check);
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );
        return (action, manage, chat);
    }

    [Fact]
    public async Task Playlist_add_never_adds_a_track_already_in_the_playlist_and_sends_the_already_message()
    {
        (PlaylistAddAction action, IMusicProviderManageApi manage, IChatProvider chat) =
            AlreadyInPlaylistSetup(Result.Success(true));

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def(
                "playlist_add",
                ("playlist_id", "playlist-1"),
                ("message", "Added {track_name}."),
                ("already_message", "{track_name} is already on the list, Bamo.")
            )
        );

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Be("Current Song is already on the list, Bamo.");
        await manage
            .DidNotReceive()
            .AddPlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            );
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "Current Song is already on the list, Bamo.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_with_an_empty_already_message_stays_silent_for_a_duplicate()
    {
        (PlaylistAddAction action, IMusicProviderManageApi manage, IChatProvider chat) =
            AlreadyInPlaylistSetup(Result.Success(true));

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"), ("already_message", ""))
        );

        result.Succeeded.Should().BeTrue();
        await manage
            .DidNotReceive()
            .AddPlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task Playlist_add_adds_a_new_track_once_and_sends_the_normal_message()
    {
        (PlaylistAddAction action, IMusicProviderManageApi manage, IChatProvider chat) =
            AlreadyInPlaylistSetup(Result.Success(false));

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def(
                "playlist_add",
                ("playlist_id", "playlist-1"),
                ("message", "Added {track_name}."),
                ("already_message", "duplicate")
            )
        );

        result.Succeeded.Should().BeTrue();
        await manage
            .Received(1)
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Is<IReadOnlyList<string>>(uris =>
                    uris.Count == 1 && uris[0] == "spotify:track:current"
                ),
                Arg.Any<CancellationToken>()
            );
        await chat.Received(1)
            .SendMessageAsync(ChannelId, "Added Current Song.", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Playlist_add_fails_with_the_check_error_and_never_adds_blindly()
    {
        (PlaylistAddAction action, IMusicProviderManageApi manage, IChatProvider chat) =
            AlreadyInPlaylistSetup(Result.Failure<bool>("playlist unreadable", "CHECK_FAILED"));

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("playlist unreadable");
        await manage
            .DidNotReceive()
            .AddPlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            );
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(text => text.Contains("Current Song")),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_replies_with_the_failure_line_naming_the_track_and_playlist_when_the_add_is_rejected()
    {
        (PlaylistAddAction action, IMusicProviderManageApi manage, IChatProvider chat) =
            AlreadyInPlaylistSetup(Result.Success(false));
        manage
            .ListPlaylistsAsync(ChannelId, "spotify", Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ContractPlaylist>>([
                    new ContractPlaylist(
                        "playlist-1",
                        "Road Trip",
                        null,
                        false,
                        3,
                        null,
                        "spotify"
                    ),
                ])
            );
        manage
            .AddPlaylistTracksAsync(
                ChannelId,
                "spotify",
                "playlist-1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("provider rejected the add", "PROVIDER_ERROR"));

        ActionResult result = await action.ExecuteAsync(
            Ctx(),
            Def("playlist_add", ("playlist_id", "playlist-1"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("provider rejected the add");
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(text => text.Contains("Current Song") && text.Contains("Road Trip")),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Playlist_add_without_a_playlist_id_fails_typed()
    {
        IMusicService music = Substitute.For<IMusicService>();
        IMusicProviderManageApi manage = Substitute.For<IMusicProviderManageApi>();
        IChatProvider chat = Substitute.For<IChatProvider>();
        PlaylistAddAction action = new(
            music,
            manage,
            MusicWriteQueueTestKit.Over(manage),
            TestMusicChat.Over(chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("playlist_add"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("playlist_id");
    }

    // ─── song_wrong (!wrongsong) ──────────────────────────────────────────────

    [Fact]
    public async Task Song_wrong_with_a_code_retracts_that_exact_request_not_the_newest()
    {
        // The whole point of the code: "your latest" is ambiguous once somebody has two in the queue. Here
        // the caller names their FIRST one while a newer one of theirs sits behind it.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [
                        new("First Pick", "A", null, 100, "Bamo", 0, "K7QM"),
                        new("Newest Pick", "C", null, 100, "Bamo", 0, "P4XT"),
                    ]
                )
            );
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo", args: "K7QM"),
            Def("song_wrong")
        );

        result.Output.Should().Be("removed: First Pick");
        await music
            .Received(1)
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Song_wrong_refuses_a_code_belonging_to_somebody_else()
    {
        // Naming a request must not become a way to remove other people's. Without the ownership check a
        // viewer could clear the whole queue by reading codes off the overlay.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(null, [new("Their Pick", "A", null, 100, "SomeoneElse", 0, "K7QM")])
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo", args: "K7QM"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        await music.DidNotReceiveWithAnyArgs().RetractRequestAsync(default!, default);
    }

    [Fact]
    public async Task Song_wrong_with_an_unknown_code_removes_nothing_at_all()
    {
        // Falling back to "remove your latest" here would retract a DIFFERENT song than the one they named
        // — the failure mode is silent and the viewer only finds out when the wrong track disappears.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, [new("Mine", "A", null, 100, "Bamo", 0, "P4XT")]));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo", args: "K7QM"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        await music.DidNotReceiveWithAnyArgs().RetractRequestAsync(default!, default);
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(m => m.Contains("K7QM")),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_ignores_an_argument_that_is_not_a_code()
    {
        // "!wrongsong the last one" is not naming a code — it falls back to the newest request rather than
        // being refused, so a viewer who does not know about codes keeps the behaviour they had.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, [new("Mine", "A", null, 100, "Bamo", 0, "P4XT")]));
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo", args: "the last one"),
            Def("song_wrong")
        );

        result.Output.Should().Be("removed: Mine");
    }

    [Fact]
    public async Task Song_wrong_skips_the_callers_track_when_it_is_already_playing()
    {
        // The owner's report — "!wrongsong breaks the queue". Once the provider takes a request it is no
        // longer in the pending queue, so the old code found nothing and answered "you have no queued
        // requests to remove" while the wrong song kept playing. Undoing a request that already started
        // means skipping it.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    Playing() with
                    {
                        RequestedBy = "Bamo",
                        TrackName = "Wrong Track",
                    },
                    [new("Someone Elses", "B", null, 100, "SomeoneElse")]
                )
            );
        music
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Be("skipped: Wrong Track");
        await music
            .Received(1)
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        // Someone else's pending request must survive — undo affects the caller's track only.
        await music.DidNotReceiveWithAnyArgs().RetractRequestAsync(default!, default);
    }

    [Fact]
    public async Task Song_wrong_never_skips_a_track_somebody_else_requested()
    {
        // A viewer typing !wrongsong must not be able to skip the track another viewer is being played.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(Playing() with { RequestedBy = "SomeoneElse" }, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        await music.DidNotReceiveWithAnyArgs().SkipAsync(default!, default!);
    }

    [Fact]
    public async Task Song_wrong_never_skips_a_track_nobody_requested()
    {
        // The streamer's own playlist rolls on between requests. RequestedBy is null then, and treating
        // null as "matches whoever asked" would let any viewer skip the streamer's own music.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(Playing() with { RequestedBy = null }, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        await music.DidNotReceiveWithAnyArgs().SkipAsync(default!, default!);
    }

    [Fact]
    public async Task Song_wrong_says_so_when_the_skip_itself_fails()
    {
        // The wrong song is still playing. Reporting success here would leave the viewer waiting for it to
        // stop, believing the bot had acted.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(Playing() with { RequestedBy = "Bamo" }, []));
        music
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("PROVIDER_UNAVAILABLE", "nope"));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeFalse();
        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                Arg.Is<string>(m => m.Contains("Failed to retract")),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_prefers_a_still_queued_request_over_skipping_what_is_playing()
    {
        // A viewer with a track playing AND another waiting is undoing the one that has not been heard yet.
        // Skipping the playing track instead would take away a song the channel is already enjoying.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    Playing() with
                    {
                        RequestedBy = "Bamo",
                    },
                    [new("Still Waiting", "C", null, 100, "Bamo")]
                )
            );
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Output.Should().Be("removed: Still Waiting");
        await music.DidNotReceiveWithAnyArgs().SkipAsync(default!, default!);
    }

    [Fact]
    public async Task Song_wrong_removes_only_the_callers_newest_queued_request()
    {
        // Queue: [0] Bamo's first, [1] someone else's, [2] Bamo's newest → position 2 goes.
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [
                        new("First Pick", "A", null, 100, "Bamo"),
                        new("Other Pick", "B", null, 100, "SomeoneElse"),
                        new("Newest Pick", "C", null, 100, "Bamo"),
                    ]
                )
            );
        music
            .RetractRequestAsync(ChannelId.ToString(), 2, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Be("removed: Newest Pick");
        await music
            .Received(1)
            .RetractRequestAsync(ChannelId.ToString(), 2, Arg.Any<CancellationToken>());
        // Nobody else's request was touched.
        await music
            .DidNotReceive()
            .RetractRequestAsync(
                ChannelId.ToString(),
                Arg.Is<int>(p => p != 2),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_finishes_quietly_when_the_caller_has_no_queued_request()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, [new("Other Pick", "B", null, 100, "SomeoneElse")]));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        PipelineExecutionContext ctx = Ctx(displayName: "Bamo");

        ActionResult result = await action.ExecuteAsync(ctx, Def("song_wrong"));

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Be("no queued request for the triggering user");
        ctx.ShouldStop.Should().BeTrue();
        ctx.RepliedToChat.Should().BeTrue();
        await music
            .DidNotReceive()
            .RetractRequestAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // Legacy !wrongsong reply texts (WrongSong.cs), each addressed to the caller.

    [Fact]
    public async Task Song_wrong_replies_with_the_legacy_text_when_it_drops_a_queued_request()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, [new("First Pick", "A", null, 100, "Bamo")]));
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo Removed First Pick by A from the queue.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_promises_a_skip_only_when_the_request_is_already_at_the_provider()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(null, [new("First Pick", "A", null, 100, "Bamo", InFlight: true)])
            );
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.RemovedWillSkip);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo Will skip First Pick by A when it starts.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_replies_with_the_legacy_text_when_it_skips_the_playing_track()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    Playing() with
                    {
                        RequestedBy = "Bamo",
                        TrackName = "Wrong Track",
                    },
                    []
                )
            );
        music
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo Skipped Wrong Track by Artist.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_replies_with_the_legacy_text_when_the_caller_has_nothing_to_retract()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo You haven't requested any songs to retract.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_replies_with_the_legacy_text_when_the_skip_fails()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(Playing() with { RequestedBy = "Bamo" }, []));
        music
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("PROVIDER_UNAVAILABLE", "nope"));
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            MusicTestDbContext.New(),
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo Failed to retract your last song.",
                Arg.Any<CancellationToken>()
            );
    }

    private static Domain.Platform.Entities.Record HistoryRow(
        string userId,
        string track,
        string artist
    ) =>
        new()
        {
            BroadcasterId = ChannelId,
            UserId = userId,
            RecordType = Domain.Music.ValueObjects.SongRequestHistory.RecordType,
            Data = JsonSerializer.Serialize(
                new Domain.Music.ValueObjects.SongRequestHistory(
                    "spotify:track:" + track,
                    track,
                    artist,
                    null,
                    "spotify"
                ),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
            ),
        };

    [Fact]
    public async Task Song_wrong_for_a_request_that_played_in_an_earlier_stream_says_there_is_nothing_to_retract()
    {
        // Nothing queued and nothing playing: a request of the caller's that sits in history played in an
        // earlier stream, so there is nothing to skip. The history stays untouched.
        MusicTestDbContext db = MusicTestDbContext.New();
        db.Records.Add(HistoryRow("twitch-42", "Older Song", "Older Artist"));
        db.Records.Add(HistoryRow("twitch-42", "Played Song", "Artist Z"));
        db.Records.Add(HistoryRow("twitch-99", "Someone Elses", "Other"));
        await db.SaveChangesAsync();
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(ChannelId, "msg-1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        SongWrongAction action = new(
            music,
            db,
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        PipelineExecutionContext ctx = Ctx(userId: "twitch-42", displayName: "Bamo");
        ActionResult result = await action.ExecuteAsync(ctx, Def("song_wrong"));

        result.Succeeded.Should().BeTrue();
        ctx.ShouldStop.Should().BeTrue();
        ctx.RepliedToChat.Should().BeTrue();
        await chat.Received(1)
            .SendReplyAsync(
                ChannelId,
                "msg-1",
                "@Bamo You haven't requested any songs to retract.",
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        await music.DidNotReceiveWithAnyArgs().SkipAsync(default!, default!);
        await music.DidNotReceiveWithAnyArgs().RetractRequestAsync(default!, default);
        db.Records.Count().Should().Be(3, "nothing was skipped, so no history record is cleared");
    }

    [Fact]
    public async Task Song_wrong_with_no_request_history_answers_nothing_to_retract_as_a_reply()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        db.Records.Add(HistoryRow("twitch-99", "Someone Elses", "Other"));
        await db.SaveChangesAsync();
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(ChannelId, "msg-1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        SongWrongAction action = new(
            music,
            db,
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(userId: "twitch-42", displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendReplyAsync(
                ChannelId,
                "msg-1",
                "@Bamo You haven't requested any songs to retract.",
                Arg.Any<CancellationToken>()
            );
        db.Records.Count().Should().Be(1);
    }

    [Fact]
    public async Task Song_wrong_falls_back_to_a_plain_message_when_the_reply_is_rejected()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(ChannelId, "msg-1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        SongWrongAction action = new(
            music,
            db,
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        await action.ExecuteAsync(Ctx(displayName: "Bamo"), Def("song_wrong"));

        await chat.Received(1)
            .SendMessageAsync(
                ChannelId,
                "@Bamo You haven't requested any songs to retract.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_wrong_retracting_a_queued_request_also_clears_its_history_record()
    {
        // Without this, the retracted request would linger in the caller's history although it never played.
        MusicTestDbContext db = MusicTestDbContext.New();
        db.Records.Add(HistoryRow("twitch-42", "Mine", "A"));
        Domain.Platform.Entities.Record queued = HistoryRow("twitch-42", "Mine", "A");
        queued.RecordType = Domain.Music.ValueObjects.SongRequestHistory.PendingRecordType;
        db.Records.Add(queued);
        await db.SaveChangesAsync();
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, [new("Mine", "A", null, 100, "Bamo", 0, "P4XT")]));
        music
            .RetractRequestAsync(ChannelId.ToString(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongWrongAction action = new(
            music,
            db,
            TestMusicChat.Over(chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(userId: "twitch-42", displayName: "Bamo"),
            Def("song_wrong")
        );

        result.Output.Should().Be("removed: Mine");
        // Only the waiting request goes: the earlier time this song really played stays counted.
        db.Records.Single()
            .RecordType.Should()
            .Be(Domain.Music.ValueObjects.SongRequestHistory.RecordType);
    }

    // ─── song_ban (!bansong) ──────────────────────────────────────────────────

    [Fact]
    public async Task Song_ban_blocks_the_playing_track_with_the_full_row_shape_and_skips()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        BlockedTrackService blocks = new(db);
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing(uri: "spotify:track:bad", name: "Bad Song"));
        music
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongBanAction action = new(
            music,
            blocks,
            Substitute.For<ISongRequestQueueEditor>(),
            TestMusicChat.Over(chat),
            NullLogger<SongBanAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Ctx(userId: "twitch-42"),
            Def("song_ban", ("reason", "not stream-safe"))
        );

        result.Succeeded.Should().BeTrue();

        // The block row landed with its full shape…
        BlockedTrack row = db.BlockedTracks.Single();
        row.BroadcasterId.Should().Be(ChannelId);
        row.Provider.Should().Be("spotify");
        row.TrackUri.Should().Be("spotify:track:bad");
        row.Title.Should().Be("Bad Song");
        row.Reason.Should().Be("not stream-safe");
        row.BlockedByUserId.Should().Be("twitch-42");
        (await blocks.IsBlockedAsync(ChannelId, "spotify:track:bad")).Should().BeTrue();

        // …AND the playing track was skipped.
        await music
            .Received(1)
            .SkipAsync(
                ChannelId.ToString(),
                "twitch-42",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Song_ban_fails_typed_when_nothing_is_playing_and_neither_blocks_nor_skips()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        BlockedTrackService blocks = new(db);
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns((NowPlaying?)null);
        IChatProvider chat = Substitute.For<IChatProvider>();
        SongBanAction action = new(
            music,
            blocks,
            Substitute.For<ISongRequestQueueEditor>(),
            TestMusicChat.Over(chat),
            NullLogger<SongBanAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(Ctx(), Def("song_ban"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("nothing is currently playing");
        db.BlockedTracks.Should().BeEmpty();
        await music
            .DidNotReceive()
            .SkipAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }
}
