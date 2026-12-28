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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Dtos;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Games;

/// <summary>
/// The generic orchestrator (live-games.md §3.1): one engine runs every discovered game. It owns ALL side
/// effects — persistence (state snapshot per transition, D9), currency via the three <see cref="IGameService"/>
/// live-game methods (D4), overlay frames via the existing widget push (D5), and the domain events — so a
/// game stays pure logic. The scoped engine shares live state with the runner and the chat listener through
/// the singleton <see cref="LiveGameSessionRegistry"/>; per-session mutation serializes on the runtime gate.
/// A streamer has one round for all chats: it belongs to the main channel, whichever linked chat asks for it.
/// </summary>
public sealed class LiveGameEngine(
    IApplicationDbContext db,
    IGameService games,
    IChatProvider chat,
    IWidgetEventNotifier overlay,
    ILiveGameCatalog catalog,
    ILiveGameOverlayResolver overlayResolver,
    ILiveGameStartGate startGate,
    LiveGameSessionRegistry registry,
    LiveGameFrameStore frameStore,
    IGameRandomizer randomizer,
    IEventBus eventBus,
    ILiveGameAnnouncer announcer,
    TimeProvider clock,
    ILogger<LiveGameEngine> logger
) : ILiveGameEngine
{
    private static readonly GameSessionStatus[] NonTerminal =
    [
        GameSessionStatus.Lobby,
        GameSessionStatus.Running,
        GameSessionStatus.Resolving,
    ];

    public async Task<Result<GameSessionDto>> StartAsync(
        Guid broadcasterId,
        StartLiveGameCommand command,
        CancellationToken ct = default
    )
    {
        if (!catalog.TryGet(command.GameType, out ILiveGame? game))
            return Result.Failure<GameSessionDto>(
                $"Unknown live game '{command.GameType}'.",
                "UNKNOWN_GAME"
            );

        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        GameConfig? config = await FindConfigAsync(mainChannelId, game.GameKey, ct);
        if (config is null)
            return Result.Failure<GameSessionDto>(
                $"No game config exists for '{game.GameKey}' on this channel.",
                "GAME_NOT_CONFIGURED"
            );
        if (!config.IsEnabled)
            return Result.Failure<GameSessionDto>("Game is disabled.", "GAME_DISABLED");

        // D7 — the overlay shows one game at a time. Both the in-memory registry (this node) and the DB
        // (any node / pre-sweep leftovers) must be clear.
        if (registry.TryGet(mainChannelId, out _))
            return Result.Failure<GameSessionDto>(
                "A live game session is already active.",
                "SESSION_ALREADY_ACTIVE"
            );
        bool hasNonTerminal = await db.GameSessions.AnyAsync(
            s =>
                s.BroadcasterId == mainChannelId
                && s.DeletedAt == null
                && NonTerminal.Contains(s.Status),
            ct
        );
        if (hasNonTerminal)
            return Result.Failure<GameSessionDto>(
                "A live game session is already active.",
                "SESSION_ALREADY_ACTIVE"
            );

        LiveGameManifest manifest = game.Manifest;
        Guid? overlayWidgetId = await overlayResolver.ResolveAsync(
            mainChannelId,
            manifest.OverlayWidgetKey,
            ct
        );
        Result gate = await startGate.CheckAsync(
            mainChannelId,
            manifest.DisplayName,
            overlayWidgetId,
            ct
        );
        if (gate.IsFailure)
            return Result.Failure<GameSessionDto>(gate.ErrorMessage!, gate.ErrorCode!);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        GameConfigView configView = ToConfigView(config);
        GameSession session = new()
        {
            BroadcasterId = mainChannelId,
            GameConfigId = config.Id,
            GameType = game.GameKey,
            Status = GameSessionStatus.Lobby,
            StartedByUserId = command.StartedByUserId,
            StartedAt = now,
            JoinClosesAt = now + LiveGameTiming.LobbyWindow(manifest, configView.Config),
        };
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        LiveGameSessionRuntime runtime = new()
        {
            SessionId = session.Id,
            BroadcasterId = mainChannelId,
            Game = game,
            GameConfigId = config.Id,
            Config = configView,
            JoinClosesAt = session.JoinClosesAt.Value,
            OverlayWidgetId = overlayWidgetId,
            NextTickAt = manifest.TickInterval is { } tick ? now + tick : null,
        };
        runtime.Chats.Add(broadcasterId);

        // The round's game type is read once here and kept in the round state, so a settings change made during
        // the round cannot change it; the next round reads the setting again.
        if (overlayWidgetId is { } pinWidgetId)
        {
            string? gameType = await overlayResolver.ReadSettingAsync(pinWidgetId, "gameType", ct);
            if (gameType is not null)
                runtime.Data["gameType"] = gameType;
        }

        LiveGameTransition opening = await game.OnStartAsync(BuildState(runtime), ct);
        await ApplyTransitionAsync(runtime, session, opening, ct);
        if (!runtime.Terminal)
            registry.TryRegister(runtime);

        await eventBus.PublishAsync(
            new LiveGameStartedEvent
            {
                BroadcasterId = mainChannelId,
                SessionId = session.Id,
                GameType = game.GameKey,
                StartedByUserId = command.StartedByUserId,
            },
            ct
        );
        // A self-started round opens on a viewer's own drop, so an "is open" line would only echo it.
        if (!runtime.Terminal && !manifest.AutoStartOnInput)
            await announcer.AnnounceOpenedAsync(
                new(mainChannelId, [broadcasterId]),
                manifest,
                config.MinBet ?? 1,
                ct
            );
        return Result.Success(ToDto(session));
    }

    /// <summary>
    /// Opens a round for a self-starting game when a viewer types its join keyword and no round runs. It
    /// opens only when the channel shows the game's overlay widget, the game is enabled, and the restart
    /// cooldown since the last round has passed. A viewer the game's limits refuse opens no round and is told
    /// why. Returns whether a round is open afterwards. <paramref name="broadcasterId"/> is the main channel;
    /// the chat the viewer typed in is on the <paramref name="starter"/>.
    /// </summary>
    internal async Task<bool> TryAutoStartAsync(
        Guid broadcasterId,
        ILiveGame game,
        LiveGameStarter starter,
        CancellationToken ct = default
    )
    {
        if (!game.Manifest.AutoStartOnInput)
            return false;

        SemaphoreSlim startGate = registry.StartGate(broadcasterId);
        await startGate.WaitAsync(ct);
        try
        {
            if (registry.TryGet(broadcasterId, out LiveGameSessionRuntime? running))
                return !running.Terminal;
            if (!await CanAutoStartAsync(broadcasterId, game, starter, ct))
                return false;

            Result<GameSessionDto> started = await StartAsync(
                starter.ChatChannelId,
                new(game.GameKey, starter.UserId),
                ct
            );
            if (started.IsFailure)
                logger.LogInformation(
                    "Live game {GameKey} did not self-start for {BroadcasterId}: {Code}",
                    game.GameKey,
                    broadcasterId,
                    started.ErrorCode
                );
            return started.IsSuccess;
        }
        finally
        {
            startGate.Release();
        }
    }

    private async Task<bool> CanAutoStartAsync(
        Guid broadcasterId,
        ILiveGame game,
        LiveGameStarter starter,
        CancellationToken ct
    )
    {
        if (
            await overlayResolver.ResolveAsync(broadcasterId, game.Manifest.OverlayWidgetKey, ct)
            is null
        )
            return false;

        GameConfig? config = await FindConfigAsync(broadcasterId, game.GameKey, ct);
        if (config is null)
        {
            // A channel seeded before this game existed has no row yet; the game list tops it up.
            await games.ListGamesAsync(broadcasterId, ct);
            config = await FindConfigAsync(broadcasterId, game.GameKey, ct);
        }
        if (config is null || !config.IsEnabled)
            return false;
        if (
            !await MayJoinAsync(
                broadcasterId,
                new(config.Id, starter.UserId, starter.RoleLevel),
                starter.ChatChannelId,
                starter.ChatName,
                ct
            )
        )
            return false;

        DateTime? lastEnded = await db
            .GameSessions.AsNoTracking()
            .Where(s =>
                s.BroadcasterId == broadcasterId
                && s.GameType == game.GameKey
                && s.ResolvedAt != null
            )
            .OrderByDescending(s => s.ResolvedAt)
            .Select(s => s.ResolvedAt)
            .FirstOrDefaultAsync(ct);
        TimeSpan cooldown = LiveGameTiming.RestartCooldown(ToConfigView(config).Config);
        if (lastEnded is null)
            return true;
        TimeSpan remaining = cooldown - (clock.GetUtcNow().UtcDateTime - lastEnded.Value);
        if (remaining <= TimeSpan.Zero)
            return true;

        // One reply per wait in each chat: viewers who type the join word early are told once, not once each.
        if (registry.TryMarkWaitAnnounced(starter.ChatChannelId, lastEnded.Value))
            await announcer.AnnounceWaitAsync(
                new(broadcasterId, [starter.ChatChannelId]),
                game.Manifest,
                (int)Math.Ceiling(remaining.TotalSeconds),
                ct
            );
        return false;
    }

    private Task<GameConfig?> FindConfigAsync(
        Guid broadcasterId,
        string gameKey,
        CancellationToken ct
    ) =>
        db.GameConfigs.FirstOrDefaultAsync(
            g => g.BroadcasterId == broadcasterId && g.GameType == gameKey && g.DeletedAt == null,
            ct
        );

    public async Task<Result> CancelAsync(
        Guid broadcasterId,
        Guid sessionId,
        CancellationToken ct = default
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        GameSession? session = await db.GameSessions.FirstOrDefaultAsync(
            s => s.BroadcasterId == mainChannelId && s.Id == sessionId && s.DeletedAt == null,
            ct
        );
        if (session is null)
            return Result.Failure("Session not found.", "NOT_FOUND");
        if (!NonTerminal.Contains(session.Status))
            return Result.Failure("Session is not active.", "SESSION_NOT_ACTIVE");

        if (
            registry.TryGet(mainChannelId, out LiveGameSessionRuntime? runtime)
            && runtime.SessionId == sessionId
        )
        {
            await runtime.Gate.WaitAsync(ct);
            try
            {
                if (!runtime.Terminal)
                {
                    // The chat that asked for the cancel hears it too.
                    runtime.Chats.Add(broadcasterId);
                    await CancelInternalAsync(runtime, session, "host_cancel", ct);
                }
            }
            finally
            {
                runtime.Gate.Release();
            }
            return Result.Success();
        }

        // Not on this node's registry (restart leftovers): still refund + close the row, no frame to push.
        await games.RefundLiveGameAsync(mainChannelId, sessionId, ct);
        session.Status = GameSessionStatus.Cancelled;
        session.CancelReason = "host_cancel";
        session.ResolvedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishCancelledAsync(session, "host_cancel", ct);
        if (catalog.TryGet(session.GameType, out ILiveGame? orphanGame))
            await announcer.AnnounceCancelledAsync(
                new(mainChannelId, [broadcasterId]),
                orphanGame.Manifest,
                "host_cancel",
                ct
            );
        return Result.Success();
    }

    public async Task<Result<GameSessionDto>> GetActiveAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        GameSession? session = await db
            .GameSessions.AsNoTracking()
            .Where(s =>
                s.BroadcasterId == mainChannelId
                && s.DeletedAt == null
                && NonTerminal.Contains(s.Status)
            )
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return (session is null) switch
        {
            true => Result.Failure<GameSessionDto>("No active live game session.", "NOT_FOUND"),
            false => Result.Success(ToDto(session)),
        };
    }

    public async Task<Result<PagedList<GameSessionDto>>> ListAsync(
        Guid broadcasterId,
        GameSessionFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        IQueryable<GameSession> query = db
            .GameSessions.AsNoTracking()
            .Where(s => s.BroadcasterId == mainChannelId && s.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(filter.GameType))
            query = query.Where(s => s.GameType == filter.GameType);
        if (
            !string.IsNullOrWhiteSpace(filter.Status)
            && Enum.TryParse(filter.Status, ignoreCase: true, out GameSessionStatus status)
        )
            query = query.Where(s => s.Status == status);

        int total = await query.CountAsync(ct);
        List<GameSession> rows = await query
            .OrderByDescending(s => s.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<GameSessionDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    // ── Internal ops — driven by the chat listener and the runner (same scope contract as the REST ops) ──

    /// <summary>
    /// Routes one matched chat message into the active session (D6): first-time chatters are held against the
    /// game's limits, staked (when the manifest demands a fee) and added as participants; the input then runs
    /// the game's <c>OnInputAsync</c> under the session gate. A refused joiner is told why in chat.
    /// <paramref name="broadcasterId"/> is the main channel; <paramref name="chatChannelId"/> is the chat the
    /// viewer typed in, when that is another one.
    /// </summary>
    public async Task HandleChatInputAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        string displayName,
        string message,
        CancellationToken ct = default,
        string? chatName = null,
        LiveGameInputMedia? media = null,
        int roleLevel = 0,
        Guid? chatChannelId = null
    )
    {
        Guid replyChannelId = chatChannelId ?? broadcasterId;
        if (
            !registry.TryGet(broadcasterId, out LiveGameSessionRuntime? runtime) || runtime.Terminal
        )
            return;
        if (runtime.Phase is not (LiveGamePhase.Lobby or LiveGamePhase.Running))
            return;

        string[] tokens = message.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return;
        LiveGameManifest manifest = runtime.Game.Manifest;
        string? keyword = manifest.InputKeywords.FirstOrDefault(k =>
            string.Equals(k, tokens[0], StringComparison.OrdinalIgnoreCase)
        );
        if (keyword is null)
            return;

        await runtime.Gate.WaitAsync(ct);
        try
        {
            if (
                runtime.Terminal
                || runtime.Phase is not (LiveGamePhase.Lobby or LiveGamePhase.Running)
            )
                return;
            GameSession? session = await db.GameSessions.FirstOrDefaultAsync(
                s => s.Id == runtime.SessionId,
                ct
            );
            if (session is null)
                return;

            LiveGameParticipant? player = runtime.Participants.FirstOrDefault(p =>
                p.UserId == viewerUserId
            );
            if (player is null)
            {
                if (manifest.MaxPlayers > 0 && runtime.Participants.Count >= manifest.MaxPlayers)
                    return;
                if (
                    !await MayJoinAsync(
                        broadcasterId,
                        new(runtime.GameConfigId, viewerUserId, roleLevel),
                        replyChannelId,
                        chatName ?? displayName,
                        ct
                    )
                )
                    return;

                Guid accountId = Guid.Empty;
                long stakeAmount = 0;
                if (manifest.RequiresEntryFee)
                {
                    stakeAmount = ResolveStake(tokens, runtime.Config);
                    Result<LiveGameStakeResult> staked = await games.StakeLiveGameEntryAsync(
                        broadcasterId,
                        new(runtime.SessionId, runtime.GameConfigId, viewerUserId, stakeAmount),
                        ct
                    );
                    if (staked.IsFailure)
                    {
                        await SayCannotJoinAsync(
                            replyChannelId,
                            chatName ?? displayName,
                            staked.ErrorMessage,
                            ct
                        );
                        return;
                    }
                    runtime.Stakes[viewerUserId] = staked.Value;
                    accountId = staked.Value.AccountId;
                }
                player = new(viewerUserId, accountId, displayName, stakeAmount);
                runtime.Participants.Add(player);
                runtime.Chats.Add(replyChannelId);
            }

            LiveGameTransition transition = await runtime.Game.OnInputAsync(
                BuildState(runtime),
                new(player, keyword, [.. tokens.Skip(1)], message, media),
                ct
            );
            bool maxReached =
                manifest.MaxPlayers > 0 && runtime.Participants.Count >= manifest.MaxPlayers;
            await ApplyTransitionAsync(
                runtime,
                session,
                maxReached ? transition with { Resolve = true } : transition,
                ct
            );
        }
        finally
        {
            runtime.Gate.Release();
        }
    }

    /// <summary>
    /// The runner's wall-clock entry: closes the lobby at <c>JoinClosesAt</c> (straight to resolution for
    /// tick-less games), and drives <c>OnTickAsync</c> at the manifest's interval.
    /// </summary>
    public async Task AdvanceClockAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        if (
            !registry.TryGet(broadcasterId, out LiveGameSessionRuntime? runtime) || runtime.Terminal
        )
            return;

        await runtime.Gate.WaitAsync(ct);
        try
        {
            if (runtime.Terminal)
                return;
            GameSession? session = await db.GameSessions.FirstOrDefaultAsync(
                s => s.Id == runtime.SessionId,
                ct
            );
            if (session is null)
                return;

            DateTime now = clock.GetUtcNow().UtcDateTime;
            LiveGameManifest manifest = runtime.Game.Manifest;

            if (runtime.Phase == LiveGamePhase.Lobby && now >= runtime.JoinClosesAt)
            {
                if (manifest.TickInterval is null)
                {
                    await ResolveAsync(runtime, session, ct);
                    return;
                }
                runtime.Phase = LiveGamePhase.Running;
                session.Status = GameSessionStatus.Running;
                await db.SaveChangesAsync(ct);
            }

            if (
                !runtime.Terminal
                && manifest.TickInterval is { } interval
                && runtime.NextTickAt is { } due
                && now >= due
            )
            {
                runtime.NextTickAt = now + interval;
                LiveGameTransition transition = await runtime.Game.OnTickAsync(
                    BuildState(runtime),
                    ct
                );
                await ApplyTransitionAsync(runtime, session, transition, ct);
            }
        }
        finally
        {
            runtime.Gate.Release();
        }
    }

    /// <summary>
    /// The runner's last resort (S006 part 3): after N consecutive tick failures a session can never
    /// self-resolve, so this force-cancels it — refunding every stake exactly like a host cancel — instead
    /// of leaving the round (and the viewers' entry fees) stuck forever.
    /// </summary>
    internal async Task ForceCancelStuckSessionAsync(
        Guid broadcasterId,
        Guid sessionId,
        CancellationToken ct
    )
    {
        if (
            !registry.TryGet(broadcasterId, out LiveGameSessionRuntime? runtime)
            || runtime.SessionId != sessionId
        )
            return;

        await runtime.Gate.WaitAsync(ct);
        try
        {
            if (runtime.Terminal)
                return;
            GameSession? session = await db.GameSessions.FirstOrDefaultAsync(
                s => s.Id == sessionId,
                ct
            );
            if (session is null)
                return;
            await CancelInternalAsync(runtime, session, "runner_stuck", ct);
        }
        finally
        {
            runtime.Gate.Release();
        }
    }

    // ── The engine ↔ game loop plumbing ──

    private async Task ApplyTransitionAsync(
        LiveGameSessionRuntime runtime,
        GameSession session,
        LiveGameTransition transition,
        CancellationToken ct
    )
    {
        session.StateJson = JsonConvert.SerializeObject(runtime.Data);
        session.ParticipantCount = runtime.Participants.Count;
        await db.SaveChangesAsync(ct);

        if (transition.PushOverlay)
            await PushFrameAsync(runtime, transition.OverlayPayload, ct);
        if (transition.Resolve)
            await ResolveAsync(runtime, session, ct);
    }

    private async Task ResolveAsync(
        LiveGameSessionRuntime runtime,
        GameSession session,
        CancellationToken ct
    )
    {
        runtime.Phase = LiveGamePhase.Resolving;
        session.Status = GameSessionStatus.Resolving;
        await db.SaveChangesAsync(ct);

        LiveGameManifest manifest = runtime.Game.Manifest;
        if (runtime.Participants.Count < manifest.MinPlayers)
        {
            await CancelInternalAsync(runtime, session, "min_players_unmet", ct);
            return;
        }

        LiveGameResolution resolution = await runtime.Game.OnResolveAsync(BuildState(runtime), ct);
        List<LiveGameSettlementAward> awards = [];
        foreach (LiveGameAward award in resolution.Awards)
        {
            runtime.Stakes.TryGetValue(award.UserId, out LiveGameStakeResult? stake);
            awards.Add(
                new(
                    award.UserId,
                    award.AccountId,
                    award.Stake,
                    award.Outcome,
                    award.Payout,
                    stake?.BetLedgerEntryId,
                    stake?.BetTenantPosition
                )
            );
        }

        Result<LiveGameSettlementResult> settled = await games.SettleLiveGameAsync(
            runtime.BroadcasterId,
            new(runtime.SessionId, runtime.GameConfigId, session.GameType, awards),
            ct
        );
        if (settled.IsFailure)
        {
            // A settle failure must never silently drop stakes: nobody was paid, so every entry fee is
            // still owed — cancel the round through the same refund path as any other cancel instead of
            // marking it Settled with money unaccounted for.
            logger.LogWarning(
                "Live game {SessionId} settlement failed: {Error} ({Code}) — cancelling and refunding",
                runtime.SessionId,
                settled.ErrorMessage,
                settled.ErrorCode
            );
            await CancelInternalAsync(runtime, session, "settlement_failed", ct);
            return;
        }

        int winnerCount = settled.Value.WinnerCount;
        long totalPaidOut = settled.Value.TotalPaidOut;
        List<string> winnerNames = WinnerNames(runtime.Participants, resolution.Awards);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        session.Status = GameSessionStatus.Settled;
        session.ResolvedAt = now;
        session.StateJson = JsonConvert.SerializeObject(runtime.Data);
        session.OutcomeJson = JsonConvert.SerializeObject(
            new Dictionary<string, object?>
            {
                ["participants"] = runtime.Participants.Count,
                ["winners"] = winnerCount,
                ["winnerNames"] = winnerNames,
                ["totalPaidOut"] = totalPaidOut,
            }
        );
        await db.SaveChangesAsync(ct);

        runtime.Terminal = true;
        registry.Remove(runtime.BroadcasterId, runtime.SessionId);

        await eventBus.PublishAsync(
            new LiveGameResolvedEvent
            {
                BroadcasterId = runtime.BroadcasterId,
                SessionId = runtime.SessionId,
                GameType = session.GameType,
                ParticipantCount = runtime.Participants.Count,
                WinnerCount = winnerCount,
                TotalPaidOut = totalPaidOut,
            },
            ct
        );
        await PushFrameAsync(runtime, resolution.FinalOverlayPayload, ct);
        // A self-started round repeats all stream long; a summary line after each one would flood the chat.
        if (manifest.AutoStartOnInput)
            return;
        await announcer.AnnounceSettledAsync(
            new(runtime.BroadcasterId, runtime.Chats),
            manifest,
            new(winnerCount, winnerNames, totalPaidOut),
            ct
        );
    }

    /// <summary>
    /// The display names of the round's winners. It goes by the outcome, not the payout: a hit in a free game
    /// pays nothing and still wins.
    /// </summary>
    private static List<string> WinnerNames(
        IReadOnlyList<LiveGameParticipant> participants,
        IReadOnlyList<LiveGameAward> awards
    )
    {
        HashSet<Guid> winners =
        [
            .. awards
                .Where(a => a.Outcome is GameOutcome.Win or GameOutcome.Jackpot)
                .Select(a => a.UserId),
        ];
        return [.. participants.Where(p => winners.Contains(p.UserId)).Select(p => p.DisplayName)];
    }

    private async Task CancelInternalAsync(
        LiveGameSessionRuntime runtime,
        GameSession session,
        string reason,
        CancellationToken ct
    )
    {
        await games.RefundLiveGameAsync(runtime.BroadcasterId, runtime.SessionId, ct);
        session.Status = GameSessionStatus.Cancelled;
        session.CancelReason = reason;
        session.ResolvedAt = clock.GetUtcNow().UtcDateTime;
        session.StateJson = JsonConvert.SerializeObject(runtime.Data);
        await db.SaveChangesAsync(ct);

        runtime.Terminal = true;
        registry.Remove(runtime.BroadcasterId, runtime.SessionId);
        await PublishCancelledAsync(session, reason, ct);
        await PushFrameAsync(
            runtime,
            new Dictionary<string, object?>
            {
                ["kind"] = "cancelled",
                ["cancelled"] = true,
                ["reason"] = reason,
            },
            ct
        );
        await announcer.AnnounceCancelledAsync(
            new(runtime.BroadcasterId, runtime.Chats),
            runtime.Game.Manifest,
            reason,
            ct
        );
    }

    private Task PublishCancelledAsync(GameSession session, string reason, CancellationToken ct) =>
        eventBus.PublishAsync(
            new LiveGameCancelledEvent
            {
                BroadcasterId = session.BroadcasterId,
                SessionId = session.Id,
                GameType = session.GameType,
                Reason = reason,
            },
            ct
        );

    /// <summary>
    /// Pushes one <c>game.&lt;phase&gt;</c> frame to the session's overlay widget — silently skipped when the
    /// channel has not installed the game's widget (the round still runs; only the overlay stays dark).
    /// </summary>
    private async Task PushFrameAsync(
        LiveGameSessionRuntime runtime,
        object? payload,
        CancellationToken ct
    )
    {
        string phase = runtime.Terminal switch
        {
            true => "resolved",
            false => runtime.Phase switch
            {
                LiveGamePhase.Lobby => "lobby",
                LiveGamePhase.Running => "running",
                _ => "resolved",
            },
        };
        string eventType = $"game.{phase}";
        frameStore.Record(
            runtime.BroadcasterId,
            runtime.SessionId,
            runtime.Game.GameKey,
            new(eventType, payload, clock.GetUtcNow()),
            runtime.Terminal
        );
        if (runtime.OverlayWidgetId is not { } widgetId)
            return;
        await overlay.SendWidgetEventAsync(runtime.BroadcasterId, widgetId, eventType, payload, ct);
    }

    private LiveGameState BuildState(LiveGameSessionRuntime runtime) =>
        new()
        {
            SessionId = runtime.SessionId,
            BroadcasterId = runtime.BroadcasterId,
            Config = runtime.Config,
            Participants = runtime.Participants,
            Phase = runtime.Phase,
            Data = runtime.Data,
            Random = new GameRandomAdapter(randomizer),
        };

    /// <summary>Whether the streamer's limits let this viewer in; a refused viewer is told why.</summary>
    private async Task<bool> MayJoinAsync(
        Guid broadcasterId,
        LiveGameJoinCheck check,
        Guid chatChannelId,
        string chatName,
        CancellationToken ct
    )
    {
        Result allowed = await games.CheckLiveGameJoinAsync(broadcasterId, check, ct);
        if (allowed.IsFailure)
            await SayCannotJoinAsync(chatChannelId, chatName, allowed.ErrorMessage, ct);
        return allowed.IsSuccess;
    }

    // A refused joiner must know why they are not in the round — silence reads as a swallowed message,
    // not a fair outcome.
    private Task SayCannotJoinAsync(
        Guid chatChannelId,
        string chatName,
        string? reason,
        CancellationToken ct
    ) => chat.SendMessageAsync(chatChannelId, $"@{chatName} you can't join — {reason}", ct);

    /// <summary>The first numeric token clamped to the config's bet bounds; absent → <c>MinBet</c> (floor 1).</summary>
    private static long ResolveStake(string[] tokens, GameConfigView config)
    {
        long min = config.MinBet ?? 1;
        long max = config.MaxBet ?? long.MaxValue;
        foreach (string token in tokens.Skip(1))
            if (long.TryParse(token, out long parsed))
                return Math.Clamp(parsed, min, max);
        return min;
    }

    private static GameConfigView ToConfigView(GameConfig config) =>
        new(
            config.MinBet,
            config.MaxBet,
            config.PayoutMultiplier,
            (config.ConfigJson is null) switch
            {
                true => null,
                false => JsonConvert.DeserializeObject<Dictionary<string, object?>>(
                    config.ConfigJson
                ),
            }
        );

    internal static GameSessionDto ToDto(GameSession s) =>
        new(
            s.Id,
            s.GameType,
            s.Status.ToString(),
            s.ParticipantCount,
            s.StartedAt,
            s.JoinClosesAt,
            s.ResolvedAt,
            ReadDocument(s.StateJson),
            ReadDocument(s.OutcomeJson)
        );

    // Read with System.Text.Json, which the API writes the response with: a Newtonsoft array inside the
    // dictionary would reach the dashboard as empty arrays.
    private static Dictionary<string, object?>? ReadDocument(string? json) =>
        (json is null) switch
        {
            true => null,
            false => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(json),
        };
}

/// <summary>The viewer whose join word may open a self-starting round, and the chat they typed it in.</summary>
internal sealed record LiveGameStarter(
    Guid UserId,
    int RoleLevel,
    string ChatName,
    Guid ChatChannelId
);
