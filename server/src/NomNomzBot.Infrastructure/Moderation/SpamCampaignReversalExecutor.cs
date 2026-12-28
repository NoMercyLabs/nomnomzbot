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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation.MassBan;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// What one restoration attempt actually achieved, account by account — never a single boolean, because
/// a campaign can touch many accounts and a caller must be able to tell "all of them" from "most of
/// them" (spam-defense.md §L3.0).
/// </summary>
/// <param name="Restored">Accounts the platform confirmed as unbanned/un-timed-out.</param>
/// <param name="Failed">Accounts the platform refused to restore — still actioned.</param>
/// <param name="RefusalReason">The first answer given for a failed account; null when none failed.</param>
public sealed record CampaignRestorationOutcome(
    IReadOnlyCollection<string> Restored,
    IReadOnlyCollection<string> Failed,
    string? RefusalReason = null
)
{
    /// <summary>Accounts that stay banned because a mass ban or network nuke still holds them.</summary>
    public IReadOnlyCollection<string> Held { get; init; } = [];

    /// <summary>True only when the platform refused no account. A partial result is not a success.</summary>
    public bool IsComplete => Failed.Count == 0;
}

/// <summary>
/// Carries out a <see cref="Domain.Moderation.SpamDefense.CampaignReversal"/> for real (spam-defense.md
/// §L3.0): unbans/un-times-out every account a de-qualified campaign actioned.
///
/// <para>Split out of <see cref="SpamCorrelationService"/> for the same reason
/// <see cref="SpamEnforcementExecutor"/> is split from the decision service: judging and acting carry
/// different risk, and keeping them apart is what lets correlation stay unit-testable with this type
/// simply substituted.</para>
///
/// <para>Restoration is issued as the CHANNEL'S OWN token (the broadcaster), mirroring
/// <see cref="SpamEnforcementExecutor"/>'s own timeout: the original action was the channel's automation
/// with no dashboard operator in the loop, so the undo has to come from the same place. Every call
/// carries <see cref="SystemActorId"/> as the moderator id so the mod log and this record's audit trail
/// both say the truth — a machine reversed this, not a person.</para>
///
/// <para>Accounts are restored one at a time via <see cref="IModerationService.UnbanAsync"/> — the same
/// sequential, awaited shape <see cref="Infrastructure.Moderation.NetworkNukeService"/> already uses for
/// its own many-channel fan-out, rather than firing every call concurrently at Twitch. A failure on one
/// account never stops the rest: every account gets its own attempt, and the caller is handed back
/// exactly who succeeded and who did not.</para>
/// </summary>
public sealed class SpamCampaignReversalExecutor
{
    /// <summary>
    /// The moderator id stamped on every automatic reversal, so Twitch's mod log and this record's own
    /// audit trail both name a machine rather than implying an operator acted.
    /// </summary>
    public const string SystemActorId = "system:spam-defense-auto-reverse";

    private readonly IApplicationDbContext _db;
    private readonly IModerationService _moderation;
    private readonly IActingModeratorResolverService _actingModerator;
    private readonly OwnBanUndo _ownBans;
    private readonly ILogger<SpamCampaignReversalExecutor> _logger;

    public SpamCampaignReversalExecutor(
        IApplicationDbContext db,
        IModerationService moderation,
        IActingModeratorResolverService actingModerator,
        OwnBanUndo ownBans,
        ILogger<SpamCampaignReversalExecutor> logger
    )
    {
        _db = db;
        _moderation = moderation;
        _actingModerator = actingModerator;
        _ownBans = ownBans;
        _logger = logger;
    }

    /// <summary>
    /// Restore every account in <paramref name="accountIds"/>. Never throws on a platform failure — each
    /// account's outcome is reported back instead, so the caller can decide honestly whether the
    /// campaign is actually clear. The caller saves the shared database context, and with it the hand-over
    /// of an account that stays banned.
    /// </summary>
    /// <param name="firstSeenAt">
    /// When the campaign began: the time of the ban for an account without a stored catch.
    /// </param>
    public async Task<CampaignRestorationOutcome> RestoreAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> accountIds,
        DateTime firstSeenAt,
        CancellationToken ct = default
    )
    {
        if (accountIds.Count == 0)
            return new CampaignRestorationOutcome([], []);

        // A channel that never signed up has a stub owner with no token: the undo signs as the same acting
        // moderator the ban was signed as.
        Result<ActingModerator> acting = await _actingModerator.ResolveAsync(broadcasterId, ct);
        if (acting.IsFailure)
        {
            _logger.LogWarning(
                "Spam defence could not restore {Count} account(s) in {BroadcasterId}: {Error}",
                accountIds.Count,
                broadcasterId,
                acting.ErrorMessage
            );
            return new CampaignRestorationOutcome([], [.. accountIds], acting.ErrorMessage);
        }

        List<string> restored = [];
        List<string> failed = [];
        List<string> held = [];
        string? refusal = null;
        foreach (string accountId in accountIds)
        {
            OwnBan ban = await FindOwnBanAsync(broadcasterId, accountId, firstSeenAt, ct);
            Result<string?> result = await _ownBans.UndoAsync(
                ban,
                async () =>
                    await _moderation.UnbanAsync(
                        broadcasterId.ToString(),
                        acting.Value.OperatorUserId,
                        accountId,
                        SystemActorId,
                        ct
                    ),
                ct
            );

            if (result.IsSuccess)
            {
                List<string> done = result.Value is null ? restored : held;
                done.Add(accountId);
            }
            else
            {
                failed.Add(accountId);
                refusal ??= result.ErrorMessage;
                _logger.LogWarning(
                    "Spam defence could not restore {Account} in {BroadcasterId}: {Error}",
                    accountId,
                    broadcasterId,
                    result.ErrorMessage
                );
            }
        }

        return new CampaignRestorationOutcome(restored, failed, refusal) { Held = held };
    }

    // The campaign does not store when it banned an account; the newest catch of that account does.
    private async Task<OwnBan> FindOwnBanAsync(
        Guid broadcasterId,
        string accountId,
        DateTime firstSeenAt,
        CancellationToken ct
    )
    {
        SpamDetection? detection = await _db
            .SpamDetections.IgnoreQueryFilters()
            .Where(row =>
                row.BroadcasterId == broadcasterId
                && row.SubjectPlatformUserId == accountId
                && row.DeletedAt == null
                && !row.WasDryRun
                && row.Outcome == SpamOutcome.DeleteAndEscalate
                && row.OverturnedAt == null
            )
            .OrderByDescending(row => row.DetectedAt)
            .FirstOrDefaultAsync(ct);
        return detection switch
        {
            null => new OwnBan(broadcasterId, AuthEnums.Platform.Twitch, accountId, firstSeenAt),
            _ => OwnBan.Of(detection),
        };
    }
}
