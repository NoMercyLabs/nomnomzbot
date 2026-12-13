# Interface Specification — Music Automation Controls (silent transport/library actions + read surface)

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** `music-sr.md` §3.5 (`IMusicProvider`, `MusicProviderCapabilities`), §3.10 (`IMusicProviderManageApi`) — both entirely reused, zero new provider methods; `commands-pipelines.md` §3.13 (`ICommandAction` canonical contract); `automation-api.md` (§3 `IAutomationCommandService`, `AutomationPrincipal`, scopes `invoke`/`read`/`events`, `IAutomationEventDescriptor`/`IAutomationEventRegistry` D6 auto-discovery); `stream-deck.md` (the pairing handshake this rides — unchanged, reused as-is); `widget-sdk.md` §9 (`song.changed` position-anchor payload shape, reused verbatim for the automation event); `roles-permissions.md` (Gate-2, `DangerTier`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json.

> **Why.** The existing `song_*` pipeline actions (`music-sr.md` §6: `song_request`, `song_skip`, `song_current`, `song_volume`, `song_previous`, `song_seek`) are viewer-chat-command flavored — every one posts a chat reply. A Stream Deck key (or any silent automation client) firing `PlayPause` or polling favorite-state every few seconds cannot use those without spamming chat. This spec adds a **second, silent action family** over the same already-built `IMusicProvider`/`IMusicProviderManageApi` seams — no new provider capability, no new schema, purely a fire-and-forget pipeline-action wrapper plus a typed read/event surface on the Automation API so a key can show live state (elapsed time, shuffle/repeat, saved) without polling. Built to satisfy full first-party parity with third-party Spotify control surfaces (BarRaider's Stream Deck plugin) and beyond — every `IMusicProvider`/`IMusicProviderManageApi` member gets an action, not a curated subset.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Silent action family, separate from `song_*`.** AS-BUILT: one file, `Infrastructure/Music/PipelineActions/MusicControlActions.cs` (beside the `song_*` actions), one public class per action (`MusicPlayAction`, `MusicSeekAction`, …), each implementing the canonical `ICommandAction`. Category is the shared `pipeline.category.music` (`LocalizedText`) — there is no separate "Music Control" category. Actions are found by the `ICommandAction` assembly scan (`AddImplementationsOf<ICommandAction>`) — no registration edit. None post a chat reply — result surfaces only via the caller (pipeline execution result / `AutomationInvokeResult`). Existing `song_*` actions are untouched. |
| D2 | **Both discrete and toggle/cycle actions ship — no curation.** Every `IMusicProvider`/`IMusicProviderManageApi` member that makes sense as a single fire gets a discrete action (`music_play`, `music_pause`, `music_save_track`, …) **and**, where the member has an observable on/off/mode state, a convenience toggle/cycle wrapper (`music_play_pause`, `music_toggle_shuffle`, `music_cycle_repeat`, `music_toggle_saved`) that reads current state via `GetCurrentTrackAsync`/`AreTracksSavedAsync` then flips it. A pipeline (or a Stream Deck key) picks whichever fits — this is the full hook surface, not a subset. |
| D3 | **Read surface added to `IAutomationCommandService`, scope `read`.** `GetNowPlayingAsync`, `GetDevicesAsync`, `GetPlaylistsAsync` — thin wrappers over `IMusicProvider.GetCurrentTrackAsync`/`GetDevicesAsync` and `IMusicProviderManageApi.ListPlaylistsAsync`. Needed for: (a) a key's *initial* paint before the first event arrives, (b) a device/playlist picker in a client's property-inspector-equivalent UI. Same `CAPABILITY_UNSUPPORTED` failure shape as every other music surface. |
| D4 | **`song.changed` becomes a public automation event.** Register `SongChangedAutomationEventDescriptor : IAutomationEventDescriptor` (auto-discovered, `automation-api.md` D6) wrapping `SongChangedEvent` (`Domain/Music/Events/`), the domain event that already drives the overlay now-playing widget (`widget-sdk.md` §9). AS-BUILT: `SongChangedEvent` is built by `SongChangedProjector` through the shared `MusicAutomationProjection`, so the descriptor is a field-for-field passthrough to `AutomationNowPlayingDto` (no re-derivation). Payload is the position-anchor shape (`title, artist, durationMs, positionMs, isPlaying, serverTime`) **plus `isSaved: bool?`**, `shuffleEnabled`/`repeatMode`, and the as-built extras `volumePercent`, `albumArtUrl` and the seven live capability flags (`canSetShuffle`, `canSetRepeat`, `canSkipNext`, `canSkipPrevious`, `canSeek`, `canPause`, `canResume`). `serverTime` is the event's `OccurredAt`. Automation clients subscribe once (scope `events`) and extrapolate position locally exactly like overlay widgets do — no per-second polling from any client, Stream Deck included. |
| D5 | **Gate-2:** new action key `music:control:write` — one seeded floor, **Broadcaster** (every action here operates the broadcaster's own connected Spotify/YouTube account); a broadcaster delegates it per channel via `ChannelActionOverride` (lowering to Moderator or granting a named user), never a second seeded floor. Governs which `AllowedPipelineIds`/scopes a management-plane token mint can grant; the existing `automation:tokens:write` still governs minting the token itself. Read methods ride existing scope `read` — no new key needed for reads. |
| D6 | **Schema: none.** Every action/read is a wrapper over already-schema'd surfaces (`music-sr.md`, `automation-api.md` P.17). No new tables, no new domain events beyond the existing `song.changed` source event carrying the extra now-playing fields on its **public** (automation) payload — the extra fields ride the event and `AutomationNowPlayingDto` (as-built above), not a schema change. |

---

## 1. Entities

**None.** Zero new tables — see D6.

---

## 2. Domain events

**None new.** `SongChangedAutomationEventDescriptor` (D4) is an `IAutomationEventDescriptor` over the existing `SongChangedEvent` (`widget-sdk.md` §9's source), not a new `DomainEventBase` subtype. `isSaved` is resolved once, at publish time, by `MusicAutomationProjection` via `IMusicProviderManageApi.AreTracksSavedAsync` (single-track) — cheap, capability-gated (`Library` absent ⇒ `isSaved: null`, never a failed projection).

---

## 3. Service interfaces

### 3.1 Pipeline actions — `NomNomzBot.Infrastructure.Music.PipelineActions` (`MusicControlActions.cs`)

Each `: ICommandAction` (AS-BUILT contract, `NomNomzBot.Application.Abstractions.Pipeline`: `string ActionType`, `LocalizedText Category`, `LocalizedText Description`, optional `Fields` (`PipelineActionFieldDescriptor`s the builder renders), `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`; params read with `action.GetString/GetInt`, tenant = `ctx.BroadcasterId`). The `Type` column below is the `ActionType`. Actions call `IMusicService` (the active-provider seam `song_*` also uses) and, for library/playlist/follow, `IMusicProviderManageApi`. All resolve the broadcaster's active provider the same way `song_*` does; all fail `CAPABILITY_UNSUPPORTED` when the required `MusicProviderCapabilities` flag is absent, `PREMIUM_REQUIRED` on the same Spotify-transport 403 path `song_*` already surfaces, `MISSING_SCOPE` when the provider connection lacks the needed OAuth scope. None post to chat.

| `Type` | Params | Capability required | Calls |
|---|---|---|---|
| `music_play` | `{}` | `PlaybackControl` | `PlayAsync` |
| `music_pause` | `{}` | `PlaybackControl` | `PauseAsync` |
| `music_play_pause` | `{}` | `PlaybackControl`, `NowPlaying` | `GetCurrentTrackAsync().IsPlaying` → `PauseAsync`/`PlayAsync` |
| `music_next` | `{}` | `Skip` | `SkipAsync` |
| `music_previous` | `{}` | `Previous` | `PreviousAsync` |
| `music_set_volume` | `{ volume: int 0-100 }` (supports `{var}`) | `Volume` | `SetVolumeAsync` |
| `music_seek` | `{ positionSeconds: int }` (supports `{var}`) | `Seek` | `SeekAsync` |
| `music_set_shuffle` | `{ enabled: bool }` | `Shuffle` | `SetShuffleAsync` |
| `music_toggle_shuffle` | `{}` | `Shuffle`, `NowPlaying` | reads `NowPlaying.ShuffleEnabled` → `SetShuffleAsync(!current)` |
| `music_set_repeat` | `{ mode: "off"\|"track"\|"context" }` | `Repeat` | `SetRepeatAsync` |
| `music_cycle_repeat` | `{}` | `Repeat`, `NowPlaying` | reads `NowPlaying.RepeatMode` → advances `Off→Track→Context→Off` → `SetRepeatAsync` |
| `music_transfer_device` | `{ deviceId: string }` (supports `{var}`) | `TransferDevice` | `TransferPlaybackAsync(deviceId, play: true)` |
| `music_save_track` | `{}` | `Library`, `NowPlaying` | current track's `TrackUri` → `SaveTracksAsync([uri])` |
| `music_unsave_track` | `{}` | `Library`, `NowPlaying` | current track's `TrackUri` → `RemoveSavedTracksAsync([uri])` |
| `music_toggle_saved` | `{}` | `Library`, `NowPlaying` | `AreTracksSavedAsync([uri])[0]` → `RemoveSavedTracksAsync`/`SaveTracksAsync` |
| `music_add_to_playlist` | `{ playlistId: string }` (supports `{var}`) | `Playlists`, `NowPlaying` | current track's `TrackUri` → `AddPlaylistTracksAsync(playlistId, [uri])` |
| `music_remove_from_playlist` | `{ playlistId: string }` (supports `{var}`) | `Playlists`, `NowPlaying` | current track's `TrackUri` → `RemovePlaylistTracksAsync(playlistId, [uri])` |
| `music_follow_artist` | `{}` | `Library`, `NowPlaying` | current track's primary artist id → `FollowAsync(target: Artist, artistId)` |
| `music_unfollow_artist` | `{}` | `Library`, `NowPlaying` | current track's primary artist id → `UnfollowAsync(target: Artist, artistId)` |

**Extra actions built beyond the table** (same file, same silent contract): `music_volume_up` / `music_volume_down` (`step` param; read the active device's volume, then set it), `music_volume_mute` (toggles 0 ↔ the remembered pre-mute level via `IMuteVolumeMemory`; optional `unmuteVolume` fallback), and `play_track_once` (`track_uri`; plays one track now via `IMusicService.PlayTrackOnceAsync`, and `PlayOnceResumeHandler` restores what was playing afterwards — never touches the song-request fair queue). The three save/unsave/toggle actions also publish `TrackSavedChangedEvent` so the overlay's heart animation reacts at once.

`music_*` actions needing "current track's artist id" read it from the `NowPlaying` returned by `IMusicService.GetNowPlayingAsync` (`ArtistId` is already carried, as it is on `TrackInfo`) — no second provider round-trip.

### 3.2 Read surface — extend `IAutomationCommandService` (`automation-api.md` §3)

```csharp
public interface IAutomationCommandService
{
    // ...existing InvokePipelineAsync / ListPipelinesAsync / ListCommandsAsync / GetInfoAsync / SendChatAsync...

    // Scope `read`. Capability-gated identically to the pipeline actions above.
    Task<Result<AutomationNowPlayingDto>> GetNowPlayingAsync(AutomationPrincipal principal, CancellationToken ct = default);
    Task<Result<IReadOnlyList<AutomationDeviceDto>>> GetDevicesAsync(AutomationPrincipal principal, CancellationToken ct = default);
    Task<Result<IReadOnlyList<AutomationPlaylistDto>>> GetPlaylistsAsync(AutomationPrincipal principal, int limit = 20, int offset = 0, CancellationToken ct = default);
}

// NomNomzBot.Application.AutomationApi.Dtos (AS-BUILT)
public sealed record AutomationNowPlayingDto(
    string? Title, string? Artist, int DurationMs, int PositionMs,
    bool IsPlaying, bool ShuffleEnabled, string RepeatMode, bool? IsSaved,
    DateTimeOffset ServerTime, int VolumePercent, string? AlbumArtUrl,
    bool CanSetShuffle = true, bool CanSetRepeat = true, bool CanSkipNext = true,
    bool CanSkipPrevious = true, bool CanSeek = true, bool CanPause = true, bool CanResume = true
);
public sealed record AutomationDeviceDto(string Id, string Name, string Type, bool IsActive, int? VolumePercent);
public sealed record AutomationPlaylistDto(string Id, string Name, string Uri, int TrackCount, string? ImageUrl);
```

`GetNowPlayingAsync` maps `IMusicService.GetNowPlayingAsync` + one `AreTracksSavedAsync` call through the static `MusicAutomationProjection.ToNowPlayingAsync(NowPlaying, provider, broadcasterId, manageApi, timeProvider, ct)` (`Infrastructure/AutomationApi/Events/`), the same projection `SongChangedProjector` uses when it builds `SongChangedEvent` — so the REST read and the event payload can never drift. `GetDevicesAsync`/`GetPlaylistsAsync` map `IMusicProvider.GetDevicesAsync`/`IMusicProviderManageApi.ListPlaylistsAsync` 1:1.

### 3.3 Event descriptor

```csharp
namespace NomNomzBot.Infrastructure.AutomationApi.Events;

// AS-BUILT: IAutomationEventDescriptor = PublicName + Description + DomainEventType + ProjectPayload.
public sealed class SongChangedAutomationEventDescriptor : IAutomationEventDescriptor
{
    public string PublicName => "song.changed";
    public string Description => "The broadcaster's now-playing track/state changed.";
    public Type DomainEventType => typeof(SongChangedEvent); // Domain/Music/Events — the widget-sdk.md §9 source event
    public object ProjectPayload(DomainEventBase domainEvent) =>
        new AutomationNowPlayingDto(/* field-for-field from the SongChangedEvent */); // already built via MusicAutomationProjection
}
```

**Move to the unified event catalog.** The per-event `IAutomationEventDescriptor` (and `AutomationEventRegistry`, which fails fast on duplicate names/types) is the as-built seam. Slice **S-AUTOMATION-EXPOSE-ALL** (`automation-api.md` D6, `dev-platform.md` §1–§2) replaces it with the unified `EventCatalog` (`[Event]`/`[NotExposed]`/`[Pii]` attributes on the domain events), and `song.changed` then comes from `SongChangedEvent`'s catalog entry. When that lands, `SongChangedAutomationEventDescriptor` is deleted; the payload shape and `MusicAutomationProjection` stay, because the projection is what builds `SongChangedEvent` itself.

---

## 4. REST surface

No new controller. Extends the existing data-plane routes (`automation-api.md` §4, `/automation/v1/*`, `IAutomationTokenAuthenticator`-authed):

| Verb | Path | Scope | Response |
|---|---|---|---|
| GET | `/automation/v1/music/now-playing` | `read` | `StatusResponseDto<AutomationNowPlayingDto>` |
| GET | `/automation/v1/music/devices` | `read` | `StatusResponseDto<IReadOnlyList<AutomationDeviceDto>>` |
| GET | `/automation/v1/music/playlists?limit=&offset=` | `read` | `StatusResponseDto<IReadOnlyList<AutomationPlaylistDto>>` (`limit` 1–50, default 20; `offset` ≥ 0) |

The `music_*` pipeline actions carry no dedicated route — they run exclusively through the existing `POST /automation/v1/invoke` (and the ordinary in-dashboard pipeline editor/manual trigger, same as any other `ICommandAction`).

---

## 5. DI & testing

AS-BUILT: no installer names any of these. The `music_*` and `play_track_once` actions ride the `ICommandAction` scan (`AddImplementationsOf<ICommandAction>`, backend-structure.md §4); `SongChangedAutomationEventDescriptor` rides the `IAutomationEventDescriptor` scan into `AutomationEventRegistry`; the three reads live on the existing `AutomationCommandService`. No new DI module.

**Tests (prove behavior, not surface):**
- Each `music_*` action: capability present → calls the right provider member with the right args (verify via provider test double, not "no exception"); capability absent → `CAPABILITY_UNSUPPORTED`, provider member never invoked.
- Toggle actions (`music_play_pause`, `music_toggle_shuffle`, `music_cycle_repeat`, `music_toggle_saved`): given a fixed current-state fixture (playing/shuffled/repeat mode/saved), asserts the *opposite* state is what gets written — not just "some write happened."
- `GetNowPlayingAsync`/event descriptor share `MusicAutomationProjection`: one test proves the REST read and the event payload produce byte-identical DTOs for the same domain state (guards the "never drift" claim in §3.2).
- `isSaved` on a provider without `Library` capability → `null`, not a thrown `CAPABILITY_UNSUPPORTED` (projection must degrade gracefully since it's read-implicitly on every `song.changed` event, not requested per-call).
- `GetDevicesAsync`/`GetPlaylistsAsync`: capability-gated identically to their action counterparts; playlist pagination matches the existing dashboard-facing pagination contract (no `pageSize` ignored — `pagination-cap-bug-and-plan` regression class).
- Gate-2: minting an automation token without `music:control:write` on the actor's role still succeeds for non-music scopes but the resulting token's pipeline-invoke of a `music_*`-containing pipeline is rejected — proves the new key actually gates, not just exists.

---

## 6. Decisions (resolved)

Silent `MusicControlActions` family separate from chat-flavored `song_*` (D1); full discrete + toggle/cycle hook coverage, no curated subset (D2); `read`-scoped now-playing/devices/playlists surface on `IAutomationCommandService` for initial paint + pickers (D3); `song.changed` promoted to a public automation event carrying `isSaved`/`shuffleEnabled`/`repeatMode`, position-anchor shape reused verbatim from `widget-sdk.md` §9 (D4); new Gate-2 `music:control:write`, `Critical` tier (D5); zero schema changes (D6).

---

## 7. Music control grid (dashboard Music page; NOT BUILT)

Owner ask (2026-10-16, verbatim in `../owner-words.md`): all Stream Deck music buttons on the Music page as a pick-and-place grid, replacing the centered transport row; the streamer drops controls where they please, with options such as the playlist for "add to playlist". Code check 2026-12-13: no `MusicControlLayout` in `server/` or `dashboard/`.

**Control set.** The 22 backend `music_*` types of §3.1 (Now Playing stays the Now Playing card, not a cell). Per-type options are the keys the Stream Deck plugin sends (`tools/streamdeck/music/src/actions/*.ts`): `volume` 0-100, `step` (10), `unmuteVolume` (50), `positionSeconds`, `enabled`, `mode` off|track|context, `deviceId` and `playlistId` from pickers. The grid drops the plugin's per-key `backgroundColor` (design tokens decide the look).

**Gaps on the page today.** `MusicView.vue` wires only pause, resume and skip. `NowPlayingCard.vue` emits previous, seek, volume, shuffle and repeat unwired. The server has routes for previous, volume, seek, shuffle, repeat, devices, transfer and playlists. New server routes are needed for save/unsave/toggle-saved track, add/remove playlist and follow/unfollow artist, plus mute-level memory for mute/unmute.

**Decisions.**
- G1 One run path: `POST /channels/{channelId}/music/controls/run` with `{ type, options }` runs the same `music_*` `ICommandAction` the Stream Deck uses. Errors `CAPABILITY_UNSUPPORTED`, `PREMIUM_REQUIRED`, `MISSING_SCOPE` pass through.
- G2 Gate `music:remote:control` for run and layout routes; the playlist picker route accepts either that key or `music:library:write`.
- G3 The layout is per-channel server data, one row (`MusicControlLayout`: `BroadcasterId` unique, `Columns` 4-8 default 6, `Rows` 1-4 default 2, `CellsJson` max 16 KB of `{ cell, type, options }`, `UpdatedAt`, `UpdatedByUserId`), not `useLocalStorage`. Both migration sets. Edit mode is transient.
- G4 `GET/PUT/DELETE controls/layout`. Save publishes one `ChannelConfigChangedEvent` with `Domain = "music-control-grid"`, `Action = "updated"` (reuses the ConfigChanged pipe). An unknown `type`, duplicate `cell` or wrong option shape is a 400; shrinking under a placed control is a 409.
- G5 Fixed cell grid (not free x/y). Drag and drop uses `sortablejs` with `useSortable` from `@vueuse/integrations`, already in `dashboard/package.json`.
- G6 Pickers live in the control's options popover (playlist select from `GET music/playlists`, device select from `GET music/devices`). A control with an unset option stays inert with a warning badge.
- G7 Default layout when no row: Previous, Play/Pause, Next, Toggle Shuffle, Cycle Repeat, Favorite Toggle. Save on Done (one PUT, one event), no autosave. Streamer and moderators only, no overlay or viewer panel.
- G8 UI: icon-only `size="icon"` buttons; "Edit controls" is `outline`, "Done" the one primary while editing. Files under `dashboard/src/views/dashboard/music/components/`: `ControlGrid.vue`, `ControlCell.vue`, `ControlPicker.vue`, `ControlOptions.vue`, `controlCatalog.ts`; hooks in `dashboard/src/api/musicControls.ts`. Live state (shuffle, repeat, volume) comes from `GET music/queue` `nowPlaying`; `isSaved` and capability flags come from `MusicAutomationProjection` (never guessed).

**Slices (each vertical).** S1 dashboard hooks for the existing routes, wired to the `NowPlayingCard` events. S2 server `controls/run` plus `isSaved` and capability flags on the dashboard now-playing DTO plus mute memory. S3 storage, layout service, layout routes, ConfigChanged event, both migrations, tests. S4 `ControlGrid`, `ControlCell`, `ControlPicker`, `controlCatalog`, default layout, view mode. S5 edit mode: drag, swap, remove, resize, options popover. S6 live check with a throwaway channel row, side by side with the Stream Deck key set. S1 and S3 run in parallel; S2 follows S1; S4 needs S2 and S3; S5 follows S4.

**Tests that prove behavior.** Save then read returns identical cells; shrink under a placed control returns 409 and leaves the row unchanged; tenant isolation on the row; one `ChannelConfigChangedEvent` per save; run calls the matching provider member with the given options, and a missing capability returns `CAPABILITY_UNSUPPORTED` without invoking it; dropping a picker item on cell 7 produces a PUT body with `cell: 7`; a `music-control-grid` hub event refetches the layout; `scripts/refresh-openapi` and the schema drift check pass.
