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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The one check every surface runs before it binds a pipeline id from a request: the pipeline must exist in
/// the SAME channel, or in the main channel a linked one runs, and not be deleted. Without it a known GUID from another channel binds and runs there.
/// </summary>
public static class PipelineOwnership
{
    public const string ErrorCode = "PIPELINE_NOT_IN_CHANNEL";

    /// <summary>
    /// Succeeds for "no binding" (null or <see cref="Guid.Empty"/>, the clear sentinel) and for a live
    /// pipeline owned by <paramref name="broadcasterId"/> or by its main channel; fails with <see cref="ErrorCode"/> otherwise.
    /// </summary>
    public static async Task<Result> EnsurePipelineInChannelAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        Guid? pipelineId,
        CancellationToken ct = default
    )
    {
        if (pipelineId is null || pipelineId == Guid.Empty)
            return Result.Success();
        List<Guid> channels = await ConfigOwner.OwnAndConfigAsync(db, broadcasterId, ct);
        bool owned = await db
            .Pipelines.IgnoreQueryFilters()
            .AnyAsync(
                p =>
                    p.Id == pipelineId.Value
                    && channels.Contains(p.BroadcasterId)
                    && p.DeletedAt == null,
                ct
            );
        return owned switch
        {
            true => Result.Success(),
            false => Result.Failure("That pipeline does not exist in this channel.", ErrorCode),
        };
    }
}
