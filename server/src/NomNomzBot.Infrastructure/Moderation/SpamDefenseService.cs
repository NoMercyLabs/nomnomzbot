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

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The spam-defence stack, wired to a channel's settings and a sender's real history
/// (spam-defense.md §L0–§L5).
///
/// <para>The Domain layers are pure functions; everything stateful lives here — reading the policy,
/// working out what the sender has actually done in this channel, and writing the record. Keeping the
/// split that way is what let the layers be tested against the cases that matter rather than against a
/// database.</para>
/// </summary>
public sealed class SpamDefenseService : ISpamDefenseService
{
    /// <summary>The dry-run observation window a channel serves before it may act (spam-defense.md §6.2).</summary>
    private const int ObservationDays = 7;

    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _time;
    private readonly IModerationService _moderation;
    private readonly ICurrentTenantService _tenant;
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IFollowStateService _follows;
    private readonly StaffMessageEchoes _staffEchoes;
    private readonly OperatorModeratedSenders _moderatedSenders;
    private readonly ChatterJoinBurstTracker _joinBursts;
    private readonly IActingModeratorResolverService _actingModerator;
    private readonly OwnBanUndo _ownBans;
    private readonly IChannelRegistry? _channels;
    private readonly IEventBus? _eventBus;

    public SpamDefenseService(
        IApplicationDbContext db,
        TimeProvider time,
        IModerationService moderation,
        ICurrentTenantService tenant,
        ITwitchUsersApi twitchUsers,
        IFollowStateService follows,
        StaffMessageEchoes staffEchoes,
        OperatorModeratedSenders moderatedSenders,
        IActingModeratorResolverService actingModerator,
        OwnBanUndo ownBans,
        ChatterJoinBurstTracker? joinBursts = null,
        IChannelRegistry? channels = null,
        IEventBus? eventBus = null
    )
    {
        _eventBus = eventBus;
        _channels = channels;
        _actingModerator = actingModerator;
        _ownBans = ownBans;
        _joinBursts = joinBursts ?? new ChatterJoinBurstTracker();
        _staffEchoes = staffEchoes;
        _moderatedSenders = moderatedSenders;
        _db = db;
        _time = time;
        _moderation = moderation;
        _tenant = tenant;
        _twitchUsers = twitchUsers;
        _follows = follows;
    }

    /// <summary>
    /// The tenant id the PLATFORM-WIDE defaults are stored under.
    ///
    /// <para>A sentinel rather than a second table: the defaults are the same 22 values with the same
    /// bounds and the same validation, and giving them their own entity would mean two shapes that must
    /// be kept in step forever. <see cref="Guid.Empty"/> is not a real channel, so it cannot collide.</para>
    /// </summary>
    public static Guid PlatformDefaultsScope => Guid.Empty;

    public async Task<SpamDefenseSettings> GetSettingsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => await SettingsOfOwnerAsync(await OwnerChannelAsync(broadcasterId, ct), ct);

    /// <summary>The channel whose saved values count: the streamer sets them once for every linked chat.</summary>
    private async Task<Guid> OwnerChannelAsync(Guid broadcasterId, CancellationToken ct) =>
        (broadcasterId == PlatformDefaultsScope) switch
        {
            true => broadcasterId,
            false => await ConfigOwner.ResolveAsync(_channels, _db, broadcasterId, ct),
        };

    private async Task<SpamDefenseSettings> SettingsOfOwnerAsync(
        Guid ownerChannelId,
        CancellationToken ct
    )
    {
        SpamDefensePolicy? stored = await LoadPolicyAsync(ownerChannelId, track: false, ct);
        if (stored is not null)
            return stored.ToSettings();

        // A channel that has never been configured TRACKS the platform defaults, so an admin changing
        // them moves every untouched channel with it (§6). Falling straight through to the shipped
        // constants would make the admin page a lie.
        if (ownerChannelId != PlatformDefaultsScope)
        {
            SpamDefensePolicy? defaults = await LoadPolicyAsync(
                PlatformDefaultsScope,
                track: false,
                ct
            );
            if (defaults is not null)
                return defaults.ToSettings();
        }

        return new SpamDefenseSettings();
    }

    public async Task<Result<SpamDefenseSettings>> UpdateSettingsAsync(
        Guid broadcasterId,
        SpamDefenseSettings settings,
        CancellationToken ct = default
    )
    {
        Result<SpamDefenseSettings>? refused = Refuse(settings);
        if (refused is not null)
            return refused;

        bool wasEnabled = (await GetSettingsAsync(broadcasterId, ct)).IsEnabled;
        SpamDefensePolicy? policy = await LoadPolicyAsync(broadcasterId, track: true, ct);
        if (policy is null)
        {
            policy = new SpamDefensePolicy { BroadcasterId = broadcasterId };
            _db.SpamDefensePolicies.Add(policy);
        }

        policy.ApplySettings(settings);

        // The seven-day observation clock starts the first time the stack is switched on (§6.2). A channel
        // that tracked the enabled defaults has been observing since it was onboarded, so its first save
        // does not restart the clock; a channel that had the stack off starts it now.
        if (settings.IsEnabled && policy.EnforcementEligibleAt is null)
            policy.EnforcementEligibleAt =
                (wasEnabled ? await ChannelCreatedAtAsync(broadcasterId, ct) : null)?.AddDays(
                    ObservationDays
                ) ?? _time.GetUtcNow().UtcDateTime.AddDays(ObservationDays);

        await SaveOutsideTheTenantWhenPlatformScopedAsync(broadcasterId, ct);
        return Result.Success(policy.ToSettings());
    }

    /// <summary>
    /// The platform-defaults row carries the <see cref="PlatformDefaultsScope"/> sentinel on purpose, but the
    /// tenant-stamp interceptor treats an added tenant-scoped row with an empty broadcaster as "forgot to set"
    /// and rewrites it to the ambient tenant. An admin who owns a channel reaches this from a request whose
    /// ambient tenant IS their own channel, so the first platform save would land as that channel's own policy
    /// (or collide with it). Saving with the ambient tenant cleared keeps the sentinel; it is restored after.
    /// </summary>
    private async Task SaveOutsideTheTenantWhenPlatformScopedAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (broadcasterId != PlatformDefaultsScope || !_tenant.HasTenant)
        {
            await _db.SaveChangesAsync(ct);
            return;
        }

        Guid ambient = _tenant.BroadcasterId!.Value;
        _tenant.Clear();
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        finally
        {
            _tenant.SetTenant(ambient);
        }
    }

    public async Task<SpamDefensePolicyDto> GetPolicyAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Guid ownerChannelId = await OwnerChannelAsync(broadcasterId, ct);
        SpamDefensePolicy? stored = await LoadPolicyAsync(ownerChannelId, track: false, ct);
        // The page shows what actually runs for this channel — its owner's pinned row, else the platform
        // defaults it tracks — not the shipped constants a tracking channel may never have seen.
        SpamDefenseSettings effective =
            stored?.ToSettings() ?? await SettingsOfOwnerAsync(ownerChannelId, ct);

        return new SpamDefensePolicyDto(
            effective,
            SpamSettingCatalogue
                .All.Select(d => new SpamSettingDescriptorDto(
                    d.Key,
                    d.Group,
                    d.LabelKey,
                    d.ExplanationKey,
                    d.CostKey,
                    d.Minimum,
                    d.Maximum,
                    d.IsToggle,
                    d.PendingSlice,
                    d.InactiveReasonKey
                ))
                .ToList(),
            SpamSettingCatalogue
                .Invariants.Select(decision => new SpamInvariantDto(
                    decision,
                    SpamSettingCatalogue.GuaranteeKey(decision)
                ))
                .ToList(),
            await EnforcementEligibleAtAsync(ownerChannelId, ct),
            // Whether this channel has chosen its own values or is still tracking the shipped
            // defaults. The dashboard shows the difference so nobody mistakes a default for a decision.
            stored is not null
        );
    }

    public async Task<IReadOnlyList<SpamDetectionDto>> GetDetectionsAsync(
        Guid broadcasterId,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default
    )
    {
        int skip = (Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 200);

        List<SpamDetectionDto> rows = await _db
            .SpamDetections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(d =>
                d.BroadcasterId == broadcasterId
                && d.DeletedAt == null
                && d.WouldHaveBeen != SpamOutcome.None
            )
            .OrderByDescending(d => d.DetectedAt)
            .ThenByDescending(d => d.Id)
            .Skip(skip)
            .Take(Math.Clamp(pageSize, 1, 200))
            .Select(d => new SpamDetectionDto(
                d.Id,
                d.SubjectPlatformUserId,
                d.SubjectDisplayName,
                d.Provider,
                d.MessageId,
                d.MessageText,
                d.Signals,
                d.Confidence,
                d.Tier,
                d.Outcome,
                d.WouldHaveBeen,
                d.WasDryRun,
                d.Reason,
                d.OverturnedAt,
                d.DetectedAt,
                null
            ))
            .ToListAsync(ct);

        // Lists and nukes are Twitch only: the same number on another platform is somebody else.
        static bool CanBeHeld(SpamDetectionDto row) =>
            row is { OverturnedAt: not null, Provider: AuthEnums.Platform.Twitch };

        Dictionary<string, string> holders = await _ownBans.FindHoldersAsync(
            broadcasterId,
            [.. rows.Where(CanBeHeld).Select(row => row.SubjectPlatformUserId).Distinct()],
            ct
        );
        return
        [
            .. rows.Select(row =>
                CanBeHeld(row) switch
                {
                    true => row with
                    {
                        HeldBy = holders.GetValueOrDefault(row.SubjectPlatformUserId),
                    },
                    false => row,
                }
            ),
        ];
    }

    public async Task<Result> OverturnDetectionAsync(
        Guid broadcasterId,
        Guid detectionId,
        Guid operatorUserId,
        CancellationToken ct = default
    )
    {
        SpamDetection? detection = await _db
            .SpamDetections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                d => d.Id == detectionId && d.BroadcasterId == broadcasterId && d.DeletedAt == null,
                ct
            );

        if (detection is null)
            return Result.Failure(
                "This spam catch is no longer in the list.",
                errorCode: "spam.detection.not_found"
            );

        if (detection.OverturnedAt is not null)
            return Result.Failure("Already overturned.", "VALIDATION_FAILED");

        // The reversal is attempted BEFORE anything on the row is stamped — same ordering as the
        // platform-wide trust & safety desk (TrustSafetyReviewService.OverturnAsync, S-ADMIN-8a): a
        // failed unban must leave the detection exactly as it was, never claiming a reversal that did
        // not actually happen. Signed with the acting moderator's OWN token so Twitch attributes it to
        // them and it works on any channel they moderate.
        // A catch that never touched the account (watch-only, a flag, a deleted message) has nothing to
        // lift: an unban there could only undo a ban a moderator placed for another reason.
        bool punishedAccount =
            detection is { WasDryRun: false, Outcome: SpamOutcome.DeleteAndEscalate };
        OwnBan ban = OwnBan.Of(detection);
        string? holder = null;
        if (punishedAccount)
        {
            Result<string?> reversal = await UndoOwnBanAsync(ban, operatorUserId, ct);
            if (reversal.IsFailure)
                return Result.Failure(
                    $"Could not reverse the automatic action: {reversal.ErrorMessage}",
                    "REVERSAL_FAILED"
                );
            holder = reversal.Value;
        }

        detection.OverturnedAt = _time.GetUtcNow().UtcDateTime;
        detection.OverturnedByUserId = operatorUserId;
        if (holder is not null)
        {
            Result recorded = await _ownBans.RecordKeptAsync(ban, holder, operatorUserId, ct);
            if (recorded.IsFailure)
                return recorded;
        }
        await _db.SaveChangesAsync(ct);
        await PublishCatchesChangedAsync(broadcasterId, "overturned", ct);
        return Result.Success();
    }

    // Signed with the token of the moderator who asked for the undo.
    private Task<Result<string?>> UndoOwnBanAsync(
        OwnBan ban,
        Guid operatorUserId,
        CancellationToken ct
    ) =>
        _ownBans.UndoAsync(
            ban,
            async () =>
                await _moderation.UnbanAsync(
                    ban.ChannelId.ToString(),
                    operatorUserId,
                    ban.UserId,
                    operatorUserId.ToString(),
                    ct
                ),
            ct
        );

    // Another moderator with the page open sees the change at once.
    private Task PublishCatchesChangedAsync(
        Guid broadcasterId,
        string action,
        CancellationToken ct
    ) =>
        _eventBus?.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "spam-catches",
                Action = action,
            },
            ct
        ) ?? Task.CompletedTask;

    public async Task<IReadOnlyList<SpamCampaignDto>> GetCampaignsAsync(
        Guid broadcasterId,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default
    )
    {
        int size = Math.Clamp(pageSize, 1, 200);

        return await _db
            .SpamCampaigns.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.BroadcasterId == broadcasterId && c.DeletedAt == null)
            .OrderByDescending(c => c.LastSeenAt)
            .Skip((Math.Max(page, 1) - 1) * size)
            .Take(size)
            .Select(c => new SpamCampaignDto(
                c.Id,
                c.Skeleton,
                c.Verdict,
                c.QualificationCount,
                c.ActionableCount,
                c.ActionedCount,
                c.NoStandingShare,
                c.MayContributeToNetwork,
                c.ReversedAt,
                c.ReversalReason,
                c.ReversedByActorId,
                c.RestoredAccountCount,
                c.RestorationFailedAccountIds,
                c.FirstSeenAt,
                c.LastSeenAt
            ))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FollowBotBlockDto>> GetFollowBotBlocksAsync(
        Guid broadcasterId,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default
    )
    {
        int size = Math.Clamp(pageSize, 1, 200);

        List<FollowBotBlockDto> rows = await _db
            .FollowBotBlocks.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(b => b.BroadcasterId == broadcasterId && b.DeletedAt == null)
            // Every row of a batch has the same time, so the batch and the id keep a page from repeating a row.
            .OrderByDescending(b => b.BlockedAt)
            .ThenBy(b => b.BatchId)
            .ThenBy(b => b.Id)
            .Skip((Math.Max(page, 1) - 1) * size)
            .Take(size)
            .Select(b => new FollowBotBlockDto(
                b.Id,
                b.BatchId,
                b.SubjectPlatformUserId,
                b.SubjectUsername,
                b.Indicators,
                b.BatchExamined,
                b.RestoredAt,
                b.BlockedAt,
                b.WasDryRun,
                null
            ))
            .ToListAsync(ct);

        IEnumerable<FollowBotBlockDto> undone = rows.Where(row => row.RestoredAt is not null);
        Dictionary<string, string> holders = await _ownBans.FindHoldersAsync(
            broadcasterId,
            [.. undone.Select(row => row.SubjectPlatformUserId).Distinct()],
            ct
        );
        return
        [
            .. rows.Select(row =>
                (row.RestoredAt is null) switch
                {
                    true => row,
                    false => row with
                    {
                        HeldBy = holders.GetValueOrDefault(row.SubjectPlatformUserId),
                    },
                }
            ),
        ];
    }

    public async Task<Result<FollowBotRestoreDto>> RestoreFollowBotBatchAsync(
        Guid broadcasterId,
        Guid batchId,
        Guid operatorUserId,
        CancellationToken ct = default
    )
    {
        List<FollowBotBlock> blocks = await _db
            .FollowBotBlocks.IgnoreQueryFilters()
            .Where(b =>
                b.BroadcasterId == broadcasterId
                && b.BatchId == batchId
                && b.DeletedAt == null
                && b.RestoredAt == null
            )
            .ToListAsync(ct);

        if (blocks.Count == 0)
            return Result.Failure<FollowBotRestoreDto>(
                "This group has no account left to restore.",
                errorCode: "NOT_FOUND"
            );

        // A row is stamped restored only once the Twitch block and ban are really lifted. A dry-run row
        // never made either, so there is nothing to lift; a refused lift stays open so the operator can
        // retry the batch, and the count reports only what was actually undone.
        DateTime now = _time.GetUtcNow().UtcDateTime;
        int restored = 0;
        int held = 0;
        string? refusal = null;
        foreach (FollowBotBlock block in blocks)
        {
            if (!block.WasDryRun)
            {
                Result<string?> lifted = await LiftFollowBotBlockAsync(block, operatorUserId, ct);
                if (lifted.IsFailure)
                {
                    refusal ??= lifted.ErrorMessage;
                    continue;
                }
                if (lifted.Value is not null)
                    held++;
            }

            block.RestoredAt = now;
            restored++;
        }

        await _db.SaveChangesAsync(ct);
        if (restored > 0)
            await PublishCatchesChangedAsync(broadcasterId, "restored", ct);
        return (restored == 0) switch
        {
            true => Result.Failure<FollowBotRestoreDto>(
                refusal ?? "The platform gave no reason.",
                errorCode: "UPSTREAM_ERROR"
            ),
            false => Result.Success(
                new FollowBotRestoreDto(restored, blocks.Count - restored, held, refusal)
            ),
        };
    }

    // The sweep blocks the account and bans it, so both are lifted. Lifting one that is already gone
    // succeeds, so a retry after a half-done restore finishes it. The value is what keeps the account banned.
    private async Task<Result<string?>> LiftFollowBotBlockAsync(
        FollowBotBlock block,
        Guid operatorUserId,
        CancellationToken ct
    )
    {
        // The sweep runs on Twitch only.
        OwnBan ban = new(
            block.BroadcasterId,
            AuthEnums.Platform.Twitch,
            block.SubjectPlatformUserId,
            block.BlockedAt
        );
        Result<string?> undone = await UndoOwnBanAsync(ban, operatorUserId, ct);
        if (undone.IsFailure)
            return undone;

        Result unblocked = await _twitchUsers.UnblockUserAsync(ban.ChannelId, ban.UserId, ct);
        if (unblocked.IsFailure || undone.Value is not { } holder)
            return unblocked.WithValue<string?>(null);

        Result recorded = await _ownBans.RecordKeptAsync(ban, holder, operatorUserId, ct);
        return recorded.WithValue<string?>(holder);
    }

    public async Task<SpamEvaluationResult?> EvaluateAsync(
        SpamEvaluationRequest request,
        CancellationToken ct = default
    )
    {
        // Settings come from the owner; what a viewer did, and every row written, stays with this chat.
        Guid ownerChannelId = await OwnerChannelAsync(request.BroadcasterId, ct);
        SpamDefenseSettings settings = await SettingsOfOwnerAsync(ownerChannelId, ct);
        if (!settings.IsEnabled || string.IsNullOrWhiteSpace(request.Message))
            return null;

        // The streamer and the channel's moderators are never judged, and neither is a viewer repeating
        // what they just said: nothing is evaluated and no detection row is written.
        if (request.IsBroadcaster || request.IsModerator)
            return null;

        NormalizedMessage normalized = MessageNormalizer.Normalize(request.Message);
        if (await _staffEchoes.IsEchoAsync(request.BroadcasterId, normalized.Skeleton, ct))
            return null;

        IReadOnlyCollection<string> allowedDomains = await LoadAllowedDomainsAsync(
            ownerChannelId,
            ct
        );
        ContentEvaluation content = ContentSignals.Evaluate(
            normalized,
            request.Message,
            await BuildContentPolicyAsync(settings, allowedDomains, ct)
        );

        // A chatter's first message here is a join. A wave of joins over this channel's own baseline,
        // with no raid to explain it, is judged more closely (§L3): for that minute new accounts weigh
        // more, and a newcomer's weak signal is held. It never selects an account by itself.
        bool firstMessage = !await HasChattedBeforeAsync(request, ct);
        bool outsideARaid = firstMessage && !await RaidArrivedRecentlyAsync(request, ct);
        bool joinBurst =
            firstMessage
            && _joinBursts.Observe(
                request.BroadcasterId,
                request.PlatformUserId,
                _time.GetUtcNow(),
                settings.JoinBurstFactor
            )
            && outsideARaid;
        bool burstMinute =
            joinBurst
            || (
                !firstMessage
                && _joinBursts.IsBurst(request.BroadcasterId, _time.GetUtcNow())
                && !await RaidArrivedRecentlyAsync(request, ct)
            );
        AccountRiskWeights weights = burstMinute switch
        {
            true => AccountRiskWeights.DuringJoinBurst,
            false => AccountRiskWeights.Default,
        };

        (SpamTrustTier tier, AccountFacts facts, double coefficient) = await ResolveTierAsync(
            request,
            settings,
            ct,
            weights
        );
        bool shielded = TrustTierLadder.IsShieldedFromAutomatedAccountAction(tier);
        bool newcomerPitch =
            content.Signals.Contains(ContentSignal.AudiencePitch) && !shielded && outsideARaid;
        if (newcomerPitch)
            content = content with { Confidence = SpamConfidence.High };
        else if (
            !shielded
            && content.Confidence == SpamConfidence.Low
            && (joinBurst || coefficient >= weights.HoldWeakSignalAt)
        )
            content = content with { Confidence = SpamConfidence.Medium };

        // Enforcement switched on inside the observation window still only observes: the window is the
        // safety story (§6.2), so turning dry run off early cannot skip it.
        // A viewer-seller advert next to a storefront link is unmistakable, so it is acted on at once, even
        // inside the observation week and on a channel that never saved settings (Stoney, 2026-11-06). The
        // same goes for a newcomer's viewer pitch without a link (Stoney, 2026-11-28). A channel that
        // saved dry run ON PURPOSE keeps it: this overrides the untouched default only.
        AutomaticRemovalAuthority authority = await _actingModerator.AuthorityAsync(
            request.BroadcasterId,
            ct
        );
        bool sureMayAct =
            content.Confidence == SpamConfidence.High
            && authority != AutomaticRemovalAuthority.Nobody
            && !await ChannelChoseDryRunAsync(ownerChannelId, ct);
        bool certain =
            sureMayAct
            && (newcomerPitch || content.Signals.Contains(ContentSignal.SellingAudience));
        // A channel that is not signed up never agreed to any policy: under a yes, only sure spam is acted on.
        bool observing = authority switch
        {
            AutomaticRemovalAuthority.Channel => !certain
                && (settings.DryRun || await IsInObservationWindowAsync(ownerChannelId, ct)),
            _ => !sureMayAct,
        };
        // Claimed last: only a channel that may act uses up the minute's one alarm.
        bool startsLockdown =
            joinBurst
            && authority == AutomaticRemovalAuthority.Channel
            && await ChannelChoseToActAsync(ownerChannelId, ct)
            && _joinBursts.TryClaimAlarm(request.BroadcasterId, _time.GetUtcNow());

        // The capability floor (§L4). Established is immune (SD8): the check is not run for them at all,
        // so nothing a floor says can reach them. For everyone else an unearned capability lifts the
        // verdict to Medium and no further.
        IReadOnlyList<SpamCapability> unearned = TrustTierLadder.IsImmune(tier) switch
        {
            true => [],
            false => CapabilityGate.Unearned(
                request.Message,
                tier,
                settings.NonLatinScriptGate,
                allowedDomains
            ),
        };
        SpamConfidence confidence = CapabilityGate.RaiseConfidence(content.Confidence, unearned);
        IReadOnlyList<ContentSignal> signals = (unearned.Count == 0) switch
        {
            true => content.Signals,
            false => [.. content.Signals, ContentSignal.UnearnedCapability],
        };

        SpamDecision decision = SpamEnforcement.Decide(
            confidence,
            tier,
            observing,
            certain,
            knownBadLink: content.Signals.Contains(ContentSignal.MaliciousLink)
        );
        if (unearned.Count > 0)
            decision = decision with
            {
                Reason =
                    $"{decision.Reason} "
                    + CapabilityGate.Explain(
                        unearned,
                        CapabilityGate.FloorsFor(settings.NonLatinScriptGate)
                    ),
            };

        // The newcomer gate (a channel's own age limit) only ever raises a verdict: a message the content
        // layer already removes keeps its stricter outcome and its own reasons.
        AccountAgeGateVerdict? gate = (decision.WouldHaveBeen < SpamOutcome.DeleteAndQueue) switch
        {
            true => AccountAgeGate.Evaluate(settings, facts, tier),
            false => null,
        };
        if (gate is not null)
        {
            // A newcomer limit is never sure spam, so only a signed-up channel acts on it.
            decision = SpamEnforcement.Gate(
                gate,
                observing || authority != AutomaticRemovalAuthority.Channel
            );
            signals = [.. signals, ContentSignal.AccountAgeGate];
        }

        // Nothing fired and nothing to say: do not write a row per ordinary message. The detection log
        // is for verdicts a human might review, not a copy of chat.
        if (
            gate is null
            && confidence == SpamConfidence.Zero
            && decision.WouldHaveBeen == SpamOutcome.None
        )
            return new SpamEvaluationResult(
                decision,
                confidence,
                tier,
                signals,
                null,
                normalized.Skeleton,
                settings,
                StartsLockdown: startsLockdown
            );

        SpamDetection detection = new()
        {
            BroadcasterId = request.BroadcasterId,
            SubjectPlatformUserId = request.PlatformUserId,
            SubjectDisplayName = request.DisplayName,
            Provider = request.Provider,
            MessageId = request.MessageId,
            MessageText = Truncate(request.Message, 1000),
            Skeleton = Truncate(normalized.Skeleton, 1000),
            Signals = string.Join(',', signals),
            Confidence = confidence,
            Tier = tier,
            Outcome = decision.Outcome,
            WouldHaveBeen = decision.WouldHaveBeen,
            WasDryRun = decision.IsDryRun,
            Reason = Truncate(decision.Reason, 1000),
            DetectedAt = _time.GetUtcNow().UtcDateTime,
        };

        _db.SpamDetections.Add(detection);
        await _db.SaveChangesAsync(ct);

        return new SpamEvaluationResult(
            decision,
            confidence,
            tier,
            signals,
            detection.Id,
            normalized.Skeleton,
            settings,
            gate,
            startsLockdown
        );
    }

    public async Task RecordCampaignEscalationAsync(
        SpamEvaluationRequest request,
        SpamEvaluationResult evaluated,
        SpamDecision escalated,
        CancellationToken ct = default
    )
    {
        SpamDetection? detection = evaluated.DetectionId switch
        {
            { } id => await _db.SpamDetections.FirstOrDefaultAsync(d => d.Id == id, ct),
            _ => null,
        };

        if (detection is null)
        {
            detection = new SpamDetection
            {
                BroadcasterId = request.BroadcasterId,
                SubjectPlatformUserId = request.PlatformUserId,
                SubjectDisplayName = request.DisplayName,
                Provider = request.Provider,
                MessageId = request.MessageId,
                MessageText = Truncate(request.Message, 1000),
                Skeleton = Truncate(evaluated.Skeleton, 1000),
                Signals = string.Empty,
                Tier = evaluated.Tier,
                DetectedAt = _time.GetUtcNow().UtcDateTime,
            };
            _db.SpamDetections.Add(detection);
        }

        List<string> signals = detection
            .Signals.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        if (!signals.Contains(nameof(ContentSignal.CampaignMember)))
            signals.Add(nameof(ContentSignal.CampaignMember));

        detection.Signals = string.Join(',', signals);
        detection.Confidence = SpamConfidence.High;
        detection.Outcome = escalated.Outcome;
        detection.WouldHaveBeen = escalated.WouldHaveBeen;
        detection.WasDryRun = escalated.IsDryRun;
        detection.Reason = Truncate(escalated.Reason, 1000);

        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Load the corpus the content layer matches against.
    ///
    /// <para>Until this existed the corpus was always EMPTY, which meant corpus-match and near-duplicate
    /// — two of the six content signals, and the two that catch a known campaign — could never fire at
    /// all. A signal nothing can populate is a signal that does not exist.</para>
    ///
    /// <para>Only entries that may ACT are loaded. A quarantined signature from an unproven source stays
    /// out until enough independent reporters have corroborated it, which is the property that stops one
    /// bad contributor causing removals everywhere; a withdrawn one never comes back.</para>
    /// </summary>
    private async Task<ContentPolicy> BuildContentPolicyAsync(
        SpamDefenseSettings settings,
        IReadOnlyCollection<string> allowedDomains,
        CancellationToken ct
    )
    {
        List<SpamSignature> usable = await _db
            .SpamSignatures.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(sig =>
                sig.DeletedAt == null
                && sig.WithdrawnAt == null
                && (!sig.IsQuarantined || sig.Corroborations >= settings.RequiredCorroborations)
            )
            .ToListAsync(ct);

        return new ContentPolicy
        {
            NearDuplicateSimilarity = settings.NearDuplicateSimilarity,
            MinimumSkeletonLength = settings.MinimumSkeletonLength,
            AllowedDomains = allowedDomains,
            CorpusSkeletons =
            [
                .. usable.Where(sig => sig.Kind == SignatureKind.Skeleton).Select(sig => sig.Value),
            ],
            DeniedDomains =
            [
                .. usable.Where(sig => sig.Kind == SignatureKind.Domain).Select(sig => sig.Value),
            ],
        };
    }

    /// <summary>
    /// The hosts the streamer allowed in the channel's enabled link filters. A link to one of them is not an
    /// unearned link, so the spam check reads the same list the link filter does.
    /// </summary>
    private async Task<IReadOnlyCollection<string>> LoadAllowedDomainsAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<string?> policies = await _db
            .ChatFilters.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(f =>
                f.BroadcasterId == broadcasterId
                && f.DeletedAt == null
                && f.IsEnabled
                && f.FilterType == ChatFilterType.LinkPolicy
            )
            .Select(f => f.LinkPolicyJson)
            .ToListAsync(ct);

        return
        [
            .. policies
                .SelectMany(json => LinkPolicy.FromStoredJson(json).AllowedDomains)
                .Distinct(),
        ];
    }

    public async Task<SpamTrustTier> ResolveTrustTierAsync(
        Guid broadcasterId,
        string provider,
        string platformUserId,
        string displayName,
        bool isVip,
        bool isSubscriber,
        CancellationToken ct = default
    )
    {
        SpamDefenseSettings settings = await GetSettingsAsync(broadcasterId, ct);
        SpamEvaluationRequest request = new(
            broadcasterId,
            provider,
            string.Empty,
            platformUserId,
            displayName,
            string.Empty,
            false,
            false,
            isVip,
            isSubscriber
        );
        (SpamTrustTier tier, _, _) = await ResolveTierAsync(request, settings, ct);
        return tier;
    }

    /// <summary>
    /// Work out where the sender sits on the ladder, from what they have actually done in THIS channel.
    ///
    /// <para>Badges are read first because they are authoritative and free: a moderator, VIP or
    /// subscriber has standing by §L1.2 without a query. Everything else is earned from real history —
    /// when they first spoke here, how much they have said, and on how many separate days, which is the
    /// part that stops a burst of messages in one night from buying immunity.</para>
    /// </summary>
    private async Task<(
        SpamTrustTier Tier,
        AccountFacts Facts,
        double Coefficient
    )> ResolveTierAsync(
        SpamEvaluationRequest request,
        SpamDefenseSettings settings,
        CancellationToken ct,
        AccountRiskWeights? riskWeights = null
    )
    {
        // Twitch's own flag outranks a VIP badge: a restricted or monitored chatter is not waved through.
        // The table is Twitch-only, so an id from another platform matches nothing in it.
        bool isTwitch = request.Provider == AuthEnums.Platform.Twitch;
        string lowTrustStatus =
            await _db
                .ChannelLowTrustStatuses.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(s =>
                    isTwitch
                    && s.BroadcasterId == request.BroadcasterId
                    && s.TwitchUserId == request.PlatformUserId
                )
                .Select(s => s.Status)
                .FirstOrDefaultAsync(ct)
            ?? LowTrustStatuses.None;

        if (request.IsVip && lowTrustStatus == LowTrustStatuses.None)
            return (SpamTrustTier.Established, new AccountFacts(), 1.0);

        if (
            lowTrustStatus == LowTrustStatuses.None
            && request.Provider == AuthEnums.Platform.Twitch
            && await _moderatedSenders.IsModeratedByOwnerAsync(
                request.BroadcasterId,
                request.PlatformUserId,
                ct
            )
        )
            return (SpamTrustTier.Trusted, new AccountFacts(), 1.0);

        DateTime now = _time.GetUtcNow().UtcDateTime;

        IQueryable<Domain.Chat.Entities.ChatMessage> mine = _db
            .ChatMessages.IgnoreQueryFilters()
            .AsNoTracking()
            .WrittenByPeople()
            .Where(m =>
                m.BroadcasterId == request.BroadcasterId
                && m.Provider == request.Provider
                && m.UserId == request.PlatformUserId
                && m.DeletedAt == null
            );

        int messagesHere = await mine.CountAsync(ct);
        DateTime? firstHere =
            messagesHere == 0 ? null : await mine.MinAsync(m => (DateTime?)m.CreatedAt, ct);
        int distinctDays = (messagesHere == 0) switch
        {
            true => 0,
            false => await mine.Select(m => m.CreatedAt.Date).Distinct().CountAsync(ct),
        };

        // A strike only matters to someone with the history for a strike-free rung, so a newcomer's
        // line costs no strike queries.
        double daysSinceStrike = double.MaxValue;
        if (
            messagesHere
            >= Math.Min(
                TrustTierLadder.RegularMessageCount,
                settings.TrustThresholds.EstablishedMessages
            )
        )
            daysSinceStrike = UpheldStrikes.DaysSince(
                await UpheldStrikes.LastAsync(
                    _db,
                    request.BroadcasterId,
                    request.Provider,
                    [request.PlatformUserId],
                    ct
                ),
                request.PlatformUserId,
                now
            );

        ChannelParticipation participation = new()
        {
            DaysSinceFirstMessageHere = firstHere is null ? 0 : (now - firstHere.Value).TotalDays,
            MessagesHere = messagesHere,
            MessageCountHere = messagesHere,
            DistinctActiveDaysHere = distinctDays,
            DaysSinceLastUpheldStrike = daysSinceStrike,
        };

        // Watch time is the strongest standing signal we own (§L1.2): real seconds the viewer was
        // present, here and across every channel on this instance, from the watch projection.
        IQueryable<User> person = _db.UsersOnPlatform(request.Provider, request.PlatformUserId);
        IQueryable<ViewerProfile> profiles = _db
            .ViewerProfiles.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => person.Any(user => user.Id == p.ViewerUserId) && p.DeletedAt == null);
        long secondsHere = await profiles
            .Where(p => p.BroadcasterId == request.BroadcasterId)
            .SumAsync(p => p.TotalWatchSeconds, ct);
        long secondsInstance = await profiles.SumAsync(p => p.TotalWatchSeconds, ct);

        var account = await person
            .AsNoTracking()
            .Select(u => new { u.AccountCreatedAt, u.BroadcasterType })
            .FirstOrDefaultAsync(ct);
        DateTime? accountCreatedAt = account?.AccountCreatedAt;

        // An unknown account age stays unknown (the default) instead of being guessed, so it can never
        // weigh against the viewer.
        AccountFacts facts = new()
        {
            AccountAgeDays = (accountCreatedAt is null) switch
            {
                true => double.MaxValue,
                false => (now - accountCreatedAt.Value).TotalDays,
            },
            Follow = FollowState.Unknown,
            Username = request.DisplayName,
            IsSubscriberAnywhere = request.IsSubscriber,
            IsPartnerOrAffiliate = account?.BroadcasterType is "partner" or "affiliate",
            LowTrustStatus = lowTrustStatus,
            WatchTimeHoursThisChannel = TimeSpan.FromSeconds(secondsHere).TotalHours,
            WatchTimeHoursInstanceWide = TimeSpan.FromSeconds(secondsInstance).TotalHours,
        };

        AccountRiskAssessment risk = AccountRisk.Assess(
            facts,
            settings.SemiTrustedWatchHoursHere,
            settings.SemiTrustedWatchHoursInstance,
            riskWeights
        );

        TrustTierThresholds thresholds = settings.TrustThresholds;

        // The follow lookup is paid for (a Helix call), so it only runs when it can change the answer:
        // either the tier, or the follow limit of a viewer the newcomer gate would still measure.
        SpamTrustTier tierWithoutFollow = TrustTierLadder.Resolve(
            facts,
            participation,
            risk,
            thresholds
        );
        bool followFeedsGate =
            settings.FollowAgeGateDays > 0 && !AccountAgeGate.IsExempt(tierWithoutFollow);
        if (
            !followFeedsGate
            && !TrustTierLadder.FollowCanChangeTier(facts, participation, risk, thresholds)
        )
            return (tierWithoutFollow, facts, risk.Coefficient);

        FollowLookup follow = await _follows.ResolveAsync(
            request.BroadcasterId,
            request.Provider,
            request.PlatformUserId,
            ct
        );
        if (follow is { State: FollowState.Following, FollowedAt: not null })
            facts = facts with
            {
                Follow = FollowState.Following,
                FollowAgeHours = Math.Max(
                    0,
                    (now - follow.FollowedAt.Value.UtcDateTime).TotalHours
                ),
            };
        else if (follow.State == FollowState.NotFollowing)
            facts = facts with { Follow = FollowState.NotFollowing };

        // Scored again: the follow is known now, and not following is one of the marks.
        double coefficient = AccountRisk
            .Assess(
                facts,
                settings.SemiTrustedWatchHoursHere,
                settings.SemiTrustedWatchHoursInstance,
                riskWeights
            )
            .Coefficient;
        return (
            TrustTierLadder.Resolve(facts, participation, risk, thresholds),
            facts,
            coefficient
        );
    }

    /// <summary>
    /// When this channel may first act: its stamped clock, else seven days after it was onboarded (a channel
    /// that never saved settings tracks the enabled defaults, so it has been observing since then).
    /// </summary>
    private Task<DateTime?> EnforcementEligibleAtAsync(Guid broadcasterId, CancellationToken ct) =>
        SpamObservationWindow.EligibleAtAsync(_db, broadcasterId, ct);

    /// <summary>How long after an incoming raid a new voice may still be one of the raiders.</summary>
    private static readonly TimeSpan RaidArrivalWindow = TimeSpan.FromMinutes(10);

    /// <summary>True when this chatter has said something else here before this message.</summary>
    private Task<bool> HasChattedBeforeAsync(SpamEvaluationRequest request, CancellationToken ct) =>
        _db
            .ChatMessages.IgnoreQueryFilters()
            .WrittenByPeople()
            .AnyAsync(
                m =>
                    m.BroadcasterId == request.BroadcasterId
                    && m.Provider == request.Provider
                    && m.UserId == request.PlatformUserId
                    && m.Id != request.MessageId,
                ct
            );

    /// <summary>
    /// True when a raid just arrived. The raid is read from the saved chat notice: a channel the bot
    /// only moderates has no other raid record.
    /// </summary>
    private async Task<bool> RaidArrivedRecentlyAsync(
        SpamEvaluationRequest request,
        CancellationToken ct
    )
    {
        DateTime raidSince = _time.GetUtcNow().UtcDateTime - RaidArrivalWindow;
        return await _db
            .ChatMessages.IgnoreQueryFilters()
            .AnyAsync(
                m =>
                    m.BroadcasterId == request.BroadcasterId
                    && m.Kind == "notice"
                    && m.NoticeType == "raid"
                    && m.CreatedAt >= raidSince,
                ct
            );
    }

    private async Task<bool> ChannelChoseDryRunAsync(Guid broadcasterId, CancellationToken ct) =>
        await LoadPolicyAsync(broadcasterId, track: false, ct) is { DryRun: true };

    /// <summary>
    /// The channel's own yes to automatic action: it saved its settings with watch-only off, and its first
    /// seven days are over. A channel that only follows the platform defaults never gave that yes.
    /// </summary>
    private async Task<bool> ChannelChoseToActAsync(Guid ownerChannelId, CancellationToken ct) =>
        await LoadPolicyAsync(ownerChannelId, track: false, ct)
            is { IsEnabled: true, DryRun: false }
        && !await IsInObservationWindowAsync(ownerChannelId, ct);

    private Task<bool> IsInObservationWindowAsync(Guid broadcasterId, CancellationToken ct) =>
        SpamObservationWindow.IsActiveAsync(_db, _time, broadcasterId, ct);

    private Task<DateTime?> ChannelCreatedAtAsync(Guid broadcasterId, CancellationToken ct) =>
        _db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == broadcasterId)
            .Select(c => (DateTime?)c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task<SpamDefensePolicy?> LoadPolicyAsync(
        Guid broadcasterId,
        bool track,
        CancellationToken ct
    )
    {
        // Cross-tenant-safe: evaluation runs from EventSub handlers, outside a resolved-tenant request,
        // so the broadcaster is matched explicitly rather than relying on the ambient query filter.
        IQueryable<SpamDefensePolicy> query = _db.SpamDefensePolicies.IgnoreQueryFilters();
        if (!track)
            query = query.AsNoTracking();

        return await query.FirstOrDefaultAsync(
            p => p.BroadcasterId == broadcasterId && p.DeletedAt == null,
            ct
        );
    }

    /// <summary>
    /// Range-check every numeric setting against the catalogue that documents it, by reflection.
    ///
    /// <para>Driven from <see cref="SpamSettingCatalogue"/> rather than hand-written per field, so a
    /// knob added tomorrow is validated by the same bounds the dashboard shows for it — there is no
    /// second list to keep in step.</para>
    /// </summary>
    private static IReadOnlyList<(string Message, SpamSettingViolation Violation)> ValidateRanges(
        SpamDefenseSettings settings
    )
    {
        List<(string Message, SpamSettingViolation Violation)> violations = [];

        foreach (
            PropertyInfo property in typeof(SpamDefenseSettings).GetProperties(
                BindingFlags.Public | BindingFlags.Instance
            )
        )
        {
            if (property.PropertyType != typeof(int) && property.PropertyType != typeof(double))
                continue;

            SpamSettingDescriptor? descriptor = SpamSettingCatalogue.For(property.Name);
            if (descriptor?.Minimum is null || descriptor.Maximum is null)
                continue;

            double value = Convert.ToDouble(property.GetValue(settings));
            if (value < descriptor.Minimum.Value || value > descriptor.Maximum.Value)
                // The setting is named by its RESOURCE KEY, not by prose: the dashboard resolves it in
                // the operator's own language. A backend that returned "Fewest accounts must be
                // between 2 and 100" would show English to a Dutch streamer.
                violations.Add(
                    (
                        $"{descriptor.LabelKey}:{descriptor.Minimum}:{descriptor.Maximum}",
                        new SpamSettingViolation(
                            SpamSettingViolation.OutOfRange,
                            char.ToLowerInvariant(property.Name[0]) + property.Name[1..],
                            descriptor.Minimum,
                            descriptor.Maximum
                        )
                    )
                );
        }

        return violations;
    }

    /// <summary>
    /// Every refused field of a save, as one failure: the message keeps the resource keys, the error data
    /// names each field so the dashboard marks one line per field. Null when the save is acceptable.
    /// </summary>
    private static Result<SpamDefenseSettings>? Refuse(SpamDefenseSettings settings)
    {
        List<(string Message, SpamSettingViolation Violation)> violations =
        [
            .. ValidateRanges(settings),
        ];

        // The hysteresis band is a safety property, not a preference: if de-qualify ever met or
        // exceeded qualify, a cohort on the line would flap between actioning and reversing people.
        if (settings.DequalifyNoStandingShare >= settings.QualifyNoStandingShare)
            violations.Add(
                (
                    "spam_setting_dequalify_below_qualify",
                    new SpamSettingViolation(
                        SpamSettingViolation.DequalifyNotBelowQualify,
                        "dequalifyNoStandingShare"
                    )
                )
            );

        // A window cannot outlast its own hard cap, and a lockdown cannot outlast its ceiling: the
        // stored cap would silently win and the operator's number would never take effect.
        if (settings.MaxWindowSeconds < settings.WindowSeconds)
            violations.Add(
                (
                    "spam_setting_max_window_below_window",
                    new SpamSettingViolation(
                        SpamSettingViolation.MaxWindowBelowWindow,
                        "maxWindowSeconds"
                    )
                )
            );

        if (settings.LockdownMaxMinutes < settings.LockdownMinutes)
            violations.Add(
                (
                    "spam_setting_lockdown_max_below_lockdown",
                    new SpamSettingViolation(
                        SpamSettingViolation.LockdownMaxBelowLockdown,
                        "lockdownMaxMinutes"
                    )
                )
            );

        if (violations.Count == 0)
            return null;

        return Result.Failure<SpamDefenseSettings>(
            string.Join(' ', violations.Select(v => v.Message)),
            // VALIDATION_FAILED is the established code the API layer already maps to 400. Inventing
            // a new one meant it fell through to 500 — a client error reported as a server fault.
            errorCode: "VALIDATION_FAILED",
            errorData: new SpamSettingViolations([.. violations.Select(v => v.Violation)])
        );
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
