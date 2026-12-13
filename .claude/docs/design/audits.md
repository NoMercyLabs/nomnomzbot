# Audits, inventories and UI plans

> Merged on 2026-12-13 from 14 files. Dated audits, findings ledgers, UI placement and page drawings, consistency plan, admin map and old-bot analysis. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bfb5d30f2`.

Sources:

- `design/usability-shortcomings-audit-scope-and-plan.md` (2026-09-30)
- `design/usability-inventory-2026-09-24-audit-scope-and-plan.md` (2026-10-01)
- `design/usability-inventory-2026-09-24-findings-ledger.md` (2026-10-05)
- `design/usability-inventory-2026-09-26-admin-and-authoring.md` (2026-09-30)
- `design/stability-audit-scope-and-plan.md` (2026-09-30)
- `design/widget-quality-audit-scope-and-plan.md` (2026-09-30)
- `design/code-editor-ide-audit-scope-and-plan.md` (2026-12-07)
- `design/sleak-review-2026-08-22.md` (2026-09-30)
- `design/ui-placement-ledger-2026-10-11.md` (2026-10-28)
- `design/ui-page-drawings-2026-10-11.md` (2026-10-11)
- `design/user-flow-behavioral-spec-2026-10-03.md` (2026-10-05)
- `design/DESIGN-CONSISTENCY-PLAN.md` (2026-11-08)
- `design/admin-console-map.md` (2026-10-30)
- `design/old-bot-pipeline-capability-analysis.md` (2026-09-30)

<!-- merged-from: design/usability-shortcomings-audit-scope-and-plan.md | last change 2026-09-30 -->

# Usability + stability shortcomings audit — scope and plan

Third plan, sitting on top of `stability-audit-scope-and-plan.md` (F1–F19) and
`widget-quality-audit-scope-and-plan.md` (§1–§8). Two parts:

- **Part A — owner-reported issues (2026-08-22)**, each grounded to file:line with the change
  needed, in words.
- **Part B — grounded rundown of the rest of the system**, by area, same format.

Only open entries remain (fixed ones were deleted). Every entry says what is wrong and what must
change; none contain code.
Where an item belongs to the other two plans' remediation order, the slot is named.

---

## Part A — owner-reported issues

### A1. `!raid <user>` — only half the raid process runs

There is no `!raid` builtin (`Infrastructure/DependencyInjection.cs:883-910` registers every
`IBuiltinCommand`; raid is absent). `!raid hillforgames` is a user-authored command whose pipeline
chains `shoutout` + `start_raid` + announce steps, so "half worked" is per-step behaviour. Where it
silently stops, most likely first:

- `Stream/PipelineActions/ShoutoutAction.cs:145-164` — the global shoutout cooldown (2 min default)
  and per-user cooldown (60 min, `:129`) return **Success("skipped")** with only a debug log; the
  shoutout and its templated announcement (`:184+`) never happen and the pipeline carries on. A second
  `!raid` to the same target within the hour silently drops that half.
- Two tokens: the Helix raid POST runs on the broadcaster token (`TwitchRaidsApi.cs:46-57`), the
  shoutout on the bot/moderator token. One can be valid while the other is expired/unscoped — exactly
  half works.
- `ChatMessageHandler.cs:926,942-943` — `{target}` strips `@`, `{args.0}` does not; steps using
  `{args.0}` raw keep the `@`.
- Legacy parity gaps (`nomercy-bot/.../commands/Raid.cs`): no-arg `!raid` lists ranked candidates
  (`:33-37`); live-check with a chat reply (`:64-73`); raid fired first then announce (`:81-82`);
  "already raiding" tolerated (`:201-205`); OBS scene switch to "Ending" (`:177-192`); hype announce
  + 45/30/15/10/5/3/2/1 countdown + "RAID LIVE!" (`:208-259`); OBS StopStreaming + Spotify pause
  (`:266,283`); catch-all chat reply on error (`:99-107`); broadcaster-only floor (`:24`).

What must change:

2. Shoutout cooldown skip must not be a silent Success — either surface it as a skipped step in the
   reply, or let `start_raid` bypass the shoutout cooldown when invoked from a raid.
4. Ship a first-party **raid preset** (one click in Commands → "Raid helper") reproducing the legacy
   flow: shoutout → Helix raid → countdown messages → optional OBS scene/stop + Spotify pause, each
   toggleable.
5. Strip `@` from `{args.N}` the same way `{target}` is stripped.

### A2. Spotify connected by a non-owner streamer on SaaS — nothing works

Ruled out after tracing: OAuth state carries the right broadcaster
(`IntegrationOAuthController.cs:86-100`, `IntegrationOAuthService.cs:240-292`); polling is
per-channel (`BackgroundServices/MusicStatePollingService.cs:173-187`); provider resolution is
per-tenant; no feature/billing gate disables music; the tenant query filter is evaluated per
DbContext instance (EF replaces the context constant — `ModelBuilderExtensions.cs:69-73` +
`AppDbContext.cs:377` are correct). Remaining causes, most likely first — all need checking on the
hosted box:

- **Spotify app in Development Mode** — one shared client id for every tenant
  (`appsettings.json:32-35`, `Platform/Configuration/SystemCredentialsProvider.cs:45-59`; no per-channel
  BYOC for SaaS — `Integrations/OAuthProviderRegistry.cs:205` only has a deployment-level flag). A dev-mode
  app serves only 25 allow-listed Spotify accounts; everyone else gets 403 on every API call after a
  successful connect. Nothing in `DEPLOY.md`/docs mentions this. **Check:** is qtkitte's Spotify
  account on the app's user list / does the app have extended quota.
- **403/401 is swallowed as "nothing playing"** — `Music/SpotifyMusicProvider.cs:627,1019,1073,1118,1144,1187`
  all return null on Unauthorized/Forbidden; only a `PREMIUM_REQUIRED` body is classified
  (`:1475-1480`). The integration card keeps saying "connected" with no diagnostic — which is why the
  report is "none of it works" with no error.
- **Music stack reads only the legacy `Services` mirror** — vault is canonical
  (`Integrations/IntegrationOAuthService.cs:275-292`) but `SpotifyMusicProvider.cs:1209` /
  `MusicService.cs:574` read `Services`, mirrored only in the OAuth callback
  (`Music/MusicProviderTokenMirror.cs:56`). If her `Services` row (`Name='spotify'`, her BroadcasterId)
  is missing, status says connected and everything is dead. **Check the row.**
- **Refresh needs client id/secret sealed into her own `Service` row** (`SpotifyMusicProvider.cs:1271-1293`);
  rows created before the mirror wrote those fields, or after a key rotation, refresh to null and go
  silently dead after one hour.
- **Redirect URI is the request origin** (`IntegrationOAuthService.cs:134,424`,
  `Api/Extensions/PublicOriginExtensions.cs:44`) — a second hostname on the hosted box not registered
  in the Spotify app breaks connect with a redirect mismatch.

What must change:

1. Make a Spotify 401/403 a **visible state**: integration status `needs_reauth` / `forbidden` with the
   Spotify error reason, shown on the Integrations card and Music page, and a chat reply to `!sr`
   ("Spotify is not available right now") instead of silence.
2. Drop the `Services`-mirror dependency — music reads tokens from the vault like every other
   integration (one source of truth), or the mirror is written on every vault write, not only in the
   callback.
3. Document the Spotify dev-mode / extended-quota requirement on the SaaS deploy surface, and add a
   per-channel BYOC option for Spotify (same as Twitch BYOC) so a tenant can use their own app.
4. Add a "Test connection" button on the Music/Integrations page that calls `/v1/me` and shows the raw
   Spotify outcome.

Slot: Part B music lane (B4) — ship together.

### A5. TTS as a pipeline action with multi-voice segments merged into one utterance

Current state:

- `Tts/PipelineActions/PlayTtsAction.cs:35-79` (`play_tts`): config is one `text` + one `voice`
  override; no "use the triggering user's voice" flag (it only happens implicitly when `voice` is
  empty), no segments, no `bypassQueue` (spec §6 lists it, never implemented). No `Category`/
  `Description` declared, so the palette shows it as `general` / "play_tts".
- `Tts/PipelineActions/TtsSynthesizeAction.cs:55-120` (`tts_synthesize`): one text + one voice →
  stored mp3 + `{{tts.audioUrl}}`; each call is an independent clip, nothing joins them.
- `Application/Contracts/Tts/ITtsDispatchService.cs:34-37,88-99` — `TtsSpeakRequest` is single
  `Text` + single `VoiceIdOverride`; `TtsDispatchService.cs:520-633` synthesises one voice per call,
  one ledger row, one event. `ResolveVoiceAsync` (`:647`) already does per-viewer → override → channel
  default → first available, so "user's own voice" per segment is reusable.
- No audio concatenation utility exists anywhere in `Infrastructure/Tts`.
- `Api/Controllers/V1/PipelinesController.cs:89-108` — the action catalogue returns only
  (Type, Category, Description); **no field schema**, so a new segment-shaped action cannot describe
  its form. The `play_tts` form is hand-written in Kotlin (`core/network/PipelineCatalogue.kt:241-253`);
  `BlockField`/`FieldKind` has no repeatable/list kind.
- `spec/tts.md:431-444` — §6 specifies only `play_tts(Text, VoiceId, BypassQueue)`; zero mentions of
  segments or multi-voice. Spec must be amended.

What must change:

1. Spec first (`spec/tts.md` §6): `play_tts` becomes a **segment list**; each segment = text template +
   voice mode (channel default / triggering user's voice / explicit voice) ; whole list dispatched as
   ONE utterance.
2. Dispatch: a segment-aware request (list of segments) that synthesises each segment with its
   resolved voice and emits ONE `tts_speak` payload carrying an ordered array of
   `{text, voice, audioUrl, durationMs}`; the system TTS surface plays them back-to-back. No
   server-side mp3 splicing needed. One ledger row per utterance, one queue slot, censor applied per
   segment.
3. Catalogue: add the field-schema to the backend action descriptor (fields, kinds, options) and a
   repeatable "segment" field kind in the palette so the builder renders "+ add segment" rows with a
   voice-mode dropdown per row.
4. Ship the owner's example as a preset: "Sub streak redeem → random pick item + 'they also said:' +
   user's message in the user's voice".
5. Implement `BypassQueue` or remove it from the spec.

Slot: the TTS slice.

### A6. Discord "go live → message to channel + roles" is primitive and undiscoverable

What is wrong, grounded:

- Trigger types are a closed set of four: `go_live`, `new_clip`, `schedule`, `milestone`
  (`Infrastructure/Discord/DiscordNotificationConfigService.cs:33-36`). There is **no**
  `hype_train` and **no** `go_offline`. Only `ChannelOnlineEvent` has a handler
  (`Discord/EventHandlers/DiscordGoLiveNotificationHandler.cs:26`); no offline counterpart.
- The pipeline action `send_discord_notification`
  (`Discord/PipelineActions/SendDiscordNotificationAction.cs:26-45`) takes only `trigger_type` +
  `dedupe_key` and re-uses the stored rule — it cannot post its own message to its own channel.
  The spec promised the action carries ChannelId + MessageTemplate + Embed
  (`spec/discord.md:427-429`). This divergence is why "hype train → channel Y with template" is
  impossible today.
- Event Responses has zero Discord surface (`feature/eventresponses/` — no references; preset
  catalogue `EventResponsePresetCatalog.cs:108` has stream.online chat-only). Nothing on the go-live
  surface hints Discord exists.

What must change:

2. Add `go_offline` and `hype_train` (begin/end) triggers to the closed set, with handlers on
   `ChannelOfflineEvent` and the hype-train domain events, and spec text in `spec/discord.md`.
3. Make the pipeline action match the spec: optional own channel + template + embed + ping role,
   falling back to the stored rule only when omitted.
4. Live-role engine exists (`DiscordLiveRoleService`); missing the endpoint and dashboard UI to
   create and edit a config row (per guild connection: role ids added on `ChannelOnlineEvent`,
   removed on `ChannelOfflineEvent`), surfaced on the Discord page next to notification rules.
6. Event Responses: add a Discord preset for stream.online / stream.offline / hype train that deep-links
   to the Discord rule (or composes the richer action from item 3).

Slot: after widget-plan item 2 (test-run wiring) and before widget-plan item 7 (variable picker).

---

## Part B — grounded rundown by area

Seven lanes. Each item: where — what is wrong — what must change. Paths are relative to `server/src/NomNomzBot.*`
or `app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/`.

Written 2026-08-22: re-verify each bullet against the current code before trusting it.

### B1. Commands · event responses · timers · chat triggers · pipelines

Dead config (saved, never read):
- `Platform/Eventing/EventResponseExecutor.cs:78-97` — handles `chat_message` and `pipeline`; the
  `overlay` response type offered by the dashboard (`EventResponsesScreen.kt:292,418-431`) hits the
  no-op default. Implement the overlay leg or drop the type.
- `ChannelRegistry.cs:412`, `Commands/Jobs/TimerService.cs:240-245`, `EventResponseExecutor.cs:138-145`
  — none check `Pipeline.IsEnabled` (`Pipeline.cs:39`; list toggle `PipelinesScreen.kt:464`). Disabling a
  pipeline stops nothing. Filter in all three.

Timer runtime:
- `TimerService.cs:139-143` — null `LastFiredAt` + interval ⇒ a new or re-enabled timer fires within
  30 s. Stamp at create/enable (ties to F8).
- `TimerService.cs:52,152-156` — `_messageCountAtLastFire` starts empty so `MinChatActivity` passes on
  first fire and after every restart; dictionary never pruned on delete/disable.
- `TimerManagementService.cs:184-185` — rename has no duplicate-name check (create does).

Feedback:
- `feature/timers/state/TimersController.kt`, `chattriggers/…`, `eventresponses/…` take no `Feedback`
  — saving closes the dialog with no "saved/live" confirmation (Commands/Pipelines do). Inject and emit.
- `EventResponsesController.kt:196-200` + `Commands/EventResponseService.cs:59-77` — Delete removes the
  row and the next list call re-seeds it disabled: Delete appears to do nothing. Make it
  "reset to default" or stop re-seeding removed rows. Also that GET writes (seed inside `ListAsync`) —
  a race under two dashboards; move the seed to onboarding.

Authoring:
- `feature/pipelines/ui/PipelinesScreen.kt:873-968` — `FieldKind.Number` never gets a numeric field;
  every numeric param (`PipelineCatalogue.kt:131,158,177,236,261,292`) is free text with no range check.
- `ChatTriggersScreen.kt:507-527` — regex pattern has no client-side compile check; `:521-527` response
  has no helper insert; `:499-506` "use pipeline" is a dead toggle when no pipelines exist (event
  responses have create-and-bind, `EventResponsesController.kt:127-147` — offer it everywhere).
- `TimersScreen.kt:518-529` pipeline picker hidden when none exist; `:531-537` interval is raw minutes,
  out-of-range silently disables Save; `TimerDto.LastFiredAt/NextMessageIndex` never shown (`:311-373`).
- `CommandsScreen.kt:597-603` — command name locked on edit: rename = delete + recreate (loses usage
  count). `:642-646` — the `code` tier dead-ends (no link to Code Scripts, no bound-script indicator).
- `Commands/CommandService.cs:113` + `ChannelRegistry.cs:430-436` — aliases have no collision check;
  a new alias silently hijacks an existing command.

Runtime ordering:
- `ChatMessageHandler.cs:685-715` — chat triggers iterate a `ConcurrentDictionary` (undefined order),
  first match returns; no priority field anywhere. `:692-694` — a cooling-down trigger `return`s and
  blocks all others on that line. Add an order column, sort, `continue` on cooldown.

### B2. Rewards · economy · games · giveaways

- `Hubs/Broadcasters/RewardLifecycleBroadcastHandler.cs:35,47,59` vs `core/realtime/HubEvent.kt:25-48`
  — reward created/updated/removed and redemption-status pushes have no `HubEvent` case; dropped as
  Unknown. `RewardsController.kt:286-304` only *adds* redemptions — the pending queue grows until
  reload. Add the cases, remove on fulfil/refund.
- `Rewards/Dtos/RewardDtos.cs:76` — `CreateRewardRequest.Response` (chat template on redeem, consumed
  at `RewardRedeemedHandler.cs:146`) has no form field (`RewardsScreen.kt:904-986`) and is missing from
  `UpdateRewardRequest` (`:93-113`). `ActionType`/`ActionSettings` (`:83-84,105-106`) accepted, stored,
  no UI. Expose or delete.
- `EconomyScreen.kt:2062-2135` — catalog item dialog collects name/description/cost; the request
  (`EconomyRequests.cs:98-112`) supports SinkType, IconUrl, Permission, PipelineId, cooldowns,
  StockLimit, MaxPerViewerPerStream, SortOrder. No edit at all (`EconomyController.kt:311-333`; PATCH
  exists `CatalogController.cs:87`). The store is unusable as configured.
- `EconomyLeaderboardsController.cs:41,55,84,98` — upsert/delete config, opt-in/out exist;
  `EconomyApi.kt:166-183` lists and ranks the first config; no screen creates/picks/deletes one.
  `Economy/EconomyLeaderboardService.cs:198` stores the numeric Twitch id as `DisplayNameSnapshot` —
  leaderboards render ids.
- `Games/LiveGameEngine.cs:462-484` — settlement failure is logged, session marked Settled, stakes
  **not refunded** (refund only on cancel `:186/526`). Must refund or park in a retryable failed state.
  `:319-321` — a joiner who can't pay is dropped silently. `Games/LiveGameRunner.cs:63-75` — a
  throwing tick loops forever, session stays active, blocks new rounds (Start button dead with no
  reason, `GamesScreen.kt:503-506`). `GamesScreen.kt:766-790` — per-game tuning is blind key/value
  text; needs typed fields from the game manifest.
- `Domain/Giveaways/Entities/Giveaway.cs:71` — `ClosesAt` persisted, never assigned; no auto-close.
  `GiveawayDtos.cs:47-48,53` — `EligibilityJson`, `WeightingJson`, `PrizePipelineId` absent from the
  dialog (`GiveawaysScreen.kt:886-983`). `GiveawaysController.kt:232` drops per-code labels. No endpoint
  lists entries (only winners, `GiveawaysController.cs:167`). `:961-983` pool picker shown with zero pools.
- `EconomyScreen.kt:2500-2504` — jar invite role is free text for an enum. `SavingsJarsController.cs:36-150`
  — no update/delete for jars.
- `EconomyController.kt:348-356,399-407,429-441`, `RewardsController.kt:76-95,112` — failures degrade
  to null/empty with no error; `RewardsScreen.kt:179-186` 3 s poll loop with no backoff.

### B3. Moderation · chat · community

Built, unreachable:
- `core/network/ModerationApi.kt:235-238,752,767` — chat-filter client + DTOs exist; **no screen uses
  them**. The whole J.6 filter feature (`ChatFiltersController.cs`, `ChatFilterService.cs`) is invisible.
- `ITwitchModerationApi.cs:377,383` — AutoMod settings get/update implemented, no consumer.
  `:362,369` — AutoMod held-message check/manage implemented, no consumer: **no held-message queue
  anywhere**. `:232` — clear chat, no consumer. `ITwitchModeratorsApi.cs:33,40` — add/remove moderator
  only used by onboarding; VIP has endpoints (`CommunityController.cs:914,929`), mod does not.
- `Moderation/AutoModerationEngine.cs:46-92` vs `ModerationDtos.cs:172-181` — engine supports per-filter
  action/duration/min-length/regex/exempt roles; config DTO carries only enabled flags + thresholds.

Raw text / wrong defaults:
- `ModerationScreen.kt:1128-1134,1153` — timeout duration is free text; an unparseable value becomes
  `null` → the request goes out as a **permanent ban**. `:2380-2387,2976-2982,2946-2951,3011` — rule
  and escalation durations/windows unvalidated; zero-hour window silently disables the ladder.
- `ModerationController.kt:483-496` — nuke hardcodes reason/matchTerm null; dialog shows raw user id.
- `QuotesScreen.kt:451,469-475` — quoted speaker is free text, never linked to a viewer; `QuotedAt` never set.
- `CommunityScreen.kt:490,500` + `strings.xml:941` — Ban sends a canned reason into Twitch's permanent
  record; no reason field, no timeout option (`CommunityController.cs:815`).

Feedback:
- `ModerationController.kt:756-767,1031` — announcement success silent, dialog closes before result.
  `:414-427,643` — approve-unban fires with no confirm (deny confirms). `:567-572,793-803` —
  `afterWrite` drops errors when state ≠ Ready. `ModerationScreen.kt:1513-1524` — Warn clears the reason
  before the call resolves. `ModerationController.kt:226-244` — failed reads of escalation/shared-ban/
  nuke collapse to null so those cards vanish with no "needs permission" notice.
  `CommunityController.kt:240-283` — four per-viewer reads map failure to null → blank sections.

Live chat:
- `MultiChatScreen.kt` — multi-channel watch has no moderation actions and no composer.
  `DashboardHubClient.kt:120-130` — `connect()` reseeds `joinedChannels` with the primary only; watched
  panes go dead silently on channel switch. `MultiChatController.kt:59-63` — watch list not persisted.
- `ModerationController.kt:779-787` — hub-pushed mod-log rows have empty timestamp and raw ids;
  `:774-790` ignores shield-mode pushes (`ShieldModeBroadcastHandlers.cs`).
- `ChatScreen.kt:1289-1314` — four boolean toggles; slow-mode delay/followers duration not editable;
  unique-chat and non-mod delay not modelled despite Helix support (`TwitchChatDtos.cs:61-71`).
- `ModerationController.kt:607-623,674-679` — every AutoMod sub-edit re-POSTs the whole config; two mods
  clobber each other. `ModerationScreen.kt:2904-2911` — ladder dialog seeds stale state.

Backend:
- `Domain/Moderation/Events/WarningEvents.cs:16` — `WarningAcknowledgedEvent` raised, no handler.
- `AutoModerationEngine.cs:243-265` — empty allow-list + link filter blocks every link with no UI warning;
  `:267-286` — invalid regex silently degrades to literal substring; no regex tester.
- `ModerationController.cs:1084-1091` — stats count by `Contains("ban")` so unban/automod double-count.

### B4. Music · song requests

- `MusicService.cs:415,170` — provider `AddToQueueAsync` bool discarded: viewer told "Added" when
  Spotify queued nothing (no active device, expired token); skip dequeues before push, a failed push
  loses the request. `SpotifyMusicProvider.cs:1486-1515` — NO_ACTIVE_DEVICE only retried when a
  device is remembered, else swallowed. `:271-294` — search returns `[]` for auth failures → viewer
  told "No tracks found".
- `MusicController.kt:121` + `MusicScreen.kt:1030-1039` — dashboard offers `{origin}/sr/@{login}` to
  copy but **no route serves `/sr/`** (only `now_playing.vue`/`sr_queue.vue` widgets; SPA fallback
  `Program.cs:878`). `SongRequestsScreen.kt:378-393` shows a bare token with no URL. Build the public
  page or remove the affordance.
- `SongRequestsScreen.kt:303-320` vs `MusicScreen.kt:858-1010` — two divergent editors for one config.
  `:501-509` — queue moderation is remove-only (no promote, ban-track, refund). No cost/max-duration/
  per-user-cooldown fields in `MusicConfigDtos.cs:16-24`.
- `MusicScreen.kt:918-935,998-999,872-873` — free-text numbers with hardcoded `isError=false`; blank
  field silently means "leave unchanged"; trust levels/providers duplicated as Kotlin literals.
  `MusicController.kt:82-115,361-376` — broken Spotify renders as a normal empty page (see A2).
- `MusicController.kt:335-347,305` — every control and every track change triggers a six-call reload.
  `MusicStatePollingService.cs:64,141` — 1 s serial tick over all channels.
- `PublicSongRequestController.cs:30` shared `api` rate-limit policy (spec says `public-sr`); `:96`
  `RequestedBy` is free text and is the fair-queue owner key — trivially spoofable.

### B5. Overlay / widget setup · OBS

- `Widgets/WidgetService.cs:1224` — every browser-source URL carries the **channel-wide**
  `OverlayToken`; no per-instance token. `WidgetsApi.kt:123-127` + `WidgetsScreen.kt:306-319` —
  rotation kills every OBS source at once with no grace window (`OverlayHub.cs:55`) and no post-rotate
  "re-copy these URLs" list. (= BUILD-TODO "individual tokens per widget / rotatable tokens".)
- `WidgetTestEventController.cs:45` — full test-fire endpoint (~30 event types), zero callers in
  `app/`. No "Test" button next to any widget URL.
- `WidgetsScreen.kt:655-706` — no in-dashboard preview (editor has one, `ProjectEditor.wasmJs.kt:505-511`).
  `lastRuntimeError`/`lastRanAt` fetched (`WidgetsApi.kt:314-315`) and never rendered.
- No connected/last-seen: `OverlayHub.cs:66,114` only log; `WidgetConnectedEvent` never raised.
  `OverlaySdkController.cs:105-110,125` — rejected handshake = blank overlay, silent infinite retry.
  `:116` — any re-join does `location.reload()`.
- `WidgetsScreen.kt:518` — settings form only for `first_party` (gallery/cloned widgets with a schema
  get none). `WidgetSettingsForms.kt:309-318` hex text instead of a colour picker; `:358-365` unknown
  types fall to text silently; no asset/sound/font field types (`WidgetSettingsSchemaDtos.cs:38-49`)
  although asset + sound-clip libraries exist; `:532-548` bad numbers silently become defaults.
  `:444-462` event subscriptions read-only though the backend accepts updates.
- Gallery: no version/changelog/preview/update state (`WidgetsScreen.kt:1144-1217`); browse is a
  dialog with framework filter only (`:1095-1100`).
- Sound upload: 8 MB / 64 MB limits (`ChannelAssetService.cs:23-24`) never shown; hardcoded volume 80.
- `ProjectEditor.jvm.kt:46-48` — desktop editor has no preview and no test-fire bar.
  `ProjectEditor.wasmJs.kt:515-519` — fire-bar events regexed from source, not from subscriptions
  (widget plan §3).
- `OverlayHub.cs:26,72-73` — one widget per connection map (second join orphans the first);
  `:48,55` token in query string, full-table scan, no throttle on bad tokens.

### B6. Onboarding · settings · integrations · home · shell

- `SettingsScreen.kt:1031` + `Identity/ChannelService.cs:306` — the "auto-join" toggle writes
  `Channel.Enabled`, the master kill-switch that also stops role/standing sync and bot-mod grants
  (`ChannelRepository.cs:32`, `*ReconcileService.cs:81-82`, `BotModGrantOnBotAuthorizedHandler.cs:53`).
  Rename or give auto-join its own column.
- `ChannelBotController.kt:81-90` + `SettingsScreen.kt:1441-1445` — white-label bot connect opens a
  **redirect** authorize URL (authorizes whoever is logged in — the streamer) and never polls/refreshes.
  Needs device-code + poll like the platform-bot connect.
- `IntegrationsController.kt:119-123,144-148` — failed status read renders as "nothing connected".
- `ChannelService.cs:308` — `User.Timezone` written, never read. `:304` — `Channel.Language` written,
  never consumed, and `ChannelInfoSeedOnOnboardingHandler.cs:85-88` overwrites it from Twitch during
  onboarding. `SetupController.kt:130` sends `botUsername` the wizard contract doesn't have
  (`SetupWizardDtos.cs:98-114`). `:186-207` — `applyBasics()` runs after complete, ignores failures.
- `ShellScreen.kt:1233` — no hub-state indicator; `DashboardHubClient.kt` exposes no connection state
  (failures swallowed `:142`; `AdminHubClient.kt:103`). `frontend-ia.md:62` requires it.
- `ShellAccessController.kt:73-85` — transient `effectiveMe` failure silently demotes the broadcaster
  to the viewer surface. `ConnectController.kt:477-511` — unreachable backend on boot looks like
  "logged out". `ReconnectBanner.kt:106` discards the error detail.
- **No action-required / notification centre exists** (no `actionRequired` anywhere in `feature/`,
  `core/`); `needsReauth` and missing scopes surface only on Integrations (`IntegrationsScreen.kt:240,483`),
  a Broadcaster-floored Setup page. Home (`HomeController.kt:83-138`) has no first-run / next-steps state.
- `SettingsScreen.kt:1458-1494` — raw scope strings, no feature mapping, no re-grant here
  (`IntegrationsController.kt:371` has it). `:404-407,507` — regrant/reconcile failures swallowed.
- IA vs `frontend-ia.md`: Admin in the channel sidebar (`ShellScreen.kt:723-725`, spec `:209,242`
  says profile menu + chrome swap); profile menu lacks theme + Account (`:1008-1121`, spec `:204-214`);
  Settings is one nine-card scroll, spec says tabs with floors (`:326-355`, spec `:220-229`); `MyData`
  at Moderator floor in Setup (`ShellNav.kt:180`) though it is the caller's own GDPR data; 42 routes
  shipped vs 21 in spec `:302` — reconcile.
- Copy: `strings.xml:106` tells users to generate a client secret the backend made optional
  (`SetupWizardDtos.cs:88-91`); `SetupCopy.kt:100-108` maps 3 of 4 wizard lines (Dutch shows one
  English line).

### B7. Runtime stability (hosted services · EventSub · hubs · tokens · DB)

- `Platform/Eventing/WebSocketEventSubTransport.cs:451-453,546-547` — clean-close path reconnects with
  **zero delay**; Twitch 4003/4004 (no subs / grace expired) becomes a tight spin. Backoff on every
  re-entry; reset only on welcome.
- `TwitchEventSubHostedService.cs:914-919` — `ReconnectAsync` stops all sessions and restarts only the
  bot session; per-broadcaster sessions stay dead until an unrelated subscribe.
- `Program.cs:152-170,774-777` — SignalR has no backplane, `WithStatefulReconnect()` never called so the
  configured buffer is inert. `Platform/ChannelRegistry.cs:29,118-210` — process-local cache, no Redis
  pub/sub anywhere; `IEventBus` in-process only (`DependencyInjection.cs:787-790`). Multi-replica =
  stale config + missing pushes.
- OAuth refresh has no per-connection lock (`Platform/Auth/TwitchAuthService.cs:251-262`,
  `Kick/KickAccessTokenProvider.cs:124-134`, `YouTube/YouTubeAccessTokenProvider.cs:78-83`); Twitch rotates
  refresh tokens, so concurrent refresh → `invalid_grant` → spurious `needs_reauth` after 3
  (`IntegrationTokenVault.cs:230-244`). `Platform/Scheduling/TokenRefreshService.cs:35-44` — Twitch-only,
  first tick after 30 min (expired tokens at boot), no proactive refresh for Spotify/YouTube/Kick/Discord.
- Four workers spin without backoff when the tick throws (delay inside the try):
  `Chat/YouTube/YouTubeLiveChatPollWorker.cs:83-96`, `Commands/Jobs/ScheduledPipelineExpiryService.cs:50-58`,
  `Commands/Jobs/TimerService.cs:75-83`, `Rewards/Jobs/RedemptionTimerExpiryService.cs:49-60`.
- `DependencyInjection.cs:806-807` — sync `ConnectionMultiplexer.Connect` with `abortConnect` default: Redis
  down at first resolve = rate limiter permanently unconstructable. `Program.cs:487-495` — Redis health
  check creates + disposes a multiplexer per probe.
- `Platform/Persistence/UnitOfWork.cs:25-26` — nested `BeginTransactionAsync` orphans the outer
  transaction; class not disposable.
- `Api/HealthChecks/DatabaseHealthCheck.cs` — dead, Npgsql-hardcoded; delete or make provider-aware.

---

## Part C — round two: multi-platform simultaneous streaming + personas (2026-08-22)

Owner's hard rule: streamers go live on Twitch + Kick + YouTube **at the same time** and must manage
all of it uniformly from one place. Eight lanes. Same format.

### C0. The structural root (every lane hit it)

- Viewer identity: `User + UserIdentity(Provider, ProviderUserId)` exists (`UserIdentity.cs`,
  `User.cs:27`) and per-viewer state keys on internal Guids — but linking is still **inert**:
  `UserIdentityService.cs:152-158` `LinkAsync` returns `IDENTITY_ALREADY_LINKED` for the only real case
  (already chatted on Kick before linking; spec §3.1a absorption unbuilt), `IViewerMergeParticipant` has
  zero occurrences, `ViewerRowAbsorbedEvent` (`UserIdentityEvents.cs:48`) has no publisher.
- Entities still carry `ViewerTwitchUserId` / `SubjectTwitchUserId` with no provider column
  (`CurrencyAccount.cs:25`, `UserTrustScore.cs:31`, `GiveawayEntry.cs:31`, `LeaderboardSnapshot.cs:27`, … —
  the correct shape already exists in `ChatPoll.cs:61-66`, `EventJournal.cs:72-76`,
  `ChannelChatterDay.cs:31`).
- `Domain/Platform/Enums/PlatformType.cs:13` is a dead second platform enum (Twitch, Discord) with no
  reference outside its own file, contradicting `AuthEnums.Platform`.

What must change: viewer link + absorption + merge participants built; `*TwitchUserId` →
`*ExternalUserId + *Provider`; delete `PlatformType`.

### C1. Combined management matrix (surface → today)

| Surface | Today | Evidence |
|---|---|---|
| Combined chat feed | per-channel merge, read-only, no composer; Twitch lines unbadged | `MultiChatController.kt:38-144`, `MultiChatScreen.kt:64`, `ChatScreen.kt:432-435`; `ChannelSummary` has no `provider` (`IntegrationDtos.kt:38-47`); merge dedupes by id not (provider,id), sorts by ISO time across push/poll (`MultiChatController.kt:131-139`) |
| Commands/builtins reply target | per-tenant, origin-blind; no per-platform restriction on a command | `ChatPlatformRouter.cs:119-129`, `ChatMessageHandler.cs:442-443` |
| Timers/announcements | per-channel, single platform; author thrice | `TimerService.cs:103-108,213-214` |
| Event responses/alerts | Twitch EventSub vocabulary only; no Kick-sub / YouTube-member translators | `SubscriptionTranslators.cs:19-26,85`; `Platform/Eventing/Translators/` 17 files all Twitch |
| Moderation | per-tenant; "ban everywhere" only via federation-gated shared-ban/network-nuke | `ModerationService.cs:1437-1498`, `moderation.md:963-967`, `OperatorNetworkBanService.cs:44` |
| Stream info / go-live | per-channel form; YouTube rejects category/tags, Kick has no platform API | `StreamController.cs:220-223,307,336,364`, `YouTubePlatformApi.cs:51,62`, `DependencyInjection.cs:1334-1335` |
| Home/analytics | `platformsLive` combined; viewer count single tenant (Twitch only sampled) | `DashboardController.cs:349-368`, `HomeScreen.kt:305,556`, `StreamStatusPollingService.cs:104-143,237` |
| Economy earning | per-message provider-aware identity, per-tenant balance | `ChatEarningHandler.cs:47-58` |
| Song requests/TTS | per-tenant queue | `SongRequestBuiltin`/`SongRequestAction` via tenant `IChatProvider` |
| Settings/bot identity/prefix/personality | per-channel; no owner-level surface | `ChannelBotController.kt` |

What must change: composer with target selector (all watched / one) + per-target result; badge every
line incl. Twitch; `provider` on `ChannelSummary`; timers/announcements/responses get a platform
target set with per-platform rate limiting + duplicate-send suppression; supporter events normalised
into the same domain events with a `Provider` discriminator (one response config, one alert queue);
one go-live form fanning out with per-platform applied/rejected; per-platform viewer breakdown +
summed total + cross-platform stream session; owner-scoped "apply to all my platforms" mod action
without federation; earning credits the linked person.

### C3. YouTube streamer

- `OAuthProviderRegistry.cs:194` — never requests `youtube.force-ssl` → every reply, ban, delete on
  YouTube **403s**. `YouTubeLiveChatClient.cs:61` — 403 mapped unconditionally to `MISSING_SCOPE`
  (quota/rate 403s misreported, 15-min backoff). `YouTubeAccessTokenProvider.cs:157` — failed refresh
  → null, no dashboard signal.
- `ChannelOnlineHandler.cs:115` + `TimerService.cs:96` + `ChatMessageHandler.cs:121` — `IsLive` only
  from Twitch `stream.online` → timers and first-message welcome never run for YouTube.
- No YouTube translators (17 files all Twitch): super chat/sticker, membership, member milestone,
  gifting never become events. `YouTubeLiveChatClient.cs:428` — `MapMessage` ignores `snippet.type`,
  non-text items published as blank chat lines. `:51` — `maxResults=1`, second simultaneous broadcast
  silently ignored. `:178` + `YouTubeChatPlatform.cs:75` — >200 chars fails closed, warning only.
  `YouTubeLiveChatPollWorker.cs:216,243` — own-channel fetched twice per tick (quota); `:50,150` flat
  1-min retry, no jitter/Retry-After; `:60` per-process poll state (double polling on two instances);
  `:386` `UserLogin` = lowercased display name (not unique/stable) used as key.
- `YouTubeChatPlatform.cs:127` — unban of a Studio-made ban is a log-only no-op reported as success.
  `ChatPlatformRouter.cs:127` fallback can execute a YouTube tenant's moderation against Twitch.
- UI/config: `strings.xml:57,955` connect copy says "music provider" (never mentions live chat);
  `IntegrationsScreen.kt:127` fixed `youtube.manage`, no re-grant path; `SystemDtos.kt:36` omits the
  `YouTube` system check the backend emits (`SystemController.cs:153`; the Kotlin comment claiming a
  backend gap is wrong); `SystemController.cs:159` calls the credentials "optional — music provider"
  though they power live-chat refresh; `YouTubeMusicProvider.cs:76,99` needs `YouTube:ApiKey` with no
  wizard step/check. `StreamStatusPollingService.cs:105` — `concurrentViewers` never read.
  `YouTubePlatformApi.cs:51,62` — combined stream-info update half-applies with one `Result`.
- Coverage: `liveBroadcasts.list/update`, `liveChatMessages.list/insert/delete`, `liveChatBans`,
  `channels.list(mine)` only. Missing: all event types, `liveChatModerators`, `liveStreams`/health/
  cuepoints, broadcast transition/bind/insert/delete, `concurrentViewers`, `type` discriminator.

### C4. X/Twitter and platform-neutrality

- X = login only: `Identity/Login/TwitterLoginProvider.cs:30` (PKCE, tokens vaulted, never read);
  `LoginProviderRegistry.cs:57` behind `use_twitter_login`; `AuthEnums.cs:81-94` `IntegrationProvider`
  has no twitter; scopes read-only (no `tweet.write`); `ProviderBrand.kt:79` only X UI.
  `spec/platform-identity.md:186-206` decides X is login-only (intentional) — there is no cross-post
  spec at all. Go-live announce is Discord-shaped (`DiscordGoLiveNotificationHandler`), not a
  registry of announcement targets.
- No Trovo/TikTok/Facebook/Rumble anywhere; platform set closed at three. 92 `"twitch"|"kick"|"youtube"`
  string literals across 68 files (mostly registration keys). `MultiChatScreen.kt:219-221` tags
  non-Twitch only; `ProviderBrand.kt:58-80` palettes used only on the connect modal.
- What must change before a 4th platform: C0 spine + badge every line + announcement-target registry;
  before X specifically: `IntegrationProvider.twitter`, `tweet.write`, announcement target. DECIDED
  (PRODUCT-ALIGNMENT D3): X Live is a sibling streaming platform connection now; tweets/clips are a
  separate announcement-target idea.

### C5. Viewer persona on SaaS

Built (6 participant screens) but stranded:
- `ChannelSwitcherController.kt:54` — switcher lists owned/modded channels only → a pure viewer's
  switcher is empty. `ShellAccessController.kt:58-68` — `primaryChannel()` fails → `channelId = ""`
  → all six screens show "No active channel — reconnect" with a Retry that can never succeed
  (`ParticipantController.kt:503,506`). This is a real viewer's first-run experience.
- `ShellNav.kt:180` — `MyData` (GDPR) floors at Moderator; `GdprController.cs:29-30` is plain
  `[Authorize]`, `GdprApi.kt` wired — zero viewer UI for export/erase. `MeScreen.kt:113-133` — no
  GDPR, no linked accounts, no notification prefs; `AuthController.cs:120,142,214,266,276` identity
  link/unlink/primary API has **no client at all**. `TtsConfigController.cs:362,381,403` `me/voice` +
  `TtsApi.kt:111,242,254,260` wired, never called (TTS page floors at Moderator `ShellNav.kt:144`).
  `CommunityController.cs:948` `me/standing` never called. No viewer giveaway entry/my-entries
  endpoint or page (`GiveawaysController.cs:46-167` all management). `PublicSongRequestController.cs:28-70`
  exists but ParticipantShell never links to it and never shows the viewer's own requests
  (`ParticipantController.kt:159`). `ShellNav.kt:126` — lowered `quotes:read` has no participant
  destination.
- Truthfulness: `ParticipantStates.kt:77` leaderboard `optedIn` defaults true, never read
  (`ParticipantController.kt:200-211`); `ShellScreen.kt:294-302` "preview as viewer" uses the manager's
  own access (previews a moderator); `ParticipantShell.kt:150,191` channel chip shows the *viewer's*
  name; `ParticipantController.kt:431,438` analytics failures → card vanishes; `:481-486` profile
  self-service passes `null,null` (pronoun only); `MeScreen.kt:220-252` "channels I appear in" is inert
  (it is the missing switcher source); `:291-301` no "my contributions" per jar; `ParticipantShell.kt:126`
  no route/deep link, refresh dumps to MyChannel.
- Multi-platform: `ShellAccessController.kt:107` keys everything on the platform GUID; Twitch forced
  primary sign-in (`AuthController.cs:166`); a Kick-only viewer likely cannot sign in at all; no link UI.

### C6. Moderator of many channels

- `ChannelsController.cs:166-212,228-314` — moderated-channel discovery is Twitch-only (Helix Get
  Moderated Channels, `Platform.Twitch` hardcoded); Kick/YouTube mods invisible.
  `ManagementRoleReconcileService.cs:80-83` walks `Enabled && IsOnboarded` only → moderator-mode
  tenants (un-onboarded by design) never re-reconciled: demotion never propagates. `:35`/`ChannelsController.cs:35`
  first tick after 10 min; reconcile runs on each broadcaster's token, dead token → skipped forever
  silently (`:93-94`); no "roles last synced" signal.
- `ShellScreen.kt:777-786` hardcoded green live dot; `:243` roster loaded once per session
  (`StreamStatusChanged` hub event never fed back); `:758` active channel dropped from roster → header
  silently renames to another channel while `SessionStore.activeChannelId` (`SessionStore.kt:85-87`
  never cleared) keeps sending the revoked id → every page 403s (`TenantResolutionMiddleware.cs:83-89`).
  `ChannelsApi.kt:83-98` `primaryChannel()` falls back to `channels.firstOrNull()` and controllers pass
  that as route `channelId` (route beats header, `TenantResolutionMiddleware.cs:111-119`) → **action
  can land on a different streamer's channel**. `ChannelsApi.kt:136-137` + 43 call sites re-fetch the
  whole list uncached, each a live Helix moderated-channels read + membership upserts
  (`ChannelsController.cs:84-91,100,116-163`).
- `ShellScreen.kt:251-263` + `DashboardHubClient.kt:120-130` — hub joins exactly one channel; nothing
  from other channels reaches the mod (hub supports multi-join `DashboardHub.cs:28-37,90-153`).
  `ShellScreen.kt:355-367` — the only hub reaction is an unattributed error toast. No "my channels"
  home / cross-channel queue (per-channel data exists: `ModerationApi.kt:39,141,166,191`).
  `ModerationController.kt:219-241` — queues never re-fetched on `ModAction` (two mods double-act).
  `ShellScreen.kt:271-278` — mid-switch blank splash with no timeout/error (stuck forever on probe
  failure); `:1190` role badge only inside the dropdown; `:294` preview keyed on stale `access.channelId`.
- `spec/moderation.md` / `stream-admin.md` — no multi-channel moderator section at all. 🔒 owner:
  spec the persona (aggregate queue endpoint shape, notification attribution) before building.

### C7. The bot as a chat bot

- There is no `!songhistory` builtin (checked against every `BuiltinKey` in `server/src`) and nothing
  seeds it as a custom command — a regression against the legacy bot's `commands/*.cs` set for
  migrating viewers. It needs a backend a custom command cannot give: no played-track history exists
  in the stack (findings ledger L8b).

What must change (C7): a `!songhistory` builtin backed by a played-track history.

---

## Part D — platform admin (Plane-C): system-level management for the SaaS operator and self-host owner (2026-08-22)

Four lanes: IAM/tenant-ops backend · admin dashboard UI · system-level content · impersonation/support access.

### D1. What exists (inventory)
Controllers: `AdminController` (stats/channels/users/system/health/events), `PlatformAdminController`
(tenants list/detail/suspend/reinstate, support access begin/end, impersonate, audit search),
`PlatformIamController` (roles/principals/assign/revoke), `AdminBillingController` (invites, grant tier/
founder), `FeatureFlagAdminController`, `ComplianceController` (erasure), `FederationController`,
`WidgetGalleryController` (`gallery:review`), `PlatformAnalyticsController`, `AdminHub`. 13 keys seeded /
12 enforced (`billing:refund` never enforced).

### D2. IAM and bootstrap (backend)
- `PlatformIamService.cs:171-236,324-371` — assign/revoke/create/deactivate/reactivate write **no**
  `IamAuditLog` row (only the permission check does, without target/role/scope). `:106-169` create is
  non-transactional and can flush an orphan principal on "Unknown user". `:163/:66` acting principal
  `Guid.Empty` on self-host/bootstrap → assignments attributed to nobody. `:200` duplicate/inactive-target
  assignments allowed. `:335` only self-deactivation guarded → last `iam:manage` holder can be removed.
  `PlatformAdminController.cs:186-191` + `PlatformIamController.cs:145-152` duplicated helper swallows a
  resolve failure into `Guid.Empty` (= allow on self-host).
- `Content/Identity/IamCatalogSeeder.cs:101` — `platform-billing` role can only read; all billing writes
  (`AdminBillingController.cs:55,63,69,86`) gate on `iam:manage`; `billing:refund` has no endpoint.
  `ComplianceController.cs:42` — admin GDPR erasure gated on `tenant:access` (a support-visit key).
- `PlatformIamService.cs:79` `IamAccessEvaluatedEvent` and `PlatformAdminService.cs:250`
  `TenantAccessGrantedEvent` have zero consumers (no owner notification, no break-glass alert, no
  expiry reaper); `FeatureFlagAdminService.cs:87,136,161` flag changes unaudited.

### D3. Tenant ops and user management (backend)
- Missing: platform-wide user disable/ban (only per-channel bans exist); `GET admin/users/{id}` detail
  (channels/identities/sessions/consent); tenant delete/purge + ownership transfer (`DeletionAuditLog`
  unused); quota/limit administration + per-tenant billing state; re-run onboarding seeds; tenant secret/
  token rotation; EventSub session inventory, token-health-across-tenants, worker status, queue depth,
  error-log surface. `UserIdentityService.cs:308` `MergeIdentitiesAsync` built + tested, zero call sites.
- `PlatformAdminService.cs:288-291` — an operator can end only their OWN support grant; no list of active
  grants. `:50,54,97` + `AdminService.cs:79` — tenant/channel lists never `IgnoreQueryFilters` (soft-deleted
  tenants invisible to the operator). `:56` search on normalized name only (no id/owner/GUID).
- `AdminService.cs:63` headline status hardcoded `"healthy"`; `:89,175` counts hardcoded `0`; `:71-143`
  ignore Sort/Order, no search. No `[EnableRateLimiting]` on any admin controller; destructive ops take a
  whitespace-checked string only. `AdminHub.cs:25` no connect snapshot; all pushes `Clients.All`.

### D4. Impersonation and support access
- Support access (`BeginTenantAccessAsync` `PlatformAdminService.cs:200-274`) creates a time-boxed
  scoped `IamRoleAssignment` with reason + expiry but grants **zero** channel-plane capability
  (`RoleResolver.cs:107-191` never reads IAM; `PlatformIamService.cs:415-425` scope honoured only for
  Plane-C) — the only door into a tenant's tools is full impersonation, and impersonation does not
  require an open support session. Spec (`stream-admin.md:231-263`) promises audited support access
  only; impersonation is code ahead of spec.
- Right shape to reuse: `ShellScreen.kt:290-305` preview-as-viewer (client-side downgrade, no token).

### D5. System-level content (what the operator defines once for every tenant)
Every content type is code-seeded (a change = redeploy): widget catalogue (`FirstPartyWidgetCatalogue.cs:49`,
seeder upserts gallery rows; installed tenant copies never updated, no version stamp on either side),
widget templates, TTS voices (+ boot sync), pronouns, IAM catalogue, action definitions, billing tiers,
config defaults, builtin catalogue (DI-derived, no DB row → cannot disable platform-wide), default
builtin enablement (top-up over all channels), event-response presets (`EventResponsePresetCatalog.cs:22`
static; onboarding + boot backfill), tones (`ToneTemplateCatalog.cs:27` static), custom-data presets.
**None** for: pick-list presets, permission presets, fun-command packs, template-helper catalogue,
platform announcement/maintenance banner, and **no system-level custom command or pipeline preset at all**
(`DefaultCommandsSeeder.cs:39` seeds five builtin keys, not command bodies). `Widget.cs:25-65` has no
`IsSystem` (tenant can delete a system surface; nothing recreates it). No admin kill-switch for a
first-party widget or builtin.

### D6. Admin dashboard UI
- `AdminController.kt:150-165,202-235` — health/events/flags/invites failures → empty; seven
  flag/billing writes ignore `ApiResult`.
- `AdminScreen.kt:541-579` flags read-only though set/override/delete are wired; `:605-616` invite
  creation hardcoded (1 redemption, no tier/expiry/founder); `:80-81` grant-tier/founder dead;
  `AdminTenantsTab.kt:157-189` support access built, never callable; no End-access, no active-grant list.
- `AdminScreen.kt:412-419` + `AdminApi.kt:240` — Impersonate with no confirm, constant justification.
  `AdminIamTab.kt:145,220-233` — revoke no confirm, reasons null. `AdminTenantsTab.kt:292-318` — Ban and
  Suspend equal-weight buttons, no name echo. `AdminAuditTab.kt:77-84` — raw permission text filter;
  principal/tenant/date filters unexposed. Lists never page (`AdminController.kt:334-349,395-410`; 25 cap).
- `ShellScreen.kt:316-318,723-725` — Admin in the sidebar on legacy `user.isAdmin`, no Plane-C role
  check, no chrome swap, one route (`:642`) vs spec's per-page routes; Channels tab duplicates Tenants with
  less; `AdminController.kt:172-198` hub "live" never goes false; `AdminHubClient.kt:103` connect failures
  swallowed; `AdminScreen.kt:174-176` stale-vs-empty load logic, no refresh; role keys never viewable, no
  role CRUD; raw ISO timestamps; status string untranslated on Overview; service-account key dialog
  mislabelled (`AdminIamTab.kt:435-437`). i18n en/nl parity clean (114 keys).

What must change (admin): see S087 and S090-S097 in `SHORTCOMINGS-EXECUTION-PLAN.md`.

---

## Part E — round four: every surface not yet walked (2026-08-22). Denominator now closed.

### E1. Stream / live-ops / schedule / analytics / journal
- **No Stream page**: `feature/liveops/` = schedule only; `LiveOpsController.kt:32` consumed solely by
  `HomeScreen.kt:236` — live-ops is a button grid on Home. Hype train, goals, charity, guest star fully
  built server-side (`HypeTrainEvents.cs`, `GoalEvents.cs`, `CharityEvents.cs`, `GuestStarEvents.cs`,
  Helix clients, `HypeTrainBroadcastHandlers.cs`) with **zero** dashboard consumers. Shield only on
  Moderation. `PlatformAnalyticsController.cs:32` has no Kotlin client.
- **No journal browse**: `EventStoreController.cs` = export/import/replay/import-legacy/rebuild only; no
  list/query; replay + import-legacy have zero callers; three buttons in Settings (`SettingsScreen.kt:1694`);
  rebuild shows a raw task id with no status (`:1696`).
- Webcal subscribe built (`LiveOpsController.cs:433`) but no client builds the URL; `ScheduleController.kt:169`
  downloads a dead snapshot. `ScheduleScreen.kt:455,462,389,468` start/timezone/duration free text; `:421`
  edit blanks timezone; `:305` raw ISO in rows; `HomeScreen.kt:1149` tags as comma text.
- `HomeScreen.kt:804-820` poll/prediction results never rendered (votes/outcomes fetched); no refresh of
  poll state; ad countdown never shown (`nextAdAt` loaded, unused); `LiveOpsController.kt:54-65` poll/
  prediction/ad failures → empty; `HomeScreen.kt:434` raid-pending never clears; `:218` errors dropped
  unless Ready; `ScheduleController.kt:88-148` writes `channelId ?: return` silently.
- Analytics: `AnalyticsController.kt:116-118,246-268` failures → empty; `:320` fixed 30-day window;
  `:92-97` metric hardcoded Messages; `:376` UTC day boundary; `:115` unchecked cast.
- Whole lane Twitch-only by construction (`StreamInfoUpdate` has no platform; language read-only).

### E2. Assets · media share · sound · OBS · VTS
- Media share: mods moderate blind (`MediaShareScreen.kt:302-325` — no thumbnail/link/name; DTO carries
  them); **no player widget exists** (`GetNext` `MediaShareController.cs:78` has no consumer — approved
  clips never play); `MediaShareSubmittedEvent`/`PlaybackChangedEvent` have no handler/trigger source;
  queue unpaged at 25 (`MediaShareApi.kt:73-84`).
- `PipelinesScreen.kt:873-965` OBS/VTS fields free text though `obs/scenes`, `obs/inputs`, `vts/inventory`
  exist. `SoundClipOverlayNotifierAdapter.cs:34-38` passes null handle → `stop_sound` by handle never
  matches. Assets are an island (no picker anywhere; `AssetsScreen.kt:279` copy-URL); delete has no
  used-by guard; limits invisible (8 MB / 10 MB / types); `AssetsApi.kt:43` take=200 drops `hasMore`.
- `SoundController.kt:57-74` upload fixed volume 80, no trigger/cooldown/floor; no clip replace; dead
  `POST sound-clips/{id}/preview`. OBS page ignores OBS's own events (`ObsController.kt:123-129`); exposes
  5 of ~20 verbs; bridge failures → "offline"; `ObsScreen.kt:238-242` edits reset on save. VTS: no
  probe/bridge status (`VtsController.cs`), stored status shown as live; inventory failure → "locked";
  parameter/tint control has no screen; endpoint unprefilled/unvalidated; hardcoded English error
  (`ObsController.kt:260`, `VtsController.kt:177`).

### E3. Code scripts · dev platform · webhooks · custom data · automation · federation
- `OutboundWebhookDispatcher.cs:277` backoff `30×2^(n-1)` uncapped/no jitter (attempt 20 ≈ 182 days);
  `:144,63-64` delivery runs inline on the event-bus thread; `OutboundWebhookAutoDisabledEvent` +
  `AttemptedEvent` zero consumers; `WebhookRetryProcessor.cs:43-47` ignores Result (orphan hot row).
  UI: `WebhooksScreen.kt:1259-1264` no `NextRetryAt`; `:1212` failure → "no deliveries"; `:1211` no
  refresh/paging/replay (body stored for it).
- `CustomDataPollService.cs:143-223` every failure log-only; entity has no LastError/attempt/counter;
  `:164-173` non-allowlisted host silently never polls; no backoff/auto-disable. UI
  `CustomEventsScreen.kt:826-837` field map parsed by string split (silently empties); `:642-648,622-627`
  raw JSON/URL. `CustomDataSource.InboundWebhookEndpointId` dead column.
- Stream Deck: 23 `music-*` actions, no run-pipeline/run-command although `ListPipelinesAsync`/
  `ListCommandsAsync` exist to back a picker. Federation: opt-in `OptInType`/`Direction` unvalidated
  (`FederationOptInService.cs:47-79`); UI `peerId` + `capability` free text, `Direction` never collected.
- Code scripts: capability model invisible (`ScriptCapabilityBroker.cs:32-65` catalogue never shown; one
  denial named at run time `JintScriptExecutor.cs:316`); capabilities inferred by regex (`:200-248`);
  `fetchSdkTypes` failure → "" (no autocomplete, silently); desktop editor = plain JTextArea; create dialog
  blank, no templates; no reverse "used by"; test-run can't set the triggering user; no execution
  history; raw enum strings; `ScriptHostBridge.cs:96` unwired capability returns null.

### E4. Supporters · billing · bundles · pick lists · decoration · pronouns · engagement
- Supporters: 11 adapters shipped, **1 reachable** (`SupportersScreen.kt:677-678` hardcoded Ko-fi);
  capabilities never exposed (no `GET /supporters/sources`); one "secret" field for every mode;
  `Status="error"` rendered "Idle" (`:430-437`); status never resets (`SupporterIngestService.cs:124`);
  `SupporterUserId=null` always → economy rewards never fire (`:110`, `SupporterEconomyRewardHandler.cs:50`),
  and `Units:1` regardless of amount; dedup race on unique index; Patreon/Treatstream dedup key omits event
  type; no source filter; no test/simulate; every ingest failure log-only.
- Billing: Usage panel shows "0 of 100" for count-capped keys (only `sandbox_exec_ms` is metered;
  `SettingsScreen.kt:1916-1936`); raw keys + literal `-1`; `UsageQuotaExceededEvent`/`SubscriptionTierChangedEvent`
  no consumers; `free` tier seeds zero limits (uncapped); downgrade immediate, no period-end choice.
- Bundles: export offers 4 of 12 types (`BundlesScreen.kt:307-310`); "nothing to export" computed from
  those 4; type filter free text (`:634-639`); version unvalidated; tags CSV; no update/re-install path.
- Pick lists: `PickListService.cs:289` repeats (no anti-repeat window); items bare strings (no weight/
  enable); whole-list replace with no concurrency check; one-row-at-a-time editing; no tier key.
- Decoration/pronouns/engagement: no chat-decoration settings surface (5 feature toggles only; 60 s
  hot-path lag unsignalled; HTML fragments boolean-only); pronouns have no channel-level surface;
  engagement milestones CSV, no watch-time config, one global cooldown, malformed milestones silently
  reset, no engagement page.

### E5. Desktop app · deploy · updates
- Desktop: no rescan; mDNS errors to stderr; desktop session expiry unhandled; window state not
  persisted; no app icon, hardcoded package version; macOS data dir wrong.
- Updates: no update check, no rollback (migrations forward-only, no pre-migration snapshot), no backup
  verb in deploy scripts, no prebuilt binaries; `/health/version` always 1.0.0.0 (no stamping);
  `/health/ready` ignores migrations + EventSub and reports Degraded as 200; CI image freshness unverified
  under the no-push rule; `latest` only, no versioned tags; dev Postgres password default survives in old
  `.env`.
- Self-host exe: firewall prompt from a windowless WinExe undocumented; tray Windows-only (no stop/
  indicator on Linux/macOS); tray "Open app" path never populated; log path undocumented, no size cap.
- Nothing emits the saas-restriction notice at boot in saas mode (`docker-compose.yml` and
  `.env.example` carry the marker).

### E6. Cross-cutting — security · i18n · a11y · perf · tests · contract
- Security: bearer validation hardcodes HS256 while the token service supports RS/ES (`Program.cs:256-265`)
  and no `ValidAlgorithms`; **7 controllers bypass `BaseController`** (no rate limit, no `[ApiController]`):
  `DiscordInteractionsController`, `InboundWebhookController`, `OAuthRelayController`, `OverlayHost`/
  `OverlaySdk`/`OverlayVueRuntime`/`ObsBridgeHost`; access tokens 60 min with `sid` never checked
  (logout/impersonation-end don't revoke); `AuthController.cs:552` refresh token in URL fragment;
  `:1079` custody decided by `?client=` query; `SameSite=Lax` is the only CSRF defence; no CSP/HSTS;
  `ENCRYPTION_KEY` rotation silently blanks secrets (`SystemCredentialsProvider.cs:50`); keep the
  HtmlSanitizer/AngleSharp CVE pins.
- i18n: en/nl key parity holds, zero drift; 47 hardcoded `label=`/`placeholder=`/`contentDescription=`
  literals; no locale date/number formatter. A11y: Esc closes ~2 of 383 dialogs; 17 null
  contentDescriptions. Perf: `primaryChannel()` N+1 (41 sites); hub reconnect no jitter;
  no Wasm optimize step. Tests: E2E = 2 facts, env-gated, no in-process host; coverage inverted
  (Infra 3074 vs Application 48 / Domain 46). Contract: 0 typed `ProducesResponseType<T>` → 157/617
  operations with no response schema; 633 routes vs 617 in snapshot; 1 of 93 controllers contract-tested.

What must change (Part E): slices S098–S113 in `SHORTCOMINGS-EXECUTION-PLAN.md`.

---

## Remediation order (on top of the two existing plans)

Severity first, then "unblocks the most":

1. **B4 music queue lifetime** (scoped service holding the queue) + A2 Spotify visibility — song
   requests are currently fictional; one-line DI fix + error surfacing.
2. **B7 runtime**: EventSub zero-delay reconnect, reconnect-drops-broadcaster-sessions, revocation
   handler, four no-backoff workers, SQLite WAL, refresh lock. All small, all silent-failure class.
3. **A1 + stability F4**: pipeline truthfulness (PartiallyFailed + invoker reply) and the raid preset.
4. **TTS slice = A3 + A4 + A5**: system TTS surface with audio queue; voice lookup/override fixes;
   segment action + spec amendment.
5. **Form infrastructure = A6 item 5 + A7 + widget-plan item 7**: backend action field-schema +
   resource-picker field kinds + helper registry/endpoint + shared "All helpers" dialog. Everything in
   B1/B2/B3 marked "raw text where a picker belongs" rides on this.
6. **A6 Discord**: rule editor pickers, offline/hype-train triggers, richer action, live-role sync.
7. **B1 dead config + stale cache** (prefix/match modes, overlay response type, Pipeline.IsEnabled,
   pipeline-update invalidation) with stability F3.
8. **B3 moderation reach**: chat-filters screen, AutoMod settings + held queue, mod add/remove, clear
   chat, timeout-duration parsing (the accidental permanent ban), reason fields.
9. **B2**: reward lifecycle hub events + Response field; catalog item full form + edit; game
   settlement refund; giveaway eligibility/weighting/auto-close.
10. **B5**: per-widget tokens + staged rotation; test button; preview; last-seen; settings form by
    schema-availability; picker field types.
11. **B6**: auto-join semantics, channel-bot device flow, hub-state indicator, notification centre +
    Home first-run, IA reconciliation, copy fixes.
12. Everything else in B1–B7 opportunistically, batched by file.

---

<!-- merged-from: design/usability-inventory-2026-09-24-audit-scope-and-plan.md | last change 2026-10-01 -->

# Usability + stability inventory — 2026-09-24 (**V**·A1–A6, B1–B8, C)

Owner ask (2026-09-24): "inventorize the bot and find every surface that is unfinished or half
broken … recreate the list of todo's in a way that the bot will actually be usable by anyone."

Method: 11 non-overlapping read-only lanes over the real user flows, five lenses each (raw text where a
control belongs · backend not exposed · undiscoverable · feedback gaps · stability). Every claim that
would mean "the whole platform is broken" was re-read at the cited lines by the orchestrator and is
marked **VERIFIED**; the rest is lane-reported at `file:line`. Nothing already open in
`SHORTCOMINGS-EXECUTION-PLAN.md`, `usability-shortcomings-audit-scope-and-plan.md`,
`stability-audit-scope-and-plan.md` or `widget-quality-audit-scope-and-plan.md` is repeated here.

Paths: `app/` = `app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/`; `srv/` = `server/src/`.

Live ground truth pulled from the box (192.168.2.60, 2026-09-24):
- 25 channel rows; **17 are moderator-mode tenants with `IsOnboarded=false`** (created by a moderator
  entering them; the owner's own login will never activate them — A2.1). `anda_six` IS onboarded.
- **Only `anda_six` has a `PlatformConnections` row.** Every other onboarded channel (owner, qtkitte…)
  has zero, so D1 "one channel, many platforms" has nothing to attach to (B6.1).
- qtkitte's Spotify connection: 429 every ~6s for two days, `ConsecutiveFailureCount = 0` — the 429 is
  recorded as "nothing playing", never as a failure (B5.1). Both channels use distinct client ids.
- Helix `POST eventsub/subscriptions → 403` logged 10–20×/s continuously (B7.1).

---

## Part A — owner-reported items

### V-A1 · Impersonation ("act as") keeps the admin's own channel

Owner rule 2026-09-26 (widens this slice): while acting, the ONLY trace of the admin is the Exit button.
Everything else is the target's, no exceptions: channel list and selection, role and gating, navigation (no
admin plane unless the target is an admin), profile menu name and avatar, accent colour (target's chat
colour), home, data, hub feed, saved routes and last-channel, reauth prompts, inbox items.
Done-when: act as a user who does NOT moderate the admin's channel → their channel list, home, hub feed
and role render; Exit revokes the grant (server row + `ImpersonationEndedEvent`), admin lands back on
Admin with their own channel; a UI test asserts `X-Channel-Id` changes on begin and end.

Owed: the live proof on the dev box (act as a non-moderator of the admin's channel, then Exit). The header
test is `ActAsChannelHeaderTest` (jvmTest); the server Exit proof is `ActAsIdentitySwapTests`.

### V-A2 · Supporting another streamer's channel (moderator-of-many)

**A2.1 VERIFIED — un-onboarded moderator-mode tenants never activate.** `ChannelService.cs:593` creates
the tenant with `IsOnboarded=false` when a moderator enters it; the owner's later login
(`AuthService.cs:363-382`) reuses the row and never flips it (PlatformConnection is only written when
`isNewChannel`, :388). `BotLifecycleService.cs:194-201` then excludes it from the working set and
unsubscribes EventSub. 17 live rows are in this state. Fix: on owner login landing on an un-onboarded
tenant, promote it (IsOnboarded, BotJoinedAt, PlatformConnection). Also backfill the 17 rows.

Lane-reported, same slice family (**V-A2**):
- `PermissionChangedEvent` is never published (Domain/Identity/Events/PermissionChangedEvent.cs:15);
  `ManagementRoleChangedEvent`/`PermitGranted`/`PermitRevoked` have no handler → the shell's live
  re-resolve (ShellScreen.kt:380) is dead; mod grants/demotes stay stale until reload.
- `channel.moderator.remove` only logs (RoleBroadcastHandlers.cs:170-220); no grant on `.add`; a
  de-modded user keeps Moderator up to 10 min or forever if the channel token is dead.
- The client sends `JoinChannel` without an invocationId, so a denial is silent
  (DashboardHubClient.kt:431-432).
- Roster (`ChannelService.cs:201-228`) is built from ownership + legacy ChannelModerators + Twitch,
  never `ChannelMemberships`; role label hardcoded broadcaster/moderator; goes through the tenant
  filter (:203) so the roster differs by active channel.
- `EnterModeratedChannel` (ChannelsController.cs:284-291) overwrites Editor/LeadModerator with
  Moderator; entering is gated by `dashboard:read` on the *current* channel (:225); failures collapse
  to null in `ChannelSwitcherController.kt:105`.
- Gate-1/Gate-2 denials return an empty 403 (ActionAuthorizationHandler.cs:41-46,
  TenantResolutionMiddleware.cs:116) → the client can only say "no permission".
- `ChannelSummaryDto` has no onboarded/bot-installed flag (ChannelDtos.cs:38-49) → moderator-mode
  tenants show the full sidebar with inert pages.
- Every `GET /channels` makes a live Helix call + membership writes; `primaryChannel()` is called from
  47 files per navigation (ChannelsController.cs:84-99, ChannelsApi.kt:77); only the first 100
  moderated channels are read (:88,184,246); Helix failure → empty list, no reason.
- `EnsureModeratedTenantAsync` (ChannelService.cs:576-581) returns soft-deleted/suspended tenants.

### V-A3 · Viewer usability

Lane-reported (**V-A3**), security first:
- Dashboard + public song request skip the min-trust gate and requester id
  (MusicController.cs:171-196, PublicSongRequestController.cs:93-97, MusicService.cs:517-524); the
  public page keys per-user limits on the typed name.
- Viewer landing page calls `/dashboard/{id}/stats` (needs Moderator) → 403 text as the home page
  (ParticipantController.kt:129). Leaderboards page first calls `leaderboards/configs` (Moderator).
- Leaderboard rows: `DisplayName` = raw Twitch numeric id (EconomyLeaderboardService.cs:148-203);
  client reads `points/userId` but server sends `value/subjectUserId` → every row 0 (EconomyApi.kt:602-609).
- `WatchHours`/`CommandsUsed` always 0 (UserService.cs:303-307) — fake tiles.
- Now Playing badges hardcode 1/3/5 and a "Sub lane" that does not exist (NowPlayingScreen.kt:149).
- Transfer-to is free text expecting a GUID (PointsAndStoreScreen.kt:158).
- Games show internal keys; 18+ consent has no viewer UI so 18+ games always fail (GameService.cs:214-217).
- Store: Buy enabled over balance, no confirm, `inputArgs=null`, no purchases/ledger for self.
- Chat: giveaway keyword entry never replies (GiveawayKeywordListener.cs:108-118); cooldown reply
  has no time left (ChatMessageHandler.cs:749-755); no built-in points command; `!sr` gives no
  position; `!queue` shows 5 with no "yours"; viewer replies not localised (BuiltinResponseComposer
  has no language parameter).
- The shared `/sr/@name` / `/sr/{token}` links lead nowhere — no route serves them
  (SongRequestsController.kt:106-110, Program.cs:1010 fallback). Tracker line 1193 is wrong; the
  page is still unbuilt.
- Participant nav ignores which features the channel enabled (ParticipantNav.kt:84-85).

### V-A4 · Twitch scopes are asked for too late — VERIFIED

Owner: "it constantly fires off an error about not having a permission on Twitch and requiring me to
reauth … it needs to require it when being enabled so it's there when needed."

Current state: `FeatureService.ToggleFeatureAsync` (srv/NomNomzBot.Infrastructure/Platform/
FeatureService.cs:176-224) flips `IsEnabled` and stores `RequiredScopes` as metadata only — nothing
compares them to the granted set. The scope is first discovered when a Helix call fails:
`TwitchHelixTransport.cs:389-391` publishes `TwitchHelixReauthRequiredEvent` on EVERY 401 (Twitch
answers 401 for a missing scope), and `MissingScopeRecordingHandler` only records when a scope name
was parsed. So the dashboard shows a "reconnect Twitch" prompt at use time, on every use, with no
scope named, and re-connecting with the same scope set fixes nothing.
`FeaturesScreen.kt:205-226` shows "Re-grant" even when nothing is missing and runs the global
reconnect (B1).

What must change (**V-A4**, one slice):
1. Enabling a feature = a scope check first: compare `RequiredScopes` against the connection's granted
   scopes; if missing, return a typed `SCOPES_REQUIRED` result with the exact list and do NOT flip the
   flag; the client opens the additive re-grant (device code with only the missing scopes) and flips
   on success. Same check on enabling a command/pipeline action tagged `[RequiresTwitchScope]`.
2. A 401/403 from Helix maps to `missing_scope` only when the body says so; other 401s are token
   death. Both carry the scope name (fix the parser, B7.1) and are recorded once per channel+scope,
   not on every call.
3. The reauth prompt is replaced by the action-required item that names the feature and the scope,
   with one "Grant" button; it is dismissed automatically when the scope arrives.
4. On login, diff granted vs required-by-enabled-features and raise the same item, so a scope added to
   a Helix method by a later release is asked for once, up front.

Done-when: enable a feature whose scope is missing → the toggle stays off and the grant flow opens
with the missing scope; grant → toggle on; no Helix call ever raises a "reconnect" for a scope; a
test proves `ToggleFeatureAsync` refuses without the scope and accepts with it.

### V-A5 · Links the bot hands out that lead nowhere

Owner: "links listed for a streamer channel and song request page do not answer, there are
probably more."

Current state (grounded): the only outbound public links the dashboard builds are
`{origin}/sr/@{login}` and `{origin}/sr/{token}` (app/feature/songrequests/state/
SongRequestsController.kt:106-110, 266-272). No app route and no server controller serves `/sr`
(public controllers: `overlay`, `oauth-relay`, `obs-bridge`, `voice-listener`). Because
`Program.cs:1010` is an SPA fallback, ANY unknown path answers with the full dashboard instead of a
404 — so a dead link never looks dead to a test, it just lands the viewer on the login screen. The
"streamer channel" link the owner saw was not found by grep in app or server; it must be located in
the rendered client (Part C slice 26 starts by clicking every link on every screen).

What must change (**V-A5**): build the public `/sr/@login` page (A3 already lists it) on the
`PublicSongRequestController` endpoints; add a public channel page route or remove the link; and add a
test that walks every URL the app or a chat reply constructs and asserts a non-fallback route serves
it (the SPA fallback must not answer for `/sr/*` or any documented public path).

### V-A6 · No hoops: every form creates its related things in place — standing rule

Owner: "forms, modals and all user input need to be accessible and user friendly … never open
something to find out you need to exit and navigate away to add something related first."

This binds every slice from now on, alongside S-CONSEQ: **a picker for a related object always
offers "create new" inline**, saves it, and selects it — the operator never leaves the form. Concrete
instances the lanes found, all owed under this rule:
- Command / trigger / timer / event response / reward / custom event → bind pipeline: only picks an
  existing pipeline (PipelineBindPicker); no inline "new pipeline from this trigger".
- Pipeline step → sound clip, asset, reward, Discord channel/role, OBS scene, VTS model, game:
  raw text or an existing-only picker (B2.6/B2.7).
- Alerts / widgets → sound or image: must be uploaded on Assets first (B6).
- Giveaway → currency cost, Store item → pipeline, Reward → pipeline: existing-only.
- Roles → permit a viewer, Moderation → add moderator: raw id / existing-only (B4).
- Discord notification rule → guild must be connected on another page; live role has no UI at all (B8).
- Song request block-list → raw URI (B5); manual add → typed viewer name.
- Wizard review step drops what you typed on web (B1.2); dialogs close before the result (B1, B4).
Slice family **V-A6**: one shared "create inline" affordance on the picker primitive (frontend Phase 3
form infrastructure), then each picker above adopts it. Done-when: from any form, the related object
can be created without leaving, and the form's own draft survives the detour.

---

## Part B — by area (new findings only)

### B1 · Shell, navigation, settings, onboarding
- Browser Back logs the operator out on the first shell entry (App.kt:182-186, RouteStore.wasmJs.kt:71-72).
- Coerced routes push history → Back loops, no "no access" notice (ShellScreen.kt:349-350).
- Setup nav group toggle needs two clicks, never auto-expands, not persisted (ShellScreen.kt:840-844).
- BYOC card: `configured` reads "secret present" (TwitchAppCredentialsController.kt:111); card shown to
  every broadcaster but 403s on SaaS; no revert-to-shared (IntegrationsScreen.kt:321).
- Home dialogs (title, prediction, raid, commercial) close before the result (HomeScreen.kt:523-581);
  same in Roles (RolesScreen.kt:343-389). Permission matrix shows raw action keys (:1186, :898, :1240).
- Connect retry flashes the sign-in screen (ConnectController.kt:669); Unreachable has no sign-out;
  access state not reset on logout (ShellAccessController.kt:53); channel-list error hides the header
  (ShellScreen.kt:875); compact chip shows user name not channel (:425); language menus don't mark
  current; timezone/locale free text (SettingsScreen.kt:1069-1084); StreamElements import has no UI
  (ImportController.cs:45); Features re-grant shows when nothing missing, toggle not locked, no
  "Configure" link (FeaturesScreen.kt:205-236); review step English (SetupWizardScreen.kt:463);
  hardcoded strings (list in lane); wizard state lost on reload; spec drift on Event Responses/Alerts
  placement and Commands floor (ShellNav.kt:253,291,246 vs frontend-ia.md).

### B2 · Automation authoring (commands, pipelines, triggers, timers, events, scripts)
- **VERIFIED** Typed values silently become defaults: client sends untyped params as strings
  (PipelinesApi.kt:376-399), `GetInt`/`GetBool` return the default for a string
  (ActionDefinition.cs:35-57). Affects shoutout tts/cooldown, raid window, stop_sound all, VTS tint,
  OBS duration — and re-saving an existing pipeline.
- Editor throws away backend kind/Options/Required (PipelineCatalogue.kt:788-804); 36 actions fall to
  a blank key/value editor; no Number field kind (PipelinesScreen.kt:2552-2694); `var_compare` hint vs
  engine `comparison` (PipelineCatalogue.kt:729); `ResourceId` has no resource type so OBS/VTS/game/
  discord/role fields are raw text; option providers for DiscordChannel/Role/Reward/Asset have no
  field using them; `POST pipelines/validate` never called; template helper omits step-produced vars.
- Commands: `UserCooldownSeconds` never enforced (ChannelRegistry.cs:511-512); regex not
  compile-checked on save, no tester, no capture groups (CommandService.cs:83-97; ChatMessageHandler.cs:611);
  missing/disabled pipeline → silent no-reply (ChatMessageHandler.cs:416-487); PipelineId cannot be cleared.
- Triggers: permission uses badges only (ChatMessageHandler.cs:1048-1073); overlap order random, no
  priority; disabled pipeline still runs (ChannelRegistry.cs:354-363).
- Timers: "live" = bot connected, no stream-online option (TimerService.cs:103-104); min-chat-lines
  baseline in memory (:167-170).
- Event responses: poll/prediction/hype_train/goal/charity/channel.update/vip/shoutout.receive are
  subscribed but have no trigger (BotLifecycleService.cs:52-108 vs EventResponsePresetCatalog.cs).
- Custom events cannot bind a pipeline (CustomDataTriggerHandler.cs:51-62, no bind UI). Voice triggers
  only feed widgets (VoiceTriggerWidgetEventHandler.cs:36).
- Code scripts: Save & Compile publishes immediately; test runs the published version
  (CodeScriptsController.kt:46-49). No "it fired / failed" feedback for triggers/timers/responses.

### B3 · Rewards, economy, games, giveaways, quotes, polls
- **VERIFIED** Catalog purchase takes the currency and runs nothing: no handler for
  `CatalogItemPurchasedEvent` (CatalogService.cs:399-413).
- **VERIFIED** Watch-time earning never pays: `ApplyWatchTimeBatchAsync` has no caller
  (CurrencyEarningService.cs:170) while onboarding seeds an enabled watch-time rule.
- **VERIFIED** Chat earning uses role scale 0/1/2/3/5 while rules store 0/2/4/10/40
  (ChatEarningHandler.cs:83-95) → sub-only rules pay VIPs, mod rules never pay.
- Economy leaderboard: wrong client model + raw ids (see A3); gift-sub/resub earn nothing
  (EngagementEarningHandler.cs:32-35); no live-only or tier multiplier (BonusConfig dropped).
- Games: default seeding all-or-nothing so pre-07-17 channels lack drop_game/raffle/heist/crash
  (GameService.cs:91-96); `WinChancePercent ?? 0` → duel/play_game always lose (:303-307); HouseEdge
  never read; 18+ consent has no grant UI (GamesController.cs:131-149).
- Giveaways: `GiveawayDrawnEvent`/`GiveawayOpenedEvent` have no handler — chat never told keyword or
  winner (GiveawayService.cs:482-493); no live updates; first-100 entries only.
- Rewards: Fulfil/Refund shown for unowned rewards (RewardsScreen.kt:789-807); pipeline throw leaves
  redemption unfulfilled with no refund (RewardRedeemedHandler.cs:243-250); automatic-reward
  redemption translator missing (AutomaticRewardRedeemedEvent never published); queue first-25 only.
- Chat polls close only on next vote/list (ChatPollService.cs:255-269); Home card polls every 4s
  forever (ChatPollsCard.kt:73-78); no poll events.
- Unconsumed: JarGoalReached, QuoteAdded, GamePlayed, SavingsJarInviteSent. Jar-scope leaderboards
  always empty; `CaptureSnapshotAsync` never called. No chat !buy/!shop/!jar. Quotes: no chat search,
  game free text. Hardcoded English in GameBuiltins/QuoteBuiltin/EconomyController/ScheduleController.

### B4 · Moderation, chat, community, analytics, home
- **VERIFIED** Bot AutoMod link/caps filters never fire: dashboard saves `link_filter`/`caps_filter`
  with `whitelist`/`maxEmotes` (ModerationService.cs:690-827); enforcer reads `links`/`caps` with
  `allowed_domains`/`max_emotes` (AutoModerationHandler.cs:102-286).
- Bans list reads the local `community/bans` table, not Helix; chat/ladder/Twitch bans never appear;
  unban never removes the row; Helix `GET moderation/bans` has zero callers (ModerationApi.kt:374).
- Profile ban/unban bypass ModerationService (no mod-log, no attribution, broadcaster token)
  (CommunityController.cs:861-966).
- User card only opens from a banned-user row (ModerationScreen.kt:649,2041); two separate
  moderator-notes stores; chat timeout always 600s (ChatScreen.kt:273,777); custom duration null→600s;
  empty feed hides chat-mode + Shield toggles (ChatController.kt:118); slow-mode/followers/unique/
  non-mod delay not editable, slow-mode on sends 0 (ChatScreen.kt:1302-1329); emotes/shield re-fetched
  every reload; network-ban per-channel results hidden; delete fallback reports success blindly
  (ChatController.cs:448-451); history rows lack reply parent and paints; zero-width emotes not
  overlaid, wide emotes squashed (ChatMessageFragments.kt:56-63); emote catalogue ignores sender.
- Home feed: server returns 20 of 40 then client drops engagement/supporter/hype/poll/prediction/
  unban/raid.out/sub.end (HomeController.kt:66-78); a gift bomb is double-counted in analytics
  (ChannelAnalyticsDailyProjection.cs:120-125); failed follower/sub count shows 0
  (DashboardController.cs:112,125); raid search only past chatters.
- Analytics: fixed 30d UTC, no range/metric picker (AnalyticsController.kt:83-384).
- AutoMod levels free-text digits (TrustAutomationSection.kt:771-852); spam controls with missing copy
  silently dropped, min/max never shown (SpamDefenseSection.kt:97-191); mod-log rows raw
  (ModerationScreen.kt:3343); profile raw enums/ISO (ViewerProfileScreen.kt:470-819); trust picker
  writes a key nothing enforces (CommunityController.cs:820-852); moderators added by raw Twitch id
  (ModerationScreen.kt:3165); deny sends null note; announcement colour selection invisible
  (ChatScreen.kt:1407-1411). Never called: community/stats, moderation/bans GET/DELETE.

### B5 · Music, TTS, sound, media share, VTS, OBS
- The Spotify token refresh POST never sets `SpotifyRequestTags` → it shares the `Guid.Empty`
  partition (SpotifyMusicProvider.cs:1616).
- `ChannelSpotifyCredentialsService.SetAsync` swaps client id without invalidating a connection minted
  under another app (Integrations/ChannelSpotifyCredentialsService.cs:48-87).
- anda_six wrong-track/wrong-requester: no clean swap path found; matches the S-SR-STALE signature;
  the instrumentation the tracker asks for is still missing (`SearchAsync` logs nothing on success,
  "Queued track" logs no query/message id). Real races: in-flight check not atomic with push
  (MusicService.cs:756-834, two `!sr` in one tick both push; pushes the NEW entry not the head);
  `RemoveThrough` drops everything ahead of the started track (SongRequestQueueReconciler.cs:68);
  remove/promote/ban/!wrongsong act on stale list positions (MusicService.cs:1248-1357,
  SongWrongAction.cs:75-131); search has no `market=from_token` (SpotifyMusicProvider.cs:312-313).
- Duplicate reply always says "someone" (MusicService.cs:1951-2002); `RequesterUserId` hardcoded null
  (:713) and Cost/RequesterUserId not persisted (SongRequestQueuePersistence.cs:116-130); no explicit
  toggle, trust score unused by SR; `MusicQueueItem` has no in-flight flag; manual add requires typing
  a viewer name; block needs raw URI; Premium/rate-limited state never shown (MusicScreen.kt:464).
- TTS: default voice + Azure region raw text (TtsScreen.kt:2049,2174,1383); overlay test/skip/pause
  return 200 with no presence check (TtsConfigController.cs:100-191).
- Media share: non-numeric → 0 (MediaShareScreen.kt:495-498); cost charged before save, no refund;
  queue count not atomic (MediaShareService.cs:119-182).
- VTS model/expression are Text (VtsActions.cs:131,193).

### B6 · Widgets, overlays, alerts, bundles, assets
- **VERIFIED** Alerts fire twice: the SDK's `Event` case feeds the generic overlay stream (payload a
  JSON string) into the same handlers as `WidgetEvent` (OverlaySdkController.cs:375,
  OverlayAlertBroadcast.cs:65-69) → second copy renders "Someone / 0 bits".
- **VERIFIED** Widget settings never reach OBS: `SendSettingsChangedAsync` has zero callers
  (WidgetNotifier.cs:97).
- Alert queue: queued-with-no-overlay stays queued forever, no drain/skip/replay/pause
  (AlertQueueService.cs:97-109); every event kind enters the 100-cap queue (OverlayAlertBroadcast.cs:74);
  replay capture polluted by progress/test events (WidgetAlertHandlers.cs:96); pushes to a disabled
  alerts widget.
- `JintVueSfcCompiler.cs:90,143`: `Rent()` outside try → semaphore leak → every compile hangs after 2 failures.
- Test button: samples use the old shape (WidgetTestEventController.cs:163-195) → "Someone gifted 1
  sub / 0 viewers"; no widgetId → fires at every widget, presence counted across widgets.
- Alerts page: no Test, no OBS URL, one-shot load, raw kinds, cap 5. `OverlayUrl` from
  EventResponsesController/TtsConfigController lacks the origin rewrite (loopback URL).
- `voice_trigger` offered but not in default subscriptions; no alert card for hype_train/shoutout/vip/
  mod; one template for all events, hardcoded English; `event_response` type has no consumer.
- Host page compares widgetId as raw Guid so ULID shows "not live" (OverlayHostController.cs:73-75);
  CSP blocks Google Fonts and self-hosted fonts (:144,150); vanilla page has no CSP.
- Schema raw text: resetCadence, provider, rewards JSON, countdown ISO, custom_data source, colours JSON
  (WidgetSettingsSchemaProvider.cs:115-230). Editor has no dirty check (editor.js:1204,1259).
- Bundles: export takes max VersionNumber not ActiveVersionId, drops FilesJson
  (BundleExportService.cs:297-300); import ignores `CompileAsync` Result (BundleImportService.cs:931);
  UI exports 4 of 10 supported kinds.
- Assets: no video/font formats (ChannelAssetService.cs:116-119); name = filename stem, silent replace
  can change kind; no paging; used-by check scans dead versions and misses Settings/event responses.
- **B6.1** (from live data) only one channel has a `PlatformConnections` row — the D1 attach flow has
  no base row for existing channels; backfill + write on every login, not only on create.

### B7 · Runtime stability
- EventSub 403-storm follow-ups (root cause fixed): every token refresh re-subscribes the whole topic set
  inline (EventSubResubscribeOnTokenRefreshedHandler.cs:57); every non-2xx Helix response logs Warning
  (TwitchHelixTransport.cs:393).
- **VERIFIED** Blue/green tug-of-war: `BotLifecycleService` and `SubscribeAsync → EnsureSessionAsync`
  are not gated on leadership; the losing colour's welcome runs `CleanupOwnerStaleSubsAsync`
  (:1123-1150) which deletes any row whose `SessionId != mine` — the leader's live subscriptions.
- No lease: MusicStatePolling (double Spotify budget, both colours can push the same SR),
  YouTubeLiveChatPollWorker (double-answers), StreamStatusPolling (double journal), token refresh
  sweeps (in-process gate only), Kick/reconcile workers. Conversely ChannelRegistryBootstrap and
  SongRequestQueueRestore ARE leased but guard per-process state → the loser never restores.
- Polly telemetry: no `SeverityProvider`, no Serilog override → every retry/timeout logs WRN/ERR with
  stack traces (ResiliencePolicies.cs, appsettings.json:4-10).
- `EventSubConnectedEventHandler` clears needs_reauth on any welcome (a WS open needs no token) →
  status oscillates. YouTube token provider has no needs_reauth short-circuit; all providers count
  5xx/429 toward the 3-strike. `DECRYPT_FAILED` leaves the connection Connected
  (IntegrationTokenVault.cs:369-375).
- `TenantAccessGrantExpiryService.cs:49-63` delay inside try → hot-spin on error.
- Handled-never-published: `PermissionChangedEvent`, `MessageAutoModdedEvent`. Advisory-lock lease has
  no keepalive (PostgresRunOnceGuard.cs).

### B8 · Integrations, Discord, webhooks, federation, platform admin
- **VERIFIED** Integrations bot row hits the platform bot endpoints: status needs IamManage → 403 →
  "not connected" for every streamer; Disconnect = `DELETE auth/twitch/bot`, the deployment-wide bot
  (BotAuthApi.kt:95-98, AuthController.cs:1307,1339; channel endpoints exist at ChannelBotController.cs:217-233).
- BYOC for YouTube/Discord/Kick writes the deployment slot (SystemController.cs:396-460): 403 for
  streamers, silent global swap for admins; no validation; only Spotify has a per-channel endpoint.
- Client `SystemChecks` lacks `youtube` → YouTube connect always dead-ends (SystemDtos.kt:35-40).
- Federation page visible to every broadcaster but needs AuditRead; gateway/signer have no callers;
  six events have no consumer.
- Twitch itself is absent from the status list (OAuthProviderRegistry.cs:31-40) → a revoked login
  never shows, inbox item lands on a page with no row; Patreon/Shopify/TreatStream same.
- Discord live-role config has no create endpoint or UI (DiscordLiveRoleService.cs:48); "server
  consent" is a typed, unverified Discord user id (DiscordScreen.kt:1542-1548); card says Connected
  with `NeedsReauth=false` hardcoded (IntegrationOAuthService.cs:458-468); no real test send; guild
  events unconsumed.
- YouTube missing-permission/quota only logs, never needs_reauth (YouTubeLiveChatPollWorker.cs:229-242).
  `IntegrationNeedsReauthEvent` has no consumer; `expired` status never written.
- Granted-vs-needed scopes dropped by the client (IntegrationsController.kt:661-668) → re-grant only
  exists for Twitch; declined re-grant closes silently (:626-635).
- Admin: quota overrides, remigrate, erase, export, rotate-encryption-key have no UI
  (PlatformAdminController.cs:235-361, AdminController.cs:367); tenant ids typed by hand
  (AdminScreen.kt:1581,1607, AdminEntitlementGrantSection.kt:89,226); Promote picker limited to the
  loaded page (AdminIamTab.kt:373); Providers tab lists twitter/spotify slots nothing reads.
- Webhooks: rejected inbound not stored (InboundWebhookDispatcher.cs:182); ingest URL no copy, event
  route free text; outbound rows lack last delivery/failure; auto-disable never reaches the inbox.
- EventSub reconcile report discarded (IntegrationsScreen.kt:387); subscription rows never show
  Twitch's own status. Inbox titles built around raw provider keys (ActionRequiredInboxService.cs:228-232).

---

## Part C — merged remediation order

Rule: severity first, then what unblocks the most, generic infrastructure before per-screen fixes.
Owner priority stays streamer → moderator-of-many → viewer, but P0 security and "silently never
worked" beat everything. Each line is one slice; delete it from Part C when its Done-when is proven.

**Tier 0 — security and data-integrity (this week)**
- V-A3 song-request min-trust gate: the dashboard and public request paths pass no
  `requesterRoleLevel`, so `MusicService.cs:517-524` skips the gate and the requester id
  (MusicController.cs:171-196, PublicSongRequestController.cs:93-97); the public page keys per-user
  limits on the typed name.
- Note: the legacy channel-wide overlay token is still accepted as a fallback in
  `WidgetService.ResolveOverlayTokenScopeAsync` (WidgetService.cs:1601-1635).

**Tier 1 — the live bot misbehaves (runtime, before any more UI)**
8. V-B7.2 leadership gates on BotLifecycle/Subscribe/EnsureSession; drop lease on per-process restores;
   lease MusicStatePolling + YouTube poll + StreamStatus + token sweeps.
11. V-B7.5 needs_reauth truth: clear only on an authenticated success; only invalid_grant counts;
    YouTube short-circuit; `DECRYPT_FAILED` → distinct status + inbox item.
11b. V-A4 scopes required at enable time, not at use time; 401 ≠ reauth unless the token is dead.
12. V-A2.1 promote un-onboarded tenant on owner login + backfill 17 rows; V-B6.1 PlatformConnection
    written on every login + backfill.

**Tier 1b — admin plane + authoring (owner priority 2026-09-26)**
Owner bump 2026-09-26: the ADMIN DASHBOARD goes first. Order of dispatch from now on (T1b-A0…T1b-A8
are the Tier 1b items below, V-A1…V-A6 the Part A slices): in-flight work (T1b-A0, T1b-A1, T1b-A3) →
V-A1 impersonation (widened, below) → T1b-A6 → T1b-A5 → T1b-A7 → an admin-console usability walk
(every admin tab used live, defects fixed) → then the remaining Tier 1 runtime items (8, 10, 11, 11b,
12) → T1b-A2 → T1b-A8.
Source: `usability-inventory-2026-09-26-admin-and-authoring.md` (both passes). Runs right after Tier 1.
A0. Actionable errors everywhere: owed only the live proof — bot-not-moderator raised and cleared on the dev
    box, and a rendered-client check of the shell surface and Home.
A1. Desktop editor parity: the same Monaco editor as web (embedded browser view), with the same types,
    diagnostics, preview and fire tools. Done-when: one editor, identical on both clients. (Opus)
    Owner decision 2026-09-26: NO embedded Chromium (CEF/KCEF). Use each OS's native web view (WebView2 on
    Windows, WKWebView on macOS, WebKitGTK on Linux), as other desktop products do. An external editor is
    rejected: too slow for a rapid-fire broadcaster edit tool.
    Status 2026-09-26: Windows done (ca.weblite:webview MIT + JNA, Swing editor deleted). Open:
    (b) Linux runs the library's offscreen mode (no context menu, no <select>, no IME) — not acceptable,
    needs the heavyweight/native path or a WebKitGTK embedding, plus a WebKitGTK presence check;
    (c) macOS not run (ATS for http LAN origins, jawt in jpackage); (d) live check against a signed-in bot
    (diagnostics, preview, fire bar, save→reopen).
A2. SDK guidance in the editor: wire `GET /sdk/event-catalog` (SdkController.cs, zero callers) into a
    docs panel — browse events and API, real sample payloads, "insert handler", hover docs, snippets.
    Done-when: a new user finds and uses an event without leaving the editor.
A3. Platform sound clips: owed — the admin UI to upload and pick a platform audio asset, and swapping the
    audio when a tenant takes a template update.
A5. Template update badges: owed only the rendered-client check on the timers and pick-lists pages.
A7. GDPR admin console: owed — acting on a request from the Safety tab's "Data requests" list (re-running a
    failed erasure) still goes through the subject's own page — for the admin walk.
A8. Publish the SDK types as a versioned npm package built by CI from `SdkTypeEmitter` output.
Owed: announcements-to-tenants surface (not found), OBS/VTS admin presets, automation/IPC keys tab.

**Tier 2 — features that silently never worked (fix or remove the control)**
13. V-B4.2 AutoMod rule key contract (one shared set + round-trip test).
15. V-B3.1 catalog purchase runs the item pipeline (refund on failure). 16. V-B3.2 watch-time earning
sweep. 17. V-B3.3 chat-earning role scale. 18. V-B2.1 typed pipeline params from backend descriptors
(+ accept numeric strings). 19. V-B6.2 push `WidgetSettingsChanged`; V-B6.1 stop the double alert.
21. V-B3 giveaway open/draw announced; game seeding per
type; `WinChance ?? 0` refused. 22. V-B8.1 Integrations bot row: status, Disconnect and the channel device-start route done; the client's
Connect still calls the shared start (switch it once v1.json is regenerated).
23. V-B5.4 `!sr` instrumentation (query, message id, resolved uri) + atomic in-flight claim + hand over
the head; address queue entries by code, not position.

**Tier 3 — the owner's three flows end to end**
25. V-A2 moderator-of-many: roster from memberships + real role; onboarded flag in DTO; moderator
add/remove → membership + `PermissionChangedEvent`; typed 403 bodies; roster cached; enter not
tenant-gated; failures shown.
26. V-A3 viewer: public channel summary endpoint; leaderboard model + display names; real or removed
tiles; self ledger/purchases; 18+ consent UI; transfer picker; `/sr` public page built; chat replies
localised with position/cooldown-left; built-in points command; nav by enabled features.

**Tier 4 — form infrastructure (rides Phase 3), then per-screen**
27b. V-A5 dead links: `/sr` page + link-walk
test + SPA fallback excluded for public paths. 28. Resource-typed `ResourceId` + option providers
(OBS/VTS/games/roles/discord) and Number/Enum kinds, **with the V-A6 "create inline" affordance on
the picker primitive** → unlocks B2, B5, B6 raw-text items and the whole A6 list.
29. Typed 403 problem body + client rendering (shared by A2/A3/B1). 30. Dialogs close only on success
(Home, Roles, Moderation approve). 31. Per-provider BYOC per channel + validate on save; client
`SystemChecks.youtube`; Twitch in the status list. 32. Alerts page (test, URL, live queue, controls)
+ test samples on the real shape + widget-targeted presence. 33. Home feed types + gift-sub truth +
nullable counts. 34. Chat page controls (timeout picker, chat-mode fields, controls when empty, user
card from every row, Helix bans list). 35. Remaining raw-text/paging/i18n items per area, in the
lane order above.

**Ruled out / corrected while auditing**
- anda_six's channel is onboarded (the A2.1 trap did not hit him); his symptoms trace to B7.1 (403
  storm on his broadcaster session) and B5.4 — to be confirmed by the instrumentation in slice 23.
- Tracker line 1193 ("public /sr/ page correct") is wrong — the page is unbuilt (A3).
- S072 "no doc drift" is wrong for Event Responses/Alerts placement and the Commands floor (B1).
- Impersonation JWT, tenant middleware fallback, audit rows, channel-list scoping, en/nl key parity,
  EventBus handler isolation, cooldown singleton, chat de-dup, bundle cache busting: checked clean.

Coverage: 6 of 6 owner asks grounded (A1–A6; A5's "streamer channel" link still to be located in
the rendered client) with the live box confirming A2.1/B6.1/B5.1; 8
area lanes complete. Not audited this pass: OBS relay UI beyond the hub, VTS beyond actions, X
platform (S031), supporter cards (S101), live ops (S106).

---

<!-- merged-from: design/usability-inventory-2026-09-24-findings-ledger.md | last change 2026-10-05 -->

# Findings ledger — 2026-09-24 inventory (every finding, one line each)

Companion to `usability-inventory-2026-09-24-audit-scope-and-plan.md` (verified root causes + the
ORDER, Part C). This file is the complete list from every lane, including what the plan doc
condensed. Each line is a checkbox: tick when its fix is committed and proven on the rendered client,
then delete it (tracker = remaining work only). **VERIFIED** = re-read at the lines by the
orchestrator; everything else is lane-reported at `file:line`.

Paths: `app/` = `app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/`; `srv/` = `server/src/`.
Tags: `SEC` security · `TRUTH` fake/unenforced state shown · `RESULT` Result/bool ignored · `I18N`
hardcoded user-facing text · `VAR` `var` in C# · `FEEDBACK` no confirmation / failure→empty / dialog
closes early · `RAW` raw text where a control belongs · `HOOPS` must leave the form to create a related
thing · `PAGE` hardcoded cap, no pager · `DEAD` built but unreachable, or event with no consumer/publisher
· `PERF` cost that grows with channel age.

Owed (sweeps not yet done; the named section holds the detail):
- L4 shell/settings/onboarding, L5 per-action authoring, L6 liveops + supporters, L8 per-page music/OBS/VTS,
  L9 per-`.vue` widgets, L10 billing + integrations, L11 runtime tables: uncapped sweeps.
- L5b: Result/bool-ignored sweep of the Timers/EventResponses/CustomEvents controllers; ChatTriggers pickers.
- L6b: fresh uncapped sweep of Rewards/Economy/Games/Giveaways/Quotes/Polls beyond L6.
- L8b: TtsConfigController.cs, ObsController.cs, SongRequestsController internals, VtsControlService/
  VtsPluginAuthorizer, MediaShareService beyond L8.
- L10b: Discord, Webhooks in/out, Federation, provider cards (scope/BYOC), inbox fix-it pass, AdminIamTab,
  System*/PlatformAdmin* beyond L10.
- L11b: provider client methods with zero callers; singleton-captures-scoped-DbContext; per-tick Warning+
  logs; the full 235-event publish/handle matrix.
- L15: Sleak sibling-primary/accent counts; English leaking into nl values; hide-vs-disable gating;
  dialog-dismiss-before-result pairing; accessibility; `remember` without channel key; DTO drift vs
  openapi/v1.json; empty-state presence per screen.
- L16: per-entity "saved but never read" config sweep; surface-only test sample; Helix/EventSub coverage
  diff against the official reference.
- L17: tools/streamdeck diff against the current `automation/v1/music/*` routes.

---

## L1 · Impersonation (act-as)

- [ ] Rendered full-shell check while acting (Playwright on the wasm build): nothing of the admin remains except Exit.

## L2 · Moderator of another channel

- [ ] `TRUTH` srv AuthService.cs:363-382 + ChannelService.cs:593 + BotLifecycleService.cs:194-201 — moderator-mode tenant `IsOnboarded=false`; owner login reuses it, never promotes; no PlatformConnection; lifecycle unsubscribes it — promote on owner login; backfill 17 live rows. **VERIFIED, 17 rows live**
- [ ] AuthService.cs:369-382, 492-500 — any login with no owned channel INSTALLS the bot on that user's own channel unasked (onboarded, mod-join, defaults, 74 topics) — separate sign-in from install.
- [ ] `DEAD` srv Domain/Identity/Events/PermissionChangedEvent.cs:15 — never published; `ManagementRoleChangedEvent`/`PermitGranted`/`PermitRevoked` unhandled → live re-resolve (ShellScreen.kt:380) dead — bridge; target the user.
- [ ] srv Api/Hubs/Broadcasters/RoleBroadcastHandlers.cs:170-220 — `channel.moderator.remove` only logs; no grant on `.add` — set/remove TwitchBadge memberships + push.
- [ ] app/core/realtime/DashboardHubClient.kt:431-432 — join without invocationId; denial dropped; shows Connected — tracked invocation.
- [ ] `TRUTH` srv ChannelService.cs:201-205, 226 — roster ignores ChannelMemberships; role hardcoded broadcaster/moderator; Editors/LeadMods/permits invisible; no-membership channels say "moderator" — union memberships + permits; real role.
- [ ] ChannelsController.cs:126 vs ChannelService.cs:204 — lazy grant filters `IsOnboarded`, roster does not → listed with no membership, listed twice (ShellScreen.kt:883) — grant on any moderated tenant; dedupe.
- [ ] ChannelsController.cs:284-291 + MembershipService.cs:104-107 — Enter overwrites Editor/LeadModerator with Moderator — insert only when absent.
- [ ] ChannelService.cs:576-581 — returns soft-deleted/suspended tenants → switcher selects a tenant Gate 1 refuses — restore or refuse, typed reason.
- [ ] ChannelsController.cs:225 — Enter gated by `dashboard:read` on the CURRENT channel; ChannelSwitcherController.kt:105 maps every failure to null — drop the gate; show failures.
- [ ] `FEEDBACK` srv Api/Authorization/ActionAuthorizationHandler.cs:41-46 + TenantResolutionMiddleware.cs:116 — denials are an empty 403 — problem body: action key, required, resolved, reason.
- [ ] `TRUTH` srv Application/Identity/Dtos/ChannelDtos.cs:38-49 — no onboarded/bot-installed flag → full sidebar with inert pages — flag + badge + explain/disable.
- [ ] `PERF` ChannelsController.cs:84-99 + ChannelsApi.kt:77 (47 callers) — every `GET /channels` = Helix call + writes, per navigation — cache per user; `primaryChannel` reads the roster.
- [ ] `PAGE` ChannelsController.cs:88,184,246 — first 100 moderated channels only; Helix failure → empty (:185-187, switcher :79).
- [ ] ChannelService.cs:203 — roster built through the tenant filter → differs by active channel.
- [ ] ChannelSwitcherController.load() with a suspended/deleted pinned channel → roster 403 → stuck Error (adds to S074).
- [ ] `RESULT` ChannelsController.cs:284-291 — `SetManagementRoleAsync` Result ignored → 200 "moderator" on failure.
- [ ] `RESULT` ChannelsController.cs:153-160 — `EnsureModeratorMembershipsAsync` ignores each Result, nothing logged.
- [ ] `TRUTH` ChannelsController.cs:293-303 — Enter returns `isLive=false`, null avatar/colour into the roster (ChannelSwitcherController.kt:110-112).
- [ ] `FEEDBACK` ChannelsController.cs:242-253 — always "You do not moderate this channel" even for no-token / Helix failure.
- [ ] ShellScreen.kt:979-984 — entering an unregistered channel: no indicator, no in-flight guard.
- [ ] ShellScreen.kt:874-875 — SidebarHeader vanishes on empty/Error roster; error never rendered.
- [ ] `I18N` ShellScreen.kt:891, 966 — `typeLabel = "Channel"`.
- [ ] `FEEDBACK` DashboardHub.cs:128-129, 247-256 — bare "Access denied" for Gate 1 and Gate 2.
- [ ] TenantResolutionMiddleware.cs:26-30 — class doc contradicts Gate-1 relaxation (ChannelAccessService.cs:47-57).
- [ ] `TRUTH` ChannelService.cs:171 — `GetAllActiveAsync` hardcodes "broadcaster".
- [ ] ChannelService.cs:586-594 — moderator-mode tenant gets no PlatformConnection/Provider.
- [ ] ChannelsController.cs:551-566 — `ResetChannel` raw DbContext deletes in the controller, no audit/blast radius; `DeleteChannel` has both — move behind the same contract.

## L3 · Viewer (participant)

- [ ] `SEC` MusicController.cs:171-196 + PublicSongRequestController.cs:93-97 → MusicService.cs:517-524 — dashboard + public SR skip min-trust + requester id; public cap keyed on typed name.
- [ ] `FEEDBACK` ParticipantController.kt:129 — viewer home calls `/dashboard/{id}/stats` (Moderator) → 403 text as home — public channel-summary endpoint.
- [ ] EconomyApi.kt:229-251 + ParticipantController.kt:206 — Leaderboards page first calls `leaderboards/configs` (Moderator) → 403.
- [ ] `TRUTH` EconomyLeaderboardService.cs:148-154,186,203 — `DisplayName` = raw Twitch id (page + LeaderboardBuiltin.cs:93).
- [ ] `TRUTH` EconomyApi.kt:602-609 vs EconomyDtos.cs:176-182 — client `points/userId` vs server `value/subjectUserId` → all rows 0.
- [ ] `TRUTH` UserService.cs:303-307 — `WatchHours`/`CommandsUsed` always 0; `MessageCount` cross-channel on a per-channel page.
- [ ] `TRUTH` NowPlayingScreen.kt:149 + ParticipantController.kt:113-119,499-503 — "Up to N" hardcoded 1/3/5; "Sub lane" does not exist.
- [ ] `RAW` PointsAndStoreScreen.kt:158 + ParticipantController.kt:326 — Transfer-to free text expecting a GUID.
- [ ] `TRUTH` ParticipantGamesScreen.kt:156,208 — internal game keys; raw history; minBet/maxBet/odds/cooldown never shown; bet unvalidated.
- [ ] `DEAD` GameService.cs:214-217 — 18+ games always fail; consent routes only called from management — participant confirm step.
- [ ] PointsAndStoreScreen.kt:249,305 — Buy above balance, no confirm, `inputArgs=null`, "X of 0", no currency name, no self purchases/ledger (CatalogController.cs:163-164, CurrencyController.cs:165-166 Moderator).
- [ ] `FEEDBACK` GiveawayKeywordListener.cs:108-118 — keyword entry never replies.
- [ ] `FEEDBACK` `I18N` ChatMessageHandler.cs:766-775 — the cooldown notice names no time left (CooldownManager.cs:54 exists) and its fallback text is an English literal.
- [ ] `I18N` BuiltinResponseComposer has no language parameter; SongRequestBuiltin, MusicBuiltins, GdprBuiltins:175-177 (raw enum), QuoteBuiltin, MusicService English; ApiClient.kt:102-104 English-only.
- [ ] `DEAD` no built-in points/balance command.
- [ ] SongRequestBuiltin.cs:190-207 — `!sr` no position/wait; MusicBuiltins.cs:175-178 `!queue` 5 rows, no "yours".
- [ ] ParticipantNav.kt:84-85 — nav ignores enabled features.
- [ ] `DEAD` SongRequestsController.kt:106-110,266-272 — `/sr/@name`, `/sr/{token}` unserved; Program.cs:1010 fallback; tracker line 1193 wrong. **VERIFIED**
- [ ] quotes:read floor Moderator/VIP (ActionDefinitionSeeder.cs:434); no participant quotes page.
- [ ] `I18N` ParticipantShell.kt:358 — "Viewer".
- [ ] `TRUTH` ParticipantController.kt:98-99 + ParticipantShell.kt:128 — Transfer card hidden for viewers though allowed; `canTransfer` reads permit caps only (RoleResolver.cs:62) — gate on `heldActionKeys`.
- [ ] `TRUTH` LeaderboardsScreen.kt RankingCard — "sub leaderboard" is a relabel of the same ranking.
- [ ] LeaderboardsScreen.kt ConsentCard — same string as title and description.
- [ ] `FEEDBACK` ParticipantController.kt loadStore/loadMe/loadMyChannel — all-or-nothing; one failure blanks the page or silently hides cards.
- [ ] UsersController.cs:156-157,172-173 — 401 for "not your data" → client treats as expired session — 403.
- [ ] `TRUTH` UserService.cs:279 — `TwitchUserId!` null for Kick-only viewer → counts 0.
- [ ] `FEEDBACK` ParticipantController.kt submitSongRequest / purchase / contributeToJar / transfer — success only reloads silently.
- [ ] `FEEDBACK` GiveawayKeywordListener.cs:122-137 — winner claim marked Claimed with no reply.
- [ ] `I18N` PublicSongRequestController.cs:91,95,102; MusicController.cs:195; MusicService.cs:513,522,677-689,741 — English literals on public page + every SR refusal.
- [ ] `I18N` MyChannelScreen.kt ActivityTiles, MeScreen.kt tiles, PointsAndStoreScreen.kt BalanceCard — raw `toString`/`%d`, "." decimal.
- [ ] NowPlayingScreen.kt:196-219 — no position/artist/duration; own requests not highlighted.
- [ ] `HOOPS` NowPlayingScreen.kt:163-170 — blind free-text request; no search/preview/cost.
- [ ] Participant pages load once; ignore `MusicStateChanged`/`sr_queue_changed`; balance never updates.
- [ ] MeScreen.kt ChannelsCard — raw `watchTime` string; `followDate` fetched (ParticipantApi.kt:327) never shown.

## L4 · Shell, navigation, settings, onboarding

- [ ] SettingsScreen.kt:314-379 — outer Column does not scroll; stream-info Box `weight(1f)`; nine cards below cut off (Bot account, Permissions, Billing, Journal unreachable). **VERIFIED**
- [ ] SetupController.kt:290-317 + App.kt:157 — desktop gate switches before `applyBasics` finishes; `SetupError.Basics` renders on an unmounted wizard.
- [ ] App.kt:182-186 + RouteStore.wasmJs.kt:71-72 — browser Back on the first shell entry logs out, no confirm.
- [ ] ShellScreen.kt:349-350 + RouteStore.wasmJs.kt:41-46 — coerced route pushes history → Back loops; no "no access" notice.
- [ ] ShellScreen.kt:840-844, 812 — Setup group toggle needs two clicks; never auto-expands; not persisted; resets on drawer open.
- [ ] `TRUTH` TwitchAppCredentialsController.kt:111 — `configured` = "secret present" (SystemController.cs:127) → BYOC id without secret shows "shared client".
- [ ] IntegrationsScreen.kt:321 — BYOC card for every Broadcaster; 403 on SaaS; no revert-to-shared outside the wizard (SetupController.kt:157).
- [ ] `FEEDBACK` HomeScreen.kt:523,548,559,569,581 — title/prediction/raid/commercial/resolve dialogs close before the result.
- [ ] `FEEDBACK` RolesScreen.kt:343-346,356-362,387-389 — assign/permit/override close before the result.
- [ ] RolesScreen.kt:1186,898,1240 — raw action keys, no grouping.
- [ ] ConnectController.kt:669 + App.kt:148-161 — retry flips to the Connect screen briefly (breaks S050).
- [ ] UnreachableScreen.kt:36-78 — only Retry; no sign-out / other server.
- [ ] ShellAccessController.kt:53 + ConnectController.kt:334-337 — access not reset on logout / load start → previous user's role renders.
- [ ] ShellScreen.kt:875 — roster Error hides the header entirely.
- [ ] `TRUTH` ShellScreen.kt:425 — compact chip shows the user's name, not the active channel.
- [ ] ShellScreen.kt:1213-1227 + LanguagePicker.kt:45-56 — current language not marked.
- [ ] `RAW` SettingsScreen.kt:1069-1084 + SetupWizardScreen.kt:425-438 — timezone/locale free text; typo → UTC.
- [ ] `DEAD` ImportController.cs:45 — StreamElements import has no client/screen.
- [ ] FeaturesScreen.kt:205-215,221-226,236 — Re-grant shown when nothing missing, runs global reconnect; raw scope strings; toggle not locked; no Configure link.
- [ ] `I18N` SetupWizardScreen.kt:463 — review rows use raw backend `step.title`.
- [ ] `I18N` FeaturesScreen.kt:176; ShellScreen.kt:891/966/1167; RolesScreen.kt:676/1098/1102; "No active channel" duplicated in AlertsController.kt:195, AnalyticsController.kt:327, AutomationController.kt:183.
- [ ] SetupController.kt:67-71,339 — wizard step/fields in memory only; reload drops them.
- [ ] Spec drift: ShellNav.kt:253 (EventResponses under Chat vs Stream), :291 (Alerts separate vs merged), :246 (Commands floor Moderator vs Editor) vs frontend-ia.md; S072 "no drift" wrong.
- [ ] Spec pages with no screen: participant "My Standing"/"My Data", icon-rail collapse (§2), global search.

## L5 · Automation authoring

- [ ] PipelineCatalogue.kt:788-804 — the palette merges only `remoteKind` + description keys onto the LOCAL hint fields; backend Options/Required and any field without a local hint are still dropped. Never shown: send_message sender (SendMessageAction.cs:39-44), shoutout global_cooldown_minutes/tts/template (ShoutoutAction.cs:94-104), start_raid raid_window_seconds (StartRaidAction.cs:99), play_tts as (PlayTtsAction.cs:59), stop_sound all (StopSoundAction.cs:38), playlist_add message (PlaylistAddAction.cs:70), wait milliseconds (WaitAction.cs:38); require_tier min_tier Enum (RequireTierAction.cs:42-47) shown as text (PipelineCatalogue.kt:347).
- [ ] `RAW` PipelinesScreen.kt:2717-2774 — 36 actions fall to a blank key/value editor: announce (color Enum hidden), wait_for_event, wait_until_raid_fires, return_value, break, continue, set_pronoun, submit_media, tts_synthesize, clear_viewer_data, song_request_favorite, play_track_once, 24 music_*.
- [ ] `RAW` PipelinesScreen.kt:2552-2694 — no `FieldKind.Number` branch → numbers as free text with template link.
- [ ] PipelineCatalogue.kt:729 vs ComparisonCondition.cs — hint `var_compare`, engine `comparison`; offline palette offers a type the engine blocks (PipelineEngine.cs:794-802); operator free text.
- [ ] `RAW` PipelineActionFieldDescriptor.cs:19-42 — `ResourceId` still has no resource type; only the eight `PickerKind`s and the hand-matched keys (endpoint, list, widget_id, pipeline, code_script_id, clip, voice, jar_id, giveaway_id, quote_number) render pickers. Still raw text: OBS scene/source/input/filter/transition/hotkey (ObsSceneActions.cs:29-148, ObsAudioMediaActions.cs:30-237; lists exist at ObsController.cs:65-80), vts hotkey (VtsActions.cs:162), game_type (PlayGameAction.cs:37, LiveGamePipelineActions.cs:36), discord trigger_type (SendDiscordNotificationAction.cs:39), permit/unpermit role_or_capability (PermitAction.cs:50; RolePicker only on "min_role", PipelinesScreen.kt:2617), playlist_id and track_uri (PlaylistAddAction.cs:60-66), message_id (DeleteMessageAction.cs:30).
- [ ] `DEAD` PipelinesController.cs:232-243 — `POST pipelines/validate` never called.
- [ ] PipelinesScreen.kt:2685-2691 — template helper omits step-produced variables (set_variable, check_balance set_var, run_pipeline params, wait_for_event payload).
- [ ] CommandService.cs:83-97,200-215 — regex not compile-checked (ChatTriggerService.cs:208-221 does); bad pattern logged and skipped (ChannelRegistry.cs:496-503); client only checks blank (CommandsScreen.kt:828); no tester; no capture groups as args (ChatMessageHandler.cs:611-614).
- [ ] ChatMessageHandler.cs:416-425,~481-487 — missing/disabled pipeline → warning + no reply; no save-time rule.
- [ ] CommandService.cs:284-285 — PipelineId cannot be cleared (timers/triggers/responses accept Guid.Empty, TimerManagementService.cs:234-236).
- [ ] ChatMessageHandler.cs:1048-1053,1368 — trigger permission and `user.role` use badges only; commands use effective role (:335,:433) → permitted/badge-less Editors refused.
- [ ] IChannelRegistry.cs:168 + ChatMessageHandler.cs:1050-1073 — triggers in a ConcurrentDictionary, first match wins → random on overlap; no priority.
- [ ] ChannelRegistry.cs:354-363 — trigger bound to a disabled pipeline still runs (commands check :448-451).
- [ ] `TRUTH` TimerService.cs:103-104 + TimerDtos.cs — "live" = bot connected; timers post offline; no live-only.
- [ ] TimerService.cs:167-170 — min-chat-lines baseline in memory; resets on restart / lease move.
- [ ] `DEAD` BotLifecycleService.cs:52-108 vs EventResponsePresetCatalog.cs — poll, prediction, hype_train, goal, charity start/progress/stop, channel.update, vip add/remove, shoutout.receive subscribed but no trigger; HypeTrainEventHandler/PollEventHandler never call IEventResponseExecutor.
- [ ] `DEAD` CustomDataTriggerHandler.cs:51-62 + EventResponseDefaultsSeeder.cs:75 + CustomEventsScreen.kt:146 — custom events fire `custom.<name>` but no row can exist and no bind UI.
- [ ] `DEAD` VoiceTriggerDtos.cs + VoiceTriggerWidgetEventHandler.cs:36 — voice triggers only feed widgets; no pipeline/response hook; no CurrentCount reset.
- [ ] CodeScriptsController.kt:46-49 + CodeScriptsApi.kt:77 — Save & Compile publishes immediately; test runs the published version; draft/publish endpoints exist unused.
- [ ] `FEEDBACK` CommandsController.kt:349-360 — CommandExecuted only bumps use count; failures ignored; triggers/timers/responses send no fire event → no "fired/failed" feedback anywhere.

## L6 · Rewards, economy, games, giveaways, quotes, polls

- [ ] `DEAD` CatalogService.cs:399-413 — no handler for `CatalogItemPurchasedEvent`; purchase takes currency, runs nothing (ICatalogService.cs:57 promises it) — run item.PipelineId; refund on failure. **VERIFIED**
- [ ] `TRUTH` ChatEarningHandler.cs:83-95 — role scale 0/1/2/3/5 vs rules 0/2/4/10/40 (EconomyScreen.kt:2505-2511) → sub-only pays VIPs, mod rules never pay — use ChatRole.Resolve(...).ToLevelValue() as ChatMessageHandler.cs:1408. **VERIFIED**
- [ ] `TRUTH` EconomyDtos.cs:176-182 vs EconomyApi.kt:602-609 — wrong client model → every Economy leaderboard row 0 (EconomyScreen.kt:1048); names = raw ids (EconomyLeaderboardService.cs:154/199).
- [ ] `DEAD` CurrencyEarningService.cs:170 — `ApplyWatchTimeBatchAsync` has no caller; onboarding seeds an enabled watch-time rule (EarningRuleSeedOnOnboardingHandler.cs:44); editor offers WatchTime (EconomyScreen.kt:2479). **VERIFIED**
- [ ] `DEAD` EngagementEarningHandler.cs:32-35 — only Follow/NewSub/Cheer/Raid earn; GiftSubscription rule seeded (:47) with no handler; resubs earn nothing.
- [ ] EconomyApi.kt:526-534 + CurrencyEarningService.cs:27 — BonusConfig dropped client-side and ignored server-side; chat earns offline — live-only flag + tier multipliers.
- [ ] GameService.cs:91-96 — default games seeded only when zero rows; channels seeded before 3b8ce9e3 (07-17) lack drop_game/raffle/heist/crash → GAME_NOT_CONFIGURED (LiveGameEngine.cs:77-81) — seed per missing type.
- [ ] `TRUTH` GameService.cs:303-307 — `WinChancePercent ?? 0` → duel (:54) and any play_game (PlayGameAction.cs:56-73) always lose; HouseEdgePercent saved (:170) never read.
- [ ] `DEAD` GamesController.cs:131-149 — 18+ consent grant has no client/chat command (AgeConsentService.cs:71-86); revoke exists (GamesController.kt:142-145) uncalled; no consent list.
- [ ] `DEAD` GiveawayService.cs:482-493 — `GiveawayDrawnEvent`/`GiveawayOpenedEvent` unhandled: no chat, overlay, hub, pipeline; claim window never prompted (GiveawayKeywordListener.cs:122-138).
- [ ] `PAGE` GiveawaysController.kt — no hub/poll refresh; GiveawaysApi.kt:171 first 100 entries, :120 first 25 giveaways, :186 first 50 pools.
- [ ] `DEAD` EconomyEvents.cs:139 JarGoalReached, QuoteAdded, GamePlayed, SavingsJarInviteSent — published, nothing acts (only analytics counts).
- [ ] `DEAD` AutomaticRewardRedeemedEvent.cs:22 + CustomPowerUpRedeemedEvent — never published; no `channel.channel_points_automatic_reward_redemption` translator.
- [ ] `TRUTH` RewardsScreen.kt:789-807 + RewardService.cs ~486-510 — Fulfil/Refund shown and attempted for unowned rewards (IsManageable=false); Twitch rejects.
- [ ] RewardRedeemedHandler.cs:243-250 — pipeline throw → logged only; redemption unfulfilled, no refund, nothing shown; `Reward.Permission` (Reward.cs:30) stored, in no DTO, unenforced.
- [ ] `PAGE` RewardsApi.kt:147 — redemption queue first 25.
- [ ] ChatPollService.cs:255-269 — timed poll closes only on next vote/list; :103,:288-294 English; no poll events.
- [ ] `PERF` ChatPollsCard.kt:73-78 — Home card reloads every 4 s forever (2 requests each), even with no poll; transient failure = error.
- [ ] QuoteBuiltin.cs:84-93 — no chat search (`!quote cheese` random); :217 ContextGame null; dashboard game free text; :142,:212,:223 English.
- [ ] `I18N` GameBuiltins.cs:117-121,:76 — English, bare numbers without currency name, "Economy → Games" instruction.
- [ ] GamePlayDto (EconomyDtos.cs:213-222) — no player name/game type → GamesScreen.kt:365-378 rows anonymous; filters not in UI; ActiveSessionCard (:421,:428) raw tokens.
- [ ] EconomyLeaderboardService.cs:274-275, 161 — jar-scope boards always empty; `CaptureSnapshotAsync` never called; Economy page ranks first config only (EconomyApi.kt:246-250).
- [ ] `DEAD` catalog purchase only from participant dashboard (ParticipantApi.kt:113); no !buy/!shop/!give/!jar; no purchase pipeline action.
- [ ] `PAGE` EconomyApi.kt:369,387,450 — purchases/ledger/jar history first 50.
- [ ] `I18N` EconomyController.kt:259,425,474; ScheduleController.kt:242 — "No active channel."

## L7 · Moderation, chat, community, analytics, home (both rounds)

- [ ] ModerationApi.kt:1175 vs ModerationService.cs:1248 — client body lacks `confirm`; approve always refused. **VERIFIED**
- [ ] `TRUTH` ModerationService.cs:690-827 vs AutoModerationHandler.cs:102-286 — saves `link_filter`/`caps_filter` + `whitelist`/`threshold` 70/`maxEmotes`; enforcer reads `links`/`caps` + `allowed_domains`/ratio 0.7/`max_emotes` → link/caps/whitelist never fire; emote limit always 10; summary says active. **VERIFIED**
- [ ] `TRUTH` ModerationApi.kt:374 + CommunityController.cs:641 — Bans list = local saved records; chat/ladder/Twitch bans absent; unban (ModerationController.cs:161) never removes the row; Helix `GET moderation/bans` (:353) zero callers.
- [ ] CommunityController.cs:861-966 — Profile ban/unban + Moderation Unban (ModerationApi.kt:381) bypass ModerationService: no mod-log/history/hub, broadcaster token.
- [ ] ModerationScreen.kt:649,2041 — user card only from a banned row; chat rows (ChatScreen.kt:680-751), mod-log, AutoMod queue, reports, unban rows cannot open it.
- [ ] Two moderator-notes stores: ModerationController.cs:560 (GUID, ViewerProfileScreen.kt:671) vs :1115 (twitchId) — merge.
- [ ] ChatScreen.kt:273,777 + ChatController.kt:315 — chat timeout always 600 s; reuse preset picker (ModerationScreen.kt:1817).
- [ ] ModerationScreen.kt:1953 + ModerationController.cs:1505 — unparseable duration → null → 600 s silently.
- [ ] ChatController.kt:118 + ChatScreen.kt:235,249 — empty history hides chat-mode + Shield toggles.
- [ ] ChatScreen.kt:1302-1329 + ChatController.cs:141 — slow-mode delay, followers duration, unique, non-mod delay not editable; slow-mode on sends 0 (Twitch needs 3–120).
- [ ] ChatController.kt:117-119 — reload drops emotes + Shield state; re-fetched; toggle flickers.
- [ ] `FEEDBACK` ChatController.kt:325-331; ModerationController.kt:610 — NetworkBanResult ignored; no "N of M"; no success confirmation.
- [ ] `RESULT` ChatController.cs:448-451 — delete fallback via `IChatProvider.DeleteMessageAsync` (void) reports success.
- [ ] ChatController.cs:227-228 — history rows have null reply-parent; 7TV paints sent by hub (DashboardBroadcastHandler.cs:90) never rendered, absent on history.
- [ ] ChatMessageFragments.kt:56-63 — zero-width emotes not overlaid; every emote forced to 24 dp.
- [ ] ChatApi.kt:105-106 — emote catalogue fetched without `senderIdentity` → suggests emotes the bot cannot send.
- [ ] HomeController.kt:66-78,156 + DashboardController.cs:250-270 — 20 of 40 returned then client drops engagement.*, supporter.*, hype train, poll, prediction, unban, raid.out, subscription.end → feed near-empty, money never shows.
- [ ] `TRUTH` ChannelAnalyticsDailyProjection.cs:120-125 — a 50-gift bomb adds 51 to `NewSubscribers`: the one `GiftSubscriptionEvent` counts 1 and each of the 50 recipient `NewSubscriptionEvent` rows (`IsGift = true`, SubscriptionTranslators.cs:17-40) counts 1 again — count recipients only (skip the gift event, or count `GiftCount` and skip `IsGift` rows). Re-verified in code 2026-09-30.
- [ ] `TRUTH` DashboardController.cs:112,125; CommunityController.cs:595-608 — Helix follower/sub failure → 0 as real; :152 UTC day.
- [ ] `FEEDBACK` HomeController.kt:156,167; CommunityController.cs:295-299 — failed feed/inbox/followers → "all clear".
- [ ] HomeController.kt:262-268 — raid target search only past chatters — Helix channel search.
- [ ] AnalyticsController.kt:83-84,95,325,379-384 — fixed 30 d UTC; top viewers locked to Messages (server supports WatchSeconds/Commands/Redemptions/CurrencyEarned); ChannelAnalyticsDailyProjection.cs:77 UTC buckets; failures → empty (:120-123).
- [ ] `RAW` TrustAutomationSection.kt:771-852 — AutoMod levels free-text digits ×9; ModerationController.kt:1279 no save confirmation.
- [ ] SpamDefenseSection.kt:144,97,180-191 — missing copy key → control silently dropped; min/max never shown; invalid entry dropped, Save sends old value; ModerationController.kt:1189 no confirmation; SpamDetectionsSection.kt:155-172 no detectedAt.
- [ ] ModerationScreen.kt:3343 — mod-log rows raw action + raw target id, no time/reason/duration (helper at :3405 unused).
- [ ] ViewerProfileScreen.kt:566/819 raw ManagementRole; :654/657 raw actionType + ISO; :470-473 raw standing/ISO; :962 "Voice"; ViewerProfileController.kt:131 failed ban-state read → "not banned"; :119 failed history → empty.
- [ ] `TRUTH` CommunityController.cs:820-852 + ViewerProfileScreen.kt:594 — trust picker (offers "moderator") writes a `trust:` key nothing enforces.
- [ ] `RAW` ModerationScreen.kt:3165 — moderators added by raw Twitch id; :1650 deny sends null note; :1002/2077 Approve without confirmation.
- [ ] ModerationScreen.kt:2208-2233 — AutoMod queue row raw id, raw category, no time.
- [ ] ChatScreen.kt:1407-1411 — selected announcement colour indistinguishable.
- [ ] `DEAD` community/stats, moderation/bans GET+DELETE, analytics top-viewer metrics other than Messages — never called.
- [ ] `PAGE` ModerationApi.kt:374 (bans), :385 (mod log), nuke list `Take=25`.
- [ ] `TRUTH` CommunityController.cs:556-559, 428-433 — FirstSeen/LastSeen fall back to now → "last seen just now", sorted to top (CommunityController.kt:173).
- [ ] `TRUTH` CommunityController.cs:548-549 — members without a User row listed with empty names.
- [ ] `TRUTH` CommunityController.cs:612 — moderator count from onboarding snapshot, not Helix.
- [ ] `PAGE` CommunityController.cs:369-377, 603-608 — VIP tab/count first Helix page only.
- [ ] `TRUTH` ModerationController.kt:1232,1263 — overturnedAt/restoredAt set to the words "overturned"/"restored".
- [ ] HomeController.kt:329-335 + HubEvent.kt:299 — live rows use timestamp as id → Replay 404; `data` dropped (tier, bits, viewers, gift count) until reload.
- [ ] ChatController.kt:204-221; HomeController.kt:325-338 — live append/prepend has no `channelId` filter → multi-chat / previous-channel lines bleed in.
- [ ] `RESULT` ChatFilterExecutionHandler.cs:130,134,205,208,217 — filter/escalation delete/timeout/warn/ban Results discarded; offence count still increments.
- [ ] `RESULT` IChatProvider.cs:83,91,109 — Timeout/Ban/Delete return plain Task; blind callers BanAction.cs:57, DeleteMessageAction.cs:46, TimeoutAction.cs:70, ChatPlatformRouter.cs:327,349,380.
- [ ] `FEEDBACK` ChatController.kt:181,350 — failed emote/settings load swallowed; :260,267 undecodable delete/clear payloads ignored; ModerationController.kt:1076 Clear Chat silent; ChatController.kt:328 ban silent; AnalyticsController.kt:249-262 drill-down failures → null.
- [ ] `RAW` ViewerProfileScreen.kt:794 raw capability keys/enum roles; ModerationScreen.kt:2827 raw `rule.type`; ChatScreen.kt:451 badge a11y = raw setId, `badge.info` never shown; TrustAutomationSection.kt:182 "." decimals.
- [ ] `DEAD` ViewerProfileController.kt:286 — `grantPermitCapability` zero callers; ViewerProfileScreen.kt:820 grants always permanent (null expiry/reason); rows never show expiry.
- [ ] `PAGE` AnalyticsApi streams `take=100`; ChatController.cs:150-169 history latest ≤200, no cursor/"load older".
- [ ] `SEC` ChatMessageFragments.kt:120,164 — chat links open with no confirmation (phishing in one click).
- [ ] `I18N` ChatController.kt:399, CommunityController.kt:205, ViewerProfileController.kt:426, AnalyticsController.kt:327 "No active channel"; typeLabels ModerationController.kt:146, ModerationScreen.kt:1682/2827/2910, MultiChatScreen.kt:263/315, ViewerProfileScreen.kt:962, HomeController.kt:248; server ChatController.cs:316/327, ModerationController.cs:1531, DashboardController.cs:348, ChatFilterExecutionHandler.cs:126 (reason into Twitch's permanent record).
- [ ] Raw hex/dp: ChatScreen.kt:1356-1359 (hex); ChatScreen.kt:442,452,1124,1133,1143,1256,1273,1404-1409, ChatMessageFragments.kt:43, EmoteComposerField.kt:247 (dp).
- [ ] `PERF` CommunityController.cs:463-492 — "all members" loads every chatter id per page request; ChatController.cs:191-235 — history enrichment one message at a time (~400 awaits/request); ModerationController.kt:1110 hub mod-log id collides on repeats.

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
- [ ] `RAW``HOOPS` SongRequestsScreen.kt:705-745 — manual add requires typing "requested by" (impersonates a viewer, uses their cap); :940-955 block needs raw URI + typed title.
- [ ] `TRUTH` MusicScreen.kt:464 — Premium-required (capability recorded at SpotifyMusicProvider.cs:1834) and rate-limited never shown; buttons silently disabled; setup strings (strings.xml:134-136) omit Premium + dev-mode allowlist.
- [ ] `RAW` TtsScreen.kt:2049,2174 — default voice raw id (searchable picker exists for per-viewer); :1383 Azure region raw.
- [ ] TtsConfigController.cs:100-130,166-191 — overlay test/skip/clear/pause/resume 200 with no presence check (SoundClipService.cs:49 does it); TtsController.kt:247-268 pause optimistic.
- [ ] MediaShareScreen.kt:495-498 — non-numeric → 0 → generic validation error (MediaShareService.cs:438-447), field not highlighted; EligibilityJson enforced (:92) but not in DTO/UI.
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
- [ ] WidgetsController.kt:278 + WidgetsScreen.kt:924-931 — Test tries first subscription only; "nothing played" styled as success; English server string in a localized template.
- [ ] Alerts page: no Test, no OBS URL (`GET event-responses/overlay` never called from AlertsApi.kt); queue loaded once (AlertsController.kt:97); failed load renders nothing (AlertsScreen.kt:270); raw kinds (:337-351); cap 5.
- [ ] EventResponsesController.cs:72 + TtsConfigController.cs:86 — `OverlayUrl` without `WithOverlayOrigin` → loopback URL (WidgetService.cs:68-71).
- [ ] `DEAD` WidgetSettingsSchemaProvider.cs:61 offers `voice_trigger`; FirstPartyWidgetCatalogue.cs:83 omits it from default subscriptions → ticking it does nothing.
- [ ] alerts.vue:114-125 — no card for hype_train_*, shoutout_received, vip_added, moderator_added; one textTemplate for all; no per-event sound/image/video/TTS; hardcoded English ("just followed!", "Tier 1", "Someone"); event_ticker.vue:39-42 same fallback.
- [ ] `DEAD` EventResponseOverlayNotifierAdapter.cs:51 — "overlay" response type sends `event_response` nobody listens to; AlertsController.kt:199 cannot pick it.
- [ ] OverlayHostController.cs:73-75 — widgetId compared as raw Guid → ULID shows "not live" (bundle route accepts both).
- [ ] OverlayHostController.cs:144,150,198-211 — `style-src` lacks https: (Google Fonts blocked); `font-src` lacks 'self'; vanilla page no CSP.
- [ ] `SEC` `PERF` OverlayHub.cs:74 + OverlayEventFeedHook.cs:51 + DashboardBroadcastHandler.cs:145 + ChatModerationBroadcastHandlers.cs:58 — every browser source joins `overlay-{channel}` and gets the whole generic feed (every public journaled event, every chat message, mod events) regardless of its subscriptions; a widget-token connection still receives the channel's full feed — keep only sound/TTS/retract channel-wide, route the rest through subscriptions, never join widget-scoped connections to the feed. **VERIFIED**
- [ ] `RAW` WidgetSettingsSchemaProvider.cs:115 resetCadence, :177 provider, :205 rewards JSON, :213 countdown ISO, :229-230 custom_data source/field, :116/200 colours JSON.
- [ ] countdown_timer.vue:52-53 — duration mode restarts on every reload; no start/pause from the dashboard.
- [ ] editor.js:1204,1259 — close/Esc with no unsaved-changes check; no dirty tracking.
- [ ] BundleExportService.cs:297-300 — exports max VersionNumber not ActiveVersionId; drops FilesJson → multi-file widgets import unbuildable.
- [ ] `RESULT` BundleImportService.cs:931 — `CompileAsync` Result ignored; soundClipId/asset URLs (exporter's channel Guid) not remapped.
- [ ] BundlesController.kt:300-321 — export lists 4 of 10 supported kinds; failed list → empty group.
- [ ] ChannelAssetService.cs:116-119 — no video (mp4/webm) or font formats.
- [ ] AssetsController.kt:63 + ChannelAssetService.cs:173 + AssetsApi.kt:50 — name = filename stem ("logo (1).png" fails); silent replace can change kind; page 1/200 no paging; no used-by.
- [ ] ChannelAssetService.cs:301-317 — delete check scans dead versions (false hits), ignores Widget.Settings + event responses (false misses).
- [ ] `TRUTH` live: only `anda_six` has a `PlatformConnections` row — D1 attach flow has no base row for existing channels — write on every login + backfill.

## L10 · Integrations, Discord, webhooks, federation, platform admin

- [ ] IntegrationsController.kt:117-119,308,494-501 + BotAuthApi.kt:80,95,98 — bot row uses platform endpoints: status `AuthController.cs:1307` (IamManage → 403 → "not connected"); connect :1339 refuses non-admins; Disconnect `DELETE auth/twitch/bot` removes the shared bot for every tenant, no blast radius; channel endpoints exist (ChannelBotController.cs:217,233; ChannelsApi.kt:131/134). **VERIFIED** — status and Disconnect now use the channel endpoints (IntegrationsController.refresh/disconnectBot). The channel-scoped start route exists: `POST auth/twitch/channels/{channelId}/bot/device` (Gate-2 `integration:write`, refuses a plan without its own bot). Still open: the client's Connect calls the shared start `POST auth/twitch/bot/device` (403 for a non-admin once setup is complete); switch `BotAuthApi`/`IntegrationsController.connectBotViaDevice` to the channel route after server/openapi/v1.json is regenerated through scripts/refresh-openapi.ps1 (ApiRouteContractTest needs the route in the snapshot).
- [ ] IntegrationsController.kt:262-270 → SystemController.cs:396-460 — BYOC for YouTube/Discord/Kick writes the deployment slot: 403 for streamers; silent global swap for admins; no validation; only Spotify has a per-channel endpoint (IntegrationsController.cs:89; ChannelCredentialsResolver.cs:41-47 reads per-channel rows).
- [ ] SystemDtos.kt:35-40 + IntegrationsController.kt:204-207 — client `SystemChecks` lacks `youtube` (server sends it, SystemController.cs:83,166) → YouTube connect always dead-ends.
- [ ] ShellNav.kt:175 + FederationController.cs:39 + FederationController.kt:60-66 — Federation page at Broadcaster level needs AuditRead → full-page error; gateway/signer (DependencyInjection.cs:288-296) uncalled; six events unconsumed.
- [ ] `TRUTH` OAuthProviderRegistry.cs:31-40 — twitch absent from the status list; EventSubRevokedEventHandler.cs:60 marks needs_reauth, nothing renders it; inbox item routes to Integrations (HomeController.kt:547) with no row; patreon/shopify/treatstream same.
- [ ] `DEAD` DiscordLiveRoleService.cs:48 — live-role engine runs; no endpoint/UI creates a config row (sharpens S057).
- [ ] `TRUTH` DiscordScreen.kt:1542-1548 → DiscordGuildService.cs:210-211 — "server consent" = typed unverified Discord user id; error text reuses the role-id string.
- [ ] `TRUTH` IntegrationOAuthService.cs:458-468 — Discord card "Connected as <guild>" for any row; NeedsReauth hardcoded false; dispatcher skips until both sides opt in (DiscordNotificationDispatcher.cs:110-119).
- [ ] YouTubeLiveChatPollWorker.cs:229-242 — missing permission / quota only logged; never needs_reauth (Kick does at KickEventSubscriptionWorker.cs:263).
- [ ] `DEAD` IntegrationTokenVault.cs:267 — `IntegrationNeedsReauthEvent` no consumer; "expired" status never written; ActionRequiredInboxService.cs:53/230 Expired branch dead.
- [ ] IntegrationsController.kt:661-668 + IntegrationDtos.kt:85-95 — granted permission sets/capabilities dropped → "granted vs needed" never shown for Spotify/YouTube/Kick; re-grant only for Twitch; OAuthProviderRegistry.cs:229 claim false.
- [ ] `DEAD` PlatformAdminController.cs:235/255/277,298,325/343,361 + AdminController.cs:367 — quota overrides, remigrate, erase preview/run, export, rotate-encryption-key have no UI (PlatformAdminApi.kt:147-156 covers detail/suspend/reinstate/access).
- [ ] `RAW` AdminScreen.kt:1581,1607; AdminEntitlementGrantSection.kt:89,226 — tenant ids typed by hand; expiry free-text date.
- [ ] `TRUTH` ProviderCredentialService.cs:56-65 + SystemController.cs:150-157 + AdminController.kt:943-955 — Providers tab lists twitter/spotify slots nothing reads; "enables song requests" claim false; no confirmation/validation.
- [ ] `PAGE` AdminIamTab.kt:373 — Promote picker limited to the loaded page (25).
- [ ] InboundWebhookDispatcher.cs:182 — rejected inbound not stored; `lastReceivedAt` (WebhooksApi.kt:163) never shown (WebhooksScreen.kt:541).
- [ ] `RAW` WebhooksScreen.kt:623 URL truncated no copy; :991 event route free text (catalogue exists); no sample payloads per adapter.
- [ ] WebhooksApi.kt:221-225 + WebhooksScreen.kt:684 — outbound rows lack last delivery/success/failure; auto-disabled never reaches the inbox; catalogue failure "unavailable" no reason (WebhooksController.kt:113-117).
- [ ] `RESULT` IntegrationsScreen.kt:387 + IntegrationsController.kt:674-682 — EventSub reconcile report discarded; failure silent; rows never show Twitch's own status.
- [ ] `FEEDBACK` IntegrationsController.kt:626-628,635 — declined/expired scope re-grant closes silently.
- [ ] `I18N` ActionRequiredInboxService.cs:228-232 — inbox titles around raw provider keys; IntegrationsScreen.kt:408 raw key in disconnect dialog; AdminContentPipelineAuthoring.kt:165 English literal.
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
- [ ] ResiliencePolicies.cs:475-490 + SpotifyMusicProvider.cs:1696-1710 — (see L8) clamp Retry-After; one retry layer.
- [ ] ResiliencePolicies.cs:507-512 — breaker ignores 429; nothing remembers a 429 between polls — count 429 or per-channel cooling clock.
- [ ] SpotifyMusicProvider.cs:251-252 + MusicStatePollingService.cs:232,214-218,279,242 — 429 → null → backoff cleared, IsPlaying=false, quiet cadence; HandOverNextAsync each poll adds calls — typed rate-limited result; skip handover while cooling.
- [ ] EventSubConnectedEventHandler.cs — clears needs_reauth + failure count on any welcome (WS open needs no token) → status oscillates — clear only after an authenticated success.
- [ ] YouTubeAccessTokenProvider.cs:98-112,180-190 — no needs_reauth short-circuit (Kick :202, Spotify :1433, Twitch :161 have one) → dead refresh POSTed every tick; TwitchAuthService.cs:242-247, Spotify :1567-1579, YouTube count 5xx/429 toward the 3-strike; TwitchAuthService:241 no try/catch.
- [ ] IntegrationTokenVault.cs:369-375 — `DECRYPT_FAILED` leaves Connected → retried every tick, nothing surfaced — distinct status + action item.
- [ ] TenantAccessGrantExpiryService.cs:49-63 — `Task.Delay` inside try → hot-spin on error (fifth no-backoff worker).
- [ ] `DEAD` PermissionChangedBroadcastHandler.cs:17 (never published); ModerationProjectionHandlers.cs:92 `MessageAutoModdedEvent` (never published).
- [ ] PostgresRunOnceGuard.cs — advisory lock on one idle connection; a dropped connection releases the lease silently — keepalive / re-check.

## L12 · Scopes at enable time (owner A4)

- [ ] FeatureService.cs:176-224 — `ToggleFeatureAsync` flips `IsEnabled`; `RequiredScopes` metadata only, never compared to granted — refuse with `SCOPES_REQUIRED` + list; client opens additive re-grant; flip on success. **VERIFIED**
- [ ] TwitchHelixTransport.cs:389-391 — every 401 publishes `TwitchHelixReauthRequiredEvent` (Twitch answers 401 for a missing scope) → "reconnect Twitch" at use time, every use, no scope named — `missing_scope` only when the body says so; record once per channel+scope.
- [ ] MissingScopeRecordingHandler.cs:44-77 — records only when a scope name was parsed; the transport parser now supplies it, so confirm end to end that a real missing-scope response records once per channel+scope.
- [ ] Same check on enabling a command/pipeline action tagged `[RequiresTwitchScope]`; on login diff granted vs required-by-enabled and raise one item.

## L13 · Dead links (owner A5) and no-hoops (owner A6)

- [ ] SongRequestsController.kt:106-110,266-272 — `/sr/@login`, `/sr/{token}` unserved (public controllers: overlay, oauth-relay, obs-bridge, voice-listener only); Program.cs:1010 SPA fallback answers the dashboard for ANY unknown path — build the page; link-walk test; fallback excluded for public paths. **VERIFIED**
- [ ] "Streamer channel" link the owner saw — not found by grep in app or server; locate on the rendered client (shell dead-links sweep owed).
- [ ] `HOOPS` Command/trigger/timer/event response/reward/custom event → PipelineBindPicker existing-only; no inline new pipeline.
- [ ] `HOOPS` Pipeline step → sound clip/asset/reward/Discord channel-role/OBS scene/VTS model/game: raw text or existing-only.
- [ ] `HOOPS` Alerts/widgets → sound/image must be uploaded on Assets first.
- [ ] `HOOPS` Giveaway → currency; Store item → pipeline; Reward → pipeline: existing-only.
- [ ] `HOOPS` Roles → permit viewer; Moderation → add moderator: raw id / existing-only.
- [ ] `HOOPS` Discord rule → guild must be connected elsewhere; live role has no UI.
- [ ] `HOOPS` SR block-list raw URI; manual add typed viewer name.
- [ ] `HOOPS` Wizard review drops web input; dialogs close before result (L4, L7).
- [ ] Standing rule: the picker primitive gets a "create inline" affordance; every picker above adopts it; the form's draft survives.

## L14 · Onboarding friction (owner ask 2026-09-24: "as human friendly and frictionless as possible")

Path 1 — self-host lite
- [ ] DEPLOY.md:65-105 vs README.md:311-313 — two different "run it yourself" stories: `deploy.sh desktop` (needs .NET SDK) vs `dotnet run` (README says it needs `docker compose up -d postgres redis`, which contradicts SelfHostLite-on-SQLite) — one quickstart; cross-link; fix the README claim.
- [ ] `FEEDBACK` SetupController.kt:176-199, 212-249 — bot device-code step: expired / denied / error collapse into one generic "Bot authorization failed: <token>" (:242-249); no countdown toward `expiresIn` — distinct copy per DEVICE_EXPIRED/DENIED/ERROR; visible countdown.
- [ ] `TRUTH` SetupController.kt:122-136 — two "bot account" concepts at once: a `botUsername` text field on the twitch_app step and a device-code OAuth on `platform_bot`, relation never explained; skipping consequence ("bot posts AS YOU with a prefix", D5, PRODUCT-ALIGNMENT.md D5) only inferable from code (:301-312) — one concept; say the consequence on the step.
- [ ] SetupController.kt:79-84, 320-322 — wizard state in memory; web reload loses it (compounds the redirect drop; L4 already lists it).
- [ ] SetupController.kt:126-130 + ConnectController.kt:393-403 — BYOC client id without secret accepted silently, but every later reconnect then takes the slower device-code path (redirect only when `twitchApp.ok`) — say so on the step.
- [ ] No "what's next" checklist after the wizard; hands off straight to Home; no "send a test message" / "try a command" / "mod the bot" prompt.

Path 2 — docker
- [ ] DEPLOY.md docker section never mentions `API_HTTP_PORT`/`API_HTTPS_PORT`/`ADMINER_PORT` (.env.example:141-147) — a taken 5080 has no signpost.
- [ ] .env.example:106-112 — YouTube/Kick/X login stays hidden until credentials AND a platform-admin feature flag (`use_youtube_login`…) are set; nothing says where the flag lives; wizard has no toggle (STEP_* :369-373) — name the screen, or fold the flag into the provider step.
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
- [ ] PipelinesScreen.kt:2394-2397 — new step defaults `actionType` to the first palette entry, no "unselected" state; switching to a generic block may leave `canSubmit` true with zero params (lead: confirm `blockComplete`'s generic branch).
- [ ] PipelinesScreen.kt:2758-2765 — generic-editor template insert always targets `entries.last()`, not the focused row.
- [ ] VoiceTriggersApi.kt:78-90 + VoiceTriggersScreen.kt:370 — `UpdateVoiceTriggerBody` has no `startingCount`; `currentCount` has no correction path at all → only delete-and-recreate.
- [ ] Owed: Result/bool-ignored sweep of Timers/EventResponses/CustomEvents controllers; ChatTriggers picker/enum fields.

## L6b · Supporters (S101) and live ops (S106) — concrete gaps

- [ ] `DEAD` srv Infrastructure/Supporters/Adapters/*.cs — 11 `ISupporterSource` adapters wired in DI (kofi, shopify, patreon, buymeacoffee, donordrive, pally, streamlabs, tipeee, streamelements, fourthwall, treatstream) but SupportersScreen.kt:667-668 hardcodes ONE tile (Ko-fi) → 10 money sources unreachable — render one tile per backend-known source.
- [ ] `DEAD` srv SupportersController.cs:1-122 — no `GET /supporters/sources`; `ISupporterSource.Capabilities` (SupporterDtos.cs:14-18: Kinds, ConnectionMode, RequiresOAuth) never exposed.
- [ ] SupportersController.kt:76-89 vs SupportersApi.kt:99-103 + SupporterConnectionService.cs:152-179 — client `upsertConnection` has no `integrationConnectionId` → the Patreon OAuth-provision path is dead on the client.
- [ ] SupportersScreen.kt:394-412 — one form shape (secret + Connect) regardless of ConnectionMode (webhook / socket / poll / oauth).
- [ ] ShellNav.kt:169-171 — `Stream` group = Alerts, Schedule, Analytics only; no `StreamScreen` exists; polls/predictions/raids/ads/clips/markers are Home quick-actions; title/game/tags split across Schedule and Settings — one live-ops page.
- [ ] LiveOpsController.kt:51-80 — active poll/prediction/ads loaded once; no hub subscription to poll/prediction progress → totals frozen (fails S106's own done-when).
- [ ] `DEAD` LiveOpsController.cs:567-595 — `POST markers` only; no list → markers are fire-and-forget.
- [ ] `DEAD` LiveOpsController.cs:30-37 — hype train, goals, charity, guest-star have zero controller surface (EventSub subscribed, nothing reads or manages them).
- [ ] `TRUTH` StreamController.cs:204-253 (:249-250) + SettingsController.kt:86-91 — `UpdateStreamInfo` echoes `Language=null`, `LastStreamedAt=null`; client replaces state with the echo → saving title/game blanks language + last-streamed until reload.
- [ ] Owed: fresh uncapped sweep of Rewards/Economy/Games/Giveaways/Quotes/Polls beyond L6 (only Quotes re-checked: no new gaps).

## L9b · Widgets — second pass (the two widgets missing from the 21-widget table)

- [ ] `DEAD` srv Marketplace/LuckyFeatherBundle.cs:226-232 + WidgetService.cs:694-701 — marketplace preset ships 4 settings (idleText, stolenTemplate, bannerDurationMs, accentColor) but no `NaturalKey` is set on import and `WidgetSettingsSchemaProvider` has no entry → `WIDGET_NO_SETTINGS_SCHEMA`, dashboard says "configure through the code editor" (nothing routes there) — NaturalKey + schema for imported first-party bundles, or a generic key/value settings editor.
- [ ] `I18N` lucky_feather.vue:37, 75, 78, 94 — hardcoded English (idle text, "stole the Feather from", "found the Feather!", "Someone").
- [ ] lucky_feather.vue:155, 162, 182 — font-family and card colours hardcoded; only the border follows accentColor.
- [ ] lucky_feather.vue:100-107 — malformed `steal` push (readHolder null) swallowed with no banner.
- [ ] tts_audio.vue:56 — whole visual gated on `showIndicator`; with it off the source renders nothing, so placement cannot be re-verified in OBS.
- [ ] tts_audio.vue:34 — `durationMs` read from `tts_speak`; unverified the dispatch DTO sends it (else every flash is the 1500 ms guess) — check against the real DTO.
- [ ] tts_audio.vue:23 + FirstPartyWidgetCatalogue.cs (~15×) — `#9146ff` literal default duplicated instead of one shared constant.

## L10b · Platform admin — second pass

- [ ] `RAW` AdminScreen.kt:1573, 1581-1587, 1607-1611 — per-tenant feature-flag override = free-typed broadcaster id (tenant search-select exists on the Tenants tab).
- [ ] `FEEDBACK` AdminScreen.kt:1536-1553 — per-tenant Enable/Disable/Clear fire with no confirm/preview, while the global kill-switch (:1487-1530) shows a counted blast radius — same pattern, scaled to one tenant.
- [ ] `TRUTH` AdminScreen.kt:1533-1554 — after an override the row shows no current state; no list of existing overrides per flag — write-only box.
- [ ] AdminBillingController.cs:211-216 vs LimitedResourceRegistry.cs:41-81 + AdminBillingTierSection.kt — priced units and enforced limit keys are two lists that never show each other's numbers.
- [ ] AdminBillingTierSection.kt:270-285 — limit editor renders only keys already in `tier.limits`; an enforced registry key with no row is simply absent (resolves unlimited, BillingTierService.cs:113-116) — show every registry key.
- [ ] `TRUTH` AdminTenantsTab.kt:189-190 — drawer opened for a tenant not in the loaded list fabricates an `AdminTenant` with `isLive=false` for the suspend/reinstate dialogs, unmarked.
- [ ] Owed: Discord page field-by-field; Webhooks in/out field-by-field; Federation page; provider-card-by-card scope/BYOC pass; inbox item-type "does fix-it work" pass; AdminIamTab; System*/PlatformAdmin* beyond L10.

## L8b · Music, TTS, sound, media share, VTS, OBS — second pass

- [ ] `DEAD` MusicScreen.kt + MusicController.cs:1-539 — no favourites and no history anywhere in the stack (no endpoint, no UI) — capability missing, not hidden.
- [ ] MusicScreen.kt — no provider switch on the Music page; only in the SR config card — surface the active provider's control or a link.
- [ ] `RAW` SongRequestsScreen.kt:705-745 — "requested by" free text with no viewer lookup (SearchPickerField exists on TTS per-viewer tab); combined with `RequesterUserId: null` → attribution to nobody.
- [ ] `RAW` SongRequestsScreen.kt:894-978 — block form takes raw URI + title with no lookup; a typo blocks nothing silently.
- [ ] `PAGE` TtsQueueController.cs:46-51 + TtsApi.kt:209-213 — approval queue capped at 25, no load-more (Sound uses `getAllPages`, SoundApi.kt:76-79).
- [ ] TtsQueueController.kt:20-24 + TtsScreen.kt:804-853 — approval queue polls once, no hub push, no refresh button.
- [ ] TTS has no cost concept anywhere (grep "cost" = 0 hits) — capability missing.
- [ ] `FEEDBACK` VtsScreen.kt:226-239 — bridge-token rotate fires on one unconfirmed click; previous token dies immediately (VtsController.cs:84-88).
- [ ] `FEEDBACK` ObsScreen.kt:501-555 (:548-552) — same unconfirmed rotate on OBS.
- [ ] `TRUTH` VtsController.cs:56-64 ("full VTS API pass-through") vs VtsScreen.kt:279-417 — UI sends only ModelLoad/HotkeyTrigger/ExpressionActivation; no raw request box (OBS has one, ObsScreen.kt:1513-1638) — add it or fix the claim.
- [ ] `FEEDBACK` VtsScreen.kt:315-325 — null control result silently clears the previous message.
- [ ] `DEAD` SoundClipsController.cs + Application/Sound (grep "hotkey" = 0) — no hotkey binding for sound clips; only chat `triggerWord` (SoundScreen.kt:480-486).
- [ ] SoundClipsController.cs:297-302 — only .mp3/.ogg/.wav by suffix; no upfront rejection or accepted-formats hint (`sound_clips_upload_hint` generic).
- [ ] `PAGE` MediaShareApi.kt:72-83 + PaginatedResponse.cs:37,45-49 — moderator queue silently capped at 25 per status; backend `GetQueue` (MediaShareController.cs:52-72) already accepts paging — client-only fix.
- [ ] MediaShareScreen.kt:447-465; ObsScreen.kt:383-499 — Save with no dirty check (TtsScreen.kt:423 has the pattern).
- [ ] Not covered: TtsConfigController.cs <~400, ObsController.cs >~400, SongRequestsController service internals, VtsControlService/VtsPluginAuthorizer, MediaShareService beyond L8.

## L4b · Shell — dead links (A) and second pass (B)

- [ ] "Streamer channel" link — NOT found in source. Only candidates: TemplateResolver.cs:603-616 / ShoutoutAction.cs:275 build `twitch.tv/{login}` as chat text (Twitch linkifies), and DiscordNotificationConfigService.cs:363 `https://twitch.tv/SampleStreamer` is a template preview sample — locate on the rendered client with the owner.
- [ ] WebhooksScreen.kt:623 — `ingestUrl` plain Text, not `CopyLinkButton` like every other copyable URL.
- [ ] `I18N` FeaturesController.kt:82; RolesController.kt:184 — "No active channel — reconnect and try again." literals (not yet in the i18n list).
- [ ] `I18N` RolesScreen.kt:1097-1098, 1101-1102 — `typeLabel = "Member"` / `"Grant"`.
- [ ] `TRUTH` HomeController.kt:174-193 — first-run checklist is all-or-nothing: shown only when commands AND pipelines AND integrations are all empty; one test command hides the other two reminders — per-step checklist.
- [ ] HomeController.kt:187-189 + HomeScreen.kt:413,693 — checklist routes by bare string ("Integrations"/"Commands"/"Pipelines"), not typed `ShellRoute`.
- [ ] wasmJsMain/resources/index.html:16 — static `<title>`; never updated per route/channel.
- [ ] wasmJsMain/resources/index.html — no favicon at all.

## L11b · Runtime — second pass

- [ ] No lease (blue/green double-act): Commands/Jobs/ScheduledPipelineExpiryService.cs; Rewards/Jobs/RedemptionTimerExpiryService.cs; Identity/Jobs/TenantAccessGrantExpiryService.cs (on top of its hot-spin); Platform/Scheduling/IntegrationTokenBootSweepService.cs (one-shot, unlike its leased siblings ChannelRegistryBootstrap / SongRequestQueueRestore / DiscordLiveRoleReconciliation).
- [ ] `DEAD` zero-reference event types: ChannelJoinedEvent, ChannelLeftEvent, StreamStatusChangedEvent (StreamStatusPollingService journals directly instead), CommandFailedEvent, IntegrationErrorEvent, FeatureToggledEvent — delete or wire (owner call: several look like the missing publish for feedback items elsewhere on this ledger).
- [ ] AuthService.cs:1079-1083 — `ConnectChannelBotAsync` `IgnoreQueryFilters` without `DeletedAt == null`/`IsActive` (siblings :1137-1140, :1167-1170 have it) → resurrects a soft-deleted ChannelBotAuthorization.
- [ ] Empty catches: Platform/Eventing/IWebSocketChannel.cs:65 `catch (WebSocketException) {}`; TwitchEventSubHostedService.cs:177 and WebSocketEventSubTransport.cs:507 `catch (OperationCanceledException) {}` without checking the stopping token.
- [ ] SQLite/Postgres: PickListService.cs:72-73 and QuoteService.cs:199-202 use `EF.Functions.Like` (case-insensitive on SQLite, sensitive on Postgres) — WidgetGalleryService.cs:75-76 already documents and avoids this; apply the same.
- [ ] Sync-over-async: CustomCode/ScriptHostBridge.cs:165, 276, 288 (`GetAwaiter().GetResult()` on paint resolve, chat send, storage — the Jint bridge blocks its thread); Platform/Deployment/DeploymentModeResolver.cs:43-44 (startup, confirm never mid-request); Obs/Transport/DirectObsTransport.cs:535 + Vts/Transport/DirectVtsTransport.cs:445 (`Dispose` wraps `DisposeAsync`; check the tray host's shutdown thread); JintVueSfcCompiler.cs:143 `_gate.Wait()`.
- [ ] Owed (not swept): provider client methods with zero callers (item 6); singleton-captures-scoped-DbContext beyond SongRequestQueueStore (item 8); per-tick Warning+ logs beyond TwitchHelixTransport.cs:394 (item 10); the full 235-event publish/handle matrix (item 2 is a hand-verified sample).

## L15 · Frontend rule-compliance sweep

- [ ] ScheduleScreen.kt:22,459 — raw `androidx.compose.material3.AlertDialog` bypasses the catalogue; the guard regex does not list Dialog/AlertDialog — replace, and add to `DesignSystemStyleGuardTest`.
- [ ] AdminOpsToolsTab.kt:23 — raw `DropdownMenuItem`; same guard gap.
- [ ] DesignSystemStyleGuardTest.kt — baseline for `shell/ui/ShellGlyphs.kt` is 4 but the file has 0 → lower it (the test's own rule).
- [ ] `I18N` fragment assembly instead of one parameterised resource: AdminIamTab.kt:193,373; ChatPollsCard.kt:256; DiscordScreen.kt:1172; TrustAutomationSection.kt:471; ImpersonationBanner.kt:92; HomeScreen.kt:1871 (`"${len}s"`); EconomyScreen.kt:3630 (hand-built sign); WidgetGalleryReview.kt:169 (placeholder literal).
- [ ] `FEEDBACK` 45 swallowed `ApiResult.Failure -> null/Unit` branches: feature/moderation/state/ModerationController.kt:289,296,327,335,344,352,746; feature/community/state/CommunityController.kt:140; feature/pipelines/state/PipelinesController.kt:206; feature/liveops/state/LiveOpsController.kt:70; feature/economy/state/EconomyController.kt:484,535,565; feature/music/state/MusicController.kt:105; feature/connect/state/ConnectController.kt:457,707; feature/commands/state/CommandsController.kt:151,242; feature/chat/state/ChatController.kt:181,350; feature/shell/state/ChannelSwitcherController.kt:105; feature/eventresponses/state/EventResponsesController.kt:129; feature/timers/state/TimersController.kt:142,196; feature/integrations/state/IntegrationsController.kt:151,167,681; feature/chat/state/MultiChatController.kt:184; feature/codescripts/state/CodeScriptsController.kt:141; feature/vts/state/VtsController.kt:85; feature/tts/state/TtsController.kt:134; feature/home/state/HomeController.kt:151,389,428; feature/settings/state/BillingController.kt:81,112; feature/giveaways/state/GiveawaysController.kt:146; feature/games/state/GamesController.kt:93; feature/obs/state/ObsController.kt:118,123,460; feature/community/state/ViewerProfileController.kt:304; feature/analytics/state/AnalyticsController.kt:249,254,319; 
- [ ] `PAGE` TtsController.kt:84 (pageSize=50), WidgetsController.kt:318 (pageSize=100) — no pager.
- [ ] 18 `!!` on server-derived values: CommunityScreen.kt:304,377; CustomEventsScreen.kt:276; EconomyScreen.kt:1516,1887,2056,2968,3621,3624; ParticipantController.kt:138,221,227,238,325,359; PipelinesScreen.kt:2568; SettingsScreen.kt:2288; ShellScreen.kt:360.
- [ ] Owed (not evidenced): Sleak sibling-primary/accent counts (needs semantic check); English leaking into nl values (byte-identical diff); hide-vs-disable gating sweep; dialog-dismiss-before-result pairing (151 sites); accessibility sweep; `remember` without channel key; DTO duplication + drift vs openapi/v1.json; empty-state presence per screen.

## L16 · Backend rule-compliance sweep

- [ ] License header missing on the Migrations.Sqlite migration bodies (e.g. 20260624064552_Initial.cs): neither `// <auto-generated />` nor the SPDX header (Designer files have it); the Postgres set: see L16b.
- [ ] Sync-over-async (8): ScriptHostBridge.cs:165,276,288; DirectObsTransport.cs:535; DirectVtsTransport.cs:445; DeploymentModeResolver.cs:43,44; JintVueSfcCompiler.cs:143 (duplicates L11b; ledgered once here as the rule).
- [ ] 15 controllers inject `IApplicationDbContext` directly (rule: repository + IUnitOfWork): AdminController.cs:46, ChannelsController.cs:35, ChatController.cs:45, CommunityController.cs:42, DashboardController.cs:44, DiscordOAuthController.cs:40, IntegrationsController.cs:37, ModerationController.cs:49, PermissionsController.cs:32, RewardsController.cs:36, StreamController.cs:40, SystemController.cs:39, TtsConfigController.cs:40, ViewerDataController.cs:38, WidgetTestEventController.cs:37.
- [ ] `I18N` ModerationController.cs — 9 `Result.Failure("<literal>")` (the only controller with literal failures; `grep -n 'Result.Failure("'`); 4 Infrastructure files call `chatProvider.SendMessageAsync` directly — confirm each goes through the composer.
- [ ] `NoMercyBot` remains only in comments + the legacy DB locator path (DefaultLegacyDatabaseLocator.cs:16,30; SubscriptionEventHandlers.cs:98; TtsDispatchService.cs:654) — acceptable, but CLAUDE.md should carve out the legacy-locator exception explicitly.
- [ ] Owed: per-entity "saved but never read" config sweep; surface-only test sample; Helix/EventSub coverage diff against the official reference.

## L17 · Uncovered areas + built-but-unreachable inventory

- [ ] `DEAD` ComplianceController.cs — admin-side GDPR plane (`GET compliance/erasure/preview`, `GET compliance/erasure`, `GET compliance/export`, `POST compliance/erasure`) has no dashboard UI → a viewer's GDPR request arriving by email cannot be actioned anywhere.
- [ ] `DEAD` SdkController.cs:59-73 — `GET sdk/event-catalog` (wire name + tier + JSON Schema per event) never called; the editor only fetches `types.d.ts` (SdkTypesApi.kt:28) → no event browser / docs panel.
- [ ] `DEAD` AdminController.cs:367 — `POST admin/security/rotate-encryption-key` has no UI (also L10).
- [ ] `DEAD` IpcDevModeController.cs:53,64,75,101 — IPC key CRUD with no UI (confirm intended CLI-only).
- [ ] `DEAD` PlatformAnalyticsController.cs:32 — `GET platform/analytics/stats` no consumer.
- [ ] `DEAD` AdminTrustSafetyController.cs:51 — `GET admin/trust-safety/cross-tenant-signals` no consumer.
- [ ] MyDataController.kt:104-111 + GdprController.cs:109 + GdprBuiltins.cs:82-121 — erasure scope always "deployment"; `RequestErasureRequest.Scope` never selectable.
- [ ] Orphaned KDoc after a mechanical refactor: PickListsController.kt:101-115, CustomEventsController.kt:99-116, CodeScriptsController.kt:403-420 ("Delete a X" comment sits above `fetchBlastRadius`).
- [ ] tools/streamdeck — not re-verified against the current `automation/v1/music/*` routes (AutomationDataController.cs); diff owed.

## L16b · Counts closed by the orchestrator

- [ ] Infrastructure `Platform/Persistence/Migrations/*.cs` (Postgres set) missing `// <auto-generated />` + header — plus the Migrations.Sqlite bodies (L16). One scripted pass fixes both.

---

<!-- merged-from: design/usability-inventory-2026-09-26-admin-and-authoring.md | last change 2026-09-30 -->

# Admin + authoring audit — 2026-09-26

Owner ask: the ADMIN side and the AUTHORING side always get too little attention. This audit checks
two things: (1) writing the bot's own behavior (code scripts, widgets, pipelines) and the help a user
gets while doing it, and (2) platform-admin control over every user-facing feature, globally.

Method: file:line evidence only, from direct reads and two Explore sub-agents (editor deep-dive,
admin-matrix deep-dive) whose reports are folded in below and marked as such. Builds on, and does not
repeat, findings already in `usability-inventory-2026-09-24-findings-ledger.md` (L5, L9, L10, L17) and
its companion plan doc.

**Headline correction versus assumption going in:** both areas are in noticeably better shape than the
owner's "always gets too little attention" framing implied. The code/widget editor is a real Monaco
instance with live TS diagnostics and real generated types, not a textarea. Feature flags and the
platform-content plane (commands/widgets/pipelines authored centrally) have a genuine global-layer +
admin-API + admin-UI + publish-with-blast-radius chain. The real gaps are narrower and listed below.

---

## Part 1 — Area 1: authoring, what exists today

The editor is real Monaco (`server/src/NomNomzBot.Api/Assets/editor/editor.js:45-47` loads
`monaco-editor@0.52.2` from CDN), not a textarea. `editor.js:397-428` turns on inlay hints, parameter
hints, bracket-pair colorization, sticky scroll, and quick suggestions. `editor.js:372-395` wires the
real TypeScript language service (`noSemanticValidation:false`) so diagnostics are real type errors,
not lint-only. Multi-file works: `editor.js:164-178` gives each project file a real `file:///` Monaco
model so cross-file `./helper` imports resolve. There's a command palette, fuzzy file-open, a
problems panel with click-to-jump, cross-file search, and 8 themes (`editor.js:444-842`). The Kotlin
side (`ProjectEditor.wasmJs.kt`) just mounts this page in an iframe and pumps files in/out over
`postMessage` — the editor itself is a real hosted web app, not a Compose widget. (The desktop/JVM
target uses a plain Swing textarea dialog per `ProjectEditor.kt:28-29` — not independently verified
this pass, and a real gap if desktop parity matters: desktop users get a materially worse editor than
web users.)

Types are real and can't drift by construction: `SdkController.cs:43-53` (`GET /sdk/types.d.ts`) is
generated live by `SdkTypeEmitter.EmitTypeScript` via reflection over the actual running server's C#
event types — there is no checked-in `.d.ts` to go stale. The client fetches it per-editor-open
(`CodeScriptsController.kt:264`, `WidgetsController.kt:398`) and feeds it into Monaco's language
service as an extra lib (`editor.js:393`, `addExtraLib`), giving real `nnz.` autocomplete and
hover types. Widgets and scripts use the SAME editor component — the only difference is the
`sdkTypes` context passed in (`"widget"` = narrower Public-tier surface, `"script"` = fuller
Broadcaster-tier surface, per `SdkController.cs:26-27`) and widgets additionally get an
`eventSubscriptions`-driven fire-bar/live-preview panel that scripts don't.

Sample payloads are genuinely real, independently verified: `EventSamplePayloads.cs:42-52`'s
`community.follow` sample (`user_id`, `user_login`, `user_name`, `followed_at`) matches field-for-field
what `ChannelFollowTranslator.cs:39-42` actually reads off the live Twitch EventSub payload. The file's
own doc comment states every external-event fixture is copied verbatim from that event's translator
test — confirmed against the entry's own traceability comment. Internal (non-EventSub) events fall back
to reflecting the real C# type (`ReflectionSampleGenerator.cs:19-28`), so even the fallback can't
diverge from the real contract, though field *values* in that fallback are heuristic placeholders
("sample-fieldname" etc.).

**What's actually missing:**
- **No published npm SDK package.** The types are correct and drift-proof but only reachable by
  fetching `/api/v1/sdk/types.d.ts` from a running server — no `package.json`/npm artifact exists
  anywhere in the repo for this surface. An external tool, CI script, or a user's own local project has
  no way to get these types outside the in-browser editor.
- **The SDK event catalog (`GET /sdk/event-catalog`, real per-event JSON Schema) is not wired into the
  editor at all.** Grep across `app/` for "event-catalog"/"EventCatalog" only hits the unrelated
  Webhooks feature's outbound-event catalogue UI. The endpoint that would answer "what can the SDK do"
  exists and is correct; nothing in the authoring UI calls it. This is the owner's "discoverability of
  what the SDK can do" ask, unmet.
- **No snippets, scaffolded templates, or doc-hover beyond bare TS types.** The editor's guidance is:
  autocomplete from the SDK types, and a problems panel with click-to-jump diagnostics. No "insert
  example handler," no starter-script gallery, no lint/format beyond Monaco's built-in
  `editor.action.formatDocument` (no project ESLint/Prettier). Error explanation is the raw TS
  diagnostic string or the raw backend compile-error string — no plain-language wrapper.
- **Pipelines remain the weak authoring surface** — already logged in the 2026-09-24 ledger's L5/B2:
  the pipeline editor drops backend-declared field kinds, 36+ actions fall to a raw key/value editor,
  `ResourceId` fields have no resource type so OBS/VTS/game/Discord pickers are free text, and typed
  values are sent as untyped strings and silently default. Not re-logged in full here — see that
  ledger. Net picture: two of three authoring surfaces (code scripts, widgets) are genuinely strong;
  the third (pipelines — the one most streamers touch first) carries nearly all the "raw text where a
  picker belongs" debt.

## Part 2 — Area 2: platform admin, what exists today

Coverage is real and, for two families, complete end-to-end — better than assumed. A
`PlatformContentController` plane exists that lets an admin author platform-owned **commands,
widgets, and pipeline definitions** centrally (`kind="command"|"widget"|"pipeline"`,
`app/.../feature/admin/ui/AdminContentTab.kt` → `AdminContentWidgetAuthoring.kt` /
`AdminContentPipelineAuthoring.kt`), with a publish-preview → confirm flow that shows a counted blast
radius before it goes live (`AdminContentTab.kt:16` doc comment). A separate `WidgetGalleryController`
gives a genuine platform-wide widget marketplace ("verified items... community widget",
`WidgetGalleryController.cs:22-24`), gated on a real `gallery:review` IAM permission. Feature flags are
fully wired: a global `FeatureFlag` definition + ramp, `FeatureFlagOverride` for explicit per-tenant
overrides, a real admin API (`FeatureFlagAdminController.cs:32`, IAM-gated), and an admin UI tab
(`AdminScreen.kt:1415`, `FeatureFlagsTab`) — this is the one family with a complete a→e chain and no
truth gap found.

Four families, however, are seed-only with **no runtime admin path at all**, meaning changing them
requires a code change and a redeploy:
- **Event-response defaults** — `EventResponsePresetCatalog.cs:29` is a hardcoded static C# class; no
  DB table, no admin controller, no admin UI tab.
- **TTS voices** — a real DB table exists (`TtsVoice` + `TtsVoiceSeeder.cs:24`, "global reference
  data") but it is seed-populated only; `TtsVoiceCatalogSync.cs` syncs from the Edge-TTS source, not
  from any admin edit path; no admin controller or UI tab found.
- **Action/permission defaults** — `ActionDefinition` is a real DB table, upserted by
  `ActionDefinitionSeeder.cs:36-89` and explicitly documented as "GLOBAL reference data" — but no admin
  controller references `ActionDefinition` at all (grep of `Controllers/V1` returns zero hits), so it's
  a global table with a deploy-time writer and no runtime one.
- **Builtins** (`BuiltinResponseComposer`, `BuiltinCommandCatalog`) — explicitly code-only per its own
  doc comment ("Catalog membership is defined by code; no DB seed rows"); no admin surface.

One more nuance: the **pipeline *action-type* catalogue** (which action kinds exist: send_message,
timeout, etc.) is distinct from platform-authored *pipeline definitions* (which the admin plane above
does cover). The action-type catalogue itself was not confirmed DB-editable — no controller was found
exposing action-type CRUD, which is consistent with the project's own documented convention (CLAUDE.md
"Adding a New Pipeline Action" = write a new `ICommandAction` C# class, scanned by DI). That is very
likely an intentional dependency-minimal design choice, not a bug — flagged as a design question below,
not a slice.

No TRUTH-tag (UI showing a setting as enforced when it isn't) was found among these 8 families for the
admin surfaces themselves — the gap is consistently *absence* of an admin path, not a misleading one.

### Area 2 — open items (2026-09-30)

The per-family matrix and the findings checkboxes were removed after verification; closed rows and findings
are gone. What is still open:

- **Event-catalog panel in the editor.** `GET /sdk/event-catalog` (`SdkController.cs`) has no caller in the
  authoring editor. Add a browsable events panel with an "insert handler" action per event.
- **npm SDK-types package.** The types are generated live by `SdkTypeEmitter` but are not distributable. Publish a
  versioned `@nomnomzbot/sdk-types` package from the same output in CI.
- **Announcements to tenants.** No admin controller or UI sends platform announcements to channels.
- **OBS / VTS admin presets.** `ObsController` / `VtsController` are channel-scoped; there is no platform preset
  layer.
- **Automation / IPC keys admin tab.** The key-issuing APIs exist (`AutomationTokensController`,
  `AutomationPairingController`, `IpcDevModeController`); no admin UI tab is confirmed.
- **Sound-clip platform asset store.** `SoundClipsController` is per-channel; there is no platform clip library.

---

## Proposed remediation order

1. **Wire the event catalog into the editor** — `SdkController.cs:59` already returns real per-event
   JSON Schema. Add a docs/events panel to `server/src/NomNomzBot.Api/Assets/editor/index.html` /
   `editor.js` that lists every event for the current context, its wire name, tier, and schema, with an
   "insert `nnz.on(...)` stub" action per row. Done-when: opening the editor shows a real, browsable
   event list, and inserting one produces a typed handler.
2. **Publish the SDK types as a real npm package** — add a small package under `tools/` (or
   `server/sdk-types`) with a build step that runs `SdkTypeEmitter.EmitTypeScript` (already exists,
   already correct) at CI time and version-bumps/publishes `@nomnomzbot/sdk-types` on release, matching
   the deployed server's version. Keep the live `/sdk/types.d.ts` endpoint unchanged (still the
   in-editor source). Done-when: `npm view @nomnomzbot/sdk-types` shows a version matching the deployed
   server, generated by CI, never hand-copied.
3. **Fix the feature-flag per-tenant override truth gap** — `AdminScreen.kt:1533-1554` needs a confirm
   step and a read-back of current overrides (list, not write-only). Done-when: setting an override and
   reopening the drawer shows the override that was just set, and every existing override for a flag is
   listable and clearable.
4. **Decide, then build, a DB-backed global layer for event-response defaults** — this is the
   highest-value of the four seed-only families, because it's the one platform-admin-relevant default a
   streamer actually experiences differently per-channel today (`EventResponsePresetCatalog` already
   has per-channel bindings; making the *catalogue itself* DB-seeded + admin-editable, with new channels
   seeded from it, closes the gap with the least new architecture). Follow the shape already proven by
   `FeatureFlag`/`FeatureFlagOverride` (global row + optional per-tenant override). Scope as its own
   spec slice before building — it changes seed architecture, not a one-file fix.
5. **Same decision for action/permission defaults** — `ActionDefinition` is already a DB table with the
   right shape; it only needs an admin controller + UI (no schema change). This is the cheapest of the
   four to close because the data layer already exists.
6. **Investigate desktop editor parity** — confirm whether the Swing textarea dialog
   (`ProjectEditor.kt:28-29`) is actually shipped as the desktop code-editing experience, and if so,
   scope bringing desktop up to the same Monaco-in-iframe pattern the web build uses (or an embedded
   WebView hosting the same `/editor/index.html`), since desktop is a first-class target per this
   project's own stack description.

## Owed / not checked

- TTS voice catalogue and action/permission defaults were confirmed seed-only by reading the seeder and
  grepping for a matching admin controller (zero hits) — not by reading every line of every
  `TtsConfigController.cs`/`TtsController.cs`/other controller that might touch them tangentially.
- The pipeline action-type catalogue's "hardcoded, no DB row" status is inferred from the absence of a
  matching admin controller and the project's own documented action-authoring convention — not from
  directly reading the `ICommandAction` DI-scan registration source. Flagged as inferred, not
  independently confirmed, in both the sub-agent report and here.
- Whether Monaco in `editor.js` truly offers go-to-definition (not just hover types + diagnostics) was
  not read at the exact call site — `createEditor()`'s config list (inlayHints, parameterHints,
  bracketPairColorization, stickyScroll, quickSuggestions) is strong circumstantial evidence but
  go-to-definition specifically wasn't grepped/confirmed.
- Snippets/templates gallery: confirmed absent by grep ("snippet"/"template" only hit unrelated Vue SFC
  preview code) — not exhaustively verified there is no separate mechanism elsewhere in the codebase.

---

## Second pass — 2026-09-26

Answers the "owed" item above, adds the desktop-editor finding as VERIFIED, and completes the family
matrix for Task 1 (economy, moderation, quotes/timers/rewards/sound clips, TTS, music, EventSub,
billing, trust/safety, GDPR, automation/IPC, feature content kinds).

### Desktop editor gap — now VERIFIED

`app/composeApp/src/jvmMain/kotlin/bot/nomnomz/dashboard/core/editor/ProjectEditor.jvm.kt:42-50` opens
a plain Swing `JTextArea` in a dialog for desktop code/widget editing — no TypeScript language
service, no live preview, no fire bar. Web (`ProjectEditor.wasmJs.kt`, per Part 1 above) mounts the
real Monaco-in-iframe editor. The owner's binding requirement is that desktop and web are the same
universal client (CLAUDE.md "Frontend Architecture") — this is a direct violation, not a nice-to-have.
Desktop authors get a strictly worse tool for the exact same feature.

### Platform-content propagation — answered

Platform content is NOT `ITenantScoped` (`PlatformContentDefinition.cs`). A tenant's own row is a copy of the
platform version it was installed from. It carries a nullable provenance pointer (`PlatformSourceVersion` on
the tenant entity), never a live FK to the platform row.

- **Publish** updates every untouched copy, after a preview that shows a counted blast radius
  (`PlatformContentService.cs`, publish modes).
- **Edited copies are protected.** A copy whose live hash no longer matches the hash recorded at install or last
  sync is counted as skipped, never overwritten, unless the admin publishes in Force mode (needs the
  `ContentPublishForce` permission and a publish note).
- **Kind set** (`PlatformContentKinds`): `command`, `widget`, `pipeline`, `code_script`, `event_response`,
  `timer`, `reward`, `pick_list`.

### Family matrix and findings

The per-family matrix and findings checkboxes were replaced on 2026-09-30 by the open list under
"Area 2 — open items" in Part 2 above; every closed row was removed.

### Revised remediation order (small vertical slices, most-unblocking first)

1. **Desktop editor parity** — swap the Swing `JTextArea` dialog for the same Monaco-in-iframe/WebView
   pattern web uses. Where: `ProjectEditor.jvm.kt`. Done-when: a desktop user editing a code script or
   widget gets autocomplete, live TS diagnostics, and multi-file — same as web, same SDK types endpoint.
2. **Wire the event catalog into the editor** (unchanged from Part 1, item 1) — `SdkController.cs:59`
   already returns the data; add a docs/events side panel to `editor.js`/`index.html`.
3. **GDPR admin console** — a read-only-first admin tab listing open `GdprController.cs` requests
   (`GET requests`) with drill-down (`GET requests/{id}`), reusing the existing API. Where: new
   `AdminGdprTab.kt` beside `AdminTrustSafetyTab.kt`. Done-when: an admin can see and act on every open
   erasure/export request without a DB query.
4. **Channel-point reward presets** — the cheapest of the missing day-to-day families to close because
   `RewardsController.cs` already has the per-channel CRUD shape to copy from; add a
   `RewardPresetController` (admin-authored, channel-installable) following the `PlatformContentDefinition`
   pattern but as a new kind, or a lighter parallel table if extending the closed enum is unwanted.
   Done-when: an admin can publish a reward preset and a streamer can install it into their channel.
5. **Decide the fate of the four Part-2 seed-only families** (event-response defaults, TTS voices,
   `ActionDefinition`, builtins) — unchanged from Part 1's items 4–5; still the next-cheapest wins
   because the DB shape already exists for two of them.
6. **Publish the SDK types as an npm package** (unchanged from Part 1, item 2) — lower urgency than the
   above since the in-editor path already works; matters for external tooling, not for today's authors.

### Owed / not checked (this pass)

- Billing tier / spam-defense truth (e): API + UI both confirmed to exist, but the save→read-back round
  trip was not traced hop-by-hop this pass.
- `AdminOpsToolsTab.kt` was not opened — automation/IPC key admin UI coverage is inferred, not confirmed.
- Announcements/notifications-to-tenants: only one grep pattern tried; needs a second pass with
  "broadcast"/"banner"/"message-tenants" before calling it confirmed-absent.
- `ObsController.cs`/`VtsController.cs` scoping was inferred from filename convention (every sibling
  controller in the same folder is channel-scoped), not read line-by-line.

---

<!-- merged-from: design/stability-audit-scope-and-plan.md | last change 2026-09-30 -->

# Command / event / timer input-output & state-reliability audit — scope and plan

Full audit against the original ask: "@username replies double-mentioning", plus "many
commands, events and other things need investigation on how they behave for both input
and output", plus "the bot must reliably enable, disable, and ignore events... state
changes must be validated and propagated to the consuming side."

Five investigation lanes ran: (1) reply-mention correctness, (2) `IsEnabled` state
round-trip across every entity, (3) custom/builtin command input+output correctness,
(4) EventSub event-response trigger/condition/variable correctness, (5) timers + config
write-path validation. Two bugs were fixed and merged during the first pass
(`85e7e3ee`, `de582e91`, `f707dce4`). Status 2026-09-30: only findings still open in the code
remain below; fixed ones were deleted.

## 1. Already fixed and merged

### 1a. `@username` double-mention in `!sr` replies — FIXED (`85e7e3ee`)
4 flavored personality tones hardcoded `@{user}` on top of Twitch's native reply
threading. Mutation-tested. Full backend sweep afterward found no other instance of a
bot-authored hardcoded mention going through the threaded-reply path — `SongRequestAction.cs`
/ `SongWrongAction.cs` hardcode `@user` too but send via plain (non-threaded)
`SendMessageAsync`, which is correct as-is.

### 1b. Dead `Reward.IsEnabled` flag — FIXED (`85e7e3ee`)
Disabling a reward in the dashboard didn't stop its pipeline/response from firing on
redemption. Fixed, mutation-tested. Confirmed the only dead flag among 23 swept
`IsEnabled` entities — the other 22 were already correctly live-gated end-to-end
(write → persist → cache-invalidate-or-live-read → runtime-check), and the
`ChannelRegistry` cache-invalidation write paths for commands/builtins/chat-triggers
have no gaps.

## 2. New findings — not yet fixed, ranked by severity

### HIGH

**F2. No minimum-interval floor on timers.**
`TimerManagementService.CreateAsync`/`UpdateAsync` (`Commands/TimerManagementService.cs:190,257-258`)
copies `IntervalMinutes` straight through — no floor, no ceiling, `int` not even
checked for negative. A timer can be configured to fire every tick (chat-spam /
rate-limit hazard). **Fix:** add a minimum-interval validation (tier-scaled per
`limits-safety-baseline-then-tier` house convention) in both Create and Update.

### MEDIUM-HIGH

**F5. A failed timer send never stamps `LastFiredAt`, so the timer retries every 30 s tick.**
`TimerService.FireMessageAsync` (`Commands/Jobs/TimerService.cs:206-253`) returns false when the
transport send fails or the resolved text is blank, and a throw inside `ResolveAsync` is caught by the
per-timer try/catch in `TickAsync` (`:139`). `ProcessTimerAsync` (`:150-203`) only sets
`timer.LastFiredAt = now` after a true return, so the same broken timer retries on **every 30-second poll
tick**, not on its configured interval, with no operator-visible signal beyond a server log. (The
pipeline sibling `FirePipelineAsync` always returns true, so it stamps `LastFiredAt` even on a missing
graph — "never in a 30-second error loop".) **Fix:** stamp `LastFiredAt` regardless of the send outcome
(keep the round-robin advance tied to a real send) and auto-pause the timer (`IsEnabled = false` plus a
dashboard-visible notice) after N consecutive failures.

### MEDIUM

**F6. Unresolved/mistyped template variables leak raw `{{var}}` syntax into live chat.**
`TemplateResolver.Resolve`/`ResolveAsync` (`Platform/Templating/TemplateResolver.cs:92`, and the
async twin) return the literal unresolved token when a variable name isn't found ("leave unknown
variables as-is") instead of substituting empty string. Save-time helper validation now exists for
commands, timers and event responses (`TemplateHelperValidator`), so a typo is caught there — but a
variable that is valid only in another trigger context, or a surface without the save check, still
renders raw template syntax directly into chat, visible to every viewer. **Fix:** degrade unresolved
variables to empty string at render time (strictly safer), and extend the save check to every
remaining template surface.

**F7. Custom commands can silently shadow reserved builtin command names.**
`CommandService.CreateAsync` (`Commands/CommandService.cs:93-96,517-552`) only checks name collision
against other custom commands, never against `IBuiltinCommandCatalog`. Since
`ChatMessageHandler` resolves custom commands before builtins, a broadcaster can
(accidentally or not) create `!uptime` as a custom command and permanently, silently
override the builtin with no warning at create time and no indicator in the builtins
list that it's shadowed. **Fix:** check builtin-name collision on create/update and
either reject or surface a clear "this overrides the builtin `!uptime`" confirmation.

**F8. Re-enabling a timer fires it immediately instead of respecting its interval from
re-enable time.**
`TimerManagementService.ToggleAsync`/`UpdateAsync` (`Commands/TimerManagementService.cs:261-262,317`)
don't touch `LastFiredAt` when flipping `IsEnabled`; `ProcessTimerAsync`'s interval math
(`Commands/Jobs/TimerService.cs:156`, `nextFire = (LastFiredAt ?? MinValue).AddMinutes(IntervalMinutes)`)
means a timer
disabled for days fires on the very next 30-second tick after re-enable. **Fix:** stamp
`LastFiredAt = now` (or `NextFireAt`) when flipping `IsEnabled` false→true.

**F9. Cooldown check-then-set is non-atomic; race window not closed on every ingest
path.**
`CooldownManager` (`Platform/RateLimiting/CooldownManager.cs:27,77`) is a bare
`ConcurrentDictionary` with separate `IsOnCooldown`/`SetCooldown` calls around command execution — a TOCTOU window. Structurally closed for
Twitch today (`WebSocketEventSubTransport` + `EventBus.PublishAsync` serialize one
broadcaster's message handling), but **not proven safe for Kick webhook ingest** or any
future webhook-based provider, where concurrent deliveries could each independently
reach the handler. Separately, `ICooldownManager` is in-memory only — resets on every
restart/deploy and is incorrect across multiple instances if the bot is ever
horizontally scaled (a known, still-unimplemented spec gap per `commands-pipelines.md`
§3.11, which calls for DB write-through via `CommandCooldownStates`). **Fix:** atomic
try-acquire (`ConcurrentDictionary.AddOrUpdate`/compare-and-swap) instead of
check-then-set; separately, decide whether to implement the DB write-through now or
formally defer it (owner call — this is a scaling investment, not a correctness bug at
current single-instance deploy).

**F10. Two enabled `EventResponse` rows can exist for the same (broadcaster, event
type) with non-deterministic winner selection.**
`Commands/Persistence/EventResponseConfiguration.cs:52-54` has a non-unique index on
`(BroadcasterId, EventType)`; `EventResponseExecutor.ExecuteAsync`
(`Platform/Eventing/EventResponseExecutor.cs:144`) picks via `FirstOrDefaultAsync` with no `ORDER BY` —
if a duplicate ever exists (nothing at the service layer prevents it), which one fires is undefined and can shift after
updates/vacuum. **Fix:** enforce a unique (or unique-partial-`WHERE IsEnabled`) index on
`(BroadcasterId, EventType)`, or explicitly define and document ordering semantics if
multiple concurrent responses per trigger are meant to be allowed.

## 4. Second sweep — webhooks, moderation/TTS, sandbox, economy

Covers everything not touched by lanes 1-5: inbound/outbound webhooks, scheduled
pipelines, moderation/chat-filter execution, TTS dispatch, the CodeScript sandbox, and
currency/economy atomicity.

### MEDIUM

**F15. TTS dispatch has no request-volume cap.**
`TtsDispatchService.RequestSpeakAsync` (`Tts/TtsDispatchService.cs:86`) synthesizes/dispatches
inline per call with no bounded queue, no per-channel rate limit, no max-pending-requests guard. A cheap
channel-point redemption or command bound to TTS, spammed by chat, fires concurrent
synthesis+storage calls with nothing capping in-flight count — overlay flooding plus
repeated paid-provider (Azure/ElevenLabs) API cost. Failure handling itself is solid
(proper `Result<T>` failures) — this is
purely a missing volume cap. **Fix:** bound concurrent/pending TTS requests per channel.

### LOW

**F17. ChatFilter regex has no ReDoS check at save time.** Save now compile-checks the pattern
(`Moderation/ChatFilterService.cs:183`), but nothing probes for catastrophic backtracking. It is
mitigated at match time by a 100 ms per-message timeout that fails the match rather than hanging — so
this is a functional gap, not a stability one: a catastrophic-backtracking pattern just silently never
matches its own target input, with no feedback to the broadcaster that their filter is effectively dead.

**F18. Multiple matching ChatFilters — only the oldest (`CreatedAt`) ever enforces**
(`Moderation/EventHandlers/ChatFilterExecutionHandler.cs:79`), deterministic and not racy, but a newer, stricter filter can be silently shadowed by an
older, looser one with no admin-facing warning about the conflict.

**F19. No idempotency wrapper around moderation Helix calls** — if Twitch's own AutoMod
and a NomNomzBot chat filter both act on the same message, a "already banned/timed out"
error from Helix has no defined handling (would surface as an exception rather than
being treated as an already-satisfied success).

### Clean (checked, no issue)

- Inbound webhook auth: constant-time secret compare, HMAC verification with a bounded
  10-minute replay window.
- Outbound webhook SSRF protection: allowlist enforced at both creation and delivery
  time, DNS resolve-then-pin closes the rebind TOCTOU, redirects disabled — no bypass
  found.
- Outbound webhook retry: `WebhookDeliveryWorker` (registered as a hosted service,
  `DependencyInjection.cs:597`) does drain the `NextRetryAt` queue — confirmed
  independently after the audit lane flagged it as unverified; bounded exponential
  backoff, auto-disable after 20 consecutive failures.
- `ScheduledPipelineService`: live-reads on every fire (no `GraphJsonCache`-style
  staleness), terminal-status-before-dispatch ordering prevents double-fire on a crash.
- CodeScript sandbox (Jint/self-host profile): wall-clock timeout, memory/statement/
  recursion caps, graceful degradation on unhandled script exceptions, capped stdout,
  deny-by-default network access — all enforced. Sandbox output flowing into chat
  templates cannot trigger recursive re-expansion (`Regex.Replace` is single-pass) — no
  injection path found. (Wasmtime/SaaS executor is a documented stub that fails closed
  when unconfigured — an incomplete feature, not a bug.)
- Currency overflow: `long` balance fields, no realistic overflow risk.

> **Cross-reference (2026-08-22):** `usability-shortcomings-audit-scope-and-plan.md` adds runtime
> findings that belong with this plan — §B7 (EventSub zero-delay reconnect, reconnect drops broadcaster
> sessions, unhandled `EventSubRevokedEvent`, four no-backoff workers, SQLite WAL, OAuth refresh lock,
> SignalR no backplane/stateful-reconnect), §B4 (scoped `MusicService` holding the queue), §B1
> (`Pipeline.IsEnabled` never checked), and §A1 (pipeline reports Completed after a broken-out run).

## 5. Updated remediation plan

Ordered by severity, open items only:

1. **F5 (MEDIUM-HIGH)** — timer retry-storm fix: stamp `LastFiredAt` regardless of the send outcome,
   auto-pause after N consecutive failures.
2. **F15 (MEDIUM)** — TTS request-volume cap.
3. **F2, F8 (HIGH/MEDIUM)** — timer interval floor; re-enable timestamp reset.
4. **F6, F7, F10 (MEDIUM)** — unresolved-variable leakage at render time; builtin-name shadowing;
   duplicate event-response ordering.
5. **F9 (MEDIUM)** — atomic cooldown check-and-set (DB write-through for cross-instance correctness
   remains a separate scaling decision, not bundled here).
6. **F17, F18, F19 (LOW)** — ReDoS save-time warning, filter-conflict warning, Helix already-actioned
   handling. Lowest priority, no urgency.

### LOW / informational (no fix needed, or owner-judgment call)

- **In-flight permission de-escalation** (command lane): a demoted user's already-admitted,
  long-running pipeline execution completes under the originally-resolved role — this is
  standard gate-at-admission semantics, not a bug, but flagged since it determines
  whether an in-flight mod-only action can complete after a demotion mid-flight.
- **Argument overflow/underflow**: missing `{{args.N}}` leaks the raw token (same root
  cause as F6, not a separate fix); extra args are uncapped but harmless.
- **Error-surfacing pattern itself** (write-path validation lane): confirmed solid across
  `TimerManagementService`/`CommandService`/`PipelineService` — typed `Result.Failure` →
  RFC7807 problem details, no generic 500s. The gap is entirely in *what* gets
  validated (F2, F7), not in how failures are reported once caught.
- **YouTube's `SendReplyAsync` degrading to a plain send** (no reply threading available
  on that platform) — explicitly documented, intentional platform limitation, not a bug.

---

<!-- merged-from: design/widget-quality-audit-scope-and-plan.md | last change 2026-09-30 -->

# Widget usability/reliability/configurability audit — scope and plan

Audit of the first-party overlay widgets (23 files in `server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets`,
counted 2026-09-30), the drop-game mechanic, the chat overlay, and pipeline/command/event-response authoring
ergonomics. Findings are file:line evidenced. Only OPEN items remain: the widget/DTO field-name contract, the
`chat_box.vue` layout, the editor fire-bar samples, the `test-run` dry-run wiring, the step-branching UI and the
helper picker were verified fixed in code on 2026-09-30 and removed. Section numbers are kept as stable IDs.

## 2. Chat overlay — one open item

`chat_box.vue` itself is done (username/message break, truncation, avatar, `contrastColor()` username contrast,
`em`-relative emotes, arrival animation, mention chip). The dashboard's own live chat view is not:
`ChatScreen.kt:372` still renders the chatter's raw colour (`message.color?.toComposeColor()`) with no contrast
adjustment against the theme, so a dark name on a dark theme (or light on light) goes illegible. Port the
`contrastColor()` behaviour from `chat_box.vue` (or reuse the token-level `ensureContrastAgainst` in `Tokens.kt`).

## 4. Drop game — confirmed mislabeled and mismechanized, not a rename fix

**Current mechanic (`DropGame.cs`):** both the target (0-100) AND the player's landing
position are pure `Random.NextDouble()` rolls — the player does not aim, drag, or time
anything. Landing within `win_radius` (default 10) of the target wins a flat payout
multiplier. This is a coin-flip gambling game with a landing-strip visual, not a
skill-based landing mechanic, and not Twitch's actual "Drops" entitlement feature
either (confirmed: no `EntitlementGrant`/Drops-API integration exists anywhere in the
codebase — the naming collision is purely coincidental branding, not a mis-wired
integration).

**What's reusable toward the requested mechanic** (parachute landing on a target,
scored continuously 0-100 by proximity, tracked per-stream and all-time):
- The widget (`drop_game.vue`) already renders a track/win-zone/marker visual — just a
  plain colored dot, not a parachute/avatar sprite, and shows only win/lose + payout,
  not a numeric proximity score (even though the server already computes `distance` and
  passes it in the frame data — it's just not surfaced).
- `GamePlay` (append-only per-play ledger) already stores one row per play forever —
  exactly what a score-history feature needs, just missing a dedicated
  distance/score column today.
- `LeaderboardConfig`/`LeaderboardSnapshot`/`LeaderboardOptOut` already implement
  periodic, per-channel ranking — currently driven off currency values, structurally
  reusable for a "landing accuracy" leaderboard type.
- `EconomyStreamWindow.CurrentStreamStartAsync` already gives the exact "this stream
  vs. all-time" scoping pattern other economy features use — directly reusable for
  per-stream drop-game scoring.

**Not reusable, needs building from scratch:** an actual skill/input-driven landing
mechanic (or at minimum a continuous 0-100 accuracy score replacing the binary
hit/miss), a parachute/avatar sprite replacing the dot marker, and either a new
leaderboard type or dedicated aggregation (current `LeaderboardSnapshot.Value` is
currency-shaped, not accuracy-shaped).

## 5. Remaining per-widget verdicts

23 widgets ship in the asset folder (2026-09-30). All "broken" verdicts (field-name mismatch, dead `goal` event,
sub-train gift count, socials schema text, inert redemption `sound`) are closed. Open items:

| Widget | Verdict | Core issue |
|---|---|---|
| drop_game.vue | **wrong mechanic** | pure RNG, not skill-based (§4) — needs redesign |
| countdown_timer.vue | solid | minor — no completion transition (static `onCompleteText` only) |
| crash.vue, heist.vue | solid | schema under-covers color/position (`crash.vue` exposes only `accentColor` + `hideAfterMs`) |
| emote_wall.vue | needs polish | binds to a chat-fragment shape not confirmed populated |
| raffle.vue | needs polish | minor — blank-winner text on a degenerate empty round |
| sr_queue.vue | solid | no automatic backend DTO yet, currently pipeline-action-only |
| tts_caption.vue | solid | no automatic backend DTO yet (pipeline-only); speaker label shows the raw `user` value — confirm it is a display name, not a numeric Twitch ID |

Not audited here: `lucky_feather.vue`, `tts_audio.vue` (added after this audit). `spotify_player.vue` no longer
exists; its Spotify player lives in `now_playing.vue`.

## 7. Single-file bloat — which widgets need splitting into components

The compile pipeline **already supports** multi-file widgets (`App.vue` + child
components + composables) — `EsbuildWidgetBuildService.BuildVueAsync` compiles every
`.vue` file in a project independently and bundles them with real relative-import
resolution; `WidgetVersion.FilesJson` already stores a `path → content` map. This is
proven, working machinery, not something to build. The gap is narrower than "widgets
can't be split": the 23 **first-party** widgets specifically bypass it —
`FirstPartyWidgetCatalogueSeeder` embeds each as one asset into
`WidgetGalleryItem.SourceCode`, a single `string?` column with no `FilesJson`/
`ManifestJson` equivalent. Splitting a first-party widget into components needs one
small, well-scoped addition (a file-set source column on `WidgetGalleryItem`, and the
seeder embedding a file set instead of one asset) — not a rebuild of anything.

**Real size ranking** (all 23, by line count, 2026-09-30) — the largest are, in order:
`chat_box.vue` (729), `now_playing.vue` (504), `alerts.vue` (262), `poll_prediction.vue` (226),
`lucky_feather.vue` (210), `drop_game.vue` (194), `crash.vue` (181), `redemption_alert.vue` (179),
`event_ticker.vue` (176), `goal_bar.vue` (169), `custom_data.vue` (167). Everything from `emote_wall.vue` (155)
down to `tts_audio.vue` (82) is under 160 lines.

**Concrete split proposals** (named pieces, not generic "break it up" advice):

- **`now_playing.vue`** — two genuinely separate concerns: the visual card/pill/iframe
  rendering vs. a full Spotify Web Playback SDK device (~120 lines: token fetch, SDK
  loader, player lifecycle, autoplay probe). Split into `NowPlayingCard.vue`
  (presentational) + a `useSpotifyConnectDevice.ts` composable — the composable becomes
  independently unit-testable (mock `fetch`/`window.Spotify`) without mounting Vue at
  all, which it currently isn't.
- **`chat_box.vue`** — the template interleaves 5 structurally distinct fragment
  renderers (html/emote/cheermote/mention/link/plain) inside one `v-for`. Extract
  `ChatFragment.vue` (one fragment → one visual unit) so the parent shrinks to line-list
  + settings/event wiring, and each fragment type becomes independently testable.
- **`poll_prediction.vue`** — poll and prediction share one visual shape (title + bars
  + won-highlight) driven by two disjoint event families. Extract a generic
  `useRoundState.ts` (show/scheduleHide/locked/ended state machine, parameterized) and
  a presentational `RoundBars.vue` — reusable by anything that renders a ranked bar
  list, not just these two.
- **`alerts.vue` + `redemption_alert.vue`** — confirmed **near-duplicates**: identical
  queue/current/visible/cardKey/timer state, a byte-for-byte identical `showNext()`
  timing function (enter → hold `durationMs` → 400ms exit fade), and an identical
  `.card` CSS block (same easing curve, same shadow formula) in both files. Strongest
  candidate in the whole library for a shared `useAlertQueue<T>(durationMs)` composable
  plus a shared `AlertCard.vue` presentational shell — both widgets would shrink to
  60-80 lines of pure event-mapping logic each.
- **`drop_game.vue` + `crash.vue`** — same "game round" pattern (phase state, reset,
  kind-keyed frame dispatch, scheduleHide) and an identical results-board CSS block.
  Candidate: `useGameRound.ts` + a shared `GameResultsBoard.vue`. Check `heist.vue`
  against the same shape before finalizing the composable's API (Rule of Three — a
  third confirmed occurrence should shape the interface, not just the first two).

**Confirmed cross-widget duplication independent of any single file's size** — real
drift risk, not just bloat: `alerts.vue` and `event_ticker.vue` each hardcode their own
identical copy of the 10-type event enumeration (`ALL_EVENTS`) and an identical
`money()` formatting helper — if a new event type is ever added, both files need
editing in lockstep with nothing tying them together.

**Fine as single-file, no split warranted** (avoid over-engineering small widgets):
`recent_followers.vue`, `socials.vue`, `sub_train.vue`, `top_cheerers.vue`,
`labels.vue`, `heist.vue`, `countdown_timer.vue`, `raffle.vue`, `sr_queue.vue` — all
under ~155 lines, one visual concept, one event source each. Splitting these would add
import/prop-plumbing overhead with no reuse value.

> **Cross-reference (2026-08-22):** `usability-shortcomings-audit-scope-and-plan.md` extends this plan —
> §A3/A4/A5 (TTS: `tts_caption.vue` ignores `audioUrl` so server TTS is silent in OBS; a system-level TTS
> surface with an audio queue; voice lookup/override bugs; segment-based `play_tts`), §A7 (the variable
> picker, made concrete: helper registry endpoint + shared "All helpers" dialog), §A6
> item 5 (resource-picker field kinds in the pipeline catalogue), and §B5 (widget setup: per-widget
> tokens, unused test-fire endpoint, no preview/last-seen, settings-form gaps).

## 8. Remediation plan — open items (numbers are stable IDs; done items removed 2026-09-30)

5. **§4 drop game redesign** — the largest single item; needs a product decision on the
   actual skill mechanic (what does "landing" input from a viewer look like?) before
   implementation can start. Reusable pieces (leaderboard, ledger, stream-window
   scoping, existing track/target visual) cut the build cost significantly.
9. **Template helper expansion (narrowed)** — text transforms already shipped
   (`{transform.upper|lower|title|spaced|alternating|reverse|trim|truncate.<n>:text}`). Still open: no math
   namespace beyond `random.number.<n>`; no custom date/time formatting beyond `time`/`time.utc`/`date`; no
   inline conditional/ternary helper; no way to read any step's output but the last one (`last.output`);
   helpers with arguments still use per-feature regex/prefix parsing instead of the general
   `{{namespace.key:arg1:arg2}}` grammar `commands-pipelines.md` §6.3 called for; and `{{stream.viewers}}` is
   registered and validated but never populated (`TemplateResolver.cs:408`).
10. **§5 remaining per-widget polish items** — the rows in the §5 table (countdown completion transition,
    raffle's blank-winner edge case, emote_wall's unconfirmed fragment shape, tts_caption's speaker label,
    crash/heist schema coverage) plus the off-theme error colour once noted on `spotify_player.vue`
    (re-check in `now_playing.vue`) — lowest urgency, batch opportunistically.
11. **§7 component splitting** — needs the small `WidgetGalleryItem` file-set storage addition first (the
    seeder/storage gap, not the compile pipeline — that part already works), then: `now_playing.vue` and
    `chat_box.vue` splits (highest line-count payoff, no cross-widget dependency), then the
    `useAlertQueue`/`AlertCard.vue` extraction (`alerts.vue` + `redemption_alert.vue`, highest duplication
    payoff), then `useGameRound`/`GameResultsBoard.vue` (`drop_game.vue` + `crash.vue`) AFTER the item 5
    redesign, so the extracted files are not re-touched right away. Do each as its own dedicated slice.

---

<!-- merged-from: design/code-editor-ide-audit-scope-and-plan.md | last change 2026-12-07 -->

# Code editor as a WebStorm-grade IDE — audit and plan (2026-12-04)

Owner, verbatim (2026-12-04): "I want you to dedicate yourself to meet the quality bar for the script editor
and it's "IDE" features and turn it into a fully qualified code editor that meets my expectation for helping
with autocomplete and all other luxuries that come with using webstorm for the bot, nothing goes untyped or
guessed. Make sure the look and feel matches the bots design intended by aaoa and that the thing feels part
of the bot and contains all the tools and whistles including but not limited to previews and tests. Ensure
full Vue and Typescript support and get a library for importing scripts from other scripts, ensure that the
sdk is finished and can correctly setup our form fields for configuration without handwriting them."

Earlier asks this builds on: 2026-08-24 "VS Code-for-web grade" (memory code-editor-vscode-web-real-sdk),
2026-10-06 "like codepen goes vscode" (the Editor lane in `SHORTCOMINGS-EXECUTION-PLAN.md`, 28 slices),
2026-10-17 "i like my code editor now ... integrate the full editor into the new ui".

## Part A — the six asks, current state (grounded) → what must change

| # | Ask | Current state | Must change |
|---|---|---|---|
| A1 | Typed autocomplete, nothing guessed | TS/JS files: Monaco TS worker with the generated SDK `.d.ts` (`editor.js:877-912`). `.vue` files are `html` (`editor.js:70`); no completion/hover/definition provider is registered (grep `register.*Provider`: 0), so `nnz.` inside `<script setup>` gets HTML completion. SDK writer falls back to `unknown`/`Record<string, unknown>` (`TypeScriptDefinitionWriter.cs:157,212,238`); `NnzSettingField.default: unknown`, `picker?: string` (`SdkRuntimeSurface.cs:531,541`); `nnz.api.widget.emit(string, string, unknown)` (`SdkRuntimeSurface.cs:1036`). | Volar language service for `.vue`; settings field as a discriminated union per type, picker as the `PICKER_KINDS` union; widget emit typed from the channel's widgets and their events; the writer fails (or lists) every type it cannot name; a test fails on a public SDK member without JSDoc. |
| A2 | Full Vue + TS | Hand-written `vue` module with 14 exports (`editor-libs-vue.js:19-52`; no `provide/inject/toRefs/h/defineModel/defineSlots/useTemplateRef/PropType`); macros loose (`:55-58`); every `.vue` import is a bare `Component` (`vue-script-model.js:34-41`); unused-variable errors dropped in `.vue` (`:30-35`); React types hand-written (`editor-libs-react.js:20-203`). | Real `vue` and `@types/react` declarations from the pinned packages; Volar gives template completion, prop/emit checks and cross-file component types; the unused-code filter goes. |
| A3 | Library for importing scripts from other scripts | Relative imports inside ONE project bundle (`EsbuildScriptBundler.cs:79`, `EsbuildWidgetBuildService.cs:30`). Nothing is shared across projects (grep `shared library|@lib/|ScriptModule`: 0). | A per-channel module library: a module is a project of `.ts` files with an export surface; scripts and widgets import it as `@lib/<name>`; the editor gets its types; both bundlers resolve the same path; a library change rebuilds its importers. |
| A4 | Previews and tests | Widget preview and fire bar, script test run and timeline exist (`preview.js`, `ScriptTestCard.vue`). Open slices: S-EDITOR-TEST-CASES, -EVENT-TAB, -JSON-SCHEMA, -REAL-ACTIONS, -PREVIEW-SIZES, -REAL-SAMPLES, -CONSOLE-REPL, -RUN-TIMELINE, -SCRIPT-TEST-PANEL, -RUN-CODELENS, -LAST-REAL-EVENT. | Carried over unchanged; built on the new editor (Part C order). |
| A5 | SDK finished; config forms generated from code | Widgets: `nnz.defineSettings({ fields })` read from code (`SdkSettingsDeclaration.cs:22-28`), form renders all 9 field types (`OverlaySettingField.vue:142`). Code scripts: no declaration at all (`ScriptDetail.vue:16-17`). | `defineSettings` for code scripts, read by the same reader, stored with the compiled version, rendered by the same form on the script page, values injected typed (`nnz.settings`). |
| A6 | aaoa's look, feels part of the bot | The editor is a separate server page in a frame with its own token copy: `--bg: #0a0a0a`, 43 hex colours, no light theme (`editor.css:13-20`); dashboard tokens are `oklch`, radius 20px, light + dark (`styles/tokens.css:78-116,202`). | The editor moves into the dashboard as Vue components on the shadcn tokens (decision below). |

## Part B — editor intelligence lane (28 findings, `editor.js` and friends)

WebStorm features present 8 of 19: diagnostics (TS/JS, `.vue` script), completion, hover, signature help,
definition, references, rename (TS/JS only), format document. Missing 11: Vue template intelligence; `.vue`
script completion/hover; cross-file `.vue` props/emits; shared library; import path completion
(`quickSuggestions.strings: false`, `editor.js:930-940`); organize imports and add-import quick fix (grep
`registerCodeActionProvider|organizeImports`: 0); file move updates importers (`editor.js:549-557`); search
across files; outline; snippets; split view. Also: no format for `.vue`, no format on save; the SDK
reference panel parses the `.d.ts` with regexes (`sdk-reference.js:1-60`); the SDK `.d.ts` load has no
retry (`editor.js:225`); no ETag on the SDK types; Monaco's TS version is not pinned to the bundler's; the
E2E suite proves diagnostics only — nothing guards completion, hover, rename or definition.

## Part D — expectations ledger (owner, 2026-12-04: "not miss stupid things like types for settimeout or any other expectations for a proper editor")

Every row is checked two ways by script: typed in the editor for that context, and present and working at
run time. A row that only type-checks is a fail. A gap the owner names becomes a row first.

Script context (server, Jint, `lib: esnext` plus the SDK `.d.ts`):

| Global | Expected | State |
|---|---|---|
| `setTimeout` `setInterval` `clearTimeout` `clearInterval` `queueMicrotask` | work inside the run's time budget | done 2026-12-04, `1625d49`: 8 `JintScriptTimerTests`; live test run on nomnomz.bot logged microtask, timeout and a cleared interval; live `types.d.ts?context=script` declares all five |
| `Promise`, `async`/`await` | settle before the run ends | done 2026-12-04 (drained after the main code and between timers) |
| `console.log/info/warn/error` | lines in the test panel | present |
| `URL`, `URLSearchParams` | parse and build URLs | done 2026-12-04 (`ScriptWebGlobals`): 4 `ScriptStandardGlobalsTests` rows (parts, relative, params, linked searchParams) |
| `TextEncoder`, `TextDecoder` | UTF-8 bytes | done 2026-12-04: 2 rows |
| `atob`, `btoa` | base64 | done 2026-12-04: 1 row |
| `structuredClone` | deep copy | done 2026-12-04: 1 row (Date, Map, Set, nested arrays stay separate) |
| `crypto.randomUUID`, `crypto.getRandomValues` | ids and random bytes | done 2026-12-04: 2 rows (host secure random) |
| `performance.now` | elapsed time | done 2026-12-04: 1 row (host run clock) |
| `AbortController`, `AbortSignal` | cancel a timer or request | done 2026-12-04: 1 row |
| `fetch`, `Headers`, `Response` | an HTTP call through the script's granted http power | done 2026-12-04, `d77f002` + `d794787`: same `http.fetch` grant (the save-time scan now declares it for `fetch(`); any method, headers, body; any status resolves. 10 `ScriptFetchTests` + 3 host tests. Live test run on nomnomz.bot: 200 with JSON, 404 as `ok: false`, aborted signal as `AbortError` |
| `Intl.NumberFormat`, `Intl.DateTimeFormat`, `toLocaleString` | formatting | present: 2 rows already passed before any change |

Typings for the rows above live in `SdkWebGlobalsTypings` and are held to the sandbox by
`SdkScriptSurfaceDriftTests` (it now reads `declare class` statics). Checked with tsc 5.9 strict,
`lib: esnext`, no DOM: correct use compiles, 6 of 6 planted mistakes are caught.

Widget context (browser, `lib: esnext + dom`): all DOM and browser globals are typed by the TS `dom` lib and
present in the overlay page; probe one per family (timers, fetch, DOM, audio, canvas) in the preview.

Editor features: the 19 rows of Part B (8 present, 11 missing), each with an E2E check (S-IDE-E2E).

## Decision — the editor moves into the dashboard

Recorded 2026-12-04 by Arc (Stoney's rule: a decision with a clear recommendation is acted on and reported).
Volar needs bundled npm packages in a web worker; the editor page has no build step and loads Monaco 0.52.2
from jsDelivr. The dashboard already builds with Vite and owns the tokens, the theme and the shadcn
components. So: `monaco-editor` (0.58) + `@volar/monaco` (2.4) + `@vue/language-service` (3.3) from npm, set
up the way `@vue/repl` (the official Vue playground) does it, inside a dashboard editor module whose chrome
is shadcn-vue. The server `/editor` page and its E2E suite stay until the dashboard editor reaches parity
(every E2E test ported and green), then the page is removed. The layout Stoney approved on 2026-10-17 is
kept; only the look and the language services change.

## Part C — remediation order

Generic infrastructure first, then what unblocks the most. "The SDK is finished" is the capability
catalogue work: its decisions were taken on defaults on 2026-11-28 (`capability-ledger/R9-slice-list.md`,
D1–D8, option C) and its slices run in a second lane beside the editor lane. R9's two security slices are
dropped: S-CAP-SEC-1 (owner derives `user.*`) and S-CAP-SEC-2 (invoke path checks the action's IAM key)
both add a per-action check to scripts, which Stoney ruled out on 2026-11-29 ("I permit someone to do it,
they get to do it. It's that simple."; memory scripts-act-as-streamer-no-extra-checks). A script runs as
the streamer, so a supplied `user.role` grants nothing the script does not already have.

SDK lane (server): S-CAP-1 catalogue model, S-CAP-2 parity test, S-CAP-3 generator, S-CAP-4 typed option unions, then
S-CAP-5..n per domain, S-CAP-MIG, S-CAP-EV, S-CAP-VENDOR — in `R9-slice-list.md` order. S-SDK-STRICT and
S-SCRIPT-SETTINGS below land on top of S-CAP-3/4.

Editor lane (dashboard):

1. **S-IDE-HOST** — the window (`dashboard/src/components/code-editor/CodeEditorWindow.vue`) is THE editor:
   all six pages open it in place since 2026-12-04 (Stoney: "it should be wired in from the start"; the old
   iframe wrapper and its message bridge are deleted). It has the history, the test run panel (scripts run their
   unsaved files through `runScriptTest`), the preview, the fire bar, the console, new/rename/delete files and
   the unsaved-changes guard. The preview frame is the bot's `/editor/preview-frame.html` (editor policy), which
   shows the document in its own srcdoc (so stack positions stay `about:srcdoc:line:column`); never a srcdoc
   made by the dashboard (dashboard policy, which blocks the document's inline scripts); `e2e/preview-frame.ts` serves both
   policies in the browser tests. What is left: the splitter, the view options, and a test run the API refuses
   with a compile error (an HTTP error, so `runScriptTest` throws) still reaches the window as a bare message,
   so its line is never underlined; pass the error's file, line and column through (`useCompileMarkers` owner
   `nnz-test-run` already handles them). `composables/useEditorBridge.ts` now holds only the shared editor types:
   move them beside the editor (44 importers) with S-IDE-RETIRE-PAGE. After the iframe page retires, drop
   `https://esm.sh` and `https://cdn.jsdelivr.net` from both policies (the dashboard editor loads nothing from a
   CDN). The SDK reference panel lists every
   global the d.ts declares, classes and functions too (today it lists only `declare const` roots, so `URL`,
   `fetch` and `setTimeout` are missing from it; `EditorSdkReferenceTests` pins the current list).
2. **S-IDE-VOLAR** — Volar worker: `.vue` completion, hover, definition, template type errors, real `vue`
   types; the unused-code filter removed. Done-when: E2E `nnz.` completion inside `<script setup>`, a
   template prop typo marker, go to definition into a sibling `.vue` file.
3. **S-IDE-REAL-LIBS** — real `vue`/`@types/react` declarations, TS version pinned against esbuild.
4. **S-SDK-STRICT** — discriminated settings field, picker union, typed widget emit, writer refuses
   `unknown`, JSDoc coverage test, SDK reference read from the TS worker.
5. **S-SCRIPT-SETTINGS** — `defineSettings` for code scripts → generated form on the script page →
   typed `nnz.settings` at run time. Design (2026-12-04):
   - Same call as widgets, `nnz.defineSettings({ fields })`, values at `nnz.settings`; S-CAP-MIG renames
     both surfaces together (a third root now would split the SDK).
   - Reader: `SdkSettingsDeclaration.ReadAsync` needs only `StripTypesAsync`; narrow its parameter to a
     new `ITypeScriptStripper` (implemented by `EsbuildWidgetBuildService`) so scripts reuse it unchanged.
     Field parsing stays `CustomWidgetSettingsDeclaration.Parse` (one parser for both).
   - Storage: `CodeScriptVersion.SettingsSchemaJson` (the declared fields of that compiled version, set in
     `ValidateAndBuildAsync`; a bad declaration fails the save with file and line like widgets) and
     `CodeScript.SettingsJson` (the chosen values). Both migration sets.
   - API: schema on the script detail DTO (`WidgetSettingsField[]`, the widget contract), a values PUT that
     validates against the published version's schema; OpenAPI snapshot refreshed, `schema.d.ts`
     regenerated.
   - Run time: the Jint bootstrap (`JintScriptExecutor.cs:109`) gets `nnz.settings` = defaults merged with
     saved values, frozen.
   - Types: the script context's SDK `.d.ts` declares `nnz.settings` from the published schema with
     `WidgetSettingsTypeWriter` (no `Record<string, unknown>` once a schema exists).
   - Dashboard: extract the field list + save from `OverlaySettings.vue` into one generic settings form
     (fields, values, save callback) used by the overlay page and the script page; `ScriptDetail.vue:16-17`
     comment goes.
   - Done-when: a test saves a script whose code declares 3 fields, the detail returns those 3 fields, a
     values PUT with a wrong type is refused, a run reads the saved value through `nnz.settings`, and an E2E
     edits a value on the script page and the next test run logs it.
6. **S-SCRIPT-LIBRARY** — `@lib/<name>` modules: store, API, editor types, both bundlers, rebuild of
   importers.
7. **S-IDE-NAV** — import path completion, organize imports, add-import fix, file move updates importers,
   search/replace across files, outline, breadcrumbs, snippets, Prettier format (with `.vue`) and format on
   save, split view (absorbs S-EDITOR-CODE-NAV, -SNIPPETS, -SEARCH-REPLACE, -SPLIT-VIEW).
8. **S-IDE-E2E** — E2E guards for completion, hover, signature help, definition, rename (absorbs part of
   S-EDITOR-UX-GATES).
9. The rest of the Editor lane in `SHORTCOMINGS-EXECUTION-PLAN.md`, in its own order, on the new host.
10. **S-IDE-RETIRE-PAGE** — no page opens the server `/editor` page any more: remove it and `Assets/editor/*`
    except `preview-frame.html`, `preview-frame.js` and `preview-sdk.js`, which the dashboard editor uses.

Coverage: 6 of 6 asks have a slice. Outstanding before any is built: none blocked on Stoney.

## Part E — one test-event library for every test surface (2026-12-06)

Owner, verbatim (2026-12-06): "I don't like the test and run pannel, its too laborous and prone to user
error. This also is the case for all other places with tests. We need to standardize all test events with
realistic fake data using the official shapes, all properly browsable and filterable and orderable uniformly
across all places they are used. And I want you to explain how configuration exposure works and results into
options on the list screens"

### Current state (grounded): 7 test surfaces, 5 different inputs

| Surface | File | What the user does today |
|---|---|---|
| Editor Run & test panel | `components/code-editor/EditorTestRunForm.vue` | Picks a trigger, then types variables as `key=value` per line and arguments as free text. |
| Script page test card | `views/dashboard/scripts/components/ScriptTestCard.vue` | Picks one event from a dropdown, filtered by a guess at what the code reads. |
| Widget fire bar / event tabs | `components/code-editor/fire/useEventTabs.ts`, `EventTabBar.vue` | Edits the raw JSON of one sample per event type, then fires it. |
| Event response Test button | `views/dashboard/event-responses/components/EventResponseTestButton.vue` | One press; always the same single sample. |
| Pipeline Workbench test run | `views/dashboard/pipelines/components/TestRunInput.vue` | Types names with values the steps read as `{name}`. |
| Custom event feed test | `views/dashboard/settings/custom-event-feeds/components/TestFeedDialog.vue` | Sends the feed's own sample payload. |
| Widget test event (API) | `Api/Controllers/V1/WidgetTestEventController.cs` (`GET test-event/samples`) | One sample per event type. |

The shapes are already official: `EventSamplePayloads.cs` holds real EventSub wire payloads (77 keys), run
through the real translators into the domain event a script receives (`TranslatedEventSamples.cs`); events
with no wire format are reflection-built from the Domain type (`ReflectionSampleGenerator.cs`). What is
missing is variety (one sample per type), a shared browser, and a form instead of typed text.

### Design

- **One library, server-owned.** Per event type, a set of named samples ("Tier 3 gift of 50", "Prime sub,
  month 1", "Raid of 1 viewer", "Cheer with emotes"), each built by changing fields of the official sample
  (never a hand-written shape), so every sample passes the same schema the SDK `.d.ts` declares. A test pins
  that every sample of a type deserializes into that type's domain event.
- **Viewer fields read realistic.** Names, colors, badges and avatars come from a fixed fake-viewer set; the
  "no fake community data" rule covers what the dashboard shows as the channel's community, not test input,
  and a sample is always marked as a test.
- **One browser component.** `TestEventPicker`: search box, filter by platform and category (chat,
  community, money, moderation, stream, custom), order by name / category / last used, a preview of the
  sample's fields as a readable card (not JSON), and an Edit fields form generated from the event's schema
  (typed controls, the same field renderer the settings form uses). Raw JSON stays one click away for the
  fire bar only.
- **Runs as one shape.** Every surface sends `{ eventType, sampleId, overrides }`; the server builds the
  event. The `key=value` and free-text inputs go; a command's arguments become a typed field of the chat
  command sample, and "run as" becomes the sample's viewer role.
- **Last real event.** Where the bot has seen a real event of the type, it is offered first (S-EDITOR-LAST-REAL-EVENT).

### Three sample systems today (grounded, 2026-12-06)

- **A. Trigger samples** — `Platform/Eventing/TriggerSampleCatalog.cs` collects every `ITriggerSampleSource`
  (chat command, reward redeemed, timer, custom data, inbound webhook, …); each gives flat `Variables`. Served
  by `GET code-scripts/test-triggers` (`CodeScriptsController.cs:203`) to the editor Run & test panel and the
  Workbench.
- **B. Domain-event samples** — `DevPlatform/TranslatedEventSamples.cs` runs the real EventSub fixtures
  (`EventSamplePayloads.ByWireName`) through the real translators; `ReflectionSampleGenerator.cs` fills the
  events with no wire format. This is what a script receives and what the SDK `.d.ts` declares.
- **C. Widget samples** — `Api/Hubs/Broadcasters/WidgetTestSamples.cs` (640 lines): one instance per widget
  event of the type the live handler sends, hand-valued. Served by `GET test-event/samples` to the fire bar.

### Slices (order)

1. **S-TEST-LIB** (server) — one `TestEventLibrary` keyed by event type: each entry has its category,
   platform, label and N named variants. A variant is the B sample with named field changes (amount, tier,
   count, message, viewer), so the shape is always the official one. A, B and C become projections of a
   variant: the domain event (B) as is, the trigger variables (A) by the handler's own variable mapping, the
   widget payload (C) by the live broadcaster's own mapping, so a test fire and a live event go through the
   same code. One endpoint `GET test-events` returns the entries; the run endpoints accept
   `{ eventType, variantId, overrides }`. Tests: every catalog event has ≥ 1 variant; every variant
   deserializes into its domain type; A and C of a variant equal what the live path makes from that event.
2. **S-TEST-PICKER** (dashboard) — `TestEventPicker` with search, filter, order, preview card, generated
   field form; list sorting through the shared list sort (S-LIST-SORT).
3. **S-TEST-EDITOR** — the editor Run & test panel uses the picker; the variables and arguments boxes go.
4. **S-TEST-SURFACES** — script test card, event response Test (picks a sample, not one fixed), Workbench
   test run, widget fire bar, custom feed test: all on the picker. N of 7 surfaces is the done count.

### Settings on the list screens (the explanation, grounded)

A script or widget declares its settings in code (`nnz.defineSettings({ fields })`). On save the server reads
the call without running the code (`SdkSettingsDeclaration.cs`, esbuild strip + Acornima parse) and parses
the fields (`CustomWidgetSettingsDeclaration.Parse`); a script stores them with its compiled version
(`CodeScriptVersion.SettingsSchemaJson`) and the chosen values on the script (`CodeScript.SettingsJson`).
The detail page renders the form from the fields (`SettingsForm.vue`, on `ScriptDetail.vue` and the overlay
page). A run gets defaults with saved values on top as `nnz.settings` (`CodeScriptSettings.cs:104`).

Gap: no list screen shows them. When a command, reward, timer or event response picks a script as its
reaction, the picker shows only the script's name; every use shares the one set of values. Decision
(Arc, 2026-12-06, on the owner's "results into options on the list screens"): **S-SETTINGS-PER-USE** — the
reaction picker shows the chosen script's declared fields under it, prefilled with the script's values; a
change is stored on that binding as an override, and a run merges declared default → script value → binding
override. Both migration sets; the binding DTO carries `settingsOverrides`.

## Part F — run panel on the left, SDK reference overhaul, command palette (2026-12-06)

Owner, verbatim (2026-12-06):
- "lets put the run and test to the left side. and i want this to be easier and less prone to error"
- "the sdk reference bar needs an overhaul its is not matching the quality bar on many fronts"
- "i also want a command palette that is aware of the page its opened on and filled with relative actions and
  search items for the normal view. it should both act like a normal quick go anywhere and a proper
  vscode/webstorm command palette"

Slices (order):
1. **S-TEST-EDITOR-LEFT** — the Run & test tool window moves to the left tool stripe, and its form is the
   S-TEST-PICKER choice (one event, one variant, generated fields) instead of the key=value and arguments
   boxes. Done when a test run needs no typed key or JSON. Depends on S-TEST-PICKER.
2. **S-SDK-REF** — the SDK reference tool window gets an audit against the quality bar first (Sleak, the
   shadcn catalogue, WebStorm's documentation popup and structure view as benchmarks), each finding a row,
   then the overhaul. The audit file is the record.
3. **S-PALETTE** — one command palette (Ctrl+K in the dashboard, Ctrl+Shift+P / Ctrl+K in the editor) on the
   shadcn `Command` parts in `components/ui/command/`. Two sources: go-anywhere (pages, commands, scripts,
   viewers, as spec N2 in `user-flow-behavioral-spec-2026-10-03.md`) and the actions the open page registers
   (a page registers its actions the way a part registers a shortcut in `useShortcut.ts`), so the list is
   aware of the page. In the editor, the editor's own commands (Monaco actions, tool windows, files) lead.
   Each row shows its shortcut; a role-locked action shows greyed with its reason.

## Part I — the widget preview helps you design (2026-12-07)

Owner, verbatim (2026-12-07):
- "Widget preview and it's event triggers based on what they actually subscribe to?"
- "The widget preview should be helpful in designing it too"

Today (grounded): the widget draws in a frame as wide as the panel, not at its OBS size, so `vw`/`vh` and every
position differ from stream; the background is the dashboard's own; a setting can only be changed on the overlay page.

Slices (order):
1. **S-PREVIEW-STAGE** — the widget draws at its real OBS size and is scaled to fit, with a size choice (its own,
   1080p, 720p, vertical, custom), fit or 100%, and a background choice that shows contrast on light, dark and busy
   pictures. Absorbs S-EDITOR-PREVIEW-SIZES.
   **S-PREVIEW-LOOK** (directly after it) — the preview looks like the live overlay page. Today it does not: the
   live page (OverlayHostController `RenderBundlePage` style line, `/overlay/theme.css`) and the live SDK
   (OverlaySdkController `applyTheme`, `applyLayout`, `applyFit`) set the theme, the colors, the margins, the scale
   and the page fit; `preview-sdk.js` and `frame-document.ts` have none of it, and give text the dashboard's color.
   One shared look script serves both SDKs, so they cannot drift.
2. **S-PREVIEW-SETTINGS** — the widget's settings form beside the preview; a change shows at once (`__nnzSettings`)
   and is stored only on Save. Fields follow `defineSettings` as it is typed.
3. **S-PREVIEW-REPLAY** — play the last event again with one key, and again by itself after each rebuild, so a style
   change to an alert is seen without firing it by hand.
4. **S-EDITOR-ELEMENT-INSPECTOR** (existing slice) — click an element to open its code, with its box and spacing.
5. **S-PREVIEW-BACKDROP** — your own screenshot, or the current OBS scene, behind the widget.

## Part H — the SDK typings are real TypeScript files, not C# strings (2026-12-06)

Stoney, 2026-12-06, verbatim, on `SdkRuntimeSurface.cs`: "wtf is this madness? ... can you not make a proper
asset file that just has an injection where it needs custom data? what is this nonsense?! how is this typesafe
or testable", then, on a search showing 810 `.AppendLine` results: "dear god...".

Count 2026-12-06: 799 `Append` calls write TypeScript in 6 files of `Infrastructure/DevPlatform`:
SdkRuntimeSurface.cs (about 717), TypeScriptDefinitionWriter.cs 32, StreamMetricTypeScript.cs 24,
ActionParamsTypeWriter.cs 11, TemplateHelperTypeScript.cs 9, WidgetSettingsTypeWriter.cs 5.

5. **S-SDK-ASSETS** — the fixed SDK surface (script runtime, widget runtime, web globals) moves into `.d.ts`
   files shipped as embedded resources. What comes from data (events, settings, action params, template
   helpers, stream metrics) stays generated, as named types the fixed files refer to, so a fixed file is
   never spliced. A test runs the TypeScript compiler over every emitted context, so a broken type fails CI.
   Done when the 6 files hold no hand-written TypeScript and the emitted text of every context is unchanged
   or only reformatted, proven by the fixture tests.

## Part G — settings move to defineSettings, links become asset pickers (2026-12-06)

Stoney, 2026-12-06, verbatim, with a screenshot of the BSOD widget's "Sounds and images" group (15 link
boxes holding `/api/v1/assets/file/...`): "these settings are still defined by the old system, can you
convert all my scripts to use the new config system, and also make the urls not a url but a proper asset
picker?"

Found 2026-12-06: the `asset` picker kind exists (`AssetOptionProvider.cs`), but its value is the asset id,
not a file link, it cannot limit the list to sounds or images, and a widget reads plain link strings.

Stoney, 2026-12-07, verbatim: "And did you convert all the widgets including my custom ones to the new
system like I asked for?"

Counted on the live channel 2026-12-07: the 6 custom widgets that had a `settings.json` now use
`defineSettings` (saved values, ids and links unchanged); Timer and the 22 scripts declare no settings. The
settings form shows a file picker for a link to an image or a sound, recognized by its key or file ending.

Stoney, 2026-12-07, verbatim, on the file picker in the settings form: "I think assets for an overlay should
just be part of the code editor. Like, it's okay-ish what you've done. Like, it's much better than what it
was, but it's super chaotic and it's now in 2 places. So I think we should just have a drag and drop system,
just like VS Code, where files just become part of the code. I think that would be much better, and you just
import an image."

4. **S-PROJECT-ASSETS** — an image or a sound is a file of the widget's project. It is dropped into the editor's
   file tree (from the computer, onto a folder), shown there with a preview, and imported in code:
   `import qr from './assets/qr.png'` gives a working link, typed, in the build and in the preview. BSOD and
   Feather Alert then import their files, and their file settings leave the settings form, so a file lives in
   one place. Replaces the earlier plan for a file field in `defineSettings`.
   Plain HTML widgets get the same (Stoney, 2026-12-07: "plain HTML does not mean we cannot build it behind the
   scenes. Plain HTML is for the user. [...] The only thing that matters is how the user writes the code."). Normal
   web code works with project files: `<img src>`, `srcset`, `<link>`, `<script src>`, `import`, CSS `url()` and
   `@import` (one page builder, `Content/Widgets/Html/html-page.js`, run by the bot's build and the preview), and a
   path set from a script (`img.src = 'assets/qr.png'`, `new Audio('assets/ding.mp3')`, `fetch`), which the
   overlay SDK resolves while the page runs. `NomNomz.asset(path)` gives the link itself.
   Code from an outside address (`import 'https://...'`, `<script src="https://...">`) is refused in the preview and
   on save (Stoney, 2026-12-07: "I think it's better to only allow our own assets for the time being.").
   **Later, not now: S-CURATED-IMPORTS** — a curated set of libraries under a prefix, as `node:` does in Bun, in
   place of any random URL.
5. **S-SETTINGS-VALUES** — one definition that is also the values. Stoney, verbatim: 2026-12-06 "Can we use that
   define settings methods or function also as a return type for the actual values? So it becomes both a
   declaration for the form and the actual value object that is fully typed. Basically how vue prop definitions
   work"; 2026-12-07 "i think the config input is too complicated and should be made easier, any ideas?" and, on
   Feather Alert, "here i have the old as any and also 2 definitions, so please clean it all up".
   `const settings = NomNomz.defineSettings({ rainbow: true, speed: field.number(5, { min: 1, max: 10 }) })`.
   - The property name is the key. A plain value gives the control, the type and the default: true/false, number,
     text, list of texts. A plain nested object is a group, typed to its last value.
   - A `field.<kind>(default, options)` call gives what a plain value cannot: a label, help, a section, limits,
     choices, a color, a picker. The server reads these calls from the code and never runs them.
   - The returned object is Vue reactive in an overlay, so no widget keeps its own `cfg` or calls `onSettings` to
     fill one. Saved values and keys stay.
   - The preview answers `data.storage(key)` with the channel's real value (Stoney, 2026-12-07: "my feather widget
     also does not display anything": live it works, the preview had no holder to show).
   - An event the streamer's own script sends (`feather.show`) has no example, so Fire sent `{}` and Feather Alert
     drew nothing (Stoney, 2026-12-07, a screenshot of three fired events and an empty preview). The bot keeps the
     last real data of each own event a widget received, and Fire sends that. Until one was sent, Fire says the
     event has no example data and opens its data tab. Feather Alert gets its three examples as `events/*.json`.
   - The SDK panel shows a setting with its real type, not "unknown".
   - His 6 custom widgets move over: no `as any`, no second definition, no AGPL line.
6. **S-SETTINGS-BUILTIN** — Stoney, 2026-12-07, verbatim: "please also convert the system widgets to the new code
   syntax". All 26 (25 in `Assets/`, plus `Bundles/chat_overlay`) declare their settings with `defineSettings` in
   their own code, in place of `WidgetSettingsSchemaProvider.FieldsFor`, and read the returned values in place of
   their own `cfg`. The declaration first needs translated words (en and nl keys), `showWhen`, and the shared theme
   and layout fields. Every form keeps the same fields, defaults and words, proven by comparing the old and new
   schema of each widget.
   Stoney, 2026-12-07, verbatim: "system widgets need to account for the budget constraints for the subscription.
   so its best to keep them in one file". So a system widget is one `.vue` file that holds its form, code, drawing
   and styles. It adds no image or sound to the channel (`channel_asset_storage_bytes`, 25 MB on hosted_free) and
   no bot script (`sandbox_exec_ms`, 0 on hosted_free).
   Stoney, 2026-12-07, verbatim: "please structure them in a way that is clean and organized". Every file has the
   same order: imports, settings, types, state, computed values, functions (one job each), event handlers, start
   and stop; then the template; then the styles. One short comment at the top says what the widget shows. A test guards this for every catalogue entry. The 25 in
   `Assets/` are one file each today; `Bundles/chat_overlay` is seven files, is in no gallery row, and folds into
   one file in the same slice.
7. **S-EDITOR-LINT** — Stoney, 2026-12-07, verbatim: "can we also add semicolon linter?" and "can we just apply all
   the strict rules, to make it easier than me nitpicking manually hahah". The editor runs his published
   `@nomercy-entertainment/strict-typescript` rules on every `.vue`, `.ts` and `.js` file, so no rule is copied here.
   - ESLint's browser build (`eslint/universal`) runs in its own worker, loaded after the editor opens. The build
     reads the rule list from `strict({ vue: true, typeChecked: false })`, which itself only runs in Node.
   - A broken rule is a warning: it never stops a save. One quick fix per warning, and one that fixes the whole file.
   - A "Strict rules" switch in the editor settings, on by default.
   - Off for widget files: `vue/multi-word-component-names` (the entry is always `index.vue`).
   - Measured on Feather Alert, 2026-12-07: 284 warnings, 159 of them semicolons; the automatic fix leaves 27 (names
     of one letter, `any`, long lines).
   - The system widgets (item 6) pass the same rules, held by a test.

---

<!-- merged-from: design/sleak-review-2026-08-22.md | last change 2026-09-30 -->

# Sleak review — dashboard (rendered, dev.nomnomz.bot, 2026-08-22)

Judged on rendered pixels (owner's Chrome, 1920×963, dark theme, Dutch locale), authenticated as the
owner. Screens walked: landing, Dashboard/Home, Commands (+ "Nieuw commando" dialog), Chat,
Moderation, Settings. Six routes — the shell, the card/list/dialog primitives and the
form pattern repeat everywhere, so the findings below are systemic, not per-screen; a second pass
over Overlays / Economy / TTS / Integrations would add instances, not categories.

## Context
- Product: multi-platform bot management dashboard; audience = streamers, moderators and viewers —
  streamers and moderators live in it for hours; dense data, frequent small edits.
- Constraints: shadcn/ui (new-york) ported 1:1 to Compose; neutral base; accent derived at runtime
  from the user's Twitch chat colour (here: pure red `#FF0000`-ish → a deep maroon tint).
  `DesignSystemStyleGuardTest` forbids raw hex/dp in feature screens.

## Findings

### Color — intentional accent use (core rule 3)
- **High** Accent hierarchy is inverted. On Commands every row's enable toggle is full-accent (10+
  red pills per screen) while the primary action of the screen ("+ Nieuw commando") and the dialog's
  primary ("Aanmaken") are neutral grey. Same on Chat ("Versturen" grey), Moderation ("Toevoegen"
  grey), Settings ("Opslaan" grey). The eye is pulled to 10 toggles and away from the one task.
  → Toggles use the neutral "on" state (as Settings' auto-join toggle already does — the two
  screens disagree today); the single primary CTA per screen gets the accent.
- **High** Chat usernames render the raw Twitch chat colour at full saturation on the near-black
  ground (`Stoney_Eagle` in pure red, `NoMercyBot_` in pure red). Readable but glaring, and the same
  red as the accent, so usernames compete with selection/active states. (Also in the widget audit
  §2: no contrast adjustment anywhere.) → Clamp chat colours to a minimum contrast + cap chroma in
  dark/light themes (the same helper the chat widget needs).
- **Medium** The runtime accent derived from a pure-red chat colour lands on a maroon that reads as
  "destructive" in a dark UI: the active sidebar item and the active tab look like error states.
  → Derive the accent with a lightness/chroma floor so a saturated chat colour yields a usable
  accent, and keep destructive red a distinct, reserved token.

### Layout & spacing / hierarchy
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

### Components / UX states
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

### Typography & contrast
- **Medium** Secondary text (descriptions under command names, helper lines under inputs, "Je kanaal
  in één oogopslag") is a mid-grey on `#0b0b0b`; at 13 px it sits around the WCAG AA floor — check
  APCA on the rendered pixels before sign-off (Sleak contrast rule). → Raise `muted-foreground` one
  step for 13 px text, or bump helper text to 14 px.
- **Low** Title sizes are consistent (28 px page title, 16 px card title); good. Dialog title and
  labels are well weighted.

### Concentric radius (core rule 1)
- **Low** Visually: cards ≈ 8 px, inputs inside cards ≈ 6 px with 16 px padding → should be 0 or the
  inner radius should drive (8 − 16 < 0 ⇒ inner elements should be square-ish or the card radius
  larger). Dialog ≈ 10 px with 24 px padding and 6 px inputs is in the same situation. Not wrong
  enough to read as broken, but not concentric. → Decide once in tokens: card 12 / padding 16 →
  inner 4 (or inner 8 → card 24 when padding 16), and apply to dialog/sheet/list rows.

### Motion
- Not assessed on pixels (no interaction recording); Compose defaults only. No finding.

### Copy (action-first)
- **Low** Mixed Dutch/English in the same list: command descriptions are English ("How old the
  caller's Twitch account is") under Dutch chrome — these are user data, acceptable; but the bot's
  own reply copy in chat is English while the UI is Dutch (personality tone has no locale). → Tone
  catalogue per locale (ties to the `Channel.Language` finding — it is written, never read).

## Applied changes
None — review only, per the "stabilize first, don't add" directive. Every item above is queued:
colour/hierarchy/destructive-confirm/form-width items → queued as S080 (Phase 7) in
`SHORTCOMINGS-EXECUTION-PLAN.md`; the picker/raw-text items ride on S043 (Phase 3 form
infrastructure); the Home activity feed and Settings tabs are covered by S072.

## Remaining notes
- Six screens rendered; the remaining routes share the same primitives. A focused second pass
  should render: Overlays (widget rows + settings form), Economy (catalog form), TTS, Integrations
  cards, Pipelines step dialog — the screens where the catalogue/form work of S043 lands.
- APCA/contrast numbers were not measured (canvas-rendered Compose; no DOM to sample). Do it with a
  pixel sampler on the screenshots in `scratchpad/sleak-*.png` before the colour token change ships.
- Evidence: the Chat screen shows the A4 voice bug live ("No voice matched 'set AnaNeural'" /
  "en-US-AnaNeural") — the audit finding reproduced on the owner's channel.

---

<!-- merged-from: design/ui-placement-ledger-2026-10-11.md | last change 2026-10-28 -->

# UI placement ledger (2026-10-11)

This ledger lists every feature of the bot, its place today, and its place in the new layout from `ui-restructure-research-2026-10-11.md` section 3. It places things into that layout. It does not redesign it. Floors use the user-visible role names (Lead Moderator, never Super Mod). Slice IDs name the plan slice that builds the move. A dash means nothing changes. Sources: the L1 app census (routes), the L2 server census (operations, built-ins, overlay kinds, event types), `builtins_raw.txt` and `eventsub_types.txt`.

## Pages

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

## Server operations without a screen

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
| POST /auth/twitch/device/poll (A) | Auth | no screen | device API: device-code sign-in poll (the sign-in button Use a device code instead calls the provider form, AuthApi.kt:96) | - |
| GET /auth/{provider}/authorize (B) | Auth | no screen | OAuth start or callback (launcher, not a screen) | - |
| GET /auth/{provider}/callback (A) | Auth | no screen | OAuth callback | - |
| POST /auth/{provider}/device/poll (A) | Auth | no screen | device API: device-code sign-in poll (the sign-in button Use a device code instead calls the provider form, AuthApi.kt:96) | - |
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
| GET /sdk/event-catalog (A) | Developer SDK | no screen | SDK endpoint (script editor typings and event catalogue; editor use at CodeScriptsController.kt:278 per the census note) | - |
| GET /sdk/types.d.ts (B) | Developer SDK | no screen | SDK endpoint (script editor typings and event catalogue; editor use at CodeScriptsController.kt:278 per the census note) | - |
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

## Built-in commands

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

## Overlay kinds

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

## Events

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

## Counts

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

---

<!-- merged-from: design/ui-page-drawings-2026-10-11.md | last change 2026-10-11 -->

# Page drawings — the new dashboard layout (2026-10-11)

Wireframes of the most important pages in the new layout. They draw what
`ui-restructure-research-2026-10-11.md` describes (sections 3 to 7). The paper wins when the two differ.
Status: part of S-IA-SPEC. The owner gave his yes on 2026-10-11 (see the psychology check, section 10).

## Legend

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

## 1. The shell and Home, live (broadcaster, wide screen)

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

## 2. Home, prep (broadcaster, offline)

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

## 3. Live, Deck (the shenanigans board)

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

## 4. Live, Chat with the viewer card (moderator)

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

## 5. People, Queue (one queue for everything that waits for a moderator)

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

## 6. Build, Commands (list and editor)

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

## 7. Live, Stream, Info & presets (more than one platform)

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

## 8. Phone (under 600 dp)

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

## 9. Viewer: My channels and a channel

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

## 10. Dashboard psychology check (2026-10-11)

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

---

<!-- merged-from: design/user-flow-behavioral-spec-2026-10-03.md | last change 2026-10-05 -->

# NomNomzBot user flow: behavioral change spec

> Binding input for the **UF** slices in `SHORTCOMINGS-EXECUTION-PLAN.md` (`S-UF-*`). Behavior only: what the product must do, not how to code it. Researched from source at `cffd5d7b2`, 2026-10-03; re-checked against `22072b7b3` when the slices were planned. Readable and narrated copy: https://claude.ai/artifact/AgV92MvRWCNjipL5APn92w

Oct 3, 2026 · @Stoney

NomNomzBot serves four people in four states of mind with one calm, settings-style interface: a streamer preparing, a streamer performing, a moderator under pressure, and a viewer in chat. It does not change shape between them. The five changes that matter most:

1. **End setup on proof.** The first run ends with the bot answering `!ping` in the streamer's own chat, confirmed on screen, within 2 minutes (F3). Today nothing ever says the bot works.
2. **Give Home a live mode.** Viewers, uptime, the ad countdown and the queues lead while live; preparation leads while offline (H1). Today the page is identical in both states and its numbers freeze after going live.
3. **Never lose work or points silently.** Editors stay open until the server answers. Changed forms ask before closing. Failed redemptions refund (A1, V4).
4. **Undo instead of confirm.** One safety ladder decides between none, Undo, delayed send, confirm and type-to-confirm by reversibility and reach (X2). Today a cross-channel ban costs as little as a message delete, and a held-message ban fires in one click.
5. **Answer every viewer, briefly.** Cooldowns say how long, denials say who can, giveaways and games report in chat, and replies are prioritized so the bot never floods or answers late (V1 to V6).

How to read it: each change has an ID (F first run, N navigation, H home, A authoring, O overlays, M moderation, I integrations, V viewers, X cross-cutting). Each says what happens **today**, citing the source file and line at commit `cffd5d7` (3 Oct 2026), then the exact behavior to build, and often a **done when** check. The P codes refer to the principles in the next section. This spec covers behavior; correctness bugs stay in the existing usability ledgers, which it cites rather than repeats. It was written from the source code, not from a running instance, so rendered details (exact pixel layout, scroll behavior) should be checked on the client when each item is built.

## Who uses it, and in what state of mind

The same person uses NomNomzBot in very different mental states, and most current friction comes from serving every state with one calm, settings-style interface. Every change in this spec is tagged with the state it serves and the principle it applies.

| Person and state | Where their attention is | What they need from the app | What breaks them |
| --- | --- | --- | --- |
| Streamer, offline (prep) | Fully on the dashboard, minutes to spare | Confidence that what they build will work live, without embarrassment | Blank forms, jargon, no way to see the result before going live |
| Streamer, live (performing) | Camera, game and chat first; dashboard on a second monitor or phone, in 1 to 2 second glances | One-tap actions, status readable at a glance, nothing that asks to be read | Dialogs, small targets, pages that look the same live and offline |
| Moderator, live (vigilance) | Chat feed, often for several channels, under time pressure | Context at the moment of judgement, speed, a way back from mistakes | Hover-only actions, confirmations on every click, losing their place, alert floods |
| Viewer, in chat | The stream and chat, never the dashboard | To be noticed within seconds, to know why something did not work, to feel the queue is fair | Silence after a command, bot spam, opaque queues and draws |

### Principles applied

| Code | Principle | What it means in NomNomzBot |
| --- | --- | --- |
| P1 | Mode matching | The dashboard has a prep layout and a live layout, and switches when the stream state changes. |
| P2 | Time to first value | A new streamer sees the bot answer in their own chat within two minutes of signing in, before any configuration. |
| P3 | Defaults are decisions | Every choice arrives pre-filled with the recommended answer; the user confirms instead of composing. |
| P4 | Recognition over recall | Variables, users, commands, sounds and widgets are picked from lists, never typed from memory. |
| P5 | Preview before commit | Every authored response shows the exact chat line, alert or TTS line it will produce, with real sample data, before saving. |
| P6 | Undo over confirm | Reversible actions run immediately with a timed Undo; confirmation dialogs are reserved for actions nothing can reverse, so they keep their meaning. |
| P7 | Feedback where the eye is | Every action changes something visible at the spot the user acted, within 1 second; nothing succeeds or fails silently. |
| P8 | Progressive disclosure | Each persona sees the few surfaces they use weekly; the rest sits one search or one click away, not in a 45-item sidebar. |
| P9 | Targets for stress | Live actions are large, keyboard-reachable and never hover-only (Fitts's law under divided attention). |
| P10 | Signal over noise | One ranked attention inbox, duplicates collapsed, severity decides whether something interrupts. |
| P11 | Be seen, be fair | Viewers get a personal acknowledgement fast, see their place in any queue, and can see how draws are decided. |
| P12 | Familiar conventions | Where streamers already know a pattern from other chat bots (`!commands`, `{user} variables`, `!sr`), keep that pattern. |

## First run: sign-in, setup and the first "it works"

Today nothing in the app ever tells a new streamer that the bot works. On self-host the first working reply in chat takes 10 or more clicks, two Twitch sessions and 5 to 15 minutes, and the wizard blocks on a bot account that the copy calls optional. The changes below cut setup to the decisions that cannot be defaulted and end it on a visible proof.

### F1. Ask why they came before installing anything (P3)

Today: any login without an owned channel creates and onboards a channel, so a viewer who signs in for the D4 free account becomes a broadcaster with the bot installed in their own chat (`server/.../AuthService.cs:375-397`).

Change: after the first sign-in, show one screen, "What do you want to do?", with three cards:

- **Run the bot on my channel** installs the bot.
- **Moderate a channel** lists the channels the user moderates that already have the bot.
- **Manage my viewer profile** opens the viewer home (F8).

The recommended card is pre-selected:

- Moderate, when the user already moderates a channel that has the bot installed.
- Run the bot, in every other case.

Only **Run the bot on my channel** creates a channel, subscribes EventSub topics and seeds defaults. The choice can be changed later from the profile menu ("Add the bot to my channel").

### F2. A two-step self-host wizard that remembers where you were (P3, P2)

Today: 6 steps, in this order: Twitch app, bot account (required, blocks Next at `SetupController.kt:470-474`), Spotify, Discord, YouTube, Review. The review step asks for a BCP-47 language code and an IANA timezone as free text. Progress lives only in memory, and a reload after step 1 skips the rest of the wizard for good (`App.kt:132`).

Change: the wizard keeps only what cannot be defaulted.

1. **Twitch app.** **Use the shared NomNomzBot app (recommended)** is the pre-selected primary button. "Use my own Twitch app" is a collapsed secondary option with one line: "For full independence from NoMercy. Takes about 5 minutes on dev.twitch.tv." Client ID and secret appear only after expanding it, with numbered steps and the exact redirect URL to paste, plus a Copy button.
2. **Sign in as the streamer.** This creates the channel.

Everything else leaves the wizard:

- The bot account moves to F4.
- Spotify, Discord and YouTube move to the Get started checklist and Integrations.
- Command prefix is `!` with no question asked.
- Language comes from the browser locale, timezone from the browser's zone. Both are editable later in Settings as a dropdown and a searchable picker.

Wizard progress is saved on the server after every step. A reload resumes at the same step with the typed values restored. `onboardingComplete` becomes true only after step 2 succeeds.

### F3. End setup on a proof, not a dashboard (P2, P7)

Today: after sign-in the user lands on Home. The bot may or may not be in chat, and may or may not be a moderator (on self-host it is only modded when `Twitch:BotUsername` is configured, which the wizard never asks for).

Change: the last screen of onboarding is **Your bot is in your chat**, and it shows live status as it happens:

1. A row per platform: "Joining chat…", then "In chat", then "Moderator" or "Not a moderator yet". It updates from the hub, not by polling.
2. If the bot is not a moderator, show the exact line to type, `/mod nomnomzbot`, with a Copy button and one sentence on why: "Moderators aren't slowed down by Twitch's chat limits." The row turns green as soon as the bot sees the mod grant.
3. A primary button, **Say hi in chat**. The bot types "NomNomzBot is here. Try !commands" (editable before sending) and a small embedded chat shows the line arrive.
4. A prompt, "Now type !ping in your chat." When the bot sees it, the screen confirms "It works. The bot answered in 0.4 s." with the real latency.
5. Two buttons follow: **Set up alerts** (primary, goes to F5) and **Go to dashboard** (secondary).

The screen can be skipped with "I'll do this later", which marks Get started step 2 as not done. Done when a new SaaS streamer reaches the confirmed `!ping` within 2 minutes of the first click.

### F4. The bot account is optional, and the choice is shown as the chat line it produces (P3, P5)

Today: the bot account step cannot be skipped on self-host. It tells the user to log into Twitch as the bot in the same browser. Then the streamer sign-in uses `forceVerify: false` (`AuthService.cs:172`), so Twitch can silently authorize the bot account as the streamer.

Change:

- The bot types as the streamer's own account until a bot account is connected. The D5 line prefix defaults to `*`.
- Offer the bot account in two places: as an optional Get started step, and in Integrations. Present it as a choice between two rendered chat lines, not as an account concept:
  - "Stoney\_Eagle: \* Thanks for the follow, Ana!" (your account, with marker)
  - "NomNomzBot: Thanks for the follow, Ana!" (separate bot account)
- Both the streamer sign-in and the bot sign-in use `force_verify=true`. After each one, show the account Twitch returned: "Signed in as NoMercyBot\_. Is this your bot account?" with **Yes** and **Use a different account**. If the bot sign-in returns the streamer's own account, refuse it with "That's your streamer account. Sign in with the bot's account instead."
- The bot sign-in instructions say "Open twitch.tv/activate in a private window and log in as the bot there." That way the user's main Twitch session stays the streamer.

### F5. Defaults that do something on the first stream (P2, P3)

Today: the follow, sub, gift sub, resub, cheer and raid chat lines are on from the first minute. They are on through the platform defaults (`PlatformEventResponseDefaultsSeeder.cs:29-48`), even though each channel row is stored disabled and only follows that default (`EventResponseDefaultsSeeder.cs:85-88`). Nothing tells the streamer, so the first time they learn about these lines is when the bot types one live. Every recognition response for regulars starts off: first-time chatter, returning chatter, watch streak. `!sr`, `!skip`, `!queue`, `!volume` and `!song` are seeded **enabled** with no music provider connected (`DefaultCommandsSeeder.cs:47,90`).

Change:

- Keep the core alert chat lines on, and show them, by name, on the **Set up alerts** screen that follows F3. Each line gets its own toggle and the chat line it produces, rendered in the channel's tone with a sample name: "Welcome to the raid, Ana and her 12 viewers!" The user never discovers a line the bot typed without being told it would.
- On the same screen, offer two recognition responses, pre-checked: **Welcome first-time chatters** and **Celebrate watch streaks**. Returning-chatter greetings stay unchecked, because in a busy chat they are the ones most likely to read as spam.
- Overlay output and sounds for these events stay off until the user adds the alert overlay (Get started step 3).
- Seed music commands **disabled**. When the first music provider connects, show one prompt: "Turn on song requests? Viewers can use !sr in chat." with **Turn on** and **Not now**.
- Seeded fun presets (`!8ball`, `!hug`, ...) stay enabled, but are tagged "Starter" in the Commands list. They do not count as the user's own commands for the Get started checklist. Today they hide that card entirely (`HomeController.kt:178`).

### F6. Ask for Twitch permissions at the moment they are needed (P4)

Today: the Features page shows raw scope strings ("Required scopes: channel:read:redemptions ...") and a **Grant scopes** button on every row (`FeaturesScreen.kt:206-245`). Scopes appear in four places (the Integrations banner, Settings Permissions, Settings White-label and Features). Toggling a feature never checks scopes, so it fails later, at use.

Change:

- Toggling on a feature that lacks a scope opens a small inline step instead of switching on: "Channel points needs permission to read and manage your rewards on Twitch." with **Allow on Twitch**. After the grant returns, the toggle completes by itself. Cancelling leaves it off.
- Scope strings move behind a "Technical details" disclosure.
- Keep one Permissions view (in Settings). The other three places link to it.

### F7. Honest errors and a fast return (P7)

Today: an unreachable server reads "Sign-in failed. Please try again." (`ConnectController.kt:386`). An encryption-key change shows "Your Twitch connection has expired" (`ConnectController.kt:878`). Expired, denied and failed device codes share one message. Every load, returning ones included, holds the splash for at least 1.2 s (`App.kt:59`).

Change:

| Cause | Message | Action |
| --- | --- | --- |
| Server unreachable | "Can't reach your bot server at bot.example.com." | Retry; on desktop also Use a different server; always Sign out |
| Encryption key changed | "Your bot's saved sign-ins were reset because its encryption key changed." | Reconnect Twitch, then Reconnect bot account |
| Device code expired | "That code expired after 10 minutes." | Get a new code |
| Device code denied on Twitch | "Twitch says access was declined." | Try again |

- A returning user with a valid session sees the shell at once with skeleton content, no minimum splash time.
- The "Backend URL" field shows only in the desktop app, never on the web (`ConnectScreen.kt:210-217`).

### F8. A viewer's first visit is about them (P11)

Today: a pure viewer sees an empty channel switcher and "You're not connected to any channel yet" (`strings.xml:19`). Participant home calls a Moderator-only stats endpoint and shows the 403 text.

Change: the viewer home lists every channel on this instance where the viewer has history. One card per channel shows the balance (with the currency name), watch streak, rank on the leaderboard, and current song request, if any. Below the cards come the cross-channel settings: TTS voice, pronouns, linked platforms, and data and privacy. A viewer with no history sees "Chat in any channel that uses NomNomzBot and it will show up here" with a list of channels that are live now.

## Dashboard home and navigation

The home page looks the same live and offline, and the sidebar shows a broadcaster 45 pages in 9 groups, all expanded. The changes below give the home page two modes and cut what each persona sees to the pages they use. Paths are relative to `app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/`.

### N1. Persona-shaped sidebar (P8)

Today: every page the role can read is listed, 45 for a broadcaster, 37 for a moderator (`feature/shell/nav/ShellNav.kt:113-202`). Groups with more than two pages start expanded (`feature/shell/ui/ShellScreen.kt:859-873`). Chat holds 12 unrelated pages, including Overlays, Pipelines and Code Scripts.

Change:

- Add a **Pinned** group at the top with at most 8 pages. The defaults depend on the role:
  - Broadcaster: Dashboard, Chat, Commands, Event Responses, Overlays, Music, Moderation, Settings.
  - Moderator: Dashboard, Chat, Moderation, Review Queue, Viewers, History, Song Requests, TTS.
  - Editor: Dashboard, Commands, Event Responses, Timers, Overlays, Pipelines, Sound Clips, Chat.
- Every nav item gets a pin/unpin control in its right-click menu and its overflow menu. The pinned set is saved per user per channel.
- Regroup the rest by job. A page belongs to the group that names the job it serves, not where it was built.
  - Chat: Chat, Multi-Chat, Commands, Chat Triggers, Voice Triggers, Timers, Quotes, Random Responses.
  - Stream: Overlays, Event Responses, Schedule, Analytics, OBS, VTube Studio.
  - Automate: Pipelines, Code Scripts, Custom Events, Webhooks, Automation, Federation.
  - Moderation, Loyalty, Audio, Community and Setup stay as they are.
- Merge "Alerts & Events" into Event Responses as a filter chip **On-stream alerts**. The glossary already defines an alert as the output of an event response. Two entries for one concept force the user to guess which one holds the thing they want.
- Every group starts collapsed except Pinned and the group holding the active page. The expanded state is saved per user. Setup opens in one click (fixes the two-click toggle at `ShellScreen.kt:882-885`).
- No two pages share an icon (today ChatTriggers/EventResponses, Timers/Schedule and MultiChat/Community do, `ShellScreen.kt:1521-1548`).

Done when a fresh broadcaster sees at most 8 pinned items plus collapsed group headers above the fold at 1080 px height, and a moderator never sees Followers, Subscribers or Donations tiles.

### N2. Command palette (P4, P9)

Today: there is no search and no keyboard shortcut anywhere in the shell.

Change: Ctrl+K (Cmd+K on macOS) opens a palette from any page. It also opens from a search field at the top of the sidebar.

- It searches five kinds of result: pages, actions, viewers, commands and channels.
- Actions take arguments inline: `timeout <name> 10m`, `ban <name>`, `title <text>`, `ad 60`, `clip`, `marker`, `skip song`, `raid <channel>`.
- When the query is empty, it lists the last 5 used items first.
- Each result row shows its shortcut, so users learn the shortcut by using the palette.
- An action that needs a role the user lacks is listed greyed with "Needs Editor" instead of hidden. Users then learn why they cannot do it.

Done when every live action in the H3 table can be run from the palette without touching the mouse.

### N3. Queue badges on nav items (P7, P10)

Today: nav items carry no counts (`ShellScreen.kt:1130-1185`), so a growing queue is invisible until someone opens the page.

Change: show a numeric badge on Queue (M6, which absorbs held AutoMod messages, TTS approvals, media share, unban requests and reports) and on Song Requests. The count comes from the same live push that updates the page.

- The badge is neutral grey while the oldest item is under 60 seconds old.
- It turns accent once the oldest item passes 60 seconds. Waiting viewers are the thing worth noticing.
- A collapsed group shows the sum of its children's badges on the group header.

### N4. Channel switching for moderators of many channels (P8, P9)

Today: the switcher is an unsorted dropdown. Switching replaces the whole shell with a splash (`ShellScreen.kt:296`). The header's live dot is hardcoded green (`ShellScreen.kt:951-959`). The channel is not in the URL.

Change:

- Sort the list as live channels first (by viewer count), then the rest alphabetically.
- Show a search field once the user has more than 5 channels.
- Ctrl+1 to Ctrl+9 jump to the first nine channels in that order.
- Switching keeps the sidebar and the current page. Only the content area shows a skeleton while it loads. If the target channel lacks the current page, open its Dashboard and show the toast "Commands isn't available on \<channel>".
- The header dot is red when the channel is live and grey when offline. It updates from `StreamStatusChanged`.
- Put the channel in the URL: `#/c/<channel-login>/<page>`. A link shared between two moderators then opens the same channel and page.
- Remove the duplicate identity block at the bottom of the sidebar. The profile menu moves into the channel header's dropdown.

### N5. No silent route fallback (P7)

Today: an unknown or forbidden route quietly lands on Dashboard (`ShellScreen.kt:344-357`).

Change: render the requested page's title with one line, "You need Editor or higher to open Pipelines. Ask the broadcaster for access.", and a **Back to Dashboard** button. Browser Back on the first shell page must not sign the user out. Instead it shows "Press Back again to sign out" for 3 seconds.

### H1. Two home layouts: Prep and Live (P1)

Today: the layout never changes. `StreamStatusChanged` only flips `isLive` (`feature/home/state/HomeController.kt:311-314`). After going live, uptime shows "—" and the viewer count stays frozen until a reload. Eight equal stat tiles sit above the live state (`HomeScreen.kt:405-407`).

Change: Home renders one of two layouts and swaps within 2 seconds of the stream state changing. Swapping needs no reload and has no animation beyond a 150 ms crossfade.

**Live layout**, top to bottom:

1. **Live strip**, one row. It holds:
   - a LIVE pill;
   - uptime, ticking every second on the client;
   - concurrent viewers in large type, with a small up or down delta against 5 minutes ago;
   - one chip per live platform with its own viewer count, so the D1 promise of one channel on many platforms is visible;
   - the next ad as a countdown ("Ad in 4:12") with an inline **Snooze** button. `nextAdAt` is loaded today but never rendered.
2. **Needs you now**: the attention inbox (H4), shown only when it holds items.
3. **Live actions**: one row of large buttons, in this order: Mark moment, Clip, Poll, Prediction, Run ad, Raid, Edit title. Each shows its keyboard letter (M, C, P, R, A, D, T).
4. **Active poll or prediction**, while one runs: live bars per option, time left, and an **End** button. This replaces the xs text line at `HomeScreen.kt:1188-1205` and the separate Chat poll card.
5. Two columns:
   - Left: the live activity feed. It updates on push, collapses identical consecutive events into one row ("Stoney\_Eagle redeemed TTS ×12, last 21:14"), and shows time of day, not date.
   - Right: Now playing, with title, requester and a **Skip** button, then Top commands this stream.
6. **This stream so far**, one quiet row: new followers, new subs, bits, chatters. These replace the 8 equal tiles.

**Prep layout**, top to bottom:

1. **Ready to go live**: a checklist that is computed, not ticked by hand. Each failing row carries a one-click **Fix** link to the exact control.
   - Bot is in chat on each connected platform.
   - Every enabled overlay has been loaded by OBS in the last 24 hours (from the widget heartbeat).
   - Spotify, Discord and TTS connections are healthy.
   - Title and category are set.
   - The bot account token is valid.
2. **Next stream**: title, category and tags, edited in place, plus up to 5 saved presets (title + category + tags) applied with one click.
3. **Last stream recap**: duration, peak viewers, new followers, new subs, clips made, top 5 chatters, and the top command.
4. **Get started** (H2), while unfinished.

Done when a test stream going live switches the layout within 2 seconds without a reload, uptime ticks, viewers update at least every 60 seconds, and nothing above the fold in Live layout needs reading more than 5 words to act on.

### H2. Get started checklist that shows progress (P2, P3)

Today: three rows ("Connect an integration", "Create your first command", "Build a pipeline") appear only while all three are empty, and the card vanishes as soon as one exists (`HomeController.kt:178-194`).

Change: the card shows 5 steps with a progress bar that starts at 1 of 5 because signing in counts as done. Starting a list already in progress makes people more likely to finish it.

1. Signed in.
2. See the bot answer in your chat (F3).
3. Add your alert overlay to OBS.
4. Turn on a follow alert.
5. Make your first custom command (seeded starter commands don't count).

Each step deep-links to the exact control, and each completes from real state, never from a click on the checklist. "Build a pipeline" leaves the list: it is an advanced tool, not a first step. The card can be dismissed with "Hide for now" and stays hidden for 7 days. It disappears for good at 5 of 5, after a one-time "You're set up" message.

### H3. Live actions: fewer clicks, honest availability, the right safety (P6, P9)

Today: a moderator sees 4 of 7 tiles greyed out. Raid, Ad and Clip are offered offline and then fail with a toast. Cancel Prediction refunds every bet with no confirm (`HomeScreen.kt:453,456`).

Change:

- Hide actions the user's role cannot perform. Greyed tiles teach nothing and take space on every visit. Show live-only actions only while live.
- Apply one safety rule across the whole app, defined in section Cross-cutting (X2):

| Action | Safety | Detail |
| --- | --- | --- |
| Edit title | Inline result | Dialog stays open until Twitch and Kick confirm; then the toast "Title updated on Twitch, Kick". On failure, the error shows inside the dialog with Retry. |
| Mark moment, Clip | None | Runs on press; the toast carries the clip link as a real link with Copy. |
| Start poll or prediction | None | Sent on submit. |
| End poll | Delayed send | "Ending poll in 5 s · Undo". |
| Cancel prediction | Confirm | "Refund 12,400 points to 37 viewers?" with the real numbers; the button reads **Refund and cancel**. |
| Run ad | Delayed send | Length picker defaults to the channel's last used length, not 30 s; then "Ad starts in 5 s · Undo". |
| Raid | None | The countdown then shows in the Live strip with Cancel raid until it fires. |

- Raid search accepts any channel by name. Before typing, it lists live channels the streamer follows, sorted by viewers. Today it only searches the channel's own past chatters (`HomeController.kt:255-266`).
- Tags in Edit title become chips with autocomplete. Free comma-separated text goes.

### H4. One attention system, two placements (P10)

Today: the sidebar trigger and the Home inbox each fetch attention separately (`ShellScreen.kt:404-411`, `HomeController.kt:167`), so dismissing in one leaves the other stale.

Change: one shared store feeds both placements, and a dismiss in either updates both at once. Each item carries one of three severities, and the severity alone decides how loud it is:

- **Critical** (only while live): the bot is out of chat on any platform, an enabled overlay disconnected, or the bot token died. It shows a toast that stays until dismissed and plays an optional sound, off by default.
- **Action** (held AutoMod messages, queues past 60 s): badge and inbox row only.
- **Info** (an integration needs reconnecting while offline, an update is available): inbox row only, never a badge.

The Reauth dialog must not open as a blocking modal while the stream is live (`ReauthDialog.kt:44-53`). Live, it becomes a Critical inbox item with **Reconnect Twitch**. Offline, the modal stays.

### H5. A home for moderators (P1, P8)

Today: moderators get the streamer's home, with follower, sub and donation tiles and greyed actions.

Change: a user whose role on the active channel is below Editor gets **Mod home**.

1. **Live now**: every channel they moderate that is live, one row each with viewers, held AutoMod count, review-queue count, and an **Open chat** button.
2. The active channel's held messages and queues.
3. Their own last 10 mod actions across channels, each with Undo where the action allows it.

The hub must stay subscribed to queue counts for every live moderated channel, not only the active one, so the counts are live.

## Commands, event responses and pipelines

The seven authoring editors (Commands, Event Responses, Alerts, Chat Triggers, Timers, Random Responses, Quotes) each save, validate and insert variables differently. Only one, the built-in reply editor, shows the chat line the user is writing. Every editor closes before the server answers, so a failed save loses the form. A click on the dimmed background throws away a whole form without asking. The changes below give every editor one contract and put the chat line in front of the user while they write.

### A1. One editor contract (P5, P6, P7)

Today:

- Primary buttons are a text button in Commands, Alerts, Triggers and Timers, but a filled button in Event Responses.
- Create is labelled "Create" in three editors and "Add" in three others.
- Alerts shows no toast on success (`AlertsController.kt:191`).
- `Dialog` closes on a scrim click (`core/designsystem/.../Dialog.kt:74`), and no editor tracks unsaved changes.

Change: every authoring editor follows these rules.

1. **One filled primary button**, bottom right. It reads "Create command" for a new item and "Save changes" for an edit. The noun changes per editor; the verbs never do.
2. **The editor stays open until the server answers.** While waiting, the button shows a spinner and the form is read-only. On success it closes and the toast reads "Command !socials created · Undo". On failure it stays open, the input is kept, and the error appears above the button with **Try again**.
3. **Leaving a changed form asks first.** A scrim click, Escape, browser Back or a sidebar click on a form with changes opens "Discard your changes to !socials?" with **Keep editing** (primary) and **Discard**. An unchanged form closes without asking.
4. **A disabled primary always says why.** Under the button, one muted line names what is missing: "Add a name and a response to create this command."
5. **Errors appear after the user leaves a field, never on open.** Today the Commands name field is red the moment the dialog opens (`CommandsScreen.kt:859`).
6. **Undo instead of "can't be undone".** Deleting a command, timer, trigger, quote or random list deletes it at once and shows a toast for 10 seconds: "Deleted !socials · Undo". If anything depends on the item (a pipeline, a timer, a reward), a dialog lists those dependents first, using the existing blast-radius dialog. Merge the two duplicate `BlastRadiusLoadState` types into one.
7. **Same words for the same thing:** "Who can use it" everywhere (not "Who can trigger it"), and "Pipeline" everywhere (not "Bound pipeline" or "Run pipeline (optional)").

Done when a test that fails the save request leaves every editor open with its input intact, and a scrim click on a changed form always prompts.

### A2. "What chat will see" beside every response (P5)

Today: only `BuiltinRepliesDialog.kt:243-268` renders a live preview. Commands, Event Responses, Alerts, Chat Triggers and Timers show raw template text only.

Change: every field that produces a chat line gets a preview panel directly under it, titled **Chat will see**.

- It renders the template through the same resolver the bot uses, with sample data:
  - a real recent chatter's name from this channel (falling back to "Ana" for a channel with no chat yet);
  - sample args ("!so Ana");
  - real values where they exist (uptime, current game, follower count).
- It applies the D5 line prefix and the channel's tone, and shows whose account the line will come from: "NomNomzBot:" or "Stoney\_Eagle: \*".
- A line longer than 500 characters shows where it will split: "Sends as 2 messages".
- With random responses on, the panel shows every variant stacked, each labelled "1 of 3", and so on.
- An unknown variable is underlined in red in both the field and the preview, with "Unknown variable {usr}. Did you mean {user}?" and a one-click fix.
- A secondary **Send test to chat** button sends the rendered line once, prefixed "\[test\]", without saving.

Done when no editor can save a template that contains an unknown variable without a visible warning.

### A3. Variables are picked, never remembered (P4)

Today:

- The helper link is deliberately muted (`TemplateHelpersDialog.kt:74-77`).
- It appends the token at the end of the text instead of at the cursor. Commands adds no space, Event Responses adds a smart space, and Timers always lands in the last message row (`TimersScreen.kt:694-718`).
- Chat Triggers hard-codes "Reply (uses {user}, {args})" in its label.
- Pipeline help text teaches `{{user.name}}` (strings at S:2970, 3064, 5005, 5007, 5017, 5195), but the resolver only reads single braces (`TemplateResolver.cs:1377`). A user who follows the help sends the raw text to chat.

Change:

- Typing `{` in any template field opens an autocomplete at the cursor. It lists only the variables valid in that context (for example, the event type for event responses). Each row shows the name, one line of meaning and the sample value: `{user}`, "Who ran the command", "Ana".
- The muted link becomes a visible **Insert variable** button beside every template field, including each random-response row and each timer message row. It inserts at the cursor of the focused field, adding a space only when the neighbouring character is not already a space or punctuation.
- Correct every `{{ }}` help string to single braces.
- The same picker serves Commands, Event Responses, Chat Triggers, Timers, Random Responses and pipeline step fields. Retire the hard-coded label.

### A4. Commands: write the reply first, decide the machinery later (P3, P8)

Today: the dialog asks **Command type** (Text response / Pipeline / Code script) as its third field, before anything is written (`CommandsScreen.kt:888-905`). It always shows 12 or more controls, with no advanced section. Cooldown defaults to 0.

Change: the form order becomes:

1. **Command**: the name, with the channel's prefix shown as a fixed adornment (`!`), so users type `socials`, not `!socials`.
2. **Response**: the text, with the A2 preview and a **Random responses** segmented control ("One reply" / "Pick one at random").
3. One compact row with **Who can use it** (default Everyone) and **Cooldown** (default 5 s per viewer, 0 s for the channel). A per-viewer default stops one viewer from spamming without blocking everyone else.
4. **More options**, collapsed: aliases, prefix override, match mode and pattern, channel-wide cooldown, enabled on create.

Type choice leaves the top of the form.

- Under Response, a link reads "Needs logic, sounds or overlays? Turn this into a pipeline." Clicking it creates a pipeline whose first step sends the text already written, binds it to the command, and opens it in the pipeline editor. Nothing typed is lost.
- "Run a code script instead" sits inside More options.
- Aliases get the same collision check as names. An alias that matches a built-in or another command shows the existing shadow warning (`CommandsScreen.kt:784-794`).

The empty Commands page shows 6 starter cards instead of "No commands yet": `!socials`, `!discord`, `!schedule`, `!lurk`, `!so`, `!rules`. Each opens the form pre-filled, with the preview already rendered. When a search finds nothing, the page says "No command matches 'xyz'" with **Create !xyz**, not the empty-state text.

### A5. Event Responses absorbs Alerts and speaks in plain events (P4, P8)

Today: Alerts and Event Responses edit the same event-keyed rows with different powers. Creating an alert takes the event type as free text, so the user must know raw keys like `channel.subscription.gift` (`AlertsScreen.kt:517-523`).

Change:

- Remove the Alerts page; its route redirects to Event Responses with the **On-stream alerts** filter on (N1).
- Each Event Responses row is one sentence in plain words: "When someone follows", "When someone gifts subs", "When a raid arrives". No raw keys anywhere in the UI.
- Each row's right side shows its outputs as chips: Chat, Overlay, Sound, TTS, Pipeline. Off outputs appear as outline chips. The row also shows when it last fired ("2 h ago").
- **Test** on a row fires a sample event through the real path. The chat line goes to the A2 preview only, unless the user picks **Also send to chat**. The overlay test goes only to the alert widget, not every subscribed widget. Today it fans out to the whole channel (`WidgetsController.kt:284-287`).

### A6. Triggers and timers that read as sentences (P5, P7)

Today:

- The pipeline switch in Chat Triggers is disabled when the channel has no pipelines (`ChatTriggersScreen.kt:532-537`), and Timers hides its picker in the same case (`TimersScreen.kt:722`).
- An out-of-range timer interval silently disables Save.
- A timer opened for editing re-seeds its fields when the detail finishes loading (`TimersScreen.kt:617-632`), overwriting anything typed in the meantime.

Change:

- Under each trigger and timer form, show a one-sentence summary that updates as fields change, for example:
  - "When anyone says *discord* (any case), the bot replies once every 30 s at most."
  - "Every 30 minutes, if at least 5 chat messages arrived since the last one, the bot types one of 3 messages in order." Numbers in a sentence are read correctly far more often than numbers in separate fields.
- The pipeline option is always visible. With zero pipelines it offers **Create a pipeline** inline, as Commands already does through `PipelineBindPicker`.
- An out-of-range interval shows "Pick between 1 and 1,440 minutes" under the field.
- The edit form shows a skeleton until the detail loads, and only then becomes editable.
- Each timer row shows its next fire time live: "Next in 12 min", or "Waiting for 3 more chat messages".

### A7. Pipelines: one draft, tested as written (P5, P6)

Today:

- Create makes an empty graph and returns to the list, so the user must find it and open it (`PipelinesController.kt:179-188`).
- A step's "Save" only edits memory, while "Save chain" persists. **Back** discards silently (`PipelinesController.kt:351-355`).
- Removing a block deletes its whole subtree immediately.
- **Test** runs the last saved version, not the draft on screen (`PipelinesController.kt:796-800`). Its sample variables are typed as `key=value` lines.
- A hub `pipelines` change reloads the list and can throw the user out of the editor (`PipelinesController.kt:138-145`).
- Six equal buttons (Step, If, Switch, Loop, Random, Try) compete in the header.

Change:

- **New pipeline** opens a picker with 6 templates ("Shoutout when a raid arrives", "Sound and chat line on a reward", "Welcome first-time chatters", "Song request with a cost", "Timed giveaway reminder", "Clip on a command") plus **Blank**. It then opens the editor directly.
- **One save level.** Step dialogs apply to the draft with **Apply**. The editor header shows an "Unsaved changes" chip and one filled **Save pipeline** button. The draft is kept in local storage after every change, so a reload offers "Restore your unsaved draft from 21:14?". Back with unsaved changes uses the A1 prompt.
- Removing a block happens at once, with "Removed If block and 3 steps inside it · Undo". Ctrl+Z and Ctrl+Shift+Z step through the draft's history.
- **Test** runs the draft on screen. Sample inputs become a form generated from the trigger's variables, pre-filled with realistic values the user can change. The result shows the chat lines in the A2 style, then each effect in order with its timing.
- A save by someone else while the editor is open shows a banner, "Ana saved a newer version of this pipeline 1 min ago", with **Load theirs** and **Keep mine**. The editor is never replaced underneath the user.
- Replace the six header buttons with one **Add step** button. It opens a searchable palette grouped into Chat, Media, Moderation, Economy, Integrations and Logic. If, Switch, Loop, Random and Try live under Logic.

### A8. Smaller fixes in the same area

- Code Scripts says "Versioned Lua scripts" (S:1920) but runs JavaScript on Jint. Change the copy to JavaScript. New scripts start from a template picker ("Reply with a random fact", "Call a web API", "Keep a counter"), not an empty textarea.
- Rename "Pick Lists" to **Random Responses** in every label, dialog and doc, matching the nav. The token `{list.pick.<name>}` stays.
- Quotes: Game becomes a category picker that defaults to the current game. The form shows the `!quote` line it will produce, through A2.

## Overlays and OBS

Getting an alert onto the stream means working in two apps at once with no guidance on the OBS side. Today a streamer collects up to four kinds of OBS URL from four pages: one per widget on Overlays, the bridge on OBS, the TTS overlay on TTS, and VTube Studio (whose bridge URL lives on a separate server page). The changes below make OBS setup a guided loop that ends in a visible test alert.

### O1. Install ends inside OBS, not on a list (P2, P7)

Today: installing from the gallery closes the dialog and reloads the list, with no message and no next step (`WidgetsController.kt:366-372`). The row then offers a URL with a Copy chip, and nothing explains what to do with it in OBS.

Change: after **Install**, a panel opens on the new widget, **Add to OBS**.

1. **When the OBS connection is set up:** one primary button, **Add to my current scene**. It creates the browser source through obs-websocket (`CreateInput`) at the widget's declared size and names it "NomNomzBot · Follow alert".
2. **Otherwise:** the URL with **Copy**, the size to enter ("Width 1920, Height 1080", from the widget manifest) and three numbered steps with OBS's own words: "In OBS, click + under Sources", "Choose Browser", "Paste the URL and set the size above".
3. **In both cases:** a live line, "Waiting for OBS to load this widget…", turns into "Loaded in OBS" from the presence signal the row already uses. **Send a test alert** then becomes the primary button.

The panel closes only when the user closes it. Get started step 3 completes on the first presence signal, not on Install.

### O2. One place for every OBS source (P4, P8)

Today: OBS URLs live on Overlays, OBS, TTS and an unbuilt VTube Studio view, in two sidebar groups.

Change: the top of Overlays gets an **OBS sources** panel. It lists every browser source this channel needs: each enabled widget, the TTS overlay, and the OBS bridge if the bridge mode is on. Each row shows a status ("Loaded in OBS 2 min ago", "Never loaded", "Last seen 3 days ago") and **Copy**, and with an OBS connection also **Add to scene**. The TTS and OBS pages link to this panel instead of showing their own URLs.

### O3. Token rotation never blanks the stream by surprise (P6)

Today: the per-widget **Rotate URL** keeps the old URL working for 15 minutes and shows old and new side by side (good). The channel-wide **Rotate token** swaps immediately with no grace period (`server/.../ChannelService.cs:697-716`), and leaves the user to re-copy every row by hand.

Change:

- The channel-wide rotate also keeps the old token valid for 15 minutes.
- Afterwards it shows the OBS sources panel (O2) in "update" mode, with a countdown, "Old URLs stop working in 14:32", and each row marked "Updated" as OBS loads the new URL.
- With an OBS connection, a primary **Update all sources in OBS** rewrites every source's URL through `SetInputSettings`.
- The confirm dialog states the count: "Rotate the token for all 7 OBS sources?"

### O4. Widget rows show status and the two things people do (P8)

Today: each row carries up to 10 controls (Settings, Edit code, Test, Update or Reset, Versions, Rename, Clone, Rotate URL, Delete, toggle) (`WidgetsScreen.kt:1040-1180`). **Settings** only exists for system widgets, so gallery widgets can only be configured by editing code.

Change:

- A row shows the name, a status chip (Loaded in OBS / Not in OBS), the enable toggle, **Test** and **Configure**. Everything else moves to a row overflow menu.
- **Configure** opens a form generated from the widget's declared settings for every widget, gallery widgets included. **Edit code** is reached only through **Clone to edit**, so the installed widget always stays updatable.
- Words follow the glossary: the page and nav say **Overlays**; each item is a **widget**; the header button reads **Add widget**, and its dialog "Add a widget". Retire "Create Overlay" and "Create Overlay Widget".
- Test alerts use a real recent viewer's name and plausible numbers. Today a test renders "Someone" and "0 viewers", which looks broken on stream.

### O5. OBS page: connect first, controls second (P8, P6)

Today: 14 cards on one scroll, from Connection to "Raw request batch" and "Vendor request". **Stop streaming**, **Stop recording** and **Rotate bridge token** fire with no confirmation.

Change:

- Three tabs: **Connection** (default until connected), **Live control** (scenes, stream and record, audio mixer, studio mode; default once connected) and **Advanced** (filters, source actions, hotkeys, screenshot, raw and vendor requests).
- **Stop streaming** confirms with the real consequence: "End the stream for 1,234 viewers?" and the button **End stream**. **Stop recording** uses the 5-second delayed send with Undo (X2).
- **Rotate bridge token** gets the same 15-minute grace and update flow as O3.
- The connection hint shows the OBS menu path as numbered steps, and the password field has a **Paste** button.

## Moderation and live-stream flows

A moderator cannot see who someone is from the chat. Names are not clickable, and warnings and notes exist only behind a banned-user row. The feed scrolls to the newest line on every message, so during a raid the line being acted on moves away. Most actions give no visible result. Confirmation weight does not match the stakes: a delete and a ban across every moderated channel both cost 3 clicks, while Ban on a held message fires in 1 click with no confirm. The changes below put context and reversibility at the point of decision.

### M1. A user card one click from any name (P4, P9)

Today: no user card exists in Chat or Multi-Chat (`ChatScreen.kt:427-476`). Looking someone up means leaving the chat for Viewers. The profile there offers Ban and Unban only (`ViewerProfileScreen.kt:489-501`). Warn, notes and standing are reachable only from a banned-user row (`ModerationScreen.kt:2120,2425-2470`).

Change: clicking any username, in Chat, Multi-Chat, a queue row, the mod log or the activity feed, opens a **user card** as a side panel. The chat keeps running beside it. The card shows, top to bottom:

1. Display name, pronouns and every linked platform identity as icons (one human, D1).
2. Account age, follow age, first seen here, messages here, and watch streak.
3. Standing, trust and heat as named levels, never numbers.
4. Shared mod notes from one store, merging today's two (ledger L193), each with author and date.
5. Their last 10 messages in this channel.
6. Mod history: every timeout, ban, warning and deletion, each with who, why and when.
7. Actions:
   - **Timeout**, with presets 1 m, 10 m, 1 h and 1 d, plus a custom duration;
   - **Ban**;
   - **Warn**;
   - **Add note**;
   - **Unban** or **Remove timeout** when one applies.

Warnings and notes work for anyone, not only banned users. Done when every number in the card is reachable without leaving the chat page.

### M2. Act at the speed of chat (P9)

Today: there are no moderation shortcuts anywhere. Timeout from chat is always 600 s, with no reason (`ChatController.kt:315`).

Change:

- Hovering or keyboard-focusing a chat line shows three icons beside the existing "…" button: Delete, Timeout and Ban. The "…" stays, so touch users and anyone who does not hover keep every action.
- The Timeout icon's dropdown lists the presets. A single click uses the channel's default duration, 10 m unless changed in Enforcement Rules.
- **Keyboard mode**:
  - J and K select the previous and next line. Selecting pauses auto-scroll (M3).
  - D deletes, T opens the timeout presets (1 to 4 pick one), B bans, W warns, U opens the user card.
  - Escape returns to live scroll.
  - Pressing ? lists all shortcuts.
- Reason chips (Spam, Bot, Harassment, Hate, Off-topic) sit under the ban and timeout controls. One click fills the reason; typing stays possible.

### M3. The feed holds still while you aim (P9)

Today: both feeds jump to the newest line on every message, unconditionally (`ChatScreen.kt:323-325`, `MultiChatScreen.kt:384-386`).

Change: auto-scroll pauses while any of these is true:

- the pointer is over the feed;
- the user has scrolled up;
- a line's menu or the user card is open;
- keyboard mode has a line selected.

While paused, a pill at the bottom counts new lines, "27 new messages", and clicking it resumes. Auto-scroll resumes on its own 3 seconds after the pointer leaves the feed, unless the user scrolled up.

### M4. The line shows what happened to it (P7, P6)

Today: after a delete or timeout the whole feed reloads (`ChatController.kt:309-312`). After a ban nothing visible happens, and the network-ban result is ignored (`ChatController.kt:325-331`). The toast API has no action slot (`core/feedback/FeedbackMessage.kt`).

Change:

- No feed reload after an action. The acted-on line changes in place.
- A deleted message becomes "Message deleted by Ana", shown to moderators only, with the original text revealed on click.
- A timed-out or banned user's lines turn muted and carry a tag: "Timed out 10 m by Ana · Undo" or "Banned by Ana · Undo". Undo is available for 10 seconds. It runs the real inverse (remove timeout, unban) and the tag updates to "Undone by Ana".
- Every other moderator's dashboard shows the same tag from the hub `ModAction` push. Two moderators then never act twice on the same person.

### M5. Confirmation matches the blast radius (P6)

Today: three different weights for the same action. The Chat ban confirms. The held-message Ban and Block term fire in 1 click (`AttentionInbox.kt:438-444`). A ban across every moderated channel costs the same 3 clicks as a local one.

Change: apply the X2 safety ladder.

| Action | Safety |
| --- | --- |
| Delete message, timeout, warn | None; result shown in place (M4) |
| Ban in this channel, from anywhere (chat, card, held message) | None; 10-second Undo |
| Block term from a held message | None; Undo, and the toast says "Also blocks 3 held messages with this term" |
| Ban across all linked platforms of one person (D1) | Checkbox in the ban control, on by default, listing the platforms: "Twitch, Kick" |
| Ban in every channel I moderate | Confirm, with a required reason: "Ban Ana in 14 channels?" Then the toast "Banned in 13 of 14 channels · 1 failed" with details |
| Clear chat | Confirm: "Clear all messages for everyone in chat?" Then a success toast (silent today) |
| Nuke | Confirm with typed match term, and a Revert button in the result toast and on the History row for 24 hours |

Moderation calls carry the platform of the line they came from. Today they carry only a Twitch user id (`ChatApi.kt:52,59-62`), so an action on a Kick or YouTube line can target the wrong account.

### M6. One queue for everything waiting on a moderator (P10, P11)

Today: held AutoMod messages are spread over three surfaces (the Home dialog, the Queue page and the attention badge), each showing different context. The TTS queue sits in the fifth tab of the TTS page, loads once and never refreshes (`TtsQueueController.kt:20-24`). Its entries expire after about 10 minutes, with no countdown. Media Share ignores new submissions until a mod acts. The attention badge counts AutoMod holds only.

Change: Review Queue becomes **Queue**, the single place for everything waiting on a human.

- It holds held messages, TTS awaiting approval, media share submissions, unban requests, viewer reports and song requests flagged by trust rules.
- One list, oldest first, with filter chips per kind. Each chip shows its count.
- Every row uses the same component:
  - the user's name, opening the user card;
  - trust and heat;
  - age ("held 2 m");
  - an expiry countdown when one exists ("expires in 6:12");
  - the content;
  - inline actions.
- The Home dialog renders these same rows.
- TTS rows show the original text to moderators, with the censored parts highlighted, not only the censored version (`TtsScreen.kt:895`).
- Keyboard: J and K move, A approves, D denies, and U opens the user card.
- Everything updates from hub pushes; nothing loads once.
- An empty queue says "All clear" with the time of the last change, so an empty list cannot be mistaken for a failed load.
- A **Channel** filter offers "All channels I moderate", so a moderator of many channels works one list.

### M7. A spam wave has a one-screen response (P9, P10)

Today: Shield mode is one click on Chat (good). Clear Chat sits on the Moderation desk only. Nothing in the feed can act on "everyone who sent this".

Change:

- When the message rate passes 3 times the stream's 10-minute average, or more than 20 first-time chatters arrive within 1 minute, a banner appears over the chat: "Chat is spiking." It offers **Shield mode**, **Followers-only 10 m**, **Slow 30 s** and **Dismiss**. Each button shows its on state once active ("Slow · 30 s").
- A chat line's menu adds **Delete all like this** (same normalized text, last 2 minutes) and **Time out everyone who sent this**. Each shows the count before running ("Time out 18 users for 10 m?"), then reports the result with Undo.
- Ctrl+Shift+S toggles Shield mode from any page.
- Chat mode pills show a filled state when on, with the value inline, per the Sleak review: "Slow · 30 s", "Followers · 10 m".

### M8. Song request moderation acts on the request, not its position (P6)

Today: Remove, Ban track and Skip act on a queue position (`SongRequestsController.kt:198,207`). A queue that shifts while a confirm dialog is open can remove the wrong song. There is no way to stop one viewer from requesting.

Change:

- Actions target the request id.
- Remove uses the 10-second Undo instead of a confirm.
- Each row's menu adds **Block Ana from song requests** (for this stream, or permanently).
- The requester's name opens the user card.

## Integrations, settings and configure-once pages

Broken connections fail where nobody looks. A Spotify 401 reads as "nothing playing". Every expired card says "Kick chat is paused", whatever the provider. Discord has no real test post. Settings is one non-scrolling page of 10 cards, with Delete channel beside Join channel. The changes below give each connection a provable health state, and give Settings a shape that keeps danger separate.

### I1. Every connection proves itself (P7)

Today:

- `IntegrationCard` uses one string for every provider: "Reconnect needed — Kick chat is paused" (`IntegrationsScreen.kt:676-683`, S:1359).
- There is no Test button on any integration.
- The "expired" status is never written, so the shell badge and the Music page error rarely fire (ledger L10, shortcomings A2).

Change:

- Each card shows one of three states, named for its own provider: **Connected** / **Needs reconnecting** / **Not connected**.
- Under the state sits the last successful use, in plain words: "Last played a song 3 min ago", "Last posted to #live 2 days ago".
- A **Test** button does one real, harmless round trip and reports the result on the card:
  - Spotify reads the player state: "Connected · Playing on Desktop".
  - Discord posts "Test from NomNomzBot" to the chosen channel and links to it.
  - TTS synthesizes and plays "This is a test" in the default voice.
  - YouTube reads the channel name.
- Any 401 or 403 from a provider writes **Needs reconnecting** at once, and raises an attention item (H4): Critical while live if a live feature depends on it (song requests, TTS), Info otherwise.

### I2. Viewers never see the streamer's problem (P11)

Today: when Spotify is disconnected, a viewer's `!sr` gets "Couldn't queue … the music connection needs to be reconnected." A disabled game tells viewers to "turn it on under Economy → Games" (`ToneTemplateCatalog.Core.cs:281`).

Change: every chat line answers the viewer's situation, not the owner's. Owner text goes to the attention inbox.

- Song requests with a broken provider: the viewer sees "Song requests are paused right now." The streamer gets the I1 attention item.
- A disabled game: the viewer sees "!slots isn't on in this channel." Owner setup copy only appears in the dashboard.

### I3. Settings in tabs, with danger kept apart (P8, P6)

Today: 10 cards in one column that does not scroll, so the lower cards are cut off (`SettingsScreen.kt:314-379`, ledger VERIFIED). Delete channel and Reset configuration sit in "Channel management" next to Join channel. Language and timezone are free text ("BCP-47 code", "IANA name").

Change:

- Settings becomes 6 tabs, and the page scrolls:

| Tab | Holds |
| --- | --- |
| General | Command prefix, bot line marker (D5) with a rendered chat line, language (dropdown of shipped locales), timezone (searchable list, detected zone first), auto-join chat |
| Bot voice | Personality tone, engagement responses, streak milestones, greet cooldown |
| Bot account | The dedicated bot account (moved from "White-label bot" and Integrations' "Bot account") |
| Permissions | The single Twitch permission view (F6) |
| Billing | Plans, usage, limits, invoices, invite code |
| Data and danger | Event journal export and import, then a separate red-bordered **Danger zone** card holding Leave channel, Reset configuration and Delete channel |

- Stream info leaves Settings: title, category and tags live in the Home Prep layout (H1).
- Appearance (emoji style) applies to this device only, so it moves to the profile menu under "On this device".
- **Delete channel** needs the channel name typed. **Reset configuration** lists what it resets, with counts ("14 commands, 6 timers, 9 event responses").
- Changing the tone keeps its existing confirm, and adds three sample lines in the old and new tone side by side.
- "Rebuild projections" is renamed "Rebuild statistics from history", with one sentence on when to use it.

### I4. Discord announcements in one guided pass (P2, P5)

Today: three gates in two places (connect on Integrations, "Approve consent" with a typed "Discord user ID", then a master switch). Preview renders only.

Change: one flow on the Discord page, each step unlocking the next:

1. Connect a server.
2. Pick the announcement channel.
3. Write the go-live message with the A2 preview, rendered as a Discord embed.
4. **Send test post**, which posts for real and links to the message.
5. **Turn on announcements**.

Consent is taken from the OAuth identity of whoever connected the server. No ID is typed.

### I5. Disconnects and other one-way doors (P6)

Today: the Bot account Disconnect, Channel Points "Take control" and Bundles "Overwrite" run without a confirmation.

Change:

- Every disconnect uses the existing counted blast-radius dialog. The bot account version names the visible consequence: "The bot will type as Stoney\_Eagle with the \* marker until you connect another bot account."
- Take control states what changes on Twitch.
- A Bundles import with Overwrite lists the items it will replace before running.

### I6. Names that match across pages (P12)

- The page header "Rewards" becomes **Channel Points**, matching the nav.
- The public song request link lives only on Song Requests, called **Public request page**. Music links there. Rotating it keeps the old link working for 15 minutes, as widget URLs do. (The page itself must first be served: today `/sr/{token}` falls through to the dashboard, ledger L3.)
- Roles and permits: rename "Permits" to **Individual permissions**, with the subtitle "Give one person one extra ability without changing their role." Show action keys as grouped plain labels ("Moderation · Ban users"), not `moderation:ban` (`RolesScreen.kt:898`). Keep one way to grant a single ability; remove the duplicate member-level "Grant".
- Features rows show a plain name and one line on what the feature does. The raw `featureKey` and scope strings go behind "Technical details" (F6).
- TTS: entering a BYOK key asks "Use this key for TTS now?" and sets the dispatch mode and provider in one step. Today that takes two settings on two tabs. Per-viewer voice picks the viewer by name search, not by "Viewer Twitch user ID". Moderators land on the TTS page's Queue tab when items are waiting.

### I7. Economy is set up before it is operated (P2, P3)

Today: the Economy page opens on a config card, then leaderboards, accounts and holders. **Earning rules**, the step that makes the economy do anything, sits below the operational views. Watch-time earning is seeded disabled.

Change:

- While the economy is off, the page shows a three-step setup:
  1. Name your currency, singular and plural, with a live sample: "1,240 Nomz".
  2. Choose how viewers earn, with watch time pre-selected at a suggested rate and chat activity as an option.
  3. Choose what they can spend on (games, store, song requests).
- **Turn on economy** finishes it, and only then do the operational views appear.
- Once on, the currency name appears in every chat line that mentions an amount (V5).

## Viewers in chat

A viewer judges the bot in about two seconds: it either answers or it seems broken. Today the bot is silent in exactly the moments a viewer most needs an answer: entering a giveaway, winning one, joining a heist, redeeming a reward that fails, buying from the store. When it does answer, it often leaves out the one fact that would stop the viewer retrying, such as how long the cooldown has left or who may use a command. Built-in cooldowns are channel-wide, so the second viewer to type `!sr` is told they are on cooldown for something they never did (`ChatMessageHandler.cs:286-289`). Each retry earns another bot reply. The changes below make every attempt end in a short, specific answer, without flooding chat.

### V1. Every attempt gets an answer that stops the retry (P7, P11)

| Situation | Today | Change to |
| --- | --- | --- |
| On cooldown | "That command is still on cooldown." | "!sr is ready again in 8 s." (`GetRemainingCooldown` already exists) |
| Not allowed | "You don't have permission to use that command." Sassy adds "Nice try, though." | "!so is for moderators." Names the lowest role that can use it; the tone may decorate but never drops the role |
| Near-miss typo | Silence | "Did you mean !socials?" only when one enabled command is 1 edit away; at most once per viewer per 10 minutes |
| Unknown command, no near match | Silence | Silence (unchanged; replying to every unknown word is noise) |
| Game off | Owner text: "turn it on under Economy → Games" | "!slots isn't on in this channel." (I2) |
| Bet out of range | "Bet is outside the allowed range." | "Bets go from 10 to 500 Nomz. You have 240." |
| Not enough currency | "Insufficient funds." | "That costs 300 Nomz. You have 240." |

Change the cooldown model too:

- Built-in cooldowns become **per viewer** by default, matching A4's default for custom commands. The channel-wide cooldown stays available as an option.
- A viewer gets at most one cooldown notice per command per cooldown window. Further attempts in the same window are ignored silently.

### V2. Song requests show your place in line (P11)

Today: an accepted `!sr` gives the track and link, with no position or wait (`SongRequestBuiltin.cs:114`). Nothing tells a requester when their song starts. A duplicate request reply always blames "someone".

Change:

- Accepted: "Added Song by Artist. You're #4, about 12 min." The wait is the sum of the remaining track lengths ahead.
- **Now playing for you**, on by default: "@Ana your request Song is playing now." Two requesters in a row are merged into one line.
- A duplicate names the original requester's display name.
- `!queue` shows the viewer's own position first ("You're #4 with Song"), then the next 3 songs.
- The "lost at the provider" notice becomes a normal, re-wordable, toned reply slot. Today it is a hard-coded English line (`SongRequestLostAtProviderChatNotice.cs:38`).

### V3. Giveaways and live games happen in the open (P11)

Today: opening a giveaway is not announced. Entering is silent, and so is a rejected entry. When winners are drawn, nobody in chat is told (`GiveawayDrawnEvent` has no consumer). A winner claims by chatting, and gets no reply (`GiveawayKeywordListener.cs:108-137`). Heist joins and results show only on the overlay.

Change:

- **Open**: "Giveaway open: type !join to enter. Followers only, ends in 5 min."
- **Entries are confirmed in batches**, not one reply each, so a busy giveaway cannot flood chat: every 15 seconds, while new entries arrive, the bot types "Ana, Bo and 12 others are in. 54 entries so far." Seeing the count grow shows the giveaway is real and busy, which draws more entries.
- **A rejected entry** gets one reply per viewer per giveaway: "You need to follow to enter." The current "deliberately silent" rule exists to avoid flooding; the per-viewer limit solves that without leaving the viewer guessing.
- **Draw**: "Winner: @Ana, picked from 54 entries. Ana, type anything in chat within 60 s to claim." The draw method (uniform random, or weighted by tickets) is stated on the giveaway's public page.
- **Claim**: "Ana claimed the prize. Congrats!" No claim in time gives "No claim from Ana. Drawing again…", then the next draw.
- **Live games**: joins use the same 15-second batch line, a full round says "The heist is full (12/12)" once, and the result gets one summary line in chat as well as the overlay.

### V4. Points are never taken for nothing (P11)

Today: a redemption for a reward that is disabled locally does nothing, though Twitch has already taken the points (`RewardRedeemedHandler.cs:84-92`). A failing pipeline is only logged. Store purchases take currency and run nothing.

Change:

- When a redemption cannot run (reward off locally, pipeline failure, missing integration), cancel the redemption on Twitch so the points go back, and reply: "Your points are back. That reward isn't working right now."
- Store purchases refund automatically on failure, with the same reply.
- Each failure also raises an attention item for the streamer, naming the reward.

### V5. Viewers can find what exists and see their standing (P4, P11)

Today: `!commands` lists every enabled trigger as a flat, comma-separated line with no descriptions, wrapping across messages (`CommandsBuiltin.cs:85-180`). There is no `!points` or `!balance`. `!leaderboard` shows raw Twitch ids instead of names (`EconomyLeaderboardService.cs:146-154`). `!mydata` points to a page viewers cannot open.

Change:

- `!commands` replies with the 8 most-used commands the viewer can run, then a link: "All commands: nomnomz.bot/c/stoney\_eagle". The link opens a public commands page listing each command with its description, who can use it, and its cooldown.
- Add a built-in `!points` (alias `!balance`): "@Ana you have 1,240 Nomz, #12 in this channel."
- `!leaderboard` shows display names.
- `!mydata` links to the viewer home's data page (F8), which a viewer can open.
- Every chat line about an amount uses the currency name: "You won 120 Nomz on slots. Balance: 1,360 Nomz."

### V6. The bot never spams and never answers late (P10)

Today: every send waits in one 20-messages-per-30-seconds bucket (`TokenBucketChatSendQueue.cs:11`), and nothing is ever dropped. During a raid or a follow burst, notices and thank-yous queue up, and replies to commands arrive long after the viewer asked.

Change: every outgoing line gets a priority.

| Priority | Lines | When the queue backs up |
| --- | --- | --- |
| 1 | Direct replies to a command | Always sent |
| 2 | Thank-yous and alerts | Merged during bursts: "Thanks for the follows, Ana, Bo and 6 others!" |
| 3 | Notices (cooldown, permission, typo hint) | Dropped when the oldest queued line is more than 5 s old |
| 4 | Timers and announcements | Skipped for this cycle |

Any line still unsent 30 seconds after its trigger is dropped, not sent. A late answer reads as the bot misfiring.

### V7. Regulars feel noticed (P11)

Today: follows, subs and raids get personal thanks (good). First-time chatter, returning chatter and watch streak responses all start off.

Change:

- First-time chatter welcome and watch streak milestones are offered pre-checked during setup (F5).
- Greetings are limited to one per viewer per stream.
- The thank-you for a sub anniversary names the months ("6 months, Ana!"), which already exists in the resub line.
- Every recognition line can be re-worded per tone, like the other reply slots.

## TTS end to end

With default settings, a new channel's TTS is on, open to everyone, unmoderated and allows 500 characters, yet it makes no sound on stream. The default plane WAS `client_edge` (`Domain/Tts/Entities/TtsConfig.cs:40`), which spoke through the browser's `speechSynthesis`; the overlay SDK itself said OBS does not capture that audio (`OverlaySdkController.cs:329-331`) while the dashboard reported "Test sent to the overlay". Decided 2026-10-05 (owner: "edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away"): the standard is bot-synthesized Edge audio (`self_host`), the browser voice is gone from the app and the specs, and a stored `client_edge` reads as `self_host`. Around that sit four more gaps:

- No test in the dashboard plays audio. The synthesized `audioBase64` is never read (`core/network/TtsApi.kt:428`).
- Nothing triggers TTS until the streamer hand-builds a pipeline with a `play_tts` step and the undocumented `{input}` variable.
- There is no fast way to silence it, and moderators cannot use its playback controls at all.
- A viewer whose message is rejected, expires or fails is never told, and never gets points back.

The changes below make TTS heard, safe by default, stoppable in one press, and honest with the viewer who paid for it. Server paths are relative to `server/src/`, dashboard paths to `app/.../dashboard/`.

### T1. The default setup is heard on stream (P2, P7)

Today: see above. Edge and Azure catch their own errors and return empty audio, so the Edge fallback in `TtsService.cs:76-99` never runs, and a failure ends as "The TTS provider returned no audio."

Change:

- A new channel's first TTS line must play inside the OBS browser source as an audio element. Today only server-synthesized audio does that. So the default plane becomes server-side synthesis with the free Edge voices.
- This reverses `tts.md` decision 3 (zero server cost), so it needs the owner's call. If cost rules it out, the onboarding (T2) must say plainly that TTS is off-air until a provider is set.
- An empty result from any provider falls through to the next one: the BYOK provider, then free Edge voices, then failure. Only after all of them fail does T6's failure path run.
- Rename the "Dispatch mode" options to **Where voices come from**: "Free voices (recommended)", "My own provider key" and "My own TTS server". The control moves to the Provider tab (T11).

Done when a fresh channel that adds the TTS source to OBS and presses **Send a test line** hears it in an OBS recording.

### T2. Turning TTS on is a four-step guided flow (P2, P3)

Today: TTS is "on" by default, but nothing triggers it. A reward that reads the viewer's message takes about 12 steps across Rewards and Pipelines. The variable `{input}` (`Rewards/EventHandlers/RewardRedeemedHandler.cs:72`) appears nowhere in the dashboard.

Change: new channels start with TTS **off**. The TTS page, while off, shows **Set up text to speech**, four steps on one screen.

1. **What can trigger it.** Checkboxes, with the first pre-checked:
   - "A channel point reward". This creates a reward called "Text to speech" costing 500 points, with viewer text required and a bound pipeline that speaks "{user} says: {input}".
   - "Cheers of at least 100 bits".
   - "Sub and resub messages".
   - "A !tts command for subscribers". The streamer never sees a pipeline unless they open it.
2. **The channel voice.** A short list of 6 recommended voices in the channel's language. Each has a play button that speaks "Thanks for the follow, Ana!" in that voice, in the browser. One is pre-selected.
3. **How careful to be.** Three presets, with the middle one pre-selected:

| Preset | Who | Length | Approval | Always on |
| --- | --- | --- | --- | --- |
| Relaxed | Anyone who triggers it | 300 characters | Never | Profanity filter, link and emote removal |
| Balanced (recommended) | Anyone who triggers it | 200 characters | Only for viewers first seen in the last 7 days | Same |
| Strict | Anyone who triggers it | 150 characters | Every message | Same |

4. **Add it to OBS.** The O1 panel for the TTS source, ending on **Send a test line**. It plays through OBS and shows "Played on 1 OBS source" from the overlay's acknowledgement, not "sent".

**Turn on TTS** completes the flow. Every value stays editable afterwards on the Rules tab. A preset never hides its numbers; the table above is shown under the choice.

### T3. Hear every voice before it airs (P5)

Today:

- **Preview** only plays a voice that has a `previewUrl`, and only ElevenLabs provides one (`ElevenLabsTtsProvider.cs:163`).
- **Play** in Test voice prints `Synthesised via %1$s (%2$d ms)` and plays nothing.
- Test voice is hidden while Default voice is blank (`TtsScreen.kt:2423`), which is the default.
- **Use** on the Voices tab only fills a field on the General tab, and nothing saves until the user goes there and presses Save.

Change:

- Every play button produces sound in the dashboard: it plays the `previewUrl` if present, otherwise synthesizes a sample line and plays the returned audio.
- Test voice is always visible and uses the effective voice, including the platform default, named on screen: "Platform default: Jenny (en-US)".
- **Use** sets the channel voice immediately, with the toast "Channel voice is now Jenny · Undo".
- The raw voice-id text field is replaced by a searchable picker. Each row shows name, language, gender and a play button.

### T4. One press silences TTS, for moderators too (P9, P6)

Today: there is no stop control on Home. Skip, Pause and Clear sit on the fifth tab and need Editor (`TtsScreen.kt:528,799`). They are sent only to the caption widget, not the audio widget the setup recommends (`TtsConfigController.cs:173-189`). Turning TTS off does not clear what is already queued.

Change:

- A **Silence TTS** control appears in three places: the Live strip on Home (H1), the TTS page header and the palette (N2). Moderators can use it.
- One press does three things: stops the line playing now, holds the queue, and pauses new requests. The control then reads "TTS paused · 9:41 · Resume". The pause lasts 10 minutes by default; a small menu offers "Until I resume".
- While paused, new requests are kept in order. On resume they play in order. Any held longer than 10 minutes are refunded with T6's message.
- **Clear queue** refunds every paid item in it, after a confirm that names the count: "Clear 6 messages and refund 3,000 points?"
- Skip, Pause, Resume and Clear reach every playing TTS widget (the audio page; there is no browser voice).
- Moderators can Skip, Pause and Clear. Today these need Editor.

### T5. Clean the text before it is spoken (P5, P11)

Today: no URL, emote or cheermote stripping exists (inf., `EdgeTtsProvider.cs:538` only escapes SSML). Cheer messages include raw `Cheer500` tokens (`CheerEventHandler.cs:45`). An over-length message is rejected outright (`TtsDispatchService.cs:142-157`). "Read usernames" and "Skip bot messages" are saved but never read during dispatch.

Change: before the lexicon runs, every viewer text passes these rules in order:

1. Cheermotes and emote codes are removed.
2. URLs become the word "link".
3. Any character repeated more than 3 times collapses to 3 ("heyyyyyy" becomes "heyyy").
4. An all-caps message is lower-cased, so it is not shouted.
5. **Read usernames** prefixes "Ana says:" when on.
6. **Skip bot messages** drops lines from known bots when on.

A message over the limit is cut at the last whole word before the limit and ended with "…", not rejected. The viewer has usually paid, and hearing most of the message beats hearing none. The approval queue and the caption both show the cleaned text, so moderators approve exactly what will be heard.

### T6. The viewer always hears back, and never loses points (P7, P11)

Today: reward TTS is silent whether accepted, queued, rejected or failed. A custom `!tts` failure says only "Sorry, that command hit a snag and didn't finish." (`ChatMessageHandler.cs:799-810`). The specific reason, such as "That message is too long to read out", reaches only the pipeline log. Rejected items have no redemption id, so they cannot be refunded.

Change: every request carries its source (a redemption id, cheer or command) to the end, and each outcome sends one chat line at priority 1 (V6):

| Outcome | Chat line | Points |
| --- | --- | --- |
| Queued for approval | "@Ana your message is waiting for a moderator (2 ahead)." | Held |
| Played | Nothing; hearing it is the answer | Spent |
| Rejected by a moderator | "@Ana a moderator didn't approve your message. Your 500 points are back." | Refunded |
| Not reviewed within 10 min | "@Ana your message wasn't reviewed in time. Your 500 points are back." | Refunded |
| Couldn't be spoken (provider, no OBS source) | "@Ana TTS isn't working right now. Your 500 points are back." | Refunded |
| `!tts` too long (free command) | "@Ana that's 240 characters; the limit is 200." | Not applicable |

Refunds cancel the Twitch redemption (or reverse the currency spend). Each failure also raises an attention item for the streamer.

### T7. A fair approval queue (P10, P11)

Today:

- When approval is on, every request is queued, including the bot's own event-response lines, shoutouts and overlay tests (`TtsDispatchService.cs:211-219`).
- The queue shows newest first (`:357`), loads once, and caps at 25.
- `ExpiresAt` is set but never enforced, so a message can be approved hours later.
- Two moderators approving at once plays the line twice (inf.).

Change:

- Only viewer-written text can need approval. Bot lines skip the queue.
- The queue lives in M6. It is ordered oldest first, pushed live, has no 25-row cap, and every row shows its expiry countdown.
- Expiry is enforced by the server: at 10 minutes the item leaves the queue and T6's refund runs.
- The first moderator action wins. A second moderator sees the row change to "Approved by Bo" and cannot act on it again.
- Approve has a second option: **Approve and trust Ana for this stream**. Ana's later messages that stream skip approval. This cuts repeat work without lowering the bar for strangers.
- Approved items play in approval order, after anything already playing.

### T8. Gates read real viewer data (P7)

Today:

- Reward pipelines never pass the viewer's role or bits, so a subscriber redeeming on a "Subscribers" channel is refused as a stranger.
- Cheer events set `bits`, not `user.bits` (`CheerEventHandler.cs:43`), so a bits threshold blocks cheer TTS.
- Quotes and scripts send "everyone" with 0 bits (`QuoteBuiltin.cs:182-183`), so a bits or role gate silences the bot's own lines.
- "Also read the reply out with TTS" on built-in commands only works for `!quote`.

Change:

- Every TTS request carries the triggering viewer's real standing and bits.
- Bot-originated lines bypass the who-can and bits gates entirely.
- The built-in toggle appears only on built-ins that honour it, until each built-in supports it.

### T9. One clean playback on stream (P7)

Today:

- Both `tts_audio` and the seeded `tts_caption` autoplay `tts_speak`, so with both loaded the stream hears an echo (inf.).
- TTS overlaps alert sounds; nothing ducks or waits.
- The caption names the speaker by raw platform user id (`tts_caption.vue:35`).
- With no source connected, the audio is lost, and the dispatch is still recorded as a success.

Change:

- Only the audio widget plays sound. The caption shows text only, timed from the audio's actual start.
- TTS waits for an alert sound in progress to finish, and alerts wait for TTS. One sound at a time. An optional "Lower Spotify volume while TTS plays" setting exists, off by default.
- The caption shows the display name.
- If no TTS source is connected while live, a request waits up to 2 minutes for one. Meanwhile a Critical attention item says "TTS has nowhere to play. Add the TTS source in OBS." After 2 minutes the request is refunded through T6.
- If a viewer's saved voice is no longer in the catalogue, the channel voice is used. The viewer is told once: "@Ana your voice Ana (Neural) isn't available anymore, so I used the channel voice. Pick a new one with !voice."
- `!voice roulette` picks only from voices in the channel's language.
- When self-service voices are turned off, `!voice clear` still works.

### T10. Viewers choose their voice in the dashboard (P11)

Today: the only way is `!voice` in chat. The `me/voice` API exists but nothing calls it (`core/network/TtsApi.kt:125-131`), against D4.

Change: the viewer home (F8) gets a **My TTS voice** card. It has the T3 searchable picker with play buttons, plus a choice between "Use everywhere" and "Only in this channel". It shows "Channel default" when nothing is set, and offers **Reset to default**.

### T11. A TTS page shaped by job (P1, P8)

Today: five tabs (General, Voices, Per-viewer, Pronunciation, Queue & test). The page always opens on General. Picking a voice spans two tabs, and BYOK spans two tabs with three saves.

Change: four tabs.

| Tab | Holds | Opens by default when |
| --- | --- | --- |
| Live | Now playing with Skip, the queue (M6 rows), Silence TTS, and Send a test line | Live, items are waiting, or the viewer is a moderator |
| Voice | Channel voice (T3), per-viewer overrides (picked by name, picker above the Assign button), pronunciation rules | Offline, for Editors and up |
| Rules | Every source that can trigger TTS (rewards, bits threshold, sub messages, commands, event responses with TTS on), each linked to its editor; the safety preset and its numbers | Never by default |
| Provider | Where voices come from (T1). A provider key saved here asks "Use this key for TTS now?" and sets the source and provider in one step | Never by default |

- Remove key confirms: "Remove your Azure key? TTS falls back to free voices."
- "Browser-source URL" becomes "TTS source for OBS", listed in the O2 panel.
- The pipeline step "Read aloud (TTS)" lists `{input}` in its variable picker as "Viewer's message".
- Its help text uses single braces, not `{{user.name}}` (S:5017).

## Cross-cutting rules

These rules apply to every page, including the ones this spec does not name. Each section above points back to them.

### X1. Feedback timing

- A control shows its pressed state within 100 ms. The result, or a progress indicator, appears within 1 second.
- Only the control that was used shows progress: a spinner in the button or row, never a full-page spinner for a single action.
- The toast gets an action slot. Today `FeedbackMessage` holds only kind, label and args (`core/feedback/FeedbackMessage.kt`).
  - Success toasts last 4 s, or 10 s when they carry Undo.
  - Error toasts stay until dismissed and carry Retry when a retry makes sense.
- **Dialogs never close before the result.** This covers Home's title, prediction, raid, commercial and resolve dialogs (`HomeScreen.kt:523-581`), the Roles dialogs (`RolesScreen.kt:343-389`) and every editor (A1).

### X2. The safety ladder

Every action sits on exactly one step, chosen by what can be reversed and how many people it reaches. A confirmation dialog that appears on routine actions trains people to click through it, so confirms are kept for the top two steps.

| Step | When | Behaviour | Examples |
| --- | --- | --- | --- |
| 0. None | Creating, toggling, sending | Runs at once | Create command, toggle a timer, start a poll |
| 1. Undo | The app can run an exact inverse | Runs at once; toast with Undo for 10 s | Delete a config item, timeout, ban in one channel, remove a pipeline block |
| 2. Delayed send | External, cannot be reversed, low stakes | Waits 5 s with a visible countdown and Undo, then sends | End poll, run ad, stop recording |
| 3. Confirm | Cannot be reversed, reaches many people | Dialog with the real numbers; the button names the act | Cancel prediction (refunds), ban in all my channels, clear chat, end stream, rotate the channel token, disconnect an integration, reset configuration |
| 4. Type to confirm | Destroys data | Dialog where the user types the name | Delete channel, erase a viewer's data, nuke |

Confirm buttons never read "OK", "Yes" or "Confirm". They name the act: "Refund and cancel", "End stream", "Delete channel".

### X3. Empty, loading and error states

- **Empty, never used:** what the page is for, one primary action, and starter templates where they exist (A4, A7).
- **Empty because of a search or filter:** "No results for 'xyz'", with a clear-filter link.
- **Queue empty:** "All clear", with the time of the last change (M6).
- **Loading:** a skeleton shaped like the content. Never a blank page, and never a form that becomes editable before its data arrives (A6).
- **Failed load:** "Couldn't load commands" with Retry, never an empty list. Today several pages show a failed load as empty, which reads as "nothing here".

### X4. Errors in human words

Every error says what happened, why if known, and what to do next. Never show:

- raw server messages ("Action failed: %1$s", `strings.xml:20`);
- HTTP status text as page content;
- an empty 403. The server returns the action, the role required and the role held, so the client can say "You need Editor to change timers."

### X5. No raw identifiers in the interface

People appear as display names with a platform icon, never as numeric ids or GUIDs. Wherever a field asks for an id today, it becomes a search-by-name picker:

- the per-viewer TTS voice;
- Discord consent;
- the economy transfer recipient;
- adding a moderator;
- mod log rows;
- the nuke confirmation.

Internal keys (`featureKey`, action keys, event types, scopes) appear only behind "Technical details".

### X6. Live data is pushed

Every number that can change while the page is open updates from the hub. Pages that load once today get push updates:

- live-ops state;
- uptime and viewers (H1);
- the TTS queue;
- media share;
- participant balances and song queue.

Polling (the chat poll card's 4-second loop) is replaced by the same pushes.

### X7. One word per concept

Follow the glossary in `PRODUCT-ALIGNMENT.md` everywhere: overlay and widget, event response and alert, the bot types (chat) and speaks (TTS). Labels start with the verb ("Add widget", "Send test post"). Every user-facing string goes through the string resources, so Dutch and English stay at parity. Bot chat replies use the channel's language once the composer takes a language parameter (ledger L3 `I18N`).

### X8. Keyboard first, mouse always

Every action is reachable by keyboard. The palette (N2) lists every shortcut beside its action, and ? opens a shortcut sheet on any page. Nothing is hover-only: anything revealed on hover also appears on keyboard focus and under the row's "…" menu.

## Implementation order and how to know it worked

The order puts trust first: stop losing people's work and points before teaching them anything new. Items marked **new** add a capability that does not exist today. Under D8 (stabilize before adding) they need the owner's go-ahead or a place in the tracker as ideas. Every other item changes how an existing feature behaves.

| Phase | Items | Why in this position |
| --- | --- | --- |
| 1. Stop silent loss | A1, X1, X4, I1, I2, V1, V4, F7, M5 | Lost forms, lost points and misleading errors cost trust that no new feature wins back. Mostly small, contained fixes. |
| 2. First value | F1, F2, F3, F4, F5, F6, H2, O1 (**new**: O1's add-to-scene) | Every new channel passes through this path once; it decides whether they stay. |
| 3. Live mode | H1 (**new**: stream presets), H3, H4, M3, M4, X2, X6, V6 | Live is where mistakes are public and attention is scarcest. |
| 4. Moderator speed | M1, M2 (**new**: keyboard mode), M6, M7 (**new**: spike banner), M8, N3, N4, H5 | Persona 2 in the product statement, with almost no dedicated surface today. |
| 5. Authoring confidence | A2, A3, A4 (**new**: starter cards), A5, A6, A7 (**new**: templates), A8 | Preview and undo remove the fear of breaking the stream, which is what stops people building. |
| 6. Viewer loops | V2 (**new**: now-playing notice), V3, V5 (**new**: `!points`, public commands page), V7, F8 | Viewer delight compounds once the dashboard side is stable. |
| 7. Consolidation | N1, N2 (**new**: palette), N5, O2, O3, O4, O5, I3, I4, I5, I6, I7, X3, X5, X7, X8 | Reshaping navigation and settings is safest once the pages it rearranges behave well. |

TTS items slot into the same phases: T1, T5, T6 and T8 join phase 1, because TTS is silent on stream and keeps points it should return. T2 and T3 join phase 2, T4 and T9 phase 3, T7 phase 4, T10 phase 6 and T11 phase 7.

### Measures

| Measure | Today | Target |
| --- | --- | --- |
| First click to a confirmed bot reply in the streamer's chat | SaaS about 30 s with no confirmation; self-host 5 to 15 min | Under 2 min, confirmed on screen (F3) |
| Sidebar entries a new broadcaster sees before scrolling | 45 pages, groups expanded | 8 pinned plus collapsed group headers (N1) |
| Clicks from a chat line to a timeout of a chosen length | 4, fixed at 600 s | 1 click or 1 key (M2) |
| Editor saves that fail and lose the typed input | Every editor | 0 (A1) |
| Redemptions or purchases that take points and do nothing | Not counted; happens on any disabled reward | 0, each refunded (V4) |
| Cooldown and permission notices per 1,000 chat messages | Not counted | Count from phase 1, expect a drop after per-viewer cooldowns (V1) |
| New channels whose alert overlay loads in OBS within 7 days | Not counted | Count from phase 2; set a target after one month of data |
| Bot replies sent more than 30 s after their trigger | Not counted; nothing is ever dropped | 0 (V6) |

---

<!-- merged-from: design/DESIGN-CONSISTENCY-PLAN.md | last change 2026-11-08 -->

# Design consistency plan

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

## Architecture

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

## Figma items

N of M: 29 control rows (18 partial and 11 not checked, of 51 control variants) and 218 icon rows. Matching controls (22 of 51) have no row because this plan lists remaining work only. Icons: 0 of 218 were compared by glyph.

### Controls: partial (18)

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

### Controls: not checked (11)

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

### Icons (218)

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

## Screens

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

## aaoa points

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

## Decisions for Stoney

1. Sidebar and home layout (points 3, 4, 5, 14). The changes are built as a rendered proposal (screenshots at 1280px and 360px) and shown to Stoney before they land. Until then the sidebar groups in `navigation.ts` stay as they are.
2. Role for aaoa_ (point 2). The box shows no role for aaoa_ on Stoney's channel. Granting one is Stoney's call. This plan makes no grant.
3. Brand concepts (points 9, N1 to N3). Pick, change or drop the wordmark, tile, bite and mascot concepts above. Nothing changes in the repo before that.
4. Light theme. The kit is dark only. Not checked whether the dashboard light theme should follow the kit; Stoney decides if the kit gets a light variant.

---

## Order of work

1. Lane E reads the role (point 2). Lane A writes the icon map file and reads the 11 not-checked controls. Lane B starts the shared primitives. All three in parallel.
2. Lane B lands: button (tracking, icon chips, loading state), spinner, input tokens, segmented control, tooltip tail, 1.5px and 2px borders, icon and tag spacing, divider, search stroke, scrollbar gutter.
3. Lane D lands the wording (point 1) and goal-first entry points (point 7) in parallel with step 2.
4. Lane C works sidebar and home proposals first, then the Screens table in chunks, each chunk gated by GATE and SHOT.
5. A finished row is deleted from this file in the same commit that finishes it.

---

<!-- merged-from: design/admin-console-map.md | last change 2026-10-30 -->

# NomNomzBot admin panel: information architecture (S-ADMIN-DIAGNOSE, widened)

Date: 2026-10-30. Author: Arc (researcher worker). Status: scope approved by Stoney on 2026-10-30; page layouts are still proposals.

Stoney's answers (AskUserQuestion, 2026-10-30), which settle section 6:
- G1: "New admin read" (one admin endpoint per channel with sections; support sessions do not pass the channel checks).
- Reasons, verbatim: "Access logs facing the user are only needed when they grant me the ability to act in their name, read only insights should not require this". So read-only admin reads ask for no reason; act-as keeps its reason.
- Channels and Tenants: "Merge".
- Scope: "Yes, build it", in the order of section 5.

Stoney's correction, 2026-10-30, verbatim (it overrides "Channels and Tenants: Merge" above and every "Channel list" row below):
- "one correction that needs to be made is that users and channels are one and the same entiry, just with different data type access on twitch's side. tenants are people who are actually part of the system so this needs to be corrected in the admin pannels"
- "so people that are viewers on multiple platforms (and link their twitch and youtube together) are also tennants but without the full onboarding as a streamer"

What this means for the admin panel (Arc's decision, from the code facts below):
- A **tenant** is a person who joined the system: a streamer (full onboarding, owns a `Channel` row) or a viewer who signed in, for example to link Twitch and YouTube (a `User` with an `AuthSession`, no `Channel`). Today `admin/users` already selects exactly this set (`AdminService.cs:189-197`); `admin/tenants` selects only `Channel` rows (`PlatformAdminService.cs:69`), so it misses the linked viewer.
- A user and their channel are one row in the panel, never two lists. The Channels page and the Users page become one **Tenants** list. Each row shows the person, their linked platforms, and, for a streamer, the channel state (live, status, tier, onboarded).
- The console opens per tenant. Channel tabs (runs, TTS, billing, limits, people, data) show only for a streamer; a linked viewer's console shows identities, sessions and their data.
- A person who only chats is not a tenant. The Support person search keeps finding them.
- Scope is the admin panel. The `User` and `Channel` tables stay as they are.

Stoney, 2026-10-30, verbatim: "i tried to debug anda_six's issues myself but i have no tools for this like i asked for. impersonation does nothing on the new ui. i need highly detailed and informative and feature rich tools in the admin pannel".
Stoney, 2026-10-30, verbatim, on three layouts for one channel page: "Too short sighted view of the scope".

Arc's reading: the admin panel is the operator's console for the whole platform. It is not one page. Stoney must confirm.

Act as (S-ADMIN-ACT-AS) is out of scope here. Other pages only link to it.

---

## 1. Counts (read from the files this run)

### Dashboard

| What | Count | Source |
|---|---|---|
| Admin route records | 23 of 23 | `dashboard/src/views/dashboard/admin/route.ts` |
| Admin `*View.vue` pages | 23 | same folder |
| Admin components (`components/*.vue`) | 38 | same folder |
| Admin nav entries | 23 of 23 routes | `dashboard/src/layouts/dashboard/adminNavigation.ts:47-87` |
| Nav groups | 5 (activity, people, billing, safety, configuration) | same file |
| Admin routes with a path parameter (a deep link to one channel, person, run) | 0 of 23 | `route.ts` (every path is flat, for example `admin/channels`) |

The only deep link today is a query string: `/admin/tenants?tenant=<id>` (seen in a test path).

### Server API (`server/openapi/v1.json`)

| What | Count |
|---|---|
| All operations | 955 |
| Operations under `/admin/` | 94 (49 GET) |
| Operations under `channels/` | 600 (264 GET) |
| Non-admin GET reads an operator needs (keyword filter: runs, events, logs, usage, limits, status, scopes, integrations, deliveries, moderation, TTS, bot, billing) | 164 |
| Admin endpoints the Vue code calls | 91 of 94, from the S-ADMIN-DIAGNOSE plan entry. Not re-counted: the client builds paths from segments, so a literal grep cannot count it. |

### Database (`server/src/NomNomzBot.Application/Abstractions/Persistence/IApplicationDbContext.cs`)

| What | Count |
|---|---|
| DbSets | 194 |
| DbSets that hold operational data (runs, jobs, events, deliveries, connections, tokens, usage, audit, safety ops, flags) | 63 of 194 (list in section 1.2) |

### 1.1 Key facts behind the map

1. **An admin cannot read a channel's data without acting as someone.** Per-channel reads use `[RequireAction(...)]`. `ActionAuthorizationHandler.cs` checks the user's role in the current channel only. `ActionAuthorizationService.cs` has no platform-admin or support-session path (grep for `Grant|Support|IsAdmin|Platform|Iam` finds only permit grants). This is the root cause of "no tools".
2. **The error budget counts webhook deliveries only.** `AdminService.GetErrorBudgetAsync` (`AdminService.cs:774-856`) reads `OutboundWebhookDeliveries`. Failed pipeline runs, Discord posts, TTS and chat sends are not in it.
3. **Server exceptions are not stored.** Serilog writes to the console and to a rolling file, 30 days (`Program.cs:104-118`). No table holds errors.
4. **A run row has no link to the event that started it.** `PipelineExecution` has `TriggerKind`, `TriggeredByUserId`, `Status`, `DurationMs`, `HostCallCount`, `ErrorMessage`, `StepLogsJson`. It has no `CorrelationId` or event id.
5. **The journal has correlation data, but the API hides it.** `EventJournal` has `CorrelationId`, `CausationId`, `Payload`, `ImpersonationSessionId`. The `EventJournalEntry` DTO has none of these.
6. **Step logs are thin.** `PipelineExecutionStepLog` = `stepIndex, actionType, succeeded, durationMs, errorMessage`. No host-call breakdown, no variables, no limit key.
7. **The failure reason is free text.** "Execution exceeded its time budget." (plan entry S-SCRIPT-TTS-WAIT) is only a string. No field says which limit was hit.
8. **TTS usage has no timing.** `TtsUsageRecord` has `CharacterCount, Provider, VoiceId, OccurredAt`. No synthesis duration. The anda_six failure (7-15 s per clip, plan S-SCRIPT-TTS-WAIT) cannot be seen from data.
9. **The admin "events" feed is a toy.** `AdminController.GetEvents` (`AdminController.cs:330-362`) returns the last 20 `ChannelEvents`, guesses a color from the type name, and shows only HH:mm.
10. **The person desk already queries the journal across channels.** `AdminSupportService.GetPersonHistoryAsync` (`AdminSupportService.cs:292-345`) calls the event journal with `ActorUserId` and a justification. This is the pattern to reuse: audited, justified, cross-tenant reads.
11. **The admin has a live channel.** `AdminHub` (`Hubs/AdminHub.cs`) plus 8+ broadcast handlers (audit, billing, data requests, error budget, event replay, access, status). A live tail can ride on it.
12. **Two pages list channels.** Channels (`admin/channels`, `AdminChannel` DTO) and Tenants (`admin/tenants`, `AdminTenant` DTO) overlap.

### 1.2 Operational DbSets (63) and who can read them today

"Admin" = a cross-tenant admin endpoint exists. "Channel" = only a per-channel endpoint exists (blocked for admins, see fact 1). "None" = no read endpoint found. "Not checked" = not traced this run.

| Family | DbSets | Read today |
|---|---|---|
| Runs (4) | PipelineExecutions | Channel (`channels/{id}/pipeline-executions`, `/{id}`) |
| | PipelineRunStates (suspended runs) | None found |
| | CommandUsages, CommandCooldownStates | Not checked |
| Jobs and queues (6) | ScheduledPipelineTasks | Admin (`admin/jobs`, retry) |
| | AlertQueueEntries | Channel (`event-responses/alert-queue`) |
| | TtsApprovalQueueEntries | Channel (`tts/queue`) |
| | ModerationQueueItems | Channel (`moderation/automod/queue`) |
| | PlatformContentPublishJobs | Admin (`platform/content/publish-jobs/{id}`) |
| | MediaShareRequests | Not checked |
| Events (6) | EventJournals | Channel (`event-store/channels/{id}/journal`); admin only per person and in replay preview |
| | ChannelEvents | Admin (`admin/events`, last 20) |
| | ProjectionCheckpoints | None (projection names only, `admin/eventstore/projections`) |
| | TenantSequences, IdempotencyKeys, EventSubjectKeys | None |
| Deliveries (3) | OutboundWebhookDeliveries | Admin (`admin/webhooks/deliveries`, replay, error budget) |
| | DiscordNotificationDispatches | Channel (`discord/connections/{id}/dispatch-log`) |
| | ChatMessages | Channel (`chat/messages`); bot sends as a filter: not checked |
| Platform links (7) | EventSubSubscriptions | Admin (`admin/eventsub/health`) and channel |
| | EventSubConduits, EventSubConduitShards | None |
| | PlatformConnections | Admin per person (support desk) |
| | ChannelMissingScopes | Caller's own channel only (`twitch/diagnostics/missing-scopes`, no channel id) |
| | ChannelBotAuthorizations, BotAccounts | Channel (`bot/status`); admin for the shared bot (`admin/platform-bot`) |
| Integrations and tokens (11) | IntegrationConnections, IntegrationTokens | Channel (`integrations/status`: `needsReauth`, `decryptFailed`) |
| | DiscordGuildConnections, ObsConnections, VtsConnections | Channel |
| | AutomationApiTokens, InboundWebhookEndpoints, OutboundWebhookEndpoints | Channel |
| | SupporterConnections | Caller only (`supporters/connections`) |
| | CryptoKeys, KeyUsageBindings | None (rotation action only) |
| Sessions (3) | AuthSessions, RefreshTokens, IpcDevModeKeys | None for admins (`system/ipc/keys` is local) |
| Usage and billing (7) | UsageRecords, TtsUsageRecords | Admin (`admin/usage`, latest period only) and channel (`billing/usage`) |
| | TenantLimitOverrides | Admin |
| | TierLimits, EntitlementGrants, Subscriptions, Invoices | Admin (billing pages) |
| Audit and privacy (6) | IamAuditLogs | Admin (`admin/audit`) |
| | ErasureRequests | Admin (data requests page) |
| | ComplianceAuditLogs, DeletionAuditLogs | None found |
| | SecurityNotices | Not checked |
| | ConsentRecords | Caller only (`gdpr/consents`) |
| Safety operations (7) | SpamDetections, NetworkBlocks | Admin (trust and safety) |
| | SpamCampaigns, MassBanBatches, NetworkNukeBatches, RaidAssessments, ModerationHistoryEntries | Channel, or admin per person |
| Flags (2) | FeatureFlags, FeatureFlagOverrides | Admin |
| Streams (1) | Streams | Channel (`analytics/streams`) |

---

## 2. Benchmark: six real operator consoles

Each row names only what I read on the cited page this run.

| # | Product | Source URL (fetched 2026-10-30) | Operator tools that matter for a multi-tenant bot platform |
|---|---|---|---|
| 1 | Stripe Workbench | https://docs.stripe.com/workbench/overview | Overview with "Recent errors". Errors tab groups errors by type, with "Occurrences", path, source, and linked logs. Logs tab filters by date, status, method, endpoint, IP, source, **account the request applied to**, version, error code, error type. Events tab filters by date, delivery status, type with wildcards (`customer.*`), resource; each event shows payload and delivery attempts, with **Resend**. Inspector: enter an object id; see JSON, a "Data map" of related objects, its logs and its events. "Copy link" makes a shareable URL of the current view. Health tab: alerts with 30-day history. |
| 2 | Stripe Connect dashboard | https://docs.stripe.com/connect/dashboard | A list of all connected accounts (the tenants) with status badges (Restricted, In review, Enabled, Rejected). Filter to "accounts that are restricted or have other issues that you can help resolve". Per account: an "Actions required" list at the top of the account page. |
| 3 | Sentry Issues | https://docs.sentry.io/product/issues/ and https://docs.sentry.io/product/issues/issue-details/ | Groups "similar events into issues" by fingerprint. Shows first and last seen, how many users are hit. Tabs: Unresolved, For Review, Regressed, Archived, Escalating. Sort by last seen, first seen, events, users. Saved searches. Issue detail: step through events, stack trace, breadcrumbs (what happened before), tags with distribution, affected users, trace preview, assign, resolve, archive, activity history. |
| 4 | Inngest | https://www.inngest.com/docs/platform/monitor/inspecting-function-runs and https://www.inngest.com/docs/platform/replay | Runs list filtered by status, time and app; search by expression over event and output. Run detail: trigger id, the **event payload that started the run**, status and error, a **step timeline** showing where it failed, each retry's error and timing. Rerun the run, or **rerun from a selected step**. Replay many failed runs by function, time range and status after an incident. |
| 5 | Supabase Logs | https://supabase.com/docs/guides/telemetry/logs | One log page over many sources (API gateway, Postgres, Auth, Storage, Edge Functions, Realtime). Free-text search, filters for level, status, method, path, **user**. Time range from the sidebar or by dragging on the timeline. **Live** mode that fetches new events. Detail panel with raw JSON. Shareable URL with the filters. Export to CSV or JSON. |
| 6 | Vercel Runtime Logs | https://vercel.com/docs/logs/runtime | Filters for time, level, route, host, deployment, resource, status, environment. **Live mode**. Search fields include `requestId`, `traceId`, `sessionId`. Detail sidebar: function name, duration, memory, an **Events** timeline with timing, **Outgoing Requests** made during the run, then the log lines. Share by URL. Plan-based retention. |
| 7 | Twitch Mod View | https://help.twitch.tv/s/article/mod-view (JS-only page; read in a real browser) | Mod Actions log with filters. AutoMod queue. Unban requests. Activity feed (follows, subs, bits, raids) with filters. Community panel: click any user to see account age, sub tier, their messages, mod actions against them, mod comments, suspicious and ban-evader flags, shared-ban status, then actions. "Other channels you mod for" switcher. Layout is kept per browser. |

### 2.1 What the benchmark says we need (derived)

Proposal, not settled. Each line names the products it comes from.

1. **Find anything from one box.** Paste an id or a name, land on the object (Stripe Inspector, Vercel search fields).
2. **Tenant list with "needs help" status** and a filter for "has issues" (Stripe Connect).
3. **Per-tenant drill-down with "actions required" on top** (Stripe Connect).
4. **Run trace:** trigger event, step timeline, the failing step, its retries, timings and outgoing calls (Inngest, Vercel).
5. **Error groups** with counts, first and last seen, how many channels are hit, and status (Sentry, Stripe Errors).
6. **Event explorer** with type wildcards, delivery attempts and resend (Stripe Events).
7. **Live tail** for a channel or the platform (Supabase, Vercel).
8. **Replay** of failed work, one or many (Inngest, Stripe resend; we already have event replay and webhook replay).
9. **Shareable URL for every view and filter** (Stripe "Copy link", Supabase, Vercel).
10. **Person card across channels** (Twitch Mod View community panel; we have the support desk).
11. **Health with history**, not only "now" (Stripe Health, 30 days).
12. **Retention stated** on every log page (Vercel).

---

## 3. The map

### 3.1 Navigation (Proposal, not settled)

Arc's reading: an operator works in this order. Find the thing. See if it is broken. Look at why. Fix or escalate. The groups follow that order.

| # | Group | Pages |
|---|---|---|
| 0 | Everywhere | Search box (Command, Cmd/Ctrl+K) in the admin header; breadcrumb; "Copy link" on every view |
| 1 | Home | Triage home |
| 2 | Channels | Channel list; Channel console (tabs) |
| 3 | People | People list; Person console (tabs) |
| 4 | Runs and errors | Runs explorer; Run detail; Error groups; Error budget |
| 5 | Events | Event explorer; Event detail; Live tail; Event replay |
| 6 | Deliveries | Delivery log (webhooks, Discord, chat sends, alerts) |
| 7 | Jobs | Scheduled jobs; Suspended runs; Background services |
| 8 | Bot and connections | Platform bot; Connections health; EventSub and conduits; Providers |
| 9 | Billing and limits | Billing; Usage; Limit hits |
| 10 | Content and defaults | Content; Platform defaults; Spam defaults; Feature flags |
| 11 | Trust and safety | Trust and safety; Data requests |
| 12 | Security and audit | Audit log; Access; Sessions; Security notices |
| 13 | Platform health | System; Server log |

### 3.2 Deep links (Proposal, not settled)

Every object has one URL. Every row that names an object links to it.

| Object | URL | Opens |
|---|---|---|
| Channel | `/app/admin/channels/:channelId/:tab?` | Channel console, tab `summary` by default |
| Person | `/app/admin/people/:userId/:tab?` | Person console |
| Run | `/app/admin/runs/:runId` | Run detail (also opens as a Sheet over a list) |
| Event | `/app/admin/events/:eventId` | Event detail |
| Error group | `/app/admin/errors/:groupKey` | Error group detail |
| Job | `/app/admin/jobs/:jobId` | Job detail |
| Delivery | `/app/admin/deliveries/:kind/:id` | Delivery detail |

Filters live in the query string, so a copied link reopens the same view. A view preference (density, a hide toggle) is remembered with `useLocalStorage` under `nnz.admin.<page>.<name>` (rule: view preferences remembered).

Link web: a channel lists its runs, events, people and jobs. A run links to its channel, its trigger event, the person who triggered it, its pipeline, its error group, and its job if it was scheduled. An event links to its channel, its actor, and every run and delivery it caused (needs correlation, gap G4). A person links to every channel they own, moderate or appear in.

### 3.3 Shared patterns (shadcn new-york, from `dashboard/src/components/ui`)

Components present today: table, tabs, sheet, command, breadcrumb, badge, card, chart, collapsible, item, empty, skeleton, scroll-area, tooltip, popover, dropdown-menu, dialog, alert-dialog, select, toggle-group, kbd, spinner, sonner.

| Pattern | Built from | Used by |
|---|---|---|
| Object list | table + toggle-group filters + select + input search + pager | every list |
| Object console | breadcrumb + header card (name, status badges, primary action) + tabs | Channel, Person |
| Quick look | sheet from the right, same content as the full page | runs, events, deliveries, jobs |
| Trace | item rows in a vertical timeline, collapsible per step, duration bar | run detail, event detail |
| Health card | card with one status badge, one number, one "why" line, one link | Home, channel summary |
| Danger action | alert-dialog with a reason field and a "who this reaches" preview (the blast-radius pattern already used) | suspend, erase, replay, retry |

Sleak rules apply when built: one primary action per group, scarce accent (the accent marks only the worst problem on the page), concentric radius.

### 3.4 Page tables

Status words: **exists** (built and useful), **thin** (built but missing what an operator needs), **missing** (no page).
Source words: an endpoint or table, or **missing: needs ...** (gap id in section 4).

#### Group 0. Everywhere

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Search (Command palette) | Find any object by name or id. | Grouped hits: channels, people, runs, events, jobs, error groups. Paste a ULID or GUID and jump straight to it. | Each hit opens its page. | Open; open in act-as (link to S-ADMIN-ACT-AS). | missing: needs `GET admin/search?q=&kinds=` (G2) | missing |

#### Group 1. Home

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Triage home (replaces Overview) | Answer "is anything broken right now, and for whom". | Platform health strip (API, DB, EventSub, bot, providers). "Channels that need help" ranked by failures in the last 24 h (runs failed, deliveries failed, EventSub broken, token needs reauth, limit hit). Top error groups. Live channel count, users, events today. | Channel row to channel console summary. Error group to group. Health card to its page. | Refresh; time window. | `admin/stats`, `admin/system` exist. Ranking: missing: needs `GET admin/attention` (G3). Events today uses `ChannelEvents` (fact 9, thin). | thin (Overview: 5 counters) |

#### Group 2. Channels

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Tenant list (one list for Channels + Users, Stoney's correction above) | Find anyone who joined and see their state at a glance. | Person, kind (streamer or viewer), linked platforms, and for a streamer: live, status (active, suspended), tier, onboarded, members, **problem badges** (failing runs, broken EventSub, reauth needed, over limit). Last active, created. Filters: kind, live, status, tier, "has problems". | Row to tenant console. | Suspend, reinstate (exist). Act as (link). | `admin/users` selects the right set; `admin/tenants` returns channel rows only. Problem badges: missing (G3). | thin (two pages, linked viewers missing from the channel list, no problem signal) |
| Channel console: Summary | One screen that says what is wrong with this channel and why. | "Needs attention" list (Stripe-style actions required). Health cards: bot in chat, each platform connection, EventSub topics, integrations, last failed run, usage against each limit, tier. Last 10 failures across runs and deliveries. | Each card to its tab. Each failure to its run or delivery. | Act as (link). Copy link. | missing: needs the admin channel read family (G1) | missing (`ChannelDetailPanel.vue` shows 8 facts only) |
| Channel console: Runs | Every pipeline, command, script and timer run of this channel. | Time, trigger kind, pipeline, who triggered, status, duration, host calls, error. Filters: failures only, pipeline, trigger, time, error text. | Row to run detail. Pipeline name to the Content tab item. | Re-run as test (see run detail). | `channels/{id}/pipeline-executions` (has `failuresOnly`, `pipelineId`). Admin access: G1. | missing |
| Channel console: Events | What happened in this channel, in order. | Journal rows: time, type, source, actor, position. Filters: type (wildcard), source, actor, time. | Row to event detail. Actor to person. | Replay from here (pre-fills Event replay). Live tail toggle. | `event-store/channels/{id}/journal`. Admin access: G1. | missing |
| Channel console: Connections | Is every platform and integration of this channel working. | One row per provider: Twitch, Kick, YouTube, X Live (if wired: not checked), Spotify, Discord, OBS, VTS, TTS provider, inbound and outbound webhooks, automation tokens. For each: connected, account, granted scopes against needed scopes, needs reauth, decrypt failed, last error. Twitch: missing scopes list. Bot: in chat, which account, shared or own. | Discord row to its dispatch log. Webhook row to deliveries. | Ask streamer to reconnect (a notice, not a token action). | `integrations/status`, `bot/status`, `discord/connections`, `obs/connection`, `vts/connection`, `webhooks/*`, `automation/tokens`. Twitch scopes for any channel: missing (G6). Admin access: G1. | missing |
| Channel console: EventSub | Does Twitch reach this channel. | Each subscription: type, version, transport, status, cost, last error, expiry. Conduit shard if conduit mode. | none | Resubscribe one topic (missing action, G7). | `channels/{id}/eventsub/subscriptions`, `admin/eventsub/health`. Shards: missing (G7). | thin (admin page is cross-tenant only) |
| Channel console: Usage and limits | Is the channel hitting a limit, and which. | Every limit: current, limit, safety baseline, tier default, override. Meters by period (script ms, TTS characters, ...). History by day. Limit-hit events. | Limit to the runs it failed. | Set or clear override (exists). Grant tier (exists). | `billing/limits`, `billing/usage` (channel); `admin/tenants/{id}/limits` (admin). History and limit hits: missing (G5, G9). | thin (overrides only, in Tenants) |
| Channel console: Billing | The channel's plan and money. | Tier, grants, invoices, founder badge, invite used. | Invoice to refund dialog. | Grant tier, grant founder, end grant, refund (exist). | `admin/billing/channels/{id}/*` | exists (in Billing page, `BillingChannelPanel.vue`) |
| Channel console: Content | What the channel built. | Commands, pipelines, scripts (with versions and enabled), timers, event responses, widgets, rewards. Each with "last run" and "last failure". | Item to its runs filtered. | none (edits happen in act-as). | `admin/support/tenants/{id}/commands`, `/pipelines` exist. Scripts, timers, event responses, widgets: missing (G1 sections). | thin (support desk lists commands and pipelines) |
| Channel console: Chat and moderation | What the bot and mods did in chat. | Mod log, bans, AutoMod queue, shield state, spam detections, mass-ban batches, raid assessments, bot's own sent messages. | User to person console. | none here (moderation acts in act-as). | `moderation/log`, `moderation/automod/queue`, `moderation/shield`, `moderation/raid-assessments`, `moderation/actions/mass-ban/batches`. Bot sends: not checked. Admin access: G1. | missing |
| Channel console: Queues | What is waiting. | Alert queue, TTS queue and approvals, media share requests, scheduled jobs, suspended runs. | Job to job detail. Suspended run to run detail. | Retry job (exists). | `event-responses/alert-queue`, `tts/queue`, `admin/jobs` (filter by channel: missing). Suspended runs: missing (G8). | missing |
| Channel console: People | Who has a role here. | Owner, members, moderators, roles, effective permissions. | Person to person console. | Act as this person (link). | `admin/tenants/{id}/members`, `channels/{id}/roles/effective/{userId}`. | thin (`TenantMembersPanel.vue`) |
| Channel console: Flags | Which features are on for this channel. | Every flag with its global value and this channel's override. | Flag to Feature flags page. | Set or clear override (exists). | `admin/feature-flags/overrides`, `channels/{id}/features`. | thin (on Feature flags page only) |
| Channel console: Audit | What operators and the system did to this channel. | IAM audit rows for this channel, act-as sessions, replays, retries, limit changes. | Operator to person. | none | `admin/audit?targetBroadcasterId=` exists. | thin (no per-channel entry point) |
| Channel console: Data | Lifecycle actions. | Erase preview, export, remigrate. | none | Export, remigrate, erase (exist, danger dialog). | `admin/tenants/{id}/export`, `/remigrate`, `/erase/preview`, `/erase` | exists (in `TenantActions.vue`) |

#### Group 3. People

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| People search (Support people search; tenants live in the Tenant list) | Find anyone the bot has seen, tenant or chatter. | Name, login, platform, identities, role, channels owned, last active, flags (anonymized, platform staff). | Row to person console. | none | `admin/users`, `admin/support/people` | thin (two pages) |
| Person console: Summary | Who this person is across the platform. | Identities, platform connections, channels owned and moderated, IAM roles, entitlements, trust scores, last seen. | Channel to channel console. | Act as (link). | `admin/support/people/{id}` | exists (support desk, needs a URL) |
| Person console: History | What this person did and what was done to them, everywhere. | Journal rows by actor across channels; moderation history; community standings. | Event to event detail. Channel to console. | none | `admin/support/people/{id}/history` (journal by actor) | exists (needs filters: type, channel, time) |
| Person console: Runs | Runs this person triggered. | Same columns as the runs explorer, filtered by person. | Run detail. | none | missing: runs explorer with `triggeredBy` (G1/G4 family) | missing |
| Person console: Sessions | Where this person is signed in. | Auth sessions, devices, created, last used, act-as sessions on them. | none | Revoke session (missing action). | missing: needs sessions read (G11) | missing |
| Person console: Data and safety | Privacy and safety state. | Consents, data requests, network blocks, cross-channel signals. | Request to data requests. | Network block (exists). | `admin/trust-safety/*`, data requests page. Consents for another person: missing (G12). | thin |

#### Group 4. Runs and errors

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Runs explorer | Every run on the platform. | Time, channel, pipeline, trigger kind, person, status, duration, host calls, failure kind, limit hit, error. Filters: channel, status, failure kind, trigger, pipeline, person, time, error text. | Run detail. Channel. Person. Error group. | Bulk replay of failed runs (Inngest replay) is a later slice. | missing: needs `GET admin/runs` (G4) | missing |
| Run detail | Why this run failed, step by step. | Header: channel, pipeline and version, trigger kind, trigger event, person, start, duration, status, failure kind, limit key and value. Step timeline: each step with action type, duration bar, result, error. Inside a script step: each host call (name, duration, result), so a 12 s `tts.speak` wait shows at once. Inputs and variables (redacted where secret). | Trigger event. Pipeline in Content tab. Error group. Job. | Re-run as a test run (uses the existing `pipelines/{id}/test-run` under act-as or an admin variant: decide). Copy link. | Detail exists per channel (`pipeline-executions/{id}`); trigger link, host calls, failure kind, limit key: missing (G4, G5). | missing |
| Error groups | Group the same failure across channels. | Group key (normalized message plus failure kind plus action type), count, channels hit, first and last seen, trend, status (open, resolved, regressed). Sources: runs, deliveries, Discord dispatches, TTS failures, EventSub errors, server exceptions. | Group to its runs and deliveries. Channel list for the group. | Mark resolved; note. | missing: needs `GET admin/errors` (G10) | missing |
| Error budget | Success rate per channel against a target. | Today: webhook deliveries only (fact 2). Proposed: one row per channel with per-source rates (runs, webhooks, Discord, TTS, chat sends). | Channel. Source to its list. | none | `admin/error-budget` (webhooks only) | thin |

#### Group 5. Events

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Event explorer | Search the event journal across channels. | Time, channel, type, source, actor, correlation. Filters: channel, type with wildcard (`channel.chat.*`), source, actor, time, correlation id. | Event detail. Channel. Person. | Pre-fill Event replay. | missing: needs `GET admin/journal` (G4 family). Per-channel journal exists. | missing |
| Event detail | One event and everything it caused. | Payload (read-only, internally audited), actor, on-behalf-of, impersonation session, correlation and causation chain, the runs, deliveries, alerts and chat sends it caused. | Each caused item. | Replay this event to one projection. | missing: journal DTO lacks payload and correlation (fact 5, G4) | missing |
| Live tail | Watch events and failures as they happen. | Streaming rows for one channel or the platform, with pause. | Row to detail. | Pause, filter. | missing: needs an `AdminHub` group per channel (G13) | missing |
| Event replay | Rebuild a projection from the journal. | Scope, count preview, history. | Channel. | Preview, execute (exist). | `admin/eventstore/*` | exists |
| Projections | Is every read model up to date. | Projection, checkpoint position, lag against the journal head, last error. | Replay pre-filled. | none | missing: `ProjectionCheckpoints` has no read (G14) | missing |

#### Group 6. Deliveries

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Delivery log (one page, a kind filter) | Did the bot's output arrive. | Kind (webhook, Discord post, chat send, alert, TTS), channel, target, status, attempt, response code, duration, error, time. | Delivery detail. Channel. Trigger event. | Replay a webhook (exists). Resend a Discord post (missing). | Webhooks: `admin/webhooks/deliveries` exists. Discord: channel only. Chat sends, alerts, TTS: missing (G15). | thin (webhooks only) |

#### Group 7. Jobs

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Scheduled jobs | Delayed pipeline work. | Channel, pipeline, due, fired, status, who. Filters: channel, status (missing). | Channel. Run it produced (missing link). | Retry (exists). | `admin/jobs` | exists (no filters) |
| Suspended runs | Runs waiting for an event or a timeout. | Channel, pipeline, step, waiting for, timeout at, runtime so far. | Run detail. | Cancel; resume (missing actions). | missing: `PipelineRunStates` has no read (G8) | missing |
| Background services | Is every worker running. | Each hosted service: running, last tick, last error, queue depth. | none | none | missing: needs a status contract (G16). `admin/system` lists service health names and status only. | missing |

#### Group 8. Bot and connections

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Platform bot | The shared bot account. | Connection, account, channels using it. | Channels list filtered "uses shared bot". | Reconnect by device flow (exists). | `admin/platform-bot/*` | exists |
| Connections health (cross-tenant) | Which channels have a broken link. | One row per channel and provider (Twitch, Kick, YouTube, Spotify, Discord, OBS, VTS, TTS, webhooks): needs reauth, decrypt failed, missing scopes, last error. | Channel console Connections tab. | none | missing: needs the admin connections read (G6) | missing |
| EventSub and conduits | Does Twitch reach the platform. | Per channel topic status (exists). Conduit and shard state, transport, last reconnect (missing). | Channel EventSub tab. | none | `admin/eventsub/health`; shards missing (G7) | thin |
| Providers | App credentials per provider. | Twitch, Spotify, Kick, Discord, YouTube credentials. | none | Save, clear (exist). | `admin/providers` | exists |

#### Group 9. Billing and limits

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Billing | Tiers, invites, priced units, per-channel billing. | As today. | Channel console Billing tab. | As today. | `admin/billing/*` | exists |
| Usage | Use and cost per channel. | Latest period meters and cost; TTS characters. Proposed: pick a period; history by day. | Channel console Usage tab. | none | `admin/usage` (latest period only) | thin |
| Limit hits | Who hits which limit, and how often. | Limit key, channel, count of hits, last hit, tier, current limit. | Runs that failed on it. | Set override (exists, in channel). | missing: needs a limit-hit record (G5, G9) | missing |
| TTS performance | Is a voice or provider slow. | Per provider and voice: count, median and p95 synthesis time, failures. | Channels using the voice. | none | missing: `TtsUsageRecord` has no duration (fact 8, G17) | missing |

#### Group 10. Content and defaults

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Content | Platform content channels install. | Definitions, versions, publish jobs. | Publish job. | Draft, publish, retire (exist). | `platform/content/*` | exists |
| Platform defaults | Defaults for actions, replies, events, voice. | As today, with blast radius. | none | Edit with preview (exist). | `admin/platform-defaults/*` | exists |
| Spam defaults | Default spam policy. | As today. | none | Save (exists). | `admin/spam-defense/defaults` | exists |
| Feature flags | Flags and per-channel overrides. | As today, with blast radius. | Channel console Flags tab. | Set, override (exist). | `admin/feature-flags/*` | exists |

#### Group 11. Trust and safety

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Trust and safety | Review queue, cross-channel signals, network blocks. | As today. | Person console. Channel console. | Confirm, overturn, block, lift (exist). | `admin/trust-safety/*` | exists (person links missing) |
| Data requests | Export and erasure requests. | As today. | Person (hashed by design). | Retry (exists). | data requests endpoints | exists |

#### Group 12. Security and audit

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| Audit log | Every operator action. | IAM checks with filters (exist). Proposed: add compliance and deletion audit as sources. | Operator person. Target channel. | none | `admin/audit` (IAM only). Compliance and deletion logs: missing (G12). | thin |
| Access | Staff principals and roles. | As today. | Person. | Assign, revoke, deactivate (exist). Act as moves out (S-ADMIN-ACT-AS). | `platform/iam/*`, `admin/access/*` | exists |
| Sessions | Sign-in and act-as sessions across the platform. | User, created, last used, device, act-as flag, expiry. | Person. | Revoke (missing). | missing (G11) | missing |
| Security notices | Notices the platform raised to channels. | Channel, kind, time, dismissed. | Channel. | none | missing: `SecurityNotices` admin read (not checked, G18) | missing |
| Encryption key | Re-wrap data keys. | As today. | none | Rotate (exists). | `admin/security/rotate-encryption-key` | exists (inside System) |

#### Group 13. Platform health

| Page | Purpose | Shows | Drill-downs | Actions | Source | Status |
|---|---|---|---|---|---|---|
| System | The running process. | Health per service, version, memory, CPU, updates, totals. Proposed: 30-day health history (Stripe Health). | none | Check for updates (exists). | `admin/system`, `admin/health` | exists (no history) |
| Server log | Server warnings and errors without SSH. | Level, time, message, channel id and correlation id when present, exception. Filters: level, text, channel, time. Live mode. Retention stated (30 days, `Program.cs:116`). | Channel. Run (by correlation). | none | missing: no store (fact 3, G10) | missing |

### 3.5 Page count of the map

Counted row by row from the tables in 3.4 (57 rows).

| Group | Rows | exists | thin | missing |
|---|---|---|---|---|
| 0 Everywhere | 1 | 0 | 0 | 1 |
| 1 Home | 1 | 0 | 1 | 0 |
| 2 Channels | 15 | 2 | 7 | 6 |
| 3 People | 6 | 2 | 2 | 2 |
| 4 Runs and errors | 4 | 0 | 1 | 3 |
| 5 Events | 5 | 1 | 0 | 4 |
| 6 Deliveries | 1 | 0 | 1 | 0 |
| 7 Jobs | 3 | 1 | 0 | 2 |
| 8 Bot and connections | 4 | 2 | 1 | 1 |
| 9 Billing and limits | 4 | 1 | 1 | 2 |
| 10 Content and defaults | 4 | 4 | 0 | 0 |
| 11 Trust and safety | 2 | 2 | 0 | 0 |
| 12 Security and audit | 5 | 2 | 1 | 2 |
| 13 Platform health | 2 | 1 | 0 | 1 |
| **Total** | **57** | **18** | **15** | **24** |

The 18 that exist are mostly configuration pages. The 24 missing pages are mostly diagnosis pages: runs, events, connections, errors, deliveries, queues.

---

## 4. Gap list: what the map needs that has no server source

Rule applied: one parameterized read per family, each item a small registered class (`one-parameterized-read-not-many-endpoints`). Names use `NomNomzBot.*`. Read-only admin reads take no justification (Stoney, 2026-10-30) and are gated by the platform-admin permission; the operator's IAM audit still records them internally, and nothing about them is shown to the streamer. A reason is asked only when an action grants acting in the user's name (act-as).

| Id | Gap | Needs (Proposal, not settled) | Unblocks |
|---|---|---|---|
| G1 | Admins cannot read one channel's data (fact 1). | `GET admin/channels/{broadcasterId}/diagnostics?sections=summary,runs,events,connections,eventsub,usage,limits,content,moderation,queues,flags`. One endpoint, no justification (read-only). Each section is a class implementing `NomNomzBot.Application.Admin.Diagnostics.IChannelDiagnosticSection` that wraps the existing channel query service (for example `IPipelineExecutionQueryService`). Section paging passes through. Decided 2026-10-30: this admin read family, not support sessions passing `ActionAuthorizationService`. | Every Channel console tab |
| G2 | No global search. | `GET admin/search?q=&kinds=channel,person,run,event,job,error`. Each kind is a registered `IAdminSearchProvider`. An id paste resolves directly. | Search |
| G3 | No "needs attention" signal. | A `summary` section in G1, plus `GET admin/attention?window=24h` that ranks channels by failure counts per source. Each source is a registered `IAttentionSignal` (runs failed, deliveries failed, EventSub errors, reauth needed, limit hits). Each signal names who can fix it (Stoney, 2026-10-30, verbatim: "Health checks that a user can act on should be shown to the user, something only I can act on should be shown to me"): user-fixable signals (reauth, missing scopes, a key that no longer decrypts) also reach the streamer; operator-only signals (platform app credentials, server keys, EventSub transport, provider outages) reach only this console. | Home, channel list badges |
| G4 | No cross-tenant runs or journal, no run-to-event link, journal DTO hides payload and correlation (facts 4, 5). | (a) `CorrelationId` and `TriggerEventId` columns on `PipelineExecution` (both migration sets). (b) `GET admin/runs?channel=&status=&failureKind=&trigger=&pipelineId=&triggeredBy=&from=&to=&q=` and `GET admin/runs/{id}`. (c) `GET admin/journal?channel=&type=&source=&actor=&correlation=&from=&to=` and `GET admin/journal/{eventId}?includePayload=true` returning correlation, causation, impersonation session and caused items. | Runs explorer, Run detail, Event explorer, Event detail, Person runs |
| G5 | Failure reason is free text; no limit key; no host-call spans (facts 6, 7). | On the run row: `FailureKind` (enum: limit, timeout, host-call error, script error, permission, platform API error, canceled) and `LimitKey` plus `LimitValue`. In step logs: a `hostCalls` list (name, duration ms, ok, error). Both migration sets. | Run detail, Limit hits, Error groups |
| G6 | Connection health only for the caller's own channel; Twitch scope diagnostics have no channel id. | A `connections` section in G1 and `GET admin/connections?provider=&state=needsReauth,decryptFailed,missingScopes` across channels. Covers every integrated provider: Twitch, Kick, YouTube, Spotify, Discord, OBS, VTS, TTS providers, webhooks, automation tokens (rule: external-api-full-coverage). | Connections tab, Connections health |
| G7 | No conduit or shard read; no resubscribe action. | Conduit and shard state inside `admin/eventsub/health` (an option, not a new route). A `POST admin/channels/{id}/eventsub/resubscribe?type=` action with audit. | EventSub pages |
| G8 | Suspended runs have no read. | A `queues` section in G1 and a `status=suspended` option on `admin/runs` reading `PipelineRunStates`. Cancel and resume actions with audit. | Suspended runs, Queues tab |
| G9 | No usage history and no limit-hit record. | A `period` and `granularity=day` option on `admin/usage`. A limit-hit row written when a limit refuses work (channel, limit key, value, time, run id). | Usage, Limit hits |
| G10 | No error store and no grouping (fact 3). | A Serilog sink that writes Warning and above to a bounded table (with channel id and correlation from the log context), and `GET admin/errors?source=runs,deliveries,discord,tts,eventsub,server&status=&from=&to=` that groups by a fingerprint. Each source is a registered `IErrorSource`. | Error groups, Server log, Error budget widening |
| G11 | No session read or revoke. | `GET admin/sessions?user=&actAs=` and `DELETE admin/sessions/{id}` with audit. | Sessions, Person sessions |
| G12 | Compliance and deletion audit, and another person's consents, have no admin read. | A `source=iam,compliance,deletion` option on `admin/audit`. Consents as a section of the person read. | Audit log, Person data |
| G13 | No live tail. | An `AdminHub` group per channel (`admin-channel:{id}`) fed by the journal append and by run completion, with the same IAM check as the hub. | Live tail, live Channel console |
| G14 | Projection lag unknown. | Checkpoint position and journal head in `admin/eventstore/projections` (an option on the existing read). | Projections |
| G15 | Only webhook deliveries are visible across channels. | `GET admin/deliveries?kind=webhook,discord,chat,alert,tts&status=&channel=`. Each kind is a registered `IDeliverySource`. This route replaces the webhook-only route. | Delivery log |
| G16 | No worker status. | A `NomNomzBot.Application.Platform.IWorkerStatusReporter` each hosted service updates (last tick, last error, queue depth), read through `admin/system?include=workers`. | Background services |
| G17 | TTS synthesis time not recorded (fact 8). | `SynthesisMs` and `Failed` on `TtsUsageRecord` (both migration sets). A `tts` option on `admin/usage`. | TTS performance, anda_six diagnosis |
| G18 | Security notices: admin read not checked. | Check first. If missing, a section in G1 and a cross-tenant option on the audit family. | Security notices |

---

## 5. Build order

Proposal, not settled. One slice = one page, one tab, or one server source. Server first where the source is missing. The order follows "most useful for debugging a streamer's failure first": the anda_six case (runs fail on a time budget while a TTS call is slow) must be fully visible after slice 6.

| # | Slice | Kind | Needs | Done when |
|---|---|---|---|---|
| 0 | Decide G1: admin diagnostics family, or read-only support session in `ActionAuthorizationService`. | Decision (Stoney) | none | Stoney picks one. |
| 1 | S-ADMIN-DIAG-READ: G1 endpoint with sections `summary` and `runs` (list and detail), no reason, internal audit. | Server | 0 | A test reads another channel's failed runs as a platform admin with no reason asked, and the internal audit row exists; a non-admin gets 403. |
| 2 | S-ADMIN-CHANNEL-CONSOLE: routes `/app/admin/channels/:channelId/:tab?`, header, tabs, breadcrumb, Copy link; merge Channels and Tenants lists into one. | UI | 1 | Opening a channel URL after reload shows the same tab; the old two pages redirect. |
| 3 | S-ADMIN-RUNS-TAB: Runs tab and Run detail sheet with the step timeline. | UI | 1 | anda_six's failed runs show step, duration and error text without act-as. |
| 4 | S-RUN-FAILURE-SHAPE: G5 (failure kind, limit key and value, host-call spans), both migration sets. | Server | none | A test run that times out on a slow host call records `FailureKind=timeout`, the limit key, and the host call with its duration. |
| 5 | S-TTS-TIMING: G17 (synthesis ms on TTS usage), both migration sets. | Server | none | A synthesized clip records its duration; a failed one records `Failed`. |
| 6 | Run detail shows host calls, failure kind and limit; Usage and limits tab (current values plus G9 history). | UI + server (G9) | 3, 4, 5 | The run page says "Hit limit X at Y; 12.3 s spent in tts.speak". |
| 7 | S-ADMIN-CONNECTIONS: G6 section plus Connections tab, all providers. | Server then UI | 1 | Each provider row shows reauth, decrypt and scope state for any channel. |
| 8 | EventSub tab plus G7 shard state and resubscribe. | Server then UI | 1 | A broken topic shows its last error, and resubscribe fixes it with an audit row. |
| 9 | S-RUN-CORRELATION plus journal section: G4 (a) and the Events tab and Event detail with caused items. | Server then UI | 1 | From a run, one click opens its trigger event, and back. |
| 10 | Summary tab plus G3 attention signals. | Server then UI | 3, 6, 7, 8 | The summary lists every current problem with a link to its cause. |
| 11 | Home triage with ranked channels. | UI | 10 | The worst channel is first, with its reason. |
| 12 | Runs explorer (cross-tenant), G4 (b). | Server then UI | 4, 9 | Filter "failed, limit, last 24 h" across all channels works and links to each run. |
| 13 | Error groups, G10 (sink plus grouping). | Server then UI | 4, 12 | The same failure in 3 channels shows as one group with count 3 channels. |
| 14 | Search, G2. | Server then UI | 2, 12 | Pasting a run id or a channel name lands on its page. |
| 15 | People console (merge Users and Support), URLs, History filters, Runs by person. | UI (+ G4 option) | 12 | A person URL opens the same tab after reload. |
| 16 | Delivery log, G15. | Server then UI | 9 | A failed Discord post and a failed webhook show on one page. |
| 17 | Queues tab and Suspended runs, G8. | Server then UI | 1 | A waiting run shows what it waits for; cancel works with audit. |
| 18 | Live tail, G13. | Server then UI | 9 | A new event in a test channel appears within 2 s without reload. |
| 19 | Content tab sections (scripts, timers, event responses, widgets) with last run and last failure. | Server then UI | 1, 3 | Each item links to its runs. |
| 20 | Chat and moderation tab. | UI on G1 sections | 1 | Mod log, AutoMod queue and raid assessments show for any channel. |
| 21 | Error budget widened to all sources. | Server then UI | 13 | Each channel shows per-source success rates. |
| 22 | Server log page. | UI | 13 | Warnings filter by channel and level, with live mode. |
| 23 | Sessions, G11. | Server then UI | 15 | Revoking a session signs that device out, with audit. |
| 24 | Audit sources, G12; Security notices, G18. | Server then UI | none | Compliance and deletion rows show on the Audit page. |
| 25 | Projections lag, G14; Background services, G16; System health history. | Server then UI | none | Each projection shows its lag; each worker shows last tick. |

Slices 1 to 6 answer Stoney's anda_six case. Slices 7 to 11 make one channel fully diagnosable. Slices 12 to 18 make the platform searchable and live. The rest complete the console.

---

## 6. Open questions only Stoney can answer

1. G1: a new admin read family, or a read-only support session that passes the channel action check? (Arc's reading: the family is narrower and safer; the session reuses more.)
2. Must every admin read of one channel ask for a reason (as the person desk does today), or only reads of message text and event payloads?
3. Merge Channels and Tenants into one Channels list? (Arc's reading: yes; they show the same channels.)

---

<!-- merged-from: design/old-bot-pipeline-capability-analysis.md | last change 2026-09-30 -->

# Old-bot capability analysis — what the new pipeline tree must support

Source: `C:\Projects\StoneyEagle\nomercy-bot` (read-only). Scope: `src/NoMercyBot.CommandsRewards/`
— 57 scripted commands, 5 rewards, 1 reward-change-handler, 1 widget, plus 1 hosted timer service
they depend on. Every C# file here is a Roslyn-compiled script implementing `IBotCommand` /
`IReward` / `IRewardChangeHandler` — this **is** the old bot's "pipeline system": hand-written C#
standing in for what the new tree must do declaratively.

Cross-checked against current specs: `commands-pipelines.md` (flat pipeline actions/conditions,
§10 deferred one-shot scheduling — already as-built) and `pipeline-control-flow.md` (tree D1–D6:
`if`/`switch`/`loop`/`random_branch`/`run_pipeline`). When this analysis was written (2026-08-24) the AND/OR
condition tree and wait-for-event were absent from the code; both are built now (see "Where this went").

**Where this went.** The gap list below fed `spec/pipeline-tree-and-editor.md` (condition tree, `try`,
`detached_step`, `wait_for_event`, persisted runs, triggers) and the code that followed it. Old-bot behaviour
is now shipped as ordinary editable pipelines built from generic blocks, not as bespoke features:
`server/src/NomNomzBot.Infrastructure/Content/Commands/CommandFlowImporter.cs` turns a command spec into
pick lists plus an `if` chain, and `RaidFlowSeeder.cs` seeds `!raid` from `start_raid`, `obs_switch_scene`,
`send_message` and `wait`. Section 3 is the closed-versus-open ledger.

---

## 1. Behaviour inventory

| # | Behaviour | File:line | Trigger | Non-trivial because |
|---|---|---|---|---|
| 1 | `!fight`/`!hit` snarky attack | `commands/Fight.cs:206-319` | command + runtime alias registration | 5-way branch (self/bot/known-user/Twitch-stranger/fake-name) via DB lookup + live Twitch API fallback; weighted random text pool per branch; TTS side effect |
| 2 | `!hug` mirrors Fight's branch shape | `commands/Hug.cs:185-246` | command | same 5-way classification + random pool + TTS |
| 3 | BSOD reward (fake OS crash) | `rewards/Bsod.cs:281-401` | channel-points redeem | reads a **Widget's JSON settings** for enabled OS list → random OS → random SSML template → string-length-conditional SSML rewrite (regex rate/break-time rewrite) → TTS synth → **timed external-service choreography**: pause Spotify, `Task.Delay(computed ms)`, resume Spotify; refund-on-any-failure |
| 4 | `!raid <user> [seconds]` | `commands/Raid.cs:30-291` | command (broadcaster only) | fire real Twitch raid, then **wall-clock-aligned** multi-stage countdown (chat messages at 45/30/15/10/5/3/2/1s) computed against Twitch's own fixed 90s server timer, parallel OBS scene switch (fire-and-forget), final wait computed from recorded timestamp not elapsed-time, then stop OBS + pause Spotify; duplicate-raid error is caught **by matching exception message text** |
| 5 | Lucky Feather steal (reward) | `rewards/LuckyFeather.cs:90-201` | channel-points redeem | self-steal blocked; holder lookup = "latest Record row of type LuckyFeather"; **live-mutates the Twitch reward's cost/title/description** (cost +1 each steal) via Helix; random flavour text with 2 named placeholders; overlay event |
| 6 | Lucky Feather enable/disable/hide/reappear | `changes/LuckyFeatherChange.cs:156-322` | **reward-configuration-change webhook**, not a command | 4 distinct sub-triggers (OnEnabled/OnDisabled/OnPauseStatusChanged/OnResumeStatusChanged) each with its own random text pool, live Helix reward-prompt rewrite, overlay event, best-effort TTS |
| 7 | Lucky Feather hold/cooldown cycle | `Services/Twitch/LuckyFeatherTimerService.cs:8-260` | stream.online / stream.offline / on-steal | **stateful hosted timer**: first steal starts a random 3-5 min hold, then auto-hides (pause reward + overlay event), random 5-10 min cooldown, then auto-reappears — re-arms only on the *first* steal after reappearing; cancelled cleanly on stream-offline; replays "already live" state on bot restart |
| 8 | Voice Swap reward | `rewards/VoiceSwap.cs:44-190` | channel-points redeem with text input | cross-user DB write (swaps two users' `UserTtsVoice` rows), **ephemeral in-memory state** (`ConcurrentDictionary` of pending swaps with expiry), self-fire-and-forget `Task.Run` timer that reverts after 5 min **only if the swap wasn't already superseded** (dedupe-by-partner-id check) |
| 9 | `!sus <user>` credibility score | `commands/Sus.cs:112-168` | command | multi-signal scoring: message count, command ratio, song-request count, first-seen recency, **+ random jitter**, clamped 0-100, then a random roll compared against the score to pick a response tier from 3 pools |
| 10 | `!stats` | `commands/Stats.cs:105-191` | command | 4 parallel DB aggregate queries, no-data branch, overlay event publish |
| 11 | `!todo add/list/done/remove` | `commands/Todo.cs:96-260` | command with subcommand arg | full CRUD over `Records`, per-user list numbering (position in filtered list ≠ DB id), target-user resolution via live Twitch API |
| 12 | `!voice` set/list/search | `commands/Voice.cs` (347 lines) | command with subcommand arg | multi-provider TTS voice catalogue, per-locale grouping, fuzzy/partial name matching against enabled providers only, per-user voice preference upsert |
| 13 | `!songrequest` | `commands/SongRequest.cs` (364 lines) | command | Spotify search, duplicate-in-queue detection, URL-vs-search-term parsing (`for (i = 0; i < urlParts.Length-1; i++)`), per-user request-count limits from DB, record persistence |
| 14 | `!ratio <user>` | `commands/Ratio.cs` (273 lines) | command | pulls stats for **two** users, tie/self/not-found branches, then buckets the delta into a pool-of-pools (outcome pool → random line within it) |
| 15 | `!quote` | `commands/Quote.cs` (219 lines) | command | random-skip over a DB count (`Random.Shared.Next(count)` then `.Skip(skip).Take(1)`) — index-based random row pick, not `ORDER BY random()` |
| 16 | `!auction`/`!telsell`/`!scam`/`!karen`/`!detective`/`!narrator`/`!dramatic`/`!stoneyai`/`!translate`/`!confess`/`!trial`/`!rigged`/`!banger`/`!weather`/`!whisper`/`!slow`/`!yell` | `commands/*.cs` (~20 files) | command | shared shape: generate 2-4 random numeric "stats" (`Random.Shared.Next(...)`), splice into one of a large random template pool, publish a `channel.chat.message.tts` widget event carrying the text — **the same generic shape repeated ~20 times by hand** |
| 17 | `!mock` | `commands/Mock.cs:53-148` | command | pulls target's **last chat message** from DB, then per-character alternating-case transform (`foreach (char c in input)`), composes with random intro |
| 18 | `!lurk` / `!unlurk` | `commands/Lurk.cs`, `Unlurk.cs` | command | single-row keyed `Storage` upsert (JSON blob keyed by broadcaster) holding a lurker id-set; already-lurking / not-lurking branches; TTS |
| 19 | `!wrongsong` | `commands/WrongSong.cs` | command | finds **most recent** `Record` of type song-request for that user, removes it, calls Spotify skip conditionally on whether it's still playing |
| 20 | `!leaderboard` | `commands/Leaderboard.cs:48-77` | command | groups `Records` by user, ranks, publishes an overlay show event with top-N |
| 21 | `!setpronoun` | `commands/SetPronoun.cs` | command | **raw parameterized SQL** (`ExecuteSqlRawAsync`) instead of EF, live Twitch user lookup, validates against an allow-list table |
| 22 | `!followage` | `commands/Followage.cs` | command | single Twitch Helix follow-relationship lookup, no-follow branch |
| 23 | `!banger`/`!banSong` playlist ops | `commands/Banger.cs`, `BanSong.cs` | command | cached-with-`??=` config lookup, Spotify playlist add/ban-list persistence, "already in playlist" branch |
| 24 | `!skip` (mod/self scoped) | `commands/Skip.cs` | command | permission-scoped: self can skip own request only, mod can skip any; looks up requester's queued `Record` rows |
| 25 | `!commands` | `commands/Commands.cs:17-41` | command | **introspects the live command registry itself** filtered by the caller's permission level — a meta-capability over whatever commands exist |
| 26 | `!help <command>` | `commands/Help.cs` | command | same registry introspection, per-command detail lookup |

**26 distinct behaviour families across ~63 files.** The ~20 "TTS bit" commands (row 16) are the
clearest existing evidence for **generic primitives already working** in the old bot — they differ
only in template pool + numeric ranges, i.e. they are *data*, not code, and should never have been
one file each.

---

## 2. Per-behaviour decomposition into generic primitives

### Fight/Hug (#1, #2) — classification branch + weighted text + TTS
- **Trigger:** `command` (+ needs "register a second trigger word for the same pipeline" — today's
  alias hack in `Fight.cs:214-247` re-registers a whole second `ChatCommand` from inside `Init`).
- **Conditions:** `var_compare equals` (self-name, bot-name checks) — already exists (§6.2).
- **Data lookup:** DB exists-check (`Users` table) — needs a **generic "record exists" condition/action**
  reading any entity by a templated key, not just the hardcoded ones current actions expose.
- **External call:** live Twitch user lookup with **try/catch-as-boolean** — needs `http_request`-style
  action (or a dedicated `twitch_user_lookup` action) whose success/failure sets a variable/branch,
  not throws.
- **Action:** `random_response` (exists) but needs **placeholder substitution beyond built-in template
  vars** (`{target}` computed from argument text, not a fixed context field) — i.e. `set_variable`
  from a rendered expression, then use in the template.
- **Action:** TTS dispatch (`send_message`+TTS is presumably a widget event today) — confirm a
  generic `speak`/`tts` action exists distinct from `send_message`.

### BSOD reward (#3) — the single richest behaviour in the corpus
- **Data lookup:** read an arbitrary widget's settings JSON, walk into a nested object, filter by
  a boolean flag → needs a **generic "read JSON field / JSON-path" primitive** usable inside a
  pipeline (`http_request`'s `ResultVariable` gives raw JSON in a variable, but there's no spec'd
  **JSON path extraction action/template function** to pull `settings.osConfig.win95.timings.glitch`
  back out).
- **Control flow:** pick random key from a filtered list → **weighted/filtered random over a list
  variable**, not just a static string pool (`random_response` only picks from a literal list).
- **Action:** string templating with **conditional rewrite rules based on computed length** — this is
  genuine string manipulation (regex replace, numeric-threshold branching) that today only exists as
  hand C#. Needs **template string functions**: length(), regex-replace, numeric threshold branch —
  or an escape hatch (`run_code`) that's explicitly allowed for exactly this class of logic.
- **Action:** TTS synth with **computed duration returned into a variable**, then arithmetic sum of
  several JSON-sourced timing numbers to get a delay — needs actions whose `Output`/`ResultVariable`
  feeds into a `wait` block's duration (**templated wait duration**, not just literal seconds).
- **External orchestration:** pause Spotify → wait (computed) → resume Spotify — this is 3 actions
  in sequence, already expressible with `wait` + provider actions, **if** Spotify pause/resume exist
  as generic actions (today only `song_*` exist per §6.1 — pause/resume of the underlying player is
  not itself listed).
- **Refund-on-failure:** every branch needs "if this step fails, run a refund action and stop" — a
  **per-block error handler** (try/catch equivalent), not just linear steps.

### Raid (#4) — the most timing-sensitive behaviour
- **Wall-clock alignment:** the old code stores `DateTime raidApiCompletedAt` and computes
  `remaining = (apiCompletedAt + 90s) - now` before its final wait — this is **not** "wait N seconds";
  it's "wait until absolute time T, where T was computed from an earlier action's completion time."
  Needs a **`wait_until (timestamp expression)` primitive**, or a documented pattern of
  `set_variable` capturing `{{now}}` + arithmetic in a later `wait` expression.
- **Multi-stage countdown loop with skip-ahead:** `RunCountdown` iterates a fixed marker array,
  skips markers past the current remaining time, and only announces at ≤15s — this is a
  **`for-each` over a literal list with per-iteration conditional action + computed wait
  between iterations**. The tree spec's `loop`/`foreach` (D3) covers the shape; the missing
  piece is a loop whose body computes **per-iteration wait duration from loop state**
  (`{{loop.item}} - previousItem`), i.e. arithmetic in template expressions.
- **Parallel/non-blocking action:** `_ = SwitchToEndingScene(ctx)` — fire-and-forget so a slow OBS
  connect never blocks the chat countdown. The tree model is depth-first sequential; needs an
  explicit **"detached step" / async-fire action modifier** (distinct from `run_pipeline detached`,
  which is for whole sub-pipelines, not a single inline action) or acceptance that OBS scene-switch
  becomes its own detached sub-pipeline call.
- **Error-shape matching:** catches "already raiding" by substring-matching the exception message —
  a **known bug class**: the new system must give provider actions **typed failure reasons**
  (`ActionResult.FailureCode`), never force a pipeline author to string-match error text.
- **Multi-provider orchestration in one flow:** Twitch (raid), OBS (scene + stop stream), Spotify
  (pause) — all three must exist as generic actions with **typed success/failure**, callable in
  sequence with conditions on each other's outcome.

### Lucky Feather trio (#5, #6, #7) — the clearest case for "trigger kinds the new system doesn't have yet"
- **Trigger kind: reward-configuration-change.** `LuckyFeatherChange.cs` responds to `OnEnabled`,
  `OnDisabled`, `OnPauseStatusChanged`, `OnResumeStatusChanged` — these are **not** redemption
  events, they're **"this reward's admin config changed" webhooks**. The new trigger catalogue
  needs a **reward-lifecycle trigger** (paused/resumed/enabled/disabled) distinct from
  "redeemed", firing its own pipeline with the reward id + new state as trigger variables.
- **Trigger kind: stream online/offline** (already presumably exists as an EventSub trigger) driving
  a **stateful multi-phase timer** (hold → hide → cooldown → reappear) that:
  - only arms on the *first* qualifying event after a reset (**"latch" semantics** — a condition like
    `if not already running, start` — expressible today via a **persistent per-broadcaster flag
    variable** checked before starting a `wait`, but the pattern isn't documented as a first-class
    primitive: **"debounce/latch — only the first trigger in a window starts an action" needs a
    named primitive** (e.g. a `set_counter`/flag-guarded sub-pipeline call), not bespoke C# state.
  - This is exactly what §10's `ScheduledPipelineTask` (deferred one-shot with `DedupeKey`) already
    covers **for a single-hop delay**, but the feather cycle is **two chained delays with different
    side effects at each hop** (hide at hold-end, reappear at cooldown-end) — needs either two
    chained `schedule_pipeline` calls (hide-pipeline schedules the reappear-pipeline) or a
    `loop`+`wait` block inside one long-lived pipeline run that IS the wait-for/resume-later model
    the owner already flagged as needed.
- **Action: live-mutate a Twitch reward's price/title/prompt.** Not in §6.1's action table at all —
  needs a generic **`update_reward` action** (title/cost/prompt/paused, templated) — currently only
  exists as raw `TwitchApiService.UpdateCustomReward` calls inside hand C#.
- **Randomized template with 2+ distinct named placeholders** (`{name}`, `{name2}`) — confirms
  `random_response`/template rendering needs **multiple independent placeholder names per call**,
  not just the fixed context vars, i.e. arbitrary `set_variable` results substitutable into a chosen
  random string.

### Voice Swap (#8) — ephemeral timed reciprocal state
- Two users' data mutated together, auto-reverted after a fixed delay **unless super­seded** —
  this maps directly onto §10's `ScheduledPipelineTask` with `DedupeKey` (exactly the design note
  in the aitm rule already says "the missing tooling behind timed follow-ups (a Voice-Swap auto-revert...)").
  **Already-solved by spec, not implemented in old bot** — flag as: confirm `schedule_pipeline` action
  is wired to a reward's `Callback`/pipeline flow, and that "supersede a pending scheduled task by
  dedupe key" is exercised by an actual authored pipeline, not just the entity design.

### Sus / Ratio / SongHistory (#9, #14) — scored pools-of-pools
- **Arithmetic on multiple DB aggregates + a random jitter, clamped, then compared against a second
  random roll to pick a response TIER, then a random line within that tier.** This is **two levels
  of "generic weighted/random pick"** stacked: (a) compute a numeric score from several `adjust_counter`/
  DB-lookup-style values via **template arithmetic**, (b) bucket that score into ranges — needs
  **numeric range/bucket conditions** (`gt`/`lt`/`gte`/`lte` chains already exist per §6.2, so this
  is expressible via nested `if`/`switch` on a computed variable), (c) pick random text within the
  matched bucket (`random_response`, exists). **Gap:** template arithmetic (`+`, `min`, `clamp`)
  across multiple resolved variables — today's template resolver is presumably lookup-only.

### Todo / Voice / SongRequest (#11, #12, #13) — subcommand routing + CRUD
- **Subcommand dispatch** (`!todo add|list|done|remove`) — one trigger, first-argument-driven
  `switch` (exists, D2) on `{{args.1}}`.
- **Full CRUD over a generic per-user record store** — the closest existing primitive is
  `NamedCounters`/`ViewerDatum` (G.4/G.14 per commands-pipelines.md) which are single
  scalar values; the old bot needs **per-user LISTS of structured records** (todo items with
  position/id, TTS voice history, song-request history) — this is a genuine gap: **no generic
  "per-user/per-channel list-of-records" data primitive** exists yet (add/list/update-by-index/
  remove-by-index), only scalar counters and single JSON blobs (`Storage`).
- **Fuzzy/partial string matching against a filtered catalogue** (Voice.cs) — needs a
  **`matches`/`contains`-driven lookup action** over a *list* variable (not just a single
  string compare), i.e. "find first item in list where field contains X".

### The ~20 "TTS bit" commands (#16) — the strongest argument FOR the generic system
Auction/TelSell/Scam/Karen/Detective/Narrator/Dramatic/StoneyAi/Translate/Confess/Trial/Rigged/
Banger-text/Weather/Whisper/Slow/Yell all reduce to:
1. Generate 1-4 random numbers in author-chosen ranges → `set_variable` with a `random.number:min:max`
   template function (already exists per CLAUDE.md's template-variable list).
2. Optionally look up a target user (DB or live Twitch) → same primitive as Fight/Hug.
3. Pick one random line from an author-authored pool, substitute variables → `random_response`
   (exists).
4. Publish a `channel.chat.message.tts` widget event → today's `send_message`+TTS action, or a
   dedicated `speak` action — **confirm one canonical action does this**, because the old bot
   hand-rolls the `IWidgetEventService.PublishEventAsync("channel.chat.message.tts", ...)` call
   in **every single file** — this is the textbook "generic primitive vs. bespoke feature" case:
   one `speak_as_bit`/`tts_flavor_text` action, reused with different data (numeric ranges +
   template pool), should replace all ~20 files.

### Mock (#17) — per-character text transform
- Needs a **template string function for character-level transform** (alternating case) — small,
  but confirms template functions must go beyond substitution into **string-mutation helpers**
  (`upper`, `lower`, `alternate-case`, `reverse`, `truncate`).

### Lurk/Unlurk (#18) — single-row set membership
- `Storage` (id-set JSON blob keyed by broadcaster) — this is the **"per-channel set/list" gap**
  again, same root cause as Todo.

### `!commands` / `!help` (#25, #26) — introspection over the live registry
- These need the pipeline system itself to expose a **read-only "list triggers I can currently fire,
  filtered by caller's role" data source** usable inside a pipeline (a virtual variable/lookup, not
  a DB table) — a generic **"introspect the command catalogue"** action/variable, not a bespoke command.

---

## 3. Gap list — closed vs open (2026-09-30)

Checked against the code on 2026-09-30. Numbers refer to the original 22-item gap list (the original text was
removed; `spec/pipeline-tree-and-editor.md` §3 maps each number to its primitive).

**Closed (built):**
- #1 boolean condition tree — `PipelineStepCondition` is a self-referencing tree.
- #2 wait-for-event / resume-later — `wait_for_event` + persisted `PipelineRunState`.
- #3 `for-each` over a list variable — `loop` mode `foreach` (comma-separated list; JSON arrays are open, see #5).
- #10 reward-lifecycle trigger — EventSub `channel.channel_points_custom_reward.add/update/remove`.
- #11 debounce/latch — closed by composition (`adjust_counter` + `if`), no new block.
- #13 per-block error handling — `try` block.
- #14 detached single action — `detached_step` block.
- #16 templated wait duration — `wait` resolves a template string.
- #17 several triggers per pipeline — `PipelineTrigger`.
- #18 several named placeholders — `set_variable` values feed any template.
- #21 deferred one-shot pipeline — `schedule_pipeline`.
- #22 tree shape — `if`/`switch`/`loop`/`random_branch`/`run_pipeline`.

**Partly closed:**
- #4 random pick — `pick_from_list` and `random.pick.*` ship; a weighted/filtered pick over a runtime list
  variable does not.
- #15 string functions — `{transform.upper|lower|title|spaced|alternating|reverse|trim|truncate.N:text}` ship;
  `length` and `regex_replace` do not.

**Open (the real remaining gaps):**
- #5 JSON-path extraction from a variable (no `json.*` template function; `foreach` cannot walk a JSON array).
- #6 template arithmetic (no `expr` function: `+ - * / min max clamp`).
- #7 `wait_until <absolute timestamp>` (only the raid-specific `wait_until_raid_fires` exists).
- #8 per-user / per-channel list-of-records primitive (`record_add` / `record_list` / `record_update` /
  `record_remove`; no `ViewerRecordList`).
- #9 generic `update_reward` action (`ITwitchChannelPointsApi.UpdateCustomReward` exists, but no pipeline action
  calls it).
- #12 typed action failure reasons (`ActionResult` has no `FailureCode`; authors can only read `ErrorMessage`).
- #19 fuzzy/contains lookup over a list variable (`list_find`).
- #20 read-only command-catalogue introspection (`commands.list` / `commands.describe`).

---

## 4. Cannot-be-generic-as-currently-scoped — and the primitive that fixes each

1. **BSOD's SSML template rewrite by regex on speech-rate strings** (`Bsod.cs:437-488`) is
   OS-template-specific string surgery that doesn't reduce to a single reusable action as written.
   **Fix:** don't generalize the regex — generalize the *shape*: a `speak (SSML template, voice,
   rate-adjust-by-length rule)` action where "rate-adjust-by-length" is a declared numeric-threshold
   table (length→rate/break-scale pairs) the author configures per pipeline, not hand C#. This turns
   a one-off script into a reusable "TTS with length-adaptive pacing" action any streamer could use
   for any long-form TTS bit, satisfying the generic-primitives rule instead of special-casing BSOD.
2. **Raid's Twitch-server-timer alignment (90s fixed, non-configurable, no early-commit API)**
   (`Raid.cs:41-56`) is inherently bound to a specific external API's fixed behavior — no generic
   primitive changes that Twitch fact. **Fix:** the primitive to add is generic (`wait_until` +
   typed action outcomes, gap #7/#12); the 90-second constant itself is legitimately pipeline
   **configuration data** (an author-set variable), not a platform capability gap.
3. **Lucky Feather's two-hop chained timer (hold→hide, then cooldown→reappear) with different
   Twitch-reward + overlay side effects at each hop** cannot be one `schedule_pipeline` call as
   spec'd today (§10 is single-hop). **Fix:** either (a) allow a scheduled pipeline's own body to
   itself call `schedule_pipeline` for the next hop (chaining — already technically possible with
   §10 as designed, just needs confirming in tests/docs), or (b) implement the owner's wait-for-
   event/resume-later persisted-run model (gap #2) so one pipeline run holds both waits — the latter
   is the more general fix and is already on the owner's roadmap.
4. **VoiceSwap's `ConcurrentDictionary`-backed in-process ephemeral state, lost on process restart**
   (`VoiceSwap.cs:29,136-140`) is itself a **bug class**, not a feature to preserve. **Fix:** replace
   with §10's durable `ScheduledPipelineTask` (survives restart) — this is a straight bug fix, listed
   here because "keep exact old behavior" would be wrong; the generic primitive (durable scheduling)
   is strictly better and already spec'd.
5. **`!setpronoun`'s raw parameterized SQL bypassing EF** (`SetPronoun.cs:41,67`) is an
   implementation shortcut, not a behavior requirement — nothing about pronoun-setting needs raw SQL;
   it needs a **generic "update one field of the current user's profile row, validated against an
   allow-list table" action**, which is just a `set_viewer_data`-shaped write (already spec'd as
   `set_viewer_data`/`adjust_viewer_data`, G.14) plus a **validate-against-lookup-table condition**
   (gap-adjacent to #19's fuzzy lookup, but exact-match against an allowed-values table).

---

## 5. Old-bot bugs that are now new-system requirements

- **Raid: string-matched exception text for "already raiding"** (`Raid.cs:201`) → gap #12 (typed
  failure reasons) is a direct fix, not a nice-to-have.
- **VoiceSwap: in-memory `ConcurrentDictionary` state lost on restart** (`VoiceSwap.cs:29`) → gap #21/
  can't-be-generic #4 (durable scheduling, already spec'd via §10) fixes this by construction.
- **Fight.cs's `Init()`-time secondary `RegisterCommand` call wrapped in a bare `catch {}`**
  (`Fight.cs:212-247`) — a failed alias registration is silently swallowed; confirms the new system's
  "N triggers per pipeline" (owner decision) must be a first-class multi-trigger list, not a
  runtime side-registration an author can get wrong per-command.
- **BSOD's `TtsService`/`SpotifyApiService` resolved via `(Type)ctx.ServiceProvider.GetService(typeof(X))`
  with no null-check before use** (`Bsod.cs:390-393`) — a missing/disabled Spotify integration would
  NRE mid-reward after the user already paid points and got a refund-less partial execution. Confirms
  gap #13 (per-block error handling / refund-on-failure) must wrap the **entire** action sequence,
  not just the try/catch the original author remembered to add around the outer body.

---
