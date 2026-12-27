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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.Lockdown;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A lockdown keeps alerts, TTS and overlay chat off the stream. The real lockdown service engages a real
/// window; the assertions are on what reaches the notifier that talks to the overlay pages.
/// </summary>
public sealed class LockdownStreamOutputTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-000000001501");
    private static readonly Guid OtherChannel = Guid.Parse("0199c000-0000-7000-8000-000000001502");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly FakeTimeProvider _time = new(new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero));
    private readonly MemoryCacheService _cache = new(
        new MemoryCache(new MemoryCacheOptions()),
        NullLogger<MemoryCacheService>.Instance
    );
    private readonly IWidgetNotifier _overlay = Substitute.For<IWidgetNotifier>();
    private readonly WarningCounter _log = new();
    private readonly List<AppDbContext> _contexts = [];

    public LockdownStreamOutputTests()
    {
        _connection.Open();
        AppDbContext db = NewDbContext();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    public void Dispose()
    {
        foreach (AppDbContext db in _contexts)
            db.Dispose();
        _connection.Dispose();
    }

    [Theory]
    [InlineData(LockdownOutput.Alerts, 3)]
    [InlineData(LockdownOutput.Tts, 2)]
    [InlineData(LockdownOutput.OverlayChat, 1)]
    public async Task A_kind_is_silent_while_locked_and_back_after_the_end_without_a_replay(
        LockdownOutput output,
        int exits
    )
    {
        LockdownService lockdown = NewService(_cache);
        LockdownGatedWidgetNotifier notifier = new(_overlay, lockdown);

        await SendAsync(notifier, Channel, output);
        _overlay.ReceivedCalls().Should().HaveCount(exits);

        await EngageAsync(lockdown);
        await SendAsync(notifier, Channel, output);
        _overlay.ReceivedCalls().Should().HaveCount(exits, "nothing leaves during the window");

        await SendAsync(notifier, OtherChannel, output);
        _overlay.ReceivedCalls().Should().HaveCount(2 * exits, "that channel has no lockdown");

        (await lockdown.EndAsync(Channel, "twitch")).IsSuccess.Should().BeTrue();
        _overlay.ReceivedCalls().Should().HaveCount(2 * exits, "dropped output is not replayed");

        await SendAsync(notifier, Channel, output);
        _overlay.ReceivedCalls().Should().HaveCount(3 * exits);
    }

    [Theory]
    [InlineData(LockdownOutput.Alerts, 3)]
    [InlineData(LockdownOutput.Tts, 2)]
    [InlineData(LockdownOutput.OverlayChat, 1)]
    public async Task A_kind_comes_back_when_the_window_runs_out(LockdownOutput output, int exits)
    {
        LockdownService lockdown = NewService(_cache);
        LockdownGatedWidgetNotifier notifier = new(_overlay, lockdown);
        await EngageAsync(lockdown);
        await SendAsync(notifier, Channel, output);
        _overlay.ReceivedCalls().Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(SpamDefenseDefaults.LockdownMinutes + 1));
        await SendAsync(notifier, Channel, output);

        _overlay.ReceivedCalls().Should().HaveCount(exits);
    }

    [Fact]
    public async Task Stopping_and_removing_output_still_works_while_locked()
    {
        LockdownService lockdown = NewService(_cache);
        LockdownGatedWidgetNotifier notifier = new(_overlay, lockdown);
        await EngageAsync(lockdown);
        string channel = Channel.ToString();
        StopSoundPayload stop = new(Handle: null, All: true);
        WidgetEventDto nowPlaying = new("widget", "now_playing", Data: null);

        await notifier.StopSoundAsync(channel, stop);
        await notifier.TtsQueueControlAsync(channel, "skip");
        await notifier.ReloadWidgetAsync(channel, "widget");
        await notifier.SendWidgetEventAsync(channel, "widget", nowPlaying);

        await _overlay.Received(1).StopSoundAsync(channel, stop, Arg.Any<CancellationToken>());
        await _overlay
            .Received(1)
            .TtsQueueControlAsync(channel, "skip", null, Arg.Any<CancellationToken>());
        await _overlay
            .Received(1)
            .ReloadWidgetAsync(channel, "widget", Arg.Any<CancellationToken>());
        await _overlay
            .Received(1)
            .SendWidgetEventAsync(channel, "widget", nowPlaying, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_failing_lockdown_check_lets_output_through_and_writes_one_warning()
    {
        LockdownGatedWidgetNotifier notifier = new(_overlay, NewService(new BrokenCache()));

        await SendAsync(notifier, Channel, LockdownOutput.OverlayChat);

        _overlay.ReceivedCalls().Should().HaveCount(1);
        _log.Warnings.Should().Be(1);
    }

    [Fact]
    public async Task The_check_reads_the_cache_and_an_engage_by_the_other_instance_is_seen_at_once()
    {
        LockdownService blue = NewService(_cache);
        LockdownService green = NewService(_cache);
        (await blue.IsOutputSilencedAsync(Channel, LockdownOutput.Alerts)).Should().BeFalse();

        // A row no service wrote leaves the cache as it was: the check did not go to the database again.
        AppDbContext db = NewDbContext();
        DateTime now = _time.GetUtcNow().UtcDateTime;
        db.LockdownWindows.Add(
            new LockdownWindowRecord
            {
                BroadcasterId = Channel,
                Platform = "kick",
                Trigger = "raid",
                StartedAt = now,
                ExpiresAt = now.AddMinutes(5),
            }
        );
        await db.SaveChangesAsync();
        (await blue.IsOutputSilencedAsync(Channel, LockdownOutput.Alerts)).Should().BeFalse();

        await EngageAsync(green);

        (await blue.IsOutputSilencedAsync(Channel, LockdownOutput.Alerts)).Should().BeTrue();
    }

    private AppDbContext NewDbContext()
    {
        AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options
        );
        _contexts.Add(db);
        return db;
    }

    private LockdownService NewService(ICacheService cache)
    {
        ISpamDefenseService spam = Substitute.For<ISpamDefenseService>();
        spam.GetSettingsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new SpamDefenseSettings());
        return new(NewDbContext(), spam, [], _time, Substitute.For<IEventBus>(), cache, _log);
    }

    private static async Task EngageAsync(LockdownService lockdown) =>
        (await lockdown.EngageAsync(Channel, "twitch", "raid", [LockdownControl.SlowMode]))
            .IsSuccess.Should()
            .BeTrue();

    /// <summary>Uses every exit the notifier has for one kind.</summary>
    private static async Task SendAsync(
        IWidgetNotifier notifier,
        Guid channelId,
        LockdownOutput output
    )
    {
        string channel = channelId.ToString();
        PlaySoundPayload clip = new("https://cdn.test/clip.mp3", Volume: 100, Handle: null);
        switch (output)
        {
            case LockdownOutput.Alerts:
                await notifier.SendWidgetEventAsync(channel, "w", new("w", "follow", Data: null));
                await notifier.BroadcastOverlayEventAsync(channel, new("supporter.tip", "{}"));
                await notifier.PlaySoundAsync(channel, clip);
                break;
            case LockdownOutput.Tts:
                await notifier.TtsSpeakAsync(
                    channel,
                    new(channelId, "hello", "voice-1", "edge", CueId: null, Options: null)
                );
                await notifier.PlayTtsClipAsync(channel, clip);
                break;
            case LockdownOutput.OverlayChat:
                await notifier.SendWidgetEventAsync(
                    channel,
                    "w",
                    new("w", "ChatMessage", Data: null)
                );
                break;
        }
    }

    private sealed class BrokenCache : ICacheService
    {
        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) =>
            throw new InvalidOperationException("cache down");

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        ) => throw new InvalidOperationException("cache down");

        public Task RemoveAsync(string key, CancellationToken ct = default) =>
            throw new InvalidOperationException("cache down");

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
            throw new InvalidOperationException("cache down");
    }

    private sealed class WarningCounter : ILogger<LockdownService>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (logLevel == LogLevel.Warning)
                Warnings++;
        }
    }
}
