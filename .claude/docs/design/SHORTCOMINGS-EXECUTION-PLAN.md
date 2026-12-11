# Execution plan — the slice index (one ordered queue, top to bottom)

Binding inputs: `PRODUCT-ALIGNMENT.md` (decisions D1–D12) · findings in
`stability-audit-scope-and-plan.md` (**S**·F1–F19), `widget-quality-audit-scope-and-plan.md`
(**W**·§1–§8), `usability-shortcomings-audit-scope-and-plan.md` (**U**·A1–A7, B1–B7, C0–C7),
`usability-inventory-2026-09-24-audit-scope-and-plan.md` (**V**·A1–A6, B1–B8, Part C),
`sleak-review-2026-08-22.md` (**K**), `user-flow-behavioral-spec-2026-10-03.md` (**UF**·F1–F8, N1–N5,
H1–H5, A1–A8, O1–O5, M1–M8, I1–I7, V1–V7, T1–T11, X1–X8). This file only orders them.

**How to execute:** one slice at a time, in this order; each slice is the smallest testable vertical
cut (contract → service → data → UI where it applies → test). Test-first, locally (`tdd-local-no-ci`);
commit when the **Done-when** is proven; then **delete the slice from this file** (tracker = remaining
work only). A slice may be split further while executing, never merged. 🔒 = needs the owner first;
skip it and continue. Persona priority (owner): streamer → moderator of many → viewer.

**Ordering rule (owner, 2026-08-22): stabilize the CURRENT feature set first; merge new code only
where a fix requires it; add the new stuff after.** Phases: 0 truth-and-safety · 1 runtime stability ·
2 existing platforms made to work (minimal spine) · 3 form infrastructure · 4 existing-feature truth/
reach · 5 new model (one channel, many platforms; any login) · 6 new features + personas · 7 polish.
Slice IDs are stable; the order is the queue.

---

## OWNER REQUEST 2026-12-10 — Discord: send a message to any server and channel the streamer may post to (after YouTube parity)

Viewer feature request, passed on by Stoney verbatim: "feature request from viewer: send a message to any server and any guild the user is authorized to send to"

Current state (grounded):
- The only pipeline action that posts to Discord is `send_discord_notification` (`Infrastructure/Discord/PipelineActions/SendDiscordNotificationAction.cs`). It takes a trigger type and a dedupe key. The channel and the text come from a notification rule. A pipeline cannot pick a server, a channel or the text.
- The pipeline option providers resolve ONE server per channel: `DiscordGuildOptionProviderBase.cs:36-48` takes the first link with `ServerConsentStatus == Approved && StreamerEnabled`. The data allows many (`DiscordGuildConnectionConfiguration.cs:31`, unique on broadcaster + guild).
- The parts to build on exist: `IDiscordBotGateway.PostMessageAsync` (post text or embed to a channel id) and `GetPostableGuildChannelsAsync` (channels where the bot can View + Send, overwrites included, `IDiscordBotGateway.cs:148`).

What must change:
- A new `send_discord_message` pipeline action: server picker, channel picker (filtered by the picked server), message template with variables, optional embed.
- A server picker that lists every approved and enabled link, not only the first one.
- A channel picker that lists only channels from `GetPostableGuildChannelsAsync`.
- At run time, refuse a server that is not approved and enabled for this channel, and a channel the bot cannot post to, with a reason the streamer sees.
- Tests: the post reaches the picked channel with the rendered text; a revoked server, a disabled link and a no-send channel are refused and post nothing.

## OWNER REQUEST 2026-12-10 — viewer feedback from the 2026-12-10 stream (19:21–19:56)

Stoney: "read the last 30 minutes of my chat and filter for feedback and file it as feature/impovement requests". Read from the live `ChatMessages` table. Chat lines are quoted verbatim.

1. **Bug — custom bot account: 401 popup, but the dashboard says "connected" (self-host, Raspberry Pi 5).** JeroenLabs: "setting up the bot on my Rpi5 at home ... making it connect to a custom but I get HTTP ERROR 401 in a popup" / "but on the dashboard it says bot account connected". Two defects: the connect flow fails, and the status shows success anyway (truthful-status rule). Not yet traced. Done when: a reproduced self-host custom-bot connect either succeeds or shows the real reason, and the status card never says "connected" after a failed connect.
2. **Improvement — onboarding overwhelms new streamers.** JeroenLabs: "So far the bot is overwhelming me a bit". theCodeDrift: "I'd ask them what they want to do and start with a left nav that's only a subset of everything nomnomz can do + a "add more" that takes them to the settings where they can turn on more features" and "most people are gonna begin with "oh, I want alerts that don't suck"". Shape: onboarding asks the goal, the sidebar starts with a small set, and an "add more" entry turns on more areas. Needs Stoney's call on the shape before any build.
3. **Improvement — self-host shows billing.** JeroenLabs: "When self hosting, I have all the features right ?" / "I can ignore the billing part". Current state: `dashboard/src/views/dashboard/admin/route.ts:242-252` gates Admin → Billing by `adminOnly` only, not by deployment mode, so a self-host owner sees billing. Must change: hide billing (route and nav) when the instance is not `saas`, and say plainly in onboarding that self-host has every feature.
4. **Feature request — chat as broadcaster OR bot from the dashboard chat.** JeroenLabs: "feature request: In the chat window have a dropdown to chat AS broadcaster OR bot". CONFLICTS with Stoney's rule of 2026-10-14: "no speak as bot option, can be abused to get mine banned" (memory `feedback-dashboard-never-speaks-as-bot`). 🔒 Stoney decides; possible middle ground is owner-only (never moderators), with the send logged.
5. **Feature request — Discord: send to any server and channel.** Filed above as its own section.
6. **Question with no answer on the site — how to support development.** kenyancoder: "what's the best way to support development". Must change: one plain support path on the public site (Stoney names it).

## OWNER REQUEST 2026-12-10 — marketplace API integrations and a local agent (parked: after YouTube parity)

Stoney, verbatim:
- "i like to have full support for things like a hue light and home assistant, but i don't want to be the one who has to create every little feature request, so what i am thinking is to extend the marketplace with api integrations that hook frictionless into the user's code execution, api and overlays. all sanitized and validated ofcourse but this should let a developer provide a fully native implementation of tool x, y or z without making us do the work because there are 50 different standards for everything."
- "one rule we have is that everything works on any place the bot runs. ... so we can provide a minimal proxy application that is low memory consuming, that also connects to obs and can replace the overlay control source and do the talking directly, basically like the stream deck does this currently."
- "i like the bot control browser source to provide the same features if this is possible so both are an option, the reason i asked for obs control is to detect when it is open and it only forwards when obs is actually opened and responds. this closes a security hole where it can not do any action if the user is not intending to stream"
- "fold in ... the api integration work (for later)" — start after the YouTube parity work.

Settled in the design talk:
- **Two local paths, one contract.** The OBS browser-source bridge (`ObsBridgeHostController`, `OBSRelayHub`) and a new low-memory local agent (Native AOT, tray only, outbound, paired by code) both serve local actions. The agent is the leader when present; the bridge is the fallback.
- **OBS presence gate, on both paths.** A local action is forwarded only while the OBS link is identified and OBS answered a ping recently. The local side refuses with `OBS_NOT_RUNNING` (the real boundary); the server also checks an "OBS answered" heartbeat. Gap today: the bridge only sets a local "obs ready" status (`ObsBridgeHostController.cs:173`); the hub knows only `ConnectedAt`.
- **What each path can reach.** Browser source: loopback WebSockets (OBS, VTube Studio, other local apps) and CORS-enabled web APIs. Agent: those plus LAN devices (Hue: no CORS, PUT/custom header, self-signed cert; plain http LAN behind mixed-content rules).
- **New bundle item type `integration`:** hosts, vault auth, settings, actions, events, data sources, and a `reach` of `loopback` / `cors-web` / `lan`. The dashboard shows "works with the browser source" or "needs the agent" before install.
- 🔒 Open for Stoney: the agent code-signing certificate (about €200–400 a year) and the v1 scope (proposed: OBS + LAN HTTP proxy + pairing + the `integration` item, with Hue as the reference integration).

Slices are cut when the work starts.

---

## OWNER REQUEST 2026-12-06 — sortable lists, a panelized editor, an editor that works on a phone

Stoney, verbatim, with a screenshot of Home's Quick actions ("Poll or prediction" wrapped one word per line):
"Every list should be sortable. The card on the home screen had bad wrapping, this is the 4th time I am pointing
out a similar issue on this. The code editor looks very cramped, can we make this more pannelized like webstorm and
rider? I am also no longer seeing a proper iconized sidebar that helps to tab tooling. And mobile is not any better,
it's 100% unusable."

The wrap is fixed at its cause: SummaryRow wrapped its buttons only when a page passed `wrap` (14 of 104 users), so
every other row could squeeze its text. Every row now wraps; e2e/summary-row-fit.spec.ts shows it.

### S-IDE-PANELS: the code editor is laid out as tool windows, like WebStorm and Rider

- An icon stripe on the left edge and one on the right; each icon opens and closes one tool window: Project, SDK
  reference, History (left); Run and test or Preview (right); Problems and Console (bottom, from the left stripe's
  lower group). One open window per side, the open icon marked, the choice kept per browser.
- Panels sit edge to edge with one-pixel dividers and a small header each; no floating cards with gaps.
- A status bar under the editor: problem count and the compile result.
- Below md: the editor fills the screen; a bottom icon bar switches to one tool window at a time, full screen.
- Done when the e2e suite drives every stripe icon at 1440 and at 390 wide, each window opens, fills its place and
  closes, and live screenshots of both widths have been judged.

### S-LIST-SORT: every list can be sorted

- Scout count 2026-12-06: about 110 lists; 3 let the user pick a sort (Commands, People, Analytics recaps).
  `useTableSort` (route query) has one user; Commands and People each hand-roll a localStorage sort.
- Build one sort: a `useListSort` composable (keys, direction, kept per list) and a sort control in `ListPanel`'s
  actions slot (SegmentedControl for 2 to 3 keys, Select for more); tables keep `useTableSort`.
- Roll it out list by list; the count in a guard script goes to 0 lists without a sort.
- Done when the guard reports every list with a user sort, and each sort key is proven by a test that calls the
  real list code.

### S-EDITOR-MONO: the editor and every `font-mono` text use one bundled monospace font

Stoney, 2026-12-06, verbatim: "Do we not have a mono space font?"

- State: no monospace font is bundled and there is no `--font-mono` token. Monaco asks for
  `ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace` (useMonacoEditor.ts:25), so every machine
  shows a different face, and the Editor settings ligatures switch does nothing on most of them.
- Build: `@fontsource-variable/jetbrains-mono` (WebStorm's own font, ligatures, OFL); a `--font-mono` token that
  Tailwind's `font-mono` and Monaco both read; Monaco remeasures once the face has loaded, so the cursor never
  sits beside the glyphs.
- Done when: a test reads the editor's computed font and finds JetBrains Mono; a shot shows ligatures on and off.

### S-REACTION-ALL: every reaction selector offers every option

Stoney, 2026-12-06, verbatim: "And there are still reaction type selectors that don't have all options"
(the same ask as 2026-11-06, memory feedback-every-responder-offers-all-action-types).

- Count 2026-12-06: 9 reaction selectors. Commands (ReplyModeField) offer Text, Random reply, Code, Actions.
  Timers, new timer, chat triggers, new chat trigger, event responses, rewards, shoutouts (7, ReplyModeField)
  offer only Reply and Actions. The New command dialog has its own list, and its "Pipeline" picks only
  pipelines (no command, no single action).
- The server keeps random replies and code scripts only on commands; the other responders store text or a
  target. `run_code` is an action already; no action sends a random reply.
- Build: a `send_random_message` action (catalog, params, tests); ReplyModeField offers Text, Random reply,
  Code and Actions on every responder; outside commands, Code binds the `run_code` action and Random reply
  binds `send_random_message` as the responder's target. New command uses ReplyModeField too.
- Step C (open): the New command dialog uses the shared field, and no responder saves a Random reply with no
  lines or a Code choice with no script (today that saves an action that fails on every run).
- Done when a guard counts 9 of 9 selectors with all four options, and each responder saves and runs a
  random reply and a code script (a test per responder that calls the real save and invoke paths).

---

## OWNER REQUEST 2026-12-05 — a full pass on call-to-action buttons

Stoney, verbatim: "I think we should have another full pass on CTA buttons to ensure they are intuïtieve and
visibly standing out of the page. But finish the current tasks first"

Context the same evening: the Shield mode toggle read as a plain button although it locks down the whole chat
(fixed in ed50d2e06 with a `danger` toggle variant).

### S-CTA-PASS: every page's main action is clear and stands out

- Count the population first: every page and dialog of the dashboard, by script, with its buttons and their
  variants (N of M).
- Per group, the Sleak rules: one primary action that wins the eye; siblings outline or ghost; a destructive or
  channel-wide action wears the danger treatment; the label says verb + object.
- Done when the script reports every page with exactly one primary per group, every destructive action in the
  danger look, and a screenshot of each changed page has been judged.
- Starts after the open editor work (Vim mode, syntax themes, Keep my version, the deploy) lands.

---

## FINDING 2026-12-04 — light theme: every outline button is filled near-black

### S-LIGHT-KIT-BUTTONS: the kit button tokens get light-theme values
`dashboard/src/styles/tokens.css:63-66` sets `--kit-surface` (#222222), `--kit-surface-hover` and
`--kit-action-text` once, with dark values, and the light block never overrides them; the outline
variant (`src/components/ui/button/index.ts:12`) paints from them. In light mode every outline button on
every page is a dark slab, heavier than the pale primary beside it (seen in the code editor window's
Close and the unsaved-changes confirm's Keep editing, 2026-12-04 screenshots). Done-when: the light block
defines every `--kit-*` token; a Playwright check on two pages asserts the outline button's computed
background is lighter than its text in light and darker in dark; light and dark screenshots of the pages
that use outline buttons pass the Sleak one-primary rule. Also: panel and dialog-footer borders measure
about 1.2:1 against their surface (below the 3:1 non-text bar) in both themes, and the light `--warning`
token is about 2.7:1 on white (below 4.5:1 for text; seen in the editor's problems list and SDK notice).

## OWNER REQUEST 2026-11-19 — making the bot a moderator is the opt-in for spam removal (later)

Owner, verbatim: "serrybot functionality should be included as a moderator opt in, this should technically
mean that just allowing the bot to be mod woudl be enough to allow it to act on serybot features". On the
reading "when a streamer makes the bot account a moderator, the bot removes spam there in its own name, with
no further setup": "that was what i was thinking about, but lets put that on the todo list for later."

- 🔒 **S-MOD-BOT-AS-MOD-OPTIN** A streamer who has not onboarded makes the bot account a moderator. That is
  the opt-in: the bot removes spam there in its own name. Needs the owner's go before it is built, because
  the bot account then acts in a channel that has not onboarded (the 2026-11-18 rule: no bot subscription
  and no bot speech there without his explicit yes). Design first: how the bot learns it was modded, what
  it may do (delete and ban spam only, never speak), and how the streamer turns it off (unmod). Done-when:
  the bot is modded on a test channel that has not onboarded, a spam message is removed in the bot's name,
  the bot posts nothing, and unmodding stops it.

---

## INCIDENT 2026-11-26 — the box disk filled to 91%; EventJournals is 24 GB

Arc cleaned the box disk from 91% to 59% on 2026-11-26. The direct cause was 510 Postgres core dumps (core
dumps are now off). The lasting cause is `EventJournals`: 24 GB for 226,779 rows, about 100 KB per row.

### S-JOURNAL-SIZE: an event journal row stays small, and the table has a retention rule
Done when: the rows that make a row about 100 KB are named from the live table (event type, column, payload
part); the payload stores what replay needs and no copies of large blobs (audio, images, raw API pages); old
rows are trimmed or compacted by a retention rule that replay and the import read models still survive (a
test replays a channel after the trim and gets the same read models); the live table size is measured
before and after; a health check warns before the disk passes 80%.

---

## OWNER REQUEST 2026-11-26 — an admin's change to a system widget wins over the shipped file

Owner, verbatim: "and then there is the issue of you puttin all the system widgets as physical files in the
source code, this means a change made my me is either impossible in the admin pannel or it gets reverted next
update... i REALLY need you to take this more serious"

Cause found 2026-11-26: `FirstPartyWidgetCatalogueSeeder` runs on every start and writes the embedded
`Assets/{key}.vue` over the gallery row (source, name, description, defaults) and bumps `SourceRevision`. An
admin publish (`PlatformContentService.ApplyWidgetFanOutAsync`) rebuilds the installed widgets but never writes
the gallery row, so new installs get the repo file, and the next deploy's seeder plus
`InstalledWidgetSourceUpgradeWorker` put the repo file back on every widget the admin changed.

### S-WIDGET-ADMIN-WINS: the database copy an admin published is the source of truth
Done when: an admin publish writes the gallery row (source, defaults, a revision bump) and marks it
admin-owned (a schema change in BOTH migration sets); the seeder never overwrites an admin-owned row and offers a
newly shipped file as a draft version on the admin definition instead; the upgrade worker spreads the admin
source; a test publishes a change, runs the seeder with a different shipped file, and proves the admin source
stays on the gallery row and on an installed widget. The bigger redesign (admin authors, consumers only
configure) stays the co-working session under FUTURE INITIATIVE below.

## OWNER REQUEST 2026-11-10 — the default overlay widgets become one NomNomzBot look

Owner, verbatim: "most of the default overlay widgets are half-assed and super ugly. they need to be humanized
and stylized to be a nice nomnomzbot branding and fit on any stream. this is just the tip of the bug and feature
lack iceberg. there are soo many things that are half-assed so please put in the effort to make something good
and truly nomzbot.", "that means you are directly driving into symptom treating...", "look at stores that offer
and sell twitch overlays and see what makes them great, pick out the top 10 of the biggest 5 overlay platforms
and find something that matches with the nomzbot brand. look at what aaoa wants, look in figma. put in some REAL
effort in doing this right"

Cause found 2026-11-10 (measured on the 27 files in `Infrastructure/Content/Widgets/Assets/*.vue`): 0 use a
shared token, 0 share code, 25 set their own system font, 25 hard-code `#9146ff`, 0 use translations, 9 radii,
10 shadows. No brand is written down. Each widget was styled alone, so restyling one widget treats a symptom.
Research and the gap table: `benchmarks/overlay-widgets.md`.

Owner, verbatim, 2026-11-10 night, after seeing the three rendered looks: "i have a better idea, let the user
have a theme choice, this enables us to add more later without too much effort. you may do what must be done. i
want you to not touch my custom widget so my stream stays my own branding but i do want you to replace ALL the
default widgets that the user can pick with all 3 themable components. can i trust you to make a uniformly
looking set of widgets that all match their theme? this should not take you more than 2 hours. when you are done
making all of the widgets you may deploy them with their proper configuration options and ensure the widget
config screen works and the widget code editor is reliable to match." And, later the same night: "and the drop
game should be codinggarden's dropgame FYI" (the gap table for that is `benchmarks/drop-game.md`).

Proposal, not settled: the slices below are Arc's reading of the request and of the benchmark gaps. The owner
must confirm them. The request is wider than widgets ("the tip of the ... iceberg"); these slices cover the
widgets only and do not narrow the rest.

### S-OVL-BRAND-PAGE: the brand is written down once
Done when: one design page states the overlay brand from aaoa's Figma (wordmark, smirk face, palette, type,
shape, texture, voice) with the picked direction, and PRODUCT-ALIGNMENT.md links it.

### S-OVL-MIGRATE: what the theme move left open
The 25 drawing widgets use the theme (2026-11-10). Done when: every widget has a placement setting that keeps
the center clear, event texts are not Twitch-only where the event exists on other platforms, and the chat box's
own dark and light setting is merged into the theme choice.

### S-OVL-RECOLOR: one setting changes the theme and accent of the whole set
Each widget has its own theme and accent setting (2026-11-10). Done when: one channel-level setting changes the
theme and the accent of every default widget, and a widget's own setting still wins when the streamer set it.

### S-OVL-ALERT-SHAPES: the alert comes in several shapes
Done when: the alert offers at least a card, a compact pill and a no-container shape as a setting, each proven
with a test event.

### S-OVL-SOUND: alerts have a sound
Done when: the alert plays a default brand sound with a volume and an off setting, proven with real audio.

### S-OVL-MOTION: every widget enters and leaves the same way
Done when: enter and exit motion come from the shared tokens on every default widget, and all of them respect
reduced motion.

### S-OVL-BACKDROP-TEST: readability is tested, not assumed
Done when: a script renders every default widget over a bright, a dark and a busy backdrop and fails on text
below the contrast floor, on a visible scrollbar and on clipped text.

### S-OVL-I18N: widget texts come from translations
Done when: no default widget holds a user-facing string in its source; texts follow the channel language.

### S-OVL-VOICE: the default texts speak in the bot's voice
Done when: every default alert and label text is written in the one bot voice, and each stays editable.

### S-OVL-SCENES: Starting, Be Right Back and Ending screens
Done when: three full-screen default widgets exist in the brand look, each with an editable line and an
optional countdown.

### S-OVL-CAM-FRAME: a camera frame
Done when: a default camera frame widget exists in the brand look with size, corner and label settings.

### S-OVL-GALLERY: the whole set is previewed in one place
Done when: the dashboard shows every default widget live in one gallery over a chosen backdrop, with a test
event button per widget.

---

## OWNER REQUEST 2026-11-04 — moderator mode works on every page, on the moderator's own token

Owner, verbatim: "i am going to sound like a broken record... but i still can not use my own bot for moderating
the channels i mod for", "remember that i said that the bot should act on the moderator's permissions when a
broadcaster has not signed up?", "its not just chat!"

Cause found 2026-11-04: the moderator chat reader (8fcb579e9) was never started by any caller; fixed by the
moderated-channels endpoint requesting a sync. Live evidence on geennoob (not signed up): polls and predictions
403 (our role gate; Twitch takes only the broadcaster token there), bot status 403, rewards and subscriber count
fail on broadcaster scopes, unban requests fail with "No Twitch connection for this user".

### S-MOD-EVERY-PAGE: every dashboard page of a moderated, not-signed-up channel works on the moderator's token
Done when: a coverage table lists every page and endpoint with the token it uses, whether Twitch accepts a
moderator token (moderator:* scope) and the outcome; every endpoint Twitch allows works on the moderator's token
(chat, bans, timeouts, unban requests, shield, AutoMod, blocked terms, chat settings, announcements, shoutouts,
warnings, chatters, followers); every broadcaster-only feature (polls, predictions, rewards, subscribers) says so
in plain words on its page instead of failing; each one is proven live on geennoob as Stoney_Eagle.

Progress 2026-11-06: a moderator now holds the Moderator role on every moderated channel, onboarded or not
(2dfefbb0c), and unban requests read as the acting moderator (a3a7a62cf, `ActingModeratorResolverService` now
prefers the signed-in moderator). Still open: the other owner-token callers (about 15 files use
`Channel.OwnerUserId` as the operator), and the broadcaster-only cards (ad schedule, polls, predictions) render as
empty boxes on Home instead of a plain "needs the broadcaster" line.

### S-MOD-EVENTSUB-FLOOR: the bot subscribes to every moderator-plane topic on a not-signed-up channel, as the moderator
Owner, 2026-11-06, verbatim: "a moderator needs to be able to access anything they could do if a channel was
onboarded that is possible to do with their user access on the streaming platforms. this is the floor, once a
channel onboards it is elevated to a full onboarding with the broadcasters access", and "subscribing to all twitch
events that are available to a moderator".
Cause: `BotLifecycleService` sweeps only `IsOnboarded` channels, and `EventSubConditionBuilder` fills
`moderator_user_id` with the broadcaster, so a channel with no broadcaster token gets no moderator-plane topics
(`EventSubTokenOwnerKind.Moderator` exists but nothing uses it). Twitch accepts an app-token (conduit) create for a
moderator topic when the user in `moderator_user_id` authorized the scope and moderates the channel (automod.message.hold
page, checked 2026-11-06); the other topics still need checking one by one.
Done when: for each of the 20 `ModeratorPlaneEvents` a table says whether Twitch allows the moderator path and with
which scope; a not-onboarded channel that the bot serves gets every allowed topic created on the conduit with the
acting moderator's id and their granted scopes; the events reach the channel's own pipeline; when the moderator's grant
or moderator status ends the topics move to another eligible moderator or park with a plain reason; onboarding the
channel replaces them with the broadcaster-owned set without a gap; proven live on cheesethekenku as Stoney_Eagle.

---

## OWNER REQUEST 2026-11-04 (evening) — usage metrics for a real-user evaluation

Owner, verbatim: "i like you to pay attention to the metrics of usage so we can make a usage evaluation for
real users." Context: same evening as the nomercy-mediaserver incident and the nomnomzbot isolation migration
(see PRODUCT-ALIGNMENT.md domain table note) — infra-level sampling (CPU/mem/IO/health latency/Postgres size,
every 5 min via cron into `/opt/nomnomzbot/usage-metrics.jsonl` on the new container) is already running as a
stopgap; this slice is the real app-level telemetry the codebase has none of today (grep for
Prometheus/OpenTelemetry/IMetrics across `server/src` returns nothing).

### S-USAGE-TELEMETRY: app-level usage metrics, not just host resource sampling
Done when: the API exposes real usage signals — concurrent active channels, requests/sec by endpoint group,
EventSub connection count, chat messages/sec, pipeline executions/sec, per-channel resource attribution (so one
tenant's load is distinguishable from another's, same shape as the `Scaling:*` backpressure knobs already read) —
on a scrape-able or dashboard-visible surface (Admin console candidate), persisted long enough to build a
usage-vs-tier evaluation, not just an instantaneous snapshot.

---

## OWNER REQUEST 2026-10-20 (afternoon) — the UI validation round, 21 items

Stoney's checklist after validating the night run, verbatim per line (screenshots: OBS Live tab, source
screenshot picker, a command form row, the voice listener page, Event responses with Pipeline, the pipeline
editor, Economy balances, the music player buttons, Request rules, TTS Keys).

- **S-OBS-BENTO** — "i still need you to properly make this a bento grid so te pannel is placed in view and not at the bottom... use the proper new grid css like i asked for." Done when: the OBS Live tab uses a CSS grid (grid-template-areas / auto-fit) with no panel pushed below the fold at desktop width.
- **S-YOUTUBE-PASSED-OVER-DASHBOARD** — follow-up of the YouTube queue block fix (724612902): a YouTube head that cannot play (no Music Player page open) is now passed over with a chat notice, but the dashboard shows nothing. Done when: the queue row says in plain words "Waiting for the Music Player in OBS" with a Connect button to its setup dialog, live over the socket. Same slice: the director's "blocked" state (e34344d35, no Spotify device) carries a reason in the now-playing payload, and the dashboard says "Spotify has no active device. Open Spotify on a device to play requests." (needs the reason field, an OpenAPI refresh and the dashboard text).
- **S-MOBILE-PASS** — Stoney, 2026-10-21, with phone screenshots: "Mobile view needs a lot of work on many pages". Seen in his shots: Stream › Schedule segment rows crush the title into one word per line ("Shenaniga / ns") because Recurring, Edit and Cancel sit inline (on a phone the actions go under the text or into a row menu); a viewer's chat line with a long Spotify link runs past the screen edge (no wrap); the inbox popover covers the page, repeats the same failure twice and shows a raw route ("/app/u/stoney_eagle/commands?view=builtin"); the viewer channel switcher finds no channel for "Zynkah". Stoney, 2026-10-21, second message: "Mobile needs more scrolling pages that are longer with proper sticky headers and footers, some content is cut off or super small, what works on desktop does not work for mobile". So on a phone a page is one long page scroll (no fixed-height boxes that clip or shrink content), the page header and any action footer stay sticky, and text and controls keep their readable size; a desktop layout is never just squeezed. Done when: every page, dialog and popover passes a 390 px check (no clipped text, no per-letter wrap, no sideways overflow, one primary per group), measured from a screenshot ledger of every route.
- **S-DISCORD-BOT-TOKEN** — Stoney, 2026-10-23, with the Discord picker error ("The Discord bot is not set up on this bot server yet"): "i've kicked the 3rd party discord bot and we need to get this fully working now". Found on the box: `DISCORD_CLIENT_ID` and `DISCORD_CLIENT_SECRET` are set, `DISCORD_BOT_TOKEN` and `DISCORD_PUBLIC_KEY` are not. Done when: the platform admin enters the bot token in Admin › Providers (sealed, write-only, as `discord.bot_token`), the Discord channel picker lists the server's channels, and Stoney's own Discord server gets a live post.
- **S-DISCORD-NETWORK** — Stoney, 2026-10-23, verbatim: "i want to be able to post in every channel that is setup, so if other streamers have setup their discord server then we allow eachother to post live noti's in eachothers discord servers." Design first (extends the both-opt-in rule in `2026-06-16-discord-notifications.md`: a server's admin must opt the network in, and a streamer must opt in to be posted). Done when: a streamer who joins the network has their go-live posted in every server whose admin opted in, with a per-server off switch, a rate limit, and a dispatch log.
- **S-DISCORD-EVENTS** — found 2026-10-23 when saving a Discord rule failed with "Unknown trigger type 'stream.online'". The server posts to Discord for `go_live` only (DiscordGoLiveNotificationHandler). `new_clip`, `schedule` and `milestone` are accepted triggers with no event source, and follow, sub, gift, cheer, raid, poll, prediction and stream end have no Discord trigger at all. Done when: each of those events can be set up on the Discord page, posts to Discord when it happens, and the page lists exactly the triggers the server can fire (from the server, not a copy in the dashboard).
  - Built 2026-10-25: go_live, follow, subscription, gift_subscription, cheer, raid, stream_end, resubscription (Twitch subscription message, Kick renewal, YouTube membership), poll_end (completed polls only) and prediction_resolved (resolved with a winner only). Each has a handler test against the real dispatcher. What is left is `new_clip`, `schedule` and `milestone`, listed in `DiscordConfigDefaults.UnfiredTriggers` (a saved rule still validates, a new rule cannot pick them). Findings, checked 2026-10-25 against the Twitch EventSub subscription-types page (no type with "clip" or "schedule" in its name) and the code:
  - `new_clip`: no push source. Twitch has no clip EventSub type, and the bot has no domain event for a clip (`ITwitchClipsApi` only creates and reads clips). Smallest slice: a `ClipCreatedEvent` (clip id, title, creator, url, created-at) raised by a poller that reads the first page of `ITwitchClipsApi.GetClipsByBroadcasterAsync` (newest first) and keeps every clip newer than the last seen clip time, for channels that have a `new_clip` rule only (a cursor per channel, first run seeds the cursor without posting; the request has no started_at filter today, so adding one is part of the slice if the first page is not enough). Then `DiscordNewClipNotificationHandler` (dedupe key = clip id; placeholders clip.title, clip.url, clip.creator). Kick and YouTube have no equivalent in the code, so the trigger is Twitch only and its label must say so.
  - `schedule`: no push source. Twitch has no schedule EventSub type; `ITwitchScheduleApi` only reads and edits the schedule, and the only schedule event in the domain is `AdScheduleUpdatedEvent`, which is the ad schedule, not the stream schedule. Smallest slice: a `ScheduleChangedEvent` raised in two places: (1) after the bot's own `CreateSegmentAsync`/update/delete calls (LiveOpsController), and (2) a poll of `GetScheduleAsync` that compares a hash of the segment list against the last stored hash, so a change made on twitch.tv is seen too. Then `DiscordScheduleNotificationHandler` (dedupe key = hash of the new segment list; placeholders schedule.next.title, schedule.next.start, channel.display).
  - `milestone`: no event raises a value for a channel milestone. The only milestone in the domain is `WatchStreakMilestoneEvent`, which is one viewer's streak, not a channel total. The config misstates it in three places: `DiscordNotificationConfig.MilestoneType` (max 20 chars) has no list of allowed values anywhere; `MilestoneThreshold` is an int with no unit; the validation in `DiscordNotificationConfigService.ValidateAsync` requires both fields for `milestone` and rejects them for every other trigger, while the rule editor sends both as null, so a `milestone` rule cannot be saved from the page at all. The entity comment still lists the old four triggers. Smallest slice: define the types (`followers`, `subscribers`, `watch_streak`), add them to the catalog entry as a typed field (not free text), raise `ChannelMilestoneReachedEvent(type, value)` from one source first (follower total, read by `ITwitchChannelsApi` on the existing stream status poll, firing when the total crosses the next multiple of the threshold; dedupe key = type + threshold step), and add the two fields to the rule editor for this trigger only. `watch_streak` can reuse `WatchStreakMilestoneEvent` with no new source, but it is per viewer and needs its own placeholders (user.name, streak).
- **S-DISCORD-LIVE-PRESENCE** — Stoney, 2026-10-23, verbatim: "discord already knows who is live via its own twitch linking system so we should use that just like streamcord". The live role now goes to the streamer's own Discord account, found through the Twitch account Discord links to it at install. Streamcord goes further: it reads Discord presence, so every member who streams gets the role. That needs a Discord gateway connection with the presence intent, which the bot does not have. Done when: members with a Twitch link who go live get the role by themselves, and the role leaves them when they stop.
- **S-NOTIFY-COMMAND** — Stoney, 2026-10-23, verbatim: "users can opt in to getting a dm from the discord bot via the user facing dashboard or via a !notify command with multiple sub arguments to configure it". Replaces and widens S-PINGDISCORD. Done when: a viewer picks streamers to get a DM for from the user dashboard, and `!notify` (with sub-arguments, for example on, off, list, add, remove) changes the same settings; both read and write one store.
- **S-CRUD-COMPLETE** — Stoney, 2026-10-23: "editing, removing, adding something should be possible on anything. there are many pages that miss abilites to change names, be deleted or be added and all nessesary edit options MUST be available". Rule for every page: each thing a person sees as a row, card or setting can be added, renamed or edited, and removed (with the counted confirmation for one-way actions), unless the data comes from a platform that owns it (then the page says so and links there). Found: the Discord page has no add-server, rename or remove for its linked server (a disconnected server also could not be added again). Done when: (1) an audit script lists every page's entities with the create, edit, rename and delete actions each has, from the OpenAPI snapshot (which entities have POST, PUT or PATCH, DELETE endpoints) against the dashboard calls (which of those the UI uses), counted N of M; (2) every gap is a row in this plan with its page, entity and missing action; (3) each gap closes as one slice with a test that performs the action and checks the stored result; (4) a guard test fails when an entity has an endpoint but no UI action, unless the entity is on a named exception list with its reason.
  - Steps 1 and 4 built 2026-10-25: `node dashboard/scripts/crud-audit.mjs [--gaps]` and `dashboard/src/__tests__/crudCoverage.spec.ts` (exceptions in `crudExceptions.ts`, grandfathered gaps in `crudBaseline.ts`, which only shrinks: close a gap, delete its row there and here). Count: the dashboard calls 177 of 265 create/edit/delete endpoints (170 entities). 3 uncalled endpoints are exceptions (a sign-in code exchange, and two twin verbs of an edit the dashboard already makes), 85 are the rows below. The "page" is the sidebar area the entity belongs to, inferred from its API area, not from a route.
  - Gap rows (page | entity | missing action | endpoint):
  - Admin | admin/impersonation | missing remove | DELETE /admin/impersonation/{accessGrantId}
  - Admin | admin/support-contact | missing edit | PUT /admin/support-contact
  - Media assets | assets | missing add | POST /assets
  - Media assets | assets | missing remove | DELETE /assets/{id}
  - Admin > Platform bot | auth/twitch/bot | missing remove | DELETE /auth/twitch/bot
  - Bundles | bundles/installed | missing remove | DELETE /channels/{channelId}/bundles/installed/{id}
  - Channel settings | channels | missing add | POST /channels
  - Channel settings | channels | missing edit | PUT /channels/{channelId}
  - Stream > Polls | chat-polls | missing add | POST /channels/{channelId}/chat-polls
  - Code scripts | code-scripts/versions | missing add | POST /code-scripts/{id}/versions
  - Community | community/trust | missing edit | PUT /channels/{channelId}/community/{userId}/trust
  - Admin > Data requests | compliance/erasure | missing add | POST /compliance/erasure
  - Discord | discord/configs | missing remove | DELETE /channels/{channelId}/discord/configs/{configId}
  - Discord | discord/connections | missing remove | DELETE /channels/{channelId}/discord/connections/{connectionId}
  - Discord | discord/connections/server-consent | missing remove | DELETE /channels/{channelId}/discord/connections/{connectionId}/server-consent
  - Economy | economy/games/consent | missing add | POST /channels/{channelId}/economy/games/consent
  - Economy | economy/games/consent | missing remove | DELETE /channels/{channelId}/economy/games/consent/{viewerUserId}
  - Economy | economy/jars/memberships | missing remove | DELETE /channels/{channelId}/economy/jars/memberships/{membershipId}
  - Security > Outbound hosts | egress-allowlist | missing add | POST /channels/{channelId}/egress-allowlist
  - Security > Outbound hosts | egress-allowlist | missing remove | DELETE /channels/{channelId}/egress-allowlist/{allowlistId}
  - Security > Outbound hosts | egress-allowlist/enabled | missing edit | PUT /channels/{channelId}/egress-allowlist/{allowlistId}/enabled
  - Settings > Twitch health | eventsub/subscriptions | missing add | POST /channels/{channelId}/eventsub/subscriptions
  - Settings > Twitch health | eventsub/subscriptions | missing remove | DELETE /channels/{channelId}/eventsub/subscriptions/{id}
  - Admin > Federation | federation/peers | missing add | POST /federation/peers
  - Admin > Federation | federation/peers/keys | missing add | POST /federation/peers/{peerId}/keys
  - Admin > Federation | federation/peers/keys | missing remove | DELETE /federation/peers/{peerId}/keys/{keyId}
  - Giveaways | giveaways/code-pools | missing remove | DELETE /giveaways/code-pools/{poolId}
  - Stream > Live ops | live-ops/raids | missing remove | DELETE /channels/{channelId}/live-ops/raids
  - Stream > Live ops | live-ops/schedule/segment | missing remove | DELETE /channels/{channelId}/live-ops/schedule/segment/{segmentId}
  - Marketplace | marketplace/publisher-token | missing edit | PUT /channels/{channelId}/marketplace/publisher-token
  - Marketplace | marketplace/publisher-token | missing remove | DELETE /channels/{channelId}/marketplace/publisher-token
  - Moderation | moderation/actions/mass-ban/opt-ins | missing edit | PUT /channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}
  - Moderation | moderation/actions/mass-ban/opt-ins | missing remove | DELETE /channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}
  - Moderation | moderation/auto-shoutout | missing edit | PUT /channels/{channelId}/moderation/auto-shoutout
  - Moderation | moderation/automod | missing add | POST /channels/{channelId}/moderation/automod
  - Moderation | moderation/automod/twitch | missing edit | PUT /channels/{channelId}/moderation/automod/twitch
  - Moderation | moderation/bans | missing remove | DELETE /channels/{channelId}/moderation/bans/{userId}
  - Moderation | moderation/blocked-terms | missing add | POST /channels/{channelId}/moderation/blocked-terms
  - Moderation | moderation/blocked-terms | missing remove | DELETE /channels/{channelId}/moderation/blocked-terms/{term}
  - Moderation | moderation/blocked-terms/all-moderated | missing add | POST /channels/{channelId}/moderation/blocked-terms/all-moderated
  - Moderation | moderation/blocked-terms/all-moderated | missing remove | DELETE /channels/{channelId}/moderation/blocked-terms/all-moderated/{term}
  - Moderation | moderation/chat-filters | missing add | POST /channels/{channelId}/moderation/chat-filters
  - Moderation | moderation/chat-filters | missing edit | PUT /channels/{channelId}/moderation/chat-filters/{filterId}
  - Moderation | moderation/chat-filters | missing remove | DELETE /channels/{channelId}/moderation/chat-filters/{filterId}
  - Moderation | moderation/mass-ban-opt-in | missing edit | PUT /channels/{channelId}/moderation/mass-ban-opt-in
  - Moderation | moderation/moderators | missing add | POST /channels/{channelId}/moderation/moderators
  - Moderation | moderation/moderators | missing remove | DELETE /channels/{channelId}/moderation/moderators/{userId}
  - Moderation | moderation/nuke | missing add | POST /channels/{channelId}/moderation/nuke
  - Moderation | moderation/reports | missing add | POST /channels/{channelId}/moderation/reports
  - Moderation | moderation/reports | missing edit | PATCH /channels/{channelId}/moderation/reports/{reportId}
  - Moderation | moderation/rules | missing add | POST /channels/{channelId}/moderation/rules
  - Moderation | moderation/rules | missing edit | PUT /channels/{channelId}/moderation/rules/{ruleId}
  - Moderation | moderation/rules | missing remove | DELETE /channels/{channelId}/moderation/rules/{ruleId}
  - Moderation | moderation/shared-bans | missing edit | PUT /channels/{channelId}/moderation/shared-bans
  - Moderation | moderation/shared-bans/trusted | missing add | POST /channels/{channelId}/moderation/shared-bans/trusted
  - Moderation | moderation/shared-bans/trusted | missing remove | DELETE /channels/{channelId}/moderation/shared-bans/trusted/{trustedChannelId}
  - Moderation | moderation/shoutout-template | missing edit | PUT /channels/{channelId}/moderation/shoutout-template
  - Moderation | moderation/suspicious | missing add | POST /channels/{channelId}/moderation/suspicious
  - Moderation | moderation/suspicious | missing remove | DELETE /channels/{channelId}/moderation/suspicious/{userId}
  - Music | music/queue | missing add | POST /channels/{channelId}/music/queue
  - Music | music/repeat | missing edit | PATCH /channels/{channelId}/music/repeat
  - Music | music/shuffle | missing edit | PATCH /channels/{channelId}/music/shuffle
  - Music | music/volume | missing edit | PUT /channels/{channelId}/music/volume
  - Moderation > Permits | permits | missing remove | DELETE /channels/{channelId}/permits/{userId}
  - Pick lists | picklists | missing add | POST /picklists
  - Pick lists | picklists | missing edit | PUT /picklists/{id}
  - Pick lists | picklists | missing remove | DELETE /picklists/{id}
  - Admin > Platform | platform/content/audio-assets | missing add | POST /platform/content/audio-assets
  - Admin > Platform | platform/content/audio-assets | missing remove | DELETE /platform/content/audio-assets/{id}
  - Admin > Platform | platform/iam/principals | missing add | POST /platform/iam/principals
  - Sound clips | sound-clips | missing add | POST /sound-clips
  - Sound clips | sound-clips | missing edit | PUT /sound-clips/{id}
  - Sound clips | sound-clips | missing remove | DELETE /sound-clips/{id}
  - Moderation > Spam defense | spam-defense/lockdown | missing add | POST /channels/{channelId}/spam-defense/lockdown
  - Stream > Stream info | stream/game | missing edit | PATCH /channels/{channelId}/stream/game
  - Stream > Stream info | stream/tags | missing edit | PATCH /channels/{channelId}/stream/tags
  - Stream > Stream info | stream/title | missing edit | PATCH /channels/{channelId}/stream/title
  - Supporters | supporters/connections | missing remove | DELETE /supporters/connections/{sourceKey}
  - Admin > System | system/ipc/keys | missing add | POST /system/ipc/keys
  - Admin > System | system/ipc/keys | missing remove | DELETE /system/ipc/keys/{keyId}
  - Admin > System | system/setup/credentials/kick | missing edit | PUT /system/setup/credentials/kick
  - Viewer account | users/profile | missing edit | PUT /users/{userId}/profile
  - Viewer data | viewers/data | missing edit | PUT /viewers/{viewerId}/data/{key}
  - Viewer data | viewers/data | missing remove | DELETE /viewers/{viewerId}/data/{key}
  - Widgets > Gallery | widget-gallery | missing add | POST /widget-gallery
- **S-PROD-ENV** — Stoney, 2026-10-23, after kitte's stream lost its TTS overlay when the dev server on his PC went down: "we need to have a dev environment and a prod environment". Found: `API_BASE_URL=https://dev.nomnomz.bot` on the box, so every overlay link a streamer copies points at the dev address, which rides a tunnel to the Vite dev server on his PC (a single point of failure); `docker-compose.yml` has fixed `container_name: nomnomzbot-*` and fixed host ports (caddy `API_HTTP_PORT`, postgres, redis, adminer), so a second stack cannot run beside it yet. His decisions (AskUserQuestion, 2026-10-23): production runs on the same box as a separate stack; a change reaches production only when he approves a release (master deploys to dev only); kitte and aaoa are testers (Stoney, 2026-10-23: "kitte and aaoa ARE testers"), so they stay on dev with him; production starts empty and nobody moves to it until he says (my first question wrongly offered them as the first production users). Domain table in PRODUCT-ALIGNMENT.md: dev = `dev.nomnomz.bot`, production = `api.nomnomz.bot` (the legal pages already use `nomnomz.bot`). Done when: (1) the compose file takes a stack name (container names, volumes, network and host ports come from it), so `nomnomzbot-prod` runs beside `nomnomzbot` with its own Postgres, Redis, data volume and encryption key, and publishes no host port (the tunnel container joins its network), keeping the 5080/5090 rule; (2) `API_BASE_URL` of each stack is its own address, so prod overlay links never name dev; (3) CI deploys master to dev only, and a release (tag or manual run behind a GitHub environment approval) deploys the same image to prod with the blue/green switchover; (4) the dev address no longer depends on the dev server on his PC: the tunnel points at the box, and the Vite server gets its own name (`vue.nomnomz.bot`, already in its allowed hosts); (5) each environment has its own Twitch app, Discord app and Spotify/YouTube redirect, set in that stack's Admin > Providers; (6) production is proven with a fresh test channel (sign-in, overlay link, TTS plays), and a read-only copy of a channel from dev (counted N of M rows) is ready for the day he moves someone; (7) a health check page per environment shows the commit it runs, and an alert fires when prod is unreachable. Only Stoney can do: the tunnel change, creating the prod Twitch/Discord apps, and saying when anyone switches to production.
- **S-SHOUTOUT-AS-BOT** — Stoney, 2026-10-23, with a screenshot of kitte's chat where the shoutout announcement was posted by QTkittE: "we only do shoutouts from the bot account right?" Found: `TwitchChatApi.SendShoutoutAsync` and `SendAnnouncementAsync` send `moderator_id` = the broadcaster, with the broadcaster's token, so the announcement shows the streamer's name (the class comment says acting as the bot identity "is a future enhancement"). The rule (bot-speaks-in-one-voice, moderation-runs-as-operator: autonomous bot actions stay the bot) says the bot account. Done when: an automatic or command shoutout and its announcement are sent as the channel's bot account (the bot token, `moderator_id` = the bot), the bot is made moderator (or the card says so) with the scopes `moderator:manage:shoutouts` and `moderator:manage:announcements`, a streamer without a bot account falls back to their own account with the card saying so, and a test shows the sender id on both calls.
- **S-GIFT-PLAN** — Stoney, 2026-10-29, verbatim: "i am laking the ability to gift a user a sub in the admin dasboard for N months or permanent for any tier." Read 2026-10-29: the admin grant (`EntitlementGrant`, `POST /admin/billing/channels/{id}/grants`, `BillingChannelPanel.vue`) always needs an `ExpiresAt` (the entity doc says "there is no indefinite comp"). Done when: the admin picks any tier and a length of N months or Forever for one channel, the channel's tier and limits change at once and stay until the end date (or for good), the admin can end a gift early, both migration sets carry a nullable end date, and a test checks the stored grant and the resolved tier for both cases.
- **S-INVITE-TIER** — Stoney, 2026-10-29, verbatim: "i want the invite code system to be a real invite that is actually usable with a tier linked to it so i can hand out custom subscriptions with any tier attached to them." Read 2026-10-29: `InviteCode` holds `GrantsTierId` but no length; redeeming calls `GrantTierAsync` (a permanent subscription row); the only redeem surface is the box in channel settings (`settings/billing/components/InvitePanel.vue`); there is no shareable link. Done when: an admin makes an invite with any tier and a length (N months or Forever) and copies a link; a new streamer who opens the link signs up and lands on that tier, and an existing streamer who opens it gets it on their channel; redeeming creates the same gift as S-GIFT-PLAN; a test drives create, open link, sign up, redeem and checks the stored gift and tier. Needs S-GIFT-PLAN first.
- **S-SCRIPT-TTS-WAIT** — Stoney, 2026-10-29, verbatim: "anda_six just had commands fail for execution imits so i like you to see if this is a code bug or if that hte limits are set too low for the regular tier, i want a fair assesment keeping in mind the cost of hosting". Read 2026-10-29 on the box: 9 of 14 anda_six runs today failed with "Execution exceeded its time budget." (the 8 s per-run wall clock, the same for every tier, `ScriptContracts.cs:48`); his month use is 91 543 of 300 000 ms. Each failed run waits in `nnz.api.tts.speak` on the default voice `en-US-AvaMultilingualNeural`, which took 7-15 s per short clip from the box (curl timing 19:29). The meter also counts that wait as script time (`ScriptExecutionMeter` records wall time). Done when: a TTS host call cannot spend a script's budget on a slow voice, waiting on a host call is not billed as script time, the default-voice synthesis on the box is back near 1 s, and a test shows a slow voice no longer fails the run.
- **S-FREE-TIER** — Stoney, 2026-10-29, verbatim: "i forgot that we did not have a free tier, can we make a free tier possible without scripts?" This reverses the older rule "no free hosted tier; self-host is the only free path". Read 2026-10-29: a hosted channel without a subscription falls back to `base` (`EffectiveTierRule.BaseTierKey`), scripts included, and Stripe is not live, so today every hosted channel is on Base for nothing. The key `free` is taken by the self-host marker. A limit of 0 does not refuse a script today: `CheckSandboxBudgetAsync` asks for 0 ms, so `used + 0 <= 0` passes until the first run is recorded. Done when: a public hosted tier with price 0 (its own key, shown as Free) has no code scripts (the script editor and every run refuse with a plain "needs Base" reason, and a limit of 0 refuses), small TTS and storage limits, a hosted channel without a subscription lands on it, the channels on the box today keep their current tier through a forever gift (S-GIFT-PLAN) before the default changes, and a test checks the refused run and the resolved tier. Needs S-GIFT-PLAN first. Stoney's answers, 2026-10-29: Free gets a monthly TTS total of "25 000 chars a month" (a new monthly meter; Base and up keep no monthly total); existing channels: "aaoa_, qtkitte, iFiLLz and me go to the unlimited tier. anda goes to the tier that makes things work for what he needs right now. my latest spank commands failed a few times just now. everyone else goes to free once they onboard with the proper permissions to function as a bot for them."; new sign-ups: "Base trial, then Free" (14 days, Arc's pick, until Stoney names a length). Proposed Free limits (Arc, from the October data): no code scripts, 200 characters per TTS line, 25 MB sound clips, 25 MB assets.
- **S-TTS-CACHE-EVICT** — found by the docs fact-check, 2026-10-29 (docs-work/issues.md item 29): `TtsService.cs:109-112` evicts "the oldest" clip with `_cache.Keys.First()`, but a Dictionary keeps no age order (a freed slot is reused), so a full cache can drop a fresh clip and keep a stale one. Done when: the cache drops the least recently used clip, and a test fills it past 200 and checks which clip is gone.
- **S-ADMIN-DIAGNOSE** — same message as S-ADMIN-ACT-AS ("i need highly detailed and informative and feature rich tools in the admin pannel"). Read 2026-10-30: 91 of 94 admin endpoints are already called by the Vue dashboard, but no admin view answers "what went wrong for this channel and why" without acting as the streamer. The data exists: pipeline executions with steps (`channels/{id}/pipeline-executions`), the event journal (`event-store/channels/{id}/journal`), usage meters (`billing/usage`, `UsageRecords`, `TtsUsageRecords`), tier and limits, moderation log, Discord dispatch log, EventSub health, Twitch scope diagnostics. Done when: the admin opens one channel and sees its health and failures in one place (layout settled with Stoney first), each row drills down to the exact error, step, duration and limit it hit, without impersonation. Widened 2026-10-30 — Stoney on a one-channel layout question: "Too short sighted view of the scope". The full admin map (57 pages and tabs in 13 groups: 18 exist, 15 thin, 24 missing; 18 server gaps G1-G18; a 25-slice build order, anda_six's case in slices 1-6) was drafted at the session scratchpad `admin-ia.md` and goes to `.claude/docs/design/admin-console-map.md`. Stoney's answers (AskUserQuestion, 2026-10-30): channel data reads go through a "New admin read" (one admin endpoint per channel with sections, not support sessions passing the channel checks); on reasons, verbatim: "Access logs facing the user are only needed when they grant me the ability to act in their name, read only insights should not require this"; Channels and Tenants: "Merge"; scope: "Yes, build it" in the map's order.
- **S-MUSIC-OWNER-CONTROL-TRUTH** - Stoney, 2026-10-30: "i just used the volume command in chat and it told me it changed it but it did not". The journal shows `!volume` twice (15:31:20, 15:31:39) while the director sat in Starting (a request waiting in Spotify's queue, `start_still_queued` since 802c60536 keeps Starting for minutes); both times the director journaled `OwnerVolume` with reason `ignored` (`PlaybackDirector.Starting.cs:187`), and `MusicService.SendOwnerControlAsync` (`MusicService.cs:1415`) still returned success, because `IPlaybackInputSink.SendAsync` reports no outcome. Done when: volume, mute and duck apply in Starting; every owner control (pause, resume, skip, previous, seek, volume, mute) that the director ignores returns a failure, and chat says it did not happen; tests prove both for each control.
- **S-OPENAPI-NULLABLE-REF-OPTIONAL** - found 2026-10-30 in S-ADMIN-TENANTS: the server writes JSON with `WhenWritingNull` (`MvcJsonOptionsExtensions.cs:28`), so a null field is absent, but `OmitNullableRequiredSchemaTransformer` keeps a nullable object reference required, so the generated type says `channel: null | AdminTenantChannel` while the wire has no `channel` key; a `!== null` check then lets `undefined` through (it crashed the Act as dialog in a spec). Done when: every nullable property, object references included, is optional in `server/openapi/v1.json`, the dashboard type-check passes after `gen:api`, and a server test proves the schema of a DTO with a nullable record property lists it as not required.
- **S-JOURNAL-OBS-METERS** - found 2026-10-30 while reading the journal: OBS `InputVolumeMeters` events are journaled as `ObsEventReceivedEvent`, 22,406 rows in one hour on the box (many per second). Done when: high-rate OBS meter events are not journaled (they still reach live consumers), and a test proves a meter event writes no journal row while a scene change still does.
- **S-VIEWER-TEMPLATE-REFUSAL-NOTICE** - Found 2026-10-31 closing S-TEMPLATE-VIEWER-LOGIC. A viewer text refused as too_deep, too_long or no_permission is used as typed (`ViewerInputTemplateService.cs:86-91`), so chat shows and TTS speaks the raw braces, and `ViewerTemplateRefusedEvent` has no handler. Done when: the streamer sees the refusal (reason and viewer) where reward and TTS activity shows, and a test proves the event reaches that surface.
- **S-TTS-EFFECT-HELPERS** - Stoney, 2026-10-30, asking for a template that makes Edge TTS sound funny: "i do like to have proper SSML control with them like yell". Read 2026-10-30: `{text.yell}` only uppercases and adds "!"; viewer TTS text is one plain segment, XML-escaped before `TtsSegmentSsml.Build` (no SSML injection); per-segment voice, rate, pitch and pauses exist (`TtsSegment`, `TtsProsody`) but only pipeline `play_tts` segments can set them, and there is no volume. Done when: `tts.*` template helpers (yell, whisper, slow, fast, pitch, pause, and the like) mark a part of the text, the TTS path turns the marks into segments with clamped prosody, chat shows the text without the marks, a viewer cannot forge a mark by typing it, Edge's support for each prosody attribute is proven with a real synthesis call (not assumed), and tests check the built SSML and the chat text. Also, Stoney, 2026-10-30, after `{text.leet:elite leet speak 1337}`: "there was 0 leetspeak pronounciation in there". The journal shows the voice got `3l173 l337 speak 1337`: `SpokenNameFormatter.ApplyToText` (BareLeetWord, de8cebb84, added so a typed name like f0xb17 is said "foxbit") decoded the helper's `5p34k` back to `speak`. Done also when: text a helper produced is spoken as produced (never leet-decoded or name-cleaned), the cleaner still fixes names and words a person typed, and a test speaks `{text.leet:speak}` as `5p34k` while a typed `f0xb17` is still `foxbit`. Also, Stoney, 2026-10-30, on `{text.repeat:3|b-}bye`: "this does not work with microsoft's voices, they don't stutter unless you phonetically control them they say teeheigts and so on". `text.stutter` and letter repeats are chat effects: Microsoft voices read a lone letter by its name. Done also when: a spoken stutter (and other sound effects such as a hiccup) is built from sayable sounds (a syllable like "buh", or an SSML `phoneme` if Edge accepts it, proven with a real synthesis call), never from bare letters, and a test checks the text or SSML the voice receives.
- **S-OBS-LIVE-FULL-HEIGHT** — Stoney on the OBS Live tab (bento grid uses only the top two thirds; Sources and Audio mixer scroll inside fixed boxes): "span the page". Done when: the grid fills the viewport height and panels show all rows when the space is there. Checked by lane C2's acceptance (S-OBS-BENTO).
- **S-AUDIO-TTS-ROUTING** — "the audio browser source is doing the tts instead of the tts browser source." Done when: TTS plays only in the TTS browser source.
- **S-TRIGGERS-TIMELINE-LAYOUT** — "triggers and timeline needs proper layout in its pannel."
- **S-VOICE-LISTENER** — "the listener is not doing much listening and i need the popout button too so put them in the header of the page side by side." Done when: the listener hears and reports matches, and the page header holds the listener status and a popout button side by side.
- **S-RESET-DEFAULTS-EVERYWHERE** — "you need to ensure me i can always reset to platform defaults." Done when: every surface that has a platform default offers Reset to default (counted N of M).
- **S-PIPELINE-NO-SHIFT-AND-CHAIN** — "the pipeline editor needs to not layout shift when toggeling the change pannel, and i need a way to not manually copy the text in the follow up step and tie them together and use the previously made text string." Done when: opening the step panel moves nothing, and a step can use an earlier step's output text.
- **S-SELECTION-CONSISTENT** — "all but overlays start out with no selection so make this consistent please, it also overflows on the page."
- **S-BUILDABLES-PARITY** — Stoney, 2026-10-22, after the Overlays page had no Create and no Delete: "i want all user buildables to behave the same and have the same tooling". The buildables are overlays, code scripts, commands, timers, pipelines, chat triggers, rewards and event responses. Done when one table (kept in a spec that reads the views) shows every buildable has: a New button and dialog, a delete confirm that lists the counted blast radius, an On/Off switch, clone, a test run, and (for code) the same editor and saved versions. Status 2026-10-22: overlays have Create, Delete with the counted list and Duplicate; scripts have Create, Delete with the list and Duplicate; timers have Create, Delete (nothing references a timer, so no list) and Duplicate; commands name what still runs them before Delete. Still open: Duplicate for commands, a test run for commands and timers, and the same table for chat triggers, rewards and event responses.
- **S-SCRIPTS-SDK-TYPED** — "code scripts are still lingered with `const nnz = (window as any).NomNomz` we agreed on full type safety and a full featured SDK."
- **S-REPLY-TYPES-EVERYWHERE** — "reply types are still inconsistent, we agreed on all types everywhere, so investigate all places that are missing one or more of the options." Done when: every reply surface offers every reply type (counted N of M).
- **S-PLAYER-BUTTON-ORDER** — "the order of the buttons make no sense, it is unclear why the toggle is before the name and probably should just be at the end."
- **S-PLAYER-BUTTONS-STREAMDECK** — "the button editor is not at all what i asked for, i just want to be able to pick from any of the streamdeck plugin buttons (as a integrated copy of all buttons) and be allowed to drag all the buttons around, so add a pannel header button with the add button button that opens up a picker with edit options too, same as the streamdeck plugin."
- **S-PANEL-THIRD-COLUMN** — "the request rules pannel proably fits just fine as a 3rd  column on this breakpont and must be consistent with the other pannel behaviors."
- **S-YOUTUBE-REDEEM-SAVE** — "the change to who can redeem youtube does not make the save button available and it is unclear if the action is applied or not."
- **S-TTS-HISTORY-EMPTY** — "the tts history is empty."
- **S-PROFANITY-OFF-STILL-BLOCKS** — "censor profanity is disabled but JD's !telsell message did not work untill he removed Dick from his message."
- **S-PRONUNCIATION-PREVIEW** — "my name pronounciation is not lined up, and it needs a preview button so the broadcaster can make it right without using twitch to find out."
- **S-MEDIA-SHARE-PLAYBACK** — "media share is still not showing any playback opportunities, it is not playing on stream either, i need full control on all fronts on this, settings pannel has the same breakpoint issue as the other one previously mentioned."
- **S-SYSTEM-COMMANDS-APART** — "!permit and the inverse should be a system command that is always on, we need to better handle system stuff and not have user stuff mixed in, so please check what is a manual duplicate of system stuff and move it out to system please." Done when: !permit and its inverse are always-on system commands with no off switch; the Commands list shows only the channel's own commands, system commands sit in their own section; every channel command that duplicates a system one is counted (N of M) and moved to system.
- **S-INTEGRATIONS-READABLE** — Stoney on Setup › Integrations (Connected services list: every row stacks status, purpose, account, permission sets, "Can do: premium", own-app and client id as loose lines): "this is getting too messy to read". Done when: each row reads at a glance (name + status + account on one line, details behind the row or in its panel), raw tokens like "premium" read in plain words, and every service row follows the same layout. Starts after lane B4 (S-PAGE-SPOTIFY-OWN-APP), which edits this page.
- **S-OVERLAY-OBS-SETUP-HINTS** — Stoney, setting up Required overlays: "what is the point of tts caption audio source?" and "what is the display size it need?". The page names neither. FirstPartyWidgetCatalogue.cs:284-288 even tells the streamer to keep "Control audio via OBS" ON for TTS Caption, while its live widget has enableAudio false and Bot Audio plays all TTS. Done when: every overlay row (Required overlays and the overlay list) says its browser-source size and whether to tick "Control audio via OBS", from one catalogue field each, and the caption description no longer claims it plays sound. Stoney then set the design: "i don't need extra text to read when a green light says it all. i mean to properly educate what a widget needs to be setup as, like audio control or not, shutdown or not, and what frame size, so i am thinking of adding a information dialog button next to the copy address, or better show a connect when not setup correctly and open the dialog and when it is connected then show a configure button. just a proper title and short desciption in the list and more details in the dialog". So the row keeps title, short description and status; its button is Connect (not loaded) or Configure (loaded), both opening one setup dialog with size, audio control, shutdown-when-hidden, the OBS steps and Copy address.
- **S-DISCORD-SETTINGS-PICKERS** — "why is discord in the main pannel and not in settings? i still can not setup any reactions that go to discord, everything is locked and nothing is showing anything i can pick from, the settings pannel same issue. i don't want to fill in any id's, fetch the usernames from discord."

---

## OWNER REQUEST 2026-10-20 — live event subscriptions, and a page-by-page cleanup tour

Owner words are in `dashboard-owner-words.md` (2026-10-19 and 2026-10-20 entries). One dashboard page at a time; server slices run beside them.

- **S-SUB-WIDGET** — a widget page sends `Subscribe(widgetId, events)` from its registered handlers (`on`, `onAny` = `*`); the server stores the widget's catalogue default joined with that set, and every routing site uses one `Widget.Wants`. Done when the hub, routing and Jint SDK tests pass and the live Bot Audio rows hold only `tts_speak`.
- **S-SUB-DASHBOARD-HUB** — the Vue hub client (`dashboard/src/realtime/dashboardHub.ts`, the `payloads.ts` comment and `__tests__/dashboardHub.spec.ts`) invokes `Subscribe(channelId, classes)`, the server's name for the class-join hub method; it ships in the same deploy as the server rename (KMP uses `JoinChannel`, which stays).
- **S-SUB-DASHBOARD** — an open page joins only the event classes something on it shows (`useLiveClasses`, the work-in-progress patch at the scratchpad `dashboard-classes-wip/`). After S-SUB-DASHBOARD-HUB is deployed.
- **S-PAGE-QUOTES-ROW** — the quote number, text and actions share one row line (visual balance).
- **S-CHAT-HTML-PLAIN** — the chat Display panel gets "Show HTML as plain text" (per device); the channel switch stays in Settings › Features.
- **S-GAMES-SOON** — Games becomes a coming-soon page, and the seeded games and their chat words stop running (turned off, not deleted).
- **S-PAGE-EVENT-REPLY** — an event response shows the lines that will really be posted in one editable list (the platform default lines are the starting text, with Reset), and no control that cannot work ("Send a test" is removed until it works).
- **S-PAGE-OVERLAYS** — the audio levels move out of the overlay list column; settings rows show label and help only (no key or type names); a reward is picked, not typed as an id; a JSON group is not shown raw.
- **S-PAGE-SCRIPTS** — the script detail shows what a person needs (trigger, settings, test with its own events), not raw powers and the full code; the empty session column does not take a third of the page.
- **S-PAGE-OBS** — the OBS page is reorganized so the settings are not hidden in a collapsed section at the bottom and the live controls fit a streamer who is live.
- **S-PAGE-MUSIC-SETTINGS** — the music settings panel is regrouped into clear sections.
- **S-CHAT-BADGES** — Twitch's API has no endpoint that lists a user's own badges or sets the worn one (checked 2026-10-20: only Get Channel Chat Badges and Get Global Chat Badges, both catalogues). The Chat identity panel says the truth ("you choose badges on Twitch, in Chat Identity beside the chat box") with a button that opens the channel's Twitch popout chat.
- **S-CHAT-SOURCE-BADGES** — chat messages also read `source_badges` (shared chat), which `ChatTranslators.ReadBadges` skips today.
- **S-FOCUS-OPEN** — an overlay opened with the mouse focuses its own panel, not its first button or link (a text field still takes focus); the account menu becomes a dropdown menu with menu items, not underlined ghost buttons. A structure test fails on a wrapper without it.
- **S-PAGE-PRONUNCIATION** — one column header row instead of the labels repeated in every row, the add row lined up with the list columns, and the Match labels in the page's language.
- **S-TTS-SAMPLES-PREGEN** — every voice sample is generated ahead of time and served from storage, so "Play sample" starts at once.
- **S-PAGE-MEDIA-SHARE** — every queue item has its controls (play now, skip, remove, ban the sharer), and the page is laid out around the queue.
- **S-PAGE-DISCORD** — the Discord page shows what the bot does in Discord and lets the streamer set it up.
- **S-PAGE-READABILITY** — each Readability option uses the control its values call for (switch, segmented control, select, slider).
- **S-PAGE-OWN-BOT** — the "Your channel's own bot" card has one action, "Connect your own bot"; the browser sign-in is only the fallback inside that flow, and the status row shows the bot's real picture.
- **S-PAGE-FEATURES** — the Features page lists every feature the server checks (N of M against the `FeatureService` catalogue, missing entries added on the server) grouped by area.
- **S-PAGE-SPOTIFY-OWN-APP** — "Your own Spotify app" is shown only when it is needed (Spotify not connected and no shared app) or when the streamer asks for it from the Spotify row; a connected Spotify shows which app it uses in its row, not an open form. Today `IntegrationsView.vue` shows the form to everyone with `integration:write`.
- **S-NAV-ONE-HOME** — a page has one home in the navigation. Discord and Supporter sources open the same page from the main menu and from Settings (`settings/route.ts` reuses the main route's component); the setup pages live in Settings, and the main entry and its route go outright (no redirect: frontend-ia.md §13, `check-no-compat.py`).
- **S-PAGE-SUPPORTER-SOURCES** — the Supporter sources page is reorganized.
- **S-PAGE-API-KEY-EVENTS** — the "Events a key can listen to" card goes; each key with the listen scope gets an info button that lists the events it can stream.
- **S-PAGE-PERMISSIONS** — the Permissions page is reorganized so it is not one long scroll.
- **S-JOURNAL-EXPORT-STREAM** — the journal export streams to the response instead of filling a `MemoryStream` (`EventStoreController.Export`), and the browser saves it as a native download with progress instead of reading it into one string and a blob (`JournalFilePanel.vue`, `lib/download.ts`). Measured 2026-10-20: Stoney's channel holds 1,423,008 events (716 MB of payload); the export ran 102.7 s with no feedback. Done when that export starts saving at once and the saved file holds 1,423,008 lines. The API held 3.6 GB about 25 minutes after that export (docker stats, 2026-10-20); measure the process memory before and after the streamed export.
- **S-MENU-WIDTH-CHEVRON** — every menu is wide enough that no item label wraps (fixed once in the shared dropdown menu content), and an item that opens a panel, sub-view or submenu ends with a chevron; every menu counted N of M.
- **S-PAGE-ADMIN-PROVIDERS** — Admin › Providers shows each provider as one row (name, state, stored client id) with an Edit button that opens the form in a dialog; no open form for a stored app. The same pattern serves every stored-credential form (the channel's own Spotify app too).
- **S-VIEW-AS-GUARD** — starting or ending "view as" checks the open page again, so a page the viewed role cannot open sends the person to the first page it can (today `useViewAs.change` only refreshes the data). The admin routes already check the page (`beforeEnter: adminOnly`, and the server answers `IsAdmin=false` under view-as); the gap is that the open page is never checked again. The sidebar footer shows the viewed role. The Settings and Admin back entries never disappear: they lead to the first page the current role can open (today the viewer role loses the only way back).
- **S-PAGE-ADMIN-PLATFORM-DEFAULTS** — a refused or failed list on Admin › Platform defaults shows the error, never "No ... are listed". Reorganize further only if the page, seen as the admin without "view as", is a mess too.
- **S-PAGE-ADMIN-SYSTEM** — Admin › System names each health check in plain words with what it means, shows a time only when it is slow, shows the deployed commit and build date instead of "0.1.0.0", and says what "active channels" counts.
- **S-JOURNAL-STATUS-NOISE** — 998,017 of Stoney's 1,423,008 journal events (70%) are `EventSubSubscriptionStatusChangedEvent`. Only a real state change is journaled, not each re-create on a reconnect.
- **S-GDPR-EXPORT-COMPLETE** — the personal data export (`GET /gdpr/export`, 19k lines for Stoney) is checked against every table that holds the person's data (N of M), and nothing is cut short.
- **S-TIER-LIMITS-REAL** — tier limits fit the real hosting bill and disk (295 GB box, 109 GB free; the heaviest channel uses 3.4 MB of sound clips and 10.7 MB of assets). `tts_max_characters` is a per-message cap but is shown as "TTS characters per month"; the monthly TTS budget is its own metered limit. Near-free keys (commands, timers, event responses, response variations) are not tier limits; the stale tier rows in the live database are removed. Values (Arc, 2026-10-20, by the real-cost rule): sound clip storage and channel asset storage each Base 25 MB, Pro 100 MB, Premium 250 MB (Premium's 500 MB in total is about 35 times the 14.1 MB the heaviest real channel stores, and 100 full Premium channels use 50 GB of the 109 GB free); script CPU per month Base 30 min, Pro 2 h, Premium 6 h (the heaviest channel used 7.4 min this month); TTS per message 500 characters on every tier (a Twitch chat message holds at most 500); the monthly TTS budget per tier costs at most a quarter of the plan price at the hosted provider's price, checked against its live price page.
- **S-PAGE-RESOURCE-LIMITS** — limits show in units a person reads (MB, minutes, characters), and the page is reorganized.
- **S-PAGE-BILLING-PLANS** — each plan shows its limits as plain labels with units, laid out to compare the plans, never raw keys or byte counts.
- **S-PAGE-EVENT-JOURNAL** — the event journal page shows a person what happened in plain words; the export, import and repair tools are secondary.
- **S-PAGE-EVENTSUB-HEALTH** — the EventSub health view is reorganized and says only what a person needs.
- **S-PAGE-ADMIN-DETAIL** — a click on a channel or a user in the admin lists opens its detail.
- **S-SPAM-FULL-LOG** — every chat message the spam engine evaluates gets a verdict row, and the dashboard shows the full log for spot checks. Measured 2026-10-20 in Stoney's channel: 2,476 `SpamDetections` rows for 13,078 chat messages since 2026-09-03 (about 19%), and no row after 2026-10-15 while chat ran until 2026-10-18. The log shows the message, the person, the signals, the confidence, the trust tier, what would have happened and what did happen, filters by each, lets a moderator mark a verdict right or wrong, and shows per automated action how often it would have been wrong, so Stoney knows when it is safe to turn that action on.
- **S-BAN-BY-NAME** — no form asks for a user id. Every place that names a person to ban, time out, block or grant takes a name with a search picker (login or display name). Count every user-id input in the dashboard first (N of M).
- **S-PAGE-ADMIN-DATA-REQUESTS** — Admin › Data requests says what happened in plain words: an export row counts the rows exported (not "rows changed"), "self_service" reads as "the person themselves", and the six-count ledger card becomes counts on the status filter.
- **S-INVITE-CODES** — an invite code can be revoked (deleted), and a test proves a code does what it promises at sign-up (it lets the person in, counts a use, and stops at its limit or expiry). If nothing reads a code at sign-up, that is the bug to fix.

## OWNER REQUEST 2026-10-20 — the viewer side: own stats, channel search, any channel as yourself

Owner words in `dashboard-owner-words.md` (2026-10-20). Spec: frontend-ia.md §3.3, §3.6, §3a, §10.4. Measured 2026-10-20: Vue builds 1 of 14 viewer pages and capabilities (3 partial, 10 not built); the server has 9 of 14 ready (3 partial, 1 missing, 1 needs none). A viewer who opens `/app/u/<channel>` sees "No access" inside the operator frame (`DashboardLayout.vue:90`); the channel search exists only on the viewer chat page; "view as viewer" keeps the operator frame.

The shell rule: the shell is chosen per channel from the held action keys (`roles/effective/me`), never the role name. One or more management page held in that channel → operator shell `/app/u/X`, showing only those pages. None → viewer shell `/me/X`. `/app/u/X` without a held page goes to `/me/X`, never a locked door. A channel the bot does not serve → `/me/X/twitch`, chat only. "View as viewer" opens the same viewer shell for the broadcaster's own channel, with the banner and a way back.

Arc's decisions (2026-10-20, from Stoney's rules): point balance and points earned may rank on a board the broadcaster marks public; spending never shows to viewers. Rankings become opt-in (Stoney's opt-in, default-deny rule): a viewer appears on a board only after turning it on. A moderator who picks a channel they moderate lands in the operator shell, with a "View as a viewer here" link.

Every viewer page carries the bully-data check: own data plus opt-in playful rankings; never another viewer's mod history, trust level, account age, spending, watch time or activity gaps.

- **S-VIEWER-SHELL-NAV** — one viewer navigation per channel under `/me/:channel/...` (My channel, Chat, Now playing, Leaderboards, Points and store, Games, Me); the `/app/me/*` scaffolds go. Done when a router spec resolves the 7 entries to `/me/<channel>/...` and a structure spec fails on any `dashboard-viewer-*` route.
- **S-VIEWER-RUNG** — one rung guard applies the shell rule from the held keys. Done when a router spec proves: no held keys sends `/app/u/x/commands` to `/me/x`; `commands:read` keeps it; an off-bot channel goes to `/me/x/twitch`; a viewer of an onboarded channel never sees "No access".
- **S-VIEWER-SEARCH** — the channel finder ("Visit a channel") is in the channel switch on every page; a pick goes to `/me/<login>` and the rung guard forwards a managed channel to the operator shell. Done when a component spec picks an on-bot and an off-bot channel from a non-chat page and asserts both routes.
- **S-VIEWER-LANDING** — a person with no own and no moderated channel lands on My channels (`/me`) after sign-in. Done when a router spec resolves `/app` to `/me` with empty lists and to `/app/u/<own>` with an own channel.
- **S-VIEWER-MY-CHANNELS** — the viewer home: one card per watched channel (live badge, Open; the first live channel's Open is the primary), plus "Channels you manage". Done when a view spec with two watched channels, one live, asserts two cards, one primary button on the live card, and the `/me/<login>` link.
- **S-VIEWER-CHANNEL-HOME** — My channel shows the person's own tiles, own queue, own recent messages (paged) and the commands they can use with their last use. Done when a view spec asserts message and command rows carry the caller's fields and no other user's id.
- **S-VIEWER-RANKING-READ** (server) — one ranking read on the existing leaderboard family (`ranking?boards=a,b&period=&top=`), each board a registered class, with a `me` row. Fixes: a viewer reads only public boards; `top` capped at 50; display names, not Twitch ids; `spent` is never a public board; opt-in consent. Done when service tests prove each fix and that the caller's `me` rank equals their row.
- **S-VIEWER-LEADERBOARDS** — the leaderboard page: a tab per board, the top table, the caller's own row pinned below when outside the top, and "Show me on the leaderboards". Done when a view spec asserts the pinned own row, the consent post and a kept period after a remount.
- **S-VIEWER-RANKING-PLAYFUL** (server) — boards for commands used and game wins, opt-in. Done when service tests seed 3 viewers and assert the order, the values and the absence of a viewer who has not opted in.
- **S-VIEWER-VIEW-AS-SHELL** — "View as viewer" opens `/me/<own channel>` in the viewer shell; exit returns to the page left. After S-VIEW-AS-GUARD. Done when a spec starts the preview from `/app/u/<own>/commands`, asserts `/me/<own>` and the banner, and that exit returns.
- **S-VIEWER-NOW-PLAYING** — now playing with progress, the queue with the caller's songs marked, and a request form, live. Done when a view spec asserts the track, the marked rows and the request post with the new place in line.
- **S-VIEWER-POINTS-STORE** — own balance, the catalog with Buy (confirm with the cost and the balance after), own purchases (a self option on the existing purchases read if the caller cannot list them yet). Done when a view spec buys one item and asserts the body, the balance after and the new purchase row.
- **S-VIEWER-GAMES** — after S-GAMES-SOON is lifted: game cards, consent on the first play, own history. Done when a view spec asserts the consent dialog on the first play and none on the second.
- **S-VIEWER-ME** — own account: pronouns, linked accounts with link and unlink, My data. Done when a view spec asserts the pronouns PUT and an unlink confirm that removes the row.
- **S-VIEWER-ME-CHANNEL** — own TTS voice and own standing in one channel, standing by name, never a level number. Done when a view spec asserts the voice PUT and a standing name with no digit.

## OWNER REQUEST 2026-10-19 (night): Spotify keeps its own queue while YouTube takes over at the song boundary; YouTube keeps playing from the streamer's own music

Stoney, verbatim: "so let me be clear one more time about the logic. spotify plays it's own auto queue and does its own magic, the fair queue system will ALWAYS dispatch ONE song into the manual spotify queue if there is one requested, so spotify has its auto queue AND 1 song dispatched automatically. and then handle the youtube transition on top of that by pausing spotify playback right as the next song plays, then make youtube play, when youtube is end - 3s we resume spotify again it is really important to keep spotify doing what it does best while we correctly handle youtube's takeover and its ending of playback"

Stoney, verbatim: "so if the queue says: 1 yt:abcd, 2: sp:abcd then we queue sp:abcd to spotify even if yt:abcd needs to play first, it ensures that spotify plays the right song when we resume it's playback after youtube has finished, the same goes for when there are 3 youtube songs before the next spotify song"

Stoney, verbatim: "I don't know what stream elements does for youtube but I believe they do have something for keeping youtube playing"; after bamo16's answer (recorded verbatim in `dashboard-owner-words.md`): "we probably need something that can provide us tracks to the taste of the streamer but not sure how we can do this with a similar quality as youtube"

Benchmark (rule research-is-a-benchmark): `benchmarks/song-request-playback.md` (StreamElements, Nightbot, Streamlabs, Moobot, bamo16). A YouTube Mix ("RD" radio list) is refused in an embed with error 150, so YouTube's own radio cannot be the fallback. Every partial or missing benchmark row is a slice below.

### S-SR-OWNER-HANDOVER: Spotify one-ahead, YouTube takes over at Spotify's song boundary, Spotify resumes 3 s before YouTube ends

Done when: the spec rows 31-37 in `spec/music-playback-determinism.md` pass as director tests (red on the old code first); the Music Player page reports ENDING 3 s before a video ends; a live YouTube request on a channel with Spotify playing pauses Spotify within about 1 s of its next song starting and resumes it 3 s before the YouTube song ends (journal proof).

### S-SR-FALLBACK-PLAYLIST: with an empty queue and no Spotify, the Music Player plays the streamer's fallback music

Done when: a YouTube-only channel with an empty queue plays a fallback song instead of going Idle (`PlaybackDirector.Owner.cs` EndOfQueueAsync); turning requests off plays only the fallback; the dashboard warns when the fallback is empty (dead air); a director test proves an empty queue with a fallback pool starts a fallback item and never touches Spotify.

### S-SR-FALLBACK-POOL: the fallback pool is the unique video ids across the streamer's chosen YouTube playlists

Done when: the streamer picks one or more own YouTube playlists in the music settings; the pool holds each video id once across them and refreshes on a schedule; a test proves two playlists sharing a video give one pool entry.

### S-SR-FALLBACK-YT-SOURCE: a pasted YouTube playlist link is accepted as a fallback source

Done when: a pasted playlist URL (not only a picked one) becomes a pool source; an invalid or private playlist is refused with a clear reason.

### S-SR-FALLBACK-HISTORY: songs the channel's viewers requested and heard to the end fill the pool when no playlist is set

Done when: with no fallback playlist, the pool is the channel's own played requests that were not skipped; a test proves a skipped request never enters the pool.

### S-SR-FALLBACK-SAVED-LIST: a list kept in the bot, with a "save this song" button on the player

Done when: the now-playing control saves the current song into the channel's fallback list; the list is editable in the music settings.

### S-SR-FALLBACK-RANDOM: the fallback pick is random and never repeats a recent song

Done when: picks come from a shuffled pass over the whole pool (no song again until the pass ends, no song from the last N played); a test proves N picks from a pool of N are all different.

### S-SR-FALLBACK-FILTERS: the pool skips very long songs and songs already in the queue

Done when: songs over the request length cap and songs already queued are never picked; a test proves each exclusion.

### S-SR-FALLBACK-LOOKAHEAD: when a song starts and nothing is next, one fallback song is lined up

Done when: the check runs at each song start (bamo16's timing, the same one-ahead rule as Spotify); exactly one fallback item is ever lined up.

### S-SR-FALLBACK-YIELD: a new request plays right after the current fallback song, and fallback songs look different in the queue

Done when: a request that arrives during a fallback song plays next, after that song ends (no cut); the queue view marks fallback songs in a muted style; a director test proves the order.

### S-SR-FALLBACK-COLLECTIONS: the pool is split into collections (genre, mood) that switch on and off

Done when: each source playlist is a collection with an on/off switch; only switched-on collections feed the pool.

### S-SR-PLAYLIST-ONLY: requests can be limited to songs in the streamer's own lists

Done when: a setting refuses requests that are not in the fallback pool, with a reply that names the rule.

### S-SR-PLAYER-SURFACES: YouTube plays in the OBS Music Player, the dashboard player and a public request page

Done when: each surface is documented with its role, and only one of them is the music output at a time.

### S-SR-PLAYER-PRESENCE-ALERT: the streamer is told when a request waits because no Music Player page is open

Done when: a waiting YouTube request with no player page raises one actionable dashboard notice and one chat-safe hint; the notice clears when the page connects.

### S-SR-ETA-REPLY: the request reply names the queue position and the wait

Done when: an accepted request reply says the position and an estimated wait from the durations ahead of it.

### S-SR-PRIORITY-LANE: an optional priority lane for tippers or subscribers

Done when: a setting moves qualifying requests ahead inside the fair order, and the reply says why.

### S-SR-VOTESKIP: viewers vote to skip with a threshold

Done when: `!voteskip` counts unique viewers, skips at the set threshold, and the threshold is configurable.

### S-SR-WRONGSONG-CHECK: a viewer removes their own last request

Done when: `!wrongsong` removes the viewer's newest unplayed request, also from Spotify's queue when it was lined up there.

### S-SR-SESSION-CAP-WHEN-FILLING: a per-viewer cap per stream, optionally only when the queue fills

Done when: the cap applies per stream, and an option applies it only above a queue length.

### S-SR-POINTS-COST: a request costs loyalty points, with a subscriber discount

Done when: the cost and the discount are settings; a refused request refunds.

### S-SR-APPROVAL-QUEUE: an option makes every request wait for a moderator

Done when: with the option on, requests enter a pending list that moderators approve or refuse from the dashboard and chat.

### S-SR-TITLE-FILTER: a blocklist by title word or tag

Done when: a request whose title or tags match a blocked word is refused with the rule named.

### S-SR-VIEWER-BLOCK: a viewer can be blocked from requesting, from the player

Done when: the player's request row has a block action; a blocked viewer's requests are refused.

### S-SR-RATING-FILTER: a minimum view count or rating for YouTube requests

Done when: a setting refuses videos below the set view count, with the rule named in the reply.

### S-SR-REQUEST-RANGE: a request can name a start and end time inside the video

Done when: `!sr <link> 1:20-3:05` plays only that range; the range is capped by the length rule.

---

## OWNER REQUEST 2026-10-14: timers wait for an audience; one mod badge per platform; panels open at their final shape

Stoney, verbatim: "you need to wait with the timers a bit longer after the stream started, if there is nobody yet it is a waste of data and cycles. not priority"

Stoney, verbatim: "if this person is known on multiple plaforms and is mod on multiple then show the other platform icons too for a combined mod badge"

Stoney, verbatim: "could you make the pannel data loading more deterministic so the pannel does not layout shift when it opens, this is the same for all lazy loaded menus and pannels"

### S-TIMER-AUDIENCE: a timer starts only once chat has people in it (not priority)

Stoney, 2026-11-13, verbatim: "Why are chat message timers running while the stream is not live? That's a waste of cpu cycles and memory"

Landed 2026-11-13: timers run only on live channels, and the first line waits one interval after go-live (TimerService.NextFireAt, TimerServiceTests). Still open: no timer posts until chat has had lines from viewers other than the bot (ChannelContext.MessageCount and SessionChatters count the bot's own lines today); a test proves a fresh stream with an empty chat sends nothing. Also seen on 2026-10-14: a timer's Discord link preview rendered "A network error occured" twice in chat; the preview must fail quietly.

### S-MOD-PER-PLATFORM: the profile knows a person's role on each platform

Done when: the profile API returns roles per platform (filled by each platform connection), and the Moderator badge shows one brand-colored logo per platform where the person is a mod; a test proves no logo appears for a platform the bot cannot prove.

### S-PANEL-NO-SHIFT: every lazy panel and menu opens at its final shape

Done when: the 36 PanelCard loading states, 3 side panels, 2 sheets, 7 dialogs and 12 popovers/menus each show a placeholder with the same layout as their content, a panel that loads in parts reveals once, and hovering a chat name prefetches that viewer's profile; a test per family proves the box size does not change between loading and ready.

## OWNER REQUEST 2026-10-13 (evening) — row balance, dismissable errors, live updates, chat settings + active users panel

Stoney, verbatim:

> the card items need to have a visual balance because the padding on the right does not match with the visual space of the left with the icon, this must be properly handled for start icon, end icon, start button, end button, no icon and no button.
> i can't dismiss an error.
> the dashboard is not getting its live updates or does not reflect them and requires a navigation to make the change showing.
> i would like my chat settings and user active sidepannel to be made now.

- **S-VUE-LIVE-UPDATES** — server pushes update the open page without a navigation. Done when a test pushes an event and the panel changes without a route change.
- **S-USER-CHAT-PREFERENCES** — a per-user GET/PUT for chat display preferences, so the Display
  drawer saves to the account on every device (the mockup's promise). Until it lands the drawer keeps
  its choices on the device and says so. Then the five options with no data yet: animated emotes
  (a still-image URL per emote), read aloud, match language, voice and speed (per-user TTS choice).

Stoney, verbatim (later the same evening):

> i want to be able to drag songs up and down in the list and the server reordering the queue, i requested my end song but i also get bumped, so i need to be able to drag mine to the end haha, not prority but important

- **S-SR-DRAG-REORDER** — the dashboard song queue rows can be dragged up and down; the server moves the entry to that place in the fair queue and every surface (overlays, `!queue`, the Spotify hand-over) follows. Done when a drag in the dashboard changes the server order and a test asserts the new order.
Stoney, verbatim: "do i have the ability yet to play a song directly, skipping the queue in my code scripts yet? i want to add my song to the start and end of the stream. i asked you a while ago but i don't know if you actually made it"

- **S-SDK-MUSIC-PLAYNOW** — code scripts get `bot.music.playNow(uri)` over `IMusicService.PlayTrackOnceAsync` (the call behind the `play_track_once` pipeline action), with its grant, typings in the SDK surface, and a test that a script run plays the track without touching the song-request queue.

  Stoney, verbatim, correcting a misread: "not what i asked for, my song SHOULD be bumped... i just want to be able to move it". The bump is correct behavior; the only ask is moving a song.

## OWNER REQUEST 2026-10-13 — the broadcaster and mods are never blocked; `!permit` queues a held song request

Owner, verbatim: "another case for permission settings, i need to be able to reply a sr command that is held for lenght and be able to use !permit so it is queued with my permission, and mods should never be blocked using any commands just like they don't have cooldowns they should also be able to use any command that follows their permission role"

Seen live 2026-10-13 18:43: Stoney_Eagle (the broadcaster) sent `!sr arkona - na moey zemle` and the bot refused it: "Na Moey Zemle" is over 10 minutes. The length limit stopped the broadcaster.

### S-SR-PERMIT — mods and up skip command limits; a reply `!permit` queues a held request
- **Input:** the song-request builtin and its length/limit checks, the cooldown bypass for mods, the reply-parent handling (`QuoteBuiltin.AddFromBareReplyOrReadAsync` pattern), the permission ladder.
- **Done-when:** a test proves the broadcaster and a mod pass every song-request limit (length and the others) while a viewer is still refused; a reply `!permit` from a mod or the broadcaster to a refused `!sr` queues that song for its original requester; live, the broadcaster's own over-length `!sr` is queued.

## OWNER REQUEST 2026-10-14 — scripts and widgets subscribe to their events; test values come from a declared schema

Owner words, verbatim: "these really need their test value declaration schema defined and implemented, having all of them there is too much and not realistic. remember i said that widgets should subscribe to events they want??? this is why... you can use their description needs to do this. you can use my stream donation timer as idea, its in my own github profile folder" / "it is streamer.bot schema" / "yea, lets talk about it"

Reference: `C:/Projects/StoneyEagle/donation-stream-timer/script.js:252-265` sends a Streamer.bot `{ request: "Subscribe", events: { Kofi: [...], Twitch: [...] } }`. Status: in discussion — no code until settled.

Owner answers, verbatim: "1. i don't know for scripts, they usually get what they get when they are added to a pipeline, so this also needs extra thought. 2/ i want one uniform system that people can rely on so lets not change any event names and stick with our scheme. 3. reset, and maybe make something green, or change to test again is maybe better."

Settled: our event names stay as they are (one uniform scheme). Test values reset to the sample after each run; the done state shows green with "Test again". Owner: "and retry on error?" — a failed run shows its reason with "Retry". Open: how a script declares or derives its events.

## OWNER REQUEST 2026-10-14 — a modded channel that is not onboarded shows the mod view; no control that cannot save

Owner, verbatim: "if i switch to a channel that i mod but is not onboarded, the view should switch to mod only view and remove what is not possible and also don't throw any issues. there are a lot of items that are half finished and barely matching so please do better" / "and if i don't have permission to change something then don't let me change it in the ui when saving that change can't work" / "probably everything needs a readonly flag that turns the underlying items off from interactoion"

- **Decided by Arc:** the dashboard reads what the person may do from the server, never from a hard-coded role: `GET channels/{id}/roles/effective/me` returns `heldActionKeys` (the broadcaster's overrides folded in). One composable `useChannelAccess()` answers `can(key)`.
- **S-ACCESS-READONLY** — one read-only flag. A `ReadOnlyScope` (provide/inject) switches every shared control under it off: switch, input, textarea, select, checkbox, segmented control, multi choice, template field, code editor, setting row, and form dialog submit. A switched-off control says why on hover ("You can't change this in {channel}"). Done when a test puts each control under a read-only scope and proves it cannot change and saves nothing.
- **S-ACCESS-NAV** — every route names the action key it needs to read (`meta.reads`); the sidebar shows only pages the person can read, and a page opened by link without access shows one explanation, never a 403 error. A channel that is not onboarded shows the mod view: only pages whose features run without the bot set up (chat, people, stream, the Home moderation rows). Needs `isOnboarded` on the channel summary (additive). Done when a test with a moderator's keys and an un-onboarded channel shows only those pages and no failed call.
- **S-ACCESS-PAGES** — page by page (Home, Chat, Stream, Commands, Overlays, Scripts, People, Music, TTS, Settings: 10 pages), each write section sits in a `ReadOnlyScope` keyed to its write key, and each read panel the person cannot read is left out. Done per page when a test with a moderator's keys proves every write it lacks is switched off and no call is refused.

## OWNER REQUEST 2026-10-14 — every moderated channel is listened to from the moment a moderator onboards

Owner, verbatim (with a screenshot of the channel dropdown, where moderated channels that are not set up show initials only and no live state): "these need to filled and we need to start listening to events the moderator should be able to show like chat and mod actions and so on on every channel from the moment a mod onboards, other wise the tool would be useless"

- **S-MOD-CHANNEL-FILL** — the moderated channels list carries each channel's avatar and live state (Helix users and streams, batched), so no row in the channel dropdown shows bare initials or a missing live dot.
- **S-MOD-LISTEN** — when a moderator signs in or onboards, every channel they moderate is entered in moderator mode and its chat and moderation events are subscribed with the moderator's token (the scopes it holds); chat lines and moderation actions are stored as for any channel, so the dashboard chat and mod history are filled before the moderator first opens the channel.
  - **Decided by Arc (from the code map 2026-10-14):** today `enter` only creates the channel row and the Moderator membership (`ChannelsController.cs:231-311`, `ChannelService.EnsureModeratedTenantAsync`), `BotLifecycleService.SyncChannelsAsync` skips channels with `IsOnboarded = false`, and every non-chat topic needs the broadcaster's token. Proposal, not settled: (1) at moderator sign-in, and on each moderated-list refresh, every moderated channel is entered (no new row kind; the un-onboarded tenant plus membership is the moderator mode). (2) One listener per moderated channel: a moderator whose token holds the needed scopes; topics are created on that moderator's own WebSocket session with `user_id` / `moderator_user_id` = the moderator. When that token fails, the next moderator of the channel takes over; when the broadcaster onboards, the broadcaster's own subscriptions replace these and the moderator ones are deleted. (3) A separate, small topic list for moderated channels: `channel.chat.message`, `channel.chat.notification`, `channel.chat.message_delete`, `channel.chat.clear`, `channel.chat.clear_user_messages`, `channel.moderate` v2, `automod.message.hold` v2, `channel.suspicious_user.message`, `channel.shield_mode.begin`/`end`, `channel.follow` v2, `stream.online`/`offline`, `channel.raid` (to). Each one's scope and condition are re-checked against the live Twitch EventSub docs before code; a topic the moderator's token cannot hold is skipped with a reason, never faked. (4) The 5-minute sweep reconciles moderated channels too, with that list.
  - Done when a test signs in a moderator of N channels and proves N channels entered, their subscriptions requested, and a chat line and a ban on one of them stored and shown.

## OWNER REQUEST 2026-10-13 — one safety status header on the chat page

Owner, verbatim: "mod tools, follow and hate monitoring header should be made and contain a generic status with the number of messages or something so we can get rid of the current card header"

### S-CHAT-SAFETY-STATUS — the chat page shows how safe chat is right now
- **Decided by Arc:** one status per channel: a level and four meters, from the mockup (`3-live-split.html` lines 268-281). The meters are sliding 60-second windows held in memory per channel: messages a second (all chat lines / 60), follows a minute, new accounts a minute (first line of the stream from an account younger than 7 days, the `AccountRisk` young threshold), flagged lines a minute (non-dry-run `SpamDetection` rows plus AutoMod-held lines). Level: **Raid** while a `Campaign` cohort is open, a lockdown is engaged, shield mode is on, or follows spike (`ChannelBaseline`); **Watch** while a `Watching` cohort is open or any meter is over twice its baseline; **Over** for 5 minutes after Raid ends; else **Calm**. The status only reports, it never acts.
- **Contract:** `GET channels/{channelId}/chat/safety-status` returns the snapshot; the hub pushes `chat_safety_status` on a level change and at most once every 2 seconds while a meter moves.
- **Done-when:** a test drives chat, follows and a campaign through Calm → Watch → Raid → Over and asserts the snapshot and the pushed events; the chat feed card header gives way to the status strip on the dashboard.

## OWNER REQUEST 2026-10-14 — a chatter without a chat color gets the least-used one

Owner, verbatim: "someone without a fixed chat collor should get one asigned that is least used by the chatters in the last 2 weeks of streaming, once they set one they take president"

### S-CHAT-ASSIGNED-COLOR — assign the least-used color to a chatter who has none
- **Decided by Arc:** the palette is Twitch's 15 standard chat colors; "least used" counts distinct chatters per color in this channel's chat during its streams of the last 14 days; the assignment is stored per channel and chatter so it stays stable; a color the chatter sets on Twitch always wins.
- **Done-when:** a chat line from a chatter with no color carries the assigned color to the dashboard and overlays; a chatter who sets a color shows that color from their next line; tests prove the least-used pick, the stable reuse, and the precedence.

## OWNER REQUEST 2026-10-12 — suggest a shoutout for a chatter who streams seriously

Owner, verbatim: "i like the idea of having every user who chats be looked up to see if they are a streamer who takes it seriously and streams at least once a week for the last month, the more the higher the priority, what do you think, can we add a prompt somwhere about "hey, maybe you should give this person a shoutout, they streamed x in the last month doing x y and z"?"

Today the auto shoutout only knows chatters who are NomNomzBot channels themselves (`AutoShoutoutScheduler.cs:105-107`). Every other streamer in chat is invisible to it.

Proposal, not settled:
- **Data.** Twitch has no stream-history API. Past broadcasts (Get Videos, type archive) last 7 days for most accounts, 14 for Affiliates and 60 for Partners (third-party sources, not checked against Twitch's own help page), so a month is often not there. Proposal: look up past broadcasts once for a quick start, then poll Get Streams for every chatter we have seen (100 ids per call) and keep our own record of when they were live and in which category. After 30 days the record is complete for every chatter. The record holds public Twitch data and is shared by all channels on the install.
- **Rule.** Suggest a chatter who went live in at least 4 of the last 4 weeks. More streams in the last 30 days = higher in the list. Never suggest the broadcaster, the bot, someone who got a shoutout this stream by any route, or someone the streamer said never for.
- **Where.** A quiet card in the chat page beside that chatter's first message of the stream, plus a short list on Home for the broadcaster and mods. Text: who, how many streams in the last 30 days, the top categories and the usual stream length. Actions: Shoutout, Not now, Never for this person.
- **Open for the owner.** The threshold (once a week for 4 weeks); whether a suggestion may become an automatic shoutout; whether mods see it or only the broadcaster.

### S-SO-SUGGEST — shoutout suggestions for chatters who stream regularly (design first)
- **Input:** `AutoShoutoutScheduler.cs`, `ShoutoutSender.cs`, the 2026-10-09 shoutout rate-limit rules, Twitch Get Videos / Get Streams docs (re-verify live), the chat and Home layout mockups.
- **Done-when:** the chat and Home mockups show the suggestion with real chatter names; the owner settles the open points; then a tracked-streams table (both migration sets), the poller, the ranking service, the endpoint and the UI ship with tests that assert the ranking, the exclusions and the stored history.

## OWNER REQUEST 2026-10-12 — a few page layouts for the whole bot; the frame stays still and panels scroll

Owner, verbatim: "you did a great job reorganizing! but i like the screen to be more 100vh and pannels scroll instead of the whole page, this happens on many many pages and it's kind of annoying. there are pages with multiple tab-switches, one is up top, the other folded in the middle, it feels disorganized and unstructured. i like all pages to have a structured layout where the whole bot has only 4 or 5 to pick from. something that makes the ui more stable and less shifty. can you design a few layouts that work for all the 50+ pages? please make some image mockups or html+css mockups with data from my channel so i can see how it would be before you go in and change everything."

### S-LAYOUT-MOCKUPS — 4 or 5 page layouts as HTML mockups with real channel data (design, no app code)
- **Input:** `benchmarks/page-layouts.md`, `ui-placement-ledger-2026-10-11.md`, `ui-page-drawings-2026-10-11.md`, `spec/frontend-design-system.md`, every routed screen in `app/`, read-only rows of the stoney_eagle channel.
- **Done-when:** each layout is one HTML+CSS page in the design-system tokens, full height, where only its panels scroll and at most one tab row exists; every routed page is mapped to one layout; screenshots go to the owner; no app code changes until the owner picks.

Owner review of round 1 (7 layouts, admin, viewer, components), verbatim, 2026-10-12: "i also find it important that things like chat view is highly configurable with options to show and hide timestamps, badges, avatars, fonts, and all the a11y features we can think of like we have for the docs page on nomercy. this must be thought about. 
and my designer wants everything to be big but i hate it really. how this looks is a nice base dude, nice work. lets go over every page. 
home should be a reflection of now and contain the most important items for a broadcaster or mod, it is the very first thing they get to see when they open the dashboard, showing a schedule and recent streams have no meaning nor business to be on the home screen. 
the command editor is super nice, but there are way more string template helpers that need a place to be looked up from with an explaination, so i like to se more options for this.
chat is super nice, but as i said i need way more easily visible and configurable by the user seeing this page.
i love settings, api and devices probably belongs in here too, just like the supporters webhook setup and so on.
the idea of the workbench is nice but we MUST heavily invest effort into making this UX super duper ultra easy to use and configure, chains and things that get 2 or more sub actions must be shown in such a way that it is super obvious, i feel this is a bit lacking in ease of use still, the ui is ok.
tables are super nice! 
the onboarding is ok but i don't think we should have the actions to be a fixed top and bottom navbar items, this should be more dialog style-ish. 
I LOVE THE ADMIN SIDEBAR!! THIS IS PROMMISING AND MAKES ME THINK WE GET SOMEWHERE NOW, ME LOVE YOU! 
the viewer section is a bit weird to me, i don't know what you are planning on it yet, but we must be careful with what we show a regular viewer, we can show command usage scoring and such but we easily get into the territoty of showing too much that can be used to bully others, so be super careful with this.
the components are super nice! we must do a full inventory of all components that are still hand-rolled in every screen and make sure that the whole ui is made of building blocks like lego bricks.
you did a great job with these mocks Arc, good job! 
i like you to make the changes i like to see but keep the same html files and index so we don't create more bloat, lets itterate on what i like so we can apply it in one sweep on the real kotlin app, does that sound like a plan?"

### S-LAYOUT-MOCKUPS-R2 — round 2 of the same mockup files (design, no app code)
- **Input:** the owner review above, the same files in `.scratch/layout-mockups/` (no new files), the template helpers in the templating code, the a11y options of the NoMercy docs page.
- **Done-when:** Home shows only what matters now to a broadcaster or mod (no schedule, no recent streams); chat has a visible display-options panel (timestamps, badges, avatars, font, size, a11y); the command editor has a searchable helper reference with an explanation per helper; Settings holds API, devices and the supporter webhooks; the workbench shows a chain with 2 or more sub-actions as an obvious nested group; onboarding actions sit in a dialog-style card, not fixed top and bottom bars; the viewer pages show nothing that can be used to single out or bully another viewer; density stays compact; screenshots go to the owner.

### S-CHAT-DISPLAY-OPTIONS — the chat page has a display-options panel the user sees at once, kept per user
- **Input:** `benchmarks/chat-display.md` (every partial and missing row), `3-live-split.html` round 2, the NoMercy docs reading menu.
- **Done-when:** timestamps, badges, avatars, platform icons, name colours, font family (with a dyslexia-friendly one), font size, spacing, alternating rows, emote size, animated emotes, deleted messages, mention highlight, high contrast, narrow width and reduced motion are each a control on the chat page; the feed changes at once; the choice is stored per user and applied before first paint; a test proves each control changes the rendered line.

### S-COMPONENT-INVENTORY — every hand-rolled part in every screen, listed against the shared components
- **Input:** every screen under `app/`, the shared component catalogue, `9-components.html`.
- **Done-when:** a list, built by a script, of each screen and the hand-rolled parts in it, each mapped to the shared component that replaces it, or marked as a new shared component to build.

### S-PRESSABLE-AT-REST — every button, link, field and pressable row looks pressable before hover
Owner, verbatim, 2026-10-12: "first of all, not everything is reflecting that it is a button or a link, this must be obvious to me before we continue with all the pages."
- **Input:** `spec/frontend-design-system.md` §4.3 (Pressable at rest), the `input` token in the theme, `ButtonStyles`, the mockups in `.scratch/layout-mockups/` (all 10 pages pass `affordanceCheck()` with 0 failures).
- **Done-when:** the `input` token is raised to the spec values; `ButtonStyles.resolve` gives `Ghost` and `Link` an underline at full tone and `Outline` an `input` edge; every pressable primitive sets the hand cursor; list rows hover only when they select or open; a test fails on the old token and the old ghost style and passes after; the rendered Wasm app shows it on every routed page.

### S-MOD-CROSS-CHANNEL-HISTORY — what a person did in every channel I moderate, inside the viewer history (design first)
Owner, verbatim: "i think this should be properly folded into the users ability to see what someone has typed and such in the moderation section. this can't just be added, it must be thought through."
- **Input:** the viewer card and People pages, `channel.moderate` per moderator token for channels that do not run the bot, `benchmarks/moderation-tools.md`.
- **Done-when:** a design, settled with the owner, of how a moderator sees one person's messages and mod actions across every channel they moderate, in the moderation section; then the build slices.

---

## OWNER CORRECTION 2026-10-12 — the spam review queue was all wrong

Owner words and settled rules: `spec/spam-defense.md`, the three "Owner correction 2026-10-12" sections. The live detection log (411 rows) holds these false marks: `asp.net` read as a link, a `gist.github.com` link needing Known, a copy of the streamer's own message, `@name` replies read as promo (7), `ß` read as script mixing (3), emoji with U+FE0F read as cosmetic abuse (387), the chat-client repeat marker read as cosmetic abuse (11).

### S-SPAM-FALSE-CONTENT — content signals stop marking ordinary chat (Domain)
- **Input:** `CapabilityGate`, `LinkDetector`, `ContentSignals`, `MessageNormalizer` and their tests in `NomNomzBot.Domain.Tests/Moderation/SpamDefense`.
- **Done-when:** one link detector (the gate's own regex is gone); `asp.net`, `node.js` and the other tech names are no link; a link whose every host is mainstream or channel-allowed needs no PostLink; a leading `@name` reply is no promo handle; `ß` is no script mixing; every emoji part (U+FE0F after a symbol, skin tones, joiners, tag flags) and the trailing repeat marker are no cosmetic abuse; an emoji count adds weight only next to another signal; each case is a test with the real message text from the log, shown failing first.

### S-SPAM-STAFF-TRUST — the streamer's people are trusted and never flagged (Infrastructure)
- **Input:** `SpamDefenseService.EvaluateAsync` / `ResolveTierAsync`, `IOperatorModeratedChannelResolver`, `SpamDefenseServiceTests`.
- **Done-when:** a broadcaster or moderator message is not evaluated and writes no row; a message with the skeleton of a streamer or moderator message from the last 10 minutes writes no flag; a sender whose own channel the streamer moderates resolves to Trusted (cached lookup; a failed lookup falls back to the history ladder); a viewer with 761 messages on 14 days, 59 watch hours and no badge resolves to SemiTrusted or higher; each is a test shown failing first.

### S-CHAT-HISTORY-REPLAY — the imported old-bot chat fills the chat table
Owner words, verbatim: "that is impossible, my chat has a history of 14 months!" · "then stop" · "i have asked you before to merge the old bot's twitch events with the new one and replay the actions. what do you mean the chats don't exist?!"

Cause (read on the live DB and in the code, 2026-10-12): the legacy import put 40,113 `ChatMessageReceivedEvent` rows (2025-08-14 to 2026-08-20, `Source=import`) in `EventJournals`. `ChatMessages` holds 0 rows before 2026-07-05. The table is written only by `ChatMessagePersistenceHandler`, a live event handler that replay never calls, and it stamps the write time, not the event time. The trust ladder, the viewer pages and every chat count read `ChatMessages`, so 13 months of history are invisible.
- **Input:** `ChatMessagePersistenceHandler`, the projection set in `Infrastructure/Analytics`, the replay engine, `LegacyImport/`.
- **Done-when:** `ChatMessages` is a journal projection that replay folds, keyed on the Twitch message id (no duplicates with the live rows), with `CreatedAt` = the event time; a test replays imported chat events and asserts the rows and their dates; on the live box the replay fills the table and MoehDev's history starts in 2025.

### S-STREAMS-PROJECTION — the stream history table is refolded from the journal
Owner words, verbatim: "make sure you always remember this when we create a new storage table next time"

Cause (read in the code, 2026-10-12): `Streams` is written only by `ChannelOnlineHandler`, a live event handler. `scripts/check-history-tables.py` lists it in `EXEMPT` as debt.
- **Input:** `ChannelOnlineHandler`, the projection set in `Infrastructure/Analytics`, `ILiveWindowResolver`.
- **Done-when:** a projection upserts `Streams` from the online and offline events by stream id with the event times; the handler keeps writing at once; a test folds imported online and offline events and asserts the rows; the `Streams` entry is gone from `EXEMPT`.

### S-HISTORY-WRITES-VIA-SERVICES — the history-table check sees writes made through a service
Cause (read in the code, 2026-10-12): `check-history-tables.py` reads only the handler file. Handlers such as `EngagementChatActivityHandler`, `ChatColorRecorder` and `PronounHydrationHandler` write through injected services, so a history table written that way is not seen.
- **Input:** `scripts/check-history-tables.py`, every `IEventHandler` and the services it injects.
- **Done-when:** the check follows a handler's injected services one level and counts their writes; every table it then finds has a projection or an `EXEMPT` reason; a test covers a write made through a service, shown failing first.

---

## FINDING 2026-10-12 — a data erasure leaves the person's chat and records in place

Cause (read in the code, 2026-10-12): `ErasureService` finds chat messages and records with `UserId == user.Id.ToString()`. Both columns hold the platform id (`Users.TwitchUserId`), so the preview count, the erase and the data export find 0 rows. The erase steps also call `RemoveRange`, and `SoftDeleteInterceptor` turns that into a soft delete for a soft-deletable entity, so "hard delete" keeps the text in the database.

### S-ERASURE-HARD-DELETE — an erasure removes the person's chat and records for real
- **Input:** `Infrastructure/Identity/ErasureService.cs` (preview, erase, export), `SoftDeleteInterceptor`, the erasure tests.
- **Done-when:** chat and records are matched on the platform id in preview, erase and export; every step the code calls a hard delete removes the rows from the table (a soft-deletable entity included); a test per step asserts the row count in the table after the erase, shown failing first.

---

## OWNER REQUEST 2026-10-11 — log in by role, on every platform, with only the scopes that role needs

Owner, verbatim: "We need a login as user, login as moderator and login as broadcaster for all platforms and require only the permissions needed at login time to execute on behalf of their role within the bot"

Arc's reading (not settled):
- Three sign-in choices on every platform (Twitch, Kick, YouTube, X Live): viewer, moderator, broadcaster.
- Each choice asks the platform only for the scopes that role uses in the bot. A viewer grants identity only; a moderator grants the moderation scopes the bot uses on the moderator's behalf; a broadcaster grants the channel scopes.
- A role change later (viewer made moderator) asks for the extra scopes in place, by the redirect flow, without a logout (rule never-logout-for-scope-or-schema-changes).

Owner, verbatim (2026-10-16): "how do i login as a regular viewer or just a mod without the motherload of permissions?"

Owner, verbatim (2026-10-16): "a viewer needs to be able to interact with chat at minimum and i am pretty sure that a viewer also needs to be presented with what features they want in the bot that do require other twitch scopes? they don't all need to be enabled from the start but chatting is the minimum, and everything that is not permitted needs to still show and expose the requires extra twitch permissions and then flows them through and then redirect back. this must be frictionless"

Arc's reading (Twitch sign-in scopes, `Infrastructure/Identity/TwitchLoginScopes.cs`, shipped for Twitch):

| Role | Scopes at sign-in | Channel row |
|------|-------------------|-------------|
| Viewer | `openid`, `user:read:chat`, `user:write:chat`, `user:read:emotes` (the chat composer: send + emote picker) | none |
| Moderator | `user:read:moderated_channels`, `user:write:chat`, `user:read:emotes`, `moderator:manage:banned_users`, `moderator:read:unban_requests`, `moderator:manage:unban_requests`, `moderator:read:blocked_terms`, `moderator:manage:blocked_terms`, `moderator:manage:chat_messages`, `moderator:read:shield_mode`, `moderator:manage:shield_mode`, `moderator:manage:warnings`, `moderator:manage:suspicious_users` (every call signed with the operator's own token) | none |
| Broadcaster | `user:read:chat`, `user:write:chat`, `user:read:moderated_channels`; a returning broadcaster widens to held + recorded-missing scopes | own channel |

Settled reading of the upgrade flow (2026-10-16): every feature that needs a scope the user lacks stays visible, says it needs an extra Twitch permission, and one click runs the incremental-consent redirect for exactly those scopes and returns the user to the same page and state. Never a logout.

Open, other platforms: the Kick, Google/YouTube and Twitter PKCE providers in `Infrastructure/Identity/Login/` have no role split. Twitch is 1 of 4 done.

### S-ROLE-LOGIN-TOKEN — keep the viewer's and moderator's own Twitch token
- **Input:** `AuthService.HandleTwitchViewerCallbackAsync` (drops the token), `TwitchTokenResolver.GetUserTokenAsync` (finds the operator connection by `ProviderAccountId`), `IntegrationConnection` (needs a `BroadcasterId`).
- **Done-when:** a viewer or moderator sign-in stores its token without creating a channel; a viewer sends a chat line and a moderator bans in a channel they moderate on their own token; a test per role asserts the stored connection and its scopes.

### S-ROLE-SCOPE-UPGRADE — a feature that lacks a scope shows it and asks for it in place
- **Input:** the existing additive re-grant `POST /twitch/diagnostics/regrant` (`dashboard/src/api/chatIdentity.ts` `useStartScopeRegrant`, per channel only), the coverage ledger below.
- **Done-when:** a per-user re-grant asks Twitch for exactly the missing scopes and returns to the same route and state; every feature in the ledger shows its lock and the one-click upgrade; a test per ledger row.
- **Coverage ledger (feature → scope), to fill from the code:** chat send → `user:write:chat`; emote picker → `user:read:emotes`; channel switcher → `user:read:moderated_channels`; ban/timeout → `moderator:manage:banned_users`; message delete → `moderator:manage:chat_messages`; blocked terms → `moderator:read/manage:blocked_terms`; shield mode → `moderator:read/manage:shield_mode`; warnings → `moderator:manage:warnings`; suspicious users → `moderator:manage:suspicious_users`; unban requests → `moderator:read/manage:unban_requests`; name color → `user:manage:chat_color` (not checked); rest not checked.

---

## OWNER REQUEST 2026-10-11 — a tagged user shows in that user's own colour

Owner, verbatim: "usernames that are tagged should bare the color of the user, not my channel color"

Cause (read in the code): the mention colour comes only from a 2-hour cache of the tagged user's own recent chat lines. A tagged user who has not chatted in that window gets no colour, and the chat overlay falls back to the channel accent.

### S-MENTION-USER-COLOR — a mention takes the tagged user's Twitch colour
- **Input:** `MentionColorAdapter`, `ChatColorMemory`, `chat_box.vue`, the dashboard chat view.
- **Done-when:** on a cache miss the bot asks Twitch Get User Chat Color for every missed id of the message in one call and caches the answer; a failed call leaves the line rendered; live, a mention of a user who has not chatted shows that user's colour on the overlay and the dashboard.

---

## OWNER REQUEST 2026-10-11 — commands that act on the message you reply to

Owner, verbatim: "i like the ability of having special commands for reply messages, like adding a quote credited to the user when i reply with !quote, this is vip and up. and other things need to be able to easily get a reply command to make it easier"

Done already: `QuoteBuiltin.AddFromBareReplyOrReadAsync` stores the parent line credited to its author. A command sent as a reply now reaches it (Twitch puts "@parent " in front of the text; the handler strips that one mention). `quotes:read` and `quotes:write` are VIP and up.

Arc's reading (not settled):
- Every command and pipeline can read the reply parent (message, user, id), and a command target defaults to the reply parent.

## OWNER REQUEST 2026-10-13 — fair queueing definitions

Owner, verbatim: "the fair queueing system needs some definitions, when someone requests their first song of the stream they should be fairly bumped to the top without pushing away other first songs that have been bumped already. when bumping a song it should be directly reflected in spotify's queue by removing the queue and pushing the bumped song. bumping a song sshould be possible by a reward created by the user as a pipeline/single action, it should be a setting for the music system to enable or disable the auto bump for first requests while upholding any rules set on who is allowed to play what so the channel stays safe. removing a song should also directly reflect and be removed, starting it and then removing it defeats the purpose of the faur queueing system, its the same as for chat messages or tts speeches, something removed should ALWAYS take president over permissive actions. so the reply to the !sr command should also allow for !bump. everything should always be available across all features like code scripts, overlays, chat and everywhere a user may want to trigger this."

Owner, verbatim: "and i mean reply with !bump, lets set the terminology in the rules, "a reply command""

Owner, verbatim: "lets also make the next song be put in the queue when the current song is at 10 seconds to the end so we can bump to the very last moment and respond to removals quicker"

Owner, verbatim: "still handle the skip as a fallback removal"

Term set: **reply command** (PRODUCT-ALIGNMENT glossary). Hand-over window: **10 seconds** before the current song ends. A removal of a song already handed to Spotify is still skipped (fallback removal).

### S-SR-FIRST-BUMP — a first request of the stream goes up fairly
- **Input:** `FairQueue<T>`, `MusicService`, the music settings.
- **Done-when:** with the setting on, a viewer's first request of the stream lands after the other first requests already bumped and before every later request; the setting off keeps plain fair order; every request rule (who may play what) still holds.

### S-SR-SPOTIFY-MIRROR — a bump or a removal shows in Spotify at once
- **Input:** `MusicService`, the Spotify player client.
- **Done-when:** live, after a bump Spotify's queue holds the bumped song next; a removed song never starts; removal wins over any permissive action (same rule as chat and TTS).

### S-SR-BUMP-EVERYWHERE — bump is one action every surface can call
- **Input:** `MusicActions.cs`, the reward and pipeline action catalogue, the script SDK, the overlay API.
- **Done-when:** a reward can bump (single action or pipeline); `!bump` works as a reply command to the bot's `!sr` answer; scripts and overlays reach the same bump.

### S-REPLY-COMMANDS — commands act on the message you reply to
- **Input:** `ChatMessageReceivedEvent` reply fields, the command context and pipeline variables.
- **Done-when:** live, a VIP replies `!quote` to a chat line and the quote list shows that line credited to its author; a custom command reads the reply parent's user and message as variables.

---

## OWNER REQUEST 2026-10-11 — UI restructure from the ground up, one-shot plan, and the KMP verdict

Owner, verbatim: "cool, now that this research is done. i like you to do the same full deep research on restucturing and reorganizing the user interface from the ground up. all the features in the bot need to have a proper place and it must be prepared for so it can be executed in one shot without errors or contstant shuffling. i want all features to have a documented place in proper hirarchy, importance and organization by who uses it and so its ensured that everything is right in front of you when you need it the most or when you want to create some shenanigans on stream with all of its features. every viewer, mod and streamer differences all layed out. and then finally i want a verdict if kotlin multi platform still the right language and framework is for the goal of serving hundred thousands of users at once. do not leave a stone unturned and store everything you find along the way and give me a full report and plan at the end"

Benchmark (rule research-is-a-benchmark): `benchmarks/dashboard-ia.md`. Research paper and the one plan:
`ui-restructure-research-2026-10-11.md`. Every page, tab, server operation, event and viewer feature with its
new place: `ui-placement-ledger-2026-10-11.md`.

Order: S-IA-SPEC first (Stoney's yes 2026-10-11: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute"), then S-IA-ROUTES with S-IA-GUARD, then S-IA-NAV, then the lanes
in parallel (at most 2 building), then the finishing slices. The KMP and scale slices run at any time.

- **S-GATE-DRY** No clone check exists today: slice-check.ps1 gates ReSharper CodeRedundancy and LanguageUsage
  only (lines 277-282), and the app has no lint. Add a clone check on the slice's touched C# and Kotlin files
  against the whole tree, wired into slice-check.ps1 and the app gate. The tool is picked by a benchmark first
  (jscpd, ReSharper, detekt). Done-when: a test slice that copies an existing 15-line block fails the gate and
  names both places, and a clean slice passes.
- **S-GATE-YAGNI** slice-check.ps1 deliberately skips unused symbols mid-slice (lines 279-281). At commit the
  slice is complete, so a NEW symbol with no caller is speculative code. Add a commit-time check: a type, member
  or parameter added by the slice with no caller and no test fails, naming file and line. Done-when: a test slice
  with an unused new method fails, and the same slice with its caller passes.
- **S-IA-NAV** The sidebar shows the new groups (Home, Live, Build, People, Loyalty, Music & Voice,
  Connect, Setup). New names: Lead Moderator, Channel Points, Overlays, Random responses, Individual
  permissions. Admin and My data move into the profile menu. Done-when: a UI test per role shows the
  groups and rows that role may see, and no screen says Super Mod.
- **S-IA-PEOPLE** The People screen with 6 tabs (Overview, Queue, Viewers, History, Rules, Roles). It is
  the placement of S-USER-HUB; Roles moves in from Setup. Done-when: each sidebar People row opens its
  tab, and every tab loads live data.
- **S-IA-LIBRARY** Library with tabs Sounds, Files, Random responses and Quotes. Sound Clips and Assets merge into it.
  Upload works inline in every file picker. Done-when: one upload from a picker shows in Library, and
  each Library tab loads live data.
- **S-IA-TRIGGERS** Triggers & Timers with tabs Chat triggers, Voice triggers and Timers. Event Responses
  absorbs Alerts. Done-when: the alert settings show in Event Responses, and each tab saves and reloads.
- **S-IA-SCRIPTS** Scripts opens straight into the editor with the file list beside it. Done-when: one
  click from the sidebar shows an editable script.
- **S-IA-GALLERY** "Start from a template" in every create flow, and Overlays with tabs Gallery and My
  overlays. Done-when: each create flow offers the templates of its kind, and installing one creates the item.
- **S-IA-DECK** The Deck: a table in both migration sets, the API, the Deck page, the phone grid, the
  desktop pop-out window, the top 8 on Home Live, and the Stream Deck plugin reading the same Deck.
  Done-when: a button made on the Deck page fires from the phone grid, the pop-out and Home, and the
  action shows in the channel.
- **S-IA-STREAM** Live, Stream with tabs Info & presets, Interactions and Schedule, per platform. Home Prep embeds
  the same Stream Info editor component. Done-when: a title change on Home Prep and on the Stream page
  both reach every connected platform, from one component.
  Open: `PUT api/v1/channels/{id}/stream` reaches one platform only (`PlatformApiRouter.UpdateStreamInfoAsync`
  resolves a single `IPlatformApi`). Fan it out to every connected platform, with a result per platform.
- **S-IA-MEDIA** TTS with 4 tabs; Media Share with tabs Queue and Settings; OBS and VTube Studio with
  tabs and an inline connect step when not connected. Done-when: each TTS tab saves and reloads, and OBS
  shows the connect step when the link is down.
- **S-IA-SETUP** Integrations is the one home for credentials, including the Twitch app credentials.
  Ko-fi moves to Supporters. Automation is renamed API & devices. Settings gets 6 tabs. The web sign-in
  hides the Backend URL field (desktop only, UF F7). Done-when: no credential field shows outside
  Integrations, and the web sign-in shows no Backend URL.
- **S-IA-GAPS** Give every server operation that has no app call a screen, at the place the placement
  ledger names (largest: Automation data plane 0 of 18, Auth 8 of 27, Admin 74 of 93, Discord 17 of 26,
  Egress allowlist 0 of 5, Channels 12 of 18). Done-when: a census script shows 0 operations without a
  place, or each one has a not-doing reason in the ledger.
- **S-IA-PINS** Default pins per role, stored on the account. Done-when: a pin set on one device shows on
  another device after sign-in.
- **S-IA-PALETTE** Ctrl+K searches pages, tabs, Deck buttons, commands, viewers and channels. Done-when:
  each of the 6 kinds opens or runs from the palette in a UI test.
- **S-IA-ROLE-HOMES** Home for each role: the streamer Prep and Live layouts, the moderator home and the
  viewer home. Public viewer pages stay plain HTML. Done-when: a UI test per role shows that role's home,
  and Home switches to Live when the stream goes live.
- **S-IA-USABILITY** Proposal, not settled: after S-IA-NAV and S-IA-ROLE-HOMES, Stoney, one moderator and one
  viewer each do 8 first-click tasks on the built app (find a command, start a raid, open the queue and more).
  A task a person fails becomes a fix slice. Done-when: every task passes for every role, with notes on disk.
- **S-IA-COMPACT** Phone bottom bar with a More sheet; icon rail on medium screens. Done-when: every page
  is reachable at phone and tablet width in a UI test.
- **S-IA-PLATFORM** Platform chips on every page with platform data; an action a platform cannot do shows
  disabled with the reason. Done-when: a Kick-only channel shows no Twitch-only action as enabled.
- **S-IA-LIVE-EVERYWHERE** Every page refreshes live on a config or data change. Done-when: a script shows
  70 of 70 controllers subscribe (22 of 70 today).
- **S-IA-STARTER** A new channel gets starter commands, event responses and a starter Deck. Done-when: a
  fresh channel shows them on first sign-in, and each one works.
- **S-KMP-FONTS** Fonts sent compressed; a language font loads only when that language shows;
  `composeApp.js` cacheable. Done-when: the first visit to the live site measures 11 MB or less (46 MB on
  2026-10-11).
- **S-KMP-CMP112** Upgrade Compose Multiplatform 1.9.0 to 1.12.1 and Kotlin 2.2.21 to 2.3.20. Retest the
  wasm workarounds (font fallback, shadow root overlays, WebSockets). Done-when: the app builds and all
  app tests pass, and the a11y root box is no longer 0 by 0 in a live check.
- **S-KMP-FALLBACK** A browser without WasmGC gets a clear "browser not supported" page, or the JS
  compatibility build. Done-when: an old browser profile shows the page, not a blank screen; Safari tested
  on a Mac.
- **S-KMP-A11Y** Every field has an accessible name, screens have heading roles, and no whole-screen live
  region. Done-when: a live a11y tree check shows names on every field, and zoom to 200 percent is tested
  by hand.
- **S-SCALE-BACKPLANE** SignalR with a Redis backplane and MessagePack, so many server nodes share one
  realtime hub; EventSub conduits on by default for multi-node. Done-when: two API nodes behind the proxy
  deliver one event to a client on either node, in a test.

---

## OWNER REQUEST 2026-10-11 — fun spending breakdowns for every viewer, everywhere

Owner, verbatim: "i want breakdowns like these for everyone everywhere, that is soo funny to know!"
Context: it followed a breakdown of one viewer's channel-point spend (total kept, refunded, open, and per
reward) from the `Redemptions` table. Order, owner verbatim: "full dashboard resturcture first".

Arc's reading (not settled): every viewer gets the same breakdown on their profile, on every channel they
use, and on every platform with a points system. The current viewer profile (`ViewerProfileSummary`) has
no spend section.

- **S-VIEWER-SPEND** Proposal, not settled: a spend section on the viewer profile at the place the placement
  ledger gives the viewer profile. It shows points kept, refunded and open, and the top rewards by points,
  per channel. The counts start at the first redemption the bot recorded, and the screen says so. Done-when:
  a test seeds redemptions in each status for one viewer on two channels and the API returns those sums per
  channel and per reward; the profile shows the same numbers live.

---

## OWNER REQUEST 2026-10-10 — mass ban and the moderation tools, worked out properly in the dashboard

Owner, verbatim: "where is the place where i can enter a username and kick them off all channels?" /
"dude... i want to ban someone off all channels i manage for  easily, i had tasked you with this feature" /
"make sure i get to opt in channels with persistent toggle status" / "don't rush to a hortfix, the whole
thing needs to be worked out properly including the moderation tools in the dashboard" /
"basically we need to start listening for the !allow massban when it's needed and then leave when the stream
goes offline and then only join when a massban is needed live on stream" / "i think we need to combine community
and moderation into a tabbed interface with a main info page about user standing and actions needed, like the
streamer home dashboard but everything for managing users and their roles, permissions, and EVERYTHING user
account"

Benchmark (rule research-is-a-benchmark): `benchmarks/moderation-tools.md`. Research paper and the one plan
for moderation and safety: `moderation-safety-research-2026-10-10.md`.

Found live 2026-10-10 (the turk_bert / not_turk_bert ban, run by hand through the API because no screen
exists): 32 of 34 channels banned; geennoob and kipp_it_100 stayed `held_until_offline`. Both do not use
the bot, so `!allow massban` typed there is never heard (`MassBanChannelPlanner.cs:254`), and the hold
also fired where the owner had already banned both accounts. The dashboard has no client for 15 channel
moderation endpoints (counted from `server/openapi/v1.json` against `core/network/*.kt`): mass ban (6:
preview, request, batches, opt-ins list/put/delete), the streamer's own mass-ban opt-in (2), the ban
list and unban (2), protection status (1), spam lockdown (3), chat-filter test (1).

Order: spec first (rule settle-specs-before-implementing), then one vertical slice each.

- **S-MOD-TOOLS-SPEC** Benchmark 3+ products for cross-channel bans and mod dashboards (rule
  research-is-a-benchmark), then settle one spec for the moderator-of-many surface: where it lives in the
  IA, the flows (type a username or pick from chat, reason, preview the blast radius, confirm, watch the
  result), holds, release and reversal. Settles the open questions below with the owner. Done-when: the
  spec is committed and every gap below maps to a slice.
- **S-MASSBAN-SCREEN** Username (resolved through community lookup), reason, the channel preview with
  each channel's status, one primary destructive "Ban everywhere" with the blast radius shown before
  confirming, then the per-channel result. Done-when: E2E bans a test account on the dev box and the
  screen shows the server's batch counts.
- **S-MASSBAN-OPTIN-TOGGLES** Owner, 2026-10-10, verbatim, on the shared-doc line "We will not turn on a cross-channel feature for
  you": "this means that i do not get the one click ban from all channels i mod for option that i desire as
  a mod of 32 channels. can we at least allow this feature with channel toggles for what channels get this?
  or at minimum mark them. i feel that the don't ban legit users rule prevents the power we sometimes need.
  and i need confirmation on what we do with hate raids, follow bot infuxes and cheap viewer spam."
  Settled (with the owner answer 2 below): one click bans in every channel the moderator switched on. One
  switch per moderated channel, off at the start, set by the moderator's own judgement, saved on the click
  and kept across sessions. The broadcaster's refusal wins over any moderator switch. Every channel on the
  screen shows its mark: on, off (gets a ban request if it runs NomNomzBot), refused by the streamer, live
  (waits for `!allow massban`), or no moderator rights. One ban can still leave out a single channel.
  Done-when: switch, reload, the state is read back from the server; a switched-off channel is never
  banned; a refusal wins over a switch that is on; each mark shows on the screen from the server state.
- **S-MASSBAN-HOLD-RELEASE** A held channel the bot cannot hear has no way out but the stream ending.
  Owner design: the bot joins a live held channel only to listen for `!allow massban`, and leaves when
  the stream goes offline.
  Done-when: the spec's release path works for a bot-less live channel, and the screen shows each held
  channel and why it waits.
- **S-MASSBAN-SKIP-BANNED** Do not hold or notify a channel where every target is already banned (check
  the channel's ban list first). Done-when: test with an already-banned target posts no notice and
  reports the channel done.
- **S-MASSBAN-HISTORY** Batches list with per-account outcome and Twitch's reason, plus reversal (un-ban
  the batch). Done-when: the screen lists the 2026-10-10 batches and their counts match the API.
- **S-MOD-BANLIST** The channel ban list with search and unban. Done-when: unban from the list lifts the
  ban on Twitch and the row leaves the list.
- **S-MOD-PROTECTION-STATUS** Show `protection-status` (joins S-SAFETY-MONITOR). Done-when: a channel
  with the bot not modded shows that state.
- **S-MOD-LOCKDOWN** Start and end a spam lockdown from the dashboard, with its timer. Done-when: start,
  the chat settings change on Twitch, end restores them.
- **S-USER-HUB** One tabbed "users" area that merges Community and Moderation. Its home tab is an info
  page on user standing and actions needed (like the streamer home dashboard). Other tabs: people, roles,
  permissions, bans, mass ban, notes, history, protection. The user card shows account age, channel
  history and shared mod notes. No document settles the tab list yet. The spec also covers the benchmark mod-feed signals (suspicious,
  raider, first-time, returning), watch phrases with colour and sound, per-channel mod tool profiles, and
  configurable mod buttons and keys. Done-when: the spec names every tab and its endpoints.
- **S-MOD-NUKE-SCREEN** Nuke from the dashboard: phrase or regex, action, scrollback, radiation, the
  report, and rollback. Done-when: E2E nukes a test phrase on the dev box and rollback lifts it.
- **S-MOD-FILTER-TEST** Test a chat filter against a sample message before saving. Done-when: the test
  result matches what the filter does in chat.

Owner answers 2026-10-10, verbatim: "1: leadmods and up." / "2: opt outs should be an option for the
broadcaster to make, and mods can use their own judgement on what channels the mass ban should cover, so the
toggles should persist across sessions and changes should persist at toggle time." / "3: community and
moderation are both very large pages that can be nicely folded into "een overzichtelijke" view that is easy to
follow and all important information and actions are at the top of each page. we must be able to see every bit
of information about the user in a proper user profile card with avatar name and everything going on with that
user relative to the channel, if they are marked as suspicious and all. EVERYTHING must update live and fast,
that includes all other pages on the dashboard, no delayed states"

Settled:
- Release of a hold in a channel the bot joined only to listen: lead moderator and up may type `!allow massban`.
- Coverage: the moderator picks the channels by judgement with one toggle per channel. Each toggle saves on
  the click and persists across sessions. The broadcaster can opt the channel out; an opt-out wins over any
  moderator toggle.
- IA: Community and Moderation fold into one clear users area (S-USER-HUB). Every tab puts its key facts and
  actions at the top. The user profile card shows avatar, name, and everything about that user in this
  channel, including the suspicious flag.
Owner, 2026-10-10, verbatim: "here is some feedback from one of the streamers caught tonight by that user, and
we agree that this is a dangerous tool that can be abused for self-gain. WE MUST ENSURE THAT USERS NEVER GET
BANNED FOR THE WRONG REASON"

Chat with thecodedrift (streamer hit by turk_bert), 2026-10-10, quoted from the owner's screenshot:
thecodedrift: "So unlike shared ban lists, it just propagates the ban?" / "Yep, and one bad node can ruin the
trust layer" / "I'd use twitch shared ban lists as a first layer, adding a user puts them on monitor, and then
have your bot whisper mods and say "new bans are awaiting your decision", drive the accept through a 3rd party
dashboard. this way everything is explicitly approved which nips the abuse vectors straight away" / "it's the
auto-ban that causes issues. But flag+notify is usually just as effective".
Stoney_Eagle: "mods with this power should be aware of the consequenses of abusing it" / "a dispute on
someone's stream should never result in using that tool" / "so basically we need to join our heads together and
decide which mods can be objective with this power" / "a system that sends a message in chat that says: this
user is marked. could work" / "but i do want to have hate raids and follow bots and best viewer spam to be
autoban" / "i have a trust scoring system that looks at your ban status on all channels part of the system and
based on that it either lets things slide or acts" / "an established viewer mentioning "i am tired of those best
viewers spam" should not trigger the ban because they say best viewers"

- **S-MASSBAN-ABUSE-GUARDS** Spec first. Hard goal: no user is ever banned for the wrong reason. Draft for the
  owner to settle: (a) a cross-channel ban from a moderator flags the account in the other channels and asks
  each channel's mods to accept (whisper or dashboard inbox, plus Twitch shared-ban monitor where available);
  only the moderator's own channels and channels whose broadcaster chose auto-accept ban at once; (b) every
  request carries evidence (the message, the channel, the time) that the accepting mod sees; (c) the
  mass-ban power is a named grant per person, never a whole role, with a consequence notice on grant;
  (d) a ban that a target disputes and that is reversed counts against the requester, and repeated reversals
  revoke the grant; (e) every batch is reversible in one action. Auto-ban stays only for hate raids, follow
  bots and "best viewers" spam. (The done-when is in the correction below.)
  Owner, 2026-10-10, verbatim: "that is because i VETO'd the decition as system owner and i vouch to not abuse
  my powers, and stand by my community. mass bans are for accounts that only spread hate and insults or cause
  harm to the community". Arc's reading (withdrawn below): (f) the system owner may skip the accept step for one batch with an explicit
  override; the override is recorded on the batch, named, and visible to every affected channel; (g) a mass
  ban is only for accounts that spread hate and insults or cause harm to the community; the request form
  makes the requester pick that ground and attach the evidence, and offers no other ground.
  thecodedrift, 2026-10-10, quoted from the owner's screenshot: "Even a ban propagating out as /restrict does a
  lot" / "a troll that gets no airtime is really effective". Arc's reading (withdrawn below): (h) while a channel has not yet accepted, the
  account is set to restricted there at once (Twitch suspicious-user status: messages hidden from viewers,
  shown to mods), so the troll gets no airtime and nobody is banned without a decision. Accept turns it into a
  ban; reject lifts the restriction. Verify the live Helix endpoint for setting suspicious status before the
  spec settles (not checked).
  Chat, 2026-10-10, quoted from the owner's screenshot: thecodedrift: "Yeah, to avoid filling ban lists
  unnecessarily" / Stoney_Eagle: "right, i think we SHOULD fill the list. just so twitch starts paying attention
  about the fact that we joined forces to do THEIR job". Owner, verbatim: "streamers can "entrust" a mod with
  this power." Arc's reading (partly withdrawn below): (i) restriction is the waiting state only; an accepted request always ends as a real Twitch
  ban, so the ban lists fill; (j) the mass-ban power is granted per channel by that channel's streamer, who
  "entrusts" a named mod; a mod's request reaches only channels whose streamer entrusted that mod, and the
  streamer can withdraw the trust at any time. Auto-accept is dropped: restrict-first silences at once, so
  every ban outside the requester's own channel waits for a mod decision there (owner override excepted).
  Chat, 2026-10-10 19:04-19:07, quoted from the owner's screenshot. Stoney_Eagle: "the powers in my hand are
  to make it auto cleanup permanently banned accounts" / thecodedrift: "I think you're on the right track. I'm
  just saying if you centralize ban authority, you'll both be targeted and hated because you cannot trust
  every leaf in the node" / "Bluesky went through this with ban lists, where a few centralized "lists"
  suddenly became personal vendetta tools" / Stoney_Eagle: "i am considering taking the community aspect that
  i already have gained with all the friendly streamers a bit further. instead of just being happy to hangout
  with eachother and doing the whole shoutout, make it a stronger community hub" / thecodedrift: "Totally. I
  just think the secret sauce is letting the streamer see what the ban was for and then going "yep, I want to
  ban for that too"" / "That's something twitch isn't doing, and should, and would be incredibly valuable" /
  "My shared ban lists can auto-restrict, and twitch's ban evasion tool is okay. What's missing is me knowing
  why someone was banned from stoney's channel, seeing the last N messages, and with one click going "yeah,
  fuck that guy"" / Stoney_Eagle: "that is my primary goal, close the gaps twitch leaves open. i am tired of
  playing whack-a-mole on 32 channels and if i want to ban someone across all of them then i need to go to
  every one of them and manually do so." / thecodedrift: "NoMercy Bot - The Effortless Enforcer".
  Arc's reading: (k) the decision card in each channel is the core of the feature: who asked, the reason, the origin
  channel, the account's last N messages there, and one primary "Ban here too" action (reject as the
  secondary); (l) no central list: each ban is a request from one named mod to channels that trust that
  mod, decided per channel, so no single list can become a vendetta tool.
  Owner, 2026-10-10, verbatim, on the shared-doc line "We will not turn on a cross-channel feature for
  you": "this means that i do not get the one click ban from all channels i mod for option that i desire as
  a mod of 32 channels. can we at least allow this feature with channel toggles for what channels get this?
  or at minimum mark them. i feel that the don't ban legit users rule prevents the power we sometimes need.
  and i need confirmation on what we do with hate raids, follow bot infuxes and cheap viewer spam."
  Correction, 2026-10-10: the readings above narrowed the owner's ask. Owner answer 2 already settled the
  reach (the moderator's per-channel switch, the broadcaster's refusal wins). Withdrawn: (a) the accept step
  for switched-on channels, (d) the automatic loss of the power, (f) the owner override (no step left to skip),
  (h) restrict-first as the gate, and in (j) the dropped auto-accept and the entrust-gated reach.
  Settled: one click bans in every switched-on channel; the refusal wins; own, attacked and offline channels
  ban at once and a live channel waits for `!allow massban` (memory of 2026-10-05); a switched-off channel
  that runs NomNomzBot gets the decision card (k); (g) the hate, insults or harm ground; (i) every ban is a
  real Twitch ban; (e) one-action undo; (b) the evidence on every batch.
  Owner, 2026-10-10, verbatim: "to answer in simple terms, dukasoft and i are moderators on many channels
  and we are entrusted with the power of being mod on all those channels, we should have the proper
  standing in the community to act faithfully and only mass ban when the user is objectively a
  net-negative for the community as a whole. twitch has shared ban lists and all that that streamers
  actually use for this reason. "i trust you to only ban people that i also don't want in my channel""
  Arc's reading: the moderator role in a channel is the streamer's trust for that channel, so a
  moderator needs no second grant; the ground is an account that is objectively a net-negative for the
  community as a whole. Neither earlier proposal was chosen: no lead-only floor, no restriction while a
  card waits. `!allow massban` stays lead mod and up (owner answer 1).
  Done-when: the spec is settled, and tests show a switched-on offline channel bans at once, a switched-off
  channel bans nobody and gets a card, and a refusal wins over a switch.
- **S-SPAM-CONTEXT-TRUST** Auto-ban must weigh the trust score and context: an established viewer quoting a
  spam phrase ("i am tired of those best viewers spam") is never banned. Done-when: a test with that exact
  message from an established viewer takes no action, and the same phrase from a fresh account in a spam
  campaign still bans.
- **S-SPAM-AUTOBAN** Owner, verbatim: "but i do want to have hate raids and follow bots and best viewer spam to
  be autoban". Today nothing bans on its own: a high-confidence spam line is deleted, then the channel's
  violation ladder acts, or else a timeout of the channel's heat length, 600 s when none is set
  (`SpamEnforcementExecutor.cs:118-139`, `:51`, `:292-301`). Fix: a high-confidence hate-raid line and a
  line in a confirmed spam campaign end in a Twitch ban for an account below established standing; the
  immune and shielded tiers keep their shields, and dry run acts on nobody. Done-when: a fresh account's
  hate-raid line and campaign line each end in a Twitch ban, and the same lines from an established viewer
  ban nobody (S-SPAM-CONTEXT-TRUST).
- **S-FOLLOWBOT-AUTOBAN** Same owner quote. Today a follow spike ends in reversible blocks and never a ban
  (`FollowBotSweepService.cs:36-38`). Fix: ban each account the sweep proves, with the reason "follow bot";
  an account with chat history or standing in a channel of the system is left out (owner: "i have a trust
  scoring system that looks at your ban status on all channels part of the system and based on that it
  either lets things slide or acts"); one action undoes the batch or one ban. Risk: a real follower caught
  in a wave sees a ban, where a block was silent. Done-when: a fresh wave is banned, a chatter in the same
  wave is spared, and undo lifts one ban.
- **S-LIVE-EVERYWHERE** Every dashboard page updates live from server pushes, with no stale or delayed state.
  Done-when: a script lists every page and the hub event that refreshes it; each page is shown changing live
  on the dev box after a change made elsewhere.
- **S-TOKEN-CUSTODY-THREAT** Owner worry, verbatim (chat, 2026-10-10 19:36): "one thing that i am concerned
  about is the fact that i hold your account access with permanent refresh token cycles. i do encrypt them but i
  am sooo fucking scared something is going to happen and i loose control" / "specially if big streamers join in
  then i become an attack vector" / "the bot is build from the ground up to support 3 hosting models,
  self-contained into one locally run application, a split model where you host it on docker or some other
  server on your network or at a friend. or the saas hosted version where i do the hosting. this last one
  concerns me the most." / "i can have webhooks and communication hooks so streamers can still self-host
  everything and join the community aspect of the bot but that is something i am not skilled enough for yet" /
  "i know im a badass when it comes to programming but i know enough to know that i don't know anything yet".
  Work: a threat model for every token the bot holds, per hosting model (what an attacker gets from the
  database alone, from the host, from the key; blast radius per scope; how fast every token is revoked), and a
  design for self-hosted bots that join the community features (mass ban, trust) through signed messages, so
  the hosted service never needs to hold a big streamer's tokens. Done-when: the threat model and the
  federation design are written, checked against the code, and settled with the owner.
  Written: `moderation-safety-research-2026-10-10.md` section 10 (findings F1-F10, owner questions Q1-Q8).
  Fix slices, in order: S-TOKEN-REVOKE-ON-DISCONNECT (RevokeTokenAsync has no caller; disconnect and erasure
  only revoke locally; Twitch, Discord and Google can revoke, Spotify has no revoke call, so we delete the copy
  and tell the streamer to remove the app in Spotify), S-TOKEN-KILL-SWITCH, S-TOKEN-KEY-CUSTODY (AES-256-GCM, a key-id column so a key rotation re-wraps
  lazily, and an atomic save of each rotated refresh token), S-TOKEN-AUDIT (adds the hourly Twitch
  validate and the `user.authorization.revoke` handler, both missing; the revoke event needs the conduit transport), S-TOKEN-LEAST-SCOPE (`TwitchScopeRegistry`
  already builds the 70-scope catalogue, 57 from the Helix clients and 13 residual; emit it with a reason per
  scope), S-FEDERATION-SIGNED-REQUESTS (inbound gateway exists; no outbound sender; the signing key moves
  from config to the vault; sign method, path, body digest, origin and destination; a tight replay window
  and a nonce), S-TOKEN-BRIDGE-SEAL, S-TOKEN-USE-AUDIT, S-TOKEN-DP-RING-REMOVE (all three below). Each slice's done-when is in
  section 10.6.

Gap slices from the research of 2026-10-10 (paper: `moderation-safety-research-2026-10-10.md`; the gap
research behind these slices is being folded into the paper, and the paper must name each slice ID below).
Order: the safety of our own tools first, then the output surfaces, then the rest. Anything marked "not
checked" in a slice stays open until the slice reads it.

- **S-MOD-BAN-RATE-STEPUP** A stolen or rogue session can start a very large ban with no second check.
  Mass ban needs only the plain Mod floor (`ActionDefinitionSeeder.cs:203`) and takes up to 1000 targets per
  request (`MassBanConsentService.cs:29`). The only HTTP limit is 120 writes a minute per principal
  (`WriteCheapRateLimitPolicy.cs:23-35`), which is not a ban budget. A grep for step-up, MFA, re-auth and
  new-device finds nothing for ban, mass ban, nuke or network ban. Fix: (a) a rolling ban budget per
  operator and per channel in a time window, lower for a Mod than for a Lead, and a plain Mod cannot start a
  mass ban at all (own action key, higher floor, not delegable); (b) at the limit the batch is held and the
  streamer is asked, never silently refused or punished; (c) a step-up check (fresh sign-in check, passkey or
  authenticator code, not SMS) before mass ban, nuke and network ban; (d) a new-device or new-location notice to
  the user; (e) a per-channel switch "require the step-up", like Discord's `mfa_level`. Benchmarks: Discord
  anti-nuke bots count bans per actor per window and quarantine, and Discord can require 2FA for moderation
  actions (sources: the Discord developer docs and the Security Bot anti-nuke docs). Done-when: tests prove that a Mod session cannot
  start a mass ban; that the (limit+1)th ban in the window is held and the streamer gets a notice; that a
  mass ban without a fresh step-up is refused and the same call with one passes; and that a first sign-in
  from a new device raises the notice.
- **S-MOD-IMPERSONATION-LIMITS** An impersonation token (the `act` claim) can call ban, mass ban and nuke with
  the target's rights. No authorization code reads that claim to limit what it may do (grep for the actor
  claim found only `CurrentUserService.cs:50-70`). The audit row names who started the session, but the
  per-action mod-log rows most likely carry the target as actor (inferred; not checked in code). The
  streamer notice is an inbox item only (`SecurityNoticeSource.cs:30-45`). Fix: an act-as token may never
  start mass ban, nuke, network ban or role changes (or needs the streamer's yes in the dashboard); every
  moderation record written under an act-as token stores the operator behind it; the streamer notice also
  goes out by a second channel. Done-when: a test with an act-as token gets a refusal on each of those
  actions, a read-only call still works, and a ban made under an act-as token stores the operator id on its
  record.
- **S-MOD-NUKE-CAPS-AUDIT** The nuke confirmation is a flag the client sends (`NetworkNukeService.cs:49-70`),
  with no count cap and no cooling-off, so a thief passes it. The network ban with all moderated channels
  loops every moderated channel with no cap and no audit row (`OperatorNetworkBanService.cs:200-240`);
  only a log line is written on failure. No alert reaches the channel owners when either lands. Fix: the
  confirmation is a server-issued, single-use token tied to the previewed blast radius; a cap on channels
  and targets per request and a pause between legs; an audit row and an event per leg for the network ban,
  naming the requester and any act-as operator; a notice to every affected streamer. Done-when: a test
  sends a nuke with a client-set flag and no server token and nothing runs; a request above the cap is
  held; a network ban writes one audit row per channel, including the failed ones; and each affected
  streamer gets a notice.
- **S-MOD-ATTACKED-PROOF** "Attacked" channels come from the request body (`MassBanChannelPlanner.cs:73-76`
  and `:197-199`). The requester can pick the mode that skips the live hold, so the hold is no guard. Also
  no notice reaches the streamer for attacked, own or offline batches, and the opt-in "streamer's word" is
  free text (`MassBanConsentService.cs:149-201`). Fix: the server decides "attacked" from its own signals
  (spike, raid, lockdown, the streamer's own marking) and ignores the body; every path sends the streamer a
  notice; the "streamer's word" is a recorded, checkable fact (who, when, which channel), not a note. Done-when:
  a test sends a request that claims "attacked" for a quiet channel and the live hold still applies; a
  batch on an own, offline or attacked channel produces a streamer notice; an opt-in with a free-text note
  alone does not count.
- **S-MOD-REVOKE-SESSIONS** No admin can end all sessions of a user. A grep in the API for revoke-all or force
  logout finds none; only the user can sign out everywhere (`AuthController.cs:1368-1408`). The network
  block (`ActionAuthorizationService.cs:60-75`) stops actions but leaves the access token alive for up to
  an hour and leaves API keys alive. Fix: an admin action that revokes every session and refresh lineage of
  a user, revokes the user's automation API keys, and optionally does it together with the network block;
  it is audited and the user is told. Also: when a streamer's token goes dead after a takeover and
  Twitch's own recovery steps, the bot shows the reconnect state and stops acting on stale authority.
  Done-when: a test revokes a user, and the next request with the old access token is refused, the refresh
  token is dead, and the API key fails; the audit row exists.
- **S-MOD-MASSBAN-FLOOR** Mass ban sits behind a low action key, so a plain Mod can start a batch of up to
  1000 targets (`ModerationController.cs:337`; the seeded floor is Mod at `ActionDefinitionSeeder.cs:203`,
  while the nuke row is Lead and Critical at `:214`). Fix: give mass ban its own action key, seeded Critical
  like the nuke row so it gets the audit and the second check; a moderator of a channel may start a batch
  that reaches that channel (Arc's reading of the owner trust quote in S-MASSBAN-ABUSE-GUARDS). Done-when:
  a test seeds the rows and asserts the mass-ban row is Critical, a moderator of the channel is allowed,
  and a person who is not a moderator there is refused.
  Takes over part (a) of S-MOD-BAN-RATE-STEPUP. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-NOTICE-ALL-PATHS** The streamer notice code covers part of the mass-ban flow only
  (`MassBanConsentService.cs:342-397`, `MassBanExecutor.cs:231`, `MassBanFailureSource.cs`,
  `SecurityNoticeSource.cs:30-45`). The paper names the attacked, own, offline, nuke, network-ban and
  impersonation-start paths as needing one too. Wick tells the owner on every use of power
  (https://docs.wickbot.com/intro/features/). Fix: one notice call on every moderation-power path, with
  actor, count and time. Done-when: a test walks each of the six paths and asserts a notice row with actor,
  count and time; a path with no notice fails the test. S-MOD-ATTACKED-PROOF relies on this notice. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-ACTOR-AUDIT** A leg that runs on the streamer's token shows the streamer as the moderator at the
  platform, so our own row must name the real requester and the act-as operator
  (`MassBanChannelPlanner.cs:182`, `MassBanExecutor.cs:203-211`, `OperatorNetworkBanService.cs:200-240`,
  `CurrentUserService.cs:50-70`; Twitch Ban User rule: https://dev.twitch.tv/docs/api/reference/#ban-user).
  Fix: store requester and act-as operator on every leg and show both in the mod log. Done-when: a test
  stores a Mod as requester on a streamer-token batch; an act-as ban stores target and operator; the mod log
  shows both. Confirmed: under act-as the stored row names the impersonated subject and never the operator
  (`ModerationController.cs:139`, `:150-156`; `ICurrentUserService.cs:23-28`), and a pipeline ban names the
  broadcaster, never the key or device that fired it. S-MOD-IMPERSONATION-LIMITS relies on the operator stored here. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-APIKEY-LIMITS** An automation API key can live for ever (`AutomationApiTokenService.cs:120`,
  ExpiresAt is optional, and no validator caps it; existing no-expiry keys need a migration path), the authenticator has no strange-use check
  (`AutomationTokenAuthenticator.cs:40-80`), and a key can run ban pipelines
  (`AutomationCommandService.cs:43-46,110`) whose ban step records no sanction hit (`BanAction.cs`).
  Security Bot limits bans per time window for the same reason
  (https://docs.securitybot.gg/anti-nuke/anti-nuke). Fix: a maximum key life, an alert on strange use, and a
  ban budget on ban steps run by a key. Done-when: a key with no expiry gets the maximum; an expired key is
  refused; a key-run ban pipeline stops at the budget. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-OPTIN-VISIBILITY** The opt-in keeps only a free-text note (`MassBanConsentService.cs:149-201`),
  and the batch list shows a person their own batches only (`MassBanConsentService.cs:222-260`,
  ListBatchesAsync), so the streamer cannot see who opted in or which mod made a batch in their channel.
  Fix: the opt-in stores actor and time; the streamer lists every batch made in their channels. Done-when: a
  test asserts opt-in stores actor and time, the streamer's list shows a mod's batch, and a mod's list shows
  no other channel's batch. S-MOD-ATTACKED-PROOF reads the opt-in proof stored here. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-OWNER-WATCH** Nobody tells the owner when the mod list changes, and a channel whose token dies has
  no way back (`AuthEnums.cs:110`, needs_reauth; Twitch account-hacked help:
  https://help.twitch.tv/s/article/account-hacked). The paper's lesson 9 says the real incidents are
  hijacked streamers, so the risk from a bad mod is an inference. Fix: a notice to owner and co-owners when
  the mod list changes, and a path that survives a channel that goes dark and returns. Done-when: a fake
  mod-added event writes a notice; a dead token marks needs_reauth and asks the owner to reconnect; a new
  token restores the channel. A channel that returns asks for a reconnect and never resumes on its own; a test
  delivers a user_removed revoke, sees needs_reauth and the chat notice, and a routine refresh does not clear it. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-OUTBOUND-FILTER** Only the speech filter checks output, and it holds 24 mild words and does no
  leet, spacing or look-alike handling (`TtsProfanityCensor.cs:28-77`). Every other surface that repeats
  viewer text or names has no filter: follow, raid, sub and reward alerts, event-response chat, command
  echoes of `{args}`, reward input (`RewardBroadcastHandler.cs:76`), media titles, Discord relay text, the
  no-match echo of the voice command (`VoiceBuiltin.cs:519-521`), and the whisper command. The explicit gate
  the music interface documents (`IMusicProvider.cs:313`) is not implemented anywhere. Fix: one outbound
  filter at the one seam every bot line crosses (`ChatPlatformRouter.cs:212-262`), reused by the speech
  gate, the alert queue and the overlay broadcasters. It is slur-aware, with a stored list the streamer can
  extend, and it normalises leet and spaced spelling and look-alike letters before matching. Per channel
  action on a hit: replace the word, hide the whole line, or drop the alert. Implement the explicit-song
  gate as part of it. Done-when: tests send leet and spaced forms of a listed word through the speech gate,
  an alert name, a command echo and a reward input and each is blocked or masked; a clean word that holds a
  listed one inside it (the "class" case) still passes; an explicit song is refused when the gate is on.
  Owner, 2026-10-11, verbatim: "do we have a proper profanity filter switch that instantly gets rid of all
  profanity everywhere across the system facing the user on stream and other places?"
  Proposal, not settled: one channel switch drives every surface at once, with no per-surface opt-in. The
  surfaces also include the on-stream chat overlay (viewer lines shown on stream), quotes read out or shown,
  now-playing titles, display names on every overlay, and dashboard views the streamer may share on stream.
  The switch takes effect on the next line with no restart. Done-when adds: one test flips the switch and
  sees each surface above masked, then flips it off and sees the raw text again.
- **S-MOD-ECHO-AFTER-FILTER** The command handler never reads the chat-filter result, so after the filter
  deletes a viewer line the command still runs and the bot echoes `{args}` in its own voice
  (`ChatMessageHandler.cs:573-585`). The two handlers run one after another in assembly-scan order, with no
  contract (`EventBus.cs:64-69`, `AssemblyScanExtensions.cs:167-183`); in the 2026-10-09 Debug build the
  filter ran first by compiler order only. `IEventHandler` has no order member and no test pins the order (`IEventHandler.cs:18-22`). The filter
  also publishes no deleted-line event
  (`ChatFilterExecutionHandler.cs:241` is its only publish), so the overlay keeps a deleted line until the
  platform echoes the delete (that echo path: not checked). Fix: an explicit order, and a shared "this
  message was filtered" signal that the command handler checks; the filter publishes the deleted-line event
  so overlays drop the line at once. Done-when: a test that registers both handlers sends a filtered message
  with a command and no bot echo goes out, with the order set in code and not by scan; and a filter delete
  retracts the line on the overlay without a platform event.
- **S-MOD-TEMPLATE-ESCAPE** The template resolver substitutes raw viewer values with no escaping
  (`TemplateResolver.cs:146-160`), then runs the transforms over the result (`:99`, `:165`). A viewer value
  that holds a transform tag is run, so a viewer can reshape their own text or make the bot echo letters.
  An unknown transform name prints an error into chat each time and logs an error each time (`:362`,
  `:367`). Fix: viewer values are inserted after the transforms run (or escaped so they are never parsed);
  an unknown transform leaves the text as it was and logs once at a low level. Done-when: a test with a
  viewer value that contains a transform tag outputs it as plain text, and an unknown transform name never
  reaches chat.
- **S-MOD-TTS-STANDING** Two places give speech the wrong standing. Event-response speech passes
  "broadcaster" on purpose (`EventResponseExecutor.cs:336`, doc `:307-313`), so the minimum-permission floor
  never applies to names and text from viewers. The reply pipeline seeds only the reply text
  (`ReplyTtsPipeline.cs:25-39`, `PipelineEngine.cs:281-282`), so command replies run as bits 0 and
  "everyone" and a channel with a bits or permission floor may reject every reply, also from a mod
  (read from code, not run). Fix: pass the real standing of the viewer whose action caused the line, and
  seed the reply pipeline with the requester's role and bits; where the broadcaster standing stays on
  purpose, say so in a test name. Done-when: a test with a channel floor above everyone shows an event
  response from a viewer below the floor is not spoken, a mod's command reply is spoken, and a viewer's
  reply below the floor is not.
- **S-MOD-FILTER-WORDLIST** The only word list is 24 mild words in the speech filter
  (`TtsProfanityCensor.cs:28-77`). StreamElements and Sound Alerts both give the streamer a list, actions
  and a strength setting
  (https://support.streamelements.com/hc/en-us/articles/10474807584914-Tip-Moderation,
  https://support.soundalerts.com/article/text-to-speech-tts). Fix: a default slur and hate list, custom
  wildcard words per channel, the actions replace, hide and disable, and a strength setting. Done-when:
  tests assert each action changes the output as named, a custom wildcard word is masked, and the default
  list holds slurs. S-MOD-OUTBOUND-FILTER reads this list; the list is owned here. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-ALERT-NAME-HOLD** Follow and raid alerts show the viewer name with no check
  (`FollowBroadcastHandlers.cs:48-90`, `RaidBroadcastHandler.cs:44-79`, `AlertQueueService.cs`), and a bot
  wave arrives as a spike (`FollowBotSweepService.cs:102`). A study found 99.6 percent of bot names are
  random strings (https://arxiv.org/html/2301.03946v1). Fix: alerts pass a name check; hateful names and
  spike arrivals go to a hold-for-approval queue; deny masks the name. Done-when: a held follow alert shows
  no name on the overlay, a deny shows a masked name, and a spike holds all alerts. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-OVERLAY-CHAT-GATE** The overlay and widget chat feed gets the raw message with no wait for the
  chat filter (`DashboardBroadcastHandler.cs:29,107,130,137-141,147-159`, raw `evt.Message`). Fix: the
  overlay chat line waits for the filter result. Done-when: a test deletes a line with the chat filter and
  asserts no ChatMessage reaches the overlay feed or the widget route. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-LOCKDOWN-OUTPUT** Lockdown only changes chat settings
  (`Domain/Moderation/SpamDefense/Lockdown.cs:20-42`, `TwitchLockdownAdapter.cs:56-59`,
  `LockdownBroadcastHandlers.cs:8-40`), so alerts, TTS and overlay chat keep running. The same study found
  streamers turned alerts off as their panic button (https://arxiv.org/html/2301.03946v1).
  S-MOD-LOCKDOWN-MULTI covers other platforms; this slice covers outputs. Fix: lockdown also stops alerts,
  TTS and overlay chat. Done-when: with lockdown on, a follow event shows no alert and a TTS request is
  refused; with lockdown off, both work. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-TEXT-GATE** Viewer and tool text goes out unchecked in `RewardRedeemedHandler.cs:217` and in
  `LiveOpsController.cs:109-124` (poll) and `:203-210` (prediction). Twitch limits are poll title 60, choice
  25, prediction title 45 and outcome 25; a CANCELED redemption refunds; only the app that made a reward may
  update its redemption. Fix: check redemption, poll and prediction text before use; for bot-owned rewards
  cancel with a refund and a visible reason. Done-when: blocked-term input gives one CANCELED call, one
  saved reason, one viewer message and no TTS or overlay text; clean input is unchanged; another app's
  reward gets no status call; a poll title with a blocked term returns 400 with zero Helix calls; the three
  length limits are enforced. Takes over part (c) of S-MOD-OTHER-HARMS. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-DECISION-CARD** The decision card (who asked, the reason, the origin channel, the account's last
  messages there, one primary "Ban here too" with reject as the secondary) exists only as guard (k) inside
  the spec-first slice S-MASSBAN-ABUSE-GUARDS. It has no build slice. Commit `700a4e7f2` added the text, and
  a grep of the plan and the paper finds no slice that builds it. Fix: build the card as the channel-side
  inbox item for a ban request in a channel whose moderator did not switch mass bans on: it reads the
  request evidence, shows the last N messages from the event journal, and the primary action ends in a real
  Twitch ban while reject closes the request. It
  follows the Sleak rules (one primary action, concentric radius, scarce accent). Done-when: a test request
  from another channel shows the card with the reason and the last N messages, "Ban here too" bans on
  Twitch and the card leaves the inbox, and reject closes the card and bans nobody.
- **S-MOD-FILTER-KINDS** The chat filter has 3 kinds. Caps, emote, symbol, repeat, length and zalgo have no
  filter (a grep of Domain and Infrastructure moderation finds only escalation, risk, lockdown and the
  message normaliser); `S-CHATFILTER-ENUM-WIRE` covers only the enum text and `S-CHATFILTER-HOLD` only
  the hold action. Zalgo may be covered by the cosmetic-abuse signal (not read). Fix: add the missing kinds
  as filter kinds with stored limits per channel, and test them through the same dashboard test as
  S-MOD-FILTER-TEST. Done-when: for each new kind, a test sends a message just under and just over the limit
  and only the second is acted on, and the dashboard shows the kind with an editable limit.
- **S-MOD-YOUTUBE-GAPS** Bans and deletes made on YouTube outside our bot are invisible to us. A recursive grep
  of the server for the YouTube banned-user item, the deleted-message item and the tombstone finds nothing
  (`YouTubeLiveChatEventTranslator.cs:54-126` lists only money and member types). There is no code for
  `liveChatModerators` (list, insert, delete); `S-COVERAGE-REMAINDER` names that gap without a test. A ban
  or unban costs 200 of the 10,000 daily quota units, a delete costs 20, a list call costs 5, so 500
  deletes use the whole day (per the YouTube quota-cost page). Fix: translate the
  banned-user and tombstone items into the same canonical events Kick already emits; add the moderator
  calls; a per-channel and per-day quota budget that holds moderation work before it starves polling and
  shows the streamer what remains. Done-when: a test with a recorded banned-user chat item produces the
  canonical ban event and a mod-log row; a test with a tombstone retracts the line on the overlay; the
  budget refuses the call that would pass the cap and says so in the dashboard.
- **S-MOD-EVENTSUB-CONSUMERS** Five subscribed and translated topics have no consumer: the automod settings
  update, the automod terms update, the chat settings update, the held-message hold and the held-message
  update. They reach only the raw event journal (`NotificationDispatcher.cs:104-117` journals every
  event). The moderation action topic has consumers only for delete and raid, and warning and shield mode
  reach only a history row or a dashboard push, not the mod log. A chat-settings change made outside our bot
  is therefore invisible in the lockdown view. Fix: a typed consumer for each, writing a mod-log row and a
  dashboard push so the change shows live. Done-when: for each of the five topics and for warning, shield
  begin and shield end, a test sends the event and finds a mod-log row and a hub push; a chat-settings change
  from Twitch shows in the lockdown view without a reload.
- **S-MOD-RATE-HEADERS** Mass-ban pacing is a constant: 25 targets every 5 seconds, no pause between calls
  (`MassBanExecutionWorker.cs:24-29`, `MassBanExecutor.cs:70-88`), up to 300 bans a minute for one
  broadcaster, with no per-broadcaster counter. The code reads no rate-limit header and the 429 retry is
  only a safety net (`MassBanRetryPolicy.cs:25-40`). Twitch publishes no number for Ban User (the 800 in
  the docs is an example); Kick publishes no limits at all and lists no 429 for moderation. The Helix transport hands no
  header to callers (`TwitchHelixTransport.cs:175-185`, `:374-404`); the headers are read in
  `TwitchRateLimitHandler.cs:56-59` and `:79-96`, which feed `ITwitchRateLimiter`, so pacing reads the limiter
  state. Twitch also sets hard caps per endpoint (shoutout 2 min and 60 min per target, announcement 2 s, VIP
  10 per 10 s, raid 10 per 10 min, whisper 3 per s and 40 new recipients a day); the queue sizes each one. Fix: pace from the live remaining-and-reset
  headers and the retry hint, keep a per-broadcaster counter, treat 429 as retryable on every Kick call,
  and read a live limit header once on a throwaway channel to close the number. Done-when: a test with a
  response that reports few remaining calls slows the next tick and stops at zero until the reset; a 429
  with a retry hint waits that long; two batches on one broadcaster share one counter.
- **S-MOD-CAPABILITY-FLAGS** The dashboard cannot say what a platform allows. Kick has no chat-mode,
  blocked-term or hold-queue API and X Live has none of the controls (https://docs.kick.com/apis/moderation,
  https://docs.x.com/x-api/llms.txt; contract in `IInboundOriginModerator.cs`). Fix: a capability table per
  platform; the dashboard shows not available with the reason and a manual instruction for mods on Kick and
  YouTube; a release check reads the X docs. Done-when: the Kick capability response marks chat modes,
  blocked terms and hold queue unavailable with a reason and the dashboard shows no switch for them; X Live
  shows all unavailable. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-OWN-ACTION-LOG** Kick has no unban or delete event and YouTube has no unban event
  (https://docs.kick.com/events/event-types), so our own actions must write the mod log. Kick ingest handles
  only the later webhook (`KickWebhookIngest.cs:595`). Fix: write the mod-log row when our bot acts on Kick
  and YouTube. Done-when: a bot ban on Kick writes one row, a bot unban closes it, and the later
  moderation.banned webhook adds no second row. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-PLATFORM-INBOUND-FILTER** Kick and YouTube have no AutoMod or blocked-terms API
  (https://docs.kick.com/apis/moderation; Kick client `KickApiClient.cs:92-146`), so a filter for their chat
  must run inside the bot. Fix: bot-side blocked terms and hold logic for Kick and YouTube chat, with a
  logged degraded state when YouTube quota is low. Done-when: a Kick message with a blocked term is deleted
  through the delete endpoint and logged; YouTube with low quota degrades to a logged state and does not
  delete. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-CROSS-PLATFORM-BAN** Owner, 2026-10-10, verbatim, on the shared doc's cross-platform section: "section 7.1 makes totally no
  sense, someone who intents to do bad will never tie their other platforms together..."
  Links proven by login (`IExternalLoginService.cs:13-22`; `UserIdentityService.cs:78,154,320`, where
  MergeIdentitiesAsync has no production caller) come from good viewers; an attacker never makes one.
  Proposal, not settled: a link carries standing to every platform; one ban action holds several accounts
  that the moderator picks, and each account is banned for its own messages on its own platform; the
  dashboard suggests look-alike accounts (same name, same message at about the same time) and a suggestion
  bans nobody; a merge caller must give proof. Done-when: one action bans a picked Twitch and a picked Kick
  account, each with its own evidence; a suggested account is not banned until it is picked; a linked
  regular's standing protects them on Kick; a merge without proof is refused. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-PROJECTION-PROVIDER** The projection rebuild hard-codes Twitch
  (`ModerationProjectionService.cs:253` and `:296`; related lines `:77` and `:102`), so Kick and YouTube
  history rebuilds against the wrong provider. Fix: rebuild uses the provider stored with each action, and UserUnbannedEvent, WarningSentEvent,
  WarningAcknowledgedEvent and AutoModMessageUpdatedEvent gain a Provider field that their handlers pass on
  (only the Twitch translators and ModerationQueueService publish them today); a test shows a Kick unban
  resolves the Kick user.
  Done-when: a rebuild from stored Kick and YouTube actions resolves each subject by its own provider and
  writes one history row per action. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-RISK-WEIGHTS** The six account-risk multipliers are fixed numbers in code
  (`AccountRisk.cs:128-133`: 1.6, 1.3, 1.1, 1.2, 1.15, 1.4). The settings catalogue has no key for them
  (`SpamDefenseSettings.cs:226-290`), while the spec says every threshold is a stored, editable setting
  (`spec/spam-defense.md` section 6) and the rule says values like these are channel data. Trust
  thresholds and watch-hour bars are already editable. Fix: move the six into the settings catalogue with
  these defaults, per channel. Done-when: a test changes one weight for a channel and the risk score of the
  same account changes by that factor there and not in another channel; a default channel is unchanged.
- **S-MOD-OTHER-HARMS** Four harms the first paper missed, each with its own answer (research of 2026-10-10). (a) Self-harm in chat: post the Twitch Crisis help page link and alert the mods; the
  bot gives no advice itself. (b) Swatting and IRL safety: a help page for streamers, since Twitch cannot
  call the police for a streamer; no location data leaves the bot, and an IRL preset applies the four chat
  settings Twitch names for IRL streams. (c) Poll and prediction titles and
  redemption text: AutoMod does not document that it checks them, so we run our own check through the
  outbound filter of S-MOD-OUTBOUND-FILTER. (d) Minors in chat: link the Twitch parents guide and add a
  mod-visible flag, no profiling; under-18 streamers get a strict "teen streamer" preset (strictest AutoMod,
  verified chat, and the S-SAFETY-DOXX check on the streamer's own lines too). Done-when: a test message with a crisis phrase posts the help link once
  and alerts the mods; a poll title with a listed word is refused; the help pages exist and are linked from
  the protection status page.
- **S-MOD-DOX-TERMS** Twitch's Add Blocked Term has no Private flag, so every mod sees a term
  (https://dev.twitch.tv/docs/api/reference/), and a streamer's address would be shown to all of them.
  Twitch's page on doxxing and swatting:
  https://safety.twitch.tv/s/article/Preventing-Doxxing-Swatting-and-other-IRL-Harm. Fix: a private,
  encrypted store for the streamer's address and names; the bot scans chat with spacing and leet
  normalisation; it deletes the message and alerts privately without the matched text. Done-when: with the
  fake term 123 Example Street, three spelling variants each give one Delete Chat Messages call and one
  private alert; the alert, log and dashboard payload hold no part of the term; the stored column differs
  from clear text; Hello chat triggers nothing. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-PHRASE-ALERT** Crisis phrases and the openers of an adult talking to a minor need a private alert
  to humans and never an automatic punishment (Twitch Crisis Prevention:
  https://safety.twitch.tv/s/article/Crisis-Prevention; Guide for Parents:
  https://safety.twitch.tv/s/article/Guide-Parents-Educators). Fix: optional crisis and minor-opener phrase
  lists that raise a private alert with a link to the message. Done-when: a fixture crisis message and a
  fixture opener each emit one private alert with a link and zero ban, timeout, delete-user or DM calls; a
  joke fixture gives only an alert; with the setting off there is no alert. Takes over part (a) of
  S-MOD-OTHER-HARMS. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-CLIP-WATCH** No clip event exists, Get Clips has no creator filter, and Twitch has no clip delete
  API (Helix reference changelog newest entry 2026-10-01: https://dev.twitch.tv/docs/api/reference/); our
  clip code only creates clips (`LiveOpsController.cs:389-398`, `ITwitchClipsApi.cs:23-68`). Fix: poll Get
  Clips with a started_at cursor, flag clips from a user just timed out or from a new account, and say
  plainly that deletion is done in the Twitch dashboard. Done-when: a fake Get Clips with 3 clips, one by a
  user timed out 5 minutes ago, gives one flag row with creator, title and URL; a second poll adds no row;
  zero Ban User calls; the payload carries the delete in Twitch text. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-MOD-LOAD** Volunteer mods burn out from hate content and a long queue (Cai and Wohn 2022; a field
  experiment with an appeal tool cut queue load by about 70 percent: AppealMod). We have per-viewer notes
  only; there is no channel-level shift note (a grep for shift, handoff and team note finds only the
  per-viewer migration `20261006120132_MergeModNotesIntoRecords.cs`). Fix: shifts and on-call for mods, a
  short shift note for the next mod on the home tab, and queue load signals (items waiting, oldest wait,
  per-mod share) with a way to hide or blur hateful text until the mod chooses to read it. Done-when: a
  test leaves a shift note and the next mod's home tab returns it; the load signal rises and falls with
  queue size; a blurred item shows its text only after the mod's click.
- **S-MOD-PASSTHROUGH-TESTS** Three built things are missing the test that proves them (status research,
  2026-10-10). (a) S-SPAM-CONTEXT-TRUST: the rule is built (`SpamEnforcement.cs:98-129`) and unit-tested at
  the decision layer, but no test sends the exact quoting message ("i am tired of those best viewers spam")
  through the chat path as an established viewer; add it. (b) The AutoMod screen sends all 8 fields from
  the app (`TrustAutomationSection.kt:863-880`), but the server accepts a partial body
  (`ModerationController.cs:1588-1640`, `TwitchModerationApi.cs:1177-1213`) and the 5-category map of
  Twitch's help page is not in the UI; the server must reject or fill a partial body, and the UI shows the
  5 categories. (c) S-LIVE-EVERYWHERE: 116 controllers, 101 with writes (486 write actions); 50 push to a live
  hub, 48 push nothing (158 writes) and 3 push only to an overlay. Community, Roles, Permits, ChannelFederation,
  Discord, Games and Sound are among the pages without a push, and AdminHub carries no admin page write
  (only channel online, offline and tenant suspension, `AdminBroadcastHandlers.cs`); add
  the script that lists every page with its hub event. Done-when: (a) the quoting message from an
  established viewer takes no action and the same phrase from a fresh account in a campaign still bans;
  (b) a test that changes one category keeps every other field, on the server and in the app; (c) the
  script exists and fails on a page without a live event.

Build slices the paper names (its section 7) that had no plan entry. The two S-MASSBAN ones build parts
of S-MASSBAN-ABUSE-GUARDS and wait for that spec to settle.

- **S-MASSBAN-ENTRUST** Owner, verbatim: "streamers can "entrust" a mod with this power." and the trust
  quote in S-MASSBAN-ABUSE-GUARDS. Arc's reading: making someone a moderator is the entrust; the streamer
  takes it back with the refusal or by removing the moderator. Build: the entrust screen shows each
  moderator's requester count and the refusal switch. Done-when: a refusal set there stops the next batch
  for that channel, and a removed moderator can no longer start a batch. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MASSBAN-REQUESTER-RECORD** Count rejected ban requests and undone batches per requester. The streamer
  sees the count before entrusting and takes the power back by hand; nothing revokes it on its own (guard
  (d) is withdrawn). Done-when: a test undoes a batch and the requester's count rises on the entrust screen. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-ANNOUNCE-RATELIMIT** Ban, unban and mod-change chat lines ship on (legacy parity), but repeated
  attack notices draw more attackers (paper lesson L6, Kick). Rate-limit the bot's ban and attack notices in
  chat during a raid. Done-when: a test raid of 50 bans posts at most the set number of notices. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-EVIDENCE-PACK** One-click evidence for Twitch's own report flow: the account's messages with their
  times and the channel. Viewer report triage is built; the evidence pack was not found in code. Done-when: a
  mod opens the pack from a user card and it holds the last messages with times. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-WRONG-ACTION-REPORT** A "this was wrong" button on every automatic action. It undoes the action and
  logs a false positive for rule tuning. Only spam detections have an overturn route today
  (`SpamDefenseController.cs:211-213`). Done-when: pressing it on a test auto-timeout lifts the timeout on
  Twitch and adds a row to the false-positive log. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-ZERO-MOD-PRESET** A safe default for a channel with no mods: stricter filters, auto-lockdown on, and
  a nudge to add a mod. Done-when: a channel with no mods shows the preset on first setup and the protection
  card names it. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-TWITCH-ONLY-SETTINGS** One card that lists every Twitch setting our bot cannot set (paper section
  3.2), each with a link and a one-line why. Done-when: the card lists all settings in paper section 3.2 and
  each link opens the right Twitch page. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-SAFETY-DOXX** Queue a chat message that looks like an address or a phone number for a mod. It never
  auto-bans. Done-when: a test message with a phone number is queued; a stream schedule time is not. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-SAFETY-FAKE-NAME** Flag a new chatter whose name copies the streamer, a mod or "support" words. It flags
  and never bans; a regular with a similar name is exempt. Done-when: a fresh account named like the streamer
  is flagged to mods; a regular with a similar name is not. Paper: `moderation-safety-research-2026-10-10.md`.

Slices from the closing reads of the paper (its section 15.1).

- **S-TOKEN-BRIDGE-SEAL** The VTS and OBS bridge tokens are stored in plain text and looked up by equality,
  and the token rides in the URL query. Store a hash for the lookup, and move the token out of the URL where
  the bridge client allows it. Done-when: a test stores a bridge token, finds no plain copy in the row, and
  still pairs the bridge. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-TOKEN-USE-AUDIT** `IamAuditLog` records staff permission checks, not token reads
  (`PlatformIamService.cs:69`). Add a vault read record that names the principal, the connection and the
  reason. Done-when: a test reads a streamer token through the vault and finds one audit row naming all three.
  Paper: `moderation-safety-research-2026-10-10.md`.
- **S-TOKEN-DP-RING-REMOVE** The Data Protection ring is registered (`DependencyInjection.cs:928`) but nothing
  in `server/src` uses it. Remove the registration, or mark it reserved, so it is not counted as a key store.
  Done-when: the ring is gone or documented, and the build and auth tests pass. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-FILTER-LOOKALIKE** Regex and Blocklist chat filters skip the MessageNormalizer, so look-alike
  letters and spacing slip past. Run them on the normalised text in both ChatFilterExecutionHandler and
  ChatFilterService.TestPattern, so the filter test matches live. Done-when: a blocked word written with
  look-alike letters is caught live and in the filter test. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-MODERATE-DETAIL** ChannelModerateTranslator reads the detail object named after the action.
  Blocked-term actions carry `automod_terms`, unban requests carry `unban_request`, and slow and followers
  carry a number, not a user, so that detail is lost. Map all 33 V2 actions. Done-when: a test per action
  shows the target or the setting value on the published event. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-SUPPORT-EVENT-SUBJECT** The admin support page lists journal rows by ActorUserId, and the bus capture
  never sets it (`EventStoreSubscriber.cs:47-56`), so moderation and chat events never show there. Stamp a
  subject id on capture, or query by the payload subject. Done-when: a ban of a test user shows on that user's
  support page. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-CHAT-HTML-IMAGE-ALLOW** The opt-in chat HTML fragment allows img and marquee with any https source
  (`ChatHtmlSanitizer.cs:94-95`, `:118`, `:191-192`). Add an image-host allow-list. Done-when: an image from a
  host not on the list is stripped; one on the list renders. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-BLOCK-READBACK** Twitch does not document that Block User removes a follow. After a block, read the
  follow state back and show the real result. Done-when: a live test on a throwaway account pair records the
  real follow state after a block. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-POWERUP-STATUS** Power-up redemptions are received (`BotLifecycleService.cs:106`) and listed
  (`TwitchBitsApi.cs:97`), but Twitch has no call to fulfil or cancel one. The dashboard shows their status as
  read-only. Done-when: the redemption list shows Power-ups with no fulfil or cancel button. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-MOD-CLIP-TITLE-CHECK** Twitch documents AutoMod review for edited captions only, not clip titles. Run
  our banned-term and spam check on clip titles the bot reads or writes. Done-when: a clip title with a listed
  word is refused by the bot. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-MOD-WHISPER-FALLBACK** Twitch blocks whispers from strangers and lets a parent turn whispers off for a
  teen, so a bot whisper can fail with no sign. Fall back to a chat reply, and show the streamer a "not
  delivered" state. Done-when: a whisper to a blocked receiver falls back and shows the state. Paper:
  `moderation-safety-research-2026-10-10.md`.
- **S-SAFETY-SHARED-RAID-DEFENCE** One raid-defence setting per community drives both Twitch (followers-only,
  verified chat) and the linked Discord (join-age gate, filters). Done-when: turning it on sets both sides and
  the protection page shows both. Paper: `moderation-safety-research-2026-10-10.md`.
- **S-RAID-DEFENCE-SPEC** Spec first, no code until it is settled. Hard goal: never punish the wrong person.
  Owner, 2026-10-11 12:53 (translated from Dutch; chat with streamer geennoob): "Section 1 is the most important.
  Never punish the wrong person." / "A big raid should indeed not be a false trigger either." / "What the bot does
  is look at everyone who comes along and what they say, and cross-reference that with their account age, and
  based on that stricter or looser rules are set for each person. If the raid gets an influx of messages that
  are flagged, then the action kicks in at the threshold." / "If the whole raid suddenly starts with fuck you...
  do you want to play whack-a-mole, or would you like it if the bot, after 10 messages like that, kicks in and
  automatically puts your channel in shield mode and restricts the raiders in what they can do? Overlays no
  longer react, rewards do nothing anymore. Everything is locked for them while your friends can simply carry
  on with all the entertainment." geennoob (translated from Dutch): "You do not want a normal first-time
  viewer/raider to be flagged for a hate raid." Arc's reading: per-raider rules scale with account age and behaviour (the raider assessment
  of a906a6e12 is the input); a big friendly raid never trips it; past a flagged-message threshold the bot turns
  on Shield mode and restricts only the raiders (no overlays, no rewards for them), while regulars keep
  everything. Done-when: the spec names the threshold, the per-raider rules and the undo, and Stoney settles it.

## FINDING 2026-10-11 — overlays miss events (branch audit, proven on master)

Arc's reading: the old branch `worktree-agent-a233e3d68170a3e99` (b77b1f9b5, 9e5a910e0, e91cde144) does not cherry-pick; it conflicts with master's feed-group delivery in 14 files. Master's design stays. Its per-topic groups and `*` firehose are dropped. Two parts are still wanted, re-cut on master:

- **S-OVERLAY-UNDECLARED** A widget whose code listens with `on('<topic>')` for a topic missing from its `EventSubscriptions` gets nothing (`WidgetAlertRouting.Subscribers` reads only `EventSubscriptions`; red test kept at the session scratchpad, "Actually received no matching calls"). Infer the listened topics from the widget source on save, and backfill existing widgets. Done-when: test a widget with `EventSubscriptions = []` whose code calls `on('follow')` receives one `follow` WidgetEvent after save and after the backfill.
- **S-OVERLAY-RESYNC** An overlay that joins or reconnects gets no state snapshot, so it misses events across a refresh or an API restart (`OverlayHub.JoinWidget`). Send the current state snapshot on join. Done-when: test a rejoining overlay receives the snapshot of the events it missed.

## OWNER REQUEST 2026-10-07 — the drop game: generic logic, swappable themes, seeded landing

Owner, verbatim: "THIS is a dropgame: https://github.com/CodingGarden/SeedlingDrop https://github.com/CodingGarden/ChristmasDrop" / "i like the drop game to be interchangable with other assets or versions, so make the logic generic and configurable and make the assets responsive and dynamically changable. for example i like a birds nest with an eagle that drops 'meat' (the user) to the nest... this is not now but needs to be prepared for" / "can we tweak the luck chance? ... give the lucky feather holder more drop luck" / "settings like always, look at PixelPush for their config options to see what we can onboard" / "do we calculate the random path with a seed or something? how do you intend to do this server side and how much would this cost saas?"

Benchmark (rule research-is-a-benchmark): `benchmarks/drop-game.md`. Spec: `spec/drop-game.md`. Replaces S082. Every partial or missing benchmark row is a slice below. You may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs; running it for yourself, your friends and your community is always free.

- **S-DROP-SETTINGS** One dashboard form edits `DropRules` (command word, fixed or random target, mode, timers, volumes, hide-until-drop, announce template); values validate on save and persist in the `drop_game` `GameConfig`. Done-when: E2E change the command word and `!drop` stops while the new word starts a drop.
- **S-DROP-RESPONSIVE** The overlay draws on a 1920x1080 stage and rescales live. Done-when: E2E at 1280x720 and 3840x2160 shows the same layout, and a resize mid-flight does not jump the drop.
- **S-DROP-PACK-EAGLE** The `eagle-nest` pack (flyover eagle, meat payload, nest target) built on the pack format with no server change; swap without reload. Done-when: E2E swaps packs with a drop in flight, the flight finishes in the old pack, the next drop uses the new one. Needs art from the designer; the placeholder SVG pack ships until then.
- **S-DROP-LUCK** Lucky Feather holder luck from channel data (`luck.holder_boost`, `luck.holder_source`, `luck.max_boost`), frame flag `boosted`, feather shown on the payload. Done-when: test over 10,000 seeded drops shows the holder lands closer by the expected factor and boost 0 equals no holder; changing the setting changes the result without a deploy.
- **S-DROP-MODES** Single, group, queue and raid modes; `!resetdrop`, `!queuedrop`, `!startdrop`, `!cleardrop` for mods. Done-when: test queue three drops, start, all fly together; reset cancels and refunds the stakes.
- **S-DROP-REDEEM** Channel-point redemption, group redemption, bit cheer and the ready cooldown start a drop. Done-when: a fired redemption event starts one drop, and a second inside `cooldown_s` is refused with a chat reply.
- **S-DROP-PHYSICS** Seeded sway, wind gusts and optional drop-to-drop collisions as `physics` rules, drawn by the client from the seed. Done-when: same seed gives the same sway on two runs; collisions off gives identical landings to collisions on.
- **S-DROP-SCORES** Persist landing scores (2 decimals) per drop, across streams, in both migration sets; chat commands `!droptop`, `!drophigh`/`!dropbest`, `!droplow`/`!dropworst`, `!droprecent` (24 h, 2 s cooldown). The on-stream leaderboard is removed (S-DROP-NOBOARD); scores stay in the stored rows, the chat commands and the public board. Done-when: test lands five drops over two rounds and each command answers from the stored rows. (OWNER REQUEST 2026-11-27, spec §10.)
- **S-DROP-BOARD** Public scoreboard page and API per streamer and one global board, no sign-in: Recent 12 h, Recent 24 h, Weekly, Monthly, All time. Done-when: an anonymous request gets the ranked rows of two channels apart and together, and the page renders them. (OWNER REQUEST 2026-11-27, spec §10.)
- **S-DROP-READY** After `restart_cooldown_s` the overlay shows "ready" so viewers know `!drop` opens a new round. Done-when: test the frame arrives exactly at the cooldown end.
- **S-DROP-PERSIST** Landed items stay on screen for `landed_ttl_s`, and a new drop that hits a landed item knocks it off when the pack sets it. Done-when: E2E lands an item, hits it with a second drop, the first falls off.
- **S-DROP-RELOAD** `GetDropState` hub method returns the session snapshot with `serverNow`; a reloaded overlay resumes flights from the seed. Done-when: E2E reloads the overlay mid-flight and the drop resumes within 100 ms of the expected position.
- **S-DROP-AUDIO** Effects and notification volume settings per pack sound slot. Done-when: E2E at volume 0 plays nothing and at 50 plays at half gain.
- **S-DROP-ANNOUNCE** Optional chat announcement from a template with variables (user, score), off by default. Done-when: test a landing posts exactly the rendered template once.
- **S-DROP-NOBOARD** The overlay draws no leaderboard, no board title and ignores a saved `boardAnchor`. Permanent scores, the public scoreboard and the score chat commands stay. Done-when: source and catalogue tests show no board in any phase and no `boardAnchor` setting. (Step 2 of the overlay fix, spec section 11.) Done 2026-11-27.
- **S-DROP-TYPES** One Drop Game widget with a `gameType` picker (`seedlingdrop` Coding Garden, `parachute` PixelPlush; missing means `parachute`), shared settings plus type-prefixed settings, both value sets kept on a switch, a switch during a round applies after it, each type has its own theme. Done-when: schema tests show the shared and per-type fields, the dashboard form test shows only the chosen type's fields and keeps hidden values on Save, and the overlay source pins the type per round. The server-side round pin is done (Step 4a 2026-11-28): the engine reads `gameType` when the round opens and the `round_open` frame carries it; the Coding Garden renderer is built (4b 2026-11-28: own `seedlingdrop` pack, path-following fall, `dashboard/scripts/drop-render-check.mjs`). (Spec section 11.) Form and overlay done 2026-11-27.
- **S-DROP-SPREAD** Drops do not fall straight down: landings reflect off the track edges (no clamp pile-up), the spawn keeps at least 20 track units of sideways travel, redrawn uniformly from the allowed region (no spike at the minimum), a saved `spread` below 10 is raised to 10, the same seed gives the same path, both game types share the rule. Done-when: `DropFlight` tests over many seeds show track coverage (standard deviation above 25), minimum sideways travel, under 2 percent of landings on an edge, and the pinned vectors. Done 2026-11-27 (spec section 11 gives the causes).
- **S-DROP-BUMP** Deterministic server-side bump simulation seeded from the round id, one shared algorithm in C# and TypeScript, golden-seed test; PixelPlush rules that cannot be read from the minified code are skipped with the reason written down. Done-when: the same round id gives the same resting positions in C# and TypeScript, and a golden-seed test pins them. Step 4. (Spec section 11.) C# side built 2026-11-28 (`DropBumpSimulation`, hand-worked golden vectors in `DropBumpSimulationTests`, the final position scores, the frame carries `path`); no TypeScript port is needed: the server frame carries the resolved `path` and the overlay follows it (4b, 2026-11-28).

## FINDING 2026-10-12 — a self-host install on Windows cannot build Vue widgets

Only the Docker image and CI install esbuild. A Windows self-host run has no esbuild, so every Vue widget build fails ("The esbuild binary 'esbuild' could not be started"). Found on Stoney's PC; fixed there by hand with esbuild 0.28.1 and `Widgets:EsbuildPath`.

### S-SELFHOST-ESBUILD — every self-host install ships the esbuild it builds widgets with
- Ship esbuild (the version pinned for Docker and CI) with the self-host build, and resolve its path without a config edit.
- Done when: a clean Windows self-host install builds the Audio, Alerts and TTS Caption widgets with no manual step; proven on a machine with no esbuild on PATH.

## FINDING 2026-10-12 — Microsoft refuses Edge TTS from datacenter networks

Since 2026-10-12 every GitHub runner gets a 403 at the Edge read-aloud handshake; a home network gets audio from the same build. A self-host on a cloud server gets the same 403, and the provider turns it into empty audio, so TTS goes quiet with only a log line.

### S-EDGE-TTS-BLOCKED — a refused Edge TTS handshake reaches the streamer
- A 403 at the Edge handshake becomes an actionable error in the one attention inbox, naming the cause (network refused by Microsoft) and the fix (another TTS provider, or a home network).
- Done when: a test drives the provider with a refused handshake and the inbox item appears once with that text; proven live by a run from a datacenter network.

## OWNER BUG 2026-10-11 — !wrongsong leaves the song in the Spotify queue

Stoney, verbatim: "!wrongsong removes the song from the fairqueue system but it does not remove it from my current spotify queue, so make it look at the current queue and clear the queue and requeue any manually queued songs if they exist."

### S-WRONGSONG-SPOTIFY — !wrongsong also takes the song out of the Spotify queue
- Read the live Spotify queue; get the wrong song out of it; put back any song Stoney queued by hand, in its order.
- Done when: a test drives !wrongsong against a fake Spotify queue with a bot request and a hand-queued song, and the wrong song is gone while the hand-queued song stays in order; proven live on Stoney's Spotify.

## OWNER BUG 2026-10-11 — a song request search picks a wrong song

Stoney, verbatim: "we should also do a better effort on getting search terms to pick the right song, because sometimes the song is just super wrong to what was queried while searching that same term in the spotify ui gives the right match on top."

### S-SR-SEARCH-MATCH — a song request picks the song the Spotify app shows on top
- Find why the bot's pick differs from the top hit in the Spotify app for the same words, then pick the right song.
- Done when: a test with real recorded Spotify search answers for the queries that went wrong picks the expected song; proven live with the same words on Stoney's channel.

## OWNER BUG 2026-10-11 — !wrongsong says a request from last stream "already played"

Stoney, verbatim: "when someone requested a song last stream and now does !wrongsong it should not reply with that it has already played, it should reply with that the user has no songs in the queue to skip"

### S-WRONGSONG-LAST-STREAM — !wrongsong with nothing queued says there is nothing to skip
- A viewer with no queued or playing request gets "no songs in the queue to skip", even when a request of theirs played in an earlier stream.
- Done when: a test with a request that played last stream and nothing queued now gets the nothing-to-skip reply; proven live on Stoney's channel.

## OWNER BUG 2026-10-11 — the bot names a viewer with a non-Latin display name so chat does not link them

Stoney, verbatim: "i had a feeling this would cause an issue, this user is not recognized in chat because of the korean characters, this must be solved, the tts does pronounced it correctly as keira"

Seen live: the bot wrote "@케이라라"; the viewer's login is keiraravt.

### S-CHAT-MENTION-LOGIN — a chat mention links the viewer whatever their display name
- Arc's reading: Twitch links and pings an @mention only by login. When the display name differs from the login by more than letter case, chat text uses the login; TTS keeps the spoken name.
- Done when: a test renders a chat line for a viewer with display name 케이라라 and login keiraravt and gets @keiraravt, while the TTS line keeps the pronunciation; every place a display name reaches chat is counted and covered; proven live on Stoney's channel.

## OWNER BUG 2026-10-08 — the auto shoutout repeats a shoutout that was already given by hand

## OWNER REQUEST 2026-11-10 — YouTube matches Twitch: members, analytics, clips; Google verifies every scope

Owner, verbatim: "we have been aproved but we do get the unverified warning so please tell me what and
where" and "prepare all the work properly and then implement them, we need analytics and all those
features we have from twitch to match".

Counted 2026-11-10. The Google project lists 7 sensitive scopes (owner's Data Access screenshot):
`youtube.readonly`, `youtube`, `youtube.force-ssl`, `youtubepartner`, `youtube.upload`,
`youtube.channel-memberships.creator`, `yt-analytics-monetary.readonly`. The code requests 3
(`OAuthProviderRegistry.cs`, scope sets `youtube.manage` and `youtube.readonly`). Google verifies a scope
only when the demo video shows it in use, so 4 of 7 have no feature to show.

What Twitch has and YouTube lacks (read from the callers of `ITwitchSubscriptionsApi` and `ITwitchClipsApi`):
the subscriber count (dashboard home, the labels widget, the stream template helpers), the subscriber list
and the subscriber standing (Community, `TwitchStandingSnapshotBuilder`), and clip creation (`LiveOpsController`).
The Analytics page shows the bot's own numbers only; it reads nothing from a platform.

Facts from the live Google docs, read 2026-11-10:
- `members.list` and `membershipsLevels.list` need `youtube.channel-memberships.creator`, cost 2 and 1 quota
  units, and answer 400 `channelMembershipsNotEnabled` for a channel without memberships. `members.list` also
  says access must be requested from a Google or YouTube representative, so it ships with graceful degradation.
- `reports.query` (`youtubeanalytics.googleapis.com/v2/reports`) needs `youtube.readonly` plus an analytics
  scope; revenue metrics need `yt-analytics-monetary.readonly`.
- `videos.insert` accepts the `youtube` scope, so `youtube.upload` adds nothing. The Data API has no method
  that makes a clip of a live stream.
- `youtubepartner` is for content owners (networks, labels). No streamer feature uses it.

Decision proposed to the owner: remove `youtubepartner` and `youtube.upload` from the Google project, keep 5.

- **S-YT-VERIFY-FILM** The script and the text are written (`.claude/docs/design/youtube-verification-film.md`,
  6 shots, 947 characters). What is left is the owner's: remove `youtubepartner` and `youtube.upload` from the
  Google project, ask Google for access to `members.list`, run each shot once on dev, record the film and
  submit it. Done-when: Google's Data Access page shows the 5 scopes as verified. A shot that does not run as
  written is a defect in the page it shows: fix the page, then the script.

## OWNER REQUEST 2026-11-10 — the admin section authors the platform's stream content

Owner, verbatim: "i have created a new overlay widget but it does not actually finish the creation. the
code editor is still half-assed and needs more work. in the admin section i still have no way to edit
browsersource code or anything related to configurable commands and other things related to streaming
entertainment so this must be properly investigated and implemented correctly."

Counted 2026-11-10. The platform content API has 10 routes (`server/openapi/v1.json`,
`/platform/content/*`); the admin screen calls 5 (`dashboard/src/api/adminContent.ts`: list, get, create,
draft a version, retire). There are 9 content kinds (`PlatformContentKinds`: command, widget, pipeline,
code_script, event_response, timer, reward, pick_list, sound_clip). `AdminContentView.vue` edits all 9 the
same way: the kind is typed as free text and the content is one raw JSON text box. 0 of 9 kinds have an editor.

## OWNER REQUEST 2026-10-06 — the editors: CodePen goes VS Code; the pipeline editor explains itself

Owner, verbatim: "so basically the code editing is not good enough and lacks too many features. the
editor screen is still terrible and is still lacking the reliable test examples and buttons for events,
the import files throw an error when the files are clearly there. the whole thing needs to become more
like codepen goes vscode! and i think that the pipeline editor is also suffering from the lack of
features and lack of explaination. so throw in the psychology of how humans interact the best and fix
it for once and for all. no more slacking, use multiple research agents and come up with a reliable plan
to work on. i am tired of asking for the 20th time"

Benchmarks (rule research-is-a-benchmark): `benchmarks/code-editor.md`, `benchmarks/pipeline-editor.md`.
Every partial or missing row there is a slice below.

Binding UX spec: `spec/editor-ux-rules.md` (25 rules, each with a check; **R#** below). Every slice
names its rules and proves their checks. Two lanes run in parallel: **Editor** (server
`Assets/editor/*.js` + `tests/NomNomzBot.E2E.Tests/Editor`) and **Pipeline** (Compose
`PipelinesScreen.kt` / `PipelineCatalogue.kt` + server catalogue). Order inside each lane is the queue.

### Editor lane

**Runs after the S-IDE-* foundation of `code-editor-ide-audit-scope-and-plan.md` (owner request
2026-12-04: WebStorm-grade editor, full Vue + TS, script library, SDK-generated settings forms).** The
editor moves into the dashboard; the slices below are then built on that host.

Ranked first (order of `benchmarks/code-editor.md` ## Ranking), then the rest.

- **S-WIDGET-PLACE-COMPONENT** (owner 2026-12-11: "we need to have a special component in vue that handles the
  sizing and placing for the user so we don't have to do all these things by hand. this will also come in handy
  when we make the visual drag and drop editor") One Vue component in the widget SDK that places and sizes a
  widget's content on the canvas. It reads the shared placement settings (anchor, distance from the edge, the four
  margins, scale) and the declared canvas, so a custom widget wraps its content in it and gets the same
  positioning as the system widgets, with no hand-written CSS or `defineSettings` lines. The drag-and-drop editor
  later writes the same settings. Done-when: the Subathon Timer of qtkitte and the Chat Box use it with no
  placement code of their own; a test moves a widget by each setting and asserts the rendered box; the SDK type
  surface and the editor completion list it.
- **S-SUBATHON-GLOBAL** (owner 2026-12-11: "lets not yet make the subathon global yet but put it on the todo
  list"; PARKED, do not start without his go) Qtkitte's Subathon Timer widget, Subathon Command and Subathon
  Event scripts become a first-party gallery item for every channel. Kitte: "all of the subathon widgets require
  manual input and we handle everything ourselves"; she wants it marketed. Needs: the wording of every
  supporter setting says any supporter service, not Ko-fi (fixed in her copy 2026-12-11); minutes for the other
  supporter kinds (charity) and for YouTube Super Chats and memberships (not checked whether they reach the
  script); build it on S-WIDGET-PLACE-COMPONENT. Done-when: a new channel adds it from the gallery, and a test
  event of each income kind moves the clock.
- **S-WIDGET-MAX-HEIGHT** (owner 2026-12-11: "we also need a max height value on all widgets that have the
  support for the settings we currently have"; he moved and sized widgets remotely and found it frustrating, so
  the visual scene editor stays on the wish list) Every widget that has the placement settings (anchor,
  distance, margins, scale) also gets a max height. Add it once, in S-WIDGET-PLACE-COMPONENT, so each widget
  gets it without code of its own. List the widgets that have the settings today first (N of M). Done-when: a
  test sets a max height on each such widget and asserts the rendered box stops at it and the content scrolls or
  clips as the setting says.
- **S-STREAM-TOTALS-WIDGET** (owner 2026-12-11: "can the overlay show (subs 12x) (bits 100) (dono $%1.00)
  live?" and "can we add a gift badge to the overlay?") One overlay widget shows subs xN, bits N and donations
  $N.NN live, for a time slot (this stream, today, a set window), plus a gift badge. Needs a read for the totals:
  the event journal already takes `from`/`to` (`EventStoreController` journal); `GET supporters/events` has no
  time range and no totals, so add both. Live updates come from the widget events. Build it on
  S-WIDGET-PLACE-COMPONENT. Done-when: a test sub, cheer and tip each move the right number, and the numbers
  match the journal for the same window.

- **S-EDITOR-EVENT-TAB** The event sample opens in a Monaco tab (not a textarea) so a streamer edits the
  JSON with completion before firing it. R10, R11. Done-when: E2E edit in the tab, fire, and the preview
  receives the edited payload; `scripts/check-editor-inputs.py` passes.
- **S-EDITOR-TEST-CASES** Save named test cases per widget, with variables for test data (user, amount),
  and re-run one in a click; they survive reload. R2, R7. Done-when: E2E save a case, reload, run it, and
  the stored payload fires.
- **S-EDITOR-JSON-SCHEMA** The event JSON tab validates against a JSON schema built from the event types
  and marks a bad field. R10, R11. Done-when: test shows a wrong-typed field gives a marker and a valid
  sample gives zero.
- **S-EDITOR-REAL-ACTIONS** A test run really sends the widget's chat, TTS, and overlay actions to a test
  target instead of only recording them. R2, R14. Done-when: E2E widget that speaks TTS produces a real
  TTS output the test can observe.
- **S-EDITOR-FIELDS-TAB** A Fields tab defines the widget's settings (text, number, boolean, color) and
  shows the generated form, wired live into the preview. R9, R13. Done-when: E2E change a field and the
  preview reads the new `WIDGET_SETTINGS` value.
- **S-EDITOR-PREVIEW-SIZES** Preview size presets (1080p, 720p, vertical, custom) and a background
  toggle (transparent, stream frame, chroma). R13. Done-when: E2E switches presets and the iframe size
  matches; the backdrop changes.
- **S-EDITOR-REAL-SAMPLES** Every test event sample carries the exact fields Twitch sends for that event
  type. R2, R19. Done-when: a test compares each sample's fields with the Twitch event reference table
  and fails on a missing field.
- **S-EDITOR-CONSOLE-REPL** The console takes typed code in the live widget context, filters by level or
  text, and supports logpoints (log without editing code). R14, R20. Done-when: E2E type a call, see its
  result; set a logpoint and see its line.
- **S-EDITOR-RUN-TIMELINE** Each fire shows status and duration, keeps a history to re-run an earlier
  send, and lets the streamer inspect the variables of a run. R14, R21. Done-when: E2E two fires show two
  history rows with duration; re-run replays the first payload.
- **S-EDITOR-ASSETS** Upload and pick images/sounds/fonts from the editor (AssetsController exists);
  insert the URL at the cursor. R10, R13. Done-when: E2E upload → asset listed → inserted path loads in
  the preview.
- **S-EDITOR-SPLIT-VIEW** Two files open side by side in one editor. R15. Done-when: E2E open two files
  in split view and edit both.
- **S-EDITOR-CODE-NAV** Breadcrumbs, go to definition and references across files, rename and quick fix
  that work in `.vue` files too. R20. Done-when: E2E rename a symbol used in two files, including a `.vue`
  file, and both update.
- **S-EDITOR-SNIPPETS** Built-in and user snippets, and Emmet expand in HTML/CSS. R18, R20. Done-when:
  E2E type an abbreviation and the expansion appears.
- **S-EDITOR-EXTERNAL-LIBS** Add an external library by URL or npm name, shown in a dependencies panel.
  R10, R13. Done-when: E2E add a library and the widget imports it in the preview.
- **S-EDITOR-RUN-CODELENS** A Run CodeLens and a gutter run icon fire the event a handler listens for.
  R2, R20. Done-when: E2E click the lens above an `.on()` handler and the event fires.
- **S-EDITOR-EDITOR-SETTINGS** Font size, tab size, custom keyboard shortcuts, and a shortcut list for
  newcomers. R22. Done-when: E2E change font size and a shortcut, reload, and both persist; the list
  opens.
- **S-EDITOR-SHARE-FORK** Share a link to a widget, fork or duplicate one, and import and export a
  widget file. R6, R13. Done-when: E2E export then import gives an identical widget; fork makes an
  independent copy.
- **S-EDITOR-SCRIPT-TEST-PANEL** A script test run shows every output it would cause: chat lines, TTS,
  OBS calls, overlay events — each in plain words. R2, R14, R21. Done-when: E2E run of a script that
  does all four shows four labelled outputs.
- **S-EDITOR-DIRTY-AUTOSAVE** Dirty dot per tab, autosave of a draft (never lost on close/crash),
  explicit Save still makes a version. R7, R21. Done-when: E2E edit → reload → draft restored; tab
  shows the dot until saved.
- **S-EDITOR-STARTERS** A starter picker with runnable examples per framework and per common goal, for
  widgets and scripts. (A new widget is built from one starter per framework since 2026-11-10; the
  3 vanilla templates of `GET /widgets/templates` have no client call and Vue has one starter.) R1, R2,
  R18. Done-when: each starter opens, builds, and reacts to its fire-bar event with zero markers.
- **S-EDITOR-EVENT-CATALOG-VIEW** A side panel lists every event with its one-line description, sample
  payload, and an "insert handler" action. R9, R10, R20. Done-when: insert puts a typed `.on()` at the
  cursor with zero markers.
- **S-EDITOR-DIALOGS-TABS** Replace `window.prompt`/`confirm` (`editor.js:361,371,384`) with in-page
  dialogs; tabs can close; split view editor|preview is resizable. R15, R22. Done-when: E2E rename,
  delete (with confirm), close tab, and drag the splitter.
- **S-EDITOR-LAST-REAL-EVENT** "Fire the last real one": seed a sample from the event journal for this
  channel, with personal data redacted. R2, R19. Done-when: test proves redaction and that the payload
  fires.
- **S-EDITOR-VERSION-DIFF** Compare any saved version with the current text in a diff view; restore one
  file or all. R6. Done-when: E2E diff shows the change; restore brings it back.
- **S-EDITOR-SEARCH-REPLACE** Project-wide search with regex and replace; file outline. R20.
  Done-when: E2E replace across two files.
- **S-EDITOR-ELEMENT-INSPECTOR** An inspector icon in the preview: click an element and the editor opens
  the code line that made it (CodeSandbox). R13, R20. Done-when: E2E click an element and the matching
  file and line are open.
- **S-EDITOR-UX-GATES** One E2E suite that runs every rule check in `editor-ux-rules.md` against the
  editor; it runs in CI. R1–R25. Done-when: suite green; a rule without a check fails the suite.
- 🔒 **S-SDK-NPM** Publish the widget SDK types as an npm package (publishing needs the owner's yes).

### Pipeline lane

Ranked first (order of `benchmarks/pipeline-editor.md` ## Ranking), then the rest.

- **S-PIPE-TEST-STEP** Test one step alone and see what it did, before trusting the whole chain. R2, R14.
  Done-when: UI test runs a single `send_chat` step and shows its output without running the others.
- **S-PIPE-SENTENCE-SUMMARY** Every pipeline and condition reads as one plain sentence ("When someone
  follows, then say hello"), with an outline of the order the steps run in. R8, R9. Done-when: a test
  checks the sentence and the outline for a pipeline with a condition and two steps.
- **S-PIPE-BLOCK-HELP** A help panel for each block says what it does with a plain example; a reference
  list shows every variable and the text functions on them (lower, upper, length). R9, R10. Done-when: a
  test fails for any block without help text and an example.
- **S-PIPE-RECIPES-MORE** More ready-made starting recipes beyond the four that exist, covering the common
  streamer goals. R1, R18. Done-when: each recipe creates a pipeline that saves and runs a test with zero
  errors.
- **S-PIPE-TEST-CASES** Save named sample events (in the Monaco event tab, not a textarea) and pin sample
  data so later runs reuse it. R2, R7. Done-when: UI test saves a case, reloads, and runs the pipeline
  with its payload.
- **S-PIPE-SIMULATE-EVENT** One click fakes a real follow, raid, or subscription with the real Twitch
  fields and runs the pipeline. R2, R19. Done-when: test fires a simulated raid and the run record holds
  the raid fields.
- **S-PIPE-STEP-IO** Each step shows the data it got and the data it made; variables and the argument
  stack of a past run are inspectable, and a field can be mapped from a tested step's real output. R14,
  R21. Done-when: UI test shows in/out for two steps of a run and maps a field from the first's output.
- **S-PIPE-UNDO-DUPLICATE** Undo/redo, duplicate step and pipeline, drag to move or reorder (also into a
  group), copy/paste steps between pipelines. R6, R13. Done-when: UI test does each and undo restores the
  previous tree.
- **S-PIPE-PLAY-BUTTON** A Play button on every pipeline row in the list, and on the trigger in the
  editor, runs it by hand. R2, R13. Done-when: UI test clicks Play on a list row and a run record
  appears.
- **S-PIPE-DEBUG-PANEL** The run trace gets a filter by step, pause, and clear, in one panel. R14, R21.
  Done-when: UI test filters a trace to one step and pauses new lines.
- **S-PIPE-MACROS** Reusable variable expressions with arguments, defined once and used in any field.
  R9, R13. Done-when: test defines a macro with one argument and two pipelines use it.
- **S-PIPE-RUN-LOCKS** Runs of one type go one at a time by default, with cooldown scopes per group.
  R13. Done-when: test fires two runs of one type and the second waits for the first.
- **S-PIPE-SETUPS** Export chosen pipelines, events, queues and counters as one file with name,
  Markdown description, and version; import restores them. R6, R13. Done-when: test exports a setup
  with two pipelines and a counter, imports it, and all three exist.
- **S-PIPE-STEP-TOGGLE** Switch a single step off to find a fault, without deleting it. R6, R14.
  Done-when: a test shows a disabled step is skipped in a run and shown dimmed.
- **S-PIPE-RERUN** Re-run a past execution with its original data. R14. Done-when: test re-runs a stored
  execution and the new run receives the same payload.
- **S-PIPE-TRIGGER-PANEL** Several triggers on one pipeline are shown and edited in one panel. R9, R13.
  Done-when: UI test adds two triggers to one pipeline and both fire it.
- **S-PIPE-ERROR-ROUTE** Per-step error route: retry, ignore, or run a fallback step. R14. Done-when: a
  test makes a step fail and the chosen route runs.
- **S-PIPE-EDIT-ERRORS** A step with a problem shows a clear message while editing that says how to fix
  it. R8, R14. Done-when: UI test shows a fix message on a step with a missing required field.
- **S-PIPE-FOLDERS** Folders or groups to organise pipelines, plus a search for a step or pipeline. R20.
  Done-when: UI test moves a pipeline into a folder and finds a step by search.
- **S-PIPE-QUEUES** Action queues with pause and resume, and a priority item that jumps the queue. R13. Done-when: test pauses a queue, queues two
  runs, resumes, and they run in order.
- **S-PIPE-EXPORT** Export and import a pipeline as a file, and browse a community gallery of shared
  pipelines. R6, R13. Done-when: test exports then imports into an identical pipeline.
- **S-PIPE-TYPED-FIELDS** Every action type has typed hints: 110 of 110 (34 still use the raw key/value
  editor, 22 of them `music_*`). R10, R11. Done-when: a test fails for any action without hints.
- **S-PIPE-EXAMPLES** The field schema gets an `example` property; every field shows a one-line
  description and an example value; picker fields show help (`PipelinesScreen.kt:2580-2650`). R9.
  Done-when: a test fails for any field without description and example.
- **S-PIPE-INLINE-CREATE** A picker that needs a missing thing (pick list, counter, reward) can create
  it inline without leaving the editor. R13, R17. Done-when: UI test creates a pick list from inside
  `pick_from_list` and it is selected.
- **S-PIPE-UNDO-DUPLICATE** Undo/redo, duplicate step, drag to reorder, copy/paste steps between
  pipelines. R6, R13. Done-when: UI test does each and undo restores the previous tree.
- **S-PIPE-RANDOM-PERCENT** `random_branch` shows each branch as a percentage, not a raw weight. R8.
  Done-when: weights 1/3 show 25 % / 75 %.

---

<!-- parity:begin (one slice per gap in LEGACY-PARITY-LEDGER.md; scripts/check-parity-ledger.py keeps them in step) -->
## OWNER REQUEST 2026-10-04 — legacy parity (rule legacy-parity-ledger), stream-facing first

Stoney: "i am frustrated that i have to ask once more to match behavior from my old bot". Every partial or
missing row of `LEGACY-PARITY-LEDGER.md` is a slice below; the ledger row holds both file:line cites and the
exact gap. Done-when for every slice: each of its ledger rows reads matched after the fix, and each fix has
a test that failed first.

- **S-PAR-TTS-BROADCASTER-VOICE** (13 ledger rows, stream-facing) Event and lurk TTS lines speak in the broadcaster's voice like the old bot, not in the viewer's voice. First gap: (data only; tts.speak takes a speaker since 944b96c42, play_tts as since c72b8b424) set as to broadcaster on the 11 play_tts rows (PlayTtsAction.cs:131 names the channel owner for that value); in the Fight and Hug scripts call nnz.api.tts.speak(line, undefined, undefined, undefined, the broadcaster login).
- **S-PAR-TTS-PRONUNCIATION** (85 ledger rows, stream-facing) TTS says names the way the streamer set them (legacy Channel.UsernamePronunciation) on every spoken line. First gap: (data only; the code and the endpoint are on master since f9b49d604) Stoney sets his channel name pronunciation on the TTS settings card; his values are not in the repo.
- **S-PAR-CMD-BANGER** (1 ledger rows, stream-facing) !banger on every channel: skip a song already in the playlist with a snarky reply, own or auto-created playlist per channel (in progress: banger-dup + banger-builtin lanes, then the settings screen). First gap: No already-in-playlist check, so the 10-reply snark pool never fires (pool exists as Pick list "banger-already", export line 303, described there as "pending a playlist-membership check"; grep `banger-already` in server/src: no hit); succes
- **S-PAR-SHOUTOUT-TEXT** (1 ledger row, stream-facing) `!so` confirms and explains itself like the old bot. First gap: (data) no confirmation reply; legacy says "Shoutout for @X has been queued!" (Shoutout.cs:35); Stoney's so graph has no confirmation step.
- **S-PAR-EVENT-TEXTS** (4 ledger rows, stream-facing) Sub, gifted sub, anonymous gift and cheer lines match the legacy texts and TTS. First gap: (data only; as broadcaster is the broadcaster own voice since c72b8b424, PlayTtsAction.cs:131-141; cheermotes stripped in 214da6225) new pipeline for channel.subscription.gift.anonymous: send_message and play_tts, both A generous user just gifted {count} subs! Thank you!. Cheer: split the fused play_tts into the cheer-snark-message pick as broadcaster, then {message} without as; the silent cheer step gets as broadcaster.
- **S-PAR-AD-BREAKS** (3 ledger rows, stream-facing) Ad warnings before an ad, the ad-start line and the ad-ended line, plus the overlay countdown. First gap: (data only) turn on the channel.ad_break.upcoming and channel.ad_break.end responses (they ship off like the begin one).
- **S-PAR-FEATHER** (7 ledger rows, stream-facing) Lucky Feather: pause and unpause with the stream, random hold and hidden windows, steal replies, price and title changes. First gap: (data only; a pause the bot makes fires reward.paused/resumed since 2c9ec2413) Stoney's pipelines: the steal script sets a flag and schedules Feather hide (180-300 s) on the first steal only; Feather hide pauses and schedules Feather appear (300-600 s); Feather appear unpauses; stream.online/offline steps unpause/pause; wrap the steal script in continue_on_error then redemption_refund on failure (.scratch/results/scout-next6.md).
- **S-PAR-WATCH-STREAK** (5 ledger rows, stream-facing) Watch streak lines: new-record and rebuilt pools, two voices. First gap: (data) in the Watch streak response pipeline, pick watchstreak-new-record when {streak.state} is new_record and watchstreak-rebuilt when it is rebuilt, before the existing steps, with stop_on_match. Code left: the viewer's message in their own voice (one audio, S-PAR-TTS-ONE-AUDIO).
- **S-PAR-MODIVERSARY** (3 ledger rows, stream-facing) Modiversary: tiered chat line, the mod's favourite track, shoutout promotion. First gap: (data only; the shoutout step priority flag since 64a08caa8 queues the mod with raid priority) bind engagement.modiversary to a new pipeline: tier pick_from_list by {engagement.months} (lte 12, 60, 119, else), song_request_favorite, announce in the tier colour, shoutout with priority on; set_variable for the bare {months} {years} {track} {artist} the pools use.
- **S-PAR-TTS-ONE-AUDIO** (26 ledger rows, stream-facing) Multi-voice lines play as one audio with the legacy pauses (dramatic, mock, karen, watch streak, bsod). First gap: (data only; segments play as one audio since 02c190a74: play_tts segments field, and nnz.api.tts.speakSequence for scripts since 4b4595132) move the multi-voice lines to one request: Dramatic, Mock, Karen, Whisper, Scam, Slow and the BSOD script with the legacy 600/500 ms breaks, Guy intro then the viewer voice.
- **S-PAR-RAID-OUT** (2 ledger rows, stream-facing) Raid out: the !raid flow and the raid-out lines match legacy and never fire twice. First gap: (data only; new installs announce the twitch link since 8788387c9) Stoney's Raid committed response still has the old send_message step (the seeder never overwrites a built pipeline); the Raid pipeline needs delay_seconds 0 plus the 15/10/5/3/2/1 countdown, and the double-fire removed (OBS stop and RAID LIVE in one place). Owner decides on the two extra lines legacy never sent (.scratch/results/scout-next6.md).
- **S-PAR-SONG-REQUEST-RULES** (2 ledger rows, stream-facing) Song requests: 10-minute cap, per-user ban after banned songs, duplicate handling like legacy. First gap: the 10-minute cap (TRACK_TOO_LONG, refunded wording on a reward), the legacy duplicate pool and catalogue replies in the song request action landed in 80613273f; the 10-ban strike rule in e62275ebb. Left: an owner decision, legacy fulfils a duplicate reward (points kept, rewards/Song.cs:93-97) while the live pipeline refunds.
- **S-PAR-REWARD-RULES** (3 ledger rows, stream-facing) Reward refund/fulfil rules and reward change handling (price, title, cooldown, colour) like legacy. First gap: Rules now live in each pipeline, not in code. Verified pipelines: song 171 (refund on failure, else fulfil), TTS 177 (refund empty and failure, else fulfil), Lucky Feather 154 (fulfil only; no refund on script throw), Voice Swap (script thr
- **S-PAR-SHUTDOWN-WIDGET** (1 ledger rows, stream-facing) Overlays get the shutdown notice like legacy. First gap: Different mechanism: nomnomzbot tells live CHAT the bot is going away; no "ServerShutdown" widget/overlay message found (Grep `ServerShutdown\|GracefulShutdown` in server/src: 0 hits). Overlay reload on a plain restart relies on the overlay
- **S-PAR-CHAT-STORE** (2 ledger rows, not stream-facing) Chat store: a chat clear marks the stored messages deleted. First gap: Own lines are dropped. Whether a bot-typed "!so" is let through is NOT CHECKED (grep for "!so" in BotSelfEchoGuard.cs found nothing).
- **S-PAR-TOKEN-REFRESH** (1 ledger rows, not stream-facing) Token refresh timing matches legacy (equivalent today; confirm and close). First gap: Cadence is 30 min, not 1 min; threshold is "expiring within the next 30 minutes" (Infrastructure/Platform/Auth/TwitchAuthService.cs:314-317, `AddMinutes(30)`; query `ExpiresAt < threshold` :328) vs legacy "<5 min left". Wider window + slowe
- **S-PAR-RAID-SUGGEST** (1 ledger rows, not stream-facing) Ranked raid-target suggestions. First gap: scoring is streamer specific (Stoney 2026-10-05): 5defd4e62 hard-codes his legacy rules; they become per-channel rules data with neutral defaults and a dashboard editor, and his values are applied as data for his channel only. Then: raid history reader, the service (followed + live candidates, 6 h follow cache) and the endpoint. Legacy was a ranked helper (legacy RaidSuggestionService.cs:41-80), not chat-visible by itself.
- **S-PAR-CMD-AUCTION** (1 ledger rows, stream-facing) command Auction: match the legacy behaviour. First gap: (data only; the 450 cut landed in 9e886403c) in the auction pick list, replace the 1-990 price with a 50-990 price in steps of 10 using the random number range and step helper (818b5b269). Check the no-argument case: {target} is empty with no args (ChatMessageHandler.cs:1508-1514), so add set_variable target = {user.name} when {args.count} eq 0.
- **S-PAR-CMD-CONFESS** (1 ledger rows, stream-facing) command Confess: match the legacy behaviour. First gap: (data only; nnz.api.tts.listVoices since a9bb3881e, 100 max) the Confess script: listVoices(Edge, en) minus en-US-GuyNeural, picked with nnz.random.pick, like the legacy random active Edge voice.
- **S-PAR-CMD-DETECTIVE** (1 ledger rows, stream-facing) command Detective: match the legacy behaviour. First gap: (data only; target is empty with no args by design, ChatMessageHandler.cs:1637-1644, and set_variable writes ctx.Variables, SetVariableAction.cs:47) first step in the detective graph and pipeline: set_variable target = {user.name}, run only when {args.count} eq 0. The resolver looks the login up lowercased (TemplateResolver.cs:887-905).
- **S-PAR-CMD-DRAMATIC** (1 ledger rows, stream-facing) command Dramatic: match the legacy behaviour. First gap: Intro pool 20 = 20 and no-arg usage text identical; TTS-only, no chat message, same as legacy. Differences: intro voice Guy is kept, but the message is joined with ". " between 3-word chunks instead of real 600/500 ms SSML silences (script 
- **S-PAR-CMD-FIGHT** (1 ledger rows, stream-facing) command Fight: match the legacy behaviour. First gap: (data only; scripts can look up a twitch login since a9bb3881e, nnz.api.user.lookup, 3 per run) the Fight script: user.get first, then user.lookup for the stranger pool, else the fake-name pool, split like legacy. Bot names and joining all args wait on the owner.
- **S-PAR-CMD-FOLLOWAGE** (1 ledger rows, stream-facing) command Followage: match the legacy behaviour. First gap: (data only; the builtin matches legacy since 8b0d73bf0) Stoney custom followage command (stoney-channel-export.md:19) resolves first. After a full export backup, delete it through the API so the builtin answers.
- **S-PAR-CMD-HELP** (1 ledger rows, stream-facing) command Help: every built-in answers `!help <name>` with a help line, like the old bot. First gap: (data only; HelpBuiltin.cs:71-77 answers a custom command with its Description, and every built-in has a help line since 72d26bf93; songhistory is a custom command) read the 50 custom commands from the API, then set Description on each one from the legacy Help.cs lines. OWNER (optional): approve the wording.
- **S-PAR-CMD-HUG** (1 ledger rows, stream-facing) command Hug: match the legacy behaviour. First gap: (data only; nnz.api.user.lookup since a9bb3881e) the Hug script: user.get first, then user.lookup for the 20 stranger lines, else the 20 fake-name lines, like legacy.
- **S-PAR-CMD-KAREN** (1 ledger rows, stream-facing) command Karen: match the legacy behaviour. First gap: (data only; helpers landed 818b5b269, 73cb2044b) in the Karen lists use {random.number.3.47} for the count and {target.displayname} for the name, and send the chat line with the intro (Karen.cs:73, :70, :91-93).
- **S-PAR-CMD-LEADERBOARD** (1 ledger rows, stream-facing) command Leaderboard: match the legacy behaviour. First gap: Same shape: top 3 per category pushed to widget "Leaderboard" event `leaderboard.show` (legacy event `overlay.leaderboard.show`), no chat text. Data differs: legacy read DB Records for Spotify, Lurker, TTS, BSOD, LuckyFeather, CommandUsage.
- **S-PAR-CMD-MOCK** (1 ledger rows, stream-facing) command Mock: match the legacy behaviour. First gap: (data) Stoney's Mock pipeline must use {transform.mocking:{target.lastmessage.full}} and the legacy unknown-user and no-message replies.
- **S-PAR-CMD-NARRATOR** (1 ledger rows, stream-facing) command Narrator: match the legacy behaviour. First gap: (data only) {target} is empty with no argument; the bare {name}, {possessive}, {Subject}, {verb:a|b} and {presentTense} fall back to the caller (TemplateResolver.cs:592-604). Edit the narrator-lines list to the bare forms.
- **S-PAR-CMD-PLAYLIST** (1 ledger rows, stream-facing) command Playlist: match the legacy behaviour. First gap: (data) Stoney's custom playlist command still answers with the placeholder and may shadow the builtin; his banger playlist id must be set.
- **S-PAR-CMD-QUOTE** (1 ledger rows, stream-facing) command Quote: match the legacy behaviour. First gap: (data only; {target.randommessage} landed in faf591b80) in the Quote pipeline use {target.randommessage} instead of {target.lastmessage}; add a step before the line pick that sends the quote-no-quote pick when it is empty. Check which of the Quote pipeline and the builtin quote key answers !quote.
- **S-PAR-CMD-RATIO** (1 ledger rows, stream-facing) command Ratio: match the legacy behaviour. First gap: Matched: Guy TTS, chat message, same pools and sizes (15/10/10/10 + 5 tie, 3 not-found, tie when equal or loser/winner > 0.9), winner by message count, "<name>? <not found line>". Differences: usage text is sent as a plain chat message with
- **S-PAR-CMD-RECORDS** (1 ledger rows, stream-facing) command Records: match the legacy behaviour. First gap: (data only; the song-request count is live, ViewerProfileProjection.cs:104) create the records command in Stoney channel.
- **S-PAR-CMD-RIGGED** (1 ledger rows, stream-facing) command Rigged: match the legacy behaviour. First gap: (data only; contains works as a set check, ComparisonCondition.cs:74-79; {random.number.7.41} in 818b5b269; {target.displayname} in 73cb2044b) bot pool: contains left |bot|nomercybot|nomercy_bot|nomercybot_| right |{target}|. Streamer pool: left |{channel}|stoney|stoneyeagle|stoney_eagle|. Rant items: {random.number.7.41}. Target pool: {target.displayname}.
- **S-PAR-CMD-ROAST** (1 ledger rows, stream-facing) command Roast: match the legacy behaviour. First gap: (data only; stats helpers landed 5e983b5b0) the 18 roast stat lines use {target.days}, {target.messages}, {target.commands}, {target.avgperday} and {target.botpercent} (legacy Roast.cs:205-206).
- **S-PAR-CMD-SCAM** (1 ledger rows, stream-facing) command Scam: match the legacy behaviour. First gap: (data only; play_tts has a rate field, PlayTtsAction.cs) the Scam pipeline: set rate +30% on the scammer step and fill the count with {random.number.200.4900.100} in the scam lists. One clip instead of two rides on S-PAR-TTS-ONE-AUDIO.
- **S-PAR-CMD-SETPRONOUN** (1 ledger rows, stream-facing) SetPronoun (!setpronoun, broadcaster only): match the legacy behaviour. First gap: The action exists but Stoney's channel has no command that uses it, so `!setpronoun` does nothing on stream. Chat replies (usage, "Cleared pronoun override...", "Set pronouns for X to ...", "Unknown pronoun ... Available: ...", "Could not f
- **S-PAR-CMD-SKIP** (1 ledger rows, stream-facing) Skip (!skip): match the legacy behaviour. First gap: (data only; viewer and mod replies landed in 5d61277ab) set the skip slot override in Stoney channel to: I know right, Stoney song choices are always on point! Skipped to the next track.
- **S-PAR-CMD-SLOW** (1 ledger rows, stream-facing) command Slow: match the legacy behaviour. First gap: (data only; the second play_tts has no voice so it speaks as the caller, PlayTtsAction.cs:106-123; username pronunciation runs in TtsDispatchService.cs:459) merge the two play_tts steps into one play_tts with segments: intro in en-US-GuyNeural, then {args} in the caller voice, now one audio (02c190a74, 4b4595132). Then run !slow once and listen.
- **S-PAR-CMD-SONGHISTORY** (1 ledger rows, stream-facing) command SongHistory: match the legacy behaviour. First gap: (data only; {target.known} since 2a8168307) new pick list songhistory-notfound with the 3 legacy lines (SongHistory.cs:94-99) as the first step, gated on {target.known} eq false.
- **S-PAR-CMD-STATS** (1 ledger rows, stream-facing) command Stats: match the legacy behaviour. First gap: (data only; stats.viewer returns commands since 944b96c42) create the stats command bound to the Stats pipeline; in its script use nnz.api.chat.reply for usage and no-data, cut the line at 450, and show no-data only when messages and songs are both 0.
- **S-PAR-CMD-STONEYAI** (1 ledger rows, stream-facing) command StoneyAi: match the legacy behaviour. First gap: (data only; helper landed d2ec04cba) the two percents become {roll.p.60.98} and {roll.p.complement} so they sum to 100, plus the 25% tagline branch (StoneyAi.cs:62).
- **S-PAR-CMD-SUS** (1 ledger rows, stream-facing) command Sus: match the legacy behaviour. First gap: (data only; stats helpers landed 5e983b5b0) default the target to the caller, and port the 30 stat report lines with {target.botpercent}, {target.days} and {target.avgperday} (legacy Sus.cs:10-72, :128-150).
- **S-PAR-CMD-TELSELL** (1 ledger rows, stream-facing) command TelSell: match the legacy behaviour. First gap: (data only; helpers landed 818b5b269, 73cb2044b) default the target to the caller (set_variable target={user} when {args.count} eq 0), price {random.number.50.990.10}, percent {random.number.200.900.100}, count {random.number.3.24}, name {target.displayname} (TelSell.cs:40-58).
- **S-PAR-CMD-TRIAL** (1 ledger rows, stream-facing) Trial (!trial [@user]): match the legacy behaviour. First gap: (data only; helpers landed 818b5b269, 73cb2044b) default the target to the caller, count {random.number.7.41}, name {target.displayname} (Trial.cs:39-58).
- **S-PAR-CMD-WHISPER** (1 ledger rows, stream-facing) Whisper: match the legacy behaviour. First gap: (data only) the channel whisper command wins over the built-in (ChatMessageHandler.cs:262-284, WhisperBuiltin is not reserved). Left: one clip instead of two, S-PAR-TTS-ONE-AUDIO.
- **S-PAR-CMD-YELL** (1 ledger rows, stream-facing) Yell: match the legacy behaviour. First gap: the legacy intro pool is declared but never played (Yell.cs:9), so it is not a gap. Left: the overlay shows the args in caps while the voice reads normal case; needs a display text on play_tts, waiting on the owner.
- **S-PAR-RWD-BSOD** (1 ledger rows, stream-facing) reward Bsod: match the legacy behaviour. First gap: (data only, plus pauses on S-PAR-TTS-ONE-AUDIO) the live BSOD Crash script already picks a random enabled OS and voice (BSOD-Crash.ts:21-45). Add per-OS rate and pitch from Bsod.cs, the length speed-up and the synthesis-failure refund line to the script. Mic mute waits on the owner.
- **S-PAR-RWD-DJVOICE** (1 ledger rows, stream-facing) reward DjVoice: match the legacy behaviour. First gap: (data only; username pronunciation already runs, TtsDispatchService.cs:459) in the DJ Voice redemption pipeline: continue_on_error on the 3 play_tts steps, then when {last.success} eq false send DJ Voice synthesis failed. Points refunded. and refund. Compare dj-intros (8) and dj-outros (6) to the legacy lines. The 3 clips can become one segments play_tts (02c190a74).
- **S-PAR-RWD-TTS** (1 ledger rows, stream-facing) reward Tts: match the legacy behaviour. First gap: (data only; {tts.audioconnected} since 2a8168307) in the TTS message redemption pipeline: when {tts.audioconnected} eq false, pick one of the 5 legacy refund lines, send it, refund, stop; on {last.success} eq false send TTS request failed. Points refunded. before the refund.
- **S-PAR-RWD-VOICESWAP** (1 ledger rows, stream-facing) reward VoiceSwap: match the legacy behaviour. First gap: (data only; the never been here wording matches legacy, Voice-Swap.ts:72 vs VoiceSwap.cs:71) open checks only: the refund step in the Voice Swap redemption pipeline must gate on {last.success} eq false, and a live swap plus revert must show the skip-if-changed case behaves like legacy.
<!-- parity:end -->
---

## OWNER REQUEST 2026-10-02 — code editor 100% type safe, SDK reliable and easy (in progress, top of queue)

Owner: "get the code editor to be 100% type safe and ensure the SDK is reliable and easy to use and
understand" + "a ton of tests to fire so scripts can be tested on their logic and output — every OBS and
chat exposable visible from the preview window". The draft user docs live in `docs/sdk/` (one topic per
page); `docs/sdk/help/known-problems.md` is the defect list for the slices below. Fix order: the
defects first, then S-SDK-DOCS-ATLAS documents the fixed code.

- **S-YOUTUBE-NOW-PLAYING** Found by the docs fact-check 2026-10-04. `YouTubeMusicProvider` declares
  `MusicProviderCapabilities.NowPlaying` (`YouTubeMusicProvider.cs:92`) but `GetCurrentTrackAsync` always
  returns null (`:187-195`); its comment says the browser-source player relays now-playing over the
  OverlayHub, but that relay does not exist: OverlayHub has no player-report method, and `now_playing.vue`
  (:110-119, :340-342) only embeds a video from the bot's own snapshot (bot -> overlay, never back). So
  `nnz.api.music.nowPlaying()` and all 4 callers of `GetCurrentTrackAsync` (`MusicService.cs:1033` read,
  `:1807` poller publish, `:2012` lost-at-provider release, `:2100` duplicate gate) see null for YouTube, no
  `PlaybackStateChangedEvent` fires, and `SongRequestQueueReconciler.cs:56` never advances a YouTube request.
  Root cause: the playback driver for YouTube is the `ISongRequestSequencer` of `spec/music-sr.md` §3.5.2
  ("target, not built"; YouTube plays through the browser-source IFrame, track-end via `onStateChange(ENDED)`).
  Order: first a scout proves end to end on the dev box whether a YouTube song request ever plays today;
  then the §3.5.2 sequencer is built in slices. Landed: the request is handed to the open player page
  (e678957d5); the hub method `ReportYouTubePlayerState` and the per-channel state store that
  `GetCurrentTrackAsync` reads (67a473549); the now playing widget plays `youtube.play` through the IFrame
  Player API and reports PLAYING, PAUSED and ENDED via `NomNomz.reportYouTubePlayerState` (0067dbb90; checked
  by a source guard only, not yet in a browser); an ENDED report advances the queue and plays the next once
  (20e3f7ceb, tests only: it already worked); one player widget owns the audio (the last accepted reporter
  while attached, else the earliest created) and a stray report is refused (e699fe184); pause, resume, skip, seek and play once run through the owning player (aef0ec6e4:
  a skip with nothing next stops the video; play once keeps the waiting request and resumes the interrupted
  video where it was; the player's seek-until-PLAYING step is checked by a source guard only). With no `YouTube:ApiKey` a request is refused as PROVIDER_NOT_CONFIGURED, "YouTube song requests are not set
  up on this bot yet. The bot owner must add a YouTube API key." in chat, the !sr reply slot and the API
  (54e99803d). Left: the key is only an env setting (`YOUTUBE_API_KEY`); the dashboard has no place to set
  it; a dev-box browser check that a request plays and `nowPlaying` returns it.
  Done-when: a YouTube request plays in the overlay, `GetCurrentTrackAsync` returns it while it plays and null
  with no player attached, and it leaves the queue when it ends; each slice has a test that failed first.
- **S-WIDGETS-ROW-NARROW** Render check on dev 2026-10-04 (0.1.0+69e3365e7) at 1366x768: the overlay row's name
  column shrinks to one letter per line, because `WidgetsScreen.kt:754` stacks the info above the actions only at a
  Compact window; at Medium/Expanded the eight Dutch action labels claim nearly the whole row. Same pattern to check:
  PipelinesScreen tree rows and the AdminScreen flag-override row. Done-when: the layout follows the row's own width,
  the name and meta stay readable at 1366 and 1600, a UI test at that width failed first, and a screenshot on dev.
  The rows landed in `dce22dc86`. Left: the page header. `WidgetsScreen.kt:281` moves the actions under the title only
  at a Compact window, so at 1366 the Dutch "Overlay aanmaken" wraps in PageHeader's fixed trailing band.
- **S-SDK-DOCS-ATLAS** Owner 2026-10-02: the SDK docs are written with the **atlas** skill (map, scanned
  source, two reviews per page, `check_docs.py status` = DELIVERED), for streamers who know no
  programming, one topic per page. The generic drafts now in `docs/sdk/` are existing documentation to
  audit (atlas Phase 4), not the delivery. Runs after the SDK fixes above so no page documents a bug.
---

## OWNER PUNCH LIST 2026-09-10 — remaining follow-ups

- **S-STREAMDECK-OBS-ICONS** Stream Deck OBS plugin icon art — Done-when: every OBS action ships its
  own key icon in the obs manifest
- **IDEA-REACT-RUNTIME** (owner idea 2026-10-04, an idea for later, not a slice) Real React widget support:
  a vendored React runtime the overlay page loads like `/overlay/vue.js`, `react` on the dependency allowlist,
  an esbuild JSX setup that resolves `react/jsx-runtime`, and the app offering `react` again. Until then
  S-REACT-WIDGET-HONEST refuses React with `WIDGET_FRAMEWORK_UNSUPPORTED`.
---

## OWNER BUG 2026-09-04 (b) — `!sr` answers with the PREVIOUS request's track (parked)

- [ ] **S-SR-STALE** (parked) Owner saw `!sr 9 to 5` answered with the track for the preceding
  `!sr joliene`; four layers are eliminated and it does not reproduce. Done-when: on a fresh
  sighting the exact outgoing Spotify query is logged beside the message id that triggered it, and
  the cause is fixed.

## OWNER REQUEST 2026-09-04 (b) — the admin plane a SaaS owner actually operates from

Owner, verbatim: "add a slice that completely overhauls the admin dashboard and gives me every tool i could
ever need managing the saas, including the editing of system commands, widgets, pipelines and code scripts.
and i mean everything i could ever need to configure as a saas owner/admin".

> **`saas` mode is RESTRICTED** — you may not earn money with NomNomzBot: no selling it, and no paid
> hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself,
> your friends and your community is always free. Everything below is the operator surface for that
> restricted mode and must keep carrying this marker.

**Measured today (2026-09-04), not assumed.** The admin plane is **11 tabs** — Overview, Channels, Users,
System, Billing, IAM, Tenants, Audit, Spam Defaults, Providers — across 2,732 lines. Backing it: 10 admin
controllers (`AdminController`, `PlatformAdminController` with 9 routes, `PlatformIamController`,
`AdminBillingController`, `FeatureFlagAdminController`, `PlatformAnalyticsController`,
`AdminSpamDefenseController`, …).

**The structural gap, and it is the owner's exact ask.** Every piece of content the platform ships to every
tenant is seeded from **C# code**: `DefaultCommandsSeeder`, `FirstPartyWidgetCatalogueSeeder`,
`RaidFlowSeeder` / `RaidStartFlowSeeder` / `RaidCommitFlowSeeder`, `EventResponseDefaultsSeeder`,
`TtsVoiceSeeder`, `BillingTierSeeder`, `IamCatalogSeeder`, `ActionDefinitionSeeder`, `PronounSeeder`,
`ConfigSeeder` — 17 seeders in all. Per-tenant editors exist for all of it (`CommandsController`,
`WidgetsController`, `PipelinesController`, `CodeScriptsController`, `BuiltinsController`,
`TemplatesController`, `BundlesController`, `MarketplaceController`, `CatalogController`), but **nothing
edits the platform-level originals**. Changing one default command today means editing C#, building, and
deploying — the SaaS owner cannot author the product they are selling.

**Settle the spec before writing code** (house rule). Two questions decide the whole shape and neither has an
obvious answer, so they get decided FIRST, in the spec, with the reasoning written down:

1. **Propagation.** The owner edits a system command that 400 tenants already have. What happens to a tenant
   who renamed it? Who edited its response? Who deleted it? The existing seeder principle — *adopt an empty
   stub, never overwrite built content, never match on name alone* — is the starting point, but "the owner
   fixed a broken default and wants it to actually reach people" is a real need that principle refuses. The
   answer is probably per-edit (`publish as new` / `update in place where untouched` / `force`), and it must
   be visible in the UI before the owner commits, per the standing rule that consequences are shown.
2. **Seed vs template vs live.** Is platform content a row the seeder writes, a template tenants instantiate,
   or a live reference tenants point at? This decides whether an owner edit is a migration, a fan-out job, or
   nothing at all. Pick one and say why the other two lose.

Spec settled in `spec/platform-admin.md` (`93289b10`): propagation = per-publish mode with a counted
blast-radius preview; platform content is a TEMPLATE tenants instantiate. S-ADMIN-2 splits by content
kind on that spine: **2a** spine + system commands CLOSED (`78f816eb`), **2b** the admin surface for
them CLOSED (`6b342371`), **2c** widget kind on the spine CLOSED (`debe2e42`). Remaining: **2c-b** make
the widget publish actually reach a viewer, **2d** system pipelines, **2e** code scripts — each reusing
the real tenant-side editor, never a second worse one.

**S-ADMIN-2c-c CLOSED (`b2111281`).** The Content tab now authors the widget kind — editable Vue
source, settings schema and event subscriptions — and a publish job with failed tenant rebuilds
renders a visible failure line naming the count instead of leaving `RebuildFailedWidgetIds` unread.
No backend change was needed: `payloadJson` already carries source/settings/subscriptions end to end
and `WidgetContentPayload.TryParse` validates it server-side at publish. Verified independently, and
the failure-surface test asserts the rendered count string, so it fails if the field is dropped.

2a shipped the entities, BOTH migration sets (proven on a POPULATED database via `migration-check.ps1`,
not an empty one), the publish engine and `PlatformContentController`'s 9 routes. Two guards it added
beyond the brief and worth keeping: a force publish without a justification is REJECTED, and a publish
carrying a stale preview count fails closed rather than fanning out against numbers the owner never saw.

**S-ADMIN-2 CLOSED — the owner's explicit ask is delivered.** All four content kinds are authored at
platform level on one spine, each reusing the REAL tenant editor rather than a second worse one:
system commands (`78f816eb`/`6b342371`), first-party widgets (`debe2e42`/`b2111281`), system pipelines
through the shared tree editor (`84e6c9be`/`8010cda2`), and sandboxed code scripts through the shared
project editor (`ddbf75bf`). Every kind: a counted blast-radius preview, a stale count failing closed,
a force publish rejected without a justification, and propagation proven as per-tenant STATE —
untouched receives, customised is never overwritten, deleted is never resurrected.
`Publish_PlatformPublishedScript_RunsUnderTheSameSandboxLimit_AsATenantAuthoredScript` hits the real
Jint statement-limit wall identically for a platform-published and a tenant-authored script, so
publishing from the platform grants no wider powers. The Content tab's kind header now names each
row's actual kind instead of always saying "Command".

**CLOSED (`f04bf82c`).** The widget kind now opens its Vue source through the same `ProjectEditorIO`
overlay (entry `index.vue`, language `vue`), so all four content kinds author through the real tenant
editor. Settings schema and event subscriptions were asserted to still round-trip beside it — a silent
regression there would have broken widget publishing.

**S-ADMIN-4a CLOSED (`d191bc3e`, label + contract follow-up `365392eb`).** Tiers and prices are
authored from the admin plane: the edit persists and writes an audit entry, the blast-radius preview
returns the real counted number of tenants on the tier, and an apply carrying a stale confirmed count
fails closed rather than fanning out against numbers the owner never saw — three Api.Tests, plus
`AdminBillingTierEditorRenderTest` green on the module.

**S-ADMIN-4b CLOSED (`b36f42b3`), verified.** Comps and per-tenant entitlement grants, with both
migration sets and the snapshot regenerated through the script. The grant is proven to be read by the
REAL gate, not a parallel path: `RequireTierAction` calls `IBillingTierService.IsTierAtLeastAsync`,
which is the exact method the test drives on a real `BillingTierService` — false before the grant,
true after — and the expiry test asserts the capability is DENIED once expired, not merely that a
field was read. The admin surface renders reason and expiry and shows the counted blast radius before
the issue button enables.
**S-ADMIN-4c CLOSED (`e0e766be`).** Invoices list with their real shape and ordering, refunds record
the refunded amount and audit the actor with a second refund of the same invoice REJECTED rather than
double-paying, and dunning is derived through one shared `Invoice.ResolveDunningStatus` — the same
path the rest of the system reads, not a decorative badge. Both migration sets; snapshot regenerated
through the script; the tab shows the counted amount before the destructive button commits.

**Format-string trap found and fixed (`18c514de`).** `admin_tier_price` spelled the minor units
`%2$02d`, which reads correct and is not: compose-resources ignores width and flag specifiers on a
POSITIONAL argument, so a price of 10.05 rendered as 10.5 and had shipped that way since the tier
editor landed. Nothing rendered that string in a test. Padding now happens in Kotlin, and a test
asserts the rendered text — reverting the fix makes it fail. Both string tables swept: the only other
positional flag is `%4$+d` in `games_history_row`, which no call site uses.
**S-ADMIN-5 CLOSED (`2bfad340`).** Per-tenant and per-cohort flags, a staged percentage rollout and
per-integration kill switches — all proven by enforcement, not persistence: a kill switch disables
only the killed tenant, a tenant lands on the same side of a partial rollout every time, a 30%
rollout admits 25–35% of 5000 tenants, and an evaluation failure degrades to disabled instead of
throwing. The tab renders cohort percentage and per-tenant override state, shows the counted blast
radius before a kill switch commits, and a cancelled confirm leaves the flag untouched.
**S-ADMIN-6a CLOSED (`e8edf91a`, follow-ups `5691cb4c`).** Per-tenant EventSub subscription health read
from the REAL registry — a test with two tenants, one revoked, distinguishes them and the output moves
when the underlying subscription state moves — and an outbound webhook delivery log whose replay
performs a genuine new send, appends a NEW attempt row leaving the original intact, audits the actor,
and is REJECTED when the endpoint has since been deleted or disabled.

Two defects it exposed, both fixed rather than filed: the tenant-facing `RetryDeliveryAsync` still did
`delivery.Attempt++` and re-sent the same row, overwriting the failed status and response code the
operator was looking at when they pressed retry — it now delegates to the same append-only replay, so
there is one rule and not two; and `EntitlementGrant` (added in `b36f42b3`) was never classified into a
blast-radius category, which left `ChannelBlastRadiusSourcesCompletenessTests` red on master and would
have silently dropped that table from the count shown before a channel delete.

**S-ADMIN-6b CLOSED (`ceb9b7c4`), verified.** Background job queue with retry, and per-tenant usage.
Built on `ScheduledPipelineTask` — the real persisted dispatch primitive already swept by
`ScheduledPipelineExpiryService` — rather than inventing a parallel queue, because the codebase has no
generic background-job entity. Retry appends a new attempt and leaves the original failed one readable
(the bug shape fixed for webhooks in `5691cb4c`, proven catchable here), and is REJECTED when the job
already succeeded or its target pipeline is gone.

**It deliberately shows no cost figure, and that is the correct answer, not a gap in the slice.**
Per-tenant usage reports real measured quantities from `UsageRecord` + `TtsUsageRecord` with the period
stated. There is no per-unit price table anywhere in the codebase, so any currency number would have
been fabricated — which the never-show-unmeasured-state law forbids.

**S-ADMIN-4d CLOSED (`97a25e60`) — S-ADMIN is now complete, 2 through 9.** The owner authors a
priced-unit catalogue (integer minor units + explicit currency + a batch size, so a real
sub-minor-unit rate prices exactly in integers). It ships EMPTY on purpose: a unit with no row is
UNPRICED, and unpriced is not zero — usage still reports the measured quantity, reports cost only for
priced units, and NAMES the unpriced ones. The render test asserts BOTH unpriced lines say so, so
neither can quietly fall back to a zero. Repricing is deliberately not retroactive: cost is computed
live against the current rate, because this is an operator cost view, not an invoice ledger — chosen
and asserted rather than left implicit. Both migration sets; snapshot regenerated from a running API
(604 paths); Infrastructure 5170, Api 935, jvmTest and wasm green.

**S-ADMIN-6c CLOSED (`a785f8ce`) — S-ADMIN-6 is complete.** Error budget computed from real delivery
outcomes (it MOVES when the underlying records move) and scoped per-tenant, matching the
`GetTenantUsageAsync` precedent: a 2am tool exists to find WHICH tenant's integration is broken, so one
blended platform number would defeat its purpose. Event-store replay re-applies matched `EventJournal`
rows through each projection's own real `ApplyAsync` — the live driver's per-projection fold, not a
second engine — with a counted preview scoped to the projection's subscribed types, a stale count
failing closed and applying nothing, and an audit row naming operator, scope and count. Replay is
**idempotent** rather than append-only: `IProjection.ApplyAsync` is contractually an upsert keyed on
`EventId`, so a second identical run re-applies the same upserts instead of doubling state.
**S-ADMIN-7 CLOSED — 7a `0c6d017f`, 7b `922073d7`, both verified.** Cross-tenant person search and a
person view of real state (roles, standings, trust, entitlements, connections, each labelled with the
tenant it belongs to), plus history replayed from the real event journal. Gated on the new
`user:support:view` key threaded through all five places a key lives; every lookup requires a
justification and is audited naming operator and subject — denials audited too, and proven to read no
subject data.

The tests were checked for teeth, not just for green: the two-tenant history test asserts
EventType/BroadcasterId/ChannelName per index in a fixed newest-first order (it fails on a swap or a
reversed order) and seeds a THIRD person's event to prove no cross-person leak; the refusal test
asserts `FORBIDDEN` plus a real Denied audit row, so it would not pass against an endpoint that merely
returned an empty list; a fact the system does not hold renders absent, never as a zero row. The
shared `AuthTestContext` change was inspected separately because a loosened harness can manufacture
green: it only maps the previously-ignored `EventJournal` DbSet to its real production configuration —
strictly additive — and the full 5119-test suite across ~150 files sharing that context stayed green.
**S-ADMIN-8a CLOSED (`d1a9b897`).** Cross-tenant abuse signals computed from real recorded detections
(the aggregate names the right actor, tenants and detections, and an unrelated actor is excluded), and
a review queue for the platform's automatic calls where an overturn calls the real unban FIRST and
only then marks and audits — with a failed reversal leaving the detection untouched, so "marked
overturned but still banned" is impossible.

**It exposed a defect class with three members, all now fixed.** A reversal that stamps a row without
performing the undo is the never-show-unenforced-state law broken on a user-facing path:
1. platform review queue — correct by construction (`d1a9b897`);
2. per-channel `SpamDefenseService.OverturnDetectionAsync` — stamped `OverturnedAt` and never unbanned,
   so a moderator's overturn left the viewer banned. Fixed `5e2d68e0`, proven red-first;
3. `SpamCorrelationService` campaign de-qualification — stamped `ReversedAt` while its only consumer
   merely LOGGED `AccountsToRestore`, so a whole false-positive cohort stayed actioned. Fixed
   `20694769`: every account is attempted, but `ReversedAt` is written only when all were restored; a
   partial restore keeps `ReversedAt` null and persists `RestoredAccountCount` +
   `RestorationFailedAccountIds` so the shortfall is data, never silence.
The rest of the class was traced, not assumed: `AgeConsentService`, `LiveGameEngine`, `LiveGameRunner`,
`ModerationQueueService`, `ViewerReportService` and `TrustSafetyReviewService` all stamp only after
their real action. Search: `ReversedAt =|OverturnedAt =|ConfirmedAt =|ResolvedAt =` then trace consumers.

**S-ADMIN-8b CLOSED (`5e227dea`), verified against its safety properties, not just its tests.**
Network-wide blocks ship with: a counted preview naming the real tenants; an apply carrying a STALE
count failing closed with zero bans issued and zero rows written (verified — a refusal that had
already fanned out half the bans is the dangerous case); enforcement in `RoleResolver.HasCapabilityAsync`
itself, so the block is consulted on the real production path in a tenant the actor was never
individually blocked in, not merely visible to the admin surface; a lift that unbans every tenant the
apply touched and, on a failing leg, leaves `Status` non-Lifted with `LiftedAt` null and the failed
tenant named, still enforced; a required justification; and ownership proven in BOTH directions —
platform-super-admin is explicitly excluded, only the narrow named role grants it.
The two blast-radius edits were checked separately: the `RoleResolver` diff is a strict early
deny-return that cannot widen any permission, and all 52 fake-DbContext edits are additive
`NetworkBlocks` stubs, not assertions bent to pass.

Cross-INSTANCE signature sharing stays blocked (needs a NoMercy service that does not exist).

**S-MOD-REVERSAL-VISIBLE CLOSED (`b165fe50`).** A campaign's reversal outcome is now legible: three
states render distinguishably — "Reversal incomplete - N accounts still actioned", "Undone: <reason>",
and nothing when never reversed — so a partially-restored cohort can no longer look clean.
**S-ADMIN-9 CLOSED (`cdca15cf`).** The plane had grown to 18 surfaces; it is now five job groups —
**Live** (Overview, EventSub health, Webhook deliveries, Job queue, Usage, Audit) · **Who** (Channels,
Users, Tenants, Support) · **Money** (Billing) · **Risk** (Spam defence defaults, Trust & safety) ·
**Setup** (System, Feature flags, Providers, Content, IAM). Rejected: keeping the flat strip on
`TabsList`'s horizontal-scroll fallback (that hides overflow rather than organising it), and grouping
by backend module (mirrors implementation boundaries, not the operator's question).

Proven structurally rather than by inspection: `every_admin_tab_is_reachable_through_its_own_group`
walks `AdminTab.entries` by reflection and fails BY NAME if a surface has no reachability marker, so a
regrouping cannot quietly drop a tab; `the_job_group_strip_fits_a_390dp_phone_width_without_scrolling`
measures real rendered node positions; `support_and_trust_safety_stay_hidden_when_their_clients_are_not
_wired` proves the availability gate survived the move.

It also removed a latent bug: the old flat strip appended Support and Trust & Safety at fixed indices
16/17, which would have MISDISPATCHED had only one of the two clients ever been wired. The per-tab
enum identity makes that unrepresentable.

**Bar for the whole slice, non-negotiable:** every control does the real thing against the real backend and
is verified on the rendered client; no read-only panels pretending to be tools; no fabricated numbers; every
destructive or cross-tenant action shows its blast radius before it runs and lands in the audit log.

---

## AT A GLANCE — what is open, in one screen

Read this block first. It is the only summary; everything below is detail.

### S-SPAM — Sery-parity spam defence (owner 2026-09-03: "get the bot to behave like Sery bot")

Spam defence (`spec/spam-defense.md`) is built for L0–L5, the signature store and the dashboard surfaces. Open:

- [ ] **S-SPAM-NETWORK** Signature subscribe/contribute across instances. **BLOCKED, not deferred:**
      it needs a signature service at NoMercy that does not exist, and nothing in this repo can start
      it. The local corpus — store, quarantine, corroboration, curated-skips-quarantine, withdrawal,
      contribution eligibility — is built and is what makes corpus-match and near-duplicate able to
      fire at all.
- [ ] **S-SPAM-LOCKDOWN-WIRE** raid/burst trigger → LockdownWindow → platform chat controls →
  restore on expiry. Done-when: a test hate-raid tightens and later restores the platform rules.
  Also wires JoinBurstFactor (it triggers the lockdown).
- [ ] **S-SAFETY-ROOM-MODES** lockdown room controls are Twitch-only. Done-when: slow, followers-only,
  members-only and blocked terms act on YouTube and Kick where their APIs offer them (lockdown
  capability map), and on X Live once it is a platform. Extended by S-MOD-LOCKDOWN-MULTI (2026-10-10
  research): the lockdown folder holds only the Twitch adapter (`TwitchLockdownAdapter.cs:56-59`). Kick has
  no chat-mode API; YouTube can only report members-only start and end and has no call to set slow or
  emote-only mode; X Live has no chat-moderation API (re-read the X docs before each release). The
  lockdown must say plainly, per platform, what it can and cannot lock. It also does not touch alerts,
  speech or overlay chat (`Lockdown.cs:20-42`); add those three as lockdown controls, because a hate raid
  keeps speaking names while chat is locked. Done-when (added): a test lockdown on a Kick channel and on a
  YouTube channel reports each control as applied or as "not available on this platform" with the reason,
  and a test lockdown holds queued alerts and speech.
- [ ] **S-SAFETY-MONITOR** the streamer is never told when protection is not running. Done-when: one
  "Protection status" surface (and an actionable-error inbox entry) shows, live from hub pushes: bot
  lost moderator status (today a Debug log, `BotLifecycleService.cs:381`), spam defence still in dry
  run or observation, a platform where automatic action is not available, EventSub moderation topics
  not subscribed, a failed platform moderation call (today Kick/YouTube failures are void + log only).
- [ ] **S-FILTER-LINKPOLICY** `ChatFilter.LinkPolicyJson` is stored and never read; the LinkPolicy kind
  and `ExemptMinRoleLevel` have no dashboard control. Done-when: the link policy (allowed domains,
  bare-domain matching) is applied and editable.
- [ ] **S-MASSBAN-RETRY** `ProcessedAt` is stamped before the ban call (`MassBanExecutor.cs:141`), so a
  429/5xx target is never retried and failures are log-only. Done-when: transient failures retry with
  backoff, the result (banned / failed with reason) is shown to the streamer.
- [ ] **S-SHAREDBAN-FEDERATE-OUT** shared bans are not published outward. Done-when: a ban in a
  publishing channel reaches every subscribed channel and the subscriber sees who published it.
- [ ] **S-NETBLOCK-LEGS** a network block records no failed apply legs (`NetworkBlockService.cs:147-157`),
  retries a failed leg on every chat message with no backoff (`NetworkBlockEnforcementService.cs:34-96`),
  tells no streamer, and queries an unindexed `TargetTwitchUserId` on every chat message (`:39-40`,
  `NetworkBlockConfiguration.cs:20`). Done-when: failed legs are stored per channel and shown, retries
  back off, the target column is indexed and blocks are cached, and the affected streamer sees the ban.
- [ ] **S-NETBLOCK-REACH** a blocked actor is enforced only on chat and on channel onboarding; a follow,
  raid or other event from the actor does nothing. Also: the block is saved Active before fan-out
  (`NetworkBlockService.cs:130-131`), and a lift unbans every leg (`:215`) — verify it never lifts a ban
  the streamer placed separately (same class as S-SPAM-CAMPAIGN-REVERSAL-OWN).
- [ ] **S-RAID-VET** an incoming raid does nothing protective. The only handlers alert, pay currency
  and broadcast (`RaidEventHandler.cs:21`, `EngagementEarningHandler.cs:35`, `RaidBroadcastHandler.cs:22`);
  `RaidEvent` carries only the raider id, name and viewer count. Done-when: on an incoming raid the
  moderators see a raider card (account age, earlier raids here, whether the raider is banned,
  blocked or network-blocked here, size versus the raider's own usual audience), a channel setting
  can hold a raid from an unknown or banned raider in a lockdown (feeds S-SPAM-LOCKDOWN-WIRE), and a
  test raid from a banned channel triggers it while a known friend's raid does not.
- [ ] **S-SUSPICIOUS-USERS** Twitch's suspicious-user signals are dropped. `SuspiciousUserMessageEvent`
  and `SuspiciousUserUpdatedEvent` are translated but no handler consumes them. Done-when: a restricted
  or monitored user is marked in chat and in the viewer card, their messages show in the moderation
  queue, the trust ladder treats a restricted user as untrusted, and a mod's change on Twitch shows live.
---

## BLOCKED ON THE OWNER — cannot be solved from this side

These are not "not done"; they are done-as-far-as-code-can-go and need a real-world action or a call
only Stoney can make. Do not burn agent time trying to work around them.

1. **Discord live-role setup.** The owner's physical steps now live in `DEPLOY.md` ("Discord
   live-role setup checklist").
2. **End-to-end Discord verification is impossible from here.** Unit tests prove the add/remove-role
   call is made with the right arguments against a FAKE handler. They can never prove Discord
   accepted it, that the token is valid, that the hierarchy is right, or that the resolved member is
   really him.
3. 🔒 **S-BUDGETS** classifies *registering a command* as near-free -> abuse floor, not a paid
   ceiling, per his own stated reason (recover real cost, never manufacture upsell). He cited
   commands as an example of a tier limit, so he may want to overrule. Files/TTS/CPU/bandwidth are
   cost-driving either way.
4. 🔒 **S-OWN21** Spotify/YouTube `!sr` needs "message replacement for its og widget body" (owner's
   words). Code tracing found the chain wired end to end (`SongRequestBuiltin` → `MusicService` →
   `SongRequestQueueChangedEvent` → `SrQueueBroadcastHandler` → the `sr_queue` overlay event;
   `now_playing.vue` renders the live track from its own `now_playing` event) and no bug. Done-when:
   the owner names which widget/body was stale (a screenshot of the wrong content) and it is fixed
   or confirmed correct.

---

## OWNER OBSERVATIONS 2026-08-29 — fold in at the right stage, do not jump on them

Live observations from using the bot, given as a batch with the instruction to slot each into
its natural phase rather than working them immediately. Each gets its own slice id (`S-OBS-*`) so they
survive independently as the queue is worked top to bottom.

- **S-OBS-01** stale-then-fresh flash on every page other than Home — a page loads cached data
  first, then the real server response replaces it a moment later, showing wrong data briefly before
  the correct data appears. Done-when: either the cache is never shown when a fresher fetch is
  already in flight, or the UI clearly marks cached data as loading/stale until the real response
  lands — no silent wrong-then-right flash.
- **S-OBS-03** no single place for server errors — errors need to surface both (a) in one consistent
  place (top-of-page banner or snackbar) AND (b) inline at the exact control/location that caused them.
  Done-when: every server error the dashboard receives does both, consistently, everywhere.
  UF·X1: The one consistent place is the FeedbackHost toast: an error toast stays until dismissed and
  carries Retry when a retry makes sense (S-UF-X1a); the toast text and the inline text come from the
  same S-UF-X4b error map; progress shows only in the control that was used, never a full-page spinner
  for a single action.
- **S-OBS-07** media page's `!media <url>` command works but the resulting media has no click-to-open
  popup, no on-page player, and no overlay-widget playback — it's captured but never actually watchable
  from the dashboard. Done-when: a `!media` result can be opened/played from the dashboard or an overlay.

---

## FUTURE INITIATIVE — global "system widget" architecture (NOT NOW, needs a dedicated co-working session)

Owner, 2026-08-29, explicit: "this is not now, this is when the time is right and the system is stable
to start working on this." Do not dispatch any slice against this until the owner opens that session.
Recorded here so it isn't lost, and so a future session picks the shape up as design context, not a
cold start.

**The shape of the ask:** some widgets are not per-consumer clone-and-customize instances (the current
model — code editor + clone feature per widget) — they are **system widgets**: one global thing the
admin (NoMercy Labs) authors and maintains centrally, and every consumer just picks CONFIGURATION for
it (a/b/c/d-style choices — e.g. corner position: top-left/top-right/bottom-left/bottom-right; a theme
choice) rather than getting their own editable copy. Two named examples:
- **TTS audio widget** — currently presumably has its own widget-clone flow; should instead be a fixed
  system widget whose URL + "open in popup" button live directly on the TTS settings page (no separate
  widget-gallery entry to browse/clone).
- **YouTube widget** — same pattern, same reasoning.
- **Chat overlay widget** — instead of many separate system-provided chat-overlay widget variants
  (one clone per look), this should be ONE system widget with a proper config system (position, theme,
  and whatever else) so a consumer picks from options rather than the admin needing to publish N
  near-duplicate widgets for each visual variant.

**Where this plugs in:** the owner frames this as belonging with the admin side of the code-scripts/
widget-editor system (S-CODE-EDITOR family, closed this session) — an "admin manages/edits the GLOBAL
widgets every consumer uses; the consumer only gets exposed config options" split, as opposed to today's
model where every widget is a per-consumer editable clone. This is a genuine two-tier authoring model
(admin-authored system widgets vs consumer-authored custom widgets) that doesn't exist yet.

**Design continuity:** there's prior Claude Design work on this — a "Chat Widget" design file at
`https://claude.ai/design/p/12517363-1a76-423c-8b05-9ed80f3e353c?file=Chat+Widget.dc.html` — pick that
up as the starting point rather than designing from zero; the owner said it "needs to be improved
first," i.e. it's a draft, not a finished spec.

**How the owner wants this session to run, verbatim intent:** "I want to do a proper co-working session
with you at that point where you ask me the ears off my head like a kid so we can make this awesome."
This means: when this is picked up, load `superpowers:brainstorming` first and interview the owner
thoroughly (scope, the exact config taxonomy per widget type, how admin-authored vs consumer-authored
widgets coexist in the data model, migration path for existing per-consumer widget clones) BEFORE
writing any spec or code — do not jump straight to a design doc or implementation plan.

**Business context**: this would give the owner's designer (aaoa-dev, who makes free stream-overlay
widgets) a real place to contribute polished system widgets that every consumer benefits from, rather
than each consumer needing their own clone-and-customize pass.

---

## Phase 0 — truth and safety

- **S-JWT-HANDLER** replace `JwtSecurityTokenHandler` with `JsonWebTokenHandler` in
  `JwtTokenService`, `ImpersonationSessionService` and `ImpersonationTokenMinter`. Done-when: no
  `JwtSecurityTokenHandler` remains under `server/src`, and the `JwtTokenServiceTests` (tampered,
  expired and wrong-algorithm tokens rejected) and the act-as identity-swap tests pass unchanged.
- **S-UF-F4a** [fix] The streamer sign-in forces account choice, and a bot sign-in that returns the streamer
  account is refused.
  Today `AuthService.cs:173` builds the streamer authorize URL with `force_verify` off. When a browser is
  logged into Twitch as the bot, Twitch silently signs the bot in as the "streamer" and creates a channel for
  it. Change: the streamer URL carries `force_verify=true`. `HandleTwitchChannelBotCallbackAsync`, the
  channel-bot device poll and the setup bot path refuse a returned account whose id equals the channel's
  `TwitchChannelId`, with code `BOT_IS_STREAMER` and the message "That's your streamer account. Sign in with
  the bot's account instead." Both the auth result and `BotStatusDto` carry the returned login and display
  name, so the client can confirm the account.
  Files: server `Identity/AuthService.cs`, `BotStatusDto`, `openapi/v1.json`.
  Depends: none.
  Done-when: Infrastructure tests assert the streamer URL contains `force_verify=true`. A bot callback that
  resolves to the owner's Twitch id returns `BOT_IS_STREAMER` and writes no `BotAccount`, connection or
  `ChannelBotAuthorization` row.

## Phase 1 — runtime stability

- **S-CONDUIT-LIVE** the dev box runs conduit mode (`EVENTSUB_CONDUITS_ENABLED=true`). Left: (1) a switchover
  with event traffic shows every event exactly once (event journal by EventSub message id); (2) make
  `EventSub:Conduits:Enabled` default-on or remove the flag. Done-when: both hold.
- **S-CMP-A11Y-DIALOG** after any Dialog/Popup closes, the web accessibility tree keeps only the closed
  layer's nodes until a reload (upstream CMP-9368, fixed in compose-multiplatform-core #3298, first shipped
  in 1.13.0-alpha01; we run CMP 1.9.0 on Kotlin 2.2.21). Blocked on CMP 1.13.0 stable. Then upgrade CMP and
  Kotlin (2.3.20+ is required for Wasm since CMP 1.11). Done-when: closing a ConfirmDialog, a Popover and a
  DropdownMenu leaves the page's full a11y tree in `body.shadowRoot`, checked live.

## Phase 2 — existing platforms made to work (Kick / YouTube are shipped features that are broken) — only the spine pieces these fixes REQUIRE

- **S-UF-M5d** [fix] Moderation calls carry the platform of the line they came from.
  Today chat moderation sends only a Twitch user id (`ChatApi.kt:52-67`, `BanUserRequest`), so acting on a
  Kick or YouTube line targets a Twitch account with that id. Build: ban, timeout, delete, warn and report
  send `provider` from the line (`ChatMessage.provider`). The server routes each action to that
  platform's moderation API, or refuses with a clear error when the platform does not support it, never
  falling back to Twitch.
  Files: `ChatApi.kt`, `MultiChatController.kt`, `ChatController.kt`, `BanUserRequest`,
  `PerformModerationActionRequest`, `ModerationService`. Depends: none.
  Done-when: an API test bans from a `provider=kick` line and asserts the Kick moderation client was called
  and the Twitch client was not. A platform with no ban API returns a named refusal.


## Phase 3 — form infrastructure (stabilizes existing authoring; every 'raw text box' finding rides on it)

- **S043** "All helpers" dialog — wired into every free-text template field that exists: commands,
  event responses, timers, chat triggers, Discord, pipelines, and the rewards `Response` field.
  Giveaways still has no announcement-text field to wire into — front or back — so that half is not
  a wiring task but the separate feature filed as W·§8 i7 (see S065-remaining). Done-when: the
  giveaway announcement field exists and opens the All-helpers dialog.
- **S-UF-A1a** [fix] Every authoring editor stays open until the server answers and keeps its input on failure.
  Today the seven editors (Commands, Event Responses, Alerts, Chat Triggers, Timers, Random Responses, Quotes)
  null their open state before the write runs (`CommandsScreen.kt:340-345` and the six siblings listed in
  the spec block), so a 4xx/5xx throws the typed form away. Build one shared editor-submit contract in
  `core/designsystem`: one filled primary bottom right reading "Create <noun>" / "Save changes"; while the
  write runs the button shows a spinner and the form is read-only; on success the dialog closes and a toast
  names the item ("Command !socials created"); on failure the dialog stays open, input intact, the error sits
  above the button with **Try again**; a disabled primary shows one muted line naming what is missing ("Add a
  name and a response to create this command."); field errors appear only after the field loses focus
  (`CommandsScreen.kt:859` today). Controllers return the write result instead of fire-and-forget. Alerts
  gains its missing success toast (`AlertsController.kt:182-188`).
  Files: `core/designsystem/component/` (editor footer), the seven `feature/*/ui/*Screen.kt` dialogs and their
  controllers, strings (en + nl).
  Depends: none.
  Done-when: a jvmTest per editor with a fake API that fails the save asserts the dialog is still composed,
  every field still holds the typed value and the error line is shown; the same test with a succeeding API
  asserts the dialog closed and one success feedback was emitted (Alerts included).
- **S-UF-A1b** [fix] Leaving a changed editor asks first; an unchanged one closes silently.
  Today a scrim click, Escape or Back dismisses every editor (`Dialog.kt:74,87` default true) and nothing
  tracks changes. Each editor compares its fields to the values it opened with; on a changed form, a scrim
  click, Escape, browser Back or a sidebar navigation opens "Discard your changes to !socials?" with **Keep
  editing** (primary) and **Discard**. The nav guard is a shell-level hook the router consults, so the
  pipeline editor (S-UF-A7a) reuses it.
  Files: `core/designsystem/component/Dialog.kt` (dirty-aware dismiss), shell navigation guard, the seven
  editors, strings.
  Depends: S-UF-A1a.
  Done-when: a jvmTest per editor: scrim click on a changed form shows the discard prompt and the form stays;
  **Discard** closes it; a scrim click on an unchanged form closes with no prompt; a sidebar click on a
  changed form keeps the route until **Discard**.
- **S-UF-X1a** [fix] The toast gets an action slot: Undo on success (10 s) and Retry on errors that can be retried.
  Today `FeedbackMessage(kind, label, formatArgs)` (`FeedbackMessage.kt:38-42`) cannot carry an action and every
  success dwells 4 s (`FeedbackHost.kt:49`). Build: `FeedbackMessage.action: FeedbackAction?` (label resource +
  suspend handler); a success with an action dwells 10 s, without 4 s; an error stays until dismissed and shows
  Retry when the emitter passes one; the action button runs once and the toast shows the action's own
  outcome. First adopters: Integrations connect/disconnect failures get Retry (`IntegrationsController.kt:658-661`);
  S-UF-X2a's Undo rides on it.
  Files: `app/core/feedback/FeedbackMessage.kt`, `FeedbackController.kt`, `FeedbackHost.kt`,
  `core/designsystem/component/Toast.kt`. Depends: none.
  Done-when: jvmTests with a fake clock assert a 10 s dwell with an action and 4 s without, that Retry re-invokes
  the failed call exactly once, and that a second click is ignored while it runs.
- **S-UF-X1b** [fix] A shared submit pattern keeps a dialog open until the server answers.
  Today Home's dialogs set `show…Dialog = false` before launching the call (`HomeScreen.kt:522-583`) and Roles
  clears its target first (`RolesScreen.kt:343-392`), so a failure loses the input. Build: one
  `rememberSubmission` helper: the confirm button shows its own spinner and disables, the dialog stays open, success
  closes it, failure keeps typed input and shows the error inline in the dialog (copy from S-UF-X4b). First adopters:
  Home title, prediction, raid, commercial, resolve dialogs and the Roles permit/revoke/override dialogs.
  Files: `core/designsystem/component/Dialog.kt` (helper), `HomeScreen.kt`, `RolesScreen.kt`. Depends: none.
  Done-when: a jvmTest per adopter fails the fake call and asserts the dialog is still open with the typed values
  and an inline error; a success closes it.
- **S-UF-X4a** [fix] A forbidden action returns which action, which role it needs and which role the caller holds.
  Today the 403 body is empty (`ActionAuthorizationHandler.cs:22`). Build: an `IAuthorizationMiddlewareResultHandler`
  writes ProblemDetails `code: FORBIDDEN_ACTION` with `action`, `requiredRole` and `heldRole` (role names, never level
  numbers) for a failed `RequireAction`; other 403s unchanged. Files: `Api/Authorization/*`, OpenAPI snapshot,
  `ApiResult.kt` (`ApiError` gains the three fields). Depends: none.
  Done-when: an Api test calls a timer write as a Moderator and asserts the three fields; `ApiContractTest` passes.
- **S-UF-X4b** [fix] One error-copy map turns every API failure into what happened, why, and what to do next.
  Today failures render the server text or English literals (`ApiClient.kt:104-113`) inside "Action failed: %1$s"
  (`strings.xml:20,307,407`). Build: `core/network/ErrorCopy.kt` maps `ApiError` (code, status, S-UF-X4a fields) to a
  resource sentence ("You need Editor to change timers.", "Twitch didn't answer. Try again in a minute.", "Your
  session expired. Sign in again."); the `ApiClient` literals move to resources (en+nl); a ratchet test counts
  `: %1$s` error templates and fails if it rises. First adopters: Home live-ops, Home attention and Participant
  action errors (`strings.xml:20,307,407`).
  Files: `ErrorCopy.kt` (new), `ApiClient.kt`, `strings.xml` (en, nl), the three controllers. Depends: S-UF-X4a.
  Done-when: table tests map 401, 403-with-fields, 404, 429, 5xx and NO_CONNECTION to their sentences in en and nl;
  a jvmTest asserts the Home live-ops failure shows "You need Editor …" for a FORBIDDEN_ACTION response.
- **S-UF-X2a** [fix] Undo for deleting a config item: the row disappears at once and an Undo toast restores it for
  10 s.
  Today a delete is a confirm dialog or immediate with no way back. Build: server `POST /channels/{id}/restore/
  {kind}/{itemId}` for soft-deleted channel config (commands, timers, chat triggers, quotes, pick lists, event
  responses) accepted within 60 s of `DeletedAt` and only by a caller holding that kind's write key; it clears
  `DeletedAt`/`DeletedBy` and re-publishes the kind's changed event. Client: delete runs without a confirm, emits an
  S-UF-X1a success with Undo. First adopters: Commands and Timers delete.
  Files: a `ConfigRestoreController` + service, `CommandsScreen.kt`, `TimersScreen.kt`, their controllers,
  `strings.xml`, OpenAPI snapshot. Depends: S-UF-X1a.
  Done-when: an Api test deletes then restores a command and asserts it answers in chat again (dispatch test) and
  that a restore after 60 s or by a caller without the write key is refused; a jvmTest asserts Undo re-lists the row.
- **S-UF-X2b** [fix] Delayed send: an external, irreversible, low-stakes action waits 5 s with a visible countdown
  and Undo, then sends.
  Today such actions fire at once (run ad: `HomeScreen.kt:566-573`). Build: a `DelayedSend` component (button turns
  into "Sending in 5… Undo"), the API call made only when the countdown ends, cancelled cleanly by Undo or by
  leaving the page (then not sent, and the toast says so). First adopters: Home "Run ad" and "End poll".
  Files: `core/designsystem/component/DelayedSend.kt` (new), `HomeScreen.kt`, `strings.xml`. Depends: S-UF-X1a.
  Done-when: a jvmTest with a fake clock asserts no call at 4.9 s, one call at 5 s, and zero calls after Undo.
- **S-UF-X2c** [fix] A type-to-confirm dialog for actions that destroy data.
  Today `ConfirmDialog` only offers a button (`ConfirmDialog.kt:23-35`). Build: `TypeToConfirmDialog(expected,
  blastRadius, actLabel)`: the counted blast radius, a field, the act button enabled only on an exact
  (case-sensitive, trimmed) match. First adopters: Delete channel (S-UF-I3b) and the nuke confirmation
  (`ModerationScreen.kt` `moderation_nuke_confirm*`), which shows the matched viewers by display name.
  Files: `core/designsystem/component/TypeToConfirmDialog.kt` (new), `ModerationScreen.kt`, `strings.xml`.
  Depends: none.
  Done-when: a jvmTest asserts the button is disabled for a near-match and fires once on the exact text.
- **S-UF-X2d** [fix] No confirm button reads "OK", "Yes", "Confirm" or "Continue".
  Today `admin_trust_safety_confirm` and `admin_confirm` read "Confirm" (`strings.xml:3891,4179`). Build: a jvmTest
  enumerates every resource key passed as a `confirmLabel` (scanned from source, not a hand list) and fails on
  those words in en or nl; the two offenders name their act.
  Files: `strings.xml` (en, nl), a guard test. Depends: none.
  Done-when: the guard passes, and fails when a confirm label is set to "OK".
- **S-UF-A2a** [fix] A "Chat will see" panel under every chat-producing field, rendered by the bot's own resolver.
  Today an unknown variable (`{usr}`) saves silently and reaches chat as raw text in every editor except
  pipeline fields. Add `POST /api/v1/channels/{channelId}/templates/preview` taking template text (or a list
  of random variants), the helper context and event type; it resolves through `TemplateResolver` with sample
  data (a real recent chatter of this channel, else "Ana"; sample args "!so Ana"; real uptime, game and
  follower count where they exist), applies the channel tone, the D5 `BotLinePrefix` rule and
  `IOutboundChatShaper` chunking, and returns: the sending account ("NomNomzBot:" or "Stoney_Eagle: *"), the
  rendered lines, a "Sends as N messages" count over 500 characters, and every unknown variable with its span
  and a nearest-match suggestion. The app shows the panel directly under each template field in Commands,
  Event Responses, Alerts, Chat Triggers, Timers (each message row) and Random Responses; random mode stacks
  every variant labelled "1 of 3"; an unknown variable is underlined red in field and preview with "Unknown
  variable {usr}. Did you mean {user}?" and a one-click fix. Debounced, never blocks typing.
  Files: `Api/Controllers/V1/TemplatesController.cs`, a preview service in `Infrastructure/Platform/Templating/`,
  `openapi/v1.json`, a shared `ChatPreviewPanel` in `core/designsystem`, the six editors.
  Depends: S-UF-A1a.
  Done-when: Api tests assert the preview of `Hi {user}` returns the recent chatter's name with the prefix
  applied when no bot account is connected and absent when one is, a 600-char template returns 2 chunks, and
  `{usr}` returns an unknown-variable entry suggesting `user`; a jvmTest per editor asserts saving a template
  with an unknown variable shows the warning before the write.
- **S-UF-A3a** [fix] Typing `{` opens a context-correct variable autocomplete, and **Insert variable** inserts at the cursor.
  Replace `TemplateHelpersLink` with a visible **Insert variable** button beside every template field
  (including each random-response row and each timer message row) that inserts at the focused field's
  cursor, adding a space only when the neighbour is not already a space or punctuation. Typing `{` in any
  template field opens an autocomplete at the cursor listing only the helpers valid for that context (event
  type for event responses); each row shows `{user}`, one line of meaning and a sample value. The helper
  registry gains a sample value per helper and a `ChatTrigger` context, and Chat Triggers stops borrowing
  the EventResponse context and drops the hard-coded label. One component serves Commands, Event Responses,
  Alerts, Chat Triggers, Timers, Random Responses, pipeline step fields, Discord, Webhooks and Rewards.
  Files: `core/designsystem/component/TemplateHelpersDialog.kt` (becomes the picker), every
  `TemplateHelpersLink(` call site (11), `Application/Abstractions/Templating/TemplateHelperRegistry.cs`,
  `TemplatesController.cs`, strings, `openapi/v1.json`.
  Depends: none.
  Done-when: a jvmTest places the cursor mid-text in a Commands response, picks `{user}` and asserts it lands
  at the cursor with one space; a timer test asserts the token lands in the focused (not last) row; an Api
  test asserts the ChatTrigger context returns `args` and not event-only helpers, each with a sample.
- **S-UF-I3d** [fix] Language is a dropdown of shipped locales and timezone a searchable list with the detected
  zone first.
  Today both are free text (`strings.xml:4320,4322`, `SettingsScreen.kt:1014`). Build: language picks from the
  shipped locales (en, nl); timezone uses the zone picker S-SCHEDULE-TZ builds, detected device zone first, invalid
  values impossible to submit.
  Files: `SettingsScreen.kt` (BasicsSection), `BasicsController.kt`, shared zone picker. Depends: S-SCHEDULE-TZ.
  Done-when: a jvmTest picks "Europe/Amsterdam" by typing "amst", saves, and asserts the PUT body; an unknown
  locale or zone cannot be sent.
- **S-UF-X3a** [fix] Shared empty, loading and failed-load states replace the per-screen copies.
  Today 39 private copies each decide their own look, and failed fetches render as empty
  (`DiscordScreen.kt:615,693`). Build: `core/designsystem/component/LoadStates.kt` with `EmptyFirstUse(purpose,
  primaryAction, templates?)`, `EmptyFiltered(query, onClearFilter)` ("No results for 'xyz'"), `QueueClear(lastChangeAt)`
  ("All clear"), `ContentSkeleton(shape)` and `LoadFailed(what, onRetry)` ("Couldn't load {what}" + Retry). A guard
  test counts private `ErrorContent`/`CenteredMessage` definitions and fails if the count rises (ratchet down). First
  adopters: Discord roles and dispatch log (failure becomes `LoadFailed`, not empty), Settings (skeleton instead of
  text), Roles list empty state.
  Files: `LoadStates.kt` (new), `DiscordScreen.kt`, `SettingsScreen.kt`, `RolesScreen.kt`, `strings.xml`, guard test.
  Depends: none.
  Done-when: a jvmTest fails the Discord roles fetch and asserts "Couldn't load roles" with Retry (and that Retry
  refetches); the ratchet test passes at today's count minus the three adopters.
- **S-UF-X5a** [fix] A shared viewer picker and viewer name chip replace typed ids.
  Today moderator add takes a typed Twitch user id (`strings.xml:570`, `ModerationScreen.kt:3279`). Build: a
  `ViewerPickerField` on `SearchPickerField` over the existing viewer search (display name + platform icon rows,
  returns the person's id) and a `ViewerName` chip for read-only display; a guard test fails when a string resource
  shown as a field label contains "user ID"/"user id" outside an allowlist of developer surfaces (pipeline fields,
  template helpers). First adopters: Moderation "Add moderator" and mod log rows (display names, not ids).
  Files: `core/designsystem/component/ViewerPickerField.kt`, `ViewerName.kt` (new), `ModerationScreen.kt`,
  `strings.xml`, guard test. Depends: none.
  Done-when: a jvmTest adds a moderator by typing a name and asserts the request carries the picked viewer's id;
  the guard passes with today's other id fields listed as known offenders that their own slices remove.
- **S-UF-I6f** [fix] The per-viewer TTS voice picks the viewer by name search.
  Today it asks "Viewer Twitch user ID" (`strings.xml:826`). Build: the S-UF-X5a viewer picker replaces the id
  field; rows show display name + platform icon. Files: `TtsScreen.kt`, `strings.xml`. Depends: S-UF-X5a.
  Done-when: a jvmTest types a name, picks a viewer, and asserts the assignment PUT carries that viewer's id.

## Phase 4 — existing features: truth, reach, completeness

- **S060-remaining** Editor fire-bar — desktop (JVM) parity 🔒: the desktop `ProjectEditor` is a
  Swing dialog with no live preview or DOM to fire into, so it needs a product decision on what
  "desktop gets the bar" means before it is buildable (owner call 2026-08-31, not a priority).
  Done-when: the owner names the desktop scope, then the bar fires real per-event samples there.
- **S062** Widget setup — open: inline preview; settings form by schema availability;
  asset/sound/font field types (no backend field type for these exists yet — needs a schema contract
  addition first); editable subscriptions (blocked on S085's `domain.action` naming realignment
  landing first — building this against today's ad-hoc event names would need re-doing). Done-when:
  add → copy → test → live from one row.
  UF·O1: After **Install** (gallery or system) an **Add to OBS** panel opens on the new widget and closes
  only when the user closes it: the URL with **Copy**, the size to enter from the widget's declared size
  (catalogue items gain a declared width/height, default 1920x1080), and three numbered steps in OBS's
  words ("In OBS, click + under Sources", "Choose Browser", "Paste the URL and set the size above"); a
  live line "Waiting for OBS to load this widget…" turns into "Loaded in OBS" from a hub push of the
  overlay presence signal, and **Send a test alert** (targeted at that widget, S-UF-O4b) then becomes the
  primary button. The Get started overlay step (S-UF-H2) completes on the first presence signal, not on
  Install. Tests: install leaves the panel open; a presence push flips the line and the primary.
  UF·O4: **Configure** opens a form generated from the widget's declared settings schema for every
  widget, gallery and custom widgets included, not only `isSystem` ones (`WidgetsScreen.kt:703`); a
  widget with no schema says so instead of hiding the action.
- **S065-remaining** announce-mode draw posts nothing and there is no giveaway overlay: add a
  `GiveawayDrawnEvent` consumer and a first-party giveaway widget — Done-when: an announce giveaway
  names the winner in chat and on the overlay. Note: an X winner cannot be DMed a code until S031
  lands an X client with `dm.write`; until then that delivery fails cleanly and the code stays
  `Assigned`.
  UF·V3: The draw line reads 'Winner: @Ana, picked from 54 entries. Ana, type anything in chat within 60
  s to claim.' (spec V3), using the real entry count and claim window.
- **S067** Song-request limits (U·B4) — owner answer recorded: free by default; the max-duration cap
  and the per-user cooldown are always on for everyone; a channel-currency cost is an opt-in
  per-channel setting, default OFF. `MusicConfig` has none of the three fields yet: add
  `MaxTrackDurationSeconds`, `PerUserCooldownSeconds` and `Cost` (entity,
  `MusicConfigDto`/`UpdateMusicConfigDto`, BOTH migration sets, the Song Requests editor), enforce
  them in `MusicService` admission, and charge the requester when `Cost` > 0 (the refund-on-remove
  mechanism already exists). Done-when: every SR toggle changes what `!sr` does (test per setting).
- **S068** Legacy builtins (U·C7) — open: `!songhistory`. No recently-played/song-history read path
  exists in the Music module (`IMusicService.GetQueueAsync` returns only the current track and the
  forward queue), so there is nothing truthful to answer with yet. Done-when: a fresh channel has
  every legacy command or a seed for it.
- **S069** Bot voice everywhere (U·C7, K copy) — open: the per-locale tone catalogue, which waits on
  the 🔒 owner call below (whether the bot ever replies in a non-English language, and what selects
  it). Tone applies only to the bot's own system voice (builtins, `send_message`'s default/fallback
  copy) and never rewrites what a streamer authored (owner call 2026-09-01). Done-when: the bot's
  own system-authored messages sound consistent across surfaces; user-authored content is explicitly
  exempt.
- **S085-remaining** Spec-led contract deltas — open: `IAutomationEventDescriptor` → attribute
  catalog (see S-AUTOMATION-EXPOSE-ALL); `FirstPartyWidgetCatalogue` `domain.action` subscription
  names; the `2026-06-16-database-schema.md` changelog entries; `economy.md` L.3
  `SubjectTwitchUserId`. (`BundleExports` and `CommandFlowSpec` keep integer levels on purpose: they
  are document formats, absent from `openapi/v1.json`.)
- **S-REPLAY-LIVE** click Replay on a real activity row with a real OBS browser source attached —
  Done-when: chat line, TTS and overlay alert all reappear and nothing touches
  currency/loyalty/reward state.
- **S-SR-PUBLIC-PAGE** the public `/sr/{token}` page has no client. The Song Requests screen builds
  that share link, but only the anonymous `PublicSongRequestController` API exists and nothing
  consumes it. Done-when: opening the share URL on the built bundle shows the live queue and lets a
  viewer request a track through the rate-limited public endpoint.
- **S-FAIRQUEUE-ENQUEUE** `FairQueue.EnqueueUnderLock` scans from the end and buries a fresh rank-1
  request; insert front-to-back before the first higher-rank item. Done-when: explicit-order tests
  incl. insert-after-dequeue.
- **S-I18N-NOCHANNELERROR** route the 18 `const val NoChannelError` literals through string
  resources (en+nl). They sit in the Alerts, Analytics, Automation, Bundles, Chat, ChatTriggers,
  Commands, Community, ViewerProfile, Discord, EventResponses, Games, Pipelines, Rewards, Roles,
  TtsQueue, VoiceTriggers and Widgets controllers (Widgets also wraps it as `NoChannelApiError`);
  the OBS and VTS controllers already use resource keys. Done-when: no `NoChannelError` string
  literal remains under `app/`, and a nl-locale test per controller asserts the Dutch string
  (pattern: `ObsControllerLocalizationTest`).
- **S-EGRESS-ALLOWLIST-CRUD** API + dashboard screen to manage `HttpEgressAllowlist` rows (host,
  enabled, methods, body/query/path clamps). Webhooks and custom data sources reject a host with no row
  (`CustomDataEgressFetcher.cs:62`), yet nothing lets an owner list, add, edit or remove one. Sandboxed
  scripts do NOT consult the list today: `http.fetch` takes any public https host through the pinned client
  (`ScriptHostBridge.cs:274`, `DependencyInjection.cs:697-701`); whether it should is the open owner question
  "fetch allowlist" (`spec/code-execution-sandbox.md:40`). Done-when:
  adding a host in the dashboard lets a webhook to it save, disabling or deleting it makes the same
  save fail, and a counted blast radius shows before delete.
- **S-CUSTOMDATA-PUSH** CustomData inbound webhook adapter, or hide the push option until it exists.
  `CustomDataSource.InboundWebhookEndpointId` is defined but nothing ever sets it, so a push source
  cannot receive anything. Done-when: a push source created in the dashboard gets an inbound
  endpoint and a POST to it ingests a `custom.<name>` event (or the option is hidden and tested as
  hidden). Server step landed (16a312e44): a push source needs a secret, gets a Generic inbound
  endpoint, exposes `inboundUrl`, and a signed POST ingests `custom.<name>` with the posted fields.
  Dashboard landed (71a900e3d): the form shows the address with copy and the signing help, and needs
  the secret before it saves. Left: a rendered check of that form and a signed E2E POST on the dev box. Known limits: a JSON key with
  a dot in it does not round-trip; a database error at the final source save leaves its endpoint behind
  (all validation runs before the endpoint is made).
- **S-CHATFILTER-HOLD** Hold = delete + moderation-queue entry, Flag = queue entry only; today
  `ChatFilterExecutionHandler` only logs both. Done-when: a Hold hit deletes the message and
  enqueues a pending `ModerationQueueItem`, a Flag hit enqueues without deleting, and the queue
  approve/deny works on both.
- **S-CHATFILTER-ENUM-WIRE** `ChatFilterDto.FilterType` and `.Action` serialize as raw ordinals
  because no `JsonStringEnumConverter` is registered; the dashboard only works by round-tripping
  opaque values. Done-when: GET returns the enum names as strings, and the Kotlin client,
  `openapi/v1.json` and `ApiContractTest` agree.
- **S-MOD-PIPELINE-ACTIONS** add `warn`, `add_chat_filter_hit` and `apply_heat` pipeline actions,
  and route the Ban/Timeout actions through `IModerationService` (today `BanAction` and
  `TimeoutAction` call `IChatProvider` directly, so no mod-log row, escalation or audit is written).
  Done-when: the three actions are registered and appear in the block palette, and a pipeline
  Ban/Timeout writes the same mod-log row as the dashboard action.
- **S-FUNPRESET-BRACES** `FunCommandPresets` use `{{user.name}}` / `{{args.1}}`; verify what the
  single-brace resolver renders and fix the presets. Done-when: a test resolves every seeded
  fun-command preset through the real template resolver and no literal braces reach chat.
  UF·A3: No string resource in en or nl teaches the `{{...}}` form for a field resolved by
  `TemplateResolver` (today strings 2581, 2981, 3075, 5016-5028, 5206-5208, 5279-5283, 5295-5302,
  5316-5317, the Discord hint included); every such help string shows single braces, and a resource test
  fails on any `{{` in a template help string except `pipeline_send_webhook_event_type_help`, which says
  it is sent verbatim.
- **S-DASH-JAR-STALE** savings-jar numbers on the dashboard go stale. `JarContributedEvent`,
  `JarWithdrawnEvent` and the goal/membership events reach no hub push, and
  `EconomyController.subscribeToHub` reloads only on the `catalog` config change. Done-when: a
  contribution from a viewer or another member channel moves the open jar balance without a reload
  (hub push test + controller test).
- **S-SCHEDULE-TZ** the Schedule screen prints raw ISO strings (`startTime → endTime`), the segment
  read carries no timezone so the edit dialog cannot prefill it, and a new segment's timezone is a
  typed IANA string. Done-when: rows show start/end in the streamer's saved timezone, the timezone
  is picked from a zone list that defaults to it (S107's picker rides on this), the edit dialog
  seeds it, and an invalid zone cannot be submitted.
- **S-PINGDISCORD** `!pingdiscord` builtin, identity-link-gated (decided in
  `2026-06-16-discord-notifications.md`): it resolves the chatter's linked Discord identity
  (`UserIdentity`, provider `discord`) and toggles their opt-in for the channel's notify role; a
  chatter with no linked Discord identity gets a reply pointing at the link flow. Done-when: with a
  linked identity the command opts the member in and out (opt-in row and role call asserted),
  without one it replies with the link hint and changes nothing.
- **S-WALLET-UNIQUE** `CurrencyAccount` has only a plain index on `(BroadcasterId, ViewerUserId)`;
  "one wallet per viewer per channel" rests on the service's lazy create, so a race can mint two.
  Done-when: the index is UNIQUE in BOTH migration sets, the migration first merges existing
  duplicate wallets (balances and lifetime totals summed into the oldest row, ledger references
  repointed) and is proven on a populated database, and a concurrent-create test yields one wallet.
- **S-AGECONSENT-NULLABLE** `ViewerAgeConsent.ConsentRecordId` is a non-nullable `Guid`, so
  `AgeConsentService` writes `Guid.Empty` as a sentinel for an inferred adult (no consent record
  backs an inference; economy K.8 says `Null`). Done-when: the column is `Guid?` in BOTH migration
  sets (existing `Guid.Empty` rows become null), no `Guid.Empty` sentinel remains, and the
  inferred-consent tests assert null.
- **S-KEK-LINUX-MAC** `OsSecureStoreKeyVault` custodies the root KEK in the OS store only on Windows
  (DPAPI); macOS Keychain and Linux libsecret are still missing, so non-Windows self-host derives
  the KEK from `Encryption:Key` via HKDF. Done-when: on macOS and on Linux with a keystore the KEK
  is generated once and persisted in Keychain / libsecret (no plaintext key file), the
  encrypted-file/env fallback stays only for headless hosts, and each backend has a round-trip test.
- **S-AUTOMATION-EXPOSE-ALL** `AutomationEventRegistry` builds the public event catalog only from
  hand-written `IAutomationEventDescriptor`s, but `spec/automation-api.md` D6 exposes every
  `DomainEventBase` subtype under its wire name from attributes, with a PII projection. Done-when:
  an event type with no descriptor reaches a subscribed automation session under its default wire
  name, `[NotExposed]` members never leave the server, and `[Pii]` members are stripped for Public
  sessions (tests).
- **S-WATCHLIST-PERSIST** the multi-chat watch list is not persisted: `MultiChatController` takes a
  `WatchListStore` that defaults to `NoOp`, and no real store is wired in the app graph. Done-when:
  the watched channel set survives an app restart (an expect/actual store wired in `AppGraph`), with
  a test that a second controller instance restores it.
- **S-UF-V1a** [fix] Cooldown notices say when the command is ready, built-in cooldowns are per viewer, and each viewer gets one notice per window.
  Build: the notice reads "!sr is ready again in 8 s" from `GetRemainingCooldown`, with a
  `{cooldown.remaining}` variable on the re-wordable `SystemReplies.Cooldown` slot. Built-in cooldowns
  key per viewer by default, with a "channel-wide" option per built-in (carried in
  `ChannelBuiltinCommand.OverridesJson`, so no migration). A viewer gets at most one cooldown notice per
  command per cooldown window; later attempts in that window are ignored silently. Count notices for
  the "per 1,000 messages" measure.
  Files: `ChatMessageHandler.cs`, `CooldownManager.cs`, `BuiltinOverridesJson.cs`, the built-in editor (scope
  option). Depends: none.
  Done-when: a handler test has viewer A run `!sr` and viewer B run it 1 s later with a 10 s cooldown. B is
  admitted. A's second try within the window gets "ready again in 9 s", and A's third try gets no reply.
- **S-UF-V1b** [fix] A permission notice names the lowest role that can use the command.
  Build: "!so is for moderators." The lowest admitted role name fills a `{command.role}` variable on
  `SystemReplies.PermissionDenied`. Every tone keeps the role (the sassy line may decorate, never drop it).
  Files: `ChatMessageHandler.cs`, `ToneTemplateCatalog.Core.cs`. Depends: none.
  Done-when: a test resolves the denial for a moderator-floor command in every tone, and each line contains
  the role name.
- **S-UF-V1c** [fix] Bet-range and insufficient-funds replies state the numbers and the currency name.
  Build: "Bets go from 10 to 500 Nomz. You have 240." and "That costs 300 Nomz. You have 240." The
  refusal carries min, max, cost and balance as structured data. The builtin composes them with
  `CurrencyConfig.CurrencyName`/`CurrencyNamePlural`.
  Files: `GameService.cs`, `CurrencyAccountService.cs`, `GameBuiltins.cs`, `ToneTemplateCatalog.Core.cs`.
  Depends: none.
  Done-when: a test with a 10-500 range, a 240 balance and currency "Nomz" yields both exact lines, and a
  tone override keeps the numbers.
- **S-UF-V4a** [fix] A redemption that cannot run is cancelled on Twitch, refunded, answered in chat and raised to the streamer.
  Build: when a redemption cannot run (reward off locally, pipeline failure, missing integration), set the
  redemption to CANCELED via Helix, so the points return. Reply "Your points are back. That reward isn't
  working right now." (a re-wordable slot), and raise an attention item naming the reward
  (`IActionRequiredSource`). Twitch allows the cancel only for rewards created by the bot's client id
  and still UNFULFILLED. Otherwise, reply that the reward isn't working, without claiming a refund, and
  say so in the attention item.
  Files: `RewardRedeemedHandler.cs`, the pipeline-result path for reward runs, an attention source.
  Depends: none.
  Done-when: a test redeems a disabled managed reward and asserts the CANCELED status call, the chat
  line and an attention item with the reward's title. A non-cancellable redemption gets the no-refund
  wording.
  Store half (usability-inventory Part C #15, V-B3.1): catalog purchase runs the item pipeline (refund on
  failure)"), append: "A failed or unrunnable store purchase is refunded through `RefundPurchaseAsync`,
  the buyer gets 'Your points are back. That reward isn't working right now.' in chat, and the streamer
  gets an attention item naming the item (spec V4).
- **S-UF-I1a** [fix] Each integration card names its own provider in one of three states.
  Today every card that needs a reconnect says "Reconnect needed — Kick chat is paused"
  (`strings.xml:1359`, picked at `IntegrationsScreen.kt:678` for Spotify, YouTube, Discord and Kick alike),
  and the Bot account row passes `needsReauth = false` (`IntegrationsScreen.kt:552`), so a dead bot token
  never shows. Build: `IntegrationCard` shows exactly **Connected** / **Needs reconnecting** / **Not
  connected**, with a per-provider consequence line under "Needs reconnecting" (Spotify: "Song requests and
  now playing are paused"; Discord: "Go-live posts are paused"; YouTube; Kick; Kick bot; Bot account), all as
  en+nl resource keys; the Bot account row reads the bot connection's real reauth/decrypt state.
  Files: `app/feature/integrations/ui/IntegrationsScreen.kt`, `IntegrationsController.kt`, `strings.xml` (en,
  nl). Depends: none.
  Done-when: a jvmTest mounts the card per provider with `needsReauth = true` and asserts that provider's own
  consequence line (and that no card but Kick mentions Kick); a Bot-account connection in `needs_reauth` renders
  "Needs reconnecting" with a Reconnect action.
- **S-UF-I1b** [fix] A provider 401 or 403 shows "Needs reconnecting" at once and raises a severity-correct
  attention item.
  Today the card and `IntegrationStatusDto.NeedsReauth` read only the persisted status
  (`IntegrationOAuthService.cs:437-438`), which flips after 3 strikes (`IntegrationTokenVault.cs:38`); the live
  `auth.needs_reauth` / `forbidden` capability (`SpotifyMusicProvider.cs:69,1780,1800`) never reaches the card, and
  the attention item is always critical (`DeadIntegrationTokenSource.cs:76`). Build: `NeedsReauth` is also true
  while the provider's live capability store holds `auth.needs_reauth` or a non-premium `forbidden` (the vault keeps
  its 3-strike persistence and refresh backoff unchanged); the attention source emits an item for that live
  signal too; severity is `critical` when the channel is live (`Channel.IsLive`) and a live feature depends on the
  provider (song requests on the music provider, TTS on a BYOK TTS provider), `info` otherwise.
  Files: `Infrastructure/Integrations/IntegrationOAuthService.cs`, `Infrastructure/Notifications/Sources/
  DeadIntegrationTokenSource.cs` (or a sibling live-auth source), capability store. Depends: none.
  Done-when: an Infrastructure test drives one Spotify 401 through `ClassifyAuthAsync` and asserts the next
  integrations status read has `NeedsReauth = true` and the attention list holds one item, `critical` with the
  channel live and SR on, `info` with the channel offline; a following 2xx clears both.
- **S-UF-I2a** [fix] Chat lines for a broken provider or a disabled game answer the viewer, and owner text goes
  to the attention inbox.
  Today `!sr` with a dead Spotify token answers every viewer "Couldn't queue … the music connection needs to be
  reconnected." (`ToneTemplateCatalog.Music.cs:124`) and a disabled game says "turn it on under Economy → Games"
  (`ToneTemplateCatalog.Core.cs:288`). Build: extend the existing role split (`SongRequestBuiltin.cs:335-361`) to
  `AuthFailed`, `Forbidden`, `MissingScope` and `ProviderUnavailable`: a viewer sees "Song requests are paused right
  now." (new slot, all five tones), broadcaster and mods keep the owner line; `Game.NotEnabled` splits the same way,
  viewer line "!{game.name} isn't on in this channel.", owner setup copy only for broadcaster/mods. The owner side
  is the S-UF-I1b attention item, not a chat line.
  Files: `Application/Commands/Builtin/Personality/ToneTemplateCatalog.Music.cs`, `ToneTemplateCatalog.Core.cs`,
  `BuiltinResponseSlots.Music.cs`/`.Core.cs`, `Infrastructure/Commands/Builtins/SongRequestBuiltin.cs`,
  `GameBuiltins.cs`. Depends: none (S-UF-I1b supplies the inbox side).
  Done-when: builtin tests send `!sr` with a 401-ing provider as a viewer and as the broadcaster and assert the
  outgoing chat text for each (viewer text contains no "connect"/"dashboard"/"Economy"); a catalogue drift test fails
  when any viewer-facing slot's template names a dashboard page.
- **S-UF-T1a** [fix] An empty result from any TTS provider falls through to the next one before TTS gives up.
  Today Edge, Azure and ElevenLabs catch their own errors and return empty audio (`EdgeTtsProvider.cs:111-115`,
  `AzureTtsProvider.cs:98-102`, `ElevenLabsTtsProvider.cs:105-109`). `TtsService.cs:76-99` falls back to Edge
  only on an exception, and the BYOK leg (`TtsDispatchService.cs:588-617`) has no fallback. So one provider
  hiccup ends as "The TTS provider returned no audio." (`:636-644`). Build: zero-length audio counts as a
  failure. The chain is the channel's BYOK provider, then the free Edge voices (same voice id first, then the
  catalogue's first Edge voice, as `RetryThenFirstAvailableAsync` already does), then failure. Only after the
  whole chain fails does the request take the failure path (S-UF-T6a once that lands, today's
  `TtsUtteranceRejectedEvent` until then). The usage row records the provider that actually spoke.
  Files: `Infrastructure/Tts/TtsService.cs`, `TtsDispatchService.cs`, the three providers.
  Depends: none.
  Done-when: (1) a BYOK fake returning empty audio still produces a `TtsUtteranceDispatchedEvent` with
  `Provider = "edge"` and non-empty audio; (2) an Edge fake returning empty audio on the shared plane falls to
  the catalogue's first Edge voice; (3) all providers empty produces exactly one rejected event with reason
  `synthesis_failed` and no usage row.
- **S-UF-T1b** 🔒 [fix] New channels speak through server-synthesized free Edge voices, so the first TTS line
  is heard in OBS.
  Decided by the owner 2026-10-05: "edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away". So `spec/tts.md` §9 decision 3 now reads `Mode=self_host`, `DefaultProvider=edge`
  (free Edge voices synthesized by the bot), and the browser voice is removed from the app and the specs.
  The playback half was settled 2026-10-02 in S-SDK-WIDGET-DELIVERY: one Audio widget page, volume set on the
  bot's side so balance stays the same across streaming PCs. `speechSynthesis` met neither part: OBS does not
  capture it, and voice and volume depend on each PC's OS voices (`OverlaySdkController.cs:331-334`). A
  browser page also cannot synthesize Edge audio itself: the Edge endpoint checks the `Sec-MS-GEC` token and an
  `Edg/` User-Agent (`EdgeTtsProvider.cs:95-105`, inf.), and a browser WebSocket cannot set a User-Agent, so
  the bot (or later a native app) must do the synthesis. Tenants could already opt into the server plane free
  of charge (`TtsConfigDtos.cs:66`).
  Today: `TtsConfig.cs:40` defaults to `client_edge`. `GetConfigAsync` and reset materialize from
  `new TtsConfig()`, so every fresh channel is silent on stream while the dashboard says "Test sent to the
  overlay" (`strings.xml:809`).
  Build: the entity default and the defaults endpoint (`TtsConfigController.cs:218-232`) become `self_host`.
  The server keeps accepting `client_edge` on input as an alias and stores it as `self_host`; existing rows
  that hold `client_edge` read back as `self_host`, so no data migration is needed. The app no longer offers
  the browser voice (shipped with S-UF-T1c). The tts.md decision text is rewritten to match.
  Files: `Domain/Tts/Entities/TtsConfig.cs`, `Infrastructure/Tts/TtsConfigService.cs`, `spec/tts.md` §9.3;
  migrations only if existing rows move.
  Depends: S-UF-T1a, S-SDK-WIDGET-DELIVERY.
  Done-when: a dispatch on a channel with no `TtsConfig` row emits one raw `TtsSpeak` with a non-null
  `audioUrl` to the audio page (an `OverlayAudioRoutingTests`-style assertion), and on the deployed site a
  fresh channel that adds the TTS source and presses **Send a test line** is heard in an OBS recording.
- **S-UF-T1c** [fix] The voice-source control says where voices come from and that the browser voice never
  reaches the stream.
  Today the control is "Dispatch mode" with "Client (Edge)", "Bring your own key" and "Self-host"
  (`strings.xml:838-841`, `TtsScreen.kt:315-317`). Nothing says `client_edge` is inaudible on stream, and
  "Self-host" is the free shared server plane, not a self-hosted server.
  Build: the label becomes **Where voices come from**. Two options: "Free voices (recommended)" (`self_host`,
  the standard Edge plane) and "My own provider key" (`byok`). The browser voice is not offered (owner,
  2026-10-05; see S-UF-T1b); a loaded `client_edge` config shows as free voices and saves as `self_host`. Same
  strings in en and nl. The BYOK description (`strings.xml:867`) drops "Set the dispatch mode to BYOK". The
  control moves to the Provider tab in S-UF-T11b.
  Files: `feature/tts/ui/TtsScreen.kt`, `strings.xml` (en + nl).
  Depends: none.
  Done-when: a jvmTest renders the General tab and asserts the two option labels and no browser-voice option,
  and that a loaded `client_edge` config saves with `mode == "self_host"`.
- **S-UF-T6a** [fix] Every TTS request carries its source to the end, and a paid request that is not played is
  refunded.
  Build:
  - `TtsSpeakRequest` and the queue entry gain a source: redemption id, cheer, command (with any currency
    spend id), bot line, or test. Both migration sets.
  - Played: the redemption is marked FULFILLED.
  - Rejected by a moderator, expired, or not spoken (the whole provider chain failed, or no source; see
    S-UF-T9b): the redemption is CANCELED or the currency spend reversed.
  - Each failure raises an attention item through a new `IActionRequiredSource`.
  - Rewards bound to TTS must keep redemptions in the queue, because a skip-queue redemption cannot be
    refunded.
  Files: `ITtsDispatchService.cs`, `TtsDispatchService.cs`, `TtsApprovalQueueEntry` (+ config, both migration
  sets), `PlayTtsAction.cs`, `RewardRedeemedHandler.cs` (thread the redemption id), Notifications/Sources.
  Depends: none (S-UF-V4's refund work reuses the same `SetRedemptionStatusAsync` path; if V4 lands first,
  build on it).
  Done-when: a redemption-sourced line that is rejected calls CANCELED on that redemption id once (fake
  Helix); a played one calls FULFILLED; a failed one cancels and adds one inbox item; a second reject of the
  same entry refunds nothing.
- **S-UF-F1a** [fix] Signing in no longer installs the bot; only an explicit "run the bot" choice does.
  Today `AuthService.cs:375-397` creates and onboards a channel for any login without an owned channel.
  On SaaS that includes a D4 viewer signing in for their free account. Change: sign-in creates the `User`
  and the session only. A new `POST /api/v1/me/channel` ("Run the bot on my channel") creates the channel,
  onboards it and raises `ChannelOnboardedEvent`. `GET /api/v1/me/first-run` returns the recommended intent:
  `moderate` when the user moderates at least one channel that has the bot installed, else `run_bot`, plus
  that channel list. SelfHostLite keeps today's single-channel rule for a second login. An existing owner's
  re-login is unchanged.
  Files: server `Identity/AuthService.cs`, a new `MeController` action, the `ChannelOnboardingWriter`
  call site, `openapi/v1.json`, Kotlin `ChannelsApi`.
  Depends: none.
  Done-when: an Infrastructure test signs in a new SaaS user who owns no channel: no `Channel` row exists and
  no `ChannelOnboardedEvent` is published. After `POST /me/channel`, one onboarded channel exists and the
  event fired once. A second user who moderates an onboarded channel gets `recommended = moderate`.
- **S-UF-F1b** [fix] First sign-in shows "What do you want to do?" with three cards, one pre-selected.
  After the first sign-in, a user with no channel and no recorded choice sees one screen with three cards.
  **Run the bot on my channel** calls `POST /me/channel`. **Moderate a channel** lists the user's moderated
  channels that have the bot installed. **Manage my viewer profile** opens the viewer home (F8). The card
  from `GET /me/first-run` is pre-selected. The profile menu gains "Add the bot to my channel" for a user
  without a channel.
  Files: app `App.kt` (destination gate), new `feature/firstrun/`, `feature/shell/ui/ShellScreen.kt`
  `ProfileBlock`, strings (en+nl).
  Depends: S-UF-F1a.
  Done-when: a jvmTest drives the controller. With a moderated bot channel, Moderate is pre-selected.
  Choosing Viewer issues no `POST /me/channel` and lands on the participant shell. Choosing Run issues it
  exactly once and lands on the management shell.
- **S-UF-F5a** [fix] Music commands are seeded disabled, and the first music connection offers to turn them on.
  `DefaultCommandsSeeder.cs:90` seeds `!sr`, `!skip`, `!queue`, `!volume` and `!song` as `IsEnabled = true`
  with no provider connected. Seed them disabled for new channels. Leave existing channels' rows alone. When
  the channel's first music provider connects (`IntegrationConnectedEvent` for spotify or youtube), raise a
  one-time inbox item or prompt: "Turn on song requests? Viewers can use !sr in chat." with **Turn on**,
  which enables the five, and **Not now**.
  Files: server `Content/Commands/DefaultCommandsSeeder.cs`, a handler under Music or Notifications, a
  `turn-on-song-requests` action, app Integrations or Home prompt, strings.
  Depends: none.
  Done-when: an Infrastructure test seeds a new channel and sees all five disabled. A first
  `IntegrationConnectedEvent(spotify)` produces exactly one prompt item; a second connection produces none.
  **Turn on** enables exactly those five commands.
- **S-UF-F5c** [fix] Seeded fun presets carry a "Starter" tag and do not count as the user's own commands.
  Rows with a non-null `presetKey` show a "Starter" chip in the Commands list. The Get started "first custom
  command" step (H2) and every "has commands" test count only rows with `presetKey == null` and
  `isPlatform == false`.
  Files: app `feature/commands/ui/CommandsScreen.kt`, `feature/home/state/HomeController.kt`, strings.
  Depends: none.
  Done-when: a jvmTest shows a channel holding only seeded presets reports the custom-command step not done,
  and the list renders the Starter chip on exactly those rows.
- **S-UF-V6a** [fix] Every outgoing chat line has a priority and a deadline; stale and low-priority lines are dropped.
  Build: `EnqueueAsync` takes a priority and the trigger time. 1 = direct command replies (always sent).
  2 = thank-yous and alerts. 3 = notices (cooldown, permission, typo hint), dropped when the oldest
  queued line is more than 5 s old. 4 = timers and announcements, skipped for this cycle when the queue
  is backed up. The highest priority is served first. Any line unsent 30 s after its trigger is dropped
  and counted (the "replies sent more than 30 s late" measure must read 0).
  Files: `IOutboundChatShaper.cs` (`IChatSendQueue`), `TokenBucketChatSendQueue.cs`, `ChatPlatformRouter.cs`,
  each caller's priority tag. Depends: none.
  Done-when: a queue test with a drained bucket enqueues a timer line, a notice and a command reply. The
  reply is sent first, the notice is dropped once the head is 5 s old, the timer is skipped, and a
  line still queued at 30 s is dropped with a counter increment (fake time provider).
- **S-UF-V6b** 🔒 [fix] Thank-yous merge during a burst: "Thanks for the follows, Ana, Bo and 6 others!"
  Owner decision: may the bot replace the streamer's own authored follow/sub thank-you lines with one
  merged bot-composed line while the queue is backed up? The owner rule that tone never rewrites what a
  streamer authored (S069) says no as it stands. Build once decided: priority-2 lines of the same event
  type queued at once merge into one re-wordable burst slot per event type.
  Files: `TokenBucketChatSendQueue.cs` (coalesce by event type), event-response executor, tone catalogue.
  Depends: S-UF-V6a.
  Done-when: a test queues 8 follow thank-yous behind a full bucket and exactly one merged line naming 2
  viewers and "6 others" is sent.
- **S-UF-T6b** [fix] Each TTS outcome sends the viewer one chat line, and only one.
  Build, at priority 1 (V6):
  - Queued: "@Ana your message is waiting for a moderator (2 ahead)." Points are held.
  - Played: no line.
  - Rejected: "@Ana a moderator didn't approve your message. Your 500 points are back."
  - Expired: "@Ana your message wasn't reviewed in time. Your 500 points are back."
  - Couldn't be spoken: "@Ana TTS isn't working right now. Your 500 points are back."
  - Free `!tts` too long: "@Ana that's 240 characters; the limit is 200."

  The specific `play_tts` reason replaces the generic "hit a snag" notice for TTS commands
  (`ChatMessageHandler.cs:799-810`). Lines go through the builtin reply composer so they are rewordable and
  translated.
  Files: a TTS outcome notifier (event handlers on the TTS events), `ChatMessageHandler.cs`,
  `BuiltinResponseSlots`.
  Depends: S-UF-T6a (S-UF-V6 adds the priority-1 lane; until it lands the line uses the normal send).
  Done-when: per-outcome tests assert the exact outgoing chat text and the absence of a line on played; the
  queued line's position matches the entry's place among pending entries (oldest first).
- **S-UF-T4a** [fix] **Silence TTS** stops the current line, holds the queue and pauses new requests, and
  moderators can use it.
  Today pause lives only in the overlay page's memory (`OverlaySdkController.cs:222-275`), new requests keep
  dispatching, the app hides the buttons from moderators
  (`TtsScreen.kt:248,1954`), and turning TTS off leaves the queue playing.
  Build: a server-owned per-channel silence state. One press stops the line playing now, holds what is queued,
  and parks new requests in arrival order instead of dispatching them. The state lasts 10 minutes by default,
  or "Until I resume". The header control reads "TTS paused · 9:41 · Resume". Resume plays the held lines in
  order. Lines held longer than 10 minutes take S-UF-T6a's refund path. Skip, Pause, Resume and Clear reach
  the audio page only (there is no browser voice). Turning TTS off clears what is queued. The TTS page
  header carries the control and the Skip/Pause/Clear buttons at the Moderator floor (`queueManage`). Held
  lines must survive a restart to be refunded, so they persist in BOTH migration sets.
  Files: `Infrastructure/Tts/TtsDispatchService.cs`, `TtsConfigController.cs` (playback routes),
  `OverlaySdkController.cs` (`ttsQueueControl`), `TtsScreen.kt`, `TtsController.kt`.
  Depends: S-UF-T6a (refund of lines held past 10 min).
  Done-when:
  - a dispatch during silence produces no `TtsSpeak` and a held row; resume emits the held lines in order;
  - a line held 10 min 1 s is refunded (clock-driven test);
  - a jvmTest shows a Moderator with enabled Skip/Pause/Clear.
- **S-UF-T4b** [fix] **Clear queue** refunds every paid line in it, after a confirm that names the count.
  Today Clear drops the overlay's queue and refunds nothing (`OverlaySdkController.cs:254-258`).
  Build: the confirm reads "Clear 6 messages and refund 3,000 points?" (X2 step 3; the button names the act).
  The server counts the paid held and queued lines, refunds each through S-UF-T6a and tells each viewer.
  Files: `TtsConfigController.cs` (clear), `TtsScreen.kt`.
  Depends: S-UF-T4a, S-UF-T6a.
  Done-when: with three paid lines and one free line held, the preview count says 3 refunds; confirming cancels
  three redemptions (fake Helix asserted) and leaves an empty queue.
- **S-UF-T9a** [fix] The caption shows the speaker's display name and appears when the audio page actually
  starts the line.
  Build: the audio page reports cue started and cue ended to the hub (a new `OverlayHub` method; each `TtsSpeak`
  carries a cue id). The server relays `tts_speak` to caption widgets on start instead of on dispatch, and the
  caption hides on end (estimate fallback kept). The payload's `user` is the display name, with the platform id
  in a separate field. This signal also feeds S-UF-T2a.
  Files: `OverlayHub.cs`, `OverlaySdkController.cs`, `TtsSpeakBroadcastHandler.cs`, `WidgetEventPayloads.cs`,
  `tts_caption.vue`, regenerated SDK types.
  Depends: S-SDK-WIDGET-DELIVERY.
  Done-when: with two lines queued, the caption widget receives the second line's `tts_speak` only after the
  audio page reports the first ended (hub test), and the payload's `user` equals the requester's display name.
- **S-UF-T9b** [fix] With no TTS source connected while live, a request waits up to 2 minutes, then is
  refunded.
  Build: when `GetAudioTarget` is null and the channel is live, the line is parked, not marked dispatched. It
  plays the moment an audio page connects, and after 2 minutes it takes S-UF-T6a's refund with the "TTS isn't
  working right now" line. While offline, a request with no page fails at once through the same path (the spec
  is silent on offline; see Notes).
  Files: `TtsDispatchService.cs`, `WidgetNotifier.cs` (return whether a page received it),
  `OverlayPresenceRegistry.cs` (connect hook).
  Depends: S-UF-T6a, S-SDK-WIDGET-DELIVERY.
  Done-when: a live channel with no page holds the line, and a page joining at 90 s receives it; at 2 min 1 s
  the redemption is CANCELED; no `TtsUtteranceDispatchedEvent` is emitted for an undelivered line.
- **S-UF-T9c** [fix] A vanished saved voice falls back to the channel voice with one notice; roulette stays in
  the channel's language; `!voice clear` always works.
  Build:
  - A viewer voice no longer in the catalogue resolves to the channel voice. The viewer is told once: "@Ana
    your voice Ana (Neural) isn't available anymore, so I used the channel voice. Pick a new one with !voice."
    The stale row is cleared after the notice.
  - `!voice roulette` picks only voices in the channel's language (the channel voice's locale when
    `Channel.Language` is unset).
  - `!voice clear` bypasses the self-service gate.
  Files: `TtsDispatchService.cs` (`ResolveVoiceAsync`), `VoiceBuiltin.cs`, `TtsConfigService.cs`.
  Depends: none.
  Done-when: a dispatch for a viewer whose voice id was removed speaks in the channel voice and sends the
  notice once across two dispatches; roulette on an `nl` channel never returns an `en-*` voice (seeded
  picker); clear succeeds with self-service off.
- **S-UF-V2a** [fix] `!sr` reports position and wait, `!queue` leads with yours, and the lost-at-provider line is a reply slot.
  Build: Added reads "Added Song by Artist. You're #4, about 12 min." The wait is the sum of the
  remaining track lengths ahead (the `WaitBefore` already used by `!queue`), exposed as
  `{queue.position}` and `{queue.wait}` on `SongRequest.Added`. `!queue` from a requester shows "You're
  #4 with Song", then the next 3 songs. The lost-at-provider notice becomes a toned, re-wordable slot
  sent on the request's own platform.
  Files: `SongRequestBuiltin.cs`, `MusicBuiltins.cs`, `SongRequestLostAtProviderChatNotice.cs`, tone catalogue.
  Depends: none.
  Done-when: with 3 queued tracks of 4 min and a playing track with 0:30 left, a new request replies "#4,
  about 13 min". `!queue` returns own position plus exactly 3 next entries. An overridden lost-at-provider
  line is what reaches chat.
- **S-UF-V3a** [fix] Giveaway open, batched entries and rejections are announced in chat.
  Build: on open: "Giveaway open: type !join to enter. Followers only, ends in 5 min." (eligibility and
  end time from the giveaway). Every 15 s, while new entries arrive: "Ana, Bo and 12 others are in. 54
  entries so far." A rejected entry gets one reply per viewer per giveaway naming the reason ("You need
  to follow to enter."). Each line is a re-wordable slot. This discharges the "open announced" half of
  usability-inventory Part C #21 (V-B3).
  Files: a giveaway chat announcer (open, entry batch, rejection), `GiveawayKeywordListener.cs`, tone catalogue.
  Depends: S-UF-V6a.
  Done-when: a test opens a giveaway (one open line), feeds 14 entries in 15 s (one batch line with the right
  count and names), and has the same ineligible viewer try twice (one rejection line).
- **S-UF-V3b** [fix] A giveaway claim and a missed claim are announced, and a missed claim redraws.
  Build: "Ana claimed the prize. Congrats!" No claim in time gives "No claim from Ana. Drawing again…",
  then the next draw.
  Files: `GiveawayKeywordListener.cs`, `GiveawayClaimSweepWorker.cs`, announcer.
  Depends: S065-remaining (draw announcement).
  Done-when: a test claims within the window (one claim line, status Claimed). With the window expired, the
  sweep posts the no-claim line and records a new drawn winner.
- **S-UF-V3c** [fix] Live games report joins, a full round and the result in chat as well as on the overlay.
  Build: joins use the same 15 s batch line. A full round says "The heist is full (12/12)" once. The
  result gets one summary line in chat. `LiveGameTransition` gains a chat line.
  Files: `LiveGameTypes.cs`, `LiveGameEngine.cs`, each live game's resolve step, tone catalogue.
  Depends: S-UF-V6a.
  Done-when: a heist test with `MaxPlayers=12` sends exactly one "full (12/12)" line when the 13th joins,
  one batch join line per 15 s, and one result line on resolve.
- **S-UF-V5a** [fix] `!leaderboard` shows display names, and every amount line names the currency.
  Build: the ranking resolves each account's viewer display name (falls back to the login, never an
  id). Game won/lost/balance lines and other amount lines use `CurrencyName`/`CurrencyNamePlural`: "You
  won 120 Nomz on slots. Balance: 1,360 Nomz." Amounts use thousands separators.
  Files: `EconomyLeaderboardService.cs`, `LeaderboardBuiltin.cs`, `GameBuiltins.cs`, tone catalogue.
  Depends: none.
  Done-when: a test with seeded viewers asserts the leaderboard line contains their display names and no
  numeric id. A slots win line ends "Balance: 1,360 Nomz" with currency "Nomz".
- **S-UF-V5c** [fix] `!commands` lists the 8 most-used commands the viewer can run.
  Build: rank by recorded usage (command usage counts), filtered by the caller's permission, top 8, in
  one line.
  Files: `CommandsBuiltin.cs`, command-usage read. Depends: none.
  Done-when: a test with 12 runnable commands and usage counts returns exactly the top 8 in usage order,
  excluding a moderator-only command for a viewer.
- **S-UF-V7a** [fix] A viewer is greeted at most once per stream.
  Build: one per-stream greeting gate shared by first-time chatter, returning chatter and session-first
  message (cleared on `stream.online`, like `SessionChatters`). The first greeting that fires wins.
  Watch-streak milestones are celebrations, not greetings, and are not gated.
  Files: `EngagementTriggerSources.cs`, `ChatMessageHandler.cs` (session-first), a shared greeting gate.
  Depends: none.
  Done-when: a test with all three greetings enabled has a first-time viewer chat twice in one stream.
  Exactly one greeting line is sent; after a new `stream.online`, the returning greeting fires once.
- **S-UF-V7b** [fix] Every recognition line has toned default copy and can be re-worded per tone.
  Build: `EventResponseToneCatalog` entries for `engagement.first_time_chatter`, `returning_chatter`,
  `session_first_message`, `watch_streak` and `modiversary`, in every tone, with their variables. An
  enabled recognition response with no authored text then types a line (F5's pre-checked defaults need
  this).
  Files: `EventResponseToneCatalog.cs`. Depends: none.
  Done-when: a test enables each engagement type with no message and asserts the executor sends the toned
  default with the viewer's name resolved, and an override per tone replaces it.
- **S-UF-O3a** [fix] The channel-wide rotate rotates every OBS source with the same 15-minute grace and says how many.
  "Rotate token" rotates each widget's own token through the existing grace path and the channel token with
  a new `PreviousOverlayToken` + expiry on `Channel` (BOTH migration sets), so every old URL keeps working
  for 15 minutes. The confirm states the real count: "Rotate the token for all 7 OBS sources?" with the
  button **Rotate token**; the response returns each source's old URL, new URL and the expiry.
  Files: `ChannelService.cs`, `WidgetService.cs`, `Channel` entity + both migration sets, overlay token
  resolution (`WidgetService.cs:1612-1655`, `LiveOpsController.cs:449`), `ChannelsController.cs`,
  `openapi/v1.json`, `WidgetsController.kt`, `WidgetsScreen.kt`, strings.
  Depends: none.
  Done-when: Infrastructure tests assert that after a rotate the old channel token and every old widget token
  still resolve until expiry and stop resolving after it (fake clock), and the new ones resolve; a jvmTest
  asserts the confirm names the enabled-source count.
- **S-UF-O4b** [fix] A row's **Test** fires only at that widget, never every overlay on stream.
  `WidgetTestEventRequest` gains an optional `WidgetId`; when set, the sample goes to that widget only and
  the reach line describes that widget; the row and the editor preview always send it. The untargeted form
  stays for the channel-level test.
  Files: `WidgetTestEventController.cs`, `WidgetAlertDispatch`, `openapi/v1.json`, `WidgetsApi.kt`,
  `WidgetsController.kt`.
  Depends: none.
  Done-when: a hub-capture Api test with two follow-subscribed widgets fires a targeted test and asserts one
  delivery to the target and none to the other; the untargeted call still reaches both.
- **S-UF-O4c** [fix] Test alerts use a real recent viewer's name.
  Today samples render "TestFollower", "TestRaider" on stream. Fill the sample's display name, login and
  avatar from the channel's most recent chatter (fallback "Ana"), keeping the typed sample shape.
  Files: `WidgetTestSamples.cs`, `WidgetTestEventController.cs`.
  Depends: S-UF-O4b.
  Done-when: an Api test with a seeded recent chatter asserts the follow sample carries that viewer's display
  name and avatar; with no chatters it carries "Ana".
- **S-UF-O5a** [fix] Stopping the stream confirms with the real reach; stopping a recording waits 5 s with Undo.
  **Stop streaming** opens "End the stream for 1,234 viewers?" (live viewer count) with the button **End
  stream** (X2 step 3). **Stop recording** uses the 5-second delayed send with a visible countdown and Undo
  (X2 step 2); nothing is sent to OBS until the countdown ends.
  Files: `ObsScreen.kt`, `feature/obs/state/ObsController.kt`, strings.
  Depends: S-UF-X1, S-UF-X2 (delayed-send component).
  Done-when: jvmTests: Stop streaming calls nothing until **End stream** is pressed and the dialog shows the
  viewer count; Stop recording followed by Undo within 5 s sends no request, and without Undo sends exactly one
  after 5 s (fake clock).
- **S-UF-O5c** [fix] Rotating the bridge token keeps the old one working for 15 minutes.
  `ObsConnection` gains `PreviousBridgeToken` + expiry (BOTH migration sets); the bridge accepts either until
  expiry; the button confirms (X2 step 3, "Rotate the bridge token? The bridge reconnects within 15
  minutes.") and the page shows the countdown until the bridge reconnects with the new token.
  Files: `ObsConnectionService.cs`, `ObsConnection` + both migration sets, bridge auth, `ObsScreen.kt`.
  Depends: none.
  Done-when: Infrastructure tests (fake clock) assert the old token authenticates the bridge before expiry and
  is refused after, and the new one works throughout.
- **S-UF-F7a** [fix] Sign-in and reconnect errors name the real cause and offer the action that fixes it.
  An unreachable server says "Can't reach your bot server at <host>." with Retry, plus **Use a different
  server** on desktop, and always Sign out. An encryption-key change (`decrypt_failed`) says "Your bot's saved
  sign-ins were reset because its encryption key changed." with Reconnect Twitch, then Reconnect bot account.
  A device-code expiry says "That code expired after 10 minutes." with **Get a new code**; a denial says
  "Twitch says access was declined." with **Try again**.
  Files: app `feature/connect/**`, `feature/shell/ui/ReauthDialog.kt`, strings (en+nl).
  Depends: none.
  Done-when: a jvmTest drives `ConnectController` with an unreachable status, a `decrypt_failed` health read,
  an expired poll and a denied poll, and asserts each `ConnectError` variant and its rendered copy and action.
  No path still renders `connect_error_auth` for an unreachable host.
- **S-UF-F7b** [fix] A returning user with a valid session sees the shell at once, with skeleton content.
  Remove the `SPLASH_HOLD_MS` minimum (`App.kt:59,111`). While the session restores and `/effective/me`
  resolves, render the shell frame with skeleton content in place of `SplashScreen`. The fail-closed rule
  stays: no role-gated page renders before access resolves.
  Files: app `App.kt`, `feature/shell/ui/ShellScreen.kt`.
  Depends: none.
  Done-when: a test with a fake clock shows a restored session reaches the shell destination without waiting
  1.2 s, and no management page content composes before `ShellAccess.Resolved`.
- **S-UF-F7c** [fix] The Backend URL field shows only in the desktop app.
  Gate the `AppTextField` at `ConnectScreen.kt:209-216` on the same `discoverySupported` flag as the saved
  connections.
  Files: app `feature/connect/ui/ConnectScreen.kt`.
  Depends: none.
  Done-when: a compose test renders ConnectScreen with `discoverySupported=false` and finds no Backend URL
  node; with true it is present.
- **S-UF-A1c** [fix] Deleting a command, timer, trigger, quote or random list runs at once with a 10 s Undo.
  Today each delete is a "can't be undone" `ConfirmDialog` (`CommandsScreen.kt:365-375`; strings 2194),
  although every one of these rows is soft-deleted server-side. Add an undelete route per entity
  (`POST .../{id}/restore`, clears `DeletedAt`, refuses a name now taken by another row), delete immediately,
  and show "Deleted !socials · Undo" for 10 s. When the item has dependents (pipeline, timer, reward), the
  existing blast-radius dialog lists them first and the delete still ends in the Undo toast.
  Files: `Api/Controllers/V1/{Commands,Timers,ChatTriggers,Quotes,PickLists}Controller.cs` + services,
  `openapi/v1.json`, the five controllers/screens in `app`.
  Depends: S-UF-X1 (toast action slot), S-UF-A1a.
  Done-when: per entity an Api test deletes then restores and asserts the row is back with its fields and
  is matched again by the chat handler (commands: `!socials` answers again); a jvmTest asserts delete
  emits a 10 s feedback carrying an Undo action that calls restore.
- **S-UF-M5b** [fix] Banning in every moderated channel confirms with the count and a required reason, and reports per-channel results.
  Build: the all-channels scope opens its own confirm, "Ban Ana in 14 channels?", with a required
  reason and a button that names the act. The result toast reads "Banned in 13 of 14 channels · 1
  failed", with details. This supersedes the `ChatController.ban` partial-failure item in
  S-AUDIT-REMAINDER (6).
  Files: `ChatScreen.kt` (`BanDialog`), `ChatController.kt`, the moderated-channel count read.
  Depends: S-UF-X1.
  Done-when: a test with a fake result of 13 ok and 1 failed renders "Banned in 13 of 14 channels · 1
  failed" and lists the failed channel. The confirm button stays disabled until a reason is entered.
- **S-UF-M5c** [fix] Clear chat and nuke report their result; nuke's toast carries Revert.
  Build: clear chat keeps its confirm ("Clear all messages for everyone in chat?"), and a success toast
  follows (silent today). The nuke result toast carries Revert. The History row keeps Revert, and the
  target in the confirm shows the display name, not the raw user id
  (`ModerationScreen.kt:2567` passes `userId` to `moderation_nuke_confirm_message`).
  Files: `ModerationController.kt`, `ModerationScreen.kt`. Depends: S-UF-X1.
  Done-when: a controller test asserts a success feedback after clear chat. A nuke result toast's Revert
  calls `revertNuke(batchId)`, and the confirm text contains the display name.
- **S-UF-T5a** [fix] Viewer text is cleaned before it is spoken, and a paid message over the limit is
  shortened instead of rejected.
  Build: before the lexicon, viewer text passes these rules in order:
  1. cheermotes and emote codes are removed (using the platform's message fragments);
  2. URLs become "link";
  3. any character repeated more than 3 times collapses to 3;
  4. an all-caps message is lower-cased.

  A paid request (redemption or cheer) over the effective cap is cut at the last whole word before the cap and
  ends with "…". A free command still gets the S-UF-T6b length reply. The approval queue and the caption show
  the cleaned text.
  Files: a new `TtsTextCleaner` (Infrastructure/Tts), `TtsDispatchService.cs`, `CheerEventHandler.cs` (pass
  fragments).
  Depends: S-UF-T6a (request source decides paid vs free).
  Done-when:
  - table tests: "Cheer500 heyyyyyy https://x.y" → "heyyy link";
  - "STOP SHOUTING" → "stop shouting";
  - a 260-char paid message at cap 200 dispatches ≤200 chars ending "…" at a word boundary;
  - the queue row's text equals the dispatched text.
- **S-UF-T5b** [fix] **Read usernames** and **Skip bot messages** do what they say.
  Today both are saved and never read (`TtsConfig.cs:72-74`, no dispatch reader).
  Build: Read usernames prefixes "Ana says:" to viewer-sourced lines when on. Skip bot messages drops lines
  whose author is a known bot (the channel's bot account, the platform's known-bot list) when on.
  Files: `TtsDispatchService.cs`.
  Depends: S-UF-T5a (rule order).
  Done-when: with Read usernames on, a viewer line dispatches as "Ana says: ..." and a bot-originated line does
  not; with Skip bot messages on, a request from the bot account emits a rejected event `bot_author` and no
  `TtsSpeak`.
- **S-UF-T8a** [fix] Every TTS request carries the triggering viewer's real standing and bits, and bot lines
  skip the who-can and bits gates.
  Build: reward redemptions set `user.role` (resolved standing) and `user.bits` = 0; cheers set `user.bits`;
  every other viewer source carries the same keys. Requests whose source is a bot line (S-UF-T6a's source:
  event response, shoutout, quote, script, test) bypass `MinPermission` and `MinBitsToTts`.
  Files: `RewardRedeemedHandler.cs`, `CheerEventHandler.cs`, `TtsDispatchService.cs`, `QuoteBuiltin.cs`,
  `ScriptHostBridge.cs`, `ShoutoutAction.cs`.
  Depends: S-UF-T6a (source kind).
  Done-when: on a "subscribers" channel a subscriber's redemption speaks and a stranger's is rejected
  `standing_gate`; on a 100-bit channel a 100-bit cheer speaks; with both gates set, `!quote` with TTS and a
  shoutout still speak.
- **S-UF-T8b** [fix] The builtin "Also read the reply out with TTS" switch appears only on builtins that honour
  it.
  Build: the builtin list DTO gains `supportsTts`, true where the builtin reads `context.SpeakWithTts`
  (`!quote` today). The dialog hides the switch elsewhere, and `SetSpeakWithTtsAsync` refuses an unsupported
  builtin. A new builtin that adds support flips the flag in the same commit.
  Files: `Infrastructure/Commands/BuiltinCommandService.cs`, the builtin DTO + snapshot,
  `BuiltinDetailDialog.kt`.
  Depends: none.
  Done-when: a jvmTest shows the switch on `!quote` and not on `!uptime`, and a server test proves enabling TTS
  on `!uptime` returns VALIDATION_FAILED.
- **S-UF-F2a** [fix] The self-host wizard is two server-tracked steps, and onboarding completes only on a
  streamer sign-in.
  The wizard contract shrinks to `twitch_app` and `streamer_sign_in`. In `twitch_app`, the shared app is the
  recommended action and BYOC is secondary. `platform_bot`, `spotify`, `discord` and `youtube` leave the
  wizard: their credential routes stay, and are reached from Integrations. The server saves the wizard
  position after every step, and the non-secret typed values with it (a saved secret comes back as "saved",
  never echoed). `OnboardingComplete` becomes true only once a streamer session has been established on this
  deployment, not on `HasTwitchDecision`.
  Files: server `SetupWizardDtos.cs`, `SystemController.cs` (status + a wizard-progress record), a migration
  in BOTH sets if progress is persisted as an entity, `openapi/v1.json`.
  Depends: none.
  Done-when: Api tests cover it. After the Twitch decision is saved, `GET /system/status` still says
  `onboardingComplete=false`, and `GET /system/setup` returns `currentStep=streamer_sign_in` with the
  client id restored and no secret value. After a streamer sign-in it says `true`. The wizard lists no
  `platform_bot` step.
- **S-UF-F2b** [fix] The wizard UI has two steps, resumes where it was, and asks no basics questions.
  Step 1: **Use the shared NomNomzBot app (recommended)** is the pre-selected primary button. "Use my own
  Twitch app" is collapsed, with the line "For full independence from NoMercy. Takes about 5 minutes on
  dev.twitch.tv." Expanding it shows numbered steps, the exact redirect URL and a Copy button. Step 2 is the
  streamer sign-in. The review step is removed. The prefix is `!`, the language comes from the browser
  locale and the timezone from the browser's zone, all sent at finish. In Settings, language becomes a
  dropdown and timezone a searchable zone picker.
  Files: app `feature/setup/**`, `App.kt:116-136`, `feature/settings/ui/SettingsScreen.kt:1081-1096`, strings.
  Depends: S-UF-F2a; S-SCHEDULE-TZ (the zone picker it introduces).
  Done-when: a jvmTest shows a fresh controller over a server reporting `currentStep=streamer_sign_in` opens
  on step 2 with the typed client id filled. finish() sends the browser's locale and zone. The Settings
  timezone field rejects a zone that is not in the list.
- **S-UF-F3a** [new] The server reports bot readiness live and observes the first `!ping` reply with its
  latency.
  Add a per-platform bot readiness read (`joining`, `in_chat` = the chat-read EventSub subscription is
  enabled, `moderator` / `not_moderator`) and push its changes on the dashboard hub, including the moment
  `channel.moderator.add` names the bot. Add `POST /channels/{id}/onboarding/say-hi`, which sends an
  editable line, defaulting to "NomNomzBot is here. Try !commands". When the broadcaster's `!ping` is
  answered, push `OnboardingPingObserved` with the latency from the inbound message timestamp to the send
  acknowledgement. Persist `FirstReplyConfirmedAt` on the channel. The H2 step 2 reads that field.
  Files: server Identity (bot status), Chat (the ping observation), `DashboardNotifier`, a `Channel` column
  in BOTH migration sets, `openapi/v1.json`, `HubEvent.kt`.
  Depends: S-UF-F1a.
  Done-when: Infrastructure tests prove three things. A `channel.moderator.add` event for the bot pushes
  `moderator`. say-hi sends exactly one chat line with the given text. A broadcaster `!ping` whose reply is
  acknowledged pushes `OnboardingPingObserved` with a positive latency and stamps `FirstReplyConfirmedAt`
  once; a second ping does not restamp it.
- **S-UF-F3b** [new] Onboarding ends on "Your bot is in your chat" with live rows, mod help, Say hi and a
  confirmed `!ping`.
  The last onboarding screen has one row per platform: "Joining chat…", then "In chat", then "Moderator"
  or "Not a moderator yet", updated from the hub with no polling. When the bot is not a moderator, the row
  shows `/mod <botlogin>` with Copy and "Moderators aren't slowed down by Twitch's chat limits."; it turns
  green on the push. **Say hi in chat** shows the line arrive in a small embedded chat. Then comes the prompt
  "Now type !ping in your chat.", then "It works. The bot answered in 0.4 s." with the real latency. Last,
  **Set up alerts** (primary, to S-UF-F5b) and **Go to dashboard**. "I'll do this later" skips the screen
  and leaves Get started step 2 open.
  Files: app new `feature/onboarding/`, `App.kt`, `ChatController` reuse for the embedded chat, strings.
  Depends: S-UF-F3a, S-UF-F1b, S-UF-F2b.
  Done-when: a jvmTest feeds hub events. A `moderator` push turns the row green. `OnboardingPingObserved(412ms)`
  renders "0.4 s" and enables both buttons. Skip leaves `FirstReplyConfirmedAt` null. On the deployed SaaS
  box, a fresh streamer reaches the confirmed `!ping` within 2 minutes of the first click, with a timed
  rendered-client check.
- **S-UF-F5b** [fix] A "Set up alerts" screen names every alert chat line that is on, with toggles and a
  rendered sample.
  After S-UF-F3b, and from Get started, one screen lists the core alert lines that are on by default (follow,
  sub, gift sub, resub, cheer, raid). Each row has its own toggle and the line it produces, rendered in the
  channel's tone with a sample name, for example "Welcome to the raid, Ana and her 12 viewers!". Below them,
  **Welcome first-time chatters** and **Celebrate watch streaks** are pre-checked; returning-chatter greetings
  stay unchecked. Confirming writes the channel rows (`FollowsPlatformDefault=false`). Overlay output and
  sounds for these events stay off.
  Files: server an `event-responses/first-run` read (rendered sample per type, through the real tone
  resolver) and a batch write; app new screen, strings.
  Depends: S-UF-F3b for the entry point (the screen also stands alone from Get started).
  Done-when: an Api test shows the sample for `channel.raid` comes from `EventResponseToneCatalog` in the
  channel's tone with the sample name substituted. Confirming the defaults leaves the six core types enabled,
  `engagement.first_time_chatter` and `engagement.watch_streak` enabled, `engagement.returning_chatter`
  disabled, and no overlay or sound output enabled.
- **S-UF-F6** [fix] Turning on a feature that lacks a Twitch scope opens an inline permission step, then the
  toggle completes.
  Today `FeatureService.cs:194-224` enables a feature whatever the grant, so it fails later, at use. Change:
  enabling a feature whose `RequiredScopes` are not all granted returns `SCOPES_REQUIRED` with the missing
  scopes and a plain-language reason. The row then shows "Channel points needs permission to read and manage
  your rewards on Twitch." with **Allow on Twitch**, which runs the widened re-auth. When the grant returns
  the toggle completes by itself; cancelling leaves it off. Scope strings move behind "Technical details".
  The Integrations banner, Settings White-label and Features link to the one Settings Permissions view
  instead of repeating it.
  Files: server `Platform/FeatureService.cs`, `FeaturesController`; app `feature/features/**`,
  `feature/settings/**`, `feature/integrations/**`, strings.
  Depends: none.
  Done-when: an Infrastructure test shows enabling `channel_points` without its scope leaves `IsEnabled`
  false and returns the missing set. With the scope it turns on. A jvmTest shows a re-auth that comes back
  with the scope completes the pending toggle without a second click, and a cancel leaves it off.
- **S-UF-H2** [fix] Get started shows five steps with a progress bar, each completed from real state.
  The steps:
  1. Signed in (always done, so the bar starts at 1 of 5).
  2. See the bot answer in your chat (`FirstReplyConfirmedAt`, F3).
  3. Add your alert overlay to OBS (heartbeat, O1).
  4. Turn on a follow alert (`channel.follow` response enabled, own or followed default).
  5. Make your first custom command (`presetKey == null`, F5c).
  Each step deep-links to its exact control and completes only from real state. "Build a pipeline" is
  removed. "Hide for now" hides the card for 7 days. At 5 of 5 the card shows "You're set up" once, then
  disappears for good.
  Files: server a `GET /channels/{id}/get-started` read computing the five, plus hide-until and completed-at
  fields (BOTH migration sets); app `HomeController.kt`, `HomeScreen.kt` `FirstRunChecklistCard`, strings.
  Depends: S-UF-F3a, S-UF-F5c, S062 (the overlay presence signal).
  Done-when: an Api test shows a fresh channel reads 1 of 5 and a channel holding only starter presets keeps
  step 5 open. A jvmTest shows "Hide for now" suppresses the card until a fake clock passes 7 days, and 5 of
  5 shows the message once and then no card.
- **S-UF-F4b** [fix] The bot account is an optional choice shown as two rendered chat lines, with an
  account confirmation step.
  New channels get `BotLinePrefix = "*"` while no dedicated bot is connected (`ChannelOnboardingWriter`). The
  bot account is offered as an optional Get started step and on Integrations. Both offer it as a choice
  between "<Streamer>: * Thanks for the follow, Ana!" (your account, with marker) and "NomNomzBot: Thanks for
  the follow, Ana!" (separate bot account), rendered with the real names. After each sign-in the screen shows
  "Signed in as <login>. Is this your bot account?" with **Yes** and **Use a different account**. The
  instructions say "Open twitch.tv/activate in a private window and log in as the bot there."
  Files: server `Identity/ChannelOnboardingWriter.cs`; app `feature/integrations/**`, `feature/home/**`
  (Get started), strings.
  Depends: S-UF-F4a, S-UF-F2a (the bot step leaves the wizard), S-UF-H2.
  Done-when: an Infrastructure test shows a freshly onboarded channel with no bot gets `*` on its first bot
  line. A jvmTest shows **Use a different account** disconnects the just-connected bot and restarts the
  sign-in, and `BOT_IS_STREAMER` renders the refusal copy.
- **S-UF-T2a** [fix] **Send a test line** reports what the OBS source did, not that a request was sent.
  Today the test reports "Test sent to the overlay" whether or not a page played it (`strings.xml:809`,
  `TtsController.kt:237-252`). After `e95e7417d`, audio goes to at most one page, and nothing comes back.
  Build: the test line carries a cue id. The result reads "Played on 1 OBS source" only when the audio page
  reports that cue started (the signal from S-UF-T9a). If no page can play audio, it reads "No OBS source
  played it. Add the TTS source in OBS." The button shows progress while waiting (X1); the wait times out after
  10 s (a number the spec does not set).
  Files: `Api/Controllers/V1/TtsConfigController.cs` (overlay/test), `feature/tts/state/TtsController.kt`,
  `TtsScreen.kt` OverlayCard, strings.
  Depends: S-UF-T9a.
  Done-when: a controller test with a fake audio page acks the cue and the response says played on 1 source; a
  test with no page open says no source played it; and a jvmTest asserts each rendered sentence.
- **S-UF-T3a** [fix] Every TTS play button makes a sound in the dashboard, and **Use** sets the channel voice
  at once.
  Today Preview without a `previewUrl` and **Play** in Test voice both synthesize, then show text only
  (`TtsScreen.kt:2475-2480`, `:1064-1067`). Test voice hides on a blank voice (`:2421`). **Use** only fills a
  field (`:497`).
  Build:
  - Every play button plays the `previewUrl` if present, otherwise the returned `audioBase64` as a data URI
    through the existing `playSoundPreview` expect/actual (`core/io/SoundPreviewPlayer.kt:19`).
  - Test voice is always visible and names the effective voice. When `followsPlatformDefaultVoice` is true it
    reads "Platform default: Jenny (en-US)".
  - **Use** saves the channel voice immediately (`UpdateTtsConfigDto.DefaultVoiceId`) and shows "Channel voice
    is now Jenny · Undo". Undo restores the previous voice, or the platform-default follow flag.
  Files: `TtsScreen.kt`, `TtsController.kt`, `SoundPreviewPlayer` actuals, strings.
  Depends: S-UF-X1 (toast action slot for Undo).
  Done-when:
  - a jvmTest with a fake player asserts that Preview on a voice without `previewUrl` plays the returned data
    URI;
  - **Use** issues one config PUT, and Undo issues the inverse PUT (state asserted on the fake API);
  - a platform-default channel renders "Platform default: ...".
- **S-UF-T3b** [fix] Voices are picked from a searchable list with name, language, gender and a play button,
  never typed as ids.
  Today the channel voice is a free-text id field (`TtsScreen.kt:2200-2216`), and per-viewer assign also takes
  a typed voice id (`TtsScreen.kt:1490-1497`).
  Build: one `VoicePickerField` backed by `GET /tts/voices` search (paged). Each row shows name, language,
  gender and a play button (sound as in S-UF-T3a). It replaces both fields; S-UF-T10's viewer card reuses it.
  Files: `core/designsystem` (picker) or `feature/tts/ui`, `TtsScreen.kt`.
  Depends: S-UF-T3a.
  Done-when: a jvmTest types "jen", picks "Jenny (en-US, female)", and the saved config carries that voice's
  id. No `AppTextField` for a voice id remains in `feature/tts`.
- **S-UF-H1a** [fix] Home's live numbers keep moving: uptime ticks, viewers update at least every 60 s,
  and the layout swaps on status change.
  On `StreamStatusChanged`, Home re-derives live state with no reload: `startedAt`, the viewer count and the
  live platforms. Uptime ticks every second on the client from `startedAt`. The server pushes the viewer
  sample to the dashboard hub at most 60 s apart while live (the poll interval drops to 60 s, or the
  `StreamViewerCountSampledEvent` is pushed). The Prep and Live layouts swap within 2 s of the push, with a
  150 ms crossfade and no other animation.
  Files: server `Stream/Jobs/StreamStatusPollingService.cs`, a hub broadcaster, `openapi/v1.json`; app
  `HomeController.kt`, `HomeScreen.kt`, `HubEvent.kt`.
  Depends: none.
  Done-when: an Infrastructure test shows two live polls 60 s apart push two viewer samples. A jvmTest shows
  an online `StreamStatusChanged` sets `startedAt` and the live layout, uptime advances with a fake clock,
  and an offline push returns to Prep.
- **S-UF-H1c** [fix] The Prep layout shows a computed Ready-to-go-live checklist, the next stream editor
  and the last stream recap.
  **Ready to go live** rows are computed from real state, never ticked by hand, and each failing row has a
  **Fix** link to its exact control:
  - the bot is in chat on each connected platform;
  - every enabled overlay loaded in OBS in the last 24 h;
  - Spotify, Discord and TTS are healthy;
  - title and category are set;
  - the bot token is valid.
  **Next stream** edits title, category and tags in place. **Last stream recap** shows duration, peak
  viewers, new followers, new subs, clips, the top 5 chatters and the top command. **Get started** (H2) shows
  while unfinished.
  Files: server a `dashboard/readiness` read and a `dashboard/last-stream` read; app `feature/home/**`.
  Depends: S-UF-H1a, S-UF-F3a (bot-in-chat state), S062 (the overlay presence signal), S-UF-H2.
  Done-when: an Api test shows a channel with an enabled overlay unseen for 25 h gets a failing overlay row
  with its deep link, and that a fresh overlay load clears it. A compose test renders the recap numbers from
  the read.
- **S-UF-H3a** [fix] Home hides actions the role cannot run and shows live-only actions only while live.
  An action whose key the caller does not hold is not rendered. Raid, Run ad, Clip and Mark moment render
  only while live.
  Files: app `feature/home/ui/HomeScreen.kt` (`GatedQuickAction`, `QuickActionsCard`).
  Depends: none.
  Done-when: a compose test as a Moderator without `live-ops:ads:write` finds no Run ad node. Offline, a
  Broadcaster finds no Raid, Ad, Clip or Mark moment node; live, all four render.
- **S-UF-H3b** [fix] Each live action sits on its safety-ladder step, with real numbers, Undo windows and
  in-dialog results.
  - **Edit title**: the dialog stays open until the platforms confirm, then the toast "Title updated on
    Twitch, Kick". A failure shows inside the dialog with Retry.
  - **Mark moment, Clip**: run on press. The clip toast carries the link as a real link with Copy.
  - **Start poll or prediction**: sent on submit.
  - **End poll**: "Ending poll in 5 s · Undo".
  - **Cancel prediction**: confirms "Refund <sum of outcome channelPoints> points to <sum of users>
    viewers?" (from `LiveOpsPredictionOutcome`), and the button reads **Refund and cancel**.
  - **Run ad**: the length picker defaults to the channel's last used length (persisted server-side), then
    "Ad starts in 5 s · Undo".
  - **Raid**: starts at once. The live strip shows the countdown with **Cancel raid** until it fires.
  Files: app `feature/home/**`, `feature/liveops/state/LiveOpsController.kt`; server last-ad-length on the
  channel (BOTH migration sets).
  Depends: S-UF-X1, S-UF-X2.
  Done-when: jvmTests prove four things. End poll followed by Undo within 5 s sends no end call. Cancel
  prediction shows the summed numbers and sends nothing until confirmed. Run ad sends the last used length
  after 5 s. A failed title update keeps the dialog open with the error.
- **S-UF-H3c** [fix] Raid search finds any channel by name and, before typing, lists followed live channels
  by viewers.
  Add a raid-target search over Helix Search Channels, and a followed-live list over Get Followed Streams.
  The list needs `user:read:follows`, asked for just in time by the F6 flow when missing.
  Files: server `LiveOpsController` or `StreamController` routes over the existing `ITwitchSearchApi` and
  `ITwitchStreamsApi.GetFollowedStreamsAsync`, `openapi/v1.json`; app `HomeController.searchRaidTargets`,
  `RaidDialog`.
  Depends: S-UF-F6.
  Done-when: an Api test with a fake Helix returns a channel that never chatted in this channel, and returns
  the followed-live list sorted by viewer count. Without the scope it returns `SCOPES_REQUIRED`.
- **S-UF-H3d** [fix] Edit title tags are chips with autocomplete.
  Files: app `HomeScreen.kt` `ChangeTitleDialog`, a tag-suggest source.
  Depends: none.
  Done-when: a compose test adds two tags as chips, removes one, and saves exactly the remaining tag list.
- **S-UF-H4** [fix] Home and the sidebar read one attention store, and severity alone decides how loud an
  item is.
  Home's inbox reads `graph.attentionController.items`. Its own fetch and its `actionRequired` field go,
  and a dismiss updates both placements from the one store at once.
  - **Critical** (only while live): the bot is out of chat on any platform, an enabled overlay
    disconnected, or the bot token died. It raises a toast that stays until dismissed, with an optional
    sound, off by default.
  - **Action** (held AutoMod, queues past 60 s): badge and inbox row only.
  - **Info**: inbox row only, never a badge.
  While live, the Reauth modal becomes a Critical item with **Reconnect Twitch**. Offline it stays a modal.
  Files: app `feature/home/**`, `feature/attention/**`, `feature/shell/ui/ReauthDialog.kt`; server the
  source severities (`critical` only while live; an `action` level in place of `warning` where the spec
  says so).
  Depends: none.
  Done-when: a jvmTest dismisses on Home and the sidebar count drops in the same frame, with no second fetch.
  While live, a dead-token health read raises no modal and adds a Critical item plus a sticky toast; offline
  it raises the modal. An Info item adds no badge.
- **S-UF-H1b** [fix] The Live layout leads with a live strip, the attention inbox, live actions, the running
  poll and a collapsed feed.
  Top to bottom:
  1. **Live strip**: LIVE pill, ticking uptime, viewers in large type with the delta against 5 minutes ago,
     one chip per live platform, and the next ad as "Ad in 4:12" with inline **Snooze**.
  2. **Needs you now**: the H4 store, shown only when it holds items.
  3. **Live actions**: Mark moment, Clip, Poll, Prediction, Run ad, Raid, Edit title. Each shows its key
     letter (M, C, P, R, A, D, T), and the letters work as shortcuts.
  4. **Active poll or prediction**: live bars per option, time left and **End**. This replaces
     `HomeScreen.kt:1188-1205` and the separate Chat poll card.
  5. **Two columns**: on the left, the activity feed with identical consecutive events collapsed to one row
     ("<name> redeemed TTS ×12, last 21:14") and time of day, not date; on the right, Now playing (title,
     requester, **Skip**) and the top commands this stream.
  6. **This stream so far**, one quiet row: new followers, new subs, bits, chatters. It replaces the 8 tiles.
  Files: app `feature/home/**`; server a per-stream command-use read.
  Depends: S-UF-H1a, S-UF-H4, S106 (the poll, prediction and ad pushes).
  Done-when: a compose test of a live state renders the countdown from `nextAdAt` and **Snooze** calls
  `snoozeNextAd`. Twelve identical redemptions render one row with "×12". A poll vote push moves its bar. No
  tile row renders while live.
- **S-UF-M3** [fix] Chat and Multi-Chat stop jumping to the newest line while a moderator aims.
  Today both feeds snap to the newest line on every message (`ChatScreen.kt:324-326`,
  `MultiChatScreen.kt:384-386`), so during a raid the line being acted on moves away. Build: auto-scroll
  pauses while the pointer is over the feed, the user has scrolled up, a line menu or the user card is
  open, or keyboard mode has a selection. While paused, a bottom pill counts new lines ("27 new
  messages") and a click resumes. Auto-scroll resumes 3 s after the pointer leaves, unless the user
  scrolled up. One shared feed-follow state used by both screens.
  Files: `ChatScreen.kt`, `MultiChatScreen.kt`, a shared follow-state helper in `feature/chat/ui`.
  Depends: none.
  Done-when: a UI test with the pointer over the feed appends 27 lines. The first visible item does not
  change and the pill reads "27 new messages". Clicking the pill shows the last line. With the pointer
  gone for 3 s, following resumes. After a scroll-up, it does not.
- **S-UF-M4a** [fix] A moderated chat line changes in place, attributed, on every moderator's screen.
  Build: no feed reload after an action. A deleted message becomes "Message deleted by Ana", shown to
  moderators only, with the original text revealed on click (today it is filtered out:
  `ChatController.kt:258-264`). A timed-out or banned author's lines turn muted and carry "Timed out 10 m
  by Ana" or "Banned by Ana". Driven by the hub, so every moderator's dashboard shows the same tag.
  Decode `moderatorDisplayName` in `HubModAction`. Have Chat and Multi-Chat consume `ModAction`. Add the
  deleting moderator's display name to the `message_deleted` payload (it carries only `deletedByUserId`:
  `feature/chat/state/ChatModerationPayloads.kt:22-26`).
  Files: `HubEvent.kt`, `ChatController.kt`, `MultiChatController.kt`, `ChatScreen.kt`, `MultiChatScreen.kt`,
  the message-deleted hub broadcaster. Depends: none.
  Done-when: a controller test feeds a `ModAction{action=timeout,moderatorDisplayName=Ana}` push and
  asserts the author's lines are marked "Timed out 10 m by Ana" with no `messages()` refetch. A
  `message_deleted` push marks the line instead of removing it.
- **S-UF-M4b** [fix] Timeout and ban from chat carry a 10-second Undo that runs the real inverse.
  Build: the action's result toast carries Undo for 10 s. Undo calls remove-timeout or unban, and the
  tag updates to "Undone by Ana" on every dashboard (from the `UserUnbanned` push).
  Files: `FeedbackMessage.kt` (consumes the X1 action slot), `ChatController.kt`, `MultiChatController.kt`.
  Depends: S-UF-M4a, S-UF-X1 (toast action slot).
  Done-when: a test bans from chat, presses Undo within 10 s, asserts the unban call went to the same
  target and the line tag reads "Undone by Ana". Undo pressed after 10 s is not offered.
- **S-UF-M5a** [fix] Routine moderation runs at once: no confirm for delete, timeout or local ban; Undo instead.
  Build: apply X2 steps 0 and 1. Delete, timeout and warn run with no dialog and show their result in
  place (M4a). A ban in this channel, from chat, the card or a held message, runs at once with the
  10 s Undo (M4b). Block term from a held message runs at once with Undo, and the toast says "Also
  blocks 3 held messages with this term" (count from the held set).
  Files: `ChatScreen.kt`, `MultiChatScreen.kt`, `AttentionInbox.kt`, `HomeController.kt`.
  Depends: S-UF-M4b, S-UF-X2.
  Done-when: a UI test deletes and times out from a chat line with no dialog shown. The held-message Ban
  shows an Undo toast, and Undo issues the unban. Block term reports the real number of other held
  messages that contain the term.
- **S-UF-X6a** [fix] The chat poll card updates from a hub push, and a guard stops new pollers.
  Today `ChatPollsCard` reloads every 4 s while mounted (`ChatPollsCard.kt:75`). Build: the server pushes a
  `ChatPollChanged` hub event on open, vote tally change and close; the card applies it and loads once on mount; a
  guard test enumerates `while (true)` loops that call `delay` then a load/refresh under `feature/` and fails on any
  not allowlisted (the no-hub fallback at `ChatScreen.kt:209`, countdown clocks), with GamesScreen and RewardsScreen
  listed as known pollers to remove.
  Files: chat poll service + hub publisher (server), `HubEvent.kt`, `ChatPollsCard.kt`, `ChatPollsController`, guard
  test. Depends: none.
  Done-when: a hub test casts a vote and asserts one `ChatPollChanged` push with the new tally; a jvmTest feeds that
  event and asserts the bar moves with no API call; the guard fails if the 4 s loop is restored.
- **S-UF-M1a** [fix] One shared mod-notes store replaces the two that exist today.
  Today the moderation history keeps its notes in one store (`ModerationController.cs:560`, written by
  the Viewer profile's "add note") and the moderation desk keeps `UserNote` rows in another (`:1165-1230`),
  so a note written in one place is invisible in the other (ledger L193). Build: one store, with author,
  date and pin. Migrate the rows from the losing store into the surviving one (BOTH migration sets,
  proven on a populated database), and route both endpoints and both screens to it.
  Files: `Moderation` notes service + entities + migrations, `ModerationController.cs`, `ViewerProfileScreen.kt`,
  `ModerationScreen.kt`. Depends: none.
  Done-when: a note added on the Viewer profile is listed by `GET users/{userId}/notes` and on the
  moderation context panel with its author and date, and the migration test shows pre-existing notes from
  both stores present once each after upgrade.
- **S-UF-M1b** [fix] Clicking a name in Chat or Multi-Chat opens a user card side panel; the feed keeps running.
  Build: a side panel (not a dialog), opened from the name on any line in `ChatScreen` and `MultiChatScreen`.
  It shows, in order: display name, pronouns and the linked platform icons; account age, follow age,
  first seen here, messages here, watch streak; standing, trust and heat as named levels (never
  numbers); shared notes (M1a) with author and date; the viewer's last 10 messages in this channel; the
  full mod history (timeout, ban, warn, deletion, each with who, why and when). Server: resolve the card
  by `(provider, providerUserId)`, because a chat line carries the platform id, not `Users.Id`. Add a
  `userId` filter to `GET chat/messages`. Add account age (Helix Get Users `created_at`, the same source
  as `AccountAgeBuiltin`) and follow age (Get Channel Followers `followed_at`).
  Files: `ChatController.cs` (filter), the profile/context read service, `ChatScreen.kt`,
  `MultiChatScreen.kt`, a new `feature/chat/ui` user-card composable. Depends: S-UF-M1a.
  Done-when: a UI test clicks a name in Chat, the panel renders every field above from a seeded viewer,
  and new hub lines keep appending to the feed while it is open. An API test proves the `userId` filter
  returns only that viewer's last 10 lines, newest last.
- **S-UF-M1c** [fix] The user card acts: timeout presets, ban, warn, add note, unban or remove timeout.
  Build: actions in the card. Timeout offers 1 m, 10 m, 1 h, 1 d and a custom duration. Then Ban, Warn,
  Add note, and Unban or Remove timeout when one applies. Warn and notes work for any viewer, not only
  a banned one (`POST warn` already accepts any target: `ModerationController.cs:810`). The same card
  opens from a queue row, a mod-log row and an activity-feed row.
  Files: user-card composable, `ModerationScreen.kt` (log + queue rows), Home activity feed.
  Depends: S-UF-M1b.
  Done-when: a test warns a viewer who was never banned from the card, then asserts the mod-log row and the
  card's warn count increment. A 1 h preset sends `durationSeconds=3600`. Clicking a mod-log name opens the
  card.
- **S-UF-M2a** [fix] Chat lines show Delete, Timeout and Ban beside "…", with timeout presets and reason chips.
  Build: on hover or keyboard focus, three icons appear beside the existing "…", which stays for touch. A
  single click on Timeout uses the channel default. Its dropdown lists 1 m, 10 m, 1 h and 1 d. Reason
  chips (Spam, Bot, Harassment, Hate, Off-topic) fill the reason and typing stays possible. The reason is
  sent with the timeout (today `ModerationActionBody` carries none from chat). Add a channel
  `DefaultTimeoutSeconds` (default 600) to the moderation config, editable in Enforcement Rules (BOTH
  migration sets). Same in Multi-Chat.
  Files: moderation config entity + DTO + migrations, `ChatScreen.kt`, `MultiChatScreen.kt`, `ChatApi.kt`,
  Enforcement Rules section of `ModerationScreen.kt`. Depends: none.
  Done-when: with the default set to 300, one click on the Timeout icon posts `durationSeconds=300`. The
  1 h preset posts 3600 with the chosen chip's reason, and the mod-log row carries that reason. A UI test
  proves the icons appear on focus, not only on hover.
- **S-UF-M8a** [fix] Song-request Remove, Ban track and Promote target the request id; Remove uses Undo.
  Build: `QueueItemDto` carries the request id and the requester's user id. The three routes take the
  id, and a request that is gone returns 404 instead of acting on whatever slid into that position.
  Remove runs at once with the 10 s Undo, which restores the request to its old place. The requester's
  name opens the user card. This also discharges usability-inventory Part C #23 "address queue entries
  by code, not position".
  Files: `MusicQueueDtos.cs`, `MusicController.cs`, `MusicService`, `SongRequestsController.kt`,
  Song Requests screen. Depends: S-UF-X1, S-UF-M1b.
  Done-when: a test removes request R while another request ahead of it is dequeued in between, and R
  (not its neighbour) is removed. Undo puts R back at its old index.
- **S-UF-T7a** [fix] The TTS approval queue holds only viewer text, runs oldest first, expires on the server,
  and the first moderator wins.
  Build:
  - Bot-line, test and event-response sources skip approval (source from S-UF-T6a).
  - Pending is ordered oldest first with no 25-row cap, and is pushed to the dashboard hub on queue, review
    and expiry.
  - A server sweep removes items at 10 minutes and runs S-UF-T6a's refund.
  - Approve and reject are an atomic pending→claimed transition. The loser gets a conflict, and the row reads
    "Approved by Bo" with its buttons gone.
  - Every row shows its expiry countdown.
  - Approved items play in approval order after the current line.
  Files: `TtsDispatchService.cs`, `TtsQueueController.cs` (server), a hub push, an expiry sweeper,
  `TtsQueueController.kt`, `TtsScreen.kt` queue section.
  Depends: S-UF-T6a.
  Done-when:
  - two concurrent approves of one entry produce exactly one `TtsUtteranceDispatchedEvent`;
  - an entry 10 min 1 s old is gone and refunded;
  - an event-response line on an approval channel dispatches directly;
  - the jvmTest list re-orders from a pushed queue event without reload.
  M6 later hosts these rows (S-UF-M6).
- **S-UF-M6a** [fix] Queue is one oldest-first list of everything waiting on a moderator, with one row component.
  Build: Review Queue becomes **Queue**. A server read returns one list, oldest first: held messages,
  TTS awaiting approval, media-share submissions, unban requests and viewer reports. Filter chips per
  kind, each with its count. Every row: name (opens the user card), trust and heat, age ("held 2 m"),
  an expiry countdown when one exists ("expires in 6:12"), the content, inline actions. TTS rows show
  the original text with the censored parts highlighted. An empty queue reads "All clear" with the time
  of the last change. The Home held-message dialog renders the same row.
  Files: a queue aggregation service + endpoint, `ModerationScreen.kt` Queue section, `AttentionInbox.kt`,
  new shared row composable, `TtsApi.kt`. Depends: S-UF-T7a (TTS approval-queue rules), S-UF-M1c.
  Done-when: an API test with one item of each kind returns them oldest first with kind, age and expiry. A
  UI test renders the TTS row with the censored span highlighted. A filtered-empty list reads "All clear"
  with a timestamp, never an empty card.
  Extended by S-MOD-QUEUE-ONE-LIST (2026-10-10 research): confirmed not built. The only queue read is the
  AutoMod list (`ModerationController.cs:1661`, `ModerationQueueService.cs:208-240`), it filters on one status
  and sorts newest first (`:230`), the opposite of this slice. Unban requests (`ModerationController.cs:998`)
  and viewer reports (`:1488`, `:1510`) have their own routes, TTS and media-share items are in no queue
  read, and the app stacks separate cards with separate row types (`ModerationScreen.kt:1114`, `:1149`,
  `:1184-1188`). A grep for a unified queue type finds nothing. The oldest-first order is the point: the
  longest-waiting item is read first. Done-when (added): the same API test fails today on order (newest
  first) and passes once the one list is oldest first across all five kinds.
- **S-UF-M6b** [fix] The Queue updates from hub pushes; nothing loads once.
  Build: every kind pushes add, resolve and expire to the Queue (and to the Home dialog). That includes
  a pushed `tts_queue_changed` and a `media_share_submitted` event, so a second moderator's approval
  removes the row everywhere.
  Files: TTS dispatch + media share services (broadcast), `DashboardNotifier`, queue controller.
  Depends: S-UF-M6a.
  Done-when: a controller test feeds a `tts_queue_changed` push and a `media_share_submitted` push and
  the list changes without a refetch. An API test shows resolving a held message emits the push the list
  consumes.
- **S-UF-A4a** [fix] The command form starts with name and reply, and the machinery moves under More options.
  New order: **Command** with the channel prefix as a fixed `!` adornment (users type `socials`); **Response**
  with the A2a preview and a segmented control "One reply" / "Pick one at random"; one row with **Who can
  use it** (default Everyone) and **Cooldown** (default 5 s per viewer, 0 s channel-wide); **More options**
  collapsed (aliases, prefix override, match mode and pattern, channel-wide cooldown, enabled on create,
  "Run a code script instead"). The type picker leaves the top of the form. Under Response a link "Needs
  logic, sounds or overlays? Turn this into a pipeline." creates a pipeline whose first step is
  `send_message` with the text already written, binds it to the command and opens it in the pipeline
  editor; nothing typed is lost. Editing an existing pipeline or code command opens with More options
  expanded on its binding.
  Files: `feature/commands/ui/CommandsScreen.kt`, `feature/commands/state/CommandsController.kt`, strings.
  Depends: S-UF-A1a, S-UF-A2a.
  Done-when: a jvmTest asserts a new command opens with userCooldown 5, channel cooldown 0 and More options
  collapsed; a test clicks "Turn this into a pipeline" on a typed reply and asserts one pipeline created with
  a single `send_message` step carrying that text, the command bound to it, and the editor opened on it.
- **S-UF-A4b** [fix] Aliases get the name's collision check, and an empty search offers to create the command.
  Run the shadow warning (`CommandsScreen.kt:788-791`) over every alias as well as the name, and add a
  collision warning when a name or alias matches another custom command. When the search finds nothing the
  card says "No command matches 'xyz'" with **Create !xyz** (opens the form with the name filled), not
  "No commands yet".
  Files: `CommandsScreen.kt`, strings.
  Depends: none.
  Done-when: jvmTests: an alias `quote` shows the built-in shadow warning and blocks save until acknowledged;
  an alias equal to another command's name shows the collision warning; searching `xyz` with commands present
  shows the no-match line and **Create !xyz** opens the form with name `xyz`.
- **S-UF-A5a** [fix] Each Event Responses row reads as one plain sentence with its outputs as chips.
  "When someone follows", "When someone gifts subs", "When a raid arrives", for every event type in the
  catalogue; no raw key is ever shown (an unmapped type gets a generated sentence from the catalogue display
  name, never the key; the key moves behind "Technical details"). The row's right side shows Chat, Overlay,
  Sound, TTS, Pipeline chips, filled when on and outline when off.
  Files: `feature/eventresponses/ui/EventResponsesScreen.kt`, `EventTypeLabels.kt`, strings (en + nl).
  Depends: none.
  Done-when: a resource test fails when any catalogue event type has no sentence key in en or nl; a jvmTest
  asserts a row with chat on and TTS off renders a filled Chat chip and an outline TTS chip, and no row text
  contains a `.`-separated event key.
- **S-UF-A5c** [fix] **Test** on an event-response row fires a sample through the real path, previewed, not broadcast.
  Add `POST .../event-responses/{eventType}/test` that runs the response with the event's typed sample
  payload; the chat line returns to the A2a preview only unless the user ticks **Also send to chat**; the
  overlay part goes only to the response's alert widget (via the targeted test of S-UF-O4b), never every
  subscribed widget; TTS and sound follow the same "targeted, opt-in" rule. Nothing touches currency,
  loyalty or reward state.
  Files: `EventResponsesController.cs` + service, `openapi/v1.json`, `EventResponsesScreen.kt`.
  Depends: S-UF-A2a, S-UF-O4b.
  Done-when: an Api test asserts a follow test returns the rendered line and sends zero chat messages by
  default and exactly one with **Also send to chat**; a hub-capture test asserts the overlay event reached
  only the bound widget.
- **S-UF-A6a** [fix] Trigger and timer forms load before they are editable, explain a bad interval, and always offer a pipeline.
  The timer edit form shows a skeleton until the detail loads and only then becomes editable (no re-seed over
  typed input). An out-of-range interval shows "Pick between 1 and 1,440 minutes" under the field. The
  pipeline option is always visible in both Chat Triggers and Timers; with zero pipelines it offers **Create a
  pipeline** inline through `PipelineBindPicker`, as Commands does.
  Files: `feature/timers/ui/TimersScreen.kt`, `feature/chattriggers/ui/ChatTriggersScreen.kt`, strings.
  Depends: none.
  Done-when: jvmTests: with a delayed detail fetch the fields are not editable until it lands and a value
  typed after it lands survives; interval 2000 shows the range line; on a channel with zero pipelines both
  forms show **Create a pipeline**, and creating one binds it.
- **S-UF-A6c** [fix] Each timer row shows its next fire live.
  "Next in 12 min", or "Waiting for 3 more chat messages" when the activity floor is what holds it. The timer
  list DTO carries `messagesSinceLastFire` (the count `TimerService.cs:167-179` already computes) and the hub
  pushes timer fires so the row re-anchors without a reload.
  Files: `Infrastructure/Commands/TimerManagementService.cs` (list projection), timer DTO, hub push,
  `openapi/v1.json`, `TimersScreen.kt`, `TimerSchedule.kt`.
  Depends: none.
  Done-when: an Infrastructure test asserts the list DTO's count equals the chat messages after
  `LastFiredAt`; a jvmTest renders "Waiting for 3 more chat messages" for floor 5 and count 2, and the row
  text changes after a hub timer-fired event.
- **S-UF-A7a** [fix] The pipeline editor has one save level and never loses a draft.
  Step dialogs **Apply** to the draft; the header shows an "Unsaved changes" chip and one filled **Save
  pipeline**; the draft is written to local storage after every change and a reload offers "Restore your
  unsaved draft from 21:14?"; **Back** or a sidebar click with unsaved changes uses the S-UF-A1b prompt.
  Files: `PipelinesController.kt`, `PipelinesScreen.kt`, a draft store (expect/actual), strings.
  Depends: S-UF-A1b.
  Done-when: jvmTests: an applied step marks the draft dirty and Back prompts; a new controller over the same
  draft store offers the restore with the saved time and restores the steps; Save clears the chip and the
  stored draft.
- **S-UF-A7b** [fix] A save by someone else never replaces the open editor.
  While `Editing`, a hub `pipelines` change for the open pipeline refetches into a side slot and shows "Ana
  saved a newer version of this pipeline 1 min ago" with **Load theirs** and **Keep mine**; changes to other
  pipelines refresh only the list behind. The pipeline gains `UpdatedBy` + `UpdatedAt` on the read DTO (BOTH
  migration sets) so the banner can name who.
  Files: `PipelinesController.kt`, `PipelinesScreen.kt`, `Pipeline.cs` + both migration sets, pipeline DTO,
  `openapi/v1.json`.
  Depends: S-UF-A7a.
  Done-when: a jvmTest emits a hub change while editing and asserts the state is still `Editing` with the
  local steps and the banner is shown; **Load theirs** swaps in the fetched graph; an Api test asserts
  `UpdatedBy` is the saving user.
- **S-UF-A7c** [fix] **Test** runs the draft on screen with a generated sample-input form.
  `PipelineTestRunRequest` takes an optional graph; the server validates and runs it in capture mode exactly
  like the saved one. Sample inputs become a form generated from the pipeline trigger's variables,
  pre-filled with realistic values the user can change (no `key=value` lines). The result shows chat lines
  in the A2a style, then each captured effect in order with its timing.
  Files: `IPipelineTestRunService.cs` + implementation, `PipelinesController.cs` (Api), `openapi/v1.json`,
  `PipelinesController.kt`, the test-run dialog.
  Depends: S-SDK-TEST-FIRE (its per-trigger typed samples), S-UF-A2a.
  Done-when: an Api test runs a draft graph that differs from the saved one and asserts the captured chat
  line comes from the draft; a jvmTest for a follow-triggered pipeline renders input fields for the follow
  variables pre-filled, with no free-text variables box.
- **S-UF-A7d** [fix] Removing a block happens at once with Undo, and Ctrl+Z / Ctrl+Shift+Z walk the draft history.
  "Removed If block and 3 steps inside it · Undo" for 10 s; the draft keeps an undo/redo stack of every chain
  edit.
  Files: `PipelinesController.kt` (history stack), `PipelinesScreen.kt` (key handling), strings.
  Depends: S-UF-X1, S-UF-A7a.
  Done-when: jvmTests: removing an If block with 3 children emits the Undo feedback with the count; Undo
  restores all four steps in their lanes and order; Ctrl+Z / Ctrl+Shift+Z step back and forward.
- **S-UF-A7e** [fix] **New pipeline** opens the editor on the new pipeline directly.
  Today create returns to the list (`PipelinesController.kt:179-188`); after a successful create, open the
  editor on the returned id (same no-extra-hop rule S-OBS-10 gave code scripts).
  Files: `PipelinesController.kt`.
  Depends: none.
  Done-when: a jvmTest asserts create ends in `Editing` for the new pipeline id.
- **S-UF-A8a** [fix] Code Scripts copy says JavaScript.
  The page subtitle and any other "Lua" copy say the scripts are JavaScript (they run on Jint), en and nl.
  Files: strings (en + nl).
  Depends: none.
  Done-when: a resource test fails on "Lua" in any en or nl string.
- **S-UF-A8c** [fix] The quote form picks the game from categories, defaulting to the current game, and previews the `!quote` line.
  Game becomes a category search picker (the same category search the stream-info editor uses) that
  defaults to the live game; the form shows the `!quote` line it will produce through the A2a panel.
  Files: `feature/quotes/ui/QuotesScreen.kt`, `QuotesController.kt`, strings.
  Depends: S-UF-A2a.
  Done-when: a jvmTest with a live game opens a new quote with that game selected, and the preview renders
  the same line the quote builtin produces for that quote.
- **S-UF-N1a** [fix] Sidebar groups open in one click, start collapsed except the active page's group, and
  remember their state.
  Fix the two-click Setup toggle (`ShellScreen.kt:882-885`, the default and the negation disagree). Every
  group starts collapsed except the group holding the active page. The expanded set is saved per user and
  restored on reload.
  Files: app `feature/shell/ui/ShellScreen.kt`, a small prefs store.
  Depends: none.
  Done-when: a compose test shows one click expands Setup. On first render only the active page's group is
  expanded. A toggle survives a recreated shell.
- **S-UF-A5b** [fix] The Alerts page is removed; its route opens Event Responses with the On-stream alerts filter.
  Today two pages edit the same rows with different powers and Alerts asks for raw keys
  (`AlertsScreen.kt:517-523`). Remove the Alerts screen and its controller; the `alerts` route and nav entry
  redirect to Event Responses with the **On-stream alerts** filter on; anything only Alerts could do (the
  alert queue view) moves into Event Responses first.
  Files: `feature/alerts/` (delete), `feature/eventresponses/`, shell routes/nav, strings.
  Depends: S-UF-A5a; the sidebar entry itself moves with S072 and S-UF-N1a.
  Done-when: a navigation test opening the alerts route lands on Event Responses with the filter active; the
  alert-queue panel renders there; no file under `feature/alerts/` remains.
- **S-UF-N5a** [fix] An unknown or forbidden route explains itself and offers Back to Dashboard, instead of
  silently opening Dashboard.
  A forbidden page renders its own title and "You need <readFloor role> or higher to open <Page>. Ask the
  broadcaster for access." with **Back to Dashboard**. An unknown slug renders "That page doesn't exist" with
  the same button. A live permission drop on the open page shows the same explanation.
  Files: app `feature/shell/ui/ShellScreen.kt`, `ShellRouteSlug.kt` (`find` in place of `parse` for the
  intent), strings.
  Depends: none.
  Done-when: a compose test as a Moderator, opening Pipelines with its floor raised, renders the explanation
  naming Editor, and the button selects Dashboard. A `PermissionChanged` that revokes the open page shows the
  explanation, not Dashboard.
- **S-UF-N5b** [fix] Browser Back on the first shell page warns before signing out.
  The first `disconnectRequests` emission shows "Press Back again to sign out" for 3 s and re-pushes the
  current page entry. A second Back within 3 s signs out.
  Files: app `App.kt`, `RouteStore` (web actual).
  Depends: none.
  Done-when: a test with a fake clock shows that one Back leaves the session connected and shows the notice,
  that two Backs within 3 s call logout, and that two Backs 4 s apart do not.
- **S-UF-I3a** [fix] The Settings page scrolls, so every card is reachable.
  Today the root `Column` does not scroll and the stream-info `Box` holds `weight(1f)` above nine unweighted cards
  (`SettingsScreen.kt:316-381`), so Billing and Event journal are cut off on a laptop-height window. Build: one
  scroll container for the page; the stream-info card sizes to content.
  Files: `app/feature/settings/ui/SettingsScreen.kt`. Depends: none.
  Done-when: a jvmTest at an 800 dp tall window scrolls to and clicks the Event journal export button; the
  stream-info form still saves.
- **S-UF-I3b** [fix] A red-bordered Danger zone holds Leave, Reset and Delete; Delete channel shows its counted
  preview and needs the channel name typed.
  Today Delete sits beside Join (`SettingsScreen.kt:740-805`) and confirms with static copy
  (`SettingsScreen.kt:408-421`); the delete preview (`ChannelsController.cs:516`) is never shown. Build: Join stays
  in General; a separate Danger zone card (destructive border token) holds Leave channel, Reset configuration and
  Delete channel; Delete opens the S-UF-X2c type-to-confirm dialog showing the delete-preview counts and the 30-day
  restore window, armed only when the typed text equals the channel name; the button reads "Delete channel".
  Files: `SettingsScreen.kt`, `SettingsController.kt`, `ChannelsApi.kt`, `strings.xml`. Depends: S-UF-X2c.
  Done-when: a jvmTest asserts the dialog renders the preview counts from a fake API, the button stays disabled
  for a wrong or partial name, and a correct name issues exactly one `DELETE /channels/{id}`.
- **S-UF-I3c** [fix] Reset configuration lists what it resets, with counts, before it runs.
  Today `POST /channels/{id}/reset` deletes every `Configuration` row for the channel with no preview and no
  destructive marker (`ChannelsController.cs:553-574`); the dialog says nothing countable. Build:
  `GET /channels/{id}/reset-preview` counts the `Configuration` rows reset deletes, grouped by area (settings, TTS,
  shield, blocked terms, …) with plain labels; the reset endpoint gains `[DestructiveAction(HasCountedBlastRadius =
  true)]` and refuses a stale confirmed count; the confirm lists the groups and names the act ("Reset
  configuration"). It lists only what reset really deletes (see Notes: the spec's example counts commands, which
  reset does not touch).
  Files: `Api/Controllers/V1/ChannelsController.cs`, a reset-preview service, `SettingsScreen.kt`, `strings.xml`.
  Depends: S-UF-I3b.
  Done-when: an Api test seeds known Configuration rows, asserts the preview counts per group, and asserts a reset
  carrying a stale count deletes nothing; a jvmTest asserts the dialog lists the groups.
- **S-UF-I4a** [fix] Discord consent comes from the OAuth identity of whoever connected the server; no id is typed.
  Today `InstalledByDiscordUserId` is hard-coded null (`DiscordOAuthController.cs:257`) and re-approving after a
  revoke needs a typed Discord user ID (`DiscordScreen.kt:434`, `strings.xml:2517`). Build: the install exchange
  reads the authorizing user (`identify`, `GET /users/@me`) and stores it as `ApprovedByDiscordUserId`; re-approval
  re-runs the install OAuth (or uses the dashboard user's linked Discord identity) instead of a text field; the
  typed-id dialog and `discord_consent_discord_user_id` are removed.
  Files: `Api/Controllers/V1/DiscordOAuthController.cs`, `Infrastructure/Discord/DiscordGuildService.cs`,
  `DiscordScreen.kt`, `DiscordController.kt`, `strings.xml`. Depends: none.
  Done-when: an Api test runs the callback against a fake Discord token + `/users/@me` handler and asserts the
  stored approver id; a jvmTest asserts no text field asks for an id and Re-approve starts the OAuth URL.
- **S-UF-I5a** [fix] Disconnecting the bot account confirms with the visible consequence, on both surfaces.
  Today Integrations disconnects at once (`IntegrationsScreen.kt:337`) and Settings' confirm copy names a shared
  bot that may not exist (`strings.xml:1433`). Build: a bot-disconnect blast radius from the server that resolves
  the real fallback sender (`HelixChatProvider.ResolveBotSenderAsync` order: shared platform bot, else the
  streamer's account); both surfaces use the counted dialog; with no shared bot the text reads "The bot will type as
  {streamer} with the {marker} marker until you connect another bot account." (marker from the D5 setting); button
  "Disconnect bot account".
  Files: `Api/Controllers/V1/IntegrationsController.cs` (or ChannelsController bot route), `IntegrationsScreen.kt`,
  `SettingsScreen.kt` (ChannelBotSection), `strings.xml`. Depends: none.
  Done-when: an Api test asserts the preview names the streamer as fallback with no shared bot and the shared bot
  when one is connected; a jvmTest asserts clicking Disconnect issues no request until the dialog's confirm.
- **S-UF-I5b** [fix] "Take control" states what changes on Twitch before it runs.
  Today one click recreates the reward (`RewardsScreen.kt:244,270`). Build: a confirm that says a new reward is
  created under the bot with the same title, cost and prompt; the old reward's Twitch redemption history stays with
  the old reward; if the title is taken the streamer must delete the original in the Twitch dashboard first
  (`RewardService.cs:890-898`); button "Take control on Twitch".
  Files: `RewardsScreen.kt`, `strings.xml`. Depends: none.
  Done-when: a jvmTest asserts no recreate call before confirm, and exactly one after.
- **S-UF-I5c** [fix] A Bundles import with Overwrite lists the items it will replace before running.
  Today Overwrite installs immediately (`BundlesScreen.kt:506,796`) and inspect returns no conflicts
  (`IBundleImportService.cs:79-83`). Build: `BundleInspection` gains `Conflicts` (kind, name, existing id) computed
  against the channel; choosing Overwrite with conflicts shows them in a confirm, button "Replace {n} items"; zero
  conflicts runs without a dialog.
  Files: `Application/Marketplace/Services/IBundleImportService.cs`, its implementation, `BundlesController.cs`,
  `BundlesApi.kt`, `BundlesScreen.kt`, `strings.xml`, OpenAPI snapshot. Depends: none.
  Done-when: an Infrastructure test inspects a bundle with two name clashes and asserts both conflicts; a jvmTest
  asserts Overwrite shows the two names and imports only after confirm.
- **S-UF-I6b** [fix] The public request page link is called "Public request page" and rotating keeps the old link
  working for 15 minutes.
  Today it is "Song Request Page Link" and rotation revokes at once (`strings.xml:1297-1301`,
  `SongRequestPageTokenService.cs:116`). Build: rename (en+nl); rotation stores the previous token with a 15-minute
  expiry (the widget `PreviousOverlayToken` pattern), the public endpoint accepts both until then; the rotate dialog
  says so.
  Files: `Infrastructure/Music/SongRequestPageTokenService.cs`, its entity (BOTH migration sets),
  `PublicSongRequestController`, `SongRequestsScreen.kt`, `strings.xml`. Depends: S-SR-PUBLIC-PAGE.
  Done-when: a test rotates, asserts the old token still resolves at +14 min and is rejected at +16 min (fake clock).
- **S-UF-T11d** [fix] The "Read aloud (TTS)" step names `{input}` "Viewer's message" and its help uses single
  braces.
  Build: the helper label `template_helper_input` becomes "Viewer's message". `pipeline_play_tts_text_help`,
  `pipeline_tts_synthesize_text_help` and the send-message helps (`strings.xml:5016,5018`) use `{user}`.
  Files: `strings.xml` (en + nl).
  Depends: none.
  Done-when: a test fails if any `pipeline_*_help` string contains `{{`, and the play_tts text field's helper
  picker lists "Viewer's message" for the Pipeline context.

## Phase 5 — new model (D1 one channel / D2 any login) — merged only after Phases 0–4; S023/S024 are the minimum the viewer-identity fixes need

- **S019-remaining** `PlatformConnection` model — `Channel` loses `Provider`; attaching a SECOND
  platform to an existing channel; data migration folds existing sibling channels into one (U·C0,
  spec `platform-identity.md`). Done-when: a Twitch+Kick streamer is ONE `Channel` with two
  connections; all tenant-scoped reads unchanged.
- **S023-remaining** Viewer identity key sweep — open: `BuiltinCommandContext` carries no
  `Provider`, so `PermitBuiltins` and `AccountAgeBuiltin` default to Twitch (plumb it through every
  builtin dispatch); `ChannelsController.EnterModeratedChannel` is genuinely Twitch-only today
  (Helix Get Moderated Channels has no Kick/YouTube equivalent yet); `*TwitchUserId` →
  `*ExternalUserId + *Provider` on the 18 entities; delete `PlatformType` (U·C0). Done-when: build +
  migration green; no call site defaults the provider.
- **S024** Viewer linking — `LinkAsync` absorption (§3.1a), `IViewerMergeParticipant` + the eight
  participants, `ViewerRowAbsorbedEvent` published (U·C0). Done-when: a viewer who chatted on Kick then
  links Twitch ends with ONE User row and ONE balance (test).
- **S025** Login any platform (D2) — `auth/providers`, `auth/{provider}/device`, `/poll`; first
  login creates the channel, others attach (spec `identity-auth.md`). Done-when: a Kick-only
  streamer signs in, onboards, and has a channel with one Kick connection.
- **S026** Onboarding "connect more platforms" stage (non-blocking) + channel-bot connect via device
  code with poll/refresh (U·B6, spec `onboarding-setup.md`). Done-when: wizard attaches a second
  platform; bot-account card updates without reload.
- **S032** Combined management fan-in/out — combined chat composer with target selector + per-target
  result; per-line platform badge incl. Twitch; render 7TV zero-width emote stacking; `provider` on
  `ChannelSummary`; (provider,id) dedupe + reorder window; timers/event responses/announcements
  platform target sets with per-platform rate limit + duplicate suppression; one go-live form with
  per-platform results; per-platform viewer breakdown + total + cross-platform stream session;
  owner-scoped "ban on all my platforms"; earning credits the linked person (U·C1). Done-when: live
  on three platforms, one timer posts once on each; one ban bans the human everywhere; Home shows
  per-platform viewers + total.
  UF·M5: The ban control carries a checkbox 'Ban across all linked platforms of this person', on by
  default, listing the platforms by name ('Twitch, Kick'), and one press bans every linked identity (spec
  M5). An attacker never links accounts; the ban of unlinked accounts the moderator picks is
  S-MOD-CROSS-PLATFORM-BAN.
- **S-VIEWER-RESTRICTION-D1** `ChannelModerationStanding` is per platform (`Provider` + raw `UserId`
  + `Standing`), so a Twitch mute does not mute the same human's Kick identity. `moderation.md` J.12
  (D1) is `ChannelViewerRestriction` keyed on `Users.Id` with
  `Restriction {muted|shadowbanned|blacklisted}`. Rename and rekey it, resolve the inbound identity
  through `IUserIdentityService.ResolveUserAsync` at the enforcement seams, and migrate existing
  rows in BOTH migration sets. Done-when: a mute set on a viewer's Twitch identity also ignores the
  same human's linked Kick identity, and a blacklist drops their chat at all three publishers.
- **S-COMMUNITY-MULTIPLATFORM** `CommunityController` is Twitch-only: the followers, VIP, subscriber
  and moderator tabs come from Helix, and viewer lists and pick options key on `User.TwitchUserId`,
  so a Kick- or YouTube-only viewer never appears and cannot be acted on. Done-when: the Community
  lists key on the person (`Users.Id`) and show each viewer's platform identities; a Kick-only
  chatter appears and can be looked up and moderated; platform-only tabs name their platform and
  read only from an API that really exposes them (never fabricated).

## Phase 6 — new features and personas (D3 X, D4 viewer, moderator-of-many, new capabilities)

- **S-VOD-TRANSCRIPT (idea, D8: not started)** — the bot makes a transcript of each VOD. Stoney,
  2026-10-20 (translated from Dutch): "Yes, not only that, but also for the bot to be able to make a
  transcript of the VOD. You know, professional bot stuff." Trigger: a Better Stack Short (2026-10-19)
  about a 164 MB local speech-to-text model (word error rate 5.21 vs Whisper Turbo 6.58, an hour of audio
  in 21 s on a MacBook Air; English only; model name not yet confirmed, probably an Nvidia Parakeet
  derivative). Shape to settle: ffmpeg extracts the VOD audio, the local model transcribes, the transcript
  is stored per VOD. Open: which model (license, languages beyond English), where it runs (self-host box
  CPU or GPU), and what the streamer sees (searchable transcript, highlights).
- **S-MUSIC-LOUDNESS-LEVEL (idea, D8: not started; Stoney: "not now, future work")** — YouTube and Spotify
  requests play at one loudness, so no manual volume nudging in OBS. Stoney, 2026-10-20: "this is an idea i
  want to apply to keeping youtube and spotify on the same loudness level in obs so manual volume nudging is
  not needed in obs https://gist.github.com/Bamo16/76c46c2e45b24efdbe50d3a098dc9e9f not sure how and if we can
  apply it in the bot". Bamo's method: measure integrated loudness (EBU R128) once per track, cache it by
  track id, apply `gain = target - measured` at playback (target a channel setting, about -14 LUFS), leave
  unreadable or silent tracks at 0 dB, cap boosts so peaks stay under about -1 dBTP. Shape to check (not
  verified): YouTube's player data may already carry a per-video loudness value (the keyless resolver reads
  player data), which would set the YouTube player's volume with no audio download; Spotify audio cannot be
  measured (DRM), so its side is Spotify's own normalization or a fixed per-source offset. Open: which
  values the two sources really expose, and whether the gain goes on the player volume or the OBS source.
  Stoney, 2026-10-20 (translated from Dutch): "If there is a local model the user can run in the browser
  via Wasm, that is of course simply a top solution." So check first: a model that runs in the
  streamer's browser (Wasm, WebGPU where present) costs the self-host box nothing; the box path is the
  fallback.

- **S044** Helper expansion + presets — math/string/date namespaces, general `{{ns.key:arg}}` grammar,
  any-step output, `{{stream.viewers}}`; raid preset (shoutout → raid → countdown → optional OBS/
  Spotify) + `channel.raid.out` seeded on onboarding (W·§6, U·A1 i4). Done-when: `!raid <user>` from a
  fresh channel runs every step or names the failing one.
- **S054** TTS segments — `TtsSegment` list request, per-segment voice mode, ONE `tts_speak` payload
  with ordered segments; `BypassQueue`; sub-streak preset (U·A5, spec `tts.md` §6). Done-when: the
  owner's example plays as one utterance with two voices.
- **S056** Discord triggers + action — `go_offline` + `hype_train` with handlers; action carries own
  channel/template/embed/ping; Event Responses Discord preset (U·A6 i2/3/6).
- **S057** Discord live-role sync — REST endpoints to create/update/delete `DiscordLiveRoleConfig`
  plus the dashboard role picker and per-guild config UI (U·A6 i4). Done-when: go live → roles on;
  offline → roles off.
- **S059** Alert system surface — moderation retraction (`widgets-overlays.md` §2a) still has to be
  honoured on every surface; the domain event and hub plumbing are built. One slice each:
  - **S-RETRACT-b** Chat + Alert surfaces honour it (remove the message node / cancel an on-screen or
    queued `AlertQueueEntry` — this is where the original "queued-but-undelivered" note lives).
  - **S-RETRACT-c** TTS surface (`tts.md` §3.4a — stop mid-sentence, drop matching queued utterances).
  - **S-RETRACT-d** Sound clip + custom-widget SDK surfaces (`widget-sdk.md` — the SDK's chat/alert
    helpers retract automatically; a bespoke widget reading raw events must retain `SourceMessageId`
    to correlate).
- **S071** Notification centre + Home (U·B6, K) — open: the action-required inbox covers only dead
  integration tokens and held AutoMod messages. Missing scopes (every gap is progressive by design),
  failed timers (`Timer` has no run-failure tracking) and pending unbans (only live-fetchable under
  an operator token) have no honest backing signal yet. Done-when: timers record run failures and
  the inbox lists them, and each remaining category is either backed by a real signal or documented
  as not applicable.
- **S072** IA reconciliation (U·B6) — open: `MyData` is still a Setup page with a Moderator floor
  (it belongs on the participant rung, see S077); Settings is one scrolling column, not tabbed; the
  Commands manage floor is Moderator; `frontend-ia.md` drifts from the shipped nav for Event
  Responses/Alerts placement. 🔒 Admin via profile menu + chrome swap: `Beheer` renders as its own
  standalone sidebar link under CONFIGURATIE, not folded into the profile-menu dropdown alongside
  theme/Account as first specced — confirm the profile-menu destination is still the intended target
  before building it (the sidebar link may have been a deliberate later call). Done-when: `MyData`
  opens for a role-less viewer, Settings is tabbed, and `frontend-ia.md` matches the shipped nav.
  UF·N1: The non-pinned sidebar is grouped by job. Chat holds Chat, Multi-Chat, Commands, Chat Triggers,
  Voice Triggers, Timers, Quotes and Random Responses. Stream holds Overlays, Event Responses, Schedule,
  Analytics, OBS and VTube Studio. Automate holds Pipelines, Code Scripts, Custom Events, Webhooks,
  Automation and Federation. Moderation, Loyalty, Audio, Community and Setup keep their pages. "Alerts &
  Events" has no nav entry of its own: it is the **On-stream alerts** filter chip inside Event Responses
  (after S-UF-A5). `frontend-ia.md` and `ShellNavTest` match this grouping.
  UF·I3: Settings has six tabs (General · Bot voice · Bot account · Permissions · Billing · Data and
  danger) as the I3 table in `user-flow-behavioral-spec-2026-10-03.md` lists them; the Bot account tab
  absorbs the 'White-label bot' card and Integrations' 'Bot account' row so the bot account has one home;
  stream info (title, category, tags) leaves Settings for the Home Prep layout (S-UF-H1); Appearance
  (emoji style) moves to the profile menu under 'On this device'; a test asserts every former Settings
  card is reachable through exactly one tab.
- **S031** X Live as a platform connection (D3) — `IntegrationProvider.twitter`,
  `AuthEnums.Platform` gains `x` (D3), login + connection, chat read/send via X's API to the extent
  it exposes (document limits), events where available (U·C4, spec `platform-identity.md` §10).
  Done-when: X connection attaches; chat lines carry `x`.
- **S073** Moderated-channel discovery per platform; reconcile covers moderator-mode tenants +
  "roles last synced"; live dot bound to `isLive`; roster refresh on `StreamStatusChanged`; roster
  cached (U·C6).
  UF·N4: The channel header's dot is red while the channel is live and grey when offline, never hardcoded
  (`ShellScreen.kt:951-959`). It updates from `StreamStatusChanged` with no reload.
- **S074** Never act on the wrong channel — stale active-channel pin detected + cleared + explained;
  `primaryChannel()` hard-fails instead of substituting; switch splash with timeout/error; active role
  in the sidebar header (U·C6). Done-when: revoked access yields an explained state, never a 403 loop.
  UF·N4: Switching channels keeps the sidebar and the current page. Only the content area shows a
  skeleton while the new access resolves; during the switch the sidebar shows only the pages valid for
  both roles, never the old role's extra pages. If the target channel lacks the current page, its
  Dashboard opens with the toast "<Page> isn't available on <channel>".
- **S075** Cross-channel awareness — hub joins every roster channel for alert/mod classes; attributed
  notifications with click-through; `GET /me/moderation/queue` + "my channels" home; queues re-fetch
  on `ModAction` (U·C6). Done-when: a mod of 4 channels sees which is live and gets attributed alerts.
  UF·H5: A caller whose role on the active channel is below Editor gets **Mod home**, never the
  streamer's tiles. It shows, in order: **Live now**, one row per live moderated channel with viewers,
  the held AutoMod count, the review-queue count and **Open chat**; then the active channel's held
  messages and queues; then the caller's own last 10 mod actions across channels, each with Undo where
  the action allows it (S-UF-M-items). The queue counts stay live for every live moderated channel, not
  only the active one. A Moderator never sees Followers, Subscribers or Donations tiles.
  UF·M6: The Queue page has a Channel filter whose first option is 'All channels I moderate', listing
  every moderated channel's queue items in the one oldest-first list (spec M6).
- **S077** Viewer entry — switcher source "channels I appear in"; honest empty state; `MyData` floor
  to Everyone on the participant rung (D4); channel chip shows the channel; routes/deep links
  (U·C5). Done-when: a role-less viewer's first run lands on a usable Me page.
  UF·F8: The viewer home lists one card per channel on this instance where the viewer has history, each
  with the balance and its currency name, the watch streak, the leaderboard rank and the current song
  request if any. The cross-channel settings (S078) follow below the cards. A viewer with no history sees
  "Chat in any channel that uses NomNomzBot and it will show up here" above a list of channels that are
  live now. The participant surface never calls a Moderator-floored endpoint such as `dashboard/stats`
  (`ParticipantController.kt:129`), so no 403 text renders.
  UF·V5: `!mydata` replies with a link to the viewer's own data page, which a role-less viewer can open
  (spec V5).
- **S078** Me page — GDPR export/erase, linked platforms (identity API client), own TTS voice, standing,
  profile fields, leaderboard opt-in read, per-jar contributions, own SR requests + public page link,
  preview-as-viewer forces Everyone (U·C5).
  UF·T10: The Me page's **My TTS voice** card uses the S-UF-T3b searchable picker with play buttons,
  shows "Channel default" when nothing is set, offers **Reset to default**, and offers "Use everywhere"
  or "Only in this channel". "Use everywhere" is a cross-channel viewer voice that every channel's
  resolver reads after the per-channel pick, in both migration sets. A jvmTest proves the card calls
  `me/voice`, and a server test proves an everywhere-voice speaks in a second channel where the viewer
  set nothing.
- **S079** Viewer giveaway entry/my-entries endpoint + card (or drop from IA) (U·C5).
  UF·V3: The viewer's giveaway card states the draw method (uniform random, or weighted by tickets) (spec
  V3).
- **S-BOT-IMPORT** One-click import from other chat bots (owner 2026-09-30: "a one-click import from
  streamelements and the others for their enabled commands and quotes"). One importer per service
  (StreamElements, Nightbot, Streamlabs Cloudbot, Moobot, Fossabot, Wizebot, Streamer.bot — each
  service's export path (API, OAuth scope or file) researched and recorded first); enabled commands
  land as custom commands with their variables mapped to our helpers (an unmappable variable is
  named, never dropped silently); quotes land in Quotes with author and date kept. A preview lists
  what will be created, skipped and renamed before anything is written. Done-when: from a live
  StreamElements channel, one click imports every enabled command and every quote, and a re-run
  creates no duplicates. Research 2026-09-30 (verify each against a live channel before building):
  StreamElements = API, `bot:read` OAuth2 or JWT, commands `GET /kappa/v2/bot/commands/:channel`,
  quotes route unofficial; Nightbot = API `GET /1/commands`, OAuth2 scope `commands`, no quotes system;
  Fossabot = unauthenticated public-commands endpoint (unverified); Moobot and Streamer.bot = export
  file only; Streamlabs Cloudbot and Wizebot = no public read API found. An `Import` module with a
  StreamElements export DTO already exists (`Application/Import`, `ProviderImportService`) — extend it.
- **S-CONTRIB-GUIDE** Owed only the proof: file one issue through each form (bug, feature, platform
  API gap) as a person and one as a bot (`gh issue create` with the form headings and the yaml block), then
  close them. Done-when: an agent reproduces each defect from the issue alone, without asking a question.
- **S-UF-V1d** [new] A near-miss command typo gets "Did you mean !socials?", at most once per viewer per 10 minutes.
  Build: only when exactly one enabled command the viewer can run is 1 edit away. An unknown word with
  no near match stays silent.
  Files: `ChatMessageHandler.cs` (unknown-command branch), shared Levenshtein helper. Depends: S-UF-V6a
  (the hint is a priority-3 notice).
  Done-when: `!socails` gets one hint, a second `!socails` within 10 minutes gets none, and `!xyzzy`
  gets none. With two commands 1 edit away, no hint is sent.
- **S-UF-I1c** [new] Each connected card shows its last successful use in plain words.
  Today nothing records use (`IntegrationConnection` has only `LastRefreshedAt`/`LastErrorAt`). Build: a
  `LastSucceededAt` + `LastSucceededAction` on the connection (BOTH migration sets), stamped by each provider's
  success path (Spotify queue/play, Discord post with channel name, YouTube chat read, TTS synthesis), rendered as
  "Last played a song 3 min ago" / "Last posted to #live 2 days ago"; absent (not "never") when nothing was recorded.
  Files: `Domain/Integrations/Entities/IntegrationConnection.cs`, both migration sets, provider success paths,
  `ChannelIntegrationDto`, `IntegrationsScreen.kt`, `strings.xml`. Depends: S-UF-I1a.
  Done-when: a test queues a Spotify track and asserts the stamped action and time; the card renders the relative
  sentence from that row; `migration-check.ps1` passes on a populated database.
- **S-UF-I1d** [new] A Test button on each card does one real, harmless round trip and reports on the card.
  Today no integration has a Test action. Build: `POST /channels/{id}/integrations/{integrationId}/test`
  (write-cheap rate tier, D11) running per provider: Spotify reads player state ("Connected · Playing on Desktop");
  Discord posts "Test from NomNomzBot" to the chosen announcement channel and returns the message link; TTS
  synthesizes "This is a test" in the default voice and plays it on the Audio widget page (reuse the TTS page's
  existing overlay test, `strings.xml:807-810`); YouTube reads the channel name. A 401/403 from the test feeds the
  S-UF-I1b path. The result renders inline on the card, never as a page-level toast only.
  Files: `Api/Controllers/V1/IntegrationsController.cs`, a per-provider `IIntegrationProbe`, `IntegrationsApi.kt`,
  `IntegrationsScreen.kt`, `strings.xml`. Depends: S-UF-I1a, S-UF-I1b.
  Done-when: per provider, a test against a fake handler asserts the outbound request shape and the card text;
  the Discord probe asserts one real `create message` call and the returned link; a 401 probe flips the card to
  "Needs reconnecting".
- **S-UF-O1b** [new] With an OBS connection, **Add to my current scene** creates the browser source for the widget.
  The panel's primary becomes **Add to my current scene**: the bot sends obs-websocket `CreateInput`
  (`browser_source`, the widget URL, its declared width and height) into the current program scene, named
  "NomNomzBot · <widget name>"; a name clash or a failed request says why and falls back to the manual steps.
  Files: `Infrastructure/Obs/ObsControlService.cs` + its interface, `ObsController.cs` (Api), `openapi/v1.json`,
  the S062 panel.
  Depends: S062 (the panel), S-UF-O4b.
  Done-when: an Infrastructure test with a fake OBS transport asserts one `CreateInput` with kind
  `browser_source`, the widget URL, width/height and the scene name; a jvmTest asserts the button shows only
  when the OBS connection is up.
- **S-UF-T2b** [new] One server call sets TTS up from four answers: triggers, channel voice, safety preset, on.
  Today a reward that reads the viewer's message takes about 12 steps across Rewards and Pipelines. The
  presets' "approval only for viewers first seen in the last 7 days" has no backing field
  (`TtsConfig.ModApprovalRequired` is all-or-nothing, `TtsConfig.cs:57-58`).
  Build: new channels start with TTS **off** (`TtsConfig.IsEnabled` default false). A setup endpoint takes:
  - the checked triggers:
    - a "Text to speech" reward: 500 points, viewer text required, kept in the redemption queue so it can be
      refunded, bound to a pipeline that speaks "{user} says: {input}";
    - cheers of at least 100 bits;
    - sub and resub messages;
    - a `!tts` command for subscribers;
  - a voice id;
  - one preset: Relaxed (300 characters, never approve), Balanced (200, approve only viewers first seen in the
    last 7 days) or Strict (150, approve every message). All three keep the profanity filter and link and
    emote removal on (S-UF-T5a).

  It creates the reward, pipeline, event responses and command, applies the numbers, adds an approval-scope
  field (never / new viewers / every) in BOTH migration sets, and turns TTS on. A re-run creates no
  duplicates.
  Files: a new `TtsSetupService` + route, `TtsConfig` (approval scope), Rewards, Pipelines, Event Responses,
  Commands.
  Depends: S-UF-T5a, S-UF-T8a, S-UF-T6a.
  Done-when: one call on a fresh channel yields the reward (cost 500, input required, not auto-fulfilled), a
  pipeline whose `play_tts` text is `{user} says: {input}`, the chosen trigger rows and `IsEnabled = true`. A
  Balanced channel queues a 2-day-old viewer and speaks a 30-day-old viewer directly. A second call adds
  nothing.
- **S-UF-T2c** [new] While TTS is off, the TTS page shows **Set up text to speech** as four steps on one
  screen.
  Build:
  1. Trigger checkboxes, the reward pre-checked.
  2. Six recommended voices in the channel's language. Each plays "Thanks for the follow, Ana!" in the
     browser; one is pre-selected.
  3. The three presets with Balanced pre-selected. The numbers table is always shown under the choice.
  4. The O1 panel for the TTS source, ending on **Send a test line** with the S-UF-T2a acknowledgement.

  **Turn on TTS** calls S-UF-T2b. Every value stays editable afterwards on the Rules tab. If S-UF-T1b is
  refused, step 4 states "TTS is off-air until a provider is set".
  Files: `feature/tts/ui/` (a new setup composable), `TtsController.kt`, strings (en + nl).
  Depends: S-UF-T2a, S-UF-T2b, S-UF-T3a, S-UF-O1.
  Done-when: a jvmTest drives the four steps with defaults and asserts the setup call's body (reward checked,
  pre-selected voice, Balanced), then that the page switches to the Live tab once TTS is on.
- **S-UF-H1d** [new] Up to 5 saved stream presets (title, category, tags) apply with one click.
  Files: server a `StreamPreset` entity (BOTH migration sets), CRUD and an apply call through the existing
  stream update; app the Prep layout's Next stream card.
  Depends: S-UF-H1c.
  Done-when: an Api test shows a 6th preset is refused, and applying one sends exactly its title, category
  and tags to the stream update.
- **S-UF-T9d** [new] Optional "Lower Spotify volume while TTS plays", off by default.
  Build: a TTS setting. When on, cue start lowers Spotify through the existing music volume path and cue end
  restores it.
  Files: `TtsConfig` (both migration sets), the music volume service, the cue signal from S-UF-T9a.
  Depends: S-UF-T9a.
  Done-when: with the setting on, a cue start then end issues a lower and then a restore volume call (fake
  Spotify), and with it off issues none.
- **S-UF-N3a** [new] Song Requests shows a live count badge that turns accent when the oldest request
  waits over 60 s.
  Push a song-queue summary (count and oldest-request age) on the dashboard hub whenever
  `SongRequestQueueChangedEvent` fires. The Song Requests nav item shows the count: neutral grey while the
  oldest item is under 60 s, accent after. A collapsed group header shows the sum of its children's badges.
  Files: server Music hub broadcaster, `DashboardNotifier`, `openapi/v1.json`; app `HubEvent.kt`,
  `feature/shell/ui/ShellScreen.kt`.
  Depends: none.
  Done-when: an Api test shows a queued request pushes count 1 with its enqueue time. A compose test with a
  fake clock shows the badge grey at 59 s and accent at 61 s, and the collapsed Music header shows the sum.
- **S-UF-N4a** [new] The channel switcher sorts live channels first, searches past 5 channels, and jumps
  with Ctrl+1 to Ctrl+9.
  Order: live channels by viewer count, then the rest alphabetically. A search field appears when the user
  has more than 5 channels. Ctrl+1 to Ctrl+9 select the first nine in that order.
  Files: app `feature/shell/state/ChannelSwitcherController.kt`, `feature/shell/ui/ShellScreen.kt`.
  Depends: S073 (a live-accurate roster).
  Done-when: a unit test sorts a mixed roster into the stated order. A compose test presses Ctrl+2 and
  `activeChannelId` becomes the second channel.
- **S-UF-N4b** [new] The channel is in the URL, so a shared link opens the same channel and page.
  The route becomes `#/c/<channel-login>/<page>`. On load it selects that channel when the caller has
  access; when they do not, the N5 explanation shows. A switch rewrites the URL. Old `#/<page>` links still
  resolve.
  Files: app `core/navigation/RouteStore*`, `ShellRouteSlug.kt`, `ShellRouteMemory.kt`.
  Depends: S-UF-N5a.
  Done-when: a test parses `#/c/stoney_eagle/commands` to that channel and Commands, and an old `#/timers`
  still opens Timers.
- **S-UF-M2b** [new] Keyboard mode for chat moderation.
  Build: J and K select the next and previous line, and a selection pauses auto-scroll (M3). D deletes,
  T opens the timeout presets (1 to 4 pick one), B bans, W warns, U opens the user card. Escape returns to
  live scroll. ? lists every shortcut.
  Files: `ChatScreen.kt`, `MultiChatScreen.kt`. Depends: S-UF-M2a, S-UF-M3, S-UF-M1b.
  Done-when: a UI test presses K, K, T, 2 and the selected line's author gets a 10 m timeout call. Escape
  clears the selection and the feed follows the newest line again.
- **S-UF-M6c** [new] Keyboard actions in the Queue.
  Build: J and K move, A approves, D denies, U opens the user card.
  Files: queue composable. Depends: S-UF-M6a, S-UF-M1b.
  Done-when: a UI test presses J then A, and the second row's approve call fires.
- **S-UF-N3b** [new] The moderator Queue nav item shows the unified queue count with the same aging rule.
  The badge reads the M6 queue's count and oldest age from the same push that updates the Queue page.
  Files: app `feature/shell/ui/ShellScreen.kt`.
  Depends: S-UF-M6, S-UF-N3a.
  Done-when: a compose test shows that a held AutoMod message plus a TTS approval read "2", and resolving one
  drops it to "1" without a reload.
- **S-UF-M7a** [new] A "Chat is spiking" banner offers Shield, Followers-only 10 m, Slow 30 s and Dismiss.
  Build: when the message rate passes 3 times the stream's 10-minute average, or more than 20 first-time
  chatters arrive within 1 minute, the server pushes a spike signal. Chat shows a banner with **Shield
  mode**, **Followers-only 10 m**, **Slow 30 s**, **Dismiss**, and each button shows its on state once
  active ("Slow · 30 s"). The rate and first-chatter counts reuse `ChannelBaseline`.
  Files: a spike detector over chat events, hub push, `ChatScreen.kt`. Depends: none (shares
  `ChannelBaseline` with S-SPAM-LOCKDOWN-WIRE).
  Done-when: a detector test with a 10-minute baseline of 10/min fires at 31/min and not at 29/min, and
  fires on 21 first-time chatters in 60 s. A UI test presses Slow 30 s and the pill reads "Slow · 30 s".
- **S-UF-M7b** [new] A chat line's menu can delete all like it and time out everyone who sent it.
  Build: **Delete all like this** (same normalized text, last 2 minutes) and **Time out everyone who sent
  this**. Each shows the count first ("Time out 18 users for 10 m?"), then reports the result with Undo.
  Files: chat moderation service (normalized-text match over the last 2 min), `ChatScreen.kt`,
  `MultiChatScreen.kt`. Depends: S-UF-M4b.
  Done-when: a service test with 18 senders of one normalized text (case and whitespace differences
  included) times out exactly those 18. Undo lifts all 18 timeouts.
- **S-UF-M7c** [new] Ctrl+Shift+S toggles Shield mode from any page.
  Files: shell key handler, `ModerationApi.setShieldMode`. Depends: none.
  Done-when: a UI test on the Commands page presses Ctrl+Shift+S and the shield PATCH is sent with the
  toggled value. The toast names the new state.
- **S-UF-M8b** [new] A moderator can block one viewer from song requests, for this stream or permanently.
  Build: each row's menu adds **Block Ana from song requests** with "this stream" or "permanently".
  `!sr` from a blocked viewer gets a re-wordable refusal slot. New entity, BOTH migration sets.
  Files: Music entities + migrations, `MusicService` admission, `SongRequestBuiltin.cs`, Song Requests screen.
  Depends: S-UF-M8a.
  Done-when: after a stream-scoped block, that viewer's `!sr` is refused with the slot text, and after
  `stream.online` it is admitted again. A permanent block survives the next stream.
- **S-UF-T7b** [new] **Approve and trust Ana for this stream**: Ana's later messages that stream skip
  approval.
  Build: a second option on Approve. It records a per-stream trust for the viewer that ends with the stream.
  Files: a trust row (both migration sets) or stream-scoped cache, `TtsDispatchService.cs`, the queue row menu.
  Depends: S-UF-T7a.
  Done-when: after "approve and trust", Ana's next request in the same stream dispatches directly, and in the
  next stream it queues again.
- **S-UF-A2b** [new] **Send test to chat** sends the rendered line once, prefixed "[test]", without saving.
  Secondary button inside the A2a panel; the server sends the preview output through the normal chat router
  with a "[test]" prefix, rate-limited as write-cheap (D11) and audited as a test send.
  Files: `TemplatesController.cs`, preview service, `ChatPreviewPanel`.
  Depends: S-UF-A2a.
  Done-when: an Api test asserts one outbound chat send whose text starts "[test]" and equals the preview
  line, and that no command/timer/response row was written.
- **S-UF-A4c** [new] The empty Commands page shows six starter cards instead of "No commands yet".
  `!socials`, `!discord`, `!schedule`, `!lurk`, `!so`, `!rules`; each opens the A4a form pre-filled with its
  preview already rendered. Starter content comes from the platform template catalogue (the S-ADMIN-2 spine)
  so the owner can edit it, not from app literals.
  Files: `CommandsScreen.kt`, platform content templates for commands, strings.
  Depends: S-UF-A4a.
  Done-when: a jvmTest on a channel with zero custom commands renders six cards; clicking `!lurk` opens the
  form with name `lurk` and its reply filled, and saving creates exactly that command.
- **S-UF-A5d** [new] Each event-response row shows when it last fired ("2 h ago").
  Add `LastFiredAt` to the event-response entity (BOTH migration sets), stamped by the live dispatcher (not by
  tests), on the list DTO and pushed on the hub so the row updates live.
  Files: event-response entity + both migration sets, the event-response dispatcher, DTO, `openapi/v1.json`,
  `EventResponsesScreen.kt`.
  Depends: S-UF-A5a.
  Done-when: an Infrastructure test dispatches a follow and asserts `LastFiredAt` moved, a test fire leaves it
  unchanged, and a jvmTest renders the relative time from the DTO.
- **S-UF-A7f** [new] **New pipeline** offers six templates plus Blank.
  "Shoutout when a raid arrives", "Sound and chat line on a reward", "Welcome first-time chatters", "Song
  request with a cost", "Timed giveaway reminder", "Clip on a command", plus **Blank**; templates come from
  the platform pipeline content (S-ADMIN-2d spine) so the owner edits them; each creates the pipeline with
  its trigger and steps and opens the editor.
  Files: `PipelinesScreen.kt`, platform pipeline content seed, strings.
  Depends: S-UF-A7e.
  Done-when: a test per template creates it and asserts the resulting graph validates and its test run
  (S-UF-A7c) captures the template's chat line.
- **S-UF-V2b** [new] "@Ana your request Song is playing now," on by default; consecutive requesters merge into one line.
  Build: on track start, when the track came from a request, send the notice (a reply slot with an
  on/off setting, default on). Two requesters starting back to back within one notice window merge into
  one line.
  Files: the now-playing change handler, `MusicConfig` (toggle, BOTH migration sets), tone catalogue.
  Depends: S-UF-V6a.
  Done-when: a test advancing to a requested track emits exactly one notice naming the requester. With the
  toggle off, none. Two quick consecutive request starts produce one merged line.
- **S-UF-V5b** [new] Built-in `!points` (alias `!balance`) answers balance and rank.
  Build: "@Ana you have 1,240 Nomz, #12 in this channel." A re-wordable slot. A viewer with no wallet gets
  "you have 0 Nomz".
  Files: new `PointsBuiltin`, builtin registry + `DefaultCommandsSeeder`, tone catalogue. Depends: S-UF-V5a.
  Done-when: a test with a 1,240 balance ranked 12th returns the exact line, and `!balance` routes to the
  same builtin.
- **S-UF-V5d** [new] A public commands page, linked from `!commands`.
  Build: an anonymous, rate-limited route (D11 anonymous tier) plus a public page listing each enabled
  public command with its description, who can use it and its cooldown. `!commands` appends "All
  commands: <public base>/c/<channel-login>". The link uses the instance's public base URL, so
  self-host needs no NoMercy domain.
  Files: a public commands controller, the dashboard public route, `CommandsBuiltin.cs`.
  Depends: S-UF-V5c.
  Done-when: an anonymous API test returns the channel's enabled commands with description, role and
  cooldown, and omits disabled ones. The `!commands` line ends with that URL.
- **S-UF-N1d** [new] A Pinned group of at most 8 pages heads the sidebar, with role defaults and
  pin/unpin.
  A **Pinned** group sits at the top with at most 8 pages. The defaults depend on the role. Broadcaster:
  Dashboard, Chat, Commands, Event Responses, Overlays, Music, Moderation, Settings. Moderator: Dashboard,
  Chat, Moderation, Review Queue, Viewers, History, Song Requests, TTS. Editor: Dashboard, Commands, Event
  Responses, Timers, Overlays, Pipelines, Sound Clips, Chat. Every nav item has pin/unpin in its right-click
  menu and in a "…" overflow menu that keyboard focus also reveals. The pinned set is saved per user per
  channel on the server. A page the role cannot open is never pinned.
  Files: server a user-channel nav-prefs read/write (entity in BOTH migration sets), `openapi/v1.json`;
  app `feature/shell/**`.
  Depends: S-UF-N1a; S072 (the regroup), so pins point at final groups.
  Done-when: an Api test shows a pin persists per (user, channel) and a 9th pin is refused. On a 1080 px high
  window, a fresh broadcaster sees 8 pinned items plus collapsed group headers above the fold (a measured
  compose test).
- **S-UF-N2a** [new] Ctrl+K (Cmd+K on macOS) opens a palette that finds pages, commands, viewers and
  channels.
  The palette opens from any page and from a search field at the top of the sidebar. It searches the pages
  the caller can open, the channel's commands, viewers by name (`communityApi.searchViewers`) and the
  caller's channels. With an empty query it lists the last 5 used items first. Each result row shows its
  shortcut.
  Files: app new `feature/palette/`, `feature/shell/ui/ShellScreen.kt`, a recents store.
  Depends: none.
  Done-when: a compose test presses Ctrl+K, types "tim" and Enter, and the Timers page is selected. After 6
  picks, an empty query lists the 5 most recent first.
- **S-UF-N2b** [new] Palette actions take inline arguments, and actions the role lacks are shown greyed with
  the role they need.
  Actions: `timeout <name> 10m`, `ban <name>`, `title <text>`, `ad 60`, `clip`, `marker`, `skip song`,
  `raid <channel>`. Each runs through the same controller call and safety step as its button (H3, X2). An
  action whose action key the caller lacks is listed greyed with "Needs Editor" (the role from the
  server's 403 shape, X4), not hidden.
  Files: app `feature/palette/**`, the LiveOps, Moderation and Music controllers.
  Depends: S-UF-N2a, S-UF-H3b.
  Done-when: a keyboard-only compose test runs every H3 live action from the palette. `ad 60` starts the
  5-second delayed send. A Moderator sees `title` greyed with "Needs Editor".
- **S-UF-T4c** [new] **Silence TTS** also sits on Home's Live strip and in the command palette.
  Build: the same control and state as S-UF-T4a, on the H1 Live strip and as a palette action (N2), for
  Moderator and up.
  Files: `feature/home/ui`, the palette registry.
  Depends: S-UF-T4a, S-UF-H1, S-UF-N2.
  Done-when: pressing it on Home flips the TTS page header to "TTS paused" through the hub push, without a
  reload.
- **S-UF-I3e** [new] Changing the tone shows three sample lines in the old and new tone side by side.
  Today the tone confirm shows only follow/own counts (`ToneChangeDialog.kt:36-47`). Build: the dialog renders
  three representative builtin lines (e.g. song queued, cooldown, game won) through the real tone catalogue for both
  tones, with sample data; the existing confirm and counts stay.
  Files: `ToneChangeDialog.kt`, a tone-sample read (server renders through `ToneTemplateCatalog`), `strings.xml`.
  Depends: none.
  Done-when: a test asserts the three old/new pairs equal what the catalogue composes for those slots and tones.
- **S-UF-I4b** [new] "Send test post" posts the go-live message for real and links to it.
  Today preview only (`DiscordController.cs:270`). Build: `POST /discord/configs/{id}/test-post` renders the
  config with sample stream data and posts to the chosen channel through the bot gateway, prefixed "Test from
  NomNomzBot"; returns the message URL; the dashboard shows "Posted · Open in Discord" at the button; failures say
  why (missing permission in that channel, deleted channel).
  Files: `Api/Controllers/V1/DiscordController.cs`, Discord notification service, `DiscordApi.kt`,
  `DiscordScreen.kt`, `strings.xml`. Depends: none.
  Done-when: a test asserts one outbound create-message call with the rendered body and the returned link; a 403
  from Discord renders the permission sentence, not raw text.
- **S-UF-X8a** [new] A shortcut registry and a `?` sheet that lists every shortcut on the page.
  Today shortcuts cannot be discovered. Build: `ShortcutRegistry` in the shell; a screen registers (keys, action
  label resource, handler) while it is shown and is removed on leave; `?` (outside text fields) opens a sheet listing
  global then page shortcuts; the palette (S-UF-N2) and moderator keyboard mode (S-UF-M2) read the same registry.
  First adopters: Home live actions and the Chat composer send.
  Files: `app/core/navigation/ShortcutRegistry.kt` (new), shell, `HomeScreen.kt`, `ChatScreen.kt`, `strings.xml`.
  Depends: none.
  Done-when: a jvmTest presses `?` on Home and asserts the registered actions are listed; after navigating away
  Home's entries are gone; pressing a registered key runs its handler once; `?` typed in a text field does not open
  the sheet.

- **S-QUOTE-REPLY** [idea, later; owner 2026-10-08] `!quote add` as a chat reply quotes the replied-to message and credits its author.
  Owner, verbatim: "add the !quote creation on reply and credit the user automatically".
  Today the streamer types the text and `- @QTkittE` by hand (stream 2026-10-08). With a Twitch reply
  (`reply-parent-msg-body`, `reply-parent-user-login`), bare `!quote add` stores the parent message as the
  quote and its sender as the author, with the current game and date. Same on every platform that has
  replies; a plain `!quote add <text>` keeps working.
  Files: `QuoteBuiltin.cs`, the chat message reply metadata, quote tests.
  Done-when: a test sends `!quote add` as a reply to QTkittE's message and asserts a stored quote with that text,
  author QTkittE and the live game, and the bot line names the author.

## Phase 4B — the surfaces round four found (U·Part E) — existing features, same stability-first rule

- **S100-remaining** Custom data sources truth — drop or wire `InboundWebhookEndpointId` (U·E3);
  tracked as S-CUSTOMDATA-PUSH in Phase 4.
- **S101** Supporters — provider list + capabilities from the backend (`GET /supporters/sources`),
  mode-correct connect forms (secret / socket token / OAuth connection), error state + reason, staleness-
  derived status, per-connection test; resolve `SupporterUserId` where payloads allow + amount-scaled
  earning; dedup unique-violation handled; event-type in Patreon/Treatstream dedup key; source filter;
  ingest failure counter surfaced (U·E4). Done-when: all 11 adapters connectable and truthful.
- **S102** Billing/usage truth — Usage panel reads real counts for count-capped keys, localized labels,
  unlimited rendered; `UsageQuotaExceededEvent` + `SubscriptionTierChangedEvent` consumers; `free` tier
  limits seeded; downgrade at-period-end + over-cap warning (U·E4).
- **S103** Bundles + pick lists — export all 12 types; type filter select; semver + tags chips; installed
  version compare/update; pick-list anti-repeat window, per-item weight/enable, ETag, bulk paste/import/
  reorder (U·E4).
- **S104** Media share + sound + assets — media player widget (system surface) consuming `GetNext`;
  moderation rows with thumbnail/link/name; submitted/playback events as trigger sources; paged queue;
  sound handle threaded end-to-end; upload dialog with volume/trigger/cooldown/floor; clip replace;
  asset picker wherever a media URL is configured; used-by guard; limits shown; paging (U·E2).
  UF·M6: Media-share moderation rows (thumbnail, link, name) are the shared Queue row from S-UF-M6a, not
  a separate list (spec M6).
- **S105** OBS + VTS truth — OBS page consumes OBS events; scene/source/input pickers in pipeline
  fields; source-visibility + replay-buffer on the control screen; bridge error vs offline;
  edit-reset fix; VTS probe + bridge status; inventory failure vs locked; parameter/tint control;
  endpoint prefilled + validated (U·E2).
- **S106** Stream / live-ops page — dedicated Stream destination (stream info incl. language per
  platform connection, polls/predictions with live results + hub refresh, ad countdown + snooze, raids,
  markers, clips, shield, hype train, goals, charity, guest star); errors not swallowed; raid-pending
  cleared; platform badge on every control (U·E1). Done-when: an operator runs a poll and sees votes
  move without reload.
- **S107** Schedule + journal — pickers for start/timezone/duration, edit seeds timezone, formatted rows,
  webcal subscribe URL surfaced; journal list/query endpoint + browse/filter/inspect UI; rebuild status
  polling; replay/import-legacy reachable or removed (U·E1).
- **S108** Analytics truth — failures visible, selectable window + metric, local-day boundary,
  platform-analytics client (U·E1).
- **S109** Code scripts developer experience — capability catalogue + per-script declared/granted/denied
  view with links to the toggles; all failing capabilities reported at save; SDK types failure visible;
  starter templates + capability chooser; used-by view; test-run with triggering user; execution history;
  bridge unwired capability throws; desktop editor parity decision stated in-app (U·E3).
  UF·A8: Creating a script opens a template picker ("Reply with a random fact", "Call a web API", "Keep a
  counter", plus Blank) instead of an empty source textarea (`CodeScriptsScreen.kt:190-196`); each
  template saves, compiles and passes its own test run.
- **S110** Automation + federation — Stream Deck run-pipeline/run-command action with picker; federation
  opt-in validated server-side, peer/capability pickers, Direction collected (U·E3).
- **S112** Self-host ops — version stamping (`/health/version` real); ready = migrations + EventSub,
  Degraded ≠ ready; update check + notice; pre-migration DB snapshot + documented rollback;
  backup/restore verb in deploy scripts; versioned image tags; firewall + log path documented, log
  size cap; tray parity on Linux/macOS or printed URL/PID; `.env` dev-password warning at boot;
  boot-time notice in saas mode (U·E5).
- **S113** Quality gates — in-process E2E host fixture so the suite runs by default; typed
  `ProducesResponseType<T>` on the 157 schema-less operations + a regenerate-and-diff contract test; Esc
  in the shared dialog; label the 17 icons; move the 47 literal labels to strings.xml; locale date/number
  formatter; hub reconnect jitter; `primaryChannel()` cached (S050 dependency); Wasm optimize step with a
  size budget; chat decoration + pronouns + engagement get a settings surface (U·E6, E4).

## Phase 6A — platform admin: reliable system-level management (U·Part D) — safety items first, then reach

- **S087** IAM mutation audit + guards — every assign/revoke/create/deactivate/reactivate writes an
  `IamAuditLog` row with target/role/scope; create transactional + validate-before-mutate; no duplicate
  or inactive-target assignment; last `iam:manage` holder protected; flag changes audited (U·D2).
- **S090** Support access that works — session grants scoped read-only Plane-B visibility (RoleResolver
  reads the session); list active grants; any `iam:manage` holder can end any grant; expiry reaper;
  "view as tenant" reuses preview-as-viewer (client downgrade) (U·D4). Done-when: support staff can read
  a tenant's console without impersonating.
- **S091** Platform-wide user controls — user detail endpoint (channels, identities, sessions,
  consent); platform disable/ban; `MergeIdentitiesAsync` exposed; compliance key for admin erasure
  (not `tenant:access`) (U·D3).
- **S092** Tenant ops — delete/purge + ownership transfer (writes `DeletionAuditLog`); per-tenant billing
  state + quota/limit view; re-run seeds for a tenant; rotate tenant tokens/secrets; `IgnoreQueryFilters`
  on admin lists; search by id/owner/GUID; Sort/Order honoured; real stats (no hardcoded "healthy"/0);
  rate limits + explicit target confirmation on destructive admin ops (U·D3).
- **S093** Ops visibility — EventSub session inventory per broadcaster; token health across tenants;
  worker status + queue depths; error-log surface; AdminHub connect snapshot + scoped pushes;
  break-glass/denial alerts from `IamAccessEvaluatedEvent` (U·D2/D3).
- **S094** Billing roles — `billing:write`/`billing:grant` keys on the four billing writes; `billing:refund`
  endpoint or key removed; `platform-billing` role usable (U·D2).
- **S095** Admin UI truth — render `state.error` + every slice's failure; writes route through
  `actionError`; paging on every list; refresh per tab; hub live state truthful + connect errors
  surfaced; Admin entry in profile menu gated on Plane-C roles with chrome swap + per-page
  routes/deep links (U·D6). Done-when: a 403 on any admin write is visible.
- **S096** Admin UI reach — flag editor (enable/rollout/tier/mode + per-tenant overrides); invite dialog
  (count/tier/expiry/founder); grant tier/founder actions; support-access begin/end + active list;
  impersonate confirm + justification; reasons + confirm on revoke/deactivate; Ban escalated behind
  name-echo confirm; audit filters as pickers + date range; role keys viewable + role CRUD; Channels tab
  merged into Tenants; timestamps formatted; one primary action per admin page (U·D6, K).
- **S097** System-level content — `SystemPreset` (kind command|pipeline|event-response|pick-list|tone|
  announcement, key, payload, version, enabled, origin seeded|operator) seeded from today's static
  catalogues; `/admin/presets` CRUD + `SystemPresetAdoption` (auto|optin|declined, version) with push-to-
  all and per-tenant opt-in; `Widget.IsSystem` + delete protection + restore; catalogue version stamp on
  gallery items + installed widgets ("update available"); admin kill-switch for a first-party widget and
  a builtin (`BuiltinCommandRegistry`); `PlatformNotice` (announcement/maintenance banner) read on
  bootstrap (U·D5). Done-when: the operator creates a custom command preset and every opted-in tenant gets
  it without a redeploy.

## Phase 7 — polish and structure

- **S080** Sleak pass (K) — toggles neutral + one accented CTA per screen; chat-colour clamp; accent
  derivation floor; form width cap; random-responses segmented control; chat-mode on/off state;
  concentric radius tokens; 13 px muted contrast; one identity block; re-render the six screens +
  Overlays/Economy/TTS/Integrations/Pipelines and re-run the checklist.
  UF·N4: The bottom-of-sidebar identity block is gone. The profile menu (language, reconnect, preview as
  viewer, sign out) lives in the channel header's dropdown.
- **S081** Widget component splits (W·§7/§8 i11) after S058; `WidgetGalleryItem` file-set storage first.
- **S082** Stacked-transition chat style 🔒 reference (W·§8 i5/i8). The drop game redesign moved to the S-DROP-* slices (OWNER REQUEST 2026-10-07).
- **S083** Render-manifest + per-page hub event-class subscriptions.
- **S084** Remaining per-widget nits (W·§8 i10), the 15 code scripts test-run on the live channel, S
  LOW/informational list.
- **S-GLYPHBUTTON-A11Y** found by S047-remaining (39314dd5): `GlyphButton.kt`'s `clearAndSetSemantics`
  wipes ancestor-contributed Disabled/stateDescription from its own semantics node, so a disabled
  `GlyphButton` only exposes its disabled state via a wrapping node (e.g. `ManageGate`'s `Box`) — affects
  every disabled icon-button app-wide, not just the pipelines Test action. Done-when: a disabled
  `GlyphButton` reports Disabled/stateDescription on its OWN semantics node (assistive tech reads it
  without depending on a specific wrapper), proven by a jvmTest on the component directly.
- **S-AUDIT-REMAINDER** Interactive-surface classes still open (moved from the retired 2026-07-20 audit
  ledgers). Re-verify each against the live client before fixing; drop any that no longer reproduce.
  (1) **C5 stale-after-write:** Discord roles card (`DiscordScreen.kt`, roles keyed on
  `connection.id`, role add/edit/delete/post never re-fetch); Economy `JarManageDialog` memberships
  (`LaunchedEffect(jar.id)`, invite/accept/remove reload the page, not the dialog; a `getJar` failure
  reads as "no memberships"). (2) **C1 can't-unbind:** Timers pipeline, ChatTriggers pipeline→text and
  Rewards limits/colour cannot be cleared (`explicitNulls=false` drops the null) — needs an explicit
  clear flag on the update DTOs. (3) **C6 empty-state:** Roles list still shows Empty instead of
  Ready. (4) **C4 capability without UI:** Admin FeatureFlags toggle, grantTier/grantFounder/
  beginTenantAccess, federation peer keys, settings validateInvite, schedule cancelSegment (one
  occurrence), games revokeConsent, chat slowModeDelay/followersOnlyDuration inputs. (5) **C9 pickers:**
  Economy jar contribute/withdraw/invite and Participant Points/Store transfer take raw ids — use
  `SearchPickerField`. (6) Single defects: `ScheduleScreen` `SegmentDialog` edit seeds timezone/
  duration blank while `canSave` requires them (title-only edit impossible); Economy `AccountsSection`
  reads the first page only (`EconomyApi.accounts`), so accounts past the first page are unreachable;
  analytics opt-out failure feedback;
  `ChatController.ban` partial-failure surface; `AnimatedImageDecode` Skia bitmap leak (`.close()` per
  frame); file-picker `<input>` leak; CustomEvents field-map serialization; `run_code` `code_script_id`
  picker; drop the unsupported "svelte" framework option. Done-when: each fix has a consequence test
  (state change visible after the write) and a rendered-client check.
  UF·X3: (3) the Roles empty state uses S-UF-X3a's `EmptyFirstUse`; (5) the raw-id pickers use S-UF-X5a's
  viewer picker.
- **S-READINESS-REMAINDER** Configuration gaps left after the 2026-07-19 readiness sweep: music
  playback-volume slider on the Music screen (`song_volume` action and `SetVolumeAsync` exist); direct
  VTube Studio model-move control (`vts_move_model` action exists, no screen control); Assets
  tags/folders; a click-through of economy, webhooks, sound and OBS-mixer screens on the rendered
  client; Helix `schedule/icalendar` and `clips/downloads` coverage checks (full external-API coverage
  rule — verify against live docs first).
- **S-APPTESTS-FLAKE** `NomNomzBot.Application.Tests` fails about 1 run in 20 and the failing test is
  not named. Done-when: the next red run's test name is captured and that test is fixed so it fails
  only for the right reason.
- **S-COVERAGE-REMAINDER** External-API coverage gaps found by the retired requirement-test pass
  (the `Requirements/` suites are not in the tree). Verify each against the live API docs and current
  code, then implement (full-coverage rule: a gap is added, never dropped): YouTube
  `liveChatModerators` (no code hit today); Discord webhook management (no code hit today) and the
  remaining Discord guild surface (edit/delete message, list members, create channel) beyond
  `IDiscordBotGateway`; Discord OAuth moved into the descriptor-driven `IOAuthProviderRegistry`
  instead of the bespoke `DiscordOAuthController`; Twitch Helix analytics/conduit/extensions/drops
  are org-gated or opt-in and stay under the ROADMAP owner-confirm list. Done-when: each capability
  has a service method, a route, and a test that asserts the outbound request shape.
- **S-LEADMOD-APP-RENAME** 🔒 pending owner answer on the LeadModerator display name. Rename Kotlin
  `ManagementRole.SuperMod` to `LeadModerator` plus its string keys (the server already says
  LeadModerator). Done-when: no `SuperMod` identifier or string key remains under `app/`, and
  `ShellNavTest` and the manage-gate tests pass.
- **S-RETIRE-LEGACY** delete `PermissionsController` + `IPermissionService` + `PermissionService`,
  the unused `commands:builtin:*` seed keys in `ActionDefinitionSeeder`, and the legacy
  `ChannelSubscription` entity (both migration sets). Done-when: a full caller trace (DI
  registrations, reflection scans, routes, openapi, app client) shows no caller before deletion, and
  build, both migration checks and `ApiContractTest` are green after it.
- **S-UF-O4a** 🔒 [fix] A widget row shows name, status chip, toggle, **Test** and **Configure**; the rest moves to an overflow menu.
  Owner decision: the spec reaches **Edit code** only through **Clone to edit** so an installed widget always
  stays updatable, but today editing a catalogue widget in place is deliberate (`isCustomized` + "Reset to
  default", `core/network/WidgetsApi.kt:396-399`, strings 1775-1779). Decide: keep in-place edit (behind the
  overflow) or require Clone. Otherwise: status chip "Loaded in OBS" / "Not in OBS"; Versions, Rename, Clone,
  Rotate URL, Update/Reset, Delete in the row's "…" menu (keyboard reachable); words follow the glossary:
  page and nav **Overlays**, each item a **widget**, header **Add widget**, dialog "Add a widget"; retire
  "Create Overlay" and "Create Overlay Widget" and the "overlay %1$s" control labels (en + nl).
  Files: `WidgetsScreen.kt`, strings (en + nl).
  Depends: S062 (Configure form).
  Done-when: a jvmTest asserts exactly four inline controls per row plus a "…" menu holding the rest; a
  resource test fails on "Create Overlay" and on "overlay %1$s" labels.
- **S-UF-O5b** [fix] The OBS page is three tabs: Connection, Live control, Advanced.
  **Connection** (default until connected; numbered steps with OBS's menu path, a **Paste** button on the
  password), **Live control** (scenes, stream and record, audio mixer, studio mode; default once connected),
  **Advanced** (filters, source actions, hotkeys, screenshot, raw and vendor requests).
  Files: `ObsScreen.kt`, strings.
  Depends: S-UF-O5a.
  Done-when: a jvmTest opens the page disconnected on Connection and connected on Live control, and every
  existing card is reachable under exactly one tab.
- **S-UF-A1d** [fix] Same words for the same thing across editors, and one blast-radius load type.
  Rename "Who can trigger it" (strings 2246, 4206) to "Who can use it", "Bound pipeline" / "Run pipeline
  (optional)" (1053, 2254, 3476) to "Pipeline", and retire "Add" as a create verb (2175, 2205, 2262) in en
  and nl. Merge `PipelineDeleteConfirmDialog.kt:46` `BlastRadiusLoadState` into
  `core/consequences/DeleteBlastRadiusDialog.kt:102`.
  Files: strings (en + nl), `feature/pipelines/ui/PipelineDeleteConfirmDialog.kt`, `core/consequences/`.
  Depends: S-UF-A1a.
  Done-when: a resource test fails if any of the retired labels exists in en or nl; one
  `BlastRadiusLoadState` type remains and the pipeline delete confirm test still renders its dependents.
- **S-UF-A6b** [fix] A live one-sentence summary under every trigger and timer form.
  "When anyone says *discord* (any case), the bot replies once every 30 s at most." / "Every 30 minutes, if
  at least 5 chat messages arrived since the last one, the bot types one of 3 messages in order." Built from
  string resources with plural forms (en + nl), recomputed on every field change.
  Files: `ChatTriggersScreen.kt`, `TimersScreen.kt`, strings.
  Depends: S-UF-A6a.
  Done-when: table-driven jvmTests assert the sentence for match type x case x cooldown, and for interval x
  min-activity x message count x fire-once, in en and nl.
- **S-UF-A7g** [fix] One **Add step** button opens a searchable palette grouped by job.
  Replace the six header buttons (`PipelinesScreen.kt:808-813`) and the lane menus with one **Add step** that
  opens a searchable palette grouped Chat, Media, Moderation, Economy, Integrations, Logic; If, Switch,
  Loop, Random and Try live under Logic.
  Files: `PipelinesScreen.kt`, palette grouping from the backend catalogue, strings.
  Depends: S-UF-A7a.
  Done-when: a jvmTest asserts the header has one add button, searching "if" lists If under Logic, and every
  catalogue action appears in exactly one group.
- **S-UF-A8b** [fix] "Pick list" is called Random Responses in every label, dialog and doc.
  Rename strings 2027-2029, 2192, 4007, 5359 (and nl) and the user docs; the token `{list.pick.<name>}` stays.
  Files: strings (en + nl), `docs/`.
  Depends: none.
  Done-when: a resource test fails on "pick list" (any case) in en or nl user-facing strings.
- **S-UF-N1b** [fix] No two sidebar pages share an icon.
  Give MultiChat, ChatTriggers and Schedule glyphs of their own (`ShellScreen.kt:1517-1565`).
  Files: app `feature/shell/ui/ShellScreen.kt`, `core/designsystem/icon/**`.
  Depends: none.
  Done-when: a unit test over `ShellRoute.entries` asserts `icon()` is injective.
- **S-UF-O2** [fix] The top of Overlays lists every browser source the channel needs, with status and Copy.
  An **OBS sources** panel: each enabled widget, the TTS overlay, the Audio widget page and the OBS bridge
  when bridge mode is on. Each row: a status ("Loaded in OBS 2 min ago", "Never loaded", "Last seen 3 days
  ago"), **Copy**, and with an OBS connection **Add to scene** (S-UF-O1b). Widgets gain a persisted
  `LastSeenAt` stamped on overlay detach and heartbeat (BOTH migration sets) so status survives a restart.
  The TTS and OBS pages link to this panel instead of showing their own URLs.
  Files: `WidgetsScreen.kt`, `TtsScreen`, `ObsScreen.kt`, `OverlayPresenceRegistry.cs` / `OverlayHub.cs`,
  widget entity + both migration sets, widget DTO, `openapi/v1.json`.
  Depends: S062 (presence push).
  Done-when: an Infrastructure test asserts `LastSeenAt` is written when the source disconnects; a jvmTest
  renders one row per enabled widget plus TTS overlay and Audio widget with their status strings; the TTS
  page no longer renders a URL.
- **S-UF-O3c** [fix] After a rotate the OBS sources panel opens in update mode with a countdown.
  "Old URLs stop working in 14:32"; each row is marked "Updated" when presence reports it loaded with the new
  token.
  Files: `WidgetsScreen.kt` (O2 panel), presence push.
  Depends: S-UF-O2, S-UF-O3a.
  Done-when: a jvmTest with a fake clock renders the countdown from the returned expiry and flips a row to
  "Updated" on a presence push carrying the new token.
- **S-UF-O3b** [new] With an OBS connection, **Update all sources in OBS** rewrites every source's URL.
  After a rotate, the bot lists OBS browser inputs whose URL matches an old token and sends
  `SetInputSettings` with the new URL for each; each row turns "Updated" as OBS reloads it.
  Files: `ObsControlService.cs`, `ObsController.cs` (Api), `openapi/v1.json`, the update-mode panel.
  Depends: S-UF-O3a, S-UF-O3c.
  Done-when: a fake-OBS test with three matching inputs and one unrelated asserts exactly three
  `SetInputSettings` calls carrying the new URLs.
- **S-UF-I3f** [fix] "Rebuild projections" becomes "Rebuild statistics from history" with one sentence on when
  to use it.
  Today `journal_rebuild*` reads "Rebuild projections … read models" (`strings.xml:1839-1841`). Build: label
  "Rebuild statistics from history", one-line when-to-use, confirm button "Rebuild statistics", en+nl.
  Files: `strings.xml` (en, nl). Depends: none.
  Done-when: a resource test asserts the en and nl keys and that no user-facing string contains "projection".
- **S-UF-I4c** [fix] The Discord page is one guided flow: connect, pick channel, write message, send test post,
  turn on.
  Today connect is on Integrations, consent and the master switch are separate gates (`DiscordScreen.kt:251,790-
  820`). Build: on the Discord page, five steps each unlocking the next: 1 Connect a server (OAuth start here);
  2 Pick the announcement channel (postable-channel picker, `DiscordController.cs:208`); 3 Write the go-live message
  with the A2 preview rendered as a Discord embed; 4 Send test post (S-UF-I4b); 5 Turn on announcements (the
  existing `streamer-enabled`). Steps already satisfied render as done.
  Files: `DiscordScreen.kt`, `DiscordController.kt`, `strings.xml`. Depends: S-UF-I4a, S-UF-I4b, S-UF-A2.
  Done-when: a jvmTest walks a fresh channel through the five steps against fake APIs and asserts each step stays
  locked until the previous one is satisfied, and step 5 issues the `streamer-enabled` PUT.
- **S-UF-I6a** [fix] The Channel Points page header says "Channel Points", matching the nav.
  Today `rewards_title` = "Rewards" (`strings.xml:1167`) vs `shell_nav_rewards` = "Channel Points" (177). Build:
  header uses the nav label (en+nl). Files: `strings.xml`, `RewardsScreen.kt`. Depends: none.
  Done-when: a test asserts header text equals the nav label in both locales.
- **S-UF-I6d** [fix] Features rows show a plain name and one line on what the feature does; keys and scopes sit
  behind "Technical details".
  Today the row's secondary text is `featureKey` and scopes print raw (`FeaturesScreen.kt:156,238`). Build: a shared
  collapsed `TechnicalDetails` disclosure (reused by S-UF-I6c and X5) holds key and scopes; rows show name and
  description from resources.
  Files: `FeaturesScreen.kt`, `core/designsystem/component/TechnicalDetails.kt` (new), `strings.xml`.
  Depends: none (F6's permission view may restyle it later).
  Done-when: a jvmTest asserts the key is not in the visible tree until Technical details expands.
- **S-UF-I6c** [fix] "Permits" becomes "Individual permissions" with grouped plain labels and one grant path.
  Today the section is "Permits" (`strings.xml:2611`), the picker shows `action.actionKey` (`RolesScreen.kt:898`), and
  a member-level "Grant" duplicates the permit grant (`strings.xml:2628-2632` vs 2659-2661). Build: rename with the
  subtitle "Give one person one extra ability without changing their role."; actions render as "Moderation · Ban
  users" from a label map (raw key behind Technical details); the member-level Grant is removed, the permit dialog is
  the single way.
  Files: `RolesScreen.kt`, an action-label resource map, `strings.xml`. Depends: S-UF-I6d (Technical details).
  Done-when: a jvmTest asserts no visible `:`-separated key in the picker, the grouped label for
  `moderation:ban`, and that a member row no longer offers Grant; a guard fails when an action key has no label.
- **S-UF-I6e** [fix] Saving a TTS BYOK key asks "Use this key for TTS now?" and sets dispatch mode and provider in
  one step.
  Today the key and the dispatch mode are two settings on two tabs (`strings.xml:838-840,866-873`). Build: after a
  key saves, a prompt "Use this key for TTS now?" with "Use for TTS" sets dispatch mode BYOK and the default provider
  to the key's provider in one config write; "Not now" leaves both.
  Files: `TtsScreen.kt`, its controller, `strings.xml`. Depends: none.
  Done-when: a jvmTest saves an ElevenLabs key, accepts, and asserts one config PUT with mode BYOK and provider
  ElevenLabs.
- **S-UF-I7a** [fix] While the economy is off the page is a three-step setup, and "Turn on economy" finishes it.
  Today the operational views render while the economy is off and the step that makes it do anything sits fifth;
  watch time is seeded off (`EarningRuleSeedOnOnboardingHandler.cs:94`). Build: economy off → only a three-step
  setup: 1 currency name singular + plural with a live sample ("1,240 Nomz"); 2 how viewers earn, watch time
  pre-selected at the seeded rate (10 per window), chat activity optional; 3 what they spend on (games, store, song
  requests; SR cost needs S067). "Turn on economy" saves config, enables the chosen earning rules and turns the
  economy on in one write; only then do leaderboards, accounts, jars and purchases appear. Economy on → today's page,
  Earning rules first after the config card.
  Files: `EconomyScreen.kt`, `EconomyController.kt`, `strings.xml`. Depends: S067 for the SR spend option (the step
  omits it until then). The currency name in chat lines is V5's slice.
  Done-when: a jvmTest on a disabled economy asserts no leaderboard/accounts render, completes the steps, and asserts
  the config write plus the WatchTime rule enabled; a test asserts the operational views appear after.
- **S-UF-X7a** [fix] A glossary guard keeps retired words out of user-facing strings.
  Today "chatter" appears in 16 user-facing strings ("Timeout this chatter?", `strings.xml:2080`). Build: a jvmTest
  reads en and nl `strings.xml` and fails on the PRODUCT-ALIGNMENT retired aliases (chatter, reaction chain, alert
  config, system widget, "browser source" as a noun, "tenant" outside `admin_*` keys, "speaks" for chat), plus an
  en/nl key-parity check; the current offenders are reworded (viewer, event response, widget, overlay).
  Files: guard test, `strings.xml` (en, nl). Depends: none.
  Done-when: the guard passes and fails when "chatter" is put back in any non-admin string.
- **S-UF-T11a** [fix] The TTS page has four tabs by job, opening on the one that fits the moment.
  Build:
  - **Live**: now playing with Skip, the queue, Silence TTS, Send a test line.
  - **Voice**: channel voice, per-viewer overrides picked by name with the picker above Assign, pronunciation
    rules.
  - **Rules**: from S-UF-T11c.
  - **Provider**: from S-UF-T11b.

  The page opens on Live when the channel is live, items are waiting, or the viewer is a moderator, and on
  Voice when offline for Editor and up.
  Files: `TtsScreen.kt`, strings.
  Depends: S-UF-T3b, S-UF-T4a, S-UF-T7a.
  Done-when: jvmTests assert the default tab for (live, Editor) → Live, (offline, Editor, empty queue) → Voice,
  and (offline, Moderator) → Live.
- **S-UF-T11b** [fix] One Provider tab: saving a key asks "Use this key for TTS now?", and removing one
  confirms the fallback.
  Build: Where voices come from (S-UF-T1c) and the BYOK keys sit together. A saved key asks "Use this key for
  TTS now?", and yes sets the source and provider in one write. Remove asks "Remove your Azure key? TTS falls
  back to free voices." with a button that names the act (X2 step 3).
  Files: `TtsScreen.kt`, `TtsController.kt`.
  Depends: S-UF-T1c.
  Done-when: a jvmTest saves an Azure key, answers yes, and the fake API receives one config write with
  `mode=byok`, `defaultProvider=azure`; cancelling Remove leaves the key.
- **S-UF-T1d** [new] "My own TTS server": a channel points TTS at its own synthesis endpoint.
  Today no such plane exists. `self_host` means the operator's configured providers
  (`TtsDispatchService.cs:618-621`).
  Build: a fourth source, a channel-supplied HTTPS endpoint behind the egress allowlist
  (S-EGRESS-ALLOWLIST-CRUD), with a **Test** that proves it returns audio before it can be saved. It falls
  through to the free voices as in S-UF-T1a.
  Files: `TtsConfig` (both migration sets), a provider adapter, the Provider tab.
  Depends: S-UF-T1a, S-UF-T11b, S-EGRESS-ALLOWLIST-CRUD.
  Done-when: a saved endpoint that returns audio is what a dispatch speaks (fake HTTP handler asserted), and
  one returning 500 falls through to Edge.
- **S-UF-T11c** [new] The Rules tab lists every source that can trigger TTS, each linked to its editor, and the
  safety preset with its numbers.
  Build: a read endpoint that enumerates rewards bound to pipelines with `play_tts`, the bits threshold, sub
  messages, commands whose pipeline speaks, and event responses with TTS on. Each row deep-links to its editor.
  The preset shows its numbers.
  Files: a TTS sources query (Infrastructure/Tts), `TtsScreen.kt`.
  Depends: S-UF-T2b (preset field), S-UF-T11a.
  Done-when: a server test seeds one of each source and the endpoint returns five rows with the right editor
  routes; deleting the reward removes its row.
- **S-TPL-TIMEZONE** [new] Template helpers for the time in another city or at an offset.
  Owner, 2026-10-05: "future: time.Amsterdam or time.Paris and time offset options."
  Build: `{time.<zone>}` where `<zone>` is an IANA city name (`{time.Amsterdam}`, `{time.Paris}`,
  `{time.New_York}`) resolved against the IANA database; `{time.offset.<±hours>}` for a fixed offset from the
  channel's time (`{time.offset.+3}`, `{time.offset.-5.5}`); both in the channel's clock format. An unknown
  zone renders the helper name unchanged and is refused at save time by `ITemplateHelperValidator`. Register
  both as `Prefixed` entries in `TemplateHelperRegistry` (AllContexts); a row each in `docs/templates/README.md`
  with a rendered example.
  Files: `TemplateResolver.cs` (next to `{time}` / `{time.utc}`), `TemplateHelperRegistry.cs`,
  `TemplateHelperValidator.cs`, en + nl `template_helper_*` strings.
  Depends: none.
  Done-when: a resolver test at a fixed instant renders `{time.Amsterdam}` and `{time.Paris}` as the same
  wall-clock time, `{time.New_York}` six hours earlier, `{time.offset.+3}` three hours after `{time}`; saving a
  command with `{time.Atlantis}` is refused with the helper named.

- **S-CHAT-MENTION-TODAY — the chat "@" list offers everyone seen today (backlog, low priority).**
  Owner, 2026-11-23: "The chat is missing @username autocomplete for anyone in stream and chat of today" and
  then "Put the @username on the backlog, not important".
  Today: `ChatView.vue` feeds the composer only the names of the chat lines loaded in the page, so lurkers and
  earlier speakers are missing.
  Proposal, not settled: one read of this channel's viewers whose `ViewerProfile.LastSeenAt` (stamped by
  `ChatterPresencePollService` from Helix Get Chatters) is within 24 hours, latest first, merged after the
  loaded speakers, no duplicates. Work in progress (untested, ungated) is saved as
  `C:/Projects/.work/patches/chat-mentionable-wip.patch` (ChatController, ChatMentionableService + test,
  ChatView + spec).
  Done-when: a server test proves tenant isolation and the time window; a dashboard spec proves "@" offers a
  viewer who is present but in no loaded line.

## 🔒 Owner calls still open
- SignalR/Redis backplane for multi-replica (S035) — single-instance acceptable for now?
- Cooldown DB write-through (S040) — scaling investment, defer?
- Sidebar regroup vs `frontend-ia.md` update (S072).
- Per-locale tone catalogue and bot-reply language (S069) — does the bot ever reply in a non-English
  language, and what selects it? `Channel.Language` is saved but read nowhere; D9 needs a decision.
- Drop game mechanic; stacked chat transition reference (S082).
- Pre-existing from BUILD-TODO: authz key names (Plane-C + Gate-2), self-host owner = platform admin,
  user-scripting model (JS-first), YouTube non-BYOC client, Stripe, pipelines 6-surface unification,
  community reposition, data-sources push-bridge, federation transport, Streamer.bot import.
- UF D8: the spec marks some items **new** (S-UF-* tagged `[new]`, Phase 6/7). Ship each in its phase, or
  move it to the tracker as an idea? Also: is S-UF-F3a/F3b (setup ends on a confirmed `!ping`) a minimal
  honesty fix (kept in Phase 4) or a new feature?
- UF S-UF-T1b: decided 2026-10-05 (owner: "edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away"). New channels default to bot-synthesized free Edge voices; the browser voice is
  removed; existing `client_edge` rows read as `self_host` (no migration).
- UF S-UF-F1a: sign-in alone never creates a channel; "Run the bot on my channel" does (changes the D2 / S025
  wording). Confirm.
- UF S-UF-F2a: the shared Twitch app becomes the recommended wizard path over BYOC ("encouraged" today). Confirm.
- UF S072: does the spec's job-based sidebar regroup settle the open "Sidebar regroup vs `frontend-ia.md`" call?
- UF S-UF-O4a: keep in-place **Edit code** on installed catalogue widgets, or reach code only via **Clone to edit**?
- UF S-UF-O3a: after B5, should "Rotate token" rotate every widget's own token (planned) or only the legacy
  channel token, with honest copy?
- UF S-UF-M5: keep nuke Revert unlimited as today, or limit it to 24 h as the spec says?
- UF S-UF-M6: song requests "flagged by trust rules" do not exist as a hold in Music. Add them as a new
  capability, or drop them from the Queue?
- UF S-UF-V6b: may a merged burst thank-you replace streamer-authored follow/sub lines (S069 says tone never
  rewrites authored text)?
- UF S-UF-I3c: should Reset also reset commands, timers and event responses, or stay limited to settings rows?
- UF S-UF-X2a: the server accepts an Undo restore for 60 s while the toast shows 10 s. Confirm, or set both to 10 s.
- UF S-UF-A4a sets the new-command default to 5 s per viewer, and S-UF-T2a uses a 10 s OBS acknowledgement
  timeout. Confirm both.
