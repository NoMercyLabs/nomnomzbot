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
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.CustomCode.Pipeline;

/// <summary>
/// Supplies the channel's custom-code scripts for the <c>script</c> resource-picker kind, so a Run script step
/// picks a script by name. The option value is the script's Guid id (the stored form); a saved value in the
/// 26-character ULID wire form is decoded before the lookup.
/// </summary>
internal sealed class ScriptOptionProvider : IPipelineOptionProvider
{
    private readonly IApplicationDbContext _db;

    public ScriptOptionProvider(IApplicationDbContext db)
    {
        _db = db;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.Script;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        // A library never runs, so no pipeline step can point at one.
        IQueryable<CodeScript> query = _db.CodeScripts.Where(s =>
            s.BroadcasterId == broadcasterId && s.Kind != CodeScriptKinds.Library
        );
        if (request.IsValueLookup)
        {
            Guid valueId = OwnedIdCodec.TryDecode(request.Value, out Guid decoded) switch
            {
                true => decoded,
                false => Guid.Empty,
            };
            query = query.Where(s => s.Id == valueId);
        }
        else if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string term = request.Search.ToLowerInvariant();
            query = query.Where(s => s.Name.ToLower().Contains(term));
        }

        int total = await query.CountAsync(ct);
        List<CodeScript> page = await query
            .OrderBy(s => s.Name)
            .Skip((request.Pagination.Page - 1) * request.Pagination.PageSize)
            .Take(request.Pagination.PageSize)
            .ToListAsync(ct);

        List<PipelineOption> options = [.. page.Select(ToOption)];
        return Result.Success(PipelineOptionListResult.Of(options, total));
    }

    private static PipelineOption ToOption(CodeScript script) =>
        new(
            script.Id.ToString(),
            script.Name,
            script.Description ?? script.Language,
            ImageUrl: null,
            script.IsEnabled ? PipelineOptionState.Selectable : PipelineOptionState.Unavailable,
            script.IsEnabled ? null : "Script is disabled."
        );
}
