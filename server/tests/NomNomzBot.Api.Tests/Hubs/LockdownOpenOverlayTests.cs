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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Tests.Controllers;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.Lockdown;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>A lockdown stops what viewers can trigger, also in a page that is already open.</summary>
public sealed class LockdownOpenOverlayTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-000000001511");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _time = new(new(2026, 12, 27, 20, 0, 0, TimeSpan.Zero));
    private readonly IWidgetNotifier _overlay = Substitute.For<IWidgetNotifier>();
    private readonly ILockdownStreamNotifier _stream = Substitute.For<ILockdownStreamNotifier>();
    private readonly OutboundSanctionAccessor _sanctions = new();
    private readonly LockdownService _lockdown;
    private readonly LockdownGatedWidgetNotifier _notifier;

    public LockdownOpenOverlayTests()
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
            _time,
            Substitute.For<IEventBus>(),
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            ),
            NullLogger<LockdownService>.Instance,
            _stream,
            _sanctions
        );
        _notifier = new(_overlay, _lockdown);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Theory]
    [InlineData("game.running")]
    [InlineData("custom.heartrate")]
    [InlineData("my_own_event")]
    [InlineData("voice_trigger")]
    [InlineData("goal")]
    [InlineData("poll_progress")]
    [InlineData("prediction_progress")]
    [InlineData("sr_queue")]
    public async Task A_widget_event_is_held_back_during_the_lockdown_and_returns_after_it(
        string eventType
    )
    {
        await EngageAsync();
        await SendAsync(eventType);
        _overlay.ReceivedCalls().Should().BeEmpty();

        await _lockdown.EndAsync(Channel, "twitch");
        await SendAsync(eventType);

        _overlay.ReceivedCalls().Should().HaveCount(1);
        await _stream.Received(1).RefreshAsync(Channel, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("now_playing")]
    [InlineData("poll_begin")]
    public async Task Music_and_a_poll_the_streamer_starts_stay_on(string eventType)
    {
        await EngageAsync();

        await SendAsync(eventType);

        _overlay.ReceivedCalls().Should().HaveCount(1);
    }

    [Theory]
    [InlineData("sounds:write", 1)]
    [InlineData("economy:games:play", 0)]
    public async Task The_streamer_passes_a_lockdown_and_a_viewer_on_the_website_does_not(
        string actionKey,
        int sent
    )
    {
        await EngageAsync();
        using IDisposable request = _sanctions.Begin(
            OutboundSanction.UserAction(actionKey, Guid.NewGuid())
        );

        await SendAsync("my_own_event");

        _overlay.ReceivedCalls().Should().HaveCount(sent);
    }

    [Fact]
    public async Task A_dropped_sound_takes_no_place_in_the_audio_lane()
    {
        OverlayAudioLane lane = new(_time);
        SoundClipOverlayNotifierAdapter sounds = new(
            _notifier,
            lane,
            Substitute.For<IChannelRegistry>()
        );
        await EngageAsync();

        await sounds.PlaySoundAsync(
            Channel,
            new(Guid.NewGuid(), "https://cdn.test/clip.mp3", 100, 5000)
        );

        lane.RemainingMs(Channel).Should().Be(0);
    }

    [Fact]
    public void An_open_page_drops_the_line_and_the_sound_it_still_holds()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();
        page.Deliver("TtsSpeak", new { text = "one", audioUrl = "https://x/one.mp3" });
        page.Deliver("PlaySound", new { playbackUrl = "https://x/clip.mp3", volume = 100 });

        page.Deliver("Retract", new { reason = LockdownStreamNotifier.ClearReason });
        page.Evaluate("__elements[0].fire('ended')");

        page.Text("__elements[0].playing").Should().Be("false");
        page.Text("__elements[1].playing").Should().Be("false");
    }

    private async Task EngageAsync()
    {
        (await _lockdown.EngageAsync(Channel, "twitch", "raid", [LockdownControl.SlowMode]))
            .IsSuccess.Should()
            .BeTrue();
        await _stream.Received(1).ClearAsync(Channel, Arg.Any<CancellationToken>());
    }

    private Task SendAsync(string eventType) =>
        _notifier.SendWidgetEventAsync(Channel.ToString(), "w", new("w", eventType, Data: null));
}
