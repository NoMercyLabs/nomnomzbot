# Findings ledger — 2026-09-24 inventory (open findings, one line each)

Companion to `usability-inventory-2026-09-24-audit-scope-and-plan.md` (verified root causes + the
ORDER, Part C). Each line is a checkbox: tick when its fix is committed and proven on the rendered
dashboard, then delete it (tracker = remaining work only). **VERIFIED** = re-read at the lines by the
orchestrator; everything else is lane-reported at `file:line`. Findings that only described the removed
KMP app (Kotlin screens, 2026-10-21) are deleted; mixed findings keep their server half, and the client
half is a gap to re-check in `dashboard/src` (Vue).

Paths: `srv/` = `server/src/`.
Tags: `SEC` security · `TRUTH` fake/unenforced state shown · `RESULT` Result/bool ignored · `I18N`
hardcoded user-facing text · `VAR` `var` in C# · `FEEDBACK` no confirmation / failure→empty / dialog
closes early · `RAW` raw text where a control belongs · `HOOPS` must leave the form to create a related
thing · `PAGE` hardcoded cap, no pager · `DEAD` built but unreachable, or event with no consumer/publisher
· `PERF` cost that grows with channel age.

Owed (sweeps not yet done):
- L4/L5/L6/L8/L9/L10/L11 per-area uncapped sweeps; L5b Result/bool-ignored sweep of Timers/EventResponses/CustomEvents controllers; ChatTriggers pickers.
- L8b: TtsConfigController.cs, ObsController.cs, SongRequestsController internals, VtsControlService/VtsPluginAuthorizer, MediaShareService.
- L10b: Discord, Webhooks in/out, Federation, provider cards (scope/BYOC), inbox fix-it pass, System*/PlatformAdmin*.
- L11b: provider client methods with zero callers; singleton-captures-scoped-DbContext; per-tick Warning+ logs; the full 235-event publish/handle matrix.
- L16: per-entity "saved but never read" config sweep; surface-only test sample; Helix/EventSub coverage diff against the official reference.
- L17: tools/streamdeck diff against the current `automation/v1/music/*` routes.

---

## L2 · Moderator of another channel

- [ ] `TRUTH` srv AuthService.cs:363-382 + ChannelService.cs:593 + BotLifecycleService.cs:194-201 — moderator-mode tenant `IsOnboarded=false`; owner login reuses it, never promotes; no PlatformConnection; lifecycle unsubscribes it — promote on owner login; backfill 17 live rows. **VERIFIED, 17 rows live**
- [ ] AuthService.cs:369-382, 492-500 — any login with no owned channel INSTALLS the bot on that user's own channel unasked (onboarded, mod-join, defaults, 74 topics) — separate sign-in from install.
- [ ] `DEAD` srv Domain/Identity/Events/PermissionChangedEvent.cs:15 — never published; `ManagementRoleChangedEvent`/`PermitGranted`/`PermitRevoked` unhandled → live role re-resolve in the dashboard dead — bridge; target the user.
- [ ] srv Api/Hubs/Broadcasters/RoleBroadcastHandlers.cs:170-220 — `channel.moderator.remove` only logs; no grant on `.add` — set/remove TwitchBadge memberships + push.
- [ ] `TRUTH` srv ChannelService.cs:201-205, 226 — roster ignores ChannelMemberships; role hardcoded broadcaster/moderator; Editors/LeadMods/permits invisible; no-membership channels say "moderator" — union memberships + permits; real role.
- [ ] ChannelsController.cs:126 vs ChannelService.cs:204 — lazy grant filters `IsOnboarded`, roster does not → listed with no membership, listed twice — grant on any moderated tenant; dedupe.
- [ ] ChannelsController.cs:284-291 + MembershipService.cs:104-107 — Enter overwrites Editor/LeadModerator with Moderator — insert only when absent.
- [ ] ChannelService.cs:576-581 — returns soft-deleted/suspended tenants → switcher selects a tenant Gate 1 refuses — restore or refuse, typed reason.
- [ ] ChannelsController.cs:225 — Enter gated by `dashboard:read` on the CURRENT channel — drop the gate; surface failures in the switcher.
- [ ] `FEEDBACK` srv Api/Authorization/ActionAuthorizationHandler.cs:41-46 + TenantResolutionMiddleware.cs:116 — denials are an empty 403 — problem body: action key, required, resolved, reason.
- [ ] `TRUTH` srv Application/Identity/Dtos/ChannelDtos.cs:38-49 — no onboarded/bot-installed flag → full sidebar with inert pages — flag + badge + explain/disable.
- [ ] `PERF` ChannelsController.cs:84-99 — every `GET /channels` = Helix call + writes, per navigation — cache per user; `primaryChannel` reads the roster.
- [ ] `PAGE` ChannelsController.cs:88,184,246 — first 100 moderated channels only; Helix failure → empty (:185-187).
- [ ] ChannelService.cs:203 — roster built through the tenant filter → differs by active channel.
- [ ] `RESULT` ChannelsController.cs:284-291 — `SetManagementRoleAsync` Result ignored → 200 "moderator" on failure.
- [ ] `RESULT` ChannelsController.cs:153-160 — `EnsureModeratorMembershipsAsync` ignores each Result, nothing logged.
- [ ] `TRUTH` ChannelsController.cs:293-303 — Enter returns `isLive=false`, null avatar/colour into the roster.
- [ ] `FEEDBACK` ChannelsController.cs:242-253 — always "You do not moderate this channel" even for no-token / Helix failure.
- [ ] `FEEDBACK` DashboardHub.cs:128-129, 247-256 — bare "Access denied" for Gate 1 and Gate 2.
- [ ] TenantResolutionMiddleware.cs:26-30 — class doc contradicts Gate-1 relaxation (ChannelAccessService.cs:47-57).
- [ ] `TRUTH` ChannelService.cs:171 — `GetAllActiveAsync` hardcodes "broadcaster".
- [ ] ChannelService.cs:586-594 — moderator-mode tenant gets no PlatformConnection/Provider.
- [ ] ChannelsController.cs:551-566 — `ResetChannel` raw DbContext deletes in the controller, no audit/blast radius; `DeleteChannel` has both — move behind the same contract.

## L3 · Viewer (participant)

- [ ] `SEC` MusicController.cs:171-196 + PublicSongRequestController.cs:93-97 → MusicService.cs:517-524 — dashboard + public SR skip min-trust + requester id; public cap keyed on typed name.
- [ ] `TRUTH` EconomyLeaderboardService.cs:148-154,186,203 — `DisplayName` = raw Twitch id (page + LeaderboardBuiltin.cs:93).
- [ ] `TRUTH` UserService.cs:303-307 — `WatchHours`/`CommandsUsed` always 0; `MessageCount` cross-channel on a per-channel page.
- [ ] `DEAD` GameService.cs:214-217 — 18+ games always fail; consent routes only called from management — participant confirm step.
- [ ] `FEEDBACK` GiveawayKeywordListener.cs:108-118 — keyword entry never replies.
- [ ] `FEEDBACK` `I18N` ChatMessageHandler.cs:766-775 — the cooldown notice names no time left (CooldownManager.cs:54 exists) and its fallback text is an English literal.
- [ ] `I18N` BuiltinResponseComposer has no language parameter; SongRequestBuiltin, MusicBuiltins, GdprBuiltins:175-177 (raw enum), QuoteBuiltin, MusicService English.
- [ ] `DEAD` no built-in points/balance command.
- [ ] SongRequestBuiltin.cs:190-207 — `!sr` no position/wait; MusicBuiltins.cs:175-178 `!queue` 5 rows, no "yours".
- [ ] `DEAD` `/sr/@name`, `/sr/{token}` unserved; Program.cs:1010 SPA fallback answers any path. **VERIFIED** (same as L13 first item)
- [ ] quotes:read floor Moderator/VIP (ActionDefinitionSeeder.cs:434); no participant quotes page.
- [ ] UsersController.cs:156-157,172-173 — 401 for "not your data" → client treats as expired session — 403.
- [ ] `TRUTH` UserService.cs:279 — `TwitchUserId!` null for Kick-only viewer → counts 0.
- [ ] `FEEDBACK` GiveawayKeywordListener.cs:122-137 — winner claim marked Claimed with no reply.
- [ ] `I18N` PublicSongRequestController.cs:91,95,102; MusicController.cs:195; MusicService.cs:513,522,677-689,741 — English literals on public page + every SR refusal.

## L4 · Shell, navigation, settings, onboarding

- [ ] `TRUTH` SystemController.cs:127 — `configured` = "secret present" → a BYOC id without secret shows "shared client".
- [ ] BYOC card shown for every Broadcaster; 403 on SaaS; no revert-to-shared outside the wizard.
- [ ] `DEAD` ImportController.cs:45 — StreamElements import has no dashboard screen.
- [ ] Spec pages with no screen: participant "My Standing"/"My Data", icon-rail collapse (§2), global search.

## L5 · Automation authoring

- [ ] Pipeline action fields the palette never shows: send_message sender (SendMessageAction.cs:39-44), shoutout global_cooldown_minutes/tts/template (ShoutoutAction.cs:94-104), start_raid raid_window_seconds (StartRaidAction.cs:99), play_tts as (PlayTtsAction.cs:59), stop_sound all (StopSoundAction.cs:38), playlist_add message (PlaylistAddAction.cs:70), wait milliseconds (WaitAction.cs:38); require_tier min_tier Enum (RequireTierAction.cs:42-47) shown as text. Re-check in the Vue pipeline editor.
- [ ] `RAW` PipelineActionFieldDescriptor.cs:19-42 — `ResourceId` still has no resource type; only the eight `PickerKind`s and hand-matched keys render pickers. Still raw text: OBS scene/source/input/filter/transition/hotkey (ObsSceneActions.cs:29-148, ObsAudioMediaActions.cs:30-237; lists exist at ObsController.cs:65-80), vts hotkey (VtsActions.cs:162), game_type (PlayGameAction.cs:37, LiveGamePipelineActions.cs:36), discord trigger_type (SendDiscordNotificationAction.cs:39), permit/unpermit role_or_capability (PermitAction.cs:50), playlist_id and track_uri (PlaylistAddAction.cs:60-66), message_id (DeleteMessageAction.cs:30).
- [ ] `DEAD` PipelinesController.cs:232-243 — `POST pipelines/validate` never called.
- [ ] CommandService.cs:83-97,200-215 — regex not compile-checked (ChatTriggerService.cs:208-221 does); bad pattern logged and skipped (ChannelRegistry.cs:496-503); no tester; no capture groups as args (ChatMessageHandler.cs:611-614).
- [ ] ChatMessageHandler.cs:416-425,~481-487 — missing/disabled pipeline → warning + no reply; no save-time rule.
- [ ] CommandService.cs:284-285 — PipelineId cannot be cleared (timers/triggers/responses accept Guid.Empty, TimerManagementService.cs:234-236).
- [ ] ChatMessageHandler.cs:1048-1053,1368 — trigger permission and `user.role` use badges only; commands use effective role (:335,:433) → permitted/badge-less Editors refused.
- [ ] IChannelRegistry.cs:168 + ChatMessageHandler.cs:1050-1073 — triggers in a ConcurrentDictionary, first match wins → random on overlap; no priority.
- [ ] ChannelRegistry.cs:354-363 — trigger bound to a disabled pipeline still runs (commands check :448-451).
- [ ] `TRUTH` TimerService.cs:103-104 + TimerDtos.cs — "live" = bot connected; timers post offline; no live-only.
- [ ] TimerService.cs:167-170 — min-chat-lines baseline in memory; resets on restart / lease move.
- [ ] `DEAD` BotLifecycleService.cs:52-108 vs EventResponsePresetCatalog.cs — poll, prediction, hype_train, goal, charity start/progress/stop, channel.update, vip add/remove, shoutout.receive subscribed but no trigger; HypeTrainEventHandler/PollEventHandler never call IEventResponseExecutor.
- [ ] `DEAD` CustomDataTriggerHandler.cs:51-62 + EventResponseDefaultsSeeder.cs:75 — custom events fire `custom.<name>` but no row can exist and no bind UI.
- [ ] `DEAD` VoiceTriggerDtos.cs + VoiceTriggerWidgetEventHandler.cs:36 — voice triggers only feed widgets; no pipeline/response hook; no CurrentCount reset.
- [ ] Code scripts: Save & Compile publishes immediately; test runs the published version; draft/publish endpoints exist unused.
- [ ] `FEEDBACK` CommandExecuted only bumps use count; failures ignored; triggers/timers/responses send no fire event → no "fired/failed" feedback anywhere.

## L6 · Rewards, economy, games, giveaways, quotes, polls

- [ ] `DEAD` CatalogService.cs:399-413 — no handler for `CatalogItemPurchasedEvent`; purchase takes currency, runs nothing (ICatalogService.cs:57 promises it) — run item.PipelineId; refund on failure. **VERIFIED**
- [ ] `TRUTH` ChatEarningHandler.cs:83-95 — role scale 0/1/2/3/5 vs rules 0/2/4/10/40 → sub-only pays VIPs, mod rules never pay — use ChatRole.Resolve(...).ToLevelValue() as ChatMessageHandler.cs:1408. **VERIFIED**
- [ ] `TRUTH` EconomyLeaderboardService.cs:154/199 — leaderboard names = raw ids.
- [ ] `DEAD` CurrencyEarningService.cs:170 — `ApplyWatchTimeBatchAsync` has no caller; onboarding seeds an enabled watch-time rule (EarningRuleSeedOnOnboardingHandler.cs:44). **VERIFIED**
- [ ] `DEAD` EngagementEarningHandler.cs:32-35 — only Follow/NewSub/Cheer/Raid earn; GiftSubscription rule seeded (:47) with no handler; resubs earn nothing.
- [ ] CurrencyEarningService.cs:27 — BonusConfig ignored server-side; chat earns offline — live-only flag + tier multipliers.
- [ ] GameService.cs:91-96 — default games seeded only when zero rows; channels seeded before 3b8ce9e3 (07-17) lack drop_game/raffle/heist/crash → GAME_NOT_CONFIGURED (LiveGameEngine.cs:77-81) — seed per missing type.
- [ ] `TRUTH` GameService.cs:303-307 — `WinChancePercent ?? 0` → duel (:54) and any play_game (PlayGameAction.cs:56-73) always lose; HouseEdgePercent saved (:170) never read.
- [ ] `DEAD` GamesController.cs:131-149 — 18+ consent grant has no dashboard UI/chat command (AgeConsentService.cs:71-86); no consent list.
- [ ] `DEAD` GiveawayService.cs:482-493 — `GiveawayDrawnEvent`/`GiveawayOpenedEvent` unhandled: no chat, overlay, hub, pipeline; claim window never prompted (GiveawayKeywordListener.cs:122-138).
- [ ] `DEAD` EconomyEvents.cs:139 JarGoalReached, QuoteAdded, GamePlayed, SavingsJarInviteSent — published, nothing acts (only analytics counts).
- [ ] `DEAD` AutomaticRewardRedeemedEvent.cs:22 + CustomPowerUpRedeemedEvent — never published; no `channel.channel_points_automatic_reward_redemption` translator.
- [ ] `TRUTH` RewardService.cs ~486-510 — Fulfil/Refund attempted for unowned rewards (IsManageable=false); Twitch rejects.
- [ ] RewardRedeemedHandler.cs:243-250 — pipeline throw → logged only; redemption unfulfilled, no refund, nothing shown; `Reward.Permission` (Reward.cs:30) stored, in no DTO, unenforced.
- [ ] ChatPollService.cs:255-269 — timed poll closes only on next vote/list; :103,:288-294 English; no poll events.
- [ ] QuoteBuiltin.cs:84-93 — no chat search (`!quote cheese` random); :217 ContextGame null; :142,:212,:223 English.
- [ ] `I18N` GameBuiltins.cs:117-121,:76 — English, bare numbers without currency name, "Economy → Games" instruction.
- [ ] GamePlayDto (EconomyDtos.cs:213-222) — no player name/game type → game history rows anonymous.
- [ ] EconomyLeaderboardService.cs:274-275, 161 — jar-scope boards always empty; `CaptureSnapshotAsync` never called.
- [ ] `DEAD` catalog purchase only from the participant dashboard; no !buy/!shop/!give/!jar; no purchase pipeline action.

## L7 · Moderation, chat, community, analytics, home

- [ ] `TRUTH` ModerationService.cs:690-827 vs AutoModerationHandler.cs:102-286 — saves `link_filter`/`caps_filter` + `whitelist`/`threshold` 70/`maxEmotes`; enforcer reads `links`/`caps` + `allowed_domains`/ratio 0.7/`max_emotes` → link/caps/whitelist never fire; emote limit always 10; summary says active. **VERIFIED**
- [ ] `TRUTH` CommunityController.cs:641 — Bans list = local saved records; chat/ladder/Twitch bans absent; unban (ModerationController.cs:161) never removes the row; Helix `GET moderation/bans` (:353) zero callers.
- [ ] CommunityController.cs:861-966 — Profile ban/unban + Moderation Unban bypass ModerationService: no mod-log/history/hub, broadcaster token.
- [ ] Two moderator-notes stores: ModerationController.cs:560 (GUID) vs :1115 (twitchId) — merge.
- [ ] ModerationController.cs:1505 — unparseable duration → null → 600 s silently.
- [ ] ChatController.cs:141 — slow-mode delay, followers duration, unique, non-mod delay not editable; slow-mode on sends 0 (Twitch needs 3–120).
- [ ] `RESULT` ChatController.cs:448-451 — delete fallback via `IChatProvider.DeleteMessageAsync` (void) reports success.
- [ ] ChatController.cs:227-228 — history rows have null reply-parent; 7TV paints sent by hub (DashboardBroadcastHandler.cs:90) absent on history.
- [ ] DashboardController.cs:250-270 — 20 of 40 feed rows returned; engagement.*, supporter.*, hype train, poll, prediction, unban, raid.out, subscription.end dropped downstream → feed near-empty, money never shows (re-check the Vue Home feed).
- [ ] `TRUTH` ChannelAnalyticsDailyProjection.cs:120-125 — a 50-gift bomb adds 51 to `NewSubscribers`: the one `GiftSubscriptionEvent` counts 1 and each of the 50 recipient `NewSubscriptionEvent` rows (`IsGift = true`, SubscriptionTranslators.cs:17-40) counts 1 again — count recipients only (skip the gift event, or count `GiftCount` and skip `IsGift` rows). Re-verified in code 2026-09-30.
- [ ] `TRUTH` DashboardController.cs:112,125; CommunityController.cs:595-608 — Helix follower/sub failure → 0 as real; :152 UTC day.
- [ ] `FEEDBACK` CommunityController.cs:295-299 — failed inbox/followers → "all clear".
- [ ] ChannelAnalyticsDailyProjection.cs:77 UTC buckets; failures → empty (:120-123); top viewers server supports WatchSeconds/Commands/Redemptions/CurrencyEarned, check the Vue page uses them.
- [ ] `TRUTH` CommunityController.cs:820-852 — trust picker (offers "moderator") writes a `trust:` key nothing enforces.
- [ ] `DEAD` community/stats, moderation/bans GET+DELETE, analytics top-viewer metrics other than Messages — never called.
- [ ] `TRUTH` CommunityController.cs:556-559, 428-433 — FirstSeen/LastSeen fall back to now → "last seen just now", sorted to top.
- [ ] `TRUTH` CommunityController.cs:548-549 — members without a User row listed with empty names.
- [ ] `TRUTH` CommunityController.cs:612 — moderator count from onboarding snapshot, not Helix.
- [ ] `PAGE` CommunityController.cs:369-377, 603-608 — VIP tab/count first Helix page only.
- [ ] `RESULT` ChatFilterExecutionHandler.cs:130,134,205,208,217 — filter/escalation delete/timeout/warn/ban Results discarded; offence count still increments.
- [ ] `RESULT` IChatProvider.cs:83,91,109 — Timeout/Ban/Delete return plain Task; blind callers BanAction.cs:57, DeleteMessageAction.cs:46, TimeoutAction.cs:70, ChatPlatformRouter.cs:327,349,380.
- [ ] `PAGE` ChatController.cs:150-169 history latest ≤200, no cursor/"load older".
- [ ] `I18N` server literals ChatController.cs:316/327, ModerationController.cs:1531, DashboardController.cs:348, ChatFilterExecutionHandler.cs:126 (reason into Twitch's permanent record).
- [ ] `PERF` CommunityController.cs:463-492 — "all members" loads every chatter id per page request; ChatController.cs:191-235 — history enrichment one message at a time (~400 awaits/request).

## L8 · Music, song requests, TTS, sound, media share, VTS, OBS

- [ ] ResiliencePolicies.cs:519-523 — by design: the shared Spotify breaker ignores 429 (one throttled channel must not switch Spotify off for every channel; the provider's per-channel cooling window owns 429), and the limiter counts requests, not rejections. No change owed.
- [ ] SpotifyMusicProvider.cs:1616 — the Spotify token refresh POST does not set `SpotifyRequestTags` (shares the `Guid.Empty` partition).
- [ ] ChannelSpotifyCredentialsService.cs:48-87 — client id swapped without invalidating a connection minted under another app.
- [ ] Dev-mode: 403 not 429 for non-allowlisted users, but a dev-mode app has the smaller budget that items above keep tripped.
- [ ] MusicService.cs:1969,1989 + 1878/1889 — each `!sr` = current + queue + search + add; recovery probe every 30 s on the interactive budget; all amplified ×3–6.
- [ ] SongRequestBuiltin.cs:52-67 + MusicService.cs:496-579 — no clean requester/track swap path; matches S-SR-STALE; instrumentation still missing: SearchAsync (SpotifyMusicProvider.cs:306-365) logs nothing on success; "Queued track" (MusicService.cs:864) logs no query/message id.
- [ ] MusicService.cs:756-834 — in-flight check not atomic with push + SetInFlight → two `!sr` in one tick both push; pushes the NEW entry not the head.
- [ ] SongRequestQueueReconciler.cs:68 — `RemoveThrough` drops every entry ahead of the started track; promote (MusicService.cs:1289-1306 / FairQueue.MoveToFront) can put an entry ahead of in-flight.
- [ ] MusicService.cs:1248-1287, 1308-1357 + SongWrongAction.cs:75-131 — remove/promote/ban/!wrongsong act on stale positions; BanQueuedTrackAsync RemoveAt after an awaited write, never clears in-flight — address by code/id.
- [ ] SpotifyMusicProvider.cs:312-313 — search `limit=1`, no `market=from_token`.
- [ ] MusicService.cs:1951-2002 + SongRequestBuiltin.cs:113-115 — duplicate reply always "requested by someone".
- [ ] MusicService.cs:713 — `RequesterUserId: null` hardcoded; SongRequestQueuePersistence.cs:116-130 does not persist Cost/RequesterUserId → refunds lost after restart; per-user limit / !wrongsong match on display name.
- [ ] MusicConfigDtos.cs:16-24 — no explicit toggle; explicit flag parsed (SpotifyMusicProvider.cs:2093) never used; TrustScoreCalculator unused by SR; MinTrustLevel role-only.
- [ ] IMusicService.cs:318 — `MusicQueueItem` has no in-flight flag → page cannot show which row is at Spotify.
- [ ] `TRUTH` Premium-required (capability recorded at SpotifyMusicProvider.cs:1834) and rate-limited never shown on the Music page; setup copy omits Premium + dev-mode allowlist.
- [ ] TtsConfigController.cs:100-130,166-191 — overlay test/skip/clear/pause/resume 200 with no presence check (SoundClipService.cs:49 does it).
- [ ] MediaShareService.cs:438-447 — non-numeric → 0 → generic validation error; EligibilityJson enforced (:92) but not in DTO/UI.
- [ ] MediaShareService.cs:141-182 — cost charged before SaveChanges, no refund on failure; queue count (:119-133) not atomic.
- [ ] `RAW` VtsActions.cs:131 model, :193 expression are Text though inventory exists (:155 uses ResourceId).

## L9 · Widgets, overlays, alerts, bundles, assets

- [ ] OverlayHub.cs:71 + OverlaySdkController.cs:375 + OverlayAlertBroadcast.cs:65-69 — generic-feed `Event` (JSON string payload) emitted to the same `on(type)` handlers as `WidgetEvent` → alerts (and chat_box via DashboardBroadcastHandler.cs:145) fire twice, second copy "Someone / 0 bits"; stale comment at DashboardBroadcastHandler.cs ~152. **VERIFIED**
- [ ] `DEAD` WidgetNotifier.cs:97 — `SendSettingsChangedAsync` zero callers; WidgetService.cs:454-457 only publishes the dashboard event → saved settings never reach OBS (alerts.vue:165, countdown_timer.vue:65 expect it). **VERIFIED**
- [ ] AlertQueueService.cs:97-109 — queued-with-no-overlay stays Queued forever; no drain on JoinWidget; no skip/replay/pause endpoints.
- [ ] `RESULT` OverlayAlertBroadcast.cs:74 + AlertQueueService.cs:43 — every kind (ban, timeout, unban, moderator_removed, poll/prediction/hype progress) enters the 100-cap queue; `EnqueueAsync` Result ignored — allow-list + check.
- [ ] WidgetAlertHandlers.cs:96 — 40-slot replay capture excludes only ChatMessage; now_playing/progress/test fires (WidgetTestEventController.cs:79, channelEventId null) push out real captures.
- [ ] JintVueSfcCompiler.cs:90,143 — `Rent()` outside try; `CreateWarmEngine` throw leaks the semaphore → after 2 failures every compile hangs on blocking `_gate.Wait()`.
- [ ] AlertQueueService.cs:97 — pushes to a disabled alerts widget, marks Delivered.
- [ ] `TRUTH` WidgetTestEventController.cs:163-195 — samples use old `user`/`amount`/`viewers` shape; alerts.vue reads displayName/bits/count/viewerCount/fromDisplayName/amountMinor → "Someone gifted 1 sub", "0 viewers", "0.00 USD"; minBits>0 drops the cheer test.
- [ ] `TRUTH` WidgetTestEventController.cs:79-89,111-122 — no widgetId; fires at every widget; presence counted across widgets → false success.
- [ ] Alerts page: no Test, no OBS URL (`GET event-responses/overlay` never called by the client); queue loaded once; failed load renders nothing; raw kinds; cap 5. Re-check in the Vue alerts page.
- [ ] EventResponsesController.cs:72 + TtsConfigController.cs:86 — `OverlayUrl` without `WithOverlayOrigin` → loopback URL (WidgetService.cs:68-71).
- [ ] `DEAD` WidgetSettingsSchemaProvider.cs:61 offers `voice_trigger`; FirstPartyWidgetCatalogue.cs:83 omits it from default subscriptions → ticking it does nothing.
- [ ] alerts.vue:114-125 — no card for hype_train_*, shoutout_received, vip_added, moderator_added; one textTemplate for all; no per-event sound/image/video/TTS; hardcoded English ("just followed!", "Tier 1", "Someone"); event_ticker.vue:39-42 same fallback.
- [ ] `DEAD` EventResponseOverlayNotifierAdapter.cs:51 — "overlay" response type sends `event_response` nobody listens to.
- [ ] OverlayHostController.cs:73-75 — widgetId compared as raw Guid → ULID shows "not live" (bundle route accepts both).
- [ ] OverlayHostController.cs:144,150,198-211 — `style-src` lacks https: (Google Fonts blocked); `font-src` lacks 'self'; vanilla page no CSP.
- [ ] `SEC` `PERF` OverlayHub.cs:74 + OverlayEventFeedHook.cs:51 + DashboardBroadcastHandler.cs:145 + ChatModerationBroadcastHandlers.cs:58 — every browser source joins `overlay-{channel}` and gets the whole generic feed (every public journaled event, every chat message, mod events) regardless of its subscriptions; a widget-token connection still receives the channel's full feed — keep only sound/TTS/retract channel-wide, route the rest through subscriptions, never join widget-scoped connections to the feed. **VERIFIED**
- [ ] `RAW` WidgetSettingsSchemaProvider.cs:115 resetCadence, :177 provider, :205 rewards JSON, :213 countdown ISO, :229-230 custom_data source/field, :116/200 colours JSON.
- [ ] countdown_timer.vue:52-53 — duration mode restarts on every reload; no start/pause from the dashboard.
- [ ] editor.js:1204,1259 — close/Esc with no unsaved-changes check; no dirty tracking.
- [ ] BundleExportService.cs:297-300 — exports max VersionNumber not ActiveVersionId; drops FilesJson → multi-file widgets import unbuildable.
- [ ] `RESULT` BundleImportService.cs:931 — `CompileAsync` Result ignored; soundClipId/asset URLs (exporter's channel Guid) not remapped.
- [ ] ChannelAssetService.cs:116-119 — no video (mp4/webm) or font formats.
- [ ] ChannelAssetService.cs:173 — name = filename stem ("logo (1).png" fails); silent replace can change kind; no paging; no used-by.
- [ ] ChannelAssetService.cs:301-317 — delete check scans dead versions (false hits), ignores Widget.Settings + event responses (false misses).
- [ ] `TRUTH` live: only `anda_six` has a `PlatformConnections` row — D1 attach flow has no base row for existing channels — write on every login + backfill.

## L10 · Integrations, Discord, webhooks, federation, platform admin

- [ ] Bot connect for a non-admin: the channel-scoped start route exists (`POST auth/twitch/channels/{channelId}/bot/device`, Gate-2 `integration:write`, refuses a plan without its own bot), but the dashboard Connect may still call the shared `POST auth/twitch/bot/device` (403 for a non-admin once setup is complete). Check `dashboard/src` and switch to the channel route (ApiRouteContractTest needs the route in `server/openapi/v1.json`; regenerate through scripts/refresh-openapi.ps1). AuthController.cs:1307/1339 are the shared platform routes.
- [ ] SystemController.cs:396-460 — BYOC for YouTube/Discord/Kick writes the deployment slot: 403 for streamers; silent global swap for admins; no validation; only Spotify has a per-channel endpoint (IntegrationsController.cs:89; ChannelCredentialsResolver.cs:41-47 reads per-channel rows).
- [ ] Federation: FederationController.cs:39 needs AuditRead at Broadcaster level → full-page error; gateway/signer (DependencyInjection.cs:288-296) uncalled; six events unconsumed.
- [ ] `TRUTH` OAuthProviderRegistry.cs:31-40 — twitch absent from the status list; EventSubRevokedEventHandler.cs:60 marks needs_reauth, nothing renders it; inbox item routes to Integrations with no row; patreon/shopify/treatstream same.
- [ ] `DEAD` DiscordLiveRoleService.cs:48 — live-role engine runs; no endpoint/UI creates a config row (sharpens S057).
- [ ] `TRUTH` DiscordGuildService.cs:210-211 — "server consent" = typed unverified Discord user id; error text reuses the role-id string.
- [ ] `TRUTH` IntegrationOAuthService.cs:458-468 — Discord card "Connected as <guild>" for any row; NeedsReauth hardcoded false; dispatcher skips until both sides opt in (DiscordNotificationDispatcher.cs:110-119).
- [ ] YouTubeLiveChatPollWorker.cs:229-242 — missing permission / quota only logged; never needs_reauth (Kick does at KickEventSubscriptionWorker.cs:263).
- [ ] `DEAD` IntegrationTokenVault.cs:267 — `IntegrationNeedsReauthEvent` no consumer; "expired" status never written; ActionRequiredInboxService.cs:53/230 Expired branch dead.
- [ ] Granted permission sets/capabilities dropped client-side → "granted vs needed" never shown for Spotify/YouTube/Kick; re-grant only for Twitch; OAuthProviderRegistry.cs:229 claim false.
- [ ] `DEAD` PlatformAdminController.cs:235/255/277,298,325/343,361 — quota overrides, remigrate, erase preview/run, export have no UI (check `dashboard/src/views/dashboard/admin`; rotate-encryption-key and compliance erasure now have views).
- [ ] `TRUTH` ProviderCredentialService.cs:56-65 + SystemController.cs:150-157 — Providers tab lists twitter/spotify slots nothing reads; "enables song requests" claim false; no confirmation/validation.
- [ ] InboundWebhookDispatcher.cs:182 — rejected inbound not stored; `lastReceivedAt` never shown.
- [ ] Webhooks: outbound rows lack last delivery/success/failure; auto-disabled never reaches the inbox; no sample payloads per adapter.
- [ ] `RESULT` EventSub reconcile report discarded by the client; failure silent; rows never show Twitch's own status.
- [ ] `I18N` ActionRequiredInboxService.cs:228-232 — inbox titles around raw provider keys.
- [ ] Discord: only a render preview (DiscordController.cs:268-278), no real test send; DiscordGuildLinked/Unlinked/NotificationDispatched unconsumed.
- [ ] Platform truth today: Kick = chat, follows, subs, redemptions, live status, bans, gifted Kicks; YouTube = polled chat + Super Chats + viewer counts (gap above); X = nothing (S031); Patreon/Shopify/TreatStream = OAuth only, no card (S101).

## L11 · Runtime stability

- [ ] WebSocketEventSubTransport.cs ConnectAndReceiveAsync — on `session_reconnect` the old socket closes as soon as the new one connects; Twitch says keep reading it until the new welcome, so events in that gap are lost — keep both receive loops until the welcome, then close the old one.
- [ ] TwitchEventSubHostedService ReconnectAsync — admin "reconnect everything" reopens parked (fully refused) owners; each parks again after one 4003 — skip parked owners unless their grants changed.
- [ ] EventSubResubscribeOnTokenRefreshedHandler.cs:57 + IntegrationTokenVault.cs:214 + TwitchHelixTransport.cs:304 — every stored refresh fires 74 POSTs inline, even inside a 401 retry; can recurse — queue/debounce; only on grant change.
- [ ] TwitchHelixTransport.cs:394 — every non-2xx at Warning (409s, gated 403s) — Debug; caller decides.
- [ ] BotLifecycleService.cs:171-244 + TwitchEventSubHostedService.cs:599-600,1123-1150 — losing colour runs Sync → Subscribe → EnsureSession, opens its own sessions bypassing the `eventsub-chat-ingest` lease; its welcome's cleanup deletes the leader's subs (`SessionId != mine`) — gate on leadership. **VERIFIED**
- [ ] No lease/dedupe: MusicStatePollingService (double budget; HandOverNextAsync:1791-1846 in-process in-flight → both colours push the same SR); YouTubeLiveChatPollWorker:514-523 (check-then-publish → double answer, double quota); StreamStatusPollingService:180 (double journal); TokenRefreshService + IntegrationTokenBootSweepService (ConnectionRefreshGate in-process); KickEventSubscriptionWorker, ManagementRoleReconcileService, CommunityStandingReconcileService (duplicate Helix).
- [ ] ChannelRegistryBootstrapService.cs:59-64 + SongRequestQueueRestoreHostedService.cs:64-69 — cluster lease guards PER-PROCESS state → loser never restores — drop the lease.
- [ ] ResiliencePolicies.cs:71,140,189,238,318,395 + appsettings.json:4-10 — no `TelemetryOptions.SeverityProvider`, no Serilog "Polly" override → OnRetry/ExecutionAttempt at Warning, OnTimeout/rate-limiter/circuit at Error with stack traces.
- [ ] ResiliencePolicies.cs:475-490 + SpotifyMusicProvider.cs:1696-1710 — clamp Retry-After; one retry layer.
- [ ] ResiliencePolicies.cs:507-512 — breaker ignores 429; nothing remembers a 429 between polls — count 429 or per-channel cooling clock.
- [ ] SpotifyMusicProvider.cs:251-252 + MusicStatePollingService.cs:232,214-218,279,242 — 429 → null → backoff cleared, IsPlaying=false, quiet cadence; HandOverNextAsync each poll adds calls — typed rate-limited result; skip handover while cooling.
- [ ] EventSubConnectedEventHandler.cs — clears needs_reauth + failure count on any welcome (WS open needs no token) → status oscillates — clear only after an authenticated success.
- [ ] YouTubeAccessTokenProvider.cs:98-112,180-190 — no needs_reauth short-circuit (Kick :202, Spotify :1433, Twitch :161 have one) → dead refresh POSTed every tick; TwitchAuthService.cs:242-247, Spotify :1567-1579, YouTube count 5xx/429 toward the 3-strike; TwitchAuthService:241 no try/catch.
- [ ] IntegrationTokenVault.cs:369-375 — `DECRYPT_FAILED` leaves Connected → retried every tick, nothing surfaced — distinct status + action item.
- [ ] TenantAccessGrantExpiryService.cs:49-63 — `Task.Delay` inside try → hot-spin on error (fifth no-backoff worker).
- [ ] `DEAD` PermissionChangedBroadcastHandler.cs:17 (never published); ModerationProjectionHandlers.cs:92 `MessageAutoModdedEvent` (never published).
- [ ] PostgresRunOnceGuard.cs — advisory lock on one idle connection; a dropped connection releases the lease silently — keepalive / re-check.

## L12 · Scopes at enable time (owner A4)

- [ ] FeatureService.cs:176-224 — `ToggleFeatureAsync` flips `IsEnabled`; `RequiredScopes` metadata only, never compared to granted — refuse with `SCOPES_REQUIRED` + list; client opens additive re-grant; flip on success. **VERIFIED** (git grep `SCOPES_REQUIRED` in server/src: no hit, 2026-12-13)
- [ ] TwitchHelixTransport.cs:389-391 — every 401 publishes `TwitchHelixReauthRequiredEvent` (Twitch answers 401 for a missing scope) → "reconnect Twitch" at use time, every use, no scope named — `missing_scope` only when the body says so; record once per channel+scope.
- [ ] MissingScopeRecordingHandler.cs:44-77 — records only when a scope name was parsed; the transport parser now supplies it, so confirm end to end that a real missing-scope response records once per channel+scope.
- [ ] Same check on enabling a command/pipeline action tagged `[RequiresTwitchScope]`; on login diff granted vs required-by-enabled and raise one item.

## L13 · Dead links (owner A5) and no-hoops (owner A6)

- [ ] `/sr/@login`, `/sr/{token}` unserved (public controllers: overlay, oauth-relay, obs-bridge, voice-listener only); Program.cs:1010 SPA fallback answers the dashboard for ANY unknown path — build the page; link-walk test; fallback excluded for public paths. **VERIFIED**
- [ ] "Streamer channel" link the owner saw — not found by grep in server; locate on the rendered dashboard (candidates: TemplateResolver.cs:603-616 / ShoutoutAction.cs:275 build `twitch.tv/{login}` as chat text; DiscordNotificationConfigService.cs:363 `https://twitch.tv/SampleStreamer` is a template preview sample).
- [ ] `HOOPS` Command/trigger/timer/event response/reward/custom event → PipelineBindPicker existing-only; no inline new pipeline.
- [ ] `HOOPS` Pipeline step → sound clip/asset/reward/Discord channel-role/OBS scene/VTS model/game: raw text or existing-only.
- [ ] `HOOPS` Alerts/widgets → sound/image must be uploaded on Assets first.
- [ ] `HOOPS` Giveaway → currency; Store item → pipeline; Reward → pipeline: existing-only.
- [ ] `HOOPS` Roles → permit viewer; Moderation → add moderator: raw id / existing-only.
- [ ] `HOOPS` Discord rule → guild must be connected elsewhere; live role has no UI.
- [ ] `HOOPS` SR block-list raw URI; manual add typed viewer name.
- [ ] Standing rule: the picker primitive gets a "create inline" affordance; every picker above adopts it; the form's draft survives.

## L14 · Onboarding friction (owner ask 2026-09-24: "as human friendly and frictionless as possible")

Path 1 — self-host lite
- [ ] DEPLOY.md:65-105 vs README.md:311-313 — two different "run it yourself" stories: `deploy.sh desktop` (needs .NET SDK) vs `dotnet run` (README says it needs `docker compose up -d postgres redis`, which contradicts SelfHostLite-on-SQLite) — one quickstart; cross-link; fix the README claim.
- [ ] Setup wizard (Vue): bot device-code step — expired / denied / error should each get their own copy plus a visible countdown toward `expiresIn`; two "bot account" concepts (a `botUsername` field vs device-code OAuth) need one explanation, with the skip consequence ("bot posts AS YOU with a prefix", PRODUCT-ALIGNMENT.md D5); BYOC id without secret is accepted silently and every later reconnect takes the slower device-code path — say so on the step. Re-check each against `dashboard/src` setup views.
- [ ] No "what's next" checklist after the wizard; hands off straight to Home; no "send a test message" / "try a command" / "mod the bot" prompt.

Path 2 — docker
- [ ] DEPLOY.md docker section never mentions `API_HTTP_PORT`/`API_HTTPS_PORT`/`ADMINER_PORT` (.env.example:141-147) — a taken 5080 has no signpost.
- [ ] .env.example:106-112 — YouTube/Kick/X login stays hidden until credentials AND a platform-admin feature flag (`use_youtube_login`…) are set; nothing says where the flag lives; wizard has no toggle — name the screen, or fold the flag into the provider step.
- [ ] .env.example:4-6 vs DEPLOY.md:126-130 — manual `cp .env.example` + openssl presented as a parallel path to the script that already generates secrets — promote the script; demote manual to an appendix.

Path 3 — hosted
- [ ] `TRUTH` AuthService.cs:369-382,492-500 (L2 #2) — first login silently installs the bot on the user's own channel: no "the bot joined your channel" screen, no "mod it now" one-click, no plain-language scope list.
- [ ] A2.1 — a moderator-invited streamer's own channel is a dead husk (`IsOnboarded=false`) with no on-screen explanation.
- [ ] A4 — first feature toggle needing a scope → unexplained "reconnect Twitch" at use time.
- [ ] DEPLOY.md:180-217 — only the operator's SaaS setup is documented; the end-streamer first-run has no doc.

Ideal path (the bar):
1. One script → open printed URL → ONE screen: "Sign in with Twitch" (code large, link is a button). BYOC + bot account are opt-in toggles, not steps to skip.
2. Basics optional with correct defaults (prefix `!`, timezone from browser, language from Accept-Language); changeable later; never raw text.
3. `finish()` survives the web redirect; nothing typed is ever lost.
4. First dashboard = short checklist (mod the bot, try a command, connect optional integrations) + inline "send a test message".
5. Docker = same wizard; the script is the one true path.
6. SaaS first login = explicit "bot joined your channel" confirmation + one-click mod + scope list; no silent install, no use-time reauth.

## L5b · Automation authoring — second pass

- [ ] `I18N` srv Commands/Builtins/GameBuiltins.cs:117-121 — win/loss reply is a raw interpolated string returned via `Result.Success`, bypassing `IBuiltinResponseComposer` (siblings at :95-102 use it) → cannot be overridden, retoned or translated; :112-113 pipes `played.ErrorMessage` verbatim.
- [ ] `I18N` MusicBuiltins.cs:235, 271-273 — volume replies + "Failed to set volume." bypass the composer.
- [ ] `I18N` UpdateUserInfoBuiltin.cs:196 — success string hardcoded; failure branch (:167-181) already composes.
- [ ] `I18N` WhisperBuiltin.cs:138-140 — both branches raw English; `sent.ErrorMessage` reaches chat verbatim.
- [ ] Voice triggers: `UpdateVoiceTriggerBody` has no `startingCount`; `currentCount` has no correction path → only delete-and-recreate.

## L6b · Supporters (S101) and live ops (S106) — concrete gaps

- [ ] `DEAD` srv Infrastructure/Supporters/Adapters/*.cs — 11 `ISupporterSource` adapters wired in DI (kofi, shopify, patreon, buymeacoffee, donordrive, pally, streamlabs, tipeee, streamelements, fourthwall, treatstream); the Supporters page must render one tile per backend-known source (check the Vue Supporters view).
- [ ] `DEAD` srv SupportersController.cs:1-122 — no `GET /supporters/sources`; `ISupporterSource.Capabilities` (SupporterDtos.cs:14-18: Kinds, ConnectionMode, RequiresOAuth) never exposed.
- [ ] SupporterConnectionService.cs:152-179 — client `upsertConnection` lacks `integrationConnectionId` → the Patreon OAuth-provision path is dead on the client; the connect form should vary by ConnectionMode (webhook / socket / poll / oauth).
- [ ] `Stream` nav group = Alerts, Schedule, Analytics only; polls/predictions/raids/ads/clips/markers are Home quick-actions; title/game/tags split across Schedule and Settings — one live-ops page.
- [ ] Live ops: active poll/prediction/ads loaded once; no hub subscription to poll/prediction progress → totals frozen (fails S106's own done-when).
- [ ] `DEAD` LiveOpsController.cs:567-595 — `POST markers` only; no list → markers are fire-and-forget.
- [ ] `DEAD` LiveOpsController.cs:30-37 — hype train, goals, charity, guest-star have zero controller surface (EventSub subscribed, nothing reads or manages them).
- [ ] `TRUTH` StreamController.cs:204-253 (:249-250) — `UpdateStreamInfo` echoes `Language=null`, `LastStreamedAt=null`; a client that replaces state with the echo blanks language + last-streamed until reload.

## L9b · Widgets — second pass

- [ ] `DEAD` srv Marketplace/LuckyFeatherBundle.cs:226-232 + WidgetService.cs:694-701 — marketplace preset ships 4 settings (idleText, stolenTemplate, bannerDurationMs, accentColor) but no `NaturalKey` is set on import and `WidgetSettingsSchemaProvider` has no entry → `WIDGET_NO_SETTINGS_SCHEMA`, dashboard says "configure through the code editor" (nothing routes there) — NaturalKey + schema for imported first-party bundles, or a generic key/value settings editor.
- [ ] `I18N` lucky_feather.vue:37, 75, 78, 94 — hardcoded English (idle text, "stole the Feather from", "found the Feather!", "Someone").
- [ ] lucky_feather.vue:155, 162, 182 — font-family and card colours hardcoded; only the border follows accentColor.
- [ ] lucky_feather.vue:100-107 — malformed `steal` push (readHolder null) swallowed with no banner.
- [ ] tts_audio.vue:56 — whole visual gated on `showIndicator`; with it off the source renders nothing, so placement cannot be re-verified in OBS.
- [ ] tts_audio.vue:34 — `durationMs` read from `tts_speak`; unverified the dispatch DTO sends it (else every flash is the 1500 ms guess) — check against the real DTO.
- [ ] tts_audio.vue:23 + FirstPartyWidgetCatalogue.cs (~15×) — `#9146ff` literal default duplicated instead of one shared constant.

## L10b · Platform admin — second pass

- [ ] AdminBillingController.cs:211-216 vs LimitedResourceRegistry.cs:41-81 — priced units and enforced limit keys are two lists that never show each other's numbers.
- [ ] Billing tier limit editor renders only keys already in `tier.limits`; an enforced registry key with no row is simply absent (resolves unlimited, BillingTierService.cs:113-116) — show every registry key.
- [ ] Per-tenant feature-flag override: tenant id typed by hand (tenant search-select exists on the Tenants tab), no confirm/preview (the global kill-switch shows a counted blast radius), and no list of existing overrides per flag. Re-check in the Vue admin feature-flag view.

## L8b · Music, TTS, sound, media share, VTS, OBS — second pass

- [ ] `DEAD` MusicController.cs:1-539 — no favourites and no history anywhere in the stack (no endpoint, no UI) — capability missing, not hidden.
- [ ] `RAW` SR "requested by" free text with no viewer lookup; combined with `RequesterUserId: null` → attribution to nobody. SR block form takes raw URI + title with no lookup; a typo blocks nothing silently.
- [ ] `PAGE` TtsQueueController.cs:46-51 — approval queue capped at 25, no load-more; no hub push.
- [ ] TTS has no cost concept anywhere (grep "cost" = 0 hits) — capability missing.
- [ ] `FEEDBACK` VtsController.cs:84-88 — bridge-token rotate: previous token dies immediately; the same unconfirmed rotate exists for OBS. Check both Vue views for a confirm.
- [ ] `TRUTH` VtsController.cs:56-64 ("full VTS API pass-through") — the UI sends only ModelLoad/HotkeyTrigger/ExpressionActivation; no raw request box (OBS has one) — add it or fix the claim.
- [ ] `DEAD` SoundClipsController.cs + Application/Sound (grep "hotkey" = 0) — no hotkey binding for sound clips; only chat `triggerWord`.
- [ ] SoundClipsController.cs:297-302 — only .mp3/.ogg/.wav by suffix; no upfront rejection or accepted-formats hint.
- [ ] `PAGE` PaginatedResponse.cs:37,45-49 — moderator media-share queue silently capped at 25 per status client-side; backend `GetQueue` (MediaShareController.cs:52-72) already accepts paging.

## L4b · Shell — second pass

- [ ] `TRUTH` first-run checklist is all-or-nothing: shown only when commands AND pipelines AND integrations are all empty; one test command hides the other two reminders — per-step checklist. Re-check in the Vue Home view.

## L11b · Runtime — second pass

- [ ] No lease (blue/green double-act): Commands/Jobs/ScheduledPipelineExpiryService.cs; Rewards/Jobs/RedemptionTimerExpiryService.cs; Identity/Jobs/TenantAccessGrantExpiryService.cs (on top of its hot-spin); Platform/Scheduling/IntegrationTokenBootSweepService.cs (one-shot, unlike its leased siblings ChannelRegistryBootstrap / SongRequestQueueRestore / DiscordLiveRoleReconciliation).
- [ ] `DEAD` zero-reference event types: ChannelJoinedEvent, ChannelLeftEvent, StreamStatusChangedEvent (StreamStatusPollingService journals directly instead), CommandFailedEvent, IntegrationErrorEvent, FeatureToggledEvent — delete or wire (owner call: several look like the missing publish for feedback items elsewhere on this ledger).
- [ ] AuthService.cs:1079-1083 — `ConnectChannelBotAsync` `IgnoreQueryFilters` without `DeletedAt == null`/`IsActive` (siblings :1137-1140, :1167-1170 have it) → resurrects a soft-deleted ChannelBotAuthorization.
- [ ] Empty catches: Platform/Eventing/IWebSocketChannel.cs:65 `catch (WebSocketException) {}`; TwitchEventSubHostedService.cs:177 and WebSocketEventSubTransport.cs:507 `catch (OperationCanceledException) {}` without checking the stopping token.
- [ ] SQLite/Postgres: PickListService.cs:72-73 and QuoteService.cs:199-202 use `EF.Functions.Like` (case-insensitive on SQLite, sensitive on Postgres) — WidgetGalleryService.cs:75-76 already documents and avoids this; apply the same.
- [ ] Sync-over-async: CustomCode/ScriptHostBridge.cs:165, 276, 288 (`GetAwaiter().GetResult()` on paint resolve, chat send, storage — the Jint bridge blocks its thread); Platform/Deployment/DeploymentModeResolver.cs:43-44 (startup, confirm never mid-request); Obs/Transport/DirectObsTransport.cs:535 + Vts/Transport/DirectVtsTransport.cs:445 (`Dispose` wraps `DisposeAsync`; check the tray host's shutdown thread); JintVueSfcCompiler.cs:143 `_gate.Wait()`.

## L16 · Backend rule-compliance sweep

- [ ] License header missing on the Migrations.Sqlite migration bodies (e.g. 20260624064552_Initial.cs): neither `// <auto-generated />` nor the SPDX header (Designer files have it). The Postgres set (`Platform/Persistence/Migrations/*.cs`) is missing both too; one scripted pass fixes both.
- [ ] 15 controllers inject `IApplicationDbContext` directly (rule: repository + IUnitOfWork): AdminController.cs:46, ChannelsController.cs:35, ChatController.cs:45, CommunityController.cs:42, DashboardController.cs:44, DiscordOAuthController.cs:40, IntegrationsController.cs:37, ModerationController.cs:49, PermissionsController.cs:32, RewardsController.cs:36, StreamController.cs:40, SystemController.cs:39, TtsConfigController.cs:40, ViewerDataController.cs:38, WidgetTestEventController.cs:37.
- [ ] `I18N` ModerationController.cs — 9 `Result.Failure("<literal>")` (the only controller with literal failures; `grep -n 'Result.Failure("'`); 4 Infrastructure files call `chatProvider.SendMessageAsync` directly — confirm each goes through the composer.
- [ ] `NoMercyBot` remains only in comments + the legacy DB locator path (DefaultLegacyDatabaseLocator.cs:16,30; SubscriptionEventHandlers.cs:98; TtsDispatchService.cs:654) — acceptable, but CLAUDE.md should carve out the legacy-locator exception explicitly.

## L17 · Uncovered areas + built-but-unreachable inventory

- [ ] `DEAD` SdkController.cs:59-73 — `GET sdk/event-catalog` (wire name + tier + JSON Schema per event) never called; the editor only fetches `types.d.ts` → no event browser / docs panel.
- [ ] `DEAD` IpcDevModeController.cs:53,64,75,101 — IPC key CRUD with no UI (confirm intended CLI-only).
- [ ] `DEAD` PlatformAnalyticsController.cs:32 — `GET platform/analytics/stats` no consumer.
- [ ] GdprController.cs:109 + GdprBuiltins.cs:82-121 — erasure scope always "deployment"; `RequestErasureRequest.Scope` never selectable.
- [ ] tools/streamdeck — not re-verified against the current `automation/v1/music/*` routes (AutomationDataController.cs); diff owed.
