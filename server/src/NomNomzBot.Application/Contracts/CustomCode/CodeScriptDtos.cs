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

using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.CustomCode.ValueObjects;

namespace NomNomzBot.Application.Contracts.CustomCode;

/// <summary>
/// Create a named script + its Version 1 (custom-code.md §4). No BroadcasterId (broker invariant). <c>Kind</c> is
/// <c>script</c> (the default) or <c>library</c>.
/// </summary>
public sealed record CreateCodeScriptRequest(
    string Name,
    string? Description,
    string SourceCode,
    string? Kind = null
);

/// <summary>Append a new immutable version; <c>Publish</c> = save-and-swap on valid (custom-code.md §4).</summary>
public sealed record CreateCodeScriptVersionRequest(string SourceCode, bool Publish);

/// <summary>
/// A library of the channel as the editor needs it to type <c>import ... from '@lib/&lt;slug&gt;'</c>: its import
/// name, its entry file and the files of its published version.
/// </summary>
public sealed record ScriptLibraryDto(
    string Slug,
    string Name,
    string Entry,
    IReadOnlyDictionary<string, string> Files
);

/// <summary>What the channel's plan allows: <c>IncludesScripts</c> is false when it has no code scripts.</summary>
public sealed record ScriptPlanDto(bool IncludesScripts);

/// <summary>Toggle a script's enabled state (custom-code.md §5).</summary>
public sealed record SetCodeScriptEnabledRequest(bool IsEnabled);

/// <summary>Rename a script or library (custom-code.md §5).</summary>
public sealed record RenameCodeScriptRequest(string Name);

public sealed record CodeScriptSummaryDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsEnabled,
    int? CurrentVersion,
    string CurrentValidationStatus,
    string? LastRuntimeError,
    DateTime? LastRanAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string Kind
);

public sealed record CodeScriptDetailDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsEnabled,
    string Language,
    Guid? CurrentVersionId,
    CodeScriptVersionDto? CurrentVersion,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<WidgetSettingsField> SettingsFields,
    IReadOnlyDictionary<string, object?> SettingsValues,
    string Kind
)
{
    /// <summary>What was built again because this library was published just now; empty on a plain read.</summary>
    public IReadOnlyList<LibraryRebuildDto> Rebuilt { get; init; } = [];
}

/// <summary>The values PUT of a script's generated settings form: <c>key → value</c>, checked against the published schema.</summary>
public sealed record SaveCodeScriptSettingsRequest(IReadOnlyDictionary<string, object?> Values);

public sealed record CodeScriptVersionDto(
    Guid Id,
    Guid CodeScriptId,
    int Version,
    string SourceCode,
    string CompiledHash,
    string ValidationStatus,
    IReadOnlyList<ScriptValidationError> ValidationErrors,
    IReadOnlyList<string> DeclaredCapabilities,
    DateTime? PublishedAt,
    DateTime CreatedAt
)
{
    /// <summary>What was built again because this library was published just now; empty on a plain read.</summary>
    public IReadOnlyList<LibraryRebuildDto> Rebuilt { get; init; } = [];
}
