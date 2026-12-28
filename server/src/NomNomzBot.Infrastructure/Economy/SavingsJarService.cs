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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Pooled cross-channel savings jars (economy.md §3.7). The membership predicate (<see cref="AcceptedMembershipAsync"/>)
/// is the cross-tenant guard — checked before every balance change. Contribute/withdraw move currency through
/// the per-channel ledger. The contribution cap is a per-stream SUM (contributions since the channel's current
/// stream started), and each movement snapshots its <c>JarBalanceAfter</c> for an exact history. (Deferred —
/// documented: the per-channel withdrawal cap is still per-movement. Debits/credits are atomic on the ledger;
/// the jar balance + movement row are written right after.)
/// </summary>
public sealed class SavingsJarService(
    IApplicationDbContext db,
    ICurrencyAccountService accounts,
    IEventBus eventBus,
    TimeProvider clock
) : ISavingsJarService
{
    public async Task<Result<SavingsJarDto>> CreateJarAsync(
        Guid broadcasterId,
        CreateSavingsJarRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Result.Failure<SavingsJarDto>("Jar name is required.", "VALIDATION_FAILED");

        SavingsJar jar = new()
        {
            OwnerBroadcasterId = broadcasterId,
            Name = request.Name,
            Description = request.Description,
            GoalAmount = request.GoalAmount,
            Balance = 0,
            IconUrl = request.IconUrl,
            IsOpen = request.IsOpen,
            MaxWithdrawalPerChannel = request.MaxWithdrawalPerChannel,
        };
        db.SavingsJars.Add(jar);
        db.SavingsJarMemberships.Add(
            new()
            {
                JarId = jar.Id,
                MemberBroadcasterId = broadcasterId,
                Role = JarRole.Owner,
                Status = JarMembershipStatus.Accepted,
                AcceptedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(jar));
    }

    public async Task<Result<SavingsJarDto>> GetJarAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct = default
    )
    {
        SavingsJar? jar = await FindJarAsync(jarId, ct);
        if (jar is null)
            return Result.Failure<SavingsJarDto>("Jar not found.", "NOT_FOUND");
        if (
            jar.OwnerBroadcasterId != broadcasterId
            && await AcceptedMembershipAsync(broadcasterId, jarId, ct) is null
        )
            return Result.Failure<SavingsJarDto>(
                "No access to this jar.",
                "JAR_MEMBERSHIP_REQUIRED"
            );
        return Result.Success(ToDto(jar));
    }

    /// <summary>Loads the jar and confirms <paramref name="broadcasterId"/> is its owner — the shared guard
    /// every owner-only jar mutation (update/delete/delete-preview) opens with.</summary>
    private async Task<Result<SavingsJar>> FindOwnedJarAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct
    )
    {
        SavingsJar? jar = await FindJarAsync(jarId, ct);
        if (jar is null)
            return Result.Failure<SavingsJar>("Jar not found.", "NOT_FOUND");
        if (jar.OwnerBroadcasterId != broadcasterId)
            return Result.Failure<SavingsJar>("Only the jar owner can do this.", "FORBIDDEN");
        return Result.Success(jar);
    }

    public async Task<Result<SavingsJarDto>> UpdateJarAsync(
        Guid broadcasterId,
        Guid jarId,
        UpdateSavingsJarRequest request,
        CancellationToken ct = default
    )
    {
        Result<SavingsJar> owned = await FindOwnedJarAsync(broadcasterId, jarId, ct);
        if (owned.IsFailure)
            return owned.WithValue<SavingsJarDto>(default!);
        SavingsJar jar = owned.Value;
        if (request.Name is not null && string.IsNullOrWhiteSpace(request.Name))
            return Result.Failure<SavingsJarDto>("Jar name is required.", "VALIDATION_FAILED");

        if (request.Name is not null)
            jar.Name = request.Name;
        if (request.Description is not null)
            jar.Description = request.Description;
        if (request.GoalAmount.HasValue)
            jar.GoalAmount = request.GoalAmount;
        if (request.IconUrl is not null)
            jar.IconUrl = request.IconUrl;
        if (request.IsOpen.HasValue)
            jar.IsOpen = request.IsOpen.Value;
        if (request.MaxWithdrawalPerChannel.HasValue)
            jar.MaxWithdrawalPerChannel = request.MaxWithdrawalPerChannel;
        if (request.ClearGoalAmount)
            jar.GoalAmount = null;
        if (request.ClearMaxWithdrawalPerChannel)
            jar.MaxWithdrawalPerChannel = null;

        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(jar));
    }

    public async Task<Result> DeleteJarAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct = default
    )
    {
        Result<SavingsJar> owned = await FindOwnedJarAsync(broadcasterId, jarId, ct);
        if (owned.IsFailure)
            return owned;

        owned.Value.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<BlastRadiusDto>> GetDeleteJarBlastRadiusAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct = default
    )
    {
        Result<SavingsJar> owned = await FindOwnedJarAsync(broadcasterId, jarId, ct);
        if (owned.IsFailure)
            return owned.WithValue<BlastRadiusDto>(default!);

        // Other member channels (not the owner's own implicit membership) who lose access to the pool.
        int partnerMemberships = await db.SavingsJarMemberships.CountAsync(
            m =>
                m.JarId == jarId
                && m.MemberBroadcasterId != broadcasterId
                && m.Status == JarMembershipStatus.Accepted
                && m.DeletedAt == null,
            ct
        );
        int movements = await db.JarContributions.CountAsync(c => c.JarId == jarId, ct);

        List<BlastRadiusCategoryDto> categories = [];
        if (partnerMemberships > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.JarMemberships,
                    partnerMemberships,
                    []
                )
            );
        if (movements > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.JarMovements, movements, [])
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: false));
    }

    public async Task<Result<IReadOnlyList<SavingsJarDto>>> ListJarsForChannelAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<Guid> memberJarIds = await db
            .SavingsJarMemberships.Where(m =>
                m.MemberBroadcasterId == broadcasterId
                && m.Status == JarMembershipStatus.Accepted
                && m.DeletedAt == null
            )
            .Select(m => m.JarId)
            .ToListAsync(ct);
        List<SavingsJar> jars = await db
            .SavingsJars.Where(j =>
                j.DeletedAt == null
                && (j.OwnerBroadcasterId == broadcasterId || memberJarIds.Contains(j.Id))
            )
            .OrderBy(j => j.Name)
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<SavingsJarDto>>([.. jars.Select(ToDto)]);
    }

    public async Task<Result<SavingsJarMembershipDto>> InviteChannelAsync(
        Guid broadcasterId,
        InviteChannelRequest request,
        CancellationToken ct = default
    )
    {
        SavingsJar? jar = await FindJarAsync(request.JarId, ct);
        if (jar is null)
            return Result.Failure<SavingsJarMembershipDto>("Jar not found.", "NOT_FOUND");
        if (jar.OwnerBroadcasterId != broadcasterId)
            return Result.Failure<SavingsJarMembershipDto>(
                "Only the jar owner can invite channels.",
                "JAR_MEMBERSHIP_REQUIRED"
            );
        if (!Enum.TryParse(request.Role, ignoreCase: true, out JarRole role))
            return Result.Failure<SavingsJarMembershipDto>(
                $"Unknown jar role '{request.Role}'.",
                "VALIDATION_FAILED"
            );
        if (
            await db.SavingsJarMemberships.AnyAsync(
                m =>
                    m.JarId == request.JarId
                    && m.MemberBroadcasterId == request.InvitedBroadcasterId
                    && m.DeletedAt == null,
                ct
            )
        )
            return Result.Failure<SavingsJarMembershipDto>(
                "That channel already has a membership.",
                "ALREADY_EXISTS"
            );

        SavingsJarMembership membership = new()
        {
            JarId = request.JarId,
            MemberBroadcasterId = request.InvitedBroadcasterId,
            Role = role,
            Status = JarMembershipStatus.Pending,
            ContributionCapPerStream = request.ContributionCapPerStream,
            WithdrawalCap = request.WithdrawalCap,
            InvitedByBroadcasterId = broadcasterId,
        };
        db.SavingsJarMemberships.Add(membership);
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new SavingsJarInviteSentEvent
            {
                BroadcasterId = broadcasterId,
                JarId = request.JarId,
                OwnerBroadcasterId = broadcasterId,
                InvitedBroadcasterId = request.InvitedBroadcasterId,
                Role = role.ToString(),
            },
            ct
        );
        return Result.Success(ToDto(membership));
    }

    public async Task<Result<IReadOnlyList<PendingJarInviteDto>>> ListPendingInvitesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<PendingJarInviteDto> invites = await (
            from membership in db.SavingsJarMemberships
            join jar in db.SavingsJars on membership.JarId equals jar.Id
            join owner in db.Channels on jar.OwnerBroadcasterId equals owner.Id
            where
                membership.MemberBroadcasterId == broadcasterId
                && membership.Status == JarMembershipStatus.Pending
                && membership.DeletedAt == null
                && jar.DeletedAt == null
            orderby jar.Name
            select new PendingJarInviteDto(membership.Id, jar.Name, owner.Name)
        ).ToListAsync(ct);
        return Result.Success<IReadOnlyList<PendingJarInviteDto>>(invites);
    }

    public async Task<Result<SavingsJarMembershipDto>> AcceptMembershipAsync(
        Guid broadcasterId,
        Guid membershipId,
        CancellationToken ct = default
    )
    {
        SavingsJarMembership? membership = await FindMembershipAsync(membershipId, ct);
        if (membership is null)
            return Result.Failure<SavingsJarMembershipDto>("Membership not found.", "NOT_FOUND");
        if (membership.MemberBroadcasterId != broadcasterId)
            return Result.Failure<SavingsJarMembershipDto>(
                "Only the invited channel can accept.",
                "FORBIDDEN"
            );
        if (membership.Status != JarMembershipStatus.Pending)
            return Result.Failure<SavingsJarMembershipDto>(
                "Membership is not pending.",
                "VALIDATION_FAILED"
            );

        membership.Status = JarMembershipStatus.Accepted;
        membership.AcceptedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        await PublishMembershipChangedAsync(membership, ct);
        return Result.Success(ToDto(membership));
    }

    public async Task<Result> RevokeMembershipAsync(
        Guid broadcasterId,
        Guid membershipId,
        CancellationToken ct = default
    )
    {
        SavingsJarMembership? membership = await FindMembershipAsync(membershipId, ct);
        if (membership is null)
            return Result.Failure("Membership not found.", "NOT_FOUND");
        SavingsJar? jar = await FindJarAsync(membership.JarId, ct);
        bool isOwner = jar is not null && jar.OwnerBroadcasterId == broadcasterId;
        if (!isOwner && membership.MemberBroadcasterId != broadcasterId)
            return Result.Failure("Only the jar owner or the member can revoke.", "FORBIDDEN");

        membership.Status = JarMembershipStatus.Revoked;
        await db.SaveChangesAsync(ct);

        await PublishMembershipChangedAsync(membership, ct);
        return Result.Success();
    }

    public async Task<Result<JarMovementDto>> ContributeAsync(
        Guid broadcasterId,
        JarContributeRequest request,
        CancellationToken ct = default
    )
    {
        if (request.Amount <= 0)
            return Result.Failure<JarMovementDto>("Amount must be positive.", "VALIDATION_FAILED");
        SavingsJarMembership? membership = await AcceptedMembershipAsync(
            broadcasterId,
            request.JarId,
            ct
        );
        if (membership is null)
            return Result.Failure<JarMovementDto>(
                "No accepted membership in this jar.",
                "JAR_MEMBERSHIP_REQUIRED"
            );
        SavingsJar? jar = await FindJarAsync(request.JarId, ct);
        if (jar is null)
            return Result.Failure<JarMovementDto>("Jar not found.", "NOT_FOUND");
        if (!jar.IsOpen)
            return Result.Failure<JarMovementDto>("Jar is not open.", "JAR_NOT_OPEN");
        Result withinCap = await CheckContributionCapAsync(membership, request.Amount, ct);
        if (withinCap.IsFailure)
            return Result.Failure<JarMovementDto>(withinCap.ErrorMessage, withinCap.ErrorCode);

        Result<JarContribution> recorded = await accounts.InOneStepAsync(
            token => PutIntoJarAsync(membership, request, token),
            ct
        );
        if (recorded.IsFailure)
            return Result.Failure<JarMovementDto>(recorded.ErrorMessage, recorded.ErrorCode);

        JarContribution movement = recorded.Value;
        long jarBalanceAfter = movement.JarBalanceAfter;
        AcceptStoredBalance(jar, jarBalanceAfter);
        bool crossedGoal =
            jar.GoalAmount is { } goal
            && jarBalanceAfter - request.Amount < goal
            && jarBalanceAfter >= goal;

        await eventBus.PublishAsync(
            new JarContributedEvent
            {
                BroadcasterId = broadcasterId,
                JarId = request.JarId,
                SourceBroadcasterId = broadcasterId,
                ContributorUserId = request.ContributorUserId,
                Amount = request.Amount,
                JarBalanceAfter = jarBalanceAfter,
                ContributionId = movement.Id,
            },
            ct
        );
        if (crossedGoal)
            await eventBus.PublishAsync(
                new JarGoalReachedEvent
                {
                    BroadcasterId = broadcasterId,
                    JarId = request.JarId,
                    GoalAmount = jar.GoalAmount!.Value,
                    Balance = jarBalanceAfter,
                },
                ct
            );
        return Result.Success(ToDto(movement, jarBalanceAfter));
    }

    /// <summary>
    /// The debit, the jar balance and the movement row, inside one points step. The debit comes first: it locks
    /// the ledger of the channel, so the cap after it counts every contribution made before this one.
    /// </summary>
    private async Task<Result<JarContribution>> PutIntoJarAsync(
        SavingsJarMembership membership,
        JarContributeRequest request,
        CancellationToken ct
    )
    {
        Result<CurrencyLedgerEntryDto> debit = await accounts.PostLedgerEntryAsync(
            membership.MemberBroadcasterId,
            new(
                request.ContributorUserId,
                -request.Amount,
                nameof(CurrencyEntryType.JarContribute),
                nameof(CurrencyLedgerSourceType.SavingsJar),
                request.JarId,
                EventId: null,
                Reason: null,
                ActorUserId: null,
                IdempotencyKey: null
            ),
            ct
        );
        if (debit.IsFailure)
            return Result.Failure<JarContribution>(debit.ErrorMessage, debit.ErrorCode);
        Result withinCap = await CheckContributionCapAsync(membership, request.Amount, ct);
        if (withinCap.IsFailure)
            return Result.Failure<JarContribution>(withinCap.ErrorMessage, withinCap.ErrorCode);
        if (await MoveJarBalanceAsync(request.JarId, request.Amount, ct) is not { } jarBalanceAfter)
            return Result.Failure<JarContribution>("Jar not found.", "NOT_FOUND");

        JarContribution movement = new()
        {
            JarId = request.JarId,
            SourceBroadcasterId = membership.MemberBroadcasterId,
            ContributorAccountId = debit.Value.AccountId,
            ContributorUserId = request.ContributorUserId,
            Amount = request.Amount,
            MovementType = JarMovementType.Contribute,
            JarBalanceAfter = jarBalanceAfter,
            LedgerEntryId = debit.Value.Id,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.JarContributions.Add(movement);
        await db.SaveChangesAsync(ct);
        return Result.Success(movement);
    }

    /// <summary>The cap per stream on what a channel puts into the jar. No cap applies between streams.</summary>
    private async Task<Result> CheckContributionCapAsync(
        SavingsJarMembership membership,
        long amount,
        CancellationToken ct
    )
    {
        if (membership.ContributionCapPerStream is not { } cap)
            return Result.Success();

        DateTime? streamStart = await EconomyStreamWindow.CurrentStreamStartAsync(
            db,
            membership.MemberBroadcasterId,
            ct
        );
        long alreadyThisStream = streamStart switch
        {
            { } since => await db
                .JarContributions.Where(movement =>
                    movement.JarId == membership.JarId
                    && movement.SourceBroadcasterId == membership.MemberBroadcasterId
                    && movement.MovementType == JarMovementType.Contribute
                    && movement.CreatedAt >= since
                )
                .SumAsync(movement => (long?)movement.Amount, ct)
                ?? 0,
            _ => 0,
        };
        return (alreadyThisStream + amount > cap) switch
        {
            true => Result.Failure(
                "Contribution would exceed the per-stream cap.",
                "JAR_CAP_EXCEEDED"
            ),
            false => Result.Success(),
        };
    }

    public Task<Result<JarMovementDto>> WithdrawAsync(
        Guid broadcasterId,
        JarWithdrawRequest request,
        CancellationToken ct = default
    ) => TakeFromJarAsync(broadcasterId, request, eventId: null, ct);

    public Task<Result<JarMovementDto>> WithdrawOnceAsync(
        Guid broadcasterId,
        JarWithdrawRequest request,
        Guid eventId,
        CancellationToken ct = default
    ) => TakeFromJarAsync(broadcasterId, request, eventId, ct);

    private async Task<Result<JarMovementDto>> TakeFromJarAsync(
        Guid broadcasterId,
        JarWithdrawRequest request,
        Guid? eventId,
        CancellationToken ct
    )
    {
        if (request.Amount <= 0)
            return Result.Failure<JarMovementDto>("Amount must be positive.", "VALIDATION_FAILED");
        SavingsJarMembership? membership = await AcceptedMembershipAsync(
            broadcasterId,
            request.JarId,
            ct
        );
        if (membership is null)
            return Result.Failure<JarMovementDto>(
                "No accepted membership in this jar.",
                "JAR_MEMBERSHIP_REQUIRED"
            );
        SavingsJar? jar = await FindJarAsync(request.JarId, ct);
        if (jar is null)
            return Result.Failure<JarMovementDto>("Jar not found.", "NOT_FOUND");
        if (membership.WithdrawalCap is { } wcap && request.Amount > wcap)
            return Result.Failure<JarMovementDto>(
                "Withdrawal exceeds the membership cap.",
                "JAR_CAP_EXCEEDED"
            );
        if (jar.MaxWithdrawalPerChannel is { } mcap && request.Amount > mcap)
            return Result.Failure<JarMovementDto>(
                "Withdrawal exceeds the jar's per-channel cap.",
                "JAR_CAP_EXCEEDED"
            );

        Guid jarId = jar.Id;
        long withdrawAmount = request.Amount;
        // The guarded decrement (ExecuteUpdateAsync's WHERE requires the CURRENT row balance to cover the
        // withdrawal) and the balance read-back run in ONE transaction so the read observes exactly the
        // write this call just made, with no window for a concurrent contribute/withdraw to land in
        // between and for this call to then report a stale snapshot.
        long? jarBalanceAfterDecrement = await TryDecrementJarBalanceAsync(
            jarId,
            withdrawAmount,
            ct
        );
        if (jarBalanceAfterDecrement is null)
            return Result.Failure<JarMovementDto>(
                "Jar has insufficient balance.",
                "VALIDATION_FAILED"
            );

        Result<CurrencyLedgerEntryDto> credit = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                request.TargetViewerUserId,
                request.Amount,
                nameof(CurrencyEntryType.JarWithdraw),
                nameof(CurrencyLedgerSourceType.SavingsJar),
                request.JarId,
                eventId,
                Reason: null,
                request.ActorUserId,
                IdempotencyKey: null,
                RefuseRepeat: true
            ),
            ct
        );
        if (credit.IsFailure)
        {
            // Compensate: restore the jar balance we already decremented before the credit failed.
            await AdjustJarBalanceAsync(jarId, withdrawAmount, ct);
            return Result.Failure<JarMovementDto>(credit.ErrorMessage, credit.ErrorCode);
        }

        long jarBalanceAfter = jarBalanceAfterDecrement.Value;
        jar.Balance = jarBalanceAfter;
        if (db is DbContext dbContext)
            // Accept jarBalanceAfter as the property's new baseline WITHOUT letting a later
            // SaveChangesAsync in this request re-persist it. Setting OriginalValue alone is not enough —
            // EF's per-property "modified" flag was already latched when CurrentValue diverged from
            // OriginalValue and does not get cleared just by rewriting OriginalValue; IsModified = false,
            // applied AFTER OriginalValue already matches CurrentValue, is a value no-op but correctly
            // clears the flag.
            SyncWithoutPersisting(dbContext.Entry(jar).Property(j => j.Balance), jarBalanceAfter);
        JarContribution movement = new()
        {
            JarId = request.JarId,
            SourceBroadcasterId = broadcasterId,
            ContributorUserId = request.TargetViewerUserId,
            Amount = request.Amount,
            MovementType = JarMovementType.Withdraw,
            JarBalanceAfter = jarBalanceAfter,
            LedgerEntryId = credit.Value.Id,
            ActorUserId = request.ActorUserId,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.JarContributions.Add(movement);
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new JarWithdrawnEvent
            {
                BroadcasterId = broadcasterId,
                JarId = request.JarId,
                SourceBroadcasterId = broadcasterId,
                ActorUserId = request.ActorUserId,
                Amount = request.Amount,
                JarBalanceAfter = jarBalanceAfter,
                ContributionId = movement.Id,
            },
            ct
        );
        return Result.Success(ToDto(movement, jarBalanceAfter));
    }

    public async Task<Result<PagedList<JarMovementDto>>> GetJarHistoryAsync(
        Guid broadcasterId,
        Guid jarId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        SavingsJar? jar = await FindJarAsync(jarId, ct);
        if (jar is null)
            return Result.Failure<PagedList<JarMovementDto>>("Jar not found.", "NOT_FOUND");
        if (
            jar.OwnerBroadcasterId != broadcasterId
            && await AcceptedMembershipAsync(broadcasterId, jarId, ct) is null
        )
            return Result.Failure<PagedList<JarMovementDto>>(
                "No access to this jar.",
                "JAR_MEMBERSHIP_REQUIRED"
            );

        IQueryable<JarContribution> query = db.JarContributions.Where(c => c.JarId == jarId);
        int total = await query.CountAsync(ct);
        List<JarContribution> rows = await query
            .OrderByDescending(c => c.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<JarMovementDto>(
                [.. rows.Select(c => ToDto(c, c.JarBalanceAfter))],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    private Task<SavingsJar?> FindJarAsync(Guid jarId, CancellationToken ct) =>
        db.SavingsJars.FirstOrDefaultAsync(j => j.Id == jarId && j.DeletedAt == null, ct);

    /// <summary>
    /// Moves the stored jar balance inside the open points step and returns the new balance. Null when the jar
    /// is gone or does not hold enough: the WHERE runs on the stored row at write time.
    /// </summary>
    private async Task<long?> MoveJarBalanceAsync(Guid jarId, long delta, CancellationToken ct)
    {
        int moved = await db
            .SavingsJars.Where(jar =>
                jar.Id == jarId && jar.DeletedAt == null && jar.Balance + delta >= 0
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(jar => jar.Balance, jar => jar.Balance + delta),
                ct
            );
        if (moved == 0)
            return null;
        return await db
            .SavingsJars.Where(jar => jar.Id == jarId)
            .AsNoTracking()
            .Select(jar => jar.Balance)
            .FirstAsync(ct);
    }

    /// <summary>
    /// Atomically adds <paramref name="delta"/> to a jar's balance (unconditional — used for credits and
    /// for reversing a decrement whose paired currency write failed) and returns the resulting balance.
    /// The increment and the read-back run in one transaction so the read can never observe a different
    /// write than the one this call just made.
    /// </summary>
    private Task<long> AdjustJarBalanceAsync(Guid jarId, long delta, CancellationToken ct) =>
        RequireDbContext()
            .ExecuteInTransactionAsync(
                async token =>
                {
                    await db
                        .SavingsJars.Where(j => j.Id == jarId)
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(j => j.Balance, j => j.Balance + delta),
                            token
                        );
                    return await db
                        .SavingsJars.Where(j => j.Id == jarId)
                        .AsNoTracking()
                        .Select(j => j.Balance)
                        .FirstAsync(token);
                },
                ct
            );

    /// <summary>
    /// Atomically subtracts <paramref name="amount"/> from a jar's balance ONLY if the row's current
    /// balance covers it — the guard is a DB predicate evaluated at write time, never a prior in-memory
    /// read — returning the resulting balance, or null if the jar had insufficient funds. The decrement
    /// and the read-back run in one transaction so the read can never observe a different write than the
    /// one this call just made.
    /// </summary>
    private Task<long?> TryDecrementJarBalanceAsync(
        Guid jarId,
        long amount,
        CancellationToken ct
    ) =>
        RequireDbContext()
            .ExecuteInTransactionAsync<long?>(
                async token =>
                {
                    int decrementedRows = await db
                        .SavingsJars.Where(j => j.Id == jarId && j.Balance >= amount)
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(j => j.Balance, j => j.Balance - amount),
                            token
                        );
                    if (decrementedRows == 0)
                        return null;

                    return await db
                        .SavingsJars.Where(j => j.Id == jarId)
                        .AsNoTracking()
                        .Select(j => j.Balance)
                        .FirstAsync(token);
                },
                ct
            );

    /// <summary>
    /// <see cref="ExecuteUpdateAsync{TSource}(IQueryable{TSource},Expression{Func{SetPropertyCalls{TSource},SetPropertyCalls{TSource}}},CancellationToken)"/>
    /// needs the relational seam (a real <see cref="DbContext"/>) to open the short-lived transaction that
    /// pairs each guarded write with its read-back. Every <see cref="IApplicationDbContext"/> in this app
    /// is a <see cref="DbContext"/> (see <c>TenantSequenceAllocator</c> for the same pattern).
    /// </summary>
    private DbContext RequireDbContext() =>
        db as DbContext
        ?? throw new InvalidOperationException(
            "SavingsJarService requires a relational DbContext-backed IApplicationDbContext."
        );

    /// <summary>
    /// Accepts a property's already-assigned CurrentValue as the new baseline WITHOUT letting a later
    /// SaveChangesAsync in this unit of work re-persist it. Setting only
    /// <see cref="PropertyEntry{TEntity,TProperty}.OriginalValue"/> is not sufficient: EF's per-property
    /// "modified" flag was already latched the moment CurrentValue diverged from OriginalValue, and
    /// rewriting OriginalValue does not retroactively clear it — a later SaveChangesAsync would still
    /// re-persist CurrentValue verbatim, silently erasing whatever a concurrent writer moved the row to
    /// since. Setting IsModified = false, done AFTER OriginalValue already equals CurrentValue, is a value
    /// no-op (there is nothing left to revert to) but correctly clears the flag.
    /// </summary>
    private static void SyncWithoutPersisting<TValue>(
        PropertyEntry<SavingsJar, TValue> property,
        TValue currentValue
    )
    {
        property.OriginalValue = currentValue;
        property.IsModified = false;
    }

    /// <summary>Gives the loaded jar the balance that the committed step stored, without saving it again.</summary>
    private void AcceptStoredBalance(SavingsJar jar, long storedBalance)
    {
        jar.Balance = storedBalance;
        if (db is DbContext context)
            SyncWithoutPersisting(
                context.Entry(jar).Property(tracked => tracked.Balance),
                storedBalance
            );
    }

    private Task<SavingsJarMembership?> FindMembershipAsync(
        Guid membershipId,
        CancellationToken ct
    ) =>
        db.SavingsJarMemberships.FirstOrDefaultAsync(
            m => m.Id == membershipId && m.DeletedAt == null,
            ct
        );

    private Task<SavingsJarMembership?> AcceptedMembershipAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct
    ) =>
        db.SavingsJarMemberships.FirstOrDefaultAsync(
            m =>
                m.JarId == jarId
                && m.MemberBroadcasterId == broadcasterId
                && m.Status == JarMembershipStatus.Accepted
                && m.DeletedAt == null,
            ct
        );

    private async Task PublishMembershipChangedAsync(
        SavingsJarMembership m,
        CancellationToken ct
    ) =>
        await eventBus.PublishAsync(
            new SavingsJarMembershipChangedEvent
            {
                BroadcasterId = m.MemberBroadcasterId,
                JarId = m.JarId,
                MemberBroadcasterId = m.MemberBroadcasterId,
                Status = m.Status.ToString(),
            },
            ct
        );

    private static SavingsJarDto ToDto(SavingsJar j) =>
        new(
            j.Id,
            j.OwnerBroadcasterId,
            j.Name,
            j.Description,
            j.GoalAmount,
            j.Balance,
            j.IconUrl,
            j.IsOpen,
            j.MaxWithdrawalPerChannel,
            j.CreatedAt,
            j.UpdatedAt
        );

    private static SavingsJarMembershipDto ToDto(SavingsJarMembership m) =>
        new(
            m.Id,
            m.JarId,
            m.MemberBroadcasterId,
            m.Role.ToString(),
            m.Status.ToString(),
            m.ContributionCapPerStream,
            m.WithdrawalCap,
            m.InvitedByBroadcasterId,
            m.AcceptedAt
        );

    private static JarMovementDto ToDto(JarContribution c, long jarBalanceAfter) =>
        new(
            c.Id,
            c.JarId,
            c.SourceBroadcasterId,
            c.ContributorUserId,
            c.Amount,
            c.MovementType.ToString(),
            jarBalanceAfter,
            c.LedgerEntryId,
            c.ActorUserId,
            c.CreatedAt
        );
}
