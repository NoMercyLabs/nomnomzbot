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
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.CustomCode.Events;
using NomNomzBot.Domain.CustomCode.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// Custom-code authoring CRUD + versioning + hot-swap (custom-code.md §3.4). Versions are immutable + append-only;
/// validate-on-save compiles synchronously through <see cref="IScriptExecutor.CompileAsync"/> (rejected versions are
/// still persisted for audit). The active version is a pointer on the script (hot-swap, no row mutation).
/// </summary>
public sealed class CodeScriptService(
    IApplicationDbContext db,
    ICurrentTenantService tenant,
    IScriptExecutor executor,
    IScriptBundler bundler,
    IEventBus eventBus,
    TimeProvider clock,
    IWidgetDependencyAllowlist dependencyAllowlist,
    IScriptExecutionMeter meter,
    ITypeScriptStripper stripper
) : ICodeScriptService
{
    public async Task<Result<PagedList<CodeScriptSummaryDto>>> ListAsync(
        PaginationParams paging,
        CancellationToken cancellationToken = default
    )
    {
        if (tenant.BroadcasterId is not { } bid)
            return Result.Failure<PagedList<CodeScriptSummaryDto>>("No tenant.", "NO_TENANT");

        IQueryable<CodeScript> query = db.CodeScripts.Where(s =>
            s.BroadcasterId == bid && s.DeletedAt == null
        );
        int total = await query.CountAsync(cancellationToken);
        List<CodeScript> scripts = await query
            .OrderByDescending(s => s.UpdatedAt)
            .Skip((paging.Page - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        List<Guid> versionIds =
        [
            .. scripts
                .Where(s => s.CurrentVersionId != null)
                .Select(s => s.CurrentVersionId!.Value),
        ];
        Dictionary<Guid, CodeScriptVersion> current = await db
            .CodeScriptVersions.Where(v => versionIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        List<CodeScriptSummaryDto> items =
        [
            .. scripts.Select(s =>
            {
                CodeScriptVersion? v =
                    s.CurrentVersionId is { } id
                    && current.TryGetValue(id, out CodeScriptVersion? cv)
                        ? cv
                        : null;
                return new CodeScriptSummaryDto(
                    s.Id,
                    s.Name,
                    s.Description,
                    s.IsEnabled,
                    v?.Version,
                    v?.ValidationStatus ?? "none",
                    s.LastRuntimeError,
                    s.LastRanAt,
                    s.CreatedAt,
                    s.UpdatedAt,
                    s.Kind
                );
            }),
        ];
        return Result.Success(
            new PagedList<CodeScriptSummaryDto>(items, paging.Page, paging.PageSize, total)
        );
    }

    public async Task<Result<CodeScriptDetailDto>> GetAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptDetailDto>("Script not found.", "NOT_FOUND");
        return Result.Success(await ToDetailAsync(script, cancellationToken));
    }

    public Task<Result<CodeScriptDetailDto>> CreateAsync(
        CreateCodeScriptRequest request,
        CancellationToken cancellationToken = default
    )
    {
        (Dictionary<string, string> files, ProjectManifest manifest) = ProjectScaffold.SingleFile(
            CodeScriptKinds.FromManifestKind(request.Kind),
            "typescript",
            request.SourceCode
        );
        return CreateWithFirstVersionAsync(
            request.Name,
            request.Description,
            files,
            manifest,
            cancellationToken
        );
    }

    public async Task<Result<CodeScriptDetailDto>> CreateProjectAsync(
        string name,
        string? description,
        ProjectDto project,
        CancellationToken cancellationToken = default
    )
    {
        ProjectManifest manifest = project.Manifest.ToManifest();
        Result validation = ProjectValidation.Validate(
            project.Files,
            manifest,
            dependencyAllowlist
        );
        if (validation.IsFailure)
            return Result.Failure<CodeScriptDetailDto>(
                validation.ErrorMessage,
                "VALIDATION_FAILED"
            );
        return await CreateWithFirstVersionAsync(
            name,
            description,
            project.Files,
            manifest,
            cancellationToken
        );
    }

    // Creates the script row + Version 1 built from the project. A rejected compile still persists both for audit.
    private async Task<Result<CodeScriptDetailDto>> CreateWithFirstVersionAsync(
        string name,
        string? description,
        IReadOnlyDictionary<string, string> files,
        ProjectManifest manifest,
        CancellationToken cancellationToken
    )
    {
        if (tenant.BroadcasterId is not { } bid)
            return Result.Failure<CodeScriptDetailDto>("No tenant.", "NO_TENANT");
        if (await ScriptPlanGate.RefuseWriteAsync(meter, bid, cancellationToken) is { } refusal)
            return Result.Failure<CodeScriptDetailDto>(refusal.ErrorMessage, refusal.ErrorCode);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            return Result.Failure<CodeScriptDetailDto>(
                "Name is required (≤100).",
                "VALIDATION_FAILED"
            );

        bool exists = await db.CodeScripts.AnyAsync(
            s => s.BroadcasterId == bid && s.Name == name && s.DeletedAt == null,
            cancellationToken
        );
        if (exists)
            return Result.Failure<CodeScriptDetailDto>(
                "A script with that name exists.",
                "ALREADY_EXISTS"
            );

        if (
            CodeScriptKinds.IsLibrary(manifest.Kind)
            && await ScriptLibraryResolver.RefuseNameAsync(db, bid, name, cancellationToken)
                is { } nameRefusal
        )
            return Result.Failure<CodeScriptDetailDto>(
                nameRefusal.ErrorMessage,
                nameRefusal.ErrorCode
            );

        DateTime now = clock.GetUtcNow().UtcDateTime;
        CodeScript script = new()
        {
            BroadcasterId = bid,
            Name = name,
            Description = description,
            Language = "typescript",
            Kind = CodeScriptKinds.FromManifestKind(manifest.Kind),
            IsEnabled = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.CodeScripts.Add(script);

        CodeScriptVersion version = await BuildVersionFromProjectAsync(
            script,
            1,
            files,
            manifest,
            cancellationToken
        );
        db.CodeScriptVersions.Add(version);
        if (version.ValidationStatus == "valid")
        {
            version.PublishedAt = now;
            script.CurrentVersionId = version.Id;
        }
        await db.SaveChangesAsync(cancellationToken);
        await EmitValidatedAsync(version, cancellationToken);

        if (version.ValidationStatus != "valid")
            return Result.Failure<CodeScriptDetailDto>(
                "Script failed validation; the rejected version was saved.",
                "VALIDATION_FAILED"
            );
        return Result.Success(await ToDetailAsync(script, cancellationToken));
    }

    public async Task<Result<CodeScriptVersionDto>> CreateVersionAsync(
        Guid codeScriptId,
        CreateCodeScriptVersionRequest request,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptVersionDto>("Script not found.", "NOT_FOUND");
        if (
            await ScriptPlanGate.RefuseWriteAsync(meter, script.BroadcasterId, cancellationToken) is
            { } refusal
        )
            return Result.Failure<CodeScriptVersionDto>(refusal.ErrorMessage, refusal.ErrorCode);

        int nextVersion =
            await db
                .CodeScriptVersions.Where(v => v.CodeScriptId == script.Id)
                .MaxAsync(v => (int?)v.Version, cancellationToken)
            ?? 0;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        CodeScriptVersion version = await BuildVersionAsync(
            script,
            nextVersion + 1,
            request.SourceCode,
            cancellationToken
        );
        db.CodeScriptVersions.Add(version);

        if (version.ValidationStatus == "valid" && request.Publish)
        {
            version.PublishedAt = now;
            script.CurrentVersionId = version.Id;
            script.UpdatedAt = now;
        }
        await db.SaveChangesAsync(cancellationToken);
        await EmitValidatedAsync(version, cancellationToken);

        return Result.Success(ToVersionDto(version));
    }

    public async Task<Result<CodeScriptDetailDto>> PublishVersionAsync(
        Guid codeScriptId,
        Guid codeScriptVersionId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptDetailDto>("Script not found.", "NOT_FOUND");
        if (
            await ScriptPlanGate.RefuseWriteAsync(meter, script.BroadcasterId, cancellationToken) is
            { } refusal
        )
            return Result.Failure<CodeScriptDetailDto>(refusal.ErrorMessage, refusal.ErrorCode);
        CodeScriptVersion? version = await db.CodeScriptVersions.FirstOrDefaultAsync(
            v => v.Id == codeScriptVersionId && v.CodeScriptId == script.Id,
            cancellationToken
        );
        if (version is null)
            return Result.Failure<CodeScriptDetailDto>("Version not found.", "NOT_FOUND");
        if (version.ValidationStatus != "valid")
            return Result.Failure<CodeScriptDetailDto>(
                "Version is not valid.",
                "VALIDATION_FAILED"
            );

        DateTime now = clock.GetUtcNow().UtcDateTime;
        Guid? previous = script.CurrentVersionId;
        script.CurrentVersionId = version.Id;
        script.UpdatedAt = now;
        version.PublishedAt ??= now;
        await db.SaveChangesAsync(cancellationToken);

        await eventBus.PublishAsync(
            new CodeScriptVersionPublishedEvent
            {
                BroadcasterId = script.BroadcasterId,
                CodeScriptId = script.Id,
                CodeScriptVersionId = version.Id,
                Version = version.Version,
                PreviousVersionId = previous,
            },
            cancellationToken
        );
        return Result.Success(await ToDetailAsync(script, cancellationToken));
    }

    public async Task<Result<PagedList<CodeScriptVersionDto>>> ListVersionsAsync(
        Guid codeScriptId,
        PaginationParams paging,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<PagedList<CodeScriptVersionDto>>(
                "Script not found.",
                "NOT_FOUND"
            );

        IQueryable<CodeScriptVersion> query = db.CodeScriptVersions.Where(v =>
            v.CodeScriptId == script.Id
        );
        int total = await query.CountAsync(cancellationToken);
        List<CodeScriptVersion> versions = await query
            .OrderByDescending(v => v.Version)
            .Skip((paging.Page - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        return Result.Success(
            new PagedList<CodeScriptVersionDto>(
                [.. versions.Select(ToVersionDto)],
                paging.Page,
                paging.PageSize,
                total
            )
        );
    }

    /// <summary>
    /// Soft-deletes one saved version so it drops out of <see cref="ListVersionsAsync"/> (S-OWN06: the owner
    /// needs to prune old versions from the history list). The row is retained — never hard-deleted, matching
    /// every other soft-deletable entity — so it stays available via <c>IgnoreQueryFilters</c> for audit. The
    /// currently published version (<see cref="CodeScript.CurrentVersionId"/>) can never be deleted: that would
    /// orphan the live hot-swap pointer the <c>run_code</c> pipeline action reads.
    /// </summary>
    public async Task<Result> DeleteVersionAsync(
        Guid codeScriptId,
        Guid codeScriptVersionId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure("Script not found.", "NOT_FOUND");

        CodeScriptVersion? version = await db.CodeScriptVersions.FirstOrDefaultAsync(
            v => v.Id == codeScriptVersionId && v.CodeScriptId == script.Id,
            cancellationToken
        );
        if (version is null)
            return Result.Failure("Version not found.", "NOT_FOUND");
        if (script.CurrentVersionId == version.Id)
            return Result.Failure(
                "Can't delete the version this script currently runs. Publish a different version first.",
                "VERSION_IS_PUBLISHED"
            );

        db.CodeScriptVersions.Remove(version); // soft-delete via SoftDeleteInterceptor
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ProjectDto>> GetProjectAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<ProjectDto>("Script not found.", "NOT_FOUND");

        // The editor opens the live (current) version, falling back to the newest saved version for a script that was
        // created but never published a valid version.
        CodeScriptVersion? version = script.CurrentVersionId switch
        {
            { } currentId => await db.CodeScriptVersions.FirstOrDefaultAsync(
                v => v.Id == currentId,
                cancellationToken
            ),
            _ => await db
                .CodeScriptVersions.Where(v => v.CodeScriptId == script.Id)
                .OrderByDescending(v => v.Version)
                .FirstOrDefaultAsync(cancellationToken),
        };
        if (version is null)
            return Result.Failure<ProjectDto>("This script has no saved project yet.", "NOT_FOUND");

        return Result.Success(ToProjectDto(version));
    }

    public async Task<Result<IReadOnlyList<ScriptLibraryDto>>> ListLibrariesAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (tenant.BroadcasterId is not { } bid)
            return Result.Failure<IReadOnlyList<ScriptLibraryDto>>("No tenant.", "NO_TENANT");
        return Result.Success(
            await ScriptLibraryResolver.ListPublishedAsync(db, bid, cancellationToken)
        );
    }

    public async Task<Result<ScriptPlanDto>> GetPlanAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (tenant.BroadcasterId is not { } bid)
            return Result.Failure<ScriptPlanDto>("No tenant.", "NO_TENANT");
        Result? refusal = await ScriptPlanGate.RefuseWriteAsync(meter, bid, cancellationToken);
        return Result.Success(new ScriptPlanDto(IncludesScripts: refusal is null));
    }

    public async Task<Result<CodeScriptVersionDto>> SaveProjectAsync(
        Guid codeScriptId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptVersionDto>("Script not found.", "NOT_FOUND");
        if (
            await ScriptPlanGate.RefuseWriteAsync(meter, script.BroadcasterId, cancellationToken) is
            { } refusal
        )
            return Result.Failure<CodeScriptVersionDto>(refusal.ErrorMessage, refusal.ErrorCode);

        int nextVersion =
            await db
                .CodeScriptVersions.Where(v => v.CodeScriptId == script.Id)
                .MaxAsync(v => (int?)v.Version, cancellationToken)
            ?? 0;
        DateTime now = clock.GetUtcNow().UtcDateTime;

        Result<CodeScriptVersion> built = await ValidateAndBuildAsync(
            script,
            nextVersion + 1,
            project,
            cancellationToken
        );
        if (built.IsFailure)
            return Result.Failure<CodeScriptVersionDto>(
                built.ErrorMessage,
                built.ErrorCode,
                errorData: built.ErrorData
            );
        CodeScriptVersion version = built.Value;

        // A clean compile: append the version, store the whole project, and hot-swap it live (publish).
        db.CodeScriptVersions.Add(version);
        script.Kind = CodeScriptKinds.FromManifestKind(project.Manifest.Kind);
        if (CodeScriptKinds.IsLibrary(script.Kind))
            script.IsEnabled = false;
        version.PublishedAt = now;
        script.CurrentVersionId = version.Id;
        script.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await EmitValidatedAsync(version, cancellationToken);

        return Result.Success(ToVersionDto(version));
    }

    public async Task<Result<CompiledScriptProject>> CompileProjectAsync(
        Guid codeScriptId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CompiledScriptProject>("Script not found.", "NOT_FOUND");

        Result<CodeScriptVersion> built = await ValidateAndBuildAsync(
            script,
            versionNumber: 0,
            project,
            cancellationToken
        );
        if (built.IsFailure)
            return Result.Failure<CompiledScriptProject>(
                built.ErrorMessage,
                built.ErrorCode,
                errorData: built.ErrorData
            );

        CodeScriptVersion version = built.Value;
        return Result.Success(
            new CompiledScriptProject(
                version.CompiledJs ?? string.Empty,
                version.CompiledHash ?? string.Empty,
                Deserialize<List<string>>(version.DeclaredCapabilitiesJson) ?? [],
                version.SettingsSchemaJson
            )
        );
    }

    // The save gate, shared by a save and a test run so both reject the same project for the same reason. Nothing is
    // persisted here; the caller decides what to do with the compiled (unsaved) version.
    private async Task<Result<CodeScriptVersion>> ValidateAndBuildAsync(
        CodeScript script,
        int versionNumber,
        ProjectDto project,
        CancellationToken ct
    )
    {
        ProjectManifest manifest = project.Manifest.ToManifest();

        // Pre-build gate (dev-platform.md §4.2), mirroring the widget build's guards: entry present, safe paths,
        // allowlisted dependencies. A failure persists nothing.
        Result validation = ProjectValidation.Validate(
            project.Files,
            manifest,
            dependencyAllowlist
        );
        if (validation.IsFailure)
            // Surface the specific reason (missing entry / unsafe path / un-allowlisted dependency) but under one
            // stable, 400-mapped code so the editor treats every save rejection uniformly.
            return Result.Failure<CodeScriptVersion>(validation.ErrorMessage, "VALIDATION_FAILED");

        // Compile the manifest entry (validate-on-save). Unlike the audit-keeping create/version paths, a project
        // that fails to compile yields NO version — the caller gets the reason to fix and resubmit.
        CodeScriptVersion version = await BuildVersionFromProjectAsync(
            script,
            versionNumber,
            project.Files,
            manifest,
            ct
        );
        if (version.ValidationStatus != "valid")
            return Result.Failure<CodeScriptVersion>(
                FirstValidationError(version),
                "VALIDATION_FAILED",
                errorData: AllValidationErrors(version)
            );
        return Result.Success(version);
    }

    public async Task<Result> SetEnabledAsync(
        Guid codeScriptId,
        bool isEnabled,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure("Script not found.", "NOT_FOUND");
        if (isEnabled && CodeScriptKinds.IsLibrary(script.Kind))
            return Result.Failure(
                "A library never runs, so it cannot be switched on.",
                "SCRIPT_IS_LIBRARY"
            );
        // Turning a script off is always allowed, so a channel that dropped to a plan without scripts can stop them.
        if (
            isEnabled
            && await ScriptPlanGate.RefuseWriteAsync(meter, script.BroadcasterId, cancellationToken)
                is { } refusal
        )
            return refusal;
        script.IsEnabled = isEnabled;
        script.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CodeScriptDetailDto>> RenameAsync(
        Guid codeScriptId,
        string name,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptDetailDto>("Script not found.", "NOT_FOUND");
        Result<string> renamed = NameRules.Normalize(name, 100);
        if (renamed.IsFailure)
            return renamed.ToTyped<CodeScriptDetailDto>();
        string newName = renamed.Value;
        if (newName == script.Name)
            return Result.Success(await ToDetailAsync(script, cancellationToken));

        bool clash = await db.CodeScripts.AnyAsync(
            s =>
                s.BroadcasterId == script.BroadcasterId
                && s.Id != script.Id
                && s.Name == newName
                && s.DeletedAt == null,
            cancellationToken
        );
        if (clash)
            return Errors.AlreadyExists("script", newName).ToTyped<CodeScriptDetailDto>();

        // A library is imported by its name, so renaming one that is imported would break its importers.
        if (CodeScriptKinds.IsLibrary(script.Kind))
        {
            IReadOnlyList<ScriptLibraryDependent> importers = await ImportersAsync(
                script,
                cancellationToken
            );
            if (importers.Count > 0)
                return Result.Failure<CodeScriptDetailDto>(
                    $"This library is used by: {string.Join(", ", importers.Select(i => i.Name))}. Remove its import there first.",
                    "LIBRARY_IN_USE"
                );
            Result? nameRefusal = await ScriptLibraryResolver.RefuseNameAsync(
                db,
                script.BroadcasterId,
                newName,
                cancellationToken
            );
            if (nameRefusal is not null)
                return Result.Failure<CodeScriptDetailDto>(
                    nameRefusal.ErrorMessage,
                    nameRefusal.ErrorCode
                );
        }

        script.Name = newName;
        script.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(await ToDetailAsync(script, cancellationToken));
    }

    public async Task<Result> DeleteAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure("Script not found.", "NOT_FOUND");

        // Code that imports a deleted library keeps its last build, but can never be saved again.
        IReadOnlyList<ScriptLibraryDependent> importers = await ImportersAsync(
            script,
            cancellationToken
        );
        if (importers.Count > 0)
            return Result.Failure(
                $"This library is used by: {string.Join(", ", importers.Select(i => i.Name))}. Remove its import there first.",
                "CODE_SCRIPT_IN_USE"
            );

        // Anything that runs this script would fail at run time with "Script not found", so the delete is
        // refused and names every user to move off it first. A library never runs: its users are importers.
        IReadOnlyList<BindingUsage> usages = CodeScriptKinds.IsLibrary(script.Kind) switch
        {
            true => [],
            false => await ScriptUsageQuery.FindUsagesAsync(
                db,
                script.BroadcasterId,
                codeScriptId,
                cancellationToken
            ),
        };
        if (usages.Count > 0)
            return Result.Failure(
                $"This script is used by: {string.Join(", ", usages.Select(u => $"{SurfaceWord(u.Surface)} {u.Name}"))}. Remove it there first.",
                "CODE_SCRIPT_IN_USE"
            );

        db.CodeScripts.Remove(script); // soft-delete via interceptor; versions remain as append-only audit
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // The word the refusal puts before a user's name.
    private static string SurfaceWord(string surface) =>
        surface switch
        {
            BindingSurfaces.Timer => "timer",
            BindingSurfaces.EventResponse => "event response",
            BindingSurfaces.ChatTrigger => "chat trigger",
            _ => surface,
        };

    private async Task<IReadOnlyList<ScriptLibraryDependent>> ImportersAsync(
        CodeScript script,
        CancellationToken ct
    ) =>
        CodeScriptKinds.IsLibrary(script.Kind) switch
        {
            true => await ScriptLibraryDependents.FindAsync(db, script, ct),
            false => [],
        };

    private static void AddImporters(
        List<BlastRadiusCategoryDto> categories,
        string categoryKey,
        List<string> names
    )
    {
        if (names.Count > 0)
            categories.Add(new(categoryKey, names.Count, [.. names.Take(5)]));
    }

    private async Task<CodeScript?> LoadAsync(Guid id, CancellationToken ct) =>
        tenant.BroadcasterId switch
        {
            { } bid => await db.CodeScripts.FirstOrDefaultAsync(
                s => s.Id == id && s.BroadcasterId == bid && s.DeletedAt == null,
                ct
            ),
            _ => null,
        };

    private Task<CodeScriptVersion> BuildVersionAsync(
        CodeScript script,
        int versionNumber,
        string sourceCode,
        CancellationToken ct
    )
    {
        // Single-file authoring is a one-file project (dev-platform.md §4.2) — an `index.ts` FilesJson entry whose
        // content IS the authored source — built through the shared project core so both authoring paths agree.
        (Dictionary<string, string> files, ProjectManifest manifest) = ProjectScaffold.SingleFile(
            script.Kind,
            "typescript",
            sourceCode
        );
        return BuildVersionFromProjectAsync(script, versionNumber, files, manifest, ct);
    }

    // Compiles a script version from a project: the manifest entry's RAW content is what is stored/displayed
    // (SourceCode), while what the executor validate-on-saves is the bundle — TypeScript stripped and every
    // relatively-imported file inlined, because Jint runs plain JavaScript and has no module loader. The WHOLE file
    // set + manifest are stored so a later editor round-trips them. The caller guarantees the entry exists
    // (ProjectValidation). This is the one place a CodeScriptVersion's compiled/validation fields are populated.
    // CreatedAt/UpdatedAt are stamped by AuditableEntityInterceptor on save, not here.
    private async Task<CodeScriptVersion> BuildVersionFromProjectAsync(
        CodeScript script,
        int versionNumber,
        IReadOnlyDictionary<string, string> files,
        ProjectManifest manifest,
        CancellationToken ct
    )
    {
        string entryContent = files[manifest.Entry];
        CodeScriptVersion version = new()
        {
            CodeScriptId = script.Id,
            BroadcasterId = script.BroadcasterId,
            Version = versionNumber,
            SourceCode = entryContent,
            FilesJson = ProjectJson.SerializeFiles(files),
            ManifestJson = ProjectJson.SerializeManifest(manifest),
        };

        // `@lib/<name>` imports: the channel's libraries join the build; a bad import rejects the version, with its line.
        ScriptLibraryResolution libraries = await ScriptLibraryResolver.ResolveAsync(
            db,
            script.BroadcasterId,
            CodeScriptKinds.IsLibrary(CodeScriptKinds.FromManifestKind(manifest.Kind)) switch
            {
                true => script.Name,
                false => null,
            },
            files,
            ct
        );
        if (libraries.Errors.Count > 0)
        {
            version.ValidationStatus = "rejected";
            version.ValidationErrorsJson = JsonConvert.SerializeObject(libraries.Errors);
            return version;
        }

        Result<string> bundled = await bundler.BundleAsync(libraries.Files, manifest.Entry, ct);
        if (bundled.IsFailure)
        {
            version.ValidationStatus = "rejected";
            version.ValidationErrorsJson = JsonConvert.SerializeObject(
                BuildErrors(bundled, manifest.Entry)
            );
            return version;
        }

        Result<ScriptCompilation> compiled = await executor.CompileAsync(bundled.Value, ct);
        if (compiled.IsSuccess)
        {
            version.ValidationStatus = "valid";
            version.CompiledJs = compiled.Value.CompiledJs;
            version.CompiledHash = compiled.Value.CompiledHash;
            version.DeclaredCapabilitiesJson = JsonConvert.SerializeObject(
                compiled.Value.DeclaredCapabilities
            );
            await RecordSettingsDeclarationAsync(version, files, ct);
        }
        else
        {
            version.ValidationStatus = "rejected";
            version.ValidationErrorsJson = JsonConvert.SerializeObject(
                new[]
                {
                    ToValidationError(
                        "syntax",
                        compiled.ErrorMessage ?? "Invalid.",
                        compiled.ErrorData as ScriptSourcePosition,
                        manifest.Entry
                    ),
                }
            );
        }
        return version;
    }

    // The settings form the project declares (NomNomz.defineSettings or settings.json, the same reader widgets use) is
    // stored on the version. A declaration the reader cannot read rejects the version, with the file and line.
    private async Task RecordSettingsDeclarationAsync(
        CodeScriptVersion version,
        IReadOnlyDictionary<string, string> files,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<WidgetSettingsField>>? declared =
            await CustomWidgetSettingsDeclaration.FromProjectAsync(files, stripper, ct);
        if (declared is null)
            return;

        if (declared.IsSuccess)
        {
            version.SettingsSchemaJson = CodeScriptSettings.SerializeSchema(declared.Value);
            return;
        }

        version.ValidationStatus = "rejected";
        version.CompiledJs = null;
        version.CompiledHash = null;
        List<ProjectBuildError> errors =
            (declared.ErrorData as ProjectBuildFailure)?.Errors.ToList() ?? [];
        List<ScriptValidationError> rejections =
        [
            .. errors.Select(e => new ScriptValidationError(
                "settings",
                e.File is null ? e.Message : $"{e.File}:{e.Line}: {e.Message}",
                e.Line,
                e.Column,
                e.File
            )),
        ];
        if (rejections.Count == 0)
            rejections.Add(new("settings", declared.ErrorMessage!, null, null));
        version.ValidationErrorsJson = JsonConvert.SerializeObject(rejections);
    }

    // One rejection per problem esbuild named, each at its own line and column; a failure with no position (the
    // build tool is missing, a path is unsafe) stays one rejection with no line.
    private static List<ScriptValidationError> BuildErrors(Result<string> bundled, string entry)
    {
        if (bundled.ErrorData is List<ScriptBuildError> { Count: > 0 } found)
            return found
                .Select(e => ToValidationError("build", e.Message, e.Position, entry))
                .ToList();
        return [new("build", bundled.ErrorMessage ?? "The script build failed.", null, null)];
    }

    // The message always names its file, and the file, line and column fields carry the position of every
    // positioned problem, so a client can mark the right line in the right file. A position with no file belongs
    // to the entry (the bundle's own source).
    private static ScriptValidationError ToValidationError(
        string code,
        string message,
        ScriptSourcePosition? position,
        string entry
    )
    {
        if (position is null)
            return new(code, message, null, null);
        if (position.File is null)
            return new(code, message, position.Line, position.Column, entry);
        string named = $"{position.File}:{position.Line}:{position.Column}: {message}";
        return new(code, named, position.Line, position.Column, position.File);
    }

    private Task EmitValidatedAsync(CodeScriptVersion version, CancellationToken ct) =>
        eventBus.PublishAsync(
            new CodeScriptValidatedEvent
            {
                BroadcasterId = version.BroadcasterId,
                CodeScriptId = version.CodeScriptId,
                CodeScriptVersionId = version.Id,
                Version = version.Version,
                ValidationStatus = version.ValidationStatus,
                DeclaredCapabilities =
                    Deserialize<List<string>>(version.DeclaredCapabilitiesJson) ?? [],
                Errors =
                    Deserialize<List<ScriptValidationError>>(version.ValidationErrorsJson) ?? [],
            },
            ct
        );

    private async Task<CodeScriptDetailDto> ToDetailAsync(CodeScript script, CancellationToken ct)
    {
        CodeScriptVersion? current = script.CurrentVersionId switch
        {
            { } id => await db.CodeScriptVersions.FirstOrDefaultAsync(v => v.Id == id, ct),
            _ => null,
        };
        return new(
            script.Id,
            script.Name,
            script.Description,
            script.IsEnabled,
            script.Language,
            script.CurrentVersionId,
            current is null ? null : ToVersionDto(current),
            script.CreatedAt,
            script.UpdatedAt,
            CodeScriptSettings.ReadSchema(current?.SettingsSchemaJson),
            CodeScriptSettings.ReadValues(script.SettingsJson),
            script.Kind
        );
    }

    public async Task<Result<CodeScriptDetailDto>> SaveSettingsAsync(
        Guid codeScriptId,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    )
    {
        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result.Failure<CodeScriptDetailDto>("Script not found.", "NOT_FOUND");

        CodeScriptVersion? current = script.CurrentVersionId switch
        {
            { } id => await db.CodeScriptVersions.FirstOrDefaultAsync(
                v => v.Id == id,
                cancellationToken
            ),
            _ => null,
        };
        Result<string> checkedValues = CodeScriptSettings.Validate(
            CodeScriptSettings.ReadSchema(current?.SettingsSchemaJson),
            values
        );
        if (checkedValues.IsFailure)
            return Result.Failure<CodeScriptDetailDto>(
                checkedValues.ErrorMessage,
                checkedValues.ErrorCode
            );

        script.SettingsJson = checkedValues.Value;
        script.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(await ToDetailAsync(script, cancellationToken));
    }

    // Project a stored version's file set + manifest to the editor's wire shape. A legacy version without a stored
    // project is projected as its one-file scaffold from the compiled entry, so GET always returns a coherent project.
    private static ProjectDto ToProjectDto(CodeScriptVersion version)
    {
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(version.FilesJson);
        ProjectManifest? manifest = ProjectJson.DeserializeManifest(version.ManifestJson);
        if (files is null || manifest is null)
            (files, manifest) = ProjectScaffold.SingleFile(
                "script",
                "typescript",
                version.SourceCode
            );

        return new(files, ProjectManifestDto.FromManifest(manifest));
    }

    // The reason a just-compiled (not-yet-persisted) version was rejected — the first validation error's message.
    private static string FirstValidationError(CodeScriptVersion version) =>
        Deserialize<List<ScriptValidationError>>(version.ValidationErrorsJson)
            ?.FirstOrDefault()
            ?.Message
        ?? "The script failed validation.";

    // Every problem of a rejected version, with its position, for the response's data.errors.
    private static ProjectBuildFailure AllValidationErrors(CodeScriptVersion version) =>
        new(
            (Deserialize<List<ScriptValidationError>>(version.ValidationErrorsJson) ?? [])
                .Select(e => new ProjectBuildError(e.Code, e.Message, e.File, e.Line, e.Column))
                .ToList()
        );

    private static CodeScriptVersionDto ToVersionDto(CodeScriptVersion v) =>
        new(
            v.Id,
            v.CodeScriptId,
            v.Version,
            v.SourceCode,
            v.CompiledHash ?? string.Empty,
            v.ValidationStatus,
            Deserialize<List<ScriptValidationError>>(v.ValidationErrorsJson) ?? [],
            Deserialize<List<string>>(v.DeclaredCapabilitiesJson) ?? [],
            v.PublishedAt,
            v.CreatedAt
        );

    private static T? Deserialize<T>(string? json)
        where T : class =>
        string.IsNullOrEmpty(json) ? null : JsonConvert.DeserializeObject<T>(json);

    /// <summary>
    /// Lists what runs this script (pipeline steps, commands and the rows bound to them), the importers of a
    /// library, and the saved revisions. The total is exhaustive — a script nothing runs is a VERIFIED zero.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    )
    {
        if (tenant.BroadcasterId is not { } broadcasterId)
            return Result<BlastRadiusDto>.Failure("No tenant.", "NO_TENANT");

        CodeScript? script = await LoadAsync(codeScriptId, cancellationToken);
        if (script is null)
            return Result<BlastRadiusDto>.Failure("Script not found.", "NOT_FOUND");

        int versions = await db.CodeScriptVersions.CountAsync(
            version => version.CodeScriptId == codeScriptId,
            cancellationToken
        );

        List<Guid> pipelineIds = await ScriptUsageQuery.StepPipelineIdsAsync(
            db,
            broadcasterId,
            codeScriptId,
            cancellationToken
        );

        List<string> pipelineNames = (pipelineIds.Count == 0) switch
        {
            true => [],
            false => await db
                .Pipelines.Where(pipeline =>
                    pipeline.BroadcasterId == broadcasterId && pipelineIds.Contains(pipeline.Id)
                )
                .OrderBy(pipeline => pipeline.Name)
                .Select(pipeline => pipeline.Name)
                .Take(5)
                .ToListAsync(cancellationToken),
        };

        List<BlastRadiusCategoryDto> categories = [];
        if (pipelineIds.Count > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    pipelineIds.Count,
                    pipelineNames
                )
            );
        // The pipelines themselves are counted as steps above.
        List<BindingUsage> usages = await ScriptUsageQuery.FindUsagesAsync(
            db,
            broadcasterId,
            codeScriptId,
            cancellationToken
        );
        categories.AddRange(
            usages
                .Where(usage => usage.Surface != BindingSurfaces.Pipeline)
                .GroupBy(usage => BindingSurfaces.CategoryKeyOf(usage.Surface))
                .Select(group => new BlastRadiusCategoryDto(
                    group.Key,
                    group.Count(),
                    [.. group.Select(usage => usage.Name).Take(5)]
                ))
        );
        ILookup<bool, string> importers = (
            await ImportersAsync(script, cancellationToken)
        ).ToLookup(i => i.Kind == LibraryRebuildDto.WidgetKind, i => i.Name);
        AddImporters(categories, BlastRadiusCategoryKeys.Widgets, [.. importers[true]]);
        AddImporters(categories, BlastRadiusCategoryKeys.CodeScripts, [.. importers[false]]);
        if (versions > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.CodeScriptVersions, versions, [])
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: false));
    }
}
