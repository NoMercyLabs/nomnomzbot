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

using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Models.Crypto;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Tests.Gdpr;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the §3.7 erasure pipeline end to end on a real relational store: the subject's vaulted OAuth
/// tokens are actually cleared (ported from the retired <c>GdprServiceTests</c>: revocation targets the
/// RIGHT subject and leaves another user's connection intact), viewer data is scrubbed cross-channel
/// including soft-deleted rows, the subject DEK is crypto-shredded (CryptoKey flips to destroyed with its
/// wrapped material nulled), consent is withdrawn, and the ErasureRequest + ComplianceAuditLog ledger
/// records it all — while a mid-pipeline failure rolls the whole thing back yet leaves a surviving
/// <c>failed</c> request row and a <c>failed</c> audit row (the two-phase semantics).
/// </summary>
public sealed class ErasureServiceTests
{
    private static readonly Guid SubjectUser = Guid.Parse("0192a000-0000-7000-8000-00000000a001");
    private static readonly Guid OtherUser = Guid.Parse("0192a000-0000-7000-8000-00000000a002");
    private static readonly Guid SubjectChannel = Guid.Parse(
        "0192a000-0000-7000-8000-00000000c001"
    );
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000c002");

    /// <summary>ChatMessage.UserId and Record.UserId hold the platform (Twitch) id, never Users.Id.</summary>
    private static string PlatformIdOf(Guid userId) =>
        userId == SubjectUser ? "tw-subject" : "tw-other";

    private sealed record Harness(
        ErasureService Sut,
        IntegrationTokenVault Vault,
        ISubjectKeyService SubjectKeys,
        GdprTestDbContext Db,
        RecordingEventBus Bus,
        GdprSqliteDatabase Database,
        SessionRevocationService SessionRevocation
    );

    /// <summary>The same deterministic subject hash the services compute — verified independently here.</summary>
    private static string HashOf(Guid userId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString())));

    /// <summary>
    /// The erasure pipeline anonymises the user's profile and revokes their auth BEFORE it reaches the
    /// vault, all inside one transaction, and reports a vault refusal as a failed Result rather than an
    /// exception. Without the commit guard that attempt would COMMIT: the subject's name and email would
    /// stay scrubbed while their OAuth tokens survived untouched — an erasure that reports failure but
    /// has already half-happened, and a compliance record that says it did not.
    /// </summary>
    [Fact]
    public async Task RequestErasureAsync_when_the_vault_refuses_leaves_the_subject_untouched()
    {
        Harness h = Build(decorateVault: inner => new RefusingRevokeVault(inner));
        await SeedUsersAsync(h.Db);
        await StoreConnectionAsync(h.Vault, SubjectChannel, SubjectUser, "subject-access-token");

        Result<ErasureRequestDto> refused = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        refused.IsFailure.Should().BeTrue("the vault refused, so the erasure could not complete");

        await using GdprTestDbContext reader = h.Database.NewContext();
        User subject = await reader
            .Users.IgnoreQueryFilters()
            .SingleAsync(u => u.Id == SubjectUser);
        // Assert the DISTINCTION, not a count: the identifying fields must be exactly as seeded, and the
        // anonymisation flag must not be set — a half-applied erasure ticks IsAnonymized while leaving
        // the tokens live, which is the state a committed failed attempt produces.
        subject.IsAnonymized.Should().BeFalse("no part of a failed erasure may stick");
        subject.Username.Should().Be("subject");
        subject.DisplayName.Should().Be("Subject");
    }

    /// <summary>The real vault for everything except revocation, which it refuses — the failure the
    /// pipeline reports as a Result AFTER it has already written the anonymised profile. Clearing
    /// <see cref="Refusing"/> lets a later attempt (a re-run) reach the real vault.</summary>
    private sealed class RefusingRevokeVault(IIntegrationTokenVault inner) : IIntegrationTokenVault
    {
        public bool Refusing { get; set; } = true;

        public Task<Result<IntegrationConnectionDto>> UpsertConnectionAsync(
            UpsertConnectionDto request,
            CancellationToken cancellationToken = default
        ) => inner.UpsertConnectionAsync(request, cancellationToken);

        public Task<Result> StoreTokensAsync(
            Guid connectionId,
            StoreTokensDto tokens,
            IReadOnlyList<string>? grantedScopes = null,
            CancellationToken cancellationToken = default
        ) => inner.StoreTokensAsync(connectionId, tokens, grantedScopes, cancellationToken);

        public Task<Result<DecryptedTokenDto>> GetAccessTokenAsync(
            Guid connectionId,
            CancellationToken cancellationToken = default
        ) => inner.GetAccessTokenAsync(connectionId, cancellationToken);

        public Task<Result<DecryptedTokenDto>> GetRefreshTokenAsync(
            Guid connectionId,
            CancellationToken cancellationToken = default
        ) => inner.GetRefreshTokenAsync(connectionId, cancellationToken);

        public Task<Result> MarkRefreshFailureAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => inner.MarkRefreshFailureAsync(connectionId, error, cancellationToken);

        public Task<Result> MarkRefreshRefusedAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => inner.MarkRefreshRefusedAsync(connectionId, error, cancellationToken);

        public Task<Result> MarkTransientRefreshFailureAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => inner.MarkTransientRefreshFailureAsync(connectionId, error, cancellationToken);

        public Task<Result> RevokeConnectionAsync(
            Guid connectionId,
            string reason,
            CancellationToken cancellationToken = default
        ) =>
            Refusing switch
            {
                true => Task.FromResult(
                    Result.Failure("The vault is unavailable.", "VAULT_UNAVAILABLE")
                ),
                false => inner.RevokeConnectionAsync(connectionId, reason, cancellationToken),
            };

        public Task<Result<IReadOnlyList<IntegrationConnectionDto>>> ListConnectionsAsync(
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => inner.ListConnectionsAsync(broadcasterId, cancellationToken);
    }

    /// <summary>
    /// The opt-out withdraws each consent in turn, and every withdrawal FLUSHES inside the shared
    /// transaction. When a later one fails the whole opt-out is refused — so the earlier withdrawal must
    /// roll back with it. Without the commit guard the failed attempt commits: the subject is left half
    /// opted-out (marketing withdrawn, leaderboard still granted) while the audit trail records a failure,
    /// which is precisely the state a GDPR record must never be in. Asserts WHICH consent survived, not
    /// how many rows exist — a count check passes on either arrangement.
    /// </summary>
    [Fact]
    public async Task RequestOptOutAsync_when_a_later_withdrawal_fails_restores_every_consent()
    {
        Harness h = Build(decorateConsents: inner => new RefusingWithdrawalConsents(
            inner,
            refuseType: "leaderboard_opt_in"
        ));
        await SeedUsersAsync(h.Db);
        string subjectHash = HashOf(SubjectUser);
        h.Db.ConsentRecords.AddRange(
            new ConsentRecord
            {
                BroadcasterId = SubjectChannel,
                SubjectUserId = SubjectUser,
                SubjectIdHash = subjectHash,
                ConsentType = "marketing",
                Status = "granted",
                LawfulBasis = "consent",
                GrantedAt = DateTime.UtcNow,
            },
            new ConsentRecord
            {
                BroadcasterId = SubjectChannel,
                SubjectUserId = SubjectUser,
                SubjectIdHash = subjectHash,
                ConsentType = "leaderboard_opt_in",
                Status = "granted",
                LawfulBasis = "consent",
                GrantedAt = DateTime.UtcNow,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> refused = await h.Sut.RequestOptOutAsync(
            new(SubjectUser, null, "self_service")
        );

        refused.IsFailure.Should().BeTrue("one withdrawal failed, so the opt-out did not complete");

        await using GdprTestDbContext reader = h.Database.NewContext();
        List<ConsentRecord> consents = await reader
            .ConsentRecords.AsNoTracking()
            .Where(r => r.SubjectUserId == SubjectUser)
            .OrderBy(r => r.ConsentType)
            .ToListAsync();
        consents
            .Select(r => (r.ConsentType, r.Status))
            .Should()
            .Equal(("leaderboard_opt_in", "granted"), ("marketing", "granted"));
    }

    /// <summary>The real consent service except for one consent type, whose withdrawal it refuses —
    /// a mid-loop failure AFTER an earlier withdrawal has already been flushed.</summary>
    private sealed class RefusingWithdrawalConsents(IConsentService inner, string refuseType)
        : IConsentService
    {
        public Task<Result<ConsentRecordDto>> GrantAsync(
            GrantConsentRequest request,
            CancellationToken cancellationToken = default
        ) => inner.GrantAsync(request, cancellationToken);

        public Task<Result> WithdrawAsync(
            Guid subjectUserId,
            Guid? broadcasterId,
            string consentType,
            CancellationToken cancellationToken = default
        ) =>
            (consentType == refuseType) switch
            {
                true => Task.FromResult(
                    Result.Failure("The consent ledger is unavailable.", "CONSENT_UNAVAILABLE")
                ),
                false => inner.WithdrawAsync(
                    subjectUserId,
                    broadcasterId,
                    consentType,
                    cancellationToken
                ),
            };

        public Task<Result<bool>> HasActiveConsentAsync(
            Guid subjectUserId,
            Guid? broadcasterId,
            string consentType,
            CancellationToken cancellationToken = default
        ) =>
            inner.HasActiveConsentAsync(
                subjectUserId,
                broadcasterId,
                consentType,
                cancellationToken
            );

        public Task<Result<IReadOnlyList<ConsentRecordDto>>> ListForSubjectAsync(
            Guid subjectUserId,
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => inner.ListForSubjectAsync(subjectUserId, broadcasterId, cancellationToken);
    }

    private static Harness Build(
        ISubjectKeyService? subjectKeysOverride = null,
        Func<IIntegrationTokenVault, IIntegrationTokenVault>? decorateVault = null,
        Func<IConsentService, IConsentService>? decorateConsents = null
    )
    {
        GdprSqliteDatabase database = GdprSqliteDatabase.Open();
        GdprTestDbContext db = database.NewContext();
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            db,
            out ISubjectKeyService realKeys
        );
        RecordingEventBus bus = new();
        IntegrationTokenVault vault = new(
            db,
            protector,
            realKeys,
            new NoopScopeGrantService(),
            bus,
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );
        ISubjectKeyService subjectKeys = subjectKeysOverride ?? realKeys;
        ConsentService consents = new(
            db,
            bus,
            TimeProvider.System,
            NullLogger<ConsentService>.Instance
        );
        MemoryCache cache = new(new MemoryCacheOptions());
        SessionRevocationService sessionRevocation = new(
            new MemoryCacheService(cache, NullLogger<MemoryCacheService>.Instance),
            cache,
            new ConfigurationBuilder().Build()
        );
        ErasureService sut = new(
            db,
            new GdprTestUnitOfWork(db),
            decorateVault is null ? vault : decorateVault(vault),
            subjectKeys,
            decorateConsents is null ? consents : decorateConsents(consents),
            sessionRevocation,
            bus,
            [],
            new SharedFakeRunOnceGuard(),
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
        return new(sut, vault, subjectKeys, db, bus, database, sessionRevocation);
    }

    private static async Task SeedUsersAsync(GdprTestDbContext db)
    {
        db.Users.Add(
            new()
            {
                Id = SubjectUser,
                TwitchUserId = "tw-subject",
                Username = "subject",
                UsernameNormalized = "subject",
                DisplayName = "Subject",
            }
        );
        db.Users.Add(
            new()
            {
                Id = OtherUser,
                TwitchUserId = "tw-other",
                Username = "other",
                UsernameNormalized = "other",
                DisplayName = "Other",
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> StoreConnectionAsync(
        IntegrationTokenVault vault,
        Guid channel,
        Guid connectedBy,
        string accessToken
    )
    {
        Guid connectionId = (
            await vault.UpsertConnectionAsync(
                new(
                    channel,
                    AuthEnums.IntegrationProvider.Twitch,
                    "twitch-account",
                    "login",
                    ["channel:read:subscriptions"],
                    ClientId: "client",
                    IsByok: false,
                    ConnectedByUserId: connectedBy,
                    SettingsJson: null
                )
            )
        )
            .Value
            .Id;

        await vault.StoreTokensAsync(
            connectionId,
            new(accessToken, "refresh", AppToken: null, DateTime.UtcNow.AddHours(1)),
            ["channel:read:subscriptions"]
        );
        return connectionId;
    }

    private static RequestErasureRequest SelfErasure(Guid subject) =>
        new(subject, null, "self_service", "deployment");

    // ── Erasure: the full pipeline ─────────────────────────────────────────────

    [Fact]
    public async Task Erasure_RevokesTheSubjectsVaultedConnection_AndLeavesAnotherUsersIntact()
    {
        // Ported from GdprServiceTests: erasure must clear the REAL token store, for the right subject only.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        Guid subjectConn = await StoreConnectionAsync(
            h.Vault,
            SubjectChannel,
            SubjectUser,
            "subject-access-token"
        );
        Guid otherConn = await StoreConnectionAsync(
            h.Vault,
            OtherChannel,
            OtherUser,
            "other-access-token"
        );

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);

        IntegrationConnection subject = await h
            .Db.IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync(c => c.Id == subjectConn);
        subject.Status.Should().Be(AuthEnums.IntegrationStatus.Revoked);
        List<IntegrationToken> subjectTokens = await h
            .Db.IntegrationTokens.IgnoreQueryFilters()
            .Where(t => t.ConnectionId == subjectConn)
            .ToListAsync();
        subjectTokens.Should().NotBeEmpty().And.OnlyContain(t => t.DeletedAt != null);

        IntegrationConnection other = await h
            .Db.IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync(c => c.Id == otherConn);
        other.Status.Should().Be(AuthEnums.IntegrationStatus.Connected);
        List<IntegrationToken> otherTokens = await h
            .Db.IntegrationTokens.IgnoreQueryFilters()
            .Where(t => t.ConnectionId == otherConn)
            .ToListAsync();
        otherTokens.Should().NotBeEmpty().And.OnlyContain(t => t.DeletedAt == null);

        // The subject profile is anonymized; the indexed normalized username must not leak the login.
        User anonymized = await h.Db.Users.SingleAsync(u => u.Id == SubjectUser);
        anonymized.Enabled.Should().BeFalse();
        anonymized.IsAnonymized.Should().BeTrue();
        anonymized.DisplayName.Should().Be("Deleted User");
        anonymized.UsernameNormalized.Should().NotBe("subject");

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync(a =>
            a.RequestType == "erasure"
        );
        audit.Outcome.Should().Be("completed");
        audit.TablesAffected.Should().Contain("IntegrationConnections").And.Contain("Users");
        audit.RowsAffected.Should().BeGreaterThanOrEqualTo(2);
        audit.SubjectIdHash.Should().Be(HashOf(SubjectUser));
    }

    [Fact]
    public async Task Erasure_ScrubsTheSubjectsViewerData_AcrossChannels_AndLeavesOthers()
    {
        // Ported from GdprServiceTests: cross-channel hard delete, soft-deleted rows included.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        h.Db.ViewerData.AddRange(
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                Key = "deaths",
                Value = "12",
            },
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = OtherChannel,
                ViewerUserId = SubjectUser,
                Key = "quest",
                Value = "done",
                DeletedAt = DateTime.UtcNow,
            },
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = OtherUser,
                Key = "deaths",
                Value = "3",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        List<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum> remaining = await h
            .Db.ViewerData.IgnoreQueryFilters()
            .ToListAsync();
        remaining.Should().ContainSingle().Which.ViewerUserId.Should().Be(OtherUser);

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit.TablesAffected.Should().Contain("ViewerData");
        audit.RowsAffected.Should().BeGreaterThanOrEqualTo(2);
    }

    /// <summary>
    /// economy.md L.3/K.2/K.3/L.2/K.8 mark these fields `[PII-hash]`/`[PII-scrub]`, and
    /// <c>ViewerProfile</c>'s own doc comment says "GDPR erasure scrubs the PII snapshots here" — but the
    /// pipeline never touched any of them until this slice. The rows themselves survive (append-only
    /// ledger integrity, the wallet/opt-out/consent-cache rows, the frozen leaderboard rank) — only the
    /// denormalized Twitch id (and the leaderboard snapshot's display name) is scrubbed in place.
    /// </summary>
    [Fact]
    public async Task Erasure_ScrubsPiiHashFieldsOnEconomyAndAnalyticsRows_AcrossChannels_AndLeavesOthers()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);

        h.Db.CurrencyAccounts.Add(
            new NomNomzBot.Domain.Economy.Entities.CurrencyAccount
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
            }
        );
        h.Db.CurrencyAccounts.Add(
            new NomNomzBot.Domain.Economy.Entities.CurrencyAccount
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = OtherUser,
                ViewerTwitchUserId = "tw-other",
            }
        );
        h.Db.CurrencyLedgerEntries.Add(
            new NomNomzBot.Domain.Economy.Entities.CurrencyLedgerEntry
            {
                BroadcasterId = OtherChannel,
                TenantPosition = 1,
                AccountId = Guid.CreateVersion7(),
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
                Amount = 10,
                BalanceAfter = 10,
                EntryType = Domain.Economy.Enums.CurrencyEntryType.AdminAdjust,
                CreatedAt = DateTime.UtcNow,
            }
        );
        h.Db.LeaderboardOptOuts.Add(
            new NomNomzBot.Domain.Economy.Entities.LeaderboardOptOut
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
                OptedOutAt = DateTime.UtcNow,
            }
        );
        h.Db.ViewerAgeConsents.Add(
            new NomNomzBot.Domain.Economy.Entities.ViewerAgeConsent
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
                ConsentRecordId = Guid.CreateVersion7(),
                Granted = true,
                ConfirmedAt = DateTime.UtcNow,
                ConfirmationMethod = "chat",
            }
        );
        h.Db.LeaderboardSnapshots.Add(
            new NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot
            {
                LeaderboardConfigId = Guid.CreateVersion7(),
                BroadcasterId = SubjectChannel,
                PeriodKey = "2026-09",
                Rank = 1,
                SubjectUserId = SubjectUser,
                SubjectTwitchUserId = "tw-subject",
                DisplayNameSnapshot = "Subject",
                Value = 100,
                CapturedAt = DateTime.UtcNow,
            }
        );
        h.Db.ViewerProfiles.Add(
            new NomNomzBot.Domain.Analytics.Entities.ViewerProfile
            {
                BroadcasterId = OtherChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
                UsernameSnapshot = "subject",
                DisplayNameSnapshot = "Subject",
                DeletedAt = DateTime.UtcNow,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);

        NomNomzBot.Domain.Economy.Entities.CurrencyAccount subjectAccount = await h
            .Db.CurrencyAccounts.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(a => a.ViewerUserId == SubjectUser);
        subjectAccount.ViewerTwitchUserId.Should().NotBe("tw-subject");
        // The erasure writes past the tracked seed rows, so the reads below must come from the store.
        h.Db.ChangeTracker.Clear();
        NomNomzBot.Domain.Economy.Entities.CurrencyAccount otherAccount = await h
            .Db.CurrencyAccounts.IgnoreQueryFilters()
            .SingleAsync(a => a.ViewerUserId == OtherUser);
        otherAccount
            .ViewerTwitchUserId.Should()
            .Be("tw-other", "erasure must never touch another subject");

        (await h.Db.CurrencyLedgerEntries.IgnoreQueryFilters().SingleAsync())
            .ViewerTwitchUserId.Should()
            .NotBe(
                "tw-subject",
                "the ledger entry survives (append-only) but its PII-hash field is scrubbed"
            );

        (await h.Db.LeaderboardOptOuts.IgnoreQueryFilters().SingleAsync())
            .ViewerTwitchUserId.Should()
            .NotBe("tw-subject");
        (await h.Db.ViewerAgeConsents.IgnoreQueryFilters().SingleAsync())
            .ViewerTwitchUserId.Should()
            .NotBe("tw-subject");

        NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot snapshot =
            await h.Db.LeaderboardSnapshots.SingleAsync();
        snapshot.SubjectTwitchUserId.Should().NotBe("tw-subject");
        snapshot
            .DisplayNameSnapshot.Should()
            .NotBe("Subject", "L.3 also marks the display name [PII-scrub]");
        snapshot.Rank.Should().Be(1, "the historical rank itself is not PII and must survive");

        (await h.Db.ViewerProfiles.IgnoreQueryFilters().SingleAsync())
            .ViewerTwitchUserId.Should()
            .NotBe("tw-subject", "already-soft-deleted profiles are scrubbed too, like ViewerData");

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit
            .TablesAffected.Should()
            .Contain([
                "CurrencyAccounts",
                "CurrencyLedgerEntries",
                "LeaderboardOptOuts",
                "ViewerAgeConsents",
                "LeaderboardSnapshots",
                "ViewerProfiles",
            ]);
    }

    [Fact]
    public async Task Erasure_WithNoVaultConnections_StillSucceeds()
    {
        // Ported from GdprServiceTests: a bare subject with nothing but a profile still erases cleanly.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await h.Db.Users.SingleAsync(u => u.Id == SubjectUser)).Enabled.Should().BeFalse();
        result.Value.Status.Should().Be("completed");
    }

    [Fact]
    public async Task Erasure_CryptoShredsTheSubjectDek_WithdrawsConsent_AndCompletesTheLedger()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);

        // Mint a REAL subject DEK under the subject's hash and FK it from the user row.
        string subjectHash = HashOf(SubjectUser);
        Result<Guid> keyId = await h.SubjectKeys.GetOrCreateSubjectKeyAsync(
            SubjectUser,
            subjectHash
        );
        keyId.IsSuccess.Should().BeTrue(keyId.ErrorMessage);
        User user = await h.Db.Users.SingleAsync(u => u.Id == SubjectUser);
        user.SubjectKeyId = keyId.Value;
        h.Db.ConsentRecords.Add(
            new()
            {
                BroadcasterId = SubjectChannel,
                SubjectUserId = SubjectUser,
                SubjectIdHash = subjectHash,
                ConsentType = "leaderboard_opt_in",
                Status = "granted",
                LawfulBasis = "consent",
                GrantedAt = DateTime.UtcNow,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ErasureRequestDto dto = result.Value;
        dto.Status.Should().Be("completed");
        dto.CryptoShredApplied.Should().BeTrue();
        dto.AnonymizationApplied.Should().BeTrue();
        dto.CompletedAt.Should().NotBeNull();

        // The DEK is destroyed in place: status flipped, wrapped material GONE, linked to this request.
        CryptoKey shredded = await h
            .Db.CryptoKeys.AsNoTracking()
            .SingleAsync(k => k.Id == keyId.Value);
        shredded.Status.Should().Be("destroyed");
        shredded.WrappedKeyMaterial.Should().BeNull();
        shredded.KekReference.Should().BeNull();
        shredded.DestroyedAt.Should().NotBeNull();
        shredded.ErasureRequestId.Should().Be(dto.Id);

        // The consent was withdrawn through the ledger.
        ConsentRecord consent = await h.Db.ConsentRecords.AsNoTracking().SingleAsync();
        consent.Status.Should().Be("withdrawn");
        consent.WithdrawnAt.Should().NotBeNull();

        // Request + audit ledger: report json persisted, keys counted, completed outcome.
        ErasureRequest request = await h
            .Db.ErasureRequests.AsNoTracking()
            .SingleAsync(r => r.Id == dto.Id);
        request.ReportJson.Should().NotBeNullOrEmpty();
        request.ReportJson.Should().Contain("CryptoKeys");
        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync(a =>
            a.ErasureRequestId == dto.Id
        );
        audit.Outcome.Should().Be("completed");
        audit.KeysShredded.Should().BeGreaterThan(0);
        audit.RequestedBy.Should().Be("self_service");

        // The lifecycle events fired: requested then completed, hashed subject only.
        h.Bus.Published.OfType<SubjectErasureRequestedEvent>()
            .Should()
            .ContainSingle(e => e.ErasureRequestId == dto.Id && e.SubjectIdHash == subjectHash);
        h.Bus.Published.OfType<SubjectErasureCompletedEvent>()
            .Should()
            .ContainSingle(e => e.ErasureRequestId == dto.Id && e.KeysShredded > 0);
    }

    [Fact]
    public async Task Erasure_ShredsEveryResolvedKey_RotatedGenerationsAndEventMappedIncluded()
    {
        // The §3.4 planner refit: the shred must provably cover the FK'd key, every rotated generation
        // under the subject's hash, AND the DEK sealing the subject's slice of a multi-subject event.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        string subjectHash = HashOf(SubjectUser);

        // Generation 1 → rotated successor (the old generation retires to `rotating`, material retained).
        Guid firstKey = (
            await h.SubjectKeys.GetOrCreateSubjectKeyAsync(SubjectUser, subjectHash)
        ).Value;
        Guid successorKey = (await h.SubjectKeys.RotateKeyAsync(firstKey)).Value;
        User user = await h.Db.Users.SingleAsync(u => u.Id == SubjectUser);
        user.SubjectKeyId = successorKey;

        // The subject's slice of a gift event, sealed under its own DEK and mapped via EventSubjectKeys.
        CryptoKey eventKey = new()
        {
            KeyScope = "subject",
            SubjectIdHash = "gift-slice-registry-hash",
            WrappedKeyMaterial = "wrapped",
            Provider = "local_aes",
            Algorithm = "AES-256-GCM",
            Status = "active",
        };
        h.Db.CryptoKeys.Add(eventKey);
        h.Db.EventSubjectKeys.Add(
            new()
            {
                EventId = Guid.CreateVersion7(),
                SubjectIdHash = subjectHash,
                SubjectKeyId = eventKey.Id,
                Role = "recipient",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.CryptoShredApplied.Should().BeTrue();

        // ALL three resolved keys are destroyed in place — no generation and no event slice survives.
        List<Guid> expected = [firstKey, successorKey, eventKey.Id];
        List<CryptoKey> shredded = await h
            .Db.CryptoKeys.AsNoTracking()
            .Where(k => expected.Contains(k.Id))
            .ToListAsync();
        shredded
            .Should()
            .HaveCount(3)
            .And.OnlyContain(k => k.Status == "destroyed" && k.WrappedKeyMaterial == null);

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync(a =>
            a.ErasureRequestId == result.Value.Id
        );
        audit.KeysShredded.Should().Be(3);
    }

    [Fact]
    public async Task Erasure_MidPipelineFailure_RollsBack_ButTheRequestRowSurvivesAsFailed()
    {
        // A DEK store that refuses to shred forces the failure AFTER the destructive steps ran in-tx.
        Harness h = Build(subjectKeysOverride: new FailingSubjectKeyService());
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        h.Db.CryptoKeys.Add(
            new()
            {
                Id = Guid.Parse("0192a000-0000-7000-8000-00000000d001"),
                KeyScope = "subject",
                SubjectIdHash = HashOf(SubjectUser),
                WrappedKeyMaterial = "wrapped",
                Provider = "local_aes",
                Algorithm = "AES-256-GCM",
                Status = "active",
            }
        );
        h.Db.ChatMessages.Add(
            new()
            {
                Id = "msg-1",
                BroadcasterId = SubjectChannel,
                UserId = PlatformIdOf(SubjectUser),
                Username = "subject",
                DisplayName = "Subject",
                UserType = "viewer",
                Message = "hello",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("ERASURE_FAILED");

        // Everything destructive rolled back: the profile is untouched and the chat message survives.
        User untouched = await h.Db.Users.AsNoTracking().SingleAsync(u => u.Id == SubjectUser);
        untouched.IsAnonymized.Should().BeFalse();
        untouched.Username.Should().Be("subject");
        (await h.Db.ChatMessages.AsNoTracking().CountAsync()).Should().Be(1);

        // But the request row SURVIVED the rollback (two-phase write) and records the failure.
        ErasureRequest request = await h.Db.ErasureRequests.AsNoTracking().SingleAsync();
        request.Status.Should().Be("failed");
        request.FailureReason.Should().Contain("shred refused");
        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit.Outcome.Should().Be("failed");
        h.Bus.Published.OfType<SubjectErasureFailedEvent>().Should().ContainSingle();
    }

    // ── Export ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Export_ReturnsTheSubjectsDataDocument_AndExcludesOtherUsers()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        h.Db.ChatMessages.AddRange(
            new NomNomzBot.Domain.Chat.Entities.ChatMessage
            {
                Id = "msg-subject",
                BroadcasterId = SubjectChannel,
                UserId = PlatformIdOf(SubjectUser),
                Username = "subject",
                DisplayName = "Subject",
                UserType = "viewer",
                Message = "subject-says-hi",
            },
            new NomNomzBot.Domain.Chat.Entities.ChatMessage
            {
                Id = "msg-other",
                BroadcasterId = SubjectChannel,
                UserId = PlatformIdOf(OtherUser),
                Username = "other",
                DisplayName = "Other",
                UserType = "viewer",
                Message = "other-says-secret",
            }
        );
        h.Db.ConsentRecords.Add(
            new()
            {
                BroadcasterId = null,
                SubjectUserId = SubjectUser,
                SubjectIdHash = HashOf(SubjectUser),
                ConsentType = "tos_privacy",
                Status = "granted",
                LawfulBasis = "contract",
                GrantedAt = DateTime.UtcNow,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<DataExportDto> result = await h.Sut.RequestExportAsync(
            new(SubjectUser, null, "self_service")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        DataExportDto export = result.Value;
        export.ExportFormat.Should().Be("json");
        export.SizeBytes.Should().BeGreaterThan(0);
        export.RowsAffected.Should().BeGreaterThanOrEqualTo(3); // profile + message + consent

        // The document carries the subject's real data — and NOTHING of the other user's.
        export.Document.Should().Contain("subject-says-hi");
        export.Document.Should().Contain("\"Username\": \"subject\"");
        export.Document.Should().Contain("tos_privacy");
        export.Document.Should().NotContain("other-says-secret");

        ErasureRequest request = await h
            .Db.ErasureRequests.AsNoTracking()
            .SingleAsync(r => r.Id == export.ErasureRequestId);
        request.RequestType.Should().Be("export");
        request.Status.Should().Be("completed");
        request.ExportFormat.Should().Be("json");
        request.ExportLocation.Should().Be(export.ExportLocation);

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit.RequestType.Should().Be("export");
        audit.Outcome.Should().Be("completed");
        h.Bus.Published.OfType<SubjectDataExportedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Export_CarriesASectionForEveryExportedTable_WithOnlyTheSubjectsRows()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        await SeedSubjectAndOtherRowsInEveryExportedTableAsync(h.Db);

        Result<DataExportDto> result = await h.Sut.RequestExportAsync(
            new(SubjectUser, null, "self_service")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        JObject document = JObject.Parse(result.Value.Document);
        Dictionary<string, string> exported = PersonDataTables
            .All.Where(entry => entry is { Section: not null and not "Profile" })
            .ToDictionary(entry => entry.Table, entry => entry.Section!);
        List<string> missingSections = exported
            .Values.Where(section => document[section] is not JArray)
            .ToList();
        missingSections
            .Should()
            .BeEmpty($"the export must carry a section for each of the {exported.Count} tables");

        foreach (string table in SeededExportTables)
            ((JArray)document[exported[table]]!)
                .Should()
                .ContainSingle($"{table} holds one row of the subject and one of another user");
        result.Value.Document.Should().NotContain("other-user-marker");
        result.Value.RowsAffected.Should().Be(1 + SeededExportTables.Count);

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit
            .TablesAffected.Should()
            .Contain(exported.Keys, "the audit row names every exported table");
    }

    private static readonly IReadOnlyList<string> SeededExportTables =
    [
        "ChatMessages",
        "ChannelEvents",
        "Records",
        "ConsentRecords",
        "ViewerData",
        "CurrencyAccounts",
        "CurrencyLedgerEntries",
        "LeaderboardOptOuts",
        "ViewerAgeConsents",
        "LeaderboardSnapshots",
        "ViewerProfiles",
        "AuthSessions",
    ];

    private static async Task SeedSubjectAndOtherRowsInEveryExportedTableAsync(GdprTestDbContext db)
    {
        foreach (Guid person in new[] { SubjectUser, OtherUser })
        {
            string marker = person == SubjectUser ? "subject-marker" : "other-user-marker";
            string platformId = PlatformIdOf(person);
            db.ChatMessages.Add(
                new()
                {
                    Id = $"msg-{marker}",
                    BroadcasterId = SubjectChannel,
                    UserId = platformId,
                    Username = marker,
                    DisplayName = marker,
                    UserType = "viewer",
                    Message = marker,
                }
            );
            db.ChannelEvents.Add(FollowRow($"follow-{marker}", platformId, marker));
            db.Records.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    RecordType = "redemption",
                    Data = marker,
                    UserId = platformId,
                }
            );
            db.ConsentRecords.Add(
                new()
                {
                    SubjectUserId = person,
                    SubjectIdHash = HashOf(person),
                    ConsentType = "tos_privacy",
                    Status = "granted",
                    LawfulBasis = "contract",
                    GrantedAt = DateTime.UtcNow,
                }
            );
            db.ViewerData.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    ViewerUserId = person,
                    Key = marker,
                    Value = "1",
                }
            );
            db.CurrencyAccounts.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    ViewerUserId = person,
                    ViewerTwitchUserId = platformId,
                    Balance = 5,
                }
            );
            db.CurrencyLedgerEntries.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    TenantPosition = person == SubjectUser ? 1 : 2,
                    AccountId = Guid.CreateVersion7(),
                    ViewerUserId = person,
                    ViewerTwitchUserId = platformId,
                    Amount = 5,
                    BalanceAfter = 5,
                    EntryType = Domain.Economy.Enums.CurrencyEntryType.AdminAdjust,
                    Reason = marker,
                    CreatedAt = DateTime.UtcNow,
                }
            );
            db.LeaderboardOptOuts.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    ViewerUserId = person,
                    ViewerTwitchUserId = platformId,
                    OptedOutAt = DateTime.UtcNow,
                }
            );
            db.ViewerAgeConsents.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    ViewerUserId = person,
                    ViewerTwitchUserId = platformId,
                    ConsentRecordId = Guid.CreateVersion7(),
                    Granted = true,
                    ConfirmedAt = DateTime.UtcNow,
                    ConfirmationMethod = "chat",
                }
            );
            db.LeaderboardSnapshots.Add(
                new()
                {
                    LeaderboardConfigId = Guid.CreateVersion7(),
                    BroadcasterId = SubjectChannel,
                    PeriodKey = "2026-12",
                    Rank = 1,
                    SubjectUserId = person,
                    SubjectTwitchUserId = platformId,
                    DisplayNameSnapshot = marker,
                    Value = 7,
                    CapturedAt = DateTime.UtcNow,
                }
            );
            db.ViewerProfiles.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    ViewerUserId = person,
                    ViewerTwitchUserId = platformId,
                    UsernameSnapshot = marker,
                    DisplayNameSnapshot = marker,
                }
            );
            db.AuthSessions.Add(
                new()
                {
                    UserId = person,
                    ClientType = "web",
                    UserAgent = marker,
                    LastSeenAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddDays(1),
                }
            );
        }
        await db.SaveChangesAsync();
    }

    // ── Opt-out ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OptOut_WithdrawsMarketingAndLeaderboardConsents_AndFlagsAnalyticsOptOut()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        string subjectHash = HashOf(SubjectUser);
        h.Db.ConsentRecords.AddRange(
            new ConsentRecord
            {
                BroadcasterId = SubjectChannel,
                SubjectUserId = SubjectUser,
                SubjectIdHash = subjectHash,
                ConsentType = "marketing",
                Status = "granted",
                LawfulBasis = "consent",
                GrantedAt = DateTime.UtcNow,
            },
            new ConsentRecord
            {
                BroadcasterId = SubjectChannel,
                SubjectUserId = SubjectUser,
                SubjectIdHash = subjectHash,
                ConsentType = "tos_privacy", // NOT an opt-out type — must remain granted
                Status = "granted",
                LawfulBasis = "contract",
                GrantedAt = DateTime.UtcNow,
            }
        );
        h.Db.ViewerProfiles.AddRange(
            new NomNomzBot.Domain.Analytics.Entities.ViewerProfile
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
            },
            new NomNomzBot.Domain.Analytics.Entities.ViewerProfile
            {
                BroadcasterId = OtherChannel,
                ViewerUserId = SubjectUser,
                ViewerTwitchUserId = "tw-subject",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await h.Sut.RequestOptOutAsync(
            new(SubjectUser, null, "self_service")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.RequestType.Should().Be("opt_out");
        result.Value.Status.Should().Be("completed");
        result.Value.CryptoShredApplied.Should().BeFalse(); // opt-out never destroys keys

        ConsentRecord marketing = await h
            .Db.ConsentRecords.AsNoTracking()
            .SingleAsync(r => r.ConsentType == "marketing");
        marketing.Status.Should().Be("withdrawn");
        ConsentRecord tos = await h
            .Db.ConsentRecords.AsNoTracking()
            .SingleAsync(r => r.ConsentType == "tos_privacy");
        tos.Status.Should().Be("granted");

        // The processing opt-out flag lands on EVERY channel's viewer profile (deployment-wide opt-out).
        List<NomNomzBot.Domain.Analytics.Entities.ViewerProfile> profiles = await h
            .Db.ViewerProfiles.AsNoTracking()
            .Where(p => p.ViewerUserId == SubjectUser)
            .ToListAsync();
        profiles.Should().HaveCount(2).And.OnlyContain(p => p.IsAnalyticsOptedOut);

        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit.RequestType.Should().Be("consent_change");
        audit.Outcome.Should().Be("completed");
        audit.KeysShredded.Should().Be(0);
    }

    // ── Reads: self-scoping ────────────────────────────────────────────────────

    [Fact]
    public async Task ListRequests_ScopedToASubject_ReturnsOnlyTheirOwnRequests()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        (await h.Sut.RequestExportAsync(new(SubjectUser, null, "self_service")))
            .IsSuccess.Should()
            .BeTrue();
        (await h.Sut.RequestExportAsync(new(OtherUser, null, "self_service")))
            .IsSuccess.Should()
            .BeTrue();

        Result<PagedList<ErasureRequestDto>> own = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUser, BroadcasterId: null)
        );
        Result<PagedList<ErasureRequestDto>> all = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUserId: null, BroadcasterId: null)
        );

        own.IsSuccess.Should().BeTrue();
        own.Value.Items.Should().ContainSingle().Which.SubjectUserId.Should().Be(SubjectUser);
        all.Value.Items.Should().HaveCount(2); // the compliance plane sees every subject
    }

    /// <summary>
    /// The compliance console narrows the ledger by status and by request type, and the summary counts
    /// the same rows: one completed export and one failed erasure (the vault refused) must come back as
    /// exactly those under each filter, and as Total 2 / Completed 1 / Failed 1 on the summary.
    /// </summary>
    [Fact]
    public async Task ListRequests_filters_by_status_and_type_and_the_summary_counts_the_same_rows()
    {
        Harness h = Build(decorateVault: inner => new RefusingRevokeVault(inner));
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        await StoreConnectionAsync(h.Vault, SubjectChannel, SubjectUser, "subject-access-token");
        (await h.Sut.RequestExportAsync(new(OtherUser, null, "self_service")))
            .IsSuccess.Should()
            .BeTrue();
        (await h.Sut.RequestErasureAsync(SelfErasure(SubjectUser)))
            .IsFailure.Should()
            .BeTrue("the vault refuses, which leaves a failed request row");

        Result<PagedList<ErasureRequestDto>> failed = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUserId: null, BroadcasterId: null, Status: "failed")
        );
        Result<PagedList<ErasureRequestDto>> exports = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUserId: null, BroadcasterId: null, RequestType: "export")
        );
        Result<PagedList<ErasureRequestDto>> failedExports = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUserId: null, BroadcasterId: null, Status: "failed", RequestType: "export")
        );
        Result<PagedList<ErasureRequestDto>> unknown = await h.Sut.ListRequestsAsync(
            new(),
            new(SubjectUserId: null, BroadcasterId: null, Status: "done")
        );
        Result<ErasureRequestSummaryDto> summary = await h.Sut.GetRequestSummaryAsync();

        ErasureRequestDto failedRow = failed.Value.Items.Should().ContainSingle().Subject;
        failedRow.RequestType.Should().Be("erasure");
        failedRow.SubjectUserId.Should().Be(SubjectUser);
        failedRow.FailureReason.Should().NotBeNullOrWhiteSpace();
        ErasureRequestDto exportRow = exports.Value.Items.Should().ContainSingle().Subject;
        exportRow.Status.Should().Be("completed");
        exportRow.SubjectUserId.Should().Be(OtherUser);
        failedExports.Value.TotalCount.Should().Be(0);
        unknown.IsFailure.Should().BeTrue("an unknown status is a caller error, not an empty page");
        unknown.ErrorCode.Should().Be("VALIDATION_FAILED");
        summary.Value.Should().Be(new ErasureRequestSummaryDto(2, 0, 0, 1, 1, 0));
    }

    [Fact]
    public async Task Erasure_ForAnUnknownSubject_FailsNotFound_AndWritesNoLedger()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;

        Result<ErasureRequestDto> result = await h.Sut.RequestErasureAsync(
            SelfErasure(Guid.Parse("0192a000-0000-7000-8000-00000000dead"))
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        (await h.Db.ErasureRequests.CountAsync()).Should().Be(0);
        (await h.Db.ComplianceAuditLogs.CountAsync()).Should().Be(0);
    }

    /// <summary>A DEK service whose shred always fails — forces the mid-pipeline failure path.</summary>
    private sealed class FailingSubjectKeyService : ISubjectKeyService
    {
        public Task<Result<Guid>> GetOrCreateSubjectKeyAsync(
            Guid subjectUserId,
            string subjectIdHash,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(Guid.NewGuid()));

        public Task<Result<Guid>> GetOrCreateTenantKeyAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(Guid.NewGuid()));

        public Task<Result<Guid>> GetOrCreatePlatformKeyAsync(
            string purpose,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(Guid.NewGuid()));

        public Task<Result<CipherPayload>> ProtectAsync(
            Guid cryptoKeyId,
            string plaintext,
            CipherAad aad,
            string resourceTable,
            string resourceColumn,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Failure<CipherPayload>("unsupported", "KEY_NOT_FOUND"));

        public Task<Result<string>> UnprotectAsync(
            Guid cryptoKeyId,
            CipherPayload payload,
            CipherAad aad,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Failure<string>("unsupported", "KEY_NOT_FOUND"));

        public Task<Result<Guid>> RotateKeyAsync(
            Guid cryptoKeyId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Failure<Guid>("unsupported", "KEY_NOT_FOUND"));

        // Resolves ONE key so the pipeline reaches the shred step, whose refusal forces the rollback.
        public Task<Result<IReadOnlyList<Guid>>> ResolveSubjectKeysAsync(
            Guid subjectUserId,
            string subjectIdHash,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                Result.Success<IReadOnlyList<Guid>>([
                    Guid.Parse("0192a000-0000-7000-8000-00000000d001"),
                ])
            );

        public Task<Result> DestroyKeyAsync(
            Guid cryptoKeyId,
            Guid erasureRequestId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Failure("the key vault shred refused", "KEY_VAULT_DOWN"));
    }

    // -- Preview: the counted blast radius shown BEFORE the irreversible save (S-CONSEQ) -----------

    [Fact]
    public async Task PreviewErasureAsync_counts_the_real_rows_the_pipeline_would_destroy()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        await StoreConnectionAsync(h.Vault, SubjectChannel, SubjectUser, "subject-access-token");
        // Another user's rows must never be counted into the subject's blast radius.
        await StoreConnectionAsync(h.Vault, OtherChannel, OtherUser, "other-access-token");
        SeedChatMessages(h.Db, SubjectUser, 3);
        SeedChatMessages(h.Db, OtherUser, 2);
        SeedRecords(h.Db, SubjectUser, 2);
        h.Db.ViewerData.AddRange(
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = SubjectUser,
                Key = "deaths",
                Value = "12",
            },
            // Soft-deleted rows ARE destroyed by erasure, so the preview must count them too.
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = OtherChannel,
                ViewerUserId = SubjectUser,
                Key = "quest",
                Value = "done",
                DeletedAt = DateTime.UtcNow,
            },
            new NomNomzBot.Domain.ViewerData.Entities.ViewerDatum
            {
                BroadcasterId = SubjectChannel,
                ViewerUserId = OtherUser,
                Key = "deaths",
                Value = "3",
            }
        );
        h.Db.ConsentRecords.Add(
            new()
            {
                SubjectUserId = SubjectUser,
                SubjectIdHash = HashOf(SubjectUser),
                ConsentType = "marketing",
                Status = "granted",
                LawfulBasis = "consent",
                GrantedAt = DateTime.UtcNow,
            }
        );
        await h.Db.SaveChangesAsync();

        Result<ErasurePreviewDto> preview = await h.Sut.PreviewErasureAsync(new(SubjectUser, null));

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        Dictionary<string, int> counted = preview.Value.Categories.ToDictionary(
            c => c.CategoryKey,
            c => c.RowCount
        );
        counted["gdpr_erasure_category_profile"].Should().Be(1);
        counted["gdpr_erasure_category_chat_messages"].Should().Be(3);
        counted["gdpr_erasure_category_records"].Should().Be(2);
        counted["gdpr_erasure_category_viewer_data"].Should().Be(2);
        counted["gdpr_erasure_category_connections"].Should().Be(1);
        counted["gdpr_erasure_category_consents"].Should().Be(1);
        preview.Value.TotalRows.Should().Be(counted.Values.Sum());
        preview.Value.SubjectAlreadyAnonymized.Should().BeFalse();
        // Zero-count categories are omitted entirely -- a rendered "0 records" line would read as a
        // reassurance the data does not support.
        counted.Values.Should().OnlyContain(count => count > 0);
    }

    [Fact]
    public async Task RequestErasureAsync_physically_removes_the_subjects_chat_and_records_and_keeps_others()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        SeedChatMessages(h.Db, SubjectUser, 3);
        SeedChatMessages(h.Db, OtherUser, 2);
        SeedRecords(h.Db, SubjectUser, 2);
        SeedRecords(h.Db, OtherUser, 1);
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> erased = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        await using GdprTestDbContext reader = h.Database.NewContext();
        // IgnoreQueryFilters: a soft delete would leave the rows (and their text) in the table.
        List<string> chatOwners = await reader
            .ChatMessages.IgnoreQueryFilters()
            .Select(m => m.UserId)
            .ToListAsync();
        chatOwners.Should().HaveCount(2).And.OnlyContain(id => id == "tw-other");
        List<string> recordOwners = await reader
            .Records.IgnoreQueryFilters()
            .Select(r => r.UserId)
            .ToListAsync();
        recordOwners.Should().ContainSingle().Which.Should().Be("tw-other");
        erased.Value.RowsAffected.Should().BeGreaterThanOrEqualTo(1 + 3 + 2);
    }

    [Fact]
    public async Task RequestErasureAsync_for_a_subject_without_a_platform_id_removes_no_chat()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        User subject = await h.Db.Users.SingleAsync(u => u.Id == SubjectUser);
        subject.TwitchUserId = null;
        SeedChatMessages(h.Db, OtherUser, 2);
        await h.Db.SaveChangesAsync();

        Result<ErasureRequestDto> erased = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        await using GdprTestDbContext reader = h.Database.NewContext();
        (await reader.ChatMessages.IgnoreQueryFilters().CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Export_includes_the_subjects_records_and_not_others()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        h.Db.Records.AddRange(
            new NomNomzBot.Domain.Platform.Entities.Record
            {
                BroadcasterId = SubjectChannel,
                RecordType = "redemption",
                Data = "payload-of-subject",
                UserId = PlatformIdOf(SubjectUser),
            },
            new NomNomzBot.Domain.Platform.Entities.Record
            {
                BroadcasterId = SubjectChannel,
                RecordType = "redemption",
                Data = "payload-of-other",
                UserId = PlatformIdOf(OtherUser),
            }
        );
        await h.Db.SaveChangesAsync();

        Result<DataExportDto> result = await h.Sut.RequestExportAsync(
            new(SubjectUser, null, "self_service")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Document.Should().Contain("payload-of-subject");
        result.Value.Document.Should().NotContain("payload-of-other");
    }

    [Fact]
    public async Task PreviewErasureAsync_counts_exactly_what_the_erasure_then_destroys()
    {
        // The preview is only worth anything if the number it shows is the number the save acts on.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        SeedChatMessages(h.Db, SubjectUser, 4);
        SeedRecords(h.Db, SubjectUser, 1);
        h.Db.ChannelEvents.AddRange(
            FollowRow("follow-1", PlatformIdOf(SubjectUser), "Subject"),
            FollowRow("follow-2", PlatformIdOf(SubjectUser), "Subject"),
            FollowRow("follow-3", PlatformIdOf(OtherUser), "Other")
        );
        await h.Db.SaveChangesAsync();

        Result<ErasurePreviewDto> preview = await h.Sut.PreviewErasureAsync(new(SubjectUser, null));
        Result<ErasureRequestDto> erased = await h.Sut.RequestErasureAsync(
            SelfErasure(SubjectUser)
        );

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        preview
            .Value.Categories.Should()
            .Contain(new ErasurePreviewCategoryDto("gdpr_erasure_category_channel_events", 2));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        erased.Value.RowsAffected.Should().Be(preview.Value.TotalRows);
        ComplianceAuditLog audit = await h.Db.ComplianceAuditLogs.SingleAsync();
        audit.TablesAffected.Should().Contain("ChannelEvents");
    }

    [Fact]
    public async Task PreviewErasureAsync_on_a_bare_subject_reports_a_genuine_nothing()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        // A subject whose ONLY row is the profile: the profile still counts, and nothing else does -- the
        // client renders "nothing else would be destroyed" off the empty rest, never off a failed lookup.
        Result<ErasurePreviewDto> preview = await h.Sut.PreviewErasureAsync(new(SubjectUser, null));

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        preview
            .Value.Categories.Should()
            .ContainSingle()
            .Which.CategoryKey.Should()
            .Be("gdpr_erasure_category_profile");
        preview.Value.TotalRows.Should().Be(1);
    }

    [Fact]
    public async Task PreviewErasureAsync_destroys_nothing_and_writes_no_request_row()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        SeedChatMessages(h.Db, SubjectUser, 2);
        await h.Db.SaveChangesAsync();

        await h.Sut.PreviewErasureAsync(new(SubjectUser, null));

        await using GdprTestDbContext reader = h.Database.NewContext();
        User subject = await reader
            .Users.IgnoreQueryFilters()
            .SingleAsync(u => u.Id == SubjectUser);
        subject.IsAnonymized.Should().BeFalse("a preview must never anonymize");
        subject.Username.Should().Be("subject");
        (await reader.ChatMessages.IgnoreQueryFilters().CountAsync()).Should().Be(2);
        (await reader.ErasureRequests.CountAsync()).Should().Be(0);
        (await reader.ComplianceAuditLogs.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task PreviewErasureAsync_for_an_unknown_subject_fails_rather_than_reporting_zero()
    {
        // The load-bearing case: an unresolvable lookup must FAIL, so the client can say "unknown" and
        // withhold the confirm. Reporting a zero blast radius here is the lie that costs data.
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);

        Result<ErasurePreviewDto> preview = await h.Sut.PreviewErasureAsync(
            new(Guid.NewGuid(), null)
        );

        preview.IsFailure.Should().BeTrue();
        preview.ErrorCode.Should().Be("NOT_FOUND");
    }

    // ── Erasure: an operator re-run of a failed request ────────────────────────

    /// <summary>
    /// The admin console's "Re-run erasure": the SAME request row goes back through the SAME pipeline and
    /// ends completed — no second request row — while the ledger keeps both attempts: the subject's failed
    /// one and the operator's completed one.
    /// </summary>
    [Fact]
    public async Task RetryErasureAsync_on_a_failed_request_erases_the_subject_and_completes_the_same_row()
    {
        RefusingRevokeVault? vault = null;
        Harness h = Build(decorateVault: inner => vault = new(inner));
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        Guid subjectConn = await StoreConnectionAsync(
            h.Vault,
            SubjectChannel,
            SubjectUser,
            "subject-access-token"
        );
        (await h.Sut.RequestErasureAsync(SelfErasure(SubjectUser)))
            .IsFailure.Should()
            .BeTrue("the vault refuses the first attempt");
        Guid requestId = (await h.Db.ErasureRequests.AsNoTracking().SingleAsync()).Id;
        vault!.Refusing = false;

        Result<ErasureRequestDto> retried = await h.Sut.RetryErasureAsync(requestId);

        retried.IsSuccess.Should().BeTrue(retried.ErrorMessage);
        retried.Value.Id.Should().Be(requestId);
        retried.Value.Status.Should().Be("completed");
        retried.Value.FailureReason.Should().BeNull();

        await using GdprTestDbContext reader = h.Database.NewContext();
        ErasureRequest row = await reader.ErasureRequests.SingleAsync();
        row.Id.Should()
            .Be(requestId, "a re-run completes the failed row, it never adds a second one");
        row.Status.Should().Be("completed");
        row.FailureReason.Should().BeNull();
        row.CompletedAt.Should().NotBeNull();

        User subject = await reader
            .Users.IgnoreQueryFilters()
            .SingleAsync(u => u.Id == SubjectUser);
        subject.IsAnonymized.Should().BeTrue();
        subject.DisplayName.Should().Be("Deleted User");
        IntegrationConnection connection = await reader
            .IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync(c => c.Id == subjectConn);
        connection.Status.Should().Be(AuthEnums.IntegrationStatus.Revoked);

        List<ComplianceAuditLog> audits = await reader
            .ComplianceAuditLogs.Where(a => a.ErasureRequestId == requestId)
            .OrderBy(a => a.Id)
            .ToListAsync();
        audits
            .Select(a => (a.Outcome, a.RequestedBy))
            .Should()
            .Equal(("failed", "self_service"), ("completed", "platform_iam"));
        audits[1].TablesAffected.Should().Contain("IntegrationConnections").And.Contain("Users");

        h.Bus.Published.OfType<SubjectErasureCompletedEvent>()
            .Should()
            .ContainSingle()
            .Which.ErasureRequestId.Should()
            .Be(requestId);
    }

    [Fact]
    public async Task An_erasure_ends_every_sign_in_of_the_person_and_nobody_elses()
    {
        Harness harness = Build();
        using GdprSqliteDatabase _ = harness.Database;
        await SeedUsersAsync(harness.Db);
        AuthSession open = SessionOf(SubjectUser, revokedAt: null);
        AuthSession endedBefore = SessionOf(SubjectUser, DateTime.UtcNow.AddMinutes(-1));
        AuthSession someoneElses = SessionOf(OtherUser, revokedAt: null);
        harness.Db.AuthSessions.AddRange(open, endedBefore, someoneElses);
        await harness.Db.SaveChangesAsync();

        (await harness.Sut.RequestErasureAsync(SelfErasure(SubjectUser)))
            .IsSuccess.Should()
            .BeTrue();

        (await harness.SessionRevocation.IsRevokedAsync(open.Id)).Should().BeTrue();
        (await harness.SessionRevocation.IsRevokedAsync(endedBefore.Id)).Should().BeTrue();
        (await harness.SessionRevocation.IsRevokedAsync(someoneElses.Id)).Should().BeFalse();
        await using GdprTestDbContext reader = harness.Database.NewContext();
        List<AuthSession> stored = await reader.AuthSessions.IgnoreQueryFilters().ToListAsync();
        stored
            .Where(session => session.UserId == SubjectUser)
            .Should()
            .HaveCount(2)
            .And.OnlyContain(session => session.RevokedAt != null && session.UserAgent == null);
        stored
            .Single(session => session.UserId == OtherUser)
            .Should()
            .Match<AuthSession>(session =>
                session.RevokedAt == null && session.UserAgent == "browser"
            );
    }

    [Fact]
    public async Task A_second_erasure_clears_a_name_that_came_back()
    {
        Harness harness = Build();
        using GdprSqliteDatabase _ = harness.Database;
        await SeedUsersAsync(harness.Db);
        await harness.Sut.RequestErasureAsync(SelfErasure(SubjectUser));
        User returned = await harness.Db.Users.SingleAsync(user => user.Id == SubjectUser);
        returned.Username = "subject";
        returned.UsernameNormalized = "subject";
        returned.DisplayName = "Subject";
        returned.ProfileImageUrl = "https://example.com/subject.png";
        await harness.Db.SaveChangesAsync();

        ErasurePreviewDto preview = (
            await harness.Sut.PreviewErasureAsync(new(SubjectUser, BroadcasterId: null))
        ).Value;
        ErasureRequestDto second = (
            await harness.Sut.RequestErasureAsync(SelfErasure(SubjectUser))
        ).Value;

        preview
            .Categories.Should()
            .ContainSingle(category => category.CategoryKey == "gdpr_erasure_category_profile")
            .Which.RowCount.Should()
            .Be(1);
        preview.SubjectAlreadyAnonymized.Should().BeFalse();
        second.RowsAffected.Should().Be(1);
        await using GdprTestDbContext reader = harness.Database.NewContext();
        User erased = await reader.Users.SingleAsync(user => user.Id == SubjectUser);
        erased.Username.Should().Be($"deleted_{SubjectUser:N}");
        erased.UsernameNormalized.Should().Be($"deleted_{SubjectUser:N}");
        erased.DisplayName.Should().Be("Deleted User");
        erased.ProfileImageUrl.Should().BeNull();
    }

    [Theory]
    [InlineData("deployment", true)]
    [InlineData("instance", true)]
    [InlineData("channel", false)]
    public async Task An_erasure_runs_only_in_a_scope_it_can_honor(string scope, bool runs)
    {
        Harness harness = Build();
        using GdprSqliteDatabase _ = harness.Database;
        await SeedUsersAsync(harness.Db);
        SeedChatMessages(harness.Db, SubjectUser, 2);
        await harness.Db.SaveChangesAsync();

        Result<ErasureRequestDto> result = await harness.Sut.RequestErasureAsync(
            new(SubjectUser, SubjectChannel, "platform_iam", scope)
        );

        result.IsSuccess.Should().Be(runs);
        await using GdprTestDbContext reader = harness.Database.NewContext();
        (await reader.ChatMessages.IgnoreQueryFilters().CountAsync()).Should().Be(runs ? 0 : 2);
        (await reader.ErasureRequests.CountAsync()).Should().Be(runs ? 1 : 0);
        (await reader.Users.SingleAsync(user => user.Id == SubjectUser))
            .IsAnonymized.Should()
            .Be(runs);
    }

    private static AuthSession SessionOf(Guid userId, DateTime? revokedAt) =>
        new()
        {
            UserId = userId,
            ClientType = "web",
            UserAgent = "browser",
            LastSeenAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            RevokedAt = revokedAt,
        };

    [Fact]
    public async Task RetryErasureAsync_on_a_completed_request_is_refused_and_erases_nothing_again()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        ErasureRequestDto completed = (
            await h.Sut.RequestErasureAsync(SelfErasure(SubjectUser))
        ).Value;
        // Chat written AFTER the erasure: a second pipeline run would hard-delete it.
        SeedChatMessages(h.Db, SubjectUser, 2);
        await h.Db.SaveChangesAsync();
        DateTime? completedAt = await h
            .Db.ErasureRequests.Select(request => request.CompletedAt)
            .SingleAsync();

        Result<ErasureRequestDto> refused = await h.Sut.RetryErasureAsync(completed.Id);

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("ERASURE_ALREADY_COMPLETED");

        await using GdprTestDbContext reader = h.Database.NewContext();
        (await reader.ChatMessages.IgnoreQueryFilters().CountAsync())
            .Should()
            .Be(2, "a refused re-run must not touch the subject's data");
        (await reader.ComplianceAuditLogs.CountAsync())
            .Should()
            .Be(1, "only the original completion is on the ledger");
        ErasureRequest row = await reader.ErasureRequests.SingleAsync();
        row.Status.Should().Be("completed");
        row.CompletedAt.Should().NotBeNull().And.Be(completedAt);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("pending")]
    public async Task RetryErasureAsync_on_a_request_still_in_progress_is_refused(string status)
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        Guid requestId = await SeedRequestRowAsync(h.Db, "erasure", status);

        Result<ErasureRequestDto> refused = await h.Sut.RetryErasureAsync(requestId);

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("ERASURE_IN_PROGRESS");

        await using GdprTestDbContext reader = h.Database.NewContext();
        (await reader.ErasureRequests.SingleAsync()).Status.Should().Be(status);
        (await reader.ComplianceAuditLogs.CountAsync()).Should().Be(0);
        User subject = await reader
            .Users.IgnoreQueryFilters()
            .SingleAsync(u => u.Id == SubjectUser);
        subject.IsAnonymized.Should().BeFalse();
    }

    [Theory]
    [InlineData("export", "failed")]
    [InlineData("opt_out", "failed")]
    [InlineData("erasure", "cancelled")]
    public async Task RetryErasureAsync_on_anything_but_a_failed_erasure_is_refused(
        string requestType,
        string status
    )
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;
        await SeedUsersAsync(h.Db);
        Guid requestId = await SeedRequestRowAsync(h.Db, requestType, status);

        Result<ErasureRequestDto> refused = await h.Sut.RetryErasureAsync(requestId);

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("ERASURE_NOT_RETRYABLE");

        await using GdprTestDbContext reader = h.Database.NewContext();
        (await reader.ErasureRequests.SingleAsync()).Status.Should().Be(status);
        User subject = await reader
            .Users.IgnoreQueryFilters()
            .SingleAsync(u => u.Id == SubjectUser);
        subject.IsAnonymized.Should().BeFalse();
    }

    [Fact]
    public async Task RetryErasureAsync_for_an_unknown_request_fails_not_found()
    {
        Harness h = Build();
        using GdprSqliteDatabase _ = h.Database;

        Result<ErasureRequestDto> refused = await h.Sut.RetryErasureAsync(Guid.NewGuid());

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("NOT_FOUND");
    }

    private static async Task<Guid> SeedRequestRowAsync(
        GdprTestDbContext db,
        string requestType,
        string status
    )
    {
        ErasureRequest request = new()
        {
            SubjectUserId = SubjectUser,
            SubjectIdHash = HashOf(SubjectUser),
            RequestType = requestType,
            RequestedBy = "self_service",
            Status = status,
            Scope = "deployment",
            RequestedAt = DateTime.UtcNow,
        };
        db.ErasureRequests.Add(request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    private static void SeedChatMessages(GdprTestDbContext db, Guid userId, int count)
    {
        for (int index = 0; index < count; index++)
        {
            db.ChatMessages.Add(
                new()
                {
                    Id = $"msg-{userId:N}-{index}",
                    BroadcasterId = SubjectChannel,
                    UserId = PlatformIdOf(userId),
                    Username = "seed",
                    DisplayName = "Seed",
                    UserType = "viewer",
                    Message = $"message {index}",
                }
            );
        }
    }

    private static ChannelEvent FollowRow(string id, string platformId, string name) =>
        new()
        {
            Id = id,
            ChannelId = SubjectChannel,
            Type = "channel.follow",
            Data = new JObject
            {
                ["userId"] = platformId,
                ["userDisplayName"] = name,
                ["provider"] = AuthEnums.Platform.Twitch,
            }.ToString(),
        };

    private static void SeedRecords(GdprTestDbContext db, Guid userId, int count)
    {
        for (int index = 0; index < count; index++)
        {
            db.Records.Add(
                new()
                {
                    BroadcasterId = SubjectChannel,
                    RecordType = "redemption",
                    Data = "{}",
                    UserId = PlatformIdOf(userId),
                }
            );
        }
    }
}
