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

using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Giveaways.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Giveaways;

/// <summary>
/// <see cref="IGiveawayService"/> (giveaways.md §3.1/§4). Entry enforces eligibility + the unique-entry
/// dedupe + the <c>spend_giveaway</c> cost debit and computes sub-luck tickets from the viewer's
/// community standing; the draw picks distinct winners with a CSPRNG over the ticket-weighted pool
/// (never the broadcaster; mods iff excluded) inside one <c>IUnitOfWork</c> transaction and fulfills per
/// prize mode — currency through the ledger, pipeline enqueued per winner, codes claimed + whispered by
/// <see cref="IGiveawayFulfillment"/>. Winner history is append-only; a re-roll marks + replaces, never
/// rewrites. Eligibility is evaluated ONLY against truthful local data (standing level, sub flag, watch
/// minutes, Twitch account age via Helix) — a filter this build cannot verify (<c>require_follower</c>)
/// is rejected at configuration time, never silently ignored.
/// </summary>
public sealed class GiveawayService : IGiveawayService
{
    private static readonly TimeSpan ActiveViewerWindow = TimeSpan.FromMinutes(30);

    private readonly IApplicationDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEventBus _bus;
    private readonly ICurrencyAccountService _accounts;
    private readonly IGiveawayFulfillment _fulfillment;
    private readonly IAgeConsentService _ageConsent;
    private readonly TimeProvider _clock;
    private readonly ILogger<GiveawayService> _logger;
    private readonly ITwitchUsersApi? _users;

    public GiveawayService(
        IApplicationDbContext db,
        IUnitOfWork unitOfWork,
        IEventBus bus,
        ICurrencyAccountService accounts,
        IGiveawayFulfillment fulfillment,
        IAgeConsentService ageConsent,
        TimeProvider clock,
        ILogger<GiveawayService> logger,
        ITwitchUsersApi? users = null
    )
    {
        _users = users;
        _db = db;
        _unitOfWork = unitOfWork;
        _bus = bus;
        _accounts = accounts;
        _fulfillment = fulfillment;
        _ageConsent = ageConsent;
        _clock = clock;
        _logger = logger;
    }

    // ── CRUD ────────────────────────────────────────────────────────────────

    public async Task<Result<GiveawayDto>> CreateAsync(
        Guid broadcasterId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    )
    {
        Result validation = Validate(request);
        if (validation.IsFailure)
            return Result.Failure<GiveawayDto>(validation.ErrorMessage!, validation.ErrorCode);

        Result pipelineOk = await _db.EnsurePipelineInChannelAsync(
            broadcasterId,
            request.PrizePipelineId,
            ct
        );
        if (pipelineOk.IsFailure)
            return pipelineOk.ToTyped<GiveawayDto>();

        Result targetOk = await BindingTargetBinder.ValidateAsync(
            _db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<GiveawayDto>();

        Giveaway giveaway = new() { BroadcasterId = broadcasterId };
        Apply(giveaway, request);
        await _db.Giveaways.AddAsync(giveaway, ct);
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, giveaway.Id, "created", ct);
        return Result.Success(ToDto(giveaway, entryCount: 0));
    }

    public async Task<Result<GiveawayDto>> UpdateAsync(
        Guid broadcasterId,
        Guid giveawayId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<GiveawayDto>("Giveaway not found.", "NOT_FOUND");
        if (giveaway.Status is not (GiveawayStatus.Draft or GiveawayStatus.Closed))
            return Result.Failure<GiveawayDto>(
                "Only a draft or closed giveaway can be edited.",
                "VALIDATION_FAILED"
            );

        Result validation = Validate(request);
        if (validation.IsFailure)
            return Result.Failure<GiveawayDto>(validation.ErrorMessage!, validation.ErrorCode);

        Result pipelineOk = await _db.EnsurePipelineInChannelAsync(
            broadcasterId,
            request.PrizePipelineId,
            ct
        );
        if (pipelineOk.IsFailure)
            return pipelineOk.ToTyped<GiveawayDto>();

        Result targetOk = await BindingTargetBinder.ValidateAsync(
            _db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<GiveawayDto>();

        Apply(giveaway, request);
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, giveawayId, "updated", ct);
        return Result.Success(ToDto(giveaway, await CountEntriesAsync(giveawayId, ct)));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure("Giveaway not found.", "NOT_FOUND");

        giveaway.DeletedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, giveawayId, "deleted", ct);
        return Result.Success();
    }

    public async Task<Result<PagedList<GiveawayDto>>> ListAsync(
        Guid broadcasterId,
        GiveawayFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<Giveaway> query = _db
            .Giveaways.AsNoTracking()
            .Where(g => g.BroadcasterId == broadcasterId);
        query = filter.Status switch
        {
            { } status => query.Where(g => g.Status == status),
            _ => query.Where(g => g.Status != GiveawayStatus.Archived),
        };
        query = query.OrderByDescending(g => g.Id);

        int total = await query.CountAsync(ct);
        List<Giveaway> rows = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<Guid> ids = [.. rows.Select(g => g.Id)];
        Dictionary<Guid, int> counts = await _db
            .GiveawayEntries.Where(e => ids.Contains(e.GiveawayId))
            .GroupBy(e => e.GiveawayId)
            .Select(g => new { g.Key, Count = g.Sum(e => e.EntryCount) })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        List<GiveawayDto> dtos = [.. rows.Select(g => ToDto(g, counts.GetValueOrDefault(g.Id)))];
        return Result.Success(
            new PagedList<GiveawayDto>(dtos, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<GiveawayDto>> GetAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        return (giveaway is null) switch
        {
            true => Result.Failure<GiveawayDto>("Giveaway not found.", "NOT_FOUND"),
            false => Result.Success(ToDto(giveaway, await CountEntriesAsync(giveawayId, ct))),
        };
    }

    // ── Lifecycle ───────────────────────────────────────────────────────────

    public async Task<Result<GiveawayDto>> OpenAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<GiveawayDto>("Giveaway not found.", "NOT_FOUND");
        if (giveaway.Status is not (GiveawayStatus.Draft or GiveawayStatus.Closed))
            return Result.Failure<GiveawayDto>(
                "Only a draft or closed giveaway can be opened.",
                "VALIDATION_FAILED"
            );

        // D2: one active (open, or closed-but-undrawn) giveaway per channel — clear keyword, no contention.
        bool anotherActive = await _db.Giveaways.AnyAsync(
            g =>
                g.BroadcasterId == broadcasterId
                && g.Id != giveawayId
                && (g.Status == GiveawayStatus.Open || g.Status == GiveawayStatus.Closed),
            ct
        );
        if (anotherActive)
            return Result.Failure<GiveawayDto>(
                "Another giveaway is already active — draw or delete it first.",
                "GIVEAWAY_ALREADY_ACTIVE"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        giveaway.Status = GiveawayStatus.Open;
        giveaway.OpenedAt = now;
        // A close time in the past would close the reopened giveaway again at once.
        if (giveaway.ScheduledCloseAt <= now)
            giveaway.ScheduledCloseAt = null;
        await _db.SaveChangesAsync(ct);

        await _bus.PublishAsync(
            new GiveawayOpenedEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                GiveawayId = giveaway.Id,
                EntryMode = giveaway.EntryMode,
                Keyword = giveaway.Keyword,
            },
            ct
        );
        await PublishChangedAsync(broadcasterId, giveawayId, "opened", ct);
        return Result.Success(ToDto(giveaway, await CountEntriesAsync(giveawayId, ct)));
    }

    public async Task<Result<GiveawayDto>> CloseAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<GiveawayDto>("Giveaway not found.", "NOT_FOUND");
        if (giveaway.Status != GiveawayStatus.Open)
            return Result.Failure<GiveawayDto>(
                "Only an open giveaway can be closed.",
                "VALIDATION_FAILED"
            );

        giveaway.Status = GiveawayStatus.Closed;
        giveaway.ClosesAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, giveawayId, "closed", ct);
        return Result.Success(ToDto(giveaway, await CountEntriesAsync(giveawayId, ct)));
    }

    // ── Entry ───────────────────────────────────────────────────────────────

    public async Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        CancellationToken ct = default
    )
    {
        if (await _db.MainAccountOfAsync(viewerUserId, ct) is not { } account)
            return Result.Failure<GiveawayEntryDto>("The viewer is not known here.", "NOT_FOUND");

        return await EnterAsync(
            broadcasterId,
            giveawayId,
            viewerUserId,
            new(account.Platform, account.Id),
            ct
        );
    }

    public async Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        EntrantAccount account,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<GiveawayEntryDto>("Giveaway not found.", "NOT_FOUND");
        if (giveaway.Status != GiveawayStatus.Open)
            return Result.Failure<GiveawayEntryDto>(
                "The giveaway is not open for entries.",
                "GIVEAWAY_NOT_OPEN"
            );

        ChannelCommunityStanding? standing = await _db
            .ChannelCommunityStandings.AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.BroadcasterId == broadcasterId && s.UserId == viewerUserId,
                ct
            );

        bool ignored = await IgnoredAccounts(broadcasterId)
            .AnyAsync(s => s.Provider == account.Provider && s.UserId == account.UserId, ct);
        Result allowed = await CheckRulesAsync(giveaway, viewerUserId, ignored, standing, ct);
        if (allowed.IsFailure)
            return Result.Failure<GiveawayEntryDto>(allowed.ErrorMessage, allowed.ErrorCode);

        (string viewerTwitchId, string viewerDisplayName) = await _db
            .Users.Where(u => u.Id == viewerUserId)
            .Select(u => new ValueTuple<string, string>(
                u.TwitchUserId ?? string.Empty,
                u.DisplayName
            ))
            .FirstOrDefaultAsync(ct);

        Result<GiveawayEntry> entered = await _accounts.InOneStepAsync(
            token =>
                PayAndEnterAsync(
                    giveawayId,
                    () =>
                        new()
                        {
                            BroadcasterId = broadcasterId,
                            GiveawayId = giveawayId,
                            ViewerUserId = viewerUserId,
                            ViewerTwitchUserId = viewerTwitchId,
                            Provider = account.Provider,
                            ProviderUserId = account.UserId,
                            EnteredAt = _clock.GetUtcNow().UtcDateTime,
                        },
                    standing,
                    token
                ),
            ct
        );
        if (entered.IsFailure)
            return Result.Failure<GiveawayEntryDto>(entered.ErrorMessage, entered.ErrorCode);

        GiveawayEntry entry = entered.Value;
        // A next entry changes the stored row directly, so no copy of it may stay behind on the context.
        if (_db is DbContext context)
            context.Entry(entry).State = EntityState.Detached;
        await PublishChangedAsync(broadcasterId, giveawayId, "entered", ct);

        return Result.Success(
            new GiveawayEntryDto(
                entry.Id,
                giveawayId,
                viewerUserId,
                viewerDisplayName,
                entry.TicketCount,
                entry.EnteredAt
            )
        );
    }

    /// <summary>
    /// The debit and the entry, inside one points step. The giveaway row is taken first, as in the draw, so an
    /// entry never lands after the close and the limit sees every entry made before this one.
    /// </summary>
    private async Task<Result<GiveawayEntry>> PayAndEnterAsync(
        Guid giveawayId,
        Func<GiveawayEntry> newEntry,
        ChannelCommunityStanding? standing,
        CancellationToken ct
    )
    {
        int taken = await _db
            .Giveaways.Where(g => g.Id == giveawayId && g.Status == GiveawayStatus.Open)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, GiveawayStatus.Open), ct);
        if (taken == 0)
            return Result.Failure<GiveawayEntry>(
                "The giveaway is not open for entries.",
                "GIVEAWAY_NOT_OPEN"
            );

        Giveaway giveaway = await _db
            .Giveaways.AsNoTracking()
            .FirstAsync(g => g.Id == giveawayId, ct);
        // One row per viewer (unique key); each extra entry bumps EntryCount up to MaxEntriesPerUser.
        GiveawayEntry entry = newEntry();
        GiveawayEntry? held = await _db
            .GiveawayEntries.AsNoTracking()
            .FirstOrDefaultAsync(
                e => e.GiveawayId == giveawayId && e.ViewerUserId == entry.ViewerUserId,
                ct
            );
        int maxEntries = Math.Max(1, giveaway.MaxEntriesPerUser);
        if (held is not null && held.EntryCount >= maxEntries)
            return AlreadyEntered(maxEntries);

        Result<long?> paid = await PayForEntryAsync(giveaway, entry.ViewerUserId, held, ct);
        if (paid.IsFailure)
            return Result.Failure<GiveawayEntry>(paid.ErrorMessage, paid.ErrorCode);

        int tickets = ComputeTickets(giveaway.WeightingJson, standing);
        if (held is not null)
            return Result.Success(await AddToEntryAsync(held, tickets, ct));

        entry.TicketCount = tickets;
        entry.EntryCostLedgerEntryId = paid.Value;
        _db.GiveawayEntries.Add(entry);
        await _db.SaveChangesAsync(ct);
        return Result.Success(entry);
    }

    private static Result<GiveawayEntry> AlreadyEntered(int maxEntries) =>
        Result.Failure<GiveawayEntry>(
            (maxEntries == 1) switch
            {
                true => "You have already entered this giveaway.",
                false =>
                    $"You have already used all {maxEntries} of your entries in this giveaway.",
            },
            "ALREADY_ENTERED"
        );

    /// <summary>Takes the price of one entry. The value is the ledger entry, or null for a free giveaway.</summary>
    private async Task<Result<long?>> PayForEntryAsync(
        Giveaway giveaway,
        Guid viewerUserId,
        GiveawayEntry? held,
        CancellationToken ct
    )
    {
        if (giveaway.EntryCost is not > 0)
            return Result.Success<long?>(null);

        Result<CurrencyLedgerEntryDto> debit = await _accounts.PostLedgerEntryAsync(
            giveaway.BroadcasterId,
            new(
                viewerUserId,
                -giveaway.EntryCost.Value,
                nameof(CurrencyEntryType.SpendGiveaway),
                nameof(CurrencyLedgerSourceType.Giveaway),
                SourceId: giveaway.Id,
                EventId: null,
                Reason: $"Giveaway entry: {giveaway.Title}",
                ActorUserId: null,
                IdempotencyKey: held switch
                {
                    null => $"giveaway-entry:{giveaway.Id}:{viewerUserId}",
                    _ => $"giveaway-entry:{giveaway.Id}:{viewerUserId}:{held.EntryCount + 1}",
                }
            ),
            ct
        );
        return debit.IsSuccess switch
        {
            true => Result.Success<long?>(debit.Value.Id),
            false => Result.Failure<long?>(debit.ErrorMessage, debit.ErrorCode),
        };
    }

    private async Task<GiveawayEntry> AddToEntryAsync(
        GiveawayEntry held,
        int tickets,
        CancellationToken ct
    )
    {
        held.EntryCount++;
        held.TicketCount += tickets;
        await _db
            .GiveawayEntries.Where(e => e.Id == held.Id)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(e => e.EntryCount, held.EntryCount)
                        .SetProperty(e => e.TicketCount, held.TicketCount),
                ct
            );
        return held;
    }

    public async Task<Result<PagedList<GiveawayEntryDto>>> GetEntriesAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<GiveawayEntry> query = _db
            .GiveawayEntries.AsNoTracking()
            .Where(e => e.BroadcasterId == broadcasterId && e.GiveawayId == giveawayId)
            .OrderByDescending(e => e.Id);

        int total = await query.CountAsync(ct);
        List<GiveawayEntry> rows = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<GiveawayEntryDto>(
                await ToEntryDtosAsync(rows, ct),
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    // ── Draw / redraw / winners ─────────────────────────────────────────────

    public async Task<Result<IReadOnlyList<GiveawayWinnerDto>>> DrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<IReadOnlyList<GiveawayWinnerDto>>(
                "Giveaway not found.",
                "NOT_FOUND"
            );
        if (giveaway.Status is not (GiveawayStatus.Open or GiveawayStatus.Closed))
            return Result.Failure<IReadOnlyList<GiveawayWinnerDto>>(
                "The giveaway has already been drawn.",
                "VALIDATION_FAILED"
            );

        List<WeightedCandidate> pool = await BuildCandidatePoolAsync(
            giveaway,
            excludeUserIds: [],
            ct
        );
        if (pool.Count == 0)
            return Result.Failure<IReadOnlyList<GiveawayWinnerDto>>(
                "No eligible entries to draw from.",
                "NO_ENTRIES"
            );

        int winnerTarget = Math.Min(giveaway.WinnerCount, pool.Count);

        // Retriable unit (Npgsql's retrying strategy rejects a bare Begin/Commit). A retry re-draws from
        // the pool — different winners, but only after a rolled-back attempt that nobody observed: prizes
        // are sent and the GiveawayDrawnEvent is published only after this commits.
        Result<List<GiveawayWinner>> draw = await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                // The status written here is the lock: of two draws at once only one finds the giveaway
                // still undrawn.
                int taken = await _db
                    .Giveaways.Where(g =>
                        g.Id == giveawayId
                        && (g.Status == GiveawayStatus.Open || g.Status == GiveawayStatus.Closed)
                    )
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(g => g.Status, GiveawayStatus.Drawn),
                        token
                    );
                if (taken == 0)
                    return Result.Failure<List<GiveawayWinner>>(
                        "The giveaway has already been drawn.",
                        "VALIDATION_FAILED"
                    );

                List<GiveawayWinner> drawn = [];
                List<WeightedCandidate> remaining = [.. pool];
                for (int i = 0; i < winnerTarget; i++)
                {
                    WeightedCandidate picked = PickWeighted(remaining);
                    remaining.Remove(picked);

                    GiveawayWinner winner = new()
                    {
                        BroadcasterId = broadcasterId,
                        GiveawayId = giveawayId,
                        ViewerUserId = picked.UserId,
                        ViewerTwitchUserId = picked.TwitchUserId,
                        Provider = picked.Provider,
                        ProviderUserId = picked.ProviderUserId,
                        DrawnAt = _clock.GetUtcNow().UtcDateTime,
                        Status = (giveaway.ClaimWindowMinutes is null) switch
                        {
                            true => GiveawayWinnerStatus.Claimed,
                            false => GiveawayWinnerStatus.Drawn,
                        },
                    };
                    await _db.GiveawayWinners.AddAsync(winner, token);
                    drawn.Add(winner);
                }
                await _db.SaveChangesAsync(token);

                foreach (GiveawayWinner winner in drawn)
                {
                    Result reserved = await _fulfillment.ReserveAsync(giveaway, winner, token);
                    if (reserved.IsFailure)
                        return Result.Failure<List<GiveawayWinner>>(
                            reserved.ErrorMessage,
                            reserved.ErrorCode
                        );
                }

                giveaway.Status = GiveawayStatus.Drawn;
                giveaway.DrawnAt = _clock.GetUtcNow().UtcDateTime;
                await _db.SaveChangesAsync(token);
                return Result.Success(drawn);
            },
            ct,
            result => result.IsSuccess
        );
        if (draw.IsFailure)
            return Result.Failure<IReadOnlyList<GiveawayWinnerDto>>(
                draw.ErrorMessage,
                draw.ErrorCode
            );
        List<GiveawayWinner> winners = draw.Value;
        await DeliverPrizesAsync(giveaway, winners);

        int entryCount = await CountEntriesAsync(giveawayId, ct);
        await _bus.PublishAsync(
            new GiveawayDrawnEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                GiveawayId = giveawayId,
                WinnerUserIds = [.. winners.Select(w => w.ViewerUserId)],
                EntryCount = entryCount,
                PrizeMode = giveaway.PrizeMode,
            },
            ct
        );
        await PublishChangedAsync(broadcasterId, giveawayId, "drawn", ct);

        // Fewer codes than winners is flagged loudly, never silently dropped (§4 CODE_POOL_EXHAUSTED).
        if (
            giveaway.PrizeMode == GiveawayPrizeMode.CodePool
            && winners.Any(w => w.AssignedCodeId is null)
        )
            return Result.Failure<IReadOnlyList<GiveawayWinnerDto>>(
                "The code pool ran out before every winner got a code — the un-coded winners are flagged in winner history.",
                "CODE_POOL_EXHAUSTED"
            );

        return Result.Success(await ToWinnerDtosAsync(winners, ct));
    }

    public async Task<Result<GiveawayWinnerDto>> RedrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid winnerId,
        CancellationToken ct = default
    )
    {
        Giveaway? giveaway = await FindAsync(broadcasterId, giveawayId, ct);
        if (giveaway is null)
            return Result.Failure<GiveawayWinnerDto>("Giveaway not found.", "NOT_FOUND");

        GiveawayWinner? target = await _db.GiveawayWinners.FirstOrDefaultAsync(
            w => w.Id == winnerId && w.GiveawayId == giveawayId,
            ct
        );
        if (target is null)
            return Result.Failure<GiveawayWinnerDto>("Winner not found.", "NOT_FOUND");
        if (target.Status == GiveawayWinnerStatus.Redrawn)
            return Result.Failure<GiveawayWinnerDto>(
                "This winner has already been replaced.",
                "VALIDATION_FAILED"
            );

        // Exclude EVERY prior winner (any status) so a replacement can never be a repeat.
        List<Guid> priorWinnerIds = await _db
            .GiveawayWinners.Where(w => w.GiveawayId == giveawayId)
            .Select(w => w.ViewerUserId)
            .ToListAsync(ct);

        List<WeightedCandidate> pool = await BuildCandidatePoolAsync(giveaway, priorWinnerIds, ct);
        if (pool.Count == 0)
            return Result.Failure<GiveawayWinnerDto>(
                "No eligible entries left to redraw from.",
                "NO_ENTRIES"
            );

        Result<GiveawayWinner> redraw = await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                // As in the draw: of two redraws of one winner at once only one gets to replace them.
                int taken = await _db
                    .GiveawayWinners.Where(w =>
                        w.Id == winnerId && w.Status != GiveawayWinnerStatus.Redrawn
                    )
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(w => w.Status, GiveawayWinnerStatus.Redrawn),
                        token
                    );
                if (taken == 0)
                    return Result.Failure<GiveawayWinner>(
                        "This winner has already been replaced.",
                        "VALIDATION_FAILED"
                    );
                target.Status = GiveawayWinnerStatus.Redrawn;

                WeightedCandidate picked = PickWeighted(pool);
                GiveawayWinner drawn = new()
                {
                    BroadcasterId = broadcasterId,
                    GiveawayId = giveawayId,
                    ViewerUserId = picked.UserId,
                    ViewerTwitchUserId = picked.TwitchUserId,
                    Provider = picked.Provider,
                    ProviderUserId = picked.ProviderUserId,
                    DrawnAt = _clock.GetUtcNow().UtcDateTime,
                    Status = (giveaway.ClaimWindowMinutes is null) switch
                    {
                        true => GiveawayWinnerStatus.Claimed,
                        false => GiveawayWinnerStatus.Drawn,
                    },
                    IsRedraw = true,
                };
                await _db.GiveawayWinners.AddAsync(drawn, token);
                await _db.SaveChangesAsync(token);

                Result reserved = await _fulfillment.ReserveAsync(giveaway, drawn, token);
                if (reserved.IsFailure)
                    return Result.Failure<GiveawayWinner>(
                        reserved.ErrorMessage,
                        reserved.ErrorCode
                    );
                await _db.SaveChangesAsync(token);
                return Result.Success(drawn);
            },
            ct,
            result => result.IsSuccess
        );
        if (redraw.IsFailure)
            return Result.Failure<GiveawayWinnerDto>(redraw.ErrorMessage, redraw.ErrorCode);
        GiveawayWinner replacement = redraw.Value;
        await DeliverPrizesAsync(giveaway, [replacement]);

        await PublishChangedAsync(broadcasterId, giveawayId, "redrawn", ct);
        return Result.Success((await ToWinnerDtosAsync([replacement], ct))[0]);
    }

    // The winners are committed: a caller who hangs up now must not stop their prizes, and one failed
    // send must not stop the next winner's. Saved per winner, so a restart keeps what was delivered.
    private async Task DeliverPrizesAsync(Giveaway giveaway, IReadOnlyList<GiveawayWinner> winners)
    {
        foreach (GiveawayWinner winner in winners)
        {
            try
            {
                await _fulfillment.DeliverAsync(giveaway, winner, CancellationToken.None);
                await _db.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Giveaway {GiveawayId} prize delivery failed for winner {WinnerId}",
                    giveaway.Id,
                    winner.Id
                );
            }
        }
    }

    public async Task<Result<PagedList<GiveawayWinnerDto>>> GetWinnersAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<GiveawayWinner> query = _db
            .GiveawayWinners.AsNoTracking()
            .Where(w => w.BroadcasterId == broadcasterId && w.GiveawayId == giveawayId)
            .OrderByDescending(w => w.Id);

        int total = await query.CountAsync(ct);
        List<GiveawayWinner> rows = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<GiveawayWinnerDto>(
                await ToWinnerDtosAsync(rows, ct),
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    // ── Candidates, eligibility, weighting ──────────────────────────────────

    private sealed record WeightedCandidate(
        Guid UserId,
        string TwitchUserId,
        int Tickets,
        string Provider,
        string? ProviderUserId
    );

    /// <summary>Everyone who can win now. The rules are checked again here, because a viewer can change
    /// after the entry, and an active viewer never entered at all.</summary>
    private async Task<List<WeightedCandidate>> BuildCandidatePoolAsync(
        Giveaway giveaway,
        IReadOnlyList<Guid> excludeUserIds,
        CancellationToken ct
    )
    {
        Guid ownerUserId = await _db
            .Channels.Where(c => c.Id == giveaway.BroadcasterId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(ct);
        Dictionary<Guid, ChannelCommunityStanding> standings = await _db
            .ChannelCommunityStandings.AsNoTracking()
            .Where(s => s.BroadcasterId == giveaway.BroadcasterId)
            .ToDictionaryAsync(s => s.UserId, ct);

        HashSet<Guid> excluded = [.. excludeUserIds, ownerUserId];
        if (giveaway.ExcludeModerators)
            excluded.UnionWith(
                standings
                    .Values.Where(s => s.Standing == CommunityStanding.Moderator)
                    .Select(s => s.UserId)
            );

        List<WeightedCandidate> candidates = (
            giveaway.EntryMode == GiveawayEntryMode.Keyword
        ) switch
        {
            true => await EnteredCandidatesAsync(giveaway.Id, ct),
            false => await ActiveCandidatesAsync(giveaway, standings, ct),
        };

        HashSet<EntrantAccount> ignoredAccounts =
        [
            .. await IgnoredAccounts(giveaway.BroadcasterId)
                .Select(s => new EntrantAccount(s.Provider, s.UserId))
                .ToListAsync(ct),
        ];

        List<WeightedCandidate> pool = [];
        HashSet<Guid> pooled = [];
        foreach (
            WeightedCandidate candidate in candidates.Where(candidate =>
                candidate.Tickets > 0 && !excluded.Contains(candidate.UserId)
            )
        )
        {
            // A viewer who chatted from two accounts is listed twice and wins at most once.
            if (pooled.Contains(candidate.UserId))
                continue;

            EntrantAccount account = new(
                candidate.Provider,
                candidate.ProviderUserId ?? candidate.TwitchUserId
            );
            Result allowed = await CheckRulesAsync(
                giveaway,
                candidate.UserId,
                ignoredAccounts.Contains(account),
                standings.GetValueOrDefault(candidate.UserId),
                ct
            );
            if (allowed.IsFailure)
                continue;

            pooled.Add(candidate.UserId);
            pool.Add(candidate);
        }
        return pool;
    }

    private Task<List<WeightedCandidate>> EnteredCandidatesAsync(
        Guid giveawayId,
        CancellationToken ct
    ) =>
        _db
            .GiveawayEntries.AsNoTracking()
            .Where(e => e.GiveawayId == giveawayId)
            .Select(e => new WeightedCandidate(
                e.ViewerUserId,
                e.ViewerTwitchUserId,
                e.TicketCount,
                e.Provider,
                e.ProviderUserId
            ))
            .ToListAsync(ct);

    /// <summary>One candidate per account that chatted within the window in any chat of the streamer, Twitch
    /// accounts first, resolved to our user through <see cref="UserIdentity"/>.</summary>
    private async Task<List<WeightedCandidate>> ActiveCandidatesAsync(
        Giveaway giveaway,
        IReadOnlyDictionary<Guid, ChannelCommunityStanding> standings,
        CancellationToken ct
    )
    {
        DateTime since = _clock.GetUtcNow().UtcDateTime - ActiveViewerWindow;
        List<Guid> channelIds = await ConfigOwner.ChannelsRunningAsync(
            _db,
            giveaway.BroadcasterId,
            ct
        );
        // The tenant filter hides the streamer's other channels, so the channels are named here instead.
        var chatterKeys = await _db
            .ChatMessages.IgnoreQueryFilters()
            .AsNoTracking()
            .WrittenByPeople()
            .Where(m =>
                channelIds.Contains(m.BroadcasterId) && m.DeletedAt == null && m.CreatedAt >= since
            )
            .Select(m => new { m.Provider, m.UserId })
            .Distinct()
            .ToListAsync(ct);

        List<UserIdentity> identities = [];
        foreach (var chatters in chatterKeys.GroupBy(k => k.Provider))
        {
            List<string> providerUserIds = [.. chatters.Select(k => k.UserId)];
            identities.AddRange(
                await _db
                    .UserIdentities.AsNoTracking()
                    .Where(i =>
                        i.Provider == chatters.Key && providerUserIds.Contains(i.ProviderUserId)
                    )
                    .ToListAsync(ct)
            );
        }

        return
        [
            .. identities
                .OrderByDescending(i => i.Provider == AuthEnums.Platform.Twitch)
                .Select(i => new WeightedCandidate(
                    i.UserId,
                    i.ProviderUserId,
                    ComputeTickets(giveaway.WeightingJson, standings.GetValueOrDefault(i.UserId)),
                    i.Provider,
                    i.ProviderUserId
                )),
        ];
    }

    /// <summary>Any moderation standing shuts an account out; it counts per platform account, not per person.</summary>
    private IQueryable<ChannelModerationStanding> IgnoredAccounts(Guid broadcasterId) =>
        _db.ChannelModerationStandings.AsNoTracking().Where(s => s.BroadcasterId == broadcasterId);

    /// <summary>
    /// The one gate for an entry and for a draw: the streamer's eligibility rules, the accounts the bot
    /// ignores, and the 18+ consent. A consent that cannot be read counts as no consent.
    /// </summary>
    private async Task<Result> CheckRulesAsync(
        Giveaway giveaway,
        Guid viewerUserId,
        bool ignored,
        ChannelCommunityStanding? standing,
        CancellationToken ct
    )
    {
        Result eligible = await CheckEligibilityAsync(
            giveaway.BroadcasterId,
            viewerUserId,
            standing,
            giveaway.EligibilityJson,
            ct
        );
        if (eligible.IsFailure)
            return eligible;

        if (ignored)
            return Result.Failure("The bot ignores this viewer in this channel.", "NOT_ELIGIBLE");

        if (!giveaway.Requires18Plus)
            return Result.Success();

        Result<bool> granted = await _ageConsent.HasGrantedAsync(
            giveaway.BroadcasterId,
            viewerUserId,
            ct
        );
        if (granted.IsFailure)
            return Result.Failure(granted.ErrorMessage, granted.ErrorCode);
        return granted.Value switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "This giveaway requires confirming you are 18 or older.",
                "AGE_CONSENT_REQUIRED"
            ),
        };
    }

    /// <summary>CSPRNG pick over the cumulative ticket weights — auditable fairness (D4).</summary>
    private static WeightedCandidate PickWeighted(IReadOnlyList<WeightedCandidate> pool)
    {
        long totalTickets = pool.Sum(c => (long)c.Tickets);
        long roll = RandomNumberGenerator.GetInt32(0, (int)Math.Min(totalTickets, int.MaxValue));
        long cumulative = 0;
        foreach (WeightedCandidate candidate in pool)
        {
            cumulative += candidate.Tickets;
            if (roll < cumulative)
                return candidate;
        }
        return pool[^1];
    }

    private sealed class EligibilityConfig
    {
        [JsonProperty("require_sub")]
        public bool RequireSub { get; set; }

        [JsonProperty("require_follower")]
        public bool RequireFollower { get; set; }

        [JsonProperty("min_standing_level")]
        public int? MinStandingLevel { get; set; }

        [JsonProperty("min_watch_minutes")]
        public int? MinWatchMinutes { get; set; }

        [JsonProperty("min_account_age_days")]
        public int? MinAccountAgeDays { get; set; }
    }

    private async Task<Result> CheckEligibilityAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        ChannelCommunityStanding? standing,
        string? eligibilityJson,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(eligibilityJson))
            return Result.Success(); // D3: empty = everyone.

        EligibilityConfig? config;
        try
        {
            config = JsonConvert.DeserializeObject<EligibilityConfig>(eligibilityJson);
        }
        catch (JsonException)
        {
            return Result.Failure(
                "The giveaway's eligibility config is invalid.",
                "VALIDATION_FAILED"
            );
        }
        if (config is null)
            return Result.Success();

        if (
            config.RequireSub
            && standing?.Standing
                is not CommunityStanding.Subscriber
                    and not CommunityStanding.Vip
                    and not CommunityStanding.Artist
                    and not CommunityStanding.Moderator
        )
            return Result.Failure("This giveaway is subscribers-only.", "NOT_ELIGIBLE");

        if (config.MinStandingLevel is { } minLevel && (standing?.LevelValue ?? 0) < minLevel)
            return Result.Failure(
                "Your community standing is below this giveaway's floor.",
                "NOT_ELIGIBLE"
            );

        if (config.MinWatchMinutes is { } minWatch)
        {
            TimeSpan watched = await WatchedAsync(broadcasterId, viewerUserId, ct);
            if ((long)watched.TotalMinutes < minWatch)
                return Result.Failure(
                    "You have not watched this channel long enough for this giveaway.",
                    "NOT_ELIGIBLE"
                );
        }

        if (config.MinAccountAgeDays is { } minAge)
        {
            // The Twitch account date, never the bot's own row date (User.CreatedAt).
            User? viewer = await _db.Users.FirstOrDefaultAsync(u => u.Id == viewerUserId, ct);
            DateTime? accountCreatedAt = (viewer is not null && _users is not null) switch
            {
                true => await UserProfileHydrationService.AccountCreatedAtAsync(
                    viewer,
                    _users,
                    _db,
                    ct
                ),
                false => viewer?.AccountCreatedAt,
            };
            if (
                accountCreatedAt is null
                || (_clock.GetUtcNow().UtcDateTime - accountCreatedAt.Value).TotalDays < minAge
            )
                return Result.Failure("Your account is too new for this giveaway.", "NOT_ELIGIBLE");
        }

        return Result.Success();
    }

    /// <summary>
    /// The viewer's presence per day (first to last seen), summed over all days: every account they linked, on
    /// every channel of the streamer. Watching on two platforms at once counts once. Unknown viewers have none.
    /// </summary>
    private async Task<TimeSpan> WatchedAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        List<EntrantAccount> accounts = await _db
            .UserIdentities.AsNoTracking()
            .Where(i => i.UserId == viewerUserId)
            .Select(i => new EntrantAccount(i.Provider, i.ProviderUserId))
            .ToListAsync(ct);
        string? twitchId = await TwitchIdOfAsync(viewerUserId, ct);
        if (twitchId is not null)
            accounts.Add(new(AuthEnums.Platform.Twitch, twitchId));

        List<string> chatterHashes =
        [
            .. accounts
                .Select(account => ChatterIdentityHash.Compute(account.Provider, account.UserId))
                .Distinct(),
        ];
        List<Guid> channelIds = await ConfigOwner.ChannelsRunningAsync(_db, broadcasterId, ct);
        // The tenant filter hides the streamer's other channels, so the channels are named here instead.
        var days = await _db
            .ChannelChatterDays.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(d =>
                channelIds.Contains(d.BroadcasterId) && chatterHashes.Contains(d.ChatterHash)
            )
            .Select(d => new
            {
                d.ActivityDate,
                d.FirstSeenAt,
                d.LastSeenAt,
            })
            .ToListAsync(ct);

        return TimeSpan.FromSeconds(
            days.GroupBy(d => d.ActivityDate)
                .Sum(day =>
                    Math.Max(
                        (day.Max(d => d.LastSeenAt) - day.Min(d => d.FirstSeenAt)).TotalSeconds,
                        0
                    )
                )
        );
    }

    private sealed class WeightingConfig
    {
        [JsonProperty("sub_t1")]
        public int SubT1 { get; set; } = 1;

        [JsonProperty("sub_t2")]
        public int SubT2 { get; set; } = 1;

        [JsonProperty("sub_t3")]
        public int SubT3 { get; set; } = 1;

        [JsonProperty("vip")]
        public int Vip { get; set; } = 1;
    }

    /// <summary>Sub-luck tickets (D4): the viewer's best applicable multiplier; 1 when unweighted.</summary>
    internal static int ComputeTickets(string? weightingJson, ChannelCommunityStanding? standing)
    {
        if (string.IsNullOrWhiteSpace(weightingJson) || standing is null)
            return 1;

        WeightingConfig? config;
        try
        {
            config = JsonConvert.DeserializeObject<WeightingConfig>(weightingJson);
        }
        catch (JsonException)
        {
            return 1;
        }
        if (config is null)
            return 1;

        int tickets = 1;
        if (
            standing.Standing
            is CommunityStanding.Subscriber
                or CommunityStanding.Vip
                or CommunityStanding.Artist
                or CommunityStanding.Moderator
        )
            tickets = Math.Max(
                tickets,
                standing.SubTier switch
                {
                    "3000" => config.SubT3,
                    "2000" => config.SubT2,
                    _ => config.SubT1,
                }
            );
        if (
            standing.Standing
            is CommunityStanding.Vip
                or CommunityStanding.Artist
                or CommunityStanding.Moderator
        )
            tickets = Math.Max(tickets, config.Vip);
        return Math.Max(tickets, 1);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Result Validate(UpsertGiveawayRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return Result.Failure("A title is required.", "VALIDATION_FAILED");
        if (request.EntryMode is not (GiveawayEntryMode.Keyword or GiveawayEntryMode.ActiveViewers))
            return Result.Failure("Unknown entry mode.", "VALIDATION_FAILED");
        if (
            request.EntryMode == GiveawayEntryMode.Keyword
            && string.IsNullOrWhiteSpace(request.Keyword)
        )
            return Result.Failure("Keyword mode requires a keyword.", "VALIDATION_FAILED");
        if (request.WinnerCount < 1)
            return Result.Failure("WinnerCount must be at least 1.", "VALIDATION_FAILED");
        if (
            request.PrizeMode
            is not (
                GiveawayPrizeMode.Announce
                or GiveawayPrizeMode.Currency
                or GiveawayPrizeMode.Pipeline
                or GiveawayPrizeMode.CodePool
            )
        )
            return Result.Failure("Unknown prize mode.", "VALIDATION_FAILED");
        if (
            request is
            {
                PrizeMode: GiveawayPrizeMode.Currency,
                PrizeCurrencyAmount: not > 0,
                PrizeFromPot: false
            }
        )
            return Result.Failure(
                "Currency mode needs a prize amount or the pot flag.",
                "VALIDATION_FAILED"
            );
        if (
            request is
            {
                PrizeMode: GiveawayPrizeMode.Pipeline,
                PrizePipelineId: null,
                Target: not { Kind: BindingTargetKind.Command or BindingTargetKind.Action },
            }
        )
            return Result.Failure("Pipeline mode needs a pipeline.", "VALIDATION_FAILED");
        if (request is { PrizeMode: GiveawayPrizeMode.CodePool, PrizeCodePoolId: null })
            return Result.Failure("Code-pool mode needs a code pool.", "VALIDATION_FAILED");

        // Value-out gate (D5, same rule as economy.md §3.5 / live-games.md D8): a code_pool prize has
        // real-world value, so charging entry for a chance at it is gambling. Refuse unless the broadcaster
        // explicitly turned the 18+ gate on for this giveaway — free code_pool giveaways stay ungated.
        if (
            request is
            { PrizeMode: GiveawayPrizeMode.CodePool, EntryCost: > 0, Requires18Plus: false }
        )
            return Result.Failure(
                "A paid code-pool giveaway has real-world value — turn on the 18+ gate or make entry free.",
                "VALUE_OUT_PAID_ENTRY"
            );

        if (
            request.ScheduledCloseAt is { } scheduled
            && scheduled <= _clock.GetUtcNow().UtcDateTime
        )
            return Result.Failure(
                "The scheduled close time must be in the future.",
                "VALIDATION_FAILED"
            );

        // require_follower cannot be verified truthfully yet (no follower standing and no single-user
        // Helix follow check in the client) — reject loudly instead of silently ignoring it.
        if (
            !string.IsNullOrWhiteSpace(request.EligibilityJson)
            && request.EligibilityJson.Contains(
                "require_follower",
                StringComparison.OrdinalIgnoreCase
            )
            && request.EligibilityJson.Contains("true", StringComparison.OrdinalIgnoreCase)
        )
            return Result.Failure(
                "The follower requirement is not supported yet — remove require_follower.",
                "VALIDATION_FAILED"
            );

        return Result.Success();
    }

    private static void Apply(Giveaway giveaway, UpsertGiveawayRequest request)
    {
        giveaway.Title = request.Title;
        giveaway.EntryMode = request.EntryMode;
        giveaway.Keyword = request.Keyword?.Trim();
        giveaway.EntryCost = request.EntryCost;
        giveaway.MaxEntriesPerUser = request.MaxEntriesPerUser;
        giveaway.EligibilityJson = request.EligibilityJson;
        giveaway.WeightingJson = request.WeightingJson;
        giveaway.WinnerCount = request.WinnerCount;
        giveaway.ExcludeModerators = request.ExcludeModerators;
        giveaway.ClaimWindowMinutes = request.ClaimWindowMinutes;
        giveaway.PrizeMode = request.PrizeMode;
        giveaway.PrizeCurrencyAmount = request.PrizeCurrencyAmount;
        giveaway.PrizeFromPot = request.PrizeFromPot;
        giveaway.PrizePipelineId = request.PrizePipelineId;
        BindingTargetBinder.ApplyTo(giveaway, request.Target, giveaway.PrizePipelineId);
        giveaway.PrizeCodePoolId = request.PrizeCodePoolId;
        giveaway.Requires18Plus = request.Requires18Plus;
        giveaway.ScheduledCloseAt = request.ScheduledCloseAt;
    }

    private Task PublishChangedAsync(
        Guid broadcasterId,
        Guid giveawayId,
        string change,
        CancellationToken ct
    ) =>
        _bus.PublishAsync(
            new GiveawayChangedEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                GiveawayId = giveawayId,
                Change = change,
            },
            ct
        );

    private Task<Giveaway?> FindAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct) =>
        _db.Giveaways.FirstOrDefaultAsync(
            g => g.Id == giveawayId && g.BroadcasterId == broadcasterId,
            ct
        );

    private Task<string?> TwitchIdOfAsync(Guid viewerUserId, CancellationToken ct) =>
        _db
            .Users.AsNoTracking()
            .Where(u => u.Id == viewerUserId)
            .Select(u => u.TwitchUserId)
            .FirstOrDefaultAsync(ct);

    private Task<int> CountEntriesAsync(Guid giveawayId, CancellationToken ct) =>
        _db.GiveawayEntries.Where(e => e.GiveawayId == giveawayId).SumAsync(e => e.EntryCount, ct);

    private async Task<IReadOnlyList<GiveawayEntryDto>> ToEntryDtosAsync(
        IReadOnlyList<GiveawayEntry> entries,
        CancellationToken ct
    )
    {
        List<Guid> userIds = [.. entries.Select(e => e.ViewerUserId).Distinct()];
        Dictionary<Guid, string> names = await _db
            .Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        return
        [
            .. entries.Select(e => new GiveawayEntryDto(
                e.Id,
                e.GiveawayId,
                e.ViewerUserId,
                names.GetValueOrDefault(e.ViewerUserId, "unknown"),
                e.TicketCount,
                e.EnteredAt
            )),
        ];
    }

    private async Task<IReadOnlyList<GiveawayWinnerDto>> ToWinnerDtosAsync(
        IReadOnlyList<GiveawayWinner> winners,
        CancellationToken ct
    )
    {
        List<Guid> userIds = [.. winners.Select(w => w.ViewerUserId).Distinct()];
        Dictionary<Guid, string> names = await _db
            .Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        return
        [
            .. winners.Select(w => new GiveawayWinnerDto(
                w.Id,
                w.GiveawayId,
                w.ViewerUserId,
                names.GetValueOrDefault(w.ViewerUserId, "unknown"),
                w.DrawnAt,
                w.Status,
                w.IsRedraw,
                w.AssignedCodeId,
                w.WhisperDelivered
            )),
        ];
    }

    private static GiveawayDto ToDto(Giveaway g, int entryCount) =>
        new(
            g.Id,
            g.Title,
            g.EntryMode,
            g.Keyword,
            g.EntryCost,
            g.MaxEntriesPerUser,
            g.EligibilityJson,
            g.WeightingJson,
            g.WinnerCount,
            g.ExcludeModerators,
            g.ClaimWindowMinutes,
            g.PrizeMode,
            g.PrizeCurrencyAmount,
            g.PrizeFromPot,
            g.PrizePipelineId,
            g.GetBindingTarget(),
            g.PrizeCodePoolId,
            g.Requires18Plus,
            g.Status,
            g.OpenedAt,
            g.ClosesAt,
            g.ScheduledCloseAt,
            g.DrawnAt,
            entryCount,
            g.CreatedAt
        );

    /// <summary>
    /// Counts the entrants and drawn winners that disappear with the giveaway. Both tables carry a real
    /// <c>GiveawayId</c> FK, so the total is exhaustive — never a floor.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    )
    {
        bool exists = await _db.Giveaways.AnyAsync(
            giveaway => giveaway.BroadcasterId == broadcasterId && giveaway.Id == giveawayId,
            ct
        );
        if (!exists)
            return Result<BlastRadiusDto>.Failure(
                $"Giveaway '{giveawayId}' was not found.",
                "NOT_FOUND"
            );

        int entries = await _db.GiveawayEntries.CountAsync(
            entry => entry.BroadcasterId == broadcasterId && entry.GiveawayId == giveawayId,
            ct
        );
        int winners = await _db.GiveawayWinners.CountAsync(
            winner => winner.BroadcasterId == broadcasterId && winner.GiveawayId == giveawayId,
            ct
        );

        List<BlastRadiusCategoryDto> categories = [];
        if (entries > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.GiveawayEntries, entries, [])
            );
        if (winners > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.GiveawayWinners, winners, [])
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: false));
    }
}
