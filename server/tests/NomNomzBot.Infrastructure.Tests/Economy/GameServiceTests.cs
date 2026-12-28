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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Games;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using FakeTimeProvider = Microsoft.Extensions.Time.Testing.FakeTimeProvider;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// Proves the game settlement (economy.md §3.5) against the real SQLite ledger: a win debits the bet then
/// credits bet×multiplier; a loss keeps the bet; bets outside the range and disabled games are rejected; and an
/// 18+ game with no consent returns AGE_CONSENT_REQUIRED — while the gate is bypassed entirely when off.
/// </summary>
public sealed class GameServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");
    private static readonly Guid Player = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    // The roll happens between the bet and the payout, so it is where a test changes the world in between.
    private sealed class FixedRandomizer(double value, Action onRoll) : IGameRandomizer
    {
        public double NextUnitInterval()
        {
            onRoll();
            return value;
        }
    }

    private static void FreezePlayerWallet(EventStoreTestDbContext db)
    {
        CurrencyAccount wallet = db.CurrencyAccounts.Single(a => a.ViewerUserId == Player);
        wallet.IsFrozen = true;
        db.SaveChanges();
    }

    private static (GameService Sut, EventStoreTestDbContext Db, RecordingEventBus Bus) New(
        SqliteTestDatabase database,
        double roll,
        bool ageGranted = true,
        Action<EventStoreTestDbContext>? duringRoll = null
    )
    {
        EventStoreTestDbContext db = database.NewContext();
        db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = 100,
            }
        );
        db.SaveChanges();
        RecordingEventBus bus = new();
        CurrencyAccountService accounts = new(
            db,
            new TenantSequenceAllocator(db),
            new EventStoreTestUnitOfWork(db),
            bus,
            Clock
        );
        IAgeConsentService age = Substitute.For<IAgeConsentService>();
        age.HasGrantedAsync(Channel, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(ageGranted));
        GameService sut = new(
            db,
            accounts,
            age,
            new FixedRandomizer(roll, () => duringRoll?.Invoke(db)),
            bus,
            Clock,
            ShippedLiveGames.Catalog()
        );
        return (sut, db, bus);
    }

    private static Guid SeedGameOf(
        EventStoreTestDbContext db,
        string gameType,
        decimal? winChance,
        decimal? payout
    )
    {
        GameConfig game = new()
        {
            BroadcasterId = Channel,
            GameType = gameType,
            Category = GameCategory.Minigame,
            IsEnabled = true,
            WinChancePercent = winChance,
            PayoutMultiplier = payout,
            Permission = "Everyone",
        };
        db.GameConfigs.Add(game);
        db.SaveChanges();
        return game.Id;
    }

    [Fact]
    public async Task A_win_the_ledger_refuses_returns_the_bet_and_the_play_says_so()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(
            database,
            roll: 0.1,
            duringRoll: FreezePlayerWallet
        );
        Guid game = SeedGameOf(db, "coinflip", winChance: 50, payout: 2);

        Result<GamePlayResultDto> play = await sut.PlayAsync(Channel, new(game, Player, 20, 0));

        play.Value.Outcome.Should().Be(nameof(GameOutcome.Push));
        play.Value.BalanceAfter.Should().Be(100);
        db.ChangeTracker.Clear();
        db.CurrencyAccounts.Single(a => a.ViewerUserId == Player).Balance.Should().Be(100);
        GamePlay row = db.GamePlays.Single();
        row.Outcome.Should().Be(GameOutcome.Push);
        row.PayoutAmount.Should().Be(0);
        row.NetResult.Should().Be(0);
    }

    private static void ShouldHaveTakenNothing(EventStoreTestDbContext db)
    {
        db.ChangeTracker.Clear();
        db.CurrencyLedgerEntries.Count(entry => entry.EntryType == CurrencyEntryType.SpendGame)
            .Should()
            .Be(0, "a refused bet is never debited");
        db.GamePlays.Count().Should().Be(0);
    }

    [Theory]
    [InlineData("duel", null, null)]
    [InlineData("duel", 50, null)]
    [InlineData("coinflip", 0, 2)]
    [InlineData("coinflip", 50, 0)]
    [InlineData("raffle", null, null)]
    [InlineData("raffle", 50, 2)]
    [InlineData("drop_game", null, 2)]
    public async Task A_game_that_cannot_pay_a_win_refuses_the_bet_and_takes_nothing(
        string gameType,
        int? winChance,
        int? payout
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        Guid game = SeedGameOf(db, gameType, winChance, payout);

        Result<GamePlayResultDto> play = await sut.PlayAsync(Channel, new(game, Player, 20, 0));

        play.ErrorCode.Should().Be("GAME_CANNOT_PAY");
        ShouldHaveTakenNothing(db);
    }

    [Fact]
    public async Task The_play_game_step_refuses_the_raffle_with_a_reason_and_takes_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        SeedGameOf(db, "raffle", null, null);
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(Player, Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(0));

        // The trigger already carries our own user id, so no lookup happens.
        IUserService users = Substitute.For<IUserService>();

        ActionResult result = await new PlayGameAction(sut, roles, users, db).ExecuteAsync(
            new()
            {
                BroadcasterId = Channel,
                TriggeredByUserId = Player.ToString(),
                TriggeredByDisplayName = "Viewer",
                MessageId = "m1",
                RawMessage = "",
            },
            new()
            {
                Type = "play_game",
                Parameters = new()
                {
                    ["game_type"] = JsonSerializer.SerializeToElement("raffle"),
                    ["bet"] = JsonSerializer.SerializeToElement(20),
                },
            }
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("live game");
        ShouldHaveTakenNothing(db);
    }

    [Theory]
    [InlineData(100, 20, "MAX_BALANCE_EXCEEDED")] // 100 - 20 + 40 = 120
    [InlineData(119, 20, "MAX_BALANCE_EXCEEDED")]
    [InlineData(120, 20, null)]
    [InlineData(100, 500, "INSUFFICIENT_FUNDS")]
    public async Task A_win_that_passes_the_maximum_balance_is_refused_before_the_bet_is_taken(
        long maxBalance,
        long bet,
        string? refusal
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        db.CurrencyConfigs.Single(c => c.BroadcasterId == Channel).MaxBalance = maxBalance;
        Guid game = SeedGame(db, winChance: 50, payout: 2);

        Result<GamePlayResultDto> play = await sut.PlayAsync(Channel, new(game, Player, bet, 0));

        play.ErrorCode.Should().Be(refusal);
        if (refusal is null)
            play.Value.BalanceAfter.Should().Be(120);
        else
            ShouldHaveTakenNothing(db);
    }

    [Fact]
    public async Task A_saved_game_with_an_empty_payout_pays_the_catalog_payout()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        Guid game = SeedGameOf(db, "slots", 30, null);

        Result<GamePlayResultDto> play = await sut.PlayAsync(Channel, new(game, Player, 20, 0));

        play.IsSuccess.Should().BeTrue(play.ErrorMessage);
        play.Value.PayoutAmount.Should().Be(50, "slots pays 2.5 times the bet");
        play.Value.BalanceAfter.Should().Be(130);
    }

    [Fact]
    public async Task Saving_an_empty_payout_stores_the_catalog_payout_and_a_win_pays_it()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue();

        Result<GameConfigDto> saved = await sut.UpsertGameAsync(
            Channel,
            CustomCoinflip() with
            {
                PayoutMultiplier = null,
                Requires18Plus = false,
                Permission = "Everyone",
            }
        );
        Result<GamePlayResultDto> play = await sut.PlayAsync(
            Channel,
            new(saved.Value.Id, Player, 10, 0)
        );

        saved.Value.PayoutMultiplier.Should().Be(1.9m);
        play.Value.PayoutAmount.Should().Be(19);
        play.Value.BalanceAfter.Should().Be(109);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(50, null, false)]
    [InlineData(50, 2, true)]
    public async Task A_saved_duel_is_listed_only_when_the_streamer_gave_it_odds_and_a_payout(
        int? winChance,
        int? payout,
        bool listed
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        SeedGameOf(db, "duel", winChance, payout);

        IReadOnlyList<GameConfigDto> games = (await sut.ListGamesAsync(Channel)).Value;

        games.Any(game => game.GameType == "duel").Should().Be(listed);
    }

    private static Guid SeedGame(
        EventStoreTestDbContext db,
        bool enabled = true,
        bool requires18 = false,
        decimal winChance = 50,
        decimal payout = 2,
        long? min = null,
        long? max = null,
        int? maxPlays = null,
        GameCategory category = GameCategory.Gambling,
        int cooldown = 0
    )
    {
        GameConfig game = new()
        {
            BroadcasterId = Channel,
            GameType = category == GameCategory.Gambling ? "coinflip" : "duel",
            Category = category,
            IsEnabled = enabled,
            Requires18Plus = requires18,
            WinChancePercent = winChance,
            PayoutMultiplier = payout,
            MinBet = min,
            MaxBet = max,
            MaxPlaysPerStream = maxPlays,
            CooldownSeconds = cooldown,
            Permission = "Everyone",
        };
        db.GameConfigs.Add(game);
        db.SaveChanges();
        return game.Id;
    }

    private static void SeedStream(EventStoreTestDbContext db) =>
        db.Streams.Add(
            new()
            {
                Id = "s1",
                ChannelId = Channel,
                StartedAt = new DateTimeOffset(2026, 6, 21, 11, 0, 0, TimeSpan.Zero),
            }
        );

    [Fact]
    public async Task A_win_debits_the_bet_then_credits_the_payout()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, RecordingEventBus bus) = New(
            database,
            roll: 0.1
        );
        Guid game = SeedGame(db, winChance: 50, payout: 2);

        Result<GamePlayResultDto> result = await sut.PlayAsync(Channel, new(game, Player, 20, 0));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Outcome.Should().Be("Win");
        result.Value.PayoutAmount.Should().Be(40); // 20 * 2
        result.Value.NetResult.Should().Be(20);
        result.Value.BalanceAfter.Should().Be(120); // 100 - 20 + 40
        db.GamePlays.Should().ContainSingle();
        bus.Published.OfType<GamePlayedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_loss_keeps_the_bet_and_pays_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.9);
        Guid game = SeedGame(db, winChance: 50, payout: 2);

        Result<GamePlayResultDto> result = await sut.PlayAsync(Channel, new(game, Player, 20, 0));

        result.Value.Outcome.Should().Be("Lose");
        result.Value.PayoutAmount.Should().Be(0);
        result.Value.NetResult.Should().Be(-20);
        result.Value.BalanceAfter.Should().Be(80); // 100 - 20
    }

    [Fact]
    public async Task A_bet_outside_the_range_is_rejected()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        Guid game = SeedGame(db, min: 10, max: 50);

        (await sut.PlayAsync(Channel, new(game, Player, 5, 0)))
            .ErrorCode.Should()
            .Be("BET_OUT_OF_RANGE");
        (await sut.PlayAsync(Channel, new(game, Player, 100, 0)))
            .ErrorCode.Should()
            .Be("BET_OUT_OF_RANGE");
    }

    [Fact]
    public async Task A_disabled_game_cannot_be_played()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        Guid game = SeedGame(db, enabled: false);

        (await sut.PlayAsync(Channel, new(game, Player, 20, 0)))
            .ErrorCode.Should()
            .Be("GAMBLING_DISABLED");
    }

    [Fact]
    public async Task An_18plus_game_without_consent_is_blocked()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(
            database,
            roll: 0.1,
            ageGranted: false
        );
        Guid game = SeedGame(db, requires18: true);

        (await sut.PlayAsync(Channel, new(game, Player, 20, 0)))
            .ErrorCode.Should()
            .Be("AGE_CONSENT_REQUIRED");
    }

    [Fact]
    public async Task Upsert_creates_a_gambling_game_disabled()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);

        Result<GameConfigDto> result = await sut.UpsertGameAsync(
            Channel,
            new(
                "dice",
                "gambling",
                IsEnabled: true, // requested on, but a new gambling game is forced off
                Requires18Plus: false,
                MinBet: 1,
                MaxBet: 100,
                HouseEdgePercent: 5,
                WinChancePercent: 45,
                PayoutMultiplier: 2,
                CooldownSeconds: 0,
                MaxPlaysPerStream: null,
                Permission: "Everyone",
                Config: null
            )
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.IsEnabled.Should().BeFalse(); // TOS-sensitive opt-in
    }

    [Fact]
    public async Task Play_enforces_the_per_stream_play_limit()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        SeedStream(db);
        // A minigame so the per-user gambling-cooldown floor doesn't shadow the second play — this test
        // isolates the per-stream cap.
        Guid game = SeedGame(
            db,
            winChance: 50,
            payout: 2,
            maxPlays: 1,
            category: GameCategory.Minigame
        );

        (await sut.PlayAsync(Channel, new(game, Player, 10, 0))).IsSuccess.Should().BeTrue();
        (await sut.PlayAsync(Channel, new(game, Player, 10, 0)))
            .ErrorCode.Should()
            .Be("PER_STREAM_LIMIT");
    }

    [Fact]
    public async Task A_gambling_game_enforces_a_per_user_cooldown_floor_even_when_configured_to_zero()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        // Gambling, cooldown explicitly 0 — the floor must still bite so !coinflip can't be machine-gunned.
        Guid game = SeedGame(db, category: GameCategory.Gambling, cooldown: 0);

        (await sut.PlayAsync(Channel, new(game, Player, 10, 0))).IsSuccess.Should().BeTrue();
        (await sut.PlayAsync(Channel, new(game, Player, 10, 0)))
            .ErrorCode.Should()
            .Be("ON_COOLDOWN");
    }

    [Fact]
    public async Task A_minigame_with_zero_cooldown_is_not_floored()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        // A minigame has no economy-loop abuse to guard, so a 0 cooldown means back-to-back plays are allowed.
        Guid game = SeedGame(db, category: GameCategory.Minigame, cooldown: 0);

        (await sut.PlayAsync(Channel, new(game, Player, 10, 0))).IsSuccess.Should().BeTrue();
        (await sut.PlayAsync(Channel, new(game, Player, 10, 0))).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Upsert_reports_the_gambling_cooldown_floor_when_a_lower_value_is_requested()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);

        Result<GameConfigDto> result = await sut.UpsertGameAsync(
            Channel,
            new(
                "dice",
                "gambling",
                IsEnabled: false,
                Requires18Plus: false,
                MinBet: 1,
                MaxBet: 100,
                HouseEdgePercent: 5,
                WinChancePercent: 45,
                PayoutMultiplier: 2,
                CooldownSeconds: 0, // requested 0 …
                MaxPlaysPerStream: null,
                Permission: "Everyone",
                Config: null
            )
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // … but the dashboard is told the value actually enforced (the 5-minute floor), never a misleading 0.
        result.Value.CooldownSeconds.Should().Be(300);
    }

    [Theory]
    [InlineData("gambling", 300)]
    [InlineData("minigame", 0)]
    public async Task Upsert_reports_the_cooldown_floor_of_the_category(string category, int floor)
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);

        Result<GameConfigDto> result = await sut.UpsertGameAsync(
            Channel,
            new(
                "dice",
                category,
                IsEnabled: false,
                Requires18Plus: false,
                MinBet: 1,
                MaxBet: 100,
                HouseEdgePercent: 5,
                WinChancePercent: 45,
                PayoutMultiplier: 2,
                CooldownSeconds: 0,
                MaxPlaysPerStream: null,
                Permission: "Everyone",
                Config: null
            )
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.CooldownFloorSeconds.Should().Be(floor);
    }

    // ─── ResetGameAsync — a channel's game back on the platform defaults ─────────────────────────────

    private static UpsertGameConfigRequest CustomCoinflip() =>
        new(
            "coinflip",
            "gambling",
            IsEnabled: true,
            Requires18Plus: true,
            MinBet: 10,
            MaxBet: 50,
            HouseEdgePercent: 1,
            WinChancePercent: 70,
            PayoutMultiplier: 3,
            CooldownSeconds: 900,
            MaxPlaysPerStream: 2,
            Permission: "Subscriber",
            Config: new Dictionary<string, object?> { ["flavour"] = "gold" }
        );

    [Fact]
    public async Task Reset_puts_every_setting_back_on_the_default_and_keeps_the_game_on()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue(); // the first list seeds the catalog
        (await sut.UpsertGameAsync(Channel, CustomCoinflip())).IsSuccess.Should().BeTrue();

        Result<GameConfigDto> result = await sut.ResetGameAsync(Channel, "coinflip");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        GameConfigDto dto = result.Value;
        dto.IsEnabled.Should().BeTrue("a reset changes the settings, never whether the game is on");
        dto.Requires18Plus.Should().BeFalse();
        dto.MinBet.Should().BeNull();
        dto.MaxBet.Should().BeNull();
        dto.WinChancePercent.Should().Be(50m);
        dto.HouseEdgePercent.Should().Be(5m);
        dto.PayoutMultiplier.Should().Be(1.9m);
        dto.CooldownSeconds.Should().Be(300);
        dto.MaxPlaysPerStream.Should().BeNull();
        dto.Permission.Should().Be("Everyone");
        dto.Config.Should().BeNull();

        db.ChangeTracker.Clear();
        GameConfig row = db.GameConfigs.Single(g =>
            g.BroadcasterId == Channel && g.GameType == "coinflip"
        );
        row.WinChancePercent.Should().Be(50m);
        row.Permission.Should().Be("Everyone");
        row.ConfigJson.Should().BeNull();
        db.GameConfigs.Count(g => g.BroadcasterId == Channel && g.GameType == "coinflip")
            .Should()
            .Be(1, "a reset edits the channel's row, it never adds a second one");
    }

    [Fact]
    public async Task Enabling_a_game_with_no_win_chance_stores_the_catalog_default_and_a_low_roll_wins()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue(); // the first list seeds the catalog
        UpsertGameConfigRequest request = CustomCoinflip() with
        {
            WinChancePercent = null,
            Requires18Plus = false,
            Permission = "Everyone",
        };

        Result<GameConfigDto> result = await sut.UpsertGameAsync(Channel, request);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.WinChancePercent.Should().Be(50m);
        db.ChangeTracker.Clear();
        GameConfig row = db.GameConfigs.Single(g =>
            g.BroadcasterId == Channel && g.GameType == "coinflip"
        );
        row.WinChancePercent.Should().Be(50m, "an empty win chance falls back to the catalog");
        Result<GamePlayResultDto> play = await sut.PlayAsync(Channel, new(row.Id, Player, 10, 0));
        play.IsSuccess.Should().BeTrue(play.ErrorMessage);
        play.Value.Outcome.Should().Be("Win", "a roll of 0.1 is inside a 50% chance");
    }

    [Fact]
    public async Task After_a_reset_a_viewer_below_the_old_permission_can_play_again()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue();
        GameConfigDto custom = (
            await sut.UpsertGameAsync(Channel, CustomCoinflip() with { Requires18Plus = false })
        ).Value;

        // Role level 0 (Everyone) is below the channel's Subscriber floor.
        (await sut.PlayAsync(Channel, new(custom.Id, Player, 10, 0)))
            .IsFailure.Should()
            .BeTrue();

        (await sut.ResetGameAsync(Channel, "coinflip")).IsSuccess.Should().BeTrue();

        (await sut.PlayAsync(Channel, new(custom.Id, Player, 10, 0)))
            .IsSuccess.Should()
            .BeTrue("the default permission is Everyone");
    }

    [Theory]
    [InlineData("Moderator", "Artist")]
    [InlineData("LeadModerator", "Moderator")]
    [InlineData("Editor", "LeadModerator")]
    [InlineData("Broadcaster", "Editor")]
    public async Task A_game_for_a_role_refuses_the_role_below_it_and_lets_its_own_role_play(
        string role,
        string roleBelow
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        UpsertGameConfigRequest request = CustomCoinflip() with
        {
            Requires18Plus = false,
            Permission = role,
        };
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue();
        GameConfigDto game = (await sut.UpsertGameAsync(Channel, request)).Value;
        int ownLevel = PermissionLevelNames.ToLevelValue(role)!.Value;
        int levelBelow = PermissionLevelNames.ToLevelValue(roleBelow)!.Value;

        Result<GamePlayResultDto> below = await sut.PlayAsync(
            Channel,
            new(game.Id, Player, 10, levelBelow)
        );
        int playsAfterRefusal = db.GamePlays.Count();
        Result<GamePlayResultDto> own = await sut.PlayAsync(
            Channel,
            new(game.Id, Player, 10, ownLevel)
        );

        below.ErrorCode.Should().Be("FORBIDDEN");
        playsAfterRefusal.Should().Be(0);
        own.IsSuccess.Should().BeTrue(own.ErrorMessage);
    }

    [Fact]
    public async Task A_game_with_a_stored_role_the_bot_does_not_know_refuses_everyone()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        Guid gameId = SeedGame(db);
        db.GameConfigs.Single(g => g.Id == gameId).Permission = "Wizard";
        db.SaveChanges();
        int broadcaster = PermissionLevelNames.ToLevelValue("Broadcaster")!.Value;

        Result<GamePlayResultDto> play = await sut.PlayAsync(
            Channel,
            new(gameId, Player, 10, broadcaster)
        );

        play.ErrorCode.Should().Be("FORBIDDEN");
        db.GamePlays.Count().Should().Be(0);
    }

    [Fact]
    public async Task Saving_a_game_with_an_unknown_role_is_refused_and_keeps_the_saved_role()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue();
        (await sut.UpsertGameAsync(Channel, CustomCoinflip())).IsSuccess.Should().BeTrue();

        Result<GameConfigDto> result = await sut.UpsertGameAsync(
            Channel,
            CustomCoinflip() with
            {
                Permission = "Wizard",
            }
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("Wizard");
        db.ChangeTracker.Clear();
        db.GameConfigs.Single(g => g.BroadcasterId == Channel && g.GameType == "coinflip")
            .Permission.Should()
            .Be("Subscriber");
    }

    [Fact]
    public async Task Listing_again_never_overwrites_a_channel_edit()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, _, _) = New(database, roll: 0.1);
        (await sut.ListGamesAsync(Channel)).IsSuccess.Should().BeTrue();
        (await sut.UpsertGameAsync(Channel, CustomCoinflip())).IsSuccess.Should().BeTrue();

        IReadOnlyList<GameConfigDto> listed = (await sut.ListGamesAsync(Channel)).Value;

        GameConfigDto coinflip = listed.Single(g => g.GameType == "coinflip");
        coinflip.WinChancePercent.Should().Be(70m);
        coinflip.Permission.Should().Be("Subscriber");
        listed.Count(g => g.GameType == "coinflip").Should().Be(1);
    }

    [Theory]
    [InlineData("coinflip")] // a catalog game the channel has no row for yet
    [InlineData("my_custom_game")] // not a catalog game at all
    public async Task Reset_without_a_row_or_a_default_is_not_found(string gameType)
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (GameService sut, EventStoreTestDbContext db, _) = New(database, roll: 0.1);

        Result<GameConfigDto> result = await sut.ResetGameAsync(Channel, gameType);

        result.ErrorCode.Should().Be("NOT_FOUND");
        db.GameConfigs.Any().Should().BeFalse();
    }
}
