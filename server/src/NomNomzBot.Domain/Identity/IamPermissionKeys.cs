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

namespace NomNomzBot.Domain.Identity;

/// <summary>
/// The closed Plane-C platform-IAM permission vocabulary (roles-permissions.md §C.1) — a DIFFERENT key
/// namespace from the Gate-2 <c>ActionDefinitions</c>. The ASP.NET <c>[Authorize(Policy = "&lt;key&gt;")]</c>
/// policy name IS the <c>IamPermission.Key</c> verbatim (platform-conventions.md §5 role-gate preamble), so
/// the dynamic policy provider discriminates Plane-C policies by membership in this set, and the seeder
/// seeds exactly this catalog. One definition — the provider and the seed can never drift.
/// </summary>
public static class IamPermissionKeys
{
    public const string TenantRead = "tenant:read";
    public const string TenantAccess = "tenant:access";
    public const string TenantSuspend = "tenant:suspend";

    // A message in the platform's name on one streamer's dashboard: speaking for the platform is neither a
    // support visit (tenant:access) nor a lifecycle change (tenant:suspend), so it is its own key.
    public const string TenantNotice = "tenant:notice";
    public const string IamManage = "iam:manage";
    public const string IamPrincipalCreate = "iam:principal:create";
    public const string AuditRead = "audit:read";
    public const string FeatureFlagWrite = "featureflag:write";
    public const string BillingRead = "billing:read";
    public const string BillingWrite = "billing:write";
    public const string BillingRefund = "billing:refund";
    public const string PlatformAnalyticsRead = "platform:analytics:read";

    // GDPR erasure of another subject (Art. 4(7)) — a destructive, irreversible data-deletion action.
    // Distinct from tenant:access (a support-VISIT key): holding tenant:access must NOT let an operator
    // erase a subject's data.
    public const string ComplianceErasure = "compliance:erasure";

    // Widget-gallery moderation (widgets-overlays.md §5c): review/pin community submissions —
    // approving code that renders on other people's overlays, so it is a sensitive platform grant.
    public const string GalleryReview = "gallery:review";

    // IPC dev-mode key registry (stream-admin.md §5.3): a tokenless local-socket hook-in — owner-only
    // (self-host short-circuits AuthorizePlatformAsync to allow; the routes 503 on SaaS regardless).
    public const string SystemIpcManage = "system:ipc:manage";

    // Full act-as impersonation of a registered user (stream-admin support): mints an access-only token
    // carrying the TARGET user's identity + roles so an operator can reproduce a support issue as that
    // user. Highly sensitive — the acting admin surfaces only in the non-authoritative `act` claim.
    public const string UserImpersonate = "user:impersonate";

    // Platform content authoring/propagation (platform-admin.md §4): a platform operator drafting,
    // publishing, or force-publishing versioned system commands/widgets/pipelines/scripts to tenants.
    public const string ContentRead = "content:read";
    public const string ContentAuthor = "content:author";
    public const string ContentPublish = "content:publish";

    // Distinct from ContentPublish per §2.1's guardrail: force overwrites tenant-edited copies, so it is
    // gated separately and is the one publish mode that can destroy tenant work.
    public const string ContentPublishForce = "content:publish:force";

    // Per-tenant quota exception (S-ADMIN-3): set/clear a TenantLimitOverride row. Distinct from
    // tenant:suspend/tenant:access — granting more (or less) headroom is a billing-adjacent lever, not a
    // support visit or a lifecycle change.
    public const string TenantQuotaManage = "tenant:quota:manage";

    // Forces a re-application of pending EF Core migrations from the admin surface (S-ADMIN-3) rather than
    // only at process startup — the operator's recovery lever when a deploy's auto-migration step was
    // skipped or interrupted. Database-wide by nature (one shared schema), audited against the tenant the
    // operator was working when they reached for it.
    public const string TenantRemigrate = "tenant:remigrate";

    // Erases a tenant WHOLE (S-ADMIN-3) — every BroadcasterId-scoped row across the schema, soft-deleted
    // where the entity supports it and hard-deleted where it does not, plus the Channel itself tombstoned
    // to `churned`. Distinct from compliance:erasure, which erases one SUBJECT's personal data across
    // channels (Art. 4(7)) — this erases one CHANNEL's data across subjects. The most destructive tenant
    // operation in the product; always audited, always preview-before-execute.
    public const string TenantErase = "tenant:erase";

    // Cross-tenant support desk (S-ADMIN-7a): find one PERSON across every tenant and read their real state
    // (IAM roles, community + moderation standing, trust/heat, entitlements, platform connections). A READ key
    // — deliberately NOT bundled with user:impersonate, which ACTS as the person: a support agent triaging a
    // ticket needs to see the state, never to become the subject.
    public const string UserSupportView = "user:support:view";

    // Cross-tenant trust & safety desk (S-ADMIN-8a): see the same actor's spam-defence detections across
    // EVERY tenant of this deployment, and review/confirm/overturn the account actions the spam-defence
    // engine took automatically (spam-defense.md §L5, SpamOutcome.DeleteAndEscalate). Distinct from
    // user:support:view (reads one PERSON's state) and from tenant:access (visits one tenant): this key
    // crosses the tenant boundary specifically to correlate abuse and to reverse the platform's own
    // automatic calls, so it is its own grant, always audited against the detection/actor it touches.
    public const string TrustSafetyReview = "trust-safety:review";

    // The network-wide block (S-ADMIN-8b): the most dangerous control in the product — it bans an actor
    // on EVERY tenant of this deployment at once and installs a durable network-wide deny flag every
    // Gate-2 check reads, rather than acting on one tenant. Deliberately kept OUT of every broad system
    // role (including platform-super-admin): a dangerous capability like this belongs to a NAMED operator,
    // never granted wholesale by holding some other role — it is bundled ONLY into its own dedicated
    // system role (<c>platform-network-block</c>), assigned per principal.
    public const string NetworkBlockManage = "network:block:manage";

    // Re-connecting or replacing the shared platform bot (S-BOT-PLATFORM-UI): the one Twitch identity every
    // channel without its own custom bot speaks through. Distinct from a channel's own integration:write
    // (that key only ever reaches the per-channel custom-bot path — EstablishChannelBotAsync — and can never
    // touch this slot). A swap here is platform-wide by nature — it changes what every dependent channel
    // resolves to — so it carries its own key, always audited, always preview-before-execute.
    public const string PlatformBotManage = "platform:bot:manage";

    // Platform defaults (plan item A4): the runtime-editable defaults every channel without its own setting
    // follows — Gate-2 action levels, event-response defaults, built-in reply texts and the TTS voice catalogue.
    // One change moves every non-overridden channel at once, so it is its own audited key.
    public const string PlatformDefaultsManage = "platform:defaults:manage";

    /// <summary>Every seeded Plane-C key (§C.1). The legacy alias <c>iam:audit:read</c> collapses to <c>audit:read</c>.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        TenantRead,
        TenantAccess,
        TenantSuspend,
        TenantNotice,
        IamManage,
        IamPrincipalCreate,
        AuditRead,
        FeatureFlagWrite,
        BillingRead,
        BillingWrite,
        BillingRefund,
        PlatformAnalyticsRead,
        ComplianceErasure,
        GalleryReview,
        SystemIpcManage,
        UserImpersonate,
        ContentRead,
        ContentAuthor,
        ContentPublish,
        ContentPublishForce,
        TenantQuotaManage,
        TenantRemigrate,
        TenantErase,
        UserSupportView,
        TrustSafetyReview,
        NetworkBlockManage,
        PlatformBotManage,
        PlatformDefaultsManage,
    };
}
