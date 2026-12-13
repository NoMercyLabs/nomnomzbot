# Admin + authoring audit — 2026-09-26

Owner ask: the ADMIN side and the AUTHORING side always get too little attention. This audit checks
(1) writing the bot's own behavior (code scripts, widgets, pipelines) and the help a user gets while
doing it, and (2) platform-admin control over every user-facing feature, globally. Builds on
`usability-inventory-2026-09-24-findings-ledger.md` (L5, L9, L10, L17).

**Headline:** both areas are in better shape than the framing implied. The code/widget editor is a real
Monaco instance with live TS diagnostics and generated types. Feature flags and the platform-content
plane have a complete global layer + admin API + admin UI + publish-with-blast-radius chain. The real
gaps are narrow and listed below.

## Authoring, what exists

- Editor: real Monaco (`server/src/NomNomzBot.Api/Assets/editor/editor.js:45-47` loads `monaco-editor@0.52.2`), inlay and parameter hints, bracket-pair colorization, sticky scroll, quick suggestions (`:397-428`), the real TypeScript language service (`:372-395`), a real `file:///` model per project file so cross-file imports resolve (`:164-178`), command palette, fuzzy file-open, problems panel with click-to-jump, cross-file search, 8 themes. The dashboard mounts this page.
- Types cannot drift: `SdkController.cs:43-53` (`GET /sdk/types.d.ts`) is generated live by `SdkTypeEmitter.EmitTypeScript` via reflection over the running server's event types, then fed to Monaco as an extra lib (`editor.js:393`). Widgets and scripts share the editor; the `sdkTypes` context differs (`"widget"` = Public tier, `"script"` = Broadcaster tier, `SdkController.cs:26-27`); widgets also get a fire-bar/live-preview panel.
- Sample payloads are real: `EventSamplePayloads.cs:42-52` copies each external-event fixture verbatim from its translator test; internal events fall back to reflecting the real C# type (`ReflectionSampleGenerator.cs:19-28`).

## Authoring, open

- **No published npm SDK package.** Types are reachable only from a running server (`/api/v1/sdk/types.d.ts`). Publish a versioned `@nomnomzbot/sdk-types` from the `SdkTypeEmitter` output in CI (never hand-copied); keep the live endpoint unchanged. Done-when: `npm view @nomnomzbot/sdk-types` shows the version of the deployed server. (git grep `sdk-types` in tools/, .github, package.json: no hit, 2026-12-13.)
- **`GET /sdk/event-catalog` (`SdkController.cs:59`, per-event JSON Schema) has no caller in the editor.** Add a browsable events panel to `Assets/editor/index.html` / `editor.js`: wire name, tier, schema per event for the current context, and an "insert `nnz.on(...)` stub" action. (git grep `event-catalog` in the editor assets and dashboard views: only the Webhooks view.)
- **No snippets, starter templates or plain-language error wrapper.** Guidance is SDK autocomplete plus a problems panel; errors are raw TS or compile strings.
- **Pipelines are the weak authoring surface** (see ledger L5): backend-declared field kinds dropped, `ResourceId` fields without a resource type are free text for OBS/VTS/game/Discord, and typed values travel as untyped strings.

## Platform admin, what exists

- `PlatformContentController` lets an admin author platform-owned content centrally, with a publish-preview then confirm flow that shows a counted blast radius. Kinds (`PlatformContentKinds`): `command`, `widget`, `pipeline`, `code_script`, `event_response`, `timer`, `reward`, `pick_list`.
- Platform content is not `ITenantScoped` (`PlatformContentDefinition.cs`). A tenant row is a copy with a nullable provenance pointer (`PlatformSourceVersion`), never a live FK. Publish updates every untouched copy. A copy whose live hash no longer matches the hash recorded at install or last sync counts as skipped, unless the admin publishes in Force mode (needs `ContentPublishForce` and a publish note).
- `WidgetGalleryController` is the platform-wide widget marketplace, gated on the IAM permission `gallery:review` (`WidgetGalleryController.cs:22-24`).
- Feature flags: global `FeatureFlag` + ramp, `FeatureFlagOverride` per tenant, `FeatureFlagAdminController.cs:32` (IAM-gated), and an admin UI. Compliance (GDPR) erasure console exists in the dashboard (`dashboard/src/views/dashboard/admin/AdminDataRequestsView.vue`).

## Platform admin, open (2026-12-13)

- **Four seed-only families with no runtime admin path** (changing them needs a code change and a deploy; the gap is absence, not a misleading UI):
  - Event-response defaults: `EventResponsePresetCatalog.cs:29` is a static C# class. Highest value of the four. Make the catalogue DB-seeded and admin-editable with new channels seeded from it, following the `FeatureFlag`/`FeatureFlagOverride` shape (global row + optional per-tenant override). Spec it as its own slice first: it changes seed architecture.
  - `ActionDefinition` (permission defaults): a DB table written only by `ActionDefinitionSeeder.cs:36-89`; no admin controller references it (git grep in `Controllers`: no hit). Cheapest to close: add an admin controller + UI, no schema change.
  - TTS voices: `TtsVoice` is seed/sync-populated (`TtsVoiceSeeder.cs:24`, `TtsVoiceCatalogSync.cs`); no admin edit path.
  - Builtins (`BuiltinResponseComposer`, `BuiltinCommandCatalog`): code-only by design.
- The pipeline action-type catalogue is code by documented convention (a new `ICommandAction` class, found by DI scan). That is a design choice, not a slice. Inferred, not read at the DI registration.
- **Announcements to tenants:** no admin controller or UI. Only one grep pattern was tried; try "broadcast"/"banner"/"message-tenants" before calling it confirmed-absent.
- **OBS / VTS admin presets:** `ObsController` / `VtsController` are channel-scoped (inferred from sibling convention, not read line by line); no platform preset layer.
- **Automation / IPC keys admin tab:** the key-issuing APIs exist (`AutomationTokensController`, `AutomationPairingController`, `IpcDevModeController`); no admin view is confirmed.
- **Sound-clip platform asset store:** `SoundClipsController` is per-channel; no platform clip library.
- **Channel-point reward presets:** `RewardsController.cs` has per-channel CRUD to copy from. Add an admin-authored, channel-installable preset (new content kind, or a lighter parallel table). Done-when: an admin publishes a reward preset and a streamer installs it.
- Per-tenant feature-flag override needs a confirm step and a list of existing overrides per flag (ledger L10b).
- Billing tier / spam-defense save-to-read-back round trip was not traced hop by hop.
