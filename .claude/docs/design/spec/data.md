# Spec: data, privacy and event store

> Merged on 2026-12-13 from 7 files. Database schema, GDPR and crypto, event store, per-viewer data and the spam seed corpus. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/2026-06-16-database-schema.md` (2026-10-05)
- `design/2026-06-16-gdpr-and-data.md` (2026-09-30)
- `design/2026-06-16-event-store.md` (2026-09-30)
- `design/spec/gdpr-crypto.md` (2026-09-30)
- `design/spec/event-store.md` (2026-09-30)
- `design/spec/per-viewer-data.md` (2026-09-30)
- `design/spec/data/spam-seed-corpus.md` (2026-10-08)

<!-- merged-from: design/2026-06-16-database-schema.md | last change 2026-10-05 -->

<!-- Source: multi-agent workflow wf812c7r8 (db-schema-full-spec), 2026-06-16. Authoritative DB schema. -->

**STATUS: LOCKED 2026-06-16**

## Changelog — audit deltas applied

Locked key decision: **all surrogate PKs are `guid` via UUIDv7 (`Guid.CreateVersion7()`), Twitch ids are first-class indexed attribute columns, tenant key `BroadcasterId` is `guid`** (§1.1).

**Scaling/QoS additions (`spec/scaling-qos.md`):**
- `CommandLogEntry` (O.11) — durable log-first intake/work queue (append→claim→process); sibling to `EventJournal` (the outcome/fact log).
- Per-tenant fair-scheduling concurrency cap + inbound rate caps (`worker_concurrency`, `rate_api_per_min`, `rate_command_per_min`, `rate_webhook_in_per_min`, `rate_song_request_per_min`) are designed in `spec/scaling-qos.md` but are **not `TierLimit` keys in the built system** — the shipped key set is `LimitedResourceRegistry` (see N.2).

**Coverage — 7 tables added:**
- `EarningRules` (K.1a) — per-source earn rate + caps (was undefined data; `CurrencyConfig` only held name/start-balance).
- `StreamPresets` (F.10) + `ScheduledStreamChanges` (F.11) — per-game title/game/tag presets + scheduled changes (`Channels` holds only current values).
- `EventSubConduits` (F.8) + `EventSubConduitShards` (F.9, GLOBAL) — app-global SaaS conduit id/shard-count/shard-assignments that survive restart.
- `UserPreferences` (R.2, per-user) — holds per-user, adjustable-anytime `GuidanceLevel` (was only on global `DeploymentProfile`).
- `ChannelBuiltinCommands` (G.2a) — enable/disable + override state for seeded/built-in commands.
- `NetworkNukeBatches` (J.2a) + `ModerationActions.NetworkNukeBatchId` link — groups one nuke's fan-out so un-nuke reverses as one unit.
- Confirmed `UsageRecord.MetricKey` meters `sandbox_exec_ms` (matches `TierLimit` quota).

**FK-in-JSON-blob → join tables:**
- `SharedBanSettings.TrustedChannelsJson` → `SharedBanTrustedChannels` (J.9a).
- `ViewerReports.EvidenceMessageIds` → `ViewerReportEvidence` (J.8a).

**Contradictions fixed:**
- `EventJournal (BroadcasterId, StreamPosition)` is now **UNIQUE** (was Index) for idempotent replay.
- `RewardRedemptions.EventId` / `CurrencyLedgerEntries.EventId` are now enforced FKs → `EventJournal.EventId` (valid; it's Unique).
- `Pronouns` kept as a **lookup table** (R.1, grammar attrs for TTS); `Users.PronounId` FKs it — not collapsed to an enum. Still Art. 9 special-category.

**Portability traps fixed (model runs on SQLite):**
- `Microsoft.EntityFrameworkCore.Sqlite` provider wired by DI adapter; native `jsonb`/`HasDefaultValueSql` banned; every `[VC:JSON]` is a real converter (§1.4). Corrected the false "`Channel.Tags` already portable" claim.
- Per-tenant monotonic sequence defined: app-assigned under a per-tenant lock via `TenantSequences` (Q.3).
- `*Normalized` lowercase column + unique index on `Users.Username`, `Channels.Name`, `Commands.Name`, `CatalogItems.Name`.
- `TtsCacheEntry.StorageRef` added for out-of-row audio.
- `ConfigSchemaVersion int` added to every app-interpreted JSON-config table (`PipelineSteps`, `Commands`, `Timers`, `EventResponses`, `AppSetting`, `EarningRules`, `ChannelBuiltinCommands`, `UserPreferences`).
- `(BroadcasterId, SubjectUserId)`-style indexes added on snapshot/append-only tables (`RewardRedemptions`, `ChatMessages`, `ModerationActions`, `GamePlays`, `CatalogPurchases`, `WatchSessions`, `CommandUsage`, `LeaderboardSnapshots`, `CurrencyLedgerEntries`).
- `EventSubjectKeys` (O.1a) link table added for multi-subject (gift-sub / raid) event shred.
- `decimal` trust/heat scores documented as SQLite REAL-affinity.

**Additional load-bearing column adds:** `Channels.Status`/`SuspendedAt`/`SuspendedReason`; `Subscriptions.TrialEndsAt`/`GracePeriodEndsAt`; `Users.IsBot`/`LastSeenAt`; `IntegrationConnections` refresh-health columns; `AppSetting.ValueType`; `FeatureFlag.MinTierId` FK; `ConsentRecords` unique `(BroadcasterId, SubjectUserId, ConsentType)`; `RefreshTokens (UserId, RevokedAt)` index.

**Cross-spec seam resolutions (interface-spec consistency pass):**
- `TtsApprovalQueueEntry` (P.1a) added — tenant-scoped, soft-delete, `pending`\|`approved`\|`rejected`\|`expired` status; backs the TTS mod-approval queue (resolves finding B4; owner `tts.md`).
- `Channels.SongRequestPageToken string(64) Null Unique` added — rotatable public song-request page token, mirrors `OverlayToken` (resolves finding B5; owner `music-sr.md`).
- `SongRequestQueues.MinTrustScore` (L.4) renamed → `MinYouTubeTrustScore decimal(8,4) Null` — broadcaster-configurable minimum trust for YouTube request auto-approval (Spotify is not trust-gated); `Vip`/`Moderator`-and-above community standing bypasses the gate via role (owner `music-sr.md`).
- `SongRequestQueues` (L.4) reworked for interleaved dual-provider playback + tiered allowances (owner `music-sr.md`): **removed** flat `MaxPerUser`; **added** `EnabledProviders text [VC:JSON] List<string>` (which of `spotify`/`youtube` accept requests; `ProviderPriority` redefined as preferred-provider-for-ambiguous-requests + cross-resolve target), `CrossResolveForeignLinks bool` (default true — resolve a foreign-provider link by metadata and re-search on the target), `PendingLimits text [VC:JSON] Dictionary<string,int?>` (per-standing concurrent-pending cap, keys `everyone`/`subscriber_t1`/`subscriber_t2`/`subscriber_t3`/`vip`/`moderator`/`broadcaster`, `null`=unlimited; defaults 2/4/4/4/10/unlimited/unlimited), `PaidPendingLimit int Null` (separate cap for channel-point requests, null=off), `PaidExtraSlotEnabled bool` (default false — `extra-slot` redeem adds a fair-position request bypassing the free cap), `QueueJumpEnabled bool` (default false — priority-placement redeem), `PerStreamLimit int Null` (lifetime-in-stream per-user cap, null=off), `MaxDurationFreeSeconds int` (default 360), `MaxDurationPaidSeconds int` (default 600), `MinStandingToRequest string(20) [VC:enum]` (community-standing floor to submit; default `everyone`), `StripYouTubeAds bool` (default true — overlay player blocks YouTube ad requests), `SpotifyLockedDeviceId string(255) Null` + `SpotifyLockedDeviceName string(255) Null` (remembered preferred Spotify device for drip-feed playback + the connection nudge). Kept `MaxQueueLength`/`SubscriberOnly`/`AllowExplicit`/`ProviderPriority`.
- `SongRequestItems.Status` (L.5) `[VC:enum]` extended with `waiting` (provider/environment unavailable — indefinite, skipped by the playable-head rule, never auto-removed) + `retrying` (per-item transient error on a healthy provider — bounded backoff); **added** `RetryCount int` (default 0), `FailureReason string(100) Null`, `NextRetryAt timestamp Null` (owner `music-sr.md`).
- `SongRequestQueues.TrustScoringConfig text Null [VC:JSON]` (L.4) **added** — advanced per-channel buff/debuff tuning for the §3.9 Bamo trust algorithm (per-modifier toggle + magnitude: reputation boost, follow penalty, YouTube channel-quality penalty group, skip/timeout/ban penalties); defaults reproduce Bamo's current constants exactly so default behavior is unchanged, the metric base (weights/decays) stays FIXED and unstored, `MinYouTubeTrustScore` kept; mirrors the `PendingLimits` JSON precedent (owner `music-sr.md`).
- Bump tier + song-bump raffle (owner `music-sr.md`): `SongRequestQueues` (L.4) **added** `AutoBumpFirstSong bool` (default false), `RaffleEnabled bool` (default false), `RaffleEntryCost int` (default 0), `RaffleTicketsPerUser int` (default 1), `RaffleWinnerCount int` (default 1), `RaffleIntervalMinutes int Null` (null = manual-only). `SongRequestItems` (L.5) **added** `PriorityBand string(20) Index [VC:enum]` (`bump`\|`auto_bump`\|`normal`, default `normal` — three-band ordering, bands stack bump→auto_bump→normal, `Position` orders within a band) + `BumpSource string(20) Null [VC:enum]` (`raffle`\|`command`\|`redeem`). **3 tables added** beside the SR siblings: `SongRequestRaffles` (L.7, soft-delete — one open raffle per channel, config snapshotted at open), `SongRequestRaffleEntries` (L.8, append-only — one entry per (raffle, user) + channel-point `CatalogPurchaseId` link mirroring L.5, winners flagged at draw), `SongRequestBumpTokens` (L.9 — per-channel per-user bump-token balance granted when a winner has no queued song, consumed on next request). Raffle entry reuses the economy `CatalogPurchases` debit pattern (no new economy primitive — none existed; see `music-sr.md` §3.11).- `SpotifyIntegrationConfig` (E.5) + `YouTubeIntegrationConfig` (E.6) collapsed into one generic `MusicProviderConfig` (E.5, soft-delete) — `Provider string(30)` registry key + shared columns (`AllowSongRequests`/`MaxQueueLength`/`BlockExplicit`) + `ProviderSettings text [VC:JSON]` for provider-specific knobs, **Unique** `(BroadcasterId, Provider)`. `IntegrationConnections.Provider` clarified as an OPEN registry key (music providers self-register capabilities + settings schema via `IMusicProviderRegistry`), not a closed `spotify|youtube` enum. New providers slot in with zero new tables/migrations (owner `music-sr.md`).
- `EventJournal.Source` (O.1) enum extended with `federation` — events ingested across federated/relayed deployments are first-class, distinct from `eventsub`\|`domain`\|`irc`\|`import`.
- `TtsConfig` (P.1) BYOK keys migrated to the `IntegrationTokens` (E.2) AEAD envelope: `AzureApiKeyCipher`/`Nonce`/`KeyVersion` and `ElevenLabsApiKeyCipher`/`Nonce`/`KeyVersion` replace the single-text key columns; AAD = `tenantId\|provider\|tokenType\|keyVersion` binds each ciphertext to its tenant/provider/version so a stale key can't be replayed.

**Commands/counters/prefix additions (owner `commands-pipelines.md`):**
- `NamedCounters` (G.4) added — tenant-scoped, soft-delete persistent cross-command counter store (`Key string(50)`, `Value bigint`, **Unique** `(BroadcasterId, Key)`); backs `{{count.<name>}}` + the `set_counter`/`adjust_counter` pipeline actions. Closes the catalog's "named counters have no data source" open question.
- `Commands` (G.2) per-command trigger model added — `PrefixMode string [VC:enum]` (`Default`\|`Custom`\|`None`), `CustomPrefix string(8) Null` (used when `Custom`), `MatchMode string [VC:enum]` (`StartsWith`\|`Exact`\|`Contains`\|`Regex`, default `StartsWith`), `MatchPattern string(200) Null` (author regex; required only when `MatchMode=Regex`). Built-ins default `PrefixMode=Default`. `Regex` is a first-class match mode made ReDoS-safe by .NET's own `RegexOptions.NonBacktracking` engine (linear-time, no Wasmtime/Jint sandbox) — validated + compiled at save via `IRegexMatcher` (`commands-pipelines.md` §6.4).
- `Channels` (A.2) `CommandPrefix string(5)` added (default `!`; one to five non-whitespace characters) — the channel-level default command prefix; effective prefix for any `Commands.PrefixMode=Default`. Home = `Channels` (read on every dispatch hot path; avoids an `AppSetting` lookup per message). Surfaced as `{{bot.prefix}}`.

**Monetization authoring-count quota additions (owner `monetization-billing.md` §8):**
- `TierLimit.LimitKey` (N.2) is a plain `string(50)`; its valid values are the `LimitedResourceRegistry` keys (`server/src/NomNomzBot.Application/Contracts/Billing/LimitedResourceRegistry.cs`) — one registry, guarded by a structural test that fails when a `[CountedResource]` entity has no registry entry. **NEAR_FREE** authoring-count keys carry a flat safety baseline for every tenant, self-host included, and are never tier-scaled: `custom_commands` (1500), `timers` (200) and `response_variations_per_trigger` (100; per-trigger cap on response-variation count — `Command.TemplateResponses` / `random_response.Messages`). `event_responses` is deliberately not a key: event-response rows are a fixed seeded catalogue, never user-created. Meters quantity only — template expressiveness is untiered. Enforcement runs through `IResourceQuotaService`; an over-limit add returns `Result.Failure` with `tier_limit_reached`.
- **COST_DRIVING** keys are tier-scaled through `TierLimit` rows (self-host resolves them to `-1`): `tts_max_characters` (TTS characters per month; read by `tts.md` via `IBillingTierService`), `sandbox_exec_ms` (script CPU time per month), `sound_clip_storage_bytes` and `channel_asset_storage_bytes` (stored-bytes live gauges). Three neighbouring built tables sit beside `TierLimit` (see N.2): `PricedUnits`, `TenantLimitOverrides` and `EntitlementGrants`.

**No-free-hosted-tier + tier-scaled limits (owner `monetization-billing.md` / `scaling-qos.md`):**
- `BillingTier` (N.1) — hosted/SaaS is **paid-only, no free hosted tier**. Public hosted plans seeded `base`/`pro`/`premium` at `PriceCents` `399`/`799`/`1499` (`IsPublic=true`). The `free` row is retained as a **non-public** (`IsPublic=false`, `PriceCents=0`) internal marker for self-host / unbilled installs only — never a cloud plan. `AllowsCustomBotName` seeded **true for `pro`+ only** (`base` shared platform bot; self-host always custom). No column change — seed-policy + Purpose note.
- `TierLimit` (N.2) — per-tier seed rows cover **`base`/`pro`/`premium` only** (no hosted `free` rows; self-host gets none and resolves all to `-1`). Only the COST_DRIVING keys are tier-scaled (`base` < `pro` < `premium`); NEAR_FREE keys use the registry's flat safety baseline instead of a tier row. No column change — seed-policy + Purpose note.

**Sandbox egress request-cap additions (owner `custom-code.md` / `code-execution-sandbox.md`):**
- `HttpEgressAllowlist` (H.7) outbound-request controls added — `MaxRequestBytes int` (default 8192, **reject** when exceeded, not truncate), `AllowRequestBody bool` (default false), `AllowedMethods string(100)` (CSV of permitted HTTP methods, default `GET`), `PathPrefix string(255) Null` (optional path-prefix restriction, null = any path). The prior schema capped only the response (`MaxResponseBytes`); these clamp outbound exfil and scope second-order/confused-deputy SSRF per-row (`code-execution-sandbox.md` §7.1 step 6b/step 9, §7.4).
- `HttpEgressAllowlist` (H.7) `AllowQuery bool` (default false) added — a guest may attach an arbitrary query string to an egress request only when opted in (second-order SSRF reduction; `custom-code.md` §1 / §7.1).

**Webhooks sub-domain added (owner `webhooks.md`):**
- `OutboundWebhookEndpoints` (H.8, soft-delete) + `OutboundWebhookDeliveries` (H.9, APPEND-ONLY delivery/retry/dead-letter log) + `InboundWebhookEndpoints` (H.10, soft-delete) added under Domain H beside `HttpEgressAllowlist` (H.7). User/third-party webhooks, distinct from Twitch EventSub. Signing/verification secrets follow the AEAD envelope pattern (`*Cipher`/`*Nonce`/`EncryptionKeyId`, AAD binds tenant+endpoint) like `IntegrationTokens` (E.2). Inbound token mirrors the `Channels.OverlayToken` opaque-token model.
- `EventJournal.Source` (O.1) enum extended with `webhook` — a verified third-party inbound webhook becomes a first-class journal event (`Source=webhook`, `EventType="webhook.<provider>.<kind>"`, deterministic `EventId` from the provider event id), distinct from `eventsub`\|`domain`\|`irc`\|`import`\|`federation`.
- **Reuse, not duplication:** outbound SSRF reuses `HttpEgressAllowlist` (H.7, extended only by the already-present request-cap columns — no webhook-specific column); inbound dedup + outbound idempotency reuse `IdempotencyKey` (O.4, `Scope="webhook:in:{endpointId}"` / `"webhook:out"`) — no new dedupe table; inbound journal ordering reuses `TenantSequences` (Q.3).

**Import/Export & Marketplace domain added (owner `marketplace.md`):**
- `InstalledBundle` (H.11, soft-delete) added under Domain H beside `InboundWebhookEndpoints` (H.10) — tracks an installed import/marketplace bundle for update/uninstall (`Name string(150)`; `Source string(20)` [VC:enum] `local`\|`marketplace`; `MarketplaceItemId string(64) Null` null for local ZIPs; `Version string(40)`; `Author string(100) Null`; `License string(40) Null`; `ManifestJson text` [VC:JSON] the `BundleManifest`; `InstalledEntityIdsJson text` [VC:JSON] `{ type → Guid[] }` for update/uninstall; `InstalledByUserId guid` FK→`Users`; **Unique** `(BroadcasterId, Source, MarketplaceItemId)`, **Index** `BroadcasterId`). The marketplace catalog itself lives in the separate NoMercy-hosted marketplace service.

**18+ gambling-gate provable-adult inference (owner `economy.md`):**
- `GameConfigs.Requires18Plus` (K.7) is **default `false`**, and the age gate is reframed as an **optional, off-by-default streamer toggle over fun-money** (non-purchasable, non-cashable currency → not regulated gambling, no mandatory 18+), **not** a compliance/KYC requirement. Age/18+ status is treated as **regular personal data, not Art. 9 special-category** (special-category remains pronoun-only); the K.8 cache and `gdpr-crypto.md` §3.6 carry no extra-care/special-category framing for the age gate. When `Requires18Plus=false` (default), plays run with no age check; the inference+self-confirm path engages only when a streamer opts in.
- `ViewerAgeConsents` (K.8) extended so adults aren't always forced through an explicit consent prompt. `ConfirmationMethod` built values: `self_confirm` (explicit consent), `inferred_account_age` (PRIMARY) and `inferred_twitch_personnel` (secondary). Built columns: `ConsentRecordId` (non-null `guid` today — an inference stores `Guid.Empty`; relaxing it to `Null` is tracked as **S-AGECONSENT-NULLABLE**), `Granted`, `ConfirmedAt`, `RevokedAt`, `ConfirmationMethod`. The planned `LawfulBasis`, `InferredAccountCreatedAt`, `InferredFromStatus` and `StatusVerifiedAt` columns are **not built**: the gate reads `Users.AccountCreatedAt` (Twitch `created_at`, set once from Helix Get Users) and `Users.Type` live instead of snapshotting them. Account-age threshold = **7 years**, a code constant (`AgeConsentService.Age18AccountYears`; ≥5y is the proven floor since Twitch min signup age is 13) — not overridable through `AppSetting`. An inference is **never** written to `ConsentRecords` (O.5) — the consent ledger keeps meaning "the human affirmatively consented"; the inference lives in the K.8 cache only. Affiliate/Partner/broadcaster are excluded as adulthood signals (Twitch permits 13–17 minors to hold them). The gate fails closed on an unknown `AccountCreatedAt`/`type`.

**Permanent storage — auto-purge/retention layer removed (owner `gdpr-crypto.md`):**
- Data is stored **permanently for everyone**; PII is removed **only** by manual crypto-shred erasure-on-request — retention is never tiered, never auto-purged.
- Removed `Channels.RetentionDays` (A.2) — no per-channel auto-purge override.
- Removed `event_retention_days` from the `TierLimit.LimitKey` (N.2) enum — retention is not a usage limit; all other usage keys unchanged.
- Removed the `RetentionPolicy` table (was O.7) entirely, and its `RetentionPolicy(when non-null)` entry from the §4 tenant-scoped list.
- Removed `retention_purge` from the `ComplianceAuditLog.RequestType` (O.10) enum and "retention" from its Purpose (no purge events to audit).
- `ChatMessages` (G.1) `CreatedAt` note + Purpose retag from retention-purge to erasure-scrub; §5 D2 index note + §"Retention/minimization" paragraph rewritten to permanent-storage + crypto-shred-only.

**CryptoKey versioning (owner `gdpr-crypto.md`):**
- `CryptoKey` (Q.1) `KeyVersion int` added (default `1`, incremented on rotation) — the version field `CipherAad.KeyVersion` (`gdpr-crypto.md` §4.1) is sourced from; previously `CipherAad` referenced a non-existent column. Bound into the AEAD AAD so ciphertext can't be replayed under a rotated key.

**First-party widget catalogue provenance (owner `widgets-overlays.md` §1.1):**
- `WidgetGalleryItem` (P.8) `SourceKind string(20) [VC:enum]` (`in_repo`\|`github`) added — discriminates the seeded first-party catalogue (source shipped in-repo under `web/widgets/{key}/`) from GitHub-pinned community submissions. `GitHubRepoUrl`/`PinnedCommitSha` relaxed to `Null` (NULL for `in_repo` rows); the `(GitHubRepoUrl, PinnedCommitSha)` Unique now applies to `github` rows only (partial/filtered). `SubmitterUserId`/`SubmitterTwitchUserId` relaxed to `Null` — the twelve first-party rows are platform-owned (`SubmitterUserId=null`). Seeded idempotently by `FirstPartyWidgetCatalogueSeeder` (`TrustTier=first_party`, `ReviewStatus=verified`, `AvailableInSaaS=true`).

**Live-games session domain added (owner `live-games.md`):**
- `GameSessions` (K.9a, soft-delete) added beside `GamePlays` (K.9) — a stateful interactive overlay-game round (`Status` `lobby`\|`running`\|`resolving`\|`settled`\|`cancelled` [VC:enum]; `StateJson`/`OutcomeJson` [VC:JSON] for the overlay frame + crash recovery; **Index** `(BroadcasterId, Status, CreatedAt)`). At most one non-terminal row per `BroadcasterId` is **service-enforced, NOT a DB unique constraint** (terminal rows accumulate). Instant economy games (`GamePlay` via `IGameService.PlayAsync`) create no session.
- `GamePlays` (K.9) `GameSessionId guid FK→GameSessions Null Index` added — null for instant `PlayAsync` games, set for every live-game award row; `(GameSessionId)` Index added for session-history reads.

**Quotes + OBS control domains added:**
- `Quotes` (G.5, soft-delete) added beside `NamedCounters` (G.4) — numbered, searchable channel quotes (`Number int` allocated via `TenantSequences` Q.3, never reused; **Unique** + **Index** `(BroadcasterId, Number)`); backs the `!quote` built-in and the `post_quote` pipeline action (owner `quotes.md`).
- `ObsConnections` (P.14, soft-delete) added beside `FeatureFlag` (P.13) — per-channel OBS WebSocket v5 connection config (**Unique** `BroadcasterId`, one per channel; `Mode` `direct`\|`bridge`; `PasswordCipher` AEAD via `IFieldCipher`; `BridgeToken` for the browser-source control bridge; `EventSubscriptionsMask` for OBS-event triggers). Direct on self-host; browser-source bridge with single-executor election on SaaS (owner `obs-control.md`).
- `VtsConnection` (P.19, soft-delete) added beside `SoundClip` (P.18) — per-channel VTube Studio connection config (**Unique** `BroadcasterId`, one per channel; `Mode` `direct`\|`bridge`; `Endpoint` default `ws://localhost:8001`; `PluginTokenCipher` AEAD via `IFieldCipher`; `BridgeToken` for the SaaS relay; `EventSubscriptionsMask` for `vts_event` triggers). Direct on self-host; OBS-relay browser-source bridge on SaaS (owner `vtube-studio.md`).

**Giveaways domain added (owner `giveaways.md`):**
- `Giveaways` (G.6, soft-delete) added beside `Quotes` (G.5) — a giveaway campaign (`EntryMode` `keyword`\|`active_viewers`, `PrizeMode` `announce`\|`currency`\|`pipeline`\|`code_pool`, `Status` `draft`\|`open`\|`closed`\|`drawn`\|`archived` [VC:enum]; `EligibilityJson`/`WeightingJson` [VC:JSON]; FKs `PrizePipelineId`→`Pipelines`, `PrizeCodePoolId`→`GiveawayCodePools`; **Index** `(BroadcasterId, Status)`).
- `GiveawayEntries` (G.7, soft-delete) added — one entry per viewer per giveaway (`ViewerUserId` FK→`Users`, `ViewerTwitchUserId` [PII-hash], weighted `TicketCount`; **Unique** `(GiveawayId, ViewerUserId)`).
- `GiveawayWinners` (G.8, APPEND-ONLY) added — winner history per draw (`Status` `drawn`\|`claimed`\|`forfeited`\|`redrawn` [VC:enum], `IsRedraw`, `AssignedCodeId` FK→`GiveawayCodes`; **Index** `(GiveawayId)`, `(BroadcasterId, DrawnAt)`).
- `GiveawayCodePools` (G.9, soft-delete) added — a named pool of single-use prize codes.
- `GiveawayCodes` (G.10, soft-delete) added — a single-use secret prize code, `CodeCipher` AEAD-encrypted via `IFieldCipher` ([PII-shred], never plaintext at rest or in reads); `Status` `available`\|`assigned`\|`delivered`\|`revoked` [VC:enum]; **Index** `(CodePoolId, Status)`. Economy delta: `CurrencyLedgerEntry.EntryType` gains `spend_giveaway`/`earn_giveaway` (owner `economy.md`).

**Engagement-triggers domain added (owner `engagement.md`):**
- `EngagementConfigs` (G.11, soft-delete) added beside `GiveawayCodes` (G.10) — per-channel engagement-trigger config (`FirstTimeChatterEnabled`/`ReturningChatterEnabled`/`WatchStreakEnabled` all default false, opt-in; `StreakMilestonesJson` [VC:JSON] `int[]`; `GreetCooldownSeconds` default 5; **Unique** `BroadcasterId`, one per channel).
- `ViewerEngagementStates` (G.12, soft-delete) added — per-viewer engagement detection state for first-chat/streak (`ViewerUserId` FK→`Users`, `ViewerTwitchUserId` [PII-hash]; `FirstChatAt`/`LastChatAt`; `LastSeenStreamSessionId`/`LastGreetedStreamSessionId` greet-dedup; self-owned `ConsecutiveStreams` streak counter; **Unique** `(BroadcasterId, ViewerUserId)`).

**Custom-events domain added (owner `custom-events.md`):**
- `CustomDataSources` (G.13, soft-delete) added beside the engagement siblings (G.11/G.12) — per-channel custom data source producing normalized `custom.<name>` events (`Name string(50)` slug; `SourceKind` `push`\|`poll`\|`socket` [VC:enum]; `PresetKey` null = hand-rolled; `EndpointUrl` poll/socket URL; `AuthSecretCipher` [PII] AEAD via `IFieldCipher`; `FieldMapJson` [VC:JSON] `{ "<field>": "<jsonpath>" }`; `PollIntervalSeconds` poll-only tier-floor; `InboundWebhookEndpointId` FK→`InboundWebhookEndpoint` push-only; `IsEnabled` default false opt-in; `LastReceivedAt`; **Unique** `(BroadcasterId, Name)`, **Index** `BroadcasterId`). Latest value cached (not stored), history in the event journal. Webhook delta: `InboundWebhookEndpoint.AdapterKind` (H.10) gains `customdata`.

**Per-viewer data store added (owner `per-viewer-data.md`):**
- `ViewerData` (G.14, soft-delete) added beside `CustomDataSources` (G.13) — writable per-viewer key/value store, the per-viewer analog of `NamedCounter` (G.4) (`ViewerUserId` FK→`Users`; `Key string(50)` slug; `Value text` string, numeric ops parse/format as `long`; **Unique** `(BroadcasterId, ViewerUserId, Key)`, **Index** `BroadcasterId`, `ViewerUserId`). Backs the `set_viewer_data`/`adjust_viewer_data` pipeline actions + `{{viewer.data.<key>}}`/`{{target.data.<key>}}` helpers; erasure deletes a subject's rows by `ViewerUserId`.

**Media-share domain added (owner `media-share.md`):**
- `MediaShareConfigs` (L.10, soft-delete) added beside the song-request siblings (L.4–L.9) — per-channel viewer clip/video queue config (`RequireApproval` default true, `AllowTwitchClips`/`AllowYouTube` default true, `MaxDurationSeconds` default 180 hard cap, `EntryCost bigint Null` + `EligibilityJson` [VC:JSON] optional cost/eligibility, `MaxQueueLength` default 20, `PerUserCooldownSeconds` default 60, `ConfigSchemaVersion`; **Unique** `BroadcasterId`, one per channel). Distinct from music song-requests (audio) — this queues short embeddable **video** clips played on an overlay.
- `MediaShareRequests` (L.11, soft-delete) added — one submitted clip/video (`RequesterUserId` FK→`Users`, `RequesterTwitchUserId` [PII-hash]; `SourceType` `twitch_clip`\|`youtube` [VC:enum]; `SourceUrl`/`MediaRef`/`Title`/`DurationSeconds`/`ThumbnailUrl` server-fetched metadata; `Status` `pending`\|`approved`\|`rejected`\|`playing`\|`played`\|`skipped` [VC:enum]; `QueuePosition int Null`; `EntryCostLedgerEntryId bigint Null`; `RequestedAt`/`DecidedAt`/`DecidedByUserId`; **Index** `(BroadcasterId, Status, QueuePosition)`).
- Economy delta: `CurrencyLedgerEntry.EntryType` (K.3) gains `spend_media` (entry cost) and `refund_media` (rejected/skipped refund) — owner `economy.md`.

**Auto-mod escalation ladder added (owner `moderation.md`):**
- `ModerationEscalationPolicies` (J.10, soft-delete) added beside the moderation siblings — per-channel escalation-ladder config (`IsEnabled` opt-in; `LadderJson` [VC:JSON] `List<EscalationLadderStep>` offense-count→action, empty seeds the safety-baseline default 1→warn/2→60s/3→600s/4→3600s/5→86400s/6+→ban; `OffenseWindowHours` default 168; `CountAutoModViolations` default false; `ConfigSchemaVersion`; **Unique** `BroadcasterId`, one per channel). The **explicit discrete** escalation path, complementary to the **continuous** heat path (J.5 `HeatScore` + J.7 `AutoTimeoutOnHeat`/`HeatTimeoutThreshold`).
- `ModerationEscalationStates` (J.11, mutable — not append-only) added — per-subject offense tally (`SubjectUserId` FK→`Users`, `SubjectTwitchUserId` [PII-hash]; `OffenseCount`; `WindowStartedAt`/`LastOffenseAt`; **Unique** `(BroadcasterId, SubjectUserId)`); cleared by the forgiveness reset.
- `ChatFilters.Action` enum (J.6) extended with `escalate` — a filter with `Action=escalate` defers the action to the J.10 ladder (`ChatFilterAction { Delete, Timeout, Hold, Flag, Escalate }`).

**Supporter Events domain — generalizes & supersedes the old Donations domain (owner `supporter-events.md`, supersedes `donations.md`):**
- **P.15 `DonationConnections` → `SupporterConnections`** (soft-delete, beside `ObsConnections` P.14) — renamed and broadened from per-channel tip-ingest to generic per-channel+source monetization-ingest config. `SourceKey string(30)` [VC:enum] now spans `streamelements`\|`streamlabs`\|`kofi`\|`patreon`\|`fourthwall`\|`tipeee`\|`treatstream`\|`donordrive`\|`pally`\|`shopify`; `ConnectionMode string(20)` [VC:enum] `webhook`\|`socket`\|`ws`\|`poll`; `AuthSecretCipher` AEAD secret [PII-shred] via `IFieldCipher` (null when OAuth-vaulted); **added** `IntegrationConnectionId` FK→`IntegrationConnections` Null (OAuth providers — Patreon/Shopify/TreatStream); `InboundWebhookEndpointId` FK→`InboundWebhookEndpoints` (H.10) for webhook providers; `IsEnabled`/`Status`/`LastEventAt`/`ConfigSchemaVersion`; **Unique** `(BroadcasterId, SourceKey)`. Dropped the SE-only `SeTransport`/`Mode` columns into the generalized `ConnectionMode`.
- **P.16 `DonationRecords` → `SupporterEvents`** (APPEND-ONLY) — renamed and broadened. **Added** `Kind string(20)` [VC:enum] `tip`\|`membership`\|`merch`\|`charity`, `Tier string(50) Null` (membership tier), `Quantity int Null` (months / item count), `ItemsJson text Null` [VC:JSON] (merch line-items), `IsRecurring bool`, `PayloadJson text` [VC:JSON] (normalized raw). Renamed `DonorName`→`SupporterDisplayName` [PII-scrub], `DonorUserId`→`SupporterUserId` FK→`Users` Null, `Amount decimal(12,2)`→`AmountMinor long Null` (minor units), `Message`→`MessageText` [PII-scrub]; dropped `IsPublic`. `ProviderTransactionId string(120)` (provider id or composite hash where none exists). **Unique** `(BroadcasterId, SourceKey, ProviderTransactionId)`; **Index** `(BroadcasterId, ReceivedAt)`, `(BroadcasterId, Kind)`. Backs the `supporter.tip`/`supporter.membership`/`supporter.merch`/`supporter.charity`/`supporter.any` pipeline triggers (the old `donation` trigger becomes `supporter.tip`) + Alerts widget (branches on `Kind`).
- H.10 `InboundWebhookEndpoint.AdapterKind` value `kofi` → `supporter` — the generic supporter webhook adapter dispatches by `SourceKey` (Ko-fi/Patreon/Fourthwall/Shopify); Ko-fi is now `SourceKey=kofi` under it.

**External Automation API added (owner `automation-api.md`):**
- `AutomationApiToken` (P.17, soft-delete) added beside `SupporterEvents` (P.16) — per-channel scoped credential for the plain-WebSocket/REST automation surface (`TokenHash string(64)` **Unique** SHA-256 of the secret, never stored plaintext, the `RefreshToken` pattern; `TokenPrefix string(16)` non-secret display id; `ScopesJson` [VC:JSON] `string[]` ⊆ `invoke`\|`read`\|`events`\|`chat`, default-deny; `AllowedPipelineIdsJson text Null` [VC:JSON] `Guid[]` invoke-allowlist; `LastUsedAt`/`ExpiresAt`/`RevokedAt`; `CreatedByUserId` FK→`Users`; **Unique** `(BroadcasterId, Name)`; **Index** `TokenPrefix`). Secret shown once on creation; lifecycle journaled (Critical-tier credential).

**Sound System domain added (owner `sound-system.md`):**
- `SoundClip` (P.18, soft-delete) added beside `AutomationApiToken` (P.17) — per-channel curated sound-clip library (`Name string(50)` slug used by `play_sound`; `DisplayName string(100)`; `StorageKey string(200)` key in `ISoundClipStore`; `MimeType string(40)` `audio/mpeg`\|`audio/ogg`\|`audio/wav`; `DurationMs int`; `SizeBytes long`; `DefaultVolume int` 0–100 default 80; `IsEnabled bool` default true; `CreatedByUserId` FK→`Users`; **Unique** `(BroadcasterId, Name)`; **Index** `BroadcasterId`). Audio blob in the durable deployment-profile `ISoundClipStore`, played on the overlay audio bus via the new `IOverlayClient.PlaySound`; no play-log table (a play is a transient overlay push, already journaled by the pipeline run). Pipeline delta: `commands-pipelines.md` gains `play_sound`/`stop_sound` actions.

**Pronoun provider integration added (owner `pronouns.md`):**
- `Users.AltPronounId` (A.1) `guid FK→Pronouns Null Index` **[PII-S9]** added beside `PronounId`/`PronounManualOverride` — secondary pronoun (alejo `alt_pronoun_id`) driving the `{{user.pronouns}}` display badge's second half; FK + Index added to the A.1 footer; nulled on erasure with `PronounId` (§5 [PII-S9] scrub list + erasure step 1). No new table — the per-viewer value lives on `Users`, lookups cache in `ICacheService` (`commands-pipelines.md` gains the `{{user.pronouns}}`/`{{target.pronouns}}` helper).

**Bot-side moderation standing added (owner `moderation.md`, 2026-07-17):**
- `ChannelModerationStanding` (J.12) added beside the escalation siblings (J.10/J.11) — the negative bot-side moderation axis (graduated ignore tiers `muted`\|`shadowbanned`\|`blacklisted`; absent row = normal); raw platform `UserId` (deliberately **not** [PII-hash] — hot-path equality match on live inbound chat ids + operator panel); **Unique** `(BroadcasterId, Provider, UserId)`, **Index** `(BroadcasterId, Standing)` (`moderation.md` §1 J.12 + §9 decision 3).

**Pipeline control-flow tree added (owner `pipeline-control-flow.md`):**
- `PipelineSteps` (H.2) extended with two columns (no new table) — `BlockKind string(20) Null` [VC:enum] (`if`\|`switch`\|`switch_case`\|`loop`\|`random_branch`\|`random_case`; null = leaf action step) + `BlockConfigJson text Null` [VC:JSON] (block params: switch value/case-match + comparison; loop mode/list-var/count/while-condition; case weight). The existing `ParentStepId` self-FK→`PipelineSteps.Id` + its Index now also carry block nesting; `Order` is reframed as **order-within-parent** and the step set forms a **tree** (block steps own ordered children, walked depth-first under iteration/recursion/total-action/runtime caps). New pipeline actions `run_pipeline`/`break`/`continue` + the block-kinds are config-only (no new role keys; `PipelineStep` stays tenant-scoped via `Pipeline`).

**Discord personal live-notification DMs added (owner `2026-06-16-discord-notifications.md`, 2026-07-17):**
- `DiscordNotificationRole.DmEnabled bool` (P.10, default false — this role also DMs its opted-in members on dispatch) + `DiscordMemberOptIn.DmChannelId string(32) Null` (P.10 — cached Discord DM channel snowflake, set on first DM) added; per-member DMs reuse `DiscordNotificationDispatch` with `DedupeKey = "{baseDedupeKey}:dm:{discordMemberId}"` (no new table).

## Implementation status

Verified 2026-09-30 against the `server/src/NomNomzBot.Domain` entities and the `AppDbContext` DbSets. One row per table below. **BUILT** = an entity with the spec's name exists; **BUILT-AS `<CodeName>`** = built under a different name or shape; **NOT BUILT** = no entity. The last column names the owning plan slice (`SHORTCOMINGS-EXECUTION-PLAN.md`) where one exists, otherwise the owning spec. Regenerate this table when an entity is added or removed.

| Spec | Table | Status | Code entity | Owning plan slice / spec / note |
|---|---|---|---|---|
| A.1 | Users | BUILT | `User` | — |
| A.2 | Channels | BUILT | `Channel` | column deltas noted in A.2 |
| A.3 | AuthSessions | BUILT | `AuthSession` | — |
| A.4 | RefreshTokens | BUILT | `RefreshToken` | — |
| A.5 | IpcDevModeKeys | BUILT | `IpcDevModeKey` | — |
| B.1 | ChannelMemberships | BUILT | `ChannelMembership` | — |
| B.2 | ChannelCommunityStandings | BUILT | `ChannelCommunityStanding` | — |
| B.3 | ActionDefinitions | BUILT | `ActionDefinition` | — |
| B.4 | ChannelActionOverrides | BUILT | `ChannelActionOverride` | — |
| B.5 | PermitGrants | BUILT | `PermitGrant` | — |
| C.1 | IamPermissions | BUILT | `IamPermission` | — |
| C.2 | IamRoles | BUILT | `IamRole` | — |
| C.3 | IamRolePermissions | BUILT | `IamRolePermission` | — |
| C.4 | IamPrincipals | BUILT | `IamPrincipal` | — |
| C.5 | IamRoleAssignments | BUILT | `IamRoleAssignment` | — |
| D.1 | FederationPeers | BUILT | `FederationPeer` | — |
| D.2 | FederationPeerKeys | BUILT | `FederationPeerKey` | — |
| D.3 | ChannelFederationOptIns | BUILT | `ChannelFederationOptIn` | — |
| E.1 | IntegrationConnections | BUILT | `IntegrationConnection` | — |
| E.2 | IntegrationTokens | BUILT | `IntegrationToken` | — |
| E.3 | BotAccounts | BUILT | `BotAccount` | — |
| E.4 | ChannelBotAuthorizations | BUILT | `ChannelBotAuthorization` | — |
| E.5 | MusicProviderConfig | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| F.1 | Streams | BUILT-AS `Stream` | `Stream` | `Stream` (DbSet `Streams`): `Id` is a string (the platform stream id), tenant key is `ChannelId`, `BaseEntity` (no soft-delete) |
| F.2 | TwitchSubscribers | NOT BUILT | — | no slice queued; owner spec `twitch-eventsub.md` |
| F.3 | TwitchFollowers | NOT BUILT | — | no slice queued; owner spec `twitch-eventsub.md` |
| F.4 | TwitchChannelEventLog | BUILT-AS `ChannelEvent` | `ChannelEvent` | `ChannelEvent` (DbSet `ChannelEvents`): string `Id`, `ChannelId`, `UserId`, `Type`, `Data` |
| F.5 | Rewards | BUILT | `Reward` | column deltas noted in F.5 |
| F.6 | RewardRedemptions | BUILT-AS `Redemption` | `Redemption` | `Redemption` (DbSet `Redemptions`): Twitch ids are strings (`RedemptionId`, `RewardId`, `UserId`), no FKs to Rewards/Users/EventJournal |
| F.7 | EventSubSubscriptions | BUILT | `EventSubSubscription` | — |
| F.8 | EventSubConduits | BUILT | `EventSubConduit` | populated only when `EventSub:Conduits:Enabled=true` |
| F.9 | EventSubConduitShards | BUILT | `EventSubConduitShard` | — |
| F.10 | StreamPresets | NOT BUILT | — | S106 (Stream / live-ops page); owner spec `stream-admin.md` |
| F.11 | ScheduledStreamChanges | NOT BUILT | — | S106 (Stream / live-ops page); owner specs `stream-admin.md`, `broadcaster-liveops.md` |
| F.12 | ActivePolls | NOT BUILT | — | S106 (polls with live results); owner spec `broadcaster-liveops.md` |
| F.13 | ActivePredictions | NOT BUILT | — | S106 (predictions with live results); owner spec `broadcaster-liveops.md` |
| G.1 | ChatMessages | BUILT | `ChatMessage` | — |
| G.2 | Commands | BUILT | `Command` | — |
| G.2a | ChannelBuiltinCommands | BUILT | `ChannelBuiltinCommand` | — |
| G.3 | CommandCooldownStates | BUILT | `CommandCooldownState` | — |
| G.4 | NamedCounters | BUILT | `NamedCounter` | — |
| G.5 | Quotes | BUILT | `Quote` | — |
| G.6 | Giveaways | BUILT | `Giveaway` | — |
| G.7 | GiveawayEntries | BUILT | `GiveawayEntry` | — |
| G.8 | GiveawayWinners | BUILT | `GiveawayWinner` | — |
| G.9 | GiveawayCodePools | BUILT | `GiveawayCodePool` | — |
| G.10 | GiveawayCodes | BUILT | `GiveawayCode` | — |
| G.11 | EngagementConfigs | BUILT | `EngagementConfig` | — |
| G.12 | ViewerEngagementStates | BUILT | `ViewerEngagementState` | — |
| G.13 | CustomDataSources | BUILT | `CustomDataSource` | — |
| G.14 | ViewerData | BUILT-AS `ViewerDatum` | `ViewerDatum` | `ViewerDatum` (DbSet `ViewerData`) |
| H.1 | Pipelines | BUILT | `Pipeline` | — |
| H.2 | PipelineSteps | BUILT | `PipelineStep` | — |
| H.3 | PipelineStepConditions | BUILT | `PipelineStepCondition` | — |
| H.4 | PipelineExecutions | BUILT | `PipelineExecution` | — |
| H.5 | CodeScripts | BUILT | `CodeScript` | — |
| H.6 | CodeScriptVersions | BUILT | `CodeScriptVersion` | — |
| H.7 | HttpEgressAllowlist | BUILT | `HttpEgressAllowlist` | — |
| H.8 | OutboundWebhookEndpoints | BUILT | `OutboundWebhookEndpoint` | — |
| H.9 | OutboundWebhookDeliveries | BUILT | `OutboundWebhookDelivery` | — |
| H.10 | InboundWebhookEndpoints | BUILT | `InboundWebhookEndpoint` | — |
| H.11 | InstalledBundle | BUILT | `InstalledBundle` | — |
| I.1 | Timers | BUILT | `Timer` | — |
| I.2 | EventResponses | BUILT | `EventResponse` | — |
| J.1 | ModerationQueueItems | BUILT | `ModerationQueueItem` | — |
| J.2 | ModerationActions | BUILT-AS `ModerationHistoryEntry` | `ModerationHistoryEntry` | append-only per-action log (DbSet `ModerationHistoryEntries`); no `Origin`, `NetworkNukeBatchId`, `IsReverted` or `QueueItemId` columns |
| J.2a | NetworkNukeBatches | BUILT | `NetworkNukeBatch` | not `ITenantScoped` (`OriginBroadcasterId`) |
| J.3 | UserNotes | NOT BUILT | — | notes are `ModerationHistoryEntry` rows with `ActionType=note`; no separate table |
| J.4 | UserModerationHistory | BUILT | `UserModerationHistory` | — |
| J.5 | UserTrustScores | BUILT | `UserTrustScore` | — |
| J.6 | ChatFilters | BUILT | `ChatFilter` | — |
| J.7 | AutoModConfigs | NOT BUILT | — | no slice queued; owner spec `moderation.md` |
| J.8 | ViewerReports | BUILT | `ViewerReport` | column deltas: `ResolvedByUserId`/`ResolvedAt`, no `QueueItemId` |
| J.8a | ViewerReportEvidence | NOT BUILT | — | no slice queued; owner spec `moderation.md` |
| J.9 | SharedBanSettings | BUILT | `SharedBanSettings` | — |
| J.9a | SharedBanTrustedChannels | BUILT | `SharedBanTrustedChannel` | — |
| J.10 | ModerationEscalationPolicies | BUILT | `ModerationEscalationPolicy` | — |
| J.11 | ModerationEscalationStates | BUILT | `ModerationEscalationState` | — |
| J.12 | ChannelModerationStanding | BUILT | `ChannelModerationStanding` | — |
| K.1 | CurrencyConfig | BUILT | `CurrencyConfig` | — |
| K.1a | EarningRules | BUILT | `EarningRule` | — |
| K.2 | CurrencyAccounts | BUILT | `CurrencyAccount` | — |
| K.3 | CurrencyLedgerEntries | BUILT | `CurrencyLedgerEntry` | — |
| K.4 | SavingsJars | BUILT | `SavingsJar` | cross-tenant; not `ITenantScoped` |
| K.5 | SavingsJarMemberships | BUILT | `SavingsJarMembership` | cross-tenant; not `ITenantScoped` |
| K.6 | JarContributions | BUILT | `JarContribution` | cross-tenant; not `ITenantScoped` |
| K.7 | GameConfigs | BUILT | `GameConfig` | — |
| K.8 | ViewerAgeConsents | BUILT | `ViewerAgeConsent` | built shape recorded in K.8; nullable `ConsentRecordId` is S-AGECONSENT-NULLABLE |
| K.9 | GamePlays | BUILT | `GamePlay` | — |
| K.9a | GameSessions | BUILT | `GameSession` | — |
| K.10 | CatalogItems | BUILT | `CatalogItem` | — |
| K.11 | CatalogPurchases | BUILT | `CatalogPurchase` | — |
| L.1 | LeaderboardConfigs | BUILT | `LeaderboardConfig` | nullable `BroadcasterId`; not `ITenantScoped` |
| L.2 | LeaderboardOptOuts | BUILT | `LeaderboardOptOut` | — |
| L.3 | LeaderboardSnapshots | BUILT | `LeaderboardSnapshot` | nullable `BroadcasterId`; not `ITenantScoped` |
| L.4 | SongRequestQueues | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| L.5 | SongRequestItems | NOT BUILT | — | no slice queued; owner spec `music-sr.md` (`SongRequestQueueItem` is only the durable mirror of the in-memory fair queue, not L.5) |
| L.6 | SongRequestTrustScores | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| L.7 | SongRequestRaffles | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| L.8 | SongRequestRaffleEntries | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| L.9 | SongRequestBumpTokens | NOT BUILT | — | no slice queued; owner spec `music-sr.md` |
| L.10 | MediaShareConfigs | BUILT | `MediaShareConfig` | — |
| L.11 | MediaShareRequests | BUILT | `MediaShareRequest` | — |
| M.1 | ViewerProfiles | BUILT | `ViewerProfile` | — |
| M.2 | WatchSessions | BUILT | `WatchSession` | — |
| M.3 | WatchStreaks | BUILT | `WatchStreak` | — |
| M.4 | MessageActivityDaily | BUILT | `MessageActivityDaily` | — |
| M.5 | CommandUsage | BUILT | `CommandUsage` | — |
| M.7 | ViewerEngagementDaily | BUILT | `ViewerEngagementDaily` | — |
| M.8 | ChannelAnalyticsDaily | BUILT | `ChannelAnalyticsDaily` | — |
| N.1 | BillingTier | BUILT | `BillingTier` | — |
| N.2 | TierLimit | BUILT | `TierLimit` | keys = `LimitedResourceRegistry`; companions `PricedUnit`, `TenantLimitOverride`, `EntitlementGrant` |
| N.3 | Subscriptions | BUILT | `Subscription` | — |
| N.4 | Invoice | BUILT | `Invoice` | — |
| N.5 | UsageRecord | BUILT | `UsageRecord` | — |
| N.6 | FoundersBadge | BUILT | `FoundersBadge` | — |
| N.7 | InviteCode | BUILT | `InviteCode` | — |
| O.1 | EventJournal | BUILT | `EventJournal` | not `ITenantScoped` (nullable `BroadcasterId`); column deltas noted in O.1 |
| O.1a | EventSubjectKeys | BUILT | `EventSubjectKey` | — |
| O.2 | EventSnapshot | NOT BUILT | — | no slice queued; owner specs `event-store.md`, `gdpr-crypto.md` |
| O.3 | ProjectionCheckpoint | BUILT | `ProjectionCheckpoint` | — |
| O.4 | IdempotencyKey | BUILT | `IdempotencyKey` | — |
| O.5 | ConsentRecords | BUILT | `ConsentRecord` | nullable `BroadcasterId`; not `ITenantScoped` |
| O.6 | ErasureRequest | BUILT | `ErasureRequest` | — |
| O.8 | ModerationAuditLog | NOT BUILT | — | no slice queued; owner specs `moderation.md`, `roles-permissions.md` |
| O.9 | IamAuditLog | BUILT | `IamAuditLog` | — |
| O.10 | ComplianceAuditLog | BUILT | `ComplianceAuditLog` | — |
| O.11 | CommandLogEntry | NOT BUILT | — | no slice queued; owner spec `scaling-qos.md` |
| P.1 | TtsConfig | BUILT | `TtsConfig` | — |
| P.1a | TtsApprovalQueueEntry | BUILT | `TtsApprovalQueueEntry` | — |
| P.2 | TtsVoice | BUILT | `TtsVoice` | — |
| P.3 | UserTtsVoice | BUILT | `UserTtsVoice` | — |
| P.4 | TtsUsageRecord | BUILT | `TtsUsageRecord` | int `Id` (legacy key type) |
| P.5 | TtsCacheEntry | BUILT | `TtsCacheEntry` | int `Id` (legacy key type) |
| P.6 | Widget | BUILT | `Widget` | — |
| P.7 | WidgetVersion | BUILT | `WidgetVersion` | — |
| P.8 | WidgetGalleryItem | BUILT | `WidgetGalleryItem` | — |
| P.9 | WidgetGallerySubmissionEvent | BUILT | `WidgetGallerySubmissionEvent` | — |
| P.10 | Discord tables | BUILT | `DiscordGuildConnection`, `DiscordNotificationConfig`, `DiscordNotificationRole`, `DiscordMemberOptIn`, `DiscordLiveRoleConfig`, `DiscordNotificationDispatch` | — |
| P.11 | AppSetting | BUILT-AS `Configuration` | `Configuration` | legacy shape: int `Id`, `BroadcasterId`, `Key`, `Value`, `SecureValue`; no `ValueType` or `ConfigSchemaVersion` |
| P.12 | DeploymentProfile | BUILT | `DeploymentProfile` | — |
| P.13 | FeatureFlag / FeatureFlagOverride | BUILT | `FeatureFlag`, `FeatureFlagOverride` | — |
| P.14 | ObsConnections | BUILT | `ObsConnection` | — |
| P.15 | SupporterConnections | BUILT | `SupporterConnection` | — |
| P.16 | SupporterEvents | BUILT | `SupporterEvent` | — |
| P.17 | AutomationApiToken | BUILT | `AutomationApiToken` | — |
| P.18 | SoundClip | BUILT | `SoundClip` | — |
| P.19 | VtsConnection | BUILT | `VtsConnection` | — |
| Q.1 | CryptoKey | BUILT | `CryptoKey` | — |
| Q.2 | KeyUsageBinding | BUILT | `KeyUsageBinding` | — |
| Q.3 | TenantSequences | BUILT | `TenantSequence` | non-null `BroadcasterId`; not `ITenantScoped` |
| R.1 | Pronouns | BUILT-AS `Pronoun` | `Pronoun` | `Pronoun` (DbSet `Pronouns`): int `Id`; built column shape recorded in R.1 |
| R.2 | UserPreferences | NOT BUILT | — | no slice queued; owner specs `identity-auth.md`, `onboarding-setup.md` |
| S.1-S.5 | Platform content and reset-to-default | BUILT | `PlatformContentDefinition`, `PlatformContentVersion`, `PlatformContentPublishJob`, `PlatformEventResponseDefault`, `PlatformBuiltinReplyDefault` | new Domain S section |

**Built tables with no section in this spec** (each has a `DbSet` in `AppDbContext`):

| Code entity | Area | Spec home |
|---|---|---|
| `UserIdentity` | identity (D1/D2) | no section yet |
| `PlatformConnection` | identity (D1) | no section yet |
| `ChannelMissingScope` | identity | no section yet |
| `SecurityNotice` | identity | no section yet |
| `ActionRequiredDismissal` | notifications | no section yet |
| `ChatTrigger`, `VoiceTrigger`, `VoiceTranscriptSegment` | commands | no section yet |
| `ScheduledPipelineTask`, `PipelineTrigger`, `PipelineRunState` | pipelines | no section yet |
| `RedemptionTimer` | rewards | no section yet |
| `NetworkBlock` | moderation — deployment-wide, deliberately not tenant-filtered | no section yet |
| `SpamDefensePolicy`, `SpamDetection`, `SpamCampaignRecord`, `FollowBotBlock`, `SpamSignature` | spam defence (`SpamSignature` is instance-wide, not tenant-scoped) | no section yet |
| `TrustPolicy` | trust | no section yet |
| `ChatPoll`, `ChatPollVote` | community | no section yet |
| `YouTubeLiveChatBan` | chat | no section yet |
| `BlockedTrack`, `SongRequestQueueItem` | music | no section yet |
| `PickList` | pick lists | no section yet |
| `ShoutoutOverride` | stream | no section yet |
| `TtsLexiconEntry` | TTS | no section yet |
| `ChannelAsset` | assets | no section yet |
| `AlertQueueEntry`, `RenderedAlertCapture` | alerts / widgets | no section yet |
| `ChannelChatterDay` | analytics | no section yet |
| `EventSubInboxMessage` | EventSub | no section yet |
| `PricedUnit`, `TenantLimitOverride`, `EntitlementGrant` | billing | described in N.2 |

**Legacy tables** (built before the clean-slate rebuild; each is either superseded by a spec table or unaddressed):

| Code entity | DbSet | Relation to this spec |
|---|---|---|
| `Service` | `Services` | superseded by `IntegrationConnections` + `IntegrationTokens` + `CryptoKey` (§6 delta 5) |
| `Storage` | `Storages` | not in any delta (G3) |
| `Record` | `Records` | not in any delta (G3) |
| `Permission` | `Permissions` | superseded by `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants` (§6 delta 3) |
| `ChannelFeature` | `ChannelFeatures` | not in any delta |
| `ChannelSubscription` | `ChannelSubscriptions` | superseded by `Subscriptions` (§6 delta 7); int `Id` |
| `ChannelModerator` | `ChannelModerators` | superseded by `ChannelMemberships` (§6 delta 4) |
| `DeletionAuditLog` | `DeletionAuditLogs` | superseded by `ComplianceAuditLog` (§6 delta 9); int `Id` |

**Open owner question — legacy tables.** For each legacy table above: keep, fold into a spec table, or drop. Three items from the removed review appendix are still open and ride on this question:
- **G2 — level ladder has no single source.** `ChannelMemberships.LevelValue`, `ChannelCommunityStandings.LevelValue` and the `ActionDefinitions` floor/default ints encode the same numeric ladder in three places. Options: a `PermissionLevels(Value int PK, Key, DisplayName)` lookup as the one source, or state that the ladder is code-only and re-tiering is a code change.
- **G3 — `Storage` and `Record` are live but unspecified.** `DbSet<Storage>` and `DbSet<Record>` exist in code and appear in no delta. Keep, fold into `Configuration`/`AppSetting`, or drop.
- **C4 — `DiscordNotificationConfig.PingRoleId` is a single nullable FK.** If a config may ping more than one role, replace it with a `DiscordNotificationConfigRoles` join table; if exactly one, document the constraint.

**Open, not a table gap — Postgres RLS.** The EF global query filter is wired for every `ITenantScoped` entity (§4). Postgres RLS policies and the cross-tenant predicates (`SavingsJars`, federation, shared bans) are still open; the RLS owner question carries them, including the requirement of a tenant-A-cannot-read-tenant-B test.

---

# NomNomzBot — Unified Database Schema (PostgreSQL + SQLite)

**Status:** Authoritative consolidation of all five domain table sets (Identity/Access/Federation, Economy/Engagement/Analytics, Content/Commands/Moderation, Integrations/Media/Widgets, Platform/Compliance/Billing) into ONE coherent, normalized, complete model. Designed in full so no add-a-column / add-an-FK / remove-this / default-that migration is ever needed.

This spec resolves every inter-set inconsistency, dedupes every overlap, and guarantees every FK targets an existing surrogate key.

---

## 1. CONVENTIONS (apply to every table; stated once, never repeated per row)

### 1.1 Keys — **LOCKED**
- **Surrogate PK `Id` on every table.** Type is `guid` generated **app-side as UUIDv7** via native `Guid.CreateVersion7()` (.NET 9+; this build is .NET 10 / C# 14 / EF Core 10) — time-ordered / index-friendly like a ULID, **zero 3rd-party lib**. Never DB-default-generated, never `Guid.NewGuid()` for new rows. Stored portably — `uuid` on Postgres, `TEXT`/`char(36)` on SQLite via EF. **Exceptions:** append-only high-volume journals/logs/snapshots use `bigint` identity for monotonic ordering; the seed lookup `Pronouns` keys on `int` (`Pronouns.Id`), so `Users.PronounId` and `Users.AltPronounId` are `int?` FKs; the legacy int-keyed tables (see *Implementation status*) are the only other `int` keys. The PK is **never** PII and is the **only** thing FKs reference.
- **External provider ids are first-class indexed attributes, never keys.** `TwitchUserId`, `TwitchChannelId`, `TwitchRewardId`, `TwitchRedemptionId`, `GuildId`, `StripeSubscriptionId`, etc. are stored as plain indexed columns (unique-indexed where they must dedupe) — fully usable consumer-side and for every Helix call. Anonymizing one never touches the FK graph; the guid is internal FK + GDPR-shred only.
- **All FKs reference surrogate `Id` columns** (`Users.Id`, `Channels.Id`, …). No FK ever points at a Twitch id.
- **Tenant key `BroadcasterId` is `guid`** (FK→`Channels.Id`) everywhere — `ITenantScoped.BroadcasterId` is widened `string`→`Guid`. One-time clean-slate rebuild; enables O(1) cascade-safe erasure. **DECIDED — adopt (owner decision #1).**

> **Load-bearing rebuild decision (resolves the cross-set conflict).** The five inputs disagreed on `BroadcasterId` type (`string(50)` in three, `guid`/`long` in two) and on whether `Users.Id`/`Channels.Id` stay raw-Twitch-id PKs. **This unified model standardizes on `guid` surrogate keys everywhere, and `BroadcasterId` is `guid` (FK→`Channels.Id`).** That requires widening the existing `ITenantScoped.BroadcasterId` from `string` to `Guid` and demoting today's raw-Twitch-id PKs (`User.Id`, `Channel.Id`, `string(50)`) to indexed attribute columns (`TwitchUserId`, `TwitchChannelId`). This is the single deliberate, one-time rebuild change the GDPR doc already targets — it is the precondition for O(1), cascade-safe erasure and must be done now, not migrated to later.

### 1.2 Tenant scoping
- **`BroadcasterId guid` (FK→`Channels.Id`)** on every tenant-owned table → implements `ITenantScoped`, gets the EF global query filter **and** (Postgres/SaaS) RLS via `SET app.tenant_id`. SQLite/self-host relies on the EF filter alone. Child rows carry a **denormalized** `BroadcasterId` even when reachable via parent, so RLS/filter applies without a join.
- **Global (non-tenant) tables are the deliberate exception** and carry NO `BroadcasterId`: all `Iam*`, all `Federation*`, `ActionDefinitions`, `IamPermissions/Roles/...`, `BillingTier`, `TierLimit`, `FeatureFlag`, `DeploymentProfile`, `TtsVoice`, `TtsCacheEntry`, `WidgetGalleryItem`, `WidgetGallerySubmissionEvent`, platform-scope `CryptoKey`. Cross-tenant tables (shared jars, federation) are guarded by membership/trust predicates instead of single-tenant RLS.

### 1.3 Timestamps & soft-delete
- `CreatedAt` + `UpdatedAt` (UTC) on every mutable table (from `BaseEntity`).
- `DeletedAt` (nullable, UTC) where soft-delete applies (from `SoftDeletableEntity`). Never hard-`DELETE`.
- **Append-only tables** (journals, ledgers, audit logs, immutable snapshots, usage records) carry **`CreatedAt` only — no `UpdatedAt`, no `DeletedAt`.** Corrections are reversing rows, never edits. Marked **[APPEND-ONLY]**.

### 1.4 Provider-agnostic types + value-converter notes — **LOCKED**
Only these portable types appear: `guid`, `bigint`, `int`, `bool`, `text`, `string(n)` (`[MaxLength(n)]`), `timestamp` (`DateTime` UTC), `date` (`DateOnly`), `decimal(p,s)`, `blob` (`byte[]`).
- **No `jsonb`, no native arrays, no `citext`.** Any `List<>` / `Dictionary<>` / object / enum-as-text column is portable `text` via an **EF `ValueConverter`** (+`ValueComparer` for collections), serialized with **Newtonsoft.Json**. Flagged **[VC:JSON]** (collection/object) or **[VC:enum]** (enum↔short text/int).
- **Net-new converter work — NOT "already done".** The live code is the **anti-pattern this spec bans**: `ChannelConfiguration.cs` uses `.HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb")` (Postgres-native, SQLite-breaking). Every `[VC:JSON]` column is converter work to do now; `HasColumnType("jsonb")` and `HasDefaultValueSql("…::jsonb")` are **banned** by a config-review gate.
- **SQLite provider must be wired.** Today `DependencyInjection.cs` wires `UseNpgsql` **only**. The deployment-profile adapter (`DeploymentProfile.DbProvider` = `postgres`\|`sqlite`) selects `Microsoft.EntityFrameworkCore.Sqlite` vs Npgsql via DI. A SQLite migration is generated in CI as a **provider-parity test** before "ship-ready".
- **Per-tenant monotonic `bigint` is app-assigned, not a DB sequence.** PG `IDENTITY`/sequences and SQLite `AUTOINCREMENT` are **global**, and SQLite has no sequences. The per-tenant monotonic value (`EventJournal.StreamPosition`, `CurrencyLedgerEntries` ordering) is **application-computed under a per-tenant lock**: a dedicated `TenantSequences(BroadcasterId, SequenceName, NextValue)` row (see Q.3) is read-incremented in the **same transaction** as the insert, serialized per `(BroadcasterId, SequenceName)` by a row lock (`SELECT … FOR UPDATE` on PG; `BEGIN IMMEDIATE` write-lock on SQLite). No DB auto-increment is relied on for per-tenant ordering.
- `guid`→text and `decimal`→native both work unchanged on PG + SQLite, but **indexed `decimal` sort is REAL-affinity on SQLite** (`UserTrustScores.TrustScore/HeatScore`, `SongRequestQueues.MinYouTubeTrustScore`): stored as `decimal(8,4)`, accepted as REAL affinity for ORDER BY/range on SQLite (documented lossy compare; scale to basis-point `int` only if exact ordering is later required).
- **Case-insensitive uniqueness uses an explicit `*Normalized` lowercase column + unique index** (no `citext`, no `LOWER()` expression index). Added on `Users.Username`→`UsernameNormalized`, `Channels.Name`→`NameNormalized`, `Commands.Name`→`NameNormalized`, `CatalogItems.Name`→`NameNormalized`; the unique constraint references the `*Normalized` column.
- **Two migration sets** (Postgres + SQLite) generate from this one model.

### 1.5 PII flagging (for crypto-shred / anonymization)
Columns are flagged in Notes:
- **[PII-hash]** — external identifier (Twitch/Discord user id). On erasure: replaced in place by a **consistent deterministic hash** everywhere at once (FK graph untouched).
- **[PII-scrub]** — human content/identifier (username, display name, message body, free-text reason, note). On erasure: nulled/tombstoned.
- **[PII-shred]** — secret/sensitive encrypted blob (OAuth token, email, IP, billing email, API key). Stored as ciphertext under a per-tenant/per-subject **DEK**; erasure destroys the DEK (`CryptoKey.Status=destroyed`) → ciphertext permanently unreadable (O(1), backups included).
- **[PII-S9]** — special-category (GDPR Art. 9, e.g. pronoun). Extra-care + explicit-consent gated.
- The surrogate `Id` is **never** PII.

---

## DOMAIN A — Identity, Tenancy & Sessions

### A.1 Users `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate; FK target everywhere; survives anonymization. |
| TwitchUserId | string(50) | Unique, Index, Null | External id (attribute). **[PII-hash]**. |
| Platform | string(20) | Index | `twitch`\|`kick`\|`youtube`. Default `twitch`. [VC:enum]. |
| Username | string(255) | Index | **[PII-scrub]**. |
| UsernameNormalized | string(255) | Unique, Index | Lowercased `Username` for case-insensitive uniqueness (no `citext`). Nulled with `Username` on scrub → uniqueness drops with the identity. |
| DisplayName | string(255) | Null | **[PII-scrub]**. |
| NickName | string(255) | Null | **[PII-scrub]**. |
| EmailCipher | string(512) | Null | **[PII-shred]** encrypted; DEK via `SubjectKeyId`. |
| SubjectKeyId | guid | FK→CryptoKey, Null, Index | Per-subject DEK (email + event PII). |
| ProfileImageUrl | string(2048) | Null | |
| OfflineImageUrl | string(2048) | Null | |
| Color | string(7) | Null | `#RRGGBB`. |
| BroadcasterType | string(50) | | `""`\|`affiliate`\|`partner`. |
| AccountCreatedAt | timestamp | Null | Twitch `created_at`, set once from Helix Get Users (an immutable platform fact; null until hydrated). Basis of the account-age 18+ inference (K.8). |
| Type | string(20) | | Twitch staff classification (Helix Get Users `type`): `""`\|`staff`\|`admin`\|`global_mod`. Revocable, so re-read live; basis of the personnel 18+ inference (K.8). |
| PronounId | int | FK→Pronouns, Null, Index | **[PII-S9]** lookup FK (NOT an enum — grammar attrs subject/object/… drive TTS/pronunciation). Special-category; explicit-consent gated. Nulled on scrub. |
| AltPronounId | int | FK→Pronouns, Null, Index | **[PII-S9]** secondary pronoun (alejo `alt_pronoun_id`); drives the display badge's second half only. Special-category; nulled on scrub with `PronounId`. |
| PronounManualOverride | bool | | |
| Timezone | string(50) | Null | |
| Description | string(500) | Null | |
| IsPlatformPrincipal | bool | Index | True if also a Plane-C IAM principal (links via `IamPrincipals.UserId`). Replaces the old `User.IsAdmin` bool. |
| IsBot | bool | Index | Marks a viewer identity that is itself a bot account (distinct from `BotAccounts`). |
| LastSeenAt | timestamp | Null, Index | Last time this identity was observed globally. |
| IsAnonymized | bool | Index | Set after erasure. |
| Enabled | bool | | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**PK** `Id`. **FK** `SubjectKeyId`→`CryptoKey.Id`, `PronounId`→`Pronouns.Id`, `AltPronounId`→`Pronouns.Id`. **Indexes** `TwitchUserId`(unique), `UsernameNormalized`(unique), `Platform`, `Username`, `PronounId`, `AltPronounId`, `IsPlatformPrincipal`, `IsBot`, `IsAnonymized`, `LastSeenAt`.
Purpose: every distinct platform identity (streamers, mods, viewers) — the surrogate-keyed subject all access/grants/moderation/economy rows reference.

### A.2 Channels `[soft-delete]` — the tenant root
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | = the tenant id used in every `BroadcasterId` + RLS. |
| OwnerUserId | guid | FK→Users, Unique, Index | Broadcaster identity; one channel per owner. |
| TwitchChannelId | string(50) | Unique, Index | **[PII-hash]** (identifies broadcaster). |
| Platform | string(20) | Index | `twitch`\|`kick`\|`youtube`. [VC:enum]. |
| Name | string(25) | Index | **[PII-scrub]** channel/login name. |
| NameNormalized | string(25) | Unique, Index | Lowercased `Name` for case-insensitive uniqueness (no `citext`). |
| Status | string(20) | Index | Tenant lifecycle: `active`\|`suspended`\|`churned`\|`platform_banned`. [VC:enum]. Target of Plane-C `tenant:suspend`. |
| SuspendedAt | timestamp | Null | Set when `Status=suspended`/`platform_banned`. |
| SuspendedReason | string(500) | Null | Justification (ToS / churn note). |
| DeploymentMode | string(20) | | `saas`\|`self_host_lite`\|`self_host_full`. [VC:enum]. |
| BillingTierKey | string(20) | Index | Denormalized current tier (`free`\|`base`\|`pro`\|`premium`); source of truth is `Subscriptions`. |
| IsOnboarded | bool | | |
| Enabled | bool | | |
| IsLive | bool | | |
| OverlayToken | string(36) | Unique | Opaque browser-source token (not PII). |
| SongRequestPageToken | string(64) | Null, Unique | Opaque, rotatable public song-request page token (not PII; mirrors `OverlayToken`). Resolves the `/(public)/sr/[channel]` page → `BroadcasterId`; null until first minted. See `music-sr.md` §3.7. |
| CommandPrefix | string(5) | | Channel-level command prefix (one to five non-whitespace characters); default `!`. The effective prefix for any command whose `Commands.PrefixMode=Default`. Surfaced as `{{bot.prefix}}`. |
| Personality | string(20) | | The channel's built-in-command voice ([VC:enum] `PersonalityTone`: `informative`\|`friendly`\|`sassy`\|`hype`\|…); default `informative`. |
| BotLinePrefix | string(16) | Null | User-defined visible marker prefixed to bot-emitted chat lines when the bot posts through the streamer's own account (D5); one to four characters; null/empty = none. Separate from the invisible loop-guard stamp. |
| ShoutoutTemplate | string(450) | Null | (carried from current entity). |
| LastShoutout | timestamp | Null | |
| ShoutoutInterval | int | | Default 10. |
| UsernamePronunciation | string(100) | Null | |
| BotJoinedAt | timestamp | Null | |
| AnnounceOnConnect | bool | | Opt-in, default false: the bot posts a short tone-resolved "I'm online" line when it joins the channel. |
| RewardsSyncedAt | timestamp | Null | When the throttled background Twitch-rewards import last ran for this channel; null until the first Rewards page load. |
| StreamDelay | int | | |
| Language | string(50) | Null | |
| GameId | string(50) | Null | |
| GameName | string(255) | Null | |
| Title | string(255) | Null | |
| Tags | text | Null | **[VC:JSON]** `List<string>`. |
| ContentLabels | text | Null | **[VC:JSON]** `List<string>`. |
| IsBrandedContent | bool | | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**PK** `Id`. **FK** `OwnerUserId`→`Users.Id`. **Indexes** `OwnerUserId`(unique), `TwitchChannelId`(unique), `NameNormalized`(unique), `Platform`, `BillingTierKey`, `Status`.
Purpose: the tenant root — one row per managed channel; its `Id` scopes every tenant-owned table.

### A.3 AuthSessions
| Name | Type | Key/Null/Index | Notes |
|---|---|---|---|
| Id | guid | PK | Session id. |
| UserId | guid | FK→Users, Index | Authenticated principal. |
| BroadcasterId | guid | FK→Channels, Null, Index | Active tenant context (resolved from JWT `sub`). |
| ClientType | string(20) | Index | `web`\|`desktop`\|`mobile`\|`ipc_dev`. [VC:enum]. |
| IpAddressCipher | string(255) | Null | **[PII-shred]** hashed/encrypted, retention-bound. |
| UserAgent | string(512) | Null | **[PII-scrub]** device fingerprint. |
| CreatedAt | timestamp | | |
| LastSeenAt | timestamp | Index | |
| ExpiresAt | timestamp | Index | |
| RevokedAt | timestamp | Null | Logout/admin/erasure. |
| UpdatedAt | timestamp | | |

**PK** `Id`. **FK** `UserId`→`Users.Id`, `BroadcasterId`→`Channels.Id`.
Purpose: live login session per device, carrying resolved tenant context — parent of refresh tokens, revocable on logout/erasure.

### A.4 RefreshTokens
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| SessionId | guid | FK→AuthSessions, Index | Owning session. |
| UserId | guid | FK→Users, Index | Denormalized for revoke-all-by-user (erasure). |
| TokenHash | string(64) | Unique, Index | Hashed token; never plaintext. |
| PreviousTokenHash | string(64) | Null, Index | Rotation lineage / replay detection. |
| IssuedAt | timestamp | | |
| ExpiresAt | timestamp | Index | |
| ConsumedAt | timestamp | Null | Single-use rotation. |
| RevokedAt | timestamp | Null | |
| RevokedReason | string(30) | Null | `logout`\|`rotation`\|`reuse_detected`\|`erasure`\|`admin`. [VC:enum]. |
| CreatedAt/UpdatedAt | timestamp | | |

**PK** `Id`. **FK** `SessionId`→`AuthSessions.Id`, `UserId`→`Users.Id`. **Unique** `TokenHash`. **Index** `(UserId, RevokedAt)` (revoke-all-by-user on erasure skips already-revoked rows).
Purpose: hashed, single-use, rotating refresh tokens with replay detection and bulk-revoke-by-user.

### A.5 IpcDevModeKeys `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| KeyHash | string(64) | Unique, Index | Hashed local-IPC gate key. |
| Label | string(100) | Null | |
| IsEnabled | bool | Index | Off by default; local socket only. |
| CreatedByUserId | guid | FK→Users, Null | |
| ExpiresAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

Purpose: opt-in, key-gated credential for the local developer-mode IPC socket (hashed, disabled by default, never remote).

---

## DOMAIN B — Access: Ladders, Per-Action Permissions, Permits

### B.1 ChannelMemberships `[soft-delete]` — management ladder
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| UserId | guid | FK→Users, Index | Member. |
| ManagementRole | string(20) | Index | `moderator`\|`super_mod`\|`editor`\|`broadcaster`. [VC:enum]. |
| LevelValue | int | Index | Denormalized 10/20/30/40 for fast gate. |
| Source | string(20) | | `twitch_badge`\|`helix_editors`\|`bot_grant`\|`owner`. [VC:enum]. |
| GrantedAt | timestamp | | |
| GrantedByUserId | guid | FK→Users, Null | Actor (no-escalation check). |
| LastSyncedAt | timestamp | Null | Helix reconcile. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, UserId)`. Purpose: who administers a channel and at what management level (mods/super-mods/editors/owner under one ladder).

### B.2 ChannelCommunityStandings
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| UserId | guid | FK→Users, Index | Viewer. |
| Standing | string(20) | Index | `everyone`\|`subscriber`\|`vip`\|`artist`\|`moderator`. [VC:enum]. |
| LevelValue | int | Index | Numeric community level. |
| Source | string(20) | | `chat_tags`\|`eventsub_badge`. [VC:enum]. |
| SubTier | string(8) | Null | `1000`\|`2000`\|`3000`. |
| LastSeenAt | timestamp | Null | |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(BroadcasterId, UserId)`. Purpose: per-channel community standing (chat-badge axis) for command/cosmetic gating — distinct from the management ladder.

### B.3 ActionDefinitions `[GLOBAL, seed]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| ActionKey | string(100) | Unique, Index | e.g. `channel:title:write`, `moderation:ban`, `permit:issue`. |
| Plane | string(20) | | `community`\|`management`. [VC:enum]. |
| DefaultLevel | int | | Ships ≥ floor. |
| FloorLevel | int | | Broadcaster cannot set below this. |
| FloorTier | string(20) | | `critical`\|`tos`\|`low`. [VC:enum]. |
| IsGrantableViaPermit | bool | | False for `critical`. |
| Description | string(500) | Null | UI copy. |
| CreatedAt/UpdatedAt | timestamp | | |

Purpose: global catalog of gated actions with default/floor/danger-tier/permit-eligibility; the resolver + permissions UI read it.

### B.4 ChannelActionOverrides `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| ActionDefinitionId | guid | FK→ActionDefinitions, Index | |
| OverrideLevel | int | | Resolver clamps `clamp(override ?? default, floor, Broadcaster)`. |
| SetByUserId | guid | FK→Users, Null | Audit. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, ActionDefinitionId)`. Purpose: per-channel raise/lower of an action's required level, floor-clamped.

### B.5 PermitGrants `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| UserId | guid | FK→Users, Index | Granted individual. |
| GrantType | string(20) | | `role`\|`capability`. [VC:enum]. |
| GrantedRole | string(20) | Null | When `role` (never above grantor, never critical). [VC:enum]. |
| ActionDefinitionId | guid | FK→ActionDefinitions, Null | When `capability`. |
| GrantedByUserId | guid | FK→Users, Index | Grantor (no-escalation guardrail). |
| ExpiresAt | timestamp | Null | Optional time-box. |
| RevokedAt | timestamp | Null | `!unpermit`/expiry. |
| Reason | string(500) | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Index** `(BroadcasterId, UserId)`. Purpose: individual `!permit` grants decoupled from Twitch badges; enforces both guardrails + optional expiry.

> **Replaces** the current generic `Permission` (`SubjectType/ResourceType/PermissionValue`) → split into B.3+B.4+B.5.

---

## DOMAIN C — Platform IAM (Plane C, GLOBAL, default-deny)

> Not tenant-scoped, not a channel-ladder rung. Replaces the coarse `User.IsAdmin`. Self-host collapses to "owner = full" (tables empty).

### C.1 IamPermissions `[GLOBAL, seed]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| Key | string(60) | Unique, Index | `tenant:read`,`tenant:suspend`,`tenant:access`,`billing:read`,`billing:refund`,`featureflag:write`,`audit:read`,`iam:manage`. |
| Category | string(20) | | `tenant`\|`billing`\|`audit`\|`iam`\|`featureflag`. [VC:enum]. |
| IsSensitive | bool | | Break-glass/cross-tenant. |
| Description | string(500) | Null | |
| CreatedAt/UpdatedAt | timestamp | | |

### C.2 IamRoles `[GLOBAL, soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| Name | string(40) | Unique, Index | `Support-Agent`,`Billing-Admin`,`Read-Only-Auditor`,`On-Call-Engineer`,`IAM-Admin`. |
| IsSystem | bool | | |
| Description | string(500) | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

### C.3 IamRolePermissions
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| RoleId | guid | FK→IamRoles, Index | |
| PermissionId | guid | FK→IamPermissions, Index | |
| CreatedAt | timestamp | | |

**Unique** `(RoleId, PermissionId)`. Purpose: M2M bundling of permissions into roles.

### C.4 IamPrincipals `[GLOBAL, soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| PrincipalType | string(20) | Index | `employee`\|`service_account`. [VC:enum]. |
| UserId | guid | FK→Users, Null, Index | Set for employees. |
| Name | string(100) | Index | **[PII-scrub]** for employees. |
| EmailCipher | string(512) | Null | **[PII-shred]** employees only. |
| SubjectKeyId | guid | FK→CryptoKey, Null | DEK for email. |
| ServiceAccountKeyHash | string(128) | Null | Hashed machine secret. |
| IsActive | bool | Index | |
| ExpiresAt | timestamp | Null | Time-boxed/break-glass identities. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

Purpose: SaaS operators (employees + machine service accounts) IAM roles attach to. (Consolidates the two `IamPrincipal` shapes the inputs proposed.)

### C.5 IamRoleAssignments
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| PrincipalId | guid | FK→IamPrincipals, Index | |
| RoleId | guid | FK→IamRoles, Index | |
| ScopeChannelId | guid | FK→Channels, Null, Index | Narrow to ONE tenant; null = platform-wide. |
| AssignedByPrincipalId | guid | FK→IamPrincipals, Null | Audit. |
| ExpiresAt | timestamp | Null | Break-glass time-box. |
| RevokedAt | timestamp | Null | |
| Reason | string(500) | Null | Justification. |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(PrincipalId, RoleId, ScopeChannelId)`. Purpose: binds principals to roles, optionally tenant-narrowed and time-boxed.

---

## DOMAIN D — Federation (GLOBAL, cross-instance trust)

### D.1 FederationPeers `[GLOBAL, soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| InstanceId | string(36) | Unique, Index | Peer deployment id. |
| DisplayName | string(100) | Null | |
| BaseUrl | string(2048) | Null | Peer endpoint/bus. |
| DeploymentMode | string(20) | | `saas`\|`self_host_lite`\|`self_host_full`. [VC:enum]. |
| TrustState | string(20) | Index | `pending`\|`trusted`\|`revoked`\|`blocked`. [VC:enum]. |
| FirstSeenAt | timestamp | | |
| LastHandshakeAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

### D.2 FederationPeerKeys
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| PeerId | guid | FK→FederationPeers, Index | |
| PublicKey | text | | PEM/base64. |
| Algorithm | string(30) | | `ed25519`\|`rsa-sha256`. |
| KeyId | string(64) | Index | Rotation identifier. |
| ValidFrom | timestamp | | |
| ValidTo | timestamp | Null | |
| IsActive | bool | Index | |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(PeerId, KeyId)`. Purpose: public keys verifying signed federation events, with rotation.

### D.3 ChannelFederationOptIns `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant (opt-in is per channel). |
| PeerId | guid | FK→FederationPeers, Null, Index | Specific peer or null = any trusted. |
| OptInType | string(30) | Index | `shared_chat_bans`\|`shared_ban_list`\|`shared_trust_list`\|`shared_savings`. [VC:enum]. |
| Direction | string(10) | | `accept`\|`share`\|`both`. [VC:enum]. |
| IsEnabled | bool | Index | |
| EnabledByUserId | guid | FK→Users, Null | Audit. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, PeerId, OptInType)`. Purpose: per-channel, per-type federation opt-ins (default-deny, super-mod/broadcaster gated, reversible).

---

## DOMAIN E — Integration Connections, Tokens & Bot Accounts

> **Replaces** the flat-token `Service` entity. Tokens move to a per-provider, crypto-shred-ready vault keyed off a DEK. **Single canonical connection table** (resolves the duplicate `IntegrationConnection` proposed by the Identity and Integrations sets).

### E.1 IntegrationConnections `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Null, Index | Null = platform/global connection (shared bot app creds). |
| Provider | string(20) | Index | Registry key, e.g. `twitch`\|`spotify`\|`discord`\|`youtube`\|`azure_tts`\|`elevenlabs`\|… — open key (music providers self-register via `IMusicProviderRegistry`), NOT a closed enum. |
| ProviderAccountId | string(255) | Null, Index | **[PII-hash]** external account id. |
| ProviderAccountName | string(255) | Null | **[PII-scrub]**. |
| Status | string(20) | Index | `connected`\|`expired`\|`revoked`\|`needs_reauth`\|`pending`. [VC:enum]. |
| Scopes | text | Null | **[VC:JSON]** granted scopes. |
| ClientId | string(512) | Null | Non-secret app id. |
| IsByok | bool | | Bring-your-own-key vs platform-managed. |
| Settings | text | Null | **[VC:JSON]** provider-agnostic config (market/region). |
| ConnectedByUserId | guid | FK→Users, Null | |
| ConnectedAt | timestamp | Null | |
| LastRefreshedAt | timestamp | Null | Last successful token refresh (drives proactive refresh). |
| LastErrorAt | timestamp | Null | Last refresh/use failure (drives backoff). |
| ConsecutiveFailureCount | int | | Resets on success; backoff/needs-reauth driver. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Provider, ProviderAccountId)`. Purpose: one row per (channel/global, provider) connection — parent of encrypted tokens; provider-specific config lives in E.4 / E.5 `MusicProviderConfig` / integration tables.

### E.2 IntegrationTokens `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| ConnectionId | guid | FK→IntegrationConnections, Index | |
| BroadcasterId | guid | FK→Channels, Null, Index | Denormalized for RLS. |
| TokenType | string(10) | Index | `access`\|`refresh`\|`app`. [VC:enum]. |
| CipherText | text | | **[PII-shred]** AES token (base64). |
| Nonce | string(64) | Null | AEAD IV. |
| EncryptionKeyId | guid | FK→CryptoKey, Index | DEK reference; destroy → shreds all tokens under it. |
| ExpiresAt | timestamp | Null | |
| RotatedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(ConnectionId, TokenType)`. Purpose: encrypted OAuth secrets, per-type, tied to a per-tenant DEK for O(1) crypto-shred.

### E.3 BotAccounts `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| IdentityType | string(10) | Index | `shared`\|`custom`. [VC:enum]. |
| Platform | string(20) | Index | `twitch`\|`kick`\|`youtube`. [VC:enum]. |
| BotUserId | string(50) | Unique, Index | **[PII-hash]** external bot id. |
| BotUsername | string(255) | Index | **[PII-scrub]**. |
| ConnectionId | guid | FK→IntegrationConnections, Null, Index | Bot OAuth tokens in the vault. |
| IsActive | bool | Index | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Index** `(Platform, IdentityType)`. Purpose: bot identities (one shared + optional per-channel custom) driving IRC/EventSub.

### E.4 ChannelBotAuthorizations `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Was `int`; now surrogate guid. |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| BotAccountId | guid | FK→BotAccounts, Index | |
| AuthorizedAt | timestamp | | |
| AuthorizedByUserId | guid | FK→Users, Null | |
| BotJoinedAt | timestamp | Null | First-run join. |
| IsActive | bool | Index | `needs_reauth` after DEK rotation. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, BotAccountId)`. Purpose: which bot identity speaks for the tenant in chat (supersedes the int-keyed `ChannelBotAuthorization`).

### E.5 MusicProviderConfig `[soft-delete]` — generic per-provider SR/playback config
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant (denormalized for RLS). `ITenantScoped`. |
| Provider | string(30) | Index | Registry key (`spotify`\|`youtube`\|…) — open `IMusicProviderRegistry` key, NOT a closed enum. |
| ConnectionId | guid | FK→IntegrationConnections, Unique | The provider's connected E.1 row (1:1). |
| AllowSongRequests | bool | | Shared gate: this provider may feed the SR queue. |
| MaxQueueLength | int | | Shared cap. |
| BlockExplicit | bool | | Shared explicit-content gate. |
| ProviderSettings | text | Null | **[VC:JSON]** provider-specific knobs (Spotify: `Market`/`RequirePlaylistContext`/`FallbackPlaylistUri`; YouTube: `Region`/`MaxVideoDurationSeconds`/`BlockAgeRestricted`/`EmbeddableOnly`; other registered providers: their own). Shape validated by the provider's registered settings schema. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Provider)`. Purpose: one config row per (channel, provider) with provider-specific rules in a `[VC:JSON]` blob — adding a provider needs no new table/migration. Replaces the former per-provider `SpotifyIntegrationConfig`/`YouTubeIntegrationConfig` (E.5/E.6), collapsing both into this generic row.

---

## DOMAIN F — Twitch Domain (Streams, Subs, Followers, Events, Rewards, EventSub)

### F.1 Streams `[soft-delete]` — live broadcast session
> **BUILT-AS `Stream`** (DbSet `Streams`). Built shape differs: `Id` is a string (the platform stream id), the tenant key is `ChannelId guid`, the entity is a plain `BaseEntity` (no soft-delete), and it carries `Delay` and `PeakViewers`.
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| TwitchStreamId | string(50) | Index | External attr. |
| Type | string(20) | | `live`. |
| Title | string(255) | Null | |
| GameId | string(50) | Null, Index | |
| GameName | string(255) | Null | |
| Language | string(8) | Null | |
| Tags | text | Null | **[VC:JSON]**. |
| ContentLabels | text | Null | **[VC:JSON]**. |
| IsMature | bool | | |
| ViewerCountPeak | int | Null | |
| ThumbnailUrl | string(2048) | Null | |
| StartedAt | timestamp | Index | `stream.online`. |
| EndedAt | timestamp | Null | `stream.offline`; null = live. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

Purpose: one row per live broadcast; anchors session-scoped analytics (chat, redemptions, follows). (Renames/extends the thin existing `Stream`; referenced as `Streams` throughout.)

### F.2 TwitchSubscribers `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| SubscriberUserId | guid | FK→Users, Index | Internal surrogate of the viewer. |
| SubscriberTwitchUserId | string(50) | Index | **[PII-hash]**. |
| SubscriberDisplayNameSnapshot | string(255) | Null | **[PII-scrub]**. |
| Tier | string(8) | | `1000`\|`2000`\|`3000`. |
| IsGift | bool | | |
| GifterUserId | guid | FK→Users, Null | Internal surrogate. |
| CumulativeMonths | int | Null | |
| StreakMonths | int | Null | |
| IsActive | bool | Index | False on `subscription.end`. |
| StartedAt | timestamp | | |
| EndedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, SubscriberUserId)`. Purpose: a viewer's Twitch sub to the channel (sub-gated commands/leaderboards/goals) — **distinct** from the streamer-billing `Subscriptions` (Domain N). EventSub-driven, never seeded.

### F.3 TwitchFollowers `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| FollowerUserId | guid | FK→Users, Index | Internal surrogate. |
| FollowerTwitchUserId | string(50) | Index | **[PII-hash]**. |
| FollowerDisplayNameSnapshot | string(255) | Null | **[PII-scrub]**. |
| FollowedAt | timestamp | Index | `channel.follow`. |
| StreamId | guid | FK→Streams, Null, Index | Followed-during-stream attribution. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, FollowerUserId)`. Purpose: follow records for goals/alerts/attribution.

### F.4 TwitchChannelEventLog `[APPEND-ONLY]` (read-model)
| Name | Type | Key/Null/Index | Notes |
|---|---|---|---|
| Id | bigint | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| EventType | string(100) | Index | `channel.cheer`,`channel.raid`,`channel.hype_train.begin`,… |
| ActorUserId | guid | FK→Users, Null, Index | Internal surrogate (cheerer/raider). |
| ActorTwitchUserId | string(50) | Null, Index | **[PII-hash]**. |
| ActorDisplayNameSnapshot | string(255) | Null | **[PII-scrub]**. |
| StreamId | guid | FK→Streams, Null, Index | |
| Payload | text | Null | **[VC:JSON]** ids only; free-text scrubbed. |
| OccurredAt | timestamp | Index | |
| CreatedAt | timestamp | | |

Purpose: dashboard activity feed + per-event aggregates without a table per event (read-model side of `EventJournal`).

### F.5 Rewards `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| TwitchRewardId | string(50) | Null, Unique-when-set, Index | Twitch reward UUID. |
| Title | string(255) | | |
| Description | string(500) | Null | |
| Cost | int | Null | Channel points. |
| Prompt | string(500) | Null | |
| IsUserInputRequired | bool | | |
| BackgroundColor | string(7) | Null | |
| IsEnabled | bool | | |
| IsPaused | bool | | |
| MaxPerStream | int | Null | |
| MaxPerUserPerStream | int | Null | |
| GlobalCooldownSeconds | int | Null | |
| ShouldSkipRequestQueue | bool | | |
| PipelineId | guid | FK→Pipelines, Null, Index | Attached pipeline (normalized, not inline JSON). |
| PipelineJson | text | Null | **Legacy inline pipeline blob**, still on the entity; superseded by `PipelineId` and kept only until the inline data is migrated. |
| IsManageable | bool | | True = the bot's `client_id` created the reward on Twitch and controls its lifecycle (Helix create/update/delete + fulfill/refund); false = the reward exists on Twitch but the bot only observes and reacts (Twitch reports `is_manageable=false`; "take control" recreates it under our client). Owner: `spec/rewards.md`. |
| IsPlatform | bool | | Still present as its own column; it is **not** replaced by `IsManageable` (the two flags are independent). |
| PendingMigrationRequestedAt | timestamp | Null | Set when "take control" of an unmanaged reward is blocked by Twitch's title-uniqueness rule; the dashboard then shows "Finalize migration" until the retry completes the recreate and clears it. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

Purpose: local source-of-truth for a channel-point reward, mirrored to/from Twitch. Also built (not modelled above): `Response`, `Permission`, `TimerDurationSeconds` and the four `PlatformSource*` provenance columns (Domain S).

### F.6 RewardRedemptions `[APPEND-ONLY]`
> **BUILT-AS `Redemption`** (DbSet `Redemptions`). Built shape differs: Twitch ids are strings (`RedemptionId`, `RewardId`, `UserId`), with no FKs to `Rewards`/`Users`/`EventJournal`; it also carries `UpdatedAt`.
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | bigint | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| RewardId | guid | FK→Rewards, Null, Index | Internal surrogate; null if reward deleted. |
| TwitchRedemptionId | string(50) | Index | External attr (dedupe). |
| RewardTitleSnapshot | string(255) | | Survives reward deletion. |
| RedeemerUserId | guid | FK→Users, Index | Internal surrogate. |
| RedeemerTwitchUserId | string(50) | Index | **[PII-hash]**. |
| RedeemerDisplayNameSnapshot | string(255) | Null | **[PII-scrub]**. |
| UserInput | string(500) | Null | **[PII-scrub]** free text. |
| CostSnapshot | int | Null | Points at redemption. |
| Status | string(20) | Index | `unfulfilled`\|`fulfilled`\|`canceled`. [VC:enum]. |
| StreamId | guid | FK→Streams, Null, Index | |
| EventId | guid | FK→EventJournal.EventId, Null, Index | Enforced FK (`EventJournal.EventId` is Unique → valid target). |
| RedeemedAt | timestamp | Index | |
| CreatedAt | timestamp | | |

**Unique** `(BroadcasterId, TwitchRedemptionId)`. **FK** `EventId`→`EventJournal.EventId`. **Index** `(BroadcasterId, RedeemerUserId)` (erasure scrub of snapshot), `(BroadcasterId, RedeemedAt)` (per-tenant time range). Purpose: each channel-point redemption → pipeline execution, fulfillment, leaderboards, `ViewerProfiles.TotalRedemptions`. (Single canonical table — resolves the Economy `RewardRedemption` / Integrations `TwitchRewardRedemption` overlap.)

### F.7 EventSubSubscriptions `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Provider | string(20) | | `twitch`. [VC:enum]. |
| EventType | string(100) | Index | `stream.online`,… |
| Version | string(20) | | Topic version (upcaster anchor). |
| Condition | text | | **[VC:JSON]** subscription condition. |
| Transport | string(20) | | `websocket`\|`conduit`\|`webhook`. [VC:enum]. |
| TwitchSubscriptionId | string(255) | Null, Index | |
| SessionId | string(255) | Null | WS session (self-host). |
| ConduitId | string(255) | Null | Conduit (SaaS). |
| ShardId | string(255) | Null | |
| Status | string(20) | Index | `pending`\|`enabled`\|`failed`\|`revoked`. [VC:enum]. |
| Enabled | bool | | |
| Cost | int | Null | |
| LastError | string(1000) | Null | |
| ExpiresAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Provider, EventType, Version)`. Purpose: transport-agnostic registry of every EventSub subscription (supersedes `EventSubscription`, adds WS/conduit fields).

### F.8 EventSubConduits `[GLOBAL]` — SaaS shared conduit
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| Provider | string(20) | Index | `twitch`. [VC:enum]. |
| ConduitId | string(255) | Unique, Index | Twitch conduit id (app-global, survives restart). |
| ShardCount | int | | Provisioned shard count. |
| Status | string(20) | Index | `active`\|`degraded`\|`reprovisioning`\|`revoked`. [VC:enum]. |
| LastReconciledAt | timestamp | Null | Last shard-assignment reconcile with Twitch. |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `ConduitId`. Purpose: the app-global SaaS conduit (id + shard count), parent of its shards. `EventSubSubscriptions.ConduitId` denormalizes this id; the conduit object itself (transport `conduit`) lives here so it survives restart and isn't re-derived per subscription. Populated only when `EventSub:Conduits:Enabled=true` (default `false`).

### F.9 EventSubConduitShards `[GLOBAL]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| ConduitId | guid | FK→EventSubConduits, Index | Owning conduit. |
| ShardId | string(255) | Index | Twitch shard id (0..ShardCount-1). |
| Transport | string(20) | | `webhook`\|`websocket`. [VC:enum]. |
| CallbackUrl | string(2048) | Null | Webhook transport. |
| SessionId | string(255) | Null | WS transport session. |
| Status | string(20) | Index | `enabled`\|`webhook_callback_verification_pending`\|`disabled`. [VC:enum]. |
| AssignedAt | timestamp | Null | |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(ConduitId, ShardId)`. Purpose: per-shard assignment for the shared conduit — lets shard health/transport be tracked and reassigned independently.

### F.10 StreamPresets `[soft-delete]` — saved title/game/tag presets
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(100) | Index | Preset label (e.g. "Just Chatting", "Valorant ranked"). |
| Title | string(255) | Null | Stream title to apply. |
| GameId | string(50) | Null, Index | Twitch category id (attribute). |
| GameName | string(255) | Null | |
| Language | string(8) | Null | |
| Tags | text | Null | **[VC:JSON]** `List<string>`. |
| ContentLabels | text | Null | **[VC:JSON]** `List<string>`. |
| IsBrandedContent | bool | | |
| SortOrder | int | | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Name)`. Purpose: per-game/per-segment title+game+tag presets a streamer can apply in one click. `Channels` holds only the **current** values; this stores reusable presets.

### F.11 ScheduledStreamChanges `[soft-delete]` — scheduled title/game/tag changes
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| StreamPresetId | guid | FK→StreamPresets, Null, Index | Apply a saved preset, or use the inline fields below. |
| Title | string(255) | Null | Inline override. |
| GameId | string(50) | Null | |
| GameName | string(255) | Null | |
| Tags | text | Null | **[VC:JSON]** `List<string>`. |
| ContentLabels | text | Null | **[VC:JSON]** `List<string>`. |
| ScheduledFor | timestamp | Index | When to apply (UTC). |
| Status | string(20) | Index | `pending`\|`applied`\|`failed`\|`canceled` [VC:enum]. |
| AppliedAt | timestamp | Null | |
| LastError | string(1000) | Null | |
| CreatedByUserId | guid | FK→Users, Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Index** `(BroadcasterId, ScheduledFor)`, `(Status, ScheduledFor)` (due-now sweep). Purpose: queued title/game/tag changes to apply at a scheduled time (e.g. mid-stream segment switch). `Channels` holds only current values; this drives the scheduler.

### F.12 ActivePolls `[soft-delete]` — live-poll mirror (broadcaster-liveops)
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| TwitchPollId | string(50) | Index | Twitch poll id (reconciliation key). |
| Title | string(60) | | |
| Choices | text | | **[VC:JSON]** `List<ActivePollChoice>` — `ActivePollChoice(Title, TwitchChoiceId?, Votes)`. |
| DurationSeconds | int | | |
| ChannelPointsVotingEnabled | bool | | |
| ChannelPointsPerVote | int | Null | |
| Status | string(20) | Index | `active`\|`completed`\|`terminated`\|`archived` [VC:enum]. |
| StartedByUserId | guid | FK→Users, Null | |
| StartedAt | timestamp | | |
| EndsAt | timestamp | | |
| EndedAt | timestamp | Null | |
| WinningChoiceTitle | string(60) | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Filtered-unique** `(BroadcasterId)` WHERE `Status='active' AND DeletedAt IS NULL` (one live poll per channel); **Index** `(BroadcasterId, TwitchPollId)`. Purpose: thin pre-EventSub mirror of the active poll so the dashboard shows live state; reconciled from the ingested `PollBeganEvent`/`PollEndedEvent` (twitch-eventsub) by `ILiveOpsReconciler`. Twitch is system of record.

### F.13 ActivePredictions `[soft-delete]` — live-prediction mirror (broadcaster-liveops)
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| TwitchPredictionId | string(50) | Index | Twitch prediction id (reconciliation key). |
| Title | string(45) | | |
| Outcomes | text | | **[VC:JSON]** `List<ActivePredictionOutcome>` — `ActivePredictionOutcome(Title, TwitchOutcomeId?, Color?, ChannelPoints, Users)`. |
| PredictionWindowSeconds | int | | |
| Status | string(20) | Index | `active`\|`locked`\|`resolved`\|`canceled` [VC:enum]. |
| WinningOutcomeId | string(50) | Null | |
| StartedByUserId | guid | FK→Users, Null | |
| StartedAt | timestamp | | |
| LocksAt | timestamp | | |
| LockedAt | timestamp | Null | |
| EndedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Filtered-unique** `(BroadcasterId)` WHERE `Status IN ('active','locked') AND DeletedAt IS NULL`; **Index** `(BroadcasterId, TwitchPredictionId)`. Purpose: thin mirror of the active prediction; reconciled from the ingested `PredictionBeganEvent`/`PredictionLockedEvent`/`PredictionEndedEvent` (twitch-eventsub). Twitch is system of record.

---

## DOMAIN G — Content: Chat & Commands

### G.1 ChatMessages `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | bigint | PK | |
| TwitchMessageId | string(255) | Index | For reply/dedupe/moderation. |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| StreamId | guid | FK→Streams, Null, Index | Session windowing. |
| AuthorUserId | guid | FK→Users, Index | Internal surrogate. |
| AuthorTwitchUserId | string(50) | Index | **[PII-hash]**. |
| AuthorUsernameSnapshot | string(255) | | **[PII-scrub]**. |
| AuthorDisplayNameSnapshot | string(255) | | **[PII-scrub]**. |
| AuthorColorHex | string(7) | Null | |
| Content | text | | **[PII-scrub]** (or [PII-shred] when at-rest encryption on). |
| Fragments | text | | **[VC:JSON]** emote/mention parse (mentions = PII). |
| Badges | text | | **[VC:JSON]**. |
| MessageType | string(50) | | [VC:enum]. |
| IsCommand | bool | | |
| IsCheer | bool | | |
| BitsAmount | int | Null | |
| IsHighlighted | bool | | |
| ReplyToTwitchMessageId | string(255) | Null, Index | |
| CreatedAt | timestamp | Index | Index for per-user history + erasure scrub. |
| UpdatedAt | timestamp | | |
| DeletedAt | timestamp | Null | Mod-deleted or purge. |

**Unique** `(BroadcasterId, TwitchMessageId)`. **Index** `(BroadcasterId, AuthorUserId, CreatedAt)` (per-user history in mod panel + erasure scrub by user). Purpose: per-tenant chat log, FK to surrogate user; anonymizable.

### G.2 Commands `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(100) | | Trigger keyword (no prefix; prefix is applied per `PrefixMode` at match time). |
| NameNormalized | string(100) | Index | Lowercased `Name`; the unique constraint references it (case-insensitive). |
| PrefixMode | string(20) | | `Default`\|`Custom`\|`None`. [VC:enum]. `Default` = channel `Channels.CommandPrefix`; `Custom` = `CustomPrefix`; `None` = no prefix. Built-ins default to `Default`. |
| CustomPrefix | string(8) | Null | Used only when `PrefixMode=Custom` (e.g. `?`, `+`). Null otherwise. |
| MatchMode | string(20) | | `StartsWith`\|`Exact`\|`Contains`\|`Regex`. [VC:enum]. Default `StartsWith`. (`Regex` matches via `IRegexMatcher` — `RegexOptions.NonBacktracking`, linear-time/ReDoS-safe by construction, no sandbox; commands-pipelines §6.4.) |
| MatchPattern | string(200) | Null | Author regex; required only when `MatchMode=Regex`, null otherwise. Validated + `NonBacktracking`-compiled at save via `IRegexMatcher.ValidateAndCompile` (rejects backreference/lookaround/atomic-group + over-length). |
| Tier | string(20) | Index | `template`\|`pipeline`\|`code`. [VC:enum]. |
| Description | string(500) | Null | |
| Aliases | text | | **[VC:JSON]** `List<string>`. |
| TemplateResponse | string(2000) | Null | T1 single. |
| TemplateResponses | text | Null | **[VC:JSON]** T1 set. |
| ConfigSchemaVersion | int | | App-interpreted-JSON shape version (default 1) for upcasting `TemplateResponses`. |
| PipelineId | guid | FK→Pipelines, Null, Index | T2/T3. |
| MinPermissionLevel | int | Index | Community ladder min. [VC:enum]. |
| CooldownSeconds | int | | |
| UserCooldownSeconds | int | | 0 = off. |
| CooldownPerUser | bool | | |
| IsEnabled | bool | Index | |
| IsPlatform | bool | | |
| UseCount | bigint | | |
| LastUsedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, NameNormalized)`. Purpose: a chat command across all three tiers (template/pipeline/code) — no inline JSON blob.

### G.2a ChannelBuiltinCommands `[soft-delete]` — built-in/seeded command toggles
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| BuiltinKey | string(100) | Index | Stable key of the seeded command (e.g. `followage`, `uptime`, `shoutout`). |
| IsEnabled | bool | Index | Per-channel enable/disable of a built-in (no authored row needed). |
| ConfigSchemaVersion | int | | Default 1; upcast anchor for `OverridesJson`. |
| OverridesJson | text | Null | **[VC:JSON]** optional per-channel overrides (cooldown, min role, response). |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, BuiltinKey)`. Purpose: enable/disable + override state for **seeded/built-in** commands (e.g. `!followage`), distinct from authored `Commands`. A channel with no authored commands still has built-in toggles, so a missing seed never presents as zero commands.

### G.3 CommandCooldownStates
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | bigint | PK | |
| CommandId | guid | FK→Commands, Index | |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| UserId | guid | FK→Users, Null | Null = global per-command; non-null = per-user. |
| LastInvokedAt | timestamp | Index | |
| ExpiresAt | timestamp | Index | TTL sweep. |

**Unique** `(CommandId, UserId)`. Purpose: high-frequency cooldown writes kept off the config row.

### G.4 NamedCounters `[soft-delete]` — persistent cross-command counters
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Key | string(50) | Index | Counter name, e.g. `deaths`. Addressed by `{{count.<name>}}` + `set_counter`/`adjust_counter` actions. |
| Value | bigint | | Current count (signed; `adjust_counter` increments/decrements). |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Key)`. Purpose: author-incrementable, persistent counters that survive across runs and are shared between commands (e.g. `!deaths +1` → `{{count.deaths}}`), distinct from per-run `set_variable` (non-persistent) and the read-only append-only `CommandUsage` count.

### G.5 Quotes `[soft-delete]` — numbered channel quotes
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Number | int | Index | Per-channel monotonic quote number, allocated via `TenantSequences` (Q.3); never reused. |
| Text | string(500) | | The quote body. |
| QuotedDisplayName | string(100) | Null | Who said it. |
| ContextGame | string(100) | Null | Game/category at the time. |
| QuotedAt | timestamp | Null | When said (defaults to creation). |
| CreatedByUserId | guid | FK→Users, Null | Author who added the quote. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Number)`; **Index** `(BroadcasterId, Number)`. Purpose: a numbered, searchable channel quote (owned by `quotes.md`). Surfaced via the `!quote` built-in and the `post_quote` pipeline action.

### G.6 Giveaways `[soft-delete]` — giveaway campaigns
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Title | string(140) | | Campaign title. |
| EntryMode | string(20) | Index | `keyword`\|`active_viewers`. [VC:enum]. |
| Keyword | string(50) | Null | Entry keyword (keyword mode). |
| EntryCost | bigint | Null | Loyalty-points cost; null/0 = free. |
| MaxEntriesPerUser | int | | Default 1. |
| EligibilityJson | text | Null | **[VC:JSON]** opt-in eligibility filters; empty = everyone. |
| WeightingJson | text | Null | **[VC:JSON]** sub-luck ticket weighting; null = 1 ticket each. |
| WinnerCount | int | | Default 1. |
| ExcludeModerators | bool | | Mods excluded from winning when true (broadcaster always excluded). |
| ClaimWindowMinutes | int | Null | Null = no claim window; unclaimed winner auto-forfeits → re-roll. |
| PrizeMode | string(20) | | `announce`\|`currency`\|`pipeline`\|`code_pool`. [VC:enum]. |
| PrizeCurrencyAmount | bigint | Null | Fixed currency prize (currency mode). |
| PrizeFromPot | bool | | Credit the summed entry-cost pot instead of a fixed amount. |
| PrizePipelineId | guid | FK→Pipelines, Null | Run once per winner (pipeline mode). |
| PrizeCodePoolId | guid | FK→GiveawayCodePools, Null | Source pool (code_pool mode). |
| Status | string(20) | Index | `draft`\|`open`\|`closed`\|`drawn`\|`archived`. [VC:enum]. |
| OpenedAt | timestamp | Null | When opened for entries. |
| ClosesAt | timestamp | Null | Scheduled close. |
| DrawnAt | timestamp | Null | When winners drawn. |
| ConfigSchemaVersion | int | | Per-row upcast anchor for the JSON config columns (default 1). |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `PrizePipelineId`→`Pipelines.Id`, `PrizeCodePoolId`→`GiveawayCodePools.Id`. **Index** `(BroadcasterId, Status)`. Purpose: a giveaway campaign (owned by `giveaways.md`).

### G.7 GiveawayEntries `[soft-delete]` — viewer entries
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| GiveawayId | guid | FK→Giveaways, Index | Owning giveaway. |
| ViewerUserId | guid | FK→Users, Index | Entrant (get-or-create User). |
| ViewerTwitchUserId | string(50) | | **[PII-hash]**. |
| TicketCount | int | | Weighted ticket count (D4). |
| EntryCostLedgerEntryId | bigint | Null | Entry-cost debit (when paid). |
| EnteredAt | timestamp | | When entered. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `GiveawayId`→`Giveaways.Id`, `ViewerUserId`→`Users.Id`. **Unique** `(GiveawayId, ViewerUserId)`. Purpose: one entry per viewer per giveaway (owned by `giveaways.md`).

### G.8 GiveawayWinners `[APPEND-ONLY]` — winner history
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| GiveawayId | guid | FK→Giveaways, Index | Owning giveaway. |
| ViewerUserId | guid | FK→Users, Index | Winner (get-or-create User). |
| ViewerTwitchUserId | string(50) | | **[PII-hash]**. |
| DrawnAt | timestamp | | When drawn. |
| Status | string(20) | Index | `drawn`\|`claimed`\|`forfeited`\|`redrawn`. [VC:enum]. |
| IsRedraw | bool | | True if this row replaced a forfeited/absent winner. |
| AssignedCodeId | guid | FK→GiveawayCodes, Null | Assigned code (code_pool mode). |
| FulfillmentLedgerEntryId | bigint | Null | Currency payout ledger entry (currency mode). |
| WhisperDelivered | bool | Null | Code whisper outcome (code_pool mode); null otherwise. |
| CreatedAt | timestamp | | Append-only — no UpdatedAt/DeletedAt. |

**FK** `BroadcasterId`→`Channels.Id`, `GiveawayId`→`Giveaways.Id`, `ViewerUserId`→`Users.Id`, `AssignedCodeId`→`GiveawayCodes.Id`. **Index** `(GiveawayId)`, `(BroadcasterId, DrawnAt)`. Purpose: append-only winner history per draw (owned by `giveaways.md`).

### G.9 GiveawayCodePools `[soft-delete]` — code-key pools
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(100) | | Pool name. |
| Description | string(300) | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`. Purpose: a named pool of single-use prize codes (owned by `giveaways.md`).

### G.10 GiveawayCodes `[soft-delete]` — encrypted prize codes
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| CodePoolId | guid | FK→GiveawayCodePools, Index | Owning pool. |
| CodeCipher | text | | **[PII-shred]** AEAD ciphertext via `IFieldCipher` (D6 — never plaintext at rest or in reads). |
| Label | string(100) | Null | |
| Status | string(20) | Index | `available`\|`assigned`\|`delivered`\|`revoked`. [VC:enum]. |
| AssignedWinnerId | guid | FK→GiveawayWinners, Null | Winner the code was claimed for. |
| AssignedAt | timestamp | Null | When assigned. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `CodePoolId`→`GiveawayCodePools.Id`, `AssignedWinnerId`→`GiveawayWinners.Id`. **Index** `(CodePoolId, Status)`. Purpose: a single-use, secret prize code stored AEAD-encrypted (owned by `giveaways.md`).

### G.11 EngagementConfigs `[soft-delete]` — per-channel engagement-trigger config
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Unique | Tenant; one config per channel. |
| FirstTimeChatterEnabled | bool | | Default false (opt-in, default-deny). |
| ReturningChatterEnabled | bool | | Default false. |
| WatchStreakEnabled | bool | | Default false. |
| StreakMilestonesJson | text | Null | **[VC:JSON]** (`int[]`, e.g. `[5,10,25,50,100]`; empty = every stream). |
| GreetCooldownSeconds | int | | Default 5 — rate-limits greeting bursts. |
| ConfigSchemaVersion | int | | Per-row upcast anchor for the JSON config column (default 1). |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`. **Unique** `BroadcasterId`. Purpose: per-channel engagement-trigger config (owned by `engagement.md`).

### G.12 ViewerEngagementStates `[soft-delete]` — per-viewer engagement detection state
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| ViewerUserId | guid | FK→Users, Index | Viewer (get-or-create User). |
| ViewerTwitchUserId | string(50) | | **[PII-hash]**. |
| FirstChatAt | timestamp | | First-ever message in this channel. |
| LastChatAt | timestamp | | Most recent message. |
| LastSeenStreamSessionId | guid | Null | Stream they last chatted in. |
| LastGreetedStreamSessionId | guid | Null | Greet-dedup (one greet per viewer per stream). |
| ConsecutiveStreams | int | | Self-owned streak counter. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `ViewerUserId`→`Users.Id`. **Unique** `(BroadcasterId, ViewerUserId)`. Purpose: per-viewer engagement detection state (first-chat/streak) (owned by `engagement.md`).

### G.13 CustomDataSources `[soft-delete]` — channel-defined custom data source
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(50) | | The `<name>` in `custom.<name>` (lowercase slug). |
| DisplayName | string(100) | | |
| SourceKind | string(20) | | **[VC:enum]** `push`\|`poll`\|`socket`. |
| PresetKey | string(50) | Null | The `ICustomDataSourcePreset` key (null = hand-rolled). |
| EndpointUrl | string(500) | Null | Poll/socket URL (null for push). |
| AuthSecretCipher | text | Null, **[PII]** | AEAD via `IFieldCipher` (bearer/OAuth token for socket/poll/push auth). |
| FieldMapJson | text | **[VC:JSON]** | `{ "<field>": "<jsonpath>" }`. |
| PollIntervalSeconds | int | Null | Poll only; clamped to a tier-scaled floor. |
| InboundWebhookEndpointId | guid | FK→InboundWebhookEndpoint, Null | Push only — the H.10 endpoint backing this source. |
| IsEnabled | bool | | Default false (opt-in, default-deny). |
| LastReceivedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `InboundWebhookEndpointId`→`InboundWebhookEndpoint.Id`. **Unique** `(BroadcasterId, Name)`. **Index** `BroadcasterId`. Purpose: a channel-defined custom data source (`custom-events.md`) producing normalized `custom.<name>` events; auth secret AEAD; latest value cached (not stored), history in the event journal.

### G.14 ViewerData `[soft-delete]` — writable per-viewer key/value store
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| ViewerUserId | guid | FK→Users, Index | Viewer (get-or-create User). |
| Key | string(50) | | The data key (lowercase slug). |
| Value | text | | String value; numeric ops parse/format as `long`. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**FK** `BroadcasterId`→`Channels.Id`, `ViewerUserId`→`Users.Id`. **Unique** `(BroadcasterId, ViewerUserId, Key)`. **Index** `BroadcasterId`, `ViewerUserId`. Purpose: writable per-viewer key/value store (`per-viewer-data.md`) — the per-viewer analog of `NamedCounter` (G.4); pipeline-set custom data/flags/counters.

---

## DOMAIN H — Pipelines & User-Authored Code

### H.1 Pipelines `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(200) Index`; `Description string(500) Null`; `TriggerKind string(30) Index` (`command`\|`event`\|`timer`\|`manual`\|`webhook` [VC:enum]); `IsEnabled bool Index`; `MaxStepCount int`; `TriggerCount bigint`; `LastTriggeredAt timestamp Null`; `GraphJsonCache text Null` **[VC:JSON]** (cache; rows below are truth); `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: named, normalized action pipeline reusable by commands, event responses, timers.

### H.2 PipelineSteps
`Id guid PK`; `PipelineId guid FK→Pipelines Index`; `BroadcasterId guid FK→Channels Index`; `ParentStepId guid FK→PipelineSteps Null Index` (branch/block nesting; null = top-level step); `Branch string(10) Null` (`then`\|`else` [VC:enum] — which slot a child occupies under an `if` block); `BlockKind string(20) Null` (`if`\|`switch`\|`switch_case`\|`loop`\|`random_branch`\|`random_case` [VC:enum]; null = leaf action step); `BlockConfigJson text Null` **[VC:JSON]** (block params: `if`/`while` condition; switch value/case-match + comparison; loop mode/list-var/count; case weight); `Order int`; `ActionType string(60) Index` (snake_case registry; unknown = save-fail); `ConfigJson text` **[VC:JSON]** (no tenant/credential/url); `ConfigSchemaVersion int` (default 1; per-row upcast anchor for `ConfigJson`); `CodeScriptId guid FK→CodeScripts Null Index` (only when `run_code`); `IsEnabled bool`; `CreatedAt/UpdatedAt`.
**Unique** `(PipelineId, Order)`. **FK** `ParentStepId`→`PipelineSteps.Id`. **Index** `ParentStepId`. Purpose: one action block; `run_code` references an authored script. `Order` is **order-within-parent** and the step set forms a **tree** — block steps (`BlockKind` non-null) own ordered child steps via `ParentStepId`, walked depth-first (owner `pipeline-control-flow.md`).

### H.3 PipelineStepConditions
`Id guid PK`; `PipelineStepId guid FK→PipelineSteps Index`; `BroadcasterId guid FK→Channels Index`; `ConditionType string(40) Index` (`user_role`\|`random`\|`var_compare`\|`cooldown`; unknown = fail-closed [VC:enum]); `Operator string(20) Null` [VC:enum]; `LeftOperand string(500) Null`; `RightOperand string(500) Null`; `Negate bool`; `Order int`; `CreatedAt/UpdatedAt`.
Purpose: typed, queryable, fail-closed step conditions.

### H.4 PipelineExecutions `[APPEND-ONLY]`
`Id bigint PK`; `PipelineId guid FK→Pipelines Index`; `BroadcasterId guid FK→Channels Index`; `TriggeredByUserId guid FK→Users Null Index`; `TriggerKind string(30)`; `Status string(20) Index` (`success`\|`failed`\|`timeout`\|`denied` [VC:enum]); `HostCallCount int`; `DurationMs int`; `ErrorMessage string(1000) Null`; `StepLogsJson text Null` **[VC:JSON]** bounded, PII-excluded, TTL-purged; `StartedAt timestamp Index`; `CompletedAt timestamp Null`.
Purpose: per-run telemetry (debug, DoS accounting, denial audit).

### H.5 CodeScripts `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(100)`; `Description string(500) Null`; `Language string(20)` (`typescript` [VC:enum]); `CurrentVersionId guid FK→CodeScriptVersions Null Index`; `IsEnabled bool Index`; `AuthorUserId guid FK→Users Null Index`; `LastRuntimeError text Null`; `LastRanAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, Name)`. Purpose: named T3 script; active-version pointer enables hot-swap; instance-level last runtime failure/run time for debugging.

### H.6 CodeScriptVersions `[APPEND-ONLY]`
`Id guid PK`; `CodeScriptId guid FK→CodeScripts Index`; `BroadcasterId guid FK→Channels Index`; `Version int`; `SourceCode text`; `CompiledJs text Null`; `CompiledHash string(64) Index`; `ValidationStatus string(20) Index` (`valid`\|`rejected`\|`pending` [VC:enum]); `ValidationErrorsJson text Null` **[VC:JSON]**; `DeclaredCapabilitiesJson text` **[VC:JSON]**; `PublishedAt timestamp Null`; `AuthorUserId guid FK→Users Null`; `CreatedAt`.
**Unique** `(CodeScriptId, Version)`. Purpose: immutable versioned snapshots with validation + declared capabilities.

### H.7 HttpEgressAllowlist `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Fqdn string(253)`; `ApprovedByUserId guid FK→Users Null`; `IsEnabled bool Index`; `MaxResponseBytes int`; `MaxRequestBytes int` (default 8192 — outbound request-body cap; **reject** when exceeded, not truncate); `AllowRequestBody bool` (default false); `AllowQuery bool` (default false — a guest may attach an arbitrary query string to an egress request only when opted in; second-order SSRF reduction); `AllowedMethods string(100)` (CSV of permitted HTTP methods, default `GET`); `PathPrefix string(255) Null` (optional path-prefix restriction, null = any path); `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, Fqdn)`. Purpose: per-tenant owner-approved egress destinations for `http_request`/`bot.http.fetch`/outbound webhooks (SSRF boundary); request-cap columns clamp outbound exfil + scope second-order SSRF (`code-execution-sandbox.md` §7.1, `custom-code.md` §4, `webhooks.md` §1). **Reused unchanged by outbound webhooks** — `OutboundWebhookEndpoints` (H.8) point at an enabled row here for their egress boundary; no webhook-specific column is added (the request-cap/method/path columns already cover the webhook case).

### H.8 OutboundWebhookEndpoints `[soft-delete]` — user/third-party outbound webhooks
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(200) | | Author label. |
| Fqdn | string(253) | | Target host; **must match an enabled `HttpEgressAllowlist` (H.7) row** for this tenant (broker pattern — secret/url live here, SSRF boundary on H.7). |
| HttpEgressAllowlistId | guid | FK→HttpEgressAllowlist, Null, Index | The approved egress row this endpoint pins to. |
| Path | string(255) | Null | Request path (subject to the H.7 row's `PathPrefix`). |
| SubscribedEventTypesJson | text | **[VC:JSON]** `List<string>` | Event types this endpoint receives; `*` = all. |
| BodyTemplate | text | Null | Author template rendered by `ITemplateEngine`; null = canonical JSON envelope. |
| CustomHeadersJson | text | Null, **[VC:JSON]** `Dictionary<string,string>` | Author headers (templated); reserved `webhook-*`/signature headers rejected. |
| SigningSecretCipher | string(512) | **[PII-shred]** | AEAD-wrapped `whsec_` signing secret (AES-256-GCM; AAD binds tenant+endpoint). |
| SigningSecretNonce | string(255) | | GCM nonce for `SigningSecretCipher`. |
| SecondarySigningSecretCipher | string(512) | Null, **[PII-shred]** | Overlap-valid secret during rotation → Standard-Webhooks multi-sig. |
| SecondarySigningSecretNonce | string(255) | Null | GCM nonce for the secondary secret. |
| EncryptionKeyId | guid | FK→CryptoKey, Index | DEK behind the cipher columns (crypto-shred target). |
| IsEnabled | bool | Index | |
| ConsecutiveFailureCount | int | | Reset on any 2xx; trips auto-disable at threshold (default 20). |
| DisabledAt | timestamp | Null | Set when auto-disabled. |
| DisabledReason | string(255) | Null | |
| LastDeliveryAt | timestamp | Null | |
| LastSuccessAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Name)`. Purpose: per-channel outbound webhook endpoints (Standard-Webhooks signed, SSRF-gated via H.7). Owner `webhooks.md` §1.

### H.9 OutboundWebhookDeliveries `[APPEND-ONLY]` — delivery/retry/dead-letter log
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | bigint | PK | Append order. |
| BroadcasterId | guid | FK→Channels, Index | Tenant (denormalized for RLS). |
| EndpointId | guid | FK→OutboundWebhookEndpoints, Index | Owning endpoint. |
| WebhookMessageId | guid | Index | The `webhook-id` we signed + sent (the receiver's dedupe key). |
| JournalEventId | guid | FK→EventJournal.EventId, Null, Index | The event that triggered this send (FK target is Unique). |
| EventType | string(150) | Index | |
| Attempt | int | | 1-based attempt counter. |
| Status | string(20) | Index | `pending`\|`delivered`\|`failed`\|`dead_letter`. [VC:enum]. |
| ResponseCode | int | Null | HTTP status from the receiver. |
| DurationMs | int | Null | |
| NextRetryAt | timestamp | Null, Index | When `Status=failed`; drives the retry-drain scan. |
| Error | string(1000) | Null | Scrubbed transport/HTTP error. |
| CreatedAt | timestamp | Index | |

**Index** `(EndpointId, CreatedAt)`, `(Status, NextRetryAt)` (retry-drain). Purpose: append-only audit of every outbound attempt (retry + dead-letter); idempotency itself is `IdempotencyKey` (O.4, `Scope="webhook:out"`), not a column here. Owner `webhooks.md` §1.

### H.10 InboundWebhookEndpoints `[soft-delete]` — third-party inbound webhooks
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(200) | | Author label. |
| Token | string(64) | Unique, Index | Opaque unguessable per-endpoint URL token (mirrors `Channels.OverlayToken` model; **not PII**). The `/api/v1/webhooks/in/{token}` path segment. |
| AdapterKind | string(20) | Index | `supporter`\|`github`\|`generic`\|`customdata`. [VC:enum]. (`supporter` = the generic supporter webhook adapter; dispatches by `SupporterConnection.SourceKey` — Ko-fi/Patreon/Fourthwall/Shopify — per-provider HMAC verify then `ISupporterIngestService`.) |
| VerificationSecretCipher | string(512) | **[PII-shred]** | AEAD-wrapped per-provider secret/token (AAD binds tenant+endpoint). |
| VerificationSecretNonce | string(255) | | GCM nonce. |
| EncryptionKeyId | guid | FK→CryptoKey, Index | DEK behind the cipher (crypto-shred target). |
| GenericConfigJson | text | Null, **[VC:JSON]** | `GenericInboundConfig` (signature header/signing-string/shared-secret-in-body) — only when `AdapterKind=generic`. |
| TargetPipelineId | guid | FK→Pipelines, Null, Index | Pipeline to run on a verified hit; null = fan out via `IEventResponseService`. |
| TargetEventType | string(100) | Null | Overrides the derived `webhook.<provider>.<kind>` event type. |
| IsEnabled | bool | Index | |
| LastReceivedAt | timestamp | Null | |
| ReceiveCount | bigint | | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `Token`, `(BroadcasterId, Name)`. Purpose: per-channel inbound webhook endpoints (Ko-fi/GitHub/generic), verified per-adapter, deduped via `IdempotencyKey` (O.4), journaled as `EventJournal.Source="webhook"`. Owner `webhooks.md` §1.

### H.11 InstalledBundle `[soft-delete]` — installed import/marketplace bundles
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Name | string(150) | | Bundle display name. |
| Source | string(20) | | `local`\|`marketplace`. [VC:enum]. |
| MarketplaceItemId | string(64) | Null | Null for local ZIPs; the marketplace item id otherwise. |
| Version | string(40) | | Installed bundle version. |
| Author | string(100) | Null | |
| License | string(40) | Null | |
| ManifestJson | text | **[VC:JSON]** | The `BundleManifest`. |
| InstalledEntityIdsJson | text | **[VC:JSON]** | `{ type → Guid[] }` — created entity ids (for update/uninstall). |
| InstalledByUserId | guid | FK→Users, Index | Actor who installed. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**PK** `Id`. **FK** `BroadcasterId`→`Channels.Id`, `InstalledByUserId`→`Users.Id`. **Unique** `(BroadcasterId, Source, MarketplaceItemId)`. **Index** `BroadcasterId`. Purpose: tracks an installed import/marketplace bundle (`marketplace.md`) for update/uninstall; the marketplace catalog itself lives in the separate NoMercy-hosted marketplace service.

---

## DOMAIN I — Content: Timers & Event Responses

### I.1 Timers `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(100) Index`; `Messages text` **[VC:JSON]**; `ConfigSchemaVersion int` (default 1; upcast anchor for `Messages`); `PipelineId guid FK→Pipelines Null Index`; `IntervalMinutes int`; `MinChatActivity int`; `IsEnabled bool Index`; `LastFiredAt timestamp Null`; `NextMessageIndex int`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: scheduled rotating chat messages (or pipeline triggers) with activity gating.

### I.2 EventResponses `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `EventType string(100) Index`; `ResponseType string(50)` (`chat_message`\|`overlay`\|`pipeline`\|`none` [VC:enum]); `Message string(2000) Null`; `PipelineId guid FK→Pipelines Null Index`; `MetadataJson text` **[VC:JSON]** `Dictionary<string,string>`; `ConfigSchemaVersion int` (default 1; upcast anchor for `MetadataJson`); `IsEnabled bool Index`; `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, EventType)`. Purpose: per-event bot reaction; pipeline responses reference normalized `Pipelines`.

---

## DOMAIN J — Moderation

### J.1 ModerationQueueItems `[soft-delete]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `Source string(20) Index` (`automod`\|`viewer_report`\|`bot_flag` [VC:enum]); `Status string(20) Index` (`pending`\|`approved`\|`denied`\|`actioned`\|`expired` [VC:enum]); `TargetUserId guid FK→Users Index`; `TargetTwitchUserId string(50) Index` **[PII-hash]**; `TargetUsernameSnapshot string(255) Null` **[PII-scrub]**; `ChatMessageId bigint FK→ChatMessages Null Index`; `MessageContentSnapshot text Null` **[PII-scrub]**; `ReportedByUserId guid FK→Users Null Index`; `Reason string(500) Null`; `AutoModCategory string(50) Null`; `ResolvedByUserId guid FK→Users Null Index`; `ResolvedAt timestamp Null Index`; `ResolutionAction string(20) Null` [VC:enum]; `ExpiresAt timestamp Null Index`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: unified mod queue (AutoMod holds + reports + bot flags) with inline resolution.

### J.2 ModerationActions `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `ActionType string(20) Index` (`ban`\|`unban`\|`timeout`\|`untimeout`\|`delete_message`\|`warn`\|`nuke` [VC:enum]); `TargetUserId guid FK→Users Index`; `TargetTwitchUserId string(50) Index` **[PII-hash]**; `TargetUsernameSnapshot string(255) Null` **[PII-scrub]**; `ActorUserId guid FK→Users Index`; `ActorKind string(20)` (`human`\|`bot`\|`automod` [VC:enum]); `Reason string(500) Null` **[PII-scrub]**; `DurationSeconds int Null`; `ChatMessageId bigint FK→ChatMessages Null Index`; `QueueItemId bigint FK→ModerationQueueItems Null Index`; `IsReverted bool Index`; `RevertedByActionId bigint FK→ModerationActions Null`; `Origin string(20)` (`local`\|`shared_chat`\|`network_nuke`\|`federation` [VC:enum]); `OriginChannelId guid FK→Channels Null`; `NetworkNukeBatchId guid FK→NetworkNukeBatches Null Index` (fan-out grouping for one-unit un-nuke); `TwitchActionId string(100) Null`; `CreatedAt Index`.
**Index** `(BroadcasterId, TargetUserId)` (erasure scrub of snapshot), `(BroadcasterId, CreatedAt)` (per-tenant audit timeline). Purpose: authoritative append-only mod-action audit (local + shared-chat + network-nuke) with revert linkage.

### J.2a NetworkNukeBatches `[soft-delete]` — nuke fan-out grouping
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). Referenced by `ModerationActions.NetworkNukeBatchId`. |
| OriginBroadcasterId | guid | FK→Channels, Index | Channel that initiated the nuke. |
| InitiatedByUserId | guid | FK→Users, Null, Index | Actor. |
| MatchTerm | string(500) | Null | **[PII-scrub]** term/pattern the nuke targeted. |
| TargetUserId | guid | FK→Users, Null, Index | Internal surrogate of the nuked viewer (when single-subject). |
| TargetTwitchUserId | string(50) | Null, Index | **[PII-hash]**. |
| ChannelCount | int | | Number of channels the nuke fanned out to. |
| Status | string(20) | Index | `active`\|`reverted`\|`partial` [VC:enum]. |
| RevertedByUserId | guid | FK→Users, Null | Actor of the un-nuke. |
| RevertedAt | timestamp | Null | |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Index** `(OriginBroadcasterId, CreatedAt)`. Purpose: the set of channels one network-nuke hit, so an "un-nuke" reverses every fan-out `ModerationActions` row as one unit. A per-channel action row alone can't enumerate the fan-out; the batch is the grouping key.

### J.3 UserNotes `[soft-delete]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `SubjectUserId guid FK→Users Index`; `SubjectTwitchUserId string(50) Index` **[PII-hash]**; `AuthorUserId guid FK→Users Null Index`; `Content string(2000)` **[PII-scrub]**; `Pinned bool`; `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, SubjectUserId)`. Purpose: shared mod notes for the per-user context panel.

### J.4 UserModerationHistory (projection)
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `SubjectUserId guid FK→Users Index`; `SubjectTwitchUserId string(50) Index` **[PII-hash]**; `TimeoutCount int`; `BanCount int`; `WarningCount int`; `MessagesDeletedCount int`; `LastActionAt timestamp Null Index`; `LastActionType string(20) Null` [VC:enum]; `FirstSeenAt timestamp Null`; `UpdatedAt`.
**Index** `(BroadcasterId, SubjectUserId)`. Purpose: per-user action rollup for the mod panel; rebuildable from `ModerationActions`.

### J.5 UserTrustScores
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `SubjectUserId guid FK→Users Index`; `SubjectTwitchUserId string(50) Index` **[PII-hash]**; `TrustScore decimal(8,4) Index`; `HeatScore decimal(8,4) Index`; `LastHeatEventAt timestamp Null`; `ComputedAt timestamp Index`; `UpdatedAt`.
**Unique** `(BroadcasterId, SubjectUserId)`. Purpose: per-channel trust/heat driving auto-mod thresholds; rebuildable.

### J.6 ChatFilters `[soft-delete]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `FilterType string(20) Index` (`regex`\|`blocklist`\|`link_policy` [VC:enum]); `Name string(100)`; `Pattern string(2000) Null`; `Terms text Null` **[VC:JSON]**; `LinkPolicyJson text Null` **[VC:JSON]**; `Action string(20)` (`delete`\|`timeout`\|`hold`\|`flag`\|`escalate` [VC:enum]; `escalate` defers the action to the J.10 escalation ladder); `TimeoutSeconds int Null`; `ExemptMinRoleLevel int` [VC:enum]; `IsEnabled bool Index`; `IsCaseSensitive bool`; `MatchCount bigint`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: per-channel opt-in filters (regex/blocklist/link) with action + role exemptions.

### J.7 AutoModConfigs
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique** Index`; `IsEnabled bool`; `OverallLevel int`; `CategoryLevelsJson text` **[VC:JSON]**; `HeldMessageTimeoutSeconds int`; `BlockHyperlinks bool`; `RequireVerifiedAccount bool`; `RequireVerifiedEmail bool`; `AutoTimeoutOnHeat bool`; `HeatTimeoutThreshold decimal(8,4) Null`; `BlockedTermsSyncedAt timestamp Null`; `ShieldModeActive bool`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId)`. Purpose: per-channel AutoMod config (Twitch levels + heat-driven auto-actions + hold TTL). `ShieldModeActive` denormalizes Twitch's live Shield Mode toggle (Twitch is system of record; relayed via `IChatControlService`, moderation §3.9).

### J.8 ViewerReports `[soft-delete]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `QueueItemId bigint FK→ModerationQueueItems Null Index`; `ReportedUserId guid FK→Users Index`; `ReportedTwitchUserId string(50) Index` **[PII-hash]**; `ReporterUserId guid FK→Users Null Index`; `Reason string(500)` **[PII-scrub]**; `Status string(20) Index` (`open`\|`triaged`\|`dismissed`\|`escalated` [VC:enum]); `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: viewer reports feeding the queue + legitimate-individual evidence packet (not mass-report). Evidence messages are the `ViewerReportEvidence` join table (J.8a), **not** an inline `List<long>` blob — so each evidence link FK-cascades on chat-message purge/erasure and is queryable.

### J.8a ViewerReportEvidence — report→message join (was `EvidenceMessageIds` blob)
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant (denormalized for RLS). |
| ViewerReportId | bigint | FK→ViewerReports, Index | Owning report. |
| ChatMessageId | bigint | FK→ChatMessages, Index | Cited evidence message (real FK → cascades on purge/erasure). |
| CreatedAt | timestamp | | |

**Unique** `(ViewerReportId, ChatMessageId)`. Purpose: replaces `ViewerReports.EvidenceMessageIds` (`List<long>` in JSON) with a first-class join table — FK-enforced, indexable, joinable, and erasure-cascading. Was a set of FKs hidden in a blob.

### J.9 SharedBanSettings
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique**`; `AcceptSharedChatBans bool`; `ShareOutgoingBans bool`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId)`. Purpose: per-channel opt-in shared-chat ban propagation toggles (default-deny, super-mod gated). The trust-list is the `SharedBanTrustedChannels` join table (J.9a), **not** an inline `List<guid>` blob. Complements `ChannelFederationOptIns` (D.3) for the cross-instance leg.

### J.9a SharedBanTrustedChannels — trust-list join (was `TrustedChannelsJson` blob)
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Trusting tenant. |
| TrustedChannelId | guid | FK→Channels, Index | The trusted channel (real FK → cascades on channel erasure). |
| AddedByUserId | guid | FK→Users, Null | Audit. |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(BroadcasterId, TrustedChannelId)`. Purpose: replaces `SharedBanSettings.TrustedChannelsJson` (`List<guid>` of FKs in a blob) with a first-class join table — FK-enforced, indexable, joinable, and cascade-on-erasure. A trusted-channel relationship is a query-driven entity, not a blob.

### J.10 ModerationEscalationPolicies `[soft-delete]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, **Unique**, Index | Tenant; one policy per channel. |
| IsEnabled | bool | | Off by default; opt-in escalation ladder. |
| LadderJson | text | | **[VC:JSON]** `List<EscalationLadderStep>` — offense-count → action (`warn`\|`timeout`\|`ban`) + optional timeout seconds. Null/empty seeds the safety-baseline default (1→warn, 2→60s, 3→600s, 4→3600s, 5→86400s, 6+→ban). |
| OffenseWindowHours | int | | Decaying-window length; offenses older than this reset the tally. Default 168 (7 days). |
| CountAutoModViolations | bool | | Whether native Twitch AutoMod violations also tick the ladder's offense counter. Default false (ladder counts only `Action=Escalate` filter hits). |
| ConfigSchemaVersion | int | | Default 1; upcast anchor for `LadderJson`. |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId)`. Purpose: per-channel auto-mod escalation-ladder config — the **explicit discrete** escalation path (offense-count → action), complementary to the **continuous** heat-driven path (`UserTrustScores.HeatScore` J.5 + `AutoModConfigs.AutoTimeoutOnHeat`/`HeatTimeoutThreshold` J.7). A `ChatFilter` (J.6) with `Action=escalate` defers to this ladder (owner `moderation.md`).

### J.11 ModerationEscalationStates
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| SubjectUserId | guid | FK→Users, Index | The escalating viewer. |
| SubjectTwitchUserId | string(50) | Index | **[PII-hash]**. |
| OffenseCount | int | | Running count within the current window; clamps to the highest ladder step. |
| WindowStartedAt | timestamp | | Start of the current decaying window; reset when `OffenseWindowHours` elapses. |
| LastOffenseAt | timestamp | | Most recent offense stamp. |
| CreatedAt/UpdatedAt | timestamp | | Mutable tally (no soft-delete; cleared by the forgiveness reset). |

**Unique** `(BroadcasterId, SubjectUserId)`. Purpose: per-subject offense tally driving the J.10 ladder; a mutable counter (not append-only) — the forgiveness reset clears it (owner `moderation.md`).

### J.12 ChannelModerationStanding
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Provider string(20)` (`twitch`\|`youtube`\|`kick` [VC:enum]); `UserId string(64)` — the platform user id, stored **RAW** (deliberate: this is an operational enforcement row equality-matched against live inbound chat ids on the hot path, same posture as `ChatPollVote.VoterUserId` and the RedemptionTimer ids — **not** [PII-hash] like the Domain-J history tables; the operator-facing panel also needs the plain id); `Standing string(20)` (`muted`\|`shadowbanned`\|`blacklisted` [VC:enum]; an absent row means normal — no stored `none`); `Reason string(500) Null`; `CreatedByUserId guid FK→Users Null`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, Provider, UserId)`. **Index** `(BroadcasterId, Standing)`. Purpose: the negative bot-side moderation axis (graduated ignore tiers) — owner `moderation.md` §1 J.12 + §9 decision 3.

---

## DOMAIN K — Economy

### K.1 CurrencyConfig `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique**`; `CurrencyName string(50)`; `CurrencyNamePlural string(50) Null`; `IconUrl string(2048) Null`; `IsEnabled bool`; `StartingBalance bigint`; `MaxBalance bigint Null`; `DecimalPlaces int`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId)`. Purpose: per-channel currency definition.

### K.1a EarningRules `[soft-delete]` — per-source earn rate + cap
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Tenant. |
| Source | string(30) | Index | `watch_time`\|`chat`\|`follow`\|`sub`\|`bits`\|`raid`\|`redemption`. [VC:enum]. |
| IsEnabled | bool | Index | Per-source on/off. |
| Rate | bigint | | Amount earned per unit (per-minute / per-message / per-event / per-100-bits, by `Source`). |
| UnitWindowSeconds | int | Null | Accrual window for rate sources (e.g. watch-time per minute). |
| PerWindowCap | bigint | Null | Max earned per window (anti-farm). |
| PerStreamCap | bigint | Null | Max earned per stream from this source. |
| MinRoleLevel | int | Null | Optional community-level gate. [VC:enum]. |
| ConfigSchemaVersion | int | | Default 1; upcast anchor for `BonusConfigJson`. |
| BonusConfigJson | text | Null | **[VC:JSON]** source-specific bonus rules (sub-tier multipliers, raid-size tiers). |
| CreatedAt/UpdatedAt/DeletedAt | timestamp | DeletedAt Null | |

**Unique** `(BroadcasterId, Source)`. Purpose: per-source (watch-time / chat / follow / sub / bits / raid / redemption) earn rate + caps. `CurrencyConfig` only holds name/start-balance — earning was previously undefined data; this table makes it first-class and queryable.

### K.2 CurrencyAccounts `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `ViewerUserId guid FK→Users Index`; `ViewerTwitchUserId string(50) Index` **[PII-hash]**; `Balance bigint` (projection of ledger); `LifetimeEarned bigint`; `LifetimeSpent bigint`; `IsFrozen bool`; `LastActivityAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, ViewerUserId)`. Purpose: viewer's per-channel wallet; balance folds over the ledger.

### K.3 CurrencyLedgerEntries `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `TenantPosition bigint Index` (per-tenant monotonic; app-assigned under the per-tenant lock via `TenantSequences`, NOT DB auto-increment — see §1.4); `AccountId guid FK→CurrencyAccounts Index`; `ViewerUserId guid FK→Users Index` (denormalized); `ViewerTwitchUserId string(50)` **[PII-hash]**; `Amount bigint` (signed); `BalanceAfter bigint`; `EntryType string(30) Index` (earn_*/spend_*/jar_*/admin_adjust/transfer [VC:enum]); `SourceType string(30) Null` [VC:enum]; `SourceId guid Null`; `RelatedEntryId bigint FK→CurrencyLedgerEntries Null`; `EventId guid FK→EventJournal.EventId Null Index` (enforced FK; `EventJournal.EventId` is Unique → valid target); `Reason string(255) Null` **[PII-scrub]**; `ActorUserId guid FK→Users Null` **[PII via id]**; `CreatedAt Index`.
**Unique** `(BroadcasterId, TenantPosition)` (per-tenant ordering guarantee). **FK** `EventId`→`EventJournal.EventId`. **Index** `(BroadcasterId, AccountId, Id)` (balance fold by account without scan), `(BroadcasterId, ViewerUserId)` (erasure scrub). Purpose: immutable event-sourced currency journal — every balance is a fold; corrections are reversing entries.

### K.4 SavingsJars `[soft-delete, CROSS-TENANT]`
`Id guid PK`; `OwnerBroadcasterId guid FK→Channels Index`; `Name string(100)`; `Description string(500) Null`; `GoalAmount bigint Null`; `Balance bigint`; `IconUrl string(2048) Null`; `IsOpen bool`; `MaxWithdrawalPerChannel bigint Null`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: pooled cross-channel account; RLS is membership-based (see K.5), not single-tenant.

### K.5 SavingsJarMemberships `[soft-delete]`
`Id guid PK`; `JarId guid FK→SavingsJars Index`; `MemberBroadcasterId guid FK→Channels Index`; `Role string(20)` (`owner`\|`partner`\|`viewer` [VC:enum]); `Status string(20)` (`pending`\|`accepted`\|`revoked` [VC:enum]); `ContributionCapPerStream bigint Null`; `WithdrawalCap bigint Null`; `InvitedByBroadcasterId guid Null`; `AcceptedAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(JarId, MemberBroadcasterId)`. Purpose: jar membership + federated trust status + per-channel caps. The membership predicate is the cross-tenant RLS guard.

### K.6 JarContributions `[APPEND-ONLY]`
`Id bigint PK`; `JarId guid FK→SavingsJars Index`; `SourceBroadcasterId guid FK→Channels Index`; `ContributorAccountId guid FK→CurrencyAccounts Null`; `ContributorUserId guid FK→Users Null` **[PII via id]**; `Amount bigint` (signed); `MovementType string(20) Index` (`contribute`\|`withdraw` [VC:enum]); `LedgerEntryId bigint FK→CurrencyLedgerEntries Null`; `ActorUserId guid FK→Users Null`; `CreatedAt Index`.
Purpose: immutable audited jar movement log with federation-enforced source channel + actor.

### K.7 GameConfigs `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GameType string(30) Index` (`slots`/`duel`/`heist`/`wager`/`coinflip`/`roulette`/`trivia`); `Category string(20)` (`minigame`\|`gambling`); `IsEnabled bool`; `Requires18Plus bool` (**default `false`**); `MinBet bigint Null`; `MaxBet bigint Null`; `HouseEdgePercent decimal(5,2) Null`; `WinChancePercent decimal(5,2) Null`; `PayoutMultiplier decimal(8,2) Null`; `CooldownSeconds int`; `MaxPlaysPerStream int Null`; `ConfigJson text Null` **[VC:JSON]**; `Permission string(20)` [VC:enum]; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, GameType)`. Purpose: per-channel fun-money game config with limits, odds, anti-abuse caps. The bet currency is non-purchasable, non-cashable loyalty currency, so this is **not** regulated gambling; `Requires18Plus` is an **optional, off-by-default (`false`)** streamer toggle (community vibe / advertiser-friendliness), **not** a compliance/KYC requirement. When `false`, plays run with no age check (see `economy.md` §3.5).

### K.8 ViewerAgeConsents `[soft-delete]`
> **Consolidated with GDPR `ConsentRecord` (Domain O).** This is the economy-facing view; the authoritative consent row lives in `ConsentRecords` with `ConsentType=age_18_gambling`. Kept as a thin 1:1 cache for fast gambling-gate checks.

`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `ViewerUserId guid FK→Users Index`; `ViewerTwitchUserId string(50) Index` **[PII-hash]**; `ConsentRecordId guid` (**built as non-null**: an inference stores `Guid.Empty` because it has no consent-ledger row; making it `Null` + FK→`ConsentRecords` is tracked as **S-AGECONSENT-NULLABLE**); `Granted bool`; `ConfirmedAt timestamp`; `RevokedAt timestamp Null`; `ConfirmationMethod string(30)` (`self_confirm`\|`inferred_account_age`\|`inferred_twitch_personnel` [VC:enum]); `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, ViewerUserId)` — non-unique; one row per pair is enforced in `IAgeConsentService`. Purpose: lightweight per-channel cache for the **optional, off-by-default** fun-money 18+ toggle (engages only when a streamer sets `GameConfigs.Requires18Plus=true`; see `economy.md` §3.5/§3.6) — a "remember this viewer is 18+ in this channel" record, NOT a special-category consent store. Age/18+ status is **regular personal data**, not Art. 9 special-category (that treatment is for pronouns, separate). Carries BOTH self-confirmation (`ConfirmationMethod=self_confirm`, backed by a `ConsentRecords` row) AND provable-adult **inferences** (`inferred_account_age`, `inferred_twitch_personnel`; `ConsentRecordId=Guid.Empty`). **Not built:** `LawfulBasis`, `InferredAccountCreatedAt`, `InferredFromStatus`, `StatusVerifiedAt` — the gate reads `Users.AccountCreatedAt` (A.1; Twitch `created_at`, set once from Helix Get Users) and `Users.Type` live instead of snapshotting them on the cache row. An inference is **never** materialized as a `ConsentRecords(age_18_gambling,granted,consent)` row — the consent ledger keeps meaning strictly "the human affirmatively self-confirmed". The account-age inference is monotonic (immutable `created_at`, no TTL) with a threshold of **7 years**, a code constant (`AgeConsentService.Age18AccountYears`; ≥5y is the proven floor since Twitch min signup age is 13) — not configurable through `AppSetting`. The personnel inference (`staff`\|`admin`\|`global_mod`) is revocable and re-checked live on every gate call, never short-circuited from the cache. Affiliate/Partner/broadcaster are excluded as adulthood signals (Twitch permits 13–17 minors to hold them). The gate fails closed on an unknown user, `AccountCreatedAt` or `type`. See `economy.md` §3.6.

### K.9 GamePlays `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `GameConfigId guid FK→GameConfigs Index`; `GameSessionId guid FK→GameSessions Null Index` (null for instant `PlayAsync` games; set for every live-game award row — see K.9a); `PlayerAccountId guid FK→CurrencyAccounts Index`; `PlayerUserId guid FK→Users Index` **[PII via id]**; `BetAmount bigint`; `Outcome string(20) Index` (`win`\|`lose`\|`push`\|`jackpot` [VC:enum]); `PayoutAmount bigint`; `NetResult bigint`; `ResultJson text Null` **[VC:JSON]**; `BetLedgerEntryId bigint FK→CurrencyLedgerEntries Null`; `PayoutLedgerEntryId bigint FK→CurrencyLedgerEntries Null`; `CreatedAt Index`.
**Index** `(BroadcasterId, PlayerUserId)` (erasure scrub), `(BroadcasterId, CreatedAt)` (per-tenant time range), `(GameSessionId)` (session-history reads on the new FK). Purpose: per-play record for leaderboards, anti-abuse, ledger correlation.

### K.9a GameSessions `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GameConfigId guid FK→GameConfigs Index`; `GameType string(30) Index`; `Status string(20) Index` (`lobby`\|`running`\|`resolving`\|`settled`\|`cancelled` [VC:enum]); `StartedByUserId guid Null`; `StartedAt timestamp`; `JoinClosesAt timestamp Null`; `ResolvedAt timestamp Null`; `ParticipantCount int`; `StateJson text Null` **[VC:JSON]** (engine/game state snapshot — overlay frame + crash recovery); `OutcomeJson text Null` **[VC:JSON]** (resolved summary); `CancelReason string(60) Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, Status, CreatedAt)`. **Note:** at most one non-terminal (`lobby`/`running`/`resolving`) row per `BroadcasterId` — **service-enforced, NOT a DB unique constraint** (terminal rows accumulate). Purpose: a stateful interactive overlay-game round (owned by `live-games.md`). Instant economy games (GamePlay via `IGameService.PlayAsync`) do not create sessions.

### K.10 CatalogItems `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(100)`; `NameNormalized string(100) Index` (lowercased `Name`; unique constraint references it); `Description string(500) Null`; `SinkType string(30) Index` (`custom_reward`/`sr_priority`/`sr_skip`/`tts`/`alert`/`fun_trigger`/`game_entry`/`role_perk`); `Cost bigint`; `IconUrl string(2048) Null`; `IsEnabled bool`; `Permission string(20)` [VC:enum]; `PipelineId guid FK→Pipelines Null Index` (normalized, not inline JSON); `CooldownSeconds int`; `CooldownPerUser bool`; `StockLimit int Null`; `StockRemaining int Null`; `MaxPerViewerPerStream int Null`; `SortOrder int`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, NameNormalized)`. Purpose: broadcaster spend catalog (every currency sink as data).

### K.11 CatalogPurchases `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `CatalogItemId guid FK→CatalogItems Index`; `BuyerAccountId guid FK→CurrencyAccounts Index`; `BuyerUserId guid FK→Users Index` **[PII via id]**; `CostPaid bigint`; `ItemNameSnapshot string(100)`; `Status string(20) Index` (`completed`\|`pending`\|`refunded`\|`failed` [VC:enum]); `LedgerEntryId bigint FK→CurrencyLedgerEntries Null`; `InputArgs string(500) Null` **[PII-scrub]**; `CreatedAt Index`.
**Index** `(BroadcasterId, BuyerUserId)` (erasure scrub), `(BroadcasterId, CreatedAt)` (per-tenant time range). Purpose: immutable redemption record with price/name snapshot.

---

## DOMAIN L — Engagement: Leaderboards & Song Requests

### L.1 LeaderboardConfigs `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Null Index`; `JarId guid FK→SavingsJars Null Index`; `Metric string(30) Index` (balance/lifetime_earned/watchtime/messages/gamble_net/streak/bits/sr_count); `Scope string(20)` (`channel`\|`jar`); `Period string(20)` (all_time/monthly/weekly/daily/current_stream); `IsPublic bool`; `TopN int`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: defines a ranking view (metric/period/scope/visibility).

### L.2 LeaderboardOptOuts
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `ViewerUserId guid FK→Users Index`; `ViewerTwitchUserId string(50) Index` **[PII-hash]**; `OptedOutAt timestamp`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, ViewerUserId)`. Purpose: GDPR leaderboard opt-out.

### L.3 LeaderboardSnapshots `[APPEND-ONLY]`
`Id bigint PK`; `LeaderboardConfigId guid FK→LeaderboardConfigs Index`; `BroadcasterId guid FK→Channels Null Index`; `PeriodKey string(20) Index`; `Rank int`; `SubjectAccountId guid FK→CurrencyAccounts Null`; `SubjectUserId guid FK→Users Null`; `SubjectTwitchUserId string(50)` **[PII-hash]**; `DisplayNameSnapshot string(255)` **[PII-scrub]**; `Value bigint`; `CapturedAt timestamp Index`.
**Index** `(BroadcasterId, SubjectUserId)` (erasure scrub of snapshot). Purpose: frozen historical standings per closed period; anonymizable while preserving ranks.

### L.4 SongRequestQueues
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique**`; `IsOpen bool`; `IsPaused bool`; `MaxQueueLength int`; `AllowExplicit bool`; `MinYouTubeTrustScore decimal(8,4) Null`; `TrustScoringConfig text Null` **[VC:JSON]** (advanced per-channel buff/debuff tuning for the §3.9 Bamo trust algorithm — the metric base [weights/decays] is FIXED and NOT stored here; this blob holds only the modifier toggles + magnitudes, each defaulting to Bamo's current constant so the default reproduces today's behavior exactly: `ReputationBoostEnabled`=true/`ReputationBoostMinRequests`=10, `FollowPenaltyEnabled`=true/`FollowPenaltyMultiplier`=0.75/`FollowPenaltyMinDays`=1, `YouTubeQualityPenaltyEnabled`=true/`YouTubeQualityMultiplier`=0.75/`MinChannelVideoCount`=5/`MinChannelTotalViews`=5000/`MinChannelSubscribers`=25/`MinChannelAgeMonths`=1, `SkipPenaltyEnabled`=true/`SkipPenalty`=5, `TimeoutPenaltyEnabled`=true/`TimeoutPenalty`=10, `BanPenaltyEnabled`=true/`BanPenalty`=30; validation: multipliers ∈ (0,1], penalties/thresholds ≥ 0; null = all defaults; rides `music:config:write`, mirrors the `PendingLimits` JSON precedent); `SubscriberOnly bool`; `MinStandingToRequest string(20)` (`everyone`\|`subscriber`\|`vip`\|`moderator` [VC:enum]; default `everyone`); `EnabledProviders text Null` **[VC:JSON]** `List<string>` (`["spotify","youtube"]` — which providers accept requests; one or both); `ProviderPriority text Null` **[VC:JSON]** `["spotify","youtube"]` (preferred provider for ambiguous/bare-search requests + the cross-resolve target); `CrossResolveForeignLinks bool` (default true); `PendingLimits text Null` **[VC:JSON]** `Dictionary<string,int?>` (per-standing concurrent-pending cap; keys `everyone`/`subscriber_t1`/`subscriber_t2`/`subscriber_t3`/`vip`/`moderator`/`broadcaster`; `null` value = unlimited; defaults 2/4/4/4/10/null/null); `PaidPendingLimit int Null` (separate channel-point-lane cap; null = off); `PaidExtraSlotEnabled bool` (default false); `QueueJumpEnabled bool` (default false); `PerStreamLimit int Null` (lifetime-in-stream per-user cap; null = off); `MaxDurationFreeSeconds int` (default 360); `MaxDurationPaidSeconds int` (default 600); `StripYouTubeAds bool` (default true); `AutoBumpFirstSong bool` (default false — each requester's first song of the stream is placed in the auto-bump band, above the regular fair queue, below every explicit bump); `RaffleEnabled bool` (default false); `RaffleEntryCost int` (default 0 — channel-point cost per ticket; debited via `CatalogPurchases`); `RaffleTicketsPerUser int` (default 1 — fairness cap, not pay-to-win); `RaffleWinnerCount int` (default 1); `RaffleIntervalMinutes int Null` (null = manual-only `!raffle`; value = auto-run cadence); `SpotifyLockedDeviceId string(255) Null`; `SpotifyLockedDeviceName string(255) Null`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId)`. Purpose: per-channel SR config/state — single interleaved fair queue both providers feed. `MaxPerUser` **removed** — superseded by the per-standing `PendingLimits` (concurrent unplayed items the requester owns) + `PaidPendingLimit`/`PerStreamLimit`. `SpotifyLockedDevice*` remember the streamer's preferred Spotify device across sessions (a fully-closed Spotify reports no devices, so the name backs the connection nudge in `music-sr.md` §3.x).

### L.5 SongRequestItems `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `QueueId guid FK→SongRequestQueues Index`; `Provider string(20)` (`spotify`\|`youtube` [VC:enum]); `ProviderTrackId string(255) Index`; `Title string(500) Null`; `Artist string(500) Null`; `DurationSeconds int Null`; `ThumbnailUrl string(2048) Null`; `RequestedByUserId guid FK→Users Index`; `RequestedByTwitchUserId string(50) Index` **[PII-hash]**; `RequestedByDisplayNameSnapshot string(255) Null` **[PII-scrub]**; `Position int Index`; `Status string(20) Index` (`queued`\|`playing`\|`waiting`\|`retrying`\|`played`\|`skipped`\|`rejected` [VC:enum]); `RejectionReason string(100) Null`; `RetryCount int` (default 0); `FailureReason string(100) Null`; `NextRetryAt timestamp Null`; `PriorityBand string(20) Index` (`bump`\|`auto_bump`\|`normal` [VC:enum]; default `normal`) — the three-band ordering band (`Position` orders within a band; bands stack bump→auto_bump→normal, §3.8); `BumpSource string(20) Null` (`raffle`\|`command`\|`redeem` [VC:enum]; null unless `PriorityBand=bump`) — how the item reached the bump band, for display/analytics; `CatalogPurchaseId bigint FK→CatalogPurchases Null` (paid priority / extra-slot / raffle entry); `RequestedAt timestamp`; `PlayedAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: each queued track with requester attribution + lifecycle. `waiting` = provider/environment unavailable (Spotify not open / no device) — indefinite, skipped by the playable-head rule, never auto-removed, no retry consumed; `retrying` = per-item transient error on a healthy provider — bounded exponential backoff (`RetryCount`/`NextRetryAt`, ~3 attempts) before removal. (Single canonical SR item — resolves the Economy `SongRequestHistory` / Integrations `SongRequestItem` overlap; history = this table filtered by terminal `Status`.)

### L.6 SongRequestTrustScores
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `RequesterUserId guid FK→Users Index`; `RequesterTwitchUserId string(50) Index` **[PII-hash]**; `Score decimal(8,4)`; `TotalRequests int`; `PlayedCount int`; `SkippedCount int`; `RejectedCount int`; `IsBlocked bool Index`; `LastRequestAt timestamp Null`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, RequesterUserId)`. Purpose: per-requester trust to gate/prioritize; rebuildable from history.

### L.7 SongRequestRaffles `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `QueueId guid FK→SongRequestQueues Index`; `Status string(20) Index` (`open`\|`drawn`\|`cancelled` [VC:enum]; default `open`); `EntryCostSnapshot int`; `TicketsPerUserSnapshot int`; `WinnerCountSnapshot int`; `Trigger string(20)` (`manual`\|`auto` [VC:enum]); `OpenedAt timestamp`; `DrawnAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId) WHERE Status='open'` (one open raffle per channel; partial index). Purpose: a single song-bump raffle round per channel — winners' songs move into the bump band (L.5 `PriorityBand=bump`, `BumpSource=raffle`); the `*Snapshot` columns freeze the L.4 config at open so an in-flight raffle is unaffected by later config edits.

### L.8 SongRequestRaffleEntries `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `RaffleId guid FK→SongRequestRaffles Index`; `EntrantUserId guid FK→Users Index`; `EntrantTwitchUserId string(50) Index` **[PII-hash]**; `EntrantDisplayNameSnapshot string(255) Null` **[PII-scrub]**; `TicketCount int` (default 1; ≤ `SongRequestRaffles.TicketsPerUserSnapshot`); `CatalogPurchaseId bigint FK→CatalogPurchases Null` (the channel-point debit, when `EntryCostSnapshot > 0`; mirrors L.5); `IsWinner bool Index` (default false; set on draw); `CreatedAt Index`.
**Unique** `(RaffleId, EntrantUserId)`; **Index** `(BroadcasterId, EntrantUserId)` (erasure scrub). Purpose: one entry per (raffle, user) carrying the ticket count + the channel-point purchase link; winners flagged at draw.

### L.9 SongRequestBumpTokens
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `UserId guid FK→Users Index`; `UserTwitchUserId string(50) Index` **[PII-hash]**; `TokenCount int` (default 0); `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, UserId)`. Purpose: per-channel per-user bump-token balance granted when a raffle winner has no queued song; consumed automatically on the winner's next request to place it in the bump band (L.5 `PriorityBand=bump`, `BumpSource=raffle`).

### L.10 MediaShareConfigs `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique**` (one per channel); `IsEnabled bool`; `RequireApproval bool` (default true — submissions enter `pending`); `AllowTwitchClips bool` (default true); `AllowYouTube bool` (default true); `MaxDurationSeconds int` (default 180 — hard cap, tier-scaled); `EntryCost bigint Null` (loyalty points; null/0 = free); `EligibilityJson text Null` **[VC:JSON]** (sub-only / min-standing / min-account-age); `MaxQueueLength int` (default 20); `PerUserCooldownSeconds int` (default 60); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId)`. Purpose: per-channel media-share (viewer clip/video queue) config — closed source set (Twitch clips + YouTube), safe-by-default approval, hard duration cap, optional cost + eligibility (owner `media-share.md`).

### L.11 MediaShareRequests `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `RequesterUserId guid FK→Users Index`; `RequesterTwitchUserId string(50)` **[PII-hash]**; `SourceType string(20)` **[VC:enum]** (`twitch_clip`\|`youtube`); `SourceUrl string(2048)`; `MediaRef string(255)` (clip slug / YouTube id); `Title string(300) Null`; `DurationSeconds int`; `ThumbnailUrl string(2048) Null`; `Status string(20) Index` **[VC:enum]** (`pending`\|`approved`\|`rejected`\|`playing`\|`played`\|`skipped`); `QueuePosition int Null`; `EntryCostLedgerEntryId bigint Null`; `RequestedAt timestamp`; `DecidedAt timestamp Null`; `DecidedByUserId guid Null`; `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, Status, QueuePosition)`. Purpose: each submitted clip/video with requester attribution + approval/playback lifecycle; the overlay pulls the next approved item in `(Status, QueuePosition)` order (owner `media-share.md`).

---

## DOMAIN M — Analytics

### M.1 ViewerProfiles `[soft-delete]` — anonymization anchor
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `ViewerUserId guid FK→Users Index`; `ViewerTwitchUserId string(50) Index` **[PII-hash]**; `UsernameSnapshot string(255) Null` **[PII-scrub]**; `DisplayNameSnapshot string(255) Null` **[PII-scrub]**; `FirstSeenAt timestamp Null`; `LastSeenAt timestamp Null Index`; `TotalWatchSeconds bigint`; `TotalMessages bigint`; `TotalCommandsUsed bigint`; `TotalRedemptions bigint`; `TotalSongRequests bigint`; `IsFollower bool`; `IsSubscriber bool`; `SubTier string(10) Null`; `IsAnalyticsOptedOut bool`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId, ViewerUserId)`. Purpose: aggregate per-viewer-per-channel profile + the FK root for detailed tracking.

### M.2 WatchSessions `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `ViewerProfileId guid FK→ViewerProfiles Index`; `ViewerUserId guid FK→Users Index` **[PII via id]**; `StreamId guid FK→Streams Null Index`; `StartedAt timestamp`; `EndedAt timestamp Null`; `DurationSeconds bigint`; `PresenceConfirmed bool`; `MessageCountInSession int`; `CreatedAt Index`.
**Index** `(BroadcasterId, ViewerUserId)` (erasure scrub + per-user watch history). Purpose: per-stream watch intervals with presence verification (anti-AFK basis for watch-time earning).

### M.3 WatchStreaks
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `UserId guid FK→Users Index`; `UserTwitchUserId string(50) Index` **[PII-hash]**; `UserDisplayNameSnapshot string(255) Null` **[PII-scrub]**; `CurrentStreak int`; `MaxStreak int`; `LastSeenDate date`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, UserId)`. Purpose: consecutive-stream attendance streak (existing entity, surrogate-keyed + unique).

### M.4 MessageActivityDaily
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `ViewerProfileId guid FK→ViewerProfiles Index`; `ViewerUserId guid FK→Users Index` **[PII via id]**; `ActivityDate date Index`; `MessageCount int` (counts only, no content); `FirstMessageAt timestamp Null`; `LastMessageAt timestamp Null`.
**Unique** `(BroadcasterId, ViewerUserId, ActivityDate)`. Purpose: per-viewer daily message-count aggregate (data minimization).

### M.5 CommandUsage `[APPEND-ONLY]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `CommandId guid FK→Commands Null Index`; `CommandNameSnapshot string(100)`; `ViewerProfileId guid FK→ViewerProfiles Index`; `ViewerUserId guid FK→Users Index` **[PII via id]**; `ArgsSnapshot string(500) Null` **[PII-scrub]**; `WasSuccessful bool`; `CreatedAt Index`.
**Index** `(BroadcasterId, ViewerUserId)` (erasure scrub of `ArgsSnapshot`). Purpose: per-invocation command usage for analytics + `TotalCommandsUsed`.

### M.6 SongRequestHistory — **REMOVED (deduped).** Use `SongRequestItems` (L.5) filtered by terminal `Status` for `TotalSongRequests`. (Resolves the Economy/Integrations overlap.)

### M.7 ViewerEngagementDaily
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `ViewerProfileId guid FK→ViewerProfiles Index`; `ViewerUserId guid FK→Users Index` **[PII via id]**; `ActivityDate date Index`; `WatchSeconds bigint`; `MessageCount int`; `CommandCount int`; `RedemptionCount int`; `SongRequestCount int`; `CurrencyEarned bigint`; `CurrencySpent bigint`; `GamesPlayed int`.
**Unique** `(BroadcasterId, ViewerUserId, ActivityDate)`. Purpose: per-viewer-per-day roll-up powering charts/time-series without scanning raw logs.

### M.8 ChannelAnalyticsDaily (no PII)
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `ActivityDate date Index`; `UniqueChatters int`; `TotalMessages bigint`; `TotalWatchSeconds bigint`; `NewFollowers int`; `NewSubscribers int`; `BitsCheered bigint`; `CommandsRun bigint`; `RedemptionsCount bigint`; `SongRequests int`; `CurrencyEarnedTotal bigint`; `CurrencySpentTotal bigint`; `GamesPlayed int`; `PeakViewers int Null`.
**Unique** `(BroadcasterId, ActivityDate)`. Purpose: channel-level daily aggregate (pure counts) — survives any viewer erasure.

---

## DOMAIN N — Billing & Monetization

### N.1 BillingTier `[GLOBAL]`
`Id guid PK`; `Key string(20) Unique` (`free`\|`base`\|`pro`\|`premium` [VC:enum]); `DisplayName string(50)`; `PriceCents int`; `Currency string(3)`; `StripePriceId string(255) Null`; `StripeProductId string(255) Null`; `AllowsCustomBotName bool`; `PrioritySupport bool`; `IsPublic bool`; `SortOrder int`; `CreatedAt/UpdatedAt`.
Purpose: tier catalog + commercial attributes (Stripe mapping, premium gates). **Hosted/SaaS is paid-only — there is no free hosted tier.** The seeded **public** hosted plans are `base` (`399` cents), `pro` (`799`), `premium` (`1499`), all `IsPublic=true`. The `free` row is seeded `PriceCents=0`, `IsPublic=false` and exists **only** as the internal marker for self-host / unbilled installs — it is never a cloud plan and SaaS signup can never land on it. `AllowsCustomBotName` is **true for `pro`+ only** (`base` uses the shared platform bot; self-host always allows a custom bot identity). Seed values are reference data (`spec/monetization-billing.md` §10).

### N.2 TierLimit `[GLOBAL]`
`Id guid PK`; `TierId guid FK→BillingTier Index`; `LimitKey string(50) Index` (a `LimitedResourceRegistry` key — see below); `LimitValue bigint` (-1 = unlimited).
**Unique** `(TierId, LimitKey)`. Purpose: per-tier quotas around real cost drivers. `LimitedResourceRegistry` (`server/src/NomNomzBot.Application/Contracts/Billing/LimitedResourceRegistry.cs`) is the single declaration of every limit key:
- **NEAR_FREE** (one DB row, effectively free to serve) — a flat safety baseline for every tenant, self-host included; **never tier-scaled and no `TierLimit` rows**: `custom_commands` (1500), `timers` (200), `response_variations_per_trigger` (100).
- **COST_DRIVING** (maps to a real bill) — tier-scaled through `TierLimit` rows (`base` < `pro` < `premium`; self-host resolves to `-1`): `tts_max_characters` (TTS characters per month), `sandbox_exec_ms` (script CPU time per month), `sound_clip_storage_bytes` and `channel_asset_storage_bytes` (stored-bytes live gauges — the SUM of currently-live rows' `SizeBytes`, so deleting a clip or asset lowers usage at once).

`event_responses` is deliberately not a key (event-response rows are a fixed seeded catalogue, never user-created). The earlier design also listed `widget_count`, `asset_storage_mb`, `queue_size`, `request_quota_per_day`, `worker_concurrency` and the `rate_*` keys; none of them is in the registry, so none exists. Meters quantity only — template expressiveness is untiered. Seeded by `DataSeeder` for the **three hosted tiers `base`/`pro`/`premium` only** — there is no hosted `free` tier, so no `free` `TierLimit` rows are seeded; **self-host receives no rows and resolves every limit to `-1`**. See `spec/monetization-billing.md` §8 / §10.

**Companion tables (built; not in the original spec):**
- `PricedUnits` (GLOBAL, soft-delete) — the owner-authored real-world price of one usage unit: `UnitKey` (a `UsageRecord.MetricKey`, or the synthetic `tts_characters`), `Currency`, `PriceMinorUnitsPerBatch bigint`, `BatchSize bigint`. No row = unpriced (never assumed zero); cost is computed live at the current rate.
- `TenantLimitOverrides` (tenant, soft-delete) — an operator-set per-tenant ceiling: `BroadcasterId`, `LimitKey`, `LimitValue` (`-1` = unlimited), `Reason`, `GrantedByPrincipalId`, `ExpiresAt Null`. Overrides both the NEAR_FREE baseline and the tier limit for that tenant alone.
- `EntitlementGrants` (tenant, soft-delete) — a comp: `BroadcasterId`, `GrantedTierId`, `Reason`, mandatory `ExpiresAt`, `IssuedAt`, `IssuedByAdminId Null`. A live grant lifts the tenant's effective tier.

### N.3 Subscriptions `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique** Index`; `TierId guid FK→BillingTier Index`; `Status string(20) Index` (active/trialing/past_due/canceled/incomplete [VC:enum]); `StripeCustomerIdCipher string(512) Null` **[PII-shred]**; `StripeSubscriptionId string(255) Null Index`; `BillingEmailCipher string(512) Null` **[PII-shred]**; `SubjectKeyId guid FK→CryptoKey Null` (DEK for billing PII); `CurrentPeriodStart timestamp Null`; `CurrentPeriodEnd timestamp Null`; `TrialEndsAt timestamp Null` (drives `trialing`→active/past_due); `GracePeriodEndsAt timestamp Null` (drives `past_due` dunning/grace transitions from Stripe webhooks); `CancelAtPeriodEnd bool`; `CanceledAt timestamp Null`; `IsInviteOnlyGrant bool`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(BroadcasterId)`. Purpose: active subscription state per tenant — **supersedes** the interim int-keyed `ChannelSubscription`, surrogate-keyed + GDPR-safe. (Streamer billing — distinct from viewer `TwitchSubscribers`, F.2.)

### N.4 Invoice
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `SubscriptionId guid FK→Subscriptions Index`; `StripeInvoiceId string(255) Unique Null`; `Number string(50) Null`; `Status string(20) Index` (draft/open/paid/void/uncollectible [VC:enum]); `AmountDueCents int`; `AmountPaidCents int`; `Currency string(3)`; `PeriodStart timestamp Null`; `PeriodEnd timestamp Null`; `HostedInvoiceUrl string(2048) Null`; `IssuedAt timestamp Index`; `PaidAt timestamp Null`; `CreatedAt/UpdatedAt`.
**Unique** `StripeInvoiceId`. Purpose: persisted invoices synced from Stripe (deduped) for history/billing page.

### N.5 UsageRecord (billing) `[APPEND-ONLY semantics on Quantity windows]`
`Id bigint PK`; `BroadcasterId guid FK→Channels Index`; `MetricKey string(50) Index` (matches `TierLimit.LimitKey` [VC:enum]); `Quantity bigint`; `PeriodStart timestamp Index`; `PeriodEnd timestamp`; `ReportedToStripe bool`; `CreatedAt`.
**Unique** `(BroadcasterId, MetricKey, PeriodStart)`. Purpose: metered usage per tenant vs tier limits → quota enforcement + overage billing. **`MetricKey` covers `sandbox_exec_ms`** (matching `TierLimit.sandbox_exec_ms`) — sandbox execution time is metered here, so the `TierLimit` exec-ms quota has a usage counterpart. (Distinct from `TtsUsageRecords`, Domain P — that is TTS-character cost accounting.)

### N.6 FoundersBadge
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique** Index`; `GrantedAt timestamp`; `InviteCode string(50) Null Index`; `IsActive bool`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId)`. Purpose: cosmetic founders perk decoupled from subscription so it persists across tier changes.

### N.7 InviteCode
`Id guid PK`; `Code string(50) Unique Index`; `MaxRedemptions int`; `RedemptionCount int`; `GrantsFoundersBadge bool`; `GrantsTierId guid FK→BillingTier Null`; `ExpiresAt timestamp Null`; `CreatedAt/UpdatedAt`.
**Unique** `Code`. Purpose: invite-only launch onboarding; redemptions link to badge/tier grants.

---

## DOMAIN O — Event Store, GDPR/Compliance & Audit

### O.1 EventJournal `[APPEND-ONLY]` — source of truth
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | bigint | PK | Global append order. |
| EventId | guid | Unique | Idempotent dedupe (EventSub/domain id). |
| BroadcasterId | guid | FK→Channels, Null, Index | Tenant; null = platform-global. |
| StreamPosition | bigint | Unique-with-BroadcasterId | Per-tenant monotonic sequence; **app-assigned under the per-tenant lock via `TenantSequences` (Q.3), NOT a DB sequence** (§1.4). Drives projections/replay; uniqueness makes replay idempotent. |
| EventType | string(150) | Index | `channel.chat.message`, `economy.balance.credited`,… |
| EventVersion | int | | Upcaster anchor. |
| Source | string(30) | | `eventsub`\|`domain`\|`irc`\|`import`\|`federation`\|`webhook`. [VC:enum]. (`webhook` = a verified third-party inbound webhook, `webhooks.md` §3.2.) |
| Payload | text | | **[VC:JSON]** ids/refs; raw PII avoided. |
| PayloadIsEncrypted | bool | | True when body holds PII under a DEK. |
| SubjectKeyId | guid | FK→CryptoKey, Null, Index | **Primary/single-subject** DEK encrypting PII in Payload. For multi-subject events (gift sub: gifter+recipient; raid: raider+raided) the full DEK set is `EventSubjectKeys` (O.1a) — erasing one subject shreds via that link, not via this single column. |
| CorrelationId | guid | Index, Null | |
| CausationId | guid | Null | |
| ActorUserId | guid | FK→Users, Null, Index | Internal surrogate of actor. |
| ActorExternalUserId | string(50) | Null | The actor's platform-specific external user id, interpreted under `ActorProvider`; **[PII-hash]** when present; null for system/historical rows with no external actor. |
| ActorProvider | string(20) | Null | Namespace of `ActorExternalUserId`: `twitch`\|`kick`\|`youtube`\|`twitter` (the provider vocabulary shared with `Channels.Provider` / `UserIdentity`); null when there is no external actor. |
| OnBehalfOfUserId | guid | Null, Index | Internal surrogate of the user a write was made **on behalf of** — set only when `ActorUserId` was impersonating someone (act-as). With `ImpersonationSessionId` it is the dual-actor trail every impersonated write leaves; `ActorUserId` stays the operator. |
| ImpersonationSessionId | guid | Null | The impersonation session (the backing support-access grant id, also the token's `sid`) the write was made under, when `OnBehalfOfUserId` is set. |
| Metadata | text | | **[VC:JSON]** headers/trace. |
| OccurredAt | timestamp | Index | Domain time. |
| RecordedAt | timestamp | | Ingest time. |

**Unique** `EventId`, **Unique** `(BroadcasterId, StreamPosition)` (was Index — must be UNIQUE so idempotent replay can't double-apply a position). Purpose: immutable, ordered, per-tenant journal — all read models/projections derive and replay from it; immutability reconciled with GDPR via per-subject crypto-shred. (Single canonical journal — the Content set's `EventJournal` and the Platform set's `EventJournal` are unified here; `TwitchChannelEventLog` (F.4) is its dashboard read-model.)

### O.1a EventSubjectKeys — multi-subject event→DEK link
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| EventId | guid | FK→EventJournal.EventId, Index | The multi-subject event (FK target is Unique). |
| BroadcasterId | guid | FK→Channels, Null, Index | Denormalized for RLS. |
| SubjectIdHash | string(64) | Index | Hashed Twitch id of this subject. |
| SubjectKeyId | guid | FK→CryptoKey, Index | DEK encrypting **this subject's** PII slice of the payload. |
| Role | string(20) | Null | `gifter`\|`recipient`\|`raider`\|`raided`\|… for clarity. |
| CreatedAt | timestamp | | |

**Unique** `(EventId, SubjectKeyId)`. Purpose: closes the real GDPR hole — an event touching two subjects (gift sub, raid) links each subject's DEK here, so erasing one subject shreds only their slice while the event stays replayable. A single `EventJournal.SubjectKeyId` could only shred one subject; this link covers the rest.

### O.2 EventSnapshot
`Id bigint PK`; `BroadcasterId guid FK→Channels Null Index`; `AggregateType string(100) Index`; `AggregateId string(100) Index`; `StreamPosition bigint`; `SnapshotVersion int`; `State text` **[VC:JSON]**; `StateIsEncrypted bool`; `SubjectKeyId guid FK→CryptoKey Null`; `CreatedAt`.
**Unique** `(BroadcasterId, AggregateType, AggregateId)`. Purpose: folded checkpoint so replay needn't start at zero.

### O.3 ProjectionCheckpoint
`Id bigint PK`; `ProjectionName string(150) Index`; `BroadcasterId guid FK→Channels Null Index`; `LastPosition bigint`; `Status string(20)` (running/rebuilding/faulted/paused [VC:enum]); `LastError text Null`; `LastProcessedAt timestamp Null`; `UpdatedAt`.
**Unique** `(ProjectionName, BroadcasterId)`. Purpose: per-projection consume cursor for independent replay/backfill.

### O.4 IdempotencyKey
`Id bigint PK`; `Scope string(100) Index`; `Key string(255)`; `BroadcasterId guid FK→Channels Null Index`; `ResultHash string(64) Null`; `ExpiresAt timestamp Index`; `CreatedAt`.
**Unique** `(Scope, Key, BroadcasterId)`. Purpose: at-most-once guard for events/webhooks/mutating requests.

### O.5 ConsentRecords `[soft-delete-equivalent via Status]`
| Name | Type | Key/Null/Index | Notes |
|---|---|---|---|
| Id | guid | PK | |
| BroadcasterId | guid | FK→Channels, Null, Index | Null = platform-wide ToS. |
| SubjectUserId | guid | FK→Users, Index | Surrogate subject (cascade-safe). |
| SubjectKeyId | guid | FK→CryptoKey, Index | Per-subject DEK. |
| SubjectIdHash | string(64) | Index | Hashed Twitch id (survives anonymization). |
| ConsentType | string(50) | Index | `tos_privacy`\|`age_18_gambling`\|`pronoun_special_category`\|`leaderboard_opt_in`\|`marketing`. [VC:enum]. |
| Status | string(20) | Index | `granted`\|`withdrawn`\|`expired`. [VC:enum]. |
| LawfulBasis | string(30) | | `consent`\|`contract`\|`legitimate_interest`. [VC:enum]. |
| ConsentVersion | string(20) | Null | |
| Source | string(50) | Null | |
| IpAddressCipher | string(255) | Null | **[PII-shred]** proof-of-consent IP. |
| GrantedAt | timestamp | | |
| WithdrawnAt | timestamp | Null | |
| ExpiresAt | timestamp | Null | |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `(BroadcasterId, SubjectUserId, ConsentType)` (one active consent row per subject per type — the 18+ gambling gate reads "the" consent deterministically). Purpose: authoritative consent/lawful-basis ledger (18+ gambling, special-category pronouns, ToS). `ViewerAgeConsents` (K.8) is its fast economy-side cache.

### O.6 ErasureRequest
`Id guid PK`; `SubjectUserId guid FK→Users Index`; `SubjectKeyId guid FK→CryptoKey Index`; `SubjectIdHash string(64) Index`; `BroadcasterId guid FK→Channels Null Index`; `RequestType string(20)` (`erasure`\|`export`\|`opt_out` [VC:enum]); `RequestedBy string(20)` (`self_service`\|`broadcaster`\|`platform_iam` [VC:enum]); `Status string(20) Index` (pending/running/completed/failed/cancelled [VC:enum]); `Scope string(20)` (`deployment`\|`instance`\|`channel` [VC:enum]); `CryptoShredApplied bool`; `AnonymizationApplied bool`; `ExportLocation string(2048) Null`; `ExportFormat string(20) Null`; `RowsAffected int`; `FailureReason text Null`; `RequestedAt timestamp Index`; `CompletedAt timestamp Null`; `CreatedAt/UpdatedAt`.
Purpose: lifecycle of erasure/export/opt-out requests driving the self-service my-data page.

### O.8 ModerationAuditLog `[APPEND-ONLY]`
> Distinct from `ModerationActions` (J.2): J.2 is the operational action record; this is the cross-cutting accountability/justification trail (incl. Plane-C cross-tenant). Kept separate per the Content set's design.

`Id bigint PK`; `BroadcasterId guid FK→Channels Null Index`; `ModerationActionId bigint FK→ModerationActions Null Index`; `ActorUserId guid FK→Users Null Index`; `ActorIamPrincipalId guid FK→IamPrincipals Null` (staff cross-tenant); `EventType string(40) Index` (`action_taken`\|`action_reverted`\|`queue_resolved`\|`cross_tenant_access` [VC:enum]); `Justification string(500) Null`; `MetadataJson text Null` **[VC:JSON]**; `CreatedAt Index`.
Purpose: immutable who/what/when/why spanning channel mod actions + privileged access.

### O.9 IamAuditLog `[APPEND-ONLY]`
`Id bigint PK`; `PrincipalId guid FK→IamPrincipals Index`; `PrincipalType string(20)` [VC:enum]; `Permission string(60) Index`; `TargetBroadcasterId guid FK→Channels Null Index`; `TargetResource string(150) Null`; `Justification text Null`; `BreakGlass bool`; `Outcome string(20) Index` (`allowed`\|`denied` [VC:enum]); `SourceIpCipher string(255) Null` **[PII-shred]**; `OccurredAt timestamp Index`; `CreatedAt`.
Purpose: Plane-C least-privilege accountability (cross-tenant/privileged operator actions, allow/deny, break-glass). (Single canonical IAM audit — unifies the Identity set's `IamAccessAuditLogs` and the Platform set's `IamAuditLog`.)

### O.10 ComplianceAuditLog `[APPEND-ONLY]` — supersedes `DeletionAuditLog`
`Id bigint PK`; `RequestType string(20) Index` (`erasure`\|`export`\|`consent_change` [VC:enum]); `ErasureRequestId guid FK→ErasureRequest Null Index`; `SubjectIdHash string(64) Index`; `BroadcasterId guid FK→Channels Null Index`; `RequestedBy string(20)` (`self_service`\|`broadcaster`\|`platform_iam`\|`system` [VC:enum]); `TablesAffected text` **[VC:JSON]** `List<string>`; `RowsAffected int`; `KeysShredded int`; `Outcome string(20)` (`completed`\|`partial`\|`failed` [VC:enum]); `CompletedAt timestamp`; `CreatedAt`.
Purpose: dedicated audit trail for erasure/export/consent — extends/replaces the existing `DeletionAuditLog`.

### O.11 CommandLogEntry `[APPEND-ONLY, monotonic]` — log-first intake/work queue
`Id bigint PK`; `BroadcasterId guid FK→Channels Null Index` (tenant; null = platform op); `Lane string(10)` (`critical`\|`standard`\|`background` [VC:enum]); `Kind string(40)` (`chat_command`\|`eventsub`\|`api_mutation`\|`webhook_in`\|`scheduled`); `PayloadJson text` **[VC:JSON]**; `SourceEventId guid FK→EventJournal.EventId Null Index`; `IdempotencyKey string(120) Null`; `Status string(12)` (`pending`\|`claimed`\|`done`\|`failed`\|`dead` [VC:enum]); `Attempts int`; `ClaimedByNode string(64) Null`; `ClaimedAt timestamp Null`; `VisibleAt timestamp Index` (retry/backoff visibility); `CreatedAt timestamp`.
**Indexes** `(Status, Lane, VisibleAt)` (fair claim scan), `(BroadcasterId, Status)` (per-tenant in-flight count); **partial-Unique** `(IdempotencyKey) WHERE IdempotencyKey IS NOT NULL`. **Range-partitioned monthly on `CreatedAt`** (SaaS Postgres). Purpose: durable log-first intake — every authorized inbound action is appended here (O(1)) then drained by fair workers (`spec/scaling-qos.md` §2). The **intake/work** log; distinct from `EventJournal` (O.1, the **outcome/fact** log for replay/projection). Pruned by retention after `done`.

---

## DOMAIN P — TTS, Widgets & Platform Config

### P.1 TtsConfig (per-channel)
`Id guid PK`; `BroadcasterId guid FK→Channels **Unique**`; `IsEnabled bool`; `Mode string(20)` (`self_host`\|`byok` [VC:enum]; `client_edge` accepted on input, stored as `self_host`); `DefaultProvider string(20)` (`edge`\|`azure`\|`elevenlabs` [VC:enum]); `DefaultVoiceId string(255) Null` (→`TtsVoice.Id`); `ProfanityCensorEnabled bool`; `ModApprovalRequired bool`; `MinBitsToTts int Null`; `MaxCharacters int`; `AzureApiKeyCipher text Null` **[PII-shred]** (AEAD ciphertext, base64); `AzureApiKeyNonce string(64) Null` (AEAD IV); `AzureApiKeyKeyVersion int Null` (DEK version bound into AAD); `AzureRegion string(50) Null`; `ElevenLabsApiKeyCipher text Null` **[PII-shred]** (AEAD ciphertext, base64); `ElevenLabsApiKeyNonce string(64) Null` (AEAD IV); `ElevenLabsApiKeyKeyVersion int Null` (DEK version bound into AAD); `SubjectKeyId guid FK→CryptoKey Null` (BYOK DEK); `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId)`. **AAD** for each BYOK key = `tenantId|provider|tokenType|keyVersion` (e.g. `{BroadcasterId}|azure|byok|{AzureApiKeyKeyVersion}`), matching the `IntegrationTokens` (E.2) envelope so a key swap can't be replayed against a stale tenant/provider. Purpose: channel TTS behavior, provider selection, BYOK keys held under the same AEAD envelope pattern (Cipher + Nonce + KeyVersion, O(1) crypto-shred via the per-tenant DEK), safety toggles.

### P.1a TtsApprovalQueueEntry `[soft-delete]` — mod-approval queue
`Id guid PK`; `BroadcasterId guid FK→Channels Index` (`ITenantScoped`); `RequestedByUserId guid FK→Users Index`; `RequestedByTwitchUserId string(50) Index` **[PII-hash]**; `RequestedByDisplayName string(255) Null` **[PII-scrub]**; `OriginalText text` **[PII-scrub]**; `CensoredText text Null` **[PII-scrub]**; `VoiceId string(255)`; `Provider string(20)`; `Status string(20) Index` (`pending`\|`approved`\|`rejected`\|`expired` [VC:enum]); `WasCensored bool`; `ReviewedByUserId guid FK→Users Null`; `ReviewedAt timestamp Null`; `SourceMessageId string(255) Null`; `StreamId guid FK→Streams Null Index`; `ExpiresAt timestamp Index` (auto-expire stale entries; default queued + 10 min); `CreatedAt/UpdatedAt/DeletedAt`.
**Index** `(BroadcasterId, Status, CreatedAt)`. Purpose: cautious-streamer pre-speak review gate; one row per pending utterance. Default-deny gate when `TtsConfig.ModApprovalRequired` is on (see `tts.md` §1).

### P.2 TtsVoice `[GLOBAL, seed]`
`Id string(255) PK` (external voice id, not PII); `Name string(100)`; `DisplayName string(255)`; `Locale string(10) Index`; `Gender string(10)`; `Provider string(50) Index` (`edge`\|`azure`\|`elevenlabs`); `IsDefault bool`; `CreatedAt/UpdatedAt`.
Purpose: global voice catalog (reference data).

### P.3 UserTtsVoice
`Id guid PK` (was int → surrogate); `BroadcasterId guid FK→Channels Index`; `UserId guid FK→Users Index`; `UserTwitchUserId string(50) Index` **[PII-hash]**; `VoiceId string(255)` (→`TtsVoice.Id`); `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, UserId)`. Purpose: per-viewer TTS voice assignment.

### P.4 TtsUsageRecord `[APPEND-ONLY]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `UserId guid FK→Users Index`; `UserTwitchUserId string(50) Index` **[PII-hash]**; `Provider string(20)`; `VoiceId string(255)`; `CharacterCount int`; `WasCensored bool`; `WasModApproved bool Null`; `StreamId guid FK→Streams Null Index`; `OccurredAt timestamp Index`; `CreatedAt`.
Purpose: per-utterance TTS cost/quota ledger; survives erasure as anonymized aggregate.

### P.5 TtsCacheEntry `[GLOBAL]`
`Id guid PK`; `ContentHash string(64) Unique Index`; `AudioData blob Null`; `StorageRef string(2048) Null` (disk path / object-store key; lets audio move out-of-row — SQLite has no out-of-line blob storage, this avoids page bloat + a later migration); `StorageKind string(20)` (`inline`\|`disk`\|`object_store` [VC:enum]); `SizeBytes int Null`; `DurationMs int`; `Provider string(20)`; `VoiceId string(255)`; `CreatedAt/UpdatedAt`.
**Unique** `ContentHash`. Purpose: content-addressed TTS audio cache (not PII). `AudioData` is nullable: when `StorageKind != inline` the bytes live at `StorageRef`, so large audio never bloats the SQLite page cache.

### P.6 Widget `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(255)`; `Description string(500) Null`; `Framework string(20)` (`vue`\|`react`\|`svelte`\|`vanilla` [VC:enum]); `Source string(20)` (`first_party`\|`verified_gallery`\|`custom` [VC:enum]); `GalleryItemId guid FK→WidgetGalleryItem Null Index`; `ActiveVersionId guid FK→WidgetVersion Null Index`; `EventSubscriptions text Null` **[VC:JSON]**; `Settings text Null` **[VC:JSON]**; `IsEnabled bool`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: configured overlay widget instance; points at served compiled version.

### P.7 WidgetVersion `[APPEND-ONLY]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `WidgetId guid FK→Widget Index`; `VersionNumber int`; `SourceCode text Null`; `CompiledBundle text Null`; `BuildStatus string(20)` (`pending`\|`success`\|`error` [VC:enum]); `BuildError text Null`; `BuildLog text Null`; `ContentHash string(64) Index`; `CompiledAt timestamp Null`; `CreatedAt`.
**Unique** `(WidgetId, VersionNumber)`. Purpose: per-save compiled version + build result; rollback + cache-busted reload.

### P.8 WidgetGalleryItem `[GLOBAL, soft-delete]`
`Id guid PK`; `SubmitterUserId guid FK→Users Null Index` (Null for the platform-owned first-party catalogue); `SubmitterTwitchUserId string(50) Null Index` **[PII-hash]**; `SubmitterDisplayNameSnapshot string(255) Null` **[PII-scrub]**; `Name string(255)`; `Description text Null`; `Framework string(20)`; `TrustTier string(20) Index` (`first_party`\|`verified_community`\|`unverified` [VC:enum]); `SourceKind string(20)` (`in_repo`\|`github` [VC:enum] — first-party catalogue = `in_repo`, community submissions = `github`); `GitHubRepoUrl string(2048) Null` (Null when `SourceKind=in_repo`); `PinnedCommitSha string(40) Null` (Null when `SourceKind=in_repo`); `PinnedTag string(100) Null`; `ReviewStatus string(20) Index` (submitted/in_review/verified/rejected [VC:enum]); `ReviewedByUserId guid FK→Users Null`; `ReviewNotes text Null`; `ReviewedAt timestamp Null`; `AvailableInSaaS bool`; `InstallCount int`; `CreatedAt/UpdatedAt/DeletedAt`.
**Unique** `(GitHubRepoUrl, PinnedCommitSha)` (enforced for `SourceKind=github` rows; in-repo rows hold NULLs, which a partial/filtered unique index excludes). Purpose: curated, reviewed widget catalog (global) — the seeded first-party catalogue (`in_repo`, source compiled in-repo at build time) plus GitHub-pinned community submissions (`github`).

### P.9 WidgetGallerySubmissionEvent `[GLOBAL, APPEND-ONLY]`
`Id guid PK`; `GalleryItemId guid FK→WidgetGalleryItem Index`; `FromStatus string(20) Null`; `ToStatus string(20)`; `ChangedByUserId guid FK→Users Null`; `NewPinnedCommitSha string(40) Null`; `Note text Null`; `OccurredAt timestamp Index`; `CreatedAt`.
Purpose: immutable review/pin-change history for auditability (re-verify on pin update, never auto-pull HEAD).

### P.10 Discord tables (guild link + notifications)
- **DiscordGuildConnection** `[soft-delete]`: `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildId string(50) Index`; `GuildName string(255) Null` **[PII-scrub]**; `BotInstalled bool`; `ServerConsentStatus string(20)` (`pending`\|`approved`\|`revoked`); `ApprovedByDiscordUserId string(50) Null` **[PII-hash]**; `ApprovedAt timestamp Null`; `StreamerEnabled bool`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, GuildId)`. Purpose: both-opt-in handshake (server-approved AND streamer-enabled). Supersedes `DiscordServerAuthorization`.
- **DiscordNotificationConfig** `[soft-delete]`: `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildConnectionId guid FK→DiscordGuildConnection Index`; `TriggerType string(30) Index` (`go_live`\|`new_clip`\|`schedule`\|`milestone`); `Enabled bool`; `TargetChannelId string(50)`; `PingRoleId guid FK→DiscordNotificationRole Null Index`; `MessageTemplate text Null`; `EmbedConfig text Null` **[VC:JSON]**; `MilestoneType string(20) Null`; `MilestoneThreshold int Null`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(GuildConnectionId, TriggerType)`.
- **DiscordNotificationRole** `[soft-delete]`: `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildConnectionId guid FK→DiscordGuildConnection Index`; `DiscordRoleId string(50) Index`; `RoleName string(255) Null`; `SelfAssignEnabled bool`; `DmEnabled bool` (default false — this role also DMs its opted-in members on dispatch); `ButtonMessageId string(50) Null`; `ButtonChannelId string(50) Null`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(GuildConnectionId, DiscordRoleId)`.
- **DiscordMemberOptIn** `[soft-delete]`: `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `NotificationRoleId guid FK→DiscordNotificationRole Index`; `DiscordMemberId string(50) Index` **[PII-hash]**; `OptInSource string(20)` (`manual_role`\|`command`\|`button`); `OptedInAt timestamp`; `OptedOutAt timestamp Null`; `DmChannelId string(32) Null` (cached Discord DM channel snowflake, set on first DM); `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(NotificationRoleId, DiscordMemberId)`.
- **DiscordNotificationDispatch** `[APPEND-ONLY]`: `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `NotificationConfigId guid FK→DiscordNotificationConfig Index`; `TriggerType string(30)`; `DedupeKey string(255) Index`; `StreamId guid FK→Streams Null Index`; `PostedMessageId string(50) Null`; `Status string(20)` (`sent`\|`failed`\|`skipped_dupe`); `Error text Null`; `DispatchedAt timestamp Index`; `CreatedAt`. **Unique** `(NotificationConfigId, DedupeKey)`. Purpose: one post per go-live + delivery outcome.

### P.11 AppSetting
`Id guid PK`; `BroadcasterId guid FK→Channels Null Index` (null = global); `Category string(50) Index`; `Key string(255) Index`; `Value text Null` **[VC:JSON for structured]**; `ValueType string(20)` (`string`\|`int`\|`bool`\|`json`\|`secret` [VC:enum]; typed read/validation without guessing); `ConfigSchemaVersion int` (default 1; upcast anchor when `ValueType=json`); `SecureValueCipher string(4096) Null` **[PII-shred]**; `IsSecret bool`; `CreatedAt/UpdatedAt`.
**Unique** `(BroadcasterId, Category, Key)`. Purpose: plain-CRUD config (global + per-tenant + secrets) — not journaled (settings stay CRUD). Supersedes the int-keyed `Configuration`.

### P.12 DeploymentProfile `[GLOBAL, single-row]`
`Id guid PK`; `Mode string(20)` (`saas`\|`self_host_lite`\|`self_host_full` [VC:enum]); `WasAutoDetected bool`; `DbProvider string(20)` (`postgres`\|`sqlite`); `CacheProvider string(20)` (`redis`\|`in_memory`); `EventSubTransport string(20)` (`websocket`\|`conduit_webhook`); `CodeExecutor string(20)` (`wasmtime`\|`jint`); `TokenVault string(20)` (`kms_envelope`\|`local_aes`); `ExposureModel string(20)` (`managed_edge`\|`opt_in_tunnel`); `RlsEnabled bool`; `DefaultGuidanceLevel string(20)` (`novice`\|`expert`; deployment **default** only — the live, per-user, adjustable-anytime value is `UserPreferences.GuidanceLevel`, R.2); `InstanceId guid Unique`; `CreatedAt/UpdatedAt`.
Purpose: persists the one boot-time deployment-profile decision + every adapter selected. (Per-user `GuidanceLevel` moved off this global row to `UserPreferences` — onboarding requires it per-user and adjustable anytime.)

### P.13 FeatureFlag `[GLOBAL]` / FeatureFlagOverride
- **FeatureFlag**: `Id guid PK`; `Key string(100) Unique Index`; `Description string(500) Null`; `IsEnabledGlobally bool`; `RolloutPercentage int`; `MinTierId guid FK→BillingTier Null Index` (FK'd source of truth — a renamed tier key can't silently orphan flags); `MinTierKey string(20) Null` (denormalized convenience copy of the FK'd tier's `Key`); `RequiresConsent string(50) Null`; `DeploymentMode string(20) Null` (`saas`\|`self_host`\|null=both); `CreatedAt/UpdatedAt`.
- **FeatureFlagOverride**: `Id guid PK`; `FeatureFlagId guid FK→FeatureFlag Index`; `BroadcasterId guid FK→Channels Index`; `IsEnabled bool`; `Reason string(255) Null`; `ExpiresAt timestamp Null`; `CreatedAt/UpdatedAt`. **Unique** `(FeatureFlagId, BroadcasterId)`.
Purpose: global flag definition (rollout %, tier/consent/deployment gating) + per-tenant overrides.

### P.14 ObsConnections `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Unique` (one per channel); `Mode string(10)` (`direct`\|`bridge` [VC:enum]); `Host string(255) Null` (OBS WebSocket host; default `127.0.0.1`); `Port int Null` (OBS WebSocket port; default 4455); `PasswordCipher text Null` **[PII-shred]** (AEAD-encrypted OBS WebSocket password via `IFieldCipher` — NEVER plaintext; used by both modes — `bridge` delivers it to the authenticated browser-source bridge for its local OBS connection); `BridgeToken string(36) Null Unique` (rotatable; authenticates the browser-source control bridge to `OBSRelayHub` — distinct from `OverlayToken`, higher privilege); `EventSubscriptionsMask int` (default `All` = bits 0–11; high-volume bits 16–19 opt-in); `IsEnabled bool`; `LastConnectedAt timestamp Null`; `LastError string(300) Null`; `CreatedAt/UpdatedAt/DeletedAt`.
Purpose: per-channel OBS WebSocket v5 connection config (owned by `obs-control.md`). Direct connect on self-host; relay over `OBSRelayHub` on SaaS.

### P.15 SupporterConnections `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `SourceKey string(30)` (`streamelements`\|`streamlabs`\|`kofi`\|`patreon`\|`fourthwall`\|`tipeee`\|`treatstream`\|`donordrive`\|`pally`\|`shopify` [VC:enum]); `ConnectionMode string(20)` (`webhook`\|`socket`\|`ws`\|`poll` [VC:enum]); `AuthSecretCipher text Null` **[PII-shred]** (AEAD-encrypted provider secret via `IFieldCipher` — API key / webhook secret / socket token; write-only, NEVER plaintext; null when OAuth-vaulted; manual rotation); `IntegrationConnectionId guid FK→IntegrationConnections Null` (OAuth providers — Patreon/Shopify/TreatStream — resolve tokens from the `integrations-oauth.md` vault); `InboundWebhookEndpointId guid FK→InboundWebhookEndpoints Null` (webhook providers — Ko-fi/Patreon/Fourthwall/Shopify — the linked `webhooks.md` H.10 inbound endpoint); `IsEnabled bool` (default false); `Status string(20) Null` (`connected`\|`disconnected`\|`error`); `LastEventAt timestamp Null`; `LastError string(300) Null`; `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, SourceKey)`.
Purpose: per-channel+source supporter-ingest connection config (owned by `supporter-events.md`). One row per source; socket/ws/poll sources hold the encrypted secret + live connection health, webhook sources link the reused inbound endpoint, OAuth sources reference the vaulted `IntegrationConnection`.

### P.16 SupporterEvents `[APPEND-ONLY]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `SourceKey string(30)` (`streamelements`\|`streamlabs`\|`kofi`\|`patreon`\|`fourthwall`\|`tipeee`\|`treatstream`\|`donordrive`\|`pally`\|`shopify` [VC:enum]); `Kind string(20)` (`tip`\|`membership`\|`merch`\|`charity` [VC:enum]); `ProviderTransactionId string(120)` (provider transaction id or composite dedup hash where none exists — TreatStream = `sender+receiver+createdAt+message`; dedup key); `SupporterDisplayName string(100) Null` **[PII-scrub]**; `SupporterUserId guid FK→Users Null` (set when the supporter name matches a known user); `AmountMinor long Null` (minor units); `Currency string(3) Null`; `Tier string(50) Null` (membership tier); `Quantity int Null` (months / item count); `ItemsJson text Null` **[VC:JSON]** (merch line-items); `MessageText string(500) Null` **[PII-scrub]**; `IsRecurring bool`; `PayloadJson text` **[VC:JSON]** (normalized raw payload); `ReceivedAt timestamp`; `CreatedAt`. **Unique** `(BroadcasterId, SourceKey, ProviderTransactionId)`; **Index** `(BroadcasterId, ReceivedAt)`, `(BroadcasterId, Kind)`.
Purpose: append-only supporter-event history + idempotent dedup ledger (owned by `supporter-events.md`). The Unique key drops provider replays; `(BroadcasterId, ReceivedAt)` backs history/leaderboard reads, `(BroadcasterId, Kind)` backs per-kind filtering.

### P.17 AutomationApiToken `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(100)` (label); `TokenHash string(64) Unique` (SHA-256 of the secret — the secret itself is NEVER stored; the `RefreshToken` hashing pattern); `TokenPrefix string(16)` (non-secret display id, e.g. `nnzb_ak_AB12`); `ScopesJson text` **[VC:JSON]** (`string[]` ⊆ `invoke`\|`read`\|`events`\|`chat`); `AllowedPipelineIdsJson text Null` **[VC:JSON]** (`Guid[]`; null/empty ⇒ any pipeline when `invoke` granted); `LastUsedAt timestamp Null`; `ExpiresAt timestamp Null` (null ⇒ no expiry); `RevokedAt timestamp Null`; `CreatedByUserId guid FK→Users`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `TokenHash`, `(BroadcasterId, Name)`; **Index** `BroadcasterId`, `TokenPrefix`.
Purpose: per-channel scoped credential for the External Automation API (owned by `automation-api.md`); the secret is stored hashed and shown once on creation, the `TokenPrefix` identifies it in the UI afterward. Scopes are default-deny; `AllowedPipelineIdsJson` optionally narrows `invoke`.

### P.18 SoundClip `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `Name string(50)` (slug used by `play_sound`); `DisplayName string(100)`; `StorageKey string(200)` (key in `ISoundClipStore`); `MimeType string(40)` (`audio/mpeg`\|`audio/ogg`\|`audio/wav`); `DurationMs int`; `SizeBytes long`; `DefaultVolume int` (0–100, default 80); `IsEnabled bool` (default true); `CreatedByUserId guid FK→Users`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Name)`; **Index** `BroadcasterId`.
Purpose: per-channel curated sound-clip library (owned by `sound-system.md`); the audio blob lives in `ISoundClipStore`, played on the overlay audio bus via `IOverlayClient.PlaySound`. The `(BroadcasterId, Name)` Unique backs `play_sound` slug resolution.

### P.19 VtsConnection `[soft-delete]`
`Id guid PK`; `BroadcasterId guid FK→Channels Unique` (one per channel); `Mode string(20)` (`direct`\|`bridge` [VC:enum]); `Endpoint string(200)` (default `ws://localhost:8001`; direct only); `PluginTokenCipher text Null` **[PII]** (AEAD-encrypted VTS auth token via `IFieldCipher`); `BridgeToken string(64) Null` (SaaS relay, rotatable); `EventSubscriptionsMask int` (which `vts_event`s are subscribed); `IsEnabled bool` (default false); `Status string(20)`; `LastConnectedAt timestamp Null`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId)` (one per channel); **Index** `BroadcasterId`.
Purpose: per-channel VTube Studio connection config (owned by `vtube-studio.md`); direct on self-host, OBS-relay bridge on SaaS, plugin token AEAD.

---

## DOMAIN Q — Crypto Key Registry (crypto-shred linchpin)

### Q.1 CryptoKey `[GLOBAL/tenant mixed]`
| Name | Type | Key/Null/Index | Notes |
|---|---|---|---|
| Id | guid | PK | The DEK reference other tables FK to. |
| KeyScope | string(20) | Index | `tenant`\|`subject`\|`platform`. [VC:enum]. |
| BroadcasterId | guid | FK→Channels, Null, Index | Owning tenant for `tenant`-scope; null otherwise. |
| SubjectIdHash | string(64) | Index, Null | Hashed user id for `subject`-scope DEKs. |
| WrappedKeyMaterial | text | Null | DEK ciphertext **wrapped by KEK** (envelope); never plaintext. |
| KekReference | string(255) | Null | KMS/key-vault KEK id (SaaS) or local-AES ref (self-host). |
| Provider | string(20) | | `kms_envelope`\|`local_aes` (→`DeploymentProfile.TokenVault`). [VC:enum]. |
| Algorithm | string(30) | | e.g. `AES-256-GCM`. |
| Status | string(20) | Index | `active`\|`rotating`\|`destroyed`. **Destroy = crypto-shred (O(1))**. [VC:enum]. |
| DestroyedAt | timestamp | Null, Index | |
| ErasureRequestId | guid | FK→ErasureRequest, Null | Request that destroyed it. |
| KeyVersion | int | | Monotonic DEK version (default `1`, incremented on rotation). Bound into AEAD AAD (`CipherAad.KeyVersion`) so ciphertext can't be replayed under a rotated key (`gdpr-crypto.md` §4.1). |
| RotatedFromKeyId | guid | FK→CryptoKey, Null | Predecessor on rotation. |
| CreatedAt/UpdatedAt | timestamp | | |

Purpose: per-tenant + per-subject DEK metadata (never raw keys). Destroying a row renders ALL ciphertext under it (tokens, email, event PII, audit PII, billing email, BYOK keys) permanently unrecoverable. Referenced by `Users.SubjectKeyId`, `IamPrincipals.SubjectKeyId`, `IntegrationTokens.EncryptionKeyId`, `EventJournal.SubjectKeyId`, `EventSubjectKeys.SubjectKeyId` (multi-subject events), `EventSnapshot.SubjectKeyId`, `ConsentRecords.SubjectKeyId`, `Subscriptions.SubjectKeyId`, `TtsConfig.SubjectKeyId`.

### Q.2 KeyUsageBinding
`Id bigint PK`; `CryptoKeyId guid FK→CryptoKey Index`; `ResourceTable string(100) Index`; `ResourceColumn string(100)`; `BroadcasterId guid FK→Channels Null Index`; `CreatedAt`.
**Unique** `(CryptoKeyId, ResourceTable, ResourceColumn)`. Purpose: inventory of which table/column is encrypted under each DEK — lets erasure/rotation verify and report exactly what a shred renders unreadable (feeds `ComplianceAuditLog.KeysShredded`).

### Q.3 TenantSequences `[tenant]` — app-assigned per-tenant monotonic counters
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| BroadcasterId | guid | FK→Channels, Index | Owning tenant. |
| SequenceName | string(50) | Index | `event_stream_position`\|`currency_ledger_position`\|… |
| NextValue | bigint | | Next value to hand out; incremented in the **same txn** as the consuming insert. |
| UpdatedAt | timestamp | | |

**Unique** `(BroadcasterId, SequenceName)`. Purpose: the portable per-tenant monotonic sequence the spec promised but never defined. DB auto-increment is **global** (and SQLite has no sequences), so monotonic-per-tenant values (`EventJournal.StreamPosition`, `CurrencyLedgerEntries.TenantPosition`) are app-assigned here: read-and-increment `NextValue` under a row lock (`SELECT … FOR UPDATE` on Postgres; `BEGIN IMMEDIATE` on SQLite) serialized by the unique key — no races, no double-position collision.

---

## DOMAIN R — Lookups & Per-User Preferences

### R.1 Pronouns `[GLOBAL, seed]` — kept as a lookup table (NOT an enum)
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | int | PK | Identity int — the deliberate non-guid key on this seed lookup (§1.1); FK target from `Users.PronounId` and `Users.AltPronounId` (both `int?`). |
| Key | string(20) | Unique, Index | Stable code (e.g. `she_her`, `they_them`, `he_him`, `any`). |
| DisplayName | string(50) | | UI label (e.g. "She/Her"). |
| Subject | string(20) | | Grammar attr: subject form ("she"/"they"). |
| Object | string(20) | | Object form ("her"/"them"). |
| PossessiveDeterminer | string(20) | Null | "her"/"their". |
| PossessivePronoun | string(20) | Null | "hers"/"theirs". |
| Reflexive | string(20) | Null | "herself"/"themself". |
| IsSingular | bool | | Verb agreement for TTS/templating. |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `Key`. Purpose: kept as a normalized lookup (NOT collapsed to a `[VC:enum]`) because TTS/pronunciation templating needs the grammar attributes. `Users.PronounId`/`Users.AltPronounId` FK here; the selection is still **[PII-S9]** special-category and explicit-consent gated.

**Built shape (`Pronoun`, no `BaseEntity` — no `CreatedAt`/`UpdatedAt`):** `Id int`; `Name string(50)` (the spec's `DisplayName`); `Key string(30) Null` (alejo.io identifier, e.g. `theythem`; null for the combination pronouns alejo does not return; **Unique** filtered to non-null); `Subject string(20)`; `Object string(20)`; `Possessive string(20)` (the spec's `PossessiveDeterminer`); `GenderedTerm string(20)` (neutral noun for the `{genderedTerm}` variable); `Singular bool`. The spec's `PossessivePronoun` and `Reflexive` are not built.

### R.2 UserPreferences `[per-user]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| UserId | guid | FK→Users, Unique, Index | One row per user (not tenant-scoped — a preference follows the person). |
| GuidanceLevel | string(20) | | `novice`\|`expert` [VC:enum]. Per-user, **adjustable anytime** (onboarding requirement). Default seeded from `DeploymentProfile.DefaultGuidanceLevel`. |
| Locale | string(10) | Null | `en`\|`nl`\|… UI language preference. |
| Theme | string(20) | Null | `dark`\|`light`\|`system`. |
| TimezoneOverride | string(50) | Null | |
| ConfigSchemaVersion | int | | Default 1; upcast anchor for `ExtraJson`. |
| ExtraJson | text | Null | **[VC:JSON]** forward-compatible misc preferences. |
| CreatedAt/UpdatedAt | timestamp | | |

**Unique** `UserId`. Purpose: per-user, cross-tenant preferences. Holds `GuidanceLevel` — onboarding requires it per-user and adjustable anytime; it previously lived only on the global `DeploymentProfile`, which can't be per-user.

---

## DOMAIN S — Platform content and reset-to-default

> Owner spec: `spec/platform-admin.md` (§2–§3). Platform-authored content (system commands, first-party widgets, pipelines, code scripts, event responses, timers, rewards, pick lists) ships as versioned **definitions**. A tenant's own row records where it came from, so a channel can edit its copy and later reset it to the platform default. The definition tables are GLOBAL (no `BroadcasterId`); they are the SaaS platform-employee surface. Per-channel edit and reset-to-default exist for system widgets, built-in commands (cooldown, permission, replies, TTS), games, timers, pipelines, fun preset commands and TTS config.

### S.1 PlatformContentDefinitions `[GLOBAL]`
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| Id | guid | PK | Surrogate (UUIDv7). |
| Kind | string(20) | | `command`\|`widget`\|`pipeline`\|`code_script`\|`event_response`\|`timer`\|`reward`\|`pick_list` (`PlatformContentKinds`). |
| Key | string(100) | | Natural key within `Kind` (e.g. a `ChannelBuiltinCommand.BuiltinKey`). |
| DisplayName | string(200) | | |
| Description | string(1000) | Null | |
| CurrentVersionId | guid | Null | The latest PUBLISHED version; null until the first publish. |
| LatestDraftVersionId | guid | Null | The newest version regardless of publish state. |
| CreatedAt | timestamp | | No `UpdatedAt` / `DeletedAt` — not a `BaseEntity`. |
| CreatedByPrincipalId | guid | FK→IamPrincipals | Platform operator who created it. |
| RetiredAt | timestamp | Null | Soft-retire: stops future installs and never touches installed tenant copies. |

**Unique** `(Kind, Key)`. Purpose: one shipped piece of platform content; owns an ordered sequence of `PlatformContentVersions`.

### S.2 PlatformContentVersions `[GLOBAL]`
`Id guid PK`; `DefinitionId guid FK→PlatformContentDefinitions Index`; `Version int`; `ContentHash string(64)`; `PayloadJson text` (the installable payload); `RenderGalleryRefs text` **[VC:JSON]** `List<string>`; `PublishNote string(2000) Null`; `DraftedAt timestamp`; `DraftedByPrincipalId guid`; `PublishedAt timestamp Null` (null = draft); `PublishedByPrincipalId guid Null`.
Purpose: one version of a definition; the payload a tenant copy is installed or reset from.

### S.3 PlatformContentPublishJobs `[GLOBAL]`
`Id guid PK`; `DefinitionId guid`; `FromVersion int Null`; `ToVersion int`; `Mode string(40)` (`publish_as_new`\|`update_in_place_where_untouched`\|`force` [VC:enum]); `RequestedByPrincipalId guid`; `RequestedAt timestamp`; `PreviewAffectedCount int`; `PreviewSkippedCount int`; `ConfirmedAffectedCount int Null`; `Status string(20)` (`running`\|`completed`\|`failed` [VC:enum]); `CompletedAt timestamp Null`; `FailureReason string(2000) Null`; `RebuildFailedWidgetIds`, `ValidationFailedPipelineIds`, `ValidationFailedCodeScriptIds`, `UpdateFailedTemplateRowIds` (each `text` **[VC:JSON]** `List<guid>`).
Purpose: one publish-to-tenants run with its preview (blast radius shown before it is confirmed) and per-kind failure lists.

### S.4 PlatformEventResponseDefaults `[GLOBAL]`
`Id guid PK`; `EventType string(100) **Unique**`; `IsEnabled bool`; `Message string(2000) Null`; `SpeakWithTts bool`; `UpdatedByUserId guid Null`; `CreatedAt/UpdatedAt`.
Purpose: the operator-edited platform default for one event response; a channel's `EventResponses` row resets to it.

### S.5 PlatformBuiltinReplyDefaults `[GLOBAL]`
`Id guid PK`; `BuiltinKey string(50)`; `Slot string(50)`; `Template string(500)`; `UpdatedByUserId guid Null`; `CreatedAt/UpdatedAt`.
**Unique** `(BuiltinKey, Slot)`. Purpose: the platform default reply template for one built-in command slot. A channel's overrides live in `ChannelBuiltinCommands.OverridesJson`; resetting clears the override so this default applies again.

### S.6 `IPlatformSourced` provenance columns (on tenant tables)
Eight tenant tables carry the same four nullable columns: `Widgets`, `Pipelines`, `CodeScripts`, `EventResponses`, `Timers`, `PickLists`, `Rewards`, `ChannelBuiltinCommands` (`EventResponse`, `Timer`, `PickList` and `Reward` implement the `IPlatformSourced` interface; the other four carry the columns without it).
| Name | Type | Key/Null/Index/Unique | Notes |
|---|---|---|---|
| PlatformSourceDefinitionId | guid | Null | The `PlatformContentDefinitions` row this copy was installed from; null = tenant-authored. A provenance pointer, **not** a live FK — the tenant row survives without the definition. |
| PlatformSourceVersion | int | Null | The `PlatformContentVersions.Version` installed. |
| PlatformSourceHash | string(64) | Null | Hash of the row's template-shaped fields at install time; the row counts as "untouched" while it still matches, which is what makes `update_in_place_where_untouched` safe. |
| PlatformSourceSyncedAt | timestamp | Null | When the row last received platform content (install, update or reset). |

Purpose: lets the platform update untouched copies in place, skip edited ones, and lets a channel reset its copy to the current platform version.

---

## 4. TENANT-ISOLATION STORY (RLS-ready)

**Tenant-scoped — implement `ITenantScoped` (`Guid BroadcasterId`) and get the EF global query filter.** Regenerated 2026-09-30 from the 124 `ITenantScoped` implementers in `server/src/NomNomzBot.Domain`, grouped by module folder. `Channels` is the tenant root (its own `Id` is the tenant id). Postgres RLS (`USING (BroadcasterId = current_setting('app.tenant_id')::uuid)`) on top of the filter is an **open owner question**; today the EF filter is the isolation mechanism on every provider.
- `Alerts/` — `AlertQueueEntry`
- `Analytics/` — `ChannelAnalyticsDaily`, `ChannelChatterDay`, `MessageActivityDaily`, `ViewerEngagementDaily`, `ViewerProfile`, `WatchSession`
- `Assets/` — `ChannelAsset`
- `Automation/` — `AutomationApiToken`
- `Billing/` — `EntitlementGrant`, `FoundersBadge`, `Invoice`, `Subscription`, `TenantLimitOverride`, `UsageRecord`
- `Chat/` — `ChatMessage`, `YouTubeLiveChatBan`
- `Commands/` — `ChannelBuiltinCommand`, `ChatTrigger`, `Command`, `CommandCooldownState`, `CommandUsage`, `EventResponse`, `NamedCounter`, `Pipeline`, `PipelineExecution`, `PipelineRunState`, `PipelineStep`, `PipelineStepCondition`, `PipelineTrigger`, `ScheduledPipelineTask`, `Timer`, `VoiceTranscriptSegment`, `VoiceTrigger`
- `Community/` — `ChatPoll`, `ChatPollVote`
- `CustomCode/` — `CodeScript`, `CodeScriptVersion`
- `CustomEvents/` — `CustomDataSource`
- `Discord/` — `DiscordGuildConnection`, `DiscordLiveRoleConfig`, `DiscordMemberOptIn`, `DiscordNotificationConfig`, `DiscordNotificationDispatch`, `DiscordNotificationRole`
- `Economy/` — `CatalogItem`, `CatalogPurchase`, `CurrencyAccount`, `CurrencyConfig`, `CurrencyLedgerEntry`, `EarningRule`, `GameConfig`, `GamePlay`, `GameSession`, `LeaderboardOptOut`, `ViewerAgeConsent`
- `Engagement/` — `EngagementConfig`, `ViewerEngagementState`
- `Federation/` — `ChannelFederationOptIn`
- `Giveaways/` — `Giveaway`, `GiveawayCode`, `GiveawayCodePool`, `GiveawayEntry`, `GiveawayWinner`
- `Identity/` — `ChannelActionOverride`, `ChannelBotAuthorization`, `ChannelCommunityStanding`, `ChannelMembership`, `ChannelMissingScope`, `ChannelModerator`, `ChannelSubscription`, `Permission`, `PermitGrant`, `SecurityNotice`
- `Marketplace/` — `InstalledBundle`
- `MediaShare/` — `MediaShareConfig`, `MediaShareRequest`
- `Moderation/` — `ChannelModerationStanding`, `ChatFilter`, `FollowBotBlock`, `ModerationEscalationPolicy`, `ModerationEscalationState`, `ModerationHistoryEntry`, `ModerationQueueItem`, `SharedBanSettings`, `SharedBanTrustedChannel`, `SpamCampaignRecord`, `SpamDefensePolicy`, `SpamDetection`, `UserModerationHistory`, `UserTrustScore`, `ViewerReport`
- `Music/` — `BlockedTrack`
- `Notifications/` — `ActionRequiredDismissal`
- `Obs/` — `ObsConnection`
- `PickLists/` — `PickList`
- `Platform/` — `ChannelFeature`, `EventSubSubscription`, `FeatureFlagOverride`, `HttpEgressAllowlist`, `Record`
- `Quotes/` — `Quote`
- `Rewards/` — `Redemption`, `RedemptionTimer`, `Reward`, `WatchStreak`
- `Sound/` — `SoundClip`
- `Stream/` — `ShoutoutOverride`
- `Supporters/` — `SupporterConnection`, `SupporterEvent`
- `Trust/` — `TrustPolicy`
- `Tts/` — `TtsApprovalQueueEntry`, `TtsConfig`, `TtsLexiconEntry`, `TtsUsageRecord`, `UserTtsVoice`
- `ViewerData/` — `ViewerDatum`
- `Vts/` — `VtsConnection`
- `Webhooks/` — `InboundWebhookEndpoint`, `OutboundWebhookDelivery`, `OutboundWebhookEndpoint`
- `Widgets/` — `RenderedAlertCapture`, `Widget`, `WidgetVersion`

**Tenant key present, but NOT `ITenantScoped` (no ambient filter — read through an explicit predicate):**
- Nullable `BroadcasterId` (null = platform-wide): `ConsentRecords`, `AuthSessions`, `IntegrationConnections`, `IntegrationTokens`, `CryptoKeys`, `KeyUsageBindings`, `ErasureRequests`, `ComplianceAuditLogs`, `EventJournals`, `ProjectionCheckpoints`, `EventSubjectKeys`, `IdempotencyKeys`, `LeaderboardConfigs`, `LeaderboardSnapshots`; legacy: `Services`, `Configurations`, `Storages`.
- Non-null `BroadcasterId`: `TenantSequences`.
- Differently named tenant column: `Streams`, `PlatformConnections`, `ChannelEvents` (`ChannelId`); `IamRoleAssignments` (`ScopeChannelId`); `IamAuditLogs` (`TargetBroadcasterId`); `SongRequestQueueItems` (`BroadcasterId` as a `string` — the in-memory queue key).

**Cross-tenant (membership/trust predicate, NOT a single `BroadcasterId`):** `SavingsJars` (`OwnerBroadcasterId`), `SavingsJarMemberships` (`MemberBroadcasterId`), `JarContributions` (`SourceBroadcasterId`), `NetworkNukeBatches` (`OriginBroadcasterId`). Jar predicate = `JarId ∈ (jars where this tenant has an accepted SavingsJarMembership)`. Federation propagation rows are gated by `ChannelFederationOptIns` + `FederationPeers.TrustState`.

**Global (NO tenant column; guarded by IAM/trust/seed-reference, not RLS):** `Users`, `UserIdentities`, `Pronouns`, `BotAccounts`, `RefreshTokens`, `IpcDevModeKeys`, `DeletionAuditLogs`, all `Iam*` (`IamPermissions`, `IamRoles`, `IamRolePermissions`, `IamPrincipals`), `ActionDefinitions`, `BillingTiers`, `TierLimits`, `PricedUnits`, `InviteCodes`, `FederationPeers`, `FederationPeerKeys`, `DeploymentProfiles`, `FeatureFlags`, `EventSubConduits`, `EventSubConduitShards`, `EventSubInboxMessages`, `TtsVoices`, `TtsCacheEntries`, `WidgetGalleryItems`, `WidgetGallerySubmissionEvents`, the Domain S tables (`PlatformContentDefinitions`, `PlatformContentVersions`, `PlatformContentPublishJobs`, `PlatformEventResponseDefaults`, `PlatformBuiltinReplyDefaults`), and the deliberately instance-wide `NetworkBlocks` and `SpamSignatures`. Spec-only, not built: `UserPreferences` (R.2, per-user).

**SQLite/self-host:** `RlsEnabled=false` — the EF global query filter is the sole isolation mechanism (single-tenant or trusted self-host; same filter code path, no RLS policies).

---

## 5. GDPR STORY (erasure/anonymization, cascade-safe)

**PII surface (the only columns ever touched on erasure):**
- **[PII-hash]** — every `*TwitchUserId` / `*DiscordMemberId` / `ApprovedByDiscordUserId` / `SubjectTwitchUserId` / `ActorTwitchUserId` (F.4) / `EventJournal.ActorExternalUserId` (all carry the same platform user id) → replaced by one consistent deterministic hash in a single transaction.
- **[PII-scrub]** — `Username`+`UsernameNormalized`, `*DisplayNameSnapshot`, `*UsernameSnapshot`, `ChatMessages.Content`, `MessageContentSnapshot`, `UserNotes.Content`, free-text `Reason`/`UserInput`/`InputArgs`/`ArgsSnapshot`/`GuildName` → nulled/tombstoned. Every snapshot-bearing append-only table now carries a `(BroadcasterId, SubjectUserId)` (or `(BroadcasterId, *UserId)`) index so scrub is an indexed lookup per subject, not a full scan — without these the "O(1) erasure" claim was false for `[PII-scrub]` (only `[PII-shred]` is truly O(1)).
- **[PII-shred]** — `EmailCipher`, `IpAddressCipher`, all `*TokenCipher`/`CipherText`, `Azure/ElevenLabsApiKeyCipher`, `Billing/StripeCustomerIdCipher`, `SecureValueCipher`, `EventJournal.Payload` (when encrypted) → made unreadable by destroying the DEK.
- **[PII-S9]** — `Users.PronounId` + `Users.AltPronounId` (FK→`Pronouns` lookup) → nulled (special-category). The `Pronouns` lookup itself is seed data (never PII); only the per-user selection is scrubbed.

**Erasure procedure (O(1), cascade-safe by surrogate keys):**
1. **Anonymize identifiers in place:** hash `Users.TwitchUserId` + every denormalized `*TwitchUserId`; scrub `Username/UsernameNormalized/DisplayName/NickName`, null `PronounId`+`AltPronounId`, and all snapshot columns (found via the per-table `(BroadcasterId, SubjectUserId)` indexes — indexed, not full-scan); set `Users.IsAnonymized=true`. The FK graph (memberships, standings, ledger, moderation, analytics, jars) is keyed on surrogate `Users.Id` → **never touched** → balances, ranks, counts, audit links all survive.
2. **Crypto-shred:** locate the subject's DEKs via `Users.SubjectKeyId` + `EventSubjectKeys` (multi-subject events) + `KeyUsageBinding`; set `CryptoKey.Status=destroyed`, drop `WrappedKeyMaterial`, set `DestroyedAt`. All ciphertext under those DEKs (tokens, email, event PII — including each subject's slice of a shared gift/raid payload — billing email, BYOK keys, IPs) becomes permanently unrecoverable — including backups (key never existed there).
3. **Revoke auth:** revoke all `RefreshTokens`/`AuthSessions` by `UserId`.
4. **Scrub residual PII:** hash/strip IP in `AuthSessions`, `ConsentRecords`, `IamAuditLog`.
5. **Withdraw/record consent:** set `ConsentRecords.Status=withdrawn` where applicable.
6. **Audit the erasure itself:** write `ErasureRequest` (status→completed) + `ComplianceAuditLog` (`SubjectIdHash`, `TablesAffected`, `RowsAffected`, `KeysShredded`) — these are append-only and retain only the **hashed** subject id, never reversible PII.

**Data portability (export):** `ErasureRequest.RequestType=export` produces machine-readable JSON (`ExportFormat=json`) at `ExportLocation`, audited in `ComplianceAuditLog`.

**Retention/minimization:** data is stored **permanently** — there is no auto-purge and no tiered retention horizon. Append-only journals (chat logs, event journal, audit) are **immutable** and never row-deleted. PII is removed **exclusively** via manual crypto-shred erasure-on-request (`ErasureRequest`); journals are scrubbed in place, never purged or row-deleted. Daily aggregates (`ChannelAnalyticsDaily`, `ViewerEngagementDaily`) carry non-PII counts and are retained indefinitely like everything else.

---

## 6. KEY DELTAS FROM CURRENT SCHEMA (load-bearing, do now)

1. `User.Id`/`Channel.Id` (raw-Twitch-id `string(50)` PKs) → **surrogate `guid` PKs**; Twitch ids demoted to indexed `TwitchUserId`/`TwitchChannelId` attributes. Precondition for cascade-safe erasure.
2. **`ITenantScoped.BroadcasterId` widened `string` → `Guid`** (FK→`Channels.Id`). The single interface change that propagates the surrogate-key decision across every tenant table.
3. `Permission` (generic `SubjectType/ResourceType/PermissionValue`) → `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants`.
4. `ChannelModerator` → `ChannelMemberships` (management ladder) + `ChannelCommunityStandings` (community ladder).
5. `Service` (inline tokens) → `IntegrationConnections` + `IntegrationTokens` + `CryptoKey` (+ Spotify/YouTube config, BotAccounts).
6. `ChannelBotAuthorization`/`DiscordServerAuthorization` (int PKs) → guid + `BotAccounts` link / `DiscordGuildConnection` (both-consent).
7. `ChannelSubscription` (int, streamer billing) → `Subscriptions` (guid, GDPR-safe); viewer subs are the separate `TwitchSubscribers`.
8. `EventSubscription` → `EventSubSubscriptions` (transport/conduit-aware).
9. `Configuration` (int) → `AppSetting` (guid, global+tenant). `DeletionAuditLog` → `ComplianceAuditLog` (+ surrogate-subject FK).
10. Inline pipeline JSON blobs (on Command/Reward/EventResponse) → normalized `Pipelines`/`PipelineSteps`/`PipelineStepConditions` with `PipelineId` FKs.

**Overlaps deduped:** one `EventJournal` (was 2), one `RewardRedemptions` (was Economy + Integrations), one `SongRequestItems` (Economy `SongRequestHistory` dropped → derive from terminal status), one `IamAuditLog` (was `IamAccessAuditLogs` + `IamAuditLog`), one `IntegrationConnections` (was 2), one IAM principal table, `ViewerAgeConsents` folded onto authoritative `ConsentRecords`.

**Audit deltas folded in at lock (2026-06-16):**
11. **7 new tables added:** `EarningRules` (K.1a), `StreamPresets` (F.10) + `ScheduledStreamChanges` (F.11), `EventSubConduits`/`EventSubConduitShards` (F.8/F.9, global), `UserPreferences` (R.2, per-user `GuidanceLevel`), `ChannelBuiltinCommands` (G.2a — built-in command toggles), `NetworkNukeBatches` (J.2a + `ModerationActions.NetworkNukeBatchId` link).
12. **FK-in-JSON-blob → join tables:** `SharedBanSettings.TrustedChannelsJson` → `SharedBanTrustedChannels` (J.9a); `ViewerReports.EvidenceMessageIds` → `ViewerReportEvidence` (J.8a).
13. **`EventJournal (BroadcasterId, StreamPosition)` is now UNIQUE** (was Index) for idempotent replay; per-tenant monotonic positions are app-assigned via `TenantSequences` (Q.3), never DB auto-increment.
14. **`Pronouns` kept as a lookup table** (R.1) with grammar attrs; `Users.PronounId` FKs it — NOT enum-ified.
15. **Portability:** SQLite provider wired by DI adapter; `Microsoft.EntityFrameworkCore.Sqlite` referenced; native `jsonb`/`HasDefaultValueSql` banned, every `[VC:JSON]` is a real converter; `*Normalized` lowercase unique columns on `Users.Username`/`Channels.Name`/`Commands.Name`/`CatalogItems.Name`; `TtsCacheEntry.StorageRef` for out-of-row audio; `ConfigSchemaVersion` on every app-interpreted JSON-config table; `(BroadcasterId, SubjectUserId)` indexes on snapshot tables; `EventSubjectKeys` (O.1a) for multi-subject event shred; `decimal` scores documented as SQLite REAL-affinity.
16. **Lifecycle columns:** `Channels.Status`/`SuspendedAt`/`SuspendedReason` (Plane-C `tenant:suspend` target); `Subscriptions.TrialEndsAt`/`GracePeriodEndsAt`; `Users.IsBot`/`LastSeenAt`; `IntegrationConnections` refresh-health columns; `AppSetting.ValueType`; `FeatureFlag.MinTierId` FK.
17. **Commands/counters/prefix (owner `commands-pipelines.md`):** `NamedCounters` (G.4) persistent cross-command counter store; `Commands.PrefixMode`/`CustomPrefix`/`MatchMode`/`MatchPattern` per-command trigger model (`Regex` is a first-class match mode made ReDoS-safe by .NET's `RegexOptions.NonBacktracking` engine — no sandbox — via `IRegexMatcher`); `Channels.CommandPrefix` (default `!`) channel-level default. Closes the catalog's named-counters + `bot.prefix`-storage open questions.

> **Grounding correction (was false in the draft):** `Channel.Tags`/`ContentLabels` do **NOT** already use a portable value-converter — `ChannelConfiguration.cs` uses Postgres-native `.HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb")`, which breaks on SQLite. `[VC:JSON]` is net-new work on every existing JSON column, and no SQLite provider/dual-migration exists yet (`UseNpgsql` only). Both are now mandated above, not assumed done.

**Grounding (repo-relative):** base types `server/src/NomNomzBot.Domain/Platform/{BaseEntity,SoftDeletableEntity,ITenantScoped,ISoftDeletable}.cs`; entities live module-first at `server/src/NomNomzBot.Domain/<Module>/Entities/*.cs` (for example `Identity/Entities/{User,Channel}.cs`, `Commands/Entities/{Command,Pipeline,EventResponse,Timer}.cs`, `Platform/Entities/*.cs`); EF configurations sit beside their module (`server/src/NomNomzBot.Infrastructure/<Module>/Persistence/`) or under `server/src/NomNomzBot.Infrastructure/Platform/Persistence/Configurations/`; the context is `server/src/NomNomzBot.Infrastructure/Platform/Persistence/AppDbContext.cs`; design docs live at `.claude/docs/design/`.

---

<!-- merged-from: design/2026-06-16-gdpr-and-data.md | last change 2026-09-30 -->

# GDPR & Data Foundation — Design

**Status (2026-09-30):** Built — the app-level tenant query filter (`ApplyTenantAndSoftDeleteFilters`), the consent ledger (`ConsentService`), the erasure pipeline (`ErasureService`: profile anonymization in place on the internal surrogate `Users.Id`, cross-channel scrub, vaulted-token revocation, per-subject DEK crypto-shred, auth-session revocation, erasure request + compliance audit ledger), machine-readable export, and the GDPR chat self-service commands. Not built — Postgres RLS (owner question); hashing of the platform user id everywhere in one transaction (owner question).

Source: design dialogue 2026-06-16, decisions locked via Q&A. Pairs with the roles/permissions + custom-command docs. Closes red-team data-isolation gaps.

## Multi-tenancy / data isolation
- **SaaS (Postgres):** App-level EF global query filter shipped (`ApplyTenantAndSoftDeleteFilters` via `ICurrentTenantService`). Postgres RLS is not built — see the RLS owner question.
- **Self-host (SQLite):** no RLS available → app-level query filters only. Selected by deployment profile.
- Closes red-team gap #2; pairs with the shipped Gate 1 fix (tenant id derived from the authenticated principal, not request input).

## Lawful basis
- **Viewers** (never signed up): **legitimate interest** — standard for chat-bot / channel operation. Honor **opt-out + erasure** on request.
- **Account holders** (streamers / mods): consent + contract via ToS + privacy-policy acceptance at signup.

## What counts as personal data (scope)
Under GDPR this is **not** just the email. The **Twitch username and user ID** are personal data (online identifiers that single out a person), as are **chat messages** and **behavioral data** (watch time, redemptions, etc.). Public ≠ exempt. The good news: almost all of it is **low-sensitivity** (not special-category), so the standard obligations here cover it — no extra safeguards. **Exception: pronouns** may count as data revealing gender identity → special-category (Art. 9), wanting extra care / explicit consent. Upshot: erasure + anonymization are *required* (usernames/messages are erasable PII), but treated as low-sensitivity, not like passwords/payment data.

## Erasure (right to be forgotten)
- **Tokens:** **crypto-shred** — destroy the per-tenant DEK → all token ciphertext unrecoverable, backups included (O(1)).
- **PII:** **irreversible anonymization** — strip/hash identifiers so rows can't be re-linked. NOT reversible pseudonymization. Anonymous aggregates may be retained (no longer personal data under GDPR).
- **Scope:** **whole deployment** — SaaS = every channel the subject appears in; self-host = that instance.
- **Cascade-safe:** the Twitch user ID links the FK graph, so erasure **consistently hashes the ID everywhere in one transaction** (joins + aggregates survive) + scrubs username / display-name / message content (+ shreds encrypted email/tokens). Person becomes unidentifiable; relationships + counts stay intact. Cleaner in the rebuild: an **internal surrogate key** for FKs so anonymization never touches the relationship graph.

## Retention
- **Data is stored permanently.** No auto-purge, no retention windows, no age-out, never tiered. Chat logs, events, stats, and audit rows are kept indefinitely.
- **The only deletion is manual GDPR erasure-on-request** — the subject (or a controller on their behalf) asks, and the erasure flow crypto-shreds the subject DEK + irreversibly anonymizes their PII. Nothing is removed on a timer.

## Data-subject rights UX
- **Self-service, automated "my-data" page:** export + delete, no human in the loop.
- **Export = machine-readable JSON** (data portability).

## Web / cookies (SaaS)
- **Essential-only, no tracking cookies** → no consent banner. Privacy by default. (If analytics ever needed, use cookieless.)

## Hosting / residency (SaaS)
- **EU-region** hosting — GDPR-native, data stays in the EU.

## Controller / processor roles
- **SaaS:** NoMercy Labs = **processor**; the streamer = **controller** of their channel's data. Requires a DPA + **sub-processor disclosure** (Twitch, hosting provider, etc.).
- **Self-host:** the operator is **both controller and processor**; NoMercy Labs is neither. The software *provides* the GDPR tooling (export, erasure, audit); the self-hoster *operates* it and carries the legal responsibility.

## Audit & breach
- Privileged / cross-tenant access (Plane C IAM) is **logged** (who / what / when / why). Erasure + export actions are themselves audited.
- **SaaS:** documented breach-notification process (72-hour GDPR window). **Self-host:** operator's responsibility, with logs/tooling to support it.

---

<!-- merged-from: design/2026-06-16-event-store.md | last change 2026-09-30 -->

# Event Store & Replay — Design (implemented; spec/event-store.md is the contract)

Source: design dialogue 2026-06-16. An append-only event journal (event sourcing, pragmatically scoped).

## What
- An **append-only journal** persists every EventSub message + domain event — immutable, ordered, per-tenant.
- **Read models / projections** (analytics, leaderboards, viewer profiles, currency balances) are derived from the journal **and independently persisted** — so normal operation never requires a replay.

## Why (the three wins + more)
- **Backfill:** a new feature replays history → starts with full data, never empty.
- **DR / reinstall:** the journal is the source of truth — replay to rebuild read models after failure.
- **Retrigger / heal:** a handler or widget that missed/failed an event → re-emit those events to recover.
- **Audit:** the journal is a complete, immutable audit trail (GDPR accountability) for free.
- **Correctness:** the currency ledger becomes a true transaction log (balance = fold over events).

## Fit with what's built
- Rides the **event-bus adapter:** the journal is a durable subscriber (persist every event); replay = re-publish from the journal (local or federated).
- **Snapshots (optional):** replay/backfill is **occasional** (new-feature backfill or a scheduled backup, never hot-path), so snapshots are a perf nice-to-have, not a requirement — add them only if replay-from-zero ever gets slow.
- **Hot/cold storage (optional):** every event is journaled **permanently** — nothing ages out, expires, or is purged. A hot-recent + cold-archive split is purely an optional storage/perf optimization (cheaper cold tier for old events), **not** a retention or expiry mechanism: cold events stay fully replayable forever.

## GDPR — immutability vs erasure (resolved)
- An append-only PII log can't be row-deleted. **Resolved by crypto-shred:** PII inside events is encrypted with a per-subject key; **erasure destroys the key** → the journal stays immutable, the PII becomes permanently unreadable. Same mechanism as token erasure — the designs compose.
- Prefer keeping raw PII out of event bodies (store IDs/refs; PII in the erasable store) where practical.

## Schema evolution
- Events are **versioned**; replay applies **upcasters** (transform old event versions → current) so historical events stay replayable as schemas evolve.

## Scope discipline (pragmatic, not dogmatic)
- Event-source where it earns its keep: **EventSub ingest, analytics, economy ledger, moderation/audit, compliance.**
- Plain CRUD config (settings, etc.) stays plain CRUD — don't force everything through the journal (YAGNI).

---

<!-- merged-from: design/spec/gdpr-crypto.md | last change 2026-09-30 -->

# Interface Specification — `gdpr-crypto` Subsystem

**Status:** Implementable spec. Code from this directly.
**Area:** crypto-shred service · per-subject DEK lifecycle (`CryptoKey`) · key-vault adapter (local-AES / envelope-KMS) · surrogate-key anonymization map · erasure requests + audit · consent · AES-256-GCM + HKDF primitives.
**Grounding:** LOCKED schema (`2026-06-16-database-schema.md` Domains O + Q, §5 GDPR story) · `2026-06-16-gdpr-and-data.md` · `2026-06-16-stack-and-dependencies.md` (Crypto/secrets decision) · `2026-06-16-decisions-resolved.md` (#10: O(1) ciphertext crypto-shred plus row-scrub, both in scope and specified here).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, NO MediatR/Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK = `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **Extends, does not duplicate.** The live `IEncryptionService` (`NomNomzBot.Application.Common.Interfaces`, AES-CBC, key=`SHA256(rawKey)`, no MAC, no AAD — cross-tenant transplant defect) and live `IGdprService` (`NomNomzBot.Application.Services`, string-id, no DEK/audit) are **superseded** by the interfaces below. The live `DeletionAuditLog` (`int` PK) is replaced by `ComplianceAuditLog` (O.10). `IEncryptionService` is **retired** — no code references it any more; `IFieldCipher` + `ITokenProtector` replace it. New tenant-scoped entities widen to `BroadcasterId : Guid` per the locked `ITenantScoped` widening (schema §1.1) — this subsystem MUST be written against `Guid`, not the current `string` `ITenantScoped`.

---

## 1. Entities

All owned by this subsystem (locked schema — field detail lives there, referenced by section, **not redefined**). Surrogate PK `Id : Guid` (UUIDv7) unless noted `bigint` (append-only). Every column's PII class (`[PII-hash]`/`[PII-scrub]`/`[PII-shred]`/`[PII-S9]`) is per schema §1.5.

| Entity | Schema § | Key fields (type) | Role in this subsystem |
|---|---|---|---|
| `CryptoKey` | Q.1 | `Id Guid` PK · `KeyScope string(20)` (`tenant`\|`subject`\|`platform`) · `BroadcasterId Guid?` · `SubjectIdHash string(64)?` · `WrappedKeyMaterial text?` (DEK ciphertext wrapped by KEK; never plaintext) · `KekReference string(255)?` · `Provider string(20)` (`kms_envelope`\|`local_aes`) · `Algorithm string(30)` (`AES-256-GCM`) · `Status string(20)` (`active`\|`rotating`\|`destroyed`) · `DestroyedAt timestamp?` · `ErasureRequestId Guid?` (FK→`ErasureRequest`) · `RotatedFromKeyId Guid?` (FK self) | The DEK registry. Destroy a row = crypto-shred O(1). FK target of `Users.SubjectKeyId`, `IamPrincipals.SubjectKeyId`, `IntegrationTokens.EncryptionKeyId`, `EventJournal.SubjectKeyId`, `EventSubjectKey.SubjectKeyId`, `EventSnapshot.SubjectKeyId`, `ConsentRecords.SubjectKeyId`, `Subscriptions.SubjectKeyId`, `TtsConfig.SubjectKeyId`. |
| `KeyUsageBinding` | Q.2 | `Id bigint` PK · `CryptoKeyId Guid` (FK→`CryptoKey`) · `ResourceTable string(100)` · `ResourceColumn string(100)` · `BroadcasterId Guid?` · **UNIQUE** `(CryptoKeyId, ResourceTable, ResourceColumn)` | Inventory of which table/column is encrypted under each DEK. Feeds `ComplianceAuditLog.KeysShredded` and shred-impact reporting. |
| `EventSubjectKey` | O.1a | `Id Guid` PK · `EventId Guid` (FK→`EventJournal.EventId`, Unique target) · `BroadcasterId Guid?` · `SubjectIdHash string(64)` · `SubjectKeyId Guid` (FK→`CryptoKey`) · `Role string(20)?` (`gifter`\|`recipient`\|`raider`\|`raided`) · **UNIQUE** `(EventId, SubjectKeyId)` | Per-subject DEK link for multi-subject events (gift sub / raid) so erasing one subject shreds only their payload slice. |
| `ConsentRecords` | O.5 | `Id Guid` PK · `BroadcasterId Guid?` (null = platform-wide ToS) · `SubjectUserId Guid` (FK→`Users`) · `SubjectKeyId Guid` (FK→`CryptoKey`) · `SubjectIdHash string(64)` · `ConsentType string(50)` · `Status string(20)` (`granted`\|`withdrawn`\|`expired`) · `LawfulBasis string(30)` (`consent`\|`contract`\|`legitimate_interest`) · `ConsentVersion string(20)?` · `Source string(50)?` · `IpAddressCipher string(255)?` **[PII-shred]** · `GrantedAt` · `WithdrawnAt?` · `ExpiresAt?` · **UNIQUE** `(BroadcasterId, SubjectUserId, ConsentType)` | Authoritative consent / lawful-basis ledger. `ConsentType` ∈ `tos_privacy`\|`age_18_gambling`\|`pronoun_special_category`\|`leaderboard_opt_in`\|`marketing`. |
| `ErasureRequest` | O.6 | `Id Guid` PK · `SubjectUserId Guid` (FK→`Users`) · `SubjectKeyId Guid` (FK→`CryptoKey`) · `SubjectIdHash string(64)` · `BroadcasterId Guid?` · `RequestType string(20)` (`erasure`\|`export`\|`opt_out`) · `RequestedBy string(20)` (`self_service`\|`broadcaster`\|`platform_iam`) · `Status string(20)` (`pending`\|`running`\|`completed`\|`failed`\|`cancelled`) · `Scope string(20)` (`deployment`\|`instance`\|`channel`) · `CryptoShredApplied bool` · `AnonymizationApplied bool` · `ExportLocation string(2048)?` · `ExportFormat string(20)?` · `RowsAffected int` · `FailureReason text?` · `RequestedAt` · `CompletedAt?` | Lifecycle of erasure/export/opt-out requests; drives the self-service my-data page. |
| `ComplianceAuditLog` | O.10 | `Id bigint` PK **[APPEND-ONLY]** · `RequestType string(20)` (`erasure`\|`export`\|`consent_change`) · `ErasureRequestId Guid?` (FK) · `SubjectIdHash string(64)` · `BroadcasterId Guid?` · `RequestedBy string(20)` (`self_service`\|`broadcaster`\|`platform_iam`\|`system`) · `TablesAffected text` **[VC:JSON]** `List<string>` · `RowsAffected int` · `KeysShredded int` · `Outcome string(20)` (`completed`\|`partial`\|`failed`) · `CompletedAt` | Append-only audit for erasure/export/consent. Retains only the **hashed** subject id, never reversible PII. Supersedes `DeletionAuditLog`. |

**Shared by subsystem, not owned:** `Users.SubjectKeyId` / `Users.IsAnonymized` / `Users.TwitchUserId` (A.1), `Users.PronounId` (A.1, [PII-S9]), `IntegrationTokens.EncryptionKeyId`/`CipherText`/`Nonce` (E.2), `EventJournal.SubjectKeyId`/`Payload`/`PayloadIsEncrypted` (O.1), `EventSnapshot.SubjectKeyId` (O.2), `Subscriptions.SubjectKeyId` (Domain N), `TtsConfig.SubjectKeyId` (P.1), `AuthSessions.IpAddressCipher` (A.3), `IamAuditLog.SourceIpCipher` (O.9), `AppSetting.SecureValueCipher` (P.11). This subsystem reads/writes those columns through the services below; the owning subsystems define the rows.

---

## 2. Domain events

Published via existing `NomNomzBot.Domain.Interfaces.IEventBus` (no MediatR). Five events, each a `sealed class` inheriting `DomainEventBase` (`BroadcasterId` rides on the base; platform-wide requests leave the `Guid.Empty` sentinel), in `NomNomzBot.Domain.Identity.Events` (`NomNomzBot.Domain/Identity/Events/GdprEvents.cs`). They drive `ComplianceAuditLog` projections, SignalR my-data-page updates, and downstream cache/session invalidation. Payloads carry only the **hashed** subject id (never raw Twitch id / username), so the events survive the erasure they report. There are no DEK-lifecycle events (created / rotated / destroyed): no consumer exists, so none are published.

```csharp
namespace NomNomzBot.Domain.Identity.Events;

public sealed class SubjectErasureRequestedEvent : DomainEventBase
{
    public required Guid ErasureRequestId { get; init; }
    public required Guid SubjectUserId { get; init; }
    public required string SubjectIdHash { get; init; }
    public required string RequestType { get; init; }
    public required string RequestedBy { get; init; }
    public required string Scope { get; init; }
}

public sealed class SubjectErasureCompletedEvent : DomainEventBase
{
    public required Guid ErasureRequestId { get; init; }
    public required Guid SubjectUserId { get; init; }
    public required string SubjectIdHash { get; init; }
    public required bool CryptoShredApplied { get; init; }
    public required bool AnonymizationApplied { get; init; }
    public required int KeysShredded { get; init; }
    public required int RowsAffected { get; init; }
}

public sealed class SubjectErasureFailedEvent : DomainEventBase
{
    public required Guid ErasureRequestId { get; init; }
    public required Guid SubjectUserId { get; init; }
    public required string SubjectIdHash { get; init; }
    public required string FailureReason { get; init; }
}

public sealed class SubjectDataExportedEvent : DomainEventBase
{
    public required Guid ErasureRequestId { get; init; }
    public required Guid SubjectUserId { get; init; }
    public required string SubjectIdHash { get; init; }
    public required string ExportFormat { get; init; }
    public required string ExportLocation { get; init; }
    public required int RowsAffected { get; init; }
}

public sealed class ConsentChangedEvent : DomainEventBase
{
    public required Guid ConsentRecordId { get; init; }
    public required Guid SubjectUserId { get; init; }
    public required string SubjectIdHash { get; init; }
    public required string ConsentType { get; init; }
    public required string Status { get; init; }
    public required string LawfulBasis { get; init; }
    public string? ConsentVersion { get; init; }
}
```

---

## 3. Service interface(s)

Layer placement: interfaces in `NomNomzBot.Application/Common/Interfaces/Crypto/` (vault primitives) and `NomNomzBot.Application/Services/` (use-case services, matching existing `IGdprService` location). Impls in `NomNomzBot.Infrastructure/Services/Security/` (crypto) and `NomNomzBot.Infrastructure/Services/Application/` (use cases). All async, `CancellationToken cancellationToken = default` last, `Result`/`Result<T>` returns. Persistence via `IApplicationDbContext` + `IUnitOfWork` (transaction boundary), never raw `DbContext` in callers above Infrastructure.

### 3.1 `IKeyVault` — KEK custody adapter (profile-selected)

`NomNomzBot.Application/Common/Interfaces/Crypto/IKeyVault.cs`. Wraps/unwraps the 32-byte DEK with the deployment's KEK. Two impls (§7). Operates on raw key bytes only; knows nothing of EF/rows.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Crypto;

public interface IKeyVault
{
    string Provider { get; } // "local_aes" | "kms_envelope" — written to CryptoKey.Provider.

    // Wraps a freshly generated 32-byte DEK under the active KEK. Returns wrapped ciphertext +
    // the KEK reference to persist in CryptoKey.WrappedKeyMaterial/KekReference. No DB write.
    Task<Result<WrappedKey>> WrapAsync(ReadOnlyMemory<byte> dataEncryptionKey, CancellationToken cancellationToken = default);

    // Unwraps WrappedKeyMaterial back to the 32-byte DEK for in-process AEAD. The returned buffer
    // is caller-zeroed via CryptographicOperations.ZeroMemory after use. No DB write.
    Task<Result<byte[]>> UnwrapAsync(string wrappedKeyMaterial, string? kekReference, CancellationToken cancellationToken = default);
}
```

### 3.2 `IFieldCipher` — AEAD data-plane primitive (replaces `IEncryptionService`)

`NomNomzBot.Application/Common/Interfaces/Crypto/IFieldCipher.cs`. AES-256-GCM, `tagSizeInBytes:16`, 96-bit random nonce per call, **AAD = `tenantId‖provider‖tokenType‖keyVersion`** (anti-transplant per stack doc). Stateless; takes the unwrapped DEK explicitly. No DB.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Crypto;

public interface IFieldCipher
{
    // Encrypts plaintext under the supplied DEK. AAD binds the ciphertext to its row context so a
    // blob cannot be transplanted to another tenant/provider/token-type/key-version. Returns base64
    // ciphertext + base64 nonce to persist (e.g. IntegrationTokens.CipherText/Nonce).
    Result<CipherPayload> Encrypt(ReadOnlySpan<byte> dataEncryptionKey, string plaintext, CipherAad aad);

    // Decrypts; fails closed (Result.Failure "DECRYPT_FAILED") on tag mismatch / AAD mismatch /
    // tampering — never throws to the caller.
    Result<string> Decrypt(ReadOnlySpan<byte> dataEncryptionKey, CipherPayload payload, CipherAad aad);
}
```

### 3.3 `IKdf` — HKDF subkey derivation primitive

`NomNomzBot.Application/Common/Interfaces/Crypto/IKdf.cs`. HKDF-SHA256 for purpose-separated subkeys from a master/DEK (e.g. per-column separation). Stateless; in-box `System.Security.Cryptography.HKDF`. No DB.

```csharp
namespace NomNomzBot.Application.Common.Interfaces.Crypto;

public interface IKdf
{
    // Derives a length-byte subkey from inputKeyMaterial bound to a purpose label (info) + salt.
    // Pure function over in-box HKDF.DeriveKey; no allocation of secrets beyond the return buffer.
    Result<byte[]> DeriveKey(ReadOnlySpan<byte> inputKeyMaterial, ReadOnlySpan<byte> salt, string purpose, int length);
}
```

### 3.4 `ISubjectKeyService` — per-subject/tenant DEK lifecycle (`CryptoKey`)

`NomNomzBot.Application/Services/ISubjectKeyService.cs`. Owns `CryptoKey` + `KeyUsageBinding` rows. Composes `IKeyVault` + `IFieldCipher`. The only component that materializes plaintext DEKs (transiently, zeroed after use).

```csharp
namespace NomNomzBot.Application.Services;

public interface ISubjectKeyService
{
    // Generates a 32-byte DEK (RandomNumberGenerator), wraps via IKeyVault, persists an `active`
    // CryptoKey (KeyScope/BroadcasterId/SubjectIdHash set), saves via IUnitOfWork, emits
    // DataEncryptionKeyCreated. Idempotent per (KeyScope, BroadcasterId, SubjectIdHash) — returns the
    // existing active key if one is present.
    Task<Result<Guid>> GetOrCreateSubjectKeyAsync(Guid subjectUserId, string subjectIdHash, CancellationToken cancellationToken = default);
    Task<Result<Guid>> GetOrCreateTenantKeyAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task<Result<Guid>> GetOrCreatePlatformKeyAsync(string purpose, CancellationToken cancellationToken = default);

    // Encrypts plaintext under the named DEK: loads CryptoKey, unwraps via vault, AEAD-encrypts via
    // IFieldCipher with the supplied AAD, returns CipherPayload to persist. Records/asserts a
    // KeyUsageBinding for (cryptoKeyId, resourceTable, resourceColumn). Fails CLOSED if Status != active.
    Task<Result<CipherPayload>> ProtectAsync(Guid cryptoKeyId, string plaintext, CipherAad aad, string resourceTable, string resourceColumn, CancellationToken cancellationToken = default);

    // Decrypts a CipherPayload under the named DEK. Returns Failure "KEY_DESTROYED" when the DEK was
    // crypto-shredded (Status=destroyed) — the GDPR guarantee surfaced to callers, not an exception.
    Task<Result<string>> UnprotectAsync(Guid cryptoKeyId, CipherPayload payload, CipherAad aad, CancellationToken cancellationToken = default);

    // Rotates a DEK: generates a successor (RotatedFromKeyId set), re-encrypts every row inventoried
    // in KeyUsageBinding under one IUnitOfWork transaction, flips old Status active→rotating→(retained),
    // emits DataEncryptionKeyRotated. Old key NOT destroyed (rotation ≠ shred).
    Task<Result<Guid>> RotateKeyAsync(Guid cryptoKeyId, CancellationToken cancellationToken = default);

    // CRYPTO-SHRED (O(1)). Sets Status=destroyed, nulls WrappedKeyMaterial, sets DestroyedAt +
    // ErasureRequestId, in one transaction. All ciphertext under the DEK becomes permanently
    // unreadable (incl. backups). Emits DataEncryptionKeyDestroyed. Idempotent on already-destroyed.
    Task<Result> DestroyKeyAsync(Guid cryptoKeyId, Guid erasureRequestId, CancellationToken cancellationToken = default);

    // Resolves every DEK to shred for a subject: Users.SubjectKeyId + EventSubjectKey (multi-subject)
    // + tenant/platform keys bound via KeyUsageBinding. Read-only planning step for the erasure pipeline.
    Task<Result<IReadOnlyList<Guid>>> ResolveSubjectKeysAsync(Guid subjectUserId, string subjectIdHash, CancellationToken cancellationToken = default);
}
```

### 3.5 `ISurrogateKeyAnonymizer` — surrogate-key anonymization map

`NomNomzBot.Application/Services/ISurrogateKeyAnonymizer.cs`. Implements schema §5 step 1 (hash-in-place + scrub) over the surrogate FK graph. The "anonymization map" = the deterministic, keyed hash from raw Twitch id → `SubjectIdHash`, applied consistently everywhere at once. Never touches FKs (all reference `Users.Id`).

```csharp
namespace NomNomzBot.Application.Services;

public interface ISurrogateKeyAnonymizer
{
    // Computes the deterministic keyed hash (HMAC-SHA256 under a platform pepper) of a raw Twitch id.
    // Pure; the same id always maps to the same 64-hex SubjectIdHash so joins/aggregates stay linked
    // post-erasure while the person is unidentifiable. NOT reversible pseudonymization.
    Result<string> ComputeSubjectIdHash(string twitchUserId);

    // Hashes Users.TwitchUserId + every denormalized *TwitchUserId, scrubs Username/UsernameNormalized/
    // DisplayName/NickName + all snapshot columns (located via per-table (BroadcasterId,SubjectUserId)
    // indexes — indexed, not full-scan), nulls PronounId+AltPronounId ([PII-S9]), deletes the subject's
    // ViewerData (G.14) rows by ViewerUserId (per-viewer custom data is the subject's personal data), sets
    // Users.IsAnonymized=true. Runs inside the caller's transaction (no SaveChanges/commit here). Returns
    // affected table+row counts.
    Task<Result<AnonymizationReport>> AnonymizeSubjectAsync(Guid subjectUserId, string subjectIdHash, Guid? broadcasterId, CancellationToken cancellationToken = default);
}
```

### 3.6 `IConsentService` — consent / lawful-basis ledger

`NomNomzBot.Application/Services/IConsentService.cs`. Owns `ConsentRecords`. Enforces the unique `(BroadcasterId, SubjectUserId, ConsentType)` (latest-wins on the single active row).

> **Inferences never reach this ledger.** The 18+ gambling gate (`economy.md` §3.6) may pass an adult through by *inferring* adulthood from immutable Twitch facts (account age ≥ threshold, or `type ∈ {staff,admin,global_mod}`). Such an inference is recorded **only** in the `ViewerAgeConsents` (K.8) cache with `ConfirmationMethod=inferred_*` and `LawfulBasis=legitimate_interest` — it is **never** written here as a `ConsentRecords(age_18_gambling, granted, consent)` row, and `HasActiveConsentAsync` therefore returns it `false`. This keeps `ConsentRecords` meaning strictly "the human affirmatively consented".

```csharp
namespace NomNomzBot.Application.Services;

public interface IConsentService
{
    // Upserts the single active consent row to Status=granted (sets LawfulBasis/Version/Source,
    // encrypts proof-of-consent IP into IpAddressCipher under the subject DEK). Saves, emits
    // ConsentChanged. Required (Status=granted, LawfulBasis=consent) before any [PII-S9] special-category
    // use (e.g. pronouns). NOTE: age_18_gambling is regular personal data, NOT special-category — and the
    // economy 18+ toggle is optional/off-by-default over fun-money (economy.md §3.5), so it is NOT gated
    // on this; that self-confirm path uses GrantAsync only when a streamer opts the toggle in.
    Task<Result<ConsentRecordDto>> GrantAsync(GrantConsentRequest request, CancellationToken cancellationToken = default);

    // Flips the active row Status→withdrawn (sets WithdrawnAt). Saves, emits ConsentChanged. Called
    // standalone or as erasure step 5.
    Task<Result> WithdrawAsync(Guid subjectUserId, Guid? broadcasterId, string consentType, CancellationToken cancellationToken = default);

    // Deterministic read of THE active consent for the gate (e.g. age_18_gambling): true only when a
    // granted, non-expired, non-withdrawn row exists. Shape-true (reads Status+ExpiresAt+WithdrawnAt).
    Task<Result<bool>> HasActiveConsentAsync(Guid subjectUserId, Guid? broadcasterId, string consentType, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ConsentRecordDto>>> ListForSubjectAsync(Guid subjectUserId, Guid? broadcasterId, CancellationToken cancellationToken = default);
}
```

### 3.7 `IErasureService` — erasure/export/opt-out orchestrator (supersedes `IGdprService`)

`NomNomzBot.Application/Services/IErasureService.cs`. Drives the self-service my-data page. Orchestrates the schema §5 erasure procedure as one `IUnitOfWork` transaction: anonymize (3.5) → crypto-shred (3.4) → revoke auth → scrub residual IP → withdraw consent (3.6) → audit. Writes `ErasureRequest` + `ComplianceAuditLog`.

```csharp
namespace NomNomzBot.Application.Services;

public interface IErasureService
{
    // Creates an ErasureRequest (RequestType=erasure, Status=pending→running), emits
    // SubjectErasureRequested, then executes §5 steps 1-6 in ONE transaction: anonymize FK-safe,
    // DestroyKeyAsync over ResolveSubjectKeysAsync, revoke RefreshTokens/AuthSessions by UserId, scrub
    // residual IP (AuthSessions/ConsentRecords/IamAuditLog), withdraw consent, write ComplianceAuditLog
    // (SubjectIdHash/TablesAffected/RowsAffected/KeysShredded). Sets CryptoShredApplied/AnonymizationApplied,
    // Status=completed, emits SubjectErasureCompleted. On any failure: rollback, Status=failed,
    // FailureReason, emit SubjectErasureFailed. Idempotent on already-anonymized subjects.
    Task<Result<ErasureRequestDto>> RequestErasureAsync(RequestErasureRequest request, CancellationToken cancellationToken = default);

    // Creates an ErasureRequest (RequestType=export), produces machine-readable JSON (ExportFormat=json,
    // Newtonsoft.Json) of all the subject's personal data (profile, chat, redemptions, TTS usage,
    // moderation, consents — decrypting [PII-shred] via UnprotectAsync), writes it to ExportLocation,
    // emits SubjectDataExported + ComplianceAuditLog(export). Read-only w.r.t. subject data.
    Task<Result<DataExportDto>> RequestExportAsync(RequestExportRequest request, CancellationToken cancellationToken = default);

    // Opt-out (legitimate-interest withdrawal for viewers): records ErasureRequest(RequestType=opt_out),
    // withdraws marketing/leaderboard consent + flags processing opt-out, audited. No key destruction.
    Task<Result<ErasureRequestDto>> RequestOptOutAsync(RequestOptOutRequest request, CancellationToken cancellationToken = default);

    Task<Result<ErasureRequestDto>> GetRequestAsync(Guid erasureRequestId, CancellationToken cancellationToken = default);
    Task<Result<PagedList<ErasureRequestDto>>> ListRequestsAsync(PaginationParams pagination, Guid? broadcasterId, CancellationToken cancellationToken = default);
}
```

### 3.8 `IDekRotationService` — root-key (KEK) rotation

`NomNomzBot.Application/Services/IDekRotationService.cs`; impl `DekRotationService` (`NomNomzBot.Infrastructure/Platform/Security/`, scoped). This is the **root-key** rotation, distinct from `ISubjectKeyService.RotateKeyAsync` (which mints a successor DEK). When the operator changes `Encryption:Key`, `RotateAllDeksAsync(previousRootKey, currentRootKey)` walks every non-destroyed `CryptoKey` and re-wraps its DEK from the previous root key to the current one, so the change does not orphan every stored secret. Only the outer KEK-wrap layer changes: the DEKs and the ciphertext they seal are untouched, so no leaf ciphertext is re-encrypted.

- For each DEK the pass tries the current key first (already rotated: counted as `AlreadyCurrentCount`, left untouched), then the previous key (re-wrapped and persisted as `RewrappedCount`). It is idempotent.
- Each re-wrap persists individually and transactionally. A DEK that unwraps under neither key is reported as a `DekRotationFailure(CryptoKeyId, Reason)` in `Failures`; one failure never aborts the others.
- It returns `Result<DekRotationSummary>`; `VALIDATION_FAILED` when either key is blank. Both keys are base64-encoded 32-byte AES keys.
- Route: `POST /api/v1/admin/security/rotate-encryption-key` on `AdminController`, body `RotateEncryptionKeyRequestDto(PreviousKey, CurrentKey)`, gated by `iam:manage`, security-sensitive rate limit.

---

## 4. DTOs / contracts

`NomNomzBot.Application/Contracts/Gdpr/` (use-case DTOs) and `NomNomzBot.Application/Common/Models/Crypto/` (primitive value objects). All `record`s, Newtonsoft.Json for serialization. Enum-like fields are validated strings matching the schema `[VC:enum]` sets.

### 4.1 Crypto primitive value objects (`Common/Models/Crypto/`)

```csharp
namespace NomNomzBot.Application.Common.Models.Crypto;

public sealed record WrappedKey(string WrappedKeyMaterial, string? KekReference, string Provider);

public sealed record CipherPayload(string CipherText, string Nonce); // both base64; map to *.CipherText/*.Nonce

// AAD = tenantId‖provider‖tokenType‖keyVersion (anti-transplant). KeyVersion = CryptoKey.KeyVersion (schema Q.1).
public sealed record CipherAad(string TenantId, string Provider, string TokenType, string KeyVersion);
```

### 4.2 Request DTOs

```csharp
namespace NomNomzBot.Application.Contracts.Gdpr;

public sealed record GrantConsentRequest(
    Guid SubjectUserId, Guid? BroadcasterId, string ConsentType, string LawfulBasis,
    string? ConsentVersion, string? Source, string? ProofOfConsentIp);

public sealed record RequestErasureRequest(
    Guid SubjectUserId, Guid? BroadcasterId, string RequestedBy, string Scope);

public sealed record RequestExportRequest(
    Guid SubjectUserId, Guid? BroadcasterId, string RequestedBy);

public sealed record RequestOptOutRequest(
    Guid SubjectUserId, Guid? BroadcasterId, string RequestedBy);
```

### 4.3 Response DTOs

```csharp
namespace NomNomzBot.Application.Contracts.Gdpr;

public sealed record ConsentRecordDto(
    Guid Id, Guid? BroadcasterId, Guid SubjectUserId, string ConsentType, string Status,
    string LawfulBasis, string? ConsentVersion, DateTime GrantedAt, DateTime? WithdrawnAt, DateTime? ExpiresAt);

public sealed record ErasureRequestDto(
    Guid Id, Guid SubjectUserId, string SubjectIdHash, Guid? BroadcasterId, string RequestType,
    string RequestedBy, string Status, string Scope, bool CryptoShredApplied, bool AnonymizationApplied,
    int RowsAffected, string? ExportLocation, string? ExportFormat, string? FailureReason,
    DateTime RequestedAt, DateTime? CompletedAt);

public sealed record DataExportDto(
    Guid ErasureRequestId, string ExportFormat, string ExportLocation, long SizeBytes,
    int RowsAffected, DateTime GeneratedAt);

// Internal report shapes (service returns; not all surfaced via HTTP)
public sealed record AnonymizationReport(int TablesAffectedCount, int RowsAffected, IReadOnlyList<string> TablesAffected);
```

---

## 5. Controller endpoints

`NomNomzBot.Api/Controllers/V1/`. Two controllers. All inherit `BaseController` (returns `StatusResponseDto<T>` via `ResultResponse`). Class-level `[ApiVersion("1.0")]`.

**Role gate** — **Gate-1** is `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2 (management)** is `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)`, which enforces the per-route floor named in the action-key column before the service call (403 `FORBIDDEN` when below); its keys are seeded global `ActionDefinitions` (schema B.3), and a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. **Plane-C (platform) rows** are gated instead by `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, ...)` against the seeded global `IamPermissions` (schema C.1) — a separate vocabulary from Gate-2 `ActionDefinitions`; the ASP.NET `[Authorize(Policy="<key>")]` policy name **is** the `IamPermissions` key verbatim (e.g. `[Authorize(Policy = "audit:read")]`). The self-service `GdprController` rows are Gate-1-only, scoped to the JWT `sub` (the subject acts solely on their own data). (The legacy `[Authorize(Roles = "admin")]` attribute is the live code being replaced — it is not the gate.) Plane-C IAM permission gating per gdpr-and-data §audit.

### 5.1 `GdprController` — self-service my-data plane (subject's own data)

Route `api/v{version:apiVersion}/gdpr`. `[Authorize]` (any authenticated principal); subject id is derived from the JWT `sub` (Gate-1: never from request body), so the subject can only act on **their own** data. Tenant context from JWT.

| Verb | Route | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `GET` | `/gdpr/export` | — | `StatusResponseDto<DataExportDto>` | self (JWT `sub`) · machine-readable JSON download |
| `GET` | `/gdpr/erasure/preview` | — | `StatusResponseDto<ErasurePreviewDto>` | self · counted, read-only preview of what erasure would destroy |
| `POST` | `/gdpr/erasure` | `RequestErasureRequest` (SubjectUserId forced to JWT `sub`) | `StatusResponseDto<ErasureRequestDto>` | self · `RequestedBy=self_service` |
| `POST` | `/gdpr/opt-out` | `RequestOptOutRequest` (self) | `StatusResponseDto<ErasureRequestDto>` | self |
| `GET` | `/gdpr/requests` | `[FromQuery] PageRequestDto` | `PaginatedResponse<ErasureRequestDto>` | self · own requests only |
| `GET` | `/gdpr/requests/{id:guid}` | — | `StatusResponseDto<ErasureRequestDto>` | self · own request |
| `GET` | `/gdpr/consents` | — | `StatusResponseDto<IReadOnlyList<ConsentRecordDto>>` | self |
| `POST` | `/gdpr/consents` | `GrantConsentRequest` (self) | `StatusResponseDto<ConsentRecordDto>` | self |
| `DELETE` | `/gdpr/consents/{consentType}` | — | `StatusResponseDto<object>` | self (withdraw) |

### 5.2 `ComplianceController` — operator/admin plane (Plane-C IAM)

Route `api/v{version:apiVersion}/compliance`. All rows are **platform** (Plane-C IAM), gated by the named permission key per the role-gate preamble above. Broadcaster-initiated erasure (controller of their channel). Cross-tenant/privileged actions are themselves audited (`ComplianceAuditLog` / `IamAuditLog`). Erasure and export are gated on `compliance:erasure`, a destructive-action key distinct from the support-visit `tenant:access`: holding `tenant:access` alone does not permit erasure or export. The audit views gate on `audit:read`.

| Verb | Route | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `GET` | `/compliance/erasure/preview` | `[FromQuery] subjectUserId, broadcasterId?` | `StatusResponseDto<ErasurePreviewDto>` | platform · `compliance:erasure` (counted, read-only) |
| `GET` | `/compliance/export` | `[FromQuery] subjectUserId, broadcasterId?` | `StatusResponseDto<DataExportDto>` | platform · `compliance:erasure` (`RequestedBy=platform_iam`) |
| `POST` | `/compliance/erasure` | `RequestErasureRequest` (`RequestedBy=broadcaster`\|`platform_iam`) | `StatusResponseDto<ErasureRequestDto>` | platform · `compliance:erasure` |
| `GET` | `/compliance/erasure` | `[FromQuery] PageRequestDto, broadcasterId?, status?, requestType?` | `PaginatedResponse<ErasureRequestDto>` | platform · `audit:read` |
| `GET` | `/compliance/erasure/summary` | — | `StatusResponseDto<ErasureRequestSummaryDto>` | platform · `audit:read` (requests counted by status) |

---

## 6. Pipeline actions

**None.** This subsystem exposes no `ICommandAction`. Consent gating consumed by other pipeline actions (e.g. an economy gambling action) is read via `IConsentService.HasActiveConsentAsync` from within *those* actions; it is not itself a pipeline block. Crypto is invoked by integration/token services, not by the pipeline engine.

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`), beside the existing `// Security` and `// GDPR` blocks. Lifetimes match the existing pattern: stateless crypto primitives = singleton; row-touching use-case services = scoped (consume `IApplicationDbContext`/`IUnitOfWork`).

```csharp
// Crypto primitives (stateless, singleton — in-box System.Security.Cryptography)
services.AddSingleton<IFieldCipher, AesGcmFieldCipher>();
services.AddSingleton<IKdf, HkdfSha256Kdf>();

// Key-vault adapter — profile-selected by DeploymentProfile.TokenVault
//   local_aes  -> root KEK custodied in the OS-native secure store (DPAPI / Keychain / libsecret),
//                 encrypted-file (0600) or env-KEK fallback only when headless   (lite / self-host default)
//   kms_envelope -> Azure.Security.KeyVault.Keys (SaaS; EU Managed-HSM)  -- loaded ONLY in this branch
if (profile.TokenVault == TokenVaultKind.KmsEnvelope)               // profile = resolved DeploymentProfileSnapshot
    services.AddSingleton<IKeyVault, AzureKeyVaultKeyVault>();   // Azure.Security.KeyVault.Keys
else
    services.AddSingleton<IKeyVault, OsSecureStoreKeyVault>();   // zero 3rd-party in the lite binary

// DEK lifecycle + GDPR use-case services (scoped — DbContext/UnitOfWork)
services.AddScoped<ISubjectKeyService, SubjectKeyService>();
services.AddScoped<ISurrogateKeyAnonymizer, SurrogateKeyAnonymizer>();
services.AddScoped<IConsentService, ConsentService>();
services.AddScoped<IErasureService, ErasureService>();           // supersedes IGdprService registration

services.AddScoped<IDekRotationService, DekRotationService>();   // KEK re-wrap pass (§3.8)
```

**Deployment-profile adapter variants** (`IKeyVault`): `OsSecureStoreKeyVault` (lite/self-host — wraps the per-tenant/subject DEKs with a local root KEK whose custody is the **OS-native secure store by default**: Windows Credential Locker/DPAPI · macOS Keychain · Linux libsecret; falls back to an encrypted-file (0600) or operator-provided env KEK **only** on headless hosts with no OS keystore) vs `AzureKeyVaultKeyVault` (SaaS — `WrapKey`/`UnwrapKey` Managed-HSM). Selected by `DeploymentProfile.TokenVault` exactly as DB provider / cache / executor are selected. The `kms_envelope` branch is the **only** place the Azure SDK is referenced, so the lite binary carries zero crypto 3rd-parties. **Only the root KEK is OS-custodied; the DEKs + ciphertext live in the DB** — multi-tenant token storage and per-subject crypto-shred require this — so OS custody (root key) and the AES-256-GCM-under-DEK data plane **compose** (envelope encryption), they are not alternatives.

---

## 8. Dependencies (stack doc)

| Dependency | Party | Used for |
|---|---|---|
| `System.Security.Cryptography` (`AesGcm` w/ `tagSizeInBytes:16`, `HKDF`, `RandomNumberGenerator`, `HMACSHA256`, `CryptographicOperations.ZeroMemory`) | 1st/2nd (in-box .NET 10) | `IFieldCipher`, `IKdf`, DEK generation, `SubjectIdHash`, secret zeroization. Glue only — primitives are not hand-rolled. |
| `Azure.Security.KeyVault.Keys` | 2nd (MIT) | `AzureKeyVaultKeyVault` (SaaS `kms_envelope` only) — KEK `WrapKey`/`UnwrapKey`, EU Managed-HSM. |
| `System.Security.Cryptography.ProtectedData` | 2nd (MIT) | The **Windows** OS-native KEK-custody backend in `OsSecureStoreKeyVault` (DPAPI, machine-bound) — the **default** on Windows self-host. macOS Keychain / Linux libsecret are the other backends (P/Invoke, no NuGet); an encrypted-file (0600) or env KEK is the headless fallback. |
| `Microsoft.EntityFrameworkCore` (+ Npgsql / Sqlite provider per profile) | 2nd / 3rd-adjacent | Persistence of all §1 entities via `IApplicationDbContext` + `IUnitOfWork`; EF10 named query filters for soft-delete/tenant. |
| Newtonsoft.Json | (project app-JSON convention) | Export document serialization (`DataExportDto`), `[VC:JSON]` columns (`ComplianceAuditLog.TablesAffected`). |
| `Microsoft.Extensions.Logging` (`ILogger` + `[LoggerMessage]`) + OpenTelemetry | 2nd | Structured audit logging; **never log raw ids/usernames/tokens** — `SubjectIdHash` only. |
| `NomNomzBot.Domain.Interfaces.IEventBus` (in-house) | 1st | Publishing §2 domain events (no MediatR). |

No new 3rd-party dependency beyond what the stack doc already accepts. AES-CBC/`SHA256(rawKey)` of the legacy `EncryptionService` is **removed**.

---

## 9. In-chat self-service erasure (no public HTTP surface)

The primary surface for a viewer's data rights is the signed-in viewer **my-data page** (PRODUCT-ALIGNMENT D4: viewers sign in free to manage their own data, GDPR included), which is the §5.1 `GdprController` (JWT `sub`). Chat is the **no-account path** beside it: many viewers never sign in, and a self-host operator may not expose the bot to the internet at all. So the same rights are exercisable **in chat**, where the issuer is authenticated by the platform itself (the platform-verified issuer id: the Twitch `user-id` IRC tag / EventSub `chatter_user_id`, and the equivalent verified sender id on each other connected platform). This is a thin **alternative surface over the same `IErasureService` use cases** — not a parallel implementation.

**Built-in reserved commands** — resolved by the command engine **before any authored command** (`commands-pipelines.md` §3.2 precedence): a streamer **cannot shadow, override, or disable** them. The data-subject rights floor is always-on (per opt-in/default-deny).

| Trigger (+ aliases) | Maps to | Notes |
|---|---|---|
| `!forgetme` (`!gdpr forget`) | `IErasureService.RequestErasureAsync` (`RequestedBy=self_service`) | Two-step: first call replies with a per-subject confirm token (60s TTL, in-memory); `!forgetme confirm` executes. Irreversible (crypto-shred). |
| `!mydata` (`!gdpr export`) | `IErasureService.RequestExportAsync` | Can't dump JSON into chat: if internet-exposed the bot **whispers a one-time short-TTL link**; on a no-HTTP self-host it records the request and the **operator** (the controller on self-host) furnishes the file. |
| `!gdpr status` | `IErasureService.GetRequestAsync` (subject's latest) | Read-only. |

**Identity & safety (free, by construction):**
- The subject is the **platform-verified issuer** — a command can only ever touch the issuer's *own* data. No `!forgetme @someone`. A mod/broadcaster erasing *another* viewer stays on the audited `ComplianceController` plane (a controller action), never a chat command.
- **Moderation carve-out (MANDATORY).** Erasure MUST NOT clear an active ban/timeout. Art. 17(3) lets the controller retain data needed to enforce safety / defend claims. The §3.7 procedure wipes stats/economy/logs/PII and crypto-shreds the subject DEK **but preserves the moderation record + its minimal justification** (`moderation.md`). Without this, `!forgetme` is one-word ban-evasion.

**Re-entry is the model — no standing opt-out tombstone.** Erasure is point-in-time. After `DestroyKeyAsync` (§3.4) shreds the subject DEK, the subject's prior PII is permanently unreadable (events + backups included), and the bot keeps **no** "this person was forgotten" flag. On the viewer's next chat message or redeem, `GetOrCreateSubjectKeyAsync` (§3.4) finds the prior key `destroyed` (not `active`) and **mints a fresh DEK** → the viewer re-enters as a clean slate; the shredded history stays dead (a new key never resurrects an old one). This is the *natural* behavior of the crypto-shred design — **nothing extra to build, no new schema** (reuses `ErasureRequest(RequestType=erasure)` + key-shred + the §3.5 anonymize/scrub).

**Mandatory informed-re-entry reply.** Because re-entry is automatic, the completion reply MUST state it — that explicit notice is what makes resumed processing **informed** (and so lawful under the legitimate-interest viewer basis, `2026-06-16-gdpr-and-data.md`). The reply has **two parts, split by who owns them:**

1. **The friendly completion copy is customizable by the streamer/brand.** The "done, you're a clean slate" sentence is a streamer-/brand-configurable response template (personality is a product value — they may restyle the sass, swap emoji, translate it). The bot exposes this wording as configurable per channel; a streamer who sets nothing gets the default copy below.
2. **The informed-re-entry clause is MANDATORY and non-removable.** The *"any new message or redeem puts you back in the system"* notice is a **required element the bot always appends** to the configured copy — it is not part of the editable template, cannot be shortened, removed, or disabled, and is the part that makes resumed processing legally informed. The informed-re-entry property therefore holds regardless of how the streamer styles part 1.

Default copy (part 1, customizable) with the always-appended mandatory clause (part 2, fixed):

> 🧹 Done — your data's been sanitized, you're a clean slate. ⚠️ Sending another message or redeeming a reward will put you back into the system. Stay quiet if you want to stay anonymous.

## 10. Decisions (resolved)

- **Crypto-shred completeness.** O(1) ciphertext crypto-shred is the in-scope erasure mechanism. Plaintext `[PII-scrub]` snapshot row-level erasure (`ISurrogateKeyAnonymizer.AnonymizeSubjectAsync`) and multi-subject `EventSubjectKey` handling are part of this subsystem and are fully specified here. Both ship as part of the erasure pipeline (§3.5, §3.7).
- **`ITenantScoped` widens to `Guid`.** This subsystem is written against `Guid` `BroadcasterId`, per the locked schema (§1.1). The widening is the one-time rebuild change owned by the persistence/tenancy slice; it is a build dependency of these signatures.
- **KEK rotation cadence / DataProtection key-ring.** Rotation scheduling is owned by the auth/persistence slices. `IKeyVault` exposes wrap/unwrap only and is intentionally agnostic to KEK rotation cadence; that is a dependency on the auth/persistence slices, not a property of this subsystem.

---

## As-built — erasure pipeline + controllers (2026-07-17, item 23 slice B)

- `GdprController` (Gate-1, subject ALWAYS the JWT sub) + `ComplianceController` (Plane-C:
  `compliance:erasure` / `audit:read` policies) shipped per §5; the legacy `UsersController`
  `{userId}/data-export` + `{userId}/data` routes and `IGdprService`/`GdprService` are RETIRED —
  their three proven behaviors (vault revocation targets only the subject, cross-channel ViewerData
  scrub, bare-profile erasure) live on in `ErasureServiceTests`.
- **Two-phase failure semantics:** the `ErasureRequest` row is written in its own save (phase 1);
  the destructive pipeline runs in ONE `IUnitOfWork` tx with the completed status + `ComplianceAuditLog`
  row inside it (phase 2 — neither exists without the other); on failure the tx rolls back,
  `ChangeTracker.Clear()`, and the surviving request is stamped `failed` with an `Outcome=failed`
  audit row in a separate save. The request row is always queryable.
- `ErasureRequest.SubjectKeyId` is nullable (not every subject holds a DEK); the row carries
  `ReportJson` (the AnonymizationReport). `DataExportDto` carries the Newtonsoft-serialized export
  inline in a `Document` field (no file store); `ListRequestsAsync` gained a `subjectUserId`
  self-scoping filter.
- Consent IPs are NOT sealed (the `ConsentRecord` entity's own doc-comment defers
  `IpAddressCipher`; `ProofOfConsentIp` is accepted but unpersisted — proportionate privacy).
- Opt-out = withdraw marketing/leaderboard consents + `ViewerProfile.IsAnalyticsOptedOut`
  cross-tenant, audited as `consent_change`.
- Crypto-shred resolves `Users.SubjectKeyId` + active subject-scope `CryptoKey` rows by
  `SubjectIdHash`; the full §3.4 widening (`ResolveSubjectKeysAsync`, tenant/platform keys,
  rotation, `KeyUsageBinding`, `EventSubjectKey`) is deferred to a later crypto slice.
  `DeletionAuditLog` remains in place read-only; new writes go to `ComplianceAuditLog`.
- Domain events (`Identity/Events/GdprEvents.cs`): SubjectErasureRequested/Completed/Failed,
  SubjectDataExported, ConsentChanged — hashed subject only.

### As-built addendum — §9 chat built-ins (2026-07-17)

- `!forgetme` (+ `!gdpr forget`): two-step — first call arms a per-subject 60 s in-memory confirm
  window (`ErasureConfirmationTracker`, TimeProvider-driven, self-sweeping) and warns;
  `!forgetme confirm` files the `self_service` erasure. Args can NEVER target another user.
- `!mydata` (+ `!gdpr export`): records the export request and replies with a neutral pointer to the
  dashboard privacy page/operator — the whisper-a-one-time-link path is NOT built (no link/token
  infra; `DataExportDto` carries the document inline), matching §9's no-HTTP self-host branch. No
  PII ever enters chat; `!gdpr status` replies with state words only.
- Reserved semantics: the three built-ins resolve BEFORE any authored command
  (`ChatMessageHandler` short-circuit), skip the disable check, and `SetEnabledAsync` refuses to
  toggle them; `IBuiltinCommand.IsReserved` is a default-interface-member (false). `BuiltinCommandDto`
  is unchanged — no contract churn; the refusal is server-side.
- The completion reply = customizable first part (override → tone → default copy, zero-emoji) + the
  MANDATORY informed-re-entry clause always appended OUTSIDE any template. A `forgetme/done`
  personality slot exists; tone-catalog variations are not yet authored.

### As-built addendum — §3.4 crypto widening (2026-07-17)

- `GetOrCreateTenantKeyAsync`/`GetOrCreatePlatformKeyAsync` share one mint path, idempotent per
  `(KeyScope, BroadcasterId, SubjectIdHash)`; destroyed keys never resurrect. Platform `purpose`
  occupies the `SubjectIdHash` slot (it IS the idempotence identity).
- `ProtectAsync` now carries `resourceTable/resourceColumn` (the old 4-param signature is GONE —
  only 2 production call sites existed) and records a `KeyUsageBinding` on every successful seal.
  `TokenProtector` binds as `envelope:{provider}`/field — its envelope is column-agnostic.
- **Rotation is lazy, not the spec's eager in-tx re-encrypt:** `RotateKeyAsync` mints a FRESH DEK
  successor (`KeyVersion+1`, `RotatedFromKeyId`, active), retires the predecessor to `rotating`
  with material RETAINED, and copies usage bindings atomically. `UnprotectAsync` accepts
  `rotating` keys so old data reads; new writes take the active generation; the shred set keeps
  every generation. Rationale: the service cannot generically rewrite consumers' envelope formats
  (per-row AADs, composite text columns). No DEK-lifecycle events (no consumers exist).
- `ResolveSubjectKeysAsync` = `Users.SubjectKeyId` + all non-destroyed subject-scope generations by
  hash + `EventSubjectKey`-mapped DEKs; shared tenant/platform keys are DELIBERATELY excluded —
  shredding them for one subject would destroy other subjects' data. The erasure shred (step 9) now
  destroys exactly this resolved set.
- **`EventSubjectKey` write seam deferred:** journal payload encryption is not built
  (`PayloadIsEncrypted=false` everywhere), so nothing exists to map at write time; the read side +
  shred coverage are wired and the write seam belongs to the future journal-encryption slice.
- Tables Q.2 `KeyUsageBindings` (unique triple) + O.1a `EventSubjectKey` (unique `(EventId,
  SubjectKeyId)`) shipped with paired migrations `AddKeyUsageAndEventSubjectKey`.

---

<!-- merged-from: design/spec/event-store.md | last change 2026-09-30 -->

# Event Store — Interface Specification

**Status:** Implementable. Code from this directly. No ambiguity intended.
**As-built (2026-09-30):** the append/read core, the bus capture path, projections, upcasting, the sequence allocator, payload encryption, portable export/import, legacy backfill and the projection driver are built. **Not built:** `IReplayService` (§3.4), `ISnapshotStore` + `EventSnapshot` (§3.5), `IEventCryptoShredLinker` (§3.9), `IIdempotencyGuard` (§3.10), the dedicated `EventJournalRepository` (§3.11) and the read/replay/projection-admin routes in §5. Each unbuilt part is marked where it appears and stays as the target design.
**Owner area:** append-only `EventJournal` (per-tenant `StreamPosition`), read-model projections + checkpoints, replay, snapshots, `EventSubjectKeys`, crypto-shred linkage.

**Grounding (read these, do not re-derive):**
- Locked schema — `.claude/docs/design/2026-06-16-database-schema.md` §O (Event Store), §Q (CryptoKey/TenantSequences), §1 (conventions), F.4/F.6/K.3 (read-models that FK the journal).
- Design — `.claude/docs/design/2026-06-16-event-store.md`.
- Stack — `.claude/docs/design/2026-06-16-stack-and-dependencies.md` (Persistence, Distributed cache + pub/sub, Crypto/secrets, Background jobs).
- Resolved baselines — `.claude/docs/design/2026-06-16-decisions-resolved.md` (#8 `IRunOnceGuard`, #10 crypto-shred completeness); both are decided here in §9.

**Binding conventions for every file in this subsystem:**
- Namespace `NomNomzBot.*`. `.NET 10 / C# 14 / EF Core 10`. File-scoped namespaces. `Nullable` enabled. Async all the way (no `.Result`/`.Wait()`).
- `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`) over exceptions/null. Never return null.
- Repository + `IUnitOfWork`; no raw `DbContext` in controllers. DI via typed interfaces. No MediatR, no Roslyn.
- App JSON serialization = **Newtonsoft.Json** (per task convention; matches `[VC:JSON]` columns in the schema).
- Surrogate guid PKs via `Guid.CreateVersion7()`. **Exception (binding here):** journals/logs/snapshots use `bigint` identity PKs (`Id`), per schema §1.1. Twitch ids are indexed attribute columns.
- Tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`). **`ITenantScoped.BroadcasterId` is being widened `string`→`Guid`** (schema §1.1) — this subsystem's entities use `Guid? BroadcasterId` (nullable because journal/projection/snapshot rows may be platform-global).
- Append-only tables carry **`CreatedAt` only** — no `UpdatedAt`, no soft-delete. They do **not** inherit `BaseEntity` (which carries `UpdatedAt`).
- Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")]` + `[Route("api/v{version:apiVersion}/...")]`.

> **`Guid? BroadcasterId` note.** `ITenantScoped` (post-widening) exposes a non-null `Guid BroadcasterId`. The journal/projection/snapshot/idempotency rows allow a **platform-global** scope (null), so these entities **do not** implement `ITenantScoped`; they expose `Guid? BroadcasterId` directly and are excluded from the tenant global query filter (the store reads across tenants during replay/projection by design). Tenant isolation for journal *reads* is enforced in the service layer via `ICurrentTenantService` + an explicit `BroadcasterId` predicate, never an ambient filter.

---

## 1. Entities (locked schema — owned by this subsystem)

All defined in `.claude/docs/design/2026-06-16-database-schema.md`. Referenced here by id; **do not redefine columns** — map them in EF exactly as the schema lists. As built, entity classes live in `NomNomzBot.Domain/EventStore/Entities/` (`EventJournal`, `EventSubjectKey`, `ProjectionCheckpoint`, `TenantSequence`); EF configs in `NomNomzBot.Infrastructure/EventStore/Persistence/`. `IdempotencyKey` lives in `NomNomzBot.Domain/Platform/Entities/`. `EventSnapshot` has no entity yet.

| Schema id | Entity (class) | PK | Key fields / types | Append-only | Notes |
|---|---|---|---|---|---|
| **O.1** | `EventJournal` | `Id bigint` | `EventId Guid` (Unique), `BroadcasterId Guid?`, `StreamPosition long` (Unique-with-`BroadcasterId`), `EventType string(150)`, `EventVersion int`, `Source string(30)` [VC:enum] (`eventsub`\|`domain`\|`irc`\|`import`\|`federation`\|`webhook`), `Payload string` [VC:JSON], `PayloadIsEncrypted bool`, `SubjectKeyId Guid?` (FK→CryptoKey), `CorrelationId Guid?`, `CausationId Guid?`, `ActorUserId Guid?`, `ActorExternalUserId string(50)?`, `ActorProvider string(20)?` [VC:enum], `OnBehalfOfUserId Guid?`, `ImpersonationSessionId Guid?`, `Metadata string` [VC:JSON], `OccurredAt DateTime`, `RecordedAt DateTime` | **yes** | The **outcome/fact** log — the durable record of *what happened*, and the sole replay/projection source of truth (§1.1). Unique `EventId`; **Unique `(BroadcasterId, StreamPosition)`** (idempotent replay). `StreamPosition` app-assigned via `TenantSequences`. `Source="webhook"` = a verified third-party inbound webhook (`webhooks.md`); `Source="eventsub"` = Twitch's first-party ingest (`twitch-eventsub.md`) — distinct sources. **Dual-actor trail (S089a):** under act-as impersonation `ActorUserId` is the OPERATOR, `OnBehalfOfUserId` is the user they acted as, and `ImpersonationSessionId` is the support-access grant id (the token's `sid`); both are `null` outside impersonation, so an impersonated write never loses its true author. |
| **O.1a** | `EventSubjectKey` | `Id Guid` (UUIDv7) | `EventId Guid` (FK→`EventJournal.EventId`), `BroadcasterId Guid?`, `SubjectIdHash string(64)`, `SubjectKeyId Guid` (FK→CryptoKey), `Role string(20)?` | no (`CreatedAt` only) | Multi-subject (gift sub / raid) event→DEK link. Unique `(EventId, SubjectKeyId)`. Enables per-subject shred of a shared payload. |
| **O.2** | `EventSnapshot` | `Id bigint` | `BroadcasterId Guid?`, `AggregateType string(100)`, `AggregateId string(100)`, `StreamPosition long`, `SnapshotVersion int`, `State string` [VC:JSON], `StateIsEncrypted bool`, `SubjectKeyId Guid?` (FK→CryptoKey), `CreatedAt DateTime` | yes | Folded checkpoint so replay needn't start at zero. Unique `(BroadcasterId, AggregateType, AggregateId)`. **Not built** (see §3.5). |
| **O.3** | `ProjectionCheckpoint` | `Id bigint` | `ProjectionName string(150)`, `BroadcasterId Guid?`, `LastPosition long`, `Status string(20)` [VC:enum] (`running`/`rebuilding`/`faulted`/`paused`), `LastError string?`, `LastProcessedAt DateTime?`, `UpdatedAt DateTime` | no | Per-projection consume cursor. Unique `(ProjectionName, BroadcasterId)`. (Carries `UpdatedAt`, not append-only.) |
| **O.4** | `IdempotencyKey` | `Id bigint` | `Scope string(100)`, `Key string(255)`, `BroadcasterId Guid?`, `ResultHash string(64)?`, `ExpiresAt DateTime`, `CreatedAt DateTime` | yes | At-most-once guard for events/webhooks/mutating requests. Unique `(Scope, Key, BroadcasterId)`. Entity + `IApplicationDbContext.IdempotencyKeys` are built (economy and Kick ingest use the table directly); the `IIdempotencyGuard` service (§3.10) is not. |
| **Q.3** | `TenantSequence` | `Id Guid` (UUIDv7) | `BroadcasterId Guid`, `SequenceName string(50)`, `NextValue long`, `UpdatedAt DateTime` | no | App-assigned per-tenant monotonic counter. Unique `(BroadcasterId, SequenceName)`. **This subsystem owns the `event_stream_position` sequence**; the economy subsystem owns `currency_ledger_position`. The append helper is shared (§3 `ITenantSequenceAllocator`). |

**Referenced, NOT owned** (other subsystems own the class + config; this subsystem only writes/reads `EventId` linkage and reads for crypto-shred):
- **Q.1 `CryptoKey`** — owned by `gdpr-crypto.md`. This subsystem holds `SubjectKeyId` FKs and *reads* `Status` to detect shredded keys; it never mutates `CryptoKey`. Shred itself is performed by `gdpr-crypto.md`'s **`ISubjectKeyService.DestroyKeyAsync`** — this subsystem only **supplies the DEK set** to shred (§3 `IEventCryptoShredLinker`).
- **F.4 `TwitchChannelEventLog`**, **F.6 `RewardRedemptions`**, **K.3 `CurrencyLedgerEntries`** — read-models that FK `EventJournal.EventId`. Owned by their domain subsystems (**F.6 by `spec/rewards.md`** — its `RewardRedemptionProjection`; F.4 by analytics; K.3 by economy). This spec defines the **projection contract** they implement (§3 `IProjection`), not their tables. **`K.3 CurrencyLedgerEntries` is the exception in this list:** it FKs `EventJournal.EventId` for lineage but is **not** a derived projection — see §1.1.

### 1.1 Log-first runtime — intake log vs. outcome log; which tables are projections, which are sources of truth

This subsystem is the **outcome/fact** half of the platform's log-first runtime (`scaling-qos.md` §2). Two durable logs exist, with non-overlapping jobs:

- **`CommandLogEntry` (schema O.11, owned by `scaling-qos.md`) is the durable INTAKE/work log.** The edge tier authorizes an inbound action (chat command, EventSub event, API mutation, inbound webhook) and appends one `CommandLogEntry` row as its only synchronous hot-path work, then ACKs. It is the worker tier's single source of pending work; rows are pruned by retention after they reach `done`.
- **`EventJournal` (O.1, owned here) is the durable OUTCOME/fact log.** The worker tier pulls a ready `CommandLogEntry`, re-checks invariants at processing time, runs the action, **emits domain events that this subsystem journals as `EventJournal` rows**, and advances projections.

**Replay and every projection derive from `EventJournal` ONLY.** `CommandLogEntry` is never a replay source — it is transient work, not history. A processed command produces one or more journaled outcome events; rebuilding a read model always re-reads `EventJournal` (or a snapshot folded from it), never the intake log.

**Two tables that FK the journal are NOT projections — they are independent append-only sources of truth, and they must never be rebuilt by `IProjection.ResetAsync`/replay:**

- **`K.3 CurrencyLedgerEntries` (economy ledger) is an independent append-only source of truth, not a derived projection.** It carries its own per-tenant monotonic position (`CurrencyLedgerEntry.TenantPosition`) allocated from `TenantSequences` (Q.3) under the `currency_ledger_position` sequence — a *separate* counter from this subsystem's `event_stream_position`. The economy writes a ledger entry and an `EventJournal` row in the same `IUnitOfWork`, setting `CurrencyLedgerEntry.EventId` for lineage; the journal row records the *fact*, the ledger row holds the *authoritative balance math* (`Amount`, `BalanceAfter`). The ledger is owned by `economy.md` and is excluded from this subsystem's projection runner/replay: replay may rebuild the **balance projection** (`CurrencyAccounts.Balance`) from the ledger, but it never rebuilds the ledger itself.

- **`WatchSessions` (schema M.2) and `WatchStreaks` (schema M.3) are projections rebuilt from `EventJournal`.** They live in the analytics/community read-model subsystem (schema Domain M, alongside `ViewerProfiles` M.1), and each implements `IProjection` (§3.3): `WatchSessionProjection` folds presence/watch-interval outcome events into M.2 append rows; `WatchStreakProjection` folds per-stream attendance into the M.3 `(BroadcasterId, UserId)` upsert. Both reset and rebuild from `EventJournal` via the projection runner like any other read model — they are not orphans and are not sources of truth.

---

## 2. Domain events

Existing convention (keep, extend — do **not** duplicate): events live in `NomNomzBot.Domain/Events/`, implement `IDomainEvent`, inherit `DomainEventBase` (the canonical base owned by `platform-conventions.md` §2.0 — `Guid EventId` UUIDv7, `Guid BroadcasterId` where `Guid.Empty` = platform-level, `DateTimeOffset OccurredAt`; this subsystem **references** it and never redefines or redeclares those members). They are the **bus** contract. The journal is a separate persistence concern keyed on these.

**No new business domain events are introduced by this subsystem.** The event store is a *durable subscriber* to the existing bus (per design doc "rides the event-bus adapter"). It consumes every `IDomainEvent` already published and persists it. Two new events are emitted **by** this subsystem to signal store/replay lifecycle to the dashboard and other handlers:

As built they live in `NomNomzBot.Domain/EventStore/Events/` (namespace `NomNomzBot.Domain.EventStore.Events`), are `sealed class` types (not records) and inherit `DomainEventBase`. **Both are defined but nothing publishes them yet** — their publishers are the unbuilt `IReplayService` (§3.4) and `IEventCryptoShredLinker` (§3.9).

```csharp
namespace NomNomzBot.Domain.EventStore.Events;

/// <summary>Emitted when a replay or backfill run changes state (started, progressed, completed, faulted).</summary>
public sealed class ReplayStatusChangedEvent : DomainEventBase
{
    public required Guid ReplayId { get; init; }
    public required string ProjectionName { get; init; }
    public required string Status { get; init; }          // queued|running|completed|faulted|cancelled
    public required long FromPosition { get; init; }
    public required long ToPosition { get; init; }
    public required long ProcessedCount { get; init; }
    public string? Error { get; init; }
}

/// <summary>Emitted after a subject's crypto-shred DEK set has been linked/destroyed for journal payloads.</summary>
public sealed class EventPayloadShreddedEvent : DomainEventBase
{
    public required string SubjectIdHash { get; init; }
    public required int EventsAffected { get; init; }      // journal rows whose payload became unreadable
    public required int KeysDestroyed { get; init; }       // DEKs marked destroyed for this subject
    public Guid? ErasureRequestId { get; init; }
}
```

> **Why these two only.** The store does not invent per-action events (those already exist on the bus). It only needs to surface *its own* long-running operations (replay) and its *compliance side effect* (payload shred) so the dashboard activity feed and the compliance audit pipeline can react. Everything else flows through the existing event catalogue.

---

## 3. Service interfaces

All interfaces in `NomNomzBot.Application/Contracts/EventStore/`. Implementations in `NomNomzBot.Infrastructure/EventStore/`. Every fallible op returns `Result`/`Result<T>`.

**As-built status of the §3 services:**

| Service | Status |
|---|---|
| `IEventJournal` (§3.1), `IEventStoreSubscriber` + `IJournalPostCommitHook` (§3.2), `IProjection`/`IProjectionRunner` (§3.3), `IEventUpcaster`/`IEventUpcasterRegistry` (§3.6), `ITenantSequenceAllocator` (§3.7), `IEventPayloadProtector` (§3.8) | Built. Where the as-built signature differs from the block below, the block is corrected. |
| `IReplayService` (§3.4), `ISnapshotStore` (§3.5), `IEventCryptoShredLinker` (§3.9), `IIdempotencyGuard` (§3.10), `EventJournalRepository` (§3.11) | **Not built.** Target design only. |
| `IEventJournalPortabilityService` (JSONL export/import), `ILegacyChannelImportService` (legacy bot backfill + projection rebuild) | Built, additive to this spec — see §3.12. |

### 3.1 `IEventJournal` — append + ordered read (the core)

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventJournal
{
    // Persists one event as the next per-tenant StreamPosition. Allocates the position via
    // ITenantSequenceAllocator under the per-tenant lock IN THE SAME transaction as the insert.
    // Idempotent on EventId: a duplicate EventId is a no-op success returning the existing record.
    // Side effect: one EventJournal row inserted (CreatedAt/RecordedAt set); no domain event re-published.
    Task<Result<EventRecord>> AppendAsync(AppendEventRequest request, CancellationToken cancellationToken = default);

    // Atomically appends a batch in one transaction with contiguous StreamPositions for the tenant.
    // All-or-nothing: any failure rolls back the whole batch. Idempotent per EventId within the batch.
    // State change: N EventJournal rows; sequence advanced by the count of non-duplicate events.
    Task<Result<IReadOnlyList<EventRecord>>> AppendBatchAsync(IReadOnlyList<AppendEventRequest> requests, CancellationToken cancellationToken = default);

    // Reads a forward-ordered slice of one tenant's stream by StreamPosition (exclusive afterPosition).
    // Read-only. Used by projections/replay. Returns at most `limit` records ordered by StreamPosition asc.
    Task<Result<IReadOnlyList<EventRecord>>> ReadStreamAsync(Guid? broadcasterId, long afterPosition, int limit, CancellationToken cancellationToken = default);

    // Reads the global stream by the bigint Id (cross-tenant order) — used for platform-global projections.
    // Read-only. Ordered by Id asc, exclusive afterId, at most `limit`.
    Task<Result<IReadOnlyList<EventRecord>>> ReadAllAsync(long afterId, int limit, CancellationToken cancellationToken = default);

    // Looks up a single event by its EventId (dedupe/lineage/trace). Failure NOT_FOUND if absent.
    Task<Result<EventRecord>> GetByEventIdAsync(Guid eventId, CancellationToken cancellationToken = default);

    // Returns the subset of candidate EventIds that already exist in the journal — one bulk query so idempotent
    // batch writers (the legacy import) dedupe tens of thousands of rows without a per-row probe. Read-only.
    Task<Result<IReadOnlySet<Guid>>> GetExistingEventIdsAsync(IReadOnlyCollection<Guid> candidateEventIds, CancellationToken cancellationToken = default);

    // Current head StreamPosition for a tenant (0 if no events). Read-only; drives "up to date" checks.
    Task<Result<long>> GetHeadPositionAsync(Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Filtered/paged read for the audit UI (by EventType/time-range/actor). Read-only.
    Task<Result<PagedList<EventRecord>>> QueryAsync(EventJournalQuery query, CancellationToken cancellationToken = default);
}
```

### 3.2 `IEventStoreSubscriber` — durable bus subscriber (write path)

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventStoreSubscriber
{
    // Maps a bus IDomainEvent to an AppendEventRequest and appends it (idempotent on the event's EventId).
    // This is the single integration point between IEventBus delivery and the journal.
    // Side effect: one journal row (or no-op if already persisted). Encrypts payload PII per IEventPayloadProtector.
    Task<Result<EventRecord>> CaptureAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : class, IDomainEvent;
}
```

> Wiring note: a single generic `IEventHandler<IDomainEvent>`-style capture is **not** possible because handlers are resolved per concrete `TEvent`. Capture is invoked from the `EventBus` publish path via a registered `JournalingEventBusDecorator` (§7), not via 50 hand-written handlers.

#### `IJournalPostCommitHook` — post-commit observer seam (the decorator's only extension point)

Some subsystems must react to **every** journaled event without writing one handler per concrete `TEvent` (the same per-`TEvent` constraint above blocks a generic handler) — e.g. `webhooks.md`'s outbound fan-out, which enqueues a delivery for any event whose `EventType` an endpoint subscribes to. The `JournalingEventBusDecorator` is the only place that already sees every event, so it exposes a single, EventType-agnostic post-commit seam. The decorator, **after** `CaptureAsync` commits the journal row, invokes every registered hook in order (failures are isolated and logged — a faulting hook never rolls back the commit or blocks delegation to bus handlers):

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IJournalPostCommitHook
{
    // Invoked once per successfully-committed journal row, after the StreamPosition is assigned and the txn committed,
    // before the decorator delegates to the live bus handlers. Read-only w.r.t. the journal (the row is immutable).
    // Side effects belong to the hook's own subsystem (e.g. enqueue an outbound webhook delivery). Must be idempotent
    // on EventRecord.EventId (the decorator may re-invoke after a transient downstream failure). Failures are isolated.
    Task<Result> OnCommittedAsync(EventRecord committed, CancellationToken cancellationToken = default);
}
```

Register hooks as `services.AddScoped<IJournalPostCommitHook, …>()` (multi-register, like `IProjection`); the decorator resolves `IEnumerable<IJournalPostCommitHook>` per publish scope. This is the **binding** wiring for `webhooks.md` §9's `OutboundWebhookFanoutHandler`.

### 3.3 `IProjection` / `IProjectionRunner` — read-model build + checkpoints

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

// Implemented by each read-model (F.4 event log, F.6 redemptions, leaderboards, viewer profiles,
// WatchSessions M.2, WatchStreaks M.3). NOTE: K.3 CurrencyLedgerEntries is NOT a projection — it is an
// independent append-only source of truth (§1.1); only its derived balance projection rebuilds via replay.
public interface IProjection
{
    // Stable unique name; matches ProjectionCheckpoint.ProjectionName. Constant per implementation.
    string Name { get; }

    // True if this projection consumes the global cross-tenant stream (BroadcasterId == null checkpoint),
    // false if it runs once per tenant. Drives which checkpoint row(s) the runner manages.
    bool IsGlobal { get; }

    // The EventTypes this projection cares about; the runner skips others. Empty = all types.
    IReadOnlySet<string> SubscribedEventTypes { get; }

    // Applies one event to the read model. MUST be idempotent (safe to re-apply during replay):
    // upsert keyed on EventId/natural key, never blind insert. Mutates the read-model table only.
    Task<Result> ApplyAsync(EventRecord @event, CancellationToken cancellationToken = default);

    // Resets the read model to empty for the given scope (null = all tenants) before a rebuild-from-zero.
    // Side effect: deletes/truncates this projection's derived rows for the scope.
    Task<Result> ResetAsync(Guid? broadcasterId, CancellationToken cancellationToken = default);
}

public interface IProjectionRunner
{
    // Advances ONE projection from its checkpoint to the stream head, applying events in order and
    // persisting the new LastPosition after each committed batch. Updates ProjectionCheckpoint.Status.
    // Returns the number of events applied. Faults set Status=faulted + LastError (no checkpoint advance past the bad event).
    Task<Result<long>> RunOnceAsync(string projectionName, Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Resets the projection for the scope, sets checkpoint=0 (Status=rebuilding), then replays the whole stream to
    // the head. Reports the applied count through `progress`. This is the built rebuild path (the IReplayService
    // facade in §3.4 is not built). Returns the number of events applied.
    Task<Result<long>> RebuildAsync(string projectionName, Guid? broadcasterId, CancellationToken cancellationToken = default, IProgress<long>? progress = null);

    // Reads a projection's checkpoint (position, status, lag, last error). Read-only.
    Task<Result<ProjectionCheckpointDto>> GetCheckpointAsync(string projectionName, Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Lists all projection checkpoints (optionally one tenant) for the ops dashboard. Read-only.
    Task<Result<IReadOnlyList<ProjectionCheckpointDto>>> ListCheckpointsAsync(Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Sets Status=paused so the background driver skips it (manual intervention). No event replay.
    Task<Result> PauseAsync(string projectionName, Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Clears paused/faulted back to running so the driver resumes from LastPosition.
    Task<Result> ResumeAsync(string projectionName, Guid? broadcasterId, CancellationToken cancellationToken = default);
}
```

### 3.4 `IReplayService` — backfill / DR / heal

> **Not built.** No `IReplayService`, `ReplayHandle`, or `ReplayStatusChangedEvent` publisher exists. As built: a rebuild is `IProjectionRunner.RebuildAsync` (§3.3), driven per channel by `ILegacyChannelImportService.RebuildProjectionsAsync` (`POST …/rebuild-projections`, §5); `POST …/replay` runs the `import-replay` projection, which is a deliberate silent no-op (an owner directive, 2026-08-27: a replay never fires chat, Spotify or any outbound call). The block below is the target design.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IReplayService
{
    // Rebuilds ONE projection from zero (or from a snapshot if available): ResetAsync, set checkpoint=0,
    // then replay the whole stream for the scope. Long-running; runs under IRunOnceGuard on SaaS.
    // Emits ReplayStatusChangedEvent at start/progress/finish. Returns a handle to poll.
    Task<Result<ReplayHandle>> RebuildProjectionAsync(RebuildProjectionRequest request, CancellationToken cancellationToken = default);

    // Re-applies a bounded position range to a projection WITHOUT reset (retrigger/heal a missed window).
    // Idempotent via IProjection.ApplyAsync upserts. Emits ReplayStatusChangedEvent.
    Task<Result<ReplayHandle>> ReplayRangeAsync(ReplayRangeRequest request, CancellationToken cancellationToken = default);

    // Re-publishes a set of events back onto IEventBus (heal a handler/widget that missed them).
    // Does NOT touch the journal. Side effect: events delivered to live handlers again.
    Task<Result<ReplayHandle>> RepublishAsync(RepublishRequest request, CancellationToken cancellationToken = default);

    // Status of a running/finished replay (poll target for ReplayHandle). Read-only.
    Task<Result<ReplayStatusDto>> GetStatusAsync(Guid replayId, CancellationToken cancellationToken = default);

    // Requests cooperative cancellation of an in-flight replay. Sets status=cancelled at the next batch boundary.
    Task<Result> CancelAsync(Guid replayId, CancellationToken cancellationToken = default);
}
```

### 3.5 `ISnapshotStore` — optional fold checkpoints (perf)

> **Not built.** No `ISnapshotStore` and no `EventSnapshot` entity or table. Replay always folds from position 0. Target design only.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface ISnapshotStore
{
    // Upserts the snapshot for (BroadcasterId, AggregateType, AggregateId) at a StreamPosition.
    // State is serialized [VC:JSON]; encrypted under SubjectKeyId when StateIsEncrypted is requested.
    // Side effect: one EventSnapshot row (insert or replace).
    Task<Result> SaveAsync(SaveSnapshotRequest request, CancellationToken cancellationToken = default);

    // Loads the latest snapshot for an aggregate (so replay starts at StreamPosition, not 0). NOT_FOUND if none.
    Task<Result<SnapshotRecord>> GetLatestAsync(Guid? broadcasterId, string aggregateType, string aggregateId, CancellationToken cancellationToken = default);

    // Deletes snapshots for an aggregate (forces replay-from-zero, or compliance cleanup). Idempotent.
    Task<Result> DeleteAsync(Guid? broadcasterId, string aggregateType, string aggregateId, CancellationToken cancellationToken = default);
}
```

### 3.6 `IEventUpcaster` / `IEventUpcasterRegistry` — schema evolution (versioning + upcasting)

A **schema change is never a domain event** and never enters `EventJournal`; it is an ordered EF Core **migration** (the migrations history is its own replayable sequence). The journal is **immutable** — historical rows keep their original `EventVersion` and `Payload` forever. When the *shape* of an event type changes, replay still has to read the old rows, handled two ways:

- **Additive change (default):** add only optional fields. Newtonsoft tolerates missing/extra members, so old rows deserialize into the new shape with no upcaster — bump nothing.
- **Breaking change:** register an `IEventUpcaster` that rewrites an old payload into the next version's shape **on read**. The registry chains upcasters (`v1→v2→v3`) until the stored payload reaches the current version, so `IProjection.ApplyAsync` and all replay only ever see the current shape. Old rows are never rewritten. A missing link in the chain fails with `UPCASTER_CHAIN_BROKEN`.

Upcasters are **compiled code, keyed by `(EventType, FromVersion)`** (schema audit F3 — no DB table). The journal stores the raw `EventVersion`; on read, records are upcast to current before `ApplyAsync`.

**As-built wiring:**
- An event type's **current version is derived from the registered upcasters** (`EventUpcasterRegistry.CurrentVersion` = highest registered `FromVersion` + 1; `1` when none are registered). The append path (`EventStoreSubscriber`) stamps `EventJournal.EventVersion` with `CurrentVersion(eventType)`. There is no `const` on the event class.
- Upcasters register multi-instance through the assembly scan (`AddImplementationsOf<IEventUpcaster>`); the registry is a singleton.
- The read path is `JournaledDomainEventReader`: open the payload (`IEventPayloadProtector.UnprotectAsync`), upcast to current, then deserialize into the CLR type the closed `DomainEventTypeRegistry` maps the `EventType` to — never a type name taken from the row.
- **Snapshots (O.2) carry `SnapshotVersion`** and follow the same rule once `ISnapshotStore` is built (§3.5): a snapshot whose `SnapshotVersion` is stale is ignored and the projection folds forward from an earlier snapshot or from zero, so a state-shape change never requires rewriting stored snapshots.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventUpcaster
{
    string EventType { get; }
    int FromVersion { get; }    // transforms FromVersion -> FromVersion + 1
    // Pure transform of the JSON payload from one version to the next. No side effects.
    Result<string> Upcast(string payloadJson);
}

public interface IEventUpcasterRegistry
{
    // Applies the chain of registered upcasters to bring a payload from `fromVersion` to the current
    // version for `eventType`. Returns the payload unchanged when already current. Read-only/pure.
    Result<UpcastResult> UpcastToCurrent(string eventType, int fromVersion, string payloadJson);

    // Current (highest) known version for an event type — the version new appends are stamped with.
    int CurrentVersion(string eventType);
}
```

### 3.7 `ITenantSequenceAllocator` — per-tenant monotonic positions (Q.3)

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface ITenantSequenceAllocator
{
    // Reads-and-increments TenantSequences.NextValue for (BroadcasterId, SequenceName) UNDER A ROW LOCK
    // (SELECT ... FOR UPDATE on Postgres; BEGIN IMMEDIATE write-lock on SQLite), in the AMBIENT transaction
    // (caller's IUnitOfWork). Creates the row at NextValue=1 if absent. Returns the value handed out.
    // MUST be called inside an open transaction so the allocation commits atomically with the consuming insert.
    Task<Result<long>> NextAsync(Guid broadcasterId, string sequenceName, CancellationToken cancellationToken = default);

    // Reserves a contiguous block of `count` values in one increment (batch append). Returns the first value;
    // the caller assigns first..first+count-1. Same locking/transaction rules as NextAsync.
    Task<Result<long>> NextBlockAsync(Guid broadcasterId, string sequenceName, int count, CancellationToken cancellationToken = default);
}
```

> Constant: `public const string EventStreamPositionSequence = "event_stream_position";` (define on the implementation; the economy subsystem defines `currency_ledger_position`).

### 3.8 `IEventPayloadProtector` — PII encryption at append / decryption at read

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventPayloadProtector
{
    // As built: when the request is attributed to an internal subject (ActorUserId is set and not Guid.Empty),
    // seals the payload under that subject's DEK via ISubjectKeyService (AES-256-GCM; AAD = tenant ‖ "eventjournal" ‖
    // eventType ‖ key-version) into a "v1|nonce|ciphertext" envelope, sets IsEncrypted=true and returns the DEK id
    // (persisted in EventJournal.SubjectKeyId). Subject-less events pass through as plaintext — only a
    // shred-reachable subject id is ever sealed under a DEK, so erasure can always destroy what was encrypted.
    // Multi-subject linkage (EventSubjectKeys) is not built (§3.9).
    Task<Result<ProtectedPayload>> ProtectAsync(AppendEventRequest request, CancellationToken cancellationToken = default);

    // Opens an encrypted journal payload and returns the plaintext JSON. Plaintext rows pass through unchanged.
    // Failures: SUBJECT_KEY_MISSING (encrypted row without a SubjectKeyId), ENVELOPE_INVALID (malformed envelope),
    // or ISubjectKeyService's own failure result (e.g. a destroyed DEK — crypto-shred). Callers that replay a stream
    // (JournaledDomainEventReader, projections) must treat a shredded row as skippable, never as a fault of the run.
    Task<Result<string>> UnprotectAsync(EventRecord record, CancellationToken cancellationToken = default);
}

public sealed record ProtectedPayload(string PayloadJson, bool IsEncrypted, Guid? SubjectKeyId);
```

### 3.9 `IEventCryptoShredLinker` — crypto-shred linkage (GDPR)

> **Not built.** The `EventSubjectKey` entity and `IApplicationDbContext.EventSubjectKeys` exist, but no service links multi-subject keys or emits `EventPayloadShreddedEvent`. As built, the payload protector seals a row under the single ACTOR's DEK (`EventJournal.SubjectKeyId`) and the GDPR erasure pipeline (`ISubjectKeyService.ResolveSubjectKeysAsync` → destroy) reaches it directly. Target design only for multi-subject events.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventCryptoShredLinker
{
    // Records a subject's per-event DEK in EventSubjectKeys for a multi-subject event (gift sub: gifter+
    // recipient; raid: raider+raided). Idempotent on (EventId, SubjectKeyId). Side effect: one link row.
    Task<Result> LinkSubjectKeyAsync(LinkSubjectKeyRequest request, CancellationToken cancellationToken = default);

    // Resolves the full DEK set that encrypts a subject's PII across journal payloads (EventJournal.SubjectKeyId
    // for single-subject events + EventSubjectKeys for shared ones). Read-only; returned to gdpr-crypto's
    // ISubjectKeyService.DestroyKeyAsync, which actually destroys the keys. Does NOT mutate CryptoKey.
    Task<Result<IReadOnlyList<Guid>>> ResolveSubjectKeysAsync(string subjectIdHash, Guid? broadcasterId, CancellationToken cancellationToken = default);

    // Called AFTER the crypto subsystem destroys the DEKs: emits EventPayloadShreddedEvent with counts for
    // the compliance audit pipeline (feeds ComplianceAuditLog.KeysShredded). No journal mutation (immutable).
    Task<Result> ReportShredAsync(ReportShredRequest request, CancellationToken cancellationToken = default);
}
```

### 3.10 `IIdempotencyGuard` — at-most-once (O.4)

> **Not built.** The `IdempotencyKey` entity exists; callers use the table directly. Target design only.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IIdempotencyGuard
{
    // Atomically claims (Scope, Key, BroadcasterId): inserts the row if new (returns IsFirst=true) or
    // returns the prior ResultHash (IsFirst=false) so the caller can short-circuit. Honors ExpiresAt.
    Task<Result<IdempotencyClaim>> TryClaimAsync(IdempotencyClaimRequest request, CancellationToken cancellationToken = default);

    // Stores the result hash for a claimed key (so a retry can return the same outcome). Side effect: update O.4 row.
    Task<Result> CompleteAsync(string scope, string key, Guid? broadcasterId, string resultHash, CancellationToken cancellationToken = default);
}
```

### 3.11 Repository (Infrastructure)

> **Not built as a dedicated class.** There is no `EventJournalRepository`; `EventJournalService` reads and writes through `IApplicationDbContext` + `IUnitOfWork` directly. The forward-slice, global-slice, head-position and by-`EventId` reads are `IEventJournal` members (§3.1). Introduce a repository only when a second consumer needs the same query.

`ProjectionCheckpoint`, `EventSubjectKey`, `IdempotencyKey`, `TenantSequence` are accessed via the service implementations' `IApplicationDbContext` `DbSet`s + `IUnitOfWork` — no dedicated repository each (YAGNI; they're simple keyed upserts).

### 3.12 Portable export/import + legacy backfill (built, additive)

Two owner-gated services sit beside the core; both are tenant-scoped through the `{channelId}` route (§5).

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

public interface IEventJournalPortabilityService
{
    // Streams one tenant's whole journal as JSONL (one EventJournalExportLine per line) to `destination`.
    // Read-only. Returns the number of lines written.
    Task<Result<long>> ExportAsync(Guid broadcasterId, Stream destination, CancellationToken cancellationToken = default);

    // Reads a JSONL export into the target tenant's stream: idempotent (duplicate EventIds are skipped), upcast on read,
    // atomic (all-or-nothing). State change: N new EventJournal rows at fresh per-tenant StreamPositions.
    Task<Result<EventJournalImportSummary>> ImportAsync(Guid targetBroadcasterId, Stream source, CancellationToken cancellationToken = default);
}

public interface ILegacyChannelImportService
{
    // Reads the legacy NoMercy bot database READ-ONLY, maps each channel event to its current domain event and appends
    // it idempotently (a re-run imports nothing). Returns read/imported/skipped counts and the journal head before/after.
    Task<Result<LegacyImportResult>> ImportLegacyAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    // Resets and replays every tenant-scoped projection from position 0 for the channel. Returns applied counts per projection.
    Task<Result<IReadOnlyList<ProjectionRebuildResult>>> RebuildProjectionsAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
}

public sealed record EventJournalImportSummary(long TotalLines, long Imported, long SkippedDuplicate, long Upcast);
public sealed record LegacyImportResult(long TotalRead, long Imported, long SkippedUnmapped, long SkippedDuplicate, long HeadBefore, long HeadAfter, IReadOnlyDictionary<string, long> SkippedByLegacyType);
public sealed record ProjectionRebuildResult(string ProjectionName, long EventsApplied);
```

Implementations: `EventJournalPortabilityService` and `LegacyImport/LegacyChannelImportService` in `NomNomzBot.Infrastructure/EventStore/`. `EventStoreProjectionDriver` (hosted) advances every non-paused projection to the journal head so live appends reach the read models.

---

## 4. DTOs / contracts

All in `NomNomzBot.Application/Contracts/EventStore/` (records, `Nullable` enabled). Newtonsoft.Json for the `[VC:JSON]` payload string fields; DTOs themselves are plain records.

```csharp
namespace NomNomzBot.Application.Contracts.EventStore;

// ---- Append ----
public sealed record AppendEventRequest(
    Guid EventId,
    Guid? BroadcasterId,
    string EventType,
    int EventVersion,
    string Source,                       // eventsub|domain|irc|import|federation|webhook
                                         //   webhook: a verified third-party inbound webhook (webhooks.md §3.2) — built as
                                         //   AppendEventRequest(Source="webhook", EventType="webhook.<provider>.<kind>",
                                         //   EventId = WebhookEventId(broadcasterId, endpointId, providerEventId) — a deterministic
                                         //   UUIDv5 SALTED with endpoint+tenant (webhooks.md §3.2.1), NOT the bare provider id.
                                         //   The salt is mandatory: the global Unique(EventJournal.EventId) would otherwise COLLIDE
                                         //   across tenants/endpoints receiving the same small/guessable provider id (e.g. GitHub
                                         //   delivery id, Ko-fi sequential txn id), aliasing one tenant's append onto another's row
                                         //   or silently swallowing it. This differs from eventsub (safe to derive from the bare
                                         //   Twitch message-id only because those are globally-unique UUIDs; webhook provider ids are not).
    string PayloadJson,                  // serialized via Newtonsoft.Json by the caller
    string MetadataJson,
    DateTime OccurredAt,
    Guid? CorrelationId = null,
    Guid? CausationId = null,
    Guid? ActorUserId = null,
    string? ActorExternalUserId = null,
    string? ActorProvider = null,        // twitch|kick|youtube|twitter — the platform ActorExternalUserId belongs to
    Guid? OnBehalfOfUserId = null,       // act-as impersonation: the user acted as (ActorUserId is then the OPERATOR)
    Guid? ImpersonationSessionId = null); // act-as impersonation: the support session (token `sid`)

// NOT BUILT (with §3.9): EventPiiSubject(string SubjectIdHash, string? Role) and AppendEventRequest.PiiSubjects.
// As built, PII sealing is keyed on ActorUserId alone (§3.8).

public sealed record EventRecord(
    long Id,
    Guid EventId,
    Guid? BroadcasterId,
    long StreamPosition,
    string EventType,
    int EventVersion,
    string Source,
    string PayloadJson,
    bool PayloadIsEncrypted,
    Guid? SubjectKeyId,
    Guid? CorrelationId,
    Guid? CausationId,
    Guid? ActorUserId,
    string? ActorExternalUserId,
    string? ActorProvider,
    string MetadataJson,
    DateTime OccurredAt,
    DateTime RecordedAt,
    Guid? OnBehalfOfUserId = null,       // trailing + optional so positional and named construction stay source-compatible
    Guid? ImpersonationSessionId = null);

// ---- Journal query (audit UI) ----
public sealed record EventJournalQuery(
    Guid? BroadcasterId,
    string? EventType,
    DateTime? FromUtc,
    DateTime? ToUtc,
    Guid? ActorUserId,
    int Page,
    int PageSize);

// ---- Projections ----
public sealed record ProjectionCheckpointDto(
    string ProjectionName,
    Guid? BroadcasterId,
    long LastPosition,
    long HeadPosition,
    long Lag,                            // HeadPosition - LastPosition
    string Status,                       // running|rebuilding|faulted|paused
    string? LastError,
    DateTime? LastProcessedAt,
    DateTime UpdatedAt);

// ---- Replay ---- NOT BUILT (§3.4): no IReplayService, so none of these DTOs exists yet.
public sealed record RebuildProjectionRequest(string ProjectionName, Guid? BroadcasterId, bool UseSnapshot = true);
public sealed record ReplayRangeRequest(string ProjectionName, Guid? BroadcasterId, long FromPosition, long ToPosition);
public sealed record RepublishRequest(Guid? BroadcasterId, long FromPosition, long ToPosition, IReadOnlyList<string>? EventTypes);
public sealed record ReplayHandle(Guid ReplayId, string Status);
public sealed record ReplayStatusDto(
    Guid ReplayId,
    string Kind,                         // rebuild|range|republish
    string ProjectionName,
    string Status,                       // queued|running|completed|faulted|cancelled
    long FromPosition,
    long ToPosition,
    long ProcessedCount,
    string? Error,
    DateTime StartedAt,
    DateTime? FinishedAt);

// ---- Snapshots ---- NOT BUILT (§3.5).
public sealed record SaveSnapshotRequest(
    Guid? BroadcasterId, string AggregateType, string AggregateId,
    long StreamPosition, int SnapshotVersion, string StateJson, bool Encrypt);
public sealed record SnapshotRecord(
    long Id, Guid? BroadcasterId, string AggregateType, string AggregateId,
    long StreamPosition, int SnapshotVersion, string StateJson, bool StateIsEncrypted, DateTime CreatedAt);

// ---- Upcasting ----
public sealed record UpcastResult(string PayloadJson, int ToVersion, bool Changed);

// ---- Payload protection (built — see §3.8) ----
public sealed record ProtectedPayload(string PayloadJson, bool IsEncrypted, Guid? SubjectKeyId);
// DecryptedPayload is NOT BUILT: UnprotectAsync returns Result<string>.

// ---- Crypto-shred linkage ---- NOT BUILT (§3.9)
public sealed record LinkSubjectKeyRequest(Guid EventId, Guid? BroadcasterId, string SubjectIdHash, Guid SubjectKeyId, string? Role);
public sealed record ReportShredRequest(string SubjectIdHash, Guid? BroadcasterId, int EventsAffected, int KeysDestroyed, Guid? ErasureRequestId);

// ---- Idempotency ---- NOT BUILT (§3.10)
public sealed record IdempotencyClaimRequest(string Scope, string Key, Guid? BroadcasterId, DateTime ExpiresAt);
public sealed record IdempotencyClaim(bool IsFirst, string? PriorResultHash);
```

> Reuse existing `PagedList<T>` and `PaginationParams` from `NomNomzBot.Application.Common.Models` (already used by `GenericRepository`/`BaseController`). Do not introduce a parallel paging type.

---

## 5. Controller endpoints

One controller: `EventStoreController` in `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, class-level `[Route("api/v{version:apiVersion}/event-store/channels/{channelId}")]`, `[Authorize]`, `[Tags("EventStore")]`, inherits `BaseController`. Every route is **management plane**, tenant-scoped, and returns via `ResultResponse(...)` (the export route returns a file). The `{channelId}` route segment makes `TenantResolutionMiddleware` resolve and access-check the tenant; each action reads the resolved tenant from `ICurrentTenantService.BroadcasterId` (never from the route string) and answers `UnauthenticatedResponse` when none resolved, so a caller can only reach their own channel's journal.

**Role gate.** Each route carries `[RequireAction("<key>")]` (Gate-2, `IActionAuthorizationService`); the floor is the action's seeded `ActionDefinition` (`ActionDefinitionSeeder`). Every built route floors at **`Broadcaster`** (owner-only; export, import and legacy import are not permit-delegable below it). Every built route also carries `[EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]`. A broadcaster may raise a floor via `ChannelActionOverride` but not lower it below the seeded `FloorLevel`.

### 5.1 Built routes (the controller as shipped)

| Route (under `/event-store/channels/{channelId}`) | Verb | Request | Response | Floor · Gate-2 action key |
|---|---|---|---|---|
| `/export` | POST | — | file download `event-journal-{channelId}-{yyyyMMddHHmmss}.jsonl` (`application/x-ndjson`, one event envelope per line) | Broadcaster · `eventstore:export` (`grant:false`) |
| `/import` | POST | multipart `file` (JSONL export) | `StatusResponseDto<EventJournalImportSummary>` | Broadcaster · `eventstore:import` (danger-tier Critical, `grant:false`) |
| `/replay` | POST | — | `StatusResponseDto<long>` (events applied) | Broadcaster · `eventstore:replay:write` |
| `/import-legacy` | POST | — | `StatusResponseDto<LegacyImportResult>` | Broadcaster · `eventstore:import:legacy` (danger-tier Critical, `grant:false`) |
| `/rebuild-projections` | POST | — | `StatusResponseDto<IReadOnlyList<ProjectionRebuildResult>>` | Broadcaster · `eventstore:projection:rebuild` |

Behavior notes: `import` is idempotent (duplicate `EventId`s skipped), upcast on read and atomic; an empty or missing file is a `400`. `replay` runs `IProjectionRunner.RunOnceAsync("import-replay", …)` for the resolved tenant only; the `import-replay` projection is a deliberate silent no-op (§3.4), so it advances the checkpoint and fires nothing. `import-legacy` reads the legacy database read-only and is safe to re-run. `rebuild-projections` is reset then replay from position 0 for every tenant-scoped projection.

### 5.2 Planned routes — NOT BUILT

These belong to the unbuilt `IReplayService` (§3.4) and the projection-admin surface. The action keys `eventstore:journal:read` (Broadcaster), `eventstore:projection:read` (Moderator) and `eventstore:replay:republish` (Broadcaster) are already seeded; no route uses them yet. Global routes are platform IAM (Plane-C): the `[Authorize(Policy="<key>")]` name is the permission key verbatim (`audit:read`, `iam:manage`; flat form, never `iam:audit:read`), delegating to `IPlatformIamService.AuthorizePlatformAsync`.

| Route | Verb | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `/event-store/channels/{channelId}/journal` | GET | `EventJournalQuery` (`[FromQuery]`) | `PaginatedResponse<EventRecord>` | management / Broadcaster · `eventstore:journal:read` |
| `/event-store/channels/{channelId}/journal/{eventId}` | GET | — | `StatusResponseDto<EventRecord>` | management / Broadcaster · `eventstore:journal:read` |
| `/event-store/channels/{channelId}/projections` | GET | — | `StatusResponseDto<IReadOnlyList<ProjectionCheckpointDto>>` | management / Moderator · `eventstore:projection:read` |
| `/event-store/channels/{channelId}/projections/{name}/rebuild` | POST | `RebuildProjectionRequest` | `StatusResponseDto<ReplayHandle>` | management / Broadcaster · `eventstore:projection:rebuild` (destructive) |
| `/event-store/channels/{channelId}/replay/range` | POST | `ReplayRangeRequest` | `StatusResponseDto<ReplayHandle>` | management / Broadcaster · `eventstore:replay:write` |
| `/event-store/channels/{channelId}/replay/republish` | POST | `RepublishRequest` | `StatusResponseDto<ReplayHandle>` | management / Broadcaster · `eventstore:replay:republish` |
| `/event-store/replays/{replayId}` | GET | — | `StatusResponseDto<ReplayStatusDto>` | platform · `audit:read` (replay-owner tenant match, else Plane-C) |
| `/event-store/replays/{replayId}/cancel` | POST | — | `StatusResponseDto<object>` | platform · `audit:read` (replay-owner tenant match, else Plane-C) |
| `/event-store/projections` | GET | `?broadcasterId=` optional | `StatusResponseDto<IReadOnlyList<ProjectionCheckpointDto>>` | platform · `audit:read` (cross-tenant/global) |
| `/event-store/projections/{name}/pause` | POST | `?broadcasterId=` optional | `StatusResponseDto<object>` | platform · `iam:manage` (sensitive mutation) |
| `/event-store/projections/{name}/resume` | POST | `?broadcasterId=` optional | `StatusResponseDto<object>` | platform · `iam:manage` (sensitive mutation) |

> No endpoint exposes append — appends happen only via the bus subscriber (server-internal). No endpoint exposes raw decrypted PII payloads beyond what the journal stores (payloads already hold ids/refs, PII encrypted); the `export` route emits `PayloadJson` as stored (ciphertext when encrypted) — decryption is never an API surface.

---

## 6. Pipeline actions

**None.** This subsystem is infrastructure beneath the pipeline engine, not a pipeline action. Pipeline actions (`SendMessage`, etc.) emit domain events that the store captures via the bus; the store adds no `ICommandAction`.

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs` `AddInfrastructure(...)` (extend the existing method; group under a `// Event store` block). Lifetimes mirror existing conventions (scoped where they touch `IApplicationDbContext`/`IUnitOfWork`; singleton only for stateless/registry types).

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `IEventJournal` | `EventJournalService` | Scoped | Touches DbContext + `ITenantSequenceAllocator` in a transaction. |
| `IEventStoreSubscriber` | `EventStoreSubscriber` | Scoped | Resolved per publish scope. |
| `IProjectionRunner` | `ProjectionRunner` | Scoped | Iterates registered `IProjection`s; takes `IRunOnceGuard`. |
| `IProjection` (multi) | `ImportReplayProjection` (a silent no-op, §3.4) plus each read-model's projection (channel event log, redemptions, balance, watch sessions/streaks, analytics dailies, viewer profiles, …) | Scoped (multi-register, same as `ICommandAction`) | Each read-model registers one; runner resolves `IEnumerable<IProjection>`. Owned by their subsystems; auto-registered by the `AddImplementationsOf<IProjection>` assembly scan. The economy **ledger** (K.3) is a source of truth, not a projection (§1.1); only the economy **balance** read model (`CurrencyAccounts.Balance`) projects via `CurrencyBalanceProjection`. |
| `IReplayService` | `ReplayService` | Scoped | **Not built** (§3.4). Target: `IRunOnceGuard` to avoid double-run on multi-instance deployments. |
| `ISnapshotStore` | `SnapshotStore` | Scoped | **Not built** (§3.5). |
| `IEventUpcaster` (multi) | per-event upcasters | Singleton | Stateless/pure; multi-register via `AddImplementationsOf<IEventUpcaster>`. |
| `IEventUpcasterRegistry` | `EventUpcasterRegistry` | Singleton | Builds the `(EventType, FromVersion)` chain map from injected `IEnumerable<IEventUpcaster>`. |
| `ITenantSequenceAllocator` | `TenantSequenceAllocator` | Scoped | Per-tenant row-lock allocator; ambient-transaction aware. |
| `IEventPayloadProtector` | `EventPayloadProtector` | Scoped | Delegates to `gdpr-crypto.md`'s `ISubjectKeyService` (DEK lifecycle, AEAD seal/open, shred). |
| `IEventCryptoShredLinker` | `EventCryptoShredLinker` | Scoped | **Not built** (§3.9). |
| `IIdempotencyGuard` | `IdempotencyGuard` | Scoped | **Not built** (§3.10). |
| `EventJournalRepository` | (self) | Scoped | **Not built** (§3.11). |
| `IEventJournalPortabilityService` | `EventJournalPortabilityService` | Scoped | Bound by `AddServicesByConvention` (§3.12). |
| `ILegacyChannelImportService` | `LegacyChannelImportService` | Scoped | Explicit registration; composes the importer + `IProjectionRunner`. `ILegacyDatabaseLocator` → `DefaultLegacyDatabaseLocator` is a singleton seam. |
| `DomainEventTypeRegistry` | (self) | Singleton | Closed `EventType` → CLR-type lookup over `NomNomzBot.Domain` only; used by `JournaledDomainEventReader` (scoped). |
| `JournalingEventBusDecorator` | wraps `IEventBus` | Singleton (decorator) | Decorates the existing singleton `EventBus`: on publish, captures to journal (via a created scope, same pattern as `EventBus` handler resolution), then **invokes every registered `IJournalPostCommitHook.OnCommittedAsync` for the committed row (failures isolated/logged — never blocks the commit or delegation)**, then delegates to bus handlers. Registered as the `IEventBus` singleton, built by a factory over the concrete `EventBus`. |
| `IJournalPostCommitHook` (multi) | `OutboundWebhookFanoutHandler` (owned by `webhooks.md`), … | Scoped (multi-register via `AddImplementationsOf<IJournalPostCommitHook>`) | Post-commit observers the decorator invokes per journaled row (§3.2). EventType-agnostic seam; each hook filters internally. |
| `EventStoreProjectionDriver` | `BackgroundService` | Hosted (singleton) | Periodically calls `IProjectionRunner.RunOnceAsync` for non-paused projections (`PeriodicTimer`; guarded by `IRunOnceGuard` on every Postgres deployment). Mirrors existing `TimerSchedulerService` registration. |

**Deployment-profile adapter variants** (DI-selected by `DeploymentProfile`/`App__DeploymentMode`, per stack doc — choose the branch the same way the schema's §1.4 adapter selects DB provider):
- **DB provider** — `ITenantSequenceAllocator` SQL differs per provider: `SELECT … FOR UPDATE` (Npgsql) vs `BEGIN IMMEDIATE` write-lock (SQLite). One interface, provider-branched implementation (or an `IRowLockStrategy` injected). No second public interface.
- **Run-once guard** — `EventStoreProjectionDriver` and `ProjectionRunner` take `IRunOnceGuard` (a future `IReplayService` will too). It is selected by **database provider**, not deployment mode: **SQLite (self_host_lite)** = `NoOpRunOnceGuard`; **any Postgres profile (self_host_full and saas)** = the in-repo `PostgresRunOnceGuard`, a session-scoped `pg_try_advisory_lock` that Postgres releases when the holder's connection ends (so a crashed holder self-heals). (Owned by the platform-conventions §3.8 seam; consumed here.)
- **KEK custody for payload encryption** — `IEventPayloadProtector` rides `gdpr-crypto.md`'s `IKeyVault` `kms_envelope` (Azure Key Vault) vs `local_aes` branch; this subsystem does not pick the branch, it just calls `ISubjectKeyService`.
- **Bus transport** — `RepublishAsync` publishes via whichever `IEventBus` is wired (in-process `EventBus` lite / `RedisEventBus` SaaS); no event-store-specific branch.

---

## 8. Dependencies (stack-doc libs used)

| Lib | Party | Use here |
|---|---|---|
| `Microsoft.EntityFrameworkCore` + provider (`Npgsql.EntityFrameworkCore.PostgreSQL` / `Microsoft.EntityFrameworkCore.Sqlite`) | 2nd / 3rd | Journal/snapshot/checkpoint/sequence persistence; named query filters for soft-delete on the non-append-only tables; provider-branched row lock for `TenantSequences`. EF10 — **not** `ToJson()`/`jsonb`. |
| `SQLitePCLRaw.bundle_e_sqlite3` | 2nd | Self-host engine (patched SQLite); required by the SQLite provider. |
| **Newtonsoft.Json** | — | Serialize/deserialize `[VC:JSON]` payload/metadata/state strings and DTO payload bodies (per task convention). Used via the hand-rolled `ValueConverter<T,string>` convention for the `[VC:JSON]` columns. |
| `System.Security.Cryptography` (AesGcm, HKDF, RNG) | 2nd (in-box) | *Indirect* — via `gdpr-crypto.md`'s `ISubjectKeyService` for payload encrypt/decrypt + crypto-shred. This subsystem calls those interfaces, never the primitives directly. |
| `System.Threading` (`PeriodicTimer`, `Channels`) | 1st (in-box) | `EventStoreProjectionDriver` background loop; bounded replay batching. |
| `Npgsql` (in-repo `PostgresRunOnceGuard`) | 3rd | Behind `IRunOnceGuard` so the projection driver runs once across overlapping instances: the guard issues `pg_try_advisory_lock` on a dedicated connection. No third-party lock library is used. `NoOpRunOnceGuard` on SQLite. |
| `Microsoft.Extensions.Logging` (`ILogger` + `[LoggerMessage]`) + OpenTelemetry | 2nd | Structured logs/traces for append/replay; `tenant_id` as a low-cardinality scope. Never log payload PII (stack §Logging). |

**Explicitly NOT used:** MediatR, Roslyn, MassTransit, Quartz/Hangfire, `DistributedLock.Postgres`, EFCore.NamingConventions, any JSON converter package (hand-rolled `ValueConverter` per stack §Persistence).

---

## 9. Decisions (resolved)

These are part of the plan. Each carries its cross-subsystem dependency, stated as a dependency (the implementation order belongs to the task board, not to this spec).

1. **Plaintext snapshot scrub + one-subject-per-event enforcement is the design** (decisions #10). O(1) crypto-shred holds for `[PII-shred]` ciphertext (the journal `Payload`); `[PII-scrub]` plaintext snapshot columns in read-models and any not-yet-linked multi-subject events are erased by row-level erasure. This spec models `EventSubjectKeys` linkage (§3.9), so the shred path is complete for newly-appended events. Backfilling links for historical multi-subject rows is a distinct vertical slice that this slice does not include; it depends on the linkage seam defined here.
2. **The replay/driver run-once guard is `IRunOnceGuard`** (decisions #8), owned by the platform-conventions §3.8 seam and consumed here (§7). Single-instance deployments run correctly with the no-op guard; multi-instance Postgres deployments use the built `PostgresRunOnceGuard` (`pg_try_advisory_lock`). This is a stated dependency on that subsystem, not an open interface question — the consuming surface (`EventStoreProjectionDriver` + `ProjectionRunner`, and `IReplayService` once built, taking `IRunOnceGuard`) is fixed.

---

<!-- merged-from: design/spec/per-viewer-data.md | last change 2026-09-30 -->

# Interface Specification — Per-Viewer Data Store

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** legacy parity — `C:\Projects\StoneyEagle\nomercy-bot` (`Record` per-user activity/JSON store + the `Stats` command that aggregates per-viewer totals). Corpus (the read-models this spec **composes, never duplicates**): `analytics.md` (`IViewerAnalyticsService.GetProfileAsync`→`ViewerProfileDto` over M.1 `ViewerProfiles`: `TotalWatchSeconds/TotalMessages/TotalCommandsUsed/TotalRedemptions/TotalSongRequests/First+LastSeenAt`; `GetStreakAsync` over M.3); `community-dashboard.md` (`IViewerProfileService.GetProfileAsync`→`ViewerProfileSummaryDto` = identity/standing + moderation summary + activity + streak + economy + permits + overrides + command usage + free-form viewer data + recent quotes, served by `CommunityController` at `GET /channels/{channelId}/community/{userId:guid}/profile`); `economy.md` (`ICurrencyAccountService.GetBalanceAsync`/`GetOrCreateAccountAsync`→`CurrencyAccountDto`); `event-store.md` (`IEventJournal.QueryAsync` by `ActorUserId`); `commands-pipelines.md` (`NamedCounter` G.4 + `set_counter`/`adjust_counter` + `{{count.<name>}}` dispatch-seeded resolution, §6.3 helpers, §3.13 `ICommandAction`, built-in commands `ChannelBuiltinCommand` G.2a); `gdpr-crypto.md` (per-subject erasure). Locked schema `2026-06-16-database-schema.md` (Domain G — beside `NamedCounter`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>` / `PaginatedResponse<T>`; `[ApiVersion("1.0")]`; UUIDv7 `Guid` PKs; `BroadcasterId Guid` tenant scope; soft-delete filter; Newtonsoft.Json.

> **Why.** The legacy bot "tracks everything a viewer has done" and exposes a `Stats` command. In the new architecture, the **inputs** exist — analytics projections (`ViewerProfiles`, `WatchStreaks`, engagement dailies), the economy wallet, and the event journal record messages, watch-time, follows/subs/bits/redemptions/song-requests/raids — and the aggregate `IViewerProfileService.GetProfileAsync`→`ViewerProfileSummaryDto` that composes them is **built** and served by `CommunityController` (`GET /channels/{channelId}/community/{userId:guid}/profile`); this spec depends on it, never re-derives it. The **other missing piece** is a **writable per-viewer key/value store** — the analog of the legacy `Record` (arbitrary per-viewer custom data a pipeline sets and reads: a per-viewer death counter, "favorite game", a quest flag). `NamedCounter` (G.4) is **per-channel**; there is no **per-viewer** mutable store. This spec adds it (a per-viewer sibling of `NamedCounter`), surfaces it + the existing stats in the template/command layer, and ships `!stats` / `!profile` built-ins for parity — without re-deriving a single projection.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Writable per-viewer KV: `ViewerDatum` (G.14)** — the per-viewer analog of `NamedCounter` (G.4): unique `(BroadcasterId, ViewerUserId, Key)`, a string `Value`. Three actions: `set_viewer_data` (string set/upsert), `adjust_viewer_data` (atomic numeric increment — parse current as `long`, add `Delta`, store) and `clear_viewer_data` (bulk-clear one key for **every** viewer in the channel, e.g. reset a lurk/AFK flag when the stream goes live). One table covers per-viewer flags/strings **and** per-viewer counters. |
| D2 | **Compose, never duplicate, the aggregate profile.** "Everything a viewer has done" is `IViewerProfileService.GetProfileAsync`→`ViewerProfileSummaryDto` (served by `CommunityController.GetProfile`; its `FreeFormData` list **is** the `ViewerDatum` map for that viewer) and `IViewerAnalyticsService.GetProfileAsync`. This spec adds **no** new profile projection or read endpoint — it references those, surfacing the `ViewerDatum` map alongside them. |
| D3 | **Surface in the pipeline layer.** Template `{{viewer.data.<key>}}` / `{{target.data.<key>}}` (the `{{count.*}}` pattern — the template resolver's async pre-pass `ResolveViewerDataAsync` bulk-loads only the referenced keys, one read per side, into the variable bag before rendering, so rendering itself does no I/O; unset keys render empty). Plus per-viewer **stat** helpers sourced from M.1: `{{viewer.messages}}`, `{{viewer.watchtime}}`, `{{viewer.firstseen}}`, `{{viewer.redemptions}}`, `{{viewer.songrequests}}` (and `{{target.*}}` mirrors). Existing helpers (`{{target.balance}}`, `{{target.followage}}`, economy `{{economy.rank:user}}`) are **not** redefined. |
| D4 | **`!stats` and `!profile` built-in commands** — two `IBuiltinCommand`s (`BuiltinKey` `stats` and `profile`, one shared `StatsBuiltinBase`; not an alias of each other) surface a viewer's headline stats (messages, watch-time, points + rank, streak, first-seen) for the caller or a `@target`, composing the existing read services. Everyone, 5 s default cooldown. Parity with the legacy `Stats` command; each is a `ChannelBuiltinCommand` (G.2a). The reply is a `stats` response-slot group whose text is customizable via the `{stats.*}` helpers (§4). |
| D5 | **Privacy-proportionate.** `ViewerDatum` is ordinary per-viewer personal data (gameplay/custom flags — **not** special-category). On erasure, a subject's `ViewerDatum` rows are hard-deleted across every channel, soft-deleted rows included (`ErasureService`). Writes are tenant-scoped + viewer-scoped and bounded by **fixed** safety-baseline caps (not tier-scaled): key = lowercase slug ≤ 50 chars, value ≤ 500 chars, ≤ 100 live keys per viewer per channel — over-cap is rejected, never truncated. |
| D6 | **Schema delta: G.14 `ViewerDatum`** only. Three pipeline actions + the template helpers + the `!stats` / `!profile` built-ins are added to `commands-pipelines.md`. |

---

## 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`ViewerDatum`** | **G.14 (NEW)** `[soft-delete]` `ITenantScoped` | tenant+viewer | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `ViewerUserId Guid` FK→`Users.Id` Index; `Key string(50)` (slug); `Value string(500)` (numeric ops parse/format as `long`); `UpdatedAt DateTime`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, ViewerUserId, Key)`. |

No new profile/aggregate table (D2). Reads of "everything a viewer has done" use the existing M.* projections + economy + event journal via their existing services.

---

## 2. Domain events

None. Per-viewer data writes are pipeline side effects (already journaled via the pipeline-execution record). Reads are read-only.

---

## 3. Service interface

Namespace `NomNomzBot.Application.ViewerData.Services` (request DTO `SetViewerDatumRequest(string Value)` in `NomNomzBot.Application.ViewerData.Dtos`). `Task<Result<T>>` / `Task<Result>`. Impl `ViewerDataService` in `NomNomzBot.Infrastructure/ViewerData/` (over `IApplicationDbContext`; `AdjustAsync` is a read-modify-write under an optimistic concurrency token on `Value` with 5 bounded retries, so concurrent increments sum).

```csharp
public interface IViewerDataService
{
    Task<Result<string?>> GetAsync(Guid broadcasterId, Guid viewerUserId, string key, CancellationToken ct = default);
    Task<Result<IReadOnlyDictionary<string, string>>> ListForViewerAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    Task<Result> SetAsync(Guid broadcasterId, Guid viewerUserId, string key, string value, CancellationToken ct = default);
    Task<Result<long>> AdjustAsync(Guid broadcasterId, Guid viewerUserId, string key, long delta, CancellationToken ct = default); // atomic upsert; returns new value
    Task<Result> DeleteAsync(Guid broadcasterId, Guid viewerUserId, string key, CancellationToken ct = default);

    // Bulk-clears the key for EVERY viewer in the channel (soft delete). Returns the number of rows cleared.
    Task<Result<int>> ClearKeyForAllAsync(Guid broadcasterId, string key, CancellationToken ct = default);

    // Bulk pre-load for the template resolver: the keys a template references, for the triggering viewer (+ target). One round-trip; missing keys are simply absent.
    Task<Result<IReadOnlyDictionary<string, string>>> LoadKeysAsync(Guid broadcasterId, Guid viewerUserId, IReadOnlyCollection<string> keys, CancellationToken ct = default);
}
```

The **aggregate profile read is not redefined here** — callers use `IViewerProfileService.GetProfileAsync` (via `CommunityController`) / `IViewerAnalyticsService.GetProfileAsync` / `ICurrencyAccountService` (the `!stats` / `!profile` built-ins and the dashboard viewer card compose those). `ListForViewerAsync` lets the dashboard viewer card show the custom-data map beside them.

---

## 4. Pipeline actions, template helpers, built-in

**Actions** (`ICommandAction`, §3.13; in `NomNomzBot.Infrastructure/ViewerData/PipelineActions/`, category `pipeline.category.viewer_data`):

| Action `Type` | Parameters | Behavior |
|---|---|---|
| **`set_viewer_data`** | `{ string Key, string Value, string? Target }` | upsert `ViewerDatum` for the target viewer (default = triggering viewer). `Value` is a templated field (the action resolves its own templates). Writes `viewer.data.<key>` into the run variables and returns the stored value as `Output`. |
| **`adjust_viewer_data`** | `{ string Key, long Delta = 1, string? Target }` | atomic numeric increment (a non-numeric `Delta` fails); returns the new value as `Output` and into `Variables["viewer.data.<key>"]`. |
| **`clear_viewer_data`** | `{ string Key }` | bulk-clears the key for every viewer in the channel (`ClearKeyForAllAsync`); `Output` = the number of rows cleared. |

`Target` (both viewer-scoped actions) accepts a `{variable}` reference (e.g. `{target.id}`), an `@login`/login, a platform id or a user Guid; an unseen login fails with `NOT_FOUND` (typed failure, no throw).

**Template helpers** (added to `commands-pipelines.md` §6.3):
- `{{viewer.data.<key>}}` / `{{target.data.<key>}}` — the stored value (empty if unset). The resolver's pre-pass loads the referenced keys for the triggering viewer (+ target) via `LoadKeysAsync` before rendering (the `{{count.*}}` pattern).
- `{{viewer.messages}}`, `{{viewer.watchtime}}`, `{{viewer.firstseen}}`, `{{viewer.redemptions}}`, `{{viewer.songrequests}}` (+ `{{target.*}}` mirrors) — sourced from `ViewerProfileDto` (M.1) in the same pre-pass; a never-seen viewer renders honest zeros.

**Built-in commands** (`ChannelBuiltinCommand` G.2a; `StatsBuiltin` `BuiltinKey="stats"` and `ProfileBuiltin` `BuiltinKey="profile"`, `NomNomzBot.Infrastructure/ViewerData/Builtins/StatsBuiltins.cs`): `!stats` / `!profile` render the caller's (or `@target`'s) headline stats by composing `IViewerAnalyticsService.GetProfileAsync` + `GetStreakAsync` + `ICurrencyAccountService.GetBalanceAsync`; the points rank is computed in the command as the dense rank `1 + richer wallets` over `CurrencyAccounts` (not via `IEconomyLeaderboardService`). No argument = the caller (get-or-create); `@name` = a **known local viewer only** — stats about someone never seen here are all-zero by definition, so there is no remote lookup (a stranger gets the `NotSeen` reply). A viewer with neither profile nor wallet also gets `NotSeen`.

The reply is the `stats` response-slot group (`BuiltinResponseSlots.Stats`: `Profile`, `NotSeen`, `AccountUnresolved`), customizable per channel with the `{stats.*}` helpers:

| Helper | Value |
|---|---|
| `{stats.user}` | the viewer's display name |
| `{stats.messages}` | total chat messages |
| `{stats.watchtime}` | `{h}h {m}m` (or `{m}m` under an hour) |
| `{stats.points}` | wallet balance |
| `{stats.rank}` / `{stats.rankpart}` | dense rank, or `unranked`; `rankpart` = ` (rank #N)` or empty |
| `{stats.streak}` / `{stats.streakpart}` | current watch streak; `streakpart` = ` · N-stream streak` or empty |
| `{stats.firstseen}` | `yyyy-MM-dd`, or `unknown` |

The shipped line: `{stats.user} · {stats.messages} messages · {stats.watchtime} watched · {stats.points} points{stats.rankpart}{stats.streakpart} · first seen {stats.firstseen}`.

---

## 5. REST surface

Controller `ViewerDataController`, `[Route("api/v{version:apiVersion}/viewers/{viewerId}/data")]`; the tenant comes from `ICurrentTenantService`. `{viewerId}` is a string: an internal `User` Guid **or** a Twitch user id (resolved to the owning `User`); an unknown viewer returns 404. `[Authorize]`; Gate-2 keys. (The aggregate viewer profile is served by the existing `CommunityController.GetProfile` — not duplicated here.)

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<IReadOnlyDictionary<string,string>>` | management / Moderator · `viewerdata:read` |
| PUT | `/{key}` | `SetViewerDatumRequest { string Value }` | `StatusResponseDto<bool>` | management / Moderator · `viewerdata:write` |
| DELETE | `/{key}` | — | `StatusResponseDto<bool>` | management / Moderator · `viewerdata:write` |

Seeded in `ActionDefinitionSeeder` (S-MOD-PERMS): **`viewerdata:read`** and **`viewerdata:write`** both default to **Moderator** (`management`, `Low`) — browsing and hand-editing what pipelines wrote is reversible bot-internal tooling; a channel may raise either floor.

---

## 6. DI & testing

Registered in `NomNomzBot.Infrastructure/DependencyInjection.cs` (there is no `ViewerData/DependencyInjection.cs` and no `AddViewerData()`): `IViewerDataService`→`ViewerDataService` (Scoped, `I<X>Service` convention scan); `StatsBuiltin` + `ProfileBuiltin` (`IBuiltinCommand`, Scoped, explicit); `set_viewer_data` + `adjust_viewer_data` + `clear_viewer_data` auto-discovered into the action registry. No repository class: `ViewerDataService` works over `IApplicationDbContext` (`ViewerDatumConfiguration` maps the table). The template resolver's pre-pass calls `LoadKeysAsync` for `{{viewer.data.*}}`/`{{target.data.*}}` keys it parsed (alongside the existing `{{count.*}}` pre-load). `ErasureService` hard-deletes a subject's `ViewerDatum` rows.

**Tests (prove behavior):** `set_viewer_data` upserts the right `(BroadcasterId, ViewerUserId, Key)` row and a second set overwrites (no duplicate); `adjust_viewer_data` from unset starts at `Delta` and is atomic under concurrent increments (final value = sum); `{{viewer.data.deaths}}` resolves the triggering viewer's value and `{{target.data.deaths}}` the target's, both pre-seeded (resolver does no I/O); a per-viewer key-count (100) or value-length (500) over the fixed cap is rejected with no write; `clear_viewer_data` soft-deletes the key for every viewer in the channel and reports the row count; `!stats @user` composes messages + watch-time + points + rank + streak from the **existing** services (no new projection), `!stats` with no arg uses the caller, and `!stats @stranger` replies `NotSeen`; `!profile` behaves identically; deleting a key removes the row; erasing a subject removes all their `ViewerDatum` in every channel; targeting a non-existent viewer yields a typed failure, not a throw.

---

## 7. Decisions (resolved)

Writable per-viewer KV `ViewerDatum` (G.14), the per-viewer `NamedCounter` (D1); aggregate profile composed from existing read-models, never duplicated (D2); `{{viewer.data.*}}` + M.1 stat helpers, loaded by the resolver pre-pass (D3); `!stats` and `!profile` built-ins with `{stats.*}` reply helpers for legacy parity (D4); privacy-proportionate, erasure-scrubbed, bounded by fixed caps (D5); schema delta **G.14 `ViewerDatum`** + `set_viewer_data` / `adjust_viewer_data` / `clear_viewer_data` + helpers + built-ins in `commands-pipelines.md` (D6).

---

<!-- merged-from: design/spec/data/spam-seed-corpus.md | last change 2026-10-08 -->

# Spam Defense — Seed Corpus

Companion data for `spam-defense.md` §4.1. Built 2026-08-23.

**What this is:** 176 raw blocked-terms from three public community lists, pushed through the L0
normalizer and deduplicated into **119 phrase skeletons + 16 malicious domains** (135 entries). This is
the seed for `SpamSignature`, not a finished corpus — the network feed (SD3) grows it.

**Provenance.** Compiled *from* the sources below; no file is vendored, and none of the three
states a licence. Entries are our own normalized derivations.

- `wol` — [WolfwithSword gist](https://gist.github.com/WolfwithSword/364927fdddfdf6ede19111d4d373863b) (74 lines)
- `dak` — [dakkafex/streamer-spam-blacklist](https://github.com/dakkafex/streamer-spam-blacklist) (nightbot/spam)
- `sto` — [Stop The Bots, April 2026](https://transparent-aluminium.net/2026/05/12/stop-the-bots-twitch-scam-spam-block-list-april-2026-update/)

## Measured result

| Metric | Value |
|---|---|
| Raw terms in | 176 |
| Skeletons out | 119 phrases + 16 domains = 135 |
| Collapsed away as duplicates-under-normalization | 37 by normalization + 4 excluded artefacts = 41 (23%) |
| Skeletons that absorbed more than one hand-written variant | 8 |

Nearly a quarter of the combined hand-maintained effort of three separate communities was people
writing the same entry twice because their tool could not normalize. The worst cases:

| Skeleton | Hand-written variants it replaces |
|---|---|
| `cheapviewers` | 6 — `Cheap Viewers`, `Cheap viewers`, `Che̢ap vie̮wers`, `Ch̍eap Viewers`, `Ch͟eap viewers`, `Ĉheap ͖Viewers` |
| `bestviewers` | 4 — `Best Viewers`, `B̟est viewers`, `B͟est Viewers`, `Bͦest vie̟wers` |
| `bigfollowscom` | 4 — `(bigfollows . com)`, `(bigfollows .com)!`, `bigfollows . com`, `bigfollows*com` |
| `wannabecomefamous` | 3 — across all three lists independently |
| `bigfollows` | 3 — incl. `ͧ(ͧbigfollows` |

## L0 verification against the motivating case

The message from the screenshot, plus four mutations of it that no list contains:

```
VI EWERS ON THE STREAM
viewers on the stream
vie̟wers оn thе ѕtream      (combining marks + Cyrillic о/е/ѕ)
v13w3r5 0n th3 5tr34m       (leetspeak)
ｖｉｅｗｅｒｓ on the stream        (fullwidth)
```

**5 variants → 1 skeleton** (`viewersonthestream`). One corpus entry covers all five and every
future respacing. Verified by running the L0 algorithm as specified in §L0.

**Honest limit found while measuring:** exact-skeleton matching does *not* unify `bestviewers`
with `bestviewerson` — they are genuinely different strings. Substring and near-duplicate
matching are what close that gap, which is why L2 carries shingle-set Jaccard similarity alongside
exact match rather than instead of it. The probe confirms the layer is load-bearing, not decorative.

## Excluded during dedupe

- `pviewers`, `stviewers`, `igfollows`, `viewersonon` — artefacts of Twitch wildcard entries
  (`*p viewers`, `*st viewers`). Already covered by `bestviewers` / `cheapviewers` / `bigfollows`
  under normalization; kept out to avoid short-skeleton false positives.
- Bare TLDs, `dot com`, `remove the space` — L0 already strips the evasion these targeted.
- Single generic words (`promotion`, `collab`, `logos`, `overlays`, `primes`, `pog`) — far too
  broad; they belong to L2's promo-shape signal with corroboration, never to exact match.
- Slurs and political names present in the `sto` list — those are `moderation.md`'s blocked-terms
  surface, a different feature with different operator consent. Not spam signatures.
- Anything with a skeleton under 8 characters.

## Domains (link-policy signal, not phrase corpus)

Classed separately: a domain match is a link-policy input, not a message-text match. `tinyurl.com`
and `cutt.ly` are deliberately **not** included — they are general-purpose shorteners used by real
people, and belong to per-channel link policy rather than a malicious-domain set.

```
boostmap.ru
botrush.ru
botsister.com
eliteviewers.ru
fastfanfollowers.ru
mrgadget.net
mystrm.store
nezhna.com
popularviewers.ru
punktru.ru
skintrevor.fun
smmdex.ru
smmgen.online
smmmega.online
streamboo.com
streamfollowers.online
```

## Phrase skeletons

```
addmeondiscord
addmeoninsta
addmeupondiscord
addviewers
aiviewersstreamboocom
artworkforstreamers
attractmorefollowersandviewers
banishthetumbleweeds
banneremotes
becomethemainevent
bestfollowers
bestfollowersandviewers
bestviewers
bestviewersandfollowers
bestviewerson
bigfollows
bigfollowscom
buyfollower
buyfollowers
buyviewers
canirunwyou
canyoudropyourdisscord
chatexplosions
chatssoempty
cheapfollow
cheapfollowers
cheapviewers
cheapviewerson
cheapviews
checkmyportfolio
connectingondiscord
connectondiscord
creativeandeyecatchystuff
customart
customartist
customgraphics
didyouseethegametwitch
discordcord
discordusername
dogehype
dogehypedotcom
dontforgetourveryown
everythingisinyourhands
feelfreetoaddme
feelfreetoreachouttomeondiscord
fixitwithbotsister
followergains
followonbot
freepackageforstreamers
getafreetestof
gotostreamrise
hiupgradeyourstreamon
howmuchyoupayme
iamprofessionallogodesigner
idlikeforustochatondiscord
idoartisticthings
idocustomartanimation
idoworkforstreamersandyoutubers
imnotarobotatall
improveryourchannel
insearchoffollowersprimesandviews
itsgivingnosignalvibes
iwanttoofferpromotion
iwanttoofferpromotionofyourchannel
justforafeedback
kindlychatmeondiscord
letslinkondiscord
linkupondiscord
logobanneremotes
logosbannersoverlays
lovetocollab
massivefollower
mountviewers
myinstaprofile
myportfolio
offerpromotion
offerpromotionofyourchannel
pleasesentmeamessage
priceislower
primesandviewers
professionalcustomartist
promotionofyourchannel
reachouttome
realviewers
resultinmassivefollower
seemylast
seemywork
sendmeawhisper
showyoumywork
streamboo
streamisreallyentertaining
streamrise
streamviewers
thebestserviceispromoting
topviewers
tumbleweedsfromyour
twitchfollowers
uncontrollablegrinning
upgradeyourstream
upgradeyourstreamon
usepromocode
usernameondiscord
viewersfollowersandprimes
viewersonthestream
wannabecomefamous
wannacheckmyportfolio
wanttobuyfeetpics
wanttoofferpromotion
workondiscord
wouldyouliketoseemywork
youcanbeagreatstreamer
youcanimproveyourstreamon
yourchatssoempty
yourfollows
yourfollowscom
yourfollowz
youseethegametwitch
youseethegametwitchannouncedtoday
youstreamprettycoolthatswhyifollowedyou
```

## Use

Seeded at startup by `SpamCorpusSeeder` as `SpamSignature` rows with `Source = Curated`. Per SD9, the ~2 500 known-bot
**account ids** in the `dak` list are deliberately **not** seeded as bans — they are an L1 risk
hint only, because every block must carry that account's own evidence.

Per SD8, none of these signatures can reach an Established viewer at any confidence.

---
