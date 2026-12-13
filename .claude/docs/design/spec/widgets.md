# Spec: widgets, overlays and games

> Merged on 2026-12-13 from 5 files. Widgets, overlays, drop game, live games and raid recap specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/widgets-overlays.md` (2026-10-18)
- `design/spec/drop-game.md` (2026-11-28)
- `design/spec/live-games.md` (2026-11-26)
- `design/spec/raid-recap.md` (2026-12-09)
- `design/2026-06-16-widgets.md` (2026-09-30)

<!-- merged-from: design/spec/widgets-overlays.md | last change 2026-10-18 -->

# Interface Specification — Widgets & Overlays Subsystem

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (§P.6–P.9, §A.2 `Channels.OverlayToken`); design `2026-06-16-widgets.md`; stack `2026-06-16-stack-and-dependencies.md`; defaults `2026-06-16-decisions-resolved.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **As-built file map** (paths relative to `server/src/`). The subsystem is built; this is where it lives.
> - **Domain** `NomNomzBot.Domain/Widgets/` — `Entities/` (`Widget`, `WidgetVersion`, `WidgetGalleryItem`, `WidgetGallerySubmissionEvent`); `Events/` (`WidgetConnectedEvent`, `WidgetDisconnectedEvent`, `WidgetLifecycleEvents` = build / settings / gallery-status events, `OverlayContentRetractedEvent`).
> - **Application** `NomNomzBot.Application/Widgets/` — `Services/` (`IWidgetService`, `IWidgetBuildService`, `IWidgetGalleryService`, `IWidgetEventNotifier`, `IOverlayRetractionNotifier`, `IOverlayPresenceRegistry`, `IRenderedAlertReplayer`, `IVueSfcCompiler`, `IWidgetDependencyAllowlist`, `IWidgetSettingsSchemaProvider`); `Dtos/` (`WidgetDtos`, `WidgetGalleryDtos`, `WidgetSettingsSchemaDtos`). `IWidgetService` takes `string` broadcaster/widget ids and parses them to `Guid` inside; the §3.1 listing keeps the `Guid` contract shape.
> - **Infrastructure** `NomNomzBot.Infrastructure/Widgets/` — `WidgetService`, `WidgetGalleryService`, `WidgetTemplateCatalogue`; `Persistence/` (EF configurations + `WidgetRepository`); `Bundling/` (`EsbuildWidgetBuildService`, `JintVueSfcCompiler`, `WidgetDependencyAllowlist`, `ProcessRunner`); `EventHandlers/` (`OverlayModerationRetractionHandler`, goal / supporter / voice-trigger widget handlers, `SystemWidgetSeedOnOnboardingHandler`); `PipelineActions/WidgetEventAction`; `Pipeline/WidgetOptionProvider`. Also `Content/Widgets/` (`FirstPartyWidgetCatalogue`, `FirstPartyWidgetCatalogueSeeder`, `WidgetSettingsSchemaProvider`) and `Overlays/` (`OverlayEventFeedHook`, `OverlayEventFilter`).
> - **Api** `NomNomzBot.Api/` — `Controllers/V1/` (`WidgetsController`, `WidgetGalleryController`, `WidgetTestEventController`, `OverlayController`); `Controllers/` (`OverlayHostController` = the `GET /overlay` browser-source page, `OverlaySdkController` = `/overlay/sdk.js`, `OverlayVueRuntimeController` = `/overlay/vue.js`, `OverlayTicketController` = `POST /overlay/ticket`); `Hubs/` (`OverlayHub`, `WidgetNotifier` + the `*NotifierAdapter` classes, `Clients/IOverlayClient`, `Dtos/HubResponseDtos`, `Overlay/` = ticket service, presence registry, connection throttle, `Broadcasters/` = widget alert and build-lifecycle handlers).
> - EF: `[VC:JSON]` Newtonsoft converters, no `HasColumnType("jsonb")` (re-verified against `WidgetConfiguration.cs` 2026-08-22); UUIDv7 ids.

---

## 1. Entities

All owned by this subsystem; **defined in the locked schema — referenced here, not redefined.** Conventions (PK `Guid`/UUIDv7, `BaseEntity` timestamps, soft-delete filter, `[VC:JSON]`/`[VC:enum]` converters, `BroadcasterId Guid` tenant scope) per schema §1.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`Widget`** | §P.6 `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(255)`; `Description string(500)?`; `Framework string(20)` [VC:enum] (`vue`\|`react`\|`svelte`\|`vanilla`); `Source string(20)` [VC:enum] (`first_party`\|`verified_gallery`\|`custom`); `GalleryItemId Guid?` FK→`WidgetGalleryItem.Id` Index; `ActiveVersionId Guid?` FK→`WidgetVersion.Id` Index; `EventSubscriptions text?` **[VC:JSON]** `List<string>`; `Settings text?` **[VC:JSON]** `Dictionary<string,object?>`; `IsEnabled bool`; `LastRuntimeError text?` (audit B5); `LastRanAt timestamp?` (audit B5); `ConfigSchemaVersion int` (default 1); `InstalledSourceRevision int?` (the gallery item's `SourceRevision` this widget was last built from); `CatalogueVersionNumber int?` (the last `WidgetVersion` that carried the catalogue's own source verbatim; null for `custom`); `PlatformSourceDefinitionId Guid?` / `PlatformSourceVersion int?` / `PlatformSourceHash string(64)?` / `PlatformSourceSyncedAt timestamp?` (platform-content spine provenance); `OverlayToken string(64)` (this widget's own 48-hex browser-source credential); `PreviousOverlayToken string(64)?` + `PreviousOverlayTokenExpiresAt timestamp?` (rotation grace window); `CreatedAt/UpdatedAt/DeletedAt`. |
| **`WidgetVersion`** | §P.7 `[APPEND-ONLY]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `WidgetId Guid` FK→`Widget.Id` Index; `VersionNumber int`; `SourceCode text?`; `FilesJson text?` (multi-file project: raw JSON `path → content`); `ManifestJson text?` (raw JSON `{ entry, kind, framework, dependencies[] }`); `CompiledBundle text?`; `BuildStatus string(20)` [VC:enum] (`pending`\|`success`\|`error`); `BuildError text?`; `BuildLog text?`; `ContentHash string(64)` Index; `CompiledAt timestamp?`; `CreatedAt`. **Unique** `(WidgetId, VersionNumber)`. Append-only: corrections are new versions, never edits. |
| **`WidgetGalleryItem`** | §P.8 `[GLOBAL, soft-delete]` (no `BroadcasterId`) | global | `Id Guid` PK; `SubmitterUserId Guid?` FK→`Users.Id` Index (null for the platform-owned catalogue); `SubmitterTwitchUserId string(50)` Index [PII-hash]; `SubmitterDisplayNameSnapshot string(255)?` [PII-scrub]; `Name string(255)`; `Description text?`; `Framework string(20)`; `TrustTier string(20)` [VC:enum] Index (`first_party`\|`verified_community`\|`unverified`); `SourceKind string(20)` (`in_repo`\|`github`); `NaturalKey string?` (stable seed key, null for submissions); `GitHubRepoUrl string(2048)?`; `PinnedCommitSha string(40)?`; `PinnedTag string(100)?`; `SourceCode text?` (the curated source install/clone copy from); `SourceRevision int` (default 1; bumped only when `SourceCode` actually changes); `DefaultSettings` **[VC:JSON]**; `DefaultEventSubscriptions` **[VC:JSON]**; `ReviewStatus string(20)` [VC:enum] Index (`submitted`\|`in_review`\|`verified`\|`rejected`); `ReviewedByUserId Guid?` FK→`Users.Id`; `ReviewNotes text?`; `ReviewedAt timestamp?`; `AvailableInSaaS bool`; `InstallCount int`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(GitHubRepoUrl, PinnedCommitSha)`. |
| **`WidgetGallerySubmissionEvent`** | §P.9 `[GLOBAL, APPEND-ONLY]` (no `BroadcasterId`) | global | `Id Guid` PK; `GalleryItemId Guid` FK→`WidgetGalleryItem.Id` Index; `FromStatus string(20)?`; `ToStatus string(20)`; `ChangedByUserId Guid?` FK→`Users.Id`; `NewPinnedCommitSha string(40)?`; `Note text?`; `OccurredAt timestamp` Index; `CreatedAt`. Immutable review/pin-change history. |

**Adjacent (read-only here, owned elsewhere):** `Channels.OverlayToken string(36)` Unique (§A.2) — the opaque per-channel overlay token, kept as a **legacy channel-wide** credential that still resolves. AS-BUILT each widget and system surface has its **own independent** token, `Widget.OverlayToken` (48 hex, random, never derived from the channel token), rotated per widget with a grace window (`PreviousOverlayToken`); rotating one widget's token never touches another's. `IWidgetService.ResolveOverlayScopeAsync` resolves a presented token in this order: the widget's own token, a still-live previous token, then the legacy channel token — and returns an `OverlayTokenScope(BroadcasterId, WidgetId?)`; a widget token confines the connection to that widget. Verified at the ticket exchange (§7); not PII; **never** the user JWT (stack §Realtime). `WidgetGalleryItem.TrustTier` drives the SaaS rendering CSP tier (§ below).

**TrustTier source mapping (binding — security-load-bearing).** `OverlayWidgetEntry.TrustTier` (non-null, the CSP-tier input) is derived per widget from `Widget.Source`, **not** stored on `Widget`. A gallery-installed widget (`Source ∈ {verified_gallery, first_party}`, `GalleryItemId` set) inherits `WidgetGalleryItem.TrustTier` (`first_party`\|`verified_community`). A `Source=custom` widget (`GalleryItemId=null` — self-authored, the only output of `CreateAsync`+`CompileAsync`) has **no** `WidgetGalleryItem` and maps to **`unverified`** — fail-closed, never silently guessed. Mapping (exhaustive): `first_party` source → gallery `first_party`; `verified_gallery` source → gallery `verified_community`; `custom` source → `unverified`. A gallery-sourced widget whose `WidgetGalleryItem` is unexpectedly missing also falls back to `unverified` (fail-closed).

**EF mapping notes (binding):**
- All `[VC:JSON]` columns use the hand-rolled `JsonValueConverter<T>` + `JsonValueComparer<T>` convention (Newtonsoft.Json) — **never** `HasColumnType("jsonb")`/`HasDefaultValueSql("…::jsonb")`. **Done:** the live `Infrastructure/Widgets/Persistence/WidgetConfiguration.cs` uses the converters and no `jsonb` (re-verified 2026-08-22).
- `Widget` carries the soft-delete global filter (`DeletedAt == null`). `WidgetVersion`/`WidgetGallerySubmissionEvent` are append-only (no filter, no `UpdatedAt`/`DeletedAt`).
- `WidgetGalleryItem`/`WidgetGallerySubmissionEvent` are GLOBAL — **no** `BroadcasterId`, **no** tenant query filter; gallery reads are unscoped, writes are platform-IAM gated.

### 1.1 First-party catalogue (seeded)

**Nineteen** user-installable `WidgetGalleryItem` rows ship with the bot (the table below is the **only** source of the count — `dev-platform.md` and every other doc cite it, never a separate number), seeded idempotently by `FirstPartyWidgetCatalogueSeeder` (`ISeeder`, GLOBAL reference data, upsert by a stable natural key so a re-run adds nothing) from `Infrastructure/Content/Widgets/FirstPartyWidgetCatalogue.cs`. All rows: `TrustTier=first_party`, `ReviewStatus=verified`, `AvailableInSaaS=true`, `SubmitterUserId=null` (platform-owned), `InstallCount=0`. The two audio/alert surfaces the catalogue file still lists under the keys `alerts` and `tts_caption` are **not gallery items** — they are the channel-owned system surfaces of §1.2 and leave the installable catalogue (the file is trimmed to the nineteen below; the seeder provisions the §1.2 surfaces per channel instead).

**First-party provenance (schema delta).** First-party widgets ship their source IN-REPO (compiled from the in-repo widget source tree at build time — there is no static `web/` folder), not from GitHub. So for `TrustTier=first_party` the `GitHubRepoUrl` and `PinnedCommitSha` columns are NULL, and a new `SourceKind string(20) [VC:enum] = in_repo | github` discriminator on `WidgetGalleryItem` distinguishes them (community submissions = `github`, the seeded catalogue = `in_repo`). The seeder loads each item's `SourceCode` + default settings schema from its in-repo asset on seed; install and clone copy from there. Note this `SourceKind` column + the now-nullable `GitHubRepoUrl`/`PinnedCommitSha` are a delta to the locked schema's `WidgetGalleryItem` table (DOMAIN for widgets, §P.8) — added there too.

Each item declares a default settings schema (the config keys used to render its config form and validate overrides).

Event bindings are the `domain.action` names of `widget-sdk.md` §2.1 (one name per domain event across every platform connection).

| # | Name | key | Purpose | Binds | Config keys |
|---|---|---|---|---|---|
| 1 | Chat box | `chat_box` | live chat rendered from the DECORATED fragment tree (consumes `chat-decoration.md`: FFZ/7TV/BTTV emotes + badges) | `chat.message` | `theme`, `maxMessages`, `fadeAfterMs`, `showBadges`, `showEmotes`, `hideCommands`, `hideBots`, `fontFamily`, `background` |
| 2 | Now Playing | `now_playing` | current track | `song.changed` | `layout`, `showArt`, `showProgressBar`, `provider`, `youtubeMode` |
| 3 | SR Queue | `sr_queue` | upcoming song-request queue | `song.changed` | `count`, `showRequester`, `showDuration` |
| 4 | Goal bar | `goal_bar` | follower/sub/bits goal progress | `viewer.followed`, `viewer.subscribed`, `viewer.gifted`, `bits.cheered`, `goal.changed` | `metric`, `target`, `start`, `resetCadence`, `colors`, `labels` |
| 5 | Event ticker | `event_ticker` | scrolling recent events | `viewer.*`, `bits.cheered`, `channel.raided`, `supporter.any` | `events[]`, `speed`, `count` |
| 6 | Labels | `labels` | single-stat text (latest follower/sub, top cheerer, counts) | `viewer.followed`, `viewer.subscribed`, `bits.cheered` | `label`, `formatString` |
| 7 | Poll / Prediction | `poll_prediction` | live poll/prediction bars | `poll.updated`, `prediction.updated` | `position`, `colors` |
| 8 | Redemption alert | `redemption_alert` | channel-point redemption popup | `reward.redeemed` | `rewards[]` (per-reward enable), `textTemplate`, `sound` |
| 9 | Countdown / Timer | `countdown_timer` | countdown to a time or duration (BRB/soon), dashboard-controllable | — (settings push) | `target`, `durationMs`, `label`, `onCompleteText` |
| 10 | Emote wall | `emote_wall` | emotes from chat float across screen, incl. FFZ/7TV/BTTV emote fragments from the decorator | `chat.message` | `density`, `size`, `animation`, `providers[]` |
| 11 | Custom Data | `custom_data` | live value of a custom data source (`custom-events.md`); a heart-rate gauge is this bound to `heartrate.bpm` | `custom.<name>` | `source` (custom-data source `name`), `field` (optional), `render` (`number`\|`gauge`\|`text`), `label`, `min`, `max` |
| 12 | Drop Game | `drop_game` | live drop-game round: target zone, each chatter's landing marker, payout scoreboard | `game.lobby`, `game.running`, `game.resolved` | `accentColor`, `hideAfterMs` |
| 13 | Raffle | `raffle` | live raffle round: entrant roster, climbing pot, winner reveal | `game.lobby`, `game.running`, `game.resolved` | `accentColor`, `hideAfterMs` |
| 14 | Heist | `heist` | live heist round: crew roster, escape odds, per-member outcome | `game.lobby`, `game.running`, `game.resolved` | `accentColor`, `hideAfterMs` |
| 15 | Crash | `crash` | live crash round: rising multiplier, cash-out ticker, bust reveal | `game.lobby`, `game.running`, `game.resolved` | `accentColor`, `hideAfterMs` |
| 16 | Recent Followers | `recent_followers` | always-on panel of the most recent followers | `viewer.followed` | `count`, `title`, `accentColor` |
| 17 | Sub Train | `sub_train` | rolling-window sub/gift hype counter | `viewer.subscribed`, `viewer.gifted` | `windowMs`, `accentColor` |
| 18 | Socials | `socials` | rotating social-handles bar (config only, no event feed) | — | `handles[]`, `rotateMs`, `accentColor` |
| 19 | Top Cheerers | `top_cheerers` | ranked board of the session's biggest cheerers | `bits.cheered` | `count`, `title`, `accentColor` |

**Dependency:** items `chat_box` (#1) and `emote_wall` (#10) consume the third-party-emote fragment tree from `chat-decoration.md` (decorated DTO). **Test:** each of the nineteen seeds as `TrustTier=first_party` + `AvailableInSaaS=true`, installs into a channel, and carries its declared config keys in the default settings schema; the seeder's key set equals this table's key set exactly (a test diff-asserts it).

### 1.2 System surfaces (channel-owned, auto-provisioned — not gallery items)

A **system surface** is a channel-owned page that is never installed from the gallery: it is provisioned for every channel at channel creation (and on first use if missing), served like a widget (own SPA, own per-widget `Widget.OverlayToken`, see §1 Adjacent), configured from the page that owns it, and cannot be uninstalled — only disabled. The OBS page's **Required overlays** panel (`GET channels/{channelId}/overlays/required`, anchor `#required-overlays`) is the one place these surfaces are added to OBS; the Overlays list and the OBS browser-sources panel leave them out, and the owner pages link to the panel (Stoney: "we need one place for the mandatory overlays and not spread them all over, lets keep the user choice overlays at the overlay browser section and have the mandatory one on an easy to reach place that can be shown in an onboarding flow guide"). Three ship:

| Surface | Owner page | Behavior | Config |
|---|---|---|---|
| **Alert surface** | Alerts & Events (event responses) | **The one alert queue across every platform connection.** Renders every on-air alert an event response produces — `viewer.followed` / `viewer.subscribed` / `viewer.gifted` / `bits.cheered` / `channel.raided` / `supporter.*` (branched on `Kind`, `supporter-events.md`) — from Twitch, Kick, YouTube and X alike, strictly in order, one at a time. It consumes `IOverlayClient.WidgetEvent` pushes from the event-response engine; there is no per-platform alert page. | `events[]` (per-event enable), `sound`, `image`, `textTemplate`, `durationMs`, `minBits`, `minGiftCount`, `minAmount` |
| **TTS surface** | TTS page (`tts.md` §6.2) | Holds the `<audio>` element for TTS. Consumes `IOverlayClient.TtsSpeak`; plays one utterance at a time from an **ordered audio queue** (AS-BUILT one `TtsSpeak` push = one utterance = one voice; multi-segment utterances are the S054 target, §7). Every utterance arrives as bot-synthesized audio (free Edge voices on the standard `self_host` plane, the channel's own key on `byok`) played by its `AudioUrl`; the browser's `speechSynthesis` is never used (the browser voice was retired 2026-10-05); an optional caption (speaking indicator + text) renders when `showText` is on. The former `tts_caption` gallery item is this surface. | `showText`, `voiceLabel`, `position`, `volume` |
| **Sound surface** | Sound clips page (`sound-system.md`) | Sound plays on the **shared overlay audio bus**: the overlay SDK (`/overlay/sdk.js`) that every widget page loads holds the `<audio>` elements and handles `PlaySound` / `StopSound`, so a clip plays on whichever browser source is connected. **Single-clip rule (S-OBS-06, `75dd21483`):** a clip started with no `Handle` is the one "current" clip — starting another stops it first, so clips never stack. A clip with a `Handle` is its own independent slot, stopped only by that handle or by `StopSound(All)`. `POST /sound-clips/stop` (`sounds:write`) pushes `StopSound(All)`; with no overlay connected it reports `NOT_ATTACHED` instead of a silent no-op. | `volume` |

The Alert, TTS and Sound surfaces are each added to OBS once (one browser source per surface); every other on-air element is a gallery widget.

---

## 2. Domain events

All inherit `DomainEventBase` (the `abstract record` defined in platform-conventions §2.0, providing `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`; events must NOT redeclare these). Published via `IEventBus`. `WidgetConnectedEvent` and `WidgetDisconnectedEvent` are raised by `OverlayHub`: connected when a connection newly joins a widget (`JoinWidget`/`JoinWidgetWithSdk`; joining a widget it already holds raises nothing), disconnected when it leaves a widget it held (`LeaveWidget`) or drops (`OnDisconnectedAsync`, one per widget group held). One event per widget; a reconnect raises a new disconnected + connected pair; a non-Guid widget id raises nothing. Records use `required` init properties matching the existing `WidgetConnectedEvent` style. **Existing two events widened** (`WidgetId`/`ConnectionId` ids stay `string` on the wire for SignalR connection ids; widget ids become `Guid`).

```csharp
namespace NomNomzBot.Domain.Events;

// EXISTING — widen WidgetId string→Guid
public sealed record WidgetConnectedEvent : DomainEventBase
{
    public required Guid WidgetId { get; init; }
    public required string ConnectionId { get; init; }   // SignalR connection id
}

public sealed record WidgetDisconnectedEvent : DomainEventBase
{
    public required Guid WidgetId { get; init; }
    public required string ConnectionId { get; init; }
}

// NEW — build lifecycle (compile-on-save)
public sealed record WidgetBuildSucceededEvent : DomainEventBase
{
    public required Guid WidgetId { get; init; }
    public required Guid VersionId { get; init; }
    public required int VersionNumber { get; init; }
    public required string ContentHash { get; init; }   // 64-char sha256, cache-bust key
}

public sealed record WidgetBuildFailedEvent : DomainEventBase
{
    public required Guid WidgetId { get; init; }
    public required Guid VersionId { get; init; }
    public required int VersionNumber { get; init; }
    public required string BuildError { get; init; }     // surfaced to editor, never silent
}

// NEW — settings live-push
public sealed record WidgetSettingsChangedEvent : DomainEventBase
{
    public required Guid WidgetId { get; init; }
}

// NEW — moderation retraction: pull content off-screen that must no longer be shown
public sealed record OverlayContentRetractedEvent : DomainEventBase
{
    public string? SourceMessageId { get; init; }   // platform message id, when the trigger was one message
    public Guid? AuthorUserId { get; init; }        // set for timeout/ban — retract everything from this author
    public required string Reason { get; init; }    // message_deleted | user_timeout | user_ban | mod_retract
    public Guid? RetractedByUserId { get; init; }   // null when automated
}

// NEW — gallery review lifecycle (platform plane, BroadcasterId null = global)
public sealed record WidgetGalleryItemStatusChangedEvent : DomainEventBase
{
    public required Guid GalleryItemId { get; init; }
    public required string FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public string? NewPinnedCommitSha { get; init; }
    public required Guid ChangedByUserId { get; init; }
}
```

### 2a. Moderation retraction — deleted content leaves the screen

A message deleted in chat is still on stream if an overlay is showing it or the TTS surface is
reading it. The deletion is invisible to the audience and the payload lands anyway. **Every
moderation removal must reach the overlays, immediately.**

`OverlayModerationRetractionHandler` (`Infrastructure/Widgets/EventHandlers/`) subscribes to the
moderation events — message deleted, user timed out, user banned, network-nuke batch — publishes
`OverlayContentRetractedEvent`, and pushes `IOverlayClient.Retract` to the channel's overlay group.

```csharp
public sealed record RetractPayload(
    Guid BroadcasterId,
    string? SourceMessageId,   // retract content from this one message
    string? AuthorUserId,      // retract everything from this author (timeout/ban)
    string Reason);            // message_deleted | user_timeout | user_ban | mod_retract
```

**Status.** Server push is built (S-RETRACT-a: `OverlayContentRetractedEvent`, `OverlayModerationRetractionHandler`, `IOverlayClient.Retract`, `RetractPayload`). Client honouring is **not built**: the overlay SDK and the system surfaces do not yet act on `Retract` — S-RETRACT-b (Chat + Alert), S-RETRACT-c (TTS, `tts.md` §3.4a) and S-RETRACT-d (Sound + custom-widget SDK). The table below is the obligation each surface must meet, not shipped behavior.

Every surface must honour it, and each surface's obligation is explicit:

| Surface | On retract |
|---|---|
| **TTS** | Stop playback **mid-sentence**, drop matching queued utterances (`tts.md` §3.4a) |
| **Chat** | Remove the message node; remove all of the author's on removal by author |
| **Alert** | Cancel the alert if it is on-screen or queued |
| **Sound** | Stop a clip that this message triggered |
| **Custom widgets** | Receive the same event through the widget SDK (`widget-sdk.md`) and are expected to handle it; the SDK's chat/alert helpers do it automatically |

**Correlation is by `SourceMessageId`**, which every surface must retain on anything it renders
from a chat message — a widget that discards it cannot retract, so the SDK's helpers keep it.

Retraction is pushed on the **same connection** as the content it cancels, so it can never
overtake it. Retracting something already gone is a no-op, never an error.

---

## 3. Service interface(s)

Namespace `NomNomzBot.Application.Services`. All ids `Guid`. All returns `Task<Result<T>>` / `Task<Result>`. Implementations in `NomNomzBot.Infrastructure/Services/Application/`. Tenant-scoped queries go through the repository under the EF global filter; **no raw `DbContext` in controllers**.

### 3.1 `IWidgetService` (EXTEND existing)

```csharp
public interface IWidgetService
{
    // ── CRUD (EXISTING — ids widened to Guid) ─────────────────────────────────
    Task<Result<WidgetDetail>> CreateAsync(Guid broadcasterId, CreateWidgetRequest request, CancellationToken ct = default);
    Task<Result<WidgetDetail>> UpdateAsync(Guid broadcasterId, Guid widgetId, UpdateWidgetRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid broadcasterId, Guid widgetId, CancellationToken ct = default);
    Task<Result<PagedList<WidgetDetail>>> ListAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<WidgetDetail>> GetAsync(Guid broadcasterId, Guid widgetId, CancellationToken ct = default);

    // ── Overlay serving (EXISTING — token-resolved, public) ───────────────────
    Task<Result<OverlayManifest>> GetOverlayManifestAsync(string overlayToken, CancellationToken ct = default);

    // ── Versions / compile-on-save (NEW) ──────────────────────────────────────
    Task<Result<WidgetVersionDetail>> CompileAsync(Guid broadcasterId, Guid widgetId, CompileWidgetRequest request, CancellationToken ct = default);
    Task<Result<PagedList<WidgetVersionSummary>>> ListVersionsAsync(Guid broadcasterId, Guid widgetId, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<WidgetVersionDetail>> GetVersionAsync(Guid broadcasterId, Guid widgetId, Guid versionId, CancellationToken ct = default);
    Task<Result<WidgetDetail>> RollbackAsync(Guid broadcasterId, Guid widgetId, Guid versionId, CancellationToken ct = default);

    // ── Runtime health (NEW — audit B5) ───────────────────────────────────────
    Task<Result> RecordRuntimeErrorAsync(Guid broadcasterId, Guid widgetId, string error, CancellationToken ct = default);

    // ── Install from gallery (NEW) ────────────────────────────────────────────
    Task<Result<WidgetDetail>> InstallFromGalleryAsync(Guid broadcasterId, Guid galleryItemId, CancellationToken ct = default);

    // ── Clone-to-edit fork (NEW) ──────────────────────────────────────────────
    // Fork a verified-gallery OR installed widget into a NEW custom widget the caller fully owns and may edit.
    // Produces Source=custom (⇒ TrustTier=unverified, fail-closed), GalleryItemId=null, ActiveVersionId=null, with the
    // source widget's SourceCode copied into a NEW WidgetVersion (VersionNumber=1, BuildStatus=pending). The source's
    // CompiledBundle is NOT copied — the clone recompiles on the owner's first save (IWidgetBuildService.BuildAsync sets
    // ActiveVersionId then). New UUIDv7 Id, the caller's BroadcasterId, Name/Description/Framework copied from the source.
    // The clone is fully detached: no link back to the gallery item, independently editable.
    Task<Result<WidgetDetail>> CloneToEditAsync(Guid broadcasterId, CloneWidgetRequest request, CancellationToken ct = default);
    // CloneWidgetRequest: exactly one of { Guid? GalleryItemId, Guid? InstalledWidgetId } is set (the source to fork).
}
```

Behavior (one line each):
- `CreateAsync` — inserts a `Widget` (UUIDv7 id, `Source=custom`, no active version yet); returns detail with overlay URL. No build occurs until first `CompileAsync`.
- `UpdateAsync` — patches name/settings/subscriptions/enabled; if `Settings` changed, publishes `WidgetSettingsChangedEvent` → OverlayHub `WidgetSettingsChanged` push; does **not** rebuild.
- `DeleteAsync` — soft-deletes (`DeletedAt` set); pushes nothing (overlay drops on next reconnect).
- `ListAsync`/`GetAsync` — tenant-filtered reads; `GetAsync` returns 404-style `Result` failure if not owned.
- `GetOverlayManifestAsync` — resolves channel by `OverlayToken`, returns the channel's enabled widgets + their served bundle URLs + CSP nonce + trust tier; a public (token-auth) read path (the other token-resolved reads are in §5b); XSS-safe (no raw user HTML, see §rendering). Each entry's non-null `TrustTier` is derived from `Widget.Source` per the **TrustTier source mapping** (§1): gallery widgets inherit `WidgetGalleryItem.TrustTier`; `Source=custom` (`GalleryItemId=null`) maps to `unverified` (fail-closed) — never silently defaulted to a higher tier.
- `CompileAsync` — **compile-on-save core**: creates the next `WidgetVersion` (`VersionNumber = max+1`, `BuildStatus=pending`), invokes `IWidgetBuildService.BuildAsync`, persists `success`+`CompiledBundle`+`ContentHash` or `error`+`BuildError`+`BuildLog`; on success sets `Widget.ActiveVersionId`, publishes `WidgetBuildSucceededEvent` → OverlayHub `WidgetReload`; on failure publishes `WidgetBuildFailedEvent` → editor `WidgetCompileFailed` (never silent). Append-only — a failed build is a persisted version, not a discard.
- `ListVersionsAsync`/`GetVersionAsync` — version history (rollback/debug); `GetVersionAsync` includes `BuildLog`.
- `RollbackAsync` — re-points `Widget.ActiveVersionId` to an earlier **successful** version (fails if target build status ≠ `success`), publishes `WidgetBuildSucceededEvent` (cache-bust reload) without recompiling.
- `RecordRuntimeErrorAsync` — writes `Widget.LastRuntimeError`/`LastRanAt` from an overlay-reported runtime fault (OverlayHub `ReportRuntimeError`); no event.
- `InstallFromGalleryAsync` — fails unless the `WidgetGalleryItem` is `ReviewStatus=verified` **and** (SaaS profile) `AvailableInSaaS=true`; creates a `Widget` (`Source=verified_gallery`/`first_party`, `GalleryItemId` set), increments `InstallCount`, compiles the pinned-commit source into the first `WidgetVersion`. Unverified items are self-host-only (rejected on SaaS profile).
- `CloneToEditAsync` — forks a verified-gallery item OR an installed widget into a NEW, fully-owned `Source=custom` widget (⇒ `TrustTier=unverified`, fail-closed), `GalleryItemId=null`, `ActiveVersionId=null`; copies the source `SourceCode` into a fresh `WidgetVersion` (`VersionNumber=1`, `BuildStatus=pending`) but **not** the `CompiledBundle` — the clone recompiles on the owner's first save (`IWidgetBuildService.BuildAsync` sets `ActiveVersionId` then); new UUIDv7 `Id`, caller's `BroadcasterId`, `Name`/`Description`/`Framework` copied from the source; the clone is fully detached (no link back to the gallery item, independently editable). **Test:** the cloned widget has `Source=custom`, `GalleryItemId=null`, `ActiveVersionId=null`, a new `WidgetVersion` with the copied `SourceCode` + `BuildStatus=pending` and NO copied `CompiledBundle`, a fresh `Id`/`BroadcasterId`, and is unlinked from + independently editable of the gallery item.

**AS-BUILT — `CloneToEditAsync`.** The copy is compiled immediately (the clone is live on creation), not left at `ActiveVersionId=null` until the owner's first save; it stays `Source=custom`, `GalleryItemId=null`, fully detached.

**As-built additions to `IWidgetService`** (ids are `string` on the interface, see the file map):
- `GetDeleteBlastRadiusAsync` — the counted blast radius of a delete: stored versions plus the pipeline steps that name the widget in `PipelineStep.ConfigJson` (a MINIMUM when some references only resolve at run time). The dashboard renders it before the delete confirm.
- `GetByTokenAsync` — a widget by its public overlay token.
- `GetSettingsSchemaAsync` — the typed settings schema behind the generic settings form; for a `custom` widget it is read from the `settings.json` in the active version's project files (`widget-sdk.md` §7), and `WIDGET_NO_SETTINGS_SCHEMA` (`NOT_FOUND`) when the project has none.
- `GetProjectAsync` / `SaveProjectAsync` — the multi-file project (`ProjectDto` = `Files` + `Manifest`). Save re-builds through `IWidgetBuildService` (the trust boundary — a client bundle is never trusted); a clean build appends a new successful `WidgetVersion` (files + manifest + bundle + hash) and activates it; a failed build returns the reason and persists NO version.
- `ClearRuntimeErrorAsync` — the success-side twin of `RecordRuntimeErrorAsync`: clears a stamped `LastRuntimeError` and stamps `LastRanAt` when the browser source reconnects cleanly; a no-op when no error is stamped.
- Token-resolved public reads (token-auth only, never the user JWT): `GetOverlayBundleAsync`, `GetSpotifyPlaybackTokenAsync` (short-lived scoped access token, never the refresh token), `GetNowPlayingSnapshotAsync`, `GetScriptStorageValueAsync`, `GetQueueSnapshotAsync`.
- `GetTemplates` — the static starter templates for a new custom widget.
- `EnsureSystemWidgetAsync` — get-or-create a channel-owned system surface (§1.2) by the gallery item's natural key; returns the existing widget unchanged, otherwise installs it like `InstallFromGalleryAsync`.
- `UpdateFromGalleryAsync` — see *Catalogue update and reset-to-default* below.
- `RotateOverlayTokenAsync` — mints a new `Widget.OverlayToken` for exactly one widget; the retired token stays live for a grace window (`WidgetTokenRotationResult.GraceExpiresAt`).
- `ResolveOverlayScopeAsync` / `ResolveBroadcasterIdByOverlayTokenAsync` — token → `OverlayTokenScope` / channel (resolution order in §1 Adjacent).

#### Catalogue update and reset-to-default

An installed widget is a tracked copy of a gallery item; the platform never rebuilds it on its own.
- **Update available.** `WidgetDetail.GalleryUpdateAvailable` is true when the linked item's `SourceRevision` is greater than the widget's `InstalledSourceRevision`. The item's revision moves only when its `SourceCode` really changes (a first-party reseed with new in-repo source, or a community re-pin).
- **Customized.** `Widget.IsSourceCustomized(latestVersionNumber)` is true when the widget's newest `WidgetVersion` came after `CatalogueVersionNumber` (the channel saved its own source over the catalogue's). `WidgetDetail.IsCustomized` carries it. A catalogue update must never overwrite a customized widget on its own.
- **`POST /widgets/{widgetId}/update-from-gallery`** (`UpdateFromGalleryAsync`, `widget:write`) is BOTH the explicit "take the update" action and the "Reset to system default" action. It compiles the linked item's current source as a NEW `WidgetVersion` (compile-on-save; the channel's edited versions stay in history and rollback still reaches them), sets `CatalogueVersionNumber` to that version and `InstalledSourceRevision` to the item's revision. Settings and subscriptions the streamer changed are left untouched — only the source moves. Failures: `WIDGET_NOT_GALLERY_LINKED` (no `GalleryItemId`), `WIDGET_NO_SOURCE` (item has no source), `WIDGET_BUILD_FAILED` (the failed version is kept, the overlay keeps its previous code, and the call reports the failure instead of a reset that did not reach the stream).
- System surfaces (§1.2) use the same path: a per-channel edit is a new version, and reset-to-default re-pulls the catalogue source.

### 3.2 `IWidgetBuildService` (esbuild compile boundary; multi-file project input)

Namespace `NomNomzBot.Application.Widgets.Services`. Pure compile boundary; no DB. Impl `EsbuildWidgetBuildService` (`Infrastructure/Widgets/Bundling/`); failure is a `Result` failure, never a throw.

```csharp
public interface IWidgetBuildService
{
    Task<Result<WidgetBuildOutput>> BuildAsync(WidgetBuildInput input, CancellationToken ct = default);
}

// A project, not one string: manifest (entry, kind, framework, dependencies[]) + path -> content files.
public sealed record WidgetBuildInput(ProjectManifest Manifest, IReadOnlyDictionary<string, string> Files)
{
    public static WidgetBuildInput SingleFile(string framework, string source);   // wraps one source into a one-file project
}
public sealed record WidgetBuildOutput(string CompiledBundle, string ContentHash, string BuildLog);  // ContentHash = sha256(CompiledBundle), 64 lower-case hex
```

Behavior (`dev-platform.md` §4.2):
- **Checks first.** The manifest `Entry` must be in `Files` (`WIDGET_PROJECT_ENTRY_MISSING`); every path is checked against traversal before anything touches disk; every declared dependency must be on `IWidgetDependencyAllowlist` (`WIDGET_DEPENDENCY_NOT_ALLOWED`) — vetted, bot-provided libraries only, there is no npm.
- **Materialize and bundle.** The files are written to a temp directory (always deleted, `try/finally`) and the standalone `esbuild` binary (`Widgets:EsbuildPath`, default `esbuild` on PATH) bundles from `Entry` with `--bundle`, so cross-file relative imports resolve into ONE bundle. Failure carries esbuild's stderr as `ErrorMessage` (-> `WidgetVersion.BuildError`).
- **Per framework.** `vanilla`: no build step, the entry file IS the bundle. `react`: esbuild with `--jsx=automatic`. `vue`: a **two-stage build** — stage 1 compiles every `.vue` file to an ES module with `IVueSfcCompiler` (`JintVueSfcCompiler`: the vendored `@vue/compiler-sfc` run in a pooled set of pre-warmed Jint engines, a singleton; a compile problem is a coded failure); stage 2 bundles a synthetic mount module (`__nnz_mount__.ts`) with `vue` kept external, mapped to the host-injected `window.Vue` (`/overlay/vue.js`) by a `require` shim, so each bundle is its own closure and several coexist on one page. `svelte` needs the plugin-based build and is not on the standalone path: `WIDGET_FRAMEWORK_UNSUPPORTED`.
- Deterministic: same input -> same `ContentHash` (cache-bust correctness).

### 3.3 `IWidgetGalleryService` (NEW — global, curated/verified GitHub-sourced)

Namespace `NomNomzBot.Application.Services`. GLOBAL (no tenant scope); list is public-read, mutations are platform-IAM gated.

```csharp
public interface IWidgetGalleryService
{
    Task<Result<PagedList<GalleryItemSummary>>> ListAsync(GalleryListRequest request, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<GalleryItemDetail>> GetAsync(Guid galleryItemId, CancellationToken ct = default);
    Task<Result<GalleryItemDetail>> SubmitAsync(Guid submitterUserId, SubmitGalleryItemRequest request, CancellationToken ct = default);
    Task<Result<GalleryItemDetail>> ReviewAsync(Guid reviewerUserId, Guid galleryItemId, ReviewGalleryItemRequest request, CancellationToken ct = default);
    Task<Result<GalleryItemDetail>> UpdatePinAsync(Guid reviewerUserId, Guid galleryItemId, UpdatePinRequest request, CancellationToken ct = default);
}
```

Behavior:
- `ListAsync` — filters by `TrustTier`/`Framework`/`ReviewStatus`; on SaaS profile, callers see only `AvailableInSaaS && ReviewStatus=verified` unless platform-IAM `audit:read`.
- `GetAsync` — single item incl. pinned commit/tag + review notes.
- `SubmitAsync` — inserts a `WidgetGalleryItem` (`ReviewStatus=submitted`, `TrustTier=unverified`, snapshot submitter display name), appends a `WidgetGallerySubmissionEvent` (`null→submitted`). GitHub URL is validated/normalized; never auto-pulls HEAD.
- `ReviewAsync` — transitions `ReviewStatus` (`in_review`/`verified`/`rejected`), sets `TrustTier=verified_community` on verify, writes `ReviewedBy*`/`ReviewedAt`/`ReviewNotes`, appends a `WidgetGallerySubmissionEvent`, publishes `WidgetGalleryItemStatusChangedEvent`. Platform-IAM gated.
- `UpdatePinAsync` — re-pins `PinnedCommitSha`/`PinnedTag`; **forces `ReviewStatus` back to `in_review`** (re-verify on update — never auto-pull HEAD), appends an event with `NewPinnedCommitSha`. AS-BUILT: the re-pin also drops `TrustTier` to `unverified` and clears `AvailableInSaaS` (fail-closed — new code carries no earned trust), and first-party `in_repo` rows are immutable to review/pin (`FIRST_PARTY_IMMUTABLE`) — the seeder owns them. The pinned commit must be a FULL 40-hex sha; the repo URL canonicalizes to `https://github.com/{owner}/{repo}`. `gallery:review` seeds sensitive, granted to `platform-super-admin` + `platform-trust-safety`.

### 3.4 `ILinkPreviewService` (NEW — OG-card + YouTube trust score for widget-rendered links)

Namespace `NomNomzBot.Application.Services`. Owns OG-card metadata fetch and the per-source trust score used to decide whether a widget may auto-embed a link/card (defense-in-depth: untrusted links are gated, not blindly embedded). SSRF-egress-allowlisted (stack §Sandbox compensating controls).

```csharp
public interface ILinkPreviewService
{
    Task<Result<LinkPreview>> GetPreviewAsync(Guid broadcasterId, string url, CancellationToken ct = default);
}

public sealed record LinkPreview(
    string Url,
    string? Title,
    string? Description,
    string? ImageUrl,
    string SiteName,
    string Provider,          // "youtube" | "og" | "none"
    decimal TrustScore,       // 0–1 decimal(8,4); REAL-affinity on SQLite (schema §1.4)
    bool AutoEmbedAllowed     // TrustScore ≥ configured min-trust threshold AND host on egress allowlist
);
```

**Auto-embed threshold — config home (binding).** The minimum `TrustScore` a link must reach to auto-embed is **not** a magic constant: it lives in `AppSetting` (P.11) under `Category="widgets"`, `Key="link_autoembed_min_trust"`, `ValueType="string"` (decimal `0–1`), **global default `0.75`** seeded as a global (null-`BroadcasterId`) row. It is per-channel-overridable — a streamer may tighten it for their overlays (operators tighten, never silently loosen below the seeded baseline, mirroring the `custom_code` AppSetting precedent in `code-execution-sandbox.md` §Profile defaults). `ILinkPreviewService` reads it via `IAppSettingsService.GetForTenantAsync<decimal>("widgets", "link_autoembed_min_trust", ct)` (platform-conventions §3.5) — the tenant row when present, otherwise the global default; on `NOT_FOUND` it falls back to the seeded `0.75` (fail-closed, never auto-embed on a missing setting).

Behavior: `GetPreviewAsync` — fetches sanitized OpenGraph/oEmbed metadata via the SSRF-allowlisted `HttpClient` (resilience pipeline), computes `TrustScore` (YouTube/first-party hosts score high; unknown hosts low), then sets `AutoEmbedAllowed = TrustScore ≥ link_autoembed_min_trust (resolved per above) AND host on egress allowlist`. All returned strings are XSS-token-pipeline-cleaned (no raw remote HTML reaches the overlay). Result failure on disallowed host / fetch error — fail-closed (`AutoEmbedAllowed=false`).

---

## 4. DTOs / contracts

Namespace `NomNomzBot.Application.DTOs.Widgets`. Records `sealed`; requests use `init`; ids `Guid` (serialized as string). `WidgetEventDto`/`WidgetSettingsDto` live in `NomNomzBot.Api.Hubs.Dtos` (§5/§wire) and are kept.

```csharp
// ── Widget detail / list (EXTEND existing) ───────────────────────────────────
public sealed record WidgetListItem(Guid Id, string Name, string Framework, string Source, bool IsEnabled, DateTime CreatedAt);

public sealed record WidgetDetail(
    Guid Id, string Name, string? Description, string Framework, string Source,
    bool IsEnabled, string? OverlayUrl, Guid? ActiveVersionId, Guid? GalleryItemId,
    Dictionary<string, object?> Settings, List<string> EventSubscriptions,
    string? LastRuntimeError, DateTime? LastRanAt, DateTime CreatedAt, DateTime UpdatedAt,
    bool GalleryUpdateAvailable, bool IsAttached, bool IsCustomized);   // AS-BUILT: staleness, live-presence, and customized flags

// AS-BUILT additions used by §3.1 / §5a / §5b:
public sealed record WidgetTokenRotationResult(Guid WidgetId, string PreviousUrl, string NewUrl, DateTimeOffset GraceExpiresAt);
public sealed record OverlayBundle(string Content, string Framework, string ContentHash);
public sealed record OverlayTokenScope(Guid BroadcasterId, Guid? WidgetId);   // WidgetId set = confined to that widget
public sealed record WidgetTemplate(string Key, string Name, string Description, string Framework, string Source);

public sealed record CreateWidgetRequest
{
    public required string Name { get; init; }
    public required string Framework { get; init; }       // vue|react|svelte|vanilla
    public string? Description { get; init; }
    public Dictionary<string, object?>? Settings { get; init; }
    public List<string>? EventSubscriptions { get; init; }
}

public sealed record UpdateWidgetRequest
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public Dictionary<string, object?>? Settings { get; init; }
    public List<string>? EventSubscriptions { get; init; }
    public bool? IsEnabled { get; init; }
}

// Fork source — exactly one of { GalleryItemId, InstalledWidgetId } is set (validated server-side; both-set / neither-set => Result.Failure).
public sealed record CloneWidgetRequest
{
    public Guid? GalleryItemId { get; init; }     // fork a verified-gallery item
    public Guid? InstalledWidgetId { get; init; } // fork an installed widget
}

// ── Compile / version (NEW) ──────────────────────────────────────────────────
public sealed record CompileWidgetRequest { public required string SourceCode { get; init; } }

public sealed record WidgetVersionSummary(
    Guid Id, int VersionNumber, string BuildStatus, string? ContentHash,
    DateTime? CompiledAt, DateTime CreatedAt);

public sealed record WidgetVersionDetail(
    Guid Id, Guid WidgetId, int VersionNumber, string BuildStatus, string? SourceCode,
    string? BuildError, string? BuildLog, string? ContentHash,
    DateTime? CompiledAt, DateTime CreatedAt);

// ── Overlay manifest (NEW — public, token-resolved) ──────────────────────────
public sealed record OverlayManifest(
    Guid ChannelId, string CspNonce, List<OverlayWidgetEntry> Widgets);

public sealed record OverlayWidgetEntry(
    Guid WidgetId, string Name, string Framework, string TrustTier, // first_party|verified_community|unverified — derived from Widget.Source per §1 TrustTier source mapping (custom => unverified, fail-closed)
    string BundleUrl, string ContentHash, List<string> EventSubscriptions,
    Dictionary<string, object?> Settings);

// ── Gallery (NEW) ────────────────────────────────────────────────────────────
public sealed record GalleryListRequest
{
    public string? TrustTier { get; init; }
    public string? Framework { get; init; }
    public string? ReviewStatus { get; init; }   // AS-BUILT: honored only for a gallery:review principal (the reviewer's queue), not audit:read
}

public sealed record GalleryItemSummary(
    Guid Id, string Name, string Framework, string TrustTier,
    string ReviewStatus, int InstallCount, bool AvailableInSaaS);

// AS-BUILT: the detail is the SUPERSET of the install/clone shape (SourceKind, DefaultSettings,
// DefaultEventSubscriptions, SourceCode — what the preview/install UI reads) and the review/pin fields
// below; GitHub provenance is nullable (null for the in-repo first-party catalogue).
public sealed record GalleryItemDetail(
    Guid Id, string Name, string? Description, string Framework, string TrustTier,
    int InstallCount, bool AvailableInSaaS, string SourceKind,
    Dictionary<string, object> DefaultSettings, List<string> DefaultEventSubscriptions, string? SourceCode,
    string? GitHubRepoUrl, string? PinnedCommitSha, string? PinnedTag,
    string ReviewStatus, string? ReviewNotes, DateTime? ReviewedAt, DateTime CreatedAt);

public sealed record SubmitGalleryItemRequest
{
    public required string Name { get; init; }
    public required string Framework { get; init; }
    public required string GitHubRepoUrl { get; init; }
    public required string PinnedCommitSha { get; init; }
    public string? PinnedTag { get; init; }
    public string? Description { get; init; }
}

public sealed record ReviewGalleryItemRequest
{
    public required string ReviewStatus { get; init; }   // in_review|verified|rejected
    public string? ReviewNotes { get; init; }
    public bool AvailableInSaaS { get; init; }
}

public sealed record UpdatePinRequest
{
    public required string PinnedCommitSha { get; init; }
    public string? PinnedTag { get; init; }
    public string? Note { get; init; }
}
```

---

## 5. Controller endpoints

All under `[ApiVersion("1.0")]`, return `StatusResponseDto<T>` / `PaginatedResponse<T>`, inherit `BaseController`.

**Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the gate column's action key before the service call (403 `FORBIDDEN` when below). Rows marked `platform` are **Plane-C** (platform IAM) = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, …)`; the ASP.NET `[Authorize(Policy="<key>")]` policy-name **is** the permission key verbatim. The keys are seeded global `ActionDefinitions` (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Widget authoring is a **Moderator-default** management action (`609ae0fc2`: bot-internal tooling is reversible and auditable, so a Twitch mod manages it out of the box); a broadcaster may raise a floor via `ChannelActionOverride`. Reads (`widget:read`, `widget:version:read`) default to Moderator and may be lowered to VIP; the write keys (`widget:write`, `widget:compile`, `widget:rollback`, `widget:install`) default to Moderator and cannot be lowered. Gallery review is a **platform** action.

### 5a. Tenant widget CRUD, project, versions — `WidgetsController` (as-built)
`[Route("api/v{version:apiVersion}/channels/{channelId}/widgets")]` `[Authorize]` — every route below carries `[RequireAction("<key>")]`.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | `PageRequestDto` (query) | `PaginatedResponse<WidgetDetail>` | management / Moderator · `widget:read` |
| GET | `/templates` | — | `StatusResponseDto<IReadOnlyList<WidgetTemplate>>` | management / Moderator · `widget:read` |
| GET | `/{widgetId}` | — | `StatusResponseDto<WidgetDetail>` | management / Moderator · `widget:read` |
| GET | `/{widgetId}/settings-schema` | — | `StatusResponseDto<WidgetSettingsSchema>` | management / Moderator · `widget:read` |
| POST | `/` | `CreateWidgetRequest` | `StatusResponseDto<WidgetDetail>` (201) | management / Moderator · `widget:write` |
| POST | `/clone` | `CloneWidgetRequest` | `StatusResponseDto<WidgetDetail>` (201) | management / Moderator · `widget:write` |
| POST | `/install/{galleryItemId}` | — | `StatusResponseDto<WidgetDetail>` (201) | management / Moderator · `widget:install` |
| POST | `/{widgetId}/update-from-gallery` | — | `StatusResponseDto<WidgetDetail>` | management / Moderator · `widget:write` |
| PUT | `/{widgetId}` | `UpdateWidgetRequest` | `StatusResponseDto<WidgetDetail>` | management / Moderator · `widget:write` |
| GET | `/{widgetId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `widget:write` |
| DELETE | `/{widgetId}` | — | 204 | management / Moderator · `widget:write` |
| POST | `/{widgetId}/compile` | `CompileWidgetRequest` | `StatusResponseDto<WidgetVersionDetail>` | management / Moderator · `widget:compile` |
| GET | `/{widgetId}/project` | — | `StatusResponseDto<ProjectDto>` | management / Moderator · `widget:read` |
| PUT | `/{widgetId}/project` | `ProjectDto` | `StatusResponseDto<WidgetVersionDetail>` | management / Moderator · `widget:write` |
| GET | `/{widgetId}/versions` | `PageRequestDto` (query) | `PaginatedResponse<WidgetVersionSummary>` | management / Moderator · `widget:version:read` |
| GET | `/{widgetId}/versions/{versionId}` | — | `StatusResponseDto<WidgetVersionDetail>` | management / Moderator · `widget:version:read` |
| POST | `/{widgetId}/rollback/{versionId}` | — | `StatusResponseDto<WidgetDetail>` | management / Moderator · `widget:rollback` |
| POST | `/{widgetId}/overlay-token/rotate` | — | `StatusResponseDto<WidgetTokenRotationResult>` | management / Moderator · `widget:write` |
| POST | `/test-event` (`WidgetTestEventController`) | `WidgetTestEventRequest` (`EventType`, optional `Data`) | `StatusResponseDto<string>` (who could have received it) | management / Moderator · `widget:write` |

### 5b. Public overlay routes — `OverlayController`, `OverlayTicketController`, host page
**OverlayToken auth only** (never the user JWT), all `[AllowAnonymous]`. A token is a widget's own `OverlayToken`, its still-live previous token, or the legacy channel token (§1 Adjacent); a missing token is 400.

`OverlayController` — `[Route("api/v{version:apiVersion}/overlay")]`, token in the `?token=` query:

| Verb | Route | Response | Purpose |
|---|---|---|---|
| GET | `/manifest` | `StatusResponseDto<OverlayManifest>` | the channel's enabled, built widgets + bundle URLs, hashes, trust tiers, settings; `access_token` scrubbed from logs |
| GET | `/bundle/{widgetId}` | `text/html` (vanilla) or `application/javascript`, `Cache-Control: public, max-age=31536000, immutable`, header `X-Widget-Framework` | one widget's active compiled bundle; the URL carries the content hash as `?v=` |
| GET | `/now-playing` | `StatusResponseDto<OverlayNowPlayingSnapshot>` (`Data` null when idle) | initial playback state for a `now_playing` widget |
| GET | `/queue` | `StatusResponseDto<IReadOnlyList<MusicQueueItem>>` | the playback queue for a "next up" widget |
| GET | `/spotify-token` | `StatusResponseDto<string>` | short-lived scoped Spotify token for the in-browser player |
| GET | `/storage/{key}` | `StatusResponseDto<string>` | one script-storage value to bootstrap durable widget state |

`OverlayTicketController` — `[Route("overlay")]` (unversioned, hidden from OpenAPI, anonymous rate-limit policy):

| Verb | Route | Request | Response |
|---|---|---|---|
| POST | `/overlay/ticket` | header `X-Overlay-Token: <token>` | `{ "ticket": "<opaque>" }`; 401 when the header is missing or the token matches nothing live; 429 when the per-token throttle trips |

Host and asset routes (unversioned, anonymous, rate-limited): `GET /overlay?widgetId=&token=` (`OverlayHostController`, the per-widget browser-source page), `GET /overlay/sdk.js` (`OverlaySdkController`), `GET /overlay/vue.js` (`OverlayVueRuntimeController`, vendored Vue global build).

### 5c. Global gallery — `WidgetGalleryController` (NEW)
`[Route("api/v{version:apiVersion}/widget-gallery")]`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | `GalleryListRequest` (query) + `PageRequestDto` | `PaginatedResponse<GalleryItemSummary>` | anonymous (verified+SaaS-available only) |
| GET | `/{galleryItemId}` | — | `StatusResponseDto<GalleryItemDetail>` | anonymous |
| POST | `/` | `SubmitGalleryItemRequest` | `StatusResponseDto<GalleryItemDetail>` (201) | authenticated (any authenticated user submits) |
| POST | `/{galleryItemId}/review` | `ReviewGalleryItemRequest` | `StatusResponseDto<GalleryItemDetail>` | platform · `gallery:review` (seeds as an `IamPermission`, category `Iam`) |
| POST | `/{galleryItemId}/pin` | `UpdatePinRequest` | `StatusResponseDto<GalleryItemDetail>` | platform · `gallery:review` (seeds as an `IamPermission`, category `Iam`) |

> **Tenant resolution:** `channelId` route segment resolves `BroadcasterId Guid` via the existing tenant middleware; service calls receive the resolved `Guid`, never the raw route string. Cross-tenant access is denied by the EF global filter + RLS (SaaS).

---

## 6. Pipeline actions

One action — overlays are pushed from pipelines (alerts/now-playing). Folder `NomNomzBot.Infrastructure/Pipeline/Actions/`, implementing the **single canonical `ICommandAction`** owned by `commands-pipelines.md` §3.13 (`string Type` + `Category`/`Description`; `Task<ActionResult> ExecuteAsync(ActionContext context, CancellationToken ct)`); config DTO in `NomNomzBot.Application/Contracts/Pipeline/`.

| Type string | Config DTO | Behavior |
|---|---|---|
| `widget_event` | params (no typed config DTO): `widget_id` (owned id, ULID or GUID, decoded by `OwnedIdCodec`; picker field kind `Widget`), `event_type` (text, required), `data` (optional JSON object) | Pushes one `WidgetEventDto(widgetId, eventType, data)` to the target widget's group via `IWidgetEventNotifier.SendWidgetEventAsync`. Values are template-resolved by the engine before the action runs. `data` is materialized to a plain CLR graph (dictionaries, lists, primitives) so it round-trips over the MessagePack hub protocol. **Fail-closed, typed `ActionResult.Failure`, no push, no throw:** `widget_id` missing or undecodable, `event_type` blank, or the widget not found or disabled in the executing tenant (`GetAsync` is tenant-scoped, so another channel's widget reads as not found). **Not built:** config-time validation of `event_type` against `IAutomationEventRegistry` (an unknown name is a run-time no-op the widget ignores) and server-side XSS sanitization of `data` — text safety rests on the Vue runtime escaping interpolations. |

(Reload/settings pushes are **not** pipeline actions — they are service-internal side effects of compile/update.)

---

## 7. DI registration

`NomNomzBot.Infrastructure/DependencyInjection.cs` (services/repos) and `NomNomzBot.Api/Program.cs` (hub-facing notifier, hub mapping). All app services **Scoped**; notifier **Scoped** (wraps `IHubContext`); the `widget_event` pipeline action **Transient** (per the commands-pipelines `ICommandAction` registration convention); build/link-preview adapters chosen by `DeploymentProfile`.

| Interface | Implementation | Lifetime | Where | Profile adapter |
|---|---|---|---|---|
| `IWidgetService` | `WidgetService` | Scoped | Infrastructure DI | — |
| `IWidgetBuildService` | `EsbuildWidgetBuildService` | Scoped | Infrastructure DI | single impl; esbuild path/runner from config (lite + SaaS) |
| `IWidgetGalleryService` | `WidgetGalleryService` | Scoped | Infrastructure DI | — (GLOBAL tables; SaaS-visibility filtered in service) |
| `ILinkPreviewService` | `LinkPreviewService` | Scoped | Infrastructure DI | uses SSRF-allowlisted `HttpClient` (resilience pipeline); reads the auto-embed threshold via `IAppSettingsService` (§3.4) |
| `WidgetRepository` | `WidgetRepository` (+ `WidgetVersionRepository`, `WidgetGalleryRepository`) | Scoped | Infrastructure DI | — |
| `IWidgetNotifier` | `WidgetNotifier` | Scoped | `Program.cs` | wraps `IHubContext<OverlayHub, IOverlayClient>` |
| `OverlayHub` | (SignalR) | — | `Program.cs` `MapHub<OverlayHub>("/hubs/overlay")` | SaaS adds `SignalR.StackExchangeRedis` backplane; lite in-memory |
| `ICommandAction` (`widget_event`) | `WidgetEventAction` | Transient | Infrastructure DI — `AddTransient<ICommandAction, WidgetEventAction>()` (registered with the pipeline action set per commands-pipelines §3.13) | — |

**OverlayHub wire surface (`IOverlayClient`, as-built):**
```csharp
public interface IOverlayClient
{
    Task WidgetEvent(WidgetEventDto evt);                    // to the widget group: WidgetEventDto(string WidgetId, string EventType, object? Data)
    Task WidgetReload();                                     // widget group: compile success / rollback
    Task WidgetSettingsChanged(WidgetSettingsDto settings);  // widget group
    Task WidgetCompileFailed(WidgetCompileFailedDto error);  // widget group: editor surfaces the build error
    Task Event(OverlayEventDto evt);                         // overlay group: the generic channel-wide event feed, OverlayEventDto(string Type, string Payload = raw JSON)
    Task PlaySound(PlaySoundPayload payload);                // overlay group: start a clip on the shared audio bus (§1.2 Sound)
    Task StopSound(StopSoundPayload payload);                // overlay group: stop one handle, or everything when All
    Task TtsSpeak(TtsSpeakPayload payload);                  // overlay group: one utterance for the TTS surface (§1.2; tts.md §6.2)
    Task Retract(RetractPayload payload);                    // overlay group: moderation retraction (§2a)
}
```
Groups: every connection joins `overlay-{broadcasterId}` on connect; `JoinWidget` adds `widget-{broadcasterId}-{widgetId}`.

Hub server methods (`OverlayHub`): `JoinWidget(string widgetId)` -> `JoinWidgetResponse(Success, Error, InitialState = the widget's saved settings)`; `LeaveWidget(string widgetId)`; `WidgetReady(string widgetId)`; `ReportRuntimeError(string widgetId, string error)` -> `IWidgetService.RecordRuntimeErrorAsync` (message truncated to 2000 chars). A widget-scoped connection (its ticket carries a `WidgetId`) may `JoinWidget` only its own widget; a successful `JoinWidget` also clears a stale `LastRuntimeError`.

**Connect-time auth: single-use ticket, never the token on the WebSocket URL.** OBS browser sources cannot set WebSocket headers, and a long-lived token in the `/hubs/overlay` query string would leak into proxy logs and browser history. So: (1) the overlay SDK sends the overlay token in the `X-Overlay-Token` header of `POST /overlay/ticket` (§5b); (2) the server resolves it (`ResolveOverlayScopeAsync`), applies the per-token throttle, and mints an opaque ticket bound to the resulting `OverlayTokenScope`; (3) the SDK connects to `/hubs/overlay?ticket=<ticket>`; (4) `OnConnectedAsync` redeems the ticket (`IOverlayTicketService.RedeemTicket`). A ticket lives **30 seconds** and burns on first use; a missing, unknown, expired or reused ticket aborts the connection. **Never** the user JWT. `WidgetCompileFailedDto(string WidgetId, int VersionNumber, string BuildError)` lives in `Hubs/Dtos/HubResponseDtos.cs`.

**TTS utterance payload (`Hubs/Dtos/HubResponseDtos.cs`, as-built):** the `TtsSpeak` push DTO is **owned here** (the `IOverlayClient` contract lives in this subsystem) and **consumed by the system TTS surface** (§1.2; dispatch rules in `tts.md` §3.4/§6.2). AS-BUILT one `TtsSpeak` push is ONE utterance with ONE voice — a single `Text`, not a segment array.
```csharp
public sealed record TtsSpeakPayload(
    Guid BroadcasterId,        // tenant key (Guid) — overlay group scope
    string Text,               // the utterance text
    string VoiceId,            // resolved voice (tts.md §6.2 precedence) — informational; the audio is already synthesized with it (see AudioUrl)
    string Provider,           // edge|elevenlabs|azure
    string? CueId,             // optional client-side dedupe / cancellation handle
    TtsSpeakOptions? Options,  // optional prosody overrides
    string? Locale = null);    // BCP-47 hint for captions; the surface never picks a browser voice (every segment plays by AudioUrl)

public sealed record TtsSpeakOptions(double? Rate, double? Pitch, double? Volume);
```

#### S054 target — multi-segment utterances (NOT built)

S054 (`SHORTCOMINGS-EXECUTION-PLAN.md`) replaces the single `Text`/`VoiceId`/`Provider` with an ordered segment array, so ONE push carries an utterance whose parts use different voices; the surface enqueues the utterance and plays its segments back-to-back (every segment plays by its `AudioUrl`; the bot synthesized it on `self_host` or `byok`). The `tts.md` request side (`TtsSegment` list, per-segment voice mode) is already written against this target shape.
```csharp
// TARGET shape — not the shipped record above
public sealed record TtsSpeakPayload(
    Guid BroadcasterId,
    IReadOnlyList<TtsSpeakSegment> Segments,  // ordered; played back-to-back as one utterance
    string? CueId,
    TtsSpeakOptions? Options);

public sealed record TtsSpeakSegment(string Text, string VoiceId, string Provider, string? AudioUrl);
```

**Sound-clip payloads (`Hubs/Dtos/HubResponseDtos.cs`):** `PlaySound` / `StopSound` are **owned here** and **consumed by `sound-system.md` `play_sound`/`stop_sound`**. The overlay SDK holds the `<audio>` elements on the shared audio bus (§1.2 Sound, single-clip rule S-OBS-06).
```csharp
public sealed record PlaySoundPayload(
    string PlaybackUrl,             // tokened, overlay-fetchable clip URL (ISoundClipStore)
    int Volume,                     // effective output volume (0–100)
    string? Handle);                // optional name: an independent slot a targeted stop_sound can stop

public sealed record StopSoundPayload(
    string? Handle,                 // stop this named clip
    bool All);                      // true = stop the current clip and every handled clip
```

---

## 8. Dependencies (stack-doc libs)

| Lib | Party | Use |
|---|---|---|
| `Microsoft.AspNetCore.SignalR` (+ `.Protocols.MessagePack`) | 2nd | OverlayHub real-time push (event/reload/settings/compile-failed) |
| `Microsoft.AspNetCore.SignalR.StackExchangeRedis` | 2nd | **SaaS-only** backplane for multi-node overlay fan-out (lite = none) |
| `Microsoft.EntityFrameworkCore` (+ Sqlite / Npgsql provider) | 2nd / 3rd | `Widget`/`WidgetVersion`/gallery persistence; EF10 named filters (soft-delete + tenant); profile-selected provider |
| `Newtonsoft.Json` | app JSON | `[VC:JSON]` `ValueConverter`/`ValueComparer` for `Settings`/`EventSubscriptions`; overlay manifest serialization |
| `System.Security.Cryptography` (SHA-256) | 1st (in-box) | `ContentHash` of compiled bundle (cache-bust) — no 3rd-party |
| `Microsoft.Extensions.Http.Resilience` (+ `IHttpClientFactory`) | 2nd | `ILinkPreviewService` OG-card/oEmbed fetch with retry/breaker over SSRF-allowlisted `HttpClient` |
| `Microsoft.Extensions.Caching.Hybrid` (`ICacheService`) | 2nd | cache compiled bundles by `ContentHash` + OG-card previews (L1 lite, L1+Redis SaaS) |
| `Asp.Versioning.Mvc` | 2nd | versioned controllers |
| **esbuild** (external binary, not a NuGet runtime dep) | tool | server-side widget bundling behind `IWidgetBuildService` (shelled out, per design §Build pipeline) |

No new 3rd-party NuGet packages are introduced by this subsystem (esbuild is an external CLI binary, invoked out-of-process — not linked).

---

## 9. Decisions (resolved)

1. **Widget authoring role — `Moderator` default (management plane).** Create/update/delete/compile/rollback/install (`widget:write`, `widget:compile`, `widget:rollback`, `widget:install`) default to `Moderator` (`609ae0fc2`: bot-internal tooling is reversible and auditable); reads (`widget:read`, `widget:version:read`) default to `Moderator` and may be lowered to `Vip`. A broadcaster may RAISE any of them via `ChannelActionOverride` (no signature change); the write keys cannot be lowered below `Moderator`.
2. **esbuild execution form — out-of-process CLI binary.** `EsbuildWidgetBuildService` shells out to a bundled `esbuild` CLI binary behind `IWidgetBuildService` (matches design §"server-side build (esbuild)"). The interface is stable regardless of runner, so the binary's path/runner is supplied from config (lite + SaaS) per §7.

---

<!-- merged-from: design/spec/drop-game.md | last change 2026-11-28 -->

# Spec: Drop Game (generic logic, theme packs, server-seeded landing)

**Status:** decided 2026-10-08. Builds on `live-games.md` (engine, `ILiveGame`, `GameSession`) and `widgets-overlays.md` (row 12, `drop_game`). Replaces plan item S082. Benchmark: `benchmarks/drop-game.md` (every slice below comes from a row there).
**Owner words (2026-10-07):** "i like the drop game to be interchangable with other assets or versions, so make the logic generic and configurable and make the assets responsive and dynamically changable. for example i like a birds nest with an eagle that drops 'meat' (the user) to the nest... this is not now but needs to be prepared for" / "give the lucky feather holder more drop luck" / "look at PixelPush for their config options to see what we can onboard" / "do we calculate the random path with a seed or something? how do you intend to do this server side and how much would this cost saas?"

**Owner words (2026-11-27), verbatim:** "i told you to look at the source from godinggarden, and it does not work. the game needs to have a continuous cycle, the game is active for 90 (configurable) seconds and everyone can drop if they want, the game automatically closes after the 90 seconds after the first !drop command and then waits for the first new !drop command  (with a configurable rate limit before it can start again). the scores need to be counted across all streams to get a publicly accessible scoreboard per streamer and globally. everyone on twitch is familiar with https://www.pixelplush.dev/ so take what they do and apply our seeded luck option and make sure all their configuration options are there. as it stands using !drop does nothing in my overlay"

Items marked "default, owner may change" are open in `questions.md`; the default ships until the owner answers.

## 1. Split: game logic, theme pack, overlay

| Part | Owns | Never owns |
| --- | --- | --- |
| `DropGame` (`ILiveGame`, server) | spawn, seed, landing, score, luck, modes, payout | any pixel, image name, sound or colour |
| Theme pack (data) | art, sounds, anchors, motion style, labels | any rule, odds or payout |
| Overlay widget `drop_game` | animate a path from a seed, draw the pack, scale to the stage | deciding where a drop lands |

The logic reads only a `DropRules` record from `GameConfig.ConfigJson`; the pack is chosen by id and never read by the server except for its manifest `kind` and `stage` size. A new pack therefore needs no server edit and no new `ILiveGame`.

## 2. Server-seeded landing (answers: seed? server side? cost?)

Decision: yes, a seed. The server decides the result. The client only animates.

Per drop, in `DropGame.OnInputAsync`:

1. Draw a 64-bit `seed` from the CSPRNG (`IGameRandomizer`, new member `NextUInt64`). Production stays CSPRNG; tests use a fixed fake, so the same input gives the same seed.
2. Run a seeded generator (splitmix64 to seed xoshiro256**, integer math only) over the seed to get: spawn x, sway phases, wind gusts, and the landing offset `u` in [-1, 1].
3. Apply luck (section 6) to `u`, then `landingX = reflect(target + u * spread)`: a landing past 0 or 100 is folded back off the edge, never clamped (clamping piled landings on the edge). A `spread` setting below 10 is raised to 10. Score = `100 * (1 - |landingX - target| / halfWidth)` clamped to 0..100 (S-DROP-SCORING). The spawn is kept at least 20 track units sideways from the landing (section 11).
4. Send one frame `{kind:"drop", dropId, seed, spawnX, landingX, score, hit, startedAt, flightMs, user, image, boosted}` to the overlay.

The client builds its path from `seed` (cosmetic sway and wind only) and is forced through `spawnX` at t=0 and `landingX` at t=flightMs: path(t) = lerp(spawnX, landingX, ease(t)) + sway(seed, t) * envelope(t), with envelope(0) = envelope(1) = 0. A float difference between C# and TypeScript can only change the sway, never the landing. The client never reports a result back. Chat and payout use the server number.

Replay: the persisted row holds `seed`, config snapshot id and `landingX`. A test re-runs the generator from the seed and must get the same `landingX` (this is the audit and bug-report tool).

Measured per drop (2026-11-26, `DropCostTests`, 100,000 drops, release-agnostic debug test run): seeded flight 0.21 us CPU, frame JSON write 10.0 us CPU, wire frame 157 bytes. The table below is the older design estimate; the CPU and bytes rows are replaced by this line (both come in under the estimate).

Cost per drop (design estimate):

| Item | Value | How derived |
| --- | --- | --- |
| In-flight state in memory | about 200 bytes | seed 8 B, user id 16 B, name about 16 B, image ref about 40 B, times 16 B, landing 4 B, plus object overhead |
| Wire frame | about 250 bytes JSON | one frame per drop, one per round result |
| CPU on the server | about 20 microseconds | one PRNG init and about 8 draws (under 2 us), JSON write about 5 us, hub send about 10 us |
| Persisted row (`GamePlay`) | about 150 bytes | seed, landing, score, stake, payout |
| Server physics loop | none | the server does not simulate frames |

At 100 channels x 50 drops per hour = 5,000 drops/hour = 1.4 drops/second:
- CPU: 1.4 x 20 us = about 28 us per second, which is 0.003% of one core.
- Memory: a flight lasts about 8 s, so about 11 drops in flight = about 2 KB for all channels.
- Egress: 5,000 x 250 B = 1.25 MB/hour = 30 MB/day = about 0.9 GB/month.
- Storage: 5,000 x 150 B = 750 KB/hour = 18 MB/day = 6.6 GB/year; keep detail rows 90 days (about 1.6 GB), then keep only a per-player best score.
- Money: the increment is below the noise of the base host. The drop game needs no extra server, no tick loop and no extra service. The cost grows in a straight line with drops; 10x the drops is 10x of the numbers above, still not a sizing factor.
- Rejected: simulating physics on the server at 60 Hz. It costs a tick loop per channel and gives no fairness gain, because the outcome is already server-decided.

SaaS note: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. The numbers above apply equally to a self-hosted box.

## 3. Game rules (all configurable, `DropRules`)

Stored in `GameConfig.ConfigJson` (`drop_game` row, `GameService.cs:59`). All keys have in-code defaults and are validated on save; none is baked into the pack.

| Key | Meaning | Default | In PixelPlush |
| --- | --- | --- | --- |
| `mode` | single, group, queue, raid | single | yes (see section 5) |
| `spread` | half width of the landing range, in stage units | 960 | no |
| `target_x` | fixed target position, or `random` | random | yes |
| `win_radius` | stage units counted as a hit | 10 percent of spread | no (score only) |
| `flight_ms` | drop time from spawn to land | 8000 | no |
| `payout_multiplier` | existing column | 2 | no |
| `luck` | section 6 | see there | no |
| `physics` | wind amount, sway amount, collisions on/off | wind 0.4, sway 0.5, collisions off | partly (PenguinDrop windyFloat) |

## 4. Theme packs

A pack is a folder (or gallery bundle) with `pack.json` plus assets. It is a widget-gallery item of kind `drop-pack` (first-party packs ship in the repo; community packs go through gallery review like any widget).

`pack.json`:
- `id`, `name`, `version`, `kind: "drop"`, `author`, `license`, `credits[]`.
- `stage`: reference stage `{w:1920, h:1080}`. All coordinates are in stage units.
- `motion`: `carrier` = `attached` (parachute on the item), `flyover` (a carrier crosses and releases), or `none` (item falls bare); `releaseAt` for flyover; `sway`, `windSensitivity`.
- `slots` (each: `src` svg or png @2x, `anchor`, `size`, optional `z`):
  - `background`, `foreground` (optional layers; PixelPlush BACKGROUND and CLOUDS map here)
  - `carrier` (parachute, eagle)
  - `payload` (frame the viewer image sits in: a plain circle, a piece of meat)
  - `target` (grass target, nest) with `hitbox` = the scoring band
  - `landed` (what remains: seedling that grows with score, a catch in the nest) with `growWithScore`
  - `effects[]` (splash, feathers) and `sounds{ spawn, land, hit, miss }`
- `labels`: name tag style, font, colour tokens.

Shipped packs:
1. `parachute` (default): carrier `attached` parachute, payload = viewer image, target = grass band, landed = seedling that grows with score. This is the SeedlingDrop and PixelPlush Parachute shape.
2. `eagle-nest` (prepared by S-DROP-PACK-EAGLE): carrier `flyover` = an eagle that enters from the side, flies to the server's `spawnX` and releases; payload = meat shape holding the viewer image; target = nest at `target_x`; landed = meat in the nest, a miss = meat falls past with a small splash or thud. Same rules, same frames, different `pack.json` and art. No server code differs.

Swap: the channel setting `pack_id` changes in the dashboard. The server pushes `pack.changed {packId, manifestUrl}` over the existing widget event channel. The overlay preloads the new manifest and assets in the background and swaps at the next idle moment (no drop in flight); no reload and no new browser-source URL. A pack that fails to load keeps the old one and reports the error to the dashboard inbox. Pack assets are served through the widget asset route; an uninstalled pack falls back to `parachute`.

## 5. Responsive assets and play modes

Responsive: the overlay draws into the stage (1920x1080 units) and scales by `min(width/1920, height/1080)` (fit) or `max(...)` (fill, a pack setting). A `ResizeObserver` rescales live; there is no pixel constant in the widget code. Text uses stage units. SVG is preferred; PNG must be @2x. Check: a 1280x720 and a 3840x2160 browser source show the same layout.

Round cycle (owner decision 2026-11-27, replaces the old `single` and `group` modes):
- No round runs. The first chat `!drop` opens a round by itself and that drop flies at once. No mod starts it.
- The round stays open `round_s` seconds (default 90). Every viewer may drop once in it. Each drop flies at once. A drop is free.
- The round closes by itself `round_s` after the first drop and the results frame is sent.
- After it closes, a `!drop` opens nothing until `restart_cooldown_s` (default 30) has passed. The next `!drop` after that opens the next round.
- A round opens only when the channel has an overlay that shows the `drop_game` widget, and the `drop_game` game is on. Placing the widget is the opt-in: the `drop_game` row is seeded on, and a channel seeded before the game existed gets the row on first use.
- The self-started round posts no "is open" and no summary line in chat. Scores in chat come from `announce_enabled` and the score commands (section 10).
- Engine: `LiveGameManifest.AutoStartOnInput`, `LiveGameTiming` (`round_s`, `restart_cooldown_s`), `LiveGameEngine.TryAutoStartAsync` under a per-channel start gate.

Other modes (`mode`):
- `queue`: mods use `!queuedrop` to collect and `!startdrop` to release (PixelPlush parity); `!resetdrop` cancels and refunds.
- `raid`: a raid starts a group round for `raid_window_s` (default 30).
- Triggers: chat command (`command`, default `!drop`), channel-point redemption (`redeem_cost`, group variant `redeem_group_cost`), bit cheer (`cheer_min_bits`). Drop arguments: emoji, `me` (avatar), channel emote. The server builds the image URL itself from fixed patterns only: the viewer's Twitch profile image, the Twitch emote CDN for an emote fragment of the message, and twemoji for an emoji. A viewer can never supply a URL, so there is no fetch proxy and no SSRF surface. (Decision 2026-11-27, replaces "the server fetches and caches the image": the overlay runs in the streamer's OBS, never in a viewer's browser, so a cache protected no viewer, and the chat and feather overlays already load the same CDN images.) The frame carries `image: { src, round }`; null means the pack's own payload art.

## 6. Luck boost (any stored value, Lucky Feather is one example)

Stoney, 2026-11-25, verbatim: "And the lucky feather is specific for my channel. So there needs to be a universal way to assign a certain stored value to increase the seed's chance of landing. Whatever, figure it out."

The boost is channel data, never a number or a key in code. No channel gets a luck source by default.

- Setting `luck.sources[]`, empty by default. Each entry is `{ label, kind, key, path, boost, badge }`:
  - `kind: "storage"`: a channel storage key (the store scripts and bundles write, `IScriptStorage`), and `path` is the JSON path in that value to a viewer id or a list of viewer ids. Example: the Lucky Feather bundle stores `feather.holder`, path `$.userId`.
  - `kind: "record"`: the viewer has a `Record` row of type `key` (optional `path` and expected value in its `Data`).
  - `kind: "role"`: the viewer has a platform role (`vip`, `subscriber`, `moderator`) or sub tier `key`.
  - `boost` 0 to 1. `badge` is an optional image ref drawn on the payload.
- A bundle that owns a stored value adds its own source on install and removes it on uninstall. Installing the Lucky Feather bundle adds `{label:"Lucky Feather", kind:"storage", key:"feather.holder", path:"$.userId", boost:0.25, badge:feather}`. That is how Stoney's channel gets it, and any channel that installs the bundle gets the same. Any streamer can add or edit an entry by hand in the drop settings form.
- Rule: at drop time the engine checks every source for the dropping viewer, adds the matching boosts, and caps the sum at `luck.max_boost` (default 0.6). The seeded offset is pulled toward the target: `u' = u * (1 - boost)`. The seed and RNG stream are unchanged, so replay stays exact (the persisted row holds `boostApplied` and the matched source labels).
- The frame carries `boosted:true` and the matched badges; the overlay draws them on the payload so the effect is visible to everyone (rule: consequences are visible).

## 7. State after an overlay reload (seed provider)

The overlay keeps no authority. On connect (and on every reconnect) it calls hub method `GetDropState`. The server answers from the live session snapshot (`GameSession.StateJson`, `live-games.md` D9):
`{serverNow, packId, target, rules, flying:[{dropId, seed, spawnX, landingX, startedAt, flightMs, user, image, boosted}], landed:[{dropId, user, image, landingX, score}]}`. There is no on-stream leaderboard (section 11); scores live in section 10.
The client sets its clock offset from `serverNow`, recomputes each flying path from its `seed` at `t = serverNow - startedAt` (so the animation resumes mid-air at the right place), and redraws `landed`. Landed items persist for `landed_ttl_s` (default 90, PixelPlush refresh timer) or until `!cleardrop`. The seed is the state: nothing else has to be stored in the browser.

## 8. Settings mapped from PixelPlush

Source: Parachute Drop setup form, https://www.pixelplush.dev/twitch.html?type=parachute (read 2026-10-08).

| PixelPlush name | Meaning | PixelPlush default | Ours (key) |
| --- | --- | --- | --- |
| Twitch channel name | which channel the overlay serves | empty | yes (implicit: the widget is per channel) |
| Choose game | which game | Parachute Drop | yes (`drop_game` is one game; others are other `ILiveGame`s) |
| Choose theme | visual set | first in list | yes (`pack_id`) |
| Background | draw the backdrop | on | yes (pack slot `background`, `show_background`) |
| Clouds | draw the clouds | on | yes (pack slot `foreground`, `show_foreground`) |
| Hide until drop | overlay invisible when idle | off | yes (`hide_until_drop`, default on, matches drop_game.vue) |
| Score in chat | post the score to chat | off | yes (`announce_enabled`) |
| Chat announcement message format | text with USERNAME and POINTS | "USERNAME landed for POINTS!" | yes (`announce_template`, ours uses template variables, never a bare token) |
| Bit cheers | bit cheer starts a drop | off | yes (`cheer_min_bits`) |
| Enable drop via chat | allow the chat command | on | yes (`chat_enabled`) |
| Chat command | the command word | !drop | yes (`command`) |
| Sound volume | effects volume 0-100 | 25 | yes (`sound_volume`) |
| Notification volume | alert volume 0-100 | 25 | yes (`notification_volume`) |
| Channel point cost | redemption price | 0 (off) | yes (`redeem_cost`) |
| Channel point cheers | redemption cost, cheer variant | 0 | yes (`redeem_cheer_cost`) |
| Channel point group drop | redemption cost, group | 0 | yes (`redeem_group_cost`) |
| Refresh timer (secs) | landed items stay this long | 90 | yes (`landed_ttl_s`) |
| Time til ready (secs) | wait before the next round can open | 0 | yes (`restart_cooldown_s`, default 30) |
| (round length) | how long a round stays open | n/a | yes (`round_s`, default 90) |
| Raid drop timer (secs) | raid starts a drop | 0 (off) | yes (`raid_window_s`) |
| Group drop only | no single drops | off | yes (`mode = group`) |
| Set target pos (screen %) | fixed target position | empty (random) | yes (`target_x`) |
| Character picker (cake icons) | choose the dropped item | first | partly (`default_image`; per drop the viewer picks with arguments) |
| Premium add-on and bundle price | paid themes | n/a | no (paid theme market is not-doing, benchmark row) |

All of these live in one dashboard settings form built from the generic settings schema (`WidgetSettingsSchemaProvider`), saved to the `drop_game` `GameConfig`. Wording of labels comes from locale keys, not from code.

## 10. Scores across streams and public scoreboards (S-DROP-SCORES, S-DROP-BOARD)

- Every landed drop is stored with its score (2 decimals, PixelPlush shape), the viewer, the channel and the time. It is kept across streams. Both migration sets get the change.
- Public scoreboard per streamer and one global board, readable without sign-in. Periods: Recent 12 h, Recent 24 h, Weekly, Monthly, All time.
- Chat score commands: `!droptop`, `!drophigh` / `!dropbest`, `!droplow` / `!dropworst`, `!droprecent` (24 h). Cooldown 2 s.
- Mod commands from PixelPlush (`!queuedrop`, `!startdrop`, `!resetdrop`, `!cleardrop`) and every PixelPlush setting in section 8 land in S-DROP-CONFIG.

## 11. Game types, no on-stream board, spread of the drops (Step 2 of the overlay fix, 2026-11-27)

**Owner words (Stoney):** "the landing does not feel random, they all seem to land straight down"; remove the on-stream Drop leaderboard; one Drop Game widget with two types, Coding Garden and PixelPlush.

**Leaderboard removed.** The overlay draws no board, no board title ("Nailed it.", "Nobody hit it.", "Called off.") and no `boardAnchor`. A saved `boardAnchor` value is never read; it stays in the stored settings and does nothing. Kept: permanent scores (section 10), the public scoreboard page and API, the score chat commands, `announce_enabled`.

**Game type.** The widget setting `gameType` is `seedlingdrop` (Coding Garden) or `parachute` (PixelPlush). A missing value means `parachute`: the widget that exists today is PixelPlush. Widget ids do not change. The server logic, the frames and the scoring are the same for both types; only the overlay drawing and the type settings differ.

| Key | Shown for | Meaning | Default |
| --- | --- | --- | --- |
| `gameType` | both | the type picker | `parachute` |
| `hideAfterMs` | both | how long the finished round stays on screen | 12000 |
| `accentColor` | both | accent colour | channel colour |
| `pack_id` | PixelPlush | the PixelPlush theme pack. Legacy unprefixed key, kept so saved settings keep working | `parachute` |
| `seedlingdrop_pack_id` | Coding Garden | the Coding Garden theme pack | `seedlingdrop` (a Coding Garden round never loads a parachute pack) |

Rules: one settings dictionary. Shared keys plus type-prefixed keys (new per-type keys are named `<gameType>_<name>`). The form shows the shared keys and the chosen type's keys (`showWhenKey` / `showWhenValue` on a schema field). A field that is hidden keeps its saved value, so a switch to the other type and back loses nothing. The overlay pins the type when a round opens; a switch made during a round applies when that round has ended. Each type has its own theme (the `data-game-type` attribute on the widget root selects it). Open item: the server does not read widget settings, so the pin lives in the overlay for now; a server-side pin needs the type in the `round_open` frame (follow-up with Step 4).

**Why drops looked straight down (found with tests).** Frames reach the overlay intact: `LiveGameSeedProvider` replays the stored `round_open` and newest drop payloads unchanged (a reloaded page only gets those two frames, so it shows only the newest drop). The causes were in the numbers: spawn and landing were independent, so many drops travelled under 20 track units sideways (a slant that reads as vertical over a long fall); a landing past an edge was clamped, so with a target near an edge a large share of landings sat exactly on 0 or 100; a saved `spread` of 1 puts every landing on the target. Fix in `DropFlight.Compute` and `DropGame.Spread`: when the spawn is closer than `MinTravel` (20) to the landing, draw 3 of the seeded stream redraws it uniformly from `[0, landing - 20]` and `[landing + 20, 100]` (no spike of drops at exactly the minimum travel); the overlay falls back to a fixed 25 unit offset if a frame has no usable `spawnX`; landings reflect off the edges; `spread` has a floor of 10. Same seed still gives the same path. Both game types share the rule.

**Server-side bump simulation (built in Step 4a, 2026-11-28).** `DropBumpSimulation` (`Infrastructure/Games/Catalog/`) is a pure function. The network read of github.com/CodingGarden/SeedlingDrop was not part of this pass; the rules are the ones in this section, kept in named constants, and any rule read later from the original only changes the constants or one branch.
- Contract (no TypeScript port is built: the server frame carries the resolved result, so the overlay never re-simulates; the contract binds the C# only): integer maths only. Positions are tenths of a track unit (0..1000). Time is 60 Hz ticks: a drop falls `FallTicks` = 180 (3000 ms), a bumped drop reaches its seeded landing at `BumpTick` = 135 (2250 ms). Milliseconds are `ticks * 1000 / 60`, truncated. `SizeTenths` = 60 (6 units), `MaxBumps` = 8.
- Input: the round's drops in arrival order (`seed`, `spawn`, seeded `landing` from `DropFlight`, luck boost already applied). The game has no clock, so the arrival order is the arrival (one drop per `ArrivalGapTicks` = 60); no time-based collision exists.
- Rule: a drop landing within `SizeTenths` of a drop that already rests is pushed to `rest +- SizeTenths`, away from it (an exact tie goes right when bit 0 of `seed XOR roundSeed` is 1, else left), reflected off the edges (period 2000, integer), and checked again, at most `MaxBumps` times. If it still overlaps, it rests at the free spot nearest its seeded landing (scan outward in steps of one tenth, the lower x first at each distance; free = at least `SizeTenths` from every resting drop). The first drop is never moved. The same drops in another order can rest elsewhere.
- Round seed: the session id as 32 hex digits (no dashes), first 16 and last 16 as two 64-bit big-endian numbers, XOR-ed (`DropBumpSimulation.RoundSeed`).
- Score: `DropGame` runs the simulation over all drops of the round on each drop and takes the LAST result. The FINAL position is `landingX`, `landed`, the stored `drop:<user>` value, the distance and the score. This replaces the old statement that the bump never changes `landingX`. The seeded landing stays in the frame as `rawLandingX`. The round's inputs are kept in the state bag key `dropInputs` (`seed,spawn,landing;...` in tenths).
- Frame fields (all additive, the old overlay ignores them): `rawLandingX`, `bumped`, `flightMs` (3000), `path` = `[{t, x}]` (2 waypoints, 3 when bumped: spawn at t 0, seeded landing at 2250, final at 3000; x in track units).
- Tests: `DropBumpSimulationTests` pins hand-worked vectors (round seed 0, landings 500/500/530 give 500/440/560; tie direction; edge reflection 20/20 gives 20/80; path waypoints; round seed hashing) plus property tests (inside 0..1000, deterministic, order dependence, no overlap with room to spare). `DropGameTests` covers the bumped frame and the score from the final position.

**Coding Garden renderer (built in Step 4b, 2026-11-28).** The original `client/app.js` (CodingGarden/SeedlingDrop, branch `master`) was read. The overlay does NOT re-simulate bumps: the server frame carries the resolved `path`, so the TypeScript port of `DropBumpSimulation` and its golden file are dropped from the plan (nothing in the page needs them). The `seedlingdrop` type is the same `drop_game.vue` with its own pack (`DropPacks/seedlingdrop/`, default of `seedlingdrop_pack_id`; no carrier, no sway) and follows `path` at a steady fall (`flightMs`).

| Original rule | Where |
|---|---|
| Drop = seed image, or emoji / `me` avatar / emote picture (via image proxy) | per-drop frame `image`; seed art otherwise |
| Random x spawn, y -200, velocity y 2..7, x +-10, no gravity | server `spawnX` + `path`; steady linear fall over `flightMs` |
| Side-edge bounce (velocity.x flips) | server `DropBumpSimulation` edge reflection, in `landingX`/`path` |
| Drop-vs-drop AABB bump (swap x velocity) | server bump (rest +- 6 units); shown by the waypoint at 2250 ms |
| Landing on the page bottom; target is the page middle, score by distance, 0 outside | server score from the final `landingX`; target marker (grass) at `target` |
| Seedling grows after landing, height score x 1.5 px, name font score/100 x 2.5 rem | pack `growWithScore`, `growMs` 1500; name `max(24, score x 0.4)` px |
| Names outlined | pack label tag `outline` |
| Leader board, high-score server, per-user lock, 90 s removal | skipped: board is removed by decision; scores/locks are server-side; `hideAfterMs` hides the round |

Six rules: names are at least 24 px, no text under 18 px, outline contrast >= 4.5:1 and no board DOM are asserted by `dashboard/scripts/drop-render-check.mjs` (4 themes, plus the PixelPlush type and a mid-round switch).

**Server-side game type pin (built in Step 4a).** `LiveGameEngine.StartAsync` reads the drop widget's `gameType` setting once, through `ILiveGameOverlayResolver.ReadSettingAsync`, into the round state bag (`gameType`) before the game opens. `DropGame` puts it in the `round_open` frame (`gameType`; `parachute` when missing or not one of `parachute` / `seedlingdrop`). A settings change during the round does not touch the bag, so the round, the late-page replay in `LiveGameSeedProvider` (it replays the stored open frame) and every drop keep the type; the next round reads the setting again. `drop_game.vue` prefers the frame's `gameType` over its local pin. Renderers for both types are Step 4b/4c.
**PixelPlush settings from minified code.** The PixelPlush rules were read from minified code. A rule or setting that cannot be read with confidence is skipped, with the reason recorded next to it in the slice that skips it; nothing is guessed.

## 9. Testing rules for the slices

- Seed: same seed and rules give the same `landingX` in C# (unit). No TypeScript port exists (the frame carries the resolved `landingX` and `path`); the render check asserts the drawn path ends at `landingX`.
- Luck: with boost 0.25, over 10,000 seeded drops the mean distance of a holder is lower than a non-holder by the expected factor; boost 0 gives identical results to no holder.
- Pack swap: an E2E swaps `parachute` to `eagle-nest` with a drop in flight; the flight completes in the old pack, the next drop uses the new one, no reload happens.
- Reload: an E2E reloads the overlay mid-flight and the drop resumes at the computed position.

---

<!-- merged-from: design/spec/live-games.md | last change 2026-11-26 -->

# Interface Specification — Live Games Subsystem (interactive overlay games)

**Status:** Engine built. Games built: **Drop** (`drop_game`), **Raffle** (`raffle`) — each with its first-party overlay widget and default `GameConfig`. **Heist and Crash were removed on 2026-11-26.** Stoney, verbatim: "So the way I see it is that Heist is completely useless. It is not a proper Twitch game. And Crash is also pretty useless. Like, I don't know, these are not fun games to me. You may as well just remove them from the system." A new game must give the player a real choice during the round, not only a stake and a dice roll. Remaining: **Battle Royale, Trivia, Bingo** (tier 1) and **Marble Race, Plinko, Wheel, Horse Race** (tier 2, art-gated) — see §4.2. Each is one new `ILiveGame` class; no engine edit.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain K — `GameConfig` K.7, `GamePlay` K.9, the currency ledger K.2/K.3); economy `economy.md` (`ICurrencyAccountService`, `IGameService`); widgets `widgets-overlays.md` (`IWidgetEventNotifier`, `widget_event`); pipeline `commands-pipelines.md` (`ICommandAction`/`ActionContext` §3.13); platform `platform-conventions.md` (`IRunOnceGuard`, `IEventBus`, auto-discovery); roles `roles-permissions.md` (Gate-2 keys, planes).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; PolyForm Noncommercial header on every source file.

> **Why this subsystem exists.** `economy.md` `IGameService.PlayAsync` covers **instant-resolve** chat games
> (slots / coinflip — one message, atomic bet→roll→payout). It does **not** cover **stateful, multi-participant,
> live-on-the-overlay** games — the "dropgame" class where a host opens a round, many viewers join over a join
> window via chat, the overlay animates live, and the round resolves into multiple winners. Live Games is that
> session layer. **The hard requirement (owner): adding a new game must be a drop-in — a new class plus its
> overlay widget plus a default config, with zero edits to the engine or any core code.** This spec delivers
> exactly that by composing primitives the platform already standardized on; it invents one contract
> (`ILiveGame`) and one mutable entity (`GameSession`).

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **A game is a drop-in `ILiveGame` class** (§4), discovered by assembly scan (auto-discovery, like `IBuiltinCommandCatalog` / `ICommandAction`). The engine never names a concrete game; adding one touches no engine code. |
| D2 | **One generic engine** (`ILiveGameEngine` + the `LiveGameRunner` hosted service) runs every game — lobby window, ticks, resolution, crash-recovery. |
| D3 | **Config reuses `GameConfig` (K.7)**, keyed by `GameType == ILiveGame.GameKey`. A `GameConfig` whose `GameType` matches a discovered `ILiveGame` is a *live* game; one that does not is an *instant* economy game. No new config table. Config CRUD stays economy's (`IGameService.UpsertGameAsync`, key `economy:games:write`). |
| D4 | **Currency stays economy's.** Live Games never posts a ledger entry directly; it calls three new `IGameService` methods (§3.3, an economy delta) that wrap debits/credits + `GamePlay` appends in one `IUnitOfWork` tx. Entry-fee debits and payout credits are tagged `SourceType=live_game`, `SourceId=sessionId` on `CurrencyLedgerEntry` — the durable link used for crash-refunds. |
| D5 | **Overlay output reuses the existing push.** The engine sends frames via the real notifier `IWidgetEventNotifier.SendWidgetEventAsync(broadcasterId, widgetId, "game.<phase>", data)` (AS-BUILT — the spec's earlier `IWidgetNotifier`/`WidgetEventDto` names never existed) — **no new hub, no per-game socket**. `OverlayWidgetKey` resolves through the `ILiveGameOverlayResolver` seam: gallery `NaturalKey` → the channel's installed, enabled `Widget`; an uninstalled widget skips the push (the round still runs, the overlay stays dark). |
| D6 | **Start via the action seam; input via one generic subscription.** A round is **started** by the `start_live_game` `ICommandAction` (so a `!dropgame` command, a redemption, or a timer can launch it) or the dashboard. In-session **input** (`!drop`, a number, …) is routed by the engine's **single** chat-event subscription matching the active session's manifest keyword(s) — *one* dispatcher, never a listener per game. (Refines the earlier "input via a pipeline action" sketch: starting uses the action seam; high-frequency in-round input uses the engine's generic subscription — both keep games drop-in.) |
| D7 | **At most one non-terminal session per channel.** The overlay shows one game at a time; `StartAsync` fails `SESSION_ALREADY_ACTIVE` if a `lobby`/`running`/`resolving` session exists for the channel. |
| D8 | **Fun-money only.** Stakes/payouts are channel currency; the zero-value-out and optional-18+ rules of `economy.md` §3.5 apply unchanged (a live game with `Category=gambling` inherits the same `IAgeConsentService` gate). |
| D9 | **Crash-safe.** Engine session state is held in memory and snapshotted to `GameSession.StateJson` on each transition; on startup an `IRunOnceGuard`-guarded sweep cancels non-terminal sessions and **refunds** their entry-fee debits (reversing ledger entries matched by `SourceType=live_game`+`SourceId`). |
| D10 | **Schema additions (Domain K):** **K.9a `GameSession`** (new, soft-delete) and **`GamePlay` (K.9) += `GameSessionId Guid?`** (nullable — instant plays leave it null). No other schema change. |

---

## 1. Entities

Domain K. PK `Guid`/UUIDv7, `BaseEntity` timestamps, soft-delete filter, `[VC:JSON]`/`[VC:enum]` converters (Newtonsoft), `BroadcasterId Guid` tenant scope — per schema §1.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`GameSession`** | **K.9a (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `GameConfigId Guid` FK→`GameConfig.Id` Index; `GameType string(30)` Index; `Status string(20)` **[VC:enum]** (`lobby`\|`running`\|`resolving`\|`settled`\|`cancelled`); `StartedByUserId Guid?`; `StartedAt timestamp`; `JoinClosesAt timestamp?`; `ResolvedAt timestamp?`; `ParticipantCount int`; `StateJson text?` **[VC:JSON]** (engine/game state snapshot — overlay frame + recovery); `OutcomeJson text?` **[VC:JSON]** (resolved summary); `CancelReason string(60)?`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(BroadcasterId, Status, CreatedAt)`. At most one row per `BroadcasterId` with non-terminal `Status` (service-enforced, D7 — not a DB unique since terminal rows accumulate). |
| **`GamePlay`** | **K.9 (DELTA)** `[APPEND-ONLY]` | tenant | EXISTING fields (`economy.md` §1) **+ `GameSessionId Guid?`** FK→`GameSession.Id` Index — null for instant `PlayAsync` games; set for every live-game award row. |

**Adjacent (read/used, owned elsewhere):** `GameConfig` K.7 (economy — the per-game config, keyed by `GameType`); `CurrencyAccount` K.2 + `CurrencyLedgerEntry` K.3 (economy — the wallet + ledger; live-game debits/credits carry `SourceType=live_game`, `SourceId=sessionId`); `Widget` P.6 (widgets — the overlay widget resolved from `ILiveGame.Manifest.OverlayWidgetKey`).

**EF mapping notes:** `GameSession` carries the soft-delete global filter; `StateJson`/`OutcomeJson` use the hand-rolled `JsonValueConverter<T>`+`JsonValueComparer<T>` (never `HasColumnType("jsonb")`). `GamePlay` stays append-only (no `UpdatedAt`/`DeletedAt`, no filter); the new FK is indexed for session-history reads.

---

## 2. Domain events

All inherit `DomainEventBase` (platform-conventions §2.0 — `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`; do not redeclare). Published via `IEventBus`. Per-participant currency outcomes are **already** covered by economy's `GamePlayedEvent` (one per appended `GamePlay` row) — not re-emitted here.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record LiveGameStartedEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string GameType { get; init; }
    public Guid? StartedByUserId { get; init; }
}

public sealed record LiveGameResolvedEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string GameType { get; init; }
    public required int ParticipantCount { get; init; }
    public required int WinnerCount { get; init; }
    public required long TotalPaidOut { get; init; }
}

public sealed record LiveGameCancelledEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string Reason { get; init; }     // host_cancel | startup_sweep | min_players_unmet | timeout
}
```

---

## 3. Service & runtime contracts

Namespace `NomNomzBot.Application.Games`. All ids `Guid`. Fallible methods return `Task<Result<T>>` / `Task<Result>`. Implementations in `NomNomzBot.Infrastructure/Games/`.

### 3.1 `ILiveGameEngine` (NEW — the generic orchestrator)

```csharp
public interface ILiveGameEngine
{
    // Opens a session for GameType (must map to a discovered ILiveGame with an enabled GameConfig).
    // D7 guard (SESSION_ALREADY_ACTIVE); persists GameSession(Status=lobby); invokes ILiveGame.OnStartAsync;
    // publishes LiveGameStartedEvent; pushes the first overlay frame. Returns the session.
    Task<Result<GameSessionDto>> StartAsync(Guid broadcasterId, StartLiveGameCommand command, CancellationToken ct = default);

    // Host/operator cancels a non-terminal session: refunds entry-fee debits via IGameService.RefundLiveGameAsync,
    // sets Status=cancelled, publishes LiveGameCancelledEvent(host_cancel), pushes a final overlay frame.
    Task<Result> CancelAsync(Guid broadcasterId, Guid sessionId, CancellationToken ct = default);

    // The current non-terminal session for the channel (404-style Result if none).
    Task<Result<GameSessionDto>> GetActiveAsync(Guid broadcasterId, CancellationToken ct = default);

    // Session history (settled/cancelled), tenant-filtered, paged.
    Task<Result<PagedList<GameSessionDto>>> ListAsync(Guid broadcasterId, GameSessionFilter filter, PaginationParams pagination, CancellationToken ct = default);
}
```

`LiveGameRunner` (internal `IHostedService`, singleton) owns the wall-clock: it ticks active sessions at each game's `Manifest.TickInterval`, closes the lobby at `JoinClosesAt`, drives `OnResolveAsync`, and holds the **single** chat-event subscription (D6) that feeds `OnInputAsync`. Multi-instance safety: a session's tick/resolve loop is held under `IRunOnceGuard` keyed by `sessionId`, so on SaaS only one node advances a given session.

### 3.2 `ILiveGameCatalog` (NEW — the discovered registry)

```csharp
// NomNomzBot.Application.Games.Services (AS-BUILT)
public interface ILiveGameCatalog
{
    IReadOnlyDictionary<string, LiveGameManifest> All { get; }               // GameKey -> manifest (case-insensitive key)
    bool TryGet(string gameKey, [NotNullWhen(true)] out ILiveGame? game);    // resolve a game by key
}
```

Populated by auto-discovery (§7) — `LiveGameCatalog` (Singleton) takes `IEnumerable<ILiveGame>`. Startup validation: a duplicate `GameKey` throws `InvalidOperationException` (fail fast). `OverlayWidgetKey` is **not** validated at startup: it resolves per push through `ILiveGameOverlayResolver` (D5), and an uninstalled widget leaves the overlay dark while the round still runs.

### 3.3 Economy delta — `IGameService` gains three methods (owned by `economy.md`)

Live Games does no currency I/O itself; these wrap it atomically (economy owns the ledger + `GamePlay`). Listed here as the binding contract Live Games consumes; `economy.md` §3.5 absorbs them.

```csharp
// On join with an entry fee: debits the stake (PostLedgerEntryAsync EntryType=spend_game,
// SourceType=live_game, SourceId=sessionId), applying the 18+ gate when the config demands it.
// Guards INSUFFICIENT_FUNDS / frozen account. Returns the account + the bet ledger-entry id AND
// tenant position (stashed in session state for settlement/refund linking).
Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(Guid broadcasterId, LiveGameStakeCommand command, CancellationToken ct = default);

// On resolve: for each award credits Payout (>0) (EntryType=earn_game, SourceType=live_game,
// SourceId=sessionId, RelatedEntryId=the bet's tenant position) and appends a GamePlay
// (GameSessionId set, BetAmount=Stake, Outcome, PayoutAmount, NetResult, Bet/PayoutLedgerEntryId
// linked); publishes GamePlayedEvent per row. IDEMPOTENT PER PARTICIPANT — an award whose user
// already has a GamePlay row for the session is skipped, so a crashed settlement re-runs
// exactly-once per award. (AS-BUILT: each ledger post is atomic on its own — the economy core's
// documented per-post pattern, same as PlayAsync — rather than one wrapping IUnitOfWork tx;
// idempotence, not a transaction, is the crash guarantee. Awards are typed GameOutcome.)
Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(Guid broadcasterId, LiveGameSettlement settlement, CancellationToken ct = default);

// On cancel/startup-sweep: posts reversing credits (EntryType=refund_game, RelatedEntryId=the
// original debit's tenant position) for every spend_game/SourceId=sessionId debit not already
// refunded and whose user has no GamePlay row for the session (settled participants are never
// refunded). Idempotent per session.
Task<Result> RefundLiveGameAsync(Guid broadcasterId, Guid sessionId, CancellationToken ct = default);
```

---

## 4. The game contract — `ILiveGame` (the drop-in seam)

Namespace `NomNomzBot.Application.Games`. A game is **pure logic**: it reads the engine-supplied `LiveGameState`, mutates its own state bag, and returns a transition. It never touches the DB, currency, chat, tokens, or SignalR — the engine brokers all of that.

```csharp
public interface ILiveGame
{
    string GameKey { get; }                 // "drop_game" — unique; equals the GameConfig.GameType
    LiveGameManifest Manifest { get; }

    Task<LiveGameTransition> OnStartAsync(LiveGameState state, CancellationToken ct);
    Task<LiveGameTransition> OnInputAsync(LiveGameState state, LiveGameInput input, CancellationToken ct);
    Task<LiveGameTransition> OnTickAsync(LiveGameState state, CancellationToken ct);    // no-op allowed for non-timed games
    Task<LiveGameResolution> OnResolveAsync(LiveGameState state, CancellationToken ct);
}

public sealed record LiveGameManifest(
    string DisplayName,
    IReadOnlyList<string> InputKeywords,    // matched (case-insensitive) against the first chat token while active
    string OverlayWidgetKey,                // first-party widget that renders this game (D5)
    int MinPlayers,
    int MaxPlayers,                         // 0 = unbounded
    TimeSpan LobbyWindow,                   // join window before auto-resolve
    TimeSpan? TickInterval,                 // null = no ticks (event-driven only)
    bool RequiresEntryFee);                 // true → engine stakes each joiner via StakeLiveGameEntryAsync

// Engine-owned, passed in; the game reads it and mutates only Data.
public sealed class LiveGameState
{
    public required Guid SessionId { get; init; }
    public required Guid BroadcasterId { get; init; }
    public required GameConfigView Config { get; init; }            // bet/odds/ConfigJson view of GameConfig
    public required IReadOnlyList<LiveGameParticipant> Participants { get; init; }
    public required LiveGamePhase Phase { get; init; }              // Lobby | Running | Resolving
    public required IDictionary<string, object?> Data { get; init; } // the game's own state bag → StateJson
    public required IGameRandom Random { get; init; }                // engine CSPRNG — fair odds, seedable in tests
}

public interface IGameRandom { int Next(int maxExclusive); double NextDouble(); bool Roll(double percent); }  // engine-provided; CSPRNG in prod, seeded fake in tests

public sealed record LiveGameParticipant(Guid UserId, Guid AccountId, string DisplayName, long Stake);
public sealed record LiveGameInput(LiveGameParticipant Player, string Keyword, IReadOnlyList<string> Args, string RawMessage);

// A hook's outcome: optionally push an overlay frame, optionally trigger resolution.
public sealed record LiveGameTransition(bool PushOverlay, object? OverlayPayload = null, bool Resolve = false)
{
    public static LiveGameTransition Continue() => new(false);
    public static LiveGameTransition Push(object payload) => new(true, payload);
    public static LiveGameTransition GoResolve(object? payload = null) => new(payload is not null, payload, true);
    public static LiveGameTransition Ignore() => new(false);        // input rejected (not a valid play)
}

// Resolution: who won what. Engine credits Payout, appends GamePlay rows, pushes the final frame.
public sealed record LiveGameResolution(IReadOnlyList<LiveGameAward> Awards, object? FinalOverlayPayload);
public sealed record LiveGameAward(Guid UserId, Guid AccountId, long Stake, string Outcome, long Payout);
//   Outcome ∈ win | lose | push | jackpot  (matches GamePlay.Outcome [VC:enum])
```

**Engine ↔ game loop (what the engine does, so the game stays pure):**
1. `StartAsync` → persist `GameSession(lobby)`, call `OnStartAsync`, snapshot `Data`→`StateJson`, push the frame.
2. A chat input matching `Manifest.InputKeywords` while `lobby`/`running` → if `RequiresEntryFee`, stake the **first numeric arg clamped to `GameConfig`'s `[MinBet, MaxBet]`** (absent → `MinBet`) via `StakeLiveGameEntryAsync` first (skip the player on `INSUFFICIENT_FUNDS`); add the participant, call `OnInputAsync`, apply the transition (snapshot + optional push), resolve early if it returned `Resolve`.
3. Each `TickInterval` → `OnTickAsync` → apply transition.
4. Lobby/`MaxPlayers`/explicit-resolve reached → set `resolving`, call `OnResolveAsync`; if `Participants.Count < MinPlayers`, **cancel + refund** (`LiveGameCancelledEvent(min_players_unmet)`) instead; else `SettleLiveGameAsync(awards)`, set `settled`, write `OutcomeJson`, publish `LiveGameResolvedEvent`, push the final frame.

### 4.1 Adding a game = three artifacts, zero core edits (the reference: DropGame)

To ship dropgame (and every future game), drop in:
1. **`DropGame : ILiveGame`** in `Infrastructure/Games/Catalog/` — `GameKey="drop_game"`; on `!drop` it records a randomized landing position in `Data`; `OnResolveAsync` scores proximity to the target and awards the closest players a `PayoutMultiplier × Stake`. Pure logic.
2. **A `drop_game` first-party overlay widget** (widgets-overlays catalogue) keyed `OverlayWidgetKey="drop_game"` — renders the `game.<phase>` frames (parachutes, target, scoreboard).
3. **A default `GameConfig` seed** (`GameType="drop_game"`, `Category=minigame`, bet/cooldown/`MaxPlaysPerStream`, `ConfigJson` target/precision).

Auto-discovery registers (1); the engine, REST, the `start_live_game` action, the dashboard Games page, ledger, and overlay push all work **unchanged**. Plinko and battle-royale follow the identical three-artifact shape.

### 4.2 Overlay delivery tiers (the art problem — decided)

The `ILiveGame` class needs no art; only its `OverlayWidgetKey` does. Games therefore split by how much their overlay demands, and **that split is the build order**:

- **Tier 1 — data overlays (ship first, no illustration).** The overlay is styled data + motion the design system already provides: a name list, a climbing counter, a countdown, a struck-through roster, a card grid. **Raffle (shipped); Battle Royale, Trivia, Bingo (remaining).** Authored first-party from `frontend-design-system` primitives — no designer dependency.
- **Tier 2 — art/physics overlays (engine-ready, art-gated).** The overlay needs illustration or physics: parachutes, marbles, a Plinko board, a prize wheel. **Drop (shipped); Marble Race, Plinko, Wheel, Horse Race (remaining).** The engine runs them today; each ships when its overlay widget exists — authored by the designer or arriving via the verified-community gallery + clone-to-edit (`widgets-overlays.md`). **No engine change when the art lands** — the game class and config are already valid; only the `OverlayWidgetKey` target appears.

---

## 5. REST surface

Controller `GameSessionsController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/games/sessions")]`
(AS-BUILT: channel-routed like every management controller — the explicit-target tenant convention).
`[Authorize]`; Gate-2 keys via the roles middleware. Cells: `<plane> / <Role> · action:key` (per
`roles-permissions.md`). The catalog route returns `LiveGameCatalogEntryDto` rows (the manifest with
wire-friendly `LobbyWindowSeconds`/`TickIntervalSeconds`) rather than raw `LiveGameManifest` (TimeSpan
does not serialize cleanly).

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/active` | — | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:read` |
| GET | `/` | `GameSessionFilter`+`PageRequestDto` | `PaginatedResponse<GameSessionDto>` | management / Moderator · `games:session:read` |
| POST | `/` | `StartLiveGameRequest(GameType)` | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:start` |
| DELETE | `/{sessionId}` | — | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:cancel` |
| GET | `/catalog` | — | `StatusResponseDto<IReadOnlyList<LiveGameCatalogEntryDto>>` | management / Moderator · `games:session:read` |

DTOs: `GameSessionDto(Guid Id, string GameType, string Status, int ParticipantCount, DateTime StartedAt, DateTime? JoinClosesAt, DateTime? ResolvedAt, IReadOnlyDictionary<string,object?>? State, IReadOnlyDictionary<string,object?>? Outcome)`; `GameSessionFilter(string? GameType, string? Status)`. Per-game **config** CRUD is **not** here — it is economy's `GET/PUT /economy/games` (`economy:games:read`/`write`); the dashboard Games page composes both surfaces.

Seed `games:session:read/start/cancel` permission rows (Gate-2) in `roles-permissions.md`'s seed at the `management` plane, `Moderator` floor.

---

## 6. Pipeline actions

`ICommandAction` (AS-BUILT contract: `string ActionType` + `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`; params via `action.GetString/GetInt`, tenant `ctx.BroadcasterId`, outputs into `ctx.Variables`). Registered `Transient` by the `ICommandAction` assembly scan — zero DI edits.

| Type | Config | Behavior |
|---|---|---|
| `start_live_game` | `game_type:string` | Calls `ILiveGameEngine.StartAsync`. Writes `session_id`/`status` into `ctx.Variables`. Fails closed (`ActionResult.Fail`) if the game is unknown/disabled or a session is already active (D7). Lets `!dropgame`, a redemption, or a timer launch a round. |
| `cancel_live_game` | — | Calls `ILiveGameEngine.CancelAsync` for the channel's active session (refund + cancel). No-op success if none active. |

In-round joins (`!drop`, etc.) are **not** pipeline actions — they are routed by the engine's single chat subscription (D6).

---

## 7. DI & auto-discovery

AS-BUILT: there is no `Games/DependencyInjection.cs` and no `AddLiveGames()`. The registrations are inline in the root `NomNomzBot.Infrastructure/DependencyInjection.cs` (the "Live games" block); the scanned parts ride the shared assembly scans.

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `ILiveGameEngine` | `LiveGameEngine` | Scoped (the concrete `LiveGameEngine` is registered too; the interface resolves to it) | orchestration; depends on `IApplicationDbContext`, `IGameService` (economy), `IChatProvider`, `IWidgetEventNotifier` (widgets), `ILiveGameCatalog`, `ILiveGameOverlayResolver`, `LiveGameSessionRegistry`, `IGameRandomizer`, `IEventBus` |
| `ILiveGameCatalog` | `LiveGameCatalog` | Singleton | built from all discovered `ILiveGame` |
| `ILiveGame` (each game) | `DropGame`, `RaffleGame` | Singleton | **auto-discovered** by `services.AddImplementationsOf<ILiveGame>(infrastructure, ServiceLifetime.Singleton)` — adding a game class is the only edit. Pure/stateless ⇒ singleton-safe. |
| `ILiveGameOverlayResolver` | `LiveGameOverlayResolver` | Scoped | gallery `NaturalKey` → the channel's installed, enabled widget (D5) |
| `LiveGameSessionRegistry` | `LiveGameSessionRegistry` | Singleton | live per-channel round state shared by the engine, the chat listener and the runner |
| `LiveGameRunner` | `LiveGameRunner` | `BackgroundService` (hosted-worker scan) | 1-second wall-clock sweep; startup crash sweep under `IRunOnceGuard` |
| `IEventHandler<ChatMessageReceivedEvent>` | `LiveGameInputListener` | `IEventHandler` scan | the single chat-input subscription (D6) |
| `ICommandAction` (`start_live_game`, `cancel_live_game`) | `StartLiveGameAction`, `CancelLiveGameAction` | Transient | `ICommandAction` scan |

There is no `GameSessionRepository`: the engine reads and writes `GameSession` through `IApplicationDbContext`.

**Auto-discovery (the no-hack guarantee):** the `ILiveGame` scan registers every implementor — adding a game class is the *only* edit. The `ILiveGameCatalog` build fails fast on a duplicate `GameKey` (§3.2). **Crash-recovery sweep:** on startup, under `IRunOnceGuard`, non-terminal `GameSession` rows are cancelled and refunded (D9).

---

## 8. Testing — prove behavior

Per the project standard: assert state changes, emitted events, and ledger side-effects — never "didn't throw".

- **Engine lifecycle** — drive a fake `ILiveGame` through start→join×N→resolve and assert: `GameSession.Status` transitions `lobby→running→resolving→settled`; `ParticipantCount`; one `GamePlay` row **per awarded participant** with `GameSessionId` set and `Outcome`/`PayoutAmount`/`NetResult` matching the resolution; `LiveGameStartedEvent` + `LiveGameResolvedEvent` (with the right `WinnerCount`/`TotalPaidOut`) on the bus.
- **Entry-fee + settlement idempotence** — with `RequiresEntryFee`, assert each joiner's wallet is debited `spend_game`/`SourceType=live_game`/`SourceId=sessionId` on join and credited `earn_game` on win; re-running the same settlement settles **nothing** twice (no second payout, no duplicate `GamePlay` rows), and a participant left un-settled by a mid-settlement fault stays refundable.
- **Min-players + crash refund** — a session that resolves under `MinPlayers` cancels and **fully refunds** every stake (reversing entries); a non-terminal session present at startup is swept, cancelled, and refunded exactly once (idempotent under `IRunOnceGuard`).
- **D7 single-session** — `StartAsync` while a non-terminal session exists fails `SESSION_ALREADY_ACTIVE`.
- **Drop-in proof** — a second fake `ILiveGame` with a distinct `GameKey` is discovered and runnable **without** any engine/registration edit; a duplicate `GameKey` fails the catalog build at startup.
- **Overlay push** — assert the engine emits `IWidgetEventNotifier.SendWidgetEventAsync` frames with `EventType="game.lobby"/"game.running"/"game.resolved"` and the game's payload on each transition.

---

## 9. Decisions (resolved)

All settled and binding: `ILiveGame` drop-in + one generic engine (D1–D2); config on `GameConfig` keyed by `GameType` (D3); currency via the three economy methods, tagged `live_game`/`sessionId` (D4); overlay via the existing `widget_event` push (D5); start via action, input via one engine subscription (D6); one non-terminal session per channel (D7); fun-money + inherited 18+ gate (D8); crash-safe refunds (D9); schema delta K.9a `GameSession` + `GamePlay.GameSessionId` (D10). Adding a game is three artifacts, zero core edits (§4.1).

---

<!-- merged-from: design/spec/raid-recap.md | last change 2026-12-09 -->

# Raid recap screen

Status: spec only. No code yet. Date: 2026-10-16. Owner: Stoney.

## 1. Goal

Stoney, verbatim: "feature: i want an ending raid screen with all the stats from the stream like subs."

When the streamer raids out, the stream shows a recap screen. It lists what happened this stream. Every number is real. The screen thanks people. It never asks anyone to subscribe.

Rules this spec honors:
- All data real. No seed or sample numbers in production.
- No nudge to subscribe, follow, or give. The screen only reports what already happened.
- No bully data. No "worst", "most banned", or "most timed out" lists. Only the streamer's own totals and thanks.
- Plain English labels, as translation keys. No text in code.

## 2. Benchmark

Three products read this run. Sources are the pages named in the search results. Page bodies were not opened in a browser; rows marked "snippet" come from a search result summary only and must be re-read in a real browser before slice S1 starts (not checked).

| Feature | Seen in | Source | Ours | Status | Slice |
|---|---|---|---|---|---|
| Rolling credits list of who supported the session | Streamlabs End Credits | streamlabs.com/stream-widgets/end-credits (snippet) | Recap grid, not a scroll | partial | S3 |
| Choose which groups appear (followers, subscribers, donors, mods, raids, cheers) | Streamlabs | streamlabs.com/content-hub/post/the-credits-widget (snippet) | Per-block toggles in widget settings | missing | S3 |
| Rename group labels (Bits as Cheers) | Streamlabs | same (snippet) | Labels are translation keys, not renamable yet | not-doing, v1 uses plain fixed labels | none |
| Delay, roll speed, roll time, loop | Streamlabs | same (snippet) | Hold time and fade settings | partial | S3 |
| Data is current session only | Streamlabs | same (snippet) | Stream window from `Stream.StartedAt` | have | S1 |
| Built-in Credits service, enable events | Streamer.bot | docs.streamer.bot/guide/core/credits (snippet) | Widget plus pipeline step | partial | S4 |
| Events: follows, cheers, subs, resubs, gift subs, gift bombs, raids, redemptions | Streamer.bot | same (snippet) | Ledger in section 3 | partial | S1 |
| Goal contributions, pyramids, hype trains | Streamer.bot | same (snippet) | Not recorded as stream totals | missing | later |
| Chatters filtered by role | Streamer.bot | same (snippet) | Chatter counts only; names need privacy review | missing | S2 |
| Track top (cheers, channel points used) | Streamer.bot | same (snippet) | Top cheerers widget exists | partial | S2 |
| Auto reset 12 h after close, manual reset, reset on stream online | Streamer.bot | same (snippet) | Window is the Stream row, no reset needed | have | S1 |
| Session data object in widget load | StreamElements | support.streamelements.com Widget Data Overview (snippet) | Hub event carries the full recap payload | have | S5 |
| Per-stream summary: duration, avg and peak viewers, followers gained | TwitchTracker, Twitch analytics | twitchtracker.com/boxbox/streams/34869569680 (snippet) | Duration and peak exist; average does not | partial | S1 |
| Subs and follows gained per stream | Vision Stats | docs.1up.vision/stats/stream-stats (snippet) | Counted from the journal in the stream window | partial | S1 |
| Trigger | All three | none show a raid trigger | Raid out pipeline | have, new for us | S4 |

Layout in the benchmark: all three show vertical lists by group. Our pick is a fixed grid of cards, because a raid hands off in seconds and a scroll would be cut off by the scene switch.

Timing in the benchmark: Streamlabs scrolls for a set roll time. We show the screen for the raid countdown window plus a short hold (default 20 seconds, setting).

A full benchmark file (25 rows) at `.claude/docs/design/benchmarks/raid-recap.md` is owed before S3 starts (not written here).

## 3. Stat ledger

"Exists" means a record or count exists today. "Per stream" means it can be cut to one stream window.

| Stat | Source file:line | Exists | Per stream |
|---|---|---|---|
| Stream start and end time | server/src/NomNomzBot.Domain/Stream/Entities/Stream.cs:45,47 | yes | yes |
| Stream duration | derived from the two lines above; live uptime in DashboardStatsDto.cs:78-79 | yes | yes |
| Peak viewers | Stream.cs:54 (folded by StreamStatusPollingService.cs:222) | yes | yes |
| Average viewers | none | no | no |
| Current viewers | DashboardStatsDto.cs:31-32 | yes | live only |
| New followers | event journal `FollowEvent`; daily total ChannelAnalyticsDaily.cs:28 | yes | derive from journal window |
| New subs, resubs, gift subs (count) | journal events; daily total ChannelAnalyticsDaily.cs:29; fold at ChannelAnalyticsDailyProjection.cs:120-126 (all three kinds add 1 to one number) | yes | derive; daily number mixes kinds |
| Split of new / resub / gift | journal types in TwitchChannelEventLogProjection.cs:51-53 | yes | derive from journal |
| Gift subs: gifter name and count | GiftSubscriptionEvent.cs:26,29,35,38,41 (anonymous flag at :38) | yes | derive from journal |
| Bits total | ChannelAnalyticsDaily.cs:30; fold at ChannelAnalyticsDailyProjection.cs:135-136; CheerEvent.cs:33 | yes | derive from journal |
| Top cheerers | CheerEvent.cs:27,30,33; widget top_cheerers.vue:10-19 (in-widget running total) | yes | derive from journal |
| Raids in (who, viewers) | RaidEvent.cs:21-30; log row TwitchChannelEventLogProjection.cs:56 | yes | derive from journal |
| Redemptions (count) | ChannelAnalyticsDaily.cs:32; Redemption.cs:30,33,38 (title, cost, time) | yes | yes (RedeemedAt window) |
| Songs played | TrackChangedEvent.cs:19-34; MusicHistoryReader.cs:34 (GetRecentAsync) | yes | derive from window (not checked: whether GetRecentAsync filters by time) |
| Songs requested | ChannelAnalyticsDaily.cs:33 | yes | daily only |
| Top song requesters | MusicHistoryReader.cs:84 | yes | not checked |
| Chatters (unique) | ChannelAnalyticsDaily.cs:25; ChannelChatterDay.cs:46 (LastStreamId) | yes | yes via LastStreamId |
| Chat messages | ChannelAnalyticsDaily.cs:26; DashboardStatsDto.cs:74-75 (session since bot join) | yes | derive from journal window |
| Top chatters (names) | WatchSession.cs:34 (MessageCountInSession, with StreamId at :29) | yes | yes |
| New chatters (first time in channel) | no stored flag; AccountRisk.cs:88 is a spam signal, not a stat | no | no |
| Commands run | ChannelAnalyticsDaily.cs:31; DashboardStatsDto.cs:70-71 | yes | derive |
| Games played | ChannelAnalyticsDaily.cs:36 | yes | daily only |
| Follower and subscriber totals now | DashboardStatsDto.cs:36,40 | yes | live read |

Gaps: average viewers, new chatters, an exact per-stream bits and subs ledger. Section 4 closes the first and third. New chatters stays out of v1 (not-doing, no stored flag).

Privacy: chatter names appear only for people who gave a public Twitch name in chat. Lists show thanks (gifters, cheerers, raiders, top chatters), never a moderation list.

## 4. Design

One system widget, `raid_recap`, shown full scene (1920x1080 browser source). It has two layouts. The `layout` setting picks one. Both layouts show the same data from the same API call.

Stoney, verbatim, 2026-11-02: "this is an issue tho, both because we have my personal after stream report being forced upon everyone and also that my logo does not show in the downloaded image. this needs to be a more general default with a scrolling list like many streamers have as their end screen. this should be an easy to edit default overlay."

Benchmark rows 1, 2 and 4 (Streamlabs End Credits, Streamer.bot Credits, StreamElements) all show a vertical list of names by group. The default layout now does the same.

### 4.1 The default: `credits`

The screen has two parts.

1. A fixed header. It shows the channel avatar (if the channel has one), the title, the channel name, the date and the time live.
2. A credits roll below it. The roll is one column of sections. Each section is a heading and a list of names.

The sections, in this order. A section with no data is gone.

1. Top chatters, with counts.
2. Subscriptions: gifters with their counts, then people who subscribed themselves.
3. New followers.
4. Raids in, with viewers.
5. Redemptions.
6. Song requests.
7. Bits.
8. Top commands.
9. The hype train line, only when a train ended during the stream.
10. The thank-you line, which closes every pass.

How it moves:
- The column rolls upward at a steady speed and loops. The loop is the same column twice, so no jump shows.
- `rollSeconds` sets the time of one pass. Default 40. The value is held between 10 and 300.
- A short list still rolls. A gap follows the list before the loop starts. The screen is never static.
- `prefers-reduced-motion` stops the roll. The sections show as a plain list that the viewer scrolls by hand.
- `roll` turned off holds the top of the list still. The dashboard preview and the downloaded PNG use this. The PNG is a still of the header and the first screenful.

How it looks:
- A neutral dark background. White text. No cards.
- One accent color, on one line: the time live. Nothing else uses it.
- The avatar is a circle. No rounded box sits inside another, so the concentric radius rule has nothing to break.
- No buttons. The overlay is not interactive.

### 4.2 Settings

Every visible word is a label key. Every look knob is a setting with a default in the catalogue and a title in the settings editor. No number is hidden in the code.

| Setting | Default | What it does |
|---|---|---|
| `layout` | `credits` | `credits` is the rolling list. `grid` is the card grid of section 4.4. |
| `holdSeconds` | 60 | How long the recap stays, then it fades. |
| `rollSeconds` | 40 | One pass of the roll, 10 to 300 seconds. |
| `roll` | on | Off holds the first screenful still. |
| `hueByDay` | off | On: the color is the day-of-month rainbow (31 steps). Off: one neutral color. |
| `accentColor` | empty | The accent color. Empty uses the neutral color. |
| `timeZone` | empty | An IANA zone name. Empty uses the viewer's own time zone. |
| `showSubs`, `showRaids`, `showChatters`, `showSongs`, `showBits`, `showFollowers`, `showRedemptions`, `showTopCommands` | on | One switch per section. |
| `metrics` | all | The numbers the widget reads. |
| `labels` | English words | The words on the screen. |

The default `thanks` line is general: "Thanks for watching! You spent {duration} with us." A channel that wants its own words sets the `thanks` label in its own settings. The words "coding, tunes and vibes" belong to Stoney's channel only.

A stored widget with no `layout` key gets `credits`. This is the intended new default for every channel.

### 4.3 How to edit it

The widget file is small and has five parts, each with one short comment: settings, data, sections, cards, styles. To change the words, change a label. To change the look, change a setting. To change the type sizes, change the variables at the top of the credits styles.

### 4.4 The `grid` layout (Stoney's personal look)

Stoney's own recap stays available as `layout: grid`, with `hueByDay` on and `timeZone` set to `Europe/Amsterdam`. Nothing in it was removed. Stat cards sit in a 12-column grid, grouped by importance:

1. Headline row: duration, peak viewers, messages, commands run.
2. Data cards: subscriptions, raids, chatters, songs, bits, followers, redemptions, top commands.

Rules for the card look: shadcn new-york tokens, concentric radius, one accent only on the headline row. No buttons (it is an overlay).

An empty card is hidden, not shown as zero with a made-up note. A stat the bot could not read shows a dash.

Timing: appears on the "Raid committed" signal. Holds `holdSeconds`. Then fades. A new stream clears it.

Nothing on the screen asks to subscribe or follow.

### 4.5 Owner feedback on the preview (2026-10-16)

This history shaped the `grid` layout.

Stoney, verbatim: "Some small changes for the end credits like who subbed themselves, a top leader board for what commands and such bit it's nice. It does not need to be static, so use scrolling lists that repeat to your hearts content"

- Add a list of the people who subscribed themselves (not gifted), by name.
- Add leaderboards: the most-used commands, and similar top lists.
- The screen moves: long lists scroll and loop, end-credits style. The fixed grid above becomes the frame; lists inside it scroll and repeat.

Stoney, verbatim, on preview v2: "no, the person who gifted and the amount, and then each user who subscribed themselves. music is a top 5, not individual titles, just user. you are trying to fit too much into this page now". And: "please use CET" (shown as local Amsterdam time; CEST in summer).

- Subscriptions card: each gifter with their gift count, then each person who subscribed themselves. Gift recipients are not listed.
- Music card: top 5 requesters by request count. No song titles.
- Fewer blocks: one card per topic, no second list inside a card.
- A list only scrolls when it is longer than its card.

Stoney, verbatim: "can you make it a bit more on brand with my overlay?" and "can we pick a rainbow color for 31 days and pick the color of the current stream day?"

- The look copies the channel's own Leaderboard and Logo badge widgets: one hue `--base` with five shades (`--color-100` to `--color-900`), the 45-degree see-through card gradient with blur, the same font.
- The hue is fixed per stream, not animated: `(day - 1) * 360 / 31` degrees, where `day` is the day of the month the stream started (Amsterdam time). Day 1 is red; day 15 is green.

Stoney, verbatim, on preview v4 (avatar watermark, bottom-left of the Subscriptions card): "this needs to be more dynamic/fluid and react according to what happened every stream. i don't get 22 subs every stream. i like it but it may needs some fluid behavior. this also needs to be generated at the end of the stream live on my obs scene"

- Fluid layout: the grid is built from the blocks that have data this stream. Empty blocks are gone and the others grow to fill the space. A quiet stream (no subs, no raids) still fills the screen without gaps; a busy one scrolls its long lists.
- Card size follows content weight: a block with many rows gets more space than a block with one.
- The channel avatar is a faint watermark in the bottom-left of the first tall card. (Replaced on 2026-10-20, see below.)
Stoney, verbatim, 2026-10-20: "i want my avatar to show up always in the left bottom card"

- The bottom-left grid cell is always the streamer card: the channel's real Twitch profile image, large, with the channel name. It is one of up to 12 grid cells (4 x 3), so no data block is dropped while a cell is free (8 data blocks plus the streamer card are 9 cells); blocks with no data still drop out and the rest grow to fill the row.
- The grid has 12 layouts by cell count (1 to 12): 1, 2 and 3 cells are one row; 4 is 2 over 2; 5 is 3 over 2; 6 is 3 over 3; 7 is 4 over 3; 8 is 4 over 4; 9 is 3/3/3; 10 is 4/3/3; 11 is 4/4/3; 12 is 4/4/4. The streamer card is the first cell of the last row in every one. The old tall card is gone.
- The image is loaded with `crossorigin="anonymous"` so a PNG export of the recap is not tainted.

Stoney, verbatim, 2026-10-20: "the stream report was nice but it needs to show longer, at least 60 seconds, that leaves 30 seconds for my default ending scene."

- `holdSeconds` defaults to 60. The raid countdown is at least 90 seconds, so the recap holds 60 s and the ending scene keeps the last 30 s.
Stoney, verbatim, right after: "i want to trigger this as my ending scene triggered by the !raid command"

- Trigger: the `!raid` command. Its raid commit pipeline (§7) shows the recap as the ending scene, built live from that stream's data. No stream-offline trigger.

## 5. API

New read endpoint, additive: `GET /api/v1/dashboard/{channelId}/stream-recap?streamId=` next to `DashboardController.cs:98` (`stats`). It returns `StreamRecapDto`. Default `streamId` is the latest stream, ended or live. The numbers are counted from the event journal and tables in the Stream window (`StartedAt` to `EndedAt`, or now). The journal has no stream id (EventJournal.cs fields at :27-77), so the window is by time.

DTO fields: `stream` (id, start, end, durationSeconds, peakViewers, title, game), `followers`, `subs` (`new`, `resub`, `gift`, `total`), `giftSubs` (list of gifter display name and count, anonymous merged as "Anonymous"), `bits` (total, top list), `raidsIn` (list), `redemptions` (count, top titles), `songs` (count, list), `chat` (messages, uniqueChatters, topChatters), `commandsRun`. Each list is capped (default 5).

Stoney, verbatim (2026-10-17): "all those hand made endpoints... can we not get something simpler like one endpoint that you can ask for any metric of today's stream?"

Decision: this replaces the single-purpose recap endpoint. One endpoint `GET /api/v1/dashboard/{channelId}/stream-stats?streamId=&metrics=a,b,c` (default: latest stream, all metrics). Each metric is one class implementing `IStreamMetric` (key, typed result, compute over the stream window), registered in DI. A new metric is a new class, never a new endpoint. The response maps each requested key to its typed result; OpenAPI describes every metric shape, so no client sees `unknown`. An unknown key is a 400 naming the key. The recap widget and the `show_raid_recap` action request the metric list from the widget settings.

Stoney, verbatim: "if we can fold this into the api and sdk as a single call with all the options that would be way cleaner than adding more and more endpoints and extra sdk calls"

- SDK: one call, `NomNomz.data.streamStats({ stream?, metrics })` for widgets and the same shape as `NomNomz.api.stats.stream(...)` for scripts, both generated in `SdkRuntimeSurface.cs`. The return type is `Pick<NnzStreamMetricMap, K>` over the requested keys, so a wrong key is a type error. A new metric extends the map; it never adds an SDK method.

Contract rule: land the Kotlin DTO and `server/openapi/v1.json` change in the same commit as the endpoint (CLAUDE.md, KMP contract).

## 6. Widget

- New file `server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/raid_recap.vue`, a compiled Vue SFC like `now_playing.vue` and `top_cheerers.vue`.
- New entry in `FirstPartyWidgetCatalogue.cs` and in `SystemSurfaceNaturalKeys` (channel-owned system surface, provisioned by `IWidgetService.EnsureSystemWidgetAsync`, WidgetService.cs:255). It is not a gallery item.
- Settings: `holdSeconds`, block toggles, `accentColor`. Defaults in the catalogue and the schema in `WidgetSettingsSchemaProvider.cs`.
- Data: the widget receives the full `StreamRecapDto` as the data of one hub event, `raid_recap.show`, sent through `IWidgetEventNotifier.SendWidgetEventAsync` (IWidgetEventNotifier.cs:20). It never computes numbers itself, so the numbers cannot drift from the API.
- Widget test samples in `WidgetTestSamples.cs` may carry fake data for the gallery preview only, as today (WidgetTestSamples.cs:40).

## 7. Pipeline step

The existing `widget_event` action (WidgetEventAction.cs:25-80) already pushes an event to a widget. It needs a `data` payload, and the payload must be built at run time. Plan: a new action `show_raid_recap` that builds `StreamRecapDto` for the channel's latest stream and sends `raid_recap.show` to the `raid_recap` system widget. It is fail-closed like `widget_event`: if the widget is not open in a browser source, it returns a typed failure and does not throw.

Seeder: `RaidCommitFlowSeeder.BuildSteps()` (RaidCommitFlowSeeder.cs:181-194) gets `show_raid_recap` as the FIRST step, before `obs_streaming stop`. Reason: the stop step ends the broadcast, so the recap must go out first. `ContinueOnError: true`, so a missing widget never blocks the stop or the raid message.

Existing channels: the seeder skips any channel already wired (RaidCommitFlowSeeder.cs:86-99). A new platform content version and a migration-free upgrade path adds the step to channels that still carry the untouched seeded pipeline only. A streamer's own edited pipeline is never touched. Because the seeder text and the platform payload share `BuildSteps()` (RaidCommitFlowSeeder.cs:156), one edit covers both.

Open point for Stoney (not blocking): a stream ending right after the raid may cut the screen. Hold time and the OBS stop timing are in one pipeline, so the streamer can add a wait step. v1 does not add one.

## 8. Slices

Each slice is one vertical piece with a test that can fail for the right reason.

- S1 Recap read model and endpoint. `StreamRecapDto`, a service that counts from the journal and tables in the stream window, controller action, OpenAPI snapshot, Kotlin DTO. Done when: a test seeds a channel with one stream and known events (2 new subs, 1 resub, one gift of 3 by a named gifter, 500 bits, 1 raid of 12, 4 redemptions) and the endpoint returns those exact numbers and shapes; an event outside the window is not counted; a stream with no events returns zeros and empty lists; `ApiContractTest` passes.
- S2 Missing stats. Add average viewers (fold in `StreamStatusPollingService` beside PeakViewers) and per-stream top chatters from `WatchSession`. Done when: tests prove the average over three samples and the ordered top-chatters list; a migration lands in BOTH sets (Postgres and SQLite) with a migration check.
- S3 The widget. `raid_recap.vue`, catalogue entry, system-surface key, settings schema, translation keys in English and Dutch, empty-block hiding. Done when: a Vitest mount test renders every block from a fixture DTO, hides empty blocks, shows a dash for a missing stat, contains no subscribe text, and honors `holdSeconds`; `compileKotlinWasmJs` not needed (server widget).
- S4 Pipeline action and seeder. `show_raid_recap` action, first step in `RaidCommitFlowSeeder`, platform content version bump. Done when: a test runs the action and asserts the exact `raid_recap.show` event and payload reach the notifier; the seeder test asserts the new step is first, and that a customized pipeline is left unchanged.
- S5 Live proof on the dev box. A throwaway channel row (never a real channel), one fake raid-out event through the real hub, a screenshot of the browser source. Done when: the screenshot shows the real numbers matching the endpoint; the throwaway row is deleted and the delete confirmed by a read.
- S6 Ending scene (decided 2026-10-16, §4.5): `!raid` shows the recap as the ending scene. Covered by S4; the open point in §7 (hold before the OBS stop) is answered by the streamer's own wait step.

Not checked in this run: whether `MusicHistoryReader.GetRecentAsync` takes a time window; the exact current widget event names in `NnzWidgetEventMap`; the Streamer.bot and StreamElements page bodies in a real browser.

---

<!-- merged-from: design/2026-06-16-widgets.md | last change 2026-09-30 -->

# Widgets & Overlay Editor — Design

Source: design dialogue 2026-06-16 (decisions via Q&A). The widget system, in-app editor, OBS pipeline, and sharing model.

**Current state:** built. The authoritative specs are `spec/widgets-overlays.md` and `spec/widget-sdk.md`; this dialogue record is background only.

## Authoring
- **Frameworks the build accepts today:** **vanilla**, **React** and **Vue** — their pick, via a shared build pipeline (esbuild). Svelte is not accepted; the build returns an explicit error for it.
- **Vue SFC compile:** `.vue` files compile through a pooled Jint + `@vue/compiler-sfc` stage, then esbuild bundles the result. Node is not involved.
- **System widgets:** first-party system widgets carry per-channel edit and reset-to-default.
- **In-app editor:** VSCode-web (Monaco), compile-on-save — the same editor stack as the custom-command code tier (one editor investment). On desktop the editor is a native webview.

## Build + OBS pipeline
- **Server-side build:** on save the bot compiles the widget (esbuild) → on success **pushes a reload** to the OBS browser source via the **OverlayHub** (SignalR). Compile-on-save → live reload, no manual refresh.
- Build errors surface in the editor (validate-on-save), never silently.

## Live data
- Widgets receive events over the **OverlayHub** (SignalR) — the bot pushes **allowlisted** events (per the event-allowlist + message-parsing model). Widgets subscribe to the types they need.

## Serving
- **Self-host:** served from localhost (OBS on the same box) or the operator's tunnel for remote.
- **SaaS:** served from our edge; the browser-source URL carries an individual per-widget overlay token with a rotation grace window; the legacy channel token remains a fallback.

## Sharing — curated, verified, GitHub-sourced
- **First-party templates:** alerts, now-playing, chat, goal bars, etc. — fully trusted, one-click.
- **Verified community gallery:** users submit via a **GitHub link**; we **review + verify** before listing. GitHub source gives provenance + auditability (open, inspectable) + **version pinning** (pin to a commit/tag; re-verify on update — never auto-pull HEAD).
- **GitHub provenance:** each gallery item records its repo URL, pinned commit (and tag) and review status.
- **Trust tiers:** first-party (trusted) > verified-community (reviewed, pinned) > arbitrary/unverified (self-host-only, at the operator's own risk; not in the SaaS gallery).

## Safety (defense-in-depth)
- A widget runs in the streamer's own OBS, but even verified/shared widgets render under a **sane CSP + sandbox** — verification reduces risk, sandboxing contains the rest.
- Any user/remote content a widget renders flows through the same **XSS-zero token pipeline** as chat messages.

---
