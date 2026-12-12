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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord.Pipeline;

/// <summary>
/// Supplies every active Discord server link of this channel for the <c>discord_server</c> picker kind:
/// approved by the server admin and switched on by the streamer. The value is the Discord guild id.
/// </summary>
internal sealed class DiscordServerOptionProvider
    : DiscordGuildOptionProviderBase,
        IPipelineOptionProvider
{
    public DiscordServerOptionProvider(IApplicationDbContext db)
        : base(db) { }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.DiscordServer;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        List<DiscordGuildConnection> links = await ActiveConnections(broadcasterId).ToListAsync(ct);
        if (links.Count == 0)
            return Result.Success(PipelineOptionListResult.Unavailable(NoActiveLinkMessage));

        IEnumerable<DiscordGuildConnection> filtered = links;
        if (request.IsValueLookup)
            filtered = filtered.Where(c =>
                string.Equals(c.GuildId, request.Value, StringComparison.Ordinal)
            );
        else if (!string.IsNullOrWhiteSpace(request.Search))
            filtered = filtered.Where(c =>
                (c.GuildName ?? c.GuildId).Contains(
                    request.Search,
                    StringComparison.OrdinalIgnoreCase
                )
            );

        List<DiscordGuildConnection> ordered =
        [
            .. filtered.OrderBy(c => c.GuildName ?? c.GuildId, StringComparer.OrdinalIgnoreCase),
        ];
        List<PipelineOption> page =
        [
            .. ordered
                .Skip((request.Pagination.Page - 1) * request.Pagination.PageSize)
                .Take(request.Pagination.PageSize)
                .Select(c => new PipelineOption(
                    c.GuildId,
                    c.GuildName ?? c.GuildId,
                    SecondaryText: null,
                    ImageUrl: null,
                    PipelineOptionState.Selectable
                )),
        ];

        return Result.Success(PipelineOptionListResult.Of(page, ordered.Count));
    }
}
