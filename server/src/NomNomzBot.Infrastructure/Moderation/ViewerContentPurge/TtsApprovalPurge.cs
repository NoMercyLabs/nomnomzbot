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
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Rejects the viewer's TTS lines that wait for approval. It writes the same state and publishes the same
/// review event as a moderator's reject, so the dashboard queue updates at once.
/// </summary>
public sealed class TtsApprovalPurge(IApplicationDbContext db, IEventBus bus, TimeProvider clock)
    : IViewerContentPurge
{
    private const string Pending = "pending";
    private const string Rejected = "rejected";

    public string Place => "tts-approval-queue";

    public bool AppliesToTimeout => true;

    public async Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
    {
        // A line from Kick or YouTube chat waits in the main channel's queue; an older one can still be here.
        // The tenant filter of a request for the linked channel would hide the main one, so both are named.
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, viewer.BroadcasterId, ct);
        List<TtsApprovalQueueEntry> entries = await db
            .TtsApprovalQueueEntries.IgnoreQueryFilters()
            .Where(e =>
                (e.BroadcasterId == viewer.BroadcasterId || e.BroadcasterId == mainChannelId)
                && e.DeletedAt == null
                && e.RequesterPlatform == viewer.Provider
                && e.RequestedByTwitchUserId == viewer.UserId
                && e.Status == Pending
            )
            .ToListAsync(ct);
        if (entries.Count == 0)
            return 0;

        foreach (TtsApprovalQueueEntry entry in entries)
        {
            entry.Status = Rejected;
            entry.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        }
        await db.SaveChangesAsync(ct);

        foreach (TtsApprovalQueueEntry entry in entries)
            await bus.PublishAsync(
                new TtsUtteranceReviewedEvent
                {
                    BroadcasterId = entry.BroadcasterId,
                    QueueEntryId = entry.Id,
                    ReviewedByUserId = SystemModerator.Id,
                    Decision = Rejected,
                },
                ct
            );
        return entries.Count;
    }
}
