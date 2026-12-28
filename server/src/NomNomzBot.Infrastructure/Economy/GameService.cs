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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Mini-games + fun-money gambling (economy.md §3.5). <see cref="PlayAsync"/> settles a play through the ledger:
/// the optional 18+ gate (only when <c>Requires18Plus</c>), the permission / bet-range / cooldown / per-stream
/// guards, the CSPRNG roll, and the bet/payout movements. The points and the play row are written together.
/// </summary>
public sealed class GameService(
    IApplicationDbContext db,
    ICurrencyAccountService accounts,
    IAgeConsentService ageConsent,
    IGameRandomizer randomizer,
    IEventBus eventBus,
    TimeProvider clock,
    ILiveGameCatalog liveGames
) : IGameService
{
    // The built-in game catalog — seeded lazily on first list call when the channel has no configs.
    // Each entry is (GameType, Category, WinChancePercent, HouseEdgePercent, PayoutMultiplier).
    private static readonly (
        string GameType,
        GameCategory Category,
        decimal? WinChance,
        decimal? HouseEdge,
        decimal? PayoutMultiplier
    )[] DefaultGames =
    [
        ("coinflip", GameCategory.Gambling, 50m, 5m, 1.9m),
        ("dice", GameCategory.Gambling, 50m, 5m, 1.9m),
        ("slots", GameCategory.Gambling, 30m, 20m, 2.5m),
        // Live overlay games (live-games.md §4.1/§4.2) — seeded disabled like every game; each reads its
        // own knobs from ConfigJson with in-code defaults. drop_game: payout = multiplier × stake inside
        // the win radius. raffle: pot-based single-winner draw (no multiplier).
        ("drop_game", GameCategory.Minigame, null, null, 2m),
        ("raffle", GameCategory.Gambling, null, null, null),
    ];

    // Heist and Crash were removed on 2026-11-26; a channel seeded before then still holds their config rows,
    // which are never listed again.
    private static readonly string[] RemovedGames = ["heist", "crash"];

    // Duel never had a chat command or odds, so it is no longer seeded. A row whose streamer gave it a win
    // chance and a payout still plays from a pipeline and stays listed; any other duel row is hidden.
    private const string DuelGame = "duel";

    private static readonly HashSet<string> EnabledOnSeed = ["drop_game"];

    // Safe baseline (limits-safety-baseline-then-tier): a GAMBLING game always has at least this per-user
    // cooldown, even if configured to 0 — otherwise a chat command that debits/credits the wallet is a
    // machine-gun (the "!coinflip spam" the owner hit). Rate limiting is measured in MINUTES, not seconds:
    // a 5-minute per-user floor the streamer can raise but never lower below. Minigames are not floored (no
    // economy loop to abuse). Enforced in PlayAsync and reported through ToDto so the dashboard shows the
    // value that is actually enforced. (Stored in the universal CooldownSeconds unit as minutes × 60.)
    private const int GamblingCooldownFloorMinutes = 5;
    private const int GamblingCooldownFloorSeconds = GamblingCooldownFloorMinutes * 60;

    /// <summary>The per-user cooldown actually enforced: the configured value for a minigame, or at least the
    /// gambling floor for a gambling game.</summary>
    private static int EffectiveCooldownSeconds(GameConfig game) =>
        (game.Category == GameCategory.Gambling) switch
        {
            true => Math.Max(game.CooldownSeconds, GamblingCooldownFloorSeconds),
            false => game.CooldownSeconds,
        };

    public async Task<Result<IReadOnlyList<GameConfigDto>>> ListGamesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<GameConfig> rows = await db
            .GameConfigs.Where(g =>
                g.BroadcasterId == broadcasterId
                && g.DeletedAt == null
                && !RemovedGames.Contains(g.GameType)
                && (
                    g.GameType != DuelGame
                    || (g.WinChancePercent != null && g.PayoutMultiplier != null)
                )
            )
            .OrderBy(g => g.GameType)
            .ToListAsync(ct);

        // A channel seeded before a game joined the catalog gets that game's row on its next list.
        // A deleted row counts as present: the streamer removed that game, so it never comes back by itself.
        List<string> known = await db
            .GameConfigs.Where(g => g.BroadcasterId == broadcasterId)
            .Select(g => g.GameType)
            .ToListAsync(ct);
        List<GameConfig> missing = SeedDefaultGames(broadcasterId, known.ToHashSet());
        if (missing.Count > 0)
        {
            db.GameConfigs.AddRange(missing);
            await db.SaveChangesAsync(ct);
            rows = [.. rows.Concat(missing).OrderBy(g => g.GameType)];
        }

        return Result.Success<IReadOnlyList<GameConfigDto>>([.. rows.Select(ToDto)]);
    }

    /// <summary>
    /// The catalog rows the channel does not have yet. Every game seeds disabled, except a game that only
    /// acts where the streamer placed its overlay widget (the drop game): placing the widget is the opt-in.
    /// </summary>
    private static List<GameConfig> SeedDefaultGames(
        Guid broadcasterId,
        IReadOnlySet<string> existing
    ) =>
        [
            .. DefaultGames
                .Where(g => !existing.Contains(g.GameType))
                .Select(g =>
                {
                    GameConfig game = new()
                    {
                        BroadcasterId = broadcasterId,
                        GameType = g.GameType,
                        IsEnabled = EnabledOnSeed.Contains(g.GameType),
                    };
                    ApplyDefaults(game, g);
                    return game;
                }),
        ];

    /// <summary>
    /// Writes one catalog entry's default settings onto a config — the single definition both the first-list
    /// seed and a reset use, so a reset can never restore something the seed would not have written.
    /// Leaves <see cref="GameConfig.IsEnabled"/> alone.
    /// </summary>
    private static void ApplyDefaults(
        GameConfig game,
        (
            string GameType,
            GameCategory Category,
            decimal? WinChance,
            decimal? HouseEdge,
            decimal? PayoutMultiplier
        ) defaults
    )
    {
        game.Category = defaults.Category;
        game.Requires18Plus = false;
        game.MinBet = null;
        game.MaxBet = null;
        game.WinChancePercent = defaults.WinChance;
        game.HouseEdgePercent = defaults.HouseEdge;
        game.PayoutMultiplier = defaults.PayoutMultiplier;
        // Gambling seeds at the safe floor (never 0); minigames need no cooldown.
        game.CooldownSeconds =
            defaults.Category == GameCategory.Gambling ? GamblingCooldownFloorSeconds : 0;
        game.MaxPlaysPerStream = null;
        game.Permission = GameConfigDefaults.Permission;
        game.ConfigJson = null;
    }

    /// <summary>The position of <paramref name="gameType"/> in the catalog, or -1 when it has none.</summary>
    private static int CatalogIndexOf(string gameType) =>
        Array.FindIndex(
            DefaultGames,
            g => string.Equals(g.GameType, gameType, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>The catalog win chance of <paramref name="gameType"/>; null for a game with none.</summary>
    internal static decimal? CatalogWinChance(string gameType)
    {
        int index = CatalogIndexOf(gameType);
        return index < 0 ? null : DefaultGames[index].WinChance;
    }

    /// <summary>The catalog payout multiplier of <paramref name="gameType"/>; null for a game with none.</summary>
    private static decimal? CatalogPayoutMultiplier(string gameType)
    {
        int index = CatalogIndexOf(gameType);
        return index < 0 ? null : DefaultGames[index].PayoutMultiplier;
    }

    public async Task<Result<GameConfigDto>> ResetGameAsync(
        Guid broadcasterId,
        string gameType,
        CancellationToken ct = default
    )
    {
        int index = CatalogIndexOf(gameType);
        if (index < 0)
            return Result.Failure<GameConfigDto>(
                $"'{gameType}' has no platform default to reset to.",
                "NOT_FOUND"
            );

        GameConfig? game = await db.GameConfigs.FirstOrDefaultAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.GameType == DefaultGames[index].GameType
                && g.DeletedAt == null,
            ct
        );
        if (game is null)
            return Result.Failure<GameConfigDto>(
                $"This channel has no '{gameType}' game.",
                "NOT_FOUND"
            );

        ApplyDefaults(game, DefaultGames[index]);
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(game));
    }

    public async Task<Result<GameConfigDto>> UpsertGameAsync(
        Guid broadcasterId,
        UpsertGameConfigRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.GameType))
            return Result.Failure<GameConfigDto>("Game type is required.", "VALIDATION_FAILED");
        if (!Enum.TryParse(request.Category, ignoreCase: true, out GameCategory category))
            return Result.Failure<GameConfigDto>(
                "Category must be minigame or gambling.",
                "VALIDATION_FAILED"
            );
        if (request is { MinBet: { } min, MaxBet: { } max } && min > max)
            return Result.Failure<GameConfigDto>(
                "MinBet cannot exceed MaxBet.",
                "VALIDATION_FAILED"
            );
        if (
            OutOfPercentRange(request.WinChancePercent)
            || OutOfPercentRange(request.HouseEdgePercent)
        )
            return Result.Failure<GameConfigDto>(
                "Win chance and house edge must be between 0 and 100.",
                "VALIDATION_FAILED"
            );
        if (request.PayoutMultiplier is < 0)
            return Result.Failure<GameConfigDto>(
                "Payout multiplier cannot be negative.",
                "VALIDATION_FAILED"
            );
        if (
            request
            is { MinBet: < 0 }
                or { MaxBet: < 0 }
                or { MaxPlaysPerStream: < 0 }
                or { CooldownSeconds: < 0 }
        )
            return Result.Failure<GameConfigDto>(
                "Bets, plays per stream and the cooldown cannot be negative.",
                "VALIDATION_FAILED"
            );

        string permission = string.IsNullOrWhiteSpace(request.Permission) switch
        {
            true => GameConfigDefaults.Permission,
            false => request.Permission,
        };
        if (PermissionLevelNames.ToLevelValue(permission) is null)
            return Errors
                .ValidationFailed(PermissionLevelNames.UnknownMessage(permission))
                .ToTyped<GameConfigDto>();

        GameConfig? game = await db.GameConfigs.FirstOrDefaultAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.GameType == request.GameType
                && g.DeletedAt == null,
            ct
        );
        Result settings = CheckSettings(game, request);
        if (settings.IsFailure)
            return Result.Failure<GameConfigDto>(settings.ErrorMessage, settings.ErrorCode);

        bool isNew = game is null;
        game ??= new() { BroadcasterId = broadcasterId, GameType = request.GameType };
        if (isNew)
            db.GameConfigs.Add(game);

        game.Category = category;
        // Gambling is TOS-sensitive: a NEW gambling game is created disabled; the streamer opts in via an update.
        game.IsEnabled = isNew && category == GameCategory.Gambling ? false : request.IsEnabled;
        game.Requires18Plus = request.Requires18Plus;
        game.MinBet = request.MinBet;
        game.MaxBet = request.MaxBet;
        game.HouseEdgePercent = request.HouseEdgePercent;
        // An empty win chance or payout takes the catalog's, or no play of the game could ever pay.
        game.WinChancePercent = request.WinChancePercent ?? CatalogWinChance(request.GameType);
        game.PayoutMultiplier =
            request.PayoutMultiplier ?? CatalogPayoutMultiplier(request.GameType);
        game.CooldownSeconds = request.CooldownSeconds;
        game.MaxPlaysPerStream = request.MaxPlaysPerStream;
        game.Permission = permission;
        game.ConfigJson = GameDocument.Write(request.Config);

        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(game));
    }

    public async Task<Result<GamePlayResultDto>> PlayAsync(
        Guid broadcasterId,
        PlayGameRequest request,
        CancellationToken ct = default
    )
    {
        GameConfig? game = await db.GameConfigs.FirstOrDefaultAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.Id == request.GameConfigId
                && g.DeletedAt == null,
            ct
        );
        if (game is null)
            return Result.Failure<GamePlayResultDto>("Game not found.", "NOT_FOUND");
        // A live game takes its entries through its own session; it has no win chance to roll here.
        if (liveGames.TryGet(game.GameType, out _))
            return Result.Failure<GamePlayResultDto>(
                $"'{game.GameType}' is a live game. Use the Start live game step to play it. No bet was taken.",
                "GAME_CANNOT_PAY"
            );
        if (!game.IsEnabled)
            return Result.Failure<GamePlayResultDto>("Game is disabled.", "GAMBLING_DISABLED");

        // The 18+ gate engages ONLY when the streamer turned it on (fun-money — not a compliance requirement).
        if (game.Requires18Plus)
        {
            Result<bool> granted = await ageConsent.HasGrantedAsync(
                broadcasterId,
                request.PlayerUserId,
                ct
            );
            if (granted.IsFailure)
                return Result.Failure<GamePlayResultDto>(granted.ErrorMessage, granted.ErrorCode);
            if (!granted.Value)
                return Result.Failure<GamePlayResultDto>(
                    "This game requires confirming you are 18 or older.",
                    "AGE_CONSENT_REQUIRED"
                );
        }

        Result role = CheckRole(game, request.RoleLevel);
        if (role.IsFailure)
            return Result.Failure<GamePlayResultDto>(role.ErrorMessage, role.ErrorCode);

        if (
            request.BetAmount <= 0
            || (game.MinBet is { } minBet && request.BetAmount < minBet)
            || (game.MaxBet is { } maxBet && request.BetAmount > maxBet)
        )
            return Result.Failure<GamePlayResultDto>(
                "Bet is outside the allowed range.",
                "BET_OUT_OF_RANGE"
            );

        decimal winChancePercent = game.WinChancePercent ?? CatalogWinChance(game.GameType) ?? 0m;
        decimal multiplier = game.PayoutMultiplier ?? CatalogPayoutMultiplier(game.GameType) ?? 0m;
        long winPayout = (long)Math.Round(request.BetAmount * (double)multiplier);
        if (winChancePercent <= 0 || winPayout <= 0)
            return Result.Failure<GamePlayResultDto>(
                $"'{game.GameType}' cannot pay a win on this bet. Set its win chance and payout multiplier. No bet was taken.",
                "GAME_CANNOT_PAY"
            );
        if (await WinPassesMaxBalanceAsync(broadcasterId, request, winPayout, ct))
            return Result.Failure<GamePlayResultDto>(
                "A win on this bet would pass the maximum balance. No bet was taken.",
                "MAX_BALANCE_EXCEEDED"
            );

        Result limits = await CheckPlayLimitsAsync(game, request.PlayerUserId, ct);
        if (limits.IsFailure)
            return Result.Failure<GamePlayResultDto>(limits.ErrorMessage, limits.ErrorCode);

        Result<SettledPlay> settled = await accounts.InOneStepAsync(
            token => BetRollAndRecordAsync(game, request, winChancePercent, winPayout, token),
            ct
        );
        if (settled.IsFailure)
            return Result.Failure<GamePlayResultDto>(settled.ErrorMessage, settled.ErrorCode);

        GamePlay play = settled.Value.Play;
        await PublishPlayedAsync(play, game.GameType, ct);
        return Result.Success(
            new GamePlayResultDto(
                play.Id,
                game.GameType,
                play.Outcome.ToString(),
                play.BetAmount,
                play.PayoutAmount,
                play.NetResult,
                settled.Value.BalanceAfter,
                Result: null
            )
        );
    }

    private sealed record SettledPlay(GamePlay Play, long BalanceAfter);

    /// <summary>
    /// The bet, the roll, the payout and the play row, inside one points step. The bet comes first: it locks the
    /// wallet, so the limits after it count every play made before this one.
    /// </summary>
    private async Task<Result<SettledPlay>> BetRollAndRecordAsync(
        GameConfig game,
        PlayGameRequest request,
        decimal winChancePercent,
        long winPayout,
        CancellationToken ct
    )
    {
        Result<CurrencyLedgerEntryDto> bet = await PostPlayEntryAsync(
            game,
            request.PlayerUserId,
            -request.BetAmount,
            CurrencyEntryType.SpendGame,
            returnedBet: null,
            ct
        );
        if (bet.IsFailure)
            return Result.Failure<SettledPlay>(bet.ErrorMessage, bet.ErrorCode);
        Result limits = await CheckPlayLimitsAsync(game, request.PlayerUserId, ct);
        if (limits.IsFailure)
            return Result.Failure<SettledPlay>(limits.ErrorMessage, limits.ErrorCode);

        GamePlay play = new()
        {
            BroadcasterId = game.BroadcasterId,
            GameConfigId = game.Id,
            PlayerAccountId = bet.Value.AccountId,
            PlayerUserId = request.PlayerUserId,
            BetAmount = request.BetAmount,
            Outcome = GameOutcome.Lose,
            NetResult = -request.BetAmount,
            BetLedgerEntryId = bet.Value.Id,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        long balanceAfter = bet.Value.BalanceAfter;
        if (randomizer.NextUnitInterval() < (double)winChancePercent / 100.0)
        {
            Result<CurrencyLedgerEntryDto> paid = await PayWinOrReturnBetAsync(
                game,
                play,
                winPayout,
                bet.Value,
                ct
            );
            if (paid.IsFailure)
                return Result.Failure<SettledPlay>(
                    "The win could not be paid. The bet was not taken.",
                    "PAYOUT_FAILED"
                );
            play.PayoutLedgerEntryId = paid.Value.Id;
            balanceAfter = paid.Value.BalanceAfter;
        }

        db.GamePlays.Add(play);
        await db.SaveChangesAsync(ct);
        return Result.Success(new SettledPlay(play, balanceAfter));
    }

    /// <summary>Pays the win. When the ledger refuses it, the play is off and the bet goes back.</summary>
    private async Task<Result<CurrencyLedgerEntryDto>> PayWinOrReturnBetAsync(
        GameConfig game,
        GamePlay play,
        long winPayout,
        CurrencyLedgerEntryDto bet,
        CancellationToken ct
    )
    {
        Result<CurrencyLedgerEntryDto> win = await PostPlayEntryAsync(
            game,
            play.PlayerUserId,
            winPayout,
            CurrencyEntryType.EarnGame,
            returnedBet: null,
            ct
        );
        if (win.IsSuccess)
        {
            play.Outcome = GameOutcome.Win;
            play.PayoutAmount = winPayout;
            play.NetResult = winPayout - play.BetAmount;
            return win;
        }

        play.Outcome = GameOutcome.Push;
        play.NetResult = 0;
        return await PostPlayEntryAsync(
            game,
            play.PlayerUserId,
            play.BetAmount,
            CurrencyEntryType.RefundGame,
            returnedBet: bet,
            ct
        );
    }

    private Task<Result<CurrencyLedgerEntryDto>> PostPlayEntryAsync(
        GameConfig game,
        Guid playerUserId,
        long amount,
        CurrencyEntryType entryType,
        CurrencyLedgerEntryDto? returnedBet,
        CancellationToken ct
    ) =>
        accounts.PostLedgerEntryAsync(
            game.BroadcasterId,
            new(
                playerUserId,
                amount,
                entryType.ToString(),
                nameof(CurrencyLedgerSourceType.GameConfig),
                game.Id,
                EventId: null,
                Reason: returnedBet is null ? null : "Game payout failed",
                ActorUserId: null,
                IdempotencyKey: null,
                RelatedEntryId: returnedBet?.TenantPosition
            ),
            ct
        );

    /// <summary>
    /// True when the wallet could not hold a win on this bet: the ledger refuses such a credit, so the player
    /// would only ever lose. A viewer without a wallet starts with the starting balance. A bet above the
    /// balance is left to the debit, which refuses it with its own reason.
    /// </summary>
    private async Task<bool> WinPassesMaxBalanceAsync(
        Guid broadcasterId,
        PlayGameRequest request,
        long winPayout,
        CancellationToken ct
    )
    {
        CurrencyConfig? config = await db.CurrencyConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        if (config?.MaxBalance is not { } maxBalance)
            return false;

        long? wallet = await db
            .CurrencyAccounts.Where(a =>
                a.BroadcasterId == broadcasterId && a.ViewerUserId == request.PlayerUserId
            )
            .Select(a => (long?)a.Balance)
            .FirstOrDefaultAsync(ct);
        long afterBet = (wallet ?? config.StartingBalance) - request.BetAmount;
        return afterBet >= 0 && afterBet + winPayout > maxBalance;
    }

    public async Task<Result<PagedList<GamePlayDto>>> GetGameHistoryAsync(
        Guid broadcasterId,
        GameHistoryFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<GamePlay> query = db.GamePlays.Where(p => p.BroadcasterId == broadcasterId);
        if (filter.GameConfigId is { } configId)
            query = query.Where(p => p.GameConfigId == configId);
        if (filter.PlayerUserId is { } player)
            query = query.Where(p => p.PlayerUserId == player);
        if (
            filter.Outcome is not null
            && Enum.TryParse(filter.Outcome, ignoreCase: true, out GameOutcome outcome)
        )
            query = query.Where(p => p.Outcome == outcome);

        int total = await query.CountAsync(ct);
        List<GamePlay> rows = await query
            .OrderByDescending(p => p.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<GamePlayDto>(
                [.. rows.Select(ToHistoryDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    // ── Live games delta (live-games.md §3.3) — stake / settle / refund, all reconstructible from the
    // ledger via SourceType=LiveGame + SourceId=sessionId ──

    public async Task<Result> CheckLiveGameJoinAsync(
        Guid broadcasterId,
        LiveGameJoinCheck check,
        CancellationToken ct = default
    )
    {
        GameConfig? game = await db.GameConfigs.FirstOrDefaultAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.Id == check.GameConfigId
                && g.DeletedAt == null,
            ct
        );
        if (game is null)
            return Result.Failure("Game not found.", "NOT_FOUND");
        if (!game.IsEnabled)
            return Result.Failure("Game is disabled.", "GAMBLING_DISABLED");

        Result role = CheckRole(game, check.RoleLevel);
        if (role.IsFailure)
            return role;
        return await CheckPlayLimitsAsync(game, check.ViewerUserId, ct);
    }

    // A role the bot does not know refuses everyone: guessing "Everyone" would open the game to all.
    private static Result CheckRole(GameConfig game, int roleLevel)
    {
        int? requiredLevel = PermissionLevelNames.ToLevelValue(game.Permission);
        return (requiredLevel is null || roleLevel < requiredLevel) switch
        {
            true => Result.Failure("Insufficient role to play this game.", "FORBIDDEN"),
            false => Result.Success(),
        };
    }

    /// <summary>The per-viewer limits on recorded plays: the cooldown, then the plays per stream.</summary>
    private async Task<Result> CheckPlayLimitsAsync(
        GameConfig game,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        int cooldownSeconds = EffectiveCooldownSeconds(game);
        if (cooldownSeconds > 0)
        {
            DateTime cutoff = clock.GetUtcNow().UtcDateTime.AddSeconds(-cooldownSeconds);
            bool onCooldown = await db.GamePlays.AnyAsync(
                p =>
                    p.BroadcasterId == game.BroadcasterId
                    && p.GameConfigId == game.Id
                    && p.PlayerUserId == viewerUserId
                    && p.CreatedAt > cutoff,
                ct
            );
            if (onCooldown)
                return Result.Failure("Game is on cooldown.", "ON_COOLDOWN");
        }

        if (game.MaxPlaysPerStream is not { } maxPlays)
            return Result.Success();
        DateTime? streamStart = await EconomyStreamWindow.CurrentStreamStartAsync(
            db,
            game.BroadcasterId,
            ct
        );
        if (streamStart is not { } since)
            return Result.Success();
        int played = await db.GamePlays.CountAsync(
            p =>
                p.BroadcasterId == game.BroadcasterId
                && p.GameConfigId == game.Id
                && p.PlayerUserId == viewerUserId
                && p.CreatedAt >= since,
            ct
        );
        return (played >= maxPlays) switch
        {
            true => Result.Failure(
                "Per-stream play limit reached for this game.",
                "PER_STREAM_LIMIT"
            ),
            false => Result.Success(),
        };
    }

    public async Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(
        Guid broadcasterId,
        LiveGameStakeCommand command,
        CancellationToken ct = default
    )
    {
        if (command.Stake <= 0)
            return Result.Failure<LiveGameStakeResult>(
                "Stake must be positive.",
                "VALIDATION_FAILED"
            );

        GameConfig? game = await db.GameConfigs.FirstOrDefaultAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.Id == command.GameConfigId
                && g.DeletedAt == null,
            ct
        );
        if (game is null)
            return Result.Failure<LiveGameStakeResult>("Game not found.", "NOT_FOUND");
        if (!game.IsEnabled)
            return Result.Failure<LiveGameStakeResult>("Game is disabled.", "GAMBLING_DISABLED");

        // The same optional 18+ gate as PlayAsync (D8) — a gambling live game inherits it unchanged.
        if (game.Requires18Plus)
        {
            Result<bool> granted = await ageConsent.HasGrantedAsync(
                broadcasterId,
                command.ViewerUserId,
                ct
            );
            if (granted.IsFailure)
                return Result.Failure<LiveGameStakeResult>(granted.ErrorMessage, granted.ErrorCode);
            if (!granted.Value)
                return Result.Failure<LiveGameStakeResult>(
                    "This game requires confirming you are 18 or older.",
                    "AGE_CONSENT_REQUIRED"
                );
        }

        Result<CurrencyLedgerEntryDto> debit = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                command.ViewerUserId,
                -command.Stake,
                nameof(CurrencyEntryType.SpendGame),
                nameof(CurrencyLedgerSourceType.LiveGame),
                command.SessionId,
                EventId: null,
                Reason: $"Live game entry: {game.GameType}",
                ActorUserId: null,
                IdempotencyKey: null
            ),
            ct
        );
        if (debit.IsFailure)
            return Result.Failure<LiveGameStakeResult>(debit.ErrorMessage, debit.ErrorCode);

        return Result.Success(
            new LiveGameStakeResult(
                debit.Value.AccountId,
                debit.Value.Id,
                debit.Value.TenantPosition,
                debit.Value.BalanceAfter
            )
        );
    }

    public async Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(
        Guid broadcasterId,
        LiveGameSettlement settlement,
        CancellationToken ct = default
    )
    {
        if (settlement.Awards.Count == 0)
            return Result.Success(new LiveGameSettlementResult(0, 0, 0));

        // Idempotence: a participant with a GamePlay row for this session is already settled — a crashed
        // settlement re-runs exactly-once per award instead of double-paying.
        List<Guid> settledUsers = await db
            .GamePlays.Where(p =>
                p.BroadcasterId == broadcasterId && p.GameSessionId == settlement.SessionId
            )
            .Select(p => p.PlayerUserId)
            .ToListAsync(ct);
        HashSet<Guid> alreadySettled = [.. settledUsers];

        DateTime now = clock.GetUtcNow().UtcDateTime;
        int settled = 0;
        int winners = 0;
        long totalPaidOut = 0;

        foreach (LiveGameSettlementAward award in settlement.Awards)
        {
            if (alreadySettled.Contains(award.ViewerUserId))
                continue;

            Result<GamePlay> recorded = await accounts.InOneStepAsync(
                token => PayAndRecordAwardAsync(broadcasterId, settlement, award, now, token),
                ct
            );
            // A frozen/failed winner stays UN-settled (no GamePlay row) — their stake remains
            // refundable and a settlement retry can pay them once the account thaws.
            if (recorded.IsFailure)
                continue;

            alreadySettled.Add(award.ViewerUserId);
            settled++;
            if (award.Payout > 0)
            {
                winners++;
                totalPaidOut += award.Payout;
            }
            await PublishPlayedAsync(recorded.Value, settlement.GameType, ct);
        }

        return Result.Success(new LiveGameSettlementResult(settled, winners, totalPaidOut));
    }

    /// <summary>
    /// The payout and the play row of one award, inside one points step. The payout comes first: it locks the
    /// wallet, so the check after it sees the row of another settlement that paid this award.
    /// </summary>
    private async Task<Result<GamePlay>> PayAndRecordAwardAsync(
        Guid broadcasterId,
        LiveGameSettlement settlement,
        LiveGameSettlementAward award,
        DateTime now,
        CancellationToken ct
    )
    {
        long? payoutEntryId = null;
        Guid playerAccountId = award.AccountId;
        if (award.Payout > 0)
        {
            Result<CurrencyLedgerEntryDto> credit = await accounts.PostLedgerEntryAsync(
                broadcasterId,
                new(
                    award.ViewerUserId,
                    award.Payout,
                    nameof(CurrencyEntryType.EarnGame),
                    nameof(CurrencyLedgerSourceType.LiveGame),
                    settlement.SessionId,
                    EventId: null,
                    Reason: $"Live game payout: {settlement.GameType}",
                    ActorUserId: null,
                    IdempotencyKey: null,
                    RelatedEntryId: award.BetTenantPosition
                ),
                ct
            );
            if (credit.IsFailure)
                return Result.Failure<GamePlay>(credit.ErrorMessage, credit.ErrorCode);
            payoutEntryId = credit.Value.Id;
            // Feeless joiners carry no account id (no stake was posted) — the payout credit
            // just resolved/created it.
            if (playerAccountId == Guid.Empty)
                playerAccountId = credit.Value.AccountId;
        }

        bool paidBefore = await db.GamePlays.AnyAsync(
            earlier =>
                earlier.BroadcasterId == broadcasterId
                && earlier.GameSessionId == settlement.SessionId
                && earlier.PlayerUserId == award.ViewerUserId,
            ct
        );
        if (paidBefore)
            return Result.Failure<GamePlay>("Already settled.", "ALREADY_RECORDED");

        GamePlay play = new()
        {
            BroadcasterId = broadcasterId,
            GameConfigId = settlement.GameConfigId,
            GameSessionId = settlement.SessionId,
            PlayerAccountId = playerAccountId,
            PlayerUserId = award.ViewerUserId,
            BetAmount = award.Stake,
            Outcome = award.Outcome,
            PayoutAmount = award.Payout,
            NetResult = award.Payout - award.Stake,
            BetLedgerEntryId = award.BetLedgerEntryId,
            PayoutLedgerEntryId = payoutEntryId,
            CreatedAt = now,
        };
        db.GamePlays.Add(play);
        await db.SaveChangesAsync(ct);
        return Result.Success(play);
    }

    private Task PublishPlayedAsync(GamePlay play, string gameType, CancellationToken ct) =>
        eventBus.PublishAsync(
            new GamePlayedEvent
            {
                BroadcasterId = play.BroadcasterId,
                GamePlayId = play.Id,
                GameConfigId = play.GameConfigId,
                GameType = gameType,
                PlayerUserId = play.PlayerUserId,
                BetAmount = play.BetAmount,
                Outcome = play.Outcome.ToString(),
                PayoutAmount = play.PayoutAmount,
                NetResult = play.NetResult,
            },
            ct
        );

    public async Task<Result> RefundLiveGameAsync(
        Guid broadcasterId,
        Guid sessionId,
        CancellationToken ct = default
    )
    {
        List<CurrencyLedgerEntry> sessionEntries = await db
            .CurrencyLedgerEntries.Where(e =>
                e.BroadcasterId == broadcasterId
                && e.SourceType == CurrencyLedgerSourceType.LiveGame
                && e.SourceId == sessionId
            )
            .ToListAsync(ct);

        HashSet<long> refundedPositions =
        [
            .. sessionEntries
                .Where(e => e.EntryType == CurrencyEntryType.RefundGame)
                .Select(e => e.RelatedEntryId ?? 0),
        ];
        HashSet<Guid> settledUsers =
        [
            .. await db
                .GamePlays.Where(p =>
                    p.BroadcasterId == broadcasterId && p.GameSessionId == sessionId
                )
                .Select(p => p.PlayerUserId)
                .ToListAsync(ct),
        ];

        foreach (
            CurrencyLedgerEntry stake in sessionEntries.Where(e =>
                e.EntryType == CurrencyEntryType.SpendGame
                && !refundedPositions.Contains(e.TenantPosition)
                && !settledUsers.Contains(e.ViewerUserId)
            )
        )
        {
            // A failed refund (write conflict) is skipped, not fatal — the stake stays un-reversed in the
            // ledger and a later idempotent re-run picks it up.
            await accounts.PostLedgerEntryAsync(
                broadcasterId,
                new(
                    stake.ViewerUserId,
                    -stake.Amount,
                    nameof(CurrencyEntryType.RefundGame),
                    nameof(CurrencyLedgerSourceType.LiveGame),
                    sessionId,
                    EventId: null,
                    Reason: "Live game refund",
                    ActorUserId: null,
                    IdempotencyKey: null,
                    RelatedEntryId: stake.TenantPosition
                ),
                ct
            );
        }

        return Result.Success();
    }

    private static bool OutOfPercentRange(decimal? value) => value is < 0 or > 100;

    private GameConfigDto ToDto(GameConfig g) =>
        new(
            g.Id,
            g.GameType,
            g.Category.ToString(),
            g.IsEnabled,
            g.Requires18Plus,
            g.MinBet,
            g.MaxBet,
            g.HouseEdgePercent,
            g.WinChancePercent,
            g.PayoutMultiplier,
            // Report the ENFORCED cooldown (gambling is floored) so the dashboard never shows a value below
            // what the bot actually applies.
            EffectiveCooldownSeconds(g),
            // The floor the category enforces; the category never lifts it (economy.md section 9).
            (g.Category == GameCategory.Gambling) switch
            {
                true => GamblingCooldownFloorSeconds,
                false => 0,
            },
            g.MaxPlaysPerStream,
            g.Permission,
            GameDocument.Read(g.ConfigJson),
            [
                .. SettingsOf(g.GameType)
                    .Select(setting => new GameSettingDto(
                        setting.Key,
                        setting.Minimum,
                        setting.Maximum,
                        setting.Default,
                        setting.IsSeconds
                    )),
            ]
        );

    /// <summary>What the game reads from its settings document; nothing for a game that is not a live game.</summary>
    private IReadOnlyList<LiveGameSetting> SettingsOf(string gameType)
    {
        if (!liveGames.TryGet(gameType, out ILiveGame? game))
            return [];
        return LiveGameSettings.For(game.Manifest);
    }

    /// <summary>
    /// Holds every setting the game reads to its limits. A value that is already stored passes, so a row from
    /// before these limits can still be switched on and off.
    /// </summary>
    private Result CheckSettings(GameConfig? stored, UpsertGameConfigRequest request)
    {
        if (request.Config is null)
            return Result.Success();

        Dictionary<string, object?>? before = GameDocument.Read(stored?.ConfigJson);
        foreach (LiveGameSetting setting in SettingsOf(request.GameType))
        {
            object? sent = request.Config.GetValueOrDefault(setting.Key);
            string? sentText = Convert.ToString(sent, CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(sentText))
                continue;
            object? kept = before?.GetValueOrDefault(setting.Key);
            if (sentText == Convert.ToString(kept, CultureInfo.InvariantCulture))
                continue;
            if (
                LiveGameSettings.NumberOf(request.Config, setting.Key) is not { } value
                || !setting.Accepts(value)
            )
                return Result.Failure(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"'{setting.Key}' must be {(setting.IsSeconds ? "a whole number" : "a number")} from {setting.Minimum} to {setting.Maximum}."
                    ),
                    "VALIDATION_FAILED"
                );
        }

        return Result.Success();
    }

    private static GamePlayDto ToHistoryDto(GamePlay p) =>
        new(
            p.Id,
            p.GameConfigId,
            p.PlayerUserId,
            p.BetAmount,
            p.Outcome.ToString(),
            p.PayoutAmount,
            p.NetResult,
            p.CreatedAt
        );
}
