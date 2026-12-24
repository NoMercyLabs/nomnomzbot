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

namespace NomNomzBot.Application.Contracts.Gdpr;

// GDPR use-case contracts (gdpr-crypto.md §4.2/§4.3). Enum-like fields are validated strings matching the
// schema [VC:enum] sets; validation lives in the services, so an invalid value fails as VALIDATION_FAILED,
// never as a silent default.

/// <summary>
/// Grants (upserts) the single active consent row for (BroadcasterId, SubjectUserId, ConsentType).
/// <c>ProofOfConsentIp</c> is accepted for forward-compatibility but deliberately NOT persisted today —
/// <c>ConsentRecord.IpAddressCipher</c> is unused by design (the entity's own doc-comment governs;
/// proportionate privacy over speculative sealing).
/// </summary>
public sealed record GrantConsentRequest(
    Guid SubjectUserId,
    Guid? BroadcasterId,
    string ConsentType,
    string LawfulBasis,
    string? ConsentVersion,
    string? Source,
    string? ProofOfConsentIp
);

public sealed record RequestErasureRequest(
    Guid SubjectUserId,
    Guid? BroadcasterId,
    string RequestedBy,
    string Scope
);

public sealed record RequestExportRequest(
    Guid SubjectUserId,
    Guid? BroadcasterId,
    string RequestedBy
);

public sealed record RequestOptOutRequest(
    Guid SubjectUserId,
    Guid? BroadcasterId,
    string RequestedBy
);

/// <summary>The caller's own opt-outs: in the channel of the request, and in every channel.</summary>
public sealed record PrivacyOptOutStateDto(bool ThisChannel, bool EveryChannel);

public sealed record ConsentRecordDto(
    Guid Id,
    Guid? BroadcasterId,
    Guid SubjectUserId,
    string ConsentType,
    string Status,
    string LawfulBasis,
    string? ConsentVersion,
    DateTime GrantedAt,
    DateTime? WithdrawnAt,
    DateTime? ExpiresAt
);

public sealed record ErasureRequestDto(
    Guid Id,
    Guid SubjectUserId,
    string SubjectIdHash,
    Guid? BroadcasterId,
    string RequestType,
    string RequestedBy,
    string Status,
    string Scope,
    bool CryptoShredApplied,
    bool AnonymizationApplied,
    int RowsAffected,
    string? ExportLocation,
    string? ExportFormat,
    string? FailureReason,
    DateTime RequestedAt,
    DateTime? CompletedAt
);

/// <summary>
/// The machine-readable export result. <c>Document</c> carries the full Newtonsoft-serialized JSON export
/// document inline (as-built extension of the spec shape — the self-service endpoint hands the document
/// straight to the caller; there is no file store behind <c>ExportLocation</c>, which is the API path that
/// identifies the request). The document leaves chat messages out when <c>ChatMessagesTotal</c> is higher than
/// <c>ChatMessagesIncluded</c>, and spoken phrases when <c>SpokenPhrasesTotal</c> is higher than
/// <c>SpokenPhrasesIncluded</c>.
/// </summary>
public sealed record DataExportDto(
    Guid ErasureRequestId,
    string ExportFormat,
    string ExportLocation,
    long SizeBytes,
    int RowsAffected,
    DateTime GeneratedAt,
    string Document,
    int ChatMessagesIncluded,
    int ChatMessagesTotal,
    int SpokenPhrasesIncluded,
    int SpokenPhrasesTotal
);

/// <summary>Internal per-erasure report shape (persisted as <c>ErasureRequest.ReportJson</c>).</summary>
public sealed record AnonymizationReport(
    int TablesAffectedCount,
    int RowsAffected,
    IReadOnlyList<string> TablesAffected
);

/// <summary>
/// The subject's erasure request for a read-only, counted preview (S-CONSEQ): what an erasure WOULD destroy,
/// counted from the real rows, before the irreversible save.
/// </summary>
public sealed record PreviewErasureRequest(Guid SubjectUserId, Guid? BroadcasterId);

/// <summary>
/// One counted category of the erasure blast radius. <paramref name="CategoryKey"/> is an i18n resource KEY
/// (never a rendered sentence — the client owns the language); <paramref name="RowCount"/> is a real
/// <c>COUNT</c> over the rows the erasure pipeline would destroy, never an estimate.
/// </summary>
public sealed record ErasurePreviewCategoryDto(string CategoryKey, int RowCount);

/// <summary>
/// The counted preview of a GDPR erasure. <paramref name="Categories"/> lists ONLY non-zero categories, each
/// counted from real rows; <paramref name="TotalRows"/> is their sum. An empty list with a zero total is the
/// genuine "nothing would be destroyed" answer — the client must say so explicitly, never render a blank.
/// <paramref name="SubjectAlreadyAnonymized"/> is true when the profile row has already been anonymized (a
/// repeat erasure is idempotent and would not re-anonymize it).
/// </summary>
public sealed record ErasurePreviewDto(
    bool SubjectAlreadyAnonymized,
    int TotalRows,
    IReadOnlyList<ErasurePreviewCategoryDto> Categories
);

/// <summary>
/// Which requests a list returns. <paramref name="SubjectUserId"/> scopes to one subject (the self-service
/// plane always passes the caller); null lists every subject (the audited compliance plane).
/// <paramref name="Status"/> and <paramref name="RequestType"/> are schema [VC:enum] values
/// (<c>running</c> | <c>completed</c> | <c>failed</c> …, <c>erasure</c> | <c>export</c> | <c>opt_out</c>);
/// an unknown value fails as VALIDATION_FAILED, never as a silent empty page.
/// </summary>
public sealed record ErasureRequestQuery(
    Guid? SubjectUserId,
    Guid? BroadcasterId,
    string? Status = null,
    string? RequestType = null
);

/// <summary>
/// Platform-wide request counts by status, counted from the real ledger rows — the compliance console's
/// at-a-glance line. <paramref name="Total"/> is the sum of the five statuses the schema allows.
/// </summary>
public sealed record ErasureRequestSummaryDto(
    int Total,
    int Pending,
    int Running,
    int Completed,
    int Failed,
    int Cancelled
);
