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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// What a scan of the tenant's <c>PipelineStep.ConfigJson</c> blobs found. <see cref="MatchCount"/> is the
/// number of steps whose stored config literally names the resource; <see cref="PipelineNames"/> names the
/// distinct pipelines those steps live in, so the user recognises WHAT breaks.
/// </summary>
/// <param name="IsMinimum">
/// True when the tenant also holds steps whose reference cannot be read from stored config — a scanned field
/// holding a <c>{{template}}</c> placeholder, a <c>run_code</c> step that resolves resources through the SDK
/// at run time, or a config blob that is not readable JSON. In that case the match count is a verified FLOOR,
/// not a total, and the confirm surface must say so.
/// </param>
public sealed record PipelineStepReferenceScan(
    int MatchCount,
    IReadOnlyList<string> PipelineNames,
    bool IsMinimum
);

/// <summary>
/// The triggers that run one action directly (no pipeline) with the resource in its settings.
/// <paramref name="IsMinimum"/> is true when a trigger's settings cannot be read from storage.
/// </summary>
public sealed record DirectActionScan(IReadOnlyList<BindingUsage> Usages, bool IsMinimum);

/// <summary>
/// What a scan of the tenant's command replies found:how many commands carry the token in their reply text,
/// and the names of the first few so the user recognises WHICH replies break.
/// </summary>
public sealed record CommandReplyReferenceScan(int MatchCount, IReadOnlyList<string> CommandNames);

/// <summary>How a scanned config value is compared to the resource's tokens.</summary>
public enum ReferenceMatchMode
{
    /// <summary>The stored value IS the token — a resource named by id or by name slug.</summary>
    Exact,

    /// <summary>The stored value CONTAINS the token — a resource embedded in a longer string, such as an
    /// asset whose serving URL is pasted into a config field.</summary>
    Contains,

    /// <summary>Like <see cref="Contains"/>, but EVERY top-level string field is examined rather than a named
    /// few — the mode for a resource that can be pasted into any field, such as an asset URL. A non-string
    /// field (a nested object or array) cannot be read this way and makes the total a floor.</summary>
    ContainsAnyField,
}

/// <summary>
/// Counts the pipeline steps that reference a resource which has NO foreign key — sound clips and widgets are
/// named inside the opaque <c>PipelineStep.ConfigJson</c> blob, so the database cannot answer "what breaks if
/// I delete this?" with a join. This scanner answers it by reading the stored config, and is deliberately
/// explicit about the part it cannot see (see <see cref="PipelineStepReferenceScan.IsMinimum"/>) rather than
/// reporting a total it has not earned.
/// </summary>
public interface IPipelineStepReferenceScanner
{
    /// <summary>
    /// Scan every pipeline step in <paramref name="broadcasterId"/> for a top-level config field named in
    /// <paramref name="fieldNames"/> whose string value matches any of <paramref name="tokens"/>
    /// (case-insensitive) under <paramref name="matchMode"/>. A resource referenced by id OR by name passes
    /// both as tokens.
    /// </summary>
    Task<Result<PipelineStepReferenceScan>> ScanAsync(
        Guid broadcasterId,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> tokens,
        ReferenceMatchMode matchMode = ReferenceMatchMode.Exact,
        CancellationToken ct = default
    );

    /// <summary>
    /// Scan the triggers (command, reward, timer and the other binding surfaces) that run
    /// <paramref name="actionType"/> directly, without a pipeline, for a settings field named in
    /// <paramref name="fieldNames"/> that equals any of <paramref name="tokens"/> (case-insensitive).
    /// </summary>
    Task<Result<DirectActionScan>> ScanDirectActionsAsync(
        Guid broadcasterId,
        string actionType,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> tokens,
        CancellationToken ct = default
    );

    /// <summary>
    /// Count the tenant's pipeline steps whose ACTION TYPE is one of <paramref name="actionTypes"/> — the way
    /// to answer "what stops working if this provider is disconnected?", where the dependency is the action
    /// itself (a Spotify skip, a Discord notification) rather than a value inside its config.
    /// </summary>
    Task<Result<PipelineStepReferenceScan>> CountByActionTypesAsync(
        Guid broadcasterId,
        IReadOnlyList<string> actionTypes,
        CancellationToken ct = default
    );

    /// <summary>
    /// Count the tenant's commands whose reply text (<c>TemplateResponse</c> or any of
    /// <c>TemplateResponses</c>) contains any of <paramref name="tokens"/> (case-insensitive) — the way to
    /// answer "which replies use this resource?" for a resource written into reply text, like a
    /// <c>{list.pick.name}</c> placeholder.
    /// </summary>
    Task<Result<CommandReplyReferenceScan>> ScanCommandRepliesAsync(
        Guid broadcasterId,
        IReadOnlyList<string> tokens,
        CancellationToken ct = default
    );
}
