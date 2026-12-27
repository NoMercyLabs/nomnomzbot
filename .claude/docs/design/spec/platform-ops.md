# Platform operations: admin, deployment, rollout, scaling, backend structure, marketplace, billing, analytics, stream admin

## platform-admin

**Sources:** `roles-permissions.md` (Plane C platform IAM, `IamAuditLog`), `PRODUCT-ALIGNMENT.md`, the live tree (`PlatformContentController`, `AdminController`, `PlatformAdminController`, `PlatformIamController`, the four `*DefaultsAdminController`s, the content seeders in `NomNomzBot.Infrastructure/Content/*`).

**`saas` mode marker:** this whole subsystem is a platform-employee surface. It exists only where a Plane-C IAM principal exists, which is the `saas` profile. `saas` mode is **RESTRICTED**: you may not earn money with NomNomzBot (no selling it, no paid hosting or paid service built on it). That right is reserved to NoMercy Labs. A self-hosted operator never sees this plane. Every screen and route in this spec carries this marker.

### Status

Built. Proof: `server/src/NomNomzBot.Api/Controllers/V1/PlatformContentController.cs`, `Domain/PlatformContent/Entities/PlatformContent{Definition,Version,PublishJob}.cs`, `Domain/PlatformContent/IPlatformSourced.cs`, `Infrastructure/Content/PlatformContent/{PlatformContentService,PlatformDefaultRestoreService,PlatformContentHash}.cs`. Entity fields, endpoint tables and the audit columns live in those files and in `server/openapi/v1.json`.

### Decisions (kept)

- **Propagation: per-edit publish mode, chosen by the owner, blast radius shown before commit, never automatic or silent.** Modes: `publish_as_new` (touches nothing existing), `update_in_place_where_untouched` (only tenant rows whose content hash still equals `PlatformSourceHash`), `force` (every installed row, overwrites local edits; own Critical key `content:publish:force`, required justification and `PublishNote`).
- `POST .../publish-preview` runs the exact selection query the publish uses and returns affected and skipped counts. `PublishContentRequest.ConfirmedPreviewAffectedCount` must match the last preview or the call fails closed with `PREVIEW_STALE`.
- **Untouched is decided by content hash, never by name** (the `seeders-adopt-empty-stubs` rule). A live shared pointer and always-overwrite were rejected: they remove tenant edit independence and violate `consequences-must-be-visible`.
- **Platform content is an immutable versioned template.** A tenant installs a snapshot and its row carries `PlatformSourceDefinitionId`, `PlatformSourceVersion`, `PlatformSourceHash`, `PlatformSourceSyncedAt` (generalizes `Widget.GalleryItemId`/`InstalledSourceRevision`). An owner edit is a new version plus a fan-out job. Retiring a definition never touches installed copies.
- `content:read`, `content:author`, `content:publish`, `content:publish:force` are Plane-C IAM permission keys (`IamPermissionKeys`, `IamCatalogSeeder`), not Gate-2 `ActionDefinition` rows. Every write and publish job appends an `IamAuditLog` row (`AffectedTenantCount`, `PublishJobId`, `TargetResource` = `{Kind}:{Key}@v{Version}`).
- **Platform defaults admin** (`platform:defaults:manage`): four controllers (action floors, event responses, built-in replies, TTS voice) each with read, blast-radius preview, write, under `api/v1/admin/platform-defaults/*`. **Per-channel reset** uses `IPlatformDefaultRestoreService` (kinds `pipeline`, `timer`) plus family resets on event responses, commands, economy games and TTS config.
- **Admin tabs** are grouped by the operator's question, five groups (`AdminTabGroup`): Activity, People, Billing, Safety, Configuration. `Support`, `TrustSafety`, `DataRequests`, `PlatformBot`, `PlatformDefaults` appear only when a client is wired.

### Open

- Existing tenant rows made by the old seeders need a one-time backfill of `PlatformSource*` or they are excluded from every `update_in_place_where_untouched` publish. Not checked this round whether the backfill ran: `PlatformContentDefinitionSeeder.cs` exists, the backfill pass itself was not located.
- Any schema change here lands in both migration assemblies (`two-migration-assemblies-always-both`).

## admin-console-map

Date: 2026-10-30. Author: Arc. Scope approved by Stoney 2026-10-30; page layouts are proposals.

Stoney's answers (2026-10-30), verbatim where quoted:
- G1: "New admin read" (one admin endpoint per channel with sections; support sessions do not pass the channel checks). **Built:** `Api/Controllers/V1/AdminChannelDiagnosticsController.cs` (`admin/channels/{broadcasterId}/diagnostics`) with sections in `Infrastructure/Admin/Diagnostics/` (summary, runs, connections, eventsub, moderation, tts, dispatch).
- Reasons: "Access logs facing the user are only needed when they grant me the ability to act in their name, read only insights should not require this". Read-only admin reads ask for no reason; act-as keeps its reason.
- Scope: "Yes, build it", in the build order below. Channels and Tenants: "Merge".
- Correction (overrides "Merge" and every "Channel list" row): "one correction that needs to be made is that users and channels are one and the same entiry, just with different data type access on twitch's side. tenants are people who are actually part of the system so this needs to be corrected in the admin pannels" and "so people that are viewers on multiple platforms (and link their twitch and youtube together) are also tennants but without the full onboarding as a streamer".
- Stoney, 2026-10-30: "i tried to debug anda_six's issues myself but i have no tools for this like i asked for. impersonation does nothing on the new ui. i need highly detailed and informative and feature rich tools in the admin pannel". And on three layouts for one channel page: "Too short sighted view of the scope".
- Health signals (G3), verbatim: "Health checks that a user can act on should be shown to the user, something only I can act on should be shown to me".

Decision (Arc, from the correction): a **tenant** is a person who joined the system (a streamer with a `Channel` row, or a signed-in viewer with an `AuthSession` and no `Channel`). One **Tenants** list replaces the Channels and Users pages; the console opens per tenant; channel tabs show only for a streamer. A person who only chats is not a tenant (Support search still finds them). `User` and `Channel` tables stay as they are. Act-as is out of scope here (`S-ADMIN-ACT-AS`).

### Root causes the map answers (facts, 2026-10-30)

1. Admins cannot read a channel's data without acting as someone (`[RequireAction]` checks the user's role in the current channel). Answered by G1 (built).
2. The error budget counts webhook deliveries only (`AdminService.GetErrorBudgetAsync`).
3. Server exceptions are not stored (Serilog console and 30-day rolling file only).
4. A run row has no link to its trigger event (`PipelineExecution` has no `CorrelationId` or event id). Not checked this round whether G4 landed: `git grep TriggerEventId` found no match in `server/src` outside migrations.
5. The `EventJournalEntry` DTO hides correlation, causation and payload.
6. The admin "events" feed is the last 20 `ChannelEvents` only.
7. `AdminSupportService.GetPersonHistoryAsync` is the pattern to reuse: audited cross-tenant reads.
8. `AdminHub` can carry a live tail.

### Benchmark conclusion (six operator consoles, fetched 2026-10-30)

Sources: Stripe Workbench (docs.stripe.com/workbench/overview), Stripe Connect dashboard (docs.stripe.com/connect/dashboard), Sentry Issues (docs.sentry.io/product/issues/), Inngest runs and replay (inngest.com/docs/platform/monitor/inspecting-function-runs), Supabase Logs (supabase.com/docs/guides/telemetry/logs), Vercel Runtime Logs (vercel.com/docs/logs/runtime), Twitch Mod View (help.twitch.tv/s/article/mod-view). What we need (proposal): one search box for any id or name; a tenant list with a "needs help" filter; per-tenant "actions required" on top; a run trace (trigger event, step timeline, failing step, retries, outgoing calls); error groups with counts and first/last seen; an event explorer with type wildcards and resend; live tail; replay; a shareable URL for every view; a person card across channels; health with history; retention stated on every log page.

### Map (proposal)

Navigation groups in operator order (find, see if broken, see why, fix): 0 Everywhere (search palette, breadcrumb, Copy link); 1 Home (triage); 2 Channels (list, console with tabs); 3 People; 4 Runs and errors; 5 Events; 6 Deliveries; 7 Jobs; 8 Bot and connections; 9 Billing and limits; 10 Content and defaults; 11 Trust and safety; 12 Security and audit; 13 Platform health. The live nav is `dashboard/src/layouts/dashboard/adminNavigation.ts` (5 groups, 23 flat routes today).

Deep links (one URL per object, filters in the query string): `/app/admin/channels/:channelId/:tab?`, `/app/admin/people/:userId/:tab?`, `/app/admin/runs/:runId`, `/app/admin/events/:eventId`, `/app/admin/errors/:groupKey`, `/app/admin/jobs/:jobId`, `/app/admin/deliveries/:kind/:id`. View preferences use `useLocalStorage` under `nnz.admin.<page>.<name>`. Components come from `dashboard/src/components/ui` (table, tabs, sheet, command, breadcrumb, card, collapsible, alert-dialog). Sleak rules apply (one primary action per group, scarce accent, concentric radius). Destructive actions use an alert-dialog with a reason field and a blast-radius preview.

Page status of the 57 rows of the map (counted 2026-10-30): 18 exist (mostly configuration pages: billing, content, platform defaults, spam defaults, feature flags, trust and safety, data requests, access, providers, platform bot, event replay, scheduled jobs, system), 15 thin, 24 missing. The missing ones are diagnosis pages: global search, runs explorer, run detail with step timeline, error groups, event explorer and detail, live tail, projections lag, delivery log beyond webhooks, suspended runs, background services, cross-tenant connections health, limit hits, TTS performance, sessions, security notices, server log, and most channel console tabs (summary, runs, events, connections, queues, chat and moderation). Channel console tabs Billing and Data exist (`BillingChannelPanel.vue`, `TenantActions.vue`).

### Gaps (G1 to G18)

Rule: one parameterized read per family; each item is a small registered class (`one-parameterized-read-not-many-endpoints`). Read-only admin reads take no justification and are gated by the platform-admin permission; the IAM audit records them internally.

| Id | Gap | Status |
|---|---|---|
| G1 | Admin read of one channel's data | Built (`AdminChannelDiagnosticsController.cs`, `IChannelDiagnosticSection`) |
| G5 | Run failure shape (`FailureKind`, limit key and value, host-call spans) | Built (`Domain/Commands/Enums/RunFailureKind.cs`, `PipelineExecution.FailureKind`, `Application/Abstractions/Pipeline/RunFailureShape.cs`) |
| G6 | Connection health for any channel, all providers | Built as section (`ChannelConnectionsDiagnosticSection.cs`); cross-channel `admin/connections` not found |
| G7 | Conduit and shard state; `POST admin/channels/{id}/eventsub/resubscribe` | Section exists (`ChannelEventSubDiagnosticSection.cs`); resubscribe action not found |
| G17 | `SynthesisMs` on `TtsUsageRecord` | Built (`Domain/Tts/Entities/TtsUsageRecord.cs:56`) |
| G2 | Global search `GET admin/search` (registered `IAdminSearchProvider`) | Open (git grep 2026-12-13: no match) |
| G3 | `GET admin/attention` ranking by failures (registered `IAttentionSignal`; user-fixable signals also reach the streamer, operator-only reach this console) | Open (no match) |
| G4 | `CorrelationId` and `TriggerEventId` on `PipelineExecution`; `GET admin/runs`, `GET admin/journal` | Open (no match) |
| G8 | Suspended runs read (`PipelineRunStates`), cancel and resume | Open |
| G9 | Usage history (`period`, `granularity=day`) and a limit-hit record | Open |
| G10 | Error store (Serilog sink to a bounded table) and `GET admin/errors` grouped by fingerprint (registered `IErrorSource`) | Open (no match) |
| G11 | `GET admin/sessions`, `DELETE admin/sessions/{id}` with audit | Open (no match) |
| G12 | Compliance and deletion audit as sources on `admin/audit`; consents section | Open |
| G13 | Live tail: `AdminHub` group `admin-channel:{id}` | Open |
| G14 | Projection checkpoint and lag in `admin/eventstore/projections` | Open |
| G15 | `GET admin/deliveries?kind=webhook,discord,chat,alert,tts` (registered `IDeliverySource`) | Open (no match) |
| G16 | `IWorkerStatusReporter` for hosted services | Open (no match) |
| G18 | Security notices admin read (check first) | Open, not checked |

### Build order (proposal, "most useful for debugging a streamer's failure first": the anda_six case)

Done: slice 1 (G1 summary and runs), slice 4 (G5), slice 5 (G17). Open, in order: console routes and merged Tenants list (`/app/admin/channels/:channelId/:tab?`, old pages redirect); Runs tab and run detail with step timeline; run detail shows host calls, failure kind and limit plus Usage tab with G9 history; Connections tab (G6) and EventSub tab (G7); run correlation (G4a) with Events tab and Event detail; Summary tab with G3 signals; Home triage with ranked channels; cross-tenant Runs explorer (G4b); Error groups (G10); Search (G2); People console (merge Users and Support); Delivery log (G15); Queues and Suspended runs (G8); Live tail (G13); Content tab sections; Chat and moderation tab; error budget over all sources; Server log page; Sessions (G11); audit sources (G12) and Security notices (G18); Projections lag (G14), Background services (G16), health history. Done-when for each: the page opens from a URL after reload and its source returns real data for any channel with an audit row.

### Open questions for Stoney

1. Must every admin read of one channel ask for a reason, or only reads of message text and event payloads? (His 2026-10-30 answer above says read-only needs none; confirm for message text and event payloads.)
2. Decision recorded: G1 is a new admin read family (Stoney, 2026-10-30); Channels and Tenants merge into one Tenants list (his correction above).

## deployment-distribution

Packaging, run and first-boot sequence, SaaS scale-up path, KEK bootstrap, static hosting (P5) and LAN discovery (P6). This is a rulebook: it composes mechanisms owned by `twitch-platform.md` (platform-conventions §3.3 `IDeploymentProfileService`), `scaling-qos.md`, `rollout-updates.md` and `data-schema.md` (gdpr-crypto §7 `IKeyVault`). It adds no domain events, schema or action keys. The one net-new dependency is `Makaretu.Dns.Multicast` (mDNS).

> **RESTRICTED:** you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community (desktop or docker) is always free. Every surface that documents `saas` must carry this marker.

### 1. Distribution model: one codebase, three artifacts

| Mode | Packaging | Acquired as | Infra |
|---|---|---|---|
| `self_host_lite` | single self-contained per-OS binary (`nomnomz`) | `./deploy.sh desktop` / `.\deploy.ps1 desktop`, or the `binaries` job in `.github/workflows/release.yml` (GitHub Release assets on every `stable` release, one archive per RID: win-x64, linux-x64, linux-arm64, osx-x64, osx-arm64) | none: SQLite, in-process cache and bus, WebSocket EventSub |
| `self_host_full` | Docker image plus bundled compose | `./deploy.sh docker`, image `ghcr.io/nomercylabs/nomnomzbot` via `API_IMAGE` | Docker; compose brings Caddy, Postgres, Redis, Adminer |
| `saas` (RESTRICTED) | the same Docker image run as a fleet | `./deploy.sh saas` | Postgres, Redis, proxy, the phase infra below |

Binary and image come from the same solution. The mode is auto-detected once at boot (`IDeploymentProfileService.DetectAndPersistAsync`; override keys `Deployment:Mode` first, then `App:DeploymentMode`; underscores in the value are ignored; the compose maps `DEPLOYMENT_MODE` onto `Deployment__Mode`). Every swappable adapter is DI-selected from the resolved snapshot. Distribution decides how the bits arrive, the boot probe decides which adapters wake up.

Facts to keep (read from the artifacts):
- Binary: `dotnet publish server/src/NomNomzBot.Api -c Release -r <rid> --self-contained true`, `PublishSingleFile`. The Vue dashboard is not embedded: the `BundleDashboard` target (`-p:BundleDashboard=true`) copies the Vite build into `wwwroot/` beside the exe. Data folder (`SelfHostDataPaths`): `%LOCALAPPDATA%\NomNomzBot`, `~/.local/share/NomNomzBot`, `~/Library/Application Support/NomNomzBot`; `NOMNOMZ_DATA_DIR` overrides. It holds `nomnomz.db`, `keys/` (KEK, JWT secret) and logs.
- Image: built from the repo-root `Dockerfile`; tags are branch name, `sha-<short>` and `latest` (master only); no semver tag; single-arch amd64. `GIT_SHA` is stamped so `/health/version` reports the build. No KMS or Azure Key Vault code is in the image.
- Compose: `caddy` (owns `${API_HTTP_PORT:-5080}`), `api-blue` and `api-green` (one runs in steady state), `postgres:16-alpine`, `redis:7-alpine`, `adminer` (loopback). The `Caddyfile` uses `lb_policy first` with an active `/health/ready` poll every 5 s and `lb_try_duration`. TLS terminates at the operator's own proxy.
- `scripts/switchover.ps1` is the zero-downtime update: it re-derives the live colour from `docker ps`, brings the idle colour up, waits for its `/health/ready`, then stops the old colour (SIGTERM, up to 30 s, SIGKILL). If the idle colour never turns ready the script stops it, keeps the old one and exits non-zero. It never edits the Caddyfile. A remote host uses `NOMNOMZ_DEPLOY_SSH`, `NOMNOMZ_DEPLOY_KEY`, `NOMNOMZ_DEPLOY_DIR`. No auto-updater (`watchtower`) may point at `api-blue` or `api-green`.
- `deploy.sh` / `deploy.ps1`: `desktop`, `docker` (generates `JWT_SECRET`, `ENCRYPTION_KEY`, `POSTGRES_PASSWORD`, forces `DEPLOYMENT_MODE=self_host_full`, polls `/health/ready` for up to 3 min), `saas` (fail-closed guards: public HTTPS `API_BASE_URL`, non-default secrets, sets `TRUSTED_PROXY_NETWORKS` when needed). `.env.example` is the only committed env template.

### 2. Run and first-boot sequence (binding order, all modes)

1. Resolve the profile (probe Docker, Postgres, Redis; honor override; probe CPU and memory to size `Scaling:*`; upsert the single-row `DeploymentProfile`; emit `DeploymentProfileResolvedEvent`) before the host starts.
2. Bind adapters (`AddDeploymentAdapters`): DB, cache, bus, EventSub transport, executor, `IKeyVault`, `IChatProvider`, `IRateLimiter`, `IFairWorkScheduler`, `IRunOnceGuard`.
3. Bootstrap the KEK (section 7) before migrations and seeding.
4. Migrate once against the provider's migration set, under `IRunOnceGuard` (pg advisory lock on full and SaaS, no-op on lite).
5. Seed reference data via the ordered `ISeeder` scan, also guarded.
6. Start hosted services: workers, the EventSub transport (WebSocket by default; the conduit provisioner only when `EventSub:Conduits:Enabled`, under `IRunOnceGuard`), and on self-host only the mDNS advertiser.
7. Map the pipeline: controllers, hubs, static files plus SPA fallback, `/health/*`.
8. Go ready: `/health/ready` turns green only when DB is reachable, migrations applied, cache and bus resolved and the EventSub transport is up. It is the single readiness gate for compose healthchecks, deploy scripts and the SaaS proxy. `/health/live` is liveness.

Per mode: `lite` is stop, start, auto-migrate, ready (a brief gap is fine). `full` updates through `switchover.ps1`. `saas` replicas run the guarded steps on exactly one replica and join the proxy pool only after `/health/ready`; the mDNS advertiser is not registered on SaaS.

### 3 and 4. SaaS baseline and scale-up (RESTRICTED, NoMercy Labs only)

Phase 1 is one VM on Docker for cost: Caddy or nginx (no sticky sessions, drains on rollout), N stateless api replicas, self-managed Postgres and Redis, cluster singletons under `IRunOnceGuard`, secrets as environment files, KEK derived from `ENCRYPTION_KEY`.

| Phase | Topology | Promote when (any) |
|---|---|---|
| 1 Single VM | proxy plus N replicas plus Postgres plus Redis in compose | CPU at or above 70% sustained at peak, the box cannot hold the stack, about 50 to 100 active channels, or the backpressure controller hits Amber regularly |
| 2 Multi-VM plus managed data | 2 to 3 api VMs, managed Postgres with a read replica (`IReadDbContext`), managed Redis, object storage | journal write throughput strains one Postgres, about 500 tenants, MRR clears the managed-data bill, or one VM's failure is too large a blast radius |
| 3 Kubernetes | Helm chart, HPA on CPU or queue depth, managed Postgres and Redis, CDN, KEK to cloud KMS (not built) | load varies enough that manual scaling wastes money, several thousand tenants, revenue funds it, or an SLA needs multi-AZ |

Rule: promote on a watchable signal (CPU, Amber or Red pressure from `SystemPressureChangedEvent`, tenant count, write throughput, MRR versus the next bill), never on vanity. Each phase inherits the previous code unchanged.

### 5. Serving the Vue dashboard and public pages (P5)

The api host serves the dashboard from `wwwroot/` (Docker image copies it from its Node stage; `wwwroot/` is gitignored; there is no `web/` folder). `UseDashboardStaticFiles()` plus `MapFallbackToFile("index.html")`; unknown paths under `/api`, `/hubs`, `/health` are 404, never the shell (`Api/Configuration/DashboardShellExtensions.cs`). The served build talks only to its own origin, so it needs no CORS (`Cors:Origins` is for other origins). Public pages (song requests, overlays, OAuth landing) are plain endpoints on the same host. On SaaS the bundle is identical and fronted by the proxy or CDN.

### 6. LAN discovery (P6, self-host only)

- **Listen port** (`ListenPortBootstrap` and `ListenPortResolver`, pre-host): first boot prefers the configured port (default 5080); a stale duplicate of the bot itself (process name equals ours) is killed; an unrelated holder means bind a free ephemeral port; the bound port is locked in `<data>/listen-port`. A process is killed only when its name positively matches our exe, never on a guess. Later boots must keep the locked port because OAuth redirect URLs are tied to it; if an unrelated app holds it, boot aborts with `ListenPortLockedException`. `App:BaseUrl` follows the bound port unless an explicit external `App:BaseUrl` is set.
- **mDNS**: `MdnsAdvertiserHostedService` (registered at `Infrastructure/DependencyInjection.cs:126`, self-host only, not added on SaaS) announces `_nomnomz._tcp` with the display name, host, locked port and a TXT record with base path, scheme and `instance` id. Library: Makaretu.Dns.Multicast (MIT).

### 7. KEK bootstrap and secret custody

As built, one adapter for every mode: `OsSecureStoreKeyVault` (`local_aes`), registered unconditionally. The root KEK (32 bytes) resolves lazily: (1) `Encryption:Key` set (env `ENCRYPTION_KEY`): HKDF-SHA256 derivation, `kekReference` `config:hkdf`, and `StartupSecretGuard` refuses the dev key outside Development; (2) no key on Windows: DPAPI-protected random KEK at `<data>/keys/root-kek.dpapi`; (3) no key elsewhere: boot fails with `InvalidOperationException`. Wrap is AES-256-GCM under a fixed AAD. The JWT secret on self-host is generated once into `keys/jwt-secret.bin` (`SelfHostSecretStore`). Losing or rotating the KEK invalidates every stored DEK and therefore OAuth tokens (re-auth, per `CLAUDE.md`).

Open (not built, do not describe as shipped):
- **`S-KEK-LINUX-MAC`**: macOS Keychain, Linux libsecret and a headless file fallback. Proof it is open: `OsSecureStoreKeyVault.cs:27` and `:217` name them as follow-up. Until then a Linux or macOS `lite` binary needs `ENCRYPTION_KEY`.
- **SaaS Phase 3 cloud KMS** (`kms_envelope` via `AzureKeyVaultKeyVault`): no such class and no Azure package reference. When it lands the upgrade is a KEK re-wrap of the DEKs, not a data re-encryption.

### 8 to 10. Decisions (resolved)

1. Three artifacts, two packaging strategies, one codebase.
2. SaaS starts cheap on Docker and scales on triggers (section 4).
3. The bot serves its own frontend, single origin (section 5).
4. Self-host advertises on the LAN, SaaS does not (section 6).
5. KEK custody: one adapter today, KMS later (section 7).
6. Migrate-on-boot runs after KEK bootstrap and before traffic, under `IRunOnceGuard`; `/health/ready` is the one readiness contract.
7. Ownership: this spec owns artifacts, run sequences, SaaS phasing, static hosting, mDNS and KEK bootstrap order; the profile axis, migration discipline, `IKeyVault` adapters, stateless topology and frontend connection model stay with their owning specs.

## rollout-updates

A rulebook: how changes ship without downtime. It defines process and discipline, not entities or services. Owns the deploy sequence, migration discipline, staged-rollout playbook, event-evolution rule and the drop-a-class path. References: `IFeatureFlagService` (platform-conventions §3.4, schema P.13), `IEventUpcaster` (event-store §3.6), auto-discovery (backend-structure §4), `DeploymentProfile` (P.12), `IRunOnceGuard`, `IActiveInstanceGate` (`Application/Common/Interfaces/`).

### 1. Deploy model

- **Compose (`self_host_full`, single-node `saas`): blue/green behind Caddy.** The root compose has no `api` service; Caddy fronts `api-blue` and `api-green`. `scripts/switchover.ps1` (and the CI `deploy` job over SSH) is described in deployment-distribution section 1. Caddy's active `/health/ready` poll moves traffic; the script never edits the Caddyfile.
- **Multi-replica SaaS fleet** (RESTRICTED, NoMercy Labs only): rolling update over the stateless pool, proxy drain, readiness-gated rejoin.
- **No lost or duplicated events in a handover: `IActiveInstanceGate`.** The incoming colour starts as a standby (holds a standby claim, retries the `eventsub-chat-ingest` lease every 2 s, opens no owner sessions and creates or deletes no subscriptions). The outgoing colour closes its sockets first, releases the lease after, and probes the standby claim at shutdown (`HasWaitingSuccessorAsync`): held means blue/green handover, free means a real outage.
- **Conduit mode is OFF by default** (`EventSub:Conduits:Enabled`). It was made opt-in after the first conduit deploy (2026-09-29) left the bot deaf for 18 minutes. Do not call conduits what makes a roll lossless until the takeover is proven against live Twitch (CLAUDE.md records the takeover as proven on the dev box on 2026-09-30; S-CONDUIT-LIVE in the execution plan tracks the rest).
- **Desktop (`lite`):** single-process restart; the WebSocket EventSub transport reconnects with backoff, the app auto-migrates on startup.
- Migrations run before new instances take traffic, under one migrator (`IRunOnceGuard`). Because every migration is additive, old instances keep serving during the roll.

### 2. Database migrations: forward-only, expand-contract

One rule: **a migration must never break the currently running code.** Old and new instances share one database during a roll.

1. **Expand** (release N): add the new shape beside the old (nullable column, new table, new index); backfill and dual-write if needed.
2. **Contract** (release N+1, after every instance runs the new code): drop or rename the unused column. Destructive DDL is always a later, deliberate migration.

- Two provider sets, always both: Postgres in `Infrastructure/Platform/Persistence/Migrations`, SQLite in `NomNomzBot.Migrations.Sqlite`. Each has its own design-time factory; point `dotnet ef` at the matching project.
- Auto-migrate on startup (`IHost.MigrateAsync()` before `RunAsync()`) under `IRunOnceGuard`.
- Never edit a shipped migration; append a new one.
- Upgrade proof, not fresh-install proof (the S005 unique-index incident): `scripts/migration-check.ps1` migrates a throwaway database to the previous migration, optionally plants rows, applies the newest and reports. One provider per run; local script (build-server skill), not a CI job.

### 3. Event-schema evolution

The `EventJournal` is append-only. An additive payload change needs nothing. A breaking change bumps `EventJournal.EventVersion` and registers an `IEventUpcaster` for `(EventType, FromVersion)`; `IEventUpcasterRegistry` chains versions on read (`Application/Contracts/EventStore/IEventUpcaster.cs`).

### 4. Adding commands, actions and projections

User-authored commands, timers and event responses are runtime DB rows, no deploy. System-authored artifacts (`ICommandAction`, `IProjection`, `ISeeder`, `IEventUpcaster`, `IDomainEventHandler`) are drop-a-class: the assembly scan registers them. A new `IProjection` backfills itself (empty checkpoint, journal replay). A risky or incomplete action ships behind a feature flag.

### 5. Feature-flag staged rollout (playbook over `IFeatureFlagService`)

Evaluation precedence is owned by platform-conventions §3.4 (tenant override, then global toggle and rollout percent, then tier floor, deployment gate, consent gate; cached `ff:{key}:{broadcasterId}`, invalidated by `FeatureFlagChangedEvent`). The rollout-percent bucket must use a stable, process-independent hash of `BroadcasterId:Key` (FNV-1a or xxHash), never `Object.GetHashCode`.

Ramp: dark-launch (`IsEnabledGlobally=false`, `RolloutPercentage=0`), then per-channel overrides for beta channels, then raise the percentage (1, 5, 25, 100; bucketing is monotonic), then tier, deployment and consent gates where relevant, then GA (remove beta overrides). Kill-switch: set global false or a per-channel override false; invalidation is live. In code: `IsEnabledAsync(key)` at the feature entry point, disabled returns `FEATURE_DISABLED`. Admin writes go through the flag admin surface (`featureflag:write`).

### 6. The release gate (enforced versus review-only)

There is no single automated release-gate job. CI (`.github/workflows/ci.yml`) runs `test` and `contract`, builds and pushes the image, then `deploy` does the blue/green swap.
1. Migrations are expand-only: PR review only.
2. Both provider sets generated and applied: `slice-check.ps1` formats both; `migration-check.ps1` is local and one provider per run; "exists in both assemblies" is PR review only.
3. New feature flags default OFF: PR review only.
4. Readiness probe gates traffic: enforced by `switchover.ps1` and the CI `deploy` job (the old colour stops only after the idle colour's own `/health/ready` returns 200).

Sequence: build image, start the idle colour (the one migrator), wait for `/health/ready`, stop the old colour with a drain window, ramp new flags.

### 7 and 8. Decisions (resolved)

Compose deploys are blue/green behind Caddy with `IActiveInstanceGate`; SaaS rolls over the stateless pool; desktop is a single-process restart; conduit delivery is opt-in. Migrations are forward-only expand-contract in both assemblies. Event evolution uses upcasters. Rollout uses the existing flag service. Adding capabilities is drop-a-class. This spec owns the playbook only.

## scaling-qos

Cross-cutting QoS layer: horizontal and vertical scaling, log-first runtime, per-tenant fairness, rate limiting, backpressure, chat transport, data tier. Everything is profile-adapter-selected on the single `DeploymentProfile.Mode` axis (SaaS Postgres, Redis, distributed; self-host SQLite, in-process, single node).

### Build status (git grep 2026-12-13, `server/src`)

| Part | Status | Proof |
|---|---|---|
| Chat transport (`IChatProvider`, `IChatPlatform`, `ChatPlatformRouter`, `IInboundOriginChatSender`, shaper, send queue) | Built | `Infrastructure/Chat/ChatPlatformRouter.cs`, `OutboundChatShaper.cs`, `TokenBucketChatSendQueue.cs` |
| `IRunOnceGuard`, `IActiveInstanceGate` | Built | `Application/Common/Interfaces/IRunOnceGuard.cs`, `IActiveInstanceGate.cs` |
| `LimitedResourceRegistry` and `[CountedResource]` guard | Built | `Application/Contracts/Billing/LimitedResourceRegistry.cs`, `Domain/Billing/CountedResourceAttribute.cs` |
| Helix rate limiting | Built as `TwitchRateLimiter` only | `Infrastructure/Platform/Transport/Helix/TwitchRateLimiter.cs` |
| Log-first runtime (`CommandLogEntry`, `ICommandLog`, `LogProcessorHostedService`), `IFairWorkScheduler`, generic `IRateLimiter` (Redis and in-process), `IReadDbContext`, backpressure and `SystemPressureChangedEvent` | Not built | `git grep` of those names in `server/src` finds no match except `IRateLimiter` (hit only in `DependencyInjection.cs` and `TwitchRateLimiter.cs`) |

### Decisions (binding, kept)

- **D1 Log-first runtime (design).** Every inbound action is authorized at the edge, appended as a durable `CommandLogEntry` (O(1)), and ACKed. Workers claim lazily, re-check invariants at processing time, execute, emit domain events. The append is the only synchronous hot-path work.
- **D2 Stateless nodes are gated on `EventSub:Conduits:Enabled` (default off).** Off: per-owner EventSub WebSocket sessions carry Twitch ingest, so a node holds live per-owner state. On: two conduit shards carry ingest and any node serves any channel. Chat outbound has no per-channel socket (`IChatProvider`). The EventSub webhook controller and HMAC verifier are not built.
- **D3** In-memory runtime state is a rebuildable cache (reconstructable from Postgres). **D4** Distributed rate limiting: a global Helix client-id bucket (720 per 60 s, 90% of 800) with per-channel sub-budgets `max(8, floor(720/activeChannels))`, plus tier-weighted per-tenant inbound buckets. **D5** Per-tenant fairness via rank fairness (`IFairQueue<T>`) keyed by `BroadcasterId`, bounded by per-tenant concurrency. **D6** Three lanes: `critical` (chat replies, moderation), `standard`, `background` (sheds first). **D7** Backpressure, never collapse: Green below 0.85 saturation; Amber at 0.85 or critical depth above 1000 pauses `background`; Red at 0.95 or depth above 5000 defers over-share `standard` work and answers 429 to tenants over their bucket; critical is never shed. **D8** Postgres primary with read replicas (`IReadDbContext`), event journal and command log partitioned monthly, Redis for cache, buckets and pub-sub; RLS isolation. **D9** Vertical scaling by `Scaling:*` knobs (`WorkerCount` 8/4/2, `CriticalReserveFraction` 0.5, pool sizes, backpressure thresholds, `Retry:*` MaxAttempts 8, base 2 s, cap 5 min). **D10** Self-host collapses every distributed mechanism to in-process behind the same boot switch. **D11** Every limit is a safety baseline for all hosted tenants plus tier headroom (`base` < `pro` < `premium`, no free hosted tier); self-host is sized to its detected host with `-1` per-tenant caps.

Tier tables (design, `TierLimit` keys): `worker_concurrency` Base 5, Pro 15, Premium 40; `rate_api_per_min` 300/1200/3000; `rate_command_per_min` 120/600/2000; `rate_webhook_in_per_min` 300/1200/6000; `rate_song_request_per_min` 30/60/120; platform and IAM endpoints are exempt.

### Chat transport (as built)

Two routing keys: tenant-keyed `IChatProvider` (pipelines, timers, announcements, dashboard composer; platform from `Channel.Provider`, null means Twitch) and origin-keyed `IInboundOriginChatSender` (answers on the platform the message arrived on). Implementations: `HelixChatProvider`, `KickChatPlatform`, `YouTubeChatPlatform`; no X platform yet. An unregistered provider drops the send honestly (`unsupported_provider`), never falls through to Twitch. Send pipeline: bot-line prefix (`Channel.BotLinePrefix`, max 16 chars, skipped for `SendMessageAsBroadcasterAsync` and when a dedicated bot account is connected), `BotEmittedLine.Stamp` loop guard, `IOutboundChatShaper.Shape` (budgets from `ChatPlatformLineLimits`: Twitch 500, Kick 500, YouTube 200, X 280), then `TokenBucketChatSendQueue` (per `{broadcasterId}:{provider}`, 20 tokens over 30 s, coalesces identical in-flight sends). Open: the queue is per node, not role-aware, and not yet an `IRateLimiter` caller.

### Per-unit resource budgets (as shipped)

`LimitedResourceRegistry` has two classes. `NEAR_FREE` (one cheap DB row: commands, timers, event responses): a generous abuse floor, never a paid ceiling; the billing seeder no longer writes per-tier rows for them. `COST_DRIVING` (`tts_max_characters`, `sandbox_exec_ms`, `sound_clip_storage_bytes`, `channel_asset_storage_bytes`): tier-scaled. Enforcement and `GET /api/v1/billing/usage` use the same `IResourceQuotaService.GetCurrentCountAsync`, so the shown number matches the refusing number. Per-file size caps survive any tier. Self-host enforces only the safety baseline. A failed usage report never blocks a create. Known gaps, not oversights: bandwidth or egress is not metered; retained `EventJournal` rows have no retention policy to limit. Pipeline admission, sandbox `ScriptResourceBudget`, webhook caps and regex timeouts stay owned by their specs.

### DI and dependencies

Registration lives in `Infrastructure/DependencyInjection.cs` (chat platforms behind the router, `IRunOnceGuard`, conduit coordinator only when the flag is on). Dependencies: `StackExchange.Redis` (Lua token bucket, design), in-box `System.Threading.RateLimiter` (self-host, design), existing `IFairQueue<T>`, EF Core with Npgsql partitioning. No new third-party dependency.

## backend-structure

One home for every backend artifact, and the line between the protected engine and editable content. Applies to `server/src` (five projects: Domain, Application, Infrastructure, Api, `NomNomzBot.Migrations.Sqlite`).

### Decisions (binding)

- **D1 Project = layer.** `Domain` then `Application` then `Infrastructure` then `Api`; dependencies point inward only.
- **D2 Module-first inside every layer** (`<Module>/<ArtifactType>/`, never by provenance). Banned folder names: `General`, `Application` under Infrastructure, `Misc`, `Helpers`, `Utils`, `Common` dumping grounds, `Stubs`, `Generated`.
- **D3 Closed artifact taxonomy.** Entity (`<Module>/Entities/`), value object, enum, domain event, domain interface in Domain; service interface (`<Module>/Services/`), DTO (`<Module>/Dtos/`), abstraction contract (`Abstractions/<area>/`) in Application; service impl, repository and EF configuration (`<Module>/Persistence/`), bot command, pipeline action (`<Module>/PipelineActions/`), condition, event handler, job, projection, seeder (`Content/<Module>/`) in Infrastructure; controllers (`Controllers/V1/`), hubs, hub broadcasters (`Hubs/Broadcasters/`), middleware in Api; the Postgres migration set in `Platform/Persistence/Migrations/`, the SQLite set in `NomNomzBot.Migrations.Sqlite/Migrations/`. A domain event handler (logic, Infrastructure) differs from a hub broadcaster (transport, Api). `CacheInvalidationBroadcaster` pushes `Invalidate{ key, exact }` in the frontend `QueryKey` vocabulary to the channel's `DashboardHub` group.
- **D4 Engine versus feature by location.** `Infrastructure/Platform/` is the engine; named domain modules are user-facing; `Domain/Platform/` is the shared kernel. Modules: Chat, Commands, Rewards, Music, Economy, Moderation, Analytics, Tts, Discord, Widgets, Stream, Integrations, Identity, Community, Dashboard (the last two are read-only aggregators).
- **D5 Auto-discovery.** Hand-rolled reflection in `AssemblyScanExtensions` (no Scrutor). Two installers: `AddApplication` (validators only) and `AddInfrastructure` (every concrete artifact, via `AddImplementationsOf`, `AddOpenGenericHandlers`, `AddServicesByConvention`, `AddRepositoriesByConvention`, `AddHostedWorkers`). Lifetimes by convention: strategies transient; services, handlers, repositories, projections, seeders scoped; workers and registries singleton. Two impls of one interface are a build-time failure resolved by a profile decorator, never a `switch`.
- **D6 Content is data.** Shipped-but-editable defaults live in `Infrastructure/Content/<Module>/` as `ISeeder`s. Each `ISeeder` declares `int Order` (ascending; sequential in one transaction; idempotent upsert by natural key; a seeder orders after every seeder it FK-references). Backfill seeders run at 900 and above. The canonical order is generated from the code: read `int Order` in `Infrastructure/Content/**`. `DeploymentProfile` is not a seeder.
- **D7 One pipeline.** Contracts in `Application/Abstractions/Pipeline/`; the single `PipelineEngine` and registry in `Infrastructure/Platform/Pipeline/`; core actions in `Platform/Pipeline/CoreActions/`; side-effecting actions in `<Module>/PipelineActions/`.
- **D8 Scaffolds, not Roslyn.** `dotnet new` templates per artifact type.
- **Two migration sets, always both.** A SQLite-only migration passes local tests and breaks `self_host_full` and `saas`. Prove with `scripts/migration-check.ps1`; commands are in `.claude/docs/reference/backend-architecture.md`.

### Open: migration map and taxonomy linter

The type-first to module-first cleanup map and the `taxonomy-linter` CI gate (banned folder names, wrong-home artifacts, a second `PipelineEngine`, manual DI of scannable types, namespace not equal to folder) are design. Not checked this round which rows of the old migration map are finished; `git grep -l taxonomy-linter -- scripts .github` was not run.

## marketplace
Built (git grep 2026-12-13): `server/src/NomNomzBot.Application/Marketplace/Services/` (`IBundleImportService`, `IMarketplaceClient`, `IMarketplacePublisherTokenService`), `Api/Controllers/V1/BundlesController.cs`, `MarketplaceController.cs`, `Infrastructure/Marketplace/FirstPartyBundles/`. Entities, events, DTOs and routes live in that code, not here.

### Decisions (binding)

- D1: The portable artifact is a ZIP with a standard schema per type. `/manifest.json` (`BundleManifest`) plus per-type folders. Each type has a versioned export contract (`BundleFormat`).
- D2: Exports carry definitions and assets only. No tokens, secrets, API keys, per-viewer data or runtime counters. Enforced by an allowlist in the export mappers.
- D3: Local import and export need zero infra. The marketplace is optional on top.
- D4: Imported code is sandboxed and lands disabled. Imported pipelines run with the importer's own roles. Import shows a capability summary (`BundleConventions.ActionCapabilities`).
- D5: The hosted marketplace is security-vetted (scan plus human review for risky content). The bot is only a client.
- D6: Installs are tracked in `InstalledBundle` (update and uninstall). Conflict policy: `rename` (default), `overwrite`, `skip`. Import is all-or-nothing.
- D7: The marketplace URL is the `Marketplace:Url` option (default `https://marketplace.nomnomz.bot`). Empty URL gives `MARKETPLACE_UNAVAILABLE` with zero requests. Publisher token custody is `IIntegrationTokenVault` (provider `marketplace`).

### As built (kept facts)

- Routes are channel-routed: `channels/{channelId}/bundles/...` and `channels/{channelId}/marketplace/...`.
- Item types: pipeline, command, widget, sound, custom data source, asset, event_response, reward, timer, chat_trigger, pick_list, code_script. Bound pipelines travel as `pipeline:<name>` dependency edges and re-link by name.
- `event_response` upserts per event type regardless of policy. `reward` never exports Twitch ids and imports as a local definition. `code_script` import always ends disabled.
- Bundle size cap is 20 MB at inspect and import. Rate buckets: install 10/hour, publish 5/hour per channel (`IRateLimiterPartitionStore`).
- `GET .../bundles/installed/{id}/blast-radius` feeds the destructive uninstall confirm (`[DestructiveAction(HasCountedBlastRadius = true)]`).
- Open: surfacing first-party bundles (`LuckyFeatherBundle`) in the browse UI is not built. The `AddMarketplace()` DI module and a dedicated `InstalledBundleRepository` stay deferred (DI is convention-bound).

## monetization-billing

**RESTRICTED:** `saas` mode is paid hosting reserved to NoMercy Labs. Self-host is free and unlimited.

Built (git grep 2026-12-13): `Application/Contracts/Billing/` (`ISubscriptionService`, `IInviteCodeService`, `IEntitlementGrantService`, `IStripeGateway`, `IUsageMeteringService`, `IResourceQuotaService`, `LimitedResourceRegistry`), `Domain/Billing/Entities/` (including `FoundersBadge`, `TenantLimitOverride`), `Infrastructure/Billing/`, controllers `BillingController`, `AdminBillingController`, `InvitesController`.

### Decisions

- Hosted is paid-only. There is no free hosted tier. Cloud plans are `base` ($3.99), `pro` ($7.99), `premium` ($14.99); seeded as cents (399/799/1499). The `free` row is `PriceCents=0`, `IsPublic=false`, a self-host marker only. Prices are data, tunable.
- Limits sit on real cost drivers (sandbox time, asset hosting, retention, queue sizes). The paywall gates scale, convenience and support, never core capability. AI is never a selling point. Launch is invite-only with a founders badge.
- `BillingTier`, `TierLimit`, `InviteCode`, `PricedUnit` are global. `Subscription`, `Invoice`, `EntitlementGrant`, `TenantLimitOverride` are tenant-owned. `FoundersBadge` is tenant-scoped and never soft-deleted.
- Money is integer cents. Reuse error codes `BILLING_LIMIT`, `FEATURE_DISABLED`, `QUOTA_EXCEEDED`, `RATE_LIMITED`. Extend `IFeatureGateService`; do not fork it.
- Stripe is a thin hand-rolled `IStripeGateway` over `HttpClient`. The Stripe.net SDK is not adopted. The impl stays swappable behind the interface.
- Billing tier keys are `free|base|pro|premium`. Do not reuse the legacy viewer-flavored `SubscriptionTier` enum. Legacy `ChannelSubscription` is retired by S-RETIRE-LEGACY (not checked this round).
- Limits follow the `LimitedResourceRegistry` model (see scaling-qos).

## analytics

Built (git grep 2026-12-13): `Application/Contracts/Analytics/` (`IViewerAnalyticsService`, `IPlatformAnalyticsService`), `Domain/Analytics/Entities/` (`ChannelAnalyticsDaily`, `ChannelChatterDay`, ...), controllers `AnalyticsController`, `PlatformAnalyticsController`. Entities, DTOs and routes live there. Other Domain M names from the old spec (for example `WatchSession`) were not re-checked individually.

### Decisions

- Analytics owns the Domain M read models only. Moderation heat and trust (J.4, J.5, `TrustScoreCalculator`) stay in moderation. Usage metering (N.5) stays in billing. Leaderboards (L.*) stay in economy.
- Watch sessions are derived from demonstrated activity inside live windows. No presence stream. `PresenceConfirmed` needs at least 2 activity events at least 60 s apart. Deterministic and replay-stable.
- Daily rollups bucket by channel-local date and upsert idempotently.
- Pure read side: zero new domain events. Live updates push through `DashboardHub`.
- Platform (cross-channel) analytics is SaaS-only. `PlatformAnalyticsService` returns `FEATURE_DISABLED` off SaaS.
- Storage is permanent. Erasure is manual only. M.1 is the anonymization anchor. M.8 is PII-free.

## stream-admin

Three areas: stream tools, the platform admin console (Plane-C IAM), and IPC developer mode.

### Stream tools (not built)

`git grep -E -w 'IStreamToolsService|StreamPreset|ScheduledStreamChange|SetStreamMetadataAction|set_stream_metadata' -- server/src` returned no match on 2026-12-13. Design stays open:

- Title, game and tag edits with an Editor floor (on Twitch, Editors edit stream info; Moderators only moderate).
- Per-game presets and scheduled mid-stream changes. Deleting a preset referenced by a pending schedule is refused (`VALIDATION_FAILED`); cancel the schedule first.
- Pipeline action `set_stream_metadata` (title with `{variable}` substitution, game resolved through Helix search). Open.
- CCL, language and branded content each get their own action key (`channel:ccl:write`, `channel:language:write`, `channel:brandedcontent:write`). Not seeded; seed a key with its route.
- Extensions config (Helix `/users/extensions`, scope `user:edit:broadcast`) is low priority, gated by `channel:extensions:write` (not seeded; seed it with its route).
- Whispers belong to chat/messaging, not here. Guest Star, Charity and Goals are ingest-only through EventSub (no Helix write endpoints). Re-verify the live Twitch docs before acting on any of these.

### Platform admin console

Built: `PlatformAdminController`, `IPlatformAdminService`, `IAdminSupportService`, `IImpersonationSessionService`. See the platform-admin and admin-console-map sections above. Default-deny, every cross-tenant act audited.

### IPC developer mode (built)

Code: `Application/Services/IIpcDevModeService.cs`, `Api/Controllers/V1/IpcDevModeController.cs` (`api/v1/system/ipc`, policy `system:ipc:manage`), `IpcDevModeListenerService`.

- Off by default. Key-gated. Local socket only, never TCP (Windows named pipe `nomnomzbot-ipc`; POSIX Unix socket `ipc.sock` under `SelfHostDataPaths.BaseDirectory`). Refuses on SaaS (two guards).
- Keys are `nnzb_ipc_` plus 64 hex, stored as SHA-256 only. Plaintext is shown once. Auth uses constant-time compare.
- Wire: newline-delimited JSON. First frame carries the key. Then `ping` and `status` only. Limits: 4 connections (`BUSY`), 64 KB frames (`FRAME_TOO_LARGE`), 5-minute idle close.
