# Research

Research papers that still feed open work. Decided and built items are cut; Stoney's words are in owner-words.md. Round 4 kept the conclusion of each paper and dropped the notes (git history holds them).

## ui-restructure-research-2026-10-11

Owner request, verbatim (Stoney, 2026-10-11): "cool, now that this research is done. i like you to do the same full deep research on restucturing and reorganizing the user interface from the ground up. all the features in the bot need to have a proper place and it must be prepared for so it can be executed in one shot without errors or contstant shuffling. i want all features to have a documented place in proper hirarchy, importance and organization by who uses it and so its ensured that everything is right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features. every viewer, mod and streamer differences all layed out. and then finally i want a verdict if kotlin multi platform still the right language and framework is for the goal of serving hundred thousands of users at once. do not leave a stone unturned and store everything you find along the way and give me a full report and plan at the end"

- "PLAN" means `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. Open slices (S-IA-*) live there, section "OWNER REQUEST 2026-10-11".
- Benchmark: `benchmarks/dashboard-ia.md`. Per-feature placement: `ui-placement-ledger-2026-10-11.md`.
- Section numbers stay, because specs cite them. Sections 1, 9, 12 and 14 are gone (KMP census, KMP verdict, KMP defects, the research checklist). The KMP app was removed on 2026-10-21; the Vue dashboard replaced it.

### 0. The answer in short

- The new layout groups pages by job: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup. Admin moves behind the profile menu. The old dashboard had 45 sidebar pages in 9 groups, grouped by kind of thing.
- "Build" puts commands, event responses, triggers, pipelines, scripts and overlays in one place (owner ask of 2026-09-08).
- A new page, "Deck", is the shenanigans board: one tap per action, live, on the phone, in a pop-out window and on a Stream Deck.
- One shell for every role. A role sees a subset. Nothing forks per role.
- The broadcaster sees 34 sidebar rows instead of 45. 8 pins per role keep the daily pages on top.
- Scale: the limit for 100,000 users at once is the server (SignalR backplane, slice S-SCALE-BACKPLANE in the PLAN), not the client language. Viewers use chat and plain HTML pages, not the dashboard.

### 2. What the owner already decided (verbatim, on disk)

Binding inputs. The new layout must satisfy each one.

- 2026-09-08T17:19:53Z: "there should be a beter organization in navigating, in the sense that all stream features and behaviors are in one place, administative features for the bots behavior from a users perspecitve close together and so on. i currently feel that there is too much juggeling required to find features related to getitng a new command working or adding a custom overlay with special actions and so on."
- 2026-09-08: "chat also needs a shield mode toggle for direct access."
- 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type."
- 2026-09-08: "the main code script edit page should not exist, this should directly be the code editor with the testing helpers inside the editor..."
- 2026-09-08: "the ui should have a font for each language..."
- 2026-10-10: "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states".
- 2026-10-10 (slice S-USER-HUB): community and moderation become one tabbed interface.
- 2026-06-23: "Use the same terminology as twitch does please so lead moderator and not super moderator."
- 2026-06-16, role order: "viewer -> sub -> vip -> mod -> super mod -> channel editor -> broadcaster, artist and staf are real roles too".
- 2026-10-11, clearance for S-IA-SPEC: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute". The plan runs; nothing is pushed until the owner is happy.
- 2026-10-11 (Commands floor question): "moderators get granted the permission to manage stream and channel behaviors". Every page that shapes stream and channel behavior has a Moderator manage floor: Live, Build, Loyalty, Music & Voice (TTS Provider tab stays Editor). Setup, Connect and People: Rules and role assignment keep their floors. A broadcaster can raise any action per channel (ChannelActionOverride, ActionDefinitionSeeder.cs:131-132).
- 2026-10-11 (four risky actions): "we will leave the risky items to the channel manager and up". Channel manager = Editor. Content labels, branded content, ads and raids stay at Editor.
- 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code". New routes replace the old outright: no alias map, no redirects, no carried-over pins. Scripts/check-no-compat.py blocks such code at commit.

Settled rules kept from `spec/frontend-ia.md` and `PRODUCT-ALIGNMENT.md`:

- One shell, gated by role. Hide a page below its read floor. Disable an action, with the reason, below its manage floor.
- Feature pages carry no connection controls. Integrations owns connections.
- The profile menu holds identity, theme, language and the switch into Admin.
- Persona order: streamer, then a moderator of many channels, then the viewer. Users see role names, never numbers.
- A consequence is shown before saving (blast radius).

### 3. The new layout

#### 3.1 The rule that places every feature

A feature goes to the group of the job the user is doing when they need it. Live: used while the stream runs. Build: made once, then the bot runs it. People: everything about a person in chat. Loyalty: what viewers earn and spend. Music & Voice: what plays and speaks. Connect: other services in or out. Setup: set once for the channel. A tie goes to the most frequent job (OBS scene switch is Live; the OBS connection is Setup, Integrations).

#### 3.2 Sidebar groups, pages and tabs

"Read" is the lowest role that sees the page. "Manage" is the lowest role that changes it.

**Home**: one page, shaped by role and stream state. Streamer: Prep (offline) and Live (on air). Moderator: Mod home. Viewer: My channels. Live layout: stream health in the header, attention inbox, top 8 Deck buttons, activity, full-height chat. Prep layout: the Stream info editor (same component as Live, Stream), schedule, checklist.

**Live**

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Chat | One channel; All my channels | Moderator | Moderator | Shield mode toggle in the header. Platform chips filter Twitch, Kick, YouTube, X. |
| Deck | Grid; Edit | Moderator | Moderator (each button has its own floor) | NEW. Section 4. |
| Stream | Info & presets; Interactions; Schedule | Moderator | Moderator (content labels, branded content, ads, raids: Editor) | Title, category, tags per platform with "All platforms". Interactions: polls, predictions, raids, ads, markers, clips, goals, hype train, charity, Guest Star. |
| OBS | Live control; Advanced | Moderator | Moderator | Connection lives in Integrations; the page shows the connect step inline. |
| VTube Studio | Hotkeys; Expressions | Moderator | Moderator | Same inline-connect pattern. |
| Analytics | Stream; Chat; Growth | Moderator | read-only | |

**Build**

| Page | Tabs or modes | Notes |
|---|---|---|
| Commands | Custom; Built-in | The 36 built-ins each have their own floor. |
| Event Responses | by event type | Absorbs Alerts. One page answers every stream event. |
| Triggers & Timers | Chat triggers; Voice triggers; Timers | |
| Pipelines | List; Editor | |
| Scripts | the editor itself | Opens straight into the code editor with file list and test helpers (owner 2026-09-08). Moderator can write scripts (ActionDefinitionSeeder.cs:174-179). |
| Overlays | Gallery; My overlays | Was "Widgets". 23 widget kinds. Each shows its OBS URL and a test button. |
| Library | Sounds; Files; Random responses; Quotes | Every picker in Build can upload inline. |
| Gallery | Templates; Bundles | Every create flow also has "Start from a template". |

All Build pages: Read and Manage = Moderator.

**People** (S-USER-HUB: one screen; sidebar children are its tabs)

| Tab | Read | Manage |
|---|---|---|
| Overview | Moderator | - |
| Queue (held messages, reports, appeals, unban requests) | Moderator | Moderator |
| Viewers (card: identity on every platform, history, notes, points, roles) | Moderator | Moderator |
| History | Moderator | read-only |
| Rules (AutoMod, blocked terms, spam defense, mass-ban opt-in) | Moderator | Lead Moderator (spam policy and AutoMod levels: Broadcaster) |
| Roles (incl. "Individual permissions") | Moderator | Broadcaster for assigning Moderator and VIP |

**Loyalty**: Channel Points (Rewards; Redemptions), Economy (Currency; Store; Savings jars; Leaderboards), Games (Games; Live sessions), Giveaways (Active; History). Moderator read and manage.

**Music & Voice**: Music (Now playing; Song requests; Settings), TTS (Live; Voices; Rules; Provider, Provider tab Editor), Media Share (Queue; Settings). Moderator read and manage.

**Connect**: Discord (Moderator read, Lead Moderator manage), Webhooks (Broadcaster, generic only), Custom Events (Moderator), Supporters (Moderator read, Broadcaster manage; owns Ko-fi), Federation (Broadcaster), API & devices (Editor read, Broadcaster manage: API tokens, Stream Deck pairing, device codes).

**Setup** (pinned to the bottom, collapsed): Integrations (Broadcaster; the one home for every credential), Features (Broadcaster), Settings (Moderator read, Broadcaster manage; 6 tabs: General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone; Billing is a seventh tab in saas mode only, and saas is RESTRICTED: you may not earn money with NomNomzBot, that right is reserved to NoMercy Labs).

**Outside the sidebar**: My data (profile menu, everyone). Admin (profile menu and Ctrl+K, platform admins only; entering swaps the whole chrome, slice S095).

Counts: the broadcaster sees 34 sidebar rows (Home 1, Live 6, Build 8, People 6, Loyalty 4, Music & Voice 3, Connect 6) plus 3 Setup rows: 37 at most, instead of 45 plus Admin. 11 old pages became tabs. 2 new pages: Deck and Gallery.

#### 3.3 Pins

Each role gets 8 default pins at the top of the sidebar, changeable, stored on the account so they follow the user.

| Role | Default pins |
|---|---|
| Broadcaster | Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music |
| Moderator | Home, Chat, People: Queue, People: Viewers, People: History, Music: Song requests, TTS, Deck |
| Lead Moderator | The Moderator pins, with People: Rules in place of TTS |
| Editor | Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat |

#### 3.4 Search (Ctrl+K)

One palette indexes pages and tabs, Deck buttons (run from the palette), commands, overlays, pipelines and scripts by name, viewers on every platform, reachable channels (switch), and Admin pages for platform admins. It respects floors and never lists what the user cannot open.

### 4. The Deck: everything on stream, one tap away

Benchmark: Streamer.bot, Firebot, SAMMI, Mix It Up and Lumia split "set up" from "use live"; SAMMI and Lumia have a button deck; no web bot has a live deck.

- A Deck button binds to one action from the existing action catalogue. No feature gets a bespoke button type. It can run a pipeline, play a sound, speak TTS, test an event response, show or hide an overlay, send chat, start a poll or prediction, raid, run an ad, place a marker, make a clip, set chat modes (incl. Shield), switch an OBS scene, fire a VTube Studio hotkey, start a game or giveaway, pause a timer, skip a song or clear the TTS queue.
- Each button carries its own floor; buttons above the role are not shown. Editing the Deck needs Moderator (owner 2026-10-11). A risky button (ban wave, raid, ad) asks for a second tap; raid and ad need Editor (owner 2026-10-11).
- A button shows live state from the event stream. The layout is stored per channel, with an optional private layout per user (one small table in BOTH migration sets).
- Shows in: Live, Deck (full grid); Home Live (first 8); phone (full-screen grid); desktop pop-out for the second monitor (replaces a TV layout); Stream Deck (plugin from `spec/stream-deck.md` D1-D8, `POST /automation/v1/invoke`); Ctrl+K.

### 5. Who sees what

- The ladder: Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster. Platform admin is a separate plane (IAM). Users see names, never numbers.
- Arc's reading: a page's view floor is the lowest read floor of its actions; its manage floor is the lowest write floor. A control is disabled below its action floor, with the reason. A higher rung holds everything a lower rung holds. Server floors stay as they are (`ActionDefinitionSeeder.cs`).
- Importance ranking (rank 1 first). Broadcaster live: Chat, Deck, Home Live, Stream Interactions, OBS, Music, People Queue, TTS Live. Broadcaster offline: Home Prep, Commands, Event Responses, Overlays, Pipelines, Library, Analytics, Integrations. Moderator: Chat (All my channels), People Queue, Viewers, History, Song requests, TTS Live, Deck, Commands (read). Lead Moderator: Moderator list plus People Rules and Discord settings. Editor: Commands, Event Responses, Overlays, Pipelines, Triggers & Timers, Library, Stream Info & presets, Loyalty. Viewer: chat commands, public commands page, song request page, points and store, games, leaderboards, Me, My data. Platform admin: the Admin plane (23 tabs).
- Viewer side: a separate shell (My channels cards; per channel Now playing, Leaderboards, Points and store, Games, Me; My data in the profile menu). Public pages that need no sign-in stay plain HTML served by the server (`/c/<login>`, song request page, leaderboard) for load and scale. A viewer never sees a moderator tool; a viewer who moderates elsewhere sees the operator shell for that channel only.

Differences by role:

| Need | Viewer | Moderator / Lead Moderator | Editor | Broadcaster |
|---|---|---|---|---|
| Chat and Shield | own chat client | yes | yes | yes |
| Deck | no | moderator buttons, edit | all, edit | all, edit |
| Stream info and interactions | no | edit, except content labels, branded content, ads, raids | edit | edit |
| Build, Scripts | public commands list | edit | edit | edit |
| People Queue, Viewers, History | own standing | yes | yes | yes |
| People Rules | no | read / edit (Lead) | edit | edit |
| People Roles | no | read | read | all |
| Loyalty | points, store, games | edit | edit | edit |
| Music & Voice | request songs, pick TTS voice | queue control and settings (not TTS Provider) | settings | settings |
| Connect | no | Discord, Custom events; Supporters read (Lead edits Discord) | Lead set plus API read | all |
| Setup | no | Settings read | Settings read | all |

### 6. Layout, platforms, migration

- Wide (840 dp and up): sidebar with groups and pins; the viewer card opens in a side panel. Medium (600 to 839 dp): icon rail; the card opens in a sheet. Phone (under 600 dp): bottom bar with 4 role-pinned items and "More" (full sidebar sheet); Deck is a full-screen grid. No TV layout.
- Platforms: Chat and People have platform chips (Twitch, Kick, YouTube, X; "All" default). A platform-specific action is disabled with the reason ("Not on Kick"), never hidden. The viewer card shows every linked platform.
- Migration (V0): new routes replace the old outright; address shape `#/c/<login>/<page>[/<tab>]`; pins start from role defaults; nobody is logged out; a test proves every page and tab in 3.2 opens at its new address; `spec/frontend-ia.md`, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` update in the same slice.
- Empty states: a feature page that needs a connection shows the connect step inline. Every create flow starts with "Start from a template" or "Start empty". A new channel gets starter commands, event responses and a starter Deck.

### 10. Benchmark lessons

Full table: `benchmarks/dashboard-ia.md`. Streamer.bot, Firebot and Mix It Up build automation as trigger and action (our Build group follows). SAMMI, Lumia and the Twitch Stream Manager have decks or Quick Actions (we add the Deck). Starter content ships in Streamer.bot, Firebot and Mix It Up (S-IA-STARTER). Twitch and YouTube keep layouts on the account (our pins and Deck layout do the same). The moderator view is a subset of the streamer view in Twitch Mod View, YouTube Live Control Room and Kick (one shell, gated by role). Web bots (Nightbot, Fossabot, StreamElements) group by feature list and have no live surface.

### 11. Conflicts this paper settles

Decision: the left side loses.

| Conflict | Settled as |
|---|---|
| S072's sidebar groups vs the owner's 2026-09-08 sentence | The new groups with Build; S-IA-SPEC replaces S072's list |
| S106 stream info page vs finding H1c (stream info on Home) | One Stream Info editor component, shown on Live, Stream and Home Prep |
| Alerts vs Event Responses | Event Responses absorbs Alerts |
| Sound Clips vs Assets | Library, tabs Sounds and Files |
| Ko-fi on Webhooks and Supporters | Supporters |
| Twitch app credentials in 3 places | Setup, Integrations only |
| My Data floor Moderator | Everyone, in the profile menu |
| "Super Mod" label | "Lead Moderator" (owner 2026-06-23) |
| Stream presets in a Home dialog | Live, Stream: Info & presets |
| Templates page vs create flows | Gallery page plus "Start from a template" in every create flow |
| S080 profile menu contents | Identity, theme, language, My data, Admin |
| OBS connection on the OBS page | Integrations, connect step inline on OBS |
| Commands manage floor | Moderator for every command (commands:write is Moderator, ActionDefinitionSeeder.cs:139) |
| 35 server actions at Editor | Moderator for stream and channel behavior actions (slice S-IA-MOD-FLOORS). Connect wiring (webhooks, egress, integrations, API tokens, EventSub) stays Editor. Content labels, branded content, ads, raids stay Editor |

### 13. The one-shot plan

Order prevents shuffling: spec and addresses land first. Open slices and status live in the PLAN. Order: S-IA-SPEC; base S-IA-ROUTES then S-IA-NAV; parallel lanes (at most 2 building) S-IA-PEOPLE (= S-USER-HUB), S-IA-LIBRARY, S-IA-TRIGGERS, S-IA-SCRIPTS, S-IA-GALLERY, S-IA-DECK, S-IA-STREAM, S-IA-MEDIA, S-IA-MOD-FLOORS, S-IA-SETUP, S-IA-GAPS; finish S-IA-PINS, S-IA-PALETTE, S-IA-ROLE-HOMES, S-IA-COMPACT, S-IA-PLATFORM, S-IA-LIVE-EVERYWHERE, S-IA-STARTER; guard S-IA-GUARD (lands with S-IA-ROUTES: fails when a page or tab has no placement-ledger row); independent S-SCALE-BACKPLANE.

## capability-parity-research-plan

Status (2026-11-28, against `master` 4106500a5): R0, R1 done. R2 pilot drafts for 5 domains. R3 first pass and vendor checks for Twitch, OBS, Spotify, Kick, YouTube, Discord, X, VTS (partly). R4 first pass counts. R5 traces for 2 capabilities. R6 settlement and no-key routes read. R7 to R9 proposal written. Waiting for Stoney's gates. Work files: `capability-ledger/`.

### 1. The request (Stoney, verbatim)

2026-11-28:

> please give me a full research plan for aligning the api, socket, eventsub, webhooks, overlay, code
> scripts and pipeline actions and SDK to expose ALL features available to a user for any method and
> origin so one action for a getter or setter is the same across all options and correctly organized
> and inventorized.

2026-11-28, follow-up:

> i want to be able to reach the full api from code files and overlays, just like the full event system.
> the same goes for the pipeline editor, everyuser surface should expose every feature we have, does
> that make sense

2026-11-28, follow-up 2:

> also expose every feature that is missing its arguments, autocompletes and dropdowns

2026-11-28: "yes, save it and run the whole job" (approval to save the plan and run R0 to R9).

Earlier decisions that still bind:

- 2026-10-13: "every action must be reachable form any place if the user desires this, that is why we have an SDK, it must all be exposed everywhere a user can create actions and reactions" (`spec/action-reach.md`).
- 2026-10-13: "why are we asking? this is just a normal IAM permission or user role" (about critical actions).
- 2026-10-28 (memory `sdk-one-catalogue-all-surfaces`): one domain-grouped catalogue feeds the script SDK, pipeline actions and the external API. Strict Discord.js-style typing. Drop the `nnz` root. Migrate saved scripts, no legacy aliases. Docs generated from source. Everything about a user is under `user`, time under `time`, widget under `widget`, reward under `reward`.

Decisions this plan applies:

- User surfaces (code files, overlays, pipeline editor, dashboard, external API, Stream Deck, chat) expose every feature, reads included. The event system is the model: a new feature appears on every surface from its one definition. A feature is limited only by permission, never by surface. "Withheld" is not allowed on a user surface. "Not possible" needs a fixed reason: wrong direction; needed context cannot exist there; would send a secret to untrusted code; vendor does not offer it. The default is expose; risk is handled by permission.
- A feature is exposed only when every argument is there, and each argument with known choices offers a dropdown (forms) or autocomplete (typed text). A bare string for such an argument is a gap.
- Surfaces that only bring data in or send it out (EventSub, ingest, webhooks) are checked for completeness in their own direction.

### 2. Goal and end result

Research only, no product change. Outputs: a machine-readable capability inventory with zero unmapped surface entries; a matrix of what each surface does; a difference list; one domain tree and naming rule; a design where one definition feeds every surface, proven on one domain; slices with a parity test and a migration plan.

### 3. Words

Capability = one thing defined once: get (read), do (change or cause), event. Surface = a way in or out (section 5). Origin = three columns: where the call starts, which platform, who calls. Plumbing = a route that is not a user feature. Same = equal on the ten R5 points.

### 4. Where it stands (counts taken 2026-11-28, size the work only; R1 replaces them)

138 controller files; 982 REST operations on 794 paths (`server/openapi/v1.json`; `/api/v1/overlay/images` is missing); 4 SignalR hubs; pipeline actions 103 by text search vs 110 measured 2026-10-13 (not resolved); 27 script grant keys (`ScriptCapabilityBroker.cs`); 20 automation API routes; about 257 domain events; 61 EventSub files; 227 application service interfaces. Overlay SDK calls, template helpers, triggers, chat built-ins, webhooks and Stream Deck keys not counted.

Earlier work to reuse: `spec/code-execution.md` (event catalog reflected from C#; says phases 1-4 built, 5-6 open; not re-checked), `spec/action-reach.md` (reach per surface, defects D1-D4, parity test, S-REACH-* slices), `spec/pipelines-commands.md` (automation API; its banner says the expose-all event stream is not built), `spec/webhooks.md`, `spec/twitch-platform.md`, `spec/stream-deck.md` (not re-read), and the working reflection code in `Infrastructure/DevPlatform/` (`EventCatalog`, `SdkReflection`, `ActionParamsTypeWriter`).

Problems seen 2026-11-28 (R0 confirms each):

- `ActionSurfaceParityTests` does not exist.
- `OwnerActionService.cs:37` still uses one constant permission, `pipelines:write` (defect D3).
- No `S-REACH-*` slice is in the execution plan; `S-AUTOMATION-EXPOSE-ALL` is (line 2791). R9 reconciles them.
- `SdkRuntimeSurface.cs` still declares `Nnz*` types (from line 45), although the 10-28 decision drops `nnz`.
- Two rules conflict: `dev-platform.md` section 3.2 says a `critical` capability is never exposed to scripts; the 10-13 rule says critical actions are normal IAM permissions everywhere. Decision: the newer owner rule wins; R6 corrects the spec.

### 5. The surfaces (columns)

1 Dashboard REST; 2 Automation REST; 3 Automation WebSocket; 4 SignalR dashboard hub; 5 overlay hub; 6 OBS relay and admin hubs; 7 Twitch EventSub; 8 other platform ingest (Kick, YouTube, X); 9 inbound webhooks and supporter providers; 10 outbound webhooks; 11 pipeline actions; 12 pipeline conditions; 13 pipeline triggers; 14 template variables and helpers; 15 script SDK; 16 widget and overlay SDK; 17 chat built-ins; 18 Stream Deck; 19 Discord interactions; 20 dashboard screens; 21 public pages and API. R0 added: 22 custom data sources, 23 direct OBS connection and bridge host, 24 voice trigger report and listener page, 25 overlay delivery and identity endpoints, 26 federation and marketplace routes. Plumbing, not columns: Stripe billing webhook, OAuth relay, host entries, minimal APIs in `Program.cs`; each carries a reason in R2.

### 6. The ledger

One row per capability, in `.claude/docs/design/capability-ledger/`, one file per domain, a script builds the readable pages. Fields: id (`domain.noun.verb`), kind, owner service, input/output, permission (IAM key, lowest role, danger tier), needs, platforms, side effects, limits, data class, surfaces (state, entry name, file and line). Per argument: name, type, required, default, limits, value kind (free text, number, yes/no, fixed list, channel resource, vendor resource, template text), option source, depends on, per-surface presence.

Surface states: same, differs, missing, not possible (fixed reason), withheld (owner decision; not allowed on a user surface).

Argument rules (6a): every accepted input is an argument or has a written reason; a fixed list or resource is never free text where a user can pick; all surfaces use one option source per kind; dropdowns show names and save stable ids; dependent choices filter and reset; large lists search and page; defined states for loading, empty, not connected, no permission, vendor down, saved item deleted; a dynamic value can still be entered; choices respect caller permission and channel; new items appear without reload. State found 2026-11-28: `PipelineActionFieldKind` has 53 kinds; `IPipelineOptionProvider` has about 40 implementing lines (kinds with no provider not checked); `ActionParamsTypeWriter.cs` types every kind except fixed enums and key-value maps as plain `string`. Check: zero arguments without a value kind; zero pickable kinds without an option source or listed gap.

### 7. Phases (each has a script-run check)

- R0 Baseline: record the commit; read every source in section 4 in full and mark each claim built, not built or changed with file and line; confirm section 4 problems and the surface list. Check: N of N sources have a verdict.
- R1 Extract every surface by script (not text search; extractors in a test project, no Roslyn): endpoint data source vs OpenAPI, hub reflection, DI registries for actions/conditions/triggers/helpers/built-ins, script SDK broker and generated types, widget SDK run in a browser engine, event reflection, EventSub and webhook registries, Stream Deck manifest, dashboard API client. Check: each count reconciled with a second method.
- R2 Capability model: pilot `reward` first (R2, R4, R5) and show Stoney before other domains; seed domains from code folders and the 10-28 examples; map every raw entry to a capability, a part, or plumbing with a reason; also walk from the user side (screens, chat commands, service interfaces); record duplicates. Check: unmapped = 0.
- R3 Vendor coverage: for Twitch Helix, EventSub, Kick, YouTube, X, Spotify, Discord, OBS WebSocket and VTube Studio read the live docs (record URL and date), list every method and event, link each to a capability or mark a gap to build, keep beta and restricted ones. Check: every vendor row linked or a gap.
- R4 Matrix: one state per capability and surface with file and line, plus the three origin columns. Check: no empty cell.
- R5 Prove "same" on ten points: service method, input names/types/defaults, validation, template handling, permission check, caller context, output shape, errors, side effects, limits. Trace each entry; where unclear run it through each surface in tests. Events: compare name, fields, privacy filtering, delivery. Check: every "same" cell names its proof.
- R6 Permission, safety, privacy (blocks the design): IAM key, role floor and danger tier per capability; identity per caller (session, script, widget, overlay link, token, Stream Deck, webhook, chat user, timer); overlay-link grant; personal data and secrets; rate limits and loop protection; tenant separation; vendor terms; resolve the 4 conflict; platform-admin vs channel capabilities. Check: zero capabilities without a key.
- R7 Names: domain tree, small fixed verb list, one rule from id to every surface name, shared types and one error list, plain labels for the pipeline editor (Stoney 2026-10-28), old-to-new name table. Gate: Stoney approves tree and names.
- R8 Design: compare A (descriptor in code, surfaces by reflection), B (hand-written adapters plus parity test), C (generic surfaces from the catalogue, typed REST routes stay and are parity-tested). Starting recommendation C (extends the reflection code and `action-reach`; no replacement of about 980 REST operations); the throwaway spike must confirm. Must answer ICommandAction fit, get capabilities in pipelines, events from one catalogue, generated types and docs, versioning, widget capability declaration, cost. Gate: Stoney approves.
- R9 Work: CI parity test (fails on a capability without a surface state, an unmapped entry, stale generated types); migration plan for saved pipelines, scripts, widgets, outbound webhooks, tokens and Stream Deck keys (saved scripts rewritten, no aliases; widget ids never change; backup, dry run, rollback; list outside callers for Stoney); vertical slices per domain added to the PLAN and reconciled with S-AUTOMATION-EXPOSE-ALL and the reach slices; generated user docs, one topic per page.

Order: R0, R1, R2 pilot with R4 and R5 on reward, Stoney sees the pilot; then R2 other domains, R4, R5, and R3 beside R2; R6 and R7 start after the pilot; R8 after R7; R9 last.

### 9. How to run it

Concurrency 2. Scripts count and compare; agents read and judge. One brief per domain, Sonnet for readers, stronger models only for R6 and R8. A script validates every ledger file. The main session re-checks a sample per domain (one wrong row re-checks the domain). Save each domain when it passes. Research is read-only on the live box. `.gitignore` ignores `.claude/`; commit ledger files with `git add -f`.

### 10. Decisions Stoney will be asked

After pilot: is the row detail right. R4: any withheld rows outside user surfaces (recommend expose, protected by permission). R6: how an overlay gets permission (the widget lists what it uses; the streamer allows it once). R7: tree and names. R8: option A, B or C (recommend C). R9: outside callers of old names.

### 12. Done means

Every extractor count equals mapped plus plumbing; every capability has a state on all surfaces and the three origin columns, a permission key, and a listed argument set with dropdown and autocomplete state; every vendor method and event is linked or a gap; every "same" has proof; Stoney approved names and design; every gap and difference has a slice or a decision.

## old-bot-pipeline-capability-analysis

Source: `C:\Projects\StoneyEagle\nomercy-bot` (read-only), 57 scripted commands, 5 rewards, 1 reward-change-handler, 1 widget and 1 hosted timer service. Written 2026-08-24; it fed `spec/pipelines-commands.md` (pipeline-tree-and-editor) and the code after it. Old-bot behavior now ships as ordinary editable pipelines built from generic blocks: `server/src/NomNomzBot.Infrastructure/Content/Commands/CommandFlowImporter.cs` turns a command spec into pick lists plus an `if` chain, and `RaidFlowSeeder.cs` seeds `!raid` from `start_raid`, `obs_switch_scene`, `send_message` and `wait`.

Conclusion: 26 behavior families across about 63 files. The about 20 "TTS bit" commands differ only in template pool and numeric ranges, so they are data, not code, and one generic action replaces all of them. Hard cases and their generic fix:

- BSOD reward: needs JSON-path extraction, weighted pick over a list variable, template string functions (length, regex-replace), computed wait durations and per-block error handling with refund. Fix the shape, not the regex: a `speak` action with a declared length-to-pacing table.
- Raid: needs `wait_until <absolute time>`, loop with per-iteration computed wait, a detached single action, and typed failure reasons instead of matching exception text. The 90 s Twitch constant is pipeline configuration data.
- Lucky Feather trio: reward-lifecycle trigger (built), a two-hop chained timer (chain `schedule_pipeline` or one persisted run with two waits), and a generic `update_reward` action.
- Voice Swap: in-memory state lost on restart is a bug class; use durable `ScheduledPipelineTask` with `DedupeKey`.
- Sus, Ratio: template arithmetic plus bucket conditions plus random pick.
- Todo, Lurk, Voice: subcommand `switch` (built) plus a per-user / per-channel list-of-records primitive and a list lookup.
- `!commands`, `!help`: read-only command-catalogue introspection.
- `!setpronoun`: raw SQL was a shortcut; use `set_viewer_data` plus validate-against-lookup-table.

Gap ledger, checked against code 2026-09-30 (numbers refer to the original 22-item list, mapped in `spec/pipelines-commands.md` section 3).

Closed (built): #1 condition tree (`PipelineStepCondition`); #2 `wait_for_event` plus `PipelineRunState`; #3 `loop` foreach; #10 reward-lifecycle trigger (EventSub `channel.channel_points_custom_reward.add/update/remove`); #11 debounce by composition (`adjust_counter` plus `if`); #13 `try` block; #14 `detached_step`; #16 templated wait; #17 `PipelineTrigger`; #18 `set_variable` placeholders; #21 `schedule_pipeline`; #22 tree shape.

Partly closed: #4 random pick (`pick_from_list`, `random.pick.*` ship; weighted or filtered pick over a runtime list does not); #15 string functions (`transform.*` ships; `length` and `regex_replace` do not).

Open (no proof of done): #5 JSON-path extraction (no `json.*` function; `foreach` cannot walk a JSON array); #6 template arithmetic (`+ - * / min max clamp`); #7 `wait_until <absolute timestamp>` (only `wait_until_raid_fires` exists); #8 list-of-records primitive (`record_add`, `record_list`, `record_update`, `record_remove`); #9 generic `update_reward` action (`ITwitchChannelPointsApi.UpdateCustomReward` exists, no pipeline action calls it); #12 typed action failure reasons (`ActionResult` has no `FailureCode`); #19 list lookup (`list_find`); #20 command-catalogue introspection (`commands.list`, `commands.describe`).

Old-bot bugs that are now requirements: string-matched "already raiding" exception text (needs #12); in-memory Voice Swap state (durable scheduling); silently swallowed alias registration in `Fight.cs` (N triggers per pipeline must be a first-class list); unchecked service resolution in BSOD that left a partial paid execution (error handling wraps the whole action sequence).

## youtube-verification-film

Owner request 2026-11-10: "would you be able to direct a movie that will satisfy the verificaiton process?
use the cursor visibly and so on?" and "i rather just use my real account".

Google verifies a sensitive scope only when a demo video shows the app using it (support.google.com/cloud/answer/13464321). Status: written from the code on 2026-11-10; nobody ran the shots yet. Run each once without recording before the real take.

Scopes to submit (five; remove `youtubepartner` and `youtube.upload` from the Google project, since `youtube` already allows upload):

| Scope | Asked at | Feature that shows it |
| --- | --- | --- |
| `youtube` | Connect | Clips tab: upload a clip. Music: playlists and ratings |
| `youtube.force-ssl` | Connect | Chat: send, delete a message, ban a viewer |
| `youtube.readonly` | "See your YouTube analytics" | Analytics, YouTube tab |
| `yt-analytics-monetary.readonly` | same | Analytics, YouTube tab: views, watch time, revenue |
| `youtube.channel-memberships.creator` | "See your channel members" | People, YouTube members tab; Supporters tile |

Only the owner can ask Google for `members.list` access (form linked on that API page). Without it the members tab shows "The bot may not read your YouTube members yet" and shot 5 cannot show a list.

Before recording: dashboard and Google account in English; a real channel with memberships and Partner Program (or shots 4 and 5 show only "not available"); disconnect YouTube first; keep the address bar (dev.nomnomz.bot) and app name in view; show the whole consent list, scrolled slowly; one take at 1080p with visible cursor, no cuts inside a shot; a VOD cut to the shots, uploaded unlisted, is fine. Move slowly and pause two seconds on each button.

Shots: 1 app and sign-in (20 s). 2 Settings, Connected services, YouTube Connect, consent screen, Continue, row says connected (60 s; scopes `youtube`, `youtube.force-ssl`). 3 live Chat: send a message, delete a YouTube message, then Stream, Clips: Upload to YouTube, open the video (90 s). 4 YouTube row Details, "See your YouTube analytics", consent, Analytics YouTube tab, 90-day range (60 s). 5 "See your channel members", consent, People YouTube members tab, Supporters tile (60 s). 6 Disconnect and confirm (20 s).

Text for Google (scope justification, 947 characters): NomNomzBot is a chat bot and dashboard for live streamers who connect their own YouTube channel. `youtube.force-ssl`: read live chat, answer commands, delete messages or ban users when the streamer, a moderator or the streamer's rules ask. `youtube`: upload the streamer's own clips and manage playlists and ratings for song requests. `youtube.readonly` and `yt-analytics-monetary.readonly`: the Analytics page shows the streamer's daily views, watch time, subscriber changes and estimated revenue. `youtube.channel-memberships.creator`: list the streamer's own members with level and join date for member rewards and commands. Each permission is asked only when the streamer turns that feature on. Data is shown only to the streamer and moderators and never sold or shared.

After the film: put the unlisted link in the "Demo video" field; the privacy policy at `https://dev.nomnomz.bot/privacy-policy` already names the Google data; if Google asks for one more scope shot, add it as shot 7 here first.

## youtube-without-oauth-or-key

Decision: keyless YouTube music, built (`YouTubeMusicProvider.WorksWithoutConnectionAsync` returns true, `server/src/NomNomzBot.Infrastructure/Music/YouTubeMusicProvider.cs:150`). Stoney's words are in `owner-words.md` (2026-10-17).

- Keyless goes first, because every Data API call counts against the bot owner's one Google Cloud project (10,000 units a day; `search.list` 100, `videos.list` 1). The key is only a fallback for the 1-unit `videos.list` lookup. Search never uses the Data API. OAuth is only for the streamer's own playlists.
- A pasted link gives the video id; title and channel come from oEmbed; length from the public player data (the Audio widget reports the real length on load and wins). Word search uses YouTube's public web search. A keyless failure is a typed message, never "not connected".
- Music only: keyless checks the player data category "Music"; the key fallback checks `categoryId` 10. The channel setting `YouTubeMusicCategoryOnly` (default on) decides: on, an upload must be in the Music category or from a "- Topic" artist channel (`music.youtube.com` always passes); off, any on-demand video is admitted. The provider only tags `TrackInfo.IsMusicCategory`; `MusicService` applies the setting. Playback is the Audio widget's YouTube player.

## owner-questions-2026-09-30

Product or policy choices held back from the realignment. Each line is a recommended answer. Nothing here is confirmed by Stoney yet. Answer by number; an answered line is deleted and applied where it belongs.

1. Sleak wording in CLAUDE.md: attribute "one primary action per group" to the project and add section eyebrows as Sleak's third core rule. Decide the disabled-button policy separately.
2. "No NoMercyBot left in code": add a carve-out for references to the OLD bot as an import source (`%LOCALAPPDATA%\NoMercyBot`) or history.
3. aitm vs Grimora: confirm which one is in use now. If Grimora replaced aitm, rewrite the HARD aitm memory first.
4. Team & Track section in CLAUDE.md: keep it (resume-later rule, D7 annotation already marks it suspended).
5. CI and local test policy: newest memory wins. Per commit `slice-check`; `verify-tree` at checkpoints; push validated batches in the background; fix red at once. Rewrite the CLAUDE.md CI Gate, watch-ci, build-server and EXECUTION-PROMPT to match.
6. Commit sign-off (`-s`): keep the rule and enforce it with a `.githooks/` hook plus a CLAUDE.md line.
7. License header on EF migrations: exempt generated migrations (IDE0073 none for the Migrations folders).
8. Portable hooks: make scoped-rules checks `$CLAUDE_PROJECT_DIR`-relative, untrack `settings.local.json`, ship `.claude/settings.json`.
9. PRODUCT-ALIGNMENT D3 wording: reword "later announcement-target feature" to "not in scope; tracker idea" (D9 forbids deferred framing).
10. LeadModerator: confirm "Lead Moderator" as the display name everywhere (ladder Moderator < LeadModerator < Editor < Broadcaster), add the glossary row, run S-LEADMOD-APP-RENAME for the remaining "Super Mod" text (`SHORTCOMINGS-EXECUTION-PLAN.md:1148`, `benchmarks/dashboard-ia.md:45`).
11. Database schema: extendable ("design baseline; code is truth for built tables"), with an Implementation status table. `2026-06-16-database-schema.md:3` still says LOCKED.
12. Data access: bless `IApplicationDbContext` for services; add one slice for the 16 controllers.
13. `docs/bot-capabilities.md`: retire it (git rm, point at FEATURES.md).
14. Channel model (D1): fix the `Channel.cs` comment now; add a slice to drop `Channel.Provider`/`ExternalChannelId` after S019.
15. jsonb: bless the `ProviderCompatibilityExtensions` shim; drop the ban.
16. Legacy tables still mapped: keep/fold/drop per table; retire only `ChannelSubscription` and `Permission` now.
17. Song-request target model: hybrid. Bump band plus `PerStreamLimit`; the sequencer goes to the tracker as an idea.
18. YouTube song requests without a player: refuse until a player exists, then build the IFrame driver as its own slice.
19. Trust scoring: adopt shipped editable `TrustPolicy` weights and one subscriber key.
20. Music action floors: align the docs to the seeds (per 609ae0fc2).
21. Platform-authored "system" widget initiative: delete it (shipped is per-channel copy plus reset-to-default).
22. D9 deferred framing in plan, ROADMAP, commands-pipelines (Cronos, channel.views, economy tokens), event-store 9.1, discord tiered ping, federation reserved handlers, gdpr-crypto, scaling-qos 8.3, chat-decoration 7TV live sync, frontend "mobile later", deployment-distribution SaaS phases 2-3, frontend-ia Templates page: decide each as recommended; global search becomes a tracker idea.
23. Backend libraries: bless the shipped stack (Serilog, xunit 2, Newtonsoft), swap FluentAssertions for AwesomeAssertions, delete dead FluentValidation and Mapster references.
24. Unbuilt infrastructure (HybridCache, OTel, MessagePack backplane, KMS, Garnet, DistributedLock, Cronos, Testcontainers, OpenIddict, DataProtection key ring): mark "not built by decision"; pin StackExchange.Redis explicitly.
25. Error contract: keep the `{status, message, code, args}` envelope; drop RFC 9457 wording.
26. GDPR erasure: implement hashing of platform user ids, with the moderation carve-out (`ErasureService` keeps `TwitchUserId`/`ProviderUserId`).
27. Retention wording: reword "nothing is removed on a timer" (telemetry is pruned).
28. Channel deletion after 30 days: reword the "unrecoverable" dialog now; decide the purge job together with erasure.
29. Lawful basis for D4 free viewer accounts: consent plus contract via ToS.
30. Token custody: fix the web wording now; build OS-keychain custody for desktop as a slice if a desktop client returns.
31. D12 impersonation on self-host: amend D12 to the shipped rule (not mode-gated, gated by `user:impersonate`).
32. Work queue: `SHORTCOMINGS-EXECUTION-PLAN.md` is the single queue. ROADMAP = unsliced owner-confirm items. HISTORICAL banners on the old build order and the 2026-08-22 audit. Order: open runtime/security, stream-facing, admin + authoring, the rest.
33. Postgres row-level security: drop it; add an arch test that confines `IgnoreQueryFilters`.
34. Onboarding spec: rewrite to the as-built `/system/setup` wizard.
35. Pipeline triggers, `wait_for_event`, limits: adopt shipped semantics plus a `MaxTotalActions` slice.
36. Template grammar: single brace is final (`FunCommandPresets` still uses `{{user.name}}`).
37. Commands-pipelines: build `CommandUsage` writes plus regex hardening; drop the 8 unbuilt events.
38. Per-platform targets (D1): define the model in S032 and label docs "Twitch path only" until then.
39. Webhook gaps: rewrite dedupe/retry to as-built; build the taint bag and per-endpoint limits.
40. Who may author code scripts: restore Broadcaster plus permit (seed says Moderator, not grantable).
41. Sandbox hardening (worker process, metering, fetch allowlist, PII allowlist, Wasmtime on SaaS): queue the first three now.
42. Script language: plain JS plus `.d.ts` (executor is JS-only; `Language` defaults to "typescript").
43. Moderation spec: rewrite to as-built.
44. Numeric role levels in request DTOs: replace with names, starting with `ChatFilterDto`.
45. `AppSetting` table: drop it (three specs depend on a table that does not exist).
46. Realtime audience routing and the clock ban: class groups plus a user-lane slice; soften the clock rule.
47. Stream tools: build `set_stream_metadata` as a slice; delete presets, scheduled changes and extensions.
48. TTS: fix the `[Range(1,500)]` cap, drop the audio store, re-key `UserTtsVoice` in Phase 5.
49. Design system: update the spec to shipped; delete the Figma reference note (done).
50. Widgets: document shipped catalogue and surfaces; delete link auto-embed.
51. Discord triggers `new_clip`, `schedule`, `milestone` have no producer: label them in the UI now, build in S056.
52. Event-store unbuilt interfaces (replay, snapshot, shred-linker, idempotency): delete them.
53. Federation inbound route and OpenIddict issuer: out of scope (D8).
54. Live-ops mirror: cut it; add 4 pipeline actions.
55. Spam defence: document shipped; queue replay preview.
56. Stripe metered usage reporting (no-op): delete it for now.
57. EventSub SaaS webhook transport: delete the design (conduit is WebSocket-based, opt-in).
58. Fulfil/refund redemptions: gate the routes with the `reward:redemption:*` keys (routes use `reward:manage` today).
59. Scaling-qos sections 2-5 and 7: cut to tracker ideas.
60. OBS replay buffer and virtual cam floor: change D6 to match `obs:control` (Moderator).
61. Community/dashboard: fix the failing-followers degrade (empty list, 0 count) only; no service layer.
62. Frontend IA: update the spec; merge Alerts into Event Responses.
63. Dev platform editor: vendor Monaco same-origin; cut phases 5-6 to ideas.
64. Live-games startup widget check: delete the sentence (D5 art-gated games).
65. Stream Deck pairing: add D9 (device flow) to `stream-deck.md` and supersede D7.
66. Widget SDK: rewrite the spec to shipped `window.NomNomz`; types from `EventCatalog`.
67. Custom events in the catalog: one `custom.data` entry; Moderator write floor.
68. Backend taxonomy: bless `Contracts/<area>` and `Common`; add a namespace = folder check.
69. Pronouns: proportionate consent, cache fix, document the seeder.
70. Media share: expose `subOnly` plus the tier cap.
71. Sound clips: document shipped; add a write-expensive upload rate limit.
72. Engagement: rename the legacy `ViewerTwitchUserId` columns; always upsert state while triggers are off.
73. Deploy path: CI calls `switchover.ps1`; `ship.ps1` = sync plus verify.
74. Live overlay token: rotate `Channel.OverlayToken` at a quiet moment (every OBS source using the old URL must be updated). Stoney picks the timing.
75. wolfwave song-request code: get the grant in writing and check licence compatibility first; ideas only until then.
76. Drop game mechanic: skill-based timing instead of pure RNG.
77. Historical docs: delete the workflow doc (move its DoD into dispatch-a-builder); label saas-flow sections 1-2 TARGET; keep the two frontend history docs.

## user-flow-behavioral-spec-2026-10-03

Binding input for the **UF** slices in `SHORTCOMINGS-EXECUTION-PLAN.md` (`S-UF-*`). Behavior only. Researched from source at `cffd5d7b2`, 2026-10-03; re-checked against `22072b7b3` when the slices were planned. Each item has an ID (F first run, N navigation, H home, A authoring, O overlays, M moderation, I integrations, V viewers, T TTS, X cross-cutting) and principle codes P1-P12. The "today" lines were dropped in round 4; they described the removed KMP app, so re-check each item against the Vue page before building. Details such as pixel layout were not verified.

NomNomzBot serves four people in four states of mind with one calm interface: a streamer preparing, a streamer performing (1 to 2 second glances), a moderator under pressure, and a viewer in chat. The five changes that matter most:

1. End setup on proof: the first run ends with the bot answering `!ping` in the streamer's chat, confirmed on screen, within 2 minutes (F3).
2. Give Home a live mode (H1).
3. Never lose work or points silently (A1, V4).
4. Undo instead of confirm, by the safety ladder (X2).
5. Answer every viewer briefly, without flooding chat (V1 to V6).

Principles: P1 mode matching (prep and live layouts); P2 time to first value (the bot answers in the streamer's chat within 2 minutes); P3 defaults are decisions; P4 recognition over recall (pick from lists); P5 preview before commit; P6 undo over confirm; P7 feedback where the eye is (within 1 s, nothing succeeds or fails silently); P8 progressive disclosure; P9 targets for stress (large, keyboard-reachable, never hover-only); P10 signal over noise; P11 be seen, be fair; P12 familiar conventions (`!commands`, `{user}` variables, `!sr`).

### First run

- F1 (P3). After the first sign-in show "What do you want to do?" with three cards: Run the bot on my channel (installs the bot), Moderate a channel (lists channels the user moderates that have the bot), Manage my viewer profile (viewer home, F8). Pre-select Moderate when the user already moderates a channel with the bot, else Run the bot. Only "Run the bot" creates a channel, subscribes EventSub and seeds defaults. Changeable later from the profile menu ("Add the bot to my channel"). Cause: any login without an owned channel created and onboarded one (`AuthService.cs:375-397`).
- F2 (P3, P2). Self-host wizard keeps two steps: (1) Twitch app, with "Use the shared NomNomzBot app (recommended)" pre-selected and "Use my own Twitch app" collapsed (numbered steps, exact redirect URL with Copy); (2) sign in as the streamer, which creates the channel. Bot account moves to F4; Spotify, Discord and YouTube move to the Get started checklist and Integrations; prefix `!`; language and timezone from the browser, editable in Settings (dropdown, searchable picker). Wizard progress is saved on the server after every step; a reload resumes with typed values; `onboardingComplete` becomes true only after step 2 succeeds.
- F3 (P2, P7). The last onboarding screen is "Your bot is in your chat", with live status from the hub (no polling): a row per platform ("Joining chat...", "In chat", "Moderator" or "Not a moderator yet"). If not a moderator, show `/mod nomnomzbot` with Copy and the reason ("Moderators aren't slowed down by Twitch's chat limits"); the row turns green when the mod grant is seen. Primary button "Say hi in chat" (bot types "NomNomzBot is here. Try !commands", editable, shown in an embedded chat); then "Now type !ping in your chat" and "It works. The bot answered in 0.4 s." with real latency. Then "Set up alerts" (primary, F5) and "Go to dashboard". Skippable with "I'll do this later" (Get started step 2 stays not done). Done when a new SaaS streamer reaches a confirmed `!ping` within 2 minutes of the first click.
- F4 (P3, P5). The bot account is optional. Until one is connected the bot types as the streamer's account with the D5 line prefix `*` (default). Offer the bot account as an optional Get started step and in Integrations, shown as two rendered chat lines ("Stoney_Eagle: * Thanks for the follow, Ana!" vs "NomNomzBot: Thanks for the follow, Ana!"). Both sign-ins use `force_verify=true` (cause: `forceVerify: false`, `AuthService.cs:172`); after each, show the returned account ("Signed in as NoMercyBot_. Is this your bot account?" Yes / Use a different account); refuse a bot sign-in that returns the streamer's own account. Bot sign-in instructions say to use twitch.tv/activate in a private window.
- F5 (P2, P3). Keep core alert chat lines on, and show them by name on the "Set up alerts" screen after F3, each with its own toggle and rendered line. Offer pre-checked "Welcome first-time chatters" and "Celebrate watch streaks"; returning-chatter greetings stay unchecked. Overlay output and sounds stay off until the alert overlay is added (Get started step 3). Seed music commands (`!sr`, `!skip`, `!queue`, `!volume`, `!song`; cause `DefaultCommandsSeeder.cs:47,90`) disabled; when the first music provider connects, prompt "Turn on song requests?" (Turn on / Not now). Seeded fun presets (`!8ball`, `!hug`) stay enabled, tagged "Starter", and do not count as the user's own commands for the checklist. Cause of silent defaults: `PlatformEventResponseDefaultsSeeder.cs:29-48`, `EventResponseDefaultsSeeder.cs:85-88`.
- F6 (P4). Toggling a feature that lacks a Twitch scope opens an inline step ("Channel points needs permission to read and manage your rewards on Twitch." with "Allow on Twitch"); after the grant the toggle completes; cancel leaves it off. Scope strings go behind "Technical details". One Permissions view (in Settings); the other three places link to it.
- F7 (P7). Honest sign-in errors: server unreachable ("Can't reach your bot server at ..." with Retry, Sign out, and on desktop Use a different server); encryption key changed ("Your bot's saved sign-ins were reset because its encryption key changed." Reconnect Twitch, then bot account); device code expired ("That code expired after 10 minutes." Get a new code); device code denied ("Twitch says access was declined." Try again). A returning user with a valid session sees the shell at once with skeletons, no minimum splash (was 1.2 s). The Backend URL field shows only in the desktop app.
- F8 (P11). Viewer home lists every channel on this instance where the viewer has history, one card each (balance with currency name, watch streak, leaderboard rank, current song request), then cross-channel settings (TTS voice, pronouns, linked platforms, data and privacy). No history: "Chat in any channel that uses NomNomzBot and it will show up here" with live channels. Cause: Participant home called a Moderator-only stats endpoint and showed the 403 text.

### Dashboard home and navigation

- N1 (P8). Add a Pinned group (at most 8; per-role defaults as in section 3.3 of the restructure paper, pin and unpin in the right-click and overflow menus, saved per user per channel). Regroup by job (Chat, Stream, Automate; Moderation, Loyalty, Audio, Community, Setup stay). Merge "Alerts & Events" into Event Responses as an "On-stream alerts" filter chip. Every group starts collapsed except Pinned and the active page's group; expanded state saved per user; Setup opens in one click; no two pages share an icon. Done when a fresh broadcaster sees at most 8 pinned items plus collapsed headers above the fold at 1080 px, and a moderator never sees Followers, Subscribers or Donations tiles. (The restructure paper's new layout supersedes the group names.)
- N2 (P4, P9). Ctrl+K / Cmd+K palette from any page and a sidebar search field. Searches pages, actions, viewers, commands and channels. Actions take inline arguments (`timeout <name> 10m`, `ban <name>`, `title <text>`, `ad 60`, `clip`, `marker`, `skip song`, `raid <channel>`). Empty query lists the last 5 used. Rows show their shortcut. An action above the user's role is listed greyed with "Needs Editor". Done when every live action in the H3 table runs from the palette without the mouse.
- N3 (P7, P10). Numeric badges on Queue (M6) and Song Requests, from the same live push. Neutral grey while the oldest item is under 60 s, accent after. A collapsed group shows the sum of its children.
- N4 (P8, P9). Channel switcher: live channels first (by viewers), then alphabetical; search field above 5 channels; Ctrl+1 to Ctrl+9 jump; switching keeps the sidebar and current page with a content skeleton (if the target lacks the page, open Dashboard with toast "Commands isn't available on <channel>"); header dot red live, grey offline, from `StreamStatusChanged`; channel in the URL `#/c/<channel-login>/<page>`; remove the duplicate identity block at the sidebar bottom (profile menu moves into the channel header dropdown).
- N5 (P7). No silent route fallback: render the requested page title with "You need Editor or higher to open Pipelines. Ask the broadcaster for access." and "Back to Dashboard". Browser Back on the first shell page shows "Press Back again to sign out" for 3 s instead of signing out.
- H1 (P1). Home renders Prep or Live and swaps within 2 s of the stream state change (150 ms crossfade, no reload). Live layout: (1) Live strip: LIVE pill, uptime ticking client-side, concurrent viewers with a 5-minute delta, a chip per live platform with its count, next-ad countdown ("Ad in 4:12") with Snooze (`nextAdAt` is loaded but never rendered); (2) "Needs you now" attention inbox when non-empty; (3) Live actions row: Mark moment, Clip, Poll, Prediction, Run ad, Raid, Edit title with keys M, C, P, R, A, D, T; (4) active poll or prediction with live bars, time left and End; (5) two columns: live activity feed (push, identical consecutive events collapsed, time of day) and Now playing with Skip plus top commands; (6) one quiet "This stream so far" row (followers, subs, bits, chatters). Prep layout: (1) "Ready to go live" computed checklist, each failing row with a one-click Fix (bot in chat per platform, every enabled overlay loaded by OBS in the last 24 h from the widget heartbeat, Spotify/Discord/TTS healthy, title and category set, bot token valid); (2) Next stream: title, category, tags in place plus up to 5 saved presets; (3) last stream recap (duration, peak viewers, followers, subs, clips, top 5 chatters, top command); (4) Get started while unfinished. Done when going live switches the layout within 2 s with no reload, uptime ticks, viewers update at least every 60 s, and nothing above the fold needs more than 5 words to act on.
- H2 (P2, P3). Get started card with 5 steps and a progress bar starting at 1 of 5: signed in; see the bot answer in your chat (F3); add your alert overlay to OBS; turn on a follow alert; make your first custom command (starters do not count). Each deep-links to the control and completes from real state. "Build a pipeline" leaves the list. "Hide for now" hides for 7 days; it disappears at 5 of 5 after "You're set up".
- H3 (P6, P9). Hide actions the role cannot perform; show live-only actions only while live. Safety per action: Edit title inline result (dialog open until Twitch and Kick confirm, "Title updated on Twitch, Kick", errors inside the dialog with Retry); Mark moment and Clip none (toast carries the clip link with Copy); Start poll or prediction none; End poll delayed send 5 s with Undo; Cancel prediction confirm with real numbers ("Refund 12,400 points to 37 viewers?", button "Refund and cancel"); Run ad delayed send, length defaults to last used; Raid none, countdown in the Live strip with Cancel raid. Raid search accepts any channel by name and first lists live followed channels by viewers. Tags become chips with autocomplete.
- H4 (P10). One shared attention store feeds sidebar and Home; a dismiss updates both. Severities: Critical (only while live: bot out of chat on any platform, enabled overlay disconnected, bot token dead; toast stays until dismissed, optional sound off by default); Action (held AutoMod, queues past 60 s: badge and inbox row); Info (integration needs reconnecting while offline, update available: inbox row only). The Reauth dialog is not a blocking modal while live: it becomes a Critical item with "Reconnect Twitch"; offline the modal stays.
- H5 (P1, P8). Users below Editor on the active channel get Mod home: (1) Live now: every moderated live channel with viewers, held AutoMod count, queue count, Open chat; (2) the active channel's held messages and queues; (3) their last 10 mod actions across channels with Undo where allowed. The hub stays subscribed to queue counts for every live moderated channel.

### Commands, event responses and pipelines

- A1 (P5, P6, P7). One editor contract for all authoring editors (Commands, Event Responses, Alerts, Chat Triggers, Timers, Random Responses, Quotes): one filled primary button bottom right ("Create command" / "Save changes"); the editor stays open until the server answers (spinner, read-only form; success toast "Command !socials created · Undo"; failure keeps input with an error above the button and "Try again"); leaving a changed form (scrim click, Escape, Back, sidebar) asks "Discard your changes to !socials?" (Keep editing primary / Discard); a disabled primary says why in one muted line; errors appear after the user leaves a field; delete runs at once with a 10 s Undo toast, and if anything depends on the item the existing blast-radius dialog lists dependents first (merge the two duplicate `BlastRadiusLoadState` types); same words everywhere ("Who can use it", "Pipeline"). Done when a test that fails the save leaves every editor open with input intact and a scrim click on a changed form always prompts.
- A2 (P5). Every field that produces a chat line gets a "Chat will see" preview under it: rendered by the bot's own resolver with sample data (a real recent chatter, else "Ana"; sample args; real uptime, game, follower count), the D5 prefix and tone with the sending account ("NomNomzBot:" or "Stoney_Eagle: *"), a split note above 500 characters ("Sends as 2 messages"), every random variant stacked ("1 of 3"), unknown variables underlined red with "Did you mean {user}?" and a one-click fix, and a "Send test to chat" button (prefixed "[test]", no save). Done when no editor can save an unknown variable without a visible warning.
- A3 (P4). Typing `{` opens an autocomplete at the cursor listing only variables valid in that context (name, meaning, sample). A visible "Insert variable" button beside every template field (each random-response row and timer message row) inserts at the cursor with smart spacing. Correct every `{{ }}` help string to single braces (the resolver only reads single braces, `TemplateResolver.cs:1377`; help strings S:2970, 3064, 5005, 5007, 5017, 5195). One picker serves Commands, Event Responses, Chat Triggers, Timers, Random Responses and pipeline step fields; retire the hard-coded label.
- A4 (P3, P8). Command form order: Command (prefix as fixed adornment), Response (A2 preview and "One reply / Pick one at random"), one row with "Who can use it" (default Everyone) and "Cooldown" (default 5 s per viewer, 0 s channel), "More options" collapsed (aliases, prefix override, match mode and pattern, channel-wide cooldown, enabled on create). The type choice leaves the top; under Response "Needs logic, sounds or overlays? Turn this into a pipeline." creates a pipeline whose first step sends the written text, binds it, and opens it. "Run a code script instead" sits in More options. Aliases get the same collision check as names. The empty page shows 6 starter cards (`!socials`, `!discord`, `!schedule`, `!lurk`, `!so`, `!rules`) opening pre-filled; a search with no result offers "Create !xyz".
- A5 (P4, P8). Remove the Alerts page; Event Responses carries the "On-stream alerts" filter. Each row is one plain sentence ("When someone follows"), with output chips (Chat, Overlay, Sound, TTS, Pipeline; off ones outlined) and last-fired time. No raw event keys in the UI. Test fires a sample through the real path; the chat line goes to the A2 preview only unless "Also send to chat" is picked; the overlay test goes only to the alert widget.
- A6 (P5, P7). Each trigger and timer form shows a live one-sentence summary ("Every 30 minutes, if at least 5 chat messages arrived since the last one, the bot types one of 3 messages in order."). The pipeline option is always visible, with "Create a pipeline" inline when there are none. Out-of-range interval shows "Pick between 1 and 1,440 minutes". The edit form shows a skeleton until the detail loads. Each timer row shows its next fire ("Next in 12 min" or "Waiting for 3 more chat messages").
- A7 (P5, P6). "New pipeline" opens a picker with 6 templates ("Shoutout when a raid arrives", "Sound and chat line on a reward", "Welcome first-time chatters", "Song request with a cost", "Timed giveaway reminder", "Clip on a command") plus Blank, then opens the editor. One save level: step dialogs "Apply" to the draft; header shows an "Unsaved changes" chip and one "Save pipeline" button; the draft persists in local storage ("Restore your unsaved draft from 21:14?"). Removing a block is immediate with an Undo toast; Ctrl+Z and Ctrl+Shift+Z step through the draft history. Test runs the draft on screen with a generated form of the trigger's variables, showing chat lines in A2 style then each effect with timing. A concurrent save shows "Ana saved a newer version ... 1 min ago" with Load theirs / Keep mine. One "Add step" button opens a searchable palette grouped Chat, Media, Moderation, Economy, Integrations, Logic (If, Switch, Loop, Random, Try).
- A8. Code Scripts copy says JavaScript (not Lua; it runs on Jint) and new scripts start from a template picker ("Reply with a random fact", "Call a web API", "Keep a counter"). Rename "Pick Lists" to "Random Responses" everywhere (the token `{list.pick.<name>}` stays). Quotes: Game is a category picker defaulting to the current game, with the `!quote` line previewed through A2.

### Overlays and OBS

- O1 (P2, P7). After Install, an "Add to OBS" panel opens on the new widget: with an OBS connection, a primary "Add to my current scene" creating the browser source through obs-websocket `CreateInput` at the widget's declared size, named "NomNomzBot · Follow alert"; otherwise the URL with Copy, the size, and three numbered steps in OBS's words. Always a live line "Waiting for OBS to load this widget..." turning into "Loaded in OBS" from the presence signal, then "Send a test alert" becomes primary. The panel closes only when the user closes it. Get started step 3 completes on the first presence signal.
- O2 (P4, P8). Overlays gets an "OBS sources" panel at the top listing every browser source the channel needs (each enabled widget, the TTS overlay, the OBS bridge if on) with status ("Loaded in OBS 2 min ago", "Never loaded"), Copy, and "Add to scene" with an OBS connection. The TTS and OBS pages link here.
- O3 (P6). Channel-wide "Rotate token" also keeps the old token valid for 15 minutes (cause: immediate swap, `ChannelService.cs:697-716`), then shows the OBS sources panel in update mode with a countdown ("Old URLs stop working in 14:32") and per-row "Updated"; with an OBS connection a primary "Update all sources in OBS" rewrites URLs via `SetInputSettings`. The confirm states the count ("Rotate the token for all 7 OBS sources?").
- O4 (P8). A widget row shows name, status chip (Loaded in OBS / Not in OBS), enable toggle, Test and Configure; everything else in an overflow menu. Configure opens a form generated from the widget's declared settings for every widget, gallery ones included; Edit code only through "Clone to edit". Words: Overlays (page), widget (item), "Add widget". Test alerts use a real recent viewer's name and plausible numbers.
- O5 (P8, P6). OBS page tabs: Connection (default until connected), Live control (scenes, stream and record, audio mixer, studio mode), Advanced (filters, source actions, hotkeys, screenshot, raw and vendor requests). "Stop streaming" confirms with the real consequence ("End the stream for 1,234 viewers?", button "End stream"); "Stop recording" uses the 5 s delayed send with Undo; "Rotate bridge token" gets the O3 grace and update flow. The connection hint shows the OBS menu path as numbered steps; the password field has a Paste button.

### Moderation and live-stream flows

- M1 (P4, P9). Clicking any username (Chat, Multi-Chat, queue row, mod log, activity feed) opens a user card side panel beside the running chat: display name, pronouns and linked platform icons; account age, follow age, first seen, messages, watch streak; standing, trust and heat as named levels (never numbers); shared mod notes from one store (merging today's two, ledger L193) with author and date; last 10 messages; mod history with who, why, when; actions Timeout (presets 1 m, 10 m, 1 h, 1 d plus custom), Ban, Warn, Add note, Unban or Remove timeout. Warnings and notes work for anyone. Done when every number is reachable without leaving the chat page.
- M2 (P9). Hover or focus on a chat line shows Delete, Timeout and Ban icons beside the "..." button. The Timeout dropdown lists presets; a single click uses the channel default (10 m unless changed in Enforcement Rules). Keyboard mode: J/K select (pauses auto-scroll), D delete, T timeout presets (1 to 4), B ban, W warn, U user card, Escape returns to live, ? lists shortcuts. Reason chips (Spam, Bot, Harassment, Hate, Off-topic) fill the reason.
- M3 (P9). Auto-scroll pauses while the pointer is over the feed, the user scrolled up, a menu or card is open, or keyboard mode has a selection. A pill shows "27 new messages" and resumes on click; auto-scroll resumes 3 s after the pointer leaves unless the user scrolled up.
- M4 (P7, P6). No feed reload after an action; the line changes in place. A deleted message becomes "Message deleted by Ana" (moderators only, original revealed on click). A timed-out or banned user's lines are muted with a tag ("Timed out 10 m by Ana · Undo", "Banned by Ana · Undo"); Undo works 10 s and runs the real inverse, then "Undone by Ana". Every other moderator sees the same tag from the hub `ModAction` push. The toast API gets an action slot.
- M5 (P6). Confirmation matches the blast radius (X2): delete, timeout, warn none; ban in this channel none with 10 s Undo; block term from a held message none with Undo ("Also blocks 3 held messages with this term"); ban across all linked platforms of one person is a default-on checkbox listing the platforms; ban in every channel I moderate needs confirm with a required reason ("Ban Ana in 14 channels?", then "Banned in 13 of 14 channels · 1 failed"); clear chat confirms; nuke needs the typed match term and a Revert for 24 hours. Moderation calls carry the platform of the line (cause: only a Twitch user id, so a Kick or YouTube line could target the wrong account).
- M6 (P10, P11). Review Queue becomes "Queue", one list of everything waiting on a human: held messages, TTS awaiting approval, media share submissions, unban requests, viewer reports, song requests flagged by trust rules. Oldest first, filter chips with counts, one row component (name opening the user card, trust and heat, age "held 2 m", expiry countdown, content, inline actions). The Home dialog renders the same rows. TTS rows show the original text with censored parts highlighted. Keys J/K, A approve, D deny, U user card. Everything updates from hub pushes. Empty says "All clear" with the last change time. A Channel filter offers "All channels I moderate".
- M7 (P9, P10). A "Chat is spiking." banner appears when the message rate passes 3 times the 10-minute stream average or more than 20 first-time chatters arrive within 1 minute, offering Shield mode, Followers-only 10 m, Slow 30 s and Dismiss (each shows its on state). A chat line menu adds "Delete all like this" (same normalized text, last 2 minutes) and "Time out everyone who sent this", each showing the count first and reporting with Undo. Ctrl+Shift+S toggles Shield mode from any page. Chat mode pills show value inline ("Slow · 30 s").
- M8 (P6). Song request moderation targets the request id, not queue position. Remove uses the 10 s Undo. Each row menu adds "Block Ana from song requests" (this stream or permanently). The requester's name opens the user card.

### Integrations, settings and configure-once pages

- I1 (P7). Each integration card shows Connected / Needs reconnecting / Not connected named for its provider, the last successful use in plain words, and a Test button doing one real harmless round trip (Spotify reads player state; Discord posts "Test from NomNomzBot" to the chosen channel and links it; TTS synthesizes "This is a test"; YouTube reads the channel name). Any provider 401 or 403 writes "Needs reconnecting" at once and raises an attention item (Critical while live if a live feature depends on it, else Info). Cause: the "expired" status is never written (ledger L10, shortcomings A2).
- I2 (P11). Chat lines answer the viewer's situation, not the owner's: broken provider gives "Song requests are paused right now." (streamer gets the I1 item); a disabled game gives "!slots isn't on in this channel." (cause: `ToneTemplateCatalog.Core.cs:281`). Owner setup copy appears only in the dashboard.
- I3 (P8, P6). Settings becomes 6 scrolling tabs: General (prefix, bot line marker D5 with a rendered line, language dropdown, timezone searchable list with detected zone first, auto-join chat); Bot voice (tone, engagement responses, streak milestones, greet cooldown); Bot account; Permissions (the F6 view); Billing; Data and danger (event journal export and import, then a red-bordered Danger zone with Leave channel, Reset configuration, Delete channel). Stream info leaves Settings (Home Prep). Appearance moves to the profile menu "On this device". Delete channel needs the typed name; Reset configuration lists counts. A tone change keeps its confirm and shows sample lines side by side. "Rebuild projections" is renamed "Rebuild statistics from history".
- I4 (P2, P5). Discord announcements in one guided flow: connect a server, pick the channel, write the go-live message with the A2 preview as an embed, "Send test post" (real post, linked), "Turn on announcements". Consent comes from the OAuth identity of whoever connected the server; no typed user id.
- I5 (P6). Bot account Disconnect, Channel Points "Take control" and Bundles "Overwrite" use the counted blast-radius dialog, naming the consequence ("The bot will type as Stoney_Eagle with the * marker until you connect another bot account.").
- I6 (P12). "Rewards" header becomes "Channel Points". The public song request link lives only on Song Requests as "Public request page" with a 15-minute grace on rotation (the page must first be served: `/sr/{token}` falls through to the dashboard, ledger L3). "Permits" becomes "Individual permissions" with grouped plain labels ("Moderation · Ban users"); remove the duplicate member-level "Grant". Features rows show a plain name and one line; `featureKey` and scopes go behind "Technical details". TTS: entering a BYOK key asks "Use this key for TTS now?" and sets mode and provider together; per-viewer voice picks by name search; moderators land on the TTS Queue tab when items wait.
- I7 (P2, P3). While the economy is off, Economy shows a three-step setup (name the currency with a live sample "1,240 Nomz"; choose how viewers earn, watch time pre-selected; choose what they spend on), then "Turn on economy"; only then do operational views appear. The currency name appears in every chat line with an amount (V5).

### Viewers in chat

- V1 (P7, P11). Every attempt ends in a short specific answer. Cooldown: "!sr is ready again in 8 s." (`GetRemainingCooldown` exists). Not allowed: "!so is for moderators." (names the lowest role; tone may decorate, never drop it). Near-miss typo: "Did you mean !socials?" only when exactly one enabled command is 1 edit away, at most once per viewer per 10 minutes. Unknown command with no near match: silence. Game off: "!slots isn't on in this channel." Bet out of range: "Bets go from 10 to 500 Nomz. You have 240." Not enough currency: "That costs 300 Nomz. You have 240." Built-in cooldowns become per viewer by default (cause: channel-wide, `ChatMessageHandler.cs:286-289`); a viewer gets at most one cooldown notice per command per window.
- V2 (P11). Accepted `!sr`: "Added Song by Artist. You're #4, about 12 min." (wait = remaining track lengths ahead); "Now playing for you" notice on by default (consecutive requesters merged); a duplicate names the original requester; `!queue` shows the viewer's own position first then the next 3; the "lost at the provider" notice becomes a re-wordable toned slot (cause: hard-coded English, `SongRequestLostAtProviderChatNotice.cs:38`).
- V3 (P11). Giveaways and live games in the open: open announcement ("Giveaway open: type !join to enter. Followers only, ends in 5 min."); entries confirmed in batches every 15 s while entries arrive ("Ana, Bo and 12 others are in. 54 entries so far."); a rejected entry gets one reply per viewer per giveaway; draw ("Winner: @Ana, picked from 54 entries. Ana, type anything in chat within 60 s to claim." with the draw method on the public page); claim reply or "No claim from Ana. Drawing again..."; live games use the same batch line, "The heist is full (12/12)" once, and one result summary line. Cause: `GiveawayDrawnEvent` has no consumer; `GiveawayKeywordListener.cs:108-137` claims silently.
- V4 (P11). Points are never taken for nothing: when a redemption cannot run (reward off locally, pipeline failure, missing integration; cause `RewardRedeemedHandler.cs:84-92`) cancel it on Twitch and reply "Your points are back. That reward isn't working right now." Store purchases refund automatically on failure. Each failure raises an attention item naming the reward.
- V5 (P4, P11). `!commands` lists the 8 most-used commands the viewer can run plus a link to a public commands page (`/c/<login>`) with description, who can use it and cooldown (cause: flat comma line, `CommandsBuiltin.cs:85-180`). Add `!points` (alias `!balance`): "@Ana you have 1,240 Nomz, #12 in this channel." `!leaderboard` shows display names (cause: raw ids, `EconomyLeaderboardService.cs:146-154`). `!mydata` links to the viewer home data page (F8). Every amount line uses the currency name.
- V6 (P10). Every outgoing chat line gets a priority (cause: one 20-per-30-s bucket, `TokenBucketChatSendQueue.cs:11`): 1 direct command replies always sent; 2 thank-yous and alerts merged during bursts ("Thanks for the follows, Ana, Bo and 6 others!"); 3 notices dropped when the oldest queued line is over 5 s old; 4 timers and announcements skipped for the cycle. Any line unsent 30 s after its trigger is dropped.
- V7 (P11). First-time chatter welcome and watch streak milestones are offered pre-checked in setup (F5); greetings limited to one per viewer per stream; the sub anniversary thank-you names the months; every recognition line can be re-worded per tone.

### TTS end to end

Decided 2026-10-05 (owner: "edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away"): the standard is bot-synthesized Edge audio (`self_host`); the browser voice is gone from the app and specs; a stored `client_edge` reads as `self_host` (cause: default plane was `client_edge`, `Domain/Tts/Entities/TtsConfig.cs:40`; OBS does not capture browser speech, `OverlaySdkController.cs:329-331`).

- T1 (P2, P7). A new channel's first TTS line must play inside the OBS browser source as an audio element, so the default is server-side synthesis with free Edge voices. This reverses `tts.md` decision 3 (zero server cost) and needs the owner's call; if cost rules it out, onboarding must say TTS is off-air until a provider is set. An empty result from any provider falls through (BYOK, then free Edge, then failure); cause: Edge and Azure catch their own errors, so the fallback in `TtsService.cs:76-99` never runs. Rename "Dispatch mode" to "Where voices come from": "Free voices (recommended)", "My own provider key", "My own TTS server", on the Provider tab. Done when a fresh channel that adds the TTS source and presses "Send a test line" hears it in an OBS recording.
- T2 (P2, P3). New channels start with TTS off; "Set up text to speech" is four steps on one screen: (1) triggers (pre-checked "A channel point reward" creating a 500-point "Text to speech" reward with viewer text and a bound pipeline "{user} says: {input}"; "Cheers of at least 100 bits"; "Sub and resub messages"; "A !tts command for subscribers"); (2) channel voice from 6 recommended voices with browser play buttons; (3) safety preset (Relaxed 300 characters, no approval; Balanced, recommended, 200 characters, approval only for viewers first seen in the last 7 days; Strict 150 characters, approval for every message; all with profanity filter and link and emote removal; numbers shown, editable on Rules); (4) the O1 panel for the TTS source ending on "Send a test line" with "Played on 1 OBS source" from the overlay acknowledgement. Cause: `{input}` (`RewardRedeemedHandler.cs:72`) appears nowhere in the dashboard.
- T3 (P5). Every play button makes sound (previewUrl if present, else a synthesized sample; cause: only ElevenLabs provides one, `ElevenLabsTtsProvider.cs:163`). Test voice is always visible and uses the effective voice, named ("Platform default: Jenny (en-US)"). "Use" sets the channel voice at once with an Undo toast. The raw voice-id field becomes a searchable picker (name, language, gender, play).
- T4 (P9, P6). A "Silence TTS" control on the Home Live strip, the TTS page header and the palette, usable by moderators: stops the current line, holds the queue, pauses new requests ("TTS paused · 9:41 · Resume", 10 minutes by default or "Until I resume"). While paused requests keep order and play on resume; any held over 10 minutes are refunded (T6). "Clear queue" refunds every paid item after a count confirm ("Clear 6 messages and refund 3,000 points?"). Skip, Pause, Resume and Clear reach every playing TTS widget and need Moderator (were Editor).
- T5 (P5, P11). Viewer text passes in order before the lexicon: cheermotes and emote codes removed; URLs become "link"; characters repeated over 3 times collapse to 3; all-caps lower-cased; "Read usernames" prefixes "Ana says:" (cause: saved but never read); "Skip bot messages" drops known bots. An over-limit message is cut at the last whole word and ended with "..." instead of rejected. Approval queue and caption show the cleaned text.
- T6 (P7, P11). Every request carries its source (redemption id, cheer or command) to the end, and each outcome sends one priority-1 chat line: queued for approval ("@Ana your message is waiting for a moderator (2 ahead)."; points held); played (nothing; points spent); rejected by a moderator ("... Your 500 points are back."; refunded); not reviewed within 10 min (refunded); could not be spoken (provider, no OBS source; refunded); `!tts` too long ("@Ana that's 240 characters; the limit is 200."). Refunds cancel the Twitch redemption or reverse the currency spend; each failure raises an attention item.
- T7 (P10, P11). Only viewer-written text can need approval (bot lines, shoutouts and overlay tests skip the queue; cause `TtsDispatchService.cs:211-219`). The queue lives in M6: oldest first, pushed live, no 25-row cap, expiry countdown; the server enforces the 10-minute expiry (cause: `ExpiresAt` never enforced) with the T6 refund. The first moderator action wins ("Approved by Bo"). Approve has a second option "Approve and trust Ana for this stream". Approved items play in approval order.
- T8 (P7). Every TTS request carries the triggering viewer's real standing and bits (causes: reward pipelines never pass role or bits; cheer events set `bits` not `user.bits`, `CheerEventHandler.cs:43`; quotes and scripts send "everyone" with 0 bits, `QuoteBuiltin.cs:182-183`). Bot-originated lines bypass the who-can and bits gates. The built-in "also read with TTS" toggle appears only on built-ins that honor it (today only `!quote`).
- T9 (P7). Only the audio widget plays sound; the caption shows text only, timed from the audio's actual start, with the display name (cause: both `tts_audio` and `tts_caption` autoplay `tts_speak`; caption shows the raw id, `tts_caption.vue:35`). TTS and alert sounds take turns; an optional "Lower Spotify volume while TTS plays" is off by default. With no TTS source connected while live, a request waits up to 2 minutes with a Critical item "TTS has nowhere to play. Add the TTS source in OBS.", then refunds via T6. A viewer whose saved voice is gone gets the channel voice and a one-time notice. `!voice roulette` picks only voices in the channel language. `!voice clear` works even when self-service voices are off.
- T10 (P11). Viewer home gets a "My TTS voice" card with the T3 picker and "Use everywhere" / "Only in this channel", "Channel default" when unset, and "Reset to default" (the `me/voice` API exists but nothing calls it).
- T11 (P1, P8). Four TTS tabs: Live (now playing, Skip, queue rows, Silence TTS, Send a test line; default when live, items waiting, or the viewer is a moderator), Voice (channel voice, per-viewer overrides by name, pronunciation; default offline for Editors and up), Rules (every source that can trigger TTS each linked to its editor, safety preset and numbers), Provider (T1; a saved key asks "Use this key for TTS now?"). Remove key confirms "Remove your Azure key? TTS falls back to free voices." "Browser-source URL" becomes "TTS source for OBS" in the O2 panel. The pipeline step "Read aloud (TTS)" lists `{input}` as "Viewer's message" and its help uses single braces (S:5017).

### Cross-cutting rules

- X1 Feedback timing: pressed state within 100 ms; result or progress within 1 s; progress only on the control used; the toast gets an action slot (success 4 s, or 10 s with Undo; errors stay until dismissed, with Retry when sensible); dialogs never close before the result (Home's title, prediction, raid, commercial and resolve dialogs, Roles dialogs, every editor).
- X2 Safety ladder (every action sits on one step by reversibility and reach; confirm buttons name the act, never "OK"): 0 none (create, toggle, send); 1 Undo for 10 s (delete a config item, timeout, ban in one channel, remove a pipeline block); 2 delayed send 5 s with Undo (end poll, run ad, stop recording); 3 confirm with real numbers (cancel prediction, ban in all my channels, clear chat, end stream, rotate the channel token, disconnect an integration, reset configuration); 4 type to confirm (delete channel, erase a viewer's data, nuke).
- X3 States: empty never used (purpose, one primary action, starter templates); empty by filter ("No results for 'xyz'" with clear link); queue empty ("All clear" with last change time); loading is a content-shaped skeleton and a form is never editable before its data arrives; failed load is "Couldn't load commands" with Retry, never an empty list.
- X4 Errors say what happened, why if known, and what to do next. Never show raw server messages, HTTP status text as content, or an empty 403 (the server returns the action, the role required and the role held).
- X5 No raw identifiers: people appear as display names with a platform icon; id fields become search-by-name pickers (per-viewer TTS voice, Discord consent, economy transfer recipient, adding a moderator, mod log rows, the nuke confirmation); internal keys only behind "Technical details".
- X6 Live data is pushed: live-ops state, uptime and viewers (H1), TTS queue, media share, participant balances and song queue; replace the chat poll card's 4 s polling.
- X7 One word per concept (glossary in `PRODUCT-ALIGNMENT.md`: overlay and widget, event response and alert, the bot types and speaks); labels start with the verb; every user-facing string goes through string resources; bot chat replies use the channel language once the composer takes a language parameter (ledger L3 `I18N`).
- X8 Keyboard first, mouse always: every action reachable by keyboard; the palette lists shortcuts; ? opens a shortcut sheet; nothing hover-only.

### Implementation order and measures

Order puts trust first. Items marked new add a capability that does not exist; under D8 (stabilize before adding) they need the owner's go-ahead or a tracker idea.

1. Stop silent loss: A1, X1, X4, I1, I2, V1, V4, F7, M5 (TTS: T1, T5, T6, T8 join here).
2. First value: F1 to F6, H2, O1 (new: add-to-scene) (T2, T3).
3. Live mode: H1 (new: stream presets), H3, H4, M3, M4, X2, X6, V6 (T4, T9).
4. Moderator speed: M1, M2 (new: keyboard mode), M6, M7 (new: spike banner), M8, N3, N4, H5 (T7).
5. Authoring confidence: A2, A3, A4 (new: starter cards), A5, A6, A7 (new: templates), A8.
6. Viewer loops: V2 (new: now-playing notice), V3, V5 (new: `!points`, public commands page), V7, F8 (T10).
7. Consolidation: N1, N2 (new: palette), N5, O2 to O5, I3 to I7, X3, X5, X7, X8 (T11).

Measures (targets): first click to a confirmed bot reply under 2 minutes (F3); 8 pinned entries plus collapsed headers before scrolling (N1); a chat line to a chosen-length timeout in 1 click or key (M2); 0 editor saves that lose input (A1); 0 redemptions or purchases that take points and do nothing, each refunded (V4); count cooldown and permission notices per 1,000 messages from phase 1; count new channels whose alert overlay loads in OBS within 7 days from phase 2 and set a target after one month; 0 bot replies sent over 30 s after their trigger (V6).

