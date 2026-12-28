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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Dtos;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Games.Catalog;
using NomNomzBot.Infrastructure.Games.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using FakeTimeProvider = Microsoft.Extensions.Time.Testing.FakeTimeProvider;

namespace NomNomzBot.Infrastructure.Tests.Games;

/// <summary>
/// Proves the generic live-game engine (live-games.md §3/§4) against the real SQLite ledger with a FAKE
/// drop-in game: the full lobby→settled lifecycle (stakes taken on join, winners credited, session-linked
/// <c>GamePlay</c> rows, both domain events, overlay frames per phase); the D7 single-session guard; the
/// min-players cancel with a full refund; the drop-in/duplicate-key catalog contract; and the startup sweep
/// that cancels + refunds orphaned rows exactly once.
/// </summary>
public sealed class LiveGameEngineTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid PlayerA = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    private static readonly Guid PlayerB = Guid.Parse("0192a000-0000-7000-8000-0000000000d3");
    private static readonly Guid PlayerC = Guid.Parse("0192a000-0000-7000-8000-0000000000d4");
    private static readonly Guid WidgetId = Guid.Parse("0192a000-0000-7000-8000-0000000000d9");

    private sealed class FixedRandomizer : IGameRandomizer
    {
        public double NextUnitInterval() => 0.5;
    }

    /// <summary>A drop-in game: records joins in its Data bag; on resolve every participant wins 2× stake.</summary>
    private sealed class FakeGame : ILiveGame
    {
        public string GameKey { get; init; } = "fake_game";
        public LiveGameManifest Manifest { get; init; } =
            new(
                "Fake Game",
                ["!join"],
                "fake_widget",
                MinPlayers: 1,
                MaxPlayers: 0,
                LobbyWindow: TimeSpan.FromSeconds(30),
                TickInterval: null,
                RequiresEntryFee: true
            );

        public Task<LiveGameTransition> OnStartAsync(LiveGameState state, CancellationToken ct)
        {
            state.Data["opened"] = true;
            return Task.FromResult(LiveGameTransition.Push(new { phase = "open" }));
        }

        public Task<LiveGameTransition> OnInputAsync(
            LiveGameState state,
            LiveGameInput input,
            CancellationToken ct
        )
        {
            state.Data[$"joined:{input.Player.DisplayName}"] = input.Keyword;
            return Task.FromResult(LiveGameTransition.Continue());
        }

        public Task<LiveGameTransition> OnTickAsync(LiveGameState state, CancellationToken ct) =>
            Task.FromResult(LiveGameTransition.Continue());

        public Task<LiveGameResolution> OnResolveAsync(LiveGameState state, CancellationToken ct)
        {
            List<LiveGameAward> awards =
            [
                .. state.Participants.Select(p => new LiveGameAward(
                    p.UserId,
                    p.AccountId,
                    p.Stake,
                    GameOutcome.Win,
                    p.Stake * 2
                )),
            ];
            return Task.FromResult(new LiveGameResolution(awards, new { done = true }));
        }
    }

    /// <summary>A game whose tick always throws — used to prove the runner's force-cancel-after-N-failures path.</summary>
    private sealed class ThrowingTickGame : ILiveGame
    {
        public string GameKey => "throwing_game";
        public LiveGameManifest Manifest { get; init; } =
            new(
                "Throwing Game",
                ["!join"],
                "fake_widget",
                MinPlayers: 1,
                MaxPlayers: 0,
                LobbyWindow: TimeSpan.FromSeconds(30),
                TickInterval: TimeSpan.FromSeconds(1),
                RequiresEntryFee: true
            );

        public Task<LiveGameTransition> OnStartAsync(LiveGameState state, CancellationToken ct) =>
            Task.FromResult(LiveGameTransition.Push(new { phase = "open" }));

        public Task<LiveGameTransition> OnInputAsync(
            LiveGameState state,
            LiveGameInput input,
            CancellationToken ct
        ) => Task.FromResult(LiveGameTransition.Continue());

        public Task<LiveGameTransition> OnTickAsync(LiveGameState state, CancellationToken ct) =>
            throw new InvalidOperationException("tick boom");

        public Task<LiveGameResolution> OnResolveAsync(LiveGameState state, CancellationToken ct) =>
            Task.FromResult(new LiveGameResolution([], new { done = true }));
    }

    /// <summary>Records every chat send — proves the "insufficient funds" feedback to a rejected joiner.</summary>
    private sealed class RecordingChatProvider : IChatProvider
    {
        public List<string> SentMessages { get; } = [];

        public Task<bool> SendMessageAsync(
            Guid broadcasterId,
            string message,
            CancellationToken cancellationToken = default
        )
        {
            SentMessages.Add(message);
            return Task.FromResult(true);
        }

        public Task<bool> SendMessageAsBroadcasterAsync(
            Guid broadcasterId,
            string message,
            CancellationToken cancellationToken = default
        )
        {
            SentMessages.Add(message);
            return Task.FromResult(true);
        }

        public Task<bool> SendReplyAsync(
            Guid broadcasterId,
            string replyToMessageId,
            string message,
            CancellationToken cancellationToken = default
        )
        {
            SentMessages.Add(message);
            return Task.FromResult(true);
        }

        public Task<bool> TimeoutUserAsync(
            Guid broadcasterId,
            string userId,
            int durationSeconds,
            string? reason = null,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(true);

        public Task<bool> BanUserAsync(
            Guid broadcasterId,
            string userId,
            string? reason = null,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(true);

        public Task<ChatUnbanOutcome> UnbanUserAsync(
            Guid broadcasterId,
            string userId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(ChatUnbanOutcome.Success);

        public Task<bool> DeleteMessageAsync(
            Guid broadcasterId,
            string messageId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(true);
    }

    /// <summary>Forwards every call to a real <see cref="IGameService"/> except settlement, which always fails —
    /// proves the engine refunds instead of losing stakes when settlement cannot complete.</summary>
    private sealed class SettleFailingGameService(IGameService inner) : IGameService
    {
        public Task<Result<IReadOnlyList<GameConfigDto>>> ListGamesAsync(
            Guid broadcasterId,
            CancellationToken ct = default
        ) => inner.ListGamesAsync(broadcasterId, ct);

        public Task<Result<GameConfigDto>> UpsertGameAsync(
            Guid broadcasterId,
            UpsertGameConfigRequest request,
            CancellationToken ct = default
        ) => inner.UpsertGameAsync(broadcasterId, request, ct);

        public Task<Result<GameConfigDto>> ResetGameAsync(
            Guid broadcasterId,
            string gameType,
            CancellationToken ct = default
        ) => inner.ResetGameAsync(broadcasterId, gameType, ct);

        public Task<Result<GamePlayResultDto>> PlayAsync(
            Guid broadcasterId,
            PlayGameRequest request,
            CancellationToken ct = default
        ) => inner.PlayAsync(broadcasterId, request, ct);

        public Task<Result<PagedList<GamePlayDto>>> GetGameHistoryAsync(
            Guid broadcasterId,
            GameHistoryFilter filter,
            PaginationParams pagination,
            CancellationToken ct = default
        ) => inner.GetGameHistoryAsync(broadcasterId, filter, pagination, ct);

        public Task<Result> CheckLiveGameJoinAsync(
            Guid broadcasterId,
            LiveGameJoinCheck check,
            CancellationToken ct = default
        ) => inner.CheckLiveGameJoinAsync(broadcasterId, check, ct);

        public Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(
            Guid broadcasterId,
            LiveGameStakeCommand command,
            CancellationToken ct = default
        ) => inner.StakeLiveGameEntryAsync(broadcasterId, command, ct);

        public Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(
            Guid broadcasterId,
            LiveGameSettlement settlement,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                Result.Failure<LiveGameSettlementResult>("Forced settlement failure.", "FORCED")
            );

        public Task<Result> RefundLiveGameAsync(
            Guid broadcasterId,
            Guid sessionId,
            CancellationToken ct = default
        ) => inner.RefundLiveGameAsync(broadcasterId, sessionId, ct);
    }

    private sealed class RecordingNotifier : IWidgetEventNotifier
    {
        public List<(Guid WidgetId, string EventType, object? Data)> Sent { get; } = [];

        public Task SendWidgetEventAsync(
            Guid broadcasterId,
            Guid widgetId,
            string eventType,
            object? data,
            CancellationToken ct = default
        )
        {
            Sent.Add((widgetId, eventType, data));
            return Task.CompletedTask;
        }
    }

    private sealed class FixedOverlayResolver(Guid? widgetId, Func<string?>? gameType = null)
        : ILiveGameOverlayResolver
    {
        public Task<string?> ReadSettingAsync(
            Guid id,
            string key,
            CancellationToken ct = default
        ) => Task.FromResult(key == "gameType" ? gameType?.Invoke() : null);

        public Task<Guid?> ResolveAsync(
            Guid broadcasterId,
            string overlayWidgetKey,
            CancellationToken ct = default
        ) => Task.FromResult(widgetId);
    }

    private sealed class FakeStartGate : ILiveGameStartGate
    {
        public Result Outcome { get; set; } = Result.Success();
        public List<(string Game, Guid? WidgetId)> Calls { get; } = [];

        public Task<Result> CheckAsync(
            Guid broadcasterId,
            string gameName,
            Guid? overlayWidgetId,
            CancellationToken ct = default
        )
        {
            Calls.Add((gameName, overlayWidgetId));
            return Task.FromResult(Outcome);
        }
    }

    private sealed record Harness(
        LiveGameEngine Engine,
        EventStoreTestDbContext Db,
        GameService Games,
        RecordingEventBus Bus,
        RecordingNotifier Overlay,
        LiveGameSessionRegistry Registry,
        FakeTimeProvider Clock,
        RecordingChatProvider Chat,
        LiveGameFrameStore Frames,
        LiveGameCatalog Catalog,
        FakeStartGate StartGate
    );

    /// <summary>The real announcer over the real composer and template engine — the line asserted is the line chat reads.</summary>
    private static LiveGameAnnouncer NewAnnouncer(
        EventStoreTestDbContext db,
        RecordingChatProvider chat
    ) => new(TestBuiltinComposer.Create(), db, chat, NullLogger<LiveGameAnnouncer>.Instance);

    private static Harness New(SqliteTestDatabase database, params ILiveGame[] games) =>
        Build(database, WidgetId, games);

    /// <summary>A channel whose overlays do not show any game widget.</summary>
    private static Harness NewWithoutOverlay(
        SqliteTestDatabase database,
        params ILiveGame[] games
    ) => Build(database, null, games);

    private static Harness Build(
        SqliteTestDatabase database,
        Guid? overlayWidgetId,
        ILiveGame[] games,
        Func<string?>? gameType = null
    )
    {
        FakeTimeProvider clock = new(new(2026, 7, 17, 14, 0, 0, TimeSpan.Zero));
        EventStoreTestDbContext db = database.NewContext();
        if (!db.CurrencyConfigs.Any(c => c.BroadcasterId == Channel))
        {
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
        }
        RecordingEventBus bus = new();
        CurrencyAccountService accounts = new(
            db,
            new TenantSequenceAllocator(db),
            new EventStoreTestUnitOfWork(db),
            bus,
            clock
        );
        IAgeConsentService age = Substitute.For<IAgeConsentService>();
        age.HasGrantedAsync(Channel, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        GameService gameService = new(
            db,
            accounts,
            age,
            new FixedRandomizer(),
            bus,
            clock,
            ShippedLiveGames.Catalog()
        );

        RecordingNotifier overlay = new();
        LiveGameSessionRegistry registry = new();
        LiveGameFrameStore frames = new();
        RecordingChatProvider chat = new();
        LiveGameCatalog catalog = new(games);
        FakeStartGate startGate = new();
        LiveGameEngine engine = new(
            db,
            gameService,
            chat,
            overlay,
            catalog,
            new FixedOverlayResolver(overlayWidgetId, gameType),
            startGate,
            registry,
            frames,
            new FixedRandomizer(),
            bus,
            NewAnnouncer(db, chat),
            clock,
            NullLogger<LiveGameEngine>.Instance
        );
        return new(
            engine,
            db,
            gameService,
            bus,
            overlay,
            registry,
            clock,
            chat,
            frames,
            catalog,
            startGate
        );
    }

    private static Guid SeedConfig(
        EventStoreTestDbContext db,
        string gameType = "fake_game",
        long maxBet = 100
    )
    {
        GameConfig config = new()
        {
            BroadcasterId = Channel,
            GameType = gameType,
            Category = GameCategory.Minigame,
            IsEnabled = true,
            MinBet = 10,
            MaxBet = maxBet,
            Permission = "Everyone",
        };
        db.GameConfigs.Add(config);
        db.SaveChanges();
        return config.Id;
    }

    [Fact]
    public async Task The_full_lifecycle_stakes_joiners_settles_winners_and_pushes_frames()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);

        Result<GameSessionDto> started = await h.Engine.StartAsync(
            Channel,
            new("fake_game", PlayerA)
        );
        started.IsSuccess.Should().BeTrue(started.ErrorMessage);
        started.Value.Status.Should().Be("Lobby");
        h.Bus.Published.OfType<LiveGameStartedEvent>().Should().ContainSingle();
        h.Overlay.Sent.Should().ContainSingle(f => f.EventType == "game.lobby");

        // Two chatters join: A bets 40, B sends no amount → MinBet (10).
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!join");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(60, "the 40 stake was debited on join");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerB))
            .Balance.Should()
            .Be(90, "no numeric arg falls back to MinBet");

        // The lobby closes: a tick-less game resolves straight away.
        h.Clock.Advance(TimeSpan.FromSeconds(31));
        await h.Engine.AdvanceClockAsync(Channel);

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.Status.Should().Be(GameSessionStatus.Settled);
        session.ParticipantCount.Should().Be(2);
        session.ResolvedAt.Should().NotBeNull();
        session.OutcomeJson.Should().Contain("\"winners\":2");

        // Every participant won 2× their stake, recorded as session-linked plays.
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(140);
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerB))
            .Balance.Should()
            .Be(110);
        List<GamePlay> plays = await h
            .Db.GamePlays.Where(p => p.GameSessionId == session.Id)
            .ToListAsync();
        plays.Should().HaveCount(2);
        plays.Should().OnlyContain(p => p.Outcome == GameOutcome.Win);

        LiveGameResolvedEvent resolved = h
            .Bus.Published.OfType<LiveGameResolvedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        resolved.ParticipantCount.Should().Be(2);
        resolved.WinnerCount.Should().Be(2);
        resolved.TotalPaidOut.Should().Be(100);

        h.Overlay.Sent.Should().Contain(f => f.EventType == "game.resolved");
        h.Registry.TryGet(Channel, out _).Should().BeFalse("a settled session leaves the registry");
    }

    [Fact]
    public async Task A_second_start_while_one_is_active_fails_SESSION_ALREADY_ACTIVE()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        (await h.Engine.StartAsync(Channel, new("fake_game", null))).IsSuccess.Should().BeTrue();

        Result<GameSessionDto> second = await h.Engine.StartAsync(Channel, new("fake_game", null));

        second.IsFailure.Should().BeTrue();
        second.ErrorCode.Should().Be("SESSION_ALREADY_ACTIVE");
        (await h.Db.GameSessions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Under_min_players_the_round_cancels_and_refunds_every_stake()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        FakeGame game = new()
        {
            Manifest = new(
                "Fake Game",
                ["!join"],
                "fake_widget",
                MinPlayers: 2,
                MaxPlayers: 0,
                LobbyWindow: TimeSpan.FromSeconds(30),
                TickInterval: null,
                RequiresEntryFee: true
            ),
        };
        Harness h = New(database, game);
        SeedConfig(h.Db);
        await h.Engine.StartAsync(Channel, new("fake_game", null));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");

        h.Clock.Advance(TimeSpan.FromSeconds(31));
        await h.Engine.AdvanceClockAsync(Channel);

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.Status.Should().Be(GameSessionStatus.Cancelled);
        session.CancelReason.Should().Be("min_players_unmet");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(100, "the stake was fully refunded");
        (
            await h.Db.CurrencyLedgerEntries.CountAsync(e =>
                e.EntryType == CurrencyEntryType.RefundGame
            )
        )
            .Should()
            .Be(1);
        h.Bus.Published.OfType<LiveGameCancelledEvent>()
            .Should()
            .ContainSingle(e => e.Reason == "min_players_unmet");
        (await h.Db.GamePlays.CountAsync()).Should().Be(0, "nobody was settled");

        // The widget's cancel frame is discriminated by kind; `cancelled` stays for older widgets.
        Dictionary<string, object?> frame = h
            .Overlay.Sent.Single(f => f.EventType == "game.resolved")
            .Data.Should()
            .BeAssignableTo<Dictionary<string, object?>>()
            .Subject;
        frame["kind"].Should().Be("cancelled");
        frame["cancelled"].Should().Be(true);
        frame["reason"].Should().Be("min_players_unmet");
    }

    [Fact]
    public async Task A_second_game_is_a_drop_in_and_a_duplicate_key_fails_the_catalog_build()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        FakeGame second = new()
        {
            GameKey = "other_game",
            Manifest = new(
                "Other",
                ["!other"],
                "other_widget",
                MinPlayers: 1,
                MaxPlayers: 0,
                LobbyWindow: TimeSpan.FromSeconds(10),
                TickInterval: null,
                RequiresEntryFee: false
            ),
        };
        Harness h = New(database, new FakeGame(), second);
        SeedConfig(h.Db, "other_game");

        // The second game runs with ZERO engine edits — discovered, started, and settled generically.
        Result<GameSessionDto> started = await h.Engine.StartAsync(
            Channel,
            new("other_game", null)
        );
        started.IsSuccess.Should().BeTrue(started.ErrorMessage);

        Action duplicate = () => _ = new LiveGameCatalog([new FakeGame(), new FakeGame()]);
        duplicate.Should().Throw<InvalidOperationException>().WithMessage("*fake_game*");
    }

    [Fact]
    public async Task The_startup_sweep_cancels_and_refunds_an_orphaned_session_exactly_once()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        Guid configId = SeedConfig(h.Db);

        // A crash left a lobby-phase row with one staked participant and no in-memory state.
        GameSession orphan = new()
        {
            BroadcasterId = Channel,
            GameConfigId = configId,
            GameType = "fake_game",
            Status = GameSessionStatus.Lobby,
            StartedAt = h.Clock.GetUtcNow().UtcDateTime,
        };
        h.Db.GameSessions.Add(orphan);
        await h.Db.SaveChangesAsync(CancellationToken.None);
        (await h.Games.StakeLiveGameEntryAsync(Channel, new(orphan.Id, configId, PlayerA, 40)))
            .IsSuccess.Should()
            .BeTrue();

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(h.Db);
        services.AddSingleton<IGameService>(h.Games);
        services.AddSingleton<NomNomzBot.Domain.Platform.Interfaces.IEventBus>(h.Bus);
        IServiceScopeFactory scopeFactory = services
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        IRunOnceGuard guard = Substitute.For<IRunOnceGuard>();
        guard
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Substitute.For<IAsyncDisposable>());
        LiveGameRunner runner = new(
            scopeFactory,
            h.Registry,
            guard,
            h.Clock,
            NullLogger<LiveGameRunner>.Instance
        );

        await runner.SweepOrphanedSessionsAsync(CancellationToken.None);
        await runner.SweepOrphanedSessionsAsync(CancellationToken.None);

        GameSession swept = await h
            .Db.GameSessions.AsNoTracking()
            .SingleAsync(s => s.Id == orphan.Id);
        swept.Status.Should().Be(GameSessionStatus.Cancelled);
        swept.CancelReason.Should().Be("startup_sweep");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(100, "the orphaned stake was refunded");
        (
            await h.Db.CurrencyLedgerEntries.CountAsync(e =>
                e.EntryType == CurrencyEntryType.RefundGame
            )
        )
            .Should()
            .Be(1, "the sweep is idempotent — a second run reverses nothing more");
        h.Bus.Published.OfType<LiveGameCancelledEvent>()
            .Should()
            .ContainSingle(e => e.Reason == "startup_sweep");
        h.Chat.SentMessages.Should()
            .BeEmpty("a restart sweep clears leftovers without a chat line");
    }

    [Fact]
    public async Task A_forced_settle_failure_cancels_and_refunds_every_stake_and_a_retry_does_not_double_pay()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);

        // A second engine over the SAME components, but its game service always fails settlement — proves
        // the engine refunds instead of marking the round Settled with un-paid stakes.
        LiveGameEngine failingEngine = new(
            h.Db,
            new SettleFailingGameService(h.Games),
            h.Chat,
            h.Overlay,
            new LiveGameCatalog([new FakeGame()]),
            new FixedOverlayResolver(WidgetId),
            h.StartGate,
            h.Registry,
            h.Frames,
            new FixedRandomizer(),
            h.Bus,
            NewAnnouncer(h.Db, h.Chat),
            h.Clock,
            NullLogger<LiveGameEngine>.Instance
        );

        (await failingEngine.StartAsync(Channel, new("fake_game", PlayerA)))
            .IsSuccess.Should()
            .BeTrue();
        await failingEngine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");
        await failingEngine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!join 30");

        h.Clock.Advance(TimeSpan.FromSeconds(31));
        await failingEngine.AdvanceClockAsync(Channel);

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.Status.Should().Be(GameSessionStatus.Cancelled);
        session.CancelReason.Should().Be("settlement_failed");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(100, "the forced settle failure refunded Alice's stake in full");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerB))
            .Balance.Should()
            .Be(100, "the forced settle failure refunded Bob's stake in full");
        (await h.Db.GamePlays.CountAsync()).Should().Be(0, "nobody was settled");
        h.Bus.Published.OfType<LiveGameCancelledEvent>()
            .Should()
            .ContainSingle(e => e.Reason == "settlement_failed");

        // A retried refund (e.g. a later startup sweep) must not double-pay.
        (await h.Games.RefundLiveGameAsync(Channel, session.Id))
            .IsSuccess.Should()
            .BeTrue();
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(100);
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerB))
            .Balance.Should()
            .Be(100);
        (
            await h.Db.CurrencyLedgerEntries.CountAsync(e =>
                e.EntryType == CurrencyEntryType.RefundGame
            )
        )
            .Should()
            .Be(2, "one refund per stake — the retry reversed nothing more");
    }

    private static ILiveGame RealGame(string key) =>
        key switch
        {
            "drop_game" => new DropGame(),
            "raffle" => new RaffleGame(),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "not a live game"),
        };

    [Theory]
    [InlineData("raffle", "Raffle", "!raffle", 90)]
    public async Task Opening_a_round_tells_chat_the_join_word_the_lobby_time_and_the_minimum_bet(
        string gameKey,
        string displayName,
        string joinWord,
        int lobbySeconds
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, RealGame(gameKey));
        SeedConfig(h.Db, gameKey);

        (await h.Engine.StartAsync(Channel, new(gameKey, PlayerA))).IsSuccess.Should().BeTrue();

        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                $"{displayName} is open! Type {joinWord} to join, or {joinWord} <bet> to pick your bet (minimum 10). You have {lobbySeconds} seconds."
            );
    }

    [Fact]
    public async Task A_time_saved_during_a_raffle_leaves_that_round_alone_and_sets_the_next_one()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new RaffleGame());
        Guid configId = SeedConfig(h.Db, "raffle");
        DateTime openedAt = h.Clock.GetUtcNow().UtcDateTime;
        GameSessionDto running = (await h.Engine.StartAsync(Channel, new("raffle", PlayerA))).Value;

        GameConfig config = h.Db.GameConfigs.Single(g => g.Id == configId);
        config.ConfigJson = """{"round_s":40}""";
        await h.Db.SaveChangesAsync();
        h.Clock.Advance(TimeSpan.FromSeconds(41));
        await h.Engine.AdvanceClockAsync(Channel);

        GameSessionDto still = (await h.Engine.GetActiveAsync(Channel)).Value;
        still.Id.Should().Be(running.Id, "the running round keeps the time it opened with");
        still.JoinClosesAt.Should().Be(openedAt.AddSeconds(90));

        await h.Engine.CancelAsync(Channel, running.Id);
        DateTime reopenedAt = h.Clock.GetUtcNow().UtcDateTime;
        GameSessionDto next = (await h.Engine.StartAsync(Channel, new("raffle", PlayerA))).Value;

        next.JoinClosesAt.Should().Be(reopenedAt.AddSeconds(40));
        h.Chat.SentMessages.Last().Should().Contain("You have 40 seconds.");
        h.Overlay.Sent.Last()
            .Data.Should()
            .BeOfType<Dictionary<string, object?>>()
            .Which["lobbySeconds"]
            .Should()
            .Be(40);
    }

    [Fact]
    public async Task A_round_that_closes_with_too_few_players_says_so_in_chat()
    {
        const string gameKey = "raffle";
        const string displayName = "Raffle";
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, RealGame(gameKey));
        SeedConfig(h.Db, gameKey);
        await h.Engine.StartAsync(Channel, new(gameKey, null));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", $"!{gameKey} 40");
        h.Chat.SentMessages.Clear();

        h.Clock.Advance(TimeSpan.FromSeconds(91));
        await h.Engine.AdvanceClockAsync(Channel);

        (await h.Db.GameSessions.AsNoTracking().SingleAsync())
            .CancelReason.Should()
            .Be("min_players_unmet");
        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be($"{displayName} closed because not enough people joined. Any bets are refunded.");
    }

    [Fact]
    public async Task A_paid_out_round_names_the_winners_in_chat_and_in_history()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        await h.Engine.StartAsync(Channel, new("fake_game", PlayerA));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!join");
        h.Chat.SentMessages.Clear();

        h.Clock.Advance(TimeSpan.FromSeconds(31));
        await h.Engine.AdvanceClockAsync(Channel);

        // Alice staked 40 and Bob 10; both win 2x their stake: 80 + 20.
        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be("Fake Game is over. Winners: Alice, Bob. Paid out: 100.");

        // The history answer is written with System.Text.Json, so the names must survive it.
        Result<PagedList<GameSessionDto>> history = await h.Engine.ListAsync(
            Channel,
            new(null, null),
            new(1, 10)
        );
        System
            .Text.Json.JsonSerializer.Serialize(history.Value.Items.Single().Outcome)
            .Should()
            .Contain("\"winnerNames\":[\"Alice\",\"Bob\"]");
    }

    [Fact]
    public async Task A_viewer_below_the_set_role_is_not_added_and_pays_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        GameConfig config = await h.Db.GameConfigs.SingleAsync();
        config.Permission = "Moderator";
        await h.Db.SaveChangesAsync();
        await h.Engine.StartAsync(Channel, new("fake_game", PlayerA));
        h.Chat.SentMessages.Clear();

        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!join 40", roleLevel: 10);

        (await h.Db.GameSessions.AsNoTracking().SingleAsync()).ParticipantCount.Should().Be(1);
        (await h.Db.CurrencyAccounts.AnyAsync(a => a.ViewerUserId == PlayerA)).Should().BeFalse();
        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be("@Alice you can't join — Insufficient role to play this game.");
    }

    [Fact]
    public async Task A_viewer_below_the_set_role_opens_no_free_round()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db);
        GameConfig config = await h.Db.GameConfigs.SingleAsync();
        config.Permission = "Subscriber";
        await h.Db.SaveChangesAsync();

        await ChatAsync(h, PlayerA, "Alice", "!drop");

        (await h.Db.GameSessions.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task A_viewer_past_the_plays_per_stream_is_not_added_to_the_next_round()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        GameConfig config = await h.Db.GameConfigs.SingleAsync();
        config.MaxPlaysPerStream = 1;
        h.Db.Streams.Add(
            new()
            {
                Id = "s1",
                ChannelId = Channel,
                StartedAt = new DateTimeOffset(2026, 7, 17, 13, 0, 0, TimeSpan.Zero),
            }
        );
        await h.Db.SaveChangesAsync();
        await h.Engine.StartAsync(Channel, new("fake_game", PlayerA));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join");
        h.Clock.Advance(TimeSpan.FromSeconds(31));
        await h.Engine.AdvanceClockAsync(Channel);
        await h.Engine.StartAsync(Channel, new("fake_game", PlayerA));
        h.Chat.SentMessages.Clear();

        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join");

        h.Registry.TryGet(Channel, out LiveGameSessionRuntime? round).Should().BeTrue();
        round!.Participants.Should().BeEmpty();
        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be("@Alice you can't join — Per-stream play limit reached for this game.");
    }

    [Fact]
    public async Task A_real_game_that_pays_out_announces_its_result()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new RaffleGame());
        SeedConfig(h.Db, "raffle");
        await h.Engine.StartAsync(Channel, new("raffle", null));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!raffle 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!raffle 40");
        h.Chat.SentMessages.Clear();

        h.Clock.Advance(TimeSpan.FromSeconds(91));
        await h.Engine.AdvanceClockAsync(Channel);

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.Status.Should().Be(GameSessionStatus.Settled);
        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .MatchRegex(@"^Raffle is over\. Winners: (Alice|Bob)\. Paid out: [1-9]\d*\.$");
    }

    [Fact]
    public async Task A_host_cancel_tells_chat_the_round_was_cancelled_and_bets_are_back()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        Result<GameSessionDto> started = await h.Engine.StartAsync(
            Channel,
            new("fake_game", PlayerA)
        );
        h.Chat.SentMessages.Clear();

        (await h.Engine.CancelAsync(Channel, started.Value.Id)).IsSuccess.Should().BeTrue();

        h.Chat.SentMessages.Should()
            .ContainSingle()
            .Which.Should()
            .Be("Fake Game was canceled. Any bets are refunded.");
    }

    [Fact]
    public async Task A_joiner_who_cannot_pay_is_told_why_and_is_not_added_as_a_participant()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        // A wide bet range so a large ask isn't clamped down to something the starting balance can afford.
        SeedConfig(h.Db, maxBet: 1000);
        await h.Engine.StartAsync(Channel, new("fake_game", null));

        // The starting balance is 100 (harness default) — 500 must be rejected as insufficient funds.
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 500");

        h.Chat.SentMessages.Should()
            .ContainSingle(m => m.Contains("Alice") && m.Contains("Insufficient funds"));
        h.Registry.TryGet(Channel, out LiveGameSessionRuntime? runtime).Should().BeTrue();
        runtime!
            .Participants.Should()
            .BeEmpty("the rejected joiner must not silently be in the game");
        (await h.Db.CurrencyAccounts.CountAsync(a => a.ViewerUserId == PlayerA))
            .Should()
            .Be(0, "the failed stake attempt rolled back — it moved and created nothing");
    }

    [Fact]
    public async Task A_runtime_that_fails_N_consecutive_ticks_force_cancels_and_refunds_all_stakes()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new ThrowingTickGame());
        SeedConfig(h.Db, "throwing_game");

        (await h.Engine.StartAsync(Channel, new("throwing_game", null)))
            .IsSuccess.Should()
            .BeTrue();
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!join 40");

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(h.Db);
        services.AddSingleton<IGameService>(h.Games);
        services.AddSingleton<NomNomzBot.Domain.Platform.Interfaces.IEventBus>(h.Bus);
        services.AddSingleton<IWidgetEventNotifier>(h.Overlay);
        services.AddSingleton<ILiveGameCatalog>(new LiveGameCatalog([new ThrowingTickGame()]));
        services.AddSingleton<ILiveGameOverlayResolver>(new FixedOverlayResolver(WidgetId));
        services.AddSingleton<ILiveGameStartGate>(h.StartGate);
        services.AddSingleton(h.Registry);
        services.AddSingleton(h.Frames);
        services.AddSingleton<IGameRandomizer>(new FixedRandomizer());
        services.AddSingleton<TimeProvider>(h.Clock);
        services.AddSingleton<IChatProvider>(h.Chat);
        services.AddSingleton<ILiveGameAnnouncer>(NewAnnouncer(h.Db, h.Chat));
        services.AddSingleton<ILogger<LiveGameEngine>>(NullLogger<LiveGameEngine>.Instance);
        services.AddScoped<LiveGameEngine>();
        IServiceScopeFactory scopeFactory = services
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        LiveGameRunner runner = new(
            scopeFactory,
            h.Registry,
            Substitute.For<IRunOnceGuard>(),
            h.Clock,
            NullLogger<LiveGameRunner>.Instance
        );

        h.Registry.TryGet(Channel, out LiveGameSessionRuntime? runtime).Should().BeTrue();

        // The lobby closes and every subsequent tick throws — three consecutive failures must force-cancel.
        h.Clock.Advance(TimeSpan.FromSeconds(31));
        for (int i = 0; i < LiveGameRunner.MaxConsecutiveTickFailures; i++)
        {
            await runner.AdvanceRuntimeAsync(runtime!, CancellationToken.None);
            h.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.Status.Should().Be(GameSessionStatus.Cancelled);
        session.CancelReason.Should().Be("runner_stuck");
        (await h.Db.CurrencyAccounts.SingleAsync(a => a.ViewerUserId == PlayerA))
            .Balance.Should()
            .Be(100, "the stuck game's stake was refunded in full");
        h.Registry.TryGet(Channel, out _)
            .Should()
            .BeFalse("a force-cancelled session leaves the registry");
        h.Bus.Published.OfType<LiveGameCancelledEvent>()
            .Should()
            .ContainSingle(e => e.Reason == "runner_stuck");
    }

    private static string PinnedType(Harness h, int index) =>
        (string)
            AsPayload(
                new WidgetSeedFrame(
                    h.Overlay.Sent[index].EventType,
                    h.Overlay.Sent[index].Data,
                    DateTimeOffset.UtcNow
                )
            )["gameType"]!;

    [Fact]
    public async Task A_drop_round_pins_the_game_type_when_it_opens_and_the_next_round_reads_the_setting_again()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        string? setting = "seedlingdrop";
        Harness h = Build(database, WidgetId, [new DropGame()], () => setting);
        SeedConfig(h.Db, "drop_game");

        (await h.Engine.StartAsync(Channel, new("drop_game", PlayerA))).IsSuccess.Should().BeTrue();
        PinnedType(h, 0).Should().Be("seedlingdrop");

        // The streamer switches the type in the middle of the round.
        setting = "parachute";
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!drop");

        LiveGameSeedProvider provider = new("drop_game", h.Frames, h.Clock);
        IReadOnlyList<WidgetSeedFrame> replay = await provider.SeedAsync(
            Channel,
            new Widget { BroadcasterId = Channel, Settings = [] },
            CancellationToken.None
        );
        AsPayload(replay[0])["gameType"]
            .Should()
            .Be("seedlingdrop", "a late page replays the round with the type it opened with");

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        await h.Engine.CancelAsync(Channel, session.Id);
        (await h.Engine.StartAsync(Channel, new("drop_game", PlayerA))).IsSuccess.Should().BeTrue();
        PinnedType(h, h.Overlay.Sent.Count - 1).Should().Be("parachute");
    }

    [Fact]
    public async Task A_drop_round_without_a_game_type_setting_opens_as_parachute()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = Build(database, WidgetId, [new DropGame()], () => null);
        SeedConfig(h.Db, "drop_game");

        (await h.Engine.StartAsync(Channel, new("drop_game", PlayerA))).IsSuccess.Should().BeTrue();

        PinnedType(h, 0).Should().Be("parachute");
    }

    private static LiveGameSeedProvider RaffleSeed(Harness h) => new("raffle", h.Frames, h.Clock);

    private static Widget RaffleWidget(Dictionary<string, object> settings) =>
        new() { BroadcasterId = Channel, Settings = settings };

    private static Dictionary<string, object?> AsPayload(WidgetSeedFrame frame) =>
        frame.Data.Should().BeAssignableTo<Dictionary<string, object?>>().Subject;

    [Fact]
    public async Task A_reloaded_raffle_overlay_is_seeded_with_the_open_frame_and_the_newest_join_frame()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new RaffleGame());
        SeedConfig(h.Db, "raffle");
        (await h.Engine.StartAsync(Channel, new("raffle", PlayerA))).IsSuccess.Should().BeTrue();
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!raffle 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!raffle 25");

        IReadOnlyList<WidgetSeedFrame> seed = await RaffleSeed(h)
            .SeedAsync(Channel, RaffleWidget([]), CancellationToken.None);

        seed.Select(f => AsPayload(f)["kind"]).Should().Equal("round_open", "join");
        seed.Should().OnlyContain(f => f.EventType == "game.lobby");
        Dictionary<string, object?> join = AsPayload(seed[1]);
        join["pot"].Should().Be(65L, "the pot is the sum of both stakes");
        join["entrants"]
            .Should()
            .BeAssignableTo<List<Dictionary<string, object?>>>()
            .Which.Select(e => e["player"])
            .Should()
            .BeEquivalentTo(new List<object?> { "Alice", "Bob" });
        h.Overlay.Sent.Last()
            .Data.Should()
            .BeSameAs(seed[1].Data, "the frame is replayed exactly as pushed");
    }

    [Fact]
    public async Task A_settled_raffle_seeds_its_results_only_while_the_widget_would_still_show_them()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new RaffleGame());
        SeedConfig(h.Db, "raffle");
        await h.Engine.StartAsync(Channel, new("raffle", PlayerA));
        await h.Engine.HandleChatInputAsync(Channel, PlayerA, "Alice", "!raffle 40");
        await h.Engine.HandleChatInputAsync(Channel, PlayerB, "Bob", "!raffle 25");
        h.Clock.Advance(TimeSpan.FromSeconds(91));
        await h.Engine.AdvanceClockAsync(Channel);
        Widget widget = RaffleWidget(new() { ["hideAfterMs"] = 10000 });

        IReadOnlyList<WidgetSeedFrame> within = await RaffleSeed(h)
            .SeedAsync(Channel, widget, CancellationToken.None);
        within.Select(f => AsPayload(f)["kind"]).Should().Equal("round_open", "results");
        within.Last().EventType.Should().Be("game.resolved");
        AsPayload(within.Last())["pot"].Should().Be(65L);

        h.Clock.Advance(TimeSpan.FromSeconds(11));
        (await RaffleSeed(h).SeedAsync(Channel, widget, CancellationToken.None))
            .Should()
            .BeEmpty("the widget has already hidden the round");
    }

    [Fact]
    public async Task No_raffle_session_and_another_games_session_give_no_seed_frames()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);

        (await RaffleSeed(h).SeedAsync(Channel, RaffleWidget([]), CancellationToken.None))
            .Should()
            .BeEmpty("nothing ever ran");

        await h.Engine.StartAsync(Channel, new("fake_game", PlayerA));
        (await RaffleSeed(h).SeedAsync(Channel, RaffleWidget([]), CancellationToken.None))
            .Should()
            .BeEmpty("the running session is not a raffle");
    }

    private const string AliceAvatar =
        "https://static-cdn.jtvnw.net/user-default-pictures/alice.png";

    /// <summary>The real chat listener in front of the real engine: chat message in, overlay drop frame out.</summary>
    private static async Task<Dictionary<string, object?>> DropFromChatAsync(
        Harness h,
        string message,
        IReadOnlyList<ChatMessageFragment> fragments
    )
    {
        await ChatAsync(h, PlayerA, "Alice", message, fragments);

        return DropFrames(h).Single();
    }

    /// <summary>One chat message from <paramref name="viewer"/> through the real listener into the real engine.</summary>
    private static async Task ChatAsync(
        Harness h,
        Guid viewer,
        string name,
        string message,
        IReadOnlyList<ChatMessageFragment>? fragments = null
    )
    {
        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new UserDto(
                        viewer.ToString(),
                        name.ToLowerInvariant(),
                        name,
                        AliceAvatar,
                        null,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(h.Engine)
            .AddSingleton<IApplicationDbContext>(h.Db)
            .AddSingleton(roles)
            .BuildServiceProvider();
        LiveGameInputListener listener = new(
            h.Registry,
            h.Catalog,
            services.GetRequiredService<IServiceScopeFactory>(),
            users
        );

        await listener.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Channel,
                MessageId = $"m-{Guid.NewGuid()}",
                TwitchBroadcasterId = "channel",
                UserId = viewer.ToString(),
                UserDisplayName = name,
                UserLogin = name.ToLowerInvariant(),
                Message = message,
                Fragments = fragments ?? [new() { Type = "text", Text = message }],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            }
        );
    }

    private static List<Dictionary<string, object?>> DropFrames(Harness h) =>
        [
            .. h
                .Overlay.Sent.Select(f => f.Data)
                .OfType<Dictionary<string, object?>>()
                .Where(d => Equals(d.GetValueOrDefault("kind"), "drop")),
        ];

    private static Guid SeedDropConfig(
        EventStoreTestDbContext db,
        bool enabled = true,
        string? configJson = null
    )
    {
        GameConfig config = new()
        {
            BroadcasterId = Channel,
            GameType = "drop_game",
            Category = GameCategory.Minigame,
            IsEnabled = enabled,
            PayoutMultiplier = 2m,
            Permission = "Everyone",
            ConfigJson = configJson,
        };
        db.GameConfigs.Add(config);
        db.SaveChanges();
        return config.Id;
    }

    [Fact]
    public async Task The_first_chat_drop_opens_a_free_90_second_round_by_itself_and_lands_that_drop()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db);
        DateTime openedAt = h.Clock.GetUtcNow().UtcDateTime;

        await ChatAsync(h, PlayerA, "Alice", "!drop");
        await ChatAsync(h, PlayerB, "Bob", "!drop");

        GameSession session = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        session.GameType.Should().Be("drop_game");
        session.Status.Should().Be(GameSessionStatus.Lobby);
        session.StartedByUserId.Should().Be(PlayerA, "the first dropper opened the round");
        session.JoinClosesAt.Should().Be(openedAt.AddSeconds(90));
        session.ParticipantCount.Should().Be(2);

        List<string?> kinds =
        [
            .. h
                .Overlay.Sent.Select(f => f.Data)
                .OfType<Dictionary<string, object?>>()
                .Select(d => d.GetValueOrDefault("kind") as string),
        ];
        kinds.Should().Equal("round_open", "drop", "drop");
        DropFrames(h).Select(d => d["player"]).Should().Equal("Alice", "Bob");

        (await h.Db.CurrencyLedgerEntries.CountAsync())
            .Should()
            .Be(0, "a drop costs nothing, so no stake is taken");
        h.Chat.SentMessages.Should().BeEmpty("a self-started round has no open line in chat");
    }

    [Fact]
    public async Task The_round_closes_after_round_s_and_the_next_drop_waits_out_the_restart_cooldown()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db, configJson: """{"round_s":45,"restart_cooldown_s":20}""");

        await ChatAsync(h, PlayerA, "Alice", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(44));
        await h.Engine.AdvanceClockAsync(Channel);
        (await h.Db.GameSessions.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be(GameSessionStatus.Lobby, "the round is still open one second before round_s");

        h.Clock.Advance(TimeSpan.FromSeconds(1));
        await h.Engine.AdvanceClockAsync(Channel);
        GameSession first = await h.Db.GameSessions.AsNoTracking().SingleAsync();
        first.Status.Should().Be(GameSessionStatus.Settled);
        h.Registry.TryGet(Channel, out _).Should().BeFalse();
        h.Chat.SentMessages.Should().BeEmpty("a self-started round ends without a summary line");

        h.Clock.Advance(TimeSpan.FromSeconds(19));
        await ChatAsync(h, PlayerB, "Bob", "!drop");
        (await h.Db.GameSessions.CountAsync())
            .Should()
            .Be(1, "a drop inside the restart cooldown opens nothing");
        DropFrames(h).Should().HaveCount(1);
        h.Chat.SentMessages.Should().Equal("Next drop in 1 s.");

        h.Clock.Advance(TimeSpan.FromSeconds(1));
        await ChatAsync(h, PlayerB, "Bob", "!drop");
        GameSession second = await h
            .Db.GameSessions.AsNoTracking()
            .OrderByDescending(s => s.StartedAt)
            .FirstAsync();
        second.Id.Should().NotBe(first.Id);
        second.Status.Should().Be(GameSessionStatus.Lobby);
        second.StartedByUserId.Should().Be(PlayerB);
        DropFrames(h).Select(d => d["player"]).Should().Equal("Alice", "Bob");
    }

    [Fact]
    public async Task An_early_drop_is_answered_once_per_wait_with_the_seconds_left()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db, configJson: """{"round_s":45,"restart_cooldown_s":20}""");
        await ChatAsync(h, PlayerA, "Alice", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(45));
        await h.Engine.AdvanceClockAsync(Channel);
        h.Chat.SentMessages.Clear();

        h.Clock.Advance(TimeSpan.FromSeconds(5));
        await ChatAsync(h, PlayerB, "Bob", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(3));
        await ChatAsync(h, PlayerC, "Cy", "!drop");

        h.Chat.SentMessages.Should()
            .Equal(["Next drop in 15 s."], "one reply per wait, not one per early drop");
        (await h.Db.GameSessions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_new_wait_after_the_next_round_is_answered_again()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db, configJson: """{"round_s":45,"restart_cooldown_s":20}""");
        await ChatAsync(h, PlayerA, "Alice", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(45));
        await h.Engine.AdvanceClockAsync(Channel);
        h.Clock.Advance(TimeSpan.FromSeconds(5));
        await ChatAsync(h, PlayerB, "Bob", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(15));
        await ChatAsync(h, PlayerB, "Bob", "!drop");
        h.Clock.Advance(TimeSpan.FromSeconds(45));
        await h.Engine.AdvanceClockAsync(Channel);
        h.Chat.SentMessages.Clear();

        h.Clock.Advance(TimeSpan.FromSeconds(2));
        await ChatAsync(h, PlayerC, "Cy", "!drop");

        h.Chat.SentMessages.Should().Equal("Next drop in 18 s.");
    }

    [Fact]
    public async Task A_start_the_gate_refuses_opens_no_round_and_returns_the_gates_code()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new FakeGame());
        SeedConfig(h.Db);
        h.StartGate.Outcome = Result.Failure("not connected", "OVERLAY_NOT_CONNECTED");

        Result<GameSessionDto> result = await h.Engine.StartAsync(
            Channel,
            new("fake_game", PlayerA)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("OVERLAY_NOT_CONNECTED");
        (await h.Db.GameSessions.CountAsync()).Should().Be(0);
        h.Registry.TryGet(Channel, out _).Should().BeFalse();
        h.StartGate.Calls.Should().ContainSingle().Which.WidgetId.Should().Be(WidgetId);
    }

    [Fact]
    public async Task A_chat_drop_the_gate_refuses_opens_no_round()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db);
        h.StartGate.Outcome = Result.Failure("off stream", "OVERLAY_NOT_ON_STREAM");

        await ChatAsync(h, PlayerA, "Alice", "!drop");

        (await h.Db.GameSessions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_second_drop_by_the_same_viewer_in_one_round_does_not_fly()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db);

        await ChatAsync(h, PlayerA, "Alice", "!drop");
        await ChatAsync(h, PlayerA, "Alice", "!drop");

        DropFrames(h).Should().HaveCount(1);
        (await h.Db.GameSessions.AsNoTracking().SingleAsync()).ParticipantCount.Should().Be(1);
    }

    [Fact]
    public async Task A_chat_drop_opens_nothing_on_a_channel_whose_overlays_have_no_drop_widget()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = NewWithoutOverlay(database, new DropGame());
        SeedDropConfig(h.Db);

        await ChatAsync(h, PlayerA, "Alice", "!drop");

        (await h.Db.GameSessions.CountAsync()).Should().Be(0);
        h.Overlay.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_chat_drop_opens_nothing_when_the_streamer_turned_the_drop_game_off()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db, enabled: false);

        await ChatAsync(h, PlayerA, "Alice", "!drop");

        (await h.Db.GameSessions.CountAsync()).Should().Be(0);
        h.Overlay.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_channel_seeded_before_the_drop_game_existed_gets_it_on_the_first_drop()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        // The channel's game list was seeded long ago, before drop_game joined the catalog.
        SeedConfig(h.Db, "coinflip");

        await ChatAsync(h, PlayerA, "Alice", "!drop");

        GameConfig drop = await h
            .Db.GameConfigs.AsNoTracking()
            .SingleAsync(g => g.BroadcasterId == Channel && g.GameType == "drop_game");
        drop.IsEnabled.Should().BeTrue("placing the drop widget is the opt-in");
        (await h.Db.GameSessions.AsNoTracking().SingleAsync()).GameType.Should().Be("drop_game");
        DropFrames(h).Should().ContainSingle();
    }

    [Fact]
    public async Task A_chat_message_that_is_not_a_join_word_opens_no_round()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedDropConfig(h.Db);

        await ChatAsync(h, PlayerA, "Alice", "hello !drop");

        (await h.Db.GameSessions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_chat_drop_with_an_emote_reaches_the_overlay_as_that_emotes_twitch_picture()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedConfig(h.Db, "drop_game");
        await h.Engine.StartAsync(Channel, new("drop_game", null));

        Dictionary<string, object?> frame = await DropFromChatAsync(
            h,
            "!drop Kappa",
            [
                new() { Type = "text", Text = "!drop " },
                new()
                {
                    Type = "emote",
                    Text = "Kappa",
                    EmoteId = "25",
                    EmoteFormats = ["static"],
                },
            ]
        );

        Dictionary<string, object?> image = frame["image"]
            .Should()
            .BeAssignableTo<Dictionary<string, object?>>()
            .Subject;
        image["src"].Should().Be("https://static-cdn.jtvnw.net/emoticons/v2/25/static/dark/3.0");
        image["round"].Should().Be(false);
    }

    [Fact]
    public async Task A_chat_drop_me_reaches_the_overlay_as_the_viewers_round_avatar()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Harness h = New(database, new DropGame());
        SeedConfig(h.Db, "drop_game");
        await h.Engine.StartAsync(Channel, new("drop_game", null));

        Dictionary<string, object?> frame = await DropFromChatAsync(
            h,
            "!drop me",
            [new() { Type = "text", Text = "!drop me" }]
        );

        Dictionary<string, object?> image = frame["image"]
            .Should()
            .BeAssignableTo<Dictionary<string, object?>>()
            .Subject;
        image["src"].Should().Be(AliceAvatar);
        image["round"].Should().Be(true);
    }
}
