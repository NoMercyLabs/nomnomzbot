# Usability + stability shortcomings audit — open server findings

Sits beside `stability-audit-scope-and-plan.md` (F-series) and `widget-quality-audit-scope-and-plan.md`.
Written 2026-08-22. Condensed 2026-12-13: every item that cited the removed KMP app (`app/`, `.kt`)
is gone, and so are items proven fixed. Section ids (A1..A6, B1..B7, C0..C7, D, E) are kept because
`SHORTCOMINGS-EXECUTION-PLAN.md` and `BUILD-TODO.md` refer to them.
Items not re-checked on 2026-12-13 are marked "not re-verified": check the code before you act.
Paths are relative to `server/src/NomNomzBot.*`. Dashboard (Vue) items need a fresh audit; none are listed here.

Removed as fixed: C3 YouTube scope (`OAuthProviderRegistry.cs:230-239` now requests `youtube.force-ssl`);
B3 `WarningAcknowledgedEvent` handler (`WarningAcknowledgedBroadcastHandler.cs:23`).

## Part A — owner-reported

### A1. `!raid <user>` runs only half
- No `!raid` builtin (`Infrastructure/DependencyInjection.cs:883-910`).
- `Stream/PipelineActions/ShoutoutAction.cs:145-164`: cooldown skip returns `Success("skipped")`, silent. Fix: surface the skip, or let `start_raid` bypass the cooldown.
- Raid POST uses the broadcaster token (`TwitchRaidsApi.cs:46-57`), shoutout uses the bot token. One can be dead while the other works.
- `ChatMessageHandler.cs:926,942-943`: `{target}` strips `@`, `{args.N}` does not. Fix: strip in both.
- Fix: ship a first-party raid preset (shoutout, Helix raid, countdown, optional OBS scene and Spotify pause). Legacy flow: `nomercy-bot/.../commands/Raid.cs`.

### A2. Spotify connected by a non-owner on SaaS
- Dev-mode Spotify app allows 25 accounts; nothing in `DEPLOY.md` says so. One shared client id (`SystemCredentialsProvider.cs:45-59`), no per-channel BYOC (`OAuthProviderRegistry.cs:205`).
- `Music/SpotifyMusicProvider.cs:627,1019,1073,1118,1144,1187` return null on 401/403: shown as "nothing playing". Fix: a visible `needs_reauth`/`forbidden` state, and a chat reply to `!sr`.
- Music reads the `Services` mirror (`SpotifyMusicProvider.cs:1209`, `MusicService.cs:574`), written only in the OAuth callback (`MusicProviderTokenMirror.cs:56`). Refresh needs client id/secret sealed in that row (`:1271-1293`). Fix: read the vault.
- Redirect URI = request origin (`IntegrationOAuthService.cs:134,424`).
- Fix: add a "Test connection" button that calls `/v1/me`.

### A5. TTS multi-voice segments in one utterance
- `Tts/PipelineActions/PlayTtsAction.cs:35-79`: one text + one voice, no `bypassQueue` (spec `tts.md` §6 lists it). `TtsSynthesizeAction.cs:55-120`: one clip per call.
- `ITtsDispatchService.cs:34-37,88-99`: single `Text` + `VoiceIdOverride`. `ResolveVoiceAsync` (`TtsDispatchService.cs:647`) is reusable per segment.
- `PipelinesController.cs:89-108`: action catalogue has no field schema, no list field kind.
- Fix: amend `spec/tts.md` §6 to a segment list; one `tts_speak` payload with ordered `{text, voice, audioUrl, durationMs}`; implement or drop `BypassQueue`; ship the "sub streak redeem" preset.

### A6. Discord go-live is primitive
- Triggers closed set `go_live|new_clip|schedule|milestone` (`Discord/DiscordNotificationConfigService.cs:33-36`). No `go_offline`, no `hype_train`. Only `ChannelOnlineEvent` has a handler (`DiscordGoLiveNotificationHandler.cs:26`).
- `SendDiscordNotificationAction.cs:26-45` takes only `trigger_type` + `dedupe_key`. Spec `discord.md:427-429` promised own channel + template + embed.
- `DiscordLiveRoleService` exists; no endpoint or UI to edit its config row.
- Event Responses has no Discord preset (`EventResponsePresetCatalog.cs:108`).

## Part B — by area (not re-verified, written 2026-08-22)

### B1. Commands, event responses, timers, triggers, pipelines
- `EventResponseExecutor.cs:78-97`: `overlay` response type hits a no-op default. Implement or drop.
- `ChannelRegistry.cs:412`, `TimerService.cs:240-245`, `EventResponseExecutor.cs:138-145` ignore `Pipeline.IsEnabled` (`Pipeline.cs:39`).
- `TimerService.cs:139-143`: null `LastFiredAt` fires within 30 s (stability F8). `:52,152-156`: `_messageCountAtLastFire` empty after restart, never pruned.
- `TimerManagementService.cs:184-185`: rename has no duplicate-name check.
- `EventResponseService.cs:59-77`: Delete re-seeds the row; GET seeds inside `ListAsync` (race). Move seed to onboarding.
- `CommandService.cs:113` + `ChannelRegistry.cs:430-436`: no alias collision check.
- `ChatMessageHandler.cs:685-715`: chat triggers have no order; a cooling trigger `return`s and blocks the rest (`:692-694`). Add order, `continue` on cooldown.

### B2. Rewards, economy, games, giveaways
- `RewardDtos.cs:76`: `Response` missing from `UpdateRewardRequest` (`:93-113`); `ActionType`/`ActionSettings` (`:83-84,105-106`) stored, no consumer.
- `EconomyLeaderboardService.cs:198` stores the numeric Twitch id as `DisplayNameSnapshot`.
- `LiveGameEngine.cs:462-484`: settlement failure marks Settled, stakes not refunded. `:319-321` joiner who cannot pay dropped silently. `LiveGameRunner.cs:63-75`: throwing tick loops forever, blocks new rounds.
- `Giveaway.cs:71`: `ClosesAt` never assigned, no auto-close. `GiveawayDtos.cs:47-48,53`: eligibility/weighting/prize pipeline not settable. No endpoint lists entries.
- `SavingsJarsController.cs:36-150`: no update/delete for jars.

### B3. Moderation, chat, community
- Built, no consumer: AutoMod settings (`ITwitchModerationApi.cs:377,383`), held-message check/manage (`:362,369`), clear chat (`:232`), add/remove moderator (`ITwitchModeratorsApi.cs:33,40`; VIP has endpoints `CommunityController.cs:914,929`).
- `AutoModerationEngine.cs:46-92` supports per-filter action/duration/regex/exempt roles; DTO `ModerationDtos.cs:172-181` carries only flags + thresholds.
- `AutoModerationEngine.cs:243-265`: empty allow-list + link filter blocks every link. `:267-286`: invalid regex falls back to substring.
- `ModerationController.cs:1084-1091`: stats count with `Contains("ban")`, double-counts unban/automod.
- `CommunityController.cs:815`: ban sends a canned reason, no timeout option.

### B4. Music, song requests
- `MusicService.cs:415,170`: `AddToQueueAsync` bool discarded, viewer told "Added" when nothing queued. `SpotifyMusicProvider.cs:1486-1515`: NO_ACTIVE_DEVICE swallowed. `:271-294`: auth failure returns `[]` = "No tracks found".
- No route serves `/sr/@{login}` (SPA fallback `Program.cs:878`). Build the page or drop the link.
- `MusicConfigDtos.cs:16-24`: no cost, max-duration, per-user-cooldown.
- `MusicStatePollingService.cs:64,141`: 1 s serial tick over all channels.
- `PublicSongRequestController.cs:30` uses the shared `api` rate-limit policy (spec: `public-sr`). `:96` `RequestedBy` is free text and the fair-queue key.

### B5. Overlay and widget setup
- `WidgetService.cs:1224`: one channel-wide `OverlayToken` in every URL; rotation kills all sources, no grace (`OverlayHub.cs:55`). Wanted: per-widget rotatable tokens.
- No connected/last-seen (`OverlayHub.cs:66,114`; `WidgetConnectedEvent` never raised). `OverlaySdkController.cs:105-125`: rejected handshake = blank overlay, silent retry; re-join does `location.reload()`.
- `WidgetSettingsSchemaDtos.cs:38-49`: no asset/sound/font field types.
- `ChannelAssetService.cs:23-24`: 8 MB / 64 MB limits never shown.
- `OverlayHub.cs:26,72-73`: one widget per connection (second join orphans first); `:48,55` token in query string, full scan, no throttle.

### B6. Onboarding, settings, integrations
- `ChannelService.cs:306`: the "auto-join" toggle writes `Channel.Enabled`, the master kill switch (`ChannelRepository.cs:32`, `*ReconcileService.cs:81-82`, `BotModGrantOnBotAuthorizedHandler.cs:53`). Give it its own column.
- `ChannelService.cs:308`: `User.Timezone` never read. `:304`: `Channel.Language` never consumed, overwritten at onboarding (`ChannelInfoSeedOnOnboardingHandler.cs:85-88`).
- `SetupWizardDtos.cs:88-91`: client secret optional, copy says generate one.
- No action-required / notification centre; needs-reauth shows only on Integrations.

### B7. Runtime stability
- `WebSocketEventSubTransport.cs:451-453,546-547`: clean close reconnects with zero delay; 4003/4004 spins. Backoff on every re-entry.
- `TwitchEventSubHostedService.cs:914-919`: `ReconnectAsync` restarts only the bot session; broadcaster sessions stay dead.
- `Program.cs:152-170,774-777`: no SignalR backplane. `ChannelRegistry.cs:29,118-210` process-local cache; `IEventBus` in-process (`DependencyInjection.cs:787-790`). `WithStatefulReconnect` appears only in a doc comment (`ApiSignalRExtensions.cs:84`): check.
- OAuth refresh has no per-connection lock (`TwitchAuthService.cs:251-262`, `KickAccessTokenProvider.cs:124-134`, `YouTubeAccessTokenProvider.cs:78-83`); Twitch rotates refresh tokens, so races give `invalid_grant` (`IntegrationTokenVault.cs:230-244`). `TokenRefreshService.cs:35-44` Twitch-only, first tick after 30 min.
- Four workers spin without backoff when the tick throws: `YouTubeLiveChatPollWorker.cs:83-96`, `ScheduledPipelineExpiryService.cs:50-58`, `TimerService.cs:75-83`, `RedemptionTimerExpiryService.cs:49-60`.
- `DependencyInjection.cs:806-807` sync Redis `Connect`; `Program.cs:487-495` health check builds a multiplexer per probe.
- `UnitOfWork.cs:25-26` nested `BeginTransactionAsync` orphans the outer one. `DatabaseHealthCheck.cs` dead, Npgsql-hardcoded.

## Part C — multi-platform

- C0: `UserIdentityService.cs:152-158` `LinkAsync` returns `IDENTITY_ALREADY_LINKED` (absorption unbuilt); `IViewerMergeParticipant` has no occurrence; `ViewerRowAbsorbedEvent` (`UserIdentityEvents.cs:48`) no publisher. Entities keep `ViewerTwitchUserId`/`SubjectTwitchUserId` with no provider column (`CurrencyAccount.cs:25`, `UserTrustScore.cs:31`, `GiveawayEntry.cs:31`, `LeaderboardSnapshot.cs:27`). `Domain/Platform/Enums/PlatformType.cs:14` is a dead second platform enum. Fix: build link + absorption; rename to `*ExternalUserId + *Provider`; delete `PlatformType`.
- C1: commands, timers, event responses and moderation are per-tenant and origin-blind (`ChatPlatformRouter.cs:119-129`, `TimerService.cs:103-108`, `SubscriptionTranslators.cs:19-26`: Twitch vocabulary only). Go-live form: YouTube rejects category/tags (`StreamController.cs:220-364`, `YouTubePlatformApi.cs:51,62`). Viewer count Twitch only (`StreamStatusPollingService.cs:104-143`).
- C3 YouTube: `YouTubeLiveChatClient.cs:61` maps every 403 to `MISSING_SCOPE`; `:428` `MapMessage` ignores `snippet.type`; `:51` `maxResults=1`; `:178` >200 chars fails closed. `YouTubeLiveChatPollWorker.cs:50,150` flat retry; `:60` per-process poll state; `:386` `UserLogin` = lowercased display name. `ChannelOnlineHandler.cs:115`, `TimerService.cs:96`, `ChatMessageHandler.cs:121`: `IsLive` only from Twitch. No YouTube translators for super chat, membership, gifting. `YouTubeChatPlatform.cs:127` unban is a log-only no-op. `ChatPlatformRouter.cs:127` fallback can run YouTube moderation on Twitch. `SystemController.cs:159` calls credentials "optional". `StreamStatusPollingService.cs:105` never reads `concurrentViewers`. Not re-verified.
- C4: X is login only (`TwitterLoginProvider.cs:30`; decided D3: sibling platform later). No cross-post or announcement-target registry.
- C5 viewer persona: `GdprController.cs:29-30` and `AuthController.cs:120-276` identity link/unlink endpoints, `TtsConfigController.cs:362-403` `me/voice`, `CommunityController.cs:948` `me/standing` exist; the Vue dashboard needs a viewer surface (check). No viewer giveaway-entry endpoint (`GiveawaysController.cs:46-167`).
- C6 moderator of many channels: `ChannelsController.cs:166-314` moderated-channel discovery is Twitch only. `ManagementRoleReconcileService.cs:80-83` walks `Enabled && IsOnboarded` only; dead token skipped silently (`:93-94`). No multi-channel moderator spec in `moderation.md`/`stream-admin.md`. Owner decision: spec the persona first.
- C7: no `!songhistory` builtin; no played-track history exists.

## Part D — platform admin (not re-verified)
- `PlatformIamService.cs:171-236,324-371` assign/revoke/create/deactivate write no `IamAuditLog` row. `:106-169` create non-transactional. `:163/:66` acting principal `Guid.Empty` on self-host. `:335` last `iam:manage` holder can be removed. Helper duplicated in `PlatformAdminController.cs:186-191` and `PlatformIamController.cs:145-152`.
- `IamCatalogSeeder.cs:101` billing role read-only; `AdminBillingController.cs:55-86` gates on `iam:manage`; `billing:refund` never enforced. `ComplianceController.cs:42` gated on `tenant:access`.
- `IamAccessEvaluatedEvent` (`PlatformIamService.cs:79`) and `TenantAccessGrantedEvent` (`PlatformAdminService.cs:250`) have no consumer. `FeatureFlagAdminService.cs:87,136,161` flag changes unaudited.
- `UserIdentityService.cs:308` `MergeIdentitiesAsync` has no call site. `PlatformAdminService.cs:288-291`: operator ends only own grant; `:50,54,97` + `AdminService.cs:79` no `IgnoreQueryFilters`. `AdminService.cs:63` status hardcoded `"healthy"`, `:89,175` counts `0`. No rate limiting on admin controllers.
- Support access grants no channel-plane capability (`RoleResolver.cs:107-191`); impersonation needs no open support session.
- System content is code-seeded; no system-level command/pipeline presets; `Widget.cs:25-65` has no `IsSystem`.

## Part E — other surfaces (not re-verified)
- E1: hype train, goals, charity, guest star built server-side with no dashboard consumer. `EventStoreController.cs`: no list/query. Webcal built (`LiveOpsController.cs:433`), no client.
- E2: `GetNext` (`MediaShareController.cs:78`) has no consumer; `MediaShareSubmittedEvent`/`PlaybackChangedEvent` no handler. `SoundClipOverlayNotifierAdapter.cs:34-38` passes null handle. VTS: no probe (`VtsController.cs`).
- E3: `OutboundWebhookDispatcher.cs:277` backoff uncapped, no jitter; `:144,63-64` delivery inline on the bus thread; `WebhookRetryProcessor.cs:43-47` ignores Result. `CustomDataPollService.cs:143-223` failures log-only, no auto-disable. `FederationOptInService.cs:47-79` unvalidated. `ScriptHostBridge.cs:96` unwired capability returns null.
- E4: `SupporterUserId=null` always (`SupporterIngestService.cs:110`, `SupporterEconomyRewardHandler.cs:50`), `Units:1`; status never resets (`:124`). `PickListService.cs:289` no anti-repeat. `UsageQuotaExceededEvent`/`SubscriptionTierChangedEvent` no consumers; `free` tier seeds zero limits.
- E5: `/health/version` always 1.0.0.0; `/health/ready` ignores migrations + EventSub; no rollback or backup verb; nothing prints the saas-restriction notice at boot.
- E6 security: `Program.cs:256-265` hardcodes HS256, no `ValidAlgorithms`; 7 controllers bypass `BaseController` (`DiscordInteractionsController`, `InboundWebhookController`, `OAuthRelayController`, `OverlayHost`, `OverlaySdk`, `OverlayVueRuntime`, `ObsBridgeHost`); `sid` never checked; `AuthController.cs:552` refresh token in URL fragment, `:1079` custody by `?client=`; no CSP/HSTS; `SystemCredentialsProvider.cs:50` key rotation blanks secrets silently. Contract: 157/617 operations without response schema. Keep the HtmlSanitizer/AngleSharp CVE pins.

Remediation order: see `SHORTCOMINGS-EXECUTION-PLAN.md` (B4/A2 music, B7 runtime, A1, TTS slice, form infrastructure, A6 Discord, B1, B3, B2, B5, B6).
