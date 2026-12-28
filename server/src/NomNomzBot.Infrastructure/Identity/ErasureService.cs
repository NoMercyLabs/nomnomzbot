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
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The GDPR erasure / export / opt-out orchestrator (gdpr-crypto.md §3.7, §5) — supersedes the legacy
/// <c>GdprService</c>, porting its proven mechanics (profile anonymization, cross-channel chat / records /
/// viewer-data scrub, vaulted-OAuth revocation through <see cref="IIntegrationTokenVault"/>) and adding the
/// crypto-shred (<see cref="ISubjectKeyService.DestroyKeyAsync"/>), auth-session revocation + residual-IP
/// scrub, consent withdrawal, and the <see cref="ErasureRequest"/> + <see cref="ComplianceAuditLog"/> ledger.
///
/// <para><b>Two-phase write semantics.</b> The <see cref="ErasureRequest"/> row is persisted in its OWN save
/// before the pipeline transaction begins — the request record must survive any pipeline rollback. The
/// destructive pipeline then runs inside one <see cref="IUnitOfWork"/> transaction (collaborators like the
/// token vault and the DEK store save mid-pipeline on the same scoped context, so their writes join the same
/// transaction). On failure the transaction rolls back, the change tracker is cleared (so the rolled-back
/// mutations cannot be silently re-flushed), and a third, separate save stamps <c>Status=failed</c> +
/// the <c>Outcome=failed</c> audit row onto the surviving request.</para>
/// </summary>
public sealed class ErasureService : IErasureService
{
    private static readonly IReadOnlySet<string> RequestedByValues = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "self_service",
        "broadcaster",
        "platform_iam",
    };

    private static readonly IReadOnlySet<string> ScopeValues = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "deployment",
        "instance",
        "channel",
    };

    // Nothing writes "pending" or "cancelled"; an older client may still filter on them.
    private static readonly IReadOnlySet<string> StatusValues = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "pending",
        ErasureRequestStatus.Running,
        ErasureRequestStatus.Completed,
        ErasureRequestStatus.Failed,
        "cancelled",
    };

    private static readonly IReadOnlySet<string> RequestTypeValues = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "erasure",
        "export",
        "opt_out",
    };

    /// <summary>Consent types an opt-out withdraws (legitimate-interest processing, gdpr-crypto.md §3.7).</summary>
    private static readonly IReadOnlyList<string> OptOutConsentTypes =
    [
        ConsentTypes.Marketing,
        ConsentTypes.LeaderboardOptIn,
    ];

    private readonly IApplicationDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IIntegrationTokenVault _vault;
    private readonly ISubjectKeyService _subjectKeys;
    private readonly IConsentService _consents;
    private readonly ISessionRevocationService _sessionRevocation;
    private readonly IEventBus _eventBus;
    private readonly IReadOnlyList<IPersonLiveWork> _liveWork;
    private readonly IRunOnceGuard _runOnceGuard;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ErasureService> _logger;

    public ErasureService(
        IApplicationDbContext db,
        IUnitOfWork unitOfWork,
        IIntegrationTokenVault vault,
        ISubjectKeyService subjectKeys,
        IConsentService consents,
        ISessionRevocationService sessionRevocation,
        IEventBus eventBus,
        IEnumerable<IPersonLiveWork> liveWork,
        IRunOnceGuard runOnceGuard,
        TimeProvider timeProvider,
        ILogger<ErasureService> logger
    )
    {
        _liveWork = [.. liveWork];
        _runOnceGuard = runOnceGuard;
        _db = db;
        _unitOfWork = unitOfWork;
        _vault = vault;
        _subjectKeys = subjectKeys;
        _consents = consents;
        _sessionRevocation = sessionRevocation;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // ── Erasure ────────────────────────────────────────────────────────────────

    // The i18n resource KEYS for the counted preview categories. The backend never ships a rendered
    // sentence: the dashboard owns en/nl. One key per row set the erasure pipeline actually destroys.
    private const string ProfileCategoryKey = "gdpr_erasure_category_profile";
    private const string IdentitiesCategoryKey = "gdpr_erasure_category_identities";
    private const string ChatMessagesCategoryKey = "gdpr_erasure_category_chat_messages";
    private const string SpokenPhrasesCategoryKey = "gdpr_erasure_category_spoken_phrases";
    private const string ChannelEventsCategoryKey = "gdpr_erasure_category_channel_events";
    private const string RecordsCategoryKey = "gdpr_erasure_category_records";
    private const string ViewerDataCategoryKey = "gdpr_erasure_category_viewer_data";
    private const string ServicesCategoryKey = "gdpr_erasure_category_services";
    private const string ConnectionsCategoryKey = "gdpr_erasure_category_connections";
    private const string RefreshTokensCategoryKey = "gdpr_erasure_category_refresh_tokens";
    private const string SessionsCategoryKey = "gdpr_erasure_category_sessions";
    private const string ConsentsCategoryKey = "gdpr_erasure_category_consents";
    private const string KeysCategoryKey = "gdpr_erasure_category_keys";
    private const string EventLogCategoryKey = "gdpr_erasure_category_event_log";

    private const string JournalTable = "EventJournals";

    private const string LiveWorkFailure =
        "What this person still has running in the bot could not be stopped, so no stored data was erased. "
        + "Run the erasure again.";

    // The model is only reachable on a real DbContext; the interface exposes sets, not the model.
    private PersonTableEraser EraserFor(User user, IReadOnlyList<PersonAccount> accounts) =>
        new((DbContext)_db, user.Id, accounts);

    private Task<JournalPersonRows> JournalOfAsync(
        User user,
        IReadOnlyList<PersonAccount> accounts,
        IReadOnlyList<Guid> ownKeys,
        CancellationToken cancellationToken
    ) =>
        JournalPersonRows.LoadAsync(
            (DbContext)_db,
            user,
            accounts,
            new EventPayloadProtector(_subjectKeys),
            ownKeys,
            cancellationToken
        );

    public async Task<Result<ErasurePreviewDto>> PreviewErasureAsync(
        PreviewErasureRequest request,
        CancellationToken cancellationToken = default
    )
    {
        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == request.SubjectUserId,
            cancellationToken
        );
        if (user is null)
            return Result.Failure<ErasurePreviewDto>("The subject was not found.", "NOT_FOUND");

        IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
            _db,
            user,
            cancellationToken
        );
        PersonTableEraser eraser = EraserFor(user, accounts);
        PersonModerationRows moderation = new((DbContext)_db, user.Id, accounts, eraser);
        Dictionary<string, int> plain = new([
            .. await moderation.CountAsync(cancellationToken),
            .. await eraser.CountAsync(cancellationToken),
        ]);
        foreach (IPersonLiveWork work in _liveWork)
            plain[work.Table] =
                plain.GetValueOrDefault(work.Table)
                + await work.CountAsync(user.Id, cancellationToken);
        plain.Remove("ChatMessages", out int chatMessages);
        plain.Remove("ViewerData", out int viewerData);
        plain.Remove("Services", out int services);
        // Every other table has no line of its own yet, so its rows count as records.
        int records = plain.Values.Sum();
        bool keepsIds = await KeptPlatformIds.AreNeededAsync(
            (DbContext)_db,
            user,
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        PersonAccountRows accountRows = new(_db, user, accounts, eraser, keepsIds);
        int identities = await accountRows.CountAsync(cancellationToken);
        OwnerSpeechRows speech = new(_db, user.Id);
        int spokenPhrases = await speech.CountAsync(cancellationToken);
        ChannelEventPerson eventPerson = new(user.Id, accounts);
        List<ChannelEvent> channelEvents = await eventPerson.FindRowsAsync(_db, cancellationToken);
        int connections = await PersonRows
            .Of(_db.IntegrationConnections, user.Id, accounts)
            .CountAsync(connection => connection.DeletedAt == null, cancellationToken);
        int refreshTokens = await PersonRows
            .Of(_db.RefreshTokens, user.Id, accounts)
            .CountAsync(token => token.RevokedAt == null, cancellationToken);
        int sessions = await PersonRows
            .Of(_db.AuthSessions, user.Id, accounts)
            .CountAsync(cancellationToken);
        int consents = await ActiveConsentsOf(user, accounts).CountAsync(cancellationToken);

        // The DEK count is resolved by the same §3.4 planner the pipeline shreds with — a read, never a
        // destroy. A resolver failure fails the WHOLE preview: a partial count rendered as the blast radius
        // would understate what erasure destroys, which is exactly the lie this preview exists to prevent.
        Result<IReadOnlyList<Guid>> resolvedKeys = await _subjectKeys.ResolveSubjectKeysAsync(
            user.Id,
            ConsentService.ComputeSubjectIdHash(user.Id),
            cancellationToken
        );
        if (resolvedKeys.IsFailure)
            return resolvedKeys.ToTyped<ErasurePreviewDto>();
        JournalPersonRows journal = await JournalOfAsync(
            user,
            accounts,
            resolvedKeys.Value,
            cancellationToken
        );
        int logEntries = await journal.CountAsync(cancellationToken);

        List<ErasurePreviewCategoryDto> categories = [];
        AddCategory(
            categories,
            ProfileCategoryKey,
            HoldsProfile(user) || accountRows.ClearsTwitchId ? 1 : 0
        );
        AddCategory(categories, IdentitiesCategoryKey, identities);
        AddCategory(categories, ChatMessagesCategoryKey, chatMessages);
        AddCategory(categories, SpokenPhrasesCategoryKey, spokenPhrases);
        AddCategory(categories, ChannelEventsCategoryKey, channelEvents.Count);
        AddCategory(categories, EventLogCategoryKey, logEntries);
        AddCategory(categories, RecordsCategoryKey, records);
        AddCategory(categories, ViewerDataCategoryKey, viewerData);
        AddCategory(categories, ServicesCategoryKey, services);
        AddCategory(categories, ConnectionsCategoryKey, connections);
        AddCategory(categories, RefreshTokensCategoryKey, refreshTokens);
        AddCategory(categories, SessionsCategoryKey, sessions);
        AddCategory(categories, ConsentsCategoryKey, consents);
        AddCategory(categories, KeysCategoryKey, resolvedKeys.Value.Count);

        return Result.Success(
            new ErasurePreviewDto(!HoldsProfile(user), categories.Sum(c => c.RowCount), categories)
        );
    }

    private IQueryable<ConsentRecord> ActiveConsentsOf(
        User user,
        IReadOnlyList<PersonAccount> accounts
    ) =>
        PersonRows
            .Of(_db.ConsentRecords, user.Id, accounts)
            .Where(consent =>
                consent.DeletedAt == null
                && consent.Status == "granted"
                && consent.WithdrawnAt == null
            );

    // Zero-count categories are omitted entirely: the client renders the explicit "nothing would be
    // destroyed" sentence off an empty list, and never a misleading "0 chat messages" line.
    private static void AddCategory(
        List<ErasurePreviewCategoryDto> categories,
        string key,
        int count
    )
    {
        if (count > 0)
            categories.Add(new ErasurePreviewCategoryDto(key, count));
    }

    public async Task<Result<ErasureRequestDto>> RequestErasureAsync(
        RequestErasureRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!RequestedByValues.Contains(request.RequestedBy))
            return Result.Failure<ErasureRequestDto>(
                $"Unknown requester kind '{request.RequestedBy}'.",
                "VALIDATION_FAILED"
            );
        string scope = string.IsNullOrWhiteSpace(request.Scope) ? "deployment" : request.Scope;
        if (!ScopeValues.Contains(scope))
            return Result.Failure<ErasureRequestDto>(
                $"Unknown erasure scope '{scope}'.",
                "VALIDATION_FAILED"
            );
        Result honored = ScopeRefusal(scope);
        if (honored.IsFailure)
            return honored.ToTyped<ErasureRequestDto>();

        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == request.SubjectUserId,
            cancellationToken
        );
        if (user is null)
            return Result.Failure<ErasureRequestDto>("The subject was not found.", "NOT_FOUND");

        string subjectIdHash = ConsentService.ComputeSubjectIdHash(user.Id);
        ErasureRequest erasureRequest = await CreateRequestRowAsync(
            user,
            subjectIdHash,
            request.BroadcasterId,
            requestType: "erasure",
            request.RequestedBy,
            scope,
            cancellationToken
        );

        return await RunErasureAsync(
            user,
            erasureRequest,
            subjectIdHash,
            request.RequestedBy,
            cancellationToken
        );
    }

    public async Task<Result<ErasureRequestDto>> RetryErasureAsync(
        Guid erasureRequestId,
        CancellationToken cancellationToken = default
    )
    {
        ErasureRequest? existing = await _db
            .ErasureRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == erasureRequestId, cancellationToken);
        if (existing is null)
            return Result.Failure<ErasureRequestDto>("The request was not found.", "NOT_FOUND");
        Result retryable = RetryRefusal(existing.RequestType, existing.Status);
        if (retryable.IsFailure)
            return retryable.ToTyped<ErasureRequestDto>();
        Result honored = ScopeRefusal(existing.Scope);
        if (honored.IsFailure)
            return honored.ToTyped<ErasureRequestDto>();

        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == existing.SubjectUserId,
            cancellationToken
        );
        if (user is null)
            return Result.Failure<ErasureRequestDto>("The subject was not found.", "NOT_FOUND");

        // Claim the row in one conditional UPDATE: only one caller can move it off "failed", so two
        // operators pressing re-run at the same moment never run the destructive pipeline twice.
        int claimed = await _db
            .ErasureRequests.Where(r =>
                r.Id == erasureRequestId && r.Status == ErasureRequestStatus.Failed
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(r => r.Status, ErasureRequestStatus.Running)
                        .SetProperty(r => r.FailureReason, (string?)null)
                        .SetProperty(r => r.CompletedAt, (DateTime?)null)
                        .SetProperty(r => r.UpdatedAt, _timeProvider.GetUtcNow().UtcDateTime),
                cancellationToken
            );
        if (claimed == 0)
            return Result.Failure<ErasureRequestDto>(
                "This erasure is already being re-run.",
                "ERASURE_IN_PROGRESS"
            );

        // The UPDATE bypassed the change tracker; a row this context already tracks would come back with the
        // pre-claim values, so mirror the claim onto the tracked instance.
        ErasureRequest erasureRequest = await _db.ErasureRequests.FirstAsync(
            r => r.Id == erasureRequestId,
            cancellationToken
        );
        erasureRequest.Status = ErasureRequestStatus.Running;
        erasureRequest.FailureReason = null;
        erasureRequest.CompletedAt = null;
        return await RunErasureAsync(
            user,
            erasureRequest,
            erasureRequest.SubjectIdHash,
            attemptedBy: "platform_iam",
            cancellationToken
        );
    }

    /// <summary>The erasure always covers every channel, so a request for one channel is refused, not widened.</summary>
    private static Result ScopeRefusal(string scope) =>
        scope switch
        {
            "channel" => Result.Failure(
                "An erasure covers every channel. It cannot be limited to one channel.",
                "VALIDATION_FAILED"
            ),
            _ => Result.Success(),
        };

    private static string ErasedUsernameOf(User user) => $"deleted_{user.Id:N}";

    /// <summary>False only for a cleared profile; chatting or signing in after an erasure fills it again.</summary>
    internal static bool HoldsProfile(User user) =>
        !user.IsAnonymized
        || user.Username != ErasedUsernameOf(user)
        || user.DisplayName != PersonTableEraser.ErasedDisplayName
        || user
            is { NickName: not null }
                or { ProfileImageUrl: not null }
                or { OfflineImageUrl: not null }
                or { Description: not null }
                or { Color: not null }
                or { EmailCipher: not null }
                or { PronounId: not null }
                or { AltPronounId: not null }
                or { ArrivalIntent: not null };

    /// <summary>Only a failed erasure may be re-run; every other state is refused with its own code.</summary>
    private static Result RetryRefusal(string requestType, string status) =>
        (requestType, status) switch
        {
            ("erasure", "failed") => Result.Success(),
            ("erasure", "completed") => Result.Failure(
                "This erasure already completed; there is nothing left to re-run.",
                "ERASURE_ALREADY_COMPLETED"
            ),
            ("erasure", "pending" or "running") => Result.Failure(
                "This erasure is still in progress.",
                "ERASURE_IN_PROGRESS"
            ),
            _ => Result.Failure("Only a failed erasure can be re-run.", "ERASURE_NOT_RETRYABLE"),
        };

    /// <summary>
    /// Runs the pipeline for a request row already marked <c>running</c>, then publishes the completion or
    /// stamps the failure. <paramref name="attemptedBy"/> is who ran THIS attempt, recorded on its audit row
    /// (a subject's own request re-run by an operator is audited as <c>platform_iam</c>).
    /// </summary>
    private async Task<Result<ErasureRequestDto>> RunErasureAsync(
        User user,
        ErasureRequest erasureRequest,
        string subjectIdHash,
        string attemptedBy,
        CancellationToken cancellationToken
    )
    {
        try
        {
            IReadOnlyList<(string Table, int Rows)> stopped = await StopLiveWorkAsync(
                user.Id,
                cancellationToken
            );
            // Before the transaction: the log can be long, and each part it cleans is saved at once, so a run
            // that stops halfway goes on from there.
            JournalPersonRows journal = await LoadJournalAsync(
                user,
                subjectIdHash,
                cancellationToken
            );
            JournalSweep sweep = await journal.EraseAsync(from: 0, cancellationToken);
            // A projection that read an entry before the sweep would write the person back into its table.
            await new RunningProjections(
                (DbContext)_db,
                _runOnceGuard,
                _timeProvider
            ).WaitForEndAsync(cancellationToken);
            // Retriable unit — a bare Begin/Commit is rejected by Npgsql's retrying execution strategy.
            // The completion event and the log line fire only after it commits.
            Result<ErasurePipelineOutcome> pipeline = await _unitOfWork.ExecuteInTransactionAsync(
                token =>
                    ExecuteErasurePipelineAsync(
                        new(
                            user,
                            erasureRequest,
                            subjectIdHash,
                            attemptedBy,
                            stopped,
                            journal,
                            sweep
                        ),
                        token
                    ),
                cancellationToken,
                shouldCommit: outcome => outcome.IsSuccess
            );
            if (pipeline.IsFailure)
            {
                return await MarkRequestFailedAsync(
                    erasureRequest.Id,
                    user.Id,
                    subjectIdHash,
                    erasureRequest.BroadcasterId,
                    attemptedBy,
                    requestTypeForAudit: "erasure",
                    pipeline.ErrorMessage ?? "The erasure pipeline failed.",
                    cancellationToken
                );
            }

            ErasurePipelineOutcome outcome = pipeline.Value;
            await _eventBus.PublishAsync(
                new SubjectErasureCompletedEvent
                {
                    BroadcasterId = erasureRequest.BroadcasterId ?? Guid.Empty,
                    ErasureRequestId = erasureRequest.Id,
                    SubjectUserId = user.Id,
                    SubjectIdHash = subjectIdHash,
                    CryptoShredApplied = erasureRequest.CryptoShredApplied,
                    AnonymizationApplied = erasureRequest.AnonymizationApplied,
                    KeysShredded = outcome.KeysShredded,
                    RowsAffected = outcome.Report.RowsAffected,
                    OccurredAt = _timeProvider.GetUtcNow(),
                },
                cancellationToken
            );
            _logger.LogInformation(
                "GDPR erasure {ErasureRequestId} completed for subject hash {SubjectIdHash}: "
                    + "{RowsAffected} rows across {TableCount} tables, {KeysShredded} DEK(s) shredded.",
                erasureRequest.Id,
                subjectIdHash,
                outcome.Report.RowsAffected,
                outcome.Report.TablesAffectedCount,
                outcome.KeysShredded
            );
            return Result.Success(ToDto(erasureRequest));
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "GDPR erasure {ErasureRequestId} failed for subject hash {SubjectIdHash}.",
                erasureRequest.Id,
                subjectIdHash
            );
            return await MarkRequestFailedAsync(
                erasureRequest.Id,
                user.Id,
                subjectIdHash,
                erasureRequest.BroadcasterId,
                attemptedBy,
                requestTypeForAudit: "erasure",
                exception.Message,
                // Also when the caller left: a request that stays on "running" cannot be run again.
                CancellationToken.None
            );
        }
    }

    private async Task<JournalPersonRows> LoadJournalAsync(
        User user,
        string subjectIdHash,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
            _db,
            user,
            cancellationToken
        );
        Result<IReadOnlyList<Guid>> ownKeys = await _subjectKeys.ResolveSubjectKeysAsync(
            user.Id,
            subjectIdHash,
            cancellationToken
        );
        if (ownKeys.IsFailure)
            throw new InvalidOperationException(ownKeys.ErrorMessage);
        return await JournalOfAsync(user, accounts, ownKeys.Value, cancellationToken);
    }

    /// <summary>Outside the transaction, because a rollback cannot bring back what the running bot let go.</summary>
    private async Task<IReadOnlyList<(string Table, int Rows)>> StopLiveWorkAsync(
        Guid personId,
        CancellationToken cancellationToken
    )
    {
        List<(string Table, int Rows)> stopped = [];
        try
        {
            foreach (IPersonLiveWork work in _liveWork)
                stopped.Add((work.Table, await work.StopAsync(personId, cancellationToken)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new InvalidOperationException(LiveWorkFailure, exception);
        }
        return stopped;
    }

    /// <summary>
    /// Schema §5 steps inside the ambient transaction:anonymize → scrub → revoke tokens/auth → withdraw
    /// consent → crypto-shred → audit. Marks the request completed and writes the audit row; the caller owns
    /// commit/rollback.
    /// </summary>
    private async Task<Result<ErasurePipelineOutcome>> ExecuteErasurePipelineAsync(
        ErasureRun erasure,
        CancellationToken cancellationToken
    )
    {
        (
            User user,
            ErasureRequest erasureRequest,
            string subjectIdHash,
            string attemptedBy,
            IReadOnlyList<(string Table, int Rows)> stopped,
            JournalPersonRows journal,
            JournalSweep sweep
        ) = erasure;
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        List<string> tablesAffected = [];
        int rowsAffected = 0;
        foreach ((string table, int rows) in stopped)
            CountStep(tablesAffected, ref rowsAffected, table, rows);

        // 1. Anonymize the profile in place (preserves referential integrity — FKs all point at Users.Id).
        //    Idempotent: an already cleared profile is left as-is and counts zero rows.
        if (HoldsProfile(user))
        {
            string deletedName = ErasedUsernameOf(user);
            user.Username = deletedName;
            user.UsernameNormalized = deletedName; // indexed lookup column — must not leak the original login
            user.DisplayName = PersonTableEraser.ErasedDisplayName;
            user.IsPlatformPrincipal = false;
            user.NickName = null;
            user.ProfileImageUrl = null;
            user.OfflineImageUrl = null;
            user.Description = null;
            user.Color = null;
            user.EmailCipher = null;
            user.PronounId = null; // [PII-S9] special category
            user.AltPronounId = null;
            user.ArrivalIntent = null;
            user.Enabled = false;
            user.IsAnonymized = true;
            tablesAffected.Add("Users");
            rowsAffected += 1;
        }

        IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
            _db,
            user,
            cancellationToken
        );
        PersonTableEraser eraser = EraserFor(user, accounts);

        // 1a. The moderation rows, first: they are matched by the stored names, which step 2 deletes.
        PersonModerationRows moderation = new((DbContext)_db, user.Id, accounts, eraser);
        foreach ((string table, int rows) in await moderation.EraseAsync(cancellationToken))
            CountStep(tablesAffected, ref rowsAffected, table, rows);

        // 1b. The accounts, after the moderation rows: what is still held against the person decides what stays.
        bool keepsIds = await KeptPlatformIds.AreNeededAsync(
            (DbContext)_db,
            user,
            now,
            cancellationToken
        );
        PersonAccountRows accountRows = new(_db, user, accounts, eraser, keepsIds);
        int accountCount = await accountRows.EraseAsync(now, cancellationToken);
        CountStep(tablesAffected, ref rowsAffected, "UserIdentities", accountCount);
        if (accountRows.ClearsTwitchId && !tablesAffected.Contains("Users"))
            CountStep(tablesAffected, ref rowsAffected, "Users", 1);

        // 1c. A waiting pipeline run of the person never wakes up; step 2 empties and counts the row.
        await eraser
            .RowsOf<PipelineRunState>()
            .Where(run => run.Status == "suspended")
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(run => run.Status, "cancelled")
                        .SetProperty(run => run.CompletedAt, new DateTimeOffset(now)),
                cancellationToken
            );

        // 2. Every table whose outcome on the list says enough. It deletes past the soft delete, which would
        //    leave the text in the table.
        foreach ((string table, int rows) in await eraser.EraseAsync(cancellationToken))
            CountStep(tablesAffected, ref rowsAffected, table, rows);

        // 2a. What the person said out loud on the channels they own.
        OwnerSpeechRows speech = new(_db, user.Id);
        foreach ((string table, int rows) in await speech.EraseAsync(cancellationToken))
            CountStep(tablesAffected, ref rowsAffected, table, rows);

        // 2b. Scrub: the channel event log, which the chat history tells as event lines.
        ChannelEventPerson eventPerson = new(user.Id, accounts);
        int eventCount = await eventPerson.EraseAsync(_db, cancellationToken);
        CountStep(tablesAffected, ref rowsAffected, "ChannelEvents", eventCount);

        // 6. Revoke the subject's vaulted OAuth connections — the REAL token store. RevokeConnectionAsync
        //    soft-deletes the IntegrationToken ciphertext and flips the connection to revoked.
        List<Guid> connectionIds = await PersonRows
            .Of(_db.IntegrationConnections, user.Id, accounts)
            .Where(c => c.DeletedAt == null)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        foreach (Guid connectionId in connectionIds)
        {
            Result revoked = await _vault.RevokeConnectionAsync(
                connectionId,
                "gdpr_erasure",
                cancellationToken
            );
            if (revoked.IsFailure)
                return revoked.ToTyped<ErasurePipelineOutcome>();
        }
        // Tracked: the revoke above left the connections in this context, unsaved.
        List<IntegrationConnection> connections = await PersonRows
            .Of(_db.IntegrationConnections, user.Id, accounts)
            .ToListAsync(cancellationToken);
        foreach (IntegrationConnection connection in connections)
        {
            connection.ProviderAccountId = null;
            connection.ProviderAccountName = null;
        }
        CountStep(tablesAffected, ref rowsAffected, "IntegrationConnections", connectionIds.Count);

        // 7. Revoke auth: refresh tokens + sessions by UserId, and scrub the residual sealed IP (§5 step 4).
        List<RefreshToken> refreshTokens = await PersonRows
            .Of(_db.RefreshTokens, user.Id, accounts)
            .Where(t => t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (RefreshToken token in refreshTokens)
        {
            token.RevokedAt = now;
            token.RevokedReason = "gdpr_erasure";
        }
        CountStep(tablesAffected, ref rowsAffected, "RefreshTokens", refreshTokens.Count);

        List<AuthSession> sessions = await PersonRows
            .Of(_db.AuthSessions, user.Id, accounts)
            .ToListAsync(cancellationToken);
        foreach (AuthSession session in sessions)
        {
            session.RevokedAt ??= now;
            session.IpAddressCipher = null;
            session.UserAgent = null;
        }
        CountStep(tablesAffected, ref rowsAffected, "AuthSessions", sessions.Count);

        // 8. Withdraw every active consent (erasure step 5, via the §3.6 ledger so ConsentChanged fires).
        List<ConsentRecord> activeConsents = await ActiveConsentsOf(user, accounts)
            .ToListAsync(cancellationToken);
        foreach (ConsentRecord consent in activeConsents)
        {
            Result withdrawn = await _consents.WithdrawAsync(
                user.Id,
                consent.BroadcasterId,
                consent.ConsentType,
                cancellationToken
            );
            if (withdrawn.IsFailure)
                return withdrawn.ToTyped<ErasurePipelineOutcome>();
        }
        CountStep(tablesAffected, ref rowsAffected, "ConsentRecords", activeConsents.Count);

        // 9. CRYPTO-SHRED (O(1)): destroy every DEK the §3.4 planner resolves for the subject — the FK'd
        //    Users.SubjectKeyId, every subject-scope generation under the hash (rotated predecessors
        //    included), and every DEK mapped via EventSubjectKeys (the subject's slice of multi-subject
        //    journal events). Every ciphertext sealed under them (backups included) becomes permanently
        //    unreadable.
        Result<IReadOnlyList<Guid>> resolvedKeys = await _subjectKeys.ResolveSubjectKeysAsync(
            user.Id,
            subjectIdHash,
            cancellationToken
        );
        if (resolvedKeys.IsFailure)
            return resolvedKeys.ToTyped<ErasurePipelineOutcome>();
        foreach (Guid keyId in resolvedKeys.Value)
        {
            Result destroyed = await _subjectKeys.DestroyKeyAsync(
                keyId,
                erasureRequest.Id,
                cancellationToken
            );
            if (destroyed.IsFailure)
                return destroyed.ToTyped<ErasurePipelineOutcome>();
        }
        int keysShredded = resolvedKeys.Value.Count;
        CountStep(tablesAffected, ref rowsAffected, "CryptoKeys", keysShredded);

        // 9a. The event log again, for what was written since the first sweep. Last, so it sees the most.
        JournalSweep tail = await journal.EraseAsync(sweep.Through, cancellationToken);
        CountStep(tablesAffected, ref rowsAffected, JournalTable, sweep.Rows + tail.Rows);

        // 10. Complete the request + append the audit row — inside the same transaction, so a completed
        //     status can never exist without its audit trail (and vice versa).
        AnonymizationReport report = new(tablesAffected.Count, rowsAffected, tablesAffected);
        erasureRequest.Status = ErasureRequestStatus.Completed;
        erasureRequest.CryptoShredApplied = keysShredded > 0;
        erasureRequest.AnonymizationApplied = true;
        erasureRequest.RowsAffected = rowsAffected;
        erasureRequest.ReportJson = JsonConvert.SerializeObject(report);
        // The end, not the start: a pipeline run that began in between must see that its person was erased.
        erasureRequest.CompletedAt = _timeProvider.GetUtcNow().UtcDateTime;

        _db.ComplianceAuditLogs.Add(
            BuildAuditRow(
                requestType: "erasure",
                erasureRequest.Id,
                subjectIdHash,
                erasureRequest.BroadcasterId,
                attemptedBy,
                tablesAffected,
                rowsAffected,
                keysShredded,
                outcome: "completed",
                now
            )
        );

        await _db.SaveChangesAsync(cancellationToken);

        // Before the commit: when this fails, the erasure fails and can run again. Ended sessions are included,
        // because an access token of an ended session can still be valid.
        foreach (AuthSession session in sessions)
            await _sessionRevocation.RevokeAsync(session.Id, cancellationToken);
        return Result.Success(new ErasurePipelineOutcome(report, keysShredded));
    }

    // ── Export ─────────────────────────────────────────────────────────────────

    /// <summary>The newest chat messages, and the newest spoken phrases, that one export holds.</summary>
    private const int ExportedTextLimit = 10_000;

    public async Task<Result<DataExportDto>> RequestExportAsync(
        RequestExportRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!RequestedByValues.Contains(request.RequestedBy))
            return Result.Failure<DataExportDto>(
                $"Unknown requester kind '{request.RequestedBy}'.",
                "VALIDATION_FAILED"
            );

        User? user = await _db
            .Users.Include(u => u.Pronoun)
            .Include(u => u.AltPronoun)
            .FirstOrDefaultAsync(u => u.Id == request.SubjectUserId, cancellationToken);
        if (user is null)
            return Result.Failure<DataExportDto>("The subject was not found.", "NOT_FOUND");

        string subjectIdHash = ConsentService.ComputeSubjectIdHash(user.Id);
        ErasureRequest erasureRequest = await CreateRequestRowAsync(
            user,
            subjectIdHash,
            request.BroadcasterId,
            requestType: "export",
            request.RequestedBy,
            scope: "deployment",
            cancellationToken
        );

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;

        // Past the channel filter, like the preview: the person asks for every channel, not the selected one.
        IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
            _db,
            user,
            cancellationToken
        );
        IQueryable<ChatMessage> ownMessages = PersonRows.Of(_db.ChatMessages, user.Id, accounts);
        int chatMessagesTotal = await ownMessages.CountAsync(cancellationToken);
        var chatMessages = await ownMessages
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new
            {
                m.Id,
                m.BroadcasterId,
                m.Message,
                m.MessageType,
                m.CreatedAt,
            })
            .Take(ExportedTextLimit)
            .ToListAsync(cancellationToken);

        OwnerSpeechRows speech = new(_db, user.Id);
        int spokenPhrasesTotal = await speech.CountPhrasesAsync(cancellationToken);
        IReadOnlyList<SpokenPhrase> spokenPhrases = await speech.ReadAsync(
            ExportedTextLimit,
            cancellationToken
        );

        ChannelEventPerson eventPerson = new(user.Id, accounts);
        List<ChannelEvent> eventRows = await eventPerson.FindRowsAsync(_db, cancellationToken);
        var channelEvents = eventRows
            .OrderByDescending(row => row.CreatedAt)
            .Select(row => new
            {
                row.Id,
                row.ChannelId,
                row.Type,
                row.CreatedAt,
                Data = eventPerson.OwnFacts(row),
            })
            .ToList();

        var records = await PersonRows
            .Of(_db.Records, user.Id, accounts)
            .Select(r => new
            {
                r.BroadcasterId,
                r.RecordType,
                r.Data,
                r.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        // Service.UserId stores the external Twitch user id (not the internal key).
        var services = await PersonRows
            .Of(_db.Services, user.Id, accounts)
            .Select(s => new
            {
                s.Name,
                s.UserName,
                s.BroadcasterId,
                s.Scopes,
                s.TokenExpiry,
            })
            .ToListAsync(cancellationToken);

        // The vaulted OAuth connections the subject established, disconnected ones too: they keep the account
        // name. Never ciphertext.
        var connections = await PersonRows
            .Of(_db.IntegrationConnections, user.Id, accounts)
            .Select(c => new
            {
                c.Provider,
                c.ProviderAccountName,
                c.Status,
                c.Scopes,
                c.ConnectedAt,
            })
            .ToListAsync(cancellationToken);

        var consents = await PersonRows
            .Of(_db.ConsentRecords, user.Id, accounts)
            .AsNoTracking()
            .Select(r => new
            {
                r.BroadcasterId,
                r.ConsentType,
                r.Status,
                r.LawfulBasis,
                r.GrantedAt,
                r.WithdrawnAt,
            })
            .ToListAsync(cancellationToken);

        PersonDataSections sections = await LoadPersonDataSectionsAsync(
            user.Id,
            accounts,
            cancellationToken
        );
        IReadOnlyList<ExportedTable> modelTables = await ExportModelTablesAsync(
            user,
            accounts,
            cancellationToken
        );

        var export = new
        {
            ExportedAt = now,
            ExportedForUserId = user.Id,
            Profile = new
            {
                user.Id,
                user.TwitchUserId,
                user.Username,
                user.DisplayName,
                user.NickName,
                user.Description,
                user.Color,
                user.ProfileImageUrl,
                user.OfflineImageUrl,
                user.BroadcasterType,
                user.ArrivalIntent,
                Pronoun = user.Pronoun?.Name,
                AltPronoun = user.AltPronoun?.Name,
                user.CreatedAt,
                user.UpdatedAt,
            },
            ChatMessages = chatMessages,
            SpokenPhrases = spokenPhrases,
            ChannelEvents = channelEvents,
            Records = records,
            ConnectedServices = services,
            Connections = connections,
            Consents = consents,
            sections.ViewerData,
            sections.CurrencyAccounts,
            sections.CurrencyLedgerEntries,
            sections.LeaderboardOptOuts,
            sections.ViewerAgeConsents,
            sections.LeaderboardSnapshots,
            sections.ViewerProfiles,
            sections.AuthSessions,
        };

        // Newtonsoft is the app JSON convention (gdpr-crypto.md §8) — the export document included.
        JObject exportDocument = JObject.FromObject(export);
        AddCutNote(
            exportDocument,
            nameof(export.ChatMessages),
            "chat messages",
            chatMessages.Count,
            chatMessagesTotal
        );
        AddCutNote(
            exportDocument,
            nameof(export.SpokenPhrases),
            "spoken phrases",
            spokenPhrases.Count,
            spokenPhrasesTotal
        );
        foreach (ExportedTable table in modelTables)
            exportDocument[table.Section] = JArray.FromObject(table.Rows);
        string document = exportDocument.ToString(Formatting.Indented);
        int rowsAffected =
            1
            + chatMessages.Count
            + spokenPhrases.Count
            + channelEvents.Count
            + records.Count
            + services.Count
            + connections.Count
            + consents.Count
            + sections.RowCount
            + modelTables.Sum(table => table.Rows.Count);
        string exportLocation = $"gdpr/requests/{erasureRequest.Id}/export";

        erasureRequest.Status = ErasureRequestStatus.Completed;
        erasureRequest.RowsAffected = rowsAffected;
        erasureRequest.ExportLocation = exportLocation;
        erasureRequest.ExportFormat = "json";
        erasureRequest.CompletedAt = now;
        _db.ComplianceAuditLogs.Add(
            BuildAuditRow(
                requestType: "export",
                erasureRequest.Id,
                subjectIdHash,
                request.BroadcasterId,
                request.RequestedBy,
                tablesAffected:
                [
                    .. PersonDataTables
                        .All.Where(entry => entry.Section is not null)
                        .Select(entry => entry.Table),
                    .. modelTables.Select(table => table.Section),
                ],
                rowsAffected,
                keysShredded: 0,
                outcome: "completed",
                now
            )
        );
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new SubjectDataExportedEvent
            {
                BroadcasterId = request.BroadcasterId ?? Guid.Empty,
                ErasureRequestId = erasureRequest.Id,
                SubjectUserId = user.Id,
                SubjectIdHash = subjectIdHash,
                ExportFormat = "json",
                ExportLocation = exportLocation,
                RowsAffected = rowsAffected,
                OccurredAt = _timeProvider.GetUtcNow(),
            },
            cancellationToken
        );
        _logger.LogInformation(
            "GDPR export {ErasureRequestId} produced for subject hash {SubjectIdHash} ({RowsAffected} rows).",
            erasureRequest.Id,
            subjectIdHash,
            rowsAffected
        );

        return Result.Success(
            new DataExportDto(
                ErasureRequestId: erasureRequest.Id,
                ExportFormat: "json",
                ExportLocation: exportLocation,
                SizeBytes: System.Text.Encoding.UTF8.GetByteCount(document),
                RowsAffected: rowsAffected,
                GeneratedAt: now,
                Document: document,
                ChatMessagesIncluded: chatMessages.Count,
                ChatMessagesTotal: chatMessagesTotal,
                SpokenPhrasesIncluded: spokenPhrases.Count,
                SpokenPhrasesTotal: spokenPhrasesTotal
            )
        );
    }

    /// <summary>Says in the document that a section holds only the newest rows, when it leaves some out.</summary>
    private static void AddCutNote(
        JObject document,
        string section,
        string rowsInWords,
        int included,
        int total
    )
    {
        if (total > included)
            document[$"{section}Note"] =
                $"This file holds the newest {included} of your {total} {rowsInWords}.";
    }

    // The model is only reachable on a real DbContext; the interface exposes sets, not the model.
    private async Task<IReadOnlyList<ExportedTable>> ExportModelTablesAsync(
        User user,
        IReadOnlyList<PersonAccount> accounts,
        CancellationToken cancellationToken
    ) =>
        _db switch
        {
            DbContext context => await ModelPersonDataExporter.ExportAsync(
                context,
                user.Id,
                accounts,
                cancellationToken
            ),
            _ => [],
        };

    /// <summary>
    /// The viewer-keyed sections of the export, read across every channel (soft-deleted rows included, as
    /// erasure does). Ciphertext and token columns are left out.
    /// </summary>
    private async Task<PersonDataSections> LoadPersonDataSectionsAsync(
        Guid userId,
        IReadOnlyList<PersonAccount> accounts,
        CancellationToken cancellationToken
    )
    {
        var viewerData = await PersonRows
            .Of(_db.ViewerData, userId, accounts)
            .AsNoTracking()
            .Select(d => new
            {
                d.BroadcasterId,
                d.Key,
                d.Value,
            })
            .ToListAsync(cancellationToken);

        var currencyAccounts = await PersonRows
            .Of(_db.CurrencyAccounts, userId, accounts)
            .AsNoTracking()
            .Select(a => new
            {
                a.BroadcasterId,
                a.Balance,
                a.LifetimeEarned,
                a.LifetimeSpent,
                a.IsFrozen,
                a.LastActivityAt,
            })
            .ToListAsync(cancellationToken);

        var ledgerEntries = await PersonRows
            .Of(_db.CurrencyLedgerEntries, userId, accounts)
            .AsNoTracking()
            .OrderBy(e => e.CreatedAt)
            .Select(e => new
            {
                e.BroadcasterId,
                e.Amount,
                e.BalanceAfter,
                e.EntryType,
                e.Reason,
                e.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var optOuts = await PersonRows
            .Of(_db.LeaderboardOptOuts, userId, accounts)
            .AsNoTracking()
            .Select(o => new { o.BroadcasterId, o.OptedOutAt })
            .ToListAsync(cancellationToken);

        var ageConsents = await PersonRows
            .Of(_db.ViewerAgeConsents, userId, accounts)
            .AsNoTracking()
            .Select(c => new
            {
                c.BroadcasterId,
                c.Granted,
                c.ConfirmedAt,
                c.RevokedAt,
                c.ConfirmationMethod,
            })
            .ToListAsync(cancellationToken);

        var snapshots = await PersonRows
            .Of(_db.LeaderboardSnapshots, userId, accounts)
            .AsNoTracking()
            .Select(s => new
            {
                s.BroadcasterId,
                s.PeriodKey,
                s.Rank,
                s.DisplayNameSnapshot,
                s.Value,
                s.CapturedAt,
            })
            .ToListAsync(cancellationToken);

        var profiles = await PersonRows
            .Of(_db.ViewerProfiles, userId, accounts)
            .AsNoTracking()
            .Select(p => new
            {
                p.BroadcasterId,
                p.UsernameSnapshot,
                p.DisplayNameSnapshot,
                p.FirstSeenAt,
                p.LastSeenAt,
                p.TotalWatchSeconds,
                p.TotalMessages,
                p.TotalCommandsUsed,
                p.TotalRedemptions,
                p.TotalSongRequests,
                p.IsFollower,
                p.IsSubscriber,
                p.SubTier,
                p.IsAnalyticsOptedOut,
                p.IsLurking,
            })
            .ToListAsync(cancellationToken);

        var sessions = await PersonRows
            .Of(_db.AuthSessions, userId, accounts)
            .AsNoTracking()
            .Select(s => new
            {
                s.BroadcasterId,
                s.ClientType,
                s.UserAgent,
                s.LastSeenAt,
                s.ExpiresAt,
                s.RevokedAt,
            })
            .ToListAsync(cancellationToken);

        return new PersonDataSections(
            viewerData,
            currencyAccounts,
            ledgerEntries,
            optOuts,
            ageConsents,
            snapshots,
            profiles,
            sessions
        );
    }

    private sealed record PersonDataSections(
        IReadOnlyCollection<object> ViewerData,
        IReadOnlyCollection<object> CurrencyAccounts,
        IReadOnlyCollection<object> CurrencyLedgerEntries,
        IReadOnlyCollection<object> LeaderboardOptOuts,
        IReadOnlyCollection<object> ViewerAgeConsents,
        IReadOnlyCollection<object> LeaderboardSnapshots,
        IReadOnlyCollection<object> ViewerProfiles,
        IReadOnlyCollection<object> AuthSessions
    )
    {
        public int RowCount =>
            ViewerData.Count
            + CurrencyAccounts.Count
            + CurrencyLedgerEntries.Count
            + LeaderboardOptOuts.Count
            + ViewerAgeConsents.Count
            + LeaderboardSnapshots.Count
            + ViewerProfiles.Count
            + AuthSessions.Count;
    }

    // ── Opt-out ────────────────────────────────────────────────────────────────

    public async Task<Result<ErasureRequestDto>> RequestOptOutAsync(
        RequestOptOutRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!RequestedByValues.Contains(request.RequestedBy))
            return Result.Failure<ErasureRequestDto>(
                $"Unknown requester kind '{request.RequestedBy}'.",
                "VALIDATION_FAILED"
            );

        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == request.SubjectUserId,
            cancellationToken
        );
        if (user is null)
            return Result.Failure<ErasureRequestDto>("The subject was not found.", "NOT_FOUND");

        string subjectIdHash = ConsentService.ComputeSubjectIdHash(user.Id);
        ErasureRequest erasureRequest = await CreateRequestRowAsync(
            user,
            subjectIdHash,
            request.BroadcasterId,
            requestType: "opt_out",
            request.RequestedBy,
            scope: request.BroadcasterId is null ? "deployment" : "channel",
            cancellationToken
        );

        try
        {
            // Retriable unit — Npgsql's retrying strategy rejects a bare Begin/Commit. A consent
            // withdrawal that fails inside aborts the whole opt-out; the request is marked failed
            // AFTER the rollback, outside the transaction, so that audit row survives.
            Result<int> applied = await _unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
                    List<string> tablesAffected = [];
                    int rowsAffected = 0;

                    // Withdraw the legitimate-interest consents (marketing + leaderboard) via the §3.6 ledger.
                    List<ConsentRecord> activeConsents = await _db
                        .ConsentRecords.Where(r =>
                            r.SubjectUserId == user.Id
                            && r.Status == "granted"
                            && r.WithdrawnAt == null
                            && OptOutConsentTypes.Contains(r.ConsentType)
                            && (
                                request.BroadcasterId == null
                                || r.BroadcasterId == request.BroadcasterId
                            )
                        )
                        .ToListAsync(token);
                    foreach (ConsentRecord consent in activeConsents)
                    {
                        Result withdrawn = await _consents.WithdrawAsync(
                            user.Id,
                            consent.BroadcasterId,
                            consent.ConsentType,
                            token
                        );
                        if (withdrawn.IsFailure)
                            return Result.Failure<int>(
                                withdrawn.ErrorMessage ?? "Consent withdrawal failed.",
                                withdrawn.ErrorCode
                            );
                    }
                    CountStep(
                        tablesAffected,
                        ref rowsAffected,
                        "ConsentRecords",
                        activeConsents.Count
                    );

                    // Flag analytics processing opt-out on the subject's viewer profiles — a
                    // cross-tenant write, so the tenant filter is bypassed and the soft-delete
                    // predicate re-applied by hand.
                    List<Domain.Analytics.Entities.ViewerProfile> profiles = await _db
                        .ViewerProfiles.IgnoreQueryFilters()
                        .Where(p =>
                            p.ViewerUserId == user.Id
                            && p.DeletedAt == null
                            && (
                                request.BroadcasterId == null
                                || p.BroadcasterId == request.BroadcasterId
                            )
                            && !p.IsAnalyticsOptedOut
                        )
                        .ToListAsync(token);
                    foreach (Domain.Analytics.Entities.ViewerProfile profile in profiles)
                    {
                        profile.IsAnalyticsOptedOut = true;
                        profile.AnalyticsOptOutFromPrivacy = true;
                    }
                    CountStep(tablesAffected, ref rowsAffected, "ViewerProfiles", profiles.Count);

                    // Leaderboards and later profiles read this, not the flags above.
                    await _db.MarkAsync(user, request.BroadcasterId, now, token);

                    erasureRequest.Status = ErasureRequestStatus.Completed;
                    erasureRequest.RowsAffected = rowsAffected;
                    erasureRequest.CompletedAt = now;
                    _db.ComplianceAuditLogs.Add(
                        BuildAuditRow(
                            requestType: "consent_change",
                            erasureRequest.Id,
                            subjectIdHash,
                            request.BroadcasterId,
                            request.RequestedBy,
                            tablesAffected,
                            rowsAffected,
                            keysShredded: 0,
                            outcome: "completed",
                            now
                        )
                    );
                    await _db.SaveChangesAsync(token);
                    return Result.Success(rowsAffected);
                },
                cancellationToken,
                shouldCommit: applied => applied.IsSuccess
            );

            if (applied.IsFailure)
                return await MarkRequestFailedAsync(
                    erasureRequest.Id,
                    user.Id,
                    subjectIdHash,
                    request.BroadcasterId,
                    request.RequestedBy,
                    requestTypeForAudit: "consent_change",
                    applied.ErrorMessage ?? "Consent withdrawal failed.",
                    cancellationToken
                );

            _logger.LogInformation(
                "GDPR opt-out {ErasureRequestId} completed for subject hash {SubjectIdHash} ({RowsAffected} rows).",
                erasureRequest.Id,
                subjectIdHash,
                applied.Value
            );
            return Result.Success(ToDto(erasureRequest));
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "GDPR opt-out {ErasureRequestId} failed for subject hash {SubjectIdHash}.",
                erasureRequest.Id,
                subjectIdHash
            );
            return await MarkRequestFailedAsync(
                erasureRequest.Id,
                user.Id,
                subjectIdHash,
                request.BroadcasterId,
                request.RequestedBy,
                requestTypeForAudit: "consent_change",
                exception.Message,
                cancellationToken
            );
        }
    }

    public async Task<Result<PrivacyOptOutStateDto>> GetOptOutStateAsync(
        Guid subjectUserId,
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        bool everyChannel = await _db.Users.AnyAsync(
            user => user.Id == subjectUserId && user.PrivacyOptOutEverywhere,
            cancellationToken
        );
        bool thisChannel =
            broadcasterId is Guid channel
            && await _db.HeldInChannelAsync(channel, subjectUserId, cancellationToken);
        return Result.Success(new PrivacyOptOutStateDto(thisChannel, everyChannel));
    }

    public async Task<Result> RequestOptBackInAsync(
        RequestOptOutRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!RequestedByValues.Contains(request.RequestedBy))
            return Result.Failure(
                $"Unknown requester kind '{request.RequestedBy}'.",
                "VALIDATION_FAILED"
            );

        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.Id == request.SubjectUserId,
            cancellationToken
        );
        if (user is null)
            return Result.Failure("The subject was not found.", "NOT_FOUND");

        await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
                int profiles = await _db.LiftAsync(user, request.BroadcasterId, now, token);
                _db.ComplianceAuditLogs.Add(
                    BuildAuditRow(
                        requestType: "consent_change",
                        erasureRequestId: null,
                        ConsentService.ComputeSubjectIdHash(user.Id),
                        request.BroadcasterId,
                        request.RequestedBy,
                        ["ViewerProfiles"],
                        profiles,
                        keysShredded: 0,
                        outcome: "completed",
                        now
                    )
                );
                await _db.SaveChangesAsync(token);
                return Result.Success(profiles);
            },
            cancellationToken,
            shouldCommit: applied => applied.IsSuccess
        );
        return Result.Success();
    }

    // ── Reads ──────────────────────────────────────────────────────────────────

    public async Task<Result<ErasureRequestDto>> GetRequestAsync(
        Guid erasureRequestId,
        CancellationToken cancellationToken = default
    )
    {
        ErasureRequest? request = await _db
            .ErasureRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == erasureRequestId, cancellationToken);
        return (request is null) switch
        {
            true => Result.Failure<ErasureRequestDto>("The request was not found.", "NOT_FOUND"),
            false => Result.Success(ToDto(request)),
        };
    }

    public async Task<Result<PagedList<ErasureRequestDto>>> ListRequestsAsync(
        PaginationParams pagination,
        ErasureRequestQuery query,
        CancellationToken cancellationToken = default
    )
    {
        if (query.Status is { } status && !StatusValues.Contains(status))
            return Result.Failure<PagedList<ErasureRequestDto>>(
                $"Unknown request status '{status}'.",
                "VALIDATION_FAILED"
            );
        if (query.RequestType is { } requestType && !RequestTypeValues.Contains(requestType))
            return Result.Failure<PagedList<ErasureRequestDto>>(
                $"Unknown request type '{requestType}'.",
                "VALIDATION_FAILED"
            );

        IQueryable<ErasureRequest> rows = _db.ErasureRequests.AsNoTracking();
        if (query.SubjectUserId is not null)
            rows = rows.Where(r => r.SubjectUserId == query.SubjectUserId);
        if (query.BroadcasterId is not null)
            rows = rows.Where(r => r.BroadcasterId == query.BroadcasterId);
        if (query.Status is not null)
            rows = rows.Where(r => r.Status == query.Status);
        if (query.RequestType is not null)
            rows = rows.Where(r => r.RequestType == query.RequestType);

        int total = await rows.CountAsync(cancellationToken);
        List<ErasureRequest> page = await rows.OrderByDescending(r => r.RequestedAt)
            .ThenByDescending(r => r.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        return Result.Success(
            new PagedList<ErasureRequestDto>(
                [.. page.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<ErasureRequestSummaryDto>> GetRequestSummaryAsync(
        CancellationToken cancellationToken = default
    )
    {
        Dictionary<string, int> byStatus = await _db
            .ErasureRequests.AsNoTracking()
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);

        int Count(string status) => byStatus.GetValueOrDefault(status);
        return Result.Success(
            new ErasureRequestSummaryDto(
                Total: byStatus.Values.Sum(),
                Pending: Count("pending"),
                Running: Count(ErasureRequestStatus.Running),
                Completed: Count(ErasureRequestStatus.Completed),
                Failed: Count(ErasureRequestStatus.Failed),
                Cancelled: Count("cancelled")
            )
        );
    }

    // ── Shared plumbing ────────────────────────────────────────────────────────

    /// <summary>
    /// Phase 1: persists the request row in its own save (before any transaction) and emits
    /// <see cref="SubjectErasureRequestedEvent"/> — the record that survives a pipeline rollback.
    /// </summary>
    private async Task<ErasureRequest> CreateRequestRowAsync(
        User user,
        string subjectIdHash,
        Guid? broadcasterId,
        string requestType,
        string requestedBy,
        string scope,
        CancellationToken cancellationToken
    )
    {
        ErasureRequest request = new()
        {
            SubjectUserId = user.Id,
            SubjectKeyId = user.SubjectKeyId,
            SubjectIdHash = subjectIdHash,
            BroadcasterId = broadcasterId,
            RequestType = requestType,
            RequestedBy = requestedBy,
            Status = ErasureRequestStatus.Running,
            Scope = scope,
            RequestedAt = _timeProvider.GetUtcNow().UtcDateTime,
        };
        _db.ErasureRequests.Add(request);
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new SubjectErasureRequestedEvent
            {
                BroadcasterId = broadcasterId ?? Guid.Empty,
                ErasureRequestId = request.Id,
                SubjectUserId = user.Id,
                SubjectIdHash = subjectIdHash,
                RequestType = requestType,
                RequestedBy = requestedBy,
                Scope = scope,
                OccurredAt = _timeProvider.GetUtcNow(),
            },
            cancellationToken
        );
        return request;
    }

    /// <summary>
    /// Phase 3 (failure path): after the rollback, drops the rolled-back mutations from the change tracker
    /// (every <see cref="IApplicationDbContext"/> in this app IS a DbContext), re-reads the surviving request
    /// row, and stamps <c>failed</c> + the <c>Outcome=failed</c> audit row in a separate save.
    /// </summary>
    private async Task<Result<ErasureRequestDto>> MarkRequestFailedAsync(
        Guid erasureRequestId,
        Guid subjectUserId,
        string subjectIdHash,
        Guid? broadcasterId,
        string requestedBy,
        string requestTypeForAudit,
        string failureReason,
        CancellationToken cancellationToken
    )
    {
        if (_db is DbContext context)
            context.ChangeTracker.Clear();

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        ErasureRequest? request = await _db.ErasureRequests.FirstOrDefaultAsync(
            r => r.Id == erasureRequestId,
            cancellationToken
        );
        if (request is not null)
        {
            request.Status = ErasureRequestStatus.Failed;
            request.FailureReason = failureReason;
            request.CompletedAt = now;
        }
        _db.ComplianceAuditLogs.Add(
            BuildAuditRow(
                requestTypeForAudit,
                erasureRequestId,
                subjectIdHash,
                broadcasterId,
                requestedBy,
                tablesAffected: [],
                rowsAffected: 0,
                keysShredded: 0,
                outcome: "failed",
                now
            )
        );
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new SubjectErasureFailedEvent
            {
                BroadcasterId = broadcasterId ?? Guid.Empty,
                ErasureRequestId = erasureRequestId,
                SubjectUserId = subjectUserId,
                SubjectIdHash = subjectIdHash,
                FailureReason = failureReason,
                OccurredAt = _timeProvider.GetUtcNow(),
            },
            cancellationToken
        );
        return Result.Failure<ErasureRequestDto>(failureReason, "ERASURE_FAILED");
    }

    private ComplianceAuditLog BuildAuditRow(
        string requestType,
        Guid? erasureRequestId,
        string subjectIdHash,
        Guid? broadcasterId,
        string requestedBy,
        List<string> tablesAffected,
        int rowsAffected,
        int keysShredded,
        string outcome,
        DateTime now
    ) =>
        new()
        {
            RequestType = requestType,
            ErasureRequestId = erasureRequestId,
            SubjectIdHash = subjectIdHash,
            BroadcasterId = broadcasterId,
            RequestedBy = requestedBy,
            TablesAffected = tablesAffected,
            RowsAffected = rowsAffected,
            KeysShredded = keysShredded,
            Outcome = outcome,
            CompletedAt = now,
            CreatedAt = now,
        };

    private static void CountStep(
        List<string> tablesAffected,
        ref int rowsAffected,
        string table,
        int count
    )
    {
        if (count <= 0)
            return;
        // Two steps can clean the same table: the spoken phrases and the rest of the event log.
        if (!tablesAffected.Contains(table))
            tablesAffected.Add(table);
        rowsAffected += count;
    }

    private static ErasureRequestDto ToDto(ErasureRequest r) =>
        new(
            r.Id,
            r.SubjectUserId,
            r.SubjectIdHash,
            r.BroadcasterId,
            r.RequestType,
            r.RequestedBy,
            r.Status,
            r.Scope,
            r.CryptoShredApplied,
            r.AnonymizationApplied,
            r.RowsAffected,
            r.ExportLocation,
            r.ExportFormat,
            r.FailureReason,
            r.RequestedAt,
            r.CompletedAt
        );

    private sealed record ErasurePipelineOutcome(AnonymizationReport Report, int KeysShredded);

    /// <summary>What one attempt carries into its pipeline transaction.</summary>
    private sealed record ErasureRun(
        User User,
        ErasureRequest Request,
        string SubjectIdHash,
        string AttemptedBy,
        IReadOnlyList<(string Table, int Rows)> Stopped,
        JournalPersonRows Journal,
        JournalSweep Sweep
    );
}
