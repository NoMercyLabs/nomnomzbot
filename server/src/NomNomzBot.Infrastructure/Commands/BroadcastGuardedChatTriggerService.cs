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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>Every chat trigger save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedChatTriggerService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IChatTriggerService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IChatTriggerService
{
    public Task<Result<ChatTriggerDto>> CreateAsync(
        string broadcasterId,
        CreateChatTriggerRequest request,
        CancellationToken cancellationToken = default
    ) =>
        guard
            .CheckNewAsync(
                BroadcastPipelineGuard.ChannelOf(broadcasterId),
                request.Target,
                request.PipelineId,
                cancellationToken
            )
            .ThenAsync(() => inner.CreateAsync(broadcasterId, request, cancellationToken));

    public Task<Result<ChatTriggerDto>> UpdateAsync(
        string broadcasterId,
        Guid triggerId,
        UpdateChatTriggerRequest request,
        CancellationToken cancellationToken = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        return guard
            .CheckUpdateAsync(
                channel,
                db.ChatTriggers.Where(row => row.BroadcasterId == channel && row.Id == triggerId),
                new(request, request.Target, request.PipelineId),
                cancellationToken
            )
            .ThenAsync(() =>
                inner.UpdateAsync(broadcasterId, triggerId, request, cancellationToken)
            );
    }

    public Task<Result<IReadOnlyList<ChatTriggerDto>>> ListAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) => inner.ListAsync(broadcasterId, cancellationToken);

    public Task<Result> DeleteAsync(
        string broadcasterId,
        Guid triggerId,
        CancellationToken cancellationToken = default
    ) => inner.DeleteAsync(broadcasterId, triggerId, cancellationToken);
}
