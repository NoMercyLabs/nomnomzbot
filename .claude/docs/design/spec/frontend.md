# Frontend: design system, information architecture, Vue app, onboarding, editor UX, community dashboard

Merged frontend specs. Each H2 is one former spec file; the old-name to section mapping is in design/README.md.
Round 4 (2026-12-13) cut tables that only restated dashboard code; the code is the source for those. Owner quotes cut here are in `owner-words.md`.

## design-system

**Status:** Built. The binding style guide for the Vue dashboard (`dashboard/`). A contributor never invents a color, radius, spacing, variant or component.
Code: `dashboard/src/styles/` (`shadcn.css` tokens, `main.css`, `readability.css`, `tokens.css`, `frame.css`), `dashboard/src/components/ui/` (shadcn-vue output, changed only through its CLI), `dashboard/src/components/layout/` (our blocks).
**Sleak applies.** The design system says which token; the `sleak` skill says which element wins attention. Load `sleak` before any UI (D7).

### 0. Decisions (binding)

- **DS1 — shadcn/ui is the design source of truth.** shadcn-vue (Reka UI) with Tailwind 4; token contract, components and variant/size/state model used 1:1. Figma is a direction only: map every value to the nearest token.
- **DS2 — Style = new-york.** **DS3 — Closed token contract**, verbatim shadcn (Tailwind v4, OKLCH): no token added, renamed or dropped without editing this spec. The token list is `dashboard/src/styles/shadcn.css`; groups are surface, card, popover, accent family (`primary`, `primary-foreground`, `ring`, sidebar equivalents), secondary, muted, accent (hover, stays neutral), destructive, `border`, `input`, `chart-1..5`, `syntax-*`, `sidebar-*`, `radius`.
- **DS4 — Neutral base.** Static tokens are shadcn's Neutral theme, never hand-tuned except the two overrides below.
- **DS5 — The accent is dynamic.** It derives from one channel (Twitch chat) color, subtle, app-wide: `dashboard/src/lib/accent.ts` (`accentTokens`, `applyAccent`). Default `#FF014F` until a channel color is known. Blends in gamma sRGB. Text on the accent is white (owner 2026-10-14), black only where white falls under 3:1 (WCAG 1.4.11). The accent is pulled toward the text color until it reads 4.5:1 on the background. `readableNameColor` lifts someone else's chat color until it reads.
- **DS6 — Light + dark**, same token names per scheme; runtime switch System / Light / Dark, persisted, no restart.
- **DS7 — Variants are data.** Components expose shadcn's exact CVA variant/size enums. No call-site style conditionals.
- **DS8 — Closed catalogue, as-needed growth.** Names follow shadcn. A new component is added when a screen needs it, as shadcn spec'd (Rule of Three). Two tiers: Components (`components/ui/`) and Patterns (`components/layout/`, same token rules). Row parity with the folder is a review rule; no tool checks it.
- **DS9 — Icons are the designer's pack**, style Line (24x24, stroke 1.5, round caps), `dashboard/src/assets/icons/`; source zip `.claude/docs/design/icons.zip`. Switching style is one change in the registry. Tint with `currentColor` (`foreground`; `muted-foreground` to de-emphasize; `primary` only for active/selected). A missing glyph is reported, never invented.
- **DS10 — Tests enforce what a check can decide.** `dashboard/src/__tests__/structure.spec.ts` (structure rules) and ESLint with `dashboard/eslint-rules/` (missing translation keys, text in templates). Fit gates exist in `dashboard/e2e/` (`board-fit`, `summary-row-fit`, `now-playing-fit`, `output-row-fit`). Open: the affordance, work, hover, axe and speed-budget Playwright gates (sections 4 and 3 of vue-foundation) are not found in `dashboard/e2e/` or `package.json` (git grep 2026-12-13). Hierarchy, copy and spacing stay review rules.

### 1. Tokens

- **Contrast override 1:** light `muted-foreground` is `oklch(0.5 0 0)`, not shadcn's 0.556 (about 4.4:1 on zebra rows, under WCAG AA). Owner 2026-10-12: "make sure everything passes the a11y quality bar".
- **Override 2 (pressable at rest):** `input` is set to reach 3:1 on `background`, `card` and `muted` (dark `oklch(0.55 0 0)`, light `oklch(0.6 0 0)`); `border` stays for dividers.
- **Syntax tokens** (code editor): calm hues, never the accent, at least 4.5:1 on `card`, comments included; plain code is `card-foreground`. Values: `shadcn.css`; scope mapping: `dashboard/src/components/code-editor/monaco/syntax-scopes.ts`.
- **Radius:** `radius = 0.625rem`; `sm = radius-4px`, `md = radius-2px`, `lg = radius`, `xl = radius+4px`. Nested rounded containers follow the Sleak concentric rule.
- **Spacing and type:** Tailwind scales; type roles are V21; no arbitrary pixel values.
- **Shell line:** the sidebar top block and the page header are both 64px tall so their bottom borders form one line. Anything added fits inside or moves below.

### 2. Theming

- The accent source is the **theme subject**: the signed-in user's channel color, or the viewed broadcaster/viewer on their page. One subject app-wide; a list does not theme per item; leaving a subject page reverts it.
- Fallback: signed-in user's color, then `#FF014F`. Neutral surfaces are never tinted.
- On subject change accents crossfade (`prefers-reduced-motion` snaps); foreground tokens snap.

### 3. Components

- Stateless and token-driven: no data access; data in via props, events out via emits. Only shadcn's surface, no bonus props.
- Tiers: Primitive (`components/ui/`, tokens only) → Pattern (`components/layout/`, `components/shared/`, primitives + tokens) → View (`views/<area>/<slug>/`, data via TanStack Query and Pinia). Primitives and patterns never touch data.
- **Pressable at rest** (owner 2026-10-12: "not everything is reflecting that it is a button or a link, this must be obvious to me"). Anything pressable shows it before hover: pointer cursor plus one cue (solid fill, an edge at 3:1 or more, or an underline). A link in text, and a person's name outside a chat line, has an underline; a text `Ghost` has a thin edge and no underline (owner 2026-12-07); an icon action of a row (`IconAction`) has a quiet fill and no edge (owner 2026-10-14). A list row that opens or picks something has the `pressable-edge`. A list row hovers and takes the pointer only when pressing it selects or opens something; a pressable card carries a visible "Open ..." link or chevron.
- Responsive: screens branch on Tailwind breakpoints and the `phone` variant (`max-width: 767px`, coarse pointer) in `main.css`.
- Component list and variants: `dashboard/src/components/ui/<name>/` (each folder holds its CVA variants); patterns: `dashboard/src/components/layout/`. The earlier catalogue table (a KMP-era "Foundation / M3-wrapped" base column, 23 patterns named from the removed `app/`) is cut; the folders are the closed list. A component exists in `ui/` only if a screen needs it.

## design-system-catalogue

Decision: the closed, authoritative component list is the folder `dashboard/src/components/ui/` (shadcn CLI output, 40 parts at 2026-12-13) plus `components/layout/` patterns; no separate table is kept (source: round 4 cut, listing verified by `ls`). Add a component by running the shadcn-vue CLI and using it from a screen, one name per folder.

## ia

**Status:** Implementable; sections 3 to 16 come from the approved restructure paper `ui-restructure-research-2026-10-11.md` (owner clearance 2026-10-11; placement ledger `ui-placement-ledger-2026-10-11.md`, wireframes `ui-page-drawings-2026-10-11.md`). This spec names pages and tabs; routes live in `dashboard/src/router/`. Siblings: vue-foundation (stack), vue-components, design-system.

### Locked decisions (binding)

- **One app, two planes.** The same client serves the per-channel management dashboard (Plane B) and, only with a platform-IAM role, the cross-tenant Admin area (Plane C): a gated graph, not a second app.
- **Feature/Setup split.** Every backend-rich feature has its own page. The sidebar has daily-driver feature workspaces on top (scrolling) and a pinned SETUP owner area at the bottom. Feature pages carry no wire-up controls; provider and credential setup lives in Setup, Integrations.
- **One shell, three rungs, role-gated, never role-forked.** Streamer, delegated Mod/LeadMod/Editor and a role-less viewer share the shell. A non-null `ManagementRole` gets the management rungs; a null one gets the participant rung (Rung 0), a real viewer surface gated by Plane-A standing, never a dead end.
- **Sidebar = what you manage; profile menu = who you are** (identity, connection switcher, My data, theme, language, Admin switch).
- Plane A standing (`Everyone`..`Broadcaster`) decides the participant page set only; it never renders a management dashboard. Vocabulary: `roles-permissions.md`.

### 1. Planes and nav surfaces

| Plane | Vocabulary | Nav surface | Who |
|---|---|---|---|
| A Community | `CommunityStanding`: Everyone, Subscriber, Vip, Artist, Moderator (sub tier is a separate `SubTier` column) | none (gates only) | viewers, standing inferred from Twitch |
| B Management | `ManagementRole`: Moderator(10) LeadModerator(20) Editor(30) Broadcaster(40) | main shell | the streamer and anyone with a delegated role, `PermitGrant`, or Plane-C `tenant:access` |
| C Platform IAM | `IamRole`: platform-super-admin, platform-iam-admin, platform-analyst | Admin area | NoMercy Labs staff (SaaS only; self-host `OwnerIsFullIamService` is a no-op) |

Entry: after the first-run and sign-in gate, the Plane-B role for the active channel decides visible pages and actions (section 7). A SaaS admin with `tenant:access` enters at an effective Broadcaster floor via audited break-glass. Any Plane-C role adds "Switch to Admin" to the profile menu.

### 2. Shell

One persistent frame around the content `RouterView`: collapsible grouped sidebar (icon rail state in app prefs), top bar (page title, **active-channel chip**, SignalR `HubState` dot from `dashboard/src/realtime/hubStatus.ts`, Ctrl+K), profile block pinned at the bottom. The chip is the channel switcher: every channel the user can reach (own and moderated); Ctrl+K lists the same. The dashboard is single-origin (talks to the bot that served it) apart from V25 saved bots.

### 3. Sidebar groups, pages and tabs

Placement rule: a feature goes to the group of the job the user does when they need it. Live (while streaming, chat open), Build (made once, bot runs it), People (who they are, what they did, what they may do), Loyalty (earn and spend), Music & Voice (what plays and speaks), Connect (services in and out), Setup (once per channel). A tie goes to the job that happens most often (OBS scene switch is Live; OBS connection is Setup, Integrations).

**Floors.** "Read" is the lowest role that sees a page; "Manage" the lowest that changes it. Users see role names, never numbers. Floors are defaults; section 7 explains the effective gate. Owner decisions that set them (2026-10-11): "moderators get granted the permission to manage stream and channel behaviors" and "we will leave the risky items to the channel manager and up". Reading: every page shaping stream/channel behavior has a Moderator manage floor (Live, Build, Loyalty, Music & Voice except TTS Provider = Editor); content labels, branded content, ads and raids stay Editor (`channel:ccl`, `channel:brandedcontent`, `live-ops:ads`, `live-ops:raids`). A broadcaster can raise any action (`ChannelActionOverride`, `ActionDefinitionSeeder.cs:131-132`).

| Group | Page (tabs) | Read / Manage |
|---|---|---|
| Home | Home: streamer Prep and Live, Moderator Mod home, Viewer My channels | Everyone |
| Live | Chat (One channel with Shield toggle in header; All my channels; platform chips) | Mod / Mod |
| | Deck (Grid; Edit), section 9 | Mod / Mod, each button its own floor |
| | Stream (Info & presets; Interactions; Schedule) | Mod / Mod (labels, branded content, ads, raids: Editor) |
| | OBS (Live control; Advanced; connect step inline when not connected) | Mod / Mod |
| | VTube Studio (Hotkeys; Expressions) | Mod / Mod |
| | Analytics (Stream; Chat; Growth) | Mod / read-only |
| Build | Commands (Custom; Built-in, 36 built-ins each with a floor) | Mod / Mod |
| | Event Responses (by event type; absorbs Alerts) | Mod / Mod |
| | Triggers & Timers (Chat triggers; Voice triggers; Timers) | Mod / Mod |
| | Pipelines (List; Editor) | Mod / Mod |
| | Scripts (opens straight into the code editor; file list and test helpers inside; Outbound hosts panel = Editor) | Mod / Mod |
| | Overlays (Gallery; My overlays; each shows OBS URL and test button) | Mod / Mod |
| | Library (Sounds; Files; Random responses; Quotes; every picker can upload inline) | Mod / Mod |
| | Gallery (Templates; Bundles; Import incl. legacy bot and StreamElements) | Mod / Mod |
| People | One page, tabs Overview, Queue, Viewers (viewer card: identity on every platform, history, notes, points, roles, per-user settings), History, Rules, Roles (with Individual permissions) | Mod read; Rules manage = Lead Moderator (spam policy and Twitch AutoMod levels stay Broadcaster); Roles manage = Broadcaster |
| Loyalty | Channel Points (Rewards; Redemptions), Economy (Currency; Store; Savings jars; Leaderboards), Games (Games; Live sessions), Giveaways (Active; History) | Mod / Mod |
| Music & Voice | Music (Now playing; Song requests; Settings), TTS (Live; Voices; Rules; Provider), Media Share (Queue; Settings) | Mod / Mod |
| Connect | Discord (Mod / Lead Mod; label is "Lead Moderator", never "Super Mod"), Webhooks (Bcast), Custom Events (Mod), Supporters (Mod read / Bcast; owns Ko-fi), Federation (Bcast), API & devices (Editor read / Bcast) | per page |
| Setup (pinned bottom, collapsed) | Integrations (the one home of every credential), Features, Settings (General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone; Billing in saas mode only) | Bcast; Settings read Mod |
| Outside sidebar | My data (profile menu, Everyone), Admin (profile menu and Ctrl+K, platform admins, 23 tabs, swaps the chrome) | |

`saas` mode is RESTRICTED: you may not earn money with NomNomzBot; that right is reserved to NoMercy Labs. Running it for yourself, friends and community is always free.

Viewer shell (separate from the operator shell): My channels (cards), and per channel Now playing, Leaderboards, Points and store, Games (first game shows the consent prompt), Me (TTS voice, pronouns, linked accounts, standing).

Counts (derivable): the broadcaster sees 29 sidebar rows, at most 32 with Setup open; 11 old pages became tabs; Deck and Gallery are new; Library replaced 4 pages.

**Pins.** Each role gets 8 default pins at the top of the sidebar, user-editable, stored on the account. Defaults — Broadcaster: Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music. Moderator: Home, Chat, People: Queue / Viewers / History, Music: Song requests, TTS, Deck. Lead Moderator: Moderator pins with People: Rules in place of TTS. Editor: Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat. Old saved pins are not carried over.

**Search (Ctrl+K).** One palette indexes every page and tab, every Deck button (runnable), every command/overlay/pipeline/script by name, every viewer on every platform, every reachable channel, and Admin pages for platform admins. It respects floors and never lists what the user cannot open.

### 3a. The participant rung (Rung 0)

A null `ManagementRole` renders the participant surface (`ParticipantNav`) gated by `CommunityStanding`; the base floors at `Everyone`, a sub/VIP unlocks more within it. Pages: My Channel, Now Playing (live queue, song requests `music:request:submit`), Leaderboards (own opt-in toggle), Points & Store, Games, Me (pronouns, activity summary, participation footprint). TARGET, not shipped: My Standing (name only, never a level number; permits; ban state), My Data (GDPR export/erasure, consent; re-homed from Setup, D4), Me's own TTS voice and linked-platforms sections. Unlocks (sub-only lane, higher limits) are decided on the page from standing, never by hiding the page. On SaaS a viewer signs in free and the rung spans every channel they participate in (D4).

**Effective-level surfacing.** A VIP out of the box clears only Quotes (`quotes:read/write` at `Vip`). When a broadcaster lowers a management action to the caller's standing (for example `timers:read` to `Vip`), that page surfaces. The rung fork is on the caller's effective held capabilities: management rung when the caller can reach at least one management page, else participant rung. Real `ManagementRole` holders are unchanged.

### 4. Profile menu

Identity (avatar, name, active channel, role badge); My data (Everyone); Linked accounts (Twitch, Kick, YouTube, X); Switch to Admin (only with a Plane-C role); Theme (light/dark/system; accent stays dynamic); Language (runtime switch, also in onboarding); Exit impersonation (only while impersonating); Log out (`TokenVault.clear`); Sign out on all devices. The newer plan wins over the S080 contents.

### 5. Settings

Tabbed Setup page, read Moderator, manage Broadcaster. Tabs: General (command prefix, default language, timezone), Language & fonts (owner 2026-09-08: font per language), Notifications, Bot behavior (one voice per channel), Privacy, Danger zone (disconnect bot, replay events, delete and restore), Billing (saas only, RESTRICTED as above). Proposal, not settled: per-tab control lists; old tabs map to new ones as slice S-IA-SETUP decides. Integrations is a Setup page, not a Settings tab (`integrations-oauth.md`); Roles moved to People.

### 6. Admin area (Plane C)

Nested graph via Switch to Admin; backed by `AdminHub` (`/hubs/admin`) and the platform-IAM endpoints; swaps the shell chrome; back via "Exit Admin". Pages: Tenants (read `platform-analyst`), Tenant detail (`platform-super-admin`: suspend/resume, break-glass into the channel shell, audited with justification via `IPlatformIamService.AuthorizePlatformAsync`), Feature flags, Billing (`platform-super-admin`), IAM principals, IAM roles, Audit log (`platform-iam-admin`), Platform analytics (`platform-analyst`). Every admin mutation authorizes and audits in one call. Self-host never reaches this graph.

### 7. Role-gated visibility (Plane B)

Resolve the caller's effective access once per active channel and gate nav and actions off the capabilities it grants, not off the raw `ManagementRole`.
- **Effective, not default.** Effective level = `clamp(override ?? default, floor, Broadcaster)` (`roles-permissions.md` section 4). A caller holds a page/action when their level clears it or a direct permit grants it. With no override the defaults are the effective levels.
- **Pages hide, actions disable.** A sidebar item renders only if the caller holds its read capability. Inside a page, mutating controls are disabled with a reason tooltip ("Requires Editor"), never hidden. A page can carry several action keys at different floors (Quotes: `quotes:write` at Vip, `quotes:delete` at Moderator).
- **Source of truth:** the resolved held-capability set from the unfloored `/effective/me` self-introspection. The frontend never fetches the override table (`roles:read`, Moderator+). The backend re-checks every write; the gate is UX, not the boundary.
- **Break-glass admins** operate at an effective Broadcaster floor; the channel chip shows a "platform access" marker.

### 8. Owner decisions that bind the layout

The 2026-09-08, 2026-10-10, 2026-06-23 and 2026-10-11 quotes that set this layout are in `owner-words.md` (navigation organization, Shield toggle in chat, tabbed TTS page, scripts open straight in the editor, "EVERYTHING must update live and fast", Lead Moderator naming, moderator floors, risky items, V0 no-compat, S-IA-SPEC clearance). Settled rules: one shell gated by role; hide a page below its read floor, disable an action with a reason below its manage floor; feature pages carry no wire-up controls; persona order is streamer, then moderator of many channels, then viewer; a consequence is shown before saving (blast radius).

### 9. The Deck

The Deck (Live page) puts everything on stream one tap away. A button is a generic primitive bound to one action of the existing catalogue; no bespoke button types. It can: run a pipeline (covers every multi-step shenanigan), play a Library sound, speak TTS, test an event response, show/hide an overlay, send chat or an announcement, start a poll or prediction from a preset, raid / run an ad / place a marker / clip, set chat modes (emote-only, sub-only, slow, followers-only, Shield), switch an OBS scene / toggle a source / record, fire a VTube Studio hotkey, start a game or giveaway, pause/resume a timer, skip a song / pause music / clear TTS queue.

Rules: each button carries its own floor and is hidden above the viewer's role; editing needs Moderator; risky buttons (ban wave, raid, ad) ask for a second tap, raid and ad need Editor; a button shows live state from the event stream; layout stored per channel plus an optional private per-user layout (one small table in BOTH migration sets); no tile is the primary action, edit mode holds it. Shown in: Live Deck (full grid), Home Live (first 8), phone (full-screen grid), desktop pop-out for a second monitor (replaces a TV layout), Stream Deck plugin (`spec/stream-deck.md`, `POST /automation/v1/invoke`, no table beyond the layout), Ctrl+K. Status: no `deck` route in `dashboard/src/router/` (git grep 2026-12-13), so Deck stays open.

### 10. Who sees what

Ladder: Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster; a higher role holds everything below it; platform admin is a separate plane. Importance rank (from persona order, `benchmarks/dashboard-ia.md`, stream state), highest first:
- Broadcaster live: Chat, Deck, Home Live, Stream: Interactions, OBS, Music, People: Queue, TTS Live. Offline: Home Prep, Commands, Event Responses, Overlays, Pipelines, Library, Analytics, Integrations.
- Moderator: Chat (All my channels), People: Queue / Viewers / History, Song requests, TTS Live, Deck, Commands (read). Lead Moderator adds People: Rules and Discord. Editor: Commands, Event Responses, Overlays, Pipelines, Triggers & Timers, Library, Stream: Info & presets, Loyalty.
- Viewer: chat commands in the streamer's chat, public commands page, song requests, points and store, games, leaderboards, Me, My data.

**Home.** Streamer Live: health in the header (one word per platform, a red card only on a problem); attention inbox top left holding the one primary action, shrinking to "Nothing waits for you" when empty; top 8 Deck buttons; activity feed; chat as full-height right column (owner-approved fixes 2026-10-11). Streamer Prep: Stream info editor (same component as Stream), schedule, "Before you go live" checklist. Moderator: Mod home is not laid out in the paper; its content follows the Moderator ranking and a "Needs you" inbox. Viewer: one card per channel, the live one gets the primary Open.

**Viewer side.** Separate shell. Public pages needing no sign-in stay plain server HTML: `/c/<login>` commands page, song request page, leaderboard. A viewer never sees a moderator tool; a viewer who moderates elsewhere sees the operator shell for that channel only. The role-by-role differences follow the floors in section 3 (Viewer: own chat client, public commands list, own standing, points/store/games, request songs and pick TTS voice, My data).

### 11 to 13. Layout, platforms, migration

- Wide (840 dp and up): sidebar with groups and pins; viewer card in a side panel. Medium (600 to 839): icon rail; viewer card in a sheet. Phone (under 600): bottom bar with 4 role-pinned items plus More (sheet with full sidebar); Deck is a full-screen grid. No TV layout.
- Platforms: Chat and People have chips (Twitch, Kick, YouTube, X; "All" default). Stream Info & presets edits each connection with "All platforms". A platform-specific action is disabled with the reason ("Not on Kick"), never hidden. The viewer card shows the person on every linked platform.
- Migration: V0 (owner 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code"). New routes replace old ones outright: no alias map, no redirects, no saved-pin mapping (`scripts/check-no-compat.py` blocks it). Address shape `#/c/<login>/<page>[/<tab>]`. No user is logged out. Open: a test that every page and tab of section 3 opens at its new address (no such test found, git grep 2026-12-13). Empty states show the connect step inline; every create flow starts with "Start from a template" or "Start empty"; a new channel gets starter commands, event responses and a starter Deck. This spec, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` change in the same slice.

### 14. Conflicts settled and decisions

Decisions (the newer or owner source wins):
- Sidebar groups: the new groups with Build replace S072's list. Stream info is one editor component shown on Live Stream and Home Prep. Event Responses absorbs Alerts. Library (Sounds, Files) replaces Sound Clips and Assets. Ko-fi lives in Supporters; Webhooks stays generic. Twitch app credentials live only in Setup, Integrations. My Data floor is Everyone, in the profile menu. "Lead Moderator", not "Super Mod" (owner 2026-06-23). Templates: Gallery page plus "Start from a template" in every create flow. Profile menu: the newer plan. OBS connection lives in Integrations with the connect step inline on OBS.
- Commands manage floor Moderator for every command (`ActionDefinitionSeeder.cs:139`). Slice S-IA-MOD-FLOORS moves 35 server actions from Editor to Moderator (stream presets and schedule, title, category, tags, language, extensions, predictions, music settings, economy, bundles); connect wiring (webhooks, egress, integrations, API tokens, EventSub) and the risky four stay Editor. Open: slice not verified done.
- A page's view floor is the lowest read floor of its actions; its manage floor the lowest write floor; each control is disabled below its own action floor with the reason.
- People, Rules: manage floor Lead Moderator (`moderation:automod:write`, `moderation:shieldmode:write`, `spam:lockdown:manage`); the Editor edits (above Lead Moderator). The app gates Rules at Editor today; only the app gate changes, the server floor does not (S-IA-MOD-FLOORS / S-IA-GUARD, open).
- People, Roles: manage Broadcaster (`moderation:vip`, `moderation:moderator:write`); Lead Moderator and Editor read. Discord: manage Lead Moderator; Editor holds that set. Custom Events: manage Moderator (`customdata:write`). Supporters: Moderator reads (`supporters:read`), config writes Broadcaster.
- The sidebar has eight groups: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup (pinned bottom, collapsed). Admin and My data sit in the profile menu.

## vue-components

Stoney, 2026-10-13 (translated from Dutch): "Make sure everything is reusable, so that you do not keep making new components. That it is well thought out. And that all the pages that are in the mockup now are finished." And: "I hope that a tab view also simply becomes a component."
The building blocks are fixed before any page (foundation V13, V21, V22). The mockups (`.scratch/layout-mockups/`, the psychology check in `ui-page-drawings-2026-10-11.md` section 10) are the history; the code is the source for props.

### 1. Rules every component carries

| # | Rule |
|---|---|
| C1 | The window never scrolls; only a panel body scrolls (`frame.css`, V14). |
| C2 | One tab row per page, in the page header, never inside a panel. More than one screen of content becomes tabs. |
| C3 | One primary action per group; siblings outline or ghost. A solid red button only for the final confirm of a delete dialog; other harm is red words on a plain edge. |
| C4 | Panel tiers lead / default / quiet, each with card surface and edge; one lead panel per view. |
| C5 | Status is a dot plus words, never a tinted pill. Pink is the one primary action; red is harm. |
| C6 | Concentric radius: rows 12 in a panel of 20; popover rows 8. |
| C7 | A panel keeps its size in loading, empty and error states; a skeleton only after 150 ms. |
| C8 | A risky action shows its consequences first (blast list from the server); an undoable action shows its result in place with Undo. |
| C9 | Done goes to a toast. Broken goes to the error inbox in the frame and links to its fix. |
| C10 | Every user name opens the profile dialog, on every page. |
| C11 | Words come from the page's i18n file; every sentence maps to a stored field. A value with no source shows a dash with a reason, never a guess. A mockup control with no endpoint shows the designed empty state with its reason, never a fake. |
| C12 | Hit areas 24 / 32 / 44 px by density; the person's readability settings apply everywhere. |

### 2. Primitives and blocks

Primitives: shadcn-vue in `dashboard/src/components/ui/`, CLI output only. Beside them: TanStack Virtual (long lists), VueUse, Monaco (code editor). Guards (`structure.spec.ts`): CLI parts with English screen-reader labels are not shown by our code (`SheetContent`/`DialogContent` get `:show-close-button="false"` and a translated close button; `SidebarTrigger`, `BreadcrumbEllipsis`, `DialogScrollContent` are unused); the shadcn `Sidebar` turns into a sheet with an English title under 768 px, so the frame shows the sidebar from 1024 px only (Stoney, 2026-12-09: "A mobile menu should not squeeze the page"), the icon rail from 600 to 1023, the bottom bar of 4 plus More under 600; the Google Fonts import the CLI adds to `main.css` is removed.

Our blocks live in `dashboard/src/components/layout/` (one file each; a page composes them and never restyles a primitive): `PageHeader`, `PageTabs` (value in route query `?view=`, so a link opens a tab and Back works), `BoardGrid`/`BoardCell` (12 columns), `ListDetail` (detail opens over the list on a phone), `PanelCard` (state ready/loading/empty/error), `RowGroup`, `SummaryRow`, `SettingRow`, `StatusBadge`, `StatTile`/`StatStrip` (no icons), `KeyValueList`, `FilterBar` (2-4 options segmented, more a select), `SearchField` (`/` focuses), `InlineFlow` (confirm/apply/run/note, Esc backs out), `ConfirmDialog` + `BlastList`, `FormDialog` (5 fields or fewer; 6 or more become an editor page), `ProfileDialog`, `TemplateField` + `HelperPanel`, `Countdown`, `ChartPanel` (a one-line takeaway above every chart). All listed files exist (`ls` 2026-12-13). Frame parts: `dashboard/src/layouts/` (`DashboardLayout`, `ViewerLayout`, `SiteLayout`, `PopoutLayout`). Composables in `dashboard/src/composables/` (`useOptimisticSave`, `useCurrentChannel`, `usePageView`, `useUndo`).

### 3. Pages and order

The page-to-route map is `dashboard/src/router/` plus the `page-map` section below; route names are `dashboard-<slug>` from the view folder (`dashboard-home`, `dashboard-admin-channels`), and the sidebar shows an entry only when its route name exists. Each page is one slice: its view, `api/<slug>.ts`, `i18n/` words, tests, and a live signed-in check against the local bot. Order: primitives through the CLI, building blocks with behavior tests, `DashboardLayout`, then pages stream-facing first (home, chat, stream, tts, music, people, commands, then the rest).

## vue-foundation

The dashboard is Vue (owner decision 2026-10-13, words in `owner-words.md`). The HTML mockups stop here: what they decided lives in the components (V13, V21, V22). The contract is `server/openapi/v1.json` (4 SignalR hubs: dashboard, overlay, obs, admin; the dashboard uses dashboard and admin). The decisions table was signed by Stoney.

### 2. The decisions

| # | Area | Decision (source) |
|---|---|---|
| V1 | Framework | Vue 3 + TypeScript strict + Vite; same Vue as the widgets. |
| V2 | Folder | `dashboard/` at the repo root; the server serves it. |
| V3 | API calls | Types generated from `v1.json` (`openapi-typescript`), one typed `openapi-fetch` client; nobody writes a URL or DTO by hand. `npm run gen:api`; CI fails on drift. |
| V4 | One query file per area | `dashboard/src/api/<area>.ts`; pages never call the client directly (lint rule). |
| V5 | JWT bearer declared in the OpenAPI document; every operation has a tag (test). |
| V6 | Speed engine | TanStack Query holds all server data; cache first, refresh in the background. |
| V7 | Optimistic saves | The screen changes at once; on error roll back and show it (`useOptimisticSave`). |
| V8 | Live updates | `@microsoft/signalr`, one connection per hub; a hub event writes straight into the query cache. |
| V9 | Prefetch on hover | Sidebar and summary rows load page code and data. |
| V10 | Code split | One chunk per page; the shell loads first. |
| V11 | Long lists | TanStack Virtual for chat, people, history, logs. |
| V12 | Components | shadcn-vue + Tailwind 4; tokens from one CSS file. |
| V13 | Our components | Built once from the mockup patterns (see vue-components). |
| V14 | Page layout | Overview with summary rows; a click opens the detail; advanced goes deeper. One view = one screen; the page never scrolls (owner 2026-10-13, "Too much on one page"). |
| V15 | Routing | Vue Router, history mode; the server sends `index.html` for unknown dashboard paths. |
| V16 | Auth | Access token in memory only; refresh token in the httpOnly cookie; `client=web`; OAuth returns in the fragment. No token in localStorage. |
| V17 | Translations | vue-i18n, one language file loaded at a time, en and nl; no text in code. |
| V18 | State | Pinia for UI state only (open panels, chosen channel, readability). |
| V19 | Desktop | A native webview window around the same web app (no CEF); Tauri or Photino.NET chosen when the web app is complete. Not started. |
| V20 | Three areas, one app | Site (`/`, public, prerendered), Viewer (`/me/...`, phone first), Dashboard (`/app/...`, desktop first, dense). Shared sign-in, API layer, `components/ui`, tokens and translations; never each other's views. A streamer or moderator lands in `/app`, a viewer in `/me`. Server-HTML pages (voice listener, overlays, widgets) stay server pages. (Owner 2026-10-13: "we have to have a main website and a user optimized view".) |
| V21 | Type roles | shadcn new-york-v4 sizes: card title 16 semibold; section label, form label, item title 14 medium; description 14 normal muted; page title 20; 12 only for badges, counts, captions, table headers. Title and description differ by weight and color, not size. |
| V22 | Grouped lists | Items in one group sit on the muted surface with a 1 px divider (foreground at 10%); the group is part of its card; two inputs that set one thing are one field with one label. |
| V23 | Page map first | A script-built map puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view, one level (section page-map; `scripts/check-page-map.py`). |
| V24 | Folder layout | Fixed up front, below. Owner 2026-10-13: no swapping, renaming and moving later. |
| V25 | Connect to any bot | Every client connects to every bot it can reach (local, home network, SaaS): saved bots plus one active; the API client takes its base address from the active bot (`dashboard/src/stores/connections.ts`). A typed address is cleaned (trim, no trailing `/`, `http://` when no scheme) and checked with `GET /api/v1/system/status`. Sign-in options from `GET /api/v1/auth/providers` (OAuth redirect or device code). Session storage sits behind one seam in `api/session/`: HttpOnly cookie on web, OS keychain in the native shell. mDNS discovery (`_nomnomz._tcp`) is native only. An https page cannot reach an http bot (mixed content); say so in plain words. Status: `dashboard/src/api/session/` not found (`ls` 2026-12-13), native keychain open. |

### 2a. Folder layout (V24)

One name runs through every layer: area and page slug. Route `/app/tts`, folder `views/dashboard/tts/`, query file `api/tts.ts`, keys `dashboard.tts.*`. Areas are `site`, `viewer`, `dashboard`; sign-in is `views/site/login/`. The tree is `dashboard/src/` itself (`router/` per-area route files with one lazy import per view; `layouts/`; `views/<area>/<slug>/` with the page, `route.ts`, `i18n/en.json nl.json`, `components/`, `__tests__/`; `components/{ui,layout,shared}`; `api/` with `client.ts`, `queryClient.ts`, `auth.ts`, generated `schema.d.ts`; `realtime/`; `stores/`; `composables/`; `i18n/`; `styles/`; `lib/`). Placement rules:
- A file lives with the one page that uses it; on a second user it moves to `components/shared/` (the only planned move).
- No `utils`, `helpers` or `misc`; `lib/utils.ts` is shadcn's fixed name for `cn()`; `structure.spec.ts` fails on a new one or a second export. Plain shared functions get a topic file (`time.ts`, `number.ts`).
- Each page owns its route constant (`route.ts`) and its words (`i18n/`, loaded with `loadPage`); a word used by two or more areas moves to `common.*`. Code names a route through its constant, never a string.
- Generated folders (`components/ui/`, `api/schema.d.ts`) are never edited by hand. A new top-level folder in `src/` needs a row in this section first.

### 3. Speed budgets (a test fails when one is broken)

Shell JS 200 KB gzip; one page chunk 100 KB gzip; click to visible change 100 ms; page already cached 100 ms to full content; new page first paint 300 ms (skeleton only after 150 ms); dev hot reload 1 s; dev cold start 5 s. Open: no Playwright speed test or size check found (see DS10).

### 4. Gates carried from the mockups

Playwright tests on every route: affordance (everything pressable looks pressable), work (every control does something), hover, fit (no view scrolls), axe accessibility. Only the fit specs exist (see DS10); the rest is open.

### 5. Order of work and traps

Steps 1 to 6 (OpenAPI auth, scaffold, shell, translations, shared components, page map) are built: `dashboard/src/` holds all of them. Open: step 8, the desktop shell (V19). Traps found so far: every `shadcn-vue add` puts a Google Fonts import back into `main.css` (remove it; guard `structure.spec.ts`); a `Select` item list needs a `SelectGroup`; sign-in from a plain-http LAN address has no secure context, so use the device code flow; the Vite dev server forwards the API with `xfwd`. Pages are one slice each, stream-facing first; Stoney walks each page in the running app and fixes go into the component. For a dashboard on another origin than its bot (V25), OAuth may return to an allow-listed client origin (`Cors:Origins`) and the refresh cookie is `SameSite=None; Secure` only for such an origin.

### 6. Client contract and first-run gate

- **Direct connect.** The dashboard talks REST (v1) and SignalR straight to the bot that served it; no broker, so self-host needs no NoMercy infrastructure.
- **One typed client.** Screens call the backend only through `dashboard/src/api/*` and `dashboard/src/realtime/*`. Route guards: `dashboard/src/router/accessGuard.ts`, `rungGuard.ts`. i18n is `en` + `nl`, no hardcoded string, no reload on language switch. Public pages (overlays, song request, OAuth landing) are served by the API host, not the dashboard shell.
- **First-run gate.** The app asks the anonymous `GET /api/v1/system/status` (`SystemStatus { onboardingComplete, checks }`); `onboardingComplete == false` sends the user to the setup wizard before sign-in. The wizard renders from `GET /api/v1/system/setup/wizard`, so a new backend step needs no client code. Anonymous in the first-run window: `PUT /system/setup/credentials/{provider}`, `POST /system/setup/credentials/twitch/use-shared`, `GET /system/setup/bot/oauth-url`, `GET /system/setup/bot/status`, `POST /system/setup/complete`. Client `dashboard/src/api/setup.ts`, `system.ts`; view `dashboard/src/views/site/setup/`.

## page-map

This file puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view and one level. It is the checklist for the page slices (decision V23). `scripts/check-page-map.py` proves the coverage; run it after every edit of this section.

### How to read it

- The feature is the bold page or tab name in a table of `FEATURES-BY-SIDEBAR.md`, copied word for word. Routes are the 16 of `dashboard/src/router/`.
- Level `overview` = first thing you see; `detail` = one click in (tab, panel, dialog); `advanced` = behind a section, nav row or "more options".
- The mockup column names the file in `.scratch/layout-mockups/` and the element; "nav row, view not drawn" means the mockup lists the name but draws no view.
- The endpoint column is the method and path from `server/openapi/v1.json` that feeds the view (a page needs more calls). "no endpoint" means `v1.json` has nothing; the page shows the designed empty state with its reason (C11), never a fake.
- A feature that fits no route is in "Not placed".

### /app (Home)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Home | dashboard/home, live and offline states | overview | `1-board.html` header, "Review queue", "Needs attention", "Quick actions", "Ready for the next stream" | `GET /api/v{version}/dashboard/{channelId}/stats` |

### /app/chat (Chat)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Chat | dashboard/chat, One channel / All my channels | overview | `3-live-split.html` tabs "One channel" and "All my channels", "Chat modes", "Mod tools" | `GET /api/v{version}/channels/{channelId}/chat/messages` |

### /app/stream (Stream)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Stream | dashboard/stream, Stream info / Run the stream / History | overview | `10-stream.html` tabs "Stream info", "Run the stream", "History", "Ad breaks", "Stream markers" | `GET /api/v{version}/channels/{channelId}/stream` |

### /app/analytics (Analytics)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Analytics | dashboard/analytics, Overview and six more tabs | overview | `11-analytics.html` tabs "Overview", "Cause and effect", "What chat likes", "One stream", "Streams", "Chat", "Community" | `GET /api/v{version}/channels/{channelId}/analytics/channel/summary` |

### /app/commands (Commands)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Commands | dashboard/commands, Custom / Built-in | overview | `2-list-detail.html` list, "Response", "Who and where", "More options: cooldown" | `GET /api/v{version}/channels/{channelId}/commands` |

### /app/pipelines/:id (Pipelines)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Pipelines | dashboard/pipelines, Steps / Runs | detail | `5-workbench.html` "Starts from", "Step by step", "Test runs", "Last test run" | `GET /api/v{version}/channels/{channelId}/pipelines` |

### /app/scripts (Scripts)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Scripts | dashboard/scripts, All / On / Off / Failed | advanced | `13-scripts.html` "Scripts" list, "Open in editor", "Test", "Runs", "Console" | `GET /api/v{version}/code-scripts` |

### /app/overlays (Overlays)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Overlays | dashboard/overlays, All / On / Off / Has a problem | detail | `12-overlays.html` "Overlays" list, "Live preview", "Health", "Settings" | `GET /api/v{version}/channels/{channelId}/widgets` |

### /app/people (People)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Viewers | dashboard/people, All / Moderators / VIPs / Subscribers / Regulars / New | overview | `14-people.html` "Search people" list and the profile panel | `GET /api/v{version}/channels/{channelId}/community` |

### /app/music (Music)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Music | dashboard/music | overview | `15-music.html` "Now playing", "Request queue", "Request rules", "History" | `GET /api/v{version}/channels/{channelId}/music/now-playing` |

### /app/tts (TTS)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| TTS | dashboard/tts, Overview / Voices / Rules | overview | `16-tts.html` tabs "Overview", "Voices", "Rules", "Spoken history", "Word filter and pronunciation" | `GET /api/v{version}/channels/{channelId}/tts/config` |

### /app/settings (Settings)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Settings | dashboard/settings, Channel tab, section Bot basics | overview | `4-settings.html` tabs "Channel" and "This device", nav rows "Bot basics", "Bot personality", "Your data", "Channel management" | `GET /api/v{version}/channels/{channelId}/settings/basics` |
| Features | dashboard/settings, Channel tab, section Features | detail | `4-settings.html` nav row "Features" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/features` |
| Integrations | dashboard/settings, Channel tab, section Integrations | detail | `4-settings.html` nav row "Integrations" (nav row, view not drawn); `1-board.html` "Connections" shows the status | `GET /api/v{version}/channels/{channelId}/integrations` |
| Discord | dashboard/settings, Channel tab, section Discord | advanced | `4-settings.html` nav row "Discord" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/discord/connections` |
| Supporters | dashboard/settings, Channel tab, section Supporter sources | advanced | `4-settings.html` "Supporter sources", "Sources", "Last deliveries", "Test delivery" | `GET /api/v{version}/supporters/connections` |
| Federation | dashboard/settings, Channel tab, section Federation | advanced | `4-settings.html` nav row "Federation" (nav row, view not drawn) | `GET /api/v{version}/federation/peers` |
| API & devices | dashboard/settings, Channel tab, section API & devices | advanced | `4-settings.html` "API & devices", "Tokens and devices", "Pair a device" | `GET /api/v{version}/channels/{channelId}/automation/tokens` |
| Webhooks | dashboard/settings, Channel tab, section Webhooks | advanced | `4-settings.html` nav row "Webhooks" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/webhooks/inbound` |
| Custom Events | dashboard/settings, Channel tab, section Custom event feeds | advanced | `4-settings.html` nav row "Custom event feeds" (nav row, view not drawn) | `GET /api/v{version}/custom-data-sources` |

### /app/admin/channels (Platform Admin: Channels)

No feature of `FEATURES-BY-SIDEBAR.md` lives here; Platform Admin is outside the management sidebar. Mockup `6-table.html`.

### /setup (First-time setup)

No feature lives here; the wizard is outside the sidebar. Mockup `7-focus.html`. Its credentials belong to Integrations (placed on /app/settings).

### /me (Viewer home)

No feature lives here; the viewer shell is outside the sidebar. Mockup `8-viewer.html`.

### /app/catalogue (Component catalogue)

No feature lives here. Development builds only. Mockup `9-components.html`.

### Not placed

These features have no drawn page. Where a view folder already exists in `dashboard/src/views/dashboard/` (`ls` 2026-12-13) the reason says so. The proposed home is where the page builder puts it. Stoney decides.

| Feature | Reason | Proposed home | Endpoint |
|---|---|---|---|
| Deck | No mockup, no route, no view (git grep 2026-12-13). The button layout has no storage endpoint. | New route /app/deck; Home shows the top 8 | no endpoint |
| OBS | No mockup. View folder dashboard/obs exists. | New route /app/obs | `GET /api/v{version}/channels/{channelId}/obs/state` |
| VTube Studio | No mockup. View folder dashboard/vts exists. | New route /app/vtube-studio | `GET /api/v{version}/channels/{channelId}/vts/inventory` |
| Event Responses | No mockup. View folder dashboard/event-responses exists. | New route /app/event-responses | `GET /api/v{version}/channels/{channelId}/event-responses` |
| Triggers & Timers | No mockup. View folder dashboard/timers exists. | New route /app/triggers | `GET /api/v{version}/channels/{channelId}/timers` |
| Library | No mockup. View folder dashboard/sounds exists. | New route /app/library | `GET /api/v{version}/sound-clips` |
| Gallery | No mockup, no route, no view (only `index.html` lists it). | New route /app/gallery | `GET /api/v{version}/channels/{channelId}/platform-templates` |
| Overview | The People mockup has no overview tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/stats` |
| Queue | The People mockup has no queue tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/automod/queue` |
| History | The People mockup has no history tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/history` |
| Rules | The People mockup has no rules tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/rules` |
| Roles (with Individual permissions) | The People mockup has no roles tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/roles` |
| Channel Points | No mockup. View folder dashboard/channel-points exists. | New route /app/channel-points | `GET /api/v{version}/channels/{channelId}/rewards` |
| Economy | No mockup. View folder dashboard/economy exists. | New route /app/economy | `GET /api/v{version}/channels/{channelId}/economy/config` |
| Games | No mockup. View folder dashboard/games exists. | New route /app/games | `GET /api/v{version}/channels/{channelId}/games/sessions` |
| Giveaways | No mockup. View folder dashboard/giveaways exists. | New route /app/giveaways | `GET /api/v{version}/giveaways` |
| Media Share | No mockup. View folder dashboard/media-share exists. | New route /app/media-share | `GET /api/v{version}/media-share/queue` |

## community-dashboard

Spec for two read-only aggregation surfaces: the community/viewer surface (chatters, followers, subscribers, VIPs, moderators from real Twitch data, plus viewer detail folding analytics, standing, role and recent activity) and the dashboard home (live-stream summary, today's stats, recent activity, top viewers/earners, health signals). They own no schema, no domain events and no persisted writes; they compose read models owned by `twitch-helix.md`, `analytics.md` (M.1, M.7, M.8), `roles-permissions.md` (B.1, B.2), `event-store.md` (O.1), `economy.md` (L.1-L.3). The one action, activity replay, is presentation-only.

**Build status (git grep 2026-12-13).** Built: `IActivityReplayService` (`server/src/NomNomzBot.Application/Dashboard/Services/IActivityReplayService.cs`, impl `Infrastructure/Dashboard/Replay/ActivityReplayService.cs`), `POST api/v{version}/dashboard/{channelId}/activity/{eventId}/replay` (`DashboardController.cs:509-510`, gate `dashboard:replay` at Moderator, `ActionDefinitionSeeder.cs:439`), `GET .../dashboard/{channelId}/stats` and `/activity`, `CommunityController` list/profile/stats routes. Not found in `server/`: `ICommunityService`, `IDashboardService`, `DashboardSnapshotDto`, `CommunityMemberDto`, `ReplayActivityResultDto`; the typed service layer below is the target, still open.

### Binding conventions

`NomNomzBot.*`, file-scoped namespaces, `Nullable`, async all the way. Fallible operations return `Result<T>`; error codes reuse `BaseController.ResultResponse` plus Helix codes propagated unchanged (`missing_scope`, `no_token`, `rate_limited`, `not_found`). Tenant key `BroadcasterId` is `Guid`; Twitch ids are indexed string attributes, never keys. No new schema or PKs. Reads via repositories and `IApplicationDbContext`, no raw `DbContext` in controllers. Lists page via `PageRequestDto` → `PaginationParams` → `PagedList<T>`; live Helix lists page by Helix cursor (`PageSize` = Helix `first`, `After` cursor as page token, `TotalCount` from Helix where given, `-1` for chatters). Controllers: `[ApiVersion("1.0")]`, `[Authorize]`, `BaseController`. DI via typed interfaces (no MediatR); the single clock is `TimeProvider`, which sets the channel-local "today" boundary.

### Target design

- **`ICommunityService`** (`NomNomzBot.Application/Contracts/Community/`): `ListChattersAsync`, `ListFollowersAsync`, `ListSubscribersAsync` (propagates `missing_scope`, closes the old "subscriber count always 0" silent failure), `ListVipsAsync`, `ListModeratorsAsync`, `GetViewerAsync(broadcasterId, viewerUserId, recentActivityLimit = 25)` composing `IViewerAnalyticsService` + `ICommunityStandingService` + `IRoleResolver` + `IEventJournal`; `NOT_FOUND` when the viewer has no `ViewerProfile`. DTOs `CommunityMemberDto` (UserId?, TwitchUserId, Login, DisplayName, Standing, Role?, IsFollower, IsSubscriber), `CommunitySubscriberDto` (adds Tier, IsGift, GifterTwitchUserId), `ViewerDetailDto` (Profile, CommunityStanding, ManagementRole?, Access, RecentActivity).
- **`IDashboardService`** (`.../Contracts/Dashboard/`): `GetSnapshotAsync` (page-open payload), `GetSummaryAsync` (cheap header), `GetRecentActivityAsync` (channel-wide journal feed). DTOs `DashboardSnapshotDto` (LiveStream?, Today?, RecentActivity, TopViewers, TopEarners, HealthSignals, Degraded), `DashboardSummaryDto`, `LiveStreamSummaryDto`, `ActivityItemDto` (display-safe projection of `EventRecord`, never the raw `PayloadJson`), `DashboardHealthSignalDto` (derived from connection health and projection checkpoints; no new table), `DashboardSectionNote`.
- **Binding behavior.** No fake data, ever: every community list is live provider truth (target: Twitch + Kick + YouTube merged under one viewer identity; Twitch leg only today; Kick/YouTube fan-out is S-COMMUNITY-MULTIPLATFORM, open). A provider failure surfaces as an error code or a `Degraded` note, never a fabricated list. Enrichment is a left-join, never a gate: a Helix chatter with no local row still returns (standing `Everyone`, role null). The dashboard snapshot is best-effort per section (only a tenant/authorization fault fails the call), returning `200` with `Degraded` notes; the dedicated community list endpoints fail hard by code (`missing_scope` 403, `no_token` 409, `rate_limited` 429, `not_found` 404).
- **Activity replay (built).** Source: the activity row id is the journal `EventId`; `JournaledDomainEventReader` rebuilds the event. It re-runs the full event response (chat, TTS, overlay) through `IEventResponsePresenter.ReplayAsync`, then `IRenderedAlertReplayer` re-sends captured overlay alert payloads (skipped for TTS the replayed response queued itself). A gift bomb replays as its whole chain in order (`GiftBombChainResolver`). It never publishes the event, never calls a handler's `HandleAsync`, never reaches currency, loyalty, reward, counter, stats or hype-train services, and writes no activity or journal row. Result counts (`EventsReplayed`, `ChatMessagesSent`, `TtsQueued`, `OverlaysShown`, `WidgetsNotified`) are real work done; 0 is valid. Gate `dashboard:replay` at Moderator plus the `WriteExpensive` rate limit; `NOT_FOUND` when neither a stored event nor a captured alert exists.
- **Endpoints (target).** Community: `GET /chatters /followers /subscribers /vips /moderators /viewers/{viewerUserId}` under `channels/{channelId}/community`, action key `community:read`. Dashboard: `GET /`, `/summary`, `/activity`, `POST /activity/{eventId}/replay`, keys `dashboard:read` and `dashboard:replay`. All Moderator floor, Gate-1 (`[Authorize]` + tenant) then Gate-2 (`IActionAuthorizationService.AuthorizeActionAsync`); a broadcaster may raise a floor, not lower it below the seeded one. As built, `DashboardController` routes `api/v{version}/dashboard/{channelId}/...`.
- No pipeline actions, no domain events, no adapter pairs. DI: scoped `ICommunityService`, `IDashboardService` in `DependencyInjection.cs`; `IActivityReplayService` binds by the `I<X>Service` convention scan. Net new dependencies: zero.

## onboarding-setup

**Status:** Partly built. One setup API, several presentations (web wizard, headless CLI); this spec owns the API, not the UI.

**Build status (git grep 2026-12-13).** Built in `SystemController` (`server/src/NomNomzBot.Api/Controllers/V1/SystemController.cs`): `GET status` (line 109), `GET setup/wizard` (215), `GET setup/bot/oauth-url` (294), `GET setup/bot/status` (322), `PUT setup/credentials/{twitch,spotify,kick,discord,youtube}`, `POST setup/credentials/twitch/use-shared` (375), `POST setup/complete` (496). Not found in `server/`: `ISetupService`, `SetupStage`, `SetupStatusDto`, the routes `setup-status`, `setup/recommendation`, `setup/guidance`, `setup/basics`, `setup/bot-identity`, the events `SetupStepCompletedEvent` and `SetupCompletedEvent`, and the advance handlers. The wizard endpoint design replaced the stage machine below for the client; the stage design is kept as the open target for guidance level and basics.

### Decisions (binding)

- **Setup status is the single client entry-gate**: anonymous-readable, computed as the lowest unmet stage, with one persisted terminal marker (`DeploymentProfile.SetupCompletedAt`, null = incomplete, set once). No per-step state table. "Streamer connected", "bot connected", "basics configured" are derived from `Channels`, `IntegrationConnections` and `DeploymentProfile` at read time.
- Anonymous reads (status, recommendation); every mutating step needs the connected streamer principal (Broadcaster on their own channel, `setup:write`, non-grantable). First connect establishes that principal.
- **Adaptive guidance level:** explicit Simple vs Advanced, no silent default; Docker present pre-selects Advanced (`expert`), else Simple (`novice`). Stored as `DeploymentProfile.DefaultGuidanceLevel`, seeded into the live per-user `UserPreferences.GuidanceLevel`. Non-interactive setup falls back to Simple.
- **Deployment profile drives the DB recommendation** (self-host): Docker reachable → Postgres + Docker pre-selected, else SQLite. Host-capability probe is owned by `platform-conventions.md` section 3.3 and `scaling-qos.md` section 9.
- **Two-account bot model:** shared bot (default, free on SaaS) vs custom bot name (premium on SaaS via `IBillingTierService.AllowsCustomBotName`, always free on self-host). OAuth flows are owned by `identity-auth.md`; setup only sequences them and reports status.
- **SaaS instant value:** on streamer connect the bot joins chat and answers default built-ins (for example `!followage`) before any further config.
- **Stage order (fail-closed, monotonic):** `NeedsStreamerAuth` (first login on any provider from `ILoginProviderRegistry` creates the channel and its first connection) → `ConnectMorePlatforms` (non-blocking; skip advances; revisitable in Settings → Platforms) → `NeedsBotIdentity` → `NeedsBasics` → `ReadyToComplete` → `Complete` (terminal). Cannot complete without a connected streamer. Steps can be revisited until `Complete`.
- Schema deltas (apply to the living schema, both migration sets): `DeploymentProfile.SetupCompletedAt`; channel basics `BotPrefix` (1-8 chars, default `!`), `DefaultLanguage` (`en`|`nl`), `Timezone` (IANA, default `Etc/UTC`), referencing an existing `ChannelSettings` row if one owns them.
- Target endpoints on `SystemController` (`api/v{version}/system`): `GET setup-status` and `GET setup/recommendation` (anonymous), `PUT setup/guidance`, `PUT setup/basics`, `POST setup/bot-identity`, `POST setup/complete` (`setup:write`). Streamer/bot OAuth login and callback are owned by `identity-auth.md` (`AuthController`). No pipeline actions; no adapter pair; `AddSystemSetup` registers `ISetupService` (scoped) and two advance handlers for `ChannelOnboardedEvent` and `BotAccountAuthorizedEvent`.

## editor-ux-rules

Binding for every slice of the 2026-10-06 editor overhaul (`SHORTCOMINGS-EXECUTION-PLAN.md`, "OWNER REQUEST 2026-10-06"). A slice names the rule numbers it serves; its Done-when includes the rule's check. Goal: "CodePen goes VS Code" for streamers who are not programmers, with power-user depth. Check type: P = person walks through it, S = script or UI test.

**Evidence.** Read and confirmed: Nielsen's 10 heuristics (nngroup.com), Bret Victor "Learnable Programming" (worrydream.com), Doherty threshold 400 ms (lawsofux.com), the Sleak skill files. Cited from literature, NOT re-fetched (check before quoting): Hick 1952, Fitts 1954, Shneiderman 1983, Sweller 1988, Zeigarnik 1927, Hull 1932, Kivetz 2006, Cowan 2001 (use 4 chunks, not Miller 7), Jakob's law, Norman. Not checked: whether the current editors already meet any rule; the latency of the Wasm preview path.

**Tier 1: first minute and feedback loop**
1. Never a blank editor: a new script/pipeline shows 3 to 5 real starters plus "Start empty". (S) empty doc shows the picker, no focused empty textarea. (P) a running starter in 2 clicks.
2. Every starter and action card has a filled, runnable example that already does something visible. (S) run each starter against a test event, assert output.
3. Preview, validation and output refresh within 300 ms of the last keystroke or drag (debounce at most 150 ms); slower work shows progress within 100 ms. (S) p95 under 300 ms, fail above 400.
4. Edits, drags and toggles respond within 100 ms (pressed state, spinner or optimistic update). (S) p95 under 100 ms.
5. An error names the exact place and offers the fix: what failed plus what to do, line or node highlighted, one-click fix when one exists; no "Oops", no stack trace as the message. (S) 10 bad scripts and 10 broken pipelines each give a location and fix text.
6. Reversible: undo/redo everywhere (text, node moves, deletes, properties); "Test run" never posts to real chat unless the user picks "Run live"; delete shows an undo toast for anything restorable. (S) 20 mixed actions, undo 20, doc equals start; test mode makes zero outbound chat calls.
7. No silent loss: local autosave per change, warn on leaving with unsaved edits, an error never clears the editor, draft vs live always visible. (S) force a save error and reload, content restored.

**Tier 2: structure and learnability**
8. Plain words first ("When someone follows", "Say in chat"), API names behind a "show code" toggle. (S) lint labels against a banned-term list. (P) 4 of 5 non-coders name what each card does.
9. Every action card, trigger and variable has a plain description of at most 1 line (100 chars) on hover and in the picker, with a live sample value ("{user} = Stoney_Eagle"). (S) coverage per registered action/variable.
10. Pickers, not typing, for closed sets (users, rewards, sounds, scenes, commands, variables); `{` autocompletes variables; a typed value outside the set is flagged at once. (S) property schemas bound to a known entity use a picker component (`scripts/check-editor-inputs.py`).
11. Progressive disclosure, three layers on one document: (a) simple form/blocks, (b) pipeline graph, (c) full code editor with VS Code features. Advanced options under collapsed "More options". (S) default view of a new action shows at most 5 fields. (P) Ctrl+Shift+P and multi-cursor reachable.
12. Limit choices: add-node menu at most 7 grouped categories with search, each at most 7 items before scrolling, "Recent" and "Suggested next" on top; one primary action per toolbar group. (S) count items and filled-primary buttons.
13. Direct manipulation: drag to connect and reorder, click a node to edit in place; invalid connections refuse with a reason on hover before drop; the last test run's data shows on links. (S) UI test of a valid and an invalid drag.
14. Follow the flow: "Test" runs a sample event, each node lights up in order with input and output; a failing node stops the run and says why. (S) 5-node test gives 5 ordered status events with payloads.
15. Dangerous actions guarded in proportion: risk label on the card, destructive buttons demoted until the point of no return, confirm names the object ("Delete pipeline 'Raid welcome'"), mass-effect actions show blast radius before saving. (S) every dangerous action has a label and a named confirm.

**Tier 3: onboarding and motivation**
16. Goal-gradient setup checklist, not a tour: at most 4 steps with visible progress ("2 of 4"), pre-completed where honest, no blocking pop-over tour. (S) first-run state has at most 4 steps, a progress indicator, no blocking modal. (P) first working automation under 3 minutes with 5 new users.
17. Immediate first win: preview/test works with sample data before any account link or channel setup. (S) fresh account, no integrations, a starter's Test shows output.
18. Create by abstracting: type a literal, click a word to turn it into a variable; "make this reusable" for repeated nodes. (P) at most 2 clicks.
19. Contextual help: a "?" on every card opens a short in-place example; the docs link opens the single-topic page; empty states explain and offer the first action. (S) every card type has a help example id; every empty state has a primary action.

**Tier 4: interaction mechanics and consistency**
20. Targets at least 32 px desktop and 44 px touch, gaps at least 8 px, the action beside the thing it acts on; everything keyboard reachable; shortcuts in tooltips; the command palette lists every action. (S) hit boxes, a11y audit, palette entry per action.
21. VS Code keybindings in the code editor (Ctrl+S, F, Z, /), node-editor conventions (space-drag pan, scroll zoom, Delete removes), same component for the same job, only shadcn catalogue components, no hardcoded colors. (S) keybinding table test plus the design-system enforcement test (DS10).
22. Status always visible: a persistent line for saved/saving/error, draft/live, connected/disconnected, run state; no layout shift on state change. (S) screenshot diff, status element in every state.
23. Validation on blur or pause (squiggles after 300 to 500 ms; field errors on blur; inline immediately only for character limits and name clashes); errors keep the user's input. (S) no error until pause/blur, input intact after.
24. Cognitive load: the properties panel shows only the selected node; field groups of at most 5; long pipelines collapse into a named group; auto-layout; at most 1 accent-filled element in view. (S) at most 7 visible fields per panel, at most 1 accent-filled element per screen.
25. Action-first copy with numbers: verb + object buttons ("Save draft", "Test run"), no "simply", "just", "Oops", specific limits ("Max 500 characters"). (S) lint against the banned list (Get started, Submit, Oops, Please, simply, just), primary buttons verb-first.

**Two audiences.** Streamers are carried by rules 1, 2, 8, 9, 10, 13, 14, 16, 17 (default layer a or b). Power users by 11, 20, 21 (layer c must feel like VS Code, no capability removed by the simple layers). Never fork the document: one source, three views.

**Acceptance (one gate).** A single suite "editor-ux-gates" covering the S checks: timing (3, 4), starter runs (1, 2), error shape (5), undo (6), label lint (8, 25), description coverage (9), picker coverage (10), add-menu counts (12), a11y and targets (20), design-system enforcement (21). P checks run as a one-page 5-person walkthrough before each editor release. Open: no `editor-ux-gates` suite found in `dashboard/e2e/` (`ls` 2026-12-13); only `scripts/check-editor-inputs.py` covers rule 10.
