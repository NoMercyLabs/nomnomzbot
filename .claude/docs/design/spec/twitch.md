# Spec: Twitch (Helix, EventSub, pronouns)

> Merged on 2026-12-13 from 5 files. Twitch API and EventSub specs, pronoun provider and the EventSub fixture ledger. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/twitch-eventsub.md` (2026-09-30)
- `design/spec/twitch-helix.md` (2026-10-09)
- `design/spec/pronouns.md` (2026-10-29)
- `design/2026-06-16-twitch-rebuild.md` (2026-09-30)
- `design/ledgers/eventsub-fixtures-vs-docs.md` (2026-10-07)

<!-- merged-from: design/spec/twitch-eventsub.md | last change 2026-09-30 -->

# Interface Specification — `twitch-eventsub` subsystem

**Status:** Implementable. Code from this directly.
**Owner area:** EventSub lifecycle (`IHostedService`), transport adapter (WebSocket self-host / conduit+webhook SaaS), subscription registry, notification handlers, reconnect/backfill, idempotent journaling.

**Grounding:** schema `2026-06-16-database-schema.md` (LOCKED) §F.4/F.7/F.8/F.9/O.1/O.1a/O.4/Q.3; rebuild `2026-06-16-twitch-rebuild.md` (EventSub transport split, `IEventSource` seam); stack `2026-06-16-stack-and-dependencies.md` (Twitch decision: hand-rolled, lite=`ClientWebSocket`, SaaS=conduits+webhooks+in-box `HMACSHA256`); decisions `2026-06-16-decisions-resolved.md`.

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (no `.Result`/`.Wait`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>`/`PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; **Newtonsoft.Json** for app JSON (`[VC:JSON]` converters); inbound EventSub frame parsing stays on `System.Text.Json` (`.Strict`, hot path) per the validation decision; surrogate PKs `Guid` via `Guid.CreateVersion7()`; Twitch ids = indexed `string` attribute columns; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **Migration note (load-bearing).** The live `EventSubscription` entity (string PK, `BroadcasterId string(50)`, `[VC:JSON]`-as-`jsonb`) is **superseded** by `EventSubSubscription` (guid PK, `BroadcasterId Guid`, real converters). The existing `TwitchEventSubService` is **rewritten** behind the transport seam below. The legacy `Dictionary<string,string>`/`string[]` `jsonb` mappings in `EventSubscriptionConfiguration.cs` are removed (banned by §1.4 config-review gate). This spec names the new types; do not keep both.

---

## 1. Entities (owned; defined in the LOCKED schema — referenced, not redefined)

All entities are EF Core 10 classes in `NomNomzBot.Domain/Entities/`. Each implements `BaseEntity` (+`SoftDeletableEntity` where `[soft-delete]`) and, when tenant-owned, `ITenantScoped` (widened `BroadcasterId` → `Guid`). Twitch ids are `string` attribute columns; all `[VC:JSON]` columns use hand-rolled `ValueConverter<T,string>` + `ValueComparer` over Newtonsoft.Json (no `jsonb`, no `HasDefaultValueSql`).

| Entity | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| `EventSubSubscription` | §F.7 `[soft-delete]` | tenant | `Id Guid` PK; `BroadcasterId Guid` (FK→Channels); `Provider string(20)` (`twitch`|`kick`|`youtube`|`x`); `EventType string(100)`; `Version string(20)`; `Condition string` `[VC:JSON]` `Dictionary<string,string>`; `Transport string(20)` (`websocket`\|`conduit`\|`webhook`); `TwitchSubscriptionId string(255)?`; `SessionId string(255)?`; `ConduitId string(255)?`; `ShardId string(255)?`; `Status string(20)` (`pending`\|`enabled`\|`failed`\|`revoked`); `Enabled bool`; `Cost int?`; `LastError string(1000)?`; `ExpiresAt timestamp?`. **Unique** `(BroadcasterId, Provider, EventType, Version)`. |
| `EventSubConduit` | §F.8 `[GLOBAL]` | global | `Id Guid` PK; `Provider string(20)`; `ConduitId string(255)` Unique; `ShardCount int`; `Status string(20)` (`active`\|`degraded`\|`reprovisioning`\|`revoked`); `LastReconciledAt timestamp?`. |
| `EventSubConduitShard` | §F.9 `[GLOBAL]` | global | `Id Guid` PK; `ConduitId Guid` (FK→EventSubConduit); `ShardId string(255)`; `Transport string(20)` (`webhook`\|`websocket`); `CallbackUrl string(2048)?`; `SessionId string(255)?`; `Status string(20)` (`enabled`\|`webhook_callback_verification_pending`\|`disabled`); `AssignedAt timestamp?`. **Unique** `(ConduitId, ShardId)`. |
| `EventJournal` | §O.1 `[APPEND-ONLY]` | tenant-nullable | `Id bigint` PK; `EventId Guid` Unique; `BroadcasterId Guid?` (FK→Channels); `StreamPosition bigint` (app-assigned via TenantSequences); `EventType string(150)`; `EventVersion int`; `Source string(30)` (`eventsub`\|`domain`\|`irc`\|`import`); `Payload string` `[VC:JSON]`; `PayloadIsEncrypted bool`; `SubjectKeyId Guid?` (FK→CryptoKey); `CorrelationId Guid?`; `CausationId Guid?`; `ActorUserId Guid?`; `ActorTwitchUserId string(50)?`; `Metadata string` `[VC:JSON]`; `OccurredAt timestamp`; `RecordedAt timestamp`. **Unique** `EventId`, **Unique** `(BroadcasterId, StreamPosition)`. |
| `EventSubjectKey` | §O.1a | tenant-nullable | `Id Guid` PK; `EventId Guid` (FK→EventJournal.EventId); `BroadcasterId Guid?`; `SubjectIdHash string(64)`; `SubjectKeyId Guid` (FK→CryptoKey); `Role string(20)?` (`gifter`\|`recipient`\|`raider`\|`raided`). **Unique** `(EventId, SubjectKeyId)`. |
| `IdempotencyKey` | §O.4 | tenant-nullable | `Id bigint` PK; `Scope string(100)`; `Key string(255)`; `BroadcasterId Guid?`; `ResultHash string(64)?`; `ExpiresAt timestamp`. **Unique** `(Scope, Key, BroadcasterId)`. |
| `TenantSequence` | §Q.3 | tenant | `Id Guid` PK; `BroadcasterId Guid` (FK→Channels); `SequenceName string(50)` (`event_stream_position`); `NextValue bigint`. **Unique** `(BroadcasterId, SequenceName)`. |
| `EventSubInboxMessage` | §10.1 (platform) | global | `Id Guid` PK (UUIDv7); `MessageId string(255)` **Unique** (Twitch `message_id`); `MessageTimestamp DateTime`; `SubscriptionType string(100)`; `SubscriptionVersion string(20)`; `TwitchBroadcasterUserId string(255)`; `EventJson string` (the notification's `event` object, verbatim); `ReceivedAt DateTime` (drain order; index `(ReceivedAt, Id)`). Postgres only; reached only through `IEventSubInbox`. |
| `ChannelEvent` (schema F.4 "`TwitchChannelEventLog`") | §F.4 | tenant | The F.4 read-model is the live **`ChannelEvent`** entity (`Domain/Identity/Entities/ChannelEvent.cs`, `DbSet<ChannelEvent> ChannelEvents`), not a table named `TwitchChannelEventLog`. Written by `TwitchChannelEventLogProjection`: `Id string(50)` PK (= the journal `EventId`, so replay upserts the same row); `ChannelId Guid?` (FK→Channels, tenant); `UserId Guid?` (FK→Users, linked after a rebuild by `ChannelEventActorBackfill`); `Type string(100)` (stable `channel.*` dashboard type); `Data string?` (`jsonb`; carries the actor snapshot `actorTwitchUserId` + display name); `CreatedAt`/`UpdatedAt` from `BaseEntity`. |

**Ownership boundary.** This subsystem **writes** `EventSubSubscription`, `EventSubConduit`, `EventSubConduitShard`, `EventSubInboxMessage`, `IdempotencyKey`. It **appends to** `EventJournal`/`EventSubjectKey` and **allocates** `TenantSequence` **through event-store** — those write paths are owned by event-store (`IEventJournal.AppendAsync` + `ITenantSequenceAllocator`; see event-store.md, canonical journal owner), not directly here. It **does not** own the read models projected *from* `EventJournal` (`Streams` F.1, `TwitchSubscribers` F.2, `TwitchFollowers` F.3, `RewardRedemptions` F.6, the F.4 channel-event log = `ChannelEvent`) — those belong to the projection subsystem. The seam is: this subsystem appends to `EventJournal` (via event-store) and publishes domain events on `IEventBus`; projections consume.

New `IApplicationDbContext` `DbSet`s to add (replacing `DbSet<EventSubscription> EventSubscriptions`):
`DbSet<EventSubSubscription> EventSubSubscriptions`, `DbSet<EventSubConduit> EventSubConduits`, `DbSet<EventSubConduitShard> EventSubConduitShards`, `DbSet<EventJournal> EventJournal`, `DbSet<EventSubjectKey> EventSubjectKeys`, `DbSet<IdempotencyKey> IdempotencyKeys`, `DbSet<TenantSequence> TenantSequences`.

---

## 2. Domain events

All in `NomNomzBot.Domain/Events/`, inheriting the canonical `DomainEventBase` (`NomNomzBot.Domain.Events`; supplies `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt` — authoritative definition in `platform-conventions.md` §2.0). Events **do not redeclare** the inherited members. The existing per-topic domain events (`FollowEvent`, `NewSubscriptionEvent`, `GiftSubscriptionEvent`, `CheerEvent`, `RaidEvent`, `UserBannedEvent`, `UserTimedOutEvent`, `ChannelUpdatedEvent`, `RewardRedeemedEvent`, `ChannelOnlineEvent`, `ChannelOfflineEvent`, `PollBeganEvent`, `PollEndedEvent`, `PredictionBeganEvent`, `PredictionLockedEvent`, `PredictionEndedEvent`, `HypeTrainBeganEvent`, `HypeTrainEndedEvent`, `ChatMessageReceivedEvent`, `ChatMessageDeletedEvent`, `ShoutoutSentEvent`, `RewardCreatedEvent`/`RewardUpdatedEvent`/`RewardRemovedEvent`) are **reused unchanged** — they are the publish targets of the §3.7 translators. They live in their **domain modules** (`Domain/Community/Events/`, `Domain/Rewards/Events/`, `Domain/Stream/Events/`, `Domain/Moderation/Events/`, `Domain/Chat/Events/`, …), not in a single folder — organised by domain, not by provenance. Where a Twitch subscription type has **no** prior domain event (e.g. shared-chat, ad-break, charity, goals, shield-mode, suspicious-user, warnings, unban-requests, automod, VIP/moderator add-remove, custom power-up, automatic-reward redemption), this subsystem **adds** the missing event in its owning module as part of the fan-out. This subsystem also adds the **lifecycle/transport** events below (which the existing service lacks):

> Note: every lifecycle/transport event below is tenant-scoped, so its publisher sets the inherited `Guid BroadcasterId` to the owning channel — none is platform-level and none is left `Guid.Empty`. Each event adds only its own payload fields; the inherited `EventId`/`BroadcasterId`/`OccurredAt` are not redeclared.

```csharp
// EventSub session/transport reached a steady state (welcome received, subs (re)registered).
public sealed record EventSubConnectedEvent : DomainEventBase
{
    public required EventSubTransportKind Transport { get; init; }   // WebSocket | Conduit | Webhook
    public string? SessionId { get; init; }                          // WS session, null for conduit
    public string? ConduitId { get; init; }                          // conduit, null for WS
    public required int ActiveSubscriptionCount { get; init; }
}

// Transport dropped / will reconnect (backoff in progress). Diagnostic + dashboard "degraded" signal.
public sealed record EventSubDisconnectedEvent : DomainEventBase
{
    public required EventSubTransportKind Transport { get; init; }
    public string? SessionId { get; init; }
    public required string Reason { get; init; }                     // close-code / exception summary (scrubbed)
    public required TimeSpan NextRetryIn { get; init; }
}

// Twitch revoked a subscription (auth lost, scope removed, user gone). Drives needs-reauth UI.
public sealed record EventSubRevokedEvent : DomainEventBase
{
    public required string TwitchSubscriptionId { get; init; }
    public required string EventType { get; init; }
    public required string Status { get; init; }                     // authorization_revoked | user_removed | version_removed
}

// A subscription's lifecycle status changed in the registry (pending→enabled→failed).
public sealed record EventSubSubscriptionStatusChangedEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }               // EventSubSubscription.Id (surrogate)
    public required string EventType { get; init; }
    public required string OldStatus { get; init; }
    public required string NewStatus { get; init; }
    public string? Error { get; init; }
}

// One notification was journaled (idempotent append committed). Emitted before fan-out to per-topic events.
public sealed record EventSubNotificationJournaledEvent : DomainEventBase
{
    public required Guid JournalEventId { get; init; }               // EventJournal.EventId
    public required long StreamPosition { get; init; }
    public required string EventType { get; init; }
    public required bool WasDuplicate { get; init; }                 // true = idempotency short-circuit
}
```

`EventSubTransportKind` lives in `NomNomzBot.Domain/Enums/` and is the **canonical wire transport** handle (owned here):
```csharp
public enum EventSubTransportKind { WebSocket, Conduit, Webhook }
```

`EventSubTokenOwnerKind` also lives in `NomNomzBot.Domain/Enums/` (owned here); it names which Twitch token authorizes a given subscription create (`EventSubSubscriptionRequest.UserAccessTokenOwner`, §4.2). Persisted/serialized as the short string token (`[VC:enum]` — `broadcaster`/`bot`/`moderator`), never the int:
```csharp
public enum EventSubTokenOwnerKind { Broadcaster, Bot, Moderator }
```

> **Disambiguation.** `EventSubTransportKind` (3 members, owned here) is the *wire* transport handle/DTO — how a given subscription/session actually talks to Twitch. It is **distinct** from `platform-conventions`' deployment-profile selector `EventSubTransportMode { WebSocket, ConduitWebhook }`, which picks the deployment *profile* (self-host vs SaaS). Do not conflate them: a SaaS profile (`EventSubTransportMode.ConduitWebhook`) drives both `Conduit` and `Webhook` wire kinds.

---

## 3. Service interfaces

All in `NomNomzBot.Application/Contracts/Twitch/` unless noted. `IEventSource` (the cross-platform seam from the rebuild doc) lives in `NomNomzBot.Application/Contracts/Platform/`.

### 3.1 `IEventSource` — cross-platform inbound-event seam (rebuild doc)

```csharp
namespace NomNomzBot.Application.Contracts.Platform;

public interface IEventSource
{
    string Provider { get; }   // "twitch" — the only implementation today

    Task<Result> EnsureSubscribedAsync(Guid broadcasterId, IReadOnlyCollection<string> eventTypes, CancellationToken ct = default);
    Task<Result> UnsubscribeAllAsync(Guid broadcasterId, CancellationToken ct = default);
    EventSourceHealth Health { get; }
}
```
- **One implementation.** `IEventSource` has exactly one implementation: `TwitchEventSubHostedService` (`Provider = "twitch"`, the same singleton behind `ITwitchEventSubService`, `IActiveInstanceGate`, `IEventSubHandoverReadiness` and `IHostedService`). The seam is provider-agnostic, so a second `IEventSource` is an additive implementation, not a seam change — but no `KickEventSource`, `YouTubeEventSource` or `XEventSource` exists.
- **The other platforms ingest without `IEventSource`,** each through its own path, and every path translates raw events into the **same canonical domain events** with `Provider` stamped (Kick subs/gifts/Kicks and YouTube memberships/Super Chats → `NewSubscriptionEvent`/`ResubscriptionEvent`/`GiftSubscriptionEvent`/`CheerEvent`, table in `supporter-events.md` §4.1) — one event response config, one Alert surface, one `domain.action` name per fact (`widget-sdk.md` §2.1):
  - **Kick** — webhooks. `KickWebhookController` (`POST api/v1/webhooks/kick`, anonymous; signature + freshness checked there) calls `IKickWebhookIngest.HandleAsync(eventType, rawBody, messageId)`, which owns tenant resolution, redelivery dedupe and translation (`chat.message.sent` → `ChatMessageReceivedEvent` with `Provider = kick`; follows/subs/gifts/kicks/redemptions → the Twitch twins; livestream events stamp the Kick tenant `Channel`'s `IsLive`/title/category). `KickEventSubscriptionWorker` reconciles the wanted webhook subscription set on each connected streamer's token every 5 minutes.
  - **YouTube** — Live Chat polling. `YouTubeLiveChatPollWorker` polls each connected streamer's live chat(s) (quota-aware: a 2-minute liveness probe while offline; the API-directed `pollingIntervalMillis` with a 5 s floor while live) and `YouTubeLiveChatEventTranslator` publishes the canonical events with `Provider = youtube`.
  - **X Live** — not built; no ingest path exists.
- `EnsureSubscribedAsync` — declaratively reconciles the channel's subscription set to exactly `eventTypes` (creates missing, leaves existing, no-ops duplicates); persists registry rows; returns failure with `ErrorCode` `SCOPE_MISSING`/`SERVICE_UNAVAILABLE` on Twitch rejection.
- `UnsubscribeAllAsync` — revokes every active subscription for the tenant at Twitch and soft-deletes its registry rows (channel offboarding / erasure).
- `Health` — synchronous transport-health snapshot for the dashboard/health endpoint.

`EventSourceHealth` (record in same namespace): `record EventSourceHealth(bool IsConnected, EventSubTransportKind Transport, int ActiveSubscriptions, DateTimeOffset? LastEventAt, DateTimeOffset? LastReconnectAt);`

### 3.2 `ITwitchEventSubService` — registry + lifecycle facade (**replaces** the existing interface)

Implemented by `TwitchEventSubHostedService` (the `IHostedService`); also exposes runtime control. Method bodies delegate to the selected `IEventSubTransport`.

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public interface ITwitchEventSubService : IEventSource
{
    // Subscribe one event type for a tenant; idempotent on (BroadcasterId, EventType, Version).
    // State change: upserts an EventSubSubscription (Status=pending→enabled), calls Twitch via the transport,
    // emits EventSubSubscriptionStatusChangedEvent. Returns the registry row.
    Task<Result<EventSubSubscriptionDto>> SubscribeAsync(Guid broadcasterId, string eventType, CancellationToken ct = default);

    // Revoke one subscription by its surrogate id. State change: DELETE at Twitch + soft-delete registry row;
    // emits EventSubSubscriptionStatusChangedEvent(NewStatus=revoked). NOT_FOUND if unknown.
    Task<Result> UnsubscribeAsync(Guid subscriptionId, CancellationToken ct = default);

    // Read the persisted registry for a tenant (no Twitch call). Paginated.
    Task<Result<PagedList<EventSubSubscriptionDto>>> GetSubscriptionsAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // Reconcile this tenant's registry against Twitch's actual subscription list (drops orphans, re-creates
    // missing, repairs status). Side effect: registry writes + status events. Used after reconnect & by admin.
    Task<Result<EventSubReconcileReportDto>> ReconcileAsync(Guid broadcasterId, CancellationToken ct = default);

    // Force a transport reconnect (admin/diagnostic). Side effect: drops current session, re-runs welcome+resubscribe.
    Task<Result> ReconnectAsync(CancellationToken ct = default);
}
```

### 3.3 `IEventSubTransport` — deployment-profile adapter seam

`NomNomzBot.Application/Contracts/Twitch/`. The hosted service owns lifecycle; the transport owns the wire. Twitch forbids subscriptions from different users on one WebSocket session, so each **token owner** (`EventSubOwnerKeys`: `"bot"`, a broadcaster's tenant Guid string for a broadcaster-scoped topic, or `"conduit-shard"`) gets its own session; `IEventSubTransport` therefore addresses sessions by owner key.

```csharp
public interface IEventSubTransport
{
    EventSubTransportKind Kind { get; }

    // Bring the transport up for the bot owner (EventSubOwnerKeys.Bot): connect WS / return its handle. Idempotent; safe after reconnect.
    // Equivalent to EnsureSessionAsync(EventSubOwnerKeys.Bot).
    Task<Result<EventSubTransportHandle>> StartAsync(CancellationToken ct = default);

    // Ensure a live session for the given token owner (connect + await the welcome if needed) and return its handle. Idempotent.
    // For a conduit a single conduit backs every owner, so it resolves to the same handle.
    Task<Result<EventSubTransportHandle>> EnsureSessionAsync(string ownerKey, CancellationToken ct = default);

    // Create one subscription at Twitch under this transport (session_id for WS, conduit_id for conduit).
    // Returns Twitch's subscription id + cost + status. Failure carries Twitch error body.
    Task<Result<TwitchSubscriptionResult>> CreateSubscriptionAsync(EventSubSubscriptionRequest request, EventSubTransportHandle handle, CancellationToken ct = default);

    // The live session/conduit id currently backing the owner, or null when none is open. Reconcile uses it to tell a live
    // subscription from one stranded on a dead session (per owner).
    string? CurrentSessionId(string ownerKey);

    // Every owner key with a session opened this process. A full reconnect (ITwitchEventSubService.ReconnectAsync) re-opens EVERY owner's session.
    IReadOnlyCollection<string> KnownOwnerKeys { get; }

    // DELETE /eventsub/subscriptions?id=. Idempotent (404 → Success). `ownerBroadcasterId` = the tenant whose token CREATED the subscription
    // (null = bot/app-owned): Twitch scopes a delete to the calling token's own user, so the wrong token would 404 (reported as success) and delete nothing.
    Task<Result> DeleteSubscriptionAsync(string twitchSubscriptionId, Guid? ownerBroadcasterId = null, CancellationToken ct = default);

    // DELETE for a CONDUIT subscription: it belongs to the app, so only the app access token can delete it. Idempotent (404 → Success).
    Task<Result> DeleteConduitSubscriptionAsync(string twitchSubscriptionId, CancellationToken ct = default);

    // List the app/user's current subscriptions at Twitch (paged, follows cursor). For ReconcileAsync.
    Task<Result<IReadOnlyList<TwitchSubscriptionResult>>> ListSubscriptionsAsync(Guid broadcasterId, CancellationToken ct = default);

    // The app's conduit subscriptions for one Twitch user (GET /eventsub/subscriptions?user_id= on the app token — a user token never sees them). Reconcile in conduit mode.
    Task<Result<IReadOnlyList<TwitchSubscriptionResult>>> ListConduitSubscriptionsAsync(string twitchUserId, CancellationToken ct = default);

    // Gracefully tear down (close WS / leave conduit shards). Called on shutdown.
    Task StopAsync(CancellationToken ct = default);
}
```

- **The one implementation is `WebSocketEventSubTransport`** (`Kind = WebSocket`, registered unconditionally as a singleton): `StartAsync`/`EnsureSessionAsync` connect `wss://eventsub.wss.twitch.tv/ws`, await `session_welcome`, and return a handle carrying `SessionId`; its receive loop reads `notification`/`session_reconnect`/`revocation`/`session_keepalive` frames and hands each to the hosted service through `IEventSubNotificationSink` (§3.8), which owns tenant resolution and dispatch. Reconnect/backoff lives here.
- **Conduit mode (§10) rides the same transport.** The conduit's WebSocket shard is one more owner session (`EventSubOwnerKeys.ConduitShard`); `IEventSubConduitShardCoordinator` (§3.8) owns the conduit + shard; subscriptions are created with `transport: { method: "conduit", conduit_id }` on the app token, using a handle whose `Kind = Conduit` and `ConduitId` is set. Notifications still arrive on a WebSocket shard, not a webhook.
- **A `ConduitEventSubTransport`, a webhook transport, `EventSubWebhookController` and `IWebhookSignatureVerifier` are not built.** §3.6 and §5.2 record the designed contract for that webhook path; nothing in `IEventSubTransport` needs to change to add it.

### 3.4 `INotificationDispatcher` — envelope → domain events + journal

`NomNomzBot.Application/Contracts/Twitch/`. The single place a raw EventSub notification is turned into a journaled, deduped, fanned-out event. Called by **both** transports (WS receive loop and webhook controller) so dedupe/journal logic is not duplicated.

```csharp
public interface INotificationDispatcher
{
    // Idempotently journal + fan out one notification.
    // 1. Dedupe on Twitch message-id via IdempotencyKey (Scope="eventsub", Key=messageId). Duplicate → WasDuplicate=true, no side effects.
    // 2. Journal via event-store's IEventJournal.AppendAsync(AppendEventRequest) -> EventRecord (canonical journal owner;
    //    StreamPosition allocated by event-store's ITenantSequenceAllocator under per-tenant lock, same txn). See event-store.md.
    // 3. Map to the matching per-topic DomainEventBase and IEventBus.PublishAsync.
    // 4. Emit EventSubNotificationJournaledEvent.
    // Returns the journaled event id + position (or duplicate signal).
    Task<Result<NotificationDispatchResult>> DispatchAsync(EventSubNotification notification, CancellationToken ct = default);
}
```

`EventSubNotification` (input contract, §4) is the transport-agnostic shape both transports build from their wire frame.

**Two dedupe layers, in order.** (1) The journal append is idempotent on the message-id-derived `EventId`, so an exact redelivery of one wire message returns the existing row and consumes no position. (2) A genuinely new message id is then passed to `IDuplicateNotificationSuppressor.TryClaimAsync(broadcasterId, subscriptionType, rawPayloadJson, now, window = 5 min)` (S-DUPE, §3.8): the same real-world event under **two different message ids** — both colours of a blue/green overlap, or a reconnect where Twitch keeps the dying session alive — claims the same triple twice, and the second claim skips fan-out. The raw row is still journaled and `EventSubNotificationJournaledEvent.WasDuplicate` is `true` for either kind of duplicate.

The dispatcher does **not** hand-roll a per-type `switch` for the typed mapping (step 3). It resolves the matching `IEventSubEventTranslator` from `IEventSubTranslatorRegistry` (§3.7) and lets it publish the concrete domain event(s). The typed publish rides the same `IEventBus`, so the journaling decorator (`JournalingEventBusDecorator`, event-store §7) records the derived `domain`-source row(s) in addition to the dispatcher's explicit raw `eventsub`-source row — **by design**: the raw row is the replay source, the derived rows feed live handlers and projections. The fan-out runs on the **genuinely-new path only** (a redelivery already fanned out on its first delivery); an unknown subscription type with no translator yet is journaled raw and skipped (no event is ever lost). A faulting translator is isolated and logged — one malformed payload never fails the journal append.

### 3.5 Journal append — owned by event-store

The append-only journal write path is **not** owned here. The dispatcher journals via event-store's `IEventJournal.AppendAsync(AppendEventRequest) -> EventRecord` and allocates `StreamPosition` via event-store's `ITenantSequenceAllocator` (per-tenant monotonic insert in the same transaction). See `event-store.md` (canonical journal owner) for the contract, the `AppendEventRequest`/`EventRecord` shapes, and the §1.4/Q.3 sequencing semantics. This subsystem does not define a local journal-writer interface.

### 3.6 `IWebhookSignatureVerifier` — SaaS HMAC verification (in-box crypto)

`NomNomzBot.Application/Contracts/Twitch/`. Used only by the conduit/webhook controller. In-box `HMACSHA256` per the stack decision (no 3rd-party).

```csharp
public interface IWebhookSignatureVerifier
{
    // Verify Twitch-Eventsub-Message-Signature = "sha256=" + HMAC(secret, id + timestamp + rawBody),
    // using CryptographicOperations.FixedTimeEquals. Rejects timestamps older than 10 minutes (replay).
    // Pure function (no I/O); secret supplied by the controller from config/DI.
    bool Verify(string messageId, string messageTimestamp, ReadOnlySpan<byte> rawBody, string signatureHeader, ReadOnlySpan<byte> secret);
}
```

### 3.7 `IEventSubEventTranslator` — typed fan-out (one per subscription type)

`NomNomzBot.Application/Contracts/Twitch/`. The typed half of the dispatcher. **One implementation per Twitch subscription type**, each owning the parse of that type's raw `event` payload into the strongly-typed domain event(s) it represents, and publishing them.

```csharp
public interface IEventSubEventTranslator
{
    string SubscriptionType { get; }   // "channel.follow" — the registry key
    Task TranslateAsync(EventSubNotification notification, CancellationToken ct = default);
}

public interface IEventSubTranslatorRegistry
{
    bool TryGet(string subscriptionType, [NotNullWhen(true)] out IEventSubEventTranslator? translator);
}
```

**Why one-per-type and not a `switch`.** `IEventBus.PublishAsync<TEvent>` binds handlers by the **compile-time** event type (`GetServices<IEventHandler<TEvent>>()`), so a typed event must be published from a call site that knows its concrete type — a generic `DomainEventBase` publish would resolve no handlers. Each translator knows its concrete type at its publish call site, which is exactly the seam that turns a raw envelope into typed delivery **without reflection** on the hot path. New type → new file (auto-discovered, §7); the dispatcher and registry never change. Translators are **pure parse + publish** (deps: `IEventBus` + `TimeProvider` only — no DbContext): they read the already-resolved tenant off the notification and stamp the injected clock. Implementations live in `NomNomzBot.Infrastructure/Platform/Eventing/Translators/` (engine plumbing), grouped one file per category; the domain events they publish live in their domain modules (§2). The abstract `EventSubEventTranslator` base supplies the clock + a typed `PublishAsync<TEvent>` helper; the `EventSubPayload` extension readers parse the raw `JsonElement` null-tolerantly (a missing/omitted field degrades to a default, never throws).

A translator may publish **zero** events (a payload variant that carries no actionable domain event), **one** (the common case), or **several** (e.g. `channel.subscription.message` → a resubscription event; `channel.moderate` → the specific moderation-action event its `action` discriminates). The translator owns that branching internally.

### 3.8 Supporting seams (as built)

All in `NomNomzBot.Application/Contracts/Twitch/` except `IActiveInstanceGate` (`NomNomzBot.Application/Common/Interfaces/`).

```csharp
// Transport → hosted service. The transport parses the frame to primitives; the sink owns tenant resolution (Twitch id → tenant Guid) and dispatch.
public interface IEventSubNotificationSink
{
    Task OnNotificationAsync(string messageId, DateTimeOffset messageTimestamp, string subscriptionType, string subscriptionVersion,
                             string twitchBroadcasterUserId, JsonElement @event, CancellationToken ct);
    Task OnRevocationAsync(string twitchSubscriptionId, string subscriptionType, string status, string twitchBroadcasterUserId, CancellationToken ct);
    // A session reached steady state. Must return promptly (the receive loop stops reading otherwise; Twitch closes a subscription-less session in 10 s).
    // handoffFromSessionId != null: the welcome came on a session_reconnect URL — Twitch migrates the subscriptions itself.
    Task OnSessionWelcomeAsync(string sessionId, string ownerKey, string? handoffFromSessionId, CancellationToken ct);
    // False parks the owner's session (every topic refused until its grant changes) instead of reconnect-looping.
    Task<bool> ShouldReconnectAsync(string ownerKey, CancellationToken ct);
    Task OnSessionDisconnectedAsync(string ownerKey, string? sessionId, string reason, TimeSpan nextRetryIn, CancellationToken ct);   // → EventSubDisconnectedEvent
}

// Per-topic create-time facts, kept in one place so the transport and service stay generic.
public interface IEventSubConditionBuilder
{
    IReadOnlyDictionary<string, string> BuildCondition(string eventType, string twitchBroadcasterUserId, string? botTwitchUserId = null);
    // botTwitchUserId fills the user_id / moderator_user_id slot when a dedicated bot exists; null (single-user self-host) falls back to the broadcaster id.
    string GetVersion(string eventType);     // "2" for channel.follow / channel.update, else "1"
    string GetWireType(string eventType);    // the type Twitch is asked for; channel.raid.out is our key for the SECOND channel.raid subscription (from_broadcaster_user_id)
    bool RequiresBroadcasterToken(string eventType);   // broadcaster-scoped topic → the create rides the broadcaster's user token
}

// Second-layer dedupe (S-DUPE). The journal's Unique(EventId) collapses only an exact redelivery of one message-id; the same real event under TWO message ids
// (both colours of a blue/green overlap, or a reconnect where Twitch keeps the dying session alive ~1 min) needs a semantic claim.
public interface IDuplicateNotificationSuppressor
{
    // true = first claim of (broadcasterId, subscriptionType, rawPayloadJson) inside `window` → fan out; false = already claimed by this OR another process → journal raw, skip fan-out.
    Task<bool> TryClaimAsync(Guid broadcasterId, string subscriptionType, string rawPayloadJson, DateTimeOffset now, TimeSpan window, CancellationToken ct = default);
}

// The shared inbox (§10.1). Registered only on Postgres.
public interface IEventSubInbox
{
    Task<bool> EnqueueAsync(EventSubInboxMessage message, CancellationToken ct = default);   // false when the message id is already waiting (a resend)
    Task<IReadOnlyList<EventSubInboxMessage>> PeekAsync(int max, CancellationToken ct = default);   // oldest first
    Task RemoveAsync(Guid id, CancellationToken ct = default);   // after the notification was dispatched
}

// Which of two overlapping instances is the ACTIVE bot (the chat-ingest lease doubles as the signal). Chat ingest, the music hand-over poller and the
// startup subscription sync ask this instead of assuming they are alone.
public interface IActiveInstanceGate
{
    bool IsActiveInstance { get; }                                          // false while a standby, and again after handing over at shutdown; true for a single-instance host
    Task WaitUntilActiveAsync(CancellationToken ct);
    Task<bool> HasWaitingSuccessorAsync(CancellationToken ct);              // a blue/green handover (true) vs plain restart / crash / manual stop (false)
}

// Whether this instance can take EventSub over from the one a deploy is about to stop. A latch: once true, always true.
public interface IEventSubHandoverReadiness
{
    bool IsReadyForHandover { get; }   // always true unless a standby; a standby is ready once its shard is bound or ShardReadyTimeout (60 s) has passed
}

// The conduit and the one shard this instance holds (§10). Registered only when EventSub:Conduits:Enabled.
public interface IEventSubConduitShardCoordinator
{
    const int ShardCount = 2;                       // one per colour of a blue/green pair
    string? ConduitId { get; }
    string? ClaimedShardId { get; }
    Task<Result<string>> EnsureConduitAsync(CancellationToken ct = default);                 // persisted conduit when Twitch still has it, else a new one; fails `no_token` without an app token
    Task<Result<string>> ClaimShardAsync(string sessionId, CancellationToken ct = default);  // bind a non-enabled shard to the session and confirm it; within 10 s of the welcome
    Task<bool> WaitForSuccessorShardAsync(TimeSpan timeout, CancellationToken ct = default); // true once a shard other than ours is enabled
    void ReleaseClaim();
}

// Reconnect gap backfill (§7).
public interface IEventSubGapBackfillService
{
    Task<Result<int>> BackfillGapAsync(Guid broadcasterId, DateTimeOffset gapStart, DateTimeOffset gapEnd, CancellationToken ct = default);   // count of NEWLY published events
}
```

- `IEventSubHandoverReadiness` backs the `/health/ready` check `eventsub-handover` (`EventSubHandoverReadinessHealthCheck`); `IActiveInstanceGate` is the same hosted-service instance, so "active" and "lease holder" are one fact.
- `IEventSubConduitShardCoordinator` is **not registered** unless `EventSub:Conduits:Enabled` is true (§10 point 1); the hosted service then never enters conduit mode.

---

## 4. DTOs / contracts

`NomNomzBot.Application/DTOs/Twitch/EventSub/`. Records, init-only. App-facing JSON via Newtonsoft.Json; wire-frame parsing (`EventSubNotification` source) via System.Text.Json in the transport.

### 4.1 Transport-agnostic notification (transport → dispatcher)

```csharp
// Normalized envelope both WS and webhook transports produce from their wire frame.
public sealed record EventSubNotification
{
    public required string MessageId { get; init; }                  // Twitch message-id (dedupe key)
    public required DateTimeOffset MessageTimestamp { get; init; }
    public required string SubscriptionType { get; init; }           // "channel.follow", …
    public required string SubscriptionVersion { get; init; }
    public required Guid BroadcasterId { get; init; }                // resolved tenant (FK→Channels.Id)
    public required string TwitchBroadcasterUserId { get; init; }    // raw id from condition/payload
    public required JsonElement Event { get; init; }                 // raw event object (System.Text.Json)
}
```

### 4.2 Subscription request / result (service → transport → Twitch)

```csharp
public sealed record EventSubSubscriptionRequest
{
    public required Guid BroadcasterId { get; init; }
    public required string TwitchBroadcasterUserId { get; init; }
    public required string EventType { get; init; }
    public required string Version { get; init; }
    public required IReadOnlyDictionary<string, string> Condition { get; init; }
    public EventSubTokenOwnerKind? UserAccessTokenOwner { get; init; } // which token authorizes (Broadcaster | Bot | Moderator)
}

public sealed record TwitchSubscriptionResult
{
    public required string TwitchSubscriptionId { get; init; }
    public required string Type { get; init; }
    public required string Version { get; init; }
    public required string Status { get; init; }                     // enabled | webhook_callback_verification_pending | …
    public required int Cost { get; init; }
    public string? SessionId { get; init; }
    public string? ConduitId { get; init; }
}

public sealed record EventSubTransportHandle
{
    public required EventSubTransportKind Kind { get; init; }
    public string? SessionId { get; init; }                          // WS
    public string? ConduitId { get; init; }                          // conduit
}
```

### 4.3 Journal append (dispatcher → event-store)

The journal-append request/result contracts (`AppendEventRequest` → `EventRecord`) are **owned by event-store** — see `event-store.md` (canonical journal owner). The dispatcher builds an `AppendEventRequest` (`Source="eventsub"`, `EventId` = MessageId-derived deterministic guid for idempotency, `Source`/`EventType`/`EventVersion`/`PayloadJson` ids-and-refs only, optional `SubjectKeyId`/`ActorUserId`/`ActorTwitchUserId`/`MetadataJson`, `OccurredAt`) and passes it to `IEventJournal.AppendAsync`. This subsystem does not define a local append-request DTO.

### 4.4 API response DTOs (controller surface)

```csharp
public sealed record EventSubSubscriptionDto(
    Guid Id, string EventType, string Version, string Transport,
    string Status, bool Enabled, int? Cost, string? TwitchSubscriptionId,
    string? LastError, DateTimeOffset? ExpiresAt, DateTimeOffset CreatedAt);

public sealed record EventSubReconcileReportDto(
    int Created, int Revoked, int Repaired, int Unchanged, IReadOnlyList<string> Errors);

public sealed record CreateEventSubSubscriptionRequest(string EventType);   // body for POST

public sealed record EventSubConduitDto(
    Guid Id, string ConduitId, int ShardCount, string Status,
    DateTimeOffset? LastReconciledAt, IReadOnlyList<EventSubConduitShardDto> Shards);

public sealed record EventSubConduitShardDto(
    string ShardId, string Transport, string Status, string? CallbackUrl, DateTimeOffset? AssignedAt);

public sealed record NotificationDispatchResult(Guid EventId, long StreamPosition, bool WasDuplicate);
```

---

## 5. Controller endpoints

Two controllers, both `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, returning `StatusResponseDto<T>`/`PaginatedResponse<T>` via `ResultResponse`.

### 5.1 `EventSubController` — tenant subscription management (management plane)

`[Route("api/v{version:apiVersion}/channels/{channelId}/eventsub")]`, `[Authorize]`, `[Tags("EventSub")]`. The tenant is the route `{channelId}` (a string parsed to `Guid`; `400` when malformed), resolved and authorized per channel by Gate-1/Gate-2. **Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the action-key column before the service call (403 FORBIDDEN when below). The keys are seeded global `ActionDefinitions` (§5.1.1); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Self-host collapses to "owner = full".

#### 5.1.1 Seeded `ActionDefinitions` rows (this subsystem owns these seed entries)

The three action keys the §5.1 gate resolves are **not** defined elsewhere — this subsystem adds them to the `[GLOBAL, seed]` `ActionDefinitions` seed set in the existing `DataSeeder` (the same seed pass that owns Domain-B B.3 rows, per `roles-permissions.md`). All three are channel-management config actions (Plane `management`, danger tier `low`, permit-grantable); `DefaultLevel` ships at `FloorLevel` and mirrors the §5.1 ladder (read ≥ Moderator 10, writes ≥ Editor 30). Without these rows the resolver fails closed and every EventSub management call 403s.

| `ActionKey` | `Plane` | `DefaultLevel` | `FloorLevel` | `FloorTier` | `IsGrantableViaPermit` | `Description` |
|---|---|---|---|---|---|---|
| `eventsub:read` | `management` | 10 (Moderator) | 10 (Moderator) | `low` | `true` | View this channel's EventSub subscription registry. |
| `eventsub:subscribe` | `management` | 30 (Editor) | 30 (Editor) | `low` | `true` | Create EventSub subscriptions and reconcile the registry for this channel. |
| `eventsub:unsubscribe` | `management` | 30 (Editor) | 30 (Editor) | `low` | `true` | Revoke EventSub subscriptions for this channel. |

`Id` is `Guid.CreateVersion7()` at seed time; the seed is idempotent on the `ActionKey` unique index (upsert, no duplicate on re-run). `Plane` uses the `AuthPlane` `[VC:enum]`, `FloorTier` the `DangerTier` `[VC:enum]` (matching B.3). The `POST /channels/{channelId}/eventsub/reconcile` action reuses `eventsub:subscribe` (no separate key — reconcile only ever creates/repairs, never exceeds subscribe's authority).

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/channels/{channelId}/eventsub/subscriptions` | `[FromQuery] PageRequestDto` | `PaginatedResponse<EventSubSubscriptionDto>` | management / Moderator · `eventsub:read` |
| POST | `/channels/{channelId}/eventsub/subscriptions` | `CreateEventSubSubscriptionRequest` | `StatusResponseDto<EventSubSubscriptionDto>` | management / Editor · `eventsub:subscribe` |
| DELETE | `/channels/{channelId}/eventsub/subscriptions/{id:guid}` | — (route `id`) | `StatusResponseDto<object>` | management / Editor · `eventsub:unsubscribe` |
| POST | `/channels/{channelId}/eventsub/reconcile` | — | `StatusResponseDto<EventSubReconcileReportDto>` | management / Editor · `eventsub:subscribe` (reuses subscribe) |

### 5.2 `EventSubWebhookController` — SaaS conduit/webhook ingest (public, signature-gated)

**Not built** — no `EventSubWebhookController` exists; the contract below is the designed shape of the webhook ingest for the SaaS profile. `[Route("api/v{version:apiVersion}/eventsub/webhook")]`, `[AllowAnonymous]`, `[Tags("EventSub")]`. **Registered only in the SaaS DI profile** (conduit transport). Authentication is the HMAC signature, not JWT. Reads the **raw** request body (buffered) for signature verification before deserializing.

| Verb | Route | Request | Response | Auth |
|---|---|---|---|---|
| POST | `/eventsub/webhook` | raw body + `Twitch-Eventsub-*` headers | `200` (notification, text/plain echo of nothing) / `200` text `challenge` (verification) / `403` (bad signature) / `409`→`200` (duplicate, idempotent) | `[AllowAnonymous]`, `IWebhookSignatureVerifier` HMAC + replay window |

Behavior: verify signature (fail-closed `403`); branch on `Twitch-Eventsub-Message-Type`: `webhook_callback_verification` → return `200 text/plain` with the `challenge` value; `notification` → build `EventSubNotification`, call `INotificationDispatcher.DispatchAsync`, return `200`; `revocation` → mark registry row `revoked`, emit `EventSubRevokedEvent`, `200`. Never returns problem-details JSON to Twitch on the notification path (Twitch expects `2xx` text).

---

## 6. Pipeline actions

**None.** This subsystem ingests events; it does not author pipeline actions. EventSub topics fan out to existing per-topic domain events, which the **pipeline/event-response** subsystem consumes as triggers. No `ICommandAction` is added here.

---

## 7. DI registration

`NomNomzBot.Infrastructure/DependencyInjection.cs` (extends the existing block at lines 272–277, removing the old `TwitchEventSubService` singleton wiring). Transport is profile-selected by `platform-conventions`' `EventSubTransportMode` (lite/`self_host_*` = `EventSubTransportMode.WebSocket` → WebSocket wire kind; SaaS = `EventSubTransportMode.ConduitWebhook` → conduit+webhook wire kinds).

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `INotificationDispatcher` | `NotificationDispatcher` | Scoped | Dedupe + fan-out; journals via event-store's `IEventJournal`/`ITenantSequenceAllocator` (see event-store.md, canonical journal owner); resolves scoped `IEventBus` publish + the singleton translator registry. |
| `IEventSubEventTranslator` (many) | `*Translator` per subscription type | Singleton | Auto-discovered via `AddImplementationsOf<IEventSubEventTranslator>` (§3.7); pure parse + publish, stateless. Drop a file → live next boot. |
| `IEventSubTranslatorRegistry` | `EventSubTranslatorRegistry` | Singleton | Indexes the translator set by `SubscriptionType`; throws at construction on a duplicate type (fail fast). |
| `IWebhookSignatureVerifier` | `HmacWebhookSignatureVerifier` | Singleton | **Not built** (webhook path, §5.2). Pure; in-box `HMACSHA256`. |
| `IWebSocketChannelFactory` | `ClientWebSocketChannelFactory` | Singleton | The socket seam under the WS transport (test double point). |
| `IEventSubTransport` | `WebSocketEventSubTransport` | Singleton | Registered **unconditionally** — the only implementation; owns the WS receive loop and, in conduit mode, the shard session (§3.3, §10). A `ConduitEventSubTransport` is not built. |
| `IEventSubConduitShardCoordinator` | `EventSubConduitShardCoordinator` | Singleton | Registered **only when `EventSub:Conduits:Enabled` is true** (§10 point 1). |
| `IEventSubInbox` | `DatabaseEventSubInbox` | Singleton | **Postgres only** — the database two instances can share (§10.1). SQLite dispatches in process. |
| `IDuplicateNotificationSuppressor` | `DuplicateNotificationSuppressor` | Scoped | Second-layer semantic dedupe over the shared `IdempotencyKey` table (`Scope="eventsub-semantic"`, 5-minute window); durable so both blue/green processes see one claim. |
| `IEventSubGapBackfillService` | `EventSubGapBackfillService` | Scoped | Reconnect gap backfill (paragraph below). |
| `IEventSubConditionBuilder` | `EventSubConditionBuilder` | Singleton | Per-topic condition/version/wire-type/token facts. |
| `ITwitchEventSubService` / `IEventSource` / `IEventSubHandoverReadiness` / `IActiveInstanceGate` | `TwitchEventSubHostedService` | Singleton | Same instance for all four interfaces (`AddSingleton<TwitchEventSubHostedService>()` + forwarding registrations). |
| `IHostedService` | → `TwitchEventSubHostedService` | hosted | `AddHostedService(sp => sp.GetRequiredService<TwitchEventSubHostedService>())`. Starts transport, drives reconnect + post-reconnect `ReconcileAsync`/resubscribe, calls scoped services via `IServiceScopeFactory` (singleton→scoped boundary, matching the existing `GetBotTokenAsync` pattern). |

Registration as built (pseudocode):
```csharp
services.AddSingleton<IWebSocketChannelFactory, ClientWebSocketChannelFactory>();
services.AddSingleton<IEventSubTransport, WebSocketEventSubTransport>();          // the only transport, every profile
if (configuration.GetValue<bool>("EventSub:Conduits:Enabled"))                      // opt-in; default off since 2026-09-29
    services.AddSingleton<IEventSubConduitShardCoordinator, EventSubConduitShardCoordinator>();
if (dbProvider == DbProviderKind.Postgres)
    services.AddSingleton<IEventSubInbox, DatabaseEventSubInbox>();                 // the database two instances can share
// IEventJournal / ITenantSequenceAllocator registered by event-store (see event-store.md, canonical journal owner).
services.AddScoped<IDuplicateNotificationSuppressor, DuplicateNotificationSuppressor>();
services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
services.AddScoped<IEventSubGapBackfillService, EventSubGapBackfillService>();
services.AddSingleton<TwitchEventSubHostedService>();
services.AddSingleton<ITwitchEventSubService>(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
services.AddSingleton<IEventSubHandoverReadiness>(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
services.AddSingleton<IEventSource>(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
services.AddSingleton<IActiveInstanceGate>(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
services.AddHostedService(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
services.AddHostedService<BotShutdownAnnouncementService>();   // registered AFTER the host: hosted services stop in reverse order
```

**Reconnect gap backfill.** EventSub never redelivers anything after a disconnect — it resumes live — so a dropped WebSocket session silently loses what happened in between. After a **reconnect** welcome for an owner (never the first welcome, and not a `session_reconnect` handoff, where Twitch migrates the subscriptions itself), the hosted service re-registers that owner's topics and then calls `IEventSubGapBackfillService.BackfillGapAsync(tenant, gapStart, now)` for each of the owner's broadcasters. `gapStart` is that tenant's own last-event watermark; a tenant with no watermark is skipped rather than given a guessed window, and one tenant's failure never blocks the others. Twitch has no generic "everything that happened" API, so the backfill covers only what Twitch lets a client list with a timestamp: **channel point redemptions** (`UNFULFILLED` + `FULFILLED`, manageable custom rewards) and **follows**. Each recovered event is published through the same `IEventBus` path a live translator uses, with a **deterministic `EventId`** derived from the event's own stable identity (redemption id; user id + follow timestamp), oldest first; a candidate already in the journal (`IEventJournal.GetExistingEventIdsAsync`) is skipped **before** publish, so two overlapping backfills never double-fire chat announcements, pipeline triggers or currency awards. A Twitch read failure (missing scope, rate limit) is reported per source and does not abort the other source. It returns the count of newly published events; `0` is a legitimate success. Everything else a gap loses (chat, subs, cheers, raids, …) is not recoverable and stays lost, which is why §10 exists.

EF configurations (`NomNomzBot.Infrastructure/Persistence/Configurations/`): `EventSubSubscriptionConfiguration` (replaces `EventSubscriptionConfiguration`), `EventSubConduitConfiguration`, `EventSubConduitShardConfiguration`, `EventJournalConfiguration`, `EventSubjectKeyConfiguration`, `IdempotencyKeyConfiguration`, `TenantSequenceConfiguration`. All `[VC:JSON]` columns use the hand-rolled Newtonsoft converter convention; **no `HasColumnType("jsonb")`/`HasDefaultValueSql`**.

---

## 8. Dependencies (from the stack doc)

| Dependency | Party | Use here |
|---|---|---|
| `System.Net.WebSockets` (`ClientWebSocket`) | 1st (in-box) | WebSocket transport (lite/self-host). |
| `System.Net.Http` / `IHttpClientFactory` | 1st (in-box) | Helix `POST/DELETE/GET /eventsub/subscriptions`, conduit provisioning. |
| `Microsoft.Extensions.Http.Resilience` | 2nd | Retry/circuit-breaker on the Helix client (shared with the Helix subsystem). |
| `System.Security.Cryptography` (`HMACSHA256`, `CryptographicOperations.FixedTimeEquals`) | 1st (in-box) | Webhook signature verification (SaaS). |
| `System.Text.Json` (`.Strict` on inbound) | 1st (in-box) | EventSub **wire-frame** parse (hot path, untrusted). |
| Newtonsoft.Json | app JSON | `[VC:JSON]` entity columns + app-facing DTO serialization (project convention). |
| `Microsoft.EntityFrameworkCore` (+ Npgsql / EF.Sqlite) | 2nd/3rd | Registry + journal persistence; provider chosen by profile adapter. |
| `Microsoft.Extensions.Hosting` (`IHostedService`, `IServiceScopeFactory`) | 1st | Lifecycle host + singleton→scoped boundary. |
| `Microsoft.Extensions.Logging` (`ILogger`, `[LoggerMessage]`) | 1st | Structured logs (scrub tokens/usernames; `tenant_id` scope). |

Versions live in `server/Directory.Packages.props`. No new 3rd-party dependency. (Conduit mode stays in-box; no `TwitchLib`.)

---

## 9. Decisions (resolved)

1. **`EventId` derivation for idempotency.** `EventId` is a `Guid` derived deterministically from the Twitch `message-id` (UUIDv5, namespace-scoped to `eventsub`, name = `message-id`). The journal `Unique(EventId)` and the `IdempotencyKey(Scope="eventsub", Key=message-id)` therefore agree, and replays are exact (the same wire message always maps to the same journal row).
2. **`channel.chat.message` journaling volume.** Chat messages **are** journaled (`Source="eventsub"`) for replay/projection parity, consistent with `EventJournal.EventType` listing `channel.chat.message`. Chat does not bypass the journal; the journal is the canonical, append-only source the projection and replay paths read.

### 9.1 Chat read/send boundary (relationship to `IChatProvider`)

Chat **read** (ingest) is EventSub `channel.chat.message` on **both** deployment profiles — this subsystem journals and fans it out via `INotificationDispatcher` like any other notification. Kick and YouTube chat ingest through their own paths (Kick webhooks via `IKickWebhookIngest`, YouTube Live Chat polling via `YouTubeLiveChatPollWorker`; §3.1), publishing the same canonical `ChatMessageReceivedEvent` with `Provider` stamped; X Live ingest is not built. There is **no per-channel chat socket on any profile** for ingest. Chat **send** is **not** this subsystem — it is the platform-keyed `IChatProvider` seam behind `ChatPlatformRouter` (`HelixChatProvider` = Helix `POST /helix/chat/messages` for Twitch; `KickChatPlatform` / `YouTubeChatPlatform` beside it; scaling-qos.md §6). This subsystem owns inbound events only; outbound chat is the chat-provider seam's concern.

---

## 10. Zero-downtime handover — conduit WebSocket shards (decided 2026-09-29)

**Problem.** A WebSocket subscription dies with its session. The blue/green deploy stops the old colour, the standby then opens its sessions and re-subscribes: 2–5 s with no subscription, and every event in that window is lost.

**Verified Twitch facts** (live docs, 2026-09-29):

| # | Fact | Source |
|---|------|--------|
| a | "When EventSub sends a notification to a disabled shard, it attempts to resend the notification to another shard. If that second shard is also disabled, EventSub will drop the notification." | [handling-conduit-events](https://dev.twitch.tv/docs/eventsub/handling-conduit-events/) |
| b | "you have 10 seconds from the time you receive the Welcome message to associate it with a shard." An unassigned session is closed. | same |
| c | Notifications are routed "using a hashing mechanism to determine which shard notifications for a particular channel ID will be delivered on". Max 5 enabled conduits per client, 20,000 shards per conduit (Create Conduits body: max 200). | same; [API ref — Create Conduits](https://dev.twitch.tv/docs/api/reference/#create-conduits) |
| d | Update Conduit Shards returns per-shard `errors`; the docs do not promise that reassignment is atomic. The `session_id` "must be from a WebSocket connection established with the same Client ID". | [API ref — Update Conduit Shards](https://dev.twitch.tv/docs/api/reference/#update-conduit-shards) |
| e | "Creating a conduit and associating subscriptions with it requires an app access token." Chat topics on an app token need `user:read:chat` + `user:bot` from the chatting user and `channel:bot` from the broadcaster **or** moderator status. | conduit page; [subscription types](https://dev.twitch.tv/docs/eventsub/eventsub-subscription-types/) |
| f | No cost for subscriptions the user authorized; app `max_total_cost` 10,000. A conduit with no reactivated shard for 72 h is deleted. | [manage-subscriptions](https://dev.twitch.tv/docs/eventsub/manage-subscriptions/); conduit page |

**Rejected.** *Standby parks an unassigned session and the old instance PATCHes its shard over at stop* — fact (b) closes the parked session after 10 s, so the standby would have to re-dial every 10 s and the stop would race that loop. *One conduit shard per instance with more than two shards* — two disabled shards at once lets fact (a) resend to a disabled shard and drop the event.

**Design — one conduit, two WebSocket shards, one shard per running instance.**

1. **Conduit mode is opt-in: `EventSub:Conduits:Enabled` (default off since 2026-09-29).** When it is off, `IEventSubConduitShardCoordinator` is not registered, the hosted service never enters conduit mode, and the per-owner WebSocket sessions (§3.3) carry everything — this is the shipped default. The first conduit deploy (2026-09-29) left the bot deaf for 18 minutes, so the flag stays off until the blue/green takeover is proven against live Twitch. When it is on, conduit mode additionally needs the app access token to be mintable (client id + secret configured); a secret-less self-host fails `no_token` and stays on the per-owner sessions.
2. **Provisioning.** The active or standby instance ensures ONE conduit with `shard_count = 2`, persisted in `EventSubConduits`. On boot it lists the app's conduits (Get Conduits): the persisted id is reused when Twitch still has it (shard count corrected to 2 when it drifted); otherwise a new conduit is created and the row is repointed (BYOC: a different client id never sees the old conduit, so it gets its own). An unpersisted conduit is **never adopted** — another deployment on the same client id (local dev next to the dev server) owns it.
3. **Every running instance holds exactly one shard** through one WebSocket session (owner key `conduit-shard`). On the session welcome it immediately PATCHes the first shard that is not `enabled` onto its session id (inside the 10 s window), then re-reads the shards to confirm the shard now carries its session (a concurrent claimer loses cleanly and its session is re-dialled). This runs for the **standby too** — the standby receives events from the moment it is up.
4. **Subscriptions live on the conduit**, created with the app token (`transport: { method: "conduit", conduit_id }`), only by the lease holder. They outlive every session, so a handover never re-subscribes anything: the successor's startup reconcile adopts rows whose `ConduitId` equals the current conduit without a Twitch call.
5. **Invariant: at most one shard is disabled at any time** (with two shards, fact (a) then resends every notification of the disabled shard to the enabled one). Steady state: one instance, one enabled shard, one disabled shard. Overlap: two enabled shards, events split by channel hash — **receiving is not processing**: see §10.1.
6. **Stop.** The outgoing instance asks `HasWaitingSuccessorAsync`. If a successor waits, it polls Get Conduit Shards (≤ 10 s) until a shard other than its own is `enabled`, and only then closes its sockets and releases the lease. Its shard turns disabled and fact (a) resends that shard's notifications to the successor. No successor → it closes at once (single-instance stop, the chat announcement still fires).
7. **Duplicates.** Each notification goes to one shard; a resend is the same notification. The journal's `Unique(EventId)` (§9 decision 1) makes any repeat a no-op. There is never a second subscription for the same topic, so no second copy of an event exists.
8. **Topics refused on the conduit** (a 403 because the channel lacks `channel:bot`/moderator status, or the single-account self-host lacks `user:bot`) fall back to the per-owner WebSocket session for that topic only — the channel keeps working. That topic keeps the old handover gap until the grant arrives; the missing grant is surfaced through the usual reauth event, never a forced logout.
9. **Crash.** A crashed instance's shard turns disabled. During an overlap the other instance holds the second shard, so nothing is lost. In steady state both shards are disabled until the restarted instance claims one: events in that window are dropped by Twitch — the minimum possible, as no process is listening; the gap backfill (§7) repairs what Helix can report.
10. **Migration from per-owner sessions (first deploy of this version).** The old version still runs its per-owner WebSocket subscriptions. The new instance claims a shard but creates **no** conduit subscriptions while standby (a second subscription for the same topic has a different message id, so dedupe could not catch the double copy). When it takes the lease it deletes each row's old WebSocket subscription with that owner's token and recreates it on the conduit. This first deploy therefore still has the old gap **once**; every later deploy is gap-free.
11. **Readiness.** Only a **standby** — an instance that lost the chat-ingest lease to a live holder, which keeps serving behind the proxy — fails `/health/ready` (check `eventsub-handover`) until its shard is bound, so the deploy never stops the old instance while nobody else receives. A lone instance (fresh boot, crash-restart, single-instance self-host, Twitch down at boot) is the only upstream and reports ready at once whatever its shard is doing — holding it back would 503 the whole port (background integrations never gate readiness). It is a latch (once ready, always ready — a later shard reconnect never drops a live instance from the proxy pool) with a **60 s** bound: the deploy polls for up to 300 s, and past 60 s the outgoing instance's own bounded successor wait (point 6) still protects the handover.
12. **One gate for every subscription mutation.** Opening an owner session, creating and deleting subscriptions (re-auth recovery, onboarding seed, reconcile, scope handlers, dashboard resubscribe, `BotLifecycleService` sync, the stale-session cleanup on a welcome) all run through `TwitchEventSubHostedService`, which refuses them unless this instance is the decided lease holder. The gate is **closed until StartAsync has decided** — on 2026-09-29 a token-refresh recovery ran on the incoming colour before that decision and deleted 28 of the live colour's subscriptions. During an overlap a dashboard change that lands on the standby answers `SERVICE_UNAVAILABLE`; the live instance's reconcile is the source of truth.
13. **Reconcile** lists the app's conduit subscriptions per channel (`GET /eventsub/subscriptions?user_id=` on the app token — a user token never sees them). A conduit row Twitch no longer lists is re-created; one on a replaced conduit is deleted and re-created. If that listing fails, reconcile degrades to the user-token set and conduit rows are adopted as before.

### 10.1 One processor at a time — the shared inbox

**Problem.** During the overlap Twitch delivers half the channels to the standby's shard. Much of the bot's state is per instance and single-writer by design (the song-request `FairQueue` and its persisted queue, command cooldowns, timer line counters, lurk state, `ChannelRegistry` caches, the music hand-over). If the standby processed its half, two writers would clobber that state (e.g. a `!sr` lands in the standby's queue, then each instance overwrites the other's persisted queue).

**Decision.** The receiver is not the processor. Every shard receiver writes the raw notification to a durable inbox table, `EventSubInboxMessages` (`MessageId` unique, drained in `ReceivedAt, Id` order); **only the chat-ingest lease holder drains it** and dispatches through `INotificationDispatcher`, deleting each row after its dispatch. The journal's `Unique(EventId)` stays the second guard (a crash between dispatch and delete re-dispatches into a journal no-op).

- **Postgres only.** The inbox is registered on the same axis as the advisory-lock guard: the database two instances can share. It lives in the database that already holds the lease and the journal, so the queue, its single consumer and the dedupe answer to one source of truth. On SQLite only one instance can exist, so notifications are dispatched in process as they arrive.
- **Why not Redis Streams.** Redis is selected separately from the database (the cache provider and its connection string are their own setting), so the two-instance axis is Postgres, not Redis; and it would split the truth: the lease in Postgres, the queue position in Redis, with no atomic link between "who holds the lease" and "who acked what".
- **Why not "standby buffers locally".** The standby's half of the channels would wait the whole overlap (readiness poll + drain, tens of seconds — `!sr` and commands visibly stall), ordering against the active instance's events is lost, and a standby that dies during the overlap loses its buffer. The shared inbox has none of these: the active instance processes the standby's events within one poll (250 ms).
- **Latency.** The active instance's own notifications wake its drain at once; the standby's arrive through the table and are picked up within 250 ms.

**Takeover order (never both, never neither):**

1. Old: `_handedOver = true` → stops draining; the notification in hand finishes, everything still waiting stays in the inbox.
2. Old: waits for the successor's shard to be enabled (point 6), closes its sockets; notifications that reach it until the close still go into the inbox.
3. Old: releases the lease.
4. New: takes the lease (standby poll, ≤ 2 s), starts draining from the oldest waiting row — including everything the old instance left.

Between steps 1 and 4 notifications are stored, not processed: nothing is lost, and the delay is bounded by the successor wait plus one standby poll.

---

<!-- merged-from: design/spec/twitch-helix.md | last change 2026-10-09 -->

# Interface Specification — `twitch-helix` subsystem

**Status:** As-built reference (checked 2026-09-30). The 26 façade sub-clients, the operator methods, the conduits sub-client, the scope bookkeeping and the diagnostics routes below are in the tree. Parts that are not built are marked **unbuilt**.
**Subsystem area:** Helix API client (`IHttpClientFactory` + resilience), channel info, followers, subs, bans, scopes, rate-limit handling.
**Source of truth:** locked DB schema `2026-06-16-database-schema.md`, design `2026-06-16-twitch-rebuild.md`, stack `2026-06-16-stack-and-dependencies.md`, decisions `2026-06-16-decisions-resolved.md`.

**Binding conventions** (apply throughout, stated once): namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (never `.Result`/`.Wait`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; **Newtonsoft.Json** for app JSON / `[VC:JSON]` columns; surrogate PKs `guid` via `Guid.CreateVersion7()`; Twitch ids are indexed attribute columns; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **Scope boundary.** This subsystem is the **Helix request/response client and its supporting concerns**: HTTP pipeline, per-token adaptive rate limiting, scope pre-checks, typed error mapping, and the read/write Helix calls for channel info / followers / subs / bans / moderators / VIPs / rewards / categories. **Out of scope** (owned by sibling subsystems, referenced but not (re)defined here): EventSub transport (`ITwitchEventSubService`), OAuth token issuance/refresh/vault (`ITwitchAuthService`, `IntegrationTokens`, `CryptoKey`), IRC retirement, pipeline action wiring. This spec **replaced** the legacy `ITwitchApiService`/`TwitchApiService` pair — retired entirely, no shim (§3, §8); the built surface is `ITwitchHelixClient` (`server/src/NomNomzBot.Application/Contracts/Twitch/ITwitchHelixClient.cs`) + the granular sub-clients — migrating `Task<bool>`/`Task<T?>` returns to `Task<Result<T>>` and the inline header-poll rate limiting to a dedicated handler.

---

## 1. Entities

This subsystem **reads from and writes to** locked-schema tables; it **owns none exclusively** (Helix is a projection/mutation layer over Twitch state mirrored into these tables by EventSub + sync jobs). The sub-clients are pure Helix I/O and write nothing themselves; the scope-gap bookkeeping rows are written by handlers that react to the events in §2 (see §3.6). All field definitions are authoritative in `2026-06-16-database-schema.md`; referenced here by name + the fields this subsystem touches.

| Table | Schema ref | Role for this subsystem | Key fields touched |
|---|---|---|---|
| `Channels` | A.2 | Read tenant root; resolve `TwitchChannelId` ↔ `BroadcasterId (Guid)`; write `GameId`, `GameName`, `Title`, `Tags`, `Language`, `IsLive` on channel-info sync | `Id (guid PK)`, `TwitchChannelId (string50)`, `Title`, `GameId`, `GameName`, `Tags ([VC:JSON] List<string>)`, `Language`, `IsLive (bool)` |
| `Streams` | F.1 | Read `IsLive`/current session for stream-info calls; written by EventSub (not here) | `Id`, `BroadcasterId`, `TwitchStreamId`, `Title`, `GameId`, `GameName`, `ViewerCountPeak`, `StartedAt`, `EndedAt` |
| `TwitchSubscribers` | F.2 | Defined in the locked schema but **not built** — no subscriber mirror table/DbSet exists in code; sub lists/counts are served live from `GET /subscriptions` by consumers (the sub-clients are pure Helix I/O) | — |
| `TwitchFollowers` | F.3 | Defined in the locked schema but **not built** — no follower mirror table/DbSet exists in code; follower lists/counts are served live from `GET /channels/followers` by consumers | — |
| `Rewards` | F.5 | Read/mirror channel-point rewards from Helix `GET /channel_points/custom_rewards` | `Id`, `BroadcasterId`, `TwitchRewardId`, `Title`, `Cost`, `IsEnabled`, `IsPaused` |
| `IntegrationConnections` | E.1 | **Read** granted `Scopes ([VC:JSON])`, `Status`, `ProviderAccountId` for scope pre-check; **write** `LastErrorAt`, `LastRefreshedAt`, `ConsecutiveFailureCount`, `Status` on Helix call outcomes | `Id`, `BroadcasterId (guid, Null=global)`, `Provider (=twitch)`, `ProviderAccountId`, `Status`, `Scopes ([VC:JSON] List<string>)`, `LastRefreshedAt`, `LastErrorAt`, `ConsecutiveFailureCount` |
| `IntegrationTokens` | E.2 | **Read-only** — decrypted access token obtained via `ITwitchAuthService` (this subsystem never reads `CipherText` directly) | (via auth service) |
| `ChannelMissingScope` | (identity-auth §3.4a) | **Write** (by `MissingScopeRecordingHandler`, not by a sub-client) — one row per `(BroadcasterId, Scope)` the first time a Helix call short-circuits or fails with `missing_scope`; feeds the dashboard banner and the one-time chat notice | `BroadcasterId`, `Scope`, `Feature`, `DetectedAt`, `ChatNotifiedAt` |

> **No table is owned by the sub-clients.** Rate-limit buckets are **in-memory** and per token (`TwitchRateLimiter`, per-process — not persisted; single-node). **Design intent, unbuilt:** on SaaS, `ITwitchRateLimiter` delegates to the distributed `IRateLimiter` (`scaling-qos.md` §4.2) — a global `helix:app` bucket (720/60s) plus a per-channel `helix:ch:{id}` fair sub-budget. There is no `IdempotencyKey` guard on Helix mutations: a retry of a ban/timeout/shoutout is left to Twitch's own semantics. Granted-scope state is read from `IntegrationConnections.Scopes`, never duplicated.

---

## 2. Domain events

Emitted on the in-process `IEventBus` (`NomNomzBot.Domain.Interfaces.IEventBus`). All inherit the canonical `DomainEventBase` (`platform-conventions.md` §2.0 — provides `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`; events do **not** redeclare these). The three types live in `NomNomzBot.Domain.Twitch.Events`, as `sealed class` types with `required … { get; init; }` members (the field set below is exact; the code block shows the shape as a record). The publisher sets the inherited `BroadcasterId` to the owning channel — `Guid.Empty` for app/bot-token, non-tenant events (rate-limit / circuit-breaker). Twitch ids ride alongside as strings; no PII free-text beyond display-name snapshots already permitted by schema.

```csharp
namespace NomNomzBot.Domain.Twitch.Events;

/// Raised when a Helix call returns 401 and the single refresh-and-retry also fails,
/// or when a required scope is absent. Published by TwitchTokenResolver.HasScopeAsync on every failed scope
/// pre-check and consumed by MissingScopeRecordingHandler (§3.6).
public sealed record TwitchHelixReauthRequiredEvent(
    string Provider,            // "twitch"
    string ServiceName,         // "twitch" | "twitch_bot"
    string Reason,              // "unauthorized" | "missing_scope" | "token_revoked"
    string? MissingScope        // e.g. "channel:read:subscriptions"; null unless Reason="missing_scope" (also set with Reason="no_token" when the connection lookup itself fails)
) : DomainEventBase;

/// Raised when the adaptive limiter or a 429 forces a Helix call to be throttled/queued.
/// Consumed by observability + UI "rate limited" surfacing. Not persisted.
// App/bot-token (non-tenant) calls publish with the inherited BroadcasterId = Guid.Empty.
public sealed record TwitchHelixRateLimitedEvent(
    string TokenBucketKey,      // hashed token-bucket identity (never the raw token)
    int RemainingBeforeThrottle,
    DateTimeOffset ResetsAt,
    bool WasHardLimited         // true if a real 429 was received (vs proactive throttle)
) : DomainEventBase;

/// Raised when the circuit breaker opens for the Helix client after sustained failures.
// Platform-level (not tenant-scoped): published with the inherited BroadcasterId = Guid.Empty.
public sealed record TwitchHelixCircuitOpenedEvent(
    string ClientName,          // "twitch-helix"
    DateTimeOffset OpenedAt,
    TimeSpan BreakDuration
) : DomainEventBase;
```

> `TwitchSubscriber*` / `TwitchFollower*` add/remove events are **owned by the EventSub subsystem** (driven by `channel.subscribe` / `channel.follow`), not emitted here. This subsystem's sub/follower calls are **pure reads served straight from Twitch** — the sub-clients write no local rows (no subscriber/follower mirror table exists in the shipped code) and emit no per-row events.

---

## 3. Service interface(s)

All in `NomNomzBot.Application.Contracts.Twitch`. `ITwitchHelixClient` is the top-level façade exposing the **category sub-clients** by name (§3.1; the built surface is the 26 granular clients, not four coarse buckets; a 27th, `ITwitchEventSubConduitsApi`, is registered beside them but is not on the façade — §3.4b). The legacy `ITwitchApiService` has been **retired entirely** — there is no compatibility shim. Every caller (`DashboardController`, `StreamController`, `CommunityController`, `ChannelsController`, `ModerationService`, `RewardService`, the pipeline actions, the event handlers, `HelixChatProvider`) now targets the sub-clients directly (no-backwards-compat: the codebase has no external consumers yet, so the interface was deleted rather than shimmed). Every method returns `Task<Result<T>>` (or `Task<Result>` for void mutations). `Result.Failure` carries `ErrorCode` ∈ `{ "no_token", "missing_scope", "unauthorized", "rate_limited", "not_found", "conflict", "twitch_error", "transport" }` (the closed `TwitchErrorCodes` set).

### 3.1 `ITwitchHelixClient` — top-level façade

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public interface ITwitchHelixClient
{
    ITwitchChannelsApi Channels { get; }
    ITwitchUsersApi Users { get; }
    ITwitchSearchApi Search { get; }
    ITwitchStreamsApi Streams { get; }
    ITwitchSubscriptionsApi Subscriptions { get; }
    ITwitchChannelPointsApi ChannelPoints { get; }
    ITwitchModerationApi Moderation { get; }
    ITwitchModeratorsApi Moderators { get; }
    ITwitchPollsApi Polls { get; }
    ITwitchPredictionsApi Predictions { get; }
    ITwitchRaidsApi Raids { get; }
    ITwitchChatApi Chat { get; }
    ITwitchChatAssetsApi ChatAssets { get; }
    ITwitchBitsApi Bits { get; }
    ITwitchClipsApi Clips { get; }
    ITwitchVideosApi Videos { get; }
    ITwitchScheduleApi Schedule { get; }
    ITwitchAdsApi Ads { get; }
    ITwitchCharityApi Charity { get; }
    ITwitchGoalsApi Goals { get; }
    ITwitchHypeTrainApi HypeTrain { get; }
    ITwitchTeamsApi Teams { get; }
    ITwitchGamesApi Games { get; }
    ITwitchContentClassificationApi ContentClassification { get; }
    ITwitchWhispersApi Whispers { get; }
    ITwitchGuestStarApi GuestStar { get; }
}
```
*Behavior:* pure accessor; exposes the domain sub-clients for IntelliSense discovery. Holds no state; each sub-client shares the same `HttpClient("twitch-helix")`, rate limiter, identity resolver, and token resolver.

> **Surface grouping (implemented):** the built surface is **26 granular per-category sub-clients** (one per Helix theme — the full channel-admin endpoint coverage), not the four coarse buckets (`Channels`/`Moderation`/`Subscriptions`/`LiveOps`) the early draft sketched. §3.2–§3.4a below remain accurate as the **behavioral catalogue** of the endpoints (scopes, state changes, events), organised by theme; the façade simply exposes each category sub-client by name. The deliberate `ITwitchLiveOpsApi` "live-ops writes" bucket (§3.4a) was split into its constituent category clients (`Polls`/`Predictions`/`Raids`/`Ads`/`Schedule`/`Clips`/…) so each stays a single-responsibility Helix I/O wrapper (deps: transport + identity + token only).

### 3.2 `ITwitchChannelsApi` — channel info, editors, follow relationships, channel updates

Method order below mirrors the interface files exactly (names, parameter order, defaults).

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public interface ITwitchChannelsApi
{
    Task<Result<TwitchChannelInformation>> GetChannelInformationAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> ModifyChannelInformationAsync(Guid broadcasterId, ModifyChannelInformationRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchChannelEditor>>> GetChannelEditorsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchFollowedChannel>>> GetFollowedChannelsAsync(Guid broadcasterId, string? filterTwitchBroadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchChannelFollower>>> GetChannelFollowersAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<int>> GetChannelFollowerCountAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

| Method | Behavior (state change / events / side effects) |
|---|---|
| `GetChannelInformationAsync` | Read-only `GET /channels` (app token first, user-token fallback; no scope). Pure Helix I/O — the sub-client holds no DB/event-bus dependency, writes nothing and emits nothing; mirroring is a consumer-service responsibility (`ChannelInfoSeedOnOnboardingHandler` seeds `Channels.Title/GameName/Language` on `ChannelOnboardedEvent`; `DashboardController`/`StreamController` read it live for display). Resolves `Guid broadcasterId`→`TwitchChannelId` first; `not_found` if channel unknown locally. |
| `ModifyChannelInformationAsync` | `PATCH /channels` (title/game/language/delay/tags/content-classification-labels/branded — all fields optional, only the set ones are sent). Pure Helix I/O — pre-checks `channel:manage:broadcast`, pushes the patch, writes nothing locally, emits nothing, and carries no idempotency guard. Consumers own the local mirror: `StreamController` updates the in-memory `ChannelContext` (`CurrentTitle`/`CurrentGame`) on success; persisted `Channels.Title/GameName` reconcile via `StreamStatusPollingService.ApplyStreamState` while live. |
| `GetChannelEditorsAsync` | Read-only `GET /channels/editors` — users with editor access. Requires `channel:read:editors`. Pure Helix I/O; no state change. |
| `GetFollowedChannelsAsync` | Read-only paged `GET /channels/followed` — channels the tenant follows, newest first; `filterTwitchBroadcasterId` (raw Twitch id) narrows to one target channel to check a specific follow. Requires `user:read:follows`. Pure Helix I/O. |
| `GetChannelFollowersAsync` | Read-only paged `GET /channels/followers`. Returns one page + cursor + total. Pure Helix I/O — writes nothing (no follower table exists and no shipped consumer mirrors follower rows today; `CommunityController`'s followers tab serves this page straight from Twitch, joining `Users`/`ChatMessages` in memory). Requires `moderator:read:followers`. |
| `GetChannelFollowerCountAsync` | Read-only `GET /channels/followers?first=1`; returns `total`. Requires `moderator:read:followers` (pre-checked). No state change. |

### 3.2a `ITwitchUsersApi` — user lookups, profile description, block list, extensions

```csharp
public interface ITwitchUsersApi
{
    Task<Result<IReadOnlyList<TwitchUser>>> GetUsersByIdsAsync(IReadOnlyList<string> twitchUserIds, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchUser>>> GetUsersByLoginsAsync(IReadOnlyList<string> logins, CancellationToken ct = default);
    Task<Result<TwitchUser>> UpdateDescriptionAsync(Guid broadcasterId, string description, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchBlockedUser>>> GetBlockListAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result> BlockUserAsync(Guid broadcasterId, string targetTwitchUserId, string? sourceContext = null, string? reason = null, CancellationToken ct = default);
    Task<Result> UnblockUserAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchInstalledExtension>>> GetInstalledExtensionsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchActiveExtensions>> GetActiveExtensionsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchActiveExtensions>> UpdateActiveExtensionsAsync(Guid broadcasterId, UpdateUserExtensionsRequest request, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `GetUsersByIdsAsync` / `GetUsersByLoginsAsync` | Read-only `GET /users` (batch `id=`/`login=` params → `IReadOnlyList<TwitchUser>`). App token; no scope; email never requested. Unknown ids simply come back absent from the list (empty list = success, not `not_found`). |
| `UpdateDescriptionAsync` | `PUT /users?description=` — sets the tenant's own profile description; returns the updated user. Requires `user:edit`. |
| `GetBlockListAsync` | Read paged `GET /users/blocks`. Requires `user:read:blocked_users`. |
| `BlockUserAsync` / `UnblockUserAsync` | `PUT` / `DELETE /users/blocks`; block takes optional `source_context` (`chat`/`whisper`) and `reason` (`harassment`/`spam`/`other`). Status-only. Requires `user:manage:blocked_users`. |
| `GetInstalledExtensionsAsync` | Read — every installed extension (active + inactive). Requires `user:read:broadcast` or `user:edit:broadcast` (Twitch only includes inactive ones with the latter). |
| `GetActiveExtensionsAsync` | Read — activated extensions per slot type. App token with an explicit `user_id`; no scope. |
| `UpdateActiveExtensionsAsync` | `PUT /users/extensions` — activates/deactivates/moves via the `data`-wrapped slot maps; returns the post-update state. Requires `user:edit:broadcast`. |

### 3.2b `ITwitchSearchApi` — category & channel discovery

```csharp
public interface ITwitchSearchApi
{
    Task<Result<TwitchPage<TwitchSearchCategory>>> SearchCategoriesAsync(string query, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchSearchChannel>>> SearchChannelsAsync(string query, bool? liveOnly, TwitchPageRequest page, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `SearchCategoriesAsync` | Read paged `GET /search/categories`. App token; no scope; keyed on the query string, no tenant. |
| `SearchChannelsAsync` | Read paged `GET /search/channels` — channels that streamed within the past 6 months; `liveOnly` filters to currently-live. App token; no scope. |

### 3.2c `ITwitchStreamsApi` — live streams, stream key, followed streams, markers

```csharp
public interface ITwitchStreamsApi
{
    Task<Result<TwitchPage<TwitchStream>>> GetStreamsAsync(TwitchStreamsFilter filter, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchStream>> GetStreamAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<string>> GetStreamKeyAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchStream>>> GetFollowedStreamsAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchStreamMarker>> CreateStreamMarkerAsync(Guid broadcasterId, string? description = null, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchStreamMarkerGroup>>> GetStreamMarkersAsync(Guid broadcasterId, string? videoId, TwitchPageRequest page, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `GetStreamsAsync` | Read paged `GET /streams` with repeated `user_id`/`user_login`/`game_id`/`language` + `type` filters (`TwitchStreamsFilter`). App token; no scope; subject-agnostic public read. |
| `GetStreamAsync` | Read-only `GET /streams?user_id=`. Twitch lists a stream in `data[]` **only while live** — an empty `data[]` surfaces as a `Result` **failure** with `TwitchErrorCodes.NotFound` (`not_found`), which callers read as "offline" (`IsSuccess` = live). The sub-client itself writes nothing (pure Helix I/O); `StreamStatusPollingService.ApplyStreamState` maps `IsSuccess`/`IsFailure` onto `Channels.IsLive` (+ Title/GameName freshness). `Streams` lifecycle rows stay EventSub-owned. |
| `GetStreamKeyAsync` | Read `GET /streams/key` — the channel's RTMP stream key string. Requires `channel:read:stream_key`. |
| `GetFollowedStreamsAsync` | Read paged `GET /streams/followed` — the live streams the tenant follows. Requires `user:read:follows`. |
| `CreateStreamMarkerAsync` | `POST /streams/markers` — marks the current live position, optional description; returns the created marker. Requires `channel:manage:broadcast`. |
| `GetStreamMarkersAsync` | Read paged `GET /streams/markers` — markers from the most recent stream, or a specific VOD via `videoId`. The response nests `user → videos[] → markers[]`, so each page item is a `TwitchStreamMarkerGroup`. Requires `user:read:broadcast`. |

### 3.3 `ITwitchModerationApi` — bans/timeouts, unban requests, blocked terms, message deletion, Shield Mode, warnings, suspicious users, AutoMod

Moderator/VIP rosters live on §3.3a, rewards/redemptions on §3.3b, shoutouts/announcements on §3.3c, chatters/emotes/badges on §3.3d. The plain methods use the broadcaster's user token; endpoints needing both `broadcaster_id` and `moderator_id` send the single resolved Twitch id for both (the tenant moderates their own channel). The 14 `*AsOperatorAsync` methods (listed after the table) run on the logged-in operator's OWN token against a raw Twitch channel id, so a moderator acts in any channel Twitch made them a moderator of (chat-client.md §3.5).

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public interface ITwitchModerationApi
{
    // ─ Bans / timeouts ─
    Task<Result<TwitchBanResult>> BanUserAsync(Guid broadcasterId, string targetTwitchUserId, string? reason, CancellationToken ct = default);
    Task<Result<TwitchBanResult>> BanAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, string? reason, CancellationToken ct = default);
    Task<Result<TwitchBanResult>> TimeoutUserAsync(Guid broadcasterId, string targetTwitchUserId, int durationSeconds, string? reason, CancellationToken ct = default);
    Task<Result> UnbanUserAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchBannedUser>>> GetBannedUsersAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    // (operator variants of unban / timeout / unban-requests / blocked terms / shield mode / warnings / suspicious users follow the AsOperator list below the table)

    // ─ Unban requests ─
    Task<Result<TwitchPage<TwitchUnbanRequest>>> GetUnbanRequestsAsync(Guid broadcasterId, string status, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchUnbanRequest>> ResolveUnbanRequestAsync(Guid broadcasterId, string unbanRequestId, string status, string? resolutionText, CancellationToken ct = default);

    // ─ Blocked terms ─
    Task<Result<TwitchPage<TwitchBlockedTerm>>> GetBlockedTermsAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchBlockedTerm>> AddBlockedTermAsync(Guid broadcasterId, string text, CancellationToken ct = default);
    Task<Result> RemoveBlockedTermAsync(Guid broadcasterId, string blockedTermId, CancellationToken ct = default);

    // ─ Chat message deletion ─
    Task<Result> DeleteChatMessageAsync(Guid broadcasterId, string messageId, CancellationToken ct = default);
    Task<Result> DeleteAllChatMessagesAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> DeleteChatMessageAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string messageId, CancellationToken ct = default);

    // ─ Shield Mode / warnings / suspicious users ─
    Task<Result<TwitchShieldModeStatus>> GetShieldModeStatusAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchShieldModeStatus>> UpdateShieldModeStatusAsync(Guid broadcasterId, bool isActive, CancellationToken ct = default);
    Task<Result<TwitchWarningResult>> WarnChatUserAsync(Guid broadcasterId, string targetTwitchUserId, string reason, CancellationToken ct = default);
    Task<Result<TwitchSuspiciousUserStatus>> AddSuspiciousStatusAsync(Guid broadcasterId, string targetTwitchUserId, string status, CancellationToken ct = default);
    Task<Result<TwitchSuspiciousUserStatus>> RemoveSuspiciousStatusAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);

    // ─ AutoMod ─
    Task<Result<IReadOnlyList<TwitchAutoModStatus>>> CheckAutoModStatusAsync(Guid broadcasterId, IReadOnlyList<(string MsgId, string MsgText)> messages, CancellationToken ct = default);
    Task<Result> ManageHeldAutoModMessageAsync(Guid broadcasterId, string messageId, bool approve, CancellationToken ct = default);
    Task<Result<TwitchAutoModSettings>> GetAutoModSettingsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchAutoModSettings>> UpdateAutoModSettingsAsync(Guid broadcasterId, UpdateAutoModSettingsRequest settings, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `BanUserAsync` | `POST /moderation/bans` (permanent). Requires `moderator:manage:banned_users`. Returns the applied `TwitchBanResult`. Pure Helix I/O — local `ModerationActions` rows are written by the moderation subsystem reacting to the resulting EventSub `channel.ban`, not here. |
| `BanAsOperatorAsync` (and the rest of the operator family, see below) | Same endpoint on the **operator's own token** (`moderator_id` = the operator) against a raw Twitch `broadcasterTwitchId` — works in ANY channel Twitch has made the operator a moderator of, tenant or not. Twitch enforces the mod relationship; no privilege escalation. |
| `TimeoutUserAsync` | `POST /moderation/bans` with `duration`. Same scope/side-effect note as ban; `TwitchBanResult.EndTime` carries the timeout end. |
| `UnbanUserAsync` | `DELETE /moderation/bans`. Requires `moderator:manage:banned_users`. |
| `GetBannedUsersAsync` | Read paged `GET /moderation/banned`. Requires `moderation:read`. No state change. |
| `GetUnbanRequestsAsync` | Read paged `GET /moderation/unban_requests` filtered by `status` (pending / approved / denied / …). Requires `moderator:read:unban_requests`. |
| `ResolveUnbanRequestAsync` | `PATCH /moderation/unban_requests` — approves or denies, optionally with resolution text. Requires `moderator:manage:unban_requests`. |
| `GetBlockedTermsAsync` | Read paged `GET /moderation/blocked_terms`. Requires `moderator:read:blocked_terms` (or manage). |
| `AddBlockedTermAsync` | `POST /moderation/blocked_terms`. Requires `moderator:manage:blocked_terms`. Returns the created term (Twitch assigns its id). |
| `RemoveBlockedTermAsync` | `DELETE /moderation/blocked_terms`. Requires `moderator:manage:blocked_terms`. |
| `DeleteChatMessageAsync` | `DELETE /moderation/chat` for one `message_id`. Requires `moderator:manage:chat_messages`. |
| `DeleteAllChatMessagesAsync` | `DELETE /moderation/chat` omitting `message_id` — clears the chat room. Requires `moderator:manage:chat_messages`. |
| `DeleteChatMessageAsOperatorAsync` | Same endpoint on the operator's own token against a raw Twitch `broadcasterTwitchId` — a dashboard deletion is attributed to the acting moderator, not the broadcaster. |
| `GetShieldModeStatusAsync` / `UpdateShieldModeStatusAsync` | `GET` / `PUT /moderation/shield_mode`. Requires `moderator:read:shield_mode` / `moderator:manage:shield_mode`; update returns the new status. |
| `WarnChatUserAsync` | `POST /moderation/warnings`. Requires `moderator:manage:warnings`. Twitch-native warn — the warned user must acknowledge before chatting again. |
| `AddSuspiciousStatusAsync` / `RemoveSuspiciousStatusAsync` | Flags a chatter `ACTIVE_MONITORING`/`RESTRICTED` or clears the flag. Requires `moderator:manage:suspicious_users`. |
| `CheckAutoModStatusAsync` | `POST /moderation/enforcements/status` — tests whether each message would be held by AutoMod. Requires `moderation:read`. |
| `ManageHeldAutoModMessageAsync` | `POST /moderation/automod/message` with `action`=`ALLOW`/`DENY`. Requires `moderator:manage:automod`. Releases or drops a held AutoMod message. |
| `GetAutoModSettingsAsync` / `UpdateAutoModSettingsAsync` | `GET` / `PUT /moderation/automod/settings` — overall level or the nine per-category levels; update returns the applied settings. Requires `moderator:read:automod_settings` / `moderator:manage:automod_settings`. |

**Operator family (as-built).** Every method below takes `Guid operatorUserId, string broadcasterTwitchId` first, sends `TwitchHelixAuth.Operator` (the operator's own user token, resolved by `ITwitchTokenResolver.GetUserTokenAsync`) and never resolves the channel from a `Guid`, because the target channel may not be a tenant. Twitch enforces the moderator relationship, so there is no privilege escalation; a scope the operator's grant lacks surfaces as a typed failure. Each has the same scope and endpoint as its plain twin above.

```csharp
Task<Result<TwitchBanResult>> BanAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, string? reason, CancellationToken ct = default);
Task<Result> UnbanAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, CancellationToken ct = default);
Task<Result<TwitchBanResult>> TimeoutAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, int durationSeconds, string? reason, CancellationToken ct = default);
Task<Result<TwitchPage<TwitchUnbanRequest>>> GetUnbanRequestsAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string status, TwitchPageRequest page, CancellationToken ct = default);
Task<Result<TwitchUnbanRequest>> ResolveUnbanRequestAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string unbanRequestId, string status, string? resolutionText, CancellationToken ct = default);
Task<Result<TwitchPage<TwitchBlockedTerm>>> GetBlockedTermsAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, TwitchPageRequest page, CancellationToken ct = default);
Task<Result<TwitchBlockedTerm>> AddBlockedTermAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string text, CancellationToken ct = default);
Task<Result> RemoveBlockedTermAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string blockedTermId, CancellationToken ct = default);
Task<Result> DeleteChatMessageAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string messageId, CancellationToken ct = default);
Task<Result<TwitchShieldModeStatus>> GetShieldModeStatusAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, CancellationToken ct = default);
Task<Result<TwitchShieldModeStatus>> UpdateShieldModeStatusAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, bool isActive, CancellationToken ct = default);
Task<Result<TwitchWarningResult>> WarnChatUserAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, string reason, CancellationToken ct = default);
Task<Result<TwitchSuspiciousUserStatus>> AddSuspiciousStatusAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, string status, CancellationToken ct = default);
Task<Result<TwitchSuspiciousUserStatus>> RemoveSuspiciousStatusAsOperatorAsync(Guid operatorUserId, string broadcasterTwitchId, string targetTwitchUserId, CancellationToken ct = default);
```

The operator family is not limited to `ITwitchModerationApi`: `ITwitchChatAssetsApi.GetUserEmotesAsOperatorAsync` (§3.3d) follows the same pattern. `TwitchHelixAuth` has five modes: `App`, `User`, `Operator`, `BotApp` (the platform app token, used by the conduits sub-client and the badge-bearing chat send) and `UserStrict` (the broadcaster's own token with no bot fallback).

### 3.3a `ITwitchModeratorsApi` — moderator & VIP rosters, moderated channels

```csharp
public interface ITwitchModeratorsApi
{
    Task<Result<TwitchPage<TwitchModerator>>> GetModeratorsAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result> AddModeratorAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result> RemoveModeratorAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchVip>>> GetVipsAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result> AddVipAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result> RemoveVipAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchModeratedChannel>>> GetModeratedChannelsAsync(Guid userId, TwitchPageRequest page, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `GetModeratorsAsync` | Read paged `GET /moderation/moderators`. Requires `moderation:read`. |
| `AddModeratorAsync` / `RemoveModeratorAsync` | `POST` / `DELETE /moderation/moderators`. Requires `channel:manage:moderators`. |
| `GetVipsAsync` | Read paged `GET /channels/vips`. Requires `channel:read:vips`. |
| `AddVipAsync` / `RemoveVipAsync` | `POST` / `DELETE /channels/vips`. Requires `channel:manage:vips`. Add surfaces `twitch_error` on Twitch's VIP-slot-limit 422. |
| `GetModeratedChannelsAsync` | Read paged `GET /moderation/channels` — channels the **user** (`Guid userId`, resolved to its Twitch id internally) moderates. Requires `user:read:moderated_channels`. |

### 3.3b `ITwitchChannelPointsApi` — custom-reward CRUD, redemptions

The app that created a reward is the only app that may read (manageable-filtered), update, or delete it or its redemptions.

```csharp
public interface ITwitchChannelPointsApi
{
    Task<Result<TwitchCustomReward>> CreateCustomRewardAsync(Guid broadcasterId, CreateCustomRewardRequest request, CancellationToken ct = default);
    Task<Result<TwitchCustomReward>> UpdateCustomRewardAsync(Guid broadcasterId, string rewardId, UpdateCustomRewardRequest request, CancellationToken ct = default);
    Task<Result> DeleteCustomRewardAsync(Guid broadcasterId, string rewardId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchCustomReward>>> GetCustomRewardsAsync(Guid broadcasterId, IReadOnlyList<string>? rewardIds = null, bool onlyManageableRewards = false, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchCustomRewardRedemption>>> GetCustomRewardRedemptionsAsync(Guid broadcasterId, string rewardId, string? status, IReadOnlyList<string>? redemptionIds, string? sort, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchCustomRewardRedemption>>> UpdateRedemptionStatusAsync(Guid broadcasterId, string rewardId, IReadOnlyList<string> redemptionIds, UpdateRedemptionStatusRequest request, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `CreateCustomRewardAsync` / `UpdateCustomRewardAsync` / `DeleteCustomRewardAsync` | `POST` / `PATCH` / `DELETE /channel_points/custom_rewards`. Requires `channel:manage:redemptions`. Pure Helix I/O — mirroring into local `Rewards` is the rewards module's job (import / take-control flows), not this sub-client's. |
| `GetCustomRewardsAsync` | Read `GET /channel_points/custom_rewards`, optionally filtered to specific reward ids and/or `only_manageable_rewards=true`. Requires `channel:read:redemptions`. No state change. |
| `GetCustomRewardRedemptionsAsync` | Read paged `GET /channel_points/custom_rewards/redemptions` — by lifecycle `status` (`CANCELED`/`FULFILLED`/`UNFULFILLED`) or specific redemption ids, optional `OLDEST`/`NEWEST` sort. Requires `channel:read:redemptions`. |
| `UpdateRedemptionStatusAsync` | `PATCH /channel_points/custom_rewards/redemptions` — moves the given UNFULFILLED redemptions to `FULFILLED`/`CANCELED`; returns the updated redemptions. Requires `channel:manage:redemptions`. Local `RewardRedemptions.Status` is updated by the rewards subsystem via EventSub, not here. |

### 3.3c `ITwitchChatApi` — announcements, shoutouts, chat settings, name color, pinned messages

Plain "Send Chat Message" is intentionally absent — it is owned by `HelixChatProvider` (§6).

```csharp
public interface ITwitchChatApi
{
    Task<Result> SendAnnouncementAsync(Guid broadcasterId, string message, string? color, CancellationToken ct = default);
    Task<Result> SendShoutoutAsync(Guid broadcasterId, string toTwitchBroadcasterId, CancellationToken ct = default);
    Task<Result<TwitchChatSettings>> GetChatSettingsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchChatSettings>> UpdateChatSettingsAsync(Guid broadcasterId, UpdateChatSettingsRequest request, CancellationToken ct = default);
    Task<Result<TwitchUserChatColor>> GetUserChatColorAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> UpdateUserChatColorAsync(Guid broadcasterId, string color, CancellationToken ct = default);
    Task<Result<TwitchPinnedChatMessage>> GetPinnedMessagesAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchPinnedChatMessage>> PinMessageAsync(Guid broadcasterId, string messageId, int? durationSeconds, CancellationToken ct = default);
    Task<Result<TwitchPinnedChatMessage>> UpdatePinnedMessageAsync(Guid broadcasterId, int? durationSeconds, CancellationToken ct = default);
    Task<Result> UnpinMessageAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `SendAnnouncementAsync` | `POST /chat/announcements`, optionally tinted. Requires `moderator:manage:announcements`. |
| `SendShoutoutAsync` | `POST /chat/shoutouts`. Requires `moderator:manage:shoutouts`. Honors Twitch's own shoutout cooldown (surfaces `twitch_error` on 429-cooldown). |
| `GetChatSettingsAsync` / `UpdateChatSettingsAsync` | `GET` / `PATCH /chat/settings` — emote / follower / slow / subscriber / unique-chat configuration; the patch sends only the supplied fields. Read: user token, no scope; update requires `moderator:manage:chat_settings`. |
| `GetUserChatColorAsync` / `UpdateUserChatColorAsync` | `GET` / `PUT /chat/color` — the tenant's own name color (named color or hex). Update requires `user:manage:chat_color`. |
| `GetPinnedMessagesAsync` / `PinMessageAsync` / `UpdatePinnedMessageAsync` / `UnpinMessageAsync` | The pinned-message lifecycle — read the current pin (`not_found` when none), pin for an optional duration, change the remaining duration, unpin. Mutations require `moderator:manage:chat_messages`. |

A chat-triggered manual shoutout during Twitch's 60-minute per-target window posts its announcement and bot-voice TTS immediately without calling `SendShoutoutAsync` again. A two-minute local announcement cooldown prevents repeated chat output to the same target. The two-minute global native window still holds a full shoutout in the durable queue until it can be sent, then announced and spoken.

### 3.3d `ITwitchChatAssetsApi` — chatters, emotes, badges, shared chat

```csharp
public interface ITwitchChatAssetsApi
{
    Task<Result<TwitchPage<TwitchChatter>>> GetChattersAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchChannelEmote>>> GetChannelEmotesAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchGlobalEmote>>> GetGlobalEmotesAsync(CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchEmoteSetEmote>>> GetEmoteSetsAsync(IReadOnlyList<string> emoteSetIds, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchUserEmote>>> GetUserEmotesAsync(Guid broadcasterId, string? afterCursor, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchUserEmote>>> GetUserEmotesAsOperatorAsync(Guid operatorUserId, string? broadcasterTwitchId, string? afterCursor, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchChatBadgeSet>>> GetChannelChatBadgesAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchChatBadgeSet>>> GetGlobalChatBadgesAsync(CancellationToken ct = default);
    Task<Result<TwitchSharedChatSession>> GetSharedChatSessionAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `GetChattersAsync` | Read paged `GET /chat/chatters` — the present-viewer list (one page per call, caller follows the cursor); the moderator is the tenant itself (resolved internally). Requires `moderator:read:chatters` — a **progressive** scope (requested only when a chatter-list feature is enabled, e.g. the `{{random.chatter}}` token / chatter-driven actions), not part of the base grant; returns `missing_scope` if not granted. No state change. **As-built note:** no service, controller or pipeline action calls `GetChattersAsync` today (grep, 2026-09-30) and the `random.chatter` template token is not in `TemplateHelperRegistry`; both are unbuilt consumers (`commands-pipelines.md` §6.3 is design intent). A future caller caches the page with a short TTL. |
| `GetChannelEmotesAsync` / `GetGlobalEmotesAsync` / `GetEmoteSetsAsync` | Read — channel custom emotes, Twitch's global emotes, and the emotes in one or more emote sets (repeated `emote_set_id`). App token; no scope. |
| `GetUserEmotesAsync` | Read cursor-paged (no `total`) — the emotes available to the **tenant** across all channels. Requires `user:read:emotes`. |
| `GetUserEmotesAsOperatorAsync` | Same read on the **logged-in operator's own token** (`TwitchHelixAuth.Operator` via `OperatorUserId`) — a moderator sees THEIR personal emotes regardless of whose channel is active (chat-client.md §3.2). Optional `broadcasterTwitchId` (raw Twitch id — the channel may not be a tenant, so it is NEVER resolved from a Guid) guarantees that channel's follower emotes are included. Requires `user:read:emotes` on the operator's grant — enforced by Twitch, never a local tenant-token pre-check; a missing scope surfaces as a typed failure the caller degrades to empty. |
| `GetChannelChatBadgesAsync` / `GetGlobalChatBadgesAsync` | Read — channel / global chat-badge sets. App token; no scope. |
| `GetSharedChatSessionAsync` | Read — the channel's active shared chat session, or `not_found` when not in one (empty `data[]`). App token; no scope. |

### 3.4 `ITwitchSubscriptionsApi` — subscriber list, single-user check, count

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public interface ITwitchSubscriptionsApi
{
    Task<Result<TwitchPage<TwitchBroadcasterSubscription>>> GetBroadcasterSubscriptionsAsync(Guid broadcasterId, IReadOnlyList<string>? filterTwitchUserIds, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchUserSubscription>> CheckUserSubscriptionAsync(Guid broadcasterId, string targetTwitchUserId, CancellationToken ct = default);
    Task<Result<int>> GetSubscriberCountAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

| Method | Behavior |
|---|---|
| `GetBroadcasterSubscriptionsAsync` | Read paged `GET /subscriptions`, optionally filtered to specific target users (raw Twitch ids). Returns page + cursor + total. Pure Helix I/O — writes nothing locally (no subscriber mirror table exists; consumers serve the list straight from Twitch). Requires `channel:read:subscriptions`. |
| `CheckUserSubscriptionAsync` | Read `GET /subscriptions/user` — whether a target user (raw Twitch id) subscribes to the channel; an empty response (`not_found`) means "not subscribed". Requires `user:read:subscriptions`. |
| `GetSubscriberCountAsync` | Read `GET /subscriptions?first=1`; returns `total`. Requires `channel:read:subscriptions` (pre-checked — closes the "subscriber count always 0" known issue by returning `missing_scope` instead of a silent 0). No state change. |

### 3.4a Live-ops, engagement & discovery sub-clients (the remaining 16 façade categories)

The early draft's coarse `ITwitchLiveOpsApi` bucket was **split into its constituent category clients** — each a single-responsibility Helix I/O wrapper (deps: transport + identity + token only). `broadcaster-liveops.md` owns the consuming controllers/services/scopes/state; the full endpoint + progressive-scope mapping is in `broadcaster-liveops.md` §8.2. Signatures below are the shipped interfaces verbatim (single-line form); `// scope` comments are the required grant.

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

// ── Polls — channel:read:polls (read) / channel:manage:polls (create/end; status TERMINATED|ARCHIVED) ──
public interface ITwitchPollsApi
{
    Task<Result<TwitchPage<TwitchPoll>>> GetPollsAsync(Guid broadcasterId, IReadOnlyList<string>? pollIds, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchPoll>> CreatePollAsync(Guid broadcasterId, CreatePollRequest request, CancellationToken ct = default);
    Task<Result<TwitchPoll>> EndPollAsync(Guid broadcasterId, string pollId, string status, CancellationToken ct = default);
}

// ── Predictions — channel:read:predictions / channel:manage:predictions
//    (EndPredictionAsync: status RESOLVED|CANCELED|LOCKED; winningOutcomeId required for RESOLVED) ──
public interface ITwitchPredictionsApi
{
    Task<Result<TwitchPage<TwitchPrediction>>> GetPredictionsAsync(Guid broadcasterId, IReadOnlyList<string>? predictionIds, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<TwitchPrediction>> CreatePredictionAsync(Guid broadcasterId, CreatePredictionRequest request, CancellationToken ct = default);
    Task<Result<TwitchPrediction>> EndPredictionAsync(Guid broadcasterId, string predictionId, string status, string? winningOutcomeId, CancellationToken ct = default);
}

// ── Raids — channel:manage:raids (target = raw Twitch broadcaster id) ──
public interface ITwitchRaidsApi
{
    Task<Result<TwitchRaid>> StartRaidAsync(Guid broadcasterId, string toTwitchBroadcasterId, CancellationToken ct = default);
    Task<Result> CancelRaidAsync(Guid broadcasterId, CancellationToken ct = default);
}

// ── Ads — channel:edit:commercial (start) / channel:read:ads (schedule) / channel:manage:ads (snooze) ──
public interface ITwitchAdsApi
{
    Task<Result<TwitchCommercial>> StartCommercialAsync(Guid broadcasterId, int lengthSeconds, CancellationToken ct = default);
    Task<Result<TwitchAdSchedule>> GetAdScheduleAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchAdSnooze>> SnoozeNextAdAsync(Guid broadcasterId, CancellationToken ct = default);
}

// ── Schedule — reads app-token/no-scope; mutations channel:manage:schedule.
//    GetICalendarAsync returns raw RFC 5545 text verbatim (Twitch needs no auth; rides the app-token
//    pipeline for uniform rate limiting). Segment create/update return the updated TwitchSchedule. ──
public interface ITwitchScheduleApi
{
    Task<Result<TwitchSchedule>> GetScheduleAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<string>> GetICalendarAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> UpdateScheduleSettingsAsync(Guid broadcasterId, bool? isVacationEnabled, DateTimeOffset? vacationStartTime, DateTimeOffset? vacationEndTime, string? timezone, CancellationToken ct = default);
    Task<Result<TwitchSchedule>> CreateSegmentAsync(Guid broadcasterId, CreateScheduleSegmentRequest request, CancellationToken ct = default);
    Task<Result<TwitchSchedule>> UpdateSegmentAsync(Guid broadcasterId, string segmentId, UpdateScheduleSegmentRequest request, CancellationToken ct = default);
    Task<Result> DeleteSegmentAsync(Guid broadcasterId, string segmentId, CancellationToken ct = default);
}

// ── Clips — creates clips:edit (VOD/downloads: editor:manage:clips, broadcaster alternatively
//    channel:manage:clips); reads app-token/no-scope. CreateClipAsync returns id + edit URL (TwitchClipStub). ──
public interface ITwitchClipsApi
{
    Task<Result<TwitchClipStub>> CreateClipAsync(Guid broadcasterId, bool? hasDelay, CancellationToken ct = default);
    Task<Result<TwitchClipStub>> CreateClipFromVodAsync(Guid broadcasterId, CreateClipFromVodRequest request, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchClip>>> GetClipsByBroadcasterAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchClip>>> GetClipsByIdsAsync(IReadOnlyList<string> clipIds, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchClipDownload>>> GetClipDownloadUrlsAsync(Guid broadcasterId, string editorId, IReadOnlyList<string> clipIds, CancellationToken ct = default);
}

// ── Videos — reads app-token/no-scope (type all|archive|highlight|upload; period all|day|week|month;
//    sort time|trending|views); delete channel:manage:videos (max 5, returns the ids Twitch confirmed). ──
public interface ITwitchVideosApi
{
    Task<Result<TwitchPage<TwitchVideo>>> GetVideosByBroadcasterAsync(Guid broadcasterId, string? type, string? period, string? sort, TwitchPageRequest page, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchVideo>>> GetVideosByIdsAsync(IReadOnlyList<string> videoIds, CancellationToken ct = default);
    Task<Result<IReadOnlyList<string>>> DeleteVideosAsync(Guid broadcasterId, IReadOnlyList<string> videoIds, CancellationToken ct = default);
}

// ── Bits — leaderboard + power-ups bits:read; cheermotes no scope (null broadcasterId = global set only).
//    Leaderboard: broadcaster comes from the user token (no broadcaster_id param); count 1–100 default 10;
//    period day|week|month|year|all. NOTE: the generic list envelope surfaces only data[] — the response's
//    date_range and total are not exposed (transport gap). ──
public interface ITwitchBitsApi
{
    Task<Result<IReadOnlyList<TwitchBitsLeaderboardEntry>>> GetBitsLeaderboardAsync(Guid broadcasterId, int? count, string? period, DateTimeOffset? startedAt, string? userId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchCheermote>>> GetCheermotesAsync(Guid? broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchCustomPowerUp>>> GetCustomPowerUpsAsync(Guid broadcasterId, IReadOnlyList<string>? ids, CancellationToken ct = default);
}

// ── Goals — channel:read:goals ──
public interface ITwitchGoalsApi
{
    Task<Result<IReadOnlyList<TwitchCreatorGoal>>> GetCreatorGoalsAsync(Guid broadcasterId, CancellationToken ct = default);
}

// ── Charity — channel:read:charity (campaign read is not_found when none is active) ──
public interface ITwitchCharityApi
{
    Task<Result<TwitchCharityCampaign>> GetCharityCampaignAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchCharityDonation>>> GetCharityCampaignDonationsAsync(Guid broadcasterId, TwitchPageRequest page, CancellationToken ct = default);
}

// ── Hype Train — channel:read:hype_train (not_found when the channel has no Hype Train activity) ──
public interface ITwitchHypeTrainApi
{
    Task<Result<TwitchHypeTrainStatus>> GetHypeTrainStatusAsync(Guid broadcasterId, CancellationToken ct = default);
}

// ── Teams — app token, no scope; GetTeamsAsync is keyed on team name OR id (provide one), no tenant ──
public interface ITwitchTeamsApi
{
    Task<Result<IReadOnlyList<TwitchChannelTeam>>> GetChannelTeamsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchTeam>> GetTeamsAsync(string? name, string? teamId, CancellationToken ct = default);
}

// ── Games — app token, no scope, no tenant (at least one identifier across ids/names/igdbIds required) ──
public interface ITwitchGamesApi
{
    Task<Result<IReadOnlyList<TwitchGame>>> GetGamesAsync(IReadOnlyList<string>? ids, IReadOnlyList<string>? names, IReadOnlyList<string>? igdbIds, CancellationToken ct = default);
    Task<Result<TwitchPage<TwitchGame>>> GetTopGamesAsync(TwitchPageRequest page, CancellationToken ct = default);
}

// ── Content Classification Labels — app token, no scope, no tenant (locale defaults to en-US when null) ──
public interface ITwitchContentClassificationApi
{
    Task<Result<IReadOnlyList<TwitchContentClassificationLabel>>> GetContentClassificationLabelsAsync(string? locale, CancellationToken ct = default);
}

// ── Whispers — user:manage:whispers (sender = tenant Guid resolved to from_user_id; recipient = raw id) ──
public interface ITwitchWhispersApi
{
    Task<Result> SendWhisperAsync(Guid fromUserId, string toTwitchUserId, string message, CancellationToken ct = default);
}

// ── Guest Star (BETA) — channel:read:guest_star (reads) / channel:manage:guest_star (mutations).
//    Reads carrying moderator_id and every slot/invite mutation send the single resolved Twitch id for
//    both broadcaster_id and moderator_id — the same convention as the moderation sub-client. ──
public interface ITwitchGuestStarApi
{
    Task<Result<TwitchGuestStarChannelSettings>> GetChannelSettingsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> UpdateChannelSettingsAsync(Guid broadcasterId, UpdateGuestStarSettingsRequest request, CancellationToken ct = default);
    Task<Result<TwitchGuestStarSession>> GetSessionAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchGuestStarSession>> CreateSessionAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<TwitchGuestStarSession>> EndSessionAsync(Guid broadcasterId, string sessionId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<TwitchGuestStarInvite>>> GetInvitesAsync(Guid broadcasterId, string sessionId, CancellationToken ct = default);
    Task<Result> SendInviteAsync(Guid broadcasterId, string sessionId, string guestTwitchUserId, CancellationToken ct = default);
    Task<Result> DeleteInviteAsync(Guid broadcasterId, string sessionId, string guestTwitchUserId, CancellationToken ct = default);
    Task<Result> AssignSlotAsync(Guid broadcasterId, string sessionId, string guestTwitchUserId, string slotId, CancellationToken ct = default);
    Task<Result> UpdateSlotAsync(Guid broadcasterId, string sessionId, string sourceSlotId, string? destinationSlotId, CancellationToken ct = default);
    Task<Result> DeleteSlotAsync(Guid broadcasterId, string sessionId, string guestTwitchUserId, string slotId, bool? shouldReinviteGuest, CancellationToken ct = default);
    Task<Result> UpdateSlotSettingsAsync(Guid broadcasterId, string sessionId, string slotId, bool? isAudioEnabled, bool? isVideoEnabled, bool? isLive, int? volume, CancellationToken ct = default);
}
```

### 3.4b `ITwitchEventSubConduitsApi` — EventSub conduits and shards (registered, not on the façade)

The 27th Helix sub-client. It is registered scoped beside the 26 façade clients (`DependencyInjection.cs`), but `ITwitchHelixClient` has no accessor for it: its only consumers are `EventSubConduitShardCoordinator` and the conduit handover (twitch-eventsub.md §10), which resolve it directly. **Every call rides the platform app access token** (`TwitchHelixAuth.BotApp`), so it fails with `no_token` on a self-host without an app secret. Conduit mode itself is opt-in: `EventSub:Conduits:Enabled`, off by default.

```csharp
public interface ITwitchEventSubConduitsApi
{
    Task<Result<IReadOnlyList<TwitchConduit>>> GetConduitsAsync(CancellationToken ct = default);                                // GET    /eventsub/conduits
    Task<Result<TwitchConduit>> CreateConduitAsync(int shardCount, CancellationToken ct = default);                              // POST   /eventsub/conduits
    Task<Result<TwitchConduit>> UpdateConduitAsync(string conduitId, int shardCount, CancellationToken ct = default);            // PATCH  /eventsub/conduits
    Task<Result> DeleteConduitAsync(string conduitId, CancellationToken ct = default);                                          // DELETE /eventsub/conduits?id= (idempotent: already deleted = success)
    Task<Result<IReadOnlyList<TwitchConduitShard>>> GetConduitShardsAsync(string conduitId, string? status = null, CancellationToken ct = default);   // GET /eventsub/conduits/shards (follows the cursor)
    Task<Result<TwitchConduitShardUpdateResult>> UpdateConduitShardsAsync(string conduitId, IReadOnlyList<TwitchConduitShardAssignment> shards, CancellationToken ct = default); // PATCH /eventsub/conduits/shards (binds shards to a WebSocket session or webhook)
}
```

The request/response records (`CreatePollRequest`, `TwitchPoll`, …) are the **hand-written** per-category records in `Dtos/Twitch{Category}Dtos.cs` (§4 — no codegen); `broadcaster-liveops.md` §4 owns the app-facing shapes.

### 3.5 Supporting interfaces (Infrastructure-internal, registered in DI)

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

/// Resolves a usable, decrypted Helix bearer token for a call — the bot token, the platform app token,
/// the broadcaster's user token, or the logged-in operator's own token — and exposes scope state for pre-checks.
public interface ITwitchTokenResolver
{
    // Returns the bot account token (service "twitch_bot", no broadcaster); no_token Failure if absent.
    Task<Result<TwitchAccessContext>> GetBotTokenAsync(CancellationToken ct = default);

    // Returns the platform app access token (client_credentials, via ITwitchAppTokenProvider); no_token when
    // the platform app secret is not configured (a secret-less self-host on the shared public client).
    Task<Result<TwitchAccessContext>> GetAppTokenAsync(CancellationToken ct = default);

    // Returns the broadcaster's user token ("twitch"). With allowBotFallback (default true) it falls back to
    // the bot token when no user token exists; with false it fails with no_token instead (the UserStrict mode).
    Task<Result<TwitchAccessContext>> GetBroadcasterTokenAsync(Guid broadcasterId, bool allowBotFallback = true, CancellationToken ct = default);

    // Returns the logged-in operator's OWN Twitch user token — to act AS the operator in channels they
    // moderate, independent of the active tenant (chat-client.md §3.1). no_token when the user has no
    // Twitch identity or connection.
    Task<Result<TwitchAccessContext>> GetUserTokenAsync(Guid userId, CancellationToken ct = default);

    // Forces a single token refresh for the identity behind the context via the auth layer and returns
    // the refreshed context. Called by the transport on a 401 (refresh-and-retry once). Fails when no
    // refresh is possible (e.g. the app/bot token, or the refresh itself failed).
    Task<Result<TwitchAccessContext>> RefreshAsync(TwitchAccessContext context, CancellationToken ct = default);

    // True if the IntegrationConnection backing the resolved token has been granted the scope. A false result
    // also publishes TwitchHelixReauthRequiredEvent (Reason="missing_scope") — the one chokepoint that feeds §3.6.
    Task<bool> HasScopeAsync(Guid broadcasterId, string scope, CancellationToken ct = default);
}

/// Per-token adaptive rate limiter. One bucket per token identity; proactive throttle from
/// Ratelimit-* headers; queue + exponential backoff on 429; user-triggered calls prioritized.
public interface ITwitchRateLimiter
{
    // Awaits a permit for the bucket; returns the lease to dispose after the request completes.
    Task<ITwitchRateLease> AcquireAsync(string tokenBucketKey, TwitchCallPriority priority, CancellationToken ct = default);

    // Feeds observed response headers back so the limiter adapts the bucket's remaining/reset;
    // wasHardLimited = true (a real 429) hard-blocks the bucket until resetsAt.
    void Observe(string tokenBucketKey, int? limit, int? remaining, DateTimeOffset? resetsAt, bool wasHardLimited = false);
}

public interface ITwitchRateLease : IAsyncDisposable;

public enum TwitchCallPriority { Background = 0, UserInteractive = 1 }

/// One immutable bearer context for a single Helix call.
public sealed record TwitchAccessContext(
    string AccessToken,         // decrypted; never logged
    Guid? BroadcasterId,        // null for app/bot token
    string ServiceName,         // "twitch" | "twitch_bot"
    string TokenBucketKey       // stable hash of token identity for the limiter
);
```

*Behavior notes:* `ITwitchTokenResolver` reads `IntegrationConnections` + `IntegrationTokens` (decrypting via the auth/crypto layer, never the raw vault); on 401 the transport calls `ITwitchTokenResolver.RefreshAsync` exactly once (refresh-and-retry), which delegates the actual refresh to the auth layer. `HasScopeAsync` reads `IntegrationConnections.Scopes ([VC:JSON])`; a missing scope short-circuits the call with `missing_scope` + emits `TwitchHelixReauthRequiredEvent`. `ITwitchRateLimiter` is a singleton and has **one** implementation, `TwitchRateLimiter(TimeProvider)`: per-token buckets in a `ConcurrentDictionary`, remaining/reset taken from observed `Ratelimit-*` headers, a hard 429 blocking the bucket until reset, and a two-band gate so a `UserInteractive` call is served before a queued `Background` poll. **Design intent, unbuilt:** a SaaS `DistributedTwitchRateLimiter` delegating to `IRateLimiter` (`scaling-qos.md` §4.2). `Observe` is called by `TwitchRateLimitHandler` after every response, which also publishes `TwitchHelixRateLimitedEvent`; `AddTwitchResilienceHandler` (retry + breaker + timeout, in `ResiliencePolicies`) publishes `TwitchHelixCircuitOpenedEvent`. `ITwitchAppTokenProvider` (singleton) mints and caches the app token and is invalidated on a 401.

### 3.6 Scope bookkeeping (as-built)

Scope state has four moving parts. None of them is a new table owned by the sub-clients.

1. **Declaration.** Each sub-client method that needs a scope carries `[RequiresTwitchScope(TwitchScopes.X)]` (`Application/Contracts/Twitch/RequiresTwitchScopeAttribute.cs`, repeatable). Scope strings are constants on `TwitchScopes`, never literals. `Infrastructure/Identity/TwitchScopeRegistry` (singleton) reflects the attributes once into `AllDeclaredScopes`, plus a hand-kept `ResidualEventSubScopes` set for scopes that gate only an EventSub topic or a non-Helix claim. `AuthService.RequiredScopes` unions with it, so a new attribute widens the login grant automatically.
2. **Feature gating.** `FeatureScopeMap` maps a feature key to its progressive scopes; `IScopeGrantService` (`RequiredScopesFor`, `EnsureFeatureScopesAsync`, `ReconcileGrantedScopesAsync`) turns "feature enabled" into an incremental authorize URL or a reconciled grant. There is no `TwitchScopeRequirements` class.
3. **Runtime detection.** `TwitchTokenResolver.HasScopeAsync` reads `IntegrationConnection.Scopes` and, when the scope is absent, publishes `TwitchHelixReauthRequiredEvent`. `MissingScopeRecordingHandler` records a `ChannelMissingScope` row (idempotent per `(channel, scope)`) and `IScopeNotificationService` posts one debounced chat notice (`ScopeNotificationDebouncer`). A gap also appears as an action-required item (`TwitchGrantGapSource`).
4. **Surfacing.** The diagnostics routes in §5.


---

## 4. DTOs / contracts

All in `NomNomzBot.Application.Contracts.Twitch` (hand-written, domain-grouped `Dtos/Twitch{Category}Dtos.cs` files). **There is no separate wire-DTO layer and no codegen**: these records deserialize straight from Twitch's `snake_case` JSON via the transport's naming policy (no per-property annotations) — the same record is both the wire shape and the public contract. Raw Twitch ids stay `string`; the owning tenant is always a `Guid` **method argument**, never a record field.

### 4.1 Request records

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public sealed record TwitchPageRequest(string? After = null, int PageSize = 100);

public sealed record TwitchContentClassificationLabelChoice(string Id, bool IsEnabled);

public sealed record ModifyChannelInformationRequest(
    string? Title = null,
    string? GameId = null,
    string? BroadcasterLanguage = null,
    int? Delay = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<TwitchContentClassificationLabelChoice>? ContentClassificationLabels = null,
    bool? IsBrandedContent = null
);

// Body carries only the target status ("FULFILLED" | "CANCELED"); the reward id and redemption ids
// are method arguments on ITwitchChannelPointsApi.UpdateRedemptionStatusAsync, never body fields.
public sealed record UpdateRedemptionStatusRequest(string Status);
```

Ban/timeout carry **no request record** — `ITwitchModerationApi.BanUserAsync`/`TimeoutUserAsync` take inline
parameters (`targetTwitchUserId`, `durationSeconds`, `reason`). (The `BanUserRequest` in
`NomNomzBot.Application.Moderation.Dtos` is the moderation module's app-level DTO, unrelated to this contract.)
The remaining request records ship beside their categories in `Dtos/Twitch{Category}Dtos.cs`:
`CreateCustomRewardRequest`, `UpdateCustomRewardRequest`, `UpdateAutoModSettingsRequest`,
`SuspiciousUserStatusRequest`, `UpdateChatSettingsRequest`, `CreatePollRequest`, `CreatePredictionRequest`,
`CreateScheduleSegmentRequest`, `UpdateScheduleSegmentRequest`, `CreateClipFromVodRequest`,
`CreateStreamMarkerRequest`, `TwitchStreamsFilter`, `UpdateGuestStarSettingsRequest`,
`UpdateUserExtensionsRequest`. (`TwitchPageRequest`/`TwitchPage<T>` live in `TwitchPage.cs`, beside the
contracts, not under `Dtos/`.)

### 4.2 Response records

```csharp
namespace NomNomzBot.Application.Contracts.Twitch;

public sealed record TwitchPage<T>(IReadOnlyList<T> Items, string? NextCursor, int Total);

public sealed record TwitchUser(
    string Id, string Login, string DisplayName, string Type, string BroadcasterType,
    string Description, string ProfileImageUrl, string OfflineImageUrl, int ViewCount,
    DateTimeOffset CreatedAt);   // email deliberately not modelled (needs user:read:email)

public sealed record TwitchChannelInformation(
    string BroadcasterId, string BroadcasterLogin, string BroadcasterName, string BroadcasterLanguage,
    string GameId, string GameName, string Title, int Delay, IReadOnlyList<string> Tags,
    IReadOnlyList<string> ContentClassificationLabels, bool IsBrandedContent);

public sealed record TwitchStream(
    string Id, string UserId, string UserLogin, string UserName, string GameId, string GameName,
    string Type, string Title, IReadOnlyList<string> Tags, int ViewerCount,
    DateTimeOffset StartedAt, string Language, string ThumbnailUrl, bool IsMature);

public sealed record TwitchChannelFollower(
    string UserId, string UserLogin, string UserName, DateTimeOffset FollowedAt);

public sealed record TwitchBroadcasterSubscription(
    string BroadcasterId, string BroadcasterLogin, string BroadcasterName,
    string GifterId, string GifterLogin, string GifterName, bool IsGift,
    string PlanName, string Tier, string UserId, string UserLogin, string UserName);

public sealed record TwitchUserSubscription(
    string BroadcasterId, string BroadcasterLogin, string BroadcasterName, bool IsGift, string Tier,
    string? GifterId = null, string? GifterLogin = null, string? GifterName = null);

public sealed record TwitchSearchCategory(string Id, string Name, string BoxArtUrl);

public sealed record TwitchBannedUser(
    string UserId, string UserLogin, string UserName, DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt, string Reason, string ModeratorId, string ModeratorLogin,
    string ModeratorName);

public sealed record TwitchModerator(string UserId, string UserLogin, string UserName);

public sealed record TwitchVip(string UserId, string UserName, string UserLogin);

public sealed record TwitchChatter(string UserId, string UserLogin, string UserName);

public sealed record TwitchModeratedChannel(
    string BroadcasterId, string BroadcasterLogin, string BroadcasterName);

public sealed record TwitchBlockedTerm(
    string BroadcasterId, string ModeratorId, string Id, string Text,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ExpiresAt);

public sealed record TwitchCustomReward(
    string BroadcasterId, string BroadcasterLogin, string BroadcasterName,
    string Id, string Title, string Prompt, int Cost,
    TwitchCustomRewardImage? Image, TwitchCustomRewardImage DefaultImage, string BackgroundColor,
    bool IsEnabled, bool IsUserInputRequired,
    TwitchCustomRewardMaxPerStreamSetting MaxPerStreamSetting,
    TwitchCustomRewardMaxPerUserPerStreamSetting MaxPerUserPerStreamSetting,
    TwitchCustomRewardGlobalCooldownSetting GlobalCooldownSetting,
    bool IsPaused, bool IsInStock, bool ShouldRedemptionsSkipRequestQueue,
    int? RedemptionsRedeemedCurrentStream, DateTimeOffset? CooldownExpiresAt);
```

The full response-record set (~one file per category: emotes, badges, polls, predictions, raids, ads,
schedule, clips, videos, bits, charity, goals, hype train, teams, games, CCLs, guest star, extensions, …)
lives in `Dtos/Twitch{Category}Dtos.cs` beside these; the §3 signatures name every record they return.
Timestamps are `DateTimeOffset` throughout (never bare `DateTime`).

> These supersede the loosely-named `TwitchUserInfo`/`TwitchChannelInfo`/`TwitchRewardInfo`/etc. that were inlined in the retired `ITwitchApiService.cs`; the new records carry the missing `IsPaused`/`PlanName`/`Language` fields the schema needs.

---

## 5. Controller endpoints

This subsystem's calls are consumed by **existing** controllers (`DashboardController`, `CommunityController`, `StreamController`, `ModerationController`, `RewardsController`). Its one own controller is `TwitchDiagnosticsController`, which lets the dashboard surface scope/connection health (closes the "subscriber count always 0" and "403 chat" known issues by making the missing-scope state observable).

**Role gate** — the diagnostics route is **management plane**. **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2** = the `[RequireAction("<key>")]` attribute, which calls `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` and enforces the per-route floor named in the **Action key** column before the service call (403 `FORBIDDEN` when below). The key is a seeded global `ActionDefinition` (schema B.3, §5.1.1); a broadcaster may raise its floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. All under `/api/v1`.

| Route | Verb | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `api/v{version:apiVersion}/twitch/diagnostics/scopes` | GET | — (tenant from JWT/`ICurrentTenantService`) | `StatusResponseDto<TwitchScopeDiagnosticsDto>` | management / Moderator · `twitch:diagnostics:read` |
| `api/v{version:apiVersion}/twitch/diagnostics/missing-scopes` | GET | — | `StatusResponseDto<MissingScopesDto>` | management / Moderator · `twitch:diagnostics:read` |
| `api/v{version:apiVersion}/twitch/diagnostics/regrant` | POST | — | `StatusResponseDto<ScopeRegrantStartDto>` | management / Moderator · `twitch:diagnostics:read` |

```csharp
public sealed record TwitchScopeDiagnosticsDto(
    string ConnectionStatus,                 // IntegrationConnections.Status
    IReadOnlyList<string> GrantedScopes,
    IReadOnlyList<TwitchScopeRequirementDto> Requirements
);

public sealed record TwitchScopeRequirementDto(
    string Scope,
    string Feature,            // e.g. "subscriber_count"
    bool Granted,
    bool IsProgressive,        // true = requested lazily when the gating feature is enabled, not at login
    string? GatedByFeature     // gating feature/flag key; null unless IsProgressive
);
```

```csharp
// GET missing-scopes — the deduplicated gaps (proactive FeatureScopeMap diff ∪ reactive ChannelMissingScope rows)
public sealed record MissingScopesDto(string ConnectionStatus, IReadOnlyList<MissingScopeDto> Scopes);
public sealed record MissingScopeDto(string Scope, IReadOnlyList<string> Features, bool DetectedAtRuntime, bool ChatNotified);

// POST regrant — starts a secret-free streamer Device Code Flow requesting (granted ∪ missing), so the
// re-consent never drops an existing grant; the client then polls POST /auth/twitch/device/poll.
public sealed record ScopeRegrantStartDto(string DeviceCode, string UserCode, string VerificationUri, int Interval, int ExpiresIn, IReadOnlyList<string> RequestedScopes);
```
`missing-scopes` returns 404 when the tenant has no Twitch connection; `regrant` returns 404 with no connection and 409 when nothing is missing. In this section `TwitchScopeDiagnosticsDto` and its requirement rows live in `Application/DTOs/Twitch/`.

> Progressive scopes (`IsProgressive = true`) are requested on **feature-enable**, not up front — when the gating feature (`GatedByFeature`) is toggled on; the diagnostics matrix surfaces a missing progressive scope as "feature-gated", not an error.

*Behavior:* the service method first calls `IActionAuthorizationService.AuthorizeActionAsync("twitch:diagnostics:read", ...)` for the current tenant (fails closed → `403` problem-details on deny), then reads `IntegrationConnections.Scopes`/`Status`, diffs against the required-scope map (§9 below references the scope constants), and returns the per-feature granted/missing matrix. No mutation. Returns `404` problem-details if the tenant has no Twitch connection.

#### 5.1.1 Seeded `ActionDefinitions` row

The seed is `M("twitch:diagnostics:read", Mod)` in `ActionDefinitionSeeder` (the seed pass that owns the Domain-B B.3 rows, per `roles-permissions.md`). It is a read-only channel-management diagnostics action (Plane `management`, danger tier `low`, permit-grantable); `DefaultLevel` ships at `FloorLevel` (Moderator). Without this row the resolver fails closed and the diagnostics calls 403.

| `ActionKey` | `Plane` | `DefaultLevel` | `FloorLevel` | `FloorTier` | `IsGrantableViaPermit` | `Description` |
|---|---|---|---|---|---|---|
| `twitch:diagnostics:read` | `management` | Moderator | Moderator | `low` | `true` | View this channel's Twitch scope/connection health diagnostics. |

`Id` is `Guid.CreateVersion7()` at seed time; the seed is idempotent on the `ActionKey` unique index (upsert, no duplicate on re-run). `Plane` uses the `AuthPlane` `[VC:enum]`, `FloorTier` the `DangerTier` `[VC:enum]` (matching B.3). Mirrors the twitch-eventsub §5.1.1 seed pattern exactly.

> **Gate wiring (as built):** the `TwitchDiagnosticsController` is Gate-1 (`[Authorize]` + tenant resolved from the JWT via `ICurrentTenantService` — the routes carry no `channelId`; diagnostics are inherently "my own channel") **plus Gate-2**: every action carries `[RequireAction("twitch:diagnostics:read")]`, enforced by `IActionAuthorizationService` against the seeded `ActionDefinitions` row above; self-host collapses to "owner = full". `ITwitchScopeDiagnosticsService` reads the channel's `IntegrationConnection` (Provider `Twitch`) for `Status`/`Scopes` and flattens the progressive `FeatureScopeMap` into the per-feature matrix; `NOT_FOUND` → 404 when the tenant has no Twitch connection. The Helix enforcement path (`TwitchTokenResolver.HasScopeAsync`) reads the same `IntegrationConnection.Scopes` store, so the diagnostics matrix and the runtime pre-check agree.

> No write endpoints are added here — channel/mod/reward mutations are exposed through the existing `StreamController`/`ModerationController`/`RewardsController`, which now call the sub-clients and translate `Result.Failure(ErrorCode)` into the standard problem-details (`missing_scope`→403, `no_token`→409, `rate_limited`→429, `not_found`→404).

---

## 6. Pipeline actions

**None new.** The existing pipeline actions (`BanAction`, `TimeoutAction`, `DeleteMessageAction`, `ShoutoutAction`, `SendMessageAction`, `SendReplyAction`) are repointed **directly** to the sub-clients: moderation actions → `ITwitchModerationApi`, shoutout → `ITwitchChatApi.SendShoutoutAsync`. No `Type` string, config DTO, or registration changes in this subsystem. Chat send/reply stay on `HelixChatProvider`, which now posts `/chat/messages` straight through `ITwitchHelixTransport` on the bot token (the moderation/chat sub-clients deliberately omit plain Send Chat Message, leaving it to this provider).

---

## 7. DI registration

In `NomNomzBot.Infrastructure.DependencyInjection.AddInfrastructure` (the Twitch block, from about line 1424). Lifetimes: HTTP-bound clients **scoped**, the rate limiter and the app-token provider **singleton** (they hold state across requests).

```csharp
// ── HTTP client: resilience (outermost) → rate limit → auth header (closest to the wire) ──
services.AddTransient<TwitchAuthHeaderHandler>();
services.AddTransient<TwitchRateLimitHandler>();
services.AddHttpClient("twitch-helix")
    .AddTwitchResilienceHandler()                       // Polly retry + breaker + timeout, no 4xx retry
    .AddHttpMessageHandler<TwitchRateLimitHandler>()    // adaptive header-driven limiter
    .AddHttpMessageHandler<TwitchAuthHeaderHandler>();  // Client-Id + Bearer from the request options

// ── Singletons: per-token buckets and the platform app token survive requests ──
services.AddSingleton<ITwitchRateLimiter, TwitchRateLimiter>();          // the only implementation (in-process)
services.AddSingleton<ITwitchAppTokenProvider, TwitchAppTokenProvider>();
services.AddSingleton<Identity.TwitchScopeRegistry>();                   // reflects [RequiresTwitchScope] once

// ── Scoped: token resolver, transport, the sub-clients and the façade ──
services.AddScoped<ITwitchTokenResolver, TwitchTokenResolver>();
services.AddScoped<ITwitchHelixTransport, TwitchHelixTransport>();
services.AddScoped<ITwitchChannelsApi, Platform.Transport.Helix.SubClients.TwitchChannelsApi>();
// … one AddScoped line per category: the 26 façade clients (§3.1) plus ITwitchEventSubConduitsApi (§3.4b),
//   impls in Platform/Transport/Helix/SubClients
services.AddScoped<ITwitchHelixClient, TwitchHelixClient>();             // composes the 26; no conduits accessor
```
(The sub-clients are each registered explicitly and the façade composes them; there is no `ITwitchApiService` shim registration, the interface having been retired. `DistributedTwitchRateLimiter` and a deployment-mode branch for the limiter do not exist.)

**Interface → impl:**

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `ITwitchHelixClient` | `TwitchHelixClient` | Scoped | Composes the 26 category sub-clients (pure accessor). |
| `ITwitchChannelsApi` | `TwitchChannelsApi` | Scoped | Uses `HttpClient("twitch-helix")`, resolver, limiter. |
| `ITwitchModerationApi` | `TwitchModerationApi` | Scoped | |
| `ITwitchSubscriptionsApi` | `TwitchSubscriptionsApi` | Scoped | |
| `ITwitchTokenResolver` | `TwitchTokenResolver` | Scoped | Reads `IntegrationConnections`/`IntegrationTokens`; refreshes via `ITwitchAuthService`. |
| `ITwitchRateLimiter` | `TwitchRateLimiter` | Singleton | In-memory per-token buckets in every profile. **Design intent, unbuilt:** a SaaS `DistributedTwitchRateLimiter` over `IRateLimiter` (`scaling-qos.md` §4.2) — `helix:app` global bucket (720/60s) + per-channel `helix:ch:{id}` sub-budget. |
| `ITwitchEventSubConduitsApi` | `TwitchEventSubConduitsApi` | Scoped | Registered beside the façade clients but not exposed by `ITwitchHelixClient` (§3.4b). |
| `ITwitchAppTokenProvider` | `TwitchAppTokenProvider` | Singleton | Mints and caches the client-credentials app token; `Invalidate()` after a 401. |
| _(retired)_ `ITwitchApiService` | — | — | Deleted. Every caller targets the granular sub-clients directly; no shim. |

**Deployment-profile adapter variants:** the Helix `HttpClient` is profile-agnostic, and today so is the rate limiter: every profile binds the in-process `TwitchRateLimiter`. **Design intent, unbuilt:** on a multi-node SaaS deployment `ITwitchRateLimiter` would bind a `DistributedTwitchRateLimiter` that delegates to the distributed `IRateLimiter` (`scaling-qos.md` §4.2) — a global `helix:app` bucket (720/60s) and a per-channel `helix:ch:{id}` fair sub-budget — so all nodes share one Helix quota. The contract already allows it; sub-clients are unaware which limiter is bound.

---

## 8. Dependencies

Stack-doc libs used by this subsystem (all 2nd-party / in-box except none 3rd-party — the deliberate "hand-rolled core" decision, twitch-rebuild §"Twitch integration"):

| Lib | Party | Use here |
|---|---|---|
| `System.Net.Http` + `IHttpClientFactory` (in-box .NET 10) | 1st | The Helix `HttpClient`, named `"twitch-helix"`. |
| `Microsoft.Extensions.Http.Resilience` 10.7.0 (+ transitive Polly 8.7.0) | 2nd | Retry / circuit-breaker / timeout pipeline — the existing `AddTwitchResilienceHandler`. **No hand-rolled breaker.** |
| `System.Threading.RateLimiter` (in-box .NET 10 BCL) | 1st | Per-token adaptive buckets in `TwitchRateLimiter`. |
| `Newtonsoft.Json` | (app-JSON convention) | App-side `[VC:JSON]` (`IntegrationConnections.Scopes`, `Channels.Tags`) read/write via the EF `ValueConverter`. **The Helix records deserialize via the transport's `snake_case` naming policy** (no per-property annotations, no codegen). |
| _(none — no codegen)_ | — | The Helix records are **hand-written** per category in `Dtos/Twitch{Category}Dtos.cs` (§4); there is no NSwag/NJsonSchema step and no separate wire-DTO layer. |
| EF Core 10 + provider (Npgsql / SQLite via DI adapter) | 2nd / 3rd | `IntegrationConnections` (scope reads in `TwitchTokenResolver`), `Channels` (tenant → Twitch id resolution) and `ChannelMissingScope` (written by `MissingScopeRecordingHandler`) access. `TwitchSubscribers` / `TwitchFollowers` are unbuilt (§1). |
| `Microsoft.Extensions.Logging` `ILogger` + `[LoggerMessage]` | 2nd | Structured logs; **token/PII scrubbed** (PII discipline, logging decision). |
| `NomNomzBot.Domain.Interfaces.IEventBus` (in-process) | 1st | Emits the §2 domain events. |

**Net new dependency for this subsystem: zero** (resilience handler already referenced). Confirms the stack doc's "Net new deps: one (MS.Http.Resilience)" — already present.

---

## 9. Decisions (resolved)

Two implementation conventions are fixed here so the owner codes first-try:

1. **Required-scope map location.** The per-method scope requirements (e.g. `GetSubscriberCountAsync` → `channel:read:subscriptions`, `GetChattersAsync` → `moderator:read:chatters`) are codified as the static `TwitchScopes` constants class (`Application/Contracts/Twitch/TwitchScopes.cs`) plus the `[RequiresTwitchScope]` attribute on each sub-client method, reflected into `TwitchScopeRegistry` and the `FeatureScopeMap` (§3.6); the §5 diagnostics service consults the same map. Single source of truth; no per-call string literals. (The `TwitchScopeRequirements` lookup class of the original design was not built.) Each entry carries a **progressive** flag: base-grant scopes are requested at connect; progressive scopes (e.g. `moderator:read:chatters`) are requested only when the dependent feature is enabled — the diagnostics matrix surfaces a missing progressive scope as "feature-gated", not an error.
2. **`Guid` ↔ `TwitchChannelId` resolution.** Public methods take `Guid broadcasterId`; the sub-clients resolve to `TwitchChannelId` via `Channels` (cached through `ICacheService`) before building the Helix URL. `GetUsersByIdsAsync`/`GetUsersByLoginsAsync`/`SearchCategoriesAsync`/`GetModeratedChannelsAsync` take raw Twitch ids because their subject is not necessarily a local tenant. This split is intentional and matches the schema's "Twitch ids are indexed attributes, `BroadcasterId` is `Guid`" rule.

---

## 10. Test doubles & fixtures

**Principle: no test hits live Twitch — CI is hermetic.** Helix/EventSub/chat are faked at **two seams**: the Helix sub-client / `ITwitchHelixTransport` / `IChatProvider` interface boundary (for tests of *consumers* of Twitch and of a sub-client's orchestration) and the `HttpMessageHandler` boundary (for tests of the *real client's* envelope parsing and rate-limit handling). This is the Twitch-specific complement to the stack doc's testing decision (`2026-06-16-stack-and-dependencies.md` §"Testing / quality"): `Mvc.Testing` `WebApplicationFactory<Program>` for full-stack security tests, **SQLite + in-memory adapters as the default integration DB**, Testcontainers only for the SaaS RLS/pub-sub subset. All doubles below live in the **test projects** (`server/tests/...`), never in a production assembly. The doubles listed are the ones that exist; names from the original design that were never written are marked.

### 10.1 Seam fakes — for tests of Twitch *consumers* and of sub-client orchestration

There is **no** per-sub-client `Fake<X>Api` family (`FakeTwitchChannelsApi` and its siblings were not built). The shipped doubles (all under `server/tests/NomNomzBot.Infrastructure.Tests/`):

| Double | Path | Seam and use |
|---|---|---|
| `CapturingHelixTransport : ITwitchHelixTransport` | `Platform/Transport/Helix/SubClients/Fakes/SubClientFakes.cs` | Records `LastRequest` and every built `TwitchHelixRequest` (verb, path, auth mode, query, body) and returns pre-seeded canned results (`SingleResult`, `ListResult`, `PageResult`, `SendResult`, a `SendResults` queue for a first-fail-then-succeed flow). Every `Twitch*ApiTests` sub-client test uses it. |
| `StubIdentityResolver`, `StubScopeTokenResolver : ITwitchTokenResolver` | same file | A known tenant → Twitch id map; a token resolver that grants exactly the scopes it was built with, so the per-method scope pre-check and `missing_scope` path are asserted. |
| `FakeTwitchTokenResolver : ITwitchTokenResolver` | `Platform/Transport/Helix/FakeTwitchTokenResolver.cs` | Token resolution for the transport-level tests. |
| `CapturingEventBus : IEventBus` | `Platform/Transport/Helix/CapturingEventBus.cs` | Captures the published `TwitchHelix*Event`s so a test asserts the emitted event, not just the return value. |
| `FakeTwitchConduits : ITwitchEventSubConduitsApi` | `Platform/Eventing/FakeTwitchConduits.cs` | An in-memory conduit and shard store for the shard coordinator and handover tests. |
| `SpyChatProvider`, `RecordingChatProvider : IChatProvider` | test-local classes in the chat and handler tests | Record outbound sends so chat-send actions are verified without a socket. |

The fakes return canned app-facing records (the §4 records, with a `Guid` tenant argument), so a test asserts the consumer's resulting **state change / emitted events / side effects**, not Twitch I/O.

### 10.2 Wire-level tests — for the *real* sub-client and transport internals

`RecordingHelixHandler : HttpMessageHandler` (`Platform/Transport/Helix/RecordingHelixHandler.cs`) sits at the wire seam. It records every outgoing request (so a test asserts the `Client-Id` and `Authorization` actually sent) and replays a scripted queue of `Func<HttpResponseMessage>` responses, so a test drives `401` → refresh-and-retry, `429` → reset, `5xx` → retry, and envelope parsing. It backs `TwitchRateLimiterTests`, `TwitchRateLimitHandlerTests` and `TwitchResilienceTests`; there is no network and no live credential.

- **No committed fixture folder.** The design's `tests/Fixtures/Helix/*.json` and `StubHelixHandler` were not built: each test supplies its response body inline as a JSON string, using public-shape sample data only (no tokens, client ids, secrets or real viewer data — consistent with "no fake/seed community data": these are response-shape samples for client parsing, not seeded application data).
- **Rate-limit replay.** The scripted responses carry `Ratelimit-Limit` / `Ratelimit-Remaining` / `Ratelimit-Reset` headers (and, for the throttle path, a `429` with `Retry-After`), so a test asserts `TwitchRateLimitHandler` → `ITwitchRateLimiter.Observe(...)` adapts the bucket and that a `TwitchHelixRateLimitedEvent` (§2) is published on a hard `429`. The `TwitchAuthHeaderHandler` and the `401` → single refresh-and-retry → `TwitchHelixReauthRequiredEvent` path are covered the same way.

### 10.3 EventSub — dispatcher and transport tests

There is **no** `FakeEventSubSource` class. Event-driven behavior is tested by building an `EventSubNotification` and driving the real `INotificationDispatcher` directly (`NotificationDispatcherTests`, the translator tests under `Platform/Eventing/Translators/`, and the handler tests in `Platform/Eventing/EventHandlers/`), so the real dedupe → journal → `IEventBus` fan-out path runs; the test then asserts the resulting domain events and subsystem state. Transport behavior (`TwitchEventSubSessionLifecycleTests`, `TwitchEventSubReconnectTests`, `WebSocketEventSubTransportTests`) and the conduit handover (`TwitchEventSubConduitHandoverTests`, `EventSubConduitShardCoordinatorTests`, `ConduitModeRegistrationTests`) are covered in the same folder with `FakeTwitchConduits`. Cross-reference **twitch-eventsub.md** §3.1 (`IEventSource` seam), §3.4 (dispatcher), §4.1 (`EventSubNotification`).

### 10.4 Binding summary

| Test target | Seam | Double |
|---|---|---|
| A **sub-client's** orchestration (URL, auth mode, scope pre-check, result mapping) | `ITwitchHelixTransport` | `CapturingHelixTransport` + `StubScopeTokenResolver` / `StubIdentityResolver` (§10.1) |
| Twitch **consumers** (followage, sub count, send-message, pipeline actions) | `IChatProvider` / the consumed service interface | `SpyChatProvider` / `RecordingChatProvider` and test-local stubs (§10.1) |
| **Real client internals** (envelope parsing, `Ratelimit-*` adaptation, `401`/`429`/`5xx` handling) | `HttpMessageHandler` on `HttpClient("twitch-helix")` | `RecordingHelixHandler` with inline bodies (§10.2) |
| **Event-driven** subsystem behavior | `INotificationDispatcher.DispatchAsync` | real dispatcher fed a built `EventSubNotification`; `FakeTwitchConduits` for conduits (§10.3) |

No path in this matrix performs a live Twitch request; the suite is fully deterministic and offline.

---

<!-- merged-from: design/spec/pronouns.md | last change 2026-10-29 -->

# Interface Specification — Pronoun Provider Integration

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth (verified live 2026-06-23):** alejo.io Twitch pronouns **v1 API** — base `https://api.pronouns.alejo.io/v1`, open/no-auth, CORS `*`; catalog `GET /pronouns` → object keyed by id, each `{ name, subject, object, singular }` (13 ids: `hehim`, `sheher`, `theythem`, `any`, `other`, …); per-user `GET /v1/users/{login}` → `{ channel_id, channel_login, pronoun_id, alt_pronoun_id|null }`, **`404 not_found`** when unset/unknown; `Cache-Control: max-age=3600` (per-user cache ~1h, catalog near-static). Display combine: `alt=null` → (`singular`? `subject` : `subject/object`); `alt` set → `subject(primary)/subject(alt)` (e.g. `sheher`+`theythem` → "She/They"). Corpus: locked schema R.1 `Pronouns` (curated grammar lookup) + `Users.PronounId`/`PronounManualOverride` (A.1); `commands-pipelines.md` (§6.3.1 pronoun-helper grammar engine — ported from the legacy bot's `TemplateHelper`); `gdpr-crypto.md` (special-category consent `pronoun_special_category`, erasure null-out); `platform-conventions.md` (`ICacheService`, `IRunOnceGuard`, `IDeploymentProfileService`); `scaling-qos.md` (`IRateLimiter`, `HttpEgressAllowlist`). Legacy parity: `C:\Projects\StoneyEagle\nomercy-bot` `PronounService` (`LoadPronouns` + `GetUserPronoun`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; secrets/PII per `gdpr-crypto.md`.

> **Why.** Pronouns are already first-party where it's hard: the `Pronouns` lookup (R.1, richer grammar than any provider — possessive determiner/pronoun, gendered-term, smart-alternation), `Users.PronounId`, and the grammar `TemplateHelper` (`{{user.subject}}`, `{{user.possessive}}`, …) are all specced. The **only** missing piece is the thin provider that **auto-populates** a viewer's `PronounId` from alejo.io (the legacy `PronounService`). This spec adds that — as a pluggable `IPronounProvider` (alejo shipped; another provider is a new impl bound at the DI registration), with v1's primary+alt support and a `{{user.pronouns}}` display badge. R.1 stays the curated source of grammar; the provider only fills in *which* pronoun each viewer chose.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Pluggable `IPronounProvider`; ship `AlejoPronounProvider`.** alejo.io v1, open/no-auth, called through the named `AlejoHttpClient` (Polly resilience handler: 10 s per-attempt timeout + retries). One provider is bound (`IPronounResolutionService` takes a single `IPronounProvider`); a second provider is a new impl swapped in at its DI registration, no engine edit. |
| D2 | **R.1 stays the source of grammar; `PronounSeeder` keeps it current.** At boot (`ISeeder`, Order 10) `PronounSeeder` fetches the alejo catalog through `IAlejoPronounClient.FetchAsync` and upserts R.1 by natural key `Name` (the slash form, e.g. `they/them`) — a re-run updates changed rows and adds new ones, never duplicates, never deletes. A failed or empty fetch upserts a bundled fallback so the table is never empty; the combination pronouns (`he/they`, `she/they`, `he/she`) always come from the bundle because alejo does not list them (their `Key` is null). The alejo id (`sheher`, `theythem`, …) **is** the R.1 `Key`. |
| D3 | **Per-viewer resolve is lazy, cached, and respects manual override.** On a viewer's chat activity (the existing chat path, debounced), if there's no fresh cached pronoun **and** `Users.PronounManualOverride = false`, the provider resolves `GET /users/{login}` → maps `pronoun_id`→`Users.PronounId`, `alt_pronoun_id`→`Users.AltPronounId`. Cooldown-gated per viewer through `IMemoryCache` (`pronoun:resolve:{userId}`, **24 h**): the key is set *before* the lookup, so a concurrent chat burst races into one call and a 404/failed lookup is cooldown-cached exactly like a hit (unset chatters are not re-queried for 24 h). 404 ⇒ pronoun stays null ⇒ the neutral they/them grammar fallback (see §4) — no behavior change. A provider key with no R.1 row is logged at debug and skipped. There is no per-channel rate limiter; the cooldown is the throttle. |
| D4 | **Primary drives grammar; primary+alt drive the display badge.** Sentence rendering (`{{user.subject}}` etc.) uses the **primary** `PronounId` exactly as today (you cannot grammatically alternate two pronoun sets mid-sentence — the legacy bot stored one, this preserves that). The helper **`{{user.pronouns}}`** renders the badge through `UserPronounDisplay.Format(primary, alt)`: `subject(primary)/subject(alt)` when alt is set, else the primary pronoun's own `Name`; see §4. |
| D5 | **Self-service + special-category.** A user may set their own pronoun in our dashboard (sets `PronounId`/`AltPronounId`; `ManualOverride=true` suppresses provider overwrite). `PronounId` **and** `AltPronounId` are `[PII-S9]` (GDPR Art. 9) — both are nulled on erasure (`ErasureService`). `ConsentService` carries the `pronoun_special_category` purpose, but `PronounSelfService` and `PronounResolutionService` do not consult it: a self-service write is the user's own explicit act, and this spec changes no consent model. |
| D6 | **Schema delta: `Users.AltPronounId` (A.1) only** — `int?` FK→`Pronouns.Id` (`Pronouns.Id` is `int`, as is `Users.PronounId`), nullable, `[PII-S9]`. No new table (per-viewer value lives on `Users`; the resolve cooldown lives in `IMemoryCache`). One new template helper in `commands-pipelines.md`. |

---

## 1. Entities

No new table. One column added to **`Users` (A.1)**:

| Table | Schema ref | Change | Field (type) |
|---|---|---|---|
| **`Users`** | **A.1 (column add)** | add | `AltPronounId int?` — FK→`Pronouns.Id` (`int`), Null, Index. **[PII-S9]** secondary pronoun (alejo `alt_pronoun_id`); drives the display badge's second half only. Nulled on erasure (with `PronounId`). |

`Pronouns` (R.1) and `Users.PronounId`/`PronounManualOverride` are **referenced, not owned** here (existing). The per-viewer resolve cooldown is an `IMemoryCache` entry `pronoun:resolve:{userId}` (24 h); no DB timestamp.

---

## 2. Domain events

None. Pronoun resolution mutates `Users` in place (idempotent, cache-gated); it is not an activity worth an event. Self-service edits are ordinary CRUD.

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.Identity.Services` (interfaces, plus the `PronounCatalogEntry` / `ResolvedPronounRef` records); DTOs `UserPronounDto` / `SetPronounRequest` in `NomNomzBot.Application.Identity.Dtos` (`UserDtos.cs`). Impls: `AlejoPronounProvider` + `AlejoPronounClient` in `NomNomzBot.Infrastructure/Identity/Providers/`, `PronounResolutionService` + `PronounSelfService` in `NomNomzBot.Infrastructure/Identity/Services/`. The service methods return plain values / nullable DTOs, not `Result<T>`.

```csharp
// Thin alejo v1 HTTP client (best-effort: never throws, null on any transport/status/parse failure).
public interface IAlejoPronounClient
{
    Task<IReadOnlyList<PronounRecord>?> FetchAsync(CancellationToken ct = default);                 // GET /v1/pronouns -> id-keyed catalog
    Task<AlejoUserPronoun?> LookupUserAsync(string twitchLogin, CancellationToken ct = default);   // GET /v1/users/{login}; null on 404/failure
}

// Pluggable provider over the client (alejo shipped).
public interface IPronounProvider
{
    string Name { get; }   // "alejo"
    Task<IReadOnlyDictionary<string, PronounCatalogEntry>?> GetCatalogAsync(CancellationToken ct = default);  // null = provider unreachable
    Task<ResolvedPronounRef?> LookupAsync(string twitchLogin, CancellationToken ct = default);                 // null = 404 / unset / failure
}

// Resolve (cooldown-gated) and persist Users.PronounId/AltPronounId for a viewer; idempotent; skips manual-override.
public interface IPronounResolutionService
{
    Task ResolveAndApplyAsync(Guid userId, string twitchLogin, CancellationToken ct = default);
}

// Self-service over the caller's own User identity (global, not tenant-scoped). null = no such user.
public interface IPronounSelfService
{
    Task<UserPronounDto?> GetAsync(Guid userId, CancellationToken ct = default);
    Task<UserPronounDto?> SetAsync(Guid userId, SetPronounRequest request, CancellationToken ct = default);
}

public sealed record PronounRecord(string Subject, string Object, bool Singular, string Key);
public sealed record AlejoUserPronoun(string PronounId, string? AltPronounId);
public sealed record PronounCatalogEntry(string Key, string Subject, string Object, bool Singular, string Name);
public sealed record ResolvedPronounRef(string PronounKey, string? AltPronounKey);
public sealed record UserPronounDto(int? PronounId, string? PronounName, string? PronounBadge, int? AltPronounId, string? AltPronounName, bool ManualOverride);
public sealed record SetPronounRequest   // init-only properties
{
    public int? PronounId { get; init; }       // null = leave unchanged, 0 = clear
    public int? AltPronounId { get; init; }    // null = leave unchanged, 0 = clear
    public bool? ManualOverride { get; init; } // true pins the choice against provider overwrite
}
```

`AlejoPronounProvider` derives each catalog entry's `Name` from the alejo `subject`/`object` (`subject` alone when they match, else `subject/object`); the resolved `pronoun_id`/`alt_pronoun_id` map to R.1 `Key`s inside `PronounResolutionService`. `SetAsync` clears back to provider-managed by sending `0` ids with `ManualOverride=false`.

**Chat path — `PronounHydrationHandler`** (`NomNomzBot.Infrastructure/Chat/EventHandlers/`, `IEventHandler<ChatMessageReceivedEvent>`). On each chat message it returns early for an empty broadcaster/user id and for **any non-Twitch provider** (alejo is keyed by Twitch logins; other platforms have no pronoun source). Otherwise it `GetOrCreateAsync`s the chatter's `User` row, then calls `ResolveAndApplyAsync(viewerUserId, login)`. Failures are logged at debug and never break chat ingest.

**Profile backfill — `UserProfileHydrationService`** (`NomNomzBot.Infrastructure/Identity/Jobs/`, a `BackgroundService`). The bare `User` row a chatter gets on first message carries only id/login/display name; this worker (every 2 min, gated on `IPlatformBotReadinessGate`) re-reads never-hydrated or 12 h-stale profiles from Helix Get Users (100 ids per call, at most 300 users per tick) and writes avatar, rename, broadcaster type, description and account age. It does not touch pronouns; it fills the `User` rows the pronoun path creates so chat and the community page render real avatars.

**Pipeline action — `set_pronoun`** (`SetPronounAction`, `ICommandAction`, `NomNomzBot.Infrastructure/Identity/PipelineActions/`; category `pipeline.category.identity`): fields `username` (Twitch user; `@mention` accepted) and `pronoun` (an R.1 `Name` such as `they/them`, case-insensitive, or `clear`/`reset`). It resolves the target through Helix + `IUserService.GetOrCreateAsync`, then `IPronounSelfService.SetAsync` with `ManualOverride=true` (or a `0`/`0`/`false` clear). An unknown pronoun fails with the list of available names, an unknown user fails with a not-found message. Its usage string is `!setpronoun <username> <pronoun|clear>`.

---

## 4. Template helper

Registered in `TemplateHelperRegistry`, resolved by `TemplateResolver`, in the `commands-pipelines.md` §6.3.1 pronoun-helper block:

- **`{{user.pronouns}}`** → the display badge from `UserPronounDisplay.Format(user.Pronoun, user.AltPronoun)` (one function shared with the dashboard hub enrichment, so both surfaces render identically): with an alt set, `subject(primary)/subject(alt)` in lowercase (`she/they` for `sheher` + `theythem`); with no alt, the primary pronoun's own `Name` (`he/him`, `they/them`); when the viewer has **no** primary pronoun, the variable is left **unset** (no neutral badge is invented). There is no `{{target.pronouns}}` helper.
- **Grammar helpers** — `{{subject}}`, `{{object}}`, `{{possessive}}`, `{{presentTense}}`, `{{pastTense}}`, `{{genderedTerm}}` (bare: mirror the `@mention` target when one is present, else the triggering user), plus explicit `{{user.*}}` and `{{target.*}}` forms — key off the **primary** `PronounId` only (D4). A missing user/target or a viewer with no pronoun gets the universal fallback `they` / `them` / `their` / `are` / `were` / `person`, so a placeholder never renders raw. A viewer whose primary pronoun is an open choice (`any/all`, `other/ask`) gets the **name** where a pronoun would go (`{{subject}}`/`{{object}}` = name, `{{possessive}}` = `name's`, verbs singular, `person`), never a guessed `they`; the name keeps its own capitals even in `{{Subject}}` (Stoney, 2026-10-29).

---

## 5. REST surface

Controller `PronounsController`, `[Route("api/v{version:apiVersion}/pronouns")]`. The self-service endpoints act on the **caller's own global `Users` row** (not tenant-scoped). `GET /system/pronouns` (`SystemController`, anonymous) returns the same catalogue as `{Id, Name, Subject, Object}`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/catalog` | — | `StatusResponseDto<IEnumerable<PronounCatalogDto>>` (`Id`, `Name`, `Subject`, `Object`, `Key`), ordered by `Name` | `[AllowAnonymous]` (the participant Me screen shows pronouns before login) |
| GET | `/me` | — | `StatusResponseDto<UserPronounDto>`; `404` when the user row is missing | `[Authorize]` (any signed-in user) |
| PUT | `/me` | `SetPronounRequest` (`PronounId?`, `AltPronounId?`, `ManualOverride?`) | `StatusResponseDto<UserPronounDto>`; `404` when the user row is missing | community / Everyone · `pronouns:self:write` |

Seeded in `ActionDefinitionSeeder`: **`pronouns:self:write`** (community plane, Everyone, `Low` — a user editing their own pronoun/override). It is the only pronoun action key; the catalog and `GET /me` need no key.

---

## 6. DI & testing

Registered inline in `NomNomzBot.Infrastructure/DependencyInjection.cs` (there is no `Pronouns/DependencyInjection.cs` and no `AddPronouns()`): `IAlejoPronounClient`→`AlejoPronounClient` (Singleton) with the named `AlejoHttpClient` (30 s ceiling + `AddAlejoResilienceHandler()`); `IPronounProvider`→`AlejoPronounProvider` (Singleton); `IPronounResolutionService`→`PronounResolutionService` (Scoped); `IPronounSelfService`→`PronounSelfService` (Scoped). `PronounSeeder` is an `ISeeder`; `PronounHydrationHandler` (`IEventHandler<ChatMessageReceivedEvent>`), `UserProfileHydrationService` (hosted worker) and `SetPronounAction` (`ICommandAction`) are auto-discovered by their registries. The chat path invokes `ResolveAndApplyAsync` (cooldown-gated).

**Tests (prove behavior):** a `200` lookup for a viewer maps `pronoun_id`/`alt_pronoun_id` to the right R.1 `Key`s and persists `Users.PronounId`/`AltPronounId`, and a second chat within the 24 h cooldown performs **no** HTTP call; a `404` leaves both null and the resolver still consumed the cooldown, so the grammar helpers render the they/them fallback; a viewer with `PronounManualOverride=true` is **never** overwritten by the provider; a provider key with no R.1 row is skipped with no write; `{{user.pronouns}}` renders `she/they` for `sheher`+`theythem`, `he/him` for `hehim` alone, and stays unset when no primary pronoun exists, while `{{user.subject}}` still resolves from the **primary** only; `PronounSeeder` upserts by `Name` without duplicating or deleting and falls back to the bundle when the fetch fails; `SetAsync` sets the pronoun and clears back to provider-managed on `0`/`0`/`false`; `PronounHydrationHandler` does nothing for a non-Twitch message; `set_pronoun` writes the target's pronoun with `ManualOverride=true` and rejects an unknown pronoun name.

---

## 7. Decisions (resolved)

Pluggable `IPronounProvider`, alejo v1 shipped (D1); R.1 seeded and kept current from the alejo catalog by `PronounSeeder` (D2); lazy per-viewer resolve with a 24 h `IMemoryCache` cooldown + manual override + 404-as-unset, Twitch chat only (D3); primary drives grammar, primary+alt drive the `{{user.pronouns}}` badge (D4); self-service set, both pronoun columns nulled on erasure (D5); schema delta `Users.AltPronounId` (`int?`) only + one template helper, no new table (D6); `set_pronoun` action for moderator-set pronouns.

---

<!-- merged-from: design/2026-06-16-twitch-rebuild.md | last change 2026-09-30 -->

# Twitch API + EventSub Rebuild — Design (implemented; see `spec/`)

Source: design dialogue 2026-06-16 (decisions via Q&A) + the twitch-rebuild-architecture notes. Scope: rebuild the Twitch integration to cover ~144 Helix endpoints + ~74 EventSub events, multi-platform-ready (Kick / YouTube / X Live as sibling platform connections — PRODUCT-ALIGNMENT D1/D3).

## Client surface
- **Grouped sub-clients by domain**, mapping to the ~30 Helix OpenAPI tags: `helix.Channels.GetInfo(...)`, `helix.Moderation.Ban(...)`, `helix.Streams.x(...)`. Discoverable via IntelliSense, ~5 endpoints per group.
- Each method is thin: build request → send through the shared HTTP pipeline (auth + rate limit + retry) → map response DTO. Returns `Result<T>`.
- A top-level `ITwitchHelixClient` exposes the sub-clients.

## Codegen
- DTOs are hand-written per domain in `Application/Contracts/Twitch/Dtos`; no generator.

## Rate limiting
- **Adaptive limiter** reading `Ratelimit-Limit / Ratelimit-Remaining / Ratelimit-Reset` from each response; throttle proactively, **queue + exponential backoff on 429**.
- Per-token buckets (Helix limits are per app/user token). Priority/fairness so background polls don't starve user-triggered calls.

## EventSub transport (deployment-mode split)
- **Conduit mode** uses WebSocket shards and is opt-in (`EventSub:Conduits:Enabled`); a webhook shard transport is not built.
- **Default:** WebSocket EventSub (`wss://eventsub.wss.twitch.tv/ws`) — no public URL; reconnect w/ backoff, re-subscribe on reconnect.
- **Shared, transport-agnostic subscription layer:** one subscription registry/model; the transport is an adapter. Same `IEventSource` seam as the event-bus adapter.

## Multi-platform readiness
- **Superseded by D1 (one channel, many platforms) — `SHORTCOMINGS-EXECUTION-PLAN.md` Tier 6.1.** The original YAGNI-seams stance (introduce `IChatPlatform` / `IEventSource` / `IPlatformApi` only where Kick/YouTube diverge; Twitch as the concrete first impl) is replaced: each platform is a `PlatformConnection` under the one channel, and the seams are built per platform as decided scope.

## Auth / scopes
- **Progressive scopes** — request a scope only when the feature needing it is enabled. The client checks scope before a call and surfaces a clear "needs scope X" result.
- Token refresh handled by the auth layer (OpenIddict-backed); the Helix client just asks for a valid token.

## Resilience
- `Result<T>` over exceptions; typed Twitch error mapping; retries with backoff (transient + 429); circuit-breaker on sustained failure.

---

<!-- merged-from: design/ledgers/eventsub-fixtures-vs-docs.md | last change 2026-10-07 -->

# EventSub test fixtures vs the Twitch event reference tables

62 match, 14 fixed, 0 open. Every one of the 76 fixtures carries every required field of its event table and no field the table lacks.

Authority: the field tables of the Twitch EventSub reference page (event objects). The notification examples on the subscription types page are NOT the authority: they are wrong for some events (automod settings update wraps the event in data[], automod message update has a top-level fragments object).

Source of the fixtures: `server/src/NomNomzBot.Infrastructure/DevPlatform/EventSamplePayloads.cs` (dictionary `ByWireName`).

Pinned by: `server/tests/NomNomzBot.Infrastructure.Tests/DevPlatform/EventSampleFieldCoverageTests.cs`. Its table is built from the reference field tables. Three checks: every fixture has a table; every required path is present; no fixture path is absent from the table.

Method: each fixture is matched by subscription type and version to its event table. Shared objects (such as `message`, `badges`, `bits_voting`) are expanded inline. Paths are dotted and arrays are transparent. A child path counts as required only when its parent object exists in the fixture: variant objects Twitch does not use are sent as null, so their children are not demanded. A field is optional when the table says optional, null, or only-when.

Line format: `wire name` | Twitch subscription type | version | status | event table anchor.

- `chat.cleared` | channel.chat.clear | v1 | matches | #channel-chat-clear-event
- `chat.message` | channel.chat.message | v1 | matches ; optional fields not in the fixture (variant or end-only): is_source_only, message.fragments.gif | #channel-chat-message-event
- `chat.message.deleted` | channel.chat.message_delete | v1 | matches | #channel-chat-message-delete-event
- `chat.notification` | channel.chat.notification | v1 | fixed: added resub.sub_tier, resub.is_prime; removed chatter_user_login, resub.sub_plan ; optional fields not in the fixture (variant or end-only): message.fragments.cheermote, message.fragments.emote, message.fragments.mention | #channel-chat-notification-event
- `chat.settings.updated` | channel.chat_settings.update | v1 | matches | #channel-chat-settings-update-event
- `chat.shared.chat.began` | channel.shared_chat.begin | v1 | matches | #channel-shared-chat-session-begin-event
- `chat.shared.chat.ended` | channel.shared_chat.end | v1 | matches | #channel-shared-chat-session-end-event
- `chat.shared.chat.updated` | channel.shared_chat.update | v1 | matches | #channel-shared-chat-session-update-event
- `chat.user.message.held` | channel.chat.user_message_hold | v1 | fixed: removed message.fragments[].type, .mention | #channel-chat-user-message-hold-event
- `chat.user.message.updated` | channel.chat.user_message_update | v1 | fixed: removed message.fragments[].type, .mention | #channel-chat-user-message-update-event
- `chat.user.messages.cleared` | channel.chat.clear_user_messages | v1 | matches | #channel-chat-clear-user-messages-event
- `chat.whisper.received` | user.whisper.message | v1 | matches | #whisper-received-event
- `community.charity.campaign.progress` | channel.charity_campaign.progress | v1 | matches | #charity-campaign-progress-event
- `community.charity.campaign.started` | channel.charity_campaign.start | v1 | fixed: removed broadcaster_user_id (the table uses broadcaster_id) | #charity-campaign-start-event
- `community.charity.campaign.stopped` | channel.charity_campaign.stop | v1 | matches | #charity-campaign-stop-event
- `community.charity.donation` | channel.charity_campaign.donate | v1 | matches | #charity-donation-event
- `community.follow` | channel.follow | v1 | matches | #channel-follow-event
- `community.goal.began` | channel.goal.begin | v1 | matches ; optional fields not in the fixture (variant or end-only): ended_at, is_achieved | #goals-event
- `community.goal.ended` | channel.goal.end | v1 | matches | #goals-event
- `community.goal.progress` | channel.goal.progress | v1 | matches ; optional fields not in the fixture (variant or end-only): ended_at, is_achieved | #goals-event
- `community.hype.train.began` | channel.hype_train.begin | v2 | matches | #hype-train-begin-event
- `community.hype.train.ended` | channel.hype_train.end | v2 | matches | #hype-train-end-event
- `community.hype.train.progress` | channel.hype_train.progress | v2 | matches | #hype-train-progress-event
- `community.poll.began` | channel.poll.begin | v1 | matches | #channel-poll-begin-event
- `community.poll.ended` | channel.poll.end | v1 | matches | #channel-poll-end-event
- `community.poll.progress` | channel.poll.progress | v1 | matches | #channel-poll-progress-event
- `community.prediction.began` | channel.prediction.begin | v1 | fixed: added outcomes[].top_predictors (empty before any prediction) | #channel-prediction-begin-event
- `community.prediction.ended` | channel.prediction.end | v1 | matches | #channel-prediction-end-event
- `community.prediction.locked` | channel.prediction.lock | v1 | matches | #channel-prediction-lock-event
- `community.prediction.progress` | channel.prediction.progress | v1 | matches | #channel-prediction-progress-event
- `identity.user.updated` | user.update | v1 | matches | #user-update-event
- `moderation.action.taken` | channel.moderate | v2 | fixed: added source_broadcaster_user_id, source_broadcaster_user_login, source_broadcaster_user_name (null outside shared chat) ; optional fields not in the fixture (variant or end-only): warn | #channel-moderate-event-v2
- `moderation.auto.mod.message.held` | automod.message.hold | v1 | fixed: added category, level; removed automod{category, level, boundaries}, blocked_term, reason, message.fragments[].type | #automod-message-hold-event
- `moderation.auto.mod.message.updated` | automod.message.update | v1 | fixed: removed top-level fragments{emotes, cheermotes}; message.fragments is now an array of {text, emote, cheermote} | #automod-message-update-event
- `moderation.auto.mod.settings.updated` | automod.settings.update | v1 | fixed: removed the data[] wrapper (the event is flat) | #automod-settings-update-event
- `moderation.auto.mod.terms.updated` | automod.terms.update | v1 | matches | #automod-terms-update-event
- `moderation.moderator.added` | channel.moderator.add | v1 | matches | #channel-moderator-add-event
- `moderation.moderator.removed` | channel.moderator.remove | v1 | matches | #channel-moderator-remove-event
- `moderation.shield.mode.began` | channel.shield_mode.begin | v1 | matches ; optional fields not in the fixture (variant or end-only): ended_at | #shield-mode
- `moderation.shield.mode.ended` | channel.shield_mode.end | v1 | matches ; optional fields not in the fixture (variant or end-only): started_at | #shield-mode
- `moderation.suspicious.user.message` | channel.suspicious_user.message | v1 | matches | #channel-suspicious-user-message-event
- `moderation.suspicious.user.updated` | channel.suspicious_user.update | v1 | matches | #channel-suspicious-user-update-event
- `moderation.unban.request.created` | channel.unban_request.create | v1 | matches | #channel-unban-request-create-event
- `moderation.unban.request.resolved` | channel.unban_request.resolve | v1 | fixed: added moderator_id, moderator_login, moderator_name; removed moderator_user_id, moderator_user_login, moderator_user_name | #channel-unban-request-resolve-event
- `moderation.user.banned` | channel.ban | v1 | matches | #channel-ban-event
- `moderation.user.timed.out` | channel.ban | v1 | matches | #channel-ban-event
- `moderation.user.unbanned` | channel.unban | v1 | matches | #channel-unban-event
- `moderation.vip.added` | channel.vip.add | v1 | matches | #channel-vip-add-event
- `moderation.vip.removed` | channel.vip.remove | v1 | matches | #channel-vip-remove-event
- `moderation.warning.acknowledged` | channel.warning.acknowledge | v1 | matches | #channel-warning-acknowledge-event
- `moderation.warning.sent` | channel.warning.send | v1 | matches | #channel-warning-send-event
- `rewards.automatic.reward.redeemed` | channel.channel_points_automatic_reward_redemption.add | v2 | matches | #channel-points-automatic-reward-redemption-add-v2-event
- `rewards.bits.used` | channel.bits.use | v1 | matches | #channel-bits-use-event
- `rewards.cheer` | channel.cheer | v1 | matches | #channel-cheer-event
- `rewards.custom.power.up.redeemed` | channel.custom_power_up_redemption.add | v1 | matches | #channel-custom-power-up-redemption-add-event
- `rewards.gift.subscription` | channel.subscription.gift | v1 | matches | #channel-subscription-gift-event
- `rewards.new.subscription` | channel.subscribe | v1 | matches | #channel-subscribe-event
- `rewards.resubscription` | channel.subscription.message | v1 | matches | #channel-subscription-message-event
- `rewards.reward.created` | channel.channel_points_custom_reward.add | v1 | matches | #channel-points-custom-reward-add-event
- `rewards.reward.redeemed` | channel.channel_points_custom_reward_redemption.add | v1 | matches | #channel-points-custom-reward-redemption-add-event
- `rewards.reward.redemption.updated` | channel.channel_points_custom_reward_redemption.update | v1 | matches | #channel-points-custom-reward-redemption-update-event
- `rewards.reward.removed` | channel.channel_points_custom_reward.remove | v1 | matches | #channel-points-custom-reward-remove-event
- `rewards.reward.updated` | channel.channel_points_custom_reward.update | v1 | matches | #channel-points-custom-reward-update-event
- `rewards.subscription.ended` | channel.subscription.end | v1 | matches | #channel-subscription-end-event
- `rewards.watch.streak.received` | channel.chat.notification | v1 | fixed: removed chatter_user_login (shares the chat.notification table) | #channel-chat-notification-event
- `stream.ad.break.began` | channel.ad_break.begin | v1 | matches | #channel-ad-break-begin-event
- `stream.channel.updated` | channel.update | v1 | matches | #channel-update-event
- `stream.guest.star.guest.updated` | channel.guest_star_guest.update | vbeta | fixed: added host_user_id, host_user_login, host_user_name | #channel-guest-star-guest-update-event
- `stream.guest.star.session.began` | channel.guest_star_session.begin | vbeta | fixed: removed moderator_user_id, moderator_user_login, moderator_user_name | #channel-guest-star-session-begin-event
- `stream.guest.star.session.ended` | channel.guest_star_session.end | vbeta | fixed: added host_user_id, host_user_login, host_user_name; removed moderator_user_id, moderator_user_login, moderator_user_name | #channel-guest-star-session-end-event
- `stream.guest.star.settings.updated` | channel.guest_star_settings.update | vbeta | matches | #channel-guest-star-settings-update-event
- `stream.offline` | stream.offline | v1 | matches | #stream-offline-event
- `stream.online` | stream.online | v1 | matches | #stream-online-event
- `stream.raid` | channel.raid | v1 | matches | #channel-raid-event
- `stream.shoutout.received` | channel.shoutout.receive | v1 | matches | #shoutout-received
- `stream.shoutout.sent` | channel.shoutout.create | v1 | matches | #shoutout-create

---
