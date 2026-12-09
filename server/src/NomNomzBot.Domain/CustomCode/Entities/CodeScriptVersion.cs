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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.CustomCode.Entities;

/// <summary>
/// An immutable, validated version of a <see cref="CodeScript"/> (schema H.6, APPEND-ONLY + soft-delete).
/// Validate-on-save records the transpiled JS + hash + declared capabilities + the validation outcome;
/// corrections are a NEW version, never an edit (tamper-evident history) — deleting a version never rewrites
/// or replaces it, it only hides it via <see cref="SoftDeletableEntity.DeletedAt"/> (S-OWN06: the owner needs
/// to prune old versions from the history list; the row itself is retained for audit like every other
/// soft-deletable entity). JSON columns are raw strings the service (de)serializes. One row per
/// <c>(script, version)</c>.
/// </summary>
public class CodeScriptVersion : SoftDeletableEntity, ITenantScoped
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CodeScriptId { get; set; }
    public Guid BroadcasterId { get; set; }
    public int Version { get; set; }
    public string SourceCode { get; set; } = null!;

    /// <summary>
    /// The multi-file project source (dev-platform.md §4): raw JSON of a <c>path → content</c> map, e.g.
    /// <c>{"index.ts":"…","lib/util.ts":"…"}</c>. A single-file authoring save is just a one-entry map. Null only on
    /// legacy rows the backfill has not touched; <see cref="SourceCode"/> stays the compiled entry's content.
    /// </summary>
    public string? FilesJson { get; set; }

    /// <summary>
    /// Raw JSON of the project manifest — <c>{ entry, kind, framework, dependencies[] }</c> (dev-platform.md §4.2).
    /// <c>kind</c> is <c>script</c>; <c>entry</c> names the compiled module.
    /// </summary>
    public string? ManifestJson { get; set; }

    /// <summary>
    /// Raw JSON of the settings form this version declares (<c>NomNomz.defineSettings</c> in its code or a
    /// <c>settings.json</c>): a list of fields in the widget settings contract. Null when the version declares none.
    /// Set once, when the version is built, so a published version always carries the form it was written with.
    /// </summary>
    public string? SettingsSchemaJson { get; set; }

    public string? CompiledJs { get; set; }
    public string? CompiledHash { get; set; }

    /// <summary><c>valid</c> | <c>rejected</c> | <c>pending</c>.</summary>
    public string ValidationStatus { get; set; } = "pending";

    /// <summary>Raw JSON of <c>IReadOnlyList&lt;ScriptValidationError&gt;</c> (null when valid).</summary>
    public string? ValidationErrorsJson { get; set; }

    /// <summary>Raw JSON of <c>IReadOnlyList&lt;string&gt;</c> capability keys.</summary>
    public string DeclaredCapabilitiesJson { get; set; } = "[]";
    public DateTime? PublishedAt { get; set; }
    public Guid? AuthorUserId { get; set; }
}
