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
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Infrastructure.Platform;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The live pipelines and commands of exactly these channels, past the tenant filter: the filter of a linked
/// channel's request hides the main channel's rows. The list comes from <see cref="ConfigOwner.OwnAndConfigAsync(IApplicationDbContext, Guid, CancellationToken)"/>.
/// </summary>
internal static class OwnedRows
{
    public static IQueryable<PipelineEntity> PipelinesOf(
        this IApplicationDbContext db,
        List<Guid> channels
    ) =>
        db
            .Pipelines.IgnoreQueryFilters()
            .Where(pipeline =>
                channels.Contains(pipeline.BroadcasterId) && pipeline.DeletedAt == null
            );

    public static IQueryable<Command> CommandsOf(
        this IApplicationDbContext db,
        List<Guid> channels
    ) =>
        db
            .Commands.IgnoreQueryFilters()
            .Where(command =>
                channels.Contains(command.BroadcasterId) && command.DeletedAt == null
            );
}
