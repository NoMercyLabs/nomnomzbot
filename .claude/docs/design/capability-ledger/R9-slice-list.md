# R9: capability catalogue, decisions, settled facts and slice list

Decisions taken 2026-11-28 on defaults (Stoney's rule: a decision with a recommendation is mine to take and report). Each is reversible until its slice starts. Owner words behind them are in `../owner-words.md`. The vendor gap lists are in `R3-vendor-gaps.md`, the route ledger in `R2-rest-ledger.md`, the per-domain drafts in `domains/`. No S-CAP slice is built yet (`git log --grep=S-CAP` finds none).

## Decisions
| # | decision | taken as | reason |
|---|---|---|---|
| D1 | pilot rows | `reward` and `obs.switch_scene` | both traced end to end |
| D2 | tree | about 25 domains: chat, command, timer, reward, quote, picklist, giveaway, economy, music, obs, stream, tts, sound, widget, overlay, pipeline, script, webhook, discord, platform_connection, moderation, community, viewer, billing, admin | 137 controller domains is too many to read; flow-control steps (`wait`, `break`, `set_variable`, `run_pipeline`) stay pipeline-only |
| D3 | design | option C: one capability catalogue; an action, an SDK member and a REST route are bindings of the same capability | routes outnumber actions 10 to 1 (93 of 113 REST domains have no action); the editor offers choices only through generated typings, so the catalogue carries typed literal unions for option lists |
| D4 | currency | one `economy.currency.adjust`: signed amount, optional `viewer` (default the triggering viewer), always records the actor; `grant_currency` and `deduct_currency` become presets | the actions cannot reach a viewer from a script today |
| D5 | X Live | a platform row, `not possible: vendor does not offer it` | `R3-vendor-gaps.md` |
| D6 | outside callers | no alias (his 2026-10-28 rule). Count API tokens, webhooks and Stream Deck profiles first; migrate saved scripts and pipelines with a dry run (N of M) | |
| D7 | timer firing | is an event (`timer.fired`) | every other schedule-like trigger is one |
| D8 | Discord gateway | separate hosted service in the same process first, split later if load needs | smallest step |
| D9 | permissions | one permission key per capability, no extra approval step; danger shows as a tier on the key (his 2026-10-13 rule) | |
| D10 | script reach | scripts, pipelines and overlays run as the streamer and check no per-action key (his 2026-11-29 decision); the control is who may edit (Editor, lowerable to Moderator, or one named user: `spec/roles-permissions.md`). S-CAP-SEC-1/2 are dropped | |

## Settled facts that shape the slices (read from source 2026-11-28)
- Reach: every registered pipeline action is reachable from scripts as `actions.invoke:<type>` (126 grants, no allowlist, `ScriptCapabilityBroker.ActionGate`) and runs through `OwnerActionService` under `pipelines:write`. A capability with an action has script `S` and overlay `S`; the gap is capabilities with no action (reads, setup, management). 27 more fixed script grants (`vars.read`, `chat.send`, `music.queue`, `economy.read`, `http.fetch`, and so on) are separate keys from the REST keys (`R6-join-fixed-script-grants.md`).
- Actions that read caller-supplied `user.*` variables as authority (`song_request`, `play_tts` read `user.role`, `user.bits`): the owner should build `user.*` from the acting identity and ignore caller values.
- Pickers: 53 pipeline field kinds, about 40 fed by 49 option providers. One door reaches them: REST `GET pipelines/options/{kind}`, called only by the dashboard. Scripts, overlays and the Stream Deck get no scene or voice lists. Kinds without a provider (`Text` 60 uses, `Number`, `Boolean`, `Enum`, `KeyValueMap`, `ResourceId`) are free text or a missing picker; 60 `Text` fields still need a sort into on purpose and missing picker.
- Script editor: Monaco behind `useEditorBridge` (server page `/editor/index.html`); all completion comes from the generated typings (`GET sdk/types.d.ts`), so autocomplete is exactly as complete as `SdkRuntimeSurface` and `ActionParamsTypeWriter`.
- Stream Deck: a key names a pipeline action, accepted by prefix allowlist `music_` and `obs_` only (`StreamDeckActions.cs:28`): 43 of the registered actions. The prefix list, not the 2026-10-13 rule "every action reachable from any place", decides reach today. Other families (`song_*`, `vts_`, `tts_`, ...) are a code change.
- Four entries for one idea: chat send has four implementations (REST, pipeline, script, overlay) that differ in result shape and limits; a capability needs one owner method, one input record, one key, one limiter. `music.skip` and `obs.switch_scene` already have one owner; their problems are at the edges. TTS has no `tts.speak` REST door.
- REST keys: 996 routes: 72 anonymous, 719 with an IAM key, 139 platform-policy admin routes, 66 authorize-only with no key. Of the 66, 9 in-body `AuthorizeActionAsync` calls in 6 controllers use real keys; `GET users/{userId}` and the channel-scoped routes without `[RequireAction]` (membership filter not read) stay open.
- Names diverge: 28 of 126 actions, 74 of 257 events and 8 of 42 built-in commands sit in a namespace with no REST domain of the same name (Economy, Identity, Platform flow control, Tts, Sound, Stage, CustomCode; `economy.*`, `identity.*`, `customcode.*`, `automation.*`, `customevents.*`; `!permit`, `!unpermit`, `!whitelist`, `!unwhitelist`, `!gdpr`, `!mydata`, `!forgetme`, `!voice`). The domain tree is the streamer's product area, not the controller.
- Surfaces beyond the 21 of the research plan: custom data sources (`CustomEvents/*`), direct OBS connection and bridge host, voice trigger report and listener page, public read-aloud API, public stream playlist, other anonymous controllers (`Pronouns`, `WidgetGallery`, `SoundClips`, `Assets`, `Invites`, `LiveOps`, `OverlayImages`), overlay delivery endpoints incl. `POST overlay/ticket`, federation and marketplace management, Stripe billing webhook (plumbing), OAuth relay and host entries (plumbing). No plugin loader exists. Hub methods and pushed messages were not counted.

## Slices, in order
1. **S-CAP-1: catalogue model plus the `timer` spike.** Declare the 6 timer capabilities once; generate the pipeline actions, script members and typings; show the parity test pass; stop and report.
2. **S-CAP-2: parity test in report mode.** One script, run in CI: for every capability the 8 surface cells are `same`, `not possible` with one of the 4 reasons, or `withheld` with a written reason; fail on `missing` or `?`. Report mode first (counts), fail mode per domain as each finishes.
3. **S-CAP-3: generator** for pipeline actions and script members from the catalogue.
4. **S-CAP-4: typed option unions** in the generated typings, plus the options route reachable from scripts and overlays.
5. **S-CAP-5..n: one slice per domain** in gap order: economy, obs, billing, music, discord, tts. The `tts` slice adds the missing `tts.speak` REST door.
6. **S-CAP-MIG: name migration** with a dry-run count; first step counts outside callers from the token, webhook and Stream Deck profile tables (not done). Includes renaming the 27 fixed grants onto capability keys, a join table `capability id -> REST key -> grant` with a failing check for two keys on one capability, a reason or key for each of the 66 no-key routes, and a privacy flag on secret-returning capabilities (for example `giveaway.winner.reveal_code`: strictest key, never delivered to overlay or broadcast events).
7. **S-CAP-EV: missing events** (`timer.fired`, quote edited and deleted, giveaway closed, 17 Helix and 5 EventSub gaps, 4 VTS events).
8. **S-CAP-VENDOR: one slice per vendor** (`R3-vendor-gaps.md`), each reading the vendor page for permission bits and quota: YouTube, Discord (237 REST gaps, 76 gateway events), Spotify, Kick, VTS.

Open: whether the 22 `low` and 131 `tos` script grant floors stay as extracted or fold into key tiers (needs the owner; it changes who may run scripts that call an action).
