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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// The plain text notices a platform operator sent to this channel and nobody here closed yet. Closing one marks
/// it read, which is what the operator sees.
/// </summary>
public sealed class OperatorNoticeSource(
    IApplicationDbContext db,
    ISecurityNoticeService notices,
    IEventBus eventBus
) : IActionRequiredSource
{
    private const string KeyPrefix = "operator-notice:";

    public string SourceKey => "operator_notices";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    // OperatorNoticeService signals the inbox itself on a send and on a take-back.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        List<NoticeRow> unread = await db
            .SecurityNotices.IgnoreQueryFilters()
            .Where(n =>
                n.BroadcasterId == channelId
                && n.NoticeType == OperatorNoticeService.NoticeType
                && n.DeletedAt == null
                && n.AcknowledgedAt == null
            )
            .Select(n => new NoticeRow(n.Id, n.Summary, n.CreatedAt))
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. unread.Where(n => !dismissedKeys.Contains(KeyFor(n.Id))).Select(ToItem),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    public async Task OnDismissedAsync(
        Guid channelId,
        string itemId,
        Guid dismissedByUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(itemId[KeyPrefix.Length..], out Guid noticeId))
            return;

        // A notice that was taken back a moment ago is gone: there is nothing left to mark as read.
        Result<SecurityNoticeDto> read = await notices.AcknowledgeAsync(
            channelId,
            noticeId,
            dismissedByUserId,
            cancellationToken
        );
        if (read.IsFailure)
            return;

        await eventBus.PublishAsync(
            new OperatorNoticesChangedEvent
            {
                BroadcasterId = channelId,
                NoticeId = noticeId,
                Change = "read",
            },
            cancellationToken
        );
    }

    private static string KeyFor(Guid noticeId) => $"{KeyPrefix}{noticeId}";

    private static ActionRequiredItemDto ToItem(NoticeRow notice) =>
        new(
            Id: KeyFor(notice.Id),
            Kind: OperatorNoticeService.NoticeType,
            Severity: "info",
            TitleKey: "attention_operator_notice_title",
            MessageKey: "attention_operator_notice_message",
            Parameters: new() { ["text"] = notice.Text },
            DetectedAt: notice.CreatedAt,
            // The text says what to do; there is no page to open, so the notice has only its close button.
            DeepLinkRoute: DeepLinkRoutes.NoPage,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );

    private sealed record NoticeRow(Guid Id, string Text, DateTime CreatedAt);
}
