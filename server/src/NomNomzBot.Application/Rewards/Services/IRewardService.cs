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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Rewards.Dtos;

namespace NomNomzBot.Application.Rewards.Services;

/// <summary>
/// Application service for managing channel point rewards and their actions.
/// </summary>
public interface IRewardService
{
    /// <summary>
    /// Create a new reward. By default this creates it on Twitch too (Helix first, fail closed on refusal) —
    /// a reward that only ever exists in our own table is never redeemable. Set <paramref name="pushToTwitch"/>
    /// to <c>false</c> only for a bulk/offline path (bundle import) that deliberately trades "live immediately"
    /// for "never blocked by Helix being down"; that path is responsible for getting the reward onto Twitch
    /// itself afterward (e.g. via the channel's existing sync/recreate action).
    /// </summary>
    Task<Result<RewardDetail>> CreateAsync(
        string broadcasterId,
        CreateRewardRequest request,
        bool pushToTwitch = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>Update an existing reward.</summary>
    Task<Result<RewardDetail>> UpdateAsync(
        string broadcasterId,
        string rewardId,
        UpdateRewardRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Delete a reward.</summary>
    Task<Result> DeleteAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this reward (S-CONSEQ): the redemption-queue rows and the
    /// live redemption countdowns that carry its Twitch reward id. A reward never synced to Twitch has no
    /// <c>TwitchRewardId</c>, so nothing can reference it — that is a genuine, verified zero, not a skipped
    /// check. Returns a failure when the reward does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Whether the channel owner is a Twitch Affiliate or Partner, which channel points need.</summary>
    Task<Result<RewardAvailability>> GetAvailabilityAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>List all rewards for a channel with pagination.</summary>
    Task<Result<PagedList<RewardDetail>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The channel-points redemption queue for a channel (newest first), optionally filtered to a single
    /// <paramref name="status"/> (<c>unfulfilled</c> for the pending queue). Reads the journal-folded read model.
    /// </summary>
    Task<Result<PagedList<RedemptionListItem>>> ListRedemptionsAsync(
        string broadcasterId,
        string? status,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The newest redemption of one viewer that still waits. <paramref name="userId"/> is the viewer's id on
    /// <paramref name="platform"/>. <c>NOT_FOUND</c> when none of theirs waits.
    /// </summary>
    Task<Result<WaitingRedemption>> FindWaitingRedemptionAsync(
        Guid broadcasterId,
        string userId,
        string platform,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Fulfil or refund a queued redemption via Helix (<paramref name="twitchStatus"/> = <c>FULFILLED</c> or
    /// <c>CANCELED</c>), then reflect the new status in the local queue read model. Addressed by the redemption id;
    /// the reward id Helix requires is resolved from the read model. A caller that already knows the reward (a
    /// pipeline triggered by the redemption itself) passes <paramref name="rewardId"/>: the read model is folded
    /// from the journal asynchronously and may not hold the row yet, so with the row missing the supplied reward
    /// id addresses Helix directly and the optimistic local update is skipped (the EventSub redemption.update
    /// folds the status later).
    /// </summary>
    Task<Result> SetRedemptionStatusAsync(
        string broadcasterId,
        string redemptionId,
        string twitchStatus,
        string? rewardId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get a single reward by ID.</summary>
    Task<Result<RewardDetail>> GetAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Sync local rewards with the bot's MANAGED Twitch channel point rewards (only the rewards this
    /// client_id created). Reconciliation only — does not pull externally-created rewards.
    /// </summary>
    Task<Result> SyncWithTwitchAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Import ALL of the channel's Twitch channel-point rewards into the local table — including externally
    /// created ones (Twitch UI / other apps) that this client_id cannot manage. Each imported reward records
    /// whether the bot can manage it (<see cref="Domain.Rewards.Entities.Reward.IsManageable"/>), so the
    /// dashboard can offer edit/delete only where Twitch actually permits it. Upserts by Twitch id, then by
    /// title, else creates — the same reconciliation as sync, widened to the unmanaged set.
    /// </summary>
    Task<Result> ImportFromTwitchAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Convert an external (non-manageable) reward to bot-controlled by RECREATING an equivalent reward under
    /// the bot's own Twitch client — Twitch does not allow taking over a reward another client_id created.
    /// Copies title/cost/prompt/enabled to a new Helix reward and re-points the SAME local row at it (new Twitch
    /// id, <c>IsManageable = true</c>), so everything configured on the reward carries over. Fails when the
    /// target reward is already bot-manageable (nothing to convert).
    /// </summary>
    Task<Result<RewardDetail>> RecreateUnderBotAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    );
}
