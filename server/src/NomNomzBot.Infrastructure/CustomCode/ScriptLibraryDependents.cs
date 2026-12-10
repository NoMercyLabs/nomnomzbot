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
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>A script, library or widget whose live version uses a library, with the project of that version.</summary>
public sealed record ScriptLibraryDependent(Guid Id, string Name, string Kind, ProjectDto Project);

/// <summary>
/// Finds everything in a channel whose live version imports a library, directly or through another library.
/// </summary>
public static class ScriptLibraryDependents
{
    public static async Task<IReadOnlyList<ScriptLibraryDependent>> FindAsync(
        IApplicationDbContext db,
        CodeScript library,
        CancellationToken ct
    )
    {
        List<ScriptLibraryDependent> candidates =
        [
            .. await ScriptsAsync(db, library, ct),
            .. await WidgetsAsync(db, library.BroadcasterId, ct),
        ];
        string shim =
            $"{ScriptLibraryResolver.LibraryPrefix}{ScriptLibraryResolver.Slug(library.Name)}/{ScriptLibraryResolver.EntryShimFile}";

        List<ScriptLibraryDependent> dependents = [];
        foreach (ScriptLibraryDependent candidate in candidates.OrderBy(c => c.Name))
        {
            ScriptLibraryResolution resolution = await ScriptLibraryResolver.ResolveAsync(
                db,
                library.BroadcasterId,
                CodeScriptKinds.IsLibrary(candidate.Kind) ? candidate.Name : null,
                candidate.Project.Files,
                ct
            );
            if (resolution.Files.ContainsKey(shim))
                dependents.Add(candidate);
        }
        return dependents;
    }

    private static async Task<List<ScriptLibraryDependent>> ScriptsAsync(
        IApplicationDbContext db,
        CodeScript library,
        CancellationToken ct
    )
    {
        var rows = await (
            from script in db.CodeScripts
            join version in db.CodeScriptVersions on script.CurrentVersionId equals version.Id
            where
                script.BroadcasterId == library.BroadcasterId
                && script.Id != library.Id
                && script.DeletedAt == null
                && version.FilesJson != null
                && version.FilesJson.Contains(ScriptLibraryResolver.LibraryPrefix)
            select new
            {
                script.Id,
                script.Name,
                script.Kind,
                version.FilesJson,
                version.ManifestJson,
            }
        ).ToListAsync(ct);

        return
        [
            .. rows.Select(r => Dependent(r.Id, r.Name, r.Kind, r.FilesJson, r.ManifestJson))
                .OfType<ScriptLibraryDependent>(),
        ];
    }

    private static async Task<List<ScriptLibraryDependent>> WidgetsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var rows = await (
            from widget in db.Widgets
            join version in db.WidgetVersions on widget.ActiveVersionId equals version.Id
            where
                widget.BroadcasterId == broadcasterId
                && widget.DeletedAt == null
                && version.FilesJson != null
                && version.FilesJson.Contains(ScriptLibraryResolver.LibraryPrefix)
            select new
            {
                widget.Id,
                widget.Name,
                version.FilesJson,
                version.ManifestJson,
            }
        ).ToListAsync(ct);

        return
        [
            .. rows.Select(r =>
                    Dependent(
                        r.Id,
                        r.Name,
                        LibraryRebuildDto.WidgetKind,
                        r.FilesJson,
                        r.ManifestJson
                    )
                )
                .OfType<ScriptLibraryDependent>(),
        ];
    }

    private static ScriptLibraryDependent? Dependent(
        Guid id,
        string name,
        string kind,
        string? filesJson,
        string? manifestJson
    )
    {
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(filesJson);
        ProjectManifest? manifest = ProjectJson.DeserializeManifest(manifestJson);
        return (files is null || manifest is null) switch
        {
            true => null,
            false => new(id, name, kind, new(files, ProjectManifestDto.FromManifest(manifest))),
        };
    }
}
