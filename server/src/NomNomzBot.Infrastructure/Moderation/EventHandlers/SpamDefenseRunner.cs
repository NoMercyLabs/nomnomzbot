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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.ChatSafety;
using NomNomzBot.Infrastructure.Moderation.Lockdown;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>One line of viewer text, as the spam-defence evaluation needs to see it.</summary>
public sealed record SpamSubject(
    Guid BroadcasterId,
    string Provider,
    string MessageId,
    string UserId,
    string UserLogin,
    string UserDisplayName,
    string Message,
    bool IsBroadcaster,
    bool IsModerator,
    bool IsVip,
    bool IsSubscriber
);

/// <summary>
/// The one place a line of viewer text is judged and acted on: evaluate, observe the cohort, escalate for a
/// campaign, carry out the verdict. Chat (<see cref="SpamDefenseHandler"/>) and the suspicious-user message
/// (<see cref="SuspiciousUserMessageHandler"/>) both call it, so a flagged chatter gets the same ladder.
/// Every decision lives in <see cref="ISpamDefenseService"/>; this type only sequences the steps.
/// </summary>
public sealed class SpamDefenseRunner(
    IServiceScopeFactory scopeFactory,
    ILogger<SpamDefenseRunner> logger
)
{
    /// <summary>
    /// Runs the full check. Returns what the platform actually did, or null when nothing was evaluated or the
    /// check failed. A failure never propagates: callers share the hot path with chat ingestion.
    /// </summary>
    public async Task<SpamEnforcementOutcome?> RunAsync(SpamSubject subject, CancellationToken ct)
    {
        if (subject.BroadcasterId == Guid.Empty || string.IsNullOrWhiteSpace(subject.Message))
            return null;
        // Deliberately NOT gated on provider. Evaluation is platform-agnostic — the layers read text and
        // history, not Helix — and the record is worth having everywhere even where enforcement cannot reach
        // yet. Whether a verdict can be ACTED on is the enforcement path's problem, and it is honest about it.
        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            // The channel's spam defense is what authorises the delete, timeout, ban and reversal below.
            using IDisposable sanction = scope
                .ServiceProvider.GetRequiredService<IOutboundSanctionAccessor>()
                .Begin(OutboundSanction.ChannelConfiguration("spam_defense"));
            ISpamDefenseService spamDefense =
                scope.ServiceProvider.GetRequiredService<ISpamDefenseService>();

            SpamEvaluationRequest request = new(
                subject.BroadcasterId,
                subject.Provider,
                subject.MessageId,
                subject.UserId,
                subject.UserDisplayName,
                subject.Message,
                subject.IsBroadcaster,
                subject.IsModerator,
                subject.IsVip,
                subject.IsSubscriber
            );
            SpamEvaluationResult? result = await spamDefense.EvaluateAsync(request, ct);

            if (result is null)
                return null;

            if (result.StartsLockdown)
                await StartLockdownAsync(scope.ServiceProvider, subject, ct);

            // Correlation runs on the SKELETON, after the per-message verdict. A qualified cohort
            // escalates a sender the content layer alone would have passed or only flagged — but only one
            // who posted the campaign's own message (SD9) and has no standing (SD8/SD11). Many strangers
            // posting one phrase is evidence no single message carries.
            SpamCorrelationService correlation =
                scope.ServiceProvider.GetRequiredService<SpamCorrelationService>();
            CohortObservation cohort = await correlation.ObserveAsync(
                subject.BroadcasterId,
                result.Skeleton,
                subject.UserId,
                result.Tier,
                result.Settings,
                ct
            );

            ChatSafetyMeter safetyMeter =
                scope.ServiceProvider.GetRequiredService<ChatSafetyMeter>();
            if (
                cohort.ExpiresAt is { } cohortExpiresAt
                && cohort.Verdict != CohortVerdict.CommunityPattern
            )
                safetyMeter.ObserveCohort(
                    subject.BroadcasterId,
                    result.Skeleton,
                    cohort.Verdict,
                    cohort.DistinctAccounts,
                    cohortExpiresAt
                );
            if (!result.Decision.IsDryRun && result.Decision.Outcome != SpamOutcome.None)
                safetyMeter.RecordFlaggedLine(subject.BroadcasterId);

            LogReversal(subject.BroadcasterId, cohort);

            SpamDecision decision = cohort.MayActOnSender switch
            {
                true => SpamEnforcement.EscalateForCampaign(result.Decision, result.Tier),
                false => result.Decision,
            };
            bool escalated = !ReferenceEquals(decision, result.Decision);
            if (escalated)
                await spamDefense.RecordCampaignEscalationAsync(request, result, decision, ct);

            // Acting is a separate step from deciding, and it happens here rather than inside the
            // service so that a channel in dry run simply never reaches this line.
            // A newcomer-limit verdict is carried out by its own executor: it removes (and may hold) the
            // message but never reaches the account. A campaign escalation is the sender's own stronger
            // evidence (SD9), so an escalated verdict always goes to the account executor.
            SpamEnforcementOutcome enforcement = (result.Gate is null || escalated) switch
            {
                true => await scope
                    .ServiceProvider.GetRequiredService<SpamEnforcementExecutor>()
                    .ExecuteAsync(
                        subject.BroadcasterId,
                        subject.Provider,
                        subject.MessageId,
                        subject.UserId,
                        decision,
                        ct,
                        subject.UserLogin,
                        subject.UserDisplayName
                    ),
                false => await scope
                    .ServiceProvider.GetRequiredService<AccountAgeGateExecutor>()
                    .ExecuteAsync(
                        subject.BroadcasterId,
                        subject.Provider,
                        subject.MessageId,
                        subject.UserId,
                        subject.UserLogin,
                        subject.Message,
                        result.Decision,
                        result.Gate,
                        ct
                    ),
            };

            // Only a ban or timeout the platform confirmed counts as the campaign actioning this account. Dry
            // run, a flag, an unsupported platform and a failed call all report TimedOutAccount false,
            // so none of them can put an account on the list a later reversal unbans.
            if (enforcement.TimedOutAccount)
                await correlation.RecordActionedAsync(
                    subject.BroadcasterId,
                    result.Skeleton,
                    subject.UserId,
                    result.Settings,
                    ct
                );

            // After the verdict is carried out, so a journal failure never costs this message its own.
            if (cohort.Restoration is { IsComplete: false } restoration)
                await scope
                    .ServiceProvider.GetRequiredService<IEventBus>()
                    .PublishAsync(
                        new SpamRestoreRefusedEvent
                        {
                            BroadcasterId = subject.BroadcasterId,
                            AccountIds = [.. restoration.Failed],
                            Reason = restoration.RefusalReason ?? string.Empty,
                        },
                        ct
                    );

            if (result.DetectionId is not null)
                logger.LogInformation(
                    "Spam defence: {Outcome} (would have been {WouldHaveBeen}) for {User} in {Channel} — "
                        + "{Reason} [deleted={Deleted} timedOut={TimedOut} skipped={Skipped}]",
                    decision.Outcome,
                    decision.WouldHaveBeen,
                    subject.UserLogin,
                    subject.BroadcasterId,
                    decision.Reason,
                    enforcement.DeletedMessage,
                    enforcement.TimedOutAccount,
                    enforcement.Skipped
                );

            return enforcement;
        }
        catch (Exception ex)
        {
            // A failure here must never take down chat ingestion: callers share the hot path with
            // command replies and the chat feed.
            logger.LogError(
                ex,
                "Spam defence evaluation failed for {Channel}",
                subject.BroadcasterId
            );
            return null;
        }
    }

    // A lockdown that cannot start must not cost this message its own verdict.
    private async Task StartLockdownAsync(
        IServiceProvider services,
        SpamSubject subject,
        CancellationToken ct
    )
    {
        try
        {
            await services
                .GetRequiredService<JoinBurstLockdown>()
                .StartAsync(subject.BroadcasterId, subject.Provider, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "A join burst could not start a lockdown in {Channel}",
                subject.BroadcasterId
            );
        }
    }

    // Truthful even when it is bad news: this logs what the platform actually did (Restoration),
    // never just what the cohort intended (Reversal) — the exact gap that let a "reversed"
    // campaign leave every account it caught still actioned.
    private void LogReversal(Guid broadcasterId, CohortObservation cohort)
    {
        if (cohort.Reversal is null || cohort.Restoration is null)
            return;

        if (cohort.Restoration.IsComplete)
            logger.LogWarning(
                "Spam defence reversed a campaign in {Channel}: {Reason} Restored {Count} account(s), {HeldCount} stay banned by a mass ban or network nuke.",
                broadcasterId,
                cohort.Reversal.OperatorMessage,
                cohort.Restoration.Restored.Count,
                cohort.Restoration.Held.Count
            );
        else
            logger.LogError(
                "Spam defence de-qualified a campaign in {Channel}: {Reason} Restored {RestoredCount} of "
                    + "{TotalCount} account(s), {HeldCount} stay banned by a mass ban or network nuke — "
                    + "{FailedCount} still actioned and need manual review: {Failed}.",
                broadcasterId,
                cohort.Reversal.OperatorMessage,
                cohort.Restoration.Restored.Count,
                cohort.Reversal.AccountsToRestore.Count,
                cohort.Restoration.Held.Count,
                cohort.Restoration.Failed.Count,
                string.Join(", ", cohort.Restoration.Failed)
            );
    }
}
