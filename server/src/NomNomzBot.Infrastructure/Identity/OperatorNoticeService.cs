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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Identity;

/// <inheritdoc cref="IOperatorNoticeService"/>
public sealed class OperatorNoticeService(
    IApplicationDbContext db,
    IPlatformIamService iam,
    ISecurityNoticeService notices,
    IActionRequiredChangeNotifier inboxChanged,
    IEventBus eventBus,
    TimeProvider clock
) : IOperatorNoticeService
{
    public const string NoticeType = "operator_notice";

    public const int MaxTextLength = 500;

    public async Task<Result<OperatorNoticeDto>> SendAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        string text,
        CancellationToken ct = default
    )
    {
        string message = (text ?? "").Trim();
        if (message.Length == 0)
            return Result.Failure<OperatorNoticeDto>(
                "Write the notice first. It cannot be empty.",
                "VALIDATION_FAILED"
            );
        if (message.Length > MaxTextLength)
            return Result.Failure<OperatorNoticeDto>(
                $"A notice can have at most {MaxTextLength} characters. This one has {message.Length}.",
                "VALIDATION_FAILED"
            );

        Result allowed = await RequireAsync(
            actingPrincipalId,
            IamPermissionKeys.TenantNotice,
            broadcasterId,
            ct
        );
        if (allowed.IsFailure)
            return allowed.WithValue<OperatorNoticeDto>(null!);

        bool channelExists = await db
            .Channels.IgnoreQueryFilters()
            .AnyAsync(c => c.Id == broadcasterId && c.DeletedAt == null, ct);
        if (!channelExists)
            return Errors.ChannelNotFound<OperatorNoticeDto>(broadcasterId.ToString());

        // Saved together with the notice: RecordAsync writes everything this context tracks.
        await AuditAsync(actingPrincipalId, broadcasterId, "operator_notice:send", message, ct);
        Result<SecurityNoticeDto> recorded = await notices.RecordAsync(
            new(
                broadcasterId,
                NoticeType,
                message,
                actingPrincipalId,
                TargetUserId: null,
                AccessGrantId: null,
                Reason: null,
                Scope: null,
                ExpiresAt: null
            ),
            ct
        );
        if (recorded.IsFailure)
            return recorded.WithValue<OperatorNoticeDto>(null!);

        await PublishAsync(broadcasterId, recorded.Value.Id, "sent", ct);
        Dictionary<Guid, string> names = await OperatorNamesAsync([actingPrincipalId], ct);
        return Result.Success(
            new OperatorNoticeDto(
                recorded.Value.Id,
                message,
                names.GetValueOrDefault(actingPrincipalId, ""),
                recorded.Value.CreatedAt,
                ReadAt: null
            )
        );
    }

    public async Task<Result<PagedList<OperatorNoticeDto>>> ListAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        Result allowed = await RequireAsync(
            actingPrincipalId,
            IamPermissionKeys.TenantRead,
            broadcasterId,
            ct
        );
        if (allowed.IsFailure)
            return allowed.WithValue<PagedList<OperatorNoticeDto>>(null!);

        IQueryable<SecurityNotice> sent = NoticesOf(broadcasterId);
        int total = await sent.CountAsync(ct);
        List<SecurityNotice> page = await sent.AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        Dictionary<Guid, string> names = await OperatorNamesAsync(
            [.. page.Select(n => n.ActorPrincipalId).OfType<Guid>()],
            ct
        );
        List<OperatorNoticeDto> items =
        [
            .. page.Select(n => new OperatorNoticeDto(
                n.Id,
                n.Summary,
                names.GetValueOrDefault(n.ActorPrincipalId ?? Guid.Empty, ""),
                n.CreatedAt,
                n.AcknowledgedAt
            )),
        ];
        return Result.Success(
            new PagedList<OperatorNoticeDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result> TakeBackAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        Guid noticeId,
        CancellationToken ct = default
    )
    {
        Result allowed = await RequireAsync(
            actingPrincipalId,
            IamPermissionKeys.TenantNotice,
            broadcasterId,
            ct
        );
        if (allowed.IsFailure)
            return allowed;

        SecurityNotice? notice = await NoticesOf(broadcasterId)
            .FirstOrDefaultAsync(n => n.Id == noticeId, ct);
        if (notice is null)
            return Result.Failure("This notice does not exist anymore.", "NOT_FOUND");
        if (notice.AcknowledgedAt is not null)
            return Result.Failure(
                "This notice was already read, so it cannot be taken back.",
                "NOTICE_ALREADY_READ"
            );

        notice.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await AuditAsync(
            actingPrincipalId,
            broadcasterId,
            "operator_notice:take_back",
            notice.Summary,
            ct
        );
        await db.SaveChangesAsync(ct);

        inboxChanged.NotifyChanged(broadcasterId);
        await PublishAsync(broadcasterId, noticeId, "taken_back", ct);
        return Result.Success();
    }

    // The operator works outside the channel, so the ambient tenant filter is replaced by the channel asked for.
    private IQueryable<SecurityNotice> NoticesOf(Guid broadcasterId) =>
        db
            .SecurityNotices.IgnoreQueryFilters()
            .Where(n =>
                n.BroadcasterId == broadcasterId
                && n.NoticeType == NoticeType
                && n.DeletedAt == null
            );

    private Task<Dictionary<Guid, string>> OperatorNamesAsync(
        List<Guid> principalIds,
        CancellationToken ct
    ) =>
        db
            .IamPrincipals.IgnoreQueryFilters()
            .Where(p => principalIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

    // The permission check writes no audit row on a self-hosted bot, so the action writes its own.
    private async Task AuditAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        string action,
        string text,
        CancellationToken ct
    )
    {
        IamPrincipalType? principalType = await db
            .IamPrincipals.IgnoreQueryFilters()
            .Where(p => p.Id == actingPrincipalId)
            .Select(p => (IamPrincipalType?)p.PrincipalType)
            .FirstOrDefaultAsync(ct);
        db.IamAuditLogs.Add(
            new()
            {
                PrincipalId = actingPrincipalId,
                PrincipalType = principalType ?? IamPrincipalType.Employee,
                Permission = action,
                TargetBroadcasterId = broadcasterId,
                Justification = text,
                Outcome = IamOutcome.Allowed,
                OccurredAt = clock.GetUtcNow().UtcDateTime,
            }
        );
    }

    private Task PublishAsync(
        Guid broadcasterId,
        Guid noticeId,
        string change,
        CancellationToken ct
    ) =>
        eventBus.PublishAsync(
            new OperatorNoticesChangedEvent
            {
                BroadcasterId = broadcasterId,
                NoticeId = noticeId,
                Change = change,
            },
            ct
        );

    private async Task<Result> RequireAsync(
        Guid actingPrincipalId,
        string permissionKey,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<bool> allowed = await iam.AuthorizePlatformAsync(
            actingPrincipalId,
            permissionKey,
            broadcasterId,
            breakGlass: false,
            justification: null,
            ct,
            targetResource: "operator_notice"
        );
        if (allowed.IsFailure)
            return allowed;
        return allowed.Value switch
        {
            true => Result.Success(),
            false => Result.Failure($"Requires {permissionKey}.", "FORBIDDEN"),
        };
    }
}
