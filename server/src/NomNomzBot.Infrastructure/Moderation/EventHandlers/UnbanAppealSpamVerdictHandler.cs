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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Stores each unban appeal and marks it when the spam engine judges its text to be spam. The verdict is only
/// a mark for the moderator: this handler never bans, times out or restricts, and the enforcement executor is
/// not part of it. A failed spam check stores the appeal unmarked.
/// </summary>
public sealed class UnbanAppealSpamVerdictHandler(
    AppDbContext db,
    ISpamDefenseService spamDefense,
    ILogger<UnbanAppealSpamVerdictHandler> logger
) : IEventHandler<UnbanRequestCreatedEvent>
{
    public async Task HandleAsync(
        UnbanRequestCreatedEvent @event,
        CancellationToken cancellationToken
    )
    {
        UnbanAppeal? stored = await db
            .UnbanAppeals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                a =>
                    a.BroadcasterId == @event.BroadcasterId
                    && a.TwitchRequestId == @event.RequestId,
                cancellationToken
            );
        if (stored is { Verdict: UnbanAppealVerdict.Spam })
            return;

        (UnbanAppealVerdict verdict, string reason) = await JudgeAsync(@event, cancellationToken);

        // The projection may have made the row first (an import, a replay): then this only sets the verdict.
        if (stored is null)
        {
            stored = new UnbanAppeal
            {
                BroadcasterId = @event.BroadcasterId,
                TwitchRequestId = @event.RequestId,
                RequesterTwitchId = @event.UserId,
                RequesterLogin = @event.UserLogin,
                Text = @event.Text,
            };
            db.UnbanAppeals.Add(stored);
        }

        stored.Verdict = verdict;
        stored.VerdictReason = reason;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<(UnbanAppealVerdict Verdict, string Reason)> JudgeAsync(
        UnbanRequestCreatedEvent appeal,
        CancellationToken ct
    )
    {
        try
        {
            SpamEvaluationResult? result = await spamDefense.EvaluateAsync(
                new SpamEvaluationRequest(
                    appeal.BroadcasterId,
                    AuthEnums.Platform.Twitch,
                    $"unban-appeal:{appeal.RequestId}",
                    appeal.UserId,
                    appeal.UserDisplayName,
                    appeal.Text,
                    IsBroadcaster: false,
                    IsModerator: false,
                    IsVip: false,
                    IsSubscriber: false
                ),
                ct
            );
            if (result is null)
                return (UnbanAppealVerdict.None, string.Empty);

            await RecordAsObservedOnlyAsync(result, ct);

            return (result.Confidence >= SpamConfidence.Medium) switch
            {
                true => (UnbanAppealVerdict.Spam, Truncate(result.Decision.Reason, 1000)),
                false => (UnbanAppealVerdict.None, string.Empty),
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Spam check of unban appeal {RequestId} in {Channel} failed; the appeal is stored unmarked",
                appeal.RequestId,
                appeal.BroadcasterId
            );
            return (UnbanAppealVerdict.None, string.Empty);
        }
    }

    // The engine writes a detection row for what it sees. Nothing is done to the viewer for an appeal, so the
    // row must say so: observed, not acted on (the spam-not-removed notice reads rows that claim a removal).
    private async Task RecordAsObservedOnlyAsync(SpamEvaluationResult result, CancellationToken ct)
    {
        if (result.DetectionId is not { } detectionId)
            return;

        SpamDetection? detection = await db
            .SpamDetections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == detectionId, ct);
        if (detection is null)
            return;

        detection.Outcome = SpamOutcome.None;
        detection.WasDryRun = true;
        await db.SaveChangesAsync(ct);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
