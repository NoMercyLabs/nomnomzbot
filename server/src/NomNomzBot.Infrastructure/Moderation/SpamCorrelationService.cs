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
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>What observing one message did to its cohort, so the caller can act without re-deriving it.</summary>
/// <param name="Verdict">The cohort's verdict after this observation.</param>
/// <param name="MayActOnSender">
/// Whether THIS sender may be actioned right now — campaign, member, no standing, delay elapsed.
/// </param>
/// <param name="Reversal">Set when this observation de-qualified the cohort and actions must be undone.</param>
/// <param name="Restoration">
/// What actually happened when <paramref name="Reversal"/> was carried out — null unless a reversal was
/// attempted this call. Separate from <paramref name="Reversal"/> because that record is the INTENT
/// (who ought to be restored); this is the OUTCOME (who actually was).
/// </param>
public sealed record CohortObservation(
    CohortVerdict Verdict,
    bool MayActOnSender,
    CampaignReversal? Reversal,
    CampaignRestorationOutcome? Restoration = null,
    int DistinctAccounts = 0,
    DateTimeOffset? ExpiresAt = null
);

/// <summary>
/// Keeps correlated cohorts across messages and across restarts (spam-defense.md §L3.0, §L3.0.1).
///
/// <para>The cohort lives in the database rather than in process memory, and that is a correctness
/// decision rather than a scaling one. The verdict is reversible for the life of its window: when
/// regulars join a phrase, every account the campaign actioned has to be undone. A cohort that only
/// existed in memory loses that list on restart, the de-qualification latch resets so more strangers
/// could re-action people the regulars already exonerated, and the action-delay clock starts over every
/// time the process bounces.</para>
///
/// <para>All of the judgement lives in <see cref="CampaignCohort"/>. This type only loads, hands over,
/// and stores — so the rules that decide whether somebody is punished are tested as pure functions and
/// exist in exactly one place.</para>
/// </summary>
public sealed class SpamCorrelationService
{
    private readonly IApplicationDbContext _db;
    private readonly SpamCampaignReversalExecutor _reversalExecutor;
    private readonly TimeProvider _time;

    public SpamCorrelationService(
        IApplicationDbContext db,
        SpamCampaignReversalExecutor reversalExecutor,
        TimeProvider time
    )
    {
        _db = db;
        _reversalExecutor = reversalExecutor;
        _time = time;
    }

    /// <summary>
    /// Record one account posting <paramref name="skeleton"/> and re-judge its cohort.
    ///
    /// <para>Short skeletons are ignored outright: correlating on "gg" would gather half the channel
    /// into one cohort within seconds of a good play.</para>
    /// </summary>
    public async Task<CohortObservation> ObserveAsync(
        Guid broadcasterId,
        string skeleton,
        string accountId,
        SpamTrustTier tier,
        SpamDefenseSettings settings,
        CancellationToken ct = default
    )
    {
        if (skeleton.Length < settings.MinimumSkeletonLength)
            return new CohortObservation(CohortVerdict.Watching, false, null);

        DateTimeOffset now = _time.GetUtcNow();
        CohortThresholds thresholds = ThresholdsFrom(settings);

        SpamCampaignRecord? record = await FindActiveRecordAsync(broadcasterId, skeleton, now, ct);

        CampaignCohort cohort;
        if (record is null)
        {
            cohort = new CampaignCohort(skeleton, now, thresholds);
            record = new SpamCampaignRecord
            {
                BroadcasterId = broadcasterId,
                Skeleton = skeleton,
                FirstSeenAt = now.UtcDateTime,
            };
            _db.SpamCampaigns.Add(record);
        }
        else
        {
            cohort = Rehydrate(record, thresholds);
        }

        bool wasDequalified = cohort.IsDequalified;
        CohortVerdict verdict = cohort.Observe(accountId, tier, now);

        // Only PERMISSION to act is decided here. Whether an account was actually actioned is not known
        // until the enforcement arm has run and the platform has answered, so it is recorded afterwards
        // by RecordActionedAsync — never assumed from permission. An account listed as actioned that the
        // bot never touched would be unbanned by a later reversal, lifting a moderator's own ban.
        bool mayAct = cohort.MayActOn(accountId, now);

        // A reversal is produced only on the OBSERVATION that flipped the latch. Emitting it on every
        // later message would re-issue unbans for accounts already restored.
        //
        // AutoReverseOnDequalify gates the UNDO, never the verdict: with it off the cohort still
        // de-qualifies and still stops actioning people, but the accounts it already touched stay
        // touched until a moderator intervenes. That is the setting the catalogue warns against, and
        // this is the line that makes the warning true.
        bool flippedNow = !wasDequalified && cohort.IsDequalified;
        CampaignReversal? reversal =
            flippedNow && settings.AutoReverseOnDequalify ? cohort.BuildReversal() : null;

        // The real unban/un-timeout is called BEFORE anything is stamped on the row — same ordering as
        // TrustSafetyReviewService.OverturnAsync and SpamDefenseService.OverturnDetectionAsync: a
        // reversal that failed, wholly or in part, must never be recorded as one that succeeded.
        CampaignRestorationOutcome? restoration = (reversal is not null) switch
        {
            true => await _reversalExecutor.RestoreAsync(
                broadcasterId,
                reversal.AccountsToRestore,
                record.FirstSeenAt,
                ct
            ),
            false => null,
        };

        Persist(record, cohort, now, reversal, restoration);
        await SyncSignatureAsync(cohort, now, reversal is not null, ct);
        await _db.SaveChangesAsync(ct);

        return new CohortObservation(
            verdict,
            mayAct,
            reversal,
            restoration,
            cohort.QualificationSet.Count,
            cohort.ExpiresAt
        );
    }

    /// <summary>
    /// Record that the bot's own enforcement really actioned <paramref name="accountId"/> at the
    /// platform, so a later de-qualification knows exactly what is the bot's to undo.
    ///
    /// <para>Call this only after the platform confirmed the timeout or ban — never in dry run, never
    /// when enforcement chose no action, never when it failed. The reversal lifts every account listed
    /// here and nobody else, so an account the bot did not touch (a moderator's ban, an enforcement that
    /// failed) must not be on the list.</para>
    ///
    /// <para>The cohort still has the final say: the account must be a member of an active campaign that
    /// may act on it right now. A report that fails that check is dropped rather than trusted.</para>
    /// </summary>
    public async Task RecordActionedAsync(
        Guid broadcasterId,
        string skeleton,
        string accountId,
        SpamDefenseSettings settings,
        CancellationToken ct = default
    )
    {
        DateTimeOffset now = _time.GetUtcNow();
        SpamCampaignRecord? record = await FindActiveRecordAsync(broadcasterId, skeleton, now, ct);
        if (record is null)
            return;

        CampaignCohort cohort = Rehydrate(record, ThresholdsFrom(settings));
        if (!cohort.MayActOn(accountId, now))
            return;

        cohort.RecordAction(accountId);
        record.ActionedAccountIds = Join(cohort.ActionedAccounts);
        record.ActionedCount = cohort.ActionedAccounts.Count;
        await _db.SaveChangesAsync(ct);
    }

    private async Task<SpamCampaignRecord?> FindActiveRecordAsync(
        Guid broadcasterId,
        string skeleton,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        await _db
            .SpamCampaigns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && c.Skeleton == skeleton
                    && c.DeletedAt == null
                    && c.ExpiresAt > now.UtcDateTime,
                ct
            );

    private static CampaignCohort Rehydrate(
        SpamCampaignRecord record,
        CohortThresholds thresholds
    ) =>
        CampaignCohort.Rehydrate(
            record.Skeleton,
            AsUtc(record.FirstSeenAt),
            AsUtc(record.ExpiresAt),
            Split(record.MemberAccountIds),
            Split(record.StandingAccountIds),
            Split(record.ActionedAccountIds),
            record.Verdict,
            record.IsDequalified,
            record.QualifiedAt is null ? null : AsUtc(record.QualifiedAt.Value),
            record.MayContributeToNetwork,
            thresholds
        );

    /// <summary>
    /// Promote a confirmed campaign into the corpus, or withdraw it when the cohort is exonerated.
    ///
    /// <para>Two guards, and both matter more than the promotion itself. A cohort that ever included a
    /// viewer with standing is <b>never</b> contributed, because a false signature propagated to every
    /// subscriber is the worst outcome this system can produce. And a de-qualification WITHDRAWS the
    /// entry rather than leaving it: the premise it was added under no longer holds, and a corpus that
    /// only ever grows is one that slowly starts deleting a community's own catchphrases.</para>
    /// </summary>
    private async Task SyncSignatureAsync(
        CampaignCohort cohort,
        DateTimeOffset now,
        bool wasReversed,
        CancellationToken ct
    )
    {
        SpamSignature? existing = await _db.SpamSignatures.FirstOrDefaultAsync(
            sig =>
                sig.Kind == SignatureKind.Skeleton
                && sig.Value == cohort.Skeleton
                && sig.DeletedAt == null,
            ct
        );

        // Withdrawal has TWO triggers, and the second one is easy to miss: the cohort qualified and was
        // contributed BEFORE a standing viewer showed up. "Never contributed" has to mean never, which
        // includes retracting an entry the moment the cohort stops being eligible — otherwise the
        // guarantee holds only for regulars who happened to arrive early.
        bool noLongerEligible = !cohort.MayContributeToNetwork;
        if (wasReversed || noLongerEligible)
        {
            if (existing is not null && existing.Source == SignatureSource.Local)
                existing.WithdrawnAt = now.UtcDateTime;
            return;
        }

        if (cohort.Verdict != CohortVerdict.Campaign)
            return;

        if (existing is null)
        {
            _db.SpamSignatures.Add(
                new SpamSignature
                {
                    Kind = SignatureKind.Skeleton,
                    Value = cohort.Skeleton,
                    Source = SignatureSource.Local,
                    // Locally confirmed on our own evidence, so it is not quarantined HERE. Quarantine
                    // is for entries arriving from somebody else's instance.
                    IsQuarantined = false,
                    Corroborations = 1,
                    FirstSeenAt = now.UtcDateTime,
                    LastConfirmedAt = now.UtcDateTime,
                }
            );
            return;
        }

        existing.LastConfirmedAt = now.UtcDateTime;
        // WithdrawnAt is left as is: a withdrawn signature is not resurrected by a later cohort.
    }

    private void Persist(
        SpamCampaignRecord record,
        CampaignCohort cohort,
        DateTimeOffset now,
        CampaignReversal? reversal,
        CampaignRestorationOutcome? restoration
    )
    {
        record.Verdict = cohort.Verdict;
        record.IsDequalified = cohort.IsDequalified;
        record.QualifiedAt = cohort.QualifiedAt?.UtcDateTime;
        record.ExpiresAt = cohort.ExpiresAt.UtcDateTime;
        record.MayContributeToNetwork = cohort.MayContributeToNetwork;
        record.QualificationCount = cohort.QualificationSet.Count;
        record.ActionableCount = cohort.ActionSet.Count;
        record.ActionedCount = cohort.ActionedAccounts.Count;
        record.NoStandingShare = cohort.NoStandingShare;
        record.MemberAccountIds = Join(cohort.QualificationSet);
        record.StandingAccountIds = Join(cohort.StandingMembers);
        record.ActionedAccountIds = Join(cohort.ActionedAccounts);
        record.LastSeenAt = now.UtcDateTime;

        if (restoration is null)
            return;

        // The audit trail is written regardless of outcome: who attempted it, how many actually came
        // back, and — when it was not everyone — exactly who is still actioned. A silent partial
        // restore is the defect this replaces; recording the shortfall is what makes it not silent.
        record.RestoredAccountCount = restoration.Restored.Count;
        record.RestorationFailedAccountIds = Join(restoration.Failed);
        record.ReversedByActorId = SpamCampaignReversalExecutor.SystemActorId;

        // ReversedAt/ReversalReason mean "none of this campaign's own actions still stand". Stamping
        // them on a partial restore would claim a clean reversal that did not happen — exactly the
        // defect this fixes, just moved one layer down.
        if (restoration.IsComplete)
        {
            record.ReversedAt = now.UtcDateTime;
            record.ReversalReason =
                reversal!.OperatorMessage + HeldSentence(restoration.Held.Count);
        }
    }

    private static string HeldSentence(int heldCount) =>
        heldCount switch
        {
            0 => string.Empty,
            1 => " 1 account stays banned: a mass ban or network nuke still holds it.",
            _ => $" {heldCount} accounts stay banned: a mass ban or network nuke still holds them.",
        };

    private static CohortThresholds ThresholdsFrom(SpamDefenseSettings settings) =>
        new()
        {
            QualifyNoStandingShare = settings.QualifyNoStandingShare,
            DequalifyNoStandingShare = settings.DequalifyNoStandingShare,
            MinimumDistinctAccounts = settings.MinimumCohortSize,
            Window = TimeSpan.FromSeconds(settings.WindowSeconds),
            MaximumWindow = TimeSpan.FromSeconds(settings.MaxWindowSeconds),
            ActionDelay = TimeSpan.FromSeconds(settings.ActionDelaySeconds),
        };

    /// <summary>
    /// Read a stored timestamp back as UTC.
    ///
    /// <para>Not decoration: a <see cref="DateTime"/> round-tripped through the provider comes back with
    /// <see cref="DateTimeKind.Unspecified"/>, and the implicit conversion to
    /// <see cref="DateTimeOffset"/> then applies the machine's LOCAL offset. On any host that is not at
    /// UTC that silently shifts every window and every action-delay clock by hours — cohorts stop
    /// matching their own rows, and the head start either never elapses or elapses instantly.</para>
    /// </summary>
    private static DateTimeOffset AsUtc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static IEnumerable<string> Split(string value) =>
        string.IsNullOrEmpty(value) switch
        {
            true => [],
            false => value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            ),
        };

    private static string Join(IEnumerable<string> values) => string.Join(',', values);
}
