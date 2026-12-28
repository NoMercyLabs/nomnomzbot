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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord.Pipeline;

/// <summary>
/// Supplies the linked Discord guild's live role list for the <c>discord_role</c> resource-picker kind
/// (S-RICH-PICKERS). The list comes from the server picked in the <c>server</c> field beside it, or the
/// channel's first active link. <see cref="PipelineOption.SecondaryText"/> carries the role's colour (hex) and
/// whether it is mentionable — the two facts that actually distinguish one role from another in the picker.
/// </summary>
internal sealed class DiscordRoleOptionProvider
    : DiscordGuildOptionProviderBase,
        IPipelineOptionProvider
{
    private readonly IDiscordGuildDirectoryService _directory;

    public DiscordRoleOptionProvider(
        IApplicationDbContext db,
        IDiscordGuildDirectoryService directory
    )
        : base(db)
    {
        _directory = directory;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.DiscordRole;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<DiscordGuildConnection> connectionResult = await ResolveActiveConnectionAsync(
            broadcasterId,
            request.ContextValue(ServerField),
            ct
        );
        if (connectionResult.IsFailure)
            return Result.Success(
                PipelineOptionListResult.Unavailable(connectionResult.ErrorMessage!)
            );

        Result<IReadOnlyList<DiscordGuildRoleDto>> roles = await _directory.GetGuildRolesAsync(
            broadcasterId,
            connectionResult.Value.Id,
            ct
        );
        if (roles.IsFailure)
            return Result.Success(
                PipelineOptionListResult.Unavailable(
                    roles.ErrorMessage ?? "Could not read the guild's roles from Discord."
                )
            );

        IEnumerable<DiscordGuildRoleDto> filtered = roles.Value;
        if (request.IsValueLookup)
            filtered = filtered.Where(r =>
                string.Equals(r.Id, request.Value, StringComparison.Ordinal)
            );
        else if (!string.IsNullOrWhiteSpace(request.Search))
            filtered = filtered.Where(r =>
                r.Name.Contains(request.Search, StringComparison.OrdinalIgnoreCase)
            );

        List<DiscordGuildRoleDto> ordered = [.. filtered.OrderByDescending(r => r.Position)];
        int total = ordered.Count;
        List<PipelineOption> page =
        [
            .. ordered
                .Skip((request.Pagination.Page - 1) * request.Pagination.PageSize)
                .Take(request.Pagination.PageSize)
                .Select(ToOption),
        ];

        return Result.Success(PipelineOptionListResult.Of(page, total));
    }

    private static PipelineOption ToOption(DiscordGuildRoleDto role)
    {
        string hex = $"#{role.Color:X6}";
        string secondaryText = $"{hex} · {(role.Mentionable ? "mentionable" : "not mentionable")}";

        return new PipelineOption(
            role.Id,
            role.Name,
            secondaryText,
            ImageUrl: null,
            role.Managed ? PipelineOptionState.Unavailable : PipelineOptionState.Selectable,
            role.Managed ? "Managed by an integration — cannot be self-assigned." : null
        );
    }
}
