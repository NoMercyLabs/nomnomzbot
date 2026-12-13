# Spec: platform, conventions and operations

> Merged on 2026-12-13 from 12 files. Spec index, build order, conventions, structure, deployment, rollout, scaling and stack decisions. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/_INDEX.md` (2026-10-28)
- `design/spec/_BUILD-ORDER.md` (2026-09-30)
- `design/spec/_GAP-AUDIT.md` (2026-07-04)
- `design/spec/_READINESS.md` (2026-09-30)
- `design/spec/platform-conventions.md` (2026-09-30)
- `design/spec/backend-structure.md` (2026-10-28)
- `design/spec/deployment-distribution.md` (2026-11-04)
- `design/spec/rollout-updates.md` (2026-10-28)
- `design/spec/scaling-qos.md` (2026-09-30)
- `design/2026-06-16-stack-and-dependencies.md` (2026-10-28)
- `design/2026-06-17-saas-architecture-flow.md` (2026-09-30)
- `design/2026-06-16-deployment-profile.md` (2026-10-28)

<!-- merged-from: design/spec/_INDEX.md | last change 2026-10-28 -->

# Interface Spec Set — Index & Consistency Gate

Consistency review of all subsystem interface specs in `docs/design/spec/` against each other and the
LOCKED schema `.claude/docs/design/2026-06-16-database-schema.md` (Domains A–R). Every spec binds to the same
conventions (namespace `NomNomzBot.*`, .NET 10 / EF Core 10, `Guid BroadcasterId`, `Result<T>`,
`StatusResponseDto<T>`/`PaginatedResponse<T>`, Newtonsoft app-JSON, deployment-profile DI adapters).

**Scope of this gate:** (1) no dangling type/DTO refs; (2) naming consistency (esp. `BroadcasterId`/`UserId`);
(3) every endpoint has request+response DTOs; (4) every service method is `Result`/`Task`-wrapped per convention;
(5) deployment-profile adapter pairs complete; (6) no two specs define the same interface differently;
(7) every spec's entities map to real locked-schema tables.

---

## Table of contents

`#Iface` = service/adapter interfaces defined or extended. `#PipeActions` = `ICommandAction`/condition blocks.

Per-subsystem endpoint counts are not kept here: the subsystems have shipped, so the live route list is `server/openapi/v1.json` and each spec's §5 table.

**Status/meta docs** (not subsystem specs): `_GAP-AUDIT.md` (authoritative readiness gate; wins over `_READINESS.md`), `_READINESS.md`, `_BUILD-ORDER.md`, `data/spam-seed-corpus.md`.

| Subsystem | Doc | Owns (schema domains) | #Iface | #PipeActions |
|---|---|---|---|---|
| Platform conventions | `platform-conventions.md` | P.11–P.13, Q.3, O.9 (cross-cutting) | 8 | 0 |
| Identity & Auth | `identity-auth.md` | A.1–A.5, E.1–E.4, Q.1 (co-own) | 9 | 0 |
| Roles & Permissions | `roles-permissions.md` | B.1–B.5, C.1–C.5, O.9 | 7 | 2 |
| Twitch Helix | `twitch-helix.md` | (projection over A.2/F.x/E.1) | 6 | 0 |
| Twitch EventSub | `twitch-eventsub.md` | F.4, F.7–F.9, O.1, O.1a, O.4, Q.3 | 6 | 0 |
| Rewards | `rewards.md` | F.5, F.6 | 3 | 2 (`fulfill_redemption`, `refund_redemption`) |
| Analytics | `analytics.md` | M.1–M.4, M.7, M.8 (6 projections) | 3 | 0 |
| Commands & Pipelines | `commands-pipelines.md` | G.2, G.2a, G.3, H.1–H.7, I.1, I.2, M.5 | 13 | ~18 actions + 4 conditions |
| Pipeline Control Flow | pipeline-control-flow.md | H.2 PipelineStep (cols: ParentStepId/BlockKind/BlockConfigJson) | 0 (extends IPipelineEngine) | 3 (run_pipeline, break, continue) + block-kinds |
| Pipeline Tree Model & Editor | `pipeline-tree-and-editor.md` | H.2/H.3 deltas (`PipelineTrigger`, condition tree, `PipelineRunState`); extends pipeline-control-flow | — | `wait_for_event`, `return_value` + block-kinds |
| Quotes | quotes.md | G.5 Quote | 1 | 1 |
| Giveaways | giveaways.md | G.6–G.10 (Giveaway/Entry/Winner/CodePool/Code) | 2 | 3 |
| Engagement Triggers | engagement.md | G.11 EngagementConfig, G.12 ViewerEngagementState | 1 | 0 (3 triggers) |
| Custom Events & Data Sources | custom-events.md | G.13 CustomDataSource | 3 | 0 (custom.<name> trigger) |
| Per-Viewer Data Store | per-viewer-data.md | G.14 ViewerDatum | 1 | 2 (set_viewer_data, adjust_viewer_data) |
| Custom Code (T3) | `custom-code.md` | H.5, H.6, H.7 | 5 | 1 (`run_code`) |
| Chat-message decoration (third-party emotes + enrichment) | `chat-decoration.md` | — (enriches the chat fragment tree; no schema delta) | — | 0 |
| Moderation | `moderation.md` | J.1–J.11, O.8 | 9 | 6 (2 exist + 4 new) |
| Spam &amp; Bot Defense | `spam-defense.md` | extends J.* (6 new entities + `UserTrustScore` delta) | 6 | — |
| Economy | `economy.md` | K.1–K.11, L.1–L.3 | 8 | 5 |
| Live Games | `live-games.md` | K.9a GameSession (+ K.9 GamePlay delta; consumes K.7/K.2/K.3) | 2 (+3 IGameService deltas) | 2 |
| Music & Song Requests | `music-sr.md` | L.4–L.9, E.5, E.6 | 9 | 8 |
| Media Share | media-share.md | L.10 MediaShareConfig, L.11 MediaShareRequest | 1 | 1 (+!media builtin) |
| TTS | `tts.md` | P.1–P.5 (+ P.1a new) | 7 | 1 (`play_tts`) |
| Widgets & Overlays | `widgets-overlays.md` | P.6–P.9 | 4 | 1 (`widget_event`) |
| OBS Control | obs-control.md | P.14 ObsConnection | 4 | 20 (+`obs_event` trigger) |
| VTube Studio Control | vtube-studio.md | P.19 VtsConnection | 3 | 6 (+vts_event trigger) |
| Sound System | sound-system.md | P.18 SoundClip | 2 | 2 (play_sound, stop_sound) |
| Stream Admin + IPC | `stream-admin.md` | F.10, F.11, A.5, C.x, P.12, P.13 | 6 | 1 (`set_stream_metadata`) |
| Platform Admin (content authoring & propagation) | `platform-admin.md` | — (Plane-C admin surface over the seeded platform content; `saas` mode, NoMercy Labs only) | — | 0 |
| Discord | `discord.md` | P.10 (5 tables) | 5 | 1 |
| Supporter Events | supporter-events.md | P.15 SupporterConnection, P.16 SupporterEvent | 3 | 0 (supporter.* triggers) |
| External Automation API | automation-api.md | P.17 AutomationApiToken | 7 | 0 (+ token-scoped data plane: REST + WS stream) |
| Stream Deck Integration | stream-deck.md | (none — reuses P.17) | 1 | 0 (generic device pairing) |
| GDPR & Crypto | `gdpr-crypto.md` | O.5–O.7, O.10, Q.1, Q.2, O.1a | 8 | 0 |
| Monetization & Billing | `monetization-billing.md` | N.1–N.7 | 4 | 1 (`require_tier`) |
| Event Store | `event-store.md` | O.1–O.4, O.1a, Q.3 | 11 | 0 |
| Federation & OIDC | `federation-oidc.md` | D.1–D.3 | 5 | 0 |
| Scaling, Fairness & QoS | `scaling-qos.md` | O (`CommandLogEntry` addition; cross-cutting) | 5 | 0 |
| Webhooks (in/out) | `webhooks.md` | H.8–H.10 (reuses O.1/O.4, H.7) | 8 | 1 (`send_webhook`) |
| Import/Export & Marketplace | marketplace.md | H.11 InstalledBundle | 3 | 0 |
| Code-execution sandbox | `code-execution-sandbox.md` | (security deep-dive over H.5–H.7; no new tables) | 0 (references custom-code) | 0 (`run_code` owned by custom-code) |
| Backend structure (rulebook) | `backend-structure.md` | — (structural: file placement, artifact taxonomy, auto-discovery; no schema) | 0 | 0 |
| Rollout & Updates (rulebook) | `rollout-updates.md` | — (process: rolling deploys, expand-contract migrations, feature-flag staged rollout, drop-a-class extensibility; no schema) | 0 | 0 |
| Frontend (KMP dashboard) | `frontend.md` | — (client layer: KMP+Compose desktop+wasmJs; **consumes** v1 REST + SignalR; owns no schema) | ~9 (client/connection interfaces + hub clients) | 0 |
| Onboarding & Setup | `onboarding-setup.md` | — (setup state machine; `DeploymentProfile.SetupCompletedAt` delta) | 1 | 0 |
| Integration OAuth (Spotify/YouTube) | `integrations-oauth.md` | — (connect flow; no schema — tokens via identity-auth) | 2 | 0 |
| Community & Dashboard | `community-dashboard.md` | — (read-only aggregation; owns no schema) | 2 | 0 |
| Pronoun Provider | `pronouns.md` | A.1 `Users.AltPronounId` (col) | 3 | 0 |
| Broadcaster Live-Ops | `broadcaster-liveops.md` | F.12 `ActivePolls`, F.13 `ActivePredictions` | 2 (+ the granular Helix category sub-clients, twitch-helix §3.4a) | 5 |
| Deployment & Distribution (rulebook) | `deployment-distribution.md` | — (ops: packaging/run, SaaS phasing, wasm hosting, mDNS; no schema) | 0 | 0 |
| Dashboard Chat Client | `chat-client.md` | — (renders/sends; no schema) | 4 (+2 extended) | 0 |
| Developer Platform (typed events, API SDK, multi-file editor, library) | `dev-platform.md` | — (unifying layer over custom-code / sandbox / widgets / automation; no schema) | 3 | 0 |
| Platform Identity (multi-platform connections) | `platform-identity.md` | A.x `UserIdentity`, `PlatformConnection` (D1: one channel, many platform connections) | ~6 | 0 |
| Widget SDK | `widget-sdk.md` | — (client SDK contract for widgets; no schema) | 2 | 0 |
| Stream Deck Plugin | `streamdeck-plugin.md` | (none — reuses P.17 via `stream-deck.md`) | 0 | 0 |
| Music Automation Controls | `music-automation-controls.md` | — (automation-API music ops; reuses L.4–L.9) | 1 | 0 |
| Frontend IA (navigation, shell, role gating) | `frontend-ia.md` | — (client IA; consumes §5 tables) | 0 | 0 |
| Frontend Structure (module layout) | `frontend-structure.md` | — (client layout rulebook) | 0 | 0 |
| Frontend Data Layer (query/cache) | `frontend-data-layer.md` | — (client data layer) | ~4 (client) | 0 |
| Frontend Design System (shadcn port) | `frontend-design-system.md` | — (tokens/components/patterns) | 0 | 0 |
| Design-system Component Catalogue | `frontend-design-system.catalogue.md` | — (closed manifest; linter input) | 0 | 0 |
| Figma Design-System Rules (reference note) | `figma-design-system-rules.md` | — (non-canonical reference; Figma is not a source of truth) | 0 | 0 |

**Conventions (glossary, binding — `../PRODUCT-ALIGNMENT.md`):** **channel** = the tenant (`BroadcasterId`), one channel spanning many **platform connections** (Twitch/Kick/YouTube/X); **broadcaster** = the human owner role; **event response** = "when X do Y" config, an **alert** is only the on-air notification it produces; **widget** = the artifact, **overlay** = the OBS page rendering widgets, **system surface** = a channel-owned non-gallery page; spell **Gate-1 / Gate-2 / Plane-C** exactly so; the bot **types** in chat and **speaks** via TTS.

Counts are nominal (some specs list extended-vs-new interfaces and inline supporting records); they are an
orientation aid, not a contract.

> `frontend.md` is the **client layer**, not a backend subsystem — it consumes the v1 REST API + SignalR hubs and owns no schema domain, so it is **out of scope** for the schema-consistency report below (which gates the backend/rulebook specs against the locked schema). Its own internal consistency is self-contained (stack table §2, the typed-client contract §3, the connection model §6).

---

## Consistency report

Overall: the set is **strongly consistent** — every spec binds the same conventions, every method is
`Result`/`Task`-wrapped, every endpoint table pairs a request + response DTO, every deployment-profile
abstraction names both impls, and **every entity maps to a real locked-schema table** (verified Domain by
Domain). The IDOR / `string→Guid` / fail-open defects are uniformly targeted. Every spec is now
**decision-complete** — no spec carries an open or pending question; the prior open-question gaps were all
resolved into binding decisions (see the resolved-findings table below). The newest spec, `scaling-qos.md`
(SaaS scaling, fairness & QoS), is decision-ready: its §0 decision table (D1–D10) is final and binding, it
reuses the established adapter axis (`DeploymentProfile.Mode`) and the existing `IFairQueue<T>`/`IRunOnceGuard`/
`IEventBus` primitives, and its only schema addition (`CommandLogEntry`, Domain O) sits beside `EventJournal`.
Findings below were the cross-spec seams that needed a deliberate owner call; all are resolved, and trivial
divergences were fixed inline (see "Fixed inline").

> **Status (2026-06-16): all cross-spec/schema seams RESOLVED.** The 6 interface-ownership/aliasing findings
> below (A1–A3, B4, B5, G10) plus the 12 subsystem-readiness owner gaps (`_READINESS.md`) were resolved by
> targeted edits — one canonical owner per seam, every other spec references it. The set is now **fully
> implementable**. The 12 readiness resolutions are summarized after the findings table; all were re-verified
> to resolve against the spec files and the locked schema (`DomainEventBase` `Guid BroadcasterId` in
> platform-conventions §2.0; `EventSubTransportKind` vs `EventSubTransportMode` disambiguated;
> `IEventJournal.AppendAsync` single-owned by event-store; `IOverlayClient.TtsSpeak` in widgets-overlays §7;
> `twitch:diagnostics:read` / `code:script:author` / `eventsub:*` seed rows present;
> `CreatePrincipalAsync`, `BuiltinCommandContext`, `IFederationInboundTranslator` defined; schema
> `EventJournal.Source` carries `federation` and `TtsConfig` carries the BYOK AEAD envelope columns). One
> stale `Origin=shared_chat` leftover in `moderation.md` §3 was corrected inline to `Origin=federation`.

### A. Contradictions — same interface/event defined differently in two specs

1. **`CryptoKey` DEK-lifecycle interface — THREE names, two real shapes. [RESOLVED → owner `gdpr-crypto.md`.]**
   Canonical set: `ISubjectKeyService` (DEK lifecycle incl. `DestroyKeyAsync` crypto-shred), `IFieldCipher` (AES-256-GCM
   + HKDF AEAD), `IKeyVault` (local-AES / envelope-KMS KEK custody), `IKdf`. `identity-auth.md` §3.5 and
   `event-store.md` §3.9/§7/§8 now **reference** these and dropped the divergent `ICryptoKeyService.ShredAsync` /
   `ICryptoShredService` / standalone `IEncryptionService` names; `IIntegrationTokenVault` builds on
   `ISubjectKeyService` + `IFieldCipher` (one AEAD primitive platform-wide). Original finding below.
   `identity-auth.md` §3.5 defines
   **`ICryptoKeyService`** (`GetOrCreateTenantKeyAsync(Guid)`, `GetOrCreateSubjectKeyAsync(string subjectIdHash)`,
   `UnwrapAsync`, `RotateAsync`, **`ShredAsync(cryptoKeyId, erasureRequestId)`**) and registers
   `LocalAesCryptoKeyService`/`KmsEnvelopeCryptoKeyService`. `gdpr-crypto.md` §3.4 defines **`ISubjectKeyService`**
   for the *same* `CryptoKey` + `KeyUsageBinding` ownership (`GetOrCreateSubjectKeyAsync(Guid subjectUserId, string
   subjectIdHash)`, `GetOrCreatePlatformKeyAsync`, `ProtectAsync`/`UnprotectAsync`, `RotateKeyAsync`,
   **`DestroyKeyAsync(cryptoKeyId, erasureRequestId)`**, `ResolveSubjectKeysAsync`) and explicitly says it "owns
   `CryptoKey`". `event-store.md` §3.x references a third name, **`ICryptoShredService`**, plus
   `ICryptoKeyService` (in its §7 table). gdpr-crypto further splits the crypto data-plane into `IFieldCipher` +
   `IKeyVault` + `IKdf`, while identity-auth keeps an extended `IEncryptionService` (AEAD) + `IIntegrationTokenVault`.
   **Conflict:** two specs claim ownership of `CryptoKey` lifecycle with non-matching interface names and
   signatures (`ShredAsync` vs `DestroyKeyAsync`, `GetOrCreateSubjectKeyAsync` arity differs). They cannot both be
   authored. **Action:** pick one owner (gdpr-crypto is the natural home — it owns Q.1/Q.2 and the erasure
   pipeline). Identity-auth should consume that interface (rename `ICryptoKeyService`→`ISubjectKeyService`, map
   `ShredAsync`→`DestroyKeyAsync`) rather than redefine it; event-store should reference the same name (drop the
   third alias `ICryptoShredService`). Decide whether `IIntegrationTokenVault`'s AEAD sits on `IFieldCipher`
   (gdpr) or the extended `IEncryptionService` (identity) — only one AEAD primitive should exist.

2. **Platform IAM authorization — two interfaces, overlapping responsibility. [RESOLVED → owner `roles-permissions.md`.]**
   Canonical: `IPlatformIamService.AuthorizePlatformAsync` (authorizes **and** writes `IamAuditLog` in one call, so no
   decision goes un-audited). `stream-admin.md` §3.2 drops the split public `IIamAuthorizationService` path and routes
   `PlatformAdminController` through `IPlatformIamService`; `IIamAuditWriter` is retained only as the internal sink
   `IPlatformIamService` writes through (not a second public entry point). Original finding below.
   `roles-permissions.md` §3.7
   defines **`IPlatformIamService`** (`AuthorizePlatformAsync(principalId, permissionKey, targetBroadcasterId,
   breakGlass, justification)` — *authorizes AND writes `IamAuditLog`*), with profile adapters
   `PlatformIamService`/`OwnerIsFullIamService`. `stream-admin.md` §3.2 instead defines **`IIamAuthorizationService`**
   (`AuthorizeAsync` — *pure decision, writes no audit*) **plus** a separate **`IIamAuditWriter`**, and routes
   `PlatformAdminController` through them. Both gate Plane-C (`tenant:read`/`tenant:suspend`/`tenant:access`/
   `featureflag:write`/`audit:read`). **Conflict:** same Plane-C gate, two interface designs (combined vs
   split-decision-and-audit). Pick one. (roles-permissions owns Domain C, so its `IPlatformIamService` is the
   natural canonical; stream-admin's split is a reasonable refinement — reconcile to a single pair.)

3. **`IScriptExecutor` — referenced shape ≠ authoritative shape. [RESOLVED → owner `custom-code.md` §3.1.]**
   `platform-conventions.md` §3.9 now cites custom-code's exact signature (`ScriptRuntimeKind Runtime`, `CompileAsync`,
   `ExecuteAsync(request, grant, ct) → Result<ScriptExecutionOutcomeResult>`) and no longer shows a diverging body.
   `CodeExecutorKind` (deployment-profile enum, P.12 — selects the adapter) and `ScriptRuntimeKind` (the adapter's
   self-reported runtime) are intentionally two enums. Original finding below.
   `custom-code.md` §3.1 is the authoritative
   owner: `ScriptRuntimeKind Runtime { get; }`, **`CompileAsync(sourceCode, ct)`** + **`ExecuteAsync(request,
   grant, ct)` → `Result<ScriptExecutionOutcomeResult>`**. `platform-conventions.md` §3.9 (adapter-registry
   reference) shows a *different* surface: **`CodeExecutorKind Kind { get; }`** and `ExecuteAsync(request, ct) →
   Result<ScriptExecutionResult>` (no `CompileAsync`, no `grant`, placeholder types `ScriptExecutionRequest`/
   `ScriptExecutionResult` that custom-code defines differently). platform-conventions self-labels its block
   "referenced surface only; full contract owned by the sandbox subsystem", which softens it — but the property
   name (`Kind` vs `Runtime`) and the placeholder return type still conflict literally. **Action:** make
   platform-conventions §3.9 cite custom-code's exact signature (or just name the interface and stop showing a
   diverging body). Confirm `CodeExecutorKind` (deployment enum, P.12) vs `ScriptRuntimeKind` (custom-code enum)
   are intentionally two enums or unify them.

### B. Schema gaps — spec defines an entity NOT in the locked schema

4. **`TtsApprovalQueueEntry` (tts.md). [RESOLVED → owner `tts.md`; added to LOCKED schema as Domain P **P.1a**.]**
   Tenant-scoped (`BroadcasterId guid`), UUIDv7 PK, status enum (`pending`\|`approved`\|`rejected`\|`expired`),
   requested/decided timestamps, soft-delete. tts.md §1 references the real table (resolved in `tts.md` §2; no
   longer provisional). Original finding below.
   `TtsApprovalQueueEntry` is required by the TTS mod-approval flow but **was**
   **not** in the locked schema's enumerated P.1–P.13 tables — now added as **P.1a** and bound by the spec.

5. **`Channels.SongRequestPageToken` (music-sr.md §3.7). [RESOLVED → owner `music-sr.md`; column added to LOCKED schema A.2.]**
   Added as `SongRequestPageToken string(64) Null Unique` (rotatable, mirrors `OverlayToken`). music-sr.md §3.7
   uses the column (resolved in `music-sr.md` §3.7); the `SongRequestPageTokens` fallback table is dropped.
   Original finding below.
   The public SR-page token **was** assumed but **not** a column on `Channels` (A.2) in the locked schema (which only had `OverlayToken`).

   *(Both gaps are now resolved into binding schema additions in their specs — listed here so the schema owner has
   the full gap history. No other spec invents a table: all remaining specs map 1:1 to locked tables.)*

### C. Naming — `BroadcasterId` / `UserId` / Twitch-id discipline

6. **Clean.** Every spec uses `Guid BroadcasterId` as the tenant key, demotes raw Twitch ids to indexed
   `*TwitchUserId`/`TwitchChannelId` attribute columns, and acknowledges the `ITenantScoped.BroadcasterId`
   `string→Guid` widening as the one load-bearing rebuild. `UserId`/`*UserId` are `Guid` surrogate FKs everywhere.
   One **intentional** nuance, correctly documented: `event-store.md` exposes `Guid? BroadcasterId` (nullable,
   platform-global rows) and deliberately does **not** implement `ITenantScoped` (enforces isolation in the
   service layer instead) — consistent with the schema's "journal/audit tables with nullable `BroadcasterId`".
   Domain-event base `BroadcasterId` staying `string?` (bus serialization key, tenant guid carried as
   `.ToString()` or in explicit `Guid` fields) is uniformly noted across identity-auth, economy, federation,
   moderation, event-store — consistent.

### D. Endpoint request/response DTO completeness

7. **Clean.** Every controller-endpoint row names both a request DTO (or `—` for bodyless GET/DELETE) and a
   `StatusResponseDto<T>`/`PaginatedResponse<T>` response. Webhook/overlay/handshake endpoints that return raw
   `2xx`/`text`/`challenge` to an external caller (Twitch EventSub webhook, Stripe webhook, federation inbound,
   OAuth callbacks) correctly document the non-envelope response — these are deliberate exceptions, not omissions.

### E. Service-method return-type convention

8. **Clean.** Every fallible service method returns `Task<Result>` / `Task<Result<T>>`; pure synchronous
   accessors that cannot fail return the value directly per the stated convention (`IDeploymentProfileService.Current`,
   `ICurrentTenantService.BroadcasterId`, `IFeatureFlagService.IsEnabledAsync→Task<bool>` read-only eval,
   `IEncryptionService.Encrypt`/`IFieldCipher.Encrypt` pure cipher ops returning `Result<T>` non-async,
   `ITwitchRateLimiter.Observe` void). Hub methods and pipeline-action `ExecuteAsync` follow their own
   (`ActionResult`) contracts as specified. No method returns bare `T`/`null` for an expected-failure path.

### F. Deployment-profile adapter-pair completeness

9. **Clean.** Every profile-selected abstraction names both impls: DB provider (Npgsql/Sqlite), `ICacheService`
   (Hybrid L1+L2 / L1), `IEventBus` (`RedisEventBus`/`EventBus`), `IScriptExecutor` (Wasmtime/Jint), token vault
   (`kms_envelope`/`local_aes`), EventSub transport (conduit/WebSocket), `IRateLimiterPartitionStore`
   (Redis/in-memory), `IRunOnceGuard` (Postgres-advisory/no-op), `IPlatformIamService` (DB/owner-is-full),
   `ITenantSequenceAllocator` (Postgres-FOR-UPDATE/SQLite-BEGIN-IMMEDIATE), `ITtsAudioStore`
   (disk/object-store/inline), `IRemoteEventBus` (Redis/WebSocket), `IKeyVault` (Azure-HSM/local-AES-file),
   `IStripeGateway`/billing (`StripeGateway`/`NullBillingGateway`). `IRunOnceGuard` is consistently named as the
   multi-instance guard across timers, moderation sweep, scheduler, metering, replay, federation dispatch.

   **Minor inconsistency (fixed inline):** two specs injected the `DeploymentProfile` **entity** directly
   (`sp.GetRequiredService<DeploymentProfile>().DbProvider`, `deploymentProfile.TokenVault`) where
   platform-conventions §3.3 establishes the runtime accessor as `IDeploymentProfileService.Current` →
   `DeploymentProfileSnapshot` (with enum fields). Realigned (see "Fixed inline").

### G. Cross-spec type references — all resolvable

10. **Clean.** Shared types referenced across specs all resolve to a definition: `Result<T>`/`PagedList<T>`/
    `PaginationParams`/`StatusResponseDto<T>`/`PaginatedResponse<T>` (existing app primitives); `ICommandAction`/
    `PipelineExecutionContext`/`ActionDefinition`/`ActionResult`/`ITemplateEngine` (commands-pipelines, consumed by moderation/economy/music/tts/
    discord/billing/stream-admin/custom-code/widgets actions); `IChatProvider`/`ITwitchHelixClient`/`IEventBus`/
    `ICacheService`/`IUnitOfWork`/`ICurrentTenantService`/`IChannelAccessService`/`IRunOnceGuard` (platform/identity
    primitives); `IScriptExecutor` (custom-code, consumed by commands-pipelines `run_code`); `EventJournal`/
    `EventSubjectKeys`/`TenantSequences`/`CryptoKey`/`ConsentRecords` (consumed by economy/eventsub/federation/gdpr).
    **`ICommandAction` contract — [RESOLVED → owner `commands-pipelines.md` §3.13].** There is ONE contract, in
    `NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`: `string ActionType`, `LocalizedText Category`,
    `LocalizedText Description`, `IReadOnlyList<PipelineActionFieldDescriptor> Fields` (default empty),
    `bool ResolvesOwnTemplates` (default `false`) and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx,
    ActionDefinition action)`. There is no `ActionContext` type. Every action-bearing spec (moderation, economy,
    custom-code, stream-admin, widgets, tts, roles-permissions, billing, discord) targets this contract and carries an
    "owned by commands-pipelines §3.13" reference.

### H. Fixed inline (trivial — already applied to the offending specs)

- **`FeatureFlagChangedEvent` name collision** → `stream-admin.md` §2 renamed its operator-action event to
  **`FeatureFlagAdministeredEvent`** (carries `PrincipalId`) to stop colliding with `platform-conventions.md` §2's
  cache-invalidation `FeatureFlagChangedEvent` (same name + namespace, different members). Admin service now emits
  both (audit + cache-invalidation). §3.2 behavior notes updated to match.
- **`ITenantSequenceService` (platform-conventions §3.6)** → renamed to **`ITenantSequenceAllocator`** and pointed
  at `event-store.md` §3.7 as the authoritative owner (the `Result<long>` + `NextBlockAsync` shape that economy
  and event-store already agree on), superseding the diverging `Task<long>` draft. DI table row updated.
- **`IChannelAccessService` truncated in roles-permissions §3.1** → added the `ResolveOwnChannelAsync` member +
  a note that `platform-conventions.md` §3.2 is the single owner of the full two-method surface (roles-permissions
  had shown only `CanResolveTenantAsync`).
- **`DeploymentProfile` entity injected directly** → `tts.md` §7 and `gdpr-crypto.md` §7 realigned to the
  `IDeploymentProfileService.Current` snapshot accessor with the `DbProviderKind`/`TokenVaultKind` enums
  (platform-conventions §3.3 pattern), instead of resolving the EF entity and string-comparing.

---

### Summary

| # | Finding | Severity | Status |
|---|---|---|---|
| A1 | `CryptoKey` lifecycle: `ICryptoKeyService` vs `ISubjectKeyService` vs `ICryptoShredService` (3 names, 2 shapes, 2 ownership claims) | High | **RESOLVED** — owner **`gdpr-crypto.md`** (`ISubjectKeyService`/`IFieldCipher`/`IKeyVault`/`IKdf`); identity-auth + event-store now reference it (dropped `ICryptoKeyService`/`ICryptoShredService`/standalone `IEncryptionService`) |
| A2 | Plane-C IAM: `IPlatformIamService` vs `IIamAuthorizationService`+`IIamAuditWriter` (overlapping) | High | **RESOLVED** — owner **`roles-permissions.md`** (`IPlatformIamService.AuthorizePlatformAsync`, authorize+audit in one call); stream-admin drops the split public `IIamAuthorizationService`, keeps `IIamAuditWriter` only as IPlatformIamService's internal sink |
| A3 | `IScriptExecutor`: platform-conventions reference shape ≠ custom-code authoritative shape (`Kind`/`Runtime`, return type) | Medium | **RESOLVED** — owner **`custom-code.md`** (`Runtime`/`CompileAsync`/`ExecuteAsync(request, grant, ct)→Result<ScriptExecutionOutcomeResult>`); platform-conventions §3.9 cites it (two enums kept intentionally) |
| B4 | `TtsApprovalQueueEntry` not in locked schema | Medium | **RESOLVED** — owner **`tts.md`**; added to LOCKED schema as **P.1a** (tenant-scoped, soft-delete); tts.md references the real table |
| B5 | `Channels.SongRequestPageToken` not in locked schema | Medium | **RESOLVED** — owner **`music-sr.md`**; `Channels.SongRequestPageToken string(64) Null Unique` added to LOCKED schema (A.2); fallback table dropped |
| G10 | Two live `ICommandAction` contracts; action-bearing specs split across both | Medium | **RESOLVED** — owner **`commands-pipelines.md`** §3.13 (one `ICommandAction`: `ActionType`/`Category`/`Description`/`Fields`/`ResolvesOwnTemplates`/`ExecuteAsync(PipelineExecutionContext, ActionDefinition)`); every action-bearing spec references it |
| — | `FeatureFlagChangedEvent` name collision | Low | **Fixed inline** |
| — | `ITenantSequenceService`/`ITenantSequenceAllocator` name drift | Low | **Fixed inline** |
| — | `IChannelAccessService` truncated surface | Low | **Fixed inline** |
| — | `DeploymentProfile` entity injected vs snapshot accessor | Low | **Fixed inline** |

No dangling DTOs, no missing request/response pairs, no unwrapped return types, no incomplete adapter pairs,
clean `BroadcasterId`/`UserId` naming, and full entity→table mapping. The 6 cross-subsystem
ownership/aliasing seams above (3 interface-ownership picks, 2 schema additions, 1 action-contract
consolidation owned by commands-pipelines) are all **RESOLVED** with one canonical owner each.

### 12 subsystem-readiness owner gaps — RESOLVED (see `_READINESS.md` for full one-liners)

These are the cross-spec/schema gaps from `_READINESS.md` (distinct from the interface-aliasing findings above),
now resolved by targeted edits and re-verified against the spec/schema files:

| # | Subsystem | Resolution (canonical owner) |
|---|---|---|
| 1 | roles-permissions | `CreatePrincipalAsync` added to `IPlatformIamService` (provisioning path for employee/service-account principals). |
| 2 | twitch-helix | `[RequireManagementRole]` dropped; service-body `AuthorizeActionAsync("twitch:diagnostics:read")`; seed row added (`management`, Mod 10). |
| 3 | twitch-eventsub | `EventSubTransportKind` (wire DTO, eventsub) vs `EventSubTransportMode` (profile selector, platform-conventions) kept as two enums, disambiguated. |
| 4 | twitch-eventsub | Journal-append single-owned by event-store `IEventJournal.AppendAsync` + `ITenantSequenceAllocator`; local writer removed; eventsub references it. |
| 5 | commands-pipelines | `BuiltinCommandContext` record defined (§3, line 421); every built-in `ExecuteAsync` binds it. |
| 6 | custom-code | Events inherit canonical `DomainEventBase`; `BroadcasterId` is the base-supplied `Guid`, not redeclared. |
| 7 | custom-code | `code:script:author` seed row re-planed to `management` (Broadcaster 40 / `critical`); owns the seed insertion point. |
| 8 | tts | `IOverlayClient.TtsSpeak(TtsSpeakPayload)` + DTOs added to widgets-overlays §7; tts dispatch consumes them (bot-synthesized audio by `AudioUrl`). |
| 9 | federation-oidc | `EventJournal.Source` enum extended with `federation` in the LOCKED schema (O.1). |
| 10 | federation-oidc | `IFederationInboundTranslator` owns envelope→typed-event mapping (`moderation.ban.shared`→`SharedChatBanIssuedEvent`). |
| 11 | federation-oidc | Inbound federated apply persists `Origin=federation` (distinct from Twitch-native `shared_chat`); moderation §3 leftover fixed inline. |
| 12 | federation-oidc | Active-shared-chat-session precondition declared at `ApplyInboundSharedBanAsync` (enforced there, not by the caller). |

**Verdict: fully implementable.** All originally-reviewed subsystem specs are buildable now, every one decision-complete with no
open or pending questions (`scaling-qos.md`, `webhooks.md`, and `code-execution-sandbox.md` are decision-ready on the same conventions). The 12 resolutions are provisional
(owner asleep) and logged for override-on-wake in `../2026-06-16-decisions-resolved.md`; only gap #7
(re-planing the T3 custom-code action `community`→`management`) changes a security plane and warrants a deliberate
owner confirmation.

---

<!-- merged-from: design/spec/_BUILD-ORDER.md | last change 2026-09-30 -->

# Build Order — the single-fire implementation sequence

Closes gap **X3**. The stack doc deferred cross-subsystem sequencing to "the task board"; this **is** that order. It is the dependency-topological sequence a single autonomous implementation pass follows so a consumer is never built before its owner. Per-spec §14 vertical-slice checklists still govern *within* a subsystem; this governs the order *between* them.

The repo is a clean-slate `master` with the existing tested backend as the working tree (uncommitted). The pass evolves that base toward the specs — it does not start blank.

---

## Per-slice acceptance gate (the "green" bar)

A slice is the smallest end-to-end change (entity + service + data access + test, or one endpoint). Before a slice is committed, **all four** must hold:

1. The slice **compiles**.
2. The slice's **own tests pass** — and they prove behavior (state change, emitted events, side effects), not surface (`spec/backend-structure.md` testing standard).
3. The **whole solution builds** (no downstream break).
4. *(Not enforced: no CI lite-profile boot step exists.)* The **app boots in the CI lite profile** — `self_host_lite` + SQLite + in-memory cache/bus + EventSub-connect disabled + dummy Twitch creds (catches DI/wiring/startup breaks a unit test misses).

CI is **hermetic** — no slice hits live Twitch (twitch-helix §10 fakes/fixtures). Security-critical slices carry mandatory tests: cross-tenant IDOR, tenant query-filter/RLS, AES-GCM AAD non-transplantability, fail-closed authz.

---

## Phases

Phases are ordered; **slices within a phase** may run in parallel where they don't share a contract. A later phase may begin only once the contracts it consumes are green.

### Phase 0 — Scaffolding & structure
- Module-first reorganization of the existing tree per `backend-structure.md` §8 (mechanical, guarded by the existing 327 tests — rename/move, fix namespaces, build+test green). Everything after lands in its final home.
- CI lite boot profile + hermetic Twitch fakes/fixtures (twitch-helix §10) wired so the gate's step 4 is runnable.
- `TimeProvider` registered as the single clock (platform-conventions §3.11); ban direct `UtcNow` (*not enforced: no banned-API analyzer*).
- **Exit:** solution builds module-first, 327 baseline tests green, CI boots the lite profile.

### Phase 1 — Domain + persistence base
- Locked-schema entities, enums, `ITenantScoped` (**`BroadcasterId` string→Guid widen** — load-bearing), canonical `DomainEventBase` (record).
- EF model; **EF10 named query filters** (tenant + soft-delete); Postgres RLS connection interceptor; **incremental migrations in both assemblies (Postgres + SQLite), proven by `scripts/migration-check.ps1`**. Repository + `IUnitOfWork`.
- Seeders + ordering (backend-structure §5.2): ActionDefinitions/IamPermissions/IamRoles/IamRolePermissions, TtsVoice, BillingTier, FeatureFlag.
- **Exit:** migrations apply on both providers; tenant filter + RLS proven by an IDOR/isolation test; seeders run idempotently.

### Phase 2 — Platform foundation (cross-cutting)
- `IDeploymentProfileService` detector + adapter registry; `ICacheService`/`IEventBus`/`IRunOnceGuard`/`IRateLimiterPartitionStore` adapters.
- **`TenantResolutionMiddleware` IDOR fix** + `CurrentTenantService` (Guid).
- **Crypto rebuild** (security): `IFieldCipher` (AES-256-GCM + AAD) over `ISubjectKeyService` (per-subject DEK), OS-vault KEK custody, envelope/crypto-shred — replaces the legacy AES-CBC `EncryptionService`.
- SignalR hubs + auth + audience lanes; problem details, versioning, health, OpenTelemetry.
- **Exit:** the 3 live security defects (IDOR, tenant filter, transplantable crypto) are closed with passing tests; lite + saas adapters both resolve.

### Phase 3 — Identity & authorization
- `AuthService` (Twitch OAuth, **RS256/ES256 JWT**, JWKS), `IScopeGrantService` (progressive scopes + drop detection).
- Roles & permissions: 3 planes / 2 gates — `IActionAuthorizationService` (+ the `[Authorize(Policy=key)]` policy provider), `IRoleResolver`, `IMembershipService`, `ICommunityStandingService`, `IPermitService`, `IPlatformIamService`. Seed catalogue (§7.1) already loaded in Phase 1.
- **Exit:** a gated endpoint returns 200 for an authorized caller and 403 for an under-level one; Gate-2 fails closed on an unknown key; effective-level MAX rule tested.

### Phase 4 — Event store + Twitch ingestion
- Event store: `IEventJournal`, `ITenantSequenceAllocator`, projections (+ `ResetAsync`/replay), `IEventUpcaster` registry, `IJournalPostCommitHook`.
- Twitch Helix client (codegen DTOs, `ITwitchRateLimiter` adaptive limiter, resilience handler); EventSub transport (WS lite / conduit+webhook SaaS) → dispatcher → journal → bus; per-platform chat provider behind `IChatProvider` (Twitch = Helix Send Chat Message; Kick / YouTube / X providers alongside; IRC retired).
- **Exit:** a faked EventSub notification flows source→dedupe→journal→projection→bus; replay rebuilds a projection deterministically.

### Phase 5 — Command & pipeline engine
- Commands, pipelines, conditions, the canonical `ICommandAction`, `ITemplateEngine`, built-ins (`BuiltinCommandContext`), timers, event responses.
- **Exit:** a custom command + an event-response pipeline execute end-to-end on a faked chat message; template variables resolve.

### Phase 6 — Feature subsystems (parallel; each depends on 1–5)
- economy · **rewards (M1)** · moderation · music-sr · tts · widgets-overlays · discord · stream-admin.
- Rewards bridges Phase 4 redemptions → Phase 5 pipelines; economy/music consume it.
- **Exit:** each subsystem's headline flow passes a behavior test (e.g. redemption→pipeline, points debit+ledger+leaderboard atomically, SR fair-queue ordering).

### Phase 7 — Commerce, platform ops & analytics
- monetization-billing · federation-oidc · webhooks · custom-code/sandbox.
- **analytics (M2)** projections (per-viewer profiles, channel daily, moderation projections, usage rollups, HeatScore).
- **rollout-updates (M3)** — feature-flag staged rollout + zero-downtime migration sequencing.
- **Exit:** billing entitlement gates a feature; a sandboxed script runs deny-by-default; analytics projections rebuild from the journal.

### Phase 8 — API surface & integration
- Controllers + hub wiring complete; Scalar docs; end-to-end hermetic integration tests across the gated surface.
- **Exit:** the lite profile serves the full v1 API + public web pages (song-request, overlays, OAuth landing), boots clean, all tests green.

---

## Dependency rules (invariants the order encodes)

- Nothing consumes `IActionAuthorizationService` (Phase 3) before the seed catalogue + gates exist.
- No subsystem writes the journal before event-store (Phase 4) owns `IEventJournal`.
- No feature (Phase 6+) is built before the engine (Phase 5) and auth (Phase 3).
- The crypto + IDOR + tenant-filter fixes (Phase 2) precede anything that stores tokens or reads tenant data.
- Federation (Phase 7) does not start before RS256 signing (Phase 3) lands.

Scope of the pass: **backend + public web pages**, headless-functional on Twitch. The KMP dashboard is out (frontend spec phase). "Working bot" = Phase 8 exit.

---

<!-- merged-from: design/spec/_GAP-AUDIT.md | last change 2026-07-04 -->

# Spec Gap Audit

Every band this audit ever tracked — BLOCKING (B1–B8b), CROSS-CUTTING (X1–X4), MISSING SPECS
(M1–M3), PRODUCT-EDGE & OPS (P1–P7 + management groups A–F), SHOULD-FIX, and MINOR — has been
**verified resolved against the live spec files and codebase**. Resolved entries are removed, not
archived (history lives in git).

**The live open-work list is `../ROADMAP.md`** — new gaps go there, not here.

---

<!-- merged-from: design/spec/_READINESS.md | last change 2026-09-30 -->

# Spec Readiness Report

All subsystem specs are **decision-complete and implementable** — every previously tracked band
(engine blocking gaps, cross-cutting decisions, missing specs, the product-edge & ops band, and
the twelve cross-spec owner decisions) is resolved and verified. Resolved detail is removed, not
archived (history lives in git). **The live open-work list is `../SHORTCOMINGS-EXECUTION-PLAN.md`**;
`_GAP-AUDIT.md` is the authoritative readiness gate and supersedes this table. One row per spec doc
in `_INDEX.md` (regenerated 2026-08-22 against `../PRODUCT-ALIGNMENT.md` D1–D9).

| Spec doc | Ready? |
|---|---|
| `analytics.md` | Ready |
| `automation-api.md` | Ready (D6 expose-all with PII projection, attribute-driven catalog) |
| `backend-structure.md` (rulebook) | Ready |
| `broadcaster-liveops.md` | Ready |
| `chat-client.md` | Ready (multi-platform feed/composer per D1; client render items open in §10) |
| `chat-decoration.md` | Ready |
| `code-execution-sandbox.md` | Ready |
| `commands-pipelines.md` | Ready |
| `community-dashboard.md` | Ready (provider-fanned reads) |
| `custom-code.md` | Ready |
| `custom-events.md` | Ready |
| `deployment-distribution.md` (rulebook) | Ready |
| `dev-platform.md` | Ready (decided 2026-08-22: expose-all with PII projection) |
| `discord.md` | Ready |
| `economy.md` | Ready (one balance per human per channel) |
| `engagement.md` | Ready |
| `event-store.md` | Ready |
| `federation-oidc.md` | Ready |
| `figma-design-system-rules.md` (reference note) | Ready — non-canonical reference |
| `frontend.md` (client) | Ready |
| `frontend-data-layer.md` (client) | Ready |
| `frontend-design-system.md` (client) | Ready |
| `frontend-design-system.catalogue.md` (client) | Ready (catalogue closed; all rows built) |
| `frontend-ia.md` (client) | Ready (42 shipped routes reconciled in §3b; participant rung per D4) |
| `frontend-structure.md` (client) | Ready |
| `gdpr-crypto.md` | Ready |
| `giveaways.md` | Ready |
| `identity-auth.md` | Ready (D2: any platform can be the first login) |
| `integrations-oauth.md` | Ready |
| `live-games.md` | Ready |
| `marketplace.md` | Ready |
| `media-share.md` | Ready |
| `moderation.md` | Ready |
| `monetization-billing.md` | Ready |
| `music-automation-controls.md` | Ready |
| `music-sr.md` | Ready |
| `obs-control.md` | Ready |
| `onboarding-setup.md` | Ready |
| `per-viewer-data.md` | Ready |
| `pipeline-control-flow.md` | Ready |
| `pipeline-tree-and-editor.md` | Ready |
| `platform-admin.md` | Ready |
| `platform-conventions.md` | Ready |
| `platform-identity.md` | Ready (D1: one channel, many `PlatformConnection`s; D3: X is a sibling platform) |
| `pronouns.md` | Ready |
| `quotes.md` | Ready |
| `rewards.md` | Ready |
| `roles-permissions.md` | Ready |
| `rollout-updates.md` (rulebook) | Ready |
| `scaling-qos.md` | Ready |
| `sound-system.md` | Ready |
| `spam-defense.md` | Ready |
| `stream-admin.md` | Ready |
| `stream-deck.md` | Ready |
| `streamdeck-plugin.md` | Ready |
| `supporter-events.md` | Ready |
| `tts.md` | Ready |
| `twitch-eventsub.md` | Ready |
| `twitch-helix.md` | Ready |
| `vtube-studio.md` | Ready |
| `webhooks.md` | Ready |
| `widget-sdk.md` | Ready |
| `widgets-overlays.md` | Ready |

**Verdict: 63 specs — 63 Ready, 0 blocked, 0 needs-owner.**

---

<!-- merged-from: design/spec/platform-conventions.md | last change 2026-09-30 -->

# Platform Conventions — Interface Specification

**Subsystem:** cross-cutting platform conventions. API response envelopes + versioning + RFC 9457 problem details; the rate-limiting adapter; health checks; the four SignalR hubs (Dashboard / Overlay / OBSRelay / Admin) + their auth; the deployment-profile detector + adapter registry (`ICacheService` / `IEventBus` / DB provider / `IScriptExecutor` / token-vault / EventSub transport); and `TenantResolutionMiddleware` + RLS / app-filter tenant isolation.

**Status:** implementable. Code from this directly. Sections 2, 3.2-3.10, 5 and 7 carry an **as-built** note or column where the code differs from the original design (RFC 9457 problem details, MessagePack and the SignalR Redis backplane, `AddDeploymentAdapters`, the RLS interceptor, `IAppSettingsService`, the SaaS adapters and the platform profile/settings routes are not built).

**Binding conventions:** C# namespace `NomNomzBot.*`. .NET 10 / C# 14 / EF Core 10. File-scoped namespaces, `Nullable` enabled, async all the way (never `.Result`/`.Wait()`). `Result<T>` over exceptions/null. Repository + `IUnitOfWork` (no raw `DbContext` in controllers). DI via typed interfaces, no MediatR, no Roslyn. Responses are `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`. **Newtonsoft.Json for app JSON value-converters** ([VC:JSON] columns); `System.Text.Json` stays the wire serializer for controllers/SignalR. Surrogate PKs = `Guid` via `Guid.CreateVersion7()`; Twitch ids are indexed attribute columns; tenant key `BroadcasterId` is `Guid`. Soft-delete (`IsDeleted`/`DeletedAt`) global filter.

> **Load-bearing rebuild this subsystem performs (schema §1.1, §1.2):**
> 1. `ITenantScoped.BroadcasterId` is widened `string` → `Guid` (Domain). Every dependent (`CurrentTenantService`, `TenantStampInterceptor`, the EF filter) widens with it.
> 2. The live IDOR in `TenantResolutionMiddleware` is fixed: today it calls `tenantService.SetTenant(userId)` (sets tenant to the *user* id). It must resolve the caller's **channel** id (`Channels.Id` where `OwnerUserId == userId`) or an explicitly-requested channel the caller is authorized for.
> 3. The no-op `ApplyTenantFilter` (`ModelBuilderExtensions`) is replaced by EF 10 **named query filters** that read `ICurrentTenantService.BroadcasterId` at query time; Postgres adds RLS via a `DbConnectionInterceptor` that `SET`/`RESET app.tenant_id`.
> 4. Every adapter (`ICacheService`, `IEventBus`, DB provider, `IScriptExecutor`, token vault, EventSub transport, rate limiter) is selected by the deployment profile in DI, not hard-wired to Postgres/Redis as today.

---

## 0. Persistence / data-access conventions (cross-cutting default)

These govern **every** subsystem's services and controllers, not just this one. Repository + `IUnitOfWork` over the EF Core `AppDbContext`; named query filters (tenant + soft-delete) and the RLS connection interceptor are configured here (schema §1.2). The transaction-boundary rule below is the platform default that every other spec inherits — individual specs need not restate it, but their multi-write methods are bound by it.

**`IUnitOfWork` is the default transaction boundary.** Any operation that performs **more than one write**, or that requires atomicity across writes, runs inside a single unit of work:

- **Inject `IUnitOfWork` + the typed repositories** the operation touches. Never inject or reach for a raw `DbContext` in a service or controller — the `DbContext` is an infrastructure detail behind the repository/UoW seam.
- **Stage all writes, then commit once: exactly one `CompleteAsync()` per logical operation.** No scattered per-call `SaveChanges`/`CompleteAsync` inside one logical op — the intermediate writes are not yet durable and a later step's failure must be able to undo them.
- **Rollback on failure — all-or-nothing.** If any step fails, the whole unit of work is discarded; partial state is never persisted. Return `Result.Failure(...)`; do not leave a half-applied mutation behind.
- **Single transaction per logical operation**, even when it spans several repositories/entities.

**When it applies.** Multi-entity mutations — the canonical case is *debit currency + write the ledger row + update the leaderboard*, which must commit together or not at all; likewise *create + write index*, *apply event + project read model*, *grant + write audit*, *suspend tenant + emit + audit*. Domain events raised by the operation are dispatched against the **committed** state (after `CompleteAsync`), never before.

**When it doesn't change anything.** Pure reads and trivial single-writes still flow through the same repository / `IUnitOfWork` seam — there is no second access path — they simply resolve to one staged write + one `CompleteAsync`. The rule adds no ceremony for the simple case; it only makes the boundary explicit for the compound case.

**Log-first synergy.** `IUnitOfWork` is the atomic primitive on **both** sides of the log-first flow: the command-store **ingest append** (the inbound command/event is written atomically) and the downstream **apply → projection** step (the event is applied and its read-model projection written) are each their own all-or-nothing unit of work — an apply that updates state but fails to project, or vice-versa, rolls back whole. This is what keeps the command store and its projections from diverging.

---

## 1. Entities (owned by this subsystem)

All defined in the LOCKED schema `2026-06-16-database-schema.md`; **referenced, not redefined**. Conventions from schema §1 apply (UUIDv7 `Id`, `CreatedAt`/`UpdatedAt`, `[VC:enum]`/`[VC:JSON]` portable converters, append-only = `CreatedAt` only).

| Schema ref | Entity | Key fields this subsystem reads/writes |
|---|---|---|
| **P.12** | `DeploymentProfile` `[GLOBAL, single-row]` | `Id guid`; `Mode` (`saas`\|`self_host_lite`\|`self_host_full`); `WasAutoDetected bool`; `DbProvider` (`postgres`\|`sqlite`); `CacheProvider` (`redis`\|`in_memory`); `EventSubTransport` (`websocket`\|`conduit_webhook`); `CodeExecutor` (`wasmtime`\|`jint`); `TokenVault` (`kms_envelope`\|`local_aes`); `ExposureModel` (`managed_edge`\|`opt_in_tunnel`); `RlsEnabled bool`; `DefaultGuidanceLevel` (`novice`\|`expert`); `InstanceId guid Unique` |
| **P.13** | `FeatureFlag` `[GLOBAL]` | `Id guid`; `Key string(100) Unique`; `IsEnabledGlobally bool`; `RolloutPercentage int`; `MinTierId guid FK→BillingTier Null`; `MinTierKey string(20) Null`; `RequiresConsent string(50) Null`; `DeploymentMode string(20) Null` |
| **P.13** | `FeatureFlagOverride` `[tenant]` | `Id guid`; `FeatureFlagId guid FK`; `BroadcasterId guid FK→Channels`; `IsEnabled bool`; `Reason string(255) Null`; `ExpiresAt timestamp Null`. Unique `(FeatureFlagId, BroadcasterId)` |
| **P.11** | `AppSetting` `[global+tenant]` | `Id guid`; `BroadcasterId guid FK→Channels Null` (null = global); `Category string(50)`; `Key string(255)`; `Value text Null` [VC:JSON]; `ValueType` (`string`\|`int`\|`bool`\|`json`\|`secret`); `ConfigSchemaVersion int`; `SecureValueCipher string(4096) Null` [PII-shred]; `IsSecret bool`. Unique `(BroadcasterId, Category, Key)`. **Supersedes the int-keyed `Configuration` entity SystemController currently uses.** |
| **Q.3** | `TenantSequences` `[tenant]` | `Id guid`; `BroadcasterId guid FK→Channels`; `SequenceName string(50)`; `NextValue bigint`; `UpdatedAt`. Unique `(BroadcasterId, SequenceName)` |
| **O.9** | `IamAuditLog` `[APPEND-ONLY]` | `Id bigint`; `PrincipalId guid`; `Permission string(60)`; `TargetBroadcasterId guid Null`; `BreakGlass bool`; `Outcome` (`allowed`\|`denied`); `SourceIpCipher string(255) Null`; `OccurredAt timestamp` — written when a hub/middleware grants or denies a cross-tenant / privileged resolution |

`ITenantScoped` (Domain, `BroadcasterId` now `Guid`) is the marker that drives the global query filter + RLS for every tenant-owned table. Twitch-id columns (`Channels.TwitchChannelId`, `Users.TwitchUserId`, `Channels.OverlayToken`) are indexed attributes used by hub auth, never FKs.

---

## 2. Domain events

### 2.0 `DomainEventBase` — the canonical, authoritative event base (cross-cutting)

Defined here because it is cross-cutting: **every** domain event across **every** subsystem inherits this base. This is the single authoritative definition every event-defining spec references; no other spec redefines it.

```csharp
namespace NomNomzBot.Domain.Platform;   // Domain/Platform/DomainEventBase.cs

public abstract class DomainEventBase : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();
    public DateTimeOffset OccurredAt { get; init; } = TimeProvider.System.GetUtcNow();   // the one tolerated default clock read (§3.11)
    public Guid BroadcasterId { get; init; }                 // Guid, NOT string? — the locked UUIDv7 tenant key; Guid.Empty = platform-level
}
```

`DomainEventBase` is an **abstract class**, not a record. Concrete events are **sealed classes** (`public sealed class XEvent : DomainEventBase`) with `required`/`init` payload members.

- **`BroadcasterId` is `Guid`** — consistent with the locked UUIDv7 surrogate-key decision and the `ITenantScoped.BroadcasterId` `string`→`Guid` widen (schema §1.1). It is **not** `string?`.
- **ALL domain events inherit `DomainEventBase`** and **must NOT redeclare `BroadcasterId`** (nor `EventId` / `OccurredAt`). Subsystem events add only their own payload fields. Platform-level events (no tenant) leave `BroadcasterId` at its default `Guid.Empty`.

New platform events live in `NomNomzBot.Domain/Platform/Events/` (namespace `NomNomzBot.Domain.Platform.Events`) and derive from `DomainEventBase`.

**As-built status:** `DeploymentProfileResolvedEvent` is built as specified below. `FeatureFlagChangedEvent` is built with only `FlagKey` (`BroadcasterId` carries the tenant; `Guid.Empty` = a global change). `AppSettingChangedEvent` and `TenantAccessEvaluatedEvent` are **not built** (no `IAppSettingsService` exists; the tenant-access decision is not raised as a domain event).

```csharp
namespace NomNomzBot.Domain.Platform.Events;

// Raised once at boot after the profile is detected/loaded and the adapter registry is built.
// Inherits DomainEventBase (EventId / BroadcasterId / OccurredAt); BroadcasterId left default (platform-level).
public sealed class DeploymentProfileResolvedEvent : DomainEventBase
{
    public required Guid InstanceId { get; init; }
    public required string Mode { get; init; }               // saas | self_host_lite | self_host_full
    public required bool WasAutoDetected { get; init; }
    public required string DbProvider { get; init; }
    public required string CacheProvider { get; init; }
    public required string EventSubTransport { get; init; }
    public required string CodeExecutor { get; init; }
    public required string TokenVault { get; init; }
    public required string ExposureModel { get; init; }
    public required bool RlsEnabled { get; init; }
}

// Raised when a feature flag's effective state changes for a tenant (override set/cleared/expired)
// or globally (rollout %, global toggle). Consumers invalidate cached evaluations.
// Inherits DomainEventBase; BroadcasterId default (Guid.Empty) = global definition change, set = tenant override.
public sealed class FeatureFlagChangedEvent : DomainEventBase
{
    public required string FlagKey { get; init; }
    public required bool IsEnabledGlobally { get; init; }
    public required int RolloutPercentage { get; init; }
    public bool? TenantOverrideValue { get; init; }
}

// Raised when a global or per-tenant AppSetting is written. Consumers reload cached config.
// Inherits DomainEventBase; BroadcasterId default (Guid.Empty) = global setting.
public sealed class AppSettingChangedEvent : DomainEventBase
{
    public required string Category { get; init; }
    public required string Key { get; init; }
    public required string ValueType { get; init; }
    public required bool IsSecret { get; init; }
}

// Raised when a privileged / cross-tenant tenant resolution is allowed or denied
// (drives the O.9 IamAuditLog append). Outcome mirrors IamAuditLog.Outcome.
// Inherits DomainEventBase; BroadcasterId carries the target tenant.
public sealed class TenantAccessEvaluatedEvent : DomainEventBase
{
    public required Guid ActorUserId { get; init; }
    public required string Outcome { get; init; }            // allowed | denied
    public required bool BreakGlass { get; init; }
}
```

---

## 3. Service interfaces

Paths are module-first, not one flat folder: each interface heading names its own file. Profile-adapter contracts (`IDeploymentProfileService`, `IRateLimiterPartitionStore`, `IRunOnceGuard`) sit in `NomNomzBot.Application/Common/Interfaces/`; their implementations sit in `NomNomzBot.Infrastructure/Platform/Deployment/`. Feature-flag code sits in `Application/Abstractions/Platform/` and `Infrastructure/Platform/`. Async, `Result<T>` where the call can fail in a domain sense (pure lookups return the value directly).

### 3.1 `ICurrentTenantService` — **EXTEND existing** (`Application/Abstractions/Auth/ICurrentTenantService.cs`)

`BroadcasterId` widens `string?` → `Guid?`. `SetTenant` takes a `Guid`.

```csharp
public interface ICurrentTenantService
{
    Guid? BroadcasterId { get; }                 // widened string? -> Guid?
    bool HasTenant { get; }                      // BroadcasterId.HasValue
    void SetTenant(Guid broadcasterId);          // sets the per-scope tenant; idempotent within a scope
    void Clear();                                // drops tenant context (background-service reuse across tenants)
}
```
- `SetTenant` / `Clear` — mutate per-request scope state only; the EF named query filter + RLS interceptor read `BroadcasterId` on the next query. No I/O.

### 3.2 `IChannelAccessService` — **EXTEND existing** (`Application/Identity/Services/IChannelAccessService.cs`; impl `Infrastructure/Identity/ChannelAccessService.cs`)

Ids stay `string` (the JWT `sub` and the tenant key in string form; both are parsed as `Guid` inside the impl). The owner-channel resolver the middleware needs to fix the IDOR is added.

```csharp
public interface IChannelAccessService
{
    // Gate 1 (pure entry): true iff userId parses as a Guid AND channelId names an existing, Active,
    // non-soft-deleted channel. It does NOT check ownership or moderator membership — Gate 2 does that.
    Task<bool> CanResolveTenantAsync(string userId, string channelId, CancellationToken cancellationToken = default);

    // The caller's own tenant: Channels.Id where OwnerUserId == userId and not soft-deleted.
    // Guid.Empty when the user owns no channel (or userId is not a Guid).
    Task<Guid> ResolveOwnChannelAsync(string userId, CancellationToken cancellationToken = default);
}
```
- `CanResolveTenantAsync` — read-only. Entry ≠ permission: it refuses only an unknown, soft-deleted, or non-`Active` (suspended / banned) tenant, so a suspended tenant's whole channel-scoped API goes dark. Every per-action floor is Gate 2 (`IActionAuthorizationService`, §5). It writes no `IamAuditLog` row and raises no event.
- `ResolveOwnChannelAsync` — read-only; returns `Guid.Empty` (not a `Result` failure) when the user owns no channel. That drives the middleware's no-tenant path for fresh accounts.

### 3.3 `IDeploymentProfileService` — **NEW** (`Application/Common/Interfaces/`)

The boot-time detector + the runtime accessor for the resolved profile.

```csharp
public interface IDeploymentProfileService
{
    DeploymentProfileSnapshot Current { get; }        // the immutable resolved profile (set once at boot)

    // Boot path: detects (Docker/Postgres/Redis reachable? -> full; else lite), honoring an explicit
    // App__DeploymentMode override; persists/updates the single-row DeploymentProfile (P.12); returns it.
    // Emits DeploymentProfileResolvedEvent. Idempotent: re-running returns the persisted row unchanged.
    Task<Result<DeploymentProfileSnapshot>> DetectAndPersistAsync(CancellationToken ct = default);
}

public sealed record DeploymentProfileSnapshot(
    Guid InstanceId,
    DeploymentMode Mode,
    bool WasAutoDetected,
    DbProviderKind DbProvider,
    CacheProviderKind CacheProvider,
    EventSubTransportMode EventSubTransport,
    CodeExecutorKind CodeExecutor,
    TokenVaultKind TokenVault,
    ExposureModelKind ExposureModel,
    bool RlsEnabled,
    GuidanceLevel DefaultGuidanceLevel);
```
- `DetectAndPersistAsync` — the **only** writer of `DeploymentProfile` (P.12). Probes infra, resolves every adapter kind, upserts the single row, emits `DeploymentProfileResolvedEvent`. Called once from `Program` before the host runs; the resolved kinds drive §7 DI branching.
- **Host-capabilities probe (first-run sizing).** As part of the same boot detection, the service probes the **host's CPU core count and available memory** (`Environment.ProcessorCount` + the process/cgroup memory limit) and uses them to **size the worker pools / concurrency / resource limits to fit the machine** — this is what lets a self-host install run well on whatever box it lands on (a 2-core NUC vs a 32-core server) without hand-tuning. The probed sizing is applied to the `Scaling:*` knobs (`scaling-qos.md` §9) **unless the operator set an explicit override**, which always wins. The probed values are advisory inputs to sizing, not a persisted `DeploymentProfile` column.
- `Current` — in-memory accessor; throws if read before `DetectAndPersistAsync` completed (fail-closed boot ordering).

Enums (Domain, `NomNomzBot.Domain/Enums/Deployment/`, all `[VC:enum]` when persisted): `DeploymentMode {Saas, SelfHostLite, SelfHostFull}`, `DbProviderKind {Postgres, Sqlite}`, `CacheProviderKind {Redis, InMemory}`, `EventSubTransportMode {WebSocket, ConduitWebhook}`, `CodeExecutorKind {Wasmtime, Jint}`, `TokenVaultKind {KmsEnvelope, LocalAes}`, `ExposureModelKind {ManagedEdge, OptInTunnel}`, `GuidanceLevel {Novice, Expert}`.

> **`DefaultGuidanceLevel` is set by a first-run "Simple vs Advanced" wizard choice — never a silent default.** The first-run setup wizard explicitly asks the operator to pick a guidance level: **Simple** → `Novice`, **Advanced** → `Expert`. This is a deliberate prompt, not an inferred value; the persisted `DeploymentProfile.DefaultGuidanceLevel` is the answer. If the wizard is bypassed/non-interactive, it **falls back to `Novice` (Simple)** — the safe novice default. This deployment value is only the **seed default** for new users; the live per-user value is `UserPreferences.GuidanceLevel` (schema R.2), adjustable anytime.

> **`EventSubTransportMode` selects PROFILE behavior, not the wire transport.** This deployment-profile enum records the per-instance EventSub delivery strategy: `self_host_*` = `WebSocket`, `saas` = `ConduitWebhook`. **As-built:** the registered transport is `WebSocketEventSubTransport` on **every** profile, SaaS included. Conduit mode is **opt-in** — set `EventSub:Conduits:Enabled=true` to register `IEventSubConduitShardCoordinator` (the blue/green handover owner); it is off by default after the first conduit deploy (2026-09-29) left the bot deaf. With it off, the per-owner WebSocket sessions carry everything. A webhook transport (`EventSubWebhookController`) is **not built**. The profile enum value is therefore advisory; it does not switch the transport. It is intentionally distinct from `twitch-eventsub`'s 3-member wire enum `EventSubTransportKind {WebSocket, Conduit, Webhook}`, which describes the actual per-subscription transport on the Twitch API. The two-member profile mode and the three-member wire kind do not collide and are not unified — the profile mode maps to a wire-transport choice (`ConduitWebhook` ⇒ a `Conduit` + `Webhook` wire pair), it is not the same type.

### 3.4 `IFeatureFlagService` — **BUILT, split read / admin** (`Application/Abstractions/Platform/`)

Evaluates `FeatureFlag` (P.13) + `FeatureFlagOverride` against the current tenant/tier/deployment. The read side (`IFeatureFlagService`, impl `Infrastructure/Platform/FeatureFlagService.cs`) is separate from the admin write side (`IFeatureFlagAdminService`, impl `Infrastructure/Platform/FeatureFlagAdminService.cs`).

```csharp
public interface IFeatureFlagService
{
    // Effective on/off for the current tenant. Order: tenant override (unexpired) > global toggle &&
    // rollout-% hash(BroadcasterId,Key) > tier floor (MinTierId) > deployment-mode gate.
    Task<bool> IsEnabledAsync(string flagKey, CancellationToken ct = default);

    // Same, for an explicit tenant (background services that have no ambient ICurrentTenantService).
    Task<bool> IsEnabledForAsync(string flagKey, Guid broadcasterId, CancellationToken ct = default);

    // Full outcome for gating UIs: Exists / Enabled / Reason / RequiredTier (tells "no flag" from "flag off").
    Task<FeatureFlagEvaluation> EvaluateAsync(string flagKey, Guid broadcasterId, CancellationToken ct = default);
}

public interface IFeatureFlagAdminService   // Plane C write surface, driven by FeatureFlagAdminController (§5)
{
    Task<Result<IReadOnlyList<FeatureFlagDto>>> ListAsync(CancellationToken ct = default);
    Task<Result<FeatureFlagDto>> SetFlagAsync(SetFeatureFlagRequest request, Guid? actorUserId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<FeatureFlagOverrideDto>>> ListOverridesAsync(CancellationToken ct = default);
    Task<Result<FeatureFlagOverrideDto>> SetOverrideAsync(string flagKey, Guid broadcasterId, SetFeatureFlagOverrideRequest request, Guid? actorUserId, CancellationToken ct = default);
    Task<Result> RemoveOverrideAsync(string flagKey, Guid broadcasterId, Guid? actorUserId, CancellationToken ct = default);
    Task<Result<FeatureFlagBlastRadiusDto>> PreviewGlobalToggleAsync(string flagKey, CancellationToken ct = default);
}
```
- `IsEnabledAsync` / `IsEnabledForAsync` / `EvaluateAsync` — read-only evaluation; the boolean result is cached via `ICacheService` (key `ff:{key}:{broadcasterId}`, 60 s TTL) and invalidated by `FeatureFlagChangedEvent`. No write. The per-subject consent gate is not evaluated (ambiguous for a channel flag).
- `SetOverrideAsync` — upserts a `FeatureFlagOverride` row for an existing channel, respecting `ExpiresAt`; emits the audit event + `FeatureFlagChangedEvent` (invalidates the cache). An unknown flag or channel is refused, never silently stored.
- `PreviewGlobalToggleAsync` — counts the active channels with no unexpired override that would feel a global flip (consequences visible before commit).

### 3.5 `IAppSettingsService` — **NEW, not built** (supersedes ad-hoc `Configuration` access in `SystemController`)

Typed read/write over `AppSetting` (P.11), global and per-tenant, with secret handling routed to the token vault.

```csharp
public interface IAppSettingsService
{
    Task<Result<T>> GetGlobalAsync<T>(string category, string key, CancellationToken ct = default);
    Task<Result<T>> GetForTenantAsync<T>(string category, string key, CancellationToken ct = default); // current tenant
    Task<Result> SetGlobalAsync(SetAppSettingRequest request, CancellationToken ct = default);
    Task<Result> SetForTenantAsync(SetAppSettingRequest request, CancellationToken ct = default);
    Task<string?> GetSecretAsync(string category, string key, CancellationToken ct = default); // decrypts SecureValueCipher
}
```
- `Get*<T>` — reads `Value`, deserializes by `ValueType` (Newtonsoft.Json for `json`); `Failure("NOT_FOUND")` when absent. Never returns a decrypted secret (use `GetSecretAsync`).
- `Set*` — upsert on the unique key; when `IsSecret`, the plaintext is encrypted into `SecureValueCipher` via the token-vault adapter (never persisted to `Value`); emits `AppSettingChangedEvent`.
- `GetSecretAsync` — decrypts `SecureValueCipher` through the active `TokenVaultKind` adapter; null when unset.

### 3.6 `ITenantSequenceAllocator` — portable per-tenant monotonic counter (schema §1.4, Q.3)

> **Owned by `event-store.md` §3.7** (full contract there: `Task<Result<long>> NextAsync(...)` + `Task<Result<long>> NextBlockAsync(...)`, provider-branched `SELECT … FOR UPDATE` / `BEGIN IMMEDIATE`). `economy.md` §7 also consumes this same interface (`PostgresTenantSequenceAllocator` / `SqliteTenantSequenceAllocator`). Listed here only because the deployment-profile adapter registry selects its provider-branched impl — this subsystem does not author it. Name and shape are the event-store's; the earlier draft's `ITenantSequenceService`/`Task<long>` form is superseded by the `Result<long>` contract.

Serializes per `(BroadcasterId, SequenceName)`; mutates the `TenantSequences` row inside the consuming write's `IUnitOfWork` transaction so the increment and the insert commit atomically (no double-position collision under concurrency).

### 3.7 `IRateLimiterPartitionStore` — **NEW**, profile adapter (`Application/Common/Interfaces/`)

The ASP.NET Core `RateLimiter` policies (§5 host wiring) read the partition counter through this so SaaS is distributed. In-box limiter glue stays in the host; only the counter backing is abstracted.

```csharp
public interface IRateLimiterPartitionStore
{
    // Atomically increments the window counter for partitionKey and reports whether the
    // request is permitted under permitLimit for the given window. Distributed on SaaS.
    Task<RateLimitLease> AcquireAsync(string partitionKey, int permitLimit, TimeSpan window, CancellationToken ct = default);
}

public readonly record struct RateLimitLease(bool IsAcquired, int Remaining, TimeSpan RetryAfter);
```
- `AcquireAsync` — Redis adapter (`RedisRateLimiterPartitionStore`): atomic `INCR`+`EXPIRE` (or a fixed-window Lua script) so a limit holds cluster-wide. In-memory adapter (`InMemoryRateLimiterPartitionStore`): a per-instance fixed-window counter; correct for a single node.
- **As-built:** the store backs service-level throttles (Automation API command + pairing, marketplace). The ASP.NET `RateLimiter` tiers (§7 host wiring) sit directly on the in-box partitioned limiters and do **not** read this store, so on a multi-node deploy those tiers are per-instance.

### 3.8 `IRunOnceGuard` — **NEW**, profile adapter

Gate hosted-service work that must fire once across a multi-node SaaS cluster. No-op on SQLite. **As-built, the guard is selected by the database provider, not the deployment mode** — any Postgres-backed profile can run two overlapping instances (the blue/green deploy topology), so all of them get the advisory-lock guard.

```csharp
public interface IRunOnceGuard
{
    // Tries to acquire a named lease (e.g. "timers:tick", "token-refresh"). Releases on dispose.
    // SQLite: always granted (NoOpRunOnceGuard). Postgres (self_host_full AND saas): pg advisory lock (PostgresRunOnceGuard).
    Task<IAsyncDisposable?> TryAcquireAsync(string resourceName, TimeSpan ttl, CancellationToken ct = default);
}
```
- `TryAcquireAsync` — returns a disposable lease on success, `null` when another instance holds it. Existing `BackgroundService`s (`TimerSchedulerService`, token refresh, stream poll) wrap their tick in this; the guard is a hard prerequisite for any multi-instance SaaS deployment (single-node lite is unaffected — the lease is always granted).

### 3.9 `IScriptExecutor` — **consumed, not redefined** (owner: `custom-code.md` §3.1)

Declared here only because the deployment-profile registry **selects** the adapter; this subsystem registers the impl, it does not author the interface or the execution semantics. The authoritative contract is `custom-code.md` §3.1 — do **not** show a diverging body here:

```csharp
// AUTHORITATIVE: custom-code.md §3.1 (NomNomzBot.Application.Contracts.CustomCode). Reference only.
public interface IScriptExecutor
{
    ScriptRuntimeKind Runtime { get; }   // "jint" | "wasmtime" — diagnostics/health
    Task<Result<ScriptCompilation>> CompileAsync(string sourceCode, CancellationToken cancellationToken = default);
    Task<Result<ScriptExecutionOutcomeResult>> ExecuteAsync(
        ScriptExecutionRequest request, ScriptCapabilityGrant grant, IScriptHostBridge bridge,
        CancellationToken cancellationToken = default);
}
```
- Selected by `DeploymentProfileSnapshot.CodeExecutor`: SaaS = `WasmtimeScriptExecutor` (x86_64-Cranelift only); lite = `JintScriptExecutor`. Behavior/threat-model and the `ScriptCompilation`/`ScriptExecutionRequest`/`ScriptCapabilityGrant`/`ScriptExecutionOutcomeResult` types live in `custom-code.md`.
- **As-built status:** `JintScriptExecutor` is registered on **every** profile (Scoped, in `Infrastructure/CustomCode/Jint/`). `WasmtimeScriptExecutor` is **not built**; `CodeExecutor = Wasmtime` on the SaaS snapshot does not switch the adapter yet.
- **Two distinct enums, intentionally:** `CodeExecutorKind` (this subsystem's deployment-profile enum, P.12 — `{Wasmtime, Jint}`) selects *which adapter to register*; `ScriptRuntimeKind` (custom-code's runtime-identity enum) is what the registered adapter *reports about itself* via `Runtime`. They are not unified; the profile field maps to the executor choice, the interface property reports it.

### 3.10 `ICacheService` / `IEventBus` — **EXTEND existing** (profile adapters)

`ICacheService` and `IEventBus` keep their **current signatures** (no surface change). What changes is the **DI-selected implementation** per §7: in-memory vs Redis (`ICacheService` re-based on `Microsoft.Extensions.Caching.Hybrid`), in-process `EventBus` vs `RedisEventBus`. No interface edit required; listed so the registry wiring is complete.

**As-built status:** `ICacheService` is `DistributedCacheService` (Redis `IDistributedCache`) when the cache provider is Redis **and** a connection string is set, else `MemoryCacheService`; it is **not** re-based on `HybridCache`, so there is no L1+L2 tier. `IEventBus` is the in-process `EventBus` wrapped in `JournalingEventBusDecorator` on **every** profile; `RedisEventBus` is **not built**. Paths: `Application/Abstractions/Caching/ICacheService.cs`, `Domain/Platform/Interfaces/IEventBus.cs`.

### 3.11 Time is read through `TimeProvider` (the single clock)

There is **one** clock for the whole backend: the in-box .NET 10 `System.TimeProvider`. `TimeProvider.System` is registered as a **singleton**; every service / handler / `BackgroundService` that reads the current time injects `TimeProvider` and calls `GetUtcNow()`. This makes timers, cooldowns, TTL sweeps, billing periods, and rate-limit windows deterministically testable.

- **Direct `DateTimeOffset.UtcNow` / `DateTime.UtcNow` / `DateTime.Now` are banned outside the composition root** — they make time un-fakeable. The single tolerated default is `DomainEventBase.OccurredAt`'s initializer (§2.0); publishers needing determinism, and **all tests**, stamp `OccurredAt` from the injected `TimeProvider`.
- **All scheduling / expiry logic computes against the injected `TimeProvider`:** timer next-fire, cooldown `ExpiresAt`, cache/queue TTL, billing `PeriodStart`/`End`, and rate-limit windows. Tests drive these with a controlled/fake clock (`FakeTimeProvider`) — no real-clock waits.
- **Dependency:** `TimeProvider` is in-box BCL — no package (§8).

---

## 4. DTOs / contracts

Records, `Nullable` enabled. As-built, the feature-flag DTOs (`FeatureFlagDto`, `SetFeatureFlagRequest`, `SetFeatureFlagOverrideRequest`, `FeatureFlagOverrideDto`, `FeatureFlagBlastRadiusDto`) live in `NomNomzBot.Application/Abstractions/Platform/FeatureFlagDtos.cs`; the `FeatureFlagStateDto` / `AppSetting*` / `HealthReportDto` shapes below are **not built** as named types (`/health` writes an anonymous JSON object of the same shape). `StatusResponseDto<T>` / `PaginatedResponse<T>` (existing, `Application/DTOs/`) remain the envelopes — **not redefined here**.

```csharp
// --- Deployment profile ---
public sealed record DeploymentProfileDto(
    Guid InstanceId, string Mode, bool WasAutoDetected, string DbProvider, string CacheProvider,
    string EventSubTransport, string CodeExecutor, string TokenVault, string ExposureModel,
    bool RlsEnabled, string DefaultGuidanceLevel);

// --- Feature flags ---
public sealed record FeatureFlagStateDto(
    string Key, string? Description, bool Enabled, bool IsOverridden,
    int RolloutPercentage, string? MinTierKey, string? RequiresConsent, DateTimeOffset? OverrideExpiresAt);

public sealed record SetFeatureFlagOverrideRequest(string FlagKey, bool IsEnabled, string? Reason, DateTimeOffset? ExpiresAt);

// --- App settings ---
public sealed record SetAppSettingRequest(string Category, string Key, string Value, string ValueType, bool IsSecret);
public sealed record AppSettingDto(string Category, string Key, string? Value, string ValueType, bool IsSecret, int ConfigSchemaVersion);

// --- Health (read model surfaced at /health) ---
public sealed record HealthReportDto(string Status, IReadOnlyList<HealthEntryDto> Checks, int TotalDurationMs);
public sealed record HealthEntryDto(string Name, string Status, string? Description, int DurationMs, IReadOnlyList<string> Tags);

// --- Problem details (RFC 9457) emitted by the exception handler; informational shape ---
// type, title, status, detail, instance, traceId — produced by AddProblemDetails(); not a hand-rolled record.
```

---

## 5. Controller endpoints

There is **no `PlatformController`**. Platform-wide feature flags are `FeatureFlagAdminController` (`NomNomzBot.Api/Controllers/V1/`, extends `BaseController`, `[ApiVersion("1.0")]`, `[PlatformPlane]`, `[Authorize(Policy = "featureflag:write")]`, route prefix `api/v{version:apiVersion}/admin/feature-flags`). The `GET /platform/profile` route and the `/platform/settings` GET/PUT routes once listed here are **not built** (no `IAppSettingsService`; the resolved profile is read through the setup/system surface). Health endpoints are minimal-API maps in `Program.cs`. Per-channel feature toggles are a different surface: `FeaturesController` (`/channels/{channelId}/features`, Gate-2 `feature:read` / `feature:write`).

**Wire id format.** Owned ids (channels, users, resources) are stored as UUIDv7 `Guid`s and travel on the wire as 26-char Crockford-base32 **ULID strings**. The single codec is `OwnedIdCodec` (`NomNomzBot.Domain/Platform/OwnedIdCodec.cs`; `Encode(Guid)` / `TryDecode(string)`, which accepts a ULID or a raw Guid). JSON bodies use `UlidGuidJsonConverter` on REST and on the SignalR JSON protocol. Route templates are `{channelId}` **strings** (decoded by the tenant middleware and controllers), and `{x:guid}` route constraints are swapped for `UlidOrGuidRouteConstraint` so a ULID in a `{id:guid}` segment still matches. A free-form resource-reference field (for example a pipeline step's `code_script_id`) is normalised to a canonical Guid at the save boundary. A field that reads such an id with a bare `Guid.TryParse` fails silently on a ULID — always go through `OwnedIdCodec`.

**Role gate.** Gate 1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist and be Active; **entry ≠ permission**, all floors live in Gate 2, so every tenant-scoped action MUST carry a Gate-2 key or a documented exemption). Gate 2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the Gate-2 action-key column before the service call (403 `FORBIDDEN` when below). Plane-C rows = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, …)` (platform IAM, `IamRoleAssignments`/`IamPermissions`, C.x; no community/management role); the ASP.NET `[Authorize(Policy="<key>")]` policy-name **is** the permission key verbatim. The keys are seeded global `ActionDefinition`s (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`.

| Route | Verb | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `/api/v1/admin/feature-flags` | GET | — | `StatusResponseDto<IReadOnlyList<FeatureFlagDto>>` | platform · `featureflag:write` (read tier) |
| `/api/v1/admin/feature-flags` | PUT | `SetFeatureFlagRequest` | `StatusResponseDto<FeatureFlagDto>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/overrides` | GET | — | `StatusResponseDto<IReadOnlyList<FeatureFlagOverrideDto>>` | platform · `featureflag:write` (read tier) |
| `/api/v1/admin/feature-flags/{flagKey}/overrides/{broadcasterId}` | PUT | `SetFeatureFlagOverrideRequest` | `StatusResponseDto<FeatureFlagOverrideDto>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/{flagKey}/overrides/{broadcasterId}` | DELETE | — | `StatusResponseDto<object>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/{flagKey}/blast-radius` | GET | — | `StatusResponseDto<FeatureFlagBlastRadiusDto>` | platform · `featureflag:write` (read tier) |
| `/health` | GET | — | health report JSON (`status`, `checks[]`, `totalDurationMs`) | — (anonymous, existing `Program` map) |
| `/health/live` | GET | — | `{ status }` | — (anonymous, liveness, no deps) |
| `/health/ready` | GET | — | health report JSON (ready-tagged) | — (anonymous, readiness gate; fails as soon as graceful shutdown starts) |
| `/health/version` | GET | — | `{ version }` (informational assembly version, semver/git when stamped) | — (anonymous; lets an operator verify which build is deployed) |

All error paths flow through `BaseController.ResultResponse(...)` → the existing `ErrorCode` → HTTP map (`FORBIDDEN`→403, `NOT_FOUND`→404, `VALIDATION_FAILED`→400, `RATE_LIMITED`→429, …). **Rate limiting is tiered by task type (PRODUCT-ALIGNMENT D11), never one bucket.** `BaseController` defaults to `write-cheap`; `RateLimitReadTierConvention` moves GET/HEAD actions to `read`; a controller that declares its own `[EnableRateLimiting]` (admin, anonymous, auth) keeps its choice. The tier names are the `RateLimitPolicyNames` constants (see §7 host wiring).

---

## 6. Pipeline actions

None. This subsystem owns no `ICommandAction` / `ICommandCondition`. (Pipeline actions are owned by the pipeline-engine subsystem.)

---

## 7. DI registration

Profile-independent registrations augment the existing `AddInfrastructure(...)` (`Infrastructure/DependencyInjection.cs`); profile-dependent ones were specced to move behind a new `AddDeploymentAdapters(IServiceCollection, DeploymentProfileSnapshot)` called from `Program` **after** `IDeploymentProfileService.DetectAndPersistAsync` resolves the profile. **As-built, `AddDeploymentAdapters` does not exist**: the same branching (`DbProviderKind`, `CacheProviderKind`) is inline in `AddInfrastructure(...)` (`NomNomzBot.Infrastructure/DependencyInjection.cs`).

**Profile-independent (always):**

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `ICurrentTenantService` | `CurrentTenantService` | Scoped | BUILT; `BroadcasterId` widened to `Guid?` |
| `IChannelAccessService` | `ChannelAccessService` | Scoped | BUILT; `string` ids, Active-channel entry check, owner-channel resolver added (§3.2) |
| `IDeploymentProfileService` | `DeploymentProfileService` | Singleton | detector + `Current` accessor |
| `IFeatureFlagService` | `FeatureFlagService` | Scoped | BUILT; reads tenant from `ICurrentTenantService`; write side is `IFeatureFlagAdminService` |
| `IAppSettingsService` | `AppSettingsService` | Scoped | NOT BUILT; secret read/write via token-vault adapter |
| `ITenantSequenceAllocator` | `TenantSequenceAllocator` | Scoped | owned by event-store §3.7; shares the request `IUnitOfWork` transaction (registered once, consumed by event-store + economy) |
| `TenantStampInterceptor` | (self) | Scoped | EXISTING; `Guid` widen |
| `TenantRlsConnectionInterceptor` | (self) | Scoped | NOT BUILT; Postgres-only `SET/RESET app.tenant_id` (registered only when `RlsEnabled`). Postgres isolation today is the app-level named query filter. |
| `TenantResolutionMiddleware` | (self) | per-request | BUILT; IDOR fix; `NomNomzBot.Api/Middleware/` |

**Profile-dependent adapters (selected by `DeploymentProfileSnapshot`):**

| Interface | `saas` impl | `self_host_*` impl | Lifetime | Switch field | As-built status |
|---|---|---|---|---|---|
| `AppDbContext` provider | `UseNpgsql` (+ RLS interceptor) | `UseSqlite` | Scoped (DbContext) | `DbProvider` | BUILT for Npgsql and SQLite (two migration assemblies); the RLS interceptor is NOT BUILT |
| `ICacheService` | `HybridCacheService` (L1+Redis L2) | `HybridCacheService` (L1 only) | Singleton | `CacheProvider` | PARTIAL: `DistributedCacheService` (Redis) / `MemoryCacheService`; no `HybridCache` |
| `IEventBus` | `RedisEventBus` | `EventBus` (in-process) | Singleton | `CacheProvider` | PARTIAL: in-process `EventBus` + `JournalingEventBusDecorator` on every profile; `RedisEventBus` NOT BUILT |
| `IScriptExecutor` | `WasmtimeScriptExecutor` | `JintScriptExecutor` | Singleton | `CodeExecutor` | PARTIAL: `JintScriptExecutor` (Scoped) on every profile; Wasmtime NOT BUILT |
| token-vault | `kms_envelope` (Azure Key Vault) | `local_aes` (file keystore) | Singleton | `TokenVault` | PARTIAL: `IKeyVault` → `OsSecureStoreKeyVault` (`local_aes`) on every profile; KMS envelope NOT BUILT |
| EventSub transport | conduit+webhook | `ClientWebSocket` | Singleton/Hosted | `EventSubTransport` | PARTIAL: `WebSocketEventSubTransport` on every profile; conduit mode opt-in via `EventSub:Conduits:Enabled`; webhook NOT BUILT |
| `IRateLimiterPartitionStore` | `RedisRateLimiterPartitionStore` | `InMemoryRateLimiterPartitionStore` | Singleton | `CacheProvider` | BUILT; consumed by Automation API + marketplace, not by the ASP.NET tiers |
| `IRunOnceGuard` | `PostgresRunOnceGuard` | `NoOpRunOnceGuard` | Singleton | `Mode` | BUILT, but switched by `DbProvider` (Postgres → advisory lock, SQLite → no-op) |

> `IScriptExecutor` is specced **Singleton** (not Scoped; as-built it is registered Scoped): the executor pools/pre-instantiates its runtime engines
> (one hardened Wasmtime `Engine`/`Config` + module cache; the Jint `JintEngineFactory`) and reuses them across
> calls — per-execution state lives in the fresh Wasmtime `Store` / grant, not the executor. Owner spec:
> `custom-code.md` §7 / `code-execution-sandbox.md` §11.1.

**Host wiring (`Program.cs`) — as-built status:**
- **Exception handling — NOT BUILT as specced.** RFC 9457 `AddProblemDetails()` + `IExceptionHandler` + `UseExceptionHandler()` is not wired. `GlobalExceptionMiddleware` (`Api/Middleware/`) stays; failures return the `{ status, message }` `StatusResponseDto` envelope with a `traceId`. Problem-details JSON is not emitted.
- `AddApiVersioning(...).AddMvc()` is built; `.AddApiExplorer(...)` is **not** (OpenAPI is `AddOpenApi` + Scalar, exposed in Development or when `Api:ExposeDocs=true`).
- **Rate limiting — D11 tiers.** `AddRateLimiter(options => options.AddNomNomzRateLimitPolicies())` registers one named policy per tier, named by `RateLimitPolicyNames`: `read`, `write-cheap`, `write-expensive`, `auth`, `device-poll`, `anonymous`, `admin` — plus `security-sensitive` (`SecuritySensitiveRateLimitPolicy`). Each tier's permit limit, window and partition key live in its own `*RateLimitPolicy` class under `Api/RateLimiting/`; this spec does not restate the numbers. Partitioning: `read` / `write-cheap` per user (IP fallback), `write-expensive` per channel, `auth` / `device-poll` / `anonymous` per IP, `admin` per principal. Every 429 carries `Retry-After`. The tiers use the in-box partitioned limiter, not `IRateLimiterPartitionStore` (§3.7).
- Health: `AddNpgSql` only when the resolved DB provider is Postgres, else `AddDbContextCheck<AppDbContext>` (SQLite); the Redis check only on the Redis profile (a healthy "in-memory" stub when no connection string is set). Tags `db`/`cache`/`ready` preserved. Also registered: `pending-migrations` (`ready`), `eventsub` (informational, not a serving prerequisite), an EventSub handover-readiness check, and a `shutdown` check (`ready`) that fails `/health/ready` the moment graceful shutdown starts while `/health/live` stays healthy (blue/green drain).
- **SignalR — MessagePack and backplane NOT BUILT.** `AddSignalR(...)` uses the **JSON** protocol with `UlidGuidJsonConverter`; there is no `AddMessagePackProtocol()` and no `AddStackExchangeRedis()` backplane, so hub fan-out is per instance. Hubs are mapped with `AllowStatefulReconnects = true`.
- **Middleware order (as-built, `Program.cs`):** `UseForwardedHeaders` → `GlobalExceptionMiddleware` → `RequestLoggingMiddleware` → baseline security-header lambda → `SecurityHeadersMiddleware` → OpenAPI/Scalar (Development or `Api:ExposeDocs`) → `UseHttpsRedirection` (non-Production only) → `UseResponseCompression` → `UseStaticFiles` (dashboard bundle) → `UseCors` → `UseRateLimiter` → `UseAuthentication` → **`TenantResolutionMiddleware`** → `UseAuthorization` → `MapControllers` → hubs → `UseWebSockets` + automation stream → health maps → SPA fallback. Tenant resolution sits **between** authentication and authorization on purpose: it needs the authenticated principal, and the Gate-2 `[RequireAction]` policies read the resolved tenant. Placing it after `UseAuthorization` made every channel-scoped action check tenant-less (an unconditional 403).

**SignalR hub registration + auth (existing maps in `Program`, behavior locked here):**

| Hub | Path | Auth | Tenant binding |
|---|---|---|---|
| `DashboardHub` | `/hubs/dashboard` | `[Authorize]` (user JWT via `?access_token=`) | `JoinChannel(Guid)` validates via `IChannelAccessService.CanResolveTenantAsync` before group-add (fixes today's unchecked join); group `channel-{broadcasterId}` |
| `OverlayHub` | `/hubs/overlay` | per-channel **OverlayToken** (query `?token=`), validated once at connect against `Channels.OverlayToken`; **not** the user JWT | `Context.Items["BroadcasterId"] = Channels.Id`; group `widget-{broadcasterId}-{widgetId}` |
| `OBSRelayHub` | `/hubs/obs` | `[Authorize]` | resolves to the caller's **own channel** (`ResolveOwnChannelAsync`), not the raw `userId` (fixes today's `obs-{userId}` group) |
| `AdminHub` | `/hubs/admin` | `[Authorize]` + Plane C role (replaces `[Authorize(Roles="admin")]` with an IAM policy `iam:manage`) | platform-wide; no tenant group |

Token scrubbing: `access_token` / overlay `token` are stripped from logs (`RequestLoggingMiddleware` + SignalR). `WithStatefulReconnect` + fresh-token-on-reconnect for overlay sockets.

**Private & role-scoped lanes (DashboardHub).** Channel groups give tenant isolation; they do **not** separate per-user or mod-only traffic. So a `DashboardHub` connection joins up to three lanes, and every realtime event is emitted to the **narrowest** one it is allowed to use:

- `user-{userId}` — joined on connect. **Private to one person** (e.g. "your data export is ready", a personal alert). `Clients.Group($"user-{userId}")`.
- `channel-{broadcasterId}` — joined on `JoinChannel` after `CanResolveTenantAsync`. **Channel-wide, non-sensitive** feed (chat, stats, public alerts).
- `channel-{broadcasterId}:mods` — joined **only** when the caller's resolved effective `ManagementRole ≥ Moderator` for that channel (`IActionAuthorizationService`/`IRoleResolver`). **Mod-only** events: moderation queue, viewer reports, AutoMod held-message queue — anything carrying viewer PII or moderation context. A delegated analytics-only viewer is not in this group and never receives it.

**Audience routing.** Every realtime event declares an `Audience` (`Public` | `Channel` | `Mods` | `User`); its **hub broadcaster** (`Api/Hubs/Broadcasters`, per `backend-structure.md`) emits to exactly that lane — **never `Clients.All`, never broader than the audience**. PII-bearing events MUST be `Mods` or `User`; `Public` is overlay-only (`OverlayHub`, no PII). The broadcaster fails closed: an event with no declared audience is not sent.

```csharp
public enum RealtimeAudience { Public, Channel, Mods, User }

// A hub broadcaster routes by the event's declared audience — never wider.
public interface IRealtimeEnvelope
{
    RealtimeAudience Audience { get; }
    Guid BroadcasterId { get; }   // the channel lane
    Guid? UserId { get; }         // required when Audience == User
}
```

---

## 8. Dependencies (from the stack doc)

- **Microsoft.AspNetCore.*** (in-box .NET 10): controllers, CORS, **RateLimiting**, **HealthChecks**, **ProblemDetails**, host. 2nd-party.
- **Asp.Versioning.Mvc + .Mvc.ApiExplorer** 10.0.0 — versioning + per-version OpenAPI groups.
- **Microsoft.AspNetCore.OpenApi** 10.0.9 + **Scalar.AspNetCore** 2.14.14 (dev UI) — API docs.
- **Microsoft.AspNetCore.SignalR** (JSON protocol as-built). **.Protocols.MessagePack** and **.StackExchangeRedis** (SaaS backplane) are specced but **not built** — not referenced.
- **Microsoft.Extensions.Caching.Hybrid** 10.7.0 (`ICacheService` L1/L1+L2) + **Microsoft.Extensions.Caching.StackExchangeRedis** 10.0.8 (SaaS L2).
- **StackExchange.Redis** 2.13.17 (pinned) — `RedisEventBus`, `RedisRateLimiterPartitionStore`, SignalR backplane, run-once.
- **Microsoft.EntityFrameworkCore** 10.0.9 — **named query filters** (tenant + soft-delete); **Npgsql.EntityFrameworkCore.PostgreSQL** 10.0.2 (Postgres + RLS) / **Microsoft.EntityFrameworkCore.Sqlite** 10.0.9 (lite); **SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3**.
- **DistributedLock.Postgres** 1.3.1 (SaaS `IRunOnceGuard`; or ~20 LOC `pg_try_advisory_lock`).
- **Newtonsoft.Json** — `[VC:JSON]` value-converter serialization (per binding conventions); `System.Text.Json` stays the controller/SignalR wire serializer.
- **System.Threading.RateLimiter** (in-box) — partitioned limiter the host policies sit on.
- **System.TimeProvider** (in-box BCL, no package) — the single clock (§3.11); `TimeProvider.System` singleton, `GetUtcNow()` everywhere; `FakeTimeProvider` in tests.
- **OpenTelemetry** (`ILogger` + `[LoggerMessage]` + OTLP) — replaces Serilog; `tenant_id` low-cardinality scope, no PII/token logging.
- `IScriptExecutor` adapters pull **Wasmtime** 44.0.0 (SaaS) / **Jint** 4.9.2 (lite) — registered here, authored by the sandbox subsystem.

---

## 9. Decisions (resolved)

This subsystem fixes five live defects, all specified above: the IDOR in `TenantResolutionMiddleware`, the no-op tenant query filter, the `string`→`Guid` `BroadcasterId` widen, the hard-wired Postgres/Redis adapters, and the unchecked `DashboardHub.JoinChannel`.

The ten cross-cutting design decisions are settled as follows:

- **Rate limiting is tiered by task type (D11).** The host policies are the `RateLimitPolicyNames` tiers on the in-box partitioned limiter (§7). `IRateLimiterPartitionStore` (§3.7) is a profile adapter — Redis-backed and cluster-wide on the Redis profile, in-memory per-instance on lite — used by service-level throttles, not by those tiers.
- **`IRunOnceGuard` (§3.8) is the cluster-singleton primitive.** It is a hard prerequisite for any multi-instance deployment. It is a no-op on SQLite (the lease is always granted) and the advisory-lock guard on every Postgres-backed profile.
- **Lite logging is console-only.** OpenTelemetry (`ILogger` + `[LoggerMessage]` + OTLP) is the logging stack; lite emits to console, SaaS exports OTLP. No Serilog.
- **DataProtection uses the EF Core key ring on `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` ≥ 10.0.7**, persisting keys to the database so all instances share one ring.
- **Tenant isolation is RLS + named query filter on Postgres, app-filter-only on SQLite.** `RlsEnabled` (P.12) is true only for the Postgres profile; the `TenantRlsConnectionInterceptor` is registered solely then.
- **Secrets route through the token-vault adapter** selected by `TokenVaultKind`: KMS envelope (Azure Key Vault) on SaaS, local AES file keystore on lite. Plaintext never lands in `AppSetting.Value`.
- **EventSub transport is `ClientWebSocket` on every profile.** Conduit mode is opt-in (`EventSub:Conduits:Enabled`, off by default); a webhook transport is not built (§3.3, §7).
- **The Redis health check is conditional on `CacheProvider == Redis`** — present on the Redis profile, absent on lite. The SignalR backplane is specced the same way but **not built**.
- **The script executor is profile-selected and Singleton:** Wasmtime on SaaS, Jint on lite (§3.9, §7).
- **The deployment profile is auto-detected once at boot** by `IDeploymentProfileService.DetectAndPersistAsync`, honoring an explicit `App__DeploymentMode` override, and is immutable for the process lifetime (§3.3).
- **Host capabilities are probed at setup and drive first-run sizing.** On first run `DetectAndPersistAsync` probes CPU cores + available memory and sizes the worker pools / concurrency / resource limits (`Scaling:*`, `scaling-qos.md` §9) to fit the host — especially for self-host on arbitrary hardware — always yielding to an explicit operator override (§3.3).
- **Setup guidance level is a first-run "Simple vs Advanced" wizard choice, never a silent default.** Simple → `Novice`, Advanced → `Expert`; the answer is persisted as `DeploymentProfile.DefaultGuidanceLevel` (the per-user seed default), falling back to `Novice` (Simple) only when the wizard is bypassed (§3.3).

- **SQLite Guid comparison is case-insensitive by collation — raw SQL must say `COLLATE BINARY` to opt out.** `Microsoft.Data.Sqlite` binds and stores a `Guid` as UPPERCASE hyphenated text, and SQLite text comparison is case-sensitive, so a row holding a non-canonical Guid was invisible to every query that compared it. It bit three times: an `UPDATE ... WHERE Id` matching 0 rows (`DbUpdateConcurrencyException`), `DefaultCommandsSeeder` crashing self-host boot with `FOREIGN KEY constraint failed`, and — the real blast radius — the global tenant query filter silently dropping such a row from every tenant-scoped query. The fix is `NOCASE` collation on every Guid column, applied only when `Database.IsSqlite()` (`ProviderCompatibilityExtensions`, SQLite migration `AddGuidNocaseCollationSqlite`); Postgres uses native `uuid` and is untouched. It folds letter case only, so tenant isolation is not weakened. **The trap:** any raw SQL that depends on case-sensitive Guid comparison must now write `COLLATE BINARY` explicitly — the seeder's own `Id <> upper(Id)` self-heal check silently stopped matching until it was given that override.

**Dependency, not a caveat:** the HS256→RS256/ES256 signing migration is a prerequisite for federation across instances. This subsystem's hub/middleware auth works on either signing scheme and does not block on that migration — federation does.

---

<!-- merged-from: design/spec/backend-structure.md | last change 2026-10-28 -->

# Backend Structure — the placement rulebook

**Area:** where every backend artifact lives, how it is discovered, and the line between the protected engine and editable content. There is exactly **one** home for each thing — never "it could also go here." This is the rulebook the cleanup fleet and every contributor follow.

**Applies to:** `server/src` (the five .NET projects: the four layers plus `NomNomzBot.Migrations.Sqlite`). Frontend layout is owned by `frontend-structure.md`.

**Conventions:** file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; one public type per file; **namespace == folder path**; PolyForm Noncommercial license header on every file. Namespace root is `NomNomzBot.*` everywhere.

---

## 0. Decisions (binding)

- **D1 — Project = layer.** `Domain ← Application ← Infrastructure ← Api`; dependencies point **inward only**. Domain references nothing outward.
- **D2 — Module-first inside every layer.** Organize by domain module — `<Module>/<ArtifactType>/` — never by provenance. **Banned folder names:** `General`, `Application` (as a folder under Infrastructure), `Misc`, `Helpers`, `Utils`, `Common` dumping-grounds, `Stubs`, `Generated`.
- **D3 — Closed artifact taxonomy (§2).** Every file is one of the listed artifact types; each type has exactly one folder pattern and one base type/marker. Learn the table once → you always know where a thing goes and where to find it.
- **D4 — Engine vs feature, by location.** `Infrastructure/Platform/` is the engine (internal, rarely changes); the named domain modules are user-facing. The split is legible from the path — **no markers, no annotations, no separate assembly**.
- **D5 — Auto-discovery.** Every pluggable artifact self-registers by **assembly scan** at startup. No manual DI list, no `switch`, no hand-maintained registry.
- **D6 — Content is data.** Shipped-but-editable defaults (built-in commands, event responses, platform-content templates, first-party widgets, reference catalogues) live in `Infrastructure/Content/` as `ISeeder` definitions, never hard-coded in the engine.
- **D7 — One pipeline.** Pipeline **contracts** in `Application/Abstractions/Pipeline/`; the **single** `PipelineEngine` and **every** concrete action in Infrastructure. The current duplicate engine + two-layer action split is deleted.
- **D8 — Scaffolds, not Roslyn.** `dotnet new` templates (one per artifact type) drop a new file in its correct home with header + base type pre-filled.

---

## 1. The five projects

| Project | Holds | Depends on |
|---|---|---|
| `NomNomzBot.Domain` | Entities, value objects, domain events, enums, domain-owned interfaces. No external references. | — |
| `NomNomzBot.Application` | Service interfaces, DTOs, abstraction contracts (pipeline, eventing). Use-case orchestration. | Domain |
| `NomNomzBot.Infrastructure` | Engine (`Platform/`) + feature module implementations + `Content/`. EF, Twitch, transports, jobs, projections. | Application, Domain |
| `NomNomzBot.Api` | Controllers, hubs, middleware, request/response contracts. | Infrastructure, Application, Migrations.Sqlite |
| `NomNomzBot.Migrations.Sqlite` | The **SQLite** EF migration set (`self_host_lite`): `Migrations/` + `SqliteDesignTimeDbContextFactory`. It is a separate assembly so the Postgres set and the SQLite set never share a snapshot. | Infrastructure |

**Two migration sets, always both.** The PostgreSQL set lives in `Infrastructure/Platform/Persistence/Migrations/`; the SQLite set lives in `NomNomzBot.Migrations.Sqlite/Migrations/`. Every model change lands in **both** — a SQLite-only migration passes local tests and breaks `self_host_full`/`saas`. Prove it with `scripts/migration-check.ps1`; the rule and the exact `dotnet ef` commands are in `.claude/docs/reference/backend-architecture.md` (*Migrations (two sets)*), and `PendingModelChangesGuardTests` guards the Postgres set.

---

## 2. The artifact taxonomy

Every `.cs` file is one of these. `Folder` is relative to its project; `<Module>` is a domain module from §3.

| Artifact | Layer | Folder | Base type / marker | Auto-discovered |
|---|---|---|---|---|
| Entity | Domain | `<Module>/Entities/` | `BaseEntity` | no (EF maps) |
| Value object | Domain | `<Module>/ValueObjects/` | `readonly record struct` | no |
| Enum | Domain | `<Module>/Enums/` | `enum` | no |
| Domain event | Domain | `<Module>/Events/` | `DomainEventBase` | via bus |
| Domain interface | Domain | `<Module>/Interfaces/` | `I…` (repo/abstraction the domain owns) | no |
| Service interface | Application | `<Module>/Services/` | `I<X>Service` | no |
| DTO | Application | `<Module>/Dtos/` | `record` | no |
| Abstraction contract | Application | `Abstractions/<area>/` | interface (e.g. `ICommandAction`) | no |
| Service impl | Infrastructure | `<Module>/` | `: I<X>Service` | **yes** (by interface) |
| Repository | Infrastructure | `<Module>/Persistence/` | `: I<X>Repository` | **yes** |
| EF configuration | Infrastructure | `<Module>/Persistence/` | `IEntityTypeConfiguration<T>` | **yes** (scan) |
| Bot command | Infrastructure | `<Module>/Commands/` | `IBotCommand` | **yes** |
| Pipeline action | Infrastructure | `<Module>/PipelineActions/` (core → `Platform/Pipeline/CoreActions/`) | `ICommandAction` | **yes** |
| Condition evaluator | Infrastructure | `<Module>/Conditions/` (core → `Platform/Pipeline/`) | `IConditionEvaluator` | **yes** |
| Event handler | Infrastructure | `<Module>/EventHandlers/` | `IDomainEventHandler<T>` | **yes** |
| Background job | Infrastructure | `<Module>/Jobs/` | `IJob` / `IHostedService` | **yes** |
| Projection | Infrastructure | `<Module>/Projections/` | `IProjection` | **yes** |
| Seeder / content pack | Infrastructure | `Content/<Module>/` | `ISeeder` | **yes** |
| Migration (PostgreSQL) | Infrastructure | `Platform/Persistence/Migrations/` | EF migration | no |
| Migration (SQLite) | Migrations.Sqlite | `Migrations/` | EF migration | no |
| Controller | Api | `Controllers/V1/` (grouped by module) | `ControllerBase` | MVC |
| Hub | Api | `Hubs/` | `Hub` | no |
| Hub broadcaster | Api | `Hubs/Broadcasters/` | `IDomainEventHandler<T>` (transport) | **yes** |
| Middleware | Api | `Middleware/` | `IMiddleware` | pipeline order |

> A **domain event handler** (reacts to a fact, in Infrastructure) is distinct from a **hub broadcaster** (pushes a fact to SignalR clients, in Api). Both subscribe to events; they live in different layers because one is logic and one is transport.

> **The cache-invalidation broadcaster (frontend-cache coherence).** One canonical hub broadcaster, `CacheInvalidationBroadcaster` (`Api/Hubs/Broadcasters/`), subscribes to mutation / projection-completed domain events and pushes `Invalidate{ key: string[], exact: bool }` to the affected channel's `DashboardHub` group. The `key` is the **frontend `QueryKey` vocabulary** — controller-route-aligned (`["commands","list",channelId]`, …), the same keys the dashboard's `<x>Keys` factories produce — so the client invalidates exactly the cache entry that changed (the consuming `QueryInvalidationBridge` is `frontend-data-layer.md` §8). It owns no domain logic; a cross-cutting test asserts the emitted keys and the client's `<x>Keys` agree. This is the one broadcaster with a cross-module contract — the rest are per-module.

---

## 3. Module map

**Modules (user-facing):** `Chat` · `Commands` · `Rewards` · `Music` · `Economy` · `Moderation` · `Analytics` · `Tts` · `Discord` · `Widgets` · `Stream` · `Integrations` · `Identity` · `Community` · `Dashboard`.
**Engine (internal):** `Platform`.
> `Community` and `Dashboard` are thin **read-only aggregator** modules — they own no schema or events; each is a typed service layer (`ICommunityService` / `IDashboardService`) over read models owned by other modules (see `community-dashboard.md`).

Every module repeats the same shape across layers. Worked example — **Rewards**:

```text
Domain/Rewards/            Entities/  ValueObjects/  Events/  Enums/  Interfaces/
Application/Rewards/       Services/(IRewardService.cs)  Dtos/
Infrastructure/Rewards/    RewardService.cs
                           Commands/  PipelineActions/  EventHandlers/  Jobs/  Projections/
                           Persistence/(RewardConfiguration.cs, RewardRepository.cs)
Api/Controllers/V1/        RewardsController.cs
```

The engine and the editable content sit in their own homes — you can tell at a glance which is which:

```text
Infrastructure/Platform/   Pipeline/  Eventing/  Transport/  Scheduling/
                           RateLimiting/  Auth/  Persistence/(DbContext, base repo, interceptors, Migrations/)
Infrastructure/Content/    Billing/  Commands/  Identity/  Music/  Platform/  PlatformContent/  Tts/  Widgets/
                           (ISeeder content packs + backfills, plus the platform-content engine — see §5)
```

`Application/Abstractions/` holds cross-layer contracts (`Pipeline/`, `Eventing/`) that both Application and Infrastructure depend on.

`Domain/Platform/` is the Domain layer's **engine area + shared kernel** — it mirrors `Infrastructure/Platform/`. It holds the base types (`BaseEntity`, `DomainEventBase`), core markers (`IDomainEvent`, `IEventBus`, `IEventHandler`), and engine-grade entities that belong to no feature module (`Configuration`, `Storage`, `Service`, `EventSubscription`, `ChannelFeature`, `DeletionAuditLog`, `Record`) under `Entities/` `Enums/` `Interfaces/`. There is **no** `Domain/Common/` dumping-ground; the shared kernel lives in `Domain/Platform/`.

---

## 4. Auto-discovery (D5)

No file is ever added to a DI list by hand. There are **two installers**, both called from `Api/Program.cs`: `AddApplication` (`Application/DependencyInjection.cs` — the FluentValidation validator scan only, because Application holds contracts) and `AddInfrastructure` (`Infrastructure/DependencyInjection.cs` — every concrete artifact). There is no `AddDomain` (Domain registers nothing), no `AddApi`, and **no per-module `AddX()` installer** — a module's services, handlers, actions and workers are bound by `AddInfrastructure`'s scans. The scans are the helpers in `Infrastructure/Platform/AssemblyScanExtensions.cs`:

```csharp
// AddInfrastructure — one call per artifact kind; lifetimes by convention below.
services.AddImplementationsOf<ICommandAction>(infrastructure, ServiceLifetime.Transient, typeof(CapturingCommandAction));
services.AddImplementationsOf<ICommandCondition>(infrastructure, ServiceLifetime.Transient);
services.AddImplementationsOf<ISeeder>(infrastructure, ServiceLifetime.Scoped);
services.AddOpenGenericHandlers(infrastructure, typeof(IEventHandler<>), ServiceLifetime.Scoped);
services.AddServicesByConvention(infrastructure, ServiceLifetime.Scoped, /* explicitly registered interfaces */);
services.AddRepositoriesByConvention<GenericRepository<object>>(/* … */);
services.AddHostedWorkers(infrastructure, /* excluded special-construction workers */);
```

| Helper | Binds |
|---|---|
| `AddImplementationsOf<TMarker>` | every concrete implementor, as a multi-binding of `TMarker` (actions, conditions, providers, projections, seeders, `ILiveGame`, …) |
| `AddOpenGenericHandlers` | every `IEventHandler<T>` implementor, once per closed interface |
| `AddServicesByConvention` | every `I<X>Service` impl to its interface; ambiguity throws at build time |
| `AddRepositoriesByConvention` | every repository, self-registered by concrete type |
| `AddHostedWorkers` | every `IHostedService` / `BackgroundService` as a singleton hosted worker |

- **Lifetimes (convention):** stateless strategies (`ICommandAction`, `ICommandCondition`) = transient; per-request services/event handlers/repositories/projections/seeders/configurations = scoped; long-lived workers (`IHostedService`/`BackgroundService`) + singletons (crypto primitives, in-memory caches, registries) = singleton.
- **Service impls** bind by their `I<X>Service` interface; ambiguity (two impls of one interface) is a build-time failure, resolved by a profile decorator (`DeploymentProfile`), never a `switch`.
- **EF configurations** are picked up by `modelBuilder.ApplyConfigurationsFromAssembly(...)`.
- Adding a new command / action / handler / job = drop the file; it is live next boot. The hand-maintained `CommandActionRegistry` / `ConditionEvaluatorRegistry` are deleted.
- **`ISeeder` is scanned like the rest but *run* in a defined order**, not registration order — see §5 for the ordering contract and canonical seed order.

Mechanism (decided, as built): **hand-rolled reflection** in `AssemblyScanExtensions` — zero new dependency, keeps the lite binary clean. No Scrutor.

---

## 5. Content layer (D6)

`Infrastructure/Content/` holds the **shipped-but-editable** defaults and the machinery that keeps them current. It is organized by domain module, one folder per module:

| Folder | Holds |
|---|---|
| `Billing/` | `BillingTierSeeder` — the global billing tiers + quota limits |
| `Commands/` | built-in command, event-response and raid-flow seeders (`DefaultCommandsSeeder`, `EventResponseDefaultsSeeder`, `PlatformEventResponseDefaultsSeeder`, `RaidFlowSeeder`, `RaidStartFlowSeeder`, `RaidCommitFlowSeeder`, `PipelinePlatformContentSeeder`), `CommandFlowImporter`, and `EventHandlers/` that seed a newly-onboarded channel |
| `Identity/` | `ActionDefinitionSeeder`, `IamCatalogSeeder`, `PronounSeeder`, and identity backfills (`IamPrincipalBackfillSeeder`, `TwitchIdentityBackfillSeeder`, `YouTubeServiceConnectionBackfillSeeder`) |
| `Music/` | `MusicProviderServiceBackfillSeeder` |
| `Platform/` | `ConfigSeeder`, `TemplateSyntaxBackfillSeeder` |
| `PlatformContent/` | the platform-content engine: `PlatformContentDefinitionSeeder`, `PlatformContentService`, `PlatformDefaultRestoreService`, its EF configurations (`Persistence/`) and the per-kind template installers/payloads (`Templates/`) |
| `Tts/` | `TtsVoiceSeeder` |
| `Widgets/` | `FirstPartyWidgetCatalogue` + `FirstPartyWidgetCatalogueSeeder`, `WidgetSettingsSchemaProvider`, the embedded first-party widget sources (`Assets/*.vue`) and vendored scripts (`Vendor/`) |

The engine never hard-codes shipped defaults; on first run a seeder writes them as ordinary rows the streamer then edits (or disables) through the dashboard. A default command is therefore just a pre-seeded pipeline — same `PipelineEngine`, no special path. Not every `ISeeder` seeds defaults: the *backfill* seeders migrate stored data (they run late, ≥ 900) instead of shipping content.

### 5.1 Seed ordering contract

Reference data has real FK dependencies (a child table's rows can't be written before the parent's), so seeding is **ordered**, never registration-order. Each `ISeeder` declares its own position via an `int Order` member; the marker stays the discovery hook (§4) and `Order` stays the execution hook — no attribute, consistent with the scan-by-interface convention:

```csharp
public interface ISeeder
{
    int Order { get; }                                  // ascending; ties run in any order
    Task SeedAsync(CancellationToken ct = default);     // idempotent: upsert by natural key
}
```

The seed runner discovers every `ISeeder` (§4 scan), sorts by `Order` ascending, and runs them **sequentially inside one `IUnitOfWork` transaction** — all-or-nothing, rollback on any failure. Every seeder is **idempotent** (upsert by natural key), so re-runs and the single-fire startup seed are both safe. **Rule:** a seeder MUST order *after* every seeder whose rows it FK-references.

### 5.2 Canonical seed order (low → high)

Generated from the `int Order` value of every `ISeeder` in `Infrastructure/Content/` (regenerate it when a seeder is added or re-ordered; ties run in registration order, which the runner treats as unordered).

| `Order` | Seeder | Seeds | FK depends on |
|---|---|---|---|
| 5 | `ActionDefinitionSeeder` | `ActionDefinitions` (B.3) | — global reference |
| 6 | `BillingTierSeeder` | `BillingTier` + its quota limits | — global reference |
| 6 | `IamCatalogSeeder` | `IamPermissions` (C.1), `IamRoles` (C.2), `IamRolePermissions` (C.3) | — (roles + permissions in one pass) |
| 7 | `IamPrincipalBackfillSeeder` | mints the missing `IamPrincipal` for accounts already flagged platform principal | `IamRoles` (`IamCatalogSeeder`) |
| 10 | `ConfigSeeder` | global `Configuration` defaults (`BroadcasterId == null`) | — global reference |
| 10 | `PronounSeeder` | `Pronoun` (live alejo.io set + bundled fallback) | — global reference |
| 10 | `TtsVoiceSeeder` | `TtsVoice` (P.2) | — global reference |
| 10 | `FirstPartyWidgetCatalogueSeeder` | first-party `WidgetGalleryItem` rows (P.8) | — global reference |
| 12 | `PlatformEventResponseDefaultsSeeder` | `PlatformEventResponseDefault`, one per event preset | — global reference |
| 80 | `DefaultCommandsSeeder` | built-in music `ChannelBuiltinCommand` rows per channel | `Channels` |
| 81 | `EventResponseDefaultsSeeder` | one disabled `EventResponse` per event preset per channel | `Channels` |
| 81 | `PlatformContentDefinitionSeeder` | `PlatformContentDefinition`/`Version` v1 for the system commands + provenance backfill | `DefaultCommandsSeeder` rows |
| 82 | `RaidFlowSeeder` | the `!raid` command + its pipeline per channel | `Channels` |
| 83 | `RaidCommitFlowSeeder` | the `channel.raid.out` response + pipeline | `Channels`, `EventResponse` rows (`EventResponseDefaultsSeeder`) |
| 84 | `RaidStartFlowSeeder` | the `channel.raid.start` response + pipeline | `Channels`, `EventResponse` rows (`EventResponseDefaultsSeeder`) |
| 85 | `PipelinePlatformContentSeeder` | `pipeline`-kind `PlatformContentDefinition`/`Version` for the three raid flows + provenance backfill | the three raid-flow seeders |
| 900 | `TwitchIdentityBackfillSeeder` | primary `twitch` `UserIdentity` per existing `User` | `Users` |
| 910 | `MusicProviderServiceBackfillSeeder` | mirrors vaulted music-provider grants into the legacy `Service` store | `IntegrationConnection` |
| 910 | `TemplateSyntaxBackfillSeeder` | rewrites stored `${var}` templates to `{var}` | stored templates |
| 920 | `YouTubeServiceConnectionBackfillSeeder` | vaults legacy YouTube `Service` tokens into `IntegrationConnection` | `Service` |

> `DeploymentProfile` (P.12) is **not** a seeder — do not add one. It is boot-detected and persisted by `IDeploymentProfileService.DetectAndPersistAsync` (`platform-conventions.md` §3.3), which runs as part of boot, not the seed pass.

---

## 6. Pipeline placement (D7) — resolves the current duplication

| Piece | Home |
|---|---|
| Contracts (`ICommandAction`, `IConditionEvaluator`, `PipelineDefinition`, `PipelineContext`) | `Application/Abstractions/Pipeline/` |
| The **one** `PipelineEngine` + registry | `Infrastructure/Platform/Pipeline/` |
| Core actions (`SetVariable`, `Stop`, `Wait`, `RandomResponse`) | `Infrastructure/Platform/Pipeline/CoreActions/` |
| Side-effecting actions | `Infrastructure/<Module>/PipelineActions/` — `SendMessage`→Chat, `Ban`/`Timeout`/`DeleteMessage`→Moderation, `Music*`→Music, `Shoutout`→Stream |

The duplicate `Application/Services/Pipeline/PipelineEngine` and the duplicated `SendMessage`/`SetVariable`/`Stop` actions are **deleted**; one engine, one home per action.

---

## 7. `make:` scaffolds (D8)

A `dotnet new` template per artifact type (`nomnomz-command`, `nomnomz-action`, `nomnomz-handler`, `nomnomz-job`, `nomnomz-projection`, `nomnomz-service`, `nomnomz-entity`). Each takes `--module` and emits the file in its canonical folder with the license header, file-scoped namespace, and base type filled in. No Roslyn — plain templating.

---

## 8. Migration map (current → target) — the cleanup fleet's input

The code is currently **type-first**; the target is **module-first**. Each row is a tightly-scoped agent job (see the cleanup-fleet plan).

| Current | Target | Note |
|---|---|---|
| `Domain/Entities/*` (29), `Domain/Events/*` (53), `Domain/Enums/*`, `Domain/Interfaces/*` | `Domain/<Module>/{Entities,Events,Enums,Interfaces}/` | split by module |
| `Application/Services/*` (15 interfaces) | `Application/<Module>/Services/` | one interface per module |
| `Application/DTOs/<X>/` | `Application/<Module>/Dtos/` | already semi-module — rename + relocate |
| `Application/Features/**` (CQRS handlers) + `Features/Features/` bug | **delete** → fold into `I<X>Service` + Infrastructure impl | no MediatR; removes the double-nest bug |
| `Application/Pipeline/**`, `Application/Services/Pipeline/PipelineEngine` | contracts → `Application/Abstractions/Pipeline/`; engine **deleted** (dup) | §6 |
| `Infrastructure/Pipeline/**` | `Platform/Pipeline/` (engine, core actions) + `<Module>/PipelineActions/` | §6 |
| `Infrastructure/Services/Application/*` (15), `Services/General/*` (7) | `Infrastructure/<Module>/` | de-provenance; orphan `FairQueue`/`TrustService` dupes in `General` **deleted** (music-sr reconciliation) |
| `Infrastructure/Services/{Music,Twitch,Tts,Identity,Moderation,Security,Caching,Trust,Registry,Migration}` | `Infrastructure/<Module>/` | `Collections/FairQueue` → `Music/`; `Services/Trust` → `Music/` |
| `Infrastructure/EventHandlers/*` (16) | `Infrastructure/<Module>/EventHandlers/` | by module |
| `Api/Hubs/EventHandlers/*` (12) | `Api/Hubs/Broadcasters/` | transport stays in Api |
| `Infrastructure/Persistence/Configurations/*` (25) | `Infrastructure/<Module>/Persistence/` | co-locate EF config with its module |
| `Infrastructure/Migrations/*` | `Platform/Persistence/Migrations/` | — |
| `Infrastructure/BackgroundServices/**` | `<Module>/Jobs/` + `Platform/Scheduling/` | — |
| `Infrastructure/Stubs/*` (4) | implement or **delete** | no placeholders in main |
| `*/DependencyInjection.cs`, `CommandActionRegistry`, `ConditionEvaluatorRegistry` | one assembly-scan installer per layer | §4 |

**Cleanup fleet** (one job each, on `/loop`): `structure-mapper` (read-only move-list) → `file-relocator` (one file → home + fix namespace/refs) → `dedup-collapser` (merge one duplicate pair) → `handler-to-service` (one `Features/` handler → service method) → `auto-register-converter` (one manual wiring → scan) → `content-extractor` (one default → `Content/`) → `build-gate` (build + test per batch) → `taxonomy-linter` (flag any artifact in the wrong home). The mapper reads this spec as its rulebook.

---

## 9. Linting the rule

`taxonomy-linter` (read-only, also a CI gate) fails the build when a file violates the taxonomy: a banned folder name (§D2), an artifact whose folder doesn't match its base type (§2), a second `PipelineEngine`, a manual DI registration of a scannable type, or a namespace that doesn't equal its folder path. The rulebook is therefore enforced, not just documented.

---

<!-- merged-from: design/spec/deployment-distribution.md | last change 2026-11-04 -->

# Deployment & Distribution — Operational Specification (rulebook)

How NomNomzBot is **packaged, distributed, and run** in both deployment models — and the two backend seams the
frontend leans on: **serving the wasmJs dashboard from the bot's own API host (P5)** and **advertising the bot on
the LAN for mDNS discovery (P6)**. This is a **rulebook + ops spec**: it defines artifacts, run sequences, the
SaaS scale-up path, KEK bootstrap, and the static-hosting / mDNS hosted services. It composes mechanisms already
owned elsewhere — it adds **no new domain events, no new schema columns, and (almost) no action keys**; the one
net-new dependency is a .NET mDNS library (§7).

Closes gaps **P4 / P5 / P6** (`_GAP-AUDIT.md`).

**Source of truth:** `2026-06-16-deployment-profile.md` (the profile axis + selection + first-run probe),
`spec/platform-conventions.md` §3.3 (`IDeploymentProfileService` — boot detect, host-capabilities probe),
`spec/scaling-qos.md` (stateless instances, `IRunOnceGuard`, vertical knobs, data tier),
`spec/rollout-updates.md` (deploy model, expand-contract migrations, auto-migrate-under-guard),
`spec/gdpr-crypto.md` §3.1/§7 (`IKeyVault` — `OsSecureStoreKeyVault` / `AzureKeyVaultKeyVault` KEK custody),
`spec/frontend.md` §3/§6 (what is served; the connection model; mDNS as a "backend concern"),
`2026-06-17-saas-architecture-flow.md` (the runtime topology this spec turns into infra).

## 0. What this spec owns (and does not)

- **Owns:** the **distribution artifacts** per profile (the self-host single-file binary, the published Docker
  image, the bundled root compose / `.env.example` / `deploy.*`); the **run + first-boot sequence** per profile;
  the **SaaS price-vs-income scale-up phasing** with trigger metrics; the **wasmJs dashboard + public-pages
  static-hosting wiring** (`UseStaticFiles` + SPA fallback, P5); the **self-host mDNS advertiser** hosted service
  (P6); the **first-run KEK bootstrap** sequence; and the **migrate-on-boot / health-gate** ordering as it sits in
  the host startup.
- **Does not own (references only):** the profile axis + adapter selection + host-capabilities probe
  (`deployment-profile` / `platform-conventions.md` §3.3 — `IDeploymentProfileService`); the deploy strategy +
  expand-contract migration discipline + `IRunOnceGuard`-guarded auto-migrate (`rollout-updates.md` §1–§2,
  `scaling-qos.md`); the `IKeyVault` adapters + envelope-encryption data plane (`gdpr-crypto.md` §3.1/§7); the
  stateless topology, fair scheduler, rate limiter, chat transport, data-tier scaling, and vertical knobs
  (`scaling-qos.md`); the frontend's `ConnectionProfile` / `LanDiscovery` / wasmJs single-origin model
  (`frontend.md` §6). This spec **consumes** those; it does not redefine them.

---

## 1. Distribution model — one codebase, three artifacts

The single `DeploymentProfile.Mode` axis (`deployment-profile`) has **three modes** — `self_host_lite`,
`self_host_full`, `saas` — and they map onto **two packaging strategies plus one operator playbook**:

| Mode | Packaging | Acquired as | Infra it needs |
|---|---|---|---|
| `self_host_lite` | **single self-contained per-OS binary** | built locally: `./deploy.sh desktop` / `.\deploy.ps1 desktop` (`dotnet publish`); there are no prebuilt release assets | none — SQLite file + in-process cache/bus + WebSocket EventSub |
| `self_host_full` | **Docker image + bundled compose** | `./deploy.sh docker` (local build, or pull `ghcr.io/nomercylabs/nomnomzbot` via `API_IMAGE`) + root `docker-compose.yml` | Docker; the compose brings Caddy + Postgres + Redis (+ Adminer) |
| `saas` **(RESTRICTED)** | **the same Docker image**, operated as a fleet | `./deploy.sh saas` (the operator's own deploy of the image) | Postgres + Redis + reverse proxy + the §4 phase infra |

> **RESTRICTED:** you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community (desktop or docker) is always free. Every surface that documents `saas` must carry this marker.


The **binary and the image are built from the identical solution** — nothing in `NomNomzBot.*` forks by artifact.
The mode is **auto-detected once at boot** (`IDeploymentProfileService.DetectAndPersistAsync`: Docker / Postgres /
Redis reachable ⇒ full, else lite; an explicit override wins — **two config keys are read, `Deployment:Mode` first,
then `App:DeploymentMode`**, i.e. env `Deployment__Mode` / `App__DeploymentMode`; underscores in the value are
ignored, so `self_host_full` = `SelfHostFull`; the compose maps `DEPLOYMENT_MODE` in `.env` onto `Deployment__Mode`), and every swappable adapter (DB / cache / bus
/ EventSub transport / executor / **token vault** / chat transport) is DI-selected from the resolved snapshot
(`scaling-qos.md` §9, `gdpr-crypto.md` §7). Distribution therefore **does not** decide behavior — it only decides
*how the bits arrive on the box*; the boot probe decides *which adapters wake up*.

### 1.1 Artifacts — described (not authored here)

These are the deliverables this spec governs. The actual files are produced by the build/release pipeline; this
spec is their contract, not their source.

- **Self-host `lite` binary — single-file, self-contained, per-OS.** Buildable locally (`deploy.sh desktop` /
  `deploy.ps1 desktop`) and, since the `binaries` job in `.github/workflows/release.yml`, also published as
  **GitHub Release assets on every `stable` release** (`nomnomz-<version>-<rid>.zip`/`.tar.gz` for `win-x64`,
  `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`) — a self-hoster can download and run one with no build step.
  Both paths run
  `dotnet publish server/src/NomNomzBot.Api -c Release -r <rid> --self-contained true`; the csproj sets
  `PublishSingleFile` for a self-contained RID publish and names the output `nomnomz`. The local script derives the
  RID from `uname` (`linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`; `win-x64` on Windows) and prints where the
  file landed (`server/src/NomNomzBot.Api/bin/Release/net10.0/<rid>/publish/nomnomz`). One file, **no .NET runtime
  install required**, **no Docker** (the .NET SDK is needed only to *build* it; the CI job builds it for you). It
  carries the in-process scaling adapters
  (`InProcessRateLimiter`, `InProcessFairWorkScheduler`, in-memory `ICache`/`IEventBus`, WebSocket EventSub; chat
  sends via the per-platform chat provider behind `IChatProvider` — Twitch = `HelixChatProvider` (Helix Send Chat
  Message), IRC retired on every profile) and the embedded SQLite migration set. The Vue dashboard is **not**
  embedded in the exe: it is built (`npm ci` + `vite build`) and copied into a `wwwroot/` folder beside it by the
  `BundleDashboard` publish target, which runs only when the publish passes `-p:BundleDashboard=true` (§5.1; both
  the local script and the CI job pass it). First run creates the per-user data folder
  (`SelfHostDataPaths`: `%LOCALAPPDATA%\NomNomzBot` / `~/.local/share/NomNomzBot` /
  `~/Library/Application Support/NomNomzBot`; `NOMNOMZ_DATA_DIR` overrides) holding `nomnomz.db` (SQLite), the
  `keys/` folder (KEK + generated JWT secret, §7), and logs; everything is one folder, trivially backed up.
- **Docker image — `full` + SaaS.**
  Built from the repo-root `Dockerfile` (CI passes context `.` with no `file:`; `server/Dockerfile` is a hand-build copy that ships nothing), published by the CI `build` job to **GHCR as `ghcr.io/nomercylabs/nomnomzbot`** with
  three kinds of tag: the branch name (`type=ref,event=branch`), the commit (`sha-<short>`), and `latest` (master
  only). There is **no semver tag**, and the build sets no `platforms`, so the image is single-arch (the runner's
  native amd64), not multi-arch. `GIT_SHA` is stamped into the image so `/health/version` reports which build is
  live. The **same image** runs `self_host_full` (auto-detects full because Postgres/Redis are reachable in the
  compose network) and `saas` (N replicas behind a proxy). It carries the Postgres + Redis + conduit/webhook
  adapters. **No KMS/Azure Key Vault code exists in the image** — KEK custody is `OsSecureStoreKeyVault` only (§7).
- **Bundled root `docker-compose.yml` — `full` quickstart, blue/green behind Caddy.**
  The one-command full stack: `caddy` (`caddy:2-alpine`, owns the documented host port `${API_HTTP_PORT:-5080}`) +
  two API services `api-blue` and `api-green` (the same image; exactly one runs in steady state, neither publishes a
  host port) + `postgres:16-alpine` + `redis:7-alpine` + `adminer` (DB browser, loopback-only) on a private network,
  with healthchecks and `depends_on: service_healthy` gating and named volumes. The root `Caddyfile` load-balances
  across both colours with `lb_policy first` and an **active** `/health/ready` poll every 5 s (`health_status 200`),
  plus `lb_try_duration` so a colour that just got SIGTERM is retried on the other upstream instead of returning a
  502. The API image is `${API_IMAGE:-nomnomzbot-api:local}`: unset → the stack **builds locally**
  (`docker compose up -d --build`); set to a registry ref (e.g. `ghcr.io/nomercylabs/nomnomzbot:latest`) → it
  **pulls** the published image. Every secret is read from `.env`. TLS terminates at the operator's own proxy, not in
  this stack.
- **`scripts/switchover.ps1` — the zero-downtime update.**
  Re-derives the live colour from `docker ps` (never trusts a stored value), acquires the new image for the **idle**
  colour (pull when `API_IMAGE` is a registry ref, local build when it is the bare `nomnomzbot-api:local` tag;
  `-Build` forces the build path), starts the idle colour beside the live one, waits for the idle colour's own
  `/health/ready`, and only then stops the old colour with a stop timeout long enough to drain in-flight requests
  (SIGTERM → up to 30 s → SIGKILL). If the idle colour never becomes ready, the script stops it, leaves the old
  colour serving, and exits non-zero — there is never a moment with zero healthy instances. It converges on re-run.
  It never edits the Caddyfile or reloads Caddy: Caddy's health poller sees both transitions. A remote host is
  targeted through `NOMNOMZ_DEPLOY_SSH` / `NOMNOMZ_DEPLOY_KEY` / `NOMNOMZ_DEPLOY_DIR`. No auto-updater
  (`watchtower`) may point at `api-blue`/`api-green` — its stop-then-start is exactly the downtime this removes.
- **`.env.example` — the secrets/config template.**
  A commented template enumerating every variable from `CLAUDE.md`'s env table: required Twitch credentials
  (`TWITCH_CLIENT_ID`/`_SECRET`/`_BOT_USERNAME`), generated secrets (`JWT_SECRET`, `ENCRYPTION_KEY` with the
  `openssl rand -base64 32` hint), DB/Redis settings, optional integration keys (Spotify/Discord/YouTube/TTS),
  `DEPLOYMENT_MODE`, `API_IMAGE`, and ports. Copied to `.env` by the deploy script. **Not committed as `.env`** —
  only `.env.example`.
- **`deploy.sh` / `deploy.ps1` — one script, three scenarios (bash for Linux/macOS, PowerShell for Windows).**
  Idempotent; `--app` (`-App` on Windows) additionally builds the standalone desktop dashboard installer. No
  argument prints the guide.
  - `desktop` (`self_host_lite`) — the local `dotnet publish` above; needs the .NET 10 SDK, no Docker.
  - `docker` (`self_host_full`) — needs Docker + Compose v2. Creates `.env` from `.env.example` if absent,
    **generates `JWT_SECRET`, `ENCRYPTION_KEY`, `POSTGRES_PASSWORD`**, optionally prompts for the Twitch credentials
    (Enter = enter them later in the setup wizard), forces `DEPLOYMENT_MODE=self_host_full`, then `docker compose pull api`
    + `up -d --no-build` when `API_IMAGE` is a registry ref, otherwise `docker compose up -d --build`; polls
    `/health/ready` (up to 3 min) and prints the dashboard, health and Adminer URLs.
  - `saas` (**RESTRICTED** — you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community (desktop or docker) is always free. Every surface that documents `saas` must carry this marker.) — same stack, but fail-closed guards first: `API_BASE_URL` must
    be a public HTTPS origin (not localhost), `JWT_SECRET` and `ENCRYPTION_KEY` must not be the dev defaults; then
    it sets `DEPLOYMENT_MODE=saas` and brings the stack up. `TRUSTED_PROXY_NETWORKS` is set when the proxy reaches the
    API over a Docker network.
  These are convenience over the raw compose, not a required path; updates of a running stack go through
  `switchover.ps1`.

> A streamer's decision tree: **want zero dependencies / a NUC / a single file** → build the `lite` binary (`deploy.sh desktop`).
> **Want Postgres-grade durability / Adminer / room to grow** → `deploy.sh` + the `full` compose. **Running a
> service for others** → operate the image as SaaS (§4). The product never forces Docker on a hobbyist, and never
> forces SQLite on an operator.

---

## 2. Run + first-boot sequence — per profile

All three modes run the **same `NomNomzBot.Api` host** and the **same ordered boot pipeline**; they differ only in
which adapters that pipeline resolves. The ordering below is binding (fail-closed boot — `platform-conventions.md`
§3.3 `Current` throws if read before resolution).

**Ordered boot pipeline (every mode):**

1. **Resolve the profile.** `IDeploymentProfileService.DetectAndPersistAsync` probes infra (Docker/Postgres/Redis
   reachable?), honors the override (`Deployment__Mode`, then `App__DeploymentMode`), **probes host capabilities** (CPU cores + available memory) to size
   the `Scaling:*` knobs unless overridden (`platform-conventions.md` §3.3), upserts the single-row
   `DeploymentProfile` (P.12), emits `DeploymentProfileResolvedEvent`. Runs **before** the host starts.
2. **Bind adapters.** `AddDeploymentAdapters(services, snapshot)` selects DB / cache / bus / EventSub transport /
   executor / **`IKeyVault`** / `IChatProvider` / `IRateLimiter` / `IFairWorkScheduler` / `IRunOnceGuard` from the
   resolved snapshot (`scaling-qos.md` §9, `gdpr-crypto.md` §7).
3. **Bootstrap the KEK** (§6) — first run generates the profile's root KEK into its vault; subsequent runs load it.
4. **Migrate, once.** `IHost.MigrateAsync()` against the **provider's** migration set (Postgres *or* SQLite —
   `rollout-updates.md` §2), guarded by **`IRunOnceGuard`** (pg advisory lock on full/SaaS so exactly one instance
   migrates; no-op on lite). Runs **before** the host takes traffic (§8).
5. **Seed reference data** (TTS voices, permission presets, feature-flag rows) via the ordered `ISeeder` scan
   (`backend-structure.md` §4–5) — idempotent, also guarded so it runs once cluster-wide.
6. **Start hosted services** — the auto-scanned hosted workers, the EventSub transport
   (the WebSocket loop by default; the conduit provisioner runs **only** when `EventSub:Conduits:Enabled` is set —
   it is **off by default**, and when on it runs under `IRunOnceGuard`), and — **on self-host only** — the
   **mDNS advertiser** (§5.3 wiring lives at §5; advertiser at the bottom of this list because it announces the
   listening port). On SaaS the advertiser is a no-op.
7. **Map the pipeline** — REST controllers, SignalR hubs, **`UseStaticFiles` + the SPA fallback** for the dashboard
   and public pages (§5), `/health/*` endpoints.
8. **Go ready.** `/health/ready` flips green only when DB is reachable, migrations are applied, the cache/bus
   adapters resolved, and the EventSub transport is up (`rollout-updates.md` §6).

**Per-mode collapse of that pipeline:**

- **`self_host_lite` (binary).** `./nomnomz` → step 1 resolves *lite* → SQLite opened/created in the per-user data folder (`SelfHostDataPaths`) →
  KEK loaded/created per §7 (DPAPI on Windows, `Encryption:Key` elsewhere) → SQLite migrations applied (no guard — single process) → seed →
  WebSocket EventSub connects + reconnects with backoff (`twitch-eventsub.md`) → **mDNS advertiser announces
  `_nomnomz._tcp`** → static files + SPA served → ready. A restart is a clean stop→start (a brief gap is
  acceptable — `rollout-updates.md` §1).
- **`self_host_full` (compose).** `deploy.sh docker` (or `docker compose up -d`) brings Postgres + Redis up first
  (healthchecked), then the live colour (`api-blue`) and `caddy`: step 1 resolves *full* → Postgres + Redis adapters
  → KEK derived from `ENCRYPTION_KEY` (`Encryption__Key`, HKDF — §7) → Postgres migrations applied under the
  advisory-lock guard → seed → WebSocket EventSub (conduit only if opted in) → mDNS advertiser (still self-host) →
  serve → ready; Caddy routes to the colour only once its `/health/ready` passes. Later updates run
  `scripts/switchover.ps1` (§8): the idle colour boots against the already-migrated schema and takes over while the
  old one drains. Adminer is available for DB inspection.
- **`saas` (fleet) — RESTRICTED (NoMercy Labs only; see §1).** Each api replica runs the identical pipeline; the **guarded** steps (migrate, seed,
  conduit-provision) execute on exactly one replica (`IRunOnceGuard` pg advisory lock) while the others wait, then
  all boot against the migrated schema and join the proxy pool **only after `/health/ready`** (`rollout-updates.md`
  §1 rolling deploy). The mDNS advertiser is a **no-op** (cloud has no LAN to discover on). Static-file serving is
  on but, in the multi-replica/edge topology, the dashboard is typically fronted by the reverse proxy / CDN (§5.2).

---

## 3. SaaS infrastructure baseline (Phase 1 concrete shape)

SaaS **starts on Docker for cost** — no Kubernetes, no managed services, no premium edge — and grows only when a
trigger fires (§4). The Phase-1 baseline that the §2 `saas` sequence runs on:

> **RESTRICTED:** you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community (desktop or docker) is always free. Every surface that documents `saas` must carry this marker.


- **Reverse proxy** — **Caddy** (automatic HTTPS, the default) or **nginx**, terminating TLS and load-balancing
  across the api replicas **with no sticky sessions** (the instances are stateless — `scaling-qos.md` D2 / the SaaS
  topology). It **drains** an instance on rollout (stop new requests, let in-flight finish) and gates a replacement
  on `/health/ready` (`rollout-updates.md` §1).
- **N stateless api replicas** — the GHCR image, with `WorkerCount`/pool sizes from the `Scaling:*` knobs sized up
  per node (`scaling-qos.md` §9). The shipped compose runs one live colour at a time (blue/green, §1.1); further
  replicas use the same image and migrate safely on their own (exactly one takes the lock). Any replica serves any tenant; unique state lives in Postgres/Redis, never in-process.
- **Self-managed Postgres + Redis** — a Postgres container/VM (primary; a read replica added at Phase 2) and a
  Redis container/VM (cache + buckets + fair-scheduler counters + pub-sub — `scaling-qos.md` §7). On a single VM
  these are compose services beside the api; the moment they move off-box they become §4's managed services.
- **The cluster-singletons** — the **conduit-provisioner** and the retention/expiry sweeps acquire `IRunOnceGuard`
  (pg `try_advisory_lock`) so exactly one replica owns each, regardless of replica count (`scaling-qos.md` §1).
- **Secrets** — `JWT_SECRET`, `ENCRYPTION_KEY`, Twitch + integration creds delivered as environment/secret
  files to each replica (Phase 1). The KEK is derived from `ENCRYPTION_KEY` (HKDF, §7); a cloud-KMS adapter is **not
  built** (§4 Phase 3 / §7).

This is deliberately the **cheapest topology that is correct**: one VM can run the proxy + N small api replicas +
Postgres + Redis with `docker compose`, and the design's statelessness means scaling out is *adding replicas*, not
re-architecting.

---

## 4. SaaS scale-up path — price-vs-income phasing with triggers

> **RESTRICTED:** you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community (desktop or docker) is always free. Every surface that documents `saas` must carry this marker.

The fleet grows **only as revenue justifies it**, each phase tied to a concrete trigger metric, so infra cost
tracks income rather than leading it. The statelessness (`scaling-qos.md`) makes every step **additive** — no
rewrite, just more/managed boxes.

| Phase | Topology | What changes | Cost shape | Promote when (any trigger) |
|---|---|---|---|---|
| **1 — Single VM, vertical** | one VM: Caddy/nginx + N api replicas + Postgres + Redis, all `docker compose` | scale up = bigger VM + more replicas + bigger `Scaling:*` pools (`scaling-qos.md` §9) | one VM bill; near-zero fixed cost | instance **CPU saturation sustained ≥ 70%** at peak, **or** the box can't hold Postgres + Redis + replicas comfortably, **or** **tenant count ≳ 50–100 active channels**, **or** the backpressure controller hits **Amber regularly** (`scaling-qos.md` §5) |
| **2 — Multi-VM compose + managed data** | 2–3 api VMs behind the proxy; **Postgres → managed (RDS/Cloud SQL/managed PG)** with a **read replica** (`IReadDbContext` → replica, `scaling-qos.md` §7); **Redis → managed**; object storage for exports/artifacts | data tier leaves the app VMs; app VMs become pure stateless compute; journal partitioning + read-replica reads switch on | a few VM bills + managed Postgres/Redis (the first real step-up) | **journal write throughput** strains a single self-managed Postgres (replication lag / IOPS ceiling), **or** **tenant count ≳ 500**, **or** **MRR clears the managed-data bill with margin**, **or** a single VM's failure is now an unacceptable blast radius (need HA Postgres) |
| **3 — Kubernetes + managed services + autoscaling** | **K8s (Helm chart)** running the api `Deployment` with an **HPA** (scale replicas on CPU / queue depth), managed Postgres (multi-AZ + replicas) + managed Redis, managed/edge TLS + CDN for static assets; the singletons become a `Deployment` of 1 (still `IRunOnceGuard`-guarded as belt-and-suspenders) | orchestration + autoscaling + HA + edge; **KEK → cloud KMS** (envelope; **not built yet** — §7) | K8s control plane + managed everything (highest fixed cost — only past clear profitability) | **HPA-worthy load** — replica count varies enough hour-to-hour that manual VM scaling wastes money or risks under-provisioning, **or** **tenant count ≳ several thousand**, **or** **revenue comfortably funds the managed/orchestrated bill**, **or** an uptime/SLA commitment now requires multi-AZ HA + zero-downtime autoscaling |

**Reading the table:** every promote-trigger is *a real signal you can watch* — CPU%, the Amber/Red pressure state
(`scaling-qos.md` §5, published on `SystemPressureChangedEvent`), active-tenant count, Postgres write throughput /
replication lag, and **MRR vs the next phase's bill**. The rule is **don't promote on vanity** — promote when a
metric *or* the revenue headroom says the current phase is the bottleneck. Each phase **inherits** the prior phase's
code unchanged (same image, same boot pipeline); only the *placement* of Postgres/Redis, the *orchestrator*, and the
*KEK custody* (§6) change.

---

## 5. Serving the wasmJs dashboard + public web pages (P5)

The bot's **own API host serves the frontend** — both the Compose/Wasm dashboard (the full app, `frontend.md` §3)
and the lightweight public pages (song-request, OBS overlays/widgets, OAuth-callback landing). This is what makes
`frontend.md` §6's "the web build is served first-party by its own bot → single origin" true on the backend side.

### 5.1 Static hosting + SPA fallback

- **Build inputs.** The wasmJs dashboard is built (`composeApp` `wasmJsBrowserDistribution`, `frontend.md` §1) to a
  static bundle (`index.html` + `.wasm` + JS + `composeResources`) and lands in the api's `wwwroot/`: the Docker
  image copies it there from its `wasm-build` stage; the `lite` publish copies it into `<publish>/wwwroot` beside the
  exe when run with `-p:BundleWasm=true`. (`wwwroot/` is gitignored build output; the host creates it empty on a
  clean checkout so an API-only run still boots.) There is **no `web/` folder** — the public pages are served by
  API endpoints, not by a separate static tree. The bot therefore serves the dashboard with **zero extra hosting**.
- **Wiring (in the host pipeline, §2 step 7).** `UseStaticFiles()` (with the explicit `.wasm` MIME mapping) serves
  the dashboard bundle. A **SPA fallback** (`MapFallbackToFile("index.html")`, served `no-store`) maps any **non-API, non-hub, non-health, non-static** GET to the
  dashboard's `index.html` (so client-side routes like `/commands` deep-link and survive refresh — `frontend.md`
  §5 maps routes to browser history). The fallback is **scoped**: requests under `/api/`, `/hubs/`, `/health`, and
  the public-page roots (`/songs`, `/overlay`, `/oauth`) are **excluded** and never rewritten to the SPA shell.
- **Single-origin invariant.** The served dashboard talks **only to the origin that served it**
  (`window.location.origin` — `frontend.md` §6): same host, same scheme, so REST (`/api/v1/*`) and SignalR
  (`/hubs/*?access_token=`) need **no CORS** for the served build. The CORS allow-list (`appsettings` `Cors:Origins`)
  exists only for **other** origins (a desktop build, a different bot's dashboard) — never for the first-party
  served one.
- **Public pages stay lightweight.** The song-request page, overlay/widget browser-source pages, and the OAuth
  landing are plain assets/endpoints — **not** the Compose/Wasm app (`frontend.md` §4 scopes them out of the
  dashboard). They are served from the same host so OBS and viewers hit `https://<bot>/overlay/...` /
  `https://<bot>/songs` with no app install.

### 5.2 Edge/CDN on SaaS (Phase 2–3)

On `saas`, the static bundle is identical, but as the fleet grows the dashboard `.wasm`/JS are fronted by the
reverse proxy and, at Phase 3, a **CDN/edge cache** (§4) — the api replicas stop being the bandwidth path for cold
static assets. The **SPA fallback + single-origin contract is unchanged**; only *who hands back the cached bytes*
moves. Self-host always serves them straight from the api host (no CDN).

### 5.3 The wasmJs async-load contract (served side)

Because wasmJs resolves resources asynchronously (`frontend.md` §7), the served `index.html` is the **stable
fallback target** for every client route — the host must never 404 a deep link, or the app can't boot. The SPA
fallback (§5.1) is exactly what guarantees that.

---

## 6. LAN discovery — smart listen-port handling + `_nomnomz._tcp` mDNS (P6)

Self-host binds a **loopback** listener the desktop / web dashboard talks to, then advertises it on the LAN so the
native app finds it with zero configuration. Two intertwined backend concerns: **how the port is chosen and kept
stable (§6.1)** and **how the bot is announced (§6.2)**. **Self-host does both; SaaS does neither** (it binds a
wildcard behind the operator's proxy and has no LAN to discover on).

### 6.1 Smart listen-port handling + OAuth port lock

A fixed default port can collide (another app, or a stale copy of the bot), so on **self-host only** the host
resolves its listen port at boot **before Kestrel binds** — `ListenPortBootstrap` runs pre-host so it can rewrite
`Urls` — via `ListenPortResolver`:

- **First boot (nothing locked yet).** Prefer the configured port (`Urls`, default `5080`). **Free** → take it.
  Held by **a stale duplicate of the bot itself** (the owning PID's process name equals ours) → **kill that one**
  (one canonical bot) and take the port. Held by **an unrelated application** → bind a free **ephemeral** port
  instead. Whatever it binds is then **locked** — persisted to `<data>/listen-port`
  (`SelfHostDataPaths.ListenPortFile`).
- **Kill safety.** A process is killed **only** when its name positively matches our own exe. Any uncertainty —
  unknown/unreadable owner, unsupported OS, or a kill that doesn't free the port in time — is treated as "another
  app": the bot steps aside (first boot) or aborts (locked), and **never kills on a guess**.
- **Every later boot (locked).** The bot is handed the locked port and **must keep it**: the OAuth redirect URLs
  registered with Twitch / Spotify / Discord / YouTube are tied to it (`{App:BaseUrl}/api/v1/auth/.../callback`), so
  moving would break every saved login. It still **reclaims** the locked port from a stale duplicate of itself, but
  if an **unrelated** app holds it the bot does **not** move to a different port — it **aborts boot** with a clear,
  actionable message (`ListenPortLockedException`, surfaced in a dialog by the windowless single binary) telling the
  operator to free that port.
- **`App:BaseUrl` follows the bound port.** After resolution the bootstrap rewrites `Urls` to the resolved port
  **and** sets `App:BaseUrl` to `http://localhost:<port>` so the computed OAuth callback matches the port Kestrel
  actually bound — **unless** an explicit **external** `App:BaseUrl` (a domain / tunnel the operator fronts the bot
  with) is configured, which wins (it owns the public URL; the port lock keeps that tunnel's local target stable).
- **The UI doesn't care which number.** §6.2's mDNS advertises the **actual** bound port, so the native app
  discovers the bot wherever it landed — the locked port only has to be **stable**, not a specific value.

### 6.2 mDNS advertising — `_nomnomz._tcp` on the LAN

The backend counterpart to `frontend.md` §6's `LanDiscovery` (the native app browses `_nomnomz._tcp`; web is a
no-op). **Self-host advertises; SaaS does not.**

- **`MdnsAdvertiserHostedService`** — an `IHostedService` (Infrastructure) that, on self-host only, registers an
  mDNS/DNS-SD service of type **`_nomnomz._tcp`** on the local link, advertising the **bot's display name**
  (instance name), the **host/IP**, and the **resolved (locked) API port** (§6.1), with a TXT record carrying the **base path/scheme** and a
  short **`instance` id** (the `DeploymentProfile.InstanceId`, P.12) so the native switcher can de-dupe and label
  the discovered bot. It re-announces on network-interface change and de-registers cleanly on shutdown.
- **Profile gate.** Registered **only** when `DeploymentProfileSnapshot.Mode` is `self_host_lite` /
  `self_host_full`; on `saas` the service is **not added** (a cloud bot has no LAN to be discovered on — there is no
  no-op shim to run, it simply isn't registered). This mirrors the `LanDiscovery` web-side no-op (`frontend.md` §6).
- **What the native app does with it.** The discovered service surfaces in the desktop connection switcher as a
  `Discovered` `ConnectionProfile` (`frontend.md` §6) — `displayName` from the advertised instance name, `baseUrl`
  from host + port + scheme — giving the **zero-friction LAN onboarding** the frontend promises (find your bot on
  the network, click, connect). The web build ignores it (single-origin).
- **Library.** A managed .NET mDNS/DNS-SD library — **Makaretu.Dns** (`Makaretu.Dns.Multicast`) — does the multicast
  announce/respond. It is the **one net-new dependency** this spec introduces; it loads **only in the self-host
  advertiser path** (not referenced on SaaS, and present in the `lite` binary because self-host is its whole reason
  to exist).

---

## 7. KEK bootstrap & secret custody — per profile

Secret/KEK custody sits behind the `IKeyVault` seam (`gdpr-crypto.md` §7). The design intends it to be
profile-selected by `DeploymentProfile.TokenVault`; **as built only one adapter exists and it is registered for every
mode** (below). This spec owns only the **first-run bootstrap sequence** that puts a root KEK in the right place; the
wrap/unwrap data plane and the adapters are owned by `gdpr-crypto.md`.

**As built: one adapter for every mode.** `OsSecureStoreKeyVault` (`Provider = local_aes`) is the **only** `IKeyVault`,
registered unconditionally as a singleton. There is no `kms_envelope` branch: `AzureKeyVaultKeyVault` does not exist,
no Azure SDK is referenced, and no `TokenVault`-based switch selects an adapter. The root KEK (32 bytes) is resolved
lazily on first use, in this order:

1. **`Encryption:Key` is set** (env `ENCRYPTION_KEY` → `Encryption__Key`; the compose and `deploy.sh docker`/`saas`
   generate/require it) → the KEK is **derived deterministically** from it with HKDF-SHA256 (info = the wrap-context
   string). This is the path for Docker/Linux, CI, dev and headless hosts, and the only KEK path off Windows. The
   `kekReference` recorded with each wrapped DEK is `config:hkdf`. `StartupSecretGuard` refuses the bundled dev key
   outside Development.
2. **No key set, Windows** → `DpapiKekStore`: a random KEK is generated once and stored **DPAPI-protected, current-user
   scope**, with fixed entropy, at `<data>/keys/root-kek.dpapi` (`SelfHostDataPaths.KeysDirectory`); later boots
   unprotect the same file. `kekReference` = `os-secure-store:dpapi`. This is what a Windows `lite` binary uses out
   of the box.
3. **No key set, not Windows** → boot fails with `InvalidOperationException` ("No KEK custody available … macOS
   Keychain / Linux libsecret backends are pending"). There is no encrypted-file (0600) or Keychain/libsecret
   fallback today. **The missing platforms — macOS Keychain, Linux libsecret, and a headless file fallback — are
   tracked as `S-KEK-LINUX-MAC`.** Until it lands, a Linux/macOS `lite` binary needs `ENCRYPTION_KEY` set.

The wrap is AES-256-GCM under a fixed wrap-context AAD; the wrapped DEKs and all ciphertext live in the DB, so the
root-KEK custody and the AES-256-GCM-under-DEK data plane compose into envelope encryption (`gdpr-crypto.md` §7).

The JWT signing secret follows a sibling first-run rule (`SelfHostSecretStore`): on self-host, when no strong
`Jwt:Secret` is configured, a 384-bit secret is generated once and persisted beside the KEK (`keys/jwt-secret.bin`,
DPAPI on Windows, a user-only file elsewhere). SaaS must supply its own.

**Not built yet (do not describe as shipped):** the SaaS Phase 3 **cloud-KMS** custody (`kms_envelope` via
`AzureKeyVaultKeyVault`, EU Managed-HSM). It is a future adapter behind the same `IKeyVault` seam; when it lands the
upgrade is a **KEK re-wrap of existing DEKs**, not a data re-encryption, because only root-KEK custody changes.
SaaS-on-VMs today therefore uses the same path as self-host: `ENCRYPTION_KEY` delivered as a secret.

**First-run KEK bootstrap.** The KEK is resolved (§2 step 3) **before** migrations/seeding because the token-vault
and any encrypted seed data depend on it. On the DPAPI path the first boot **generates** the KEK
(`RandomNumberGenerator`, 32 bytes) and writes it sealed; subsequent boots **load** it. On the `Encryption:Key` path
nothing is generated or stored: the KEK is re-derived from the key on every boot. **Rotating or losing the KEK
(or the `ENCRYPTION_KEY`) invalidates every DB-stored DEK** (and therefore the OAuth tokens they
protect) — the documented re-auth consequence (`CLAUDE.md` "ENCRYPTION_KEY rotation requires bot re-auth"); KEK
rotation cadence itself is owned by the auth/persistence slices (`gdpr-crypto.md` §7 note), not here.

---

## 8. Migrate-on-boot & health — where they sit in the host

This spec doesn't redefine the migration discipline (`rollout-updates.md` §2 owns expand-contract + the two
provider sets + auto-migrate-under-`IRunOnceGuard`); it pins **where those steps sit in the run sequence** so the
distribution story is complete.

- **Auto-migrate on startup, under the guard.** Migrations run at §2 step 4 — **after** profile resolution + KEK
  bootstrap, **before** the host takes traffic. The **provider set is the resolved one** (Postgres for full/SaaS,
  SQLite for lite). On full/SaaS, `IRunOnceGuard` (pg advisory lock) ensures **exactly one** instance migrates while
  the others wait; on lite it's a no-op (one process). Because every migration is compatible with the previous release
  (`rollout-updates.md` §2), old SaaS instances keep serving across a roll.
- **Health gates traffic.** `/health/live` (liveness — process up) and `/health/ready` (readiness — DB reachable,
  migrations applied, cache/bus resolved, EventSub transport up) are the **same endpoints** the compose healthchecks
  poll, the deploy scripts wait on, and the SaaS proxy gates rollout on (`rollout-updates.md` §6). A rolled/restarted
  instance joins the pool (SaaS) or signals "ready" (self-host) **only** when `/health/ready` is green — the single
  readiness contract across all three modes.
- **Desktop restart, compose blue/green.** The desktop (`lite`) binary is **stop → start → auto-migrate → ready**
  (a brief gap is fine). The compose stack (`self_host_full`, and the single-node `saas` shape) updates
  **blue/green behind Caddy** through `scripts/switchover.ps1` (§1.1): start the idle colour, wait for its own
  `/health/ready`, then stop the old colour with a drain timeout; Caddy's active `/health/ready` poll moves traffic
  with no port change and no Caddyfile reload, and a colour that never turns ready is stopped while the old one
  keeps serving. A multi-replica SaaS fleet uses the same drain + readiness-gated roll over the stateless pool
  (`rollout-updates.md` §1).

---

## 9. Dependencies

| Use | Package / API | Party | Notes |
|---|---|---|---|
| mDNS / DNS-SD advertise (`_nomnomz._tcp`) | **`Makaretu.Dns.Multicast`** (Makaretu.Dns) | 3rd (MIT) | **NEW** — the only net-new dependency; loaded **only** in the self-host mDNS advertiser path (§6); present in the `lite` binary |
| Single-file self-contained publish | `dotnet publish -p:PublishSingleFile -r <rid> --self-contained` | 1st (.NET 10 SDK) | the `lite` binary; no NuGet add |
| Static hosting + SPA fallback | `Microsoft.AspNetCore.StaticFiles` / `MapFallbackToFile` | 2nd (in-box ASP.NET Core) | §5; in-box, no add |
| KEK custody (every mode, as built) | `OsSecureStoreKeyVault` (`Encryption:Key` HKDF, or Windows DPAPI) | owned by `gdpr-crypto.md` §7 | referenced, not re-declared; Keychain/libsecret/file = `S-KEK-LINUX-MAC` |
| KEK custody (SaaS Phase 3) | `AzureKeyVaultKeyVault` (`Azure.Security.KeyVault.Keys`) | owned by `gdpr-crypto.md` §7 | **not built** — no package reference exists |
| Blue/green ingress | `caddy:2-alpine` + root `Caddyfile` + `scripts/switchover.ps1` | 3rd (Apache-2.0) | §1.1; the compose's front door |
| Container image base + compose services | `Dockerfile`, `postgres:16-alpine`, `redis:7-alpine`, `adminer` | 3rd (existing) | the `full`/SaaS image + bundled compose (§1.1) |
| Profile detect + host-capabilities probe | `IDeploymentProfileService` | owned by `platform-conventions.md` §3.3 | referenced |
| Cluster-singleton guard (migrate/seed/provision) | `IRunOnceGuard` (pg advisory lock / no-op) | owned by `scaling-qos.md` | referenced |

**No new schema, no new domain events, no new action keys.** The mDNS lib is the sole net-new dependency; every
other mechanism (profile resolution, adapter selection, migrations, KEK adapters, static hosting, health) is owned
by an existing spec and only **composed** here.

---

## 10. Decisions (resolved)

1. **Three artifacts, two packaging strategies, one codebase.** `self_host_lite` = a **single self-contained per-OS
   binary** built locally by `deploy.sh desktop` (`./nomnomz`, no Docker, no runtime install) **or downloaded as a
   GitHub Release asset on `stable`** (the `binaries` job in `release.yml`, one archive per RID);
   `self_host_full` = the **Docker image** (built locally, or `ghcr.io/nomercylabs/nomnomzbot` via `API_IMAGE`) +
   bundled root `docker-compose.yml` (caddy + api-blue/api-green + postgres + redis + adminer) + `.env.example` +
   `deploy.sh`/`deploy.ps1` + `scripts/switchover.ps1`; `saas` (**RESTRICTED** — NoMercy Labs only) = the **same
   image** operated as a stateless fleet. Mode is auto-detected at boot; the overrides are `Deployment:Mode` (wins)
   and `App:DeploymentMode`.
2. **SaaS starts cheap on Docker and scales on triggers.** Phase 1 single VM (proxy + N stateless replicas +
   self-managed Postgres+Redis, the opt-in conduit provisioner an `IRunOnceGuard` singleton) → Phase 2 multi-VM + **managed**
   Postgres/Redis + read replica → Phase 3 **Kubernetes (Helm) + HPA + managed services + edge**. Each promotion is
   tied to a watchable trigger (instance CPU saturation, backpressure Amber/Red, tenant count, journal write
   throughput, **MRR vs the phase's bill**) — promote on a real signal, never on vanity. Every phase inherits the
   prior code unchanged.
3. **The bot serves its own frontend (P5).** `UseStaticFiles` + a **scoped SPA fallback** (excluding `/api`,
   `/hubs`, `/health`, public-page roots) serve the wasmJs dashboard (from `wwwroot/`) from the api host; the
   lightweight public pages are API endpoints. The served dashboard is **single-origin** (talks only to `window.location.origin`, no
   CORS for the first-party build). SaaS fronts the static bundle with the proxy/CDN at scale; the contract is
   unchanged.
4. **Self-host advertises on the LAN (P6).** `MdnsAdvertiserHostedService` announces **`_nomnomz._tcp`** (name +
   host + port + `instance`-id TXT) via **Makaretu.Dns** — registered **only** on self-host, **not added** on SaaS.
   It feeds the native app's `Discovered` connection profiles (`frontend.md` §6); web ignores it.
5. **KEK custody: one adapter today, KMS later.** Every mode uses `local_aes` via `OsSecureStoreKeyVault`: the KEK
   is HKDF-derived from `Encryption:Key` when set, else Windows DPAPI (current user, `keys/root-kek.dpapi`), else
   boot fails (macOS/Linux OS-store backends = `S-KEK-LINUX-MAC`). SaaS **may later add `kms_envelope`** (cloud KMS,
   not built) at Phase 3 — a KEK re-wrap, not a data re-encryption, because envelope encryption composes.
6. **Migrate-on-boot + one readiness contract.** Auto-migrate runs after KEK bootstrap and before traffic, against
   the resolved provider's set, under `IRunOnceGuard` (one migrator on full/SaaS, no-op on lite). `/health/ready`
   (DB + migrations + cache/bus + EventSub up) is the single gate the compose healthchecks, deploy scripts, and the
   SaaS rolling proxy all rely on.
7. **Ownership split.** This spec owns the *artifacts, run/first-boot sequences, the SaaS phasing, the static-hosting
   + mDNS hosted services, and the KEK-bootstrap ordering*. The profile axis + probe, the migration discipline +
   guard, the `IKeyVault` adapters + data plane, the stateless topology, and the frontend connection model are owned
   by their existing specs and only referenced here. **No new schema, events, or action keys; one net-new dependency
   (Makaretu.Dns).**

---

<!-- merged-from: design/spec/rollout-updates.md | last change 2026-10-28 -->

# Rollout & Updates — Operational Specification (rulebook)

How NomNomzBot ships changes without downtime: rolling deploys, forward-only **expand-contract** database
migrations, **feature-flag staged rollout**, event-schema evolution via upcasters, and the **zero-friction path
for adding commands/actions**. This is a **rulebook** — it defines *process and discipline*, not new entities,
services, or events. Every mechanism it relies on already exists; this spec is the playbook that composes them.
Closes gap **M3** (`_GAP-AUDIT.md`).

Source of truth: `2026-06-16-deployment-profile.md` (the profile axis), `spec/scaling-qos.md` (stateless
instances, `IRunOnceGuard`), `spec/event-store.md` §3.6 (upcasters), `spec/backend-structure.md` §4–5
(auto-discovery, seed order), `spec/platform-conventions.md` §3.4 (`IFeatureFlagService`) + schema **P.12**
(`DeploymentProfile`) / **P.13** (`FeatureFlag` / `FeatureFlagOverride`), `spec/stream-admin.md` (the flag
admin write surface).

## 0. What this spec owns (and does not)

- **Owns:** the deploy sequence, the migration discipline, the staged-rollout playbook, the event-evolution
  rule, and the "how to add a command/action/projection" path. No schema, no interfaces, no events, no action
  keys.
- **Does not own (references only):** `IFeatureFlagService` + its evaluation precedence + caching
  (`platform-conventions.md` §3.4); the `FeatureFlag`/`FeatureFlagOverride` tables (P.13) + `FeatureFlagChangedEvent`
  (platform-conventions §2); the flag **admin write surface** + `featureflag:write` (stream-admin / Plane-C);
  `IEventUpcaster`/`IEventUpcasterRegistry` (event-store §3.6); the auto-discovery scan (backend-structure §4);
  `DeploymentProfile` (P.12); `IRunOnceGuard` (scaling-qos).

---

## 1. Deploy model — blue/green behind Caddy on compose, restart on desktop

The deploy strategy falls straight out of the stateless design (`scaling-qos.md`): instances hold no
per-tenant state in process, so they are interchangeable and replaceable.

- **Compose deploys (`self_host_full`, and the single-node `saas` shape) — blue/green behind Caddy.** The root
  `docker-compose.yml` has **no `api` service**: Caddy owns the documented host port and fronts two API services,
  `api-blue` and `api-green`; in steady state exactly one runs. `scripts/switchover.ps1` (and the CI `deploy` job,
  which mirrors it over SSH) re-derives the live colour from `docker ps`, brings up the **idle** colour on the new
  image, waits for that colour's **own** `/health/ready` (in-container, not through Caddy), and only then stops the
  old colour with a drain window (SIGTERM → up to 30 s → SIGKILL). Caddy's **active** `/health/ready` poll
  (`Caddyfile`) moves traffic; the script never edits the Caddyfile. If the new colour never becomes ready it is
  stopped and the old one keeps serving — never zero healthy instances. See `deployment-distribution.md` §1.1 / §8.
- **Multi-replica SaaS fleet — rolling update over the stateless pool** (**RESTRICTED** — NoMercy Labs only;
  see `deployment-distribution.md` §1). Replace instances one (or a batch) at a time: the proxy **drains**
  in-flight requests from the target instance (stops routing new ones, lets open ones finish), the instance is
  replaced with the new image, and it only rejoins the pool once its **readiness probe** passes (`/health/ready`).
- **No lost or duplicated events across a handover — `IActiveInstanceGate`.** While two colours overlap, only
  **one** is the active bot. The incoming colour starts as a **standby**: it holds a standby claim, retries the
  chat-ingest lease (`eventsub-chat-ingest`) every 2 s, and does **not** open owner sessions or create/delete
  subscriptions (the gate is closed until `StartAsync` has decided, which is what stopped a token-refresh
  recovery on the incoming colour from deleting the live colour's subscriptions). The outgoing colour closes its
  sockets first and releases the lease only after, so the successor never reads the same chat as the predecessor,
  and it never has to wait out a TTL. The outgoing colour also probes the standby claim at shutdown
  (`HasWaitingSuccessorAsync`): held = blue/green handover, free = a real outage.
- **Conduit mode is OFF by default.** Twitch **conduit** delivery (subscriptions on the deployment's conduit, one
  shard per colour) is **opt-in** via `EventSub:Conduits:Enabled`. Left off, the per-owner WebSocket sessions carry
  everything and the standby gate above is the handover mechanism. It was made opt-in after the first conduit deploy
  (2026-09-29) left the bot deaf for 18 minutes; do **not** describe conduits as what makes a roll lossless until the
  takeover is proven against live Twitch.
- **Desktop (`self_host_lite`) — single-process restart.** One process; a restart is acceptable (a brief gap). On
  restart the WebSocket EventSub transport **reconnects with backoff and re-registers subscriptions** (already in
  `twitch-eventsub.md`), and the app **auto-migrates on startup**. No load balancer, no rolling — stop, swap,
  start.
- **Migrations run before new instances take traffic, under a single migrator** (`IRunOnceGuard`, §2). Because
  every migration is compatible with the previous release (§2), the **old instances keep serving** throughout the rollover —
  that is what makes the roll zero-downtime.

---

## 2. Database migrations — forward-only, expand-contract

The schema evolves by the expand-contract (parallel-change) discipline, as a chain of **incremental migrations in
both assemblies**: Postgres in `NomNomzBot.Infrastructure` (`Platform/Persistence/Migrations`) and SQLite in the
separate `NomNomzBot.Migrations.Sqlite` project. The chain started from one greenfield `..._Initial` migration per
provider (2026-06-29, clean slate, `_BUILD-ORDER.md` Phase 1) and every change since is a new migration added to
**both** sets; this rule governs every change.

**The one rule: a migration must never break the currently-running code.** During a roll, old and new
instances run side by side against one database, so each migration is **additive and compatible with the previous release**.

A schema change that isn't trivially additive is done across **separate releases** (parallel-change):

1. **Expand** (release N) — add the new shape *alongside* the old: new nullable column / new table / new index.
   Old code ignores it; new code can use it. Backfill + (if needed) dual-write the old and new columns.
2. **Migrate** — backfill historical rows; the running code reads new-or-old, writes both.
3. **Contract** (release N+1, *after* every instance runs the new code) — drop/rename the now-unused old
   column. Destructive DDL is **always a later, deliberate migration**, never in the same release that stopped
   using the column.

Mechanics:
- **Two provider migration sets** (Postgres + SQLite) generated from one EF model, kept in sync — migration
  SQL can't be shared, the model can. A migration is **always added to both assemblies**; a SQLite-only migration
  breaks Postgres deploys and vice versa. Each set has its own design-time factory
  (`SqliteDesignTimeDbContextFactory` in the SQLite project), so `dotnet ef` must be pointed at the matching
  project.
- **Auto-migrate on startup** (`IHost.MigrateAsync()` before `RunAsync()`), guarded by **`IRunOnceGuard`** (pg
  advisory lock on SaaS / no-op on self-host) so exactly **one** instance applies migrations while the others
  wait, then all boot against the migrated schema.
- **Never edit a shipped migration** — append a new one. (The `..._Initial` baseline was the only rewritable
  migration, and only until first deploy.)
- **Upgrade proof, not just fresh-install proof.** Unit/integration tests run against an empty database, so a
  migration that only succeeds on a fresh install still passes them and bricks every existing deployment (the S005
  unique-index incident). `scripts/migration-check.ps1` closes that gap (§6).

---

## 3. Event-schema evolution — upcasters, never rewrite history

The `EventJournal` is permanent and append-only (`event-store.md`); a deploy must never rewrite old rows.

- **Additive payload change** (new optional field) — nothing to do; Newtonsoft tolerates missing/extra
  members, old rows deserialize fine.
- **Breaking payload change** — bump the event type's `EventJournal.EventVersion`, register an
  **`IEventUpcaster`** for `(EventType, FromVersion) → FromVersion+1` (event-store §3.6). The
  `IEventUpcasterRegistry` chains `v1 → … → vN` **on read**, so old rows keep their stored version and replay
  always sees the current shape. Upcasters are pure, registered via auto-discovery (§4), `Singleton`.

This is what lets a deploy change an event's shape without breaking replay or any projection.

---

## 4. Adding commands, actions, and projections — zero friction

Two distinct paths, by who's adding what:

- **User-authored** (commands, timers, event responses) — **pure runtime data**. Created/edited through the
  dashboard (`commands-pipelines.md` CRUD), stored as DB rows, **take effect immediately with no deploy**.
- **System-authored** (a new `ICommandAction`, `IProjection`, `ISeeder`, `IEventUpcaster`,
  `IDomainEventHandler`) — **drop a class** implementing the marker interface; the startup **assembly scan**
  (`backend-structure.md` §4) discovers and registers it with the convention lifetime — **no wiring edit**.
  It ships in the next rolling deploy. New `ICommandAction.Type` keys **auto-surface** in the pipeline-builder
  catalog the frontend renders.
- **A new `IProjection` backfills itself** — on first deploy the projection runner sees an empty checkpoint and
  **replays the journal** (`ResetAsync` + catch-up), so a new read model is built from history with **no data
  migration**. (This is why analytics/rewards read models need no backfill script.)
- **A new system action that's risky or incomplete** ships **behind a feature flag** (§5): the class is
  present but gated off, dark-launched, then ramped.

---

## 5. Feature-flag staged rollout (playbook over `IFeatureFlagService`)

Staged rollout uses the existing `IFeatureFlagService` (platform-conventions §3.4) over `FeatureFlag` /
`FeatureFlagOverride` (P.13). This spec defines **how to drive it**, not the service.

**Evaluation is already specified** (§3.4, do not restate divergently): effective state =
*tenant override (unexpired) > global toggle && rollout-% `hash(BroadcasterId, Key)` > tier floor (`MinTierId`)
> deployment-mode gate > consent gate*, cached `ff:{key}:{broadcasterId}` and invalidated by
`FeatureFlagChangedEvent`. **Correctness dependency:** the rollout-% bucket relies on that `hash` being a
**stable, process-independent** hash (e.g. FNV-1a / xxHash of `BroadcasterId + ":" + Key`) — never
`Object.GetHashCode` (randomized per process), or a channel would flap in/out across instances and restarts.

**The ramp (dark-launch → GA):**
1. **Dark-launch** — ship the feature gated: `FeatureFlag` row with `IsEnabledGlobally = false`,
   `RolloutPercentage = 0`. It's deployed but off for everyone.
2. **Internal/beta** — add per-channel `FeatureFlagOverride(IsEnabled = true)` for your own + beta channels
   (the override beats global, so they get it while everyone else stays off).
3. **Ramp** — raise `RolloutPercentage` (1 → 5 → 25 → 100). Deterministic bucketing means a channel that's in
   stays in as the percentage climbs (monotonic, no flapping).
4. **Gate by tier / deployment / consent** where relevant — `MinTierId` for paid features,
   `DeploymentMode = saas` for SaaS-only features, `RequiresConsent` for opt-in betas.
5. **GA** — `IsEnabledGlobally = true`, `RolloutPercentage = 100`; remove the beta overrides.
6. **Kill-switch** — set `IsEnabledGlobally = false` (or a per-channel `Override(IsEnabled = false)`);
   `FeatureFlagChangedEvent` invalidates the cache **live**, so the feature is off within the cache TTL with no
   deploy.

**Gating a feature in code:** the owning service calls `IFeatureFlagService.IsEnabledAsync(key)` (or
`IsEnabledForAsync(key, broadcasterId)` from a background worker) at the feature's entry point; disabled →
return `FEATURE_DISABLED` (or skip the handler). **Admin writes** (set global state / `%` / overrides) go
through stream-admin's admin surface (`featureflag:write`, Plane-C on SaaS / owner on self-host), which emits
`FeatureFlagAdministeredEvent` (audit) + `FeatureFlagChangedEvent` (invalidation) — this spec consumes that
surface, it does not add to it.

---

## 6. The release gate (what is enforced vs what is review-only)

Every release passes this gate before it rolls — the deploy-time complement to the per-slice green bar
(`_BUILD-ORDER.md`). **There is no single automated "release gate" job.** CI (`.github/workflows/ci.yml`) runs the
`test` and `contract` jobs, builds/pushes the image, then the `deploy` job does the blue/green swap; none of them
runs a migration-safety check. The four checks below are therefore split by how they are actually enforced:

1. **Migrations are expand-only** — no `DROP`/`RENAME` of an in-use column in this release (contract steps are
   their own later release). **PR-review only** — nothing checks it mechanically.
2. **Both provider migration sets** (Postgres + SQLite) are generated and apply cleanly. **Partly tooled, not in CI:**
   `scripts/slice-check.ps1` runs csharpier over the generated migrations of both assemblies, and
   `scripts/migration-check.ps1 [-Provider Sqlite|Postgres] [-SeedSql ...]` proves the **upgrade** path — it migrates
   a throwaway database to the *previous* migration, optionally plants rows the newest migration must cope with,
   then applies the newest and reports whether it survived. It checks **one provider per run** and is a local
   script (the `build-server` skill drives it), not a CI job. That a migration exists in **both** assemblies is
   **PR-review only**.
3. **New feature flags default OFF** (`IsEnabledGlobally = false`, `RolloutPercentage = 0`) — every new
   user-facing capability dark-launches. **PR-review only.**
4. **Readiness probe** gates traffic — **enforced by the deploy path**: `scripts/switchover.ps1` (and the CI
   `deploy` job) will not stop the old colour until the idle colour's own `/health/ready` returns 200
   (DB reachable, migrations applied, cache/bus adapters resolved, EventSub transport up), and Caddy only routes
   to a colour that passes it. A failed migration on boot therefore never takes the live colour down.

**Sequence:** build image → start the **idle colour**, which is the **one migrator** (`IRunOnceGuard`) applying
migrations on boot → wait for its `/health/ready` (old colour keeps serving on the schema, which is compatible with the previous release; the
new colour waits as a standby, §1) → **stop the old colour** with a drain window → **post-deploy**, ramp the new
feature flags. A multi-replica fleet rolls one batch at a time (proxy drain + readiness gate). Desktop collapses
this to: stop → start (auto-migrate) → ramp.

---

## 7. Dependencies (from the stack doc)

- **`DeploymentProfile.Mode`** (P.12) — selects the adapter set; chosen at boot. Blue/green comes from the compose
  shape (`caddy` + `api-blue`/`api-green` + `scripts/switchover.ps1`), not from the mode.
- **`IRunOnceGuard`** (scaling-qos) — single migrator during a roll (and the conduit provisioner, **only** when
  `EventSub:Conduits:Enabled` is set — off by default).
- **`IActiveInstanceGate`** (`Application/Common/Interfaces`, implemented by `TwitchEventSubHostedService`) — the
  standby/active signal that keeps two overlapping colours from both reading chat or owning subscriptions (§1).
- **`IFeatureFlagService`** + `FeatureFlag`/`FeatureFlagOverride` (P.13) + `FeatureFlagChangedEvent`
  (platform-conventions §3.4 / §2) — the rollout substrate.
- **`IEventUpcaster` / `IEventUpcasterRegistry`** + `EventJournal.EventVersion` (event-store §3.6) — event
  evolution.
- **Auto-discovery scan** + `ISeeder.Order` (backend-structure §4–5) — drop-a-class extensibility.
- **`ICacheService`** — flag-eval cache + `FeatureFlagChangedEvent` invalidation (owned by platform).
- **Twitch EventSub reconnect/backfill** (twitch-eventsub.md) — survives a desktop restart / an instance roll.
- **`scripts/switchover.ps1`, root `Caddyfile`, `scripts/migration-check.ps1`** — the blue/green driver, its
  ingress, and the upgrade-proof migration check.

---

## 8. Decisions (resolved)

1. **Compose deploys are blue/green behind Caddy** (`scripts/switchover.ps1`: idle colour up → its own
   `/health/ready` → old colour drained; `IActiveInstanceGate` keeps the overlap from double-reading chat);
   **multi-replica SaaS rolls** (drain + readiness-gated, over the stateless pool — NoMercy Labs only);
   **desktop is a single-process restart**. Conduit delivery is opt-in (`EventSub:Conduits:Enabled`, off by default).
2. **Forward-only expand-contract migrations** — additive + compatible with the previous release; destructive DDL
   deferred to a later contract release. Incremental migrations in **both** assemblies (Postgres in Infrastructure,
   SQLite in `NomNomzBot.Migrations.Sqlite`); auto-migrate on startup under `IRunOnceGuard`; shipped migrations are
   never edited; upgrade proof via `scripts/migration-check.ps1` (local, not CI); expand-only and new-flags-OFF are
   PR-review items.
3. **Event evolution via upcasters** — bump `EventVersion` + register an `IEventUpcaster`; journal rows are
   never rewritten; additive changes need no upcaster.
4. **Staged rollout via the existing `IFeatureFlagService`** — dark-launch → beta overrides → ramp `%` →
   tier/deployment/consent gates → GA, with a live kill-switch. Deterministic, process-stable bucketing.
5. **Adding capabilities is zero-friction** — user commands are runtime DB rows (no deploy); system
   actions/projections/upcasters are drop-a-class auto-discovered; new projections backfill via journal
   replay. Risky additions dark-launch behind a flag.
6. **Ownership split:** this spec owns the *playbook*; the feature-flag service/entity/event/admin-surface and
   the upcaster/auto-discovery mechanisms are owned by their existing specs and only referenced here.

---

<!-- merged-from: design/spec/scaling-qos.md | last change 2026-09-30 -->

# Interface Specification — `scaling-qos` Subsystem (SaaS scaling, fairness & QoS)

**Status:** Implementable spec. Code from this directly. **Every item below is a final, binding decision — nothing deferred.**
**Area:** horizontal/vertical scaling model · log-first command/event runtime · per-tenant fair work scheduling · distributed + per-tenant rate limiting · priority lanes · backpressure & load shedding · stateless chat transport · data-tier scaling. The cross-cutting QoS layer that guarantees no single request, channel, or workflow can saturate the system.
**Grounding:** `2026-06-16-deployment-profile.md` (the adapter axis) · `event-store.md` (log-first journal/projections) · `twitch-eventsub.md` (Conduits) · `twitch-helix.md` (`ITwitchRateLimiter`) · `commands-pipelines.md` (pipeline admission/watchdog/budgets) · `code-execution-sandbox.md` (`ScriptResourceBudget`) · `monetization-billing.md` (`TierLimit`).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, NO MediatR/Roslyn; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; Newtonsoft.Json for app JSON. Everything in this spec is **profile-adapter-selected** on the single `DeploymentProfile.Mode` axis (SaaS = Postgres/Redis/distributed; self-host = SQLite/in-process/single-node).

---

## 0. Decisions (all final, binding)

| # | Decision |
|---|---|
| D1 | **Log-first runtime.** Every inbound action (chat command, EventSub event, API mutation, inbound webhook) is: (1) authorized at the edge, (2) appended as a durable `CommandLogEntry` (O(1)), (3) ACKed. Async workers pull lazily, **re-check invariants at processing time**, execute, emit domain events, advance projections. The append is the only synchronous work on the hot path. |
| D2 | **Target: no per-channel stateful connections → no sharding/leasing, fully stateless nodes.** Inbound events ride each platform's app-global push: Twitch EventSub **Conduits** (`twitch-eventsub.md`), Kick webhooks, YouTube Live Chat polling. Chat outbound rides the `IChatProvider` seam (§6), routed per platform by `ChatPlatformRouter` — Twitch via Helix `Send Chat Message` (`user:write:chat`), Kick and YouTube via their chat-send REST — so there is no per-channel chat socket. **Stateless operation is gated on `EventSub:Conduits:Enabled` (default off).** Off: the per-owner EventSub WebSocket sessions carry Twitch ingest, one session per broadcaster user, so a node holds live per-owner state and the node is not stateless. On: two conduit shards carry Twitch ingest (each running instance holds one shard, an app-level socket rather than a per-channel one), and any node serves any channel; horizontal scale = add nodes behind the load balancer. Conduit mode is opt-in because the first conduit deploy (2026-09-29) left the bot deaf for 18 minutes; it becomes the default only after the blue/green takeover is proven against live Twitch. The EventSub webhook controller and HMAC verifier are not built (owner question). |
| D3 | **Stateful in-memory state is a rebuildable cache.** Per-channel runtime state (song fair-queue, pipeline state, trust cache) is always reconstructable from Postgres (`music-sr.md` §3.8 deterministic rebuild). Any node serves any channel; no affinity. |
| D4 | **Distributed rate limiting** via the `IRateLimiter` adapter (Redis SaaS / in-process self-host): a **global Helix client-id bucket** with **per-channel fair sub-budgets**, plus **tier-weighted per-tenant inbound buckets**. |
| D5 | **Per-tenant fair work scheduling** via `IFairWorkScheduler` — Bamo's rank fairness (`IFairQueue<T>`) keyed by `BroadcasterId`, bounded by per-tenant concurrency caps. No channel starves another. |
| D6 | **Three priority lanes** — `critical` (chat replies, moderation actions), `standard` (commands, integrations), `background` (analytics, projection rebuilds, retention). Background sheds first. |
| D7 | **Backpressure, never collapse.** Concrete high-water marks (§5) defer `background`, then shed work beyond a tenant's fair share, then 429 new inbound. The synchronous path is always a bounded append. |
| D8 | **Data tier:** Postgres primary + read replicas (reads/projections via `IReadDbContext` → replica), event journal **partitioned monthly**, Redis cluster for cache/buckets/pub-sub. Tenant isolation by RLS. |
| D9 | **Vertical scaling** is config-tuned density (`Scaling:*` knobs in §9): worker-pool size, DB/Redis pool sizes, batch sizes. Self-host runs one node, vertical-only; SaaS adds nodes horizontally. |
| D10 | Self-host collapses every distributed mechanism to its single-node in-process form via the same boot switch — **identical code paths, one impl swap each.** |
| D11 | **Governing limits principle.** Every quota / rate / throughput / concurrency limit in this spec is a **safety-first baseline that protects the platform** (a hard floor that applies to **all** hosted tenants and can never be exceeded), **plus tier-scaled headroom on top** where the limit is tier-relevant — `base` < `pro` < `premium`. There is no free hosted tier; the hosted tiers are `base`/`pro`/`premium` (`monetization-billing.md`). **Self-host is not tiered — it is sized to its detected host** (CPU cores / memory probed at setup, `platform-conventions.md` / `2026-06-16-deployment-profile.md`), with `-1` (unlimited) on the per-tenant caps since it is single-tenant. Every limit table below reads `base`/`pro`/`premium` (+ self-host = host-sized), never `free`. |

---

## 1. Runtime topology

Three logical tiers, all running the **same binary** (separable by role via config, not by code). The binary is stateless once conduit mode is on (`EventSub:Conduits:Enabled`, D2); until then each node also holds the per-owner EventSub WebSocket sessions:

1. **Edge tier (ingest + API).** Receives HTTP (REST), EventSub notifications (conduit shards when `EventSub:Conduits:Enabled` is on, otherwise the per-owner WebSocket sessions), inbound integration webhooks, and chat events. Does only: authenticate → authorize (Gate-1/Gate-2 or `IPlatformIamService`) → **append `CommandLogEntry`** → ACK. No business logic on the hot path. Scales linearly; behind the load balancer; no sticky sessions.
2. **Worker tier (log-first processors).** Pulls ready `CommandLogEntry` rows via `IFairWorkScheduler`, re-checks invariants, runs the action (pipeline engine, integrations, moderation, economy…), emits domain events, advances projections. Bounded by lane + per-tenant concurrency. Scales by adding workers.
3. **Data tier.** Postgres (primary + replicas), Redis (cluster), object storage (exports/artifacts). §8.

Singletons that must run once cluster-wide (conduit provisioner when conduit mode is on, retention sweep, expiry sweeps) acquire `IRunOnceGuard` (pg `try_advisory_lock` SaaS / no-op self-host) — never sharded, never duplicated.

---

## 2. Log-first command/event pipeline

### 2.1 Entity — `CommandLogEntry` (schema addition, Domain O)

The durable intake record. Append-only; the worker tier's single source of work.

`Id bigint` PK **[APPEND-ONLY, monotonic]** · `BroadcasterId Guid?` (tenant; null = platform op) · `Lane string(10)` [VC:enum `WorkLane`] (`critical`|`standard`|`background`) · `Kind string(40)` (`chat_command`|`eventsub`|`api_mutation`|`webhook_in`|`scheduled`) · `PayloadJson text` **[VC:JSON]** · `SourceEventId Guid?` (FK→`EventJournal.EventId` when raised from an event) · `IdempotencyKey string(120)?` (Unique-filtered) · `Status string(12)` [VC:enum] (`pending`|`claimed`|`done`|`failed`|`dead`) · `Attempts int` · `ClaimedByNode string(64)?` · `ClaimedAt timestamp?` · `VisibleAt timestamp` (delay/retry backoff; index) · `CreatedAt`. **Indexes:** `(Status, Lane, VisibleAt)` (claim scan), `(BroadcasterId, Status)` (fair-share count), partial-unique `(IdempotencyKey) WHERE IdempotencyKey IS NOT NULL`.

> **Relationship to `EventJournal`.** `CommandLogEntry` is the **intake/work** log (commands awaiting processing); `EventJournal` (`event-store.md`) is the **outcome/fact** log (what happened, for replay/projection). A processed command emits one or more journaled events. Replay rebuilds projections from `EventJournal` only; `CommandLogEntry` rows are pruned by retention after `done`.

### 2.2 `ICommandLog` — append + claim

`NomNomzBot.Application/Common/Interfaces/Scaling/ICommandLog.cs`. The append is the hot-path primitive.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Scaling;

public interface ICommandLog
{
    // HOT PATH. Authorizes nothing (caller already did) — durably appends one entry, dedupes on IdempotencyKey,
    // assigns Lane, returns its id. One INSERT under IUnitOfWork. Never blocks on processing.
    Task<Result<long>> AppendAsync(CommandLogAppend entry, CancellationToken ct = default);

    // Claims up to `max` ready entries for `nodeId` honoring fair scheduling (§3): sets Status=claimed,
    // ClaimedByNode/At, bumps Attempts. Atomic (Redis SaaS / UPDATE…RETURNING self-host). The ONLY worker entry point.
    Task<Result<IReadOnlyList<CommandLogEntryDto>>> ClaimAsync(string nodeId, WorkLane lane, int max, CancellationToken ct = default);

    // Marks an entry done. On failure: re-queue with exponential backoff (VisibleAt = now + 2^Attempts·base, capped),
    // or Status=dead after MaxAttempts → dead-letter (surfaced to ops; emits CommandDeadLetteredEvent).
    Task<Result> CompleteAsync(long entryId, CommandOutcome outcome, CancellationToken ct = default);
}
```

`CommandLogAppend(Guid? BroadcasterId, WorkLane Lane, string Kind, string PayloadJson, Guid? SourceEventId, string? IdempotencyKey)`; `CommandOutcome(bool Success, string? FailureReason, bool Retryable)`. `MaxAttempts = 8`, backoff base `2s`, cap `5m` (config `Scaling:Retry:*`).

### 2.3 Worker host — `LogProcessorHostedService`

One `IHostedService` per node; runs `WorkerCount` (config) concurrent loops **per lane** (critical loops > standard > background). Each loop: `ClaimAsync(lane)` → dispatch to the registered `ICommandHandler` for `Kind` → `CompleteAsync`. Fail-closed: an unhandled `Kind` ⇒ `CompleteAsync(Retryable:false)` → dead-letter. Re-checks invariants (permission still valid, queue still open, balance still sufficient) **at processing time**, since state may have changed since append (D1).

---

## 3. Per-tenant fair work scheduling

### 3.1 `IFairWorkScheduler`

`NomNomzBot.Application/Common/Interfaces/Scaling/IFairWorkScheduler.cs`. Decides **which tenant's** entry a free worker slot serves next, so a high-volume channel cannot monopolize the pool. Backs `ICommandLog.ClaimAsync`.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Scaling;

public interface IFairWorkScheduler
{
    // Returns the next BroadcasterIds to serve for `lane`, fairly ordered: tenants with the FEWEST in-flight
    // (claimed, not done) entries first — Bamo's rank fairness (IFairQueue) keyed by BroadcasterId — skipping any
    // tenant already at its per-tenant concurrency cap (§3.2). Pure ordering decision; ICommandLog does the claim.
    Task<Result<IReadOnlyList<Guid?>>> NextTenantsAsync(WorkLane lane, int slots, CancellationToken ct = default);

    // Current in-flight (claimed) count for a tenant in a lane — drives the cap check + observability.
    Task<Result<int>> InFlightAsync(Guid? broadcasterId, WorkLane lane, CancellationToken ct = default);
}
```

**Algorithm.** Group ready entries by `BroadcasterId`; order tenants by ascending in-flight count then oldest-waiting (`IFairQueue<Guid>` rank = tenant's in-flight + 1, FIFO within rank). If N channels each have work, all N get a slot before any channel gets a 2nd — identical fairness to the song queue (`music-sr.md` §3.8), applied to work. In-flight counts are tracked in Redis (`scaling:inflight:{lane}:{tenant}`, SaaS) / in-memory (self-host).

### 3.2 Per-tenant concurrency caps (tier-weighted)

Max concurrent `claimed` entries per tenant per lane. Per D11 this is a **safety baseline (no hosted tenant may exceed it) plus tier-scaled headroom** (`base` < `pro` < `premium`). A tenant at its cap is skipped by `NextTenantsAsync` until a slot frees. From `IBillingService.GetEntitlementAsync` (`monetization-billing.md`); `TierLimit` key **`worker_concurrency`**:

| Tier | `worker_concurrency` (concurrent claimed entries) |
|---|---|
| Base | 5 |
| Pro | 15 |
| Premium | 40 |
| Self-host | `-1` (unlimited — single tenant, host-sized pool) |

Global ceiling = `Scaling:WorkerCount × NodeCount`; the fair scheduler distributes it. Critical lane reserves `Scaling:CriticalReserveFraction = 0.5` of slots so chat/mod latency is never blocked by a `background` storm.

---

## 4. Rate limiting — `IRateLimiter`

### 4.1 Interface

`NomNomzBot.Application/Common/Interfaces/Scaling/IRateLimiter.cs`. One abstraction, two scopes (outbound Helix coordination + inbound tenant limits), two impls.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Scaling;

public interface IRateLimiter
{
    // Atomically tries to consume `cost` tokens from the named bucket (token bucket; refill = Limit/Window).
    // Returns Allowed + RetryAfter when denied. SaaS: a single Redis Lua script (atomic across nodes).
    // Self-host: in-process System.Threading.RateLimiter. NEVER a read-modify-write race.
    Task<Result<RateDecision>> TryAcquireAsync(RateBucketKey bucket, int cost = 1, CancellationToken ct = default);
}

public sealed record RateBucketKey(string Scope, string Id, int Limit, TimeSpan Window);
public sealed record RateDecision(bool Allowed, int Remaining, TimeSpan RetryAfter);
```

### 4.2 Outbound — global Helix coordination

The Twitch Helix limit is **per client-id (≈800 points / 60 s)**, shared by every channel. `ITwitchRateLimiter` (`twitch-helix.md`) becomes a **thin caller of `IRateLimiter`** on SaaS (Redis), in-process on self-host:

- **Global bucket** `helix:app` — `Limit = 720` (90 % of 800, headroom), `Window = 60s`. Every Helix call acquires here.
- **Per-channel sub-budget** `helix:ch:{broadcasterId}` — `Limit = max(8, floor(720 / activeChannels))`, `Window = 60s`. Caps any one channel's share so it cannot drain the global bucket or trip a 429 for others. `activeChannels` recomputed each minute from `IChannelRegistry`.
- **Priority:** `TwitchCallPriority.UserTriggered` calls acquire ahead of `Background` (two-band wait queue inside `TwitchRateLimiter`). A real 429 → exponential backoff + `TwitchHelixRateLimitedEvent(WasHardLimited:true)`.

### 4.3 Inbound — per-tenant tier-weighted buckets

Applied at the edge (D1) before append. Over-limit ⇒ `429` + `Retry-After`. Per D11 each row is a **safety baseline (applies to every hosted tenant) plus tier-scaled headroom** (`base` < `pro` < `premium`); self-host is host-sized (`-1`, single tenant). `TierLimit` keys; buckets `in:{scope}:{broadcasterId}`:

| Scope (`TierLimit` key) | Base | Pro | Premium | Self-host | Window |
|---|---|---|---|---|---|
| `rate_api_per_min` | 300 | 1 200 | 3 000 | `-1` | 60 s |
| `rate_command_per_min` | 120 | 600 | 2 000 | `-1` | 60 s |
| `rate_webhook_in_per_min` | 300 | 1 200 | 6 000 | `-1` | 60 s |
| `rate_song_request_per_min` | 30 | 60 | 120 | `-1` | 60 s |

`-1` ⇒ `IRateLimiter` short-circuits `Allowed=true` (self-host, single tenant). Platform/IAM endpoints are exempt (operator plane).

---

## 5. Backpressure & load shedding

Continuous, automatic, three-stage — driven by two live signals: **lane depth** (`COUNT(*) WHERE Status=pending` per lane, cached 1 s) and **worker saturation** (`claimed / capacity`).

| Stage | Trigger (high-water) | Action | Recovery (low-water) |
|---|---|---|---|
| **Green** | saturation < 0.85 | normal — all lanes drain | — |
| **Amber** | saturation ≥ 0.85 **or** `critical` depth > 1 000 | `background` lane paused (projection rebuilds, analytics, retention defer); standard + critical unaffected | saturation < 0.70 |
| **Red** | saturation ≥ 0.95 **or** `critical` depth > 5 000 | shed: tenants beyond their fair share get `standard` work deferred; **inbound 429** for any tenant over its §4.3 bucket; critical still drains (its reserved fraction, §3.2) | saturation < 0.80 |

Thresholds are `Scaling:Backpressure:*` config. State (`green`/`amber`/`red`) is published to `IEventBus` (`SystemPressureChangedEvent`) and the admin dashboard. **Critical lane is never shed** — chat replies and moderation actions always process; their reserved slots (§3.2) guarantee it. No request type ever blocks the synchronous append path (it is a single bounded INSERT).

---

## 6. Chat transport — `IChatProvider` / `IChatPlatform` / `ChatPlatformRouter`

`NomNomzBot.Domain/Chat/Interfaces/IChatProvider.cs`, `IChatPlatform.cs`; implementations in `NomNomzBot.Infrastructure/Chat/`. Outbound chat + moderation with **no per-channel connection on any profile**. One channel has many platform connections (PRODUCT-ALIGNMENT D1), so one router selects the platform on every send. There is no transport axis per deployment profile. Two routing keys exist:

- **Tenant-keyed (`IChatProvider`).** Used by sends with no inbound message to answer: pipelines, timers, announcements, the dashboard composer. The router picks the platform from the tenant channel's `Channel.Provider` (cached per scope; a null provider means Twitch).
- **Origin-keyed (`IInboundOriginChatSender`).** Used by the hot chat path to answer on the platform an inbound message arrived on (a command typed on Kick is answered on Kick, never on the channel's primary platform).

```csharp
namespace NomNomzBot.Domain.Chat.Interfaces;

// Tenant-keyed chat + moderation. broadcasterId is the tenant Guid; the implementation resolves the channel's
// platform connection before any API call. Send methods return false when the message could NOT be sent (no
// connection, dead token, platform rejected) and never throw for an expected send failure.
public interface IChatProvider
{
    Task<bool> SendMessageAsync(Guid broadcasterId, string message, CancellationToken cancellationToken = default);
    // As the streamer's own account even when a dedicated bot account is connected (e.g. sub-only emotes the bot cannot render).
    Task<bool> SendMessageAsBroadcasterAsync(Guid broadcasterId, string message, CancellationToken cancellationToken = default);
    Task<bool> SendReplyAsync(Guid broadcasterId, string replyToMessageId, string message, CancellationToken cancellationToken = default);
    Task TimeoutUserAsync(Guid broadcasterId, string userId, int durationSeconds, string? reason = null, CancellationToken cancellationToken = default);
    Task BanUserAsync(Guid broadcasterId, string userId, string? reason = null, CancellationToken cancellationToken = default);
    Task<ChatUnbanOutcome> UnbanUserAsync(Guid broadcasterId, string userId, CancellationToken cancellationToken = default);
    Task DeleteMessageAsync(Guid broadcasterId, string messageId, CancellationToken cancellationToken = default);
}

// NotFound = nothing to lift (not an error); Failed = the unban did not go through.
public enum ChatUnbanOutcome { Success, NotFound, Failed }

// One platform's chat surface: the full IChatProvider set plus the Channel.Provider key it serves.
public interface IChatPlatform : IChatProvider
{
    string Provider { get; }    // "twitch", "kick", "youtube"
}

// --- NomNomzBot.Application/Chat/Services/IInboundOriginChatSender.cs (namespace NomNomzBot.Application.Chat.Services) ---
// Answers on the platform an inbound message arrived on. An unregistered provider is an honest failure
// (Result error code "unsupported_provider"), never a silent fall-through to Twitch.
public interface IInboundOriginChatSender
{
    Task<Result> SendMessageAsync(Guid broadcasterId, string provider, string message, CancellationToken cancellationToken = default);
    Task<Result> SendReplyAsync(Guid broadcasterId, string provider, string replyToMessageId, string message, CancellationToken cancellationToken = default);
}
```

- **Implementations (every profile, stateless — any node sends for any channel):** `HelixChatProvider` (Twitch — Helix `chat/messages` with `user:write:chat`, moderation via the Helix moderation endpoints, rate-limited via §4.2), `KickChatPlatform` (Kick Public API chat-send + moderation), `YouTubeChatPlatform` (Live Chat send + moderation). Registered as a scoped multi-bound `IChatPlatform` set. **No X chat platform exists yet**; a channel whose `Channel.Provider` names an unregistered platform gets no send (below).
- **`ChatPlatformRouter`** is the registered `IChatProvider` **and** `IInboundOriginChatSender` — one scoped instance behind both interfaces, so one per-request provider and prefix cache. A provider with no registered `IChatPlatform` is logged as a warning and the operation is dropped (`false` / `ChatUnbanOutcome.Failed`, or `unsupported_provider` on the origin-keyed path). It never falls through to Twitch. There is no fan-out method: a send with no inbound origin reaches the platform named by the tenant's `Channel.Provider` only.
- **Send pipeline (router, every message send).** In order: (1) the bot-line prefix, below; (2) `BotEmittedLine.Stamp`, an invisible loop-guard marker on every bot line (`OperatorChatSender`, a human operator's own composer send, is a separate path and is never stamped); (3) `IOutboundChatShaper.Shape` — chunks the line at word boundaries to the platform's visible-character budget from `ChatPlatformLineLimits` (**Twitch 500, Kick 500, YouTube 200, X/`twitter` 280**, unknown provider 500) and appends a zero-width variation marker when the line repeats the previous one verbatim on that queue; (4) `IChatSendQueue.EnqueueAsync` — see below. A chunk the platform rejects is logged and folds the whole call to `false`; a partially delivered line never reports success.
- **Pacing — `TokenBucketChatSendQueue` (singleton, in-process).** One token bucket per `{broadcasterId}:{provider}`. Default capacity 20 tokens refilled over 30 s (the Twitch non-moderator limit). A send waits for a token and is never dropped. Concurrent sends with the same coalesce key (same channel, platform, and text, plus the parent id for replies) join one in-flight send instead of posting the same line N times. The bucket is per node and not role-aware: it is not yet an `IRateLimiter` caller (§4), it has no separate moderator budget, and it has no queue-wait cap or typed `RATE_LIMITED` result.
- **Bot-line prefix (PRODUCT-ALIGNMENT D5).** `Channel.BotLinePrefix` (`[MaxLength(16)]`; a short marker such as `*` or one emoji; null or empty = none) is a visible, opt-in courtesy marker. The router prepends it to the message body **before** shaping, so it appears exactly once, on the first chunk, and counts toward the platform's character budget. It is skipped for `SendMessageAsBroadcasterAsync` (that is the streamer's own voice) and skipped when a dedicated bot account is connected (an active per-channel `ChannelBotAuthorization`, or a connected shared platform `BotAccount`), because that account's own username already tells viewers apart. It is resolved once per tenant per scope. It is separate from the invisible `BotEmittedLine` marker, which applies to every bot line.
- Chat **read** is the platform's push/poll ingest (Twitch EventSub `channel.chat.message` on the bot's `user:read:chat`; Kick `chat.message.sent` webhook; YouTube Live Chat polling) — one ingest seam per platform (`twitch-eventsub.md` §3.1 `IEventSource`).

Registered once (§9); there is no profile-selected transport.

---

## 7. Data-tier scaling

- **`IReadDbContext`** — a read-only `DbContext` bound to the **Postgres read-replica** connection (SaaS) / the same SQLite file (self-host). All projection reads, dashboard queries, leaderboards, and list endpoints use `IReadDbContext`; writes use `IApplicationDbContext` (primary). Reads scale with replicas; the primary handles only writes + the log append.
- **Event journal partitioning** — `EventJournal` and `CommandLogEntry` are **range-partitioned monthly** on `CreatedAt` (Postgres declarative partitioning, SaaS); old partitions detached/archived by retention (`gdpr-crypto.md` `IRetentionService`). Self-host (SQLite) is unpartitioned (single streamer volume is small).
- **Redis cluster** — cache (`ICache`), rate buckets (§4), fair-scheduler in-flight counters (§3), pub-sub (`RedisEventBus`). Keys are tenant-prefixed; no cross-slot multi-key ops.
- **Connection pooling** — `Scaling:Db:MaxPool` (default 100/node), `Scaling:Redis:MaxPool` (default 50/node), Npgsql multiplexing on.

---

## 8. Per-unit resource budgets — `LimitedResourceRegistry` (as shipped)

This subsystem owns the *between-tenant* fairness (§3–§5); the *within-unit* ceilings on countable/meterable resources are owned by one declaration point, `LimitedResourceRegistry` (`NomNomzBot.Application/Contracts/Billing/`). Every limited resource declares a **key** and a **`ResourceClass`**, and the class — not the resource's identity — decides whether it ever carries a tier ceiling. This is the design's core, driven by the owner's binding governance: **limits exist to recover real marginal cost, never to manufacture upsell pressure.**

### 8.1 The two `ResourceClass` values

- **`NEAR_FREE`** — the resource is one cheap DB row (commands, timers, event responses, response variations). It gets a **generous safety floor against abuse** and **never a paid ceiling**. Advertising a paid gate on a resource that costs the platform nothing to serve is a thing this project does not ship. The billing seeder no longer writes per-tier rows for `NEAR_FREE` keys (12 rows removed) — the tier catalogue no longer advertises a limit nothing enforces.
- **`COST_DRIVING`** — the resource maps to a real bill, so it is **tier-scaled** (`base` < `pro` < `premium`, D11): `tts_max_characters`, `sandbox_exec_ms`, `sound_clip_storage_bytes`, `channel_asset_storage_bytes`. These read the same `TierLimit` rows as §3.2/§4.3, sourced from `IBillingService.GetEntitlementAsync` (`monetization-billing.md`).

`[CountedResource]` marks the entities that count against a registry key. A **reflection guard** fails the build when a `[CountedResource]`-marked entity has no matching registry entry — the resource inventory is enumerated structurally off the codebase, never from a hand-maintained list, so a new countable entity cannot silently ship unmetered.

### 8.2 Enforcement path — one method, write and read agree

Enforcement happens at the **write path** through `IResourceQuotaService.GetCurrentCountAsync`, and `GET /api/v1/billing/usage` (Gate-2 `billing:read`) **reports through the same method** — the number a user is shown can never disagree with the number that refuses them. The storage write paths (sound clips, channel assets) are wired to the same service, with a **per-file size cap kept as an abuse guard that survives any tier** (it is not a `TierLimit` row — it applies uniformly).

**Self-host enforces only the safety baseline** (the `NEAR_FREE` abuse floor, and the `COST_DRIVING` per-execution/per-file guards) — **never a commercial ceiling** — because self-host runs on the operator's own hardware and there is no bill to protect.

### 8.3 Explicitly not metered (known gaps, not oversights)

- **Bandwidth / egress** — no request-byte counter exists anywhere in the stack. Not metered.
- **Retained `EventJournal` rows** — no retention policy exists to hang a limit on (§7 partitioning is storage layout, not a retention/eviction policy). Not metered.

Both are recorded here as known gaps rather than implied coverage; closing either is a separate, undecided piece of work with no fork to resolve today.

### 8.4 Dashboard surface

The dashboard's resource-limits section renders "X of Y used" from real counts returned by `GET /api/v1/billing/usage`. `NEAR_FREE` floors render as **abuse guards with no upgrade prompt** (there is nothing to upgrade). Create surfaces disable at-limit **with the reason** and warn when approaching the limit. A missing/failed usage report **never blocks a create** — it fails open, consistent with the platform's backpressure posture (§5: no request type blocks on a non-critical dependency being unavailable).

### 8.5 Still owned by their subsystems

The following remain **mandatory prerequisites** of this design, owned and detailed by their own specs; this section only states how they plug into `LimitedResourceRegistry`'s class split:

- **Pipeline** (`commands-pipelines.md` §3.3): per-channel + global concurrency admission, wall-clock-including-host watchdog, host-call budget, step-count cap, cumulative `Wait` cap. A runaway workflow self-terminates. Not a `LimitedResourceRegistry` key — an admission control, not a count.
- **Sandbox** (`code-execution-sandbox.md`): `ScriptResourceBudget` (CPU/mem/wall-clock), distributed admission, egress caps. A runaway `run_code` self-terminates. `sandbox_exec_ms` is `COST_DRIVING` (§8.1) — both the `TierLimit` quota and the per-execution `ScriptResourceBudget` scale with tier; self-host is host-sized (`-1` quota, budget from detected host capacity). The per-execution clamp values and the reserve-then-settle metering remain owned by `code-execution-sandbox.md` / `custom-code.md`.
- **Webhooks** (`webhooks.md`): payload size cap, pre-resolution rate limit (an `IRateLimiter` caller, §4), retry/dead-letter, self-amplification guard.
- **Regex** (`commands-pipelines.md` §6.4): `NonBacktracking` + ~50 ms match timeout.

A single request/workflow is bounded by these; a single channel is bounded by §3.2 caps + §4.3 buckets + §8's resource registry; the platform is bounded by §5 backpressure. The layers compose — no escape hatch.

---

## 9. DI registration & profile adapters

`NomNomzBot.Infrastructure/DependencyInjection.cs`, on the `DeploymentProfile.Mode` switch (mirrors DB/cache/bus/executor selection). The seven abstractions each have exactly two impls:

```csharp
// Log-first runtime (both profiles — same code, different store via IApplicationDbContext provider)
services.AddScoped<ICommandLog, CommandLog>();
services.AddHostedService<LogProcessorHostedService>();

if (profile.Mode == DeploymentMode.Saas)
{
    services.AddSingleton<IRateLimiter, RedisRateLimiter>();            // Redis Lua token buckets
    services.AddScoped<IFairWorkScheduler, RedisFairWorkScheduler>();  // Redis in-flight counters
    services.AddScoped<IReadDbContext>(sp => sp.GetRequiredService<ReplicaDbContextFactory>().Create());
}
else
{
    services.AddSingleton<IRateLimiter, InProcessRateLimiter>();       // System.Threading.RateLimiter
    services.AddScoped<IFairWorkScheduler, InProcessFairWorkScheduler>();
    services.AddScoped<IReadDbContext>(sp => (IReadDbContext)sp.GetRequiredService<IApplicationDbContext>());
}

// Chat send is profile-independent — one stateless IChatPlatform per platform behind the router (§6), registered once.
services.AddSingleton<IOutboundChatShaper, OutboundChatShaper>();
services.AddSingleton<IChatSendQueue, TokenBucketChatSendQueue>();
services.AddScoped<IChatPlatform, HelixChatProvider>();
services.AddScoped<IChatPlatform, YouTubeChatPlatform>();
services.AddScoped<IChatPlatform, KickChatPlatform>();
services.AddScoped<ChatPlatformRouter>();
services.AddScoped<IChatProvider>(sp => sp.GetRequiredService<ChatPlatformRouter>());
services.AddScoped<IInboundOriginChatSender>(sp => sp.GetRequiredService<ChatPlatformRouter>());

// Cluster-singleton guard (pg advisory lock SaaS / no-op self-host) — provisioner, sweeps
services.AddSingleton<IRunOnceGuard>(/* profile-selected */);

// EventSub conduit mode — the precondition for stateless nodes (D2). Off by default: without it the
// per-owner WebSocket sessions carry Twitch ingest. The coordinator is not registered when the flag is off.
if (configuration.GetValue<bool>("EventSub:Conduits:Enabled"))
    services.AddSingleton<IEventSubConduitShardCoordinator, EventSubConduitShardCoordinator>();
```

**Stateless-node gate:** `EventSub:Conduits:Enabled` (default `false`) — horizontal scale-out with any-node-serves-any-channel holds only when it is on (D2). **Vertical knobs (`appsettings`, `Scaling:` section):** `WorkerCount` (per-lane loop count, default 8/4/2 critical/standard/background), `CriticalReserveFraction` (0.5), `Db:MaxPool` (100), `Redis:MaxPool` (50), `Backpressure:{AmberSat:0.85, RedSat:0.95, CriticalDepthAmber:1000, CriticalDepthRed:5000}`, `Retry:{MaxAttempts:8, BaseSeconds:2, CapSeconds:300}`. **Self-host worker-pool / concurrency defaults are sized at first run to the detected host capabilities (CPU cores, memory) by the setup host-capabilities probe (`platform-conventions.md` / `2026-06-16-deployment-profile.md`), honoring any explicit `Scaling:*` override**; SaaS nodes are sized up + replicated.

---

## 10. Dependencies

| Use | Package / API | Party |
|---|---|---|
| Distributed buckets + counters + locks | `StackExchange.Redis` 2.13.17 (Lua `EVALSHA` for atomic token bucket) | 3rd (existing) |
| In-process limiter (self-host) | `System.Threading.RateLimiter` (in-box .NET 10 BCL) | 1st |
| Fair ordering | existing `NomNomzBot.Domain.Interfaces.IFairQueue<T>` (`music-sr.md` §3.8 reuse) | 1st |
| Persistence / partitioning | `Microsoft.EntityFrameworkCore` 10.0.9 (+ Npgsql declarative partitioning / Sqlite) | 2nd/3rd |
| Cluster-singleton | pg `pg_try_advisory_lock` via `IRunOnceGuard` (existing) | — |
| Chat send | hand-rolled platform clients (`IChatPlatform` → `HelixChatProvider` / `KickChatPlatform` / `YouTubeChatPlatform` behind `ChatPlatformRouter`), every profile | 1st |
| Events | in-box `IEventBus` (`SystemPressureChangedEvent`, `CommandDeadLetteredEvent`) | 1st |

**No new third-party dependency** beyond the already-accepted stack. Every distributed mechanism degrades to an in-process equivalent on self-host through the single boot switch.

---

<!-- merged-from: design/2026-06-16-stack-and-dependencies.md | last change 2026-10-28 -->

# Stack & Dependencies — Decision Document

Source: lead-architect synthesis of 12 per-subsystem research findings, 2026-06-16. Version/CVE/license facts verified against NuGet, GitHub advisories, and vendor security bulletins on 2026-06-16 (see Sources per subsystem). This is the binding dependency policy for the backend.

## Governing rule

**Use as few third-party packages as possible.** Microsoft / .NET-Foundation-adjacent packages are treated as **second-party** and are acceptable by default. Every genuine **third-party** dependency must *earn its place*. Hard caveat that overrides minimalism: **do not hand-roll crypto, auth, or the sandbox boundary** — for those, a vetted dependency beats homegrown code.

Party legend: **1st** = our own code / in-box BCL; **2nd** = Microsoft or .NET-Foundation-governed (Asp.Versioning, OpenTelemetry, Polly, xUnit); **3rd** = genuine external maintainer.

Profile axis (drives every swappable adapter, per `2026-06-16-deployment-profile.md`): **lite** = SQLite + in-memory cache/bus + WebSocket EventSub, no Docker; **full/SaaS** = Postgres + Redis + conduits/webhooks. One boot-time `App__DeploymentMode` switch reconfigures DB provider, cache/pub-sub, EventSub transport, code executor, token vault.

---

## 1. Master dependency table

Versions are **not** recorded here: `server/Directory.Packages.props` is the single source of truth for every package version. The *Security floor / pin* column lists only a version that a CVE or a deliberate hold makes binding; a `—` means no floor beyond what the props file already pins.

### 1a. Second-party (Microsoft / .NET Foundation) — taken freely

| Name | Party | Security floor / pin | License | Known CVEs | Maintenance | Why it earns its place |
| ------ | ------- | --------- | --------- | ----------- | ------------- | ------------------------ |
| Microsoft.AspNetCore.* (host, MVC controllers, CORS, RateLimiting, OutputCaching, HealthChecks, ProblemDetails) | 2nd | — | MIT | DataProtection transitive — see below | .NET 10 servicing train | Host needs are nearly 100% in-box; controllers fit the per-action authz ladder |
| Microsoft.AspNetCore.OpenApi | 2nd | — | MIT | none | 2026-06-09 | OpenAPI 3.1 generation; MS replacement for Swashbuckle |
| Asp.Versioning.Mvc + .Mvc.ApiExplorer | 2nd (.NET Foundation) | — | MIT | none | GA 2026-04-21 | De-facto API versioning; already wired (must add `AddApiExplorer()`) |
| Microsoft.AspNetCore.DataProtection | 2nd | **≥ 10.0.7 REQUIRED** | MIT | **CVE-2026-40372 (CVSS 9.1)** in 10.0.0–10.0.6 — **platform-scoped** (see below) | OOB patch 2026-04 | Underpins cookie/token protection; verify resolved ≥10.0.7 + rotate key ring (rotation required only where the affected config applies) |
| Microsoft.AspNetCore.Authentication.JwtBearer | 2nd | — | MIT | none direct | .NET 10 train | Inbound JWT resource-server validation |
| Microsoft.AspNetCore.Authentication.OpenIdConnect | 2nd | — | MIT | none direct | .NET 10 train | OIDC *client* / SSO relying party; auto-fetches peer JWKS |
| Microsoft.IdentityModel.JsonWebTokens (+ .Tokens) | 2nd | — | MIT | none on 8.19.1 | active | Modern JWT create/validate — **replaces** legacy `System.IdentityModel.Tokens.Jwt` |
| Microsoft.EntityFrameworkCore | 2nd | — | MIT | none | monthly patch | Core ORM; EF10 **named query filters** = soft-delete + tenant isolation natively |
| Microsoft.EntityFrameworkCore.Sqlite + Microsoft.Data.Sqlite | 2nd | — | MIT | engine CVE — see SQLitePCLRaw | .NET 10 train | Self-host (lite) provider; no server, no Docker |
| SQLitePCLRaw.bundle_e_sqlite3 | 2nd | **pin ≥ 3.0.3** (package version; bundles engine 3.50.4.5) | Apache-2.0 | bundles SQLite — **CVE-2025-6965** (CVSS up to 9.8) if engine < 3.50.2 | MS/Eric Sink | Carries native SQLite; explicit pin forces patched engine. NB: `3.0.3` is the *package* version (2026-05-07), not the engine version |
| Microsoft.Extensions.Caching.Hybrid | 2nd | — | MIT | none | active | L1(+L2 Redis) cache behind `ICacheService`; stampede protection + tag invalidation free |
| Microsoft.Extensions.Caching.StackExchangeRedis | 2nd | — | MIT | none | .NET 10 train | IDistributedCache Redis L2 (SaaS); pulls StackExchange.Redis transitively |
| Microsoft.AspNetCore.SignalR.StackExchangeRedis | 2nd | — | MIT | none in pkg (server Redis is infra) | 2026-06-09 | SaaS-only SignalR backplane; self-host uses none |
| Microsoft.AspNetCore.SignalR.Protocols.MessagePack | 2nd | — | MIT | none in pkg; heed MessagePack DoS advisory | 2026-06-09 | Compact frames for high-volume chat/event fan-out; JSON stays enabled too |
| MessagePack (MessagePack-CSharp) | 2nd-adjacent | ≥ 2.5.301 (transitive) | MIT | GHSA-4qm4-8hg2-g2xm DoS (patched ≥2.5.301); **never enable Typeless** | active | Serializer behind `AddMessagePackProtocol`; keep default safe resolver |
| Microsoft.Extensions.Http.Resilience | 2nd | — | MIT | none | 2026-06-09 | Retry/circuit-breaker/timeout on Helix `HttpClient` (Polly v8); **don't hand-roll a breaker** |
| Polly / Polly.Core (App-vNext) | 2nd (.NET Foundation) | — | BSD-3 | none | .NET Foundation | Engine under MS.Resilience; `Polly.Core` is also referenced directly by Infrastructure for the shared resilience pipelines (`ResiliencePolicies`) |
| System.Security.Cryptography (AesGcm, HKDF, RNG, HMACSHA256, CryptographicOperations) | 2nd | — | MIT | none on current line; `AesGcm(byte[])` now marked obsolete — pass `tagSizeInBytes:16` | dotnet/runtime | All crypto **primitives** for the token vault; only glue is hand-rolled |
| System.Security.Cryptography.ProtectedData | 2nd | — | MIT | none | 2026-06-09 | Windows DPAPI KEK-at-rest (opt-in hardening; machine-bound, not the default) |
| Azure.Security.KeyVault.Keys | 2nd | — | MIT | none current | 2026-05-06 | SaaS-only KEK custody (WrapKey/UnwrapKey, Managed-HSM, EU residency) |
| OpenTelemetry.Extensions.Hosting / .Exporter.OpenTelemetryProtocol | 2nd (.NET Foundation/CNCF) | — | Apache-2.0 | none | 2026-06-10 | Logs+traces+metrics export pipeline; default in .NET 10 / Aspire ServiceDefaults |
| OpenTelemetry.Instrumentation.AspNetCore / .Http / .Runtime | 2nd | — | Apache-2.0 | none | 2026-04-21 | Auto request/dependency/runtime telemetry |
| Npgsql.OpenTelemetry | 2nd | — | PostgreSQL | none | 2026-03-12 | DB-command spans (Postgres profile); stable alt to beta EFCore instrumentation |
| System.Threading.RateLimiter / Channels / PeriodicTimer / Net.WebSockets / Net.Http | 1st (in-box) | — | MIT | none | in-box | Adaptive throttle, fire-and-forget queue, recurring ticks, EventSub WS, Helix client |
| Microsoft.AspNetCore.Mvc.Testing | 1st (MS) | — | MIT | none | .NET 10 train | `WebApplicationFactory<Program>` for full-stack auth/tenant/middleware tests |
| Microsoft.AspNetCore.TestHost | 2nd (MS) | — | MIT | none | .NET 10 train | In-memory test server for the API tests (`NomNomzBot.Api.Tests`) |
| Microsoft.Extensions.TimeProvider.Testing | 2nd (MS) | — | MIT | none | Microsoft.Extensions train | `FakeTimeProvider` for deterministic clock-driven tests (cooldowns, token expiry, schedulers) |
| Microsoft.Playwright (+ .Xunit) | 2nd (MS) | — | MIT | none | Microsoft; lockstep release train | Black-box end-to-end harness (`NomNomzBot.E2E.Tests`) that drives a running instance in a real browser. Test-only; never shipped |
| Microsoft.Testing.Extensions.CodeCoverage | 1st/2nd (MS) | — | MIT-style | none | 1st-party | MTP-native coverage (`dotnet test --coverage`); replaces incompatible coverlet.collector |

### 1b. Third-party — deliberately accepted (each earns its place)

| Name | Party | Security floor / pin | License | Known CVEs | Maintenance | Why it earns its place |
| ------ | ------- | --------- | --------- | ----------- | ------------- | ------------------------ |
| **Npgsql.EntityFrameworkCore.PostgreSQL** (+ **Npgsql**) | 3rd (MS-adjacent — EF team's PG lead) | — | PostgreSQL License (OSI permissive) | none on 10.x (driver CVE-2024-32655 fixed in 8.0.3) | active, 2026-05-27 | **Sole** credible PG EF provider; MS ships none. Enables SaaS Postgres + RLS |
| **StackExchange.Redis** | 3rd (MIT; pulled transitively by MS pkgs) | hold on the 2.x line (Resolved decision 5) | MIT | **none against the client**; the 2025-26 CVSS-10 RCEs are Redis **server** bugs | 2026-05-27; ~1.1B downloads | The .NET Redis client; required by HybridCache L2, SignalR backplane, run-once lock. Not a *new* owner dep |
| **Scalar.AspNetCore** | 3rd | — | MIT | none found | active through 2026 | API reference UI over MS-generated spec. Dev-only, one-line swap; optional vs .NET 10 built-in UI |
| **Wasmtime (wasmtime-dotnet)** | 3rd | pin ≥ patched line 43.0.1 | Apache-2.0 WITH LLVM-exception | April-2026 **Critical sandbox escapes** hit **Winch** + **aarch64-Cranelift**; **x86_64-Cranelift escaped those Criticals but was still hit by lower-severity issues** (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat); CVE-2026-27195 call_async DoS | very active (Bytecode Alliance) | Only memory-safe deny-by-default in-process sandbox on .NET 10. **SaaS** code executor. x86_64-Cranelift is **not advisory-free** → fast-patch SLA required (tension #6) |
| **Jint** | 3rd | — | BSD-2 | none published; **not a security boundary by its own docs** | very active (sebastienros/lahma) | Pure-managed JS interp, zero native deps → fits no-Docker self-host. **Lite** executor only (single trusted operator) |
| **OpenIddict** (.AspNetCore + .EntityFrameworkCore) | 3rd | — | Apache-2.0 | none open | active; led by Kévin Chalet, **commercially sponsored by Rock Solid Knowledge** (lower bus-factor than a lone-hobby project) | **Only if** we run an OIDC/OAuth2 *issuer*. Avoids hand-rolling the auth protocol; Duende is license-encumbered |
| **AwesomeAssertions** | 3rd (community fork) | — | Apache-2.0 | none | active (9.0→9.4 across 2026) | Rich object-graph asserts without the paid FluentAssertions license; namespace-compatible drop-in |
| **NSubstitute** | 3rd | — | BSD-3 / Castle.Core Apache-2.0 | none | active | No-telemetry mocking (Moq disqualified by SponsorLink). Grandfathered, already in use |
| **xunit.v3** | 3rd (.NET-Foundation-adjacent) | — | Apache-2.0 | none | active | Test framework; native MTP on .NET 10, lets us drop VSTest runner + Test.Sdk |
| **Testcontainers** (+ .PostgreSql, .Redis) | 3rd | — | MIT | none | active | **SaaS test subset only**: real Postgres RLS + real Redis pub-sub that SQLite/in-memory can't fake |
| **SocketIOClient** | 3rd | — | MIT | none | active | .NET Socket.IO client for the supporter-event sockets (StreamElements/Streamlabs/Tipeee/TreatStream) (Engine.IO v3, `EIO=V3`); `supporter-events.md` |
| **NSec.Cryptography** | 3rd | — | MIT | none under the build's NuGet audit (warnings are errors) | active | Ed25519 signature *verification* for the Discord interactions webhook (`X-Signature-Ed25519`). .NET 10 has no Ed25519 signature primitive and crypto is never hand-rolled. Confined to Discord verification; federation peer keys still use `rsa-sha256` (see §2) |
| **Stripe.net** | 3rd (vendor SDK) | — | Apache-2.0 | none under the build's NuGet audit (warnings are errors) | vendor-maintained | Typed outbound client for the hosted-billing boundary (`StripeGateway`; with no key configured every call fails closed). Card data stays Stripe-hosted |
| **Mapster** (+ Mapster.DependencyInjection) | 3rd | — | MIT | none under the build's NuGet audit (warnings are errors) | tracks the .NET 10 line | Referenced by `NomNomzBot.Application`. **No call sites in `server/src` today (checked 2026-09-30)** — it earns its place only when a mapping site needs it; remove the reference if none appears |
| **Makaretu.Dns.Multicast** | 3rd | — | MIT (upstream repo; the nuspec carries no license expression) | none under the build's NuGet audit (warnings are errors) | single-maintainer community library | mDNS / DNS-SD LAN advertising of `_nomnomz._tcp` (`deployment-distribution` §6). Loaded only by `MdnsAdvertiserHostedService` on self-host; `PrivateAssets=compile` stops its legacy `IPNetwork2` transitive from colliding with the BCL `System.Net.IPNetwork`. No in-box mDNS |
| **HtmlSanitizer** (Ganss.Xss) + **AngleSharp** (+ AngleSharp.Css) | 3rd | AngleSharp ≥ 1.5.0 | MIT | GHSA-pgww-w46g-26qg (mXSS, medium) in AngleSharp < 1.5.0 — fixed by the pin | active | Sanitizes the opt-in subscriber chat-HTML fragment (`HtmlFragmentAdapter`); hand-rolling an HTML sanitizer is a classic security foot-gun. HtmlSanitizer's stable line hard-pins the vulnerable AngleSharp 0.17.1, so the build takes the 9.1.x prerelease line and pins AngleSharp to the patched 1.5.x — see the version note in `server/Directory.Packages.props` |

### 1c. Dev-time only (not shipped at runtime)

| Name | Party | Security floor / pin | License | Why |
| ------ | ------- | --------- | --------- | ----- |
| Cronos *(if cron needed)* | 3rd | — | MIT | Cron next-fire calc with correct DST/leap handling — the one part of scheduling worth not hand-rolling |
| DistributedLock.Postgres *(SaaS run-once / leader-election)* | 3rd | — | MIT | **Decided:** SaaS run-once / leader-election lock. Wraps `pg_try_advisory_lock` with async RAII/renewal behind `IRunOnceGuard` (no-op on lite) |

---

## 2. AVOIDED — third-party we deliberately do NOT take

| Avoided package | License/risk | What we use instead |
|-----------------|--------------|---------------------|
| **FluentAssertions ≥ 8** | **Xceed proprietary, $130/dev/yr commercial** — live license violation for a monetized SaaS | **AwesomeAssertions 9.4.0** (Apache-2.0, drop-in) or Shouldly 4.3.0 (MIT) |
| **coverlet.collector 10.0.0** | VSTest-only — **broken** under .NET 10 native `dotnet test`/MTP | Microsoft.Testing.Extensions.CodeCoverage (`dotnet test --coverage`) |
| **Moq** | SponsorLink email-hash exfiltration (4.20.0) | NSubstitute |
| **Newtonsoft.Json** | dead reference (pinned 13.0.4, zero source usage) | System.Text.Json (in-box) + native .NET 10 JsonPatch |
| **AspNetCore.HealthChecks.NpgSql** | stale (net8-targeted, last 2024-12-19); wraps a trivial connection open | In-box `AddCheck` over Npgsql / `AddDbContextCheck` |
| **Swashbuckle** | dropped from MS templates; heavier | Microsoft.AspNetCore.OpenApi (+ Scalar UI) |
| **Serilog** (+ sinks/enrichers) | 5 genuine 3rd-party pkgs duplicating ILogger+OTel; two pipelines | `ILogger` + `[LoggerMessage]` source-gen + OpenTelemetry (gains traces+metrics) |
| **MediatR** | forbidden by project rule; adds indirection | Direct typed-interface DI calls |
| **MassTransit** | heavyweight bus; duplicates in-process EventBus | Existing `EventBus` (lite) + thin `RedisEventBus` over `ISubscriber` (SaaS) |
| **FusionCache** | genuine 3rd-party hybrid cache now subsumed by MS | Microsoft.Extensions.Caching.Hybrid |
| **Finbuckle.MultiTenant** | resolution/store we already have | `CurrentTenantService` + EF10 named query filters |
| **FluentMigrator** | duplicates EF Migrations; doesn't remove two-dialect reality | EF Migrations (two provider assemblies, CI-gated) |
| **EFCore.NamingConventions** | cosmetic snake_case only (YAGNI) | Defer; hand-roll a convention if ever wanted |
| **Innofactor/EfCore.Json converters** | ~30 LOC trivially hand-rolled, need full `ValueComparer` control | Hand-rolled `ValueConverter<T,string>` + `ValueComparer` convention |
| **Quartz.NET / Hangfire** | force shared-RDBMS store + 2nd self-host config path; Hangfire is LGPL | `BackgroundService` + `PeriodicTimer` + `Channels`; event-store covers durability |
| **TwitchLib** (umbrella + IRC client) | umbrella stale since 2022; IRC client = dead-end (100-channel join cap); doesn't solve conduits/rate-limit | Hand-rolled Helix client + EventSub/conduits (in-box WS/HMAC) |
| **ClearScript.V8** | interop bridge, **not** a multi-tenant isolation boundary; heavy native V8 | Wasmtime (SaaS) / Jint (lite) |
| **Duende IdentityServer** | Community license excludes redistribution **and** customer-facing SaaS — both apply here (we'd otherwise clear the **< $1M USD annual gross revenue** Community gate while pre-revenue, but those two exclusions disqualify us regardless; revenue ceiling bites once monetized). License effective date **2026-06-02** — re-read before quoting | OpenIddict (if an issuer is needed at all) |
| **NSec / BouncyCastle** — avoided for federation keys; accepted for Discord Ed25519 (NSec.Cryptography only, see §1b) | only needed for Ed25519 (no native EdDSA on .NET 10) | Federation peer keys: `rsa-sha256` → in-box `System.Security.Cryptography`. Discord interactions signature: NSec.Cryptography |
| **MiniValidation** | niche closed in .NET 10 (built-in `AddValidation` now recurses) | In-box `AddValidation()` source generator |
| **AWS KMS SDK** | 3rd-party, large | Azure Key Vault (2nd-party, MIT) by default; AWS only if hosting on AWS |

---

## 3. Per-subsystem decisions

### Web API host (controllers, versioning, errors, rate-limit, caching, health, CORS, OpenAPI)
**Decision:** stay ~100% in-box. Keep **controllers** (better than minimal APIs for the per-action min-level authz ladder, both GA in .NET 10). Keep Asp.Versioning 10.0.0; **add the missing `AddApiExplorer(GroupNameFormat="'v'VVV")`** and hand-roll an `IOpenApiDocumentTransformer` for per-version docs (avoid the RC `Asp.Versioning.OpenApi` until GA). **Re-check NuGet for a GA tag before committing the hand-roll:** the RC (`10.0.0-rc.1`) already ships the final API surface and `WithDocumentPerVersion()` — the exact per-version-doc feature being hand-rolled here. If a GA tag has landed, drop the custom `IOpenApiDocumentTransformer` and use `WithDocumentPerVersion()` instead (don't build what MS now ships). Replace the custom `GlobalExceptionMiddleware` with **`AddProblemDetails()` + `IExceptionHandler` + `UseExceptionHandler()`** → RFC 9457 (supersedes 7807) for free. Drop the stale `AspNetCore.HealthChecks.NpgSql` for an in-box `AddCheck`. **Accept one 3rd-party: Scalar** (dev-only UI). Best practice (2026-06): rate-limit counters are **per-instance** — SaaS multi-node needs a Redis-backed limiter (no in-box distributed limiter exists); output caching ≠ response caching, never use `IDistributedCache` as the output-cache store.

### Persistence — EF Core 10, one model across Postgres + SQLite
**Decision (the mechanism in code today):** in-box EF + the one genuine 3rd-party **Npgsql** provider. The model is authored Postgres-first: the Postgres configurations keep their native column types (`jsonb`, `hstore`, `text[]`). `ProviderCompatibilityExtensions` rewrites those columns for SQLite at model-build time — each becomes a `TEXT` column behind a Newtonsoft JSON value converter and comparer, and the step never runs on Postgres — so one model builds on both providers and the two migration sets differ only in the declared column type. Both migration sets are generated (`NomNomzBot.Infrastructure` for Postgres, `NomNomzBot.Migrations.Sqlite` for SQLite) and parity is checked with `scripts/migration-check.ps1`, which proves a migration survives an upgrade on a database that already holds rows. Also in place: soft-delete + tenant EF query filters (`ApplyTenantAndSoftDeleteFilters`) and the `TenantSequences` table for per-tenant monotonic IDs (SQLite has no sequences; identity is global on both providers). Postgres RLS (`SET/RESET app.tenant_id`) is an open owner question. **Pin `SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3`** (package version; bundles engine 3.50.4.5 — CVE-2025-6965; `3.50.x` is the engine line, not the package version).

### Distributed cache + pub/sub (`ICache` / `IEventBus`)
**Decision:** all-Microsoft. Re-implement `ICacheService` on **HybridCache** — L1-only for self-host (no Redis), L1+Redis-L2 for SaaS (`AddStackExchangeRedisCache`). Keep the in-process `EventBus` for lite; add a thin `RedisEventBus : IEventBus` over `ISubscriber` (StackExchange.Redis, transitive) for SaaS — one publish-once / subscribe-and-redispatch boundary to avoid double-delivery. **Pin StackExchange.Redis at 2.13.17** until the 3.0 RESP3-default line bakes. **SaaS cache/pub-sub server = Garnet (MIT, Microsoft)** — chosen for its permissive MIT license, which keeps the SaaS deployment off the AGPLv3 obligations that Redis 8 would impose; the .NET client stays **StackExchange.Redis (2.13.17)** pointed at Garnet's RESP endpoint (Garnet speaks RESP, so the client is unchanged). Patch the server for the 2025-26 RCEs per its own advisory track.

### Realtime — SignalR
**Decision:** server stays 100% Microsoft. `AddSignalR().AddMessagePackProtocol()` (run JSON + MessagePack both enabled); add `SignalR.StackExchangeRedis` **only in the SaaS profile**; self-host is single-process in-memory. **Bump MessagePack protocol 10.0.8 → 10.0.9** to avoid a split MessagePack version. Auth: do **not** use the long-lived user JWT for OBS overlay sockets — mint a per-channel capability **OverlayToken**; on WebSocket the token is validated once at connect, so use `WithStatefulReconnect` + fresh-token-on-reconnect, and **scrub `access_token` from logs**. Clients: `@microsoft/signalr` for OBS overlays (2nd-party JS); KMP dashboard → **SignalRKore 0.9.13 (Apache-2.0)** is the decided realtime client (single KMP-common client across targets), with a hand-rolled SignalR-over-Ktor-WebSocket client as the documented fallback if SignalRKore goes unmaintained (`2026-06-16-frontend-structure.md` §9).

### AuthN / OIDC federation
**Decision:** split the three jobs. **Resource server + OIDC client = 100% MS** (JwtBearer + OpenIdConnect with `Authority`/`MetadataAddress`). Two immediate security fixes: migrate off legacy `System.IdentityModel.Tokens.Jwt` `JwtSecurityTokenHandler` → **`JsonWebTokenHandler` 8.19.1**, and move signing **HS256 → RS256/ES256** (HS256 is unfederatable — sharing the secret = sharing signing power). **Pin DataProtection ≥ 10.0.7 and rotate the key ring** (CVE-2026-40372, CVSS 9.1) — but the affected configuration is **platform-scoped**: it hits .NET 10 on **Linux/macOS/non-Windows**, OR .NET Framework / netstandard2.0 targets on any OS. A .NET 10 app on **Windows is *not* in the primary affected config**. So the **SaaS profile on Linux containers IS exposed** (pin + rotate mandatory); a **Windows self-host of the lite profile likely is not** (still pin defensively; rotation only required if exposed). **OIDC provider/issuer:** adopt **OpenIddict 7.5.0** *only if* first-party SSO or a real OIDC handshake is needed — bus-factor risk is moderate (led by Kévin Chalet but **commercially sponsored by Rock Solid Knowledge**, not a lone hobby project), further mitigated by Apache-2.0 forkability; reject Duende. (Duende rejection: a **pre-revenue** NomNomzBot *would* qualify for the free Community Edition today — its eligibility gate is **< $1M USD annual gross revenue** — but the **redistribution + customer-facing-SaaS exclusions** disqualify us regardless, and the revenue ceiling would bite once monetized. Re-read the Duende license before quoting; it has a fresh effective date of **2026-06-02**.) **Cross-instance federation** = the schema's signed-event model (peer public keys, KeyId rotation), **not** OIDC-mTLS: use **`rsa-sha256` → zero 3rd-party** (avoid Ed25519/NSec); mTLS transport via native Kestrel/HttpClient client certs.

### Crypto / secrets — token vault, envelope DEKs, crypto-shred
**Decision:** hand-roll the **AEAD + envelope + crypto-shred data-plane** on in-box `System.Security.Cryptography` (glue, not primitives — permitted). AES-256-GCM with `tagSizeInBytes:16`; **AAD = tenantId‖provider‖tokenType‖keyVersion** (anti-transplant); 96-bit random nonce per row; HKDF for purpose-separated subkeys; **per-subject/per-tenant DEKs** make crypto-shred O(1) (destroy the DEK row). **First action regardless of profile:** replace the current `EncryptionService` (AES-CBC, no MAC, key=SHA256(rawKey), no AAD — live cross-tenant transplant defect) with the AesGcm+AAD service and re-encrypt stored tokens. KEK custody: **lite** = file keystore (0600, cross-platform default) + optional Windows DPAPI; **SaaS** = the one place we accept a vendor SDK — **Azure Key Vault `Azure.Security.KeyVault.Keys` 4.10.0** (MIT, EU Managed-HSM), loaded only in the `kms_envelope` DI branch so the lite binary carries zero crypto 3rd-parties.

### Sandbox execution — user-authored TS/JS
**Decision:** the design's split survives the mid-2026 truth check. **SaaS = Wasmtime 44.0.0** (run **only x86_64-Cranelift** — it dodged both April-2026 *critical* sandbox escapes; never enable Winch or aarch64-Cranelift). **But x86_64-Cranelift is not advisory-free** — the same April-2026 batch still hit it with lower-severity issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat), so the fast-patch SLA in tension #6 is **mandatory, not optional hedging**. **lite = Jint 4.9.2** (resource-safety threat model = single trusted operator). Both behind one `IScriptExecutor`. Reject ClearScript/V8 (not an isolation boundary). Compensating controls: host-call budget + wall-clock watchdog (epoch interruption doesn't preempt host calls — CVE-2026-27195 / issue #9188), WIT value-in/value-out contract, fail-closed unknown-action/condition, SSRF egress allowlist. **Resolved:** AES-GCM field cipher + `DekRotationService`; EF tenant query filter wired. **Open:** Postgres RLS (owner question), `JsonWebTokenHandler` migration (S-JWT-HANDLER).

### Twitch integration — Helix + EventSub
**Decision:** **hand-rolled** core (the textbook case where a 3rd-party doesn't earn its place). `HttpClient` via `IHttpClientFactory`; Helix DTOs are hand-written; `System.Text.Json`; **`Microsoft.Extensions.Http.Resilience` 10.7.0** for retry/breaker + a **custom `DelegatingHandler`** for Twitch's header-driven adaptive rate limiting (the generic pipeline can't do it). EventSub: **lite = `ClientWebSocket`** (in-box); **SaaS = conduits + webhooks** with in-box `HMACSHA256` signature verification + challenge-response + replay rejection. IRC retired (done) — `TwitchIrcService` is gone (IRC join cap = 100 channels); chat is read via EventSub `channel.chat.message` and sent via the Helix Send Chat Message API. Net new deps: **one** (MS.Http.Resilience, 2nd-party).

### Logging / observability
**Decision:** **drop Serilog**, standardize on `ILogger` + `[LoggerMessage]` source-gen + **OpenTelemetry** (OTLP for logs+traces+metrics; the CNCF/.NET-10/Aspire default = acceptable 2nd-party). Set `IncludeFormattedMessage`/`ParseStateValues`/`IncludeScopes` so structured fields survive (closes the old reason to keep Serilog). DB spans via stable **Npgsql.OpenTelemetry** (avoid the beta EFCore instrumentation). One loss: no file sink — for lite keep `AddConsole()` and document "pipe to file / local OTel Collector". PII discipline: never log chat/usernames/tokens; add low-cardinality `tenant_id` as a scope/span attribute.

### Background jobs / scheduling / run-once
**Decision:** keep MS-native `BackgroundService` + `PeriodicTimer` + `Channels` (already shipped, zero-dep). Add the smallest thing only at real gaps: **SaaS run-once / leader-election** = **`DistributedLock.Postgres` 1.3.1 (MIT)** behind `IRunOnceGuard` (no-op on lite) — its async RAII/renewal over `pg_try_advisory_lock` is the picked mechanism, not a hand-roll; **cron** = `Cronos` (MIT) parser only, driven by our own job table. Reject Quartz/Hangfire (force shared-RDBMS store + 2nd self-host path; Hangfire LGPL). **Latent bug:** current `BackgroundService`s will double-fire on multi-instance SaaS until `IRunOnceGuard` lands.

### Validation / serialization
**Decision:** MS-only. `System.Text.Json` (already native); **consolidate the 6 duplicated `JsonSerializerOptions`** into one shared extension; enable **`.Strict` preset on untrusted inbound JSON** (EventSub, user pipelines, GDPR import). Source-gen `JsonSerializerContext` for hot/AOT/event-store types. Event-journal polymorphism: hand-roll a `JsonConverter<DomainEvent>` (discriminator + fail-closed + upcaster switch) over attribute-only `[JsonDerivedType]`. Request validation: in-box **`.NET 10 AddValidation()` source generator** (reached MVC parity — nested objects, collections, records, `IValidatableObject`); push async/uniqueness/allowlist rules into service-layer validators returning `Result<T>`. **Drop Newtonsoft.Json and the unused FluentValidation reference** (net −2 deps).

### Testing / quality
**Decision:** **remove FluentAssertions 8.10.0 immediately** (live license violation) → **AwesomeAssertions 9.4.0**. Migrate xunit v2 → **xunit.v3 3.2.2** + native MTP (drop Test.Sdk + VSTest runner). **Replace coverlet.collector** (VSTest-only, broken on MTP) with MS MTP coverage. Keep **NSubstitute**. Add **Mvc.Testing** (`WebApplicationFactory`) for end-to-end security tests. Integration DB: default to **SQLite + in-memory adapters** (zero deps, real code paths); add **Testcontainers** Postgres/Redis only for the SaaS subset that must prove **RLS tenant isolation** and real pub-sub. Highest-value tests: cross-tenant IDOR, tenant query-filter/RLS, AES-GCM AAD non-transplantability, fail-closed pipeline semantics.

---

## 4. Unavoidable-third-party justification

**Npgsql.EntityFrameworkCore.PostgreSQL (+ Npgsql).** Microsoft ships no first-party PostgreSQL EF provider, and Postgres is the SaaS database of record (RLS, scale, `jsonb` where provider-specific tuning is wanted). There is no credible alternative provider. It is maintained by Shay Rojansky, the Microsoft EF Core team's PostgreSQL lead, under the permissive OSI PostgreSQL License, with year-round activity (10.0.2 / Npgsql 10.0.3, 2026-05-27) and no open 10.x CVEs — making it the rare 3rd-party that is effectively 2nd-party-adjacent and clears the bar by default.

**StackExchange.Redis.** Any Redis path on .NET — HybridCache's L2, the SignalR backplane, the run-once lock — sits on this client; there is no in-box .NET Redis client and no serious competitor. It is MIT, maintained by Stack Overflow/Marc Gravell with ~1.1B downloads, and is pulled in *transitively* by the Microsoft caching/SignalR packages, so it is not a new owner-chosen dependency. The frightening 2025-26 CVSS-10 advisories (RediShell, DarkReplica) are against the Redis **server**, not this client — an ops patching concern, not a code dependency. We pin 2.13.17 and let the 3.0 RESP3-default line bake.

**Wasmtime (wasmtime-dotnet).** Multi-tenant execution of untrusted user JS requires a real isolation boundary. .NET 10 removed CAS/AppDomain isolation, so a hand-rolled "interpreter + reflection allowlist" is not a security boundary — exactly the rule against hand-rolling sandboxes. Wasmtime is the only memory-safe, deny-by-default, in-process boundary available, the WIT host-import surface *is* the capability allowlist, and it is actively maintained by the Bytecode Alliance under Apache-2.0-WITH-LLVM-exception. The April-2026 *critical* sandbox escapes did **not** affect the production-default x86_64-Cranelift backend (only Winch and aarch64-Cranelift), which we mandate. That backend is **not advisory-free**, however — the same (largest-ever, LLM-discovered) April-2026 batch still landed lower-severity x86_64 issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat). Mandating x86_64-Cranelift removes the Critical-escape exposure but **not** the need to patch promptly, which is why the fast-patch SLA (tension #6) is a hard requirement rather than an optional hedge.

**OpenIddict** *(conditional — only if we run an OIDC/OAuth2 issuer).* ASP.NET Core ships only the OIDC *client* handler and the *resource-server* validator — there is no in-box authorization server, and none on the .NET 10 roadmap. Standing up `/authorize` + `/token` + JWKS + PKCE + grant validation ourselves is hand-rolling the auth protocol, which the rule forbids. OpenIddict is the de-facto open-source ASP.NET Core OIDC server with a native EF Core store fitting our dual-provider model, under permissive Apache-2.0. The only other mature option, Duende, is license-encumbered precisely for a PolyForm Noncommercial self-host + multi-tenant product: although a pre-revenue NomNomzBot would clear Duende Community Edition's **< $1M USD annual gross revenue** eligibility gate today, the **redistribution and customer-facing-SaaS exclusions** disqualify us regardless of revenue, and the revenue ceiling would bite once monetized (re-read the Duende license — fresh effective date **2026-06-02** — before quoting terms). OpenIddict's bus-factor is moderate, not severe: it is led by Kévin Chalet but **commercially sponsored by Rock Solid Knowledge**, and the Apache-2.0 license keeps it forkable.

**AwesomeAssertions** *(the rich-assertions library — decided).* FluentAssertions ≥ 8 moved to the proprietary Xceed license ($130/dev/yr commercial) — a live violation for a monetized SaaS. The testing standard ("assert data shape/invariants, not surface") wants object-graph/collection assertions. AwesomeAssertions is the community **Apache-2.0 fork of FluentAssertions** (7) with a namespace-compatible API (near-one-line migration), and is the binding pick for rich assertions across the test suite. Its single-org-fork bus-factor is the residual risk; Shouldly (MIT, non-fork) stands as the contingency replacement should that fork stall, at the cost of a syntax rewrite.

**Testcontainers** *(SaaS test subset only).* SQLite-as-Postgres-substitute is a known integration-test trap — it will not catch RLS gaps, jsonb/Npgsql-converter bugs, or migration drift, which are the security-critical SaaS isolation invariants. Real Postgres/Redis cannot be faked for those tests, and hand-rolling container lifecycle is wasted effort. Testcontainers is MIT, actively maintained, and confined to one SaaS test assembly so its Docker requirement never bleeds into the lite profile or unit suites.

---

## 5. Resolved decisions (final — see `2026-06-16-decisions-resolved.md` #1–#10)

Every item below is a **binding decision**; the rationale is retained for context. Items phrased as a prerequisite are plan **dependencies** (ordering is the task board's job), not deferrals.

1. **Distributed rate limiting (SaaS).** Multi-node per-node limits would be N× — a correctness gap, not just perf. *Decided:* the `IRateLimiter` adapter — Redis-backed token buckets (SaaS) / in-process `System.Threading.RateLimiter` (self-host), with a global Helix bucket + per-channel fair sub-budgets + per-tenant inbound caps (`spec/scaling-qos.md` §4).

2. **Jint is not a security boundary.** *Decided:* the lite profile is **single-trusted-operator only** (hard commit) — out of the threat model is any multi-user/shared lite deployment; that path requires Wasmtime + per-tenant process isolation.

3. **OIDC issuer vs. resource-server-only.** *Decided:* adopt **OpenIddict, feature-gated** — the authorize/token/JWKS surface is stood up only when `federation`/`multi_user_sso` is enabled; otherwise JwtBearer-only resource-server with signed-event federation. The issuer surface is hardened per `spec/federation-oidc.md`.

4. **HS256 → asymmetric signing.** *Decided:* RS256/ES256 issuance + published JWKS is a **hard dependency** of federation — federation does not start before it lands (`spec/federation-oidc.md`).

5. **StackExchange.Redis 3.0.** *Decided:* **hold at 2.13.17**; a 3.x bump requires a RESP2→RESP3 reply-shape audit first.

6. **Wasmtime/Cranelift advisory exposure.** *Decided:* **x86_64-Cranelift only**, with a mandatory advisory-subscription + fast-patch SLA on the SaaS edge (required, not an optional hedge).

7. **File logging.** *Decided:* **console-only for lite** (OTel + console output); no custom file `ILoggerProvider` (YAGNI — operators tail container/console).

8. **Multi-instance double-fire.** *Decided:* `IRunOnceGuard` (pg advisory lock) is a **hard dependency** of any multi-instance SaaS deploy — single-fire BackgroundServices ship before multi-node (`spec/scaling-qos.md` §1).

9. **DataProtection CVE-2026-40372.** *Decided:* pin DataProtection **≥ 10.0.7** on all profiles AND **rotate the key ring on every Linux/non-Windows (SaaS) deployment** — rotation (not just a version bump) invalidates forged-eligible tokens; SaaS Linux containers are exposed, a Windows lite self-host is not.

10. **Crypto-shred completeness.** *Decided:* **O(1) ciphertext shred (`[PII-shred]`) is the launch posture**; row-level plaintext scrub (`[PII-scrub]` usernames/messages) + one-subject-per-event enforcement is **committed dependency work** for the plaintext/multi-subject paths (`spec/gdpr-crypto.md`), not a deferral of the ciphertext path.

---

## Sources (verified 2026-06-16)

- DataProtection CVE-2026-40372: https://github.com/dotnet/announcements/issues/395 · https://www.bleepingcomputer.com/news/microsoft/microsoft-releases-emergency-security-updates-for-critical-aspnet-flaw/
- FluentAssertions license / AwesomeAssertions: https://www.infoq.com/news/2025/01/fluent-assertions-v8-license/ · https://www.nuget.org/packages/AwesomeAssertions
- OpenIddict 7.5.0 (Apache-2.0): https://www.nuget.org/packages/OpenIddict · https://github.com/openiddict/openiddict-core
- StackExchange.Redis 2.13.17: https://www.nuget.org/packages/stackexchange.redis/ · https://stackexchange.github.io/StackExchange.Redis/ReleaseNotes
- Wasmtime April-2026 advisories (x86_64-Cranelift escaped the *Critical* sandbox escapes but was still hit by lower-severity issues — not advisory-free): https://bytecodealliance.org/articles/wasmtime-security-advisories · aarch64 Critical CVE-2026-34971 https://advisories.gitlab.com/pkg/cargo/wasmtime/CVE-2026-34971/ · x86_64 lower-sev CVE-2026-24116 (f64.copysign) https://github.com/advisories/GHSA-vc8c-j3xm-xj73 · x86_64 lower-sev CVE-2026-34944 (f64x2.splat) https://advisories.gitlab.com/pkg/cargo/wasmtime/CVE-2026-34944/
- Npgsql 10.0.2 / 10.0.3: https://www.nuget.org/packages/npgsql.entityframeworkcore.postgresql/ · https://www.nuget.org/packages/npgsql/
- Jint (latest stable 4.9.2): https://www.nuget.org/packages/Jint · https://github.com/sebastienros/jint
- SQLite CVE-2025-6965 / SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3 (package version; bundles engine 3.50.4.5): https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/ · https://github.com/ericsink/SQLitePCL.raw/issues/636 · https://github.com/advisories/GHSA-2m69-gcr7-jv3q
- HybridCache GA: https://devblogs.microsoft.com/dotnet/hybrid-cache-is-now-ga/
- EF Core 10 named query filters: https://www.milanjovanovic.tech/blog/named-query-filters-in-ef-10-multiple-query-filters-per-entity
- .NET 10 AddValidation source generator: https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation · https://medium.com/@adrianbailador/minimal-api-validation-in-net-10-8997a48b8a66
- OpenTelemetry .NET: https://opentelemetry.io/docs/languages/dotnet/logs/ · https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel
- Twitch conduits / IRC migration: https://dev.twitch.tv/docs/eventsub/handling-conduit-events/ · https://dev.twitch.tv/docs/chat/irc-migration/
- AesGcm .NET 10 / cross-platform crypto: https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.-ctor?view=net-10.0 · https://learn.microsoft.com/en-us/dotnet/standard/security/cross-platform-cryptography
- Scalar: https://github.com/scalar/scalar/tree/main/integrations/dotnet/aspnetcore
- xUnit v3 / MTP: https://xunit.net/releases/v3/3.2.2 · https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage
- Testcontainers: https://www.nuget.org/packages/Testcontainers/
- Duende Community Edition eligibility (< $1M USD gross revenue; redistribution + customer-facing exclusions; license effective 2026-06-02): https://duendesoftware.com/products/communityedition · https://duendesoftware.com/license/SoftwareLicense.pdf
- OpenIddict commercial sponsorship (Rock Solid Knowledge): https://github.com/openiddict/openiddict-core · https://kevinchalet.com/2025/07/07/openiddict-7-0-is-out/
- Asp.Versioning.OpenApi RC ships final API + `WithDocumentPerVersion()` (re-check for GA): https://devblogs.microsoft.com/dotnet/api-versioning-in-dotnet-10-applications/ · https://github.com/dotnet/aspnet-api-versioning/wiki/OpenAPI-Options

---

## Corrections applied (adversarial fact-check, verified 2026-06-16)

- **SQLitePCLRaw pin corrected** — `bundle_e_sqlite3 ≥ 3.50.2` was an impossible/incorrect pin (`3.50.x` is the SQLite *engine* line, not the package version). Changed every occurrence (master table, Persistence decision, Sources) to **`≥ 3.0.3`** (package version, published 2026-05-07, bundles engine 3.50.4.5).
- **CVE-2026-40372 (DataProtection) re-scoped as platform-conditional** — removed the "highest-severity item in the whole stack / everyone exposed" framing; the affected config is .NET 10 on Linux/macOS/non-Windows OR .NET Framework/netstandard2.0 on any OS. Noted SaaS-on-Linux IS exposed (pin + rotate mandatory); a Windows lite self-host likely is not. Updated master table, Auth decision, and tension #9. Kept the ≥10.0.7 pin + key-ring-rotation guidance.
- **OpenIddict bus-factor softened** — replaced "single maintainer (key-person risk)" with "led by Kévin Chalet, commercially sponsored by Rock Solid Knowledge" across the master table, Auth decision, justification, and tension #3 (retitled). Kept the Apache-2.0 forkability mitigation; conclusion unchanged.
- **Duende rejection reasoning expanded** — added that Community Edition's actual gate is **< $1M USD annual gross revenue** (a pre-revenue NomNomzBot would qualify today), but the **redistribution + customer-facing-SaaS exclusions** disqualify us regardless, with the revenue ceiling biting once monetized. Flagged the license's fresh effective date (**2026-06-02**) to re-read before quoting. Updated AVOIDED table, Auth decision, and justification. Conclusion (reject Duende → OpenIddict) unchanged.
- **Asp.Versioning.OpenApi GA re-check note added** — the RC (`10.0.0-rc.1`) already ships the final API + `WithDocumentPerVersion()` (the exact per-version-doc feature being hand-rolled); added a note to re-check NuGet for a GA tag before committing the hand-roll and to drop the custom `IOpenApiDocumentTransformer` if GA has landed (Web API host decision).
- **Wasmtime strengthened — x86_64-Cranelift is not advisory-free** — clarified that x86_64-Cranelift escaped only the April-2026 *Critical* sandbox escapes; the same batch still hit it with lower-severity issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat). Updated the master table, Sandbox decision, justification, and tension #6 to make the fast-patch SLA a hard requirement rather than optional hedging. Added the two lower-severity CVE references to Sources.

---

<!-- merged-from: design/2026-06-17-saas-architecture-flow.md | last change 2026-09-30 -->

# SaaS & Self-Host Architecture — Stack + Flow

Maps the runtime. §1 is the ingress flow (two delivery paths → converge at the app instance → shared path);
§2 is the full SaaS entity topology; §3 shows what swaps for self-host; §4 is the flow zoomed in. Derived from
`spec/scaling-qos.md`, `spec/event-store.md`, `spec/twitch-eventsub.md`, `2026-06-16-deployment-profile.md`.

## 1. Ingress → converge at the app instance → shared path

The two deployments differ **only in how the event reaches an app instance** — and only the webhook path is
ACKed. They **converge inside the app instance**: whichever transport adapter is active builds the same
`EventSubNotification` and calls the same `INotificationDispatcher`, and everything from the dispatcher down is
identical code. There is no separate "merge box" — the convergence **is** the app instance.

```mermaid
flowchart TB
  subgraph TW["Twitch (external)"]
    direction LR
    TWH["webhook via conduit<br/>(SaaS)"]
    TWS["websocket<br/>(self-host)"]
  end

  NG["nginx<br/>(SaaS only)"]

  subgraph APP["App instance — the paths converge here"]
    direction TB
    XPORT["Transport adapter (one, per deployment)<br/>SaaS: webhook controller (verify HMAC)<br/>self-host: WS receive loop"]
    DISP["INotificationDispatcher<br/>(shared — identical from here down)"]
    DEDUP["Dedupe — UUIDv5 of message-id"]
    STORE["Store in durable log"]
    PUB["Dispatch 'event happened' → bus"]
    ROUTE["Route by type → handlers → outcomes<br/>chat reply · projections · webhook fan-out"]
    XPORT --> DISP --> DEDUP --> STORE --> PUB --> ROUTE
  end

  TWH --> NG --> XPORT
  TWS --> XPORT
  STORE -. "HTTP 200 ack — webhook only" .-> TWH
```

- **Only the delivery differs:** SaaS = webhook (via conduit) → nginx → the transport adapter in *some*
  instance; self-host = websocket straight into the *one* instance's receive loop. The dispatcher and
  everything below it live inside the app instance — that box is the convergence.
- **ACK is webhook-only.** Twitch retries an HTTP webhook until it gets a `2xx`, so the webhook controller
  returns **200 after the durable store** (store-then-ack, so a crash can't lose it). A WebSocket has no
  per-event ack — Twitch pushes `notification` frames and the receive loop just reads them.
- **Identical from the dispatcher down (X → Y → Z):** dedupe → **store** → **dispatch** 'it happened' on the
  bus → **route by type** to subscribers → **outcomes**. One event, fanned to every interested handler, none
  aware of the others.

## 2. Full SaaS topology — every entity, organized in four zones

Four zones, top to bottom: **Inbound → Load balancer → API instance (×N) → Shared tiers (data + external).**
The instances are **stateless compute** — every durable thing they share (the one Twitch conduit, Postgres,
Redis) lives in the shared zones, *not* inside any instance. That's why N servers run side by side: nginx
spreads requests across identical instances, and they all read/write the same shared tier and the same
conduit. Exactly one instance at a time *manages* the conduit (the provisioner singleton).

```mermaid
flowchart TB
  subgraph IN["Inbound"]
    direction LR
    CON["Twitch EventSub Conduit<br/>(one · shared by all instances)"]
    CLI["Clients<br/>dashboard · public pages"]
  end

  LB["Load balancer · no sticky sessions"]

  subgraph NODE["API instance × N · stateless compute (identical)"]
    direction TB
    EDGE["Edge tier<br/>webhook verify · dispatcher (dedupe) · REST/SignalR · authorize"]
    WRK["Worker tier<br/>fair scheduler · 3 lanes · engine"]
    PRJ["Projection runner<br/>folds read models"]
    EDGE --> WRK --> PRJ
  end

  subgraph DATA["Shared data tier"]
    direction LR
    PG[("Postgres primary<br/>CommandLog + EventJournal")]
    RPL[("Read replicas")]
    RDS[("Redis / Garnet<br/>bus · cache · locks")]
  end

  subgraph OUTX["External services"]
    direction LR
    HLX["Twitch Helix"]
    STR["Stripe"]
    ING["Spotify · Discord · YouTube"]
    TTSX["TTS · Azure/ElevenLabs"]
    KMS["KMS (KEK)"]
  end

  PROV["Conduit provisioner + sweeps<br/>cluster singleton · IRunOnceGuard"]

  CON -->|webhook| LB
  CLI <-->|REST + SignalR| LB
  LB --> EDGE

  EDGE -->|append to-do| PG
  WRK -->|claim · write journal| PG
  PRJ -->|read journal| PG
  PRJ -->|write read models| RPL
  EDGE -->|reads| RPL
  WRK -->|publish events| RDS
  RDS -->|deliver / live push| EDGE

  WRK --> OUTX
  PROV -->|create / reconcile conduit| HLX
```

## 3. What swaps for self-host (color-coded)

🟩 green = self-host only · 🟪 purple = SaaS only · ⬜ grey = shared core (same code both ways). The whole
compute path is identical; only the things below the spine differ. Self-host collapses the instance ×N into a
single process.

```mermaid
flowchart TB
  subgraph B1["1 · Ingress"]
    direction LR
    A_SH["single process<br/>EventSub via websocket"]:::sh
    A["requests + Twitch<br/>events enter"]:::core
    A_SA["load balancer + N instances<br/>EventSub via conduit/webhook"]:::sa
  end

  B["2 · Edge tier<br/>authenticate · write to-do · ACK fast"]:::core

  subgraph B3["3 · Durable to-do list"]
    direction LR
    C_SH["SQLite"]:::sh
    C["CommandLogEntry"]:::core
    C_SA["Postgres primary + read replicas"]:::sa
  end

  subgraph B4["4 · Worker tier"]
    direction LR
    D_SH["KEK: OS vault"]:::sh
    D["fair scheduler · 3 lanes<br/>engine"]:::core
    D_SA["KEK: KMS"]:::sa
  end

  E["5 · EventJournal<br/>source of truth (same DB as #3)"]:::core

  subgraph B6["6 · Event bus + cache"]
    direction LR
    F_SH["in-memory"]:::sh
    F["publish events"]:::core
    F_SA["Redis / Garnet"]:::sa
  end

  subgraph B7["7 · Outputs"]
    direction LR
    G["read models · dashboard · chat"]:::core
    G_ALL["chat via Helix send (both profiles)"]:::core
  end

  A --> B --> C --> D --> E --> F --> G

  classDef core fill:#ececf3,stroke:#444,color:#111;
  classDef sa fill:#e7d9ff,stroke:#7a3cff,color:#111;
  classDef sh fill:#d9f2e6,stroke:#1f9d63,color:#111;
```

## 4. The flow, zoomed in (a redemption end to end)

```mermaid
sequenceDiagram
  participant V as Viewer (Twitch)
  participant T as EventSub (conduit/ws)
  participant E as Edge tier
  participant L as CommandLogEntry
  participant W as Worker
  participant J as EventJournal
  participant B as EventBus
  participant P as Projections
  participant D as Dashboard

  V->>T: redeems reward
  T->>E: notification
  E->>E: verify · dedupe · authorize
  E->>L: append CommandLogEntry → ACK 200 (webhook) / no ack (websocket)
  Note over E,T: synchronous hot path ends — one bounded INSERT
  W->>L: claim ready row (per-tenant fair, lane = standard)
  W->>W: re-check invariants · run reward pipeline
  W->>J: emit RewardRedeemedEvent — journaled in same tx as state write
  J->>P: projection folds from journal (checkpoint pull)
  J->>B: publish to bus (live notify)
  B->>D: SignalR push (activity feed)
  W->>V: chat reply (Helix send)
```

## 5. The three load-bearing properties

1. **Stateless, identical instances** — any instance serves any tenant; unique state is in Postgres/Redis,
   not in-process. This is what makes rolling deploys safe, conduit EventSub survive instance churn, and N
   servers share one conduit. (Self-host is the degenerate case: exactly one instance.)
2. **Hot path = one bounded append** — the edge writes a `CommandLogEntry` and ACKs; all real work is async on
   the worker tier, fair-scheduled per tenant across 3 lanes (critical chat/mod never shed, background first).
3. **`EventJournal` is the source of truth** — events are journaled in the *same transaction* as the state
   write; projections are pull/checkpoint (rebuildable); the bus is just live-notify. A bus outage loses
   nothing.

---

<!-- merged-from: design/2026-06-16-deployment-profile.md | last change 2026-10-28 -->

# Deployment Profile — Design (implemented)

Source: design dialogue 2026-06-16. The central axis that selects every swappable adapter.

## Three profiles, one codebase (matching `DEPLOY.md` scenarios)
- **`self_host_lite`** (`desktop` scenario): SQLite + in-memory cache/pub-sub. **No Docker required.**
- **`self_host_full`** (`docker` scenario): Postgres + Redis, single-tenant.
- **`saas`** (`saas` scenario — **RESTRICTED**; you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs): Postgres + Redis, multi-tenant. Managed infra.

## Selection
- **Auto-detect** (Docker / Postgres / Redis reachable? → full; else lite) **+ explicit override** (`App__DeploymentMode`). Auto-detect picks the sensible default; the operator can force either.

## First-run setup
- **Host-capabilities probe.** On first run the system detects host capabilities (**CPU cores, memory**) and **sizes worker pools / concurrency / limits to fit the machine** — especially important for self-host on arbitrary hardware so it runs well from a small NUC to a big server. Any explicit `Scaling:*` override always wins. (Sizing detail: `spec/scaling-qos.md` §9; probe owner: `spec/platform-conventions.md` §3.3.)
- **Guidance level — Simple vs Advanced.** The first-run wizard explicitly asks **Simple vs Advanced** (no silent default): **Simple → `novice`**, **Advanced → `expert`**, persisted as `DeploymentProfile.DefaultGuidanceLevel`. Bypassed/non-interactive setup **falls back to Simple (`novice`)**. This is only the per-user seed default; the live value is per-user `UserPreferences.GuidanceLevel` (adjustable anytime).

## Data layer
- **One provider-agnostic EF model** — shared entities, **avoid provider-specific column types** (no Postgres-only `jsonb`/array columns in the shared model; use portable types + value converters). Provider selected at runtime.
- **Migrations:** EF needs provider-specific migrations → maintain **two migration sets** (Postgres + SQLite) generated from the same model. (Honest: migration SQL can't be shared; keep both in sync.)
- **Capability matrix:** a few things are profile-specific by nature — e.g. **Postgres RLS is SaaS-only**; self-host (SQLite) falls back to app-level tenant filters (see GDPR doc). Design to the lowest common denominator + profile-specific enhancements.

## Cache / pub-sub
- An abstraction (`ICache` / `IEventBus`) with **Redis impl (SaaS)** + **in-memory impl (self-host)**. Self-host needs **no Redis**. Same adapter pattern as the event bus.

## Everything rides this one switch
Selected by DI at boot from the profile:
- DB provider (Postgres / SQLite)
- Cache + pub-sub (Redis / in-memory)
- EventSub transport is not profile-selected: per-owner WebSocket is registered on every profile; conduit mode is the independent opt-in `EventSub:Conduits:Enabled` (default false). The SaaS webhook transport is not built.
- Code executor (Wasmtime / Jint)
- Token vault (envelope-KMS / local-AES)
- Exposure model (managed edge / opt-in tunnel)
- Bot identity (custom per-channel name on hosted **Pro+** / shared platform bot on hosted `base`; self-host always custom)

**One axis, one boot-time decision, the whole system reconfigures.**

---
