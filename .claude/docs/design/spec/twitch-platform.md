# Twitch and Platform Conventions

Twitch EventSub and Helix, platform conventions and identity, supporter events, broadcaster live ops, stack.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

## twitch-eventsub

**Owner area:** EventSub lifecycle (`IHostedService`), transport adapter, subscription registry, notification handlers, reconnect/backfill, idempotent journaling.

### 1. Entities

Built. Fields live in code: `server/src/NomNomzBot.Domain/Platform/Entities/` (`EventSubSubscription`, `EventSubConduit`, `EventSubConduitShard`, `EventSubInboxMessage`), `Domain/EventStore/Entities/EventJournal.cs`, and `Domain/Identity/Entities/ChannelEvent.cs` (the live form of schema F.4 "`TwitchChannelEventLog`"; written by `TwitchChannelEventLogProjection`, `Id` = the journal `EventId`).

**Ownership boundary.** This subsystem writes the subscription, conduit, shard and inbox rows and `IdempotencyKey`. It appends to `EventJournal` and allocates `TenantSequence` only through event-store (`IEventJournal.AppendAsync`, `ITenantSequenceAllocator`; see event-store.md). Read models projected from the journal (`Streams`, `TwitchSubscribers`, `TwitchFollowers`, `RewardRedemptions`, `ChannelEvent`) belong to the projection subsystem.

### 2. Domain events

Per-topic domain events (`FollowEvent`, `CheerEvent`, `RaidEvent`, `ChannelOnlineEvent`, and so on) are reused unchanged and live in their domain modules. A Twitch subscription type with no prior domain event (shared-chat, ad-break, charity, goals, shield-mode, suspicious-user, warnings, unban-requests, automod, VIP/moderator add-remove, custom power-up, automatic-reward redemption) gets its event added in its owning module.

Built; contract in source: lifecycle events in `server/src/NomNomzBot.Domain/Twitch/Events/`; `EventSubTransportKind { WebSocket, Conduit, Webhook }` and `EventSubTokenOwnerKind` in `Domain/Platform/Enums/`.

`EventSubTransportKind` (wire handle) is distinct from `platform-conventions` `EventSubTransportMode { WebSocket, ConduitWebhook }` (deployment profile). A SaaS profile drives both `Conduit` and `Webhook` wire kinds.

### 3. Service interfaces

All in `NomNomzBot.Application/Contracts/Twitch/` (`IEventSource` in `Contracts/Platform/`). Signatures live in code.

#### 3.1 `IEventSource` — cross-platform inbound-event seam
- One implementation: `TwitchEventSubHostedService` (`Provider = "twitch"`; the same singleton also backs `ITwitchEventSubService`, `IActiveInstanceGate`, `IEventSubHandoverReadiness`, `IHostedService`). No `KickEventSource`, `YouTubeEventSource` or `XEventSource` exists.
- Kick and YouTube ingest without `IEventSource` and publish the same canonical domain events with `Provider` stamped (table in `supporter-events.md` §4.1).
  - Kick: `KickWebhookController` (`POST api/v1/webhooks/kick`) calls `IKickWebhookIngest`; `KickEventSubscriptionWorker` reconciles the webhook set every 5 minutes.
  - YouTube: `YouTubeLiveChatPollWorker` (2-minute liveness probe offline; API `pollingIntervalMillis` with a 5 s floor live) and `YouTubeLiveChatEventTranslator`.
  - X Live: **not built**, no ingest path.

#### 3.2-3.4 Registry, transport, dispatcher
- `ITwitchEventSubService` (implemented by the hosted service) delegates to the selected `IEventSubTransport`.
- Twitch forbids subscriptions from different users on one WebSocket session, so each token owner (`EventSubOwnerKeys`: `"bot"`, a broadcaster tenant Guid string, or `"conduit-shard"`) gets its own session.
- The only transport is `WebSocketEventSubTransport`. Conduit mode rides it: the shard is one more owner session and subscriptions use `transport: { method: "conduit", conduit_id }` on the app token.
- **Not built:** `ConduitEventSubTransport`, a webhook transport, `EventSubWebhookController`, `IWebhookSignatureVerifier`. Design kept in §3.6 and §5.2; `IEventSubTransport` needs no change to add it.
- `INotificationDispatcher` is called by the transport sink. Two dedupe layers, in order: (1) journal append idempotent on the message-id-derived `EventId`; (2) `IDuplicateNotificationSuppressor.TryClaimAsync(..., window 5 min)` for the same real-world event under two message ids (blue/green overlap, reconnect). Fan-out runs on the genuinely-new path only. A duplicate is still journaled with `WasDuplicate = true`. Unknown type with no translator is journaled raw and skipped. A faulting translator is isolated and logged.
- The raw `eventsub` row is the replay source; `JournalingEventBusDecorator` records the derived `domain` rows by design.

#### 3.5 Journal append
Owned by event-store (`IEventJournal.AppendAsync(AppendEventRequest)`). No local journal-writer interface.

#### 3.6 `IWebhookSignatureVerifier` — **not built** (SaaS webhook path)
Design: `bool Verify(messageId, messageTimestamp, ReadOnlySpan<byte> rawBody, signatureHeader, ReadOnlySpan<byte> secret)`. Checks `Twitch-Eventsub-Message-Signature = "sha256=" + HMAC(secret, id + timestamp + rawBody)` with `CryptographicOperations.FixedTimeEquals`; rejects timestamps older than 10 minutes. In-box `HMACSHA256`, pure function.

#### 3.7 `IEventSubEventTranslator` — one per subscription type
Built: `Contracts/Twitch/IEventSubEventTranslator.cs`, implementations in `Infrastructure/Platform/Eventing/Translators/`. Decision: one translator per type, not a `switch`, because `IEventBus.PublishAsync<TEvent>` binds handlers by compile-time type. A translator is pure parse + publish (deps `IEventBus` + `TimeProvider`), may publish zero, one or several events, and reads payloads null-tolerantly. New type = new file, auto-discovered.

#### 3.8 Supporting seams
Built, in `Contracts/Twitch/`: `IEventSubNotificationSink`, `IEventSubConditionBuilder`, `IDuplicateNotificationSuppressor`, `IEventSubInbox`, `IEventSubHandoverReadiness`, `IEventSubConduitShardCoordinator` (ShardCount = 2), `IEventSubGapBackfillService`; `IActiveInstanceGate` in `Common/Interfaces/`. `IEventSubHandoverReadiness` backs the `/health/ready` check `eventsub-handover`. The shard coordinator is not registered unless `EventSub:Conduits:Enabled` is true.

### 4. DTOs / contracts
Built: `Application/DTOs/Twitch/EventSub/` (`EventSubNotification`, `EventSubSubscriptionRequest`, `TwitchSubscriptionResult`, `EventSubTransportHandle`, `EventSubResponseDtos.cs`). The journal-append DTOs belong to event-store. The dispatcher builds `AppendEventRequest` with `Source="eventsub"` and a MessageId-derived deterministic `EventId`.

### 5. Controller endpoints

#### 5.1 `EventSubController` (built: `Api/Controllers/V1/EventSubController.cs`)
Route `api/v{version}/channels/{channelId}/eventsub`: `GET subscriptions`, `POST subscriptions`, `DELETE subscriptions/{id}`, `POST reconcile`. Gate-2 action keys, seeded as global `ActionDefinitions` (plane `management`, tier `low`, grantable via permit): `eventsub:read` (floor Moderator 10), `eventsub:subscribe` (floor Editor 30; also used by reconcile), `eventsub:unsubscribe` (Editor 30). Without the rows the resolver fails closed (every call 403).

#### 5.2 `EventSubWebhookController` — **not built** (SaaS profile)
Designed shape: `POST /eventsub/webhook`, `[AllowAnonymous]`, HMAC-gated, raw body read before deserializing. Branch on `Twitch-Eventsub-Message-Type`: `webhook_callback_verification` returns `200 text/plain` with the challenge; `notification` builds `EventSubNotification`, calls the dispatcher, returns `200`; `revocation` marks the row `revoked`, emits `EventSubRevokedEvent`. Bad signature is `403`. Never returns problem-details JSON to Twitch.

### 6. Pipeline actions
None. EventSub topics fan out to domain events that the pipeline subsystem consumes as triggers.

### 7. DI registration
Built in `Infrastructure/DependencyInjection.cs`. Facts that matter: `IEventSubTransport` = `WebSocketEventSubTransport`, registered unconditionally; `IEventSubConduitShardCoordinator` only when `EventSub:Conduits:Enabled`; `IEventSubInbox` = `DatabaseEventSubInbox`, Postgres only (SQLite dispatches in process); the four interfaces of §3.1 are one `TwitchEventSubHostedService` singleton; translators are auto-discovered; the translator registry throws at construction on a duplicate type.

**Reconnect gap backfill.** EventSub never redelivers after a disconnect. After a reconnect welcome for an owner (not the first welcome, not a `session_reconnect` handoff), the hosted service re-registers the owner's topics and calls `IEventSubGapBackfillService.BackfillGapAsync(tenant, gapStart, now)` per broadcaster. `gapStart` is the tenant's last-event watermark; no watermark means skip. It backfills only what Helix can list with a timestamp: channel point redemptions and follows. Each recovered event is published with a deterministic `EventId` (redemption id; user id + follow timestamp), oldest first, and skipped if already journaled (`GetExistingEventIdsAsync`). A read failure is reported per source. Everything else lost in a gap (chat, subs, cheers, raids) stays lost, which is why §10 exists.

### 9. Decisions
1. `EventId` is a UUIDv5 of the Twitch `message-id` (namespace `eventsub`), so the journal `Unique(EventId)` and `IdempotencyKey(Scope="eventsub")` agree and replays are exact.
2. `channel.chat.message` is journaled (`Source="eventsub"`) for replay and projection parity.

#### 9.1 Chat read/send boundary
Chat read is EventSub `channel.chat.message` on both profiles (no per-channel chat socket). Kick and YouTube ingest through their own paths; X Live ingest is not built. Chat send is not this subsystem: it is the `IChatProvider` seam behind `ChatPlatformRouter` (`HelixChatProvider`, `KickChatPlatform`, `YouTubeChatPlatform`; scaling-qos.md §6).

### 10. Zero-downtime handover — conduit WebSocket shards (decided 2026-09-29)

**Problem.** A WebSocket subscription dies with its session, so a blue/green deploy lost every event in a 2-5 s window.

**Verified Twitch facts** (live docs, 2026-09-29; [handling-conduit-events](https://dev.twitch.tv/docs/eventsub/handling-conduit-events/), [API ref](https://dev.twitch.tv/docs/api/reference/#create-conduits)):
- (a) A notification to a disabled shard is resent to another shard; if that is also disabled, it is dropped.
- (b) A session must be assigned to a shard within 10 seconds of the Welcome message.
- (c) Routing is by channel-id hash. Max 5 conduits per client, 20,000 shards per conduit.
- (d) Update Conduit Shards returns per-shard `errors`; reassignment is not promised atomic.
- (e) Conduit subscriptions need an app access token. Chat topics need `user:read:chat` + `user:bot` from the chatter and `channel:bot` from the broadcaster or moderator status.
- (f) App `max_total_cost` 10,000. A conduit with no reactivated shard for 72 h is deleted.

**Rejected.** A standby that parks an unassigned session (fact b closes it after 10 s). More than two shards (two disabled shards drop events, fact a).

**Design: one conduit, two WebSocket shards, one shard per running instance.**
1. Conduit mode is opt-in: `EventSub:Conduits:Enabled` (default off; compose `EVENTSUB_CONDUITS_ENABLED`). The first conduit deploy (2026-09-29) left the bot deaf for 18 minutes. The dev box runs it on since 2026-09-30 (CLAUDE.md Known Issues); remaining work is S-CONDUIT-LIVE. Needs a mintable app token (client id + secret); a secret-less self-host fails `no_token` and stays on per-owner sessions.
2. Provisioning: ONE conduit, `shard_count = 2`, persisted in `EventSubConduits`. A persisted id is reused when Twitch still has it; otherwise create and repoint. An unpersisted conduit is never adopted (another deployment on the same client id owns it).
3. Every running instance (standby too) holds one shard: on welcome it PATCHes the first non-`enabled` shard onto its session id within 10 s, then re-reads to confirm (a losing claimer re-dials).
4. Subscriptions live on the conduit (app token, created only by the lease holder) and outlive sessions. The successor's startup reconcile adopts rows whose `ConduitId` matches.
5. Invariant: at most one shard disabled at any time. Receiving is not processing (§10.1).
6. Stop: if `HasWaitingSuccessorAsync`, poll Get Conduit Shards (at most 10 s) until another shard is `enabled`, then close sockets and release the lease. No successor: close at once.
7. Duplicates: one notification goes to one shard; `Unique(EventId)` makes any repeat a no-op.
8. Topics refused on the conduit (403: missing `channel:bot`/moderator, or no `user:bot`) fall back to the per-owner session for that topic; the missing grant surfaces through the reauth event, never a forced logout.
9. Crash: during overlap the other shard holds; in steady state both shards are disabled until restart and Twitch drops that window (minimum possible; gap backfill repairs what Helix can list).
10. Migration from per-owner sessions: a standby creates no conduit subscriptions; on taking the lease it deletes each old WebSocket subscription with that owner's token and recreates it on the conduit. The first deploy keeps the old gap once.
11. Readiness: only a standby (lost the chat-ingest lease to a live holder) fails `/health/ready` (`eventsub-handover`) until its shard is bound. A lone instance reports ready at once. It is a latch with a 60 s bound (the deploy polls up to 300 s).
12. One gate for every subscription mutation: all go through `TwitchEventSubHostedService`, which refuses them unless this instance is the decided lease holder. The gate stays closed until `StartAsync` has decided (on 2026-09-29 a token-refresh recovery on the incoming colour deleted 28 live subscriptions). A dashboard change that lands on the standby answers `SERVICE_UNAVAILABLE`.
13. Reconcile lists the app's conduit subscriptions per channel (`GET /eventsub/subscriptions?user_id=` on the app token). A row Twitch no longer lists is re-created; one on a replaced conduit is deleted and re-created. If listing fails, reconcile degrades to the user-token set.

#### 10.1 One processor at a time — the shared inbox
**Problem.** During overlap Twitch delivers half the channels to the standby's shard, but state (song-request `FairQueue`, cooldowns, timer counters, lurk state, `ChannelRegistry` caches, music hand-over) is single-writer per instance.

**Decision.** The receiver is not the processor. Every shard receiver writes the raw notification to `EventSubInboxMessages` (`MessageId` unique, drained in `ReceivedAt, Id` order). Only the chat-ingest lease holder drains it, dispatches through `INotificationDispatcher` and deletes each row. `Unique(EventId)` stays the second guard.
- Postgres only (the database two instances share, which also holds the lease and the journal). Rejected: Redis Streams (Redis is selected separately; splits the truth from the lease); a local standby buffer (stalls half the channels for the overlap, loses ordering, loses the buffer on standby death).
- Latency: the active instance's own notifications wake its drain at once; the standby's are picked up within 250 ms.

**Takeover order:** (1) old stops draining, finishes the notification in hand; (2) old waits for the successor shard to be enabled, closes sockets (late arrivals still go to the inbox); (3) old releases the lease; (4) new takes the lease (standby poll, at most 2 s) and drains from the oldest row. Nothing is lost between steps 1 and 4.

## twitch-helix

**Status:** as-built reference (checked 2026-09-30). The 26 façade sub-clients, operator methods, conduits sub-client, scope bookkeeping and diagnostics routes are in the tree. Unbuilt parts are marked **unbuilt**.
**Area:** Helix client (`IHttpClientFactory` + resilience), per-token adaptive rate limiting, scope pre-checks, typed error mapping.
**Out of scope:** EventSub transport, OAuth token issuance (`ITwitchAuthService`, `IntegrationTokens`), pipeline action wiring. The legacy `ITwitchApiService` is retired entirely, no shim; the surface is `ITwitchHelixClient` (`Contracts/Twitch/ITwitchHelixClient.cs`) plus the granular sub-clients.

### 1. Entities
The sub-clients are pure Helix I/O and own no table. They read `Channels`, `IntegrationConnections` (granted `Scopes`, `Status`) and, via the auth service, `IntegrationTokens`. `ChannelMissingScope` rows (`BroadcasterId`, `Scope`, `Feature`, `DetectedAt`, `ChatNotifiedAt`) are written by `MissingScopeRecordingHandler`, not by a sub-client (feeds the dashboard banner and the one-time chat notice).
- `TwitchSubscribers` (F.2) and `TwitchFollowers` (F.3) mirror tables are **not built**; lists and counts are served live from `GET /subscriptions` and `GET /channels/followers`.
- Rate-limit buckets are in memory and per token (`TwitchRateLimiter`, single node). **Unbuilt design:** on SaaS, `ITwitchRateLimiter` delegates to the distributed `IRateLimiter` (`scaling-qos.md` §4.2): a global `helix:app` bucket (720/60 s) plus a per-channel `helix:ch:{id}` sub-budget.
- No `IdempotencyKey` guard on Helix mutations; a retry of a ban, timeout or shoutout follows Twitch semantics.

### 2. Domain events
Built in `Domain/Twitch/Events/`: `TwitchHelixReauthRequiredEvent` (Reason `unauthorized` | `missing_scope` | `token_revoked`, plus `no_token`; consumed by `MissingScopeRecordingHandler`), `TwitchHelixRateLimitedEvent` (hashed bucket key, `WasHardLimited`), `TwitchHelixCircuitOpenedEvent`. App/bot-token events use `BroadcasterId = Guid.Empty`. Subscriber and follower add/remove events belong to EventSub.

### 3. Service interface(s)
Every method returns `Task<Result<T>>` or `Task<Result>`. `ErrorCode` is one of the closed `TwitchErrorCodes` set: `no_token`, `missing_scope`, `unauthorized`, `rate_limited`, `not_found`, `conflict`, `twitch_error`, `transport`.

#### 3.1-3.4b Sub-client catalogue (pointer)
Signatures and scopes live in code; do not restate them here.
- Façade `ITwitchHelixClient` and the 26 `ITwitch*Api` sub-clients: `server/src/NomNomzBot.Application/Contracts/Twitch/`. `ITwitchEventSubConduitsApi` is the 27th and is not on the façade.
- Scopes: `[RequiresTwitchScope(TwitchScopes.X)]` on each method (`Contracts/Twitch/RequiresTwitchScopeAttribute.cs`). See §3.6.
- Sub-clients write nothing locally and emit nothing; consumers own the local mirror.
- `GetStreamAsync`: an empty `data[]` returns failure `not_found`, which callers read as "offline". `StreamStatusPollingService.ApplyStreamState` maps it onto `Channels.IsLive`.
- `GetSubscriberCountAsync` pre-checks the scope and returns `missing_scope` instead of a silent 0.
- Plain "Send Chat Message" is not on `ITwitchChatApi`. `HelixChatProvider` owns it and posts `/chat/messages` through `ITwitchHelixTransport` on the bot token.
- A chat-triggered manual shoutout inside Twitch's 60-minute per-target window posts its announcement and bot-voice TTS at once, without calling `SendShoutoutAsync`. A two-minute local cooldown stops repeats. The two-minute global native window holds a full shoutout in the durable queue.
- Reward ownership: only the app that created a reward can read (manageable-filtered), update or delete it or its redemptions.
- `TwitchHelixAuth` has five modes: `App`, `User`, `Operator`, `BotApp`, `UserStrict` (the broadcaster's own token, no bot fallback).
- Operator family: `ITwitchModerationApi` has 14 `*AsOperatorAsync` methods, plus `ITwitchChatAssetsApi.GetUserEmotesAsOperatorAsync`. They take `operatorUserId` and a raw `broadcasterTwitchId` and send the operator's own token. Twitch enforces the moderator relationship.
- `ModerationActions` rows are written by the moderation subsystem from the EventSub event, not by the sub-client.
- `GetChattersAsync` needs the progressive scope `moderator:read:chatters`.
- `ITwitchEventSubConduitsApi` rides the platform app token (`BotApp`), so it fails `no_token` on a self-host without an app secret. `DeleteConduitAsync` is idempotent.
- `GetICalendarAsync` returns raw RFC 5545 text. `GetBitsLeaderboardAsync` exposes only `data[]`; `date_range` and `total` are a transport gap (open). Guest Star is BETA; its mutations send the one resolved Twitch id for both `broadcaster_id` and `moderator_id`. `broadcaster-liveops.md` §8.2 maps endpoints to progressive scopes.
- DTO records are hand-written in `Application/Contracts/Twitch/Dtos/Twitch{Category}Dtos.cs` (no codegen, no separate wire layer; `snake_case` via the transport naming policy; raw Twitch ids are `string`, the tenant is a `Guid` method argument, timestamps are `DateTimeOffset`). `TwitchPage<T>` and `TwitchPageRequest` live in `TwitchPage.cs`.

#### 3.5 Supporting interfaces (Infrastructure-internal)
Built, in `Contracts/Twitch/`: `ITwitchTokenResolver` (bot, app, broadcaster with `allowBotFallback`, operator user token, `RefreshAsync`, `HasScopeAsync`), `ITwitchRateLimiter` (`AcquireAsync`, `Observe`), `ITwitchAppTokenProvider`, `TwitchAccessContext`. Behavior that matters:
- On 401 the transport calls `RefreshAsync` exactly once, then retries.
- `HasScopeAsync` reads `IntegrationConnections.Scopes`; a missing scope short-circuits the call with `missing_scope` and publishes `TwitchHelixReauthRequiredEvent`.
- `TwitchRateLimiter` is the one implementation: per-token buckets, `Ratelimit-*` headers, a 429 blocks the bucket until reset, and a `UserInteractive` call is served before a queued `Background` poll. `TwitchRateLimitHandler` calls `Observe` and publishes `TwitchHelixRateLimitedEvent`; `AddTwitchResilienceHandler` (retry + breaker + timeout) publishes `TwitchHelixCircuitOpenedEvent`.
- **Unbuilt design:** SaaS `DistributedTwitchRateLimiter` over `IRateLimiter` (see §1). `DistributedTwitchRateLimiter` and a deployment-mode branch for the limiter do not exist.

#### 3.6 Scope bookkeeping (as-built)
1. Declaration: `[RequiresTwitchScope(TwitchScopes.X)]` on sub-client methods; scope strings are `TwitchScopes` constants, never literals. `Infrastructure/Identity/TwitchScopeRegistry` reflects them once into `AllDeclaredScopes` plus a hand-kept `ResidualEventSubScopes` set. `AuthService.RequiredScopes` unions with it.
2. Feature gating: `FeatureScopeMap` maps a feature key to its progressive scopes; `IScopeGrantService` (`RequiredScopesFor`, `EnsureFeatureScopesAsync`, `ReconcileGrantedScopesAsync`) turns "feature enabled" into an incremental authorize URL.
3. Runtime detection: `TwitchTokenResolver.HasScopeAsync` publishes the reauth event; `MissingScopeRecordingHandler` records a `ChannelMissingScope` row (idempotent per channel and scope); `IScopeNotificationService` posts one debounced chat notice; `TwitchGrantGapSource` shows an action-required item.
4. Surfacing: the diagnostics routes in §5.

### 4. DTOs / contracts
Built: `Application/Contracts/Twitch/Dtos/`. Ban and timeout take inline parameters, no request record (`BanUserRequest` in `Application.Moderation.Dtos` is unrelated). `email` is deliberately not modeled on `TwitchUser` (needs `user:read:email`).

### 5. Controller endpoints
Calls are consumed by existing controllers (`DashboardController`, `CommunityController`, `StreamController`, `ModerationController`, `RewardsController`), which translate `Result.Failure(ErrorCode)` to problem details (`missing_scope` 403, `no_token` 409, `rate_limited` 429, `not_found` 404). The one own controller is `TwitchDiagnosticsController` (built), management plane, Gate-1 `[Authorize]` + tenant from the JWT (no `channelId` in the route), Gate-2 `[RequireAction("twitch:diagnostics:read")]` (seeded in `ActionDefinitionSeeder` as `M("twitch:diagnostics:read", Mod)`, floor Moderator, tier `low`, permit-grantable; without the row every call 403s).

| Route (under `api/v1/twitch/diagnostics`) | Verb | Response |
|---|---|---|
| `scopes` | GET | `TwitchScopeDiagnosticsDto` (connection status, granted scopes, per-feature requirement rows with `IsProgressive`/`GatedByFeature`) |
| `missing-scopes` | GET | `MissingScopesDto` (proactive `FeatureScopeMap` diff union reactive `ChannelMissingScope` rows); 404 with no Twitch connection |
| `regrant` | POST | `ScopeRegrantStartDto` (secret-free Device Code Flow requesting granted union missing; client polls `POST /auth/twitch/device/poll`); 404 with no connection, 409 when nothing is missing |

Progressive scopes are requested on feature-enable, not at login; the matrix shows a missing one as "feature-gated", not an error. The diagnostics matrix and the runtime pre-check read the same `IntegrationConnection.Scopes`.

### 6. Pipeline actions
None new. `BanAction`, `TimeoutAction`, `DeleteMessageAction`, `ShoutoutAction` point straight at `ITwitchModerationApi` and `ITwitchChatApi.SendShoutoutAsync`. Chat send and reply stay on `HelixChatProvider`.

### 7. DI registration
Built in `Infrastructure/DependencyInjection.cs` (Twitch block). Pipeline of the `twitch-helix` HttpClient: resilience (outermost), then `TwitchRateLimitHandler`, then `TwitchAuthHeaderHandler`. Lifetimes: `ITwitchRateLimiter`, `ITwitchAppTokenProvider`, `TwitchScopeRegistry` singleton; resolver, transport, the 26 sub-clients, `ITwitchEventSubConduitsApi` and `ITwitchHelixClient` scoped. No `ITwitchApiService` shim, and the rate limiter binds the in-process `TwitchRateLimiter` in every profile.

### 8. Dependencies
In-box `HttpClient` + `IHttpClientFactory`; `Microsoft.Extensions.Http.Resilience` (Polly) for retry, breaker and timeout (no hand-rolled breaker); `System.Threading.RateLimiter`; Newtonsoft.Json for app-side `[VC:JSON]` columns (Helix records use the transport's `snake_case` policy); `ILogger` with `[LoggerMessage]` and token/PII scrubbed. The "hand-rolled core" decision means no third-party Twitch library (twitch-rebuild "Twitch integration").

### 9. Decisions
1. Required scopes live in `TwitchScopes` constants plus `[RequiresTwitchScope]`, reflected into `TwitchScopeRegistry` and `FeatureScopeMap`; each entry carries a progressive flag (`Application/Contracts/Twitch/TwitchScopes.cs`).
2. Public methods take `Guid broadcasterId` and resolve `TwitchChannelId` through `Channels` (cached via `ICacheService`). `GetUsersByIdsAsync`, `GetUsersByLoginsAsync`, `SearchCategoriesAsync` and `GetModeratedChannelsAsync` take raw Twitch ids, because their subject may not be a local tenant.

### 10. Test doubles & fixtures
Decision: no test hits live Twitch; CI is hermetic. Doubles live under `server/tests/NomNomzBot.Infrastructure.Tests/` only.
- Sub-client tests use `CapturingHelixTransport`, `StubIdentityResolver`, `StubScopeTokenResolver` (`Platform/Transport/Helix/SubClients/Fakes/SubClientFakes.cs`); consumers use `SpyChatProvider`/`RecordingChatProvider`; `CapturingEventBus` and `FakeTwitchTokenResolver` are in `Platform/Transport/Helix/`; `FakeTwitchConduits` in `Platform/Eventing/`.
- Wire-level tests (401 refresh-and-retry, 429, 5xx, `Ratelimit-*` adaptation) use `RecordingHelixHandler` with inline JSON bodies; no fixture folder, no live credential.
- Event-driven behavior drives the real `INotificationDispatcher` with a built `EventSubNotification` (`NotificationDispatcherTests`, translator tests, `WebSocketEventSubTransportTests`, `TwitchEventSubConduitHandoverTests`, `EventSubConduitShardCoordinatorTests`).
## platform-conventions

**Subsystem:** cross-cutting platform conventions: API envelopes and versioning, the rate-limit adapter, health checks, the four SignalR hubs and their auth, the deployment-profile detector and adapter registry, and `TenantResolutionMiddleware` + tenant isolation.

**Status:** built except where marked NOT BUILT: RFC 9457 problem details, MessagePack and the SignalR Redis backplane, `AddDeploymentAdapters`, the RLS interceptor, `IAppSettingsService`, the SaaS adapters, and the platform profile and settings routes.

### 0. Persistence / data-access conventions (cross-cutting default)
Every subsystem inherits these.
- Repository + `IUnitOfWork` over `AppDbContext`; never inject a raw `DbContext` in a service or controller.
- Any operation with more than one write, or needing atomicity, runs in one unit of work: stage all writes, then exactly one `CompleteAsync()`. Any failed step discards the whole unit and returns `Result.Failure(...)`.
- Domain events raised by the operation dispatch against committed state (after `CompleteAsync`).
- Pure reads and trivial single writes use the same seam.
- Log-first flow: the command-store ingest append and the apply-then-projection step are each their own all-or-nothing unit, so the store and its projections never diverge.

### 1. Entities
Defined in the locked schema (`2026-06-16-database-schema.md`); code is in `Domain/Platform/Entities/`: `DeploymentProfile` (P.12, single row), `FeatureFlag` and `FeatureFlagOverride` (P.13), `AppSetting` (P.11; **not built** as a service, supersedes the int-keyed `Configuration` used by `SystemController`), `TenantSequence` (Q.3), `IamAuditLog` (O.9). `ITenantScoped.BroadcasterId` is `Guid` and drives the query filter. Twitch-id columns are indexed attributes, never FKs.

### 2. Domain events
`DomainEventBase` is the one canonical base (`Domain/Platform/DomainEventBase.cs`): abstract class with `EventId` (UUIDv7), `OccurredAt`, `BroadcasterId` (`Guid`; `Guid.Empty` = platform-level). Concrete events are `sealed class` with `required`/`init` payload members and never redeclare the base members. `OccurredAt`'s initializer is the one tolerated default clock read. Platform events live in `Domain/Platform/Events/`.
- Built: `DeploymentProfileResolvedEvent`; `FeatureFlagChangedEvent` (only `FlagKey`; `Guid.Empty` = global change).
- **Not built:** `AppSettingChangedEvent`, `TenantAccessEvaluatedEvent` (no `IAppSettingsService`; tenant-access decisions are not raised as events).

### 3. Service interfaces
Adapter contracts (`IDeploymentProfileService`, `IRateLimiterPartitionStore`, `IRunOnceGuard`) are in `Application/Common/Interfaces/`, implementations in `Infrastructure/Platform/Deployment/`. Feature-flag code is in `Application/Abstractions/Platform/` and `Infrastructure/Platform/`.
- **3.1 `ICurrentTenantService`** (`Application/Abstractions/Auth/`): `Guid? BroadcasterId`, `HasTenant`, `SetTenant(Guid)`, `Clear()`. Built.
- **3.2 `IChannelAccessService`**: `CanResolveTenantAsync` is Gate 1 (entry only: unknown, soft-deleted or non-Active channels refuse, so a suspended tenant's channel API goes dark; no audit row, no event). `ResolveOwnChannelAsync` returns `Guid.Empty` for a user who owns no channel. Built.
- **3.3 `IDeploymentProfileService`**: `Current` throws before boot detection finishes; `DetectAndPersistAsync` is the only writer of `DeploymentProfile`, honors `App__DeploymentMode`, emits `DeploymentProfileResolvedEvent`, and probes CPU cores and memory to size `Scaling:*` (`scaling-qos.md` §9) unless the operator set an override. Enums in `Domain/Enums/Deployment/`.
  - Decision: `DefaultGuidanceLevel` comes from a first-run "Simple vs Advanced" wizard choice (Simple = `Novice`, Advanced = `Expert`), never a silent default; a bypassed wizard falls back to `Novice`. It only seeds new users; the live value is `UserPreferences.GuidanceLevel` (R.2).
  - Decision: `EventSubTransportMode` is advisory profile data. `WebSocketEventSubTransport` is registered on every profile; conduit mode is opt-in (`EventSub:Conduits:Enabled`); no webhook transport is built. It is distinct from the wire enum `EventSubTransportKind` (twitch-eventsub §2).
- **3.4 `IFeatureFlagService`** (built; read side) and `IFeatureFlagAdminService` (write side): evaluation order is tenant override (unexpired), then global toggle and rollout hash, then tier floor, then deployment-mode gate. Cached via `ICacheService` (`ff:{key}:{broadcasterId}`, 60 s), invalidated by `FeatureFlagChangedEvent`. Unknown flag or channel is refused. `PreviewGlobalToggleAsync` counts the channels a global flip would reach.
- **3.5 `IAppSettingsService`: NOT BUILT.** Design: typed get/set over `AppSetting`, global and per tenant; secrets encrypted into `SecureValueCipher` through the token-vault adapter, never into `Value`; emits `AppSettingChangedEvent`; `GetSecretAsync` decrypts.
- **3.6 `ITenantSequenceAllocator`**: owned by `event-store.md` §3.7 (also consumed by `economy.md` §7). It mutates the `TenantSequences` row inside the consuming write's transaction.
- **3.7 `IRateLimiterPartitionStore`**: Redis adapter (atomic `INCR`+`EXPIRE`) or in-memory per-instance. As built it backs service-level throttles (Automation API command and pairing, marketplace). The ASP.NET `RateLimiter` tiers sit on the in-box partitioned limiters and do not read it, so on a multi-node deploy they are per instance (open).
- **3.8 `IRunOnceGuard`**: `TryAcquireAsync(name, ttl)` returns a lease or `null`. Selected by database provider, not deployment mode: `PostgresRunOnceGuard` (advisory lock) on any Postgres profile, `NoOpRunOnceGuard` on SQLite. Hard prerequisite for any multi-instance deployment.
- **3.9 `IScriptExecutor`**: owned by `custom-code.md` §3.1. `JintScriptExecutor` is registered (Scoped) on every profile; `WasmtimeScriptExecutor` is **not built**, so `CodeExecutor = Wasmtime` does not switch the adapter. `CodeExecutorKind` (adapter choice) and `ScriptRuntimeKind` (self-report) are intentionally separate. Open: the executor was specced Singleton to reuse engines (`custom-code.md` §7, `code-execution-sandbox.md` §11.1); it is Scoped as built.
- **3.10 `ICacheService` / `IEventBus`**: signatures unchanged. `ICacheService` is `DistributedCacheService` (Redis plus a connection string) or `MemoryCacheService`; no `HybridCache` L1+L2 tier. `IEventBus` is the in-process `EventBus` wrapped in `JournalingEventBusDecorator` on every profile; `RedisEventBus` is **not built**.
- **3.11 Time:** one clock, the in-box `TimeProvider` (`TimeProvider.System` singleton). Direct `DateTime(Offset).UtcNow` or `.Now` is banned outside the composition root. Scheduling and expiry logic computes against the injected clock; tests use `FakeTimeProvider`.

### 4. DTOs / contracts
Feature-flag DTOs are built in `Application/Abstractions/Platform/FeatureFlagDtos.cs`. `FeatureFlagStateDto`, `AppSetting*` and `HealthReportDto` are not built as named types (`/health` writes an anonymous object of that shape). Envelopes are `StatusResponseDto<T>` / `PaginatedResponse<T>`.

### 5. Controller endpoints
There is no `PlatformController`. Built: `FeatureFlagAdminController` (`api/v1/admin/feature-flags`: GET list, PUT flag, GET and PUT/DELETE overrides at `{flagKey}/overrides/{broadcasterId}`, GET `{flagKey}/blast-radius`), `[PlatformPlane]`, policy `featureflag:write`. Health maps in `Program.cs`: `/health`, `/health/live`, `/health/ready` (fails the moment graceful shutdown starts), `/health/version`. **Not built:** `GET /platform/profile`, `/platform/settings` GET and PUT. Per-channel toggles are `FeaturesController` (Gate-2 `feature:read`/`feature:write`).

**Wire id format.** Owned ids are UUIDv7 `Guid`s stored natively and sent as 26-char ULID strings. The one codec is `OwnedIdCodec` (`Domain/Platform/OwnedIdCodec.cs`); REST and SignalR JSON use `UlidGuidJsonConverter`; `{x:guid}` route constraints are swapped for `UlidOrGuidRouteConstraint`. A bare `Guid.TryParse` on such an id fails silently on a ULID: always use `OwnedIdCodec`.

**Role gate.** Gate 1 = `[Authorize]` + tenant resolution (entry is not permission). Gate 2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the floor (403 `FORBIDDEN`); every tenant-scoped action carries a Gate-2 key or a documented exemption. Plane-C routes use `IPlatformIamService.AuthorizePlatformAsync`; the policy name is the permission key. A broadcaster may raise a floor via `ChannelActionOverride`, never below the seeded `FloorLevel`.

**Rate limiting is tiered by task type (PRODUCT-ALIGNMENT D11).** `BaseController` defaults to `write-cheap`; `RateLimitReadTierConvention` moves GET/HEAD to `read`; a controller with its own `[EnableRateLimiting]` keeps it. Names are the `RateLimitPolicyNames` constants; limits and partition keys live in `Api/RateLimiting/*RateLimitPolicy`. Every 429 carries `Retry-After`.

### 6. Pipeline actions
None.

### 7. DI registration
Built inline in `AddInfrastructure(...)` (`Infrastructure/DependencyInjection.cs`); `AddDeploymentAdapters` does not exist. Adapter status by profile:

| Adapter | Status as built |
|---|---|
| `AppDbContext` provider | Npgsql and SQLite built (two migration assemblies); RLS interceptor `TenantRlsConnectionInterceptor` NOT BUILT, so Postgres isolation is the app-level named query filter |
| `ICacheService`, `IEventBus`, `IScriptExecutor` | partial, see 3.9 and 3.10 |
| token vault | `IKeyVault` = `OsSecureStoreKeyVault` (`local_aes`) on every profile; KMS envelope NOT BUILT |
| EventSub transport | WebSocket on every profile; conduit opt-in; webhook NOT BUILT |
| `IRateLimiterPartitionStore`, `IRunOnceGuard` | built |

**Host wiring (`Program.cs`):**
- Exception handling: RFC 9457 `AddProblemDetails()` + `IExceptionHandler` is NOT BUILT. `GlobalExceptionMiddleware` returns the `{ status, message }` envelope with a `traceId`.
- `AddApiVersioning(...).AddMvc()` built; `.AddApiExplorer(...)` not (OpenAPI is `AddOpenApi` + Scalar, in Development or `Api:ExposeDocs=true`).
- Health: `AddNpgSql` only on Postgres, else `AddDbContextCheck<AppDbContext>`; Redis check only on the Redis profile; also `pending-migrations`, `eventsub` (informational), the handover-readiness check, and `shutdown` (blue/green drain).
- SignalR uses the JSON protocol with `UlidGuidJsonConverter`; MessagePack and the Redis backplane are NOT BUILT, so hub fan-out is per instance. Hubs map with `AllowStatefulReconnects = true`.
- Middleware order: `UseForwardedHeaders`, `GlobalExceptionMiddleware`, `RequestLoggingMiddleware`, security headers, OpenAPI/Scalar, `UseHttpsRedirection` (non-Production), compression, static files, CORS, `UseRateLimiter`, `UseAuthentication`, `TenantResolutionMiddleware`, `UseAuthorization`, controllers, hubs, health, SPA fallback. Decision: tenant resolution sits between authentication and authorization, because Gate-2 policies read the resolved tenant; after `UseAuthorization` every channel-scoped check was tenant-less (unconditional 403).

**Hubs:** `DashboardHub` `/hubs/dashboard` (user JWT via `?access_token=`; `JoinChannel` validates through `CanResolveTenantAsync`); `OverlayHub` `/hubs/overlay` (per-channel `OverlayToken` via `?token=`, checked once at connect; group `widget-{broadcasterId}-{widgetId}`); `OBSRelayHub` `/hubs/obs` (resolves the caller's own channel via `ResolveOwnChannelAsync`); `AdminHub` `/hubs/admin` (Plane C policy `iam:manage`). `access_token` and overlay `token` are stripped from logs.

**Lanes (DashboardHub).** `user-{userId}` (private), `channel-{broadcasterId}` (channel-wide, non-sensitive), `channel-{broadcasterId}:mods` (only when effective `ManagementRole >= Moderator`; moderation queue, reports, AutoMod held messages, anything with viewer PII). Every realtime event declares an `Audience` (`Public` | `Channel` | `Mods` | `User`) via `IRealtimeEnvelope`; the hub broadcaster (`Api/Hubs/Broadcasters`) emits to exactly that lane, never `Clients.All`, and fails closed when none is declared. PII events must be `Mods` or `User`.

### 8. Dependencies
In-box ASP.NET (controllers, CORS, RateLimiting, HealthChecks), `Asp.Versioning.Mvc`, `Microsoft.AspNetCore.OpenApi` + Scalar, SignalR (JSON), EF Core 10 (named query filters; Npgsql / SQLite; `SQLitePCLRaw.bundle_e_sqlite3` 3.0.3 or newer), `StackExchange.Redis`, Newtonsoft.Json for `[VC:JSON]` converters (System.Text.Json stays the wire serializer), `TimeProvider`, OpenTelemetry (`ILogger` + `[LoggerMessage]` + OTLP; no PII or token logging), Jint. Specced but not referenced: `Microsoft.Extensions.Caching.Hybrid`, SignalR MessagePack and StackExchangeRedis, `DistributedLock.Postgres`, Wasmtime. Exact versions are in the csproj files.

### 9. Decisions
- Fixed live defects: the IDOR in `TenantResolutionMiddleware` (resolves the caller's channel, not the user id), the no-op tenant filter, the `string` to `Guid` `BroadcasterId` widen, the hard-wired Postgres/Redis adapters, the unchecked `DashboardHub.JoinChannel`.
- Lite logging is console-only; SaaS exports OTLP. No Serilog.
- DataProtection keys persist in the database (EF Core key ring, `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.7 or newer) so all instances share one ring.
- Tenant isolation: RLS plus named query filter on Postgres, app filter only on SQLite (`RlsEnabled` true only on Postgres; RLS itself not built, see §7).
- Secrets route through the token-vault adapter chosen by `TokenVaultKind`; plaintext never lands in `AppSetting.Value`.
- The deployment profile is detected once at boot and is immutable for the process lifetime.
- **SQLite Guid trap.** `Microsoft.Data.Sqlite` stores a `Guid` as UPPERCASE text and SQLite text comparison is case-sensitive, so non-canonical rows vanished from queries and the tenant filter. Fix: `NOCASE` collation on every Guid column, only when `Database.IsSqlite()` (`ProviderCompatibilityExtensions`, migration `AddGuidNocaseCollationSqlite`). Raw SQL that needs case-sensitive Guid comparison must write `COLLATE BINARY`.
- Dependency: the HS256 to RS256/ES256 signing migration gates federation across instances, not this subsystem.
## platform-identity

**Sources:** `identity-auth.md`, `2026-06-16-database-schema.md` (Domain A), `roles-permissions.md`, `PRODUCT-ALIGNMENT.md` D1-D3. `federation-oidc.md` is a different concern (operator SSO).

**Goal.** Login is platform-agnostic: a provider is a registered descriptor and any platform can be the first login (D2). Twitch, Kick, YouTube and X are shipped login providers. `User.TwitchUserId` and `Channel.TwitchChannelId` stay as maintained projections for Helix hot paths.

### 0. Model
- A User has 1..n `UserIdentity` rows, at most one per provider; `(Provider, ProviderUserId)` is unique system-wide; exactly one is primary.
- A Channel is the streamer's one channel and the tenant; each platform presence is a `PlatformConnection` under it (D1). Config fans out to every connected platform.
- Tokens never live on the identity; the vault (`IntegrationConnection` + `IntegrationToken`) stays the single token store.

### 1. Entities
Built: `UserIdentity` (A.6, global, unique `(Provider, ProviderUserId)` and `(UserId, Provider)`), `PlatformConnection` (A.7, unique `(Provider, ExternalChannelId)`), nullable `Users.TwitchUserId` and `Channels.TwitchChannelId`. Fields live in `Domain/Identity/Entities/`.
Open (target, not built):
- `PlatformConnection`: unique `(ChannelId, Provider)` (as built a plain index on `ChannelId`), `ConnectionId` FK and `ConnectedAt` columns.
- `Channel` still carries `Provider` and `ExternalChannelId` (S019-remaining). **Open owner question:** does `Channel.Provider` stay as a projection of the primary connection, or is it removed?
- Invariant not enforced yet: `OwnerUserId` holds a `UserIdentity` for every `PlatformConnection.Provider`.
- `EventJournal.ActorTwitchUserId` to `ActorExternalUserId` + `ActorProvider`: not checked whether built.
As built, attaching a second platform to an existing channel is S019-remaining; the Twitch login provisioner stamps one primary row for a new channel (S019b).

### 2. Domain events
`UserIdentityLinkedEvent`, `UserIdentityUnlinkedEvent`, `PrimaryIdentityChangedEvent` (built). `ViewerRowAbsorbedEvent` is defined but nothing publishes it. User-level events use `BroadcasterId = Guid.Empty`.

### 3. Service interfaces
**3.1 `IUserIdentityService`** (`Application/Abstractions/Identity/`, built): `ListAsync`, `ResolveUserAsync(provider, providerUserId, getOrCreate)` (the one lookup every ingest path uses; unseen with `getOrCreate=false` gives `IDENTITY_NOT_FOUND`), `LinkAsync` (idempotent; other user's identity gives `IDENTITY_ALREADY_LINKED`, a second account of the same provider gives `PROVIDER_ALREADY_LINKED`), `UnlinkAsync` by identity id (refuses `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_NOT_FOUND`), `SetPrimaryAsync`, `MergeIdentitiesAsync` (moves identity rows only). `ExternalIdentityProof(Provider, ProviderUserId, Username, DisplayName?, AvatarUrl?, ConnectionId?)` is produced only by the OAuth handlers.
Open (target, not built):
- Unlink refusal `CHANNEL_DEPENDS_ON_IDENTITY` for the provider of a non-suspended owned channel; revoke the login connection's tokens via the vault; audit-log.
- `SetPrimaryAsync` also refreshes `User.Username`, display name and avatar.

**3.1a Viewer-row absorption — TARGET, not built (S024).** When `LinkAsync` finds the identity bound to a bare viewer row (owns no `Channel`, no `ChannelMembership`, not a platform principal, not a bot), absorb it in one `IUnitOfWork` transaction: each owning domain re-keys through an auto-discovered `IViewerMergeParticipant.MergeAsync(absorbed, into)` (idempotent; on a unique collision keep `into`'s row and fold counters additively where the domain defines addition), the husk is soft-deleted, `ViewerRowAbsorbedEvent` is published. `IViewerMergeParticipant` does not exist yet. Required participants: community standings, viewer restrictions (`moderation.md` J.12), currency accounts and ledger, per-viewer data store, quote authorship, analytics aggregates, TTS voice prefs, pronoun choice, permit grants, song-request history and trust, giveaway entries. A real account (owns a channel, has memberships, principal, bot) is never merged: `IDENTITY_IN_USE`; unlink first.

**3.2 `ILoginProviderRegistry`:** `LoginProviderDescriptor(Key, DisplayName, SupportedFlows, FeatureFlagKey, LoginScopes)`; `EnabledAsync` = registered AND (flag empty OR flag true) AND the provider's OAuth client id is configured (a missing client id hides the button; it is not a shipping flag). Seams: `ILoginIdentityProvider` (device flow: `GoogleYouTubeLoginProvider`; Twitch device login stays in `IAuthService.StartTwitchDeviceLoginAsync`) and `IAuthCodeLoginProvider` (auth-code + PKCE: `KickLoginProvider`, `TwitterLoginProvider`). Adding a provider = implement a seam, register it and its descriptor. **Delta to close:** `LoginProviderRegistry` still registers youtube, kick and twitter with `use_youtube_login` / `use_kick_login` / `use_twitter_login`; D2 says they ship `""` and the client-id check alone decides the button.

**3.3 `IAuthService`:** the OAuth proof resolves through `ResolveUserAsync(getOrCreate: true)`, then the existing session and JWT issuance runs unchanged. The JWT carries an `idp` claim.

### 4-5. DTOs and endpoints
`UserIdentityDto`, `LoginProviderDto`, `DeviceCodeStartDto` (existing). `AuthController` routes: `GET auth/providers` (anonymous); `POST auth/{provider}/device` and `auth/{provider}/device/poll` (the literal `auth/twitch/device[/poll]` routes are the `twitch` case; 404 `UNKNOWN_PROVIDER`, 403 `PROVIDER_DISABLED`); `GET auth/identities`; `POST auth/identities/{provider}/link` (twitch refused) and `.../link/poll`; `POST auth/identities/{identityId}/primary`; `DELETE auth/identities/{identityId}`; `GET auth/{provider}/authorize` and `auth/{provider}/callback` (anonymous; the state carries a `link` kind and `LinkUserId` for linking). Identity routes are platform-JWT self-scoped (no tenant, no Gate-2 key), rate-limited `auth`. HTTP map: `IDENTITY_NOT_FOUND` 404; `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_ALREADY_LINKED`, `PROVIDER_ALREADY_LINKED` 409.

### 6-8. Pipeline actions, DI, migration
No pipeline actions. DI: `UserIdentityService` (scoped), `LoginProviderRegistry` (singleton), the three providers. The migration is additive and in place (never regenerate Initial, never force logout; sessions and refresh tokens untouched). As built, `PlatformConnections` carries only the unique `(Provider, ExternalChannelId)`, uses `DisplayName`, and has no `ConnectionId` or `ConnectedAt`.

### 9. Decisions
1. Identity table over widening `User`; the Twitch projections stay nullable.
2. No full account merge. A real account's identity is refused (target `IDENTITY_IN_USE`; as built `IDENTITY_ALREADY_LINKED`). Supported path: unlink, then link. Bare-viewer absorption (§3.1a) covers the common case.
3. One identity per provider per user; two Twitch accounts means two NomNomzBot accounts.
4. One channel, many platforms (D1): no ChannelGroup, no sibling Channel rows. Per-viewer state keys on `Users.Id`.
5. Login providers are shipped descriptors, all on; `FeatureFlagKey` is only an operator kill-switch. The login screen reads `GET auth/providers`.
6. Tokens stay in the vault; `UserIdentity.ConnectionId` links to the user-level `IntegrationConnection` (`BroadcasterId = null`).
7. Every ingest path resolves actors through `ResolveUserAsync`; `EventJournal` keeps raw external id and provider.
8. Federation/OIDC is unrelated.

### 10. Provider OAuth surfaces (verified against live docs 2026-07-09)
| Provider | Flow | Authorize / device | Token | Identity | Login scopes |
|---|---|---|---|---|---|
| twitch | DeviceCode + AuthCode | `id.twitch.tv/oauth2/device` | `id.twitch.tv/oauth2/token` | Helix `GET /helix/users` | no email (`role-login-scopes.md`) |
| youtube (Google) | DeviceCode | `oauth2.googleapis.com/device/code` | `oauth2.googleapis.com/token` | `openidconnect.googleapis.com/v1/userinfo` | `openid email profile` |
| kick | AuthCode + PKCE S256 | `id.kick.com/oauth/authorize` | `id.kick.com/oauth/token` | `GET /public/v1/users` | `user:read` |
| twitter / x | AuthCode + PKCE S256 | `twitter.com/i/oauth2/authorize` | `api.x.com/2/oauth2/token` | `api.x.com/2/users/me` | `users.read tweet.read offline.access` |

Decisions (2026-07-09): (1) X is a sibling platform and a login provider (D3), enum key `twitter`, display "X"; one `Platform` key space serves `UserIdentity.Provider`, descriptor `Key` and `PlatformConnection.Provider`. X Live as a `PlatformConnection` is TARGET (S031; as built X is login-only and never owns a `Channel`). Posting tweets and clips is the announcement-targets slice S032. (2) Google device flow needs a TV/limited-input client type; YouTube login uses only `openid email profile`. (3) Kick and Twitter are auth-code + PKCE only and reuse the state-registry callback. Attaching a non-Twitch `PlatformConnection` rides `IChatPlatform`/`IPlatformApi` (S019-remaining, S031).
## supporter-events

**Goal.** One generic adapter system for third-party tips, memberships, merch and charity. Every provider is an `ISupporterSource` that normalizes its payload into one `SupporterEvent` with a `Kind`. One domain event fires `supporter.<kind>` triggers and the system Alert surface, and can reward the supporter through the economy. Adding a provider = an adapter (plus a verifier for webhook providers). Code: `Application/Supporters/`, `Infrastructure/Supporters/` (adapters, sockets, ingest, connection service, provisioners).

### 0. Decisions (binding)
- D1. `SupporterEvent.Kind` is `tip`, `membership`, `merch` or `charity`. One `SupporterEventReceived` raises `supporter.tip|membership|merch|charity` and `supporter.any`. The old `donation` trigger is `supporter.tip`.
- D2. 11 auto-discovered adapters: `streamelements`, `streamlabs`, `kofi`, `buymeacoffee`, `patreon`, `fourthwall`, `tipeee`, `treatstream`, `donordrive`, `pally`, `shopify`.
- D3. Four ingress modes (`ConnectionMode`):
  - `webhook`: Ko-fi, Buy Me a Coffee, Patreon, Fourthwall, Shopify, through the inbound webhook endpoint (`webhooks.md`). Each has its own adapter kind and verification: Ko-fi constant-time `verification_token` compare; Buy Me a Coffee hex HMAC-SHA256 `X-Signature-Sha256`; Patreon hex HMAC-MD5 `X-Patreon-Signature`; Fourthwall and Shopify base64 HMAC-SHA256. `SupporterWebhookBridge` hands the journaled payload to `ISupporterIngestService`. `SupporterWebhookAdapters` pairs each source with its adapter kind.
  - `socket`: StreamElements, Streamlabs, TipeeeStream, TreatStream, through `SupporterSocketHostedService` (`IRunOnceGuard`).
  - `ws`: Pally.gg, same hosted service.
  - `poll`: DonorDrive, `SupporterPollHostedService` (ETag, about 15 s).
  - OAuth providers (Patreon, Shopify, TreatStream) connect through the vault. `PatreonWebhookProvisioner` and `ShopifyWebhookProvisioner` register the provider-side webhook (idempotent).
- D4. Dedup on `(BroadcasterId, SourceKey, ProviderTransactionId)`. The id is the provider's id (Shopify `X-Shopify-Webhook-Id`) or a composite hash where none exists (TreatStream: sender+receiver+createdAt+message).
- D5. Optional economy reward per (source, kind), off by default. Alerts use the system Alert surface and branch on `Kind`.
- D6. Secrets are AEAD (`IFieldCipher` or the vault). Ingest passes `IRateLimiter`. Sources are disabled until configured.
- D7. Tables `SupporterConnection` (P.15) and `SupporterEvent` (P.16) replace the old donation tables. StreamLoots is not modeled (no sanctioned API); `loot` is not a `Kind` until a provider exists.

### 1. Entities and contracts
Both tables are tenant-scoped (`BroadcasterId`) with soft-delete. `SupporterConnection`: unique `(BroadcasterId, SourceKey)`, `AuthSecretCipher` (AEAD), optional `IntegrationConnectionId` and `InboundWebhookEndpointId`, `IsEnabled` default false. `SupporterEvent`: `Kind`, `AmountMinor`, `Currency`, `Tier`, `Quantity`, `ItemsJson`, `MessageText`, `IsRecurring`, `ProviderTransactionId`, `PayloadJson`; unique `(BroadcasterId, SourceKey, ProviderTransactionId)`. Fields live in the entity classes; the domain event `SupporterEventReceived` carries `SourceKey`, `Kind`, name, amount, tier and `SupporterEventId`. Interfaces: `ISupporterSource` (`SourceKey`, `Capabilities`, `NormalizeAsync`), `ISupporterIngestService.IngestAsync`, `ISupporterConnectionService`, `ISupporterProviderProvisioner` (all in `Application/Supporters/Services/`).

### 2. Triggers, alerts, economy
Triggers `supporter.*` with vars `{{supporter.name|kind|amount|currency|tier|quantity|message}}`. No new pipeline actions. `SupporterTriggerSource` consumes the event.
Platform-native money is not a supporter source and has no own trigger. It maps to the same `channel.subscribe`-class domain events with a `Provider` discriminator (`{{event.provider}}`): Kick `subscription.new|renewal` to `NewSubscriptionEvent|ResubscriptionEvent`; Kick `subscription.gifts` to `GiftSubscriptionEvent`; Kick `kicks.gifted` to `CheerEvent` (Bits = Kicks); YouTube `newSponsorEvent|memberMilestoneChatEvent` to subscription events (Tier = level); `membershipGiftingEvent` to `GiftSubscriptionEvent`; `superChatEvent|superStickerEvent` to `CheerEvent` (minor units, `Currency` set). Third-party money stays `supporter.*`; the two never overlap.

### 3. REST and authz
`SupportersController`, `api/v1/supporters`: `GET /connections` (Moderator, `supporters:read`), `PUT /connections` and `DELETE /connections/{sourceKey}` (Broadcaster, `supporters:config:write`, Critical, not permit-grantable), `GET /events` (Moderator, `supporters:read`). These replace `donations:read` and `donations:config:write`.

### 4. DI and tests
No `AddSupporters()` extension; registration is in the shared Infrastructure `DependencyInjection.cs` and its scans. Required tests: each adapter maps a real provider sample to the right `Kind` and fields; dedup on redelivery inserts once; a bad signature persists nothing; a verified event raises exactly one `SupporterEventReceived` (`supporter.<kind>` + `supporter.any`); the economy reward fires only when enabled; a disabled connection starts no runner; rate-limit denial drops the event.

## broadcaster-liveops

**Scope.** The write side of live-ops: Polls, Predictions, Raids, Ads, Schedule, Markers, Clips. The read side (`PollBeganEvent`, `PredictionBeganEvent`, `RaidEvent`, ...) belongs to twitch-eventsub.

**Decision: no service layer and no local mirror.** One controller, `LiveOpsController` (`Api/Controllers/V1/LiveOpsController.cs`, route `api/v1/channels/{channelId}/live-ops`), calls the Helix sub-clients (`ITwitchPollsApi`, `...PredictionsApi`, `...RaidsApi`, `...AdsApi`, `...ClipsApi`, `...ScheduleApi`, `...StreamsApi`) directly. Helix is the only store. There is no `IPollService`, `ActivePolls` table, `ILiveOpsReconciler` or write-side `*ManagedEvent` (git grep found no hits in `server/src`). Errors are Twitch's, returned through `TwitchResultResponse`. Scopes are progressive and checked in the sub-client, which raises `TwitchHelixReauthRequiredEvent` and returns `MissingScope`.

### 1. Routes
All routes are management plane, Gate-2 key `live-ops:<resource>:<verb>`. An unparsable `{channelId}` gives 400.

| Route | Floor and key |
|---|---|
| `GET/POST /polls`, `PATCH /polls/{id}/end` (TERMINATED or ARCHIVED) | Moderator, `polls:read` / `polls:write` |
| `GET/POST /predictions`, `PATCH /predictions/{id}/end` (LOCKED, RESOLVED with `WinningOutcomeId`, CANCELED) | read Moderator; write Editor |
| `POST/DELETE /raids`, `GET/PUT /raids/scoring-rules` | read Moderator; write Editor |
| `GET /ads/schedule`; `POST /ads/commercial` (30-180 s); `POST /ads/snooze` | read Moderator; write Editor |
| `GET /schedule`, `GET /schedule/icalendar`; segment POST/PATCH/DELETE; `PUT /schedule/settings` (vacation) | read Moderator; write Editor |
| `GET /schedule/icalendar/subscribe?token=` | anonymous; the channel's `OverlayToken` must match the route |
| `POST /markers`, `POST /clips` | Moderator, `marker:create`, `clips:write` |

`live-ops:polls:write` floors at Moderator by owner policy. A broadcaster may raise a floor through `ChannelActionOverride`, never lower it. Seeded by `ActionDefinitionSeeder` (see `roles-permissions.md`). The dashboard `liveops` event class maps to `live-ops:polls:read`.
**False friend:** `stream:schedule:write` (not seeded today) is meant for the internal metadata queue in `stream-admin.md`; `live-ops:schedule:write` gates Twitch's broadcast calendar. Never merge them.

### 2. Pipeline actions
One built action: `start_raid` (`Infrastructure/Stream/PipelineActions/StartRaidAction.cs`, `ICommandAction`). Fields `target` (login or id, `{variable}` resolved), `delay_seconds` (0-90), `raid_window_seconds` (30-300, default 116). A confirmed-offline target fails; Twitch 409 counts as success; missing scope gives a re-grant message; it publishes `RaidSentEvent`. `WaitUntilRaidFiresAction` waits out the window. Polls, predictions, commercials and markers have no action by decision (human-decision or out-of-band). The tainted-variable rule (`commands-pipelines.md` §4.4) applies to raid targets.

### 3. Helix methods and scopes
Polls and predictions create/end/get need `channel:manage:polls|predictions` and `channel:read:polls|predictions`. Raids start/cancel: `channel:manage:raids`. Ads: `channel:edit:commercial` (commercial), `channel:manage:ads` (snooze), `channel:read:ads` (schedule). Schedule segment and settings writes: `channel:manage:schedule`. Marker: `channel:manage:broadcast`. Clip: `clips:edit`. DTOs: `Application/Contracts/Twitch/Dtos/`.

### 4. Decisions
Stream schedule is Helix read-through with no local table. Floors come from the seed. All Twitch scopes are progressive: none at login, each requested at first use.

## 2026-06-16-stack-and-dependencies

**Binding dependency policy for the backend** (verified 2026-06-16). Versions live only in `server/Directory.Packages.props`; this section lists floors, pins and reasons.
**Rule.** Use as few third-party packages as possible. Microsoft and .NET Foundation packages are second-party and taken freely. Every third-party package must earn its place. Never hand-roll crypto, auth or the sandbox boundary. Profile axis (`2026-06-16-deployment-profile.md`): lite = SQLite, in-memory cache and bus, WebSocket EventSub, no Docker; full/SaaS = Postgres, Redis, conduits and webhooks; one `App__DeploymentMode` switch.

### 1. Pins and floors that bind
- DataProtection at least 10.0.7 (CVE-2026-40372, CVSS 9.1). It is platform-scoped: .NET 10 on Linux/macOS, or .NET Framework/netstandard2.0 on any OS. SaaS on Linux containers is exposed, so pin and rotate the key ring. A Windows lite self-host is not in the primary affected config; pin anyway.
- `SQLitePCLRaw.bundle_e_sqlite3` at least 3.0.3 (a package version, bundles engine 3.50.4.5; CVE-2025-6965 if engine < 3.50.2).
- MessagePack at least 2.5.301; never enable Typeless.
- StackExchange.Redis held at 2.13.17; a 3.x bump needs a RESP2 to RESP3 reply-shape audit. SaaS cache server is Garnet (MIT) to avoid Redis 8 AGPL terms; the client is unchanged.
- AngleSharp at least 1.5.0 (GHSA-pgww-w46g-26qg); the build takes the HtmlSanitizer 9.1.x prerelease line (see the note in `Directory.Packages.props`).
- Wasmtime at least the patched 43.0.1 line, x86_64-Cranelift only (Winch and aarch64-Cranelift had Critical sandbox escapes in April 2026; x86_64 still had lower-severity CVE-2026-24116 and CVE-2026-34944). A fast-patch SLA is mandatory.

### 2. Accepted third-party packages
Npgsql EF provider (sole credible PG provider), StackExchange.Redis (transitive), Scalar.AspNetCore (dev-only UI), Wasmtime (SaaS executor), Jint (lite executor, single trusted operator only; not a security boundary), OpenIddict (only when an OIDC issuer is enabled, feature-gated), AwesomeAssertions, NSubstitute, xunit.v3, Testcontainers (SaaS test subset), SocketIOClient (supporter sockets, Engine.IO v3), NSec.Cryptography (Discord Ed25519 only), Stripe.net (hosted billing; fails closed without a key), Makaretu.Dns.Multicast (mDNS, self-host), HtmlSanitizer + AngleSharp, Cronos (cron next-fire), DistributedLock.Postgres (behind `IRunOnceGuard`), Mapster (no call sites as of 2026-09-30; remove if none appears).
Second-party in-box: ASP.NET Core stack, Asp.Versioning, JwtBearer/OpenIdConnect, `Microsoft.IdentityModel.JsonWebTokens`, EF Core 10 (named query filters), HybridCache, SignalR (+ MessagePack, Redis backplane SaaS only), `Microsoft.Extensions.Http.Resilience` + Polly, `System.Security.Cryptography`, Azure Key Vault Keys (SaaS KEK), OpenTelemetry, Playwright, `Microsoft.Testing.Extensions.CodeCoverage`.

### 3. Avoided, with the replacement
FluentAssertions 8+ (Xceed commercial license) to AwesomeAssertions; coverlet.collector (VSTest-only) to MTP coverage; Moq (SponsorLink) to NSubstitute; Newtonsoft.Json to System.Text.Json (note: SQLite JSON converters still use Newtonsoft, see Persistence); AspNetCore.HealthChecks.NpgSql to in-box `AddCheck`; Swashbuckle to AspNetCore.OpenApi + Scalar; Serilog to `ILogger` + OpenTelemetry; MediatR (project rule) to direct DI; MassTransit to `EventBus` + thin `RedisEventBus`; FusionCache to HybridCache; Finbuckle to `CurrentTenantService` + EF filters; FluentMigrator to EF Migrations; Quartz/Hangfire to `BackgroundService` + `PeriodicTimer`; TwitchLib (stale, IRC 100-channel cap) to the hand-rolled Helix + EventSub client; ClearScript.V8 (not an isolation boundary) to Wasmtime/Jint; Duende (redistribution and customer-facing-SaaS exclusions; license effective 2026-06-02, re-read before quoting) to OpenIddict; MiniValidation to in-box `AddValidation()`; AWS KMS SDK to Azure Key Vault.

### 4. Per-subsystem decisions
- **Web API.** Controllers stay. Add `AddApiExplorer(GroupNameFormat="'v'VVV")`. Hand-rolled per-version OpenAPI transformer: re-check NuGet for a GA `Asp.Versioning.OpenApi` (`WithDocumentPerVersion()`), and drop the hand-roll if it landed. Errors via `AddProblemDetails()` + `IExceptionHandler` (RFC 9457). Rate-limit counters are per instance; multi-node SaaS needs the Redis-backed `IRateLimiter` (`spec/scaling-qos.md` §4).
- **Persistence.** The model is authored Postgres-first; `ProviderCompatibilityExtensions` rewrites `jsonb`, `hstore` and `text[]` to `TEXT` plus a JSON converter for SQLite. Two migration sets, parity checked by `scripts/migration-check.ps1`. Soft-delete and tenant filters via `ApplyTenantAndSoftDeleteFilters`; `TenantSequences` for per-tenant ids. **Open owner question:** Postgres RLS (`SET app.tenant_id`).
- **Cache and bus.** `ICacheService` on HybridCache (L1 only on self-host, L1 + Redis L2 on SaaS). In-process `EventBus` for lite. Open: a thin `RedisEventBus : IEventBus` over `ISubscriber` for SaaS (publish once, redispatch).
- **Realtime.** SignalR with JSON and MessagePack both on; Redis backplane SaaS only. Overlay sockets use a per-channel `OverlayToken`, not the user JWT; scrub `access_token` from logs. Open: align the MessagePack protocol package to the same version as the rest.
- **AuthN.** Resource server and OIDC client are MS packages. Open: `JsonWebTokenHandler` migration (S-JWT-HANDLER) and HS256 to RS256/ES256 with a published JWKS (hard dependency of federation, `spec/federation-oidc.md`). The issuer surface (OpenIddict) exists only when `federation` or `multi_user_sso` is on. Federation peer keys use `rsa-sha256`.
- **Crypto.** Hand-rolled glue on in-box primitives: AES-256-GCM, 16-byte tag, AAD = tenantId, provider, tokenType, keyVersion, 96-bit random nonce, HKDF subkeys, per-subject DEKs for O(1) crypto-shred. KEK: lite file keystore (0600) with optional DPAPI; SaaS Azure Key Vault in the `kms_envelope` DI branch only. Resolved: AES-GCM field cipher and `DekRotationService`; EF tenant filter wired.
- **Sandbox.** One `IScriptExecutor`: SaaS Wasmtime, lite Jint (single trusted operator; a shared lite deployment needs Wasmtime plus per-tenant process isolation). Controls: host-call budget, wall-clock watchdog (epoch interruption does not preempt host calls, CVE-2026-27195), WIT contract, fail-closed unknown actions, SSRF egress allowlist.
- **Twitch.** Hand-rolled Helix client with `Microsoft.Extensions.Http.Resilience` and a custom rate-limit `DelegatingHandler`. EventSub: lite `ClientWebSocket`; SaaS conduits and webhooks with in-box `HMACSHA256`. IRC is retired; chat is read via `channel.chat.message` and sent via Helix.
- **Logging.** `ILogger` + `[LoggerMessage]` + OpenTelemetry; console only for lite (no file sink). Never log chat text, usernames or tokens; add `tenant_id` as a low-cardinality attribute.
- **Background jobs.** `BackgroundService` + `PeriodicTimer` + `Channels`. `IRunOnceGuard` is built (`PostgresRunOnceGuard`, `NoOpRunOnceGuard`, `Infrastructure/Platform/Deployment/`, registered at `DependencyInjection.cs:232,239`). Not checked: that every hosted service uses it.
- **Validation and serialization.** System.Text.Json; consolidate the duplicated `JsonSerializerOptions`; `.Strict` preset on untrusted inbound JSON; source-gen contexts for hot types; hand-rolled `JsonConverter<DomainEvent>` for the journal; `AddValidation()` for requests.
- **Testing.** xunit.v3 on MTP; NSubstitute; `WebApplicationFactory` for security tests; SQLite plus in-memory adapters by default; Testcontainers only for RLS and real pub-sub. Highest-value tests: cross-tenant IDOR, tenant filter and RLS, AES-GCM AAD non-transplantability, fail-closed pipeline semantics.

### 5. Resolved decisions (`2026-06-16-decisions-resolved.md` #1-#10)
Distributed rate limiting via `IRateLimiter` (Redis buckets on SaaS, in-process otherwise). Jint is single-trusted-operator only. OpenIddict is feature-gated. Asymmetric signing precedes federation. Redis client held at 2.13.17. x86_64-Cranelift only with a patch SLA. Console-only logging for lite. `IRunOnceGuard` precedes multi-node. DataProtection at least 10.0.7 plus key-ring rotation on Linux SaaS. O(1) ciphertext shred is the launch posture; row-level plaintext scrub (`spec/gdpr-crypto.md`) is committed follow-up work.

### Sources
- DataProtection CVE-2026-40372: https://github.com/dotnet/announcements/issues/395
- Wasmtime April 2026 advisories: https://bytecodealliance.org/articles/wasmtime-security-advisories
- SQLitePCLRaw pin: https://github.com/ericsink/SQLitePCL.raw/issues/636
- FluentAssertions license: https://www.infoq.com/news/2025/01/fluent-assertions-v8-license/
- OpenIddict: https://github.com/openiddict/openiddict-core
- Duende license: https://duendesoftware.com/license/SoftwareLicense.pdf
- Twitch conduits and IRC migration: https://dev.twitch.tv/docs/eventsub/handling-conduit-events/ , https://dev.twitch.tv/docs/chat/irc-migration/
- Asp.Versioning OpenAPI: https://github.com/dotnet/aspnet-api-versioning/wiki/OpenAPI-Options
