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
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <inheritdoc cref="ILibraryRebuildService"/>
/// <remarks>
/// Each user is saved again with the files of its live version, through the same save the editor uses. That save
/// stores nothing on a failed build, so a library change that breaks a user leaves its old build live. A library
/// that uses this library is skipped: it never runs, and its own users are found directly.
/// </remarks>
public sealed class LibraryRebuildService(
    IApplicationDbContext db,
    ICodeScriptService scripts,
    IWidgetService widgets
) : ILibraryRebuildService
{
    public async Task<IReadOnlyList<LibraryRebuildDto>> RebuildUsersAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? library = await db.CodeScripts.FirstOrDefaultAsync(
            s => s.Id == codeScriptId && s.Kind == CodeScriptKinds.Library && s.DeletedAt == null,
            cancellationToken
        );
        if (library is null)
            return [];

        List<LibraryRebuildDto> rebuilt = [];
        foreach (
            ScriptLibraryDependent user in await ScriptLibraryDependents.FindAsync(
                db,
                library,
                cancellationToken
            )
        )
        {
            if (CodeScriptKinds.IsLibrary(user.Kind))
                continue;
            Result saved = await SaveAgainAsync(library.BroadcasterId, user, cancellationToken);
            rebuilt.Add(
                new(user.Id, user.Name, user.Kind, saved.IsFailure ? saved.ErrorMessage : null)
            );
        }
        return rebuilt;
    }

    private async Task<Result> SaveAgainAsync(
        Guid broadcasterId,
        ScriptLibraryDependent user,
        CancellationToken ct
    ) =>
        (user.Kind == LibraryRebuildDto.WidgetKind) switch
        {
            true => await widgets.SaveProjectAsync(
                broadcasterId.ToString(),
                user.Id.ToString(),
                user.Project,
                ct
            ),
            false => await scripts.SaveProjectAsync(user.Id, user.Project, ct),
        };
}
