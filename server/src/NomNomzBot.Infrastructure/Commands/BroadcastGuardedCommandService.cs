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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>Every command save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedCommandService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ICommandService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : ICommandService
{
    public Task<Result<CommandDto>> CreateAsync(
        string broadcasterId,
        CreateCommandDto request,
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

    public Task<Result<CommandDto>> UpdateAsync(
        string broadcasterId,
        string commandName,
        UpdateCommandDto request,
        CancellationToken cancellationToken = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        string name = commandName.ToLowerInvariant();
        // The name of a command is what a viewer types, so it is not free.
        TriggerUpdate update = new(
            request,
            request.Target,
            request.PipelineId,
            nameof(request.Description)
        );
        return guard
            .CheckUpdateAsync(
                channel,
                db.Commands.Where(row =>
                    row.BroadcasterId == channel && row.NameNormalized == name
                ),
                update,
                cancellationToken
            )
            .ThenAsync(() =>
                inner.UpdateAsync(broadcasterId, commandName, request, cancellationToken)
            );
    }

    public Task<Result> DeleteAsync(
        string broadcasterId,
        string commandName,
        string? actorId = null,
        CancellationToken cancellationToken = default
    ) => inner.DeleteAsync(broadcasterId, commandName, actorId, cancellationToken);

    public Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        string broadcasterId,
        string commandName,
        CancellationToken cancellationToken = default
    ) => inner.GetDeleteBlastRadiusAsync(broadcasterId, commandName, cancellationToken);

    public Task<Result<CommandDto>> GetAsync(
        string broadcasterId,
        string commandName,
        CancellationToken cancellationToken = default
    ) => inner.GetAsync(broadcasterId, commandName, cancellationToken);

    public Task<Result<PagedList<CommandListItem>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    ) => inner.ListAsync(broadcasterId, pagination, cancellationToken);
}
