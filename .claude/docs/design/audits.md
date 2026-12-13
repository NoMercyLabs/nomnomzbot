# Audits

Audit findings and plans that are still open. A fixed finding or a finished plan is deleted with proof; an open finding stays as file:line, problem, fix.

## sleak-review-2026-08-22

Judged on rendered pixels of the first (pre-Vue) dashboard (owner's Chrome, 1920×963, dark theme, Dutch locale; screens since rebuilt in Vue, so re-check each finding on the Vue page before fixing), authenticated as the
owner. Screens walked: landing, Dashboard/Home, Commands (+ "Nieuw commando" dialog), Chat,
Moderation, Settings. Six routes — the shell, the card/list/dialog primitives and the
form pattern repeat everywhere, so the findings below are systemic, not per-screen; a second pass
over Overlays / Economy / TTS / Integrations would add instances, not categories.

### Context
- Product: multi-platform bot management dashboard; audience = streamers, moderators and viewers —
  streamers and moderators live in it for hours; dense data, frequent small edits.
- Constraints: shadcn/ui (new-york); neutral base; accent derived at runtime from the user's Twitch
  chat colour (here: pure red `#FF0000`-ish → a deep maroon tint).

### Findings

#### Color — intentional accent use (core rule 3)
- **High** Accent hierarchy is inverted. On Commands every row's enable toggle is full-accent (10+
  red pills per screen) while the primary action of the screen ("+ Nieuw commando") and the dialog's
  primary ("Aanmaken") are neutral grey. Same on Chat ("Versturen" grey), Moderation ("Toevoegen"
  grey), Settings ("Opslaan" grey). The eye is pulled to 10 toggles and away from the one task.
  → Toggles use the neutral "on" state (as Settings' auto-join toggle already does — the two
  screens disagree today); the single primary CTA per screen gets the accent.
- **High** Chat usernames render the raw Twitch chat colour at full saturation on the near-black
  ground (`Stoney_Eagle` in pure red, `NoMercyBot_` in pure red). Readable but glaring, and the same
  red as the accent, so usernames compete with selection/active states. (Also in the widget audit:
  no contrast adjustment anywhere.) → Clamp chat colours to a minimum contrast + cap chroma in
  dark/light themes (the same helper the chat widget needs).
- **Medium** The runtime accent derived from a pure-red chat colour lands on a maroon that reads as
  "destructive" in a dark UI: the active sidebar item and the active tab look like error states.
  → Derive the accent with a lightness/chroma floor so a saturated chat colour yields a usable
  accent, and keep destructive red a distinct, reserved token.

#### Layout & spacing / hierarchy
- **High** Home: eight identical stat tiles in a 4×2 grid with equal weight — viewers, followers,
  subs, chatters, donations, commands, messages, uptime. No primary number. "Uptime" shows "—" and
  "Streamt naar: Offline" duplicates the status row above. → One hero tile (live state + viewers),
  secondary stats as a compact row; hide/zero-state tiles that have no value while offline.
- **High** Home "Recente activiteit" is the same line twelve times ("Stoney_Eagle loste
  Text-to-Speech Message in"), each with a date but no time, no redemption text, no grouping. Full
  column height spent on zero information. → Collapse consecutive identical events ("×12, last
  21:14"), show the relevant payload (redeemed text / amount), time-of-day not date.
- **High** Forms stretch to the full 1600 px content width: Settings inputs (prefix "!", language
  "en", timezone) are one-character values in 1600 px boxes; Moderation "Term toevoegen" likewise.
  Line-length and scan cost both suffer. → Cap form width (~640–720 px) or use a two-column
  label/control grid; short-value fields (prefix, locale) get intrinsic width.
- **Medium** Settings is one long scroll of equal cards ("Weergave", "Botbasis",
  "Botpersoonlijkheid", …) with a section eyebrow pattern repeated per card (title + one-line
  subtitle every time). Spec (`frontend-ia.md`) calls for tabs. → Tabs, and drop the repeated
  subtitle where the title is self-explanatory.
- **Medium** Commands list: no column structure — name/description left, three equally weighted
  controls (toggle, edit, delete) far right with ~1100 px of dead space between. Delete is as
  prominent as edit. → Put the toggle next to the name, edit/delete behind a row menu or on hover;
  show usage count / cooldown / permission as quiet metadata.
- **Medium** Moderation: the page opens with a grey banner "Schildmodus is hier niet beschikbaar…"
  (shield unavailable — for the owner). A permission-error banner as the first thing on a page is
  a UX finding as much as a backend one (see usability plan B3). → Either fix the cause or render it
  as an inline disabled control with the reason, not a page-wide banner.

#### Components / UX states
- **High** Destructive actions without confirmation or weight: Moderation shows nine plain-text
  "Verwijderen" buttons; Commands shows a red trash icon per row. Sleak + house rule: destructive =
  confirm + reason where it changes external state. → Confirm dialog for delete; demote to a row
  overflow menu.
- **Medium** "Willekeurige antwoorden" toggle in the command dialog is a tiny neutral switch that
  reveals a second text field; "+ Willekeurig antwoord" is a text link with no affordance — the
  feature hiding behind it (random responses) is one of the most used. → Segmented control
  "Eén antwoord / Willekeurig" + a visible list.
- **Medium** Raw-text where a control belongs (pixel-confirmed): Settings "Standaardtaal" = free
  text "en" with helper "BCP-47-code"; "Tijdzone" = free text IANA name. → Dropdown of supported
  locales (en/nl only exist), timezone picker with search. (Catalogued already in the usability plan
  B6; surfaced here because it is visible on the very first settings card.)
- **Low** Chat "Chatmodi" row: four outline pills (slow / subs-only / emotes-only / followers-only)
  with no on/off visual distinction at rest — a mode that is ON looks identical to one that is OFF
  until hovered. → Filled state for active modes + the duration value inline ("Slow · 30s").
- **Low** Sidebar is 40+ items in eight collapsible groups; active item + group header both use the
  accent tint. Fine per Sleak (one focal point) but the profile block at the bottom duplicates the
  channel switcher at the top (same avatar, same name). → One identity block.

#### Typography & contrast
- **Medium** Secondary text (descriptions under command names, helper lines under inputs, "Je kanaal
  in één oogopslag") is a mid-grey on `#0b0b0b`; at 13 px it sits around the WCAG AA floor — check
  APCA on the rendered pixels before sign-off (Sleak contrast rule). → Raise `muted-foreground` one
  step for 13 px text, or bump helper text to 14 px.
- **Low** Title sizes are consistent (28 px page title, 16 px card title); good. Dialog title and
  labels are well weighted.

#### Concentric radius (core rule 1)
- **Low** Visually: cards ≈ 8 px, inputs inside cards ≈ 6 px with 16 px padding → should be 0 or the
  inner radius should drive (8 − 16 < 0 ⇒ inner elements should be square-ish or the card radius
  larger). Dialog ≈ 10 px with 24 px padding and 6 px inputs is in the same situation. Not wrong
  enough to read as broken, but not concentric. → Decide once in tokens: card 12 / padding 16 →
  inner 4 (or inner 8 → card 24 when padding 16), and apply to dialog/sheet/list rows.

#### Motion
- Not assessed on pixels (no interaction recording); Compose defaults only. No finding.

#### Copy (action-first)
- **Low** Mixed Dutch/English in the same list: command descriptions are English ("How old the
  caller's Twitch account is") under Dutch chrome — these are user data, acceptable; but the bot's
  own reply copy in chat is English while the UI is Dutch (personality tone has no locale). → Tone
  catalogue per locale (ties to the `Channel.Language` finding — it is written, never read).

### Queue
Colour, hierarchy, destructive-confirm and form-width items are slice S080 in `SHORTCOMINGS-EXECUTION-PLAN.md`; the raw-text picker items ride on S043; the Home activity feed and Settings tabs are covered by S072. Contrast (APCA) is not measured: sample rendered pixels before the colour token change ships.

## usability-inventory-2026-09-24-audit-scope-and-plan

Owner ask (2026-09-24): inventory every unfinished or half-broken surface so the bot is usable by anyone (words in `owner-words.md`). Trimmed 2026-12-13: client (`app/`, Kotlin) findings are gone with the KMP app; server findings re-checked in code are removed when fixed. What remains is lane-reported 2026-09-24 at `file:line` unless marked VERIFIED, and not re-checked since. Slice ids (V-A*, V-B*) are referenced by the execution plan.

Fixed since (proof): un-onboarded moderator tenants (`Identity/AuthService.cs:570` `ChannelOnboardingWriter.OnboardAsync`, backfill `Content/Identity/ChannelOnboardingBackfillSeeder.cs`, also covers PlatformConnection per login); `PermissionChangedEvent` published (`Identity/PermissionService.cs:174`, handler `PermissionChangedBroadcastHandler.cs`); AutoMod `link_filter`/`caps_filter` keys accepted (`AutoModerationHandler.cs:102-103`); widget settings reach OBS (`SendSettingsChangedAsync` caller `WidgetBuildLifecycleHandler.cs:33`); Vue compiler semaphore leak (`JintVueSfcCompiler.cs:115-118`); music and YouTube pollers lease-gated (`MusicStatePollingServiceTests.cs:776`, `YouTubeLiveChatPollWorkerTests.cs:189`); numeric-string params (`ActionDefinition.GetNumber`); public song-request spam check (`68624fd50`).

### V-A1 Impersonation keeps the admin's identity
Rule (owner, 2026-09-26): while acting, the only trace of the admin is the Exit button; channel list, role, nav, profile, accent, home, data, hub feed, saved routes, reauth prompts and inbox are the target's. Done when: acting as a non-moderator of the admin's channel renders their channel list, home and hub feed; Exit revokes the grant (row plus `ImpersonationEndedEvent`) and returns to Admin. Owed: live proof on the dev box. Server proof test: `ActAsIdentitySwapTests`.

### V-A2 Moderator-of-many (server items)
- `channel.moderator.remove` only logs (`RoleBroadcastHandlers.cs:170-220`); no grant on `.add`; a de-modded user keeps Moderator up to 10 min, forever if the channel token is dead.
- Roster (`ChannelService.cs:201-228`) built from ownership + legacy `ChannelModerators` + Twitch, never `ChannelMemberships`; label hardcoded; tenant filter (:203) makes it differ by active channel.
- `EnterModeratedChannel` (`ChannelsController.cs:284-291`) overwrites Editor/LeadModerator with Moderator; entering is gated by `dashboard:read` on the current channel (:225).
- Gate-1/Gate-2 denials return an empty 403 (`ActionAuthorizationHandler.cs:41-46`, `TenantResolutionMiddleware.cs:116`): the client can only say "no permission". Fix: typed 403 problem body.
- `ChannelSummaryDto` has no onboarded/bot-installed flag (`ChannelDtos.cs:38-49`).
- `GET /channels` makes a live Helix call plus membership writes per call; only the first 100 moderated channels read (`ChannelsController.cs:88,184,246`); Helix failure gives an empty list with no reason.
- `EnsureModeratedTenantAsync` (`ChannelService.cs:576-581`) returns soft-deleted/suspended tenants.

### V-A3 Viewer usability (server items)
- Dashboard and public song request skip the min-trust gate and requester id (`MusicController.cs:171-196`, `PublicSongRequestController.cs:122` passes `requesterRoleLevel: 0`, `MusicService.cs:517-524`); the public page keys per-user limits on the typed name.
- Leaderboard rows: `DisplayName` = raw Twitch numeric id (`EconomyLeaderboardService.cs:148-203`).
- `WatchHours`/`CommandsUsed` always 0 (`UserService.cs:303-307`): fake tiles, show real or remove.
- 18+ game consent has no viewer UI, so 18+ games always fail (`GameService.cs:214-217`).
- Chat: giveaway keyword entry never replies (`GiveawayKeywordListener.cs:108-118`); cooldown reply has no time left (`ChatMessageHandler.cs:749-755`); no built-in points command; `!sr` gives no position; `!queue` shows 5 with no "yours"; viewer replies not localised (`BuiltinResponseComposer` has no language parameter).
- Public `/sr/@name` and `/sr/{token}` page unbuilt: no route serves it; the SPA fallback (`Program.cs:1010`) answers any unknown path with the dashboard, so a dead link never looks dead (V-A5).

### V-A4 Twitch scopes asked for too late (VERIFIED 2026-09-24; still open: `FeatureService.cs:159,268` store `RequiredScopes` as metadata only)
Owner: scopes must be asked "when being enabled so it's there when needed". Fix, one slice: (1) enabling a feature compares `RequiredScopes` with the granted set; if missing, return typed `SCOPES_REQUIRED` with the exact list and do not flip the flag; the client runs the additive re-grant and then flips; same check for commands/actions tagged `[RequiresTwitchScope]`. (2) A Helix 401/403 maps to `missing_scope` only when the body says so (`TwitchHelixTransport.cs:389-391` publishes `TwitchHelixReauthRequiredEvent` on every 401); record once per channel+scope. (3) Replace the reauth prompt with an action-required item naming feature and scope. (4) On login, diff granted vs required-by-enabled-features. Done when: enabling with a missing scope keeps the toggle off and opens the grant flow; a test proves `ToggleFeatureAsync` refuses without the scope.

### V-A5 Links that lead nowhere
Build the public `/sr/@login` page on `PublicSongRequestController`; add a public channel page route or drop the link; add a test that walks every URL the app or a chat reply builds and asserts a non-fallback route serves it (SPA fallback must not answer `/sr/*` or documented public paths). The "streamer channel" link the owner saw is not located yet: click every link on every screen.

### V-A6 No hoops (standing rule)
A picker for a related object always offers "create new" inline, saves, and selects it; the draft survives the detour. Instances owed: command/trigger/timer/event response/reward/custom event to pipeline binding (no inline new pipeline); pipeline step pickers for sound clip, asset, reward, Discord channel/role, OBS scene, VTS model, game; alert/widget sound and image (must be uploaded on Assets first); giveaway currency cost; store item and reward pipeline; role permit and add moderator by raw id; Discord rule guild; song block-list raw URI; manual add by typed name. One shared "create inline" affordance on the picker primitive, then each picker adopts it.

### B2 Automation authoring
- Typed values: `ActionDefinition.GetInt` (`Application/Abstractions/Pipeline/ActionDefinition.cs:66-72`) still returns the default for a non-number (shoutout tts/cooldown, raid window, stop_sound all, VTS tint, OBS duration). Fix: coerce numeric strings like `GetNumber`.
- `ResourceId` has no resource type, so OBS/VTS/game/Discord/role fields are raw text; option providers for DiscordChannel/Role/Reward/Asset have no field using them; `POST pipelines/validate` never called; template helper omits step-produced variables.
- Commands: `UserCooldownSeconds` not enforced on custom commands (`ChannelRegistry.cs:511-512`); regex not compile-checked on save, no tester, no capture groups (`CommandService.cs:83-97`, `ChatMessageHandler.cs:611`); missing/disabled pipeline is a silent no-reply (`ChatMessageHandler.cs:416-487`); `PipelineId` cannot be cleared.
- Triggers: permission by badges only (`ChatMessageHandler.cs:1048-1073`); overlap order random, no priority; disabled pipeline still runs (`ChannelRegistry.cs:354-363`).
- Timers: "live" means bot connected, no stream-online option (`TimerService.cs:103-104`); min-chat-lines baseline in memory (:167-170).
- Event responses: poll/prediction/hype_train/goal/charity/channel.update/vip/shoutout.receive subscribed but no trigger (`BotLifecycleService.cs:52-108` vs `EventResponsePresetCatalog.cs`). Custom events cannot bind a pipeline (`CustomDataTriggerHandler.cs:51-62`); voice triggers only feed widgets (`VoiceTriggerWidgetEventHandler.cs:36`).
- Code scripts: Save and Compile publishes immediately; no "it fired / failed" feedback for triggers, timers, responses.

### B3 Economy, games, giveaways, rewards
- VERIFIED: catalog purchase takes currency and runs nothing: `CatalogService.cs:456` publishes `CatalogItemPurchasedEvent`; no `IEventHandler<CatalogItemPurchasedEvent>` found 2026-12-13. Fix: run the item pipeline, refund on failure.
- VERIFIED: watch-time earning never pays: `ApplyWatchTimeBatchAsync` (`CurrencyEarningService.cs:171`) has no caller outside tests (2026-12-13), while onboarding seeds an enabled watch-time rule.
- Chat earning role scale 0/1/2/3/5 vs rules 0/2/4/10/40 (`ChatEarningHandler.cs:83-95`): sub-only rules pay VIPs, mod rules never pay. Not re-checked.
- Gift-sub/resub earn nothing (`EngagementEarningHandler.cs:32-35`); no live-only or tier multiplier.
- Games: default seeding all-or-nothing, older channels lack drop_game/raffle/heist/crash (`GameService.cs:91-96`); `WinChancePercent ?? 0` makes duel/play_game always lose (:303-307); HouseEdge never read; 18+ consent has no grant UI (`GamesController.cs:131-149`).
- Giveaways: `GiveawayDrawnEvent`/`GiveawayOpenedEvent` have no handler, chat never told keyword or winner (`GiveawayService.cs:482-493`); first 100 entries only.
- Rewards: pipeline throw leaves redemption unfulfilled with no refund (`RewardRedeemedHandler.cs:243-250`); `AutomaticRewardRedeemedEvent` never published; queue first 25 only.
- Chat polls close only on next vote/list (`ChatPollService.cs:255-269`); no poll events. Unconsumed: `JarGoalReached`, `QuoteAdded`, `GamePlayed`, `SavingsJarInviteSent`; `CaptureSnapshotAsync` never called; no chat `!buy`/`!shop`/`!jar`; hardcoded English in `GameBuiltins`/`QuoteBuiltin`/`EconomyController`/`ScheduleController`.

### B4 Moderation, chat, community, analytics
- Bans list reads the local `community/bans` table, not Helix; unban never removes the row; Helix `GET moderation/bans` has no callers.
- Profile ban/unban bypass `ModerationService` (no mod-log, no attribution, broadcaster token): `CommunityController.cs:861-966`. Two separate moderator-notes stores.
- Delete fallback reports success blindly (`ChatController.cs:448-451`); trust picker writes a key nothing enforces (`CommunityController.cs:820-852`); `ChannelAnalyticsDailyProjection.cs:120-125` double-counts a gift bomb; failed follower/sub count shows 0 (`DashboardController.cs:112,125`).
- Analytics: fixed 30 days UTC, no range/metric picker. Moderators added by raw Twitch id; deny sends a null note. Never called: `community/stats`, `moderation/bans` GET/DELETE.

### B5 Music, TTS, media share, VTS
- Spotify token refresh POST never sets `SpotifyRequestTags`, so it shares the `Guid.Empty` partition (`SpotifyMusicProvider.cs:1616`). `ChannelSpotifyCredentialsService.SetAsync` swaps the client id without invalidating a connection minted under another app (`:48-87`).
- `!sr` races: in-flight check not atomic with push (`MusicService.cs:756-834`; pushes the new entry, not the head); `RemoveThrough` drops everything ahead of the started track (`SongRequestQueueReconciler.cs:68`); remove/promote/ban/`!wrongsong` act on stale list positions (`MusicService.cs:1248-1357`, `SongWrongAction.cs:75-131`): address entries by code; search has no `market=from_token` (`SpotifyMusicProvider.cs:312-313`). Instrumentation for wrong-track reports still wanted: `SearchAsync` logs nothing on success; "Queued track" logs no query or message id.
- Duplicate reply always says "someone" (`MusicService.cs:1951-2002`); `RequesterUserId` hardcoded null (:713); Cost/RequesterUserId not persisted (`SongRequestQueuePersistence.cs:116-130`); trust score unused by SR.
- TTS overlay test/skip/pause return 200 with no presence check (`TtsConfigController.cs:100-191`). Media share: cost charged before save, no refund; queue count not atomic (`MediaShareService.cs:119-182`). VTS model/expression are free text (`VtsActions.cs:131,193`).

### B6 Widgets, overlays, alerts, bundles, assets
- VERIFIED: alerts fire twice: the SDK's `Event` case feeds the generic overlay stream (payload a JSON string) into the same handlers as `WidgetEvent` (`OverlaySdkController.cs:375`, `OverlayAlertBroadcast.cs:65-69`). Not re-checked.
- Alert queue: queued with no overlay stays queued forever, no drain/skip/replay/pause (`AlertQueueService.cs:97-109`); every event kind enters the 100-cap queue (`OverlayAlertBroadcast.cs:74`); replay capture polluted by progress/test events (`WidgetAlertHandlers.cs:96`).
- Test button samples use the old shape (`WidgetTestEventController.cs:163-195`); with no widgetId it fires at every widget. `OverlayUrl` from `EventResponsesController`/`TtsConfigController` lacks the origin rewrite (loopback URL).
- `voice_trigger` offered but not in default subscriptions; no alert card for hype_train/shoutout/vip/mod; one template for all events, hardcoded English.
- Host page compares widgetId as raw Guid, so a ULID shows "not live" (`OverlayHostController.cs:73-75`); CSP blocks Google Fonts and self-hosted fonts (:144,150); vanilla page has no CSP.
- Bundles: export takes max `VersionNumber` not `ActiveVersionId`, drops `FilesJson` (`BundleExportService.cs:297-300`); import ignores the `CompileAsync` result (`BundleImportService.cs:931`).
- Assets: no video/font formats (`ChannelAssetService.cs:116-119`); name = filename stem, silent replace can change kind; no paging; used-by check scans dead versions and misses Settings/event responses.

### B7 Runtime stability
- Every token refresh re-subscribes the whole topic set inline (`EventSubResubscribeOnTokenRefreshedHandler.cs:57`); every non-2xx Helix response logs Warning (`TwitchHelixTransport.cs:393`).
- VERIFIED 2026-09-24: blue/green tug-of-war: the losing colour's welcome runs `CleanupOwnerStaleSubsAsync` (now `TwitchEventSubHostedService.cs:2949`), deleting rows whose `SessionId != mine`. Re-check that `BotLifecycleService` and `SubscribeAsync` are leader-gated.
- Still without lease: `StreamStatusPolling` (double journal), token refresh sweeps (in-process gate only), Kick/reconcile workers. `ChannelRegistryBootstrap` and `SongRequestQueueRestore` are leased but guard per-process state, so the loser never restores. Advisory-lock lease has no keepalive (`PostgresRunOnceGuard.cs`).
- Polly telemetry: no `SeverityProvider`, no Serilog override, so every retry/timeout logs WRN/ERR with stack traces (`ResiliencePolicies.cs`, `appsettings.json:4-10`).
- `EventSubConnectedEventHandler` clears needs_reauth on any welcome, so status oscillates. YouTube token provider has no needs_reauth short-circuit; all providers count 5xx/429 toward the 3-strike; `DECRYPT_FAILED` leaves the connection Connected (`IntegrationTokenVault.cs:369-375`).
- `TenantAccessGrantExpiryService.cs:49-63`: delay inside try, hot-spin on error. `MessageAutoModdedEvent` handled but never published.

### B8 Integrations, Discord, webhooks, admin
- VERIFIED: the Integrations bot row hit the platform bot endpoints (status needed IamManage, Disconnect = `DELETE auth/twitch/bot`, the deployment-wide bot); channel endpoints exist at `ChannelBotController.cs:217-233`. Switch the Vue client's Connect to the channel route.
- BYOC for YouTube/Discord/Kick writes the deployment slot (`SystemController.cs:396-460`): 403 for streamers, silent global swap for admins, no validation; only Spotify has a per-channel endpoint.
- Twitch is absent from the status list (`OAuthProviderRegistry.cs:31-40`), so a revoked login never shows; same for Patreon/Shopify/TreatStream. Federation page needs AuditRead but shows for every broadcaster; gateway/signer have no callers; six events have no consumer.
- Discord live-role config has no create endpoint or UI (`DiscordLiveRoleService.cs:48`); card says Connected with `NeedsReauth=false` hardcoded (`IntegrationOAuthService.cs:458-468`); no real test send; guild events unconsumed.
- YouTube missing-permission/quota only logs, never needs_reauth (`YouTubeLiveChatPollWorker.cs:229-242`). `IntegrationNeedsReauthEvent` has no consumer; `expired` status never written.
- Admin: quota overrides, remigrate, erase, export, rotate-encryption-key have no UI (`PlatformAdminController.cs:235-361`, `AdminController.cs:367`); Providers tab lists twitter/spotify slots nothing reads.
- Webhooks: rejected inbound not stored (`InboundWebhookDispatcher.cs:182`); outbound rows lack last delivery/failure; auto-disable never reaches the inbox. Inbox titles built around raw provider keys (`ActionRequiredInboxService.cs:228-232`).
- Admin plane owed: platform sound clips admin UI and audio swap on template update; GDPR console retry of a failed erasure from the Safety tab; announcements-to-tenants surface (not found); OBS/VTS admin presets; automation/IPC keys tab; actionable-error live proof (bot-not-moderator) on the dev box; publish the SDK types as a versioned npm package built by CI from `SdkTypeEmitter` (S-SDK-NPM); wire `GET /sdk/event-catalog` into an editor docs panel (S-SDK-DOCS-ATLAS).

### Security note
The legacy channel-wide overlay token is still a fallback in `WidgetService.ResolveOverlayTokenScopeAsync` (`WidgetService.cs:1601-1635`).

### Fix order (open items, severity first)
1. Security and integrity: V-A3 song-request min-trust gate.
2. Runtime: leader gates on BotLifecycle/Subscribe, leases for the remaining workers; needs_reauth truth (clear only on authenticated success, only `invalid_grant` counts, `DECRYPT_FAILED` distinct); V-A4 scopes at enable time.
3. Silent never-worked features: B3 catalog purchase, watch-time earning, chat-earning scale, giveaway announce, game seeding and `WinChance ?? 0`; B2 typed params; B6 double alert; B8 Integrations bot row.
4. `!sr` instrumentation and atomic in-flight claim; address queue entries by code.
5. Moderator-of-many and viewer flows (V-A2, V-A3, V-A5).
6. Form infrastructure: resource-typed `ResourceId` with option providers and the V-A6 inline-create affordance; typed 403 body; per-provider BYOC per channel; alerts page test/URL/queue controls; remaining raw-text and paging items.

Checked clean: impersonation JWT, tenant middleware fallback, audit rows, channel-list scoping, en/nl key parity, EventBus handler isolation, cooldown singleton, chat de-dup, bundle cache busting.

## usability-inventory-2026-09-24-findings-ledger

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

### L2 · Moderator of another channel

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

### L3 · Viewer (participant)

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

### L4 · Shell, navigation, settings, onboarding

- [ ] `TRUTH` SystemController.cs:127 — `configured` = "secret present" → a BYOC id without secret shows "shared client".
- [ ] BYOC card shown for every Broadcaster; 403 on SaaS; no revert-to-shared outside the wizard.
- [ ] `DEAD` ImportController.cs:45 — StreamElements import has no dashboard screen.
- [ ] Spec pages with no screen: participant "My Standing"/"My Data", icon-rail collapse (§2), global search.

### L5 · Automation authoring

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

### L6 · Rewards, economy, games, giveaways, quotes, polls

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

### L7 · Moderation, chat, community, analytics, home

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

### L8 · Music, song requests, TTS, sound, media share, VTS, OBS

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

### L9 · Widgets, overlays, alerts, bundles, assets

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

### L10 · Integrations, Discord, webhooks, federation, platform admin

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

### L11 · Runtime stability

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

### L12 · Scopes at enable time (owner A4)

- [ ] FeatureService.cs:176-224 — `ToggleFeatureAsync` flips `IsEnabled`; `RequiredScopes` metadata only, never compared to granted — refuse with `SCOPES_REQUIRED` + list; client opens additive re-grant; flip on success. **VERIFIED** (git grep `SCOPES_REQUIRED` in server/src: no hit, 2026-12-13)
- [ ] TwitchHelixTransport.cs:389-391 — every 401 publishes `TwitchHelixReauthRequiredEvent` (Twitch answers 401 for a missing scope) → "reconnect Twitch" at use time, every use, no scope named — `missing_scope` only when the body says so; record once per channel+scope.
- [ ] MissingScopeRecordingHandler.cs:44-77 — records only when a scope name was parsed; the transport parser now supplies it, so confirm end to end that a real missing-scope response records once per channel+scope.
- [ ] Same check on enabling a command/pipeline action tagged `[RequiresTwitchScope]`; on login diff granted vs required-by-enabled and raise one item.

### L13 · Dead links (owner A5) and no-hoops (owner A6)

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

### L14 · Onboarding friction (owner ask 2026-09-24: "as human friendly and frictionless as possible")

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

### L5b · Automation authoring — second pass

- [ ] `I18N` srv Commands/Builtins/GameBuiltins.cs:117-121 — win/loss reply is a raw interpolated string returned via `Result.Success`, bypassing `IBuiltinResponseComposer` (siblings at :95-102 use it) → cannot be overridden, retoned or translated; :112-113 pipes `played.ErrorMessage` verbatim.
- [ ] `I18N` MusicBuiltins.cs:235, 271-273 — volume replies + "Failed to set volume." bypass the composer.
- [ ] `I18N` UpdateUserInfoBuiltin.cs:196 — success string hardcoded; failure branch (:167-181) already composes.
- [ ] `I18N` WhisperBuiltin.cs:138-140 — both branches raw English; `sent.ErrorMessage` reaches chat verbatim.
- [ ] Voice triggers: `UpdateVoiceTriggerBody` has no `startingCount`; `currentCount` has no correction path → only delete-and-recreate.

### L6b · Supporters (S101) and live ops (S106) — concrete gaps

- [ ] `DEAD` srv Infrastructure/Supporters/Adapters/*.cs — 11 `ISupporterSource` adapters wired in DI (kofi, shopify, patreon, buymeacoffee, donordrive, pally, streamlabs, tipeee, streamelements, fourthwall, treatstream); the Supporters page must render one tile per backend-known source (check the Vue Supporters view).
- [ ] `DEAD` srv SupportersController.cs:1-122 — no `GET /supporters/sources`; `ISupporterSource.Capabilities` (SupporterDtos.cs:14-18: Kinds, ConnectionMode, RequiresOAuth) never exposed.
- [ ] SupporterConnectionService.cs:152-179 — client `upsertConnection` lacks `integrationConnectionId` → the Patreon OAuth-provision path is dead on the client; the connect form should vary by ConnectionMode (webhook / socket / poll / oauth).
- [ ] `Stream` nav group = Alerts, Schedule, Analytics only; polls/predictions/raids/ads/clips/markers are Home quick-actions; title/game/tags split across Schedule and Settings — one live-ops page.
- [ ] Live ops: active poll/prediction/ads loaded once; no hub subscription to poll/prediction progress → totals frozen (fails S106's own done-when).
- [ ] `DEAD` LiveOpsController.cs:567-595 — `POST markers` only; no list → markers are fire-and-forget.
- [ ] `DEAD` LiveOpsController.cs:30-37 — hype train, goals, charity, guest-star have zero controller surface (EventSub subscribed, nothing reads or manages them).
- [ ] `TRUTH` StreamController.cs:204-253 (:249-250) — `UpdateStreamInfo` echoes `Language=null`, `LastStreamedAt=null`; a client that replaces state with the echo blanks language + last-streamed until reload.

### L9b · Widgets — second pass

- [ ] `DEAD` srv Marketplace/LuckyFeatherBundle.cs:226-232 + WidgetService.cs:694-701 — marketplace preset ships 4 settings (idleText, stolenTemplate, bannerDurationMs, accentColor) but no `NaturalKey` is set on import and `WidgetSettingsSchemaProvider` has no entry → `WIDGET_NO_SETTINGS_SCHEMA`, dashboard says "configure through the code editor" (nothing routes there) — NaturalKey + schema for imported first-party bundles, or a generic key/value settings editor.
- [ ] `I18N` lucky_feather.vue:37, 75, 78, 94 — hardcoded English (idle text, "stole the Feather from", "found the Feather!", "Someone").
- [ ] lucky_feather.vue:155, 162, 182 — font-family and card colours hardcoded; only the border follows accentColor.
- [ ] lucky_feather.vue:100-107 — malformed `steal` push (readHolder null) swallowed with no banner.
- [ ] tts_audio.vue:56 — whole visual gated on `showIndicator`; with it off the source renders nothing, so placement cannot be re-verified in OBS.
- [ ] tts_audio.vue:34 — `durationMs` read from `tts_speak`; unverified the dispatch DTO sends it (else every flash is the 1500 ms guess) — check against the real DTO.
- [ ] tts_audio.vue:23 + FirstPartyWidgetCatalogue.cs (~15×) — `#9146ff` literal default duplicated instead of one shared constant.

### L10b · Platform admin — second pass

- [ ] AdminBillingController.cs:211-216 vs LimitedResourceRegistry.cs:41-81 — priced units and enforced limit keys are two lists that never show each other's numbers.
- [ ] Billing tier limit editor renders only keys already in `tier.limits`; an enforced registry key with no row is simply absent (resolves unlimited, BillingTierService.cs:113-116) — show every registry key.
- [ ] Per-tenant feature-flag override: tenant id typed by hand (tenant search-select exists on the Tenants tab), no confirm/preview (the global kill-switch shows a counted blast radius), and no list of existing overrides per flag. Re-check in the Vue admin feature-flag view.

### L8b · Music, TTS, sound, media share, VTS, OBS — second pass

- [ ] `DEAD` MusicController.cs:1-539 — no favourites and no history anywhere in the stack (no endpoint, no UI) — capability missing, not hidden.
- [ ] `RAW` SR "requested by" free text with no viewer lookup; combined with `RequesterUserId: null` → attribution to nobody. SR block form takes raw URI + title with no lookup; a typo blocks nothing silently.
- [ ] `PAGE` TtsQueueController.cs:46-51 — approval queue capped at 25, no load-more; no hub push.
- [ ] TTS has no cost concept anywhere (grep "cost" = 0 hits) — capability missing.
- [ ] `FEEDBACK` VtsController.cs:84-88 — bridge-token rotate: previous token dies immediately; the same unconfirmed rotate exists for OBS. Check both Vue views for a confirm.
- [ ] `TRUTH` VtsController.cs:56-64 ("full VTS API pass-through") — the UI sends only ModelLoad/HotkeyTrigger/ExpressionActivation; no raw request box (OBS has one) — add it or fix the claim.
- [ ] `DEAD` SoundClipsController.cs + Application/Sound (grep "hotkey" = 0) — no hotkey binding for sound clips; only chat `triggerWord`.
- [ ] SoundClipsController.cs:297-302 — only .mp3/.ogg/.wav by suffix; no upfront rejection or accepted-formats hint.
- [ ] `PAGE` PaginatedResponse.cs:37,45-49 — moderator media-share queue silently capped at 25 per status client-side; backend `GetQueue` (MediaShareController.cs:52-72) already accepts paging.

### L4b · Shell — second pass

- [ ] `TRUTH` first-run checklist is all-or-nothing: shown only when commands AND pipelines AND integrations are all empty; one test command hides the other two reminders — per-step checklist. Re-check in the Vue Home view.

### L11b · Runtime — second pass

- [ ] No lease (blue/green double-act): Commands/Jobs/ScheduledPipelineExpiryService.cs; Rewards/Jobs/RedemptionTimerExpiryService.cs; Identity/Jobs/TenantAccessGrantExpiryService.cs (on top of its hot-spin); Platform/Scheduling/IntegrationTokenBootSweepService.cs (one-shot, unlike its leased siblings ChannelRegistryBootstrap / SongRequestQueueRestore / DiscordLiveRoleReconciliation).
- [ ] `DEAD` zero-reference event types: ChannelJoinedEvent, ChannelLeftEvent, StreamStatusChangedEvent (StreamStatusPollingService journals directly instead), CommandFailedEvent, IntegrationErrorEvent, FeatureToggledEvent — delete or wire (owner call: several look like the missing publish for feedback items elsewhere on this ledger).
- [ ] AuthService.cs:1079-1083 — `ConnectChannelBotAsync` `IgnoreQueryFilters` without `DeletedAt == null`/`IsActive` (siblings :1137-1140, :1167-1170 have it) → resurrects a soft-deleted ChannelBotAuthorization.
- [ ] Empty catches: Platform/Eventing/IWebSocketChannel.cs:65 `catch (WebSocketException) {}`; TwitchEventSubHostedService.cs:177 and WebSocketEventSubTransport.cs:507 `catch (OperationCanceledException) {}` without checking the stopping token.
- [ ] SQLite/Postgres: PickListService.cs:72-73 and QuoteService.cs:199-202 use `EF.Functions.Like` (case-insensitive on SQLite, sensitive on Postgres) — WidgetGalleryService.cs:75-76 already documents and avoids this; apply the same.
- [ ] Sync-over-async: CustomCode/ScriptHostBridge.cs:165, 276, 288 (`GetAwaiter().GetResult()` on paint resolve, chat send, storage — the Jint bridge blocks its thread); Platform/Deployment/DeploymentModeResolver.cs:43-44 (startup, confirm never mid-request); Obs/Transport/DirectObsTransport.cs:535 + Vts/Transport/DirectVtsTransport.cs:445 (`Dispose` wraps `DisposeAsync`; check the tray host's shutdown thread); JintVueSfcCompiler.cs:143 `_gate.Wait()`.

### L16 · Backend rule-compliance sweep

- [ ] License header missing on the Migrations.Sqlite migration bodies (e.g. 20260624064552_Initial.cs): neither `// <auto-generated />` nor the SPDX header (Designer files have it). The Postgres set (`Platform/Persistence/Migrations/*.cs`) is missing both too; one scripted pass fixes both.
- [ ] 15 controllers inject `IApplicationDbContext` directly (rule: repository + IUnitOfWork): AdminController.cs:46, ChannelsController.cs:35, ChatController.cs:45, CommunityController.cs:42, DashboardController.cs:44, DiscordOAuthController.cs:40, IntegrationsController.cs:37, ModerationController.cs:49, PermissionsController.cs:32, RewardsController.cs:36, StreamController.cs:40, SystemController.cs:39, TtsConfigController.cs:40, ViewerDataController.cs:38, WidgetTestEventController.cs:37.
- [ ] `I18N` ModerationController.cs — 9 `Result.Failure("<literal>")` (the only controller with literal failures; `grep -n 'Result.Failure("'`); 4 Infrastructure files call `chatProvider.SendMessageAsync` directly — confirm each goes through the composer.
- [ ] `NoMercyBot` remains only in comments + the legacy DB locator path (DefaultLegacyDatabaseLocator.cs:16,30; SubscriptionEventHandlers.cs:98; TtsDispatchService.cs:654) — acceptable, but CLAUDE.md should carve out the legacy-locator exception explicitly.

### L17 · Uncovered areas + built-but-unreachable inventory

- [ ] `DEAD` SdkController.cs:59-73 — `GET sdk/event-catalog` (wire name + tier + JSON Schema per event) never called; the editor only fetches `types.d.ts` → no event browser / docs panel.
- [ ] `DEAD` IpcDevModeController.cs:53,64,75,101 — IPC key CRUD with no UI (confirm intended CLI-only).
- [ ] `DEAD` PlatformAnalyticsController.cs:32 — `GET platform/analytics/stats` no consumer.
- [ ] GdprController.cs:109 + GdprBuiltins.cs:82-121 — erasure scope always "deployment"; `RequestErasureRequest.Scope` never selectable.
- [ ] tools/streamdeck — not re-verified against the current `automation/v1/music/*` routes (AutomationDataController.cs); diff owed.

## usability-inventory-2026-09-26-admin-and-authoring

Owner ask: the ADMIN side and the AUTHORING side always get too little attention. This audit checks
(1) writing the bot's own behavior (code scripts, widgets, pipelines) and the help a user gets while
doing it, and (2) platform-admin control over every user-facing feature, globally. Builds on
`usability-inventory-2026-09-24-findings-ledger.md` (L5, L9, L10, L17).

**Headline:** both areas are in better shape than the framing implied. The code/widget editor is a real
Monaco instance with live TS diagnostics and generated types. Feature flags and the platform-content
plane have a complete global layer + admin API + admin UI + publish-with-blast-radius chain. The real
gaps are narrow and listed below.

### Authoring, what exists

- Editor: real Monaco (`server/src/NomNomzBot.Api/Assets/editor/editor.js:45-47` loads `monaco-editor@0.52.2`), inlay and parameter hints, bracket-pair colorization, sticky scroll, quick suggestions (`:397-428`), the real TypeScript language service (`:372-395`), a real `file:///` model per project file so cross-file imports resolve (`:164-178`), command palette, fuzzy file-open, problems panel with click-to-jump, cross-file search, 8 themes. The dashboard mounts this page.
- Types cannot drift: `SdkController.cs:43-53` (`GET /sdk/types.d.ts`) is generated live by `SdkTypeEmitter.EmitTypeScript` via reflection over the running server's event types, then fed to Monaco as an extra lib (`editor.js:393`). Widgets and scripts share the editor; the `sdkTypes` context differs (`"widget"` = Public tier, `"script"` = Broadcaster tier, `SdkController.cs:26-27`); widgets also get a fire-bar/live-preview panel.
- Sample payloads are real: `EventSamplePayloads.cs:42-52` copies each external-event fixture verbatim from its translator test; internal events fall back to reflecting the real C# type (`ReflectionSampleGenerator.cs:19-28`).

### Authoring, open

- **No published npm SDK package.** Types are reachable only from a running server (`/api/v1/sdk/types.d.ts`). Publish a versioned `@nomnomzbot/sdk-types` from the `SdkTypeEmitter` output in CI (never hand-copied); keep the live endpoint unchanged. Done-when: `npm view @nomnomzbot/sdk-types` shows the version of the deployed server. (git grep `sdk-types` in tools/, .github, package.json: no hit, 2026-12-13.)
- **`GET /sdk/event-catalog` (`SdkController.cs:59`, per-event JSON Schema) has no caller in the editor.** Add a browsable events panel to `Assets/editor/index.html` / `editor.js`: wire name, tier, schema per event for the current context, and an "insert `nnz.on(...)` stub" action. (git grep `event-catalog` in the editor assets and dashboard views: only the Webhooks view.)
- **No snippets, starter templates or plain-language error wrapper.** Guidance is SDK autocomplete plus a problems panel; errors are raw TS or compile strings.
- **Pipelines are the weak authoring surface** (see ledger L5): backend-declared field kinds dropped, `ResourceId` fields without a resource type are free text for OBS/VTS/game/Discord, and typed values travel as untyped strings.

### Platform admin, what exists

- `PlatformContentController` lets an admin author platform-owned content centrally, with a publish-preview then confirm flow that shows a counted blast radius. Kinds (`PlatformContentKinds`): `command`, `widget`, `pipeline`, `code_script`, `event_response`, `timer`, `reward`, `pick_list`.
- Platform content is not `ITenantScoped` (`PlatformContentDefinition.cs`). A tenant row is a copy with a nullable provenance pointer (`PlatformSourceVersion`), never a live FK. Publish updates every untouched copy. A copy whose live hash no longer matches the hash recorded at install or last sync counts as skipped, unless the admin publishes in Force mode (needs `ContentPublishForce` and a publish note).
- `WidgetGalleryController` is the platform-wide widget marketplace, gated on the IAM permission `gallery:review` (`WidgetGalleryController.cs:22-24`).
- Feature flags: global `FeatureFlag` + ramp, `FeatureFlagOverride` per tenant, `FeatureFlagAdminController.cs:32` (IAM-gated), and an admin UI. Compliance (GDPR) erasure console exists in the dashboard (`dashboard/src/views/dashboard/admin/AdminDataRequestsView.vue`).

### Platform admin, open (2026-12-13)

- **Four seed-only families with no runtime admin path** (changing them needs a code change and a deploy; the gap is absence, not a misleading UI):
  - Event-response defaults: `EventResponsePresetCatalog.cs:29` is a static C# class. Highest value of the four. Make the catalogue DB-seeded and admin-editable with new channels seeded from it, following the `FeatureFlag`/`FeatureFlagOverride` shape (global row + optional per-tenant override). Spec it as its own slice first: it changes seed architecture.
  - `ActionDefinition` (permission defaults): a DB table written only by `ActionDefinitionSeeder.cs:36-89`; no admin controller references it (git grep in `Controllers`: no hit). Cheapest to close: add an admin controller + UI, no schema change.
  - TTS voices: `TtsVoice` is seed/sync-populated (`TtsVoiceSeeder.cs:24`, `TtsVoiceCatalogSync.cs`); no admin edit path.
  - Builtins (`BuiltinResponseComposer`, `BuiltinCommandCatalog`): code-only by design.
- The pipeline action-type catalogue is code by documented convention (a new `ICommandAction` class, found by DI scan). That is a design choice, not a slice. Inferred, not read at the DI registration.
- **Announcements to tenants:** no admin controller or UI. Only one grep pattern was tried; try "broadcast"/"banner"/"message-tenants" before calling it confirmed-absent.
- **OBS / VTS admin presets:** `ObsController` / `VtsController` are channel-scoped (inferred from sibling convention, not read line by line); no platform preset layer.
- **Automation / IPC keys admin tab:** the key-issuing APIs exist (`AutomationTokensController`, `AutomationPairingController`, `IpcDevModeController`); no admin view is confirmed.
- **Sound-clip platform asset store:** `SoundClipsController` is per-channel; no platform clip library.
- **Channel-point reward presets:** `RewardsController.cs` has per-channel CRUD to copy from. Add an admin-authored, channel-installable preset (new content kind, or a lighter parallel table). Done-when: an admin publishes a reward preset and a streamer installs it.
- Per-tenant feature-flag override needs a confirm step and a list of existing overrides per flag (ledger L10b).
- Billing tier / spam-defense save-to-read-back round trip was not traced hop by hop.

## usability-shortcomings-audit-scope-and-plan

Sits beside `stability-audit-scope-and-plan.md` (F-series) and `widget-quality-audit-scope-and-plan.md`.
Written 2026-08-22. Condensed 2026-12-13: every item that cited the removed KMP app (`app/`, `.kt`)
is gone, and so are items proven fixed. Section ids (A1..A6, B1..B7, C0..C7, D, E) are kept because
`SHORTCOMINGS-EXECUTION-PLAN.md` and `BUILD-TODO.md` refer to them.
Items not re-checked on 2026-12-13 are marked "not re-verified": check the code before you act.
Paths are relative to `server/src/NomNomzBot.*`. Dashboard (Vue) items need a fresh audit; none are listed here.

Removed as fixed: C3 YouTube scope (`OAuthProviderRegistry.cs:230-239` now requests `youtube.force-ssl`);
B3 `WarningAcknowledgedEvent` handler (`WarningAcknowledgedBroadcastHandler.cs:23`).

### Part A — owner-reported

#### A1. `!raid <user>` runs only half
- No `!raid` builtin (`Infrastructure/DependencyInjection.cs:883-910`).
- `Stream/PipelineActions/ShoutoutAction.cs:145-164`: cooldown skip returns `Success("skipped")`, silent. Fix: surface the skip, or let `start_raid` bypass the cooldown.
- Raid POST uses the broadcaster token (`TwitchRaidsApi.cs:46-57`), shoutout uses the bot token. One can be dead while the other works.
- `ChatMessageHandler.cs:926,942-943`: `{target}` strips `@`, `{args.N}` does not. Fix: strip in both.
- Fix: ship a first-party raid preset (shoutout, Helix raid, countdown, optional OBS scene and Spotify pause). Legacy flow: `nomercy-bot/.../commands/Raid.cs`.

#### A2. Spotify connected by a non-owner on SaaS
- Dev-mode Spotify app allows 25 accounts; nothing in `DEPLOY.md` says so. One shared client id (`SystemCredentialsProvider.cs:45-59`), no per-channel BYOC (`OAuthProviderRegistry.cs:205`).
- `Music/SpotifyMusicProvider.cs:627,1019,1073,1118,1144,1187` return null on 401/403: shown as "nothing playing". Fix: a visible `needs_reauth`/`forbidden` state, and a chat reply to `!sr`.
- Music reads the `Services` mirror (`SpotifyMusicProvider.cs:1209`, `MusicService.cs:574`), written only in the OAuth callback (`MusicProviderTokenMirror.cs:56`). Refresh needs client id/secret sealed in that row (`:1271-1293`). Fix: read the vault.
- Redirect URI = request origin (`IntegrationOAuthService.cs:134,424`).
- Fix: add a "Test connection" button that calls `/v1/me`.

#### A5. TTS multi-voice segments in one utterance
- `Tts/PipelineActions/PlayTtsAction.cs:35-79`: one text + one voice, no `bypassQueue` (spec `tts.md` §6 lists it). `TtsSynthesizeAction.cs:55-120`: one clip per call.
- `ITtsDispatchService.cs:34-37,88-99`: single `Text` + `VoiceIdOverride`. `ResolveVoiceAsync` (`TtsDispatchService.cs:647`) is reusable per segment.
- `PipelinesController.cs:89-108`: action catalogue has no field schema, no list field kind.
- Fix: amend `spec/voice-sound.md` (section tts) §6 to a segment list; one `tts_speak` payload with ordered `{text, voice, audioUrl, durationMs}`; implement or drop `BypassQueue`; ship the "sub streak redeem" preset.

#### A6. Discord go-live is primitive
- Triggers closed set `go_live|new_clip|schedule|milestone` (`Discord/DiscordNotificationConfigService.cs:33-36`). No `go_offline`, no `hype_train`. Only `ChannelOnlineEvent` has a handler (`DiscordGoLiveNotificationHandler.cs:26`).
- `SendDiscordNotificationAction.cs:26-45` takes only `trigger_type` + `dedupe_key`. Spec `discord.md:427-429` promised own channel + template + embed.
- `DiscordLiveRoleService` exists; no endpoint or UI to edit its config row.
- Event Responses has no Discord preset (`EventResponsePresetCatalog.cs:108`).

### Part B — by area (not re-verified, written 2026-08-22)

#### B1. Commands, event responses, timers, triggers, pipelines
- `EventResponseExecutor.cs:78-97`: `overlay` response type hits a no-op default. Implement or drop.
- `ChannelRegistry.cs:412`, `TimerService.cs:240-245`, `EventResponseExecutor.cs:138-145` ignore `Pipeline.IsEnabled` (`Pipeline.cs:39`).
- `TimerService.cs:139-143`: null `LastFiredAt` fires within 30 s (stability F8). `:52,152-156`: `_messageCountAtLastFire` empty after restart, never pruned.
- `TimerManagementService.cs:184-185`: rename has no duplicate-name check.
- `EventResponseService.cs:59-77`: Delete re-seeds the row; GET seeds inside `ListAsync` (race). Move seed to onboarding.
- `CommandService.cs:113` + `ChannelRegistry.cs:430-436`: no alias collision check.
- `ChatMessageHandler.cs:685-715`: chat triggers have no order; a cooling trigger `return`s and blocks the rest (`:692-694`). Add order, `continue` on cooldown.

#### B2. Rewards, economy, games, giveaways
- `RewardDtos.cs:76`: `Response` missing from `UpdateRewardRequest` (`:93-113`); `ActionType`/`ActionSettings` (`:83-84,105-106`) stored, no consumer.
- `EconomyLeaderboardService.cs:198` stores the numeric Twitch id as `DisplayNameSnapshot`.
- `LiveGameEngine.cs:462-484`: settlement failure marks Settled, stakes not refunded. `:319-321` joiner who cannot pay dropped silently. `LiveGameRunner.cs:63-75`: throwing tick loops forever, blocks new rounds.
- `Giveaway.cs:71`: `ClosesAt` never assigned, no auto-close. `GiveawayDtos.cs:47-48,53`: eligibility/weighting/prize pipeline not settable. No endpoint lists entries.
- `SavingsJarsController.cs:36-150`: no update/delete for jars.

#### B3. Moderation, chat, community
- Built, no consumer: AutoMod settings (`ITwitchModerationApi.cs:377,383`), held-message check/manage (`:362,369`), clear chat (`:232`), add/remove moderator (`ITwitchModeratorsApi.cs:33,40`; VIP has endpoints `CommunityController.cs:914,929`).
- `AutoModerationEngine.cs:46-92` supports per-filter action/duration/regex/exempt roles; DTO `ModerationDtos.cs:172-181` carries only flags + thresholds.
- `AutoModerationEngine.cs:243-265`: empty allow-list + link filter blocks every link. `:267-286`: invalid regex falls back to substring.
- `ModerationController.cs:1084-1091`: stats count with `Contains("ban")`, double-counts unban/automod.
- `CommunityController.cs:815`: ban sends a canned reason, no timeout option.

#### B4. Music, song requests
- `MusicService.cs:415,170`: `AddToQueueAsync` bool discarded, viewer told "Added" when nothing queued. `SpotifyMusicProvider.cs:1486-1515`: NO_ACTIVE_DEVICE swallowed. `:271-294`: auth failure returns `[]` = "No tracks found".
- No route serves `/sr/@{login}` (SPA fallback `Program.cs:878`). Build the page or drop the link.
- `MusicConfigDtos.cs:16-24`: no cost, max-duration, per-user-cooldown.
- `MusicStatePollingService.cs:64,141`: 1 s serial tick over all channels.
- `PublicSongRequestController.cs:30` uses the shared `api` rate-limit policy (spec: `public-sr`). `:96` `RequestedBy` is free text and the fair-queue key.

#### B5. Overlay and widget setup
- `WidgetService.cs:1224`: one channel-wide `OverlayToken` in every URL; rotation kills all sources, no grace (`OverlayHub.cs:55`). Wanted: per-widget rotatable tokens.
- No connected/last-seen (`OverlayHub.cs:66,114`; `WidgetConnectedEvent` never raised). `OverlaySdkController.cs:105-125`: rejected handshake = blank overlay, silent retry; re-join does `location.reload()`.
- `WidgetSettingsSchemaDtos.cs:38-49`: no asset/sound/font field types.
- `ChannelAssetService.cs:23-24`: 8 MB / 64 MB limits never shown.
- `OverlayHub.cs:26,72-73`: one widget per connection (second join orphans first); `:48,55` token in query string, full scan, no throttle.

#### B6. Onboarding, settings, integrations
- `ChannelService.cs:306`: the "auto-join" toggle writes `Channel.Enabled`, the master kill switch (`ChannelRepository.cs:32`, `*ReconcileService.cs:81-82`, `BotModGrantOnBotAuthorizedHandler.cs:53`). Give it its own column.
- `ChannelService.cs:308`: `User.Timezone` never read. `:304`: `Channel.Language` never consumed, overwritten at onboarding (`ChannelInfoSeedOnOnboardingHandler.cs:85-88`).
- `SetupWizardDtos.cs:88-91`: client secret optional, copy says generate one.
- No action-required / notification centre; needs-reauth shows only on Integrations.

#### B7. Runtime stability
- `WebSocketEventSubTransport.cs:451-453,546-547`: clean close reconnects with zero delay; 4003/4004 spins. Backoff on every re-entry.
- `TwitchEventSubHostedService.cs:914-919`: `ReconnectAsync` restarts only the bot session; broadcaster sessions stay dead.
- `Program.cs:152-170,774-777`: no SignalR backplane. `ChannelRegistry.cs:29,118-210` process-local cache; `IEventBus` in-process (`DependencyInjection.cs:787-790`). `WithStatefulReconnect` appears only in a doc comment (`ApiSignalRExtensions.cs:84`): check.
- OAuth refresh has no per-connection lock (`TwitchAuthService.cs:251-262`, `KickAccessTokenProvider.cs:124-134`, `YouTubeAccessTokenProvider.cs:78-83`); Twitch rotates refresh tokens, so races give `invalid_grant` (`IntegrationTokenVault.cs:230-244`). `TokenRefreshService.cs:35-44` Twitch-only, first tick after 30 min.
- Four workers spin without backoff when the tick throws: `YouTubeLiveChatPollWorker.cs:83-96`, `ScheduledPipelineExpiryService.cs:50-58`, `TimerService.cs:75-83`, `RedemptionTimerExpiryService.cs:49-60`.
- `DependencyInjection.cs:806-807` sync Redis `Connect`; `Program.cs:487-495` health check builds a multiplexer per probe.
- `UnitOfWork.cs:25-26` nested `BeginTransactionAsync` orphans the outer one. `DatabaseHealthCheck.cs` dead, Npgsql-hardcoded.

### Part C — multi-platform

- C0: `UserIdentityService.cs:152-158` `LinkAsync` returns `IDENTITY_ALREADY_LINKED` (absorption unbuilt); `IViewerMergeParticipant` has no occurrence; `ViewerRowAbsorbedEvent` (`UserIdentityEvents.cs:48`) no publisher. Entities keep `ViewerTwitchUserId`/`SubjectTwitchUserId` with no provider column (`CurrencyAccount.cs:25`, `UserTrustScore.cs:31`, `GiveawayEntry.cs:31`, `LeaderboardSnapshot.cs:27`). `Domain/Platform/Enums/PlatformType.cs:14` is a dead second platform enum. Fix: build link + absorption; rename to `*ExternalUserId + *Provider`; delete `PlatformType`.
- C1: commands, timers, event responses and moderation are per-tenant and origin-blind (`ChatPlatformRouter.cs:119-129`, `TimerService.cs:103-108`, `SubscriptionTranslators.cs:19-26`: Twitch vocabulary only). Go-live form: YouTube rejects category/tags (`StreamController.cs:220-364`, `YouTubePlatformApi.cs:51,62`). Viewer count Twitch only (`StreamStatusPollingService.cs:104-143`).
- C3 YouTube: `YouTubeLiveChatClient.cs:61` maps every 403 to `MISSING_SCOPE`; `:428` `MapMessage` ignores `snippet.type`; `:51` `maxResults=1`; `:178` >200 chars fails closed. `YouTubeLiveChatPollWorker.cs:50,150` flat retry; `:60` per-process poll state; `:386` `UserLogin` = lowercased display name. `ChannelOnlineHandler.cs:115`, `TimerService.cs:96`, `ChatMessageHandler.cs:121`: `IsLive` only from Twitch. No YouTube translators for super chat, membership, gifting. `YouTubeChatPlatform.cs:127` unban is a log-only no-op. `ChatPlatformRouter.cs:127` fallback can run YouTube moderation on Twitch. `SystemController.cs:159` calls credentials "optional". `StreamStatusPollingService.cs:105` never reads `concurrentViewers`. Not re-verified.
- C4: X is login only (`TwitterLoginProvider.cs:30`; decided D3: sibling platform later). No cross-post or announcement-target registry.
- C5 viewer persona: `GdprController.cs:29-30` and `AuthController.cs:120-276` identity link/unlink endpoints, `TtsConfigController.cs:362-403` `me/voice`, `CommunityController.cs:948` `me/standing` exist; the Vue dashboard needs a viewer surface (check). No viewer giveaway-entry endpoint (`GiveawaysController.cs:46-167`).
- C6 moderator of many channels: `ChannelsController.cs:166-314` moderated-channel discovery is Twitch only. `ManagementRoleReconcileService.cs:80-83` walks `Enabled && IsOnboarded` only; dead token skipped silently (`:93-94`). No multi-channel moderator spec in `moderation.md`/`stream-admin.md`. Owner decision: spec the persona first.
- C7: no `!songhistory` builtin; no played-track history exists.

### Part D — platform admin (not re-verified)
- `PlatformIamService.cs:171-236,324-371` assign/revoke/create/deactivate write no `IamAuditLog` row. `:106-169` create non-transactional. `:163/:66` acting principal `Guid.Empty` on self-host. `:335` last `iam:manage` holder can be removed. Helper duplicated in `PlatformAdminController.cs:186-191` and `PlatformIamController.cs:145-152`.
- `IamCatalogSeeder.cs:101` billing role read-only; `AdminBillingController.cs:55-86` gates on `iam:manage`; `billing:refund` never enforced. `ComplianceController.cs:42` gated on `tenant:access`.
- `IamAccessEvaluatedEvent` (`PlatformIamService.cs:79`) and `TenantAccessGrantedEvent` (`PlatformAdminService.cs:250`) have no consumer. `FeatureFlagAdminService.cs:87,136,161` flag changes unaudited.
- `UserIdentityService.cs:308` `MergeIdentitiesAsync` has no call site. `PlatformAdminService.cs:288-291`: operator ends only own grant; `:50,54,97` + `AdminService.cs:79` no `IgnoreQueryFilters`. `AdminService.cs:63` status hardcoded `"healthy"`, `:89,175` counts `0`. No rate limiting on admin controllers.
- Support access grants no channel-plane capability (`RoleResolver.cs:107-191`); impersonation needs no open support session.
- System content is code-seeded; no system-level command/pipeline presets; `Widget.cs:25-65` has no `IsSystem`.

### Part E — other surfaces (not re-verified)
- E1: hype train, goals, charity, guest star built server-side with no dashboard consumer. `EventStoreController.cs`: no list/query. Webcal built (`LiveOpsController.cs:433`), no client.
- E2: `GetNext` (`MediaShareController.cs:78`) has no consumer; `MediaShareSubmittedEvent`/`PlaybackChangedEvent` no handler. `SoundClipOverlayNotifierAdapter.cs:34-38` passes null handle. VTS: no probe (`VtsController.cs`).
- E3: `OutboundWebhookDispatcher.cs:277` backoff uncapped, no jitter; `:144,63-64` delivery inline on the bus thread; `WebhookRetryProcessor.cs:43-47` ignores Result. `CustomDataPollService.cs:143-223` failures log-only, no auto-disable. `FederationOptInService.cs:47-79` unvalidated. `ScriptHostBridge.cs:96` unwired capability returns null.
- E4: `SupporterUserId=null` always (`SupporterIngestService.cs:110`, `SupporterEconomyRewardHandler.cs:50`), `Units:1`; status never resets (`:124`). `PickListService.cs:289` no anti-repeat. `UsageQuotaExceededEvent`/`SubscriptionTierChangedEvent` no consumers; `free` tier seeds zero limits.
- E5: `/health/version` always 1.0.0.0; `/health/ready` ignores migrations + EventSub; no rollback or backup verb; nothing prints the saas-restriction notice at boot.
- E6 security: `Program.cs:256-265` hardcodes HS256, no `ValidAlgorithms`; 7 controllers bypass `BaseController` (`DiscordInteractionsController`, `InboundWebhookController`, `OAuthRelayController`, `OverlayHost`, `OverlaySdk`, `OverlayVueRuntime`, `ObsBridgeHost`); `sid` never checked; `AuthController.cs:552` refresh token in URL fragment, `:1079` custody by `?client=`; no CSP/HSTS; `SystemCredentialsProvider.cs:50` key rotation blanks secrets silently. Contract: 157/617 operations without response schema. Keep the HtmlSanitizer/AngleSharp CVE pins.

Remediation order: see `SHORTCOMINGS-EXECUTION-PLAN.md` (B4/A2 music, B7 runtime, A1, TTS slice, form infrastructure, A6 Discord, B1, B3, B2, B5, B6).

## stability-audit-scope-and-plan

Scope: reply mentions, `IsEnabled` round-trip, command/event/timer input and output, config write-path validation, webhooks, moderation, TTS, sandbox, economy. Open findings only (re-checked in code 2026-12-13); fixed ones (`85e7e3ee`, `de582e91`, `f707dce4`) are deleted. Order = fix order.

Runtime findings from the usability audit that belong here: its §B7 (EventSub reconnect, revoked events, no-backoff workers, SQLite WAL, OAuth refresh lock, SignalR backplane), §B4 and §A1.

| # | Sev | Where | Problem | Fix |
|---|---|---|---|---|
| F5 | MED-HIGH | `Commands/Jobs/TimerService.cs:216-218` (`if (!fired) return;` before `LastFiredAt = now`), `FireMessageAsync` returns false at `:~300` | A failed send or blank text never stamps `LastFiredAt`: the timer retries on every 30 s tick, with no operator signal | Stamp `LastFiredAt` whatever the outcome (keep the round-robin advance tied to a real send). Auto-pause (`IsEnabled=false` + dashboard notice) after N consecutive failures |
| F15 | MED | `Tts/TtsDispatchService.cs:86` (`RequestSpeakAsync`; only `_preparationGate` at `:62`) | No per-channel cap on pending TTS requests; a spammed redemption floods the overlay and paid providers | Bound concurrent/pending requests per channel |
| F2 | HIGH | `Commands/TimerManagementService.cs:205,297-298` | `IntervalMinutes` copied through with no floor, ceiling or negative check (no min-interval anywhere in the server) | Tier-scaled minimum in Create and Update (`limits-safety-baseline-then-tier`) |
| F8 | MED | `TimerManagementService` toggle/update; `TimerService.cs:235` | Re-enabling an old timer fires on the next tick because `LastFiredAt` is untouched | Stamp `LastFiredAt = now` on false to true |
| F6 | MED | `Platform/Templating/TemplateResolver.cs:27` (unknown key renders as written) | A variable valid only in another trigger context, or a surface with no save check, leaks raw `{{var}}` into chat; missing `{{args.N}}` has the same cause | Render unresolved variables as empty; extend the save check (`TemplateHelperValidator`) to every template surface |
| F7 | MED | `Commands/CommandService.cs` create/update (no `IBuiltinCommandCatalog` use; only `BuiltinCommandService.cs:31` has it) | A custom `!uptime` silently overrides the builtin (custom resolves first) | Reject or confirm on builtin-name collision; flag shadowed builtins in the list |
| F9 | MED | `Platform/RateLimiting/CooldownManager.cs:27,77` | Separate `IsOnCooldown`/`SetCooldown` (TOCTOU); unproven for Kick webhook ingest; in-memory only (resets on deploy, wrong across instances; `commands-pipelines.md` §3.11 wants DB write-through) | Atomic try-acquire; owner decides: DB write-through now or defer |
| F10 | MED | `Commands/Persistence/EventResponseConfiguration.cs:55` (non-unique index), `Platform/Eventing/EventResponseExecutor.cs:144` (`FirstOrDefaultAsync`, no order) | Duplicate enabled responses per (broadcaster, event type): undefined winner | Unique (partial `WHERE IsEnabled`) index, or define ordering |
| F17 | LOW | `Moderation/ChatFilterService.cs:183` (compile check; 100 ms match timeout at `:38,344`) | A catastrophic-backtracking pattern silently never matches; no save-time feedback | Probe at save, warn |
| F18 | LOW | `Moderation/EventHandlers/ChatFilterExecutionHandler.cs:79` | Only the oldest matching filter enforces; a stricter newer one is shadowed with no warning | Conflict warning |
| F19 | LOW | moderation Helix calls | No idempotency: "already banned/timed out" from Helix (AutoMod plus our filter) surfaces as an error | Treat as satisfied |

Owner-judgment notes, no fix needed: in-flight pipelines finish under the role resolved at admission (gate-at-admission). Extra args are uncapped but harmless. Error surfacing (`Result.Failure` to RFC7807) is sound; the gap is what gets validated (F2, F7). YouTube `SendReplyAsync` degrades to a plain send: intentional platform limit.

Checked clean: inbound webhook auth (constant-time, HMAC, 10-min replay window); outbound webhook SSRF (allowlist at create and delivery, DNS pin, no redirects) and retry worker (`DependencyInjection.cs:597`, backoff, auto-disable after 20); `ScheduledPipelineService` live reads and no double-fire; CodeScript sandbox limits and single-pass template output (Wasmtime executor is a fail-closed stub); `long` currency balances.

## widget-quality-audit-scope-and-plan

Scope: first-party overlay widgets (`server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets`, 25 `.vue` files on 2026-12-13), pipeline/command authoring ergonomics. Fixed items are deleted (field-name contract, `chat_box.vue` layout, fire-bar samples, `test-run` wiring, step branching UI, helper picker, the dashboard chat colour item of the removed KMP app). Related open work lives in `usability-shortcomings-audit-scope-and-plan.md` (§A3-A7 TTS and helper picker, §B5 widget setup).

### Decided

- **Drop game**: the old RNG-only mechanic is replaced by the SeedlingDrop design (`spec/economy-engagement.md` section drop-game, `S-DROP-*` slices in the execution plan). `Games/Catalog/DropGame.cs:53,88` still draws target and seed from `IGameRandom`; skill input, proximity score and leaderboard are in that spec, not here. Open here: `drop_game.vue` shows a plain dot, no numeric proximity score although the server sends `distance`.
- **Multi-file widgets**: the compile pipeline already supports them (`EsbuildWidgetBuildService.BuildVueAsync`, `WidgetVersion.FilesJson`, `Domain/Widgets/Entities/WidgetVersion.cs:37`). First-party widgets still ship as one asset in `WidgetGalleryItem.SourceCode` via `FirstPartyWidgetCatalogueSeeder`.

### Open

1. **Per-widget polish** (lowest urgency, batch): `countdown_timer.vue` has no completion transition; `emote_wall.vue` binds a chat-fragment shape not confirmed populated; `raffle.vue` blank-winner text on an empty round; `sr_queue.vue` and `tts_caption.vue` have no backend DTO (pipeline-only) and the speaker label may show a raw user value, not a display name; schema under-covers colour/position for game widgets; not audited: `lucky_feather.vue`, `media_share.vue`, `raid_recap.vue`, `stage.vue`, `music_player.vue`, `audio.vue`.
2. **Template helper expansion**: text transforms shipped (`{transform.*}`). Missing: math beyond `random.number.<n>`; date/time formatting beyond `time`/`time.utc`/`date`; inline conditional; reading any step output but `last.output`; helpers with arguments still parse per feature instead of the general `{{namespace.key:arg1:arg2}}` grammar (`commands-pipelines.md` §6.3). Re-check `{{stream.viewers}}` is populated (earlier audit: registered, never filled, `TemplateResolver.cs:408`).
3. **Component splitting** (needs the file-set source column on `WidgetGalleryItem` and a seeder that embeds a file set first). Sizes 2026-12-13: `chat_box.vue` 1730, `now_playing.vue` 495, `alerts.vue` 475, `redemption_alert.vue` 272. Proposed splits, each its own slice:
   - `now_playing.vue`: `NowPlayingCard.vue` plus a `useSpotifyConnectDevice.ts` composable (token fetch, SDK loader, player lifecycle), unit-testable without Vue.
   - `chat_box.vue`: extract `ChatFragment.vue` (html/emote/cheermote/mention/link/plain renderers).
   - `alerts.vue` + `redemption_alert.vue`: near-duplicates (queue state, `showNext()` timing, `.card` CSS). Extract `useAlertQueue` plus `AlertCard.vue`.
   - `drop_game.vue` and other game widgets: `useGameRound` plus a shared results board, after the drop-game redesign lands.
   - `poll_prediction.vue`: `useRoundState.ts` plus `RoundBars.vue`.
   - `event_ticker.vue` still holds its own `ALL_EVENTS` list and `money()` helper (the `alerts.vue` copy is gone): one shared source when the alert split happens.
   Small single-file widgets stay as they are.

## code-editor-ide-audit-scope-and-plan

Owner ask (2026-12-04, full text in `owner-words.md`): a script editor that is a fully qualified IDE, typed autocomplete with "nothing goes untyped or guessed", aaoa's look, previews and tests, full Vue and TypeScript, a library for importing scripts from scripts, a finished SDK that sets up config forms without handwriting. Status 2026-12-13: only open work is listed. Done and removed: the editor lives in the dashboard (`dashboard/src/components/code-editor/`, Monaco + Volar, `dc1c0c71f`, `96191a028`); real `.vue` language service; `@lib/<name>` library for scripts and widgets (`88e1bb9b6`, `c03cf0686`, `b9cb58649`); code-script `defineSettings` with a generated form (`efe81f3a6`, `CodeScriptVersion.SettingsSchemaJson`); `defineSettings` returns typed reactive values (`d3fc1dea9`); all 25 system widgets declare settings in code (`Assets/*.vue`, `FieldsFor` gone); strict-rules lint (`monaco/strict-rules.ts`, `systemWidgetStrictRules.spec.ts`); server test-event library (`b663952fb`, `TestEventLibrary.cs`, `TestEventsController.cs`) and `TestEventPicker.vue`; preview stage (`preview/usePreviewStage.ts`, `PreviewStageBar.vue`); workspace search, editor settings, problems panel, history; the server `/editor` page is gone except `Assets/editor/preview-frame.{html,js}` and `preview-sdk.js`; the script web-globals ledger (timers, Promise, URL, TextEncoder, atob/btoa, structuredClone, crypto, performance, AbortController, fetch, Intl) is done and held by `SdkScriptSurfaceDriftTests`.

### Decisions (kept)

- The editor is dashboard Vue on the shadcn tokens; the Stoney-approved layout of 2026-10-17 stays. `monaco-editor` + `@volar/monaco` + `@vue/language-service` from npm, set up as `@vue/repl` does.
- The preview frame is the bot's `/editor/preview-frame.html` (editor CSP), never a dashboard-made srcdoc (dashboard CSP blocks inline scripts). After the iframe page is gone, `esm.sh` and `cdn.jsdelivr.net` leave both policies.
- SDK capability catalogue: decisions D1-D8, option C (`capability-ledger/capability-ledger.md`, section R9). R9's S-CAP-SEC-1/2 are dropped: scripts run as the streamer and get no per-action check (Stoney, 2026-11-29: "I permit someone to do it, they get to do it. It's that simple.").
- Test events: one server-owned library; samples are the official EventSub fixtures with named field changes, so a sample always matches the domain type the SDK `.d.ts` declares. Every surface sends `{ eventType, variantId, overrides }`; the `key=value` and free-text inputs go. A "no fake community data" rule covers what the dashboard shows as community, not test input.
- Settings per use: a reaction picker shows the chosen script's declared fields under it, prefilled; a change is stored on the binding as an override; a run merges default, script value, binding override.
- `defineSettings({ rainbow: true, speed: field.number(5, { min: 1, max: 10 }) })`: property name = key, plain value gives control + type + default, `field.<kind>()` adds label/help/limits/picker; the server reads the call without running it.
- System widgets are one `.vue` file each (hosted_free budgets: `channel_asset_storage_bytes` 25 MB, `sandbox_exec_ms` 0), with one fixed section order (imports, settings, types, state, computed, functions, handlers, start/stop, template, styles) and a one-line top comment, held by a test per catalogue entry.
- Project assets: an image or sound is a file of the widget project, dropped into the file tree and imported in code (`import qr from './assets/qr.png'`; plain HTML works with `<img src>`, CSS `url()`, `NomNomz.asset(path)`). Outside addresses are refused in preview and on save. Later: S-CURATED-IMPORTS (curated libraries under a prefix).

### Open slices (state checked in code 2026-12-13 unless marked)

| Slice | What is left | Evidence |
|---|---|---|
| S-SDK-STRICT | Discriminated settings field per type, picker as the `PICKER_KINDS` union, widget `emit` typed per channel widget, writer refuses `unknown`, JSDoc-coverage test, SDK reference read from the TS worker | Not re-verified; `TypeScriptDefinitionWriter.cs:157,212,238` and `SdkRuntimeSurface.cs:531,541,1036` were the `unknown` sites |
| S-SDK-ASSETS | Fixed SDK surface becomes embedded `.d.ts` files; generated parts stay named types; a test runs `tsc` over every emitted context | `SdkRuntimeSurface.cs` still holds 698 `Append` lines; only `DevPlatform/Sdk/settings.d.ts` is a real file. Other writers: `TypeScriptDefinitionWriter` 32, `StreamMetricTypeScript` 24, `ActionParamsTypeWriter` 11, `TemplateHelperTypeScript` 9, `WidgetSettingsTypeWriter` 5 (counts 2026-12-06) |
| S-IDE-NAV | Import path completion, organize imports, add-import fix, file move updates importers, outline/breadcrumbs, snippets, Prettier format incl. `.vue` and format on save, split view (absorbs S-EDITOR-CODE-NAV/-SNIPPETS/-SEARCH-REPLACE/-SPLIT-VIEW) | Search exists (`EditorSearch.vue`); no `registerCodeActionProvider` or organize-imports in `code-editor/monaco` found |
| S-IDE-E2E | E2E guards for completion, hover, signature help, definition, rename; ported parity tests | Only diagnostics proven in the earlier audit; not re-checked |
| S-IDE-HOST leftovers | A test run refused with a compile error reaches the window as a bare message: pass file/line/column through (`useCompileMarkers` owner `nnz-test-run` handles them); move shared editor types out of `composables/useEditorBridge.ts` (44 importers); SDK reference lists every declared global, classes and functions too | Not re-verified |
| S-TEST-SURFACES | Picker used by 2 of 7 surfaces (`EditorTestRunForm.vue`, `ScriptTestCard.vue`). Left: widget fire bar and event tabs, event response Test button, Workbench `TestRunInput.vue`, custom feed `TestFeedDialog.vue`, widget `test-event/samples` (`WidgetTestSamples.cs`, 640 lines) as projection of a variant | `git grep TestEventPicker` |
| S-TEST-EDITOR-LEFT | Run and test tool window on the left stripe, no typed key or JSON | Not re-verified |
| S-SDK-REF | Audit the SDK reference tool window against the quality bar (Sleak, shadcn, WebStorm doc popup), each finding a row, then overhaul | Not started as far as found |
| S-PALETTE | One command palette (Ctrl+K dashboard; Ctrl+Shift+P / Ctrl+K editor) on `components/ui/command/`, page-aware actions plus go-anywhere (spec N2 in `user-flow-behavioral-spec-2026-10-03.md`) | No dashboard or editor command palette found (`git grep CommandPalette`) |
| S-SETTINGS-PER-USE | Override on the binding; DTO `settingsOverrides`; both migration sets | `git grep settingsOverrides`: none |
| S-PREVIEW-LOOK / -SETTINGS / -REPLAY / -BACKDROP | Preview matches the live overlay page (theme, margins, scale, fit; one shared look script for both SDKs); settings form beside the preview; replay last event; own screenshot or OBS scene behind the widget. Stage and size choice shipped | `preview-sdk.js` and `frame-document.ts` still lack the live look (not re-verified) |
| S-EDITOR-ELEMENT-INSPECTOR | Click an element to open its code, with box and spacing | In execution plan |
| S-PROJECT-ASSETS | Drag-drop assets into the tree, import in code, plain HTML support, BSOD and Feather Alert move to imports | No `./assets` import support found |
| S-SETTINGS-VALUES leftovers | Preview answers `data.storage(key)` with the channel's real value; Fire sends the last real data of an own event (Feather Alert `feather.show`) or says it has none; SDK panel shows real setting types; the 6 custom widgets lose `as any` and the second definition | Not re-verified |
| S-SETTINGS-BUILTIN leftover | `Bundles/chat_overlay` (7 files, in no gallery row) folds into one file; en/nl keys and `showWhen` for the declaration | `Bundles/chat_overlay/components/*.vue` still present |

Other editor slices (S-EDITOR-TEST-CASES, -REAL-ACTIONS, -REAL-SAMPLES, -CONSOLE-REPL, -RUN-TIMELINE, -SCRIPT-TEST-PANEL, -RUN-CODELENS, -LAST-REAL-EVENT, -PREVIEW-SIZES) live in `SHORTCOMINGS-EXECUTION-PLAN.md`; S-EDITOR-PREVIEW-SIZES is absorbed by the shipped preview stage.

## ui-page-drawings-2026-10-11

Wireframes of the most important pages in the new layout. They draw what
`ui-restructure-research-2026-10-11.md` describes (sections 3 to 7). The paper wins when the two differ.
Status: part of S-IA-SPEC. The owner gave his yes on 2026-10-11 (see the psychology check, section 10).

### Legend

| Mark | Meaning |
|---|---|
| `[[ Save ]]` | Primary button: solid accent. One per group, and the accent is scarce on the page (Sleak rule 3). |
| `[ Edit ]` | Secondary button: outline. |
| `( More )` | Ghost button. |
| `{ Ban }` | Destructive button: its own red treatment, never the primary. |
| `*` | Asks for a second tap before it runs. |
| `E` | Needs the Editor role (the risky items, owner 2026-10-11). |
| `(o)` / `( )` | Toggle on / off. |
| `v` / `>` | Group open / closed. |

The drawings show layout and hierarchy only. Colours, radius and spacing come from the design system
(`spec/frontend-design-system.md`). Nested boxes follow the concentric radius rule (Sleak rule 1).

### 1. The shell and Home, live (broadcaster, wide screen)

The most used screen while on air (rank 3 for the broadcaster, section 5.2). The attention inbox holds
the one primary action, because it is the thing that needs a human now.

```
+--------------------+---------------------------------------------------------------+
| NomNomz  [chan  v] | Home   LIVE 1:42:10   Twitch ok  Kick ok  YouTube !  Ctrl+K   |
|--------------------|---------------------------------------------------------------|
| PINNED             | +-- ! YouTube dropping ---- ( Details ) + +-- Chat -------+   |
|  Home              | +-- Needs you (3) ----------------------+ | viewer1: hi   |   |
|  Chat              | | 2 held messages                       | | viewer2: !sr  |   |
|  Deck              | | 1 unban request                       | |   never gonna |   |
|  Commands          | |                                       | | viewer3: gg   |   |
|  Event Responses   | |                  [[ Open the queue ]] | | viewer4: lol  |   |
|  Overlays          | +---------------------------------------+ | viewer5: hype |   |
|  People            | +-- Deck: first 8 ------------- ( All ) + | viewer6: o7   |   |
|  Music             | | [Scene: Game] [Shield (o)] [Hydrate ] | | viewer7: :)   |   |
|                    | | [Clip      ] [Raid *E  ] [Ad 60s *E]  | |               |   |
| LIVE            v  | | [Poll      ] [Skip song ]             | |               |   |
|  Chat  Deck        | +---------------------------------------+ |               |   |
|  Stream  OBS       | +-- Activity ---------------------------+ |               |   |
|  VTube Studio      | | follow  name       sub   name x3      | | [ Message   ] |   |
|  Analytics         | | raid    name 40                       | | [ Send ]      |   |
| BUILD           >  | +---------------------------------------+ +---------------+   |
| PEOPLE          >  |                                                               |
| LOYALTY         >  |                                                               |
| MUSIC & VOICE   >  |                                                               |
| CONNECT         >  |                                                               |
|--------------------|                                                               |
| SETUP           >  |                                                               |
+--------------------+---------------------------------------------------------------+
```

- Stream health sits in the header, one word per platform. A problem opens a red card at the top of the
  left column. A normal state takes no space: the eye goes to what is wrong.
- The attention inbox is the one primary. When nothing waits, it shrinks to one line, "Nothing waits
  for you", with no button. The accent is never spent on an empty card.
- Chat is a full-height column on the right. Chat is read as a stream of lines; a short box shows too few.
- Deck tiles are neutral. A tile shows its live state (Shield on, the current scene).
- A Moderator sees only the tiles at or below their role. Raid and Ad are hidden from a Moderator.

### 2. Home, prep (broadcaster, offline)

Rank 1 for the broadcaster when offline. The same Stream info component as Live, Stream.

```
+--------------------+---------------------------------------------------------------+
| (sidebar as in 1)  | Home                        OFFLINE          Ctrl+K   (avatar) |
|                    |---------------------------------------------------------------|
|                    | +-- Next stream ------------------------------------------+   |
|                    | | Title     [ Chill dev night, building the bot        ]  |   |
|                    | | Category  [ Software and Game Development       v ]     |   |
|                    | | Tags      [ dev ] [ csharp ] [ + ]                      |   |
|                    | | Platforms  (o) All   ( ) per platform                   |   |
|                    | | Preset    [ Dev night  v ]   ( Save as preset )         |   |
|                    | |                                  [[ Save to all ]]      |   |
|                    | +---------------------------------------------------------+   |
|                    | +-- Schedule ---------------+ +-- Before you go live -------+ |
|                    | | Tue 20:00  Dev night      | | ok  Bot is moderator        | |
|                    | | Thu 20:00  Games          | | ok  Overlays connected      | |
|                    | | [ Open schedule ]         | | !   OBS not connected       | |
|                    | +---------------------------+ |     [ Connect OBS ]         | |
|                    |                               +-----------------------------+ |
+--------------------+---------------------------------------------------------------+
```

### 3. Live, Deck (the shenanigans board)

Everything on stream, one tap away (section 4). Each tile binds to one action from the action catalogue.

```
+--------------------+---------------------------------------------------------------+
| (sidebar)          | Deck                      [ Edit ]  ( Pop out )   Ctrl+K       |
|                    |---------------------------------------------------------------|
|                    | Scenes                                                        |
|                    | [ Starting ] [ Game      ] [ Just chat ] [ BRB       ]        |
|                    | Chat                                                          |
|                    | [ Shield (o)] [ Emote only] [ Slow 10s  ] [ Followers ]       |
|                    | Fun                                                           |
|                    | [ Airhorn  ] [ Hydrate TTS] [ Confetti  ] [ Drop game ]       |
|                    | Stream                                                        |
|                    | [ Poll: Next] [ Clip      ] [ Marker    ] [ Raid *E  ]        |
|                    | Music                                                         |
|                    | [ Skip song] [ Pause     ] [ Clear TTS ] [ +         ]         |
+--------------------+---------------------------------------------------------------+

Edit mode: the same grid, each tile opens a side panel:
  Action  [ Run a pipeline  v ]   Target [ Confetti burst  v ]
  Label   [ Confetti ]   Icon [ pick ]   Who sees it [ Moderator  v ]
  Second tap  ( ) off                    [[ Save tile ]]   ( Cancel )
```

- No page has a primary button on the grid itself: every tile is equal by design. Edit holds the primary.

### 4. Live, Chat with the viewer card (moderator)

Rank 1 for a moderator. The viewer card opens in a side panel, so chat stays visible.

```
+--------------------+------------------------------------+--------------------------+
| (sidebar)          | Chat  [ One channel | All mine ]   | viewer2           ( x )  |
|                    | [All] [Twitch] [Kick] [YouTube]  Shield (o) | Twitch viewer2  |
|                    |------------------------------------| Kick   viewer_2          |
|                    | viewer1: hi                        | Follows 2 years          |
|                    | > viewer2: buy followers at ...    | Points  1 240            |
|                    | viewer3: gg                        |--------------------------|
|                    | viewer4: !sr song                  | History                  |
|                    |                                    |  timeout 10m  by mod1    |
|                    |                                    | Notes                    |
|                    |                                    |  [ Add a note ...    ]   |
|                    |                                    |--------------------------|
|                    | [ Type a message ...    ] [ Send ] | ( Warn ) [ Timeout v ]   |
|                    |                                    | { Ban }                  |
+--------------------+------------------------------------+--------------------------+
```

- "All mine" shows every channel the moderator moderates, one stream with a channel label.
- A platform action the platform lacks is disabled with the reason ("Not on Kick"), never hidden.

### 5. People, Queue (one queue for everything that waits for a moderator)

Rank 2 for a moderator. List on the left, the selected item on the right.

```
+--------------------+---------------------------------------------------------------+
| (sidebar)          | People   Overview  [Queue 4]  Viewers  History  Rules  Roles  |
|                    |---------------------------------------------------------------|
|                    | [All 4] [Held 2] [Reports 1] [Appeals 0] [Unban 1]            |
|                    | +-- List ----------------------+ +-- Selected ---------------+ |
|                    | | > Held   viewer7   Twitch    | | Held message, Twitch       | |
|                    | |   Held   viewer9   Kick      | | viewer7: free nitro at ... | |
|                    | |   Report viewer2   YouTube   | | Why held: link, new account| |
|                    | |   Unban  viewer5   Twitch    | | Earlier: none              | |
|                    | |                              | |                            | |
|                    | |                              | | [[ Allow ]]  ( Deny )      | |
|                    | |                              | | { Deny and ban }           | |
|                    | +------------------------------+ +----------------------------+ |
+--------------------+---------------------------------------------------------------+
```

- Rows carry no buttons. The accent appears once: on the selected item.

### 6. Build, Commands (list and editor)

Rank 2 for the broadcaster when offline, rank 1 for an Editor.

```
+--------------------+---------------------------------------------------------------+
| (sidebar)          | Commands   [Custom]  Built-in        [ Search ]  [[ New v ]]  |
|                    |---------------------------------------------------------------|
|                    | +-- Name ----+-- Reply / action ---------+-- Who --+-- On --+ |
|                    | | !discord   | Join us at ...            | Everyone | (o)    | |
|                    | | !lurk      | {name} is lurking         | Everyone | (o)    | |
|                    | | !so        | pipeline: Shoutout        | Moderator| (o)    | |
|                    | +------------+---------------------------+----------+--------+ |
|                    |                                                               |
| New v opens:       |   Start from a template | Start empty                         |
+--------------------+---------------------------------------------------------------+

Editor (side panel or full page on a phone):
  Name     [ !lurk ]            Aliases [ !afk ]
  Reply    [ {name} is lurking, see you soon ]
  Who can use it  [ Everyone v ]      Cooldown [ 10 s ]
  Before you save: this command replies in 3 connected chats (Twitch, Kick, YouTube).
                                    ( Cancel )  [[ Save command ]]
```

### 7. Live, Stream, Info & presets (more than one platform)

```
+--------------------+---------------------------------------------------------------+
| (sidebar)          | Stream   [Info & presets]  Interactions  Schedule             |
|                    |---------------------------------------------------------------|
|                    | Edit  (o) All platforms   ( ) One platform                    |
|                    | +-- Twitch -------------------+ +-- Kick ------------------+ |
|                    | | Title    [ Chill dev ... ]  | | Title    [ Chill dev ...]| |
|                    | | Category [ Software ... v]  | | Category [ Software .. v]| |
|                    | | Tags     [ dev ] [ + ]      | | Tags     Not on Kick     | |
|                    | | Labels E [ none  v ]        | |                          | |
|                    | +-----------------------------+ +--------------------------+ |
|                    |                                       [[ Save to all ]]       |
+--------------------+---------------------------------------------------------------+
```

- Content labels and branded content are Editor only: a Moderator sees them disabled, with the reason.

### 8. Phone (under 600 dp)

```
+--------------------------+        +--------------------------+
| Home       LIVE  (avatar)|        | Deck                 ( x )|
|--------------------------|        |--------------------------|
| Needs you (3)            |        | [ Game     ] [ Shield (o)]|
| [[ Open the queue ]]     |        | [ Hydrate  ] [ Clip      ]|
|--------------------------|        | [ Airhorn  ] [ Confetti  ]|
| Twitch ok   812 view     |        | [ Poll     ] [ Skip song ]|
| Deck: first 4            |        | [ Raid *E  ] [ Ad *E     ]|
| [ Game ] [ Shield ]      |        |                          |
| [ Clip ] [ Skip  ]       |        |                          |
|--------------------------|        |                          |
| Home  Chat  Deck  People |        |                          |
|                  ( More )|        |                          |
+--------------------------+        +--------------------------+
```

- The bottom bar holds 4 role-pinned items and More. More opens the full sidebar as a sheet.

### 9. Viewer: My channels and a channel

The viewer shell is separate from the operator shell (section 5.3).

```
+---------------------------------------------------------------------------------+
| NomNomz   My channels                                         Ctrl+K   (avatar)  |
|---------------------------------------------------------------------------------|
| +-- stoney_eagle ---------+ +-- friend_streamer -------+ +-- other -----------+ |
| | LIVE  Chill dev night   | | offline                  | | offline            | |
| | 1 240 points            | | 300 points               | | 12 points          | |
| | [[ Open ]]              | | [ Open ]                 | | [ Open ]           | |
| +-------------------------+ +--------------------------+ +--------------------+ |
+---------------------------------------------------------------------------------+

stoney_eagle:   Now playing | Leaderboards | Points & store | Games | Me
  Now playing  Never Gonna Give You Up         [[ Request a song ]]
  Me           TTS voice [ Brian v ]  Pronouns [ he/him v ]  Linked: Twitch, Kick
```

- The live channel gets the primary Open. The others are outline.

### 10. Dashboard psychology check (2026-10-11)

Owner 2026-10-11, verbatim: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute".
Arc's reading: check the layout against known rules of how people read a dashboard, fix each gap,
and then execute the plan.

| Rule | Where the layout applies it | Result |
|------|-----------------------------|--------|
| Fewer choices give a faster choice (Hick's law) | 8 pins; one group open at a time; Setup closed at the bottom; Ctrl+K for the rest | applied |
| Recognize, do not recall | Page names in the sidebar; the palette finds pages, tabs and actions by name; role names, never numbers | applied |
| The first look goes to the top left (F-pattern) | Home Live puts a health problem, then Needs you, at the top left | fixed in this check: the health box sat there even when all was ok |
| Show the exception, keep the normal state small | Health is one word per platform in the header; a red card only on a problem; an empty inbox shrinks to one line | fixed in this check |
| One focal point (Sleak rule 3, isolation effect) | One accent per screen: the inbox on Home Live, Save on Prep, Edit on the Deck | applied |
| A familiar layout is faster (Jakob's law) | The Deck works like Quick Actions, SAMMI and Lumia; one queue like Mod View; group names in streamer words | applied |
| Chat is read as a stream of lines | Chat is a full-height column on Home Live | fixed in this check: chat was a short box at the bottom |
| Big, near targets when in a hurry (Fitts's law) | Large Deck tiles; a pop-out for a second monitor; the phone bar in thumb reach | applied |
| A screen fits the task of the moment | Home changes with the stream state (Prep, Live) and with the role | applied |
| Prevent the costly error | A second tap on risky tiles; the consequence shown before Save; risky items at Editor | applied |

Not proven yet: no person has used this layout. These are known rules, not a test with users.
The slice S-IA-USABILITY closes that gap after S-IA-NAV and S-IA-ROLE-HOMES.

## ui-placement-ledger-2026-10-11

This ledger lists every feature of the bot, its place today, and its place in the new layout from `ui-restructure-research-2026-10-11.md` section 3. It places things into that layout. It does not redesign it. Floors use the user-visible role names (Lead Moderator, never Super Mod). Slice IDs name the plan slice that builds the move. A dash means nothing changes. Sources: the L1 app census (routes), the L2 server census (operations, built-ins, overlay kinds, event types), `builtins_raw.txt` and `eventsub_types.txt`.

### Pages

One row per today route (46 including Admin) and per participant page (6).

| Today | Today group | New group | New page | New tab | Read | Manage | Slice |
|---|---|---|---|---|---|---|---|
| Dashboard | Home | Home | Home | Streamer: Prep (offline) and Live (on air); Moderator: Mod home; Viewer: My channels | Everyone | per card | S-IA-ROLE-HOMES |
| Chat | Chat | Live | Chat | One channel (Shield mode toggle in header) | Moderator | Moderator | S-IA-NAV |
| MultiChat | Chat | Live | Chat | All my channels | Moderator | Moderator | S-IA-NAV |
| Commands | Chat | Build | Commands | Custom; Built-in | Moderator | Moderator | S-IA-NAV |
| ChatTriggers | Chat | Build | Triggers & Timers | Chat triggers | Moderator | Moderator | S-IA-TRIGGERS |
| VoiceTriggers | Chat | Build | Triggers & Timers | Voice triggers | Moderator | Moderator | S-IA-TRIGGERS |
| EventResponses | Chat | Build | Event Responses | Responses | Moderator | Moderator | S-IA-TRIGGERS |
| Timers | Chat | Build | Triggers & Timers | Timers | Moderator | Moderator | S-IA-TRIGGERS |
| Quotes | Chat | Build | Library | Quotes | Moderator | Moderator | S-IA-LIBRARY |
| PickLists | Chat | Build | Library | Random responses | Moderator | Moderator | S-IA-LIBRARY |
| Pipelines | Chat | Build | Pipelines | List; Editor | Moderator | Moderator | S-IA-NAV |
| Widgets (sidebar: Overlays) | Chat | Build | Overlays | Gallery; My overlays | Moderator | Moderator | S-IA-GALLERY |
| CodeScripts | Chat | Build | Scripts | the editor itself (no list page) | Moderator | Moderator | S-IA-SCRIPTS |
| Moderation | Moderation | People | People | Overview | Moderator | read-only | S-IA-PEOPLE |
| ModerationQueue | Moderation | People | People | Queue | Moderator | Moderator | S-IA-PEOPLE |
| ModerationRules | Moderation | People | People | Rules | Moderator | Lead Moderator | S-IA-PEOPLE |
| ModerationHistory | Moderation | People | People | History | Moderator | read-only | S-IA-PEOPLE |
| Rewards | Loyalty | Loyalty | Channel Points | Rewards; Redemptions | Moderator | Moderator | S-IA-NAV |
| Economy | Loyalty | Loyalty | Economy | Currency; Store; Savings jars; Leaderboards | Moderator | Moderator | S-IA-NAV |
| Games | Loyalty | Loyalty | Games | Games; Live sessions | Moderator | Moderator | S-IA-NAV |
| Giveaways | Loyalty | Loyalty | Giveaways | Active; History | Moderator | Moderator | S-IA-NAV |
| Music | Music | Music & Voice | Music | Now playing; Settings | Moderator | Moderator | S-IA-MEDIA |
| SongRequests | Music | Music & Voice | Music | Song requests | Moderator | Moderator | S-IA-MEDIA |
| SoundClips | Music | Build | Library | Sounds | Moderator | Moderator | S-IA-LIBRARY |
| Assets | Music | Build | Library | Files | Moderator | Moderator | S-IA-LIBRARY |
| MediaShare | Music | Music & Voice | Media Share | Queue; Settings | Moderator | Moderator | S-IA-MEDIA |
| Tts | Music | Music & Voice | TTS | Live; Voices; Rules; Provider | Moderator | Moderator (Provider tab: Editor) | S-IA-MEDIA |
| Alerts | Stream | Build | Event Responses | Alert queue | Moderator | Moderator | S-IA-TRIGGERS |
| Info & presets | Stream | Live | Stream | Info & presets | Moderator | Moderator | S-IA-STREAM |
| Interactions | Stream | Live | Stream | Interactions | Moderator | Moderator | S-IA-STREAM |
| Schedule | Stream | Live | Stream | Schedule | Moderator | Moderator | S-IA-STREAM |
| Analytics | Stream | Live | Analytics | Stream; Chat; Growth | Moderator | read-only | S-IA-NAV |
| Community | Community | People | People | Viewers | Moderator | Moderator | S-IA-PEOPLE |
| Discord | Connect | Connect | Discord | - | Moderator | Lead Moderator (UI label "Super Mod" is wrong) | S-IA-NAV |
| Webhooks | Connect | Connect | Webhooks | - (generic webhooks only; Ko-fi moves to Supporters) | Broadcaster | Broadcaster | S-IA-SETUP |
| Federation | Connect | Connect | Federation | - | Broadcaster | Broadcaster | - |
| CustomEvents | Connect | Connect | Custom Events | - | Moderator | Editor | - |
| Supporters | Connect | Connect | Supporters | - (owns Ko-fi and the other supporter feeds) | Moderator | Broadcaster | S-IA-SETUP |
| Obs | Connect | Live | OBS | Live control; Advanced (connection form moves to Integrations) | Moderator | Moderator | S-IA-NAV, S-IA-SETUP |
| Vts | Connect | Live | VTube Studio | Hotkeys; Expressions (connection moves to Integrations) | Moderator | Moderator | S-IA-NAV, S-IA-SETUP |
| Automation | Connect | Connect | API & devices | API tokens; Stream Deck pairing; device codes | Editor | Broadcaster | S-IA-NAV |
| Bundles: Marketplace tab | Setup | Build | Gallery | Templates | Moderator | Moderator | S-IA-GALLERY |
| Bundles | Setup | Build | Gallery | Bundles | Moderator | Moderator | S-IA-GALLERY |
| Integrations | Setup | Setup | Integrations | - (the one home of every credential) | Broadcaster | Broadcaster | S-IA-SETUP |
| Roles | Setup | People | People | Roles (with Individual permissions) | Moderator | Broadcaster (assign Moderator and VIP: Broadcaster, `ActionDefinitionSeeder.cs:236-237`) | S-IA-PEOPLE |
| Features | Setup | Setup | Features | - | Broadcaster | Broadcaster | - |
| Settings | Setup | Setup | Settings | General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone (Billing in saas mode only, NoMercy Labs only) | Moderator | Broadcaster | S-IA-SETUP |
| MyData | Setup | Outside the sidebar: profile menu | My data | - | Everyone | Everyone | S-IA-NAV |
| Admin | Admin (isAdmin) | Outside the sidebar: profile menu and Ctrl+K | Admin | 23 tabs unchanged; entering swaps the whole chrome | Platform admin | Platform admin | S-IA-NAV |
| Participant: My channel | Viewer shell | Viewer shell (kept separate) | My channels | cards, one per channel | Everyone | - | S-IA-ROLE-HOMES |
| Participant: Now playing | Viewer shell | Viewer shell (kept separate) | Now playing | per channel | Everyone | - | - |
| Participant: Leaderboards | Viewer shell | Viewer shell (kept separate) | Leaderboards | per channel | Everyone | - | - |
| Participant: Points and store | Viewer shell | Viewer shell (kept separate) | Points and store | per channel | Everyone | - | - |
| Participant: Games | Viewer shell | Viewer shell (kept separate) | Games | per channel | Everyone | - | - |
| Participant: Me | Viewer shell | Viewer shell (kept separate) | Me | TTS voice, pronouns, linked accounts, my standing; My data also in the profile menu | Everyone | - | S-IA-ROLE-HOMES |

### Server operations without a screen

The 150 operations with no app call (mode A) plus the 30 with a client method but no screen caller (mode B). Rows are grouped by tag. "No screen" is used only for device APIs, webhook receivers, OBS or overlay pages, OAuth callbacks, SDK endpoints and similar, with the reason given. Every other row gets a place and a slice (S-IA-GAPS when a new screen or control is needed).

| Operation | Tag | New place (group / page / tab) | Reason if no screen | Slice |
|---|---|---|---|---|
| GET /admin/audit (A) | Admin | Admin / Audit | - | S-IA-GAPS |
| POST /admin/security/rotate-encryption-key (A) | Admin | Admin / System (encryption key rotation) | - | S-IA-GAPS |
| GET /admin/tenants (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| POST /admin/tenants/{broadcasterId}/erase (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| GET /admin/tenants/{broadcasterId}/erase/preview (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| GET /admin/tenants/{broadcasterId}/export (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| GET /admin/tenants/{broadcasterId}/limits (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| PUT /admin/tenants/{broadcasterId}/limits (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| DELETE /admin/tenants/{broadcasterId}/limits/{limitKey} (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| GET /admin/tenants/{broadcasterId}/members (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| POST /admin/tenants/{broadcasterId}/remigrate (A) | Admin | Admin / Tenants | - | S-IA-GAPS |
| GET /assets/file/{channelId}/{name} (A) | Assets | no screen | media file delivery to OBS pages and players | - |
| GET /auth/identities (A) | Auth | Profile menu / Linked accounts (also Viewer shell: Me) | - | S-IA-GAPS |
| DELETE /auth/identities/{identityId} (A) | Auth | Profile menu / Linked accounts (also Viewer shell: Me) | - | S-IA-GAPS |
| POST /auth/identities/{identityId}/primary (A) | Auth | Profile menu / Linked accounts (also Viewer shell: Me) | - | S-IA-GAPS |
| POST /auth/identities/{provider}/link (A) | Auth | Profile menu / Linked accounts (also Viewer shell: Me) | - | S-IA-GAPS |
| POST /auth/identities/{provider}/link/poll (A) | Auth | Profile menu / Linked accounts (also Viewer shell: Me) | - | S-IA-GAPS |
| POST /auth/impersonation/exit (A) | Auth | Profile menu / Exit impersonation (the only control that shows the admin) | - | S-IA-GAPS |
| POST /auth/logout/all (A) | Auth | Profile menu / Sign out on all devices | - | S-IA-GAPS |
| POST /auth/refresh (B) | Auth | no screen | token refresh used by the API client | - |
| GET /auth/twitch (B) | Auth | no screen | OAuth start or callback (launcher, not a screen) | - |
| DELETE /auth/twitch/bot (B) | Auth | Setup / Integrations / Bot account (disconnect) | - | S-IA-SETUP |
| GET /auth/twitch/bot (B) | Auth | Setup / Integrations / Bot account (disconnect) | - | S-IA-SETUP |
| GET /auth/twitch/callback (B) | Auth | no screen | OAuth start or callback (launcher, not a screen) | - |
| POST /auth/twitch/callback (B) | Auth | no screen | OAuth start or callback (launcher, not a screen) | - |
| POST /auth/twitch/channels/{channelId}/bot/device (A) | Auth | no screen | device API: bot-account device-code start (the Integrations bot card is the screen side) | - |
| POST /auth/twitch/device (A) | Auth | no screen | device API: device-code sign-in start | - |
| POST /auth/twitch/device/poll (A) | Auth | no screen | device API: device-code sign-in poll | - |
| GET /auth/{provider}/authorize (B) | Auth | no screen | OAuth start or callback (launcher, not a screen) | - |
| GET /auth/{provider}/callback (A) | Auth | no screen | OAuth callback | - |
| POST /auth/{provider}/device/poll (A) | Auth | no screen | device API: device-code sign-in poll | - |
| GET /automation/pair/device/approve (A) | Automation | Connect / API & devices / Approve a device | - | S-IA-GAPS |
| POST /automation/pair/device/approve (A) | Automation | Connect / API & devices / Approve a device | - | S-IA-GAPS |
| GET /channels/{channelId}/automation/events/catalog (A) | Automation | Live / Deck / Edit (event picker for a button) | - | S-IA-DECK |
| POST /automation/v1/chat (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/commands (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/info (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| POST /automation/v1/invoke (A) | Automation data plane | no screen | data plane for external clients; the Deck is its main caller (Stream Deck plugin) | S-IA-DECK |
| GET /automation/v1/music/devices (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/music/now-playing (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/music/playlists (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/inputs (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/scene-items (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/scene-transitions (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/scenes (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/source-filters (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| GET /automation/v1/obs/state (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| POST /automation/v1/pair (A) | Automation data plane | no screen | device API: external client pairing (the pairing UI is Connect / API & devices) | - |
| POST /automation/v1/pair/device/init (A) | Automation data plane | no screen | device API: external client pairing (the pairing UI is Connect / API & devices) | - |
| POST /automation/v1/pair/device/poll (A) | Automation data plane | no screen | device API: external client pairing (the pairing UI is Connect / API & devices) | - |
| GET /automation/v1/pipelines (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| POST /automation/v1/refresh (A) | Automation data plane | no screen | data plane for external clients (Stream Deck, scripts); not a dashboard surface | - |
| POST /billing/webhooks/stripe (A) | Billing | no screen | webhook receiver (Stripe) | - |
| GET /channels (B) | Channels | Shell header / Channel switcher and Ctrl+K | - | - |
| POST /channels (B) | Channels | Shell header / Channel switcher and Ctrl+K | - | - |
| POST /channels/moderated/{twitchBroadcasterId}/enter (A) | Channels | Shell header / Channel switcher and Ctrl+K (enter a moderated channel) | - | S-IA-PALETTE |
| GET /channels/{channelId}/delete-preview (A) | Channels | Setup / Settings / Danger zone | - | S-IA-GAPS |
| GET /channels/{channelId}/overlay-token (A) | Channels | Build / Overlays / My overlays (OBS URL on each overlay) | - | S-IA-GALLERY |
| POST /channels/{channelId}/restore (A) | Channels | Setup / Settings / Danger zone | - | S-IA-GAPS |
| GET /channels/{channelId}/chat-polls/{pollId} (A) | ChatPolls | Live / Stream / Interactions (poll detail) | - | S-IA-STREAM |
| GET /channels/{channelId}/community/me/standing (A) | Community | Viewer shell / Me / My standing | - | S-IA-ROLE-HOMES |
| POST /code-scripts/{id}/versions (B) | Custom Code | Build / Scripts / Editor (save version) | - | S-IA-SCRIPTS |
| GET /sdk/event-catalog (A) | Developer SDK | no screen | SDK endpoint (script editor typings and event catalogue) | - |
| GET /sdk/types.d.ts (B) | Developer SDK | no screen | SDK endpoint (script editor typings and event catalogue) | - |
| DELETE /channels/{channelId}/discord/connections/{connectionId} (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| GET /channels/{channelId}/discord/connections/{connectionId} (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| GET /channels/{channelId}/discord/connections/{connectionId}/blast-radius (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| GET /channels/{channelId}/discord/connections/{connectionId}/guild (B) | Discord | Connect / Discord | - | S-IA-GAPS |
| GET /channels/{channelId}/discord/connections/{connectionId}/guild/channels/postable (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| GET /channels/{channelId}/discord/connections/{connectionId}/guild/roles/assignable (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| POST /channels/{channelId}/discord/roles/{roleId}/opt-in (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| POST /channels/{channelId}/discord/roles/{roleId}/opt-out (A) | Discord | Connect / Discord | - | S-IA-GAPS |
| POST /discord/interactions (A) | Discord | no screen | webhook receiver (Discord interactions) | - |
| GET /channels/{channelId}/economy/accounts/{viewerUserId} (A) | Economy - Currency | People / Viewers / Viewer card (points) | - | S-IA-PEOPLE |
| POST /channels/{channelId}/economy/games/consent (A) | Economy - Games | Viewer shell / Games / Consent prompt | - | S-IA-ROLE-HOMES |
| GET /channels/{channelId}/egress-allowlist (A) | EgressAllowlist | Build / Scripts / Outbound hosts panel in the editor | - | S-IA-GAPS |
| POST /channels/{channelId}/egress-allowlist (A) | EgressAllowlist | Build / Scripts / Outbound hosts panel in the editor | - | S-IA-GAPS |
| DELETE /channels/{channelId}/egress-allowlist/{allowlistId} (A) | EgressAllowlist | Build / Scripts / Outbound hosts panel in the editor | - | S-IA-GAPS |
| GET /channels/{channelId}/egress-allowlist/{allowlistId}/blast-radius (A) | EgressAllowlist | Build / Scripts / Outbound hosts panel in the editor | - | S-IA-GAPS |
| PUT /channels/{channelId}/egress-allowlist/{allowlistId}/enabled (A) | EgressAllowlist | Build / Scripts / Outbound hosts panel in the editor | - | S-IA-GAPS |
| GET /channels/{channelId}/event-responses/overlay (A) | EventResponses | no screen | overlay data read by the OBS alert page | - |
| POST /event-store/channels/{channelId}/import-legacy (A) | EventStore | Build / Gallery / Import (legacy bot data) | - | S-IA-STARTER |
| POST /event-store/channels/{channelId}/replay (A) | EventStore | Setup / Settings / Danger zone (replay events) | - | S-IA-GAPS |
| DELETE /channels/{channelId}/eventsub/subscriptions/{id} (A) | EventSub | Setup / Integrations / Twitch (subscription list) | - | S-IA-GAPS |
| GET /federation/peers/{peerId} (A) | Federation | Connect / Federation / Peer detail | - | S-IA-GAPS |
| GET /gdpr/requests/{id} (B) | GDPR | Profile menu / My data / Request status | - | S-IA-GAPS |
| POST /channels/{channelId}/import/streamelements (A) | Import | Build / Gallery / Import from StreamElements (first-run step too) | - | S-IA-STARTER |
| GET /integrations/discord/callback (A) | Integration OAuth | no screen | OAuth callback | - |
| GET /integrations/{provider}/callback (A) | Integration OAuth | no screen | OAuth callback | - |
| GET /channels/{channelId}/integrations (A) | Integrations | Setup / Integrations | - | S-IA-SETUP |
| DELETE /channels/{channelId}/integrations/spotify/credentials (B) | Integrations | Setup / Integrations | - | S-IA-SETUP |
| DELETE /channels/{channelId}/integrations/{integrationId} (B) | Integrations | Setup / Integrations | - | S-IA-SETUP |
| GET /channels/{channelId}/live-ops/raids/scoring-rules (A) | LiveOps | Live / Stream / Interactions (raid scoring rules) | - | S-IA-STREAM |
| PUT /channels/{channelId}/live-ops/raids/scoring-rules (A) | LiveOps | Live / Stream / Interactions (raid scoring rules) | - | S-IA-STREAM |
| GET /channels/{channelId}/live-ops/schedule/icalendar/subscribe (A) | LiveOps | Live / Stream / Schedule (iCal subscribe link) | - | S-IA-STREAM |
| GET /channels/{channelId}/marketplace/items (A) | Marketplace | Build / Gallery / Templates | - | S-IA-GALLERY |
| GET /channels/{channelId}/marketplace/items/{itemId} (B) | Marketplace | Build / Gallery / Templates | - | S-IA-GALLERY |
| GET /channels/{channelId}/marketplace/submissions/{submissionId} (B) | Marketplace | Build / Gallery / Templates | - | S-IA-GALLERY |
| GET /media-share/next (B) | Media Share | Music & Voice / Media Share / Queue (play next) | - | S-IA-MEDIA |
| GET /media-share/queue (A) | Media Share | Music & Voice / Media Share / Queue | - | S-IA-MEDIA |
| POST /channels/{channelId}/moderation/actions/mass-ban (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/actions/mass-ban/batches (A) | Moderation | People / Overview / Mass-ban batches | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/actions/mass-ban/channels (A) | Moderation | People / Overview / Mass-ban batches | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/actions/mass-ban/opt-ins (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| DELETE /channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin} (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| PUT /channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin} (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/bans (A) | Moderation | People / History / Bans and unban | - | S-IA-GAPS |
| DELETE /channels/{channelId}/moderation/bans/{userId} (A) | Moderation | People / History / Bans and unban | - | S-IA-GAPS |
| POST /channels/{channelId}/moderation/chat-filters/test (A) | Moderation | People / Rules / Test a filter | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/mass-ban-opt-in (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| PUT /channels/{channelId}/moderation/mass-ban-opt-in (A) | Moderation | People / Rules / Mass-ban settings and opt-in | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/protection-status (A) | Moderation | People / Overview / Standing of the chat | - | S-IA-PEOPLE |
| GET /channels/{channelId}/moderation/shoutout-overrides (B) | Moderation | People / Viewers / Viewer card (per-user settings) | - | S-IA-PEOPLE |
| GET /channels/{channelId}/spam-defense/lockdown (A) | Moderation | People / Rules / Spam defense lockdown (also a Deck button) | - | S-IA-PEOPLE |
| POST /channels/{channelId}/spam-defense/lockdown (A) | Moderation | People / Rules / Spam defense lockdown (also a Deck button) | - | S-IA-PEOPLE |
| POST /channels/{channelId}/spam-defense/lockdown/end (A) | Moderation | People / Rules / Spam defense lockdown (also a Deck button) | - | S-IA-PEOPLE |
| GET /channels/{channelId}/music/now-playing (A) | Music | Music & Voice / Music / Now playing | - | S-IA-MEDIA |
| GET /oauth-relay (A) | OAuthRelay | no screen | OAuth redirect relay for the browser; no user surface | - |
| POST /channels/{channelId}/obs/request (A) | OBS | Live / OBS / Advanced (raw request) | - | S-IA-GAPS |
| GET /overlay/bundle/{widgetId} (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /overlay/manifest (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /overlay/now-playing (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /overlay/queue (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /overlay/spotify-token (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /overlay/storage/{key} (A) | Overlay | no screen | OBS overlay page endpoint (browser source) | - |
| GET /channels/{channelId}/permissions (A) | Permissions | People / Roles / Individual permissions | - | S-IA-PEOPLE |
| POST /channels/{channelId}/permissions (A) | Permissions | People / Roles / Individual permissions | - | S-IA-PEOPLE |
| DELETE /channels/{channelId}/permissions/{userId} (A) | Permissions | People / Roles / Individual permissions | - | S-IA-PEOPLE |
| DELETE /channels/{channelId}/permits/{userId} (A) | Permits | People / Roles / Individual permissions (permits) | - | S-IA-PEOPLE |
| POST /channels/{channelId}/pipelines/validate (A) | Pipelines | Build / Pipelines / Editor (validate) | - | S-IA-GAPS |
| GET /channels/{channelId}/pipelines/{id}/platform-default (A) | Pipelines | Build / Pipelines / List (restore platform default) | - | S-IA-GAPS |
| POST /channels/{channelId}/pipelines/{id}/platform-default/restore (A) | Pipelines | Build / Pipelines / List (restore platform default) | - | S-IA-GAPS |
| GET /pipelines/options/{kind} (A) | Pipelines | Build / Pipelines / Editor (pickers) | - | S-IA-GAPS |
| GET /platform/analytics/stats (A) | Platform Analytics | Admin / Overview (platform stats) | - | S-IA-GAPS |
| GET /platform/content/audio-assets (A) | Platform Content | Admin / Content | - | S-IA-GAPS |
| POST /platform/content/audio-assets (A) | Platform Content | Admin / Content | - | S-IA-GAPS |
| DELETE /platform/content/audio-assets/{id} (A) | Platform Content | Admin / Content | - | S-IA-GAPS |
| GET /platform/content/definitions/{id}/versions/{versionId} (B) | Platform Content | Admin / Content | - | S-IA-GAPS |
| GET /platform/content/publish-jobs/{id} (B) | Platform Content | Admin / Content | - | S-IA-GAPS |
| GET /admin/platform-defaults/actions/{actionKey}/blast-radius (A) | Platform Defaults | Admin / Platform defaults (blast radius before saving) | - | S-IA-GAPS |
| DELETE /platform/iam/assignments/{assignmentId} (A) | Platform IAM | Admin / IAM | - | S-IA-GAPS |
| POST /platform/iam/principals/{principalId}/deactivate (A) | Platform IAM | Admin / IAM | - | S-IA-GAPS |
| GET /platform/iam/principals/{principalId}/permissions (A) | Platform IAM | Admin / IAM | - | S-IA-GAPS |
| GET /pronouns/me (B) | Pronouns | Viewer shell / Me / Pronouns | - | S-IA-ROLE-HOMES |
| GET /public/sr/by-channel/{channelName} (A) | PublicSongRequest | no screen | public song request page served by the server as plain HTML (paper section 5.3) | - |
| POST /public/sr/by-channel/{channelName} (A) | PublicSongRequest | no screen | public song request page served by the server as plain HTML (paper section 5.3) | - |
| GET /public/sr/{token} (A) | PublicSongRequest | no screen | public song request page served by the server as plain HTML (paper section 5.3) | - |
| POST /public/sr/{token} (A) | PublicSongRequest | no screen | public song request page served by the server as plain HTML (paper section 5.3) | - |
| GET /quotes/random (A) | Quotes | Build / Library / Quotes (random pick) | - | S-IA-GAPS |
| GET /channels/{channelId}/render-manifest (A) | Render Manifest | no screen | overlay and OBS render manifest read by the overlay page | - |
| GET /channels/{channelId}/rewards/leaderboard (B) | Rewards | Loyalty / Economy / Leaderboards | - | S-IA-GAPS |
| GET /channels/{channelId}/roles/effective/me (A) | Roles | People / Roles / Effective permissions (viewer card) | - | S-IA-PEOPLE |
| GET /channels/{channelId}/roles/effective/{userId} (A) | Roles | People / Roles / Effective permissions (viewer card) | - | S-IA-PEOPLE |
| GET /sound-clips/stream/{storageKey} (A) | Sound | no screen | media file delivery to OBS pages and players | - |
| PATCH /channels/{channelId}/stream/game (A) | Stream | Live / Stream / Info & presets | - | S-IA-STREAM |
| GET /channels/{channelId}/stream/status (A) | Stream | Live / Stream / Info & presets | - | S-IA-STREAM |
| PATCH /channels/{channelId}/stream/tags (A) | Stream | Live / Stream / Info & presets | - | S-IA-STREAM |
| PATCH /channels/{channelId}/stream/title (A) | Stream | Live / Stream / Info & presets | - | S-IA-STREAM |
| GET /system/ipc (A) | System | Admin / System / IPC dev keys | - | S-IA-GAPS |
| GET /system/ipc/keys (A) | System | Admin / System / IPC dev keys | - | S-IA-GAPS |
| POST /system/ipc/keys (A) | System | Admin / System / IPC dev keys | - | S-IA-GAPS |
| DELETE /system/ipc/keys/{keyId} (A) | System | Admin / System / IPC dev keys | - | S-IA-GAPS |
| GET /system/setup/bot/oauth-url (B) | System | Setup / Integrations / Bot account | - | S-IA-SETUP |
| GET /system/setup/bot/status (B) | System | Setup / Integrations / Bot account | - | S-IA-SETUP |
| PUT /system/setup/credentials/discord (A) | System | Admin / Providers / Platform credentials | - | S-IA-GAPS |
| PUT /system/setup/credentials/kick (A) | System | Admin / Providers / Platform credentials | - | S-IA-GAPS |
| PUT /system/setup/credentials/spotify (A) | System | Admin / Providers / Platform credentials | - | S-IA-GAPS |
| PUT /system/setup/credentials/youtube (A) | System | Admin / Providers / Platform credentials | - | S-IA-GAPS |
| GET /system/status (A) | System | Home / Stream health and Admin / System | - | S-IA-GAPS |
| DELETE /channels/{channelId}/tts/me/voice (B) | TTS | Viewer shell / Me / TTS voice | - | S-IA-ROLE-HOMES |
| GET /channels/{channelId}/tts/me/voice (B) | TTS | Viewer shell / Me / TTS voice | - | S-IA-ROLE-HOMES |
| PUT /channels/{channelId}/tts/me/voice (B) | TTS | Viewer shell / Me / TTS voice | - | S-IA-ROLE-HOMES |
| POST /channels/{channelId}/tts/voices/assignments/import (A) | TTS | Music & Voice / TTS / Voices | - | S-IA-MEDIA |
| GET /channels/{channelId}/timers/{id}/platform-default (A) | Timers | Build / Triggers & Timers / Timers (restore platform default) | - | S-IA-TRIGGERS |
| POST /channels/{channelId}/timers/{id}/platform-default/restore (A) | Timers | Build / Triggers & Timers / Timers (restore platform default) | - | S-IA-TRIGGERS |
| GET /viewers/{viewerId}/data (A) | Viewer Data | People / Viewers / Viewer card (custom data) | - | S-IA-PEOPLE |
| POST /webhooks/in/{token} (A) | Webhooks | no screen | webhook receiver | - |
| POST /webhooks/kick (A) | Webhooks | no screen | webhook receiver | - |
| POST /channels/{channelId}/widgets/{widgetId}/compile (B) | Widgets | Build / Overlays / My overlays (editor: compile) | - | S-IA-GALLERY |
| GET /channels/{channelId}/widgets/{widgetId}/versions/{versionId} (B) | Widgets | Build / Overlays / My overlays (editor: version) | - | S-IA-GALLERY |

### Built-in commands

Deck button is "yes" when the command takes no viewer input and a streamer would send it on stream. Floor is the default level in code (L2 census).

| Command | Shown in (Commands: Built-in) | Deck button? (yes/no) | Floor if known |
|---|---|---|---|
| !uptime | Build / Commands / Built-in | yes | Everyone |
| !update | Build / Commands / Built-in | no | Everyone |
| !lurk | Build / Commands / Built-in | no | Everyone |
| !unlurk | Build / Commands / Built-in | no | Everyone |
| !accountage | Build / Commands / Built-in | no | Everyone |
| !followage | Build / Commands / Built-in | no | Everyone |
| !quote | Build / Commands / Built-in | no | Everyone |
| !sr | Build / Commands / Built-in | no | Everyone |
| !skip | Build / Commands / Built-in | yes | Everyone |
| !queue | Build / Commands / Built-in | yes | Everyone |
| !volume | Build / Commands / Built-in | no | Everyone |
| !song | Build / Commands / Built-in | yes | Everyone |
| !banger | Build / Commands / Built-in | yes | Everyone |
| !commands | Build / Commands / Built-in | yes | Everyone |
| !help | Build / Commands / Built-in | yes | Everyone |
| !bansong | Build / Commands / Built-in | no | Everyone |
| !leaderboard | Build / Commands / Built-in | yes | Everyone |
| !playlist | Build / Commands / Built-in | yes | Everyone |
| !whisper | Build / Commands / Built-in | no | Moderator |
| !discord | Build / Commands / Built-in | yes | Everyone |
| !coinflip | Build / Commands / Built-in | no | Everyone |
| !dice | Build / Commands / Built-in | no | Everyone |
| !slots | Build / Commands / Built-in | no | Everyone |
| !permit | Build / Commands / Built-in | no | Moderator |
| !unpermit | Build / Commands / Built-in | no | Moderator |
| !whitelist | Build / Commands / Built-in | no | Broadcaster |
| !unwhitelist | Build / Commands / Built-in | no | Broadcaster |
| !allow | Build / Commands / Built-in | no | Lead Moderator |
| !disallow | Build / Commands / Built-in | no | Lead Moderator |
| !voice | Build / Commands / Built-in | no | Everyone |
| !stats | Build / Commands / Built-in | no | Everyone |
| !profile | Build / Commands / Built-in | no | Everyone |
| !media | Build / Commands / Built-in | no | Everyone |
| !forgetme | Build / Commands / Built-in | no | Everyone |
| !mydata | Build / Commands / Built-in | no | Everyone |
| !gdpr | Build / Commands / Built-in | no | Everyone |

### Overlay kinds

| Kind | Page (Build / Overlays) | Deck show-or-hide button (yes) |
|---|---|---|
| alerts | Build / Overlays / My overlays (auto-provisioned, not in gallery browse) | yes |
| goal_bar | Build / Overlays / Gallery | yes |
| labels | Build / Overlays / Gallery | yes |
| drop_game | Build / Overlays / Gallery | yes |
| raffle | Build / Overlays / Gallery | yes |
| heist | Build / Overlays / Gallery | yes |
| crash | Build / Overlays / Gallery | yes |
| event_ticker | Build / Overlays / Gallery | yes |
| chat_box | Build / Overlays / Gallery | yes |
| now_playing | Build / Overlays / Gallery | yes |
| sr_queue | Build / Overlays / Gallery | yes |
| audio | Build / Overlays / My overlays (auto-provisioned, not in gallery browse) | yes |
| tts_caption | Build / Overlays / My overlays (auto-provisioned, not in gallery browse) | yes |
| poll_prediction | Build / Overlays / Gallery | yes |
| redemption_alert | Build / Overlays / Gallery | yes |
| countdown_timer | Build / Overlays / Gallery | yes |
| emote_wall | Build / Overlays / Gallery | yes |
| custom_data | Build / Overlays / Gallery | yes |
| recent_followers | Build / Overlays / Gallery | yes |
| sub_train | Build / Overlays / Gallery | yes |
| socials | Build / Overlays / Gallery | yes |
| top_cheerers | Build / Overlays / Gallery | yes |
| lucky_feather | Build / Overlays / Gallery | yes |

### Events

Platform prefix marks Kick and YouTube types. Keys that are template variables (user, stream, channel fields) are not events: they go to the variable picker in the Build editors. Deck test button and Live feed on Home describe the NEW layout (the target), not today. The Event Responses tab names are the groupings by event type.

| Event | Event Responses tab | Deck test button (yes/no) | Live feed on Home (yes/no) |
|---|---|---|---|
| channel.ad.break.begin | Ads | yes | yes |
| channel.ad_break.begin | Ads | yes | yes |
| channel.ad_break.end | Ads | yes | yes |
| channel.ad_break.upcoming | Ads | yes | yes |
| channel.ban | Moderation | no | yes |
| channel.bits.use | Cheers & bits | yes | yes |
| channel.channel_points_automatic_reward_redemption.add | Channel points | yes | yes |
| channel.channel_points_custom_reward.add | Channel points | yes | yes |
| channel.channel_points_custom_reward.remove | Channel points | yes | yes |
| channel.channel_points_custom_reward.update | Channel points | yes | yes |
| channel.channel_points_custom_reward_redemption.add | Channel points | yes | yes |
| channel.channel_points_custom_reward_redemption.update | Channel points | yes | yes |
| channel.charity_campaign.donate | Charity | yes | yes |
| channel.charity_campaign.progress | Charity | yes | yes |
| channel.charity_campaign.start | Charity | yes | yes |
| channel.charity_campaign.stop | Charity | yes | yes |
| channel.chat.clear | Moderation | no | yes |
| channel.chat.clear_user_messages | Moderation | no | yes |
| channel.chat.message | Chat | no | no |
| channel.chat.message_delete | Moderation | no | yes |
| channel.chat.notification | Chat | no | no |
| channel.chat.user_message_hold | Moderation | no | yes |
| channel.chat.user_message_update | Chat | no | no |
| channel.chat_settings.update | Chat | no | no |
| channel.cheer | Cheers & bits | yes | yes |
| channel.custom_power_up_redemption.add | Channel points | yes | yes |
| channel.delete | not an event: a broadcaster-only permission action (PermissionService.cs:78) | no | no |
| channel.display | not an event: template variable (variable picker in Build editors) | no | no |
| channel.follow | Follows & subs | yes | yes |
| channel.followed | Follows & subs | yes | yes |
| channel.game | not an event: template variable (variable picker in Build editors) | no | no |
| channel.goal.begin | Hype train & goals | yes | yes |
| channel.goal.end | Hype train & goals | yes | yes |
| channel.goal.progress | Hype train & goals | yes | yes |
| channel.guest_star_guest.update | Guest Star | no | no |
| channel.guest_star_session.begin | Guest Star | no | no |
| channel.guest_star_session.end | Guest Star | no | no |
| channel.guest_star_settings.update | Guest Star | no | no |
| channel.hype_train.begin | Hype train & goals | yes | yes |
| channel.hype_train.end | Hype train & goals | yes | yes |
| channel.hype_train.progress | Hype train & goals | yes | yes |
| channel.id | not an event: template variable (variable picker in Build editors) | no | no |
| channel.moderate | Moderation | no | yes |
| channel.moderator.add | Moderation | no | yes |
| channel.moderator.remove | Moderation | no | yes |
| channel.name | not an event: template variable (variable picker in Build editors) | no | no |
| channel.points.custom.reward.redemption.add | Channel points | yes | yes |
| channel.points.custom.reward.redemption.update | Channel points | yes | yes |
| channel.poll.begin | Polls & predictions | yes | yes |
| channel.poll.end | Polls & predictions | yes | yes |
| channel.poll.progress | Polls & predictions | yes | yes |
| channel.prediction.begin | Polls & predictions | yes | yes |
| channel.prediction.end | Polls & predictions | yes | yes |
| channel.prediction.lock | Polls & predictions | yes | yes |
| channel.prediction.progress | Polls & predictions | yes | yes |
| channel.raid | Raids & shoutouts | yes | yes |
| channel.raid.out | Raids & shoutouts | yes | yes |
| channel.raid.outgoing | Raids & shoutouts | yes | yes |
| channel.raid.start | Raids & shoutouts | yes | yes |
| channel.reward.redemption.updated | Channel points | yes | yes |
| channel.shared_chat.begin | Chat | no | no |
| channel.shared_chat.end | Chat | no | no |
| channel.shared_chat.update | Chat | no | no |
| channel.shield_mode.begin | Moderation | no | yes |
| channel.shield_mode.end | Moderation | no | yes |
| channel.shoutout.create | Raids & shoutouts | yes | yes |
| channel.shoutout.receive | Raids & shoutouts | yes | yes |
| channel.subscribe | Follows & subs | yes | yes |
| channel.subscription.end | Follows & subs | yes | yes |
| channel.subscription.gift | Follows & subs | yes | yes |
| channel.subscription.gift.anonymous | Follows & subs | yes | yes |
| channel.subscription.gift.received | Follows & subs | yes | yes |
| channel.subscription.gift.received.anonymous | Follows & subs | yes | yes |
| channel.subscription.gifts | Follows & subs | yes | yes |
| channel.subscription.message | Follows & subs | yes | yes |
| channel.subscription.new | Follows & subs | yes | yes |
| channel.subscription.renewal | Follows & subs | yes | yes |
| channel.suspicious_user.message | Moderation | no | yes |
| channel.suspicious_user.update | Moderation | no | yes |
| channel.timeout | Moderation | no | yes |
| channel.title | not an event: template variable (variable picker in Build editors) | no | no |
| channel.transfer | not an event: a broadcaster-only permission action (PermissionService.cs:78) | no | no |
| channel.unban | Moderation | no | yes |
| channel.unban_request.create | Moderation | no | yes |
| channel.unban_request.resolve | Moderation | no | yes |
| channel.update | Stream status | yes | yes |
| channel.url | not an event: template variable (variable picker in Build editors) | no | no |
| channel.vip.add | Moderation | no | yes |
| channel.vip.remove | Moderation | no | yes |
| channel.warning.acknowledge | Moderation | no | yes |
| channel.warning.send | Moderation | no | yes |
| stream.ad.break.began | Ads | yes | yes |
| stream.channel.updated | Stream status | yes | yes |
| stream.game | not an event: template variable (variable picker in Build editors) | no | no |
| stream.guest.star.guest.updated | Guest Star | no | no |
| stream.guest.star.session.began | Guest Star | no | no |
| stream.guest.star.session.ended | Guest Star | no | no |
| stream.guest.star.settings.updated | Guest Star | no | no |
| stream.offline | Stream status | yes | yes |
| stream.online | Stream status | yes | yes |
| stream.raid | Raids & shoutouts | yes | yes |
| stream.shoutout.received | Raids & shoutouts | yes | yes |
| stream.shoutout.sent | Raids & shoutouts | yes | yes |
| stream.title | not an event: template variable (variable picker in Build editors) | no | no |
| stream.uptime | not an event: template variable (variable picker in Build editors) | no | no |
| stream.viewers | not an event: template variable (variable picker in Build editors) | no | no |
| user.bits | not an event: template variable (variable picker in Build editors) | no | no |
| user.displayname | not an event: template variable (variable picker in Build editors) | no | no |
| user.get | not an event: template variable (variable picker in Build editors) | no | no |
| user.id | not an event: template variable (variable picker in Build editors) | no | no |
| user.lastmessage | not an event: template variable (variable picker in Build editors) | no | no |
| user.link | not an event: template variable (variable picker in Build editors) | no | no |
| user.login | not an event: template variable (variable picker in Build editors) | no | no |
| user.lookup | not an event: template variable (variable picker in Build editors) | no | no |
| user.name | not an event: template variable (variable picker in Build editors) | no | no |
| user.object | not an event: template variable (variable picker in Build editors) | no | no |
| user.possessive | not an event: template variable (variable picker in Build editors) | no | no |
| user.pronouns | not an event: template variable (variable picker in Build editors) | no | no |
| user.provider | not an event: template variable (variable picker in Build editors) | no | no |
| user.role | not an event: template variable (variable picker in Build editors) | no | no |
| user.subject | not an event: template variable (variable picker in Build editors) | no | no |
| user.tense | not an event: template variable (variable picker in Build editors) | no | no |
| user.update | Bot account: user-scoped EventSub on the bot identity (EventSubConditionBuilder.cs:156), no channel response | no | no |
| user.whisper.message | Bot account: the bot inbox, subscribed once on the platform plane (BotLifecycleService.cs:157), no channel response | no | no |
| automod.message.hold | Moderation | no | yes |
| automod.message.update | Moderation | no | yes |
| automod.settings.update | Moderation | no | yes |
| automod.terms.update | Moderation | no | yes |
| engagement.first_time_chatter | Engagement (first chatter, returning, streak, modiversary) | yes | yes |
| engagement.modiversary | Engagement (first chatter, returning, streak, modiversary) | yes | yes |
| engagement.returning_chatter | Engagement (first chatter, returning, streak, modiversary) | yes | yes |
| engagement.watch_streak | Engagement (first chatter, returning, streak, modiversary) | yes | yes |
| kick:chat.message.sent | Chat | no | no |
| kick:channel.followed | Follows & subs | yes | yes |
| kick:channel.subscription.new | Follows & subs | yes | yes |
| kick:channel.subscription.renewal | Follows & subs | yes | yes |
| kick:channel.subscription.gifts | Follows & subs | yes | yes |
| kick:channel.reward.redemption.updated | Channel points | yes | yes |
| kick:livestream.status.updated | Stream status | yes | yes |
| kick:livestream.metadata.updated | Stream status | yes | yes |
| kick:moderation.banned | Moderation | no | yes |
| kick:kicks.gifted | Follows & subs | yes | yes |
| youtube:textMessageEvent | Chat | no | no |
| youtube:superChatEvent | Cheers & bits | yes | yes |
| youtube:superStickerEvent | Cheers & bits | yes | yes |
| youtube:newSponsorEvent | Follows & subs | yes | yes |
| youtube:memberMilestoneChatEvent | Follows & subs | yes | yes |
| youtube:membershipGiftingEvent | Follows & subs | yes | yes |
| youtube:giftMembershipReceivedEvent | Follows & subs | yes | yes |

### Counts

| Category | Placed (N) | Total (M) | UNPLACED |
|---|---|---|---|
| Today routes (incl. Admin) | 46 | 46 | 0 |
| Participant pages | 6 | 6 | 0 |
| Server operations with no app call | 150 | 150 | 0 |
| Server operations with a client method but no screen | 30 | 30 | 0 |
| Built-in commands | 36 | 36 | 0 |
| Overlay kinds | 23 | 23 | 0 |
| Event types and keys | 149 | 149 | 0 |

UNPLACED rows: 0.

## design-consistency-plan

Filed 2026-11-08. Lists remaining work only. A finished row is deleted, never marked done.

Owner request, Stoney, 2026-11-08, verbatim: "the issue is that he is not working much so things are not getting done when i need them to be done, so we do the work. i like you to file a plan for bringing in his desging items form figma and work through the consistency of every screen and tackling his points."

Scope: bring the designer's Figma kit items into the dashboard, make every screen consistent, and handle aaoa's points from the stream of 2026-11-04 (VOD v2919194023).

Sources (all read this run unless marked):

- Critique inventory: scratchpad `aaoa-critique-inventory.md` (15 points, 4 brand notes). Items 13 and 14 came from short transcript snippets only; each quote is a lead, not a full reading.
- Figma ledger: scratchpad `lane-a-figma-ledger.md`. Kit file `Y3uHgP9au3Gm9piJ68fR0s`, page `363:1721` (Components). M = 269 kit items (51 control variants and 218 icons). Compared by design values: 40 of 269.
- Routes: scratchpad `route-ledger.json`. 102 route records, 90 of them under `dashboard/src/views/`.
- Navigation: `dashboard/src/layouts/dashboard/navigation.ts`, `adminNavigation.ts`, `settingsNavigation.ts` (`SidebarEntries.vue` only renders the groups).
- Product decisions: `.claude/docs/design/PRODUCT-ALIGNMENT.md` (D7 one lane for backend and frontend; D8 stabilize before adding).

Rules for every row (CLAUDE.md, Critical Rules):

- Load the `sleak` skill before any UI edit: one primary action per group, concentric radius, scarce accent.
- shadcn new-york and the kit tokens (`dashboard/src/styles/tokens.css:57-77`, `--kit-*`) are the source. Never hardcode a color. A size difference alone is not a mismatch (compact shadcn sizes stay).
- An icon-only action button is at least shadcn `size="icon"` (36px) with a 20px icon (`size-5`).
- Shared files (components, lib, layouts, i18n, router) change under `lane-lock.sh take shared <lane>` and commit alone. The dashboard commit goes through `scripts/dashboard-commit.ps1`.
- Figma exports are poor (dotted edges do not render). Rebuild from the design values. Never paste exported code.

Lanes (from the manager brief):

| Lane | Work | Order |
| --- | --- | --- |
| A | Figma inventory and kit gaps (section "Figma items") | first, parallel with B and E |
| B | Shared primitives: spacing, icon placement, tags, dividers, scrollbar gutter, search stroke (points 11, 12, 13) | parallel with A |
| C | Screens, in chunks (section "Screens"); sidebar and home proposals first (points 3, 4, 5, 6, 14) | after B lands |
| D | Wording and entry paths (points 1, 7) | parallel with C |
| E | Check only: aaoa's role on the live box (point 2) | first |

Acceptance legend:

- GATE = the dashboard gates pass (`scripts/dashboard-commit.ps1`: vue-tsc, oxlint, eslint, cspell, the whole vitest run).
- SS = screenshot of the rendered Vue component beside the Figma node, region by region.
- CSS = computed style of the rendered element.
- SHOT = a rendered screenshot at 1280px and at 360px, checked against one primary action per group, concentric radius and scarce accent.
- A screen or primitive is done only by its acceptance check. A self-rating never counts (point 10).

---

### Architecture

N of M: 90 of 90 route records under `views/` listed. Data sources were found by grep of each view file's `@/api/...` imports (composables shown only when no api module is imported). Paths are relative to their frame: dashboard routes under `/app/`, settings under `/app/settings/`, admin under `/app/admin/`. The full URL of the site and viewer routes is not checked.

Navigation groups (from `navigation.ts`, `settingsNavigation.ts`, `adminNavigation.ts`):

- Dashboard sidebar, 7 groups: home, people, live, musicVoice, build, loyalty, setup.
- Settings sidebar, 7 groups: back, settings.you, settings.bot, settings.connections, settings.developers, settings.access, settings.account.
- Admin sidebar, 6 groups: back, admin.activity, admin.people, admin.billing, admin.safety, admin.configuration.

Not checked: the page `dashboard-catalog` and `dashboard-events` have no sidebar entry in `navigation.ts` (grep for their route names found none); other entry points are not checked.

| # | Route (name) | Group | Data source (api module) |
| --- | --- | --- | --- |
| 1 | admin/tenants (dashboard-admin-tenants) | admin.people | admin, errors |
| 2 | admin/overview (dashboard-admin-overview) | admin.activity | adminOverview |
| 3 | admin/eventsub-health (dashboard-admin-eventsub-health) | admin.activity | adminActivity, errors |
| 4 | admin/channels/:channelId/:tab? (dashboard-admin-channels-console) | not in sidebar (child of tenants; not checked) | admin, adminDiagnostics |
| 5 | admin/webhook-deliveries (dashboard-admin-webhook-deliveries) | admin.activity | adminActivity, errors |
| 6 | admin/spam-defaults (dashboard-admin-spam-defaults) | admin.safety | adminSpamDefaults, errors |
| 7 | admin/providers (dashboard-admin-providers) | admin.configuration | adminProviders, errors |
| 8 | admin/feature-flags (dashboard-admin-feature-flags) | admin.configuration | adminFeatureFlags, errors |
| 9 | admin/scheduled-jobs (dashboard-admin-scheduled-jobs) | admin.activity | adminActivity, errors |
| 10 | admin/support (dashboard-admin-support) | admin.people | adminSupport, errors |
| 11 | admin/data-requests (dashboard-admin-data-requests) | admin.safety | adminDataRequests |
| 12 | admin/event-replay (dashboard-admin-event-replay) | admin.activity | admin, adminEventReplay |
| 13 | admin/trust-safety (dashboard-admin-trust-safety) | admin.safety | adminSupport, adminTrustSafety |
| 14 | admin/tenant-usage (dashboard-admin-tenant-usage) | admin.activity | adminActivity, adminUsage, errors |
| 15 | admin/error-budget (dashboard-admin-error-budget) | admin.activity | adminActivity, adminErrorBudget, errors |
| 16 | admin/content (dashboard-admin-content) | admin.configuration | adminContent |
| 17 | admin/billing (dashboard-admin-billing) | admin.billing | not checked (the view imports no api module directly; sibling files import several admin* modules) |
| 18 | admin/audit-log (dashboard-admin-audit-log) | admin.activity | adminAudit, errors |
| 19 | admin/platform-bot (dashboard-admin-platform-bot) | admin.configuration | adminPlatformBot, whiteLabelBot |
| 20 | admin/access (dashboard-admin-access) | admin.configuration | adminAccess, auth |
| 21 | admin/system (dashboard-admin-system) | admin.configuration | adminSystem |
| 22 | admin/platform-defaults (dashboard-admin-platform-defaults) | admin.configuration | not checked (same as row 17) |
| 23 | analytics (dashboard-analytics) | live | analytics |
| 24 | catalog (dashboard-catalog) | not in sidebar | codeScripts, community |
| 25 | channel-points (dashboard-channel-points) | loyalty | rewards |
| 26 | chat (dashboard-chat) | live | chat, access, auth (ChatView.vue) |
| 27 | viewer-chat (dashboard-viewer-chat) | live | same view as row 26 |
| 28 | :channel/chat (viewer-chat) | viewer frame | same view as row 26 |
| 29 | :channel/twitch (viewer-external-chat) | viewer frame | auth, chat, chatIdentity, signIn |
| 30 | chat (popout-chat) | popout frame | same view as row 26 |
| 31 | commands (dashboard-commands) | build | commands |
| 32 | settings/discord (dashboard-settings-discord) | settings.connections | discord |
| 33 | economy (dashboard-economy) | loyalty | economy, permissions |
| 34 | event-responses (dashboard-event-responses) | build | eventResponses |
| 35 | events (dashboard-events) | not in sidebar | home |
| 36 | giveaways (dashboard-giveaways) | loyalty | giveaways |
| 37 | (empty path) (dashboard-home) | home | home, stream |
| 38 | media-share (dashboard-media-share) | musicVoice | mediaShare, widgets |
| 39 | music (dashboard-music) | musicVoice | music, home, access, playerButtons |
| 40 | obs (dashboard-obs) | live | obs, obsOutputs, access, widgets |
| 41 | overlays (dashboard-overlays) | build | widgets |
| 42 | people (dashboard-people) | people | people, community |
| 43 | pick-lists (dashboard-pick-lists) | build | pickLists |
| 44 | pipelines (dashboard-pipelines) | build | pipelines, access |
| 45 | pipelines/:id (dashboard-pipeline) | child of pipelines | pipelines, access, errors |
| 46 | polls (dashboard-polls) | live | liveOps |
| 47 | quotes (dashboard-quotes) | loyalty | quotes |
| 48 | scripts (dashboard-scripts) | build | codeScripts |
| 49 | settings/api-devices (dashboard-settings-api-devices) | settings.developers | automationTokens |
| 50 | settings/automod (dashboard-settings-automod) | settings.access | automod |
| 51 | settings/banned (dashboard-settings-banned) | settings.access | bans |
| 52 | settings/billing (dashboard-settings-billing) | settings.account | billing |
| 53 | settings/blocked-terms (dashboard-settings-blocked-terms) | settings.access | blockedTerms |
| 54 | settings/channel-management (dashboard-settings-channel-management) | settings.account | channelManagement |
| 55 | settings/chat-filters (dashboard-settings-chat-filters) | settings.access | chatFilters |
| 56 | settings/custom-event-feeds (dashboard-settings-custom-event-feeds) | settings.developers | customEventFeeds |
| 57 | settings/escalation (dashboard-settings-escalation) | settings.access | escalationPolicy |
| 58 | settings/event-journal (dashboard-settings-event-journal) | settings.access | eventJournal, people |
| 59 | settings/features (dashboard-settings-features) | settings.bot | features |
| 60 | settings/federation (dashboard-settings-federation) | settings.connections | federation |
| 61 | settings/integrations (dashboard-settings-integrations) | settings.connections | integrations, home |
| 62 | settings/permissions (dashboard-settings-permissions) | settings.access | access, permissions |
| 63 | settings/reports (dashboard-settings-reports) | settings.access | reports |
| 64 | settings/resource-limits (dashboard-settings-resource-limits) | settings.account | resourceLimits, billing |
| 65 | settings (dashboard-settings) | settings.you | none found (ReadabilityView.vue imports no api module) |
| 66 | settings/bot-basics (dashboard-settings-bot-basics) | settings.bot | settings, errors (BasicsView.vue) |
| 67 | settings/bot-personality (dashboard-settings-bot-personality) | settings.bot | personalitySettings (PersonalityView.vue) |
| 68 | settings/engagement-triggers (dashboard-settings-engagement-triggers) | settings.bot | engagement (EngagementView.vue) |
| 69 | settings/supporter-sources (dashboard-settings-supporter-sources) | settings.connections | not checked (SupporterSourcesView.vue under views/dashboard/supporters, not read) |
| 70 | settings/shoutouts (dashboard-settings-shoutouts) | settings.bot | shoutoutSettings |
| 71 | settings/spam-defense (dashboard-settings-spam-defense) | settings.access | spamDefensePolicy |
| 72 | settings/trust-policy (dashboard-settings-trust-policy) | settings.access | trustPolicy |
| 73 | settings/webhooks (dashboard-settings-webhooks) | settings.developers | webhooks, pipelines |
| 74 | settings/white-label-bot (dashboard-settings-white-label-bot) | settings.bot | whiteLabelBot, home, errors |
| 75 | settings/your-data (dashboard-settings-your-data) | settings.account | yourData |
| 76 | sounds (dashboard-sounds) | musicVoice | soundClips |
| 77 | stream (dashboard-stream) | live | stream |
| 78 | supporters (dashboard-supporters) | loyalty | supporters, home |
| 79 | triggers-timers (dashboard-triggers-timers) | build | timers, liveOps |
| 80 | tts (dashboard-tts) | musicVoice | tts |
| 81 | voice-triggers (dashboard-voice-triggers) | build | voiceTriggers |
| 82 | vtube-studio (dashboard-vtube-studio) | live | vts |
| 83 | (empty path) (home, site) | site frame | auth (a sibling file; not checked in the view itself) |
| 84 | invite/:code (invite) | site frame | auth, billing, signIn |
| 85 | login (login) | site frame | activeBot, signIn |
| 86 | /:pathMatch(.*)* (not-found) | site frame | none (static page; not checked beyond zero imports) |
| 87 | setup (setup) | site frame | setup |
| 88 | :channel/me (viewer-account) | viewer frame | viewer, viewerAccount |
| 89 | (empty path) (viewer-channels) | viewer frame | channels, viewer |
| 90 | :channel (viewer-me) | viewer frame | viewer |

Data-source gaps to close in lane C before the page is touched: rows 4, 17, 22, 69, 83, 86 (labelled "not checked" above).

---

### Figma items

N of M: 29 control rows (18 partial and 11 not checked, of 51 control variants) and 218 icon rows. Matching controls (22 of 51) have no row because this plan lists remaining work only. Icons: 0 of 218 were compared by glyph.

#### Controls: partial (18)

| Node id | Item | Difference | Acceptance check |
| --- | --- | --- | --- |
| 308:1606 | Primary button, Default | Letter-spacing: kit 0.51px, code none. Icon chips: kit 24px circle rgba(0,0,0,0.1) behind each icon, code has none. Border: kit rgba(26,46,34,0.2), code border-black/20 | CSS letter-spacing 0.03em; SS vs 308:1606 |
| 308:1626 | Primary button, Loading | Button has no loading state. Kit shows a 24px designer Loader; `Spinner.vue:4` imports Loader2Icon from `@lucide/vue` at size-4 | grep `Spinner.vue` for `@lucide` returns none; SS vs 308:1626 |
| 391:1788 | Primary destructive, Default | Missing tracking 0.51px and icon chips. Border kit rgba(27,27,27,0.2) vs black/20 | SS vs 391:1788 |
| 310:1519 | Secondary button, Default | Missing tracking 0.51px and icon chips rgba(237,235,255,0.1) | SS vs 310:1519 |
| 310:1533 | Secondary button, Focused | Kit border rgba(237,235,255,0.64) plus ring rgba(255,255,255,0.64); code uses `--kit-focus-soft` for both, so border color differs | CSS border-color on focus |
| 310:1545 | Secondary button, Loading | Same as 308:1626 | Same as 308:1626 |
| 310:1580 | Action button, Loading | Same as 308:1626 | Same as 308:1626 |
| 235:1455 | Switch, off | Kit border 1.5px white, code 1px in `--kit-pill-from` | CSS border-width 1.5px |
| 235:1464 | Radio, off | Kit border 2px #484848, code 1px `--kit-outline` | CSS border-width 2px |
| 235:1469 | Checkbox, off | Kit border 2px #484848, code 1px `--kit-outline` | CSS border-width 2px |
| 235:1472 | Tooltip, tail right | Radius kit 18 vs code `rounded-2xl` 16. Tail: kit 26px rounded blob with 8px visible; code 10px square rotated 45deg (`TooltipContent.vue:31`) | SS tail region vs 235:1472 |
| 235:1479 | Tooltip, tail left | Same tail difference; tail alignment at call sites not checked | SS vs 235:1479 |
| 235:1486 | Tooltip, tail middle | Same tail difference | SS vs 235:1486 |
| 308:1581 | Input field, Default | Kit h54, radius 16, bg #191919, border #1f1f1f, Geist 16, placeholder white 0.32. Code: `rounded-md`, `bg-transparent dark:bg-input/30`, `border-input`; no kit field tokens. Label and helper (`field/`) not compared | CSS bg rgb(25,25,25), border rgb(31,31,31), radius 16 |
| 308:1583 | Input field, Hover | Kit bg #222, border #383838; code has no hover rule for bg or border | CSS on hover |
| 308:1590 | Input field, Focused | Kit border #62626a plus 2px ring #62626a; code `border-ring` and `ring-3 ring/50`, `--ring` is oklch lilac (`tokens.css:98`) | CSS focus ring rgb(98,98,106) |
| 308:1597 | Input field, Filled | Kit text white; code foreground token; bg and border as Default | SS vs 308:1597 |
| 363:2202 | Segmented controls | Kit track bg #191919, border #1f1f1f, pill 53, pad 6; sliding selector gradient #2a2a2a to #242424, border white 0.08, radius 32; inactive text #606060 Medium, active white SemiBold. Code: `TabsList.vue` `bg-muted rounded-lg`, trigger `rounded-md`, no sliding selector, no kit tokens | SS vs 363:2202; grep `--kit` tokens in `components/ui/tabs/` |

Shared fix behind rows 308:1606 to 310:1580: one change in `components/ui/button/index.ts` (tracking, icon chips, loading state) and one in `components/ui/spinner/Spinner.vue`, not one edit per call site. Same for the badge (tracking 0.24px and 14px icon chips are minor and absent).

#### Controls: not checked (11)

| Node id | Item | Difference | Acceptance check |
| --- | --- | --- | --- |
| 391:1893 | Secondary destructive, state 1 of 5 (frame 391:1892) | not checked (no design read) | read the node with get_design_context, then SS vs 391:1893 |
| 391:1897 | Secondary destructive, state 2 of 5 | not checked | same, vs 391:1897 |
| 391:1901 | Secondary destructive, state 3 of 5 | not checked | same, vs 391:1901 |
| 391:1905 | Secondary destructive, state 4 of 5 | not checked | same, vs 391:1905 |
| 391:1912 | Secondary destructive, state 5 of 5 | not checked | same, vs 391:1912 |
| 391:1810 | Action destructive, state 1 of 5 (frame 391:1809) | not checked | read the node, then SS vs 391:1810 |
| 391:1815 | Action destructive, state 2 of 5 | not checked | same, vs 391:1815 |
| 391:1820 | Action destructive, state 3 of 5 | not checked | same, vs 391:1820 |
| 391:1825 | Action destructive, state 4 of 5 | not checked | same, vs 391:1825 |
| 391:1833 | Action destructive, state 5 of 5 | not checked | same, vs 391:1833 |
| 1053:2933 | Switch slider-line (frame 1053:2932) | not checked | read the node, then SS vs 1053:2933 |

#### Icons (218)

Source pack: `dashboard/src/assets/icons/line` (1549 svg files, imported as `~icons/nnz/<name>`). Brand logos come from `components/layout/PlatformLogo.vue` (simple-icons: twitch, kick, youtube, x at lines 20-23).

Codes used in the table:

- G = a same-name pack file exists; the glyph is not compared. Check: render both at 24px and SS-diff the path data.
- M = no same-name pack file (a missing file does not prove a missing icon). Check: write the kit-name to pack-name map row first, then render both at 24px and SS-diff. Until the map exists the row stays "not checked".
- S = social logo with no same-name pack file. Check: the map row, or a documented decision that the logo is not used by the dashboard. Only twitch, kick, youtube and x are drawn today.

The map file (kit name to pack name) is part of lane A and is written once, then every M row is checked against it.

| Node id | Item (group) | Code | Acceptance check |
| --- | --- | --- | --- |
| 363:1839 | Ticket (system) | G | 24px SS vs ticket.svg |
| 363:1817 | Location (system) | G | 24px SS vs location.svg |
| 363:1819 | Lock (system) | M | map row, then 24px SS |
| 363:1835 | Unlock (system) | M | map row, then 24px SS |
| 363:1791 | Bag (system) | M | map row, then 24px SS |
| 363:1793 | Bag 2 (system) | M | map row, then 24px SS |
| 363:1803 | Filter (system) | M | map row, then 24px SS |
| 363:1795 | Category (system) | M | map row, then 24px SS |
| 363:1823 | Logout (system) | M | map row, then 24px SS |
| 363:1821 | Login (system) | M | map row, then 24px SS |
| 363:1813 | Home (system) | G | 24px SS vs home.svg |
| 363:1799 | Danger (system) | M | map row, then 24px SS |
| 363:1801 | Info Square (system) | M | map row, then 24px SS |
| 363:1815 | Danger Circle (system) | M | map row, then 24px SS |
| 363:1797 | Close Square (system) | M | map row, then 24px SS |
| 363:1887 | Shield (system) | G | 24px SS vs shield.svg |
| 516:169 | Shield profile (system) | M | map row, then 24px SS |
| 516:170 | Shield Done (system) | M | map row, then 24px SS |
| 363:1827 | Scan (system) | M | map row, then 24px SS |
| 363:1831 | Volume Off (system) | M | map row, then 24px SS |
| 363:1829 | Volume Down (system) | M | map row, then 24px SS |
| 363:1833 | Volume Up (system) | M | map row, then 24px SS |
| 363:1837 | Show (system) | M | map row, then 24px SS |
| 363:1805 | Hide (system) | M | map row, then 24px SS |
| 363:1787 | Activity (system) | M | map row, then 24px SS |
| 363:1789 | Add User (system) | M | map row, then 24px SS |
| 363:1825 | Profile (system) | M | map row, then 24px SS |
| 363:1843 | Translate (system) | G | 24px SS vs translate.svg |
| 363:1841 | History (system) | M | map row, then 24px SS |
| 363:1845 | Search (system) | M | map row, then 24px SS; also point 12 stroke |
| 363:1847 | Notification (system) | M | map row, then 24px SS |
| 363:1851 | Notification Mute (system) | M | map row, then 24px SS |
| 363:1853 | Notification Sleep (system) | M | map row, then 24px SS |
| 363:1849 | Notification Badge (system) | M | map row, then 24px SS |
| 363:1857 | Inbox (system) | G | 24px SS vs inbox.svg |
| 363:1861 | Forward-60 (system) | M | map row, then 24px SS |
| 363:1859 | Clock arrow-right (system) | M | map row, then 24px SS |
| 363:1863 | Calendar arrow-right (system) | M | map row, then 24px SS |
| 363:1855 | Letter (system) | M | map row, then 24px SS |
| 363:1865 | Email (system) | G | 24px SS vs email.svg |
| 363:1867 | Email open (system) | G | 24px SS vs email-open.svg |
| 363:1753 | Comments (system) | M | map row, then 24px SS |
| 363:1764 | Message Filter (system) | M | map row, then 24px SS |
| 363:1774 | Message Notification (system) | M | map row, then 24px SS |
| 363:1770 | Message Settings (system) | M | map row, then 24px SS |
| 363:1784 | Mima Review (system) | M | map row, then 24px SS |
| 363:1772 | Messages 2 (system) | M | map row, then 24px SS |
| 363:1778 | Message Notification Square (system) | M | map row, then 24px SS |
| 363:1780 | Messages (system) | M | map row, then 24px SS |
| 363:1756 | Send 2 (system) | M | map row, then 24px SS |
| 363:1760 | Send (system) | M | map row, then 24px SS |
| 363:1875 | Link 2 (system) | M | map row, then 24px SS |
| 363:1891 | Link (system) | G | 24px SS vs link.svg |
| 363:1899 | Unlink (system) | M | map row, then 24px SS |
| 363:1913 | Plus (system) | M | map row, then 24px SS |
| 513:112 | Minus (system) | M | map row, then 24px SS |
| 363:1877 | Close remove (system) | M | map row, then 24px SS |
| 363:1871 | Sidebar (system) | M | map row, then 24px SS |
| 363:1873 | Grid interface Header (system) | M | map row, then 24px SS |
| 363:1869 | Split (system) | M | map row, then 24px SS |
| 404:1989 | SidebarExpand (system) | M | map row, then 24px SS |
| 404:1988 | SidebarColapse (system) | M | map row, then 24px SS |
| 363:1879 | Sun Happy (system) | M | map row, then 24px SS |
| 363:1883 | Sun (system) | G | 24px SS vs sun.svg |
| 363:1881 | Moon Big (system) | M | map row, then 24px SS |
| 363:1885 | Moon (system) | G | 24px SS vs moon.svg |
| 363:1889 | Remove (system) | G | 24px SS vs remove.svg |
| 363:1901 | Keys (system) | M | map row, then 24px SS |
| 363:1893 | Key (system) | M | map row, then 24px SS |
| 363:1897 | Scan security (system) | M | map row, then 24px SS |
| 363:1909 | Plus Circle (system) | M | map row, then 24px SS |
| 363:1905 | Coins (system) | G | 24px SS vs coins.svg |
| 513:88 | Money Bag Dollar (system) | M | map row, then 24px SS |
| 363:1911 | More (system) | M | map row, then 24px SS |
| 513:118 | More Vertical (system) | M | map row, then 24px SS |
| 363:1915 | Copy (system) | M | map row, then 24px SS |
| 363:1723 | Camera (system) | G | 24px SS vs camera.svg |
| 363:1725 | Edit Square (system) | M | map row, then 24px SS |
| 363:1727 | Edit (system) | G | 24px SS vs edit.svg |
| 363:1729 | Delete (system) | M | map row, then 24px SS |
| 363:1731 | Image (system) | M | map row, then 24px SS |
| 363:1733 | HeartFilled (system) | M | map row, then 24px SS |
| 363:1735 | Heart (system) | G | 24px SS vs heart.svg |
| 363:1737 | Bookmark (system) | G | 24px SS vs bookmark.svg |
| 363:1739 | Bookmark Filled (system) | M | map row, then 24px SS |
| 363:1745 | Paper (system) | M | map row, then 24px SS |
| 363:1747 | Paper Download (system) | M | map row, then 24px SS |
| 363:1749 | Document (system) | M | map row, then 24px SS |
| 363:1741 | Calendar (system) | M | map row, then 24px SS |
| 363:1743 | Time Square (system) | M | map row, then 24px SS |
| 363:1762 | Share 2 (system) | M | map row, then 24px SS |
| 363:1758 | Share (system) | M | map row, then 24px SS |
| 363:1776 | Megaphone (system) | G | 24px SS vs megaphone.svg |
| 363:1751 | Checkmark (system) | M | map row, then 24px SS |
| 531:962 | Checkmarks (system) | M | map row, then 24px SS |
| 513:109 | Check circle (system) | G | 24px SS vs check-circle.svg |
| 391:1733 | Loader (system) | M | map row, then 24px SS; also Spinner.vue row 308:1626 |
| 577:4137 | Loader Fast (system) | M | map row, then 24px SS |
| 391:1747 | Loader-fade (system) | G | 24px SS vs loader-fade.svg |
| 363:1782 | Pin (system) | G | 24px SS vs pin.svg |
| 506:2382 | Headphone (system) | G | 24px SS vs headphone.svg |
| 506:2359 | Terminal Box (system) | G | 24px SS vs terminal-box.svg |
| 506:2381 | Terminal (system) | G | 24px SS vs terminal.svg |
| 506:2370 | Quote Block Open (system) | M | map row, then 24px SS |
| 506:2366 | Quote Block Close (system) | M | map row, then 24px SS |
| 506:2378 | Creative Quote Open (system) | M | map row, then 24px SS |
| 506:2376 | Creative Quote Close (system) | M | map row, then 24px SS |
| 506:2372 | Timer clock (system) | M | map row, then 24px SS |
| 506:2377 | Gift Card (system) | G | 24px SS vs gift-card.svg |
| 506:2373 | Gift (system) | M | map row, then 24px SS |
| 506:2369 | Songs Library (system) | M | map row, then 24px SS |
| 506:2375 | Songs Library Note (system) | M | map row, then 24px SS |
| 506:2368 | Speaker (system) | G | 24px SS vs speaker.svg |
| 506:2365 | Speaker megaphone 4 (system) | M | map row, then 24px SS |
| 506:2363 | Speaker megaphone 5 (system) | M | map row, then 24px SS |
| 506:2362 | Speaker megaphone 2 (system) | M | map row, then 24px SS |
| 506:2361 | Game Controller Dual (system) | M | map row, then 24px SS |
| 506:2360 | Game (system) | M | map row, then 24px SS |
| 506:2371 | Layers (system) | G | 24px SS vs layers.svg |
| 506:2367 | Chart (system) | M | map row, then 24px SS |
| 506:2364 | users group (system) | M | map row, then 24px SS |
| 506:2380 | 3 users (system) | M | map row, then 24px SS |
| 506:2379 | Source (system) | M | map row, then 24px SS |
| 506:2374 | monitor display stand (system) | M | map row, then 24px SS |
| 506:2358 | Heart rate (system) | M | map row, then 24px SS |
| 511:2433 | Bot flow (system) | M | map row, then 24px SS |
| 511:2432 | Flow chart (system) | M | map row, then 24px SS |
| 511:2442 | List Box (system) | M | map row, then 24px SS |
| 513:80 | Clips (system) | M | map row, then 24px SS |
| 513:99 | Play (system) | G | 24px SS vs play.svg |
| 513:98 | Face (system) | M | map row, then 24px SS |
| 516:168 | Delivery Box 1 (system) | M | map row, then 24px SS |
| 516:171 | Connecting Cable (system) | M | map row, then 24px SS |
| 516:172 | Category Square (system) | M | map row, then 24px SS |
| 516:167 | Setting (system) | M | map row, then 24px SS |
| 532:974 | Network world (system) | M | map row, then 24px SS |
| 534:991 | Circle message question (system) | M | map row, then 24px SS |
| 534:990 | Vote2 (system) | M | map row, then 24px SS |
| 534:1023 | Cup (system) | M | map row, then 24px SS |
| 363:1918 | Arrow - Down (arrows) | G | 24px SS vs arrow-down.svg |
| 363:1920 | Chevron - Down (arrows) | G | 24px SS vs chevron-down.svg |
| 363:1922 | Chevron - Left (arrows) | G | 24px SS vs chevron-left.svg |
| 363:1924 | Arrow - Left Circle (arrows) | M | map row, then 24px SS |
| 363:1926 | Arrow - Right (arrows) | G | 24px SS vs arrow-right.svg |
| 363:1928 | Chevron - Right (arrows) | G | 24px SS vs chevron-right.svg |
| 363:1930 | Arrow - Up (arrows) | G | 24px SS vs arrow-up.svg |
| 363:1932 | Chevron - Up (arrows) | G | 24px SS vs chevron-up.svg |
| 363:1934 | Swap (arrows) | M | map row, then 24px SS |
| 363:1936 | Reload left (arrows) | M | map row, then 24px SS |
| 363:1938 | Reload right (arrows) | M | map row, then 24px SS |
| 363:1940 | Refresh (arrows) | M | map row, then 24px SS |
| 363:1942 | Refresh left (arrows) | M | map row, then 24px SS |
| 534:1016 | Arrow Jump Left (arrows) | M | map row, then 24px SS |
| 534:1015 | Arrow Jump Right (arrows) | M | map row, then 24px SS |
| 363:1944 | Update left (arrows) | M | map row, then 24px SS |
| 363:1946 | Update left big (arrows) | M | map row, then 24px SS |
| 363:1948 | Arrows bent arrow left up (arrows) | M | map row, then 24px SS |
| 363:1950 | Expand (arrows) | M | map row, then 24px SS |
| 363:1952 | Colapse (arrows) | M | map row, then 24px SS |
| 363:1954 | Download (arrows) | G | 24px SS vs download.svg |
| 363:1957 | badoo (socials) | S | map row or not-used decision |
| 363:1959 | Behance (socials) | S | map row or not-used decision |
| 363:1961 | Discord (socials) | S | map row or not-used decision; call sites not checked |
| 363:1963 | digg (socials) | S | map row or not-used decision |
| 363:1965 | Dribbble (socials) | S | map row or not-used decision |
| 363:1967 | ello circle (socials) | S | map row or not-used decision |
| 363:1969 | Facebook (socials) | S | map row or not-used decision |
| 363:1971 | facebook old (socials) | S | map row or not-used decision |
| 363:1973 | Figma (socials) | S | map row or not-used decision |
| 363:1975 | Flickr Circle (socials) | S | map row or not-used decision |
| 363:1977 | Github (socials) | S | map row or not-used decision |
| 363:1979 | Github Circle (socials) | S | map row or not-used decision |
| 363:1981 | Google podcast (socials) | S | map row or not-used decision |
| 363:1983 | grooveshark Circle (socials) | S | map row or not-used decision |
| 363:1985 | hangout (socials) | S | map row or not-used decision |
| 363:1987 | hipchat (socials) | S | map row or not-used decision |
| 363:1989 | imo (socials) | S | map row or not-used decision |
| 363:1991 | Instagram (socials) | S | map row or not-used decision |
| 363:1993 | line (socials) | S | map row or not-used decision |
| 363:1995 | Medium (socials) | S | map row or not-used decision |
| 363:1997 | Meta Messenger (socials) | S | map row or not-used decision |
| 363:1999 | mymind (socials) | S | map row or not-used decision |
| 363:2001 | Nintendo (socials) | S | map row or not-used decision |
| 363:2003 | Onlyfans (socials) | S | map row or not-used decision |
| 363:2005 | Patreon (socials) | S | map row or not-used decision |
| 363:2007 | Periscope (socials) | S | map row or not-used decision |
| 363:2009 | Pinterest (socials) | S | map row or not-used decision |
| 363:2011 | Pocket (socials) | S | map row or not-used decision |
| 363:2013 | quora (socials) | S | map row or not-used decision |
| 363:2015 | slack-2 (socials) | S | map row or not-used decision |
| 363:2017 | Soundcloud (socials) | S | map row or not-used decision |
| 363:2019 | Spotify (socials) | S | map row or not-used decision; call sites not checked |
| 363:2021 | swarm (socials) | S | map row or not-used decision |
| 363:2023 | tidal (socials) | S | map row or not-used decision |
| 363:2025 | Twitch (socials) | S | compare with PlatformLogo.vue twitch (simple-icons) at 24px |
| 363:2027 | upwork (socials) | S | map row or not-used decision |
| 363:2029 | vimeo (socials) | S | map row or not-used decision |
| 363:2031 | wattpad (socials) | S | map row or not-used decision |
| 363:2033 | wechat (socials) | S | map row or not-used decision |
| 363:2035 | Whatsapp (socials) | S | map row or not-used decision |
| 363:2037 | Xbox (socials) | S | map row or not-used decision |
| 363:2039 | Xiaomi Square (socials) | S | map row or not-used decision |
| 363:2041 | Yahoo (socials) | S | map row or not-used decision |
| 363:2043 | yelp (socials) | S | map row or not-used decision |
| 363:2045 | Youtube (socials) | S | compare with PlatformLogo.vue youtube at 24px |
| 363:2047 | Meta (socials) | S | map row or not-used decision |
| 363:2049 | Threads (socials) | S | map row or not-used decision |
| 391:1780 | Kick (socials) | S | compare with PlatformLogo.vue kick at 24px |
| 363:2051 | Tiktok (socials) | S | map row or not-used decision |
| 363:2053 | Twitter (socials) | S | map row or not-used decision |
| 363:2055 | Tumblr (socials) | S | map row or not-used decision |
| 363:2057 | X.com (socials) | S | compare with PlatformLogo.vue x at 24px |
| 363:2059 | Linkedin (socials) | S | map row or not-used decision |
| 363:2061 | Mastodon (socials) | S | map row or not-used decision |
| 363:2063 | Reddit (socials) | S | map row or not-used decision |
| 363:2065 | Snapchat (socials) | S | map row or not-used decision |
| 363:2067 | Vk (socials) | S | map row or not-used decision |
| 363:2069 | Bluesky (socials) | S | map row or not-used decision |

Not checked anywhere in this section: the light theme (the kit is dark only) and the real call sites of the components.

---

### Screens

N of M: 90 of 90 route records, one row each. Lane C starts after lane B lands. Rows that share a view file (26-28 and 30) are one screen checked in each frame.

Codes used in the table:

- PRIM = apply the shared primitives from lane B: side insets (the same space on both sides of an icon and its label), icon spacing, tag placement (icon placed inside the tag), dividers and their placement, search icon stroke, scrollbar gutter reserved.
- CHECK = GATE, then SHOT (1280px and 360px; one primary action per group, concentric radius, scarce accent).
- First chunk (points 3, 4, 5, 6, 14): rows 37 (home), the sidebar frame, and the page-level help text. These land as a rendered proposal first (see "Decisions for Stoney").

| # | Route | View file (under `dashboard/src/views/`) | What to apply | Acceptance check |
| --- | --- | --- | --- | --- |
| 1 | admin/tenants | dashboard/admin/AdminTenantsView.vue | PRIM | CHECK |
| 2 | admin/overview | dashboard/admin/AdminOverviewView.vue | PRIM | CHECK |
| 3 | admin/eventsub-health | dashboard/admin/AdminEventSubHealthView.vue | PRIM | CHECK |
| 4 | admin/channels/:channelId/:tab? | dashboard/admin/AdminChannelConsoleView.vue | PRIM | CHECK |
| 5 | admin/webhook-deliveries | dashboard/admin/AdminWebhookDeliveriesView.vue | PRIM | CHECK |
| 6 | admin/spam-defaults | dashboard/admin/AdminSpamDefaultsView.vue | PRIM | CHECK |
| 7 | admin/providers | dashboard/admin/AdminProvidersView.vue | PRIM | CHECK |
| 8 | admin/feature-flags | dashboard/admin/AdminFeatureFlagsView.vue | PRIM | CHECK |
| 9 | admin/scheduled-jobs | dashboard/admin/AdminScheduledJobsView.vue | PRIM | CHECK |
| 10 | admin/support | dashboard/admin/AdminSupportView.vue | PRIM | CHECK |
| 11 | admin/data-requests | dashboard/admin/AdminDataRequestsView.vue | PRIM | CHECK |
| 12 | admin/event-replay | dashboard/admin/AdminEventReplayView.vue | PRIM | CHECK |
| 13 | admin/trust-safety | dashboard/admin/AdminTrustSafetyView.vue | PRIM | CHECK |
| 14 | admin/tenant-usage | dashboard/admin/AdminTenantUsageView.vue | PRIM | CHECK |
| 15 | admin/error-budget | dashboard/admin/AdminErrorBudgetView.vue | PRIM | CHECK |
| 16 | admin/content | dashboard/admin/AdminContentView.vue | PRIM | CHECK |
| 17 | admin/billing | dashboard/admin/AdminBillingView.vue | PRIM | CHECK |
| 18 | admin/audit-log | dashboard/admin/AdminAuditView.vue | PRIM | CHECK |
| 19 | admin/platform-bot | dashboard/admin/AdminPlatformBotView.vue | PRIM | CHECK |
| 20 | admin/access | dashboard/admin/AdminAccessView.vue | PRIM | CHECK |
| 21 | admin/system | dashboard/admin/AdminSystemView.vue | PRIM | CHECK |
| 22 | admin/platform-defaults | dashboard/admin/AdminPlatformDefaultsView.vue | PRIM | CHECK |
| 23 | analytics | dashboard/analytics/AnalyticsView.vue | PRIM | CHECK |
| 24 | catalog | dashboard/catalog/CatalogView.vue | PRIM | CHECK |
| 25 | channel-points | dashboard/channel-points/ChannelPointsView.vue | PRIM | CHECK |
| 26 | chat | dashboard/chat/ChatView.vue | PRIM; chat action tray keeps 36px buttons with 20px icons | CHECK |
| 27 | viewer-chat | dashboard/chat/ChatView.vue | same view as 26 | CHECK |
| 28 | :channel/chat | dashboard/chat/ChatView.vue | same view as 26 | CHECK |
| 29 | :channel/twitch | dashboard/chat/ExternalChatView.vue | PRIM | CHECK |
| 30 | chat (popout) | dashboard/chat/ChatView.vue | same view as 26 | CHECK |
| 31 | commands | dashboard/commands/CommandsView.vue | PRIM | CHECK |
| 32 | settings/discord | dashboard/discord/DiscordView.vue | PRIM | CHECK |
| 33 | economy | dashboard/economy/EconomyView.vue | PRIM | CHECK |
| 34 | event-responses | dashboard/event-responses/EventResponsesView.vue | PRIM | CHECK |
| 35 | events | dashboard/events/EventsView.vue | PRIM | CHECK |
| 36 | giveaways | dashboard/giveaways/GiveawaysView.vue | PRIM | CHECK |
| 37 | home (dashboard) | dashboard/home/HomeView.vue | PRIM; home layout proposal (point 14) | CHECK |
| 38 | media-share | dashboard/media-share/MediaShareView.vue | PRIM | CHECK |
| 39 | music | dashboard/music/MusicView.vue | PRIM | CHECK |
| 40 | obs | dashboard/obs/ObsView.vue | PRIM | CHECK |
| 41 | overlays | dashboard/overlays/OverlaysView.vue | PRIM | CHECK |
| 42 | people | dashboard/people/PeopleView.vue | PRIM; search stroke (point 12) | CHECK |
| 43 | pick-lists | dashboard/picklists/PickListsView.vue | PRIM | CHECK |
| 44 | pipelines | dashboard/pipelines/PipelinesView.vue | PRIM | CHECK |
| 45 | pipelines/:id | dashboard/pipelines/WorkbenchView.vue | PRIM | CHECK |
| 46 | polls | dashboard/polls/PollsView.vue | PRIM | CHECK |
| 47 | quotes | dashboard/quotes/QuotesView.vue | PRIM | CHECK |
| 48 | scripts | dashboard/scripts/ScriptsView.vue | PRIM | CHECK |
| 49 | settings/api-devices | dashboard/settings/api-devices/ApiDevicesView.vue | PRIM | CHECK |
| 50 | settings/automod | dashboard/settings/automod/AutomodView.vue | PRIM | CHECK |
| 51 | settings/banned | dashboard/settings/banned/BannedView.vue | PRIM | CHECK |
| 52 | settings/billing | dashboard/settings/billing/BillingView.vue | PRIM | CHECK |
| 53 | settings/blocked-terms | dashboard/settings/blocked-terms/BlockedTermsView.vue | PRIM | CHECK |
| 54 | settings/channel-management | dashboard/settings/channel-management/ChannelManagementView.vue | PRIM | CHECK |
| 55 | settings/chat-filters | dashboard/settings/chat-filters/ChatFiltersView.vue | PRIM | CHECK |
| 56 | settings/custom-event-feeds | dashboard/settings/custom-event-feeds/CustomEventFeedsView.vue | PRIM | CHECK |
| 57 | settings/escalation | dashboard/settings/escalation/EscalationView.vue | PRIM | CHECK |
| 58 | settings/event-journal | dashboard/settings/event-journal/EventJournalView.vue | PRIM | CHECK |
| 59 | settings/features | dashboard/settings/features/FeaturesView.vue | PRIM | CHECK |
| 60 | settings/federation | dashboard/settings/federation/FederationView.vue | PRIM | CHECK |
| 61 | settings/integrations | dashboard/settings/integrations/IntegrationsView.vue | PRIM | CHECK |
| 62 | settings/permissions | dashboard/settings/permissions/PermissionsView.vue | PRIM | CHECK |
| 63 | settings/reports | dashboard/settings/reports/ReportsView.vue | PRIM | CHECK |
| 64 | settings/resource-limits | dashboard/settings/resource-limits/ResourceLimitsView.vue | PRIM | CHECK |
| 65 | settings | dashboard/settings/SettingsView.vue (view prop readability; ReadabilityView.vue) | PRIM | CHECK |
| 66 | settings/bot-basics | dashboard/settings/SettingsView.vue (view prop basics; BasicsView.vue) | PRIM | CHECK |
| 67 | settings/bot-personality | dashboard/settings/SettingsView.vue (view prop personality; PersonalityView.vue) | PRIM | CHECK |
| 68 | settings/engagement-triggers | dashboard/settings/SettingsView.vue (view prop engagement; EngagementView.vue) | PRIM | CHECK |
| 69 | settings/supporter-sources | dashboard/supporters/SupporterSourcesView.vue | PRIM | CHECK |
| 70 | settings/shoutouts | dashboard/settings/shoutouts/ShoutoutsView.vue | PRIM | CHECK |
| 71 | settings/spam-defense | dashboard/settings/spam-defense/SpamDefenseView.vue | PRIM | CHECK |
| 72 | settings/trust-policy | dashboard/settings/trust-policy/TrustPolicyView.vue | PRIM | CHECK |
| 73 | settings/webhooks | dashboard/settings/webhooks/WebhooksView.vue | PRIM | CHECK |
| 74 | settings/white-label-bot | dashboard/settings/white-label-bot/WhiteLabelBotView.vue | PRIM | CHECK |
| 75 | settings/your-data | dashboard/settings/your-data/YourDataView.vue | PRIM | CHECK |
| 76 | sounds | dashboard/sounds/SoundsView.vue | PRIM | CHECK |
| 77 | stream | dashboard/stream/StreamView.vue | PRIM | CHECK |
| 78 | supporters | dashboard/supporters/SupportersView.vue | PRIM | CHECK |
| 79 | triggers-timers | dashboard/timers/TimersView.vue | PRIM | CHECK |
| 80 | tts | dashboard/tts/TtsView.vue | PRIM | CHECK |
| 81 | voice-triggers | dashboard/voice-triggers/VoiceTriggersView.vue | PRIM | CHECK |
| 82 | vtube-studio | dashboard/vts/VtsView.vue | PRIM | CHECK |
| 83 | home (site) | site/home/HomeView.vue | PRIM | CHECK |
| 84 | invite/:code | site/invite/InvitePage.vue | PRIM | CHECK |
| 85 | login | site/login/LoginGate.vue | PRIM | CHECK |
| 86 | not-found | site/not-found/NotFoundView.vue | PRIM | CHECK |
| 87 | setup | site/setup/SetupView.vue | PRIM | CHECK |
| 88 | :channel/me | viewer/account/AccountView.vue | PRIM | CHECK |
| 89 | viewer-channels | viewer/channels/MyChannelsView.vue | PRIM | CHECK |
| 90 | :channel | viewer/me/MeView.vue | PRIM | CHECK |

Notes on the view paths: rows 1-90 come from the `component` field of `route-ledger.json` and the folder of each `route.ts`. Rows 65-68 resolve to `SettingsView.vue` by `props: { view: ... }` in `views/dashboard/settings/route.ts`; the per-view files `ReadabilityView.vue`, `BasicsView.vue`, `PersonalityView.vue` and `EngagementView.vue` sit beside it. The folder of row 69 is `dashboard/supporters` (its route lives there), not read for imports.

---

### aaoa points

N of M: 15 of 15 points and 4 of 4 brand notes, one row each. Stream times are from the VOD of 2026-11-04. A quote is a lead from a Whisper transcript; the surrounding lines were not re-read for this plan. A row stays until its acceptance check passes.

| # | Stream time | His words (quote) | Lane | Acceptance check |
| --- | --- | --- | --- | --- |
| 1 | 34:42 | Wrong first-time chatter: the bot said a viewer came in "for the first time ever". Arc's reading: Twitch sends no first-message flag, so the wording should be "first time the bot sees you". Remaining: the dashboard labels are fixed; no server default says this, so find the source of the line the bot spoke (not checked: channel custom text), and 8 server comments. | D | The source of the spoken line is named and fixed, or named as channel data for Stoney; GATE |
| 2 | 1:47:54 | "I still just have the view ... on nums bot which is wild." Fact, read from the box on 2026-11-08 by the manager: user aaoa_ has one membership, Moderator on channel mrbenburns (source TwitchBadge), and no ChannelModerators or IamRoleAssignments rows, so he holds no role on Stoney's channel. Granting one is Stoney's call (see "Decisions for Stoney"). | E | Read-only query repeated after any grant, showing the role row; no grant is made by this plan |
| 3 | 1:59:31, 2:10:31 | "the amount of function is overwhelming"; fixing it is more work than if "built with a system". Arc's reading: a smaller first view and common patterns, not removing functions (CLAUDE.md: never drop features). | C | Proposal screenshot approved by Stoney, then SHOT of the built result; no function removed (route and nav-entry counts unchanged unless Stoney decides) |
| 4 | 2:12:44 | UI explanation text "is like too much". No time to understand every page. | C | Per-page help text word count before and after, listed in the handoff; SHOT; GATE |
| 5 | 2:15:21 | "overwhelming for most people", "so much shit on the side" (the sidebar). | C | Sidebar proposal screenshot approved by Stoney; then SHOT at 1280px and 360px of the built sidebar; nav tests pass |
| 6 | 2:22:09, 2:38:09 | "we need to componentize content"; all screens need common patterns. | B, C | One shared component or helper per repeated pattern, with a guard test that blocks the hand-written form (pattern: `dashboard/src/__tests__/structure.spec.ts` ownFormatter); GATE |
| 7 | 2:30:59 | Pages assume a streamer-bot mindset (redemptions, triggers). Arc's reading: goal-first entry points. | D | Entry-point list per goal shown as a rendered proposal; SHOT of the built entry points |
| 8 | 2:35:30 | Pipeline docs: "way too much text". Belongs to the `nomnomzbot-docs` repo. Listed only; no work in this repo. | docs repo (owner: not assigned here) | Not checked here; the docs repo owns the check |
| 9 | 1:57:39 | No personality: "a ton of clodism design", "un-fun things". Proposal for Stoney (see "Brand notes" and "Decisions for Stoney"); nothing changes until Stoney picks. | F (proposal) | Concepts delivered as images, each checked at 32px; no code change |
| 10 | 2:19:09 | AI UI work distrusted: self-rating to 10/10 did not fix it. | all | A screen is done only by the acceptance script (GATE) and a rendered screenshot (SHOT), never by a self-rating; no handoff may carry a score |
| 11 | 2:43:38, 2:47:29 | Spacing: uneven space around icons; "the same amount of space on both sides". Dividers and placements. Remaining: the data-icon padding rules in Button and Badge match no markup, so removing them changes nothing; measure the rendered buttons per screen to find the real uneven insets. Dividers: 2 of 33 view sites removed, 31 kept with a reason; components/layout not audited. | B, then C | CSS check that left and right inset around an icon are equal in the shared component; SHOT per screen; dividers placed as the kit shows |
| 12 | 2:50:38, 2:56:19 | "that tag feels off, the icon is not placed properly". Remaining: the tag; the search field on Quotes has no icon, so it is not the shared SearchField (check every search input). Also at stream 2:56, aaoa: "the fact that the p is cropped makes no sense" (a clipped descender in a field). | B | Tag SS vs kit; search icon stroke equals the pack stroke (CSS); a rendered field with a descender (a "p", "g", "y") shows no clipping at 1280px and 360px |
| 13 | 2:52:09 | Scrollbar sits over the content gutter. aaoa himself called the options debatable ("Debatable removing the scroll bars"). The build keeps the native-style scrollbar and reserves its gutter, so content never sits under it. Remaining: PageBody is done; the pages that scroll without PageBody (Home and Commands render none) are not. | B | CSS `scrollbar-gutter: stable` (or the equal reserved width) on scroll containers; SHOT shows no overlap |
| 14 | 2:53:11, 2:55:42 | Home page "way too much". He likes Happening now, quick actions and resume queues; he questions the connections block. | C | Home proposal screenshot approved by Stoney; then SHOT of the built home; the three liked blocks kept |
| 15 | 2:48:49 | "I'm not touching the code because you've been working on it too much." Settled: we do the work. | all | This plan exists and its rows are worked top to bottom; no further decision needed |
| N1 | brand note | Simple four-letter NOMS mark, readable at favicon size. The pulse detail stays. | F (proposal) | Concepts checked at 32px; no change in code |
| N2 | brand note | Fun versions can become alternative app icons. | F (proposal) | Same concepts offered as app-icon variants, checked at 32px |
| N3 | brand note | Mascot small only: tabs, app icon, empty states. No mascot alert faces. | F (proposal) | Mascot concepts checked at 32px; none used in alerts |
| N4 | brand note | Figma exports are poor (dotted edges do not render): rebuild from the design, do not paste exported code. | A, B | No exported Figma code in any diff; each control rebuilt from design values |

Brand proposals for Stoney (distinct concepts, each to be checked at 32px; nothing is changed in the repo):

- Wordmark: four heavy letters N O M S in one row, the pulse line running through the middle as the crossbar of the letters.
- Tile: the four letters in a 2 by 2 grid of rounded tiles, the pulse as a single bright tile.
- Bite: a round shape with a bite cut out, the pulse drawn along the edge of the bite, with no letters at favicon size.

Mascot concepts (small only, 32px check):

- Noodle: a single curled noodle with two dots for eyes.
- Pulse creature: the pulse line folded into a small body with a face.
- Bowl: a round bowl with a steam curl; the face appears only at sizes above 32px.

---

### Decisions for Stoney

1. Sidebar and home layout (points 3, 4, 5, 14). The changes are built as a rendered proposal (screenshots at 1280px and 360px) and shown to Stoney before they land. Until then the sidebar groups in `navigation.ts` stay as they are.
2. Role for aaoa_ (point 2). The box shows no role for aaoa_ on Stoney's channel. Granting one is Stoney's call. This plan makes no grant.
3. Brand concepts (points 9, N1 to N3). Pick, change or drop the wordmark, tile, bite and mascot concepts above. Nothing changes in the repo before that.
4. Light theme. The kit is dark only. Not checked whether the dashboard light theme should follow the kit; Stoney decides if the kit gets a light variant.

---

### Order of work

1. Lane E reads the role (point 2). Lane A writes the icon map file and reads the 11 not-checked controls. Lane B starts the shared primitives. All three in parallel.
2. Lane B lands: button (tracking, icon chips, loading state), spinner, input tokens, segmented control, tooltip tail, 1.5px and 2px borders, icon and tag spacing, divider, search stroke, scrollbar gutter.
3. Lane D lands the wording (point 1) and goal-first entry points (point 7) in parallel with step 2.
4. Lane C works sidebar and home proposals first, then the Screens table in chunks, each chunk gated by GATE and SHOT.
5. A finished row is deleted from this file in the same commit that finishes it.

## overlay-and-drop-fix-plan

Date: 2026-11-27. Status: **partly built (2026-11-28), not deployed.** Local gates passed. Open: overlays other than Chat Box, the lasting off-stream warning, the "OBS could not be moved" notice, the drop render check, real OBS tests, and the live database rollout (needs Stoney's yes on the Chat Box look). Nothing on the live box changed.

### Stoney's answers (verbatim)

> "the permanent scoring stays, but the overlay blocks the stream so it's annoying. and yes. i am taking this plan with me to another session with usage"

- The permanent scores stay. Only the board on the stream goes, because it blocks the stream.
- "Yes" is read as approval of the plan and of the three position points. The questions were asked together.
- The limits in "What approval allows" still apply.

### For the session that builds this

**Rules**

- Never change widget ids. Never change custom widgets. This includes Kitte's "Timer", moehdev's "Chat", BSOD, Feather Alert, Leaderboard, Logo badge, Spotify NowPlaying, Twitch Chat Overlay and the custom Raid Recap.
- Live data is read only until Stoney approves the Chat Box look.
- Send test events only while the channel is offline.
- Do not post chat as Stoney without a yes.
- Deploy only when Stoney asks.
- The old rule "Drop Game uses our own art" was set aside by Stoney with a VETO.

**State at hand-off**

- Branch `master` at `4106500a5`. CI is green.
- The box runs `470a449f6`. Two later fixes are not deployed: the image error status and the widget upgrade retry.
- This plan file is **not committed**.

**Where the code is** (paths under `server/src/`)

| Subject | File |
|---|---|
| Design size added to settings | `NomNomzBot.Infrastructure/Widgets/WidgetService.cs`, `EffectiveSettingsAsync` |
| Design size growth | `NomNomzBot.Infrastructure/Content/Widgets/FirstPartyWidgetObsSizing.cs` |
| Whole-page shrink | `NomNomzBot.Api/Controllers/OverlaySdkController.cs`, `applyFit` |
| Shared theme and page shell | `NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-theme.css`, `NomNomzBot.Api/Controllers/OverlayHostController.cs` |
| OBS resize on a settings change | `NomNomzBot.Infrastructure/Obs/ObsWidgetSourceResizer.cs` |
| OBS add, place and on-stream check | `NomNomzBot.Infrastructure/Obs/ObsOverlayInstallService.cs`, `ObsControlService.cs` |
| Game start and wait time | `NomNomzBot.Infrastructure/Games/LiveGameEngine.cs`, `LiveGameOverlayResolver.cs`, `NomNomzBot.Application/Games/ILiveGame.cs` |
| Late-page replay | `NomNomzBot.Infrastructure/Games/LiveGameSeedProvider.cs` |
| Drop widget and its settings | `NomNomzBot.Infrastructure/Content/Widgets/Assets/drop_game.vue`, `FirstPartyWidgetCatalogue.cs` |
| Drop spec | `.claude/docs/design/spec/economy-engagement.md` (section drop-game) |
| Planned drop slices | `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`, `S-DROP-*` |

Update the drop spec and the slices to match Part C before building it.

**Live ids**

- Kitte's channel: `019f292e-7327-741f-85e1-44ff086a42e8`. Stoney's channel: `019f146e-8303-71ef-b698-18d1098d7d7e`.
- Kitte's Chat Box widget: `019f815a-5a71-763e-a10f-e66386fd237d`. Kitte's Drop Game widget: `01a21e5f-6f10-7bae-92a5-e826c26981e2`.
- An earlier backup table is `_bak_widgets_20261119`. Take a new backup.

**Original game sources:** SeedlingDrop is at github.com/CodingGarden/SeedlingDrop (`client/app.js` is the game). Also see CodingGarden/ChristmasDrop, which has not been read. PixelPlush is at https://www.pixelplush.dev/twitch.html?type=parachute with the code file `parachute.min.js`.

### The request (Stoney, verbatim)

> "plan this out, all of them are illegible on stream, they don't anchor correctly so they move around when resizing or changing other settings. the theming is terrible and they just don't work. kitte had to update her version which worked perfectly because it was also affected by the root css... give me a plan to fix all of them directly in the database"

> "i just typed !drop in her chat and it's not showing, i want a plan, not a chat message"

### Part A: `!drop` in Kitte's chat

#### What happened

Times are UTC. Stoney typed all three messages in Kitte's chat.

| Time | Event |
|---|---|
| 19:34:22 | First `!drop`. The server **started** a 90 s round. |
| 19:34:39 | The Drop Game overlay page loaded for the first time. This was 17 s late. |
| 19:34:46 | Second `!drop`. The round was still running. This player was already in it. |
| 19:35:52 | The round ended. |
| 19:36:20 | Third `!drop`. **No new round.** |

- The third `!drop` came 28 s after the end. The default wait is 30 s. It was 2 s too early. The bot said nothing.
- The log window from 3 hours before the check shows one load of this overlay page: the one at 19:34:39.
- One overlay connection closed at 19:40:25 after 345 s. Its start time matches that page load. The match is by time only.

#### Causes

1. **Proven in the code:** a round starts even when no overlay page is open. The server only checks that the widget is installed and on, that the game is on, and the 30 s wait. The code comment says the overlay must be shown. The code does not check that.
2. **Proven in the code and times:** a refused `!drop` gives no answer.
3. **The reason nothing showed (Stoney, verbatim):** "kitte did not commit the studio mode transition after loading the source... this is a shortcomming of the bot"
   So the source was loaded in OBS Studio Mode, but it never went to the stream. The page can load and connect while the viewers see nothing.

#### What the bot misses

From reading the code:

- The bot can already read whether Studio Mode is on. It can already run the transition.
- It can already ask OBS whether a source is on stream (`GetSourceActive`).
- Adding or placing an overlay does not check any of this. It reports success even when viewers cannot see the overlay.
- The live game does not check it either.

#### Steps

1. Test in a real OBS with Studio Mode on: add a source, do not run the transition, and record what OBS answers. Do this once with "duplicate scene" on and once with it off. Not tested yet.
2. After adding or placing an overlay, the bot checks that it is on stream. If it is not, the dashboard says: "Added, but not on stream yet. Run the Studio Mode transition." It has one button: **Send to stream**.
3. The bot never runs the transition by itself. A transition also sends every other change in the preview to the stream.
4. The dashboard shows the same warning on the overlay and on the OBS page for as long as the source is not on stream. A source in a scene that is not live right now is normal, so the text must say which case it is.
5. A game starts only when its overlay is connected and, if the OBS bridge is connected, on stream. Without the bridge, a connected overlay is enough. If the game cannot start, the bot warns the streamer. A dashboard preview does not count.
6. When `!drop` is too early, the bot answers once per wait: "Next drop in 2 s."
7. Each step gets a failing test first.
8. Prove it on the real stream: skip the transition and see the warning. Press **Send to stream**, type `!drop`, and see the parachute.

All of this is bot code. A database change cannot do it. It needs a deploy.

**For Kitte right now:** run the Studio Mode transition. Then type `!drop` again.

### Part B: all overlays

#### Cause

This comes from reading the code. Nobody has rendered it yet.

- The server gives each built-in overlay a design size.
- The page then shrinks the **whole** overlay to fit the OBS source.
- More messages, a bigger font or bigger margins make the design size grow. So the overlay shrinks and moves.

Kitte's Chat Box, if the OBS source is 660 x 796 (the real size is not known):

| Messages | Zoom | Text size |
|---|---|---|
| 5 | 0.90 | 23.4 px |
| 8 (Kitte's setting) | 0.58 | 15.2 px |
| 12 | 0.40 | 10.3 px |

Kitte's older version probably broke from this same shared shrink. The shrink also hits old versions. This was not replayed.

Chat Box also has two theme settings that fight each other. Some text has a fixed 12 px size.

#### Position and size

Stoney, verbatim:

> "what i want from widgets is to obey their current position and use the anchor + canvas bounding box to get to the new size if it changes"

**Today:** when settings change the size, the bot sends OBS only a new width and height. It never reads where the source sits. So OBS grows it from its own alignment point, not from the widget's anchor. This is read in the code, not tested in OBS.

**New behavior, for each scene that holds the source:**

1. Read the current position, scale, crop and alignment from OBS. Read the canvas size.
2. Find the anchor point of the box as it is on screen now. For `bottom-left`, that is its bottom-left corner.
3. Keep that point exactly where it is. This includes a position that was set by hand.
4. Grow or shrink from that point. Keep the scale that was set by hand.
5. The canvas is the limit. The box never grows past a canvas edge.
6. If the wanted size does not fit, use the room there is. The text does not shrink. Lists show fewer lines.
7. Inside the page, the content sticks to the same anchor.

**Example:** Chat Box has the anchor `bottom-left`. More messages are set. The bottom-left corner stays still. The box grows up. It stops at the top of the canvas.

**Confirmed:**

- The margin setting counts only for the first placement. After that, the OBS position wins.
- A box that already crosses a canvas edge is not moved. It only does not grow further that way.
- Without the OBS bridge, the bot cannot read the position. Then only point 7 works, and the dashboard says so.

**Not checked:** rotated sources, grouped sources and OBS bounding box modes.

This is bot code. It needs a deploy. A database change cannot move or measure an OBS source.

**Tests:** each anchor, a hand-set position, a hand-set scale, a crop, and growth past each canvas edge. Each test fails first. Then prove it in a real OBS.

#### Rules every fixed overlay must pass

1. The anchor point stays still, as described above.
2. More messages never shrinks text. Extra lines drop off.
3. At 1080p, chat text and names are 24 px or more. No text is under 18 px.
4. Panels are nearly solid. Text contrast is 4.5:1 or more.
5. There is one theme setting. Chosen colors change panel, text and accent in a clear way.
6. Saved settings keep working.

#### How to fix it in the database

Each fixed overlay gets a new widget version that carries its own style and turns the shared shrink off. The server code must compile it. Plain SQL cannot. So: compile once per overlay type, then copy the result to every install.

| Step | Work | Done when |
|---|---|---|
| 1 | Reproduce Chat Box locally with 5, 8 and 12 messages and several source sizes. | Screenshots and measured text sizes exist. |
| 2 | Design Chat Box over the stream screenshot. Use Kitte's 10-09 version as the reference. | **Stoney approves the look.** |
| 3 | Build "Position and size". Test that messages, font and source size never move the anchor point. | The test fails before the fix and passes after it. |
| 4 | Back up the widget and version tables. | The backup row counts match. |
| 5 | Try it on Stoney's channel while offline. Then on Kitte's. | Both look right in OBS. |
| 6 | Do the rest in this order: Alerts and TTS Caption. Then Media Share, Stage and Music Player. Then Raid Recap, Drop Game and the others. | Each type passes the six rules. |
| 7 | Write to all installs while each channel is offline. | Every install points at the new version. |
| 8 | Put the same code in the repo. | A new install gets the fix, and an update does not undo it. |
| 9 | At the next deploy, remove the shrink from the shared code. | The live overlays still pass the six rules. |

**Undo:** point the widget back at its old version.

**Not checked:** how an overlay that is already open learns that it must reload.

#### Scope

- 325 live widgets: 311 built-in and 14 custom.
- 49 of them are audio only.
- The other 262 cover 14 visual types. This number includes one Chat Box that runs custom code.
- Custom widgets stay untouched.

### Part C: two Drop Game types

Stoney, verbatim:

> "the drop leaderboard needs to be removed, and the codinggarden dropgame is different from the normal pixelpush dropgame, i need both types to be configurable and themable. share settings and handle split setting options"

#### Remove the leaderboard

- Today the Drop Game overlay draws a board with the 5 best landings or winners. It has its own setting, `boardAnchor`.
- Remove the board, its titles and that setting. A saved `boardAnchor` value is ignored.
- Remove the on-screen leaderboard from the planned slice S-DROP-SCORES.
- **Confirmed:** only the board on the stream goes away, because it blocks the stream. Permanent scores stay, and so do the public web scoreboard and the score chat commands.

#### The two types

| | Coding Garden (SeedlingDrop) | PixelPlush (Parachute) |
|---|---|---|
| Movement | Starts above the screen at a random place. Steady speed, no gravity. | Physics with gravity and a speed limit. The fall slows low on the screen. |
| Parachute | None in the code that runs. | Yes. It swings. |
| Walls and bumps | Bounces off the side edges and off other drops. | Has walls and physics bodies. Exact bump rules: not read yet. |
| Target | In the middle. | Set by the theme. It can have a set position. Some themes rock it. |
| After a hit | A seedling and name. A higher score makes both bigger. | Set by the theme, with effects such as particles. |
| What drops | A seed, an emoji, an emote or the avatar. | Theme characters and extras such as pets. |

Coding Garden comes from its full source. PixelPlush comes from searches in its minified code, so that column is not complete.

#### Settings

There is one Drop Game widget and one form. The widget id and address stay the same. A **Game type** picker is at the top.

| Shared by both | Only for one type |
|---|---|
| Chat command, round length, wait between rounds | How things move: speed, bounce, gravity, wind, parachute |
| Target position and scoring | Which themes are in the list |
| Luck boost | Theme parts, such as clouds and background, or seedling growth |
| Channel points, bits, raids | Extras that only one original has |
| Score in chat, volumes, hide when idle, how long landed items stay | |

How the split works:

1. The form shows the shared settings and the chosen type's settings. The other type's settings are hidden.
2. A type switch keeps both sets of values. A switch back loses nothing.
3. A switch during a round starts after that round.
4. Each type has its own theme choice.
5. The current widget moves to the PixelPlush type, because it uses the parachute theme. Saved settings keep working.
6. The type list for modes and mod commands (queue, group) is decided in step 1. The target is that both types share them.

#### Theming

- Each theme belongs to one type. It sets the art, sounds, sizes and name style.
- Both types use the same color and font settings.
- Each type ships with at least one theme: the Coding Garden seed and seedling, and the parachute.
- The six rules from Part B apply to both types.

#### Open design point

Bumps between drops change where a drop lands. The server must still decide every score, including the luck boost. So the server must work out the bumps too. This is not designed yet. Step 1 solves it.

#### Steps

| Step | Work | Done when |
|---|---|---|
| 1 | Read all of both originals. List every movement rule and setting. Design the server bumps. | Every PixelPlush setting has a place: shared, one type, or skipped with a reason. |
| 2 | Remove the leaderboard. | A test shows no board during or after a round. |
| 3 | Build the type picker and the split form. | A switch and a switch back keep all values. |
| 4 | Build the Coding Garden type. | It plays like the original next to it, and the same seed gives the same result. |
| 5 | Finish the PixelPlush type. | The same check against its original. |
| 6 | Test both on a real stream. | **Stoney approves each one.** |

This is bot code and a new widget version. It needs a deploy.

### Order of work

1. Part A. It stops an overlay from being invisible without a warning.
2. Part C, steps 1 to 3.
3. Part B, steps 1 to 5.
4. Part C, steps 4 to 6.
5. Part B, steps 6 to 9.

### What approval allows

- Local tests and designs start right away.
- Writes to the live database start only after Stoney approves the Chat Box look.
- A deploy happens only when Stoney asks for it.

## goal-brief

From Arc, CTO. `SHORTCOMINGS-EXECUTION-PLAN.md` stays the full plan and the work queue; this page is the picture in front of it.

### Why

Streamers trust the bot with their community: their viewers, their mods, their chat. When it gets safety wrong, a real person is harmed. A troll keeps their songs in the queue after a ban. A lurker gets called out for a private whisper. A friendly raid gets punished, or a hate raid gets through.

Stoney asked for this run after living it himself on stream. It comes before any new feature: security first, then stability, then features.

### What we are building

- **A ban really removes the person:** their songs, TTS lines and media shares go, live.
- **Raid defence based on who is new to this community,** never on a message count. Strangers get restricted, with "Friendly raid: release all". The bot never bans in this flow; a ban stays a mod's click.
- **Cross-channel spread is restrict-only and opt-in only.** The ban reason never leaves its channel.
- **Unban appeals are stored and get a spam verdict;** the bot never bans from an appeal.
- **Whisper errors never call anyone out.**
- **Everything a streamer names can be renamed,** keeping its id.
- **Subathon as a built-in feature,** no scripts, for the pro plan and up (self-host is never gated).
- **Discord live notifications** for every streamer on the server who has Twitch linked.

### What is settled, and why

Safety first, an undeserved ban second-worst. Every choice above follows from those two. Stoney's answers and mine are in the plan, with their reasons. Migrations go in both sets (Postgres and SQLite) and stay additive, so old clients keep working.

### What is yours to decide

How each slice is cut, its internal names, and its tests, within the plan's done-when lines.

### Order I recommend, and why

1. **The master gate green, then the release.** Built work that never reaches users protects nobody.
2. **The ban purge follow-ups.** Stoney named it the next slice, and it is user safety.
3. **Raid defence and Discord follow-ups,** then appeal storage, built properly.
4. **The rest of the open items,** then one Opus security run over all the safety work together.
5. **Held items stay held** until their reason is gone.

### The risk I watch

The box. Its load is very high and the gate waits on it. One heavy run at a time, through the shared queue.

### Done means

Every item in the run built, tested against its done-when line, through the security check, released, and working on the live bot.

— Arc

## build-todo

Durable mirror of the active build push (started 2026-07-09). Complements `ROADMAP.md` (the live
backlog). **This file lists OPEN work only** — a finished item (or finished part of an item) is
DELETED outright (owner, 2026-07-17: anything still listed classifies as not done; there is no DONE
ledger and no completion markers — the git history is the record). Every entry below describes only
what REMAINS.

**Owner directives for this push:**
- Slice by slice, hardest → smallest. One validated vertical slice at a time; commit each.
- **Test cadence (owner, 2026-07-09):** during iterative churn run only the *targeted local tests
  that matter*. Reserve full `dotnet test` + push + CI watch for **meaningful checkpoints**.
- Frontend allowed **shadcn only** (no Material); design bar = the Sleak skill (track split suspended, D7).

---

### 🎨 Frontend

**Frontend remainders (open):**
- [ ] **Broad UX polish pass** ("more intuitive" — ongoing, subjective, frontend-led).

### 🔒 Owner calls — gated, cannot close autonomously

- [ ] **24d.** Confirm authz key names — the two OWNER-CONFIRM items (Plane-C key mappings + Gate-2 keys minted 2026-07-04) in `ROADMAP.md` § Security & authorization fixes.
- [ ] **Code scripts vs vscode editor** — plus **Bamo's JS-over-C# feedback**: decide the
  user-scripting model + a rich built-in helper library so users never touch C#. *(highest leverage)*
- [ ] **YouTube non-BYOC** — register a Google Cloud OAuth client + pass verification; ship as defaults.
- [ ] **Billing / Stripe** — create the Stripe account + seed `StripePriceId`; then the billing UI (frontend).
- [ ] **Design forks on shipped backends** (each a genuine owner/product decision — building blind is
  the "rushed/yolo" failure the owner flagged): **pipelines 6-surface unification** (one trigger→action
  model across commands/event-responses/chat-triggers/timers/redemptions/webhooks — a large refactor);
  **data-sources push-bridge** payload contract; **federation transport** (mTLS/OIDC);
  **cross-platform ban fan-out** — the grouping model is decided: D1 one channel, many platform
  connections (see `PRODUCT-ALIGNMENT.md`), built in `SHORTCOMINGS-EXECUTION-PLAN.md` Tier 6.1 (one
  ban → every platform connection of the channel); **import** feasibility for Streamer.bot (`.sb`) +
  provider overlays (opaque formats).

### new issues found
- [ ] **OBS real-in-the-loop smoke — OWNER-run on a real OBS** (the deterministic legs are done:
  `ObsRealSocketIntegrationTests` drives the production `ClientWebSocket` against a mock obs-ws v5 server
  on a real port; bridge leader-election/push-ack + the `/obs-bridge` host page have tests; the state-read
  500-on-disconnect bug is fixed). Steps for the owner's machine:
  1. **Direct (self-host):** in OBS enable Tools → WebSocket Server (v5, port 4455). Dashboard → OBS →
     mode `direct`, host `127.0.0.1`, port `4455`, password if set, Enable → Save. The connection card
     should go live; switch a scene / toggle a mic in the mixer and confirm OBS reacts.
  2. **Bridge (remote/SaaS):** Dashboard → OBS → "bridge setup" → copy the `/obs-bridge?token=` URL →
     add it as a Browser Source in OBS (any size, e.g. 1×1). Bridge status should flip to a leader online;
     drive a scene switch from the dashboard and confirm OBS reacts.

## roadmap

This is the **single live backlog**. Finished items are removed, never marked done. Unordered
except where a dependency is named ([[no-fake-priority]]).

**Rules for every item:** ground in the spec + `aitm recall` first; TDD; shadcn + design tokens only; DRY/YAGNI/KISS; explicit types (no `var`); PolyForm Noncommercial headers; csharpier + build green (TreatWarningsAsErrors); **verify the rendered client, not 200s**; every floor maps to an already-seeded permission key (`roles-permissions.md` §7.1) — no new permissions; one agent at a time on the shell; **never** two backend agents concurrently; commit each validated slice; never raw-dump or shortcut.

---

### Full-API-coverage rule (owner, 2026-07-04) — every method and event of every integrated API is implemented; missing = ADD, never remove

- **OWNER CONFIRM N/A: org-gated Helix/EventSub surfaces** — Extensions area (12 endpoints), Drops entitlements (2), Get Extension Transactions/Analytics, Get Game Analytics require being a Twitch extension/drops/game organization — a bot cannot exercise them. Twitch-deprecated Tags endpoints excluded outright (docs-verified). Confirm these stay N/A or order them built.
- **Music residuals (after the 2026-07-05 provider slices — Spotify + YouTube surfaces complete)** — fold `IMusicRemoteProvider` leftovers into their owning slices (paged playlists → §3.10, play-context → §3.5.2 sequencer); resolve the DI line-1035 Singleton-registry vs Scoped-provider captive-dependency when `IMusicProviderRegistry` lands; `GET /me/player` full-state switch belongs to the §3.5.2 sequencer slice (poller right-sized on `/currently-playing` today). OWNER-CONFIRM-N/A bucket: Spotify queue read, recently-played, top-items, markets, albums/artists/audiobooks/episodes/shows/browse (verify which are Spotify-removed vs merely unused). Spotify has no webhooks — polling is the only pattern (confirmed). YouTube: getRating covered; N/A per spec = activities/channels + captions/comments/members/i18n.
- **Discord: message edit/delete + slash commands (residual after 2026-07-05 interactions build)** — the Ed25519 interactions webhook + PING/PONG + type-3 opt-in routing + guild read endpoints (guild/roles/channels pickers) shipped; still open: message **edit/delete** on the bot's own messages (for re-posting a role-button message when its config changes) via `IDiscordBotGateway`; OWNER-CONFIRM slash commands. N/A bucket unchanged: threads/reactions/scheduled-events/automod/audit-log/voice; gateway WebSocket stream deliberately not used (REST+interactions by spec).

### Security & authorization fixes (audit 2026-07-04 — do FIRST among code slices)

- **OWNER-CONFIRM: Plane-C key mappings (2026-07-05 IAM migration)** — routes with no Plane-C spec row got the coordinator default: `AdminController` users/system/health/events → `iam:manage` (a lighter read key may fit the dashboard reads), `GetAdminStats` → `platform:analytics:read` (family mapping), `FederationController.ListPeers` → `audit:read` (spec offered `iam:manage` OR `audit:read`; least-privilege chosen — both admin bundles include it), and the two bot device-login routes (Streamer.bot-parity additions, absent from identity-auth §5) → `iam:manage` like the rest of the platform-bot surface. Confirm or rename, then name them in the spec §5 tables.
- **OWNER-CONFIRM: Gate-2 keys minted 2026-07-04 (Gate-1 became pure entry; Moderator-floored routes needed keys the specs never named)** — `chat:read` + `chat:send` (Chat GET/POST messages + hub send-as-bot; floor from frontend-ia), `music:config:read`, `stream:read`, and mappings `play-context`→`music:remote:control`, `GetChannel`→`dashboard:read`, `SearchUsers`→`community:read`. Also pre-existing key drift found: seeder `chat:announce` vs spec `moderation:announce` (roles-permissions.md section 7.1 (moderation:announce row)); `music:config:write` Editor (seeder+§7.1) vs Moderator in music-sr §5.1 rows. Confirm names/floors, then name them in the spec §5 tables.
### Small decided items

- **Credential component DRY unification** — frontend (one lane under D7; the former `handoff/for-frontend.md` 2026-07-11 entry).
- **Multi-channel residuals** — individual page controllers still call `primaryChannel()` independently instead of per-channel `/effective/me` re-resolution.
- **Whisper→channel routing** — waits for a bot-inbox surface (`user.whisper.message` subscribes once as platform tenant `Guid.Empty`; unresolvable whispers attributed to the platform sentinel at ingest).

### Deferred by explicit decision

- The conduit Helix endpoints and conduit mode are built and opt-in (`EventSub:Conduits:Enabled`, off after the 2026-09-29 deaf-bot deploy). Not built: EventSub webhook controller + HMAC verifier (owner question).
- Custom user groups (owner-deferred, streamerbot-parity batch)

(Kick / YouTube / X Live platform connections are decided scope — PRODUCT-ALIGNMENT D1–D3 — built in `SHORTCOMINGS-EXECUTION-PLAN.md` Tier 6.)

---

### Grounding sources (read first, per slice)
`frontend-ia.md` (IA), `roles-permissions.md` (floors §7.1), `commands-pipelines.md`, `music-sr.md`, `moderation.md`, `webhooks.md`, the economy specs, `event-store.md`. Re-run the parity audit if the controller↔surface map is stale. `aitm recall` always.
