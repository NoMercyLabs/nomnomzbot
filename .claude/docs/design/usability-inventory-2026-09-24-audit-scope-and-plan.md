# Usability + stability inventory (2026-09-24) — open findings

Owner ask (2026-09-24): inventory every unfinished or half-broken surface so the bot is usable by anyone (words in `owner-words.md`). Trimmed 2026-12-13: client (`app/`, Kotlin) findings are gone with the KMP app; server findings re-checked in code are removed when fixed. What remains is lane-reported 2026-09-24 at `file:line` unless marked VERIFIED, and not re-checked since. Slice ids (V-A*, V-B*) are referenced by the execution plan.

Fixed since (proof): un-onboarded moderator tenants (`Identity/AuthService.cs:570` `ChannelOnboardingWriter.OnboardAsync`, backfill `Content/Identity/ChannelOnboardingBackfillSeeder.cs`, also covers PlatformConnection per login); `PermissionChangedEvent` published (`Identity/PermissionService.cs:174`, handler `PermissionChangedBroadcastHandler.cs`); AutoMod `link_filter`/`caps_filter` keys accepted (`AutoModerationHandler.cs:102-103`); widget settings reach OBS (`SendSettingsChangedAsync` caller `WidgetBuildLifecycleHandler.cs:33`); Vue compiler semaphore leak (`JintVueSfcCompiler.cs:115-118`); music and YouTube pollers lease-gated (`MusicStatePollingServiceTests.cs:776`, `YouTubeLiveChatPollWorkerTests.cs:189`); numeric-string params (`ActionDefinition.GetNumber`); public song-request spam check (`68624fd50`).

## V-A1 Impersonation keeps the admin's identity
Rule (owner, 2026-09-26): while acting, the only trace of the admin is the Exit button; channel list, role, nav, profile, accent, home, data, hub feed, saved routes, reauth prompts and inbox are the target's. Done when: acting as a non-moderator of the admin's channel renders their channel list, home and hub feed; Exit revokes the grant (row plus `ImpersonationEndedEvent`) and returns to Admin. Owed: live proof on the dev box. Server proof test: `ActAsIdentitySwapTests`.

## V-A2 Moderator-of-many (server items)
- `channel.moderator.remove` only logs (`RoleBroadcastHandlers.cs:170-220`); no grant on `.add`; a de-modded user keeps Moderator up to 10 min, forever if the channel token is dead.
- Roster (`ChannelService.cs:201-228`) built from ownership + legacy `ChannelModerators` + Twitch, never `ChannelMemberships`; label hardcoded; tenant filter (:203) makes it differ by active channel.
- `EnterModeratedChannel` (`ChannelsController.cs:284-291`) overwrites Editor/LeadModerator with Moderator; entering is gated by `dashboard:read` on the current channel (:225).
- Gate-1/Gate-2 denials return an empty 403 (`ActionAuthorizationHandler.cs:41-46`, `TenantResolutionMiddleware.cs:116`): the client can only say "no permission". Fix: typed 403 problem body.
- `ChannelSummaryDto` has no onboarded/bot-installed flag (`ChannelDtos.cs:38-49`).
- `GET /channels` makes a live Helix call plus membership writes per call; only the first 100 moderated channels read (`ChannelsController.cs:88,184,246`); Helix failure gives an empty list with no reason.
- `EnsureModeratedTenantAsync` (`ChannelService.cs:576-581`) returns soft-deleted/suspended tenants.

## V-A3 Viewer usability (server items)
- Dashboard and public song request skip the min-trust gate and requester id (`MusicController.cs:171-196`, `PublicSongRequestController.cs:122` passes `requesterRoleLevel: 0`, `MusicService.cs:517-524`); the public page keys per-user limits on the typed name.
- Leaderboard rows: `DisplayName` = raw Twitch numeric id (`EconomyLeaderboardService.cs:148-203`).
- `WatchHours`/`CommandsUsed` always 0 (`UserService.cs:303-307`): fake tiles, show real or remove.
- 18+ game consent has no viewer UI, so 18+ games always fail (`GameService.cs:214-217`).
- Chat: giveaway keyword entry never replies (`GiveawayKeywordListener.cs:108-118`); cooldown reply has no time left (`ChatMessageHandler.cs:749-755`); no built-in points command; `!sr` gives no position; `!queue` shows 5 with no "yours"; viewer replies not localised (`BuiltinResponseComposer` has no language parameter).
- Public `/sr/@name` and `/sr/{token}` page unbuilt: no route serves it; the SPA fallback (`Program.cs:1010`) answers any unknown path with the dashboard, so a dead link never looks dead (V-A5).

## V-A4 Twitch scopes asked for too late (VERIFIED 2026-09-24; still open: `FeatureService.cs:159,268` store `RequiredScopes` as metadata only)
Owner: scopes must be asked "when being enabled so it's there when needed". Fix, one slice: (1) enabling a feature compares `RequiredScopes` with the granted set; if missing, return typed `SCOPES_REQUIRED` with the exact list and do not flip the flag; the client runs the additive re-grant and then flips; same check for commands/actions tagged `[RequiresTwitchScope]`. (2) A Helix 401/403 maps to `missing_scope` only when the body says so (`TwitchHelixTransport.cs:389-391` publishes `TwitchHelixReauthRequiredEvent` on every 401); record once per channel+scope. (3) Replace the reauth prompt with an action-required item naming feature and scope. (4) On login, diff granted vs required-by-enabled-features. Done when: enabling with a missing scope keeps the toggle off and opens the grant flow; a test proves `ToggleFeatureAsync` refuses without the scope.

## V-A5 Links that lead nowhere
Build the public `/sr/@login` page on `PublicSongRequestController`; add a public channel page route or drop the link; add a test that walks every URL the app or a chat reply builds and asserts a non-fallback route serves it (SPA fallback must not answer `/sr/*` or documented public paths). The "streamer channel" link the owner saw is not located yet: click every link on every screen.

## V-A6 No hoops (standing rule)
A picker for a related object always offers "create new" inline, saves, and selects it; the draft survives the detour. Instances owed: command/trigger/timer/event response/reward/custom event to pipeline binding (no inline new pipeline); pipeline step pickers for sound clip, asset, reward, Discord channel/role, OBS scene, VTS model, game; alert/widget sound and image (must be uploaded on Assets first); giveaway currency cost; store item and reward pipeline; role permit and add moderator by raw id; Discord rule guild; song block-list raw URI; manual add by typed name. One shared "create inline" affordance on the picker primitive, then each picker adopts it.

## B2 Automation authoring
- Typed values: `ActionDefinition.GetInt` (`Application/Abstractions/Pipeline/ActionDefinition.cs:66-72`) still returns the default for a non-number (shoutout tts/cooldown, raid window, stop_sound all, VTS tint, OBS duration). Fix: coerce numeric strings like `GetNumber`.
- `ResourceId` has no resource type, so OBS/VTS/game/Discord/role fields are raw text; option providers for DiscordChannel/Role/Reward/Asset have no field using them; `POST pipelines/validate` never called; template helper omits step-produced variables.
- Commands: `UserCooldownSeconds` not enforced on custom commands (`ChannelRegistry.cs:511-512`); regex not compile-checked on save, no tester, no capture groups (`CommandService.cs:83-97`, `ChatMessageHandler.cs:611`); missing/disabled pipeline is a silent no-reply (`ChatMessageHandler.cs:416-487`); `PipelineId` cannot be cleared.
- Triggers: permission by badges only (`ChatMessageHandler.cs:1048-1073`); overlap order random, no priority; disabled pipeline still runs (`ChannelRegistry.cs:354-363`).
- Timers: "live" means bot connected, no stream-online option (`TimerService.cs:103-104`); min-chat-lines baseline in memory (:167-170).
- Event responses: poll/prediction/hype_train/goal/charity/channel.update/vip/shoutout.receive subscribed but no trigger (`BotLifecycleService.cs:52-108` vs `EventResponsePresetCatalog.cs`). Custom events cannot bind a pipeline (`CustomDataTriggerHandler.cs:51-62`); voice triggers only feed widgets (`VoiceTriggerWidgetEventHandler.cs:36`).
- Code scripts: Save and Compile publishes immediately; no "it fired / failed" feedback for triggers, timers, responses.

## B3 Economy, games, giveaways, rewards
- VERIFIED: catalog purchase takes currency and runs nothing: `CatalogService.cs:456` publishes `CatalogItemPurchasedEvent`; no `IEventHandler<CatalogItemPurchasedEvent>` found 2026-12-13. Fix: run the item pipeline, refund on failure.
- VERIFIED: watch-time earning never pays: `ApplyWatchTimeBatchAsync` (`CurrencyEarningService.cs:171`) has no caller outside tests (2026-12-13), while onboarding seeds an enabled watch-time rule.
- Chat earning role scale 0/1/2/3/5 vs rules 0/2/4/10/40 (`ChatEarningHandler.cs:83-95`): sub-only rules pay VIPs, mod rules never pay. Not re-checked.
- Gift-sub/resub earn nothing (`EngagementEarningHandler.cs:32-35`); no live-only or tier multiplier.
- Games: default seeding all-or-nothing, older channels lack drop_game/raffle/heist/crash (`GameService.cs:91-96`); `WinChancePercent ?? 0` makes duel/play_game always lose (:303-307); HouseEdge never read; 18+ consent has no grant UI (`GamesController.cs:131-149`).
- Giveaways: `GiveawayDrawnEvent`/`GiveawayOpenedEvent` have no handler, chat never told keyword or winner (`GiveawayService.cs:482-493`); first 100 entries only.
- Rewards: pipeline throw leaves redemption unfulfilled with no refund (`RewardRedeemedHandler.cs:243-250`); `AutomaticRewardRedeemedEvent` never published; queue first 25 only.
- Chat polls close only on next vote/list (`ChatPollService.cs:255-269`); no poll events. Unconsumed: `JarGoalReached`, `QuoteAdded`, `GamePlayed`, `SavingsJarInviteSent`; `CaptureSnapshotAsync` never called; no chat `!buy`/`!shop`/`!jar`; hardcoded English in `GameBuiltins`/`QuoteBuiltin`/`EconomyController`/`ScheduleController`.

## B4 Moderation, chat, community, analytics
- Bans list reads the local `community/bans` table, not Helix; unban never removes the row; Helix `GET moderation/bans` has no callers.
- Profile ban/unban bypass `ModerationService` (no mod-log, no attribution, broadcaster token): `CommunityController.cs:861-966`. Two separate moderator-notes stores.
- Delete fallback reports success blindly (`ChatController.cs:448-451`); trust picker writes a key nothing enforces (`CommunityController.cs:820-852`); `ChannelAnalyticsDailyProjection.cs:120-125` double-counts a gift bomb; failed follower/sub count shows 0 (`DashboardController.cs:112,125`).
- Analytics: fixed 30 days UTC, no range/metric picker. Moderators added by raw Twitch id; deny sends a null note. Never called: `community/stats`, `moderation/bans` GET/DELETE.

## B5 Music, TTS, media share, VTS
- Spotify token refresh POST never sets `SpotifyRequestTags`, so it shares the `Guid.Empty` partition (`SpotifyMusicProvider.cs:1616`). `ChannelSpotifyCredentialsService.SetAsync` swaps the client id without invalidating a connection minted under another app (`:48-87`).
- `!sr` races: in-flight check not atomic with push (`MusicService.cs:756-834`; pushes the new entry, not the head); `RemoveThrough` drops everything ahead of the started track (`SongRequestQueueReconciler.cs:68`); remove/promote/ban/`!wrongsong` act on stale list positions (`MusicService.cs:1248-1357`, `SongWrongAction.cs:75-131`): address entries by code; search has no `market=from_token` (`SpotifyMusicProvider.cs:312-313`). Instrumentation for wrong-track reports still wanted: `SearchAsync` logs nothing on success; "Queued track" logs no query or message id.
- Duplicate reply always says "someone" (`MusicService.cs:1951-2002`); `RequesterUserId` hardcoded null (:713); Cost/RequesterUserId not persisted (`SongRequestQueuePersistence.cs:116-130`); trust score unused by SR.
- TTS overlay test/skip/pause return 200 with no presence check (`TtsConfigController.cs:100-191`). Media share: cost charged before save, no refund; queue count not atomic (`MediaShareService.cs:119-182`). VTS model/expression are free text (`VtsActions.cs:131,193`).

## B6 Widgets, overlays, alerts, bundles, assets
- VERIFIED: alerts fire twice: the SDK's `Event` case feeds the generic overlay stream (payload a JSON string) into the same handlers as `WidgetEvent` (`OverlaySdkController.cs:375`, `OverlayAlertBroadcast.cs:65-69`). Not re-checked.
- Alert queue: queued with no overlay stays queued forever, no drain/skip/replay/pause (`AlertQueueService.cs:97-109`); every event kind enters the 100-cap queue (`OverlayAlertBroadcast.cs:74`); replay capture polluted by progress/test events (`WidgetAlertHandlers.cs:96`).
- Test button samples use the old shape (`WidgetTestEventController.cs:163-195`); with no widgetId it fires at every widget. `OverlayUrl` from `EventResponsesController`/`TtsConfigController` lacks the origin rewrite (loopback URL).
- `voice_trigger` offered but not in default subscriptions; no alert card for hype_train/shoutout/vip/mod; one template for all events, hardcoded English.
- Host page compares widgetId as raw Guid, so a ULID shows "not live" (`OverlayHostController.cs:73-75`); CSP blocks Google Fonts and self-hosted fonts (:144,150); vanilla page has no CSP.
- Bundles: export takes max `VersionNumber` not `ActiveVersionId`, drops `FilesJson` (`BundleExportService.cs:297-300`); import ignores the `CompileAsync` result (`BundleImportService.cs:931`).
- Assets: no video/font formats (`ChannelAssetService.cs:116-119`); name = filename stem, silent replace can change kind; no paging; used-by check scans dead versions and misses Settings/event responses.

## B7 Runtime stability
- Every token refresh re-subscribes the whole topic set inline (`EventSubResubscribeOnTokenRefreshedHandler.cs:57`); every non-2xx Helix response logs Warning (`TwitchHelixTransport.cs:393`).
- VERIFIED 2026-09-24: blue/green tug-of-war: the losing colour's welcome runs `CleanupOwnerStaleSubsAsync` (now `TwitchEventSubHostedService.cs:2949`), deleting rows whose `SessionId != mine`. Re-check that `BotLifecycleService` and `SubscribeAsync` are leader-gated.
- Still without lease: `StreamStatusPolling` (double journal), token refresh sweeps (in-process gate only), Kick/reconcile workers. `ChannelRegistryBootstrap` and `SongRequestQueueRestore` are leased but guard per-process state, so the loser never restores. Advisory-lock lease has no keepalive (`PostgresRunOnceGuard.cs`).
- Polly telemetry: no `SeverityProvider`, no Serilog override, so every retry/timeout logs WRN/ERR with stack traces (`ResiliencePolicies.cs`, `appsettings.json:4-10`).
- `EventSubConnectedEventHandler` clears needs_reauth on any welcome, so status oscillates. YouTube token provider has no needs_reauth short-circuit; all providers count 5xx/429 toward the 3-strike; `DECRYPT_FAILED` leaves the connection Connected (`IntegrationTokenVault.cs:369-375`).
- `TenantAccessGrantExpiryService.cs:49-63`: delay inside try, hot-spin on error. `MessageAutoModdedEvent` handled but never published.

## B8 Integrations, Discord, webhooks, admin
- VERIFIED: the Integrations bot row hit the platform bot endpoints (status needed IamManage, Disconnect = `DELETE auth/twitch/bot`, the deployment-wide bot); channel endpoints exist at `ChannelBotController.cs:217-233`. Switch the Vue client's Connect to the channel route.
- BYOC for YouTube/Discord/Kick writes the deployment slot (`SystemController.cs:396-460`): 403 for streamers, silent global swap for admins, no validation; only Spotify has a per-channel endpoint.
- Twitch is absent from the status list (`OAuthProviderRegistry.cs:31-40`), so a revoked login never shows; same for Patreon/Shopify/TreatStream. Federation page needs AuditRead but shows for every broadcaster; gateway/signer have no callers; six events have no consumer.
- Discord live-role config has no create endpoint or UI (`DiscordLiveRoleService.cs:48`); card says Connected with `NeedsReauth=false` hardcoded (`IntegrationOAuthService.cs:458-468`); no real test send; guild events unconsumed.
- YouTube missing-permission/quota only logs, never needs_reauth (`YouTubeLiveChatPollWorker.cs:229-242`). `IntegrationNeedsReauthEvent` has no consumer; `expired` status never written.
- Admin: quota overrides, remigrate, erase, export, rotate-encryption-key have no UI (`PlatformAdminController.cs:235-361`, `AdminController.cs:367`); Providers tab lists twitter/spotify slots nothing reads.
- Webhooks: rejected inbound not stored (`InboundWebhookDispatcher.cs:182`); outbound rows lack last delivery/failure; auto-disable never reaches the inbox. Inbox titles built around raw provider keys (`ActionRequiredInboxService.cs:228-232`).
- Admin plane owed: platform sound clips admin UI and audio swap on template update; GDPR console retry of a failed erasure from the Safety tab; announcements-to-tenants surface (not found); OBS/VTS admin presets; automation/IPC keys tab; actionable-error live proof (bot-not-moderator) on the dev box; publish the SDK types as a versioned npm package built by CI from `SdkTypeEmitter` (S-SDK-NPM); wire `GET /sdk/event-catalog` into an editor docs panel (S-SDK-DOCS-ATLAS).

## Security note
The legacy channel-wide overlay token is still a fallback in `WidgetService.ResolveOverlayTokenScopeAsync` (`WidgetService.cs:1601-1635`).

## Fix order (open items, severity first)
1. Security and integrity: V-A3 song-request min-trust gate.
2. Runtime: leader gates on BotLifecycle/Subscribe, leases for the remaining workers; needs_reauth truth (clear only on authenticated success, only `invalid_grant` counts, `DECRYPT_FAILED` distinct); V-A4 scopes at enable time.
3. Silent never-worked features: B3 catalog purchase, watch-time earning, chat-earning scale, giveaway announce, game seeding and `WinChance ?? 0`; B2 typed params; B6 double alert; B8 Integrations bot row.
4. `!sr` instrumentation and atomic in-flight claim; address queue entries by code.
5. Moderator-of-many and viewer flows (V-A2, V-A3, V-A5).
6. Form infrastructure: resource-typed `ResourceId` with option providers and the V-A6 inline-create affordance; typed 403 body; per-provider BYOC per channel; alerts page test/URL/queue controls; remaining raw-text and paging items.

Checked clean: impersonation JWT, tenant middleware fallback, audit rows, channel-list scoping, en/nl key parity, EventBus handler isolation, cooldown singleton, chat de-dup, bundle cache busting.
