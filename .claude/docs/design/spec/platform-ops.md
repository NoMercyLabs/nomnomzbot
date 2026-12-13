# Platform operations: admin, deployment, rollout, scaling, backend structure, marketplace, billing, analytics, stream admin

## platform-admin

**Sources (authoritative):** `roles-permissions.md` (Plane C — platform IAM, `IamAuditLog` O.9, `IPlatformIamService.AuthorizePlatformAsync`, §5 cell format); `PRODUCT-ALIGNMENT.md` (D-series decisions, `saas` restricted-option marker); the live tree — `AdminController`, `PlatformAdminController`, `PlatformIamController`, `AdminBillingController`, `FeatureFlagAdminController`, `PlatformAnalyticsController`, `AdminSpamDefenseController`, `PlatformContentController` and the four `*DefaultsAdminController`s; the platform-content seeders (`DefaultCommandsSeeder`, `FirstPartyWidgetCatalogueSeeder`, `RaidFlowSeeder`, `RaidStartFlowSeeder`, `RaidCommitFlowSeeder`, `EventResponseDefaultsSeeder`, `TtsVoiceSeeder`, `BillingTierSeeder`, `IamCatalogSeeder`, `ActionDefinitionSeeder`, `PronounSeeder`, `ConfigSeeder`, and the rest) in `NomNomzBot.Infrastructure/Content/*`; the existing tenant-scoped entities `Command` (`Domain/Commands/Entities/Command.cs`), `Widget` + `WidgetVersion` (`Domain/Widgets/Entities/Widget.cs` — already carries the `GalleryItemId`/`InstalledSourceRevision` staleness pattern this spec generalizes), `CodeScript` + `CodeScriptVersion` (`Domain/CustomCode/Entities/*`, append-only version rows), `Pipeline` (`Domain/Commands/Entities/Pipeline.cs`).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/...")]`; surrogate PK `guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; explicit types (never `var`); PolyForm Noncommercial header on every source file.

**`saas` mode marker:** this whole subsystem is a **platform-employee surface** — it exists only where a Plane-C IAM principal exists at all, which is the `saas` deployment profile. `saas` mode is **RESTRICTED**: you may not earn money with NomNomzBot (no selling it, no paid hosting or paid service built on it), and that right is reserved to NoMercy Labs; a self-hosted operator never sees this plane (their own channel's content editors — `CommandsController`, `WidgetsController`, `PipelinesController`, `CodeScriptsController` — are the entire authoring surface they get, and platform content on `self_host_*` is simply what the seeders wrote once, unmanaged, exactly as today). Every screen and route in this spec carries this marker; none of it is built or exposed on a self-host profile.

---

### 1. Problem

Every piece of platform-shipped content — system commands, first-party widgets, system pipelines (raid flow), default event responses, TTS voices, billing tiers — is written **once**, by a C# seeder, into every tenant's own rows at onboarding time. There is no controller, no service, no dashboard screen that lets a platform operator **change** that content after the fact. The seeder principle that keeps this safe today (`seeders-adopt-empty-stubs`: adopt an empty stub, never overwrite built content, never match on name alone) is exactly why nothing can reach the 400 tenants who already have a copy — the seeder only ever runs once per tenant, at creation.

Two questions have to be settled before any of that surface is built. §2 settles them.

---

### 2. Decisions

#### 2.1 Propagation — what happens to a tenant who renamed / edited / deleted their copy

**Decision: per-edit publish mode, chosen by the owner, blast radius shown before commit — never automatic, never silent.**

An owner editing a platform content definition creates a new **draft version** (§3.2) first — nothing tenant-facing changes yet. Publishing that version to tenants is a separate, explicit step that names one of three modes:

| Mode | What it touches | When to use it |
|---|---|---|
| `publish_as_new` | Nothing. Creates a new installable definition; existing tenant rows are completely untouched. | The new content is different enough it shouldn't retroactively change what tenants already have (a new built-in, a redesigned widget). Zero blast radius by construction. |
| `update_in_place_where_untouched` | Only tenant rows whose current content hash still equals the tenant's `PlatformSourceHash` (§3.3) — i.e. the tenant never edited their copy. | The common "I fixed a bug in the shipped default" case. A tenant who customized their copy keeps their customization; a tenant who never touched it gets the fix. This is the seeder principle's "adopt an empty stub" rule applied to an update instead of a create. |
| `force` | Every installed tenant row, regardless of local edits — local edits are overwritten. | Security fix, ToS-driven content change, or a broken default causing active harm. Gated by its own Critical-tier action key (§4), separate from `content:publish`, because it is the one mode capable of destroying tenant work. |

Before any of the three modes commits, `POST …/publish-preview` (§4) runs the **exact same selection query** the publish will use and returns the affected tenant count, a sample of affected tenant names, and — for `update_in_place_where_untouched` and `force` — the count of tenants who **would be skipped or overwritten** because they edited their copy. The UI renders this number before the confirm button is enabled (the standing rule: consequences must be visible before a save commits — the same pattern `pipeline-tree-and-editor.md` "Save-time blast radius" already uses for trigger-changing pipeline saves). No mode ever runs from a blind "Publish" button.

**Why the alternatives lose:**
- **Seeder-principle-only, no propagation path at all** (the status quo) loses because it makes "the owner fixed a broken default and wants it to reach people" structurally impossible — the only way to reach an existing tenant today is a one-by-one manual dashboard edit, which does not scale to hundreds of tenants and is the exact gap this slice exists to close.
- **Always overwrite (force-only)** loses because it silently destroys every tenant customization on every publish — it violates `consequences-must-be-visible` (nothing is shown before the blast lands) and the opt-in/default-deny house rule (a tenant never opted into having their edits clobbered).
- **Match tenant rows by name to decide "untouched"** loses because it is exactly the footgun `seeders-adopt-empty-stubs` already exists to prevent: a tenant who independently named their own custom command `!sr` would get silently overwritten by an update to the platform `!sr`. Untouched-ness is decided by **content hash**, never by name.

#### 2.2 Seed vs template vs live — what a platform content row actually is

**Decision: platform content is an immutable, versioned template. A tenant installs a snapshot of a version; it is never a live pointer to a shared row.**

Concretely: a `PlatformContentDefinition` (one per shipped command/widget/pipeline/script, keyed by kind + natural key) owns an append-only sequence of `PlatformContentVersion` rows (§3.1–3.2) — the same append-only-version shape already used by `WidgetVersion` and `CodeScriptVersion`. A tenant's own `Command` / `Widget` / `Pipeline` / `CodeScript` row carries a nullable `PlatformSourceDefinitionId` + `PlatformSourceVersion` + `PlatformSourceHash` (§3.3), generalizing the `Widget.GalleryItemId` / `InstalledSourceRevision` pattern that already exists for gallery-installed widgets to all four content kinds. Installing (seeding, or a later `publish_as_new`) copies the version's payload into the tenant's row and stamps the provenance fields; it does not create a foreign-key dependency the tenant's row can't survive without.

An owner edit is therefore **a new immutable version plus a fan-out job** (§3.4) that walks tenant rows per the chosen publish mode and re-copies the payload — never a schema migration, never a live cross-tenant read.

**Why the other two lose:**
- **A row the seeder writes (current state)** loses because a plain seed has no version history, no revision number, and no way to tell "this tenant's copy is stale" from "this tenant edited it on purpose" — which is precisely why `WidgetGalleryItem` already had to grow `SourceRevision` on top of its seeder to represent this same problem for one content kind. Generalizing that field (as `PlatformSourceVersion`/`PlatformSourceHash`) rather than re-inventing a fourth ad hoc staleness marker is the smaller, already-validated change.
- **A live reference tenants point at** loses on three counts: (a) it removes per-tenant edit independence outright — a tenant could no longer rename or customize their copy while it's still "the platform command", because there would be nothing tenant-owned to edit; (b) a live pointer means a platform edit changes 400 tenants' *live* behavior the instant it saves, with no preview and no opt-out — a direct violation of `consequences-must-be-visible` and opt-in/default-deny; (c) every tenant-scoped read in this codebase runs through a global EF query filter scoped to one tenant (`ITenantScoped.BroadcasterId`) — a row genuinely shared and live-read across tenants breaks that isolation model everywhere else it's assumed (unique-index scoping, soft-delete filters, audit attribution), for a benefit (no copy step) that a versioned template gets for free via `publish_as_new`.

---

### 3. Entity shapes

All new entities live in `NomNomzBot.Domain/PlatformContent/Entities/` (new domain folder — platform-scoped content authoring is its own responsibility, distinct from the tenant-scoped `Commands`/`Widgets`/`CustomCode` folders it feeds). None are `ITenantScoped` — they are platform-global by design (§2.2).

#### 3.1 `PlatformContentDefinition`

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | `Guid.CreateVersion7()` |
| `Kind` | `string` | `command` \| `widget` \| `pipeline` \| `code_script` \| `event_response` \| `timer` \| `reward` \| `pick_list` (the closed set `PlatformContentKinds`; the last four install through `IPlatformTemplateInstaller`) |
| `Key` | `string` | Natural key within `Kind` (e.g. `sr`, `raid-flow`, `now-playing-widget`); unique per `Kind` |
| `DisplayName` | `string` | |
| `Description` | `string?` | |
| `CurrentVersionId` | `Guid?` | Points at the latest **published** `PlatformContentVersion`; null until first publish |
| `LatestDraftVersionId` | `Guid?` | Points at the newest version regardless of publish state (may equal `CurrentVersionId`) |
| `CreatedAt` | `DateTime` | |
| `CreatedByPrincipalId` | `Guid` | FK `IamPrincipal` |
| `RetiredAt` | `DateTime?` | Soft-retire: stops future installs; never touches already-installed tenant copies (mirrors the "never overwrite built content" seeder principle applied to removal) |

#### 3.2 `PlatformContentVersion` (append-only, immutable once published)

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | `Guid.CreateVersion7()` |
| `DefinitionId` | `Guid` | FK `PlatformContentDefinition` |
| `Version` | `int` | Monotonic per definition, starting at 1 |
| `ContentHash` | `string` | SHA-256 of the canonicalized `PayloadJson` — the value compared against a tenant's `PlatformSourceHash` to decide "untouched" (§2.1) |
| `PayloadJson` | `string` | Kind-shaped: command → `{templateResponse, templateResponses, matchMode, tier, …}`; widget → `{framework, vueSource, manifest}` (the widget re-arch's Vue SPA source + config, `widget-rearchitecture-true-vue`); pipeline → the pipeline tree document (`pipeline-tree-and-editor.md` shape); code script → the multi-file `path → content` map (`CodeScriptVersion.FilesJson` shape) |
| `RenderGalleryRefs` | `List<string>?` | Widget kind only — asset ids of the captured render-gallery screenshots for this version (`widget-render-gallery-capture`: every render re-shot after a change) |
| `PublishNote` | `string?` | Free-text changelog entry, required when `Mode = force` |
| `DraftedAt` | `DateTime` | |
| `DraftedByPrincipalId` | `Guid` | FK `IamPrincipal` |
| `PublishedAt` | `DateTime?` | Null while still a draft |
| `PublishedByPrincipalId` | `Guid?` | |

#### 3.3 Tenant-side provenance (`IPlatformSourced`)

Four nullable fields on every tenant-scoped entity that can be installed from platform content — generalizing the existing `Widget.GalleryItemId`/`InstalledSourceRevision` pair. Two groups carry them:

- **Implement the `IPlatformSourced` interface** (`Domain/PlatformContent/IPlatformSourced.cs`): `EventResponse`, `Timer`, `PickList`, `Reward`.
- **Carry the same four properties directly, without the interface:** `ChannelBuiltinCommand` (the per-channel row behind a built-in command — the `command` kind installs here, not into `Command`), `Widget`, `Pipeline`, `CodeScript`.

The four fields:

| Field | Type | Notes |
|---|---|---|
| `PlatformSourceDefinitionId` | `Guid?` | Which `PlatformContentDefinition` this row was installed from; null for a fully tenant-authored row |
| `PlatformSourceVersion` | `int?` | The `PlatformContentVersion.Version` installed |
| `PlatformSourceHash` | `string?` | The `ContentHash` at install/last-sync time — compared against the tenant row's live content hash to decide "untouched" for `update_in_place_where_untouched` |
| `PlatformSourceSyncedAt` | `DateTime?` | When the row last received a platform-originated update |

#### 3.4 `PlatformContentPublishJob` (append-only, one row per publish attempt)

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | `Guid.CreateVersion7()` |
| `DefinitionId` | `Guid` | |
| `FromVersion` | `int?` | Null for a first publish |
| `ToVersion` | `int` | |
| `Mode` | `string` | `publish_as_new` \| `update_in_place_where_untouched` \| `force` |
| `RequestedByPrincipalId` | `Guid` | |
| `RequestedAt` | `DateTime` | |
| `PreviewAffectedCount` | `int` | From the `publish-preview` call this publish was confirmed against |
| `PreviewSkippedCount` | `int` | Tenants skipped because their copy was edited (modes 2–3 only) |
| `ConfirmedAffectedCount` | `int?` | Actual count once the fan-out completes — compared against `PreviewAffectedCount` as a drift check |
| `Status` | `string` | `running` \| `completed` \| `failed` |
| `CompletedAt` | `DateTime?` | |
| `FailureReason` | `string?` | |

---

### 4. §5 — Controller endpoints

One new controller. `[ApiVersion("1.0")]`, inherits `BaseController`, `[Authorize]`, returns `StatusResponseDto<T>`/`PaginatedResponse<T>` via `ResultResponse(...)`. Not a channel route — no tenant resolution, matching the existing `PlatformIamController`/`PlatformAnalyticsController` convention (`platform/…` prefix reserved for Plane-C surfaces).

#### `PlatformContentController` — `[Route("api/v{version:apiVersion}/platform/content")]`

`[Authorize]` + Plane-C policy per action (policy name = IAM permission key verbatim, `PlatformIamAuthorizationHandler`, always audited — §5). `saas`-only (§0 marker).

| Verb | Path | Request | Response | Plane · IAM permission key |
|---|---|---|---|---|
| GET | `/definitions` | `?kind=` | `StatusResponseDto<PaginatedResponse<PlatformContentDefinitionDto>>` | platform · `content:read` |
| GET | `/definitions/{id:guid}` | — | `StatusResponseDto<PlatformContentDefinitionDetailDto>` (incl. version history) | platform · `content:read` |
| POST | `/definitions` | `CreateContentDefinitionRequest(Kind, Key, DisplayName, Description?, PayloadJson)` | `StatusResponseDto<PlatformContentDefinitionDto>` (version 1, unpublished draft) | platform · `content:author` |
| POST | `/definitions/{id:guid}/versions` | `DraftContentVersionRequest(PayloadJson, RenderGalleryRefs?)` | `StatusResponseDto<PlatformContentVersionDto>` (new draft, not yet published) | platform · `content:author` |
| GET | `/definitions/{id:guid}/versions/{versionId:guid}` | — | `StatusResponseDto<PlatformContentVersionDto>` | platform · `content:read` |
| POST | `/definitions/{id:guid}/versions/{versionId:guid}/publish-preview` | `PublishPreviewRequest(Mode)` | `StatusResponseDto<PublishPreviewDto>` (`AffectedCount`, `SkippedCount`, `SampleTenantNames`) | platform · `content:author` |
| POST | `/definitions/{id:guid}/versions/{versionId:guid}/publish` | `PublishContentRequest(Mode, PublishNote?, ConfirmedPreviewAffectedCount)` | `StatusResponseDto<PlatformContentPublishJobDto>` | platform · `content:publish` (Critical: reaches every installed tenant; `force` additionally requires `content:publish:force`) |
| GET | `/publish-jobs/{id:guid}` | — | `StatusResponseDto<PlatformContentPublishJobDto>` | platform · `content:read` |
| DELETE | `/definitions/{id:guid}` | — | `StatusResponseDto<object>` (sets `RetiredAt`; never touches installed tenant copies) | platform · `content:author` |
| GET | `/event-response-types` | — | `StatusResponseDto<IReadOnlyList<EventResponsePresetDto>>` (the channel event catalogue the `event_response` template form picks its event from) | platform · `content:read` |

`PublishContentRequest.ConfirmedPreviewAffectedCount` must byte-match the count the immediately-prior `publish-preview` call returned — a changed count (a tenant onboarded or edited their copy in between) fails closed with `PREVIEW_STALE`, forcing a fresh preview. This is the mechanical enforcement of "blast radius shown before commit," not just a UI convention.

`content:read`, `content:author`, `content:publish` and `content:publish:force` are **Plane-C IAM permission keys** (`IamPermissionKeys`, seeded by `IamCatalogSeeder` in the `IamCategory.Content` bucket) — **not** Gate-2 `ActionDefinition` rows. Each is the `[Authorize(Policy = ...)]` policy name verbatim. `content:publish:force` is distinct from `content:publish` per the guardrail in §2.1.

---

### 5. Audit contract

Every `PlatformContentController` write action, and every publish job's execution, appends a row to `IamAuditLog` (roles-permissions.md schema O.9) — the same append-only Plane-C audit table every other cross-tenant platform action already writes to. Two fields are **added** to `IamAuditLog` in this slice (schema is not locked; extend in place, `no-backwards-compat-build-right`):

| New field | Type | Notes |
|---|---|---|
| `AffectedTenantCount` | `int?` | Set on `content:publish` rows to the job's `ConfirmedAffectedCount`; null for non-fan-out actions |
| `PublishJobId` | `Guid?` | FK `PlatformContentPublishJob`; null for non-publish actions |

Populated per existing `IamAuditLog` columns: `Permission` = the action key exercised (`content:author`, `content:publish`, `content:publish:force`); `TargetResource` = `{Kind}:{Key}@v{Version}` (e.g. `command:sr@v3`); `TargetBroadcasterId` stays null for a fan-out (it targets many tenants, not one — `AffectedTenantCount` carries that instead); `Justification` is **required** (not merely accepted) on every `content:publish` call with `Mode = force`, mirroring the existing `BreakGlass` justification requirement; `Outcome` records success/failure/partial (a `force` publish that fails mid-fan-out is `Outcome = Partial` with `PlatformContentPublishJob.Status = failed` carrying the detail). No content-authoring or publish action is exempt from this table — the same "universal Gate-2 coverage is a hard invariant" rule that governs every other tenant-scoped controller in `roles-permissions.md` §0 applies here to Plane-C coverage.

---

### 6. Platform defaults admin & per-channel reset

Platform content (§2–§5) is *installable content*. Platform **defaults** are the other half: the runtime-editable
values every channel follows until it chooses for itself. Both live in the platform admin plane; both are `saas`-only
(§0 marker).

#### 6.1 Platform defaults admin (Plane-C · `platform:defaults:manage`)

Four controllers, each `[PlatformPlane]` + `[Authorize(Policy = IamPermissionKeys.PlatformDefaultsManage)]`, each
following the same shape: **read** the current defaults, **preview** the counted blast radius of a change, then
**write**. Nothing is saved from a blind button — the preview names how many channels a change moves.

| Family | Route prefix | Read | Preview | Write |
|---|---|---|---|---|
| Action permission floors | `api/v1/admin/platform-defaults/actions` | `GET` | `GET {actionKey}/blast-radius` | `PUT {actionKey}` (null level clears) |
| Event responses | `api/v1/admin/platform-defaults/event-responses` | `GET` | `POST {eventType}/blast-radius` | `PUT {eventType}` |
| Built-in command replies | `api/v1/admin/platform-defaults/builtin-replies` | `GET` | `POST {builtinKey}/{slot}/blast-radius` | `PUT {builtinKey}/{slot}` |
| TTS voice | `api/v1/admin/platform-defaults/tts-voice` | `GET` (+ `GET candidates`) | `POST blast-radius` | `PUT` |

#### 6.2 Per-channel reset to the platform default

A channel owner can put **one** row back on the platform default. Every reset shows what it replaces first.

- **`IPlatformDefaultRestoreService`** (`PlatformDefaultRestoreService`) — for platform-sourced rows. `PreviewAsync` lists
  every part of the row that differs from the definition's current published version (`PlatformDefaultPreviewDto`:
  `InstalledVersion`, `DefaultVersion`, `IsEdited`, `Changes[]`); `RestoreAsync` writes the default and returns the fresh
  preview (empty `Changes` on success). A row the channel authored itself fails `NOT_PLATFORM_CONTENT`. Supported kinds:
  `pipeline` and `timer`. Routes: `GET channels/{channelId}/pipelines/{id}/platform-default` and
  `POST channels/{channelId}/pipelines/{id}/platform-default/restore`; the same pair under `channels/{channelId}/timers/{id}/`.
- **Family-specific resets** (not routed through the restore service): `POST channels/{channelId}/event-responses/{eventType}/reset`,
  `POST channels/{channelId}/commands/{commandName}/reset-to-preset`, `POST channels/{channelId}/economy/games/{gameType}/reset`,
  `POST channels/{channelId}/tts/config/reset`.

#### 6.3 The admin plane's tabs

The admin screen groups its destinations by **the question an operator is asking**, not by controller — five groups
(`AdminTabGroup`), each holding `AdminTab` entries:

| Group | Tabs (`AdminTab`) |
|---|---|
| **Activity** — what is it doing now | `Overview`, `EventSubHealth`, `WebhookDeliveries`, `ScheduledJobs`, `TenantUsage`, `ErrorBudget`, `EventReplay`, `Audit` |
| **People** — who is on the platform | `Channels`, `Users`, `Tenants`, `Support` |
| **Billing** — money | `Billing` |
| **Safety** | `SpamDefaults`, `TrustSafety`, `DataRequests` |
| **Configuration** — how it is set up | `System`, `FeatureFlags`, `Providers`, `Content`, `Iam`, `PlatformBot`, `PlatformDefaults` |

`Support`, `TrustSafety`, `DataRequests`, `PlatformBot` and `PlatformDefaults` appear only when the build wired a client for
them. `Content` hosts the authoring surface for §4 (one authoring form per `Kind`); `PlatformDefaults` hosts §6.1, one
segment per family.

---

### 7. Open dependencies (not blockers — named so the building slices don't re-derive them)

- `content:*` are IAM permission keys and must stay in `IamPermissionKeys` + `IamCatalogSeeder` (a policy whose key is absent from the seeded IAM catalogue is a seed bug).
- `IamAuditLog`'s two new columns (§5) require a migration in **both** migration assemblies (SQLite + Postgres) per `two-migration-assemblies-always-both`.
- The tenant-entity provenance fields (§3.3) require the same dual migration, plus a one-time backfill pass that stamps existing tenant rows created by the current seeders with `PlatformSourceDefinitionId`/`Version`/`Hash` computed retroactively from the seeder's own known payload — otherwise every pre-existing tenant row reads as tenant-authored (`PlatformSourceDefinitionId = null`) and is silently excluded from every future `update_in_place_where_untouched` publish. This backfill is the exit condition for "existing tenants are reachable."

## admin-console-map

Date: 2026-10-30. Author: Arc (researcher worker). Status: scope approved by Stoney on 2026-10-30; page layouts are still proposals.

Stoney's answers (AskUserQuestion, 2026-10-30), which settle section 6:
- G1: "New admin read" (one admin endpoint per channel with sections; support sessions do not pass the channel checks).
- Reasons, verbatim: "Access logs facing the user are only needed when they grant me the ability to act in their name, read only insights should not require this". So read-only admin reads ask for no reason; act-as keeps its reason.
- Channels and Tenants: "Merge".
- Scope: "Yes, build it", in the order of section 5.

Stoney's correction, 2026-10-30, verbatim (it overrides "Channels and Tenants: Merge" above and every "Channel list" row below):
- "one correction that needs to be made is that users and channels are one and the same entiry, just with different data type access on twitch's side. tenants are people who are actually part of the system so this needs to be corrected in the admin pannels"
- "so people that are viewers on multiple platforms (and link their twitch and youtube together) are also tennants but without the full onboarding as a streamer"

What this means for the admin panel (Arc's decision, from the code facts below):
- A **tenant** is a person who joined the system: a streamer (full onboarding, owns a `Channel` row) or a viewer who signed in, for example to link Twitch and YouTube (a `User` with an `AuthSession`, no `Channel`). Today `admin/users` already selects exactly this set (`AdminService.cs:189-197`); `admin/tenants` selects only `Channel` rows (`PlatformAdminService.cs:69`), so it misses the linked viewer.
- A user and their channel are one row in the panel, never two lists. The Channels page and the Users page become one **Tenants** list. Each row shows the person, their linked platforms, and, for a streamer, the channel state (live, status, tier, onboarded).
- The console opens per tenant. Channel tabs (runs, TTS, billing, limits, people, data) show only for a streamer; a linked viewer's console shows identities, sessions and their data.
- A person who only chats is not a tenant. The Support person search keeps finding them.
- Scope is the admin panel. The `User` and `Channel` tables stay as they are.

Stoney, 2026-10-30, verbatim: "i tried to debug anda_six's issues myself but i have no tools for this like i asked for. impersonation does nothing on the new ui. i need highly detailed and informative and feature rich tools in the admin pannel".
Stoney, 2026-10-30, verbatim, on three layouts for one channel page: "Too short sighted view of the scope".

Arc's reading: the admin panel is the operator's console for the whole platform. It is not one page. Stoney must confirm.

Act as (S-ADMIN-ACT-AS) is out of scope here. Other pages only link to it.

---

### 1. Counts (read from the files this run)

#### Dashboard

| What | Count | Source |
|---|---|---|
| Admin route records | 23 of 23 | `dashboard/src/views/dashboard/admin/route.ts` |
| Admin `*View.vue` pages | 23 | same folder |
| Admin components (`components/*.vue`) | 38 | same folder |
| Admin nav entries | 23 of 23 routes | `dashboard/src/layouts/dashboard/adminNavigation.ts:47-87` |
| Nav groups | 5 (activity, people, billing, safety, configuration) | same file |
| Admin routes with a path parameter (a deep link to one channel, person, run) | 0 of 23 | `route.ts` (every path is flat, for example `admin/channels`) |

The only deep link today is a query string: `/admin/tenants?tenant=<id>` (seen in a test path).

#### Server API (`server/openapi/v1.json`)

| What | Count |
|---|---|
| All operations | 955 |
| Operations under `/admin/` | 94 (49 GET) |
| Operations under `channels/` | 600 (264 GET) |
| Non-admin GET reads an operator needs (keyword filter: runs, events, logs, usage, limits, status, scopes, integrations, deliveries, moderation, TTS, bot, billing) | 164 |
| Admin endpoints the Vue code calls | 91 of 94, from the S-ADMIN-DIAGNOSE plan entry. Not re-counted: the client builds paths from segments, so a literal grep cannot count it. |

#### Database (`server/src/NomNomzBot.Application/Abstractions/Persistence/IApplicationDbContext.cs`)

| What | Count |
|---|---|
| DbSets | 194 |
| DbSets that hold operational data (runs, jobs, events, deliveries, connections, tokens, usage, audit, safety ops, flags) | 63 of 194 (list in section 1.2) |

#### 1.1 Key facts behind the map

1. **An admin cannot read a channel's data without acting as someone.** Per-channel reads use `[RequireAction(...)]`. `ActionAuthorizationHandler.cs` checks the user's role in the current channel only. `ActionAuthorizationService.cs` has no platform-admin or support-session path (grep for `Grant|Support|IsAdmin|Platform|Iam` finds only permit grants). This is the root cause of "no tools".
2. **The error budget counts webhook deliveries only.** `AdminService.GetErrorBudgetAsync` (`AdminService.cs:774-856`) reads `OutboundWebhookDeliveries`. Failed pipeline runs, Discord posts, TTS and chat sends are not in it.
3. **Server exceptions are not stored.** Serilog writes to the console and to a rolling file, 30 days (`Program.cs:104-118`). No table holds errors.
4. **A run row has no link to the event that started it.** `PipelineExecution` has `TriggerKind`, `TriggeredByUserId`, `Status`, `DurationMs`, `HostCallCount`, `ErrorMessage`, `StepLogsJson`. It has no `CorrelationId` or event id.
5. **The journal has correlation data, but the API hides it.** `EventJournal` has `CorrelationId`, `CausationId`, `Payload`, `ImpersonationSessionId`. The `EventJournalEntry` DTO has none of these.
6. **Step logs are thin.** `PipelineExecutionStepLog` = `stepIndex, actionType, succeeded, durationMs, errorMessage`. No host-call breakdown, no variables, no limit key.
7. **The failure reason is free text.** "Execution exceeded its time budget." (plan entry S-SCRIPT-TTS-WAIT) is only a string. No field says which limit was hit.
8. **TTS usage has no timing.** `TtsUsageRecord` has `CharacterCount, Provider, VoiceId, OccurredAt`. No synthesis duration. The anda_six failure (7-15 s per clip, plan S-SCRIPT-TTS-WAIT) cannot be seen from data.
9. **The admin "events" feed is a toy.** `AdminController.GetEvents` (`AdminController.cs:330-362`) returns the last 20 `ChannelEvents`, guesses a color from the type name, and shows only HH:mm.
10. **The person desk already queries the journal across channels.** `AdminSupportService.GetPersonHistoryAsync` (`AdminSupportService.cs:292-345`) calls the event journal with `ActorUserId` and a justification. This is the pattern to reuse: audited, justified, cross-tenant reads.
11. **The admin has a live channel.** `AdminHub` (`Hubs/AdminHub.cs`) plus 8+ broadcast handlers (audit, billing, data requests, error budget, event replay, access, status). A live tail can ride on it.
12. **Two pages list channels.** Channels (`admin/channels`, `AdminChannel` DTO) and Tenants (`admin/tenants`, `AdminTenant` DTO) overlap.

#### 1.2 Operational DbSets (63) and who can read them today

"Admin" = a cross-tenant admin endpoint exists. "Channel" = only a per-channel endpoint exists (blocked for admins, see fact 1). "None" = no read endpoint found. "Not checked" = not traced this run.

| Family | DbSets | Read today |
|---|---|---|
| Runs (4) | PipelineExecutions | Channel (`channels/{id}/pipeline-executions`, `/{id}`) |
| | PipelineRunStates (suspended runs) | None found |
| | CommandUsages, CommandCooldownStates | Not checked |
| Jobs and queues (6) | ScheduledPipelineTasks | Admin (`admin/jobs`, retry) |
| | AlertQueueEntries | Channel (`event-responses/alert-queue`) |
| | TtsApprovalQueueEntries | Channel (`tts/queue`) |
| | ModerationQueueItems | Channel (`moderation/automod/queue`) |
| | PlatformContentPublishJobs | Admin (`platform/content/publish-jobs/{id}`) |
| | MediaShareRequests | Not checked |
| Events (6) | EventJournals | Channel (`event-store/channels/{id}/journal`); admin only per person and in replay preview |
| | ChannelEvents | Admin (`admin/events`, last 20) |
| | ProjectionCheckpoints | None (projection names only, `admin/eventstore/projections`) |
| | TenantSequences, IdempotencyKeys, EventSubjectKeys | None |
| Deliveries (3) | OutboundWebhookDeliveries | Admin (`admin/webhooks/deliveries`, replay, error budget) |
| | DiscordNotificationDispatches | Channel (`discord/connections/{id}/dispatch-log`) |
| | ChatMessages | Channel (`chat/messages`); bot sends as a filter: not checked |
| Platform links (7) | EventSubSubscriptions | Admin (`admin/eventsub/health`) and channel |
| | EventSubConduits, EventSubConduitShards | None |
| | PlatformConnections | Admin per person (support desk) |
| | ChannelMissingScopes | Caller's own channel only (`twitch/diagnostics/missing-scopes`, no channel id) |
| | ChannelBotAuthorizations, BotAccounts | Channel (`bot/status`); admin for the shared bot (`admin/platform-bot`) |
| Integrations and tokens (11) | IntegrationConnections, IntegrationTokens | Channel (`integrations/status`: `needsReauth`, `decryptFailed`) |
| | DiscordGuildConnections, ObsConnections, VtsConnections | Channel |
| | AutomationApiTokens, InboundWebhookEndpoints, OutboundWebhookEndpoints | Channel |
| | SupporterConnections | Caller only (`supporters/connections`) |
| | CryptoKeys, KeyUsageBindings | None (rotation action only) |
| Sessions (3) | AuthSessions, RefreshTokens, IpcDevModeKeys | None for admins (`system/ipc/keys` is local) |
| Usage and billing (7) | UsageRecords, TtsUsageRecords | Admin (`admin/usage`, latest period only) and channel (`billing/usage`) |
| | TenantLimitOverrides | Admin |
| | TierLimits, EntitlementGrants, Subscriptions, Invoices | Admin (billing pages) |
| Audit and privacy (6) | IamAuditLogs | Admin (`admin/audit`) |
| | ErasureRequests | Admin (data requests page) |
| | ComplianceAuditLogs, DeletionAuditLogs | None found |
| | SecurityNotices | Not checked |
| | ConsentRecords | Caller only (`gdpr/consents`) |
| Safety operations (7) | SpamDetections, NetworkBlocks | Admin (trust and safety) |
| | SpamCampaigns, MassBanBatches, NetworkNukeBatches, RaidAssessments, ModerationHistoryEntries | Channel, or admin per person |
| Flags (2) | FeatureFlags, FeatureFlagOverrides | Admin |
| Streams (1) | Streams | Channel (`analytics/streams`) |

---

### 2. Benchmark: six real operator consoles

Each row names only what I read on the cited page this run.

| # | Product | Source URL (fetched 2026-10-30) | Operator tools that matter for a multi-tenant bot platform |
|---|---|---|---|
| 1 | Stripe Workbench | https://docs.stripe.com/workbench/overview | Overview with "Recent errors". Errors tab groups errors by type, with "Occurrences", path, source, and linked logs. Logs tab filters by date, status, method, endpoint, IP, source, **account the request applied to**, version, error code, error type. Events tab filters by date, delivery status, type with wildcards (`customer.*`), resource; each event shows payload and delivery attempts, with **Resend**. Inspector: enter an object id; see JSON, a "Data map" of related objects, its logs and its events. "Copy link" makes a shareable URL of the current view. Health tab: alerts with 30-day history. |
| 2 | Stripe Connect dashboard | https://docs.stripe.com/connect/dashboard | A list of all connected accounts (the tenants) with status badges (Restricted, In review, Enabled, Rejected). Filter to "accounts that are restricted or have other issues that you can help resolve". Per account: an "Actions required" list at the top of the account page. |
| 3 | Sentry Issues | https://docs.sentry.io/product/issues/ and https://docs.sentry.io/product/issues/issue-details/ | Groups "similar events into issues" by fingerprint. Shows first and last seen, how many users are hit. Tabs: Unresolved, For Review, Regressed, Archived, Escalating. Sort by last seen, first seen, events, users. Saved searches. Issue detail: step through events, stack trace, breadcrumbs (what happened before), tags with distribution, affected users, trace preview, assign, resolve, archive, activity history. |
| 4 | Inngest | https://www.inngest.com/docs/platform/monitor/inspecting-function-runs and https://www.inngest.com/docs/platform/replay | Runs list filtered by status, time and app; search by expression over event and output. Run detail: trigger id, the **event payload that started the run**, status and error, a **step timeline** showing where it failed, each retry's error and timing. Rerun the run, or **rerun from a selected step**. Replay many failed runs by function, time range and status after an incident. |
| 5 | Supabase Logs | https://supabase.com/docs/guides/telemetry/logs | One log page over many sources (API gateway, Postgres, Auth, Storage, Edge Functions, Realtime). Free-text search, filters for level, status, method, path, **user**. Time range from the sidebar or by dragging on the timeline. **Live** mode that fetches new events. Detail panel with raw JSON. Shareable URL with the filters. Export to CSV or JSON. |
| 6 | Vercel Runtime Logs | https://vercel.com/docs/logs/runtime | Filters for time, level, route, host, deployment, resource, status, environment. **Live mode**. Search fields include `requestId`, `traceId`, `sessionId`. Detail sidebar: function name, duration, memory, an **Events** timeline with timing, **Outgoing Requests** made during the run, then the log lines. Share by URL. Plan-based retention. |
| 7 | Twitch Mod View | https://help.twitch.tv/s/article/mod-view (JS-only page; read in a real browser) | Mod Actions log with filters. AutoMod queue. Unban requests. Activity feed (follows, subs, bits, raids) with filters. Community panel: click any user to see account age, sub tier, their messages, mod actions against them, mod comments, suspicious and ban-evader flags, shared-ban status, then actions. "Other channels you mod for" switcher. Layout is kept per browser. |

#### 2.1 What the benchmark says we need (derived)

Proposal, not settled. Each line names the products it comes from.

1. **Find anything from one box.** Paste an id or a name, land on the object (Stripe Inspector, Vercel search fields).
2. **Tenant list with "needs help" status** and a filter for "has issues" (Stripe Connect).
3. **Per-tenant drill-down with "actions required" on top** (Stripe Connect).
4. **Run trace:** trigger event, step timeline, the failing step, its retries, timings and outgoing calls (Inngest, Vercel).
5. **Error groups** with counts, first and last seen, how many channels are hit, and status (Sentry, Stripe Errors).
6. **Event explorer** with type wildcards, delivery attempts and resend (Stripe Events).
7. **Live tail** for a channel or the platform (Supabase, Vercel).
8. **Replay** of failed work, one or many (Inngest, Stripe resend; we already have event replay and webhook replay).
9. **Shareable URL for every view and filter** (Stripe "Copy link", Supabase, Vercel).
10. **Person card across channels** (Twitch Mod View community panel; we have the support desk).
11. **Health with history**, not only "now" (Stripe Health, 30 days).
12. **Retention stated** on every log page (Vercel).

---

### 3. The map

#### 3.1 Navigation (Proposal, not settled)

Arc's reading: an operator works in this order. Find the thing. See if it is broken. Look at why. Fix or escalate. The groups follow that order.

| # | Group | Pages |
|---|---|---|
| 0 | Everywhere | Search box (Command, Cmd/Ctrl+K) in the admin header; breadcrumb; "Copy link" on every view |
| 1 | Home | Triage home |
| 2 | Channels | Channel list; Channel console (tabs) |
| 3 | People | People list; Person console (tabs) |
| 4 | Runs and errors | Runs explorer; Run detail; Error groups; Error budget |
| 5 | Events | Event explorer; Event detail; Live tail; Event replay |
| 6 | Deliveries | Delivery log (webhooks, Discord, chat sends, alerts) |
| 7 | Jobs | Scheduled jobs; Suspended runs; Background services |
| 8 | Bot and connections | Platform bot; Connections health; EventSub and conduits; Providers |
| 9 | Billing and limits | Billing; Usage; Limit hits |
| 10 | Content and defaults | Content; Platform defaults; Spam defaults; Feature flags |
| 11 | Trust and safety | Trust and safety; Data requests |
| 12 | Security and audit | Audit log; Access; Sessions; Security notices |
| 13 | Platform health | System; Server log |

#### 3.2 Deep links (Proposal, not settled)

Every object has one URL. Every row that names an object links to it.

| Object | URL | Opens |
|---|---|---|
| Channel | `/app/admin/channels/:channelId/:tab?` | Channel console, tab `summary` by default |
| Person | `/app/admin/people/:userId/:tab?` | Person console |
| Run | `/app/admin/runs/:runId` | Run detail (also opens as a Sheet over a list) |
| Event | `/app/admin/events/:eventId` | Event detail |
| Error group | `/app/admin/errors/:groupKey` | Error group detail |
| Job | `/app/admin/jobs/:jobId` | Job detail |
| Delivery | `/app/admin/deliveries/:kind/:id` | Delivery detail |

Filters live in the query string, so a copied link reopens the same view. A view preference (density, a hide toggle) is remembered with `useLocalStorage` under `nnz.admin.<page>.<name>` (rule: view preferences remembered).

Link web: a channel lists its runs, events, people and jobs. A run links to its channel, its trigger event, the person who triggered it, its pipeline, its error group, and its job if it was scheduled. An event links to its channel, its actor, and every run and delivery it caused (needs correlation, gap G4). A person links to every channel they own, moderate or appear in.

#### 3.3 Shared patterns (shadcn new-york, from `dashboard/src/components/ui`)

Components present today: table, tabs, sheet, command, breadcrumb, badge, card, chart, collapsible, item, empty, skeleton, scroll-area, tooltip, popover, dropdown-menu, dialog, alert-dialog, select, toggle-group, kbd, spinner, sonner.

| Pattern | Built from | Used by |
|---|---|---|
| Object list | table + toggle-group filters + select + input search + pager | every list |
| Object console | breadcrumb + header card (name, status badges, primary action) + tabs | Channel, Person |
| Quick look | sheet from the right, same content as the full page | runs, events, deliveries, jobs |
| Trace | item rows in a vertical timeline, collapsible per step, duration bar | run detail, event detail |
| Health card | card with one status badge, one number, one "why" line, one link | Home, channel summary |
| Danger action | alert-dialog with a reason field and a "who this reaches" preview (the blast-radius pattern already used) | suspend, erase, replay, retry |

Sleak rules apply when built: one primary action per group, scarce accent (the accent marks only the worst problem on the page), concentric radius.

#### 3.4 Page tables

Status words: **exists** (built and useful), **thin** (built but missing what an operator needs), **missing** (no page).
Source words: an endpoint or table, or **missing: needs ...** (gap id in section 4).

##### Group 0. Everywhere

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Search (Command palette) | Find any object by name or id. | Grouped hits: channels, people, runs, events, jobs, error groups. Paste a ULID or GUID and jump straight to it. | Each hit opens its page. | Open; open in act-as (link to S-ADMIN-ACT-AS). | missing: needs `GET admin/search?q=&kinds=` (G2) | missing |

##### Group 1. Home

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Triage home (replaces Overview) | Answer "is anything broken right now, and for whom". | Platform health strip (API, DB, EventSub, bot, providers). "Channels that need help" ranked by failures in the last 24 h (runs failed, deliveries failed, EventSub broken, token needs reauth, limit hit). Top error groups. Live channel count, users, events today. | Channel row to channel console summary. Error group to group. Health card to its page. | Refresh; time window. | `admin/stats`, `admin/system` exist. Ranking: missing: needs `GET admin/attention` (G3). Events today uses `ChannelEvents` (fact 9, thin). | thin (Overview: 5 counters) |

##### Group 2. Channels

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Tenant list (one list for Channels + Users, Stoney's correction above) | Find anyone who joined and see their state at a glance. | Person, kind (streamer or viewer), linked platforms, and for a streamer: live, status (active, suspended), tier, onboarded, members, **problem badges** (failing runs, broken EventSub, reauth needed, over limit). Last active, created. Filters: kind, live, status, tier, "has problems". | Row to tenant console. | Suspend, reinstate (exist). Act as (link). | `admin/users` selects the right set; `admin/tenants` returns channel rows only. Problem badges: missing (G3). | thin (two pages, linked viewers missing from the channel list, no problem signal) |
| Channel console: Summary | One screen that says what is wrong with this channel and why. | "Needs attention" list (Stripe-style actions required). Health cards: bot in chat, each platform connection, EventSub topics, integrations, last failed run, usage against each limit, tier. Last 10 failures across runs and deliveries. | Each card to its tab. Each failure to its run or delivery. | Act as (link). Copy link. | missing: needs the admin channel read family (G1) | missing (`ChannelDetailPanel.vue` shows 8 facts only) |
| Channel console: Runs | Every pipeline, command, script and timer run of this channel. | Time, trigger kind, pipeline, who triggered, status, duration, host calls, error. Filters: failures only, pipeline, trigger, time, error text. | Row to run detail. Pipeline name to the Content tab item. | Re-run as test (see run detail). | `channels/{id}/pipeline-executions` (has `failuresOnly`, `pipelineId`). Admin access: G1. | missing |
| Channel console: Events | What happened in this channel, in order. | Journal rows: time, type, source, actor, position. Filters: type (wildcard), source, actor, time. | Row to event detail. Actor to person. | Replay from here (pre-fills Event replay). Live tail toggle. | `event-store/channels/{id}/journal`. Admin access: G1. | missing |
| Channel console: Connections | Is every platform and integration of this channel working. | One row per provider: Twitch, Kick, YouTube, X Live (if wired: not checked), Spotify, Discord, OBS, VTS, TTS provider, inbound and outbound webhooks, automation tokens. For each: connected, account, granted scopes against needed scopes, needs reauth, decrypt failed, last error. Twitch: missing scopes list. Bot: in chat, which account, shared or own. | Discord row to its dispatch log. Webhook row to deliveries. | Ask streamer to reconnect (a notice, not a token action). | `integrations/status`, `bot/status`, `discord/connections`, `obs/connection`, `vts/connection`, `webhooks/*`, `automation/tokens`. Twitch scopes for any channel: missing (G6). Admin access: G1. | missing |
| Channel console: EventSub | Does Twitch reach this channel. | Each subscription: type, version, transport, status, cost, last error, expiry. Conduit shard if conduit mode. | none | Resubscribe one topic (missing action, G7). | `channels/{id}/eventsub/subscriptions`, `admin/eventsub/health`. Shards: missing (G7). | thin (admin page is cross-tenant only) |
| Channel console: Usage and limits | Is the channel hitting a limit, and which. | Every limit: current, limit, safety baseline, tier default, override. Meters by period (script ms, TTS characters, ...). History by day. Limit-hit events. | Limit to the runs it failed. | Set or clear override (exists). Grant tier (exists). | `billing/limits`, `billing/usage` (channel); `admin/tenants/{id}/limits` (admin). History and limit hits: missing (G5, G9). | thin (overrides only, in Tenants) |
| Channel console: Billing | The channel's plan and money. | Tier, grants, invoices, founder badge, invite used. | Invoice to refund dialog. | Grant tier, grant founder, end grant, refund (exist). | `admin/billing/channels/{id}/*` | exists (in Billing page, `BillingChannelPanel.vue`) |
| Channel console: Content | What the channel built. | Commands, pipelines, scripts (with versions and enabled), timers, event responses, widgets, rewards. Each with "last run" and "last failure". | Item to its runs filtered. | none (edits happen in act-as). | `admin/support/tenants/{id}/commands`, `/pipelines` exist. Scripts, timers, event responses, widgets: missing (G1 sections). | thin (support desk lists commands and pipelines) |
| Channel console: Chat and moderation | What the bot and mods did in chat. | Mod log, bans, AutoMod queue, shield state, spam detections, mass-ban batches, raid assessments, bot's own sent messages. | User to person console. | none here (moderation acts in act-as). | `moderation/log`, `moderation/automod/queue`, `moderation/shield`, `moderation/raid-assessments`, `moderation/actions/mass-ban/batches`. Bot sends: not checked. Admin access: G1. | missing |
| Channel console: Queues | What is waiting. | Alert queue, TTS queue and approvals, media share requests, scheduled jobs, suspended runs. | Job to job detail. Suspended run to run detail. | Retry job (exists). | `event-responses/alert-queue`, `tts/queue`, `admin/jobs` (filter by channel: missing). Suspended runs: missing (G8). | missing |
| Channel console: People | Who has a role here. | Owner, members, moderators, roles, effective permissions. | Person to person console. | Act as this person (link). | `admin/tenants/{id}/members`, `channels/{id}/roles/effective/{userId}`. | thin (`TenantMembersPanel.vue`) |
| Channel console: Flags | Which features are on for this channel. | Every flag with its global value and this channel's override. | Flag to Feature flags page. | Set or clear override (exists). | `admin/feature-flags/overrides`, `channels/{id}/features`. | thin (on Feature flags page only) |
| Channel console: Audit | What operators and the system did to this channel. | IAM audit rows for this channel, act-as sessions, replays, retries, limit changes. | Operator to person. | none | `admin/audit?targetBroadcasterId=` exists. | thin (no per-channel entry point) |
| Channel console: Data | Lifecycle actions. | Erase preview, export, remigrate. | none | Export, remigrate, erase (exist, danger dialog). | `admin/tenants/{id}/export`, `/remigrate`, `/erase/preview`, `/erase` | exists (in `TenantActions.vue`) |

##### Group 3. People

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| People search (Support people search; tenants live in the Tenant list) | Find anyone the bot has seen, tenant or chatter. | Name, login, platform, identities, role, channels owned, last active, flags (anonymized, platform staff). | Row to person console. | none | `admin/users`, `admin/support/people` | thin (two pages) |
| Person console: Summary | Who this person is across the platform. | Identities, platform connections, channels owned and moderated, IAM roles, entitlements, trust scores, last seen. | Channel to channel console. | Act as (link). | `admin/support/people/{id}` | exists (support desk, needs a URL) |
| Person console: History | What this person did and what was done to them, everywhere. | Journal rows by actor across channels; moderation history; community standings. | Event to event detail. Channel to console. | none | `admin/support/people/{id}/history` (journal by actor) | exists (needs filters: type, channel, time) |
| Person console: Runs | Runs this person triggered. | Same columns as the runs explorer, filtered by person. | Run detail. | none | missing: runs explorer with `triggeredBy` (G1/G4 family) | missing |
| Person console: Sessions | Where this person is signed in. | Auth sessions, devices, created, last used, act-as sessions on them. | none | Revoke session (missing action). | missing: needs sessions read (G11) | missing |
| Person console: Data and safety | Privacy and safety state. | Consents, data requests, network blocks, cross-channel signals. | Request to data requests. | Network block (exists). | `admin/trust-safety/*`, data requests page. Consents for another person: missing (G12). | thin |

##### Group 4. Runs and errors

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Runs explorer | Every run on the platform. | Time, channel, pipeline, trigger kind, person, status, duration, host calls, failure kind, limit hit, error. Filters: channel, status, failure kind, trigger, pipeline, person, time, error text. | Run detail. Channel. Person. Error group. | Bulk replay of failed runs (Inngest replay) is a later slice. | missing: needs `GET admin/runs` (G4) | missing |
| Run detail | Why this run failed, step by step. | Header: channel, pipeline and version, trigger kind, trigger event, person, start, duration, status, failure kind, limit key and value. Step timeline: each step with action type, duration bar, result, error. Inside a script step: each host call (name, duration, result), so a 12 s `tts.speak` wait shows at once. Inputs and variables (redacted where secret). | Trigger event. Pipeline in Content tab. Error group. Job. | Re-run as a test run (uses the existing `pipelines/{id}/test-run` under act-as or an admin variant: decide). Copy link. | Detail exists per channel (`pipeline-executions/{id}`); trigger link, host calls, failure kind, limit key: missing (G4, G5). | missing |
| Error groups | Group the same failure across channels. | Group key (normalized message plus failure kind plus action type), count, channels hit, first and last seen, trend, status (open, resolved, regressed). Sources: runs, deliveries, Discord dispatches, TTS failures, EventSub errors, server exceptions. | Group to its runs and deliveries. Channel list for the group. | Mark resolved; note. | missing: needs `GET admin/errors` (G10) | missing |
| Error budget | Success rate per channel against a target. | Today: webhook deliveries only (fact 2). Proposed: one row per channel with per-source rates (runs, webhooks, Discord, TTS, chat sends). | Channel. Source to its list. | none | `admin/error-budget` (webhooks only) | thin |

##### Group 5. Events

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Event explorer | Search the event journal across channels. | Time, channel, type, source, actor, correlation. Filters: channel, type with wildcard (`channel.chat.*`), source, actor, time, correlation id. | Event detail. Channel. Person. | Pre-fill Event replay. | missing: needs `GET admin/journal` (G4 family). Per-channel journal exists. | missing |
| Event detail | One event and everything it caused. | Payload (read-only, internally audited), actor, on-behalf-of, impersonation session, correlation and causation chain, the runs, deliveries, alerts and chat sends it caused. | Each caused item. | Replay this event to one projection. | missing: journal DTO lacks payload and correlation (fact 5, G4) | missing |
| Live tail | Watch events and failures as they happen. | Streaming rows for one channel or the platform, with pause. | Row to detail. | Pause, filter. | missing: needs an `AdminHub` group per channel (G13) | missing |
| Event replay | Rebuild a projection from the journal. | Scope, count preview, history. | Channel. | Preview, execute (exist). | `admin/eventstore/*` | exists |
| Projections | Is every read model up to date. | Projection, checkpoint position, lag against the journal head, last error. | Replay pre-filled. | none | missing: `ProjectionCheckpoints` has no read (G14) | missing |

##### Group 6. Deliveries

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Delivery log (one page, a kind filter) | Did the bot's output arrive. | Kind (webhook, Discord post, chat send, alert, TTS), channel, target, status, attempt, response code, duration, error, time. | Delivery detail. Channel. Trigger event. | Replay a webhook (exists). Resend a Discord post (missing). | Webhooks: `admin/webhooks/deliveries` exists. Discord: channel only. Chat sends, alerts, TTS: missing (G15). | thin (webhooks only) |

##### Group 7. Jobs

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Scheduled jobs | Delayed pipeline work. | Channel, pipeline, due, fired, status, who. Filters: channel, status (missing). | Channel. Run it produced (missing link). | Retry (exists). | `admin/jobs` | exists (no filters) |
| Suspended runs | Runs waiting for an event or a timeout. | Channel, pipeline, step, waiting for, timeout at, runtime so far. | Run detail. | Cancel; resume (missing actions). | missing: `PipelineRunStates` has no read (G8) | missing |
| Background services | Is every worker running. | Each hosted service: running, last tick, last error, queue depth. | none | none | missing: needs a status contract (G16). `admin/system` lists service health names and status only. | missing |

##### Group 8. Bot and connections

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Platform bot | The shared bot account. | Connection, account, channels using it. | Channels list filtered "uses shared bot". | Reconnect by device flow (exists). | `admin/platform-bot/*` | exists |
| Connections health (cross-tenant) | Which channels have a broken link. | One row per channel and provider (Twitch, Kick, YouTube, Spotify, Discord, OBS, VTS, TTS, webhooks): needs reauth, decrypt failed, missing scopes, last error. | Channel console Connections tab. | none | missing: needs the admin connections read (G6) | missing |
| EventSub and conduits | Does Twitch reach the platform. | Per channel topic status (exists). Conduit and shard state, transport, last reconnect (missing). | Channel EventSub tab. | none | `admin/eventsub/health`; shards missing (G7) | thin |
| Providers | App credentials per provider. | Twitch, Spotify, Kick, Discord, YouTube credentials. | none | Save, clear (exist). | `admin/providers` | exists |

##### Group 9. Billing and limits

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Billing | Tiers, invites, priced units, per-channel billing. | As today. | Channel console Billing tab. | As today. | `admin/billing/*` | exists |
| Usage | Use and cost per channel. | Latest period meters and cost; TTS characters. Proposed: pick a period; history by day. | Channel console Usage tab. | none | `admin/usage` (latest period only) | thin |
| Limit hits | Who hits which limit, and how often. | Limit key, channel, count of hits, last hit, tier, current limit. | Runs that failed on it. | Set override (exists, in channel). | missing: needs a limit-hit record (G5, G9) | missing |
| TTS performance | Is a voice or provider slow. | Per provider and voice: count, median and p95 synthesis time, failures. | Channels using the voice. | none | missing: `TtsUsageRecord` has no duration (fact 8, G17) | missing |

##### Group 10. Content and defaults

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Content | Platform content channels install. | Definitions, versions, publish jobs. | Publish job. | Draft, publish, retire (exist). | `platform/content/*` | exists |
| Platform defaults | Defaults for actions, replies, events, voice. | As today, with blast radius. | none | Edit with preview (exist). | `admin/platform-defaults/*` | exists |
| Spam defaults | Default spam policy. | As today. | none | Save (exists). | `admin/spam-defense/defaults` | exists |
| Feature flags | Flags and per-channel overrides. | As today, with blast radius. | Channel console Flags tab. | Set, override (exist). | `admin/feature-flags/*` | exists |

##### Group 11. Trust and safety

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Trust and safety | Review queue, cross-channel signals, network blocks. | As today. | Person console. Channel console. | Confirm, overturn, block, lift (exist). | `admin/trust-safety/*` | exists (person links missing) |
| Data requests | Export and erasure requests. | As today. | Person (hashed by design). | Retry (exists). | data requests endpoints | exists |

##### Group 12. Security and audit

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Audit log | Every operator action. | IAM checks with filters (exist). Proposed: add compliance and deletion audit as sources. | Operator person. Target channel. | none | `admin/audit` (IAM only). Compliance and deletion logs: missing (G12). | thin |
| Access | Staff principals and roles. | As today. | Person. | Assign, revoke, deactivate (exist). Act as moves out (S-ADMIN-ACT-AS). | `platform/iam/*`, `admin/access/*` | exists |
| Sessions | Sign-in and act-as sessions across the platform. | User, created, last used, device, act-as flag, expiry. | Person. | Revoke (missing). | missing (G11) | missing |
| Security notices | Notices the platform raised to channels. | Channel, kind, time, dismissed. | Channel. | none | missing: `SecurityNotices` admin read (not checked, G18) | missing |
| Encryption key | Re-wrap data keys. | As today. | none | Rotate (exists). | `admin/security/rotate-encryption-key` | exists (inside System) |

##### Group 13. Platform health

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| System | The running process. | Health per service, version, memory, CPU, updates, totals. Proposed: 30-day health history (Stripe Health). | none | Check for updates (exists). | `admin/system`, `admin/health` | exists (no history) |
| Server log | Server warnings and errors without SSH. | Level, time, message, channel id and correlation id when present, exception. Filters: level, text, channel, time. Live mode. Retention stated (30 days, `Program.cs:116`). | Channel. Run (by correlation). | none | missing: no store (fact 3, G10) | missing |

#### 3.5 Page count of the map

Counted row by row from the tables in 3.4 (57 rows).

| Group | Rows | exists | thin | missing |
|---|---|---|---|---|
| 0 Everywhere | 1 | 0 | 0 | 1 |
| 1 Home | 1 | 0 | 1 | 0 |
| 2 Channels | 15 | 2 | 7 | 6 |
| 3 People | 6 | 2 | 2 | 2 |
| 4 Runs and errors | 4 | 0 | 1 | 3 |
| 5 Events | 5 | 1 | 0 | 4 |
| 6 Deliveries | 1 | 0 | 1 | 0 |
| 7 Jobs | 3 | 1 | 0 | 2 |
| 8 Bot and connections | 4 | 2 | 1 | 1 |
| 9 Billing and limits | 4 | 1 | 1 | 2 |
| 10 Content and defaults | 4 | 4 | 0 | 0 |
| 11 Trust and safety | 2 | 2 | 0 | 0 |
| 12 Security and audit | 5 | 2 | 1 | 2 |
| 13 Platform health | 2 | 1 | 0 | 1 |
| **Total** | **57** | **18** | **15** | **24** |

The 18 that exist are mostly configuration pages. The 24 missing pages are mostly diagnosis pages: runs, events, connections, errors, deliveries, queues.

---

### 4. Gap list: what the map needs that has no server source

Rule applied: one parameterized read per family, each item a small registered class (`one-parameterized-read-not-many-endpoints`). Names use `NomNomzBot.*`. Read-only admin reads take no justification (Stoney, 2026-10-30) and are gated by the platform-admin permission; the operator's IAM audit still records them internally, and nothing about them is shown to the streamer. A reason is asked only when an action grants acting in the user's name (act-as).

| Id | Gap | Needs (Proposal, not settled) | Unblocks |
|---|---|---|---|
| G1 | Admins cannot read one channel's data (fact 1). | `GET admin/channels/{broadcasterId}/diagnostics?sections=summary,runs,events,connections,eventsub,usage,limits,content,moderation,queues,flags`. One endpoint, no justification (read-only). Each section is a class implementing `NomNomzBot.Application.Admin.Diagnostics.IChannelDiagnosticSection` that wraps the existing channel query service (for example `IPipelineExecutionQueryService`). Section paging passes through. Decided 2026-10-30: this admin read family, not support sessions passing `ActionAuthorizationService`. | Every Channel console tab |
| G2 | No global search. | `GET admin/search?q=&kinds=channel,person,run,event,job,error`. Each kind is a registered `IAdminSearchProvider`. An id paste resolves directly. | Search |
| G3 | No "needs attention" signal. | A `summary` section in G1, plus `GET admin/attention?window=24h` that ranks channels by failure counts per source. Each source is a registered `IAttentionSignal` (runs failed, deliveries failed, EventSub errors, reauth needed, limit hits). Each signal names who can fix it (Stoney, 2026-10-30, verbatim: "Health checks that a user can act on should be shown to the user, something only I can act on should be shown to me"): user-fixable signals (reauth, missing scopes, a key that no longer decrypts) also reach the streamer; operator-only signals (platform app credentials, server keys, EventSub transport, provider outages) reach only this console. | Home, channel list badges |
| G4 | No cross-tenant runs or journal, no run-to-event link, journal DTO hides payload and correlation (facts 4, 5). | (a) `CorrelationId` and `TriggerEventId` columns on `PipelineExecution` (both migration sets). (b) `GET admin/runs?channel=&status=&failureKind=&trigger=&pipelineId=&triggeredBy=&from=&to=&q=` and `GET admin/runs/{id}`. (c) `GET admin/journal?channel=&type=&source=&actor=&correlation=&from=&to=` and `GET admin/journal/{eventId}?includePayload=true` returning correlation, causation, impersonation session and caused items. | Runs explorer, Run detail, Event explorer, Event detail, Person runs |
| G5 | Failure reason is free text; no limit key; no host-call spans (facts 6, 7). | On the run row: `FailureKind` (enum: limit, timeout, host-call error, script error, permission, platform API error, canceled) and `LimitKey` plus `LimitValue`. In step logs: a `hostCalls` list (name, duration ms, ok, error). Both migration sets. | Run detail, Limit hits, Error groups |
| G6 | Connection health only for the caller's own channel; Twitch scope diagnostics have no channel id. | A `connections` section in G1 and `GET admin/connections?provider=&state=needsReauth,decryptFailed,missingScopes` across channels. Covers every integrated provider: Twitch, Kick, YouTube, Spotify, Discord, OBS, VTS, TTS providers, webhooks, automation tokens (rule: external-api-full-coverage). | Connections tab, Connections health |
| G7 | No conduit or shard read; no resubscribe action. | Conduit and shard state inside `admin/eventsub/health` (an option, not a new route). A `POST admin/channels/{id}/eventsub/resubscribe?type=` action with audit. | EventSub pages |
| G8 | Suspended runs have no read. | A `queues` section in G1 and a `status=suspended` option on `admin/runs` reading `PipelineRunStates`. Cancel and resume actions with audit. | Suspended runs, Queues tab |
| G9 | No usage history and no limit-hit record. | A `period` and `granularity=day` option on `admin/usage`. A limit-hit row written when a limit refuses work (channel, limit key, value, time, run id). | Usage, Limit hits |
| G10 | No error store and no grouping (fact 3). | A Serilog sink that writes Warning and above to a bounded table (with channel id and correlation from the log context), and `GET admin/errors?source=runs,deliveries,discord,tts,eventsub,server&status=&from=&to=` that groups by a fingerprint. Each source is a registered `IErrorSource`. | Error groups, Server log, Error budget widening |
| G11 | No session read or revoke. | `GET admin/sessions?user=&actAs=` and `DELETE admin/sessions/{id}` with audit. | Sessions, Person sessions |
| G12 | Compliance and deletion audit, and another person's consents, have no admin read. | A `source=iam,compliance,deletion` option on `admin/audit`. Consents as a section of the person read. | Audit log, Person data |
| G13 | No live tail. | An `AdminHub` group per channel (`admin-channel:{id}`) fed by the journal append and by run completion, with the same IAM check as the hub. | Live tail, live Channel console |
| G14 | Projection lag unknown. | Checkpoint position and journal head in `admin/eventstore/projections` (an option on the existing read). | Projections |
| G15 | Only webhook deliveries are visible across channels. | `GET admin/deliveries?kind=webhook,discord,chat,alert,tts&status=&channel=`. Each kind is a registered `IDeliverySource`. This route replaces the webhook-only route. | Delivery log |
| G16 | No worker status. | A `NomNomzBot.Application.Platform.IWorkerStatusReporter` each hosted service updates (last tick, last error, queue depth), read through `admin/system?include=workers`. | Background services |
| G17 | TTS synthesis time not recorded (fact 8). | `SynthesisMs` and `Failed` on `TtsUsageRecord` (both migration sets). A `tts` option on `admin/usage`. | TTS performance, anda_six diagnosis |
| G18 | Security notices: admin read not checked. | Check first. If missing, a section in G1 and a cross-tenant option on the audit family. | Security notices |

---

### 5. Build order

Proposal, not settled. One slice = one page, one tab, or one server source. Server first where the source is missing. The order follows "most useful for debugging a streamer's failure first": the anda_six case (runs fail on a time budget while a TTS call is slow) must be fully visible after slice 6.

| # | Slice | Kind | Needs | Done when |
|---|---|---|---|---|
| 0 | Decide G1: admin diagnostics family, or read-only support session in `ActionAuthorizationService`. | Decision (Stoney) | none | Stoney picks one. |
| 1 | S-ADMIN-DIAG-READ: G1 endpoint with sections `summary` and `runs` (list and detail), no reason, internal audit. | Server | 0 | A test reads another channel's failed runs as a platform admin with no reason asked, and the internal audit row exists; a non-admin gets 403. |
| 2 | S-ADMIN-CHANNEL-CONSOLE: routes `/app/admin/channels/:channelId/:tab?`, header, tabs, breadcrumb, Copy link; merge Channels and Tenants lists into one. | UI | 1 | Opening a channel URL after reload shows the same tab; the old two pages redirect. |
| 3 | S-ADMIN-RUNS-TAB: Runs tab and Run detail sheet with the step timeline. | UI | 1 | anda_six's failed runs show step, duration and error text without act-as. |
| 4 | S-RUN-FAILURE-SHAPE: G5 (failure kind, limit key and value, host-call spans), both migration sets. | Server | none | A test run that times out on a slow host call records `FailureKind=timeout`, the limit key, and the host call with its duration. |
| 5 | S-TTS-TIMING: G17 (synthesis ms on TTS usage), both migration sets. | Server | none | A synthesized clip records its duration; a failed one records `Failed`. |
| 6 | Run detail shows host calls, failure kind and limit; Usage and limits tab (current values plus G9 history). | UI + server (G9) | 3, 4, 5 | The run page says "Hit limit X at Y; 12.3 s spent in tts.speak". |
| 7 | S-ADMIN-CONNECTIONS: G6 section plus Connections tab, all providers. | Server then UI | 1 | Each provider row shows reauth, decrypt and scope state for any channel. |
| 8 | EventSub tab plus G7 shard state and resubscribe. | Server then UI | 1 | A broken topic shows its last error, and resubscribe fixes it with an audit row. |
| 9 | S-RUN-CORRELATION plus journal section: G4 (a) and the Events tab and Event detail with caused items. | Server then UI | 1 | From a run, one click opens its trigger event, and back. |
| 10 | Summary tab plus G3 attention signals. | Server then UI | 3, 6, 7, 8 | The summary lists every current problem with a link to its cause. |
| 11 | Home triage with ranked channels. | UI | 10 | The worst channel is first, with its reason. |
| 12 | Runs explorer (cross-tenant), G4 (b). | Server then UI | 4, 9 | Filter "failed, limit, last 24 h" across all channels works and links to each run. |
| 13 | Error groups, G10 (sink plus grouping). | Server then UI | 4, 12 | The same failure in 3 channels shows as one group with count 3 channels. |
| 14 | Search, G2. | Server then UI | 2, 12 | Pasting a run id or a channel name lands on its page. |
| 15 | People console (merge Users and Support), URLs, History filters, Runs by person. | UI (+ G4 option) | 12 | A person URL opens the same tab after reload. |
| 16 | Delivery log, G15. | Server then UI | 9 | A failed Discord post and a failed webhook show on one page. |
| 17 | Queues tab and Suspended runs, G8. | Server then UI | 1 | A waiting run shows what it waits for; cancel works with audit. |
| 18 | Live tail, G13. | Server then UI | 9 | A new event in a test channel appears within 2 s without reload. |
| 19 | Content tab sections (scripts, timers, event responses, widgets) with last run and last failure. | Server then UI | 1, 3 | Each item links to its runs. |
| 20 | Chat and moderation tab. | UI on G1 sections | 1 | Mod log, AutoMod queue and raid assessments show for any channel. |
| 21 | Error budget widened to all sources. | Server then UI | 13 | Each channel shows per-source success rates. |
| 22 | Server log page. | UI | 13 | Warnings filter by channel and level, with live mode. |
| 23 | Sessions, G11. | Server then UI | 15 | Revoking a session signs that device out, with audit. |
| 24 | Audit sources, G12; Security notices, G18. | Server then UI | none | Compliance and deletion rows show on the Audit page. |
| 25 | Projections lag, G14; Background services, G16; System health history. | Server then UI | none | Each projection shows its lag; each worker shows last tick. |

Slices 1 to 6 answer Stoney's anda_six case. Slices 7 to 11 make one channel fully diagnosable. Slices 12 to 18 make the platform searchable and live. The rest complete the console.

---

### 6. Open questions only Stoney can answer

1. G1: a new admin read family, or a read-only support session that passes the channel action check? (Arc's reading: the family is narrower and safer; the session reuses more.)
2. Must every admin read of one channel ask for a reason (as the person desk does today), or only reads of message text and event payloads?
3. Merge Channels and Tenants into one Channels list? (Arc's reading: yes; they show the same channels.)

## deployment-distribution

How NomNomzBot is **packaged, distributed, and run** in both deployment models — and the two backend seams the
frontend leans on: **serving the Vue dashboard from the bot's own API host (P5)** and **advertising the bot on
the LAN for mDNS discovery (P6)**. This is a **rulebook + ops spec**: it defines artifacts, run sequences, the
SaaS scale-up path, KEK bootstrap, and the static-hosting / mDNS hosted services. It composes mechanisms already
owned elsewhere — it adds **no new domain events, no new schema columns, and (almost) no action keys**; the one
net-new dependency is a .NET mDNS library (§7).

**Source of truth:** `2026-06-16-deployment-profile.md` (the profile axis + selection + first-run probe),
`spec/twitch-platform.md` (platform-conventions) §3.3 (`IDeploymentProfileService` — boot detect, host-capabilities probe),
`spec/scaling-qos.md` (stateless instances, `IRunOnceGuard`, vertical knobs, data tier),
`spec/rollout-updates.md` (deploy model, expand-contract migrations, auto-migrate-under-guard),
`spec/data-schema.md` (gdpr-crypto) §3.1/§7 (`IKeyVault` — `OsSecureStoreKeyVault` / `AzureKeyVaultKeyVault` KEK custody),
`spec/frontend-vue-foundation.md` §6 (what is served; the direct-connect model; mDNS as a "backend concern"),
`2026-06-17-saas-architecture-flow.md` (the runtime topology this spec turns into infra).

### 0. What this spec owns (and does not)

- **Owns:** the **distribution artifacts** per profile (the self-host single-file binary, the published Docker
  image, the bundled root compose / `.env.example` / `deploy.*`); the **run + first-boot sequence** per profile;
  the **SaaS price-vs-income scale-up phasing** with trigger metrics; the **Vue dashboard + public-pages
  static-hosting wiring** (`UseStaticFiles` + SPA fallback, P5); the **self-host mDNS advertiser** hosted service
  (P6); the **first-run KEK bootstrap** sequence; and the **migrate-on-boot / health-gate** ordering as it sits in
  the host startup.
- **Does not own (references only):** the profile axis + adapter selection + host-capabilities probe
  (`deployment-profile` / `platform-conventions.md` §3.3 — `IDeploymentProfileService`); the deploy strategy +
  expand-contract migration discipline + `IRunOnceGuard`-guarded auto-migrate (`rollout-updates.md` §1–§2,
  `scaling-qos.md`); the `IKeyVault` adapters + envelope-encryption data plane (`gdpr-crypto.md` §3.1/§7); the
  stateless topology, fair scheduler, rate limiter, chat transport, data-tier scaling, and vertical knobs
  (`scaling-qos.md`); the frontend's single-origin model
  (`frontend-vue-foundation.md` §6). This spec **consumes** those; it does not redefine them.

---

### 1. Distribution model — one codebase, three artifacts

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

#### 1.1 Artifacts — described (not authored here)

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

### 2. Run + first-boot sequence — per profile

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

### 3. SaaS infrastructure baseline (Phase 1 concrete shape)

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

### 4. SaaS scale-up path — price-vs-income phasing with triggers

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

### 5. Serving the Vue dashboard + public web pages (P5)

The bot's **own API host serves the frontend**: the Vue dashboard (`dashboard/`) and the lightweight public pages
(song-request, OBS overlays/widgets, OAuth-callback landing). The served build talks only to its own origin.

#### 5.1 Static hosting + SPA fallback

- **Build inputs.** The Vue dashboard is built (`vite build`) to a static bundle and lands in the api's `wwwroot/`.
  The Docker image copies it there from its Node build stage. A self-host publish copies it into
  `<publish>/wwwroot` beside the exe when run with `-p:BundleDashboard=true` (`NomNomzBot.Api.csproj`, target
  `BundleDashboard`). `wwwroot/` is gitignored build output. There is **no `web/` folder**: the public pages are
  served by API endpoints.
- **Wiring.** `UseDashboardStaticFiles()` serves the bundle. A file with no registered MIME type is a 404. A **SPA
  fallback** (`MapFallbackToFile("index.html")`) maps any GET that no endpoint answers to the dashboard shell, so
  client routes deep-link and survive refresh. Addresses under `/api`, `/hubs` and `/health` are the bot's own:
  an unknown one is a 404, never the shell (`Api/Configuration/DashboardShellExtensions.cs`).
- **Single-origin invariant.** The served dashboard talks **only to the origin that served it**, so REST
  (`/api/v1/*`) and SignalR (`/hubs/*`) need **no CORS** for the served build. The CORS allow-list
  (`Cors:Origins`) exists only for other origins.
- **Public pages stay lightweight.** The song-request page, overlay/widget browser-source pages and the OAuth
  landing are plain assets/endpoints on the same host, so OBS and viewers hit `https://<bot>/overlay/...` or
  `https://<bot>/songs` with no app install.

#### 5.2 Edge/CDN on SaaS (Phase 2–3)

On `saas` the static bundle is identical. As the fleet grows, it is fronted by the reverse proxy and, at Phase 3, a
**CDN/edge cache** (§4). The SPA fallback and single-origin contract do not change. Self-host serves the bundle
straight from the api host (no CDN).

---

### 6. LAN discovery — smart listen-port handling + `_nomnomz._tcp` mDNS (P6)

Self-host binds a **loopback** listener the web dashboard talks to, then advertises it on the LAN so other clients
can find it with zero configuration. Two intertwined backend concerns: **how the port is chosen and kept
stable (§6.1)** and **how the bot is announced (§6.2)**. **Self-host does both; SaaS does neither** (it binds a
wildcard behind the operator's proxy and has no LAN to discover on).

#### 6.1 Smart listen-port handling + OAuth port lock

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
- **The UI doesn't care which number.** §6.2's mDNS advertises the **actual** bound port, so a client
  discovers the bot wherever it landed — the locked port only has to be **stable**, not a specific value.

#### 6.2 mDNS advertising — `_nomnomz._tcp` on the LAN

Clients on the LAN can browse `_nomnomz._tcp` (the web dashboard does not use it). **Self-host advertises; SaaS
does not.**

- **`MdnsAdvertiserHostedService`** — an `IHostedService` (Infrastructure) that, on self-host only, registers an
  mDNS/DNS-SD service of type **`_nomnomz._tcp`** on the local link, advertising the **bot's display name**
  (instance name), the **host/IP**, and the **resolved (locked) API port** (§6.1), with a TXT record carrying the **base path/scheme** and a
  short **`instance` id** (the `DeploymentProfile.InstanceId`, P.12) so a client can de-dupe and label
  the discovered bot. It re-announces on network-interface change and de-registers cleanly on shutdown.
- **Profile gate.** Registered **only** when `DeploymentProfileSnapshot.Mode` is `self_host_lite` /
  `self_host_full`; on `saas` the service is **not added** (a cloud bot has no LAN to be discovered on — there is no
  no-op shim to run, it simply isn't registered).- **Library.** A managed .NET mDNS/DNS-SD library — **Makaretu.Dns** (`Makaretu.Dns.Multicast`) — does the multicast
  announce/respond. It is the **one net-new dependency** this spec introduces; it loads **only in the self-host
  advertiser path** (not referenced on SaaS, and present in the `lite` binary because self-host is its whole reason
  to exist).

---

### 7. KEK bootstrap & secret custody — per profile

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

### 8. Migrate-on-boot & health — where they sit in the host

This spec doesn't redefine the migration discipline (`rollout-updates.md` §2 owns expand-contract + the two
provider sets + auto-migrate-under-`IRunOnceGuard`); it pins **where those steps sit in the run sequence** so the
distribution story is complete.

- **Auto-migrate on startup, under the guard.** Migrations run at §2 step 4 — **after** profile resolution + KEK
  bootstrap, **before** the host takes traffic. The **provider set is the resolved one** (Postgres for full/SaaS,
  SQLite for lite). On full/SaaS, `IRunOnceGuard` (pg advisory lock) ensures **exactly one** instance migrates while
  the others wait; on lite it's a no-op (one process). Because every migration is backward-compatible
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

### 9. Dependencies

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

### 10. Decisions (resolved)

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
   `/hubs`, `/health`, public-page roots) serve the Vue dashboard (from `wwwroot/`) from the api host; the
   lightweight public pages are API endpoints. The served dashboard is **single-origin** (no CORS for the
   first-party build). SaaS fronts the static bundle with the proxy/CDN at scale; the contract is
   unchanged.
4. **Self-host advertises on the LAN (P6).** `MdnsAdvertiserHostedService` announces **`_nomnomz._tcp`** (name +
   host + port + `instance`-id TXT) via **Makaretu.Dns** — registered **only** on self-host, **not added** on SaaS.5. **KEK custody: one adapter today, KMS later.** Every mode uses `local_aes` via `OsSecureStoreKeyVault`: the KEK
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

## rollout-updates

How NomNomzBot ships changes without downtime: rolling deploys, forward-only **expand-contract** database
migrations, **feature-flag staged rollout**, event-schema evolution via upcasters, and the **zero-friction path
for adding commands/actions**. This is a **rulebook** — it defines *process and discipline*, not new entities,
services, or events. Every mechanism it relies on already exists; this spec is the playbook that composes them.

Source of truth: `2026-06-16-deployment-profile.md` (the profile axis), `spec/scaling-qos.md` (stateless
instances, `IRunOnceGuard`), `spec/data-schema.md` (event-store) §3.6 (upcasters), `spec/backend-structure.md` §4–5
(auto-discovery, seed order), `spec/twitch-platform.md` (platform-conventions) §3.4 (`IFeatureFlagService`) + schema **P.12**
(`DeploymentProfile`) / **P.13** (`FeatureFlag` / `FeatureFlagOverride`), `spec/stream-admin.md` (the flag
admin write surface).

### 0. What this spec owns (and does not)

- **Owns:** the deploy sequence, the migration discipline, the staged-rollout playbook, the event-evolution
  rule, and the "how to add a command/action/projection" path. No schema, no interfaces, no events, no action
  keys.
- **Does not own (references only):** `IFeatureFlagService` + its evaluation precedence + caching
  (`platform-conventions.md` §3.4); the `FeatureFlag`/`FeatureFlagOverride` tables (P.13) + `FeatureFlagChangedEvent`
  (platform-conventions §2); the flag **admin write surface** + `featureflag:write` (stream-admin / Plane-C);
  `IEventUpcaster`/`IEventUpcasterRegistry` (event-store §3.6); the auto-discovery scan (backend-structure §4);
  `DeploymentProfile` (P.12); `IRunOnceGuard` (scaling-qos).

---

### 1. Deploy model — blue/green behind Caddy on compose, restart on desktop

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
  every migration is additive, so the previous release still runs (§2), the **old instances keep serving** throughout the rollover —
  that is what makes the roll zero-downtime.

---

### 2. Database migrations — forward-only, expand-contract

The schema evolves by the expand-contract (parallel-change) discipline, as a chain of **incremental migrations in
both assemblies**: Postgres in `NomNomzBot.Infrastructure` (`Platform/Persistence/Migrations`) and SQLite in the
separate `NomNomzBot.Migrations.Sqlite` project. The chain started from one greenfield `..._Initial` migration per
provider (2026-06-29, clean slate) and every change since is a new migration added to
**both** sets; this rule governs every change.

**The one rule: a migration must never break the currently-running code.** During a roll, old and new
instances run side by side against one database, so each migration is **additive, so the previous release still runs**.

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

### 3. Event-schema evolution — upcasters, never rewrite history

The `EventJournal` is permanent and append-only (`event-store.md`); a deploy must never rewrite old rows.

- **Additive payload change** (new optional field) — nothing to do; Newtonsoft tolerates missing/extra
  members, old rows deserialize fine.
- **Breaking payload change** — bump the event type's `EventJournal.EventVersion`, register an
  **`IEventUpcaster`** for `(EventType, FromVersion) → FromVersion+1` (event-store §3.6). The
  `IEventUpcasterRegistry` chains `v1 → … → vN` **on read**, so old rows keep their stored version and replay
  always sees the current shape. Upcasters are pure, registered via auto-discovery (§4), `Singleton`.

This is what lets a deploy change an event's shape without breaking replay or any projection.

---

### 4. Adding commands, actions, and projections — zero friction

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

### 5. Feature-flag staged rollout (playbook over `IFeatureFlagService`)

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

### 6. The release gate (what is enforced vs what is review-only)

Every release passes this gate before it rolls — the deploy-time complement to the per-slice green bar
(`scripts/slice-check.ps1`). **There is no single automated "release gate" job.** CI (`.github/workflows/ci.yml`) runs the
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
migrations on boot → wait for its `/health/ready` (old colour keeps serving on the additive schema; the
new colour waits as a standby, §1) → **stop the old colour** with a drain window → **post-deploy**, ramp the new
feature flags. A multi-replica fleet rolls one batch at a time (proxy drain + readiness gate). Desktop collapses
this to: stop → start (auto-migrate) → ramp.

---

### 7. Dependencies (from the stack doc)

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

### 8. Decisions (resolved)

1. **Compose deploys are blue/green behind Caddy** (`scripts/switchover.ps1`: idle colour up → its own
   `/health/ready` → old colour drained; `IActiveInstanceGate` keeps the overlap from double-reading chat);
   **multi-replica SaaS rolls** (drain + readiness-gated, over the stateless pool — NoMercy Labs only);
   **desktop is a single-process restart**. Conduit delivery is opt-in (`EventSub:Conduits:Enabled`, off by default).
2. **Forward-only expand-contract migrations** — additive per release, so the previous release still runs; destructive DDL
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

## scaling-qos

**Status:** Implementable spec. Code from this directly. **Every item below is a final, binding decision — nothing deferred.**
**Area:** horizontal/vertical scaling model · log-first command/event runtime · per-tenant fair work scheduling · distributed + per-tenant rate limiting · priority lanes · backpressure & load shedding · stateless chat transport · data-tier scaling. The cross-cutting QoS layer that guarantees no single request, channel, or workflow can saturate the system.
**Grounding:** `2026-06-16-deployment-profile.md` (the adapter axis) · `event-store.md` (log-first journal/projections) · `twitch-eventsub.md` (Conduits) · `twitch-helix.md` (`ITwitchRateLimiter`) · `commands-pipelines.md` (pipeline admission/watchdog/budgets) · `code-execution-sandbox.md` (`ScriptResourceBudget`) · `monetization-billing.md` (`TierLimit`).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, NO MediatR/Roslyn; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; Newtonsoft.Json for app JSON. Everything in this spec is **profile-adapter-selected** on the single `DeploymentProfile.Mode` axis (SaaS = Postgres/Redis/distributed; self-host = SQLite/in-process/single-node).

---

### 0. Decisions (all final, binding)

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

### 1. Runtime topology

Three logical tiers, all running the **same binary** (separable by role via config, not by code). The binary is stateless once conduit mode is on (`EventSub:Conduits:Enabled`, D2); until then each node also holds the per-owner EventSub WebSocket sessions:

1. **Edge tier (ingest + API).** Receives HTTP (REST), EventSub notifications (conduit shards when `EventSub:Conduits:Enabled` is on, otherwise the per-owner WebSocket sessions), inbound integration webhooks, and chat events. Does only: authenticate → authorize (Gate-1/Gate-2 or `IPlatformIamService`) → **append `CommandLogEntry`** → ACK. No business logic on the hot path. Scales linearly; behind the load balancer; no sticky sessions.
2. **Worker tier (log-first processors).** Pulls ready `CommandLogEntry` rows via `IFairWorkScheduler`, re-checks invariants, runs the action (pipeline engine, integrations, moderation, economy…), emits domain events, advances projections. Bounded by lane + per-tenant concurrency. Scales by adding workers.
3. **Data tier.** Postgres (primary + replicas), Redis (cluster), object storage (exports/artifacts). §8.

Singletons that must run once cluster-wide (conduit provisioner when conduit mode is on, retention sweep, expiry sweeps) acquire `IRunOnceGuard` (pg `try_advisory_lock` SaaS / no-op self-host) — never sharded, never duplicated.

---

### 2. Log-first command/event pipeline

#### 2.1 Entity — `CommandLogEntry` (schema addition, Domain O)

The durable intake record. Append-only; the worker tier's single source of work.

`Id bigint` PK **[APPEND-ONLY, monotonic]** · `BroadcasterId Guid?` (tenant; null = platform op) · `Lane string(10)` [VC:enum `WorkLane`] (`critical`|`standard`|`background`) · `Kind string(40)` (`chat_command`|`eventsub`|`api_mutation`|`webhook_in`|`scheduled`) · `PayloadJson text` **[VC:JSON]** · `SourceEventId Guid?` (FK→`EventJournal.EventId` when raised from an event) · `IdempotencyKey string(120)?` (Unique-filtered) · `Status string(12)` [VC:enum] (`pending`|`claimed`|`done`|`failed`|`dead`) · `Attempts int` · `ClaimedByNode string(64)?` · `ClaimedAt timestamp?` · `VisibleAt timestamp` (delay/retry backoff; index) · `CreatedAt`. **Indexes:** `(Status, Lane, VisibleAt)` (claim scan), `(BroadcasterId, Status)` (fair-share count), partial-unique `(IdempotencyKey) WHERE IdempotencyKey IS NOT NULL`.

> **Relationship to `EventJournal`.** `CommandLogEntry` is the **intake/work** log (commands awaiting processing); `EventJournal` (`event-store.md`) is the **outcome/fact** log (what happened, for replay/projection). A processed command emits one or more journaled events. Replay rebuilds projections from `EventJournal` only; `CommandLogEntry` rows are pruned by retention after `done`.

#### 2.2 `ICommandLog` — append + claim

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

#### 2.3 Worker host — `LogProcessorHostedService`

One `IHostedService` per node; runs `WorkerCount` (config) concurrent loops **per lane** (critical loops > standard > background). Each loop: `ClaimAsync(lane)` → dispatch to the registered `ICommandHandler` for `Kind` → `CompleteAsync`. Fail-closed: an unhandled `Kind` ⇒ `CompleteAsync(Retryable:false)` → dead-letter. Re-checks invariants (permission still valid, queue still open, balance still sufficient) **at processing time**, since state may have changed since append (D1).

---

### 3. Per-tenant fair work scheduling

#### 3.1 `IFairWorkScheduler`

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

#### 3.2 Per-tenant concurrency caps (tier-weighted)

Max concurrent `claimed` entries per tenant per lane. Per D11 this is a **safety baseline (no hosted tenant may exceed it) plus tier-scaled headroom** (`base` < `pro` < `premium`). A tenant at its cap is skipped by `NextTenantsAsync` until a slot frees. From `IBillingService.GetEntitlementAsync` (`monetization-billing.md`); `TierLimit` key **`worker_concurrency`**:

| Tier | `worker_concurrency` (concurrent claimed entries) |
|---|---|
| Base | 5 |
| Pro | 15 |
| Premium | 40 |
| Self-host | `-1` (unlimited — single tenant, host-sized pool) |

Global ceiling = `Scaling:WorkerCount × NodeCount`; the fair scheduler distributes it. Critical lane reserves `Scaling:CriticalReserveFraction = 0.5` of slots so chat/mod latency is never blocked by a `background` storm.

---

### 4. Rate limiting — `IRateLimiter`

#### 4.1 Interface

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

#### 4.2 Outbound — global Helix coordination

The Twitch Helix limit is **per client-id (≈800 points / 60 s)**, shared by every channel. `ITwitchRateLimiter` (`twitch-helix.md`) becomes a **thin caller of `IRateLimiter`** on SaaS (Redis), in-process on self-host:

- **Global bucket** `helix:app` — `Limit = 720` (90 % of 800, headroom), `Window = 60s`. Every Helix call acquires here.
- **Per-channel sub-budget** `helix:ch:{broadcasterId}` — `Limit = max(8, floor(720 / activeChannels))`, `Window = 60s`. Caps any one channel's share so it cannot drain the global bucket or trip a 429 for others. `activeChannels` recomputed each minute from `IChannelRegistry`.
- **Priority:** `TwitchCallPriority.UserTriggered` calls acquire ahead of `Background` (two-band wait queue inside `TwitchRateLimiter`). A real 429 → exponential backoff + `TwitchHelixRateLimitedEvent(WasHardLimited:true)`.

#### 4.3 Inbound — per-tenant tier-weighted buckets

Applied at the edge (D1) before append. Over-limit ⇒ `429` + `Retry-After`. Per D11 each row is a **safety baseline (applies to every hosted tenant) plus tier-scaled headroom** (`base` < `pro` < `premium`); self-host is host-sized (`-1`, single tenant). `TierLimit` keys; buckets `in:{scope}:{broadcasterId}`:

| Scope (`TierLimit` key) | Base | Pro | Premium | Self-host | Window |
|---|---|---|---|---|---|
| `rate_api_per_min` | 300 | 1 200 | 3 000 | `-1` | 60 s |
| `rate_command_per_min` | 120 | 600 | 2 000 | `-1` | 60 s |
| `rate_webhook_in_per_min` | 300 | 1 200 | 6 000 | `-1` | 60 s |
| `rate_song_request_per_min` | 30 | 60 | 120 | `-1` | 60 s |

`-1` ⇒ `IRateLimiter` short-circuits `Allowed=true` (self-host, single tenant). Platform/IAM endpoints are exempt (operator plane).

---

### 5. Backpressure & load shedding

Continuous, automatic, three-stage — driven by two live signals: **lane depth** (`COUNT(*) WHERE Status=pending` per lane, cached 1 s) and **worker saturation** (`claimed / capacity`).

| Stage | Trigger (high-water) | Action | Recovery (low-water) |
|---|---|---|---|
| **Green** | saturation < 0.85 | normal — all lanes drain | — |
| **Amber** | saturation ≥ 0.85 **or** `critical` depth > 1 000 | `background` lane paused (projection rebuilds, analytics, retention defer); standard + critical unaffected | saturation < 0.70 |
| **Red** | saturation ≥ 0.95 **or** `critical` depth > 5 000 | shed: tenants beyond their fair share get `standard` work deferred; **inbound 429** for any tenant over its §4.3 bucket; critical still drains (its reserved fraction, §3.2) | saturation < 0.80 |

Thresholds are `Scaling:Backpressure:*` config. State (`green`/`amber`/`red`) is published to `IEventBus` (`SystemPressureChangedEvent`) and the admin dashboard. **Critical lane is never shed** — chat replies and moderation actions always process; their reserved slots (§3.2) guarantee it. No request type ever blocks the synchronous append path (it is a single bounded INSERT).

---

### 6. Chat transport — `IChatProvider` / `IChatPlatform` / `ChatPlatformRouter`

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

### 7. Data-tier scaling

- **`IReadDbContext`** — a read-only `DbContext` bound to the **Postgres read-replica** connection (SaaS) / the same SQLite file (self-host). All projection reads, dashboard queries, leaderboards, and list endpoints use `IReadDbContext`; writes use `IApplicationDbContext` (primary). Reads scale with replicas; the primary handles only writes + the log append.
- **Event journal partitioning** — `EventJournal` and `CommandLogEntry` are **range-partitioned monthly** on `CreatedAt` (Postgres declarative partitioning, SaaS); old partitions detached/archived by retention (`gdpr-crypto.md` `IRetentionService`). Self-host (SQLite) is unpartitioned (single streamer volume is small).
- **Redis cluster** — cache (`ICache`), rate buckets (§4), fair-scheduler in-flight counters (§3), pub-sub (`RedisEventBus`). Keys are tenant-prefixed; no cross-slot multi-key ops.
- **Connection pooling** — `Scaling:Db:MaxPool` (default 100/node), `Scaling:Redis:MaxPool` (default 50/node), Npgsql multiplexing on.

---

### 8. Per-unit resource budgets — `LimitedResourceRegistry` (as shipped)

This subsystem owns the *between-tenant* fairness (§3–§5); the *within-unit* ceilings on countable/meterable resources are owned by one declaration point, `LimitedResourceRegistry` (`NomNomzBot.Application/Contracts/Billing/`). Every limited resource declares a **key** and a **`ResourceClass`**, and the class — not the resource's identity — decides whether it ever carries a tier ceiling. This is the design's core, driven by the owner's binding governance: **limits exist to recover real marginal cost, never to manufacture upsell pressure.**

#### 8.1 The two `ResourceClass` values

- **`NEAR_FREE`** — the resource is one cheap DB row (commands, timers, event responses, response variations). It gets a **generous safety floor against abuse** and **never a paid ceiling**. Advertising a paid gate on a resource that costs the platform nothing to serve is a thing this project does not ship. The billing seeder no longer writes per-tier rows for `NEAR_FREE` keys (12 rows removed) — the tier catalogue no longer advertises a limit nothing enforces.
- **`COST_DRIVING`** — the resource maps to a real bill, so it is **tier-scaled** (`base` < `pro` < `premium`, D11): `tts_max_characters`, `sandbox_exec_ms`, `sound_clip_storage_bytes`, `channel_asset_storage_bytes`. These read the same `TierLimit` rows as §3.2/§4.3, sourced from `IBillingService.GetEntitlementAsync` (`monetization-billing.md`).

`[CountedResource]` marks the entities that count against a registry key. A **reflection guard** fails the build when a `[CountedResource]`-marked entity has no matching registry entry — the resource inventory is enumerated structurally off the codebase, never from a hand-maintained list, so a new countable entity cannot silently ship unmetered.

#### 8.2 Enforcement path — one method, write and read agree

Enforcement happens at the **write path** through `IResourceQuotaService.GetCurrentCountAsync`, and `GET /api/v1/billing/usage` (Gate-2 `billing:read`) **reports through the same method** — the number a user is shown can never disagree with the number that refuses them. The storage write paths (sound clips, channel assets) are wired to the same service, with a **per-file size cap kept as an abuse guard that survives any tier** (it is not a `TierLimit` row — it applies uniformly).

**Self-host enforces only the safety baseline** (the `NEAR_FREE` abuse floor, and the `COST_DRIVING` per-execution/per-file guards) — **never a commercial ceiling** — because self-host runs on the operator's own hardware and there is no bill to protect.

#### 8.3 Explicitly not metered (known gaps, not oversights)

- **Bandwidth / egress** — no request-byte counter exists anywhere in the stack. Not metered.
- **Retained `EventJournal` rows** — no retention policy exists to hang a limit on (§7 partitioning is storage layout, not a retention/eviction policy). Not metered.

Both are recorded here as known gaps rather than implied coverage; closing either is a separate, undecided piece of work with no fork to resolve today.

#### 8.4 Dashboard surface

The dashboard's resource-limits section renders "X of Y used" from real counts returned by `GET /api/v1/billing/usage`. `NEAR_FREE` floors render as **abuse guards with no upgrade prompt** (there is nothing to upgrade). Create surfaces disable at-limit **with the reason** and warn when approaching the limit. A missing/failed usage report **never blocks a create** — it fails open, consistent with the platform's backpressure posture (§5: no request type blocks on a non-critical dependency being unavailable).

#### 8.5 Still owned by their subsystems

The following remain **mandatory prerequisites** of this design, owned and detailed by their own specs; this section only states how they plug into `LimitedResourceRegistry`'s class split:

- **Pipeline** (`commands-pipelines.md` §3.3): per-channel + global concurrency admission, wall-clock-including-host watchdog, host-call budget, step-count cap, cumulative `Wait` cap. A runaway workflow self-terminates. Not a `LimitedResourceRegistry` key — an admission control, not a count.
- **Sandbox** (`code-execution-sandbox.md`): `ScriptResourceBudget` (CPU/mem/wall-clock), distributed admission, egress caps. A runaway `run_code` self-terminates. `sandbox_exec_ms` is `COST_DRIVING` (§8.1) — both the `TierLimit` quota and the per-execution `ScriptResourceBudget` scale with tier; self-host is host-sized (`-1` quota, budget from detected host capacity). The per-execution clamp values and the reserve-then-settle metering remain owned by `code-execution-sandbox.md` / `custom-code.md`.
- **Webhooks** (`webhooks.md`): payload size cap, pre-resolution rate limit (an `IRateLimiter` caller, §4), retry/dead-letter, self-amplification guard.
- **Regex** (`commands-pipelines.md` §6.4): `NonBacktracking` + ~50 ms match timeout.

A single request/workflow is bounded by these; a single channel is bounded by §3.2 caps + §4.3 buckets + §8's resource registry; the platform is bounded by §5 backpressure. The layers compose — no escape hatch.

---

### 9. DI registration & profile adapters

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

### 10. Dependencies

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

## backend-structure

**Area:** where every backend artifact lives, how it is discovered, and the line between the protected engine and editable content. There is exactly **one** home for each thing — never "it could also go here." This is the rulebook the cleanup fleet and every contributor follow.

**Applies to:** `server/src` (the five .NET projects: the four layers plus `NomNomzBot.Migrations.Sqlite`). The frontend is `dashboard/` (see `frontend-vue-foundation.md`).

**Conventions:** file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; one public type per file; **namespace == folder path**; PolyForm Noncommercial license header on every file. Namespace root is `NomNomzBot.*` everywhere.

---

### 0. Decisions (binding)

- **D1 — Project = layer.** `Domain ← Application ← Infrastructure ← Api`; dependencies point **inward only**. Domain references nothing outward.
- **D2 — Module-first inside every layer.** Organize by domain module — `<Module>/<ArtifactType>/` — never by provenance. **Banned folder names:** `General`, `Application` (as a folder under Infrastructure), `Misc`, `Helpers`, `Utils`, `Common` dumping-grounds, `Stubs`, `Generated`.
- **D3 — Closed artifact taxonomy (§2).** Every file is one of the listed artifact types; each type has exactly one folder pattern and one base type/marker. Learn the table once → you always know where a thing goes and where to find it.
- **D4 — Engine vs feature, by location.** `Infrastructure/Platform/` is the engine (internal, rarely changes); the named domain modules are user-facing. The split is legible from the path — **no markers, no annotations, no separate assembly**.
- **D5 — Auto-discovery.** Every pluggable artifact self-registers by **assembly scan** at startup. No manual DI list, no `switch`, no hand-maintained registry.
- **D6 — Content is data.** Shipped-but-editable defaults (built-in commands, event responses, platform-content templates, first-party widgets, reference catalogues) live in `Infrastructure/Content/` as `ISeeder` definitions, never hard-coded in the engine.
- **D7 — One pipeline.** Pipeline **contracts** in `Application/Abstractions/Pipeline/`; the **single** `PipelineEngine` and **every** concrete action in Infrastructure. The current duplicate engine + two-layer action split is deleted.
- **D8 — Scaffolds, not Roslyn.** `dotnet new` templates (one per artifact type) drop a new file in its correct home with header + base type pre-filled.

---

### 1. The five projects

| Project | Holds | Depends on |
|---|---|---|
| `NomNomzBot.Domain` | Entities, value objects, domain events, enums, domain-owned interfaces. No external references. | — |
| `NomNomzBot.Application` | Service interfaces, DTOs, abstraction contracts (pipeline, eventing). Use-case orchestration. | Domain |
| `NomNomzBot.Infrastructure` | Engine (`Platform/`) + feature module implementations + `Content/`. EF, Twitch, transports, jobs, projections. | Application, Domain |
| `NomNomzBot.Api` | Controllers, hubs, middleware, request/response contracts. | Infrastructure, Application, Migrations.Sqlite |
| `NomNomzBot.Migrations.Sqlite` | The **SQLite** EF migration set (`self_host_lite`): `Migrations/` + `SqliteDesignTimeDbContextFactory`. It is a separate assembly so the Postgres set and the SQLite set never share a snapshot. | Infrastructure |

**Two migration sets, always both.** The PostgreSQL set lives in `Infrastructure/Platform/Persistence/Migrations/`; the SQLite set lives in `NomNomzBot.Migrations.Sqlite/Migrations/`. Every model change lands in **both** — a SQLite-only migration passes local tests and breaks `self_host_full`/`saas`. Prove it with `scripts/migration-check.ps1`; the rule and the exact `dotnet ef` commands are in `.claude/docs/reference/backend-architecture.md` (*Migrations (two sets)*), and `PendingModelChangesGuardTests` guards the Postgres set.

---

### 2. The artifact taxonomy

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

### 3. Module map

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

### 4. Auto-discovery (D5)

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

### 5. Content layer (D6)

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

#### 5.1 Seed ordering contract

Reference data has real FK dependencies (a child table's rows can't be written before the parent's), so seeding is **ordered**, never registration-order. Each `ISeeder` declares its own position via an `int Order` member; the marker stays the discovery hook (§4) and `Order` stays the execution hook — no attribute, consistent with the scan-by-interface convention:

```csharp
public interface ISeeder
{
    int Order { get; }                                  // ascending; ties run in any order
    Task SeedAsync(CancellationToken ct = default);     // idempotent: upsert by natural key
}
```

The seed runner discovers every `ISeeder` (§4 scan), sorts by `Order` ascending, and runs them **sequentially inside one `IUnitOfWork` transaction** — all-or-nothing, rollback on any failure. Every seeder is **idempotent** (upsert by natural key), so re-runs and the single-fire startup seed are both safe. **Rule:** a seeder MUST order *after* every seeder whose rows it FK-references.

#### 5.2 Canonical seed order (low → high)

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

### 6. Pipeline placement (D7) — resolves the current duplication

| Piece | Home |
|---|---|
| Contracts (`ICommandAction`, `IConditionEvaluator`, `PipelineDefinition`, `PipelineContext`) | `Application/Abstractions/Pipeline/` |
| The **one** `PipelineEngine` + registry | `Infrastructure/Platform/Pipeline/` |
| Core actions (`SetVariable`, `Stop`, `Wait`, `RandomResponse`) | `Infrastructure/Platform/Pipeline/CoreActions/` |
| Side-effecting actions | `Infrastructure/<Module>/PipelineActions/` — `SendMessage`→Chat, `Ban`/`Timeout`/`DeleteMessage`→Moderation, `Music*`→Music, `Shoutout`→Stream |

The duplicate `Application/Services/Pipeline/PipelineEngine` and the duplicated `SendMessage`/`SetVariable`/`Stop` actions are **deleted**; one engine, one home per action.

---

### 7. `make:` scaffolds (D8)

A `dotnet new` template per artifact type (`nomnomz-command`, `nomnomz-action`, `nomnomz-handler`, `nomnomz-job`, `nomnomz-projection`, `nomnomz-service`, `nomnomz-entity`). Each takes `--module` and emits the file in its canonical folder with the license header, file-scoped namespace, and base type filled in. No Roslyn — plain templating.

---

### 8. Migration map (current → target) — the cleanup fleet's input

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

### 9. Linting the rule

`taxonomy-linter` (read-only, also a CI gate) fails the build when a file violates the taxonomy: a banned folder name (§D2), an artifact whose folder doesn't match its base type (§2), a second `PipelineEngine`, a manual DI registration of a scannable type, or a namespace that doesn't equal its folder path. The rulebook is therefore enforced, not just documented.

## marketplace

**Sources of truth:** Streamer.bot's import/export ecosystem (portable shareable bundles — the ecosystem reference; we use **ZIP files with a standard per-type schema**, not opaque strings). Corpus: `commands-pipelines.md` (`Pipeline`/`Command` definitions — the primary shareable; `ICommandAction` types incl. `run_code`); `code-execution-sandbox.md` / `custom-code.md` (imported `run_code` scripts stay sandboxed + disabled-until-enabled); `widgets-overlays.md` (`WidgetConfig` + widget assets); `sound-system.md` (`SoundClip`); `custom-events.md` (`CustomDataSource`, minus secrets); `gdpr-crypto.md` (strip secrets/PII on export); `platform-conventions.md` (`IDeploymentProfileService` for the marketplace URL, `IFieldCipher`); `scaling-qos.md` (`IRateLimiter`); locked schema `2026-06-16-database-schema.md` (Domain H — automation-content management). The **marketplace service** (hosted catalog + vetting + storage) is a separate NoMercy-hosted component; this spec defines the **bot's** local import/export + its marketplace **client**, and the marketplace **API contract** the client depends on.
> **Why.** Sharing setups is Streamer.bot's biggest network effect. The owner's decision: a **NoMercy-hosted marketplace** where creators publish features the community installs, **security-vetted** before listing — and the portable artifact is a **ZIP file following a standard schema per export type**. Crucially, ZIP import/export works **standalone** (paste/share a ZIP anywhere; self-host installs it with **zero NoMercy infra**), so the hosted marketplace is the curated, vetted discovery layer on top — consistent with the "direct-connect, no central broker" principle. The bot is always a *client* of the marketplace (browse/install/publish); the marketplace service runs separately on NoMercy infra.

---

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Portable artifact = a ZIP with a standard schema per type.** A bundle ZIP = `/manifest.json` (`BundleManifest`: schemaVersion, metadata, author, license, `items[]`, `dependencies[]`) + per-type entries (`/pipelines/*.json`, `/commands/*.json`, `/widgets/<key>/*`, `/sounds/*` + meta, `/assets/*` (media asset metadata + payload), `/custom-data-sources/*.json`). Each exportable type has a **versioned export contract** (`PipelineExport`, `CommandExport`, `WidgetExport`, `SoundExport`, `AssetExport`, `CustomDataSourceExport`, plus the parity types in §8); validation = deserialize into the typed contract + validate (no JSON-Schema engine dep). A bundle may hold **many** items + their dependency graph (a "pack"). |
| D2 | **Secrets/PII stripped on export.** Exports carry **definitions/config + assets only** — never tokens, AEAD secrets, API keys, per-viewer data, or overlay/automation tokens. Secret-requiring fields (e.g. a `CustomDataSource` auth) export **empty**; the importer fills them. Enforced in the export mappers (allowlist of exportable fields), not by scrubbing afterward. |
| D3 | **Local import/export needs zero infra.** `Export` produces a ZIP download; `Import` validates + installs a ZIP upload. Both work fully offline (share ZIPs over Discord/gist/anywhere). The marketplace is **optional** on top. |
| D4 | **Imported code is sandboxed + disabled-until-enabled.** Any `run_code` action in an imported pipeline lands in the `code-execution-sandbox.md` runtime AND **disabled**, requiring an explicit owner enable before it can run. Imported pipelines with destructive actions (ban/timeout/etc.) are bound by the **importer's own runtime roles** (no privilege is imported). Import surfaces a **capability summary** (what the bundle's pipelines can do) before install. |
| D5 | **Hosted marketplace, security-vetted.** Publishing pushes a bundle to the marketplace service, which enters a **security-review queue** (automated scan — flags `run_code`, `http_request`/`send_webhook` egress, destructive actions, widget code, and verifies no secrets — plus human approval for risky content); only **approved** bundles are listed. The bot client sees submission status (`pending`/`approved`/`rejected` + reason). Vetting + catalog + storage run on NoMercy infra (separate service); the bot only calls its API. |
| D6 | **Installs are tracked for update/uninstall.** `InstalledBundle` (H.11) records what was installed (source, version, the created entity ids), so a bundle can be **updated** (re-import a newer version) or **uninstalled** (remove its entities). Conflict policy on import: `rename` (default) \| `overwrite` \| `skip`. |
| D7 | **Marketplace URL is configurable, default = the NoMercy public marketplace.** Self-host points at it opt-in (direct-connect, like any backend URL); browse/install is free, publishing requires a signed-in account on the marketplace. Schema delta **H.11 `InstalledBundle`** only (the catalog lives in the separate marketplace service). |

---

### 1. Entities

Domain H. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`InstalledBundle`** | **H.11 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(150)`; `Source string(20)` **[VC:enum]** (`local`\|`marketplace`); `MarketplaceItemId string(64)?` (null for local ZIPs); `Version string(40)`; `Author string(100)?`; `License string(40)?`; `ManifestJson text` **[VC:JSON]** (the `BundleManifest`); `InstalledEntityIdsJson text` **[VC:JSON]** (`{ type → Guid[] }` — for update/uninstall); `InstalledByUserId Guid` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Source, MarketplaceItemId)` (one install per marketplace item; local installs use `Id`). |

The marketplace **catalog/listings/reviews** are **not** in the bot schema — they live in the separate marketplace service.

---

### 2. Domain events

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record BundleInstalledEvent : DomainEventBase
{
    public required Guid InstalledBundleId { get; init; }
    public required string Name { get; init; }
    public required string Source { get; init; }   // local | marketplace
    public required IReadOnlyList<string> Capabilities { get; init; } // capability summary (D4)
}
```

(Uninstall is ordinary CRUD; publish status is polled from the marketplace, not journaled here.)

---

### 3. Service interfaces

Namespace `NomNomzBot.Application.Marketplace`. `Task<Result<T>>`. Impl in `NomNomzBot.Infrastructure/Marketplace/`.

```csharp
public interface IBundleExportService
{
    // Export the requested entities → a ZIP (manifest + per-type entries + assets), secrets stripped (D2).
    Task<Result<Stream>> ExportAsync(Guid broadcasterId, ExportRequest request, CancellationToken ct = default);
}

public interface IBundleImportService
{
    // Parse + validate a ZIP without installing: returns the manifest, the capability summary, and any issues.
    Task<Result<BundleInspection>> InspectAsync(Guid broadcasterId, Stream zip, CancellationToken ct = default);
    // Install: creates the entities (run_code disabled per D4), records an InstalledBundle, emits BundleInstalledEvent.
    Task<Result<InstalledBundleDto>> ImportAsync(Guid broadcasterId, Guid actorUserId, Stream zip, ImportConflictPolicy policy, CancellationToken ct = default);

    Task<Result<IReadOnlyList<InstalledBundleDto>>> ListInstalledAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> UninstallAsync(Guid broadcasterId, Guid installedBundleId, Guid actorUserId, CancellationToken ct = default);
    // Real, counted uninstall preview (S-CONSEQ): what the uninstall removes, per kind, by name (see §8 addendum).
    Task<Result<BlastRadiusDto>> GetUninstallBlastRadiusAsync(Guid broadcasterId, Guid installedBundleId, CancellationToken ct = default);
}

// Client of the separate, NoMercy-hosted marketplace service (browse/install/publish).
public interface IMarketplaceClient
{
    Task<Result<PagedList<MarketplaceItemDto>>> SearchAsync(MarketplaceQuery query, CancellationToken ct = default);
    Task<Result<MarketplaceItemDto>> GetItemAsync(string itemId, CancellationToken ct = default);
    Task<Result<Stream>> DownloadAsync(string itemId, CancellationToken ct = default);          // → the bundle ZIP (then ImportAsync)
    Task<Result<PublishSubmissionDto>> PublishAsync(Guid broadcasterId, Stream zip, PublishMetadata metadata, CancellationToken ct = default); // enters vetting
    Task<Result<PublishSubmissionDto>> GetSubmissionAsync(string submissionId, CancellationToken ct = default); // pending|approved|rejected
}

public sealed record ExportRequest(IReadOnlyList<ExportItemRef> Items, BundleMetadata Metadata);
public sealed record ExportItemRef(string Type, Guid Id);   // Type: pipeline|command|widget|sound|asset|custom_data_source (+ the §8 parity types)
public sealed record BundleInspection(BundleManifest Manifest, IReadOnlyList<string> Capabilities, IReadOnlyList<string> Issues);
public enum ImportConflictPolicy { Rename, Overwrite, Skip }
public sealed record InstalledBundleDto(Guid Id, string Name, string Source, string? MarketplaceItemId, string Version, DateTime InstalledAt);
public sealed record MarketplaceItemDto(string ItemId, string Name, string Author, string Version, string Summary, IReadOnlyList<string> Capabilities, double Rating, long Installs);
public sealed record PublishSubmissionDto(string SubmissionId, string Status, string? ReviewNote);
```

The **standard export contracts** (`PipelineExport`, `CommandExport`, `WidgetExport`, `SoundExport`, `CustomDataSourceExport`, `BundleManifest`) live in `NomNomzBot.Application/Contracts/Marketplace/`, each `SchemaVersion`-stamped; export maps entity→contract through an allowlist (D2), import maps contract→entity, resolving `dependencies[]` topologically.

---

### 4. The marketplace API contract (what `IMarketplaceClient` depends on)

The NoMercy-hosted marketplace service exposes (the bot is a client; full service build is separate scope): `GET /v1/items?q&type&page` (search approved listings) · `GET /v1/items/{id}` (detail) · `GET /v1/items/{id}/download` (the ZIP) · `POST /v1/publish` (multipart ZIP + metadata → a submission entering **vetting**) · `GET /v1/submissions/{id}` (status). Auth: the publisher's marketplace account token (the bot stores it vaulted per `gdpr-crypto.md`); browse/download are public. Vetting (automated scan + human approval, D5) is internal to the service.

---

### 5. REST surface

Controller `BundlesController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/bundles")]`, and `MarketplaceController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/marketplace")]` (AS-BUILT: channel-routed like every management controller — the explicit-target tenant convention). `[Authorize]`; Gate-2 keys. Paths below are relative to `/api/v1/channels/{channelId}`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| POST | `/bundles/export` | `ExportRequest` | ZIP (`application/zip`) | management / Editor · `bundles:export` |
| POST | `/bundles/inspect` | multipart ZIP (`file`) | `StatusResponseDto<BundleInspection>` | management / Editor · `bundles:import` |
| POST | `/bundles/import` | multipart ZIP (`file`) + `?policy=` (default `Rename`) | `StatusResponseDto<InstalledBundleDto>` | management / Editor · `bundles:import` |
| GET | `/bundles/installed` | — | `StatusResponseDto<IReadOnlyList<InstalledBundleDto>>` | management / Moderator · `bundles:read` |
| GET | `/bundles/installed/{id}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `bundles:read` |
| DELETE | `/bundles/installed/{id}` | — | `StatusResponseDto<bool>` | management / Editor · `bundles:import` |
| GET | `/marketplace/items` | `PageRequestDto` + `type`, `tags` | `PaginatedResponse<MarketplaceItemDto>` | management / Moderator · `bundles:read` |
| GET | `/marketplace/items/{itemId}` | — | `StatusResponseDto<MarketplaceItemDto>` | management / Moderator · `bundles:read` |
| POST | `/marketplace/items/{itemId}/install` | `{ policy }` | `StatusResponseDto<InstalledBundleDto>` | management / Editor · `bundles:import` |
| POST | `/marketplace/publish` | multipart ZIP + `MarketplacePublishForm` | `StatusResponseDto<PublishSubmissionDto>` | management / Broadcaster · `bundles:publish` |
| GET | `/marketplace/submissions/{submissionId}` | — | `StatusResponseDto<PublishSubmissionDto>` | management / Broadcaster · `bundles:publish` |
| GET | `/marketplace/publisher-token` | — | `StatusResponseDto<MarketplacePublisherStatusDto>` (`HasToken`; the token is never readable) | management / Broadcaster · `bundles:publish` |
| PUT | `/marketplace/publisher-token` | `{ token }` | `StatusResponse` (no payload) | management / Broadcaster · `bundles:publish` |
| DELETE | `/marketplace/publisher-token` | — | `StatusResponse` (no payload; idempotent) | management / Broadcaster · `bundles:publish` |

Seed in `roles-permissions.md`: **`bundles:read`** (Moderator 10, `Low`), **`bundles:export`** + **`bundles:import`** (Editor 30, `Low` — imported code is sandboxed+disabled, destructive actions bound by the importer's runtime roles, D4), **`bundles:publish`** (Broadcaster 40, `Low`).

---

### 6. DI & testing

`NomNomzBot.Infrastructure/Marketplace/DependencyInjection.cs` (`AddMarketplace()`): `IBundleExportService`→`BundleExportService` (Scoped); `IBundleImportService`→`BundleImportService` (Scoped); `IMarketplaceClient`→`HttpMarketplaceClient` (Scoped, base URL from `IDeploymentProfileService.Current`/config, default = the NoMercy public marketplace); `InstalledBundleRepository` (Scoped). Import resolves dependencies topologically, creates entities via the owning services (so each entity's own validation runs), and registers `run_code` scripts disabled (D4). Rate-limited via `IRateLimiter` (import/publish buckets).

**Tests (prove behavior):** export of a pipeline that references a sub-pipeline + a widget produces a ZIP whose `manifest.json` lists all three with the dependency edges, and the exported JSON contains **no** secret/token field (a connection's auth exports empty); round-trip (export→import into a clean channel) recreates the entities with equivalent config and a fresh id set; importing a bundle whose pipeline has a `run_code` action installs it **disabled** and the `BundleInspection.Capabilities` lists "executes custom code"; conflict policy `skip` leaves an existing same-named command untouched while `overwrite` replaces it; uninstall removes exactly the `InstalledEntityIds` and the `InstalledBundle` row; a malformed/oversized ZIP or an unknown `schemaVersion` is rejected by `InspectAsync` with issues and **nothing is created**; `IMarketplaceClient.PublishAsync` returns a `pending` submission and `GetSubmissionAsync` reflects approval/rejection; install-from-marketplace downloads the ZIP and runs the same import path (dedup via the `(BroadcasterId, Source, MarketplaceItemId)` unique key on re-install → update, not duplicate).

---

### 7. Decisions (resolved)

ZIP bundles with a versioned per-type export contract (D1); secrets/PII stripped on export via field allowlist (D2); local import/export works zero-infra (D3); imported code sandboxed + disabled-until-enabled, no privilege imported, capability summary shown (D4); hosted marketplace with security vetting, bot is a client (D5); installs tracked for update/uninstall + conflict policy (D6); configurable marketplace URL defaulting to the NoMercy public marketplace, schema delta **H.11 `InstalledBundle`** only — catalog lives in the separate marketplace service (D7).

---

### 8. As-built notes (2026-07-17 — local bundle half shipped)

- **Routes are channel-routed:** `api/v1/channels/{channelId}/bundles/...` (the explicit-target tenant
  convention every management controller follows), not the bare `/bundles` shown in §5.
- **Command export allowlist = the `CreateCommandDto` surface** (name/tier/minPermissionLevel/
  templateResponse(s)/cooldowns/description/aliases + isEnabled + the `PipelineName` link).
  PrefixMode/MatchMode/CustomPrefix/UserCooldownSeconds are not portable yet — the module create API
  does not accept them.
- **Pipelines export the builder `GraphJsonCache` document** (the persisted authoring truth); the
  normalized `PipelineStep` rows are not separately exported.
- **A command's pipeline is auto-pulled into the bundle** with a `pipeline:<name>` dependency edge in
  the manifest.
- **Sound clips export their audio bytes** (sibling ZIP entry) and re-upload through
  `ISoundClipService.UploadAsync` on import so probing/validation re-run; bounded by the 20 MB
  bundle cap enforced at inspect AND import.
- **Rename policy semantics:** slug-typed names (command/sound/custom-data-source) suffix
  `-bundle`/`-bundle-N`; free-text names (pipeline/widget) suffix ` (bundle)`/` (bundle N)`; the base
  is trimmed to fit the column. Import is all-or-nothing — a mid-import failure rolls back everything
  created.
- **Capability summary** = a quoted-token scan of the graph JSON against a fixed action→capability
  catalog (`BundleConventions.ActionCapabilities`) + per-type flags (widgets, sounds, data sources).
- **DI is convention-bound** (`I<X>Service` scan); the spec's `AddMarketplace()` module,
  `InstalledBundleRepository`, and the import/publish rate-limit buckets are deferred to the
  marketplace-client slice. `bundles:publish` is already seeded (Broadcaster); its route ships with
  that slice.
- **`BundleInstalledEvent` is a sealed class** (the house domain-event style), not a record.

#### §8 addendum — hosted-client slice (2026-07-17)

- `MarketplaceController` is channel-routed (`channels/{channelId}/marketplace/...`) like Bundles;
  routes: GET `items`, GET `items/{itemId}`, POST `items/{itemId}/install`, POST `publish`,
  GET `submissions/{submissionId}`, PUT/DELETE `publisher-token`.
- `GetSubmissionAsync` takes `broadcasterId` too (the status read needs the channel's publisher
  token); `MarketplaceItemDto` adds `Type` + `Tags` (the browse filters need them).
- **Publisher token custody = `IIntegrationTokenVault`** (provider `marketplace`, account sentinel
  `publisher`) — the designated provider-token seam over `ITokenProtector`; NO new table. Write-only
  PUT/DELETE + `hasToken` status; plaintext opens only for the outbound bearer.
- **Marketplace-install identity:** `IBundleImportService.ImportAsync` gained optional
  `marketplaceItemId`; non-null re-install deletes the previous version's entities through the shared
  uninstall path and REWRITES the same `InstalledBundle` row — the partial unique index never sees a
  duplicate (update, not pile-up).
- **Base URL** = the `Marketplace:Url` option (default `https://marketplace.nomnomz.bot`);
  `IDeploymentProfileService` exposes no marketplace field (spec §6 revised). Empty URL →
  `MARKETPLACE_UNAVAILABLE`, zero requests. Named clients: 10 s browse/status, 60 s
  download/publish; download/publish capped 20 MB; publish inspects the ZIP locally and refuses
  `BUNDLE_INVALID` before any byte leaves the box.
- **Wire API (defined here, versioned):** GET `/v1/items?q&type&tags&page&pageSize`,
  GET `/v1/items/{id}`, GET `/v1/items/{id}/download`, POST `/v1/publish` (multipart metadata+bundle,
  Bearer), GET `/v1/submissions/{id}` → `{submissionId, status pending|approved|rejected, reviewNote}`.
- **Rate buckets:** install 10/hour, publish 5/hour per channel via `IRateLimiterPartitionStore`;
  denial `RATE_LIMITED` + Retry-After.

#### §8 addendum — parity item types (2026-07-19)

The bundle format grew six item types so a complete channel setup travels through the ONE generic
import surface: `event_response`, `reward`, `timer`, `chat_trigger`, `pick_list`, `code_script`
(constants on `BundleFormat`; export contracts `EventResponseExport` / `RewardExport` / `TimerExport`
/ `ChatTriggerExport` / `PickListExport` / `CodeScriptExport` (+ `CodeScriptManifestExport`) beside
the original five). Per-type folders: `event-responses/`, `rewards/`, `timers/`, `chat-triggers/`,
`pick-lists/`, `code-scripts/` (one JSON doc each; a code script's multi-file project rides INSIDE
its JSON as `files` + `manifest`). Mechanics:

- **Pipeline edges generalized.** `event_response`/`reward`/`timer`/`chat_trigger` (like `command`)
  carry `PipelineName` + a `pipeline:<name>` dependency edge; export auto-pulls the bound pipeline;
  inspect fails the bundle (`BUNDLE_INVALID`, before any write) when any edge doesn't resolve
  inside the bundle; import re-links BY NAME to the bundle's imported pipeline (fresh id).
- **`event_response` is keyed per EventType, not named** — import UPSERTS by event type through
  `IEventResponseService.UpsertAsync` regardless of conflict policy (a channel has at most one row
  per event; the lazy catalog seed restores the disabled default after uninstall/rollback).
- **`reward` never exports `TwitchRewardId`/`IsManageable`/`IsPlatform`** — import creates a LOCAL,
  bot-manageable definition via `IRewardService.CreateAsync` (which now persists the full request
  shape — Cost/Prompt/`Response` (new field)/`IsManageable=true`); Helix is never called, so a
  target with no Twitch connection imports fine and sync/recreate pushes later. Rename-on-collision
  keys on Title (free-text ` (bundle N)`).
- **Rename conventions:** free-text ` (bundle N)` for reward Title, timer Name, chat-trigger
  Pattern, code-script Name; slug `-bundle-N` for pick-list Name (a `{list.pick.<name>}` key).
- **`code_script` import** = `ICodeScriptService.CreateAsync` (entry file; validate-on-save
  recompiles on the importing instance) + `SaveProjectAsync` for multi-file projects, then ALWAYS
  `SetEnabledAsync(false)` (D4, the `run_code` convention). A rejected compile deletes the
  audit remnant and rolls the bundle back. Code scripts ride the tenant-ambient module — import
  refuses `TENANT_MISMATCH` before any write if the resolved tenant isn't the import target.
- **Capability summary extended:** per-type flags for the new types, `executes custom code` for any
  bundled script, and the script's `DeclaredCapabilities` keys mapped to plain language
  (`BundleConventions.ScriptCapability`, generic fallback for unknown keys) listed next to the
  pipeline-action entries.
- **Uninstall/rollback cover all six** through the owning module services; pipeline-bound types
  delete before pipelines. Runtime counters (`Timer.LastFiredAt`/`NextMessageIndex`) and per-viewer
  data never export (D2).

#### §8 addendum — asset type, first-party bundles, uninstall blast radius (2026-09-30)

- **`asset` bundle item type** (`BundleFormat.AssetType`, `AssetExport`). A channel media asset
  (image/audio the overlays use) travels as `assets/<slug>.json` (metadata: `Name`, `DisplayName`,
  `MimeType`, `PayloadPath`) plus the binary payload as a sibling entry `assets/<slug><ext>`
  (`BundleConventions.AssetPayloadPath`). Export reads the bytes through `IChannelAssetStore`; import
  re-uploads through `IChannelAssetService.UploadAsync`, so content sniffing and both size caps run
  again on the importing instance (same rule as sounds). Conflict policy on the asset `Name`:
  `Skip` leaves the existing asset, `Overwrite` replaces it in place (the asset module's upload
  replaces by name), `Rename` takes a free slug (`-bundle-N`). The capability summary adds "adds media
  assets (images/audio for overlays)". Uninstall and rollback cover assets like every other type.
- **First-party bundles.** A first-party bundle is a portable bundle ZIP that ships in code
  (`Infrastructure/Marketplace/FirstPartyBundles/`) instead of being exported from a channel. It
  assembles the same ZIP shape by hand (manifest + per-type JSON entries) through `BundleConventions`,
  so `IBundleImportService.InspectAsync`/`ImportAsync` accept it with zero special casing. The first
  one is **`LuckyFeatherBundle`** (a channel-points chest-steal game built from `run_code` scripts,
  two pipelines and a Vue widget; scripts land disabled per D4); `BuildZipAsync()` returns the ZIP
  stream. Today it has no route or catalogue entry — it is built and installed through the import path
  in its tests; surfacing first-party bundles in the browse UI is not built.
- **`GET /bundles/installed/{id}/blast-radius`** — `IBundleImportService.GetUninstallBlastRadiusAsync`.
  The install ledger (`InstalledBundle.InstalledEntityIdsJson`) records every entity id the import
  created, and uninstall deletes exactly those, so the preview is an exhaustive per-kind count with
  the names of what goes (`BlastRadiusDto`). Gate `bundles:read`; fails when the installed bundle is
  not in this tenant. The uninstall route (`DELETE /bundles/installed/{id}`) is
  `[DestructiveAction(HasCountedBlastRadius = true)]`: the dashboard MUST call the blast-radius route
  and render it before the confirm can proceed (S-CONSEQ).

## monetization-billing

**Subsystem:** SaaS subscriptions, tiers + `TierLimit` quotas, usage counters tied to cost drivers, invite codes, founders badge. **The hosted/SaaS service is paid-only — there is no free hosted tier; the only free path is self-host (unlimited).**
**Sources of truth:** locked schema `2026-06-16-database-schema.md` Domain N (N.1–N.7) + globals `P.12 DeploymentProfile` / `P.13 FeatureFlag`; design `2026-06-16-monetization.md`; stack `2026-06-16-stack-and-dependencies.md`; defaults `2026-06-16-decisions-resolved.md`.

### Conventions binding on this subsystem

- Namespace `NomNomzBot.*`. .NET 10 / C# 14 / EF Core 10. File-scoped namespaces, `Nullable` enabled, async all the way (never `.Result`/`.Wait`), `Result<T>` over exceptions/null.
- Surrogate PKs are `guid` via `Guid.CreateVersion7()` (UUIDv7); append-only/high-volume rows (`UsageRecord`) use `bigint` identity. Twitch/Stripe ids are indexed attribute columns. Tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`).
- Tenant-owned entities implement `ITenantScoped` (EF global filter + Postgres RLS). Soft-delete = `IsDeleted`+`DeletedAt` global filter.
- `BillingTier`, `TierLimit`, `InviteCode`, `PricedUnit` are **GLOBAL** (no `BroadcasterId`, no RLS). `Subscription`, `Invoice`, `EntitlementGrant` and `TenantLimitOverride` are tenant-owned and soft-deletable. `FoundersBadge` is tenant-scoped but NOT soft-deletable (perk persists). `UsageRecord` is append-only.
- App JSON = **Newtonsoft.Json** (project rule). Money is integer cents (`int`/`long`), never `decimal` floats. Enum-ish string columns persist as text via `[VC:enum]` converters.
- Repository + `IUnitOfWork`; controllers never touch `DbContext` raw — they call typed service interfaces. No MediatR, no Roslyn.
- Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`.
- **Existing surface to EXTEND, not duplicate:**
  - `IFeatureGateService` (`NomNomzBot.Domain.Interfaces`) — already gates per-channel features. This subsystem adds the **tier/quota** check that feature-gating consults; do not fork it. `IBillingTierService.GetEntitlementAsync` is the tier-aware source `FeatureGateService` will call for `MinTierId` flags.
  - `Result.ErrorCode` strings already mapped in `BaseController.ResultResponse`: **`BILLING_LIMIT`** and **`FEATURE_DISABLED`** → HTTP 403; `NOT_FOUND`, `VALIDATION_FAILED`, `ALREADY_EXISTS`, `RATE_LIMITED`. Reuse these exact codes. **`QUOTA_EXCEEDED`** (already in the 403 arm) is what a limit hit returns (`Errors.QuotaExceeded`); see §8.
  - Legacy `ChannelSubscription` (int PK, `string` `BroadcasterId`) is **superseded** by `Subscription` (N.3). Do not extend the old entity; it is retired by S-RETIRE-LEGACY (until then it still exists, unused by billing).
  - Legacy `SubscriptionTier` enum (`Free/Starter/Pro/Platform`) is **viewer-Twitch-sub flavored and unrelated** — do NOT reuse for billing tiers. Billing tier keys are `free|base|pro|premium` (string, from `BillingTier.Key`). The hosted cloud plans are **`base` ($3.99), `pro` ($7.99), `premium` ($14.99)** — `base` is the hosted entry tier. The `free` key is retained **only** as the internal marker for self-host / unbilled installs; it is **never** a public cloud plan (`IsPublic=false`), is never offered at SaaS signup, and a SaaS signup can never land on it. Self-host is the only free path: every `TierLimit` resolves to `-1` (unlimited) and the founders badge is available.

---

### 1. Entities (locked schema — owned by this subsystem)

Defined authoritatively in `2026-06-16-database-schema.md` Domain N. Listed here with key fields only; the schema is the contract.

| Entity | Schema | Kind | Key fields |
|---|---|---|---|
| `BillingTier` | N.1 | GLOBAL | `Id guid PK`; `Key string(20) Unique` (`free\|base\|pro\|premium`); `DisplayName string(50)`; `PriceCents int`; `Currency string(3)`; `StripePriceId string(255)?`; `StripeProductId string(255)?`; `AllowsCustomBotName bool`; `PrioritySupport bool`; `IsPublic bool`; `SortOrder int`. |
| `TierLimit` | N.2 | GLOBAL | `Id guid PK`; `TierId guid FK→BillingTier`; `LimitKey string(50)` (a `LimitedResourceRegistry` key: `custom_commands\|timers\|response_variations_per_trigger\|tts_max_characters\|sandbox_exec_ms\|sound_clip_storage_bytes\|channel_asset_storage_bytes`; rows are seeded only for the four COST_DRIVING keys, see §8); `LimitValue bigint` (`-1`=unlimited). **Unique** `(TierId, LimitKey)`. |
| `Subscription` | N.3 | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels Unique`; `TierId guid FK→BillingTier`; `Status string(20)` (`active\|trialing\|past_due\|canceled\|incomplete`); `StripeCustomerIdCipher string(512)?` **[PII-shred]**; `StripeSubscriptionId string(255)? Index`; `BillingEmailCipher string(512)?` **[PII-shred]**; `SubjectKeyId guid?`; `CurrentPeriodStart/End timestamp?`; `TrialEndsAt timestamp?`; `GracePeriodEndsAt timestamp?`; `CancelAtPeriodEnd bool`; `CanceledAt timestamp?`; `IsInviteOnlyGrant bool`. **Unique** `(BroadcasterId)`. |
| `Invoice` | N.4 | tenant | `Id guid PK`; `BroadcasterId guid FK→Channels`; `SubscriptionId guid FK→Subscriptions`; `StripeInvoiceId string(255)? Unique`; `Number string(50)?`; `Status string(20)` (`draft\|open\|paid\|void\|uncollectible\|refunded`); `AmountDueCents int`; `AmountPaidCents int`; `AmountRefundedCents int`; `RefundedAt timestamp?`; `DueAt timestamp?` (drives the dunning state); `Currency string(3)`; `PeriodStart/End timestamp?`; `HostedInvoiceUrl string(2048)?`; `IssuedAt timestamp Index`; `PaidAt timestamp?`. **Unique** `StripeInvoiceId`. |
| `UsageRecord` | N.5 | tenant, APPEND-ONLY | `Id bigint PK`; `BroadcasterId guid FK→Channels`; `MetricKey string(50)` (matches `TierLimit.LimitKey`; covers `sandbox_exec_ms`); `Quantity bigint`; `PeriodStart timestamp Index`; `PeriodEnd timestamp`; `ReportedToStripe bool`; `CreatedAt`. **Unique** `(BroadcasterId, MetricKey, PeriodStart)`. |
| `FoundersBadge` | N.6 | tenant, NOT soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels Unique`; `GrantedAt timestamp`; `InviteCode string(50)? Index`; `IsActive bool`. **Unique** `(BroadcasterId)`. |
| `InviteCode` | N.7 | GLOBAL | `Id guid PK`; `Code string(50) Unique`; `MaxRedemptions int`; `RedemptionCount int`; `GrantsFoundersBadge bool`; `GrantsTierId guid? FK→BillingTier`; `ExpiresAt timestamp?`. **Unique** `Code`. |
| `EntitlementGrant` | S-ADMIN-4b | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels`; `GrantedTierId guid FK→BillingTier`; `Reason string`; `IssuedAt timestamp`; `ExpiresAt timestamp` (a comp is always time-boxed); `IssuedByAdminId guid?`. Read by tier resolution, so a live grant raises the tenant's effective tier. |
| `TenantLimitOverride` | S-ADMIN-3 | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels`; `LimitKey string` (a `LimitedResourceRegistry` key); `LimitValue bigint`; `Reason string`; `GrantedByPrincipalId guid`; `ExpiresAt timestamp?`. One live override per `(BroadcasterId, LimitKey)`; it wins over the safety baseline and the tier limit (§8.3). |
| `PricedUnit` | S-ADMIN-4d | GLOBAL, soft-delete | `Id guid PK`; `UnitKey string` (e.g. `tts_characters`); `Currency string(3)`; `PriceMinorUnitsPerBatch long`; `BatchSize long`. Ships empty: a unit with no row is unpriced, never reported at a fabricated zero cost. |

Reads-only from other subsystems (NOT owned here): `Channels.BillingTierKey` (denormalized tier copy — this subsystem **writes** it on tier change; there is no `Channels.IsFounder` column — the `FoundersBadge` row is the only source of the badge), `FeatureFlag.MinTierId`/`MinTierKey` (consumed for tier-gated flags). `DeploymentProfile.Mode` distinguishes `saas` vs `self_host_*` (self-host = unbilled and unlimited; no hosted free tier exists). `BillingTier.AllowsCustomBotName` is **true for `pro`+ only** — a custom per-channel bot identity is a Pro/Premium hosted feature; `base` uses the shared platform bot, and self-host always allows a custom bot identity.

`DbSet` additions to `IApplicationDbContext` (and `AppDbContext`): `BillingTiers`, `TierLimits`, `PricedUnits`, `TenantLimitOverrides`, `EntitlementGrants`, `Subscriptions`, `Invoices`, `UsageRecords`, `FoundersBadges`, `InviteCodes`. (The legacy `ChannelSubscriptions` set is removed when `ChannelSubscription` is retired by S-RETIRE-LEGACY.)

---

### 2. Domain events

All inherit the canonical `DomainEventBase` (`NomNomzBot.Domain.Platform`; supplies `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt` — authoritative definition in `platform-conventions.md` §2.0). Events **do not redeclare** the inherited members (`EventId` / `BroadcasterId` / `OccurredAt`) — each event below adds only its own payload fields. Published via `IEventBus.PublishAsync`. Each is a `sealed class` with `required` init properties (the shipped style) (the moderation.md §2 events are the reference pattern). They live in `NomNomzBot.Domain/Billing/Events/BillingEvents.cs`.

Every event in this subsystem is tenant-scoped, so its publisher sets the inherited `Guid BroadcasterId` to the owning channel — none of these is platform-level and none is left `Guid.Empty`. In particular `UsageQuotaExceededEvent` and `SubscriptionTierChangedEvent` carry no broadcaster field of their own: the broadcaster identity rides entirely on the inherited `BroadcasterId`, which the publisher always populates.

```csharp
namespace NomNomzBot.Domain.Billing.Events;

// Tier changed (upgrade, downgrade, or invite/admin grant). Drives Channels.BillingTierKey sync,
// feature re-gate, quota-window reset evaluation, dashboard refresh.
public sealed class SubscriptionTierChangedEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required string FromTierKey { get; init; }   // "" when newly created
    public required string ToTierKey { get; init; }
    public required string Status { get; init; }        // active|trialing|past_due|canceled|incomplete
    public required bool IsInviteOnlyGrant { get; init; }
}

// Subscription Status transition (Stripe webhook or grace/trial timer). Carries old→new status.
public sealed class SubscriptionStatusChangedEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required string FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public DateTimeOffset? GracePeriodEndsAt { get; init; }
    public DateTimeOffset? TrialEndsAt { get; init; }
}

// Subscription canceled (immediate or at-period-end). Distinct from status change for billing analytics/dunning.
public sealed class SubscriptionCanceledEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required bool AtPeriodEnd { get; init; }
    public DateTimeOffset? EffectiveAt { get; init; }   // CurrentPeriodEnd when AtPeriodEnd, else now
}

// A metered usage counter crossed its tier limit for the current period.
// Listeners surface a soft-warning (approaching) or enforce (exceeded).
public sealed class UsageQuotaExceededEvent : DomainEventBase
{
    public required string MetricKey { get; init; }     // matches TierLimit.LimitKey
    public required long Used { get; init; }
    public required long Limit { get; init; }
    public required DateTimeOffset PeriodStart { get; init; }
    public required DateTimeOffset PeriodEnd { get; init; }
}

// Invoice synced from Stripe and persisted/updated (paid/failed history for the billing page).
public sealed class InvoicePaymentRecordedEvent : DomainEventBase
{
    public required Guid InvoiceId { get; init; }
    public required string Status { get; init; }        // draft|open|paid|void|uncollectible
    public required int AmountPaidCents { get; init; }
    public required string Currency { get; init; }
}

// Invoice refunded in full by a platform admin (billing:refund). Amount is what Stripe actually refunded.
public sealed class InvoiceRefundedEvent : DomainEventBase
{
    public required Guid InvoiceId { get; init; }
    public required int AmountRefundedCents { get; init; }
    public required string Currency { get; init; }
}

// Invite code redeemed (badge and/or tier granted). BroadcasterId = redeemer's channel.
public sealed class InviteCodeRedeemedEvent : DomainEventBase
{
    public required Guid InviteCodeId { get; init; }
    public required string Code { get; init; }
    public required bool GrantedFoundersBadge { get; init; }
    public Guid? GrantedTierId { get; init; }
}

// Founders badge granted (invite redemption or admin grant). Drives the cosmetic badge display.
public sealed class FoundersBadgeGrantedEvent : DomainEventBase
{
    public required Guid FoundersBadgeId { get; init; }
    public string? InviteCode { get; init; }
}
```

---

### 3. Service interfaces

Interfaces are single-responsibility, all in `NomNomzBot.Application.Contracts.Billing`. Implementations are in `NomNomzBot.Infrastructure.Billing` (scoped). Every method async, returns `Result`/`Result<T>`. `broadcasterId` is `Guid` per the locked tenant-key widening.

#### 3.1 `ISubscriptionService` — subscription lifecycle (tenant)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface ISubscriptionService
{
    // Reads the tenant's single Subscription (or a synthesized free-tier view when none exists / self-host).
    // No mutation. NOT_FOUND only if the channel itself is missing.
    Task<Result<SubscriptionDto>> GetSubscriptionAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Paginated paid/failed invoice history for the tenant (Invoice rows, IssuedAt-descending) — drives the
    // billing page invoice list. No mutation. Self-host returns an empty page.
    Task<Result<PagedList<InvoiceDto>>> ListInvoicesAsync(
        Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // Begins a checkout for a target tier. SaaS only. Creates/links a Stripe Customer, returns a hosted
    // Checkout Session URL; does NOT activate the tier (webhook does). VALIDATION_FAILED on unknown/free target.
    Task<Result<CheckoutSessionDto>> StartCheckoutAsync(
        Guid broadcasterId, StartCheckoutRequest request, CancellationToken ct = default);

    // Switches tier immediately (proration via Stripe) or schedules at period end. Persists Subscription,
    // updates Channels.BillingTierKey, publishes SubscriptionTierChangedEvent. SaaS only.
    Task<Result<SubscriptionDto>> ChangeTierAsync(
        Guid broadcasterId, ChangeTierRequest request, CancellationToken ct = default);

    // Cancels (immediate or at-period-end). Sets CancelAtPeriodEnd/CanceledAt, publishes SubscriptionCanceledEvent.
    Task<Result<SubscriptionDto>> CancelAsync(
        Guid broadcasterId, CancelSubscriptionRequest request, CancellationToken ct = default);

    // Reverses a pending at-period-end cancellation. ALREADY_EXISTS-style no-op safe; VALIDATION_FAILED if not pending-cancel.
    Task<Result<SubscriptionDto>> ResumeAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Returns a short-lived Stripe Billing Portal URL for self-serve payment-method/invoice management. SaaS only.
    Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Applies an inbound, signature-verified Stripe event (subscription.updated/deleted, customer.subscription.*).
    // Upserts Subscription state, drives trial/grace transitions, publishes SubscriptionStatus/TierChanged/Canceled.
    // Idempotent by Stripe event id. Called by the webhook controller, never by UI.
    Task<Result> ApplyStripeSubscriptionEventAsync(
        StripeSubscriptionEventDto stripeEvent, CancellationToken ct = default);

    // Applies an inbound, signature-verified Stripe invoice event (invoice.paid/invoice.payment_failed/invoice.*).
    // Upserts the Invoice row (matched by StripeInvoiceId, resolved to the tenant via StripeSubscriptionId/StripeCustomerId),
    // publishes InvoicePaymentRecordedEvent. Idempotent by Stripe event id. Called by the webhook controller, never by UI.
    Task<Result> ApplyStripeInvoiceEventAsync(
        StripeInvoiceEventDto stripeEvent, CancellationToken ct = default);

    // Admin/invite grant path: assigns a tier WITHOUT Stripe (IsInviteOnlyGrant=true). Used by invite redemption
    // and platform admins. Publishes SubscriptionTierChangedEvent.
    Task<Result<SubscriptionDto>> GrantTierAsync(
        Guid broadcasterId, Guid tierId, bool isInviteOnlyGrant, CancellationToken ct = default);

    // ── Platform-admin (Plane-C) ──
    // Every invoice for one tenant, platform-wide, newest first (billing:read). NOT_FOUND on an unknown channel.
    Task<Result<IReadOnlyList<InvoiceDto>>> ListInvoicesForAdminAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Refunds a paid invoice in full via Stripe, flips it to Refunded, records AmountRefundedCents, writes an
    // IamAuditLog row, publishes InvoiceRefundedEvent (billing:refund). VALIDATION_FAILED when the invoice has
    // no Stripe id or is not Paid (which also rejects a second refund).
    Task<Result<InvoiceDto>> RefundInvoiceAsync(
        Guid invoiceId, Guid? actorAdminId = null, CancellationToken ct = default);
}
```

#### 3.2 `IBillingTierService` — tier + limit catalog + entitlement resolution (global + tenant read)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IBillingTierService
{
    // Public tier catalog (IsPublic, ordered by SortOrder) with limits — drives the pricing/upgrade UI.
    Task<Result<IReadOnlyList<TierDto>>> GetPublicTiersAsync(CancellationToken ct = default);

    // Resolves a tenant's effective entitlement: active tier key, commercial flags, and the full LimitKey→value map.
    // Self-host returns the unlimited/founder profile. This is the single source feature-gating + quota checks read.
    Task<Result<EntitlementDto>> GetEntitlementAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Resolves one limit value for a tenant (-1 = unlimited). Convenience over GetEntitlementAsync for hot paths.
    Task<Result<long>> GetLimitAsync(
        Guid broadcasterId, string limitKey, CancellationToken ct = default);

    // True iff the tenant's active tier Key is >= the required tier Key in SortOrder ranking. Backs FeatureFlag.MinTierId.
    Task<Result<bool>> IsTierAtLeastAsync(
        Guid broadcasterId, string requiredTierKey, CancellationToken ct = default);
}
```

#### 3.3 `IUsageMeteringService` — cost-driver counters + quota enforcement (tenant, append-only)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IUsageMeteringService
{
    // Increments the current-period UsageRecord for (broadcaster, metricKey) by quantity (append/accumulate under
    // the (BroadcasterId, MetricKey, PeriodStart) unique row). Publishes UsageQuotaExceededEvent on first crossing.
    // Self-host = no-op success. quantity must be > 0 (VALIDATION_FAILED otherwise).
    Task<Result> RecordAsync(
        Guid broadcasterId, string metricKey, long quantity, CancellationToken ct = default);

    // Pre-flight quota check WITHOUT incrementing. Returns Allowed=false + Remaining when used+requested > limit.
    // Returns QUOTA_EXCEEDED via the DTO (not a failed Result) so callers branch on data, not error strings.
    Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId, string metricKey, long requestedQuantity, CancellationToken ct = default);

    // Current-period usage snapshot across every metered key vs the tenant's limits — drives the usage widget.
    Task<Result<IReadOnlyList<UsageMetricDto>>> GetCurrentUsageAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Flushes unreported UsageRecords to Stripe metered billing and stamps ReportedToStripe=true.
    // Called by the metering background job (SaaS); idempotent. Returns count reported.
    Task<Result<int>> ReportUnbilledUsageToStripeAsync(CancellationToken ct = default);
}
```

#### 3.4 `IInviteCodeService` — invite codes + founders badge (global codes, tenant grants)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IInviteCodeService
{
    // Validates a code without consuming it (exists, not expired, RedemptionCount < MaxRedemptions).
    // Returns the would-be grants for UI preview. NOT_FOUND on unknown code.
    Task<Result<InviteCodeValidationDto>> ValidateAsync(
        string code, CancellationToken ct = default);

    // Redeems a code for the calling tenant: atomically increments RedemptionCount (guarded against over-redeem),
    // grants the founders badge (if GrantsFoundersBadge) and/or tier (if GrantsTierId, via ISubscriptionService.GrantTierAsync),
    // publishes InviteCodeRedeemedEvent (+ FoundersBadgeGrantedEvent). ALREADY_EXISTS if this tenant already redeemed it;
    // RATE_LIMITED/VALIDATION_FAILED if exhausted/expired.
    Task<Result<RedeemInviteCodeResultDto>> RedeemAsync(
        Guid broadcasterId, string code, CancellationToken ct = default);

    // Reads the tenant's founders badge (or null DTO when none). No mutation.
    Task<Result<FoundersBadgeDto?>> GetFoundersBadgeAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // ── Platform-admin (Plane-C) operations ──
    // Creates an invite code. Returns the generated/persisted code. VALIDATION_FAILED on bad maxRedemptions/tier.
    Task<Result<InviteCodeDto>> CreateInviteCodeAsync(
        CreateInviteCodeRequest request, CancellationToken ct = default);

    // Paginated invite-code list with live redemption counts for the admin console.
    Task<Result<PagedList<InviteCodeDto>>> ListInviteCodesAsync(
        PaginationParams pagination, CancellationToken ct = default);

    // Expires a code now (sets ExpiresAt) so it can no longer be redeemed; existing grants are untouched.
    Task<Result> RevokeInviteCodeAsync(
        Guid inviteCodeId, CancellationToken ct = default);

    // Admin-grants a founders badge directly (no invite). Publishes FoundersBadgeGrantedEvent.
    Task<Result<FoundersBadgeDto>> GrantFoundersBadgeAsync(
        Guid broadcasterId, CancellationToken ct = default);
}
```

#### 3.5 `IResourceQuotaService` — the one write-path seam for every limited resource

Backs §8. NEAR_FREE keys check the registry's uniform safety baseline; COST_DRIVING keys delegate to `IBillingTierService`; a live `TenantLimitOverride` wins over both.

```csharp
public interface IResourceQuotaService
{
    // Does resultingCount (the count AFTER the write under evaluation) still fit the limit? No mutation.
    // NOT_FOUND for a key that is not in LimitedResourceRegistry.
    Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId, string limitKey, long resultingCount, CancellationToken ct = default);

    // The real current count/gauge for a key with a broadcaster-wide source (custom_commands, timers, the two
    // storage-bytes keys). The SAME number a write path uses before CheckAsync(count + 1).
    // NOT_SUPPORTED for response_variations_per_trigger (evaluated per trigger, not channel-wide).
    Task<Result<long>> GetCurrentCountAsync(
        Guid broadcasterId, string limitKey, CancellationToken ct = default);

    // Truthful usage report across every registry entry with a count source. Drives GET .../billing/limits.
    Task<Result<IReadOnlyList<ResourceUsageDto>>> GetUsageReportAsync(
        Guid broadcasterId, CancellationToken ct = default);
}
```

#### 3.6 `IEntitlementGrantService` — comps (tenant, platform-admin)

```csharp
public interface IEntitlementGrantService
{
    // Every LIVE (unexpired, not soft-deleted) grant for the tenant, newest first.
    Task<Result<IReadOnlyList<EntitlementGrantDto>>> ListGrantsAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // The counted diff between the tenant's current resolved entitlement and the target tier (limit keys that
    // would really change). Call before IssueGrantAsync.
    Task<Result<EntitlementGrantPreviewDto>> PreviewGrantAsync(
        Guid broadcasterId, Guid tierId, CancellationToken ct = default);

    // Issues a time-boxed comp with a mandatory reason. Recomputes the diff; PREVIEW_STALE (409) when it no longer
    // matches request.ConfirmedChangedLimitCount. Grant + IamAuditLog row persist in one transaction.
    Task<Result<EntitlementGrantDto>> IssueGrantAsync(
        Guid broadcasterId, IssueEntitlementGrantRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

#### 3.7 `IBillingTierAdminService` — tier catalogue authoring (platform-admin)

```csharp
public interface IBillingTierAdminService
{
    Task<Result<IReadOnlyList<TierDto>>> ListAllTiersAsync(CancellationToken ct = default);   // public + internal
    Task<Result<TierChangePreviewDto>> PreviewTierChangeAsync(Guid tierId, CancellationToken ct = default); // tenants on the tier
    Task<Result<TierDto>> CreateTierAsync(CreateTierRequest request, Guid? actorUserId, CancellationToken ct = default);
    // PREVIEW_STALE when request.ConfirmedAffectedTenantCount no longer matches a fresh count. Audited.
    Task<Result<TierDto>> UpdateTierAsync(Guid tierId, UpdateTierRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

#### 3.8 `IPricedUnitAdminService` — usage-unit pricing (platform-admin)

```csharp
public interface IPricedUnitAdminService
{
    Task<Result<IReadOnlyList<PricedUnitDto>>> ListPricedUnitsAsync(CancellationToken ct = default);
    // Upsert by UnitKey. Always writes an IamAuditLog row naming the acting operator.
    Task<Result<PricedUnitDto>> AuthorPricedUnitAsync(AuthorPricedUnitRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

Per-tenant quota exceptions (`TenantLimitOverride`) are written by `IPlatformAdminService` (`ListTenantLimitOverridesAsync` / `SetTenantLimitOverrideAsync` / `ClearTenantLimitOverrideAsync`, identity-auth spec), not by a billing service; `LimitedResourceRegistry` resolution (§8.3) reads them.

---

### 4. DTOs / contracts

All in `NomNomzBot.Application.DTOs.Billing` (records, Newtonsoft.Json-serialized). Money is integer cents.

```csharp
namespace NomNomzBot.Application.DTOs.Billing;

// ── Responses ──
public record SubscriptionDto(
    Guid Id, Guid BroadcasterId, string TierKey, string TierDisplayName,
    string Status, bool CancelAtPeriodEnd, DateTimeOffset? CurrentPeriodEnd,
    DateTimeOffset? TrialEndsAt, DateTimeOffset? GracePeriodEndsAt,
    bool IsInviteOnlyGrant, bool AllowsCustomBotName, bool PrioritySupport);

public record TierLimitDto(string LimitKey, long LimitValue);          // -1 = unlimited

public record TierDto(
    Guid Id, string Key, string DisplayName, int PriceCents, string Currency,
    bool AllowsCustomBotName, bool PrioritySupport, int SortOrder,
    IReadOnlyList<TierLimitDto> Limits);

public record EntitlementDto(
    string TierKey, bool AllowsCustomBotName, bool PrioritySupport,
    IReadOnlyDictionary<string, long> Limits);                         // LimitKey → value (-1 unlimited)

public record CheckoutSessionDto(string CheckoutUrl, string StripeSessionId);
public record BillingPortalDto(string PortalUrl);

public record QuotaCheckDto(bool Allowed, string MetricKey, long Used, long Limit, long Remaining);
// One LimitedResourceRegistry entry with its real current count (GET .../billing/limits). Class is carried so a UI
// never mistakes a NEAR_FREE abuse floor for a paid ceiling.
public record ResourceUsageDto(
    string LimitKey, ResourceClass Class, string DisplayName, long CurrentCount, long Limit, long SafetyBaseline);
public record UsageMetricDto(
    string MetricKey, long Used, long Limit, long Remaining,
    DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd);

public record InvoiceDto(
    Guid Id, string? Number, string Status, int AmountDueCents, int AmountPaidCents,
    string Currency, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt, DateTimeOffset? PaidAt, string? HostedInvoiceUrl);

public record FoundersBadgeDto(Guid Id, DateTimeOffset GrantedAt, bool IsActive, string? InviteCode);

public record InviteCodeDto(
    Guid Id, string Code, int MaxRedemptions, int RedemptionCount,
    bool GrantsFoundersBadge, Guid? GrantsTierId, string? GrantsTierKey, DateTimeOffset? ExpiresAt);

public record InviteCodeValidationDto(
    bool IsValid, string Code, bool GrantsFoundersBadge, string? GrantsTierKey,
    int RemainingRedemptions, DateTimeOffset? ExpiresAt);

public record RedeemInviteCodeResultDto(
    bool GrantedFoundersBadge, string? GrantedTierKey, FoundersBadgeDto? FoundersBadge);

// ── Requests ──
public record StartCheckoutRequest(string TierKey, string? SuccessUrl, string? CancelUrl);
public record ChangeTierRequest(string TierKey, bool AtPeriodEnd);
public record CancelSubscriptionRequest(bool AtPeriodEnd, string? Reason);
public record CreateInviteCodeRequest(
    int MaxRedemptions, bool GrantsFoundersBadge, Guid? GrantsTierId, DateTimeOffset? ExpiresAt);

// Entitlement grants and priced units (admin). Tier authoring uses CreateTierRequest / UpdateTierRequest / TierChangePreviewDto.
public record EntitlementGrantDto(
    Guid Id, Guid BroadcasterId, Guid GrantedTierId, string GrantedTierKey, string Reason,
    DateTime ExpiresAt, DateTime IssuedAt, Guid? IssuedByAdminId);
public record EntitlementGrantPreviewDto(
    string CurrentTierKey, string GrantedTierKey, int ChangedLimitCount, IReadOnlyList<string> ChangedLimitKeys);
public record IssueEntitlementGrantRequest(
    Guid TierId, string Reason, DateTime ExpiresAt, int ConfirmedChangedLimitCount);
public record PricedUnitDto(
    Guid Id, string UnitKey, string Currency, long PriceMinorUnitsPerBatch, long BatchSize);
public record AuthorPricedUnitRequest(
    string UnitKey, string Currency, long PriceMinorUnitsPerBatch, long BatchSize);

// ── Inbound integration (webhook → service, not exposed as a request body schema) ──
public record StripeSubscriptionEventDto(
    string StripeEventId, string EventType, string StripeCustomerId, string StripeSubscriptionId,
    string? StripePriceId, string Status, DateTimeOffset? CurrentPeriodStart,
    DateTimeOffset? CurrentPeriodEnd, DateTimeOffset? TrialEnd, bool CancelAtPeriodEnd);

public record StripeInvoiceEventDto(
    string StripeEventId, string EventType, string StripeInvoiceId, string StripeCustomerId,
    string? StripeSubscriptionId, string? Number, string Status, int AmountDueCents, int AmountPaidCents,
    string Currency, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt, DateTimeOffset? PaidAt, string? HostedInvoiceUrl);
```

---

### 5. Controller endpoints

All under `api/v1/`. Tenant endpoints (`BillingController`, §5.1) sit on the **management plane**; platform-admin endpoints (`AdminBillingController`, §5.3) sit on the **platform IAM plane (Plane-C)**.

**Role gate** — **Gate-1** = `[Authorize]` + tenant resolution (`ICurrentTenantService`/`IChannelAccessService`) is pure entry only (any authenticated caller, channel must exist); it cannot distinguish the per-route floor. **Gate-2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey, ct)` enforces the per-route floor named in the gate column **before** the service call, returning `FORBIDDEN` (403) when the caller's resolved level is below the floor (owner-level billing control — mods cannot change billing). Controllers apply it as `[RequireAction("<key>")]`. The two billing action keys are `billing:read` (every GET plus invite validation) and `billing:manage` (every state change), both seeded at the Broadcaster floor. **Plane-C rows** (§5.3) are enforced by `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, targetBroadcasterId, …)`; the ASP.NET `[Authorize(Policy = "<key>")]` policy name **is** the permission key verbatim (`billing:read`/`billing:write`/`billing:refund`, replacing the legacy `[Authorize(Roles = "admin")]` gate). Floors are seeded global `ActionDefinitions` (schema B.3 / Domain C); a broadcaster may raise a floor via `ChannelActionOverride` but never below the seeded `FloorLevel`.

#### 5.1 `BillingController` — tenant self-serve

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/channels/{channelId}/billing")] [Authorize] [Tags("Billing")]`

**All billing endpoints — reads included — are Broadcaster-floor.** Billing is owner-level control: only the channel owner sees subscription/usage/invoice state or mutates it; mods/editors never read or write billing. Reads gate on action key `billing:read`, writes on `billing:manage`.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/subscription` | — | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:read` |
| GET | `/tiers` | — | `StatusResponseDto<List<TierDto>>` | management / Broadcaster (public catalog) · `billing:read` |
| GET | `/entitlement` | — | `StatusResponseDto<EntitlementDto>` | management / Broadcaster · `billing:read` |
| GET | `/usage` | — | `StatusResponseDto<List<UsageMetricDto>>` | management / Broadcaster · `billing:read` |
| GET | `/limits` | — | `StatusResponseDto<List<ResourceUsageDto>>` | management / Broadcaster · `billing:read` |
| GET | `/invoices` | `[FromQuery] PageRequestDto` | `PaginatedResponse<InvoiceDto>` | management / Broadcaster · `billing:read` |
| POST | `/checkout` | `StartCheckoutRequest` | `StatusResponseDto<CheckoutSessionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/change-tier` | `ChangeTierRequest` | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/cancel` | `CancelSubscriptionRequest` | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/resume` | — | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/portal` | — | `StatusResponseDto<BillingPortalDto>` | management / Broadcaster · `billing:manage` |
| GET | `/founders-badge` | — | `StatusResponseDto<FoundersBadgeDto?>` | management / Broadcaster · `billing:read` |
| POST | `/invite/validate` | `{ "code": string }` | `StatusResponseDto<InviteCodeValidationDto>` | management / Broadcaster · `billing:read` |
| POST | `/invite/redeem` | `{ "code": string }` | `StatusResponseDto<RedeemInviteCodeResultDto>` | management / Broadcaster · `billing:manage` |

#### 5.2 `BillingWebhookController` — Stripe inbound

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/billing/webhooks/stripe")] [AllowAnonymous] [Tags("Billing")]`

| Verb | Route | Request | Response | Auth |
|---|---|---|---|---|
| POST | `/` | raw body + `Stripe-Signature` header | `StatusResponseDto<object>` (200 ack) | **Anonymous**; authenticated by HMAC signature verification against the Stripe webhook secret (in-box `HMACSHA256`, constant-time compare). Invalid signature → 400. Routes by event type: `customer.subscription.*` → `StripeSubscriptionEventDto` → `ISubscriptionService.ApplyStripeSubscriptionEventAsync`; `invoice.*` (`invoice.paid`/`invoice.payment_failed`) → `StripeInvoiceEventDto` → `ISubscriptionService.ApplyStripeInvoiceEventAsync` (Invoice upsert). Idempotent by `StripeEventId`. |

#### 5.3 `AdminBillingController` — platform admin (Plane-C)

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/admin/billing")] [Authorize] [Tags("Admin")]`

Plane-C IAM gate per the §5 **Role gate** preamble (`AuthorizePlatformAsync` + `[Authorize(Policy = "<key>")]` where the policy name is the permission key verbatim). The `targetBroadcasterId` passed to `AuthorizePlatformAsync` is the route `{broadcasterId}` on the channel-scoped grant actions and `null` for the platform-global invite-code actions. Reads gate on `billing:read`; every billing write (invite create/revoke, tier create/edit, tier/founder grants, comps, priced units) gates on `billing:write`; refunds gate on `billing:refund`. Billing never gates on `iam:manage` — the `platform-billing` role holds the billing keys and nothing else.

Per-tenant quota overrides are not on this controller: `GET/PUT /api/v1/admin/tenants/{broadcasterId}/limits` and `DELETE .../limits/{limitKey}` live on `PlatformAdminController` (`tenant:read` / `tenant:quota:manage`), and feed §8.3.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/invites` | `[FromQuery] PageRequestDto` | `PaginatedResponse<InviteCodeDto>` | platform · `billing:read` |
| POST | `/invites` | `CreateInviteCodeRequest` | `StatusResponseDto<InviteCodeDto>` | platform · `billing:write` |
| POST | `/invites/{inviteCodeId}/revoke` | — | `StatusResponseDto<object>` | platform · `billing:write` |
| POST | `/channels/{broadcasterId}/grant-tier` | `{ "tierId": guid, "isInviteOnlyGrant": bool }` | `StatusResponseDto<SubscriptionDto>` | platform · `billing:write` |
| POST | `/channels/{broadcasterId}/grant-founder` | — | `StatusResponseDto<FoundersBadgeDto>` | platform · `billing:write` |
| POST | `/invoices/{invoiceId}/refund` | — | `StatusResponseDto<InvoiceDto>` | platform · `billing:refund` |
| GET | `/channels/{broadcasterId}/invoices` | — | `StatusResponseDto<List<InvoiceDto>>` | platform · `billing:read` |
| GET | `/tiers` | — | `StatusResponseDto<List<TierDto>>` | platform · `billing:read` |
| GET | `/tiers/{tierId}/preview` | — | `StatusResponseDto<TierChangePreviewDto>` | platform · `billing:read` |
| POST | `/tiers` | `CreateTierRequest` | `StatusResponseDto<TierDto>` | platform · `billing:write` |
| PUT | `/tiers/{tierId}` | `UpdateTierRequest` | `StatusResponseDto<TierDto>` | platform · `billing:write` |
| GET | `/channels/{broadcasterId}/grants` | — | `StatusResponseDto<List<EntitlementGrantDto>>` | platform · `billing:read` |
| GET | `/channels/{broadcasterId}/grants/preview?tierId=` | — | `StatusResponseDto<EntitlementGrantPreviewDto>` | platform · `billing:read` |
| POST | `/channels/{broadcasterId}/grants` | `IssueEntitlementGrantRequest` | `StatusResponseDto<EntitlementGrantDto>` | platform · `billing:write` |
| GET | `/priced-units` | — | `StatusResponseDto<List<PricedUnitDto>>` | platform · `billing:read` |
| POST | `/priced-units` | `AuthorPricedUnitRequest` | `StatusResponseDto<PricedUnitDto>` | platform · `billing:write` |

---

### 6. Pipeline actions

One action — lets pipelines/commands branch on entitlement (e.g. premium-only command). Implements the **single canonical `ICommandAction`** (`NomNomzBot.Application.Abstractions.Pipeline`, owned by `commands-pipelines.md` §3.13): `string ActionType`, `LocalizedText Category`/`Description` (localization keys), `IReadOnlyList<PipelineActionFieldDescriptor> Fields`, and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`. Parameters are read from `ActionDefinition` (`action.GetString(...)`); there is no config DTO. Discovered by `AddImplementationsOf<ICommandAction>` — no explicit registration. Reads only — never mutates billing.

| Field | Value |
|---|---|
| Class | `RequireTierAction : ICommandAction` in `NomNomzBot.Infrastructure/Billing/PipelineActions/RequireTierAction.cs` (namespace `NomNomzBot.Infrastructure.Billing.PipelineActions`) |
| `ActionType` | `"require_tier"` |
| Parameters | `min_tier` (required; enum `free\|base\|pro\|premium`), `denied_message` (optional text) |
| Behavior | Resolves the channel's entitlement via `IBillingTierService.IsTierAtLeastAsync(broadcasterId, min_tier)`. If satisfied, returns `ActionResult.Success()`. If not, **fail-closed**: returns `ActionResult.Failure(denied_message ?? default text)`, which stops the pipeline. Self-host always satisfies (unlimited profile). No quota increment, no events. |

No metering action is exposed to user pipelines — `sandbox_exec_ms` etc. are metered by the engine/host via `IUsageMeteringService.RecordAsync`, not by author-controlled blocks.

---

### 7. DI registration

`NomNomzBot.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`). The `I<X>Service` implementations in `NomNomzBot.Infrastructure.Billing` (`SubscriptionService`, `BillingTierService`, `UsageMeteringService`, `InviteCodeService`, `ResourceQuotaService`, `EntitlementGrantService`, `BillingTierAdminService`, `PricedUnitAdminService`) are bound scoped by `AddServicesByConvention` (they consume `IApplicationDbContext`/`IUnitOfWork`). Types that do not match the `I<X>Service` convention are registered explicitly:

```csharp
services.AddScoped<Application.Contracts.Billing.IStripeGateway, Billing.StripeGateway>();
services.AddScoped<Application.Contracts.Billing.IStripeWebhookHandler, Billing.StripeWebhookHandler>();
// RequireTierAction is picked up by AddImplementationsOf<ICommandAction>(..., ServiceLifetime.Transient).
```

`IApplicationDbContext` + `AppDbContext` gain the ten `DbSet`s (§1). EF configurations are in `NomNomzBot.Infrastructure/Platform/Persistence/Configurations/` (one `IEntityTypeConfiguration<T>` per entity): `BillingTier`/`TierLimit`/`InviteCode`/`PricedUnit` configured WITHOUT the tenant filter (global); `Subscription`/`Invoice`/`UsageRecord`/`FoundersBadge`/`EntitlementGrant`/`TenantLimitOverride` get `BroadcasterId` + tenant filter; `Subscription`, `Invoice`, `EntitlementGrant`, `TenantLimitOverride` and `PricedUnit` also the soft-delete filter; `[VC:enum]` converters on all status/key text columns; `[PII-shred]` cipher columns mapped as `text`. The cipher columns (`StripeCustomerIdCipher`, `BillingEmailCipher`) encrypt/decrypt at the service layer (never in EF) through `IFieldCipher` (AES-256-GCM AEAD) composed over `ISubjectKeyService.ProtectAsync`/`UnprotectAsync` — the field vault owned by `gdpr-crypto.md` §3.2/§3.4 that **replaces** the retired AES-CBC `IEncryptionService` (which could not crypto-shred). They are keyed by the per-subject DEK from `ISubjectKeyService`: `Subscription.SubjectKeyId guid? FK→CryptoKey` (schema N.3) names the DEK, and destroying it crypto-shreds the customer/email ciphertext. This matches how identity-auth and discord encrypt OAuth tokens via the same field vault. This subsystem only **consumes** `IFieldCipher`/`ISubjectKeyService`; both are registered by `gdpr-crypto.md` §7, not here.

**Deployment-profile adapters (chosen by DI):**

- **Billing provider.** `IStripeGateway` (Infrastructure) wraps all Stripe HTTP/SDK calls behind one interface so the data-plane services stay testable and self-host carries zero Stripe dependency.
  - SaaS (`DeploymentProfile.Mode == saas`): `StripeGateway` (real Stripe API via `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience`, hand-rolled thin client — no heavy SDK unless it earns its place).
  - self-host (`self_host_lite`/`self_host_full`): `NullBillingGateway` — checkout/portal/webhook are no-ops; every channel resolves to the **free/founder unlimited entitlement**; `IUsageMeteringService.RecordAsync` is a no-op; founders badge available (self-host = free, forever).
- **Metering report job.** `UsageBillingReportService : BackgroundService` (`PeriodicTimer`) registered **only in the SaaS profile**, guarded by `IRunOnceGuard` (no-op on lite) to prevent multi-instance double-report. Calls `IUsageMeteringService.ReportUnbilledUsageToStripeAsync`.
- The cipher columns ride the existing field-vault adapter (`local_aes` vs `kms_envelope`, profile-selected by `gdpr-crypto.md`) via `ISubjectKeyService` + `IFieldCipher` — no separate billing adapter.

Seed: `BillingTierSeeder` (`NomNomzBot.Infrastructure/Content/Billing/`, an `ISeeder`) seeds the global reference data. Three **public** hosted plans are seeded — `base` ($3.99, `IsPublic=true`), `pro` ($7.99, `IsPublic=true`), `premium` ($14.99, `IsPublic=true`) — plus the **non-public** `free` marker row (`IsPublic=false`, `PriceCents=0`) used solely as the self-host / unbilled tag; `free` is never surfaced as a cloud plan. `TierLimit` rows are seeded for `base`/`pro`/`premium` for the four COST_DRIVING registry keys only (`tts_max_characters`, `sandbox_exec_ms`, `sound_clip_storage_bytes`, `channel_asset_storage_bytes`); the seeder also backfills any COST_DRIVING key added to the catalogue later. NEAR_FREE keys have no `TierLimit` rows — their value is the registry safety baseline (§8). **Self-host receives no `TierLimit` rows — its unlimited entitlement resolves every COST_DRIVING limit to `-1`.**

---

### 8. Limited resources (`LimitedResourceRegistry`)

Every capped resource is declared once in `LimitedResourceRegistry` (`NomNomzBot.Application.Contracts.Billing`). A registry entry is a `LimitedResourceDescriptor(LimitKey, Class, DisplayName, SafetyBaseline)`. The `Class` decides where the limit comes from. Every write path checks it through `IResourceQuotaService` (§3.5) — never by reading `TierLimit` directly.

#### 8.1 The principle — meter cost, never expressiveness

Two classes:

- **NEAR_FREE** — one DB row, effectively free to serve. Capped only against abuse, by a **uniform safety baseline** that is the same for every tenant, self-host included. It is never tier-scaled and never sold as headroom.
- **COST_DRIVING** — maps to a real bill (CPU, TTS, disk, egress, backup). The limit is the tenant's tier `TierLimit` row, read through `IBillingTierService`. Self-host resolves to unlimited (`-1`).

The full template language — `{{if.*}}` conditionals, nesting, pronouns, every namespaced variable, and the `random_response` action — is available to **all** tiers and self-host. Limits never gate expressiveness or the bot's personality.

#### 8.2 The registry

| `LimitKey` | Class | Meters | Baseline / tier source |
|---|---|---|---|
| `custom_commands` | NEAR_FREE | live authored `Command` rows per tenant | safety baseline (in the registry) |
| `timers` | NEAR_FREE | live `Timer` rows per tenant | safety baseline |
| `response_variations_per_trigger` | NEAR_FREE | variation-list length of ONE command or timer (per trigger, not channel-wide) | safety baseline |
| `tts_max_characters` | COST_DRIVING | TTS characters per month | `TierLimit` |
| `sandbox_exec_ms` | COST_DRIVING | script CPU time per month | `TierLimit` |
| `sound_clip_storage_bytes` | COST_DRIVING | live gauge: SUM of `SizeBytes` of live sound clips | `TierLimit` |
| `channel_asset_storage_bytes` | COST_DRIVING | live gauge: SUM of `SizeBytes` of live channel assets | `TierLimit` |

`event_responses` is deliberately **not** in the registry (S-EVENTRESPONSE-NO-CREATE): `EventResponse` rows are a fixed, seeded catalogue keyed by event type, never user-created, so a per-channel limit could never be reached. The numeric values live in code (`LimitedResourceRegistry` for baselines, `BillingTierSeeder` for tier limits), not in this spec.

A structural guard keeps the registry honest: an entity carrying `[CountedResource(limitKey, class)]` (`NomNomzBot.Domain.Billing`) must have a matching registry entry with the same class, or the guard test (`LimitedResourceGuardTests`) fails. A limit that nothing enforces is a truthful-data violation, not a feature.

#### 8.3 Resolution order

`IResourceQuotaService.CheckAsync(broadcasterId, limitKey, resultingCount)` resolves the limit in this order:

1. A live `TenantLimitOverride` for `(broadcasterId, limitKey)` (unexpired, not soft-deleted). It wins over both other sources. It is a single-tenant operator exception, never a way to reconfigure a tier.
2. NEAR_FREE: the registry `SafetyBaseline`.
3. COST_DRIVING: `IBillingTierService.GetLimitAsync` (tier limit; a live `EntitlementGrant` raises the effective tier; self-host → `-1`).

`allowed = limit == -1 || resultingCount <= limit`. The result is a `QuotaCheckDto`; callers branch on `Allowed`, and a denied write returns `Errors.QuotaExceeded(what, limit)` (`QUOTA_EXCEEDED`, HTTP 403).

#### 8.4 Write-path enforcement

Enforcement is **add-time only** and never silently truncates. A create/update path computes the real resulting count and calls `CheckAsync`. Row-counted keys read the current count through `IResourceQuotaService.GetCurrentCountAsync` (the same source the usage report reads), then check `count + 1`.

| Service | Key checked | When |
|---|---|---|
| `CommandService` | `custom_commands`; `response_variations_per_trigger` on the `TemplateResponses` length | before persisting a new command / a longer variation list |
| `TimerManagementService` | `timers`; `response_variations_per_trigger` on the timer's variation list | before persisting a new timer / a longer variation list |
| `SoundClipService` | `sound_clip_storage_bytes` | before storing an upload (`usedBytes + new size`) |
| `ChannelAssetService` | `channel_asset_storage_bytes` | before storing an upload (`usedBytes + new size`) |
| TTS and sandbox metering | `tts_max_characters`, `sandbox_exec_ms` | metered per period through `IUsageMeteringService` (§3.3) |

`GET /channels/{channelId}/billing/limits` (§5.1) returns the truthful usage report for every entry with a count source.

#### 8.5 Grandfather on downgrade

These caps gate **adding**, never **keeping**. If a tenant's tier drops below current usage, existing over-limit rows are **not deleted and continue to work**. Only *new* additions are blocked (`QUOTA_EXCEEDED`) until the tenant is back under the cap. The check compares against the cap only on the add path; it never sweeps or truncates existing rows.

---

### 9. Dependencies (from the stack doc)

- **In-box / 2nd-party only for the data plane:** `Microsoft.EntityFrameworkCore` (+ Npgsql/Sqlite providers via the profile adapter); `Microsoft.Extensions.Http.Resilience` (Stripe `HttpClient` retry/breaker — do not hand-roll); in-box `System.Security.Cryptography` `HMACSHA256` + `CryptographicOperations.FixedTimeEquals` for Stripe webhook signature verification; `IFieldCipher` (AES-256-GCM AEAD) over `ISubjectKeyService` (the crypto-shred-capable field vault from `gdpr-crypto.md` §3.2/§3.4, keyed by `Subscription.SubjectKeyId FK→CryptoKey`) for the `[PII-shred]` cipher columns — consumed, not registered here, and superseding the retired `IEncryptionService`; `Newtonsoft.Json` for app JSON DTOs.
- **`[VC:enum]`/`[VC:JSON]` converters:** hand-rolled `ValueConverter<T,string>` per the persistence decision — no 3rd-party EF-Json package.
- **Background metering:** in-box `BackgroundService` + `PeriodicTimer`; SaaS run-once via `IRunOnceGuard` (`DistributedLock.Postgres` or hand-rolled `pg_try_advisory_lock`).
- **Stripe:** thin hand-rolled `IStripeGateway` over `HttpClient` (the genuine external integration; the Stripe.net SDK is not adopted — §10 decision 1). The surface stays behind the interface so the implementation is swappable without touching any contract here. No new 3rd-party NuGet beyond what the stack doc already lists.
- **No** new dependency is introduced by this subsystem; it composes the stack doc's existing approved set.

---

### 10. Decisions (resolved)

Product model (from the 2026-06-16 design dialogue): self-host is free forever and unlimited. The hosted tier limits sit on real cost drivers (sandbox time, asset hosting, event-store retention, queue sizes). The entry tier is generous: every core feature works, and the paywall gates scale, convenience, advanced features and support, never core capability. Premium gates: custom bot name, higher quotas, priority support or SLA. AI is never a selling point. Launch is invite-only, with the founders badge as a cosmetic perk for early adopters.

1. **Stripe client is a thin hand-rolled `IStripeGateway` over `HttpClient`.** This is the design — consistent with the "hand-roll the Twitch/Helix client" precedent and the minimal-deps rule, with webhook-event typing/parsing done against the `StripeSubscriptionEventDto`/`StripeInvoiceEventDto` shapes (§4). The Stripe.net SDK is not adopted. Because the interface and every service signature are independent of the implementation, the `StripeGateway` impl is swappable behind `IStripeGateway` if a later, deliberate decision elevates the SDK — that swap changes no contract here.
2. **Hosted is paid-only; seeded tier prices are the shipped values, tunable as data.** There is **no free hosted tier** — the cloud entry plan is `base`. `BillingTier.PriceCents` seeds the monetization figures (**$3.99/$7.99/$14.99 → `399`/`799`/`1499` cents for `base`/`pro`/`premium`**); the `free` row is `PriceCents=0`, `IsPublic=false`, and exists only as the self-host / unbilled marker (never a cloud plan). Limits follow the `LimitedResourceRegistry` model (§8): NEAR_FREE limits are a uniform safety baseline held in the registry (self-host included, never tier-scaled); only COST_DRIVING limits are `TierLimit` rows, seeded for the three hosted tiers by `BillingTierSeeder` — self-host gets no rows and resolves every COST_DRIVING limit to `-1`. Tier prices and `TierLimit` values are reference data with no schema or interface impact, so they are re-tunable by editing the seed or through the admin tier editor (`AdminBillingController`, §5.3) without a contract change. They are flagged for owner review before go-live as a business pricing call, but coding proceeds against the shipped values now.

## analytics

Implementable spec for the **analytics** subsystem: the per-viewer and per-channel read models that fold
journaled domain events into queryable aggregates — viewer profiles, watch sessions/streaks, daily rollups —
plus the read API the dashboard consumes and the SaaS-only cross-channel platform stats. Code from this
directly.

Source of truth: locked schema `2026-06-16-database-schema.md` Domain **M** (Analytics: M.1 ViewerProfiles,
M.2 WatchSessions, M.3 WatchStreaks, M.4 MessageActivityDaily, M.5 CommandUsage, M.7 ViewerEngagementDaily,
M.8 ChannelAnalyticsDaily; M.6 removed). Projection contract: `event-store.md` §3.3 (`IProjection` /
`IProjectionRunner`). Library choices: `2026-06-16-stack-and-dependencies.md`. Conforms to the resolved
cross-cutting decisions in `2026-06-16-decisions-resolved.md`.
Analytics does **not** own: the moderation projections **J.4 `UserModerationHistory` / J.5 `UserTrustScore`**
or the **`HeatScore`/`TrustScore`** formula (owned by `moderation.md` via `IModerationProjectionService` +
the canonical `TrustScoreCalculator`); **N.5 `UsageRecord`** tier-usage metering (owned by
`monetization-billing.md`'s `IUsageMeteringService`); **L.1–L.3** leaderboards (owned by `economy.md`).
Analytics is exactly the **Domain M** read models + a read API over them.

### Binding conventions (every signature below obeys these)

- Namespace root `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait`).
- Fallible operations return `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`). Never null,
  never throw for expected failure. Error codes reuse `BaseController.ResultResponse`'s known set
  (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, …).
- **Tenant key `BroadcasterId` is `Guid`** (locked schema §1.1 — `ITenantScoped.BroadcasterId` widened
  `string`→`Guid`). All analytics rows are `Guid`-tenanted; viewer ids are internal `Guid`; Twitch ids are
  indexed `string` attribute columns, never keys.
- Surrogate PKs are `Guid` via `Guid.CreateVersion7()` (M.1 ViewerProfiles, M.3 WatchStreaks); the
  **append-only rollup/log tables use `long` identity** (M.2 WatchSessions, M.4 MessageActivityDaily,
  M.7 ViewerEngagementDaily, M.8 ChannelAnalyticsDaily).
- Repository + `IUnitOfWork`; no raw `DbContext` in controllers. Projection upserts are **idempotent** on the
  table's natural key (replay-safe), never blind insert.
- `[VC:enum]` columns store the short string token. PII columns carry the schema's `[PII-hash]` /
  `[PII-scrub]` tags; analytics never decrypts them — erasure is `gdpr-crypto.md`'s job (§6).
- Responses are `StatusResponseDto<T>` or `PaginatedResponse<T>`; list endpoints page via `PageRequestDto` →
  `PaginationParams` and return `PagedList<T>`.
- Controllers: `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/...")]`, `[Authorize]`, inherit
  `BaseController`, return through `ResultResponse` / `GetPaginatedResponse`.
- DI via typed interfaces (NO MediatR, no Roslyn). M.1/M.3 soft-delete via `SoftDeletableEntity` + global
  filter; append-only tables carry `CreatedAt` only.
- The single injected clock is `TimeProvider` (`platform-conventions.md` §3.11) — drives "today" for daily
  rollup bucketing; never `DateTimeOffset.UtcNow`.

---

### 1. Entities

This subsystem **owns** six Domain M read-model tables, each rebuilt by a projection that folds journaled
events. **Data is permanent** (no retention/auto-purge — `2026-06-16-gdpr-and-data.md`); the only removal is
manual GDPR erasure, which scrubs PII on the M.1 anchor and leaves the no-PII channel aggregate (M.8) intact.

| Table | Kind | Projection | Folded from (journaled events) |
|---|---|---|---|
| **M.1 `ViewerProfiles`** `[soft-delete]` | per-viewer aggregate (anonymization anchor) | `ViewerProfileProjection` | viewer activity, chat message, command executed, reward redeemed, song request fulfilled, follow, subscribe |
| **M.2 `WatchSessions`** `[APPEND-ONLY]` | per-stream attendance window | `WatchSessionProjection` | `stream.online`/`stream.offline` (session bounds) + viewer activity (presence) |
| **M.3 `WatchStreaks`** | consecutive-stream streak | `WatchStreakProjection` | per-stream attendance close (folds from completed M.2 sessions' stream-day) |
| **M.4 `MessageActivityDaily`** | per-viewer daily message count | `MessageActivityDailyProjection` | chat message |
| **M.7 `ViewerEngagementDaily`** | per-viewer daily engagement rollup | `ViewerEngagementDailyProjection` | chat message, command executed, reward redeemed, song request, currency earned/spent, game played |
| **M.8 `ChannelAnalyticsDaily`** (no PII) | per-channel daily rollup | `ChannelAnalyticsDailyProjection` | all of the above + follow/subscribe/cheer + presence (UniqueChatters, PeakViewers) |

References (owned elsewhere, analytics **reads** only): **M.5 `CommandUsage`** (written at execution by
`commands-pipelines.md` — analytics queries it for command drill-downs but does not project it; command
*aggregates* in M.1/M.4/M.7 fold from `CommandExecutedEvent`, not from M.5); **J.4/J.5** (`moderation.md`);
**L.1–L.3** (`economy.md`); **EventJournal/ProjectionCheckpoint** (`event-store.md`); **CryptoKey/erasure**
(`gdpr-crypto.md`).

#### 1.1 Watch-session presence (the one modeling decision)

Twitch exposes no reliable per-viewer presence stream, so a watch session is **derived**, not received:
`WatchSessionProjection` opens a session for a viewer on their **first activity event** (chat / command /
redemption) inside a live window (between `stream.online` and `stream.offline`) and extends `EndedAt` on each
subsequent activity; `stream.offline` closes all open sessions for the channel. `PresenceConfirmed = true`
once the viewer has ≥ 2 activity events spaced ≥ 60 s apart in the window (the anti-AFK basis economy's
watch-time earning consumes). `DurationSeconds` = `EndedAt − StartedAt`. This makes watch-time a function of
**demonstrated** presence (chat/interaction), never a lurker heuristic — deterministic and replay-stable.

#### 1.2 Daily rollup bucketing

Daily tables (M.4, M.7, M.8) bucket by `ActivityDate` = the **channel-local** calendar date of the event's
`OccurredAt` (the broadcaster's timezone from `Channels`, falling back to UTC). Each projection upserts the
`(BroadcasterId, [ViewerUserId,] ActivityDate)` row, incrementing counters — idempotent on replay because the
journal is replayed in order and each event carries a stable `EventId` the projection dedupes against the
checkpoint (`event-store.md` §3.3: re-apply is an upsert, never a blind `+1`).

---

### 2. Domain events

**None.** Analytics is a pure read-side projector: it consumes the existing event catalogue and emits **no new
domain events** (consistent with `event-store.md` §2 — "the store does not invent per-action events"). Live
dashboard updates are pushed by the projections through `DashboardHub` (SignalR) as a side effect, not as
journaled events. Projection lifecycle (rebuild/lag/fault) is surfaced by the event-store's existing
`ReplayStatusChangedEvent` + `IProjectionRunner` checkpoints, not re-invented here.

---

### 3. Service interfaces

All interfaces in `NomNomzBot.Application/Contracts/Analytics/`; implementations in
`NomNomzBot.Infrastructure/Analytics/` (projections) and `NomNomzBot.Infrastructure/Services/Analytics/`
(read services). Every fallible op returns `Result`/`Result<T>`.

#### 3.1 Projections (each implements `event-store.md` §3.3 `IProjection`)

Six classes, all `IsGlobal = false` (per-tenant checkpoint), registered multi like every `IProjection`. Each
declares its `Name` (= `ProjectionCheckpoint.ProjectionName`), its `SubscribedEventTypes` (the runner skips
others), an idempotent `ApplyAsync` (upsert on the table's natural key), and `ResetAsync` (truncate the
scope's rows before a rebuild-from-zero). They hold **no read API** — they only build tables.

| Projection | `Name` | Natural key (upsert) | Builds |
|---|---|---|---|
| `ViewerProfileProjection` | `viewer-profile` | `(BroadcasterId, ViewerUserId)` | M.1 — first/last seen, lifetime totals, follower/sub flags, sub tier |
| `WatchSessionProjection` | `watch-session` | `(BroadcasterId, ViewerUserId, StreamId, StartedAt)` | M.2 — §1.1 derivation |
| `WatchStreakProjection` | `watch-streak` | `(BroadcasterId, UserId)` | M.3 — current/max streak from per-stream attendance |
| `MessageActivityDailyProjection` | `message-activity-daily` | `(BroadcasterId, ViewerUserId, ActivityDate)` | M.4 |
| `ViewerEngagementDailyProjection` | `viewer-engagement-daily` | `(BroadcasterId, ViewerUserId, ActivityDate)` | M.7 |
| `ChannelAnalyticsDailyProjection` | `channel-analytics-daily` | `(BroadcasterId, ActivityDate)` | M.8 |

`ViewerProfileProjection` honors `ViewerProfiles.IsAnalyticsOptedOut`: when a viewer is opted out the projection
still maintains the **anchor row** (so erasure has a target and follower/sub flags stay correct) but **stops
incrementing** the per-viewer engagement counters in M.1/M.4/M.7 for that viewer; the no-PII channel aggregate
(M.8) keeps counting (it carries no viewer identity). Opt-out is read from the profile; the toggle itself is
set via §3.2.

#### 3.2 `IViewerAnalyticsService` — per-viewer read + opt-out

```csharp
namespace NomNomzBot.Application.Contracts.Analytics;

public interface IViewerAnalyticsService
{
    // One viewer's aggregate profile (M.1) for this channel. NOT_FOUND if the viewer never appeared.
    Task<Result<ViewerProfileDto>> GetProfileAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Ranked/filtered viewer list (M.1) — top by watch-time/messages/commands/redemptions. Paged.
    Task<Result<PagedList<ViewerProfileListItemDto>>> ListProfilesAsync(Guid broadcasterId, ViewerProfileQuery query, PaginationParams paging, CancellationToken ct = default);

    // One viewer's daily engagement series (M.7) over a date range (inclusive, channel-local dates).
    Task<Result<IReadOnlyList<ViewerEngagementDailyDto>>> GetEngagementSeriesAsync(Guid broadcasterId, Guid viewerUserId, DateOnly from, DateOnly to, CancellationToken ct = default);

    // One viewer's attendance streak (M.3).
    Task<Result<WatchStreakDto>> GetStreakAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Viewer-controlled opt-out of per-viewer analytics (sets M.1 IsAnalyticsOptedOut). Aggregates (M.8) are
    // unaffected. Idempotent.
    Task<Result> SetAnalyticsOptOutAsync(Guid broadcasterId, Guid viewerUserId, bool optedOut, CancellationToken ct = default);
}
```

#### 3.3 `IChannelAnalyticsService` — per-channel read

```csharp
namespace NomNomzBot.Application.Contracts.Analytics;

public interface IChannelAnalyticsService
{
    // Channel daily aggregate series (M.8) over a date range — the chart/time-series source.
    Task<Result<IReadOnlyList<ChannelAnalyticsDailyDto>>> GetDailySeriesAsync(Guid broadcasterId, DateOnly from, DateOnly to, CancellationToken ct = default);

    // Headline summary over a range: totals + deltas vs the preceding equal-length window (folded from M.8).
    Task<Result<ChannelAnalyticsSummaryDto>> GetSummaryAsync(Guid broadcasterId, DateOnly from, DateOnly to, CancellationToken ct = default);

    // Top viewers for the channel over a range by a chosen metric (folds M.7) — leaderboard-adjacent but NOT
    // the economy leaderboard (no currency ranking, no opt-out-config; respects M.1 IsAnalyticsOptedOut).
    Task<Result<IReadOnlyList<TopViewerDto>>> GetTopViewersAsync(Guid broadcasterId, TopViewerMetric metric, DateOnly from, DateOnly to, int top, CancellationToken ct = default);

    // The channel's stream history, newest first — the per-stream analytics entry point. Paged.
    Task<Result<PagedList<StreamListItemDto>>> ListStreamsAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // One stream's aggregates, window-folded between its start and end (or now while it is live).
    Task<Result<StreamAnalyticsDto>> GetStreamAsync(Guid broadcasterId, string streamId, CancellationToken ct = default);

    // The channel's activity over a range, broken out by streaming platform (PRODUCT-ALIGNMENT D1: one channel,
    // many platform connections). Only providers with real activity in the range appear — never a zero
    // placeholder — and only metrics whose source event carries a platform tag are broken out.
    Task<Result<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>> GetPlatformSummaryAsync(Guid broadcasterId, DateOnly from, DateOnly to, CancellationToken ct = default);
}
```

#### 3.4 `IPlatformAnalyticsService` — SaaS-only cross-channel stats

Platform-global basic stats for the SaaS operator dashboard — cross-tenant, **Plane-C** (platform IAM) gated.
There is **one** implementation, `PlatformAnalyticsService`, and it **self-gates on the deployment mode**: it reads
`DeploymentContext.Mode` (never "does any `IamPrincipal` row exist" — self-host bootstraps a real owner principal)
and, when the mode is not `Saas`, returns `FEATURE_DISABLED` (a self-host operator sees only their own channel via
§3.3; there is no cross-tenant view). On **SaaS** it folds `ChannelAnalyticsDaily` across tenants. There is no
`NullPlatformAnalyticsService` adapter and no profile-specific registration. The range is validated first
(`from ≤ to`, span ≤ 366 days → `VALIDATION_FAILED`).

```csharp
namespace NomNomzBot.Application.Contracts.Analytics;

public interface IPlatformAnalyticsService
{
    // Cross-tenant basic stats: active channels, total events processed, daily-active channels, aggregate
    // message/redemption/command volume. No per-viewer PII crosses the tenant boundary.
    Task<Result<PlatformAnalyticsDto>> GetPlatformStatsAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
}
```

---

### 4. DTOs / contracts

`NomNomzBot.Application/Contracts/Analytics/`, serialized **Newtonsoft.Json**.

#### Responses

- `ViewerProfileDto` — `ViewerUserId, ViewerTwitchUserId, DisplayName?, FirstSeenAt?, LastSeenAt?,
  TotalWatchSeconds, TotalMessages, TotalCommandsUsed, TotalRedemptions, TotalSongRequests, IsFollower,
  IsSubscriber, SubTier?, IsAnalyticsOptedOut`.
- `ViewerProfileListItemDto` — `ViewerUserId, DisplayName?, TotalWatchSeconds, TotalMessages, LastSeenAt?`.
- `ViewerEngagementDailyDto` — `ActivityDate, WatchSeconds, MessageCount, CommandCount, RedemptionCount,
  SongRequestCount, CurrencyEarned, CurrencySpent, GamesPlayed`.
- `WatchStreakDto` — `CurrentStreak, MaxStreak, LastSeenDate`.
- `ChannelAnalyticsDailyDto` — `ActivityDate, UniqueChatters, TotalMessages, TotalWatchSeconds, NewFollowers,
  NewSubscribers, BitsCheered, CommandsRun, RedemptionsCount, SongRequests, CurrencyEarnedTotal,
  CurrencySpentTotal, GamesPlayed, PeakViewers?`.
- `ChannelAnalyticsSummaryDto` — the M.8 counters summed over the range **plus** a `Deltas` block (% change vs
  the preceding equal window) and `PeakViewers` (max over range).
- `TopViewerDto` — `ViewerUserId, DisplayName?, MetricValue` (the chosen `TopViewerMetric`).
- `StreamListItemDto` — `StreamId, Title?, GameName?, StartedAt?, EndedAt?, DurationSeconds?, PeakViewers?` (one
  row of the stream history list, newest first).
- `StreamAnalyticsDto` — `StreamId, Title?, GameName?, StartedAt?, EndedAt?, DurationSeconds?, PeakViewers?,
  TotalMessages, UniqueChatters, NewFollowers, NewSubscribers, CheersCount, CommandsRun, RedemptionsCount,
  Transcript` (`IReadOnlyList<VoiceTranscriptSegmentDto>`). Counts are window-folded from the raw activity between
  `StartedAt` and `EndedAt` (or now while live); `PeakViewers` is the value the status poller stamps.
- `ChannelAnalyticsPlatformSummaryDto` — `Provider, TotalMessages, UniqueChatters, NewFollowers, NewSubscribers,
  BitsCheered` (one streaming platform's slice of the range).
- `PlatformAnalyticsDto` — `ActiveChannels, DailyActiveChannels, TotalEventsProcessed, TotalMessages,
  TotalRedemptions, TotalCommandsRun` over the range (no per-tenant identity).

#### Requests / queries

- `ViewerProfileQuery` — `string? Search` (display-name prefix), `ViewerProfileSort Sort`
  (`watch|messages|commands|redemptions|last_seen`), `bool? FollowersOnly, SubscribersOnly`.
- `TopViewerMetric` enum — `watch_seconds | messages | commands | redemptions | currency_earned`.
- `DateOnly from/to` range params (validated `from ≤ to`, span ≤ 366 days → `VALIDATION_FAILED`).

---

### 5. Controller endpoints

New `AnalyticsController` (channel-scoped) + `PlatformAnalyticsController` (platform) under
`NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, inherit `BaseController`, `[Authorize]`. Channel
`{channelId}` → `Guid broadcasterId` via tenant middleware + `IChannelAccessService`.

**Role gate** (schema B.3 `ActionDefinitions`). Channel keys are **management** plane (read-only dashboard
data — `Moderator` floor); the platform endpoint is **Plane-C** (`[Authorize(Policy="platform:analytics:read")]`,
the policy name IS the IAM permission key). Self-or-Gate-2: a viewer may read **their own** profile/streak/
engagement without a management role (the `{viewerUserId}` equals the caller's user id); otherwise the
management floor applies. Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync`.

#### AnalyticsController — `api/v{version}/channels/{channelId}/analytics`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/channel/daily` | `?from&to` | `StatusResponseDto<IReadOnlyList<ChannelAnalyticsDailyDto>>` | management / Moderator · `analytics:read` |
| GET | `/channel/summary` | `?from&to` | `StatusResponseDto<ChannelAnalyticsSummaryDto>` | management / Moderator · `analytics:read` |
| GET | `/channel/by-platform` | `?from&to` | `StatusResponseDto<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>` | management / Moderator · `analytics:read` |
| GET | `/channel/top-viewers` | `?metric&from&to&top` | `StatusResponseDto<IReadOnlyList<TopViewerDto>>` | management / Moderator · `analytics:read` |
| GET | `/streams` | `PageRequestDto` | `PaginatedResponse<StreamListItemDto>` | management / Moderator · `analytics:read` |
| GET | `/streams/{streamId}` | — | `StatusResponseDto<StreamAnalyticsDto>` | management / Moderator · `analytics:read` |
| GET | `/viewers` | `ViewerProfileQuery`+`PageRequestDto` | `PaginatedResponse<ViewerProfileListItemDto>` | management / Moderator · `analytics:viewer:read` |
| GET | `/viewers/{viewerUserId}` | — | `StatusResponseDto<ViewerProfileDto>` | management / Moderator · `analytics:viewer:read` (self-or-Gate-2; `optedOut: false` is self only) |
| GET | `/viewers/{viewerUserId}/engagement` | `?from&to` | `StatusResponseDto<IReadOnlyList<ViewerEngagementDailyDto>>` | management / Moderator · `analytics:viewer:read` (self-or-Gate-2; `optedOut: false` is self only) |
| GET | `/viewers/{viewerUserId}/streak` | — | `StatusResponseDto<WatchStreakDto>` | management / Moderator · `analytics:viewer:read` (self-or-Gate-2; `optedOut: false` is self only) |
| POST | `/viewers/{viewerUserId}/opt-out` | `{ bool optedOut }` | `StatusResponseDto<object>` | management / Moderator · `analytics:viewer:read` (self-or-Gate-2; `optedOut: false` is self only) |

#### PlatformAnalyticsController — `api/v{version}/platform/analytics`

| Verb | Route | Request | Response | Plane / key |
|---|---|---|---|---|
| GET | `/stats` | `?from&to` | `StatusResponseDto<PlatformAnalyticsDto>` | Plane-C · `platform:analytics:read` (SaaS only; the service self-gates — self-host → `FEATURE_DISABLED`) |

---

### 6. GDPR / anonymization touchpoint

`ViewerProfiles` (M.1) is the schema's **anonymization anchor**. Analytics does not own erasure — on a
`gdpr-crypto.md` erasure request, that subsystem scrubs the M.1 `[PII-scrub]` snapshots
(`UsernameSnapshot`/`DisplayNameSnapshot`) and neutralizes the `[PII-hash]` `ViewerTwitchUserId` for the
subject across M.1/M.3 and the `ArgsSnapshot` on M.5, then crypto-shreds the subject DEK. The **counts survive**
(they are not PII): M.8 carries no viewer identity at all, and M.1/M.4/M.7 keep their aggregates against an
anonymized anchor. Analytics' only obligation is that its projections **never re-materialize** scrubbed PII on
replay — the projections read identity from the (now anonymized) journal payloads via
`IEventPayloadProtector`, so a shredded payload projects as anonymized. No analytics endpoint returns raw PII
beyond the display-name snapshot the dashboard already shows.

---

### 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`. **Nothing here is registered by hand.** Projections are
discovered by `AddImplementationsOf<IProjection>` (scoped, multi-registered) — drop a projection class into the
Infrastructure assembly and it is live next boot; the six Domain M projections are picked up this way. Read services
(`ViewerAnalyticsService`, `ChannelAnalyticsService`, `PlatformAnalyticsService`) are scoped (DbContext) and
registered by the `AddServicesByConvention` scan (class name ends in `Service`). Implementations live in
`NomNomzBot.Infrastructure/Analytics/` (projections) and `.../Services/Analytics/` (read services).

```csharp
// Event store — projections, discovered by convention (scoped, multi-registered IProjection)
services.AddImplementationsOf<IProjection>(infrastructure, ServiceLifetime.Scoped);

// Read services: IViewerAnalyticsService, IChannelAnalyticsService, IPlatformAnalyticsService —
// registered by AddServicesByConvention (no explicit line).
```

`PlatformAnalyticsService` is the only `IPlatformAnalyticsService`; it self-gates on `DeploymentContext.Mode` (§3.4),
so no deployment-profile override exists.

The projections run under the event-store's existing `IProjectionRunner` (no bespoke hosted service);
checkpoints, lag, rebuild, and pause/resume are the event-store's surface.

---

### 8. Dependencies (from the stack doc)

- **`event-store.md`** — `IProjection`/`IProjectionRunner`/`ProjectionCheckpoint` (the projection runtime),
  `EventJournal` (the only replay source), `IEventPayloadProtector` (reads identity from journal payloads,
  honoring crypto-shred).
- **`commands-pipelines.md`** — emits `CommandExecutedEvent` (folded into M.1/M.4/M.7) and writes M.5
  `CommandUsage` at the source (analytics reads it for drill-downs).
- **`rewards.md`** — `RewardRedeemedEvent` → `TotalRedemptions` / `RedemptionCount`.
- **`twitch-eventsub.md`** — `stream.online`/`stream.offline` (session bounds), follow/subscribe/cheer events
  (M.8 counters), chat-message event (presence + M.4).
- **`economy.md`** — currency earned/spent + game-played events (M.7/M.8 columns). Analytics does **not** read
  economy's tables; it folds the journaled events.
- **`gdpr-crypto.md`** — erasure scrubs the M.1 anchor; analytics projections respect shredded payloads.
- **`monetization-billing.md`** — owns N.5 usage metering; analytics provides **no** metering (decoupled).
- **`TimeProvider`** — channel-local "today" bucketing.

---

### 9. Decisions (resolved)

1. **Analytics owns Domain M only** (M.1, M.2, M.3, M.4, M.7, M.8 as projections). J.4/J.5 + Heat/Trust stay
   with `moderation.md`; N.5 usage stays with `monetization-billing.md`; L.* leaderboards stay with
   `economy.md`.
2. **No HeatScore formula here.** `HeatScore`/`TrustScore` are J.5 (moderation), computed by the canonical
   `TrustScoreCalculator`. Analytics neither stores nor formulas them. (If the heat-accumulation weighting is
   genuinely unspecified, that gap belongs in `moderation.md`, the J.5 owner — not here.)
3. **Watch sessions are derived from demonstrated activity inside live windows** (§1.1), not from a phantom
   presence stream; `PresenceConfirmed` needs ≥ 2 activity events ≥ 60 s apart. Deterministic + replay-stable.
4. **Daily rollups bucket by channel-local date** and upsert idempotently — replay rebuilds identical numbers.
5. **Pure read-side: zero new domain events.** Live updates push via `DashboardHub`; projection lifecycle uses
   the event-store's existing replay events + checkpoints.
6. **Platform (cross-channel) analytics is SaaS-only**, Plane-C gated; `PlatformAnalyticsService` self-gates on the
   deployment mode and returns `FEATURE_DISABLED` off SaaS, so a self-host operator sees only their own channel.
7. **Permanent storage, manual erasure only** — no retention/auto-purge; M.1 is the anonymization anchor,
   counts survive erasure (M.8 is PII-free by construction).

## stream-admin

Directly-implementable interface contract. Owner codes from this first-try. No ambiguity intended.

**Scope:** three cohesive areas.
- **Stream tools** — title/game/tag edits with a role floor (Twitch defines our defaults: on Twitch, Editors edit stream info while Moderators only moderate chat, so title/game/tags floor at Editor), per-game/per-segment presets, scheduled changes (mid-stream segment switch). Helix-backed.
- **Platform admin console (Plane-C IAM)** — operator IAM (roles/permissions/principals/assignments), audited support access (`tenant:access`, logged), tenant suspend/read, feature-flag administration. Default-deny, least-privilege, every cross-tenant act audited.
- **IPC developer mode** — opt-in (off by default), key-gated, local-socket-only tokenless dev hook-in. Never exposed remotely.

**Binding conventions (apply to every type below):** C# namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (never `.Result`/`.Wait`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` + `[Route("api/v{version:apiVersion}/...")]`; **Newtonsoft.Json** for app JSON (every `[VC:JSON]` column is a hand-rolled `ValueConverter<T,string>` + `ValueComparer`); surrogate PKs = `Guid` via `Guid.CreateVersion7()`; Twitch ids are indexed attribute columns; tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`); soft-delete (`IsDeleted`/`DeletedAt`) global filter; deployment-profile adapters chosen by DI.

> **Convention reconciliation (load-bearing — read once).** The locked schema widens `BroadcasterId` `string`→`Guid` and demotes raw-Twitch-id PKs to indexed `Twitch*Id` attribute columns (schema §1.1). **This spec is written to the locked post-rebuild model: every tenant key is `Guid`** — and the rebuilt code matches it: `PipelineExecutionContext.BroadcasterId` is `Guid`, and the Helix surface is `Guid`-keyed end-to-end (e.g. `ITwitchChannelsApi.ModifyChannelInformationAsync(Guid broadcasterId, …)` resolves `Channels.TwitchChannelId` internally before the Helix call). New service interfaces below take `Guid`; do **not** reintroduce `string` tenant keys.

---

### 1. Entities

All tables are defined in the **LOCKED** schema `.claude/docs/design/spec/data-schema.md`. This subsystem **owns** (reads + writes) the following; it does not redefine them — fields/types are authoritative there. Key columns restated only for the surface this spec touches.

#### Stream tools
- **`StreamPresets`** (schema F.10) `[soft-delete, tenant]` — saved title/game/tag presets.
  Key fields: `Id Guid PK`, `BroadcasterId Guid FK→Channels`, `Name string(100)`, `Title string(255)?`, `GameId string(50)?`, `GameName string(255)?`, `Language string(8)?`, `Tags text? [VC:JSON List<string>]`, `ContentLabels text? [VC:JSON List<string>]`, `IsBrandedContent bool`, `SortOrder int`. **Unique** `(BroadcasterId, Name)`.
- **`ScheduledStreamChanges`** (schema F.11) `[soft-delete, tenant]` — queued title/game/tag changes applied at `ScheduledFor`.
  Key fields: `Id Guid PK`, `BroadcasterId Guid FK→Channels`, `StreamPresetId Guid? FK→StreamPresets`, `Title string(255)?`, `GameId string(50)?`, `GameName string(255)?`, `Tags text? [VC:JSON]`, `ContentLabels text? [VC:JSON]`, `ScheduledFor timestamp`, `Status string(20) [VC:enum] pending|applied|failed|canceled`, `AppliedAt timestamp?`, `LastError string(1000)?`, `CreatedByUserId Guid? FK→Users`. **Index** `(BroadcasterId, ScheduledFor)`, `(Status, ScheduledFor)` (due-now sweep).
- **`Channels`** (schema A.2) — read/write **current** values only: `Title`, `GameId`, `GameName`, `Language`, `Tags [VC:JSON]`, `ContentLabels [VC:JSON]`, `IsBrandedContent`, `Status`, `SuspendedAt`, `SuspendedReason`. (Presets/scheduled changes never live here; the scheduler writes `Channels` current values when it applies.)
- **`ActionDefinitions`** (schema B.3) `[GLOBAL, seed]` — read-only here: the role-floor catalog. Relevant rows: `channel:title:write`, `channel:game:write`, `channel:tags:write`, `channel:ccl:write`, `channel:language:write`, `channel:brandedcontent:write`, `channel:extensions:write` — all seeded `FloorLevel = Editor` (Twitch defines our defaults: native Editors edit stream info, Moderators only moderate chat). The role floor is resolved through this table, never hard-coded. (CCL / `BroadcasterLanguage` / branded-content carry the same `channel:manage:broadcast` Twitch scope and the same Editor floor as title/game/tags; `channel:extensions:write` gates the extensions-config write, Twitch scope `user:edit:broadcast`.)
- **`ChannelActionOverrides`** (schema B.4) — read-only here: per-channel raise/lower of the above action levels (floor-clamped).

#### Platform admin (Plane-C IAM)
- **`IamPermissions`** (C.1) `[GLOBAL, seed]` — `Key` e.g. `tenant:read`, `tenant:suspend`, `tenant:access`, `featureflag:write`, `audit:read`, `iam:manage`.
- **`IamRoles`** (C.2) `[GLOBAL, soft-delete]`, **`IamRolePermissions`** (C.3) M2M, **`IamPrincipals`** (C.4) `[GLOBAL, soft-delete]` (employee/service_account), **`IamRoleAssignments`** (C.5) — bind principal→role, optional `ScopeChannelId` (one-tenant narrow), `ExpiresAt` (break-glass).
- **`Channels`** (A.2) — admin writes `Status`/`SuspendedAt`/`SuspendedReason` for suspend; reads for tenant listing.
- **`FeatureFlag`** + **`FeatureFlagOverride`** (P.13) — global flag definition (rollout %, `MinTierId` FK→`BillingTier`, consent/deployment gating) + per-tenant override `(FeatureFlagId, BroadcasterId)` unique.
- **`IamAuditLog`** (O.9) `[APPEND-ONLY]` — the canonical Plane-C accountability log: `PrincipalId`, `Permission`, `TargetBroadcasterId?`, `TargetResource?`, `Justification?`, `BreakGlass bool`, `Outcome allowed|denied`, `SourceIpCipher? [PII-shred]`, `OccurredAt`. Every privileged/cross-tenant operator action (incl. `tenant:access`) writes one row.
- **`ComplianceAuditLog`** (O.10) `[APPEND-ONLY]` — read-only here (admin audit-search surface includes erasure/export/consent/retention rows).

#### IPC developer mode
- **`IpcDevModeKeys`** (A.5) `[soft-delete]` — `Id Guid PK`, `KeyHash string(64) Unique`, `Label string(100)?`, `IsEnabled bool` (off by default), `CreatedByUserId Guid? FK→Users`, `ExpiresAt timestamp?`. Hashed local-IPC gate key; never remote.
- **`DeploymentProfile`** (P.12) `[GLOBAL, single-row]` — read-only here: `ExposureModel` and `Mode` gate whether the IPC socket may even start (lite/self-host only).

---

### 2. Domain events

All inherit `NomNomzBot.Domain.Platform.DomainEventBase` — the canonical, authoritative **abstract class** (platform-conventions §2.0): it provides `Guid EventId` (UUIDv7), `Guid BroadcasterId` (the locked UUIDv7 tenant key; `Guid.Empty` = platform-level), and `DateTimeOffset OccurredAt`. Events are **sealed classes** (`public sealed class XEvent : DomainEventBase`), never records. They **must NOT redeclare** `EventId`/`BroadcasterId`/`OccurredAt` — they add only their own payload fields, and the publisher sets the inherited `BroadcasterId` for tenant-scoped events. Match the existing init-property style (`FeatureToggledEvent`, `ChannelUpdatedEvent`). Events live beside their domain: Plane-C admin events in `NomNomzBot.Domain/Identity/Events/PlatformAdminEvents.cs` (namespace `NomNomzBot.Domain.Identity.Events`), feature-flag events in `NomNomzBot.Domain/Platform/Events/`.

**As-built status.** The two stream-tools events below (`StreamMetadataUpdatedEvent`, `ScheduledStreamChangeAppliedEvent`) are **not built** — there is no `IStreamToolsService` yet (§3.1). The four Plane-C events are built; the snippets show their as-built shape.

```csharp
// Fired after stream title/game/tags successfully pushed to Twitch + persisted to Channels.
// Tenant-scoped: publisher sets the inherited DomainEventBase.BroadcasterId (do not redeclare it).
public sealed class StreamMetadataUpdatedEvent : DomainEventBase
{
    public string? NewTitle { get; init; }
    public string? NewGameId { get; init; }
    public string? NewGameName { get; init; }
    public List<string>? NewTags { get; init; }
    public required string Source { get; init; }          // "manual" | "preset" | "scheduled"
    public Guid? AppliedPresetId { get; init; }            // set when Source == "preset"|"scheduled"
    public Guid? ActorUserId { get; init; }                // null for scheduler-driven
}

// Fired when a scheduled change is applied (success or failure terminal).
// Tenant-scoped: publisher sets the inherited DomainEventBase.BroadcasterId (do not redeclare it).
public sealed class ScheduledStreamChangeAppliedEvent : DomainEventBase
{
    public required Guid ScheduledChangeId { get; init; }
    public required bool Succeeded { get; init; }
    public string? Error { get; init; }                    // set when Succeeded == false
}

// Fired when an operator begins audited support access to a tenant (tenant:access).
// Platform-scoped (Plane-C operator action): inherited DomainEventBase.BroadcasterId stays Guid.Empty;
// the affected tenant rides in the TargetBroadcasterId payload field. (The justification is on the
// IamAuditLog row, not on the event.) Ending the access writes a closing audit row and no event.
public sealed class TenantAccessGrantedEvent : DomainEventBase
{
    public required Guid PrincipalId { get; init; }
    public required Guid TargetBroadcasterId { get; init; }
    public required Guid AccessGrantId { get; init; }      // the created IamRoleAssignment.Id — revoking it ends the access
    public required bool BreakGlass { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

// Fired when an operator suspends / un-suspends a tenant (tenant:suspend).
// Platform-scoped (Plane-C operator action): inherited DomainEventBase.BroadcasterId stays Guid.Empty;
// the affected tenant rides in the TargetBroadcasterId payload field.
public sealed class TenantSuspensionChangedEvent : DomainEventBase
{
    public required Guid PrincipalId { get; init; }
    public required Guid TargetBroadcasterId { get; init; }
    public required string NewStatus { get; init; }        // "active" | "suspended" | "platform_banned"
    public string? Reason { get; init; }
}

// Fired when an operator starts / ends an act-as impersonation session (user:impersonate). The session rides
// on an open support-access grant; AccessGrantId is that grant AND the minted act-as token's `sid` claim.
// Platform-scoped: inherited BroadcasterId stays Guid.Empty. The tenant owner is notified from these events.
public sealed class ImpersonationStartedEvent : DomainEventBase
{
    public required Guid OperatorPrincipalId { get; init; }
    public required Guid TargetUserId { get; init; }
    public required Guid AccessGrantId { get; init; }
    public required DateTime ExpiresAt { get; init; }
}

public sealed class ImpersonationEndedEvent : DomainEventBase
{
    public required Guid OperatorPrincipalId { get; init; }
    public required Guid TargetUserId { get; init; }
    public required Guid AccessGrantId { get; init; }
}

// Fired when an OPERATOR administers a feature flag (global definition or per-tenant override) from the admin
// console — the Plane-C audit-trail event. Distinct from the platform-conventions `FeatureFlagChangedEvent`
// (cache-invalidation event: FlagKey only, BroadcasterId carries the tenant). Lives in
// NomNomzBot.Domain.Platform.Events. Platform-scoped: inherited BroadcasterId stays Guid.Empty.
public sealed class FeatureFlagAdministeredEvent : DomainEventBase
{
    public required string FlagKey { get; init; }
    public required string Action { get; init; }           // "flag_set" | "override_set" | "override_removed"
    public Guid? ActorUserId { get; init; }
}
```

> Existing `FeatureToggledEvent` (per-channel feature on/off, key+bool) is a **different, narrower** event, published by `FeatureService.ToggleFeatureAsync` after every channel toggle (the event bus delivers it; no built-in handler consumes it yet); do not collapse `FeatureFlagAdministeredEvent` into it. Likewise it is **not** the platform-conventions `FeatureFlagChangedEvent` (which `IFeatureFlagService` raises to invalidate cached evaluations) — this one carries operator identity + override scope for the admin audit trail. The admin service (`IFeatureFlagAdminService`, §3.2 note) emits **both**: `FeatureFlagAdministeredEvent` (audit) and the platform-conventions `FeatureFlagChangedEvent` (cache invalidation).

---

### 3. Service interfaces

Module-first paths: the Plane-C interface is `NomNomzBot.Application/Identity/Services/IPlatformAdminService.cs` (DTOs in `Application/Identity/Dtos/PlatformAdminDtos.cs`), implemented in `NomNomzBot.Infrastructure/Identity/PlatformAdminService.cs`; the stream-tools interfaces (not built yet) belong in the Stream domain folder. All async, `Result<T>`, `CancellationToken ct = default` last. Implementations use repositories + `IUnitOfWork`, never raw `DbContext` from a controller path.

#### 3.1 `IStreamToolsService` — `NomNomzBot.Application.Services`

> **As-built status: not built.** Neither `IStreamToolsService` nor `IStreamEditAuthorizer` exists in code yet; the live `StreamController` (`/channels/{channelId}/stream`) calls the Helix sub-clients directly. This section is the target contract.

```csharp
public interface IStreamToolsService
{
    // ── Live metadata edits (role-floor enforced) ────────────────────────────
    Task<Result<StreamMetadataDto>> GetCurrentMetadataAsync(
        Guid broadcasterId, CancellationToken ct = default);

    Task<Result<StreamMetadataDto>> UpdateMetadataAsync(
        Guid broadcasterId, Guid actorUserId, UpdateStreamMetadataRequest request,
        CancellationToken ct = default);

    Task<Result<StreamMetadataDto>> UpdateTitleAsync(
        Guid broadcasterId, Guid actorUserId, string title, CancellationToken ct = default);

    Task<Result<StreamMetadataDto>> UpdateGameAsync(
        Guid broadcasterId, Guid actorUserId, string gameName, CancellationToken ct = default);

    Task<Result<StreamMetadataDto>> UpdateTagsAsync(
        Guid broadcasterId, Guid actorUserId, List<string> tags, CancellationToken ct = default);

    Task<Result<IReadOnlyList<StreamCategoryDto>>> SearchCategoriesAsync(
        string query, CancellationToken ct = default);

    // ── Channel extensions config (Helix Update User Extensions) ──────────────
    Task<Result<ChannelExtensionsDto>> GetExtensionsAsync(
        Guid broadcasterId, CancellationToken ct = default);

    Task<Result<ChannelExtensionsDto>> UpdateExtensionsAsync(
        Guid broadcasterId, Guid actorUserId, UpdateChannelExtensionsRequest request,
        CancellationToken ct = default);

    // ── Presets (per-game / per-segment templates) ───────────────────────────
    Task<Result<IReadOnlyList<StreamPresetDto>>> ListPresetsAsync(
        Guid broadcasterId, CancellationToken ct = default);

    Task<Result<StreamPresetDto>> CreatePresetAsync(
        Guid broadcasterId, Guid actorUserId, CreateStreamPresetRequest request,
        CancellationToken ct = default);

    Task<Result<StreamPresetDto>> UpdatePresetAsync(
        Guid broadcasterId, Guid presetId, UpdateStreamPresetRequest request,
        CancellationToken ct = default);

    Task<Result> DeletePresetAsync(
        Guid broadcasterId, Guid presetId, CancellationToken ct = default);

    Task<Result<StreamMetadataDto>> ApplyPresetAsync(
        Guid broadcasterId, Guid actorUserId, Guid presetId, CancellationToken ct = default);

    // ── Scheduled changes ────────────────────────────────────────────────────
    Task<Result<IReadOnlyList<ScheduledStreamChangeDto>>> ListScheduledChangesAsync(
        Guid broadcasterId, CancellationToken ct = default);

    Task<Result<ScheduledStreamChangeDto>> ScheduleChangeAsync(
        Guid broadcasterId, Guid actorUserId, ScheduleStreamChangeRequest request,
        CancellationToken ct = default);

    Task<Result> CancelScheduledChangeAsync(
        Guid broadcasterId, Guid scheduledChangeId, CancellationToken ct = default);
}
```

Behavior notes (one line each):
- `GetCurrentMetadataAsync` — reads current `Channels` values (enriched with live viewer count via `ITwitchStreamsApi.GetStreamAsync` when live); no write, no event.
- `UpdateMetadataAsync` — enforces the role floor per field (see floor table below) via `IStreamEditAuthorizer`; resolves `gameName`→`gameId` through `ITwitchSearchApi.SearchCategoriesAsync`; pushes to Helix via `ModifyChannelInformationAsync` (which carries `ContentLabels`/`Language`/`IsBrandedContent` — `ModifyChannelInformationRequest`, twitch-helix §4.1); persists to `Channels`; emits `StreamMetadataUpdatedEvent(Source="manual")`. **Per changed field** the matching action key is floor-checked: `Title`→`channel:title:write`, `GameName`→`channel:game:write`, `Tags`→`channel:tags:write`, `ContentLabels`→`channel:ccl:write`, `Language`→`channel:language:write`, `IsBrandedContent`→`channel:brandedcontent:write` (all Editor floor). Fails `FORBIDDEN` if actor under floor for any changed field, `VALIDATION_FAILED` on empty title.
- `UpdateTitleAsync`/`UpdateGameAsync`/`UpdateTagsAsync` — single-field convenience wrappers over `UpdateMetadataAsync`; each independently floor-checked (title/game/tags all floor at Editor — Twitch defines our defaults: Editors edit stream info, Moderators only moderate chat).
- `SearchCategoriesAsync` — proxies `ITwitchSearchApi.SearchCategoriesAsync`; read-only, no floor (autocomplete).
- `GetExtensionsAsync` — reads the channel's active panel/overlay/component extension slots via Helix `GET /users/extensions` (broadcaster token); read-only, no floor (Gate-1 only). No state change, no event.
- `UpdateExtensionsAsync` — floor-checks `channel:extensions:write` via `IStreamEditAuthorizer`; writes the requested slot activations via Helix `PUT /users/extensions` (Twitch scope `user:edit:broadcast` — progressive, requested when the operator first opens the extensions surface). Idempotent slot replace; `FORBIDDEN` under floor, `VALIDATION_FAILED` on an unknown extension/slot. Low-priority surface; no domain event (extensions are Twitch-side panel config, not a streamed metadata change).
- `ListPresetsAsync` — tenant-scoped `StreamPresets` ordered by `SortOrder`; read-only.
- `CreatePresetAsync` — inserts `StreamPresets` row (`Id = Guid.CreateVersion7()`); `ALREADY_EXISTS` on `(BroadcasterId, Name)` collision; no Helix call, no event.
- `UpdatePresetAsync` — mutates an owned preset; `NOT_FOUND` if not owned/soft-deleted.
- `DeletePresetAsync` — soft-deletes the preset; refuses (`VALIDATION_FAILED`) if referenced by a `pending` `ScheduledStreamChanges` row (the schedule keeps a meaningful preset name; the operator must cancel the schedule first).
- `ApplyPresetAsync` — loads preset, applies its fields as a metadata update (same floor enforcement + Helix push + `Channels` persist) immediately; emits `StreamMetadataUpdatedEvent(Source="preset", AppliedPresetId)`.
- `ListScheduledChangesAsync` — tenant-scoped, ordered by `ScheduledFor`; read-only.
- `ScheduleChangeAsync` — floor-checks the resulting fields **at schedule time** (fail fast); inserts a `pending` `ScheduledStreamChanges` row; no Helix call yet; no metadata event (the sweep emits on apply). `VALIDATION_FAILED` if `ScheduledFor` is in the past.
- `CancelScheduledChangeAsync` — sets `Status=canceled` on a `pending` row; `NOT_FOUND` if not pending/owned.

**Stream-edit role floor** — resolved via `IStreamEditAuthorizer`, never hard-coded:

```csharp
public interface IStreamEditAuthorizer  // NomNomzBot.Application.Services
{
    // Returns Success if actor's resolved level ≥ clamp(override ?? default, floor) for the action key.
    Task<Result> AuthorizeAsync(
        Guid broadcasterId, Guid actorUserId, string actionKey, CancellationToken ct = default);
}
```
- `AuthorizeAsync` — a **sanctioned thin mapper**, not a parallel gate: it resolves the per-field action key (`channel:title:write`/`channel:game:write`/`channel:tags:write`/`channel:ccl:write`/`channel:language:write`/`channel:brandedcontent:write` — and `channel:extensions:write` for the extensions-config write — all floor at Editor — Twitch defines our defaults: native Editors edit stream info, Moderators only moderate chat) and **delegates the actual decision to the canonical Plane-B `IActionAuthorizationService.AuthorizeActionAsync`** (which itself reads `ActionDefinitions[actionKey]`, applies any `ChannelActionOverrides`, and compares the actor's `IRoleResolver`-resolved `ChannelMemberships.LevelValue` against the floor-clamped level). It performs **no** level comparison of its own. Surfaces `FORBIDDEN` on insufficient level and `NOT_FOUND` if `actionKey` is unknown, both propagated from `IActionAuthorizationService`. This is a Plane-B (own-channel) gate — never Plane-C; it adds only the title/game/tags key-selection convenience, reusing the shared authorizer rather than duplicating it.

#### 3.2 `IPlatformAdminService` — `NomNomzBot.Application.Identity.Services`

> Plane-C operations. The coarse `[Authorize(Roles="admin")]` model on the legacy `AdminController` is replaced by permission-checked, audited operator actions: each route carries `[Authorize(Policy = "<permission key>")]` (the policy name **is** the `IamPermission.Key` verbatim) and the service call gates on `IPlatformIamService.AuthorizePlatformAsync` with the per-action key. **One** `PlatformIamService` serves every deployment: on self-host (`DeploymentContext.Mode != Saas`) `AuthorizePlatformAsync` returns allow with no audit (owner = full — decided by deployment mode, never by counting `IamPrincipal` rows; the bootstrapped owner does hold a real principal); on SaaS it is default-deny and writes an `IamAuditLog` row per check. Extends the existing `IAdminService` (stats/list/health stay there); this interface adds the privileged tenant/access surface. **Feature flags are not on this interface** — they moved to `IFeatureFlagAdminService` / `FeatureFlagAdminController` (see the feature-flag note below and §5).

```csharp
public interface IPlatformAdminService
{
    // ── Tenant management ────────────────────────────────────────────────────
    Task<Result<PagedList<AdminTenantDto>>> ListTenantsAsync(
        Guid principalId, AdminTenantQuery query, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<AdminTenantDetailDto>> GetTenantAsync(
        Guid principalId, Guid broadcasterId, CancellationToken ct = default);
    Task<Result> SuspendTenantAsync(
        Guid principalId, Guid broadcasterId, SuspendTenantRequest request, CancellationToken ct = default);
    Task<Result> ReinstateTenantAsync(
        Guid principalId, Guid broadcasterId, string justification, CancellationToken ct = default);
    Task<Result<PagedList<TenantMemberDto>>> ListTenantMembersAsync(
        Guid principalId, Guid broadcasterId, string? search, PaginationParams pagination,
        CancellationToken ct = default);

    // ── Audited support access (tenant:access) ───────────────────────────────
    Task<Result<TenantAccessGrantDto>> BeginTenantAccessAsync(
        Guid principalId, Guid broadcasterId, BeginTenantAccessRequest request, CancellationToken ct = default);
    Task<Result> EndTenantAccessAsync(
        Guid principalId, Guid accessGrantId, CancellationToken ct = default);

    // ── Impersonation (full identity swap, user:impersonate, platform-owner only) ─
    Task<Result<ImpersonationTokenDto>> StartImpersonationAsync(
        Guid actingPrincipalId, Guid targetUserId, Guid accessGrantId, string justification,
        CancellationToken ct = default);
    Task<Result> EndImpersonationAsync(
        Guid actingPrincipalId, Guid accessGrantId, CancellationToken ct = default);

    // ── Audit search ─────────────────────────────────────────────────────────
    Task<Result<PagedList<IamAuditEntryDto>>> SearchAuditAsync(
        Guid principalId, AuditSearchQuery query, PaginationParams pagination, CancellationToken ct = default);

    // ── Per-tenant quota overrides (tenant:read to list, tenant:quota:manage to write) ─
    Task<Result<IReadOnlyList<TenantLimitOverrideDto>>> ListTenantLimitOverridesAsync(
        Guid principalId, Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TenantLimitOverrideDto>> SetTenantLimitOverrideAsync(
        Guid principalId, Guid broadcasterId, SetTenantLimitOverrideRequest request, CancellationToken ct = default);
    Task<Result> ClearTenantLimitOverrideAsync(
        Guid principalId, Guid broadcasterId, string limitKey, CancellationToken ct = default);

    // ── Tenant lifecycle (tenant:remigrate / tenant:erase) ───────────────────
    Task<Result<TenantRemigrationResultDto>> ForceRemigrationAsync(
        Guid principalId, Guid broadcasterId, string justification, CancellationToken ct = default);
    Task<Result<ChannelDeletePreviewDto>> PreviewEraseTenantAsync(
        Guid principalId, Guid broadcasterId, CancellationToken ct = default);
    Task<Result> EraseTenantAsync(
        Guid principalId, Guid broadcasterId, string justification, CancellationToken ct = default);
    Task<Result<string>> ExportTenantAsync(
        Guid principalId, Guid broadcasterId, CancellationToken ct = default);
}
```

Behavior notes:
- `ListTenantsAsync` — requires `tenant:read`; returns paged `Channels` projection (no per-tenant viewer data fabricated). Writes one `IamAuditLog` row `Outcome=allowed` only when `query` targets cross-tenant scope (list itself is `tenant:read`). `FORBIDDEN` (+ `denied` audit row) if principal lacks permission.
- `GetTenantAsync` — requires `tenant:read`; returns tenant detail (status, tier, owner, counts). Audited as above.
- `SuspendTenantAsync` — requires `tenant:suspend`; sets `Channels.Status=suspended|platform_banned`, `SuspendedAt=now`, `SuspendedReason=request.Reason`; emits `TenantSuspensionChangedEvent`; writes `IamAuditLog(Permission="tenant:suspend", TargetBroadcasterId, Justification, Outcome)`. A suspended tenant is refused at Gate 1 (`IChannelAccessService`), taking its channel-scoped API surface dark until reinstated. `FORBIDDEN`+denied-audit if lacking.
- `ReinstateTenantAsync` — requires `tenant:suspend`; sets `Status=active`, clears `SuspendedAt`/`SuspendedReason`; emits `TenantSuspensionChangedEvent(NewStatus="active")`; audited.
- `ListTenantMembersAsync` — requires `tenant:read`; the people who belong to the tenant (owner, management members, community members, seen viewers), searchable by name — the act-as target picker. An act-as under a support session scoped to this tenant may target only one of these people. Paged `TenantMemberDto`.
- `BeginTenantAccessAsync` — requires `tenant:access`; grants support access by creating a time-boxed `IamRoleAssignment` (schema C.5) of the seeded `platform-support` role narrowed to `ScopeChannelId=broadcasterId`, with `AssignedByPrincipalId=principalId`, `ExpiresAt=request.ExpiresAt`, and `Reason=request.Justification`; the returned `TenantAccessGrantDto.Id` is that assignment's `Id`. The caller's own still-open support session on the same tenant is ended (and its session id revoked) first, so an operator holds at most one per tenant. Emits `TenantAccessGrantedEvent`; writes `IamAuditLog(Permission="tenant:access", BreakGlass=request.BreakGlass, Justification, Outcome=allowed)`. `request.Justification` required → `VALIDATION_FAILED` if blank.
- `EndTenantAccessAsync` — revokes the access grant by setting the `IamRoleAssignment.RevokedAt=now` (`accessGrantId` is the assignment `Id`); writes a closing `IamAuditLog` row; `NOT_FOUND` if the assignment is not owned by the principal or not active (already revoked/expired).
- `StartImpersonationAsync` — **a full identity swap.** Requires `user:impersonate` (**platform-owner role only — restricted**; not bundled into `platform-support`). Deployment mode is **not** a gate: an act-as is guarded by the permission, an open time-boxed support grant, a mandatory justification, the audit row and a revocable session, and those hold identically on self-host. `accessGrantId` must be an unrevoked, unexpired `IamRoleAssignment` from `BeginTenantAccessAsync` that belongs to the caller; with none open the mint is refused with `SESSION_REQUIRED`; an unknown target is `NOT_FOUND`. The target must belong to the grant's channel (owner or any member, see `ListTenantMembersAsync`), else `TARGET_OUTSIDE_SESSION`. It mints an **access-only** JWT that carries the **target's** identity, tenant and roles — computed exactly as a normal login for the target (`ImpersonationTokenMinter`), **never the operator's** — with the operator named only on the non-authoritative `act` claim (a user id) and the grant id as `sid`. The dashboard therefore renders as the target, and only the Exit control reveals the operator. The token's `ExpiresAt` is **clamped** to the support session's remaining time, never longer. No refresh-token row is persisted for it. Mints are rate-limited by `SecuritySensitiveRateLimitPolicy`. Emits `ImpersonationStartedEvent` (the tenant owner is notified) and writes `IamAuditLog(Permission="user:impersonate", TargetBroadcasterId, TargetResource=subjectUserId, Outcome)` naming operator, subject and session id. While the token is active, `ICurrentUserService.Impersonation` carries the act/sid/sub claims and `EventJournalService` stamps every append with the operator as actor plus `OnBehalfOfUserId` and `ImpersonationSessionId`, so one audit query over a write made during an impersonated session returns operator, subject and session id.
  - **Token custody.** On the served web the minted token is also set as the **httpOnly** `nnz_act_as` cookie (`SameSite=Strict`, `Path=/api/v1/auth`, `Secure` on an HTTPS public origin; `ActAsCookie` in `Api/Authentication/`), so a reload comes back as the target until the session ends. It is never readable by script. A native client ignores the cookie and holds the token from the response body (`ImpersonationTokenDto.AccessToken`), sending it back as `actAsToken` in the refresh body.
  - **Refresh re-mints, it does not fail.** `POST /api/v1/auth/refresh` checks for an act-as token first (cookie on web, `actAsToken` in the body on native). While the grant is open, unrevoked, names the same operator and the target is still a member of the grant's channel, it **re-mints** the act-as token for the same target under the same session (`ImpersonationSessionService.RefreshAsync`) and returns `impersonation` with no refresh token; the operator's own refresh token is left untouched. When the session is over, the act-as cookie is cleared and the operator's own session is refreshed instead, so the dashboard reloads as the operator.
- `EndImpersonationAsync` — requires `user:impersonate`; revokes the minted token's `sid` through `ISessionRevocationService` so the token stops authenticating on the very next request, ending the underlying support session with it; clears the act-as cookie; emits `ImpersonationEndedEvent` (the tenant owner is notified); writes a closing `IamAuditLog` row. **Exit from inside the session:** `POST /api/v1/auth/impersonation/exit` (`AuthController`, `[Authorize]`, `auth` rate tier) lets the acting session end itself — it closes the support session by the same audited path, clears the `nnz_act_as` cookie, and hands back the **operator's own** session (web: through the httpOnly refresh cookie; native: the operator refresh token in the body). With no operator refresh token to resume, the session still ends and the response carries no token. A session that is already over is a success; a token that is not an act-as token gets `INVALID_STATE`.
- `SearchAuditAsync` — requires `audit:read`; returns paged `IamAuditLog` (and optionally `ComplianceAuditLog`) projection filtered by principal/tenant/permission/time; read-only but itself audited (`audit:read` viewed).
- `ListTenantLimitOverridesAsync` / `SetTenantLimitOverrideAsync` / `ClearTenantLimitOverrideAsync` — list needs `tenant:read`; set/clear need `tenant:quota:manage`. A live override is the exact ceiling `ResourceQuotaService.CheckAsync` enforces for that tenant, ahead of the NEAR_FREE safety baseline and the tier-resolved limit. Set requires a reason (audited); clear soft-deletes the override and reverts to the normal resolution.
- `ForceRemigrationAsync` — requires `tenant:remigrate`; re-applies pending EF migrations on demand (database-wide; audited against the tenant the operator was working on; justification required). Returns `TenantRemigrationResultDto(MigrationsAppliedThisCall, StillPending)`.
- `PreviewEraseTenantAsync` — requires `tenant:erase`; the counted blast radius of erasing the tenant whole (real row counts across the tenant-scoped tables, grouped as the owner's own delete preview renders them). Mutates nothing.
- `EraseTenantAsync` — requires `tenant:erase`; a **soft delete** of the channel through the same `ChannelService` path the owner's self-service delete uses (30-day restore window). Justification is mandatory and audited. An operator-initiated offboarding is not itself a GDPR Article-17 request; a genuine subject erasure is the separate, irreversible path on `ComplianceController`.
- `ExportTenantAsync` — requires `tenant:erase`; a machine-readable JSON export of every row attributed to the tenant. Read-only.

**Feature flags (moved out of this interface).** Feature-flag administration is `IFeatureFlagAdminService` (`Application/Abstractions/Platform/`), driven by `FeatureFlagAdminController` (§5). It requires `featureflag:write` for every route, emits `FeatureFlagAdministeredEvent` (audit) + the platform-conventions `FeatureFlagChangedEvent` (cache invalidation), and its full contract is platform-conventions §3.4.

**Authorization gate (the Plane-C resolver)** — **consumed, not redefined** (owner: `roles-permissions.md` §3.7):

> **Single public Plane-C entry point: `IPlatformIamService.AuthorizePlatformAsync`** (owned by
> `roles-permissions.md`, which owns Domain C). Every method above calls it first. The canonical signature:
> ```csharp
> // Application/Contracts/Authorization/IPlatformIamService.cs — authorizes AND audits in ONE call
> // (an authz decision can never go un-audited). Default-deny on SaaS: ALWAYS writes IamAuditLog
> // (allowed|denied) + emits IamAccessEvaluatedEvent. Self-host (deployment mode != Saas) → true, no audit.
> Task<Result<bool>> AuthorizePlatformAsync(
>     Guid principalId, string permissionKey, Guid? targetBroadcasterId,
>     bool breakGlass, string? justification, CancellationToken cancellationToken = default,
>     string? targetResource = null);
> ```
> This subsystem does **not** define a second public authorization interface (the earlier split
> `IIamAuthorizationService` "pure decision, caller audits separately" path is dropped — it let an authz
> decision go un-audited, which `AuthorizePlatformAsync` structurally prevents by combining the two).

**One service writes `IamAuditLog`.** `PlatformIamService` (`Infrastructure/Identity/`) is the single implementation of `IPlatformIamService` on every profile and appends the `IamAuditLog` rows itself through `IApplicationDbContext`. There is **no** separate audit-writer sink and **no** separate self-host adapter class (both were dropped); callers never write an audit row directly — they call `AuthorizePlatformAsync`, which audits for them. Deployment shape is a fact read once from `DeploymentContext`, exposed as `IsSaasDeploymentAsync`.

#### 3.3 `IIpcDevModeService` — `NomNomzBot.Application.Services`

> Opt-in local developer hook-in. The socket listener is an `IHostedService` in Infrastructure gated by `DeploymentProfile` + at least one enabled key; this service owns the key registry + connection authentication.

```csharp
public interface IIpcDevModeService
{
    Task<Result<bool>> IsEnabledAsync(CancellationToken ct = default);

    Task<Result<IpcDevModeKeyDto>> CreateKeyAsync(
        Guid actorUserId, CreateIpcKeyRequest request, CancellationToken ct = default);

    Task<Result<IReadOnlyList<IpcDevModeKeyDto>>> ListKeysAsync(CancellationToken ct = default);

    Task<Result> RevokeKeyAsync(Guid keyId, CancellationToken ct = default);

    // Local-socket auth: constant-time compare of presented key against stored KeyHash.
    Task<Result> AuthenticateConnectionAsync(string presentedKey, CancellationToken ct = default);
}
```
- `IsEnabledAsync` — true only when `DeploymentProfile.Mode != saas` AND at least one non-deleted, non-expired `IpcDevModeKeys` row has `IsEnabled=true`; off by default.
- `CreateKeyAsync` — generates a random key, stores `KeyHash` (SHA-256, never plaintext) + `Label`/`ExpiresAt`; returns the plaintext **once** in `IpcDevModeKeyDto.PlaintextKey` (null on every later read).
- `ListKeysAsync` — metadata only (`Id`, `Label`, `IsEnabled`, `ExpiresAt`, `CreatedAt`); never returns key material.
- `RevokeKeyAsync` — soft-deletes / sets `IsEnabled=false`; `NOT_FOUND` if absent.
- `AuthenticateConnectionAsync` — `CryptographicOperations.FixedTimeEquals` over the hash; returns `Success` only for an enabled, unexpired key; `FORBIDDEN` otherwise. **Refuses outright** (returns `Failure("…","FORBIDDEN")`) if `IsEnabledAsync` is false — never authenticates when dev mode is off or profile is SaaS.

---

### 4. DTOs / contracts

All `public sealed record`. As-built, the Plane-C DTOs live in `NomNomzBot.Application/Identity/Dtos/PlatformAdminDtos.cs`; the stream-tools and IPC DTOs sit beside their own services. App JSON uses Newtonsoft.Json for `[VC:JSON]` columns; the wire is System.Text.Json with camelCase properties.

#### Stream tools
```csharp
public sealed record StreamMetadataDto(
    string? Title, string? GameId, string? GameName, List<string> Tags,
    List<string> ContentLabels, bool IsBrandedContent, string? Language,
    bool IsLive, int ViewerCount, DateTime? StartedAt);

public sealed record StreamCategoryDto(string Id, string Name, string? BoxArtUrl);

public sealed record UpdateStreamMetadataRequest(
    string? Title, string? GameName, List<string>? Tags,
    List<string>? ContentLabels, bool? IsBrandedContent, string? Language);

public sealed record StreamPresetDto(
    Guid Id, string Name, string? Title, string? GameId, string? GameName,
    string? Language, List<string> Tags, List<string> ContentLabels,
    bool IsBrandedContent, int SortOrder, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CreateStreamPresetRequest(
    string Name, string? Title, string? GameName, string? Language,
    List<string>? Tags, List<string>? ContentLabels, bool IsBrandedContent, int SortOrder);

public sealed record UpdateStreamPresetRequest(
    string? Name, string? Title, string? GameName, string? Language,
    List<string>? Tags, List<string>? ContentLabels, bool? IsBrandedContent, int? SortOrder);

public sealed record ScheduledStreamChangeDto(
    Guid Id, Guid? StreamPresetId, string? PresetName, string? Title, string? GameId,
    string? GameName, List<string> Tags, List<string> ContentLabels,
    DateTime ScheduledFor, string Status, DateTime? AppliedAt, string? LastError,
    DateTime CreatedAt);

public sealed record ScheduleStreamChangeRequest(
    Guid? StreamPresetId, string? Title, string? GameName,
    List<string>? Tags, List<string>? ContentLabels, DateTime ScheduledFor);

// Channel extensions (Helix Get/Update User Extensions). Slot key = "panel:1"|"overlay:1"|"component:1"… .
public sealed record ChannelExtensionSlotDto(
    string Slot, bool Active, string? ExtensionId, string? Version, string? Name);

public sealed record ChannelExtensionsDto(IReadOnlyList<ChannelExtensionSlotDto> Slots);

public sealed record UpdateChannelExtensionsRequest(IReadOnlyList<ChannelExtensionSlotDto> Slots);
```

#### Platform admin
```csharp
public sealed record AdminTenantDto(
    Guid Id, string Name, string TwitchChannelId, string Status,
    string BillingTierKey, bool IsLive, DateTime CreatedAt, DateTime? SuspendedAt);

public sealed record AdminTenantDetailDto(
    Guid Id, string Name, string TwitchChannelId, string Status, string? SuspendedReason,
    string BillingTierKey, string DeploymentMode, Guid OwnerUserId, string OwnerDisplayName,
    int MembershipCount, DateTime CreatedAt, DateTime? SuspendedAt);

public sealed record AdminTenantQuery(string? Search, string? Status, bool? IsLive);

public sealed record SuspendTenantRequest(string NewStatus, string Reason);  // suspended | platform_banned

public sealed record BeginTenantAccessRequest(string Justification, bool BreakGlass, DateTime? ExpiresAt);

public sealed record TenantAccessGrantDto(
    Guid Id, Guid PrincipalId, Guid TargetBroadcasterId, string Justification,
    bool BreakGlass, DateTime GrantedAt, DateTime? ExpiresAt, DateTime? RevokedAt);

public sealed record ImpersonateUserRequest(Guid AccessGrantId, string Justification);

public sealed record ImpersonationTokenDto(
    string AccessToken,
    DateTime ExpiresAt,
    Guid SessionId,
    UserDto User
);

public sealed record TenantMemberDto(
    Guid UserId, string Username, string DisplayName, string? ProfileImageUrl,
    string Relation, string? ManagementRole, string? CommunityStanding);

public sealed record SetTenantLimitOverrideRequest(string LimitKey, long LimitValue, string Reason, DateTime? ExpiresAt);

public sealed record TenantLimitOverrideDto(
    Guid Id, Guid BroadcasterId, string LimitKey, long LimitValue, string Reason,
    Guid GrantedByPrincipalId, DateTime CreatedAt, DateTime? ExpiresAt);

public sealed record TenantRemigrationResultDto(
    IReadOnlyList<string> MigrationsAppliedThisCall, IReadOnlyList<string> StillPending);

// Request bodies declared beside PlatformAdminController: ReinstateTenantRequest(string Justification),
// ForceRemigrationRequest(string Justification), EraseTenantRequest(string Justification).
// ChannelDeletePreviewDto is the shared counted-blast-radius DTO (Application/Identity/Dtos/).

// Feature-flag DTOs (FeatureFlagDto, SetFeatureFlagRequest, SetFeatureFlagOverrideRequest,
// FeatureFlagOverrideDto, FeatureFlagBlastRadiusDto) are NOT here — they live in
// Application/Abstractions/Platform/FeatureFlagDtos.cs; see platform-conventions §4-§5.

public sealed record AuditSearchQuery(
    Guid? PrincipalId, Guid? TargetBroadcasterId, string? Permission,
    string? Outcome, DateTime? From, DateTime? To);

public sealed record IamAuditEntryDto(
    long Id, Guid PrincipalId, string PrincipalType, string Permission,
    Guid? TargetBroadcasterId, string? TargetResource, string? Justification,
    bool BreakGlass, string Outcome, DateTime OccurredAt);
```

#### IPC
```csharp
public sealed record CreateIpcKeyRequest(string? Label, DateTime? ExpiresAt);

public sealed record IpcDevModeKeyDto(
    Guid Id, string? Label, bool IsEnabled, DateTime? ExpiresAt, DateTime CreatedAt,
    string? PlaintextKey);  // non-null ONLY in the CreateKeyAsync response; null on every list/get
```

---

### 5. Controller endpoints

All controllers extend `BaseController` (`NomNomzBot.Api.Controllers`), are `[ApiVersion("1.0")]`, `[Authorize]`, return via `ResultResponse(...)` / `GetPaginatedResponse(...)`. Channel-scoped routes use the `{channelId}` string template (a 26-char ULID on the wire, decoded to the tenant `Guid` — platform-conventions §5 "Wire id format"); Plane-C admin tenant routes use `{broadcasterId:guid}` (the `guid` constraint accepts a ULID too).

#### `StreamToolsController : BaseController`
`[Route("api/v{version:apiVersion}/channels/{channelId}/stream")]` `[Tags("Stream")]`
**Role gate** — all write routes are **management plane (Plane-B)**. **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's) — it only proves authentication + tenant access, not the write floor. **Gate-2** = the per-route floor named in the Gate-2 action-key column, enforced before the service call via `IStreamEditAuthorizer` (a sanctioned thin mapper that selects the per-field action key and delegates the decision to `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey, ct)`), returning `403 FORBIDDEN` when the caller's resolved level is below the action's effective floor. Title/game/tags all floor at Editor — Twitch defines our defaults: native Editors edit stream info, Moderators only moderate chat. Each floor is the action's seeded global `ActionDefinitions` (schema B.3) default; a broadcaster may raise it via `ChannelActionOverride` but never below the seeded `FloorLevel`. Read/autocomplete routes carry no Gate-2 key (Gate-1 only).

> **Supersedes/merges the existing `StreamController`.** The current `StreamController` (`GET/PUT`, `PATCH title|game|tags`, `GET status|categories`) is rewritten to delegate to `IStreamToolsService` instead of calling the Helix sub-clients (`ITwitchChannelsApi`/`ITwitchStreamsApi`/`ITwitchSearchApi`) directly and to use `Guid` route keys. Keep the existing route paths; add presets + scheduled-change routes.

| Verb | Route | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|------|-------|-------------|--------------|-----------------------------------|
| GET | `/` | — | `StatusResponseDto<StreamMetadataDto>` | management · (Gate-1 only) |
| PUT | `/` | `UpdateStreamMetadataRequest` | `StatusResponseDto<StreamMetadataDto>` | management / Editor · `channel:title:write` (per changed field; game/tags/ccl/language/brandedcontent · `channel:game:write`/`channel:tags:write`/`channel:ccl:write`/`channel:language:write`/`channel:brandedcontent:write`, all floor Editor) |
| PATCH | `/title` | `{ "title": string }` | `StatusResponseDto<StreamMetadataDto>` | management / Editor · `channel:title:write` |
| PATCH | `/game` | `{ "gameName": string }` | `StatusResponseDto<StreamMetadataDto>` | management / Editor · `channel:game:write` |
| PATCH | `/tags` | `{ "tags": string[] }` | `StatusResponseDto<StreamMetadataDto>` | management / Editor · `channel:tags:write` |
| GET | `/status` | — | `StatusResponseDto<StreamStatusDto>` | management · (Gate-1 only) |
| GET | `/categories?query=` | — | `StatusResponseDto<List<StreamCategoryDto>>` | management · (Gate-1 only) |
| GET | `/extensions` | — | `StatusResponseDto<ChannelExtensionsDto>` | management · (Gate-1 only) |
| PUT | `/extensions` | `UpdateChannelExtensionsRequest` | `StatusResponseDto<ChannelExtensionsDto>` | management / Editor · `channel:extensions:write` |
| GET | `/presets` | — | `StatusResponseDto<List<StreamPresetDto>>` | management · (Gate-1 only) |
| POST | `/presets` | `CreateStreamPresetRequest` | `StatusResponseDto<StreamPresetDto>` | management / Editor · `stream:preset:write` |
| PUT | `/presets/{presetId:guid}` | `UpdateStreamPresetRequest` | `StatusResponseDto<StreamPresetDto>` | management / Editor · `stream:preset:write` |
| DELETE | `/presets/{presetId:guid}` | — | `StatusResponseDto<object>` | management / Editor · `stream:preset:write` |
| POST | `/presets/{presetId:guid}/apply` | — | `StatusResponseDto<StreamMetadataDto>` | management / Editor · `channel:title:write` (per-field; game/tags floor Editor) |
| GET | `/scheduled` | — | `StatusResponseDto<List<ScheduledStreamChangeDto>>` | management · (Gate-1 only) |
| POST | `/scheduled` | `ScheduleStreamChangeRequest` | `StatusResponseDto<ScheduledStreamChangeDto>` | management / Editor · `channel:title:write` (per-field floor at schedule time; game/tags floor Editor) |
| DELETE | `/scheduled/{scheduledChangeId:guid}` | — | `StatusResponseDto<object>` | management / Editor · `stream:schedule:write` |

`StreamStatusDto` reused from the existing `StreamController` (`record StreamStatusDto(bool IsLive, int ViewerCount)`) — relocate to `DTOs/StreamTools/`.

#### `PlatformAdminController : BaseController`
`[Route("api/v{version:apiVersion}/admin")]` `[Tags("Admin")]` `[PlatformPlane]` `[EnableRateLimiting("admin")]`
**Role gate** — these are **Plane-C (platform IAM)** rows, default-deny, **no community/management role**. Each action carries `[Authorize(Policy = "<permission key>")]` (the policy name **is** the permission key verbatim) and the service call resolves through `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, ...)` (owner `roles-permissions.md` §3.7 — authorizes and audits in one call). The controller resolves the acting `Guid principalId` from `ICurrentUserService` → `IamPrincipals.Id`. Mutating and sensitive routes use the `security-sensitive` rate tier, reads use `read`.

| Verb | Route | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|------|-------|-------------|--------------|-----------------------------------|
| GET | `/tenants` | `AdminTenantQuery` (query) + `PageRequestDto` | `PaginatedResponse<AdminTenantDto>` | platform · `tenant:read` |
| GET | `/tenants/{broadcasterId:guid}` | — | `StatusResponseDto<AdminTenantDetailDto>` | platform · `tenant:read` |
| GET | `/tenants/{broadcasterId:guid}/members` | `?search=` + `PageRequestDto` | `PaginatedResponse<TenantMemberDto>` | platform · `tenant:read` |
| POST | `/tenants/{broadcasterId:guid}/suspend` | `SuspendTenantRequest` | `StatusResponseDto<object>` | platform · `tenant:suspend` |
| POST | `/tenants/{broadcasterId:guid}/reinstate` | `ReinstateTenantRequest` (`{ "justification": string }`) | `StatusResponseDto<object>` | platform · `tenant:suspend` |
| POST | `/tenants/{broadcasterId:guid}/access` | `BeginTenantAccessRequest` | `StatusResponseDto<TenantAccessGrantDto>` | platform · `tenant:access` |
| DELETE | `/access/{accessGrantId:guid}` | — | `StatusResponseDto<object>` | platform · `tenant:access` |
| POST | `/users/{userId:guid}/impersonate` | `ImpersonateUserRequest` | `StatusResponseDto<ImpersonationTokenDto>` (also sets the `nnz_act_as` cookie) | platform · `user:impersonate` (**platform-owner only — restricted**; available on every deployment mode) |
| DELETE | `/impersonation/{accessGrantId:guid}` | — | `StatusResponseDto<object>` (clears the `nnz_act_as` cookie) | platform · `user:impersonate` (**platform-owner only — restricted**; available on every deployment mode) |
| GET | `/audit` | `AuditSearchQuery` (query) + `PageRequestDto` | `PaginatedResponse<IamAuditEntryDto>` | platform · `audit:read` |
| GET | `/tenants/{broadcasterId:guid}/limits` | — | `StatusResponseDto<IReadOnlyList<TenantLimitOverrideDto>>` | platform · `tenant:read` |
| PUT | `/tenants/{broadcasterId:guid}/limits` | `SetTenantLimitOverrideRequest` | `StatusResponseDto<TenantLimitOverrideDto>` | platform · `tenant:quota:manage` |
| DELETE | `/tenants/{broadcasterId:guid}/limits/{limitKey}` | — | `StatusResponseDto<object>` | platform · `tenant:quota:manage` |
| POST | `/tenants/{broadcasterId:guid}/remigrate` | `ForceRemigrationRequest` | `StatusResponseDto<TenantRemigrationResultDto>` | platform · `tenant:remigrate` |
| GET | `/tenants/{broadcasterId:guid}/erase/preview` | — | `StatusResponseDto<ChannelDeletePreviewDto>` | platform · `tenant:erase` |
| POST | `/tenants/{broadcasterId:guid}/erase` | `EraseTenantRequest` | `StatusResponseDto<object>` | platform · `tenant:erase` (destructive; counted blast radius shown first) |
| GET | `/tenants/{broadcasterId:guid}/export` | — | `StatusResponseDto<string>` (JSON export) | platform · `tenant:erase` |

Act-as exit lives on the auth surface, not here: `POST /api/v1/auth/impersonation/exit` (`AuthController`, `[Authorize]`, `auth` rate tier) — see §3.2 `EndImpersonationAsync`. `POST /api/v1/auth/refresh` re-mints an open act-as session (cookie or `actAsToken` body) before it falls back to the operator's own refresh.

Self-host: `IPlatformIamService.AuthorizePlatformAsync` returns allow (owner = full, no audit) because the deployment mode is not SaaS, so these endpoints work without operator seeding. The same single `PlatformIamService` runs on every profile.

#### `FeatureFlagAdminController : BaseController`
`[Route("api/v{version:apiVersion}/admin/feature-flags")]` `[Tags("Feature Flags")]` `[PlatformPlane]` `[Authorize(Policy = "featureflag:write")]` `[EnableRateLimiting("admin")]`
Plane-C, default-deny. **Every** route (reads included) requires `featureflag:write`. It drives `IFeatureFlagAdminService` (platform-conventions §3.4); the DTOs are in `Application/Abstractions/Platform/FeatureFlagDtos.cs`. The route table is the platform-conventions §5 table (list, upsert, list-overrides, set/remove override, blast-radius preview) — restated there, not here.

#### `IpcDevModeController : BaseController`
`[Route("api/v{version:apiVersion}/system/ipc")]` `[Tags("System")]` `[Authorize(Policy = "system:ipc:manage")]`
Manages the **key registry** only (the socket itself is process-local, never HTTP). Gated to owner/self-host: returns `503 ServiceUnavailable` when `DeploymentProfile.Mode == saas`.

| Verb | Route | Request DTO | Response DTO | Auth |
|------|-------|-------------|--------------|------|
| GET | `/` | — | `StatusResponseDto<bool>` (enabled?) | platform · `system:ipc:manage` |
| GET | `/keys` | — | `StatusResponseDto<List<IpcDevModeKeyDto>>` | platform · `system:ipc:manage` |
| POST | `/keys` | `CreateIpcKeyRequest` | `StatusResponseDto<IpcDevModeKeyDto>` (plaintext once) | platform · `system:ipc:manage` |
| DELETE | `/keys/{keyId:guid}` | — | `StatusResponseDto<object>` | platform · `system:ipc:manage` |

---

### 6. Pipeline actions

Pipeline actions implement the **single live `ICommandAction`** (`NomNomzBot.Application.Abstractions.Pipeline`, `commands-pipelines.md` §3.13):

```csharp
public interface ICommandAction
{
    string ActionType { get; }                                   // the pipeline `type` string, e.g. "shoutout"
    LocalizedText Category { get; }                              // palette group — a resource KEY, one per domain folder
    LocalizedText Description { get; }                           // builder description — a resource KEY, unique per action
    IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];   // typed config schema the step form renders
    bool ResolvesOwnTemplates => false;                          // true → the engine skips its template pass for this action
    Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action);
}
```

- **Config** is read from the step's `ActionDefinition` (`action.GetString("key")`, `GetInt`, …), not from a context dictionary. `PipelineExecutionContext` supplies `BroadcasterId` (`Guid`), the trigger identity, `Variables`, and `CancellationToken`.
- **Result** is `ActionResult.Success(output)` / `ActionResult.Failure(error)` (plus the suspend variants for wait actions). Fail closed on missing or unknown config.
- **Placement and registration:** an action lives beside its domain, in that domain's `PipelineActions/` folder (for example `Infrastructure/Stream/PipelineActions/ShoutoutAction.cs`). It is auto-discovered by the `AddImplementationsOf<ICommandAction>` scan — drop the file in, no manual DI line.
- **Never target** the pre-consolidation shapes (`ActionType`/`ExecuteAsync(PipelineExecutionContext, ActionDefinition)` with a separate hand-registered list, or `ExecuteAsync(ActionContext, CancellationToken)`).

#### `SetStreamMetadataAction` — **not built** (open)
- **Type string:** `set_stream_metadata`
- **Config (`action` parameters):**
  - `title` (string, optional, supports `{variable}` substitution)
  - `game` (string, optional — game name, resolved to id via Helix search)
  - `tags` (string, optional — comma-separated)
  - `preset_id` (string, optional — a saved preset id in ULID or Guid form, decoded with `OwnedIdCodec`; inline fields override the preset on conflict)
- **Behavior:** reads the tenant from `ctx.BroadcasterId` (a `Guid`); applies the metadata via `IStreamToolsService.UpdateMetadataAsync` / `ApplyPresetAsync` (so the **same role floor + Helix push + `Channels` persist + `StreamMetadataUpdatedEvent`** apply); the acting identity is the channel/broadcaster (event triggers run with broadcaster authority, so the floor passes). Returns `ActionResult.Success("metadata updated")` or `ActionResult.Failure(...)` on Helix/validation failure. Fail-closed: unknown/empty config → `Failure`. It depends on `IStreamToolsService`, which is not built (§3.1).

> No admin/IPC pipeline actions — Plane-C ops and IPC dev mode are out-of-band of the per-channel pipeline engine.

---

### 7. DI registration

Registrations are added to `NomNomzBot.Infrastructure/DependencyInjection.cs` (the single `AddInfrastructure`) or picked up by its convention scans. Match existing lifetimes: stateless app services = `Scoped`; hosted listeners = `Singleton` + `AddHostedService`; pipeline actions are auto-discovered by the `ICommandAction` scan (no manual line).

```csharp
// Stream tools
services.AddScoped<IStreamToolsService, StreamToolsService>();          // NOT BUILT — belongs in Infrastructure/Stream
services.AddScoped<IStreamEditAuthorizer, StreamEditAuthorizer>();      // NOT BUILT — belongs in Infrastructure/Stream

// Platform admin (Plane-C IAM)
services.AddScoped<IPlatformAdminService, PlatformAdminService>();      // Infrastructure/Identity
// IPlatformIamService (the public Plane-C gate) is registered by roles-permissions.md §7 — NOT here.
//   ONE PlatformIamService on every profile (self-host = allow/no audit, SaaS = default-deny + audit); this subsystem consumes it.
// IFeatureFlagAdminService / FeatureFlagAdminService (Infrastructure/Platform) — feature-flag admin, platform-conventions §3.4

// IPC developer mode
services.AddScoped<IIpcDevModeService, IpcDevModeService>();            // Infrastructure/Services/Ipc

// Pipeline action — SetStreamMetadataAction is NOT built; when it is, it needs no line here (ICommandAction scan).

// Repositories (match existing AddScoped<XRepository>() pattern)
services.AddScoped<StreamPresetRepository>();
services.AddScoped<ScheduledStreamChangeRepository>();
services.AddScoped<IpcDevModeKeyRepository>();
// IAM tables read/written via IApplicationDbContext + IUnitOfWork (no dedicated repo unless a hot path warrants one)
```

**Deployment-profile adapter variants (chosen by DI, per the stack doc):**
- **Scheduler** — `ScheduledStreamChangeSchedulerService : BackgroundService` (Infrastructure/BackgroundServices) sweeps `ScheduledStreamChanges` where `Status=pending AND ScheduledFor<=now` and applies them via `IStreamToolsService`. Registered `AddHostedService<...>()`. **Wrap the sweep in `IRunOnceGuard`** (stack-doc tension #8): no-op on lite (single instance), `pg_try_advisory_lock`/`DistributedLock.Postgres` on SaaS, so multi-node does not double-apply. `ScheduledStreamChanges` rows are one-shot (`ScheduledFor` is an absolute instant); the sweep applies each once and moves it to a terminal `Status`. Any recurring-schedule next-fire arithmetic uses **Cronos** (stack §1c) — never hand-rolled.
- **IPC socket listener** — `IpcDevModeListenerService : IHostedService` (Infrastructure) bound to a **local socket only** (Unix domain socket / named pipe per OS); registered **only when** `DeploymentProfile.Mode != saas` AND `ExposureModel` permits — guarded in the DI branch so the SaaS binary never opens it. Authenticates each connection via `IIpcDevModeService.AuthenticateConnectionAsync`. Never binds a TCP/remote endpoint.
- **IAM authorizer** — consumed from `roles-permissions.md` as `IPlatformIamService`: one `PlatformIamService` on every profile; it branches on the deployment mode (self-host owner-allow with no audit, SaaS default-deny + audit), not on a swapped adapter. This subsystem registers no authorizer of its own.
- **Audit/feature-flag persistence** — provider-agnostic via EF Core (Postgres/SQLite chosen by the existing `DbProvider` adapter); `IamAuditLog` is `[APPEND-ONLY]` (`bigint` identity PK, insert-only).

---

### 8. Dependencies (stack-doc libs used)

| Need | Library (party) | Where |
|------|-----------------|-------|
| Web host, controllers, versioning, ProblemDetails | Microsoft.AspNetCore.* + Asp.Versioning.Mvc (2nd) | all three controllers |
| ORM, named query filters (soft-delete + tenant), two providers | EF Core 10 + Npgsql.EntityFrameworkCore.PostgreSQL (3rd) / EFCore.Sqlite (2nd) by DI | all persistence |
| App JSON for `[VC:JSON]` columns (`Tags`, `ContentLabels`) | **Newtonsoft.Json** via hand-rolled `ValueConverter<T,string>`+`ValueComparer` | `StreamPresets`, `ScheduledStreamChanges` |
| Constant-time key compare, key hashing | `System.Security.Cryptography` (`CryptographicOperations.FixedTimeEquals`, SHA-256) in-box (1st) | `IpcDevModeService` |
| Background scheduler + run-once on SaaS | `BackgroundService` + `PeriodicTimer` (in-box) + `IRunOnceGuard` (`DistributedLock.Postgres` 3rd / no-op lite); **Cronos** (3rd) for recurring-cron next-fire arithmetic | `ScheduledStreamChangeSchedulerService` |
| Local IPC transport | `System.Net.Sockets` / named-pipe in-box (1st) | IPC listener |
| Helix calls (update channel info, category search) | typed `ITwitchHelixClient` sub-clients (`ITwitchChannelsApi`, `ITwitchSearchApi`) over `HttpClient` + Microsoft.Extensions.Http.Resilience (2nd) | stream metadata push |
| Audit/feature-flag JSON-config columns | Newtonsoft.Json `[VC:JSON]` converters | `IamAuditLog.MetadataJson` (read), flag config |
| Logging | `ILogger` + `[LoggerMessage]` source-gen + OpenTelemetry (2nd) | all services |

---

### 9. Decisions (resolved)

- **Preset deletion vs. pending schedules.** Deleting a `StreamPresets` row referenced by a `pending` `ScheduledStreamChanges` row is **refused** with `VALIDATION_FAILED`; the operator cancels the dependent schedule first. This wins over nulling `StreamPresetId` because it keeps the schedule's preset name meaningful and makes operator intent explicit. (`DeletePresetAsync` enforces this; schema permits the nullable `StreamPresetId` form, but the design does not use it for deletion.)
- **Channel-info field gating (CCL / language / branded-content).** `ContentClassificationLabels`, `BroadcasterLanguage`, and branded-content already ride in `UpdateStreamMetadataRequest` / `ModifyChannelInformationRequest` (twitch-helix §4.1) and persist to `Channels`. Each is gated by its own seeded `ActionDefinitions` key — `channel:ccl:write`, `channel:language:write`, `channel:brandedcontent:write` — held to the **same Twitch scope (`channel:manage:broadcast`) and the same Editor floor** as title/game/tags (one key per field, not folded, so a broadcaster can raise one field's floor via `ChannelActionOverride` without touching the others). `UpdateMetadataAsync` floor-checks only the fields actually present in the request.
- **Extensions config — included, low priority.** Channel extensions panel/overlay/component activation (Helix `GET`/`PUT /users/extensions`, Twitch scope `user:edit:broadcast`) is exposed via `IStreamToolsService.Get/UpdateExtensionsAsync` and the `/extensions` routes, gated by `channel:extensions:write` (Editor floor). The scope is progressive (requested when the operator first opens the extensions surface). No domain event — extensions are Twitch-side panel config, not a streamed-metadata change.
- **Whispers — included, gated + rate-limited; lives in chat/messaging, not here.** Sending whispers (Helix `POST /whispers`, Twitch scope `user:manage:whispers`) is a **chat/messaging** capability (spam/ban risk → must be gated + rate-limited), not a stream-admin concern. It is **not** implemented in this subsystem. Its home is the chat/messaging surface (the Helix Whispers sub-client `ITwitchWhispersApi.SendWhisperAsync` for the wire call / `commands-pipelines.md` chat-send path); its action key is **`chat:whisper:send`** (management plane, `Low` danger tier, Editor floor, rate-limited via the same per-channel send budget as chat sends). **Orchestrator pointer:** assign `chat:whisper:send` + the `POST /whispers` method to the chat/messaging spec (it has no dedicated home yet — twitch-helix §3.3 covers moderation writes but not chat-send; chat-send lives behind `IChatProvider`, whispers behind `ITwitchWhispersApi.SendWhisperAsync`).
- **Guest Star — ingest-only, EventSub-owned (no manageable Helix write endpoints in this app).** Twitch has **not** deprecated Guest Star — live docs still list all four EventSub topics (`channel.guest_star_session.begin|.end`, `channel.guest_star_guest.update`, `channel.guest_star_settings.update`, all `beta`). This app does not build a Guest Star session-management UI; it ingests the four topics read-side (`GuestStarTranslators.cs` → domain events), scope-gated on the read scopes (`channel:read:guest_star` / `moderator:read:guest_star`) with the same per-topic graceful degradation as every other beta/optional topic. Not a stream-admin write surface.
- **Charity & Goals — ingest-only, EventSub-owned.** Charity campaigns and creator Goals have **no manageable Helix write endpoints** (Twitch exposes them only as read/EventSub topics — `channel.charity_campaign.*`, `channel.goal.*`). They are therefore **not** a stream-admin write surface, and there is no write-side service here. The read-side ingest is built (`HypeTrainGoalCharityTranslators.cs` → the `Community` charity/goal domain events).

---

### IPC dev-mode (as built): key registry

- `IpcDevModeController` at `api/v1/system/ipc` (a NEW controller, not routes on `SystemController`),
  gated by the Plane-C policy **`system:ipc:manage`** (sensitive, category FeatureFlag, granted to
  `platform-super-admin`) — NOT a raw role string (repo invariant: Plane-C gates on IAM policy keys).
  On self-host `AuthorizePlatformAsync` short-circuits to allow, so the bootstrapped owner needs no
  IAM rows; on SaaS every route 503s first regardless.
- Key mint = `nnzb_ipc_` + 64 hex (32 CSPRNG bytes), stored ONLY as SHA-256 lowercase hex; plaintext
  returned exactly once on create. `AuthenticateConnectionAsync` = constant-time
  `FixedTimeEquals` across live keys, refusing outright when dev mode is off or the profile is SaaS.
- Dev mode "enabled" = at least one live, enabled, unexpired key AND profile != saas.
- Revoke both tombstones (`DeletedAt`) and flips `IsEnabled=false`; create validates label ≤100 and
  a future `ExpiresAt`.

#### IPC socket listener

- `IpcDevModeListenerService`: Windows = named pipe `nomnomzbot-ipc`; POSIX = Unix domain
  socket at `SelfHostDataPaths.BaseDirectory/ipc.sock` (NOMNOMZ_DATA_DIR-aware, stale file deleted
  on bind, cleaned up on stop); NEVER TCP. Registered only in the non-SaaS DI branch (excluded from
  the hosted-worker scan) AND refuses in StartAsync — a double guard.
- **Wire:** newline-delimited JSON. First
  frame `{"key":"nnzb_ipc_…"}` → `{"ok":true}` or one `FORBIDDEN` refusal + close (auth via the
  scoped `AuthenticateConnectionAsync`, re-checked per connection so runtime revocation holds).
  Post-auth: `{"type":"ping"}` and `{"type":"status"}` only — no invented capabilities; unknown or
  malformed frames get an error frame without dropping the connection.
- Bounds: max 4 concurrent connections (`BUSY`), 64 KB frame cap (`FRAME_TOO_LARGE` + close),
  5-minute idle close (TimeProvider-driven). Bind failure logs and never fails the host.
- Transport is seam-based (`IIpcListenerFactory`/`IIpcConnection`, mirroring the OBS socket seam)
  with the shared NDJSON framing (`StreamIpcConnection`) tested against real streams.
