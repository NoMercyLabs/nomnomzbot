# Twitch and Platform Conventions

Twitch EventSub and Helix, platform conventions and identity, supporter events, broadcaster live ops, stack.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

## twitch-eventsub

**Owner area:** EventSub lifecycle (`IHostedService`), transport adapter (WebSocket self-host / conduit+webhook SaaS), subscription registry, notification handlers, reconnect/backfill, idempotent journaling.

### 1. Entities (owned; defined in the LOCKED schema — referenced, not redefined)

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

### 2. Domain events

All in `NomNomzBot.Domain/Events/`, inheriting the canonical `DomainEventBase` (`NomNomzBot.Domain.Events`; supplies `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt` — authoritative definition in `platform-conventions.md` §2.0). Events **do not redeclare** the inherited members. The existing per-topic domain events (`FollowEvent`, `NewSubscriptionEvent`, `GiftSubscriptionEvent`, `CheerEvent`, `RaidEvent`, `UserBannedEvent`, `UserTimedOutEvent`, `ChannelUpdatedEvent`, `RewardRedeemedEvent`, `ChannelOnlineEvent`, `ChannelOfflineEvent`, `PollBeganEvent`, `PollEndedEvent`, `PredictionBeganEvent`, `PredictionLockedEvent`, `PredictionEndedEvent`, `HypeTrainBeganEvent`, `HypeTrainEndedEvent`, `ChatMessageReceivedEvent`, `ChatMessageDeletedEvent`, `ShoutoutSentEvent`, `RewardCreatedEvent`/`RewardUpdatedEvent`/`RewardRemovedEvent`) are **reused unchanged** — they are the publish targets of the §3.7 translators. They live in their **domain modules** (`Domain/Community/Events/`, `Domain/Rewards/Events/`, `Domain/Stream/Events/`, `Domain/Moderation/Events/`, `Domain/Chat/Events/`, …), not in a single folder — organised by domain, not by provenance. Where a Twitch subscription type has **no** prior domain event (e.g. shared-chat, ad-break, charity, goals, shield-mode, suspicious-user, warnings, unban-requests, automod, VIP/moderator add-remove, custom power-up, automatic-reward redemption), this subsystem **adds** the missing event in its owning module as part of the fan-out. This subsystem also adds the **lifecycle/transport** events below (which the existing service lacks):

> Note: every lifecycle/transport event below is tenant-scoped, so its publisher sets the inherited `Guid BroadcasterId` to the owning channel — none is platform-level and none is left `Guid.Empty`. Each event adds only its own payload fields; the inherited `EventId`/`BroadcasterId`/`OccurredAt` are not redeclared.

Built; the contract is in source: `server/src/NomNomzBot.Domain/Twitch/Events/` (EventSubConnectedEvent, EventSubDisconnectedEvent, EventSubRevokedEvent, EventSubSubscriptionStatusChangedEvent, EventSubNotificationJournaledEvent).

Built; the contract is in source: `EventSubTransportKind { WebSocket, Conduit, Webhook }` and `EventSubTokenOwnerKind { Broadcaster, Bot, Moderator }` in `server/src/NomNomzBot.Domain/Platform/Enums/` (persisted as short strings).

> **Disambiguation.** `EventSubTransportKind` (3 members, owned here) is the *wire* transport handle/DTO — how a given subscription/session actually talks to Twitch. It is **distinct** from `platform-conventions`' deployment-profile selector `EventSubTransportMode { WebSocket, ConduitWebhook }`, which picks the deployment *profile* (self-host vs SaaS). Do not conflate them: a SaaS profile (`EventSubTransportMode.ConduitWebhook`) drives both `Conduit` and `Webhook` wire kinds.

### 3. Service interfaces

All in `NomNomzBot.Application/Contracts/Twitch/` unless noted. `IEventSource` (the cross-platform seam from the rebuild doc) lives in `NomNomzBot.Application/Contracts/Platform/`.

#### 3.1 `IEventSource` — cross-platform inbound-event seam (rebuild doc)
Built; the contract is in source: `server/src/NomNomzBot.Application/Contracts/Platform/IEventSource.cs` (Provider, EnsureSubscribedAsync, UnsubscribeAllAsync, Health).
- **One implementation.** `IEventSource` has exactly one implementation: `TwitchEventSubHostedService` (`Provider = "twitch"`, the same singleton behind `ITwitchEventSubService`, `IActiveInstanceGate`, `IEventSubHandoverReadiness` and `IHostedService`). The seam is provider-agnostic, so a second `IEventSource` is an additive implementation, not a seam change — but no `KickEventSource`, `YouTubeEventSource` or `XEventSource` exists.
- **The other platforms ingest without `IEventSource`,** each through its own path, and every path translates raw events into the **same canonical domain events** with `Provider` stamped (Kick subs/gifts/Kicks and YouTube memberships/Super Chats → `NewSubscriptionEvent`/`ResubscriptionEvent`/`GiftSubscriptionEvent`/`CheerEvent`, table in `supporter-events.md` §4.1) — one event response config, one Alert surface, one `domain.action` name per fact (`widget-sdk.md` §2.1):
  - **Kick** — webhooks. `KickWebhookController` (`POST api/v1/webhooks/kick`, anonymous; signature + freshness checked there) calls `IKickWebhookIngest.HandleAsync(eventType, rawBody, messageId)`, which owns tenant resolution, redelivery dedupe and translation (`chat.message.sent` → `ChatMessageReceivedEvent` with `Provider = kick`; follows/subs/gifts/kicks/redemptions → the Twitch twins; livestream events stamp the Kick tenant `Channel`'s `IsLive`/title/category). `KickEventSubscriptionWorker` reconciles the wanted webhook subscription set on each connected streamer's token every 5 minutes.
  - **YouTube** — Live Chat polling. `YouTubeLiveChatPollWorker` polls each connected streamer's live chat(s) (quota-aware: a 2-minute liveness probe while offline; the API-directed `pollingIntervalMillis` with a 5 s floor while live) and `YouTubeLiveChatEventTranslator` publishes the canonical events with `Provider = youtube`.
  - **X Live** — not built; no ingest path exists.
- `EnsureSubscribedAsync` — declaratively reconciles the channel's subscription set to exactly `eventTypes` (creates missing, leaves existing, no-ops duplicates); persists registry rows; returns failure with `ErrorCode` `SCOPE_MISSING`/`SERVICE_UNAVAILABLE` on Twitch rejection.
- `UnsubscribeAllAsync` — revokes every active subscription for the tenant at Twitch and soft-deletes its registry rows (channel offboarding / erasure).
- `Health` — synchronous transport-health snapshot for the dashboard/health endpoint.

#### 3.2 `ITwitchEventSubService` — registry + lifecycle facade (**replaces** the existing interface)

Implemented by `TwitchEventSubHostedService` (the `IHostedService`); also exposes runtime control. Method bodies delegate to the selected `IEventSubTransport`.

Built; the contract is in source: `Contracts/Twitch/ITwitchEventSubService.cs` (SubscribeAsync, UnsubscribeAsync, GetSubscriptionsAsync, ReconcileAsync, ReconnectAsync).

#### 3.3 `IEventSubTransport` — deployment-profile adapter seam

`NomNomzBot.Application/Contracts/Twitch/`. The hosted service owns lifecycle; the transport owns the wire. Twitch forbids subscriptions from different users on one WebSocket session, so each **token owner** (`EventSubOwnerKeys`: `"bot"`, a broadcaster's tenant Guid string for a broadcaster-scoped topic, or `"conduit-shard"`) gets its own session; `IEventSubTransport` therefore addresses sessions by owner key.

Built; the contract is in source: `Contracts/Twitch/IEventSubTransport.cs` (StartAsync, EnsureSessionAsync, CreateSubscriptionAsync, CurrentSessionId, KnownOwnerKeys, Delete/List subscription methods, StopAsync).

- **The one implementation is `WebSocketEventSubTransport`** (`Kind = WebSocket`, registered unconditionally as a singleton): `StartAsync`/`EnsureSessionAsync` connect `wss://eventsub.wss.twitch.tv/ws`, await `session_welcome`, and return a handle carrying `SessionId`; its receive loop reads `notification`/`session_reconnect`/`revocation`/`session_keepalive` frames and hands each to the hosted service through `IEventSubNotificationSink` (§3.8), which owns tenant resolution and dispatch. Reconnect/backoff lives here.
- **Conduit mode (§10) rides the same transport.** The conduit's WebSocket shard is one more owner session (`EventSubOwnerKeys.ConduitShard`); `IEventSubConduitShardCoordinator` (§3.8) owns the conduit + shard; subscriptions are created with `transport: { method: "conduit", conduit_id }` on the app token, using a handle whose `Kind = Conduit` and `ConduitId` is set. Notifications still arrive on a WebSocket shard, not a webhook.
- **A `ConduitEventSubTransport`, a webhook transport, `EventSubWebhookController` and `IWebhookSignatureVerifier` are not built.** §3.6 and §5.2 record the designed contract for that webhook path; nothing in `IEventSubTransport` needs to change to add it.

#### 3.4 `INotificationDispatcher` — envelope → domain events + journal

`NomNomzBot.Application/Contracts/Twitch/`. The single place a raw EventSub notification is turned into a journaled, deduped, fanned-out event. Called by **both** transports (WS receive loop and webhook controller) so dedupe/journal logic is not duplicated.

Built; the contract is in source: `Contracts/Twitch/INotificationDispatcher.cs` (DispatchAsync: dedupe, journal, fan out, emit journaled event).

`EventSubNotification` (input contract, §4) is the transport-agnostic shape both transports build from their wire frame.

**Two dedupe layers, in order.** (1) The journal append is idempotent on the message-id-derived `EventId`, so an exact redelivery of one wire message returns the existing row and consumes no position. (2) A genuinely new message id is then passed to `IDuplicateNotificationSuppressor.TryClaimAsync(broadcasterId, subscriptionType, rawPayloadJson, now, window = 5 min)` (S-DUPE, §3.8): the same real-world event under **two different message ids** — both colours of a blue/green overlap, or a reconnect where Twitch keeps the dying session alive — claims the same triple twice, and the second claim skips fan-out. The raw row is still journaled and `EventSubNotificationJournaledEvent.WasDuplicate` is `true` for either kind of duplicate.

The dispatcher does **not** hand-roll a per-type `switch` for the typed mapping (step 3). It resolves the matching `IEventSubEventTranslator` from `IEventSubTranslatorRegistry` (§3.7) and lets it publish the concrete domain event(s). The typed publish rides the same `IEventBus`, so the journaling decorator (`JournalingEventBusDecorator`, event-store §7) records the derived `domain`-source row(s) in addition to the dispatcher's explicit raw `eventsub`-source row — **by design**: the raw row is the replay source, the derived rows feed live handlers and projections. The fan-out runs on the **genuinely-new path only** (a redelivery already fanned out on its first delivery); an unknown subscription type with no translator yet is journaled raw and skipped (no event is ever lost). A faulting translator is isolated and logged — one malformed payload never fails the journal append.

#### 3.5 Journal append — owned by event-store

The append-only journal write path is **not** owned here. The dispatcher journals via event-store's `IEventJournal.AppendAsync(AppendEventRequest) -> EventRecord` and allocates `StreamPosition` via event-store's `ITenantSequenceAllocator` (per-tenant monotonic insert in the same transaction). See `event-store.md` (canonical journal owner) for the contract, the `AppendEventRequest`/`EventRecord` shapes, and the §1.4/Q.3 sequencing semantics. This subsystem does not define a local journal-writer interface.

#### 3.6 `IWebhookSignatureVerifier` — SaaS HMAC verification (in-box crypto)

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

#### 3.7 `IEventSubEventTranslator` — typed fan-out (one per subscription type)

`NomNomzBot.Application/Contracts/Twitch/`. The typed half of the dispatcher. **One implementation per Twitch subscription type**, each owning the parse of that type's raw `event` payload into the strongly-typed domain event(s) it represents, and publishing them.

Built; the contract is in source: `Contracts/Twitch/IEventSubEventTranslator.cs` (SubscriptionType key, TranslateAsync) and the registry.

**Why one-per-type and not a `switch`.** `IEventBus.PublishAsync<TEvent>` binds handlers by the **compile-time** event type (`GetServices<IEventHandler<TEvent>>()`), so a typed event must be published from a call site that knows its concrete type — a generic `DomainEventBase` publish would resolve no handlers. Each translator knows its concrete type at its publish call site, which is exactly the seam that turns a raw envelope into typed delivery **without reflection** on the hot path. New type → new file (auto-discovered, §7); the dispatcher and registry never change. Translators are **pure parse + publish** (deps: `IEventBus` + `TimeProvider` only — no DbContext): they read the already-resolved tenant off the notification and stamp the injected clock. Implementations live in `NomNomzBot.Infrastructure/Platform/Eventing/Translators/` (engine plumbing), grouped one file per category; the domain events they publish live in their domain modules (§2). The abstract `EventSubEventTranslator` base supplies the clock + a typed `PublishAsync<TEvent>` helper; the `EventSubPayload` extension readers parse the raw `JsonElement` null-tolerantly (a missing/omitted field degrades to a default, never throws).

A translator may publish **zero** events (a payload variant that carries no actionable domain event), **one** (the common case), or **several** (e.g. `channel.subscription.message` → a resubscription event; `channel.moderate` → the specific moderation-action event its `action` discriminates). The translator owns that branching internally.

#### 3.8 Supporting seams (as built)

All in `NomNomzBot.Application/Contracts/Twitch/` except `IActiveInstanceGate` (`NomNomzBot.Application/Common/Interfaces/`).

Built; the contract is in source: IEventSubNotificationSink, IEventSubConditionBuilder, IDuplicateNotificationSuppressor, IEventSubInbox, IActiveInstanceGate, IEventSubHandoverReadiness, IEventSubConduitShardCoordinator (ShardCount = 2) and IEventSubGapBackfillService, all in `Contracts/Twitch/` (IActiveInstanceGate in `Common/Interfaces/`).

- `IEventSubHandoverReadiness` backs the `/health/ready` check `eventsub-handover` (`EventSubHandoverReadinessHealthCheck`); `IActiveInstanceGate` is the same hosted-service instance, so "active" and "lease holder" are one fact.
- `IEventSubConduitShardCoordinator` is **not registered** unless `EventSub:Conduits:Enabled` is true (§10 point 1); the hosted service then never enters conduit mode.

### 4. DTOs / contracts

`NomNomzBot.Application/DTOs/Twitch/EventSub/`. Records, init-only. App-facing JSON via Newtonsoft.Json; wire-frame parsing (`EventSubNotification` source) via System.Text.Json in the transport.

#### 4.1 Transport-agnostic notification (transport → dispatcher)

Built; the contract is in source: `server/src/NomNomzBot.Application/DTOs/Twitch/EventSub/` (EventSubNotification, EventSubSubscriptionRequest, TwitchSubscriptionResult, EventSubTransportHandle).

#### 4.3 Journal append (dispatcher → event-store)

The journal-append request/result contracts (`AppendEventRequest` → `EventRecord`) are **owned by event-store** — see `event-store.md` (canonical journal owner). The dispatcher builds an `AppendEventRequest` (`Source="eventsub"`, `EventId` = MessageId-derived deterministic guid for idempotency, `Source`/`EventType`/`EventVersion`/`PayloadJson` ids-and-refs only, optional `SubjectKeyId`/`ActorUserId`/`ActorTwitchUserId`/`MetadataJson`, `OccurredAt`) and passes it to `IEventJournal.AppendAsync`. This subsystem does not define a local append-request DTO.

#### 4.4 API response DTOs (controller surface)

Built; the contract is in source: `DTOs/Twitch/EventSub/EventSubResponseDtos.cs`.

### 5. Controller endpoints

Two controllers, both `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, returning `StatusResponseDto<T>`/`PaginatedResponse<T>` via `ResultResponse`.

#### 5.1 `EventSubController` — tenant subscription management (management plane)

`[Route("api/v{version:apiVersion}/channels/{channelId}/eventsub")]`, `[Authorize]`, `[Tags("EventSub")]`. The tenant is the route `{channelId}` (a string parsed to `Guid`; `400` when malformed), resolved and authorized per channel by Gate-1/Gate-2. **Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the action-key column before the service call (403 FORBIDDEN when below). The keys are seeded global `ActionDefinitions` (§5.1.1); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Self-host collapses to "owner = full".

##### 5.1.1 Seeded `ActionDefinitions` rows (this subsystem owns these seed entries)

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

#### 5.2 `EventSubWebhookController` — SaaS conduit/webhook ingest (public, signature-gated)

**Not built** — no `EventSubWebhookController` exists; the contract below is the designed shape of the webhook ingest for the SaaS profile. `[Route("api/v{version:apiVersion}/eventsub/webhook")]`, `[AllowAnonymous]`, `[Tags("EventSub")]`. **Registered only in the SaaS DI profile** (conduit transport). Authentication is the HMAC signature, not JWT. Reads the **raw** request body (buffered) for signature verification before deserializing.

| Verb | Route | Request | Response | Auth |
|---|---|---|---|---|
| POST | `/eventsub/webhook` | raw body + `Twitch-Eventsub-*` headers | `200` (notification, text/plain echo of nothing) / `200` text `challenge` (verification) / `403` (bad signature) / `409`→`200` (duplicate, idempotent) | `[AllowAnonymous]`, `IWebhookSignatureVerifier` HMAC + replay window |

Behavior: verify signature (fail-closed `403`); branch on `Twitch-Eventsub-Message-Type`: `webhook_callback_verification` → return `200 text/plain` with the `challenge` value; `notification` → build `EventSubNotification`, call `INotificationDispatcher.DispatchAsync`, return `200`; `revocation` → mark registry row `revoked`, emit `EventSubRevokedEvent`, `200`. Never returns problem-details JSON to Twitch on the notification path (Twitch expects `2xx` text).

### 6. Pipeline actions

**None.** This subsystem ingests events; it does not author pipeline actions. EventSub topics fan out to existing per-topic domain events, which the **pipeline/event-response** subsystem consumes as triggers. No `ICommandAction` is added here.

### 7. DI registration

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

**Reconnect gap backfill.** EventSub never redelivers anything after a disconnect — it resumes live — so a dropped WebSocket session silently loses what happened in between. After a **reconnect** welcome for an owner (never the first welcome, and not a `session_reconnect` handoff, where Twitch migrates the subscriptions itself), the hosted service re-registers that owner's topics and then calls `IEventSubGapBackfillService.BackfillGapAsync(tenant, gapStart, now)` for each of the owner's broadcasters. `gapStart` is that tenant's own last-event watermark; a tenant with no watermark is skipped rather than given a guessed window, and one tenant's failure never blocks the others. Twitch has no generic "everything that happened" API, so the backfill covers only what Twitch lets a client list with a timestamp: **channel point redemptions** (`UNFULFILLED` + `FULFILLED`, manageable custom rewards) and **follows**. Each recovered event is published through the same `IEventBus` path a live translator uses, with a **deterministic `EventId`** derived from the event's own stable identity (redemption id; user id + follow timestamp), oldest first; a candidate already in the journal (`IEventJournal.GetExistingEventIdsAsync`) is skipped **before** publish, so two overlapping backfills never double-fire chat announcements, pipeline triggers or currency awards. A Twitch read failure (missing scope, rate limit) is reported per source and does not abort the other source. It returns the count of newly published events; `0` is a legitimate success. Everything else a gap loses (chat, subs, cheers, raids, …) is not recoverable and stays lost, which is why §10 exists.

EF configurations (`NomNomzBot.Infrastructure/Persistence/Configurations/`): `EventSubSubscriptionConfiguration` (replaces `EventSubscriptionConfiguration`), `EventSubConduitConfiguration`, `EventSubConduitShardConfiguration`, `EventJournalConfiguration`, `EventSubjectKeyConfiguration`, `IdempotencyKeyConfiguration`, `TenantSequenceConfiguration`. All `[VC:JSON]` columns use the hand-rolled Newtonsoft converter convention; **no `HasColumnType("jsonb")`/`HasDefaultValueSql`**.

### 9. Decisions (resolved)

1. **`EventId` derivation for idempotency.** `EventId` is a `Guid` derived deterministically from the Twitch `message-id` (UUIDv5, namespace-scoped to `eventsub`, name = `message-id`). The journal `Unique(EventId)` and the `IdempotencyKey(Scope="eventsub", Key=message-id)` therefore agree, and replays are exact (the same wire message always maps to the same journal row).
2. **`channel.chat.message` journaling volume.** Chat messages **are** journaled (`Source="eventsub"`) for replay/projection parity, consistent with `EventJournal.EventType` listing `channel.chat.message`. Chat does not bypass the journal; the journal is the canonical, append-only source the projection and replay paths read.

#### 9.1 Chat read/send boundary (relationship to `IChatProvider`)

Chat **read** (ingest) is EventSub `channel.chat.message` on **both** deployment profiles — this subsystem journals and fans it out via `INotificationDispatcher` like any other notification. Kick and YouTube chat ingest through their own paths (Kick webhooks via `IKickWebhookIngest`, YouTube Live Chat polling via `YouTubeLiveChatPollWorker`; §3.1), publishing the same canonical `ChatMessageReceivedEvent` with `Provider` stamped; X Live ingest is not built. There is **no per-channel chat socket on any profile** for ingest. Chat **send** is **not** this subsystem — it is the platform-keyed `IChatProvider` seam behind `ChatPlatformRouter` (`HelixChatProvider` = Helix `POST /helix/chat/messages` for Twitch; `KickChatPlatform` / `YouTubeChatPlatform` beside it; scaling-qos.md §6). This subsystem owns inbound events only; outbound chat is the chat-provider seam's concern.

### 10. Zero-downtime handover — conduit WebSocket shards (decided 2026-09-29)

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

#### 10.1 One processor at a time — the shared inbox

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

## twitch-helix

**Status:** As-built reference (checked 2026-09-30). The 26 façade sub-clients, the operator methods, the conduits sub-client, the scope bookkeeping and the diagnostics routes below are in the tree. Parts that are not built are marked **unbuilt**.
**Subsystem area:** Helix API client (`IHttpClientFactory` + resilience), channel info, followers, subs, bans, scopes, rate-limit handling.
**Source of truth:** locked DB schema `2026-06-16-database-schema.md`, stack `2026-06-16-stack-and-dependencies.md`, decisions `2026-06-16-decisions-resolved.md`.

**Binding conventions** (apply throughout, stated once): namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (never `.Result`/`.Wait`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; **Newtonsoft.Json** for app JSON / `[VC:JSON]` columns; surrogate PKs `guid` via `Guid.CreateVersion7()`; Twitch ids are indexed attribute columns; tenant key `BroadcasterId` is `Guid`; soft-delete (`IsDeleted`+`DeletedAt`) global filter.

> **Scope boundary.** This subsystem is the **Helix request/response client and its supporting concerns**: HTTP pipeline, per-token adaptive rate limiting, scope pre-checks, typed error mapping, and the read/write Helix calls for channel info / followers / subs / bans / moderators / VIPs / rewards / categories. **Out of scope** (owned by sibling subsystems, referenced but not (re)defined here): EventSub transport (`ITwitchEventSubService`), OAuth token issuance/refresh/vault (`ITwitchAuthService`, `IntegrationTokens`, `CryptoKey`), IRC retirement, pipeline action wiring. This spec **replaced** the legacy `ITwitchApiService`/`TwitchApiService` pair — retired entirely, no shim (§3, §8); the built surface is `ITwitchHelixClient` (`server/src/NomNomzBot.Application/Contracts/Twitch/ITwitchHelixClient.cs`) + the granular sub-clients — migrating `Task<bool>`/`Task<T?>` returns to `Task<Result<T>>` and the inline header-poll rate limiting to a dedicated handler.

### 1. Entities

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

### 2. Domain events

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

### 3. Service interface(s)

All in `NomNomzBot.Application.Contracts.Twitch`. `ITwitchHelixClient` is the top-level façade exposing the **category sub-clients** by name (§3.1; the built surface is the 26 granular clients, not four coarse buckets; a 27th, `ITwitchEventSubConduitsApi`, is registered beside them but is not on the façade — §3.4b). The legacy `ITwitchApiService` has been **retired entirely** — there is no compatibility shim. Every caller (`DashboardController`, `StreamController`, `CommunityController`, `ChannelsController`, `ModerationService`, `RewardService`, the pipeline actions, the event handlers, `HelixChatProvider`) now targets the sub-clients directly (no-backwards-compat: the codebase has no external consumers yet, so the interface was deleted rather than shimmed). Every method returns `Task<Result<T>>` (or `Task<Result>` for void mutations). `Result.Failure` carries `ErrorCode` ∈ `{ "no_token", "missing_scope", "unauthorized", "rate_limited", "not_found", "conflict", "twitch_error", "transport" }` (the closed `TwitchErrorCodes` set).

#### 3.1 `ITwitchHelixClient` — top-level façade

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

#### 3.2 `ITwitchChannelsApi` — channel info, editors, follow relationships, channel updates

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

#### 3.2a `ITwitchUsersApi` — user lookups, profile description, block list, extensions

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

#### 3.2b `ITwitchSearchApi` — category & channel discovery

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

#### 3.2c `ITwitchStreamsApi` — live streams, stream key, followed streams, markers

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

#### 3.3 `ITwitchModerationApi` — bans/timeouts, unban requests, blocked terms, message deletion, Shield Mode, warnings, suspicious users, AutoMod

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

#### 3.3a `ITwitchModeratorsApi` — moderator & VIP rosters, moderated channels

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

#### 3.3b `ITwitchChannelPointsApi` — custom-reward CRUD, redemptions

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

#### 3.3c `ITwitchChatApi` — announcements, shoutouts, chat settings, name color, pinned messages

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

#### 3.3d `ITwitchChatAssetsApi` — chatters, emotes, badges, shared chat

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

#### 3.4 `ITwitchSubscriptionsApi` — subscriber list, single-user check, count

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

#### 3.4a Live-ops, engagement & discovery sub-clients (the remaining 16 façade categories)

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

#### 3.4b `ITwitchEventSubConduitsApi` — EventSub conduits and shards (registered, not on the façade)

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

#### 3.5 Supporting interfaces (Infrastructure-internal, registered in DI)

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

#### 3.6 Scope bookkeeping (as-built)

Scope state has four moving parts. None of them is a new table owned by the sub-clients.

1. **Declaration.** Each sub-client method that needs a scope carries `[RequiresTwitchScope(TwitchScopes.X)]` (`Application/Contracts/Twitch/RequiresTwitchScopeAttribute.cs`, repeatable). Scope strings are constants on `TwitchScopes`, never literals. `Infrastructure/Identity/TwitchScopeRegistry` (singleton) reflects the attributes once into `AllDeclaredScopes`, plus a hand-kept `ResidualEventSubScopes` set for scopes that gate only an EventSub topic or a non-Helix claim. `AuthService.RequiredScopes` unions with it, so a new attribute widens the login grant automatically.
2. **Feature gating.** `FeatureScopeMap` maps a feature key to its progressive scopes; `IScopeGrantService` (`RequiredScopesFor`, `EnsureFeatureScopesAsync`, `ReconcileGrantedScopesAsync`) turns "feature enabled" into an incremental authorize URL or a reconciled grant. There is no `TwitchScopeRequirements` class.
3. **Runtime detection.** `TwitchTokenResolver.HasScopeAsync` reads `IntegrationConnection.Scopes` and, when the scope is absent, publishes `TwitchHelixReauthRequiredEvent`. `MissingScopeRecordingHandler` records a `ChannelMissingScope` row (idempotent per `(channel, scope)`) and `IScopeNotificationService` posts one debounced chat notice (`ScopeNotificationDebouncer`). A gap also appears as an action-required item (`TwitchGrantGapSource`).
4. **Surfacing.** The diagnostics routes in §5.

### 4. DTOs / contracts

All in `NomNomzBot.Application.Contracts.Twitch` (hand-written, domain-grouped `Dtos/Twitch{Category}Dtos.cs` files). **There is no separate wire-DTO layer and no codegen**: these records deserialize straight from Twitch's `snake_case` JSON via the transport's naming policy (no per-property annotations) — the same record is both the wire shape and the public contract. Raw Twitch ids stay `string`; the owning tenant is always a `Guid` **method argument**, never a record field.

#### 4.1 Request records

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

#### 4.2 Response records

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

### 5. Controller endpoints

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

##### 5.1.1 Seeded `ActionDefinitions` row

The seed is `M("twitch:diagnostics:read", Mod)` in `ActionDefinitionSeeder` (the seed pass that owns the Domain-B B.3 rows, per `roles-permissions.md`). It is a read-only channel-management diagnostics action (Plane `management`, danger tier `low`, permit-grantable); `DefaultLevel` ships at `FloorLevel` (Moderator). Without this row the resolver fails closed and the diagnostics calls 403.

| `ActionKey` | `Plane` | `DefaultLevel` | `FloorLevel` | `FloorTier` | `IsGrantableViaPermit` | `Description` |
|---|---|---|---|---|---|---|
| `twitch:diagnostics:read` | `management` | Moderator | Moderator | `low` | `true` | View this channel's Twitch scope/connection health diagnostics. |

`Id` is `Guid.CreateVersion7()` at seed time; the seed is idempotent on the `ActionKey` unique index (upsert, no duplicate on re-run). `Plane` uses the `AuthPlane` `[VC:enum]`, `FloorTier` the `DangerTier` `[VC:enum]` (matching B.3). Mirrors the twitch-eventsub §5.1.1 seed pattern exactly.

> **Gate wiring (as built):** the `TwitchDiagnosticsController` is Gate-1 (`[Authorize]` + tenant resolved from the JWT via `ICurrentTenantService` — the routes carry no `channelId`; diagnostics are inherently "my own channel") **plus Gate-2**: every action carries `[RequireAction("twitch:diagnostics:read")]`, enforced by `IActionAuthorizationService` against the seeded `ActionDefinitions` row above; self-host collapses to "owner = full". `ITwitchScopeDiagnosticsService` reads the channel's `IntegrationConnection` (Provider `Twitch`) for `Status`/`Scopes` and flattens the progressive `FeatureScopeMap` into the per-feature matrix; `NOT_FOUND` → 404 when the tenant has no Twitch connection. The Helix enforcement path (`TwitchTokenResolver.HasScopeAsync`) reads the same `IntegrationConnection.Scopes` store, so the diagnostics matrix and the runtime pre-check agree.

> No write endpoints are added here — channel/mod/reward mutations are exposed through the existing `StreamController`/`ModerationController`/`RewardsController`, which now call the sub-clients and translate `Result.Failure(ErrorCode)` into the standard problem-details (`missing_scope`→403, `no_token`→409, `rate_limited`→429, `not_found`→404).

### 6. Pipeline actions

**None new.** The existing pipeline actions (`BanAction`, `TimeoutAction`, `DeleteMessageAction`, `ShoutoutAction`, `SendMessageAction`, `SendReplyAction`) are repointed **directly** to the sub-clients: moderation actions → `ITwitchModerationApi`, shoutout → `ITwitchChatApi.SendShoutoutAsync`. No `Type` string, config DTO, or registration changes in this subsystem. Chat send/reply stay on `HelixChatProvider`, which now posts `/chat/messages` straight through `ITwitchHelixTransport` on the bot token (the moderation/chat sub-clients deliberately omit plain Send Chat Message, leaving it to this provider).

### 7. DI registration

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

### 8. Dependencies

Stack-doc libs used by this subsystem (all 2nd-party / in-box except none 3rd-party — the deliberate "hand-rolled core" decision, twitch-rebuild §"Twitch integration"):

| Lib | Party | Use here |
|---|---|---|
| `System.Net.Http` + `IHttpClientFactory` (in-box .NET 10) | 1st | The Helix `HttpClient`, named `"twitch-helix"`. |
| `Microsoft.Extensions.Http.Resilience` 10.7.0 (+ transitive Polly 8.7.0) | 2nd | Retry / circuit-breaker / timeout pipeline — the existing `AddTwitchResilienceHandler`. **No hand-rolled breaker.** |
| `System.Threading.RateLimiter` (in-box .NET 10 BCL) | 1st | Per-token adaptive buckets in `TwitchRateLimiter`. |
| `Newtonsoft.Json` | (app-JSON convention) | App-side `[VC:JSON]` (`IntegrationConnections.Scopes`, `Channels.Tags`) read/write via the EF `ValueConverter`. **The Helix records deserialize via the transport's `snake_case` naming policy** (no per-property annotations, no codegen). |
| EF Core 10 + provider (Npgsql / SQLite via DI adapter) | 2nd / 3rd | `IntegrationConnections` (scope reads in `TwitchTokenResolver`), `Channels` (tenant → Twitch id resolution) and `ChannelMissingScope` (written by `MissingScopeRecordingHandler`) access. `TwitchSubscribers` / `TwitchFollowers` are unbuilt (§1). |
| `Microsoft.Extensions.Logging` `ILogger` + `[LoggerMessage]` | 2nd | Structured logs; **token/PII scrubbed** (PII discipline, logging decision). |
| `NomNomzBot.Domain.Interfaces.IEventBus` (in-process) | 1st | Emits the §2 domain events. |

### 9. Decisions (resolved)

Two implementation conventions are fixed here so the owner codes first-try:

1. **Required-scope map location.** The per-method scope requirements (e.g. `GetSubscriberCountAsync` → `channel:read:subscriptions`, `GetChattersAsync` → `moderator:read:chatters`) are codified as the static `TwitchScopes` constants class (`Application/Contracts/Twitch/TwitchScopes.cs`) plus the `[RequiresTwitchScope]` attribute on each sub-client method, reflected into `TwitchScopeRegistry` and the `FeatureScopeMap` (§3.6); the §5 diagnostics service consults the same map. Single source of truth; no per-call string literals. Each entry carries a **progressive** flag: base-grant scopes are requested at connect; progressive scopes (e.g. `moderator:read:chatters`) are requested only when the dependent feature is enabled — the diagnostics matrix surfaces a missing progressive scope as "feature-gated", not an error.
2. **`Guid` ↔ `TwitchChannelId` resolution.** Public methods take `Guid broadcasterId`; the sub-clients resolve to `TwitchChannelId` via `Channels` (cached through `ICacheService`) before building the Helix URL. `GetUsersByIdsAsync`/`GetUsersByLoginsAsync`/`SearchCategoriesAsync`/`GetModeratedChannelsAsync` take raw Twitch ids because their subject is not necessarily a local tenant. This split is intentional and matches the schema's "Twitch ids are indexed attributes, `BroadcasterId` is `Guid`" rule.

### 10. Test doubles & fixtures

**Principle: no test hits live Twitch — CI is hermetic.** Helix/EventSub/chat are faked at **two seams**: the Helix sub-client / `ITwitchHelixTransport` / `IChatProvider` interface boundary (for tests of *consumers* of Twitch and of a sub-client's orchestration) and the `HttpMessageHandler` boundary (for tests of the *real client's* envelope parsing and rate-limit handling). This is the Twitch-specific complement to the stack doc's testing decision (`2026-06-16-stack-and-dependencies.md` §"Testing / quality"): `Mvc.Testing` `WebApplicationFactory<Program>` for full-stack security tests, **SQLite + in-memory adapters as the default integration DB**, Testcontainers only for the SaaS RLS/pub-sub subset. All doubles below live in the **test projects** (`server/tests/...`), never in a production assembly.
#### 10.1 Seam fakes — for tests of Twitch *consumers* and of sub-client orchestration

The doubles (all under `server/tests/NomNomzBot.Infrastructure.Tests/`; there is no per-sub-client `Fake<X>Api` family):

| Double | Path | Seam and use |
|---|---|---|
| `CapturingHelixTransport : ITwitchHelixTransport` | `Platform/Transport/Helix/SubClients/Fakes/SubClientFakes.cs` | Records `LastRequest` and every built `TwitchHelixRequest` (verb, path, auth mode, query, body) and returns pre-seeded canned results (`SingleResult`, `ListResult`, `PageResult`, `SendResult`, a `SendResults` queue for a first-fail-then-succeed flow). Every `Twitch*ApiTests` sub-client test uses it. |
| `StubIdentityResolver`, `StubScopeTokenResolver : ITwitchTokenResolver` | same file | A known tenant → Twitch id map; a token resolver that grants exactly the scopes it was built with, so the per-method scope pre-check and `missing_scope` path are asserted. |
| `FakeTwitchTokenResolver : ITwitchTokenResolver` | `Platform/Transport/Helix/FakeTwitchTokenResolver.cs` | Token resolution for the transport-level tests. |
| `CapturingEventBus : IEventBus` | `Platform/Transport/Helix/CapturingEventBus.cs` | Captures the published `TwitchHelix*Event`s so a test asserts the emitted event, not just the return value. |
| `FakeTwitchConduits : ITwitchEventSubConduitsApi` | `Platform/Eventing/FakeTwitchConduits.cs` | An in-memory conduit and shard store for the shard coordinator and handover tests. |
| `SpyChatProvider`, `RecordingChatProvider : IChatProvider` | test-local classes in the chat and handler tests | Record outbound sends so chat-send actions are verified without a socket. |

The fakes return canned app-facing records (the §4 records, with a `Guid` tenant argument), so a test asserts the consumer's resulting **state change / emitted events / side effects**, not Twitch I/O.

#### 10.2 Wire-level tests — for the *real* sub-client and transport internals

`RecordingHelixHandler : HttpMessageHandler` (`Platform/Transport/Helix/RecordingHelixHandler.cs`) sits at the wire seam. It records every outgoing request (so a test asserts the `Client-Id` and `Authorization` actually sent) and replays a scripted queue of `Func<HttpResponseMessage>` responses, so a test drives `401` → refresh-and-retry, `429` → reset, `5xx` → retry, and envelope parsing. It backs `TwitchRateLimiterTests`, `TwitchRateLimitHandlerTests` and `TwitchResilienceTests`; there is no network and no live credential.

- **No fixture folder.** Each test supplies its response body inline as a JSON string, using public-shape sample data only (no tokens, client ids, secrets or real viewer data — consistent with "no fake/seed community data": these are response-shape samples for client parsing, not seeded application data).
- **Rate-limit replay.** The scripted responses carry `Ratelimit-Limit` / `Ratelimit-Remaining` / `Ratelimit-Reset` headers (and, for the throttle path, a `429` with `Retry-After`), so a test asserts `TwitchRateLimitHandler` → `ITwitchRateLimiter.Observe(...)` adapts the bucket and that a `TwitchHelixRateLimitedEvent` (§2) is published on a hard `429`. The `TwitchAuthHeaderHandler` and the `401` → single refresh-and-retry → `TwitchHelixReauthRequiredEvent` path are covered the same way.

#### 10.3 EventSub — dispatcher and transport tests

Event-driven behavior is tested (no `FakeEventSubSource` class) by building an `EventSubNotification` and driving the real `INotificationDispatcher` directly (`NotificationDispatcherTests`, the translator tests under `Platform/Eventing/Translators/`, and the handler tests in `Platform/Eventing/EventHandlers/`), so the real dedupe → journal → `IEventBus` fan-out path runs; the test then asserts the resulting domain events and subsystem state. Transport behavior (`TwitchEventSubSessionLifecycleTests`, `TwitchEventSubReconnectTests`, `WebSocketEventSubTransportTests`) and the conduit handover (`TwitchEventSubConduitHandoverTests`, `EventSubConduitShardCoordinatorTests`, `ConduitModeRegistrationTests`) are covered in the same folder with `FakeTwitchConduits`. Cross-reference **twitch-eventsub.md** §3.1 (`IEventSource` seam), §3.4 (dispatcher), §4.1 (`EventSubNotification`).

#### 10.4 Binding summary

| Test target | Seam | Double |
|---|---|---|
| A **sub-client's** orchestration (URL, auth mode, scope pre-check, result mapping) | `ITwitchHelixTransport` | `CapturingHelixTransport` + `StubScopeTokenResolver` / `StubIdentityResolver` (§10.1) |
| Twitch **consumers** (followage, sub count, send-message, pipeline actions) | `IChatProvider` / the consumed service interface | `SpyChatProvider` / `RecordingChatProvider` and test-local stubs (§10.1) |
| **Real client internals** (envelope parsing, `Ratelimit-*` adaptation, `401`/`429`/`5xx` handling) | `HttpMessageHandler` on `HttpClient("twitch-helix")` | `RecordingHelixHandler` with inline bodies (§10.2) |
| **Event-driven** subsystem behavior | `INotificationDispatcher.DispatchAsync` | real dispatcher fed a built `EventSubNotification`; `FakeTwitchConduits` for conduits (§10.3) |

No path in this matrix performs a live Twitch request; the suite is fully deterministic and offline.

## platform-conventions

**Subsystem:** cross-cutting platform conventions. API response envelopes + versioning + RFC 9457 problem details; the rate-limiting adapter; health checks; the four SignalR hubs (Dashboard / Overlay / OBSRelay / Admin) + their auth; the deployment-profile detector + adapter registry (`ICacheService` / `IEventBus` / DB provider / `IScriptExecutor` / token-vault / EventSub transport); and `TenantResolutionMiddleware` + RLS / app-filter tenant isolation.

**Status:** implementable. Code from this directly. Sections 2, 3.2-3.10, 5 and 7 carry an **as-built** note or column where the code differs from the original design (RFC 9457 problem details, MessagePack and the SignalR Redis backplane, `AddDeploymentAdapters`, the RLS interceptor, `IAppSettingsService`, the SaaS adapters and the platform profile/settings routes are not built).

> **Load-bearing rebuild this subsystem performs (schema §1.1, §1.2):**
> 1. `ITenantScoped.BroadcasterId` is widened `string` → `Guid` (Domain). Every dependent (`CurrentTenantService`, `TenantStampInterceptor`, the EF filter) widens with it.
> 2. The live IDOR in `TenantResolutionMiddleware` is fixed: today it calls `tenantService.SetTenant(userId)` (sets tenant to the *user* id). It must resolve the caller's **channel** id (`Channels.Id` where `OwnerUserId == userId`) or an explicitly-requested channel the caller is authorized for.
> 3. The no-op `ApplyTenantFilter` (`ModelBuilderExtensions`) is replaced by EF 10 **named query filters** that read `ICurrentTenantService.BroadcasterId` at query time; Postgres adds RLS via a `DbConnectionInterceptor` that `SET`/`RESET app.tenant_id`.
> 4. Every adapter (`ICacheService`, `IEventBus`, DB provider, `IScriptExecutor`, token vault, EventSub transport, rate limiter) is selected by the deployment profile in DI, not hard-wired to Postgres/Redis as today.

### 0. Persistence / data-access conventions (cross-cutting default)

These govern **every** subsystem's services and controllers, not just this one. Repository + `IUnitOfWork` over the EF Core `AppDbContext`; named query filters (tenant + soft-delete) and the RLS connection interceptor are configured here (schema §1.2). The transaction-boundary rule below is the platform default that every other spec inherits — individual specs need not restate it, but their multi-write methods are bound by it.

**`IUnitOfWork` is the default transaction boundary.** Any operation that performs **more than one write**, or that requires atomicity across writes, runs inside a single unit of work:

- **Inject `IUnitOfWork` + the typed repositories** the operation touches. Never inject or reach for a raw `DbContext` in a service or controller — the `DbContext` is an infrastructure detail behind the repository/UoW seam.
- **Stage all writes, then commit once: exactly one `CompleteAsync()` per logical operation.** No scattered per-call `SaveChanges`/`CompleteAsync` inside one logical op — the intermediate writes are not yet durable and a later step's failure must be able to undo them.
- **Rollback on failure — all-or-nothing.** If any step fails, the whole unit of work is discarded; partial state is never persisted. Return `Result.Failure(...)`; do not leave a half-applied mutation behind.
- **Single transaction per logical operation**, even when it spans several repositories/entities.

**When it applies.** Multi-entity mutations — the canonical case is *debit currency + write the ledger row + update the leaderboard*, which must commit together or not at all; likewise *create + write index*, *apply event + project read model*, *grant + write audit*, *suspend tenant + emit + audit*. Domain events raised by the operation are dispatched against the **committed** state (after `CompleteAsync`), never before.

**When it doesn't change anything.** Pure reads and trivial single-writes still flow through the same repository / `IUnitOfWork` seam — there is no second access path — they simply resolve to one staged write + one `CompleteAsync`. The rule adds no ceremony for the simple case; it only makes the boundary explicit for the compound case.

**Log-first synergy.** `IUnitOfWork` is the atomic primitive on **both** sides of the log-first flow: the command-store **ingest append** (the inbound command/event is written atomically) and the downstream **apply → projection** step (the event is applied and its read-model projection written) are each their own all-or-nothing unit of work — an apply that updates state but fails to project, or vice-versa, rolls back whole. This is what keeps the command store and its projections from diverging.

### 1. Entities (owned by this subsystem)

All defined in the LOCKED schema `2026-06-16-database-schema.md`; **referenced, not redefined**. Conventions from schema §1 apply (UUIDv7 `Id`, `CreatedAt`/`UpdatedAt`, `[VC:enum]`/`[VC:JSON]` portable converters, append-only = `CreatedAt` only).

| Schema ref | Entity | Key fields this subsystem reads/writes |
|---|---|---|
| **P.12** | `DeploymentProfile` `[GLOBAL, single-row]` | `Id guid`; `Mode` (`saas`\|`self_host_lite`\|`self_host_full`); `WasAutoDetected bool`; `DbProvider` (`postgres`\|`sqlite`); `CacheProvider` (`redis`\|`in_memory`); `EventSubTransport` (`websocket`\|`conduit_webhook`); `CodeExecutor` (`wasmtime`\|`jint`); `TokenVault` (`kms_envelope`\|`local_aes`); `ExposureModel` (`managed_edge`\|`opt_in_tunnel`); `RlsEnabled bool`; `DefaultGuidanceLevel` (`novice`\|`expert`); `InstanceId guid Unique` |
| **P.13** | `FeatureFlag` `[GLOBAL]` | `Id guid`; `Key string(100) Unique`; `IsEnabledGlobally bool`; `RolloutPercentage int`; `MinTierId guid FK→BillingTier Null`; `MinTierKey string(20) Null`; `RequiresConsent string(50) Null`; `DeploymentMode string(20) Null` |
| **P.13** | `FeatureFlagOverride` `[tenant]` | `Id guid`; `FeatureFlagId guid FK`; `BroadcasterId guid FK→Channels`; `IsEnabled bool`; `Reason string(255) Null`; `ExpiresAt timestamp Null`. Unique `(FeatureFlagId, BroadcasterId)` |
| **P.11** | `AppSetting` `[global+tenant]` | `Id guid`; `BroadcasterId guid FK→Channels Null` (null = global); `Category string(50)`; `Key string(255)`; `Value text Null` [VC:JSON]; `ValueType` (`string`\|`int`\|`bool`\|`json`\|`secret`); `ConfigSchemaVersion int`; `SecureValueCipher string(4096) Null` [PII-shred]; `IsSecret bool`. Unique `(BroadcasterId, Category, Key)`. **Supersedes the int-keyed `Configuration` entity SystemController currently uses.** |
| **Q.3** | `TenantSequences` `[tenant]` | `Id guid`; `BroadcasterId guid FK→Channels`; `SequenceName string(50)`; `NextValue bigint`; `UpdatedAt`. Unique `(BroadcasterId, SequenceName)` |
| **O.9** | `IamAuditLog` `[APPEND-ONLY]` | `Id bigint`; `PrincipalId guid`; `Permission string(60)`; `TargetBroadcasterId guid Null`; `BreakGlass bool`; `Outcome` (`allowed`\|`denied`); `SourceIpCipher string(255) Null`; `OccurredAt timestamp` — written when a hub/middleware grants or denies a cross-tenant / privileged resolution |

`ITenantScoped` (Domain, `BroadcasterId` now `Guid`) is the marker that drives the global query filter + RLS for every tenant-owned table. Twitch-id columns (`Channels.TwitchChannelId`, `Users.TwitchUserId`, `Channels.OverlayToken`) are indexed attributes used by hub auth, never FKs.

### 2. Domain events

#### 2.0 `DomainEventBase` — the canonical, authoritative event base (cross-cutting)

Defined here because it is cross-cutting: **every** domain event across **every** subsystem inherits this base. This is the single authoritative definition every event-defining spec references; no other spec redefines it.

```csharp
namespace NomNomzBot.Domain.Platform;   // Domain/Platform/DomainEventBase.cs

public abstract class DomainEventBase : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();
    public DateTimeOffset OccurredAt { get; init; } = TimeProvider.System.GetUtcNow();   // the one tolerated default clock read (§3.11)
    public Guid BroadcasterId { get; init; }                 // Guid, NOT string? — the locked UUIDv7 tenant key; Guid.Empty = platform-level
}
```

`DomainEventBase` is an **abstract class**, not a record. Concrete events are **sealed classes** (`public sealed class XEvent : DomainEventBase`) with `required`/`init` payload members.

- **`BroadcasterId` is `Guid`** — consistent with the locked UUIDv7 surrogate-key decision and the `ITenantScoped.BroadcasterId` `string`→`Guid` widen (schema §1.1). It is **not** `string?`.
- **ALL domain events inherit `DomainEventBase`** and **must NOT redeclare `BroadcasterId`** (nor `EventId` / `OccurredAt`). Subsystem events add only their own payload fields. Platform-level events (no tenant) leave `BroadcasterId` at its default `Guid.Empty`.

New platform events live in `NomNomzBot.Domain/Platform/Events/` (namespace `NomNomzBot.Domain.Platform.Events`) and derive from `DomainEventBase`.

**As-built status:** `DeploymentProfileResolvedEvent` is built as specified below. `FeatureFlagChangedEvent` is built with only `FlagKey` (`BroadcasterId` carries the tenant; `Guid.Empty` = a global change). `AppSettingChangedEvent` and `TenantAccessEvaluatedEvent` are **not built** (no `IAppSettingsService` exists; the tenant-access decision is not raised as a domain event).

```csharp
namespace NomNomzBot.Domain.Platform.Events;

// Raised once at boot after the profile is detected/loaded and the adapter registry is built.
// Inherits DomainEventBase (EventId / BroadcasterId / OccurredAt); BroadcasterId left default (platform-level).
public sealed class DeploymentProfileResolvedEvent : DomainEventBase
{
    public required Guid InstanceId { get; init; }
    public required string Mode { get; init; }               // saas | self_host_lite | self_host_full
    public required bool WasAutoDetected { get; init; }
    public required string DbProvider { get; init; }
    public required string CacheProvider { get; init; }
    public required string EventSubTransport { get; init; }
    public required string CodeExecutor { get; init; }
    public required string TokenVault { get; init; }
    public required string ExposureModel { get; init; }
    public required bool RlsEnabled { get; init; }
}

// Raised when a feature flag's effective state changes for a tenant (override set/cleared/expired)
// or globally (rollout %, global toggle). Consumers invalidate cached evaluations.
// Inherits DomainEventBase; BroadcasterId default (Guid.Empty) = global definition change, set = tenant override.
public sealed class FeatureFlagChangedEvent : DomainEventBase
{
    public required string FlagKey { get; init; }
    public required bool IsEnabledGlobally { get; init; }
    public required int RolloutPercentage { get; init; }
    public bool? TenantOverrideValue { get; init; }
}

// Raised when a global or per-tenant AppSetting is written. Consumers reload cached config.
// Inherits DomainEventBase; BroadcasterId default (Guid.Empty) = global setting.
public sealed class AppSettingChangedEvent : DomainEventBase
{
    public required string Category { get; init; }
    public required string Key { get; init; }
    public required string ValueType { get; init; }
    public required bool IsSecret { get; init; }
}

// Raised when a privileged / cross-tenant tenant resolution is allowed or denied
// (drives the O.9 IamAuditLog append). Outcome mirrors IamAuditLog.Outcome.
// Inherits DomainEventBase; BroadcasterId carries the target tenant.
public sealed class TenantAccessEvaluatedEvent : DomainEventBase
{
    public required Guid ActorUserId { get; init; }
    public required string Outcome { get; init; }            // allowed | denied
    public required bool BreakGlass { get; init; }
}
```

### 3. Service interfaces

Paths are module-first, not one flat folder: each interface heading names its own file. Profile-adapter contracts (`IDeploymentProfileService`, `IRateLimiterPartitionStore`, `IRunOnceGuard`) sit in `NomNomzBot.Application/Common/Interfaces/`; their implementations sit in `NomNomzBot.Infrastructure/Platform/Deployment/`. Feature-flag code sits in `Application/Abstractions/Platform/` and `Infrastructure/Platform/`. Async, `Result<T>` where the call can fail in a domain sense (pure lookups return the value directly).

#### 3.1 `ICurrentTenantService` — **EXTEND existing** (`Application/Abstractions/Auth/ICurrentTenantService.cs`)

`BroadcasterId` widens `string?` → `Guid?`. `SetTenant` takes a `Guid`.

```csharp
public interface ICurrentTenantService
{
    Guid? BroadcasterId { get; }                 // widened string? -> Guid?
    bool HasTenant { get; }                      // BroadcasterId.HasValue
    void SetTenant(Guid broadcasterId);          // sets the per-scope tenant; idempotent within a scope
    void Clear();                                // drops tenant context (background-service reuse across tenants)
}
```
- `SetTenant` / `Clear` — mutate per-request scope state only; the EF named query filter + RLS interceptor read `BroadcasterId` on the next query. No I/O.

#### 3.2 `IChannelAccessService` — **EXTEND existing** (`Application/Identity/Services/IChannelAccessService.cs`; impl `Infrastructure/Identity/ChannelAccessService.cs`)

Ids stay `string` (the JWT `sub` and the tenant key in string form; both are parsed as `Guid` inside the impl). The owner-channel resolver the middleware needs to fix the IDOR is added.

```csharp
public interface IChannelAccessService
{
    // Gate 1 (pure entry): true iff userId parses as a Guid AND channelId names an existing, Active,
    // non-soft-deleted channel. It does NOT check ownership or moderator membership — Gate 2 does that.
    Task<bool> CanResolveTenantAsync(string userId, string channelId, CancellationToken cancellationToken = default);

    // The caller's own tenant: Channels.Id where OwnerUserId == userId and not soft-deleted.
    // Guid.Empty when the user owns no channel (or userId is not a Guid).
    Task<Guid> ResolveOwnChannelAsync(string userId, CancellationToken cancellationToken = default);
}
```
- `CanResolveTenantAsync` — read-only. Entry ≠ permission: it refuses only an unknown, soft-deleted, or non-`Active` (suspended / banned) tenant, so a suspended tenant's whole channel-scoped API goes dark. Every per-action floor is Gate 2 (`IActionAuthorizationService`, §5). It writes no `IamAuditLog` row and raises no event.
- `ResolveOwnChannelAsync` — read-only; returns `Guid.Empty` (not a `Result` failure) when the user owns no channel. That drives the middleware's no-tenant path for fresh accounts.

#### 3.3 `IDeploymentProfileService` — **NEW** (`Application/Common/Interfaces/`)

The boot-time detector + the runtime accessor for the resolved profile.

```csharp
public interface IDeploymentProfileService
{
    DeploymentProfileSnapshot Current { get; }        // the immutable resolved profile (set once at boot)

    // Boot path: detects (Docker/Postgres/Redis reachable? -> full; else lite), honoring an explicit
    // App__DeploymentMode override; persists/updates the single-row DeploymentProfile (P.12); returns it.
    // Emits DeploymentProfileResolvedEvent. Idempotent: re-running returns the persisted row unchanged.
    Task<Result<DeploymentProfileSnapshot>> DetectAndPersistAsync(CancellationToken ct = default);
}

public sealed record DeploymentProfileSnapshot(
    Guid InstanceId,
    DeploymentMode Mode,
    bool WasAutoDetected,
    DbProviderKind DbProvider,
    CacheProviderKind CacheProvider,
    EventSubTransportMode EventSubTransport,
    CodeExecutorKind CodeExecutor,
    TokenVaultKind TokenVault,
    ExposureModelKind ExposureModel,
    bool RlsEnabled,
    GuidanceLevel DefaultGuidanceLevel);
```
- `DetectAndPersistAsync` — the **only** writer of `DeploymentProfile` (P.12). Probes infra, resolves every adapter kind, upserts the single row, emits `DeploymentProfileResolvedEvent`. Called once from `Program` before the host runs; the resolved kinds drive §7 DI branching.
- **Host-capabilities probe (first-run sizing).** As part of the same boot detection, the service probes the **host's CPU core count and available memory** (`Environment.ProcessorCount` + the process/cgroup memory limit) and uses them to **size the worker pools / concurrency / resource limits to fit the machine** — this is what lets a self-host install run well on whatever box it lands on (a 2-core NUC vs a 32-core server) without hand-tuning. The probed sizing is applied to the `Scaling:*` knobs (`scaling-qos.md` §9) **unless the operator set an explicit override**, which always wins. The probed values are advisory inputs to sizing, not a persisted `DeploymentProfile` column.
- `Current` — in-memory accessor; throws if read before `DetectAndPersistAsync` completed (fail-closed boot ordering).

Enums (Domain, `NomNomzBot.Domain/Enums/Deployment/`, all `[VC:enum]` when persisted): `DeploymentMode {Saas, SelfHostLite, SelfHostFull}`, `DbProviderKind {Postgres, Sqlite}`, `CacheProviderKind {Redis, InMemory}`, `EventSubTransportMode {WebSocket, ConduitWebhook}`, `CodeExecutorKind {Wasmtime, Jint}`, `TokenVaultKind {KmsEnvelope, LocalAes}`, `ExposureModelKind {ManagedEdge, OptInTunnel}`, `GuidanceLevel {Novice, Expert}`.

> **`DefaultGuidanceLevel` is set by a first-run "Simple vs Advanced" wizard choice — never a silent default.** The first-run setup wizard explicitly asks the operator to pick a guidance level: **Simple** → `Novice`, **Advanced** → `Expert`. This is a deliberate prompt, not an inferred value; the persisted `DeploymentProfile.DefaultGuidanceLevel` is the answer. If the wizard is bypassed/non-interactive, it **falls back to `Novice` (Simple)** — the safe novice default. This deployment value is only the **seed default** for new users; the live per-user value is `UserPreferences.GuidanceLevel` (schema R.2), adjustable anytime.

> **`EventSubTransportMode` selects PROFILE behavior, not the wire transport.** This deployment-profile enum records the per-instance EventSub delivery strategy: `self_host_*` = `WebSocket`, `saas` = `ConduitWebhook`. **As-built:** the registered transport is `WebSocketEventSubTransport` on **every** profile, SaaS included. Conduit mode is **opt-in** — set `EventSub:Conduits:Enabled=true` to register `IEventSubConduitShardCoordinator` (the blue/green handover owner); it is off by default after the first conduit deploy (2026-09-29) left the bot deaf. With it off, the per-owner WebSocket sessions carry everything. A webhook transport (`EventSubWebhookController`) is **not built**. The profile enum value is therefore advisory; it does not switch the transport. It is intentionally distinct from `twitch-eventsub`'s 3-member wire enum `EventSubTransportKind {WebSocket, Conduit, Webhook}`, which describes the actual per-subscription transport on the Twitch API. The two-member profile mode and the three-member wire kind do not collide and are not unified — the profile mode maps to a wire-transport choice (`ConduitWebhook` ⇒ a `Conduit` + `Webhook` wire pair), it is not the same type.

#### 3.4 `IFeatureFlagService` — **BUILT, split read / admin** (`Application/Abstractions/Platform/`)

Evaluates `FeatureFlag` (P.13) + `FeatureFlagOverride` against the current tenant/tier/deployment. The read side (`IFeatureFlagService`, impl `Infrastructure/Platform/FeatureFlagService.cs`) is separate from the admin write side (`IFeatureFlagAdminService`, impl `Infrastructure/Platform/FeatureFlagAdminService.cs`).

```csharp
public interface IFeatureFlagService
{
    // Effective on/off for the current tenant. Order: tenant override (unexpired) > global toggle &&
    // rollout-% hash(BroadcasterId,Key) > tier floor (MinTierId) > deployment-mode gate.
    Task<bool> IsEnabledAsync(string flagKey, CancellationToken ct = default);

    // Same, for an explicit tenant (background services that have no ambient ICurrentTenantService).
    Task<bool> IsEnabledForAsync(string flagKey, Guid broadcasterId, CancellationToken ct = default);

    // Full outcome for gating UIs: Exists / Enabled / Reason / RequiredTier (tells "no flag" from "flag off").
    Task<FeatureFlagEvaluation> EvaluateAsync(string flagKey, Guid broadcasterId, CancellationToken ct = default);
}

public interface IFeatureFlagAdminService   // Plane C write surface, driven by FeatureFlagAdminController (§5)
{
    Task<Result<IReadOnlyList<FeatureFlagDto>>> ListAsync(CancellationToken ct = default);
    Task<Result<FeatureFlagDto>> SetFlagAsync(SetFeatureFlagRequest request, Guid? actorUserId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<FeatureFlagOverrideDto>>> ListOverridesAsync(CancellationToken ct = default);
    Task<Result<FeatureFlagOverrideDto>> SetOverrideAsync(string flagKey, Guid broadcasterId, SetFeatureFlagOverrideRequest request, Guid? actorUserId, CancellationToken ct = default);
    Task<Result> RemoveOverrideAsync(string flagKey, Guid broadcasterId, Guid? actorUserId, CancellationToken ct = default);
    Task<Result<FeatureFlagBlastRadiusDto>> PreviewGlobalToggleAsync(string flagKey, CancellationToken ct = default);
}
```
- `IsEnabledAsync` / `IsEnabledForAsync` / `EvaluateAsync` — read-only evaluation; the boolean result is cached via `ICacheService` (key `ff:{key}:{broadcasterId}`, 60 s TTL) and invalidated by `FeatureFlagChangedEvent`. No write. The per-subject consent gate is not evaluated (ambiguous for a channel flag).
- `SetOverrideAsync` — upserts a `FeatureFlagOverride` row for an existing channel, respecting `ExpiresAt`; emits the audit event + `FeatureFlagChangedEvent` (invalidates the cache). An unknown flag or channel is refused, never silently stored.
- `PreviewGlobalToggleAsync` — counts the active channels with no unexpired override that would feel a global flip (consequences visible before commit).

#### 3.5 `IAppSettingsService` — **NEW, not built** (supersedes ad-hoc `Configuration` access in `SystemController`)

Typed read/write over `AppSetting` (P.11), global and per-tenant, with secret handling routed to the token vault.

```csharp
public interface IAppSettingsService
{
    Task<Result<T>> GetGlobalAsync<T>(string category, string key, CancellationToken ct = default);
    Task<Result<T>> GetForTenantAsync<T>(string category, string key, CancellationToken ct = default); // current tenant
    Task<Result> SetGlobalAsync(SetAppSettingRequest request, CancellationToken ct = default);
    Task<Result> SetForTenantAsync(SetAppSettingRequest request, CancellationToken ct = default);
    Task<string?> GetSecretAsync(string category, string key, CancellationToken ct = default); // decrypts SecureValueCipher
}
```
- `Get*<T>` — reads `Value`, deserializes by `ValueType` (Newtonsoft.Json for `json`); `Failure("NOT_FOUND")` when absent. Never returns a decrypted secret (use `GetSecretAsync`).
- `Set*` — upsert on the unique key; when `IsSecret`, the plaintext is encrypted into `SecureValueCipher` via the token-vault adapter (never persisted to `Value`); emits `AppSettingChangedEvent`.
- `GetSecretAsync` — decrypts `SecureValueCipher` through the active `TokenVaultKind` adapter; null when unset.

#### 3.6 `ITenantSequenceAllocator` — portable per-tenant monotonic counter (schema §1.4, Q.3)

> **Owned by `event-store.md` §3.7** (full contract there: `Task<Result<long>> NextAsync(...)` + `Task<Result<long>> NextBlockAsync(...)`, provider-branched `SELECT … FOR UPDATE` / `BEGIN IMMEDIATE`). `economy.md` §7 also consumes this same interface (`PostgresTenantSequenceAllocator` / `SqliteTenantSequenceAllocator`). Listed here only because the deployment-profile adapter registry selects its provider-branched impl — this subsystem does not author it. Name and shape are the event-store's; the earlier draft's `ITenantSequenceService`/`Task<long>` form is superseded by the `Result<long>` contract.

Serializes per `(BroadcasterId, SequenceName)`; mutates the `TenantSequences` row inside the consuming write's `IUnitOfWork` transaction so the increment and the insert commit atomically (no double-position collision under concurrency).

#### 3.7 `IRateLimiterPartitionStore` — **NEW**, profile adapter (`Application/Common/Interfaces/`)

The ASP.NET Core `RateLimiter` policies (§5 host wiring) read the partition counter through this so SaaS is distributed. In-box limiter glue stays in the host; only the counter backing is abstracted.

```csharp
public interface IRateLimiterPartitionStore
{
    // Atomically increments the window counter for partitionKey and reports whether the
    // request is permitted under permitLimit for the given window. Distributed on SaaS.
    Task<RateLimitLease> AcquireAsync(string partitionKey, int permitLimit, TimeSpan window, CancellationToken ct = default);
}

public readonly record struct RateLimitLease(bool IsAcquired, int Remaining, TimeSpan RetryAfter);
```
- `AcquireAsync` — Redis adapter (`RedisRateLimiterPartitionStore`): atomic `INCR`+`EXPIRE` (or a fixed-window Lua script) so a limit holds cluster-wide. In-memory adapter (`InMemoryRateLimiterPartitionStore`): a per-instance fixed-window counter; correct for a single node.
- **As-built:** the store backs service-level throttles (Automation API command + pairing, marketplace). The ASP.NET `RateLimiter` tiers (§7 host wiring) sit directly on the in-box partitioned limiters and do **not** read this store, so on a multi-node deploy those tiers are per-instance.

#### 3.8 `IRunOnceGuard` — **NEW**, profile adapter

Gate hosted-service work that must fire once across a multi-node SaaS cluster. No-op on SQLite. **As-built, the guard is selected by the database provider, not the deployment mode** — any Postgres-backed profile can run two overlapping instances (the blue/green deploy topology), so all of them get the advisory-lock guard.

```csharp
public interface IRunOnceGuard
{
    // Tries to acquire a named lease (e.g. "timers:tick", "token-refresh"). Releases on dispose.
    // SQLite: always granted (NoOpRunOnceGuard). Postgres (self_host_full AND saas): pg advisory lock (PostgresRunOnceGuard).
    Task<IAsyncDisposable?> TryAcquireAsync(string resourceName, TimeSpan ttl, CancellationToken ct = default);
}
```
- `TryAcquireAsync` — returns a disposable lease on success, `null` when another instance holds it. Existing `BackgroundService`s (`TimerSchedulerService`, token refresh, stream poll) wrap their tick in this; the guard is a hard prerequisite for any multi-instance SaaS deployment (single-node lite is unaffected — the lease is always granted).

#### 3.9 `IScriptExecutor` — **consumed, not redefined** (owner: `custom-code.md` §3.1)

Declared here only because the deployment-profile registry **selects** the adapter; this subsystem registers the impl, it does not author the interface or the execution semantics. The authoritative contract is `custom-code.md` §3.1 — do **not** show a diverging body here:

```csharp
// AUTHORITATIVE: custom-code.md §3.1 (NomNomzBot.Application.Contracts.CustomCode). Reference only.
public interface IScriptExecutor
{
    ScriptRuntimeKind Runtime { get; }   // "jint" | "wasmtime" — diagnostics/health
    Task<Result<ScriptCompilation>> CompileAsync(string sourceCode, CancellationToken cancellationToken = default);
    Task<Result<ScriptExecutionOutcomeResult>> ExecuteAsync(
        ScriptExecutionRequest request, ScriptCapabilityGrant grant, IScriptHostBridge bridge,
        CancellationToken cancellationToken = default);
}
```
- Selected by `DeploymentProfileSnapshot.CodeExecutor`: SaaS = `WasmtimeScriptExecutor` (x86_64-Cranelift only); lite = `JintScriptExecutor`. Behavior/threat-model and the `ScriptCompilation`/`ScriptExecutionRequest`/`ScriptCapabilityGrant`/`ScriptExecutionOutcomeResult` types live in `custom-code.md`.
- **As-built status:** `JintScriptExecutor` is registered on **every** profile (Scoped, in `Infrastructure/CustomCode/Jint/`). `WasmtimeScriptExecutor` is **not built**; `CodeExecutor = Wasmtime` on the SaaS snapshot does not switch the adapter yet.
- **Two distinct enums, intentionally:** `CodeExecutorKind` (this subsystem's deployment-profile enum, P.12 — `{Wasmtime, Jint}`) selects *which adapter to register*; `ScriptRuntimeKind` (custom-code's runtime-identity enum) is what the registered adapter *reports about itself* via `Runtime`. They are not unified; the profile field maps to the executor choice, the interface property reports it.

#### 3.10 `ICacheService` / `IEventBus` — **EXTEND existing** (profile adapters)

`ICacheService` and `IEventBus` keep their **current signatures** (no surface change). What changes is the **DI-selected implementation** per §7: in-memory vs Redis (`ICacheService` re-based on `Microsoft.Extensions.Caching.Hybrid`), in-process `EventBus` vs `RedisEventBus`. No interface edit required; listed so the registry wiring is complete.

**As-built status:** `ICacheService` is `DistributedCacheService` (Redis `IDistributedCache`) when the cache provider is Redis **and** a connection string is set, else `MemoryCacheService`; it is **not** re-based on `HybridCache`, so there is no L1+L2 tier. `IEventBus` is the in-process `EventBus` wrapped in `JournalingEventBusDecorator` on **every** profile; `RedisEventBus` is **not built**. Paths: `Application/Abstractions/Caching/ICacheService.cs`, `Domain/Platform/Interfaces/IEventBus.cs`.

#### 3.11 Time is read through `TimeProvider` (the single clock)

There is **one** clock for the whole backend: the in-box .NET 10 `System.TimeProvider`. `TimeProvider.System` is registered as a **singleton**; every service / handler / `BackgroundService` that reads the current time injects `TimeProvider` and calls `GetUtcNow()`. This makes timers, cooldowns, TTL sweeps, billing periods, and rate-limit windows deterministically testable.

- **Direct `DateTimeOffset.UtcNow` / `DateTime.UtcNow` / `DateTime.Now` are banned outside the composition root** — they make time un-fakeable. The single tolerated default is `DomainEventBase.OccurredAt`'s initializer (§2.0); publishers needing determinism, and **all tests**, stamp `OccurredAt` from the injected `TimeProvider`.
- **All scheduling / expiry logic computes against the injected `TimeProvider`:** timer next-fire, cooldown `ExpiresAt`, cache/queue TTL, billing `PeriodStart`/`End`, and rate-limit windows. Tests drive these with a controlled/fake clock (`FakeTimeProvider`) — no real-clock waits.
- **Dependency:** `TimeProvider` is in-box BCL — no package (§8).

### 4. DTOs / contracts

Records, `Nullable` enabled. As-built, the feature-flag DTOs (`FeatureFlagDto`, `SetFeatureFlagRequest`, `SetFeatureFlagOverrideRequest`, `FeatureFlagOverrideDto`, `FeatureFlagBlastRadiusDto`) live in `NomNomzBot.Application/Abstractions/Platform/FeatureFlagDtos.cs`; the `FeatureFlagStateDto` / `AppSetting*` / `HealthReportDto` shapes below are **not built** as named types (`/health` writes an anonymous JSON object of the same shape). `StatusResponseDto<T>` / `PaginatedResponse<T>` (existing, `Application/DTOs/`) remain the envelopes — **not redefined here**.

```csharp
// --- Deployment profile ---
public sealed record DeploymentProfileDto(
    Guid InstanceId, string Mode, bool WasAutoDetected, string DbProvider, string CacheProvider,
    string EventSubTransport, string CodeExecutor, string TokenVault, string ExposureModel,
    bool RlsEnabled, string DefaultGuidanceLevel);

// --- Feature flags ---
public sealed record FeatureFlagStateDto(
    string Key, string? Description, bool Enabled, bool IsOverridden,
    int RolloutPercentage, string? MinTierKey, string? RequiresConsent, DateTimeOffset? OverrideExpiresAt);

public sealed record SetFeatureFlagOverrideRequest(string FlagKey, bool IsEnabled, string? Reason, DateTimeOffset? ExpiresAt);

// --- App settings ---
public sealed record SetAppSettingRequest(string Category, string Key, string Value, string ValueType, bool IsSecret);
public sealed record AppSettingDto(string Category, string Key, string? Value, string ValueType, bool IsSecret, int ConfigSchemaVersion);

// --- Health (read model surfaced at /health) ---
public sealed record HealthReportDto(string Status, IReadOnlyList<HealthEntryDto> Checks, int TotalDurationMs);
public sealed record HealthEntryDto(string Name, string Status, string? Description, int DurationMs, IReadOnlyList<string> Tags);

// --- Problem details (RFC 9457) emitted by the exception handler; informational shape ---
// type, title, status, detail, instance, traceId — produced by AddProblemDetails(); not a hand-rolled record.
```

### 5. Controller endpoints

There is **no `PlatformController`**. Platform-wide feature flags are `FeatureFlagAdminController` (`NomNomzBot.Api/Controllers/V1/`, extends `BaseController`, `[ApiVersion("1.0")]`, `[PlatformPlane]`, `[Authorize(Policy = "featureflag:write")]`, route prefix `api/v{version:apiVersion}/admin/feature-flags`). The `GET /platform/profile` route and the `/platform/settings` GET/PUT routes once listed here are **not built** (no `IAppSettingsService`; the resolved profile is read through the setup/system surface). Health endpoints are minimal-API maps in `Program.cs`. Per-channel feature toggles are a different surface: `FeaturesController` (`/channels/{channelId}/features`, Gate-2 `feature:read` / `feature:write`).

**Wire id format.** Owned ids (channels, users, resources) are stored as UUIDv7 `Guid`s and travel on the wire as 26-char Crockford-base32 **ULID strings**. The single codec is `OwnedIdCodec` (`NomNomzBot.Domain/Platform/OwnedIdCodec.cs`; `Encode(Guid)` / `TryDecode(string)`, which accepts a ULID or a raw Guid). JSON bodies use `UlidGuidJsonConverter` on REST and on the SignalR JSON protocol. Route templates are `{channelId}` **strings** (decoded by the tenant middleware and controllers), and `{x:guid}` route constraints are swapped for `UlidOrGuidRouteConstraint` so a ULID in a `{id:guid}` segment still matches. A free-form resource-reference field (for example a pipeline step's `code_script_id`) is normalised to a canonical Guid at the save boundary. A field that reads such an id with a bare `Guid.TryParse` fails silently on a ULID — always go through `OwnedIdCodec`.

**Role gate.** Gate 1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist and be Active; **entry ≠ permission**, all floors live in Gate 2, so every tenant-scoped action MUST carry a Gate-2 key or a documented exemption). Gate 2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the Gate-2 action-key column before the service call (403 `FORBIDDEN` when below). Plane-C rows = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, …)` (platform IAM, `IamRoleAssignments`/`IamPermissions`, C.x; no community/management role); the ASP.NET `[Authorize(Policy="<key>")]` policy-name **is** the permission key verbatim. The keys are seeded global `ActionDefinition`s (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`.

| Route | Verb | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `/api/v1/admin/feature-flags` | GET | — | `StatusResponseDto<IReadOnlyList<FeatureFlagDto>>` | platform · `featureflag:write` (read tier) |
| `/api/v1/admin/feature-flags` | PUT | `SetFeatureFlagRequest` | `StatusResponseDto<FeatureFlagDto>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/overrides` | GET | — | `StatusResponseDto<IReadOnlyList<FeatureFlagOverrideDto>>` | platform · `featureflag:write` (read tier) |
| `/api/v1/admin/feature-flags/{flagKey}/overrides/{broadcasterId}` | PUT | `SetFeatureFlagOverrideRequest` | `StatusResponseDto<FeatureFlagOverrideDto>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/{flagKey}/overrides/{broadcasterId}` | DELETE | — | `StatusResponseDto<object>` | platform · `featureflag:write` (security-sensitive tier) |
| `/api/v1/admin/feature-flags/{flagKey}/blast-radius` | GET | — | `StatusResponseDto<FeatureFlagBlastRadiusDto>` | platform · `featureflag:write` (read tier) |
| `/health` | GET | — | health report JSON (`status`, `checks[]`, `totalDurationMs`) | — (anonymous, existing `Program` map) |
| `/health/live` | GET | — | `{ status }` | — (anonymous, liveness, no deps) |
| `/health/ready` | GET | — | health report JSON (ready-tagged) | — (anonymous, readiness gate; fails as soon as graceful shutdown starts) |
| `/health/version` | GET | — | `{ version }` (informational assembly version, semver/git when stamped) | — (anonymous; lets an operator verify which build is deployed) |

All error paths flow through `BaseController.ResultResponse(...)` → the existing `ErrorCode` → HTTP map (`FORBIDDEN`→403, `NOT_FOUND`→404, `VALIDATION_FAILED`→400, `RATE_LIMITED`→429, …). **Rate limiting is tiered by task type (PRODUCT-ALIGNMENT D11), never one bucket.** `BaseController` defaults to `write-cheap`; `RateLimitReadTierConvention` moves GET/HEAD actions to `read`; a controller that declares its own `[EnableRateLimiting]` (admin, anonymous, auth) keeps its choice. The tier names are the `RateLimitPolicyNames` constants (see §7 host wiring).

### 6. Pipeline actions

None. This subsystem owns no `ICommandAction` / `ICommandCondition`. (Pipeline actions are owned by the pipeline-engine subsystem.)

### 7. DI registration

Profile-independent registrations augment the existing `AddInfrastructure(...)` (`Infrastructure/DependencyInjection.cs`); profile-dependent ones were specced to move behind a new `AddDeploymentAdapters(IServiceCollection, DeploymentProfileSnapshot)` called from `Program` **after** `IDeploymentProfileService.DetectAndPersistAsync` resolves the profile. **As-built, `AddDeploymentAdapters` does not exist**: the same branching (`DbProviderKind`, `CacheProviderKind`) is inline in `AddInfrastructure(...)` (`NomNomzBot.Infrastructure/DependencyInjection.cs`).

**Profile-independent (always):**

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `ICurrentTenantService` | `CurrentTenantService` | Scoped | BUILT; `BroadcasterId` widened to `Guid?` |
| `IChannelAccessService` | `ChannelAccessService` | Scoped | BUILT; `string` ids, Active-channel entry check, owner-channel resolver added (§3.2) |
| `IDeploymentProfileService` | `DeploymentProfileService` | Singleton | detector + `Current` accessor |
| `IFeatureFlagService` | `FeatureFlagService` | Scoped | BUILT; reads tenant from `ICurrentTenantService`; write side is `IFeatureFlagAdminService` |
| `IAppSettingsService` | `AppSettingsService` | Scoped | NOT BUILT; secret read/write via token-vault adapter |
| `ITenantSequenceAllocator` | `TenantSequenceAllocator` | Scoped | owned by event-store §3.7; shares the request `IUnitOfWork` transaction (registered once, consumed by event-store + economy) |
| `TenantStampInterceptor` | (self) | Scoped | EXISTING; `Guid` widen |
| `TenantRlsConnectionInterceptor` | (self) | Scoped | NOT BUILT; Postgres-only `SET/RESET app.tenant_id` (registered only when `RlsEnabled`). Postgres isolation today is the app-level named query filter. |
| `TenantResolutionMiddleware` | (self) | per-request | BUILT; IDOR fix; `NomNomzBot.Api/Middleware/` |

**Profile-dependent adapters (selected by `DeploymentProfileSnapshot`):**

| Interface | `saas` impl | `self_host_*` impl | Lifetime | Switch field | As-built status |
|---|---|---|---|---|---|
| `AppDbContext` provider | `UseNpgsql` (+ RLS interceptor) | `UseSqlite` | Scoped (DbContext) | `DbProvider` | BUILT for Npgsql and SQLite (two migration assemblies); the RLS interceptor is NOT BUILT |
| `ICacheService` | `HybridCacheService` (L1+Redis L2) | `HybridCacheService` (L1 only) | Singleton | `CacheProvider` | PARTIAL: `DistributedCacheService` (Redis) / `MemoryCacheService`; no `HybridCache` |
| `IEventBus` | `RedisEventBus` | `EventBus` (in-process) | Singleton | `CacheProvider` | PARTIAL: in-process `EventBus` + `JournalingEventBusDecorator` on every profile; `RedisEventBus` NOT BUILT |
| `IScriptExecutor` | `WasmtimeScriptExecutor` | `JintScriptExecutor` | Singleton | `CodeExecutor` | PARTIAL: `JintScriptExecutor` (Scoped) on every profile; Wasmtime NOT BUILT |
| token-vault | `kms_envelope` (Azure Key Vault) | `local_aes` (file keystore) | Singleton | `TokenVault` | PARTIAL: `IKeyVault` → `OsSecureStoreKeyVault` (`local_aes`) on every profile; KMS envelope NOT BUILT |
| EventSub transport | conduit+webhook | `ClientWebSocket` | Singleton/Hosted | `EventSubTransport` | PARTIAL: `WebSocketEventSubTransport` on every profile; conduit mode opt-in via `EventSub:Conduits:Enabled`; webhook NOT BUILT |
| `IRateLimiterPartitionStore` | `RedisRateLimiterPartitionStore` | `InMemoryRateLimiterPartitionStore` | Singleton | `CacheProvider` | BUILT; consumed by Automation API + marketplace, not by the ASP.NET tiers |
| `IRunOnceGuard` | `PostgresRunOnceGuard` | `NoOpRunOnceGuard` | Singleton | `Mode` | BUILT, but switched by `DbProvider` (Postgres → advisory lock, SQLite → no-op) |

> `IScriptExecutor` is specced **Singleton** (not Scoped; as-built it is registered Scoped): the executor pools/pre-instantiates its runtime engines
> (one hardened Wasmtime `Engine`/`Config` + module cache; the Jint `JintEngineFactory`) and reuses them across
> calls — per-execution state lives in the fresh Wasmtime `Store` / grant, not the executor. Owner spec:
> `custom-code.md` §7 / `code-execution-sandbox.md` §11.1.

**Host wiring (`Program.cs`) — as-built status:**
- **Exception handling — NOT BUILT as specced.** RFC 9457 `AddProblemDetails()` + `IExceptionHandler` + `UseExceptionHandler()` is not wired. `GlobalExceptionMiddleware` (`Api/Middleware/`) stays; failures return the `{ status, message }` `StatusResponseDto` envelope with a `traceId`. Problem-details JSON is not emitted.
- `AddApiVersioning(...).AddMvc()` is built; `.AddApiExplorer(...)` is **not** (OpenAPI is `AddOpenApi` + Scalar, exposed in Development or when `Api:ExposeDocs=true`).
- **Rate limiting — D11 tiers.** `AddRateLimiter(options => options.AddNomNomzRateLimitPolicies())` registers one named policy per tier, named by `RateLimitPolicyNames`: `read`, `write-cheap`, `write-expensive`, `auth`, `device-poll`, `anonymous`, `admin` — plus `security-sensitive` (`SecuritySensitiveRateLimitPolicy`). Each tier's permit limit, window and partition key live in its own `*RateLimitPolicy` class under `Api/RateLimiting/`; this spec does not restate the numbers. Partitioning: `read` / `write-cheap` per user (IP fallback), `write-expensive` per channel, `auth` / `device-poll` / `anonymous` per IP, `admin` per principal. Every 429 carries `Retry-After`. The tiers use the in-box partitioned limiter, not `IRateLimiterPartitionStore` (§3.7).
- Health: `AddNpgSql` only when the resolved DB provider is Postgres, else `AddDbContextCheck<AppDbContext>` (SQLite); the Redis check only on the Redis profile (a healthy "in-memory" stub when no connection string is set). Tags `db`/`cache`/`ready` preserved. Also registered: `pending-migrations` (`ready`), `eventsub` (informational, not a serving prerequisite), an EventSub handover-readiness check, and a `shutdown` check (`ready`) that fails `/health/ready` the moment graceful shutdown starts while `/health/live` stays healthy (blue/green drain).
- **SignalR — MessagePack and backplane NOT BUILT.** `AddSignalR(...)` uses the **JSON** protocol with `UlidGuidJsonConverter`; there is no `AddMessagePackProtocol()` and no `AddStackExchangeRedis()` backplane, so hub fan-out is per instance. Hubs are mapped with `AllowStatefulReconnects = true`.
- **Middleware order (as-built, `Program.cs`):** `UseForwardedHeaders` → `GlobalExceptionMiddleware` → `RequestLoggingMiddleware` → baseline security-header lambda → `SecurityHeadersMiddleware` → OpenAPI/Scalar (Development or `Api:ExposeDocs`) → `UseHttpsRedirection` (non-Production only) → `UseResponseCompression` → `UseStaticFiles` (dashboard bundle) → `UseCors` → `UseRateLimiter` → `UseAuthentication` → **`TenantResolutionMiddleware`** → `UseAuthorization` → `MapControllers` → hubs → `UseWebSockets` + automation stream → health maps → SPA fallback. Tenant resolution sits **between** authentication and authorization on purpose: it needs the authenticated principal, and the Gate-2 `[RequireAction]` policies read the resolved tenant. Placing it after `UseAuthorization` made every channel-scoped action check tenant-less (an unconditional 403).

**SignalR hub registration + auth (existing maps in `Program`, behavior locked here):**

| Hub | Path | Auth | Tenant binding |
|---|---|---|---|
| `DashboardHub` | `/hubs/dashboard` | `[Authorize]` (user JWT via `?access_token=`) | `JoinChannel(Guid)` validates via `IChannelAccessService.CanResolveTenantAsync` before group-add (fixes today's unchecked join); group `channel-{broadcasterId}` |
| `OverlayHub` | `/hubs/overlay` | per-channel **OverlayToken** (query `?token=`), validated once at connect against `Channels.OverlayToken`; **not** the user JWT | `Context.Items["BroadcasterId"] = Channels.Id`; group `widget-{broadcasterId}-{widgetId}` |
| `OBSRelayHub` | `/hubs/obs` | `[Authorize]` | resolves to the caller's **own channel** (`ResolveOwnChannelAsync`), not the raw `userId` (fixes today's `obs-{userId}` group) |
| `AdminHub` | `/hubs/admin` | `[Authorize]` + Plane C role (replaces `[Authorize(Roles="admin")]` with an IAM policy `iam:manage`) | platform-wide; no tenant group |

Token scrubbing: `access_token` / overlay `token` are stripped from logs (`RequestLoggingMiddleware` + SignalR). `WithStatefulReconnect` + fresh-token-on-reconnect for overlay sockets.

**Private & role-scoped lanes (DashboardHub).** Channel groups give tenant isolation; they do **not** separate per-user or mod-only traffic. So a `DashboardHub` connection joins up to three lanes, and every realtime event is emitted to the **narrowest** one it is allowed to use:

- `user-{userId}` — joined on connect. **Private to one person** (e.g. "your data export is ready", a personal alert). `Clients.Group($"user-{userId}")`.
- `channel-{broadcasterId}` — joined on `JoinChannel` after `CanResolveTenantAsync`. **Channel-wide, non-sensitive** feed (chat, stats, public alerts).
- `channel-{broadcasterId}:mods` — joined **only** when the caller's resolved effective `ManagementRole ≥ Moderator` for that channel (`IActionAuthorizationService`/`IRoleResolver`). **Mod-only** events: moderation queue, viewer reports, AutoMod held-message queue — anything carrying viewer PII or moderation context. A delegated analytics-only viewer is not in this group and never receives it.

**Audience routing.** Every realtime event declares an `Audience` (`Public` | `Channel` | `Mods` | `User`); its **hub broadcaster** (`Api/Hubs/Broadcasters`, per `backend-structure.md`) emits to exactly that lane — **never `Clients.All`, never broader than the audience**. PII-bearing events MUST be `Mods` or `User`; `Public` is overlay-only (`OverlayHub`, no PII). The broadcaster fails closed: an event with no declared audience is not sent.

```csharp
public enum RealtimeAudience { Public, Channel, Mods, User }

// A hub broadcaster routes by the event's declared audience — never wider.
public interface IRealtimeEnvelope
{
    RealtimeAudience Audience { get; }
    Guid BroadcasterId { get; }   // the channel lane
    Guid? UserId { get; }         // required when Audience == User
}
```

### 8. Dependencies (from the stack doc)

- **Microsoft.AspNetCore.*** (in-box .NET 10): controllers, CORS, **RateLimiting**, **HealthChecks**, **ProblemDetails**, host. 2nd-party.
- **Asp.Versioning.Mvc + .Mvc.ApiExplorer** 10.0.0 — versioning + per-version OpenAPI groups.
- **Microsoft.AspNetCore.OpenApi** 10.0.9 + **Scalar.AspNetCore** 2.14.14 (dev UI) — API docs.
- **Microsoft.AspNetCore.SignalR** (JSON protocol as-built). **.Protocols.MessagePack** and **.StackExchangeRedis** (SaaS backplane) are specced but **not built** — not referenced.
- **Microsoft.Extensions.Caching.Hybrid** 10.7.0 (`ICacheService` L1/L1+L2) + **Microsoft.Extensions.Caching.StackExchangeRedis** 10.0.8 (SaaS L2).
- **StackExchange.Redis** 2.13.17 (pinned) — `RedisEventBus`, `RedisRateLimiterPartitionStore`, SignalR backplane, run-once.
- **Microsoft.EntityFrameworkCore** 10.0.9 — **named query filters** (tenant + soft-delete); **Npgsql.EntityFrameworkCore.PostgreSQL** 10.0.2 (Postgres + RLS) / **Microsoft.EntityFrameworkCore.Sqlite** 10.0.9 (lite); **SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3**.
- **DistributedLock.Postgres** 1.3.1 (SaaS `IRunOnceGuard`; or ~20 LOC `pg_try_advisory_lock`).
- **Newtonsoft.Json** — `[VC:JSON]` value-converter serialization (per binding conventions); `System.Text.Json` stays the controller/SignalR wire serializer.
- **System.Threading.RateLimiter** (in-box) — partitioned limiter the host policies sit on.
- **System.TimeProvider** (in-box BCL, no package) — the single clock (§3.11); `TimeProvider.System` singleton, `GetUtcNow()` everywhere; `FakeTimeProvider` in tests.
- **OpenTelemetry** (`ILogger` + `[LoggerMessage]` + OTLP) — replaces Serilog; `tenant_id` low-cardinality scope, no PII/token logging.
- `IScriptExecutor` adapters pull **Wasmtime** 44.0.0 (SaaS) / **Jint** 4.9.2 (lite) — registered here, authored by the sandbox subsystem.

### 9. Decisions (resolved)

This subsystem fixes five live defects, all specified above: the IDOR in `TenantResolutionMiddleware`, the no-op tenant query filter, the `string`→`Guid` `BroadcasterId` widen, the hard-wired Postgres/Redis adapters, and the unchecked `DashboardHub.JoinChannel`.

The ten cross-cutting design decisions are settled as follows:

- **Rate limiting is tiered by task type (D11).** The host policies are the `RateLimitPolicyNames` tiers on the in-box partitioned limiter (§7). `IRateLimiterPartitionStore` (§3.7) is a profile adapter — Redis-backed and cluster-wide on the Redis profile, in-memory per-instance on lite — used by service-level throttles, not by those tiers.
- **`IRunOnceGuard` (§3.8) is the cluster-singleton primitive.** It is a hard prerequisite for any multi-instance deployment. It is a no-op on SQLite (the lease is always granted) and the advisory-lock guard on every Postgres-backed profile.
- **Lite logging is console-only.** OpenTelemetry (`ILogger` + `[LoggerMessage]` + OTLP) is the logging stack; lite emits to console, SaaS exports OTLP. No Serilog.
- **DataProtection uses the EF Core key ring on `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` ≥ 10.0.7**, persisting keys to the database so all instances share one ring.
- **Tenant isolation is RLS + named query filter on Postgres, app-filter-only on SQLite.** `RlsEnabled` (P.12) is true only for the Postgres profile; the `TenantRlsConnectionInterceptor` is registered solely then.
- **Secrets route through the token-vault adapter** selected by `TokenVaultKind`: KMS envelope (Azure Key Vault) on SaaS, local AES file keystore on lite. Plaintext never lands in `AppSetting.Value`.
- **EventSub transport is `ClientWebSocket` on every profile.** Conduit mode is opt-in (`EventSub:Conduits:Enabled`, off by default); a webhook transport is not built (§3.3, §7).
- **The Redis health check is conditional on `CacheProvider == Redis`** — present on the Redis profile, absent on lite. The SignalR backplane is specced the same way but **not built**.
- **The script executor is profile-selected and Singleton:** Wasmtime on SaaS, Jint on lite (§3.9, §7).
- **The deployment profile is auto-detected once at boot** by `IDeploymentProfileService.DetectAndPersistAsync`, honoring an explicit `App__DeploymentMode` override, and is immutable for the process lifetime (§3.3).
- **Host capabilities are probed at setup and drive first-run sizing.** On first run `DetectAndPersistAsync` probes CPU cores + available memory and sizes the worker pools / concurrency / resource limits (`Scaling:*`, `scaling-qos.md` §9) to fit the host — especially for self-host on arbitrary hardware — always yielding to an explicit operator override (§3.3).
- **Setup guidance level is a first-run "Simple vs Advanced" wizard choice, never a silent default.** Simple → `Novice`, Advanced → `Expert`; the answer is persisted as `DeploymentProfile.DefaultGuidanceLevel` (the per-user seed default), falling back to `Novice` (Simple) only when the wizard is bypassed (§3.3).

- **SQLite Guid comparison is case-insensitive by collation — raw SQL must say `COLLATE BINARY` to opt out.** `Microsoft.Data.Sqlite` binds and stores a `Guid` as UPPERCASE hyphenated text, and SQLite text comparison is case-sensitive, so a row holding a non-canonical Guid was invisible to every query that compared it. It bit three times: an `UPDATE ... WHERE Id` matching 0 rows (`DbUpdateConcurrencyException`), `DefaultCommandsSeeder` crashing self-host boot with `FOREIGN KEY constraint failed`, and — the real blast radius — the global tenant query filter silently dropping such a row from every tenant-scoped query. The fix is `NOCASE` collation on every Guid column, applied only when `Database.IsSqlite()` (`ProviderCompatibilityExtensions`, SQLite migration `AddGuidNocaseCollationSqlite`); Postgres uses native `uuid` and is untouched. It folds letter case only, so tenant isolation is not weakened. **The trap:** any raw SQL that depends on case-sensitive Guid comparison must now write `COLLATE BINARY` explicitly — the seeder's own `Id <> upper(Id)` self-heal check silently stopped matching until it was given that override.

**Dependency, not a caveat:** the HS256→RS256/ES256 signing migration is a prerequisite for federation across instances. This subsystem's hub/middleware auth works on either signing scheme and does not block on that migration — federation does.

## platform-identity

**Sources (authoritative):** `identity-auth.md` (auth surface this extends), `2026-06-16-database-schema.md` (Domain A), the multi-platform readiness audit (2026-07-04), `roles-permissions.md` (planes/gates), `federation-oidc.md` (SSO — a *different* concern: operator/enterprise SSO into the platform, not streamer platform identity).

**Goal.** Login and account identity are **platform-agnostic**: a provider is a registered descriptor, and any platform can be the first login (`PRODUCT-ALIGNMENT.md` D2). The identity table (`UserIdentity`) and the generic seams (`IUserIdentityService`, `ILoginProviderRegistry`, and the two provider seams `ILoginIdentityProvider` for device flow and `IAuthCodeLoginProvider` for auth-code + PKCE) exist; Twitch, Kick, YouTube and X are all shipped login providers (§3.2). `User.TwitchUserId` / `Channel.TwitchChannelId` remain maintained projections for the Helix hot paths.

### 0. Model

- A **User** is the internal person (UUIDv7 `Id`, the only FK target). A user has **1..n linked external identities**, at most one per provider.
- A **UserIdentity** is one proven external account (`(Provider, ProviderUserId)` unique across the system). Any linked identity can log the user in. Exactly one identity is **primary** (display/default; seeds `User.Username`/avatar refresh).
- A **Channel** is the streamer's ONE channel = the tenant (`BroadcasterId`), spanning platforms. Each platform presence is a **`PlatformConnection`** row under it (`ChannelId`, `Provider`, `ExternalChannelId`, …). A streamer live on Twitch **and** YouTube has one Channel and two PlatformConnections — one set of commands/timers/settings/economy fanning out to every connected platform (decided §9.4, `PRODUCT-ALIGNMENT.md` D1). Vocabulary: **channel** = the tenant; **platform connection** = one platform's presence under it.
- **Tokens never live on the identity.** The vault (`IntegrationConnection` + `IntegrationToken`, identity-auth §3.4) stays the single token store; `UserIdentity.ConnectionId` points at the login connection (`BroadcasterId = null` = user-level, the existing global shape).
- **Denormalized projections stay.** `User.TwitchUserId` and `Channel.TwitchChannelId` are hot-path projections of the Twitch identity/channel rows — maintained by this subsystem, **nullable** once the identity table lands (a YouTube-only user has none). `User.Platform` = the primary identity's provider.

### 1. Entities

| Entity | Schema | Base | Key fields (type) | Notes |
|---|---|---|---|---|
| `UserIdentity` | A.6 (new) | `SoftDeletableEntity` | `Id Guid` PK; `UserId Guid` FK→User; `Provider string(20)` [VC:enum `Platform` = `twitch\|kick\|youtube\|twitter`]; `ProviderUserId string(100)`; `ProviderUsername string(255)`; `ProviderDisplayName string(255)?`; `ProviderAvatarUrl string(2048)?`; `IsPrimary bool`; `ConnectionId Guid?` FK→IntegrationConnection; `LinkedAt DateTime`; `LastLoginAt DateTime?` | **Unique** `(Provider, ProviderUserId)`; **unique** `(UserId, Provider)` (one identity per provider per user; a second account of the same provider is refused, §3.1). GLOBAL (not tenant-scoped). |
| `User` (extend) | A.1 | — | `TwitchUserId` → **nullable**; `Platform` = primary identity's provider (projection) | Backfill migration §8. No other column changes. |
| `Channel` (extend) | A.2 | — | `TwitchChannelId` → **nullable** projection (filled iff a `twitch` PlatformConnection exists); `OwnerUserId` stays **unique** (one Channel per owner) | The tenant. Platforms attach as `PlatformConnection` rows. **As built** the entity still carries `Provider` and `ExternalChannelId` (backfilled `twitch`); removing them is the target (S019-remaining). **Open owner question:** does `Channel.Provider` stay as a projection of the primary connection, or is it removed? Invariant (TARGET, not enforced yet): `OwnerUserId` holds a `UserIdentity` for every `PlatformConnection.Provider` (enforced at connect and at unlink §3.1). |
| `PlatformConnection` | A.7 (new) | `SoftDeletableEntity` | `Id Guid` PK; `ChannelId Guid` FK→Channel (= `BroadcasterId`, Index); `Provider string(20)` [VC:enum `Platform` = `twitch\|kick\|youtube\|twitter`]; `ExternalChannelId string(100)`; `DisplayName string(255)` (the platform-side channel name); `IsPrimary bool` (display/default target); `IsLive bool`. **TARGET, not built:** `ConnectionId Guid?` FK→IntegrationConnection (the platform's streamer token) and `ConnectedAt DateTime`. | **Unique** `(Provider, ExternalChannelId)` (built); **unique** `(ChannelId, Provider)` (one presence per platform per channel) is TARGET — as built `ChannelId` carries a plain index. Tenant-scoped (`BroadcasterId = ChannelId`). As built the Twitch login provisioner stamps one primary row for a brand-new channel (S019b); attaching a second platform to an existing channel is S019-remaining. The target: every per-platform subsystem (chat ingest, EventSub/webhooks, API actor, moderation fan-out, SR item `Provider`) keys its platform leg on this row; all tenant scoping stays on the one Channel. |
| `EventJournal` (extend) | O.x | — | `ActorTwitchUserId` → **`ActorExternalUserId string(100)?`** + new `ActorProvider string(20)?` | Same migration; writers also resolve and store internal `ActorUserId` where they already do — raw external id+provider are kept for audit fidelity. |

### 2. Domain events

Sealed records on `DomainEventBase` (platform-conventions §2.0); user-level events carry `BroadcasterId = Guid.Empty` (platform sentinel).

```csharp
public sealed record UserIdentityLinkedEvent(Guid UserId, string Provider, string ProviderUserId, string ProviderUsername) : DomainEventBase;
public sealed record UserIdentityUnlinkedEvent(Guid UserId, string Provider, string ProviderUserId, string Reason) : DomainEventBase;
public sealed record PrimaryIdentityChangedEvent(Guid UserId, string Provider) : DomainEventBase;
public sealed record ViewerRowAbsorbedEvent(Guid AbsorbedUserId, Guid IntoUserId, string Provider, string ProviderUserId) : DomainEventBase;
```

### 3. Service interfaces

#### 3.1 `IUserIdentityService` — new, Application `Abstractions/Identity/`

```csharp
public interface IUserIdentityService
{
    // All identities of a user, primary first.
    Task<Result<IReadOnlyList<UserIdentityDto>>> ListAsync(Guid userId, CancellationToken ct = default);

    // Resolve an external (provider, providerUserId) to the internal user — the ONE lookup every
    // ingest path (chat, EventSub, roster/standing sync, journal attribution) routes through.
    // getOrCreate=true applies the viewer-identity rule (a chatter IS a User row): creates the
    // User + UserIdentity pair when unseen; false + unseen => IDENTITY_NOT_FOUND.
    Task<Result<Guid>> ResolveUserAsync(string provider, string providerUserId, bool getOrCreate, CancellationToken ct = default);

    // AS BUILT: attach a proven external identity to the CALLER's account as a NON-primary identity (called by the
    // link flow AFTER the OAuth proof; the provider comes from proof.Provider). Idempotent when the identity is
    // already this user's. Identity bound to a DIFFERENT user -> IDENTITY_ALREADY_LINKED; this user already holds
    // an identity for that provider -> PROVIDER_ALREADY_LINKED (both 409). Publishes UserIdentityLinkedEvent.
    // TARGET (S024): an identity bound to a BARE VIEWER row is absorbed (§3.1a) instead of refused; a real
    // account keeps returning a conflict (IDENTITY_IN_USE, §9.2).
    Task<Result<UserIdentityDto>> LinkAsync(Guid userId, ExternalIdentityProof proof, CancellationToken ct = default);

    // AS BUILT: unlinks by identity id (not provider key). Refuses the primary identity (PRIMARY_IDENTITY — set
    // another primary first), the user's last identity (LAST_IDENTITY) and an id that is not the caller's
    // (IDENTITY_NOT_FOUND). Soft-deletes the row, frees both unique slots, publishes UserIdentityUnlinkedEvent.
    // TARGET, not built: refuse the provider of a non-suspended owned channel (CHANNEL_DEPENDS_ON_IDENTITY — the
    // channel's API actor would vanish); revoke the login connection's tokens via the vault; audit-log.
    Task<Result> UnlinkAsync(Guid userId, Guid identityId, CancellationToken ct = default);

    // AS BUILT: moves the single IsPrimary marker to identityId and points User.Platform at its provider;
    // returns the new primary. Publishes PrimaryIdentityChangedEvent. TARGET: also refresh User.Username/
    // DisplayName/avatar from the new primary.
    Task<Result<UserIdentityDto>> SetPrimaryAsync(Guid userId, Guid identityId, CancellationToken ct = default);

    // AS BUILT (identity-table half of absorption, §3.1a): re-parents the absorbed user's identities onto the
    // survivor as non-primary, drops any whose provider the survivor already holds, guarantees exactly one primary.
    Task<Result> MergeIdentitiesAsync(Guid survivingUserId, Guid absorbedUserId, CancellationToken ct = default);
}
```

`ExternalIdentityProof` = `sealed record (string Provider, string ProviderUserId, string Username, string? DisplayName, string? AvatarUrl, Guid? ConnectionId)` — produced only by the OAuth handlers (device poll / code callback), never from client input.

#### 3.1a Viewer-row absorption (the only merge that exists) — TARGET, not built (S024)

**As built:** `LinkAsync` never absorbs — an identity bound to any other user returns `IDENTITY_ALREADY_LINKED`. `MergeIdentitiesAsync` (§3.1) moves the identity rows only. The `ViewerRowAbsorbedEvent` type is defined but nothing publishes it, and `IViewerMergeParticipant` does not exist yet.

**Target:** when `LinkAsync` finds the identity bound to another `User` that is a **bare viewer row** — owns no `Channel`, has no `ChannelMembership`, `IsPlatformPrincipal == false`, `IsBot == false` — the row is **absorbed** in one `IUnitOfWork` transaction: every domain that stores per-viewer state re-keys `AbsorbedUserId → IntoUserId`, the husk row is soft-deleted (`IsAnonymized` untouched), `ViewerRowAbsorbedEvent` is published, and the identity moves. Re-keying is decentralized: each owning domain registers an

```csharp
public interface IViewerMergeParticipant   // auto-discovered like SeedOnOnboarding handlers
{
    // Re-key all rows owned by this domain from absorbed -> into. Idempotent; unique-collision
    // rule: when `into` already has a row for the same (BroadcasterId, ...) key, KEEP `into`'s row
    // and fold counters/balances additively where the domain defines addition (currency balances,
    // watch minutes); otherwise drop the absorbed duplicate.
    Task MergeAsync(Guid absorbedUserId, Guid intoUserId, CancellationToken ct);
}
```

Required participant set (each in its owning module; the build is S024): community standings, viewer restrictions (`ChannelViewerRestriction`, moderation.md J.12), currency accounts + ledger, per-viewer data store, quotes authorship, analytics viewer aggregates, TTS voice prefs, pronoun choice, permit grants, song-request history/trust, giveaway entries. A **real** account (owns a channel / has memberships / principal / bot) is **never** merged — `IDENTITY_IN_USE`; the user must unlink from that account first (§9.2).

#### 3.2 `ILoginProviderRegistry` + descriptors — new

Same descriptor pattern as integration OAuth (a provider is data, not a fork):

```csharp
public sealed record LoginProviderDescriptor(
    string Key,                       // "twitch" | "youtube" | "kick" | "twitter"
    string DisplayName,               // "Twitch" | "YouTube" | "Kick" | "X"
    LoginFlows SupportedFlows,        // [Flags] DeviceCode | AuthCodePkce | AuthCode
    string FeatureFlagKey,            // operator kill-switch per deployment ("" = always on; EVERY shipped provider ships "", PRODUCT-ALIGNMENT D2)
    IReadOnlyList<string> LoginScopes // minimal identify scopes for a LOGIN (not streamer scopes)
);

public interface ILoginProviderRegistry
{
    IReadOnlyList<LoginProviderDescriptor> All { get; }
    // Enabled = descriptor registered AND (FeatureFlagKey == "" OR that flag resolves true) AND the provider's OAuth
    // client id is configured. The client-id check is a SEPARATE hide rule, not a shipping flag: a provider with no
    // client id would answer 503 on its authorize/device call, so it is reported enabled=false and the login screen
    // shows no dead button. Twitch's client id is a required boot credential, so it is never hidden.
    Task<IReadOnlyList<LoginProviderDescriptor>> EnabledAsync(CancellationToken ct = default);
    Result<LoginProviderDescriptor> Get(string key);
}

public interface ILoginIdentityProvider    // device-flow providers, one per descriptor, keyed by Key
{
    string Key { get; }
    // Device-code pair (twitch via the established AuthService flow; youtube via the Google device flow).
    Task<Result<DeviceCodeStartDto>> StartDeviceAsync(CancellationToken ct = default);
    Task<Result<ExternalIdentityProof>> PollDeviceAsync(string deviceCode, CancellationToken ct = default);
}

public interface IAuthCodeLoginProvider    // auth-code + PKCE providers (kick, twitter), one per descriptor
{
    string Key { get; }
    Task<Result<Uri>> BuildAuthorizeUrlAsync(string state, string redirectUri, string codeChallenge, CancellationToken ct = default);
    Task<Result<ExternalIdentityProof>> ExchangeCodeAsync(string code, string redirectUri, string codeVerifier, CancellationToken ct = default);
}
```

Shipped registrations (all always on, flag `""` — `PRODUCT-ALIGNMENT.md` D2): **twitch** (`DeviceCode | AuthCode`), **youtube** (`DeviceCode | AuthCode`), **kick** (`AuthCodePkce`), **twitter** (`AuthCodePkce`, display "X"). As built the implementations are `GoogleYouTubeLoginProvider` (`ILoginIdentityProvider`), `KickLoginProvider` and `TwitterLoginProvider` (`IAuthCodeLoginProvider`); Twitch device login runs through `IAuthService.StartTwitchDeviceLoginAsync`, not a provider class. The login screen renders the providers `GET auth/providers` reports with `enabled = true`. `FeatureFlagKey` remains on the descriptor as an operator kill-switch per deployment, never a shipping gate. **Delta to close:** `LoginProviderRegistry` still registers youtube, kick and twitter with `use_youtube_login` / `use_kick_login` / `use_twitter_login`; D2 says they ship `""`, and the client-id presence check alone decides whether their button shows. **Adding a login provider = implement `ILoginIdentityProvider` (device) or `IAuthCodeLoginProvider` (auth-code + PKCE), register it and its descriptor in DI.**

#### 3.3 `IAuthService` (extend — do not fork)

`AuthenticateWithDeviceAsync`/`callback` internals stop hard-coding Twitch: the OAuth proof resolves through `IUserIdentityService.ResolveUserAsync(provider, providerUserId, getOrCreate: true)` and then the existing session/JWT issuance runs unchanged. JWT gains an `idp` claim (login provider key). Everything else in `identity-auth.md` §3 stands.

### 4. DTOs

`UserIdentityDto` (`provider`, `providerUserId`, `providerUsername`, `providerDisplayName?`, `providerAvatarUrl?`, `isPrimary`, `linkedAt`, `lastLoginAt?`), `LoginProviderDto` (`key`, `displayName`, `flows`, `enabled`), `DeviceCodeStartDto` (existing twitch shape, reused verbatim). Register all in `ApiContractTest`; refresh `server/openapi/v1.json`.

### 5. Controller endpoints

`AuthController` extends in place. **Route generalization:** `auth/{provider}/device` + `auth/{provider}/device/poll` with `provider` validated against `ILoginProviderRegistry.EnabledAsync` (404 `UNKNOWN_PROVIDER` / 403 `PROVIDER_DISABLED`). The existing literal `auth/twitch/device[/poll]` routes ARE the `provider=twitch` case of the pattern — same handlers, zero client break. Identity routes are **platform-JWT self-scoped** (own account; no tenant, no Gate-2 key — same plane as `auth/me`), rate-limited `auth`.

| Route | Verb | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `auth/providers` | GET | — | `StatusResponseDto<IReadOnlyList<LoginProviderDto>>` (every registered descriptor, each with its `enabled` flag) | `[AllowAnonymous]` (login screen needs it pre-auth) |
| `auth/{provider}/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | — (OAuth handshake; enabled providers only) |
| `auth/{provider}/device/poll` | POST | `DevicePollRequest` | `StatusResponseDto<object>` (tokens+user) | — (OAuth handshake) |
| `auth/identities` | GET | — | `StatusResponseDto<IReadOnlyList<UserIdentityDto>>` | — (any authenticated user, own identities) |
| `auth/identities/{provider}/link` | POST | — | `StatusResponseDto<OAuthStartDto>` (kick / twitter: authorize URL + state) or `StatusResponseDto<DeviceCodeStartDto>` (youtube) | — (own account; starts the provider's link flow; `twitch` is refused — it is the primary sign-in) |
| `auth/identities/{provider}/link/poll` | POST | `DevicePollRequest` | `StatusResponseDto<object>` (`{ status, identity? }`; `identity` is the `UserIdentityDto` once authorized) | — (own account; device providers only; completes link, §3.1 conflict rules) |
| `auth/identities/{identityId:guid}/primary` | POST | — | `StatusResponseDto<UserIdentityDto>` | — (own account; keyed by identity id) |
| `auth/identities/{identityId:guid}` | DELETE | — | `StatusResponseDto<object>` | — (own account; §3.1 refusal rules; keyed by identity id) |
| `auth/{provider}/authorize` | GET | — | redirect to the provider | `[AllowAnonymous]` (auth-code + PKCE login start: kick, twitter) |
| `auth/{provider}/callback` | GET | — | redirect back to the client | `[AllowAnonymous]` (auth-code + PKCE callback; login, or link when the state carries a link user) |

Auth-code-flow providers (kick, twitter) finish a link on the shared `auth/{provider}/callback`: the server-side OAuth state is issued with kind `link` and the caller's `LinkUserId`, routed by the state registry (same mechanism as the existing `user`/`bot`/`channel_bot` state routing). Identity-write failures map to HTTP: `IDENTITY_NOT_FOUND` 404; `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_ALREADY_LINKED`, `PROVIDER_ALREADY_LINKED` 409.

### 6. Pipeline actions

**None.**

### 7. DI registration

```csharp
services.AddScoped<IUserIdentityService, UserIdentityService>();          // Infrastructure/Identity
services.AddSingleton<ILoginProviderRegistry, LoginProviderRegistry>();   // descriptors are data
services.AddScoped<ILoginIdentityProvider, GoogleYouTubeLoginProvider>(); // device flow; Twitch device login stays in IAuthService
services.AddScoped<IAuthCodeLoginProvider, KickLoginProvider>();           // auth-code + PKCE
services.AddScoped<IAuthCodeLoginProvider, TwitterLoginProvider>();        // auth-code + PKCE
// IViewerMergeParticipant implementations (TARGET, S024): auto-discovered by assembly scan (SeedOnOnboarding pattern).
```

### 8. Migration (additive, in-place — never regenerate Initial, never force logout)

One migration pair (SQLite + Postgres; new `DbSet`s break the `IApplicationDbContext` test fakes — update them in the same slice):
1. Create `UserIdentities`; backfill one `twitch` row per existing `User` from (`TwitchUserId`, `Username`, `DisplayName`, `ProfileImageUrl`) with `IsPrimary = true`.
2. `Users.TwitchUserId` → nullable (values kept; projection semantics from now on).
3. Create `PlatformConnections`; backfill one `twitch` row per existing `Channel` (`ExternalChannelId = TwitchChannelId`, `ExternalChannelName = Name`, `IsPrimary = true`, `ConnectionId` = the channel's streamer `IntegrationConnection`); `Channels.TwitchChannelId` → nullable projection; unique `(Provider, ExternalChannelId)` + `(ChannelId, Provider)`.
4. `EventJournal.ActorTwitchUserId` → rename `ActorExternalUserId` + add `ActorProvider` (backfill `'twitch'` where the old column was non-null).

As built, `PlatformConnections` carries only the unique `(Provider, ExternalChannelId)`, uses `DisplayName` for the channel name, and has no `ConnectionId` or `ConnectedAt` column (§1).

Sessions, JWTs, and refresh tokens are untouched — nobody is logged out.

### 9. Decisions (resolved)

1. **Identity table over widening `User`.** `(Provider, ProviderUserId)` unique rows; `User.TwitchUserId`/`Channel.TwitchChannelId` remain as maintained nullable projections for the Twitch-hot paths — no big-bang rewrite of Helix call sites.
2. **No full account merge.** Linking an identity owned by a *real* account (owns a channel / memberships / principal / bot) is refused (target code `IDENTITY_IN_USE`; as built every identity owned by another user returns `IDENTITY_ALREADY_LINKED`, because absorption is not built, S024) — re-pointing a tenant owner's FK graph is catastrophic-risk with zero current users to justify it. The supported path: unlink from the other account, then link. The **bare-viewer absorption** (§3.1a, TARGET, S024) covers the actual common case: you chatted somewhere as a viewer, later log in — your standing/currency/history follows you.
3. **One identity per provider per user.** `(UserId, Provider)` is unique: linking the same identity again is idempotent, and linking a different account of a provider the user already holds is refused (`PROVIDER_ALREADY_LINKED`) — unlink first. Users wanting two Twitch accounts have two NomNomzBot accounts — matching how the platforms themselves behave.
4. **One channel, many platforms (`PRODUCT-ALIGNMENT.md` D1).** `Channel` is the streamer's one channel = the tenant (`BroadcasterId`); each platform presence is a `PlatformConnection(ChannelId, Provider, ExternalChannelId, …)` under it. This replaces the earlier "two Channel rows = two tenants" model: there is no ChannelGroup and no sibling Channel rows per platform. All tenant scoping (`ITenantScoped`, RLS, Gate-1, every config domain) is the one Channel; config domains (commands, timers, event responses, settings, moderation, economy, SR, TTS) are managed once and fan out to every connected platform with per-platform targets; chat, mod queues and alerts fan in to the one channel feed. Per-viewer state (standing, balance, restrictions, bans, TTS voice, pronouns) keys on `Users.Id` — one human — with `UserIdentity` linking that human's platform accounts. The first platform connected creates the Channel (D2); further platforms attach as PlatformConnections (onboarding-setup.md §3 "connect additional platforms").
5. **Login providers are shipped descriptors** (twitch, youtube, kick, twitter — all on, `FeatureFlagKey ""`, D2; the key is an operator kill-switch only). A provider whose OAuth client id is not configured is hidden by a separate presence check (§3.2), never by a shipping flag. The login screen reads `GET auth/providers` — no hardcoded buttons.
6. **Tokens stay in the vault.** `UserIdentity` carries no secrets; `ConnectionId` links to the user-level `IntegrationConnection` (`BroadcasterId = null`), which already models per-provider scopes/status/refresh.
7. **Standing/actor attribution goes through `ResolveUserAsync`.** Every ingest path that today does a `TwitchUserId` lookup migrates to the one resolver (get-or-create per the viewer-identity rule); `EventJournal` keeps raw external id + provider for audit fidelity alongside the resolved internal id.
8. **Federation/OIDC is unrelated.** `federation-oidc.md` covers operator/enterprise SSO into the platform plane; this spec covers streamer/viewer platform identities. Neither replaces the other.

### 10. Provider OAuth surfaces + X (`twitter`) — platform + login (verified against live docs 2026-07-09)

The login-provider implementations (`ILoginIdentityProvider`, §3.2) plug these verified surfaces into the
registry seam. Endpoints/flows verified against each provider's live docs (verify-current-docs rule).

| Provider | Flow | Authorize / device | Token / poll | Identity (userinfo) | Login scopes |
|---|---|---|---|---|---|
| **twitch** | DeviceCode + AuthCode | `id.twitch.tv/oauth2/device` | `id.twitch.tv/oauth2/token` | Helix `GET /helix/users` | no email scope (see `role-login-scopes.md`) |
| **youtube** (Google) | DeviceCode | `oauth2.googleapis.com/device/code` | `oauth2.googleapis.com/token` (poll; `authorization_pending`/`slow_down`) | `openidconnect.googleapis.com/v1/userinfo` | `openid email profile` |
| **kick** | AuthCode + PKCE (S256) | `id.kick.com/oauth/authorize` | `id.kick.com/oauth/token` | Kick `GET /public/v1/users` (docs.kick.com) | `user:read` |
| **twitter / x** | AuthCode + PKCE (S256) | `twitter.com/i/oauth2/authorize` | `api.x.com/2/oauth2/token` | `api.x.com/2/users/me` | `users.read tweet.read offline.access` |

#### Decisions (resolved 2026-07-09)

1. **X is a sibling streaming platform AND a login provider (`PRODUCT-ALIGNMENT.md` D3).** Enum key
   `twitter`, display name "X". X Live + its chat are a `PlatformConnection(Provider=twitter)` like
   Twitch/Kick/YouTube (TARGET, S031 — as built X is login-only and never owns a `Channel`), so one `Platform` key space (`twitch|kick|youtube|twitter`) serves
   `UserIdentity.Provider`, `LoginProviderDescriptor.Key` and `PlatformConnection.Provider` alike; an X
   identity can log in, create the channel as first login (D2), or attach to an existing channel. Posting
   tweets/clips is the **announcement targets** slice (S032): an outbound
   announcement-target capability per platform connection, not part of the login/identity seam.
2. **Google device flow needs a TV/limited-input client type;** the YouTube *login* uses only
   `openid email profile` (the broader `youtube.*` scopes belong to the music/channel integration, not login).
3. **Kick + Twitter are auth-code+PKCE only** (no device grant) — they reuse the existing state-registry
   callback (login / `link:{userId}` state variants), the same mechanism as the Twitch redirect flow.

#### The provider seams (§3.2)

`Key`; `ILoginIdentityProvider.StartDeviceAsync`/`PollDeviceAsync` (device providers: twitch, youtube); `IAuthCodeLoginProvider.BuildAuthorizeUrlAsync`/
`ExchangeCodeAsync` (auth-code+PKCE providers: kick, twitter). Each returns an `ExternalIdentityProof`
`(Provider, ProviderUserId, Username, DisplayName?, AvatarUrl?, ConnectionId?)`; the generic login flow then
routes through `IUserIdentityService.ResolveUserAsync(getOrCreate)` → session/JWT. Creating or attaching a
`PlatformConnection` for a non-Twitch platform rides that platform's chat/API seam (`IChatPlatform`/`IPlatformApi`)
— S019-remaining (attach a further platform) and S031 (X Live).

## supporter-events

> **Why.** "More donation and commerce options" spans three different shapes — one-time **tips**, recurring **memberships**, and product **merch orders** — plus **charity**. Rather than three subsystems, this is one **generic adapter system**: every provider is an `ISupporterSource` that normalizes its payload into a single `SupporterEvent` carrying a `Kind`; one normalized domain event fires `supporter.<kind>` pipeline triggers and the system Alert surface, and optionally rewards the supporter through the economy. Adding a provider = drop an adapter (and, for webhook providers, a verifier) — no engine change. This **replaces** the earlier tips-only donation subsystem.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **One model, one event, `Kind`-typed.** `SupporterEvent` carries `Kind ∈ {tip, membership, merch, charity}` + kind-relevant fields (amount/currency, tier, quantity/months, merch line-items, message, `IsRecurring`). One `SupporterEventReceived` domain event → `supporter.tip` / `supporter.membership` / `supporter.merch` / `supporter.charity` triggers, plus a catch-all `supporter.any`. The old `donation` trigger becomes `supporter.tip`. |
| D2 | **Generic adapter: `ISupporterSource`.** Each provider declares a `SourceKey` + `Capabilities` (which kinds it emits, its `ConnectionMode`) and **normalizes** its raw payload → `SupporterEvent`. Shipped adapters (11): `streamelements`, `streamlabs`, `kofi` (`tip`); `buymeacoffee` (tip+membership); `patreon` (membership), `fourthwall` (tip+membership+merch), `tipeee` (tip), `treatstream` (tip), `donordrive` (charity), `pally` (tip), `shopify` (merch). Adapters are **auto-discovered**. |
| D3 | **Four ingress modes, reusing existing primitives** (`ConnectionMode`): **`webhook`** — Ko-fi, Buy Me a Coffee, Patreon, Fourthwall, Shopify ingest through `webhooks.md`'s inbound endpoint. There is no single `Supporter` adapter kind: each provider has its own inbound-webhook adapter (`WebhookAdapterKind` `Kofi`, `Buymeacoffee`, `Patreon`, `Fourthwall`, `Shopify`) that owns its verification — Ko-fi = constant-time `verification_token` compare (no HMAC), Buy Me a Coffee = hex HMAC-SHA256 in `X-Signature-Sha256`, Patreon = hex HMAC-MD5 in `X-Patreon-Signature`, Fourthwall/Shopify = base64 HMAC-SHA256 (`X-Fourthwall-Hmac-SHA256` / `X-Shopify-Hmac-SHA256`); Shopify dedup via `X-Shopify-Webhook-Id`. A verified delivery is journaled and raises `InboundWebhookReceivedEvent`; `SupporterWebhookBridge` hands the journaled payload to `ISupporterIngestService`. `SupporterWebhookAdapters` is the one table pairing each webhook-mode source with its adapter kind (both directions); **`socket`** — StreamElements, Streamlabs, TipeeeStream, TreatStream via the generalized `SupporterSocketHostedService` (Socket.IO / raw WS, one connection per source, `IRunOnceGuard`); **`ws`** — Pally.gg raw WebSocket (same hosted service); **`poll`** — DonorDrive via `SupporterPollHostedService` (ETag, ~15 s, `IRunOnceGuard`). OAuth providers (Patreon, Shopify, TreatStream) connect through the vaulted `integrations-oauth.md` flow. **Provider-side provisioning:** where the provider's API can register the webhook itself, an auto-discovered `ISupporterProviderProvisioner` makes connect one-step — `PatreonWebhookProvisioner` (scope `w:campaigns.webhook`; registers the three `members:pledge:*` triggers on the creator's campaign and seals the secret Patreon mints onto the inbound endpoint) and `ShopifyWebhookProvisioner` (finds-or-creates the `orders/create` subscription on the connected shop and seals the app client secret onto the endpoint — Shopify has no per-webhook secret). Both are idempotent. |
| D4 | **Idempotent ingest.** Each event dedups on `(BroadcasterId, SourceKey, ProviderTransactionId)`; the adapter computes `ProviderTransactionId` from the provider's id (Shopify `X-Shopify-Webhook-Id`, others' payload id) or a **composite hash** where none exists (TreatStream = `sender+receiver+createdAt+message`). |
| D5 | **Optional economy reward.** A per-(source,kind) config can grant currency on a supporter event (reuses `economy.md`); off by default. Alerts ride the system Alert surface (`widgets-overlays.md` §1.2), branching on `Kind`. |
| D6 | **Secrets AEAD, rate-limited, opt-in.** Provider API keys / webhook secrets / OAuth tokens are AEAD (`IFieldCipher` or the vault); ingest passes `IRateLimiter` (per-source inbound bucket); sources disabled until configured (default-deny). |
| D7 | **Schema:** rename **P.15 `DonationConnection`→`SupporterConnection`**, **P.16 `DonationRecord`→`SupporterEvent`** (+ `Kind` and the kind-fields). The earlier donations subsystem is folded here. **StreamLoots is not modeled** (no sanctioned API); `loot` is not a `Kind` until a provider exists. |

### 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`SupporterConnection`** | **P.15 (RENAME of `DonationConnection`)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `SourceKey string(30)` **[VC:enum]** (`streamelements`\|`streamlabs`\|`kofi`\|`buymeacoffee`\|`patreon`\|`fourthwall`\|`tipeee`\|`treatstream`\|`donordrive`\|`pally`\|`shopify`); `ConnectionMode string(20)` **[VC:enum]** (`webhook`\|`socket`\|`ws`\|`poll`); `AuthSecretCipher text?` **[PII]** (AEAD — API key / webhook secret; null when OAuth-vaulted); `IntegrationConnectionId Guid?` FK→`IntegrationConnection.Id` (OAuth providers — Patreon/Shopify/TreatStream); `InboundWebhookEndpointId Guid?` FK→`InboundWebhookEndpoint.Id` (webhook providers); `IsEnabled bool` (default false); `Status string(20)`; `LastEventAt DateTime?`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, SourceKey)`. |
| **`SupporterEvent`** | **P.16 (RENAME of `DonationRecord`)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `SourceKey string(30)`; `Kind string(20)` **[VC:enum]** (`tip`\|`membership`\|`merch`\|`charity`); `SupporterDisplayName string(100)`; `SupporterUserId Guid?` FK→`Users.Id` (resolved viewer when matchable); `AmountMinor long?` (minor units); `Currency string(3)?`; `Tier string(50)?` (membership tier); `Quantity int?` (months / item count); `ItemsJson text?` **[VC:JSON]** (merch line-items); `MessageText text?`; `IsRecurring bool`; `ProviderTransactionId string(120)` (dedup key, §0 D4); `PayloadJson text` **[VC:JSON]** (normalized raw); `ReceivedAt DateTime`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, SourceKey, ProviderTransactionId)`; **Index** `(BroadcasterId, ReceivedAt)`, `(BroadcasterId, Kind)`. |

### 2. Domain event (→ pipeline trigger)

Inherit `DomainEventBase`. Published via `IEventBus`; consumed by the trigger source, the system Alert surface, and (opt-in) economy reward.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record SupporterEventReceived : DomainEventBase
{
    public required string SourceKey { get; init; }
    public required string Kind { get; init; }                 // tip | membership | merch | charity
    public required string SupporterDisplayName { get; init; }
    public Guid? SupporterUserId { get; init; }
    public long? AmountMinor { get; init; }
    public string? Currency { get; init; }
    public string? Tier { get; init; }
    public int? Quantity { get; init; }
    public string? MessageText { get; init; }
    public bool IsRecurring { get; init; }
    public required Guid SupporterEventId { get; init; }        // FK→SupporterEvent (full row for the merch line-items etc.)
}
```

### 3. Service interfaces

Namespace `NomNomzBot.Application.Supporters`. `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Supporters/`.

```csharp
// Generic provider adapter — auto-discovered; one per provider.
public interface ISupporterSource
{
    string SourceKey { get; }                       // "patreon", "fourthwall", …
    SupporterSourceCapabilities Capabilities { get; } // emitted kinds + ConnectionMode
    // Normalizes a raw provider payload into a SupporterEvent draft (no persistence). Computes ProviderTransactionId.
    Task<Result<SupporterEventDraft>> NormalizeAsync(string rawPayload, CancellationToken ct = default);
}

// Single ingest path — dedup, persist, publish. Called by SupporterWebhookBridge (webhook providers) and the socket / poll services.
public interface ISupporterIngestService
{
    Task<Result> IngestAsync(Guid broadcasterId, string sourceKey, string rawPayload, CancellationToken ct = default);
}

public interface ISupporterConnectionService
{
    Task<Result<IReadOnlyList<SupporterConnectionDto>>> ListAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<SupporterConnectionDto>> UpsertAsync(Guid broadcasterId, Guid actorUserId, UpsertSupporterConnectionRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid broadcasterId, Guid actorUserId, string sourceKey, CancellationToken ct = default);
    Task<Result<PagedList<SupporterEventDto>>> ListEventsAsync(Guid broadcasterId, SupporterEventQuery query, CancellationToken ct = default);
}

public sealed record SupporterSourceCapabilities(IReadOnlyList<string> Kinds, string ConnectionMode, bool RequiresOAuth);
public sealed record SupporterEventDraft(string Kind, string SupporterDisplayName, long? AmountMinor, string? Currency, string? Tier, int? Quantity, string? ItemsJson, string? MessageText, bool IsRecurring, string ProviderTransactionId, string PayloadJson);
public sealed record UpsertSupporterConnectionRequest(string SourceKey, string ConnectionMode, string? AuthSecret, Guid? IntegrationConnectionId, bool IsEnabled);
public sealed record SupporterConnectionDto(string SourceKey, string ConnectionMode, bool HasSecret, bool IsEnabled, string Status, DateTime? LastEventAt);
```

`SupporterSocketHostedService` / `SupporterPollHostedService` (`IHostedService`, `IRunOnceGuard`) own socket/ws/poll ingress; the per-provider inbound-webhook adapters (`webhooks.md`) verify webhook providers, then `SupporterWebhookBridge` calls `IngestAsync`. `ISupporterProviderProvisioner` (`string SourceKey`; `ProvisionAsync(broadcasterId, integrationConnectionId, endpointId, ingestUrl, ct)`) registers the provider-side webhook for OAuth-connected sources (Patreon, Shopify). `SupporterTriggerSource` (consumes `SupporterEventReceived`) matches `supporter.<kind>`/`supporter.any` bound pipelines.

### 4. Pipeline triggers, alerts, economy

- **Triggers:** `supporter.tip`, `supporter.membership`, `supporter.merch`, `supporter.charity`, `supporter.any` (registered `event` kinds). Vars: `{{supporter.name}}`, `{{supporter.kind}}`, `{{supporter.amount}}`, `{{supporter.currency}}`, `{{supporter.tier}}`, `{{supporter.quantity}}`, `{{supporter.message}}`.
- **Alerts:** the **system Alert surface** (`widgets-overlays.md` §1.2 — the one alert queue across every platform connection) renders supporter events, branching on `Kind`; the event response for `supporter.<kind>` produces the alert like any other event response.
- **Economy (opt-in):** a per-(source,kind) reward config grants currency via `economy.md`; off by default.

No new pipeline **actions** — responses use existing actions.

#### 4.1 Platform-native support events map to the same domain events

Kick subscriptions / gifted subs / Kicks and YouTube memberships / Super Chats are **not** supporter sources (they are platform connections, `twitch-eventsub.md` §3.1 `IEventSource`), and they do **not** get their own triggers: each platform's raw event is translated into the **same `channel.subscribe`-class domain event** Twitch produces, carrying a `Provider` discriminator (`twitch`\|`kick`\|`youtube`). One event response config and the one Alert surface therefore cover every platform; `{{event.provider}}` is available to a response that wants to branch.

| Platform raw event | Domain event (`Provider` set) | In-house name (`widget-sdk.md` §2.1) |
|---|---|---|
| Kick `channel.subscription.new` / `channel.subscription.renewal` | `NewSubscriptionEvent` / `ResubscriptionEvent` (`channel.subscribe`-class) | `viewer.subscribed` |
| Kick `channel.subscription.gifts` | `GiftSubscriptionEvent` | `viewer.gifted` |
| Kick `kicks.gifted` | `CheerEvent` (`Bits` = Kicks) | `bits.cheered` |
| YouTube `newSponsorEvent` / `memberMilestoneChatEvent` | `NewSubscriptionEvent` / `ResubscriptionEvent` (`Tier` = membership level) | `viewer.subscribed` |
| YouTube `membershipGiftingEvent` | `GiftSubscriptionEvent` | `viewer.gifted` |
| YouTube `superChatEvent` / `superStickerEvent` | `CheerEvent` (`Bits` = Super Chat amount in minor units, `Currency` set) | `bits.cheered` |

Third-party money (Ko-fi, Patreon, …) stays `supporter.*` (D1); platform-native money is the platform event. The two never overlap.

### 5. REST surface

Controller `SupportersController`, `[Route("api/v{version:apiVersion}/supporters")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/connections` | — | `StatusResponseDto<IReadOnlyList<SupporterConnectionDto>>` | management / Moderator · `supporters:read` |
| PUT | `/connections` | `UpsertSupporterConnectionRequest` | `StatusResponseDto<SupporterConnectionDto>` | management / Broadcaster · `supporters:config:write` |
| DELETE | `/connections/{sourceKey}` | — | `StatusResponseDto<bool>` | management / Broadcaster · `supporters:config:write` |
| GET | `/events` | query | `PaginatedResponse<SupporterEventDto>` | management / Moderator · `supporters:read` |

Seed in `roles-permissions.md`: **`supporters:read`** (`management`, floor Moderator, `Low`), **`supporters:config:write`** (`management`, floor Broadcaster, **`Critical`** — connecting a payout/identity-bearing money source; not permit-grantable). Replaces the old `donations:read`/`donations:config:write`.

### 6. DI & testing

There is no `AddSupporters()` extension; registration lives in the shared Infrastructure `DependencyInjection.cs` and its assembly scans. `ISupporterIngestService`→`SupporterIngestService` and `ISupporterConnectionService`→`SupporterConnectionService` bind by the `I<X>Service` convention (Scoped); all `ISupporterSource` adapters and all `ISupporterProviderProvisioner`s are auto-discovered; `SupporterSocketHostedService` (with one `ISupporterSocketProfile` per socket/ws provider: StreamElements, Streamlabs, TipeeeStream, TreatStream, Pally) + `SupporterPollHostedService` (`IHostedService`, `IRunOnceGuard`); the five per-provider inbound-webhook adapters register with `webhooks.md`'s adapter registry and `SupporterWebhookBridge` is an auto-discovered `IEventHandler<InboundWebhookReceivedEvent>`; `SupporterTriggerSource` (Singleton). OAuth providers resolve tokens from the `integrations-oauth.md` vault.

**Tests (prove behavior):** each adapter `NormalizeAsync` maps a real provider sample to the right `Kind` + fields (Patreon→`membership` with `Tier`/`IsRecurring`; Fourthwall order→`merch` with `ItemsJson`; Tipeee→`tip` with amount/currency; DonorDrive→`charity`); ingest **dedups** on `(BroadcasterId, SourceKey, ProviderTransactionId)` (a redelivered Shopify webhook with the same `X-Shopify-Webhook-Id`, or a recomputed TreatStream composite, inserts **once**); webhook verification rejects a bad signature (Patreon MD5, Buy Me a Coffee/Shopify/Fourthwall SHA256, a wrong Ko-fi token) with no persistence; a verified event publishes exactly one `SupporterEventReceived` with the right `Kind`, firing `supporter.<kind>` + `supporter.any`; the opt-in economy reward grants the configured currency only when enabled; a disabled connection ingests nothing and starts no socket/poll runner; rate-limit denial drops the event without persisting; the SE/Streamlabs/Ko-fi adapters produce `tip` events; Buy Me a Coffee maps `donation.created`→`tip` and `membership.started`/`recurring_donation.started`→`membership`.

### 7. Decisions (resolved)

One `Kind`-typed `SupporterEvent` model + `supporter.<kind>` triggers (D1); generic auto-discovered `ISupporterSource` adapters, 11 shipped (D2); four ingress modes reusing webhook/socket/ws/poll primitives + OAuth vault, per-provider webhook adapters + provider-side provisioners (D3); idempotent dedup incl. composite where no id exists (D4); opt-in economy reward + Alert-surface branching on kind (D5); AEAD secrets, rate-limited, opt-in (D6); schema rename P.15→`SupporterConnection`, P.16→`SupporterEvent`, the donations subsystem folded, StreamLoots/`loot` excluded pending a real API (D7).

## broadcaster-liveops

**Scope:** the **write side** of the broadcaster's live-ops controls: Polls, Predictions, Raids, Ads/Commercials, Stream Schedule, Stream Markers, Clips. The read-side ingest (`PollBeganEvent`, `PollEndedEvent`, `PredictionBeganEvent`/`LockedEvent`/`EndedEvent`, `RaidEvent`) is owned by `twitch-eventsub.md` §2.

**As built:** ONE controller, `LiveOpsController`, calls the Helix category sub-clients (`ITwitchPollsApi`, `ITwitchPredictionsApi`, `ITwitchRaidsApi`, `ITwitchAdsApi`, `ITwitchClipsApi`, `ITwitchScheduleApi`, `ITwitchStreamsApi`) **directly**. Helix is the only store.

**Decided: no service layer, no local mirror.** There is no `IPollService` … `IClipService`, no `ActivePolls`/`ActivePredictions` tables, no `ILiveOpsReconciler`, no write-side `*ManagedEvent` domain events and no `Application/Contracts/LiveOps` folder (git grep IPollService, ActivePolls, start_poll, start_commercial, create_marker in `server/src`: no hits). A poll or prediction started in the Twitch UI is visible the same as one started here. Errors are Twitch's, returned through `TwitchResultResponse`. A live-ops write is recorded only by Helix and by the request log. Scopes are progressive and checked at the Helix sub-client layer (decision 3).

**Conventions:** namespace `NomNomzBot.*`; `Result<T>`; responses `StatusResponseDto<T>`; Helix calls go through the `twitch-helix.md` sub-clients, never raw requests.

### 1. Controller endpoints

**One controller:** `LiveOpsController` in `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/channels/{channelId}/live-ops")]`, `[Authorize]`, `[Tags("LiveOps")]`, inherits `BaseController`. Each action parses `{channelId}` with `Guid.TryParse` (an unparsable id is a `400` `Invalid channel id.`) and passes it to the Helix sub-client as the broadcaster id. Success returns `StatusResponseDto<T>` (creates return `201`); a Helix failure returns through `TwitchResultResponse` with the Twitch error.

**Role gate.** All routes are **management plane**. **Gate-1** = `[Authorize]` + tenant resolution (pure entry). **Gate-2** = `[RequireAction("<key>")]` → `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor (403 `FORBIDDEN` below it). Keys are `live-ops:<resource>:<verb>`. Effective level = `MAX(community standing, management role, active permit grant)`.

#### 1.1 Route table

Routes are relative to `/api/v1/channels/{channelId}/live-ops`. Request bodies are the nested `record`s on the controller.

| Verb | Route | Request | Response | Floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/polls` | — | `StatusResponseDto<IReadOnlyList<TwitchPoll>>` (first page, 10) | Moderator · `live-ops:polls:read` |
| POST | `/polls` | `CreatePollDto(Title, Choices, DurationSeconds, ChannelPointsVotingEnabled = false, ChannelPointsPerVote = 0)` | `StatusResponseDto<TwitchPoll>` (201) | Moderator · `live-ops:polls:write` |
| PATCH | `/polls/{pollId}/end` | `EndPollDto(Status)` — `TERMINATED` (end, stay visible) \| `ARCHIVED` (end, hide) | `StatusResponseDto<TwitchPoll>` | Moderator · `live-ops:polls:write` |
| GET | `/predictions` | — | `StatusResponseDto<IReadOnlyList<TwitchPrediction>>` (first page, 10) | Moderator · `live-ops:predictions:read` |
| POST | `/predictions` | `CreatePredictionDto(Title, Outcomes, PredictionWindowSeconds)` (`Outcomes` = list of titles) | `StatusResponseDto<TwitchPrediction>` (201) | Editor · `live-ops:predictions:write` |
| PATCH | `/predictions/{predictionId}/end` | `EndPredictionDto(Status, WinningOutcomeId?)` — `LOCKED` \| `RESOLVED` (needs `WinningOutcomeId`) \| `CANCELED` | `StatusResponseDto<TwitchPrediction>` | Editor · `live-ops:predictions:write` |
| POST | `/raids` | `StartRaidDto(TargetTwitchBroadcasterId)` (numeric id; a login is resolved only by the `start_raid` pipeline action, §2) | `StatusResponseDto<TwitchRaid>` (201) | Editor · `live-ops:raids:write` |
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

> **False-friend disambiguation (load-bearing).** The key **`stream:schedule:write`** (Editor(30)/Low) gates the **internal metadata queue** of `stream-admin.md` (`ScheduledStreamChanges`, deferred title/game/tags edits). It is unrelated to Twitch's `/schedule` broadcast calendar, which uses the distinct key **`live-ops:schedule:write`**. Never merge them: a channel that delegates metadata deferral must not delegate calendar publishing.

#### 1.2 `ActionDefinitions` seed (`ActionDefinitionSeeder`, mirrored in `roles-permissions.md` §7.1)

`Plane = management`, seeded idempotently on the `ActionKey` unique index; `DefaultLevel = FloorLevel`; all are `Low` tier and grantable. A broadcaster may raise a floor via `ChannelActionOverride`, never lower it below the seeded `FloorLevel`.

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

### 2. Pipeline actions

**Built: one action, `start_raid`.** `StartRaidAction` lives in `NomNomzBot.Infrastructure/Stream/PipelineActions/StartRaidAction.cs`. It implements `ICommandAction` (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`: `ActionType`, `Category`, `Description`, `Fields`, `ResolvesOwnTemplates`, `ExecuteAsync(PipelineExecutionContext, ActionDefinition)`). Actions are auto-registered by the `AddImplementationsOf<ICommandAction>` scan. Event triggers run with broadcaster authority, so the Gate-2 floor passes.

| Action class | `ActionType` | Parameters (`Fields`) | Behavior |
|---|---|---|---|
| `StartRaidAction` | `start_raid` | `target` (required, `TwitchUser` picker — a login **or numeric user id**; a leading `@` is tolerated; a `{variable}` reference such as `{args.1}` is resolved from `ctx.Variables`), `delay_seconds` (0-90, wait AFTER the raid has fired), `raid_window_seconds` (30-300, the tunable Twitch server-side auto-fire window; default 116) | Resolves a login to an id via `ITwitchUsersApi.GetUsersByLoginsAsync`; best-effort live check on the target (a **confirmed-offline** target fails the step, a failed check never blocks); calls `ITwitchRaidsApi.StartRaidAsync(ctx.BroadcasterId, targetId)` immediately. Twitch `409 Conflict` (a raid already in flight) is **tolerated as success**. Missing `channel:manage:raids` scope → a re-grant failure message. On success publishes `RaidSentEvent` and records `raid.fires_at_utc_ticks` in `ctx.Variables` for the companion `wait_until_raid_fires` action, then honors `delay_seconds`. |

`wait_until_raid_fires` (`WaitUntilRaidFiresAction`) is the companion step that waits out the remainder of the raid window.

Poll, prediction, commercial and marker creation have no pipeline action (dashboard/API only). Prediction resolve, schedule CRUD, ad snooze and clip create are human-decision or out-of-band operations, not automation primitives.

Security: live-ops actions are broadcast-effecting. The engine's tainted-variable rule (`commands-pipelines.md` §4.4) applies: an attacker-authored token feeding a raid target is fail-closed before `ExecuteAsync` runs.

### 3. Dependencies

`LiveOpsController` constructor-injects the Helix sub-clients (registered by the Twitch integration) and `IChannelService`. There is no live-ops-specific DI registration.

#### 3.1 Helix sub-client methods consumed

There is no `ITwitchLiveOpsApi`; the calls are split across the category sub-clients (`twitch-helix.md` §3.4a).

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

Request/response records are the hand-written per-category records in `NomNomzBot.Application/Contracts/Twitch/Dtos/` (`twitch-helix.md` §4, no codegen).

### 4. Decisions

1. **Stream schedule is Helix read-through, no local table.** The broadcast calendar lives on Twitch; the bot is a thin CRUD proxy. A local cache would add a second source of truth with no benefit.
2. **Floors come from the seed (`ActionDefinitionSeeder`), spelled `live-ops:*`.** Reads and the capture/run-the-poll actions (`marker:create`, `clips:write`, `polls:write` by owner policy) floor at Moderator. `predictions:write`, `raids:write`, `ads:write`, `schedule:write` floor at Editor.
3. **All Twitch scopes are progressive.** None is requested at login; each is requested the first time its feature is used. The Helix sub-client's scope pre-check raises `TwitchHelixReauthRequiredEvent` and returns `TwitchErrorCodes.MissingScope`; the controller surfaces it via `TwitchResultResponse`, and `start_raid` maps it to a re-grant message.

## 2026-06-16-stack-and-dependencies

Source: lead-architect synthesis of 12 per-subsystem research findings, 2026-06-16. Version/CVE/license facts verified against NuGet, GitHub advisories, and vendor security bulletins on 2026-06-16 (see Sources per subsystem). This is the binding dependency policy for the backend.

### Governing rule

**Use as few third-party packages as possible.** Microsoft / .NET-Foundation-adjacent packages are treated as **second-party** and are acceptable by default. Every genuine **third-party** dependency must *earn its place*. Hard caveat that overrides minimalism: **do not hand-roll crypto, auth, or the sandbox boundary** — for those, a vetted dependency beats homegrown code.

Party legend: **1st** = our own code / in-box BCL; **2nd** = Microsoft or .NET-Foundation-governed (Asp.Versioning, OpenTelemetry, Polly, xUnit); **3rd** = genuine external maintainer.

Profile axis (drives every swappable adapter, per `2026-06-16-deployment-profile.md`): **lite** = SQLite + in-memory cache/bus + WebSocket EventSub, no Docker; **full/SaaS** = Postgres + Redis + conduits/webhooks. One boot-time `App__DeploymentMode` switch reconfigures DB provider, cache/pub-sub, EventSub transport, code executor, token vault.

### 1. Master dependency table

Versions are **not** recorded here: `server/Directory.Packages.props` is the single source of truth for every package version. The *Security floor / pin* column lists only a version that a CVE or a deliberate hold makes binding; a `—` means no floor beyond what the props file already pins.

#### 1a. Second-party (Microsoft / .NET Foundation) — taken freely

| Name | Party | Security floor / pin | License | Known CVEs | Maintenance | Why it earns its place |
| ------ | ------- | --------- | --------- | ----------- | ------------- | ------------------------ |
| Microsoft.AspNetCore.* (host, MVC controllers, CORS, RateLimiting, OutputCaching, HealthChecks, ProblemDetails) | 2nd | — | MIT | DataProtection transitive — see below | .NET 10 servicing train | Host needs are nearly 100% in-box; controllers fit the per-action authz ladder |
| Microsoft.AspNetCore.OpenApi | 2nd | — | MIT | none | 2026-06-09 | OpenAPI 3.1 generation; MS replacement for Swashbuckle |
| Asp.Versioning.Mvc + .Mvc.ApiExplorer | 2nd (.NET Foundation) | — | MIT | none | GA 2026-04-21 | De-facto API versioning; already wired (must add `AddApiExplorer()`) |
| Microsoft.AspNetCore.DataProtection | 2nd | **≥ 10.0.7 REQUIRED** | MIT | **CVE-2026-40372 (CVSS 9.1)** in 10.0.0–10.0.6 — **platform-scoped** (see below) | OOB patch 2026-04 | Underpins cookie/token protection; verify resolved ≥10.0.7 + rotate key ring (rotation required only where the affected config applies) |
| Microsoft.AspNetCore.Authentication.JwtBearer | 2nd | — | MIT | none direct | .NET 10 train | Inbound JWT resource-server validation |
| Microsoft.AspNetCore.Authentication.OpenIdConnect | 2nd | — | MIT | none direct | .NET 10 train | OIDC *client* / SSO relying party; auto-fetches peer JWKS |
| Microsoft.IdentityModel.JsonWebTokens (+ .Tokens) | 2nd | — | MIT | none on 8.19.1 | active | Modern JWT create/validate — **replaces** legacy `System.IdentityModel.Tokens.Jwt` |
| Microsoft.EntityFrameworkCore | 2nd | — | MIT | none | monthly patch | Core ORM; EF10 **named query filters** = soft-delete + tenant isolation natively |
| Microsoft.EntityFrameworkCore.Sqlite + Microsoft.Data.Sqlite | 2nd | — | MIT | engine CVE — see SQLitePCLRaw | .NET 10 train | Self-host (lite) provider; no server, no Docker |
| SQLitePCLRaw.bundle_e_sqlite3 | 2nd | **pin ≥ 3.0.3** (package version; bundles engine 3.50.4.5) | Apache-2.0 | bundles SQLite — **CVE-2025-6965** (CVSS up to 9.8) if engine < 3.50.2 | MS/Eric Sink | Carries native SQLite; explicit pin forces patched engine. NB: `3.0.3` is the *package* version (2026-05-07), not the engine version |
| Microsoft.Extensions.Caching.Hybrid | 2nd | — | MIT | none | active | L1(+L2 Redis) cache behind `ICacheService`; stampede protection + tag invalidation free |
| Microsoft.Extensions.Caching.StackExchangeRedis | 2nd | — | MIT | none | .NET 10 train | IDistributedCache Redis L2 (SaaS); pulls StackExchange.Redis transitively |
| Microsoft.AspNetCore.SignalR.StackExchangeRedis | 2nd | — | MIT | none in pkg (server Redis is infra) | 2026-06-09 | SaaS-only SignalR backplane; self-host uses none |
| Microsoft.AspNetCore.SignalR.Protocols.MessagePack | 2nd | — | MIT | none in pkg; heed MessagePack DoS advisory | 2026-06-09 | Compact frames for high-volume chat/event fan-out; JSON stays enabled too |
| MessagePack (MessagePack-CSharp) | 2nd-adjacent | ≥ 2.5.301 (transitive) | MIT | GHSA-4qm4-8hg2-g2xm DoS (patched ≥2.5.301); **never enable Typeless** | active | Serializer behind `AddMessagePackProtocol`; keep default safe resolver |
| Microsoft.Extensions.Http.Resilience | 2nd | — | MIT | none | 2026-06-09 | Retry/circuit-breaker/timeout on Helix `HttpClient` (Polly v8); **don't hand-roll a breaker** |
| Polly / Polly.Core (App-vNext) | 2nd (.NET Foundation) | — | BSD-3 | none | .NET Foundation | Engine under MS.Resilience; `Polly.Core` is also referenced directly by Infrastructure for the shared resilience pipelines (`ResiliencePolicies`) |
| System.Security.Cryptography (AesGcm, HKDF, RNG, HMACSHA256, CryptographicOperations) | 2nd | — | MIT | none on current line; pass `tagSizeInBytes:16` to `AesGcm` | dotnet/runtime | All crypto **primitives** for the token vault; only glue is hand-rolled |
| System.Security.Cryptography.ProtectedData | 2nd | — | MIT | none | 2026-06-09 | Windows DPAPI KEK-at-rest (opt-in hardening; machine-bound, not the default) |
| Azure.Security.KeyVault.Keys | 2nd | — | MIT | none current | 2026-05-06 | SaaS-only KEK custody (WrapKey/UnwrapKey, Managed-HSM, EU residency) |
| OpenTelemetry.Extensions.Hosting / .Exporter.OpenTelemetryProtocol | 2nd (.NET Foundation/CNCF) | — | Apache-2.0 | none | 2026-06-10 | Logs+traces+metrics export pipeline; default in .NET 10 / Aspire ServiceDefaults |
| OpenTelemetry.Instrumentation.AspNetCore / .Http / .Runtime | 2nd | — | Apache-2.0 | none | 2026-04-21 | Auto request/dependency/runtime telemetry |
| Npgsql.OpenTelemetry | 2nd | — | PostgreSQL | none | 2026-03-12 | DB-command spans (Postgres profile); stable alt to beta EFCore instrumentation |
| System.Threading.RateLimiter / Channels / PeriodicTimer / Net.WebSockets / Net.Http | 1st (in-box) | — | MIT | none | in-box | Adaptive throttle, fire-and-forget queue, recurring ticks, EventSub WS, Helix client |
| Microsoft.AspNetCore.Mvc.Testing | 1st (MS) | — | MIT | none | .NET 10 train | `WebApplicationFactory<Program>` for full-stack auth/tenant/middleware tests |
| Microsoft.AspNetCore.TestHost | 2nd (MS) | — | MIT | none | .NET 10 train | In-memory test server for the API tests (`NomNomzBot.Api.Tests`) |
| Microsoft.Extensions.TimeProvider.Testing | 2nd (MS) | — | MIT | none | Microsoft.Extensions train | `FakeTimeProvider` for deterministic clock-driven tests (cooldowns, token expiry, schedulers) |
| Microsoft.Playwright (+ .Xunit) | 2nd (MS) | — | MIT | none | Microsoft; lockstep release train | Black-box end-to-end harness (`NomNomzBot.E2E.Tests`) that drives a running instance in a real browser. Test-only; never shipped |
| Microsoft.Testing.Extensions.CodeCoverage | 1st/2nd (MS) | — | MIT-style | none | 1st-party | MTP-native coverage (`dotnet test --coverage`); replaces incompatible coverlet.collector |

#### 1b. Third-party — deliberately accepted (each earns its place)

| Name | Party | Security floor / pin | License | Known CVEs | Maintenance | Why it earns its place |
| ------ | ------- | --------- | --------- | ----------- | ------------- | ------------------------ |
| **Npgsql.EntityFrameworkCore.PostgreSQL** (+ **Npgsql**) | 3rd (MS-adjacent — EF team's PG lead) | — | PostgreSQL License (OSI permissive) | none on 10.x (driver CVE-2024-32655 fixed in 8.0.3) | active, 2026-05-27 | **Sole** credible PG EF provider; MS ships none. Enables SaaS Postgres + RLS |
| **StackExchange.Redis** | 3rd (MIT; pulled transitively by MS pkgs) | hold on the 2.x line (Resolved decision 5) | MIT | **none against the client**; the 2025-26 CVSS-10 RCEs are Redis **server** bugs | 2026-05-27; ~1.1B downloads | The .NET Redis client; required by HybridCache L2, SignalR backplane, run-once lock. Not a *new* owner dep |
| **Scalar.AspNetCore** | 3rd | — | MIT | none found | active through 2026 | API reference UI over MS-generated spec. Dev-only, one-line swap; optional vs .NET 10 built-in UI |
| **Wasmtime (wasmtime-dotnet)** | 3rd | pin ≥ patched line 43.0.1 | Apache-2.0 WITH LLVM-exception | April-2026 **Critical sandbox escapes** hit **Winch** + **aarch64-Cranelift**; **x86_64-Cranelift escaped those Criticals but was still hit by lower-severity issues** (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat); CVE-2026-27195 call_async DoS | very active (Bytecode Alliance) | Only memory-safe deny-by-default in-process sandbox on .NET 10. **SaaS** code executor. x86_64-Cranelift is **not advisory-free** → fast-patch SLA required (tension #6) |
| **Jint** | 3rd | — | BSD-2 | none published; **not a security boundary by its own docs** | very active (sebastienros/lahma) | Pure-managed JS interp, zero native deps → fits no-Docker self-host. **Lite** executor only (single trusted operator) |
| **OpenIddict** (.AspNetCore + .EntityFrameworkCore) | 3rd | — | Apache-2.0 | none open | active; led by Kévin Chalet, **commercially sponsored by Rock Solid Knowledge** (lower bus-factor than a lone-hobby project) | **Only if** we run an OIDC/OAuth2 *issuer*. Avoids hand-rolling the auth protocol; Duende is license-encumbered |
| **AwesomeAssertions** | 3rd (community fork) | — | Apache-2.0 | none | active (9.0→9.4 across 2026) | Rich object-graph asserts without the paid FluentAssertions license; namespace-compatible drop-in |
| **NSubstitute** | 3rd | — | BSD-3 / Castle.Core Apache-2.0 | none | active | No-telemetry mocking (Moq disqualified by SponsorLink). Grandfathered, already in use |
| **xunit.v3** | 3rd (.NET-Foundation-adjacent) | — | Apache-2.0 | none | active | Test framework; native MTP on .NET 10, lets us drop VSTest runner + Test.Sdk |
| **Testcontainers** (+ .PostgreSql, .Redis) | 3rd | — | MIT | none | active | **SaaS test subset only**: real Postgres RLS + real Redis pub-sub that SQLite/in-memory can't fake |
| **SocketIOClient** | 3rd | — | MIT | none | active | .NET Socket.IO client for the supporter-event sockets (StreamElements/Streamlabs/Tipeee/TreatStream) (Engine.IO v3, `EIO=V3`); `supporter-events.md` |
| **NSec.Cryptography** | 3rd | — | MIT | none under the build's NuGet audit (warnings are errors) | active | Ed25519 signature *verification* for the Discord interactions webhook (`X-Signature-Ed25519`). .NET 10 has no Ed25519 signature primitive and crypto is never hand-rolled. Confined to Discord verification; federation peer keys still use `rsa-sha256` (see §2) |
| **Stripe.net** | 3rd (vendor SDK) | — | Apache-2.0 | none under the build's NuGet audit (warnings are errors) | vendor-maintained | Typed outbound client for the hosted-billing boundary (`StripeGateway`; with no key configured every call fails closed). Card data stays Stripe-hosted |
| **Mapster** (+ Mapster.DependencyInjection) | 3rd | — | MIT | none under the build's NuGet audit (warnings are errors) | tracks the .NET 10 line | Referenced by `NomNomzBot.Application`. **No call sites in `server/src` today (checked 2026-09-30)** — it earns its place only when a mapping site needs it; remove the reference if none appears |
| **Makaretu.Dns.Multicast** | 3rd | — | MIT (upstream repo; the nuspec carries no license expression) | none under the build's NuGet audit (warnings are errors) | single-maintainer community library | mDNS / DNS-SD LAN advertising of `_nomnomz._tcp` (`deployment-distribution` §6). Loaded only by `MdnsAdvertiserHostedService` on self-host; `PrivateAssets=compile` stops its legacy `IPNetwork2` transitive from colliding with the BCL `System.Net.IPNetwork`. No in-box mDNS |
| **HtmlSanitizer** (Ganss.Xss) + **AngleSharp** (+ AngleSharp.Css) | 3rd | AngleSharp ≥ 1.5.0 | MIT | GHSA-pgww-w46g-26qg (mXSS, medium) in AngleSharp < 1.5.0 — fixed by the pin | active | Sanitizes the opt-in subscriber chat-HTML fragment (`HtmlFragmentAdapter`); hand-rolling an HTML sanitizer is a classic security foot-gun. HtmlSanitizer's stable line hard-pins the vulnerable AngleSharp 0.17.1, so the build takes the 9.1.x prerelease line and pins AngleSharp to the patched 1.5.x — see the version note in `server/Directory.Packages.props` |

#### 1c. Dev-time only (not shipped at runtime)

| Name | Party | Security floor / pin | License | Why |
| ------ | ------- | --------- | --------- | ----- |
| Cronos *(if cron needed)* | 3rd | — | MIT | Cron next-fire calc with correct DST/leap handling — the one part of scheduling worth not hand-rolling |
| DistributedLock.Postgres *(SaaS run-once / leader-election)* | 3rd | — | MIT | **Decided:** SaaS run-once / leader-election lock. Wraps `pg_try_advisory_lock` with async RAII/renewal behind `IRunOnceGuard` (no-op on lite) |

### 2. AVOIDED — third-party we deliberately do NOT take

| Avoided package | License/risk | What we use instead |
|-----------------|--------------|---------------------|
| **FluentAssertions ≥ 8** | **Xceed proprietary, $130/dev/yr commercial** — live license violation for a monetized SaaS | **AwesomeAssertions 9.4.0** (Apache-2.0, drop-in) or Shouldly 4.3.0 (MIT) |
| **coverlet.collector 10.0.0** | VSTest-only — **broken** under .NET 10 native `dotnet test`/MTP | Microsoft.Testing.Extensions.CodeCoverage (`dotnet test --coverage`) |
| **Moq** | SponsorLink email-hash exfiltration (4.20.0) | NSubstitute |
| **Newtonsoft.Json** | dead reference (pinned 13.0.4, zero source usage) | System.Text.Json (in-box) + native .NET 10 JsonPatch |
| **AspNetCore.HealthChecks.NpgSql** | stale (net8-targeted, last 2024-12-19); wraps a trivial connection open | In-box `AddCheck` over Npgsql / `AddDbContextCheck` |
| **Swashbuckle** | dropped from MS templates; heavier | Microsoft.AspNetCore.OpenApi (+ Scalar UI) |
| **Serilog** (+ sinks/enrichers) | 5 genuine 3rd-party pkgs duplicating ILogger+OTel; two pipelines | `ILogger` + `[LoggerMessage]` source-gen + OpenTelemetry (gains traces+metrics) |
| **MediatR** | forbidden by project rule; adds indirection | Direct typed-interface DI calls |
| **MassTransit** | heavyweight bus; duplicates in-process EventBus | Existing `EventBus` (lite) + thin `RedisEventBus` over `ISubscriber` (SaaS) |
| **FusionCache** | genuine 3rd-party hybrid cache now subsumed by MS | Microsoft.Extensions.Caching.Hybrid |
| **Finbuckle.MultiTenant** | resolution/store we already have | `CurrentTenantService` + EF10 named query filters |
| **FluentMigrator** | duplicates EF Migrations; doesn't remove two-dialect reality | EF Migrations (two provider assemblies, CI-gated) |
| **EFCore.NamingConventions** | cosmetic snake_case only (YAGNI) | Defer; hand-roll a convention if ever wanted |
| **Innofactor/EfCore.Json converters** | ~30 LOC trivially hand-rolled, need full `ValueComparer` control | Hand-rolled `ValueConverter<T,string>` + `ValueComparer` convention |
| **Quartz.NET / Hangfire** | force shared-RDBMS store + 2nd self-host config path; Hangfire is LGPL | `BackgroundService` + `PeriodicTimer` + `Channels`; event-store covers durability |
| **TwitchLib** (umbrella + IRC client) | umbrella stale since 2022; IRC client = dead-end (100-channel join cap); doesn't solve conduits/rate-limit | Hand-rolled Helix client + EventSub/conduits (in-box WS/HMAC) |
| **ClearScript.V8** | interop bridge, **not** a multi-tenant isolation boundary; heavy native V8 | Wasmtime (SaaS) / Jint (lite) |
| **Duende IdentityServer** | Community license excludes redistribution **and** customer-facing SaaS — both apply here (we'd otherwise clear the **< $1M USD annual gross revenue** Community gate while pre-revenue, but those two exclusions disqualify us regardless; revenue ceiling bites once monetized). License effective date **2026-06-02** — re-read before quoting | OpenIddict (if an issuer is needed at all) |
| **NSec / BouncyCastle** — avoided for federation keys; accepted for Discord Ed25519 (NSec.Cryptography only, see §1b) | only needed for Ed25519 (no native EdDSA on .NET 10) | Federation peer keys: `rsa-sha256` → in-box `System.Security.Cryptography`. Discord interactions signature: NSec.Cryptography |
| **MiniValidation** | niche closed in .NET 10 (built-in `AddValidation` now recurses) | In-box `AddValidation()` source generator |
| **AWS KMS SDK** | 3rd-party, large | Azure Key Vault (2nd-party, MIT) by default; AWS only if hosting on AWS |

### 3. Per-subsystem decisions

#### Web API host (controllers, versioning, errors, rate-limit, caching, health, CORS, OpenAPI)
**Decision:** stay ~100% in-box. Keep **controllers** (better than minimal APIs for the per-action min-level authz ladder, both GA in .NET 10). Keep Asp.Versioning 10.0.0; **add the missing `AddApiExplorer(GroupNameFormat="'v'VVV")`** and hand-roll an `IOpenApiDocumentTransformer` for per-version docs (avoid the RC `Asp.Versioning.OpenApi` until GA). **Re-check NuGet for a GA tag before committing the hand-roll:** the RC (`10.0.0-rc.1`) already ships the final API surface and `WithDocumentPerVersion()` — the exact per-version-doc feature being hand-rolled here. If a GA tag has landed, drop the custom `IOpenApiDocumentTransformer` and use `WithDocumentPerVersion()` instead (don't build what MS now ships). Replace the custom `GlobalExceptionMiddleware` with **`AddProblemDetails()` + `IExceptionHandler` + `UseExceptionHandler()`** → RFC 9457 (supersedes 7807) for free. Drop the stale `AspNetCore.HealthChecks.NpgSql` for an in-box `AddCheck`. **Accept one 3rd-party: Scalar** (dev-only UI). Best practice (2026-06): rate-limit counters are **per-instance** — SaaS multi-node needs a Redis-backed limiter (no in-box distributed limiter exists); output caching ≠ response caching, never use `IDistributedCache` as the output-cache store.

#### Persistence — EF Core 10, one model across Postgres + SQLite
**Decision (the mechanism in code today):** in-box EF + the one genuine 3rd-party **Npgsql** provider. The model is authored Postgres-first: the Postgres configurations keep their native column types (`jsonb`, `hstore`, `text[]`). `ProviderCompatibilityExtensions` rewrites those columns for SQLite at model-build time — each becomes a `TEXT` column behind a Newtonsoft JSON value converter and comparer, and the step never runs on Postgres — so one model builds on both providers and the two migration sets differ only in the declared column type. Both migration sets are generated (`NomNomzBot.Infrastructure` for Postgres, `NomNomzBot.Migrations.Sqlite` for SQLite) and parity is checked with `scripts/migration-check.ps1`, which proves a migration survives an upgrade on a database that already holds rows. Also in place: soft-delete + tenant EF query filters (`ApplyTenantAndSoftDeleteFilters`) and the `TenantSequences` table for per-tenant monotonic IDs (SQLite has no sequences; identity is global on both providers). Postgres RLS (`SET/RESET app.tenant_id`) is an open owner question. **Pin `SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3`** (package version; bundles engine 3.50.4.5 — CVE-2025-6965; `3.50.x` is the engine line, not the package version).

#### Distributed cache + pub/sub (`ICache` / `IEventBus`)
**Decision:** all-Microsoft. Re-implement `ICacheService` on **HybridCache** — L1-only for self-host (no Redis), L1+Redis-L2 for SaaS (`AddStackExchangeRedisCache`). Keep the in-process `EventBus` for lite; add a thin `RedisEventBus : IEventBus` over `ISubscriber` (StackExchange.Redis, transitive) for SaaS — one publish-once / subscribe-and-redispatch boundary to avoid double-delivery. **Pin StackExchange.Redis at 2.13.17** until the 3.0 RESP3-default line bakes. **SaaS cache/pub-sub server = Garnet (MIT, Microsoft)** — chosen for its permissive MIT license, which keeps the SaaS deployment off the AGPLv3 obligations that Redis 8 would impose; the .NET client stays **StackExchange.Redis (2.13.17)** pointed at Garnet's RESP endpoint (Garnet speaks RESP, so the client is unchanged). Patch the server for the 2025-26 RCEs per its own advisory track.

#### Realtime — SignalR
**Decision:** server stays 100% Microsoft. `AddSignalR().AddMessagePackProtocol()` (run JSON + MessagePack both enabled); add `SignalR.StackExchangeRedis` **only in the SaaS profile**; self-host is single-process in-memory. **Bump MessagePack protocol 10.0.8 → 10.0.9** to avoid a split MessagePack version. Auth: do **not** use the long-lived user JWT for OBS overlay sockets — mint a per-channel capability **OverlayToken**; on WebSocket the token is validated once at connect, so use `WithStatefulReconnect` + fresh-token-on-reconnect, and **scrub `access_token` from logs**. Clients: `@microsoft/signalr` for OBS overlays (2nd-party JS); KMP dashboard → **SignalRKore 0.9.13 (Apache-2.0)** is the decided realtime client (single KMP-common client across targets), with a hand-rolled SignalR-over-Ktor-WebSocket client as the documented fallback if SignalRKore goes unmaintained (`2026-06-16-frontend-structure.md` §9).

#### AuthN / OIDC federation
**Decision:** split the three jobs. **Resource server + OIDC client = 100% MS** (JwtBearer + OpenIdConnect with `Authority`/`MetadataAddress`). Two immediate security fixes: migrate off legacy `System.IdentityModel.Tokens.Jwt` `JwtSecurityTokenHandler` → **`JsonWebTokenHandler` 8.19.1**, and move signing **HS256 → RS256/ES256** (HS256 is unfederatable — sharing the secret = sharing signing power). **Pin DataProtection ≥ 10.0.7 and rotate the key ring** (CVE-2026-40372, CVSS 9.1) — but the affected configuration is **platform-scoped**: it hits .NET 10 on **Linux/macOS/non-Windows**, OR .NET Framework / netstandard2.0 targets on any OS. A .NET 10 app on **Windows is *not* in the primary affected config**. So the **SaaS profile on Linux containers IS exposed** (pin + rotate mandatory); a **Windows self-host of the lite profile likely is not** (still pin defensively; rotation only required if exposed). **OIDC provider/issuer:** adopt **OpenIddict 7.5.0** *only if* first-party SSO or a real OIDC handshake is needed — bus-factor risk is moderate (led by Kévin Chalet but **commercially sponsored by Rock Solid Knowledge**, not a lone hobby project), further mitigated by Apache-2.0 forkability; reject Duende. (Duende rejection: a **pre-revenue** NomNomzBot *would* qualify for the free Community Edition today — its eligibility gate is **< $1M USD annual gross revenue** — but the **redistribution + customer-facing-SaaS exclusions** disqualify us regardless, and the revenue ceiling would bite once monetized. Re-read the Duende license before quoting; it has a fresh effective date of **2026-06-02**.) **Cross-instance federation** = the schema's signed-event model (peer public keys, KeyId rotation), **not** OIDC-mTLS: use **`rsa-sha256` → zero 3rd-party** (avoid Ed25519/NSec); mTLS transport via native Kestrel/HttpClient client certs.

#### Crypto / secrets — token vault, envelope DEKs, crypto-shred
**Decision:** hand-roll the **AEAD + envelope + crypto-shred data-plane** on in-box `System.Security.Cryptography` (glue, not primitives — permitted). AES-256-GCM with `tagSizeInBytes:16`; **AAD = tenantId‖provider‖tokenType‖keyVersion** (anti-transplant); 96-bit random nonce per row; HKDF for purpose-separated subkeys; **per-subject/per-tenant DEKs** make crypto-shred O(1) (destroy the DEK row). **First action regardless of profile:** replace the current `EncryptionService` (AES-CBC, no MAC, key=SHA256(rawKey), no AAD — live cross-tenant transplant defect) with the AesGcm+AAD service and re-encrypt stored tokens. KEK custody: **lite** = file keystore (0600, cross-platform default) + optional Windows DPAPI; **SaaS** = the one place we accept a vendor SDK — **Azure Key Vault `Azure.Security.KeyVault.Keys` 4.10.0** (MIT, EU Managed-HSM), loaded only in the `kms_envelope` DI branch so the lite binary carries zero crypto 3rd-parties.

#### Sandbox execution — user-authored TS/JS
**Decision:** the design's split survives the mid-2026 truth check. **SaaS = Wasmtime 44.0.0** (run **only x86_64-Cranelift** — it dodged both April-2026 *critical* sandbox escapes; never enable Winch or aarch64-Cranelift). **But x86_64-Cranelift is not advisory-free** — the same April-2026 batch still hit it with lower-severity issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat), so the fast-patch SLA in tension #6 is **mandatory, not optional hedging**. **lite = Jint 4.9.2** (resource-safety threat model = single trusted operator). Both behind one `IScriptExecutor`. Reject ClearScript/V8 (not an isolation boundary). Compensating controls: host-call budget + wall-clock watchdog (epoch interruption doesn't preempt host calls — CVE-2026-27195 / issue #9188), WIT value-in/value-out contract, fail-closed unknown-action/condition, SSRF egress allowlist. **Resolved:** AES-GCM field cipher + `DekRotationService`; EF tenant query filter wired. **Open:** Postgres RLS (owner question), `JsonWebTokenHandler` migration (S-JWT-HANDLER).

#### Twitch integration — Helix + EventSub
**Decision:** **hand-rolled** core (the textbook case where a 3rd-party doesn't earn its place). `HttpClient` via `IHttpClientFactory`; Helix DTOs are hand-written; `System.Text.Json`; **`Microsoft.Extensions.Http.Resilience` 10.7.0** for retry/breaker + a **custom `DelegatingHandler`** for Twitch's header-driven adaptive rate limiting (the generic pipeline can't do it). EventSub: **lite = `ClientWebSocket`** (in-box); **SaaS = conduits + webhooks** with in-box `HMACSHA256` signature verification + challenge-response + replay rejection. IRC retired (done) — `TwitchIrcService` is gone (IRC join cap = 100 channels); chat is read via EventSub `channel.chat.message` and sent via the Helix Send Chat Message API. Net new deps: **one** (MS.Http.Resilience, 2nd-party).

#### Logging / observability
**Decision:** **drop Serilog**, standardize on `ILogger` + `[LoggerMessage]` source-gen + **OpenTelemetry** (OTLP for logs+traces+metrics; the CNCF/.NET-10/Aspire default = acceptable 2nd-party). Set `IncludeFormattedMessage`/`ParseStateValues`/`IncludeScopes` so structured fields survive (closes the old reason to keep Serilog). DB spans via stable **Npgsql.OpenTelemetry** (avoid the beta EFCore instrumentation). One loss: no file sink — for lite keep `AddConsole()` and document "pipe to file / local OTel Collector". PII discipline: never log chat/usernames/tokens; add low-cardinality `tenant_id` as a scope/span attribute.

#### Background jobs / scheduling / run-once
**Decision:** keep MS-native `BackgroundService` + `PeriodicTimer` + `Channels` (already shipped, zero-dep). Add the smallest thing only at real gaps: **SaaS run-once / leader-election** = **`DistributedLock.Postgres` 1.3.1 (MIT)** behind `IRunOnceGuard` (no-op on lite) — its async RAII/renewal over `pg_try_advisory_lock` is the picked mechanism, not a hand-roll; **cron** = `Cronos` (MIT) parser only, driven by our own job table. Reject Quartz/Hangfire (force shared-RDBMS store + 2nd self-host path; Hangfire LGPL). **Latent bug:** current `BackgroundService`s will double-fire on multi-instance SaaS until `IRunOnceGuard` lands.

#### Validation / serialization
**Decision:** MS-only. `System.Text.Json` (already native); **consolidate the 6 duplicated `JsonSerializerOptions`** into one shared extension; enable **`.Strict` preset on untrusted inbound JSON** (EventSub, user pipelines, GDPR import). Source-gen `JsonSerializerContext` for hot/AOT/event-store types. Event-journal polymorphism: hand-roll a `JsonConverter<DomainEvent>` (discriminator + fail-closed + upcaster switch) over attribute-only `[JsonDerivedType]`. Request validation: in-box **`.NET 10 AddValidation()` source generator** (reached MVC parity — nested objects, collections, records, `IValidatableObject`); push async/uniqueness/allowlist rules into service-layer validators returning `Result<T>`. **Drop Newtonsoft.Json and the unused FluentValidation reference** (net −2 deps).

#### Testing / quality
**Decision:** **remove FluentAssertions 8.10.0 immediately** (live license violation) → **AwesomeAssertions 9.4.0**. Migrate xunit v2 → **xunit.v3 3.2.2** + native MTP (drop Test.Sdk + VSTest runner). **Replace coverlet.collector** (VSTest-only, broken on MTP) with MS MTP coverage. Keep **NSubstitute**. Add **Mvc.Testing** (`WebApplicationFactory`) for end-to-end security tests. Integration DB: default to **SQLite + in-memory adapters** (zero deps, real code paths); add **Testcontainers** Postgres/Redis only for the SaaS subset that must prove **RLS tenant isolation** and real pub-sub. Highest-value tests: cross-tenant IDOR, tenant query-filter/RLS, AES-GCM AAD non-transplantability, fail-closed pipeline semantics.

### 4. Unavoidable-third-party justification

**Npgsql.EntityFrameworkCore.PostgreSQL (+ Npgsql).** Microsoft ships no first-party PostgreSQL EF provider, and Postgres is the SaaS database of record (RLS, scale, `jsonb` where provider-specific tuning is wanted). There is no credible alternative provider. It is maintained by Shay Rojansky, the Microsoft EF Core team's PostgreSQL lead, under the permissive OSI PostgreSQL License, with year-round activity (10.0.2 / Npgsql 10.0.3, 2026-05-27) and no open 10.x CVEs — making it the rare 3rd-party that is effectively 2nd-party-adjacent and clears the bar by default.

**StackExchange.Redis.** Any Redis path on .NET — HybridCache's L2, the SignalR backplane, the run-once lock — sits on this client; there is no in-box .NET Redis client and no serious competitor. It is MIT, maintained by Stack Overflow/Marc Gravell with ~1.1B downloads, and is pulled in *transitively* by the Microsoft caching/SignalR packages, so it is not a new owner-chosen dependency. The frightening 2025-26 CVSS-10 advisories (RediShell, DarkReplica) are against the Redis **server**, not this client — an ops patching concern, not a code dependency. We pin 2.13.17 and let the 3.0 RESP3-default line bake.

**Wasmtime (wasmtime-dotnet).** Multi-tenant execution of untrusted user JS requires a real isolation boundary. .NET 10 removed CAS/AppDomain isolation, so a hand-rolled "interpreter + reflection allowlist" is not a security boundary — exactly the rule against hand-rolling sandboxes. Wasmtime is the only memory-safe, deny-by-default, in-process boundary available, the WIT host-import surface *is* the capability allowlist, and it is actively maintained by the Bytecode Alliance under Apache-2.0-WITH-LLVM-exception. The April-2026 *critical* sandbox escapes did **not** affect the production-default x86_64-Cranelift backend (only Winch and aarch64-Cranelift), which we mandate. That backend is **not advisory-free**, however — the same (largest-ever, LLM-discovered) April-2026 batch still landed lower-severity x86_64 issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat). Mandating x86_64-Cranelift removes the Critical-escape exposure but **not** the need to patch promptly, which is why the fast-patch SLA (tension #6) is a hard requirement rather than an optional hedge.

**OpenIddict** *(conditional — only if we run an OIDC/OAuth2 issuer).* ASP.NET Core ships only the OIDC *client* handler and the *resource-server* validator — there is no in-box authorization server, and none on the .NET 10 roadmap. Standing up `/authorize` + `/token` + JWKS + PKCE + grant validation ourselves is hand-rolling the auth protocol, which the rule forbids. OpenIddict is the de-facto open-source ASP.NET Core OIDC server with a native EF Core store fitting our dual-provider model, under permissive Apache-2.0. The only other mature option, Duende, is license-encumbered precisely for a PolyForm Noncommercial self-host + multi-tenant product: although a pre-revenue NomNomzBot would clear Duende Community Edition's **< $1M USD annual gross revenue** eligibility gate today, the **redistribution and customer-facing-SaaS exclusions** disqualify us regardless of revenue, and the revenue ceiling would bite once monetized (re-read the Duende license — fresh effective date **2026-06-02** — before quoting terms). OpenIddict's bus-factor is moderate, not severe: it is led by Kévin Chalet but **commercially sponsored by Rock Solid Knowledge**, and the Apache-2.0 license keeps it forkable.

**AwesomeAssertions** *(the rich-assertions library — decided).* FluentAssertions ≥ 8 moved to the proprietary Xceed license ($130/dev/yr commercial) — a live violation for a monetized SaaS. The testing standard ("assert data shape/invariants, not surface") wants object-graph/collection assertions. AwesomeAssertions is the community **Apache-2.0 fork of FluentAssertions** (7) with a namespace-compatible API (near-one-line migration), and is the binding pick for rich assertions across the test suite. Its single-org-fork bus-factor is the residual risk; Shouldly (MIT, non-fork) stands as the contingency replacement should that fork stall, at the cost of a syntax rewrite.

**Testcontainers** *(SaaS test subset only).* SQLite-as-Postgres-substitute is a known integration-test trap — it will not catch RLS gaps, jsonb/Npgsql-converter bugs, or migration drift, which are the security-critical SaaS isolation invariants. Real Postgres/Redis cannot be faked for those tests, and hand-rolling container lifecycle is wasted effort. Testcontainers is MIT, actively maintained, and confined to one SaaS test assembly so its Docker requirement never bleeds into the lite profile or unit suites.

### 5. Resolved decisions (final — see `2026-06-16-decisions-resolved.md` #1–#10)

Every item below is a **binding decision**; the rationale is retained for context. Items phrased as a prerequisite are plan **dependencies** (ordering is the task board's job), not deferrals.

1. **Distributed rate limiting (SaaS).** Multi-node per-node limits would be N× — a correctness gap, not just perf. *Decided:* the `IRateLimiter` adapter — Redis-backed token buckets (SaaS) / in-process `System.Threading.RateLimiter` (self-host), with a global Helix bucket + per-channel fair sub-budgets + per-tenant inbound caps (`spec/scaling-qos.md` §4).

2. **Jint is not a security boundary.** *Decided:* the lite profile is **single-trusted-operator only** (hard commit) — out of the threat model is any multi-user/shared lite deployment; that path requires Wasmtime + per-tenant process isolation.

3. **OIDC issuer vs. resource-server-only.** *Decided:* adopt **OpenIddict, feature-gated** — the authorize/token/JWKS surface is stood up only when `federation`/`multi_user_sso` is enabled; otherwise JwtBearer-only resource-server with signed-event federation. The issuer surface is hardened per `spec/federation-oidc.md`.

4. **HS256 → asymmetric signing.** *Decided:* RS256/ES256 issuance + published JWKS is a **hard dependency** of federation — federation does not start before it lands (`spec/federation-oidc.md`).

5. **StackExchange.Redis 3.0.** *Decided:* **hold at 2.13.17**; a 3.x bump requires a RESP2→RESP3 reply-shape audit first.

6. **Wasmtime/Cranelift advisory exposure.** *Decided:* **x86_64-Cranelift only**, with a mandatory advisory-subscription + fast-patch SLA on the SaaS edge (required, not an optional hedge).

7. **File logging.** *Decided:* **console-only for lite** (OTel + console output); no custom file `ILoggerProvider` (YAGNI — operators tail container/console).

8. **Multi-instance double-fire.** *Decided:* `IRunOnceGuard` (pg advisory lock) is a **hard dependency** of any multi-instance SaaS deploy — single-fire BackgroundServices ship before multi-node (`spec/scaling-qos.md` §1).

9. **DataProtection CVE-2026-40372.** *Decided:* pin DataProtection **≥ 10.0.7** on all profiles AND **rotate the key ring on every Linux/non-Windows (SaaS) deployment** — rotation (not just a version bump) invalidates forged-eligible tokens; SaaS Linux containers are exposed, a Windows lite self-host is not.

10. **Crypto-shred completeness.** *Decided:* **O(1) ciphertext shred (`[PII-shred]`) is the launch posture**; row-level plaintext scrub (`[PII-scrub]` usernames/messages) + one-subject-per-event enforcement is **committed dependency work** for the plaintext/multi-subject paths (`spec/gdpr-crypto.md`), not a deferral of the ciphertext path.

### Sources (verified 2026-06-16)

- DataProtection CVE-2026-40372: https://github.com/dotnet/announcements/issues/395 · https://www.bleepingcomputer.com/news/microsoft/microsoft-releases-emergency-security-updates-for-critical-aspnet-flaw/
- FluentAssertions license / AwesomeAssertions: https://www.infoq.com/news/2025/01/fluent-assertions-v8-license/ · https://www.nuget.org/packages/AwesomeAssertions
- OpenIddict 7.5.0 (Apache-2.0): https://www.nuget.org/packages/OpenIddict · https://github.com/openiddict/openiddict-core
- StackExchange.Redis 2.13.17: https://www.nuget.org/packages/stackexchange.redis/ · https://stackexchange.github.io/StackExchange.Redis/ReleaseNotes
- Wasmtime April-2026 advisories (x86_64-Cranelift escaped the *Critical* sandbox escapes but was still hit by lower-severity issues — not advisory-free): https://bytecodealliance.org/articles/wasmtime-security-advisories · aarch64 Critical CVE-2026-34971 https://advisories.gitlab.com/pkg/cargo/wasmtime/CVE-2026-34971/ · x86_64 lower-sev CVE-2026-24116 (f64.copysign) https://github.com/advisories/GHSA-vc8c-j3xm-xj73 · x86_64 lower-sev CVE-2026-34944 (f64x2.splat) https://advisories.gitlab.com/pkg/cargo/wasmtime/CVE-2026-34944/
- Npgsql 10.0.2 / 10.0.3: https://www.nuget.org/packages/npgsql.entityframeworkcore.postgresql/ · https://www.nuget.org/packages/npgsql/
- Jint (latest stable 4.9.2): https://www.nuget.org/packages/Jint · https://github.com/sebastienros/jint
- SQLite CVE-2025-6965 / SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3 (package version; bundles engine 3.50.4.5): https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/ · https://github.com/ericsink/SQLitePCL.raw/issues/636 · https://github.com/advisories/GHSA-2m69-gcr7-jv3q
- HybridCache GA: https://devblogs.microsoft.com/dotnet/hybrid-cache-is-now-ga/
- EF Core 10 named query filters: https://www.milanjovanovic.tech/blog/named-query-filters-in-ef-10-multiple-query-filters-per-entity
- .NET 10 AddValidation source generator: https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation · https://medium.com/@adrianbailador/minimal-api-validation-in-net-10-8997a48b8a66
- OpenTelemetry .NET: https://opentelemetry.io/docs/languages/dotnet/logs/ · https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel
- Twitch conduits / IRC migration: https://dev.twitch.tv/docs/eventsub/handling-conduit-events/ · https://dev.twitch.tv/docs/chat/irc-migration/
- AesGcm .NET 10 / cross-platform crypto: https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.-ctor?view=net-10.0 · https://learn.microsoft.com/en-us/dotnet/standard/security/cross-platform-cryptography
- Scalar: https://github.com/scalar/scalar/tree/main/integrations/dotnet/aspnetcore
- xUnit v3 / MTP: https://xunit.net/releases/v3/3.2.2 · https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage
- Testcontainers: https://www.nuget.org/packages/Testcontainers/
- Duende Community Edition eligibility (< $1M USD gross revenue; redistribution + customer-facing exclusions; license effective 2026-06-02): https://duendesoftware.com/products/communityedition · https://duendesoftware.com/license/SoftwareLicense.pdf
- OpenIddict commercial sponsorship (Rock Solid Knowledge): https://github.com/openiddict/openiddict-core · https://kevinchalet.com/2025/07/07/openiddict-7-0-is-out/
- Asp.Versioning.OpenApi RC ships final API + `WithDocumentPerVersion()` (re-check for GA): https://devblogs.microsoft.com/dotnet/api-versioning-in-dotnet-10-applications/ · https://github.com/dotnet/aspnet-api-versioning/wiki/OpenAPI-Options

### Corrections applied (adversarial fact-check, verified 2026-06-16)

- **SQLitePCLRaw pin corrected** — `bundle_e_sqlite3 ≥ 3.50.2` was an impossible/incorrect pin (`3.50.x` is the SQLite *engine* line, not the package version). Changed every occurrence (master table, Persistence decision, Sources) to **`≥ 3.0.3`** (package version, published 2026-05-07, bundles engine 3.50.4.5).
- **CVE-2026-40372 (DataProtection) re-scoped as platform-conditional** — removed the "highest-severity item in the whole stack / everyone exposed" framing; the affected config is .NET 10 on Linux/macOS/non-Windows OR .NET Framework/netstandard2.0 on any OS. Noted SaaS-on-Linux IS exposed (pin + rotate mandatory); a Windows lite self-host likely is not. Updated master table, Auth decision, and tension #9. Kept the ≥10.0.7 pin + key-ring-rotation guidance.
- **OpenIddict bus-factor softened** — replaced "single maintainer (key-person risk)" with "led by Kévin Chalet, commercially sponsored by Rock Solid Knowledge" across the master table, Auth decision, justification, and tension #3 (retitled). Kept the Apache-2.0 forkability mitigation; conclusion unchanged.
- **Duende rejection reasoning expanded** — added that Community Edition's actual gate is **< $1M USD annual gross revenue** (a pre-revenue NomNomzBot would qualify today), but the **redistribution + customer-facing-SaaS exclusions** disqualify us regardless, with the revenue ceiling biting once monetized. Flagged the license's fresh effective date (**2026-06-02**) to re-read before quoting. Updated AVOIDED table, Auth decision, and justification. Conclusion (reject Duende → OpenIddict) unchanged.
- **Asp.Versioning.OpenApi GA re-check note added** — the RC (`10.0.0-rc.1`) already ships the final API + `WithDocumentPerVersion()` (the exact per-version-doc feature being hand-rolled); added a note to re-check NuGet for a GA tag before committing the hand-roll and to drop the custom `IOpenApiDocumentTransformer` if GA has landed (Web API host decision).
- **Wasmtime strengthened — x86_64-Cranelift is not advisory-free** — clarified that x86_64-Cranelift escaped only the April-2026 *Critical* sandbox escapes; the same batch still hit it with lower-severity issues (CVE-2026-24116 f64.copysign, CVE-2026-34944 f64x2.splat). Updated the master table, Sandbox decision, justification, and tension #6 to make the fast-patch SLA a hard requirement rather than optional hedging. Added the two lower-severity CVE references to Sources.
