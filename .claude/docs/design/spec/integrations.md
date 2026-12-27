# Integrations: OAuth, Discord, webhooks, OBS, Stream Deck, VTube Studio, media share

Round 4 cut: the entity, DTO, service-signature, route and DI listings were removed. The code is the truth. Each section keeps its decisions, the non-obvious rules and the open items.

## integrations-oauth

**Subsystem:** the generic OAuth connect flow for Spotify, YouTube, Kick (`kick` and the bot account `kick_bot`), Patreon, Shopify and Treatstream. It owns the authorize, callback and token exchange. `identity-access.md` owns token storage (`IIntegrationTokenVault`), the `IntegrationConnections` table and the `Integration*Event`s. `music-sr.md` owns the provider management surface (playback, playlists, search).

Code: `Application/Integrations/{Services,Dtos}`, `Infrastructure/Integrations/IntegrationOAuthService.cs`, `OAuthProviderRegistry.cs`, `Api/Controllers/V1/IntegrationOAuthController.cs`. No new entity and no new event.

### Decisions (binding)

- Connect only. The flow hands tokens to the vault. It never stores them and never re-emits the `Integration*Event`s.
- One controller, one service, one registry. A new provider is an `OAuthProviderDescriptor` (endpoints, `UsesPkce`, `ScopeSets`, `IsByok`, `RequiresShopDomain`, `CredentialsProvider`). Discord keeps its own flow (`DiscordOAuthController`).
- Progressive scopes. A connect carries a scope-set key (`spotify.playback`, `spotify.library`, `spotify.streaming`, `youtube.manage`, `youtube.readonly`, `kick.chat`, `kick_bot.chat`, `patreon.supporters|members_pii|posts|lives`, `shopify.orders`, `treatstream.treats`). A wider set is an incremental re-auth. The descriptors list the full manageable surface. Features request a subset. Seeded sets: `OAuthProviderRegistry.cs`.
- PKCE `S256` for Spotify, YouTube and Kick. Patreon, Shopify and Treatstream are confidential clients without PKCE. `state` is a single-use 10-minute cache nonce (`oauth:state:{nonce}`) that binds broadcaster, provider, scope set, acting user, return URL, verifier, redirect URI and shop. It fails closed on mismatch or expiry.
- The redirect URI comes from `Request.ResolvePublicOrigin(config)` and is stored in the state, so the token exchange reuses the same bytes. Spotify rejects loopback callbacks. Callback path per provider: `/api/v1/integrations/{provider}/callback` (anonymous, secured by `state`). It redirects to `{origin}/oauth-relay?...`.
- YouTube search uses the app key `YouTube:ApiKey` (no connect). Managing the user's own YouTube needs per-user OAuth. Spotify is always per-user OAuth. Playback needs Premium, which is a capability, not a connect error.
- Self-host BYOK: `IsByok` comes from `{Provider}:Byok`. `IChannelCredentialsResolver` resolves credentials per request (channel BYOC, then vaulted system credentials, then config), keyed by `CredentialsProvider ?? provider`.
- Provider quirks: Spotify has no token revocation. YouTube revokes at `oauth2.googleapis.com/revoke`. Shopify endpoints are shop-scoped (`shopDomain` is sanitized to a bare name and kept in the connection `SettingsJson`). Treatstream has no identity endpoint, so the connection is identity-less.
- Management action keys `integration:read` (Moderator) and `integration:write` (Editor), both `Low`, seeded in `ActionDefinitionSeeder`.
- No third-party OAuth client library.

## discord

**Scope:** per-channel Discord guild link (both-opt-in handshake), notification rules (event, channel, template), member opt-in roles, dispatch and dedupe log, live role, DM delivery, interactions endpoint. Schema: `data-schema.md` P.10. Bot tokens live in the vault (`IIntegrationTokenVault`). This subsystem never touches crypto directly.

Code: `Infrastructure/Discord/**` (`DiscordGuildService`, `DiscordNotificationConfigService`, `DiscordNotificationRoleService`, `DiscordNotificationDispatcher`, `DiscordGuildDirectoryService`, `DiscordLiveRole*`, `Interactions/`, `Gateway/`, `PipelineActions/`, `Pipeline/`, `EventHandlers/`), `Api/Controllers/V1/DiscordInteractionsController.cs`, `Commands/Builtins/DiscordInviteBuiltin.cs`. Entities in `Domain`: `DiscordGuildConnection`, `DiscordNotificationConfig`, `DiscordNotificationRole`, `DiscordMemberOptIn`, `DiscordNotificationDispatch` (append-only), `DiscordLiveRoleConfig`.

### Decisions (binding)

- Both-opt-in. Nothing fires unless the server admin approved (`ServerConsentStatus=approved`) and the streamer enabled (`StreamerEnabled`). `IDiscordGuildService.IsLinkActiveAsync` is the single gate. A friend's channel has its own connection row and its own two consents.
- One rule per (guild, trigger): `go_live`, `new_clip`, `schedule`, `milestone`. `PingRoleId` is a single nullable FK (schema C4). Tiered ping roles would need a `DiscordNotificationConfigRoles` join table. That table is not in the locked schema and is not built.
- Dedupe is the unique index `(NotificationConfigId, DedupeKey)`. A second insert is caught and recorded as `skipped_dupe`. No `IRunOnceGuard` is needed.
  - `go_live:{StartedAt UTC "O"}` (the only automatic producer).
  - `send_discord_notification` action: the `dedupe_key` param, else `pipeline:{MessageId}` (or `ExecutionId`).
  - DM: `{baseKey}:dm:{memberId}`.
  - Live role: `live_role:{StartedAt UTC "O"}`, kept on `DiscordLiveRoleConfig.AppliedDedupeKey`.
  - A failed both-opt-in gate appends a `skipped` row. `skipped` and `skipped_dupe` rows carry the suffixed key `{key}#{status}:{ticks}`.
  - `new_clip`, `schedule` and `milestone` rules can be stored, but they dispatch only through `send_discord_notification`. No automatic producer exists for them.
- Members opt in three ways: manual Discord role, `!pingdiscord`, or the bot's button message. `!pingdiscord` resolves the chatter's linked Discord identity (`UserIdentity`, provider `discord`). Without a link, the reply points at the link flow. Tracked as S-PINGDISCORD in `SHORTCOMINGS-EXECUTION-PLAN.md`.
- `EmbedConfig` uses `ConfigSchemaVersion` as the upcast anchor. Additive fields need no version bump. Only a breaking reshape does.
- Management routes are Plane B with eight Gate-2 keys: `discord:connection|config|role:read|write`, `discord:optin:write`, `discord:dispatch:read`. None is grantable via `!permit`.

### Live role ("currently live")

- While the channel is live, the bot holds a configured role on the streamer's own guild member. `DiscordLiveRoleOnlineHandler` and `DiscordLiveRoleOfflineHandler` call `IDiscordLiveRoleService` (`ApplyForOnlineAsync`, `RemoveForOfflineAsync`, `ReconcileStaleAsync`). Both are best-effort. A Discord failure never reaches the live flow.
- Removal ignores `Enabled`. A `DISCORD_NOT_FOUND` on removal counts as success. Any other failure leaves `IsCurrentlyApplied=true`, so the next offline event or startup pass retries.
- `ValidateRoleAssignableAsync` checks two failure modes before every add: `DISCORD_MISSING_MANAGE_ROLES` (Manage Roles bit `1 << 28`) and `DISCORD_ROLE_HIERARCHY` (the bot's highest role position must be above the target). The messages name the Server Settings screen. The same checks drive `CanAssign` and `UnavailableReason` in the assignable-roles picker.
- `DiscordLiveRoleReconciliationHostedService` runs once at startup under `IRunOnceGuard` lease `discord-live-role-reconcile` (5 min) and clears roles whose channel is no longer live.

### Shipped extensions

- **DM delivery** (decided 2026-07-17): `DiscordNotificationRole.DmEnabled`. After the channel post, every active opt-in member gets the rendered notification by DM (no role ping). The channel post and the DMs fail independently. Each DM is its own dispatch row. `DmChannelId` is cached on the opt-in row. Closed DMs record a `failed` row and the loop continues.
- **Guild directory:** `IDiscordGuildDirectoryService` proxies live guild, roles and channels to the pickers (nothing is persisted). The assignable and postable reads fail with `DISCORD_LINK_INACTIVE` when the handshake is not active. Postable channels honor per-channel permission overwrites.
- **Disconnect blast radius:** `GET /connections/{id}/blast-radius` (`discord:connection:read`, `[DestructiveAction(HasCountedBlastRadius = true)]`) counts rules, role buttons and `send_discord_notification` pipeline steps (a minimum when references resolve only at run time). The dashboard shows it before the disconnect confirm.
- **Interactions endpoint:** `POST /api/v1/discord/interactions`, anonymous with rate limit. `IDiscordInteractionVerifier` checks Ed25519 over `X-Signature-Timestamp` plus the raw body against `Discord:PublicKey`. Missing or bad signature gives 401. A missing key gives 503. A body over 256 KiB gives 413. `PING` returns `PONG`. A `notify_optin:{roleId:N}` button click toggles the opt-in (source `button`) and replies ephemeral. Unknown types get an ephemeral "not supported" reply. The tenant comes from the role row.
- **`!discord`:** `DiscordInviteBuiltin` builds a live permanent invite on demand (first active link, first postable channel). It degrades to the `Discord.NotConnected` or `Discord.Unavailable` response slot. It never invents an invite.
- **Pipeline pickers:** `DiscordChannelOptionProvider` and `DiscordRoleOptionProvider` read the live lists. With no active link they answer `Unavailable` with a reason. They never fabricate a label.

## webhooks

**Scope:** user and third-party webhooks in both directions.
- Inbound: an external service posts to a per-channel opaque URL `/api/v1/webhooks/in/{token}`. The request is verified per adapter, deduped, journaled (`Source="webhook"`) and fanned out to pipelines and event responses.
- Outbound: signed Standard Webhooks `POST`s to author-configured endpoints, at-least-once, with retry and auto-disable.

Out of scope: the Kick webhook (`KickWebhookController`) and the Stripe billing webhook (`BillingWebhookController`). Each has its own controller, verifier and handler. This is also separate from Twitch EventSub (`twitch-platform.md`).

Code: `Domain/Webhooks/{Entities,Enums,Events}`, `Application/Contracts/Webhooks/` (six interfaces), `Application/DTOs/Webhooks/WebhookDtos.cs`, `Infrastructure/Webhooks/` (`InboundWebhookDispatcher`, `OutboundWebhookDispatcher`, `WebhookRetryProcessor`, signer, verifier, renderer, `Adapters/`, `EventHandlers/`, `PipelineActions/SendWebhookAction.cs`, `OutboundWebhookFanoutHandler`), `Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs`, `Api/Controllers/V1/` (`WebhooksController` management, `InboundWebhookController` public). Services read through `IApplicationDbContext` directly. In-box crypto only (`HMACSHA256`, `FixedTimeEquals`).

### As built (binding)

- **Entities:** `OutboundWebhookEndpoint` (adds `BodyIsJson`), `OutboundWebhookDelivery` (append-only, bigint id, stores `RenderedBody` so a retry re-sends and re-signs the same bytes), `InboundWebhookEndpoint` (`Token` unique, 32 random bytes as 64 hex chars). Every secret is one sealed `ITokenProtector` envelope column. `TryUnprotectAsync` returns null when the envelope is bad or the DEK was shredded. Inbound then rejects. Outbound fails the attempt with "Signing secret could not be decrypted."
- **Seven adapter kinds**, one class each: `Kofi`, `Github`, `Generic`, `Fourthwall`, `Shopify`, `Patreon`, `Buymeacoffee`. Generic covers Zapier, IFTTT, Make and custom senders. StreamElements is an integration (WebSocket plus OAuth), not a webhook. No Streamlabs adapter exists.
- **Ingest:** raw buffered body, 256 KiB cap (413), method and content-type guards, adapter verify (invalid gives 4xx and is never processed), then journal append, then `InboundWebhookReceivedEvent`. Two handlers consume the event. `InboundWebhookAutomationBridge` runs `IPipelineEngine` (when `TargetPipelineId` is set) or `IEventResponseExecutor` (when `TargetEventType` is set). With neither, the endpoint is a pure journal sink. `SupporterWebhookBridge` handles the five monetization adapters through `ISupporterIngestService`.
- **Journal `EventId`:** UUIDv5 over `{broadcasterId}|{endpointId}|{dedupKey}`, salted per endpoint. Provider ids are guessable, and `EventJournal.Unique(EventId)` is global. For `Github` and HMAC-mode `Generic` the dedup key is the provider event id. For every other adapter it is `SHA256(rawBody):providerEventId`. Known deviation: Fourthwall, Shopify, Patreon and Buymeacoffee carry an HMAC but take the body-hash form, so a redelivery with any changed byte (for example BMC's `attempt`) is not a duplicate. `Generic` without an id path falls back to `ReceivedAtUtc.Ticks`, so it is never deduped.
- **Pipeline actor:** `PipelineRequest` has `TriggeredByUserId = "webhook"` and `TriggeredByDisplayName = endpoint.Name`. No `WebhookSystemActor` exists.
- **Replay:** the Generic adapter requires `webhook-timestamp` with a 10-minute tolerance. Other adapters rely on the journal dedup row.
- **Outbound signing:** Standard Webhooks (`webhook-id`, `webhook-timestamp`, `webhook-signature` = `v1,<base64 HMAC-SHA256>`), space-delimited multi-signature during rotation, secret `whsec_` plus base64 of 24 random bytes.
- **Delivery:** the first attempt runs inline. `WebhookRetryProcessor`, driven by `WebhookDeliveryWorker` (30 s timer, `IRunOnceGuard` lease `webhook-delivery-drain`), retries with backoff `30 s * 2^(attempt-1)`, capped at 1 h, jitter x0.5 to 1.0. Auto-disable at 20 consecutive failures (`DisabledAt`, `OutboundWebhookAutoDisabledEvent`). A success resets the counter. `ReenableAsync` re-enables.
- **`send_webhook` action:** config keys `endpoint` (public owned id) and `event_type` (not templated, default `pipeline.send_webhook`). `journalEventId` is always null. No url or secret in step config.
- **Templates:** inbound seeds `webhook.provider`, `webhook.event_type`, `webhook.provider_event_id` and `payload.<field>` (flattened dot paths, arrays as `.0`, depth cap 32). Outbound bodies render through `IWebhookBodyTemplateRenderer` (JSON-safe leaf substitution when `BodyIsJson`). `CustomHeaders` are stored and sent verbatim.
- **Fan-out:** `OutboundWebhookFanoutHandler` (`IJournalPostCommitHook`) skips fast when the tenant has no enabled endpoint, flattens top-level payload properties to `event.<snake_case>` and enqueues detached on a fresh scope. The webhook lifecycle events are on a deny-list. `*` never matches them. An explicit subscription is rejected with `VALIDATION_FAILED`.
- **SSRF:** the shared `EgressHttpClient` and `EgressAddressGuard` (`Infrastructure/Sandbox/`): https only, no redirects, resolve-then-pin, blocked ranges. The FQDN allowlist match is in `OutboundWebhookEndpointService.CreateAsync` and is rechecked by `OutboundWebhookTargetUrl.TryBuild` at send time. No `http_request` pipeline action exists.
- **Exposure:** SaaS `managed_edge`. Self-host `opt_in_tunnel` (default deny).
- **Decided numbers:** 10-minute generic tolerance, 20-failure auto-disable and 256 KiB inbound cap are built.

### Open items (not built; each needs an owner decision to build)

- **Inbound and outbound idempotency.** `IIdempotencyGuard` is not called. Design was a 30-day dedup floor for Ko-fi and GitHub (no timestamp), 24 h for Generic, and a 7-day `webhook:out` claim. The journal row is the only dedup.
- **Inbound rate limiting.** Only the ASP.NET `Anonymous` policy applies. The two-tier `IRateLimiterPartitionStore` design (per IP and raw token before token lookup, per endpoint and tenant after) is not built. `RateLimited` and a dispatcher `429` never occur.
- **Delivery retry cap.** The design was 5 attempts over about 1 h, then dead-letter. As built there is no per-delivery `MaxAttempts`. Deliveries retry until the endpoint auto-disables.
- **`payload.*` taint boundary.** `payload.*` is attacker-authored. It is merged flat into the variable bag. The design had three controls: a quarantined `TaintedVariables` sub-bag with fail-closed checks on security-sensitive params (`ban`/`timeout` `UserRef`, `shoutout` `TargetChannel`, `send_webhook` endpoint selection); a validator rule `tainted_payload_in_sensitive_param`; a flatten cap of 2 KiB per field and 64 KiB per bag with control-character stripping; and a save-time author warning. None exists.
- **Header and body policy split.** `HttpEgressAllowlist.AllowRequestBody` and `MaxRequestBytes` are columns that nothing reads. The trusted webhook path builds its own `HttpRequestMessage`. There is no `MaxResponseBytes` cap, no reserved-header rejection on `CustomHeaders`, and no architecture test that the dispatcher resolves the `egress-allowlisted` client.
- **`KeyUsageBinding`.** It is not written for webhook secrets, so `RotateKeyAsync` re-encryption does not cover them. Crypto-shred of the subject DEK still makes the secrets unreadable.
- **`CausationId` cycle guard.** Nothing stamps `CausationId` on outbound-triggered emissions. The lifecycle deny-list is the only barrier against self-amplification.
- **Fan-out flatten bound.** The `event.*` flatten has no depth or size bound.
- **Name uniqueness.** `(BroadcasterId, Name)` is a plain index. No service enforces uniqueness, so duplicate names are allowed.
- **Multicast addresses** are not blocked by `EgressAddressGuard`: S-EGRESS-GUARD-MULTICAST.

## obs-control

**Scope:** drive OBS from chat, redemptions and events (scene, mute and volume, filters, recording, replay buffer, media, hotkeys) and react to OBS events. Protocol: obs-websocket v5, RPC version 1.

Code: `Application/Obs`, `Infrastructure/Obs/` (`ObsControlService`, `ObsConnectionService`, `Transport/`, `Bridge/` with `ObsBridgeRegistry` and `ObsBridgeCommandBook`, `PipelineActions/`, `EventHandlers/`, `Recovery/`), `Api/Hubs/` (`OBSRelayHub` at `/hubs/obs`, `ObsBridgePusher`), `Api/Controllers/ObsBridgeHostController.cs` (`/obs-bridge`). Entity: `ObsConnection` (one per channel, soft-delete, rotatable bridge token, event mask).

### Decisions (binding)

- **D1 Two transports per channel** by `ObsConnection.Mode`, routed by `ObsTransportRouter` on every send. `direct` is `DirectObsTransport` (the bot dials the channel's own `Host:Port` only, so there is no SSRF surface, and it connects lazily). `bridge` is `BridgeObsTransport` (a browser source inside OBS connects out to `OBSRelayHub`). The default is `direct`. The deployment profile does not pick the transport. No row, or `IsEnabled=false`, gives `OBS_DISABLED` before any transport runs.
- **D2 Single-executor bridge.** `IObsBridgeRegistry` derives one leader per channel: the entry with the lowest `ConnectedAt`, kept in `ICacheService` (12 h TTL). A standby takes over when the leader's entry leaves. A source in several scenes is safe. Open detail: `ForwardObsEvent` is accepted from any authenticated bridge connection and is not filtered to the leader on the server.
- **D3 Every command has a `CommandId`** (UUIDv7). The command book settles it on the hub's `AckCommand`. One push, then a 15 s wait: no ack gives `OBS_TIMEOUT`, a dropped bridge gives `OBS_BRIDGE_OFFLINE`. No leader gives `OBS_BRIDGE_OFFLINE`. There is no retry and no bridge-side dedupe.
- **D4 Surface:** 19 pipeline actions. Three generic (`obs_request`, `obs_request_batch`, `obs_call_vendor`) and 16 typed ones.
- **D5 OBS events are event-response triggers.** `ObsEventTriggerSource` dispatches `ObsEventReceivedEvent` under the key `obs.<EventType>`. Fields surface as `{obs.event.<field>}`. High-volume categories are opt-in (`InputVolumeMeters` fires about 20 times per second). Nothing goes to the activity feed.
- **D6 Secrets and floors:** the OBS-WS password is AEAD-encrypted (write-only API: null keeps, empty string clears). Moderator floor: `obs:control` (scene, source, audio, filter, media, transition, hotkey, screenshot, replay buffer, virtual cam, studio mode). Broadcaster floor: `obs:control:broadcast` (start or stop stream and recording, raw request, batch and vendor), `obs:config:read|write`. The floors apply to REST. The pipeline actions have none of their own.
- **D7 Protocol:** scene items by numeric `sceneItemId` via `GetSceneItemId`. `SetInputVolume` takes `inputVolumeMul` xor `inputVolumeDb`. Filter requests key off the source name. Record and replay paths arrive through events. Default `eventSubscriptions = All` (bits 0-11, no high-volume).
- **Bridge setup:** a control-only 1x1 browser source at `{baseUrl}/obs-bridge?token={BridgeToken}`. The auth is the bridge token, never the user JWT and never `OverlayToken`. The hub delivers the OBS-WS password over the authenticated connection with `SetObsCredentials`. Recommended: one always-loaded source with "Shutdown source when not visible" unchecked. The dashboard shows "OBS bridge connected: N instances, 1 active". Zero means misconfigured.
- **Tests must prove:** mode routing, `OBS_DISABLED` before transport, no-leader degradation, password never on a response or in the bridge URL.

## stream-deck

**Scope:** backend half of the Stream Deck integration. The plugin is a client of the Automation API (`automation-api.md`). It is not a new control plane. Code: `tools/streamdeck/{shared,music,obs}`, the pairing endpoints under `/automation/v1/pair*` and `/refresh`.

### Decisions (binding)

- **D1** Keypress calls `POST /automation/v1/invoke` (scope `invoke`). Key feedback is client-side from the WS event stream against the public event catalog. No server-driven "Decks" (by decision). Music and OBS plugins ship 23 actions each (manifests carry 24 `UUID` rows: 23 actions plus the plugin).
- **D2** Pairing code: 8 chars, about 5 min TTL, single use, rate-limited, in `ICacheService`. Redeem at `POST /automation/v1/pair`. The token is an `AutomationApiToken` named after the device, scopes `invoke`+`events`+`read` (never `chat` unless added).
- **D3** Paired devices are ordinary revocable tokens. No device table.
- **D4** Key feedback rides the event stream.
- **D5** Plugins are client artifacts (Elgato SDK v2, TypeScript, npm workspace `tools/streamdeck/`).
- **D6** No schema. Three endpoints: mint code (management), redeem (code-gated), refresh (token-authed).
- **D7** Local loopback handoff (the dashboard posts the code to a plugin listener). It is not what the plugin ships. Manual code entry stays as the fallback.
- **D8** Tokens live 30 days (`ExpiresAt = now + 30 d` on redeem). `POST /automation/v1/refresh` rotates the secret in place. The plugin refreshes once under 7 days left, checks at startup and daily. A hard-expired token returns `TOKEN_EXPIRED`.

### Open

- **Pairing row.** The as-built device-initiated flow (`POST /automation/v1/pair/device/init`, `/pair/device/poll`, and `GET|POST /api/v1/automation/pair/device/approve`) is called "D9" in the plugin code and has no row here. An owner question gates writing it. Until then D2 and D7 describe the older codes, and the plugin P3 row below describes the shipped flow.
- **Generic "Run pipeline" key (S110).** Not built. `GET /automation/v1/pipelines` and `/invoke` are ready. The plugin lacks the manifest row, the action class and `pipeline-picker.html` (grep of `tools/streamdeck` for run-pipeline, 2026-12-13: no match).

## streamdeck-plugin

**Scope:** the device side. Sources: Elgato Stream Deck SDK v2, `automation-api.md` WS protocol. Plugins: `music` (`bot.nomnomzbot.streamdeck.music`, category "NomNomzBot Music") and `obs` (`bot.nomnomzbot.streamdeck.obs`, category "NomNomzBot OBS"), plus the non-installable `shared/` library. Property inspector pages use Elgato `sdpi-components`.

### Decisions (binding)

- **P1** One tray entry per capability, with its own icon, name and plain one-line tooltip (owner direction: no partial grouping, streamer-friendly words). Discrete and toggle variants (`music_play` vs `music_play_pause`, `music_save_track` vs `music_toggle_saved`) both exist. Music has the 19 `music-automation-controls.md` types plus Now Playing and three volume keys (`music_volume_up|down|mute`).
- **P2** One singleton plugin process, one WS connection to `/automation/v1/stream`, one shared `NowPlayingState` (seeded by `GetNowPlayingAsync`, kept by `song.changed`). No per-key polling.
- **P3** Onboarding is plugin-driven device-flow pairing: `runDeviceFlowLoop` in `shared/src/pairing.ts`, a local page on `127.0.0.1:21617` (`authWindow.ts`) with a Bot URL field (default `http://localhost:5080`) and Authorize. It calls `pair/device/init`, opens the returned `verificationUri`, and polls `pair/device/poll`. It stores `{ backendUrl, token, tokenExpiresAt, deviceKind }` in Stream Deck global settings. A key pressed while unpaired calls `showAlert()`.
- **P4** Key images are SVG data URIs through `setImage` (`nowPlaying/keyRenderer.ts`). No native canvas. Elapsed time redraws on a 1 s interval extrapolated from the last `song.changed` anchor. Toggle keys swap icon variants. A key blocked by `actions.disallows` renders dimmed.
- **P5** Device and playlist pickers live in the property inspector. The PI messages the plugin process (`sendToPlugin`), which does the authed fetch from `/automation/v1/music/devices` and `/music/playlists`.
- **P6** Invoke is REST (`POST /automation/v1/invoke`). WS is for events only.
- **P7** The plugin process owns the token lifecycle (D8). It persists to Stream Deck global settings. A 401 or a hard-expired token clears the pairing (keeping Host) and re-runs P3.
- **Proof bar:** action classes are thin SDK glue. Verify each music key once against a real Stream Deck and a real paired dev-channel bot.

## vtube-studio

**Scope:** control VTube Studio (models, hotkeys, expressions, movement, color tint) and react to its events. API: DenchiSoft VTS Public API, default `ws://localhost:8001`. Code: `Infrastructure/Vts/` (`VtsControlService`, `VtsConnectionService`, `Transport/{DirectVtsTransport,BridgeVtsTransport,VtsTransportRouter,VtsPluginAuthorizer}`, `PipelineActions/`, `EventHandlers/`, `Pipeline/` option providers).

### Decisions (binding)

- **D1** Transport mirrors OBS. `DirectVtsTransport` for self-host, `BridgeVtsTransport` through the same OBS relay (one relay carries OBS-WS and VTS-WS, same single leader, same `CommandId`).
- **D2** Plugin token: `AuthenticationTokenRequest` once (the streamer approves the in-VTS popup), stored AEAD on `VtsConnection`, replayed by `AuthenticationRequest` each session. Loss or expiry means re-approve.
- **D3** Typed actions (load model, trigger hotkey, set expression, move model, color tint) plus the generic `vts_request`.
- **D4** VTS events become `vts_event` triggers. The low-volume set is default-subscribed. High-frequency events (per-frame tracking) are opt-in.
- **D5** Schema P.19 `VtsConnection`, one per channel, off until configured.
- Action keys: `vts:config:read` (Moderator), `vts:config:write` (Broadcaster), `vts:control` (Moderator), all `Low`.

## media-share

**Scope:** viewers submit short video clips that play on an overlay. It is distinct from music song requests. It is safe by default because viewer video is moderation-sensitive. Code: `Application/MediaShare`, `Infrastructure/MediaShare/` (`MediaShareService`, `Playback/`), `MediaSourceResolver`, `MediaBuiltin` (`!media`), `SubmitMediaAction` (`submit_media`), `Api` `MediaShareController` (`api/v1/media-share`).

### Decisions (binding)

- **D1** `RequireApproval` defaults on (`pending`, then a mod approves). A streamer may turn it off per channel.
- **D2** Closed source set: `twitch_clip` and `youtube`, parsed from the URL. No arbitrary URLs. Metadata is fetched server-side (`ITwitchClipsApi`, the YouTube Data provider).
- **D3** Hard duration cap `MaxDurationSeconds` (default 180, tier-scaled). Over-length is rejected at submit (`DURATION_EXCEEDED`). A non-allowlisted URL gives `SOURCE_NOT_ALLOWED`.
- **D4** Optional `EntryCost` (economy `EntryType` `spend_media`, refunded as `refund_media` on reject or skip) and `EligibilityJson` (sub-only, min standing, min account age). Free and open to everyone by default.
- **D5** FIFO queue. Mods approve, reject, skip and reorder, and drive the player with `POST /media-share/player/command` (`media:moderate`; play_now, replay, play, pause, stop, seek, volume). `GET /media-share/next` returns the item already `playing`, else flips the next approved item (lowest `QueuePosition`, then oldest). `POST /{id}/played` advances the queue. `MediaSharePlaybackChangedEvent` reaches the dashboard as `media_share_playback_changed`.
- **D6** Submission paths: `!media <url>` (default min permission Everyone) and the `submit_media` action.
- **D7** Schema: L.10 `MediaShareConfig` (one per channel; `MaxQueueLength` 20, `PerUserCooldownSeconds` 60), L.11 `MediaShareRequest`. Display name and avatar are joined live from `Users`.
- Gate-2 keys `media:read`, `media:moderate`, `media:write` all default to Moderator (S-MOD-PERMS).
- **Overlay:** the first-party `media_share` widget now has a catalogue entry (`Infrastructure/Content/Widgets/FirstPartyWidgetCatalogue.cs:308`). The old "NOT BUILT" claim is stale. Not checked: whether the widget plays the queue end to end and emits `media.play|next|done`. No such event name exists in `server/src` (grep 2026-12-13). Tracked as S104 in `SHORTCOMINGS-EXECUTION-PLAN.md`.
