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

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using NomNomzBot.Application.Abstractions.Localization;

namespace NomNomzBot.Application.Commands.Dtos;

/// <summary>
/// Full pipeline details including the deserialized node graph cache.
/// </summary>
/// <param name="ParameterNames">
/// The named sub-pipeline parameters this pipeline declares (S-PIPE-TREE-d2b(a)), deserialized from
/// <see cref="NomNomzBot.Domain.Commands.Entities.Pipeline.ParameterNamesJson"/> — null/empty when the
/// pipeline declares none, in which case a caller's <c>run_pipeline</c> block falls back to positional
/// <c>args</c>. Surfaced so the pipeline builder can render one labelled field per declared name when this
/// pipeline is picked as a <c>run_pipeline</c> target, instead of a raw positional/generic argument list.
/// </param>
public sealed record PipelineDto(
    Guid Id,
    string ChannelId,
    string Name,
    string? Description,
    bool IsEnabled,
    string TriggerKind,
    [property: JsonPropertyName("graph")] JsonElement? GraphJsonCache,
    long TriggerCount,
    DateTime? LastTriggeredAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<string>? ParameterNames
)
{
    public IReadOnlyList<PipelineInputDefinition> Inputs { get; init; } = [];

    /// <summary>
    /// Set by a save only: each browser source the saved steps need that is not open now. Informs the person
    /// who saved; the save itself always succeeds, and a step that finds its source missing is skipped at run
    /// time as before.
    /// </summary>
    public IReadOnlyList<MissingSourceDto> MissingSources { get; init; } = [];
}

/// <summary>One required browser source a saved pipeline needs but that is not open now.</summary>
/// <param name="SurfaceKey">The gallery key of the required overlay (for example <c>tts_caption</c>), the key the
/// OBS page's required overlays are named by.</param>
/// <param name="ActionTypes">The distinct action types in the pipeline that need it.</param>
public sealed record MissingSourceDto(string SurfaceKey, IReadOnlyList<string> ActionTypes);

/// <summary>Lightweight pipeline summary for list views.</summary>
/// <param name="ParameterNames">See <see cref="PipelineDto.ParameterNames"/> — carried on the list item too so
/// the <c>run_pipeline</c> target picker (fed by the list endpoint) knows a target's declared parameters without
/// a second per-row fetch.</param>
public sealed record PipelineListItemDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsEnabled,
    long TriggerCount,
    DateTime? LastTriggeredAt,
    DateTime UpdatedAt,
    IReadOnlyList<string>? ParameterNames
)
{
    public IReadOnlyList<PipelineInputDefinition> Inputs { get; init; } = [];

    /// <summary>True when the platform seeded this pipeline (e.g. the raid flows), so it can be restored to
    /// the platform default.</summary>
    public bool HasPlatformDefault { get; init; }
}

/// <summary>
/// Parses <see cref="NomNomzBot.Domain.Commands.Entities.Pipeline.ParameterNamesJson"/> into its declared name
/// list. Malformed/absent JSON is treated as "no declared parameters" — a labelling aid, never a hard schema a
/// bad row should be able to break a mapping over. Shared by every place a
/// <see cref="NomNomzBot.Domain.Commands.Entities.Pipeline"/> entity is projected into a DTO that carries
/// <c>ParameterNames</c>.
/// </summary>
public static class PipelineParameterNames
{
    public static IReadOnlyList<string>? Parse(string? parameterNamesJson)
    {
        IReadOnlyList<string> names =
        [
            .. PipelineInputs.Parse(parameterNamesJson).Select(input => input.Name),
        ];
        return names.Count == 0 ? null : names;
    }
}

/// <summary>
/// One configuration field of a pipeline action block — drives which typed control the builder's step form
/// renders (S045) instead of a free-text box. <c>Kind</c> is the serialized name of a
/// <see cref="NomNomzBot.Application.Abstractions.Pipeline.PipelineActionFieldKind"/> value (e.g. <c>"number"</c>,
/// <c>"enum"</c>, <c>"discord_channel"</c>). <c>Options</c> is populated only for <c>"enum"</c> fields.
/// <c>OptionsFrom</c> is the name to ask the choices by, for a field whose value is picked from a list; else null.
/// </summary>
public sealed record PipelineActionFieldDto(
    string Name,
    string Kind,
    bool Required,
    bool Repeatable,
    IReadOnlyList<string>? Options,
    LocalizedText? Description,
    bool Templated = false,
    bool DeclaresVariable = false,
    string? DeclaredVariableDefault = null,
    int? MaxItems = null,
    string? Group = null,
    LocalizedText? Placeholder = null,
    string? OptionsFrom = null
);

/// <summary>One available pipeline action block, for the builder's palette (commands-pipelines.md §3.13).</summary>
public sealed record PipelineActionDescriptorDto(
    string Type,
    LocalizedText Category,
    LocalizedText Description,
    IReadOnlyList<PipelineActionFieldDto> Fields
);

/// <summary>One available pipeline condition type, for the builder's condition picker.</summary>
public sealed record PipelineConditionDescriptorDto(string Type);

/// <summary>
/// The full palette the pipeline builder renders from — every registered action + condition, sourced from the
/// backend so the builder can never drift out of sync (replaces the hand-maintained frontend catalogue).
/// </summary>
public sealed record PipelineCatalogueDto(
    IReadOnlyList<PipelineActionDescriptorDto> Actions,
    IReadOnlyList<PipelineConditionDescriptorDto> Conditions
);

/// <summary>Request to create a new pipeline.</summary>
public sealed record CreatePipelineDto
{
    [Required, MaxLength(200)]
    public string Name { get; init; } = null!;

    [MaxLength(500)]
    public string? Description { get; init; }

    public bool IsEnabled { get; init; } = true;

    [MaxLength(30)]
    public string TriggerKind { get; init; } = "manual";

    [JsonPropertyName("graph")]
    public object? GraphJsonCache { get; init; }

    public IReadOnlyList<PipelineInputDefinition>? Inputs { get; init; }
}

/// <summary>Request to update an existing pipeline.</summary>
public sealed record UpdatePipelineDto
{
    [MaxLength(200)]
    public string? Name { get; init; }

    [MaxLength(500)]
    public string? Description { get; init; }

    public bool? IsEnabled { get; init; }

    [MaxLength(30)]
    public string? TriggerKind { get; init; }

    [JsonPropertyName("graph")]
    public object? GraphJsonCache { get; init; }

    public IReadOnlyList<PipelineInputDefinition>? Inputs { get; init; }

    /// <summary>
    /// The <c>updatedAt</c> of the version this save was built on. When the pipeline was saved after it, the
    /// save is refused (CONCURRENCY_CONFLICT) so the editor can ask: keep mine, or load theirs. Left out, the
    /// save is written as before.
    /// </summary>
    public DateTime? ExpectedUpdatedAt { get; init; }
}

/// <summary>
/// The real, counted set of rows that reference a pipeline right now — surfaced in the delete
/// confirmation BEFORE the save, never estimated. <see cref="TotalReferences"/> is zero exactly
/// when nothing references the pipeline; the dashboard must render that as an explicit
/// "nothing else references this" statement, not an empty/ambiguous state.
/// </summary>
public sealed record PipelineBlastRadiusDto(
    int CommandCount,
    IReadOnlyList<string> CommandNames,
    int ChatTriggerCount,
    IReadOnlyList<string> ChatTriggerPatterns,
    int TimerCount,
    IReadOnlyList<string> TimerNames,
    int EventResponseCount,
    IReadOnlyList<string> EventResponseEventTypes
)
{
    public int TotalReferences => CommandCount + ChatTriggerCount + TimerCount + EventResponseCount;
}
