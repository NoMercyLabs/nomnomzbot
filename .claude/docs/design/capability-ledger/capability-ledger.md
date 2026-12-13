# Capability ledger

One capability catalogue (design option C): an action, an SDK member and a REST route are bindings of one capability. The 996-route ledger is `R2-rest-ledger.md` (read by the check scripts). This file holds the decisions, the vendor gaps, the join tables and the per-domain drafts. Checks: `node check-coverage.mjs`, `node check-join.mjs`, `node check-actions.mjs` (run from this folder).

## R9 slice list
Decisions taken 2026-11-28 on defaults (Stoney's rule: a decision with a recommendation is mine to take and report). Each is reversible until its slice starts. Owner words behind them are in `../owner-words.md`. The vendor gap lists are in section "R3 vendor gaps", the route ledger in `R2-rest-ledger.md`, the per-domain drafts in the domain drafts below. No S-CAP slice is built yet (`git log --grep=S-CAP` finds none).

### Decisions
| # | decision | taken as | reason |
|---|---|---|---|
| D1 | pilot rows | `reward` and `obs.switch_scene` | both traced end to end |
| D2 | tree | about 25 domains: chat, command, timer, reward, quote, picklist, giveaway, economy, music, obs, stream, tts, sound, widget, overlay, pipeline, script, webhook, discord, platform_connection, moderation, community, viewer, billing, admin | 137 controller domains is too many to read; flow-control steps (`wait`, `break`, `set_variable`, `run_pipeline`) stay pipeline-only |
| D3 | design | option C: one capability catalogue; an action, an SDK member and a REST route are bindings of the same capability | routes outnumber actions 10 to 1 (93 of 113 REST domains have no action); the editor offers choices only through generated typings, so the catalogue carries typed literal unions for option lists |
| D4 | currency | one `economy.currency.adjust`: signed amount, optional `viewer` (default the triggering viewer), always records the actor; `grant_currency` and `deduct_currency` become presets | the actions cannot reach a viewer from a script today |
| D5 | X Live | a platform row, `not possible: vendor does not offer it` | section "R3 vendor gaps" |
| D6 | outside callers | no alias (his 2026-10-28 rule). Count API tokens, webhooks and Stream Deck profiles first; migrate saved scripts and pipelines with a dry run (N of M) | |
| D7 | timer firing | is an event (`timer.fired`) | every other schedule-like trigger is one |
| D8 | Discord gateway | separate hosted service in the same process first, split later if load needs | smallest step |
| D9 | permissions | one permission key per capability, no extra approval step; danger shows as a tier on the key (his 2026-10-13 rule) | |
| D10 | script reach | scripts, pipelines and overlays run as the streamer and check no per-action key (his 2026-11-29 decision); the control is who may edit (Editor, lowerable to Moderator, or one named user: `spec/identity-access.md` (roles-permissions)). S-CAP-SEC-1/2 are dropped | |

### Settled facts that shape the slices (read from source 2026-11-28)
- Reach: every registered pipeline action is reachable from scripts as `actions.invoke:<type>` (126 grants, no allowlist, `ScriptCapabilityBroker.ActionGate`) and runs through `OwnerActionService` under `pipelines:write`. A capability with an action has script `S` and overlay `S`; the gap is capabilities with no action (reads, setup, management). 27 more fixed script grants (`vars.read`, `chat.send`, `music.queue`, `economy.read`, `http.fetch`, and so on) are separate keys from the REST keys (section "R6 join fixed script grants").
- Actions that read caller-supplied `user.*` variables as authority (`song_request`, `play_tts` read `user.role`, `user.bits`): the owner should build `user.*` from the acting identity and ignore caller values.
- Pickers: 53 pipeline field kinds, about 40 fed by 49 option providers. One door reaches them: REST `GET pipelines/options/{kind}`, called only by the dashboard. Scripts, overlays and the Stream Deck get no scene or voice lists. Kinds without a provider (`Text` 60 uses, `Number`, `Boolean`, `Enum`, `KeyValueMap`, `ResourceId`) are free text or a missing picker; 60 `Text` fields still need a sort into on purpose and missing picker.
- Script editor: Monaco behind `useEditorBridge` (server page `/editor/index.html`); all completion comes from the generated typings (`GET sdk/types.d.ts`), so autocomplete is exactly as complete as `SdkRuntimeSurface` and `ActionParamsTypeWriter`.
- Stream Deck: a key names a pipeline action, accepted by prefix allowlist `music_` and `obs_` only (`StreamDeckActions.cs:28`): 43 of the registered actions. The prefix list, not the 2026-10-13 rule "every action reachable from any place", decides reach today. Other families (`song_*`, `vts_`, `tts_`, ...) are a code change.
- Four entries for one idea: chat send has four implementations (REST, pipeline, script, overlay) that differ in result shape and limits; a capability needs one owner method, one input record, one key, one limiter. `music.skip` and `obs.switch_scene` already have one owner; their problems are at the edges. TTS has no `tts.speak` REST door.
- REST keys: 996 routes: 72 anonymous, 719 with an IAM key, 139 platform-policy admin routes, 66 authorize-only with no key. Of the 66, 9 in-body `AuthorizeActionAsync` calls in 6 controllers use real keys; `GET users/{userId}` and the channel-scoped routes without `[RequireAction]` (membership filter not read) stay open.
- Names diverge: 28 of 126 actions, 74 of 257 events and 8 of 42 built-in commands sit in a namespace with no REST domain of the same name (Economy, Identity, Platform flow control, Tts, Sound, Stage, CustomCode; `economy.*`, `identity.*`, `customcode.*`, `automation.*`, `customevents.*`; `!permit`, `!unpermit`, `!whitelist`, `!unwhitelist`, `!gdpr`, `!mydata`, `!forgetme`, `!voice`). The domain tree is the streamer's product area, not the controller.
- Surfaces beyond the 21 of the research plan: custom data sources (`CustomEvents/*`), direct OBS connection and bridge host, voice trigger report and listener page, public read-aloud API, public stream playlist, other anonymous controllers (`Pronouns`, `WidgetGallery`, `SoundClips`, `Assets`, `Invites`, `LiveOps`, `OverlayImages`), overlay delivery endpoints incl. `POST overlay/ticket`, federation and marketplace management, Stripe billing webhook (plumbing), OAuth relay and host entries (plumbing). No plugin loader exists. Hub methods and pushed messages were not counted.

### Slices, in order
1. **S-CAP-1: catalogue model plus the `timer` spike.** Declare the 6 timer capabilities once; generate the pipeline actions, script members and typings; show the parity test pass; stop and report.
2. **S-CAP-2: parity test in report mode.** One script, run in CI: for every capability the 8 surface cells are `same`, `not possible` with one of the 4 reasons, or `withheld` with a written reason; fail on `missing` or `?`. Report mode first (counts), fail mode per domain as each finishes.
3. **S-CAP-3: generator** for pipeline actions and script members from the catalogue.
4. **S-CAP-4: typed option unions** in the generated typings, plus the options route reachable from scripts and overlays.
5. **S-CAP-5..n: one slice per domain** in gap order: economy, obs, billing, music, discord, tts. The `tts` slice adds the missing `tts.speak` REST door.
6. **S-CAP-MIG: name migration** with a dry-run count; first step counts outside callers from the token, webhook and Stream Deck profile tables (not done). Includes renaming the 27 fixed grants onto capability keys, a join table `capability id -> REST key -> grant` with a failing check for two keys on one capability, a reason or key for each of the 66 no-key routes, and a privacy flag on secret-returning capabilities (for example `giveaway.winner.reveal_code`: strictest key, never delivered to overlay or broadcast events).
7. **S-CAP-EV: missing events** (`timer.fired`, quote edited and deleted, giveaway closed, 17 Helix and 5 EventSub gaps, 4 VTS events).
8. **S-CAP-VENDOR: one slice per vendor** (section "R3 vendor gaps"), each reading the vendor page for permission bits and quota: YouTube, Discord (237 REST gaps, 76 gateway events), Spotify, Kick, VTS.

Open: whether the 22 `low` and 131 `tos` script grant floors stay as extracted or fold into key tiers (needs the owner; it changes who may run scripts that call an action).

## R3 vendor gaps
Distilled 2026-12-13 from the 2026-11-28 vendor surveys. Rule for every row: implement, never remove; restricted or beta surfaces ship with graceful degradation. A "not possible" row needs a vendor-page reason. Re-run the probe (`git grep` of the name in `server/src`) at the start of each vendor slice, because the lists below are from 2026-11-28. One drift is known: `liveChat/moderators` and `membershipsLevels` now appear in `server/src` (YouTube moderator roster work), so those two YouTube rows are partly built.

### Twitch
- Helix: 217 `*Async` facade methods (`Application/Contracts/Twitch`). Route-string greps give false gaps because routes sit behind the facade.
- 17 endpoints have no facade method: Get Extension Analytics, Get Game Analytics, Get Extension Transactions, Get/Update Drops Entitlements, Get/Update Extension Bits Product(s), Send Extension Chat Message, Get/Set Extension Configuration Segment, Get/Create Extension Secret, Get Extension Live Channels, Send Extension PubSub Message, Get Released Extensions, Set Extension Required Configuration, Get Authorization By User. The extension-owner group needs an extension JWT or app token: build with graceful degradation.
- EventSub: 83 vendor entries, 75 subscribed. Not subscribed: `conduit.shard.disabled`, `drop.entitlement.grant`, `extension.bits_transaction.create`, `user.authorization.grant`, `user.authorization.revoke`. `channel.raid.outgoing` is ours, keep it.

### Kick
- All 10 webhook events are covered by name. `IKickApiClient` has 10 methods (chat, moderation, subscriptions, channel get and update).
- Gaps: 7 channel-reward endpoints (a Kick platform cell on the `reward.*` rows, not a second domain), users 2, categories 3 (v2), livestreams 4 (v2 and stats), KICKs leaderboard 1, ads 3, drops 2 (restricted access). Deprecated v1 endpoints and token introspect stay out unless v2 fails to replace them. Organizations offer no API (not possible). Kick scopes the user grants feed the capability `needs` field.

### YouTube
- Live Streaming API: 21 methods, 7 built (broadcasts list and title update, chat list, insert, delete, bans insert and delete). Gaps: `liveBroadcasts` insert, delete, bind, transition, cuepoint; `liveChatMessages.streamList` (poll stays as fallback); `liveChatModerators` list, insert, delete; `liveStreams` list, insert, update, delete; `superChatEvents.list`. `liveBroadcasts.update` sets title only; description, schedule and privacy are argument gaps.
- Data API v3: 47 methods, 16 built (playlists, playlistItems, subscriptions, videos list, rate, getRating, insert, channels.list, search.list). 31 gaps; highest value: `comments`, `commentThreads`, `members.list`, `membershipsLevels.list`, `videos.update`, `thumbnails.set`, `captions.*`. Playlist and subscription methods live in the music provider; the catalogue moves them to a platform owner.
- Quota (vendor page of 2026-11-12): 10,000 units a day per project, reset at midnight Pacific. Reads cost 1, `liveChatMessages.list` and `streamList` 5, chat writes 20, most other writes 50, ban and moderator insert or delete 200, `captions.insert` 400, `captions.update` 450. `search.list` and `videos.insert` are separate buckets of 100 calls a day. Quota is shared by every channel, so the catalogue needs a `quotaCost` field and a per-channel budget (`IYouTubeQuotaBudget` exists).

### Discord
- Hand-written REST, no client library. 13 of 250 OpenAPI operations are called (messages, DM open, channel permissions, member roles, guild, roles, member search, channels, invite create, `users/@me`, connections). 237 are gaps: application commands (14), emojis, entitlements, SKUs, subscriptions, channel edit and pins and threads and reactions and typing, message get, edit, delete, guild bans, kicks, member edit, role create, edit, delete, scheduled events, auto moderation, stickers, templates, audit logs, onboarding, webhooks, polls, stage instances, soundboard, lobbies, voice.
- No gateway connection: 0 of 76 vendor domain events reach the event system. Privileged intents (message content, members, presence) need Discord approval above 100 servers: graceful degradation. Decision D8 in section "R9 slice list": separate hosted service in the same process first.
- The OpenAPI document has no permission bit per operation. The bit is read from each endpoint page in the slice that adds the operation and recorded in a `vendorPermission` field, so the dashboard can say "the bot lacks X in this server". Regenerate the operation list from `discord/discord-api-spec` `specs/openapi.json`.

### Spotify
- Restricted for new apps by the vendor (2024-11-27): related artists, recommendations, audio features, audio analysis, featured playlists, category playlists, 30-second previews, editorial playlists. They stay as rows, withheld with graceful degradation.
- Gaps to add: `me/player/recently-played`, `me/top`, `me/albums`, `me/shows`, `me/episodes`, `me/audiobooks`, and the categories list. The other reference areas were not probed one by one. Regenerate the operation list from the official Spotify OpenAPI document.

### OBS and VTube Studio
- OBS WebSocket 5 (149 requests, 60 events): 63 requests and 24 events have a literal name in source. The other 86 requests are reachable raw through `ObsRequest` and `obs_request` but have no typed wrapper, picker or action. All 60 events are delivered as pipeline trigger `obs.<EventType>` (`ObsEventTriggerSource.cs:55`); the gap is typed fields per event and the script, overlay and webhook cells.
- VTube Studio: every documented request is reachable (`VtsRequestTypeOptionProvider`, raw `vts_request`). Events: 11 of 16 subscribed (`DirectVtsTransport.cs` event bit mask). Gaps: `ExpressionToggledEvent`, `Live2DCubismEditorConnectedEvent`, `ArtMeshTrackingEvent`, `ArtMeshOutlineEvent`; `TestEvent` is vendor plumbing.

### X
- No live video broadcast, broadcast chat or Periscope API exists in the X API v2 index or the Enterprise index (checked 2026-11-28, page titles and URLs). Decision D5: the "X Live" platform row stays `not possible: vendor does not offer it`; reopen if X ships one.
- Spaces (7 read-only methods), filtered stream, posts, DMs are possible additions; the only X code is sign-in (`TwitterLoginProvider.cs`). Scopes, tiers and rate limits were not read.

## R6 join actions
Counted by `check-actions.mjs` from `ActionType => "..."` in `server/src/NomNomzBot.Infrastructure`; the script fails when this table drifts. Scripts, pipelines and overlays run as the streamer and check no per-action key (owner decision 2026-11-29, section "R9 slice list"). The key column is only the REST twin, used by the name migration. `?` means the key was not read.

<!-- areas:start -->
| area (folder) | actions | REST key family for the same capability |
|---|---|---|
| Billing | 1 | `billing:*` (tier gate; the action only reads a tier) |
| Chat | 5 | `chat:send`, `chat:announce`? |
| Commands | 3 | `commands:*`, `pipelines:write` (schedule) |
| CustomCode | 1 | `scripts:*`? |
| Discord | 2 | `discord:*` |
| Economy | 5 | `economy:account:adjust`, `economy:transfer:write`, `economy:account:read` |
| Games | 2 | `games:session:*` |
| Giveaways | 3 | `giveaway:*` |
| Identity | 5 | `permit`, `whitelist`, `pronoun` keys |
| MediaShare | 2 | `mediashare:*` |
| Moderation | 3 | `moderation:ban`, `moderation:timeout`, `moderation:delete` |
| Music | 38 | `music:*` (queue, request, control, playlists) |
| Obs | 21 | `obs:*` |
| PickLists | 1 | `picklist:*` |
| Platform (core flow) | 8 | none (flow control) |
| Quotes | 1 | `quote:*` |
| Rewards | 2 | `reward:manage` |
| Sound | 2 | `sounds:*` |
| Stage | 1 | `stage:*`? |
| Stream | 4 | `live-ops:*` (raid, shoutout, stream info) |
| Tts | 6 | `tts:*` |
| ViewerData | 3 | `viewerdata:*` |
| Vts | 6 | `vts:*`? |
| Webhooks | 1 | `webhooks:outbound:*` |
| Widgets | 1 | `widget:write` |
<!-- areas:end -->

Total: 127.

## R6 join fixed script grants
Built 2026-11-28. Script side: `ScriptCapabilityBroker.cs:40-80` (read). REST side: keys from `R2-rest-ledger.md` (Grep this turn). Join is by hand, by what the grant does. `none` means I found no REST route for it. `?` means I could not decide without reading the owner service. Keys in the REST column are checked by `check-join.mjs` (they must exist in the ledger).

Tier column: the grant's tier in the broker (`low` or `tos`). SideEffect: the broker's flag.

| script grant | tier | side effect | REST route (id) | REST key | same key? | note |
|---|---|---|---|---|---|---|
| `chat.send` | tos | yes | `chat.send_message` | `chat:send` | D: two vocabularies | R5 chat trace: 4 implementations |
| `chat.reply` | tos | yes | `chat.send_message` (reply field?) | `chat:send` | ? | reply may be a field of the same route |
| `music.queue` | tos | yes | `music.add_to_queue` | `music:request:submit` | D | a request add, as the music draft says |
| `music.nowPlaying` | low | no | `music.get_now_playing` | `music:queue:read` | D | |
| `economy.read` | low | no | `currency.get_account` | `economy:account:read` | D | which of 3 account reads the grant uses: not read |
| `reward.get` | low | no | `rewards.get_reward` | `reward:read` | D | |
| `reward.update` | tos | yes | `rewards.patch_reward` | `reward:manage` | D | |
| `tts.speak` | low | yes | none | none | n/a | no plain speak route; only `tts_config.test_voice` (`tts:voice:test`) |
| `tts.speakSequence` | low | yes | none | none | n/a | same |
| `tts.voice.get` | low | no | `tts_config.get_user_voice` | `tts:voice:read` | D | |
| `tts.voice.set` | low | yes | `tts_config.set_user_voice` | `tts:uservoice:write` | D | |
| `tts.voice.list` | low | no | `tts_config.get_voices` | `tts:voice:read` | ? | |
| `widget.emit` | low | yes | `widget_test_event.fire` | `widget:write` | ? | test event is not the same as emit |
| `stats.viewer` | low | no | `viewer_profile.get_profile` | `chat:viewer:read` | ? | profile source "same as `{viewer.*}` stats" per broker comment |
| `stats.stream` | low | no | `dashboard.get_stream_stats` | `dashboard:read` | ? | the overlay copy is anonymous |
| `user.get` | low | no | `users.get_user` | none (no key) | D | open no-key route (section "R9 slice list") |
| `user.lookup` | low | no | none | none | n/a | Helix Get Users by login with the app token; no REST route |
| `template.render` | low | no | `templates.get_helpers` | `commands:read` | ? | helpers list is not the render |
| `schedule.pipeline` | low | yes | `pipelines.test_run_pipeline` | `pipelines:write` | ? | different thing: delayed run; no REST route for a delayed run found |
| `vars.read`, `vars.write`, `args.get` | low | read, write, read | none | none | n/a | script-local; no REST |
| `storage.get` | low | read | `overlay.get_script_storage_value` | anonymous | D | overlay-token read only |
| `storage.set` | low | write | none | none | n/a | no REST route |
| `storage.delete` | low | write | none | none | n/a | no REST route |
| `storage.list` | low | read | none | none | n/a | no REST route |
| `http.fetch` | tos | yes | none | none | n/a | outbound call; the `egress_allowlist` keys (`egress:allowlist:*`) govern it |

Count: 27 grants = 18 rows of one grant + vars/args 3 + storage 4 + 2 (the 3 `tts.voice.*` are counted in the 18). Check: 1 chat.send, 2 chat.reply, 3 music.queue, 4 music.nowPlaying, 5 economy.read, 6 reward.get, 7 reward.update, 8 tts.speak, 9 tts.speakSequence, 10-12 tts.voice x3, 13 widget.emit, 14 stats.viewer, 15 stats.stream, 16 user.get, 17 user.lookup, 18 template.render, 19 schedule.pipeline, 20-22 vars/args, 23-26 storage, 27 http.fetch = 27. ✓.

### Result
- **Same key on both sides: 0 of 27.** The two vocabularies never meet (REST `domain:noun:verb`, script `noun.verb`). This confirms R6's earlier "1 of 27 after normalizing" in a stricter form: even where I judged the route to be the same capability, the strings differ.
- **No REST counterpart for 10 grants:** `tts.speak`, `tts.speakSequence`, `user.lookup`, `vars.*`, `args.get`, `storage.set|delete|list`, `http.fetch`. For `tts.speak`, `user.lookup` and `storage.*` that is a gap in REST (a token or dashboard cannot do it). For `vars.*` and `args.get` it is correct (script-local).
- **Tier is a third vocabulary.** `low` and `tos` is a platform-safety tier, not a permission. The plan's permission model (R6) must say how it relates to the IAM key: open question at the end of section "R9 slice list".
- **Several grants guard a write under a read-style name** (`music.queue`, `economy.read` is honest). `widget.emit` has no true REST twin.

### Not done
Same join for the 126 `actions.invoke:<type>` grants against their REST keys (needs the capability ids from R7). Owner service reads for the rows marked `?`. The automation-scope column (token scopes) of the join.

## Domain drafts

One H3 per domain. Cell states: S same, D differs, M missing, ? not checked; `?` is never `same`.

### automation-content
REST route counts (ledger headings): `commands` 8, `builtins` 9, `pipelines` 11, `pipeline_executions` 2, `pipeline_options` 1, `event_responses` 8, `event_store` 6, `event_sub` 4, `code_scripts` 14, `chat_triggers` 4, `voice_triggers` 5, `custom_data_sources` 10, `bundles` 6, `templates` 1, `channel_action_run` 1, `channel_bot` 4, `channel_federation` 3 = 97 routes in 17 domains (sum checked: 8+9+11+2+1+8+6+4+14+4+5+10+6+1+1+4+3 = 97).

#### Fact fix: the full fixed script grant list (Grep of `new("x.y"`, 25 hits)
`vars.read`, `vars.write`, `args.get`, `user.get`, `user.lookup`, `chat.send`, `chat.reply`, `music.queue`, `music.nowPlaying`, `economy.read`, `http.fetch`, `storage.get`, `storage.set`, `storage.delete`, `storage.list`, `tts.speak`, `tts.speakSequence`, `widget.emit`, `reward.get`, `reward.update`, `stats.viewer`, `stats.stream`, `template.render`, `schedule.pipeline`, plus the generic `actions.invoke` family counted before (R1: 27 fixed grants; my Grep pattern shows 25, two more may use another form: `?`).
Corrections to earlier drafts: the identity draft said no user read exists in script. `user.get` and `user.lookup` exist (a viewer read, so `users.get_user` is partly reached). The reward draft's script cells (`reward.get`, `reward.update`) match this list. The overlay draft's script cell for storage is right: `storage.*` exists, so the overlay's `get_script_storage_value` reads what scripts write. `schedule.pipeline` is a grant that starts a pipeline: script to pipeline reach exists in that one direction.

#### Groups

| group | REST (routes) | Pipe | Script |
|---|---|---|---|
| commands: create, update, delete, get, list, presets, reset, blast radius | `commands` 8 | M | M |
| builtins (built-in commands and replies): list, get, enable, settings, reply set and reset, speak with TTS | `builtins` 9 | M | M |
| pipelines: CRUD, validate, test run, action catalogue, platform default | `pipelines` 11 | M (no action starts or edits a pipeline) | D `schedule.pipeline` (start later only) |
| pipeline runs: list, get, options | 3 | M | M |
| channel action run: run an action by name | `channel_action_run.run` 1 | n/a (this is the invoker) | D `actions.invoke` |
| event responses: list, get, upsert, reset, test, alert queue, overlay, catalog | `event_responses` 8 | M | M |
| event store: journal read, replay, rebuild, import, export | `event_store` 6 | M (operator-like) | M |
| EventSub subscriptions: list, create, delete, reconcile | `event_sub` 4 | M | M |
| code scripts: CRUD, versions, publish, test run, project | `code_scripts` 14 | M | M |
| chat triggers, voice triggers | 4 + 5 | M | M |
| custom data sources: CRUD, test, fetch test, search | 10 | M | D `http.fetch` (generic) |
| bundles (export, import, inspect, uninstall) | 6 | M | M |
| template helpers list | `templates.get_helpers` 1 | n/a | S `template.render` renders (list of helpers M) |
| channel bot: connect, disconnect, status, scopes | `channel_bot` 4 | M | M |
| channel federation | `channel_federation` 3 | M | M |

#### Findings
1. **The pipeline editor is itself a capability set with no pipeline or script entry.** Create, update, delete, validate, run and list of pipelines (11 routes) and of commands, event responses, chat triggers, voice triggers, timers (earlier draft) and code scripts have no action. A script cannot create a command, a pipeline cannot enable a built-in, and nothing can run another pipeline now (only `schedule.pipeline` later). This is the plan's "every surface exposes every feature" at its widest gap. High. Default is expose under the IAM key.
2. **`actions.invoke` is the only generic bridge** from script to the 126 actions, and the Stream Deck/automation `invoke` has the prefix allowlist. Script `actions.invoke` has no allowlist: read 2026-11-28 (section "R9 slice list" D10). The earlier "25 hits plus two" note on the grant list is resolved: 24 hits plus `tts.voice.get|set|list` (a pattern miss) = 27.
3. **Two test paths with different shapes**: `pipelines.test_run_pipeline`, `code_scripts.test_run`, `event_responses.test_event_response`, `custom_data_sources.test` and `test_fetch`, `widget_test_event.fire`: five "test run" routes, one idea (a dry run with sample data). One capability `*.test` with one result shape is the cleaner row. R7 question. Medium.
4. **Blast-radius reads recur** (`delete blast radius` in commands, bundles, code_scripts, custom_data_sources, pipelines): a get that previews a delete. A shared pattern: one capability family `*.delete.preview`. Rule of Three met. R7 item. Low.
5. **`event_store` import, replay, rebuild** are operator-grade. Candidate for the operator class from the platform draft; the keys of these 6 rows were not read (`?`).
6. **`event_sub.*` routes manage Twitch subscriptions** by hand: create, delete, reconcile. Per R3 the vendor surface (EventSub) is covered by the event ledger, not this one. Whether a user should create raw subscriptions: `?`, probably `not possible: wrong direction` for user surfaces, since the platform owns subscriptions. Needs a decision before closing.
7. **`code_scripts` has versions and publish** (14 routes), the richest lifecycle of any user object. The editor offers no dropdown values (R1b finding), so the argument and autocomplete directive hits this domain hardest. High for the arguments goal.

#### Not read
Owner services (`ICommandService`, pipeline engine, script service), the argument names of the actions in this group, events (command created, pipeline failed, script published, event response fired), the keys on each row (not extracted per row in this turn), chat built-ins that manage commands (`!addcom`?), Stream Deck reach for `channel_action_run`.

### automation-webhooks-integrations
Pipeline: Grep of `ActionType =>` for `webhook|http|api|integration|automation|spotify|youtube` found 1 action, `send_webhook` (`Webhooks/PipelineActions/SendWebhookAction.cs:35`). Script: no direct member; `send_webhook` is reachable through `actions.invoke:send_webhook` (section "R9 slice list" D10, read 2026-11-28). It sends to a configured endpoint, so a script holding that grant can trigger any of the channel's outbound endpoints.

#### Rule check (plan lines 196-203)
`withheld` is not allowed on a user surface. Below, token create and rotate, webhook secret rotation and the Spotify credential routes are credentials: they become `not possible`, reason 3 (would send a secret to untrusted code), for script and pipeline only. Every other "withheld" in this file is expose under the IAM key.

#### automation_data (19 routes): the token API, a second front door
Routes with IAM `(none)` because they use an automation token scope (see section "R9 slice list" D9, not re-read): send chat, list commands, event history, info, `invoke`, 3 music reads (devices, now playing, playlists), 6 OBS reads, list pipelines, refresh, plus 3 anonymous pairing routes (`redeem_pairing`, `init_device_pairing`, `poll_device_pairing`).
Findings:
1. **It is a hand-picked subset of the full API**: 1 chat write, 1 generic `invoke`, 9 reads, 2 list routes. The plan wants the full API reachable by tokens. Everything else (about 940 of 996 routes) is M here. The reach comes only through `invoke` (action keys on the Stream Deck allowlist `music_`, `obs_`), so a token cannot call `song_skip` or any non-allowlisted action. High.
2. **The OBS and music reads exist here and as REST**, so the same getter has two routes and two result shapes (not compared: `?`). Medium: one owner method, two adapters. Matches R5 `chat.send`.
3. **Permission model differs on purpose**: token scope, not IAM key. R6 join table must map each scope to the REST key (join table not yet built).

#### automation_pairing and automation_tokens (8 routes)
Pairing: mint code, approve device, approve page (anonymous). Tokens: create, list, revoke, rotate, event catalog (`automation:tokens:read|write`). Findings:
1. Token management is REST only; a pipeline or script minting tokens is a secret and privilege path. Proposed `withheld`, reason "creates a credential". Needs R6 sign-off.
2. `get_event_catalog` lists the events a token may subscribe to: a read that a pipeline or script editor could use for dropdowns. Autocomplete source. Not read.

#### webhooks (19 routes) and inbound_webhook (1)
Inbound (7 routes, `webhooks:inbound:*`): create, list, get, update, delete, rotate token, delete blast radius. `inbound_webhook.receive` is anonymous plumbing (a vendor or user posts a payload).
Outbound (12 routes, `webhooks:outbound:*`): create, list, get, update, delete, event catalogue, blast radius, delivery list, retry delivery, re-enable, rotate secret, test.
Findings:
1. **Pipeline has one outbound action, `send_webhook`. Read 2026-11-28 (`Infrastructure/Webhooks/PipelineActions/SendWebhookAction.cs:29-95`): it does not take a URL.** It takes an `endpoint` id of a configured outbound endpoint and calls `IOutboundWebhookDispatcher.EnqueueForEndpointAsync`. The endpoint renders its own body, signs it (Standard Webhooks) and uses the SSRF-hardened egress client (class comment, lines 22-27). So the earlier worry (raw URL bypasses log and allowlist) is closed: no bypass. It sends `ctx.Variables` and an `event_type` (default `pipeline.send_webhook`). Gap that remains: it can only send, never create or edit the endpoint (19 routes, 0 actions). R5 open point closed.
   Useful for the arguments goal: the action declares typed fields, `PipelineActionFieldKind.WebhookEndpoint` and `WebhookEventType` (lines 42-57). A field kind that the editor can turn into a dropdown already exists for this action. The extractor read attributes only, so the count of actions that use such field kinds is not known (`?`); it is the next R1b check.
2. **Webhook management has no pipeline or script path** (19 routes, 0 actions). Setup is a human task; proposed class "setup", reads open, writes under IAM key. Secret rotate routes: `withheld` (a secret). Needs R6.
3. **Events:** outbound webhooks are one delivery surface for events. How many of the 257 events reach outbound webhooks: `get_outbound_event_catalogue` knows; not read here. Central to the plan's event ledger (R4 events side).

#### integrations (6 routes) and integration_oauth (4)
List, disconnect, blast radius, Spotify credentials get, set, clear; OAuth status, connect, disconnect, callback (anonymous). Keys `integration:read|write`.
Findings:
1. **Only Spotify credentials have named routes.** Whether YouTube, Discord and others use `integration_oauth.connect` with a provider argument: `?`. Gap if Spotify is special-cased.
2. **BYOK-like credential routes** (`set_spotify_credentials`): secret handling. Proposed `withheld` for script and pipeline.
3. **Reads worth exposing**: `integrations.list` and `integration_oauth.get_status` (is Spotify connected). A pipeline condition "if music is connected" needs it. Medium.

#### Not read
Owner services, `invoke` internals and which actions it accepts, DTO shapes, `send_webhook` arguments, events for token created, webhook failed, integration disconnected, chat built-ins, option sources.

### billing
Owner services found (Grep `interface IBilling*|ISubscription*|IEntitlement*` in `Application`): `ISubscriptionService`, `IBillingTierService`, `IBillingTierAdminService`, `IEntitlementGrantService` (all in `Application/Contracts/Billing/`). Method lists not read.

REST: 14 routes in `billing` plus 1 webhook receiver (`billing_webhook.receive`, anonymous, Stripe). Admin side: `admin_billing` has 17 routes (separate draft). Pipeline: 0 actions (Grep `ActionType => "billing|plan|subscription|premium|checkout|invoice"`, 0 hits; no positive control for this exact pattern, but the music and obs greps used the same form and matched). Script: 0 grants. Automation: 0 routes. Deck: no prefix. Events: not read (`?`).

#### Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface. Every `W` below must become **expose under `billing:manage`** (default expose, risk handled by permission, owner rule 2026-10-13), except routes that would hand a secret to untrusted code (invite codes, reason 3). The earlier question to Stoney ("should money-moving writes be withheld?") is therefore answered by the plan unless Stoney changes it: no.

#### Rows

| id | kind | REST (key) | Pipe | Auto | Script | Proposal |
|---|---|---|---|---|---|---|
| billing.entitlement.get | get | S `GET billing/entitlement` (billing:read) | M | M | M | expose read-only everywhere: gating a pipeline by plan is a real use |
| billing.limits.get | get | S `GET billing/limits` (billing:read) | M | M | M | expose read-only |
| billing.usage.get | get | S `GET billing/usage` (billing:read) | M | M | M | expose read-only |
| billing.tiers.get | get | S `GET billing/tiers` (billing:read) | M | M | M | expose read-only |
| billing.subscription.get | get | S `GET billing/subscription` (billing:read) | M | M | M | expose read-only |
| billing.invoices.get | get | S `GET billing/invoices` (billing:read) | M | M | M | W: money records, REST only |
| billing.founders_badge.get | get | S `GET billing/founders-badge` (billing:read) | M | M | M | expose read-only |
| billing.invite.validate | do (read-only) | S `POST billing/invite/validate` (billing:read) | M | M | M | W: invite codes are secrets |
| billing.invite.redeem | do | S `POST billing/invite/redeem` (billing:manage) | M | M | M | W |
| billing.checkout | do | S `POST billing/checkout` (billing:manage) | M | M | M | W |
| billing.change_tier | do | S `POST billing/change-tier` (billing:manage) | M | M | M | W |
| billing.cancel / resume | do | S 2 routes (billing:manage) | M | M | M | W |
| billing.portal | do | S `POST billing/portal` (billing:manage) | M | M | M | W |
| billing.webhook.receive | do | S `POST billing/webhooks/stripe` (anonymous, signed by vendor) | n/a | n/a | n/a | plumbing: vendor callback, not a user capability |

#### Findings
1. **No non-REST surface reaches billing at all**: 14 of 14 routes have M on pipeline, script and automation. For the 6 plain reads (entitlement, limits, usage, tiers, subscription, founders badge) the plan's "every feature on every surface" says add them. Severity: medium (a pipeline cannot branch on "is this channel on plan X" or "limit left").
2. **Money-moving writes** (checkout, change tier, cancel, resume, portal, invite redeem): proposed `withheld`, reason "spends or changes the owner's money; a script or pipeline run must not do it unattended". This is a proposal, not a decision. The standing rule says IAM role, not a special gate (2026-10-13), so the alternative is key `billing:manage` on every surface. Question for Stoney in R6.
3. **`validate_invite` is a POST that only reads** but uses the read key. A `get` by kind. Low.
4. **`saas` mode is restricted** (project rule): any surface that exposes these routes must keep the restriction marker. Not checked per route here.
5. Permission vocabulary is clean inside this domain: 2 keys (`billing:read`, `billing:manage`), each with an `rbac:` twin.

#### Not read
Service method lists, DTO shapes, which events exist (subscription changed, limit reached), admin side (`admin_billing`, 17 routes), whether limit-reached is surfaced to a pipeline today, chat built-ins.

### chat
REST: `chat` 12 routes, `chat_filters` 6, `chat_identity` 2, `chat_polls` 4, `chat_triggers` 4 (4 listed in the ledger) = 28 routes. Pipeline actions in `Chat/PipelineActions/`: `send_message`, `send_reply`, `send_whisper`, `announce` (4), plus `delete_message` (in `Moderation/PipelineActions/`). Script grants: `chat.send`, `chat.reply` (both tier `tos`, side effect; `ScriptCapabilityBroker.cs:46-47`). Automation REST: `POST automation/v1/chat` (send, reply, whisper) from R5. Deck: no prefix for these.

#### Rows

| id | kind | REST (key) | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| chat.send | do | S `POST chat/messages` (chat:send) | D `send_message` | D `POST automation/v1/chat` | D `chat.send` | M |
| chat.reply | do | D (`ReplyToMessageId` on send) | D `send_reply` | D (same route) | D `chat.reply` | M |
| chat.whisper | do | M | S `send_whisper` | D (same route) | M | M |
| chat.announce | do | S `POST chat/announce` (chat:announce) | S `announce` | M | M | M |
| chat.message.delete | do | S `DELETE chat/messages/{id}` (moderation:delete_message) | S `delete_message` | M | M | M |
| chat.messages.list | get | S `GET chat/messages` (chat:read) | M | M | M | M |
| chat.messages.search | get | S `GET chat/search` | M | M | M | M |
| chat.message.thread | get | S `GET .../thread` | M | M | M | M |
| chat.user_messages.list | get | S `GET chat/users/{id}/messages` | M | M | M | M |
| chat.emotes.list | get | S `GET chat/emotes` | M | M | M | M |
| chat.safety_status.get | get | S `GET chat/safety-status` (moderation:read) | M | M | M | M |
| chat.settings.get | get | S `GET chat/settings` (moderation:chat:settings:read) | M | M | M | M |
| chat.settings.set | do | D `PATCH` and `PUT` (two routes, one key `...settings:write`) | M | M | M | M |
| chat.identity.get / set_color | get / do | S 2 routes (both key `chat:read`) | M | M | M | M |
| chat.poll.list / get / open / close | get / do | S 4 routes (chatpolls:read, write) | M | M | M | M |
| chat.filter.list / get / create / update / delete / test | get / do | S 6 routes (moderation:filter:read, write) | M | M | M | M |
| chat.trigger.list / create / (get, update, delete not read) | get / do | S routes (chattriggers:read, write) | M | M | M | M |

#### Findings
1. **`chat.send` is four implementations** (R5): 9 of 10 points differ. Option C needs one owner method and thin adapters. Highest-value row of this domain.
2. **`chat.settings.set` has two REST routes**, `PATCH` and `PUT`, one key. Same capability twice. R7: pick one id (partial update), keep the other as an HTTP detail only if the contract guard allows.
3. **`chat.identity.set_color` is a write under the read key** `chat:read` (`chat_identity.set_color`). Key too weak for the verb. R6 item.
4. **Reads are REST only.** 9 chat reads (messages, search, thread, user messages, emotes, safety status, settings, identity) have M on pipeline, script and automation. A script that wants "the last 10 messages of this user" cannot get it. High for the plan's goal.
5. **Settings, polls, filters and triggers have no pipeline action**: a pipeline cannot open a chat poll, turn on slow mode or add a filter. Severity: high for "every feature on every surface". (Whether a `poll` or `slow` action exists under another name: Grep for `poll|prediction|slow_mode|emote_only|followers_only` in `ActionType` returned only `delete_message`, so not found.)
6. **Whisper**: pipeline and automation only; no REST. Script reaches it through `actions.invoke:send_whisper` (no direct member; section "R9 slice list" D10). Low.

**Script column rule (applied 2026-11-28):** wherever this file shows a pipeline action (`send_message`, `send_reply`, `send_whisper`, `announce`, `delete_message`), read the script cell as `S via actions.invoke:<type>`, in addition to the direct `chat.send` and `chat.reply` members. Chat reads (finding 4) have no action, so their script cell stays `M`.
7. **Permission keys are spread over 4 prefixes** for one area: `chat:*`, `moderation:*` (delete, settings, safety, filter), `chatpolls:*`, `chattriggers:*`. R7 tree decision: which of these live under `chat.`.

#### Not read
Owner service method lists (`IChatProvider`, `IChatSettingsService`?, filter and poll services), the remaining chat_triggers rows (lines 390-392), events (message received, deleted, poll opened or closed) and their delivery to script, overlay and webhook, chat built-ins, option sources for filter types and emote lists.

### community-stream-viewers
REST route counts (ledger headings): `community` 14, `stream` 8, `stream_playlist` 1, `supporters` 4, `clips` 2, `engagement` 3, `guest_star` 12, `live_ops` 22, `game_sessions` 5, `viewer_data` 3, `viewer_profile` 1, `viewer_self` 5, `raid_assessments` 1, `poll_prediction_history` 1, `pronouns` 3 = 85 routes in 15 domains (sum checked: 14+8+1+4+2+3+12+22+5+3+1+5+1+1+3 = 85).

Pipeline actions found (Grep of `ActionType =>` in `Stream/` plus a name-pattern Grep over `src`): `set_stream_info`, `shoutout`, `start_raid`, `wait_until_raid_fires` (stream); `start_live_game`, `cancel_live_game` (games); `play_game` (economy); `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data` (viewer data). 10 actions. Script grants for these domains: none known (`?`).

#### Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| stream info, title, game, tags: update | `update_stream_info`, `update_title`, `update_game`, `update_tags` (channel:title:write, game:write, tags:write) | D `set_stream_info` (one action for 4 routes; field coverage not read) | M |
| stream reads: info, status, search categories, search channels | 4 (stream:read) | M | M |
| raids: start, cancel, scoring rules get and update; raid assessments | `start_raid`, `cancel_raid`, 2 rules, `list_assessments` (live-ops:raids:*, moderation:queue:read) | D `start_raid`, `wait_until_raid_fires`; cancel M | M |
| polls and predictions: create, end, list, history | 7 (live-ops:polls:*, predictions:*) | M | M |
| ads: start commercial, schedule get, snooze | 3 (live-ops:ads:*) | M | M |
| clips and markers: create clip, create marker, get clips, upload to YouTube | 4 (live-ops:clips:write, marker:create) | M | M |
| schedule: get, iCalendar, subscribe, segment create, update, delete, settings | 7 (live-ops:schedule:*, one anonymous) | M | M |
| community: members, bans, search, stats, profile, detail, person emotes, platform lookup | 9 reads (community:read) | M | M |
| community acts: ban, unban, trust level, add VIP, remove VIP | 5 (moderation:ban, unban, vip; community:trust:write) | M (ban is in `moderation`: `ban` action) | M |
| my standing, pronouns me, viewer self (5) | 7 routes, key (none) | M | M |
| pronouns catalog get, put me | 2 | M | M |
| viewer data (per-viewer key and value): list, set, delete | 3 (viewerdata:read, write) | S `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data`; list M | M |
| viewer profile | 1 (chat:viewer:read) | M | M |
| guest star: session, invites, slots, settings | 12 (guest-star:*) | M | M |
| game sessions (live games): list, start, active, catalog, cancel | 5 (games:session:*) | S `start_live_game`, `cancel_live_game`; list, active, catalog M | M |
| supporters: connections, events | 4 (supporters:*) | M | M |
| engagement config | 3 (engagement:read, write) | M | M |
| stream playlist | 1, anonymous plumbing | n/a | n/a |

#### Findings
1. **Polls, predictions, ads, clips, markers and schedule: 21 `live_ops` routes with no pipeline action and no script grant.** These are the most natural "react to an event" actions on a stream ("on a raid, create a clip and a marker"; "every hour, start a poll"). High. The vendor (Twitch) methods exist, so per the project rule they must be exposed everywhere, not removed.
2. **`start_raid` exists but `cancel_raid` does not**, and `wait_until_raid_fires` has no REST counterpart (a pipeline-only helper). Medium.
3. **`set_stream_info` is one action for four routes** (title, game, tags, info). Same capability family, differing grain: REST has four, pipeline one. R7 decides one id per field or one with optional fields. The REST keys are separate (`channel:title:write`, `game:write`, `tags:write`) while the action's permission check was not read (`?`).
4. **Viewer data is the best-covered area**: 3 of 3 writes have pipeline actions, but the list read has none. A pipeline can set and adjust a per-viewer value but cannot read it back except through template variables (not read: `?`). Medium.
5. **Community acts duplicate moderation**: `community.ban_user`, `unban_user`, `add_vip`, `remove_vip` use `moderation:*` keys and look like second routes to the moderation owner. `moderation.ban_user` and `community.ban_user` for one capability: R2 reverse walk to confirm one owner method. High for the "one id" rule.
6. **VIP add and remove: only REST.** No pipeline action found by name (the pattern included `vip`). Twitch Helix has the methods. Gap to add.
7. **`live_ops.subscribe_schedule_icalendar` is anonymous** by design (calendar feed). Plumbing. The `get_schedule_icalendar` read is keyed.
8. **`clips.get_clips` and `clips.upload_to_you_tube` share the write key `live-ops:clips:write`**: a read under a write key. Low.
9. **Key families:** `live-ops:*` (about 14 keys), `guest-star:*`, `games:session:*`, `community:*`, `viewerdata:*`, `supporters:*`, `engagement:*`. Clear per area; the join to script grants and automation scopes is the R6 table (not built).
10. **Self routes** (`viewer_self` 5, `community.get_my_standing`, `pronouns.get_me`) have no key: viewer's own data. Need written reasons as a class "own data".

#### Script column rule (applied 2026-11-28)
The 10 actions in this group are reachable from a script through `actions.invoke:<type>` (section "R9 slice list" D10). Read every `S` or `D` in the Pipe column as `S via actions.invoke` in the Script column. The "no script grant" in finding 1 is true as written: those 21 routes have no action, so no script path.

#### Not read
Owner services, `set_stream_info` arguments, `start_raid` arguments, events (raid, poll ended, prediction resolved, clip created, ad started, guest joined; many are Twitch EventSub and belong to the event ledger), chat built-ins (`!title`, `!game`, `!so`), `supporters` vendor (which service), YouTube clip upload through script, option sources (category search could feed a game dropdown through `stream.search_categories`: autocomplete gap `?`).

### discord
Built 2026-11-28 from `R2-rest-ledger.md` (`## discord` 31 routes, `discord_interactions` 1, `discord_oauth` 2), section "R3 vendor gaps" and Grep reads this turn. Status: DRAFT, grouped rows. States: S same, D differs, M missing, ? not checked.

Owner: `IDiscordBotGateway` (`Application/Contracts/Discord/IDiscordBotGateway.cs`), 14 methods (Grep, lines 28-161): `PostMessageAsync`, `OpenDmChannelAsync`, `PostButtonMessageAsync`, `AddMemberRoleAsync`, `RemoveMemberRoleAsync`, `GetGuildAsync`, `GetGuildRolesAsync`, `SearchGuildMembersAsync`, `GetGuildMemberAsync`, `GetGuildChannelsAsync`, `ValidateRoleAssignableAsync`, `GetAssignableGuildRolesAsync`, `GetPostableGuildChannelsAsync`, `CreateChannelInviteAsync`. The config and connection routes use other services (not read).

Counts: REST 31 + 1 interactions callback (anonymous) + 2 OAuth routes (anonymous). Pipeline: 1 action, `send_discord_notification` (Grep of `ActionType =>` in `Infrastructure/Discord`, 1 hit). Script: 0 discord grants (not grepped by name in this turn: `?`, the earlier broker reads listed none). Automation, Deck: `?`/M by rule.

#### Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| post message / button message / DM | none as a REST route (gateway only) | D `send_discord_notification` (message only) | M |
| connection: list, get, disconnect, blast radius, guild, channels, postable channels | 7 routes (discord:connection:read, write) | M | M |
| consent and enable: approve / revoke server consent, set streamer enabled | 3 routes (discord:connection:write) | M | M |
| config (notification rules): create, update, delete, list, preview, triggers | 6 routes (discord:config:read, write) | M | M |
| live role: create, update, delete, get | 4 routes (discord:config:write, read) | M | M |
| roles: list, assignable list, create, update, delete | 5 routes (discord:role:read, write) | M | M |
| member role add / remove | gateway only; REST via `opt_in`, `opt_out` (discord:optin:write) | M | M |
| opt-in button post | `post_opt_in_button` (discord:role:write) | M | M |
| dispatch log, refresh presence | `get_dispatch_log` (discord:dispatch:read), `refresh_presence` (key `discord:connection:read` on a write-like verb) | M | M |
| interactions callback, OAuth start and callback | anonymous plumbing | n/a | n/a |

#### Findings
1. **The gateway has 14 methods and the pipeline uses at most 1** (`send_discord_notification`). Role add and remove, member search, channel invite, DM and button post are not actions. High for "react to a Twitch event by giving a Discord role".
2. **REST config and role routes are management of the integration, not Discord actions.** The two vocabularies are unlike: REST manages bot setup; the gateway does vendor calls. R7 needs `discord.*` for vendor calls and a separate `discord.setup.*`. Medium.
3. **Vendor gap (R3b):** 12 resource areas and 4 channel areas of the Discord API have 0 hits in code. Whether a bot can do each is `?`. Per project rule, each gets added or recorded with a reason.
4. **`refresh_presence` is a `do` under a read key**; `disconnect` and `approve_server_consent` are `connection:write`. Low.
5. **Two key families:** `discord:connection|config|role|dispatch|optin`. Clear and consistent inside the domain.
6. **Events:** not read (member joined, role changed, opt-in done). `?`.

#### Script column rule (applied 2026-11-28)
`send_discord_notification` is reachable from a script through `actions.invoke:send_discord_notification` (section "R9 slice list" D10). The other 30 routes have no action, so their script cell stays `M`. Question to settle in R6: does the action re-check the Discord key? Not read.

#### Not read
Config, connection and role service method lists, event classes, what `send_discord_notification` takes (channel, embed, mention), option sources (guild, channel and role pickers could be dropdowns from the REST reads: the autocomplete gap, `?` per field), script grants for Discord, chat built-ins, the per-endpoint vendor diff.

### economy
REST domains in this area (5 controllers, 49 routes: 12 + 9 + 8 + 8 + 12): `currency` (12), `catalog` (9), `economy_leaderboards` (8), `games` (8), `savings_jars` (12).

Owner services (6, `Application/Economy/Services/`): `ICurrencyAccountService`, `ICurrencyConfigService`, `ICurrencyEarningService`, `ICatalogService`, `IEconomyLeaderboardService`, `ISavingsJarService`. Games have `IGameService` (used by `PlayGameAction`; interface file not read here).

#### The one primitive
`ICurrencyAccountService.PostLedgerEntryAsync` is the single atomic write for every balance change (doc comment `ICurrencyAccountService.cs:19`). Callers found (Grep): `AdminAdjustAsync`, `TransferAsync` path, catalog purchase and refund, games (5 sites), savings jars (2), earning rules, giveaways (2), media share (2), music refund, and the pipeline actions `grant_currency` and `deduct_currency`. Point 1 of R5 holds: there is no second implementation of a balance change.

#### Rows (currency, the core)

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| currency.account.get | get | `GetBalanceAsync` / `GetOrCreateAccountAsync` | `economy:account:read` (own: none) | S `GET economy/accounts/{viewerUserId}`, `GET economy/accounts/me` | M | D `check_balance` (balance only) | D `economy.read` (balance only) | ? | M | ? |
| currency.account.list | get | `ListAccountsAsync` | `economy:accounts:read` | S `GET economy/accounts` | M | M | M | ? | M | ? |
| currency.ledger.list | get | `GetLedgerAsync` | `economy:ledger:read` | S `GET .../ledger` | M | M | M | ? | M | ? |
| currency.adjust | do | `AdminAdjustAsync` | `economy:account:adjust` | S `POST .../adjust` | M | D `grant_currency`, `deduct_currency` (trigger user only) | M | ? | M | ? |
| currency.transfer | do | `TransferAsync` | `economy:transfer:write` | S `POST economy/transfer` | M | M | M | ? | M | ? |
| currency.freeze | do | `SetFrozenAsync` | `economy:account:freeze` | S `POST .../freeze` | M | M | M | ? | M | ? |
| currency.config.get / upsert | get / do | `ICurrencyConfigService` | `economy:config:read` / `:write` | S | M | M | M | ? | M | ? |
| currency.earning_rule.list / upsert / delete | get / do / do | `ICurrencyEarningService` (rules) | `economy:earning-rules:*` | S | M | M | M | ? | M | ? |

Other REST domains and their cells (REST all `S`; all other surfaces `M` unless a row says otherwise):
- `catalog`: 9 routes (create, list, get, update, delete, blast-radius, purchase, list purchases, refund). Pipe: M. Script: M.
- `economy_leaderboards`: 8 routes. Pipe: M. Script: M.
- `games`: 8 routes. Pipe: D `play_game` (play only; list via the action's own call to `ListGamesAsync`). Config, consent, history, reset: M.
- `savings_jars`: 12 routes. Pipe: D `jar_contribute` (contribute only). The other 11: M.

Counts: 5 pipeline actions (`check_balance`, `grant_currency`, `deduct_currency`, `jar_contribute`, `play_game`) touch at most 5 of the 49 routes, so at least 44 routes have no action. Scripts add the balance read. The script has 1 economy grant (`economy.read`, tier `low`, `ScriptCapabilityBroker.cs:50`).

#### Differences (R5 first pass)
1. **`grant_currency` and `deduct_currency` act only on the triggering viewer** (`GrantCurrencyAction.cs:53`, `DeductCurrencyAction.cs:54`): the viewer is read from `ctx.TriggeredByUserId`, and the action has fields `amount` and `reason` only (`GrantCurrencyAction.cs:33-46`). REST `adjust` takes any viewer. A pipeline cannot give currency to a chosen viewer, for example the winner of a poll or the user named in `!give @name`. Severity: high for "one action, same on every surface".
2. **Ledger entry type and actor differ.** The pipeline posts `EarnPipeline` or `SpendPipeline` with `SourceType=Pipeline`, `ActorUserId: null`, `IdempotencyKey: null` (`GrantCurrencyAction.cs:60-73`). `AdminAdjustAsync` goes through the same primitive but with an actor (`CurrencyAccountService.cs:310-315`, arguments not read). A re-run of a pipeline step posts twice: no idempotency key. Severity: medium. Needs a read of how the engine retries a step.
3. **Script reads only the balance.** `economy.read` is one of 27 fixed grants. Ledger, list, adjust, transfer and the rest are out of reach. Severity: high.
4. **Events exist, and 11 are domain events**: `CurrencyCredited`, `CurrencyDebited`, `CurrencyEarned`, `CatalogItemPurchased`, `CatalogPurchaseRefunded`, `GamePlayed`, `JarContributed`, `JarWithdrawn`, `JarGoalReached`, `SavingsJarInviteSent`, `SavingsJarMembershipChanged` (`Domain/Economy/Events/EconomyEvents.cs`), plus 3 live-game events (`LiveGameEvents.cs`). Which of them reach webhooks, the hub, script and overlay: `?` (not traced here). A missing event: none for catalog item create, update or delete, earning-rule changes or a config change (no class found by name). Severity: low to medium.
5. **Statistics shown above count `get` and `do` per REST route.** The grain is one row per owner method. `currency.adjust` has two pipeline actions for one method with different signs. That is a duplicate-by-direction question for R7 (one `currency.adjust` with a signed amount, or two names).
6. **`check_balance` returns the balance of the triggering user only** (read in `CheckBalanceAction.cs:56`, arguments not read here). Script `economy.read` accepts a viewer argument (`ScriptHostBridge.cs:457-461`). Two surfaces, one method, different inputs. Severity: medium.

#### Not read in this draft
Chat built-ins for balance, give, gamble and shop (Grep for the key names found 0 matches in `Commands/Builtins`, so the names differ: `?`). Stream Deck: allowlist has no economy prefix, so `M` is by rule (`StreamDeckActions.cs:28`) and no action has an `economy_` prefix. `IGameService` and the games routes' input records. Which of the 11 events reach which delivery surface. Option sources for `reason`, `amount` limits and `game` pick-lists.

#### Questions for Stoney
1. Should `grant_currency` and `deduct_currency` take a target viewer (default: the triggering viewer)? This is a change of an existing action. The default keeps old pipelines working.
2. One `currency.adjust` with a signed amount, or keep two names?

### giveaway
Owners: `IGiveawayService` (13 methods) and `IGiveawayCodePoolService` (7 methods), both under `Application/Giveaways/Services/`. REST: 19 routes under `giveaways`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| giveaway.create | do | CreateAsync | giveaways:write | S `POST giveaways` | M | M | M | M | M | ? |
| giveaway.update | do | UpdateAsync | giveaways:write | S `PUT giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.delete | do | DeleteAsync | giveaways:write | S `DELETE giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.list | get | ListAsync | giveaways:read | S `GET giveaways` | M | M | M | M | M | ? |
| giveaway.get | get | GetAsync | giveaways:read | S `GET giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.open | do | OpenAsync | giveaways:write | S `POST giveaways/{id}/open` | M | S `open_giveaway` | S `actions.invoke:open_giveaway` | M | M | ? |
| giveaway.close | do | CloseAsync | giveaways:write | S `POST giveaways/{id}/close` | M | M | M | M | M | ? |
| giveaway.enter | do | EnterAsync | none on REST | M | M | S `enter_giveaway` | S `actions.invoke:enter_giveaway` | M | M | ? |
| giveaway.entries | get | GetEntriesAsync | giveaways:read | S `GET giveaways/{id}/entries` | M | M | M | M | M | ? |
| giveaway.draw | do | DrawAsync | giveaways:write | S `POST giveaways/{id}/draw` | M | S `draw_giveaway` | S `actions.invoke:draw_giveaway` | M | M | ? |
| giveaway.redraw | do | RedrawAsync | giveaways:write | S `POST giveaways/{id}/winners/{winnerId}/redraw` | M | M | M | M | M | ? |
| giveaway.winners | get | GetWinnersAsync | giveaways:read | S `GET giveaways/{id}/winners` | M | M | M | M | M | ? |
| giveaway.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:read | S `GET giveaways/{id}/blast-radius` | M | M | M | M | M | ? |
| giveaway.code_pool.create | do | CreatePoolAsync | giveaways:codes:write | S `POST giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.add_codes | do | AddCodesAsync | giveaways:codes:write | S `POST .../code-pools/{poolId}/codes` | M | M | M | M | M | ? |
| giveaway.code_pool.list | get | ListPoolsAsync | giveaways:codes:write | S `GET giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.get | get | GetPoolAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete | do | DeletePoolAsync | giveaways:codes:write | S `DELETE .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}/blast-radius` | M | M | M | M | M | ? |
| giveaway.winner.reveal_code | get | RevealAssignedCodeAsync | giveaways:codes:write | S `GET .../winners/{winnerId}/code` | M | M | M | M | M | ? |

Counts: 20 rows from 20 owner methods. REST routes: 19 listed in the R1 dump, all matched to a row; `giveaway.enter` has none. Pipe same: 3 of 20. Script same: 3 of 20.

Notes:
- Chat: 0 built-in commands matched `giveaway` in `builtin-commands.json`, so viewers cannot enter by a built-in command. They enter through the `enter_giveaway` action, which a user wires to a trigger. Control: the filter returned the 3 actions from `actions.json` in the same run.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/giveaways/`, route `dashboardGiveawaysRoute` (`router/dashboard.ts:56`).
- `giveaway.winner.reveal_code` returns a secret (a prize code). Data class: secret. R6 must give it the strictest key and the privacy flag; it must never reach an overlay or a broadcast event.

#### Events
- Three domain events: `giveaways.giveaway.changed`, `.drawn`, `.opened`. Missing: `closed`, `entered`, `winner redrawn`, `code revealed`. `changed` may cover close: `?` (read the publisher). Delivery on webhook, hub, script, overlay: `?`.

#### Differences (R5 first pass)
1. **Pipeline and script reach 3 of 20.** Missing for the user: close, redraw, create, list, entries, winners and every code pool row. Severity: high (a "close giveaway" step after a timer is the natural flow).
2. **Close has no action and no event of its own** unless `changed` carries it. Severity: high.
3. **Enter has no REST route,** by design (viewer action). It needs a reason code for REST: "viewer-only, not an owner API", or a row for an owner-entered entry. Decision needed.
4. **Code-pool routes use the key `giveaways:codes:write` for reads too** (list, get, blast radius). Reads need a read key or an explicit reason. Severity: medium (R6).
5. **Two owner interfaces in one domain.** One id prefix `giveaway.*` and `giveaway.code_pool.*` keeps them in one domain.

#### Arguments
- All three actions take `giveaway_id` only. A giveaway picker provider exists: `?`. Draw count and winner rules are not action arguments: missing.

### identity-access
Pipeline: Grep of `ActionType =>` for `user|role|permission|vip|mod|follow|...` found 0 hits. The pattern form matched in the music, chat and moderation greps, so the form works; a name outside my pattern list could still exist (`?`). Script: no grant (`ScriptCapabilityBroker.cs` greps in earlier turns showed `chat`, `music`, `economy`, `tts` only). Automation, Deck: M by rule.

#### Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface and says risk is handled by permission. The "withheld" proposal for grant, assign and revoke below is therefore wrong as worded: grants are exposed on every surface under their IAM keys (`roles:manage`, `permit:issue`, `iam:manage`). Self-escalation is a permission-design question (a script holds only the grants its owner gave it), not a reason to hide the capability. Only credentials and tokens (reason 3, secret to untrusted code) are `not possible`.

#### auth (28 routes): sign-in plumbing and identity links

| group | routes | key | proposal |
|---|---|---|---|
| login flows: Twitch OAuth start and callback, external authorize and callback, device login start and poll (user, bot, channel bot, Twitch), code exchange, web login code, refresh token, providers list | 14 | anonymous | plumbing: a browser or device handshake, not a user capability. Reason: "sign-in handshake". |
| session: `get_current_user`, `logout`, `logout_all`, `exit_impersonation` | 4 | none | session of the caller; not for script or pipeline (a script has no session). Reason: "acts on the caller's own session". |
| identity links: `get_my_identities`, `unlink_identity`, `set_primary_identity`, `start_identity_link`, `poll_identity_link` | 5 | none | own data, no key. A capability for the UI; script and pipeline `not possible`: needs the person's own browser. |
| bot account: `disconnect_bot`, `start_bot_oauth`, `get_bot_status` (iam:manage); `start/poll_channel_bot_device_login` (integration:write) | 5 | `iam:manage`, `integration:write` | `bot.status.get` could be a read capability on every surface; connect and disconnect are `withheld` (account credentials). |

Count check: the login flows are 14 routes, not 17 (counted by name from the ledger list: providers, refresh, 2 Twitch OAuth, exchange code, 2 bot device, 2 Twitch device, web login code, 2 external, 2 device login). 14 + 4 + 5 + 5 = 28, which matches the ledger.

#### users (6 routes)
`users.get_user`, `get_user_channels`, `get_user_profile`, `update_user_profile`, `get_user_stats`: all key `(none)`. `search_users`: `community:read`. Pipeline M, script M. Findings:
1. Five routes have no key. Proposed class "own profile" for `update_user_profile` and `get_user_profile`, but `get_user` and `get_user_stats` take a user id: are they readable by anyone signed in? Not read: `?`. These are two of the 5 open no-key routes in section "R9 slice list" (no-key routes) (`GET users/{userId}`).
2. A pipeline or script that needs "who is this viewer" has only the trigger fields. Reads for a viewer profile are a gap (see `community` and `viewer_*` drafts, pending).

#### roles, permissions, permits, platform_iam (20 routes): who may do what
- `roles` (5): list, set role, remove role, `effective` (for a user), `effective_me` (no key, own).
- `permissions` (3): grant, list, revoke (`roles:manage`, `roles:read`).
- `permits` (4): list, grant capability, grant role, revoke (`permit:issue`, `roles:read`).
- `platform_iam` (8): assign role, revoke assignment, create, list, deactivate and reactivate principal, effective permissions, list roles (`iam:manage`, `iam:principal:create`).

Findings:
1. **Three overlapping grant models in one area:** per-channel roles (`roles.set_role`), per-channel permission grants (`permissions.grant`), time-limited permits (`permits.grant_*`), plus platform IAM roles. The owner decision (2026-10-13: "this is just a normal IAM permission or user role") supports one model; whether these four are one owner service with four front doors: `?`. R6 must read them. High.
2. **No non-REST reach, by design?** Granting roles from a pipeline or script is a privilege-escalation path. Proposed `withheld` for all grant, assign and revoke routes, reason "changes who may act; a script or pipeline could grant itself power". Reads (`list`, `effective`, `effective_me`) are open to expose. This is a proposal for Stoney, since the IAM rule says no special gates.
3. **Read capabilities worth exposing:** `roles.effective_me` and `roles.effective` let a script check "may this viewer do X" (the same question every pipeline condition asks). Medium.

#### Not read
Owner services (`IRoleService`, `IPermitService`, IAM service), exact auth route split (see count note), events (role changed, permit granted or expired, identity linked), option sources (role and permission lists for dropdowns: `GET roles` and `platform_iam.list_roles` can feed them; autocomplete gap `?`), the other no-key routes, chat built-ins (`!permit`, `!mod`?).

### moderation
Counts: 80 REST routes (about 45 `do`, 35 `get`). Pipeline actions found by Grep of `ActionType =>`: `ban`, `timeout`, `delete_message` (in `Moderation/PipelineActions/`) and `shoutout` (in `Stream/PipelineActions/`). That is 4. Script: 0 grants (Grep `moderation|shoutout|mod.` in `ScriptCapabilityBroker.cs`, 0 hits; the same file matched `chat.` and `music.` in other greps). Automation REST: section "R9 slice list" (no-key routes) lists none for moderation (not rechecked here: `?`). Deck: no prefix.

Note: `ban` and `timeout` name only two of the many REST verbs. My action Grep for `unban|warn|clear_chat|shield|nuke|...` found only `shoutout`. Absence needs a positive control: the same pattern form matched `shoutout`, so the form works.

#### Rule check (plan lines 196-203)
Finding 5 proposes "W" (withheld) for mass ban and nuke. The plan forbids `withheld` on a user surface. Correct reading: expose under the IAM keys (`moderation:ban`, `moderation:nuke`) on every surface, and keep the product rules that already guard them (mass ban opt-in only, live-only bans, dangerous caps per user). The R6 safety review checks those guards; it does not remove the capability.

#### Rows (grouped)

| group | REST routes (key) | Pipe | Script | Auto |
|---|---|---|---|---|
| ban / unban / timeout / warn | `ban_user`, `perform_action`, `unban_user`, `unban_user_scoped`, `warn_user` (moderation:ban, unban, warn) | D `ban`, `timeout`; M `unban`, `warn` | M | ? |
| mass ban and its opt-ins | `mass_ban`, `preview_mass_ban`, `list_mass_ban_batches`, 3 opt-in routes, `get/set_mass_ban_opt_in` (9 routes) | M | M | ? |
| nuke | `nuke`, `revert_nuke`, `list_nuke_batches` (3) | M | M | ? |
| clear chat, delete message | `clear_chat` (moderation:delete_message), `chat.delete_message` | M `clear_chat`; S `delete_message` | M | ? |
| shield mode | `get_shield_mode`, `set_shield_mode` | M | M | ? |
| shoutout (7 routes: shoutout, auto-shoutout get/set, overrides get/set/delete, suggestions get/dismiss, template get/set) | key `moderation:shoutout` and `moderation:read` | D `shoutout` (the act only; config M) | M | ? |
| automod (own config and queue) | `get/save_automod_config`, `list_auto_mod_queue`, `resolve_auto_mod_queue_item` (4) | M | M | ? |
| Twitch AutoMod settings | `get/update_twitch_auto_mod_settings` (2) | M | M | ? |
| blocked terms | `add/remove_blocked_term`, `..._everywhere` (2), `get_blocked_terms` (5) | M | M | ? |
| rules (filters) | `create/list/update/delete_rule` (4) | M | M | ? |
| escalation policy | `get/upsert_escalation_policy`, `reset_escalation` (3) | M | M | ? |
| history, notes, user context | `get_history`, `get_history_for_user`, `add_history_note`, `add/update/delete/list_user_note`, `get_user_context` (8) | M | M | ? |
| standing and suspicious status | `set/clear_suspicious_status`, `set/clear_moderation_standing` (4, key `suspicioususer:write`) | M | M | ? |
| reports and unban requests | `file_report`, `list_reports`, `resolve_report`, `get_unban_requests`, `resolve_unban_request` (5) | M | M | ? |
| moderators | `add/remove_moderator`, `get_moderators` (3) | M | M | ? |
| shared bans and network block | `get/save_shared_ban_settings`, 2 trusted-channel routes, `get/set_network_block_opt_in` (6) | M | M | ? |
| stats, mod log, protection status, banned users, own-name spam | `get_stats`, `get_mod_log`, `get_protection_status`, `get_banned_users`, `get/set_own_name_spam_removal`, `list_actions` (7) | M | M | ? |

#### Findings
1. **4 of about 80 routes have a pipeline action** (5%). A pipeline can ban, time out, delete a message and shout out. It cannot unban, warn, clear chat, turn on shield mode, nuke, add a blocked term, or add a note. High: moderation is where "react to an event" matters most (for example, "on raid, turn on shield mode").
2. **Script has 0 direct members, but reaches `ban`, `timeout`, `delete_message` and `shoutout` through `actions.invoke:<type>`** (section "R9 slice list" D10). The other 76 routes have no action, so no script path. High. Note the permission mismatch there: the invoke checks the owner's `pipelines:write`, not `moderation:ban`.
3. **Permission vocabulary is the richest in the system**: about 35 distinct `moderation:*` keys (ban, unban, warn, nuke, shoutout, automod:read, automod:twitch:manage, blocklist:write, filter:*, escalation:*, history:*, note:write, queue:*, report:*, sharedban:*, shieldmode:*, suspicioususer:write, unbanrequest:*, usercontext:read, ...). The R6 join must carry each. `moderation:ban` also guards read-only own-name-spam routes (`get_own_name_spam_removal`): key too strong for the verb. Low.
4. **Duplicates by scope:** `unban_user` and `unban_user_scoped`; `add_blocked_term` and `add_blocked_term_everywhere`; `perform_action` against `ban_user`. Is `perform_action` a generic form of ban, timeout and unban? Not read: `?`. R7 decides one id each with a scope argument.
5. **Mass ban, nuke and network block are dangerous caps.** Memory rules apply: mass ban is opt-in only and bans happen live only. Any non-REST surface must keep the opt-in and the dangerous-cap-per-user rule. Proposal: ban-class capabilities on script and pipeline keep IAM keys, no special gate (2026-10-13 rule), but mass ban and nuke need the R6 safety review first. W until then.
6. **`clear_chat` is under key `moderation:delete_message`**, a weaker key than its blast radius suggests. R6 item.
7. **Twitch AutoMod settings vs own automod config**: two config surfaces for one idea. Not read: `?`.

#### Not read
Owner services (`IModerationService` and siblings), what `perform_action` accepts, option sources (reason lists, duration presets, blocked-term lists), events (ban, timeout, unban, automod hold, shield mode toggled) and their delivery, chat built-ins (`BanSongBuiltin`, others), and automation reach.

### music
Owner: `IMusicService` (`Music/MusicService.cs`). Calls seen from actions: `PlayAsync`, `PauseAsync`, `SkipAsync`, `PreviousAsync`, `SetVolumeAsync`, `SeekAsync`, `SetShuffleAsync`, `SetRepeatAsync`, `TransferPlaybackAsync`, `GetDevicesAsync`, `GetNowPlayingAsync`, `GetQueueAsync`, `RequestTrackAsync`, `AddToQueueAsync`, `RetractRequestAsync`, `RemoveAllFromRequesterAsync`, `PlayTrackOnceAsync`.

Counts (Grep of `ActionType => "..."`): 22 `music_*` actions (all in `MusicControlActions.cs`), 15 `song_*` and `playlist_add` actions (one file each), 37 in total. One more call site (`PlayTrackOnceAsync`, `MusicControlActions.cs:348`) has an action whose name my pattern did not match: `?`. REST: 31 routes. Script: 2 grants, `music.queue` (tier `tos`, side effect) and `music.nowPlaying` (tier `low`) (`ScriptCapabilityBroker.cs:48-49`). Automation REST: 0 music routes. Stream Deck: `music_` prefix reachable (22 actions), `song_*` and `playlist_add` not (`StreamDeckActions.cs:28`).

#### Rows: playback control (REST key in brackets)

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.pause | `PauseAsync` | S `POST music/pause` [queue:moderate] | D `music_pause`, `song_pause` (duplicate) | M | M | S `music_pause` only |
| music.resume | `PlayAsync` | S `POST music/resume` [queue:moderate] | D `music_play`, `song_resume` (duplicate) | M | M | S `music_play` only |
| music.play_pause (toggle) | `PauseAsync` / `PlayAsync` | M | S `music_play_pause` | M | M | S |
| music.skip | `SkipAsync` | S `POST music/skip` [queue:moderate] | D `music_next`, `song_skip` (duplicate, see R5) | M | M | S `music_next` only |
| music.previous | `PreviousAsync` | S `POST music/previous` [queue:moderate] | D `music_previous`, `song_previous` (duplicate) | M | M | S `music_previous` only |
| music.volume.set | `SetVolumeAsync` | S `PUT music/volume` [remote:control] | D `music_set_volume`, `song_volume` (duplicate) | M | M | S `music_set_volume` only |
| music.volume.step / mute | `SetVolumeAsync` | M | S `music_volume_up`, `music_volume_down`, `music_volume_mute` | M | M | S |
| music.seek | `SeekAsync` | S `POST music/seek` [remote:control] | S `music_seek` | M | M | S |
| music.shuffle.set | `SetShuffleAsync` | S `PATCH music/shuffle` | S `music_set_shuffle`, `music_toggle_shuffle` | M | M | S |
| music.repeat.set | `SetRepeatAsync` | S `PATCH music/repeat` | S `music_set_repeat`, `music_cycle_repeat` | M | M | S |
| music.device.transfer | `TransferPlaybackAsync` | S `POST music/transfer` | S `music_transfer_device` | M | M | S |
| music.device.list | `GetDevicesAsync` | S `GET music/devices` | M (read inside actions only) | M | M | M |
| music.play_context | (not read) | S `POST music/play-context` | M | M | M | M |

#### Rows: queue and requests

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.request.add | `RequestTrackAsync` / `AddToQueueAsync` | S `POST music/queue` [request:submit] | S `song_request`, `song_request_favorite` | M | S `music.queue` (side effect, tier `tos`) | M |
| music.queue.get | `GetQueueAsync` | S `GET music/queue` [queue:read] | S `song_queue` | M | D `music.queue` also queues; read path `?` | M |
| music.now_playing.get | `GetNowPlayingAsync` | S `GET music/now-playing` | S `song_current` | M | S `music.nowPlaying` | M |
| music.queue.remove | (not read) | S `DELETE music/queue/{position}` | M | M | M | M |
| music.queue.move / promote | (not read) | S 2 routes | M | M | M | M |
| music.queue.ban_track | (not read) | S `POST .../ban` | D `song_ban` (current track, then skip) | M | M | M |
| music.queue.remove_by_requester | `RemoveAllFromRequesterAsync` | S `POST .../remove-by-requester` | S `song_clear_requester` | M | M | M |
| music.queue.retract_own (!wrong) | `RetractRequestAsync` | M | S `song_wrong` | M | M | M |
| music.requests_open.set | (not read) | S `PUT .../requests-open` | S `song_queue_open`, `song_queue_close` | M | M | M |
| music.blocked_track.list / add / remove | (not read) | S 3 routes | D `song_ban` covers add only | M | M | M |

#### Rows: library, config, history

| id | REST | Pipe | Script |
|---|---|---|---|
| music.library.save / unsave / toggle | M | S `music_save_track`, `music_unsave_track`, `music_toggle_saved` | M |
| music.playlist.add / remove track | M | S `music_add_to_playlist`, `music_remove_from_playlist`, `playlist_add` (second add path: duplicate?) | M |
| music.playlist.list | S `GET music/playlists` (key `library:write` on a read: R6 oddity) | M | M |
| music.artist.follow / unfollow | M | S `music_follow_artist`, `music_unfollow_artist` | M |
| music.config.get / update / defaults | S 3 routes [config:read, write] | M | M |
| music.history.get, top_requesters.get | S 2 routes [config:read] | M | M |
| music.sr_page_token.get / rotate | S 2 routes [token:read, rotate] | M | M |

Chat built-ins (`MusicBuiltins.cs`, `BanSongBuiltin.cs`): `!skip` read in R5. Others `?`. Auto, Deck, UI cells for the library rows: `?` or M by rule.

#### Events
Not read in this draft. Whether `SkipAsync`, request add or track change emit domain events, and which events reach script, overlay and webhook: `?`.

#### Differences (R5 first pass)
1. **Eight duplicate action pairs** (`song_*` against `music_*`) for pause, resume, skip, previous, volume, plus the `playlist_add` against `music_add_to_playlist`. Same owner call, different names and behavior (`song_skip` posts English chat text). Per plan: one id, one owner. Severity: medium.
2. **Stream Deck reach splits the pairs by prefix**, not by meaning: the `music_` copy works, the `song_` copy does not. Also all request and queue management actions (`song_request`, `song_queue_open`, `song_ban`...) are out of reach. High.
3. **Script reaches 2 direct members, plus all 37 music actions through `actions.invoke:<type>` (no allowlist; section "R9 slice list" D10).** So skip, pause and volume are reachable when they have an action; queue reads and management with no action are not. Original text follows: script reaches 2 of about 68 capabilities. `music.queue` is a request add under a read-sounding name (also a read of the queue? `?`). No skip, pause, volume or queue management. High.
4. **Automation REST has 0 music routes.** Reach only through Stream Deck action keys, and only for `music_*`. Medium.
5. **Permission key oddities (REST):** `GET music/playlists` needs `music:library:write`; `GET music/devices` needs `remote:control`; `GET music/history` needs `config:read`. Keys may be too strong for the verb. Severity: low; R6.
6. **REST misses what pipeline has:** library save, artist follow, playlist edit, play-pause toggle, queue retract. Pipeline misses what REST has: queue remove, move, promote, config, history, tokens, blocked-track list and remove. Both directions have gaps, so neither surface is the superset. High for the "same on every surface" goal.
7. **Volume has three action families** (set, step, mute) over one `SetVolumeAsync`. R7 question: one `music.volume.set` with absolute, relative and mute modes.

#### Not read in this draft
IMusicService full method list and the REST controller bodies (owners for queue remove, move, promote, ban and config). Argument names and option sources per action (`device`, `playlist`, `provider` lists could be dropdowns from `GET music/devices` and `GET music/playlists`: autocomplete gap, `?` per action). Provider split (Spotify, YouTube): per-provider capability differences. The unmatched action behind `PlayTrackOnceAsync`. Events. Overlay and webhook surfaces.

### obs
Owner: `IObsControlService` (`Application/Obs/Services/IObsControlService.cs`), 43 methods (Grep of `Task<...> *Async(`, 43 hits at lines 26-295). The service talks to OBS through the generic request pass-through (`RequestAsync`, `RequestBatchAsync`, `CallVendorAsync`).

REST: 44 routes in the `obs` domain plus 1 in `obs_bridge_host`. Pipeline: 21 `obs_*` actions in 4 files (`ObsAudioMediaActions.cs` 7, `ObsOutputAndRawActions.cs` 7, `ObsSceneActions.cs` 5, `ObsSceneBuildActions.cs` 2). Script: 0 OBS grants (Grep `obs` in `CustomCode/`, 1 hit, `CodeScriptTriggerResolver.cs`, a trigger, not a grant). Stream Deck: `obs_` is on the allowlist (`StreamDeckActions.cs:28`), so all 21 actions are reachable from a key. Automation REST: 6 read routes (`automation/v1/obs/state|scenes|inputs|scene-items|scene-transitions|source-filters`, section "R9 slice list" (no-key routes)) and no control route.

#### Rows: do capabilities (REST `S` when a route exists; the pipeline cell names the action)

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.scene.switch | `SwitchSceneAsync` | S `POST obs/scene` | S `obs_switch_scene` | M | ? | S via `obs_` |
| obs.scene.preview.set | `SetPreviewSceneAsync` | S `POST obs/scene/preview` | S `obs_set_preview_scene` | M | ? | S |
| obs.source.visibility.set | `SetSourceVisibleAsync` | S `POST obs/scene-items/visibility` | S `obs_set_source` | M | ? | S |
| obs.scene_item.enabled.set | `SetSceneItemEnabledAsync` | S `POST obs/scene-items/enabled` | ? (`obs_set_source` fields not read) | M | ? | ? |
| obs.scene_item.locked.set | `SetSceneItemLockedAsync` | S `POST obs/scene-items/locked` | M | M | ? | M |
| obs.input.mute.set | `SetInputMuteAsync` (and `ToggleInputMuteAsync`) | S `POST obs/inputs/mute` | S `obs_input_mute` | M | ? | S |
| obs.input.volume.set | `SetInputVolumeAsync` | S `POST obs/inputs/volume` | S `obs_input_volume` | M | ? | S |
| obs.filter.enabled.set | `SetFilterEnabledAsync` | S `POST obs/source-filters/enabled` | S `obs_filter` | M | ? | S |
| obs.recording.set | `SetRecordingAsync` | S `POST obs/recording` (`obs:control:broadcast`) | S `obs_recording` | M | ? | S |
| obs.streaming.set | `SetStreamingAsync` | S `POST obs/streaming` (`obs:control:broadcast`) | S `obs_streaming` | M | ? | S |
| obs.replay_buffer.set / save | `SetReplayBufferAsync`, `SaveReplayBufferAsync` | S (2 routes) | S `obs_replay_buffer`, `obs_save_replay` | M | ? | S |
| obs.virtual_cam.set | `SetVirtualCamAsync` | S `POST obs/virtual-cam` | S `obs_virtual_cam` | M | ? | S |
| obs.transition.current.set | `SetCurrentTransitionAsync` | S `POST obs/scene-transitions/current` | S `obs_transition` | M | ? | S |
| obs.studio_mode.set | `SetStudioModeEnabledAsync` | S `POST obs/studio-mode` | M | M | ? | M |
| obs.studio_mode.transition | `TriggerStudioTransitionAsync` | S `POST obs/studio-mode/transition` | S `obs_transition` (second branch) | M | ? | S |
| obs.media.trigger | `TriggerMediaAsync` | S `POST obs/inputs/media` | S `obs_media` | M | ? | S |
| obs.hotkey.trigger | `TriggerHotkeyAsync` | S `POST obs/hotkeys/trigger` | S `obs_hotkey` | M | ? | S |
| obs.browser.refresh | `RefreshBrowserAsync` | S `POST obs/inputs/refresh-browser` | S `obs_refresh_browser` | M | ? | S |
| obs.screenshot | `ScreenshotAsync` | S `POST obs/source-screenshot` | S `obs_screenshot` | M | ? | S |
| obs.request.raw / batch / vendor | `RequestAsync`, `RequestBatchAsync`, `CallVendorAsync` | S (3 routes, `obs:control:broadcast`) | S `obs_request`, `obs_request_batch`, `obs_call_vendor` | M | ? | S |
| obs.scene.create | `CreateSceneAsync` | M (no route seen in the 44) | S `obs_create_scene` | M | ? | S |
| obs.browser_source.add | `UpsertBrowserSourceAsync`, `AddSceneItemAsync` | S `POST obs/overlays/install` (a different, larger operation) | S `obs_add_browser_source` | M | ? | S |
| obs.scene_collection.set | `SetSceneCollectionAsync` | S `POST obs/scene-collections/current` | M | M | ? | M |
| obs.profile.set | `SetProfileAsync` | S `POST obs/profiles/current` | M | M | ? | M |

#### Rows: get capabilities

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.state.get | `GetStateAsync` | S `GET obs/state` | M | S `GET automation/v1/obs/state` | ? | M |
| obs.scene.list | `GetScenesAsync` | S `GET obs/scenes` | M | S | ? | M |
| obs.input.list | `GetInputsAsync` | S `GET obs/inputs` | M | S | ? | M |
| obs.scene_item.list | `GetSceneItemListAsync` | S `GET obs/scene-items` | M | S | ? | M |
| obs.transition.list | `GetSceneTransitionListAsync` | S `GET obs/scene-transitions` | M | S | ? | M |
| obs.filter.list | `GetSourceFilterListAsync` | S `GET obs/source-filters` | M | S | ? | M |
| obs.stats.get | `GetStatsAsync` | S `GET obs/stats` | M | M | ? | M |
| obs.virtual_cam.status | `GetVirtualCamStatusAsync` | S `GET obs/virtual-cam/status` | M | M | ? | M |
| obs.hotkey.list | `GetHotkeyListAsync` | S `GET obs/hotkeys` | M | M | ? | M |
| obs.scene_collection.list / profile.list | `GetSceneCollectionsAsync`, `GetProfilesAsync` | S (2 routes) | M | M | ? | M |
| obs.studio_mode.get | `GetStudioModeEnabledAsync` | S `GET obs/studio-mode` | M | M | ? | M |
| obs.connection.get / probe / bridge status | connection service (not read) | S | M | M | ? | M |

Setup and connection routes (`obs.upsert_connection`, `obs.get_bridge_setup`, `obs.rotate_bridge_token`, `obs.get_bridge_status`, `obs.install_overlays`): setup of the connection itself, `obs:config:*` keys. Candidate reason `withheld`: connection secrets. Needs a decision in R6.

#### Events
OBS events arrive generically: `ObsEventTriggerSource.cs:55` dispatches every event as a pipeline trigger `obs.<EventType>` with flat variables (read in the R3b probe). Delivery to script, overlay and webhook: `?` (not checked). The trigger has no typed field list per event (arguments gap). Events with no literal name in code: 36 of 60 (section "R3 vendor gaps"), not a delivery gap.

#### Differences (R5 first pass)
1. **Script has 0 direct members, but reaches all 21 `obs_*` actions through `actions.invoke:<type>`** (section "R9 slice list" D10, read 2026-11-28: no allowlist, one `pipelines:write` check). What a script cannot reach is everything with no action: the reads, and the 86 vendor requests with no wrapper. Severity: high for reads, closed for the 21 actions.
2. **Pipeline has no `get` actions.** Reads (state, scenes, inputs, items, filters, stats) exist in REST and 6 in the automation API, but no pipeline action returns them. A pipeline cannot branch on OBS state (for example, "is the stream live in OBS"). Pipeline conditions were not checked: `?`. Severity: high.
3. **Automation REST reads, but cannot control.** 6 read routes, 0 control routes. Control goes only through Stream Deck action keys. Severity: medium.
4. **Permission tiers inside one domain**: `obs:scene:read` (reads), `obs:control` (control), `obs:control:broadcast` (start or stop stream and record, and raw requests), `obs:config:*` (setup). The REST side is consistent. The pipeline action cells: permission check `?`.
5. **86 of 149 vendor requests have no named wrapper** (R3b). They are reachable only as raw `obs_request`. No typed arguments, dropdown or autocomplete for them. Pairs with the plan's "missing arguments" directive. Severity: high for the arguments goal, none for reach.
6. **A duplicate shape**: toggle methods (`ToggleInputMuteAsync`) and set methods exist beside each other. One capability `obs.input.mute.set` with a tri-state (on, off, toggle) is the cleaner row. R7 question.
7. **No REST route for scene create**, but a pipeline action exists. A `do` that exists only in pipeline. Severity: low.

#### Not read in this draft
Argument names and option sources per action (scene, input, filter and hotkey names could be dropdowns filled from the REST reads: this is the autocomplete gap, `?` per action). The Deck manifests. The chat built-ins for OBS (`?`). Overlay and webhook surfaces. Whether `obs_set_source` covers scene-item enabled.

### picklist
| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| picklist.list | get | ListAsync | picklists:read | S `GET picklists` | M | M | M | M | M | ? |
| picklist.get | get | GetAsync | picklists:read | S `GET picklists/{id}` | M | M | M | M | M | ? |
| picklist.get_by_name | get | GetByNameAsync | none | M | M | M | M | M | M | ? |
| picklist.create | do | CreateAsync | picklists:write | S `POST picklists` | M | M | M | M | M | ? |
| picklist.update | do | UpdateAsync | picklists:write | S `PUT picklists/{id}` | M | M | M | M | M | ? |
| picklist.delete | do | DeleteAsync | picklists:delete | S `DELETE picklists/{id}` | M | M | M | M | M | ? |
| picklist.pick | do | PickRandomAsync | picklists:read | S `GET picklists/{id}/pick` | M | D `pick_from_list[list,variable]` | D `actions.invoke:pick_from_list` | M | M | ? |
| picklist.delete_blast_radius | get | GetDeleteBlastRadiusAsync | picklists:read | S `GET picklists/{id}/blast-radius` | M | M | M | M | M | ? |

Notes:
- `pick` through REST is a GET with a side effect (a pick may advance state). Check `PickRandomAsync` for state change: `?`. A GET that changes state breaks the kind rule; flag for R5.
- `get_by_name` has no REST route. The pipeline action takes a name in `list`, so the action uses it internally.
- Events: 0 events with `pick` in the name (R1 `events.json`). Built-in chat commands: 0 (`builtin-commands.json`). Control for both filters: the same script returned giveaway entries from the same files.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/picklists/` and route `dashboardPickListsRoute` (`router/dashboard.ts:57`), so UI is at least partly present.

#### Differences (R5 first pass)
1. **Pipeline has 1 of 8 and it returns a value only into a variable.** No create, edit or delete. Severity: high.
2. **Script has the same single grant.** Severity: high.
3. **No event** for create, change, delete or pick. Severity: medium.
4. **`pick` is a GET with a possible side effect.** Severity: needs check.
5. **Two folder spellings in the tree** (`Picklists/` and `PickLists/`). `git ls-files` lists only `PickLists/`. The other is a leftover on the Windows disk. Housekeeping, not a capability gap.

#### Arguments
- `pick_from_list.list`: a list picker (`PickList` kind provider: `?`). `variable`: free text.

### platform-admin-compliance
25 domains, 162 routes (sum checked: `action_defaults_admin` 3, `action_permissions` 3, `admin` 23, `admin_billing` 17, `admin_channel_diagnostics` 2, `admin_spam_defense` 2, `admin_support` 5, `admin_trust_safety` 8, `builtin_reply_defaults_admin` 3, `event_response_defaults_admin` 3, `compliance` 6, `egress_allowlist` 5, `feature_flag_admin` 6, `features` 2, `gdpr` 9, `platform_admin` 19, `platform_analytics` 1, `platform_content` 10, `platform_templates` 4, `system` 12, `trust_policy` 3, `twitch_diagnostics` 3, `dashboard` 7, `notifications` 2, `ipc_dev_mode` 4 = 162).

Pipeline and script: no action or grant by these names. I did not grep each action name for this group; the earlier greps over `ActionType =>` showed no platform or admin action (`?` for names outside my patterns).

IAM keys: the ledger's key column is blank for most `admin*`, `platform_*`, `system`, `gdpr`, `compliance`, `feature_flag_admin` and `ipc_dev_mode` rows. A blank means my extractor found no `RequireAction` attribute: these use a policy or role gate (section "R9 slice list" (no-key routes) covers the no-key class; whether these 150 routes are in it: `?`). Keys that do exist: `roles:*`, `egress:allowlist:*`, `feature:*`, `trust:policy:*`, `twitch:diagnostics:read`, `dashboard:*`, `notifications:dismiss`.

#### Rule check (plan lines 196-203)
The plan says: `withheld` is not allowed on a user surface; the default is expose; risk is handled by permission; the only fixed reasons for `not possible` are: wrong direction, needed context cannot exist there, would send a secret to untrusted code, vendor does not offer it. So every "W" or "withheld" proposal below is a draft word that must become either **expose under the IAM key** (the owner's 2026-10-13 rule) or **not possible with reason 3 (secret to untrusted code)**. Credential and secret-rotation routes get reason 3. Everything else: expose under its key. Operator-console routes are not user surfaces: they leave the user ledger, with a note, until Stoney says otherwise (section 1 of the plan was not re-read for the exact wording of this exclusion: `?`).

#### Classes and proposals

| class | domains (routes) | proposal |
|---|---|---|
| **Platform-operator only** (about 99 routes): the host operator, not a channel owner | `admin` (23), `admin_billing` (17), `admin_channel_diagnostics` (2), `admin_spam_defense` (2), `admin_support` (5), `admin_trust_safety` (8), `platform_admin` (19), `platform_analytics` (1), `platform_content` (10), `platform_templates` (4, `dashboard:read` key on reads), `action_defaults_admin`, `builtin_reply_defaults_admin`, `event_response_defaults_admin` (9), `feature_flag_admin` (6) | Not a user capability. Reason class `not possible: operator console` (fixed reason 3 of the 4? to confirm against the plan's four reasons in R2 close). Reads of `platform_analytics` might still feed an operator-only script; out of scope. Decision for Stoney in R6 (impersonation, tenant erase and key rotation live here, so W). |
| **Own-channel settings** | `features` (2), `trust_policy` (3), `egress_allowlist` (5), `engagement` (in the stream group), `action_permissions` (3), `twitch_diagnostics` (3), `dashboard` (7), `notifications` (2) | Same as other channel config: reads open on every surface, writes under the IAM key. Keys already exist. Pipeline and script M for all 25. `egress_allowlist` governs script and webhook outbound calls: a script that edits its own allowlist is a W (privilege). |
| **Subject rights (GDPR, compliance)** | `gdpr` (9), `compliance` (6) | Consent, erasure and export. Proposed `withheld` for script and pipeline (legal workflow, and erasure is irreversible). Dashboard and REST keep them. Reason needs R6 sign-off. Note: `gdpr.request_erasure` and `compliance.request_erasure` look like two routes to one capability (`?`). |
| **Setup wizard** | `system` (12): credentials saves (Discord, Kick, Spotify, Twitch, YouTube), shared Twitch app, wizard, status, complete setup | Install-time plumbing. Credential saves are secrets: W. Reads (`get_status`, `get_wizard`) not a user feature. Count: 5 credential routes plus `use_shared_twitch_app` hold secrets. |
| **Dev tooling** | `ipc_dev_mode` (4: create, list, revoke key) | Key issue: W. |

#### Findings
1. **About 99 of 162 routes are operator-only**, so the plan's "every user feature on every surface" does not apply to them. The risk is the opposite: they must be marked as such in the ledger with a reason, not left as `M` (a gap that is never closed). Proposal: add a fourth fixed reason alongside the plan's four if none fits; the plan's 4 fixed reasons were not re-read here: `?`.
2. **Permission gate differs by class**: operator routes use a policy or role (blank in the key column), channel routes use `RequireAction` keys. R6's join table needs the policy name for each operator route. High.
3. **Two erasure front doors**: `gdpr.request_erasure` (viewer-facing?) and `compliance.request_erasure` (channel-facing?), both with preview, list and export. Same capability twice or two different owners: R2 reverse walk (`?`).
4. **Impersonation lives here**: `platform_admin.impersonate`, `end_impersonation`, `begin_tenant_access`. Never reachable by script or pipeline. Matches the project's impersonation notes (not mode-gated, full identity swap).
5. **`twitch_diagnostics.start_scope_regrant` is a `do` under the read key** `twitch:diagnostics:read`. Key too weak for the verb. Low.
6. **`dashboard.replay_activity` and `build_stream_recap`** are `do` routes with their own keys (`dashboard:replay`, `dashboard:recap:build`). A recap build could be a pipeline action ("end of stream, build the recap"). Medium, not read.
7. **`notifications.get_action_required_items`** is the surface for "health goes to who can act" (memory rule). A script or pipeline cannot read it. Low.

#### Not read
Owner services, the gate on each operator route (policy names), what the four fixed "not possible" reasons say (open the plan section again before closing), events (feature flag changed, tenant suspended, erasure completed), option sources, chat built-ins.

### quote
Owner: `IQuoteService` (`Application/Quotes/Services/IQuoteService.cs`), 7 methods. REST: `QuotesController` (6 routes, one per controller call).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| quote.add | do | AddAsync | quotes:write | S `POST quotes` | M | M | M | S `!quote add` | M | S dialog |
| quote.get | get | GetAsync | quotes:read | S `GET quotes/{number}` | M | M | M | ? | M | ? |
| quote.random | get | GetRandomAsync | quotes:read | S `GET quotes/random` | M | D `post_quote` (posts, does not return) | M | S `!quote` | M | ? |
| quote.list | get | ListAsync | quotes:read | S `GET quotes` | M | M | M | M | M | S list view |
| quote.list_by_user | get | ListByUserAsync | none (internal) | M | M | M | M | M | M | M |
| quote.edit | do | EditAsync | quotes:write | S `PUT quotes/{number}` | M | M | M | S `!quote edit` | M | S dialog |
| quote.delete | do | DeleteAsync | quotes:delete | S `DELETE quotes/{number}` | M | M | M | S `!quote del` | M | S row action |

Cell evidence:
- REST keys: R1 dump `rest.json`, routes under `quotes`. Controller calls: `QuotesController.cs:59,79,92,108,136,152`.
- Chat: `QuoteBuiltin.cs:92-94` (`add`, `edit|update`, `del|delete|remove`). The `!quote` default path posts a quote (line 187 builds the reply). `!quote <number>` and `!quote list` are `?` (not read this pass).
- Pipe: the one action is `post_quote` with a single field `number` (`PostQuoteAction.cs:33`, R1 dump `actions.json`: `post_quote[number]`). The field kind is `Quote` with an option provider (`QuoteOptionProvider.cs:37`), so the dropdown exists in the pipeline editor.
- Script: only grant `actions.invoke:post_quote` (R1 dump `script-grants.json`). That reaches the same one action.
- Auto (Automation API) and Deck: zero hits for `quote` in `AutomationApi/` and `DevPlatform/`. Positive control (Grep tool, redone after the first control was found invalid): `music_|obs_` hits in `AutomationApi/AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`; `quote` has 0 hits in `AutomationApi/`. Deck reach is that allowlist (`music_`, `obs_` only), so `post_quote` is not on the deck. The `DevPlatform` zero for `quote` has no valid control yet.
- UI: `dashboard/src/views/dashboard/quotes/` (`QuotesView.vue`, `QuoteRow.vue`, `QuoteDialog.vue`, `quoteForm.ts`) and route `dashboardQuotesRoute` (`router/dashboard.ts:58,99`). Per-row `get` and `random` in the UI: `?`.

#### Events
- One domain event: `quotes.quote.added` (R1 dump `events.json`). No edited or deleted event. Missing: `quote.edited`, `quote.deleted`. Severity: medium (plan: every state change is an event).
- Webhook, hub, script and overlay delivery of `quotes.quote.added`: `?`.

#### Differences (R5 first pass)
1. **Pipeline has 1 of 7, and it only posts.** `post_quote` cannot list, add, edit, delete or return a quote to a later step. Severity: high.
2. **Script has 0 direct rows.** It can only invoke `post_quote`. A script cannot read or write the quote list. Severity: high.
3. **Automation API and Stream Deck: 0 of 7.** Severity: high for "every user surface".
4. **`ListByUserAsync` has no REST route.** It feeds the viewer profile (`ViewerProfileService.cs:126`) and the template helper (`ViewerData.cs:175`). It is a getter without a user surface. Needs a decision: expose as `GET quotes?user=` (extend `ListAsync` with a filter) or keep internal with reason "internal read model".
5. **Missing events** for edit and delete (see Events).
6. **IAM vocabulary split.** REST uses `quotes:read|write|delete`. Chat uses `WriteCapability` and `DeleteCapability` (`QuoteBuiltin.cs:277,337`). Script uses `actions.invoke:post_quote`. Joining them by capability id is R6.
7. **Template helpers.** `QuoteTemplateHelpers.cs` and `QuoteReader.cs` read quotes for message templates. They are a surface not in the 8 columns. Count and shape: `?`.

#### Arguments (first pass)
- `post_quote.number`: has an option provider (dropdown), which is better than most. It is typed as `string` in the generated script typings (`ActionParamsTypeWriter`), so the editor offers no choices.
- Add and edit arguments (text, attribution, game): REST DTO is the list. Pipeline and script: missing. Per-argument rows: not done.

### remaining-small-domains
20 domains, 107 routes (sum checked: analytics 14, channels 20, favorite_emotes 3, federation 7, giveaway_code_pools 7, import 1, invites 1, kick_webhook 1, marketplace 8, media_share 10, oauth_relay 2, player_buttons 2, public_song_request 4, read_aloud 2, render_manifest 1, sdk 2, spam_defense 10, viewer_chat 4, vts 6, you_tube_members 2 = 107).

Rule (plan lines 196-203): default is expose under the IAM key. `not possible` only with one of the four fixed reasons.

#### Groups

| domain (routes) | keys | class | proposal |
|---|---|---|---|
| analytics (14) | `analytics:read`, `analytics:viewer:read`; 3 viewer routes `(none)` incl. `set_viewer_opt_out` | channel reads | Expose all reads on every surface (pipeline and script M today). The 3 no-key routes are viewer self-service (own data class). |
| channels (20) | `setup:write`, `dashboard:read`, `widget:*`; 4 routes `(none)`: `list_channels`, `onboard_channel`, `search_directory`, `get_moderated_channels` | channel settings and lifecycle | Reads and settings expose under key. `delete_channel`, `reset_channel`, `join`, `leave`: expose under `setup:write` (rule), blast-radius preview exists. `get_overlay_token`, `rotate_overlay_token`: token, reason 3 for script. The 4 no-key routes are the open ones in section "R9 slice list" (no-key routes). |
| spam_defense (10) | `spam:detections:*`, `spam:lockdown:*`, `spam:policy:*` | moderation family | Clear key family. Lockdown engage and end are the strongest pipeline use ("on raid, engage lockdown"). Expose. |
| media_share (10) | `media:read`, `media:write`, `media:moderate` | queue | Approve, reject, skip, reorder, mark played have no action: pipeline M. Matches the music queue gap. Expose. |
| vts (6) | `vts:config:*`, `vts:control` | integration | `control` is a clean pipeline and script candidate (VTube Studio hotkeys). Bridge token rotate: reason 3. |
| marketplace (8) | `bundles:read`, `bundles:import`, `bundles:publish` | content | Publisher token routes (3): reason 3. Search, get, install, publish: expose. |
| giveaway_code_pools (7) | `giveaways:codes:write` | giveaway | `reveal_winner_code` is a read of a secret under a write key: reason 3 for script and pipeline. Others expose. Fits the giveaway draft. |
| federation (7) | `audit:read`, `iam:manage` | operator-grade | Peer trust and keys: same class as the platform draft (operator console), peer keys reason 3. |
| viewer_chat (4) | `chat:viewer:read`, `chat:viewer:send` | viewer chat (a viewer reading and sending via the dashboard) | `send_message` is a fifth chat send route. Add to the R5 `chat.send` trace (not yet traced: `?`). |
| you_tube_members (2) | `community:read` | platform read | Expose. Only YouTube reads. |
| sdk (2) | `sdk:read` | catalogue | `get_event_catalog` and `get_types` are the existing catalogue endpoints. Source for dropdowns and autocomplete (script editor). Expose. Directly relevant to the plan: this is what option C extends. |
| player_buttons (2) | `music:queue:read`, `music:config:write` | music config | Fits the music draft (Deck buttons). Expose. |
| favorite_emotes (3) | `(none)` | own data | Own-data class. |
| import (1) | `commands:write` | one-off migration | `import_stream_elements`: expose under key; one-shot tool. Low. |
| anonymous plumbing (8 routes) | `invites.get_invite`, `kick_webhook.receive`, `oauth_relay` 2, `public_song_request` 4 (get page and submit by channel and by id), `read_aloud` 2 (speak, speak cached), `render_manifest` 1 (`(none)`) | public or vendor entry | Not user capabilities (entry points). `public_song_request.submit` and `read_aloud.speak` still map to capabilities (`music.queue.add`, `tts.speak`): reverse walk must point them at the music and tts owners, not create new ids. |

Added by the coverage check: `voice_listener_page.get` (GET `voice-listener`, anonymous) and `voice_trigger_report.report` (POST `overlay/voice-trigger/report`, anonymous). Both are plumbing for voice triggers: the page hosts the listener, the report posts a heard phrase. Plumbing flag, no user capability. The phrase report is the entry of the `voice_triggers` capability (see `automation-content.md`). These 2 routes bring the file to 109 routes in 22 domains.

#### Coverage check (2026-11-28)
Command: for each of the 137 headings of `R2-rest-ledger.md`, `grep -F` the domain name in the domain drafts below. Positive control: the heading list sums to 996 routes, equal to the ledger total. Result: 134 of 137 match. The 3 misses: `pick_lists` (7 routes; it is the `picklist.md` draft under another spelling, matched by hand), `voice_listener_page` and `voice_trigger_report` (added above). Domain-level mapping is now 137 of 137. Route-level mapping (each of 996 routes to one capability id) is still not done.

#### Findings
1. **Anonymous routes that carry a capability.** `public_song_request.submit`, `submit_by_channel` and `read_aloud.speak` are open entry points for a capability that is keyed elsewhere (`music.queue.add`, `tts.speak`). Same capability, different gate. R6 must record that the gate differs by entry and why. High.
2. **Viewer chat send** is another route into chat send (R5 trace had 4 implementations, this is a fifth). High.
3. **`reveal_winner_code` under a write key** reads a secret. Key tier too weak for the verb. Medium.
4. **`analytics` is read-only and fully keyed**, yet no script or pipeline reaches it. An "after stream, post top commands" pipeline is impossible today. Medium.
5. **`sdk` endpoints are the seed of the catalogue.** The catalogue (option C) can start by generating from them rather than a new store: reuse first. High for design.
6. **Count correction for the whole group lists:** 8 anonymous or plumbing routes in this file, plus those in earlier drafts, shrink the "user capability" population. The ledger should carry a `plumbing` flag so they are not counted as `missing`. R4 item.

#### Not read
Owner services, pipeline and script reach per domain, events (spam detection, lockdown, media request approved, VTS hotkey fired), option sources, chat built-ins, the remaining `voice_*` and any domain not named in R2 headings (a final check that all 125 headings have a draft is the unmapped=0 step, not yet run).

### reward
Cells marked `?` are not yet checked. A `?` is never counted as `same`.

#### Row format used
`id | kind | owner method | permission | surfaces (REST, Auto, SigR, Pipe, Script, Chat, Deck, UI)`
Surface states: S same, D differs, M missing, ? not checked.

#### Owner methods (19)
`IRewardService` (12) and `IRedemptionTimerService` (7). Source: `Application/Rewards/Services/`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| reward.create | do | IRewardService.CreateAsync | reward:manage | S `POST rewards` | M | M | M | M | M | ? |
| reward.update | do | UpdateAsync | reward:manage | S `PATCH` and `PUT {rewardId}` | M | M | D `reward.update` (2 of 17 fields) | M | M | ? |
| reward.delete | do | DeleteAsync | reward:manage | S `DELETE {rewardId}` | M | M | M | M | M | ? |
| reward.delete.blast_radius | get | GetDeleteBlastRadiusAsync | reward:manage | S `GET {rewardId}/blast-radius` | M | M | M | M | M | ? |
| reward.availability | get | GetAvailabilityAsync | reward:read | S `GET availability` | M | M | M | M | M | ? |
| reward.list | get | ListAsync | reward:read | S `GET rewards` | M | M | M | M | M | ? |
| reward.get | get | GetAsync | reward:read | S `GET {rewardId}` | M | M | S `reward.get` | M | M | ? |
| reward.redemption.list | get | ListRedemptionsAsync | reward:read | S `GET redemptions` | M | M | M | M | M | ? |
| reward.redemption.fulfill | do | SetRedemptionStatusAsync | reward:redemption:fulfill | S `POST redemptions/{id}/fulfill` | M | S `redemption_fulfill` | S via `actions.invoke:redemption_fulfill` | M | M | ? |
| reward.redemption.refund | do | SetRedemptionStatusAsync | reward:redemption:refund | S `POST redemptions/{id}/refund` | M | S `redemption_refund` | S via `actions.invoke:redemption_refund` | M | M | ? |
| reward.sync | do | SyncWithTwitchAsync | reward:sync | S `POST sync` | M | M | M | M | M | ? |
| reward.import | do | ImportFromTwitchAsync | reward:sync | S `POST import` | M | M | M | M | M | ? |
| reward.recreate | do | RecreateUnderBotAsync | reward:sync | S `POST {rewardId}/recreate` | M | M | M | M | M | ? |
| reward.timer.start | do | IRedemptionTimerService.StartAsync | ? | M (no route) | M | M | M | M | M | ? |
| reward.timer.list | get | ListAsync | reward:read | S `GET redemption-timers` | M | M | M | M | M | ? |
| reward.timer.pause | do | PauseAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.resume | do | ResumeAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.complete | do | CompleteAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.cancel | do | CancelAsync | reward:manage | S | M | M | M | M | M | ? |

Extra REST route with no owner-method row yet: `GET rewards/leaderboard` (`reward:read`). It needs a row (viewer ranking, likely a `reward.leaderboard.get`).
`CompleteDueAsync` is a background worker call: plumbing, with reason.

#### Events (R2 mapping)
17 domain events in `Domain/Rewards/Events` (reward lifecycle 6, redemption 3 incl. automatic and power-up, subscription and cheer group 8). Reward-named ones:
`reward.created`, `reward.updated`, `reward.removed`, `reward.redeemed`, `reward.redemption.updated`, `automatic.reward.redeemed`, `custom.power.up.redeemed`, `after.reward.processed`.
Delivery surfaces found:
- EventSub: 7 subscriptions (`channel.channel_points_custom_reward.add|update|remove`, `..._redemption.add|update`, `..._automatic_reward_redemption.add`, `channel.custom_power_up_redemption.add`).
- Outbound webhooks: 6 events (redeemed, redemption updated, automatic redeemed, created, updated, removed). Missing: `CustomPowerUpRedeemedEvent`, `AfterRewardProcessedEvent`.
- Dashboard hub: `RewardRedeemed`, `RedemptionActivity`, `RedemptionStatusChanged`, `RewardChanged`.
- Pipeline trigger: caller `RewardRedeemedHandler`. Redemption update, created, updated and removed as pipeline triggers: `?`.
- Script event subscription and overlay hub for reward events: `?` (R5 test needed).

#### Differences found (R5 first pass, 10-point check done only where noted)
1. **Two update routes, one service method.** `PATCH` (`RewardsController.cs:257`) and `PUT` (`:279`) both call `IRewardService.UpdateAsync` (point 1 holds).
   They differ in meaning (point 2): PUT turns an absent limit into 0, PATCH keeps it. That is intended and commented in the code. Both are "same" for the owner method. Severity: none; keep the row to record the rule.
2. **Script `reward.update` takes 2 fields; the REST update request takes 17** (`UpdateRewardRequest`, `RewardDtos.cs:125-175`: title, cost, prompt, response, reply delivery, user input, auto accept, enabled, paused, color, 3 limits, timer duration, TTS, pipeline, target).
   The script patch type documents only visible and paused (`SdkRuntimeSurface.cs:156-170`). Point 2. Severity: high for the "full API from code files" goal.
3. **Pipeline has 2 of 19 reward capabilities.** Only fulfill and refund. No create, update, pause, enable, delete, list, get. Severity: high.
4. **Script has 2 direct plus 2 through `actions.invoke`.** No list, create, delete, redemption list, timers. Severity: high.
5. **Automation REST, Automation WebSocket, Stream Deck and chat commands expose none of the 19.** Search terms: `reward` in `AutomationApi/`, `StreamDeckActions.cs`, `streamDeckActions.ts` (0 hits). Positive control: `reward` in `RewardsController.cs`. Severity: high.
6. **Timer start has an owner method and no route.** Severity: medium.
7. **Outbound webhooks omit 2 reward events** that exist in the domain. Severity: low to medium.
8. **Dashboard client uses 7 reward route literals** of 20. Missing literals: import, sync, recreate, leaderboard, timers (5). They may be used through another file. Check in R4.

#### Arguments (R6a first pass)
- Option provider exists for kind `Reward` (`Infrastructure/Rewards/Pipeline/RewardOptionProvider.cs`). `ActionParamsTypeWriter` types it as plain `string` (R0 claim, unchanged): the script editor gets no reward choices.
- Per-argument rows are not yet built for `redemption_fulfill` and `redemption_refund`. Next step of the pilot.

#### Row format questions for Stoney
1. Is one row per owner method the right grain, or one row per user-visible action (fulfill and refund share `SetRedemptionStatusAsync`)?
2. Should "permission" show the IAM key only, or key plus lowest role plus danger tier (plan section 6)?
3. Confirm the 8 surface columns here may stand for the 21 in the plan (REST, Auto, Pipe, Script, Chat, Deck, UI are shown; SignalR and webhooks are in the events section).

### timer
Owner: `ITimerManagementService` (`Application/Commands/Services/ITimerManagementService.cs`), 6 methods.
Not the same as `reward.timer.*` (redemption timers, in the reward domain).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| timer.list | get | ListAsync | timers:read | S `GET timers` | M | M | M | ? | M | ? |
| timer.get | get | GetAsync | timers:read | S `GET timers/{id}` | M | M | M | ? | M | ? |
| timer.create | do | CreateAsync | timers:write | S `POST timers` | M | M | M | ? | M | ? |
| timer.update | do | UpdateAsync | timers:write | S `PUT timers/{id}` | M | M | M | ? | M | ? |
| timer.delete | do | DeleteAsync | timers:write | S `DELETE timers/{id}` | M | M | M | ? | M | ? |
| timer.toggle | do | ToggleAsync | timers:write | S `POST timers/{id}/toggle` | M | M | M | ? | M | ? |

Extra REST routes with no owner row yet (platform-default templates): `GET timers/{id}/platform-default` (`timers:read`), `POST timers/{id}/platform-default/restore` (`timers:write`). They need rows (`timer.platform_default.get`, `timer.platform_default.restore`) and an owner-method check: the controller may call another service.

#### Events
- Domain events named `*timer*`: 0 (R1 dump `events.json`). A timer firing has no domain event, so no webhook, hub, script or overlay event carries it.
- Pipeline trigger for a timer: `?` (the trigger kind is a free string; check `PipelineTrigger` use for `timer`).

#### Differences (R5 first pass)
1. **Pipeline has 0 of 6.** No action lists, creates or toggles a timer. Severity: high for the "every user surface" goal.
2. **Script has 0 of 6.** No grant and no `actions.invoke` route to it. Severity: high.
3. **Automation REST and Stream Deck: 0 hits** for `timer` in `AutomationApi/` and `SdkRuntimeSurface.cs`. Severity: high.
4. **No event when a timer fires.** A streamer cannot react to a timer in code or a pipeline through the event system. Severity: medium. Needs a decision: is firing an event (plan "every event on every surface"), or an internal worker step?
5. **REST has 8 routes and the service 6 methods.** The 2 platform-default routes call `IPlatformDefaultRestoreService.PreviewAsync` and `.RestoreAsync` with `PlatformContentKinds.Timer` (`TimersController.cs:60`, `:80`). That is a shared owner for all platform-default content (commands, timers, and others), so those two rows belong to a cross-domain capability `platform_default.preview|restore` with the content kind as an argument. Timer then has 6 rows plus 2 references. Point 1 of R5 holds. Row grain question: one shared capability, not one per content kind.

#### Arguments (first pass)
- Option sources for a timer's interval, message list, minimum chat lines and online-only flag: `?` (no per-argument rows yet).
- The REST request DTO is the argument list; the script and pipeline have none, so every argument cell is `missing` there.

### tts
Built 2026-11-28 from `R2-rest-ledger.md` (`tts_config` 26 routes, `tts_history` 1, `tts_name_pronunciation` 2, `tts_queue` 3, `tts_voice_defaults_admin` 4 = 36 routes) and Grep reads this turn. Status: DRAFT, grouped rows. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline actions (Grep `ActionType =>` with tts, speak, voice, read_aloud): `play_tts`, `tts_synthesize`, `tts_set_voice`, `tts_clear_voice` (4). Script grants: `tts.speak`, `tts.speakSequence` (`ScriptCapabilityBroker.cs:58,60`, tier not captured). Deck: no prefix. Automation: `?`. Plus `read_aloud` (2 REST routes, own domain, separate draft).

#### Rule check (plan lines 196-203)
The BYOK key rows marked "W" become `not possible`, reason 3 (secret to untrusted code), for script and pipeline. All other cells stay expose-under-key.

#### Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| speak (queue a line to be spoken) | none for plain speak; `test_voice`, `test_overlay` are tests (tts:voice:test) | S `play_tts`, D `tts_synthesize` (synthesize only, role vs speak: not read) | S `tts.speak`, `tts.speakSequence` |
| playback control: pause, resume, skip, clear | 4 routes (tts:playback:control) | M | M |
| queue review: list, approve, reject | 3 routes (tts:queue:review) | M | M |
| channel config: get, update, reset, defaults, options | 5 routes (tts:config:read, write) | M | M |
| BYOK key: set, clear | 2 routes (tts:config:write) | M (W: secret) | M (W: secret) |
| lexicon: list, create, update, delete | 4 routes (tts:config:read, write) | M | M |
| voices: list, import assignments | 2 routes (tts:voice:read, tts:config:write) | M | M |
| per-viewer voice (mod-set): get, set, clear | 3 routes (tts:voice:read, tts:uservoice:write) | S `tts_set_voice`, `tts_clear_voice` (set and clear; get M) | M |
| own voice (viewer sets own): get, set, clear | 3 routes, key (none) | D (same actions act on `target`? not read) | M |
| overlay config get | `get_overlay` | M | M |
| history list | `tts_history.list` (tts:config:read) | M | M |
| name pronunciation get, set | 2 routes (tts:config:read, write) | M | M |
| platform voice defaults (admin): get, set, preview, candidates | 4 routes (platform:defaults:manage) | n/a | n/a |

#### Findings
1. **Correction (2026-11-28, section "R9 slice list" D10): script also has `tts.voice.get|set|list` direct (3 more fixed grants) and reaches all 4 TTS actions via `actions.invoke:<type>`.** What it cannot reach: playback control, queue review, config, lexicon, history (no action). Original text follows: speak is the only capability script reaches (2 grants of about 36 routes). Pipeline reaches speak plus voice assignment (4 actions). High: a script cannot pause, skip or clear the TTS queue, approve a held line, or look up a voice.
2. **Playback control is not an action.** Pause, skip and clear TTS exist in REST (4 routes) but a pipeline cannot call them (for example "skip TTS when the streamer says a word"). High.
3. **Own-voice routes carry no key** (`get_own_voice`, `set_own_voice`, `clear_own_voice`: IAM `(none)`). These are viewer self-service; a candidate for the "own data, no key" class from R6. Needs the reason written in section "R9 slice list" style. Medium.
4. **Plain speak has no REST route**: only tests (`test_voice`, `test_overlay`). A token holder or the dashboard cannot make the bot say text by TTS except the test path. Medium, `?` whether another controller exposes it (read_aloud, 2 routes).
5. **BYOK key set and clear** are secret handling. Proposed `withheld` for script and pipeline: a key must never pass through a pipeline variable or a script log. Needs R6 sign-off.
6. **One key family `tts:*`** plus the admin key `platform:defaults:manage`: clean. `tts:config:read` also guards history and pronunciation reads.
7. **Edge TTS: one voice per request** (memory note): `speakSequence` exists for multiple voices. Same capability, two shapes; check against the speak row in R7.

#### Not read
Owner services (`ITtsService`, queue, lexicon), argument names of the four actions, event classes (line queued, spoken, held, rejected), option sources (voice list could feed a dropdown from `GET tts voices`: autocomplete gap, `?`), chat built-ins (`!tts`), `read_aloud` domain, automation reach.

### widgets-overlay-sound
REST route counts (from the ledger headings): `widgets` 19, `widget_gallery` 5, `widget_preview_action` 1, `widget_test_event` 2, `overlay` 8, `overlay_drop_pack` 1, `overlay_host` 1, `overlay_images` 1, `overlay_sdk` 1, `overlay_theme` 2, `overlay_theme_color` 2, `overlay_ticket` 1, `overlay_vue_runtime` 1, `sound_clips` 9, `assets` 6, `audio_mix` 2, `platform_audio_assets` 3 = 65 routes.

Pipeline actions found (Grep of `ActionType =>` for widget, overlay, sound, audio, scene...): `widget_event` (`Widgets/PipelineActions/WidgetEventAction.cs:36`), `play_sound`, `stop_sound` (`Sound/PipelineActions/`). Also hits `scene_reserve`, `scene_release` (in `Tts/PipelineActions/`: TTS scene claim, not a widget) and 3 `obs_*` scene actions already in the obs draft. Script: 1 grant, `widget.emit` (`ScriptCapabilityBroker.cs:62`). No sound grant.

#### Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| widget CRUD, project, versions, rollback, compile, settings schema, templates, required overlays | `widgets` 19 (widget:read, write, install, compile, rollback, version:read) | M | M |
| widget emit event to a live widget | `widget_test_event.fire` (widget:write, test only), `widget_preview_action.run` (widget:write) | S `widget_event` | S `widget.emit` |
| widget gallery: list, get, submit, review, pin | 5 (anonymous reads, `gallery:review`, submit `(none)`) | M | M |
| overlay token and host plumbing: bundle, manifest, theme stylesheet and font, SDK, Vue runtime, images, drop pack, host, ticket | 12 routes, all anonymous | n/a | n/a |
| overlay data snapshots: now playing, queue, stream stats, script storage value, Spotify playback token, render template | 6 routes, anonymous (overlay token auth) | M | M |
| overlay theme colour get, update | 2 (widget:read, write) | M | M |
| sound clips: list, get, upload, update, delete, preview, stop, stream, blast radius | 9 (sounds:read, write) | D `play_sound`, `stop_sound` (play and stop only) | M |
| assets and audio mix | `assets` 6, `audio_mix` 2 (sounds:read, write) | M | M |
| platform audio assets (admin) | 3 (content:read, content:author) | n/a | n/a |

#### Findings
1. **The overlay is the one surface that hears events and shows output, and no user surface reaches its data.** The 6 snapshot routes are anonymous overlay-token reads (now playing, queue, stats, script storage). `overlay.get_script_storage_value` is a read of script storage: so script storage exists and an overlay can read it, but a script grant for it was not found (`?`). The user wants overlays to reach the full API ("i want to be able to reach the full api from code files and overlays"): this draft shows the overlay's own read set is 6 routes, fixed, with no generic call path. Not read: how the overlay SDK (`overlay_sdk.get`, `NnzWidget`) calls the API beyond these (`?`; see R9-slice-list.md).
**Script column rule (applied 2026-11-28):** `widget_event`, `play_sound` and `stop_sound` are reachable from a script through `actions.invoke:<type>` (section "R9 slice list" D10), so "No sound grant" in the header means no direct member only. An overlay reaches the same actions through the widget invoke path (same `OwnerActionService`).

2. **Widget management has 0 pipeline and 0 script entries** (19 routes). Creating or compiling a widget from a script is arguably out of scope (setup). Reads (list, get, settings schema) could feed dropdowns: autocomplete source. Not read.
3. **Sound is reachable as play and stop only.** A pipeline cannot upload or list clips to pick one by name; `play_sound` takes a name or id (arguments not read: `?`). The clip list is the dropdown source (`GET sound_clips` exists: autocomplete gap `?`). Medium.
4. **`sound_clips.get_delete_blast_radius` uses the write key** and `assets.get_delete_blast_radius` too (read-only check under `sounds:write`). Key stronger than the verb. Low, R6 item. The same shape appears in `widgets.get_widget_delete_blast_radius` (widget:write).
5. **Two sound stores:** `assets` (6 routes) and `sound_clips` (9 routes) share the key `sounds:*` and both upload, list and delete. Are they one capability with two front doors? Not read: `?`. R7 candidate for merge; R2 reverse walk will tell.
6. **`widget_test_event.fire` and `widget_preview_action.run`** are test and preview tools, while `widget_event` and `widget.emit` are the real emits. R5 should trace whether they share one emit owner (`?`).
7. **`widget_gallery.submit_gallery_item` has IAM `(none)`**: any signed-in user can submit. One of the no-key routes needing a written reason (R6).

#### Not read
Owner services (`IWidgetService`, sound and asset services), the arguments of `widget_event`, `play_sound`, `stop_sound`, `widget.emit` (grant tier not captured), events (widget saved, clip played, overlay connected) and their delivery, per-widget settings schemas as option sources, chat built-ins (`!sound`), Stream Deck reach (no prefix, so M by rule).

