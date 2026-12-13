# Research

Research papers that still feed open work. Decided and built items are cut; Stoney's words are in owner-words.md.

## ui-restructure-research-2026-10-11

Owner request, verbatim (Stoney, 2026-10-11): "cool, now that this research is done. i like you to do the same full deep research on restucturing and reorganizing the user interface from the ground up. all the features in the bot need to have a proper place and it must be prepared for so it can be executed in one shot without errors or contstant shuffling. i want all features to have a documented place in proper hirarchy, importance and organization by who uses it and so its ensured that everything is right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features. every viewer, mod and streamer differences all layed out. and then finally i want a verdict if kotlin multi platform still the right language and framework is for the goal of serving hundred thousands of users at once. do not leave a stone unturned and store everything you find along the way and give me a full report and plan at the end"

Reading notes:

- "PLAN" means `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. Open slices (S-IA-*) live there, section "OWNER REQUEST 2026-10-11".
- The benchmark is `benchmarks/dashboard-ia.md`. The per-feature placement is `ui-placement-ledger-2026-10-11.md`.
- Section numbers stay as they were, because specs cite them. Sections 1 (census of the old app), 9 (the KMP verdict), 12 (defects) and 14 (coverage ledger) are gone: the KMP app was removed on 2026-10-21 (the Vue dashboard replaced it), the defects were KMP-specific or are tracked in the PLAN, and the ledger was a research checklist.

### 0. The answer in short

- The old dashboard had 45 sidebar pages in 9 groups, grouped by kind of thing, not by the job the user does.
- The new layout groups pages by job: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup. Admin moves behind the profile menu.
- "Build" puts commands, event responses, triggers, pipelines, scripts and overlays in one place (owner ask of 2026-09-08).
- A new page, "Deck", is the shenanigans board: one tap per action, live on stream, on the phone, in a pop-out window and on a Stream Deck.
- One shell for every role. A role sees a subset. Nothing forks per role.
- The broadcaster sees 34 sidebar rows instead of 45. 8 pins per role keep the daily pages on top.
- What was wrong: grouped by thing not job; duplicates (Sound Clips and Assets, Alerts and Event Responses, Twitch credentials in 3 places, Ko-fi on 2 pages, Music and Song Requests); wrong words ("Super Mod", "Rewards", "Pick Lists", "Widgets"); wrong places (My Data in Setup, OBS connection form on the OBS page, Roles in Setup, a Code Scripts list in front of the editor).
- Scale: the limit for 100,000 users at once is the server (SignalR backplane, slice S-SCALE-BACKPLANE in the PLAN), not the client language. Viewers use chat and plain HTML pages, not the dashboard.

### 2. What the owner already decided (verbatim, on disk)

These sentences are binding inputs. The new layout must satisfy each one.

- 2026-09-08T17:19:53Z: "there should be a beter organization in navigating, in the sense that all stream features and behaviors are in one place, administative features for the bots behavior from a users perspecitve close together and so on. i currently feel that there is too much juggeling required to find features related to getitng a new command working or adding a custom overlay with special actions and so on."
- 2026-09-08: "chat also needs a shield mode toggle for direct access."
- 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type."
- 2026-09-08: "the main code script edit page should not exist, this should directly be the code editor with the testing helpers inside the editor..."
- 2026-09-08: "the ui should have a font for each language..."
- 2026-10-10: "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states".
- 2026-10-10 (slice S-USER-HUB): community and moderation become one tabbed interface.
- 2026-06-23: "Use the same terminology as twitch does please so lead moderator and not super moderator."
- 2026-06-16, role order: "viewer -> sub -> vip -> mod -> super mod -> channel editor -> broadcaster, artist and staf are real roles too".
- 2026-10-11, clearance for S-IA-SPEC: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute".
  Arc's reading: the layout passed the check in `ui-page-drawings-2026-10-11.md` section 10, after three fixes to Home Live. The plan runs; nothing is pushed until the owner is happy with how it runs.
- 2026-10-11 (answer to the Commands floor question in section 11): "moderators get granted the permission to manage stream and channel behaviors".
  Arc's reading: every page that shapes how the stream and the channel behave has a Moderator manage floor: Live (Stream, OBS, VTube Studio, editing the Deck), Build (all of it), Loyalty, and Music & Voice (the TTS Provider tab stays Editor). Setup, Connect, People: Rules and role assignment keep their floors. A broadcaster can still raise any action for their channel (ChannelActionOverride, ActionDefinitionSeeder.cs:131-132).
- 2026-10-11 (answer to the risk raised on four actions): "we will leave the risky items to the channel manager and up".
  Arc's reading: the channel manager is the Editor role. Content labels and branded content (legal statements in the streamer's name), ads and raids stay at Editor.
- 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code".
  Arc's reading: the restructure replaces the old routes outright. It has no alias map, no redirect of the previous page links and no mapping of saved pins. Scripts/check-no-compat.py blocks such code at commit.

Settled rules from `spec/frontend-ia.md` and `PRODUCT-ALIGNMENT.md` that this paper keeps:

- One shell, gated by role. Never a separate app per role.
- Hide a page when the user is below its read floor. Disable an action, with the reason, when the user is below its manage floor.
- Feature pages carry no connection (wire-up) controls. Integrations owns connections.
- The profile menu holds identity, theme, language and the switch into Admin.
- Stream live operations are on Home.
- Persona order: streamer first, then a moderator of many channels, then the viewer.
- Users see role names, never numbers.
- A consequence is shown before saving (blast radius).

### 3. The new layout

#### 3.1 The rule that places every feature

Each feature goes to the group of the job the user is doing when they need it:

- **Live**: things you use while the stream runs, with chat open.
- **Build**: things you make once, and the bot then runs by itself.
- **People**: everything about a person in your chat: who they are, what they did, what they may do.
- **Loyalty**: what viewers earn and spend.
- **Music & Voice**: what plays and what speaks.
- **Connect**: other services that send things in or receive things out.
- **Setup**: things you set once for the whole channel.

A tie goes to the job that happens most often. Example: the OBS scene switch is used live on every stream, so OBS control is in Live. The OBS connection is set once, so it is in Setup, Integrations.

#### 3.2 Sidebar groups, pages and tabs

Floors: "Read" is the lowest role that sees the page. "Manage" is the lowest role that changes it. The names are the user-visible role names.

**Home** (no group header)

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Home | Streamer: Prep (offline) and Live (on air). Moderator: Mod home. Viewer: My channels | Everyone | per card | One page, shaped by role and by stream state. Live layout: stream health in the header (a red card only on a problem), attention inbox top left, top 8 Deck buttons, activity, chat as a full-height column. Prep layout: the Stream info editor (the same component as Live, Stream), the schedule, the checklist. |

**Live**

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Chat | One channel; All my channels (was Multi-Chat) | Moderator | Moderator | Shield mode toggle in the header (owner 2026-09-08). Platform chips filter Twitch, Kick, YouTube, X. |
| Deck | Grid; Edit | Moderator | Moderator (each button has its own floor) | NEW. Section 4. |
| Stream | Info & presets; Interactions; Schedule | Moderator | Moderator (content labels, branded content, ads, raids: Editor) | Info & presets: title, category, tags, per platform, with "All platforms". Interactions: polls, predictions, raids, ads, markers, clips, goals, hype train, charity, Guest Star. Schedule: was its own page. |
| OBS | Live control; Advanced | Moderator | Moderator | Scenes, sources, recording, replay. The connection moves to Integrations. Without a connection, the page shows the connect step inline. |
| VTube Studio | Hotkeys; Expressions | Moderator | Moderator | The same inline-connect pattern. |
| Analytics | Stream; Chat; Growth | Moderator | read-only | |

**Build** (one place to make a command, an overlay or an action: the owner's 2026-09-08 ask)

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Commands | Custom; Built-in | Moderator | Moderator | Built-in: the 36 built-in commands, each with its own floor. |
| Event Responses | by event type | Moderator | Moderator | Absorbs Alerts. One page answers every stream event (follow, sub, raid, cheer, reward, donation). |
| Triggers & Timers | Chat triggers; Voice triggers; Timers | Moderator | Moderator | Three small pages become three tabs. |
| Pipelines | List; Editor | Moderator | Moderator | |
| Scripts | the editor itself | Moderator | Moderator | Opens straight into the code editor, with the file list and the test helpers inside it (owner 2026-09-08). The server already lets a Moderator write scripts (ActionDefinitionSeeder.cs:174-179). |
| Overlays | Gallery; My overlays | Moderator | Moderator | Was "Widgets". The 23 widget kinds. Each overlay shows its OBS URL and a test button. |
| Library | Sounds; Files; Random responses; Quotes | Moderator | Moderator | Sounds was Sound Clips. Files was Assets. Random responses was Pick Lists. Every picker in Build can upload inline. |
| Gallery | Templates; Bundles | Moderator | Moderator | Bundles moves here from Setup. Every create flow also has "Start from a template". |

**People** (S-USER-HUB: one screen; the sidebar children are its tabs)

| Tab | Read | Manage | Notes |
|---|---|---|---|
| Overview | Moderator | - | Standing of the chat, actions needed, active holds, mass-ban batches. |
| Queue | Moderator | Moderator | One queue for held messages, reports, appeals and unban requests. |
| Viewers | Moderator | Moderator | Was Community. The viewer card: identity on every linked platform, history, notes, points, roles, per-user settings (owner 2026-09-08). |
| History | Moderator | read-only | Every moderation action: by whom, on which platform. |
| Rules | Moderator | Lead Moderator | AutoMod, blocked terms, spam defense, mass-ban settings and opt-in. Spam policy and Twitch AutoMod levels stay Broadcaster. |
| Roles | Moderator | Broadcaster (assigning Moderator and VIP is Broadcaster) | Moved from Setup. Includes "Individual permissions" (per-user overrides). |

**Loyalty**

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Channel Points | Rewards; Redemptions | Moderator | Moderator | Was "Rewards". |
| Economy | Currency; Store; Savings jars; Leaderboards | Moderator | Moderator | |
| Games | Games; Live sessions | Moderator | Moderator | Game starts are also Deck buttons. |
| Giveaways | Active; History | Moderator | Moderator | |

**Music & Voice**

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Music | Now playing; Song requests; Settings | Moderator | Moderator | Song Requests becomes a tab. |
| TTS | Live; Voices; Rules; Provider | Moderator | Moderator (Provider tab: Editor) | Owner 2026-09-08: tabs split by type. |
| Media Share | Queue; Settings | Moderator | Moderator | |

**Connect**

| Page | Read | Manage | Notes |
|---|---|---|---|
| Discord | Moderator | Lead Moderator | |
| Webhooks | Broadcaster | Broadcaster | Generic webhooks only. Ko-fi moves to Supporters. |
| Custom Events | Moderator | Moderator | |
| Supporters | Moderator | Broadcaster | Owns Ko-fi and the other supporter feeds. |
| Federation | Broadcaster | Broadcaster | |
| API & devices | Editor | Broadcaster | Was "Automation": API tokens, Stream Deck pairing, device codes. |

**Setup** (pinned to the bottom, collapsed)

| Page | Read | Manage | Notes |
|---|---|---|---|
| Integrations | Broadcaster | Broadcaster | The one home for every credential: Twitch app credentials (3 places become 1), the bot account, Spotify, OBS, VTube Studio, Discord, YouTube, Kick, the TTS providers. |
| Features | Broadcaster | Broadcaster | |
| Settings | Moderator | Broadcaster | 6 tabs: General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone. Billing is a seventh tab in saas mode only (saas is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs). |

**Outside the sidebar**

- My data: profile menu, floor Everyone.
- Admin: profile menu and Ctrl+K, platform admins only. Entering Admin swaps the whole chrome (slice S095), so it is clear you are not in a channel.

Counts (the placement ledger has every row):

- The broadcaster sees 34 sidebar rows (Home 1, Live 6, Build 8, People 6, Loyalty 4, Music & Voice 3, Connect 6) plus 3 Setup rows when expanded: 37 at most, instead of 45 plus Admin.
- 11 old pages become tabs: Multi-Chat, Schedule, Alerts, Chat Triggers, Voice Triggers, Timers, Sound Clips, Assets, Pick Lists, Quotes, Song Requests.
- My Data and Admin leave the sidebar. Bundles joins Gallery. The 4 Moderation routes and Community become People tabs. Roles joins People.
- 2 new pages: Deck and Gallery. Library replaces 4 pages.

#### 3.3 Pins

Each role gets 8 default pins at the top of the sidebar. The user can change them. The choice is stored on the account, so it follows the user to every device.

| Role | Default pins |
|---|---|
| Broadcaster | Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music |
| Moderator | Home, Chat, People: Queue, People: Viewers, People: History, Music: Song requests, TTS, Deck |
| Lead Moderator | The Moderator pins, with People: Rules in place of TTS |
| Editor | Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat |

#### 3.4 Search (Ctrl+K)

One palette indexes:

- every page and every tab;
- every Deck button (run it from the palette);
- every command, overlay, pipeline and script, by name;
- every viewer, by name, on every platform;
- every channel the user can reach (switch channel);
- the Admin pages, for platform admins.

The palette respects floors. It never lists what the user cannot open.

### 4. The Deck: everything on stream, one tap away

The owner asked that everything is "right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features".

Benchmark evidence (section 10): Streamer.bot, Firebot, SAMMI, Mix It Up and Lumia all split "set up" from "use live". SAMMI and Lumia have a button deck. The Twitch Stream Manager has "Quick Actions" tiles. No web bot (Nightbot, Fossabot, StreamElements, Streamlabs) has a live deck.

#### 4.1 What a button can do

A Deck button is a generic primitive: it binds to one action from the existing action catalogue. No feature gets a bespoke button type.

- Run a pipeline (this covers every multi-step shenanigan).
- Play a sound from the Library.
- Speak a TTS line.
- Test an event response (fire a fake follow, sub, raid).
- Show or hide an overlay.
- Send a chat message or an announcement.
- Start a poll or a prediction from a preset.
- Raid, run an ad, place a marker, make a clip.
- Chat modes: emote-only, sub-only, slow, followers-only, Shield mode.
- Switch an OBS scene, toggle a source, start or stop recording.
- Fire a VTube Studio hotkey.
- Start a game or a giveaway.
- Pause or resume a timer.
- Skip a song, pause the music, clear the TTS queue.

#### 4.2 Rules

- Each button carries its own floor. A Moderator sees the buttons at or below their role. A button above their role is not shown.
- Editing the Deck needs Moderator (owner 2026-10-11).
- A button with a risky action (ban wave, raid, ad) asks for a second tap. Raid and ad buttons need Editor (owner 2026-10-11).
- A button shows its live state from the event stream (for example, "Shield on", the current scene, the song playing).
- The layout is stored per channel, with an optional private layout per user. It needs one small table in BOTH migration sets (Postgres and SQLite).

#### 4.3 Where the Deck shows

- Live, Deck: the full grid.
- Home, Live layout: the first 8 buttons.
- Phone: a full-screen grid, one tap per action.
- Desktop: a pop-out window for the second monitor. This replaces a TV layout.
- Stream Deck: the plugin from `spec/stream-deck.md` (D1-D8) shows the same Deck. It calls `POST /automation/v1/invoke` and reads key state from the event stream. No new server tables beyond the layout.
- Ctrl+K: every button by name.

### 5. Who sees what

#### 5.1 The ladder

Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster. Platform admin is a separate plane (IAM), not a channel role. Users see the names, never numbers.

#### How a page gets its floors

Arc's reading: a page's view floor is the lowest read floor of its actions. Its manage floor is the lowest write floor of its actions. Each control is disabled below its own action floor, with the reason. A higher rung holds everything a lower rung holds (the ladder in 5.1). This keeps the owner's line in section 2: Setup, Connect, People: Rules and role assignment keep their floors. The server floors stay as they are (`ActionDefinitionSeeder.cs`).

#### 5.2 What each role uses most (importance ranking)

The ranking comes from the owner's persona order, the benchmark (section 10) and the stream state (live or offline). Rank 1 is the most important.

**Broadcaster, live:** 1 Chat, 2 Deck, 3 Home Live layout (stream health, attention inbox), 4 Stream: Interactions, 5 OBS, 6 Music, 7 People: Queue, 8 TTS Live.

**Broadcaster, offline:** 1 Home Prep layout, 2 Commands, 3 Event Responses, 4 Overlays, 5 Pipelines, 6 Library, 7 Analytics, 8 Integrations.

**Moderator:** 1 Chat (with "All my channels" for moderators of many channels), 2 People: Queue, 3 People: Viewers, 4 People: History, 5 Song requests, 6 TTS Live, 7 Deck (moderator buttons), 8 Commands (read, simple replies).

**Lead Moderator:** the Moderator list, plus People: Rules and Discord settings.

**Editor:** 1 Commands, 2 Event Responses, 3 Overlays, 4 Pipelines, 5 Triggers & Timers, 6 Library, 7 Stream: Info & presets, 8 Loyalty pages.

**Viewer:** 1 chat commands in the streamer's chat (the main viewer UI), 2 the public commands page, 3 song request page, 4 points and store, 5 games, 6 leaderboards, 7 Me (TTS voice, pronouns, linked accounts, my standing), 8 My data.

**Platform admin:** the Admin plane (23 tabs), entered from the profile menu.

#### 5.3 The viewer side

- The viewer shell stays separate from the operator shell: My channels (cards), and per channel Now playing, Leaderboards, Points and store, Games, Me.
- My data is in the viewer profile menu too.
- Public pages that need no sign-in stay plain HTML served by the server: the channel commands page (`/c/<login>`), the song request page, the leaderboard. Reason: load and scale.
- A viewer never sees a moderator tool. A viewer who is also a moderator in another channel sees the operator shell for that channel only.

#### 5.4 Differences laid out

| Need | Viewer | Moderator | Lead Moderator | Editor | Broadcaster |
|---|---|---|---|---|---|
| Chat and Shield toggle | own chat client | yes | yes | yes | yes |
| Deck | no | moderator buttons, and edit | moderator buttons, and edit | all, and edit | all, and edit |
| Stream info and interactions | no | edit, except content labels, branded content, ads and raids | edit, except content labels, branded content, ads and raids | edit | edit |
| Build pages | public commands list | edit | edit | edit | edit |
| Scripts | no | yes | yes | yes | yes |
| People: Queue, Viewers, History | own standing only | yes | yes | yes | yes |
| People: Rules | no | read | edit | edit | edit |
| People: Roles | no | read | read | read | all |
| Loyalty | points, store, games | edit | edit | edit | edit |
| Music & Voice | request songs, pick TTS voice | queue control and settings (not TTS Provider) | queue control and settings (not TTS Provider) | settings | settings |
| Connect | no | Discord, Custom events (edit), Supporters read | Discord edit, Custom events edit, Supporters read | the Lead Moderator set plus API read | all |
| Setup | no | Settings read | Settings read | Settings read | all |
| My data | yes | yes | yes | yes | yes |

### 6. Layout per screen size

- Wide (840 dp and up): sidebar with groups and pins. The viewer card opens in a side panel, so chat stays visible.
- Medium (600 to 839 dp): an icon rail. The viewer card opens in a sheet.
- Phone (under 600 dp): a bottom bar with 4 role-pinned items and "More". "More" opens a sheet with the full sidebar. The Deck is a full-screen grid.
- No TV layout. The Deck pop-out covers the second monitor.

### 7. More than one platform

- Chat and People have platform chips: Twitch, Kick, YouTube, X. "All" is the default.
- Stream: Info & presets edits each platform connection, with "All platforms" to set one title everywhere.
- A platform-specific action is disabled with the reason ("Not on Kick"). It is never hidden.
- The viewer card shows the person on every linked platform.

### 8. Moving from the old layout to the new one

- V0 (owner 2026-10-11): the new routes replace the previous ones outright. There is no alias map and no redirect code.
- The new address shape: `#/c/<login>/<page>[/<tab>]`, so a link always opens the right channel.
- Saved pins and expanded groups start from the role defaults (section 3.3). They are not carried over.
- No user is logged out (standing rule: never log out for a schema or scope change).
- A test proves that every page and tab in section 3.2 opens at its new address.
- `spec/frontend-ia.md`, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` are updated in the same slice.

#### 8.1 Empty states and first use

- A feature page that needs a connection shows the connect step inline (no trip to Integrations first). Integrations stays the one home of the settings.
- Every create flow starts with "Start from a template" or "Start empty".
- A new channel gets starter content: a few commands, event responses and a starter Deck (benchmark: Streamer.bot, Firebot and Mix It Up ship starter content).

### 10. Benchmark lessons

Full table: `benchmarks/dashboard-ia.md`.

- Trigger and action: Streamer.bot, Firebot and Mix It Up build every automation as "when this happens, do that". Our Build group follows this: triggers, event responses and commands all lead into the same actions and pipelines.
- A live deck apart from setup: SAMMI and Lumia ship a button deck. The Twitch Stream Manager has Quick Actions. We add the Deck (section 4).
- Starter content: Streamer.bot, Firebot and Mix It Up ship examples. We add a starter Deck and starter commands (S-IA-STARTER).
- Panels with an edit mode: the Twitch Stream Manager lets the user move panels and saves the layout. Our Home Live layout gets the same, stored on the account.
- The moderator view is a subset of the streamer view: Twitch Mod View, YouTube Live Control Room and Kick show the same page with fewer tools. We do the same: one shell, gated by role.
- Layouts stored on the account: Twitch and YouTube keep the layout across devices. Our pins and Deck layout are stored on the account.
- Web bots (Nightbot, Fossabot, StreamElements) group by feature list and have no live surface. That is the pain we leave behind.

### 11. Conflicts this paper settles

Each conflict was found between the specs, the plan and the code. The left side loses.

| Conflict | Settled as | Why |
|---|---|---|
| Slice S072's sidebar groups vs the owner's 2026-09-08 navigation sentence | The new groups (section 3), with Build | The owner sentence is newer and names the pain. S-IA-SPEC replaces S072's group list. |
| S106 (stream info on its own page) vs the usability finding H1c (stream info on Home) | Both: one Stream Info editor component, shown on Live, Stream and on Home Prep | No second editor; two entry points for two moments. |
| Alerts page vs Event Responses page | Event Responses absorbs Alerts | One page per job: answer an event. |
| Sound Clips vs Assets | Library with tabs Sounds and Files | Same read key, same users. |
| Ko-fi on Webhooks and Supporters | Supporters | Ko-fi is a supporter feed; Webhooks stays generic. |
| Twitch app credentials in 3 places | Setup, Integrations only | The settled rule: Integrations owns connections. |
| My Data floor Moderator | Everyone, in the profile menu | Every viewer owns their data. |
| "Super Mod" label | "Lead Moderator" | Owner 2026-06-23. |
| Stream presets inside a dialog on Home | Live, Stream: Info & presets | The same component on Home Prep. |
| Templates page vs create flows | Gallery page plus "Start from a template" in every create flow | Templates are found where you create. |
| S080 profile menu contents vs the newer plan | The newer plan: identity, theme, language, My data, Admin | The newer decision wins. |
| OBS connection on the OBS page | Integrations, with the connect step inline on OBS when not connected | Feature pages carry no wire-up controls. |
| Commands manage floor Moderator today | Moderator for every command | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". The server already has commands:write at Moderator (ActionDefinitionSeeder.cs:139). |
| 35 server actions sit at Editor, among them stream presets and schedule, title, category, tags, language, extensions, content labels, branded content, predictions, raids, ads, music settings, economy and bundles (ActionDefinitionSeeder.cs) | Moderator for the stream and channel behavior actions (slice S-IA-MOD-FLOORS) | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". Connect wiring (webhooks, egress, integrations, API tokens, EventSub) stays at Editor. Owner 2026-10-11: "we will leave the risky items to the channel manager and up": content labels, branded content, ads and raids stay at Editor. |

### 13. The one-shot plan

The order prevents shuffling: the spec and the addresses land first, so every later slice puts its page in a place that is already decided and already routable. Open slices and their status live in the PLAN (section "OWNER REQUEST 2026-10-11"); this is only the order.

1. Settle: S-IA-SPEC (`spec/frontend-ia.md` gets sections 3, 5 and 11 here; `FEATURES-BY-SIDEBAR.md` follows).
2. Base, in order: S-IA-ROUTES (new addresses, no alias map, a test opens every page and tab), then S-IA-NAV (new groups and names, Admin in the profile menu).
3. Parallel lanes, each in its own feature folders, at most 2 building at a time: S-IA-PEOPLE (= S-USER-HUB), S-IA-LIBRARY, S-IA-TRIGGERS, S-IA-SCRIPTS, S-IA-GALLERY, S-IA-DECK, S-IA-STREAM, S-IA-MEDIA, S-IA-MOD-FLOORS, S-IA-SETUP, S-IA-GAPS.
4. Finish: S-IA-PINS, S-IA-PALETTE, S-IA-ROLE-HOMES, S-IA-COMPACT, S-IA-PLATFORM, S-IA-LIVE-EVERYWHERE, S-IA-STARTER.
5. Guard (lands with S-IA-ROUTES, runs on every later slice): S-IA-GUARD fails when a page or tab has no row in the placement ledger, or a ledger row names a page that has no route.
6. Scale, independent: S-SCALE-BACKPLANE (SignalR Redis backplane and MessagePack).

## capability-parity-research-plan

Status (2026-11-28): R0, R1 done. R2 pilot drafts for 5 domains. R3 first pass and vendor checks for Twitch, OBS, Spotify, Kick, YouTube, Discord, X, VTS (partly). R4 first pass counts. R5 traces for 2 capabilities. R6 settlement and no-key routes read. R7 to R9 proposal written. Waiting for Stoney's gates. Work files: `capability-ledger/`. Saved 2026-11-28 against `master` 4106500a5.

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

How this plan applies it:

- **User surfaces** (code files, overlays, pipeline editor, dashboard, external API, Stream Deck,
  chat) expose every feature. This includes reads, not only actions.
- **The event system is the model.** A new feature appears on these surfaces from its one definition,
  with no per-surface work. This is a requirement for the R8 design.
- A feature is limited only by the caller's permission, never by the surface. On a user surface,
  "withheld" is not an allowed state. "Not possible" needs one of the fixed reasons in section 6.
- Surfaces that only bring data in or send it out (EventSub, platform ingest, webhooks) are checked
  for completeness in their own direction.

2026-11-28, follow-up 2:

> also expose every feature that is missing its arguments, autocompletes and dropdowns

How this plan applies it: a feature counts as exposed only when **every argument** is there, and each
argument that has a known set of choices offers them: a **dropdown** in forms and **autocomplete**
where text is typed. This holds on every user surface. A bare text box or a bare `string` for such an
argument is a gap, even if the feature "works". Section 6a defines the check.

2026-11-28: "yes, save it and run the whole job" (approval to save this plan and run R0 to R9).

Earlier decisions that still bind:

- 2026-10-13: "every action must be reachable form any place if the user desires this, that is why we
  have an SDK, it must all be exposed everywhere a user can create actions and reactions"
  (`spec/action-reach.md`).
- 2026-10-13: "why are we asking? this is just a normal IAM permission or user role"
  (about critical actions, same file).
- 2026-10-28 (summary, memory `sdk-one-catalogue-all-surfaces`): one domain-grouped catalogue feeds
  the script SDK, pipeline actions and the external API. Strict Discord.js-style typing. Drop the
  `nnz` root. Migrate saved scripts, no legacy aliases. Docs are generated from source. Everything
  about a user is under `user`, time under `time`, widget under `widget`, reward under `reward`.

### 2. Goal and end result

The research ends with these. It changes no product behavior.

1. **Inventory:** every capability, in one machine-readable ledger, with zero unmapped surface entries.
2. **Matrix:** for each capability, what each surface does today.
3. **Difference list:** where the same capability behaves differently.
4. **Names:** one domain tree and one naming rule.
5. **Design:** how one definition feeds every surface, proven on one domain.
6. **Slices:** the build order, a parity test and a migration plan.

### 3. Words used

- **Capability:** one thing, defined once. Three kinds:
  - **get:** read state. No side effect.
  - **do:** change state or cause an effect (a setter or an action).
  - **event:** the bot tells you something happened.
- **Surface:** a way in or out (section 5).
- **Origin:** three separate things. Each gets its own column.
  - Where the call starts (dashboard, chat, script, widget, timer, webhook, Stream Deck).
  - Which platform it is about (Twitch, Kick, YouTube, X, none).
  - Who calls (viewer, VIP, moderator, broadcaster, platform admin, API token, widget).
- **Plumbing:** a route or message that is not a user feature (health, OAuth callback, ack).
- **Same:** equal on all ten points in phase R5.

### 4. Where it stands

#### 4.1 Rough counts, taken 2026-11-28

These come from text search and the OpenAPI file. They size the work. They are not the inventory.
Phase R1 replaces them.

| Item | Count | How counted | Weakness |
|---|---|---|---|
| Controller files | 138 | files `*Controller.cs` | includes plumbing |
| REST operations | 982 on 794 paths | `server/openapi/v1.json` | at least `/api/v1/overlay/images` is missing |
| By verb | GET 459, POST 321, PUT 94, DELETE 88, PATCH 20 | same | a verb does not prove get or do |
| SignalR hubs | 4 (dashboard, overlay, obs, admin) | `MapHub` | methods and pushed messages not counted |
| Pipeline actions | 103 declaring lines; 110 measured 2026-10-13 | text search; spec | the two disagree. Not resolved |
| Pipeline conditions | not known | text search found 3; not trusted | |
| Script grant keys | 27 text literals | `ScriptCapabilityBroker.cs` | `actions.invoke:<type>` adds more at run time |
| Automation API routes | 20, includes pairing | `AutomationDataController.cs` | other automation controllers not counted |
| Domain events | about 257 | regex on `: DomainEventBase` | indirect inheritance missed |
| EventSub files | 61 | file names | topics not counted |
| Application service interfaces | 227 | `public interface I*Service` | not all are user features |
| Overlay SDK calls, template helpers, triggers, chat built-ins, webhooks, Stream Deck keys | not counted | | |

#### 4.2 Earlier work (reuse it, do not redo it)

| Source | What it gives | State |
|---|---|---|
| `spec/code-execution.md` (dev-platform) | event catalog reflected from C# events; SDK types generated | the spec says phases 1-4 built, 5-6 open. Not re-checked |
| `spec/action-reach.md` | reach of actions per surface, defects D1-D4, parity test, slices S-REACH-* | measured 2026-10-13 |
| `spec/pipelines-commands.md` (automation-api) | external REST and WebSocket design | its banner says the expose-all event stream is not built |
| `spec/webhooks.md`, `spec/code-execution.md` (widget-sdk, custom-code) | per-surface contracts | not re-read |
| `spec/twitch-platform.md` (twitch-helix, twitch-eventsub) | vendor coverage | not re-read |
| `spec/pipelines-commands.md` (template-helpers-catalog, custom-events), `spec/stream-deck.md` | more surfaces | not re-read |
| `Infrastructure/DevPlatform/` | working reflection and type writers (`EventCatalog`, `SdkReflection`, `ActionParamsTypeWriter`) | in code |

#### 4.3 Problems already visible

Checked 2026-11-28. R0 confirms each one in full.

- **Confirmed:** `ActionSurfaceParityTests` does not exist in `*.cs` or `*.md` outside `.claude/`.
- **Confirmed:** `OwnerActionService.cs:37` still uses one constant permission, `pipelines:write`
  (defect D3).
- **Corrected:** no `S-REACH-*` slice is in the execution plan. `S-AUTOMATION-EXPOSE-ALL` is
  (line 2791). R9 reconciles that slice and creates the reach slices.
- **Confirmed:** `SdkRuntimeSurface.cs` still declares `Nnz*` types (from line 45), although the
  10-28 decision drops `nnz`.
- **Two rules conflict.** `dev-platform.md` §3.2 says a `critical` capability is never exposed to
  scripts. The 10-13 rule says critical actions are normal IAM permissions on every surface.
  Recommendation: the newer owner rule wins. R6 corrects the spec.

### 5. The surfaces (the columns)

The list is itself checked in R0. A surface found later is added, and earlier domains are re-run.

| # | Surface | Direction |
|---|---|---|
| 1 | Dashboard REST API | in |
| 2 | Automation REST | in |
| 3 | Automation WebSocket | in and out |
| 4 | SignalR dashboard hub | in and out |
| 5 | SignalR overlay hub | in and out |
| 6 | SignalR OBS relay and admin hubs | in and out |
| 7 | Twitch EventSub | in |
| 8 | Other platform ingest (Kick webhooks and chat, YouTube, X) | in |
| 9 | Inbound webhooks and supporter providers | in |
| 10 | Outbound webhooks | out |
| 11 | Pipeline actions | in |
| 12 | Pipeline conditions | read |
| 13 | Pipeline triggers (commands, event responses, rewards, timers, schedules, webhooks, voice) | out |
| 14 | Template variables and helpers | read |
| 15 | Script SDK (Jint and Wasmtime) | in and out |
| 16 | Widget and overlay SDK | in and out |
| 17 | Chat built-in commands | in |
| 18 | Stream Deck | in and out |
| 19 | Discord interactions and notices | in and out |
| 20 | Dashboard screens (UI) | in and out |
| 21 | Public pages and public API (song requests, scoreboards, viewer pages) | in and out |

OBS and VTube Studio are targets of capabilities. R2 lists them as domains.

R0 found surfaces outside the 21 (`capability-ledger/capability-ledger.md`, section R9, "Surfaces beyond the 21"). They join the list:

| # | Surface | Direction |
|---|---|---|
| 22 | Custom data sources (poll, socket, push ingest) | in |
| 23 | Direct OBS connection and bridge host (extends 6) | in and out |
| 24 | Voice trigger report and listener page (input for 13) | in |
| 25 | Overlay delivery and identity endpoints (`overlay/ticket`, host, theme, runtime) | in and out |
| 26 | Federation and marketplace management routes (belong to 1) | in |

Plumbing, not columns: Stripe billing webhook, OAuth relay, host entries (mDNS, tray, IPC dev mode), minimal APIs in `Program.cs` (health, OpenAPI, landing). Each carries a reason in R2.

### 6. The ledger

One row per capability. Data lives in files, and a script builds the readable pages.

Location: `.claude/docs/design/capability-ledger/`, one file per domain.

| Field | Content |
|---|---|
| id | `domain.noun.verb`, for example `reward.price.set` |
| kind | get, do, event |
| owner service | the one application method that does the work |
| input / output | field names, types, optional or required, defaults |
| permission | IAM action key, lowest role, danger tier |
| needs | viewer, chat message, redemption, pipeline run, live stream, connected OBS |
| platforms | per platform: works, vendor cannot, not built |
| side effects | events sent, writes, chat output, vendor calls |
| limits | rate limit, cooldown, plan limit, vendor quota |
| data class | normal, personal data, secret |
| surfaces | per column: state, entry name, file and line |

Allowed surface states:

| State | Meaning |
|---|---|
| same | present and equal to the owner behavior |
| differs | present, with a difference. Link to the difference row |
| missing | should be there and is not |
| not possible | the surface cannot do it. A reason from the fixed list is required |
| withheld | possible, and left out on purpose. Needs an owner decision. Not allowed on a user surface (section 1) |

Fixed reasons for "not possible": wrong direction; needed context cannot exist there; would send a
secret to untrusted code; vendor does not offer it.

The default is **expose**. "Hard", "rare" and "risky" are not reasons. Risk is handled by permission.

### 6a. Arguments, dropdowns and autocomplete

#### What exists (seen 2026-11-28)

- `PipelineActionFieldKind` (`Application/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs`)
  has 53 field kinds, such as reward, OBS scene, voice and Twitch user.
- `IPipelineOptionProvider` returns a channel's choices with search, or the one saved value. A text
  search found 40 implementing lines. Which kinds have no provider is not checked.
- `ActionParamsTypeWriter.cs` types fixed enums as their values and key-value maps as records. **Every
  other kind becomes plain `string` or `string[]`** in the generated action types. Whether the code
  editor adds choices some other way is not checked.
- Conditions, triggers, template variables, widget settings and API inputs are not checked.

#### Extra ledger rows: one per argument

| Field | Content |
|---|---|
| argument | name, type, required or optional, default, limits, repeatable, label and help text |
| value kind | free text, number, yes/no, fixed list, channel resource, vendor resource, template text |
| option source | the one provider for that kind |
| depends on | another argument that filters the choices (scene before scene item) |
| per surface | present?, control or completion shown, choices source, saved-value label |

#### Rules to check

1. Every input the owner service or the vendor accepts is an argument, or has a written reason.
   Look for options that are hardcoded, silently defaulted or only reachable in raw data.
2. A fixed list or resource is never free text where a user can pick.
3. All surfaces use the same option source for a kind.
4. Dropdowns and autocomplete show names people know, and save a stable id.
5. Dependent choices filter correctly and reset when the parent changes.
6. Large lists search and page.
7. Defined states: loading, empty, not connected, no permission, vendor down, saved item deleted.
   A saved value is never silently lost.
8. A dynamic value (a variable or template) can still be entered where the argument allows it.
9. Choices respect the caller's permission and channel.
10. A new item appears without a manual reload.

#### Per surface

| Surface | What "exposed" means |
|---|---|
| Pipeline editor (actions, conditions, triggers) | the right control for every argument |
| Dashboard forms and widget settings | same controls and same option source |
| Code editor, script and widget code | argument names and types complete as you type, with docs; the channel's own choices complete inside the quotes |
| Template text | variables, helpers and their arguments complete |
| Running scripts and widgets | a call that returns the choices for any argument |
| External API and automation | a schema per capability, and an endpoint that returns the choices |
| Stream Deck | the key's settings use the same choices |
| Chat commands | where choices cannot be shown: usage help, name matching, and a clear error that names valid values |

#### Where each phase covers it

- **R1** extracts every argument and every option provider.
- **R2** gives every argument a value kind and option source.
- **R3** compares arguments with the vendor docs, so optional vendor settings are not lost.
- **R4** marks each argument per surface. A feature with a missing argument or missing choices is
  `differs`, never `same`.
- **R8** must generate controls and completion from the one definition, and show how the code editor
  gets a channel's live choices.
- **R9** parity test fails on an argument with no kind, a pickable kind with no option source, or a
  surface that drops either.

**Check:** zero arguments without a value kind. Zero pickable kinds without an option source or a
listed gap.

### 7. Phases

Each phase has a check that a script can run. A phase is done when its check passes.

#### R0. Baseline

1. Record the commit. Later phases re-run extractors when `master` moves.
2. Read every source in 4.2 in full. Mark each claim built, not built or changed, with file and line.
3. Confirm the problems in 4.3.
4. Confirm the surface list. Search for entry points not in section 5.
5. Collect the owner's words on this topic from specs, memory and Grimoira.

**Output:** prior-art ledger. **Check:** N of N sources have a verdict.

#### R1. Extract every surface by script

Text search is not enough. Each extractor reads the built application.

| Surface | Source of truth |
|---|---|
| REST, automation, public | ASP.NET endpoint data source, compared with OpenAPI. Report differences |
| Hubs | reflection over hub methods and client interfaces |
| Actions, conditions, triggers, template helpers, chat built-ins | the real DI container and its registries |
| Script SDK | capability broker, host bridge, runtime surface, generated types. Report any that disagree |
| Widget SDK | the served overlay SDK script run in a browser engine, compared with generated types |
| Events | reflection over all domain event types |
| EventSub, inbound, outbound webhooks | subscription registry, adapter registry, event catalogue |
| Stream Deck | the plugin manifest and the pairing action list |
| Dashboard | the typed API client calls and hub subscriptions in `dashboard/src` |

Extractors live in a test project, so they run in CI later. They use no Roslyn.

**Output:** one raw list per surface. **Check:** each count is reconciled with a second method, and
every difference has an explanation.

#### R2. Build the capability model

1. **Pilot first:** do R2, R4 and R5 on `reward`. It touches REST, EventSub, pipelines, scripts and
   chat. Fix the row format. Show Stoney the result before the other domains.
2. Seed domains from the code folders and the 10-28 examples (`user`, `time`, `widget`, `reward`).
3. Map every raw entry to exactly one of: a capability, a part of a capability, or plumbing with a
   reason.
4. Also walk the other way: list what a user can do in each dashboard screen, chat command and
   service interface. This finds features that no API exposes.
5. Record duplicates: two entries doing one job, and one entry doing two jobs.

**Output:** ledger, domain by domain. **Check:** unmapped raw entries = 0. No two ids share one owner
method without a written reason.

#### R3. Compare with the outside APIs

The project rule is full external API coverage.

1. For Twitch Helix, Twitch EventSub, Kick, YouTube, X, Spotify, Discord, OBS WebSocket and VTube
   Studio: read the **live** vendor docs. Record URL and date.
2. List every method and event.
3. Link each one to a capability, or mark it a gap to build.
4. Mark beta and restricted ones. They stay in the list.
5. List each integration found in code that this list misses, and add it.

**Output:** vendor coverage ledger. **Check:** every vendor row is linked or marked a gap.

#### R4. Fill the matrix

For every capability and every surface, set one state from section 6, with file and line.

Also check the three origin columns: where, platform, who.

**Output:** matrix, gap list, and a summary per domain and per surface.
**Check:** no empty cell. Every "not possible" has a fixed reason.

#### R5. Prove "same"

Compare each present entry with the owner behavior on ten points:

1. Which service method runs. A second implementation is a defect.
2. Input names, types, defaults.
3. Validation.
4. Template and variable handling.
5. Permission check.
6. Caller context (who gets the credit, which message gets the reply).
7. Output shape.
8. Errors: code, message, translation.
9. Side effects: events, writes, chat output.
10. Limits, cooldowns, repeat-safety.

Method:

- Trace each entry to its service method.
- Where traces differ or are unclear, run the capability through each surface in tests and compare
  results and side effects.
- Events: compare name, fields, privacy filtering and delivery rules (order, retry, replay, missed
  events).

**Output:** difference list, each with severity and a failing scenario.
**Check:** every "same" cell names its proof: a shared trace or a test.

#### R6. Permission, safety and privacy

Exposing everything makes this phase required, and it blocks the design.

1. Give every capability an IAM action key, role floor and danger tier. List missing keys.
2. Define the identity for each caller: user session, script, widget, overlay link, automation token,
   Stream Deck, webhook, chat user, timer.
3. Overlay links carry a token in a URL. List what that identity may do, and the grant a widget needs.
4. Mark personal data and secrets, and say which surfaces may receive them.
5. Set rate limits and loop protection (event causes action causes same event).
6. Check tenant separation for every new path.
7. Check vendor terms and quotas for newly exposed vendor calls.
8. Resolve the conflict in 4.3 and update the specs.
9. Separate platform-admin capabilities from channel capabilities.

**Output:** permission map and threat list per surface.
**Check:** zero capabilities without a key. Every high-risk path has a planned refusal test.

#### R7. Names and organization

1. Domain tree, grouped by subject.
2. Verb list, small and fixed (`get`, `list`, `set`, `create`, `update`, `delete`, plus real verbs
   such as `ban` and `skip`).
3. One rule that turns an id into each surface name: REST route, socket message, script call, widget
   call, action type, event name, template variable, webhook event, Stream Deck key.
4. One set of shared types (`User`, `Reward`, `Track`) and one error list.
5. Plain labels for the pipeline editor. Users who do not program see words, not ids (Stoney raised
   this on 2026-10-28).
6. Old name to new name table for everything that users have saved.

**Output:** naming spec and name map. **Check:** the rule makes every name with no collision, or the
exception is listed. **Gate: Stoney approves the tree and names.**

#### R8. Design and prove one source

Compare these options on the pilot domain:

| Option | Idea |
|---|---|
| A. Descriptor in code | each capability is declared once next to its service; surfaces are built from it by reflection |
| B. Hand-written adapters with a parity test | surfaces stay separate; tests force them to match |
| C. Mix | generic surfaces (script, widget, automation, pipeline, Stream Deck) come from the catalogue; typed REST routes stay and are checked by the parity test |

Starting recommendation: **C**. It extends the reflection code and the `action-reach` design that
exist, and it does not require replacing about 980 REST operations. The spike must confirm it.

The design must answer:

- How `ICommandAction` and the owner-action service fit.
- How get capabilities appear in pipelines (variables or a get step).
- How events reach every outward surface from one catalogue.
- How types and docs are generated.
- How versions and breaking changes work for third-party callers.
- How widgets declare the capabilities they use.
- Cost: startup time, script type size, editor speed.

The spike is throwaway code in a separate worktree. It does not merge.

**Output:** design spec and spike result. **Gate: Stoney approves the design.**

#### R9. Turn results into work

1. **Parity test design:** CI fails when a capability lacks a surface state, a surface has an unmapped
   entry, or generated types and docs are stale. This keeps the inventory true.
2. **Migration plan** for saved pipelines, scripts, widgets, outbound webhook subscriptions,
   automation tokens and Stream Deck keys. Saved scripts are rewritten with no legacy aliases
   (10-28). Callers outside the bot cannot be rewritten, so list them and get Stoney's decision.
   Include backup, dry run and rollback. Widget ids never change.
3. **Slices:** vertical, one domain at a time, each with a done-when. Order: foundation and
   permissions, then pilot domain, then domains by user value and risk.
4. Add them to `SHORTCOMINGS-EXECUTION-PLAN.md`. Reconcile with S-AUTOMATION-EXPOSE-ALL, the reach
   slices from `action-reach.md` and the open SDK slices, so each job has one entry.
5. Plan user docs generated from source, one topic per page.

**Output:** slices in the queue. **Check:** every gap and difference maps to a slice or an owner
decision.

### 8. Order

```
R0 -> R1 -> R2 pilot (+ R4, R5 on reward) -> Stoney sees the pilot
                    |
                    +-> R2 other domains -> R4 -> R5
                    +-> R3 vendor coverage (can run beside R2)
R6 and R7 start after the pilot, finish after R5
R8 after R7 -> R9
```

### 9. How to run it

- Concurrency 2: the main session and one other worker.
- Scripts count and compare. Agents read and judge.
- One brief per domain. Check each brief with `brief-check.mjs`. Sonnet for readers. Stronger models
  only for R6 and R8.
- A script validates every ledger file: required fields, allowed states, file and line exist.
- The main session re-checks a sample of rows per domain against the code. One wrong row means the
  domain is checked again.
- Each domain is saved when it passes, so a stopped session can resume.
- A progress file shows N of M per phase and per domain.
- Research is read-only on the live box. Behavior tests run locally or in CI.
- `.gitignore` ignores `.claude/`. Commit ledger files with `git add -f`.
- Cost and time are not estimated here. Measure them on the pilot, then project from the R1 counts.

### 10. Decisions Stoney will be asked

| When | Question | Starting recommendation |
|---|---|---|
| after pilot | Is this row detail right? | decide from the real result |
| R4 | Any "withheld" rows outside the user surfaces | expose, protected by permission |
| R6 | How does an overlay get permission? | the widget lists what it uses; the streamer allows it once |
| R7 | Domain tree and names | approve from the pilot and tree |
| R8 | Option A, B or C | C |
| R9 | Outside callers of old names | decide from the list of real callers |

### 11. Risks

| Risk | Guard |
|---|---|
| The inventory goes stale while it is made | extractors re-run; parity test comes first in the build |
| "Exists" is mistaken for "same" | R5 needs proof per cell |
| Features with no API are missed | R2 step 4 walks from the user side |
| Widgets get too much power | R6 blocks R8 |
| The size stalls the work | pilot first; each domain is useful alone |
| Old specs are trusted | R0 checks each claim against code |

### 12. Done means

- Every extractor count equals mapped plus plumbing.
- Every capability has a state on all 21 surfaces and all three origin columns.
- Every vendor method and event is linked or listed as a gap.
- Every "same" has proof.
- Every capability has a permission key.
- Every argument is listed, with dropdown and autocomplete state per user surface (section 6a).
- Stoney approved the names and the design.
- Every gap and difference has a slice or a decision.

## old-bot-pipeline-capability-analysis

Source: `C:\Projects\StoneyEagle\nomercy-bot` (read-only). Scope: `src/NoMercyBot.CommandsRewards/`
— 57 scripted commands, 5 rewards, 1 reward-change-handler, 1 widget, plus 1 hosted timer service
they depend on. Every C# file here is a Roslyn-compiled script implementing `IBotCommand` /
`IReward` / `IRewardChangeHandler` — this **is** the old bot's "pipeline system": hand-written C#
standing in for what the new tree must do declaratively.

Cross-checked against current specs: `commands-pipelines.md` (flat pipeline actions/conditions,
§10 deferred one-shot scheduling — already as-built) and `pipeline-control-flow.md` (tree D1–D6:
`if`/`switch`/`loop`/`random_branch`/`run_pipeline`). When this analysis was written (2026-08-24) the AND/OR
condition tree and wait-for-event were absent from the code; both are built now (see "Where this went").

**Where this went.** The gap list below fed `spec/pipelines-commands.md` (pipeline-tree-and-editor) (condition tree, `try`,
`detached_step`, `wait_for_event`, persisted runs, triggers) and the code that followed it. Old-bot behaviour
is now shipped as ordinary editable pipelines built from generic blocks, not as bespoke features:
`server/src/NomNomzBot.Infrastructure/Content/Commands/CommandFlowImporter.cs` turns a command spec into
pick lists plus an `if` chain, and `RaidFlowSeeder.cs` seeds `!raid` from `start_raid`, `obs_switch_scene`,
`send_message` and `wait`. Section 3 is the closed-versus-open ledger.

---

### 1. Behaviour inventory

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

### 2. Per-behaviour decomposition into generic primitives

#### Fight/Hug (#1, #2) — classification branch + weighted text + TTS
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

#### BSOD reward (#3) — the single richest behaviour in the corpus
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

#### Raid (#4) — the most timing-sensitive behaviour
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

#### Lucky Feather trio (#5, #6, #7) — the clearest case for "trigger kinds the new system doesn't have yet"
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

#### Voice Swap (#8) — ephemeral timed reciprocal state
- Two users' data mutated together, auto-reverted after a fixed delay **unless super­seded** —
  this maps directly onto §10's `ScheduledPipelineTask` with `DedupeKey` (exactly the design note
  in the aitm rule already says "the missing tooling behind timed follow-ups (a Voice-Swap auto-revert...)").
  **Already-solved by spec, not implemented in old bot** — flag as: confirm `schedule_pipeline` action
  is wired to a reward's `Callback`/pipeline flow, and that "supersede a pending scheduled task by
  dedupe key" is exercised by an actual authored pipeline, not just the entity design.

#### Sus / Ratio / SongHistory (#9, #14) — scored pools-of-pools
- **Arithmetic on multiple DB aggregates + a random jitter, clamped, then compared against a second
  random roll to pick a response TIER, then a random line within that tier.** This is **two levels
  of "generic weighted/random pick"** stacked: (a) compute a numeric score from several `adjust_counter`/
  DB-lookup-style values via **template arithmetic**, (b) bucket that score into ranges — needs
  **numeric range/bucket conditions** (`gt`/`lt`/`gte`/`lte` chains already exist per §6.2, so this
  is expressible via nested `if`/`switch` on a computed variable), (c) pick random text within the
  matched bucket (`random_response`, exists). **Gap:** template arithmetic (`+`, `min`, `clamp`)
  across multiple resolved variables — today's template resolver is presumably lookup-only.

#### Todo / Voice / SongRequest (#11, #12, #13) — subcommand routing + CRUD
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

#### The ~20 "TTS bit" commands (#16) — the strongest argument FOR the generic system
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

#### Mock (#17) — per-character text transform
- Needs a **template string function for character-level transform** (alternating case) — small,
  but confirms template functions must go beyond substitution into **string-mutation helpers**
  (`upper`, `lower`, `alternate-case`, `reverse`, `truncate`).

#### Lurk/Unlurk (#18) — single-row set membership
- `Storage` (id-set JSON blob keyed by broadcaster) — this is the **"per-channel set/list" gap**
  again, same root cause as Todo.

#### `!commands` / `!help` (#25, #26) — introspection over the live registry
- These need the pipeline system itself to expose a **read-only "list triggers I can currently fire,
  filtered by caller's role" data source** usable inside a pipeline (a virtual variable/lookup, not
  a DB table) — a generic **"introspect the command catalogue"** action/variable, not a bespoke command.

---

### 3. Gap list — closed vs open (2026-09-30)

Checked against the code on 2026-09-30. Numbers refer to the original 22-item gap list (the original text was
removed; `spec/pipelines-commands.md` (pipeline-tree-and-editor) §3 maps each number to its primitive).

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

### 4. Cannot-be-generic-as-currently-scoped — and the primitive that fixes each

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

### 5. Old-bot bugs that are now new-system requirements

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

## youtube-verification-film

Owner request 2026-11-10: "would you be able to direct a movie that will satisfy the verificaiton process?
use the cursor visibly and so on?" and "i rather just use my real account".

Google verifies a sensitive scope only when a demo video shows the app using it
(support.google.com/cloud/answer/13464321). This page is the shooting script and the text to paste.

Status of the shots: written from the code on 2026-11-10. Nobody ran them yet. Run each shot once without
recording before the real take.

### 1. The scopes to submit

The app asks for five scopes. Remove the other two from the Google project before you submit.

| Scope | The app asks for it | Feature that shows it |
| --- | --- | --- |
| `youtube` | at Connect | Clips tab: upload a clip to YouTube. Music: playlists and ratings |
| `youtube.force-ssl` | at Connect | Chat: send a message, delete a message, ban a viewer |
| `youtube.readonly` | at "See your YouTube analytics" | Analytics, YouTube tab (the report call needs it) |
| `yt-analytics-monetary.readonly` | at "See your YouTube analytics" | Analytics, YouTube tab: views, watch time, revenue |
| `youtube.channel-memberships.creator` | at "See your channel members" | People, YouTube members tab. Supporters, YouTube members tile |
| `youtubepartner` | never | none. Remove it |
| `youtube.upload` | never | none. `youtube` already allows the upload. Remove it |

One thing only the owner can do: `members.list` works only for apps Google approved for it. Ask Google
for that access (the form is linked on the `members.list` page of the YouTube Data API docs). Without it the
members tab shows "The bot may not read your YouTube members yet", and shot 5 cannot show a list.

### 2. Before you record

- Language: set the dashboard and the Google account to English. Google wants the consent screen in English.
- Account: the real account is fine. Use a YouTube channel that has channel memberships and is in the
  YouTube Partner Program, or shots 4 and 5 show only the "not available" texts.
- The menu item is Settings, then Integrations. The page it opens is titled "Connected services". The shots
  below say "Connected services" for that page.
- Disconnect YouTube first (the YouTube row on that page), so the film shows the full grant.
- Overlays: they do not have to be off. Keep the browser window clear of anything that hides the address bar,
  because Google checks the address (dev.nomnomz.bot) and the app name on the consent screen.
- Hide nothing on the consent screen. The whole list of permissions must be readable. Scroll it slowly.
- Record in one take if you can, at 1080p, with the cursor visible. Sound is optional. No cuts inside a shot.
- A VOD is fine as the source. Cut it to the shots below and upload it to YouTube as unlisted.

### 3. The shots

Move the cursor slowly. Stop for two seconds on every button before you click it.

#### Shot 1: the app and the sign-in (about 20 seconds)

1. Open `https://dev.nomnomz.bot`. Hold on the home page with the address bar in view.
2. Sign in. Hold on the dashboard home.

#### Shot 2: connect YouTube, scopes `youtube` and `youtube.force-ssl` (about 60 seconds)

1. Open Settings, then Connected services.
2. On the YouTube row, click Connect.
3. Google's consent screen opens. Hold. Show the app name and the address `accounts.google.com`.
4. Scroll the permission list slowly, top to bottom.
5. Click Continue. You are back on Connected services. Hold on the YouTube row: it says connected.

#### Shot 3: use `youtube.force-ssl` and `youtube` (about 90 seconds)

Your YouTube channel must be live for the chat part.

1. Open Chat. A YouTube chat message is in the feed.
2. Type a message in the composer and send it. Show it in the feed, then show it in the YouTube live chat page.
3. In the dashboard, open the menu of a YouTube message and click "Delete message". Show it gone on YouTube.
4. Open Stream, then the Clips tab. Hold on the list and on "YouTube uploads left today".
5. On one clip, click Upload to YouTube. The dialog opens with the clip's title and "Private: only you".
6. Click Upload. Hold on "The clip is on your YouTube channel." Click Open the video. Hold on the video page.

#### Shot 4: analytics, scopes `youtube.readonly` and `yt-analytics-monetary.readonly` (about 60 seconds)

1. Open Settings, then Connected services. On the YouTube row, open Details.
2. Click "See your YouTube analytics". Google's consent screen opens. Hold, scroll the list, click Continue.
3. Open Analytics, then the YouTube tab.
4. Hold on the table: day, views, watch time, subscribers gained and lost, estimated revenue.
5. Change the range to 90 days. Hold.

#### Shot 5: members, scope `youtube.channel-memberships.creator` (about 60 seconds)

1. Open Settings, then Connected services. On the YouTube row, open Details.
2. Click "See your channel members". Google's consent screen opens. Hold, scroll the list, click Continue.
3. Open People, then the YouTube members tab. Hold on the list: name, level, member since, months.
4. Open Supporters. Hold on the "YouTube members" tile.

#### Shot 6: the user stays in control (about 20 seconds)

1. Open Settings, then Connected services.
2. On the YouTube row, click Disconnect and confirm. Hold on the row: it says not connected.

### 4. The text for Google

Paste this in the scope justification field. It is 947 characters (counted with `wc -c`).

> NomNomzBot is a chat bot and dashboard for live streamers. A streamer connects their own YouTube channel.
> youtube.force-ssl: the bot reads the streamer's live chat, answers commands, and deletes messages or bans
> users when the streamer, a moderator or the streamer's own rules ask for it. youtube: the streamer uploads
> their own stream clips to their own channel from the dashboard, and manages their playlists and ratings
> for song requests. youtube.readonly and yt-analytics-monetary.readonly: the Analytics page shows the
> streamer their own channel's daily views, watch time, subscriber changes and estimated revenue.
> youtube.channel-memberships.creator: the dashboard lists the streamer's own channel members with level
> and join date, so member rewards and member-only commands work. Each permission is asked for only when the
> streamer turns that feature on. Data is shown only to the streamer and their moderators and is never sold
> or shared.

### 5. After the film

- Put the unlisted video link in the "Demo video" field of the Google verification form.
- The privacy policy at `https://dev.nomnomz.bot/privacy-policy` already names the Google data and its use.
- If Google asks for one more scope shot, add it as shot 7 here first, then record only that shot.

## youtube-without-oauth-or-key

Decided and built: `YouTubeMusicProvider.WorksWithoutConnectionAsync` returns true (`server/src/NomNomzBot.Infrastructure/Music/YouTubeMusicProvider.cs:150`). Stoney's words are in `owner-words.md` (2026-10-17).

- Keyless always goes first, because every Data API call (key or any user's OAuth token) counts against the bot owner's one Google Cloud project (10,000 units a day; `search.list` 100, `videos.list` 1). The key is only a fallback for the 1-unit `videos.list` lookup when keyless data fails. Search never uses the Data API. OAuth is only for managing the streamer's own playlists.
- Pasted link: the video id comes from the link; title and channel come from oEmbed. Length comes from YouTube's public player data; the Audio widget player reports the real length on load and that value wins. Word search uses YouTube's public web search with today's filters (no 10-hour loops, no reactions).
- A keyless failure is a typed message, never "not connected".
- Music only: keyless checks the player data category "Music"; the key fallback checks `categoryId` 10. Anything else is refused with a typed "not a music video" message. The channel setting `YouTubeMusicCategoryOnly` (music config JSON, default on) decides: on, an upload must be in the Music category or come from a "- Topic" artist channel (a `music.youtube.com` link always passes) and every mood reply for the refusal states that rule; off, any on-demand video is admitted. The provider only tags the track (`TrackInfo.IsMusicCategory`); `MusicService` applies the setting.
- Playback is the Audio widget's YouTube player.

## owner-questions-2026-09-30

Product or policy choices held back from the realignment. Each line is the question and the recommended answer. Nothing here is confirmed by Stoney yet. Answer by number; an answered line is deleted from this file and applied where it belongs. Options that lost against the recommendation are dropped.

1. Sleak wording in CLAUDE.md: attribute "one primary action per group" to the project and add section eyebrows as Sleak's third core rule. Decide the disabled-button policy separately.
2. "No NoMercyBot left in code": add a carve-out for references to the OLD bot as an import source (`%LOCALAPPDATA%\NoMercyBot`) or history.
3. aitm vs Grimora: confirm which one is in use now. If Grimora replaced aitm, rewrite the HARD aitm memory first.
4. Team & Track section in CLAUDE.md: keep it (resume-later rule, D7 annotation already marks it suspended).
5. CI and local test policy: newest memory wins. Per commit `slice-check`; `verify-tree` at checkpoints; push validated batches in the background; fix red at once. Rewrite the CLAUDE.md CI Gate, watch-ci, build-server and EXECUTION-PROMPT to match.
6. Commit sign-off (`-s`): keep the rule and enforce it with a `.githooks/` hook plus a CLAUDE.md line.
7. License header on EF migrations: exempt generated migrations (IDE0073 none for the Migrations folders).
8. Portable hooks: make scoped-rules checks `$CLAUDE_PROJECT_DIR`-relative, untrack `settings.local.json`, ship `.claude/settings.json`.
9. PRODUCT-ALIGNMENT D3 wording: reword "later announcement-target feature" to "not in scope; tracker idea" (D9 forbids deferred framing).
10. LeadModerator: confirm "Lead Moderator" as the display name everywhere (ladder Moderator < LeadModerator < Editor < Broadcaster), add the glossary row, run S-LEADMOD-APP-RENAME for the remaining "Super Mod" text in server and dashboard (`SHORTCOMINGS-EXECUTION-PLAN.md:1148`, `benchmarks/dashboard-ia.md:45`).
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
23. Backend libraries: bless the shipped stack (Serilog, xunit 2, Newtonsoft), swap FluentAssertions for AwesomeAssertions, delete dead FluentValidation and Mapster references. (`2026-06-16-decisions-resolved.md` item 7 already says Serilog stays.)
24. Unbuilt infrastructure (HybridCache, OTel, MessagePack backplane, KMS, Garnet, DistributedLock, Cronos, Testcontainers, OpenIddict, DataProtection key ring): mark "not built by decision"; pin StackExchange.Redis explicitly.
25. Error contract: keep the `{status, message, code, args}` envelope; drop RFC 9457 wording.
26. GDPR erasure: implement hashing of platform user ids, with the moderation carve-out (`ErasureService` keeps `TwitchUserId`/`ProviderUserId`).
27. Retention wording: reword "nothing is removed on a timer" (telemetry is pruned).
28. Channel deletion after 30 days: reword the "unrecoverable" dialog now; decide the purge job together with erasure.
29. Lawful basis for D4 free viewer accounts: consent plus contract via ToS.
30. Token custody: fix the web wording now; build OS-keychain custody for desktop as a slice (if a desktop client returns; the KMP app is removed).
31. D12 impersonation on self-host: amend D12 to the shipped rule (not mode-gated, gated by `user:impersonate`).
32. Work queue: `SHORTCOMINGS-EXECUTION-PLAN.md` is the single queue. ROADMAP = unsliced owner-confirm items. HISTORICAL banners on the old build order (deleted) and the 2026-08-22 audit. Order: open runtime/security, stream-facing, admin + authoring, the rest.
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
74. Live overlay token: rotate `Channel.OverlayToken` at a quiet moment (stored in plaintext in memory; every OBS source using the old URL must be updated). Stoney picks the timing.
75. wolfwave song-request code: get the grant in writing and check licence compatibility first; ideas only until then.
76. Drop game mechanic: skill-based timing instead of pure RNG.
77. Historical docs: delete the workflow doc (move its DoD into dispatch-a-builder); label saas-flow sections 1-2 TARGET; keep the two frontend history docs.

## user-flow-behavioral-spec-2026-10-03

> Binding input for the **UF** slices in `SHORTCOMINGS-EXECUTION-PLAN.md` (`S-UF-*`). Behavior only: what the product must do, not how to code it. Researched from source at `cffd5d7b2`, 2026-10-03; re-checked against `22072b7b3` when the slices were planned. Readable and narrated copy: https://claude.ai/artifact/AgV92MvRWCNjipL5APn92w

Oct 3, 2026 · @Stoney

NomNomzBot serves four people in four states of mind with one calm, settings-style interface: a streamer preparing, a streamer performing, a moderator under pressure, and a viewer in chat. It does not change shape between them. The five changes that matter most:

1. **End setup on proof.** The first run ends with the bot answering `!ping` in the streamer's own chat, confirmed on screen, within 2 minutes (F3). Today nothing ever says the bot works.
2. **Give Home a live mode.** Viewers, uptime, the ad countdown and the queues lead while live; preparation leads while offline (H1). Today the page is identical in both states and its numbers freeze after going live.
3. **Never lose work or points silently.** Editors stay open until the server answers. Changed forms ask before closing. Failed redemptions refund (A1, V4).
4. **Undo instead of confirm.** One safety ladder decides between none, Undo, delayed send, confirm and type-to-confirm by reversibility and reach (X2). Today a cross-channel ban costs as little as a message delete, and a held-message ban fires in one click.
5. **Answer every viewer, briefly.** Cooldowns say how long, denials say who can, giveaways and games report in chat, and replies are prioritized so the bot never floods or answers late (V1 to V6).

How to read it: each change has an ID (F first run, N navigation, H home, A authoring, O overlays, M moderation, I integrations, V viewers, X cross-cutting). Each says what happens **today**, citing the source file and line at commit `cffd5d7` (3 Oct 2026), then the exact behavior to build, and often a **done when** check. The P codes refer to the principles in the next section. This spec covers behavior; correctness bugs stay in the existing usability ledgers, which it cites rather than repeats. It was written from the source code, not from a running instance, so rendered details (exact pixel layout, scroll behavior) should be checked on the client when each item is built.

### Who uses it, and in what state of mind

The same person uses NomNomzBot in very different mental states, and most current friction comes from serving every state with one calm, settings-style interface. Every change in this spec is tagged with the state it serves and the principle it applies.

| Person and state | Where their attention is | What they need from the app | What breaks them |
| --- | --- | --- | --- |
| Streamer, offline (prep) | Fully on the dashboard, minutes to spare | Confidence that what they build will work live, without embarrassment | Blank forms, jargon, no way to see the result before going live |
| Streamer, live (performing) | Camera, game and chat first; dashboard on a second monitor or phone, in 1 to 2 second glances | One-tap actions, status readable at a glance, nothing that asks to be read | Dialogs, small targets, pages that look the same live and offline |
| Moderator, live (vigilance) | Chat feed, often for several channels, under time pressure | Context at the moment of judgement, speed, a way back from mistakes | Hover-only actions, confirmations on every click, losing their place, alert floods |
| Viewer, in chat | The stream and chat, never the dashboard | To be noticed within seconds, to know why something did not work, to feel the queue is fair | Silence after a command, bot spam, opaque queues and draws |

#### Principles applied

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

### First run: sign-in, setup and the first "it works"

Today nothing in the app ever tells a new streamer that the bot works. On self-host the first working reply in chat takes 10 or more clicks, two Twitch sessions and 5 to 15 minutes, and the wizard blocks on a bot account that the copy calls optional. The changes below cut setup to the decisions that cannot be defaulted and end it on a visible proof.

#### F1. Ask why they came before installing anything (P3)

Today: any login without an owned channel creates and onboards a channel, so a viewer who signs in for the D4 free account becomes a broadcaster with the bot installed in their own chat (`server/.../AuthService.cs:375-397`).

Change: after the first sign-in, show one screen, "What do you want to do?", with three cards:

- **Run the bot on my channel** installs the bot.
- **Moderate a channel** lists the channels the user moderates that already have the bot.
- **Manage my viewer profile** opens the viewer home (F8).

The recommended card is pre-selected:

- Moderate, when the user already moderates a channel that has the bot installed.
- Run the bot, in every other case.

Only **Run the bot on my channel** creates a channel, subscribes EventSub topics and seeds defaults. The choice can be changed later from the profile menu ("Add the bot to my channel").

#### F2. A two-step self-host wizard that remembers where you were (P3, P2)

Today: 6 steps, in this order: Twitch app, bot account (required, blocks Next), Spotify, Discord, YouTube, Review. The review step asks for a BCP-47 language code and an IANA timezone as free text. Progress lives only in memory, and a reload after step 1 skips the rest of the wizard for good.

Change: the wizard keeps only what cannot be defaulted.

1. **Twitch app.** **Use the shared NomNomzBot app (recommended)** is the pre-selected primary button. "Use my own Twitch app" is a collapsed secondary option with one line: "For full independence from NoMercy. Takes about 5 minutes on dev.twitch.tv." Client ID and secret appear only after expanding it, with numbered steps and the exact redirect URL to paste, plus a Copy button.
2. **Sign in as the streamer.** This creates the channel.

Everything else leaves the wizard:

- The bot account moves to F4.
- Spotify, Discord and YouTube move to the Get started checklist and Integrations.
- Command prefix is `!` with no question asked.
- Language comes from the browser locale, timezone from the browser's zone. Both are editable later in Settings as a dropdown and a searchable picker.

Wizard progress is saved on the server after every step. A reload resumes at the same step with the typed values restored. `onboardingComplete` becomes true only after step 2 succeeds.

#### F3. End setup on a proof, not a dashboard (P2, P7)

Today: after sign-in the user lands on Home. The bot may or may not be in chat, and may or may not be a moderator (on self-host it is only modded when `Twitch:BotUsername` is configured, which the wizard never asks for).

Change: the last screen of onboarding is **Your bot is in your chat**, and it shows live status as it happens:

1. A row per platform: "Joining chat…", then "In chat", then "Moderator" or "Not a moderator yet". It updates from the hub, not by polling.
2. If the bot is not a moderator, show the exact line to type, `/mod nomnomzbot`, with a Copy button and one sentence on why: "Moderators aren't slowed down by Twitch's chat limits." The row turns green as soon as the bot sees the mod grant.
3. A primary button, **Say hi in chat**. The bot types "NomNomzBot is here. Try !commands" (editable before sending) and a small embedded chat shows the line arrive.
4. A prompt, "Now type !ping in your chat." When the bot sees it, the screen confirms "It works. The bot answered in 0.4 s." with the real latency.
5. Two buttons follow: **Set up alerts** (primary, goes to F5) and **Go to dashboard** (secondary).

The screen can be skipped with "I'll do this later", which marks Get started step 2 as not done. Done when a new SaaS streamer reaches the confirmed `!ping` within 2 minutes of the first click.

#### F4. The bot account is optional, and the choice is shown as the chat line it produces (P3, P5)

Today: the bot account step cannot be skipped on self-host. It tells the user to log into Twitch as the bot in the same browser. Then the streamer sign-in uses `forceVerify: false` (`AuthService.cs:172`), so Twitch can silently authorize the bot account as the streamer.

Change:

- The bot types as the streamer's own account until a bot account is connected. The D5 line prefix defaults to `*`.
- Offer the bot account in two places: as an optional Get started step, and in Integrations. Present it as a choice between two rendered chat lines, not as an account concept:
  - "Stoney\_Eagle: \* Thanks for the follow, Ana!" (your account, with marker)
  - "NomNomzBot: Thanks for the follow, Ana!" (separate bot account)
- Both the streamer sign-in and the bot sign-in use `force_verify=true`. After each one, show the account Twitch returned: "Signed in as NoMercyBot\_. Is this your bot account?" with **Yes** and **Use a different account**. If the bot sign-in returns the streamer's own account, refuse it with "That's your streamer account. Sign in with the bot's account instead."
- The bot sign-in instructions say "Open twitch.tv/activate in a private window and log in as the bot there." That way the user's main Twitch session stays the streamer.

#### F5. Defaults that do something on the first stream (P2, P3)

Today: the follow, sub, gift sub, resub, cheer and raid chat lines are on from the first minute. They are on through the platform defaults (`PlatformEventResponseDefaultsSeeder.cs:29-48`), even though each channel row is stored disabled and only follows that default (`EventResponseDefaultsSeeder.cs:85-88`). Nothing tells the streamer, so the first time they learn about these lines is when the bot types one live. Every recognition response for regulars starts off: first-time chatter, returning chatter, watch streak. `!sr`, `!skip`, `!queue`, `!volume` and `!song` are seeded **enabled** with no music provider connected (`DefaultCommandsSeeder.cs:47,90`).

Change:

- Keep the core alert chat lines on, and show them, by name, on the **Set up alerts** screen that follows F3. Each line gets its own toggle and the chat line it produces, rendered in the channel's tone with a sample name: "Welcome to the raid, Ana and her 12 viewers!" The user never discovers a line the bot typed without being told it would.
- On the same screen, offer two recognition responses, pre-checked: **Welcome first-time chatters** and **Celebrate watch streaks**. Returning-chatter greetings stay unchecked, because in a busy chat they are the ones most likely to read as spam.
- Overlay output and sounds for these events stay off until the user adds the alert overlay (Get started step 3).
- Seed music commands **disabled**. When the first music provider connects, show one prompt: "Turn on song requests? Viewers can use !sr in chat." with **Turn on** and **Not now**.
- Seeded fun presets (`!8ball`, `!hug`, ...) stay enabled, but are tagged "Starter" in the Commands list. They do not count as the user's own commands for the Get started checklist. Today they hide that card entirely.

#### F6. Ask for Twitch permissions at the moment they are needed (P4)

Today: the Features page shows raw scope strings ("Required scopes: channel:read:redemptions ...") and a **Grant scopes** button on every row. Scopes appear in four places (the Integrations banner, Settings Permissions, Settings White-label and Features). Toggling a feature never checks scopes, so it fails later, at use.

Change:

- Toggling on a feature that lacks a scope opens a small inline step instead of switching on: "Channel points needs permission to read and manage your rewards on Twitch." with **Allow on Twitch**. After the grant returns, the toggle completes by itself. Cancelling leaves it off.
- Scope strings move behind a "Technical details" disclosure.
- Keep one Permissions view (in Settings). The other three places link to it.

#### F7. Honest errors and a fast return (P7)

Today: an unreachable server reads "Sign-in failed. Please try again." An encryption-key change shows "Your Twitch connection has expired". Expired, denied and failed device codes share one message. Every load, returning ones included, holds the splash for at least 1.2 s.

Change:

| Cause | Message | Action |
| --- | --- | --- |
| Server unreachable | "Can't reach your bot server at bot.example.com." | Retry; on desktop also Use a different server; always Sign out |
| Encryption key changed | "Your bot's saved sign-ins were reset because its encryption key changed." | Reconnect Twitch, then Reconnect bot account |
| Device code expired | "That code expired after 10 minutes." | Get a new code |
| Device code denied on Twitch | "Twitch says access was declined." | Try again |

- A returning user with a valid session sees the shell at once with skeleton content, no minimum splash time.
- The "Backend URL" field shows only in the desktop app, never on the web.

#### F8. A viewer's first visit is about them (P11)

Today: a pure viewer sees an empty channel switcher and "You're not connected to any channel yet" (`strings.xml:19`). Participant home calls a Moderator-only stats endpoint and shows the 403 text.

Change: the viewer home lists every channel on this instance where the viewer has history. One card per channel shows the balance (with the currency name), watch streak, rank on the leaderboard, and current song request, if any. Below the cards come the cross-channel settings: TTS voice, pronouns, linked platforms, and data and privacy. A viewer with no history sees "Chat in any channel that uses NomNomzBot and it will show up here" with a list of channels that are live now.

### Dashboard home and navigation

The home page looks the same live and offline, and the sidebar shows a broadcaster 45 pages in 9 groups, all expanded. The changes below give the home page two modes and cut what each persona sees to the pages they use. "Today" lines describe the removed KMP app (the Vue dashboard in `dashboard/src` replaces it); re-check each against the Vue page before building.

#### N1. Persona-shaped sidebar (P8)

Today: every page the role can read is listed, 45 for a broadcaster, 37 for a moderator. Groups with more than two pages start expanded. Chat holds 12 unrelated pages, including Overlays, Pipelines and Code Scripts.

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
- Every group starts collapsed except Pinned and the group holding the active page. The expanded state is saved per user. Setup opens in one click (fixes a two-click toggle).
- No two pages share an icon (today ChatTriggers/EventResponses, Timers/Schedule and MultiChat/Community do).

Done when a fresh broadcaster sees at most 8 pinned items plus collapsed group headers above the fold at 1080 px height, and a moderator never sees Followers, Subscribers or Donations tiles.

#### N2. Command palette (P4, P9)

Today: there is no search and no keyboard shortcut anywhere in the shell.

Change: Ctrl+K (Cmd+K on macOS) opens a palette from any page. It also opens from a search field at the top of the sidebar.

- It searches five kinds of result: pages, actions, viewers, commands and channels.
- Actions take arguments inline: `timeout <name> 10m`, `ban <name>`, `title <text>`, `ad 60`, `clip`, `marker`, `skip song`, `raid <channel>`.
- When the query is empty, it lists the last 5 used items first.
- Each result row shows its shortcut, so users learn the shortcut by using the palette.
- An action that needs a role the user lacks is listed greyed with "Needs Editor" instead of hidden. Users then learn why they cannot do it.

Done when every live action in the H3 table can be run from the palette without touching the mouse.

#### N3. Queue badges on nav items (P7, P10)

Today: nav items carry no counts, so a growing queue is invisible until someone opens the page.

Change: show a numeric badge on Queue (M6, which absorbs held AutoMod messages, TTS approvals, media share, unban requests and reports) and on Song Requests. The count comes from the same live push that updates the page.

- The badge is neutral grey while the oldest item is under 60 seconds old.
- It turns accent once the oldest item passes 60 seconds. Waiting viewers are the thing worth noticing.
- A collapsed group shows the sum of its children's badges on the group header.

#### N4. Channel switching for moderators of many channels (P8, P9)

Today: the switcher is an unsorted dropdown. Switching replaces the whole shell with a splash. The header's live dot is hardcoded green. The channel is not in the URL.

Change:

- Sort the list as live channels first (by viewer count), then the rest alphabetically.
- Show a search field once the user has more than 5 channels.
- Ctrl+1 to Ctrl+9 jump to the first nine channels in that order.
- Switching keeps the sidebar and the current page. Only the content area shows a skeleton while it loads. If the target channel lacks the current page, open its Dashboard and show the toast "Commands isn't available on \<channel>".
- The header dot is red when the channel is live and grey when offline. It updates from `StreamStatusChanged`.
- Put the channel in the URL: `#/c/<channel-login>/<page>`. A link shared between two moderators then opens the same channel and page.
- Remove the duplicate identity block at the bottom of the sidebar. The profile menu moves into the channel header's dropdown.

#### N5. No silent route fallback (P7)

Today: an unknown or forbidden route quietly lands on Dashboard.

Change: render the requested page's title with one line, "You need Editor or higher to open Pipelines. Ask the broadcaster for access.", and a **Back to Dashboard** button. Browser Back on the first shell page must not sign the user out. Instead it shows "Press Back again to sign out" for 3 seconds.

#### H1. Two home layouts: Prep and Live (P1)

Today: the layout never changes. `StreamStatusChanged` only flips `isLive`. After going live, uptime shows "—" and the viewer count stays frozen until a reload. Eight equal stat tiles sit above the live state.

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
4. **Active poll or prediction**, while one runs: live bars per option, time left, and an **End** button. This replaces the xs text line and the separate Chat poll card.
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

#### H2. Get started checklist that shows progress (P2, P3)

Today: three rows ("Connect an integration", "Create your first command", "Build a pipeline") appear only while all three are empty, and the card vanishes as soon as one exists.

Change: the card shows 5 steps with a progress bar that starts at 1 of 5 because signing in counts as done. Starting a list already in progress makes people more likely to finish it.

1. Signed in.
2. See the bot answer in your chat (F3).
3. Add your alert overlay to OBS.
4. Turn on a follow alert.
5. Make your first custom command (seeded starter commands don't count).

Each step deep-links to the exact control, and each completes from real state, never from a click on the checklist. "Build a pipeline" leaves the list: it is an advanced tool, not a first step. The card can be dismissed with "Hide for now" and stays hidden for 7 days. It disappears for good at 5 of 5, after a one-time "You're set up" message.

#### H3. Live actions: fewer clicks, honest availability, the right safety (P6, P9)

Today: a moderator sees 4 of 7 tiles greyed out. Raid, Ad and Clip are offered offline and then fail with a toast. Cancel Prediction refunds every bet with no confirm.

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

- Raid search accepts any channel by name. Before typing, it lists live channels the streamer follows, sorted by viewers. Today it only searches the channel's own past chatters.
- Tags in Edit title become chips with autocomplete. Free comma-separated text goes.

#### H4. One attention system, two placements (P10)

Today: the sidebar trigger and the Home inbox each fetch attention separately, so dismissing in one leaves the other stale.

Change: one shared store feeds both placements, and a dismiss in either updates both at once. Each item carries one of three severities, and the severity alone decides how loud it is:

- **Critical** (only while live): the bot is out of chat on any platform, an enabled overlay disconnected, or the bot token died. It shows a toast that stays until dismissed and plays an optional sound, off by default.
- **Action** (held AutoMod messages, queues past 60 s): badge and inbox row only.
- **Info** (an integration needs reconnecting while offline, an update is available): inbox row only, never a badge.

The Reauth dialog must not open as a blocking modal while the stream is live. Live, it becomes a Critical inbox item with **Reconnect Twitch**. Offline, the modal stays.

#### H5. A home for moderators (P1, P8)

Today: moderators get the streamer's home, with follower, sub and donation tiles and greyed actions.

Change: a user whose role on the active channel is below Editor gets **Mod home**.

1. **Live now**: every channel they moderate that is live, one row each with viewers, held AutoMod count, review-queue count, and an **Open chat** button.
2. The active channel's held messages and queues.
3. Their own last 10 mod actions across channels, each with Undo where the action allows it.

The hub must stay subscribed to queue counts for every live moderated channel, not only the active one, so the counts are live.

### Commands, event responses and pipelines

The seven authoring editors (Commands, Event Responses, Alerts, Chat Triggers, Timers, Random Responses, Quotes) each save, validate and insert variables differently. Only one, the built-in reply editor, shows the chat line the user is writing. Every editor closes before the server answers, so a failed save loses the form. A click on the dimmed background throws away a whole form without asking. The changes below give every editor one contract and put the chat line in front of the user while they write.

#### A1. One editor contract (P5, P6, P7)

Today:

- Primary buttons are a text button in Commands, Alerts, Triggers and Timers, but a filled button in Event Responses.
- Create is labelled "Create" in three editors and "Add" in three others.
- Alerts shows no toast on success.
- `Dialog` closes on a scrim click, and no editor tracks unsaved changes.

Change: every authoring editor follows these rules.

1. **One filled primary button**, bottom right. It reads "Create command" for a new item and "Save changes" for an edit. The noun changes per editor; the verbs never do.
2. **The editor stays open until the server answers.** While waiting, the button shows a spinner and the form is read-only. On success it closes and the toast reads "Command !socials created · Undo". On failure it stays open, the input is kept, and the error appears above the button with **Try again**.
3. **Leaving a changed form asks first.** A scrim click, Escape, browser Back or a sidebar click on a form with changes opens "Discard your changes to !socials?" with **Keep editing** (primary) and **Discard**. An unchanged form closes without asking.
4. **A disabled primary always says why.** Under the button, one muted line names what is missing: "Add a name and a response to create this command."
5. **Errors appear after the user leaves a field, never on open.** Today the Commands name field is red the moment the dialog opens.
6. **Undo instead of "can't be undone".** Deleting a command, timer, trigger, quote or random list deletes it at once and shows a toast for 10 seconds: "Deleted !socials · Undo". If anything depends on the item (a pipeline, a timer, a reward), a dialog lists those dependents first, using the existing blast-radius dialog. Merge the two duplicate `BlastRadiusLoadState` types into one.
7. **Same words for the same thing:** "Who can use it" everywhere (not "Who can trigger it"), and "Pipeline" everywhere (not "Bound pipeline" or "Run pipeline (optional)").

Done when a test that fails the save request leaves every editor open with its input intact, and a scrim click on a changed form always prompts.

#### A2. "What chat will see" beside every response (P5)

Today: only the built-in replies dialog renders a live preview. Commands, Event Responses, Alerts, Chat Triggers and Timers show raw template text only.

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

#### A3. Variables are picked, never remembered (P4)

Today:

- The helper link is deliberately muted.
- It appends the token at the end of the text instead of at the cursor. Commands adds no space, Event Responses adds a smart space, and Timers always lands in the last message row.
- Chat Triggers hard-codes "Reply (uses {user}, {args})" in its label.
- Pipeline help text teaches `{{user.name}}` (strings at S:2970, 3064, 5005, 5007, 5017, 5195), but the resolver only reads single braces (`TemplateResolver.cs:1377`). A user who follows the help sends the raw text to chat.

Change:

- Typing `{` in any template field opens an autocomplete at the cursor. It lists only the variables valid in that context (for example, the event type for event responses). Each row shows the name, one line of meaning and the sample value: `{user}`, "Who ran the command", "Ana".
- The muted link becomes a visible **Insert variable** button beside every template field, including each random-response row and each timer message row. It inserts at the cursor of the focused field, adding a space only when the neighbouring character is not already a space or punctuation.
- Correct every `{{ }}` help string to single braces.
- The same picker serves Commands, Event Responses, Chat Triggers, Timers, Random Responses and pipeline step fields. Retire the hard-coded label.

#### A4. Commands: write the reply first, decide the machinery later (P3, P8)

Today: the dialog asks **Command type** (Text response / Pipeline / Code script) as its third field, before anything is written. It always shows 12 or more controls, with no advanced section. Cooldown defaults to 0.

Change: the form order becomes:

1. **Command**: the name, with the channel's prefix shown as a fixed adornment (`!`), so users type `socials`, not `!socials`.
2. **Response**: the text, with the A2 preview and a **Random responses** segmented control ("One reply" / "Pick one at random").
3. One compact row with **Who can use it** (default Everyone) and **Cooldown** (default 5 s per viewer, 0 s for the channel). A per-viewer default stops one viewer from spamming without blocking everyone else.
4. **More options**, collapsed: aliases, prefix override, match mode and pattern, channel-wide cooldown, enabled on create.

Type choice leaves the top of the form.

- Under Response, a link reads "Needs logic, sounds or overlays? Turn this into a pipeline." Clicking it creates a pipeline whose first step sends the text already written, binds it to the command, and opens it in the pipeline editor. Nothing typed is lost.
- "Run a code script instead" sits inside More options.
- Aliases get the same collision check as names. An alias that matches a built-in or another command shows the existing shadow warning.

The empty Commands page shows 6 starter cards instead of "No commands yet": `!socials`, `!discord`, `!schedule`, `!lurk`, `!so`, `!rules`. Each opens the form pre-filled, with the preview already rendered. When a search finds nothing, the page says "No command matches 'xyz'" with **Create !xyz**, not the empty-state text.

#### A5. Event Responses absorbs Alerts and speaks in plain events (P4, P8)

Today: Alerts and Event Responses edit the same event-keyed rows with different powers. Creating an alert takes the event type as free text, so the user must know raw keys like `channel.subscription.gift`.

Change:

- Remove the Alerts page; its route redirects to Event Responses with the **On-stream alerts** filter on (N1).
- Each Event Responses row is one sentence in plain words: "When someone follows", "When someone gifts subs", "When a raid arrives". No raw keys anywhere in the UI.
- Each row's right side shows its outputs as chips: Chat, Overlay, Sound, TTS, Pipeline. Off outputs appear as outline chips. The row also shows when it last fired ("2 h ago").
- **Test** on a row fires a sample event through the real path. The chat line goes to the A2 preview only, unless the user picks **Also send to chat**. The overlay test goes only to the alert widget, not every subscribed widget. Today it fans out to the whole channel.

#### A6. Triggers and timers that read as sentences (P5, P7)

Today:

- The pipeline switch in Chat Triggers is disabled when the channel has no pipelines, and Timers hides its picker in the same case.
- An out-of-range timer interval silently disables Save.
- A timer opened for editing re-seeds its fields when the detail finishes loading, overwriting anything typed in the meantime.

Change:

- Under each trigger and timer form, show a one-sentence summary that updates as fields change, for example:
  - "When anyone says *discord* (any case), the bot replies once every 30 s at most."
  - "Every 30 minutes, if at least 5 chat messages arrived since the last one, the bot types one of 3 messages in order." Numbers in a sentence are read correctly far more often than numbers in separate fields.
- The pipeline option is always visible. With zero pipelines it offers **Create a pipeline** inline, as Commands already does through `PipelineBindPicker`.
- An out-of-range interval shows "Pick between 1 and 1,440 minutes" under the field.
- The edit form shows a skeleton until the detail loads, and only then becomes editable.
- Each timer row shows its next fire time live: "Next in 12 min", or "Waiting for 3 more chat messages".

#### A7. Pipelines: one draft, tested as written (P5, P6)

Today:

- Create makes an empty graph and returns to the list, so the user must find it and open it.
- A step's "Save" only edits memory, while "Save chain" persists. **Back** discards silently.
- Removing a block deletes its whole subtree immediately.
- **Test** runs the last saved version, not the draft on screen. Its sample variables are typed as `key=value` lines.
- A hub `pipelines` change reloads the list and can throw the user out of the editor.
- Six equal buttons (Step, If, Switch, Loop, Random, Try) compete in the header.

Change:

- **New pipeline** opens a picker with 6 templates ("Shoutout when a raid arrives", "Sound and chat line on a reward", "Welcome first-time chatters", "Song request with a cost", "Timed giveaway reminder", "Clip on a command") plus **Blank**. It then opens the editor directly.
- **One save level.** Step dialogs apply to the draft with **Apply**. The editor header shows an "Unsaved changes" chip and one filled **Save pipeline** button. The draft is kept in local storage after every change, so a reload offers "Restore your unsaved draft from 21:14?". Back with unsaved changes uses the A1 prompt.
- Removing a block happens at once, with "Removed If block and 3 steps inside it · Undo". Ctrl+Z and Ctrl+Shift+Z step through the draft's history.
- **Test** runs the draft on screen. Sample inputs become a form generated from the trigger's variables, pre-filled with realistic values the user can change. The result shows the chat lines in the A2 style, then each effect in order with its timing.
- A save by someone else while the editor is open shows a banner, "Ana saved a newer version of this pipeline 1 min ago", with **Load theirs** and **Keep mine**. The editor is never replaced underneath the user.
- Replace the six header buttons with one **Add step** button. It opens a searchable palette grouped into Chat, Media, Moderation, Economy, Integrations and Logic. If, Switch, Loop, Random and Try live under Logic.

#### A8. Smaller fixes in the same area

- Code Scripts says "Versioned Lua scripts" (S:1920) but runs JavaScript on Jint. Change the copy to JavaScript. New scripts start from a template picker ("Reply with a random fact", "Call a web API", "Keep a counter"), not an empty textarea.
- Rename "Pick Lists" to **Random Responses** in every label, dialog and doc, matching the nav. The token `{list.pick.<name>}` stays.
- Quotes: Game becomes a category picker that defaults to the current game. The form shows the `!quote` line it will produce, through A2.

### Overlays and OBS

Getting an alert onto the stream means working in two apps at once with no guidance on the OBS side. Today a streamer collects up to four kinds of OBS URL from four pages: one per widget on Overlays, the bridge on OBS, the TTS overlay on TTS, and VTube Studio (whose bridge URL lives on a separate server page). The changes below make OBS setup a guided loop that ends in a visible test alert.

#### O1. Install ends inside OBS, not on a list (P2, P7)

Today: installing from the gallery closes the dialog and reloads the list, with no message and no next step. The row then offers a URL with a Copy chip, and nothing explains what to do with it in OBS.

Change: after **Install**, a panel opens on the new widget, **Add to OBS**.

1. **When the OBS connection is set up:** one primary button, **Add to my current scene**. It creates the browser source through obs-websocket (`CreateInput`) at the widget's declared size and names it "NomNomzBot · Follow alert".
2. **Otherwise:** the URL with **Copy**, the size to enter ("Width 1920, Height 1080", from the widget manifest) and three numbered steps with OBS's own words: "In OBS, click + under Sources", "Choose Browser", "Paste the URL and set the size above".
3. **In both cases:** a live line, "Waiting for OBS to load this widget…", turns into "Loaded in OBS" from the presence signal the row already uses. **Send a test alert** then becomes the primary button.

The panel closes only when the user closes it. Get started step 3 completes on the first presence signal, not on Install.

#### O2. One place for every OBS source (P4, P8)

Today: OBS URLs live on Overlays, OBS, TTS and an unbuilt VTube Studio view, in two sidebar groups.

Change: the top of Overlays gets an **OBS sources** panel. It lists every browser source this channel needs: each enabled widget, the TTS overlay, and the OBS bridge if the bridge mode is on. Each row shows a status ("Loaded in OBS 2 min ago", "Never loaded", "Last seen 3 days ago") and **Copy**, and with an OBS connection also **Add to scene**. The TTS and OBS pages link to this panel instead of showing their own URLs.

#### O3. Token rotation never blanks the stream by surprise (P6)

Today: the per-widget **Rotate URL** keeps the old URL working for 15 minutes and shows old and new side by side (good). The channel-wide **Rotate token** swaps immediately with no grace period (`server/.../ChannelService.cs:697-716`), and leaves the user to re-copy every row by hand.

Change:

- The channel-wide rotate also keeps the old token valid for 15 minutes.
- Afterwards it shows the OBS sources panel (O2) in "update" mode, with a countdown, "Old URLs stop working in 14:32", and each row marked "Updated" as OBS loads the new URL.
- With an OBS connection, a primary **Update all sources in OBS** rewrites every source's URL through `SetInputSettings`.
- The confirm dialog states the count: "Rotate the token for all 7 OBS sources?"

#### O4. Widget rows show status and the two things people do (P8)

Today: each row carries up to 10 controls (Settings, Edit code, Test, Update or Reset, Versions, Rename, Clone, Rotate URL, Delete, toggle). **Settings** only exists for system widgets, so gallery widgets can only be configured by editing code.

Change:

- A row shows the name, a status chip (Loaded in OBS / Not in OBS), the enable toggle, **Test** and **Configure**. Everything else moves to a row overflow menu.
- **Configure** opens a form generated from the widget's declared settings for every widget, gallery widgets included. **Edit code** is reached only through **Clone to edit**, so the installed widget always stays updatable.
- Words follow the glossary: the page and nav say **Overlays**; each item is a **widget**; the header button reads **Add widget**, and its dialog "Add a widget". Retire "Create Overlay" and "Create Overlay Widget".
- Test alerts use a real recent viewer's name and plausible numbers. Today a test renders "Someone" and "0 viewers", which looks broken on stream.

#### O5. OBS page: connect first, controls second (P8, P6)

Today: 14 cards on one scroll, from Connection to "Raw request batch" and "Vendor request". **Stop streaming**, **Stop recording** and **Rotate bridge token** fire with no confirmation.

Change:

- Three tabs: **Connection** (default until connected), **Live control** (scenes, stream and record, audio mixer, studio mode; default once connected) and **Advanced** (filters, source actions, hotkeys, screenshot, raw and vendor requests).
- **Stop streaming** confirms with the real consequence: "End the stream for 1,234 viewers?" and the button **End stream**. **Stop recording** uses the 5-second delayed send with Undo (X2).
- **Rotate bridge token** gets the same 15-minute grace and update flow as O3.
- The connection hint shows the OBS menu path as numbered steps, and the password field has a **Paste** button.

### Moderation and live-stream flows

A moderator cannot see who someone is from the chat. Names are not clickable, and warnings and notes exist only behind a banned-user row. The feed scrolls to the newest line on every message, so during a raid the line being acted on moves away. Most actions give no visible result. Confirmation weight does not match the stakes: a delete and a ban across every moderated channel both cost 3 clicks, while Ban on a held message fires in 1 click with no confirm. The changes below put context and reversibility at the point of decision.

#### M1. A user card one click from any name (P4, P9)

Today: no user card exists in Chat or Multi-Chat. Looking someone up means leaving the chat for Viewers. The profile there offers Ban and Unban only. Warn, notes and standing are reachable only from a banned-user row.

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

#### M2. Act at the speed of chat (P9)

Today: there are no moderation shortcuts anywhere. Timeout from chat is always 600 s, with no reason.

Change:

- Hovering or keyboard-focusing a chat line shows three icons beside the existing "…" button: Delete, Timeout and Ban. The "…" stays, so touch users and anyone who does not hover keep every action.
- The Timeout icon's dropdown lists the presets. A single click uses the channel's default duration, 10 m unless changed in Enforcement Rules.
- **Keyboard mode**:
  - J and K select the previous and next line. Selecting pauses auto-scroll (M3).
  - D deletes, T opens the timeout presets (1 to 4 pick one), B bans, W warns, U opens the user card.
  - Escape returns to live scroll.
  - Pressing ? lists all shortcuts.
- Reason chips (Spam, Bot, Harassment, Hate, Off-topic) sit under the ban and timeout controls. One click fills the reason; typing stays possible.

#### M3. The feed holds still while you aim (P9)

Today: both feeds jump to the newest line on every message, unconditionally.

Change: auto-scroll pauses while any of these is true:

- the pointer is over the feed;
- the user has scrolled up;
- a line's menu or the user card is open;
- keyboard mode has a line selected.

While paused, a pill at the bottom counts new lines, "27 new messages", and clicking it resumes. Auto-scroll resumes on its own 3 seconds after the pointer leaves the feed, unless the user scrolled up.

#### M4. The line shows what happened to it (P7, P6)

Today: after a delete or timeout the whole feed reloads. After a ban nothing visible happens, and the network-ban result is ignored. The toast API has no action slot.

Change:

- No feed reload after an action. The acted-on line changes in place.
- A deleted message becomes "Message deleted by Ana", shown to moderators only, with the original text revealed on click.
- A timed-out or banned user's lines turn muted and carry a tag: "Timed out 10 m by Ana · Undo" or "Banned by Ana · Undo". Undo is available for 10 seconds. It runs the real inverse (remove timeout, unban) and the tag updates to "Undone by Ana".
- Every other moderator's dashboard shows the same tag from the hub `ModAction` push. Two moderators then never act twice on the same person.

#### M5. Confirmation matches the blast radius (P6)

Today: three different weights for the same action. The Chat ban confirms. The held-message Ban and Block term fire in 1 click. A ban across every moderated channel costs the same 3 clicks as a local one.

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

Moderation calls carry the platform of the line they came from. Today they carry only a Twitch user id, so an action on a Kick or YouTube line can target the wrong account.

#### M6. One queue for everything waiting on a moderator (P10, P11)

Today: held AutoMod messages are spread over three surfaces (the Home dialog, the Queue page and the attention badge), each showing different context. The TTS queue sits in the fifth tab of the TTS page, loads once and never refreshes. Its entries expire after about 10 minutes, with no countdown. Media Share ignores new submissions until a mod acts. The attention badge counts AutoMod holds only.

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
- TTS rows show the original text to moderators, with the censored parts highlighted, not only the censored version.
- Keyboard: J and K move, A approves, D denies, and U opens the user card.
- Everything updates from hub pushes; nothing loads once.
- An empty queue says "All clear" with the time of the last change, so an empty list cannot be mistaken for a failed load.
- A **Channel** filter offers "All channels I moderate", so a moderator of many channels works one list.

#### M7. A spam wave has a one-screen response (P9, P10)

Today: Shield mode is one click on Chat (good). Clear Chat sits on the Moderation desk only. Nothing in the feed can act on "everyone who sent this".

Change:

- When the message rate passes 3 times the stream's 10-minute average, or more than 20 first-time chatters arrive within 1 minute, a banner appears over the chat: "Chat is spiking." It offers **Shield mode**, **Followers-only 10 m**, **Slow 30 s** and **Dismiss**. Each button shows its on state once active ("Slow · 30 s").
- A chat line's menu adds **Delete all like this** (same normalized text, last 2 minutes) and **Time out everyone who sent this**. Each shows the count before running ("Time out 18 users for 10 m?"), then reports the result with Undo.
- Ctrl+Shift+S toggles Shield mode from any page.
- Chat mode pills show a filled state when on, with the value inline, per the Sleak review: "Slow · 30 s", "Followers · 10 m".

#### M8. Song request moderation acts on the request, not its position (P6)

Today: Remove, Ban track and Skip act on a queue position. A queue that shifts while a confirm dialog is open can remove the wrong song. There is no way to stop one viewer from requesting.

Change:

- Actions target the request id.
- Remove uses the 10-second Undo instead of a confirm.
- Each row's menu adds **Block Ana from song requests** (for this stream, or permanently).
- The requester's name opens the user card.

### Integrations, settings and configure-once pages

Broken connections fail where nobody looks. A Spotify 401 reads as "nothing playing". Every expired card says "Kick chat is paused", whatever the provider. Discord has no real test post. Settings is one non-scrolling page of 10 cards, with Delete channel beside Join channel. The changes below give each connection a provable health state, and give Settings a shape that keeps danger separate.

#### I1. Every connection proves itself (P7)

Today:

- `IntegrationCard` uses one string for every provider: "Reconnect needed — Kick chat is paused".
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

#### I2. Viewers never see the streamer's problem (P11)

Today: when Spotify is disconnected, a viewer's `!sr` gets "Couldn't queue … the music connection needs to be reconnected." A disabled game tells viewers to "turn it on under Economy → Games" (`ToneTemplateCatalog.Core.cs:281`).

Change: every chat line answers the viewer's situation, not the owner's. Owner text goes to the attention inbox.

- Song requests with a broken provider: the viewer sees "Song requests are paused right now." The streamer gets the I1 attention item.
- A disabled game: the viewer sees "!slots isn't on in this channel." Owner setup copy only appears in the dashboard.

#### I3. Settings in tabs, with danger kept apart (P8, P6)

Today: 10 cards in one column that does not scroll, so the lower cards are cut off. Delete channel and Reset configuration sit in "Channel management" next to Join channel. Language and timezone are free text ("BCP-47 code", "IANA name").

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

#### I4. Discord announcements in one guided pass (P2, P5)

Today: three gates in two places (connect on Integrations, "Approve consent" with a typed "Discord user ID", then a master switch). Preview renders only.

Change: one flow on the Discord page, each step unlocking the next:

1. Connect a server.
2. Pick the announcement channel.
3. Write the go-live message with the A2 preview, rendered as a Discord embed.
4. **Send test post**, which posts for real and links to the message.
5. **Turn on announcements**.

Consent is taken from the OAuth identity of whoever connected the server. No ID is typed.

#### I5. Disconnects and other one-way doors (P6)

Today: the Bot account Disconnect, Channel Points "Take control" and Bundles "Overwrite" run without a confirmation.

Change:

- Every disconnect uses the existing counted blast-radius dialog. The bot account version names the visible consequence: "The bot will type as Stoney\_Eagle with the \* marker until you connect another bot account."
- Take control states what changes on Twitch.
- A Bundles import with Overwrite lists the items it will replace before running.

#### I6. Names that match across pages (P12)

- The page header "Rewards" becomes **Channel Points**, matching the nav.
- The public song request link lives only on Song Requests, called **Public request page**. Music links there. Rotating it keeps the old link working for 15 minutes, as widget URLs do. (The page itself must first be served: today `/sr/{token}` falls through to the dashboard, ledger L3.)
- Roles and permits: rename "Permits" to **Individual permissions**, with the subtitle "Give one person one extra ability without changing their role." Show action keys as grouped plain labels ("Moderation · Ban users"), not `moderation:ban`. Keep one way to grant a single ability; remove the duplicate member-level "Grant".
- Features rows show a plain name and one line on what the feature does. The raw `featureKey` and scope strings go behind "Technical details" (F6).
- TTS: entering a BYOK key asks "Use this key for TTS now?" and sets the dispatch mode and provider in one step. Today that takes two settings on two tabs. Per-viewer voice picks the viewer by name search, not by "Viewer Twitch user ID". Moderators land on the TTS page's Queue tab when items are waiting.

#### I7. Economy is set up before it is operated (P2, P3)

Today: the Economy page opens on a config card, then leaderboards, accounts and holders. **Earning rules**, the step that makes the economy do anything, sits below the operational views. Watch-time earning is seeded disabled.

Change:

- While the economy is off, the page shows a three-step setup:
  1. Name your currency, singular and plural, with a live sample: "1,240 Nomz".
  2. Choose how viewers earn, with watch time pre-selected at a suggested rate and chat activity as an option.
  3. Choose what they can spend on (games, store, song requests).
- **Turn on economy** finishes it, and only then do the operational views appear.
- Once on, the currency name appears in every chat line that mentions an amount (V5).

### Viewers in chat

A viewer judges the bot in about two seconds: it either answers or it seems broken. Today the bot is silent in exactly the moments a viewer most needs an answer: entering a giveaway, winning one, joining a heist, redeeming a reward that fails, buying from the store. When it does answer, it often leaves out the one fact that would stop the viewer retrying, such as how long the cooldown has left or who may use a command. Built-in cooldowns are channel-wide, so the second viewer to type `!sr` is told they are on cooldown for something they never did (`ChatMessageHandler.cs:286-289`). Each retry earns another bot reply. The changes below make every attempt end in a short, specific answer, without flooding chat.

#### V1. Every attempt gets an answer that stops the retry (P7, P11)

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

#### V2. Song requests show your place in line (P11)

Today: an accepted `!sr` gives the track and link, with no position or wait (`SongRequestBuiltin.cs:114`). Nothing tells a requester when their song starts. A duplicate request reply always blames "someone".

Change:

- Accepted: "Added Song by Artist. You're #4, about 12 min." The wait is the sum of the remaining track lengths ahead.
- **Now playing for you**, on by default: "@Ana your request Song is playing now." Two requesters in a row are merged into one line.
- A duplicate names the original requester's display name.
- `!queue` shows the viewer's own position first ("You're #4 with Song"), then the next 3 songs.
- The "lost at the provider" notice becomes a normal, re-wordable, toned reply slot. Today it is a hard-coded English line (`SongRequestLostAtProviderChatNotice.cs:38`).

#### V3. Giveaways and live games happen in the open (P11)

Today: opening a giveaway is not announced. Entering is silent, and so is a rejected entry. When winners are drawn, nobody in chat is told (`GiveawayDrawnEvent` has no consumer). A winner claims by chatting, and gets no reply (`GiveawayKeywordListener.cs:108-137`). Heist joins and results show only on the overlay.

Change:

- **Open**: "Giveaway open: type !join to enter. Followers only, ends in 5 min."
- **Entries are confirmed in batches**, not one reply each, so a busy giveaway cannot flood chat: every 15 seconds, while new entries arrive, the bot types "Ana, Bo and 12 others are in. 54 entries so far." Seeing the count grow shows the giveaway is real and busy, which draws more entries.
- **A rejected entry** gets one reply per viewer per giveaway: "You need to follow to enter." The current "deliberately silent" rule exists to avoid flooding; the per-viewer limit solves that without leaving the viewer guessing.
- **Draw**: "Winner: @Ana, picked from 54 entries. Ana, type anything in chat within 60 s to claim." The draw method (uniform random, or weighted by tickets) is stated on the giveaway's public page.
- **Claim**: "Ana claimed the prize. Congrats!" No claim in time gives "No claim from Ana. Drawing again…", then the next draw.
- **Live games**: joins use the same 15-second batch line, a full round says "The heist is full (12/12)" once, and the result gets one summary line in chat as well as the overlay.

#### V4. Points are never taken for nothing (P11)

Today: a redemption for a reward that is disabled locally does nothing, though Twitch has already taken the points (`RewardRedeemedHandler.cs:84-92`). A failing pipeline is only logged. Store purchases take currency and run nothing.

Change:

- When a redemption cannot run (reward off locally, pipeline failure, missing integration), cancel the redemption on Twitch so the points go back, and reply: "Your points are back. That reward isn't working right now."
- Store purchases refund automatically on failure, with the same reply.
- Each failure also raises an attention item for the streamer, naming the reward.

#### V5. Viewers can find what exists and see their standing (P4, P11)

Today: `!commands` lists every enabled trigger as a flat, comma-separated line with no descriptions, wrapping across messages (`CommandsBuiltin.cs:85-180`). There is no `!points` or `!balance`. `!leaderboard` shows raw Twitch ids instead of names (`EconomyLeaderboardService.cs:146-154`). `!mydata` points to a page viewers cannot open.

Change:

- `!commands` replies with the 8 most-used commands the viewer can run, then a link: "All commands: nomnomz.bot/c/stoney\_eagle". The link opens a public commands page listing each command with its description, who can use it, and its cooldown.
- Add a built-in `!points` (alias `!balance`): "@Ana you have 1,240 Nomz, #12 in this channel."
- `!leaderboard` shows display names.
- `!mydata` links to the viewer home's data page (F8), which a viewer can open.
- Every chat line about an amount uses the currency name: "You won 120 Nomz on slots. Balance: 1,360 Nomz."

#### V6. The bot never spams and never answers late (P10)

Today: every send waits in one 20-messages-per-30-seconds bucket (`TokenBucketChatSendQueue.cs:11`), and nothing is ever dropped. During a raid or a follow burst, notices and thank-yous queue up, and replies to commands arrive long after the viewer asked.

Change: every outgoing line gets a priority.

| Priority | Lines | When the queue backs up |
| --- | --- | --- |
| 1 | Direct replies to a command | Always sent |
| 2 | Thank-yous and alerts | Merged during bursts: "Thanks for the follows, Ana, Bo and 6 others!" |
| 3 | Notices (cooldown, permission, typo hint) | Dropped when the oldest queued line is more than 5 s old |
| 4 | Timers and announcements | Skipped for this cycle |

Any line still unsent 30 seconds after its trigger is dropped, not sent. A late answer reads as the bot misfiring.

#### V7. Regulars feel noticed (P11)

Today: follows, subs and raids get personal thanks (good). First-time chatter, returning chatter and watch streak responses all start off.

Change:

- First-time chatter welcome and watch streak milestones are offered pre-checked during setup (F5).
- Greetings are limited to one per viewer per stream.
- The thank-you for a sub anniversary names the months ("6 months, Ana!"), which already exists in the resub line.
- Every recognition line can be re-worded per tone, like the other reply slots.

### TTS end to end

With default settings, a new channel's TTS is on, open to everyone, unmoderated and allows 500 characters, yet it makes no sound on stream. The default plane WAS `client_edge` (`Domain/Tts/Entities/TtsConfig.cs:40`), which spoke through the browser's `speechSynthesis`; the overlay SDK itself said OBS does not capture that audio (`OverlaySdkController.cs:329-331`) while the dashboard reported "Test sent to the overlay". Decided 2026-10-05 (owner: "edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away"): the standard is bot-synthesized Edge audio (`self_host`), the browser voice is gone from the app and the specs, and a stored `client_edge` reads as `self_host`. Around that sit four more gaps:

- No test in the dashboard plays audio. The synthesized `audioBase64` is never read.
- Nothing triggers TTS until the streamer hand-builds a pipeline with a `play_tts` step and the undocumented `{input}` variable.
- There is no fast way to silence it, and moderators cannot use its playback controls at all.
- A viewer whose message is rejected, expires or fails is never told, and never gets points back.

The changes below make TTS heard, safe by default, stoppable in one press, and honest with the viewer who paid for it. Server paths are relative to `server/src/`, dashboard paths to `app/.../dashboard/`.

#### T1. The default setup is heard on stream (P2, P7)

Today: see above. Edge and Azure catch their own errors and return empty audio, so the Edge fallback in `TtsService.cs:76-99` never runs, and a failure ends as "The TTS provider returned no audio."

Change:

- A new channel's first TTS line must play inside the OBS browser source as an audio element. Today only server-synthesized audio does that. So the default plane becomes server-side synthesis with the free Edge voices.
- This reverses `tts.md` decision 3 (zero server cost), so it needs the owner's call. If cost rules it out, the onboarding (T2) must say plainly that TTS is off-air until a provider is set.
- An empty result from any provider falls through to the next one: the BYOK provider, then free Edge voices, then failure. Only after all of them fail does T6's failure path run.
- Rename the "Dispatch mode" options to **Where voices come from**: "Free voices (recommended)", "My own provider key" and "My own TTS server". The control moves to the Provider tab (T11).

Done when a fresh channel that adds the TTS source to OBS and presses **Send a test line** hears it in an OBS recording.

#### T2. Turning TTS on is a four-step guided flow (P2, P3)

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

#### T3. Hear every voice before it airs (P5)

Today:

- **Preview** only plays a voice that has a `previewUrl`, and only ElevenLabs provides one (`ElevenLabsTtsProvider.cs:163`).
- **Play** in Test voice prints `Synthesised via %1$s (%2$d ms)` and plays nothing.
- Test voice is hidden while Default voice is blank, which is the default.
- **Use** on the Voices tab only fills a field on the General tab, and nothing saves until the user goes there and presses Save.

Change:

- Every play button produces sound in the dashboard: it plays the `previewUrl` if present, otherwise synthesizes a sample line and plays the returned audio.
- Test voice is always visible and uses the effective voice, including the platform default, named on screen: "Platform default: Jenny (en-US)".
- **Use** sets the channel voice immediately, with the toast "Channel voice is now Jenny · Undo".
- The raw voice-id text field is replaced by a searchable picker. Each row shows name, language, gender and a play button.

#### T4. One press silences TTS, for moderators too (P9, P6)

Today: there is no stop control on Home. Skip, Pause and Clear sit on the fifth tab and need Editor. They are sent only to the caption widget, not the audio widget the setup recommends. Turning TTS off does not clear what is already queued.

Change:

- A **Silence TTS** control appears in three places: the Live strip on Home (H1), the TTS page header and the palette (N2). Moderators can use it.
- One press does three things: stops the line playing now, holds the queue, and pauses new requests. The control then reads "TTS paused · 9:41 · Resume". The pause lasts 10 minutes by default; a small menu offers "Until I resume".
- While paused, new requests are kept in order. On resume they play in order. Any held longer than 10 minutes are refunded with T6's message.
- **Clear queue** refunds every paid item in it, after a confirm that names the count: "Clear 6 messages and refund 3,000 points?"
- Skip, Pause, Resume and Clear reach every playing TTS widget (the audio page; there is no browser voice).
- Moderators can Skip, Pause and Clear. Today these need Editor.

#### T5. Clean the text before it is spoken (P5, P11)

Today: no URL, emote or cheermote stripping exists (inf., `EdgeTtsProvider.cs:538` only escapes SSML). Cheer messages include raw `Cheer500` tokens (`CheerEventHandler.cs:45`). An over-length message is rejected outright (`TtsDispatchService.cs:142-157`). "Read usernames" and "Skip bot messages" are saved but never read during dispatch.

Change: before the lexicon runs, every viewer text passes these rules in order:

1. Cheermotes and emote codes are removed.
2. URLs become the word "link".
3. Any character repeated more than 3 times collapses to 3 ("heyyyyyy" becomes "heyyy").
4. An all-caps message is lower-cased, so it is not shouted.
5. **Read usernames** prefixes "Ana says:" when on.
6. **Skip bot messages** drops lines from known bots when on.

A message over the limit is cut at the last whole word before the limit and ended with "…", not rejected. The viewer has usually paid, and hearing most of the message beats hearing none. The approval queue and the caption both show the cleaned text, so moderators approve exactly what will be heard.

#### T6. The viewer always hears back, and never loses points (P7, P11)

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

#### T7. A fair approval queue (P10, P11)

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

#### T8. Gates read real viewer data (P7)

Today:

- Reward pipelines never pass the viewer's role or bits, so a subscriber redeeming on a "Subscribers" channel is refused as a stranger.
- Cheer events set `bits`, not `user.bits` (`CheerEventHandler.cs:43`), so a bits threshold blocks cheer TTS.
- Quotes and scripts send "everyone" with 0 bits (`QuoteBuiltin.cs:182-183`), so a bits or role gate silences the bot's own lines.
- "Also read the reply out with TTS" on built-in commands only works for `!quote`.

Change:

- Every TTS request carries the triggering viewer's real standing and bits.
- Bot-originated lines bypass the who-can and bits gates entirely.
- The built-in toggle appears only on built-ins that honour it, until each built-in supports it.

#### T9. One clean playback on stream (P7)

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

#### T10. Viewers choose their voice in the dashboard (P11)

Today: the only way is `!voice` in chat. The `me/voice` API exists but nothing calls it, against D4.

Change: the viewer home (F8) gets a **My TTS voice** card. It has the T3 searchable picker with play buttons, plus a choice between "Use everywhere" and "Only in this channel". It shows "Channel default" when nothing is set, and offers **Reset to default**.

#### T11. A TTS page shaped by job (P1, P8)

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

### Cross-cutting rules

These rules apply to every page, including the ones this spec does not name. Each section above points back to them.

#### X1. Feedback timing

- A control shows its pressed state within 100 ms. The result, or a progress indicator, appears within 1 second.
- Only the control that was used shows progress: a spinner in the button or row, never a full-page spinner for a single action.
- The toast gets an action slot. Today `FeedbackMessage` holds only kind, label and args.
  - Success toasts last 4 s, or 10 s when they carry Undo.
  - Error toasts stay until dismissed and carry Retry when a retry makes sense.
- **Dialogs never close before the result.** This covers Home's title, prediction, raid, commercial and resolve dialogs, the Roles dialogs and every editor (A1).

#### X2. The safety ladder

Every action sits on exactly one step, chosen by what can be reversed and how many people it reaches. A confirmation dialog that appears on routine actions trains people to click through it, so confirms are kept for the top two steps.

| Step | When | Behaviour | Examples |
| --- | --- | --- | --- |
| 0. None | Creating, toggling, sending | Runs at once | Create command, toggle a timer, start a poll |
| 1. Undo | The app can run an exact inverse | Runs at once; toast with Undo for 10 s | Delete a config item, timeout, ban in one channel, remove a pipeline block |
| 2. Delayed send | External, cannot be reversed, low stakes | Waits 5 s with a visible countdown and Undo, then sends | End poll, run ad, stop recording |
| 3. Confirm | Cannot be reversed, reaches many people | Dialog with the real numbers; the button names the act | Cancel prediction (refunds), ban in all my channels, clear chat, end stream, rotate the channel token, disconnect an integration, reset configuration |
| 4. Type to confirm | Destroys data | Dialog where the user types the name | Delete channel, erase a viewer's data, nuke |

Confirm buttons never read "OK", "Yes" or "Confirm". They name the act: "Refund and cancel", "End stream", "Delete channel".

#### X3. Empty, loading and error states

- **Empty, never used:** what the page is for, one primary action, and starter templates where they exist (A4, A7).
- **Empty because of a search or filter:** "No results for 'xyz'", with a clear-filter link.
- **Queue empty:** "All clear", with the time of the last change (M6).
- **Loading:** a skeleton shaped like the content. Never a blank page, and never a form that becomes editable before its data arrives (A6).
- **Failed load:** "Couldn't load commands" with Retry, never an empty list. Today several pages show a failed load as empty, which reads as "nothing here".

#### X4. Errors in human words

Every error says what happened, why if known, and what to do next. Never show:

- raw server messages ("Action failed: %1$s", `strings.xml:20`);
- HTTP status text as page content;
- an empty 403. The server returns the action, the role required and the role held, so the client can say "You need Editor to change timers."

#### X5. No raw identifiers in the interface

People appear as display names with a platform icon, never as numeric ids or GUIDs. Wherever a field asks for an id today, it becomes a search-by-name picker:

- the per-viewer TTS voice;
- Discord consent;
- the economy transfer recipient;
- adding a moderator;
- mod log rows;
- the nuke confirmation.

Internal keys (`featureKey`, action keys, event types, scopes) appear only behind "Technical details".

#### X6. Live data is pushed

Every number that can change while the page is open updates from the hub. Pages that load once today get push updates:

- live-ops state;
- uptime and viewers (H1);
- the TTS queue;
- media share;
- participant balances and song queue.

Polling (the chat poll card's 4-second loop) is replaced by the same pushes.

#### X7. One word per concept

Follow the glossary in `PRODUCT-ALIGNMENT.md` everywhere: overlay and widget, event response and alert, the bot types (chat) and speaks (TTS). Labels start with the verb ("Add widget", "Send test post"). Every user-facing string goes through the string resources, so Dutch and English stay at parity. Bot chat replies use the channel's language once the composer takes a language parameter (ledger L3 `I18N`).

#### X8. Keyboard first, mouse always

Every action is reachable by keyboard. The palette (N2) lists every shortcut beside its action, and ? opens a shortcut sheet on any page. Nothing is hover-only: anything revealed on hover also appears on keyboard focus and under the row's "…" menu.

### Implementation order and how to know it worked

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

#### Measures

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
