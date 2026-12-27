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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DevPlatform.Dtos;

namespace NomNomzBot.Application.Contracts.CustomCode;

/// <summary>
/// Custom-code authoring CRUD + versioning + hot-swap (custom-code.md §3.4). Tenant from ICurrentTenantService;
/// callers pass no BroadcasterId. Versions are immutable + append-only; validate-on-save compiles synchronously.
/// </summary>
public interface ICodeScriptService
{
    Task<Result<PagedList<CodeScriptSummaryDto>>> ListAsync(
        PaginationParams paging,
        CancellationToken cancellationToken = default
    );

    Task<Result<CodeScriptDetailDto>> GetAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Create a script + Version 1 (validate-on-save). ALREADY_EXISTS on duplicate name; rejected → VALIDATION_FAILED.</summary>
    Task<Result<CodeScriptDetailDto>> CreateAsync(
        CreateCodeScriptRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Create a script whose Version 1 is a whole multi-file project (validate-on-save, same gates as
    /// <see cref="SaveProjectAsync"/>). ALREADY_EXISTS on duplicate name; rejected → VALIDATION_FAILED.
    /// </summary>
    Task<Result<CodeScriptDetailDto>> CreateProjectAsync(
        string name,
        string? description,
        ProjectDto project,
        CancellationToken cancellationToken = default
    );

    /// <summary>Append a new immutable version (validate-on-save); publishes on valid only if requested.</summary>
    Task<Result<CodeScriptVersionDto>> CreateVersionAsync(
        Guid codeScriptId,
        CreateCodeScriptVersionRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Hot-swap CurrentVersionId to an existing VALID version. VALIDATION_FAILED if the target isn't valid.</summary>
    Task<Result<CodeScriptDetailDto>> PublishVersionAsync(
        Guid codeScriptId,
        Guid codeScriptVersionId,
        CancellationToken cancellationToken = default
    );

    Task<Result<PagedList<CodeScriptVersionDto>>> ListVersionsAsync(
        Guid codeScriptId,
        PaginationParams paging,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Soft-delete one saved version (S-OWN06). NOT_FOUND if the script or version doesn't exist in this tenant;
    /// VERSION_IS_PUBLISHED if it's the script's current hot-swap target — publish a different version first.
    /// </summary>
    Task<Result> DeleteVersionAsync(
        Guid codeScriptId,
        Guid codeScriptVersionId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Load a script's current multi-file project (its current version's file set + manifest) for the editor
    /// (dev-platform.md §8). A legacy version without a stored project is projected as its one-file scaffold.
    /// </summary>
    Task<Result<ProjectDto>> GetProjectAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The channel's published libraries with their files, so the editor can type <c>@lib/&lt;slug&gt;</c> imports.
    /// A library with no published version is left out: an import of it fails the save.
    /// </summary>
    Task<Result<IReadOnlyList<ScriptLibraryDto>>> ListLibrariesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Whether the channel's plan includes code scripts, for everyone who may write them. The billing limits
    /// behind it are the broadcaster's alone, so an Editor cannot read them.
    /// </summary>
    Task<Result<ScriptPlanDto>> GetPlanAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Save a multi-file project (dev-platform.md §8): validate the file set + manifest (entry present, safe paths,
    /// allowlisted dependencies), compile the manifest entry (validate-on-save), and — only on a valid compile —
    /// append a new version, store the whole project, and hot-swap it live. A validation or compile failure returns
    /// the reason and persists NO version.
    /// </summary>
    Task<Result<CodeScriptVersionDto>> SaveProjectAsync(
        Guid codeScriptId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Run the save gate on a project (validation, then compile) and return the compiled result without storing
    /// anything: no version row, no pointer change, no event. A failure is the same one <see cref="SaveProjectAsync"/>
    /// returns, with the same reason and positions.
    /// </summary>
    Task<Result<CompiledScriptProject>> CompileProjectAsync(
        Guid codeScriptId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Save the values the streamer chose in the script's generated settings form. Every key must be declared by the
    /// published version, and every value must fit its field (type, range, option); otherwise VALIDATION_FAILED and
    /// nothing is stored. The saved values replace the earlier ones whole.
    /// </summary>
    Task<Result<CodeScriptDetailDto>> SaveSettingsAsync(
        Guid codeScriptId,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    );

    Task<Result> SetEnabledAsync(
        Guid codeScriptId,
        bool isEnabled,
        CancellationToken cancellationToken = default
    );

    /// <summary>Renames a script or library; the id stays. A name another live script of the channel holds is refused.</summary>
    Task<Result<CodeScriptDetailDto>> RenameAsync(
        Guid codeScriptId,
        string name,
        CancellationToken cancellationToken = default
    );

    Task<Result> DeleteAsync(Guid codeScriptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The real, counted blast radius of deleting this code script (S-CONSEQ). <c>CodeScriptVersion</c> and
    /// <c>PipelineStep</c> both carry a <c>CodeScriptId</c> FK, so the saved revisions and the
    /// <c>run_code</c> steps that would stop running are an exhaustive count. Returns a failure when the script
    /// does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    );
}
