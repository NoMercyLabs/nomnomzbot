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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Rewards;

/// <summary>
/// Every reward save passes here before Twitch hears of it: see <see cref="BroadcastPipelineGuard"/>.
/// </summary>
public sealed class BroadcastGuardedRewardService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IRewardService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IRewardService
{
    public Task<Result<RewardDetail>> CreateAsync(
        string broadcasterId,
        CreateRewardRequest request,
        bool pushToTwitch = true,
        CancellationToken cancellationToken = default
    ) =>
        guard
            .CheckNewAsync(
                BroadcastPipelineGuard.ChannelOf(broadcasterId),
                request.Target,
                request.PipelineId,
                cancellationToken
            )
            .ThenAsync(() =>
                inner.CreateAsync(broadcasterId, request, pushToTwitch, cancellationToken)
            );

    public Task<Result<RewardDetail>> UpdateAsync(
        string broadcasterId,
        string rewardId,
        UpdateRewardRequest request,
        CancellationToken cancellationToken = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        _ = Guid.TryParse(rewardId, out Guid id);
        TriggerUpdate update = new(
            request,
            request.Target,
            request.PipelineId,
            nameof(request.Title),
            nameof(request.Prompt),
            nameof(request.BackgroundColor)
        );
        return guard
            .CheckUpdateAsync(
                channel,
                db.Rewards.Where(row => row.BroadcasterId == channel && row.Id == id),
                update,
                cancellationToken
            )
            .ThenAsync(() =>
                inner.UpdateAsync(broadcasterId, rewardId, request, cancellationToken)
            );
    }

    public Task<Result> DeleteAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    ) => inner.DeleteAsync(broadcasterId, rewardId, cancellationToken);

    public Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    ) => inner.GetDeleteBlastRadiusAsync(broadcasterId, rewardId, cancellationToken);

    public Task<Result<RewardAvailability>> GetAvailabilityAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) => inner.GetAvailabilityAsync(broadcasterId, cancellationToken);

    public Task<Result<PagedList<RewardDetail>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    ) => inner.ListAsync(broadcasterId, pagination, cancellationToken);

    public Task<Result<PagedList<RedemptionListItem>>> ListRedemptionsAsync(
        string broadcasterId,
        string? status,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    ) => inner.ListRedemptionsAsync(broadcasterId, status, pagination, cancellationToken);

    public Task<Result<WaitingRedemption>> FindWaitingRedemptionAsync(
        Guid broadcasterId,
        string userId,
        string platform,
        CancellationToken cancellationToken = default
    ) => inner.FindWaitingRedemptionAsync(broadcasterId, userId, platform, cancellationToken);

    public Task<Result> SetRedemptionStatusAsync(
        string broadcasterId,
        string redemptionId,
        string twitchStatus,
        string? rewardId = null,
        CancellationToken cancellationToken = default
    ) =>
        inner.SetRedemptionStatusAsync(
            broadcasterId,
            redemptionId,
            twitchStatus,
            rewardId,
            cancellationToken
        );

    public Task<Result<RewardDetail>> GetAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    ) => inner.GetAsync(broadcasterId, rewardId, cancellationToken);

    public Task<Result> SyncWithTwitchAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) => inner.SyncWithTwitchAsync(broadcasterId, cancellationToken);

    public Task<Result> ImportFromTwitchAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) => inner.ImportFromTwitchAsync(broadcasterId, cancellationToken);

    public Task<Result<RewardDetail>> RecreateUnderBotAsync(
        string broadcasterId,
        string rewardId,
        CancellationToken cancellationToken = default
    ) => inner.RecreateUnderBotAsync(broadcasterId, rewardId, cancellationToken);
}
