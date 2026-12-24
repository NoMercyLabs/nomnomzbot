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
using NomNomzBot.Domain.Economy.Enums;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// Watch time pays on the sessions the real projection writes: during the stream, for the last windows after
/// it ended, and for every window that was missed, each exactly once.
/// </summary>
public sealed class WatchTimePayoutTests
{
    private const string ViewerPlatformId = "9001";

    private static async Task<Guid> SeedWatcherAsync(
        MoneyHistoryFixture money,
        DateTime streamStart,
        DateTime? streamEnd,
        params int[] activityMinutes
    )
    {
        money.EnableCurrency();
        money.AddRule(EarningSource.WatchTime, rate: 10, windowSeconds: 300);
        money.AddStream("s1", streamStart, streamEnd);
        Guid viewer = money.AddViewer(ViewerPlatformId);
        foreach (int minute in activityMinutes)
            money.JournalChat(ViewerPlatformId, streamStart.AddMinutes(minute));
        await money.FoldWatchSessionsAsync();
        return viewer;
    }

    [Fact]
    public async Task A_viewer_of_a_live_stream_is_paid_for_the_session_the_projection_wrote()
    {
        using MoneyHistoryFixture money = new();
        Guid viewer = await SeedWatcherAsync(
            money,
            MoneyHistoryFixture.Now.AddHours(-1),
            streamEnd: null,
            0,
            16
        );

        await money.RunWatchWorkerAsync();
        await money.RunWatchWorkerAsync();

        money.EarningsOf(viewer).Select(entry => entry.Amount).Should().Equal(10, 10, 10);
        money.WalletOf(viewer)!.Balance.Should().Be(30, "3 full windows of 5 minutes, each once");
    }

    [Fact]
    public async Task The_last_windows_are_paid_after_the_stream_ended()
    {
        using MoneyHistoryFixture money = new();
        Guid viewer = await SeedWatcherAsync(
            money,
            MoneyHistoryFixture.Now.AddHours(-1),
            streamEnd: MoneyHistoryFixture.Now.AddMinutes(-2),
            0,
            20
        );

        await money.RunWatchWorkerAsync();

        money.WalletOf(viewer)!.Balance.Should().Be(40);
    }

    [Fact]
    public async Task Every_missed_window_of_a_long_session_is_paid()
    {
        using MoneyHistoryFixture money = new();
        Guid viewer = await SeedWatcherAsync(
            money,
            MoneyHistoryFixture.Now.AddHours(-3),
            streamEnd: null,
            0,
            120
        );

        await money.RunWatchWorkerAsync();

        money.EarningsOf(viewer).Should().HaveCount(24, "120 minutes hold 24 windows");
        money.WalletOf(viewer)!.Balance.Should().Be(240);
    }

    [Fact]
    public async Task A_session_longer_than_its_stream_is_paid_up_to_the_end_of_the_stream()
    {
        using MoneyHistoryFixture money = new();
        Guid viewer = await SeedWatcherAsync(
            money,
            MoneyHistoryFixture.Now.AddHours(-3),
            streamEnd: null,
            0,
            120
        );
        // The end of the stream became known later: it stopped after 30 minutes.
        money.Db.Streams.Single().EndedAt = new DateTimeOffset(
            MoneyHistoryFixture.Now.AddHours(-3).AddMinutes(30)
        );
        await money.Db.SaveChangesAsync();

        await money.RunWatchWorkerAsync();

        money.WalletOf(viewer)!.Balance.Should().Be(60, "30 minutes hold 6 windows");
    }

    [Fact]
    public async Task A_second_row_of_the_stream_that_appears_later_pays_no_window_again()
    {
        using MoneyHistoryFixture money = new();
        DateTime start = MoneyHistoryFixture.Now.AddHours(-1);
        Guid viewer = await SeedWatcherAsync(money, start, streamEnd: null, 0, 20);
        await money.RunWatchWorkerAsync();
        money.EarningsOf(viewer).Should().HaveCount(4);

        // An import stores the same stream again, with an id that sorts first.
        money.AddStream("a0", start, start.AddMinutes(10));
        money.JournalChat(ViewerPlatformId, start.AddMinutes(30));
        await money.FoldWatchSessionsAsync();
        await money.RunWatchWorkerAsync();
        await money.RunWatchWorkerAsync();

        money
            .EarningsOf(viewer)
            .Select(entry => entry.CreatedAt)
            .Should()
            .Equal(Enumerable.Range(1, 6).Select(window => start.AddMinutes(5 * window)));
        money.WalletOf(viewer)!.Balance.Should().Be(60, "30 minutes hold 6 windows");
    }

    [Fact]
    public async Task A_bot_in_the_chat_earns_no_watch_time()
    {
        using MoneyHistoryFixture money = new();
        DateTime start = MoneyHistoryFixture.Now.AddHours(-1);
        Guid person = await SeedWatcherAsync(money, start, streamEnd: null, 0, 20);
        Guid serviceBot = money.AddViewer("9002", "StreamElements");
        Guid ownBot = money.AddViewer("9003", "ourhelper");
        await money.AddBotAccountAsync("9003");
        foreach (
            (string id, string name) in new[] { ("9002", "StreamElements"), ("9003", "ourhelper") }
        )
        {
            money.JournalChat(id, start, displayName: name);
            money.JournalChat(id, start.AddMinutes(20), displayName: name);
        }
        await money.FoldWatchSessionsAsync();

        await money.RunWatchWorkerAsync();

        money.EarningsOf(person).Should().HaveCount(4);
        money.WalletOf(serviceBot).Should().BeNull();
        money.WalletOf(ownBot).Should().BeNull();
    }
}
