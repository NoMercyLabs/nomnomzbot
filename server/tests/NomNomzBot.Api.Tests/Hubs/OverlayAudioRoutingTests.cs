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
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Hubs.Overlay;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Audio plays on exactly one overlay page. The registry names that page (the newest Audio source; with none,
/// no page and no audio), the notifier sends sound and TTS only to it, and the TTS handler keeps the audio off
/// the widget event so a caption page can never play it.
/// </summary>
public sealed class OverlayAudioRoutingTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-000000000a01");

    [Fact]
    public void The_audio_target_is_the_audio_source_even_when_a_caption_page_joined_before_it()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("caption", Broadcaster);
        registry.RegisterOverlay("audio", Broadcaster);
        registry.MarkAudioSource("audio");

        registry.GetAudioTarget(Broadcaster).Should().Be("audio");
        registry.IsAudioSourceConnected(Broadcaster).Should().BeTrue();
    }

    [Fact]
    public void The_audio_target_ignores_a_caption_page_that_joined_after_the_audio_source()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("audio", Broadcaster);
        registry.MarkAudioSource("audio");
        registry.RegisterOverlay("caption", Broadcaster);

        registry.GetAudioTarget(Broadcaster).Should().Be("audio");
    }

    [Fact]
    public void When_the_audio_source_disconnects_there_is_no_audio_target()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("caption", Broadcaster);
        registry.RegisterOverlay("audio", Broadcaster);
        registry.MarkAudioSource("audio");

        registry.Drop("audio");

        registry.GetAudioTarget(Broadcaster).Should().BeNull();
        registry.IsAudioSourceConnected(Broadcaster).Should().BeFalse();
    }

    [Fact]
    public void With_only_non_audio_pages_open_there_is_no_audio_target()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("caption", Broadcaster);
        registry.RegisterOverlay("bsod", Broadcaster);

        registry.GetAudioTarget(Broadcaster).Should().BeNull();
    }

    [Fact]
    public async Task With_only_non_audio_pages_open_a_tts_line_and_a_sound_clip_reach_no_connection()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("caption-conn", Broadcaster);
        registry.RegisterOverlay("bsod-conn", Broadcaster);
        IOverlayClient caption = Substitute.For<IOverlayClient>();
        IOverlayClient bsod = Substitute.For<IOverlayClient>();
        IHubClients<IOverlayClient> clients = Substitute.For<IHubClients<IOverlayClient>>();
        clients.Client("caption-conn").Returns(caption);
        clients.Client("bsod-conn").Returns(bsod);
        IHubContext<OverlayHub, IOverlayClient> hub = Substitute.For<
            IHubContext<OverlayHub, IOverlayClient>
        >();
        hub.Clients.Returns(clients);
        WidgetNotifier notifier = new(hub, registry);

        await notifier.PlaySoundAsync(Broadcaster.ToString(), new("https://x/a.mp3", 100, "h1"));
        await notifier.TtsSpeakAsync(
            Broadcaster.ToString(),
            new(
                Broadcaster,
                "hello",
                "v1",
                "azure",
                null,
                null,
                null,
                "data:audio/mpeg;base64,AQID"
            )
        );

        await caption.DidNotReceiveWithAnyArgs().PlaySound(default!);
        await caption.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
        await bsod.DidNotReceiveWithAnyArgs().PlaySound(default!);
        await bsod.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
        clients.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void With_no_page_open_there_is_no_audio_target()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("other-channel", Guid.NewGuid());
        registry.RegisterOverlay("gone", Broadcaster);
        registry.Drop("gone");

        registry.GetAudioTarget(Broadcaster).Should().BeNull();
    }

    [Fact]
    public void Of_two_audio_sources_the_newest_one_plays()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("first", Broadcaster);
        registry.MarkAudioSource("first");
        registry.RegisterOverlay("second", Broadcaster);
        registry.MarkAudioSource("second");

        registry.GetAudioTarget(Broadcaster).Should().Be("second");
    }

    private sealed record Pages(
        WidgetNotifier Notifier,
        IHubClients<IOverlayClient> Clients,
        IOverlayClient Audio,
        IOverlayClient Caption
    );

    private static Pages TwoPages()
    {
        OverlayPresenceRegistry registry = new();
        registry.RegisterOverlay("caption-conn", Broadcaster);
        registry.RegisterOverlay("audio-conn", Broadcaster);
        registry.MarkAudioSource("audio-conn");

        IOverlayClient audio = Substitute.For<IOverlayClient>();
        IOverlayClient caption = Substitute.For<IOverlayClient>();
        IHubClients<IOverlayClient> clients = Substitute.For<IHubClients<IOverlayClient>>();
        clients.Client("audio-conn").Returns(audio);
        clients.Client("caption-conn").Returns(caption);
        IHubContext<OverlayHub, IOverlayClient> hub = Substitute.For<
            IHubContext<OverlayHub, IOverlayClient>
        >();
        hub.Clients.Returns(clients);
        return new(new(hub, registry), clients, audio, caption);
    }

    [Fact]
    public async Task A_sound_clip_reaches_only_the_audio_page()
    {
        Pages pages = TwoPages();

        await pages.Notifier.PlaySoundAsync(
            Broadcaster.ToString(),
            new("https://x/clip.mp3", 80, "h1")
        );

        await pages.Audio.Received(1).PlaySound(Arg.Is<PlaySoundPayload>(p => p.Handle == "h1"));
        await pages.Caption.DidNotReceiveWithAnyArgs().PlaySound(default!);
        pages.Clients.DidNotReceiveWithAnyArgs().Group(default!);
    }

    [Fact]
    public async Task A_synced_clip_reaches_only_the_audio_page()
    {
        Pages pages = TwoPages();

        await pages.Notifier.PlaySoundAsync(
            Broadcaster.ToString(),
            new("https://x/cue.mp3", 80, null, true)
        );

        await pages.Audio.Received(1).PlaySound(Arg.Is<PlaySoundPayload>(p => p.Synced));
        await pages.Caption.DidNotReceiveWithAnyArgs().PlaySound(default!);
        pages.Clients.DidNotReceiveWithAnyArgs().Group(default!);
    }

    [Fact]
    public async Task A_stop_reaches_only_the_audio_page_and_the_audio_page_never_speaks_tts()
    {
        Pages pages = TwoPages();

        await pages.Notifier.TtsSpeakAsync(
            Broadcaster.ToString(),
            new(
                Broadcaster,
                "hello",
                "v1",
                "azure",
                null,
                null,
                null,
                "data:audio/mpeg;base64,AQID"
            )
        );
        await pages.Notifier.StopSoundAsync(Broadcaster.ToString(), new(null, true));
        await pages.Notifier.TtsQueueControlAsync(Broadcaster.ToString(), "skip");

        await pages.Audio.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
        await pages.Audio.Received(1).StopSound(Arg.Is<StopSoundPayload>(p => p.All));
        await pages.Audio.DidNotReceiveWithAnyArgs().TtsQueueControl(default!);
        await pages.Caption.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
        await pages.Caption.DidNotReceiveWithAnyArgs().StopSound(default!);
        await pages.Caption.DidNotReceiveWithAnyArgs().TtsQueueControl(default!);
    }

    [Fact]
    public async Task With_no_page_open_nothing_is_sent_anywhere()
    {
        IHubClients<IOverlayClient> clients = Substitute.For<IHubClients<IOverlayClient>>();
        IHubContext<OverlayHub, IOverlayClient> hub = Substitute.For<
            IHubContext<OverlayHub, IOverlayClient>
        >();
        hub.Clients.Returns(clients);
        WidgetNotifier notifier = new(hub, new OverlayPresenceRegistry());

        await notifier.PlaySoundAsync(Broadcaster.ToString(), new("https://x/a.mp3", 100, null));

        clients.ReceivedCalls().Should().BeEmpty();
    }

    // ── JoinWidget: role detection and the SDK version gate ──

    private sealed record Joined(
        OverlayHub Hub,
        OverlayPresenceRegistry Registry,
        IOverlayClient Caller,
        IActionRequiredChangeNotifier Notifier
    );

    private static async Task<Joined> ConnectedPageAsync(
        WidgetTestDbContext db,
        string connectionId,
        OverlayPresenceRegistry? sharedRegistry = null,
        string? previousConnection = null,
        IOverlayClient? previousClient = null,
        IPlaybackInputSink? playback = null
    )
    {
        OverlayTicketService tickets = new(new FakeTimeProvider());
        string ticket = tickets.IssueTicket(new OverlayTokenScope(Broadcaster, null));
        HubCallerContext context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns(connectionId);
        DefaultHttpContext http = new();
        http.Request.QueryString = new("?ticket=" + Uri.EscapeDataString(ticket));
        context.GetHttpContext().Returns(http);
        context.Items.Returns(new Dictionary<object, object?>());
        IOverlayClient caller = Substitute.For<IOverlayClient>();
        IHubCallerClients<IOverlayClient> clients = Substitute.For<
            IHubCallerClients<IOverlayClient>
        >();
        clients.Caller.Returns(caller);
        if (previousConnection is not null && previousClient is not null)
            clients.Client(previousConnection).Returns(previousClient);
        OverlayPresenceRegistry registry = sharedRegistry ?? new();
        IActionRequiredChangeNotifier notifier = Substitute.For<IActionRequiredChangeNotifier>();
        OverlayHub hub = new(
            db,
            WidgetServiceStubs.SavedSettingsOnly(),
            tickets,
            registry,
            Substitute.For<IChannelRegistry>(),
            notifier,
            Substitute.For<IEventBus>(),
            [],
            NullLogger<OverlayHub>.Instance,
            playback
        )
        {
            Context = context,
            Groups = Substitute.For<IGroupManager>(),
            Clients = clients,
        };
        await hub.OnConnectedAsync();
        return new(hub, registry, caller, notifier);
    }

    private static async Task<Guid> SeedWidgetAsync(WidgetTestDbContext db, string naturalKey)
    {
        WidgetGalleryItem item = new() { Name = naturalKey, NaturalKey = naturalKey };
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Broadcaster,
            Name = naturalKey,
            IsEnabled = true,
            GalleryItemId = item.Id,
        };
        db.WidgetGalleryItems.Add(item);
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        return widget.Id;
    }

    [Theory]
    [InlineData("audio")]
    [InlineData("tts_audio")]
    public async Task Joining_the_audio_widget_makes_that_page_the_audio_target(string galleryKey)
    {
        // "tts_audio" is the widget's old key: a gallery row not yet renamed must still count as the audio page.
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, galleryKey);
        Joined page = await ConnectedPageAsync(db, "audio-conn");

        JoinWidgetResponse response = await page.Hub.JoinWidgetWithSdk(
            audioWidget.ToString(),
            "v1"
        );

        response.Success.Should().BeTrue();
        page.Registry.IsAudioSourceConnected(Broadcaster).Should().BeTrue();
        page.Registry.GetAudioTarget(Broadcaster).Should().Be("audio-conn");
        page.Registry.GetAudioWidgetId(Broadcaster).Should().Be(audioWidget);
        await page.Caller.DidNotReceive().WidgetReload();
    }

    [Fact]
    public async Task A_music_player_page_never_gets_sound_or_tts_and_the_bot_audio_page_stays_the_audio_target()
    {
        // Row 27: the Music Player is its own widget. Only the Bot Audio page is the audio target, so the
        // sound clips and TTS lines reach it and never the music page.
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "audio");
        Guid musicWidget = await SeedWidgetAsync(db, "music_player");
        Joined audioPage = await ConnectedPageAsync(db, "audio-conn");
        Joined musicPage = await ConnectedPageAsync(db, "music-conn", audioPage.Registry);
        await audioPage.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");
        await musicPage.Hub.JoinWidgetWithSdk(musicWidget.ToString(), "v1");
        IOverlayClient audioClient = Substitute.For<IOverlayClient>();
        IOverlayClient musicClient = Substitute.For<IOverlayClient>();
        IHubClients<IOverlayClient> clients = Substitute.For<IHubClients<IOverlayClient>>();
        clients.Client("audio-conn").Returns(audioClient);
        clients.Client("music-conn").Returns(musicClient);
        IHubContext<OverlayHub, IOverlayClient> hub = Substitute.For<
            IHubContext<OverlayHub, IOverlayClient>
        >();
        hub.Clients.Returns(clients);
        WidgetNotifier notifier = new(hub, audioPage.Registry);

        await notifier.PlaySoundAsync(Broadcaster.ToString(), new("https://x/a.mp3", 100, "h1"));
        await notifier.TtsSpeakAsync(
            Broadcaster.ToString(),
            new(
                Broadcaster,
                "hello",
                "v1",
                "azure",
                null,
                null,
                null,
                "data:audio/mpeg;base64,AQID"
            )
        );

        audioPage.Registry.GetAudioTarget(Broadcaster).Should().Be("audio-conn");
        await audioClient.Received(1).PlaySound(Arg.Any<PlaySoundPayload>());
        await audioClient.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
        await musicClient.DidNotReceiveWithAnyArgs().PlaySound(default!);
        await musicClient.DidNotReceiveWithAnyArgs().TtsSpeak(default!);
    }

    [Fact]
    public async Task A_music_page_becoming_ready_tells_the_director_the_output_is_attached()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "music_player");
        Joined page = await ConnectedPageAsync(db, "audio-conn");
        await page.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");
        IPlaybackInputSink requests = Substitute.For<IPlaybackInputSink>();

        await page.Hub.WidgetReady(audioWidget.ToString(), requests);

        await requests
            .Received(1)
            .SendAsync(
                Broadcaster,
                Arg.Is<OutputAttached>(o => !o.PageIsPlaying),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_music_page_resuming_a_track_gets_it_back_and_pushes_nothing_itself()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "music_player");
        Joined page = await ConnectedPageAsync(db, "audio-conn");
        await page.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");
        IPlaybackInputSink requests = Substitute.For<IPlaybackInputSink>();

        await page.Hub.WidgetReady(audioWidget.ToString(), requests);

        requests
            .ReceivedCalls()
            .Should()
            .ContainSingle("the hub only reports the attach; the director decides what plays");
        await requests
            .Received(1)
            .SendAsync(Broadcaster, Arg.Any<OutputAttached>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_new_music_page_silences_the_old_player_before_taking_over()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "music_player");
        Joined first = await ConnectedPageAsync(db, "first-audio");
        await first.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");
        Joined second = await ConnectedPageAsync(
            db,
            "second-audio",
            first.Registry,
            "first-audio",
            first.Caller
        );

        await second.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");

        second.Registry.GetMusicTarget(Broadcaster).Should().Be("second-audio");
        WidgetEventDto stop = first
            .Caller.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IOverlayClient.WidgetEvent))
            .Select(c => (WidgetEventDto)c.GetArguments()[0]!)
            .Should()
            .ContainSingle()
            .Subject;
        stop.WidgetId.Should().Be(audioWidget.ToString());
        stop.EventType.Should().Be("youtube.stop");
        stop.Data.Should().BeEquivalentTo(new { handoff = true });

        IPlaybackInputSink requests = Substitute.For<IPlaybackInputSink>();
        await second.Hub.WidgetReady(audioWidget.ToString(), requests);
        await requests
            .Received(1)
            .SendAsync(
                Broadcaster,
                Arg.Is<OutputAttached>(o => !o.PageIsPlaying),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_music_page_that_reported_its_video_playing_is_not_made_to_reload_it()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "music_player");
        Joined page = await ConnectedPageAsync(db, "audio-conn");
        await page.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");
        IYouTubePlayerReportService reports = Substitute.For<IYouTubePlayerReportService>();
        reports
            .ReportAsync(default, default, default!, default!, default)
            .ReturnsForAnyArgs(Result.Success());

        // A page that kept playing through a bot restart reports its video as it rejoins, before WidgetReady.
        (
            await page.Hub.ReportYouTubePlayerState(
                audioWidget.ToString(),
                "dQw4w9WgXcQ",
                "PLAYING",
                61_000,
                reports
            )
        )
            .Should()
            .BeTrue();
        IPlaybackInputSink requests = Substitute.For<IPlaybackInputSink>();

        await page.Hub.WidgetReady(audioWidget.ToString(), requests);

        await requests
            .Received(1)
            .SendAsync(
                Broadcaster,
                Arg.Is<OutputAttached>(o => o.PageIsPlaying),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_last_music_page_leaving_tells_the_director_the_output_is_gone()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid musicWidget = await SeedWidgetAsync(db, "music_player");
        IPlaybackInputSink director = Substitute.For<IPlaybackInputSink>();
        Joined page = await ConnectedPageAsync(db, "music-conn", playback: director);
        await page.Hub.JoinWidgetWithSdk(musicWidget.ToString(), "v1");

        await page.Hub.OnDisconnectedAsync(null);

        page.Registry.IsMusicSourceConnected(Broadcaster).Should().BeFalse();
        await director
            .Received(1)
            .SendAsync(Broadcaster, Arg.Any<OutputDetached>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_page_that_is_no_music_player_leaving_tells_the_director_nothing()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "audio");
        IPlaybackInputSink director = Substitute.For<IPlaybackInputSink>();
        Joined page = await ConnectedPageAsync(db, "audio-conn", playback: director);
        await page.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");

        await page.Hub.OnDisconnectedAsync(null);

        director.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_replaced_music_page_leaving_tells_the_director_nothing()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid musicWidget = await SeedWidgetAsync(db, "music_player");
        IPlaybackInputSink director = Substitute.For<IPlaybackInputSink>();
        Joined old = await ConnectedPageAsync(db, "old-music", playback: director);
        await old.Hub.JoinWidgetWithSdk(musicWidget.ToString(), "v1");
        Joined current = await ConnectedPageAsync(
            db,
            "new-music",
            old.Registry,
            "old-music",
            old.Caller,
            director
        );
        await current.Hub.JoinWidgetWithSdk(musicWidget.ToString(), "v1");

        await old.Hub.OnDisconnectedAsync(null);

        director.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task An_audio_source_joining_and_leaving_signals_the_inbox_each_time()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid audioWidget = await SeedWidgetAsync(db, "audio");
        Joined page = await ConnectedPageAsync(db, "audio-conn");
        page.Notifier.ClearReceivedCalls();

        await page.Hub.JoinWidgetWithSdk(audioWidget.ToString(), "v1");

        page.Registry.IsAudioSourceConnected(Broadcaster).Should().BeTrue();
        page.Notifier.Received(1).NotifyChanged(Broadcaster);
        page.Notifier.ClearReceivedCalls();

        await page.Hub.OnDisconnectedAsync(null);

        page.Registry.IsAudioSourceConnected(Broadcaster).Should().BeFalse();
        page.Notifier.Received(1).NotifyChanged(Broadcaster);
    }

    [Fact]
    public async Task A_page_connecting_signals_the_inbox_so_a_missing_audio_source_shows_at_once()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();

        Joined page = await ConnectedPageAsync(db, "caption-conn");

        page.Registry.IsOverlayConnected(Broadcaster).Should().BeTrue();
        page.Notifier.Received(1).NotifyChanged(Broadcaster);
    }

    [Fact]
    public async Task Joining_a_caption_widget_does_not_make_it_an_audio_source()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid captionWidget = await SeedWidgetAsync(db, "tts_caption");
        Joined page = await ConnectedPageAsync(db, "caption-conn");

        await page.Hub.JoinWidgetWithSdk(captionWidget.ToString(), "v1");

        page.Registry.IsAudioSourceConnected(Broadcaster).Should().BeFalse();
        page.Registry.GetTtsTarget(Broadcaster).Should().Be("caption-conn");
    }

    [Fact]
    public async Task A_join_without_an_sdk_version_is_told_to_reload_to_pick_up_the_new_sdk()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid captionWidget = await SeedWidgetAsync(db, "tts_caption");
        Joined page = await ConnectedPageAsync(db, "old-sdk-conn");

        await page.Hub.JoinWidget(captionWidget.ToString());

        await page.Caller.Received(1).WidgetReload();
    }

    // A deploy swaps the container: the OBS page reconnects to the new one but still runs the old theme, SDK and
    // widget build. The join compares what the page loaded with what the server now serves.
    [Theory]
    [InlineData("old-bundle-hash", true)]
    [InlineData("new-bundle-hash", false)]
    public async Task A_page_that_loaded_an_older_build_is_told_to_reload_on_join(
        string loadedBundleHash,
        bool reloads
    )
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid nowPlaying = await SeedWidgetAsync(db, "now_playing");
        await ActivateBuildAsync(db, nowPlaying, "new-bundle-hash");
        Joined page = await ConnectedPageAsync(db, "obs-conn");

        JoinWidgetResponse response = await page.Hub.JoinWidgetWithSdk(
            nowPlaying.ToString(),
            OverlayPageVersion.Of(loadedBundleHash)
        );

        response.Success.Should().BeTrue();
        await page.Caller.Received(reloads ? 1 : 0).WidgetReload();
    }

    [Fact]
    public async Task A_page_from_before_page_versions_reports_only_its_sdk_hash_and_is_told_to_reload()
    {
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid nowPlaying = await SeedWidgetAsync(db, "now_playing");
        await ActivateBuildAsync(db, nowPlaying, "new-bundle-hash");
        Joined page = await ConnectedPageAsync(db, "old-page-conn");

        await page.Hub.JoinWidgetWithSdk(nowPlaying.ToString(), "815036b98ce4");

        await page.Caller.Received(1).WidgetReload();
    }

    private static async Task ActivateBuildAsync(
        WidgetTestDbContext db,
        Guid widgetId,
        string contentHash
    )
    {
        WidgetVersion version = new()
        {
            WidgetId = widgetId,
            BroadcasterId = Broadcaster,
            VersionNumber = 1,
            BuildStatus = "success",
            ContentHash = contentHash,
        };
        db.WidgetVersions.Add(version);
        Widget widget =
            await db.Widgets.FindAsync(widgetId) ?? throw new InvalidOperationException();
        widget.ActiveVersionId = version.Id;
        await db.SaveChangesAsync();
    }

    // ── TtsSpeakBroadcastHandler: audio rides the raw target only ──

    [Fact]
    public async Task Server_audio_goes_to_the_audio_page_and_the_widget_event_carries_none()
    {
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();
        using WidgetTestDbContext db = WidgetTestDbContext.New();
        Widget caption = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Broadcaster,
            Name = "caption",
            IsEnabled = true,
            EventSubscriptions = ["tts_speak"],
        };
        db.Widgets.Add(caption);
        await db.SaveChangesAsync();
        TtsSpeakBroadcastHandler handler = new(
            db,
            notifier,
            Substitute.For<IOverlayPresenceRegistry>(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            new OverlayAudioLane(TimeProvider.System),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Broadcaster,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
            }
        );

        await notifier
            .Received(1)
            .TtsSpeakAsync(
                Broadcaster.ToString(),
                Arg.Is<TtsSpeakPayload>(p =>
                    p.Text == "hello chat"
                    && p.VoiceId == "en-US-AvaNeural"
                    && p.AudioUrl == "data:audio/mpeg;base64,AQIDBA=="
                ),
                Arg.Any<CancellationToken>()
            );
        await notifier
            .Received(1)
            .SendWidgetEventAsync(
                Broadcaster.ToString(),
                caption.Id.ToString(),
                Arg.Is<WidgetEventDto>(e =>
                    e.EventType == "tts_speak"
                    && ((TtsSpeakWidgetPayload)e.Data!).AudioUrl == null
                    && ((TtsSpeakWidgetPayload)e.Data!).Text == "hello chat"
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
