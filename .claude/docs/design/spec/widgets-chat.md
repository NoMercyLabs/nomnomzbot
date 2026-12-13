# Widgets, overlays and chat

Widget and overlay system, chat decoration, the chat box and the chat client.

## widgets-overlays

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (§P.6–P.9, §A.2 `Channels.OverlayToken`); stack `2026-06-16-stack-and-dependencies.md`; defaults `2026-06-16-decisions-resolved.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **As-built file map** (paths relative to `server/src/`). The subsystem is built; this is where it lives.
> - **Domain** `NomNomzBot.Domain/Widgets/` — `Entities/` (`Widget`, `WidgetVersion`, `WidgetGalleryItem`, `WidgetGallerySubmissionEvent`); `Events/` (`WidgetConnectedEvent`, `WidgetDisconnectedEvent`, `WidgetLifecycleEvents` = build / settings / gallery-status events, `OverlayContentRetractedEvent`).
> - **Application** `NomNomzBot.Application/Widgets/` — `Services/` (`IWidgetService`, `IWidgetBuildService`, `IWidgetGalleryService`, `IWidgetEventNotifier`, `IOverlayRetractionNotifier`, `IOverlayPresenceRegistry`, `IRenderedAlertReplayer`, `IVueSfcCompiler`, `IWidgetDependencyAllowlist`, `IWidgetSettingsSchemaProvider`); `Dtos/` (`WidgetDtos`, `WidgetGalleryDtos`, `WidgetSettingsSchemaDtos`). `IWidgetService` takes `string` broadcaster/widget ids and parses them to `Guid` inside; the §3.1 listing keeps the `Guid` contract shape.
> - **Infrastructure** `NomNomzBot.Infrastructure/Widgets/` — `WidgetService`, `WidgetGalleryService`, `WidgetTemplateCatalogue`; `Persistence/` (EF configurations + `WidgetRepository`); `Bundling/` (`EsbuildWidgetBuildService`, `JintVueSfcCompiler`, `WidgetDependencyAllowlist`, `ProcessRunner`); `EventHandlers/` (`OverlayModerationRetractionHandler`, goal / supporter / voice-trigger widget handlers, `SystemWidgetSeedOnOnboardingHandler`); `PipelineActions/WidgetEventAction`; `Pipeline/WidgetOptionProvider`. Also `Content/Widgets/` (`FirstPartyWidgetCatalogue`, `FirstPartyWidgetCatalogueSeeder`, `WidgetSettingsSchemaProvider`) and `Overlays/` (`OverlayEventFeedHook`, `OverlayEventFilter`).
> - **Api** `NomNomzBot.Api/` — `Controllers/V1/` (`WidgetsController`, `WidgetGalleryController`, `WidgetTestEventController`, `OverlayController`); `Controllers/` (`OverlayHostController` = the `GET /overlay` browser-source page, `OverlaySdkController` = `/overlay/sdk.js`, `OverlayVueRuntimeController` = `/overlay/vue.js`, `OverlayTicketController` = `POST /overlay/ticket`); `Hubs/` (`OverlayHub`, `WidgetNotifier` + the `*NotifierAdapter` classes, `Clients/IOverlayClient`, `Dtos/HubResponseDtos`, `Overlay/` = ticket service, presence registry, connection throttle, `Broadcasters/` = widget alert and build-lifecycle handlers).
> - EF: `[VC:JSON]` Newtonsoft converters, no `HasColumnType("jsonb")` (re-verified against `WidgetConfiguration.cs` 2026-08-22); UUIDv7 ids.

### 1. Entities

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

#### 1.1 First-party catalogue (seeded)

**Nineteen** user-installable `WidgetGalleryItem` rows ship with the bot (the table below is the **only** source of the count — `dev-platform.md` and every other doc cite it, never a separate number), seeded idempotently by `FirstPartyWidgetCatalogueSeeder` (`ISeeder`, GLOBAL reference data, upsert by a stable natural key so a re-run adds nothing) from `Infrastructure/Content/Widgets/FirstPartyWidgetCatalogue.cs`. All rows: `TrustTier=first_party`, `ReviewStatus=verified`, `AvailableInSaaS=true`, `SubmitterUserId=null` (platform-owned), `InstallCount=0`. The two audio/alert surfaces the catalogue file still lists under the keys `alerts` and `tts_caption` are **not gallery items** — they are the channel-owned system surfaces of §1.2 and leave the installable catalogue (the file is trimmed to the nineteen below; the seeder provisions the §1.2 surfaces per channel instead).

**First-party provenance (schema delta).** First-party widgets ship their source IN-REPO (compiled from the in-repo widget source tree at build time — there is no static `web/` folder), not from GitHub. So for `TrustTier=first_party` the `GitHubRepoUrl` and `PinnedCommitSha` columns are NULL, and a new `SourceKind string(20) [VC:enum] = in_repo | github` discriminator on `WidgetGalleryItem` distinguishes them (community submissions = `github`, the seeded catalogue = `in_repo`). The seeder loads each item's `SourceCode` + default settings schema from its in-repo asset on seed; install and clone copy from there. Note this `SourceKind` column + the now-nullable `GitHubRepoUrl`/`PinnedCommitSha` are a delta to the locked schema's `WidgetGalleryItem` table (DOMAIN for widgets, §P.8) — added there too.

Each item declares a default settings schema (the config keys used to render its config form and validate overrides).

Event bindings are the `domain.action` names of `widget-sdk.md` §2.1 (one name per domain event across every platform connection).

| # | Name | key | Purpose | Binds | Config keys |
|---|---|---|---|---|---|
| 1 | Chat box | `chat_box` | live chat rendered from the DECORATED fragment tree (consumes `widgets-chat.md`: FFZ/7TV/BTTV emotes + badges) | `chat.message` | `theme`, `maxMessages`, `fadeAfterMs`, `showBadges`, `showEmotes`, `hideCommands`, `hideBots`, `fontFamily`, `background` |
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

**Dependency:** items `chat_box` (#1) and `emote_wall` (#10) consume the third-party-emote fragment tree from `widgets-chat.md` (decorated DTO). **Test:** each of the nineteen seeds as `TrustTier=first_party` + `AvailableInSaaS=true`, installs into a channel, and carries its declared config keys in the default settings schema; the seeder's key set equals this table's key set exactly (a test diff-asserts it).

#### 1.2 System surfaces (channel-owned, auto-provisioned — not gallery items)

A **system surface** is a channel-owned page that is never installed from the gallery: it is provisioned for every channel at channel creation (and on first use if missing), served like a widget (own SPA, own per-widget `Widget.OverlayToken`, see §1 Adjacent), configured from the page that owns it, and cannot be uninstalled — only disabled. The OBS page's **Required overlays** panel (`GET channels/{channelId}/overlays/required`, anchor `#required-overlays`) is the one place these surfaces are added to OBS; the Overlays list and the OBS browser-sources panel leave them out, and the owner pages link to the panel (Stoney: "we need one place for the mandatory overlays and not spread them all over, lets keep the user choice overlays at the overlay browser section and have the mandatory one on an easy to reach place that can be shown in an onboarding flow guide"). Three ship:

| Surface | Owner page | Behavior | Config |
|---|---|---|---|
| **Alert surface** | Alerts & Events (event responses) | **The one alert queue across every platform connection.** Renders every on-air alert an event response produces — `viewer.followed` / `viewer.subscribed` / `viewer.gifted` / `bits.cheered` / `channel.raided` / `supporter.*` (branched on `Kind`, `supporter-events.md`) — from Twitch, Kick, YouTube and X alike, strictly in order, one at a time. It consumes `IOverlayClient.WidgetEvent` pushes from the event-response engine; there is no per-platform alert page. | `events[]` (per-event enable), `sound`, `image`, `textTemplate`, `durationMs`, `minBits`, `minGiftCount`, `minAmount` |
| **TTS surface** | TTS page (`voice-sound.md` §6.2) | Holds the `<audio>` element for TTS. Consumes `IOverlayClient.TtsSpeak`; plays one utterance at a time from an **ordered audio queue** (AS-BUILT one `TtsSpeak` push = one utterance = one voice; multi-segment utterances are the S054 target, §7). Every utterance arrives as bot-synthesized audio (free Edge voices on the standard `self_host` plane, the channel's own key on `byok`) played by its `AudioUrl`; the browser's `speechSynthesis` is never used (the browser voice was retired 2026-10-05); an optional caption (speaking indicator + text) renders when `showText` is on. The former `tts_caption` gallery item is this surface. | `showText`, `voiceLabel`, `position`, `volume` |
| **Sound surface** | Sound clips page (`voice-sound.md`) | Sound plays on the **shared overlay audio bus**: the overlay SDK (`/overlay/sdk.js`) that every widget page loads holds the `<audio>` elements and handles `PlaySound` / `StopSound`, so a clip plays on whichever browser source is connected. **Single-clip rule (S-OBS-06, `75dd21483`):** a clip started with no `Handle` is the one "current" clip — starting another stops it first, so clips never stack. A clip with a `Handle` is its own independent slot, stopped only by that handle or by `StopSound(All)`. `POST /sound-clips/stop` (`sounds:write`) pushes `StopSound(All)`; with no overlay connected it reports `NOT_ATTACHED` instead of a silent no-op. | `volume` |

The Alert, TTS and Sound surfaces are each added to OBS once (one browser source per surface); every other on-air element is a gallery widget.

### 2. Domain events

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

#### 2a. Moderation retraction — deleted content leaves the screen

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

**Status.** Server push is built (S-RETRACT-a: `OverlayContentRetractedEvent`, `OverlayModerationRetractionHandler`, `IOverlayClient.Retract`, `RetractPayload`). Client honouring is built for the **TTS** surface only (`OverlaySdkController.cs:508` routes `Retract` to `retractTts`; commit 3af025ba6). Still **not built**: S-RETRACT-b (Chat + Alert) and S-RETRACT-d (Sound + custom-widget SDK). The table below is the obligation each surface must meet; only the TTS row ships today.

Every surface must honour it, and each surface's obligation is explicit:

| Surface | On retract |
|---|---|
| **TTS** | Stop playback **mid-sentence**, drop matching queued utterances (`voice-sound.md` §3.4a) |
| **Chat** | Remove the message node; remove all of the author's on removal by author |
| **Alert** | Cancel the alert if it is on-screen or queued |
| **Sound** | Stop a clip that this message triggered |
| **Custom widgets** | Receive the same event through the widget SDK (`widget-sdk.md`) and are expected to handle it; the SDK's chat/alert helpers do it automatically |

**Correlation is by `SourceMessageId`**, which every surface must retain on anything it renders
from a chat message — a widget that discards it cannot retract, so the SDK's helpers keep it.

Retraction is pushed on the **same connection** as the content it cancels, so it can never
overtake it. Retracting something already gone is a no-op, never an error.

### 3. Service interface(s)

Namespace `NomNomzBot.Application.Services`. All ids `Guid`. All returns `Task<Result<T>>` / `Task<Result>`. Implementations in `NomNomzBot.Infrastructure/Services/Application/`. Tenant-scoped queries go through the repository under the EF global filter; **no raw `DbContext` in controllers**.

#### 3.1 `IWidgetService` (EXTEND existing)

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

    // ── Runtime health ───────────────────────────────────────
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

##### Catalogue update and reset-to-default

An installed widget is a tracked copy of a gallery item; the platform never rebuilds it on its own.
- **Update available.** `WidgetDetail.GalleryUpdateAvailable` is true when the linked item's `SourceRevision` is greater than the widget's `InstalledSourceRevision`. The item's revision moves only when its `SourceCode` really changes (a first-party reseed with new in-repo source, or a community re-pin).
- **Customized.** `Widget.IsSourceCustomized(latestVersionNumber)` is true when the widget's newest `WidgetVersion` came after `CatalogueVersionNumber` (the channel saved its own source over the catalogue's). `WidgetDetail.IsCustomized` carries it. A catalogue update must never overwrite a customized widget on its own.
- **`POST /widgets/{widgetId}/update-from-gallery`** (`UpdateFromGalleryAsync`, `widget:write`) is BOTH the explicit "take the update" action and the "Reset to system default" action. It compiles the linked item's current source as a NEW `WidgetVersion` (compile-on-save; the channel's edited versions stay in history and rollback still reaches them), sets `CatalogueVersionNumber` to that version and `InstalledSourceRevision` to the item's revision. Settings and subscriptions the streamer changed are left untouched — only the source moves. Failures: `WIDGET_NOT_GALLERY_LINKED` (no `GalleryItemId`), `WIDGET_NO_SOURCE` (item has no source), `WIDGET_BUILD_FAILED` (the failed version is kept, the overlay keeps its previous code, and the call reports the failure instead of a reset that did not reach the stream).
- System surfaces (§1.2) use the same path: a per-channel edit is a new version, and reset-to-default re-pulls the catalogue source.

#### 3.2 `IWidgetBuildService` (esbuild compile boundary; multi-file project input)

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

#### 3.3 `IWidgetGalleryService` (NEW — global, curated/verified GitHub-sourced)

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

#### 3.4 `ILinkPreviewService` (NEW — OG-card + YouTube trust score for widget-rendered links)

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

### 4. DTOs / contracts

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

### 5. Controller endpoints

All under `[ApiVersion("1.0")]`, return `StatusResponseDto<T>` / `PaginatedResponse<T>`, inherit `BaseController`.

**Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the gate column's action key before the service call (403 `FORBIDDEN` when below). Rows marked `platform` are **Plane-C** (platform IAM) = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, …)`; the ASP.NET `[Authorize(Policy="<key>")]` policy-name **is** the permission key verbatim. The keys are seeded global `ActionDefinitions` (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Widget authoring is a **Moderator-default** management action (`609ae0fc2`: bot-internal tooling is reversible and auditable, so a Twitch mod manages it out of the box); a broadcaster may raise a floor via `ChannelActionOverride`. Reads (`widget:read`, `widget:version:read`) default to Moderator and may be lowered to VIP; the write keys (`widget:write`, `widget:compile`, `widget:rollback`, `widget:install`) default to Moderator and cannot be lowered. Gallery review is a **platform** action.

#### 5a. Tenant widget CRUD, project, versions — `WidgetsController` (as-built)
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

#### 5b. Public overlay routes — `OverlayController`, `OverlayTicketController`, host page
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

#### 5c. Global gallery — `WidgetGalleryController` (NEW)
`[Route("api/v{version:apiVersion}/widget-gallery")]`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | `GalleryListRequest` (query) + `PageRequestDto` | `PaginatedResponse<GalleryItemSummary>` | anonymous (verified+SaaS-available only) |
| GET | `/{galleryItemId}` | — | `StatusResponseDto<GalleryItemDetail>` | anonymous |
| POST | `/` | `SubmitGalleryItemRequest` | `StatusResponseDto<GalleryItemDetail>` (201) | authenticated (any authenticated user submits) |
| POST | `/{galleryItemId}/review` | `ReviewGalleryItemRequest` | `StatusResponseDto<GalleryItemDetail>` | platform · `gallery:review` (seeds as an `IamPermission`, category `Iam`) |
| POST | `/{galleryItemId}/pin` | `UpdatePinRequest` | `StatusResponseDto<GalleryItemDetail>` | platform · `gallery:review` (seeds as an `IamPermission`, category `Iam`) |

> **Tenant resolution:** `channelId` route segment resolves `BroadcasterId Guid` via the existing tenant middleware; service calls receive the resolved `Guid`, never the raw route string. Cross-tenant access is denied by the EF global filter + RLS (SaaS).

### 6. Pipeline actions

One action — overlays are pushed from pipelines (alerts/now-playing). Folder `NomNomzBot.Infrastructure/Pipeline/Actions/`, implementing the **single canonical `ICommandAction`** owned by `commands-pipelines.md` §3.13 (`string Type` + `Category`/`Description`; `Task<ActionResult> ExecuteAsync(ActionContext context, CancellationToken ct)`); config DTO in `NomNomzBot.Application/Contracts/Pipeline/`.

| Type string | Config DTO | Behavior |
|---|---|---|
| `widget_event` | params (no typed config DTO): `widget_id` (owned id, ULID or GUID, decoded by `OwnedIdCodec`; picker field kind `Widget`), `event_type` (text, required), `data` (optional JSON object) | Pushes one `WidgetEventDto(widgetId, eventType, data)` to the target widget's group via `IWidgetEventNotifier.SendWidgetEventAsync`. Values are template-resolved by the engine before the action runs. `data` is materialized to a plain CLR graph (dictionaries, lists, primitives) so it round-trips over the MessagePack hub protocol. **Fail-closed, typed `ActionResult.Failure`, no push, no throw:** `widget_id` missing or undecodable, `event_type` blank, or the widget not found or disabled in the executing tenant (`GetAsync` is tenant-scoped, so another channel's widget reads as not found). **Not built:** config-time validation of `event_type` against `IAutomationEventRegistry` (an unknown name is a run-time no-op the widget ignores) and server-side XSS sanitization of `data` — text safety rests on the Vue runtime escaping interpolations. |

(Reload/settings pushes are **not** pipeline actions — they are service-internal side effects of compile/update.)

### 7. DI registration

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

**TTS utterance payload (`Hubs/Dtos/HubResponseDtos.cs`, as-built):** the `TtsSpeak` push DTO is **owned here** (the `IOverlayClient` contract lives in this subsystem) and **consumed by the system TTS surface** (§1.2; dispatch rules in `voice-sound.md` §3.4/§6.2). AS-BUILT one `TtsSpeak` push is ONE utterance with ONE voice — a single `Text`, not a segment array.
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

##### S054 target — multi-segment utterances (NOT built)

S054 (`SHORTCOMINGS-EXECUTION-PLAN.md`) replaces the single `Text`/`VoiceId`/`Provider` with an ordered segment array, so ONE push carries an utterance whose parts use different voices; the surface enqueues the utterance and plays its segments back-to-back (every segment plays by its `AudioUrl`; the bot synthesized it on `self_host` or `byok`). The `voice-sound.md` request side (`TtsSegment` list, per-segment voice mode) is already written against this target shape.
```csharp
// TARGET shape — not the shipped record above
public sealed record TtsSpeakPayload(
    Guid BroadcasterId,
    IReadOnlyList<TtsSpeakSegment> Segments,  // ordered; played back-to-back as one utterance
    string? CueId,
    TtsSpeakOptions? Options);

public sealed record TtsSpeakSegment(string Text, string VoiceId, string Provider, string? AudioUrl);
```

**Sound-clip payloads (`Hubs/Dtos/HubResponseDtos.cs`):** `PlaySound` / `StopSound` are **owned here** and **consumed by `voice-sound.md` `play_sound`/`stop_sound`**. The overlay SDK holds the `<audio>` elements on the shared audio bus (§1.2 Sound, single-clip rule S-OBS-06).
```csharp
public sealed record PlaySoundPayload(
    string PlaybackUrl,             // tokened, overlay-fetchable clip URL (ISoundClipStore)
    int Volume,                     // effective output volume (0–100)
    string? Handle);                // optional name: an independent slot a targeted stop_sound can stop

public sealed record StopSoundPayload(
    string? Handle,                 // stop this named clip
    bool All);                      // true = stop the current clip and every handled clip
```

### 8. Dependencies (stack-doc libs)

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

### 9. Decisions (resolved)

1. **Widget authoring role — `Moderator` default (management plane).** Create/update/delete/compile/rollback/install (`widget:write`, `widget:compile`, `widget:rollback`, `widget:install`) default to `Moderator` (`609ae0fc2`: bot-internal tooling is reversible and auditable); reads (`widget:read`, `widget:version:read`) default to `Moderator` and may be lowered to `Vip`. A broadcaster may RAISE any of them via `ChannelActionOverride` (no signature change); the write keys cannot be lowered below `Moderator`.
2. **esbuild execution form — out-of-process CLI binary.** `EsbuildWidgetBuildService` shells out to a bundled `esbuild` CLI binary behind `IWidgetBuildService` (matches design §"server-side build (esbuild)"). The interface is stable regardless of runner, so the binary's path/runner is supplied from config (lite + SaaS) per §7.

## chat-decoration

**Status:** Implementable — decision-complete.
**Area:** Chat — server-side message decoration (BTTV / FFZ / 7TV emotes, badges, cheermote images, mentions, link previews).
**Conventions:** Clean Architecture, `NomNomzBot.*` namespaces, file-scoped namespaces, `Nullable` on, explicit types (never `var`), `async` all the way, `Result<T>` over throw/null, UUIDv7 keys, PolyForm Noncommercial header on every file, CSharpier-formatted, `TreatWarningsAsErrors`. Newtonsoft for provider JSON. Tests prove the fragment-tree shape, not non-null.

> **Decided architecture (do not re-derive).** Decoration is **server-side** and **enrich-and-emit** — it never persists chat. The pipeline: EventSub `channel.chat.message` → `ChatMessageReceivedEvent` (Twitch already gives text / emote / cheermote / mention fragments) → tokenize text fragments to words → enrich with third-party emotes → attach badge/cheermote images, mention colors, and an optional link/OG preview → emit **one** enriched `DashboardChatMessageDto` over the existing `DashboardHub` chat flow. The client only renders; it never fetches emotes.

### 0. Pipeline & insertion point

The single chokepoint where every inbound message becomes the client DTO is `ChatMessageBroadcastHandler`
(`Api/Hubs/Broadcasters/DashboardBroadcastHandler.cs`), the `IEventHandler<ChatMessageReceivedEvent>` that maps the
event → `DashboardChatMessageDto` and calls `IDashboardNotifier.SendChatMessageAsync`. Decoration is inserted there:

```
ChatMessageReceivedEvent
  → IChatMessageDecorator.DecorateAsync(evt)        // thin orchestrator — seeds the context, runs the adapter chain
       seed ChatDecorationContext from evt.Fragments (Twitch-native: text/emote/cheermote/mention; emotes Provider=Twitch)
       then run the ordered IChatDecorationAdapter chain, each gated by AppliesTo (the streamer's rules):
         10 ExplodeText · 20 ThirdPartyEmote (7TV→BTTV→FFZ word match) · 30 TwitchEmoteUrl · 40 Badge ·
         50 Cheermote · 60 MentionColor · 70 LinkPreview (gated) · 80 ImplodeText · 90 HtmlFragment (gated)
  → DecoratedChatMessage (enriched fragments + badges)
  → ChatMessageBroadcastHandler maps it to DashboardChatMessageDto → SignalR
```

Decoration is best-effort: any provider/cache/HTTP failure degrades to the un-enriched fragment (the message is never
dropped or delayed on a provider error). The decorator reads only from `ICacheService`; it never makes a provider HTTP
call on the chat hot path (that is the refresh worker's job, §3.6).

### 1. Entities & persisted state

**No new persisted tables, no new columns — this subsystem is enrich-and-emit.** It owns nothing in the locked schema.

| Concern | Where it lives | Schema ref |
|---|---|---|
| Chat messages | **Not persisted by this subsystem.** Decoration runs on the wire, never into the DB. | `G.1 ChatMessages` (untouched) |
| Per-channel toggles | `ChannelFeature` rows — `FeatureKey` ∈ `use_bttv`, `use_ffz`, `use_7tv`, `use_link_preview`, `use_chat_html` (`string(50)`, fits) | `P.x ChannelFeature` (existing; data only) |
| Resolved emote / badge / cheermote sets | `ICacheService` (L1 self-host, L1+L2 SaaS) — **not the DB** | — (cache keys in §7) |
| Enriched fragment tree | Value object `ChatMessageFragment` (extended, §4) + wire DTO `ChatFragmentDto` (extended, §4) — serialized into the SignalR DTO, never a column | — |

**Schema note (must reconcile, not introduced here):** the live `ChatMessage` entity (`Domain/Chat/Entities/ChatMessage.cs`)
diverges from locked `G.1 ChatMessages` — it keys on a `string(255)` Twitch message id with an inline `UserId string(50)`,
whereas `G.1` specifies `bigint Id` + `TwitchMessageId` + a surrogate `AuthorUserId guid`. This subsystem does **not**
persist chat, so it does not depend on the resolution, but the divergence is flagged for the owning chat/persistence slice.

### 2. Domain events

- **Consumes** `ChatMessageReceivedEvent` (`Domain/Chat/Events/`) — the existing hot-path event. Decoration is a transform in
  the broadcast handler, not a new subscriber, so it does **not** add a second handler that re-reads the message.
- **No new domain events.** Set-refresh is internal to the worker (§3.6); it publishes nothing.

### 3. Service interfaces (full signatures)

#### 3.1 `IChatMessageDecorator` + `IChatDecorationAdapter` — NEW (`Application/Chat/Services/`)

```csharp
public interface IChatMessageDecorator
{
    // Best-effort: never throws on a provider/cache miss; returns the message with whatever enriched.
    Task<DecoratedChatMessage> DecorateAsync(ChatMessageReceivedEvent message, CancellationToken ct = default);
}

// Every decoration step is a pluggable ADAPTER. Adding a provider, a new enrichment, or any future concern = drop in ONE
// new adapter class — it self-registers (AddImplementationsOf) and slots into the chain by Order. No orchestrator edit.
public interface IChatDecorationAdapter
{
    int Order { get; }                                                  // pipeline position (gaps of 10 leave room)
    bool AppliesTo(ChatDecorationContext context);                      // cheap gate (feature flag / standing / content)
    Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default);  // mutate in place, best-effort
}
```

Impl `ChatMessageDecorator` (`Infrastructure/Chat/`) is a **thin orchestrator** that owns no enrichment logic: it seeds a
mutable `ChatDecorationContext` (the fragment list + badge list + the channel's resolved rules) from the event, then runs
the **discovered, ordered chain of `IChatDecorationAdapter`** — each step gated by its own `AppliesTo`, each best-effort (a
throwing adapter is skipped, the message still emits). The seeded adapters (`Infrastructure/Chat/Adapters/`, all
`IChatDecorationAdapter`): `ExplodeTextAdapter` (10) → `ThirdPartyEmoteAdapter` (20, fans out to the
`IThirdPartyEmoteProvider` registry §3.2, gated per provider by `use_bttv`/`use_ffz`/`use_7tv`) → `TwitchEmoteUrlAdapter`
(30) → `BadgeAdapter` (40) → `CheermoteAdapter` (50) → `MentionColorAdapter` (60) → `LinkPreviewAdapter` (70, gated by
`use_link_preview` + standing) → `ImplodeTextAdapter` (80) → `HtmlFragmentAdapter` (90, gated by `use_chat_html` +
sender standing). The interfaces in §3.3–§3.5 are the adapters' internal helpers.

`HtmlFragmentAdapter` (`Infrastructure/Chat/Adapters/`) renders a Subscriber-and-above sender's inline HTML as a sanitised
`html` fragment. It is opt-in per channel (`use_chat_html`, default **off**) and gated on `SenderHasPreviewStanding` (sub, VIP,
moderator or broadcaster). It runs after `ImplodeTextAdapter`, so text runs are coalesced and emotes resolved: first it
looks for a tag that spans several fragments (e.g. `<marquee>` around emotes) and stitches that run into one HTML string
(text raw, each emote an `<img>`); otherwise it converts each standalone `text` fragment that is HTML on its own. Every
built string passes through `ChatHtmlSanitizer` (allow-listed tags, https-guarded urls) before it becomes the fragment
text — nothing unsanitised is ever emitted.

Chat HTML never carries `audio`, `video`, `source` or `track`, and nothing that runs code (handlers, script urls, data
urls, svg or math). The dashboard runs the same rules again in the browser (`dashboard/src/lib/html.ts`). Owner,
2026-10-14: "audio and video are reserved for orchestrated events made by us or the bot user, chat must NEVER be able to
inject unwanted code anywhere. that is why the html is heavily sanitized"

#### 3.2 `IThirdPartyEmoteProvider` — NEW (`Application/Chat/Services/`)

```csharp
public interface IThirdPartyEmoteProvider
{
    EmoteProvider Provider { get; }                                            // Bttv | Ffz | SevenTv
    Task<Result<IReadOnlyList<ChatEmote>>> GetGlobalAsync(CancellationToken ct = default);
    // login vs id is provider-specific (FFZ uses login, BTTV/7TV use the Twitch broadcaster id) — both are passed.
    Task<Result<IReadOnlyList<ChatEmote>>> GetChannelAsync(string twitchBroadcasterId, string broadcasterLogin, CancellationToken ct = default);
}
```

Three impls in `Infrastructure/Chat/Providers/`: `BttvEmoteProvider`, `FfzEmoteProvider`, `SevenTvEmoteProvider`. They are
discovered as `IThirdPartyEmoteProvider` impls and resolved through `IThirdPartyEmoteProviderRegistry` (NEW, indexes by
`Provider`) — never a `switch`. Each maps its raw JSON (Newtonsoft) to `ChatEmote` (§4) with `Provider` set to its own provider.

#### 3.3 `IChatBadgeResolver` — NEW (`Application/Chat/Services/`)

```csharp
public interface IChatBadgeResolver
{
    // Resolves a message's badges (set_id + version id) to image URLs from the cached global+channel Helix badge sets.
    Task<IReadOnlyList<ResolvedChatBadge>> ResolveAsync(Guid broadcasterId, IReadOnlyList<ChatBadge> badges, CancellationToken ct = default);
}
```

#### 3.4 `ICheermoteResolver` — NEW (`Application/Chat/Services/`)

```csharp
public interface ICheermoteResolver
{
    // prefix+bits+tier (from EventSub) → the tier's animated/static image URL set (from cached Helix bits/cheermotes).
    Task<CheermoteImage?> ResolveAsync(Guid broadcasterId, string prefix, int bits, int tier, CancellationToken ct = default);
}
```

#### 3.5 `ILinkPreviewService` — NEW (`Application/Chat/Services/`)

```csharp
public interface ILinkPreviewService
{
    // OpenGraph fetch via the SSRF-hardened "egress-allowlisted" client; null on non-preview or failure.
    Task<Result<LinkPreview?>> FetchAsync(Uri url, CancellationToken ct = default);
}
```

#### 3.6 `ChatDecorationRefreshService` — NEW background worker (`Infrastructure/Chat/Jobs/`)

`: BackgroundService` (auto-discovered by `AddHostedWorkers`). Keeps `ICacheService` warm:

- **Global** emote sets (per provider) + global Helix badges + bits/cheermotes — refreshed on startup and every **6 h**.
- **Per-channel** emote/badge/cheermote sets — refreshed on `stream.online`, every **5 min while live** (the staleness window
  for a newly-added emote), and **lazily** the first time a message arrives for a channel whose set is absent from cache (a
  single guarded fetch). The cache TTL (§7) is the stale **ceiling**, not the cadence — the worker re-warms before expiry, so
  a cache hit is always fresh-enough.
- All fetches go through the resilient named client (§7); a failure keeps the **last-good** cache entry (stale-OK, never wiped),
  empty only if there has never been a successful fetch — the worker never throws into the host.
- **Near-instant sync (future, drop-in):** a `SevenTvLiveSyncAdapter` may subscribe to the 7TV EventAPI (one shared WebSocket,
  `emote_set.update` per live channel) to push-invalidate a channel's 7TV cache the instant the streamer changes their set,
  cutting the staleness window to seconds for the dominant provider. It plugs in as another refresh source behind the existing
  interfaces — not v1-blocking (§9·13).

#### 3.7 `IFeatureService` — as built (`Application/Platform/Services/`)

The single-flag accessor exists as built. Its name and channel-id type differ from the first draft:

```csharp
Task<bool> IsFeatureEnabledAsync(string channelId, string featureKey, CancellationToken cancellationToken = default);
```

`channelId` is the channel Guid as a string; an unparseable id returns `false`. The impl reads the `ChannelFeature` row
(`Unique (BroadcasterId, FeatureKey)`) and returns `IsEnabled`; an absent row ⇒ `false` (fail-closed/off). It reports the
stored row only, with no per-key default.

The decorator does **not** call it per flag. `ChatMessageDecorator` resolves **all** decoration keys once per message from
`GetFeaturesAsync(broadcasterId)` into `ChatDecorationContext.EnabledFeatures`, and each adapter gates on
`EnabledFeatures.Contains(key)`. Defaults apply when a channel has no explicit toggle: `use_7tv`, `use_bttv` and `use_ffz`
default **ON**; `use_link_preview` and `use_chat_html` default **OFF**. The resolved set is cached per channel for 60 s
(`ChatDecorationRulesCacheKeys.Channel`), so a toggle takes effect within that window and the hot path never queries the
feature store per message.

#### 3.8 Sender paint (7TV)

A chatter's 7TV name-theme paint rides beside the fragment tree on the same broadcast path. It is not a decoration adapter and
not part of `DecoratedChatMessage`: `ChatMessageBroadcastHandler` resolves it per Twitch message and puts it on the wire DTO.

```csharp
// Application/Chat/Services/
public interface ISevenTvUserPaintResolver
{
    // The flattened paint the chatter wears; null when none, unknown to 7TV, or the lookup failed. Never throws.
    Task<ChatPaint?> ResolveAsync(string twitchUserId, CancellationToken cancellationToken = default);
}

public interface ISevenTvPaintCatalogue
{
    // The paint for a 7TV paint id (ULID); null when unknown or the catalogue could not load. Never throws.
    Task<ChatPaint?> GetAsync(string paintId, CancellationToken cancellationToken = default);
}
```

- `SevenTvUserPaintResolver` (`Infrastructure/Chat/Providers/`) reads the chatter's paint id from the 7TV v3 user endpoint
  `GET https://7tv.io/v3/users/twitch/{twitchUserId}` (`user.style.paint_id`) — the same endpoint the emote provider already
  calls, so the id costs no extra request. It caches hits **and** misses per chatter in `IMemoryCache` for 5 min, then asks the
  catalogue for the paint definition.
- `SevenTvPaintCatalogue` loads the **whole** paint catalogue in one request from the **v4 GraphQL** endpoint
  `POST https://7tv.io/v4/gql` (the v3 `cosmetics` route is gone) and answers from memory for 6 h. On a failed refresh it
  keeps the last catalogue, even stale or empty, and backs off for a full lifetime. `SevenTvPaintMapper` flattens a paint's
  layers and shadows.
- The result is `ChatPaint` (`Domain/Chat/ValueObjects/`): `Id`, `Name`, `BackgroundImage` (a CSS gradient or `url(...)`),
  `Color` (flat or image fallback), `TextShadow`, `IsImageOnly`. The wire mirror is `ChatPaintDto` on
  `DashboardChatMessageDto.Paint` — **absent** (null), never an empty object, when the chatter wears no paint.
- Twitch only: paints are a 7TV cosmetic tied to the chatter's Twitch id, so the handler resolves them only on the Twitch
  branch. A paint failure never costs the chatter their message.

### 4. DTOs / contracts (the discriminated-union fragment model)

The fragment is a union by `Type`: `text | emote | cheermote | mention | link | gif | html`. **Third-party emotes are not a separate
type — they become real emotes.** Twitch and BTTV/FFZ/7TV emotes share ONE `emote` fragment carrying a nested `ChatEmote`;
a `Provider` field names the source and the decorator fills `Urls`/`Animated`/`ZeroWidth` for all of them, so the client
renders any emote identically (KISS — this is how the legacy bot's decorator already works). Changes are additive on the
existing value object + wire DTO.

```csharp
// Domain/Chat/ValueObjects/ChatMessageFragment.cs — EXTEND (sealed, init-only)
//   Type ∈ "text" | "emote" | "cheermote" | "mention" | "link" | "gif" | "html"
//   (the shipped record is `sealed record ChatMessageFragment`, copied with `with { }` — never a field-by-field clone)
public sealed class ChatMessageFragment
{
    public required string Type { get; init; }
    public string? Text { get; init; }

    // emote — Twitch AND third-party are ONE shape; Provider names the source. The decorator fills
    // Urls/Animated/ZeroWidth so every emote renders the same way (a 7TV/BTTV/FFZ emote IS a real emote).
    public ChatEmote? Emote { get; init; }

    // cheermote (existing prefix/bits/tier) + resolved image (NEW)
    public string? CheermotePrefix { get; init; }
    public int? CheermoteBits { get; init; }
    public int? CheermoteTier { get; init; }
    public CheermoteImage? CheermoteImage { get; init; }

    // mention (existing) + resolved chat color (NEW)
    public string? MentionUserId { get; init; }
    public string? MentionUserLogin { get; init; }
    public string? MentionUserName { get; init; }
    public string? MentionColorHex { get; init; }

    // link (NEW)
    public string? LinkUrl { get; init; }
    public LinkPreview? LinkPreview { get; init; }

    // gif — Twitch's native chat GIF fragment (GIPHY-backed): the EventSub payload already carries a fetchable url,
    // so there is no resolve step. The fragment's Text is the caption.
    public string? GifId { get; init; }
    public string? GifUrl { get; init; }

    // html — no extra fields: Type = "html" and Text holds the ChatHtmlSanitizer-sanitised markup (HtmlFragmentAdapter, 90).
}

public enum EmoteProvider { Twitch, Bttv, Ffz, SevenTv }

// One emote shape for EVERY provider — the only emote model (Twitch emotes use it too). Urls keyed by scale
// "1".."4"; ZeroWidth (7TV overlay) lets the renderer stack this emote over the preceding one — false for the rest.
// SetId/OwnerId/Formats are populated for Provider=Twitch only.
public sealed record ChatEmote(
    EmoteProvider Provider,
    string Id,
    string Code,
    IReadOnlyDictionary<string, string> Urls,
    bool Animated,
    bool ZeroWidth,
    string? SetId = null,
    string? OwnerId = null,
    IReadOnlyList<string>? Formats = null);

public sealed record CheermoteImage(IReadOnlyDictionary<string, string> Urls, bool Animated, string ColorHex);
public sealed record ResolvedChatBadge(string SetId, string Id, string? Info, IReadOnlyDictionary<string, string> Urls);
public sealed record LinkPreview(string Host, string? Title, string? Description, string? ImageUrl);

// the decorator's output (Application/Chat/Dtos/)
public sealed record DecoratedChatMessage(
    IReadOnlyList<ChatMessageFragment> Fragments,
    IReadOnlyList<ResolvedChatBadge> Badges);
```

Wire DTO (`Api/Hubs/Dtos/ChatDtos.cs`): there stays ONE emote DTO — `ChatEmoteDto` gains `Provider`, `Urls`, `Animated`,
`ZeroWidth` (Twitch and third-party emotes are the same DTO); `ChatFragmentDto` gains `CheermoteImage`, `MentionColorHex`,
`LinkUrl`, `LinkPreview`, `GifId`/`GifUrl`; `ChatBadgeDto` gains `Urls`; `DashboardChatMessageDto` gains the optional `Paint` (`ChatPaintDto`, §3.8). Names stay camelCase to match the frontend `ChatMessagePayload`.

### 5. Controller endpoints

**No new controller or REST surface.** The five per-channel toggles flow through the **existing** `FeaturesController`
(`POST channels/{channelId}/features/{featureKey}/toggle`, gated `feature:write`; `GET …/features`, `feature:read`) using the
keys `use_bttv` / `use_ffz` / `use_7tv` / `use_link_preview` / `use_chat_html`. Decoration itself is a broadcast-path transform, not a request.

### 6. Pipeline actions

None. Decoration is not a pipeline action — it runs in the chat broadcast path, not the command/event pipeline engine.

### 7. DI registration

```csharp
// All auto-discovered (no manual lines) per backend-structure §D5:
//   IChatMessageDecorator, IThirdPartyEmoteProviderRegistry, IChatBadgeResolver, ICheermoteResolver,
//   ILinkPreviewService  → I{X}Service convention scan
//   the 9 *Adapter classes → AddImplementationsOf<IChatDecorationAdapter> (orchestrator runs them ordered by Order)
//   BttvEmoteProvider/FfzEmoteProvider/SevenTvEmoteProvider → AddImplementationsOf<IThirdPartyEmoteProvider>
//   ChatDecorationRefreshService → AddHostedWorkers
// Named HttpClient "chat-emote-providers" (BTTV/FFZ/7TV/Twitch-Helix-badges) with the resilience pipeline
//   (retry=3 exponential+jitter, 10s timeout, circuit breaker) modelled on AddTwitchResilienceHandler.
// Link-preview reuses the SSRF-hardened "egress-allowlisted" client (resolve-then-pin, https-only,
//   internal/metadata IPs blocked) — never a fresh HttpClient.
```

**Cache keys (`ICacheService`):** `chat:emotes:{provider}:global` · `chat:emotes:{provider}:channel:{broadcasterId}` ·
`chat:badges:global` · `chat:badges:channel:{broadcasterId}` · `chat:cheermotes:channel:{broadcasterId}`. **TTL:** 6 h global,
1 h channel (matching the refresh cadence; the worker re-warms before expiry, TTL is the stale ceiling).

### 8. Dependencies

| Dependency | Party | Use here |
|---|---|---|
| BTTV `api.betterttv.net/3` | 3rd | `GET /cached/emotes/global`, `GET /cached/users/twitch/{broadcasterId}` (id) |
| FFZ `api.frankerfacez.com/v1` | 3rd | `GET /set/global`, `GET /room/{login}` (login, **not** id) |
| 7TV `7tv.io/v3` | 3rd | `GET /emote-sets/global`, `GET /users/twitch/{broadcasterId}` → `emote_set` (id) |
| Twitch Helix | 1st-party-ish | `GET /chat/badges` + `?broadcaster_id=`, `GET /bits/cheermotes` (+ id) — via the existing Helix transport |
| Newtonsoft.Json | 2nd (MS-adjacent, project default) | provider JSON parsing |
| `egress-allowlisted` client | internal | SSRF-hardened link-preview fetch |

### 9. Decisions (resolved)

1. **Enrich-and-emit, never persist** (§1). Decoration mutates the wire DTO only; no chat rows are written and no schema
   table is added. The emote/badge/cheermote sets are cached via `ICacheService`, not the DB.
2. **7TV animated + zero-width/overlay are first-class** (the legacy ignored them). `data.animated` ⇒ `Animated`; 7TV
   `flags & 0x100` (256) ⇒ `ZeroWidth`; the URL set is built from `host.url` + `host.files` choosing the best `webp`/`avif`
   per scale. A zero-width emote renders stacked over the preceding emote; the renderer keys off the `ZeroWidth` flag.
3. **Cheermote images are resolved** (the legacy dropped them). `prefix+bits+tier` (EventSub) → the matching tier's
   animated image set + `ColorHex` from cached Helix `bits/cheermotes`.
4. **BTTV/FFZ animated flags are propagated** — `ChatEmote.Animated` is set from BTTV `animated` and (FFZ) the
   presence of an animated url variant; FFZ urls are reused verbatim from the response (the only provider that ships them).
5. **Word-level, case-insensitive exact match** on emote code, on per-word `text` fragments produced by ExplodeText. A
   matched word becomes an `emote` fragment (`Provider` = the matching provider) in place; multi-word fragments are split first.
6. **Precedence is explicit and deterministic** (the legacy's was implicit/inconsistent). Within a provider, the **channel**
   set wins over **global** on a code collision (more specific). Across providers, fixed order **7TV → BTTV → FFZ**; the first
   provider to claim a word wins, later providers skip non-`text` fragments.
7. **Refresh is periodic, not startup-only** (§3.6): global 6 h, channel on `stream.online` + hourly-while-live + lazy-on-first-
   message; failures fall back to stale cache, then empty — never throw into the host or block the chat path.
8. **One unified `emote` type — third-party emotes ARE real emotes (KISS).** No separate `third_party_emote` type/field;
   Twitch and BTTV/FFZ/7TV emotes share one `emote` fragment + one `ChatEmote`/`ChatEmoteDto`, distinguished only by
   `Provider`. The decorator fills `Urls`/`Animated`/`ZeroWidth` so the client renders any emote identically — exactly the
   legacy decorator's model. The existing `"emote"` type and `ChatEmoteDto` are extended in place, not split.
9. **Link/OG preview is double-gated and off by default**: the `use_link_preview` `ChannelFeature` toggle (default off) **and**
   the author's effective `CommunityStanding ≥ Subscriber` (via `IRoleResolver`; ladder per `roles-permissions.md` §1).
   Fetch is via the SSRF-hardened egress client; non-http(s)/internal targets yield no preview.
10. **Provider clients are a registry, not a switch** (`IThirdPartyEmoteProviderRegistry`), each auto-discovered; adding a
    provider = a new `IThirdPartyEmoteProvider` impl, no DI edit (backend-structure §D5).
11. **Self-host vs SaaS** differ only in the cache adapter (L1 vs L1+L2) behind the unchanged `ICacheService`; the decorator
    is identical on both. No file-cache (the legacy's approach) — the cache is `ICacheService`.
12. **Every decorator is a pluggable adapter** (`IChatDecorationAdapter`, §3.1): the orchestrator owns no enrichment logic —
    it discovers, orders, and runs the adapter chain. Two independent extension points, both self-registering with **zero
    orchestrator/DI edits**: a new emote provider (an `IThirdPartyEmoteProvider`, Decision 10) or a whole new decoration
    concern (an `IChatDecorationAdapter` at a new `Order`). "Add more later" = add one class.
13. **A missing emote url is structurally impossible; staleness degrades to text, never a broken image.** Twitch emote urls
    are a deterministic CDN template from the payload id (no lookup, nothing to sync). A third-party `emote` fragment is
    created ONLY on a cache hit, and every cached `ChatEmote` carries its full `Urls` (built at fetch) — a miss leaves the
    word as plain text. The only variable is set freshness: bounded to ~5 min while live (§3.6) + stale-OK fallback (last-good
    set on a refresh failure, never wiped), with the optional 7TV EventAPI live-sync adapter cutting it to seconds. No emote
    fragment is ever emitted without a complete url set.

## chat-box-redesign

Status: **built in the repo, not rolled out.** Nothing was written to a live database and nothing was deployed.
The live rollout is the gated step 5 and waits for Stoney to approve this look.

### What changed

| Before | After |
| --- | --- |
| Two theme settings that fought: `theme` (dark, transparent) and `overlayTheme` (sticker, ink, print, classic) | One: `overlayTheme`. The `theme` field, its default and its `theme-*` CSS are gone |
| Page zoomed to the source (1.45 x scale x fit), so text shrank or grew with the source | `pageFit` is off for Chat Box: no page zoom, no card zoom. Text is the `fontSize` setting in real pixels |
| Default 16 px (about 23 px after zoom, 12 px pronouns, 10 px badges) | Default 24 px, minimum 24. Every smaller part is an em of it, never under 0.8em (19.2 px) |
| Panel 82% opaque, setting could go to 0 | Panel 95% opaque (classic), the others solid. `backgroundOpacity` default 0.95, minimum 0.92 |
| Content centred or sized by calc against the zoom | Flex list pinned to the anchor, 9 anchors, default `bottom-left` |
| More messages grew the OBS source (done in step 3b) and clipped half lines | Lines that do not fit are dropped oldest first by the widget; text never shrinks. Overflow is measured by geometry (`offsetTop + offsetHeight` of the last line against the content box), not `scrollHeight`, which Chromium leaves equal to `clientHeight` for a bottom-packed flex list. The list always runs top to bottom; a bottom or middle anchor takes its free space with an auto margin on the first line, so overflow is always past the bottom edge. Flow `down` draws the newest first by reversing the lines. The drop loop is bounded (200 per pass), always removes the oldest line and never the last one. |

### The look of a line

| Part | Sticker, Ink, Print | Classic (the first chat box) |
| --- | --- | --- |
| Card | The theme's outline and shadow, at the weight a zoomed widget shows | Plain dark panel, **no border**, 15 px radius |
| Name and pronouns | One filled name tag in the chatter's color, text black or white by contrast. A 7TV paint is drawn as 7TV defines it | No tag. The name wears the color, mixed 70/30 toward the text color |
| Avatar | 1.9em, the theme's finish | 1.25em, round |
| Role | Twitch badges. No role stripe and no colored edge | The same |

The finishes: Sticker has a dark outline on the tag and avatar. Print adds a hard shadow to the tag. Ink has a pill tag, a round avatar and one lime dot.

### Render check (real browser)

`dashboard/scripts/chat-box-render-check.mjs` compiles the real `chat_box.vue` with the dashboard's Vite and Vue, puts it on the real `overlay-theme.css` in headless Chromium, and renders 5, 8 and 12 messages at 1920x1080 and at a 660x796 source, for 5 anchors (bottom-left, top-left, center, bottom-right, top-right) and all 4 themes. It asserts body and name text at least 24 px and constant, no text under 18 px, no line clipped, only the newest lines in order shown, and the anchor edge (bottom, top or centre) fixed within 1.5 px. Run from `dashboard`: set `PWEXE` to a chrome(-headless-shell) executable if the default lookup finds none, then `node scripts/chat-box-render-check.mjs`. Screenshots go to `%TEMP%\chatbox-shots` (override with `SHOTS`). Flow `down` and `top` are not rendered by the script yet.

### Legacy `theme` value

The old Chat Box `theme` (dark, light, transparent) maps to classic, sticker and ink. Real saved bags hold both `theme` and `overlayTheme`, so the legacy value counts when `overlayTheme` is missing or still its untouched default (`sticker`, the first theme). A theme chosen on purpose (any other `overlayTheme`) wins. A streamer who deliberately picked `sticker` on top of an old `theme` value cannot be told apart from the default.

### Tokens and sizes

All sizes are CSS px on a 1920 x 1080 canvas (1 source px = 1 canvas px, the page is not zoomed).

| Part | Size |
| --- | --- |
| Chat text, names (`.body`, `.name`) | `fontSize`: **24 px** default and minimum |
| Pronouns, timestamps, role badge, platform tag, bits chip, reply preview, requested-by | 0.8em = **19.2 px** |
| Link card subtitle | 0.85em = 20.4 px |
| A large bot line (`data-size=large`) | 1.35em = 32.4 px |
| Line gap / padding | 16 px (classic 12 px) / 12 x 18 px (+14 px inside the source edge, plus the edge or margin setting) |

### Colours (from `Content/Widgets/Theme/overlay-theme.css`)

Contrast is the worst case over a black and a white stream behind the panel (`ChatBoxRedesignTests`, helper `ThemeContrast`).

| Theme | Panel | Text | Quiet text | Bits chip | Panel opacity |
| --- | --- | --- | --- | --- | --- |
| sticker | `#ffffff` | `#121212` | 18,18,18 @ 0.68 | white on `#121212` | 1.00 |
| ink | `#121212` | `#ffffff` | 255 @ 0.72 | `#121212` on white | 1.00 |
| print | `#d4ff3a` | `#121212` | 18,18,18 @ 0.74 | lime on `#121212` | 1.00 |
| classic | `rgba(12,12,18,0.95)` | `#ffffff` | 255 @ 0.70 | white on `#9146ff` | **0.95** (was 0.82) |

All text and chip pairs are asserted at least 4.5:1. A background the streamer picks still gets black or white text by contrast, with its opacity clamped to 0.92 or more.

### Anchor behaviour

* The list fills the browser source (`width/height: 100%`) and pins to the `anchor` setting: top anchors use `flex-start`, bottom anchors `flex-end`, left/centre/right centre vertically; left/right anchors set `align-items`.
* New lines grow away from the anchor. The anchor edge does not move when messages are added or settings change.
* `flow = down` (newest on top) and `flow = top` keep their own order and override the vertical pin.
* The OBS side (step 3a) keeps the source's anchor point fixed when its size changes.
* Saved `edgeOffset` and margins still work as the distance from the source edge.

### The six rules, asserted

| Rule | Asserted by |
| --- | --- |
| Anchor stays still | `The_list_is_pinned_to_its_anchor_on_all_nine_places_with_no_zoom`; `AnchorResizeCalculator` tests |
| More messages never shrink text | root font size reads only `fontSize`; no `zoom: var`, no `--nnz-z`; same em table at 5, 8, 12 messages |
| Chat and names at least 24 px, nothing under 18 px | default and field minimum 24; every `em` size x 24 is at least 18; no px size under 24 |
| Panels nearly solid, 4.5:1 | opacity at least 0.92 for every theme and the setting; contrast tests for text, quiet text and chip in all four themes |
| One theme setting | schema has `overlayTheme` only; the widget never reads `theme` |
| Saved settings keep working | old `theme` dark / light / transparent map to classic / sticker / ink in the overlay SDK when `overlayTheme` is missing; stale values fall back to sticker (Jint tests); a saved `fontSize` under 24 or opacity under 0.92 is clamped up |

### How `pageFit` reaches the page

The flag follows the widget **version**, not the gallery key.

* The fixed version declares itself: its source carries the marker `FirstPartyWidgetCatalogue.FixedOverlayMarker` (`nnz-fixed-overlay`, an HTML comment at the top of `chat_box.vue`). The gallery seeder copies that source into the gallery item, and an install or update stores it in the version's `FilesJson`.
* `WidgetService.EffectiveSettingsAsync` reads the files of the widget's **active** version. Only when a file holds the marker does it add `pageFit = false`, so the overlay SDK skips the page zoom.
* An installed Chat Box still on its old compiled bundle has no marker, so it keeps the page zoom that bundle relies on (`nnz-zoomed`, `--nnz-z`). Nothing changes for it at the next deploy.
* New installs and a widget moved to the new version get `pageFit = false`. Undo is repointing the widget's active version to the old one: the marker is gone from the active files, the zoom is back.
* It is not a form setting. Other widgets are untouched until their own fixed version carries the marker. Tests: `WidgetServiceFixedOverlayTests`.

### Rollout

Repo side only. Nothing here has been run against a database, and nothing is deployed.

#### What carries the fix in the repo

* Only `chat_box.vue` carries `nnz-fixed-overlay`. `WidgetServiceFixedOverlayTests` pins that (`Only_the_fixed_first_party_source_carries_the_marker`) and checks that the seeded gallery row hands out the fixed source and bumps `SourceRevision` over an old row.
* New install: copies the gallery source into the first version. Update from gallery: compiles the gallery source as a **new** version, keeps old versions, never touches settings. Neither can undo the fix.
* An install already in the database keeps its old compiled version until the rollout (or the streamer's "update") moves it. That is why the scripts exist.

#### Gating (all must hold before any `-Apply`)

1. Stoney has approved the Chat Box look (the open items above).
2. Only channels confirmed **offline** are touched (`-ChannelOffline`, listed by name).
3. A fresh backup: `backup.ps1 -Apply` within the last 60 minutes, plus a `pg_dump`. `rollout.ps1` re-checks the row counts and the age.
4. Deploy only on request. Nothing here deploys; the scripts only change rows in an already deployed database.

#### Runbook (`scripts/widget-rollout/`, PowerShell and psql, dry-run by default)

1. `backup.ps1 -ConnectionString <url>` (dry-run), then with `-Apply`. Copies `Widgets` and `WidgetVersions` into schema `widget_rollout_backup` and checks the row counts. Note the printed `BackupStamp`.
2. Compile once per type: on a test channel, run "Update from gallery" for each first-party type in the phase. That writes one normal successful version per type. `rollout.ps1` finds it (success, has a bundle, source equals the gallery source) and reports `no-template <key>` for a type without one. It never compiles.
3. `rollout.ps1 -Phase 1 -BackupStamp <stamp>` (dry-run) lists the installs per key. Then add `-ChannelOffline a,b -Apply`.
4. Order: phase 1 Alerts and TTS Caption; phase 2 Media Share, Stage, Music Player; phase 3 Raid Recap, Drop Game and the rest. Check in the overlay after each phase before starting the next.
5. Per install it inserts a **new** `WidgetVersions` row (copy of the template, next `VersionNumber`) and repoints `Widgets.ActiveVersionId`, `CatalogueVersionNumber`, `InstalledSourceRevision`. All in one transaction with a row-count check. Each change is logged in `widget_rollout_backup.rollout_log`.
6. Undo: `undo.ps1 -RunId <id from the run>` (dry-run), then `-ChannelOffline ... -Apply`. It repoints to the old version, and only where the active version is still the one the run created, so later streamer edits are kept. Repointing also brings the old page zoom back.

Never touched: custom widgets, widgets with no first-party gallery link, widgets whose active version is not the catalogue baseline (streamer edited), soft-deleted widgets. Widget ids never change. Nothing is deleted.

#### After the last phase is deployed and confirmed

* Remove the shared page shrink (`applyFit` in the overlay SDK) and the `pageFit` plumbing that only exists for it. **Not done yet:** installs still on old versions rely on it.
* Then re-check the six rules (see above) in a real browser source.

### Resizer notes (step 3a)

* Flipped items (negative scale), zero or non-finite scales, rotated items and bounding-box items are skipped, logged as a warning, and the other scenes still move.
* Shared classic theme: `--nnz-surface` went from 0.82 to 0.95 alpha in `overlay-theme.css`. The file is served live, so this changes **every** classic-theme widget at the next deploy, not only Chat Box.

### Not verified / open

* Stoney has not yet approved this look.
* One message taller than its source is cut at the bottom, because the last line is never dropped. Measured on 2026-11-29: 48 px text in a 420 x 600 source, with avatar, badge and pronouns, is 591 px tall where 564 px fit. The name, the pronouns and the message each take their own row there.
* Role badge colours are Twitch's own (white on green is about 3:1). The badge is off by default and is not message text; left as is.
* The default OBS source size for Chat Box (660 x 796) was left alone; at 24 px it fits about five one or two line messages.
* `nnz-chip` (13 px) and the shared `.nnz-sub` / `.nnz-row` sizes in the theme still serve other widgets and are not changed here.

## chat-client

**Status:** Implementable. Code from this directly.
**Scope:** The dashboard **Chat** page as a full operator chat client — the message feed contract (live + scrollback, one decorated shape), the **send composer** (send identity, emote-enabled rich input, emote autocomplete), the pronoun / avatar / local-time / animated **render contract**, and the **cross-channel** moderation quick-actions. This spec owns the *client-facing chat surface*; it **renders** what `widgets-chat.md` decorates, **performs** what `moderation.md` defines, **sends** through `twitch-helix.md`, and is **gated** by `roles-permissions.md`.
**Grounds:** `widgets-chat.md` (fragment/emote/badge model), `moderation.md` (ban/timeout/delete + `INetworkNukeService`), `identity-auth.md` (`ICurrentUserService`, token vault), `twitch-helix.md` (`ITwitchChatAssetsApi`, `ITwitchModerationApi`, `ITwitchModeratorsApi`, `ITwitchTokenResolver`), `roles-permissions.md` (Gate-2 keys, `IRoleResolver`), `economy-engagement.md`, `frontend-ia.md` (the Chat page).

### Conventions inherited (binding)

Clean Architecture, `NomNomzBot.*` namespaces, file-scoped namespaces, `Nullable` on, **explicit types (never `var`)**, `async` all the way, `Result<T>` over throw/null, UUIDv7 keys, PolyForm Noncommercial header on every source file, CSharpier-formatted, `TreatWarningsAsErrors`. Tests prove behaviour/shape, not non-null. **Every new Gate-2 action key introduced here is seeded in `roles-permissions.md` §7.1 and `ActionDefinitionSeeder` in the same slice** — a §5 cell whose key is absent from the seed catalogue is a seed bug.

> **Decided architecture (do not re-derive).** The client is a **thin renderer over a fully-server-decorated payload** and a **thin composer over server-provided identity + emote catalogue**. The server already emits one enriched `DashboardChatMessageDto` per message (chat-decoration.md §0); this spec makes **history emit that identical shape**, adds the **operator send identity** and the **emote catalogue**, and wires **cross-channel ban** onto the operator's moderated-channel set — resolved from Twitch Helix *Get Moderated Channels* as built (the union with the local membership store across Kick / YouTube / X is TARGET, §3.5). No message is ever persisted by this surface beyond what `moderation.md` already writes.

### 0. Surfaces, planes & the client render contract

The Chat page is three surfaces on one screen, all scoped to the joined `channelId`. The channel is **one** channel with many platform connections (Twitch / Kick / YouTube / X — PRODUCT-ALIGNMENT D1), so every surface is the channel's **combined stream across all platform connections**: each message carries `Provider`, and every line **should** render a **per-message platform badge** (Twitch included — no "default platform" without a badge; the Twitch badge is still open, §10):

1. **Feed** (read) — live (`DashboardHub` push) + scrollback (`GET …/chat/messages`), merged across platform connections in server emit order. Both MUST carry the **same** decorated+enriched shape (Decision 9).
2. **Composer** (send) — a rich, emote-aware input that sends **as the operator** by default, optionally **as the bot** (Decision 1), with emote **autocomplete** and **inline emote images** (Decision 5). **TARGET (S032):** the multi-platform target selector — it defaults to **all live platforms**, can narrow to **one chosen platform**, and the result is **per target** (each platform's outcome reported separately, never collapsed into one boolean). **As built** the composer sends to Twitch only: `POST …/chat/messages` sends as the operator through `IOperatorChatSender` (Helix), or as the bot through `IChatProvider.SendMessageAsync`, and returns one `bool`.
3. **Quick-mod** (moderate) — ban / timeout / delete on a message or user, single-channel or **every channel the operator moderates** (Decision 6).

**Client render contract (the server guarantee ⇒ what the client MUST render).** These fields already ride the wire on every live `DashboardChatMessageDto`; the client's only job is to render them. Where the client fails to, it is a *client* fix, not a server gap (the open client items are listed in §10):

| Payload field (server guarantees) | Client must render |
|---|---|
| `Provider` | the per-message platform badge (Twitch / Kick / YouTube / X) on every line (Twitch badge: open, §10) |
| `Fragments[].Emote.Urls` + `Animated=true` + `/animated/` url | play the animated image (WebP/GIF), not a static first frame |
| `Fragments[].Emote.ZeroWidth=true` | stack the emote over the preceding one (7TV overlay) |
| `Pronouns` (e.g. `"He/Him"`, via `IHubUserEnricher` → alejo.io) | a pronoun **badge/chip** beside the name |
| `AvatarUrl` | the viewer avatar |
| `Timestamp` (UTC ISO-8601 `"O"`) | formatted in the **operator's local time** |
| one push per message, unbatched (`ChatMessageBroadcastHandler`) | append on receive — **no buffer that withholds the newest message** |
| `Badges[].Urls` (chat-decoration §3.3) | badge images |

The feed is **not** a place the client may hold, debounce, or re-order messages; ordering is server emit order, append-only. The composer renders emotes **inline** by tokenising the draft against the catalogue (§3.2) and swapping matched codes for their images — purely local, no round-trip per keystroke.

### 1. Entities & persisted state

**No new tables, no new columns — this surface owns nothing in the locked schema.** It renders wire DTOs and reuses existing writes:

| Concern | Where it lives | Schema ref |
|---|---|---|
| Chat messages | Persisted by the existing chat-persistence handler; this surface only reads/decorates them | `G.1 ChatMessages` (untouched) |
| Emote / badge / cheermote sets | `ICacheService` (chat-decoration §7) + on-demand Helix (`ITwitchChatAssetsApi`) — never the DB | — |
| Ban / timeout / delete effects | `ModerationAction` rows written by `moderation.md` §3.1 (one per channel acted), plus its audit + `UserModerationHistory` | `M.x ModerationAction` (existing) |
| Operator Twitch token | Existing `IntegrationConnection`(`Provider='twitch'`) + `IntegrationTokens` — read via the vault | `E.1 / E.2` (existing) |
| Progressive scope grants | Existing scope-grant flow (`FeatureScopeMap`) — data only, no schema | — |

### 2. Domain events

- **Consumes** `ChatMessageReceivedEvent` — via the existing `ChatMessageBroadcastHandler` (no second handler).
- **Reuses** the moderation events (`BanIssuedEvent`, audit, `SharedChatBanIssuedEvent`) — **one per channel actually acted on** by the cross-channel fan-out; the fan-out is orchestration, not a new domain concept, so it adds **no new event**.
- **No new domain events.**

### 3. Service interfaces (full signatures)

#### 3.1 `ITwitchTokenResolver` — EXTEND (`Application/Contracts/Twitch/`)

Today the resolver knows only the **bot** token and the **broadcaster (tenant-owner)** token, both keyed by `broadcasterId`. Sending as the *logged-in operator* (who may be a moderator, not the owner) needs their **own** token. Add one method:

```csharp
// Resolves the operator's OWN Twitch user connection (Provider "twitch", ProviderAccountId = their TwitchUserId,
// ConnectedByUserId = userId), independent of any tenant. Returns their token + their Twitch user id as the send
// identity. no_token when the caller has no Twitch connection (impossible for a Twitch-logged-in user, handled anyway).
Task<Result<TwitchAccessContext>> GetUserTokenAsync(Guid userId, CancellationToken ct = default);   // NEW
```

`TwitchAccessContext` is unchanged; `BroadcasterId` is null for an operator token (it is not tenant-scoped). The bucket key derives from the connection identity exactly as the existing paths (twitch-helix §3.5), so per-operator rate-limit buckets stay stable across refresh.

#### 3.2 `IChatEmoteCatalogue` — NEW (`Application/Chat/Services/`)

The composer's source of truth: the emotes the **operator can actually send in this channel**, unified across providers into the one `ChatEmote` shape (chat-decoration §4) so the composer renders them identically to the feed.

```csharp
public interface IChatEmoteCatalogue
{
    // Assembles: Twitch global + this channel's Twitch emotes + the operator's own usable Twitch emotes
    // (Get User Emotes) + BTTV/FFZ/7TV global+channel. Deduped by code with chat-decoration precedence
    // (channel-before-global; 7TV→BTTV→FFZ). Best-effort: a provider miss omits that provider, never fails the call.
    // `sender` is ChatEmoteSender.Operator (default) or Bot: for Bot the two operator-scoped Twitch sources are skipped,
    // so the picker never offers emotes the bot account cannot send (Twitch global + BTTV/FFZ/7TV only).
    Task<Result<IReadOnlyList<ChatEmote>>> GetForChannelAsync(
        Guid broadcasterId, Guid operatorUserId, ChatEmoteSender sender = ChatEmoteSender.Operator,
        CancellationToken ct = default);
}
```

Impl `ChatEmoteCatalogue` (`Infrastructure/Chat/`): reads BTTV/FFZ/7TV sets from `ICacheService` (already warm — chat-decoration §3.6, never a provider HTTP call here); fetches the Twitch global and channel sets lazily through `ITwitchChatAssetsApi` on first request and caches them (§3.4); fetches the operator's usable Twitch emotes on demand via `ITwitchChatAssetsApi.GetUserEmotesAsOperatorAsync` (scope `user:read:emotes`, cursor-paged) and caches them per operator (§7). Matching/precedence reuses the existing `ChannelEmoteIndex`. The catalogue is **returned whole** for the channel (a few hundred–low-thousands of emotes); the client filters by prefix locally for instant autocomplete — no per-keystroke round-trip.

#### 3.3 `IOperatorChatSender` — NEW (`Application/Chat/Services/`)

The composer's send verb, distinct from the bot's `IChatProvider.SendMessageAsync` (which stays for automation/announcements):

```csharp
public interface IOperatorChatSender
{
    // Sends to broadcasterId AS operatorUserId — the operator's own token + their Twitch user id as sender_id
    // (POST /helix/chat/messages, user:write:chat). Reply-parent optional. Honest Result: a dead token / a
    // channel the operator is banned/timed-out in surfaces as a failure, never a silent success.
    Task<Result> SendAsUserAsync(
        Guid operatorUserId, Guid broadcasterId, string message, string? replyToMessageId,
        CancellationToken ct = default);
}
```

Impl `OperatorChatSender` (`Infrastructure/Chat/`), **as built — Twitch only:** `ITwitchIdentityResolver.GetTwitchChannelIdAsync(broadcasterId)` (target channel) and `GetTwitchUserIdAsync(operatorUserId)` (`sender_id`) → `POST /helix/chat/messages` with `TwitchHelixAuth.Operator`, where the transport resolves the operator's own token from `OperatorUserId` (§3.1). A missing channel id or Twitch identity returns a typed failure; a Twitch `403` (banned / not permitted in that channel) surfaces through the Helix error mapping, never as a silent success.

**TARGET (S032):** send becomes the **per-platform `IChatProvider`** selected by the message's target platform (Twitch = Helix Send Chat Message, Kick, YouTube, X — never Helix-only), with the target selector (§0) and a per-target result; a reply is routed to the **origin platform** of the parent message.

#### 3.4 Twitch emote cache — as built (lazy, no warmer)

Twitch **first-party** emotes have no warm worker and no warmer interface. `ChatEmoteCatalogue` fills its own cache on first use: the **Twitch global** set (`chat:emotes:twitch:global`, 6 h) and the **Twitch channel** set (`chat:emotes:twitch:channel:{twitchBroadcasterId}`, 1 h) are fetched through `ITwitchChatAssetsApi` on the first catalogue request and served from `ICacheService` afterwards. `ChatDecorationRefreshService` (chat-decoration §3.6) keeps warming only the third-party (BTTV/FFZ/7TV) sets. The operator's **user-emotes** are per-operator, so they are fetched on demand and cached per operator (§7). A fetch failure omits that source; it never fails the catalogue.

#### 3.5 Cross-channel ban — `IOperatorNetworkBanService` (`Application/Moderation/Services/`)

The operator-scoped "every channel I moderate" fan-out is its own service, **not** a method on `INetworkNukeService`:

```csharp
public interface IOperatorNetworkBanService
{
    Task<Result<NetworkBanResult>> BanAcrossModeratedAsync(
        Guid operatorUserId, string targetTwitchUserId, string? reason, CancellationToken ct = default);
    Task<Result<NetworkBanResult>> UnbanAcrossModeratedAsync(   // the reversal
        Guid operatorUserId, string targetTwitchUserId, CancellationToken ct = default);
}
```

**As built,** the channel set comes from Twitch's *Get Moderated Channels* for the operator (`ITwitchModeratorsApi.GetModeratedChannelsAsync`, `user:read:moderated_channels`), not the local DB. Each ban rides the operator's OWN token (`ITwitchModerationApi.BanAsOperatorAsync`, `moderator_id` = them, `moderator:manage:banned_users`). Best-effort, per-channel outcome; a channel that fails (rate-limit / no longer mod) is reported, never aborts the rest. **TARGET:** union the set with the local membership store and the Kick / YouTube / X moderator rosters, each ban issued on that channel's platform connection.

`NetworkBanResult` carries `Attempted`, `Succeeded` and per-channel `ChannelBanOutcome` (login, succeeded, error). Single-channel ban stays `moderation.md` §3.1 `IModerationService.BanAsync` unchanged. **Relationship (do not conflate):** this operator-scoped, platform-gated fan-out is distinct from `moderation:nuke` (a LeadModerator *platform* power over tenant channels regardless of the actor's per-channel mod status). Each platform is the authority for its own channels — the operator can only ban where that platform already made them a moderator, so there is zero privilege escalation.

#### 3.6 `IChatController` history parity — EXTEND

`ChatController.GetMessages` currently returns a **reduced** `ChatMessageDto` (no pronouns, no avatar, broadcast-time only). Upgrade it to emit the **same** `DashboardChatMessageDto` shape as the live hub: run the decorator (already does) **and** the `IHubUserEnricher` per row (pronouns/avatar), and carry the row's real `CreatedAt` as `Timestamp`. This removes the live-vs-history drift (Decision 9); enrichment is cache-gated (30 s) so a page of 25–50 rows collapses to few reads.

### 4. DTOs / contracts

The feed DTO is the **existing** `DashboardChatMessageDto` (chat-decoration §4) — unchanged, already fully decorated (fragments, badges, color, roles, reply, `AvatarUrl`, `Pronouns`, `Timestamp`). History switches to it (§3.6). New contracts are the composer + moderation surfaces only:

```csharp
// Composer catalogue (Api/Controllers/V1 chat DTOs) — the ChatEmote shape flattened for the wire, camelCase.
public sealed record ChatEmoteCatalogueDto(
    string Code, string Provider, IReadOnlyDictionary<string,string> Urls, bool Animated, bool ZeroWidth,
    string? SetId);

// Send — identity selector defaults to the operator ("you"); "bot" routes to the existing bot send.
public sealed record SendChatMessageRequest(string Message, string SenderIdentity = "you", string? ReplyToMessageId = null);
//   SenderIdentity ∈ "you" | "bot"

// Cross-channel ban — scope defaults to this channel; "all_moderated" fans out (§3.5).
public sealed record BanUserRequest(string TargetTwitchUserId, string? Reason = null, int? DurationSeconds = null,
    string Scope = "this_channel");
//   Scope ∈ "this_channel" | "all_moderated"

public sealed record NetworkBanResultDto(int Attempted, int Succeeded, IReadOnlyList<ChannelBanOutcomeDto> Channels);
public sealed record ChannelBanOutcomeDto(string BroadcasterLogin, bool Succeeded, string? Error);

// The operator's moderated-channel list for the "every channel I moderate (N)" prompt, from GET api/v1/channels/moderated (§5).
public sealed record ModeratedChannelDto(string BroadcasterId, string BroadcasterLogin, string BroadcasterName);
```

### 5. Controller endpoints

All under `[Route("api/v{version:apiVersion}/channels/{channelId:guid}/…")]`, `[ApiVersion("1.0")]`, `[Authorize]`, results via `BaseController`. **Gate-1** (entry, no floor): `[Authorize]` + `TenantResolutionMiddleware` / `IChannelAccessService`. **Gate-2** (per-row floor): `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` before the service call (403 below floor). Roles are `ManagementRole` names (PascalCase, never snake-case).

**`…/chat` (ChatController — EXTEND):**

| Method | Route (suffix under `…/chat`) | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|--------|-------------------------------|-------------|--------------|-----------------------------------|
| GET | `/messages` | — | `StatusResponseDto<List<DashboardChatMessageDto>>` | management / Moderator · `chat:read` |
| POST | `/messages` | `SendChatMessageRequest` | `StatusResponseDto<bool>` | management / Moderator · `chat:send` |
| GET | `/emotes` | — | `StatusResponseDto<IReadOnlyList<ChatEmoteCatalogueDto>>` | management / Moderator · `chat:read` |
| DELETE | `/messages/{messageId}` | — | `StatusResponseDto<bool>` | management / Moderator · `moderation:delete_message` |

**`…/moderation` (ModerationController — EXTEND, `moderation.md` §5):**

| Method | Route (suffix under `…/moderation`) | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|--------|-------------------------------------|-------------|--------------|-----------------------------------|
| POST | `/actions/ban` | `BanUserRequest` | `StatusResponseDto<NetworkBanResultDto>` | management / Moderator · `moderation:ban` |

**The moderated set** is not under `…/moderation`. As built it is `GET api/v1/channels/moderated` (`ChannelsController`, caller-scoped, no channel id in the route, Gate-1 only): it returns the channels the signed-in user moderates from Twitch's Get Moderated Channels, as `ModeratedChannelDto`, and is what the ban dialog's "every channel I moderate (N)" prompt reads. There is no `GET …/moderation/moderated-channels` route.

**Cross-channel blocked term** (owner request 2026-09-30) rides the same sweep: `IOperatorNetworkBanService.BlockTermAcrossModeratedAsync` / `UnblockTermAcrossModeratedAsync` add or remove one Twitch blocked term AS THE OPERATOR in their own channel plus every channel Get Moderated Channels returns (`POST /blocked-terms/all-moderated`, `DELETE /blocked-terms/all-moderated/{term}`, `moderation:blocklist:write`, scope `moderator:manage:blocked_terms`). Add is idempotent (Twitch returns the existing term); remove finds the term id per channel by case-insensitive text and counts a channel without it as done; text is 2–500 characters. The operator's own channel is part of "every channel I moderate" for all four sweeps (ban, unban, block, unblock). `POST /actions/ban` returns a `NetworkBanResultDto` for both scopes — `this_channel` is a one-row result; `POST /actions/unban` (`moderation:unban`) is the matching reversal with the same two scopes. The `all_moderated` scope requires the operator token to carry `user:read:moderated_channels` + `moderator:manage:banned_users`; a missing scope yields the standard progressive-scope action-required response (never a logout). The composer's send hub verb (`DashboardHub.SendChatMessage`) is updated to the same identity contract as `POST /messages` (Decision 1) — it already enforces `chat:send`.

**Mass ban — a list across every moderated channel** (owner 2026-10-05: "bans happen! only when the streamer is live there is a need to hold them back. the actively botted channel will not need the allow command. bans happen when streamers are offline."): `IMassBanConsentService` (`Application/Moderation/Services/`) takes 1–1000 numeric Twitch user ids with a reason each (deduplicated, reason ≤ 500) and creates one `MassBanBatch` per channel Get Moderated Channels returns, own channel included. `GET /actions/mass-ban/channels?attacked=&excluded=` previews the same per-channel verdicts before anything is queued; `POST /actions/mass-ban` (`moderation:ban`) queues them. Verdict per channel: `excluded` (the moderator left it out) and `opted_out` (`Channel.AcceptsModeratorMassBans = false`, owner-only via `PUT /mass-ban-opt-in`, `moderation:massban:optout`, default on) get no batch; the operator's own channel, every `AttackedChannels` login and every offline channel are `banning` at once; only a live channel is held (`HoldWhileLive`). A held channel the bot serves is told in chat (`massban/request`, one formal text for every tone — a ban notice in somebody else's channel is not the place for personality) and is `awaiting_approval`: `!allow massban` (lead moderator and up: streamer, lead moderator, editor) runs it now, `!disallow massban` declines it, and with no answer it runs when the stream ends. A held channel the bot does not serve cannot be asked (the bot only subscribes to chat of enabled, onboarded, active channels — `BotLifecycleService`) and is `held_until_offline`. `MassBanExecutionWorker` runs the oldest runnable batch 25 bans per 5-second tick (active instance only, one lease), each ban AS THE OPERATOR via `BanAsOperatorAsync`; when Helix cannot say who is live, every held batch keeps waiting. Each target is stamped as processed (an "already banned" refusal counts as banned; any other refusal is recorded per target and not retried), and only a chat that received the notice hears `massban/completed`.

### 6. Pipeline actions

None new. The composer, feed, and quick-mod are dashboard request/hub surfaces, not command/event-pipeline actions. The existing `Ban`/`Timeout`/`SendMessage` pipeline actions are unaffected (they remain bot-identity automation).

### 7. DI registration

```csharp
// All auto-discovered (no manual lines) per backend-structure §D5:
//   IChatEmoteCatalogue, IOperatorChatSender  → I{X}Service / interface scan
//   ChatEmoteCatalogue                        → lazy Twitch global/channel cache (§3.4); no warm worker, no warmer interface
//   GetUserTokenAsync                          → method on the existing ITwitchTokenResolver impl
//   IOperatorNetworkBanService                 → OperatorNetworkBanService (Ban/UnbanAcrossModeratedAsync), not on INetworkNukeService
// New Gate-2 action keys seeded in ActionDefinitionSeeder AND roles-permissions §7.1 (Management plane):
//   chat:read   — default Moderator(10), floor Vip(4) (broadcaster-lowerable), Low, Grant=true (feed + emote catalogue + settings-read)
//   chat:send   — Moderator(10), Low, Grant=true      (composer send, as operator or bot)
//   (reused, already seeded: moderation:ban, moderation:unban, moderation:delete_message, moderation:action:read)
// FeatureScopeMap keys as built (progressive scopes; enabling the feature triggers the additive re-grant, never a logout):
//   "chat_send"           → ["user:write:chat"]              (already granted at login — RequiredScopes)
//   "chat_emotes"         → ["user:read:emotes"]             (operator's own usable Twitch emotes)
//   "moderated_channels"  → ["user:read:moderated_channels"] (the "channels I moderate" set)
//   "moderation"          → ["moderator:manage:banned_users","moderator:manage:chat_messages"]  (the ban itself)
```

**Cache keys (`ICacheService`):** reuse chat-decoration's — `chat:emotes:{provider}:global`, `chat:emotes:{provider}:channel:{twitchBroadcasterId}` (Twitch-id keyed), `chat:badges:*`. Add `chat:emotes:twitch:global`, `chat:emotes:twitch:channel:{twitchBroadcasterId}` (lazy, §3.4) and `chat:emotes:twitch:user:{twitchUserId}` (per operator, keyed to the operator's resolved Twitch id). **TTL:** 6 h global, 1 h channel, 1 h user.

### 8. Dependencies

| Dependency | Party | Use here |
|---|---|---|
| Twitch Helix — Send Chat Message | 1st | `POST /chat/messages` as the operator (`user:write:chat`) — §3.3 |
| Twitch Helix — Chat assets | 1st | `ITwitchChatAssetsApi` Get Global/Channel/User Emotes — §3.2 (`user:read:emotes` for user emotes) |
| Twitch Helix — Moderation | 1st | `ITwitchModerationApi.BanUserAsync` (`moderator:manage:banned_users`) — §3.5 |
| Twitch Helix — Get Moderated Channels | 1st | `ITwitchModeratorsApi.GetModeratedChannelsAsync` (`user:read:moderated_channels`) — §3.5 |
| BTTV / FFZ / 7TV | 3rd | emote catalogue rows from the warm cache (chat-decoration §8) — §3.2 |
| alejo.io pronouns | 3rd | `Pronouns` on the enriched DTO (existing `IHubUserEnricher`) — §0 |

### 9. Decisions (resolved)

1. **The composer sends as the OPERATOR, not the bot** — the logged-in user's own Twitch identity (their token + their Twitch id as `sender_id`). This is the multi-mod-correct default: a moderator typing in a channel they moderate appears as themselves; the streamer in their own channel appears as themselves. An explicit **identity selector** in the composer switches to **Bot** for bot-identity posts. **Automation** (commands, timers, event responses, announcements) is unchanged and still types as the bot. Capability is never removed — bot-send stays reachable, it is just not the default.
2. **A new per-operator token path** (`GetUserTokenAsync(Guid userId)`, §3.1) — `ITwitchTokenResolver` previously knew only bot + broadcaster tokens. `user:write:chat` is already granted to every Twitch login (`AuthService.RequiredScopes`), so send-as-you needs **no re-auth**.
3. **`chat:send` and `chat:read` are introduced and seeded** (§7). They were used in code but absent from the seed catalogue; this makes them real Gate-2 keys at the Moderator floor (matching the Chat page's `frontend-ia.md` floor).
4. **One emote catalogue endpoint, unified shape, client-side filter** (§3.2, §5). `GET …/chat/emotes` returns the operator's usable set for the channel — Twitch global+channel+user-emotes and BTTV/FFZ/7TV — as the single `ChatEmote` shape, deduped with chat-decoration precedence. The composer filters locally for instant `:prefix` autocomplete; no per-keystroke round-trip.
5. **Rich, emote-inline composer is a client contract over the catalogue** (§0). The draft is tokenised against the catalogue and matched codes render as inline images. On send, the **wire text is the emote code** — Twitch re-parses first-party emote codes the operator can use; third-party (BTTV/FFZ/7TV) codes travel as plain text and are re-emoted on the return trip by the decoration pipeline, so the sent message renders with emotes for every viewer of our feed.
6. **Cross-channel ban is platform-gated and operator-scoped** (§3.5). "Every channel I moderate" resolves from Twitch *Get Moderated Channels* as built (**TARGET:** unioned with the local membership store and the Kick / YouTube / X rosters) and bans as the operator in each — best-effort, per-channel result. It reuses `moderation:ban` (Moderator floor) with a `scope` field + an explicit UI confirm, and is **distinct from `moderation:nuke`** (the LeadModerator platform power). Because the operator can only act where the platform already trusts them as a moderator, there is no privilege escalation; the larger blast radius is handled by explicit confirm + full per-channel audit, not a higher floor.
7. **The moderated-channel list is its own read endpoint** (`GET api/v1/channels/moderated`, §5) so the ban dialog can show "Every channel I moderate (N)".
8. **Pronoun badge, avatar, local-time timestamp, and animated emote are CLIENT render fixes, not server gaps** (§0). The server already emits `Pronouns`, `AvatarUrl`, `Animated`+the `/animated/` url, and a UTC ISO-8601 `Timestamp` on every live message. The client renders the pronoun chip, the avatar, plays the animated image, and formats the timestamp to the viewer's local time.
9. **Feed live/history parity** (§3.6). `GET …/chat/messages` is upgraded to emit the **same** `DashboardChatMessageDto` (pronouns, avatar, real timestamp, animated fragments) as the live hub, so scrollback and live render identically — no drift.
10. **"One message late" is a client bug, not the server** (§0). The server broadcasts each message immediately and unbatched; the client must append on receive with no buffer that withholds the newest message.
11. **Owns nothing new in the locked schema** (§1). No tables, no columns, no migration. New behaviour is services + endpoints + seed rows (action keys) + `FeatureScopeMap` entries — all data/DI, not schema.
12. **`frontend-ia.md` reconciliation.** The Chat row is repointed from the non-existent `chat.md` to **`widgets-chat.md`**, and its "send-as-bot" note is corrected to "send as **you** (operator); bot optional" (Decision 1). Floors stay Moderator/Moderator.
13. **Emote cache-key keying is inconsistent but left as-is** — third-party emote channel keys use the **Twitch id**, badges/cheermotes use the tenant **Guid** (chat-decoration §7). The catalogue reads both correctly by using the id each key expects; unifying the keys is a chat-decoration concern, not re-opened here.

### 9a. Viewer chat

A signed-in viewer reads the channel's live chat and talks in it **in their own voice**. It is a
participant surface (community plane), not the operator chat page. The dashboard page is a later slice;
this section is the server contract.

**Actions** (community plane, `ActionDefinitionSeeder.cs` community block):

| Key | Default | Floor | What it allows |
|-----|---------|-------|----------------|
| `chat:viewer:read` | Everyone | Everyone | Recent chat, the viewer chat hub group, the viewer's own composer emotes |
| `chat:viewer:send` | Everyone | Everyone | Send one message as yourself, optionally as a reply |

The owner switches viewer chat off by raising either key with a `ChannelActionOverride` (for example to
Moderator). The override is clamped to `[Floor, Broadcaster]` (`ActionAuthorizationService.cs:195`), so a
raise is always legal. Gate 1 lets any signed-in user resolve an active channel
(`ChannelAccessService.cs:35-62`); Gate 2 then checks the key.

**Endpoints** (`ViewerChatController`, route `api/v1/channels/{channelId}/chat/viewer`):

| Method | Path | Action | Notes |
|--------|------|--------|-------|
| GET | `messages?limit=` | `chat:viewer:read` | Newest `limit` (1–100) non-deleted lines, oldest first. Same `DashboardChatMessageDto` and the same decorator + enricher as `GET chat/messages` (`ChatController.cs:207-240`). |
| POST | `messages` | `chat:viewer:send` | Body `{ message, replyToMessageId? }`. 1–500 characters. No sender choice. |
| GET | `emotes` | `chat:viewer:read` | `IChatEmoteCatalogue.GetForChannelAsync(…, caller, ChatEmoteSender.Operator)` (`ChatController.cs:559-603`): the caller's own emotes. |

**Not open to a viewer** (they stay on the operator keys): full-history search (`chat/search`,
`chat:read`), one person's history (`chat/users/{id}/messages`, `chat:read`), the chat identity
endpoints, every moderation, settings, announce and delete endpoint, and the bot voice. A viewer never
digs into another viewer's history (viewer pages carry no bully data).

**Fields.** `DashboardChatMessageDto` (`Hubs/Dtos/ChatDtos.cs:23`) carries only what Twitch chat already
shows every viewer (name, badges, color, fragments, reply id, role flags), so it is reused as is. Deleted
lines are never returned. The moderation pushes do carry moderator data: `MessageDeletedDto`
(`DeletedByUserId`, `DeletedByDisplayName`) and `ChatClearedDto` (`ClearedByUserId`)
(`Hubs/Dtos/AlertDtos.cs:121-128`). The viewer group gets them with those fields emptied, so the viewer
page can hide a removed line without learning who removed it.

**Live feed.** `DashboardHub.JoinViewerChat(channelId)` checks `chat:viewer:read` and joins
`viewer-chat:{channelId}` (pattern of `JoinViewerMusic`, `DashboardHub.cs:224`). `DashboardNotifier`
mirrors every `ChatMessage` push and the `message_deleted`, `chat_cleared` and `user_messages_cleared`
channel events (moderator fields emptied) into that group. `LeaveViewerChat` leaves it.

**Send path.** `IOperatorChatSender.SendAsUserAsync(caller, …)` (`OperatorChatSender.cs:44-100`): Helix
Send Chat Message with `TwitchHelixAuth.Operator` and `sender_id` = the caller's own Twitch id, on the
caller's own token (`user:write:chat`, granted at login, `Infrastructure/Identity/TwitchLoginScopes.cs:28`). Never the bot
(`IChatProvider`) and never the owner's token. A Twitch refusal (banned, timed out, slow mode) is
returned as the Twitch error.

**Rate limit.** Twitch allows a normal chatter 20 messages per 30 seconds per channel. The
`viewer-chat-send` policy (`RateLimiting/ViewerChatSendRateLimitPolicy.cs`) is a sliding window of
20 per 30 s, keyed per user **and** channel, and answers 429 with `Retry-After`.

#### Public profile

Stoney, 2026-10-16 (faithful English of his Dutch words): "Of course I must also be able to look up basic information about a viewer. With the emotes and all
those things. No moderator actions, but everything that should be available to a user."

A signed-in viewer clicks a name in viewer chat and sees the same profile dialog, in its viewer variant. The
dashboard shows the viewer variant whenever the caller lacks `community:read`.

**Endpoint** (`ViewerProfileController`): `GET chat/viewer/users/{userId}/profile`, action
`chat:viewer:read`. `userId` is the Twitch user id (what a chat line carries) or the internal `User.Id`.

**Public fields** (what Twitch's own viewer card shows):

| Field | Source |
|-------|--------|
| Display name, login, avatar | `User` |
| Chat color | `User.Color`, else the newest line's `ColorHex` |
| Pronouns | `User.Pronoun` (subject/object) |
| Badges | The badges on the person's newest line in this channel |
| Account created | `User.AccountCreatedAt` |
| Follow date in this channel | Helix `channels/followers?user_id=`; null when not following or Twitch cannot answer |
| Sub tier | `ViewerProfile.SubTier` when `IsSubscriber` (months show in the subscriber badge) |
| Emotes | The person's own channel emotes (`IChatEmoteCatalogue.GetForPersonAsync`) |
| Recent messages | The person's newest 10 non-deleted, non-command lines in this channel |

**Never shown:** notes, warnings, bans, timeouts, trust score, standing, moderation history, watch time and
other bot counters, voice settings. The dialog shows no moderator actions and no Moderation or Settings tab.

#### Reaching any channel

Stoney (owner), 2026-10-16, faithful English translation of his Dutch: "This way I can't reach the
channel I want, and that is the point. I must be able to reach every chat with my account, as a
viewer."

A signed-in person opens the viewer chat of **any** channel this deployment serves, with no membership or
standing row in it. The channel switcher only lists channels the person manages, so viewer mode adds a
directory search.

- **Directory.** `GET api/v1/channels/directory?search=&page=&pageSize=` (`ChannelsController.SearchDirectory`),
  `[Authorize]` only: any signed-in user. It returns every **active** channel (Gate 1 refuses a suspended
  one) whose login or display name contains `search` (case-insensitive; all when empty), live first, then by
  name. Page size 1–50. Each row is `PublicChannelDto { id, login, displayName, profileImageUrl, isLive,
  provider }`: only what the channel shows every visitor. No role, owner, settings or tokens.
- **Entry.** Gate 1 admits any signed-in user to an active channel (`ChannelAccessService.CanResolveTenantAsync`).
  Gate 2 resolves a person with no row to level Everyone (0), which meets the Everyone floor of
  `chat:viewer:read` and `chat:viewer:send`. So read, send and `JoinViewerChat` work for a stranger. The
  owner still switches a key off with an override.
- **Dashboard.** In viewer chat (`/app/viewer-chat`, `/me/:channel/chat`) the channel finder searches the
  directory and opens `/me/:login/chat`. The last opened channels are remembered on the device
  (`nnz.viewerChat.recent`, newest first, at most 5) and shown before any search.

#### Any Twitch channel

Stoney (owner), 2026-10-16: "so it does not return ANY channel i want to join for my own chat
interface". Earlier, faithful English of his Dutch: "I must be able to reach every chat with my
account, as a viewer."

Viewer chat reaches **every** Twitch channel, not only the channels this deployment serves.

- **Directory.** `GET channels/directory` keeps the bot channels first (`onBot=true`, `id` = tenant Guid).
  With a non-empty `search`, page 1 appends Helix `search/channels` hits (App token, no scope) whose login is
  not a bot channel, marked `onBot=false`, `id` = the Twitch user id. A Helix failure degrades to the bot
  rows only. `PublicChannelDto` gains `onBot`.
- **Read.** A non-bot channel has no tenant, so the bot's EventSub does not carry it. The server opens an
  EventSub WebSocket session on the **viewer's own user token** and subscribes `channel.chat.message`
  (condition `broadcaster_user_id` = the channel, `user_id` = the viewer; scope `user:read:chat` from the
  chatting user, verified 2026-10-16 against the Twitch EventSub subscription-types page), plus
  `channel.chat.message_delete`, `channel.chat.clear` and `channel.chat.notification`. Lines are pushed
  only to that viewer's SignalR connection.
- **Send.** Helix `POST chat/messages` with the viewer's own token (`user:write:chat`), `sender_id` = the
  viewer, `broadcaster_id` = the channel's Twitch id.
- **Scopes.** `user:read:chat` and `user:write:chat` are already in the viewer login set
  (`TwitchLoginScopes.cs` `Viewer`). A token without them is upgraded in place by incremental consent;
  the user is never logged out.
- **Limits.** No moderation, no bot features, no history, no stored lines on a non-bot channel. The bot
  channel path above stays unchanged.

### 10. Open

Not yet landed. Each is a slice in `SHORTCOMINGS-EXECUTION-PLAN.md`:

- **Zero-width 7TV stacking** — render `Fragments[].Emote.ZeroWidth=true` emotes stacked over the preceding emote (§0 render contract); the server already emits the flag.
- **Twitch platform badge (S032)** — render the per-message platform badge on Twitch lines too (every line, no "default platform" without a badge). The multi-platform send target selector (§0, §3.3) ships with S032.
