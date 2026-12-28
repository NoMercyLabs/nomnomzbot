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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// The wallet + ledger core (economy.md §3.2). Every balance change flows through
/// <see cref="PostLedgerEntryAsync"/>, which appends one immutable entry and updates the projection atomically
/// under the caller-owned transaction, drawing a gap-free per-tenant position from the sequence allocator.
/// (<c>ViewerTwitchUserId</c> — a non-load-bearing PII-display cache — is enriched by the engagement callers;
/// the ledger math never depends on it.)
/// </summary>
public sealed class CurrencyAccountService(
    IApplicationDbContext db,
    ITenantSequenceAllocator allocator,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock
) : ICurrencyAccountService
{
    private const string LedgerSequence = "currency_ledger_position";

    /// <summary>The reason on the opening entry of a wallet that a silent payment opened.</summary>
    internal const string HistoryOpeningReason =
        "Starting balance, opened by a payment from history";

    public async Task<Result<CurrencyAccountDto>> GetOrCreateAccountAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct = default
    )
    {
        CurrencyAccount? existing = await FindAccountAsync(broadcasterId, viewerUserId, ct);
        User? viewer = await db.Users.FirstOrDefaultAsync(u => u.Id == viewerUserId, ct);
        if (existing is not null)
            return Result.Success(ToDto(existing, viewer));

        CurrencyConfig? config = await LoadConfigAsync(broadcasterId, ct);
        return await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                CurrencyAccount account = await OpenAccountAsync(
                    broadcasterId,
                    viewerUserId,
                    config,
                    clock.GetUtcNow().UtcDateTime,
                    openingReason: null,
                    token
                );
                await unitOfWork.SaveChangesAsync(token);
                return Result.Success(ToDto(account, viewer));
            },
            ct
        );
    }

    public async Task<Result<long>> GetBalanceAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct = default
    )
    {
        CurrencyAccount? account = await FindAccountAsync(broadcasterId, viewerUserId, ct);
        return Result.Success(account?.Balance ?? 0);
    }

    public async Task<Result<PagedList<CurrencyAccountDto>>> ListAccountsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        string? search = null,
        CancellationToken ct = default
    )
    {
        IQueryable<CurrencyAccount> query = db.CurrencyAccounts.Where(a =>
            a.BroadcasterId == broadcasterId
        );
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Contains, not LIKE: a "_" in a Twitch name must match itself.
            string needle = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                db.Users.Any(u =>
                    u.Id == a.ViewerUserId && u.DisplayName.ToLower().Contains(needle)
                )
            );
        }
        IOrderedQueryable<CurrencyAccount>? ordered = pagination.SortBy?.ToLowerInvariant() switch
        {
            null or "" or "balance" => query.OrderBy(
                a => a.Balance,
                pagination.IsDescending(natural: true)
            ),
            "name" => query.OrderBy(
                a =>
                    db.Users.Where(u => u.Id == a.ViewerUserId)
                        .Select(u => u.DisplayName.ToLower())
                        .FirstOrDefault(),
                pagination.IsDescending(natural: false)
            ),
            _ => null,
        };
        if (ordered is null)
            return Errors.UnknownSort<PagedList<CurrencyAccountDto>>(
                pagination.SortBy,
                "balance",
                "name"
            );

        int total = await query.CountAsync(ct);
        List<CurrencyAccount> rows = await ordered
            .ThenBy(a => a.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        // One batched lookup for the page's viewers rather than N+1 — the account row itself carries no
        // display name/avatar (see CurrencyAccountDto), so the list is otherwise unreadable (bare GUIDs).
        List<Guid> viewerIds = [.. rows.Select(a => a.ViewerUserId).Distinct()];
        Dictionary<Guid, User> viewersById = await db
            .Users.Where(u => viewerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        return Result.Success(
            new PagedList<CurrencyAccountDto>(
                [.. rows.Select(a => ToDto(a, viewersById.GetValueOrDefault(a.ViewerUserId)))],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<CurrencyLedgerEntryDto>> PostLedgerEntryAsync(
        Guid broadcasterId,
        PostLedgerEntryCommand command,
        CancellationToken ct = default
    )
    {
        Result<LedgerWrite> written = await WriteEntryAsync(
            broadcasterId,
            command,
            openingReason: null,
            ct
        );
        if (written.IsFailure)
            return Result.Failure<CurrencyLedgerEntryDto>(written.ErrorMessage, written.ErrorCode);

        if (written.Value.IsNew)
            await PublishMovementAsync(broadcasterId, written.Value.Entry, ct);
        else if (command.RefuseRepeat)
            return AlreadyRecorded<CurrencyLedgerEntryDto>();
        return Result.Success(ToDto(written.Value.Entry));
    }

    public async Task<Result<CurrencyLedgerEntryDto>> PostSilentLedgerEntryAsync(
        Guid broadcasterId,
        PostLedgerEntryCommand command,
        CancellationToken ct = default
    )
    {
        Result<LedgerWrite> written = await WriteEntryAsync(
            broadcasterId,
            command,
            HistoryOpeningReason,
            ct
        );
        if (written.IsFailure)
            return Result.Failure<CurrencyLedgerEntryDto>(written.ErrorMessage, written.ErrorCode);
        if (!written.Value.IsNew)
            return AlreadyRecorded<CurrencyLedgerEntryDto>();
        return Result.Success(ToDto(written.Value.Entry));
    }

    private static Result<TValue> AlreadyRecorded<TValue>() =>
        Result.Failure<TValue>("The event is already in the ledger.", "ALREADY_RECORDED");

    /// <summary>A ledger entry and whether this call wrote it (false: another caller recorded it first).</summary>
    private sealed record LedgerWrite(CurrencyLedgerEntry Entry, bool IsNew);

    /// <summary>The one ledger write behind both posting paths. It publishes nothing.</summary>
    private async Task<Result<LedgerWrite>> WriteEntryAsync(
        Guid broadcasterId,
        PostLedgerEntryCommand command,
        string? openingReason,
        CancellationToken ct
    )
    {
        if (!Enum.TryParse(command.EntryType, ignoreCase: true, out CurrencyEntryType entryType))
            return Result.Failure<LedgerWrite>(
                $"Unknown entry type '{command.EntryType}'.",
                "VALIDATION_FAILED"
            );
        CurrencyLedgerSourceType? sourceType =
            command.SourceType is not null
            && Enum.TryParse(command.SourceType, ignoreCase: true, out CurrencyLedgerSourceType st)
                ? st
                : null;

        CurrencyConfig? config = await LoadConfigAsync(broadcasterId, ct);
        if (config is null || (!config.IsEnabled && !ReturnsAStake(entryType, command.Amount)))
            return Result.Failure<LedgerWrite>("Currency is disabled.", "CURRENCY_DISABLED");

        // Asked first, so a refused repeat never leaves a rolled-back balance on the tracked wallet.
        if (command is { RefuseRepeat: true, EventId: { } eventId })
        {
            CurrencyLedgerEntry? first = await FindRecordedAsync(
                broadcasterId,
                command.ViewerUserId,
                eventId,
                entryType,
                ct
            );
            if (first is not null)
                return Result.Success(new LedgerWrite(first, IsNew: false));
        }

        // Retriable unit (Npgsql's retrying strategy rejects a bare Begin/Commit); the movement event is
        // published AFTER it commits, so a retried attempt cannot double-fire it.
        DateTime occurredAt = command.OccurredAt ?? clock.GetUtcNow().UtcDateTime;
        Result<CurrencyLedgerEntry> posted;
        try
        {
            posted = await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    DropUnsavedEntries();
                    CurrencyAccount account = await FindOrOpenAccountAsync(
                        broadcasterId,
                        command.ViewerUserId,
                        config,
                        occurredAt,
                        openingReason,
                        token
                    );

                    Result<CurrencyLedgerEntry> appended = await AppendAsync(
                        broadcasterId,
                        account,
                        command.Amount,
                        entryType,
                        sourceType,
                        command.SourceId,
                        config,
                        command.RelatedEntryId,
                        command.EventId,
                        command.Reason,
                        command.ActorUserId,
                        occurredAt,
                        token
                    );
                    if (appended.IsFailure)
                        return appended;

                    await unitOfWork.SaveChangesAsync(token);
                    return appended;
                },
                ct,
                shouldCommit: appended => appended.IsSuccess
            );
        }
        catch (DbUpdateException) when (command.EventId is not null)
        {
            // Lost a concurrent-insert race — the partial unique index on (BroadcasterId, ViewerUserId,
            // EventId, EntryType) rejected a redelivered/retried earning event (S005/F12). The balance
            // mutation already made in this transaction rolls back with it, so the DB never double-credits.
            // The winning entry is already committed by the other caller — return it as-is: idempotent
            // success, not a 500, and no second credit.
            DropUnsavedEntries();
            CurrencyLedgerEntry? existing = await FindRecordedAsync(
                broadcasterId,
                command.ViewerUserId,
                command.EventId,
                entryType,
                ct
            );
            if (existing is null)
                throw;
            return Result.Success(new LedgerWrite(existing, IsNew: false));
        }

        if (posted.IsFailure)
        {
            DropUnsavedEntries();
            return Result.Failure<LedgerWrite>(posted.ErrorMessage, posted.ErrorCode);
        }
        return Result.Success(new LedgerWrite(posted.Value, IsNew: true));
    }

    // The movements of the open step; their events wait for its commit. Null when no step is open.
    private List<CurrencyLedgerEntry>? _heldMovements;

    public async Task<Result<T>> InOneStepAsync<T>(
        Func<CancellationToken, Task<Result<T>>> step,
        CancellationToken ct = default
    )
    {
        if (_heldMovements is not null)
            throw new InvalidOperationException("A points step is already open.");

        List<CurrencyLedgerEntry> held = [];
        HashSet<object> before = TrackedRows();
        bool saved = false;
        Result<T> done;
        _heldMovements = held;
        try
        {
            done = await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    held.Clear();
                    ForgetRowsSince(before);
                    return await step(token);
                },
                ct,
                shouldCommit: result => result.IsSuccess
            );
            saved = done.IsSuccess;
        }
        finally
        {
            _heldMovements = null;
            if (!saved)
                ForgetRowsSince(before);
        }
        if (!saved)
            return done;

        foreach (CurrencyLedgerEntry entry in held)
            await PublishMovementAsync(entry.BroadcasterId, entry, ct);
        return done;
    }

    private HashSet<object> TrackedRows() =>
        db switch
        {
            DbContext context => new(
                context.ChangeTracker.Entries().Select(entry => entry.Entity),
                ReferenceEqualityComparer.Instance
            ),
            _ => [],
        };

    // After a rollback the rows of the step are not in the database, and a wallet shows a balance that is not
    // there either. Forgotten rows are never saved later, and the next read gets the stored balance.
    private void ForgetRowsSince(HashSet<object> before)
    {
        if (db is not DbContext context)
            return;
        List<EntityEntry> stale =
        [
            .. context
                .ChangeTracker.Entries()
                .Where(entry => entry.Entity is CurrencyAccount || !before.Contains(entry.Entity)),
        ];
        foreach (EntityEntry entry in stale)
            entry.State = EntityState.Detached;
    }

    // A rolled-back write leaves its entries queued on the context; the next save would write them after all.
    private void DropUnsavedEntries()
    {
        if (db is not DbContext context)
            return;
        List<EntityEntry<CurrencyLedgerEntry>> unsaved =
        [
            .. context
                .ChangeTracker.Entries<CurrencyLedgerEntry>()
                .Where(entry => entry.State == EntityState.Added),
        ];
        foreach (EntityEntry<CurrencyLedgerEntry> entry in unsaved)
            entry.State = EntityState.Detached;
    }

    public async Task<Result<TransferResultDto>> TransferAsync(
        Guid broadcasterId,
        TransferCommand command,
        CancellationToken ct = default
    ) =>
        await FinishTransferAsync(
            broadcasterId,
            await WriteTransferAsync(broadcasterId, command, eventId: null, ct),
            ct
        );

    public async Task<Result<TransferResultDto>> TransferOnceAsync(
        Guid broadcasterId,
        TransferCommand command,
        Guid eventId,
        CancellationToken ct = default
    )
    {
        if (await IsTransferRecordedAsync(broadcasterId, command, eventId, ct))
            return AlreadyRecorded<TransferResultDto>();

        Result<(CurrencyLedgerEntry Debit, CurrencyLedgerEntry Credit)> written;
        try
        {
            written = await WriteTransferAsync(broadcasterId, command, eventId, ct);
        }
        catch (DbUpdateException)
        {
            // The unique index on EventId refused the second pair, and its transaction rolled back.
            DropUnsavedEntries();
            if (!await IsTransferRecordedAsync(broadcasterId, command, eventId, ct))
                throw;
            return AlreadyRecorded<TransferResultDto>();
        }
        return await FinishTransferAsync(broadcasterId, written, ct);
    }

    private async Task<bool> IsTransferRecordedAsync(
        Guid broadcasterId,
        TransferCommand command,
        Guid eventId,
        CancellationToken ct
    ) =>
        await FindRecordedAsync(
            broadcasterId,
            command.FromViewerUserId,
            eventId,
            CurrencyEntryType.Transfer,
            ct
        )
            is not null;

    private Task<CurrencyLedgerEntry?> FindRecordedAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        Guid? eventId,
        CurrencyEntryType entryType,
        CancellationToken ct
    ) =>
        db.CurrencyLedgerEntries.FirstOrDefaultAsync(
            entry =>
                entry.BroadcasterId == broadcasterId
                && entry.ViewerUserId == viewerUserId
                && entry.EventId == eventId
                && entry.EntryType == entryType,
            ct
        );

    /// <summary>The one write behind both transfer paths. It publishes nothing.</summary>
    private async Task<
        Result<(CurrencyLedgerEntry Debit, CurrencyLedgerEntry Credit)>
    > WriteTransferAsync(
        Guid broadcasterId,
        TransferCommand command,
        Guid? eventId,
        CancellationToken ct
    )
    {
        if (command.Amount <= 0)
            return Result.Failure<(CurrencyLedgerEntry, CurrencyLedgerEntry)>(
                "Transfer amount must be positive.",
                "VALIDATION_FAILED"
            );
        if (command.FromViewerUserId == command.ToViewerUserId)
            return Result.Failure<(CurrencyLedgerEntry, CurrencyLedgerEntry)>(
                "Cannot transfer to the same account.",
                "VALIDATION_FAILED"
            );

        CurrencyConfig? config = await LoadConfigAsync(broadcasterId, ct);
        if (config is null || !config.IsEnabled)
            return Result.Failure<(CurrencyLedgerEntry, CurrencyLedgerEntry)>(
                "Currency is disabled.",
                "CURRENCY_DISABLED"
            );

        // Retriable unit; both movement events fire only after the transfer has committed.
        return await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                DropUnsavedEntries();
                DateTime now = clock.GetUtcNow().UtcDateTime;
                CurrencyAccount from = await FindOrOpenAccountAsync(
                    broadcasterId,
                    command.FromViewerUserId,
                    config,
                    now,
                    openingReason: null,
                    token
                );
                CurrencyAccount to = await FindOrOpenAccountAsync(
                    broadcasterId,
                    command.ToViewerUserId,
                    config,
                    now,
                    openingReason: null,
                    token
                );

                Result<CurrencyLedgerEntry> debit = await AppendAsync(
                    broadcasterId,
                    from,
                    -command.Amount,
                    CurrencyEntryType.Transfer,
                    CurrencyLedgerSourceType.Transfer,
                    to.Id,
                    config,
                    relatedEntryId: null,
                    eventId,
                    command.Reason,
                    command.ActorUserId,
                    now,
                    token
                );
                if (debit.IsFailure)
                    return Result.Failure<(CurrencyLedgerEntry, CurrencyLedgerEntry)>(
                        debit.ErrorMessage,
                        debit.ErrorCode
                    );

                Result<CurrencyLedgerEntry> credit = await AppendAsync(
                    broadcasterId,
                    to,
                    command.Amount,
                    CurrencyEntryType.Transfer,
                    CurrencyLedgerSourceType.Transfer,
                    from.Id,
                    config,
                    debit.Value.TenantPosition,
                    eventId,
                    command.Reason,
                    command.ActorUserId,
                    now,
                    token
                );
                if (credit.IsFailure)
                    return Result.Failure<(CurrencyLedgerEntry, CurrencyLedgerEntry)>(
                        credit.ErrorMessage,
                        credit.ErrorCode
                    );

                debit.Value.RelatedEntryId = credit.Value.TenantPosition;
                await unitOfWork.SaveChangesAsync(token);
                return Result.Success((debit.Value, credit.Value));
            },
            ct,
            shouldCommit: transfer => transfer.IsSuccess
        );
    }

    private async Task<Result<TransferResultDto>> FinishTransferAsync(
        Guid broadcasterId,
        Result<(CurrencyLedgerEntry Debit, CurrencyLedgerEntry Credit)> transferred,
        CancellationToken ct
    )
    {
        if (transferred.IsFailure)
        {
            DropUnsavedEntries();
            return Result.Failure<TransferResultDto>(
                transferred.ErrorMessage,
                transferred.ErrorCode
            );
        }

        (CurrencyLedgerEntry debited, CurrencyLedgerEntry credited) = transferred.Value;
        await PublishMovementAsync(broadcasterId, debited, ct);
        await PublishMovementAsync(broadcasterId, credited, ct);
        return Result.Success(new TransferResultDto(ToDto(debited), ToDto(credited)));
    }

    public Task<Result<CurrencyLedgerEntryDto>> AdminAdjustAsync(
        Guid broadcasterId,
        AdminAdjustCommand command,
        CancellationToken ct = default
    ) =>
        PostLedgerEntryAsync(
            broadcasterId,
            new(
                command.ViewerUserId,
                command.Amount,
                nameof(CurrencyEntryType.AdminAdjust),
                SourceType: null,
                SourceId: null,
                EventId: null,
                command.Reason,
                command.ActorUserId,
                IdempotencyKey: null
            ),
            ct
        );

    public async Task<Result<CurrencyAccountDto>> SetFrozenAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        bool frozen,
        CancellationToken ct = default
    )
    {
        CurrencyAccount? account = await FindAccountAsync(broadcasterId, viewerUserId, ct);
        if (account is null)
            return Result.Failure<CurrencyAccountDto>("No wallet for that viewer.", "NOT_FOUND");
        account.IsFrozen = frozen;
        await db.SaveChangesAsync(ct);
        User? viewer = await db.Users.FirstOrDefaultAsync(u => u.Id == viewerUserId, ct);
        return Result.Success(ToDto(account, viewer));
    }

    public async Task<Result<PagedList<CurrencyLedgerEntryDto>>> GetLedgerAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<CurrencyLedgerEntry> query = db.CurrencyLedgerEntries.Where(e =>
            e.BroadcasterId == broadcasterId && e.ViewerUserId == viewerUserId
        );
        int total = await query.CountAsync(ct);
        List<CurrencyLedgerEntry> rows = await query
            .OrderByDescending(e => e.TenantPosition)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<CurrencyLedgerEntryDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    /// <summary>
    /// A returned bet or stake is the viewer's own points: a frozen wallet, a switched-off currency and the
    /// maximum balance do not stop it, or the points would be gone.
    /// </summary>
    private static bool ReturnsAStake(CurrencyEntryType entryType, long amount) =>
        entryType == CurrencyEntryType.RefundGame && amount > 0;

    /// <summary>
    /// Appends one ledger entry and atomically applies the CAS-gated Balance update within the caller's tx.
    /// Guards, allocates the position. LifetimeEarned/LifetimeSpent are NOT written here — see the class
    /// remarks on <see cref="CurrencyBalanceProjection"/>, which owns those columns.
    /// </summary>
    private async Task<Result<CurrencyLedgerEntry>> AppendAsync(
        Guid broadcasterId,
        CurrencyAccount account,
        long amount,
        CurrencyEntryType entryType,
        CurrencyLedgerSourceType? sourceType,
        Guid? sourceId,
        CurrencyConfig config,
        long? relatedEntryId,
        Guid? eventId,
        string? reason,
        Guid? actorUserId,
        DateTime occurredAt,
        CancellationToken ct
    )
    {
        bool returnsAStake = ReturnsAStake(entryType, amount);
        if (account.IsFrozen && !returnsAStake)
            return Result.Failure<CurrencyLedgerEntry>("Account is frozen.", "ACCOUNT_FROZEN");

        long? maxBalance = returnsAStake switch
        {
            true => null,
            false => config.MaxBalance,
        };
        Guid accountId = account.Id;
        int updatedRows = await db
            .CurrencyAccounts.Where(a =>
                a.Id == accountId
                && (amount >= 0 || a.Balance + amount >= 0)
                && (amount <= 0 || maxBalance == null || a.Balance + amount <= maxBalance)
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(a => a.Balance, a => a.Balance + amount)
                        .SetProperty(
                            a => a.LastActivityAt,
                            a => a.LastActivityAt > occurredAt ? a.LastActivityAt : occurredAt
                        ),
                ct
            );

        if (updatedRows == 0)
        {
            long currentBalance = await db
                .CurrencyAccounts.Where(a => a.Id == accountId)
                .Select(a => a.Balance)
                .FirstAsync(ct);
            long attemptedBalance = currentBalance + amount;
            if (amount < 0 && attemptedBalance < 0)
                return Result.Failure<CurrencyLedgerEntry>(
                    "Insufficient funds.",
                    "INSUFFICIENT_FUNDS"
                );
            if (amount > 0 && maxBalance is { } max && attemptedBalance > max)
                return Result.Failure<CurrencyLedgerEntry>(
                    "Maximum balance exceeded.",
                    "MAX_BALANCE_EXCEEDED"
                );
            return Result.Failure<CurrencyLedgerEntry>(
                "Balance update conflicted; retry.",
                "CONCURRENCY_CONFLICT"
            );
        }

        var stored = await db
            .CurrencyAccounts.Where(a => a.Id == accountId)
            .AsNoTracking()
            .Select(a => new { a.Balance, a.LastActivityAt })
            .FirstAsync(ct);
        // ExecuteUpdateAsync bypasses the change tracker, so the tracked `account` instance (if this
        // DbContext already has it loaded) would otherwise keep serving its stale pre-update values to
        // any other code in this same unit of work that looks it up again (EF's identity map always
        // prefers the tracked instance over a fresh row). Sync the CLR values in place, then re-baseline
        // each property's ORIGINAL value to match — NOT via `IsModified = false` or `entry.State =
        // Unchanged`, both of which discard the pending edit and revert CurrentValue back to what it was
        // before this method ran. Rewriting OriginalValue keeps CurrentValue as the freshly-read DB value
        // while telling EF there is nothing left to save, so a later SaveChangesAsync in this same request
        // does not re-persist a value that can go stale relative to a concurrent writer the moment we step
        // outside our own transaction.
        //
        // LifetimeEarned/LifetimeSpent are NOT touched here (S004j): they are owned solely by
        // CurrencyBalanceProjection, which folds the CurrencyCreditedEvent/CurrencyDebitedEvent this method
        // appends below, atomically via its own ExecuteUpdateAsync. AppendAsync writing them here too used
        // to double-count every credit/debit once the projection caught up.
        account.Balance = stored.Balance;
        account.LastActivityAt = stored.LastActivityAt;
        if (db is DbContext dbContext)
        {
            EntityEntry<CurrencyAccount> accountEntry = dbContext.Entry(account);
            // Setting OriginalValue alone is NOT enough — EF's per-property "modified" flag is a separate,
            // already-latched bit set the moment CurrentValue diverged from OriginalValue above; rewriting
            // OriginalValue to match does not retroactively clear it. Without also clearing IsModified, a
            // later SaveChangesAsync in this same request still re-persists CurrentValue verbatim, and if a
            // concurrent writer has moved the row on since, that re-persist silently erases it — a lost
            // update. IsModified = false, set AFTER OriginalValue already equals CurrentValue, is a no-op
            // on the value (nothing to revert to) but correctly clears the flag.
            SyncWithoutPersisting(accountEntry.Property(a => a.Balance), account.Balance);
            SyncWithoutPersisting(
                accountEntry.Property(a => a.LastActivityAt),
                account.LastActivityAt
            );
        }

        long position = (await allocator.NextAsync(broadcasterId, LedgerSequence, ct)).Value;
        CurrencyLedgerEntry entry = new()
        {
            BroadcasterId = broadcasterId,
            TenantPosition = position,
            AccountId = account.Id,
            ViewerUserId = account.ViewerUserId,
            ViewerTwitchUserId = account.ViewerTwitchUserId,
            Amount = amount,
            BalanceAfter = stored.Balance,
            EntryType = entryType,
            SourceType = sourceType,
            SourceId = sourceId,
            RelatedEntryId = relatedEntryId,
            EventId = eventId,
            Reason = reason,
            ActorUserId = actorUserId,
            CreatedAt = occurredAt,
        };
        db.CurrencyLedgerEntries.Add(entry);

        return Result.Success(entry);
    }

    private async Task<CurrencyAccount> FindOrOpenAccountAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CurrencyConfig? config,
        DateTime openedAt,
        string? openingReason,
        CancellationToken ct
    ) =>
        await FindAccountAsync(broadcasterId, viewerUserId, ct)
        ?? await OpenAccountAsync(broadcasterId, viewerUserId, config, openedAt, openingReason, ct);

    /// <summary>
    /// Inserts the wallet and its opening entry inside the caller's transaction. When another request opened
    /// the same wallet first, hands that one back so the caller's payment lands on it.
    /// </summary>
    private async Task<CurrencyAccount> OpenAccountAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CurrencyConfig? config,
        DateTime openedAt,
        string? openingReason,
        CancellationToken ct
    )
    {
        long starting = config?.StartingBalance ?? 0;
        CurrencyAccount account = new()
        {
            BroadcasterId = broadcasterId,
            ViewerUserId = viewerUserId,
            ViewerTwitchUserId = string.Empty,
            Balance = starting,
            LifetimeEarned = starting > 0 ? starting : 0,
            LastActivityAt = openedAt,
        };
        db.CurrencyAccounts.Add(account);
        try
        {
            await db.SaveChangesAsync(ct); // flush so account.Id is assigned for the seed entry
        }
        catch (DbUpdateException)
        {
            // The unique wallet index refused the row and EF rolled back to its savepoint, so the transaction
            // lives on. Drop only our row: the caller's other pending changes stay tracked.
            db.CurrencyAccounts.Remove(account);
            CurrencyAccount? winner = await FindAccountAsync(broadcasterId, viewerUserId, ct);
            if (winner is null)
                throw;
            return winner;
        }

        long position = (await allocator.NextAsync(broadcasterId, LedgerSequence, ct)).Value;
        db.CurrencyLedgerEntries.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                TenantPosition = position,
                AccountId = account.Id,
                ViewerUserId = viewerUserId,
                ViewerTwitchUserId = string.Empty,
                Amount = starting,
                BalanceAfter = starting,
                EntryType = CurrencyEntryType.AdminAdjust,
                SourceType = CurrencyLedgerSourceType.AccountOpen,
                Reason = openingReason,
                CreatedAt = openedAt,
            }
        );
        return account;
    }

    private Task<CurrencyAccount?> FindAccountAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct
    ) =>
        db.CurrencyAccounts.FirstOrDefaultAsync(
            a => a.BroadcasterId == broadcasterId && a.ViewerUserId == viewerUserId,
            ct
        );

    /// <summary>
    /// Accepts a property's already-assigned CurrentValue as the new baseline WITHOUT letting a later
    /// SaveChangesAsync in this unit of work re-persist it. Setting only <see cref="PropertyEntry{TEntity,TProperty}.OriginalValue"/>
    /// is not sufficient: EF's per-property "modified" flag was already latched the moment CurrentValue
    /// diverged from OriginalValue, and rewriting OriginalValue does not retroactively clear it — a later
    /// SaveChangesAsync would still re-persist CurrentValue verbatim, silently erasing whatever a
    /// concurrent writer moved the row to since. Setting IsModified = false, done AFTER OriginalValue
    /// already equals CurrentValue, is a value no-op (there is nothing left to revert to) but correctly
    /// clears the flag.
    /// </summary>
    private static void SyncWithoutPersisting<TValue>(
        PropertyEntry<CurrencyAccount, TValue> property,
        TValue currentValue
    )
    {
        property.OriginalValue = currentValue;
        property.IsModified = false;
    }

    private Task<CurrencyConfig?> LoadConfigAsync(Guid broadcasterId, CancellationToken ct) =>
        db.CurrencyConfigs.FirstOrDefaultAsync(c => c.BroadcasterId == broadcasterId, ct);

    private async Task PublishMovementAsync(
        Guid broadcasterId,
        CurrencyLedgerEntry entry,
        CancellationToken ct
    )
    {
        if (_heldMovements is { } held)
        {
            held.Add(entry);
            return;
        }

        if (entry.Amount >= 0)
            await eventBus.PublishAsync(
                new CurrencyCreditedEvent
                {
                    BroadcasterId = broadcasterId,
                    AccountId = entry.AccountId,
                    ViewerUserId = entry.ViewerUserId,
                    Amount = entry.Amount,
                    BalanceAfter = entry.BalanceAfter,
                    EntryType = entry.EntryType.ToString(),
                    SourceType = entry.SourceType?.ToString(),
                    SourceId = entry.SourceId,
                    LedgerEntryId = entry.Id,
                },
                ct
            );
        else
            await eventBus.PublishAsync(
                new CurrencyDebitedEvent
                {
                    BroadcasterId = broadcasterId,
                    AccountId = entry.AccountId,
                    ViewerUserId = entry.ViewerUserId,
                    Amount = entry.Amount,
                    BalanceAfter = entry.BalanceAfter,
                    EntryType = entry.EntryType.ToString(),
                    SourceType = entry.SourceType?.ToString(),
                    SourceId = entry.SourceId,
                    LedgerEntryId = entry.Id,
                },
                ct
            );

        await eventBus.PublishAsync(
            new LedgerEntryRecordedEvent
            {
                BroadcasterId = broadcasterId,
                LedgerEntryId = entry.Id,
                TenantPosition = entry.TenantPosition,
                AccountId = entry.AccountId,
                Amount = entry.Amount,
                EntryType = entry.EntryType.ToString(),
            },
            ct
        );
    }

    private static CurrencyAccountDto ToDto(CurrencyAccount a, User? viewer) =>
        new(
            a.Id,
            a.ViewerUserId,
            a.ViewerTwitchUserId,
            viewer?.DisplayName ?? "Unknown viewer",
            viewer?.ProfileImageUrl,
            a.Balance,
            a.LifetimeEarned,
            a.LifetimeSpent,
            a.IsFrozen,
            a.LastActivityAt
        );

    private static CurrencyLedgerEntryDto ToDto(CurrencyLedgerEntry e) =>
        new(
            e.Id,
            e.TenantPosition,
            e.AccountId,
            e.ViewerUserId,
            e.Amount,
            e.BalanceAfter,
            e.EntryType.ToString(),
            e.SourceType?.ToString(),
            e.SourceId,
            e.RelatedEntryId,
            e.EventId,
            e.Reason,
            e.ActorUserId,
            e.CreatedAt
        );
}
