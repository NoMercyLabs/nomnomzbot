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
using NomNomzBot.Application.Contracts.Gdpr;

namespace NomNomzBot.Application.Services;

/// <summary>
/// The GDPR erasure / export / opt-out orchestrator (gdpr-crypto.md §3.7) — supersedes the legacy
/// <c>IGdprService</c>. Drives the self-service my-data plane (<c>GdprController</c>) and the operator
/// compliance plane (<c>ComplianceController</c>). Every request is recorded as an <c>ErasureRequest</c> row
/// and audited append-only in <c>ComplianceAuditLog</c>.
/// <para>
/// Two-phase write semantics: the <c>ErasureRequest</c> row is persisted in its own save BEFORE the pipeline
/// transaction begins, so the request record survives a mid-pipeline rollback; the destructive pipeline runs
/// in ONE <c>IUnitOfWork</c> transaction; a failure rolls that back and stamps <c>Status=failed</c> +
/// the failure audit row in a third, separate save.
/// </para>
/// </summary>
public interface IErasureService
{
    /// <summary>
    /// Executes the full erasure pipeline for the subject in one transaction: profile anonymization,
    /// chat/records/viewer-data scrub (cross-channel, ignoring soft-delete), vaulted OAuth token revocation,
    /// auth-session/refresh-token revocation + residual IP scrub, consent withdrawal, and O(1) crypto-shred
    /// of the subject's DEK(s). Completes the request with an <c>AnonymizationReport</c> and a
    /// <c>completed</c> audit row; on any step failure the transaction rolls back and the surviving request
    /// row is marked <c>failed</c> (audit <c>Outcome=failed</c>). Idempotent on already-anonymized subjects.
    /// </summary>
    /// <summary>
    /// Read-only, counted preview of what <see cref="RequestErasureAsync"/> would destroy for the subject
    /// (S-CONSEQ: a destructive save announces its real blast radius BEFORE it happens). Counts the exact same
    /// row sets the pipeline deletes/revokes — chat messages, records, per-viewer data, legacy service tokens,
    /// vaulted OAuth connections, refresh tokens, auth sessions, active consents and the resolvable DEKs —
    /// with real <c>COUNT</c>s. Mutates nothing and writes no request row.
    /// </summary>
    Task<Result<ErasurePreviewDto>> PreviewErasureAsync(
        PreviewErasureRequest request,
        CancellationToken cancellationToken = default
    );

    Task<Result<ErasureRequestDto>> RequestErasureAsync(
        RequestErasureRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Which opt-outs the person has, for the channel given and for every channel.</summary>
    Task<Result<PrivacyOptOutStateDto>> GetOptOutStateAsync(
        Guid subjectUserId,
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Undoes what an opt-out in the same reach set: a null channel lifts the every-channel choice, a channel
    /// lifts that channel's. A leaderboard opt-out the person set on their own stays.
    /// </summary>
    Task<Result> RequestOptBackInAsync(
        RequestOptOutRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Operator re-run of a FAILED erasure (the admin console's data-requests list): the same request row
    /// goes back to <c>running</c> and through the same pipeline as <see cref="RequestErasureAsync"/>,
    /// ending <c>completed</c> or <c>failed</c> again. The attempt is audited as <c>platform_iam</c>. Only a
    /// failed erasure can be re-run: a completed one is refused (<c>ERASURE_ALREADY_COMPLETED</c>), a
    /// pending/running one is refused (<c>ERASURE_IN_PROGRESS</c>), and a cancelled request or any
    /// export/opt-out is refused (<c>ERASURE_NOT_RETRYABLE</c>) — nothing is erased on a refusal.
    /// </summary>
    Task<Result<ErasureRequestDto>> RetryErasureAsync(
        Guid erasureRequestId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Produces the machine-readable JSON export document (Newtonsoft-serialized) of everything held about
    /// the subject — profile, chat, records, connected services, vaulted OAuth connections (never token
    /// ciphertext), and consents. Read-only w.r.t. subject data; records the request + an <c>export</c>
    /// audit row.
    /// </summary>
    Task<Result<DataExportDto>> RequestExportAsync(
        RequestExportRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Legitimate-interest processing opt-out (the lighter kind): withdraws the subject's
    /// <c>marketing</c> / <c>leaderboard_opt_in</c> consents and flags analytics processing opt-out on the
    /// subject's viewer profiles. No key destruction, no data scrub; audited as <c>consent_change</c>.
    /// </summary>
    Task<Result<ErasureRequestDto>> RequestOptOutAsync(
        RequestOptOutRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Reads one request. Callers own subject-scoping (the self-service plane hides foreign requests).</summary>
    Task<Result<ErasureRequestDto>> GetRequestAsync(
        Guid erasureRequestId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Pages requests matching <paramref name="query"/>, newest first (see <see cref="ErasureRequestQuery"/>
    /// for who sees whose requests).
    /// </summary>
    Task<Result<PagedList<ErasureRequestDto>>> ListRequestsAsync(
        PaginationParams pagination,
        ErasureRequestQuery query,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Counts every subject's requests by status — the compliance plane's monitor line. Platform-wide by
    /// design; callers own the gate (<c>audit:read</c>).
    /// </summary>
    Task<Result<ErasureRequestSummaryDto>> GetRequestSummaryAsync(
        CancellationToken cancellationToken = default
    );
}
