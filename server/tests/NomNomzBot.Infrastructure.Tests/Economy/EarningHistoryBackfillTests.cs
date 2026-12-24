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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// The one-time history run: every past support event and watched window reaches the wallet once, at the
/// moment it was earned, and nothing is sent anywhere.
/// </summary>
public sealed class EarningHistoryBackfillTests
{
    private static readonly DateTime Past = MoneyHistoryFixture.Now.AddDays(-30);

    /// <summary>Runs a step before each ledger transaction, to put another writer or a crash right there.</summary>
    private sealed class HookedUnitOfWork(AppDbContext db, Func<Task> beforeTransaction)
        : UnitOfWork(db),
            IUnitOfWork
    {
        async Task<T> IUnitOfWork.ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken,
            Func<T, bool>? shouldCommit
        )
        {
            await beforeTransaction();
            return await ExecuteInTransactionAsync(operation, cancellationToken, shouldCommit);
        }
    }

    private static MoneyHistoryFixture WithHook(Func<Task> beforeTransaction) =>
        new(services =>
            services.AddScoped<IUnitOfWork>(provider => new HookedUnitOfWork(
                provider.GetRequiredService<AppDbContext>(),
                beforeTransaction
            ))
        );

    private static void Prepare(MoneyHistoryFixture money)
    {
        money.AddChannel();
        money.EnableCurrency();
        money.AddRule(EarningSource.Subscription, rate: 100);
        money.AddRule(EarningSource.GiftSubscription, rate: 50);
        money.AddRule(EarningSource.Cheer, rate: 1);
        money.AddRule(EarningSource.WatchTime, rate: 10, windowSeconds: 300);
    }

    private static CheerEvent Cheer(
        string viewer,
        int bits,
        DateTime at,
        bool isAnonymous = false
    ) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = viewer,
            UserDisplayName = $"viewer{viewer}",
            Bits = bits,
            Message = "",
            IsAnonymous = isAnonymous,
        };

    private static GiftSubscriptionEvent Gift(
        string gifter,
        int count,
        DateTime at,
        bool isAnonymous = false
    ) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            OccurredAt = new DateTimeOffset(at),
            GifterUserId = gifter,
            GifterDisplayName = $"viewer{gifter}",
            Tier = "1000",
            GiftCount = count,
            IsAnonymous = isAnonymous,
            Recipients = [],
        };

    private static NewSubscriptionEvent Subscribe(string viewer, DateTime at, bool isGift) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = viewer,
            UserDisplayName = $"viewer{viewer}",
            Tier = "1000",
            IsGift = isGift,
        };

    private static ResubscriptionEvent Resub(string viewer, DateTime at) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = viewer,
            UserDisplayName = $"viewer{viewer}",
            Tier = "1000",
            CumulativeMonths = 12,
            StreakMonths = 3,
        };

    private static BitsUsedEvent UseBits(string viewer, int bits, string type, DateTime at) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = viewer,
            UserDisplayName = $"viewer{viewer}",
            UserLogin = $"viewer{viewer}",
            Bits = bits,
            Type = type,
        };

    private static void ShouldHoldOne(
        MoneyHistoryFixture money,
        Guid viewer,
        CurrencyEntryType type,
        long amount,
        DateTime at
    )
    {
        CurrencyLedgerEntry entry = money.EarningsOf(viewer).Should().ContainSingle().Subject;
        entry.EntryType.Should().Be(type);
        entry.Amount.Should().Be(amount);
        entry.BalanceAfter.Should().Be(amount);
        entry.CreatedAt.Should().Be(at, "the boards count points at the moment they were earned");
        entry.Reason.Should().Be(CurrencyEarningService.HistoryReason);
        CurrencyAccount wallet = money.WalletOf(viewer)!;
        wallet.Balance.Should().Be(amount);
        wallet.LifetimeEarned.Should().Be(amount);
    }

    [Fact]
    public async Task Past_support_reaches_the_wallet_at_the_moment_it_was_given_and_in_silence()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid gifter = money.AddViewer("1");
        Guid resubscriber = money.AddViewer("2");
        Guid subscriber = money.AddViewer("3");
        Guid cheerer = money.AddViewer("4");
        Guid powerUpUser = money.AddViewer("5");
        money.Journal(Gift("1", count: 5, Past), "import");
        money.Journal(Resub("2", Past.AddDays(1)));
        money.Journal(Subscribe("3", Past.AddDays(2), isGift: false));
        money.Journal(Cheer("4", bits: 300, Past.AddDays(3)));
        money.Journal(UseBits("5", bits: 80, "power_up", Past.AddDays(4)));

        (await money.RunHistoryAsync()).Should().BeTrue();

        ShouldHoldOne(money, gifter, CurrencyEntryType.EarnGiftSubscription, 250, Past);
        ShouldHoldOne(
            money,
            resubscriber,
            CurrencyEntryType.EarnSubscription,
            100,
            Past.AddDays(1)
        );
        ShouldHoldOne(money, subscriber, CurrencyEntryType.EarnSubscription, 100, Past.AddDays(2));
        ShouldHoldOne(money, cheerer, CurrencyEntryType.EarnCheer, 300, Past.AddDays(3));
        ShouldHoldOne(money, powerUpUser, CurrencyEntryType.EarnCheer, 80, Past.AddDays(4));
        money.Bus.Snapshot().Should().BeEmpty("a payment from history alerts nobody");
    }

    [Fact]
    public async Task What_is_not_money_of_the_viewer_pays_nothing()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        money.Journal(Gift("1", count: 5, Past, isAnonymous: true));
        money.Journal(Cheer("1", bits: 100, Past, isAnonymous: true));
        money.Journal(Subscribe("1", Past, isGift: true));
        money.Journal(UseBits("1", bits: 100, "cheer", Past));
        money.Journal(Cheer("1", bits: 100, Past), source: "twitch");

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().BeEmpty();
    }

    [Fact]
    public async Task Past_watch_time_is_paid_per_window_at_the_end_of_each_window()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        money.AddStream("old", Past, Past.AddHours(2));
        money.JournalChat("1", Past);
        money.JournalChat("1", Past.AddMinutes(20));

        (await money.RunHistoryAsync()).Should().BeTrue();

        List<CurrencyLedgerEntry> paid = money.EarningsOf(viewer, CurrencyEntryType.EarnWatchTime);
        paid.Select(entry => entry.CreatedAt)
            .Should()
            .Equal(
                Past.AddMinutes(5),
                Past.AddMinutes(10),
                Past.AddMinutes(15),
                Past.AddMinutes(20)
            );
        paid.Should().OnlyContain(entry => entry.Amount == 10);
        money.WalletOf(viewer)!.Balance.Should().Be(40);
        money.Bus.Snapshot().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_run_pays_nothing_again(bool isMarkLost)
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        money.AddStream("old", Past, Past.AddHours(2));
        money.JournalChat("1", Past);
        money.JournalChat("1", Past.AddMinutes(20));
        money.Journal(Cheer("1", bits: 300, Past.AddMinutes(3)));
        (await money.RunHistoryAsync()).Should().BeTrue();
        // A crash between the last payment and the mark looks like this.
        if (isMarkLost)
            await money.Db.Configurations.IgnoreQueryFilters().ExecuteDeleteAsync();

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().HaveCount(5);
        money.WalletOf(viewer)!.Balance.Should().Be(340);
    }

    [Fact]
    public async Task The_done_mark_is_one_row_per_channel_and_one_for_all()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);

        (await money.RunHistoryAsync()).Should().BeTrue();
        (await money.RunHistoryAsync()).Should().BeTrue();

        List<Guid?> marks = await money
            .Db.Configurations.IgnoreQueryFilters()
            .Where(row => row.Key == EarningHistoryBackfillService.MarkerKey)
            .Select(row => row.BroadcasterId)
            .ToListAsync();
        marks.Should().BeEquivalentTo(new Guid?[] { MoneyHistoryFixture.Channel, null });
        money.HistoryLog.Entries.Should().ContainSingle("a finished channel is not run again");
    }

    [Fact]
    public async Task A_run_beside_the_live_worker_pays_each_window_once()
    {
        MoneyHistoryFixture? shared = null;
        bool hasRaced = false;
        // The live worker pays after the history run looked up what is paid, right before its first write.
        using MoneyHistoryFixture money = WithHook(async () =>
        {
            if (hasRaced || shared is null)
                return;
            hasRaced = true;
            await shared.RunWatchWorkerAsync();
        });
        shared = money;
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        DateTime start = MoneyHistoryFixture.Now.AddHours(-1);
        money.AddStream("live", start, end: null);
        money.JournalChat("1", start);
        money.JournalChat("1", start.AddMinutes(20));

        (await money.RunHistoryAsync()).Should().BeTrue();

        hasRaced.Should().BeTrue();
        List<CurrencyLedgerEntry> paid = money.EarningsOf(viewer);
        paid.Should().HaveCount(4, "20 minutes hold 4 windows");
        paid.Should().OnlyContain(entry => entry.Reason == null, "the live worker was first");
        money.WalletOf(viewer)!.Balance.Should().Be(40);
    }

    [Fact]
    public async Task A_run_that_stops_halfway_goes_on_at_the_next_start()
    {
        int transactions = 0;
        using MoneyHistoryFixture money = WithHook(() =>
        {
            transactions++;
            if (transactions == 3)
                throw new InvalidOperationException("The host stopped here.");
            return Task.CompletedTask;
        });
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        for (int day = 0; day < 5; day++)
            money.Journal(Cheer("1", bits: 100, Past.AddDays(day)));

        (await money.RunHistoryAsync()).Should().BeFalse("the channel is not done");
        money.EarningsOf(viewer).Should().HaveCount(2);

        (await money.RunHistoryAsync()).Should().BeTrue();

        money
            .EarningsOf(viewer)
            .Select(entry => entry.CreatedAt)
            .Should()
            .Equal(Enumerable.Range(0, 5).Select(day => Past.AddDays(day)));
        money.WalletOf(viewer)!.Balance.Should().Be(500);
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(-3, 1)]
    [InlineData(11, 2)]
    public async Task An_import_of_an_event_we_recorded_ourselves_counts_once(
        int secondsApart,
        int expected
    )
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        money.Journal(Resub("1", Past.AddSeconds(secondsApart)), "import");
        EventJournal recorded = money.Journal(Resub("1", Past));

        (await money.RunHistoryAsync()).Should().BeTrue();

        List<CurrencyLedgerEntry> paid = money.EarningsOf(viewer);
        paid.Should().HaveCount(expected);
        paid.Should().Contain(entry => entry.EventId == recorded.EventId);
    }

    [Theory]
    [InlineData("import")]
    [InlineData("domain")]
    public async Task One_of_two_recordings_already_paid_means_paid(string paidSource)
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        Dictionary<string, EventJournal> rows = new()
        {
            ["import"] = money.Journal(Resub("1", Past.AddSeconds(2)), "import"),
            ["domain"] = money.Journal(Resub("1", Past)),
        };
        using (IServiceScope scope = money.Services.CreateScope())
            await scope
                .ServiceProvider.GetRequiredService<ICurrencyEarningService>()
                .ApplyEarningAsync(
                    MoneyHistoryFixture.Channel,
                    new(
                        viewer,
                        nameof(EarningSource.Subscription),
                        Units: 1,
                        rows[paidSource].EventId,
                        ViewerRoleLevel: null,
                        Context: null
                    )
                );

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().ContainSingle().Which.Reason.Should().BeNull();
        money.WalletOf(viewer)!.Balance.Should().Be(100);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Switching_currency_or_a_rule_on_later_never_pays_history(
        bool isCurrencyOn,
        bool isRuleOn
    )
    {
        using MoneyHistoryFixture money = new();
        money.AddChannel();
        money.EnableCurrency();
        EarningRule rule = money.AddRule(EarningSource.Cheer, rate: 1);
        CurrencyConfig config = money.Db.CurrencyConfigs.IgnoreQueryFilters().Single();
        config.IsEnabled = isCurrencyOn;
        rule.IsEnabled = isRuleOn;
        await money.Db.SaveChangesAsync();
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 300, Past));
        (await money.RunHistoryAsync()).Should().BeTrue();
        money.EarningsOf(viewer).Should().BeEmpty();

        config.IsEnabled = true;
        rule.IsEnabled = true;
        await money.Db.SaveChangesAsync();
        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().BeEmpty();
    }

    [Fact]
    public async Task The_window_cap_of_the_rule_holds_at_the_time_of_the_event()
    {
        using MoneyHistoryFixture money = new();
        money.AddChannel();
        money.EnableCurrency();
        money.AddRule(EarningSource.Cheer, rate: 1, windowSeconds: 3600, perWindowCap: 150);
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 100, Past));
        money.Journal(Cheer("1", bits: 100, Past.AddMinutes(10)));
        money.Journal(Cheer("1", bits: 100, Past.AddHours(3)));

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Select(entry => entry.Amount).Should().Equal(100, 50, 100);
    }

    [Fact]
    public async Task The_stream_cap_of_the_rule_holds_per_past_stream()
    {
        using MoneyHistoryFixture money = new();
        money.AddChannel();
        money.EnableCurrency();
        money.AddRule(EarningSource.Cheer, rate: 1, perStreamCap: 150);
        money.AddStream("first", Past, Past.AddHours(4));
        money.AddStream("second", Past.AddDays(1), Past.AddDays(1).AddHours(4));
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 100, Past.AddHours(1)));
        money.Journal(Cheer("1", bits: 100, Past.AddHours(3)));
        money.Journal(Cheer("1", bits: 100, Past.AddDays(1).AddHours(1)));

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Select(entry => entry.Amount).Should().Equal(100, 50, 100);
    }

    [Fact]
    public async Task The_role_of_the_rule_holds()
    {
        using MoneyHistoryFixture money = new();
        money.AddChannel();
        money.EnableCurrency();
        money.AddRule(EarningSource.Cheer, rate: 1, minRoleLevel: 10);
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 100, Past));

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().BeEmpty();
    }

    [Fact]
    public async Task Sessions_the_journal_cannot_rebuild_are_kept_true_and_counted()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        money.AddStream("one", Past, Past.AddHours(1));
        money.AddStream("two", Past.AddDays(1), Past.AddDays(1).AddHours(1));
        Guid kept = AddSession(money, "11", "one", Past, TimeSpan.FromMinutes(30));
        Guid clipped = AddSession(money, "12", "one", Past, TimeSpan.FromHours(719));
        Guid matched = AddSession(
            money,
            "13",
            streamId: null,
            Past.AddDays(1).AddMinutes(-10),
            TimeSpan.FromMinutes(30)
        );
        Guid outside = AddSession(
            money,
            "14",
            streamId: null,
            Past.AddDays(5),
            TimeSpan.FromHours(3)
        );
        Guid rebuilt = AddSession(money, "15", "one", Past, TimeSpan.FromHours(100));
        money.JournalChat("15", Past);
        money.JournalChat("15", Past.AddMinutes(10));

        (await money.RunHistoryAsync()).Should().BeTrue();

        WatchedMinutes(kept).Should().Be(30);
        WatchedMinutes(clipped).Should().Be(60, "the stream ran one hour");
        WatchedMinutes(matched).Should().Be(20, "that is its part inside the second stream");
        WatchedMinutes(outside).Should().Be(0);
        WatchedMinutes(rebuilt).Should().Be(10, "the journal holds ten minutes");
        money.EarningsOf(kept).Should().HaveCount(6);
        money.EarningsOf(clipped).Should().HaveCount(12);
        money.EarningsOf(matched).Should().HaveCount(4);
        money.EarningsOf(outside).Should().BeEmpty();
        money.EarningsOf(rebuilt).Should().HaveCount(2);
        money
            .HistoryLog.Entries.Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain(
                "1 rebuilt, 1 kept, 1 clipped, 1 matched by time, 1 without a stream",
                "each kind is counted"
            );

        long WatchedMinutes(Guid viewer) =>
            money
                .Db.ViewerProfiles.IgnoreQueryFilters()
                .AsNoTracking()
                .Single(profile => profile.ViewerUserId == viewer)
                .TotalWatchSeconds / 60;
    }

    [Fact]
    public async Task The_summary_line_holds_the_numbers_and_no_name()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        money.AddViewer("1", "FamousViewer");
        Guid other = money.AddViewer("2", "OtherViewer");
        using (IServiceScope scope = money.Services.CreateScope())
            await scope
                .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
                .PostLedgerEntryAsync(
                    MoneyHistoryFixture.Channel,
                    new(
                        other,
                        500,
                        nameof(CurrencyEntryType.AdminAdjust),
                        SourceType: null,
                        SourceId: null,
                        EventId: null,
                        Reason: null,
                        ActorUserId: null,
                        IdempotencyKey: null
                    )
                );
        money.Journal(Cheer("1", bits: 300, Past));
        money.Journal(Cheer("1", bits: 20, Past.AddDays(1)));
        money.Journal(Resub("2", Past));

        (await money.RunHistoryAsync()).Should().BeTrue();

        string line = money.HistoryLog.Entries.Should().ContainSingle().Subject.Message;
        line.Should().Contain(MoneyHistoryFixture.Channel.ToString());
        line.Should().Contain("EarnSubscription 1 entries 100 points");
        line.Should().Contain("EarnCheer 2 entries 320 points");
        line.Should().Contain("to 2 viewers; all balances 500 -> 920;");
        line.Should().NotContainEquivalentOf("viewer1").And.NotContainEquivalentOf("FamousViewer");
        line.Should().NotContainEquivalentOf("OtherViewer");
        money.WalletOf(other)!.Balance.Should().Be(600, "the points they had stay");
    }

    [Fact]
    public async Task A_rebuild_of_the_balances_keeps_the_points_from_history()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 300, Past));
        (await money.RunHistoryAsync()).Should().BeTrue();

        using (IServiceScope scope = money.Services.CreateScope())
            (
                await new CurrencyBalanceProjection(
                    scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()
                ).ResetAsync(MoneyHistoryFixture.Channel)
            )
                .IsSuccess.Should()
                .BeTrue();

        money.WalletOf(viewer)!.Balance.Should().Be(300);
    }

    [Fact]
    public async Task An_old_event_does_not_give_a_viewer_their_old_name_back()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        Guid viewer = money.AddViewer("1", "NewName");
        money.Db.UserIdentities.Add(
            new()
            {
                UserId = viewer,
                ProviderUserId = "1",
                ProviderUsername = "newname",
                ProviderDisplayName = "NewName",
                IsPrimary = true,
                LinkedAt = Past,
            }
        );
        await money.Db.SaveChangesAsync();
        money.AddStream("old", Past, Past.AddHours(2));
        money.JournalChat("1", Past);
        money.JournalChat("1", Past.AddMinutes(20));
        money.Journal(Cheer("1", bits: 100, Past));

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.WalletOf(viewer)!.Balance.Should().Be(140);
        User user = money.Db.Users.IgnoreQueryFilters().AsNoTracking().Single();
        user.DisplayName.Should().Be("NewName");
        user.Username.Should().Be("newname");
    }

    [Fact]
    public async Task Every_channel_is_paid_by_its_own_rules()
    {
        using MoneyHistoryFixture money = new();
        Prepare(money);
        money.AddChannel(Guid.Parse("0192a000-0000-7000-8000-0000000000f2"));
        Guid viewer = money.AddViewer("1");
        money.Journal(Cheer("1", bits: 100, Past));

        (await money.RunHistoryAsync()).Should().BeTrue();

        money.EarningsOf(viewer).Should().ContainSingle();
        money.HistoryLog.Entries.Should().HaveCount(2, "one line per channel");
    }

    /// <summary>A stored session with a profile that counts its false length.</summary>
    private static Guid AddSession(
        MoneyHistoryFixture money,
        string platformUserId,
        string? streamId,
        DateTime start,
        TimeSpan length
    )
    {
        Guid viewer = money.AddViewer(platformUserId);
        ViewerProfile profile = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            ViewerUserId = viewer,
            ViewerTwitchUserId = platformUserId,
            TotalWatchSeconds = (long)length.TotalSeconds,
        };
        money.Db.ViewerProfiles.Add(profile);
        money.Db.WatchSessions.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                ViewerProfileId = profile.Id,
                ViewerUserId = viewer,
                StreamId = streamId,
                StartedAt = start,
                EndedAt = start + length,
                DurationSeconds = (long)length.TotalSeconds,
                PresenceConfirmed = true,
                MessageCountInSession = 2,
                CreatedAt = start,
            }
        );
        money.Db.SaveChanges();
        return viewer;
    }
}
