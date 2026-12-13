# Spec: music and media share

> Merged on 2026-12-13 from 5 files. Song requests, playback determinism, music controls and media share specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/music-sr.md` (2026-10-18)
- `design/spec/music-playback-determinism.md` (2026-12-01)
- `design/spec/music-automation-controls.md` (2026-09-30)
- `design/spec/music-control-grid.md` (2026-10-16)
- `design/spec/media-share.md` (2026-10-28)

<!-- merged-from: design/spec/music-sr.md | last change 2026-10-18 -->

# Interface Specification — `music-sr` subsystem

**Status:** As-built reference + target design. What ships today is the in-memory `FairQueue<T>` song-request queue described in *As-built* below. The relational model in §1–§2 and every service, route and action marked **target** are the unbuilt design; each awaits an owner build-or-cut decision, and none is scheduled. Do not code from a **target** block without that decision.
**Area:** ONE interleaved fair song-request queue across Spotify + YouTube (drip-feed/browser-source playback sequencer), track metadata, request provenance, tiered allowances, public SR-page tokens, now-playing widget feed.
**Conventions:** C# namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; Nullable enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI (no MediatR, no Roslyn); responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PKs = `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter.

> **Migration note — as-built.** The queue is one in-memory `FairQueue<SongRequestEntry>` per channel, held by the singleton `ISongRequestQueueStore`. `SongRequestQueueItem` is a **restart mirror** of that queue, not a queue of record: `SongRequestQueuePersistence` rewrites a channel's rows after every mutation and `SongRequestQueueRestoreHostedService` replays them at startup. The relational model in §1 (`SongRequestQueues`, `SongRequestItems`, `SongRequestTrustScores`, the raffle and bump tables, `MusicProviderConfig`) is the **unbuilt target**. Provider connection lives in `IntegrationConnections`; the SR/music settings are the `music:config` key-value blob read by `IMusicConfigService`. Every signature in §3 that differs from the code is labelled **target**. Where a type already exists, extending it in place stays the intent (no parallel `ISongRequestService` next to `IMusicService`).

## As-built (what ships today)

**Queue.** `FairQueue<SongRequestEntry>` (`Infrastructure/Music/FairQueue.cs`, behind `Domain/Music/Interfaces/IFairQueue.cs`) is the ordering authority, one per channel, held in the singleton `ISongRequestQueueStore` (`Infrastructure/Music/SongRequestQueueStore.cs`), keyed by the broadcaster id string. The store also holds the one **in-flight** entry (the request already handed to the provider), its 30 s re-check schedule, and a per-channel handover lock. Playback is drip-fed: `MusicService` hands the head to the provider when the provider is idle, and `SongRequestQueueReconciler` (an `IEventHandler<PlaybackStateChangedEvent>`) removes an entry once live playback shows it has started and hands over the next. `MusicStatePollingService` polls every connected provider at 1 s and publishes `PlaybackStateChangedEvent`.

**Queue mirror.** `SongRequestQueueItem` (`Domain/Music/Entities/`) — `Id Guid`, `BroadcasterId string(50)`, `Sequence long` (play-order index; unique with `BroadcasterId`), `OwnerKey`, `TrackUri`, `TrackName`, `Artist`, `ImageUrl?`, `DurationMs`, `CreatedAt`, `IsInFlight`, `Cost`, `RequesterUserId Guid?`, `Code`. `ISongRequestQueuePersistence.SyncAsync` replaces a channel's whole row set in one transaction after every accepted mutation (write-through). `SongRequestQueueRestoreHostedService` replays fresh queues at startup (freshness window 4 h; a stale queue is purged and announced with `SongRequestQueueRestoreDiscardedEvent`); a run-once lease keeps two overlapping instances from restoring twice.

**Blocked tracks.** `BlockedTrack` (`Domain/Music/Entities/`, soft-deletable, `ITenantScoped`, `BroadcasterId Guid`, `Provider`, `TrackUri`, `Title`, `Reason?`, `BlockedByUserId?`) behind `IBlockedTrackService` (`BlockAsync`, `UnblockAsync`, `ListAsync`, `IsBlockedAsync`). The admission path refuses a blocked track with `TRACK_BLOCKED` before it reaches the fair queue. Dashboard routes and the `song_ban` action feed it (§5.1, §6).

**Song codes.** `SongCode` (`Domain/Music/ValueObjects/SongCode.cs`) is a 4-character speakable handle drawn from a 25-character unambiguous alphabet, unique within a channel's queue, carried on `SongRequestEntry.Code` and `SongRequestQueueItem.Code`. Viewers name a request with it: `!wrongsong K7QM` (`song_wrong`).

**Actions** (`Infrastructure/Music/PipelineActions/`, §6): `song_request`, `song_skip`, `song_current`, `song_queue`, `song_volume`, `song_previous`, `song_pause`, `song_resume`, `song_ban`, `song_wrong`, `song_request_favorite`, `playlist_add`, plus `play_track_once` and 22 `music_*` provider-control actions (`MusicControlActions.cs`).

**Events** (`Domain/Music/Events/`, all on `DomainEventBase`): `SongRequestedEvent`, `SongSkippedEvent`, `TrackChangedEvent`, `SongRequestQueueChangedEvent` (carries `Items`, the top-of-queue snapshot), `SongRequestLostAtProviderEvent`, `SongRequestQueueRestoreDiscardedEvent`, `PlaybackStateChangedEvent`, `SongChangedEvent`, `TrackSavedChangedEvent`. Handlers: `SrQueueBroadcastHandler` (pushes the snapshot to `sr_queue` widgets and the dashboard `sr_queue_changed` method), `SongRequestQueueReconciler`, `SongChangedProjector`, `PlayOnceResumeHandler`, `SongRequestLostAtProviderChatNotice`.

**Services.** `IMusicService`, `IMusicConfigService`, `IBlockedTrackService`, `ISongRequestPageTokenService` (Scoped, by convention scan); `IMusicProvider` (`SpotifyMusicProvider`, `YouTubeMusicProvider`; Scoped, multi-binding); `IMusicRemoteProvider` (residual paged-playlists and play-context surface); `IMusicProviderManageApi` (§3.10, built); `ISongRequestQueueStore`, `INowPlayingCache`, `IMuteVolumeMemory`, `IPlayOnceResumeTracker` (Singleton); `ISongRequestQueuePersistence`, `ISongRequestHandover` (Scoped); `ISongRequestHistoryBackfill`, `ILegacySongRequestImporter`. **Hosted services:** `SongRequestQueueRestoreHostedService`, `MusicStatePollingService`.

**Not built (target):** `SongRequestQueues`, `SongRequestItems`, `SongRequestTrustScores`, the raffle and bump tables, `MusicProviderConfig`, `IMusicProviderRegistry`, `ISongRequestQueueStateService`, `ISongRequestTrustService`, `ISongRequestSequencer` (+ its loop), `INowPlayingFeed`, `ISongRequestBumpService`, the three-band model, the paid lane, `MinYouTubeTrustScore`, `SongRequestRejectedEvent`, `SongRequestRaffleEvent`, and the actions `song_bump`, `song_raffle`, `song_raffle_enter`.

---

## 1. Entities (owned by this subsystem — defined in the LOCKED schema, not redefined here)

**Target — none of these tables exists except as noted in *As-built* (`SongRequestQueueItem` is a restart mirror; `BlockedTrack` is built).** All from `.claude/docs/design/2026-06-16-database-schema.md`. This subsystem **owns** L.4/L.5/L.6, the song-bump raffle tables L.7/L.8/L.9, and the generic provider config table `MusicProviderConfig` (E.5). It **reads** `IntegrationConnections`/`IntegrationTokens` (Domain E, owned by integrations) and `Channels.OverlayToken` (A.2, owned by identity), and **debits channel points through** the economy `CatalogPurchases` (K.11, owned by economy) for raffle entry — the same `CatalogPurchaseId` link the paid lane uses (§3.8/§3.11).

| Table | Schema ref | Key fields (type) this subsystem touches |
|---|---|---|
| **`SongRequestQueues`** | L.4 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, **Unique**)`; `IsOpen bool`; `IsPaused bool`; `MaxQueueLength int`; `AllowExplicit bool`; `MinYouTubeTrustScore decimal(8,4)?` (broadcaster-set YouTube auto-approval floor; Spotify never trust-gated; `Vip`/`Moderator`-and-above bypass by role); `SubscriberOnly bool`; `MinStandingToRequest string(20) [VC:enum]` (community-standing floor to submit; default `everyone`); `EnabledProviders text [VC:JSON] List<string>` (subset of `["spotify","youtube"]` — which providers accept requests; one or both); `ProviderPriority text [VC:JSON] List<string>` (preferred provider for AMBIGUOUS requests + the cross-resolve target — §3.1); `CrossResolveForeignLinks bool` (default true); `PendingLimits text [VC:JSON] Dictionary<string,int?>` (per-standing concurrent-pending cap; keys are `CommunityStanding` names `everyone`/`subscriber`/`vip`/`artist`/`moderator` + `broadcaster`; `null`=unlimited; defaults 2/4/10/10/null/null; each platform connection's badge set maps onto these names — Twitch sub tiers, Kick subs, YouTube members all resolve to `subscriber`); `PaidPendingLimit int?` (channel-point lane cap, null=off); `PaidExtraSlotEnabled bool` (default false); `QueueJumpEnabled bool` (default false); `PerStreamLimit int?` (lifetime-in-stream per-user, null=off); `MaxDurationFreeSeconds int` (default 360); `MaxDurationPaidSeconds int` (default 600); `StripYouTubeAds bool` (default true); `AutoBumpFirstSong bool` (default false — each requester's FIRST song this stream lands in the auto-bump band, §3.8); `RaffleEnabled bool` (default false); `RaffleEntryCost int` (default 0, channel points); `RaffleTicketsPerUser int` (default 1); `RaffleWinnerCount int` (default 1); `RaffleIntervalMinutes int?` (null = manual-only `!raffle`; value = auto-run cadence); `SpotifyLockedDeviceId string(255)?`; `SpotifyLockedDeviceName string(255)?`; `CreatedAt/UpdatedAt`. One row per channel (`BroadcasterId` **Unique** — the one channel, D1) — the single interleaved fair queue both providers feed, **shared across every platform connection of the channel** (a Twitch request and a Kick request from the same human land in the one queue; each item records the `Provider` it came from). `MaxPerUser` **removed** (superseded by `PendingLimits`). |
| **`SongRequestItems`** `[soft-delete]` | L.5 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, Index)`; `QueueId Guid (FK→SongRequestQueues, Index)`; `Provider string(20) [VC:enum]` (`spotify`\|`youtube`); `ProviderTrackId string(255) Index`; `Title string(500)?`; `Artist string(500)?`; `DurationSeconds int?`; `ThumbnailUrl string(2048)?`; `RequestedByUserId Guid (FK→Users, Index)`; `RequestedByProvider string(20) [VC:enum Platform]` + `RequestedByProviderUserId string(100) Index` **[PII-hash]** (the platform connection the request arrived on; `RequestedByTwitchUserId string(50)?` stays as a **nullable** Twitch projection); `RequestedByDisplayNameSnapshot string(255)?` **[PII-scrub]**; `Position int Index`; `Status string(20) [VC:enum] Index` (`queued`\|`playing`\|`waiting`\|`retrying`\|`played`\|`skipped`\|`rejected`); `RejectionReason string(100)?`; `RetryCount int` (default 0); `FailureReason string(100)?`; `NextRetryAt timestamp?`; `PriorityBand string(20) Index [VC:enum]` (`bump`\|`auto_bump`\|`normal`, default `normal`) — three-band ordering, bands stack bump→auto_bump→normal, `Position` orders WITHIN a band (§3.8); `BumpSource string(20)? [VC:enum]` (`raffle`\|`command`\|`redeem`; null unless `PriorityBand=bump`) — provenance for display/analytics; `CatalogPurchaseId bigint? (FK→CatalogPurchases)` (set on an opt-in queue-jump or extra-slot channel-point redeem — §3.8; null on every ordinary request); `RequestedAt timestamp`; `PlayedAt timestamp?`; `CreatedAt/UpdatedAt/DeletedAt`. Single canonical SR item; history = this table filtered by terminal `Status`. `waiting`/`retrying` = the failure taxonomy (§3.x). |
| **`SongRequestTrustScores`** | L.6 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, Index)`; `RequesterUserId Guid (FK→Users, Index)` (the one human — trust is per `Users.Id`, not per platform identity); `RequesterTwitchUserId string(50)? Index` **[PII-hash]** (nullable Twitch projection); `Score decimal(8,4)`; `TotalRequests int`; `PlayedCount int`; `SkippedCount int`; `RejectedCount int`; `IsBlocked bool Index`; `LastRequestAt timestamp?`; `CreatedAt/UpdatedAt`. **Unique** `(BroadcasterId, RequesterUserId)`. Per-requester trust to gate/prioritize. |
| **`SongRequestRaffles`** `[soft-delete]` | L.7 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, Index)`; `QueueId Guid (FK→SongRequestQueues, Index)`; `Status string(20) [VC:enum] Index` (`open`\|`drawn`\|`cancelled`, default `open`); `EntryCostSnapshot int`; `TicketsPerUserSnapshot int`; `WinnerCountSnapshot int`; `Trigger string(20) [VC:enum]` (`manual`\|`auto`); `OpenedAt timestamp`; `DrawnAt timestamp?`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId) WHERE Status='open'` (one open raffle per channel). One round per channel; config snapshotted at open so an in-flight raffle is unaffected by later L.4 edits. |
| **`SongRequestRaffleEntries`** `[append-only]` | L.8 | `Id bigint PK`; `BroadcasterId Guid (FK→Channels, Index)`; `RaffleId Guid (FK→SongRequestRaffles, Index)`; `EntrantUserId Guid (FK→Users, Index)`; `EntrantProvider string(20) [VC:enum Platform]` + `EntrantProviderUserId string(100) Index` **[PII-hash]**; `EntrantTwitchUserId string(50)? Index` **[PII-hash]** (nullable Twitch projection); `EntrantDisplayNameSnapshot string(255)?` **[PII-scrub]**; `TicketCount int` (default 1, ≤ `TicketsPerUserSnapshot`); `CatalogPurchaseId bigint? (FK→CatalogPurchases)` (channel-point debit when `EntryCostSnapshot>0`; mirrors L.5); `IsWinner bool Index` (default false); `CreatedAt Index`. **Unique** `(RaffleId, EntrantUserId)`; **Index** `(BroadcasterId, EntrantUserId)`. One entry per (raffle, user). |
| **`SongRequestBumpTokens`** | L.9 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, Index)`; `UserId Guid (FK→Users, Index)`; `UserTwitchUserId string(50)? Index` **[PII-hash]** (nullable Twitch projection); `TokenCount int` (default 0); `CreatedAt/UpdatedAt`. **Unique** `(BroadcasterId, UserId)`. Bump-token balance granted to a winner with no queued song; consumed on their next request to place it in the bump band. |
| **`MusicProviderConfig`** `[soft-delete]` | E.5 | `Id Guid PK`; `BroadcasterId Guid (FK→Channels, Index)` (ITenantScoped); `Provider string(30) Index` (registry key); `ConnectionId Guid (FK→IntegrationConnections, **Unique**)`; shared `AllowSongRequests bool`; `MaxQueueLength int`; `BlockExplicit bool`; `ProviderSettings text [VC:JSON]` (provider-specific knobs — Spotify: `Market`/`RequirePlaylistContext`/`FallbackPlaylistUri`; YouTube: `Region`/`MaxVideoDurationSeconds`/`BlockAgeRestricted`/`EmbeddableOnly`; other registered providers: their own — shape validated by the provider's registered settings schema); `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Provider)`. One row per (channel, provider); adding a provider needs no new table/migration. |
| `IntegrationConnections` (read) | E.1 | `Provider string(20)` (registry key, e.g. `spotify`\|`youtube`\|…), `Status string(20)` (`connected`\|…), `BroadcasterId Guid?` — resolves the active provider (replaces the `_db.Services` lookup). |
| `IntegrationTokens` (read, via integrations vault) | E.2 | encrypted provider tokens; never read raw here — go through the integrations token service. |
| `Channels.OverlayToken` (read) | A.2 | `string(36) Unique` — the existing opaque browser-source token the now-playing widget connects with. The **public SR-page token** is a distinct token (see §3 `ISongRequestPageTokenService`). |

**Repository/DbSet naming (EF):** `DbSet<SongRequestQueue> SongRequestQueues`, `DbSet<SongRequestItem> SongRequestItems`, `DbSet<SongRequestTrustScore> SongRequestTrustScores`, `DbSet<MusicProviderConfig> MusicProviderConfigs` on `IApplicationDbContext`. The entity classes are singular (`SongRequestItem`), DbSets plural. Access in services via `IApplicationDbContext`; controllers go through services only.

---

## 2. Domain events

**As-built shapes are listed under *As-built*; the field lists below are the target.** All inherit the canonical `DomainEventBase` (`NomNomzBot.Domain.Platform`, platform-conventions §2.0), which supplies `Guid EventId`, `DateTimeOffset OccurredAt`, `Guid BroadcasterId` (events add only payload fields, never redeclaring the base). **Four of these events already exist in `Domain/Music/Events/` and are extended in place when built** (do not create duplicates). All key/id fields are widened from raw strings to carry the persistent `SongRequestItemId Guid` so handlers can join to `SongRequestItems`.

| Event | Status | Fields (type) — all `required` unless `?` |
|---|---|---|
| **`SongRequestedEvent`** | EXISTS (`Domain/Music/Events/SongRequestedEvent.cs`; as-built fields `UserId string`, `UserDisplayName`, `TrackUri`, `TrackName`) — target below | `SongRequestItemId Guid`; `QueueId Guid`; `Provider string`; `ProviderTrackId string`; `TrackUri string`; `TrackName string`; `Artist string?`; `int DurationSeconds`; `RequestedByUserId Guid`; `RequestedByDisplayName string`; `int Position`. (Existing fields `UserId`/`UserDisplayName`/`TrackUri`/`TrackName` are retained as `RequestedByUserId`/`RequestedByDisplayName`/`TrackUri`/`TrackName`; `UserId string` → `RequestedByUserId Guid`.) |
| **`SongSkippedEvent`** | EXISTS and RAISED by `MusicService.SkipAsync` after a successful skip (`Domain/Music/Events/SongSkippedEvent.cs`; as-built fields `SkippedByUserId string` = the internal user id as text, empty when no user resolves, `TrackName`) — target below | `SongRequestItemId Guid`; `QueueId Guid`; `SkippedByUserId Guid`; `TrackName string`. (`SkippedByUserId string` → `Guid`.) |
| **`TrackChangedEvent`** | EXISTS and RAISED by `MusicStatePollingService` when a poll shows a different `TrackUri` than the previous snapshot (never on pause or volume changes) (`Domain/Music/Events/TrackChangedEvent.cs`; as-built fields `TrackName`, `Artist`, `TrackUri`, `AlbumArtUrl?`, `DurationMs`, `Provider`) — target below | `SongRequestItemId Guid?` (null if provider-native track not from queue); `TrackName string`; `Artist string`; `TrackUri string`; `AlbumArtUrl string?`; `int DurationSeconds`; `Provider string`; `RequestedByDisplayName string?`. (Existing `DurationMs int` → `DurationSeconds int` for schema parity; keep `AlbumArtUrl`.) This is the event the now-playing feed (§ `INowPlayingFeed`) fans out to overlays. |
| **`SongRequestRejectedEvent`** | NEW, target — not built (`Domain/Music/Events/SongRequestRejectedEvent.cs`) | `QueueId Guid`; `RequestedByUserId Guid`; `RequestedByDisplayName string`; `Provider string`; `RawQuery string`; `RejectionReason string` (`queue_closed`\|`queue_full`\|`pending_limit`\|`per_stream_limit`\|`min_standing`\|`explicit_blocked`\|`age_restricted`\|`too_long`\|`subscriber_only`\|`trust_too_low`\|`requester_blocked`\|`not_embeddable`\|`no_provider`\|`not_found`\|`not_found_on_target`). |
| **`SongRequestQueueChangedEvent`** | EXISTS (`Domain/Music/Events/SongRequestQueueChangedEvent.cs`; as-built payload `Items: IReadOnlyList<SongRequestQueueSnapshotItem(Title, RequestedBy, DurationSec, Code)>`, published after every queue mutation) — the fields below are the target | `QueueId Guid`; `ChangeKind string` (`item_added`\|`item_removed`\|`item_played`\|`reordered`\|`bumped`\|`cleared`\|`opened`\|`closed`\|`paused`\|`resumed`); `SongRequestItemId Guid?`; `int QueueLength`. Drives live SR-page and dashboard queue refresh over the feed. `bumped` = an item moved into the bump band (raffle win / `!bump` / queue-jump redeem) — a queue-structure reorder. |
| **`SongRequestRaffleEvent`** | NEW, target — not built (`Domain/Music/Events/SongRequestRaffleEvent.cs`) | `QueueId Guid`; `RaffleId Guid`; `Phase string` (`started`\|`drawn`); `int EntryCost`; `int WinnerCount`; `IReadOnlyList<SongRequestRaffleWinner> Winners` (empty on `started`). `SongRequestRaffleWinner` = `record(Guid UserId, string DisplayName, Guid? BumpedItemId, bool GrantedBumpToken)` — `BumpedItemId` set when the winner had a queued song moved to the bump band, `GrantedBumpToken` true when they had none and got a token instead. Overlays celebrate the start + the draw; the feed mirrors it over SignalR (§3.6). |

---

## 3. Service interfaces (full signatures)

**Target conventions** (the as-built `IMusicService` and `IMusicConfigService` still take `string broadcasterId`): all methods async, return `Task<Result<T>>` (or `Task<Result>` for void outcomes). `Guid broadcasterId` is the tenant key. Namespaces: contracts under `NomNomzBot.Application.Contracts.Music`; config/page-token services under `NomNomzBot.Application.Services` (matching the existing `IMusicConfigService` placement).

### 3.1 `IMusicService` — as-built (`Application/Music/Services/IMusicService.cs`) + target

**As-built.** Namespace `NomNomzBot.Application.Music.Services`; `broadcasterId` is a `string`; `Result` / `Result<T>` come from `Application.Common.Models`. The queue is addressed by zero-based **position**, not by item id. The gate on every request is the channel's `MusicConfig` (§3.4): `SR_DISABLED` when `IsEnabled` is off, `MIN_TRUST_LEVEL` when `requesterRoleLevel` sits below `MinTrustLevel` (a null level skips the floor check, never the `IsEnabled` check), `TRACK_BLOCKED` for a blocklisted track, `SERVICE_UNAVAILABLE` with no active provider, `NOT_FOUND` when nothing resolves.

```csharp
namespace NomNomzBot.Application.Music.Services;

public interface IMusicService
{
    Task<IReadOnlyList<MusicTrack>> SearchAsync(string broadcasterId, string query, int maxResults = 5, CancellationToken cancellationToken = default);
    Task<Result> PlayAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<Result> PauseAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<Result> SkipAsync(string broadcasterId, string skippedByUserId, CancellationToken cancellationToken = default); // the actor is resolved to the internal user id for SongSkippedEvent
    Task<Result> PreviousAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<MusicQueue> GetQueueAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<Result> AddToQueueAsync(string broadcasterId, string trackUri, string? requestedBy = null,
        CancellationToken cancellationToken = default, string? requesterUserId = null);                    // the one admission path
    Task<Result<MusicTrack>> RequestTrackAsync(string broadcasterId, string query, string? requestedBy = null,
        int? requesterRoleLevel = null, CancellationToken cancellationToken = default, string? requesterUserId = null); // the !sr entry point
    Task<Result> SetVolumeAsync(string broadcasterId, int volume, CancellationToken cancellationToken = default);
    Task<NowPlaying?> GetNowPlayingAsync(string broadcasterId, CancellationToken cancellationToken = default, bool isBackgroundPoll = false);
    Task<Result> PlayTrackOnceAsync(string broadcasterId, string trackUri, CancellationToken cancellationToken = default);
    Task<bool?> TryGetCachedIsPlayingAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<string?> GetActiveProviderKeyAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<string?> GetActiveProviderAuthStatusAsync(string broadcasterId, CancellationToken cancellationToken = default); // needs_reauth | forbidden | null
    Task<bool> RemoveFromQueueAsync(string broadcasterId, int position, CancellationToken cancellationToken = default);
    Task<bool> PromoteToTopAsync(string broadcasterId, int position, CancellationToken cancellationToken = default);
    Task<Result<BlockedTrackDto>> BanQueuedTrackAsync(string broadcasterId, int position, string? blockedByUserId = null, CancellationToken cancellationToken = default);
    Task<Result> SeekAsync(string broadcasterId, int positionMs, CancellationToken cancellationToken = default);            // milliseconds
    Task<Result> SetShuffleAsync(string broadcasterId, bool enabled, CancellationToken cancellationToken = default);
    Task<Result> SetRepeatAsync(string broadcasterId, string mode, CancellationToken cancellationToken = default);         // off | track | context
    Task<Result> TransferPlaybackAsync(string broadcasterId, string deviceId, bool play = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MusicDeviceDto>> GetDevicesAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MusicPlaylistDto>> GetPlaylistsAsync(string broadcasterId, int offset = 0, int limit = 20, CancellationToken cancellationToken = default);
    Task<bool> PlayContextAsync(string broadcasterId, string contextUri, CancellationToken cancellationToken = default);
    Task<Result<string>> GetEmbeddedPlaybackTokenAsync(string broadcasterId, CancellationToken cancellationToken = default);
}
```

`MusicTrack`, `NowPlaying`, `MusicQueue`, `MusicQueueItem` (with `Code`), `MusicDeviceDto` and `MusicPlaylistDto` are records in the same file. There is no `RequestAsync(SongRequestInputDto)`, `MoveAsync`, `ClearAsync` or `AdvanceAsync`: the reconciler advances the queue (see *As-built*).

**Target surface (unbuilt; every signature below differs from the as-built code above).** Widen `string broadcasterId` → `Guid broadcasterId` on every existing member, convert return types to `Result<T>`, and add the persistence-backed SR members. Final surface:

```csharp
// TARGET — not the as-built namespace or signatures
namespace NomNomzBot.Application.Contracts.Music;

public interface IMusicService
{
    // ── Provider passthrough (existing, widened to Guid + Result) ──────────────
    Task<Result<IReadOnlyList<MusicTrack>>> SearchAsync(
        Guid broadcasterId, string query, int maxResults = 5, CancellationToken cancellationToken = default);
    // Searches the active provider. No state change. Returns [] on no match (success), failure only on provider error.

    Task<Result> PlayAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Resumes provider playback. Side effect: provider Play call. No queue mutation. Emits no domain event.

    Task<Result> PauseAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Pauses provider playback. Side effect: provider Pause call.

    Task<Result> SetVolumeAsync(Guid broadcasterId, int volume, CancellationToken cancellationToken = default);
    // Sets provider volume (0–100). Returns Failure("CAPABILITY_UNSUPPORTED") when the active provider's
    // Capabilities lack `Volume` (e.g. YouTube). No provider name checks — gated purely on the capability flag.

    // ── Provider remote / transport (NEW — capability-gated, no queue mutation) ──
    Task<Result> PreviousAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Provider previous-track. Gated on `Previous`; CAPABILITY_UNSUPPORTED if absent, PREMIUM_REQUIRED on non-Premium Spotify.

    Task<Result> SeekAsync(Guid broadcasterId, int positionSeconds, CancellationToken cancellationToken = default);
    // Seeks within the current track (finishes the half-spec'd `Seek` capability). Gated on `Seek`.
    // CAPABILITY_UNSUPPORTED if absent (e.g. YouTube), PREMIUM_REQUIRED on non-Premium Spotify, VALIDATION_FAILED if positionSeconds < 0.

    Task<Result> SetShuffleAsync(Guid broadcasterId, bool enabled, CancellationToken cancellationToken = default);
    // Toggles provider shuffle. Gated on `Shuffle`. CAPABILITY_UNSUPPORTED / PREMIUM_REQUIRED as above.

    Task<Result> SetRepeatAsync(Guid broadcasterId, MusicRepeatMode mode, CancellationToken cancellationToken = default);
    // Sets repeat mode (off|track|context). Gated on `Repeat`. CAPABILITY_UNSUPPORTED / PREMIUM_REQUIRED as above.

    Task<Result<IReadOnlyList<MusicDeviceDto>>> GetDevicesAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Lists the user's available playback devices. Gated on `TransferDevice`. Read-only. CAPABILITY_UNSUPPORTED if absent.

    Task<Result> TransferPlaybackAsync(
        Guid broadcasterId, string deviceId, bool startPlaying, CancellationToken cancellationToken = default);
    // Moves active playback to another of the user's devices. Gated on `TransferDevice`.
    // CAPABILITY_UNSUPPORTED / PREMIUM_REQUIRED as above, NOT_FOUND if deviceId is not one of the user's devices.

    Task<Result<NowPlayingDto>> GetNowPlayingAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Reads current track from active provider + the `playing` SongRequestItem (for RequestedBy). No state change.

    // ── Persistent song-request queue (NEW — schema L.4/L.5) ───────────────────
    Task<Result<MusicQueueDto>> GetQueueAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Reads NowPlaying + ordered queued SongRequestItems (Status=queued, ORDER BY Position). No state change.

    Task<Result<SongRequestItemDto>> RequestAsync(
        Guid broadcasterId, SongRequestInputDto input, CancellationToken cancellationToken = default);
    // Full SR pipeline: resolve requester→Users, select + cross-resolve provider (§3.1 provider model), search→resolve
    // track, recompute trust (§3.9 TrustScoreCalculator → 0–100 score + TrustTier), then run ALL gates (IsOpen,
    // MaxQueueLength, MinStandingToRequest, the per-standing PendingLimits cap (free lane) or PaidPendingLimit (paid
    // lane) + PerStreamLimit when on, AllowExplicit, MaxDurationFreeSeconds/MaxDurationPaidSeconds, the YouTube trust
    // gate (§3.9), SubscriberOnly, provider config BlockExplicit/MaxVideoDuration/BlockAgeRestricted/EmbeddableOnly).
    // PROVIDER MODEL: the queue is ONE interleaved fair queue across both providers (an item carries its own Provider).
    // Provider selection: an explicit `input.Provider` wins; a provider link/id routes to that provider; an AMBIGUOUS
    // request (bare search term, no link) routes to ProviderPriority's head among EnabledProviders. CROSS-RESOLVE: a
    // request whose link is from a provider OTHER than the resolution target (ProviderPriority head) and whose source
    // provider is not enabled is, when CrossResolveForeignLinks (L.4, default true), re-resolved by metadata
    // (title/artist) and searched on the target; no match ⇒ reject(not_found_on_target). A provider not in
    // EnabledProviders is never routed a request.
    // PENDING-LIMIT gate: PendingLimits maps the requester's effective standing (sub-tier aware) → max CONCURRENT
    // unplayed items they own in the fair queue; at/over cap ⇒ reject(pending_limit). null map value = unlimited
    // (Moderator/Broadcaster default). The paid lane (channel-point extra-slot/queue-jump) counts against PaidPendingLimit
    // instead, independent of the free cap. PerStreamLimit (when set) caps lifetime-in-stream items per user ⇒
    // reject(per_stream_limit). MinStandingToRequest below floor ⇒ reject(min_standing).
    // YouTube trust gate (BINDING): Spotify is never trust-gated (inherently safer source — it skips this check
    // entirely); a YouTube request auto-approves only when the requester's effective community standing is
    // `Vip`/`Moderator`-and-above (role bypass) OR the recomputed Score >= the broadcaster's configured
    // MinYouTubeTrustScore (L.4). Below that floor (and not bypassing by role) ⇒ reject(trust_too_low, "requires more
    // trust for YouTube — try Spotify"). MinYouTubeTrustScore null ⇒ no YouTube trust floor (auto-approve all). The
    // §3.9 TrustTier table is informative defaults only; the operative control is this configurable threshold + role bypass.
    // On accept: ENQUEUES the item into the channel's fair queue (§3.8, owner key = RequestedByUserId) and persists
    // SongRequestItem(Status=queued) with Position = fair-snapshot index under the per-tenant lock — **fair-rank order,
    // NOT FIFO tail** — increments SongRequestTrustScore.TotalRequests, hands the item to the sequencer (§3.5; pushed to
    // its provider only when it becomes the playable head), SaveChanges, emits SongRequestedEvent +
    // SongRequestQueueChangedEvent(item_added). On reject: emits SongRequestRejectedEvent, returns Failure with the
    // matching ErrorCode (VALIDATION_FAILED/RATE_LIMITED/FORBIDDEN/SERVICE_UNAVAILABLE).
    // Queue-jump / extra-slot priority placement is NOT applied here by default — both are opt-in channel-point redeem
    // paths (§3.8), off (QueueJumpEnabled/PaidExtraSlotEnabled false) unless the broadcaster enables them.
    // GROUP ASSIGNMENT (§3.8 two-group model): the item is enqueued into the normal group by default. Every admission
    // rule (blocklist, trust, caps, per-role limits, who may play what) runs FIRST; a bump never bypasses a rule.
    // When AutoBumpFirstSong (music config) is on AND this is the requester's FIRST admitted request of the current
    // stream (keyed on viewer identity + stream session), RequestAsync then calls BumpAsync(…, BumpSource.AutoFirst).
    // After enqueue (within the same UoW), calls ISongRequestBumpService.TryConsumeBumpTokenAsync (§3.11): a
    // raffle-winner bump token (L.9) bumps this request (BumpSource.Raffle). A bumped song is placed after the last
    // bumped song and before every normal song; Position is materialized under the per-tenant lock.

    Task<Result> SkipAsync(Guid broadcasterId, Guid skippedByUserId, CancellationToken cancellationToken = default);
    // Marks the `playing` item Status=skipped (+PlayedAt), asks the sequencer (§3.5) to advance to the next PLAYABLE
    // head, increments SongRequestTrustScore.SkippedCount, SaveChanges, emits SongSkippedEvent + TrackChangedEvent +
    // SongRequestQueueChangedEvent(item_played).

    Task<Result> RemoveAsync(Guid broadcasterId, Guid songRequestItemId, CancellationToken cancellationToken = default);
    // Soft-deletes a queued item (Status=skipped if it was queued), renumbers Position of trailing items under the
    // per-tenant lock, SaveChanges, emits SongRequestQueueChangedEvent(item_removed). Failure NOT_FOUND if absent.

    Task<Result<SongRequestItemDto>> MoveAsync(
        Guid broadcasterId, Guid songRequestItemId, int newPosition, CancellationToken cancellationToken = default);
    // Moves a queued item to newPosition within its band (clamped to band bounds), re-materializes Position under the
    // per-tenant lock, SaveChanges, emits SongRequestQueueChangedEvent(reordered). For mod/broadcaster drag-reorder —
    // a DURABLE manual override needing no pin flag: because the schedule is never globally re-sorted (§3.8), the moved
    // item stays where placed — later inserts splice around it and a head-pop never disturbs it. Failure NOT_FOUND if absent.

    Task<Result> ClearAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Soft-deletes all queued items (Status=skipped), SaveChanges, emits SongRequestQueueChangedEvent(cleared).

    Task<Result> AdvanceAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Track-finished transition (called by the sequencer §3.5 on track-end — Spotify poll / YouTube onStateChange):
    // marks current `playing` item Status=played (+PlayedAt), increments SongRequestTrustScore.PlayedCount, asks the
    // sequencer to promote the highest-ranked PLAYABLE item (playable-head rule) → playing and start it on its engine,
    // SaveChanges, emits TrackChangedEvent + SongRequestQueueChangedEvent(item_played). No-op success if empty; if the
    // only remaining items belong to a down provider the queue idles in `waiting`.
}
```

### 3.2 `ISongRequestQueueStateService` — NEW, target (`Application/Contracts/Music/ISongRequestQueueStateService.cs`) — not built

Queue lifecycle/config that is **not** per-track. Separated from `IMusicService` (single responsibility: queue state vs. track operations).

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface ISongRequestQueueStateService
{
    Task<Result<SongRequestQueueDto>> GetAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Reads (or lazily creates with defaults) the single SongRequestQueues row. No event on lazy-create.

    Task<Result<SongRequestQueueDto>> UpdateSettingsAsync(
        Guid broadcasterId, UpdateSongRequestQueueDto request, CancellationToken cancellationToken = default);
    // Patches IsOpen/IsPaused/MaxQueueLength/AllowExplicit/MinYouTubeTrustScore/SubscriberOnly/MinStandingToRequest/
    // EnabledProviders/ProviderPriority/CrossResolveForeignLinks/PendingLimits/PaidPendingLimit/PaidExtraSlotEnabled/
    // QueueJumpEnabled/PerStreamLimit/MaxDurationFreeSeconds/MaxDurationPaidSeconds/StripYouTubeAds. Validates
    // EnabledProviders/ProviderPriority ⊆ registered providers; PendingLimits keys ⊆ the standing/sub-tier key set.
    // SaveChanges; emits SongRequestQueueChangedEvent(opened|closed|paused|resumed) when those flags flip.

    Task<Result> SetLockedDeviceAsync(
        Guid broadcasterId, string? deviceId, string? deviceName, CancellationToken cancellationToken = default);
    // Persists SpotifyLockedDeviceId/Name (L.4) — the streamer's preferred Spotify device, remembered across sessions
    // for drip-feed playback (§3.5) and the connection nudge (§3.6). Null/null clears the lock. SaveChanges. No event.

    Task<Result> SetOpenAsync(Guid broadcasterId, bool isOpen, CancellationToken cancellationToken = default);
    // Toggle accepting requests. Emits SongRequestQueueChangedEvent(opened|closed).

    Task<Result> SetPausedAsync(Guid broadcasterId, bool isPaused, CancellationToken cancellationToken = default);
    // Toggle playback advance. Emits SongRequestQueueChangedEvent(paused|resumed).
}
```

### 3.3 `ISongRequestTrustService` — NEW, target (`Application/Contracts/Music/ISongRequestTrustService.cs`) — not built

Owns L.6 read/compute/gate/block and is the home of **Bamo's trust scoring** (full algorithm + DTOs in §3.9). Distinct from the global moderation `UserTrustScores`; this is SR-specific request trust on a **0–100** scale.

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface ISongRequestTrustService
{
    Task<Result<SongRequestTrustDto>> GetAsync(
        Guid broadcasterId, Guid requesterUserId, CancellationToken cancellationToken = default);
    // Reads (or returns default-zero) the requester's SongRequestTrustScores row. No state change.

    Task<Result<TrustEvaluationDto>> RecomputeAsync(
        Guid broadcasterId, Guid requesterUserId, TrustEvaluationInput input, CancellationToken cancellationToken = default);
    // Builds TrustContext (§3.9 input table) from the DB + the per-request `input` (provider, track + YouTube channel
    // metadata), runs TrustScoreCalculator.Calculate → 0–100, upserts SongRequestTrustScores.Score, returns the score +
    // resolved TrustTier (+ per-component breakdown). Called by IMusicService.RequestAsync before the gate.

    Task<Result<bool>> IsAllowedAsync(
        Guid broadcasterId, Guid requesterUserId, decimal? minYouTubeTrustScore, bool isYouTubeContent,
        bool bypassByRole, CancellationToken cancellationToken = default);
    // True iff !IsBlocked AND, for YouTube content only, (bypassByRole OR minYouTubeTrustScore is null OR
    // Score >= minYouTubeTrustScore). Spotify content is never trust-gated here (returns true unless IsBlocked).
    // `bypassByRole` = caller-resolved `Vip`/`Moderator`-and-above effective community standing (role bypass).
    // Pure read over the last computed Score — the configurable threshold + role bypass is the operative control,
    // not a fixed §3.9 tier band.

    Task<Result> SetBlockedAsync(
        Guid broadcasterId, Guid requesterUserId, bool isBlocked, CancellationToken cancellationToken = default);
    // Sets IsBlocked (creates row if absent). SaveChanges. No domain event (moderation-local).
}
```

### 3.4 `IMusicConfigService` — as-built (`Application/Music/Services/IMusicConfigService.cs`) + target

**As-built.** Namespace `NomNomzBot.Application.Music.Services`; `string broadcasterId`; two methods only. The settings live in the `music:config` key-value blob, not in a relational table.

```csharp
namespace NomNomzBot.Application.Music.Services;

public interface IMusicConfigService
{
    Task<Result<MusicConfigDto>> GetConfigAsync(string broadcasterId, CancellationToken cancellationToken = default);
    Task<Result<MusicConfigDto>> UpdateConfigAsync(string broadcasterId, UpdateMusicConfigDto request, CancellationToken cancellationToken = default);
}

// Application/Music/Dtos/MusicConfigDtos.cs
public sealed record MusicConfigDto(bool IsEnabled, string PreferredProvider, int MaxQueueSize,
    int MaxRequestsPerUser, bool AllowYouTube, bool AllowSpotify, string MinTrustLevel);
// PreferredProvider ∈ auto|spotify|youtube; MinTrustLevel ∈ everyone|subscribers|vip|moderators|broadcaster.
// UpdateMusicConfigDto = the same fields, all nullable, with [Range]/[RegularExpression] validation.
```

**Target (unbuilt).** Widen `string broadcasterId` → `Guid`, and **add** the generic per-provider accessors backed by the single `MusicProviderConfig` table. One pair of methods serves every provider — the `provider` registry key selects the row; provider-specific knobs ride in `ProviderSettings` and are validated by the registry.

```csharp
// TARGET — not the as-built namespace or signatures
namespace NomNomzBot.Application.Services;

public interface IMusicConfigService
{
    Task<Result<MusicConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task<Result<MusicConfigDto>> UpdateConfigAsync(
        Guid broadcasterId, UpdateMusicConfigDto request, CancellationToken cancellationToken = default);

    Task<Result<MusicProviderConfigDto>> GetProviderConfigAsync(
        Guid broadcasterId, string provider, CancellationToken cancellationToken = default);
    // Reads the MusicProviderConfig row for (broadcasterId, provider). Failure NOT_FOUND if the provider
    // is unconnected (no IntegrationConnection). Failure NOT_FOUND if `provider` is not a registered key.

    Task<Result<MusicProviderConfigDto>> UpdateProviderConfigAsync(
        Guid broadcasterId, string provider, UpdateMusicProviderConfigDto request, CancellationToken cancellationToken = default);
    // Upserts the MusicProviderConfig row (1:1 on the connected provider IntegrationConnection). Validates
    // request.ProviderSettings via IMusicProviderRegistry.ValidateSettings(provider, …) before persist
    // (Failure VALIDATION_FAILED on bad knobs). Failure NOT_FOUND if unconnected/unregistered.
}
```
Adding a provider needs **no** new method here — `provider` is the open registry key; the registry validates its settings shape.

### 3.5 `IMusicProvider` — as-built (`Domain/Music/Interfaces/IMusicProvider.cs`)

**As-built.** `IMusicProvider` takes `Guid broadcasterId` on every member, exposes a `Provider` discriminator and a `Capabilities` flagset (so the SR/now-playing logic gates on **what a provider can do**, not on its name), and `ResolveTrackAsync` (turns a raw URI/id into authoritative metadata). Implementations: `SpotifyMusicProvider`, `YouTubeMusicProvider` in `Infrastructure/Music/`. The block below is the as-built surface. **Target-only shapes** that the code does not use: `SearchAsync` returning a bare `IReadOnlyList<TrackInfo>`, `ResolveTrackAsync` returning a bare `TrackInfo?`, `GetCurrentTrackAsync` without the `isBackgroundPoll` flag — all superseded by the failure-reason tuples below.

```csharp
namespace NomNomzBot.Domain.Music.Interfaces;

public enum MusicProviderFailureReason { None, NotConnected, Unavailable, UnsupportedContentType }

[Flags]
public enum MusicProviderCapabilities
{
    None               = 0,
    Search             = 1 << 0, // can resolve a query → tracks
    Queue              = 1 << 1, // has a provider-side queue to push to
    PlaybackControl    = 1 << 2, // Play/Pause
    Volume             = 1 << 3, // SetVolume
    Skip               = 1 << 4, // Skip current track
    Seek               = 1 << 5, // seek within current track
    NowPlaying         = 1 << 6, // can report the currently-playing track
    AcceptsSongRequests = 1 << 7, // may be routed viewer song requests by the SR pipeline
    Previous           = 1 << 8, // previous-track on the provider's player
    Shuffle            = 1 << 9, // toggle shuffle on the provider's player
    Repeat             = 1 << 10, // set repeat mode (off|track|context)
    TransferDevice     = 1 << 11, // move active playback to another of the user's devices
    Library            = 1 << 12, // save/remove saved tracks, follow/unfollow, ratings
    Playlists          = 1 << 13, // create/read/update playlists + add/remove tracks
    Subscriptions      = 1 << 14, // follow/unfollow channels (YouTube subscriptions)
    EmbeddedPlayback   = 1 << 15, // an in-browser SDK player can hold a scoped token (Spotify Web Playback SDK)
}

public enum MusicRepeatMode { Off, Track, Context }   // Context = playlist/album (Spotify "context")

public sealed record MusicDeviceInfo(
    string Id, string Name, string Type, bool IsActive, int? VolumePercent);

public interface IMusicProvider
{
    string Provider { get; } // registry key ("spotify" | "youtube" | …) — selection key for ProviderPriority.

    MusicProviderCapabilities Capabilities { get; } // what this provider supports; gates routing instead of name checks.

    Task PlayAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task PauseAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task SkipAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task PreviousAsync(Guid broadcasterId, CancellationToken cancellationToken = default);                          // requires Previous
    Task SetVolumeAsync(Guid broadcasterId, int volumePercent, CancellationToken cancellationToken = default);      // requires Volume (0–100)
    Task SeekAsync(Guid broadcasterId, int positionSeconds, CancellationToken cancellationToken = default);        // requires Seek
    Task SetShuffleAsync(Guid broadcasterId, bool enabled, CancellationToken cancellationToken = default);         // requires Shuffle
    Task SetRepeatAsync(Guid broadcasterId, MusicRepeatMode mode, CancellationToken cancellationToken = default);  // requires Repeat
    Task<IReadOnlyList<MusicDeviceInfo>> GetDevicesAsync(Guid broadcasterId, CancellationToken cancellationToken = default);        // requires TransferDevice
    Task TransferPlaybackAsync(Guid broadcasterId, string deviceId, bool play, CancellationToken cancellationToken = default);      // requires TransferDevice
    Task<TrackInfo?> GetCurrentTrackAsync(Guid broadcasterId, CancellationToken cancellationToken = default, bool isBackgroundPoll = false);
    Task<(IReadOnlyList<TrackInfo> Tracks, MusicProviderFailureReason Failure)> SearchAsync(
        Guid broadcasterId, string query, int maxResults = 5, CancellationToken cancellationToken = default);
    Task<(TrackInfo? Track, MusicProviderFailureReason Failure)> ResolveTrackAsync(
        Guid broadcasterId, string uriOrId, CancellationToken cancellationToken = default);
    // Authoritative single-track metadata lookup (provider track id/uri → TrackInfo). Track null + a Failure reason if not found/unavailable.
    Task<bool> AddToQueueAsync(Guid broadcasterId, string trackUri, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(Guid broadcasterId, CancellationToken cancellationToken = default);   // the provider's own queue; null when unsupported
    Task<string?> GetEmbeddedPlaybackTokenAsync(Guid broadcasterId, CancellationToken cancellationToken = default);     // requires EmbeddedPlayback
    bool TryGetCoolingUntil(Guid broadcasterId, out DateTimeOffset until);                                              // default interface member: (false, default)
}
```
`TrackInfo` (`Domain/Music/Interfaces/IMusicProvider.cs`) already carries `ProviderTrackId`, `IsExplicit`, `IsAgeRestricted`, `IsEmbeddable`, plus `ArtistId`, playback-state fields (`IsPlaying`, `ProgressMs`, `VolumePercent`, `ShuffleEnabled`, `RepeatMode`) and the `Can*` transport flags; `DurationMs` stays. `IMusicRemoteProvider` (same folder) is the residual paged-playlists and play-context surface. The explicit/age/embeddable gates that would consume the flags are **target** (they need `MusicProviderConfig`).

**Capability set per shipped provider.** `SpotifyMusicProvider` = `Search | Queue | PlaybackControl | Volume | Skip | Seek | NowPlaying | AcceptsSongRequests | Previous | Shuffle | Repeat | TransferDevice | Library | Playlists | EmbeddedPlayback` (full remote + library/playlist manage; **no `Subscriptions`** — Spotify has no channel-follow analogue here). `YouTubeMusicProvider` = `Search | Queue | NowPlaying | AcceptsSongRequests | Library | Playlists | Subscriptions` (search-fed queue + manage surface) **minus `Volume`/`Seek`/`Previous`/`Shuffle`/`Repeat`/`TransferDevice`** — YouTube Data API has **no playback-transport control** (those ride the embedded player, not the API), so the remote-transport calls below return `CAPABILITY_UNSUPPORTED` on YouTube. `Library` on YouTube = `videos.rate` (like/dislike); `Subscriptions` = `subscriptions.insert`/`delete`. The rest of the subsystem gates purely on the capability flag — **no name checks anywhere**.

**YouTube ad-strip.** Because YouTube plays through our **browser-source player** (§3.5.2), the overlay blocks the YouTube **ad-network requests** (YouTube ads arrive as separate network requests — strippable here, unlike Spotify, which streams ads INLINE in the audio and cannot be stripped). Config `SongRequestQueues.StripYouTubeAds` (L.4, default **true**, per-channel toggle) controls it; rationale + ToS stance in §9.

**Capability-routing rules (stated once, applied everywhere):**
- The **SR pipeline** (`IMusicService.RequestAsync` provider selection) only routes a request to a provider that is in `SongRequestQueues.EnabledProviders` AND whose `Capabilities` include **`AcceptsSongRequests`** (and `Search`/`Queue` to resolve+enqueue). With both providers enabled the queue interleaves them (§3.5.2). `ProviderPriority` is the preferred provider for an **AMBIGUOUS** request (bare search, no link) and the **cross-resolve target** for a foreign-provider link (`CrossResolveForeignLinks`, §3.1) — it is **not** a "first-capable" fallback walk. A provider lacking `AcceptsSongRequests` (or absent from `EnabledProviders`) is never routed a request.
- The **now-playing feed** (`INowPlayingFeed` / `TrackChangedEvent`) accepts **any** provider whose `Capabilities` include **`NowPlaying`** — so a now-playing-only provider feeds `!song`/overlays without ever touching queue logic.
- Per-operation gates check the relevant flag and return `Failure("CAPABILITY_UNSUPPORTED")` if absent (e.g. `SetVolumeAsync` requires `Volume`, `SeekAsync` requires `Seek`, `PreviousAsync` requires `Previous`, `SetShuffleAsync` requires `Shuffle`, `SetRepeatAsync` requires `Repeat`, `TransferPlaybackAsync`/`GetDevicesAsync` require `TransferDevice`, the `IMusicProviderManageApi` library calls require `Library`, playlist calls require `Playlists`, subscription calls require `Subscriptions`).
- **Spotify playback requires Premium.** Transport/remote control on Spotify additionally needs a **Premium** account (Web API restriction). This is surfaced as a runtime **capability**, not a connect error: a remote call on a non-Premium Spotify account returns `Failure("PREMIUM_REQUIRED")` (distinct from `CAPABILITY_UNSUPPORTED`), and `IntegrationStatusDto.Capabilities["spotify.premium"]` (integrations-oauth §3) is `false` so the dashboard can disable the controls rather than letting them fail. Connect still succeeds without Premium (search/library/playlist read-write all work; only transport is gated).

### 3.5.1 `IMusicProviderRegistry` — NEW, target (`Application/Contracts/Music/IMusicProviderRegistry.cs`) — not built

Single resolution point for providers by their open registry key. Providers are DI-keyed by `Provider`; each self-registers its `Capabilities` and a settings-schema/validator (which validates the `MusicProviderConfig.ProviderSettings` JSON for that provider). Adding a provider = register the `IMusicProvider` + its settings schema here; **zero** new tables, service methods, or migrations.

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface IMusicProviderRegistry
{
    IReadOnlyList<string> Providers { get; }
    // All registered provider keys (drives ProviderPriority validation + the SR-page provider list).

    Result<IMusicProvider> Resolve(string provider);
    // The provider for a registry key. Failure NOT_FOUND if unregistered.

    bool Supports(string provider, MusicProviderCapabilities capability);
    // Convenience: does the registered provider declare this capability? (false if unregistered).

    Result ValidateSettings(string provider, string providerSettingsJson);
    // Runs the provider's registered settings-schema validator over a MusicProviderConfig.ProviderSettings blob.
    // Failure VALIDATION_FAILED with the offending field(s); used by UpdateProviderConfigAsync before persist.
}
```

**Provider KINDS the capability model accommodates** (so the extensibility is concrete, not nominal — these are *kinds* the registration seam admits, not providers this subsystem ships):
- **interactive** — `Search | Queue | PlaybackControl | AcceptsSongRequests` (+ optionally `Volume`/`Skip`/`Seek`/`NowPlaying`). The shipped Spotify/YouTube providers. Drive the live SR queue.
- **now-playing / metadata** — `NowPlaying` only. Feeds overlays and `!song`; **never** routed an SR request (no `AcceptsSongRequests`). A DMCA-safe stream-music source (e.g. Pretzel) registers as this kind: it reports the current track but isn't in the request queue.
- **library / source** — a fixed catalog of tracks (`Search` + a queue, royalty-free). A royalty-free library (e.g. StreamBeats) registers here, exposing `Search | Queue | AcceptsSongRequests` over its own catalog.

These names (Pretzel, StreamBeats) are illustrative of the kinds the model fits — they are **not** specified as providers; the point is that each slots in by registering capabilities + a settings schema, with no queue-logic or schema change.

### 3.5.2 Playback sequencing — `ISongRequestSequencer` (NEW, target — not built; today `MusicService` + `SongRequestQueueReconciler` + `MusicStatePollingService` drive playback, see *As-built*)

The fair queue (§3.8) is the **ordering authority**; the **sequencer** is the **playback driver**. It owns ONE now-playing pointer and plays strictly **one item at a time** across both providers — the queue is interleaved (item N may be Spotify, N+1 YouTube), so the sequencer drives whichever engine the playable head belongs to. Impl `SongRequestSequencer` (Infrastructure), run by the existing now-playing poller / `IHostedService` loop.

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface ISongRequestSequencer
{
    Task<Result> StartAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Begins driving the channel's queue: resolves the playable head (§playable-head), starts it on its engine
    // (Spotify drip-feed or YouTube browser-source), records it as the `playing` item. No-op if already driving.

    Task<Result> AdvanceAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Track-end transition: stops + VERIFIES the outgoing engine is stopped, then starts the next playable head on its
    // engine (engine may switch Spotify↔YouTube). Backs IMusicService.AdvanceAsync/SkipAsync. Empty/all-down ⇒ waiting.

    Task<Result<PlaybackStateDto>> GetStateAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Current driver state: PlaybackPhase (playing|waiting|paused|idle), the playing item, the active engine,
    // last-known locked-device name, and whether a Spotify device is currently reachable.

    Task<Result> PollAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // One tick of the watchdog (called by the host loop): for a Spotify head, reads /me/player for track-end (→Advance)
    // and runs the autoplay watchdog (§mutual-exclusion rule 3); detects device loss (→waiting) and recovery; for a
    // YouTube head, track-end arrives via the overlay IFrame onStateChange(ENDED) callback, not this poll.
}

public enum PlaybackPhase { Idle, Playing, Paused, Waiting }

public sealed record PlaybackStateDto(
    PlaybackPhase Phase, Guid? PlayingItemId, string? ActiveProvider,
    string? LockedDeviceName, bool SpotifyDeviceReachable);
```

**Spotify = drip-feed remote control (NOT a queue dump).** We hold the authoritative fair queue and **push only the head** to the streamer's active/locked Spotify device (play-track on `/me/player/play`), poll `/me/player` for track-end, then push the next head. We **MUST NOT** dump the queue into Spotify's native queue: the Spotify **"Add to Queue" endpoint is APPEND-ONLY** — no reorder, no remove — so dumping would destroy fair ordering, trust gating, and queue-jump. Drip-feeding keeps our queue the single source of truth. **Spotify Premium is REQUIRED** for every playback write — surfaced as the `PREMIUM_REQUIRED` capability error (§3.5) plus an onboarding note; without Premium the queue cannot drive Spotify.

**YouTube = browser-source player (StreamElements parity).** Our overlay widget (the now-playing/SR widget over `OverlayHub`) plays YouTube items via the IFrame Player API; track-end fires through `onStateChange(ENDED)` (relayed back over the hub → `ISongRequestSequencer.AdvanceAsync`); OBS captures the widget audio. **No device dependency** — a YouTube head never enters `waiting` for a device.

**Mutual exclusion / no Spotify-autoplay bleed.** Spotify's account-level **"Autoplay"** (recommendations after the queue empties) **cannot be disabled via API**, so silence is enforced ACTIVELY by four rules:
1. **Stop-and-verify on every advance.** Pause/stop the OUTGOING engine and verify it stopped (`is_playing=false` for Spotify) BEFORE starting the incoming engine.
2. **Conditional pre-load.** Only pre-load Spotify's native "next" when the upcoming item is ALSO Spotify; if the next item is YouTube, leave Spotify's native queue EMPTY.
3. **Autoplay watchdog.** If Spotify is ever observed playing a track that is NOT our expected current item (autoplay slipped through the ~1–2s end-of-track gap), pause it immediately.
4. **Empty queue: Spotify plays on.** Spotify pauses only while a request on another provider plays. Empty queue ⇒ Spotify keeps playing (its own autoplay, to the streamer's taste), and is resumed if a YouTube request paused it. Stoney, 2026-10-18: "spotify needs to continue playing".

**Playable-head rule (a down provider never blocks the queue).** The sequencer always plays the **highest-fair-ranked item that is PLAYABLE RIGHT NOW**. Items whose provider is in `waiting`/`retrying` are **SKIPPED but RETAIN their fair position** (not removed, not penalized, no rank loss). When the provider recovers they play next at their rank — **after the current song finishes** (never interrupt). If ALL remaining items belong to the down provider, the queue idles in `waiting`.

**Spotify device handling.** The streamer selects a preferred Spotify device; we persist its id + name (`SpotifyLockedDeviceId`/`SpotifyLockedDeviceName`, L.4) **across sessions** — a fully-closed Spotify reports NO devices, so the remembered name backs the nudge. On each advance/poll: when the active device differs but the locked one is reachable (`GetDevicesAsync`), auto-`TransferPlaybackAsync` to it; when no device is reachable, enter `waiting`. `GetDevicesAsync`/`TransferPlaybackAsync` stay capability-gated (`TransferDevice`) + Premium-gated.

**Connection-state detection + nudge.** On `stream.online` and continuously (the poll tick): if a Spotify item needs playback and no reachable device exists ⇒ state `waiting`. A **chat nudge** (template variable, streamer-rewordable) is posted: default `@{broadcaster} — open Spotify and set {deviceName} as your active device to start the queue.` where `{deviceName}` = `SpotifyLockedDeviceName`, with a generic fallback (`open Spotify on any device`) when none is known. **Throttle:** post ONCE on entering `waiting` (or at stream start), then re-nudge at most every **5 minutes** while still waiting. The same state is ALWAYS mirrored as a dashboard banner via `INowPlayingFeed`/SignalR (§3.6).

**Failure taxonomy (drives `SongRequestItems.Status`, L.5).** Three outcomes, sharply separated:
- **`waiting`** — provider-level / environmental (Spotify not open, no reachable device, provider OUTAGE). **INDEFINITE**, skipped by the playable-head rule, **NEVER auto-removed**, does **NOT** consume retries. A provider outage holds every one of its items in `waiting` until it recovers.
- **`retrying`** — a per-item TRANSIENT error on a **HEALTHY** provider (HTTP 5xx, 429, network blip, our own exception, device dropped mid-push). Exponential backoff via `RetryCount`/`NextRetryAt`, capped at ~3 attempts over a few minutes; on exhaustion ⇒ remove + notify requester (`FailureReason`).
- **removed (immediate)** — a permanent/content error: track/video not found, removed/private/deleted, region-locked, not embeddable (`IsEmbeddable=false`), age-restricted or explicit when the channel blocks it, over max duration. Soft-remove + notify requester with the reason. (No retry — the content will not become valid.)

Explicitly: a provider **OUTAGE** holds items in `waiting` indefinitely; only **per-item** errors on a **healthy** provider use the bounded `retrying` path; content errors are removed immediately.

### 3.6 `INowPlayingFeed` — NEW, target (`Application/Contracts/Music/INowPlayingFeed.cs`) — not built (today `SrQueueBroadcastHandler` and `SongChangedProjector` feed overlays and the dashboard)

The now-playing **widget feed** boundary. Application-layer abstraction; the Infrastructure/Api impl wraps `IHubContext<OverlayHub, IOverlayClient>` and pushes a `WidgetEventDto` to the channel's overlay group. Keeps `IMusicService` free of SignalR.

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface INowPlayingFeed
{
    Task PublishNowPlayingAsync(Guid broadcasterId, NowPlayingDto nowPlaying, CancellationToken cancellationToken = default);
    // Fans the current track to all overlay connections for the channel (now-playing widget). Fire-and-forget semantics.

    Task PublishQueueChangedAsync(
        Guid broadcasterId, SongRequestQueueChangedPayload payload, CancellationToken cancellationToken = default);
    // Fans a queue delta to overlay + SR-page subscribers so live views refresh without polling.
}

public sealed record SongRequestQueueChangedPayload(string ChangeKind, Guid? SongRequestItemId, int QueueLength);
```
Impl (`NowPlayingFeed`, Infrastructure or Api) is subscribed to `TrackChangedEvent` + `SongRequestQueueChangedEvent` via the `IEventBus` handler registration and calls `_overlayHub.Clients.Group($"widget-{broadcasterId}-now-playing").WidgetEvent(new WidgetEventDto("now-playing", "track.changed", nowPlaying))` (group naming matches `OverlayHub.JoinWidget`: `widget-{broadcasterId}-{widgetId}`).

### 3.7 `ISongRequestPageTokenService` — built (`Application/Music/Services/ISongRequestPageTokenService.cs`)

**Public SR-page tokens.** The public `/(public)/sr/[channel]` page must let viewers submit requests without a JWT. This is a per-channel opaque capability token, **distinct** from `Channels.OverlayToken` (which is for OBS browser sources). It resolves a token → `BroadcasterId` for the public submit endpoint.

```csharp
namespace NomNomzBot.Application.Music.Services;   // as-built (the target had NomNomzBot.Application.Services)

public interface ISongRequestPageTokenService
{
    Task<Result<SongRequestPageDto>> ResolveAsync(string pageToken, CancellationToken cancellationToken = default);
    // Maps an opaque SR-page token → channel context. As-built SongRequestPageDto(Guid BroadcasterId, string ChannelName,
    // bool IsAcceptingRequests, IReadOnlyList<string> EnabledProviders); the target record (§4) adds IsPaused and CurrentLength.
    // Failure NOT_FOUND on unknown/disabled token. Used by the public (AllowAnonymous) submit/read endpoints.

    Task<Result<SongRequestPageDto>> ResolveByChannelNameAsync(string channelName, CancellationToken cancellationToken = default);
    // As-built addition: the human-shareable /sr/@name link. Resolves only once the channel has minted a token; NOT_FOUND otherwise.

    Task<Result<string>> GetOrCreateAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Returns the channel's SR-page token, minting one (opaque, 32+ chars, not PII) on first call. Idempotent.

    Task<Result<string>> RotateAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Invalidates the old token and returns a fresh one (revokes public access via the old link).
}
```
> **Storage (as-built).** The SR-page token is the `Channel.SongRequestPageToken` column (`string?`, A.2) — a single per-channel opaque, rotatable string mirroring the existing `OverlayToken` pattern. `GetOrCreateAsync` mints it on first call; `RotateAsync` overwrites it. **No PII** (per A.2 `OverlayToken` precedent).

---

### 3.8 Fair-queue ordering — Bamo's algorithm (`IFairQueue<T>`)

Queue order is **not FIFO** — it is **Bamo's rank-based fair scheduler** (`NomNomzBot.Domain.Music.Interfaces.IFairQueue<T>`, impl `NomNomzBot.Infrastructure.Music.FairQueue<T>` — **already in the tree**; reused with the insertion-direction fix in *Code reconciliation* below). One in-memory `FairQueue<SongRequestEntry>` per active channel is the **ordering authority** (as-built); the as-built persisted form is the `SongRequestQueueItem` restart mirror (`Sequence` = play-order index, see *As-built*); `SongRequestItems.Position` (L.5) is the **target** materialization.

**Algorithm (faithful — round-robin fair queueing, the Deficit-Round-Robin family).** A song's **rank is positional: the count of that requester's songs at-or-ahead of it in the CURRENT queue** (`rank_of(i) = count of queue[i].owner in queue[0..i]`). Two rules fully determine order: (1) **no song sits behind a higher-rank song**; (2) **within equal rank, earliest-requested stays ahead** (FIFO). Net effect: if N requesters each have one song queued, **all N play before anyone's 2nd** — no one front-loads the queue (which plain FIFO + a flat per-user cap does not prevent). The per-standing `PendingLimits` cap (§3.1) bounds concurrent items; rank orders what's queued. (Reference: the interactive write-up at `https://fair-queueing.netlify.app/`.)

**Rank is queue-STATE, not lifetime history (binding).** Rank counts only songs CURRENTLY queued — already-played songs are forgotten, so after a requester's song plays their next song competes as a fresh low rank. This is intended: a returning requester is judged on their live backlog, not their lifetime play count. The order is **maintained incrementally, never globally re-sorted**:
- **Insert** — compute the new song's rank (`= owner's current queued count + 1`), scan the queue **front-to-back**, insert it **immediately before the first song of higher rank** (the end of its rank tier); append if none higher exists. (Front-to-back is load-bearing — see *Code reconciliation*.)
- **Dequeue / play** — remove the head (index 0) **only**: do NOT re-sort and do NOT re-promote the dequeued owner's remaining songs. Their physical order already encodes the fair schedule and the head-pop preserves it.
- **Remove (self / mod) / Clear** — remove the element(s) only; the surviving order stays a valid schedule.
- **Per group** — fair rank order holds inside the normal group only. The bumped group keeps bump order (see *Bump group* below).

> **Do NOT "fix" this by globally re-sorting on `(rank, arrival)`.** Re-sorting after a dequeue re-promotes the dequeued requester's next song to the front of its rank tier by arrival time, letting it leapfrog requesters who have not played yet — the exact unfairness the scheduler exists to prevent (e.g. `O1,P1,P2,O2`, play `O1`, then a re-sort yields `P1,O2,P2` instead of the correct `P1,P2,O2`). Order is defined by incremental insertion + head-pop, not a global sort.

**As-built `IFairQueue<T>` members** (`Domain/Music/Interfaces/IFairQueue.cs`, impl `Infrastructure/Music/FairQueue.cs`):

```csharp
public interface IFairQueue<T>   // NomNomzBot.Domain.Music.Interfaces
{
    void Enqueue(string ownerKey, T item);                                  // rank = owner's queued count + 1
    bool TryEnqueueUnique(string ownerKey, T item, Func<T, bool> isDuplicate); // atomic "not already queued" check + enqueue under the queue lock
    T?   Dequeue();                                                         // remove the head ONLY — no re-sort, no re-promote
    T?   Peek();                                                            // current head
    int  Count { get; }
    bool IsEmpty { get; }
    void Clear();
    int  RemoveByOwner(string ownerKey);                                    // remove the owner's items; surviving order stays valid
    int  RemoveThrough(Func<T, bool> predicate);                            // remove every item up to and including the last match
    bool RemoveFirst(Func<T, bool> predicate);                              // remove the first item matching the predicate
    bool RemoveAt(int position);                                            // remove one item by position
    bool MoveToFront(int position);                                         // moderator "play next" (the dashboard promote action)
    IReadOnlyList<(T Item, int Rank, string OwnerKey)> GetSnapshot();       // items in play order; Rank = live positional rank
}
```

`Enqueue` scans front-to-back and inserts before the first higher-rank item (fixed in commit `0b17eb39a`; see *Code reconciliation*).

**Persistence (as-built).** `MusicService` admits through `TryEnqueueUnique`/`Enqueue`, then calls `ISongRequestQueuePersistence.SyncAsync` with `GetSnapshot()` (rows keyed `(BroadcasterId, Sequence)`, `Sequence` = snapshot index, plus `IsInFlight` for the entry already handed to the provider). Startup restore replays the rows in `Sequence` order; the target rebuild-by-`Position` rule below is what that replay approximates.

**Persistence mapping (target).** `IMusicService.RequestAsync` calls `queue.Enqueue(RequestedByUserId, item)`, then writes `SongRequestItems.Position = snapshot index` for every `queued` row from `queue.GetSnapshot()` under the per-tenant lock. `AdvanceAsync` (track finished) `Dequeue()`s the head and re-materializes Position; `RemoveAsync` → `RemoveByOwner`/`RemoveAt` + re-materialize; `ClearAsync` → `Clear`. `GetQueueAsync` (`ORDER BY Position`) and the SR-page render that persisted order.

**Restart-safe (target design; the as-built restore is described above).** The in-memory queue is rebuilt on first access from the persisted `Status=queued` rows **in `Position` order — the saved schedule, NOT `RequestedAt`**. Rebuilding from arrival order would re-enqueue songs whose earlier siblings have already played and so re-promote them (the re-sort trap above); loading by `Position` restores the exact pre-restart order, and positional ranks are then recomputed live from the rebuilt list for the next insert.

**Paid lane — queue-jump + extra-slot (target — not built; opt-in, OFF by default).** The paid lane is separate from the free lane and **default-deny** — the fair queue admits no paid lane unless the broadcaster turns one on, and paid requests count against `PaidPendingLimit` (L.4), not the free `PendingLimits`. Two opt-in **channel-point redeems**, each off by default:
- **`queue-jump`** (`QueueJumpEnabled`) — priority placement: a "queue-jump raffle" redeem (redeemers enter a draw for the next priority slot) and a "one-time bump my song" redeem (moves the redeemer's already-queued item ahead of the fair-ordered remainder, once). Placed **ahead of the fair-ordered items** (priority prefix); fairness is preserved among the non-jumped remainder.
- **`extra-slot`** (`PaidExtraSlotEnabled`) — adds a request at **normal fair position**, bypassing the free `PendingLimits` cap (it buys an additional slot, not priority).

Both link the redemption via `SongRequestItems.CatalogPurchaseId` (`economy.md`). With neither enabled, every request takes fair-rank order under the free cap. Mod `MoveAsync` is a deliberate manual override: it moves the item to the chosen index. Because the schedule is **never globally re-sorted**, the moved item simply stays where it was placed — later inserts splice around it and a head-pop never disturbs it — so the override is durable with no pin flag or extra column.

**Bump group (owner definitions, 2026-10-13).** The owner asked for this in these words (SHORTCOMINGS-EXECUTION-PLAN, "OWNER REQUEST 2026-10-13 — fair queueing definitions"): "the fair queueing system needs some definitions, when someone requests their first song of the stream they should be fairly bumped to the top without pushing away other first songs that have been bumped already. when bumping a song it should be directly reflected in spotify's queue by removing the queue and pushing the bumped song. bumping a song sshould be possible by a reward created by the user as a pipeline/single action, it should be a setting for the music system to enable or disable the auto bump for first requests while upholding any rules set on who is allowed to play what so the channel stays safe. removing a song should also directly reflect and be removed, starting it and then removing it defeats the purpose of the faur queueing system, its the same as for chat messages or tts speeches, something removed should ALWAYS take president over permissive actions. so the reply to the !sr command should also allow for !bump. everything should always be available across all features like code scripts, overlays, chat and everywhere a user may want to trigger this." A later message set the term: "and i mean reply with !bump, lets set the terminology in the rules, "a reply command"".

The queue has two groups: **bumped**, then **normal**. The in-flight head (the song already handed to the provider) always stays first.
- **Bumped group.** A bump, manual or automatic, places the song after the last bumped song and before every normal song. A new bump never pushes an earlier bump down. The `SongRequestEntry` records which source put it there: `BumpSource` = `auto_first` \| `reward` \| `command` \| `moderator` \| `script` \| `raffle` (a raffle win is a bump). A song is bumped once; a second bump of an already bumped song changes nothing.
- **Normal group.** Fair rank order (above) holds inside this group only.
- **Persistence.** The restart mirror (`SongRequestQueueItem`) stores the group and `BumpSource` per row, so a restart replays the exact order and never reshuffles.

**`AutoBumpFirstSong` (music config, default off).** The setting lives in the `music:config` JSON beside `MaxQueueSize` and the other music settings. When on, a viewer's first admitted request of the current stream is bumped with `BumpSource = auto_first`. Every admission rule runs first: blocklist, trust, caps, per-role limits, and who may play what. A bump never bypasses a rule. A rejected request is never bumped. "First of the stream" is keyed on the viewer identity (the `Users` id, not the display name) and the current stream session. The count starts at zero when a new stream session starts.

**Removal wins.** A removal or a ban always takes precedence over a bump or any other permissive action, the same as for chat and TTS. Spotify has no remove, reorder or clear-queue call, so the bot keeps every request in its own queue. It hands exactly one song to Spotify, and only in a **hand-over window**: the last 10 seconds of the current song (owner, 2026-10-13: "lets also make the next song be put in the queue when the current song is at 10 seconds to the end so we can bump to the very last moment and respond to removals quicker"), computed from `PlaybackStateChangedEvent` `DurationMs`/`ProgressMs` and `PredictedTrackEnd`.
- A bump or a removal before the window changes only the bot's queue. A removed song never reaches Spotify, so it never starts.
- A bump above the in-flight head is the same: it changes only the bot's queue until the window opens, then the new head is handed over.
- The skip stays as the fallback removal (owner, 2026-10-13: "still handle the skip as a fallback removal"): a removal of the song already handed over skips it at the track boundary (the existing retraction, `RetractRequestAsync`). The ban path (`BanQueuedTrackAsync`) arms the same retraction when the banned song is held by the provider.

**One bump call.** `IMusicService.BumpAsync` is the single service call for every surface. The target is a queue position, a request code, or a requester.

```csharp
Task<Result<SongRequestItemDto>> BumpAsync(
    Guid broadcasterId,
    SongBumpTarget target,      // ByPosition(int) | ByCode(string) | ByRequester(string userId)
    BumpSource source,          // auto_first | reward | command | moderator | script
    CancellationToken cancellationToken = default);
```

It runs under the per-tenant ordering lock, persists through `ISongRequestQueuePersistence.SyncAsync`, and publishes `SongRequestQueueChangedEvent(bumped)`. NOT_FOUND is returned when the target is not queued. It is multi-write (queue, persistence mirror, event), so it runs inside one `IUnitOfWork` operation with a single `CompleteAsync()`. Surfaces that call it:
- the `song_bump` pipeline action (§6), usable as a reward's single action or inside a pipeline;
- the `!bump` reply command on the bot's `!sr` answer;
- the moderator promote route (`POST queue/{position}/promote`), which calls `BumpAsync` with `ByPosition` and `moderator`;
- the script calls `bot.music.bump` and `bot.music.remove`;
- the overlay and REST API.

Who may run `!bump` follows the command's role setting like any command (default Moderator). A viewer can bump through a reward the streamer creates.

**Reply link.** The bot stores the chat message id of its `!sr` answer on the queue entry (`SongRequestEntry.ReplyMessageId`). The id comes from `data[0].message_id` in the Helix send-message response; Kick already returns an id. `BuiltinCommandContext` gains `ReplyParentMessageId`, copied from `ChatMessageReceivedEvent.ReplyParentMessageId` at both build sites in `ChatMessageHandler`. The `!bump` reply command finds the queue entry by that id.

**Queue-jump redeem.** The channel-point `queue-jump` redeem (above) is a reward whose single action is `song_bump`; it places the song in the bumped group with `BumpSource = reward`.

**Code reconciliation — `S-FAIRQUEUE-ENQUEUE` (fixed in commit `0b17eb39a`).** `FairQueue<T>.Enqueue` now scans front-to-back, and `FairQueueTests` asserts the exact order (including `[P1,Q1,P2,O2]`). The text below records why front-to-back is load-bearing. One impl is in the tree — `NomNomzBot.Infrastructure.Music.FairQueue<T>` (`server/src/NomNomzBot.Infrastructure/Music/FairQueue.cs`) behind `NomNomzBot.Domain.Music.Interfaces.IFairQueue<T>` — and it is **canonical** (no orphan dupe remains). Its `Dequeue` and play order are **correct** (head-pop preserves the schedule; the in-place rank renumber keeps stored rank equal to live positional rank). The old bug was in **`Enqueue`, which scanned from the END** for the last item with `rank <= newRank` and inserted after it. That equaled the front-scan only while the list is rank-monotonic — but a `Dequeue` legitimately leaves it non-monotonic (the dequeued owner's later song is renumbered to a low rank yet stays physically behind higher-rank items), and scanning from the end then **buries a fresh rank-1 request at the back** instead of placing it in the front rank-1 tier. Worked example: `O1,P1,P2,O2` → `Dequeue O1` → `[P1,P2,O2]` (correct), then enqueue newcomer `Q1` → the old impl yielded `[P1,P2,O2,Q1]` (Q1 buried); correct is `[P1,Q1,P2,O2]`. **The fix:** scan **front-to-back** and insert before the first higher-rank item (the `insert`/`rank_of` at `https://fair-queueing.netlify.app/`); head-pop stays as-is and the queue is never re-sorted.

### 3.9 Trust scoring — Bamo's exponential-decay algorithm (`TrustScoreCalculator`)

**As-built.** The calculator lives in `Domain/Trust/`, tuned per channel by `TrustPolicy` (`Domain/Trust/Entities/TrustPolicy.cs`, resolved through `ITrustPolicyService`); its caller today is the moderation rollup (`ModerationProjectionService`), not song requests. **Song requests are gated only by the `MinTrustLevel` role enum** on `MusicConfigDto` (`everyone|subscribers|vip|moderators|broadcaster`), checked in `MusicService.RequestTrackAsync` and refused with `MIN_TRUST_LEVEL`. The `MinYouTubeTrustScore` gate, `SongRequestTrustScores`, `ISongRequestTrustService` and the `TrustTier` bands below are **unbuilt (target)**; the `TrustScoringConfig` names below are the target shape of what is `TrustPolicy` today.

The `MinYouTubeTrustScore` gate (L.4) and `SongRequestTrustScores.Score` (L.6) are produced by **Bamo's exponential-decay trust algorithm** (`NomNomzBot.Domain.Trust.TrustScoreCalculator`, `server/src/NomNomzBot.Domain/Trust/TrustScoreCalculator.cs` — **already in the tree**, a static class: `Calculate(TrustContext, TrustPolicy? = null)`). Score is **0–100** per (channel, requester). The **core metric base** — the four metric scores (`requestScore`/`accountScore`/`contentScore`/`popularityScore`), their weights (0.25/0.25/0.30/0.20) and decay constants (0.599/0.499/0.999/0.0003) — is **Bamo's fixed foundation and is NOT configurable**. Each **buff and debuff** layered on top of that base (reputation boost, follow penalty, YouTube channel-quality penalties, skip/timeout/ban penalties) is **individually toggleable + tunable by advanced users** via `TrustScoringConfig` (per-channel, L.4 JSON; rides the `config` PUT under `music:config:write`, §5). Every toggle defaults **ON** and every magnitude defaults to **the constant shown below**, so the **default configuration reproduces today's behavior exactly** — nothing changes unless an advanced user deliberately tunes it. The advanced dashboard surfaces these toggles + magnitudes behind an **"Advanced"** panel. This score is the mechanism that **gates low-quality YouTube requests**: a YouTube request auto-approves only when the requester bypasses by role (`Vip`/`Moderator`-and-above) or scores at/above the broadcaster's configurable `MinYouTubeTrustScore`. Spotify is never trust-gated.

**Inputs — `TrustContext`** (all derived; no extra storage):

| Field | Source |
|---|---|
| `SuccessfulRequestCount` | `SongRequestTrustScores.PlayedCount` (L.6) |
| `AccountAgeMonths` | `Users.CreatedAt` / Twitch account age |
| `ContentAgeMonths` | track/video release date (provider metadata) |
| `ContentViewCount` | track/video play count (provider metadata) |
| `IsFollowing` / `FollowAgeDays` | Twitch follow (Helix `moderator:read:followers`) |
| `IsModerator` / `IsVip` / `IsSubscriber` | `ChannelMemberships` / `ChannelCommunityStandings` |
| `IsYouTubeContent` | `Provider == youtube` |
| `ContentChannel{VideoCount,TotalViews,Subscribers,AgeMonths}` | YouTube Data API `channels.list` (YouTube content only) |
| `SkippedByModCount` | `SongRequestTrustScores.SkippedCount` (L.6) |
| `TimeoutCount` / `BanCount` | `UserModerationHistory` (moderation J.4) |

**Algorithm (faithful — metric base FIXED; each buff/debuff gated on its `cfg` toggle, defaults reproduce today exactly).**
`cfg` = the channel's `TrustScoringConfig` (L.4). The metric base block below is Bamo's fixed foundation — **never configurable**. Each buff/debuff line is **only computed when its toggle is true** (a disabled modifier's line is removed entirely from the computation, not zeroed). Defaults: all toggles true, all magnitudes = the constants shown.

```
// ── METRIC BASE — FIXED (not configurable) ────────────────────────────────────
metric(value, decay) = 100 · (1 − e^(−decay · value))

requestScore     = metric(SuccessfulRequestCount, 0.599)    // ~5 requests → ~95
accountScore     = metric(AccountAgeMonths,        0.499)    // ~6 months   → ~95
contentScore     = metric(ContentAgeMonths,        0.999)    // ~3 months   → ~95
popularityScore  = metric(ContentViewCount,        0.0003)   // ~10K views  → ~95

score = 0.25·requestScore + 0.25·accountScore + 0.30·contentScore + 0.20·popularityScore

// ── BUFFS / DEBUFFS — each gated on its toggle, magnitude from cfg (defaults = constants) ──
if (cfg.FollowPenaltyEnabled && (!IsFollowing || FollowAgeDays < cfg.FollowPenaltyMinDays))   // default 1
                                                             score ×= cfg.FollowPenaltyMultiplier      // default 0.75
if (cfg.ReputationBoostEnabled &&
    (IsModerator || IsVip || IsSubscriber || SuccessfulRequestCount ≥ cfg.ReputationBoostMinRequests)) // default 10
                                                             score += (100 − score)/2                  // reputation boost (gap-halving)
if (cfg.YouTubeQualityPenaltyEnabled && IsYouTubeContent) {                                            // YouTube channel-quality penalties (group toggle)
    if (ChannelVideoCount < cfg.MinChannelVideoCount || ChannelTotalViews < cfg.MinChannelTotalViews)  // defaults 5 / 5000
                                                             score ×= cfg.YouTubeQualityMultiplier     // default 0.75
    if (ChannelSubscribers < cfg.MinChannelSubscribers)      score ×= cfg.YouTubeQualityMultiplier     // default 25 / 0.75
    if (ChannelAgeMonths   < cfg.MinChannelAgeMonths)        score ×= cfg.YouTubeQualityMultiplier     // default 1  / 0.75
}
if (cfg.SkipPenaltyEnabled)    score −= cfg.SkipPenalty    · SkippedByModCount                         // default 5
if (cfg.TimeoutPenaltyEnabled) score −= cfg.TimeoutPenalty · TimeoutCount                              // default 10
if (cfg.BanPenaltyEnabled)     score −= cfg.BanPenalty     · BanCount                                  // default 30
score  = clamp(score, 0, 100)
```

**`TrustScoringConfig` (advanced — per-channel, L.4 JSON).** The metric base above is fixed; the buffs/debuffs are advanced-configurable. The config carries one toggle per modifier (default true) and a tunable magnitude per modifier (default = the constant above). With every value at default, the algorithm is byte-for-byte today's behavior.

| Modifier | Toggle (default) | Tunable value(s) (default) |
|---|---|---|
| Reputation boost (buff, gap-halving) | `ReputationBoostEnabled` (true) | `ReputationBoostMinRequests` (10) |
| Follow penalty (debuff) | `FollowPenaltyEnabled` (true) | `FollowPenaltyMultiplier` (0.75), `FollowPenaltyMinDays` (1) |
| YouTube channel-quality penalties (debuff, group) | `YouTubeQualityPenaltyEnabled` (true) | `YouTubeQualityMultiplier` (0.75); thresholds `MinChannelVideoCount` (5), `MinChannelTotalViews` (5000), `MinChannelSubscribers` (25), `MinChannelAgeMonths` (1) |
| Skip penalty (debuff) | `SkipPenaltyEnabled` (true) | `SkipPenalty` (5) |
| Timeout penalty (debuff) | `TimeoutPenaltyEnabled` (true) | `TimeoutPenalty` (10) |
| Ban penalty (debuff) | `BanPenaltyEnabled` (true) | `BanPenalty` (30) |

**Validation / safety.** Penalties and thresholds validate **≥ 0**; multipliers validate in **(0, 1]**; the final `score` is still `clamp(0, 100)`. A disabled modifier removes its line **entirely** from the computation (it is not the same as zeroing a weight). The metric base (weights/decays) has **no** config surface. The `MinYouTubeTrustScore` gate (L.4) is unchanged and stays on the mod-level `queue/settings` route; the `TrustScoringConfig` is sensitive and rides the `config` PUT (`music:config:write`, Editor/Broadcaster, §5).

**Tiers (`TrustTier`) — informative defaults, NOT the operative gate.** The tier bands below are descriptive labels surfaced to broadcasters/mods (dashboard, `!trust`) and seed the *default* value of `MinYouTubeTrustScore`. They do **not** themselves gate requests. The BINDING control is the broadcaster-configurable `MinYouTubeTrustScore` (L.4) + the `Vip`/`Moderator`-and-above role bypass enforced in `RequestAsync` (§3.1) / `IsAllowedAsync` (§3.3): a YouTube request passes when the requester bypasses by role or scores at/above the configured floor; Spotify is never trust-gated. A broadcaster may set the floor anywhere on 0–100 (or null = no YouTube floor), independent of these bands.

| Tier | Score | Meaning (informative) |
|---|---|---|
| `Untrusted` | 0–25 | new / low-reputation requester |
| `Low` | 26–50 | building reputation |
| `Standard` | 51–75 | established requester; soft cap 3 queued/session |
| `Trusted` | 76–100 | high reputation; soft cap 5 queued/session |

Default `MinYouTubeTrustScore` seeds to the `Standard` floor (51); the broadcaster adjusts it freely. Soft session caps remain tier-derived. Paid/priority queue-jumping is **not** a tier perk — it is the opt-in channel-point redeem path (§3.8), available regardless of tier when the broadcaster enables it.

**DTOs** (§4 — listed here as they back §3.3):

```csharp
namespace NomNomzBot.Application.Contracts.Music;

// Per-request metadata the score needs but the DB lacks (the DB-derived fields are read by the service).
public sealed record TrustEvaluationInput(
    string Provider, double ContentAgeMonths, long ContentViewCount,
    int ContentChannelVideoCount, long ContentChannelTotalViews,
    long ContentChannelSubscribers, double ContentChannelAgeMonths);

public sealed record TrustEvaluationDto(
    decimal Score, TrustTier Tier,
    double RequestScore, double AccountScore, double ContentScore, double PopularityScore);

public enum TrustTier { Untrusted, Low, Standard, Trusted }   // mirrors Infrastructure TrustTier (0..3)
```

**Persistence & wiring (target — not built).** `ISongRequestTrustService.RecomputeAsync` (§3.3) builds `TrustContext`, calls `TrustScoreCalculator.Calculate`, upserts `SongRequestTrustScores.Score` (`decimal(8,4)`, 0–100 scale) and bumps the L.6 counters on accept/skip/reject. `RequestAsync` calls it before the YouTube trust gate (configurable `MinYouTubeTrustScore` + role bypass); Spotify requests skip the trust gate entirely. YouTube channel stats come from the YouTube provider's `channels.list` read (cached per channel-id).

**Code reconciliation (as-built).** `TrustScoreCalculator` (0–100, `TrustPolicy`-tunable) is the only trust calculator in the tree. The orphan `Services/General/TrustService.cs` and the 0–1 `ITrustService` no longer exist (checked 2026-09-30), and `MusicService.CheckTrustPermission` was replaced by the `MinTrustLevel` role check — nothing to delete.

### 3.10 `IMusicProviderManageApi` — built (`Application/Contracts/Music/IMusicProviderManageApi.cs`; the §5 provider-scoped REST routes are not built — pipeline actions and the automation API are its callers)

The **per-user manage surface** that is **not** the SR queue and **not** transport playback: playlist CRUD, saved-tracks/library, follow/unfollow, and ratings/subscriptions. Separated from `IMusicService` (single responsibility — SR queue vs. the user's own library) and from `IMusicProvider` (which is the playback/queue seam). One generic shape across providers; the active provider's `Capabilities` decide which calls are supported (`Library`/`Playlists`/`Subscriptions`), gated by flag — **no name checks**.

> **AUTH STANCE (binding, stated once).** **YouTube search** (the SR queue source, §3.5) rides the **app-level `YouTube:ApiKey`** — **no per-user OAuth**; a channel queues YouTube tracks without any YouTube connect. **Per-user manage** here (YouTube `videos.rate` / `subscriptions` / playlist writes) uses the **`youtube` OAuth scope** (scope-set `youtube.manage`). **Spotify is always per-user OAuth**; its **transport/remote** additionally needs **Premium** (surfaced as the `spotify.premium` capability, not a connect error — §3.5). **The connect/scope-set flow is owned by `integrations-oauth.md`** (descriptors + seeded scope-sets `spotify.playback`/`spotify.library`/`youtube.manage`/`youtube.readonly`, PKCE, progressive re-auth) — this spec **references it, does not duplicate it**. A manage call on an unconnected/insufficiently-scoped provider returns `Failure("MISSING_SCOPE")` (the connect/re-auth is initiated through integrations-oauth, not here).

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface IMusicProviderManageApi
{
    // ── Playlists (capability: Playlists) ──────────────────────────────────────
    Task<Result<IReadOnlyList<MusicPlaylistDto>>> ListPlaylistsAsync(
        Guid broadcasterId, string provider, CancellationToken cancellationToken = default);
    // Lists the user's playlists on the provider. Read. MISSING_SCOPE if unscoped, CAPABILITY_UNSUPPORTED if no Playlists.

    Task<Result<MusicPlaylistDto>> CreatePlaylistAsync(
        Guid broadcasterId, string provider, CreateMusicPlaylistDto request, CancellationToken cancellationToken = default);
    // Creates a playlist (Spotify: POST /me/playlists — the /users/{id}/playlists form is retired, live-verified 2026-07-05; YouTube: playlists.insert). Capability: Playlists.

    Task<Result<MusicPlaylistDto>> UpdatePlaylistAsync(
        Guid broadcasterId, string provider, string playlistId, UpdateMusicPlaylistDto request, CancellationToken cancellationToken = default);
    // Renames / re-describes / sets visibility. NOT_FOUND if the playlist is not the user's. Capability: Playlists.

    Task<Result> DeletePlaylistAsync(
        Guid broadcasterId, string provider, string playlistId, CancellationToken cancellationToken = default);
    // Spotify: unfollow-own-playlist (Spotify has no hard delete); YouTube: playlists.delete. Capability: Playlists.

    Task<Result> AddPlaylistTracksAsync(
        Guid broadcasterId, string provider, string playlistId, IReadOnlyList<string> trackUris, CancellationToken cancellationToken = default);
    // Appends tracks to a playlist. Capability: Playlists.

    Task<Result> RemovePlaylistTracksAsync(
        Guid broadcasterId, string provider, string playlistId, IReadOnlyList<string> trackUris, CancellationToken cancellationToken = default);
    // Removes tracks from a playlist. Capability: Playlists.

    // ── Library / saved tracks + ratings (capability: Library) ─────────────────
    Task<Result> SaveTracksAsync(
        Guid broadcasterId, string provider, IReadOnlyList<string> trackUris, CancellationToken cancellationToken = default);
    // Spotify: PUT /me/library?uris= (Save Items to Library; /me/tracks WRITE is deprecated — live-verified 2026-07-05; max 40 URIs per call, chunk). YouTube: videos.rate(rating="like"). Capability: Library.

    Task<Result> RemoveSavedTracksAsync(
        Guid broadcasterId, string provider, IReadOnlyList<string> trackUris, CancellationToken cancellationToken = default);
    // Spotify: DELETE /me/library?uris= (/me/tracks WRITE is deprecated); YouTube: videos.rate(rating="none"). Capability: Library.

    Task<Result> RateTrackAsync(
        Guid broadcasterId, string provider, string trackUri, MusicRating rating, CancellationToken cancellationToken = default);
    // YouTube videos.rate(like|dislike|none). On Spotify, like/none map to save/remove; dislike → CAPABILITY_UNSUPPORTED. Capability: Library.

    // ── Follow / unfollow (capability: Library for artists/playlists; Subscriptions for channels) ─────────
    Task<Result> FollowAsync(
        Guid broadcasterId, string provider, MusicFollowTarget target, string targetId, CancellationToken cancellationToken = default);
    // Spotify: playlist follows ride PUT /me/library (the /playlists/{id}/followers endpoints are deprecated); artist
    // follows stay on PUT /me/following?type=artist — deprecated in docs but the ONLY artist wire (/me/library accepts
    // no artist URIs; docs contradiction, live-verified 2026-07-05 — graceful degradation). YouTube: subscriptions.insert.
    // Capability resolved by target kind: channel→Subscriptions, artist/playlist→Library.

    Task<Result> UnfollowAsync(
        Guid broadcasterId, string provider, MusicFollowTarget target, string targetId, CancellationToken cancellationToken = default);
    // Inverse of FollowAsync (Spotify: DELETE /me/library for playlists, DELETE /me/following?type=artist for artists;
    // YouTube: subscriptions.delete). Same capability resolution.

    // ── Library reads (capability: Library; channel-follow list: Subscriptions) — added 2026-07-05, the write surface needs its reads ──
    Task<Result<IReadOnlyList<TrackInfo>>> GetSavedTracksAsync(
        Guid broadcasterId, string provider, int limit = 50, int offset = 0, CancellationToken cancellationToken = default);
    // Spotify: GET /me/tracks (read remains live even though its writes are deprecated); YouTube: the liked-videos list. Paged.

    Task<Result<IReadOnlyList<bool>>> AreTracksSavedAsync(
        Guid broadcasterId, string provider, IReadOnlyList<string> trackUris, CancellationToken cancellationToken = default);
    // Positional contains-check. Spotify: GET /me/tracks/contains (live-verified 2026-07-05, user-library-read);
    // YouTube: videos.getRating per id.

    Task<Result<IReadOnlyList<MusicFollowDto>>> GetFollowedAsync(
        Guid broadcasterId, string provider, MusicFollowTarget target, int limit = 50, CancellationToken cancellationToken = default);
    // Spotify: artists → GET /me/following?type=artist; playlists → GET /me/playlists (owned+followed — Spotify has
    // NO dedicated followed-playlists read, live-verified 2026-07-05). YouTube: subscriptions.list (channel →
    // Subscriptions capability). MusicFollowDto = (TargetId, Name, ImageUrl?).
}
```

These are management-plane writes against the **broadcaster's own** provider account (never a viewer's) — gated by `music:library:write` (§5). No domain events (provider-side state, mirrored on next read). Token decrypt/refresh and the connect/re-auth that grants the `spotify.library`/`youtube.manage` scope-set are delegated to the integrations vault + `integrations-oauth.md`, never handled here.

### 3.11 `ISongRequestBumpService` — NEW, target (`Application/Contracts/Music/ISongRequestBumpService.cs`) — not built

Owns the **song-bump raffle** and the **bump tokens** (L.7/L.8/L.9). Single responsibility — raffle orchestration, distinct from the queue lifecycle (`ISongRequestQueueStateService`) and per-track ops (`IMusicService`). **The bump itself is `IMusicService.BumpAsync` (§3.8)**, the one call every surface uses; this service is the implementation behind the raffle and token paths and calls `BumpAsync` with `BumpSource.Raffle` (a raffle win is a bump). It holds no ordering logic of its own. **No standalone raffle/giveaway primitive existed in the design corpus** (economy's "raffle" is the colloquial name of a `queue-jump` redeem, and economy games are gambling, not random-winner draws), so this is an SR-owned raffle; it **reuses the economy `CatalogPurchases` debit** (K.11) for paid entry — the exact `CatalogPurchaseId` link the paid lane uses (§3.8) — rather than inventing a parallel spend path. Bump/raffle moderation reuses the existing `music:queue:moderate` action key; viewer raffle entry reuses `music:request:submit`.

```csharp
namespace NomNomzBot.Application.Contracts.Music;

public interface ISongRequestBumpService
{
    // ── Bump tokens (raffle fallback) ──────────────────────────────────────────
    Task<Result> GrantBumpTokenAsync(
        Guid broadcasterId, Guid userId, CancellationToken cancellationToken = default);
    // Increments SongRequestBumpTokens.TokenCount (L.9) for (channel, user); creates the row if absent. SaveChanges.
    // Called on a raffle draw when the winner has NO queued song. No domain event (consumed on next request).

    Task<Result<bool>> TryConsumeBumpTokenAsync(
        Guid broadcasterId, Guid userId, Guid newSongRequestItemId, CancellationToken cancellationToken = default);
    // If the user has a bump token (TokenCount > 0), decrements it and calls IMusicService.BumpAsync on
    // newSongRequestItemId (BumpSource.Raffle), returns true; else returns false (no-op). Called by
    // IMusicService.RequestAsync after enqueue, before SaveChanges, so a token holder's next request is bumped
    // automatically. Shares the request's UoW transaction.

    // ── Raffle ─────────────────────────────────────────────────────────────────
    Task<Result<SongRequestRaffleDto>> StartRaffleAsync(
        Guid broadcasterId, RaffleTrigger trigger, CancellationToken cancellationToken = default);
    // Opens a SongRequestRaffles row (Status=open) snapshotting L.4 RaffleEntryCost/RaffleTicketsPerUser/RaffleWinnerCount.
    // Failure VALIDATION_FAILED if RaffleEnabled is false; CONFLICT if an open raffle already exists for the channel.
    // SaveChanges, emits SongRequestRaffleEvent(Phase=started). trigger ∈ manual (!raffle) | auto (RaffleIntervalMinutes).

    Task<Result<SongRequestRaffleEntryDto>> EnterRaffleAsync(
        Guid broadcasterId, Guid entrantUserId, CancellationToken cancellationToken = default);
    // Viewer entry into the open raffle (music:request:submit). When EntryCostSnapshot > 0, debits channel points via the
    // economy module exactly like the queue-jump redeem (creates a CatalogPurchase, links CatalogPurchaseId on the entry —
    // mirrors L.5). Upserts SongRequestRaffleEntries (Unique (RaffleId, EntrantUserId)); TicketCount clamped to
    // TicketsPerUserSnapshot (default 1 — fairness over pay-to-win). All writes wrapped in IUnitOfWork (debit + entry
    // all-or-nothing, rollback on failure). Failure VALIDATION_FAILED if no open raffle / RaffleEnabled false;
    // RATE_LIMITED if already at the per-user ticket cap; FORBIDDEN on insufficient balance (the economy debit fails).

    Task<Result<SongRequestRaffleResultDto>> DrawRaffleAsync(
        Guid broadcasterId, CancellationToken cancellationToken = default);
    // Picks WinnerCountSnapshot random winners (RandomNumberGenerator over the distinct entrants, ticket-weighted),
    // flags SongRequestRaffleEntries.IsWinner. For each winner: if they have a queued song, bump it via
    // IMusicService.BumpAsync (BumpSource.Raffle); else GrantBumpTokenAsync. Sets the raffle Status=drawn + DrawnAt. All writes wrapped in
    // IUnitOfWork (all-or-nothing). SaveChanges, emits SongRequestRaffleEvent(Phase=drawn, Winners=…) +
    // SongRequestQueueChangedEvent(bumped) per bumped winner. Failure VALIDATION_FAILED if no open raffle.

    Task<Result> CancelRaffleAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Sets the open raffle Status=cancelled (no winners, no bumps). Channel-point entry costs are refunded via the
    // economy refund path (each entry's CatalogPurchaseId). All-or-nothing in IUnitOfWork. SaveChanges. No bump event.

    Task<Result<SongRequestRaffleDto?>> GetActiveRaffleAsync(
        Guid broadcasterId, CancellationToken cancellationToken = default);
    // Reads the channel's open raffle (or null). Read-only — backs the public/dashboard active-raffle view.
}

public enum BumpSource { AutoFirst, Reward, Command, Moderator, Script, Raffle }   // stored as strings auto_first|reward|command|moderator|script|raffle [VC:enum]; used by IMusicService.BumpAsync (§3.8)
public enum RaffleTrigger { Manual, Auto }           // mirrors L.7 Trigger [VC:enum]
```

The interval auto-run (`RaffleIntervalMinutes`, L.4) is driven by the existing `SongRequestSequencerLoop` `IHostedService` tick (§7) — when the cadence elapses it calls `StartRaffleAsync(…, RaffleTrigger.Auto)` then `DrawRaffleAsync` after the entry window; no new hosted service. `IMusicService.RequestAsync` (§3.1) calls `ISongRequestBumpService.TryConsumeBumpTokenAsync` after enqueue (within its UoW) so a token holder's next request is bumped; the first-song auto bump (§3.8) is applied by `RequestAsync` calling `BumpAsync(…, BumpSource.AutoFirst)` when `AutoBumpFirstSong` is on and the request is the viewer's first admitted one of the current stream, after every admission rule has passed.

## 4. DTOs / contracts (records — `NomNomzBot.Application.Contracts.Music` unless noted)

**As-built DTOs** (`Application/Music/Dtos/`, namespace `NomNomzBot.Application.Music.Dtos`): `SongRequestDto(Query, RequestedBy?)` (`Query` `[Required, MaxLength(500)]`, `RequestedBy` `[MaxLength(50)]` — a free-text display label, untrusted on the public page), `QueueItemDto(Position, TrackName, Artist, ImageUrl?, DurationMs, RequestedBy?, Cost)`, `NowPlayingDto` (adds `ShuffleState`, `RepeatState` and the `Can*` flags), `MusicQueueDto(NowPlayingDto?, IReadOnlyList<QueueItemDto>)`, `MusicConfigDto` / `UpdateMusicConfigDto` (§3.4), `BlockedTrackDto` / `BlockTrackRequest`, `SongRequestPageDto` (§3.7). Provider-manage DTOs are in `Application/Contracts/Music/MusicProviderManageDtos.cs`. Everything below is the **target** (namespace `NomNomzBot.Application.Contracts.Music`); it extends or replaces the as-built records, and every field that differs from them is unbuilt.

```csharp
// ── Now playing / queue read models ──────────────────────────────────────────
public sealed record NowPlayingDto(           // EXISTS — extend: add SongRequestItemId
    Guid? SongRequestItemId, string? TrackName, string? Artist, string? Album, string? ImageUrl,
    int DurationSeconds, int ProgressSeconds, bool IsPlaying, int Volume,
    string? RequestedBy, string Provider);

public sealed record SongRequestItemDto(
    Guid Id, string Provider, string ProviderTrackId, string? Title, string? Artist,
    int? DurationSeconds, string? ThumbnailUrl, Guid RequestedByUserId, string? RequestedByDisplayName,
    int Position, string PriorityBand, string? BumpSource, string Status, string? RejectionReason,
    int RetryCount, string? FailureReason, DateTime? NextRetryAt, DateTime RequestedAt, DateTime? PlayedAt);
// Status ∈ queued|playing|waiting|retrying|played|skipped|rejected (L.5). RetryCount/FailureReason/NextRetryAt
// back the §3.5.2 failure taxonomy (waiting = provider/environment down; retrying = bounded transient retry).
// PriorityBand ∈ bumped|normal (§3.8 two-group ordering); BumpSource ∈ auto_first|reward|command|moderator|script|raffle (null unless bumped).

public sealed record MusicQueueDto(NowPlayingDto? NowPlaying, IReadOnlyList<SongRequestItemDto> Queue); // EXISTS — item type widened to SongRequestItemDto

// ── Request input (public + authed) ──────────────────────────────────────────
public sealed record SongRequestInputDto
{
    [Required, MaxLength(500)] public required string Query { get; init; }   // URL, provider id, or free-text search
    public string? Provider { get; init; }                                   // "spotify"|"youtube"; null = ProviderPriority
    public Guid? RequestedByUserId { get; init; }                            // null on public page → resolved from the (RequesterProvider, RequesterLoginOrId) pair below
    [MaxLength(20)] public string? RequesterProvider { get; init; }          // platform key of the viewer-entered identity ("twitch"|"kick"|"youtube"|…)
    [MaxLength(100)] public string? RequesterLoginOrId { get; init; }        // public page: viewer-entered login or platform id; resolved to Users.Id through IUserIdentityService.ResolveUserAsync (D1/D2)
    // (Provider, LoginOrId) replaces the Twitch-only RequestedByLogin. A login is first turned into the platform user id by that platform's user lookup;
    // IUserIdentityService.ResolveUserAsync(provider, providerUserId, getOrCreate, ct) then maps it to the one human (Users.Id).
}

// ── Queue settings ───────────────────────────────────────────────────────────
public sealed record SongRequestQueueDto(
    bool IsOpen, bool IsPaused, int MaxQueueLength, bool AllowExplicit,
    decimal? MinYouTubeTrustScore, bool SubscriberOnly, string MinStandingToRequest,
    IReadOnlyList<string> EnabledProviders, IReadOnlyList<string> ProviderPriority, bool CrossResolveForeignLinks,
    IReadOnlyDictionary<string, int?> PendingLimits, int? PaidPendingLimit, bool PaidExtraSlotEnabled,
    bool QueueJumpEnabled, int? PerStreamLimit, int MaxDurationFreeSeconds, int MaxDurationPaidSeconds,
    bool StripYouTubeAds, bool AutoBumpFirstSong, bool RaffleEnabled, int RaffleEntryCost,
    int RaffleTicketsPerUser, int RaffleWinnerCount, int? RaffleIntervalMinutes,
    string? SpotifyLockedDeviceId, string? SpotifyLockedDeviceName, int CurrentLength);
// PendingLimits keys: everyone|subscriber_t1|subscriber_t2|subscriber_t3|vip|moderator|broadcaster; null value = unlimited.

public sealed record UpdateSongRequestQueueDto
{
    public bool? IsOpen { get; init; }
    public bool? IsPaused { get; init; }
    [Range(1, 1000)] public int? MaxQueueLength { get; init; }
    public bool? AllowExplicit { get; init; }
    [Range(0, 100)] public decimal? MinYouTubeTrustScore { get; init; } // YouTube auto-approval floor; null = no floor; Vip/Moderator+ bypass by role
    public bool? SubscriberOnly { get; init; }
    public string? MinStandingToRequest { get; init; } // community-standing floor: everyone|subscriber|vip|moderator
    public IReadOnlyList<string>? EnabledProviders { get; init; } // subset of {"spotify","youtube"}; which providers accept requests
    public IReadOnlyList<string>? ProviderPriority { get; init; } // subset of {"spotify","youtube"}; preferred-for-ambiguous + cross-resolve target
    public bool? CrossResolveForeignLinks { get; init; }
    public IReadOnlyDictionary<string, int?>? PendingLimits { get; init; } // standing/sub-tier key → concurrent-pending cap; null value = unlimited
    [Range(1, 100)] public int? PaidPendingLimit { get; init; } // channel-point lane cap; omit/null = off
    public bool? PaidExtraSlotEnabled { get; init; }
    public bool? QueueJumpEnabled { get; init; }
    [Range(1, 1000)] public int? PerStreamLimit { get; init; } // lifetime-in-stream per-user; omit/null = off
    [Range(1, 3600)] public int? MaxDurationFreeSeconds { get; init; }
    [Range(1, 3600)] public int? MaxDurationPaidSeconds { get; init; }
    public bool? StripYouTubeAds { get; init; }
    public bool? AutoBumpFirstSong { get; init; } // each requester's first song this stream → auto-bump band (§3.8)
    public bool? RaffleEnabled { get; init; }
    [Range(0, 1000000)] public int? RaffleEntryCost { get; init; } // channel points per ticket; 0 = free entry
    [Range(1, 100)] public int? RaffleTicketsPerUser { get; init; } // fairness cap (default 1)
    [Range(1, 50)] public int? RaffleWinnerCount { get; init; }
    [Range(1, 1440)] public int? RaffleIntervalMinutes { get; init; } // omit/null = manual-only !raffle
}

public sealed record MoveQueueItemDto { [Range(0, 999)] public required int NewPosition { get; init; } }

public sealed record SetLockedDeviceDto { public string? DeviceId { get; init; } public string? DeviceName { get; init; } }
// Persists the preferred Spotify device (SpotifyLockedDeviceId/Name, L.4); null/null clears the lock.

// ── Trust ─────────────────────────────────────────────────────────────────────
public sealed record SongRequestTrustDto(
    Guid RequesterUserId, decimal Score, int TotalRequests, int PlayedCount, int SkippedCount,
    int RejectedCount, bool IsBlocked, DateTime? LastRequestAt);

public sealed record SetTrustBlockedDto { public required bool IsBlocked { get; init; } }

// ── Advanced trust scoring config (§3.9; L.4 TrustScoringConfig JSON) ─────────────
// Metric base (weights/decays) is Bamo's FIXED foundation — no config surface here.
// Each buff/debuff: one toggle (default true) + tunable magnitude (default = the Bamo constant).
// All-defaults == today's behavior exactly. Validation: penalties/thresholds ≥ 0; multipliers in (0,1].
// Rides the config GET/PUT (music:config:write) — wired into MusicConfigDto/UpdateMusicConfigDto below.
public sealed record TrustScoringConfigDto(
    bool ReputationBoostEnabled,        int ReputationBoostMinRequests,
    bool FollowPenaltyEnabled,          decimal FollowPenaltyMultiplier,  int FollowPenaltyMinDays,
    bool YouTubeQualityPenaltyEnabled,  decimal YouTubeQualityMultiplier,
        int MinChannelVideoCount, long MinChannelTotalViews, long MinChannelSubscribers, int MinChannelAgeMonths,
    bool SkipPenaltyEnabled,            decimal SkipPenalty,
    bool TimeoutPenaltyEnabled,         decimal TimeoutPenalty,
    bool BanPenaltyEnabled,             decimal BanPenalty);
// Defaults (reproduce Bamo exactly): all *Enabled = true; ReputationBoostMinRequests = 10;
// FollowPenaltyMultiplier = 0.75, FollowPenaltyMinDays = 1; YouTubeQualityMultiplier = 0.75,
// MinChannelVideoCount = 5, MinChannelTotalViews = 5000, MinChannelSubscribers = 25, MinChannelAgeMonths = 1;
// SkipPenalty = 5; TimeoutPenalty = 10; BanPenalty = 30.

// MusicConfigDto / UpdateMusicConfigDto (Application/DTOs/Music/) are EXTENDED (not duplicated):
//   MusicConfigDto       gains  `TrustScoringConfigDto TrustScoring`        (always populated — defaults when unset).
//   UpdateMusicConfigDto gains  `TrustScoringConfigDto? TrustScoring`       (null = leave unchanged; a supplied value
//     replaces the whole config and is validated: every *Multiplier ∈ (0,1]; every penalty/threshold ≥ 0).
// Both ride the existing `config` GET/PUT route (music:config:write, §5) — no new service method, DTO, or route.

// ── Bump + song-bump raffle (§3.11; L.7/L.8/L.9) ─────────────────────────────────
public sealed record SongRequestRaffleDto(
    Guid Id, string Status, int EntryCost, int TicketsPerUser, int WinnerCount,
    string Trigger, int EntryCount, DateTime OpenedAt, DateTime? DrawnAt);
// Status ∈ open|drawn|cancelled (L.7); Trigger ∈ manual|auto. EntryCount = live SongRequestRaffleEntries count.

public sealed record SongRequestRaffleEntryDto(
    Guid RaffleId, Guid EntrantUserId, string? EntrantDisplayName, int TicketCount, bool IsWinner);

public sealed record SongRequestRaffleResultDto(
    Guid RaffleId, IReadOnlyList<SongRequestRaffleWinnerDto> Winners);
public sealed record SongRequestRaffleWinnerDto(
    Guid UserId, string DisplayName, Guid? BumpedItemId, bool GrantedBumpToken);
// BumpedItemId set when the winner's queued song was moved to the bump band; GrantedBumpToken true when they
// had no queued song and received a bump token (L.9) consumed on their next request.

// ── Provider config (E.5 MusicProviderConfig — generic, one shape for every provider) ─────────
public sealed record MusicProviderConfigDto(
    string Provider, bool AllowSongRequests, int MaxQueueLength, bool BlockExplicit,
    IReadOnlyDictionary<string, object?> ProviderSettings);
// ProviderSettings carries the provider-specific knobs (Spotify: Market/RequirePlaylistContext/FallbackPlaylistUri;
// YouTube: Region/MaxVideoDurationSeconds/BlockAgeRestricted/EmbeddableOnly; other providers: their own). The set of
// keys/types is defined by the provider's registered settings schema, not by this record.

public sealed record UpdateMusicProviderConfigDto
{
    public bool? AllowSongRequests { get; init; }
    [Range(1, 1000)] public int? MaxQueueLength { get; init; }
    public bool? BlockExplicit { get; init; }
    public IReadOnlyDictionary<string, object?>? ProviderSettings { get; init; }
    // Patch of provider-specific knobs; validated by IMusicProviderRegistry.ValidateSettings(provider, …)
    // against the provider's registered schema before persist (no provider-typed record here).
}

// ── Provider remote / transport ─────────────────────────────────────────────────
public sealed record MusicDeviceDto(
    string Id, string Name, string Type, bool IsActive, int? VolumePercent);
public sealed record SetRepeatDto { public required MusicRepeatMode Mode { get; init; } }
public sealed record SeekDto { [Range(0, 86400)] public required int PositionSeconds { get; init; } }
public sealed record TransferPlaybackDto { public required string DeviceId { get; init; } public bool StartPlaying { get; init; } = true; }

// ── Provider manage (library / playlists / follow / ratings) ─────────────────────
public sealed record MusicPlaylistDto(
    string Id, string Name, string? Description, bool IsPublic, int TrackCount, string? ImageUrl, string Provider);

public sealed record CreateMusicPlaylistDto
{
    [Required, MaxLength(150)] public required string Name { get; init; }
    [MaxLength(300)] public string? Description { get; init; }
    public bool IsPublic { get; init; }
}

public sealed record UpdateMusicPlaylistDto
{
    [MaxLength(150)] public string? Name { get; init; }
    [MaxLength(300)] public string? Description { get; init; }
    public bool? IsPublic { get; init; }
}

public sealed record PlaylistTracksDto { public required IReadOnlyList<string> TrackUris { get; init; } }
public sealed record SavedTracksDto { public required IReadOnlyList<string> TrackUris { get; init; } }
public sealed record RateTrackDto { public required string TrackUri { get; init; } public required MusicRating Rating { get; init; } }
public sealed record FollowDto { public required MusicFollowTarget Target { get; init; } public required string TargetId { get; init; } }

public enum MusicRating { None, Like, Dislike }
public enum MusicFollowTarget { Channel, Artist, Playlist }

// ── Public SR-page ─────────────────────────────────────────────────────────────
public sealed record SongRequestPageDto(
    string ChannelName, bool IsOpen, bool IsPaused, IReadOnlyList<string> Providers, int CurrentLength);
// Providers = the channel's EnabledProviders (which providers the public page may submit to), not all registered providers.
```

---

## 5. Controller endpoints

Two controllers, both built: `MusicController` (`Api/Controllers/V1/MusicController.cs`, authed) and `PublicSongRequestController` (`Api/Controllers/V1/PublicSongRequestController.cs`, public). The 5.1 and 5.2 tables list the **as-built** routes; the tables marked **target** list routes that do not exist.

**Role gate.** Each `MusicController` route names a plane, a role floor, and (where one exists) a Gate-2 action key:
- **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate 2's — this is what lets Everyone-floored actions like `music:request:submit` actually reach viewers).
- **Gate 2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, channelId, actionKey)` enforces the per-route floor named in the action-key column before the service call (`FORBIDDEN`/403 when below). The action key is the only contract; the effective caller level is `IRoleResolver.ResolveEffectiveLevelAsync` = MAX(community standing, ManagementRole membership, active `!permit` grant), compared against the action's required level.
- The keys (`music:request:submit`, `music:queue:moderate`, `music:config:write`, `music:token:read`, `music:token:rotate`, `music:remote:control`, `music:library:write`) are seeded global `ActionDefinitions` (Domain B.3), plus the built `music:config:read` and `music:control:write`; a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. `music:remote:control` gates provider transport/remote (previous/seek/shuffle/repeat/transfer-device) at the **`Moderator`** floor (live-show control, same as queue moderation). `music:library:write` gates the broadcaster-account manage surface (playlist CRUD, saved-tracks, follow/ratings) at the **`Editor`/`Broadcaster`** floor (it writes the broadcaster's own provider account, same posture as token read/rotate).

**As-built floors** (`Infrastructure/Content/Identity/ActionDefinitionSeeder.cs`): `music:request:submit` = community / Everyone; `music:queue:moderate`, `music:remote:control`, `music:library:write` = management / Moderator; `music:config:read` = management / Moderator (broadcaster may lower to Vip); `music:config:write` = management / Editor; `music:token:read` = management / Broadcaster; `music:token:rotate` = management / Broadcaster (Critical, not permit-delegable); `music:control:write` = management / Moderator (Critical, not permit-delegable). The paragraph that follows is the target floor design.

Floors as seeded (target design): read = community plane, `Everyone`; submit a request = community plane, authenticated viewer (dynamically gated by queue config — `MinStandingToRequest`, `SubscriberOnly`, the YouTube `MinYouTubeTrustScore` floor + role bypass, the per-standing `PendingLimits` / `PaidPendingLimit` / `PerStreamLimit` caps, duration limits — in `IMusicService.RequestAsync`); mutating queue state, removing/reordering others' items, clearing, config, trust-block = management plane, `Moderator` (`SuperMod`/`Broadcaster` inherit); provider config + token read/rotate = management plane, `Broadcaster`/`Editor` floor. The **advanced `TrustScoringConfig`** (§3.9 per-modifier buff/debuff toggles + magnitudes, L.4) is sensitive and rides the existing **`config` GET/PUT** route via `MusicConfigDto`/`UpdateMusicConfigDto` (`music:config:write`, **Editor/Broadcaster** floor) — **not** the mod-level `queue/settings` route; **no new route or action key**. The simple `MinYouTubeTrustScore` floor stays on `queue/settings` (`music:queue:moderate`) as before. All the new allowance / duration / provider-enablement / cross-resolve / ad-strip / **auto-bump-first-song + raffle** config (`AutoBumpFirstSong`/`RaffleEnabled`/`RaffleEntryCost`/`RaffleTicketsPerUser`/`RaffleWinnerCount`/`RaffleIntervalMinutes`) lands on the existing `PUT queue/settings` route via the extended `UpdateSongRequestQueueDto` (`music:queue:moderate`) — **no new config routes**; the Spotify locked device + sequencer playback-state ride `music:remote:control` (live-show control). Bump + raffle **moderation** (bump-a-song, raffle start/draw/cancel) reuses `music:queue:moderate` (Moderator floor — matches StreamElements' song-control-commands-default-Moderator+ precedent); **viewer raffle entry** reuses `music:request:submit` (community plane, dynamically gated by `RaffleEnabled`); reading the active raffle is community-plane `Everyone`. **No new action keys are introduced.**

### 5.1 `MusicController` — `[Route("api/v{version:apiVersion}/channels/{channelId}/music")]` `[Authorize]` (as-built)

> `channelId` is a plain `string` route segment (not `:guid`); the service and blocklist routes parse it. Queue items are addressed by **zero-based position**, not id. Responses are `StatusResponseDto<T>` unless noted; a `204` means no body.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `config` | — | `StatusResponseDto<MusicConfigDto>` | management / Moderator (floor Vip) · `music:config:read` |
| PUT | `config` | `UpdateMusicConfigDto` | `StatusResponseDto<MusicConfigDto>` | management / Editor · `music:config:write` |
| GET | `sr-page-token` | — | `StatusResponseDto<string>` | management / Broadcaster · `music:token:read` |
| POST | `sr-page-token/rotate` | — | `StatusResponseDto<string>` | management / Broadcaster · `music:token:rotate` |
| GET | `queue` | — | `StatusResponseDto<MusicQueueDto>` | community / Everyone (`[Authorize]` only, no action key) |
| POST | `queue` | `SongRequestDto` | `StatusResponseDto<object>` | community / Everyone · `music:request:submit` |
| DELETE | `queue/{position:int}` | — | 204 | management / Moderator · `music:queue:moderate` |
| POST | `queue/{position:int}/promote` | — | 204 (moves the item to the front) | management / Moderator · `music:queue:moderate` |
| POST | `queue/{position:int}/ban` | — | `StatusResponseDto<BlockedTrackDto>` | management / Moderator · `music:queue:moderate` |
| GET | `blocked-tracks` | `PageRequestDto` (query) | `PaginatedResponse<BlockedTrackDto>` | management / Moderator (floor Vip) · `music:config:read` |
| POST | `blocked-tracks` | `BlockTrackRequest` | `StatusResponseDto<BlockedTrackDto>` | management / Moderator · `music:queue:moderate` |
| DELETE | `blocked-tracks/{blockedTrackId:guid}` | — | 204 | management / Moderator · `music:queue:moderate` |
| POST | `skip` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `pause` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `resume` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `seek` | `SeekDto(PositionMs)` | 204 / 503 | management / Moderator · `music:remote:control` |
| PATCH | `shuffle` | `ShuffleDto(Enabled)` | 204 / 503 | management / Moderator · `music:remote:control` |
| PATCH | `repeat` | `RepeatDto(Mode)` (`off`\|`track`\|`context`) | 204 / 503 | management / Moderator · `music:remote:control` |
| GET | `devices` | — | `StatusResponseDto<IReadOnlyList<MusicDeviceDto>>` | management / Moderator · `music:remote:control` |
| POST | `transfer` | `TransferDto(DeviceId, Play = false)` | 204 / 503 | management / Moderator · `music:remote:control` |
| GET | `playlists` | `offset`, `limit` (query) | `StatusResponseDto<IReadOnlyList<MusicPlaylistDto>>` | management / Moderator · `music:library:write` |
| POST | `play-context` | `PlayContextDto(ContextUri)` | 204 / 503 | management / Moderator · `music:remote:control` |
| GET | `now-playing` | — | `StatusResponseDto<NowPlayingDto>` | community / Everyone (`[Authorize]` only, no action key) |

**Target routes (unbuilt).** None of these exists in `MusicController`. `previous` has a service method (`IMusicService.PreviousAsync`) and the `song_previous` action but no REST route.

| Verb | Route | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| PATCH | `queue/{itemId:guid}/move` | `MoveQueueItemDto` | `StatusResponseDto<SongRequestItemDto>` | management / Moderator · `music:queue:moderate` |
| POST | `queue/clear` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| GET | `queue/settings` | — | `StatusResponseDto<SongRequestQueueDto>` | community / Everyone |
| PUT | `queue/settings` | `UpdateSongRequestQueueDto` | `StatusResponseDto<SongRequestQueueDto>` | management / Moderator · `music:queue:moderate` |
| POST | `queue/open` `queue/close` `queue/pause` `queue/resume` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `previous` | — | `StatusResponseDto<object>` | management / Moderator · `music:remote:control` |
| PUT | `devices/locked` | `SetLockedDeviceDto` | `StatusResponseDto<object>` | management / Moderator · `music:remote:control` |
| GET | `playback-state` | — | `StatusResponseDto<PlaybackStateDto>` | management / Moderator · `music:remote:control` |
| GET/PUT | `config/providers/{provider}` | `UpdateMusicProviderConfigDto` | `StatusResponseDto<MusicProviderConfigDto>` | management / Moderator · `music:config:write` (PUT) |
| GET | `trust/{userId:guid}` | — | `StatusResponseDto<SongRequestTrustDto>` | management / Moderator · `music:queue:moderate` |
| PUT | `trust/{userId:guid}/blocked` | `SetTrustBlockedDto` | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `queue/{itemId:guid}/bump` | — | `StatusResponseDto<SongRequestItemDto>` | management / Moderator · `music:queue:moderate` |
| GET | `raffle` | — | `StatusResponseDto<SongRequestRaffleDto>` | community / Everyone |
| POST | `raffle/start` | — | `StatusResponseDto<SongRequestRaffleDto>` | management / Moderator · `music:queue:moderate` |
| POST | `raffle/draw` | — | `StatusResponseDto<SongRequestRaffleResultDto>` | management / Moderator · `music:queue:moderate` |
| POST | `raffle/cancel` | — | `StatusResponseDto<object>` | management / Moderator · `music:queue:moderate` |
| POST | `raffle/enter` | — | `StatusResponseDto<SongRequestRaffleEntryDto>` | community / Everyone · `music:request:submit` (gated by `RaffleEnabled`) |
| GET | `providers/{provider}/playlists` | — | `StatusResponseDto<List<MusicPlaylistDto>>` | management / Editor · `music:library:write` (read of own account) |
| POST | `providers/{provider}/playlists` | `CreateMusicPlaylistDto` | `StatusResponseDto<MusicPlaylistDto>` | management / Editor · `music:library:write` |
| PUT | `providers/{provider}/playlists/{playlistId}` | `UpdateMusicPlaylistDto` | `StatusResponseDto<MusicPlaylistDto>` | management / Editor · `music:library:write` |
| DELETE | `providers/{provider}/playlists/{playlistId}` | — | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/playlists/{playlistId}/tracks` | `PlaylistTracksDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| DELETE | `providers/{provider}/playlists/{playlistId}/tracks` | `PlaylistTracksDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/library/save` | `SavedTracksDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/library/remove` | `SavedTracksDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/library/rate` | `RateTrackDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/follow` | `FollowDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |
| POST | `providers/{provider}/unfollow` | `FollowDto` | `StatusResponseDto<object>` | management / Editor · `music:library:write` |

### 5.2 `PublicSongRequestController` — `[Route("api/v{version:apiVersion}/public/sr")]` `[AllowAnonymous]` (as-built)

No JWT. Rate-limited by the `Anonymous` policy (`[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]`). Backs the `/sr/[channel]` page. The token sits in the route: `{token}` is the opaque SR-page token, `by-channel/{channelName}` is the shareable name link (resolves only once the channel has minted a token).

| Verb | Route | Request DTO | Response | Auth |
|---|---|---|---|---|
| GET | `{token}` | — | `StatusResponseDto<SongRequestPageDto>` (404 unknown token) | SR-page token (`ResolveAsync`) |
| GET | `by-channel/{channelName}` | — | `StatusResponseDto<SongRequestPageDto>` (404 unknown channel / no page) | channel name (`ResolveByChannelNameAsync`) |
| POST | `{token}` | `SongRequestDto` | `StatusResponseDto<object>`; 404 unknown token, 409 channel not accepting requests, `TRACK_BLOCKED` → 409 | SR-page token |
| POST | `by-channel/{channelName}` | `SongRequestDto` | same as `POST {token}` | channel name |

The requester label is untrusted display text: `RequestedBy` defaults to `"Anonymous"`, no `Users` row is resolved and no history is written (`requesterUserId` is null).

**Target routes (unbuilt).** Root path in the original design was `.../public/sr/{pageToken}`; these three do not exist.

| Verb | Route | Request DTO | Response DTO | Auth |
|---|---|---|---|---|
| GET | `{pageToken}/queue` | — | `StatusResponseDto<MusicQueueDto>` | SR-page token |
| POST | `{pageToken}/request` | `SongRequestInputDto` | `StatusResponseDto<SongRequestItemDto>` | SR-page token; viewer identity `(RequesterProvider, RequesterLoginOrId)` resolved through `IUserIdentityService` → `Users`; gates in `RequestAsync` |
| GET | `{pageToken}/raffle` | — | `StatusResponseDto<SongRequestRaffleDto>` | SR-page token (null body when none open) |

---

## 6. Pipeline actions

**As-built.** Actions implement `ICommandAction` (`Application/Abstractions/Pipeline/ICommandAction.cs`), live in `Infrastructure/Music/PipelineActions/`, and are registered by assembly scan (`AddImplementationsOf<ICommandAction>`, Transient) — there are no per-class DI lines. Each carries a stable `ActionType` string. The action catalogue itself is served by `GET pipelines/actions` (see `commands-pipelines.md`).

| `ActionType` | File | Behavior (parameters) |
|---|---|---|
| `song_request` | `SongRequestAction.cs` | `query` (supports `{var}`). Searches, admits the best match through `IMusicService`, replies with the track and its song code. |
| `song_skip` | `SongSkipAction.cs` | Skips the current track. |
| `song_current` | `SongCurrentAction.cs` | Posts the now-playing line to chat. |
| `song_queue` | `SongQueueAction.cs` | `max` (default 5). Posts the upcoming queue to chat. |
| `song_volume` | `SongVolumeAction.cs` | `volume` 0–100 (supports `{var}`). Fails `CAPABILITY_UNSUPPORTED` when the provider lacks `Volume`. |
| `song_previous` | `SongPreviousAction.cs` | Previous track on the active provider. |
| `song_pause` / `song_resume` | `SongPauseAction.cs` / `SongResumeAction.cs` | Pause / resume the active provider. |
| `song_ban` | `SongBanAction.cs` | `reason` (optional). Blocks the currently playing track from future requests, then skips it (`!bansong`). |
| `song_wrong` | `SongWrongAction.cs` | Retracts the caller's request: by song code when given (`!wrongsong K7QM`), else their most recent (`!wrongsong`). |
| `song_request_favorite` | `SongRequestFavoriteAction.cs` | Queues the viewer's most-requested track from their request history; writes no chat message itself. |
| `playlist_add` | `PlaylistAddAction.cs` | `playlist_id` (required), `track_uri` (default: the current track). Appends to one of the broadcaster's playlists (`!banger`). |
| `play_track_once`, `music_play`, `music_pause`, `music_play_pause`, `music_next`, `music_previous`, `music_set_volume`, `music_volume_up`, `music_volume_down`, `music_volume_mute`, `music_seek`, `music_set_shuffle`, `music_toggle_shuffle`, `music_set_repeat`, `music_cycle_repeat`, `music_transfer_device`, `music_save_track`, `music_unsave_track`, `music_toggle_saved`, `music_add_to_playlist`, `music_remove_from_playlist`, `music_follow_artist`, `music_unfollow_artist` | `MusicControlActions.cs` | Provider control and library actions. Save / playlist / follow actions call `IMusicProviderManageApi`. |

There is no `song_seek` action: seek is `music_seek`. Capability and Premium failures (`CAPABILITY_UNSUPPORTED`, `PREMIUM_REQUIRED`) surface as a chat reply.

**Target actions (unbuilt).** `song_bump`, `song_raffle` and `song_raffle_enter` do not exist. `song_bump` calls `IMusicService.BumpAsync` (§3.8). `song_raffle` and `song_raffle_enter` route through `ISongRequestBumpService` (§3.11). `!bump` and `!raffle` follow the command's role setting like any command (default Moderator, floor `music:queue:moderate`), and viewer raffle entry rides `music:request:submit` (gated by `RaffleEnabled`). A viewer can bump through a reward the streamer creates, with `song_bump` as the reward's single action or a step in its pipeline.

| `ActionType` (string) | Config DTO (action params) | Behavior |
|---|---|---|
| `song_bump` | `{ "target": string }` (`<user>`, `<songCode>` or `<position>`, supports `{var}`; empty = the reply parent's queue entry, or the triggering viewer's own request when run from a reward) | **Target.** Usable as a reward's single action, a pipeline step, or the `!bump` reply command (default Moderator). Resolves the target and calls `IMusicService.BumpAsync` with `BumpSource.Reward` (reward), `Command` (`!bump`) or `Script`; for a reply command it finds the entry by `BuiltinCommandContext.ReplyParentMessageId`. Chat-confirms the bumped track. NOT_FOUND is replied in chat. Every admission rule already ran when the song was queued; a bump never bypasses one. |
| `song_raffle` | `{ "action": string = "start" }` (`start`\|`draw`\|`cancel`) | **Target.** `!raffle` — Moderator+. Routes to `StartRaffleAsync`/`DrawRaffleAsync`/`CancelRaffleAsync`; chat-announces start/winners. Fails (chat reply) when `RaffleEnabled` is false. |
| `song_raffle_enter` | `{}` | **Target.** Viewer raffle entry (`music:request:submit`, gated by `RaffleEnabled`). Calls `EnterRaffleAsync(broadcasterId, ctx.TriggeredByUserId)`; chat-confirms entry or replies the channel-point debit failure / per-user ticket cap. |

---

## 7. DI registration

**As-built registrations** (`Infrastructure/DependencyInjection.cs`):

- `IMusicProvider` implementations (`SpotifyMusicProvider`, `YouTubeMusicProvider`): `AddImplementationsOf<IMusicProvider>(…, Scoped)` — multi-binding, consumed as `IEnumerable<IMusicProvider>`.
- `IMusicService`, `IMusicConfigService`, `IBlockedTrackService`, `ISongRequestPageTokenService`: Scoped, bound by the `I<X>Service` convention scan (`AddServicesByConvention`).
- `ISongRequestQueueStore` → `SongRequestQueueStore`: **Singleton** (the queue must outlive the scoped `MusicService`); `INowPlayingCache`, `IMuteVolumeMemory`, `IPlayOnceResumeTracker`: Singleton.
- `ISongRequestQueuePersistence`, `IMusicProviderManageApi`: Scoped; `ISongRequestHandover`: Scoped, resolved from the registered `IMusicService` so both views share one instance.
- Hosted services: `SongRequestQueueRestoreHostedService` (startup restore, run-once lease) and `MusicStatePollingService` (1 s provider poll → `PlaybackStateChangedEvent`).
- Pipeline actions: `AddImplementationsOf<ICommandAction>(…, Transient)` — scanned, not listed. Event handlers (`SongRequestQueueReconciler`, `SrQueueBroadcastHandler`, `SongChangedProjector`, `PlayOnceResumeHandler`, `SongRequestLostAtProviderChatNotice`) are scanned as `IEventHandler<T>`.
- `IMusicProviderRegistry` is **not registered** (the type does not exist).

**Target block below (unbuilt).** Extend the existing music block; existing lines noted. All tenant-scoped services **Scoped** (they touch `IApplicationDbContext`); the overlay feed adapter is **Scoped** too (resolves `IHubContext`, itself singleton). Profile-adapter variants chosen by `App__DeploymentMode` (lite SQLite / SaaS Postgres) — the SR services are profile-agnostic (they use `IApplicationDbContext`, which is the adapter); only `INowPlayingFeed` has no profile variance (SignalR is single-process lite / Redis-backplane SaaS, but the interface is identical — backplane is wired at the SignalR registration, not here).

```csharp
// Music providers (EXISTING — keep) — registered THROUGH the registry by their Capabilities
services.AddHttpClient("spotify").AddSpotifyResilienceHandler();
services.AddScoped<SpotifyMusicProvider>();
services.AddScoped<YouTubeMusicProvider>();
services.AddScoped<IMusicProvider, SpotifyMusicProvider>();   // ADD: expose via interface for the registry's IEnumerable<IMusicProvider>
services.AddScoped<IMusicProvider, YouTubeMusicProvider>();   // ADD
services.AddScoped<IMusicProviderRegistry, MusicProviderRegistry>();     // NEW (target): keyed by Provider; aggregates Capabilities + settings schemas. Must be Scoped — the IMusicProvider implementations are Scoped, so a Singleton registry would hold them as captive dependencies

// SR services
services.AddScoped<IMusicService, MusicService>();                                   // EXISTING (rewritten to persistence)
services.AddScoped<IMusicConfigService, MusicConfigService>();                       // EXISTING (extended)
services.AddScoped<ISongRequestQueueStateService, SongRequestQueueStateService>();   // NEW
services.AddScoped<ISongRequestTrustService, SongRequestTrustService>();             // NEW
services.AddScoped<ISongRequestPageTokenService, SongRequestPageTokenService>();     // NEW
services.AddScoped<IMusicProviderManageApi, MusicProviderManageApi>();               // NEW (library/playlist/follow/ratings; delegates to the active IMusicProvider)
services.AddScoped<INowPlayingFeed, NowPlayingFeed>();                               // NEW (wraps IHubContext<OverlayHub,IOverlayClient>)
services.AddScoped<ISongRequestSequencer, SongRequestSequencer>();                   // NEW (drip-feed/browser-source playback driver §3.5.2; one now-playing pointer, playable-head + autoplay watchdog)
services.AddScoped<ISongRequestBumpService, SongRequestBumpService>();               // NEW (song-bump raffle + bump tokens §3.11; calls IMusicService.BumpAsync; reuses economy CatalogPurchases for paid entry)
services.AddSingleton<IStreamFirstRequestTracker, StreamFirstRequestTracker>();        // NEW (BumpAsync/AutoBumpFirstSong: per (channel, viewer identity, stream session) first-admitted-request marker; Singleton like ISongRequestQueueStore — BumpAsync and the hand-over window use the existing ISongRequestQueueStore, ISongRequestQueuePersistence and IUnitOfWork)
services.AddHostedService<SongRequestSequencerLoop>();                               // NEW (IHostedService poll tick → ISongRequestSequencer.PollAsync per active channel; also fires RaffleIntervalMinutes auto-raffle via ISongRequestBumpService; resolves the Scoped services per tick)

// Pipeline actions (EXISTING five + two transport + three bump/raffle actions)
services.AddTransient<ICommandAction, SongRequestAction>();
services.AddTransient<ICommandAction, SongSkipAction>();
services.AddTransient<ICommandAction, SongCurrentAction>();
services.AddTransient<ICommandAction, SongQueueAction>();
services.AddTransient<ICommandAction, SongVolumeAction>();
services.AddTransient<ICommandAction, SongPreviousAction>();   // NEW
services.AddTransient<ICommandAction, SongSeekAction>();       // NEW
services.AddTransient<ICommandAction, SongBumpAction>();        // NEW (reward single action, pipeline step, !bump reply command; calls IMusicService.BumpAsync)
services.AddTransient<ICommandAction, SongRaffleAction>();      // NEW (!raffle start|draw|cancel)
services.AddTransient<ICommandAction, SongRaffleEnterAction>(); // NEW (viewer raffle entry)

// Event→feed handlers (NEW — subscribe NowPlayingFeed to TrackChangedEvent + SongRequestQueueChangedEvent)
services.AddScoped<IEventHandler<TrackChangedEvent>, NowPlayingFeedHandler>();
services.AddScoped<IEventHandler<SongRequestQueueChangedEvent>, NowPlayingFeedHandler>();
```
> **As-built:** `MusicService` is already Scoped and the in-memory queue lives in the Singleton `ISongRequestQueueStore`; no `Dictionary` singleton remains. **Target:** drop the `_db.Services` provider lookup; `MusicService` resolves providers through `IMusicProviderRegistry` over `IntegrationConnections` (`Provider`/`Status=connected`), routing requests only to providers in `SongRequestQueues.EnabledProviders` whose `Capabilities` include `AcceptsSongRequests` (a now-playing-only provider is never picked), and using `ProviderPriority` solely for ambiguous-request preference + cross-resolve (§3.1). Playback itself is owned by `ISongRequestSequencer` (§3.5.2) — it drip-feeds the head to Spotify (never a queue dump) or drives the YouTube browser-source player, one item at a time, never both at once.

**Per-tenant ordering lock (target; as-built the store's per-channel handover `SemaphoreSlim` and the `FairQueue<T>` lock serialize queue mutation).** `RequestAsync`/`RemoveAsync`/`MoveAsync`/`ClearAsync`/`AdvanceAsync` and the bump/raffle writes (`IMusicService.BumpAsync`, `ISongRequestBumpService.TryConsumeBumpTokenAsync`/`DrawRaffleAsync`) assign/renumber `Position` **within the affected group** under the per-tenant lock defined by schema §1.4 (`TenantSequences` row `(BroadcasterId, "sr_position")` read-incremented in the same transaction; `SELECT … FOR UPDATE` on Postgres, `BEGIN IMMEDIATE` on SQLite). Use the existing `IUnitOfWork` transaction (`BeginTransactionAsync`/`CommitTransactionAsync`) — the raffle entry/draw and cancel-refund are multi-write and wrapped all-or-nothing (rollback on failure), per the UoW transaction-boundary rule.

---

## 8. Dependencies (from the stack doc)

| Dependency | Party | Use here |
|---|---|---|
| `Microsoft.EntityFrameworkCore` (+ `.Sqlite` / `Npgsql.EntityFrameworkCore.PostgreSQL` via profile adapter) | 2nd / 3rd-accepted | Persist L.4/L.5/L.6 + E.5 `MusicProviderConfig`; `[VC:JSON]` `ProviderPriority` and `MusicProviderConfig.ProviderSettings` via hand-rolled `ValueConverter` + `ValueComparer` (NOT `jsonb`/`ToJson`). |
| `Microsoft.AspNetCore.SignalR` (+ `.StackExchangeRedis` SaaS backplane, `.Protocols.MessagePack`) | 2nd | `INowPlayingFeed` over `IHubContext<OverlayHub, IOverlayClient>` → now-playing widget feed + SR-page live updates. |
| `Microsoft.Extensions.Http.Resilience` (Polly v8) | 2nd | Spotify/YouTube Helix/Web-API `HttpClient` retry/breaker (existing `AddSpotifyResilienceHandler`). |
| `System.Security.Cryptography` (RNG) | 1st in-box | Mint opaque SR-page token (`RandomNumberGenerator` → base64url, same posture as `OverlayToken`); unbiased random winner selection for the song-bump raffle draw (§3.11). |
| Economy `ICatalogService` / `CatalogPurchases` (K.11) | in-repo seam | Channel-point debit for raffle entry — the same `CatalogPurchaseId` link the paid lane uses (§3.8); no parallel spend path, no new economy primitive (none existed). Refund on raffle cancel via the economy refund path. |
| `Newtonsoft.Json` | per project rule | App-level JSON serialization for `[VC:JSON]` columns / config blobs (project mandates Newtonsoft for app JSON). |
| In-box `Result<T>`, `IEventBus`, `IApplicationDbContext`, `IUnitOfWork`, `ICommandAction` | 1st | Existing app primitives — reused, not re-created. |

No new third-party dependency is introduced by this subsystem. Provider token decrypt/refresh is delegated to the integrations token vault (Domain E), not handled here.

---

## 9. Decisions (resolved)

These decisions describe the **target** design unless a line cites the as-built code; none of the target items is built or scheduled.

1. **SR-page token storage shape (§3.7).** The LOCKED schema carries `Channels.SongRequestPageToken string(64) Null Unique` (A.2), mirroring `OverlayToken`. The token lives in that column; there is no separate `SongRequestPageTokens` table.
2. **`TrackInfo` explicit/age/embeddable flags (§3.5).** `TrackInfo` gains `ProviderTrackId`, `IsExplicit`, `IsAgeRestricted`, and `IsEmbeddable` as init-only properties with safe `false`/empty defaults. They are required to enforce the `MusicProviderConfig` gates (`BlockExplicit`, and the YouTube `BlockAgeRestricted`/`EmbeddableOnly` knobs in `ProviderSettings`). The safe defaults keep every existing construction site of this shared Domain type valid without change.
3. **`MusicProviderConfig.ProviderSettings` validation source of truth.** Each `IMusicProvider` impl supplies a **declarative settings schema** (key → type/range/regex) that it registers with `IMusicProviderRegistry`; `IMusicProviderRegistry.ValidateSettings(provider, json)` interprets those schemas generically. This keeps validation in-box, lets a new provider self-describe its knobs without touching `ValidateSettings`, and lets the dashboard render a generic settings form from the schema without provider-specific UI code. The table and interface shapes are unchanged — `ValidateSettings` is the single contract regardless.
4. **YouTube trust gate is a configurable floor + role bypass, not fixed tier bands (§3.1/§3.3/§3.9).** YouTube requests gate on the broadcaster-configurable `SongRequestQueues.MinYouTubeTrustScore` (L.4, renamed from `MinTrustScore`); a request auto-approves when the requester's effective community standing is `Vip`/`Moderator`-and-above (role bypass) or the recomputed Bamo score is at/above the floor, else `reject(trust_too_low)`. `MinYouTubeTrustScore = null` means no YouTube floor. **Spotify is never trust-gated** (inherently safer source). Bamo's trust-score tuning (§3.9 weights/decays/follow penalty/YouTube quality penalties/violation penalties) is **kept exactly as-is**; the `TrustTier` table is **informative defaults** (labels + the seeded default floor `Standard`/51), not the operative gate.
5. **Queue-jump / priority placement is opt-in, OFF by default (§3.1/§3.8).** The fair rank-based queue admits no paid lane unless the broadcaster enables one. When enabled, jumping is via **channel-point redeems** — a "queue-jump raffle" redeem and a "one-time bump my song" redeem — not an always-on paid tier and not a trust-tier perk. A redeemed jump sets `SongRequestItems.CatalogPurchaseId` and is placed ahead of the fair-ordered remainder; ordinary requests carry null and take fair-rank order.
6. **Provider remote/transport is capability-gated, not name-checked (§3.1/§3.5).** Previous, seek (finishes the previously half-spec'd `Seek` capability), shuffle, repeat, and transfer-device are added to `IMusicProvider` + `IMusicService`, each gated on its `MusicProviderCapabilities` flag (`Previous`/`Seek`/`Shuffle`/`Repeat`/`TransferDevice`). Spotify supports all (Premium-gated); YouTube has **no Web-API transport**, so those return `CAPABILITY_UNSUPPORTED`. The §5 action key is **`music:remote:control`** (Moderator floor — live-show control). **Spotify Premium** is surfaced as the `spotify.premium` capability (integrations-oauth §3); a transport call on a non-Premium account returns `PREMIUM_REQUIRED`, never a connect error.
7. **Per-user manage surface (library/playlists/follow/ratings/subscriptions) is a separate interface (§3.10).** `IMusicProviderManageApi` owns the broadcaster's own-account writes — distinct from the SR queue (`IMusicService`) and the playback seam (`IMusicProvider`). Generic across providers, capability-gated (`Library`/`Playlists`/`Subscriptions`). §5 action key **`music:library:write`** (Editor/Broadcaster floor — it writes the broadcaster's own provider account).
8. **AUTH STANCE (decided, §3.10).** **YouTube search** (SR queue source) rides the **app-level `YouTube:ApiKey`** — no per-user OAuth. **YouTube per-user manage** (`videos.rate`/subscriptions/playlist writes) uses the **`youtube` OAuth scope** (scope-set `youtube.manage`). **Spotify is always per-user OAuth**; transport additionally needs **Premium** (a capability, not a connect error). **The connect/scope-set flow is owned by `integrations-oauth.md`** (descriptors, seeded scope-sets `spotify.playback`/`spotify.library`/`youtube.manage`/`youtube.readonly`, PKCE, progressive re-auth) — this spec references it and never duplicates it; a manage call lacking the scope returns `MISSING_SCOPE` and the re-auth is initiated through integrations-oauth.
9. **Drip-feed remote control, NOT a queue dump (§3.5.2).** We hold the authoritative fair queue and push **only the current head** to Spotify (play-track on the active/locked device), poll for track-end, then push the next. We do **not** dump the queue into Spotify's native queue because Spotify's **"Add to Queue" endpoint is APPEND-ONLY** (no reorder, no remove) — dumping would destroy fair ordering, trust gating, and queue-jump. YouTube plays through our **browser-source player** (StreamElements parity; track-end via IFrame `onStateChange(ENDED)`). The two providers interleave in ONE fair queue, driven by `ISongRequestSequencer` one item at a time.
10. **Mutual exclusion / no Spotify-autoplay bleed (§3.5.2).** Spotify's account-level "Autoplay" (recommendations after the queue empties) **cannot be disabled via API**, so silence is enforced actively by four rules: (1) stop-and-verify the outgoing engine (`is_playing=false`) before starting the incoming one on every advance; (2) pre-load Spotify's native "next" only when the upcoming item is also Spotify, else leave it empty; (3) an autoplay watchdog pauses Spotify the instant it is seen playing a track that is not our expected current item (slipped through the ~1–2s gap); (4) empty queue ⇒ pause Spotify. Never both engines at once.
11. **Playable-head rule — a down provider never blocks the queue (§3.5.2).** The sequencer always plays the highest-fair-ranked item that is **playable right now**; items on a `waiting`/`retrying` provider are **skipped but keep their fair position** (no removal, no rank loss, no penalty) and play at their rank once the provider recovers — after the current song finishes, never interrupting. If all remaining items are on the down provider, the queue idles in `waiting`.
12. **Failure taxonomy — waiting vs retrying vs removed (§3.5.2, L.5).** `waiting` = provider/environmental outage (Spotify not open / no device / provider down): **indefinite**, skipped by the playable-head rule, never auto-removed, consumes no retries. `retrying` = a per-item **transient** error on a **healthy** provider (5xx/429/network blip/our exception/device dropped mid-push): bounded exponential backoff (`RetryCount`/`NextRetryAt`, ~3 attempts) then remove + notify. **removed (immediate)** = permanent/content error (not found, private/deleted, region-locked, `IsEmbeddable=false`, blocked age-restricted/explicit, over max duration): no retry, notify with the reason. A provider OUTAGE never burns the retry budget — only per-item errors on a healthy provider do.
13. **YouTube ad-strip — deliberate, ToS-gray, reversible (§3.5).** Our browser-source YouTube player blocks the YouTube ad-network requests (ads arrive as separate requests — strippable, unlike Spotify which streams ads inline). `SongRequestQueues.StripYouTubeAds` defaults **true**, per-channel toggle. This is a **deliberately accepted ToS-gray area**: it is long-standing industry practice (StreamElements has stripped YouTube ads in its SR player for years) and is **reversible** — the toggle can default off / be removed if YouTube objects.
14. **Tiered allowances + a separate paid lane (§3.1/§3.8, L.4).** The flat `MaxPerUser` is **removed**; the free lane is a per-standing CONCURRENT-PENDING cap (`PendingLimits`: count of unplayed items the requester owns) — defaults Everyone 2, Subscriber T1/T2/T3 4/4/4 (per-tier overridable), VIP 10, Moderator/Broadcaster unlimited (null sentinel). The **paid lane is separate and OFF by default**: channel-point requests count against `PaidPendingLimit` (independent of the free cap) via two opt-in redeems — `extra-slot` (adds a request at normal fair position, bypassing the free cap, `PaidExtraSlotEnabled`) and `queue-jump` (priority placement, `QueueJumpEnabled`); both link the redemption via `CatalogPurchaseId`. A `PerStreamLimit` (lifetime-in-stream per user, off by default) and separate free/paid `MaxDuration*Seconds` (defaults 360s / 600s) round out the allowances; a `MinStandingToRequest` floor and the existing `SubscriberOnly` / `AllowExplicit` / provider `BlockExplicit` are retained. All streamer-overridable.
15. **Cross-resolve foreign links (§3.1, L.4).** A request whose link is from a provider other than the resolution target (`ProviderPriority` head, redefined as preferred-for-ambiguous + cross-resolve target) and whose source provider is not enabled is resolved by metadata (title/artist) and re-searched on the target provider. `CrossResolveForeignLinks` defaults **true**; no match ⇒ `reject(not_found_on_target)`. `ProviderPriority` is no longer a "first-capable" fallback walk — `EnabledProviders` (one or both) decides which providers accept requests, and the queue interleaves them.
16. **Bump group — two groups, bumped then normal (§3.8, L.5 `PriorityBand`).** The queue has a bumped group and a normal group; the in-flight head stays first. Every bump (auto first-song, reward, `!bump`, moderator promote, script, raffle win, the channel-point `queue-jump` redeem) is placed after the last bumped song and before every normal song, so a new bump never pushes an earlier bump down. Fair rank order holds inside the normal group only. The restart-safe rebuild replays the stored group and `Position`. The queue-jump "priority prefix" is this same group.
17. **Song-bump raffle — SR-owned, no existing primitive to reuse (§3.11, L.7/L.8/L.9).** The design corpus had **no** raffle/giveaway/draw primitive (economy's "raffle" is the colloquial name of a `queue-jump` redeem; economy games are gambling, not random-winner draws), so the raffle is **SR-owned** (`ISongRequestBumpService` + L.7 `SongRequestRaffles`/L.8 `SongRequestRaffleEntries`/L.9 `SongRequestBumpTokens`). It does **not** invent a parallel spend path: paid entry **reuses the economy `CatalogPurchases` debit** (K.11) via `CatalogPurchaseId`, exactly like the `queue-jump` redeem. Config (`RaffleEnabled`/`RaffleEntryCost`/`RaffleTicketsPerUser`/`RaffleWinnerCount`/`RaffleIntervalMinutes`, L.4) is **all OFF/default** (raffle off, cost 0, 1 ticket per user — **fairness over pay-to-win**, 1 winner, manual-only). Draw picks `RaffleWinnerCount` random winners (in-box `RandomNumberGenerator`, ticket-weighted); a winner's queued song moves to the `bump` band at fair rank, and a winner with **no** queued song gets a persisted **bump token** (L.9) auto-consumed on their next request. `!raffle` (mod/broadcaster) or the `RaffleIntervalMinutes` cadence triggers it; entry/draw/cancel are multi-write and wrapped in `IUnitOfWork` (all-or-nothing, cancel refunds via the economy refund path).
18. **Auto-bump first song — each user's first song of the stream, off by default (§3.8, L.4 `AutoBumpFirstSong`).** When enabled, a viewer's **first admitted** request of the current stream is bumped (`BumpSource = auto_first`) into the bumped group, after the last bumped song; their later songs stay in the normal group. Default **OFF**. Every admission rule (blocklist, trust, caps, per-role limits, who may play what) runs first; a bump never bypasses a rule. "First of the stream" is keyed on the viewer identity and the current stream session.
19. **Bump command actor model — role setting, default Moderator; a reward is the viewer path (§3.8/§6).** Who may run `!bump` follows the command's role setting like any command; the default is **Moderator** (`music:queue:moderate` floor). `!bump` is a reply command on the bot's `!sr` answer (or takes `<user|songCode|position>`) and calls `IMusicService.BumpAsync`. A viewer can bump through a reward the streamer creates, with `song_bump` as its single action or a pipeline step. Raffle moderation (`!raffle` start/draw/cancel) reuses the same `music:queue:moderate`; viewer raffle entry reuses `music:request:submit` (gated by `RaffleEnabled`). **No new action keys** were introduced.
20. **`SongRequestQueueChangedEvent.ChangeKind += bumped` + a raffle event (§2).** A bump IS a queue-structure reorder, so `ChangeKind` gains `bumped` (this resolves the previously-flagged gap). A new `SongRequestRaffleEvent` (Phase `started`\|`drawn` with winners) lets overlays celebrate the raffle and the feed mirror it over SignalR. `SongRequestItems.BumpSource` (`raffle`\|`command`\|`redeem`) records bump provenance for display/analytics.
21. **Trust scoring is advanced-configurable per modifier; metric base stays fixed (§3.9, L.4 `TrustScoringConfig`).** The **core metric base** — the four metric scores (`requestScore`/`accountScore`/`contentScore`/`popularityScore`), their weights (0.25/0.25/0.30/0.20) and decay constants (0.599/0.499/0.999/0.0003) — is **intentionally NOT configurable**; it is Bamo's fixed foundation. Each **buff/debuff** on top of it (reputation boost, follow penalty, the YouTube channel-quality penalty group, skip/timeout/ban penalties) is **individually toggleable + tunable** via the per-channel `TrustScoringConfig` (L.4 `[VC:JSON]` column). **Every toggle defaults ON and every magnitude defaults to Bamo's current constant, so behavior is unchanged by default** — only a deliberate advanced edit alters it; a disabled modifier drops its line from the computation entirely (not a zeroed weight); validation keeps multipliers in (0,1], penalties/thresholds ≥ 0, and the final score `clamp(0,100)`. Because the config is sensitive, it rides the existing `config` GET/PUT (`music:config:write`, **Editor/Broadcaster** floor) via `MusicConfigDto`/`UpdateMusicConfigDto` — **no new route, DTO route, or action key**; the simple `MinYouTubeTrustScore` floor stays on the mod-level `queue/settings` route as before.

---

<!-- merged-from: design/spec/music-playback-determinism.md | last change 2026-12-01 -->

# Music playback determinism

Status: design, 2026-10-18 (rev 2: equal engines, separate music and bot audio). No code yet.

Stoney, verbatim (2026-10-18): "i paused spotify and it started playing through my old tts widget
instead of the new audio source. it then started spotify again while it was still active. i need a
better and more reliable solution and more deterninistic behavior from this".

## 1. Facts (read on the live box, 2026-10-18)

Channel `019f146e-8303-71ef-b698-18d1098d7d7e`.

Widgets that carry `enableAudio` (Postgres `Widgets` + `WidgetGalleryItems`):

| Widget | Id | Gallery key | Source | enableAudio | Updated |
|---|---|---|---|---|---|
| TTS Audio | 01a03a23-d5f7-7978-abc8-8954f55a8561 | `audio` | first_party | true | 2026-10-18 19:44 |
| Spotify NowPlaying | 019f7867-58fa-7564-bdc4-f1c5405b243e | none | custom | true | 2026-10-17 23:03 |
| TTS Caption | 01a1190f-70f4-787e-8dba-c603239c9262 | `tts_caption` | first_party | false | 2026-10-08 |

- "TTS Audio" IS the system audio widget (gallery key `audio`). Its name says "TTS".
  So Stoney sees it as "the old TTS widget". There is no second `audio` widget.
- "Spotify NowPlaying" is a custom widget with `enableAudio=true`. It can be a second player. Not proven.
- Presence (which widgets are attached now): not checked.
- The "new audio source" Stoney names: not identified in the database. Ask him which OBS source it is.

The pause, from the event journal and the API log:

| Time (UTC) | Event |
|---|---|
| 20:57:22 | Spotify plays "In This Shirt" (1.7 s). Queue = [No Limit (YouTube), KE6X]. |
| 20:57:29 | `POST music/pause` (dashboard). Spotify IsPlaying=false. |
| 20:57:30.17 | YouTube "No Limit" starts (ProgressMs 28). |
| 20:57:30.27 | Queue snapshot `Items: []`. |
| 20:57:37 | `POST music/resume`. Spotify IsPlaying=true while YouTube plays. |
| 20:57:39 | `POST music/pause`. |

Cause of the pause incident:
- `MusicStatePollingService.cs:277` calls `HandOverNextAsync` on every poll tick.
- With Spotify paused, the "is another engine playing" check passes. So the waiting YouTube head starts.
- A pause is read as "the engine is free". That is wrong. A pause is owner intent.
- `MusicService.ResumeAsync` resumes the active provider (Spotify). It does not know YouTube plays.

Earlier incidents tonight (cause files in the session scratchpad):
1. Queue wipe: `FairQueue.RemoveThrough` removes up to a deep match. 16 rows went.
2. Push+skip played a stray Spotify track.
3. A new Spotify request jumped a waiting YouTube head (`HandOverAdmittedIfIdleAsync`, MusicService.cs:1221).
   Then the head was removed as played.
4. The YouTube player ran in the wrong overlay.
5. Spotify resumed while YouTube played.
6. A manual pause by the owner caused a hand-over (above).

Shared root: six places can start playback (`HandOverNextAsync` callers: OverlayHub.cs:488-489,
MusicStatePollingService.cs:277, SongRequestQueueReconciler.cs:168, YouTubePlayerReportService.cs:80,
PlayOnceResumeHandler.cs:108, YouTubeMusicProvider.cs:160). Each one guesses the state from what it sees.
Nobody owns the state.

Later on 2026-10-18 (owner action, by Arc): `enableAudio` set to false on "Spotify NowPlaying"
(019f7867-...). The old Settings value is backed up in the session scratchpad.

Facts for the equal-engine rules (read in the repo, 2026-10-18):
- `IMusicProvider` (Domain/Music/Interfaces/IMusicProvider.cs:181-215) already has Play, Pause, Skip,
  Previous, SetVolume, Seek, SetShuffle, SetRepeat. Start-a-track is split over `IMusicProviderPlayNow`
  and `IMusicProviderStartTrack`.
- The Stream Deck plugin (tools/streamdeck/music/src/actions, 24 actions) calls the Automation API through
  `automationClient.invoke` (musicAction.ts:95). It names no engine. It is engine-neutral today on its side.
- The overlay already gets a Spotify Web Playback SDK token: `GET /api/v{version}/overlay/spotify-token`
  (server/openapi/v1.json:69473). So the music widget can host both engines in the browser.
- Not checked: which of the 8 provider methods the YouTube provider really implements (no-op or real).
  S-PD-0 lists it before any build.

## 2. Rule: one playback owner per channel

- One class owns playback for a channel: `PlaybackDirector` (one instance state per channel).
- It is the ONLY code that starts, pauses, resumes, skips, seeks, sets volume or hands over an engine.
- Every other code sends it an input event. No other code calls an engine's play, pause or push.
- Inputs are handled one at a time per channel (a per-channel lock or channel queue).
- Every transition writes one journal event: `PlaybackTransitionedEvent { From, To, Input, Engine, QueueItemId, Reason }`.

### 2.1 Equal engines (Stoney, verbatim, 2026-10-18)

"i need youtube and spotify to get equal treatment, controls via streamdeck/ui and the now playing widgets
should ALL work with both. the queue MUST be able to switch effortlessly and obey the fair queue system."

- One engine interface: `IPlaybackEngine`. Spotify and YouTube each implement all of it. No optional part.

  | Member | Meaning |
  |---|---|
  | `EngineKind Kind` | `Spotify` or `YouTube`. Data only; no caller branches on it. |
  | `Start(item)` | Play this queue item now. Spotify: PUT /me/player/play {uris}. YouTube: `music.play` to the music widget. |
  | `Pause()` / `Resume()` | Pause or resume the current track. |
  | `Stop()` | Pause and forget the track (used at a hand-over). |
  | `Seek(ms)` | Move inside the current track. |
  | `SetVolume(0-100)` | Engine volume (the music level, see 3). |
  | `Previous()` | Restart the current track if progress > 3 s, else replay the last played item (see below). |
  | `Reports` | A stream of `EngineReport` and `TrackEnded` in one shape for both. |

- `Previous` is the director's job, not the engine's. The director keeps a played-history list per channel
  (the last 20 played items). Previous puts the last played item back at the head and starts it.
  Spotify's own previous is never called: it would leave our queue and history.
- One now-playing shape for both engines: `NowPlaying { Engine, ItemId?, Title, Artists[], AlbumArtUrl,
  DurationMs, ProgressMs, IsPlaying, RequestedBy?, Volume, Muted, State }`. The director builds it from reports.
  One hub event carries it: `music.nowPlaying`. One REST read returns it: `GET music/now-playing`.
- Every control surface sends director inputs, never engine calls:
  - Dashboard music page and the mini player.
  - Automation API (the Stream Deck plugin and any client). Same action names as today.
  - Chat commands (`!skip`, `!pause`, `!resume`, `!volume`, `!song`, `!previous`).
  - Pipeline actions (music play/pause/skip/seek/volume/previous).
- Every now-playing widget (first-party and custom) reads `music.nowPlaying` only. A widget never calls
  the Spotify API or reads a YouTube player for its data.
- Account features with no YouTube counterpart (save track, follow artist, add to a Spotify playlist) stay as
  they are. They act on the Spotify catalog id of the item. For a YouTube item they return a typed
  `NotSupportedForEngine` result. The Stream Deck key shows it dimmed (the `disallows` path, musicAction.ts:58).
  They are account actions, not playback controls, so they do not break equal playback treatment.
- Guard: a source-scan test fails if any controller, chat command, pipeline action, Automation handler or widget
  file names `Spotify` or `YouTube` while it calls a playback control (allow-list: the two engine classes and their adapters).

### States

| State | Meaning |
|---|---|
| `Idle` | Nothing plays. Queue empty or no engine ready. |
| `Starting(engine, item)` | A start was sent. We wait to SEE it play. Deadline 10 s. |
| `Playing(engine, item?)` | An engine plays. `item` is the queue head, or null for the owner's own music. |
| `PausedByOwner(engine, item?)` | The owner paused. Nothing starts until the owner acts. |
| `Blocked(reason)` | A start is needed but impossible (music widget not open, token dead). Visible error. |

Music mute is not a state. It is a flag on the music output (see 3). A muted engine keeps playing and
keeps its place in the queue.

### Inputs

| Input | Source |
|---|---|
| `RequestAdded` | Song request admitted to the fair queue. |
| `EngineReport(engine, uri, isPlaying, progress)` | Spotify poll, YouTube player report. Same shape. |
| `TrackEnded(engine, uri)` | YouTube ENDED; Spotify: uri changed or progress reset after near-end. |
| `OwnerPause / OwnerResume / OwnerSkip / OwnerPrevious` | Any control surface (2.1), or detected in an engine (see 4). |
| `OwnerSeek(ms) / OwnerVolume(level) / OwnerMute(on)` | Any control surface. |
| `DuckStart(percent) / DuckEnd` | Bot audio (TTS, sounds) starts and ends. While ducked the music level is the owner level times percent. |
| `OutputAttached / OutputDetached` | Music widget presence. |
| `StartTimeout` | `Starting` deadline passed. |

### Transitions (the full table; anything not listed is ignored and logged)

`next` means the fair-queue head (`FairQueue<T>`, music-sr.md §3.8/§3.9). The director never picks an item itself.

| From | Input | To | Action |
|---|---|---|---|
| Idle | RequestAdded, head ready | Starting(head.engine, head) | start head on its engine |
| Idle | EngineReport playing (owner music) | Playing(engine, null) | none |
| Starting(e, i) | EngineReport e plays i.uri | Playing(e, i) | mark i as played (see 6) |
| Starting(e, i) | StartTimeout | Blocked("did not start") | keep i at head; show error. When the start paused the owner's music on another engine, that music resumes and the director follows it |
| Playing(Spotify, *) | any input or deadline tick, a Spotify request waits, none lined up, 15 s or less left of the song that plays | same | the first Spotify item in fair order (not only the head) goes into Spotify's own queue (`QueueNext`), journal `lined_up`. One at a time. A refused add is retried on a later input or tick |
| Playing(Spotify, *) | EngineReport Spotify plays the lined-up row, head is not YouTube | Playing(Spotify, row) | the row leaves the queue as played; the next Spotify item is lined up |
| Playing(Spotify, *) | EngineReport Spotify plays a new uri, head is YouTube | Starting(YouTube, head) | pause Spotify, seek it to 0, remember the pause, start the head. A lined-up row seen there stays in the queue unplayed |
| Playing(e, null) | RequestAdded | Playing(e, null) | line up as above; no cut of the owner track |
| Playing(YouTube, i) | TrackEnding(YouTube, i.uri), next is not YouTube, Spotify paused by us | Playing(YouTube, i) | resume Spotify; Skip instead when a lined-up row waits and Spotify's paused track is not that row |
| Playing(YouTube, i) | TrackEnded(YouTube, i.uri), next is YouTube | Starting(YouTube, next) | Spotify stays paused |
| Playing(YouTube, i) | TrackEnded(YouTube, i.uri), Spotify paused by us, no TrackEnding came | Playing(Spotify, *) | resume (or skip, as above) at ENDED: fallback for an old cached page |
| Playing(e, i) | TrackEnded(e, i.uri) | Starting(next) or Idle | if next.engine != e: e already ended, start next on its engine |
| Playing(e, *) | OwnerSkip, e has its own queue (Spotify) | Starting(next) or Playing(e, null) | e is never paused: a head e already holds plays through e's skip; another head on e starts over the current track; no head: e's skip moves on to the owner's next track |
| Playing(e, *) | OwnerSkip, e has no queue of its own (YouTube) or the head is on another engine | Starting(next) or Idle | stop e; wait for e's paused report (max 2 s); start next |
| Playing(e, *) | OwnerPrevious, progress > 3 s | Playing(e, *) | seek e to 0 |
| Playing(e, *) | OwnerPrevious, progress <= 3 s | Starting(last.engine, last) | put last played item at head; stop e; start it |
| Playing(e, *) | OwnerSeek / OwnerVolume / OwnerMute | Playing(e, *) | apply to e (mute: see 3) |
| Playing(e, *) | DuckStart / DuckEnd | Playing(e, *) | set e to the effective level: muted ? 0 : ducked ? volume * percent / 100 : volume |
| PausedByOwner(e, *) | OwnerSeek / OwnerVolume / OwnerMute / DuckStart / DuckEnd | PausedByOwner(e, *) | apply to e, same effective level |
| Playing(e, *) | OwnerPause | PausedByOwner(e, *) | pause e |
| PausedByOwner(e, *) | OwnerResume | Playing(e, *) | resume e ONLY |
| PausedByOwner(e, *) | RequestAdded, EngineReport paused, poll tick | PausedByOwner | none |
| PausedByOwner(e, *) | OwnerSkip | Starting(next) or Idle | start head; a head e already holds in its own queue plays through e's skip |
| PausedByOwner(e, *) | OwnerSeek / OwnerVolume / OwnerMute | PausedByOwner(e, *) | apply to e. Arc's decision, pending Stoney: OwnerSeek, OwnerVolume, OwnerMute are accepted in PausedByOwner |
| any | EngineReport of an engine that is not the owner engine, playing | same | pause that engine; log `foreign_engine_silenced` |
| Blocked | EngineReport playing | Idle, then Playing(engine, null) or Playing(engine, row) | follow that music (journal `music_playing`); a waiting head lines up at its end |
| Blocked | OutputAttached / token restored | Idle | re-evaluate |
| Blocked | RequestAdded | Idle, then Starting(head) | an engine whose last report plays is followed first, so the head never starts over it; otherwise re-evaluate the kept head and start it as Idle + RequestAdded does; journal reason `request_added`. While the head's engine still cannot start (no Music Player page open), the tick changes nothing |

Changed 2026-10-19 night (owner logic). Stoney, verbatim:

"so let me be clear one more time about the logic.
spotify plays it's own auto queue and does its own magic, the fair queue system will ALWAYS dispatch ONE song into the manual spotify queue if there is one requested, so spotify has its auto queue AND 1 song dispatched automatically. and then handle the youtube transition on top of that by pausing spotify playback right as the next song plays, then make youtube play, when youtube is end - 3s we resume spotify again
it is really important to keep spotify doing what it does best while we correctly handle youtube's takeover and its ending of playback"

"so if the queue says: 1 yt:abcd, 2: sp:abcd then we queue sp:abcd to spotify even if yt:abcd needs to play first, it ensures that spotify plays the right song when we resume it's playback after youtube has finished, the same goes for when there are 3 youtube songs before the next spotify song"

Arc's decisions under these words (main session): the near-end cut (6 s) and the head-only 15 s line-up are
gone. Exactly one Spotify request sits in Spotify's own queue at a time, lined up as soon as Spotify has a
device. A YouTube head never cuts a Spotify song: it takes over when Spotify reports its next track (pause,
seek 0, start YouTube). The Music Player page reports `ENDING` once at 3 s left (input `TrackEnding`); Spotify
resumes then. Only YouTube: no Spotify command is sent. Only Spotify: Spotify's own queue does every song change.

**Changed 2026-11-17.** Stoney: "the fair queue system really needs to enqueue the next song later, almost at the
end of the current song so that other people can queue their slot without having to do the whole juggling of
removing it and requeueing the person who got moved down". The line-up waits for the last 15 s of the song that
plays (Spotify's song, or the video Spotify is held for); the 1 s deadline tick checks it. Until then the request
stays in the fair queue, where a later request can still rank above it. A song of unknown length lines up at once.
15 s is above Spotify's longest crossfade (12 s) and the owner hand-over (6 s).

**Changed 2026-12-01.** Stoney, during his stream: "when a song request comes in at the very last moment right
before it needs to transition it needs to not override the pending track, we already enqueue a song at the last
moment so lets not override this at the very last moment, this is bad for the music flow". The pending song is
locked: the lined-up request, else the request that is starting, else the queue head (a waiting video) once the
playing song has 15 s or less left. A later request is placed behind it, and a fair re-sort does not pass it.
Requests already ranked above it keep their place. A manual move by the streamer or a moderator still wins
(then "fair order first" of 2026-11-08 applies to that move).

Changed 2026-10-19 evening (qtkitte live: every YouTube request was refused twice and dropped while her OBS had no
Music Player page open). An engine that cannot take a start (no player page, Spotify not connected, a typed
engine block) is not a fault of the item: the item waits at the head and never counts a failed start. Only a
start the engine accepts the shape of and then refuses or times out counts.

Changed 2026-10-19 (behavior audit). Source: Stoney 2026-10-19, "the music should NEVER EVER be cleared out".
Arc's reading: a skip, a failed start or a Blocked state never leaves the music paused or stopped. The old
rows paused Spotify on every skip and left it paused after a failed YouTube hand-over. Row 28 still blocks at
the device change itself; the next playing report from the new device is followed (no transfer is sent).

Engine switch (Spotify to YouTube or back) happens ONLY at the queue head, in the rows above.
No timer guesses the gap. The next engine starts after the old engine's `TrackEnded` or its confirmed
paused report, never on a fixed delay. A missing confirmation after 2 s is logged `stop_unconfirmed`
and the start goes ahead (the foreign-engine row silences the old engine if it plays on).

The poll tick is NOT an input. A poll only produces `EngineReport`. The recovery tick at
MusicStatePollingService.cs:277 goes away; `Blocked` plus `OutputAttached` replace it.

Decided (Stoney, 2026-10-19, picked 'Blocked error'): when the bot cannot start a requested song, the requester sees a clear, visible Blocked error that says why, the same as other blocked actions.

Arc's decision, pending Stoney: a play-once video that ends with no resume pending lets the director start the waiting request.

Arc's decision, pending Stoney: Blocked + RequestAdded retries the head (Blocked -> Idle, re-evaluate head).

Arc's decision, pending Stoney: PREMIUM_REQUIRED already wired. A Spotify start that answers PremiumRequired ends the director Blocked with the premium reason (thrown at SpotifyMusicProvider.cs:2056-2059, mapped at EngineBlockMap.cs:28, proven by commit 217872749).

## 3. Rule: two system widgets, two audio levels

Stoney, verbatim (2026-10-18): "we need a separate widget for the music, and one for the tts and other audio
comming from the bot. music must be controllable individually and be allowed to run on the users machine with
a different volume than chat hears."

### 3.1 Two first-party widgets

| Widget | Gallery key | Plays | Never plays |
|---|---|---|---|
| Music Player | `music_player` (new) | YouTube iframe player and the Spotify Web Playback SDK player | TTS, alerts, sounds |
| Bot Audio | `audio` (existing, renamed) | TTS, alert sounds, sound commands, other bot audio | music |

- Music output goes to ONE widget: the enabled widget with gallery key `music_player`. Lookup by gallery key only.
- `enableAudio` on any other widget is ignored for music. A custom widget never gets a music command.
- Before `Starting` on any engine that plays in the overlay: the director checks presence of the music widget.
  Missing → `Blocked("music widget not open")`, an error in the actionable-errors inbox, and one chat notice.
- Two `music_player` widgets present: the director picks the newest connection, tells the others `music.stop`,
  and logs `duplicate_output`.
- Each widget is its own OBS browser source. So OBS shows two mixer rows: "Music" and "Bot Audio".

### 3.2 Music level, mute and pause apart from bot audio

- The music widget has its own level and mute, set by `OwnerVolume` / `OwnerMute`. Bot audio has a separate level.
- Music mute sets the player volume to 0 and keeps it playing. Music pause pauses the engine. Neither touches bot audio.
- TTS ducking (if enabled) lowers the music widget level while TTS plays. It is a director action, so a
  ducked level never overwrites the owner's set level.

### 3.3 Hear music at home at a different level than the stream

Options:

| Option | How | Verdict |
|---|---|---|
| A. Local monitor player in sync | A second player in the dashboard tab plays the same track at the same position. | Rejected. Spotify plays on one device per account at a time; a second Spotify player takes the stream away from OBS. Sync drift on YouTube needs constant seeks. |
| B. OBS monitoring of the Music source | Music source set to "Monitor and Output". | Chosen, with a condition (below). One player, so no drift and no second Spotify device. |
| C. Spotify desktop app as the engine device | OBS captures the Spotify app with application audio capture. | Allowed for owner music only. The bot cannot reach a YouTube item that way. |

Condition for B: in plain OBS, the monitor plays the source after its volume fader (not checked; S-PD-9
proves it). Then the stream and the monitor hear the same level. Two ways to split them:
1. The streamer's monitor device has its own volume in the OS mixer (Windows: the OBS row in the volume mixer, or a
   separate output device). Simple; it changes all monitored sources together.
2. The exeldro "Audio Monitor" OBS plugin gives the Music source its own monitor volume. Per source; an extra plugin.

The setup guide lists both. The dashboard shows a one-time hint on the Music Player widget: "To hear music at a
different level, set the Music source to Monitor and Output in OBS".

What Spotify's own client does: Spotify plays on one active device per account. If the streamer opens Spotify on the
PC while the overlay player is the active device, playback moves to the PC app and the stream loses the music. The
director sees the device change in the poll (`device.id` differs) and reports `Blocked("Spotify moved to another
device")` with a one-click "Move back" (the existing transferDevice action). It never moves the device back by itself.

## 4. Rule: owner intent wins

- Owner pause, resume, skip and previous are inputs. They never cause a hand-over by themselves.
- Every control surface sends `OwnerPause` etc. to the director. Not to an engine.
- `music/resume` resumes the engine in the state. If the state is `Playing(youtube)` it never touches Spotify.
- Detection in the Spotify app (no API call from us):
  - The director keeps `expected` = what it last told Spotify (play or pause) and when.
  - A Spotify report of `isPlaying=false` with the same uri, mid-track (progress < duration - 6 s),
    and no pause sent by us in the last 5 s = `OwnerPause`.
  - `isPlaying=true` while state is `PausedByOwner(spotify)` and we sent no resume = `OwnerResume`.
  - A uri change mid-track that we did not send = `OwnerSkip` (owner picked a track in Spotify).
    The new track is owner music: `Playing(spotify, null)`. The queue head stays.
- Detection in YouTube: the music widget reports PAUSED without a `music.pause` from us = `OwnerPause`.

## 5. Rule: no engine resumes while another is active

- Only the director resumes. It resumes only the engine of its state.
- `ResumeSpotifyAfterYouTubeAsync` runs only on `TrackEnded(youtube)` with an empty queue,
  and only if Spotify was playing owner music before the YouTube item started (remembered in state).
  The same rule holds the other way: owner music on YouTube is resumed after a Spotify item on the same terms.
- Hand-over happens only at `TrackEnded`, at Spotify's next track while a YouTube head waits, at `OwnerSkip`,
  or at `OwnerPrevious`. A Spotify song is never cut.
- A new request goes to an engine only as the head in `Idle` or a hand-over, or as the one Spotify line-up.
  This removes the jump in incident 3 (`HandOverAdmittedIfIdleAsync` must route through the director).
- At most one request waits in Spotify's own queue at a time (the line-up, owner 2026-10-19 night). It is the
  first Spotify request in fair order, even when YouTube requests are above it. It is lined up in the last 15 s
  of the song that plays (2026-11-17).

## 6. Rule: only the owner of state changes the queue

- The queue is `FairQueue<T>` (Bamo's algorithm, music-sr.md §3.8/§3.9). The director reads its head; it never
  reorders. One queue holds both engines' items; engine is a field of the item, not a separate queue.
- An item leaves the queue only when the director sees it play as the head (`Starting → Playing`),
  or by an explicit remove (owner, mod, requester), or when it fails to start twice (`Blocked`, then dropped with a notice).
  An engine that cannot take a start at all (no Music Player page open) never counts as a failed start.
- `FairQueue.RemoveThrough` is deleted. No removal by a match at any depth.
- A report of a queued track that is not the head (Spotify played it on its own) removes that one row only
  and logs `played_out_of_order`. Rows above it stay.
- The reconciler stops changing the queue. It becomes a report adapter that sends `EngineReport` / `TrackEnded`.

## 7. Test matrix (scenario tests, Infrastructure.Tests/Music/PlaybackDirectorTests)

Each test drives inputs into the director with fake engines and a fake clock. It asserts the final state,
the engine calls made (and not made), the queue rows, the `music.nowPlaying` payload, and the journal transition events.
Every control test (marked E) runs twice: once with the playing item on Spotify, once on YouTube. Same assertions.

| # | Scenario | Expected |
|---|---|---|
| 1 | 16 items, Spotify reports item 16 playing | 15 rows stay; only row 16 removed; `played_out_of_order` |
| 2 | Push+skip path: start head | one `PlayNowAsync(head)`; no push, no skip call |
| 3 | YouTube head waits on owner Spotify music; Spotify request arrives | Spotify request stays #2 and is lined up in Spotify's queue in the last 15 s of the owner's song; when Spotify reaches it, Spotify pauses on it and the YouTube head starts; the Spotify request leaves only when it plays after the resume; nothing removed early |
| 4 | Two widgets have `enableAudio`; one has gallery key `music_player` | music commands only to `music_player` |
| 5 | YouTube plays; dashboard resume | no Spotify call; YouTube resumes if paused |
| 6 | Owner Spotify music; YouTube head waits; owner pauses in dashboard | `PausedByOwner`; YouTube not started on 10 poll ticks |
| 7 | Same as 6, pause detected from Spotify report | same as 6 |
| 8 | PausedByOwner; owner resumes in Spotify | `Playing(spotify)`; queue untouched |
| 9 | PausedByOwner; owner skips | head starts |
| 10 | YouTube plays; owner pauses in the widget | `PausedByOwner(youtube)`; Spotify untouched |
| 11 | Spotify starts on its own while YouTube plays | Spotify paused; `foreign_engine_silenced` |
| 12 | YouTube ends, queue empty, Spotify was playing before | Spotify resumes once |
| 13 | YouTube ends, queue empty, Spotify was paused by owner before | Spotify stays paused |
| 14 | Music widget missing at start | `Blocked`; error in inbox; head kept |
| 15 | Music widget attaches while `Blocked` | head starts |
| 16 | Start sent, no report in 10 s | `Blocked("did not start")`; head kept |
| 17 | Owner picks a non-queue track in Spotify mid-request | `Playing(spotify, null)`; head kept |
| 18 E | Pause, resume, skip, seek, volume from dashboard | same state, same engine-call count, same journal events for both engines |
| 19 E | Same controls through the Automation API (Stream Deck path) | identical to 18 |
| 20 E | Same controls through chat commands and pipeline actions | identical to 18 |
| 21 E | `music.nowPlaying` payload | every field filled for both engines; `Engine` differs only |
| 22 E | Previous at progress 10 s / at 1 s | seek to 0 / last played item back at head and started; queue order below unchanged |
| 23 | Queue: Spotify A (user1), YouTube B (user2), Spotify C (user1); A ends | B starts on YouTube after A's `TrackEnded`; no fixed delay; then C; order equals the FairQueue order |
| 24 | Spotify item ends; YouTube head; Spotify never reports paused | YouTube starts at 2 s; `stop_unconfirmed` logged |
| 25 | Music mute while TTS plays | music level 0, music still plays; bot audio level unchanged; no TTS call |
| 26 | TTS ducking ends after owner changed the volume mid-TTS | music returns to the owner's new level |
| 27 | TTS played: which widget gets it | only `audio` (Bot Audio); `music_player` gets no TTS |
| 28 | Spotify device changes to the PC app while the overlay was active | `Blocked("Spotify moved to another device")`; no automatic transfer |
| 29 | Save-track on a YouTube item | `NotSupportedForEngine`; no Spotify call |
| 30 | Source-scan guard | fails when a control surface or widget names an engine at a control call |
| 31 | Spotify plays; queue [yt1, sp1] | sp1 lined up in the song's last 15 s; Spotify song plays to its end; next Spotify track: pause + seek 0, yt1 starts, sp1 stays queued; ENDING of yt1: Spotify resumes; Spotify plays sp1, sp1 played |
| 32 | Spotify plays; queue [yt1, yt2, yt3, sp1] | sp1 lined up; yt1, yt2, yt3 start at each ENDED with Spotify paused; ENDING of yt3: Spotify resumes |
| 33 | Spotify plays; queue [sp1, yt1, sp2] | sp1 lined up; Spotify plays sp1 (played); sp2 lined up; Spotify reaches sp2: pause + seek 0, yt1 starts, sp2 stays queued; ENDING: resume; sp2 played |
| 34 | A Spotify request arrives while YouTube plays (Spotify paused by us) | it is lined up in the video's last 15 s; at ENDING Spotify skips (its paused track is not the request) |
| 35 | Only Spotify, 2 requests | one lined up; after it plays, the second; no pause, skip or start sent |
| 36 | Only YouTube, 2 requests | yt1 starts, yt2 at ENDED; no Spotify command; empty queue = Idle |
| 37 | ENDING never arrives | Spotify resumes at ENDED |

## 8. Implementation plan (one builder item each)

Lane notes: a "P" mark means the item may run in parallel with the others marked P in the same step.
Within the 2-builder limit.

| Step | Item | Depends on | Tests |
|---|---|---|---|
| 0 | **S-PD-0 Engine audit.** Read-only: list each `IMusicProvider` member for YouTube and Spotify (real / no-op). Output: a table in this spec. | none | none |
| 1 | **S-PD-1 Director core.** State machine, inputs, transition table, per-channel lock, `PlaybackTransitionedEvent`, played history. Pure, fake engines. | 0 | 1, 2, 6, 8, 9, 12, 13, 16, 17, 22, 23, 24 |
| 2 P | **S-PD-2 Engine interface.** `IPlaybackEngine` with both adapters over the existing providers; fill the gaps from S-PD-0. | 1 | 18 (director level), 21 |
| 2 P | **S-PD-3 Queue ownership.** Delete `RemoveThrough`; reconciler becomes a report adapter; removal only by the director. | 1 | 1, 3 end to end with the real `FairQueue` |
| 3 | **S-PD-4 Single entry point.** Route all six `HandOverNextAsync` callers and `HandOverAdmittedIfIdleAsync` through the director; delete the poll-tick recovery. Engine-call guard. | 2, 3 | 30 |
| 4 P | **S-PD-5 Control surfaces.** REST, Automation API, chat commands, pipeline actions send director inputs only. `music.nowPlaying` event + `GET music/now-playing`. | 4 | 18, 19, 20, 29 |
| 4 P | **S-PD-6 Owner intent detection.** Spotify and YouTube owner-action detection; Spotify device change. | 4 | 5, 7, 10, 11, 28 |
| 5 P | **S-PD-7 Music Player widget.** New first-party `music_player` widget hosting the YouTube player and the Web Playback SDK; gallery-key-only output; presence; duplicate output. | 5 (S-PD-5) | 4, 14, 15 |
| 5 P | **S-PD-8 Bot Audio split.** The `audio` widget plays bot audio only; rename to "Bot Audio"; separate music level, mute, ducking. | 5 (S-PD-5) | 25, 26, 27 |
| 6 | **S-PD-9 Migration.** See 9. | 7, 8 | migration test per channel shape |
| 7 P | **S-PD-10 Now-playing widgets.** First-party now-playing widgets read `music.nowPlaying` only; widget SDK gets the same event. | 5 | 21 in the widget test |
| 7 P | **S-PD-11 Dashboard state.** Music page and mini player show the director state ("Paused by you", "Blocked: music widget not open"), music level and mute apart from bot audio; Stream Deck key states from `music.nowPlaying`. | 5 | dashboard view tests |
| 8 | **S-PD-12 Live proof.** On the box, with throwaway queue items only: the six incidents, an engine switch both ways, every Stream Deck control on both engines, the OBS monitor level check (3.3). Journal read back. | all | live |

## 9. Migration for existing channels

Runs once per channel (a run-once guard by DB provider; both migration sets if a column changes).

1. Every channel gets one `music_player` widget row, created disabled-for-music until its first OBS attach.
   Name "Music Player". It is a new widget, so OBS needs a new browser source: the dashboard shows an
   actionable-errors entry "Add the Music Player to OBS" with the URL and a copy button.
2. Until that widget attaches, the existing `audio` widget keeps playing music (the current behavior), so no
   channel loses music on deploy. The first `music_player` attach moves music over; `audio` then plays bot audio only.
3. The existing `audio` widget (first-party): default name changes to "Bot Audio" only where the row still has the
   default name "TTS Audio". A name the streamer changed stays.
4. Custom widgets with `enableAudio=true`: nothing is changed in their row. They never got music after S-PD-7
   (gallery-key rule). The dashboard lists them once: "These custom widgets have audio on: <names>. Music now plays
   in the Music Player."
5. Stoney's channel: "Spotify NowPlaying" (019f7867-...) already has `enableAudio=false` (backup in the session
   scratchpad). After S-PD-10 it reads `music.nowPlaying`, so it shows YouTube items too. If his custom code calls
   Spotify directly, it keeps working for Spotify only; the migration does not edit custom code. S-PD-9 reports it.
6. Existing music volume (if stored on the `audio` widget settings) is copied to the music level; the bot audio
   level keeps the old value. Not checked where the volume lives today; S-PD-0 finds it.

## 10. Safe steps until the director ships

1. Keep `enableAudio=true` on "TTS Audio" (01a03a23-...). It is the gallery `audio` widget, the only one the
   YouTube dispatcher targets today (`YouTubePlayerDispatcher.cs`, OverlayHub.cs:192-197). Undoing it stops YouTube songs.
2. Pause with the Spotify app or dashboard ONLY when the queue is empty. With a YouTube head waiting, a pause starts it.
3. Do not press dashboard resume while a YouTube song plays. It resumes Spotify on top.
4. Ask Stoney which OBS source is "the new audio source". If it is a separate browser source of the same overlay,
   both may load the audio widget. Presence was not checked.

## 11. S-PD-0 audit result

Read from the code on 2026-10-18, branch master. No code changed. Paths are under `server/src/`.
Legend: real = does the work. no-op = returns without effect. throws = raises on a known failure.
Interface files in `NomNomzBot.Domain/Music/Interfaces/`: `IMusicProvider.cs` (IMP), `IMusicProviderPlayNow.cs` (PlayNow), `IMusicProviderStartTrack.cs` (StartTrack).
Provider files in `NomNomzBot.Infrastructure/Music/`: `SpotifyMusicProvider.cs` (SP), `YouTubeMusicProvider.cs` (YT).
SP implements IMusicProvider, IMusicRemoteProvider, IMusicProviderManageApi, IMusicProviderStartTrack (SP:56-60). YT implements IMusicProvider, IMusicProviderManageApi, IMusicProviderPlayNow, IMusicProviderPlayerGate (YT:58-63).

### 11.1 (a) Member table

| Member (interface line) | Spotify | YouTube |
|---|---|---|
| `Provider`, `Capabilities` (IMP:168, 171) | real (SP:128, 176) | real (YT:109, 117) |
| `PlayAsync` (IMP:181) | real: PUT /me/player/play; silent no-op when the token is null (SP:193-207) | real: `youtube.resume` to the player; throws `NoActiveDeviceException` with no player (YT:143-147, 193-203) |
| `PauseAsync` (IMP:183) | real (SP:209) | real: `youtube.pause`; throws with no player (YT:149) |
| `SkipAsync` (IMP:185) | real (SP:225) | real: calls the dispatcher `HandOverNextAsync`, else `StopAsync` (YT:155-163) |
| `PreviousAsync` (IMP:188) | real: POST /me/player/previous; silent no-op when the token is null (SP:241-258) | no-op, logs debug (YT:205-211) |
| `SetVolumeAsync` (IMP:191) | real: PUT /me/player/volume; silent no-op when the token is null (SP:260-279) | real: `youtube.volume`; throws with no player (YT:213-221) |
| `SeekAsync` (IMP:198) | real (SP:696-716) | real: `youtube.seek`; throws with no player (YT:223-231) |
| `SetShuffleAsync` (IMP:205) | real (SP:718) | no-op (YT:233-241) |
| `SetRepeatAsync` (IMP:212) | real (SP:740) | no-op (YT:243-251) |
| `GetDevicesAsync` (IMP:219) | real; returns [] when the token is null (SP:797-804) | no-op, returns [] (YT:253-260) |
| `TransferPlaybackAsync` (IMP:225) | real; throws `DeviceTransferFailedException` on a rejected transfer (SP:767-795) | no-op (YT:262-271) |
| `GetCurrentTrackAsync` (IMP:240) | real: GET player state (SP:281) | real: built from the player report and the pushed track, no Data API call; CanSkipPrevious, CanSetShuffle, CanSetRepeat false (YT:273-339) |
| `SearchAsync` (IMP:255) | real (SP:347) | real (YT:341) |
| `ResolveTrackAsync` (IMP:269) | real (SP:428) | real (YT:393) |
| `OwnsLink`, `OwnsTrackUri` (IMP:277, 281) | real (SP:421, 425) | `OwnsLink` real (YT:391); `OwnsTrackUri` uses the interface default |
| `AddToQueueAsync` (IMP:283) | real: POST /me/player/queue; throws `MusicAuthenticationFailedException`, `NoActiveDeviceException`, `MusicForbiddenException` (SP:578-605, 631-652) | real, different meaning: plays now if the player is idle, else fills a one-slot "next" buffer; with no player it stores the track in that buffer and answers true (YT:483-518) |
| `GetQueueAsync` (IMP:298) | real: GET /me/player/queue, null when it cannot answer (SP:664) | real: only the one-slot "next" buffer (YT:536-559) |
| `GetEmbeddedPlaybackTokenAsync` (IMP:311) | real (SP:530) | no-op, returns null (YT:562-569) |
| `TryGetCoolingUntil` (IMP:326) | real (SP:131) | real: Data API quota (YT:131) |
| `WorksWithoutConnectionAsync` (IMP:178) | interface default, false | real, true (YT:140) |
| `PlayNowAsync` (PlayNow:415) | not implemented | real: finds the player, sends `youtube.play`, marks pushed; returns false with no video id or no player (YT:170-191) |
| `StartTrackAsync` (StartTrack:443) | real: PUT /me/player/play {uris}; same exceptions as AddToQueue (SP:607-662) | not implemented |

### 11.2 Gaps the S-PD-2 adapters must fill

1. Start: Spotify has only `StartTrackAsync`. YouTube has only `PlayNowAsync`. The adapters map `Start(item)` to each. Failure differs: SP throws on no device or a dead token, YT returns false on no player. The adapter must turn both into one typed result.
2. Missing precondition differs. SP returns silently when the token is null (SP:196-197, 244-245, 263-264). YT throws `NoActiveDeviceException` with no player (YT:200-201). Both must become the same `Blocked` reason.
3. Previous: YT is a no-op. Spec 2.1 puts Previous in the director, so the engine needs only `Seek(0)` and `Start(item)`. SP's POST /me/player/previous must not be called.
4. Stop: no member exists. SP has no stop (use pause). YT has `StopAsync` only on the dispatcher (`youtube.stop`), reached from `SkipAsync` (YT:160-162). The adapters must add `Stop()`.
5. Resume: SP `PlayAsync` sends PUT /me/player/play with no body. YT `PlayAsync` sends `youtube.resume`. Both must be tested as "resume this engine only".
6. Reports: SP is a poll (`GetCurrentTrackAsync`, `MusicStatePollingService`). YT is a push (`YouTubePlayerReportService`, plus a heartbeat in `audio.vue`). YT ended comes from `YouTubePlayerReportService.cs:78-80`. SP has no ended signal; the adapter must derive it (spec 2.1 Inputs).
7. Shuffle, Repeat, Devices, Transfer, embedded token: YT no-op. They are not director inputs. The adapter returns a typed "not supported"; the dashboard gates on `Capabilities`.
8. YT `SkipAsync` calls the dispatcher `HandOverNextAsync` (YT:160). That is one of the six hand-over callers and must go through the director.
9. `AddToQueueAsync` on both engines must not be called by the director (spec 5: start the head with Start).

### 11.3 (b) Hand-over callers (as of now)

Two methods shared the name. `ISongRequestHandover.HandOverNextAsync(string)` (DELETED in S-PD-4c2b B2; every caller now sends a director input) (declared `Music/SongRequestQueueStore.cs:48`, implemented `Music/MusicService.cs:2594`) takes the fair-queue head to the engine. `IYouTubePlayerDispatcher.HandOverNextAsync(Guid)` (declared `Music/YouTubePlayerDispatcher.cs:71`, implemented `:189`) hands the YouTube one-slot buffer to the player.

| # | Caller | Method called | Trigger |
|---|---|---|---|
| 1 | `NomNomzBot.Api/Hubs/OverlayHub.cs:488` | dispatcher | audio widget ready, when `ReplayCurrentAsync` replayed nothing |
| 1b | `NomNomzBot.Api/Hubs/OverlayHub.cs:489` | ~~`ISongRequestHandover`~~ | same ready event, always. GONE in S-PD-4c2b B2: sends the director `OutputAttached` |
| 2 | `NomNomzBot.Infrastructure/BackgroundServices/MusicStatePollingService.cs:277` | ~~`ISongRequestHandover`~~ | every poll tick (recovery tick). GONE in S-PD-4c2b B2: sends the director `RequestAdded` |
| 3 | `NomNomzBot.Infrastructure/Music/SongRequestQueueReconciler.cs:168` | ~~`ISongRequestHandover`~~ | playback change, when nothing is in flight. GONE in S-PD-4c2b B2: the reconciler no longer starts songs; the director does |
| 4 | `NomNomzBot.Infrastructure/Music/YouTubePlayerReportService.cs:80` | dispatcher | player reported ended or error |
| 5 | `NomNomzBot.Infrastructure/Music/PlayOnceResumeHandler.cs:108` | dispatcher | play-once track ended |
| 6 | `NomNomzBot.Infrastructure/Music/YouTubeMusicProvider.cs:160` | dispatcher | `SkipAsync` |
| - | `NomNomzBot.Infrastructure/Music/MusicService.cs:1192` calls `HandOverAdmittedIfIdleAsync` (defined `:1221`) | ~~private; the only call site~~ | a new request is admitted. GONE in S-PD-4c2b B2: `MusicService` sends the director `RequestAdded` (`MusicService.cs:1247`) |

Count (before B2): 6 caller files, 7 call lines (OverlayHub has two). Section 1 matches. After B2 only the dispatcher callers (rows 1, 4, 5, 6) remain; the `ISongRequestHandover` callers (rows 1b, 2, 3 and the `MusicService` line) are deleted and send director inputs.

### 11.4 (c) Where the music volume lives today

- There is no stored music volume setting. The `audio` widget defaults (`NomNomzBot.Infrastructure/Content/Widgets/FirstPartyWidgetCatalogue.cs:259-267`) hold `showIndicator`, `accentColor`, `enableAudio` only. `WidgetSettingsSchemaProvider.cs` has no "volume" match.
- Spotify: the volume is on the Spotify device. `SetVolumeAsync` sends PUT /me/player/volume (SP:260-279). The level reads back in `TrackInfo.VolumePercent` (IMP:369). The in-widget Web Playback SDK player is created with `volume: 1.0` (`Content/Widgets/Assets/audio.vue:325`).
- YouTube: a page variable `ytVolume`, default 100 (`audio.vue:79`). The `youtube.volume` event sets it (`audio.vue:213-217`); each start applies it (`audio.vue:126`). It is not persisted: a reload resets it to 100. The server sends it from `YouTubePlayerDispatcher.VolumeAsync` (`:171`).
- Routing: `MusicService.SetVolumeAsync` (`MusicService.cs:1377`) picks one provider with `VolumeProviderAsync` (`:1422`: the last engine from the queue store, else the active provider) and sets only that engine.
- Mute memory: `MuteVolumeMemory` keeps the pre-mute level in the cache, key `music:premute:{broadcasterId}`, TTL 24 h (`Music/MuteVolumeMemory.cs`). It is not a setting.
- REST entry: `PUT music/volume` (`NomNomzBot.Api/Controllers/V1/MusicController.cs:525`).
- For spec 9.6: there is nothing to copy from the `audio` widget settings. The music level needs a new stored value. The migration seeds it with 100.

### 11.5 (d) Where the music output widget is picked

1. `YouTubePlayerDispatcher.FindPlayersAsync` (`Music/YouTubePlayerDispatcher.cs:106-120`): asks `presence.GetAudioWidgetId`, then checks the `Widgets` row is enabled for that broadcaster. Returns zero or one widget id. Callers: `YouTubeMusicProvider` (YT:165-168, 180, 198, 498), the dispatcher's own methods (`:198, 212, 227`), `YouTubePlayerReportService.cs:40`.
2. `OverlayPresenceRegistry.GetAudioWidgetId` (`NomNomzBot.Api/Hubs/Overlay/OverlayPresenceRegistry.cs:102-111`): the audio-source connection with the highest join order wins. `GetAudioTarget` (`:92-100`) does the same for the connection id.
3. `OverlayHub.cs:192-197` (join): a widget is the audio source when `WidgetKeyAliases.Canonical(naturalKey) == OverlayPresenceRegistry.AudioSourceNaturalKey`, that is the gallery key `audio`. It does not read `enableAudio`. A new audio source sends the old one `youtube.stop { handoff: true }`.
4. `OverlayHub.cs:366-368` (player state report) and `:476-478` (widget ready): both accept only the current audio target and widget id.
5. `NomNomzBot.Api/Controllers/OverlayHostController.cs:169-170` (`WantsSpotifyPlayback`): the page CSP allows player frames when the gallery key is `audio` OR the widget setting `enableAudio` is true. This is the only server code that reads `enableAudio` (other hits: `FirstPartyWidgetCatalogue.cs:266`, `WidgetSettingsSchemaProvider.cs:194`).
6. `audio.vue:19, 124, 387, 406`: the widget makes YouTube audible and connects the Spotify SDK only when its own `cfg.enableAudio` is true.
7. Bot audio (TTS) goes to the same widget by `WidgetNotifier.SendAudioWidgetEventAsync` (`NomNomzBot.Api/Hubs/WidgetNotifier.cs:114`, used by `WidgetEventNotifierAdapter.cs:43`). Which events take that path: not checked.

For spec 3.1: the `audio` gallery key is the only output key today, for music and for bot audio. The `music_player` key must change sites 1, 3 and 4. Sites 5 and 6 need the new key added.

---

<!-- merged-from: design/spec/music-automation-controls.md | last change 2026-09-30 -->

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

<!-- merged-from: design/spec/music-control-grid.md | last change 2026-10-16 -->

# Interface Specification — Music Control Grid (Stream Deck controls as a streamer-edited grid on the dashboard Music page)

**Status:** Build-ready, with the open decisions in §9 for Stoney.
**Sources read for this spec:** `music-automation-controls.md` §3.1 (the `music_*` action ledger), `streamdeck-plugin.md` §1 (the 23-action manifest), `tools/streamdeck/music/src/actions/*.ts` and `bot.nomnomzbot.streamdeck.music.sdPlugin/manifest.json` (the shipped plugin), `dashboard/src/views/dashboard/music/MusicView.vue` and `components/NowPlayingCard.vue`, `dashboard/src/api/music.ts`, `server/src/NomNomzBot.Api/Controllers/V1/MusicController.cs`, `dashboard/src/components/layout/BoardGrid.vue`, `dashboard/src/realtime/configDomains.ts`.

## Stoney's words (verbatim, 2026-10-16)

> "i like the music pannel to have all the buttons from the streamdeck as a pick and place with all its options like picking a playlist for the add to playlist button. lets add a grid instead of centered buttons and let the user drop in controls where they please."

Arc's reading (not settled, Stoney must confirm): the "panel" is the Now Playing panel of the Music page, where the transport buttons are centered today. The grid replaces that centered row.

---

## 1. Ledger: every Stream Deck music action (23 of 23)

Count check: the manifest declares 23 actions (`manifest.json`, `Actions[]`, counted by script this run). 22 map to a backend `music_*` type. Now Playing reuses `music_play_pause` and adds cover art.

"Options" are the keys the plugin sends in `resolveParams` (read in `src/actions/*.ts`; defaults in brackets). Every key also stores `backgroundColor` (`musicAction.ts`, `backgroundColorOf`); the grid does not need it, so it is dropped (see §9, Q3).

| # | Stream Deck name | Backend `Type` | Options (default) | Live state on the key |
|---|---|---|---|---|
| 1 | Play | `music_play` | none | none |
| 2 | Pause | `music_pause` | none | none |
| 3 | Play/Pause | `music_play_pause` | none | 2 states, elapsed time |
| 4 | Now Playing | `music_play_pause` | none | cover art, marquee |
| 5 | Next Song | `music_next` | none | dim if `canSkipNext` is false |
| 6 | Previous Song | `music_previous` | none | dim if `canSkipPrevious` is false |
| 7 | Set Volume | `music_set_volume` | `volume` 0-100 (50) | title `{volume}%` |
| 8 | Volume Up | `music_volume_up` | `step` (10) | none |
| 9 | Volume Down | `music_volume_down` | `step` (10) | none |
| 10 | Volume Mute/Unmute | `music_volume_mute` | `unmuteVolume` (50) | icon flips at volume 0 |
| 11 | Seek | `music_seek` | `positionSeconds` (0) | dim if `canSeek` is false |
| 12 | Set Shuffle | `music_set_shuffle` | `enabled` bool (true) | dim if `canSetShuffle` is false |
| 13 | Toggle Shuffle | `music_toggle_shuffle` | none | 2 states |
| 14 | Set Repeat Mode | `music_set_repeat` | `mode` off, track, context (off) | dim if `canSetRepeat` is false |
| 15 | Cycle Repeat Mode | `music_cycle_repeat` | none | mode title |
| 16 | Switch Playback Device | `music_transfer_device` | `deviceId` from device picker | none |
| 17 | Save Track | `music_save_track` | none | none |
| 18 | Remove Saved Track | `music_unsave_track` | none | none |
| 19 | Favorite Toggle | `music_toggle_saved` | none | 2 states from `isSaved` |
| 20 | Add to Playlist | `music_add_to_playlist` | `playlistId` from playlist picker | none |
| 21 | Remove from Playlist | `music_remove_from_playlist` | `playlistId` from playlist picker | none |
| 22 | Follow Artist | `music_follow_artist` | none | none |
| 23 | Unfollow Artist | `music_unfollow_artist` | none | none |

Not in the ledger on purpose: `play_track_once` (backend only, no Stream Deck key) and the open "Run pipeline" row (S110, not built).

## 2. Map to the dashboard Music page (N of M, gaps marked)

What the page does today: `MusicView.vue` wires `pause`, `resume` and `skip` only (`usePauseMusic`, `useResumeMusic`, `useSkipMusic` in `api/music.ts`). `NowPlayingCard.vue` already emits `previous`, `seek`, `volume`, `shuffle` and `repeat`, but `MusicView.vue` does not listen to them. `api/music.ts` has no hook for them, for devices, or for playlists (the `use*` list was read this run).

What the server already offers per channel (`MusicController.cs`): `POST pause`, `POST resume`, `POST skip`, `POST previous`, `PUT volume`, `POST seek`, `PATCH shuffle`, `PATCH repeat`, `GET devices`, `POST transfer`, `GET playlists`, `POST play-context`, `GET now-playing`. Gate: `music:queue:moderate` for pause, resume and skip; `music:remote:control` for previous, volume, seek, shuffle, repeat, devices, transfer; `music:library:write` for playlists.

| # | Control | Dashboard control today | API it can use today | Gap |
|---|---|---|---|---|
| 1 | Play | Resume button | `POST music/resume` | none |
| 2 | Pause | Pause button | `POST music/pause` | none |
| 3 | Play/Pause | Pause or Resume (one is shown) | `pause` + `resume` | none |
| 4 | Now Playing | Now Playing card | `GET music/queue` (`nowPlaying`) | none |
| 5 | Next | Skip button | `POST music/skip` | none |
| 6 | Previous | emitted, not wired | `POST music/previous` | UI hook only |
| 7 | Set Volume | slider emits, not wired | `PUT music/volume` | UI hook only |
| 8 | Volume Up | none | `PUT music/volume` (client reads volume, adds step) | UI hook; step logic |
| 9 | Volume Down | none | `PUT music/volume` | UI hook; step logic |
| 10 | Mute/Unmute | none | `PUT music/volume` | needs the remembered pre-mute level (`IMuteVolumeMemory`, server side) |
| 11 | Seek | slider emits, not wired | `POST music/seek` | UI hook only |
| 12 | Set Shuffle | emits, not wired | `PATCH music/shuffle` | UI hook only |
| 13 | Toggle Shuffle | emits `!shuffleState`, not wired | `PATCH music/shuffle` | UI hook only |
| 14 | Set Repeat | none | `PATCH music/repeat` | UI hook only |
| 15 | Cycle Repeat | emits next mode, not wired | `PATCH music/repeat` | UI hook only |
| 16 | Switch Device | none | `GET music/devices`, `POST music/transfer` | UI hook + picker |
| 17 | Save Track | none | none | **server gap** |
| 18 | Remove Saved | none | none | **server gap** |
| 19 | Favorite Toggle | none | none | **server gap** |
| 20 | Add to Playlist | none | `GET music/playlists` lists only | **server gap** (add) |
| 21 | Remove from Playlist | none | `GET music/playlists` lists only | **server gap** (remove) |
| 22 | Follow Artist | none | none | **server gap** |
| 23 | Unfollow Artist | none | none | **server gap** |

Totals: 5 of 23 work from the page today (1, 2, 3, 4, 5). 11 need only a UI hook (6, 7, 8, 9, 11, 12, 13, 14, 15, 16 plus 10 after the mute-level fix). 7 need a new server route (17-23). Row 10 also needs the server mute memory, so the server-gap count for new routes is 7 and the "mute" fix is one extra item (slice S2).

Not checked this run: the exact request bodies of `VolumeDto`, `SeekDto`, `ShuffleDto`, `RepeatDto`, `TransferDto`. S1 reads them from `server/openapi/v1.json` before writing hooks.

## 3. Decisions

| # | Decision |
|---|---|
| G1 | **One run path for every control.** New route `POST /channels/{channelId}/music/controls/run` with body `{ type, options }`. The server runs the same `music_*` `ICommandAction` the Stream Deck runs, with the same checks (capability, premium, scope). The Stream Deck and the dashboard then cannot drift, and the 7 server gaps close in one place without 7 new routes. The 11 existing typed routes stay for the Now Playing card. |
| G2 | **Gate.** The run route uses `music:remote:control` (the existing key the dashboard transport routes use). `music:control:write` (Broadcaster floor, `music-automation-controls.md` D5) stays the key for automation tokens. Open question Q1 in §9. |
| G3 | **The layout is data, stored per channel on the server, one row per channel.** Not a view preference, so it does not use `useLocalStorage`. The edit-mode toggle is transient and not stored. |
| G4 | **Live sync reuses the existing ConfigChanged pipe.** After a save the server publishes `ChannelConfigChangedEvent` with `Domain = "music-control-grid"`, `Action = "updated"` (same call shape as `MusicConfigService.cs:111`). The dashboard adds the domain to `configDomains.ts`, so every open tab refetches. |
| G5 | **Drag and drop uses the dependency already installed:** `sortablejs` ^1.15.7 with `useSortable` from `@vueuse/integrations` ^15 (both in `dashboard/package.json`; `MusicView.vue` already uses `useSortable` for the queue). No hand-rolled drag code. Cells swap through SortableJS's bundled `Swap` plugin (`Sortable.mount(new Swap())`, option `swap: true`). The picker is a second Sortable list with `group: { name: 'music-controls', pull: 'clone', put: false }`. Not checked: the `Swap` plugin export path in the installed 1.15.7 build. S4 checks it first and falls back to `onAdd`/`onUpdate` handlers that write the new cell index. |
| G6 | **Fixed cell grid, not free x/y.** The grid has `columns` (4 to 8, default 6) and `rows` (1 to 4, default 2). A control sits in one cell. This matches the Stream Deck mental model and keeps drag and drop to a cell swap. |
| G7 | **Pickers live in the control's options popover.** Add to Playlist and Remove from Playlist open a playlist select (`GET music/playlists`). Switch Device opens a device select (`GET music/devices`). The saved option holds the id plus a display name snapshot so the cell label survives a deleted playlist. |
| G8 | **Layout is one JSON blob, validated by the server.** Unknown `type` or wrong option shape is rejected with a 400 (no silent drop). |
| G9 | **Default layout.** A channel with no row sees a default grid: Previous, Play/Pause, Next, Toggle Shuffle, Cycle Repeat, Favorite Toggle. This replaces the centered buttons. The default is computed in code and never written until the streamer edits. |
| G10 | **UI rules from the repo apply.** Icon-only buttons are `size="icon"` (36px) with `size-5` icons. One primary action per group (Edit grid is `outline`, Done is the one primary while editing). Concentric radius for a cell inside the card. Load the `sleak` skill before writing the UI. All text through i18n keys (American English). Icons from `~icons/nnz/<name>` (designer icons only); the Stream Deck SVGs in `imgs/actions/` are the reference for which glyph each control gets, not a source to copy. |

## 4. Storage model

New entity `MusicControlLayout` in `NomNomzBot.Domain.Music.Entities` (beside `BlockedTrack`), `ITenantScoped`, soft delete not needed (the row is replaced).

| Column | Type | Notes |
|---|---|---|
| `Id` | `Guid` (`CreateVersion7`) | key |
| `BroadcasterId` | `Guid` | tenant key, **unique index** (one row per channel) |
| `Columns` | `int` | 4-8 |
| `Rows` | `int` | 1-4 |
| `CellsJson` | `string` (JSON, max 16 KB) | array of `{ cell, type, options }` |
| `UpdatedAt` | `DateTimeOffset` | |
| `UpdatedByUserId` | `string?` (max 50) | |

`CellsJson` shape (the server parses it into a typed record; no raw JSON in the API):

```json
[
  { "cell": 0, "type": "music_previous", "options": {} },
  { "cell": 1, "type": "music_play_pause", "options": {} },
  { "cell": 7, "type": "music_add_to_playlist", "options": { "playlistId": "37i9...", "playlistName": "Chill" } }
]
```

Rules: `cell` is in `0 .. columns*rows-1` and unique; `type` is one of the 22 backend types from the ledger (Now Playing is the Now Playing card, not a cell); option keys per type are exactly the ledger "Options" column. Shrinking `columns`/`rows` is refused with a 409 while a control sits outside the new size (the streamer removes or moves it first; nothing is dropped silently).

Migrations (both sets, same slice, per the project rule):
- Postgres: `server/src/NomNomzBot.Infrastructure/Platform/Persistence/Migrations/<timestamp>_AddMusicControlLayout.cs` + Designer + `AppDbContextModelSnapshot.cs`.
- SQLite: `server/src/NomNomzBot.Migrations.Sqlite/` same name + Designer + snapshot.
- EF configuration `MusicControlLayoutConfiguration` in `NomNomzBot.Infrastructure/Music/Persistence/` (beside `BlockedTrackConfiguration`), `DbSet` on `AppDbContext` and `IApplicationDbContext`. Adding a `DbSet` can break test fakes of `IApplicationDbContext`; S3 fixes them in the same commit.
- Check with `scripts/migration-check.ps1`.

## 5. Endpoints

All under `api/v{version}/channels/{channelId}/music`, `[ApiVersion("1.0")]`, `StatusResponseDto<T>`, errors through `Result<T>`.

| Verb | Path | Gate | Body / response |
|---|---|---|---|
| GET | `controls/layout` | `music:remote:control` | `MusicControlLayoutDto { columns, rows, cells[], isDefault }` (default layout when no row) |
| PUT | `controls/layout` | `music:remote:control` | full `MusicControlLayoutDto`; replaces the row; publishes `music-control-grid`; returns the saved layout |
| DELETE | `controls/layout` | `music:remote:control` | deletes the row; the page shows the default again; publishes `music-control-grid` |
| POST | `controls/run` | `music:remote:control` | `{ type, options }` -> runs the `music_*` action through the pipeline-action seam; returns the action result (error codes `CAPABILITY_UNSUPPORTED`, `PREMIUM_REQUIRED`, `MISSING_SCOPE` pass through) |
| GET | `playlists` (exists) | `music:library:write` | picker source; gate differs from the layout gate, so the picker needs Q1 settled |
| GET | `devices` (exists) | `music:remote:control` | picker source |

DTOs live in `NomNomzBot.Application/Music/Dtos/`, service `IMusicControlLayoutService` in `Application/Music/Services/` (typed interface, DI, no MediatR), implementation in `Infrastructure/Music/`. Refresh `server/openapi/v1.json` with `scripts/refresh-openapi` and regenerate `dashboard/src/api/schema.d.ts` in the same slice as the endpoint.

## 6. Dashboard design

Files (all under `dashboard/src/views/dashboard/music/components/`, one responsibility each):

| File | Job |
|---|---|
| `ControlGrid.vue` | CSS grid of `columns x rows` cells. Normal mode: each filled cell is a control button; empty cells are blank. Edit mode: empty cells show a dashed drop target; filled cells show a drag handle and a remove button. Owns the `useSortable` wiring. |
| `ControlCell.vue` | One control button: icon, short label, live state (shuffle on/off, saved heart, repeat mode, dim when a capability flag is false). Runs its control on click. |
| `ControlPicker.vue` | The list of all 22 controls (icon + name), grouped Transport, Volume, Shuffle and repeat, Library, Playlists, Device. Each item is draggable into the grid; a click places it in the first empty cell. |
| `ControlOptions.vue` | Popover opened from a placed control in edit mode. Fields per type from the §1 ledger: volume slider, step, unmute level, seek seconds, shuffle on/off, repeat mode select, playlist select, device select. |
| `controlCatalog.ts` | The 22-entry table `as const satisfies Record<ControlType, ControlSpec>`: icon, i18n key, group, option schema, `isToggleLive`. Single source for picker, options and cell. |
| `useControlLayout.ts` (in `dashboard/src/api/musicControls.ts`) | TanStack Query hooks: `useMusicControlLayout`, `useSaveMusicControlLayout`, `useRunMusicControl`, `useMusicDevices`, `useMusicPlaylists`. Query key joins `configDomains.ts` under `music-control-grid`. |

Placement on the page: the grid sits inside the Now Playing `PanelCard` below the track info, replacing the centered transport row of `NowPlayingCard.vue`. The panel header gets one `outline` button "Edit controls" (and "Done" as the primary while editing). Layout size controls (columns, rows) appear in edit mode only.

Edit flow: Edit -> picker opens as a side list in the panel -> drag a control to a cell (or click it) -> options popover opens at once for types with options (an unset option shows a warning badge on the cell and the cell stays inert until set) -> drag a placed control onto another cell to swap -> remove with the cell's remove button -> Done saves with `PUT controls/layout`. Autosave per change is not used; one Done = one PUT = one event (open Q2).

Live state comes from the existing `GET music/queue` `nowPlaying` data (shuffle, repeat, volume) kept fresh by the existing hub; `isSaved` and the capability flags are not on that DTO today. S2 adds them to the dashboard now-playing DTO from `MusicAutomationProjection` (same projection, no drift) so Favorite Toggle and dimmed cells are truthful. Until S2 lands those two cell kinds show no state (never a guessed one).

## 7. Tests (prove behavior)

- Layout service: save then read returns identical cells; shrinking under a placed control returns 409 and the stored row is unchanged; duplicate `cell` or unknown `type` returns 400; a second channel cannot read or write the first channel's row (tenant isolation).
- Save publishes exactly one `ChannelConfigChangedEvent` with `Domain = "music-control-grid"`.
- Run route: each `type` calls the matching provider member with the options given (provider test double); capability missing returns `CAPABILITY_UNSUPPORTED` and the member is never invoked; no `music:remote:control` returns 403.
- Dashboard: dropping a picker item on cell 7 produces a PUT body with `cell: 7`; swapping two cells swaps their `cell` values; remove deletes the entry; a playlist control with no `playlistId` does not call run; a `music-control-grid` hub event refetches the layout (liveSync test); opening a second mount shows the saved layout.
- Contract: `ApiContractTest`/schema drift check passes after `refresh-openapi`.

## 8. Slices (each one vertical, validated, committed on its own)

| Slice | Delivers | Layers |
|---|---|---|
| S1 | UI hooks for the 11 existing routes (`previous`, `volume`, `seek`, `shuffle`, `repeat`, `devices`, `transfer`, `playlists`) in `api/music.ts`, wired in `MusicView.vue` to the events `NowPlayingCard` already emits. Fixes the dead Now Playing buttons first. | dashboard |
| S2 | Server: `POST controls/run` + dashboard now-playing DTO gains `isSaved` and capability flags; mute memory reachable from the run path. Closes gaps 10 and 17-23. | server + openapi + schema.d.ts |
| S3 | Storage + layout service + `GET/PUT/DELETE controls/layout` + ConfigChanged event + both migration sets + tests. | server |
| S4 | Dashboard: `ControlGrid`, `ControlCell`, `ControlPicker`, `controlCatalog`, `musicControls.ts`, default layout, live sync via `configDomains.ts`, replaces the centered row. View mode only (click runs the control). | dashboard |
| S5 | Dashboard edit mode: drag from picker, swap, remove, resize grid, `ControlOptions` popover with playlist and device pickers. | dashboard |
| S6 | Live check on the box with a throwaway channel row (create, delete in the same run, prove by read), side-by-side screenshot of the Stream Deck key set against the grid, list every difference. | verify |

Order: S1 and S3 can run in parallel (different trees); S2 follows S1; S4 needs S2 and S3; S5 follows S4. Dashboard slices edit the main tree under the Vite dev server, one writer at a time.

## 9. Open decisions for Stoney (one line each; defaults chosen so work can start)

- Q1. Gate for the run and layout routes: default `music:remote:control` (already used by the dashboard transport). The playlist list needs `music:library:write`, which is a different key. Default: the picker route accepts either key.
- Q2. Save on Done (default) or save after every change?
- Q3. Per-control background color like the Stream Deck key (default: no, the design system tokens decide the look).
- Q4. Should the grid also be offered as an overlay or a viewer-facing panel? Default: no, streamer and moderators only.

---

<!-- merged-from: design/spec/media-share.md | last change 2026-10-28 -->

# Interface Specification — Media Share Subsystem (viewer clip/video queue)

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain L — media/economy-adjacent; music-sr owns L.4–L.9); music `music-sr.md` (queue/eligibility/cost patterns — mirrored, not shared); Twitch `twitch-helix.md` (`ITwitchClipsApi` clip metadata); integrations `integrations-oauth.md` / `music-sr.md` (YouTube Data API for video metadata); economy `economy.md` (`ICurrencyAccountService` entry cost); widgets `widgets-overlays.md` (`IWidgetNotifier`, overlay); pipeline `commands-pipelines.md`; roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`/`PaginatedResponse<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **Why.** "Submit a clip to play on stream" (StreamElements media-share, Lumia) is a popular interactive segment and a corpus gap. It is **distinct from music song-requests** (`music-sr.md` queues audio tracks; this queues short **video** clips that play on an overlay). Viewer-submitted video is moderation-sensitive, so the design is **safe-by-default**: pre-play mod approval on, a closed set of embeddable sources (Twitch clips + YouTube), and a hard duration cap.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Safe-by-default approval.** `RequireApproval` defaults **on** — submissions enter `pending` and a mod approves before they can play. A streamer may toggle it off (auto-`approved`) per channel. |
| D2 | **Closed source set.** `SourceType ∈ {twitch_clip, youtube}` only — parsed/validated from the URL; **no arbitrary URLs** (NSFW/embedding risk). Metadata (title, duration, thumbnail) is fetched server-side via `ITwitchClipsApi` (Twitch) / the YouTube Data API (`music-sr.md`'s provider). |
| D3 | **Hard duration cap** (`MaxDurationSeconds`, default 180, tier-scaled per the safety-baseline rule) — over-length submissions are rejected at submit time. |
| D4 | **Optional cost + eligibility** (opt-in): `EntryCost` loyalty points (debited via economy), and `EligibilityJson` (sub-only / min-standing / min-account-age). Free + everyone by default. |
| D5 | **FIFO queue with mod control.** Approved items play in submission order; mods can approve/reject/skip/reorder. The overlay pulls the next approved item and reports playback completion. |
| D6 | **Submission paths:** a built-in `!media <url>` command and a `submit_media` pipeline action (so a channel-point redemption can be "redeem to submit a clip"). |
| D7 | **Schema additions (Domain L):** **L.10 `MediaShareConfig`**, **L.11 `MediaShareRequest`**. |

---

## 1. Entities

Domain L. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`MediaShareConfig`** | **L.10 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` **Unique** (one per channel); `IsEnabled bool`; `RequireApproval bool` (default true, D1); `AllowTwitchClips bool` (default true); `AllowYouTube bool` (default true); `MaxDurationSeconds int` (default 180, D3); `EntryCost long?` (points; null/0 = free); `EligibilityJson text?` **[VC:JSON]**; `MaxQueueLength int` (default 20); `PerUserCooldownSeconds int` (default 60); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. |
| **`MediaShareRequest`** | **L.11 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `RequesterUserId Guid` FK→`Users.Id`; `RequesterTwitchUserId string(50)` **[PII-hash]**; `SourceType string(20)` **[VC:enum]** (`twitch_clip`\|`youtube`); `SourceUrl string(2048)`; `MediaRef string(255)` (clip slug / YouTube id); `Title string(300)?`; `DurationSeconds int`; `ThumbnailUrl string(2048)?`; `Status string(20)` **[VC:enum]** (`pending`\|`approved`\|`rejected`\|`playing`\|`played`\|`skipped`); `QueuePosition int?`; `EntryCostLedgerEntryId long?`; `RequestedAt DateTime`; `DecidedAt DateTime?`; `DecidedByUserId Guid?`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(BroadcasterId, Status, QueuePosition)`. |

---

## 2. Domain events

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`.

```csharp
namespace NomNomzBot.Domain.MediaShare.Events;

public sealed class MediaShareSubmittedEvent : DomainEventBase
{
    public required Guid RequestId { get; init; }
    public required Guid RequesterUserId { get; init; }
    public required string SourceType { get; init; }
    public required bool AutoApproved { get; init; }
}

public sealed class MediaSharePlaybackChangedEvent : DomainEventBase   // → dashboard (MediaSharePlaybackBroadcastHandler pushes `media_share_playback_changed` {requestId, status})
{
    public required Guid RequestId { get; init; }
    public required string Status { get; init; }   // approved | playing | played | skipped
}
```

---

## 3. Service interface

Namespace `NomNomzBot.Application.MediaShare.Services` (DTOs in `NomNomzBot.Application.MediaShare.Dtos`). Returns `Task<Result<T>>`. Impl in `NomNomzBot.Infrastructure/MediaShare/`.

```csharp
public interface IMediaShareService
{
    // Validates the URL → SourceType (D2), fetches metadata (ITwitchClipsApi / YouTube), enforces duration cap (D3),
    // eligibility + per-user cooldown + queue length (D4/D5), debits EntryCost (spend_media) when set; enqueues
    // pending (or approved if RequireApproval off); publishes MediaShareSubmittedEvent. Fails closed with a stable code.
    Task<Result<MediaShareRequestDto>> SubmitAsync(Guid broadcasterId, Guid requesterUserId, SubmitMediaRequest request, CancellationToken ct = default);

    Task<Result<MediaShareRequestDto>> ApproveAsync(Guid broadcasterId, Guid requestId, Guid moderatorUserId, CancellationToken ct = default);  // → approved + appends to play order
    Task<Result<MediaShareRequestDto>> RejectAsync(Guid broadcasterId, Guid requestId, Guid moderatorUserId, CancellationToken ct = default);   // → rejected (refunds EntryCost if charged); returns the updated request
    Task<Result<MediaShareRequestDto>> SkipAsync(Guid broadcasterId, Guid requestId, CancellationToken ct = default);                           // playing/approved → skipped (refunds EntryCost if charged); returns the updated request
    Task<Result<MediaShareRequestDto>> ReorderAsync(Guid broadcasterId, Guid requestId, int newPosition, CancellationToken ct = default);      // approved item → 1-based play position; returns the moved request

    Task<Result<PagedList<MediaShareRequestDto>>> GetQueueAsync(Guid broadcasterId, MediaShareFilter filter, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<MediaShareRequestDto?>> GetNextAsync(Guid broadcasterId, CancellationToken ct = default);          // overlay pulls the next approved item → playing
    Task<Result<MediaShareRequestDto>> MarkPlayedAsync(Guid broadcasterId, Guid requestId, CancellationToken ct = default);   // overlay reports completion → played, advances; returns the updated request

    Task<Result<MediaShareConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<MediaShareConfigDto>> UpdateConfigAsync(Guid broadcasterId, UpdateMediaShareConfigRequest request, CancellationToken ct = default);
}

public sealed record SubmitMediaRequest(string Url);
public sealed record ReorderMediaRequest(int Position);
public sealed record MediaShareRequestDto(Guid Id, Guid RequesterUserId, string RequesterDisplayName, string? RequesterAvatarUrl, string SourceType, string SourceUrl, string MediaRef, string? Title, int DurationSeconds, string? ThumbnailUrl, string Status, int? QueuePosition, DateTime RequestedAt);
public sealed record MediaShareFilter(string? Status);
public sealed record MediaShareConfigDto(bool IsEnabled, bool RequireApproval, bool AllowTwitchClips, bool AllowYouTube, int MaxDurationSeconds, long? EntryCost, int MaxQueueLength, int PerUserCooldownSeconds);
public sealed record UpdateMediaShareConfigRequest(bool IsEnabled, bool RequireApproval, bool AllowTwitchClips, bool AllowYouTube, int MaxDurationSeconds, long? EntryCost, int MaxQueueLength, int PerUserCooldownSeconds);
```

`RequesterDisplayName` / `RequesterAvatarUrl` are joined live from `Users` at read time (never stored on the request row), so the mod queue always shows the current Twitch name and avatar.

URL parsing + metadata sit behind `IMediaSourceResolver.ResolveAsync(url, allowTwitchClips, allowYouTube, ct)` → `Result<ResolvedMedia(SourceType, MediaRef, Title, DurationSeconds, ThumbnailUrl)>` (`MediaSourceResolver`, registered explicitly in `AddInfrastructure`; it is not an `I<X>Service`).

**Economy delta (owner `economy.md`):** `EntryType` gains `SpendMedia` (`spend_media`, entry cost) and `RefundMedia` (`refund_media`, rejected/skipped refund).

---

## 4. Built-in command, pipeline action, overlay

- **Built-in `!media`** (`IBuiltinCommand`, `BuiltinKey="media"`): `!media <url>` → `SubmitAsync` for the caller; replies with queued/needs-approval status. Default min-permission `Everyone` (per-channel overridable); honors eligibility + cooldown.
- **Pipeline action `submit_media`** (`ICommandAction`): config `url` (template) → `SubmitAsync` for the triggering viewer — so a channel-point redemption can require a clip URL and submit it.
- **Overlay:** the first-party **`media_share`** widget is **NOT BUILT** (tracked as S104 in `SHORTCOMINGS-EXECUTION-PLAN.md`); there is no `media_share` entry in the widget catalogue and no `media.play|next|done` widget events. The backend half is complete: the queue is consumed through `GET /media-share/next` (pulls the next approved item, flips it to `playing`) and `POST /media-share/{id}/played` (reports completion, advances the queue), and `MediaSharePlaybackChangedEvent` reaches the dashboard as the `media_share_playback_changed` push. The widget, when built, plays the current approved clip (Twitch clip embed / YouTube iframe), shows the upcoming queue, and drives itself from those two endpoints.

---

## 5. REST surface

Controller `MediaShareController`, `[Route("api/v{version:apiVersion}/media-share")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/queue` | `MediaShareFilter`+`PageRequestDto` | `PaginatedResponse<MediaShareRequestDto>` | management / Moderator · `media:read` |
| GET | `/next` | — | `StatusResponseDto<MediaShareRequestDto>` | management / Moderator · `media:read` |
| POST | `/{id}/approve` | — | `StatusResponseDto<MediaShareRequestDto>` | management / Moderator · `media:moderate` |
| POST | `/{id}/reject` | — | `StatusResponseDto<MediaShareRequestDto>` | management / Moderator · `media:moderate` |
| POST | `/{id}/skip` | — | `StatusResponseDto<MediaShareRequestDto>` | management / Moderator · `media:moderate` |
| POST | `/{id}/reorder` | `ReorderMediaRequest(Position)` (1-based) | `StatusResponseDto<MediaShareRequestDto>` | management / Moderator · `media:moderate` |
| POST | `/{id}/played` | — | `StatusResponseDto<MediaShareRequestDto>` (the overlay reports completion → `played`, the queue advances) | management / Moderator · `media:moderate` |
| GET | `/config` | — | `StatusResponseDto<MediaShareConfigDto>` | management / Moderator · `media:read` |
| PUT | `/config` | `UpdateMediaShareConfigRequest` | `StatusResponseDto<MediaShareConfigDto>` | management / Moderator · `media:write` |

`{id}` is a `Guid` route constraint; the tenant comes from `ICurrentTenantService`. `GET /next` returns the item already `playing` if there is one (it never advances past it), else flips the next approved item (lowest `QueuePosition`, then oldest) to `playing`; an empty queue returns success with null data. Seeded in `ActionDefinitionSeeder`: `media:read`, `media:moderate` **and `media:write`** all default to Moderator (S-MOD-PERMS — the config is reversible bot-internal tooling); a channel may raise any of them per its own floors.

---

## 6. DI & testing

Registered in `NomNomzBot.Infrastructure/DependencyInjection.cs` (there is no `MediaShare/DependencyInjection.cs` and no `AddMediaShare()`): `IMediaShareService` → `MediaShareService` (Scoped, bound by the `I<X>Service` convention scan); `IMediaSourceResolver` → `MediaSourceResolver` (Scoped, explicit); `MediaBuiltin` (`IBuiltinCommand`, Scoped, explicit) and `SubmitMediaAction` (`ICommandAction`, auto-discovered). No repositories: the service uses `IApplicationDbContext`. Metadata via the existing `ITwitchClipsApi` + YouTube Data provider; no new external client.

**Tests (prove behavior):** a valid Twitch-clip URL resolves `SourceType=twitch_clip` + real `DurationSeconds`/`Title` and enqueues `pending` (or `approved` when `RequireApproval` off); an **over-cap** clip is rejected (`DURATION_EXCEEDED`); a **non-allowlisted** URL is rejected (`SOURCE_NOT_ALLOWED`); `EntryCost` is debited on submit and **refunded** on reject/skip (`refund_media`); per-user cooldown + `MaxQueueLength` enforced; `GetNextAsync` returns approved items in FIFO/`QueuePosition` order and flips the item to `playing`, `MarkPlayedAsync` advances; eligibility gate rejects an ineligible viewer.

---

## 7. Decisions (resolved)

Safe-by-default approval (D1); closed source set Twitch-clip + YouTube, server-fetched metadata (D2); hard duration cap, tier-scaled (D3); optional cost + eligibility (D4); FIFO + mod control (D5); `!media` + `submit_media` submission (D6); schema deltas L.10 `MediaShareConfig` + L.11 `MediaShareRequest`, economy `EntryType` `spend_media`/`refund_media` (D7).

---
