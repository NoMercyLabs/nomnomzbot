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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.MediaShare.Playback;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// What a lockdown does to the pages: a lockdown on a linked chat reaches the overlays of the channel
/// that owns them, and only the widgets that show saved data reload after it.
/// </summary>
public sealed class LockdownStreamNotifierTests : IDisposable
{
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000015a1");
    private static readonly Guid Twitch = Guid.Parse("0199c000-0000-7000-8000-0000000015b1");
    private static readonly Guid YouTube = Guid.Parse("0199c000-0000-7000-8000-0000000015b2");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _time = new(new(2026, 12, 27, 20, 0, 0, TimeSpan.Zero));
    private readonly IHubClients<IOverlayClient> _clients = Substitute.For<
        IHubClients<IOverlayClient>
    >();
    private readonly IMusicDuckScheduler _ducks = Substitute.For<IMusicDuckScheduler>();
    private readonly OverlayAudioLane _lane;
    private readonly ServiceProvider _provider;
    private readonly LockdownStreamNotifier _stream;

    public LockdownStreamNotifierTests()
    {
        _connection.Open();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        AddChannel(Twitch, AuthEnums.Platform.Twitch, "tw15", "streamer");
        AddChannel(YouTube, AuthEnums.Platform.YouTube, "UC15", "streamer yt");
        _db.SaveChanges();

        IMediaShareService queue = Substitute.For<IMediaShareService>();
        queue
            .GetQueueAsync(
                Arg.Any<Guid>(),
                Arg.Any<MediaShareFilter>(),
                Arg.Any<PaginationParams>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<PagedList<MediaShareRequestDto>>("none", "NOT_FOUND"));
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .EnsureSystemWidgetAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<WidgetDetail>("none", "NOT_FOUND"));
        IMediaSharePlaybackService playback = Substitute.For<IMediaSharePlaybackService>();

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(_db);
        services.AddSingleton(playback);
        services.AddSingleton(
            new MediaShareAutoStartHandler(
                queue,
                playback,
                widgets,
                Substitute.For<IOverlayPresenceRegistry>(),
                _time
            )
        );
        foreach (string key in (string[])["labels", "media_share", "chat_box"])
        {
            IWidgetSeedProvider seed = Substitute.For<IWidgetSeedProvider>();
            seed.NaturalKey.Returns(key);
            services.AddSingleton(seed);
        }
        _provider = services.BuildServiceProvider();

        IHubContext<OverlayHub, IOverlayClient> hub = Substitute.For<
            IHubContext<OverlayHub, IOverlayClient>
        >();
        hub.Clients.Returns(_clients);
        _lane = new(_time);
        _stream = new(
            new WidgetNotifier(hub, Substitute.For<IOverlayPresenceRegistry>()),
            _lane,
            _ducks,
            _provider.GetRequiredService<IServiceScopeFactory>()
        );
    }

    public void Dispose()
    {
        _provider.Dispose();
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task A_lockdown_on_a_linked_chat_clears_the_owners_pages_and_the_sound_of_both()
    {
        IOverlayClient pages = Substitute.For<IOverlayClient>();
        _clients.Group($"overlay-{Twitch}").Returns(pages);
        _lane.Enqueue(Twitch, 5000);
        _lane.Enqueue(YouTube, 5000);

        await _stream.ClearAsync(YouTube);

        await pages
            .Received(1)
            .Retract(new RetractPayload(Twitch, null, null, LockdownStreamNotifier.ClearReason));
        _lane.RemainingMs(Twitch).Should().Be(0);
        _lane.RemainingMs(YouTube).Should().Be(0);
        await _ducks.Received(1).ReleaseAsync(Twitch);
        await _ducks.Received(1).ReleaseAsync(YouTube);
    }

    [Fact]
    public async Task After_it_only_the_widgets_with_saved_data_reload_on_the_owners_pages()
    {
        Guid labels = AddWidget("labels");
        Guid mediaShare = AddWidget("media_share");
        Guid chatBox = AddWidget("chat_box");
        await _db.SaveChangesAsync();
        IOverlayClient labelsPage = PageOf(labels);
        IOverlayClient mediaPage = PageOf(mediaShare);
        IOverlayClient chatPage = PageOf(chatBox);

        await _stream.RefreshAsync(YouTube);

        await labelsPage.Received(1).WidgetReload();
        await mediaPage.DidNotReceive().WidgetReload();
        await chatPage.DidNotReceive().WidgetReload();
    }

    private IOverlayClient PageOf(Guid widgetId)
    {
        IOverlayClient page = Substitute.For<IOverlayClient>();
        _clients.Group($"widget-{Twitch}-{widgetId}").Returns(page);
        return page;
    }

    private void AddChannel(Guid id, string platform, string externalId, string name) =>
        _db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = Owner,
                Provider = platform,
                ExternalChannelId = externalId,
                TwitchChannelId = platform == AuthEnums.Platform.Twitch ? externalId : null,
                Name = name,
                NameNormalized = name,
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );

    private Guid AddWidget(string naturalKey)
    {
        Guid galleryId = Guid.CreateVersion7();
        Guid widgetId = Guid.CreateVersion7();
        _db.WidgetGalleryItems.Add(
            new()
            {
                Id = galleryId,
                Name = naturalKey,
                NaturalKey = naturalKey,
            }
        );
        _db.Widgets.Add(
            new()
            {
                Id = widgetId,
                BroadcasterId = Twitch,
                Name = naturalKey,
                GalleryItemId = galleryId,
            }
        );
        return widgetId;
    }
}
