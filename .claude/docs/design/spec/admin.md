# Spec: admin, live ops and analytics

> Merged on 2026-12-13 from 4 files. Platform admin, stream admin, broadcaster live ops and analytics specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/platform-admin.md` (2026-10-28)
- `design/spec/stream-admin.md` (2026-10-03)
- `design/spec/broadcaster-liveops.md` (2026-10-05)
- `design/spec/analytics.md` (2026-11-29)

<!-- merged-from: design/spec/platform-admin.md | last change 2026-10-28 -->

# Interface Specification — Platform Admin: Content Authoring & Propagation

**Status:** Implementable. Code from this directly.
**Sources (authoritative):** `roles-permissions.md` (Plane C — platform IAM, `IamAuditLog` O.9, `IPlatformIamService.AuthorizePlatformAsync`, §5 cell format); `PRODUCT-ALIGNMENT.md` (D-series decisions, `saas` restricted-option marker); the live tree — `AdminController`, `PlatformAdminController`, `PlatformIamController`, `AdminBillingController`, `FeatureFlagAdminController`, `PlatformAnalyticsController`, `AdminSpamDefenseController`, `PlatformContentController` and the four `*DefaultsAdminController`s; the platform-content seeders (`DefaultCommandsSeeder`, `FirstPartyWidgetCatalogueSeeder`, `RaidFlowSeeder`, `RaidStartFlowSeeder`, `RaidCommitFlowSeeder`, `EventResponseDefaultsSeeder`, `TtsVoiceSeeder`, `BillingTierSeeder`, `IamCatalogSeeder`, `ActionDefinitionSeeder`, `PronounSeeder`, `ConfigSeeder`, and the rest) in `NomNomzBot.Infrastructure/Content/*`; the existing tenant-scoped entities `Command` (`Domain/Commands/Entities/Command.cs`), `Widget` + `WidgetVersion` (`Domain/Widgets/Entities/Widget.cs` — already carries the `GalleryItemId`/`InstalledSourceRevision` staleness pattern this spec generalizes), `CodeScript` + `CodeScriptVersion` (`Domain/CustomCode/Entities/*`, append-only version rows), `Pipeline` (`Domain/Commands/Entities/Pipeline.cs`).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/...")]`; surrogate PK `guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; explicit types (never `var`); PolyForm Noncommercial header on every source file.

**`saas` mode marker:** this whole subsystem is a **platform-employee surface** — it exists only where a Plane-C IAM principal exists at all, which is the `saas` deployment profile. `saas` mode is **RESTRICTED**: you may not earn money with NomNomzBot (no selling it, no paid hosting or paid service built on it), and that right is reserved to NoMercy Labs; a self-hosted operator never sees this plane (their own channel's content editors — `CommandsController`, `WidgetsController`, `PipelinesController`, `CodeScriptsController` — are the entire authoring surface they get, and platform content on `self_host_*` is simply what the seeders wrote once, unmanaged, exactly as today). Every screen and route in this spec carries this marker; none of it is built or exposed on a self-host profile.

---

## 1. Problem

Every piece of platform-shipped content — system commands, first-party widgets, system pipelines (raid flow), default event responses, TTS voices, billing tiers — is written **once**, by a C# seeder, into every tenant's own rows at onboarding time. There is no controller, no service, no dashboard screen that lets a platform operator **change** that content after the fact. The seeder principle that keeps this safe today (`seeders-adopt-empty-stubs`: adopt an empty stub, never overwrite built content, never match on name alone) is exactly why nothing can reach the 400 tenants who already have a copy — the seeder only ever runs once per tenant, at creation.

Two questions have to be settled before any of that surface is built. §2 settles them.

---

## 2. Decisions

### 2.1 Propagation — what happens to a tenant who renamed / edited / deleted their copy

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

### 2.2 Seed vs template vs live — what a platform content row actually is

**Decision: platform content is an immutable, versioned template. A tenant installs a snapshot of a version; it is never a live pointer to a shared row.**

Concretely: a `PlatformContentDefinition` (one per shipped command/widget/pipeline/script, keyed by kind + natural key) owns an append-only sequence of `PlatformContentVersion` rows (§3.1–3.2) — the same append-only-version shape already used by `WidgetVersion` and `CodeScriptVersion`. A tenant's own `Command` / `Widget` / `Pipeline` / `CodeScript` row carries a nullable `PlatformSourceDefinitionId` + `PlatformSourceVersion` + `PlatformSourceHash` (§3.3), generalizing the `Widget.GalleryItemId` / `InstalledSourceRevision` pattern that already exists for gallery-installed widgets to all four content kinds. Installing (seeding, or a later `publish_as_new`) copies the version's payload into the tenant's row and stamps the provenance fields; it does not create a foreign-key dependency the tenant's row can't survive without.

An owner edit is therefore **a new immutable version plus a fan-out job** (§3.4) that walks tenant rows per the chosen publish mode and re-copies the payload — never a schema migration, never a live cross-tenant read.

**Why the other two lose:**
- **A row the seeder writes (current state)** loses because a plain seed has no version history, no revision number, and no way to tell "this tenant's copy is stale" from "this tenant edited it on purpose" — which is precisely why `WidgetGalleryItem` already had to grow `SourceRevision` on top of its seeder to represent this same problem for one content kind. Generalizing that field (as `PlatformSourceVersion`/`PlatformSourceHash`) rather than re-inventing a fourth ad hoc staleness marker is the smaller, already-validated change.
- **A live reference tenants point at** loses on three counts: (a) it removes per-tenant edit independence outright — a tenant could no longer rename or customize their copy while it's still "the platform command", because there would be nothing tenant-owned to edit; (b) a live pointer means a platform edit changes 400 tenants' *live* behavior the instant it saves, with no preview and no opt-out — a direct violation of `consequences-must-be-visible` and opt-in/default-deny; (c) every tenant-scoped read in this codebase runs through a global EF query filter scoped to one tenant (`ITenantScoped.BroadcasterId`) — a row genuinely shared and live-read across tenants breaks that isolation model everywhere else it's assumed (unique-index scoping, soft-delete filters, audit attribution), for a benefit (no copy step) that a versioned template gets for free via `publish_as_new`.

---

## 3. Entity shapes

All new entities live in `NomNomzBot.Domain/PlatformContent/Entities/` (new domain folder — platform-scoped content authoring is its own responsibility, distinct from the tenant-scoped `Commands`/`Widgets`/`CustomCode` folders it feeds). None are `ITenantScoped` — they are platform-global by design (§2.2).

### 3.1 `PlatformContentDefinition`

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

### 3.2 `PlatformContentVersion` (append-only, immutable once published)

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

### 3.3 Tenant-side provenance (`IPlatformSourced`)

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

### 3.4 `PlatformContentPublishJob` (append-only, one row per publish attempt)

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

## 4. §5 — Controller endpoints

One new controller. `[ApiVersion("1.0")]`, inherits `BaseController`, `[Authorize]`, returns `StatusResponseDto<T>`/`PaginatedResponse<T>` via `ResultResponse(...)`. Not a channel route — no tenant resolution, matching the existing `PlatformIamController`/`PlatformAnalyticsController` convention (`platform/…` prefix reserved for Plane-C surfaces).

### `PlatformContentController` — `[Route("api/v{version:apiVersion}/platform/content")]`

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

## 5. Audit contract

Every `PlatformContentController` write action, and every publish job's execution, appends a row to `IamAuditLog` (roles-permissions.md schema O.9) — the same append-only Plane-C audit table every other cross-tenant platform action already writes to. Two fields are **added** to `IamAuditLog` in this slice (schema is not locked; extend in place, `no-backwards-compat-build-right`):

| New field | Type | Notes |
|---|---|---|
| `AffectedTenantCount` | `int?` | Set on `content:publish` rows to the job's `ConfirmedAffectedCount`; null for non-fan-out actions |
| `PublishJobId` | `Guid?` | FK `PlatformContentPublishJob`; null for non-publish actions |

Populated per existing `IamAuditLog` columns: `Permission` = the action key exercised (`content:author`, `content:publish`, `content:publish:force`); `TargetResource` = `{Kind}:{Key}@v{Version}` (e.g. `command:sr@v3`); `TargetBroadcasterId` stays null for a fan-out (it targets many tenants, not one — `AffectedTenantCount` carries that instead); `Justification` is **required** (not merely accepted) on every `content:publish` call with `Mode = force`, mirroring the existing `BreakGlass` justification requirement; `Outcome` records success/failure/partial (a `force` publish that fails mid-fan-out is `Outcome = Partial` with `PlatformContentPublishJob.Status = failed` carrying the detail). No content-authoring or publish action is exempt from this table — the same "universal Gate-2 coverage is a hard invariant" rule that governs every other tenant-scoped controller in `roles-permissions.md` §0 applies here to Plane-C coverage.

---

## 6. Platform defaults admin & per-channel reset

Platform content (§2–§5) is *installable content*. Platform **defaults** are the other half: the runtime-editable
values every channel follows until it chooses for itself. Both live in the platform admin plane; both are `saas`-only
(§0 marker).

### 6.1 Platform defaults admin (Plane-C · `platform:defaults:manage`)

Four controllers, each `[PlatformPlane]` + `[Authorize(Policy = IamPermissionKeys.PlatformDefaultsManage)]`, each
following the same shape: **read** the current defaults, **preview** the counted blast radius of a change, then
**write**. Nothing is saved from a blind button — the preview names how many channels a change moves.

| Family | Route prefix | Read | Preview | Write |
|---|---|---|---|---|
| Action permission floors | `api/v1/admin/platform-defaults/actions` | `GET` | `GET {actionKey}/blast-radius` | `PUT {actionKey}` (null level clears) |
| Event responses | `api/v1/admin/platform-defaults/event-responses` | `GET` | `POST {eventType}/blast-radius` | `PUT {eventType}` |
| Built-in command replies | `api/v1/admin/platform-defaults/builtin-replies` | `GET` | `POST {builtinKey}/{slot}/blast-radius` | `PUT {builtinKey}/{slot}` |
| TTS voice | `api/v1/admin/platform-defaults/tts-voice` | `GET` (+ `GET candidates`) | `POST blast-radius` | `PUT` |

### 6.2 Per-channel reset to the platform default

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

### 6.3 The admin plane's tabs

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

## 7. Open dependencies (not blockers — named so the building slices don't re-derive them)

- `content:*` are IAM permission keys and must stay in `IamPermissionKeys` + `IamCatalogSeeder` (a policy whose key is absent from the seeded IAM catalogue is a seed bug).
- `IamAuditLog`'s two new columns (§5) require a migration in **both** migration assemblies (SQLite + Postgres) per `two-migration-assemblies-always-both`.
- The tenant-entity provenance fields (§3.3) require the same dual migration, plus a one-time backfill pass that stamps existing tenant rows created by the current seeders with `PlatformSourceDefinitionId`/`Version`/`Hash` computed retroactively from the seeder's own known payload — otherwise every pre-existing tenant row reads as tenant-authored (`PlatformSourceDefinitionId = null`) and is silently excluded from every future `update_in_place_where_untouched` publish. This backfill is the exit condition for "existing tenants are reachable."

---

<!-- merged-from: design/spec/stream-admin.md | last change 2026-10-03 -->

# Interface Specification — `stream-admin` subsystem

Directly-implementable interface contract. Owner codes from this first-try. No ambiguity intended.

**Scope:** three cohesive areas.
- **Stream tools** — title/game/tag edits with a role floor (Twitch defines our defaults: on Twitch, Editors edit stream info while Moderators only moderate chat, so title/game/tags floor at Editor), per-game/per-segment presets, scheduled changes (mid-stream segment switch). Helix-backed.
- **Platform admin console (Plane-C IAM)** — operator IAM (roles/permissions/principals/assignments), audited support access (`tenant:access`, logged), tenant suspend/read, feature-flag administration. Default-deny, least-privilege, every cross-tenant act audited.
- **IPC developer mode** — opt-in (off by default), key-gated, local-socket-only tokenless dev hook-in. Never exposed remotely.

**Binding conventions (apply to every type below):** C# namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (never `.Result`/`.Wait`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` + `[Route("api/v{version:apiVersion}/...")]`; **Newtonsoft.Json** for app JSON (every `[VC:JSON]` column is a hand-rolled `ValueConverter<T,string>` + `ValueComparer`); surrogate PKs = `Guid` via `Guid.CreateVersion7()`; Twitch ids are indexed attribute columns; tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`); soft-delete (`IsDeleted`/`DeletedAt`) global filter; deployment-profile adapters chosen by DI.

> **Convention reconciliation (load-bearing — read once).** The locked schema widens `BroadcasterId` `string`→`Guid` and demotes raw-Twitch-id PKs to indexed `Twitch*Id` attribute columns (schema §1.1). **This spec is written to the locked post-rebuild model: every tenant key is `Guid`** — and the rebuilt code matches it: `PipelineExecutionContext.BroadcasterId` is `Guid`, and the Helix surface is `Guid`-keyed end-to-end (e.g. `ITwitchChannelsApi.ModifyChannelInformationAsync(Guid broadcasterId, …)` resolves `Channels.TwitchChannelId` internally before the Helix call). New service interfaces below take `Guid`; do **not** reintroduce `string` tenant keys.

---

## 1. Entities

All tables are defined in the **LOCKED** schema `.claude/docs/design/2026-06-16-database-schema.md`. This subsystem **owns** (reads + writes) the following; it does not redefine them — fields/types are authoritative there. Key columns restated only for the surface this spec touches.

### Stream tools
- **`StreamPresets`** (schema F.10) `[soft-delete, tenant]` — saved title/game/tag presets.
  Key fields: `Id Guid PK`, `BroadcasterId Guid FK→Channels`, `Name string(100)`, `Title string(255)?`, `GameId string(50)?`, `GameName string(255)?`, `Language string(8)?`, `Tags text? [VC:JSON List<string>]`, `ContentLabels text? [VC:JSON List<string>]`, `IsBrandedContent bool`, `SortOrder int`. **Unique** `(BroadcasterId, Name)`.
- **`ScheduledStreamChanges`** (schema F.11) `[soft-delete, tenant]` — queued title/game/tag changes applied at `ScheduledFor`.
  Key fields: `Id Guid PK`, `BroadcasterId Guid FK→Channels`, `StreamPresetId Guid? FK→StreamPresets`, `Title string(255)?`, `GameId string(50)?`, `GameName string(255)?`, `Tags text? [VC:JSON]`, `ContentLabels text? [VC:JSON]`, `ScheduledFor timestamp`, `Status string(20) [VC:enum] pending|applied|failed|canceled`, `AppliedAt timestamp?`, `LastError string(1000)?`, `CreatedByUserId Guid? FK→Users`. **Index** `(BroadcasterId, ScheduledFor)`, `(Status, ScheduledFor)` (due-now sweep).
- **`Channels`** (schema A.2) — read/write **current** values only: `Title`, `GameId`, `GameName`, `Language`, `Tags [VC:JSON]`, `ContentLabels [VC:JSON]`, `IsBrandedContent`, `Status`, `SuspendedAt`, `SuspendedReason`. (Presets/scheduled changes never live here; the scheduler writes `Channels` current values when it applies.)
- **`ActionDefinitions`** (schema B.3) `[GLOBAL, seed]` — read-only here: the role-floor catalog. Relevant rows: `channel:title:write`, `channel:game:write`, `channel:tags:write`, `channel:ccl:write`, `channel:language:write`, `channel:brandedcontent:write`, `channel:extensions:write` — all seeded `FloorLevel = Editor` (Twitch defines our defaults: native Editors edit stream info, Moderators only moderate chat). The role floor is resolved through this table, never hard-coded. (CCL / `BroadcasterLanguage` / branded-content carry the same `channel:manage:broadcast` Twitch scope and the same Editor floor as title/game/tags; `channel:extensions:write` gates the extensions-config write, Twitch scope `user:edit:broadcast`.)
- **`ChannelActionOverrides`** (schema B.4) — read-only here: per-channel raise/lower of the above action levels (floor-clamped).

### Platform admin (Plane-C IAM)
- **`IamPermissions`** (C.1) `[GLOBAL, seed]` — `Key` e.g. `tenant:read`, `tenant:suspend`, `tenant:access`, `featureflag:write`, `audit:read`, `iam:manage`.
- **`IamRoles`** (C.2) `[GLOBAL, soft-delete]`, **`IamRolePermissions`** (C.3) M2M, **`IamPrincipals`** (C.4) `[GLOBAL, soft-delete]` (employee/service_account), **`IamRoleAssignments`** (C.5) — bind principal→role, optional `ScopeChannelId` (one-tenant narrow), `ExpiresAt` (break-glass).
- **`Channels`** (A.2) — admin writes `Status`/`SuspendedAt`/`SuspendedReason` for suspend; reads for tenant listing.
- **`FeatureFlag`** + **`FeatureFlagOverride`** (P.13) — global flag definition (rollout %, `MinTierId` FK→`BillingTier`, consent/deployment gating) + per-tenant override `(FeatureFlagId, BroadcasterId)` unique.
- **`IamAuditLog`** (O.9) `[APPEND-ONLY]` — the canonical Plane-C accountability log: `PrincipalId`, `Permission`, `TargetBroadcasterId?`, `TargetResource?`, `Justification?`, `BreakGlass bool`, `Outcome allowed|denied`, `SourceIpCipher? [PII-shred]`, `OccurredAt`. Every privileged/cross-tenant operator action (incl. `tenant:access`) writes one row.
- **`ComplianceAuditLog`** (O.10) `[APPEND-ONLY]` — read-only here (admin audit-search surface includes erasure/export/consent/retention rows).

### IPC developer mode
- **`IpcDevModeKeys`** (A.5) `[soft-delete]` — `Id Guid PK`, `KeyHash string(64) Unique`, `Label string(100)?`, `IsEnabled bool` (off by default), `CreatedByUserId Guid? FK→Users`, `ExpiresAt timestamp?`. Hashed local-IPC gate key; never remote.
- **`DeploymentProfile`** (P.12) `[GLOBAL, single-row]` — read-only here: `ExposureModel` and `Mode` gate whether the IPC socket may even start (lite/self-host only).

---

## 2. Domain events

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

## 3. Service interfaces

Module-first paths: the Plane-C interface is `NomNomzBot.Application/Identity/Services/IPlatformAdminService.cs` (DTOs in `Application/Identity/Dtos/PlatformAdminDtos.cs`), implemented in `NomNomzBot.Infrastructure/Identity/PlatformAdminService.cs`; the stream-tools interfaces (not built yet) belong in the Stream domain folder. All async, `Result<T>`, `CancellationToken ct = default` last. Implementations use repositories + `IUnitOfWork`, never raw `DbContext` from a controller path.

### 3.1 `IStreamToolsService` — `NomNomzBot.Application.Services`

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

### 3.2 `IPlatformAdminService` — `NomNomzBot.Application.Identity.Services`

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

### 3.3 `IIpcDevModeService` — `NomNomzBot.Application.Services`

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

## 4. DTOs / contracts

All `public sealed record`. As-built, the Plane-C DTOs live in `NomNomzBot.Application/Identity/Dtos/PlatformAdminDtos.cs`; the stream-tools and IPC DTOs sit beside their own services. App JSON uses Newtonsoft.Json for `[VC:JSON]` columns; the wire is System.Text.Json with camelCase properties.

### Stream tools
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

### Platform admin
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

### IPC
```csharp
public sealed record CreateIpcKeyRequest(string? Label, DateTime? ExpiresAt);

public sealed record IpcDevModeKeyDto(
    Guid Id, string? Label, bool IsEnabled, DateTime? ExpiresAt, DateTime CreatedAt,
    string? PlaintextKey);  // non-null ONLY in the CreateKeyAsync response; null on every list/get
```

---

## 5. Controller endpoints

All controllers extend `BaseController` (`NomNomzBot.Api.Controllers`), are `[ApiVersion("1.0")]`, `[Authorize]`, return via `ResultResponse(...)` / `GetPaginatedResponse(...)`. Channel-scoped routes use the `{channelId}` string template (a 26-char ULID on the wire, decoded to the tenant `Guid` — platform-conventions §5 "Wire id format"); Plane-C admin tenant routes use `{broadcasterId:guid}` (the `guid` constraint accepts a ULID too).

### `StreamToolsController : BaseController`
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

### `PlatformAdminController : BaseController`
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

### `FeatureFlagAdminController : BaseController`
`[Route("api/v{version:apiVersion}/admin/feature-flags")]` `[Tags("Feature Flags")]` `[PlatformPlane]` `[Authorize(Policy = "featureflag:write")]` `[EnableRateLimiting("admin")]`
Plane-C, default-deny. **Every** route (reads included) requires `featureflag:write`. It drives `IFeatureFlagAdminService` (platform-conventions §3.4); the DTOs are in `Application/Abstractions/Platform/FeatureFlagDtos.cs`. The route table is the platform-conventions §5 table (list, upsert, list-overrides, set/remove override, blast-radius preview) — restated there, not here.

### `IpcDevModeController : BaseController`
`[Route("api/v{version:apiVersion}/system/ipc")]` `[Tags("System")]` `[Authorize(Policy = "system:ipc:manage")]`
Manages the **key registry** only (the socket itself is process-local, never HTTP). Gated to owner/self-host: returns `503 ServiceUnavailable` when `DeploymentProfile.Mode == saas`.

| Verb | Route | Request DTO | Response DTO | Auth |
|------|-------|-------------|--------------|------|
| GET | `/` | — | `StatusResponseDto<bool>` (enabled?) | platform · `system:ipc:manage` |
| GET | `/keys` | — | `StatusResponseDto<List<IpcDevModeKeyDto>>` | platform · `system:ipc:manage` |
| POST | `/keys` | `CreateIpcKeyRequest` | `StatusResponseDto<IpcDevModeKeyDto>` (plaintext once) | platform · `system:ipc:manage` |
| DELETE | `/keys/{keyId:guid}` | — | `StatusResponseDto<object>` | platform · `system:ipc:manage` |

---

## 6. Pipeline actions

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

### `SetStreamMetadataAction` — **not built** (open)
- **Type string:** `set_stream_metadata`
- **Config (`action` parameters):**
  - `title` (string, optional, supports `{variable}` substitution)
  - `game` (string, optional — game name, resolved to id via Helix search)
  - `tags` (string, optional — comma-separated)
  - `preset_id` (string, optional — a saved preset id in ULID or Guid form, decoded with `OwnedIdCodec`; inline fields override the preset on conflict)
- **Behavior:** reads the tenant from `ctx.BroadcasterId` (a `Guid`); applies the metadata via `IStreamToolsService.UpdateMetadataAsync` / `ApplyPresetAsync` (so the **same role floor + Helix push + `Channels` persist + `StreamMetadataUpdatedEvent`** apply); the acting identity is the channel/broadcaster (event triggers run with broadcaster authority, so the floor passes). Returns `ActionResult.Success("metadata updated")` or `ActionResult.Failure(...)` on Helix/validation failure. Fail-closed: unknown/empty config → `Failure`. It depends on `IStreamToolsService`, which is not built (§3.1).

> No admin/IPC pipeline actions — Plane-C ops and IPC dev mode are out-of-band of the per-channel pipeline engine.

---

## 7. DI registration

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

## 8. Dependencies (stack-doc libs used)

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

No **new** third-party dependency is introduced by this subsystem. `DistributedLock.Postgres` / `Cronos` are already accepted in the stack doc (§1c); `DistributedLock.Postgres` runs on the SaaS profile (no-op on lite), and `Cronos` covers recurring-cron next-fire arithmetic.

---

## 9. Decisions (resolved)

- **Preset deletion vs. pending schedules.** Deleting a `StreamPresets` row referenced by a `pending` `ScheduledStreamChanges` row is **refused** with `VALIDATION_FAILED`; the operator cancels the dependent schedule first. This wins over nulling `StreamPresetId` because it keeps the schedule's preset name meaningful and makes operator intent explicit. (`DeletePresetAsync` enforces this; schema permits the nullable `StreamPresetId` form, but the design does not use it for deletion.)
- **Channel-info field gating (CCL / language / branded-content).** `ContentClassificationLabels`, `BroadcasterLanguage`, and branded-content already ride in `UpdateStreamMetadataRequest` / `ModifyChannelInformationRequest` (twitch-helix §4.1) and persist to `Channels`. Each is gated by its own seeded `ActionDefinitions` key — `channel:ccl:write`, `channel:language:write`, `channel:brandedcontent:write` — held to the **same Twitch scope (`channel:manage:broadcast`) and the same Editor floor** as title/game/tags (one key per field, not folded, so a broadcaster can raise one field's floor via `ChannelActionOverride` without touching the others). `UpdateMetadataAsync` floor-checks only the fields actually present in the request.
- **Extensions config — included, low priority.** Channel extensions panel/overlay/component activation (Helix `GET`/`PUT /users/extensions`, Twitch scope `user:edit:broadcast`) is exposed via `IStreamToolsService.Get/UpdateExtensionsAsync` and the `/extensions` routes, gated by `channel:extensions:write` (Editor floor). The scope is progressive (requested when the operator first opens the extensions surface). No domain event — extensions are Twitch-side panel config, not a streamed-metadata change.
- **Whispers — included, gated + rate-limited; lives in chat/messaging, not here.** Sending whispers (Helix `POST /whispers`, Twitch scope `user:manage:whispers`) is a **chat/messaging** capability (spam/ban risk → must be gated + rate-limited), not a stream-admin concern. It is **not** implemented in this subsystem. Its home is the chat/messaging surface (the Helix Whispers sub-client `ITwitchWhispersApi.SendWhisperAsync` for the wire call / `commands-pipelines.md` chat-send path); its action key is **`chat:whisper:send`** (management plane, `Low` danger tier, Editor floor, rate-limited via the same per-channel send budget as chat sends). **Orchestrator pointer:** assign `chat:whisper:send` + the `POST /whispers` method to the chat/messaging spec (it has no dedicated home yet — twitch-helix §3.3 covers moderation writes but not chat-send; chat-send lives behind `IChatProvider`, whispers behind `ITwitchWhispersApi.SendWhisperAsync`).
- **Guest Star — ingest-only, EventSub-owned (no manageable Helix write endpoints in this app).** Twitch has **not** deprecated Guest Star — live docs still list all four EventSub topics (`channel.guest_star_session.begin|.end`, `channel.guest_star_guest.update`, `channel.guest_star_settings.update`, all `beta`). This app does not build a Guest Star session-management UI; it ingests the four topics read-side (`GuestStarTranslators.cs` → domain events), scope-gated on the read scopes (`channel:read:guest_star` / `moderator:read:guest_star`) with the same per-topic graceful degradation as every other beta/optional topic. Not a stream-admin write surface.
- **Charity & Goals — ingest-only, EventSub-owned.** Charity campaigns and creator Goals have **no manageable Helix write endpoints** (Twitch exposes them only as read/EventSub topics — `channel.charity_campaign.*`, `channel.goal.*`). They are therefore **not** a stream-admin write surface, and there is no write-side service here. The read-side ingest is built (`HypeTrainGoalCharityTranslators.cs` → the `Community` charity/goal domain events).

All surfaces are pinned by the locked schema, the existing code conventions, and the stack/decisions docs; there is no remaining ambiguity.

---

## As-built — IPC dev-mode key registry (2026-07-17, item 23 slice A)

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
- The local socket listener (`IpcDevModeListenerService`) ships alongside the registry — see the
  as-built addendum below (2026-07-17).

### As-built addendum — IPC socket listener (2026-07-17)

- `IpcDevModeListenerService` shipped: Windows = named pipe `nomnomzbot-ipc`; POSIX = Unix domain
  socket at `SelfHostDataPaths.BaseDirectory/ipc.sock` (NOMNOMZ_DATA_DIR-aware, stale file deleted
  on bind, cleaned up on stop); NEVER TCP. Registered only in the non-SaaS DI branch (excluded from
  the hosted-worker scan) AND refuses in StartAsync — a double guard.
- **Wire (defined as-built — §7 specified gating/transport only):** newline-delimited JSON. First
  frame `{"key":"nnzb_ipc_…"}` → `{"ok":true}` or one `FORBIDDEN` refusal + close (auth via the
  scoped `AuthenticateConnectionAsync`, re-checked per connection so runtime revocation holds).
  Post-auth: `{"type":"ping"}` and `{"type":"status"}` only — no invented capabilities; unknown or
  malformed frames get an error frame without dropping the connection.
- Bounds: max 4 concurrent connections (`BUSY`), 64 KB frame cap (`FRAME_TOO_LARGE` + close),
  5-minute idle close (TimeProvider-driven). Bind failure logs and never fails the host.
- Transport is seam-based (`IIpcListenerFactory`/`IIpcConnection`, mirroring the OBS socket seam)
  with the shared NDJSON framing (`StreamIpcConnection`) tested against real streams.

---

<!-- merged-from: design/spec/broadcaster-liveops.md | last change 2026-10-05 -->

# Interface Specification — `broadcaster-liveops` subsystem

**Status:** Directly implementable. Owner codes from this first-try. Closes gap **A — Broadcaster live-ops
writes** (`_GAP-AUDIT.md`): the **write side** of the broadcaster's live-ops surface — Polls, Predictions,
Raids, Ads/Commercials, Stream Schedule, Stream Markers, Clips — now has an owner.

**As-built (2026-09-30):** the write side ships as **ONE controller, `LiveOpsController`**, that calls the Helix
category sub-clients (`ITwitchPollsApi`, `ITwitchPredictionsApi`, `ITwitchRaidsApi`, `ITwitchAdsApi`,
`ITwitchClipsApi`, `ITwitchScheduleApi`, `ITwitchStreamsApi`) **directly**. Helix is the only store. **Not built:**
the service layer (`IPollService` … `IClipService`, §3), the F.12/F.13 mirror tables + `ILiveOpsReconciler` (§1,
§3), the write-side `*ManagedEvent` domain events (§2), the `Application/Contracts/LiveOps` DTOs (§4), and the
pipeline actions `start_poll`, `start_prediction`, `start_commercial`, `create_marker` (§6). The shipped surface is
the route table in §5; `start_raid` is the one built pipeline action (§6). Action keys are spelled `live-ops:*`.

**Scope (owns the WRITE side; the read side is owned elsewhere):** this subsystem lets the streamer **act** on
their channel's live-ops controls via Helix mutations. The corresponding **read-side ingest** —
`PollBeganEvent`/`PollEndedEvent`, `PredictionBeganEvent`/`PredictionLockedEvent`/`PredictionEndedEvent`,
`RaidEvent` — is **owned by `twitch-eventsub.md` §2** (those events ride in from `channel.poll.*` /
`channel.prediction.*` / `channel.raid` notifications). This spec **consumes** those ingested events to
reconcile the small amount of stateful local mirror it keeps (active poll / active prediction), and emits its
own **distinct** management/outcome events (`PollManagedEvent`, …) for the action a streamer took. It never
re-declares or re-publishes the read-side events.

> **The poll/prediction split, stated once (load-bearing).** Twitch is the source of truth for the live result
> tallies (vote/point counts) — those arrive on EventSub and are journaled by `twitch-eventsub.md`. This
> subsystem keeps only a **thin local mirror of the *active* poll/prediction** (the one the streamer just
> created) so the dashboard can render "a poll is live, here are its choices, it ends at T" the instant the
> create call returns, **before** the first EventSub progress frame. The mirror is reconciled (and finalized)
> from the ingested `Poll*`/`Prediction*` events; it is **not** an authoritative tally store. Raids, ads,
> schedule, markers, and clips are **fire-and-forget Helix mutations with no local active-state row** (schedule
> is Helix read-through — see §9.4).

**Binding conventions (apply to every type below):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10;
file-scoped namespaces; `Nullable` enabled; async all the way (never `.Result`/`.Wait`); `Result<T>` over
exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR,
no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` +
`[Route("api/v{version:apiVersion}/...")]` inherit `BaseController`, return through `ResultResponse`; surrogate
PKs `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is **`Guid`** (FK→`Channels.Id`); Twitch ids
are indexed `string` attribute columns, never keys; soft-delete (`IsDeleted`/`DeletedAt`) global filter where
noted; `[VC:JSON]` = hand-rolled `ValueConverter<T,string>`+`ValueComparer` over **Newtonsoft.Json**; `[VC:enum]`
columns store the short string token; the single injected clock is `TimeProvider` (never `DateTimeOffset.UtcNow`).
Helix calls go through the `twitch-helix.md` `ITwitchHelixClient` sub-clients — this subsystem **never** builds
raw Helix requests.

## Grounding

- **Source of truth:** locked schema `2026-06-16-database-schema.md` (Domain F — this spec adds **F.12
  `ActivePolls`** / **F.13 `ActivePredictions`** as schema deltas, §1); `2026-06-16-stack-and-dependencies.md`
  (libs); `2026-06-16-decisions-resolved.md` (resolved cross-cutting defaults).
- **Read-side ingest (consumed, not owned):** `twitch-eventsub.md` §2 (`PollBeganEvent`, `PollEndedEvent`,
  `PredictionBeganEvent`, `PredictionLockedEvent`, `PredictionEndedEvent`, `RaidEvent`) + §3.4
  `INotificationDispatcher`.
- **Helix client (consumed, not edited):** `twitch-helix.md` §3 sub-clients. **This spec needs Helix methods
  that the current `twitch-helix.md` sub-clients do NOT expose** (polls, predictions, raids, ads, schedule,
  markers, clips) — every one is listed in §8 as a **reconciliation item for `twitch-helix.md`**. Per the task
  rules this spec does **not** edit `twitch-helix.md`; it codes against the named sub-client methods on the
  assumption they will be added there.
- **Authz (consumed, not owned):** `roles-permissions.md` — Gate-1 (`[Authorize]` + tenant resolution) + Gate-2
  `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey, ct)`. The new
  `ActionDefinitions` rows this subsystem requires are **returned as deltas** (§5.1), not edited into
  `roles-permissions.md` here.
- **Progressive scopes (consumed):** `identity-auth.md` `IScopeGrantService` — each feature's Twitch scope is
  requested **only when the feature is first used**, never at login (§8).
- **Pipeline engine (consumed):** `commands-pipelines.md` §3.13 canonical `ICommandAction` + §4.4
  `ActionContext`/`ActionResult`.

---

## 1. Entities

> **NOT BUILT.** There is no `ActivePolls` / `ActivePredictions` entity, table, migration or `DbSet`. The live-poll and live-prediction mirror below is the deferred design; as built the dashboard reads the current poll/prediction from Helix (`GET …/live-ops/polls`, `…/predictions`). Schedule read-through (below) is as built.

This subsystem **owns two new, small stateful tables** (active poll / active prediction mirror) added to Domain
F of the locked schema, and declares the §2 domain events. Everything else (raids/ads/schedule/markers/clips) is
**stateless** — a Helix mutation with no local row. Schedule is **Helix read-through** (§9.4): no table.

> **Schema delta (this spec) — returned, not edited into the schema file.** Two new Domain-F tables. The
> concrete delta rows are restated in the final summary (`SCHEMA DELTAS`); the EF entity classes live in
> `NomNomzBot.Domain/Entities/`.

### F.12 `ActivePolls` `[soft-delete, tenant]` — the live-poll mirror

One row per **currently-active or just-finalized** poll the bot created. At most one `status=active` row per
tenant (Twitch allows one active poll at a time). Keyed locally by `Guid`; `TwitchPollId` is the indexed Twitch
id used to reconcile against the ingested `Poll*` events.

| Column | Type | Key/Null/Index | Notes |
|---|---|---|---|
| `Id` | guid | PK | Surrogate (UUIDv7). |
| `BroadcasterId` | guid | FK→Channels, Index | Tenant. |
| `TwitchPollId` | string(50) | Index | Twitch poll id (returned by `POST /polls`); set on create. |
| `Title` | string(60) | — | Poll question (Twitch max 60). |
| `Choices` | text | — | **[VC:JSON]** `List<ActivePollChoice>` (`{ Title, TwitchChoiceId?, Votes }`); `Votes`/`TwitchChoiceId` filled by reconcile. |
| `DurationSeconds` | int | — | 15–1800 (Twitch bounds). |
| `ChannelPointsVotingEnabled` | bool | — | Mirror of the create request. |
| `ChannelPointsPerVote` | int | Null | When channel-point voting is on. |
| `Status` | string(20) | Index | `active`\|`completed`\|`terminated`\|`archived` [VC:enum] — mirrors Twitch poll status. |
| `StartedByUserId` | guid | FK→Users, Null | The management user who started it (null = pipeline/system). |
| `StartedAt` | timestamp | Index | From the create response. |
| `EndsAt` | timestamp | — | `StartedAt + DurationSeconds`; drives the dashboard countdown before EventSub. |
| `EndedAt` | timestamp | Null | Set on reconcile from `PollEndedEvent` or an explicit End call. |
| `WinningChoiceTitle` | string(60) | Null | Set on finalize from `PollEndedEvent`. |
| `CreatedAt/UpdatedAt/DeletedAt` | timestamp | DeletedAt Null | |

**Unique** filtered `(BroadcasterId)` WHERE `Status='active' AND DeletedAt IS NULL` (at most one active poll per
tenant). **Index** `(BroadcasterId, TwitchPollId)` (reconcile lookup).

### F.13 `ActivePredictions` `[soft-delete, tenant]` — the live-prediction mirror

One row per currently-active or just-resolved prediction the bot created. At most one non-terminal
(`active`/`locked`) row per tenant.

| Column | Type | Key/Null/Index | Notes |
|---|---|---|---|
| `Id` | guid | PK | Surrogate (UUIDv7). |
| `BroadcasterId` | guid | FK→Channels, Index | Tenant. |
| `TwitchPredictionId` | string(50) | Index | Twitch prediction id (returned by `POST /predictions`). |
| `Title` | string(45) | — | Prediction question (Twitch max 45). |
| `Outcomes` | text | — | **[VC:JSON]** `List<ActivePredictionOutcome>` (`{ Title, TwitchOutcomeId?, Color?, ChannelPoints, Users }`); 2–10 outcomes; tallies filled by reconcile. |
| `PredictionWindowSeconds` | int | — | 30–1800 (Twitch bounds). |
| `Status` | string(20) | Index | `active`\|`locked`\|`resolved`\|`canceled` [VC:enum] — mirrors Twitch. |
| `WinningOutcomeId` | string(50) | Null | Twitch outcome id chosen on resolve. |
| `StartedByUserId` | guid | FK→Users, Null | Management user (null = pipeline/system). |
| `StartedAt` | timestamp | Index | From the create response. |
| `LocksAt` | timestamp | — | `StartedAt + PredictionWindowSeconds`; drives the dashboard countdown. |
| `LockedAt` | timestamp | Null | Set on Lock or reconcile from `PredictionLockedEvent`. |
| `EndedAt` | timestamp | Null | Set on Resolve/Cancel or reconcile from `PredictionEndedEvent`. |
| `CreatedAt/UpdatedAt/DeletedAt` | timestamp | DeletedAt Null | |

**Unique** filtered `(BroadcasterId)` WHERE `Status IN ('active','locked') AND DeletedAt IS NULL`. **Index**
`(BroadcasterId, TwitchPredictionId)`.

> POCO shapes for the `[VC:JSON]` columns (live beside the entities in `NomNomzBot.Domain/Entities/`):
> ```csharp
> public sealed record ActivePollChoice(string Title, string? TwitchChoiceId, int Votes);
> public sealed record ActivePredictionOutcome(
>     string Title, string? TwitchOutcomeId, string? Color, long ChannelPoints, int Users);
> ```

**References (owned elsewhere, never mutated here):** `Channels`/`Users` (`identity-auth.md`), `EventJournal`
(`event-store.md`), `ActionDefinitions`/`ChannelActionOverrides` (`roles-permissions.md`), `IdempotencyKey`
(`twitch-helix.md` §1 — the Helix mutations below are idempotency-guarded inside the sub-clients).

---

## 2. Domain events

> **NOT BUILT.** None of the `*ManagedEvent` / `RaidStartedEvent` / `RaidCanceledEvent` / `CommercialStartedEvent` / `ScheduleSegmentChangedEvent` / `StreamMarkerCreatedEvent` / `ClipCreatedEvent` types exists; `LiveOpsController` publishes no domain event. The only built outbound signal is `RaidSentEvent` (`NomNomzBot.Domain/Stream/Events/`, fields `ToUserId` + `ToDisplayName`), published by the `start_raid` pipeline action (§6) — the built counterpart of `RaidStartedEvent`. The block below is the deferred design.

In `NomNomzBot.Domain/Events/LiveOps/`, each `sealed record : DomainEventBase` (canonical base,
`platform-conventions.md` §2.0 — supplies `Guid EventId` UUIDv7, `Guid BroadcasterId`, `DateTimeOffset
OccurredAt`; events **MUST NOT** redeclare those). All are **tenant-scoped** — the publisher sets the inherited
`BroadcasterId` to the owning channel. These are the **write-side / outcome** events for actions the streamer
took; they are **distinct** from the read-side `Poll*`/`Prediction*`/`Raid*` events ingested by
`twitch-eventsub.md`, which describe Twitch-originated state. The bus journals them (`event-store.md`).

```csharp
namespace NomNomzBot.Domain.Events.LiveOps;

/// <summary>The bot managed a poll on Twitch (started or explicitly ended via Helix). DISTINCT from the
/// ingested PollBeganEvent/PollEndedEvent (which describe Twitch-side lifecycle + live tallies). This carries
/// the management action + actor.</summary>
public sealed record PollManagedEvent : DomainEventBase
{
    public required Guid PollId { get; init; }                 // internal F.12 id
    public required string TwitchPollId { get; init; }
    public required string Action { get; init; }              // "started" | "ended"
    public required string Title { get; init; }
    public Guid? ActorUserId { get; init; }                   // null = pipeline/system
    public required string Source { get; init; }              // "dashboard" | "api" | "pipeline"
}

/// <summary>The bot managed a prediction on Twitch (started, locked, resolved, or canceled via Helix). DISTINCT
/// from the ingested Prediction* events.</summary>
public sealed record PredictionManagedEvent : DomainEventBase
{
    public required Guid PredictionId { get; init; }           // internal F.13 id
    public required string TwitchPredictionId { get; init; }
    public required string Action { get; init; }              // "started" | "locked" | "resolved" | "canceled"
    public required string Title { get; init; }
    public string? WinningOutcomeId { get; init; }            // set only when Action == "resolved"
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}

/// <summary>The bot started a raid to another channel (Helix POST /raids). DISTINCT from the ingested RaidEvent
/// (which fires for an INCOMING raid). Carries the outbound target.</summary>
public sealed record RaidStartedEvent : DomainEventBase
{
    public required string TargetTwitchUserId { get; init; }
    public required string TargetDisplayName { get; init; }   // [PII-scrub]
    public required bool IsMature { get; init; }              // Twitch raid response flag
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }              // "dashboard" | "api" | "pipeline"
}

/// <summary>The bot canceled a pending outbound raid (Helix DELETE /raids).</summary>
public sealed record RaidCanceledEvent : DomainEventBase
{
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}

/// <summary>The bot started a commercial / snoozed the next ad (Helix POST /channels/commercial |
/// POST /channels/ads/schedule/snooze).</summary>
public sealed record CommercialStartedEvent : DomainEventBase
{
    public required string Action { get; init; }             // "commercial_started" | "ad_snoozed"
    public int? LengthSeconds { get; init; }                  // set for commercial_started
    public int? RetryAfterSeconds { get; init; }             // Twitch cooldown echoed back, when present
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}

/// <summary>A stream-schedule segment was created/updated/deleted, or vacation toggled (Helix /schedule/*).
/// DISTINCT from any read-side schedule mirror — schedule is Helix read-through (§9.4), so this is purely the
/// audit/activity-feed signal for the write the streamer made.</summary>
public sealed record ScheduleSegmentChangedEvent : DomainEventBase
{
    public required string Action { get; init; }             // "segment_created" | "segment_updated" | "segment_deleted" | "vacation_set" | "vacation_cleared"
    public string? TwitchSegmentId { get; init; }            // null for vacation_* actions
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}

/// <summary>A stream marker was created (Helix POST /streams/markers).</summary>
public sealed record StreamMarkerCreatedEvent : DomainEventBase
{
    public required string TwitchMarkerId { get; init; }
    public required int PositionSeconds { get; init; }       // offset into the live stream
    public string? Description { get; init; }
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}

/// <summary>A clip was created (Helix POST /clips). Returns the edit URL; the clip is async-processed by Twitch.
/// </summary>
public sealed record ClipCreatedEvent : DomainEventBase
{
    public required string TwitchClipId { get; init; }
    public required string EditUrl { get; init; }
    public Guid? ActorUserId { get; init; }
    public required string Source { get; init; }
}
```

---

## 3. Service layer — as built: none (the controller calls the Helix sub-clients)

There is no `NomNomzBot.Application/Contracts/LiveOps/` folder and no `IPollService`, `IPredictionService`, `IRaidService`, `IAdScheduleService`, `IStreamScheduleService`, `IStreamMarkerService`, `IClipService` or `ILiveOpsReconciler`. The single `LiveOpsController` (§5) injects the Helix category sub-clients and `IChannelService` and calls Helix directly:

| Injected | Used for |
|---|---|
| `ITwitchPollsApi` | list, create, end a poll |
| `ITwitchPredictionsApi` | list, create, end (lock / resolve / cancel) a prediction |
| `ITwitchRaidsApi` | start, cancel a raid |
| `ITwitchAdsApi` | ad schedule, start a commercial, snooze the next ad |
| `ITwitchClipsApi` | create a clip |
| `ITwitchScheduleApi` | schedule read, iCalendar, segment create/update/delete, vacation settings |
| `ITwitchStreamsApi` | create a stream marker |
| `IChannelService` | authorize the public iCalendar subscribe feed (per-channel `OverlayToken`) |

Consequences of "no service layer" (decided as built, not deferred):

- **Helix is the only store.** There is no local active-poll / active-prediction row, so the controller never persists; a poll or prediction started in the Twitch UI is visible the same as one started here.
- **Errors are Twitch's.** A failed Helix call returns through `TwitchResultResponse` carrying the Twitch error code and message; the live-ops error codes of the earlier draft (`NO_ACTIVE_POLL`, `POLL_ALREADY_ACTIVE`, `NOT_LIVE`, `TWITCH_COOLDOWN`, …) do not exist. Request validation beyond a parsable channel id is Twitch's.
- **No `actorUserId` / `source` audit trail** and no journaled write-side event: a live-ops write is recorded only by Helix and by the request log.
- **Scopes are progressive** and are checked at the Helix transport/sub-client layer (§8.2, decision 9.7).

If a service layer, the F.12/F.13 mirror, or the write-side events are ever built, they are new work items against §1, §2 and §4 above, not a description of current behavior.

---

## 4. DTOs / contracts

> **NOT BUILT as a contracts folder.** There is no `NomNomzBot.Application/Contracts/LiveOps/`. As built, request bodies are the nested `record`s on `LiveOpsController` (listed in §5) plus `CreateScheduleSegmentRequest` / `UpdateScheduleSegmentRequest` from `NomNomzBot.Application.Contracts.Twitch`; responses are the Helix client records (`TwitchPoll`, `TwitchPrediction`, `TwitchRaid`, `TwitchCommercial`, `TwitchAdSchedule`, `TwitchAdSnooze`, `TwitchClipStub`, `TwitchSchedule`, `TwitchStreamMarker`). The records below are the deferred service-layer design.

`public sealed record`, in `NomNomzBot.Application/Contracts/LiveOps/`, serialized **Newtonsoft.Json**, PascalCase.

### Requests

```csharp
namespace NomNomzBot.Application.Contracts.LiveOps;

public sealed record StartPollRequest(
    string Title, IReadOnlyList<string> Choices, int DurationSeconds,
    bool ChannelPointsVotingEnabled = false, int? ChannelPointsPerVote = null);
// Validation: 1<=Title<=60; 2..5 choices, each 1..25 chars; 15<=DurationSeconds<=1800;
// ChannelPointsPerVote 1..1000000 required when ChannelPointsVotingEnabled.

public sealed record EndPollRequest(bool ShowResult = true);  // true=TERMINATED (visible) | false=ARCHIVED (hidden)

public sealed record StartPredictionRequest(
    string Title, IReadOnlyList<PredictionOutcomeInput> Outcomes, int PredictionWindowSeconds);
// Validation: 1<=Title<=45; 2..10 outcomes, each Title 1..25; 30<=PredictionWindowSeconds<=1800.
public sealed record PredictionOutcomeInput(string Title);

public sealed record StartRaidRequest(string TargetLogin);   // resolved to to_broadcaster_id via Helix

public sealed record CreateScheduleSegmentRequest(
    DateTime StartTime, string Timezone, bool IsRecurring, int DurationMinutes,
    string? CategoryId = null, string? Title = null);

public sealed record UpdateScheduleSegmentRequest(
    DateTime? StartTime = null, string? Timezone = null, int? DurationMinutes = null,
    string? CategoryId = null, string? Title = null, bool? IsCanceled = null);

public sealed record SetVacationRequest(bool Enabled, DateTime? StartTime = null, DateTime? EndTime = null, string? Timezone = null);
// Enabled=false clears vacation; when true, StartTime/EndTime/Timezone required.

public sealed record ScheduleQuery(DateTime? StartTime = null, string? Id = null, int First = 20);
```

### Responses

```csharp
public sealed record PollDto(
    Guid Id, string TwitchPollId, string Title, IReadOnlyList<PollChoiceDto> Choices,
    int DurationSeconds, bool ChannelPointsVotingEnabled, int? ChannelPointsPerVote,
    string Status, DateTime StartedAt, DateTime EndsAt, DateTime? EndedAt, string? WinningChoiceTitle);
public sealed record PollChoiceDto(string Title, string? TwitchChoiceId, int Votes);

public sealed record PredictionDto(
    Guid Id, string TwitchPredictionId, string Title, IReadOnlyList<PredictionOutcomeDto> Outcomes,
    int PredictionWindowSeconds, string Status, string? WinningOutcomeId,
    DateTime StartedAt, DateTime LocksAt, DateTime? LockedAt, DateTime? EndedAt);
public sealed record PredictionOutcomeDto(string Title, string? TwitchOutcomeId, string? Color, long ChannelPoints, int Users);

public sealed record RaidDto(string TargetTwitchUserId, string TargetDisplayName, bool IsMature, DateTime CreatedAt);

public sealed record CommercialResultDto(int LengthSeconds, string Message, int? RetryAfterSeconds);

public sealed record AdScheduleDto(
    DateTime? NextAdAt, int LengthSeconds, DateTime? LastAdAt, int PrerollFreeTimeSeconds,
    int SnoozeCount, DateTime? SnoozeRefreshAt);

public sealed record StreamScheduleDto(
    string BroadcasterId, IReadOnlyList<ScheduleSegmentDto> Segments, VacationDto? Vacation);
public sealed record ScheduleSegmentDto(
    string TwitchSegmentId, DateTime StartTime, DateTime? EndTime, string? Title,
    string? CategoryId, string? CategoryName, bool IsRecurring, bool IsCanceled);
public sealed record VacationDto(DateTime StartTime, DateTime EndTime);

public sealed record StreamMarkerDto(string TwitchMarkerId, int PositionSeconds, string? Description, DateTime CreatedAt);

public sealed record ClipDto(string TwitchClipId, string EditUrl);
```

---

## 5. Controller endpoints

**One controller:** `LiveOpsController` in `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/channels/{channelId}/live-ops")]`, `[Authorize]`, `[Tags("LiveOps")]`, inherits `BaseController`. (An earlier draft split this into one controller per resource under `…/liveops/…`; that was never built.) Each action parses `{channelId}` with `Guid.TryParse` — an unparsable id is a `400` `Invalid channel id.` — and passes it to the Helix sub-client as the broadcaster id. Success returns `StatusResponseDto<T>` (creates return `201`); a Helix failure returns through `TwitchResultResponse` with the Twitch error.

**Role gate.** All routes are **management plane**. **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2** = the `[RequireAction("<key>")]` attribute → `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor (403 `FORBIDDEN` below it). Keys are `live-ops:<resource>:<verb>` — the hyphenated `live-ops` spelling — each seeded global in `ActionDefinitions` (`ActionDefinitionSeeder`, §5.1). Effective level = `MAX(community standing, management role, active permit grant)`.

### 5.1 Route table (as built)

Routes are relative to `/api/v1/channels/{channelId}/live-ops`. Request bodies are the nested `record`s on the controller.

| Verb | Route | Request | Response | Floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/polls` | — | `StatusResponseDto<IReadOnlyList<TwitchPoll>>` (first page, 10) | Moderator · `live-ops:polls:read` |
| POST | `/polls` | `CreatePollDto(Title, Choices, DurationSeconds, ChannelPointsVotingEnabled = false, ChannelPointsPerVote = 0)` | `StatusResponseDto<TwitchPoll>` (201) | Moderator · `live-ops:polls:write` |
| PATCH | `/polls/{pollId}/end` | `EndPollDto(Status)` — `TERMINATED` (end, stay visible) \| `ARCHIVED` (end, hide) | `StatusResponseDto<TwitchPoll>` | Moderator · `live-ops:polls:write` |
| GET | `/predictions` | — | `StatusResponseDto<IReadOnlyList<TwitchPrediction>>` (first page, 10) | Moderator · `live-ops:predictions:read` |
| POST | `/predictions` | `CreatePredictionDto(Title, Outcomes, PredictionWindowSeconds)` (`Outcomes` = list of titles) | `StatusResponseDto<TwitchPrediction>` (201) | Editor · `live-ops:predictions:write` |
| PATCH | `/predictions/{predictionId}/end` | `EndPredictionDto(Status, WinningOutcomeId?)` — `LOCKED` \| `RESOLVED` (needs `WinningOutcomeId`) \| `CANCELED` | `StatusResponseDto<TwitchPrediction>` | Editor · `live-ops:predictions:write` |
| POST | `/raids` | `StartRaidDto(TargetTwitchBroadcasterId)` (numeric id; a login is resolved only by the `start_raid` pipeline action, §6) | `StatusResponseDto<TwitchRaid>` (201) | Editor · `live-ops:raids:write` |
| DELETE | `/raids` | — | 204 | Editor · `live-ops:raids:write` |
| GET | `/raids/scoring-rules` | — | `StatusResponseDto<RaidScoringRules>` (this channel's own rules; `Neutral` when none were saved) | Moderator · `live-ops:raids:read` |
| PUT | `/raids/scoring-rules` | `RaidScoringRules` (the full set; a rule that breaks a limit is refused with `VALIDATION_FAILED` and nothing is stored) | `StatusResponseDto<RaidScoringRules>` | Editor · `live-ops:raids:write` |
| GET | `/ads/schedule` | — | `StatusResponseDto<TwitchAdSchedule>` | Moderator · `live-ops:ads:read` |
| POST | `/ads/commercial` | `StartCommercialDto(LengthSeconds)` (30/60/90/120/150/180) | `StatusResponseDto<TwitchCommercial>` | Editor · `live-ops:ads:write` |
| POST | `/ads/snooze` | — | `StatusResponseDto<TwitchAdSnooze>` | Editor · `live-ops:ads:write` |
| POST | `/clips` | — (created without delay) | `StatusResponseDto<TwitchClipStub>` (201) | Moderator · `live-ops:clips:write` |
| GET | `/schedule` | `?after=&pageSize=` (default page 100) | `StatusResponseDto<TwitchSchedule>` | Moderator · `live-ops:schedule:read` |
| GET | `/schedule/icalendar` | — | `text/calendar` (RFC 5545 snapshot) | Moderator · `live-ops:schedule:read` |
| GET | `/schedule/icalendar/subscribe` | `?token=` | `text/calendar` (public webcal feed) | **Anonymous** — authorized by the channel's `OverlayToken` query param, which must belong to the channel in the route |
| POST | `/schedule/segment` | `CreateScheduleSegmentRequest` | `StatusResponseDto<TwitchSchedule>` | Editor · `live-ops:schedule:write` |
| PATCH | `/schedule/segment/{segmentId}` | `UpdateScheduleSegmentRequest` | `StatusResponseDto<TwitchSchedule>` | Editor · `live-ops:schedule:write` |
| DELETE | `/schedule/segment/{segmentId}` | — | `StatusResponseDto<bool>` | Editor · `live-ops:schedule:write` |
| PUT | `/schedule/settings` | `UpdateScheduleSettingsDto(IsVacationEnabled?, VacationStartTime?, VacationEndTime?, Timezone?)` — the vacation toggle + window | `StatusResponseDto<bool>` | Editor · `live-ops:schedule:write` |
| POST | `/markers` | `CreateMarkerDto(Description?)` | `StatusResponseDto<TwitchStreamMarker>` (201) | Moderator · `live-ops:marker:create` |

Differences from the earlier per-resource draft: there is no `GET /polls/active`, `POST /polls/end`, `/predictions/active`, `/predictions/lock|resolve|cancel` (lock, resolve and cancel are all `PATCH /predictions/{id}/end` with a `Status`), no separate `/vacation` route (it is `PUT /schedule/settings`), and no `ScheduleQuery` type (the schedule read takes `?after=&pageSize=`).

> **False-friend disambiguation (load-bearing).** The existing `roles-permissions.md` key **`stream:schedule:write`**
> (Editor(30)/Low) gates the **internal metadata queue** owned by `stream-admin.md` — the
> `ScheduledStreamChanges` table that defers *title/game/tags* edits to a future instant. It has **nothing** to do
> with Twitch's `/schedule` broadcast calendar. This subsystem therefore uses a **new, distinct** key
> **`live-ops:schedule:write`** for the Helix stream-schedule segment/vacation writes. The two must not be merged:
> one defers internal channel metadata, the other publishes the public broadcast calendar.

### 5.2 `ActionDefinitions` seed (as built — `ActionDefinitionSeeder`, mirrored in `roles-permissions.md` §7.1)

`Plane = management`, seeded idempotently on the `ActionKey` unique index; `DefaultLevel = FloorLevel`; all are `Low` tier and grantable (`grant: true`). `FloorLevel` is the lowest a broadcaster may set via `ChannelActionOverride`.

| Action key | Floor | Used by |
|---|---|---|
| `live-ops:polls:read` | Moderator | `GET /polls` |
| `live-ops:polls:write` | Moderator (owner policy: moderators may run polls by default) | `POST /polls`, `PATCH /polls/{pollId}/end` |
| `live-ops:predictions:read` | Moderator | `GET /predictions` |
| `live-ops:predictions:write` | Editor | `POST /predictions`, `PATCH /predictions/{predictionId}/end` |
| `live-ops:raids:read` | Moderator | `GET /raids/scoring-rules` |
| `live-ops:raids:write` | Editor | `POST /raids`, `DELETE /raids`, `PUT /raids/scoring-rules` |
| `live-ops:ads:read` | Moderator | `GET /ads/schedule` |
| `live-ops:ads:write` | Editor | `POST /ads/commercial`, `POST /ads/snooze` |
| `live-ops:schedule:read` | Moderator | `GET /schedule`, `GET /schedule/icalendar` |
| `live-ops:schedule:write` | Editor | segment create/update/delete, `PUT /schedule/settings` |
| `live-ops:marker:create` | Moderator | `POST /markers` |
| `live-ops:clips:write` | Moderator | `POST /clips` |

The dashboard live-events hub maps its `liveops` event class to the read key `live-ops:polls:read` (`DashboardEventClasses`).

---

## 6. Pipeline actions

**Built: one action, `start_raid`.** `StartRaidAction` lives in `NomNomzBot.Infrastructure/Stream/PipelineActions/StartRaidAction.cs` (beside `ShoutoutAction` and `WaitUntilRaidFiresAction`, the Stream domain's pipeline actions) — **not** in a `LiveOpsActions.cs` file. It implements the single canonical `ICommandAction` (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`), whose real shape is:

```csharp
public interface ICommandAction
{
    string ActionType { get; }                              // "start_raid" (the discriminator; not `Type`)
    LocalizedText Category { get; }                         // a LocalizedText KEY — start_raid: "pipeline.category.stream"
    LocalizedText Description { get; }                      // a LocalizedText KEY, unique per action
    IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];   // typed step-form schema (number / TwitchUser picker / …)
    bool ResolvesOwnTemplates => false;                     // true = the action resolves its own templated fields
    Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action);
}
```

Parameters are read from the step's `ActionDefinition` (`action.GetString("target")`, `action.GetInt("delay_seconds")`); the tenant is `ctx.BroadcasterId`; results are `ActionResult.Failure(...)` / success. Actions are auto-registered by the `AddImplementationsOf<ICommandAction>` assembly scan (no wiring edit). Event triggers run with **broadcaster authority**, so the Gate-2 floor passes — the channel itself is the actor.

| Action class | `ActionType` | Parameters (`Fields`) | Behavior |
|---|---|---|---|
| `StartRaidAction` | `start_raid` | `target` (required, `TwitchUser` picker — a login **or numeric user id**; a leading `@` is tolerated; a `{variable}` reference such as `{args.1}` is resolved from `ctx.Variables`), `delay_seconds` (0-90, wait AFTER the raid has fired), `raid_window_seconds` (30-300, the tunable Twitch server-side auto-fire window; default 116) | Resolves a login to an id via `ITwitchUsersApi.GetUsersByLoginsAsync`; best-effort live check on the target (a **confirmed-offline** target fails the step, a failed check never blocks); calls `ITwitchRaidsApi.StartRaidAsync(ctx.BroadcasterId, targetId)` immediately (never delayed). Twitch `409 Conflict` (a raid already in flight) is **tolerated as success**. Missing `channel:manage:raids` scope → a re-grant failure message (the Helix client already raised `TwitchHelixReauthRequiredEvent`). On success publishes `RaidSentEvent` and records `raid.fires_at_utc_ticks` in `ctx.Variables` for the companion `wait_until_raid_fires` action, then honors `delay_seconds`. |

`wait_until_raid_fires` (`WaitUntilRaidFiresAction`) is the companion step that waits out the remainder of the raid window; it is part of the raid flow, not a live-ops write.

**Not built (deferred design):** `start_poll`, `start_prediction`, `start_commercial`, `create_marker`. They would call the `ITwitchPollsApi` / `ITwitchPredictionsApi` / `ITwitchAdsApi` / `ITwitchStreamsApi` sub-clients directly (there is no service layer, §3) and follow the same `ICommandAction` shape and progressive-scope handling as `start_raid`. Until then a poll, prediction, commercial or marker is dashboard/API-only.

Security: live-ops actions are **broadcast-effecting**. The engine's tainted-variable rule (`commands-pipelines.md` §4.4) applies — a `{{webhook.*}}`/attacker-authored token feeding a raid target is fail-closed by the engine before `ExecuteAsync` runs.

> No pipeline action is planned for prediction lock/resolve/cancel, schedule CRUD, ad snooze, or clip create — these are human-decision or out-of-band operations, not automation primitives (resolve needs a chosen winner; schedule is calendar editing). They remain dashboard/API only.

---

## 7. DI registration

**As built there is no live-ops-specific registration.** `LiveOpsController` is discovered as an ordinary MVC controller and constructor-injects services that already exist:

- the Helix category sub-clients `ITwitchPollsApi`, `ITwitchPredictionsApi`, `ITwitchRaidsApi`, `ITwitchAdsApi`, `ITwitchClipsApi`, `ITwitchScheduleApi`, `ITwitchStreamsApi` — registered by the Twitch integration (`twitch-helix.md`);
- `IChannelService` — registered by the `I<X>Service` convention scan.

`StartRaidAction` (§6) is picked up by the existing `services.AddImplementationsOf<ICommandAction>(...)` scan in `NomNomzBot.Infrastructure/DependencyInjection.cs`; nothing is added by hand.

**Not registered (not built):** `IPollService`, `IPredictionService`, `IRaidService`, `IAdScheduleService`, `IStreamScheduleService`, `IStreamMarkerService`, `IClipService`, `ILiveOpsReconciler`, `ActivePollRepository`, `ActivePredictionRepository`, the `start_poll` / `start_prediction` / `start_commercial` / `create_marker` actions, and the `DbSet<ActivePoll>` / `DbSet<ActivePrediction>` on `IApplicationDbContext`. No `Poll*`/`Prediction*` → reconciler wiring exists.

---

## 8. Dependencies & cross-spec reconciliation

### 8.1 Consumed interfaces

| Need | Interface (owner) | Use here |
|---|---|---|
| Helix mutations (polls/predictions/raids/ads/schedule/markers/clips) | `ITwitchHelixClient` sub-clients (`twitch-helix.md`) — `Polls`/`Predictions`/`Raids`/`Ads`/`Schedule`/`Streams`/`Clips` | every `LiveOpsController` action (**shipped** — §8.2 maps each call) |
| Target user resolution (raid login→id) | `ITwitchUsersApi.GetUsersByLoginsAsync` (`twitch-helix.md`, **exists**) | the `start_raid` pipeline action (the controller route takes the numeric id directly) |
| Read-side ingest events to reconcile against | `PollBeganEvent`/`PollEndedEvent`/`PredictionBeganEvent`/`PredictionLockedEvent`/`PredictionEndedEvent` + `INotificationDispatcher` (`twitch-eventsub.md` §2/§3.4, **exist**) | *(not consumed — `ILiveOpsReconciler` is not built)* |
| Per-action authz gate | `IActionAuthorizationService` (`roles-permissions.md`) | every write controller route |
| Progressive scope grant | `IScopeGrantService` (`identity-auth.md`) | feature-enable scope requests |
| Journaling / bus | `IEventJournal`/`IEventBus` (`event-store.md`) | `start_raid` publishes `RaidSentEvent` (§2); the §2 write-side events are not built |
| Pipeline engine | `ICommandAction`/`PipelineExecutionContext` (`commands-pipelines.md` §3.13/§4.4) | §6 actions |
| Clock | `TimeProvider` | `EndsAt`/`LocksAt` computation (deferred mirror design only) |

No **new** third-party dependency. App JSON for the `[VC:JSON]` mirror columns uses **Newtonsoft.Json** via
hand-rolled converters (already in the stack).

### 8.2 `twitch-helix.md` sub-client methods consumed (shipped — mapping table)

Every live-ops mutation this spec codes against is **shipped** on the granular `twitch-helix.md` category
sub-clients (there is no `ITwitchLiveOpsApi` — the coarse bucket was deliberately split into its constituent
category clients, `twitch-helix.md` §3.4a). Each maps to a Helix endpoint + scope:

| Method (sub-client) | Helix endpoint | Scope |
|---|---|---|
| `Polls.CreatePollAsync` | `POST /polls` | `channel:manage:polls` |
| `Polls.EndPollAsync` | `PATCH /polls` | `channel:manage:polls` |
| `Predictions.CreatePredictionAsync` | `POST /predictions` | `channel:manage:predictions` |
| `Predictions.EndPredictionAsync` (lock/resolve/cancel) | `PATCH /predictions` | `channel:manage:predictions` |
| `Raids.StartRaidAsync` | `POST /raids` | `channel:manage:raids` |
| `Raids.CancelRaidAsync` | `DELETE /raids` | `channel:manage:raids` |
| `Ads.StartCommercialAsync` | `POST /channels/commercial` | `channel:edit:commercial` |
| `Ads.SnoozeNextAdAsync` | `POST /channels/ads/schedule/snooze` | `channel:manage:ads` |
| `Ads.GetAdScheduleAsync` | `GET /channels/ads` | `channel:read:ads` |
| `Polls.GetPollsAsync` / `Predictions.GetPredictionsAsync` | `GET /polls` / `GET /predictions` | `channel:read:polls` / `channel:read:predictions` |
| `Schedule.GetScheduleAsync` | `GET /schedule` | (read) |
| `Schedule.GetICalendarAsync` | `GET /schedule/icalendar` | (read; served as text/calendar) |
| `Schedule.CreateSegmentAsync` | `POST /schedule/segment` | `channel:manage:schedule` |
| `Schedule.UpdateSegmentAsync` | `PATCH /schedule/segment` | `channel:manage:schedule` |
| `Schedule.DeleteSegmentAsync` | `DELETE /schedule/segment` | `channel:manage:schedule` |
| `Schedule.UpdateScheduleSettingsAsync` (vacation) | `PATCH /schedule/settings` | `channel:manage:schedule` |
| `Streams.CreateStreamMarkerAsync` | `POST /streams/markers` | `channel:manage:broadcast` |
| `Clips.CreateClipAsync` | `POST /clips` | `clips:edit` |

> The request/response records for these endpoints are the **hand-written** per-category records in
> `NomNomzBot.Application/Contracts/Twitch/Dtos/` (`twitch-helix.md` §4 — no codegen); listed here only so
> the consumed surface is unambiguous.

### 8.3 Other cross-spec references to reconcile

- **`roles-permissions.md` §7.1** — **done:** the 11 seeded `live-ops:*` `ActionDefinitions` rows in §5.1 are in that table
  (spelled `live-ops:*`, floors from `ActionDefinitionSeeder`), **including `live-ops:schedule:write`** (distinct from
  `stream:schedule:write` — do not merge).
- **`twitch-eventsub.md` §2** — moot until the reconciler is built: `IPredictionLifecycleEvent` (deferred §3 design): confirm whether
  `PredictionBeganEvent`/`PredictionLockedEvent`/`PredictionEndedEvent` already share a common base/marker; if not,
  the reconciler uses three explicit overloads instead of the marker interface (no change required in
  `twitch-eventsub.md` either way — this is a local convenience).
- **Locked schema (Domain F)** — **F.12 `ActivePolls`** and **F.13 `ActivePredictions`** are NOT BUILT (no entity, no
  migration); they return only if the deferred mirror (§1) is built.
- **`identity-auth.md`** — register the six progressive Twitch scopes (`channel:manage:polls`,
  `channel:manage:predictions`, `channel:manage:raids`, `channel:edit:commercial`+`channel:manage:ads`+
  `channel:read:ads`, `channel:manage:schedule`, `clips:edit`; `channel:manage:broadcast` is already in the base
  streamer grant per `CLAUDE.md`) in the progressive-scope catalog, requested on feature-enable.

---

## 9. Decisions (resolved)

> Decisions 1-3 describe the deferred mirror/event design and are **not built**; decisions 4-7 hold as built (with the `live-ops:*` key spelling and the seeded floors in 5 and 6).

1. **Stateful only for polls/predictions; everything else is stateless.** Polls and predictions have a *live,
   user-visible duration* the dashboard must render the instant the create returns (before EventSub), so they get a
   thin F.12/F.13 mirror. Raids, ads, markers, and clips are point-in-time fire-and-forget mutations with no
   meaningful "active" window the bot must hold — no table, the outcome rides only in the §2 event + journal.

2. **The mirror is NOT the source of truth for tallies.** Twitch owns vote/point counts; they arrive on EventSub
   and are journaled by `twitch-eventsub.md`. `ILiveOpsReconciler` folds those onto F.12/F.13 so the mirror
   converges, but the bot never computes results itself. A poll/prediction started outside the bot (Twitch UI) is
   picked up by the reconciler as a stub at `Poll*Began`, so the dashboard still shows it.

3. **Write-side events are DISTINCT from the ingested read-side events.** `PollManagedEvent` ≠ `PollBeganEvent`;
   `RaidStartedEvent` (outbound, this subsystem) ≠ `RaidEvent` (inbound raid, `twitch-eventsub.md`). The write-side
   events carry the **management action + actor + source**; the read-side events carry **Twitch-originated state +
   tallies**. They serve different consumers (activity feed/audit vs. live overlay/projection) and must not be
   collapsed.

4. **Stream schedule is Helix read-through — no local table.** The broadcast calendar lives on Twitch; the bot is a
   thin CRUD proxy (`IStreamScheduleService` calls Helix directly and returns the live result). Caching the
   calendar locally would add a second source of truth with no benefit — schedule edits are infrequent and the
   dashboard reads on demand. This is the deliberate asymmetry vs. polls/predictions (which need a pre-EventSub
   mirror; the schedule has no such latency-visible window).

5. **`live-ops:schedule:write` is a new key, not the existing `stream:schedule:write`.** The existing key gates
   `stream-admin.md`'s internal *title/game/tags* deferral queue (`ScheduledStreamChanges`); this one gates Twitch's
   public `/schedule` calendar. Same FloorLevel/Tier, different meaning — kept separate so a channel that delegates
   metadata-deferral does not inadvertently delegate calendar publishing (and vice-versa).

6. **Floors come from the seed (`ActionDefinitionSeeder`), spelled `live-ops:*`.** Reads (`polls:read`,
   `predictions:read`, `ads:read`, `schedule:read`) floor at Moderator. Capture and run-the-poll actions —
   `marker:create`, `clips:write` and, by an owner policy (moderators may run polls by default, a
   broadcaster-delegated action on the broadcaster's token), `polls:write` — floor at Moderator. The remaining
   broadcast operations — `predictions:write`, `raids:write`, `ads:write`, `schedule:write` — floor at Editor.
   All eleven are `Low` tier and grantable. Broadcasters may raise any floor via `ChannelActionOverride`, never
   lower it below the seeded `FloorLevel`. (The earlier draft floored polls at Editor and used `liveops:*` keys
   such as `poll:manage`, `raid:start`, `ads:run`; those are superseded.)

7. **All Twitch scopes are progressive.** None is requested at login; each is requested the first time its feature
   is used (the create/start call, or feature-enable in the dashboard). Absent the scope, the management endpoint
   returns `FEATURE_DISABLED` with a re-auth prompt; the pipeline action returns `Fail("feature_disabled")` without
   killing the run. (As built: the Helix sub-client's scope pre-check raises `TwitchHelixReauthRequiredEvent` and returns
   `TwitchErrorCodes.MissingScope`; the controller surfaces it via `TwitchResultResponse`, and `start_raid` maps it to a
   re-grant message.)

---

<!-- merged-from: design/spec/analytics.md | last change 2026-11-29 -->

# Analytics — Interface Specification

Implementable spec for the **analytics** subsystem: the per-viewer and per-channel read models that fold
journaled domain events into queryable aggregates — viewer profiles, watch sessions/streaks, daily rollups —
plus the read API the dashboard consumes and the SaaS-only cross-channel platform stats. Code from this
directly.

Source of truth: locked schema `2026-06-16-database-schema.md` Domain **M** (Analytics: M.1 ViewerProfiles,
M.2 WatchSessions, M.3 WatchStreaks, M.4 MessageActivityDaily, M.5 CommandUsage, M.7 ViewerEngagementDaily,
M.8 ChannelAnalyticsDaily; M.6 removed). Projection contract: `event-store.md` §3.3 (`IProjection` /
`IProjectionRunner`). Library choices: `2026-06-16-stack-and-dependencies.md`. Conforms to the resolved
cross-cutting decisions in `2026-06-16-decisions-resolved.md`. Closes gap **M2** (`_GAP-AUDIT.md`).

**Scope correction (from grounding).** The audit (`_GAP-AUDIT.md` M2) over-assigned this subsystem.
Analytics does **not** own: the moderation projections **J.4 `UserModerationHistory` / J.5 `UserTrustScore`**
or the **`HeatScore`/`TrustScore`** formula (owned by `moderation.md` via `IModerationProjectionService` +
the canonical `TrustScoreCalculator`); **N.5 `UsageRecord`** tier-usage metering (owned by
`monetization-billing.md`'s `IUsageMeteringService`); **L.1–L.3** leaderboards (owned by `economy.md`).
Analytics is exactly the **Domain M** read models + a read API over them.

## Binding conventions (every signature below obeys these)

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

## 1. Entities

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

### 1.1 Watch-session presence (the one modeling decision)

Twitch exposes no reliable per-viewer presence stream, so a watch session is **derived**, not received:
`WatchSessionProjection` opens a session for a viewer on their **first activity event** (chat / command /
redemption) inside a live window (between `stream.online` and `stream.offline`) and extends `EndedAt` on each
subsequent activity; `stream.offline` closes all open sessions for the channel. `PresenceConfirmed = true`
once the viewer has ≥ 2 activity events spaced ≥ 60 s apart in the window (the anti-AFK basis economy's
watch-time earning consumes). `DurationSeconds` = `EndedAt − StartedAt`. This makes watch-time a function of
**demonstrated** presence (chat/interaction), never a lurker heuristic — deterministic and replay-stable.

### 1.2 Daily rollup bucketing

Daily tables (M.4, M.7, M.8) bucket by `ActivityDate` = the **channel-local** calendar date of the event's
`OccurredAt` (the broadcaster's timezone from `Channels`, falling back to UTC). Each projection upserts the
`(BroadcasterId, [ViewerUserId,] ActivityDate)` row, incrementing counters — idempotent on replay because the
journal is replayed in order and each event carries a stable `EventId` the projection dedupes against the
checkpoint (`event-store.md` §3.3: re-apply is an upsert, never a blind `+1`).

---

## 2. Domain events

**None.** Analytics is a pure read-side projector: it consumes the existing event catalogue and emits **no new
domain events** (consistent with `event-store.md` §2 — "the store does not invent per-action events"). Live
dashboard updates are pushed by the projections through `DashboardHub` (SignalR) as a side effect, not as
journaled events. Projection lifecycle (rebuild/lag/fault) is surfaced by the event-store's existing
`ReplayStatusChangedEvent` + `IProjectionRunner` checkpoints, not re-invented here.

---

## 3. Service interfaces

All interfaces in `NomNomzBot.Application/Contracts/Analytics/`; implementations in
`NomNomzBot.Infrastructure/Analytics/` (projections) and `NomNomzBot.Infrastructure/Services/Analytics/`
(read services). Every fallible op returns `Result`/`Result<T>`.

### 3.1 Projections (each implements `event-store.md` §3.3 `IProjection`)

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

### 3.2 `IViewerAnalyticsService` — per-viewer read + opt-out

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

### 3.3 `IChannelAnalyticsService` — per-channel read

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

### 3.4 `IPlatformAnalyticsService` — SaaS-only cross-channel stats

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

## 4. DTOs / contracts

`NomNomzBot.Application/Contracts/Analytics/`, serialized **Newtonsoft.Json**.

### Responses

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

### Requests / queries

- `ViewerProfileQuery` — `string? Search` (display-name prefix), `ViewerProfileSort Sort`
  (`watch|messages|commands|redemptions|last_seen`), `bool? FollowersOnly, SubscribersOnly`.
- `TopViewerMetric` enum — `watch_seconds | messages | commands | redemptions | currency_earned`.
- `DateOnly from/to` range params (validated `from ≤ to`, span ≤ 366 days → `VALIDATION_FAILED`).

---

## 5. Controller endpoints

New `AnalyticsController` (channel-scoped) + `PlatformAnalyticsController` (platform) under
`NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, inherit `BaseController`, `[Authorize]`. Channel
`{channelId}` → `Guid broadcasterId` via tenant middleware + `IChannelAccessService`.

**Role gate** (schema B.3 `ActionDefinitions`). Channel keys are **management** plane (read-only dashboard
data — `Moderator` floor); the platform endpoint is **Plane-C** (`[Authorize(Policy="platform:analytics:read")]`,
the policy name IS the IAM permission key). Self-or-Gate-2: a viewer may read **their own** profile/streak/
engagement without a management role (the `{viewerUserId}` equals the caller's user id); otherwise the
management floor applies. Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync`.

### AnalyticsController — `api/v{version}/channels/{channelId}/analytics`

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

### PlatformAnalyticsController — `api/v{version}/platform/analytics`

| Verb | Route | Request | Response | Plane / key |
|---|---|---|---|---|
| GET | `/stats` | `?from&to` | `StatusResponseDto<PlatformAnalyticsDto>` | Plane-C · `platform:analytics:read` (SaaS only; the service self-gates — self-host → `FEATURE_DISABLED`) |

---

## 6. GDPR / anonymization touchpoint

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

## 7. DI registration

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

## 8. Dependencies (from the stack doc)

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

## 9. Decisions (resolved)

1. **Analytics owns Domain M only** (M.1, M.2, M.3, M.4, M.7, M.8 as projections). J.4/J.5 + Heat/Trust stay
   with `moderation.md`; N.5 usage stays with `monetization-billing.md`; L.* leaderboards stay with
   `economy.md`. The `_GAP-AUDIT` M2 over-assignment is corrected here.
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

---
