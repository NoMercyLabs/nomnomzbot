# Execution plan — the slice index (one ordered queue, top to bottom)

Binding inputs: `PRODUCT-ALIGNMENT.md` (decisions D1–D12) · findings in
`audits.md` (sections: stability-audit-scope-and-plan **S**·F1–F19, widget-quality-audit-scope-and-plan
**W**·open items 1–3, usability-shortcomings-audit-scope-and-plan **U**·A1–A7, B1–B7, C0–C7,
usability-inventory-2026-09-24-audit-scope-and-plan **V**·A1–A6, B1–B8, Part C, sleak-review-2026-08-22 **K**)
and `research.md` (section user-flow-behavioral-spec-2026-10-03, **UF**·F1–F8, N1–N5,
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

Row shape (round 4): one line per row, `ID - what - status/blocker/spec pointer`. The design prose lives in `spec/*.md`; owner quotes live in `owner-words.md`. Rows marked "open" were not proven done; a row is deleted only with `scripts/close-slice.ps1` and its proof.

---

## OWNER REQUEST 2026-12-15 — everything ordered and grouped so it is easy to find

Words (voice, 2026-12-15, verbatim): "there's so much that's not sorted. Like lists are not sorted. Grouped lists are not sorted. So the sidebar has sub items that are not sorted within its group. And this is also a recurring issue, which makes it very hard for me to find something. So things should be visually ordered and visually grouped so things are easier to find based on what they do and why they exist."

### S-ORDER-EVERYWHERE: every list, group and menu opens in a meaningful order
- Sidebar, settings and admin navigation: items inside each group sort by their translated label (locale-aware), and each group holds items by what they do; a guard test fails when a group is unsorted.
- Every data list opens in a sensible default order (names A to Z, time newest first, ranks by value); grouped lists sort inside each group. Lists whose order the user sets (steps, layers, queues, priority rules) keep that order.
- Done when `node scripts/list-sort-check.mjs` reports 0 unsorted data lists and the navigation guard passes.

## OWNER VISION 2026-12-15 — effortless streaming, fully accessible (words: owner-vision-2026-12-15.md)

- **S-LOCALE-INFRA** - the dashboard, the server strings and the bot's chat replies take any number of locales: one locale registry, English fallback per key, a parity check that every locale has every key with the same placeholders, the language picker lists every shipped locale (folds in S-UF-I3d) - open.
- **S-LOCALE-LATIN** - full translations for es, pt-BR, de, fr, it, pl, tr (Latin script, no font work); marked machine-translated until a native speaker checks them; Dutch stays Stoney-checked - open.
- **S-LOCALE-CJK-CYRILLIC** - ru, ja, ko, zh-Hans with self-hosted fonts per language (owner-words 2026-09-08 "a font for each language") - open, after S-LOCALE-LATIN.
- **S-CHANNEL-SWITCH-ONCE** - switching channel works on the first try; now it often takes two - open.
- **S-GUIDED-NEW-STREAMER** - a brand-new streamer gets moderation set up for them: starter mod rules, link protection and bot spam explained with a switch, the slash commands explained, "how do I unban" answered in the place they look (builds on S-IA-STARTER, S-UF-F3b, S-UF-A4c) - open.
- **S-ANALYTICS-ASK** - the question box from the mockup: "what happens to my viewers when a raid comes in / an ad starts", where viewers come from, what they like and dislike - open, needs spec.
- **S-COLLAB-TOGETHER** - streamers join forces beyond shared chat: guided invite, shared overlays and scenes, shared moments - open, needs spec.
- **S-MARKETING-WHY** - the homepage keeps its fun and says why to use the bot and shows its best parts (easy custom commands, OBS, multi-platform); built from the chat feedback - open.
- **S-VIEWER-LOGIN-PAGES** - the viewer "prove who you are" sign-in pages are finished - open.

## S-BAN-PURGE-FOLLOWUPS — left from the ban purge (the purge itself shipped in 60f0da9c4)

A TTS line already playing is not stopped; a media share rejection sends no live event; no dashboard toggle for `moderation.purge_content_on_timeout` (the key exists in `ViewerContentPurgeSettings.cs:23`, no dashboard reader); the system moderator id is Guid.Empty.

## STREAMER REPORT 2026-12-14 (kittE) — a scene command shows a nested scene, not a standalone one

## VIEWER REQUEST 2026-12-14 (anda_six) — timers that follow the stream category

Words (chat, 2026-12-14, verbatim): "can the bot send time automated mesages like discord info and such linked to the category ur streaming so that for example wows info dosnt get spamed in eve and vice verca"

### S-TIMER-CATEGORY-FILTER: a timer runs only while the stream is in its chosen categories
Now: a timer has no category condition (`Domain/Commands/Entities/Timer.cs`, fields up to line 109). `TimerService.cs:110-163` checks only that the channel is live, the interval and chat activity, so a World of Warships timer also fires during an EVE stream. Needed: a timer can list categories (none = every category), picked from the platform's category search, never typed by hand. TimerService skips a timer while the live category is not in its list, and the dashboard timer form shows the picker. Multi-platform: each live platform's category counts on its own, and the message goes only to the platforms whose category matches. Schema change in both migration sets. Done-when: tests prove a timer with a WoWs category stays silent during an EVE stream, fires after a category change to WoWs, and a timer without categories still fires in every category.

### S-CATEGORY-PICKER-OUTSIDE-STREAM: the category picker works in every dialog that uses it
Owner (2026-12-15, screenshot of the timer dialog): "missing translation, searching causes layout shift, large results make the whole doalog scrol instead of the list. jsut write it down".
Now: `CategoryPicker.vue` reads its texts from the stream page's own locale (`views/dashboard/stream/i18n/en.json:22-26`), so outside the stream page the raw key `dashboard.stream.info.categorySearch` shows. The result list appears below the input in the flow (`CategoryPicker.vue:61-90`), so every search pushes the form down, and a long list grows the dialog until the whole dialog scrolls. The same picker is used in `TimerCategoriesField.vue`, `QuoteEditor.vue`, `QuoteDialog.vue`, `RaidRulesPanel.vue`, `SegmentDialog.vue` and `StreamInfoPanel.vue` (6 places).
Done-when: the picker's texts load wherever it is mounted (test: mount it outside the stream page, no raw key); results open in a popover/combobox that floats over the form (no layout shift); the result list has a max height and scrolls on its own; checked by screenshot in the timer dialog and in one quote dialog.

## OWNER REQUEST 2026-12-17 — the five states of every data screen

Owner words (2026-12-17, verbatim): "please take the transcript of this video and summarize the principles https://www.youtube.com/watch?v=3OxMNHG4usM then check them against what we have and write down all the shortcomings".
Source: "The UI Screens You Forgot to Design" (Sajid). Rule: every screen that loads data has five states (loading, empty, error, overflow, loaded); loading always comes first. Principles L1-L8, E1-E5, R1-R5, F1-F5, O1-O5. Audit 2026-12-17: 5 auditors (one per group) plus 5 adversarial checkers over `dashboard/src`; counts below are the checked ones.
Already met: page and panel chrome stay while loading (`PanelCard.vue:158-211`); optimistic toggles roll back and report to the error inbox (`useOptimisticSave.ts:92-131`); null means loading (`usePanelState.ts:30`); Try again on panel errors; only the failed panel breaks; avatar/image fallbacks; totals of known values; truncate with min-w-0; 102 piped plural keys.
Fix each in the shared block first (PanelCard, ListPanel/ResourceList, EmptyState, InlineNotice, FieldError, Button, FormDialog, TableCell, lib/number.ts), so the views inherit it.

- **S-UI-SPINNER-TIMING** (L2, L3) - `PanelCard.vue:130-151` shows the skeleton after 150 ms and hides it the instant data lands (no minimum); every other loader (Spinner, "Loading..." text: ModToolsPanel, ProtectionStatusSection, SourceFilters, PlatformTtsVoiceDefault, QuickActionsPanel, VoicesTab, Profile*) shows at once. Done when one `useDelayedBusy(busy, { delay: 500, minVisible: 200 })` drives PanelCard and every inline loader; test with fake timers: nothing at 400 ms, visible at 500 ms, still visible 150 ms after data - open.
- **S-UI-SKELETON-SHAPE** (L5) - `PanelCard.vue:207-209` draws 3 generic h-11 bars for every panel (about 197 of 219 panel files), and the body is empty for the first 150 ms, so the box jumps twice; charts get row bars; 5 loaders are bare text. Done when PanelCard takes a skeleton shape (rows with count and row height, chart, form, stats) and reserves the loaded height; ListPanel/ChartPanel pass theirs; a screenshot pair shows no height change on load - open.
- **S-UI-KEEP-PREVIOUS** (L8) - a new search, sort or filter key drops the list back to the skeleton: `useCommunityList` (`api/people.ts:177-200`) and `useTtsVoices` (`api/tts.ts:140-155`) have no `placeholderData: keepPreviousData` (only 7 api files have it); nothing fades stale rows (isFetching is unused for that). Done when reactive-key lists keep the old rows, usePanelState exposes `refreshing`, and PanelCard dims the body with `aria-busy` while it is true - open.
- **S-UI-DELETE-WAITS** (L7) - 5 deletes run optimistic (`commands.ts:251`, `timers.ts:147`, `people.ts:384`, `music.ts:406`, `music.ts:454`) plus 2 point refunds (`liveOps.ts:374` cancel prediction, `rewards.ts:297` reject redemption), 7 of 52 optimistic hooks. Decision (Arc): deletes and refunds wait for the server; toggles and edits stay optimistic (V7 keeps the rest). Done when `useOptimisticSave` has `optimistic: false` for these 7, the row shows a busy state and leaves only on success, and a failed delete leaves the row in place with an error - open.
- **S-UI-LONG-WAIT-PROGRESS** (L4) - `Progress.vue` is used only as a data bar (3 files). Journal export (`JournalFilePanel.vue:120-128`) shows a spinner and an elapsed clock with no step or count; import only disables the button. Done when long jobs (journal import/export, admin event replay, setup reconcile) show named steps and "n of m" where the API can report it, in one shared LongWait block - open.
- **S-UI-EMPTY-NO-MATCH** (E3) - no no-results state offers Clear search (`EmptyState.vue` has no clear; `ResourceList.vue:123-127`, `ListPanel.vue:108-118` add no action), and 16 of 19 noMatch texts do not show the query (only overlays, scripts, people do). Done when EmptyState kind noMatch takes `query` and emits `clear`, renders 'No results for "{query}"' plus a Clear search button (Clear filters for kind filtered), and ResourceList/ListPanel wire it to the search model - open.
- **S-UI-EMPTY-HEADLINE** (E2) - 0 product screens set an EmptyState title (the only one is the catalog demo, `CatalogFeedback.vue:33`); panels fall back to "Nothing here yet." and the button reads the generic "Make the first one" (`common.makeFirst`). Done when ListPanel/ResourceList show `${words}.emptyTitle` (3-4 words), one sentence on what goes here and how it gets here, and a noun-specific primary button ("Add a timer") - open.
- **S-UI-EMPTY-DONE** (E4) - EmptyKind has no done kind (`EmptyState.vue:22`, `useFilteredResourceList.ts:27`); an emptied queue reads like first use (admin review "Nothing to review.", reports use kind none with the inbox icon). Done when kind `done` exists (check icon, warm line such as "All caught up") and open-queue views (reports, admin review, action-required) use it - open.
- **S-UI-EMPTY-KIND-SEARCH** (E1) - PanelCard defaults emptyKind to none (`PanelCard.vue:64`); the few PanelCard panels with their own search or tab that do not pass a kind show first-use text for no results. Done when every PanelCard with a SearchField or filter derives its kind from one helper, and a spec fails on a searchable PanelCard without a kind - open.
- **S-UI-ERROR-ID** (R3) - `ApiError` keeps traceId and code (`api/errors.ts:885-958`) but no screen shows them: 0 of about 300 error surfaces. Done when PanelCard, InlineNotice and the error toast show "Error ID: <traceId>" with a copy button for 5xx/unknown errors, fed from usePanelState so views need no change - open.
- **S-UI-ERROR-CAUSE** (R1) - about 141 PanelCard files pass a static error text ("could not load") and only 3 views use `error.messageKey`; the status-aware `errors.*` keys (`i18n/locales/en.json:55-63`) never reach panels, and `errors.failed` still says "Something went wrong. Try again." Done when PanelCard adds a second line from the status (5xx "our side, not you", 429 wait, 403 permission, network "could not reach the bot") and errors.failed is reworded - open.
- **S-UI-ERROR-RETRY** (R2) - compact error InlineNotice has no retry (ActAsDialog, PlatformTtsVoiceDefault, SupportPersonPicker, ChatIdentityPanel, ModToolsPanel, ProtectionStatusSection, CodeScriptPicker); `SlotsPanel.vue:56` hardcodes `isError: ref(false)`, so a failed guest list never shows; about 52 of 54 `toast.error` sites have no Try again although `useActionToast.ts` toastWithRetry exists. Done when InlineNotice error takes `@retry`, SlotsPanel takes the real query error, and failing actions use toastWithRetry - open.
- **S-UI-PARTIAL-FAILURE** (R5) - only mass ban says "N of M could not be banned" (`en.json:1349`); connection lists (OBS, integrations, supporter sources, catalog connections) show row badges but no "1 of 5 need a fix" line, and no sidebar entry carries a warning marker (NavRail, SidebarEntries, BottomBar). Done when connection lists show a count line with a per-row Reconnect, and useNavigation gives entries an attention dot from the action-required query - open.
- **S-UI-ERROR-STAYS** (R5) - 54 `toast.error` sites vanish; only useOptimisticSave failures reach the error inbox. Done when one `errorToast(error, what)` helper toasts and reports to the saveErrors store, and the 54 sites use it - open.
- **S-UI-BUTTON-LOADING** (F1) - `Button.vue` has no loading prop: FormDialog (`FormDialog.vue:185-193`) and ConfirmDialog (`:104-108`) add the spinner beside the label, so the button grows; EditorFooter Save (`EditorFooter.vue:116-125`, 15 editors), PollDialog and about 115 other pending-disabled buttons show no spinner at all. Repeat clicks are already blocked. Done when Button `loading` overlays the spinner on an invisible label (width kept, aria-busy, clicks ignored) and every pending button uses it; a lint/spec flags a Button bound to isPending without loading - open.
- **S-UI-FORM-ERROR-INLINE-TOP** (F2) - bespoke dialogs (PollDialog, PredictionDialog, TimersDialog) show no error inside the dialog (only the global inbox); 9 FormDialog owners pass no `:error`; FormDialog puts the notice under the body (`FormDialog.vue:163-170`) and ResourceEditor/TimerEditor after the last field. Done when the three move onto FormDialog, every owner passes `:error`, and the notice sits at the top of the body and scrolls into view on change - open.
- **S-UI-VALIDATE-ON-BLUR** (F3) - validity is a computed on the model in about 22 files (TimerEditor, BasicsView, EngagementView, RulesRequestsTab, TriggerFields, FeatureFlagFields, PipelineInputsEditor and others), so red shows while typing, and TriggerFields shows it before any typing; 0 validate on blur. Done when one `useTouched()` (touched after first blur or submit) gates aria-invalid and the message in Field; length counters stay live - open.
- **S-UI-ERROR-CLEARS** (F4) - submit-time and server errors on FormDialog clear only when the owner resets them; not every owner does (per-file check needed). Done when FormDialog clears its shown error on the next edit of its body, and field errors clear on update in useTouched - open.
- **S-UI-ERROR-ICON** (F5) - `FieldError.vue:37-41` and `InlineNotice.vue:68-75` mark errors by red text or border only; 117 error-tone files, 32 FieldError/aria-invalid files and 55 bare `text-destructive` lines inherit it. Done when FieldError and InlineNotice error/warning render a leading icon (compact too), the bare lines move onto them, and a spec asserts the svg - open.
- **S-UI-PLURALS** (O5) - about 76-80 English count keys have no plural pipe ('{count} messages' `chat/i18n/en.json:185`, '{count} tenants' admin, '{count} overlays' obs, analytics highlights), so one shows "1 messages". Done when each has the zero/one/many pipe in en and nl, and a spec fails on '{count} <word>s' without a pipe - open.
- **S-UI-COMPACT-NUMBERS** (O2) - no compact formatter (`lib/number.ts`, no numberFormats in `i18n/index.ts:47-51`); StatTile (`StatTile.vue:29-34`), BalanceList, analytics tiles, RedemptionLine and ProfileOverview print full numbers. Done when `formatCount` (exact under 1000, compact above, exact value in the title) is used in those tight spots - open.
- **S-UI-TABLE-LONG-TEXT** (O3) - `TableCell.vue:26` is whitespace-nowrap and 96 of 108 cells add no wrap or clamp; user-typed names, URLs and ids (api-devices tokens `TokensTable.vue:83`, webhooks, admin tables) can run out of the table. Done when TableCell has a text variant (wrap-anywhere, line-clamp-2, title) used on name/title/url/id columns - open.
- **S-UI-UNKNOWN-NOT-ZERO** (O1) - unknown values read as zero: the growth takeaway "You gained 0 follows" (`AnalyticsOverview.vue:111`) while the tile beside it says none; recap durations use `?? 0` (`AnalyticsRecaps.vue:133`, `RecapDetails.vue:86`, `AnalyticsStreams.vue:73`, `analyticsFacts.ts:31`). Done when unknown shows the "none" word or the sentence hides - open.

## IDEA 2026-12-14 — catch the slow single troll (after the editor lane)

Case: a first-time chatter posted five hostile messages over five minutes (no slurs, no links) and got one 1-minute timeout at the end. Stoney: "using a model costs money", "it does not cost nothing if i have 1000 users using it or needing it all at once", "are there no alternatives".
Decision (Arc): no model and no paid API by default. Google Perspective API ends after 2026; Cloud Natural Language sentiment bills per message.
1. No word scoring, AutoMod counts included. Stoney: "twitch automod only has a conditional on vips and mods. this is not a viable option because it does not distinguish between a well placed insult that is not hate but humor". What tells humor from hate is the relationship: known members (spec/moderation.md section 5) are never scored, whatever they say.
2. For strangers only, count acts, not words: first-time chatter, messages aimed at the streamer, no talk with the rest of chat, a mod-deleted message, a viewer report (`Moderation/ViewerReportService.cs`), a mod timeout.
3. Two signals in a few minutes: restrict the stranger and warn the mods. A mod decides on a ban; the bot never bans on rudeness alone.
4. The escalation ladder does NOT count a timeout a mod gives by hand: only `SpamEnforcementExecutor.cs:131`, `AutoModerationHandler.cs:568` and `ChatFilterExecutionHandler.cs:448` feed it; the `channel.ban` handlers (projection, alerts, purge, shared-chat) never do. Feed manual timeouts in as an offense.
5. A language model that reads humor is only an opt-in later, with the streamer's own key.
6. Watch period. Stoney: "we should probably always monitor everyone new to the bot for at least 20 ish interactions and judge them based on that, and once they pass that bar they fall into normal regular viewers." Every viewer is on watch per channel until 20 clean interactions (chat message, redemption, song request, command) spread over at least 2 streams. A mod deletion, timeout or report resets the count. This replaces the 5-message bar of the Known tier (spec/moderation.md L4 table). Subs, VIPs and mods skip the watch. Only viewers on watch get the pattern check of point 2.
Same pattern as kittE's follower spam incident in the moderation mockup.

## OWNER REQUEST 2026-12-13 — slash commands in the dashboard chat

Owner words (2026-12-13, verbatim): "Please note a shorcomming: slash commands don't work in our chat."

### S-CHAT-SLASH-COMMANDS: the chat box runs Twitch-style slash commands

Now: the composer suggests only emotes, emoji and chatters (`dashboard/src/views/dashboard/chat/composerSuggest.ts:17`) and sends the text unchanged through `chat:send`, so "/ban name" goes out as a plain chat line; Helix Send Chat Message does not run slash commands. Must change: a typed `/` opens a command list with argument hints; each command maps to its official Helix endpoint (ban, unban, timeout, untimeout, delete, clear, slow, followers, subscribers, emoteonly, uniquechat, shield, raid, unraid, shoutout, announce, color, commercial, marker, vip, unvip, mod, unmod, warn, whisper, pin), on the caller's own token and scopes, the same way moderator mode works; the result shows in the feed as a system line; an unknown or unauthorized command shows why and is never sent as chat. Every platform: commands without a counterpart on Kick or YouTube say so instead of failing silently. Done-when: tests prove each command calls its endpoint with the parsed arguments, a missing scope shows the reason, and no `/` line is sent as plain chat.

## OWNER WORDS 2026-12-12 (evening) — whisper privacy, rename, mass bans, raid defence, subathon, Discord

Owner words: `owner-words.md` (2026-12-12 entries).

### S-RENAME-EVERYWHERE: everything a streamer names can be renamed
Open. One shared rename control in every list and detail page (scripts, pipelines, commands, overlays, widgets, timers, triggers, rewards, responses). Keeps the id, updates every display, refuses unique-name clashes. Done-when: inventory with file:line; a test per kind.

### S-MASSBAN-RESEARCH: mass-ban research
Research done (`spec/moderation.md`, massban-research); Stoney's 5 questions settled 2026-12-12 (Q1 yes to O2: across channels only restrict; Q2 owner-token leg P3 removed; Q3 reason never travels; Q4 admin network block P5 same rule; Q5 DPIA plus privacy-policy line ship with O2). Next: S-MASSBAN-O2-BUILD. Network nuke (P6) follows Q1.

### S-MASSBAN-O2-BUILD: cross-channel spread is restrict only, opt-in only
Open. Every cross-channel path (spread, `NetworkNukeService.cs:50`, P5) bans only in the mod's own channel; elsewhere a Twitch restrict, only where the streamer opted in; owner-token leg deleted; reason stays in source channel; one batch row with revert; DPIA `massban-dpia-2026-12-12.md` and privacy line ship together. Done-when: tests prove no ban call outside source, no restrict without opt-in, reason stays, revert lifts the batch.

- **S-MASSBAN-TERM-SWEEP** The blocked-term sweep across moderated channels (`ModerationController.cs:993`, `:1016`) still uses `OperatorNetworkBanService`. Fold into S-MASSBAN-O2-BUILD: own channel only, opt-in elsewhere.

### S-SUBATHON-GLOBAL: subathon as a built-in feature (tier 2 and up)
Open. Sidebar page, no scripts; the gate is feature flag `subathon`, `MinTierKey = "pro"` (`FeatureFlag.cs:34`, `BillingTierSeeder.cs:110-163`); self-host never gated; lower plans see an upgrade note. Build: time per event with cap and happy hour; start/pause/resume/add/end (mods may); server-side timer with a log row per change; gallery widget reads server state; `!subathon` commands; script events `subathon.*`; migrate Qtkitte's scripts. Done-when: tests for event time, cap, pause, `base` refused with reason, widget value after reload.

---

## OWNER REQUEST 2026-12-12 — events and widgets carry the full object

Owner words: `owner-words.md` (2026-12-12). The queue payload already carries the whole track (8bc2d33fe).

### S-PAYLOAD-FULL-OBJECTS: no event or widget payload trims an object the bot already holds
Open. Inventory every widget, overlay and script event payload that copies a few fields of a full entity; widen each (keep old fields) or record the reason. Done-when: inventory with file:line plus a guard test against new trimmed copies.

## FINDING 2026-12-12 — server actions the Vue dashboard never calls

Overlay key rotate rebuilt in eee87ea63; no check saw it because `crudCoverage.spec.ts` counts only create, edit and delete. Measured 2026-12-12: 277 of 993 operations have no caller in `dashboard/src`.

### S-ACTION-PARITY: triage every uncalled operation, build the streamer-facing ones
Open. Per operation: build the dashboard action or record the other client (overlay, Stream Deck, bot, viewer page) in `crudExceptions.ts` style. Done-when: uncalled operations without a reason are 0; one rebuilt action per area proven.

## OWNER REQUEST 2026-12-12 — generic bricks for theCodeDrift's and aaoa_'s setups

Input: `/home/dev/research/thecodedrift-2026-12-12/setup-inventory.md` (outside the repo). Every slice is a generic primitive. Also planned elsewhere: S-WIDGET-PLACE-COMPONENT, S-WIDGET-MAX-HEIGHT, S-SUBATHON-GLOBAL, S-VIEWER-SPEND.

- **S-BRICK-SAVED-VAR** - channel variable that survives the run, optional expiry (`set_variable` is per run, `SetVariableAction.cs`); both migration sets - open.
- **S-BRICK-THRESHOLD-TRIGGER** - trigger when a counter or viewer value crosses N (once per crossing); test 0 to 3 to 5 runs once - open.
- **S-BRICK-USER-LOOKUP** - `lookup_user` action plus `{{user.avatar}}`; platform fake, found and missing - open.
- **S-BRICK-SAVED-LIST** - list add (optionally unique), remove, contains, count; `pick_from_list` only reads today - open.
- **S-BRICK-VOICE-PIPELINE** - `VoiceTriggerFiredEvent` becomes a pipeline trigger (today widgets only, `VoiceTriggerWidgetEventHandler.cs`) - open.
- **S-BRICK-ASK-AI** - `ask_ai` action, own key, per-channel rate limit, key never logged - open.
- **S-BRICK-SCENE-GATE-TEMPLATE** - shipped template "only on scenes tagged X, else refund" - open, after S-BRICK-SAVED-VAR.
- **S-BRICK-WIDGETS** - gallery widgets (TTS stage, FIRST! podium, raid welcome, achievement pop-up, progress bar), settings only - open, after lookup and threshold.
- **S-BRICK-STREAM-STATS-VARS** - `StreamStatsDto` values as template values (`{stream.raiders}`, `{stream.raiders.count}`; `RaidsInMetric.cs`); editor autocomplete lists them - open.
- **S-IMPORT-FIREBOT** - import a Firebot backup (rewards, timers, ranks, variables; inspect first; list unmapped) - open, after the bricks.

## OWNER REQUEST 2026-12-10 — viewer feedback from the 2026-12-10 stream (19:21–19:56)

Stoney: "read the last 30 minutes of my chat and filter for feedback and file it as feature/impovement requests". Source: live `ChatMessages` table.

1. Improvement - onboarding overwhelms new streamers (JeroenLabs: "So far the bot is overwhelming me a bit"; theCodeDrift: "I'd ask them what they want to do and start with a left nav that's only a subset of everything nomnomz can do + a "add more" that takes them to the settings where they can turn on more features"). Shape: onboarding asks the goal, small sidebar, "add more" entry. 🔒 Stoney's call on the shape before any build.
2. No answer on the site for "what's the best way to support development" (kenyancoder). Needs one plain support path on the public site (Stoney names it).

## OWNER REQUEST 2026-12-10 — marketplace API integrations and a local agent (parked: after YouTube parity)

Owner words: `owner-words.md` (2026-12-10). Decision: two local paths with one contract (OBS browser-source bridge `ObsBridgeHostController`/`OBSRelayHub`; a Native AOT tray agent, paired by code, leader when present); OBS presence gate on both (`OBS_NOT_RUNNING`; bridge only sets a local status today, `ObsBridgeHostController.cs:173`); new bundle item type `integration` with `reach` loopback, cors-web or lan. 🔒 Stoney: agent code-signing certificate (about EUR 200-400 a year) and v1 scope (OBS + LAN HTTP proxy + pairing + `integration`, Hue as reference). Slices are cut when the work starts.

## OWNER REQUEST 2026-12-06 — sortable lists, a panelized editor, an editor that works on a phone

Owner words: `owner-words.md` (2026-12-06). The wrap bug is fixed at its cause (`e2e/summary-row-fit.spec.ts`).

- **S-LIST-SORT** - every list sortable; `useListSort` and `ListSort` exist; open: 85 of 99 list views have no sort (`node scripts/list-sort-check.mjs`, 2026-12-13); done when the guard reports 0 and each sort key is tested on the real list code.

## OWNER REQUEST 2026-12-05 — a full pass on call-to-action buttons

Owner words: `owner-words.md` (2026-12-05). The Shield toggle got a `danger` variant in ed50d2e06.

- **S-CTA-PASS** - every page's main action is clear: count pages and buttons by script (N of M); Sleak rules (one primary per group, siblings outline/ghost, destructive in the danger look, label verb + object); done when the script reports one primary per group and each changed page is screenshot-judged; starts after the open editor work (Vim mode, syntax themes, Keep my version, the deploy) lands.

## OWNER REQUEST 2026-11-19 — making the bot a moderator is the opt-in for spam removal (later)

Owner words: `owner-words.md` (2026-11-19).

- 🔒 **S-MOD-BOT-AS-MOD-OPTIN** - a streamer who has not onboarded makes the bot account a moderator = opt-in for the bot to remove spam in its own name; needs the owner's go (2026-11-18 rule: no bot subscription or speech in a not-onboarded channel without his explicit yes); design first: how the bot learns it was modded, delete and ban spam only (never speak), unmod turns it off; done when proven on a test channel.

## OWNER REQUEST 2026-11-10 — the default overlay widgets become one NomNomzBot look

Owner words: `owner-words.md` (2026-11-10). Gap tables: `benchmarks.md#overlay-widgets`, `#drop-game`. Proposal, not settled: Arc's reading, the owner must confirm; the request is wider than widgets.

- **S-OVL-BRAND-PAGE** - one design page states the overlay brand from aaoa's Figma; PRODUCT-ALIGNMENT.md links it - open.
- **S-OVL-MIGRATE** - 25 drawing widgets use the theme; left: placement setting keeping the center clear, event texts not Twitch-only, chat box dark/light merged into the theme choice - open.
- **S-OVL-ALERT-SHAPES** - alert as card, compact pill, no-container; each proven with a test event - open.
- **S-OVL-SOUND** - default brand alert sound with volume and off setting, proven with real audio - open.
- **S-OVL-MOTION** - enter/exit motion from shared tokens on every default widget, reduced motion respected - open.
- **S-OVL-BACKDROP-TEST** - script renders every default widget on bright, dark and busy backdrops; fails on low contrast, scrollbar, clipped text - open.
- **S-OVL-I18N** - no user-facing string in a default widget source; texts follow the channel language - open.
- **S-OVL-VOICE** - default alert and label texts in the one bot voice, editable - open.
- **S-OVL-SCENES** - Starting, Be Right Back, Ending full-screen widgets with editable line and optional countdown - open.
- **S-OVL-CAM-FRAME** - camera frame widget with size, corner, label settings - open.
- **S-OVL-GALLERY** - all default widgets previewed live in one gallery over a chosen backdrop, test-event button per widget - open.

## OWNER REQUEST 2026-11-04 — moderator mode works on every page, on the moderator's own token

Owner, verbatim: "i am going to sound like a broken record... but i still can not use my own bot for moderating the channels i mod for", "remember that i said that the bot should act on the moderator's permissions when a broadcaster has not signed up?", "its not just chat!"

- **S-MOD-EVERY-PAGE** - every page of a moderated, not-signed-up channel works on the moderator's token; coverage table of page, endpoint, token, whether Twitch accepts a moderator token (`moderator:*`); broadcaster-only features (polls, predictions, rewards, subscribers) say so in plain words; proven live on geennoob as Stoney_Eagle. Built: Moderator role on every moderated channel (2dfefbb0c), unban requests as the acting moderator (a3a7a62cf). Left: about 15 files still use `Channel.OwnerUserId` as the operator; broadcaster-only Home cards (ad schedule, polls, predictions) render empty boxes instead of a plain "needs the broadcaster" line.
- **S-MOD-EVENTSUB-FLOOR** - Stoney 2026-11-06, verbatim: "a moderator needs to be able to access anything they could do if a channel was onboarded that is possible to do with their user access on the streaming platforms. this is the floor, once a channel onboards it is elevated to a full onboarding with the broadcasters access"; "subscribing to all twitch events that are available to a moderator". Cause: `BotLifecycleService` sweeps only `IsOnboarded` channels and `EventSubConditionBuilder` fills `moderator_user_id` with the broadcaster. Done when: a table says per each of the 20 `ModeratorPlaneEvents` whether Twitch allows the moderator path and with which scope; a not-onboarded served channel gets every allowed topic on the conduit with the acting moderator; topics move or park when the grant ends; onboarding replaces them without a gap; proven live on cheesethekenku.

## OWNER REQUEST 2026-11-04 (evening) — usage metrics for a real-user evaluation

Owner, verbatim: "i like you to pay attention to the metrics of usage so we can make a usage evaluation for real users." Infra sampling runs as a stopgap (cron, `/opt/nomnomzbot/usage-metrics.jsonl`).

- **S-USAGE-TELEMETRY** - app-level usage metrics (active channels, requests/sec by endpoint group, EventSub connections, chat msgs/sec, pipeline runs/sec, per-channel attribution) on a scrape-able or Admin surface, persisted long enough for a usage-vs-tier evaluation; no Prometheus/OpenTelemetry in `server/src` today - open.

## OWNER REQUEST 2026-10-20 (afternoon) — the UI validation round, 21 items

Stoney's checklist after validating the night run; per-line quotes in `owner-words.md`.

- **S-MOBILE-PASS** - Stoney 2026-10-21: "Mobile view needs a lot of work on many pages"; "Mobile needs more scrolling pages that are longer with proper sticky headers and footers, some content is cut off or super small, what works on desktop does not work for mobile". Phone = one long page scroll, sticky header and action footer, readable sizes. Seen: Stream > Schedule rows crush the title, long Spotify links overflow chat, inbox popover covers the page and shows a raw route, channel switcher misses "Zynkah". Done when every page, dialog and popover passes a 390 px check, from a screenshot ledger of every route - open.
- **S-DISCORD-NETWORK** - Stoney 2026-10-23: "i want to be able to post in every channel that is setup, so if other streamers have setup their discord server then we allow eachother to post live noti's in eachothers discord servers." Stoney 2026-12-12: "discord rules take precedent over ours, a channel owner can post freely because it's theirs, if they are mod on servers". Decision (Arc 2026-12-12): Discord permissions decide first; an owner or mod (Manage Server/Channels/Messages) posts freely; other servers need the admin's opt-in; one opt-in row per guild and per streamer; 1 post per streamer per guild per 10 minutes; per-server off switch = guild row; dispatch log = existing log plus source-guild column. Spec `spec/discord.md` - open.
- **S-DISCORD-EVENTS** - found 2026-10-23 ("Unknown trigger type 'stream.online'"). Built 2026-10-25: go_live, follow, subscription, gift_subscription, cheer, raid, stream_end, resubscription, poll_end, prediction_resolved. Left (`DiscordConfigDefaults.UnfiredTriggers`): `new_clip` (no push source; poller over `ITwitchClipsApi.GetClipsByBroadcasterAsync` raising `ClipCreatedEvent`, Twitch only), `schedule` (`ScheduleChangedEvent` from LiveOpsController plus a hash poll), `milestone` (types followers, subscribers, watch_streak as a typed field; `ChannelMilestoneReachedEvent`; the rule editor sends null so a milestone rule cannot be saved today). Page must list triggers from the server - open.
- **S-NOTIFY-COMMAND** - Stoney 2026-10-23: "users can opt in to getting a dm from the discord bot via the user facing dashboard or via a !notify command with multiple sub arguments to configure it". Replaces S-PINGDISCORD; one store, `!notify on|off|list|add|remove` and the dashboard - open.
- **S-CRUD-COMPLETE** - Stoney 2026-10-23: "editing, removing, adding something should be possible on anything. there are many pages that miss abilites to change names, be deleted or be added and all nessesary edit options MUST be available". Built 2026-10-25: `node dashboard/scripts/crud-audit.mjs [--gaps]` and `crudCoverage.spec.ts` (`crudExceptions.ts`, `crudBaseline.ts` only shrinks). Gap list: `dashboard/src/__tests__/crudBaseline.ts` (2026-12-13: 43 endpoints in 47 entity rows, down from 85); this plan keeps no copy - open.
- **S-PROD-ENV** - Stoney 2026-10-23: "we need to have a dev environment and a prod environment". Decisions (his, 2026-10-23): prod runs on the same box as a separate stack; master deploys to dev only, a release needs his approval; kitte and aaoa are testers and stay on dev; prod starts empty and nobody moves until he says. Domains: dev = `dev.nomnomz.bot`, prod = `api.nomnomz.bot`. Open: stack-name compose (names, volumes, ports), own `API_BASE_URL` per stack, CI deploy to dev only plus approved release to prod with blue/green, tunnel pointed at the box (Vite gets `vue.nomnomz.bot`), own provider apps per stack, fresh-channel proof, per-environment health page and prod-down alert. Only Stoney: tunnel change, prod Twitch/Discord apps, the day anyone switches.
- **S-SHOUTOUT-AS-BOT** - Stoney 2026-10-23: "we only do shoutouts from the bot account right?" `TwitchChatApi.SendShoutoutAsync`/`SendAnnouncementAsync` send as the broadcaster. Done when shoutouts and announcements go out as the bot account (scopes `moderator:manage:shoutouts`, `moderator:manage:announcements`), with a streamer fallback and a card note; test shows the sender id - open.
- **S-SCRIPT-TTS-WAIT** - Stoney 2026-10-29: "anda_six just had commands fail for execution imits so i like you to see if this is a code bug or if that hte limits are set too low for the regular tier, i want a fair assesment keeping in mind the cost of hosting". 9 of 14 runs hit the 8 s wall clock (`ScriptContracts.cs:48`) waiting in `nnz.api.tts.speak` (default voice 7-15 s from the box); the meter bills that wait. Done when a TTS host call cannot spend the script budget, the wait is not billed, the default voice is near 1 s, and a test proves it - open.
- **S-TTS-CACHE-EVICT** - `TtsService.cs:109-112` evicts `_cache.Keys.First()` (no age order); needs LRU and a test past 200 clips - open.
- **S-MUSIC-OWNER-CONTROL-TRUTH** - Stoney 2026-10-30: "i just used the volume command in chat and it told me it changed it but it did not". Director ignored `OwnerVolume` in Starting (`PlaybackDirector.Starting.cs:187`) and `MusicService.SendOwnerControlAsync` (`:1415`) still reported success. Done when volume, mute, duck apply in Starting and every ignored owner control returns a failure; tests per control - open.
- **S-OPENAPI-NULLABLE-REF-OPTIONAL** - server writes `WhenWritingNull`, but `OmitNullableRequiredSchemaTransformer` keeps nullable object refs required; make them optional in `server/openapi/v1.json`, type-check after `gen:api`, schema test - open.
- **S-VIEWER-TEMPLATE-REFUSAL-NOTICE** - viewer text refused too_deep/too_long/no_permission is used raw (`ViewerInputTemplateService.cs:86-91`); `ViewerTemplateRefusedEvent` has no handler; show the refusal to the streamer - open.
- **S-TTS-EFFECT-HELPERS** - Stoney 2026-10-30: "i do like to have proper SSML control with them like yell"; "there was 0 leetspeak pronounciation in there"; on `{text.repeat:3|b-}bye`: "this does not work with microsoft's voices, they don't stutter unless you phonetically control them they say teeheigts and so on". Done when `tts.*` helpers (yell, whisper, slow, fast, pitch, pause) become clamped segments, chat shows text without marks, viewers cannot forge marks, helper output is never leet-decoded (`SpokenNameFormatter.ApplyToText`) while typed names still clean, spoken stutter uses sayable sounds, each proven with a real Edge synthesis call - open.
- **S-TRIGGERS-TIMELINE-LAYOUT** - "triggers and timeline needs proper layout in its pannel." - open.
- **S-SELECTION-CONSISTENT** - "all but overlays start out with no selection so make this consistent please, it also overflows on the page." - open.
- **S-PLAYER-BUTTON-ORDER** - "the order of the buttons make no sense, it is unclear why the toggle is before the name and probably should just be at the end." - open.
- **S-PLAYER-BUTTONS-STREAMDECK** - "the button editor is not at all what i asked for, i just want to be able to pick from any of the streamdeck plugin buttons (as a integrated copy of all buttons) and be allowed to drag all the buttons around, so add a pannel header button with the add button button that opens up a picker with edit options too, same as the streamdeck plugin." - open.
- **S-TTS-HISTORY-EMPTY** - "the tts history is empty." - open.
- **S-PROFANITY-OFF-STILL-BLOCKS** - "censor profanity is disabled but JD's !telsell message did not work untill he removed Dick from his message." - open.
- **S-PRONUNCIATION-PREVIEW** - "my name pronounciation is not lined up, and it needs a preview button so the broadcaster can make it right without using twitch to find out." - open.
- **S-SYSTEM-COMMANDS-APART** - "!permit and the inverse should be a system command that is always on, we need to better handle system stuff and not have user stuff mixed in, so please check what is a manual duplicate of system stuff and move it out to system please." Done when !permit and inverse are always-on system commands, the Commands list shows only channel commands, duplicates counted (N of M) and moved - open.

---

## OWNER REQUEST 2026-10-20 — live event subscriptions, and a page-by-page cleanup tour

Owner words: `owner-words.md` (2026-10-19, 2026-10-20). One dashboard page at a time; server slices run beside them.

- **S-SUB-DASHBOARD-HUB** - Vue hub client (`dashboardHub.ts`, `payloads.ts`, `dashboardHub.spec.ts`) invokes `Subscribe(channelId, classes)` - open.
- **S-SUB-DASHBOARD** - an open page joins only the event classes it shows (`useLiveClasses`); after S-SUB-DASHBOARD-HUB - open.
- **S-GAMES-SOON** - Games becomes a coming-soon page; seeded games and chat words stop (off, not deleted) - open.
- **S-PAGE-OVERLAYS** - audio levels out of the list column; settings rows show label and help only; reward picked not typed; JSON group - open.
- **S-PAGE-SCRIPTS** - script detail shows trigger, settings, test with own events; no raw powers or full code; empty session column fix - open.
- **S-PAGE-OBS** - settings not hidden at the bottom; live controls fit a live streamer - open.
- **S-PAGE-MUSIC-SETTINGS** - settings regrouped into sections - open.
- **S-PAGE-PRONUNCIATION** - one header row, add row aligned, Match labels in the page language - open.
- **S-TTS-SAMPLES-PREGEN** - voice samples pre-generated and served from storage - open.
- **S-PAGE-MEDIA-SHARE** - every queue item has play now, skip, remove, ban the sharer; page built around the queue - open.
- **S-PAGE-READABILITY** - each option uses the control its values call for - open.
- **S-PAGE-SUPPORTER-SOURCES** - page reorganized - open.
- **S-PAGE-PERMISSIONS** - page reorganized, not one long scroll - open.
- **S-JOURNAL-EXPORT-STREAM** - journal export streams (`EventStoreController.Export`), native browser download - open.
- **S-MENU-WIDTH-CHEVRON** - menus wide enough that no label wraps; panel-opening items end with a chevron (once, in the shared dropdown) - open.
- **S-PAGE-ADMIN-PLATFORM-DEFAULTS** - a failed list shows the error, never "No ... are listed" - open.
- **S-PAGE-ADMIN-SYSTEM** - health checks named in plain words, time only when slow, deployed commit and build date - open.
- **S-GDPR-EXPORT-COMPLETE** - `GET /gdpr/export` checked against every table holding the person's data (N of M) - open.
- **S-TIER-LIMITS-REAL** - tier limits fit the real bill and disk (295 GB box; heaviest channel 3.4 MB sound clips, 10.7 MB assets); `tts_max_characters` - open.
- **S-PAGE-BILLING-PLANS** - each plan shows limits as plain labels with units, never raw keys - open.
- **S-SPAM-FULL-LOG** - every evaluated chat message gets a verdict row and the dashboard shows the full log (2026-10-20: 2,476 `SpamDet...` rows measured in Stoney's channel) - open.
- **S-BAN-BY-NAME** - no form asks for a user id; every ban, timeout, block or grant takes a name with a search picker; count the id inputs - open.

## OWNER REQUEST 2026-10-20 — the viewer side: own stats, channel search, any channel as yourself

Owner words: `owner-words.md` (2026-10-20). Spec: frontend-ia.md §3.3, §3.6, §3a, §10.4. Measured 2026-10-20: Vue builds 1 of 14 viewer pages. Decision (shell): chosen per channel from held action keys (`roles/effective/me`), never the role name; any management page held = operator shell `/app/u/X`. Decision (Arc, from Stoney's rules): points balance and earned may rank on a board the broadcaster marks public; spending never shows to viewers; rankings are opt-in; every viewer page carries the bully-data check.

- **S-VIEWER-CHANNEL-HOME** - own tiles, queue, recent messages (paged), usable commands with last use; view spec - open.
- **S-VIEWER-RANKING-READ** (server) - `ranking?boards=a,b&period=&top=` on the leaderboard family, registered board classes, `me` row - open.
- **S-VIEWER-LEADERBOARDS** - tab per board, top table, caller row pinned, "Show me on the leaderboards" - open.
- **S-VIEWER-RANKING-PLAYFUL** (server) - commands-used and game-win boards, opt-in; order and absence tests - open.
- **S-VIEWER-NOW-PLAYING** - now playing with progress, queue with caller's songs marked, request form, live - open.
- **S-VIEWER-POINTS-STORE** - own balance, catalog with Buy (confirm with cost and balance after), own purchases - open.
- **S-VIEWER-GAMES** - after S-GAMES-SOON is lifted: game cards, consent on first play, own history - open.

## OWNER REQUEST 2026-10-19 (night): Spotify keeps its own queue while YouTube takes over at the song boundary; YouTube keeps playing from the streamer's own music

Stoney, verbatim (2026-10-19, full text in `owner-words.md`): "so let me be clear one more time about the logic. spotify plays it's own auto queue and does its own magic, the fair queue system will ALWAYS dispatch ONE song into the manual spoti...". Benchmark: `benchmarks.md#song-request-playback`. A YouTube Mix ("RD") list is refused in an embed. Spec: `spec/music.md` section music-playback-determinism.

- **S-SR-OWNER-HANDOVER** - Spotify one-ahead, YouTube takes over at Spotify's song boundary, Spotify resumes 3 s before YouTube ends; spec rows 31-37 as director tests (red first); the Music Player reports ENDING 3 s early - open.
- **S-SR-FALLBACK-PLAYLIST** - empty queue and no Spotify: the Music Player plays the streamer's fallback music (`PlaybackDirector.Owner.cs` EndOfQueueAsync) - open.
- **S-SR-FALLBACK-POOL** - pool = unique video ids across the chosen YouTube playlists, refreshed on a schedule - open.
- **S-SR-FALLBACK-YT-SOURCE** - a pasted playlist link is a pool source; invalid or private refused with a reason - open.
- **S-SR-FALLBACK-HISTORY** - with no playlist, the pool is the channel's played, non-skipped requests - open.
- **S-SR-FALLBACK-SAVED-LIST** - a bot-kept list with a "save this song" player button - open.
- **S-SR-FALLBACK-RANDOM** - shuffled pass, no repeat of the last N - open.
- **S-SR-FALLBACK-FILTERS** - skip songs over the length cap and songs already queued - open.
- **S-SR-FALLBACK-LOOKAHEAD** - at song start with nothing next, line up exactly one fallback song - open.
- **S-SR-FALLBACK-YIELD** - a new request plays right after the current fallback song; fallback songs look muted in the queue - open.
- **S-SR-FALLBACK-COLLECTIONS** - source playlists as collections with on/off switches - open.
- **S-SR-PLAYLIST-ONLY** - setting refuses requests outside the fallback pool, naming the rule - open.
- **S-SR-PLAYER-SURFACES** - YouTube plays in the OBS Music Player, dashboard player and public request page; only one is the output at a time - open.
- **S-SR-PLAYER-PRESENCE-ALERT** - one dashboard notice and one chat-safe hint when a request waits with no Music Player page open - open.
- **S-SR-ETA-REPLY** - request reply names queue position and estimated wait - open.
- **S-SR-PRIORITY-LANE** - optional priority lane for tippers or subscribers, reply says why - open.
- **S-SR-VOTESKIP** - `!voteskip` counts unique viewers against a configurable threshold - open.
- **S-SR-WRONGSONG-CHECK** - `!wrongsong` removes the viewer's newest unplayed request, also from Spotify's queue - open.
- **S-SR-SESSION-CAP-WHEN-FILLING** - per-viewer cap per stream, optionally only above a queue length - open.
- **S-SR-POINTS-COST** - a request costs loyalty points with a subscriber discount; refused requests refund - open.
- **S-SR-APPROVAL-QUEUE** - option: every request waits for a moderator (dashboard and chat) - open.
- **S-SR-TITLE-FILTER** - blocklist by title word or tag - open.
- **S-SR-VIEWER-BLOCK** - block a viewer from requesting, from the player row - open.
- **S-SR-RATING-FILTER** - minimum view count or rating for YouTube requests - open.
- **S-SR-REQUEST-RANGE** - `!sr <link> 1:20-3:05` plays only that range, capped by the length rule - open.

---

## OWNER REQUEST 2026-10-14: timers wait for an audience; one mod badge per platform; panels open at their final shape

Stoney, verbatim: "you need to wait with the timers a bit longer after the stream started, if there is nobody yet it is a waste of data and cycles. not priority"

- **S-TIMER-AUDIENCE** - a timer starts only once chat has people in it (not priority) - open.
- **S-MOD-PER-PLATFORM** - the profile knows a person's role on each platform - open.
- **S-PANEL-NO-SHIFT** - every lazy panel and menu opens at its final shape - open.

## OWNER REQUEST 2026-10-13 (evening) — row balance, dismissable errors, live updates, chat settings + active users panel

- **S-USER-CHAT-PREFERENCES** - per-user GET/PUT for chat display preferences (feeds S-CHAT-DISPLAY-OPTIONS) - open.

## OWNER REQUEST 2026-10-14 — scripts and widgets subscribe to their events; test values come from a declared schema

Spec pointer: `spec/widgets-overlays.md`; rows in this block stay open until proven (see S-OVERLAY-UNDECLARED below).

## OWNER REQUEST 2026-10-14 — a modded channel that is not onboarded shows the mod view; no control that cannot save

Decision (Arc): the dashboard reads what a person may do from the server, never a hard-coded role: `GET channels/{id}/roles/effective/me` returns `heldActionKeys`.

- **S-ACCESS-NAV** - every route names the action key it needs (`meta.reads`); the sidebar shows only readable pages; a link without access shows one explanation - open.
- **S-ACCESS-PAGES** - 10 pages (Home, Chat, Stream, Commands, Overlays, Scripts, People, Music, TTS, Settings): each write section in a `ReadOnlyScope` keyed to its write key - open.

## OWNER REQUEST 2026-10-14 — every moderated channel is listened to from the moment a moderator onboards

- **S-MOD-LISTEN** - a moderator's sign-in or onboarding enters every channel they moderate in moderator mode, chat and moderation events subscribed with the moderator's token - open.

## OWNER REQUEST 2026-10-12 — the chat page options, the shared components and the pressable look

Layout mockups dropped: the Vue dashboard shipped the layouts.

- **S-CHAT-DISPLAY-OPTIONS** - chat page display-options panel, visible at once, kept per user (timestamps, badges, avatars, platform icons, name colors, font incl. dyslexia-friendly, size, spacing, alternating rows, emote size); input `benchmarks.md#chat-display` - open.
- **S-COMPONENT-INVENTORY** - script-built list of every hand-rolled part per screen against the shared components - open.
- **S-PRESSABLE-AT-REST** - every pressable looks pressable before hover (`spec/frontend-design-system.md` §4.3: ghost/link underline, outline `input` edge, pointer cursor) - open.
- **S-MOD-CROSS-CHANNEL-HISTORY** - what a person did in every channel I moderate, inside the viewer history; design first, settled with the owner - open.

## OPEN — history tables must be projections

- **S-STREAMS-PROJECTION** - `Streams` refolded from online and offline events by stream id; handler keeps writing; test folds imports - open.
- **S-HISTORY-WRITES-VIA-SERVICES** - `scripts/check-history-tables.py` follows a handler's injected services one level and counts their writes - open.

## OWNER REQUEST 2026-10-11 — log in by role, on every platform, with only the scopes that role needs

Owner words: `owner-words.md` (2026-10-11).

- **S-ROLE-LOGIN-TOKEN** - keep the viewer's and moderator's own Twitch token (`AuthService.HandleTwitchViewerCallbackAsync` drops it); viewer sends chat, moderator bans, without creating a channel - open.
- **S-ROLE-SCOPE-UPGRADE** - a feature lacking a scope shows it and asks in place via per-user re-grant (`POST /twitch/diagnostics/regrant`, exactly the missing scopes, returns to the same route); coverage ledger feature to scope (chat send `user:write:chat`, emote picker `user:read:emotes`, ...) - open.

## OWNER REQUEST 2026-10-11 — commands that act on the message you reply to / OWNER REQUEST 2026-10-13 — fair queueing definitions

- **S-REPLY-COMMANDS** - commands act on the replied-to message (`ChatMessageReceivedEvent` reply fields); live `!quote` reply credits the author; custom commands read the reply parent's user and text - open.
- **S-SR-FIRST-BUMP** - with the setting on, a viewer's first request of the stream lands after the other first requests (`FairQueue<T>`, `MusicService`) - open.
- **S-SR-SPOTIFY-MIRROR** - a bump or removal shows in Spotify's queue at once; a removed song never starts - open.
- **S-SR-BUMP-EVERYWHERE** - bump is one action (`MusicActions.cs`) for rewards, pipelines, `!bump` as a reply command, scripts, overlays - open.

## OWNER REQUEST 2026-10-11 — UI restructure from the ground up, one-shot plan

Spec: `spec/frontend-ia.md`. Owner words: `owner-words.md` (2026-10-11).

- **S-GATE-DRY** - dashboard has `lint:duplicates` (jscpd, f51dd88b4); no C# clone check exists - open.
- **S-GATE-YAGNI** - `slice-check.ps1` skips unused symbols mid-slice; add a commit-time check - open.
- **S-IA-NAV** - sidebar groups Home, Live, Build, People, Loyalty, Music & Voice, ... - open.
- **S-IA-PEOPLE** - People screen with 6 tabs (Overview, Queue, Viewers, History, Rules, Roles) - open.
- **S-IA-LIBRARY** - Library tabs Sounds, Files, Random responses, Quotes; Sound Clips and Assets merge in - open.
- **S-IA-TRIGGERS** - Triggers & Timers: Chat triggers, Voice triggers, Timers; Event Responses fold in - open.
- **S-IA-SCRIPTS** - Scripts opens into the editor with the file list beside it - open.
- **S-IA-GALLERY** - "Start from a template" in every create flow; Overlays tabs Gallery and My - open.
- **S-IA-DECK** - the Deck: table in both migration sets, API, Deck page, phone grid - open.
- **S-IA-STREAM** - Live > Stream tabs Info & presets, Interactions, Schedule, per platform; Home Prep embeds - open.
- **S-IA-MEDIA** - TTS 4 tabs; Media Share Queue and Settings; OBS and VTube Studio tabs - open.
- **S-IA-SETUP** - Integrations is the one home for credentials incl. Twitch app credentials - open.
- **S-IA-GAPS** - every server operation with no app call gets a screen (see S-ACTION-PARITY) - open.
- **S-IA-PINS** - default pins per role stored on the account, shown on every device - open.
- **S-IA-PALETTE** - Ctrl+K searches pages, tabs, Deck buttons, commands, viewers, channels - open.
- **S-IA-ROLE-HOMES** - Home per role: streamer Prep and Live, moderator home, viewer home - open.
- **S-IA-USABILITY** - proposal, not settled: Stoney, one moderator and one viewer test the new IA after S-IA-NAV and S-IA-ROLE-HOMES - open.
- **S-IA-COMPACT** - phone bottom bar with More sheet built (`BottomBar.vue:72`); left: icon rail on medium screens - open.
- **S-IA-PLATFORM** - platform chips on every page with platform data; unsupported actions say so - open.
- **S-IA-LIVE-EVERYWHERE** - every page refreshes live on a config or data change; script-proven - open.
- **S-IA-STARTER** - a new channel gets starter commands, event responses and a starter Deck - open.
- **S-SCALE-BACKPLANE** - Redis backplane built (938df6c91, `ApiSignalRExtensions.cs:71`); left: MessagePack hub protocol - open.

## OWNER REQUEST 2026-10-11 — fun spending breakdowns for every viewer, everywhere

- **S-VIEWER-SPEND** - proposal, not settled: a spend section on the viewer profile (fun-money rule: `fun-money-gambling-not-compliance`); see `spec/economy.md` - open.

## OWNER REQUEST 2026-10-10 — mass ban and the moderation tools, worked out properly in the dashboard

Spec: `spec/moderation.md`; owner words: `owner-words.md` (2026-10-10, 2026-10-11, 2026-12-12). Code refs below are from the 2026-12-13 audit; the one-line rows stay open until proven.

- **S-MOD-TOOLS-SPEC** - benchmark 3+ products, settle one spec for the moderator-of-many surface - open.
- **S-MASSBAN-SCREEN** - username, reason, per-channel preview, one primary "Ban everywhere" with blast radius, per-channel result; E2E on a test account - open.
- **S-MASSBAN-OPTIN-TOGGLES** - per-channel switch with mark (on, off, refused, live-waiting, no rights), read back from the server - open.
- **S-MASSBAN-HOLD-RELEASE** - bot joins a live held channel only to hear `!allow massban`, leaves at stream end; screen shows each hold - open.
- **S-MASSBAN-SKIP-BANNED** - no hold or notice where every target is already banned (`MassBanChannelPlanner.cs:254`) - open.
- **S-MASSBAN-HISTORY** - batches with per-account outcome, Twitch's reason, reversal - open.
- **S-USER-HUB** - one tabbed users area (Community + Moderation) with a user card - open.
- **S-MOD-NUKE-SCREEN** - nuke from the dashboard (phrase or regex, action, scrollback, report, rollback); E2E on the dev box - open.
- **S-MASSBAN-ABUSE-GUARDS** - spec first: requester picks the ground and attaches evidence; every accepted ban is a real Twitch ban - open.
- **S-SPAM-CONTEXT-TRUST** - an established viewer quoting a spam phrase is never banned; same phrase from a fresh account in a campaign still bans (rule built) - open (see S-MOD-PASSTHROUGH-TESTS).
- **S-SPAM-AUTOBAN** - high-confidence lines are deleted then laddered (`SpamEnforcementExecutor.cs:118-139`); hate-raid and confirmed cases should ban - open.
- **S-FOLLOWBOT-AUTOBAN** - follow spike ends in reversible blocks (`FollowBotSweepService.cs:36-38`); ban each proven account, reason "follow bot" - open.
- **S-TOKEN-CUSTODY-THREAT** - threat model for stored tokens per hosting model plus federation design - open.
- **S-MOD-BAN-RATE-STEPUP** - mass ban needs only the Mod floor (`ActionDefinitionSeeder.cs:203`), up to 1000 targets (`MassBanConsentService.cs:29`) - open.
- **S-MOD-IMPERSONATION-LIMITS** - act-as must not start mass ban or nuke (`CurrentUserService.cs:50-70`) - open.
- **S-MOD-NUKE-CAPS-AUDIT** - nuke confirm is a client flag (`NetworkNukeService.cs:49-70`); network ban loop has no cap or audit - open.
- **S-MOD-ATTACKED-PROOF** - "attacked" comes from the request body (`MassBanChannelPlanner.cs:73-76`), so the live hold is skippable - open.
- **S-MOD-REVOKE-SESSIONS** - no admin revoke-all (`AuthController.cs:1368-1408`); network block leaves access token and API keys alive - open.
- **S-MOD-NOTICE-ALL-PATHS** - one notice call on attacked, own, other paths (`MassBanConsentService.cs:342-397`) - open.
- **S-MOD-ACTOR-AUDIT** - under act-as the audit row names the impersonated subject, never the operator (`ModerationController.cs:139`) - open.
- **S-MOD-APIKEY-LIMITS** - automation key `ExpiresAt` optional, no strange-use check (`AutomationApiTokenService.cs:120`) - open.
- **S-MOD-OUTBOUND-FILTER** - only speech filters output (`TtsProfanityCensor.cs:28-77`); alerts, event-response chat, `{args}` echoes, reward input unchecked - open.
- **S-MOD-TTS-STANDING** - event-response speech passes "broadcaster" (`EventResponseExecutor.cs:336`); reply pipeline seeds no role or bits - open.
- **S-MOD-FILTER-WORDLIST** - default slur list, custom wildcard words, actions replace/hide/disable, strength - open.
- **S-MOD-ALERT-NAME-HOLD** - follow and raid alerts show names unchecked (`FollowBroadcastHandlers.cs:48-90`) - open.
- **S-MOD-OVERLAY-CHAT-GATE** - overlay chat gets raw `evt.Message` (`DashboardBroadcastHandler.cs:29`); wait for the filter result - open.
- **S-MOD-LOCKDOWN-OUTPUT** - lockdown changes chat settings only (`Lockdown.cs:20-42`); also stop alerts, TTS, overlay chat - open.
- **S-MOD-TEXT-GATE** - unchecked text in `RewardRedeemedHandler.cs:217`, `LiveOpsController.cs:109-124`, `:203-210` - open.
- **S-MOD-DECISION-CARD** - channel inbox card for a ban request (who, reason, origin, last N messages, primary "Ban here too") - open.
- **S-MOD-FILTER-KINDS** - chat filter has 3 kinds; caps, emote, symbol, repeat, length, zalgo missing - open.
- **S-MOD-EVENTSUB-CONSUMERS** - five moderation topics reach only the journal; give them consumers - open.
- **S-MOD-RATE-HEADERS** - mass-ban pacing is constant (25 per 5 s, `MassBanExecutionWorker.cs:24-29`); read Twitch rate headers - open.
- **S-MOD-CAPABILITY-FLAGS** - capability table per platform (`IInboundOriginModerator.cs`); dashboard hides what a platform cannot do - open.
- **S-MOD-CROSS-PLATFORM-BAN** - owner 2026-10-10: attacker never ties platforms together, so only login-proven links (`IExternalLoginService.cs:13-22`) carry a ban across platforms - open.
- **S-MOD-PROJECTION-PROVIDER** - rebuild hard-codes Twitch (`ModerationProjectionService.cs:77,102,253,296`); use the stored provider - open.
- **S-MOD-RISK-WEIGHTS** - six risk multipliers are constants (`AccountRisk.cs:128-133`); move to the settings catalogue - open.
- **S-MOD-OTHER-HARMS** - crisis phrase posts the Twitch Crisis link once and alerts mods; IRL safety page and preset - open.
- **S-MOD-DOX-TERMS** - encrypted private store for the streamer's address and names, normalized scan (Twitch blocked terms have no private flag) - open.
- **S-MOD-PHRASE-ALERT** - optional crisis and minor-opener phrase lists raise a private alert; zero ban, timeout, delete-user or DM calls - open.
- **S-MOD-CLIP-WATCH** - poll Get Clips (no clip event, no clip delete API, `LiveOpsController.cs:389-398`) - open.
- **S-MOD-MOD-LOAD** - mod shifts, shift note on the next mod's home tab, queue-load signals, blur hateful text - open.
- **S-MOD-PASSTHROUGH-TESTS** - chat-path test of the exact quoting message from an established viewer (no test found, git grep 2026-12-13) - open.
- **S-MASSBAN-ENTRUST** - owner: "streamers can "entrust" a mod with this power." Reading: becoming moderator is the entrust; revoke by refusal or removal - open.
- **S-MASSBAN-REQUESTER-RECORD** - count rejected requests and undone batches per requester; nothing revokes automatically - open.
- **S-MOD-ANNOUNCE-RATELIMIT** - rate-limit ban and attack chat notices during a raid - open.
- **S-MOD-BAN-NOTICE-HUMAN** - owner (2026-12-15, screenshot of two spam-bot ban lines): "we need to make this less robotic and more of a notification just like the starting stream message. not now but should". Today `channel.ban` (`EventResponseToneCatalog.cs:462-479`) posts "@{user} has been banned from the channel by {moderator}. Duration: permanent. Reason: High confidence — message removed and routed to the escalation ladder." The reason is internal text from `SpamEnforcement.cs:221`. Done when: a short, warm line in the voice of `stream.online` (`EventResponseToneCatalog.cs:626`), no internal words (confidence, escalation ladder), no "Duration: permanent", a plain reason a viewer understands, and a ban wave of spam bots collapses into one line (ties to S-MOD-ANNOUNCE-RATELIMIT) - open.
- **S-MOD-EVIDENCE-PACK** - one-click evidence for Twitch's report flow - open.
- **S-MOD-WRONG-ACTION-REPORT** - "This was wrong" button on every automatic action: undo plus false-positive log - open.
- **S-MOD-ZERO-MOD-PRESET** - channel with no mods: stricter filters, auto-lockdown, nudge to add a mod - open.
- **S-MOD-TWITCH-ONLY-SETTINGS** - one card listing every Twitch setting the bot cannot set - open.
- **S-SAFETY-DOXX** - queue address- or phone-like messages for a mod; never auto-ban - open.
- **S-SAFETY-FAKE-NAME** - flag new chatters whose name copies the streamer, a mod or "support"; regulars exempt - open.
- **S-TOKEN-BRIDGE-SEAL** - VTS and OBS bridge tokens are plain text in the URL query: store a hash - open.
- **S-TOKEN-USE-AUDIT** - `IamAuditLog` records staff checks not token reads (`PlatformIamService.cs:69`); add a vault read record - open.
- **S-TOKEN-DP-RING-REMOVE** - Data Protection ring (`DependencyInjection.cs:1034`) has no `IDataProtector` caller: remove or mark reserved - open.
- **S-MOD-FILTER-LOOKALIKE** - Regex and Blocklist filters skip `MessageNormalizer` - open.
- **S-MOD-MODERATE-DETAIL** - `ChannelModerateTranslator` maps only some of 33 V2 actions - open.
- **S-SUPPORT-EVENT-SUBJECT** - admin support lists by ActorUserId, never set on capture (`EventStoreSubscriber.cs:47-56`) - open.
- **S-CHAT-HTML-IMAGE-ALLOW** - opt-in chat HTML allows img and marquee from any https source (`ChatHtmlSanitizer.cs:94-95`); add an allow-list - open.
- **S-MOD-BLOCK-READBACK** - read follow state after Block User; live test on a throwaway pair - open.
- **S-POWERUP-STATUS** - power-up redemptions received and listed; Twitch has no fulfil or cancel call, so show the truth - open.
- **S-MOD-CLIP-TITLE-CHECK** - banned-term and spam check on clip titles - open.
- **S-SAFETY-SHARED-RAID-DEFENCE** - one raid-defence setting drives Twitch (followers-only, verified chat) and the linked Discord - open.
- **S-RAID-DEFENCE-SPEC** - `spec/moderation.md` section raid-defence (draft); raider assessment built - open.

## FINDING 2026-10-11 — overlays miss events (branch audit, proven on master)

- **S-OVERLAY-UNDECLARED** - a widget listening with `on('<topic>')` for a topic missing from its `EventSubscriptions` gets nothing (`WidgetAlertRouting.Subscriber...`) - open.
- **S-OVERLAY-RESYNC** - an overlay that joins or reconnects gets no state snapshot (`OverlayHub.JoinWidget`) - open.

## OWNER REQUEST 2026-10-07 — the drop game: generic logic, swappable themes, seeded landing

Decision: the game is SeedlingDrop (`spec/economy-engagement.md`, `spec/drop-game.md`); never ask which game.

- **S-DROP-SETTINGS** - one form edits `DropRules` - open.
- **S-DROP-RESPONSIVE** - overlay on a 1920x1080 stage, rescales live; E2E at 1280x720 and 3840x2160 - open.
- **S-DROP-PACK-EAGLE** - `eagle-nest` pack on the pack format, no server change - open.
- **S-DROP-LUCK** - Lucky Feather holder luck from channel data (`luck.holder_boost`, `luck.max_boost`) - open.
- **S-DROP-MODES** - single, group, queue, raid; `!resetdrop`, `!queuedrop`, `!startdrop`, `!cleardrop` - open.
- **S-DROP-REDEEM** - channel-point, group redemption, bit cheer, ready cooldown start a drop - open.
- **S-DROP-PHYSICS** - seeded sway, wind, collisions as `physics` rules - open.
- **S-DROP-SCORES** - persist landing scores per drop in both migration sets; `!droptop`, `!drophigh`/`!dropbest`, `!droplow` - open.
- **S-DROP-BOARD** - public scoreboard page and API per streamer and global (12 h, 24 h, weekly, monthly, all time) - open.
- **S-DROP-READY** - "ready" frame after `restart_cooldown_s` - open.
- **S-DROP-PERSIST** - landed items stay for `landed_ttl_s`; a new hit knocks them off when the pack sets it - open.
- **S-DROP-RELOAD** - `GetDropState` returns the snapshot with `serverNow`; reloaded overlay resumes from the seed - open.
- **S-DROP-AUDIO** - effects and notification volume per pack sound slot - open.
- **S-DROP-ANNOUNCE** - optional chat announcement from a template, off by default - open.

## Findings and bugs 2026-10-11 / 2026-10-12

- **S-SELFHOST-ESBUILD** - every self-host install ships the esbuild it builds widgets with (Windows cannot build Vue widgets) - open.
- **S-EDGE-TTS-BLOCKED** - a refused Edge TTS handshake (Microsoft refuses datacenter networks) reaches the streamer - open.
- **S-WRONGSONG-SPOTIFY** - `!wrongsong` also takes the song out of the Spotify queue - open.
- **S-SR-SEARCH-MATCH** - a song request picks the song the Spotify app shows on top - open.
- **S-CHAT-MENTION-LOGIN** - a chat mention links the viewer whatever their display name (non-Latin names) - open.

## OWNER REQUEST 2026-11-10 — YouTube matches Twitch: members, analytics, clips; Google verifies every scope

Goal: `goal-youtube-platform-parity-2026-12-10`; research in `research.md`. Section rows are cut when the work starts.

- **S-YT-VERIFY-FILM** - the verification film script and text are written (`research.md`, section youtube-verification-film); left: record and submit - open (Stoney).

## OWNER REQUEST 2026-11-10 — the admin section authors the platform's stream content

Rows are cut when the work starts; spec `spec/platform-admin.md`.

## OWNER REQUEST 2026-10-06 — the editors: CodePen goes VS Code; the pipeline editor explains itself

Rules R1-R21 live in `editor-ux-rules.md`. Editor lane runs after the S-IDE-* foundation (`audits.md` code-editor-ide-audit-scope-and-plan).

### Editor lane
- **S-WIDGET-PLACE-COMPONENT** - owner 2026-12-11: a special Vue component that handles widget placement - open.
- **S-SUBATHON-GLOBAL** - see 2026-12-12 section above (owner 2026-12-11: not yet global, put on the todo).
- **S-WIDGET-MAX-HEIGHT** - owner 2026-12-11: a max height value on all widgets that have the overflow - open.
- **S-STREAM-TOTALS-WIDGET** - owner 2026-12-11: overlay shows totals such as (subs 12x) (bits 100) (dono $%1.00) - open.
- **S-EDITOR-TEST-CASES** - named test cases per widget with variables - open.
- **S-EDITOR-REAL-ACTIONS** - a test run really sends the widget's chat, TTS and overlay actions to a test target - open.
- **S-EDITOR-FIELDS-TAB** - Fields tab defines settings (text, number, boolean, color) - open.
- **S-EDITOR-PREVIEW-SIZES** - chroma-key backdrop; size presets (1080p, 720p, vertical, own) - open.
- **S-EDITOR-REAL-SAMPLES** - every test sample carries the exact fields Twitch sends - open.
- **S-EDITOR-CONSOLE-REPL** - console takes typed code in the live widget context, filters by level - open.
- **S-EDITOR-RUN-TIMELINE** - each fire shows status and duration, history to re-run - open.
- **S-EDITOR-ASSETS** - upload and pick images, sounds, fonts from the editor (`AssetsController`) - open.
- **S-EDITOR-SPLIT-VIEW** - two files side by side (R15) - open.
- **S-EDITOR-CODE-NAV** - breadcrumbs, go to definition and references across files, rename, quick fix - open.
- **S-EDITOR-SNIPPETS** - built-in and user snippets (Emmet built) - open.
- **S-EDITOR-EXTERNAL-LIBS** - add an external library by URL or npm name, dependencies panel - open.
- **S-EDITOR-RUN-CODELENS** - Run CodeLens and gutter run icon fire the handler's event - open.
- **S-EDITOR-EDITOR-SETTINGS** - font size, tab size, custom shortcuts, shortcut list - open.
- **S-EDITOR-SHARE-FORK** - share a link, fork or duplicate, import and export - open.
- **S-EDITOR-SCRIPT-TEST-PANEL** - a script test run shows every output it would cause - open.
- **S-EDITOR-DIRTY-AUTOSAVE** - dirty dot per tab; browser draft survives reload - open.
- **S-EDITOR-STARTERS** - starter picker with runnable examples per framework and goal - open.
- **S-EDITOR-EVENT-CATALOG-VIEW** - side panel lists every event with description and sample - open.
- **S-EDITOR-LAST-REAL-EVENT** - "Fire the last real one" seeded from the event journal - open.
- **S-EDITOR-VERSION-DIFF** - compare any saved version in a diff view; restore - open.
- **S-EDITOR-SEARCH-REPLACE** - project-wide search with regex and replace; outline (R20) - open.
- **S-EDITOR-ELEMENT-INSPECTOR** - click an element in the preview, editor opens its code - open.
- **S-EDITOR-UX-GATES** - one E2E suite runs every rule check in `editor-ux-rules.md` - open.

### Pipeline lane
- **S-PIPE-BLOCK-HELP** - help panel per block with a plain example - open.
- **S-PIPE-TEST-CASES** - named sample events (Monaco event tab) and pinned samples - open.
- **S-PIPE-SIMULATE-EVENT** - one click fakes a real follow, raid or subscription - open.
- **S-PIPE-STEP-IO** - each step shows its input and output data - open.
- **S-PIPE-UNDO-DUPLICATE** - duplicate a pipeline, copy/paste steps between pipelines - open.
- **S-PIPE-PLAY-BUTTON** - Play button on every pipeline row and on the trigger - open.
- **S-PIPE-DEBUG-PANEL** - run trace filter by step, pause, clear (R14, R21) - open.
- **S-PIPE-MACROS** - reusable variable expressions with arguments - open.
- **S-PIPE-RUN-LOCKS** - runs of one type go one at a time, cooldown scopes per group - open.
- **S-PIPE-SETUPS** - export chosen pipelines, events, queues, counters as one file - open.
- **S-PIPE-STEP-TOGGLE** - switch one step off without deleting (R6, R14) - open.
- **S-PIPE-RERUN** - re-run a past execution with its original data (R14) - open.
- **S-PIPE-TRIGGER-PANEL** - several triggers on one pipeline in one panel (R9, R13) - open.
- **S-PIPE-ERROR-ROUTE** - per-step error route: retry, ignore, fallback (R14) - open.
- **S-PIPE-EDIT-ERRORS** - a step with a problem shows how to fix it while editing - open.
- **S-PIPE-FOLDERS** - folders or groups, search for a step or pipeline (R20) - open.
- **S-PIPE-QUEUES** - action queues with pause, resume, priority item (R13) - open.
- **S-PIPE-EXPORT** - export and import a pipeline as a file; community gallery - open.
- **S-PIPE-TYPED-FIELDS** - typed hints on every action type: 110 of 110 (34 still raw key/value as of the last count) - open.
- **S-PIPE-EXAMPLES** - field schema gets an `example` property shown as a one-line hint - open.
- **S-PIPE-INLINE-CREATE** - a picker with a missing thing (pick list, counter, reward) can create it inline - open.
- **S-PIPE-RANDOM-PERCENT** - `random_branch` shows percentages, not raw weights (R8) - open.
- 🔒 **S-SDK-NPM** - publish the widget SDK types as an npm package; publishing needs the owner's yes.

## OWNER REQUEST 2026-10-04 — legacy parity (rule legacy-parity-ledger), stream-facing first

Ledger: `legacy-parity-ledger` (check `scripts/check-parity-ledger.py`). Per-row first gaps live in the ledger; "(data only)" means a channel-data change, no code. Rows below stay open until the ledger row closes.

- **S-PAR-TTS-BROADCASTER-VOICE** (13 rows) - event and lurk TTS speak in the broadcaster's voice, not the viewer's.
- **S-PAR-TTS-PRONUNCIATION** (85 rows) - TTS says names as the streamer set them (`Channel.UsernamePronunciation`) on every spoken line.
- **S-PAR-CMD-BANGER** (1) - `!banger` on every channel: skip a song already in the playlist with a snarky reply.
- **S-PAR-SHOUTOUT-TEXT** (1) - `!so` confirms and explains itself like the old bot.
- **S-PAR-EVENT-TEXTS** (4) - sub, gifted sub, anonymous gift and cheer lines match legacy texts and TTS.
- **S-PAR-AD-BREAKS** (3) - ad warnings, ad-start and ad-ended lines, overlay countdown.
- **S-PAR-FEATHER** (7) - Lucky Feather: pause with the stream, random hold and hidden windows, steal replies, price and title changes.
- **S-PAR-WATCH-STREAK** (5) - watch streak lines: new-record and rebuilt pools, two voices.
- **S-PAR-MODIVERSARY** (3) - tiered chat line, the mod's favourite track, shoutout promotion.
- **S-PAR-TTS-ONE-AUDIO** (26) - multi-voice lines play as one audio with the legacy pauses.
- **S-PAR-RAID-OUT** (2) - `!raid` flow and raid-out lines match legacy, never fire twice.
- **S-PAR-SONG-REQUEST-RULES** (2) - 10-minute cap, per-user ban after banned songs, duplicates like legacy.
- **S-PAR-REWARD-RULES** (3) - refund/fulfil rules and reward change handling like legacy.
- **S-PAR-SHUTDOWN-WIDGET** (1) - overlays get the shutdown notice like legacy.
- **S-PAR-CHAT-STORE** (2, not stream-facing) - a chat clear marks stored messages deleted.
- **S-PAR-TOKEN-REFRESH** (1, not stream-facing) - refresh timing matches legacy (equivalent; confirm and close).
- **S-PAR-RAID-SUGGEST** (1, not stream-facing) - ranked raid-target suggestions; scoring is streamer specific (Stoney 2026-10-05, 5defd4e62).
- **S-PAR-CMD-AUCTION**, **S-PAR-CMD-CONFESS**, **S-PAR-CMD-DETECTIVE**, **S-PAR-CMD-DRAMATIC**, **S-PAR-CMD-FIGHT**, **S-PAR-CMD-FOLLOWAGE**, **S-PAR-CMD-HELP**, **S-PAR-CMD-HUG**, **S-PAR-CMD-KAREN**, **S-PAR-CMD-LEADERBOARD**, **S-PAR-CMD-MOCK**, **S-PAR-CMD-NARRATOR**, **S-PAR-CMD-PLAYLIST**, **S-PAR-CMD-QUOTE**, **S-PAR-CMD-RATIO**, **S-PAR-CMD-RECORDS**, **S-PAR-CMD-RIGGED**, **S-PAR-CMD-ROAST**, **S-PAR-CMD-SCAM**, **S-PAR-CMD-SETPRONOUN**, **S-PAR-CMD-SKIP**, **S-PAR-CMD-SLOW**, **S-PAR-CMD-SONGHISTORY**, **S-PAR-CMD-STATS**, **S-PAR-CMD-STONEYAI**, **S-PAR-CMD-SUS**, **S-PAR-CMD-TELSELL**, **S-PAR-CMD-TRIAL**, **S-PAR-CMD-WHISPER**, **S-PAR-CMD-YELL** (1 row each, stream-facing) - match the legacy behavior; most first gaps are channel data only (helpers landed: a9bb3881e, 818b5b269, 73cb2044b, 5e983b5b0, 2a8168307, 944b96c42, d2ec04cba, faf591b80).
- **S-PAR-RWD-BSOD**, **S-PAR-RWD-DJVOICE**, **S-PAR-RWD-TTS**, **S-PAR-RWD-VOICESWAP** (1 row each) - reward behavior like legacy (BSOD pauses on S-PAR-TTS-ONE-AUDIO).

## OWNER REQUEST 2026-10-02 — code editor 100% type safe, SDK reliable and easy (in progress, top of queue)

Owner: "get the code editor to be 100% type safe and ensure the SDK is reliable and easy to use and understand" + "a ton of tests to fire so scripts can be tested on their logic and output — every OBS and chat exposable visible from the preview window". Draft docs `docs/sdk/`; defects in `docs/sdk/help/known-problems.md`.

- **S-YOUTUBE-NOW-PLAYING** - `YouTubeMusicProvider` declares now-playing but does not deliver (docs fact-check 2026-10-04) - open.
- **S-SDK-DOCS-ATLAS** - owner 2026-10-02: SDK docs written with the atlas skill, after the defects are fixed - open.

## OWNER PUNCH LIST 2026-09-10 — remaining follow-ups

- **S-STREAMDECK-OBS-ICONS** - Stream Deck OBS plugin icon art for every OBS action - open.
- **IDEA-REACT-RUNTIME** - owner idea 2026-10-04, later, not a slice: real React widget support.
- **S-SR-STALE** (parked) - `!sr 9 to 5` was answered with the preceding request's track.

## OWNER REQUEST 2026-09-04 (b) — the admin plane a SaaS owner actually operates from

Owner, verbatim: "add a slice that completely overhauls the admin dashboard and gives me every tool i could ever need managing the saas, including the editing of system commands, widgets, pipelines and code scripts. and i mean everything i could ever need to configure as a saas owner/admin".

> **`saas` mode is RESTRICTED** — you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. Everything below is the operator surface for that restricted mode and must keep carrying this marker.

Spec: `spec/platform-admin.md`. Shipped: S-ADMIN-2 to S-ADMIN-9. Still blocked: cross-INSTANCE signature sharing (needs a NoMercy service that does not exist). Bar for any admin control: it does the real thing against the real backend, no fabricated numbers, blast radius shown first, audit log written.

## AT A GLANCE — what is open, in one screen

### S-SPAM — Sery-parity spam defence (owner 2026-09-03: "get the bot to behave like Sery bot")

Built: L0-L5, signature store, dashboard surfaces (`spec/moderation.md` section spam-defense). Open:

- **S-SPAM-NETWORK** - signature subscribe/contribute across instances. BLOCKED on a NoMercy signature service that does not exist; the local corpus is built.
- **S-SPAM-LOCKDOWN-WIRE** - raid/burst trigger to LockdownWindow to platform chat controls, restore on expiry; wires JoinBurstFactor - open.
- **S-SAFETY-ROOM-MODES** - lockdown room controls are Twitch-only; members-only and blocked terms on YouTube and Kick where APIs allow; say plainly per platform what can and cannot lock (S-MOD-LOCKDOWN-MULTI, 2026-10-10 research) - open.
- **S-SAFETY-MONITOR** - tell the streamer when protection is not running (bot lost moderator status, dry run, no automatic action on a platform, topics not subscribed, failed platform call); `ExemptMinRoleLevel` has no dashboard control - open.
- **S-FILTER-LINKPOLICY** - link policy applied (17a4e5370, `ChatLinkAllowlist.cs`); remaining slice open.
- **S-SHAREDBAN-FEDERATE-OUT** - shared bans are not published outward - open.
- **S-NETBLOCK-LEGS** - a network block records no failed legs, retries every chat message with no backoff (`NetworkBlockEnforcementService.cs:34-96`), unindexed `TargetTwitchUserId` - open.
- **S-NETBLOCK-REACH** - a blocked actor is enforced only on chat and onboarding; follow, raid, other events do nothing; check a lift never lifts a streamer's own ban - open.
- **S-RAID-VET** - raider card built (a906a6e12); left: setting that holds a raid from an unknown or banned raider in a lockdown - open.
- **S-SUSPICIOUS-USERS** - store, handlers, queue, trust ladder, card built; left: mark restricted or monitored users on chat lines, live Twitch changes in the open dashboard - open.

## BLOCKED ON THE OWNER — cannot be solved from this side

1. Discord live-role setup: physical steps live in `DEPLOY.md`.
2. End-to-end Discord verification cannot run from here (unit tests prove add/remove-role).
3. 🔒 **S-BUDGETS** - registering a command is near-free (abuse floor, not a paid quota); owner call open.
4. 🔒 **S-OWN21** - Spotify/YouTube `!sr` needs "message replacement for its og widget body"; owner call open.

## OWNER OBSERVATIONS 2026-08-29 — fold in at the right stage, do not jump on them

- **S-OBS-03** - no single place for server errors: show (a) in one consistent place (FeedbackHost toast, stays until dismissed, Retry where it makes sense, S-UF-X1a) AND (b) inline at the control, both from the S-UF-X4b error map; progress only in the control used - open.

## FUTURE INITIATIVE — global "system widget" architecture (NOT NOW, needs a dedicated co-working session)

Some widgets (TTS audio, YouTube, chat overlay) are one fixed system widget, not per-consumer clones; belongs with the admin code-scripts/widgets side; a draft "Chat Widget" design file exists. Decision: not started (D8).

## Phase 0 — truth and safety

- **S-JWT-HANDLER** - replace `JwtSecurityTokenHandler` with `JsonWebTokenHandler` - open.
- **S-UF-F4a** [fix] - streamer sign-in forces account choice; a bot sign-in that returns the streamer is refused - open (UF F4).

## Phase 1 — runtime stability

- **S-CONDUIT-LIVE** - dev box runs conduit mode (`EVENTSUB_CONDUITS_ENABLED=true`, blue/green takeover proven 2026-09-30); left: switchover re-proof and the remaining checks in the Known Issues table - open.

## Phase 2 — existing platforms made to work (only the spine pieces these fixes REQUIRE)

- **S-UF-M5d** [fix] - moderation calls carry the platform of the line they came from - open.

## Phase 3 — form infrastructure (every raw-text-box finding rides on it)

Spec for every S-UF row: `research.md` section user-flow-behavioral-spec-2026-10-03 (UF IDs in the row name).

- **S043** - "All helpers" dialog wired into every free-text template field (commands, ...) - open.
- **S-UF-A1a** [fix] - authoring editors stay open until the server answers and keep input on failure - open.
- **S-UF-A1b** [fix] - leaving a changed editor asks first; unchanged closes silently - open.
- **S-UF-X1a** [fix] - toast gets an action slot: Undo on success (10 s), Retry on retryable errors - open.
- **S-UF-X1b** [fix] - shared submit pattern keeps a dialog open until the server answers - open.
- **S-UF-X4b** [fix] - one error-copy map: what happened, why, what next - open.
- **S-UF-X2a** [fix] - Undo for deleting a config item (row disappears, Undo toast) - open.
- **S-UF-X2b** [fix] - delayed send: irreversible low-stakes external actions wait 5 s with a countdown - open.
- **S-UF-X2c** [fix] - type-to-confirm dialog reaches the nuke confirmation (`ConfirmDialog.vue:44`) - open.
- **S-UF-X2d** [fix] - no confirm button reads "OK", "Yes", "Confirm" or "Continue" - open.
- **S-UF-A2a** [fix] - "Chat will see" panel under every chat-producing field, from the bot's own resolver - open.
- **S-UF-A3a** [fix] - typing `{` opens a context-correct variable autocomplete; Insert variable at the cursor - open.
- **S-UF-I3d** [fix] - language dropdown of shipped locales; searchable timezone with the detected default - open.
- **S-UF-X3a** [fix] - shared empty, loading, failed-load states - open.
- **S-UF-X5a** [fix] - shared viewer picker and name chip replace typed ids - open.
- **S-UF-I6f** [fix] - per-viewer TTS voice picks the viewer by name search - open.

## Phase 4 — existing features: truth, reach, completeness

- **S062** - widget setup: inline preview, settings form by schema, asset/sound/font field types (needs a schema contract first), editable subscriptions (blocked on S085 `domain.action` naming); UF·O1 "Add to OBS" panel after Install (URL + Copy, declared size default 1920x1080, three OBS steps, "Waiting for OBS to load this widget..." from the presence push, then Send a test alert primary); UF·O4 Configure form from the declared schema for every widget - open.
- **S065-remaining** - announce-mode draw posts nothing and there is no giveaway overlay: `GiveawayDrawnEvent` consumer plus a first-party giveaway widget; UF·V3 line "Winner: @Ana, picked from 54 entries. Ana, type anything in chat within 60 s to claim."; X winners need S031 (`dm.write`) for DM codes - open.
- **S067** - song-request limits (U·B4), owner answer: free by default, max-duration cap and per-user cooldown always on, channel-currency cost opt-in default OFF; add `MaxTrackDurationSeconds`, `PerUserCooldownSeconds`, `Cost` to `MusicConfig` (both migration sets, DTOs, editor), enforce in `MusicService` admission, test per setting - open.
- **S068** - legacy builtins (U·C7): `!songhistory` from `IMusicHistoryReader` (read path exists, no builtin) - open.
- **S069** - bot voice everywhere (U·C7): per-locale tone catalogue, waits on the owner call below; tone applies only to the bot's own system voice, never to streamer-authored text (owner call 2026-09-01) - open.
- **S085-remaining** - spec-led contract deltas: `IAutomationEventDescriptor` to attribute catalog (S-AUTOMATION-EXPOSE-ALL), `FirstPartyWidgetCatalogue` `domain.action` names, schema changelog entries, `economy.md` L.3 `SubjectTwitchUserId` (`BundleExports` and `CommandFlowSpec` keep integer levels on purpose) - open.
- **S-REPLAY-LIVE** - click Replay on a real activity row with a real OBS source: chat line, TTS and alert reappear, no currency or reward state changes - open.
- **S-SR-PUBLIC-PAGE** - public `/sr/{token}` page has no client (only anonymous `PublicSongRequestController`); share URL shows the live queue and takes requests via the rate-limited endpoint - open.
- **S-CUSTOMDATA-PUSH** - built (16a312e44 server, 71a900e3d dashboard; `CustomDataSourceService.cs:378`); left: rendered check and a signed E2E POST on the dev box; known limits: dotted JSON key, a DB error at the final save leaves its endpoint - open.
- **S-MOD-PIPELINE-ACTIONS** - add `warn`, `add_chat_filter_hit`, `apply_heat` pipeline actions - open.
- **S-FUNPRESET-BRACES** - `FunCommandPresets` use `{{user.name}}`/`{{args.1}}`; verify against the live grammar - open.
- **S-SCHEDULE-TZ** - Schedule screen prints raw ISO strings; use timezone-aware formatting - open.
- **S-PINGDISCORD** - `!pingdiscord` builtin, identity-link-gated; replaced by S-NOTIFY-COMMAND - open.
- **S-WALLET-UNIQUE** - `CurrencyAccount` has only a plain index on `(BroadcasterId, ViewerUserId)`; add a unique index (both migration sets) - open.
- **S-AGECONSENT-NULLABLE** - `ViewerAgeConsent.ConsentRecordId` is a non-nullable Guid - open.
- **S-KEK-LINUX-MAC** - `OsSecureStoreKeyVault` custodies the root KEK in the OS store only on Windows - open.
- **S-AUTOMATION-EXPOSE-ALL** - `AutomationEventRegistry` builds the public event catalog from a subset; expose all - open.
- **S-UF-V1a** [fix] - cooldown notices say when ready; built-in cooldowns per viewer - open.
- **S-UF-V1b** [fix] - permission notice names the lowest role that can use the command - open.
- **S-UF-V1c** [fix] - bet-range and insufficient-funds replies state numbers and currency name - open.
- **S-UF-V4a** [fix] - a redemption that cannot run is cancelled on Twitch, refunded, answered, raised to the streamer - open.
- **S-UF-I1a** [fix] - each integration card names its provider in one of three states - open.
- **S-UF-I1b** [fix] - provider 401/403 shows "Needs reconnecting" at once with severity-correct notice - open.
- **S-UF-I2a** [fix] - chat lines for a broken provider or disabled game answer the viewer - open.
- **S-UF-T1a** [fix] - empty TTS result falls through to the next provider - open.
- **S-UF-T1c** [fix] - voice-source control says where voices come from; browser voice never plays on stream - open.
- **S-UF-T6a** [fix] - every TTS request carries its source; a paid request not played is refunded - open.
- **S-UF-F1a** [fix] - sign-in no longer installs the bot; only an explicit "run the bot" choice does (owner call below) - open.
- **S-UF-F1b** [fix] - first sign-in "What do you want to do?" with three cards - open.
- **S-UF-F5a** [fix] - music commands seeded disabled; first music connection offers to turn them on - open.
- **S-UF-F5c** [fix] - seeded fun presets carry a "Starter" tag and do not count as the user's own - open.
- **S-UF-V6a** [fix] - outgoing chat lines carry priority and deadline; stale lines dropped - open.
- **S-UF-V6b** 🔒 [fix] - thank-yous merge during a burst ("Thanks for the follows, Ana, Bo and 6 others!") - open.
- **S-UF-T6b** [fix] - each TTS outcome sends the viewer one chat line - open.
- **S-UF-T4a** [fix] - Silence TTS stops the line, holds the queue, pauses new requests - open.
- **S-UF-T4b** [fix] - Clear queue refunds every paid line after a counted confirm - open.
- **S-UF-T9a** [fix] - caption shows the speaker's display name when the audio page really plays - open.
- **S-UF-T9b** [fix] - with no TTS source connected while live, a request waits up to 2 minutes then refunds - open.
- **S-UF-T9c** [fix] - a vanished saved voice falls back to the channel voice with one notice - open.
- **S-UF-V2a** [fix] - `!sr` reports position and wait; `!queue` leads with yours - open.
- **S-UF-V3a** [fix] - giveaway open, batched entries and rejections announced in chat - open.
- **S-UF-V3b** [fix] - claim and missed claim announced; a missed claim redraws - open.
- **S-UF-V3c** [fix] - live games report joins, full round and result in chat and overlay - open.
- **S-UF-V5a** [fix] - `!leaderboard` shows display names and names the currency - open.
- **S-UF-V5c** [fix] - `!commands` lists the 8 most-used commands the viewer can run - open.
- **S-UF-V7a** [fix] - a viewer is greeted at most once per stream - open.
- **S-UF-V7b** [fix] - recognition lines have toned default copy, re-wordable per tone - open.
- **S-UF-O3a** [fix] - channel-wide rotate rotates every OBS source with the same 15-minute grace and says how many - open.
- **S-UF-O4b** [fix] - a row's Test fires only at that widget - open.
- **S-UF-O4c** [fix] - test alerts use a real recent viewer's name - open.
- **S-UF-O5a** [fix] - stopping the stream confirms with real reach; stopping a recording waits 5 s with Undo - open.
- **S-UF-O5c** [fix] - rotating the bridge token keeps the old one for 15 minutes - open.
- **S-UF-F7a** [fix] - sign-in and reconnect errors name the real cause and the fixing action - open.
- **S-UF-A1c** [fix] - deleting a command, timer, trigger, quote or random list runs at once with a 10 s Undo - open.
- **S-UF-M5b** [fix] - banning in every moderated channel confirms with count and required reason, reports per channel - open.
- **S-UF-M5c** [fix] - clear chat and nuke report results; nuke toast carries Revert - open.
- **S-UF-T5a** [fix] - viewer text cleaned before it is spoken; paid over-limit message handled - open.
- **S-UF-T5b** [fix] - "Read usernames" and "Skip bot messages" do what they say - open.
- **S-UF-T8a** [fix] - every TTS request carries the viewer's real standing and bits - open.
- **S-UF-T8b** [fix] - "Also read the reply out with TTS" shows only on builtins that honor it - open.
- **S-UF-F2a** [fix] - self-host wizard is two server-tracked steps; onboarding completes on a real check - open.
- **S-UF-F2b** [fix] - wizard UI has two steps, resumes, asks no basics - open.
- **S-UF-F3a** [new] - server reports bot readiness live and observes the first `!ping` reply - open.
- **S-UF-F3b** [new] - onboarding ends on "Your bot is in your chat" with live rows, mod help, Say hi - open.
- **S-UF-F5b** [fix] - "Set up alerts" screen names every alert chat line that is on, with toggles - open.
- **S-UF-F6** [fix] - turning on a feature lacking a Twitch scope opens an inline permission step - open.
- **S-UF-H2** [fix] - Get started shows five steps with a progress bar, completed from real state - open.
- **S-UF-F4b** [fix] - bot account is an optional choice shown as two rendered chat lines - open.
- **S-UF-T2a** [fix] - "Send a test line" reports what the OBS source did - open.
- **S-UF-T3a** [fix] - every TTS play button makes a sound; Use sets the channel voice - open.
- **S-UF-T3b** [fix] - searchable voice list (name, language, gender, play) - open.
- **S-UF-H1a** [fix] - Home live numbers keep moving (uptime ticks, viewers at least every 60 s) - open.
- **S-UF-H1c** [fix] - Prep layout shows a computed Ready-to-go-live checklist - open.
- **S-UF-H3a** [fix] - Home hides actions the role cannot run; live-only actions only while live - open.
- **S-UF-H3b** [fix] - each live action on its safety-ladder step with real numbers and Undo windows - open.
- **S-UF-H3c** [fix] - raid search finds any channel, lists followed live channels first - open.
- **S-UF-H3d** [fix] - Edit title tags are chips with autocomplete - open.
- **S-UF-H4** [fix] - Home and the sidebar read one attention store; severity decides loudness - open.
- **S-UF-H1b** [fix] - Live layout leads with a live strip, attention inbox, live actions - open.
- **S-UF-M3** [fix] - Chat and Multi-Chat stop jumping while a moderator aims - open.
- **S-UF-M4a** [fix] - a moderated chat line changes in place, attributed, on every mod's screen - open.
- **S-UF-M4b** [fix] - timeout and ban from chat carry a 10 s Undo running the real inverse - open.
- **S-UF-M5a** [fix] - routine moderation runs at once: no confirm for delete, timeout, local ban; Undo instead - open.
- **S-UF-X6a** [fix] - a guard stops new pollers; server push shipped (83b1d9d47 `ChatPollChanged`) - open.
- **S-UF-M1a** [fix] - one shared mod-notes store replaces the two - open.
- **S-UF-M1b** [fix] - clicking a name opens a user card side panel; feed keeps running - open.
- **S-UF-M1c** [fix] - the user card acts: timeout presets, ban, warn, note, unban - open.
- **S-UF-M2a** [fix] - chat lines show Delete, Timeout, Ban beside "...", presets and reason chips - open.
- **S-UF-M8a** [fix] - song-request Remove, Ban track, Promote target the request id; Remove uses Undo - open.
- **S-UF-T7a** [fix] - TTS approval queue holds only viewer text, oldest first, server expiry - open.
- **S-UF-M6a** [fix] - Queue is one oldest-first list of everything waiting on a moderator - open.
- **S-UF-M6b** [fix] - Queue updates from hub pushes - open.
- **S-UF-A4a** [fix] - command form starts with name and reply; machinery under More options (default 5 s per viewer, owner call below) - open.
- **S-UF-A4b** [fix] - aliases get the name collision check; empty search offers to create - open.
- **S-UF-A5a** [fix] - each Event Responses row reads as one plain sentence with outputs as chips - open.
- **S-UF-A5c** [fix] - Test on an event-response row sends nothing live unless opted in - open.
- **S-UF-A6a** [fix] - trigger and timer forms load before editable, explain a bad interval - open.
- **S-UF-A6c** [fix] - each timer row shows its next fire live - open.
- **S-UF-A7a** [fix] - pipeline editor has one save level and never loses a draft - open.
- **S-UF-A7b** [fix] - a save by someone else never replaces the open editor - open.
- **S-UF-A7c** [fix] - Test runs the on-screen draft with a generated sample-input form - open.
- **S-UF-A7d** [fix] - removing a block is instant with Undo; Ctrl+Z / Ctrl+Shift+Z walk the draft history - open.
- **S-UF-A7e** [fix] - New pipeline opens the editor on the new pipeline - open.
- **S-UF-A8c** [fix] - quote form picks the game from categories, defaulting to the current game, with a `!quote` preview - open.
- **S-UF-N5a** [fix] - a forbidden route explains itself and offers Back to Dashboard - open.
- **S-UF-I3c** [fix] - a stale count never lets Reset configuration run (scope: owner call below) - open.
- **S-UF-I4a** [fix] - Discord consent from the OAuth identity of whoever connected the server; no typed id - open.
- **S-UF-I5a** [fix] - disconnecting the bot account confirms with the visible consequence - open.
- **S-UF-I5b** [fix] - "Take control" states what changes on Twitch first - open.
- **S-UF-I5c** [fix] - Bundles import with Overwrite lists the items it will replace - open.
- **S-UF-I6b** [fix] - public request page link named "Public request page"; rotating keeps the old link for a while - open.
- **S-UF-T11d** [fix] - "Read aloud (TTS)" step names `{input}` "Viewer's message" - open.

## Phase 5 — new model (D1 one channel / D2 any login) — merged only after Phases 0–4

- **S019-remaining** - `PlatformConnection` model: `Channel` loses `Provider`; attaching a second platform - open.
- **S023-remaining** - viewer identity key sweep; `BuiltinCommandContext` carries no platform identity - open.
- **S024** - viewer linking: `LinkAsync` absorption (§3.1a), `IViewerMergeParticipant` plus eight participants - open.
- **S025** - login any platform (D2): providers and routes built (2a1e1bc14 Kick and X login); remainder open.
- **S026** - onboarding "connect more platforms" stage (non-blocking) and channel-bot connect via device flow - open.
- **S032** - combined management fan-in/out: combined chat composer with target selector - open.
- **S-VIEWER-RESTRICTION-D1** - `ChannelModerationStanding` is per platform (`Provider` plus raw `UserId`); one viewer, one restriction - open.
- **S-COMMUNITY-MULTIPLATFORM** - `CommunityController` is Twitch-only (followers, VIPs, subscribers) - open.

## Phase 6 — new features and personas (D3 X, D4 viewer, moderator-of-many, new capabilities)

- **S-VOD-TRANSCRIPT** (idea, D8: not started; research first) - the bot makes a transcript of each VOD and suggests clips (tool exists: `/home/dev/tools/vod-transcribe`). Stoney, 2026-12-15: "its more for our research at the moment, but we could provide it with oauth to the bot and users can selfhost the converion if they don't to pay us for it". Shape: the hosted bot does it as a paid service, or the streamer runs the conversion worker on their own machine, signed in to the bot with OAuth. Pipeline from JDDoesDev's bot: audio-only VOD download, local Parakeet transcript, a model picks clips from transcript plus chat (about $0.01 Haiku to $0.45 Opus per 3 h, his estimate), ffmpeg cuts without re-encoding.
- **S-MUSIC-LOUDNESS-LEVEL** (idea, D8: not started; Stoney: "not now, future work") - level YouTube and Spotify loudness.
- **S044** - helper expansion and presets: math/string/date namespaces, general `{{ns.key:arg}}` grammar - open.
- **S054** - TTS segments: left `BypassQueue` and the sub-streak preset (U·A5, `tts.md` §6) - open.
- **S056** - Discord triggers and action: `go_offline`, `hype_train` handlers - open.
- **S059** - alert system surface: moderation retraction (`widgets-overlays.md` §2a) - open.
- **S071** - notification centre and Home (U·B6, K): action-required inbox covers only dead connections today; widen it to every actionable state - open.
- **S072** - IA reconciliation (U·B6): `MyData` is still a Setup page with a Moderator floor (owner call below) - open.
- **S031** - X Live as a platform connection (D3): `IntegrationProvider.twitter` - open.
- **S073** - moderated-channel discovery per platform; reconcile covers moderator-mode tenants - open.
- **S074** - never act on the wrong channel: stale active-channel pin detected, cleared, explained - open.
- **S075** - cross-channel awareness: hub joins every roster channel for alert/mod classes - open.
- **S077** - viewer entry: switcher source "channels I appear in", honest empty state - open.
- **S078** - Me page: GDPR export/erase, linked platforms, own TTS voice, standing - open.
- **S079** - viewer giveaway entry/my-entries endpoint and card (or drop from IA) (U·C5) - open.
- **S-BOT-IMPORT** - one-click import from other chat bots (owner 2026-09-30: "a one-click import from...") - open.
- **S-CONTRIB-GUIDE** - owed only the proof: file one issue through each form (bug, feature, platform) - open.
- **S-UF-V1d** [new] - near-miss command typo gets "Did you mean !socials?" at most once per viewer per 10 minutes - open.
- **S-UF-I1c** [new] - each connected card shows its last successful use - open.
- **S-UF-I1d** [new] - Test button per card: one real harmless round trip - open.
- **S-UF-T2b** [new] - one server call sets TTS up from four answers - open.
- **S-UF-T2c** [new] - while TTS is off, the page shows "Set up text to speech" as four steps - open.
- **S-UF-H1d** [new] - up to 5 saved stream presets (title, category, tags) apply in one click - open.
- **S-UF-T9d** [new] - optional "Lower Spotify volume while TTS plays", off by default - open.
- **S-UF-N3a** [new] - Song Requests live count badge, accent when the oldest request ages - open.
- **S-UF-N4a** [new] - channel switcher sorts live first, searches past 5 channels - open.
- **S-UF-M2b** [new] - keyboard mode for chat moderation - open.
- **S-UF-M6c** [new] - keyboard actions in the Queue - open.
- **S-UF-N3b** [new] - moderator Queue nav shows the unified count with the aging rule - open.
- **S-UF-M7a** [new] - "Chat is spiking" banner offers Shield, Followers-only 10 m, Slow 30 s, Dismiss - open.
- **S-UF-M7b** [new] - chat-line menu: delete all like it and time out everyone who sent it - open.
- **S-UF-M7c** [new] - Ctrl+Shift+S toggles Shield mode from any page - open.
- **S-UF-M8b** [new] - a moderator blocks one viewer from song requests for this stream or permanently - open.
- **S-UF-T7b** [new] - "Approve and trust Ana for this stream" skips later approval - open.
- **S-UF-A2b** [new] - "Send test to chat" sends the rendered line once, prefixed "[test]", without saving - open.
- **S-UF-A4c** [new] - empty Commands page shows six starter cards - open.
- **S-UF-A5d** [new] - each event-response row shows when it last fired - open.
- **S-UF-A7f** [new] - New pipeline offers six templates plus Blank - open.
- **S-UF-V2b** [new] - "@Ana your request Song is playing now," on by default; requesters merge - open.
- **S-UF-V5b** [new] - built-in `!points` (alias `!balance`) answers balance and rank - open.
- **S-UF-V5d** [new] - public commands page linked from `!commands` - open.
- **S-UF-N1d** [new] - Pinned group of at most 8 pages heads the sidebar, role defaults - open.
- **S-UF-N2a** [new] - Ctrl+K (Cmd+K) palette finds pages, commands, viewers - open.
- **S-UF-N2b** [new] - palette actions take inline arguments; unavailable actions greyed - open.
- **S-UF-T4c** [new] - Silence TTS also on Home's Live strip and in the palette - open.
- **S-UF-I3e** [new] - changing tone shows three sample lines old versus new - open.
- **S-UF-I4b** [new] - "Send test post" posts the go-live message for real and links it - open.

## Phase 4B — the surfaces round four found (U·Part E) — existing features, same stability-first rule

- **S101** - Supporters: provider list and capabilities from the backend (`GET /supporters/sources`) - open.
- **S102** - billing/usage truth: Usage panel reads real counts for count-capped keys, localized labels - open.
- **S103** - bundles and pick lists: export all 12 types, type filter, semver and tags chips - open.
- **S104** - media share, sound, assets: media player widget consuming `GetNext` - open.
- **S105** - OBS and VTS truth: OBS page consumes OBS events; scene/source/input pickers in pipelines - open.
- **S106** - Stream/live-ops page: dedicated Stream destination (stream info, language per platform) - open.
- **S107** - schedule and journal: pickers for start, timezone, duration; formatted rows - open.
- **S108** - analytics truth: failures visible, selectable window and metric, local-day boundary - open.
- **S109** - code scripts developer experience: capability catalogue, per-script declared/granted/denied - open.
- **S110** - automation and federation: Stream Deck run-pipeline/run-command with a picker - open.
- **S112** - self-host ops: ready = migrations + EventSub - open.
- **S113** - quality gates: in-process E2E host fixture so the suite runs by default - open.

## Phase 6A — platform admin: reliable system-level management (U·Part D) — safety items first, then reach

- **S090** - support access that works: session grants scoped read-only Plane-B visibility - open.
- **S091** - platform-wide user controls: user detail endpoint (channels, identities, sessions) - open.
- **S092** - tenant ops: delete/purge and ownership transfer (writes `DeletionAuditLog`), per-tenant billing - open.
- **S093** - ops visibility: EventSub session inventory per broadcaster, token health across tenants - open.
- **S095** - admin UI truth: render `state.error` and every slice's failure - open.
- **S096** - admin UI reach: flag editor (enable, rollout, tier, mode, per-tenant overrides), invite dialog - open.
- **S097** - system-level content: `SystemPreset` (command, pipeline, event-response, pick-list, tone, ...) - open.

## Phase 7 — polish and structure

- **S080** - Sleak pass (K): toggles neutral, one accented CTA per screen, chat-colour clamp - open.
- **S081** - widget component splits (W·open item 3) after S058; `WidgetGalleryItem` file-set storage first - open.
- **S082** - stacked-transition chat style 🔒 reference (drop game moved to S-DROP-*) - open.
- **S083** - render-manifest and per-page hub event-class subscriptions - open.
- **S084** - remaining per-widget nits (W·open item 1), 15 code scripts test-run on the live channel - open.
- **S-READINESS-REMAINDER** - VTube Studio model-move control (`vts_move_model` has no screen control), Assets tags/folders, click-through of economy, webhooks, sound and OBS-mixer screens, Helix `schedule/icalendar` and `clips/downloads` coverage (verify live docs first) - open.
- **S-APPTESTS-FLAKE** - `NomNomzBot.Application.Tests` fails about 1 run in 20 with an unnamed test; capture the name on the next red and fix - open.
- **S-COVERAGE-REMAINDER** - external-API gaps: Discord webhook management, remaining Discord guild surface (edit/delete message, list members, create channel), Discord OAuth into `IOAuthProviderRegistry`; Helix analytics/conduit/extensions/drops stay on the ROADMAP owner-confirm list; implement, never drop - open.
- **S-RETIRE-LEGACY** - delete `PermissionsController`, `IPermissionService`, `PermissionService`, unused `commands:builtin:*` seed keys, legacy `ChannelSubscription` entity (both migration sets) after a full caller trace; `ApiContractTest` green - open.
- **S-UF-O4a** 🔒 [fix] - widget row shows name, status chip, toggle, Test, Configure; rest in an overflow (owner call below) - open.
- **S-UF-A1d** [fix] - retire "Add" as a create verb in en and nl; glossary guard follows - open.
- **S-UF-A6b** [fix] - live one-sentence summary under every trigger and timer form - open.
- **S-UF-A7g** [fix] - one "Add step" button opens a searchable palette grouped by job - open.
- **S-UF-A8b** [fix] - "Pick list" is called Random Responses everywhere - open.
- **S-UF-N1b** [fix] - no two sidebar pages share an icon - open.
- **S-UF-O2** [fix] - top of Overlays lists every needed browser source with status and Copy - open.
- **S-UF-O3c** [fix] - after a rotate the OBS sources panel opens in update mode with a countdown - open.
- **S-UF-O3b** [new] - with an OBS connection, "Update all sources in OBS" rewrites every URL - open.
- **S-UF-I4c** [fix] - Discord page is one guided flow: connect, pick channel, write message, test post - open.
- **S-UF-I6c** [fix] - "Permits" becomes "Individual permissions" with grouped plain labels - open.
- **S-UF-I6e** [fix] - saving a TTS BYOK key asks "Use this key for TTS now?" - open.
- **S-UF-I7a** [fix] - while the economy is off the page is a three-step setup; "Turn on economy" finishes it - open.
- **S-UF-X7a** [fix] - glossary guard keeps retired words out of user-facing strings - open.
- **S-UF-T11a** [fix] - TTS page has four tabs by job, opening on the one that fits - open.
- **S-UF-T11b** [fix] - one Provider tab; saving or removing a key asks about TTS use - open.
- **S-UF-T1d** [new] - "My own TTS server": a channel points TTS at its own synthesis endpoint - open.
- **S-UF-T11c** [new] - Rules tab lists every TTS trigger source, each linked to its editor - open.
- **S-TPL-TIMEZONE** [new] - template helpers for the time in another city or at an offset - open.
- **S-CHAT-MENTION-TODAY** - the chat "@" list offers everyone seen today (backlog, low priority) - open.

## 🔒 Owner calls still open

- SignalR/Redis backplane for multi-replica (S035) - single-instance acceptable for now?
- Cooldown DB write-through (S040) - scaling investment, defer?
- Per-locale tone catalogue and bot-reply language (S069) - does the bot ever reply in a non-English language, and what selects it?
- Stacked chat transition reference (S082). Decision: the drop game mechanic is SeedlingDrop (`spec/economy-engagement.md`).
- Pre-existing (old build-todo, now `audits.md`): authz key names (Plane-C + Gate-2), self-host owner = platform admin.
- UF D8: items tagged `[new]` (S-UF-*, Phase 6/7): ship each in its phase, or pull forward?
- UF S-UF-F1a: sign-in alone never creates a channel; "Run the bot on my channel" does (changes the D2 / S025 flow). Confirm.
- UF S-UF-F2a: the shared Twitch app becomes the recommended wizard path over BYOC. Confirm.
- UF S072: does the job-based sidebar regroup settle the open "Sidebar regroup vs `frontend-ia.md`" call?
- UF S-UF-O4a: keep in-place Edit code on installed catalogue widgets, or only via Clone to edit?
- UF S-UF-O3a: after B5, should "Rotate token" rotate every widget's own token (planned) or only the legacy token?
- UF S-UF-M5: keep nuke Revert unlimited, or limit to 24 h as the spec says?
- UF S-UF-M6: song requests "flagged by trust rules" do not exist as a hold in Music; add them?
- UF S-UF-V6b: may a merged burst thank-you replace streamer-authored follow/sub lines (S069 says tone never rewrites)?
- UF S-UF-I3c: should Reset also reset commands, timers and event responses, or stay limited to settings rows?
- UF S-UF-X2a: the server accepts Undo for 60 s while the toast shows 10 s. Confirm, or set both to 10 s.
- UF S-UF-A4a sets the new-command default to 5 s per viewer, and S-UF-T2a uses a 10 s OBS acknowledgement. Confirm.

