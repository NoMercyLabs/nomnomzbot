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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>Every chat filter save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedChatFilterService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IChatFilterService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IChatFilterService
{
    public Task<Result<ChatFilterDto>> CreateAsync(
        Guid broadcasterId,
        CreateChatFilterRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, request.Target, pipelineId: null, ct)
            .ThenAsync(() => inner.CreateAsync(broadcasterId, request, ct));

    public Task<Result<ChatFilterDto>> UpdateAsync(
        Guid broadcasterId,
        Guid filterId,
        UpdateChatFilterRequest request,
        CancellationToken ct = default
    )
    {
        // A link policy travels in two forms and is stored in one.
        UpdateChatFilterRequest asStored = request with
        {
            LinkPolicy = null,
            LinkPolicyJson = request.LinkPolicy?.ToStoredJson() ?? request.LinkPolicyJson,
        };
        return guard
            .CheckUpdateAsync(
                broadcasterId,
                db.ChatFilters.Where(row =>
                    row.BroadcasterId == broadcasterId && row.Id == filterId
                ),
                new(asStored, request.Target, PipelineId: null, nameof(request.Name)),
                ct
            )
            .ThenAsync(() => inner.UpdateAsync(broadcasterId, filterId, request, ct));
    }

    public Task<Result<PagedList<ChatFilterDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListAsync(broadcasterId, pagination, ct);

    public Task<Result<ChatFilterDto>> GetAsync(
        Guid broadcasterId,
        Guid filterId,
        CancellationToken ct = default
    ) => inner.GetAsync(broadcasterId, filterId, ct);

    public Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid filterId,
        CancellationToken ct = default
    ) => inner.DeleteAsync(broadcasterId, filterId, ct);

    public Result<ChatFilterTestResult> TestPattern(TestChatFilterRequest request) =>
        inner.TestPattern(request);
}
