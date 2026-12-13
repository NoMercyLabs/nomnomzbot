# UI restructure: decisions (2026-10-11)

Owner request, verbatim (Stoney, 2026-10-11): "cool, now that this research is done. i like you to do the same full deep research on restucturing and reorganizing the user interface from the ground up. all the features in the bot need to have a proper place and it must be prepared for so it can be executed in one shot without errors or contstant shuffling. i want all features to have a documented place in proper hirarchy, importance and organization by who uses it and so its ensured that everything is right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features. every viewer, mod and streamer differences all layed out. and then finally i want a verdict if kotlin multi platform still the right language and framework is for the goal of serving hundred thousands of users at once. do not leave a stone unturned and store everything you find along the way and give me a full report and plan at the end"

Reading notes:

- "PLAN" means `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. Open slices (S-IA-*) live there, section "OWNER REQUEST 2026-10-11".
- The benchmark is `benchmarks/dashboard-ia.md`. The per-feature placement is `ui-placement-ledger-2026-10-11.md`.
- Section numbers stay as they were, because specs cite them. Sections 1 (census of the old app), 9 (the KMP verdict), 12 (defects) and 14 (coverage ledger) are gone: the KMP app was removed on 2026-10-21 (the Vue dashboard replaced it), the defects were KMP-specific or are tracked in the PLAN, and the ledger was a research checklist.

## 0. The answer in short

- The old dashboard had 45 sidebar pages in 9 groups, grouped by kind of thing, not by the job the user does.
- The new layout groups pages by job: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup. Admin moves behind the profile menu.
- "Build" puts commands, event responses, triggers, pipelines, scripts and overlays in one place (owner ask of 2026-09-08).
- A new page, "Deck", is the shenanigans board: one tap per action, live on stream, on the phone, in a pop-out window and on a Stream Deck.
- One shell for every role. A role sees a subset. Nothing forks per role.
- The broadcaster sees 34 sidebar rows instead of 45. 8 pins per role keep the daily pages on top.
- What was wrong: grouped by thing not job; duplicates (Sound Clips and Assets, Alerts and Event Responses, Twitch credentials in 3 places, Ko-fi on 2 pages, Music and Song Requests); wrong words ("Super Mod", "Rewards", "Pick Lists", "Widgets"); wrong places (My Data in Setup, OBS connection form on the OBS page, Roles in Setup, a Code Scripts list in front of the editor).
- Scale: the limit for 100,000 users at once is the server (SignalR backplane, slice S-SCALE-BACKPLANE in the PLAN), not the client language. Viewers use chat and plain HTML pages, not the dashboard.

## 2. What the owner already decided (verbatim, on disk)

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

## 3. The new layout

### 3.1 The rule that places every feature

Each feature goes to the group of the job the user is doing when they need it:

- **Live**: things you use while the stream runs, with chat open.
- **Build**: things you make once, and the bot then runs by itself.
- **People**: everything about a person in your chat: who they are, what they did, what they may do.
- **Loyalty**: what viewers earn and spend.
- **Music & Voice**: what plays and what speaks.
- **Connect**: other services that send things in or receive things out.
- **Setup**: things you set once for the whole channel.

A tie goes to the job that happens most often. Example: the OBS scene switch is used live on every stream, so OBS control is in Live. The OBS connection is set once, so it is in Setup, Integrations.

### 3.2 Sidebar groups, pages and tabs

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

### 3.3 Pins

Each role gets 8 default pins at the top of the sidebar. The user can change them. The choice is stored on the account, so it follows the user to every device.

| Role | Default pins |
|---|---|
| Broadcaster | Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music |
| Moderator | Home, Chat, People: Queue, People: Viewers, People: History, Music: Song requests, TTS, Deck |
| Lead Moderator | The Moderator pins, with People: Rules in place of TTS |
| Editor | Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat |

### 3.4 Search (Ctrl+K)

One palette indexes:

- every page and every tab;
- every Deck button (run it from the palette);
- every command, overlay, pipeline and script, by name;
- every viewer, by name, on every platform;
- every channel the user can reach (switch channel);
- the Admin pages, for platform admins.

The palette respects floors. It never lists what the user cannot open.

## 4. The Deck: everything on stream, one tap away

The owner asked that everything is "right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features".

Benchmark evidence (section 10): Streamer.bot, Firebot, SAMMI, Mix It Up and Lumia all split "set up" from "use live". SAMMI and Lumia have a button deck. The Twitch Stream Manager has "Quick Actions" tiles. No web bot (Nightbot, Fossabot, StreamElements, Streamlabs) has a live deck.

### 4.1 What a button can do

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

### 4.2 Rules

- Each button carries its own floor. A Moderator sees the buttons at or below their role. A button above their role is not shown.
- Editing the Deck needs Moderator (owner 2026-10-11).
- A button with a risky action (ban wave, raid, ad) asks for a second tap. Raid and ad buttons need Editor (owner 2026-10-11).
- A button shows its live state from the event stream (for example, "Shield on", the current scene, the song playing).
- The layout is stored per channel, with an optional private layout per user. It needs one small table in BOTH migration sets (Postgres and SQLite).

### 4.3 Where the Deck shows

- Live, Deck: the full grid.
- Home, Live layout: the first 8 buttons.
- Phone: a full-screen grid, one tap per action.
- Desktop: a pop-out window for the second monitor. This replaces a TV layout.
- Stream Deck: the plugin from `spec/stream-deck.md` (D1-D8) shows the same Deck. It calls `POST /automation/v1/invoke` and reads key state from the event stream. No new server tables beyond the layout.
- Ctrl+K: every button by name.

## 5. Who sees what

### 5.1 The ladder

Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster. Platform admin is a separate plane (IAM), not a channel role. Users see the names, never numbers.

### How a page gets its floors

Arc's reading: a page's view floor is the lowest read floor of its actions. Its manage floor is the lowest write floor of its actions. Each control is disabled below its own action floor, with the reason. A higher rung holds everything a lower rung holds (the ladder in 5.1). This keeps the owner's line in section 2: Setup, Connect, People: Rules and role assignment keep their floors. The server floors stay as they are (`ActionDefinitionSeeder.cs`).

### 5.2 What each role uses most (importance ranking)

The ranking comes from the owner's persona order, the benchmark (section 10) and the stream state (live or offline). Rank 1 is the most important.

**Broadcaster, live:** 1 Chat, 2 Deck, 3 Home Live layout (stream health, attention inbox), 4 Stream: Interactions, 5 OBS, 6 Music, 7 People: Queue, 8 TTS Live.

**Broadcaster, offline:** 1 Home Prep layout, 2 Commands, 3 Event Responses, 4 Overlays, 5 Pipelines, 6 Library, 7 Analytics, 8 Integrations.

**Moderator:** 1 Chat (with "All my channels" for moderators of many channels), 2 People: Queue, 3 People: Viewers, 4 People: History, 5 Song requests, 6 TTS Live, 7 Deck (moderator buttons), 8 Commands (read, simple replies).

**Lead Moderator:** the Moderator list, plus People: Rules and Discord settings.

**Editor:** 1 Commands, 2 Event Responses, 3 Overlays, 4 Pipelines, 5 Triggers & Timers, 6 Library, 7 Stream: Info & presets, 8 Loyalty pages.

**Viewer:** 1 chat commands in the streamer's chat (the main viewer UI), 2 the public commands page, 3 song request page, 4 points and store, 5 games, 6 leaderboards, 7 Me (TTS voice, pronouns, linked accounts, my standing), 8 My data.

**Platform admin:** the Admin plane (23 tabs), entered from the profile menu.

### 5.3 The viewer side

- The viewer shell stays separate from the operator shell: My channels (cards), and per channel Now playing, Leaderboards, Points and store, Games, Me.
- My data is in the viewer profile menu too.
- Public pages that need no sign-in stay plain HTML served by the server: the channel commands page (`/c/<login>`), the song request page, the leaderboard. Reason: load and scale.
- A viewer never sees a moderator tool. A viewer who is also a moderator in another channel sees the operator shell for that channel only.

### 5.4 Differences laid out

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

## 6. Layout per screen size

- Wide (840 dp and up): sidebar with groups and pins. The viewer card opens in a side panel, so chat stays visible.
- Medium (600 to 839 dp): an icon rail. The viewer card opens in a sheet.
- Phone (under 600 dp): a bottom bar with 4 role-pinned items and "More". "More" opens a sheet with the full sidebar. The Deck is a full-screen grid.
- No TV layout. The Deck pop-out covers the second monitor.

## 7. More than one platform

- Chat and People have platform chips: Twitch, Kick, YouTube, X. "All" is the default.
- Stream: Info & presets edits each platform connection, with "All platforms" to set one title everywhere.
- A platform-specific action is disabled with the reason ("Not on Kick"). It is never hidden.
- The viewer card shows the person on every linked platform.

## 8. Moving from the old layout to the new one

- V0 (owner 2026-10-11): the new routes replace the previous ones outright. There is no alias map and no redirect code.
- The new address shape: `#/c/<login>/<page>[/<tab>]`, so a link always opens the right channel.
- Saved pins and expanded groups start from the role defaults (section 3.3). They are not carried over.
- No user is logged out (standing rule: never log out for a schema or scope change).
- A test proves that every page and tab in section 3.2 opens at its new address.
- `spec/frontend-ia.md`, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` are updated in the same slice.

### 8.1 Empty states and first use

- A feature page that needs a connection shows the connect step inline (no trip to Integrations first). Integrations stays the one home of the settings.
- Every create flow starts with "Start from a template" or "Start empty".
- A new channel gets starter content: a few commands, event responses and a starter Deck (benchmark: Streamer.bot, Firebot and Mix It Up ship starter content).

## 10. Benchmark lessons

Full table: `benchmarks/dashboard-ia.md`.

- Trigger and action: Streamer.bot, Firebot and Mix It Up build every automation as "when this happens, do that". Our Build group follows this: triggers, event responses and commands all lead into the same actions and pipelines.
- A live deck apart from setup: SAMMI and Lumia ship a button deck. The Twitch Stream Manager has Quick Actions. We add the Deck (section 4).
- Starter content: Streamer.bot, Firebot and Mix It Up ship examples. We add a starter Deck and starter commands (S-IA-STARTER).
- Panels with an edit mode: the Twitch Stream Manager lets the user move panels and saves the layout. Our Home Live layout gets the same, stored on the account.
- The moderator view is a subset of the streamer view: Twitch Mod View, YouTube Live Control Room and Kick show the same page with fewer tools. We do the same: one shell, gated by role.
- Layouts stored on the account: Twitch and YouTube keep the layout across devices. Our pins and Deck layout are stored on the account.
- Web bots (Nightbot, Fossabot, StreamElements) group by feature list and have no live surface. That is the pain we leave behind.

## 11. Conflicts this paper settles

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

## 13. The one-shot plan

The order prevents shuffling: the spec and the addresses land first, so every later slice puts its page in a place that is already decided and already routable. Open slices and their status live in the PLAN (section "OWNER REQUEST 2026-10-11"); this is only the order.

1. Settle: S-IA-SPEC (`spec/frontend-ia.md` gets sections 3, 5 and 11 here; `FEATURES-BY-SIDEBAR.md` follows).
2. Base, in order: S-IA-ROUTES (new addresses, no alias map, a test opens every page and tab), then S-IA-NAV (new groups and names, Admin in the profile menu).
3. Parallel lanes, each in its own feature folders, at most 2 building at a time: S-IA-PEOPLE (= S-USER-HUB), S-IA-LIBRARY, S-IA-TRIGGERS, S-IA-SCRIPTS, S-IA-GALLERY, S-IA-DECK, S-IA-STREAM, S-IA-MEDIA, S-IA-MOD-FLOORS, S-IA-SETUP, S-IA-GAPS.
4. Finish: S-IA-PINS, S-IA-PALETTE, S-IA-ROLE-HOMES, S-IA-COMPACT, S-IA-PLATFORM, S-IA-LIVE-EVERYWHERE, S-IA-STARTER.
5. Guard (lands with S-IA-ROUTES, runs on every later slice): S-IA-GUARD fails when a page or tab has no row in the placement ledger, or a ledger row names a page that has no route.
6. Scale, independent: S-SCALE-BACKPLANE (SignalR Redis backplane and MessagePack).
