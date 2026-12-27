# Data Schema, Event Store and Privacy

Database schema, event store, per-viewer data, GDPR and crypto.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

**Column lists live in code.** Entities: `server/src/NomNomzBot.Domain/<Area>/Entities/*.cs` (one folder per area, for example `Identity/Entities/User.cs`). EF mapping: `server/src/NomNomzBot.Infrastructure/Platform/Persistence/` (`AppDbContext.cs` holds every DbSet). Migrations: Postgres `.../Persistence/Migrations`, SQLite `server/src/NomNomzBot.Migrations.Sqlite/Migrations`. This spec keeps only the decisions and invariants the code does not show.

## 2026-06-16-database-schema

**STATUS: LOCKED 2026-06-16.** Locked key decision: all surrogate PKs are `guid` via UUIDv7 (`Guid.CreateVersion7()`). Twitch ids are first-class indexed attribute columns. The tenant key `BroadcasterId` is `guid` (§1.1).

### Decisions kept from the audit

- Data is stored **permanently for everyone**. PII is removed only by manual crypto-shred erasure-on-request. There is no retention table, no per-channel purge override and no retention usage limit.
- Hosted/SaaS is paid-only. The `free` tier row is a non-public marker for self-host and unbilled installs.
- The first-party widget catalogue is seeded idempotently by `FirstPartyWidgetCatalogueSeeder` (`TrustTier=first_party`, `ReviewStatus=verified`, `AvailableInSaaS=true`); those rows have `SubmitterUserId=null`.
- Per-tenant fair-scheduling caps and inbound rate caps (`worker_concurrency`, `rate_api_per_min`, `rate_command_per_min`, `rate_webhook_in_per_min`, `rate_song_request_per_min`) are designed in `spec/scaling-qos.md`.
- `CommandLogEntry` (O.11) is the durable log-first intake queue (append, claim, process). It is the sibling of `EventJournal` (the outcome log).

### Implementation status (verified 2026-09-30 against `AppDbContext` DbSets)

Every table in the Domain sections below is BUILT, with these exceptions.

**BUILT under a different name or shape:**

| Spec | Code entity | Difference |
|---|---|---|
| F.1 Streams | `Stream` | `Id` is a string (platform stream id); tenant key is `ChannelId`; plain `BaseEntity` (no soft-delete); has `Delay`, `PeakViewers` |
| F.4 TwitchChannelEventLog | `ChannelEvent` | string `Id`, `ChannelId`, `UserId`, `Type`, `Data` |
| F.6 RewardRedemptions | `Redemption` | Twitch ids are strings; no FKs to Rewards/Users/EventJournal; has `UpdatedAt` |
| G.14 ViewerData | `ViewerDatum` | DbSet `ViewerData` |
| J.2 ModerationActions | `ModerationHistoryEntry` | no `Origin`, `NetworkNukeBatchId`, `IsReverted` or `QueueItemId` column |
| P.11 AppSetting | `Configuration` | legacy shape: int `Id`, `BroadcasterId`, `Key`, `Value`, `SecureValue`; no `ValueType` or `ConfigSchemaVersion` |
| R.1 Pronouns | `Pronoun` | int `Id` |
| P.4, P.5 | `TtsUsageRecord`, `TtsCacheEntry` | int `Id` (legacy key type) |

**NOT BUILT** (no slice queued unless named):

| Spec | Table | Owner spec / note |
|---|---|---|
| E.5 | MusicProviderConfig | `music-sr.md` |
| F.2, F.3 | TwitchSubscribers, TwitchFollowers | `twitch-eventsub.md` |
| F.10, F.11 | StreamPresets, ScheduledStreamChanges | S106; `stream-admin.md`, `broadcaster-liveops.md` |
| J.3 | UserNotes | notes are `ModerationHistoryEntry` rows with `ActionType=note`; no separate table |
| J.7, J.8a | AutoModConfigs, ViewerReportEvidence | `moderation.md` |
| L.4-L.9 | SongRequestQueues, SongRequestItems, SongRequestTrustScores, SongRequestRaffles, SongRequestRaffleEntries, SongRequestBumpTokens | `music-sr.md` (`SongRequestQueueItem` is only the durable mirror of the in-memory fair queue, not L.5) |
| O.2 | EventSnapshot | `event-store.md`, `gdpr-crypto.md` |
| O.8 | ModerationAuditLog | `moderation.md`, `roles-permissions.md` |
| O.11 | CommandLogEntry | `scaling-qos.md` |
| R.2 | UserPreferences | `identity-access.md`, `onboarding-setup.md` |

**Column deltas from the spec, recorded where built:** `Reward` also has `Response`, `Permission`, `TimerDurationSeconds` and the four `PlatformSource*` columns. `ViewerReport` has `ResolvedByUserId`/`ResolvedAt` and no `QueueItemId`. `ViewerAgeConsent` has a nullable `ConsentRecordId` (slice S-AGECONSENT-NULLABLE). `EventJournal` is not `ITenantScoped` (nullable `BroadcasterId`). `TierLimit` keys come from `LimitedResourceRegistry`; companions are `PricedUnit`, `TenantLimitOverride`, `EntitlementGrant`. EventSubConduits are populated only when `EventSub:Conduits:Enabled=true`.

**Tables built that this spec has no section for:** the entity is the truth. Find them with `grep DbSet server/src/NomNomzBot.Infrastructure/Platform/Persistence/AppDbContext.cs`. Notable: `UserIdentity`, `PlatformConnection`, `NetworkBlock` (deployment-wide, deliberately not tenant-filtered), `SpamSignature` (instance-wide, not tenant-scoped), `SongRequestQueueItem`.

**Legacy tables** (built before the clean-slate rebuild):

| Code entity | Relation to this spec |
|---|---|
| `Service` | superseded by `IntegrationConnections` + `IntegrationTokens` + `CryptoKey` (§6 delta 5) |
| `Storage`, `Record` | not in any delta (G3) |
| `Permission` | superseded by `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants` (§6 delta 3) |
| `ChannelFeature` | not in any delta |
| `ChannelSubscription` | superseded by `Subscriptions` (§6 delta 7); int `Id` |
| `ChannelModerator` | superseded by `ChannelMemberships` (§6 delta 4) |
| `DeletionAuditLog` | superseded by `ComplianceAuditLog` (§6 delta 9); int `Id` |

**Open owner question: legacy tables.** For each legacy table: keep, fold into a spec table, or drop. Three items ride on it:
- **G2: the level ladder has no single source.** `ChannelMemberships.LevelValue`, `ChannelCommunityStandings.LevelValue` and the `ActionDefinitions` floor/default ints encode the same numeric ladder in three places.
- **G3: `Storage` and `Record` are live but unspecified.** Keep, fold into `Configuration`/`AppSetting`, or drop.
- **C4: `DiscordNotificationConfig.PingRoleId` is a single nullable FK.** If a config may ping more than one role, use a `DiscordNotificationConfigRoles` join table; if exactly one, document the constraint.

**Open: Postgres RLS.** The EF global query filter is wired for every `ITenantScoped` entity (§4). Postgres RLS policies and the cross-tenant predicates (`SavingsJars`, federation, shared bans) are not built. Whether to add RLS on top of the filter is an owner question.

### 1. CONVENTIONS (apply to every table)

#### 1.1 Keys: LOCKED
- **Surrogate PK `Id` on every table.** Type `guid`, generated app-side as UUIDv7 via `Guid.CreateVersion7()` (time-ordered, no third-party lib). Never DB-default-generated, never `Guid.NewGuid()` for new rows.
- **External provider ids are indexed attributes, never keys.** `TwitchUserId`, `TwitchChannelId`, `TwitchRewardId`, `TwitchRedemptionId`, `GuildId`, `StripeSubscriptionId` are plain indexed columns (unique where they must dedupe).
- **All FKs reference surrogate `Id` columns.** No FK ever points at a Twitch id.
- **Tenant key `BroadcasterId` is `guid`** (FK to `Channels.Id`) everywhere. `ITenantScoped.BroadcasterId` was widened `string` to `Guid` in the one-time clean-slate rebuild. This enables O(1) cascade-safe erasure. DECIDED (owner decision #1).
- Journals, logs and snapshots in the event store use `bigint` identity PKs (`Id`).

#### 1.2 Tenant scoping
- Every tenant-owned table carries `BroadcasterId guid`, implements `ITenantScoped`, and gets the EF global query filter. On Postgres/SaaS an RLS policy via `SET app.tenant_id` is the open owner question above. SQLite/self-host relies on the EF filter alone.
- Child rows carry a **denormalized** `BroadcasterId` even when reachable via the parent, so the filter and any RLS policy need no join.
- Global tables are the deliberate exception and carry NO `BroadcasterId` (list in §4).

#### 1.3 Timestamps and soft-delete
- `CreatedAt` + `UpdatedAt` (UTC) on every mutable table (`BaseEntity`). `DeletedAt` (nullable) where soft-delete applies (`SoftDeletableEntity`). Never hard-`DELETE`.
- **Append-only tables** (journals, ledgers, audit logs, immutable snapshots, usage records) carry `CreatedAt` only: no `UpdatedAt`, no `DeletedAt`. Corrections are reversing rows, never edits. Marked **[APPEND-ONLY]**.

#### 1.4 Provider-agnostic types: LOCKED
- Only portable types: `guid`, `bigint`, `int`, `bool`, `text`, `string(n)`, `timestamp`, `date`, `decimal(p,s)`, `blob`.
- **No `jsonb`, no native arrays, no `citext`.** Any `List<>`/`Dictionary<>`/object/enum-as-text column is portable `text` via an EF `ValueConverter` (plus `ValueComparer` for collections), serialized with Newtonsoft.Json. Flagged **[VC:JSON]** or **[VC:enum]**. `HasColumnType("jsonb")` and `HasDefaultValueSql` are banned. Proof the old anti-pattern is gone: no `jsonb` in `ChannelConfiguration.cs`.
- The deployment profile (`DeploymentProfile.DbProvider` = `postgres`|`sqlite`) selects the EF provider via DI (`UseSqlite` in `Infrastructure/DependencyInjection.cs`). Two migration sets (Postgres, SQLite) generate from the one model; a SQLite migration is a provider-parity test.
- **Per-tenant monotonic `bigint` is app-assigned, not a DB sequence.** PG sequences and SQLite `AUTOINCREMENT` are global. `EventJournal.StreamPosition` and `CurrencyLedgerEntries.TenantPosition` come from `TenantSequences` (Q.3) under a per-tenant row lock.
- Indexed `decimal` sort is REAL affinity on SQLite (`UserTrustScores.TrustScore/HeatScore`, `SongRequestQueues.MinYouTubeTrustScore`): stored as `decimal(8,4)`, accepted as lossy compare on SQLite.
- **Case-insensitive uniqueness uses an explicit `*Normalized` lowercase column + unique index**: `Users.UsernameNormalized`, `Channels.NameNormalized`, `Commands.NameNormalized`, `CatalogItems.NameNormalized`.
- Every app-interpreted JSON-config table carries `ConfigSchemaVersion`.

#### 1.5 PII flagging (for crypto-shred and anonymization)
- **[PII-hash]**: external identifier (Twitch/Discord user id). On erasure replaced in place by one consistent deterministic hash everywhere (FK graph untouched).
- **[PII-scrub]**: human content/identifier (username, display name, message body, free-text reason, note). On erasure nulled/tombstoned.
- **[PII-shred]**: secret/sensitive encrypted blob (OAuth token, email, IP, billing email, API key). Ciphertext under a per-tenant/per-subject DEK; erasure destroys the DEK (`CryptoKey.Status=destroyed`).
- **[PII-S9]**: special-category (GDPR Art. 9, for example pronoun). Extra care, explicit-consent gated.
- The surrogate `Id` is never PII.

### Domain tables (purpose and invariants; columns are in the entities)

#### Domain A: Identity, Tenancy and Sessions
- **A.1 Users** `[soft-delete]`: every distinct platform identity; the surrogate subject all access, grants, moderation and economy rows reference. `UsernameNormalized` is nulled with `Username` on scrub, so uniqueness drops with the identity. `PronounId`/`AltPronounId` are [PII-S9], consent gated, nulled on scrub. `AccountCreatedAt` (set once from Helix Get Users) and `Type` (staff classification, re-read live) feed the 18+ inference (K.8). `IsPlatformPrincipal` replaces the old `User.IsAdmin`.
- **A.2 Channels** `[soft-delete]`: the tenant root; its `Id` is the tenant id in every `BroadcasterId` and RLS. One channel per owner (`OwnerUserId` unique). `Status` (`active`|`suspended`|`churned`|`platform_banned`) is the Plane-C `tenant:suspend` target. `BillingTierKey` is denormalized; `Subscriptions` is the source of truth. `OverlayToken` and `SongRequestPageToken` are opaque rotatable tokens, not PII. `CommandPrefix` defaults to `!`. `BotLinePrefix` is a visible marker (one to four characters) for bot lines posted through the streamer's account (D5), separate from the invisible loop-guard stamp.
- **A.3 AuthSessions**: live login session per device, with the resolved tenant context. Parent of refresh tokens; revocable on logout/erasure. Nullable `BroadcasterId`.
- **A.4 RefreshTokens**: hashed, single-use, rotating tokens with replay detection (`PreviousTokenHash`). `UserId` is denormalized for revoke-all-by-user on erasure; index `(UserId, RevokedAt)`.
- **A.5 IpcDevModeKeys** `[soft-delete]`: opt-in hashed key for the local developer-mode IPC socket; disabled by default, never remote.

#### Domain B: Access (ladders, per-action permissions, permits)
- **B.1 ChannelMemberships** `[soft-delete]`: who administers a channel and at what level (mods, super-mods, editors, owner under one ladder). Unique `(BroadcasterId, UserId)`.
- **B.2 ChannelCommunityStandings**: per-channel community standing (chat-badge axis) for command/cosmetic gating, distinct from the management ladder.
- **B.3 ActionDefinitions** `[GLOBAL, seed]`: catalog of gated actions with default, floor, danger tier and permit eligibility. Seeded by `ActionDefinitionSeeder`.
- **B.4 ChannelActionOverrides** `[soft-delete]`: per-channel raise/lower of an action's required level, floor-clamped. Unique `(BroadcasterId, ActionDefinitionId)`.
- **B.5 PermitGrants** `[soft-delete]`: individual `!permit` grants decoupled from Twitch badges; both guardrails plus optional expiry.

#### Domain C: Platform IAM (Plane C, GLOBAL, default-deny)
Not tenant-scoped. Replaces the coarse `User.IsAdmin`. Self-host collapses to "owner = full" (tables empty). Tables: C.1 `IamPermissions` (seed), C.2 `IamRoles`, C.3 `IamRolePermissions` (unique `(RoleId, PermissionId)`), C.4 `IamPrincipals` (SaaS operators and machine service accounts), C.5 `IamRoleAssignments` (unique `(PrincipalId, RoleId, ScopeChannelId)`; optionally tenant-narrowed and time-boxed).

#### Domain D: Federation (GLOBAL, cross-instance trust)
D.1 `FederationPeers`; D.2 `FederationPeerKeys` (public keys verifying signed events, with rotation; unique `(PeerId, KeyId)`); D.3 `ChannelFederationOptIns` `[soft-delete]` (per-channel, per-type opt-in; default-deny, super-mod/broadcaster gated, reversible; unique `(BroadcasterId, PeerId, OptInType)`).

#### Domain E: Integration connections, tokens and bot accounts
Replaces the flat-token `Service` entity. Tokens live in a per-provider, crypto-shred-ready vault keyed off a DEK. One canonical connection table.
- **E.1 IntegrationConnections** `[soft-delete]`: one row per (channel or global, provider) connection; parent of encrypted tokens. Unique `(BroadcasterId, Provider, ProviderAccountId)`.
- **E.2 IntegrationTokens** `[soft-delete]`: encrypted OAuth secrets per type, tied to a per-tenant DEK. Unique `(ConnectionId, TokenType)`.
- **E.3 BotAccounts** `[soft-delete]`: bot identities (one shared plus optional per-channel custom).
- **E.4 ChannelBotAuthorizations** `[soft-delete]`: which bot identity speaks for the tenant. Unique `(BroadcasterId, BotAccountId)`.
- **E.5 MusicProviderConfig** `[soft-delete]` (NOT BUILT): one config row per (channel, provider) with provider rules in a `[VC:JSON]` blob, so a new provider needs no new table or migration. Replaces the per-provider Spotify/YouTube config tables.

#### Domain F: Twitch (streams, subs, followers, events, rewards, EventSub)
- **F.1 Streams**: one row per live broadcast; anchors session-scoped analytics.
- **F.2 TwitchSubscribers**, **F.3 TwitchFollowers** (NOT BUILT): viewer sub/follow records, EventSub-driven, never seeded. `TwitchSubscribers` is distinct from the streamer-billing `Subscriptions` (Domain N).
- **F.4 TwitchChannelEventLog** `[APPEND-ONLY]`: read-model of `EventJournal` for the dashboard activity feed.
- **F.5 Rewards** `[soft-delete]`: local source of truth for a channel-point reward, mirrored to and from Twitch.
- **F.6 RewardRedemptions** `[APPEND-ONLY]`: one canonical redemption table. Unique `(BroadcasterId, TwitchRedemptionId)`; indexes `(BroadcasterId, RedeemerUserId)` (erasure scrub) and `(BroadcasterId, RedeemedAt)`.
- **F.7 EventSubSubscriptions** `[soft-delete]`: transport-agnostic registry of every subscription (WS and conduit fields). Unique `(BroadcasterId, Provider, EventType, Version)`.
- **F.8 EventSubConduits** `[GLOBAL]`, **F.9 EventSubConduitShards** `[GLOBAL]`: the app-global SaaS conduit and its shard assignments; they survive restart and are not re-derived per subscription.
- **F.10 StreamPresets**, **F.11 ScheduledStreamChanges** (NOT BUILT): reusable title/game/tag presets and queued changes (index `(Status, ScheduledFor)` for the due-now sweep). `Channels` holds only the current values.
- Decision: no local mirror of active polls or predictions (F.12, F.13 dropped; `spec/broadcaster-liveops.md`).

#### Domain G: Content, chat and commands
- **G.1 ChatMessages** `[soft-delete]`: per-tenant chat log, anonymizable. Unique `(BroadcasterId, TwitchMessageId)`; index `(BroadcasterId, AuthorUserId, CreatedAt)` serves the mod panel and the erasure scrub.
- **G.2 Commands** `[soft-delete]`: a chat command across all three tiers (template, pipeline, code), no inline JSON blob. Unique `(BroadcasterId, NameNormalized)`.
- **G.2a ChannelBuiltinCommands** `[soft-delete]`: enable/disable and override state for seeded built-ins (for example `!followage`). A channel with no authored commands still has built-in toggles, so a missing seed never shows as zero commands. Unique `(BroadcasterId, BuiltinKey)`.
- **G.3 CommandCooldownStates**: high-frequency cooldown writes kept off the config row. Unique `(CommandId, UserId)`.
- **G.4 NamedCounters** `[soft-delete]`: persistent cross-command counters (`!deaths +1` gives `{{count.deaths}}`), distinct from per-run `set_variable` and the append-only `CommandUsage`. Unique `(BroadcasterId, Key)`.
- **G.5 Quotes** `[soft-delete]`: numbered channel quotes (owner `quotes.md`). Unique `(BroadcasterId, Number)`.
- **G.6-G.10 Giveaways, GiveawayEntries (unique per viewer per giveaway), GiveawayWinners `[APPEND-ONLY]`, GiveawayCodePools, GiveawayCodes** (prize codes stored AEAD-encrypted; index `(CodePoolId, Status)`). Owner `giveaways.md`.
- **G.11 EngagementConfigs**, **G.12 ViewerEngagementStates**: engagement-trigger config and per-viewer first-chat/streak state. Owner `engagement.md`.
- **G.13 CustomDataSources** `[soft-delete]`: channel-defined source producing normalized `custom.<name>` events (`custom-events.md`). Auth secret AEAD; latest value cached, not stored; history in the journal. Unique `(BroadcasterId, Name)`.
- **G.14 ViewerData**: writable per-viewer key/value store; see the per-viewer-data section.

#### Domain H: Pipelines and user-authored code
- **H.1 Pipelines**, **H.2 PipelineSteps**, **H.3 PipelineStepConditions**: normalized action pipelines reusable by commands, event responses and timers. `PipelineSteps.Order` is order-within-parent and the steps form a **tree**: block steps (`BlockKind` non-null) own ordered children via `ParentStepId` and `Branch` (`then`|`else`). Unique `(PipelineId, Order)`. Conditions are typed, queryable and fail-closed. `run_code` references an authored script.
- **H.4 PipelineExecutions** `[APPEND-ONLY]`: per-run telemetry (debug, DoS accounting, denial audit).
- **H.5 CodeScripts**, **H.6 CodeScriptVersions** `[APPEND-ONLY]`: a named T3 script with an active-version pointer for hot-swap; versions are immutable snapshots with validation and declared capabilities.
- **H.7 HttpEgressAllowlist** `[soft-delete]`: owner-approved egress destinations for `http_request`, `bot.http.fetch` and outbound webhooks (the SSRF boundary). Request-cap columns clamp outbound exfiltration.
- **H.8-H.10 OutboundWebhookEndpoints (Standard-Webhooks signed, SSRF-gated via H.7), OutboundWebhookDeliveries `[APPEND-ONLY]` (every attempt; idempotency is `IdempotencyKey` O.4 with `Scope="webhook:out"`, not a column here), InboundWebhookEndpoints (verified per adapter, deduped via `IdempotencyKey`, journaled as `EventJournal.Source="webhook"`).** Owner `webhooks.md` §1.
- **H.11 InstalledBundle** `[soft-delete]`: tracks an installed import/marketplace bundle (`marketplace.md`) for update and uninstall. The catalog lives in the separate NoMercy-hosted marketplace service.

#### Domains I and J: Timers, event responses, moderation
- **I.1 Timers**, **I.2 EventResponses**: scheduled rotating messages with activity gating; per-event bot reactions (pipeline responses reference `Pipelines`).
- **J.1 ModerationQueueItems**: unified mod queue (AutoMod holds, reports, bot flags).
- **J.2 ModerationActions** `[APPEND-ONLY]`: authoritative mod-action audit (local, shared-chat, network-nuke) with revert linkage. Built as `ModerationHistoryEntry`.
- **J.2a NetworkNukeBatches**: the set of channels one network-nuke hit, so an un-nuke reverses every fan-out row as one unit. Not `ITenantScoped` (`OriginBroadcasterId`).
- **J.4 UserModerationHistory** (projection, rebuildable from J.2), **J.5 UserTrustScores** (per-channel trust/heat, rebuildable), **J.6 ChatFilters**, **J.7 AutoModConfigs** (`ShieldModeActive` mirrors Twitch's live Shield Mode; Twitch is the system of record).
- **J.8 ViewerReports**, **J.8a ViewerReportEvidence**: reports feed the queue. Decision: evidence is a join table (FK-enforced, indexable, erasure-cascading), not an inline `List<long>` blob.
- **J.9 SharedBanSettings**, **J.9a SharedBanTrustedChannels**: per-channel opt-in, default-deny, super-mod gated shared-chat ban propagation. Decision: the trust list is a join table, not an inline `List<guid>` blob.
- **J.10 ModerationEscalationPolicies**: explicit discrete ladder (offense count to action), complementary to the continuous heat-driven path (`UserTrustScores`). **J.11 ModerationEscalationStates**: a mutable per-subject offense tally; the forgiveness reset clears it.
- **J.12 ChannelModerationStanding**: the negative bot-side moderation axis (graduated ignore tiers); `moderation.md` §1 J.12 and §9 decision 3.

#### Domain K: Economy
- **K.1 CurrencyConfig**, **K.1a EarningRules** (per-source earn rate and caps for watch-time, chat, follow, sub, bits, raid, redemption), **K.2 CurrencyAccounts** (balance folds over the ledger).
- **K.3 CurrencyLedgerEntries** `[APPEND-ONLY]`: immutable, event-sourced currency journal. Every balance is a fold; corrections are reversing entries. It is an independent source of truth, not a projection (see event-store §1.1).
- **K.4-K.6 SavingsJars, SavingsJarMemberships, JarContributions** `[CROSS-TENANT]`: pooled cross-channel account. RLS is membership-based, not single-tenant; the membership predicate is the cross-tenant guard. Contributions are immutable with federation-enforced source channel and actor.
- **K.7 GameConfigs**: per-channel fun-money game config. The bet currency is non-purchasable, non-cashable loyalty currency, so this is not regulated gambling. `Requires18Plus` is an optional, off-by-default streamer toggle (community vibe, advertiser-friendliness), not a compliance requirement. When false, plays run with no age check (`economy.md` §3.5).
- **K.8 ViewerAgeConsents**: a per-channel cache for the optional 18+ toggle. It is "remember this viewer is 18+ in this channel", not a special-category consent store. Age is regular personal data, not Art. 9. It carries both self-confirmation (`ConfirmationMethod=self_confirm`, backed by a `ConsentRecords` row) and provable-adult inferences (`inferred_account_age`, `inferred_twitch_personnel`; `ConsentRecordId=Guid.Empty`). The gate reads `Users.AccountCreatedAt` and `Users.Type` live instead of snapshotting them. Inferences never reach the consent ledger (gdpr-crypto §3.6).
- **K.9 GamePlays** `[APPEND-ONLY]`, **K.9a GameSessions** (stateful overlay-game rounds, owner `live-games.md`; instant games create no session), **K.10 CatalogItems** (spend catalog), **K.11 CatalogPurchases** `[APPEND-ONLY]` (price and name snapshot).

#### Domain L: Leaderboards, song requests, media share
- **L.1 LeaderboardConfigs**, **L.2 LeaderboardOptOuts**, **L.3 LeaderboardSnapshots** `[APPEND-ONLY]` (frozen standings; anonymizable while preserving ranks). L.1 and L.3 have a nullable `BroadcasterId` and are not `ITenantScoped`.
- **L.4 SongRequestQueues** (NOT BUILT): one interleaved fair queue both providers feed. `MaxPerUser` was removed; the per-standing `PendingLimits` plus `PaidPendingLimit`/`PerStreamLimit` replace it. `SpotifyLockedDevice*` remembers the preferred Spotify device.
- **L.5 SongRequestItems** (NOT BUILT): one canonical SR item; history is this table filtered by terminal `Status`. `waiting` means provider or environment unavailable: indefinite, skipped by the playable-head rule, never auto-removed, no retry consumed. `retrying` means a transient per-item error on a healthy provider: bounded exponential backoff (`RetryCount`/`NextRetryAt`, about 3 attempts) before removal.
- **L.6-L.9** (NOT BUILT): trust scores (rebuildable), bump raffle rounds (`*Snapshot` columns freeze the L.4 config at open), raffle entries `[APPEND-ONLY]`, bump tokens (granted when a winner has no queued song; consumed on the next request into the bump band).
- **L.10 MediaShareConfigs**, **L.11 MediaShareRequests**: closed source set (Twitch clips and YouTube), safe-by-default approval, hard duration cap. The overlay pulls the next approved item in `(Status, QueuePosition)` order (`media-share.md`).

#### Domain M: Analytics
M.1 `ViewerProfiles` (anonymization anchor and FK root for detailed tracking); M.2 `WatchSessions` `[APPEND-ONLY]` (presence-verified intervals, the anti-AFK basis for watch-time earning); M.3 `WatchStreaks`; M.4 `MessageActivityDaily`; M.5 `CommandUsage` `[APPEND-ONLY]`; M.7 `ViewerEngagementDaily`; M.8 `ChannelAnalyticsDaily` (pure counts, survives any viewer erasure). M.6 `SongRequestHistory` was REMOVED (deduped): use `SongRequestItems` (L.5) filtered by terminal `Status`.

#### Domain N: Billing and monetization
- **N.1 BillingTier** `[GLOBAL]`: **Hosted/SaaS is paid-only; there is no free hosted tier.** Seeded public plans: `base` (399 cents), `pro` (799), `premium` (1499), all `IsPublic=true`. The `free` row is `PriceCents=0`, `IsPublic=false`, only the internal marker for self-host and unbilled installs; SaaS signup can never land on it. `AllowsCustomBotName` is true for `pro` and up only (`base` uses the shared platform bot; self-host always allows a custom bot identity). Seed values: `spec/monetization-billing.md` §10.
- **N.2 TierLimit** `[GLOBAL]`: per-tier quotas around real cost drivers. `LimitedResourceRegistry` (`server/src/NomNomzBot.Application/Contracts/Billing/LimitedResourceRegistry.cs`) is the single declaration of every limit key.
- **N.3 Subscriptions** (streamer billing; supersedes `ChannelSubscription`; has `TrialEndsAt`, `GracePeriodEndsAt`), **N.4 Invoice** (synced from Stripe, deduped), **N.5 UsageRecord** (`MetricKey` covers `sandbox_exec_ms`, matching `TierLimit.sandbox_exec_ms`), **N.6 FoundersBadge** (persists across tier changes), **N.7 InviteCode**.

#### Domain O: Event store, GDPR/compliance and audit
- **O.1 EventJournal** `[APPEND-ONLY]`: the source of truth. Immutable, ordered per tenant; all read models derive and replay from it. Immutability is reconciled with GDPR by per-subject crypto-shred. Unique `(BroadcasterId, StreamPosition)` for idempotent replay.
- **O.1a EventSubjectKeys**: links each subject's DEK to a multi-subject event (gift sub, raid), so erasing one subject shreds only their slice while the event stays replayable.
- **O.2 EventSnapshot** (NOT BUILT), **O.3 ProjectionCheckpoint** (per-projection cursor), **O.4 IdempotencyKey** (at-most-once guard for events, webhooks and mutating requests), **O.5 ConsentRecords** (authoritative consent and lawful-basis ledger covering 18+ gambling, pronouns and ToS; `ViewerAgeConsents` is its fast economy-side cache), **O.6 ErasureRequest**.
- **O.8 ModerationAuditLog** (NOT BUILT), **O.9 IamAuditLog** (Plane-C accountability: cross-tenant and privileged operator actions, allow/deny, break-glass; the one canonical IAM audit), **O.10 ComplianceAuditLog** (erasure, export and consent audit; supersedes `DeletionAuditLog`), all `[APPEND-ONLY]`.
- **O.11 CommandLogEntry** `[APPEND-ONLY, monotonic]` (NOT BUILT): durable log-first intake. Every authorized inbound action is appended here (O(1)) and drained by fair workers (`spec/scaling-qos.md` §2). It is the intake log, never a replay source.

#### Domain P: TTS, widgets and platform config
- **P.1 TtsConfig**: per-channel behavior and provider choice; BYOK keys sit under the same AEAD envelope (Cipher + Nonce + KeyVersion) so the per-tenant DEK shreds them. **P.1a TtsApprovalQueueEntry**: default-deny pre-speak review gate when `TtsConfig.ModApprovalRequired` is on (`tts.md` §1). **P.2 TtsVoice** (global seed), **P.3 UserTtsVoice**, **P.4 TtsUsageRecord** `[APPEND-ONLY]` (survives erasure as an anonymized aggregate), **P.5 TtsCacheEntry** `[GLOBAL]` (content-addressed, not PII; `AudioData` is nullable and bytes live at `StorageRef` when `StorageKind != inline`).
- **P.6 Widget**, **P.7 WidgetVersion** `[APPEND-ONLY]`, **P.8 WidgetGalleryItem** `[GLOBAL]` (seeded first-party `in_repo` items plus GitHub-pinned community submissions), **P.9 WidgetGallerySubmissionEvent** `[GLOBAL, APPEND-ONLY]` (re-verify on pin update; never auto-pull HEAD).
- **P.10 Discord tables**: both-opt-in handshake (server-approved AND streamer-enabled); supersedes `DiscordServerAuthorization`.
- **P.11 AppSetting**: plain-CRUD config (global, per-tenant, secrets), not journaled. **P.12 DeploymentProfile** `[GLOBAL, single-row]`: the one boot-time profile decision and every adapter selected; per-user `GuidanceLevel` moved to `UserPreferences`. **P.13 FeatureFlag / FeatureFlagOverride** (`MinTierId` FK).
- **P.14 ObsConnections** (`obs-control.md`), **P.15 SupporterConnections**, **P.16 SupporterEvents** `[APPEND-ONLY]` (the unique key drops provider replays), **P.17 AutomationApiToken** (secret stored hashed, shown once; `TokenPrefix` identifies it), **P.18 SoundClip** (audio blob in `ISoundClipStore`), **P.19 VtsConnection** (plugin token AEAD).

#### Domain Q: Crypto key registry (crypto-shred linchpin)
- **Q.1 CryptoKey**: per-tenant and per-subject DEK metadata, never raw keys. Destroying a row makes ALL ciphertext under it (tokens, email, event PII, audit PII, billing email, BYOK keys) permanently unrecoverable.
- **Q.2 KeyUsageBinding**: inventory of which table/column is encrypted under each DEK; feeds `ComplianceAuditLog.KeysShredded`. Unique `(CryptoKeyId, ResourceTable, ResourceColumn)`.
- **Q.3 TenantSequences**: app-assigned per-tenant monotonic counters. Read-and-increment `NextValue` under a row lock (`SELECT ... FOR UPDATE` on Postgres, `BEGIN IMMEDIATE` on SQLite), serialized by the unique key.

#### Domain R: Lookups and per-user preferences
- **R.1 Pronouns** `[GLOBAL, seed]`: a normalized lookup, NOT an enum, because TTS and pronunciation templating need the grammar attributes. Seed data is never PII; only the per-user selection is scrubbed.
- **R.2 UserPreferences** (NOT BUILT): per-user, cross-tenant preferences, including `GuidanceLevel`.

#### Domain S: Platform content and reset-to-default
Owner spec `spec/platform-admin.md` §2-§3. Platform-authored content (system commands, first-party widgets, pipelines, code scripts, event responses, timers, rewards, pick lists) ships as versioned **definitions**; a tenant's own row records where it came from.
- **S.1 PlatformContentDefinitions** `[GLOBAL]`: one shipped piece of content, unique `(Kind, Key)`; owns ordered **S.2 PlatformContentVersions**. `RetiredAt` stops future installs and never touches installed tenant copies.
- **S.3 PlatformContentPublishJobs**: one publish run with its preview (blast radius shown before confirm); modes `publish_as_new`|`update_in_place_where_untouched`|`force`.
- **S.4 PlatformEventResponseDefaults**, **S.5 PlatformBuiltinReplyDefaults** (unique `(BuiltinKey, Slot)`): the platform defaults a channel resets to. A channel's reply overrides live in `ChannelBuiltinCommands.OverridesJson`; reset clears the override.
- **S.6 `IPlatformSourced` provenance columns** on eight tenant tables (`Widgets`, `Pipelines`, `CodeScripts`, `EventResponses`, `Timers`, `PickLists`, `Rewards`, `ChannelBuiltinCommands`): `PlatformSourceDefinitionId` (a provenance pointer, not a live FK), `PlatformSourceVersion`, `PlatformSourceHash` (the row is "untouched" while it matches; this makes `update_in_place_where_untouched` safe), `PlatformSourceSyncedAt`.

### 4. TENANT-ISOLATION STORY (RLS-ready)

- **Tenant-scoped:** every entity implementing `ITenantScoped` (`Guid BroadcasterId`) gets the EF global query filter. List: `git grep -l "ITenantScoped" server/src/NomNomzBot.Domain`. `Channels` is the tenant root (its own `Id` is the tenant id).
- **Tenant key present, NOT `ITenantScoped` (no ambient filter; read through an explicit predicate):**
  - Nullable `BroadcasterId` (null = platform-wide): `ConsentRecords`, `AuthSessions`, `IntegrationConnections`, `IntegrationTokens`, `CryptoKeys`, `KeyUsageBindings`, `ErasureRequests`, `ComplianceAuditLogs`, `EventJournals`, `ProjectionCheckpoints`, `EventSubjectKeys`, `IdempotencyKeys`, `LeaderboardConfigs`, `LeaderboardSnapshots`; legacy `Services`, `Configurations`, `Storages`.
  - Non-null: `TenantSequences`.
  - Differently named column: `Streams`, `PlatformConnections`, `ChannelEvents` (`ChannelId`); `IamRoleAssignments` (`ScopeChannelId`); `IamAuditLogs` (`TargetBroadcasterId`); `SongRequestQueueItems` (`BroadcasterId` as a string, the in-memory queue key).
- **Cross-tenant (membership/trust predicate, not one `BroadcasterId`):** `SavingsJars` (`OwnerBroadcasterId`), `SavingsJarMemberships` (`MemberBroadcasterId`), `JarContributions` (`SourceBroadcasterId`), `NetworkNukeBatches` (`OriginBroadcasterId`). Jar predicate: `JarId` is in the jars where this tenant has an accepted `SavingsJarMembership`. Federation propagation rows are gated by `ChannelFederationOptIns` + `FederationPeers.TrustState`.
- **Global (NO tenant column; guarded by IAM, trust or seed reference, not RLS):** `Users`, `UserIdentities`, `Pronouns`, `BotAccounts`, `RefreshTokens`, `IpcDevModeKeys`, `DeletionAuditLogs`, all `Iam*`, `ActionDefinitions`, `BillingTiers`, `TierLimits`, `PricedUnits`, `InviteCodes`, `FederationPeers`, `FederationPeerKeys`, `DeploymentProfiles`, `FeatureFlags`, `TtsVoices`, `TtsCacheEntries`, `WidgetGalleryItems`, `WidgetGallerySubmissionEvents`, `EventSubConduits`, `EventSubConduitShards`, platform-content tables (Domain S).
- **SQLite/self-host:** `RlsEnabled=false`. The EF global query filter is the sole isolation mechanism (same filter code path, no RLS policies).

### 5. GDPR STORY (erasure/anonymization, cascade-safe)

**PII surface (the only columns touched on erasure):**
- **[PII-hash]**: every `*TwitchUserId`, `*DiscordMemberId`, `ApprovedByDiscordUserId`, `SubjectTwitchUserId`, `ActorTwitchUserId` (F.4), `EventJournal.ActorExternalUserId` becomes one consistent deterministic hash in a single transaction.
- **[PII-scrub]**: `Username`+`UsernameNormalized`, `*DisplayNameSnapshot`, `*UsernameSnapshot`, `ChatMessages.Content`, `MessageContentSnapshot`, `UserNotes.Content`, free-text `Reason`/`UserInput`/`InputArgs`/`ArgsSnapshot`/`GuildName` are nulled or tombstoned. Every snapshot-bearing append-only table carries a `(BroadcasterId, SubjectUserId)` index so the scrub is an indexed lookup.
- **[PII-shred]**: `EmailCipher`, `IpAddressCipher`, all `*TokenCipher`/`CipherText`, `Azure/ElevenLabsApiKeyCipher`, `Billing/StripeCustomerIdCipher`, `SecureValueCipher`, `EventJournal.Payload` (when encrypted) become unreadable by destroying the DEK.
- **[PII-S9]**: `Users.PronounId` + `AltPronounId` are nulled.

**Erasure procedure (O(1), cascade-safe by surrogate keys):**
1. Anonymize identifiers in place: hash `Users.TwitchUserId` and every denormalized `*TwitchUserId`; scrub names; null pronouns and snapshot columns; set `Users.IsAnonymized=true`. The FK graph is untouched.
2. Crypto-shred: find the subject's DEKs via `Users.SubjectKeyId`, `EventSubjectKeys` and `KeyUsageBinding`; set `CryptoKey.Status=destroyed`, drop `WrappedKeyMaterial`, set `DestroyedAt`. Backups are covered.
3. Revoke auth: revoke all `RefreshTokens`/`AuthSessions` by `UserId`.
4. Scrub residual IPs in `AuthSessions`, `ConsentRecords`, `IamAuditLog`.
5. Set `ConsentRecords.Status=withdrawn` where applicable.
6. Audit: write `ErasureRequest` (completed) and `ComplianceAuditLog` (`SubjectIdHash`, `TablesAffected`, `RowsAffected`, `KeysShredded`). These keep only the hashed subject id.

**Export:** `ErasureRequest.RequestType=export` produces machine-readable JSON at `ExportLocation`, audited in `ComplianceAuditLog`.

**Retention:** data is stored **permanently**. No auto-purge, no tiered horizon. Append-only journals (chat logs, event journal, audit) are immutable and never row-deleted. PII is removed exclusively by manual crypto-shred erasure-on-request; journals are scrubbed in place. Daily aggregates carry non-PII counts and are kept indefinitely.

### 6. KEY DELTAS FROM THE PRE-REBUILD SCHEMA

1. `User.Id`/`Channel.Id` raw-Twitch-id string PKs became surrogate `guid` PKs. Twitch ids are indexed `TwitchUserId`/`TwitchChannelId` attributes. This is the precondition for cascade-safe erasure.
2. `ITenantScoped.BroadcasterId` widened `string` to `Guid`.
3. `Permission` became `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants`.
4. `ChannelModerator` became `ChannelMemberships` + `ChannelCommunityStandings`.
5. `Service` (inline tokens) became `IntegrationConnections` + `IntegrationTokens` + `CryptoKey`.
6. `ChannelBotAuthorization`/`DiscordServerAuthorization` (int PKs) became guid with a `BotAccounts` link and `DiscordGuildConnection` (both-consent).
7. `ChannelSubscription` (streamer billing) became `Subscriptions`; viewer subs are the separate `TwitchSubscribers`.
8. `EventSubscription` became `EventSubSubscriptions` (transport and conduit aware).
9. `Configuration` became `AppSetting`; `DeletionAuditLog` became `ComplianceAuditLog`.
10. Inline pipeline JSON blobs on Command/Reward/EventResponse became normalized `Pipelines`/`PipelineSteps`/`PipelineStepConditions`.
11. FK-in-JSON-blob became join tables (J.8a, J.9a). `EventJournal (BroadcasterId, StreamPosition)` is UNIQUE; positions come from `TenantSequences`, never DB auto-increment. `Pronouns` stays a lookup table.
12. `Commands.PrefixMode`/`CustomPrefix`/`MatchMode`/`MatchPattern` is the per-command trigger model. `Regex` is a first-class match mode made ReDoS-safe by .NET `RegexOptions.NonBacktracking` via `IRegexMatcher`; `Channels.CommandPrefix` (default `!`) is the channel default (owner `commands-pipelines.md`).

**Overlaps deduped:** one `EventJournal`, one `RewardRedemptions`, one `SongRequestItems` (no `SongRequestHistory`), one `IamAuditLog`, one `IntegrationConnections`, one IAM principal table; `ViewerAgeConsents` sits on the authoritative `ConsentRecords`.

## event-store

**As built (2026-09-30):** the append/read core, bus capture, projections, upcasting, the sequence allocator, payload encryption, portable export/import, legacy backfill and the projection driver. **Not built:** `IReplayService` (§3.4), `ISnapshotStore` + `EventSnapshot` (§3.5), `IEventCryptoShredLinker` (§3.9), `IIdempotencyGuard` (§3.10), a dedicated `EventJournalRepository` (§3.11) and the read/replay/projection-admin routes (§5.2). These stay as target design.

**Owner area:** append-only `EventJournal` (per-tenant `StreamPosition`), projections and checkpoints, replay, snapshots, `EventSubjectKeys`, crypto-shred linkage.

**Design record:** the journal is append-only and permanent (any hot/cold split is a storage optimization only). Replay is occasional (backfill, disaster recovery, retrigger), so snapshots are optional. Erasure destroys the per-subject key; the journal stays immutable. Events are versioned and upcast on replay.

**Binding conventions:**
- `Result`/`Result<T>` over exceptions or null. Repository + `IUnitOfWork`; no raw `DbContext` in controllers. Newtonsoft.Json for payloads.
- Append-only tables carry `CreatedAt` only and do not inherit `BaseEntity`.
- Journal, projection, snapshot and idempotency rows allow a platform-global scope (null), so they expose `Guid? BroadcasterId`, do NOT implement `ITenantScoped`, and are excluded from the tenant query filter (replay and projection read across tenants by design).

### 1. Entities
Code: `server/src/NomNomzBot.Domain/EventStore/Entities/` (`EventJournal`, `EventSubjectKey`, `ProjectionCheckpoint`, `TenantSequence`); EF configs in `NomNomzBot.Infrastructure/EventStore/Persistence/`. `IdempotencyKey` lives in Domain with `IApplicationDbContext.IdempotencyKeys`. Columns follow Domain O and Q above. Facts the code does not show:
- `EventJournal.Source` is one of `eventsub`|`domain`|`irc`|`import`|`federation`|`webhook`.
- `ProjectionCheckpoint` status: `running`|`rebuilding`|`faulted`|`paused`; unique `(ProjectionName, BroadcasterId)`.
- `IdempotencyKey` unique `(Scope, Key, BroadcasterId)`; economy and Kick ingest use the table directly.
- `TenantSequence` unique `(BroadcasterId, SequenceName)`. This subsystem owns `event_stream_position`; economy owns `currency_ledger_position`.
- `CryptoKey` is owned by `gdpr-crypto.md`; this subsystem only holds `SubjectKeyId` FKs and reads `Status`. F.4, F.6 and K.3 are read-models that FK `EventJournal.EventId`.

#### 1.1 Log-first runtime: intake log vs outcome log
- **`CommandLogEntry` (O.11, `scaling-qos.md`) is the durable INTAKE/work log.** The edge tier authorizes an inbound action and appends one row as its only synchronous hot-path work, then ACKs. Rows are pruned by retention once `done`.
- **`EventJournal` (O.1) is the durable OUTCOME/fact log.** A worker pulls a ready `CommandLogEntry`, re-checks invariants, runs the action, emits domain events that are journaled, and advances projections.
- **Replay and every projection derive from `EventJournal` ONLY.** `CommandLogEntry` is never a replay source.
- **Two tables that FK the journal are NOT projections and are never rebuilt by `IProjection.ResetAsync` or replay:** `K.3 CurrencyLedgerEntries` is an independent append-only source of truth with its own `TenantPosition` (sequence `currency_ledger_position`, separate from `event_stream_position`). The economy writes a ledger entry and a journal event together.
- **`WatchSessions` (M.2) and `WatchStreaks` (M.3) ARE projections** rebuilt from the journal (`WatchSessionProjection`, `WatchStreakProjection`).

### 2. Domain events
No new business events. The store is a durable subscriber to the event bus and journals every `IDomainEvent`. Two lifecycle events exist in `NomNomzBot.Domain/EventStore/Events/` (sealed classes on `DomainEventBase`): `ReplayStatusChangedEvent` and `EventPayloadShreddedEvent`. Nothing publishes them yet; their publishers are the unbuilt `IReplayService` and `IEventCryptoShredLinker`.

### 3. Service interfaces
Code: `server/src/NomNomzBot.Application/Contracts/EventStore/` (`IEventJournal`, `IEventStoreSubscriber`, `IJournalPostCommitHook`, `IProjection`, `IProjectionRunner`, `IEventUpcaster`, `ITenantSequenceAllocator`, `IEventPayloadProtector`, `IEventJournalPortabilityService`, `ILegacyChannelImportService`). Implementations: `NomNomzBot.Infrastructure/EventStore/`. All of §3.1-3.3, 3.6-3.8 and 3.12 are built; signatures live in those files.
- **Capture:** handlers resolve per concrete `TEvent`, so capture runs from the `EventBus` publish path through `JournalingEventBusDecorator`, not 50 hand-written handlers.
- **`IJournalPostCommitHook`:** the decorator's only extension point. Subsystems that react to every journaled event (for example `webhooks.md`'s `OutboundWebhookFanoutHandler`) register a hook with `AddImplementationsOf<IJournalPostCommitHook>`.
- **3.4 `IReplayService` (NOT BUILT):** a rebuild today is `IProjectionRunner.RebuildAsync`, driven per channel by `ILegacyChannelImportService.RebuildProjectionsAsync` (`POST .../rebuild-projections`). The `import-replay` projection is a deliberate silent no-op.
- **3.5 `ISnapshotStore` (NOT BUILT):** replay folds from position 0. Snapshots carry `SnapshotVersion`; a stale snapshot is ignored and the projection folds forward from an earlier one.
- **3.6 Upcasting:** a schema change is never a domain event; it is an EF migration. The journal is immutable, so old rows keep their `EventVersion` and `Payload`. Additive change needs no upcaster (Newtonsoft tolerates missing and extra members). A breaking change registers an `IEventUpcaster` keyed `(EventType, FromVersion)` (compiled code, no DB table); the registry chains v1 to v2 to v3 on read. The current version is the highest registered `FromVersion` + 1 (`1` when none). The read path (`JournaledDomainEventReader`) opens the payload, upcasts, then deserializes into the CLR type from the closed `DomainEventTypeRegistry`, never a type name taken from the row.
- **3.9 `IEventCryptoShredLinker` (NOT BUILT):** `EventSubjectKey` exists but nothing links multi-subject keys. The payload protector seals a row under the single ACTOR's DEK (`EventJournal.SubjectKeyId`).
- **3.10 `IIdempotencyGuard` (NOT BUILT):** callers use the `IdempotencyKey` table directly.
- **3.11 Repository (NOT BUILT as a class):** `EventJournalService` uses `IApplicationDbContext` + `IUnitOfWork`. YAGNI for the simple keyed upserts.
- **3.12 Portability (built):** `EventJournalPortabilityService` (JSONL export/import) and `LegacyChannelImportService` (legacy backfill plus projection rebuild), both owner-gated through the `{channelId}` route. `EventStoreProjectionDriver` (hosted) advances every non-paused projection to the journal head.

### 4. DTOs
`NomNomzBot.Application/Contracts/EventStore/` (`EventJournalReadContracts.cs`, `EventStoreContracts.cs`). Reuse `PagedList<T>` and `PaginationParams`; no parallel paging type.

### 5. Controller endpoints
`EventStoreController` (`server/src/NomNomzBot.Api/Controllers/V1/EventStoreController.cs`), route `api/v1/event-store/channels/{channelId}`. Every route is management plane, tenant-scoped, with a Gate-2 `[RequireAction]` key. Every built route floors at `Broadcaster`. Routes and DTOs: `server/openapi/v1.json`.

| Route | Gate-2 action key | Note |
|---|---|---|
| `POST /export` | `eventstore:export` (`grant:false`) | JSONL download; `PayloadJson` as stored (ciphertext when encrypted) |
| `POST /import` | `eventstore:import` (Critical, `grant:false`) | idempotent (duplicate `EventId`s skipped), upcast on read, atomic; empty file is 400 |
| `POST /replay` | `eventstore:replay:write` | runs `RunOnceAsync("import-replay")` for the tenant only |
| `POST /import-legacy` | `eventstore:import:legacy` (Critical, `grant:false`) | |
| `POST /rebuild-projections` | `eventstore:projection:rebuild` | |

**Planned routes, NOT BUILT** (they belong to the unbuilt `IReplayService` and the projection-admin surface): journal list and by-id read, per-channel projection list and rebuild, `replay/range`, `replay/republish`, replay status and cancel, global projection list, pause and resume. Seeded action key: `eventstore:journal:read` (Broadcaster). `eventstore:projection:read` (Moderator) and `eventstore:replay:republish` (Broadcaster) are not seeded; seed each with its route. Global routes are platform plane (`audit:read`; pause and resume `iam:manage`). No endpoint exposes append (bus subscriber only) or decrypted PII.

### 6-8. Pipeline actions, DI, dependencies
- No pipeline actions; the store is infrastructure beneath the pipeline engine.
- DI: `server/src/NomNomzBot.Infrastructure/DependencyInjection.cs` (`// Event store` block). Run-once guard is chosen by DB provider: SQLite uses `NoOpRunOnceGuard`; any Postgres profile uses `PostgresRunOnceGuard` (`pg_try_advisory_lock`). `ITenantSequenceAllocator` SQL differs per provider. `IEventPayloadProtector` rides `gdpr-crypto` `ISubjectKeyService`. Unbuilt services have no registration.
- Not used: MediatR, Roslyn, MassTransit, Quartz/Hangfire, `DistributedLock.Postgres`, any JSON converter package (hand-rolled `ValueConverter`). Libraries: `Directory.Packages.props`.

### 9. Decisions (resolved)
1. **Plaintext snapshot scrub plus one-subject-per-event enforcement is the design** (decisions #10). O(1) crypto-shred holds for `[PII-shred]` ciphertext (the journal `Payload`); `[PII-scrub]` plaintext snapshot columns in read-models and any not-yet-linked multi-subject events are erased by row-level erasure. Backfilling links for historical multi-subject rows is a separate vertical slice that depends on the linkage seam.
2. **The replay/driver run-once guard is `IRunOnceGuard`** (decisions #8), owned by the platform-conventions §3.8 seam. Single-instance deployments run with the no-op guard; multi-instance Postgres uses `PostgresRunOnceGuard`. `EventStoreProjectionDriver`, `ProjectionRunner` and a future `IReplayService` take `IRunOnceGuard`.

## per-viewer-data

**Why.** The legacy bot "tracks everything a viewer has done" and exposes a `Stats` command. The inputs already exist (analytics projections, the economy wallet, the journal); this slice adds a writable per-viewer store and the surfaces.

### 0. Decisions (binding)
- **D1 Writable per-viewer KV `ViewerDatum` (G.14):** the per-viewer analog of `NamedCounter`. Unique `(BroadcasterId, ViewerUserId, Key)`, string `Value`. Three actions: `set_viewer_data` (upsert), `adjust_viewer_data` (atomic numeric increment), `clear_viewer_data` (bulk-clear one key for every viewer in the channel, for example to reset a lurk flag at go-live).
- **D2 Compose, never duplicate, the aggregate profile.** "Everything a viewer has done" is `IViewerProfileService.GetProfileAsync` (`ViewerProfileSummaryDto`, served by `CommunityController.GetProfile`; its `FreeFormData` is the `ViewerDatum` map) and `IViewerAnalyticsService.GetProfileAsync`. No new profile projection or read endpoint.
- **D3 Surface in the pipeline layer.** `{{viewer.data.<key>}}` and `{{target.data.<key>}}` (the `{{count.*}}` pattern): the resolver's async pre-pass `ResolveViewerDataAsync` bulk-loads only the referenced keys into the variable bag, so rendering does no I/O; unset keys render empty. Per-viewer stat helpers from M.1: `{{viewer.messages}}`, `{{viewer.watchtime}}`, `{{viewer.firstseen}}`, `{{viewer.redemptions}}`, `{{viewer.songrequests}}` and `{{target.*}}` mirrors. A never-seen viewer renders honest zeros. Existing helpers (`{{target.balance}}`, `{{target.followage}}`, `{{economy.rank:user}}`) are not redefined.
- **D4 `!stats` and `!profile` built-ins:** two `IBuiltinCommand`s (`BuiltinKey` `stats` and `profile`, one shared `StatsBuiltinBase`, not aliases) show a viewer's headline stats for the caller or a `@target`. Everyone, 5 s default cooldown. Parity with the legacy `Stats` command. The reply is the `stats` response-slot group (`BuiltinResponseSlots.Stats`: `Profile`, `NotSeen`, `AccountUnresolved`), customizable with `{stats.*}` helpers (`user`, `messages`, `watchtime`, `points`, `rank`/`rankpart`, `streak`/`streakpart`, `firstseen`). Code: `server/src/NomNomzBot.Infrastructure/ViewerData/Builtins/StatsBuiltins.cs`.
- **D5 Privacy-proportionate.** `ViewerDatum` is ordinary personal data, not special-category. On erasure a subject's rows are hard-deleted across every channel, soft-deleted rows included (`ErasureService`). Writes are tenant- and viewer-scoped with **fixed** safety-baseline caps (not tier-scaled): key is a lowercase slug of at most 50 chars, value at most 500 chars, at most 100 live keys per viewer per channel. Over-cap is rejected, never truncated.
- **D6 Schema delta:** G.14 only. The three actions, the template helpers and the built-ins are in `commands-pipelines.md`.

### 1-6. Code
- Entity: `ViewerDatum` (Domain `ViewerData/`), soft-delete, `ITenantScoped`. No domain events; writes are pipeline side effects already journaled via the pipeline-execution record.
- Service: `IViewerDataService` (`server/src/NomNomzBot.Application/ViewerData/Services/IViewerDataService.cs`), impl `ViewerDataService` in `NomNomzBot.Infrastructure/ViewerData/`. Actions: `Infrastructure/ViewerData/PipelineActions/` (category `pipeline.category.viewer_data`). `Target` accepts a `{variable}` reference, `@login`/login, a platform id or a user Guid; an unseen login fails with `NOT_FOUND`.
- REST: `ViewerDataController` (`server/src/NomNomzBot.Api/Controllers/V1/ViewerDataController.cs`), `api/v1/viewers/{viewerId}/data` (GET list, PUT and DELETE `/{key}`). `{viewerId}` is a user Guid or a Twitch user id. Action keys `viewerdata:read` and `viewerdata:write` both default to **Moderator** (`management`, `Low`): browsing and hand-editing pipeline output is reversible bot-internal tooling; a channel may raise either.
- DI: `Infrastructure/DependencyInjection.cs` (convention scan; no `AddViewerData()`).
- Tests must prove: set upserts the right row and a second set overwrites (no duplicate); adjust from unset starts at `Delta` and is atomic under concurrent increments (final value is the sum); over-cap is rejected.

## gdpr-crypto

**Area:** crypto-shred service, per-subject DEK lifecycle (`CryptoKey`), key-vault adapter (OS secure store or envelope KMS), anonymization, erasure requests and audit, consent, AES-256-GCM + HKDF primitives.

The legacy `IEncryptionService` (AES-CBC, key=`SHA256(rawKey)`, no MAC, no AAD: a cross-tenant transplant defect) and `IGdprService` are retired and superseded by the interfaces below. `DeletionAuditLog` is replaced by `ComplianceAuditLog` (O.10).

### 1-2. Entities and events
Entities (all in the schema above): `CryptoKey` (Q.1), `KeyUsageBinding` (Q.2), `EventSubjectKey` (O.1a), `ConsentRecords` (O.5), `ErasureRequest` (O.6), `ComplianceAuditLog` (O.10). Code: `server/src/NomNomzBot.Domain/Identity/Entities/CryptoKey.cs`. Five events (`SubjectErasureRequested/Completed/Failed`, `SubjectDataExported`, `ConsentChanged`) in `server/src/NomNomzBot.Domain/Identity/Events/GdprEvents.cs`, carrying the hashed subject only.

### 3. Service interfaces
Code: `server/src/NomNomzBot.Application/Common/Interfaces/Crypto/` (`IKeyVault`, `IFieldCipher`) and `server/src/NomNomzBot.Application/Services/` (`ISubjectKeyService`, `IConsentService`, `IErasureService`, `IDekRotationService`). Impl: `NomNomzBot.Infrastructure/` (for example `Identity/ErasureService.cs`). Facts the signatures do not show:
- **`IFieldCipher`:** AES-256-GCM, 16-byte tag, 96-bit random nonce per call, **AAD = `tenantId||provider||tokenType||keyVersion`** (anti-transplant). Stateless; takes the unwrapped DEK explicitly.
- **`IKdf`:** HKDF-SHA256 for purpose-separated subkeys.
- **`ISubjectKeyService`:** the only component that materializes plaintext DEKs (transiently, zeroed after use).
- **Anonymization map:** a deterministic keyed hash from raw Twitch id to `SubjectIdHash`, applied everywhere at once; never touches FKs. It runs inside `ErasureService`; there is no separate `ISurrogateKeyAnonymizer` type in `server/src` (git ls-files, 2026-12-13).
- **`IConsentService`:** unique `(BroadcasterId, SubjectUserId, ConsentType)`, latest wins on the single active row. **Inferences never reach this ledger.** The 18+ gate may pass an adult by inferring from immutable Twitch facts (account age, or `type` in staff/admin/global_mod). That inference is recorded only in `ViewerAgeConsents` (K.8) with `ConfirmationMethod=inferred_*` and `LawfulBasis=legitimate_interest`.
- **`IErasureService`:** one `IUnitOfWork` transaction: anonymize, crypto-shred, revoke auth, scrub residual IP, withdraw consent, audit. Writes `ErasureRequest` + `ComplianceAuditLog`.
- **`IDekRotationService` (root-key rotation):** distinct from `ISubjectKeyService.RotateKeyAsync` (which mints a successor DEK). When the operator changes `Encryption:Key`, `RotateAllDeksAsync(previousRootKey, currentRootKey)` re-wraps every non-destroyed `CryptoKey`. Per DEK: current key first (counted `AlreadyCurrentCount`), then previous (re-wrapped, `RewrappedCount`); idempotent. Each re-wrap persists on its own; a DEK that unwraps under neither key is a `DekRotationFailure` and never aborts the rest. Returns `Result<DekRotationSummary>`; `VALIDATION_FAILED` when either key is blank. Both keys are base64 32-byte AES keys. Route `POST /api/v1/admin/security/rotate-encryption-key` (`AdminController`), gated `iam:manage`, security-sensitive rate limit.

### 5. Controllers
- **`GdprController`** (`api/v1/gdpr`, `[Authorize]`): the subject id always comes from the JWT `sub`, never the request body, so a subject only acts on their own data.
- **`ComplianceController`** (`api/v1/compliance`): Plane-C IAM; erasure and export are gated on `compliance:erasure`, a destructive-action key distinct from the support-visible `audit:read`. Cross-tenant and privileged actions are themselves audited.
- Gate-1 is `[Authorize]` plus tenant resolution (entry is not permission); Gate-2 is `IActionAuthorizationService.AuthorizeActionAsync` with the per-route floor (403 `FORBIDDEN` below it). Routes and DTOs: `server/openapi/v1.json`.
- No pipeline actions; consent gating is read through `IConsentService.HasActiveConsentAsync` by the actions that need it.

### 7. DI and key custody
`IKeyVault` is profile-selected: `OsSecureStoreKeyVault` (lite/self-host; the root KEK sits in the OS secure store by default: Windows DPAPI, macOS Keychain, Linux libsecret; an encrypted 0600 file or operator env KEK only on headless hosts) vs `AzureKeyVaultKeyVault` (SaaS `kms_envelope`, EU Managed HSM). Primitives are in-box .NET (`AesGcm`, `HKDF`, `HMACSHA256`, `CryptographicOperations.ZeroMemory`), never hand-rolled. Never log raw ids, usernames or tokens: `SubjectIdHash` only.

### 9. In-chat self-service erasure (no public HTTP surface)
The primary surface is the signed-in my-data page (`GdprController`; PRODUCT-ALIGNMENT D4). Chat is the no-account path beside it.

**Built-in reserved commands** resolve before any authored command (`commands-pipelines.md` §3.2 precedence). A streamer cannot shadow, override or disable them. The data-subject rights floor is always on.

| Trigger | Maps to | Notes |
|---|---|---|
| `!forgetme` (`!gdpr forget`) | `IErasureService.RequestErasureAsync` (`RequestedBy=self_service`) | two-step: the first call arms a per-subject 60 s in-memory confirm window (`ErasureConfirmationTracker`); `!forgetme confirm` files it. Irreversible. |
| `!mydata` (`!gdpr export`) | `IErasureService.RequestExportAsync` | records the request and replies with a neutral pointer to the dashboard privacy page or operator. The whisper-a-one-time-link path is NOT built (no link/token infrastructure; `DataExportDto` carries the document inline). No PII enters chat. |
| `!gdpr status` | `IErasureService.GetRequestAsync` | read-only; state words only |

**Identity and safety:**
- The subject is the platform-verified issuer. A command can only touch the issuer's own data: no `!forgetme @someone`. A mod or broadcaster erasing another viewer stays on the audited `ComplianceController` plane.
- **Moderation carve-out (MANDATORY).** Erasure MUST NOT clear an active ban or timeout. Art. 17(3) lets the controller retain data needed to enforce safety or defend claims. Erasure wipes stats, economy, logs and PII and shreds the DEK, but keeps the moderation record and its minimal justification.
- **Re-entry is the model: no standing opt-out tombstone.** After the DEK is shredded the prior PII is unreadable (events and backups included) and the bot keeps no "forgotten" flag. The viewer's next message or redeem creates a fresh profile.
- **Mandatory informed-re-entry reply.** The completion reply has two parts. (1) The friendly completion copy is customizable by the streamer or brand (override, then tone, then default copy, zero-emoji; personality slot `forgetme/done`). (2) The clause "any new message or redeem puts you back in the system" is MANDATORY and non-removable: the bot always appends it outside any template, and it makes the resumed processing informed and lawful under legitimate interest. Default copy: "Done, your data's been sanitized, you're a clean slate. Sending another message or redeeming a reward will put you back into the system. Stay quiet if you want to stay anonymous."
- `IBuiltinCommand.IsReserved` (default-interface-member, false); `SetEnabledAsync` refuses to toggle reserved commands server-side. Tone-catalog variations for `forgetme/done` are not yet authored.

### 10. Decisions (resolved) and as-built facts
- **Crypto-shred completeness.** O(1) ciphertext crypto-shred is the in-scope mechanism. Plaintext `[PII-scrub]` snapshot erasure and multi-subject `EventSubjectKey` handling are part of this subsystem.
- **`ITenantScoped` widens to `Guid`** per schema §1.1; it is the persistence/tenancy slice's one-time change.
- **KEK rotation cadence** is owned by the auth/persistence slices. `IKeyVault` exposes wrap/unwrap only.
- **Two-phase failure semantics (as built):** the `ErasureRequest` row is saved first (phase 1). The destructive pipeline runs in ONE `IUnitOfWork` transaction that includes the completed status and the `ComplianceAuditLog` row (phase 2). On failure the transaction rolls back, `ChangeTracker.Clear()` runs, and the surviving request is stamped `failed` with an `Outcome=failed` audit row in a separate save. The request row is always queryable.
- `ErasureRequest.SubjectKeyId` is nullable (not every subject holds a DEK); the row carries `ReportJson`. `DataExportDto` carries the Newtonsoft export inline in `Document` (no file store). Consent IPs are NOT sealed (`ProofOfConsentIp` is accepted but unpersisted). Opt-out withdraws marketing and leaderboard consents plus `ViewerProfile.IsAnalyticsOptedOut` cross-tenant, audited as `consent_change`. The legacy `UsersController` data-export routes and `IGdprService` are retired.
- **Key minting:** `GetOrCreateTenantKeyAsync`/`GetOrCreatePlatformKeyAsync` share one mint path, idempotent per `(KeyScope, BroadcasterId, SubjectIdHash)`; destroyed keys never resurrect. `ProtectAsync` takes `resourceTable/resourceColumn` and records a `KeyUsageBinding` on every seal.
- **Rotation is lazy, not eager:** `RotateKeyAsync` mints a fresh DEK successor (`KeyVersion+1`, `RotatedFromKeyId`, active), retires the predecessor to `rotating` with material retained, and copies usage bindings atomically. `UnprotectAsync` accepts `rotating` keys. The service cannot generically rewrite consumers' envelope formats, so it does not re-encrypt in one transaction.
- **Shred set:** `ResolveSubjectKeysAsync` = `Users.SubjectKeyId` + all non-destroyed subject-scope generations by hash + `EventSubjectKey`-mapped DEKs. Shared tenant and platform keys are deliberately excluded: shredding them for one subject would destroy other subjects' data.
- **Open:** the `EventSubjectKey` write seam is deferred. Journal payload encryption is not built (`PayloadIsEncrypted=false` everywhere), so nothing maps at write time; the read side and shred coverage are wired. The seam belongs to the future journal-encryption slice.

## 2026-06-16-gdpr-and-data

**Status (2026-09-30):** Built: the app-level tenant query filter (`ApplyTenantAndSoftDeleteFilters`), the consent ledger (`ConsentService`), the erasure pipeline (`ErasureService`), vaulted-token revocation and per-subject DEK crypto-shred. Postgres RLS is not built (see the RLS owner question).

### Multi-tenancy and data isolation
- **SaaS (Postgres):** app-level EF global query filter via `ICurrentTenantService`. RLS is the open owner question.
- **Self-host (SQLite):** no RLS available; app-level filters only, selected by deployment profile.
- Pairs with the shipped Gate 1 fix: the tenant id derives from the authenticated principal, not request input.

### Lawful basis
- **Viewers** (never signed up): **legitimate interest**, standard for chat-bot and channel operation. Honor opt-out and erasure on request.
- **Account holders** (streamers, mods): consent plus contract via ToS and privacy-policy acceptance at signup.

### What counts as personal data
Not just the email. The Twitch username and user id are personal data (online identifiers), as are chat messages and behavioral data (watch time, redemptions). Public does not mean exempt. Almost all of it is low-sensitivity (not special-category); the exception is pronouns ([PII-S9]).

### Erasure (right to be forgotten)
- **Tokens:** crypto-shred, destroy the per-tenant DEK; all token ciphertext is unrecoverable, backups included (O(1)).
- **PII:** irreversible anonymization (strip or hash identifiers so rows cannot be re-linked), NOT reversible pseudonymization. Anonymous aggregates may be kept.
- **Scope:** the whole deployment. SaaS covers every channel the subject appears in; self-host covers that instance.
- **Cascade-safe:** the Twitch user id links the FK graph, so erasure hashes the id consistently everywhere in one transaction (joins and aggregates survive) and scrubs username, display name and message content.

### Retention
- **Data is stored permanently.** No auto-purge, no retention windows, never tiered.
- The only deletion is manual GDPR erasure-on-request. Nothing is removed on a timer.

### Data-subject rights UX
Self-service, automated "my-data" page: export and delete, no human in the loop. Export is machine-readable JSON.

### Web, hosting, roles, audit
- **Cookies (SaaS):** essential-only, no tracking cookies, so no consent banner. If analytics are ever needed, use cookieless.
- **Hosting (SaaS):** EU region.
- **SaaS roles:** NoMercy Labs is **processor**; the streamer is **controller** of their channel's data. Needs a DPA and sub-processor disclosure (Twitch, hosting provider).
- **Self-host roles:** the operator is both controller and processor; NoMercy Labs is neither. The software provides the GDPR tooling; the self-hoster operates it and carries the legal responsibility.
- **Audit and breach:** privileged and cross-tenant access (Plane C IAM) is logged (who, what, when, why). Erasure and export are themselves audited. SaaS has a documented 72-hour breach-notification process; on self-host that is the operator's responsibility, with logs and tooling to support it.
