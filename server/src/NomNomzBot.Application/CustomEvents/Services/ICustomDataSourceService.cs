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

namespace NomNomzBot.Application.CustomEvents.Services;

/// <summary>
/// CRUD management for a broadcaster's custom data sources (custom-events.md §3).
/// </summary>
public interface ICustomDataSourceService
{
    Task<Result<PagedList<CustomDataSourceDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>
    /// Autocomplete search over the channel's custom data sources by name or display name — powers the
    /// "pick a source" inputs. An empty query returns the first <paramref name="limit"/> sources ordered by
    /// display name; <paramref name="limit"/> is clamped to a safe ceiling.
    /// </summary>
    Task<Result<IReadOnlyList<CustomDataSourceOptionDto>>> SearchAsync(
        Guid broadcasterId,
        string? query,
        int limit,
        CancellationToken ct = default
    );

    Task<Result<CustomDataSourceDto>> GetAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    );

    Task<Result<CustomDataSourceDto>> CreateAsync(
        Guid broadcasterId,
        Guid actorUserId,
        UpsertCustomDataSourceRequest request,
        CancellationToken ct = default
    );

    Task<Result<CustomDataSourceDto>> UpdateAsync(
        Guid broadcasterId,
        Guid id,
        Guid actorUserId,
        UpsertCustomDataSourceRequest request,
        CancellationToken ct = default
    );

    Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid id,
        Guid actorUserId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Fires a <c>CustomDataReceivedEvent</c> from a sample payload so the streamer can wire and
    /// preview a pipeline trigger before deploying the real source.
    /// </summary>
    Task<Result> TestAsync(
        Guid broadcasterId,
        Guid id,
        string samplePayload,
        CancellationToken ct = default
    );

    Task<Result<IReadOnlyList<CustomDataSourcePresetDto>>> ListPresetsAsync(
        CancellationToken ct = default
    );

    /// <summary>
    /// One-off GET against the source's configured <c>EndpointUrl</c> (the same SSRF-gated egress seam the poll
    /// ingress uses) so the operator can see the endpoint's real JSON shape and pick a key instead of typing a
    /// JSONPath blind. Returns the fetched body (possibly truncated to the response cap) plus a flattened list of
    /// the leaf key-paths found in it, in <c>$.foo.bar</c> field-map syntax. Fails when the source has no usable
    /// endpoint URL, the host is not on an enabled egress allowlist, or the fetch itself errors.
    /// </summary>
    Task<Result<CustomDataSourceTestFetchDto>> TestFetchAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this custom data source (S-CONSEQ). A source has NO foreign
    /// key: it fires the event type <c>custom.{name}</c>, so the automation that breaks is the event responses
    /// bound to that type, plus the widgets whose source reads the same key. Template text and code scripts can
    /// name the source too and cannot be read, so the total is a MINIMUM. Returns a failure when the source does
    /// not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    );
}

// ── DTOs ─────────────────────────────────────────────────────────────────────

public sealed record UpsertCustomDataSourceRequest(
    string Name,
    string DisplayName,
    string SourceKind,
    string? PresetKey,
    string? EndpointUrl,
    string? AuthSecret,
    IReadOnlyDictionary<string, string> FieldMap,
    int? PollIntervalSeconds,
    bool IsEnabled
);

/// <summary>
/// Safe read projection — the <c>AuthSecret</c> is never echoed; only its presence is surfaced.
/// </summary>
public sealed record CustomDataSourceDto(
    Guid Id,
    string Name,
    string DisplayName,
    string SourceKind,
    string? PresetKey,
    string? EndpointUrl,
    bool HasAuthSecret,
    IReadOnlyDictionary<string, string> FieldMap,
    int? PollIntervalSeconds,
    bool IsEnabled,
    DateTime? LastReceivedAt,
    IReadOnlyDictionary<string, string> FieldErrors,
    CustomDataSourceErrorDto? LastError,
    DateTime? StoppedAt,
    string? InboundUrl = null
);

/// <summary>
/// Why the last check failed, as a kind the client has words for: <c>http_status</c>, <c>too_large</c>,
/// <c>timeout</c>, <c>unreachable</c>, <c>not_allowed</c>, <c>no_address</c>, <c>refused</c>,
/// <c>dropped</c>, <c>unreadable</c>, <c>secret_unreadable</c> or <c>other</c>.
/// </summary>
public sealed record CustomDataSourceErrorDto(string Kind, int? HttpStatus = null);

public sealed record CustomDataSourcePresetDto(
    string Key,
    string DisplayName,
    string SourceKind,
    string? EndpointUrl,
    string? AuthKindHint,
    IReadOnlyDictionary<string, string> FieldMap
);

/// <summary>Minimal option projection for pick-list / autocomplete inputs (id + name + display name).</summary>
public sealed record CustomDataSourceOptionDto(Guid Id, string Name, string DisplayName);

/// <summary>
/// The result of a one-off test fetch against a source's configured endpoint. <see cref="RawJson"/> is the raw
/// fetched body (subject to the shared response-byte cap); <see cref="KeyPaths"/> is every leaf field-map path
/// (<c>$.foo.bar</c> syntax) found in it, capped so a huge/deeply-nested document can't flood the picker.
/// </summary>
public sealed record CustomDataSourceTestFetchDto(
    string RawJson,
    IReadOnlyList<string> KeyPaths,
    bool Truncated
);
