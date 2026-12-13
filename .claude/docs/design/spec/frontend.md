# Frontend: design system, information architecture, Vue app, onboarding, editor UX, community dashboard

Merged frontend specs. Each H2 is one former spec file; the old-name to section mapping is in design/README.md.

## design-system

**Status:** Implementable and built. The binding style guide for the NomNomzBot Vue dashboard (`dashboard/`).
A contributor never invents a color, radius, spacing, variant or component.

**Area:** tokens, theming, the component catalogue and the rules that make UI mechanical, not creative.
Code: `dashboard/src/styles/` (`shadcn.css` tokens, `main.css`, `readability.css`), `dashboard/src/components/ui/`
(shadcn-vue output, changed only through its CLI), `dashboard/src/components/layout/` (our own blocks).
Siblings: `frontend-vue-foundation.md` (stack, folders, type roles V21, grouped lists V22),
`frontend-vue-components.md` (component set), `frontend-design-system.catalogue.md` (closed component list),
`frontend-ia.md` (navigation).

**Sleak applies.** The design system says which token; the `sleak` skill says which element wins attention. Both are the design bar (D7). Load `sleak` before writing any UI.

---

### 0. Decisions (binding)

- **DS1 — shadcn/ui is the design source of truth.** Ported as shadcn-vue (Reka UI) with Tailwind 4. Its token contract, component set and variant/size/state model are used 1:1. Figma is not canonical. A Figma frame is a direction only: map every color, radius, spacing and size to the nearest token, never copy a Figma value.
- **DS2 — Style = new-york** (tighter padding, smaller radii, subtler shadows).
- **DS3 — Closed token contract, verbatim shadcn (Tailwind v4, OKLCH).** No token is added, renamed or dropped without editing this spec.
- **DS4 — Neutral base.** Static tokens are shadcn's published Neutral theme (achromatic), kept in `shadcn.css`, never hand-tuned except the contrast override in §1.2.
- **DS5 — The accent is dynamic and contextual.** It derives from one channel (Twitch chat) color, kept subtle, applied app-wide. Implementation: `dashboard/src/lib/accent.ts` (`accentTokens`, `applyAccent`). Default accent `#FF014F` until a channel color is known. Blends happen in gamma sRGB (port of the approved mockups' `accent.js`). Text on the accent is white (owner 2026-10-14); it turns black only where white falls under 3:1 (WCAG 1.4.11). The accent is pulled toward the text color until it reads at 4.5:1 on the background. `readableNameColor` lifts someone else's chat color until it reads on the page. Neutral `accent`/`accent-foreground` hover tokens stay neutral.
- **DS6 — Light + dark.** Same token names overridden per scheme. Runtime switch (System / Light / Dark), persisted.
- **DS7 — Variants are data.** Each component exposes shadcn's exact variant/size enums (CVA). No call-site conditionals for style.
- **DS8 — Closed catalogue, as-needed growth.** Names follow shadcn. A new component is added when a screen needs it, faithful to shadcn's spec. Two tiers: **Components** (shadcn 1:1, `components/ui/`) and **Patterns** (app composites in `components/layout/`, same token/variant rules).
- **DS9 — Icons are the designer's pack**, style Line (24x24, stroke 1.5, round caps), in `dashboard/src/assets/icons/`. No component hardcodes an icon path.
- **DS10 — Tests enforce what a check can decide** (§6). The rest is review.

---

### 1. Tokens — the contract

#### 1.1 The closed token set (verbatim shadcn, Tailwind v4 / OKLCH)

Every token exists in both `:root` (dark) and the light override.

| Group | Tokens | Role |
|---|---|---|
| Surface | `background` · `foreground` | app canvas + default text |
| Card | `card` · `card-foreground` | raised surfaces |
| Popover | `popover` · `popover-foreground` | overlays/menus |
| **Accent family (dynamic, DS5)** | `primary` · `primary-foreground` · `ring` | primary actions + focus ring |
| Secondary | `secondary` · `secondary-foreground` | secondary buttons/badges |
| Muted | `muted` · `muted-foreground` | subdued surfaces + hint text |
| Accent (hover) | `accent` · `accent-foreground` | hover/active surface (stays neutral) |
| Destructive | `destructive` · `destructive-foreground` | dangerous actions |
| Lines | `border` · `input` | dividers + field outlines |
| Charts | `chart-1` … `chart-5` | data-viz series |
| Syntax | `syntax-comment` · `syntax-keyword` · `syntax-string` · `syntax-number` · `syntax-type` · `syntax-function` · `syntax-tag` · `syntax-attribute` | code editor token colors |
| Sidebar | `sidebar` · `sidebar-foreground` · `sidebar-primary` · `sidebar-primary-foreground` · `sidebar-accent` · `sidebar-accent-foreground` · `sidebar-border` · `sidebar-ring` | left-nav shell |
| Radius | `radius` | base corner radius |

The accent family (`primary`, `primary-foreground`, `ring`, `sidebar-primary`, `sidebar-primary-foreground`, `sidebar-ring`) is set at runtime by `applyAccent`. Everything else is static neutral.

**Syntax tokens (code editor).** The code editor paints code with these tokens only; plain code is `card-foreground`. They are calm hues (chroma 0.13 or less in dark, 0.16 or less in light), never the accent, and each is at least 4.5:1 on `card`, comments included. `components/code-editor/monaco/syntax-scopes.ts` maps the TextMate scopes onto them; `syntax-scopes.spec.ts` fails when a token is missing from a theme.

| Token | Paints | Dark (`:root`) | Light (`:root.light`) |
|---|---|---|---|
| `syntax-comment` | comments | `oklch(0.72 0.02 250)` | `oklch(0.52 0.02 250)` |
| `syntax-keyword` | keywords, `this` | `oklch(0.78 0.1 300)` | `oklch(0.5 0.16 300)` |
| `syntax-string` | strings | `oklch(0.8 0.11 150)` | `oklch(0.5 0.12 150)` |
| `syntax-number` | numbers, `true`/`null` | `oklch(0.8 0.1 60)` | `oklch(0.53 0.13 55)` |
| `syntax-type` | types, classes | `oklch(0.8 0.08 190)` | `oklch(0.5 0.08 200)` |
| `syntax-function` | function names | `oklch(0.8 0.09 250)` | `oklch(0.5 0.13 255)` |
| `syntax-tag` | HTML and Vue tags | `oklch(0.76 0.1 20)` | `oklch(0.52 0.16 25)` |
| `syntax-attribute` | attributes, JSON keys, CSS properties | `oklch(0.84 0.09 95)` | `oklch(0.5 0.1 85)` |

#### 1.2 Contrast override (the only hand-set neutral)

Light `muted-foreground` is `oklch(0.5 0 0)`, not shadcn's `oklch(0.556 0 0)`. On the zebra row and `muted` fills, 0.556 gives about 4.4:1, under the WCAG AA 4.5:1 bar that axe enforces (owner 2026-10-12: "make sure everything passes the a11y quality bar").

#### 1.3 Radius, spacing, typography

- **Radius:** base `radius = 0.625rem`; `sm = radius-4px`, `md = radius-2px`, `lg = radius`, `xl = radius+4px` (shadcn v4 set). Nested rounded containers follow the Sleak concentric rule.
- **Spacing and type:** Tailwind's scales. Type roles are fixed in `frontend-vue-foundation.md` V21. No arbitrary pixel values in components.
- **Shell line:** the sidebar's top block and the page header are both 64px tall, so their bottom borders form one unbroken line. Anything added to either block fits inside that height or moves below it.

---

### 2. Theming and scheme switching

- The accent source is the **theme subject**: the signed-in user's channel color by default, the viewed broadcaster or viewer on their page. One subject app-wide at a time; a list of users does not theme per item. On leaving a subject page the accent reverts to the signed-in user.
- Fallback chain when a subject has no color: the signed-in user's color, then the default `#FF014F`.
- Neutral surfaces are never tinted.
- On subject change the accent colors crossfade; `prefers-reduced-motion` snaps instead. Foreground tokens snap rather than fade.
- Scheme: System by default, overridable to Light/Dark, persisted, applied at runtime without restart.

---

### 3. Component catalogue

- `components/ui/` holds shadcn-vue output, named as shadcn, changed only through its CLI. Each component mirrors shadcn's variants, sizes and states. `frontend-design-system.catalogue.md` is the closed list; this file does not repeat it.
- Components are stateless and token-driven: no data access, no query reads. Data in via props, events out via emits.
- Only shadcn's surface is exposed; no bonus props.
- **Pressable at rest** (owner 2026-10-12: "not everything is reflecting that it is a button or a link, this must be obvious to me"). Anything you can press shows it before hover: a pointer cursor and one cue: a solid fill at 3:1 or more, an edge at 3:1 or more (WCAG 1.4.11), or an underline. `Ghost` and `Link` text is full foreground tone with an underline; an icon-only `Ghost` gets the outline edge. `Outline`, `Input`, `Select`, `Switch` (off) and field edges use the `input` token, set so it reaches 3:1 on `background`, `card` and `muted` (dark `oklch(0.55 0 0)`, light `oklch(0.6 0 0)`); `border` stays for dividers. A list row hovers and takes the pointer only when pressing it selects or opens something; a card you can press carries a visible "Open ..." link or chevron. Gate: the affordance Playwright check (`frontend-vue-foundation.md` section 4).

#### Composition tiers

| Tier | Home | Knows about |
|---|---|---|
| Primitive | `components/ui/` | tokens only |
| Pattern | `components/layout/`, `components/shared/` | primitives + tokens |
| View | `views/<area>/<slug>/` | patterns + primitives + data (queries, stores) |

Primitives and patterns never touch data. Only views and their composables read server state (TanStack Query) or UI state (Pinia).

#### Responsive

Primitives carry no form-factor assumptions. Screens branch on Tailwind breakpoints and the `phone` variant (`max-width: 767px` with a coarse pointer), defined in `main.css`.

---

### 4. Icons

The designer's pack: 4 styles (Solid, Line, Duo, Sharp) of about 1,574 glyphs each, 24x24, stroke 1.5, round caps, kebab names (`user-add`, `calendar-trash`). Source zip: `.claude/docs/design/icons.zip`; the committed set is `dashboard/src/assets/icons/`.

- **Style = Line.** Switching style is one change in the icon registry, not at call sites.
- Icons tint with `currentColor`: `foreground` by default, `muted-foreground` for de-emphasis, `primary` only on active or selected affordances.
- Designer icons only. A gap is reported, not filled with an invented glyph.

---

### 5. Enforcement

Tests in `dashboard/src/__tests__/` and the Playwright gates in `dashboard/e2e/` enforce what a check can decide: structure rules (`structure.spec.ts`), the affordance, work, hover, fit and axe gates on every route. ESLint (with `eslint-rules/`) fails on missing translation keys and on text written in a template. Hierarchy, copy and spacing choices stay review rules.

---

### 6. Decisions (resolved)

- shadcn (new-york) is the design source of truth; Figma is not canonical (DS1, DS2).
- Closed OKLCH token contract, verbatim from shadcn (DS3, DS4).
- The accent is a pure function of the theme subject's channel color, subtle, app-wide, with a fallback chain (DS5, section 2).
- Light + dark with a runtime switch (DS6).
- Variants are data; the catalogue is closed with as-needed growth (DS7, DS8).
- Three tiers: primitive, pattern, view. Data only in the view tier.
- Designer icon pack, style Line (DS9).

## design-system-catalogue

The **closed, authoritative list** of shadcn components in the dashboard, referenced by
`frontend-design-system.md` §4. This file is the manifest: a component may exist in
`dashboard/src/components/ui/` only if it has a complete row here, and every row must be fully filled
(no blank variant/size/state/base cell) before the component is built (a review rule). The §4 table in the design-
system spec is a readable summary; **this file is the source of truth**.

**Conventions (per `frontend-design-system.md`):** one component = one file, named exactly as shadcn;
variants/sizes are shadcn's exact published set (new-york, version-pinned); the **base** is the
most-correct primitive (DS7); every component is token-driven, with its style resolved from variant, size
and state. `InteractionState` is the closed flag set in §4.2. In the Vue port the "Base" column names the
shadcn-vue / Reka UI primitive the component wraps.

---

### First batch (as-needed: covers setup · dashboard · commands · pipeline · community · moderation · rewards · timers · widgets · integrations · settings)

| Component | Base | Variants | Sizes | States | Notes |
|---|---|---|---|---|---|
| `Button` | Foundation | default · destructive · destructiveSecondary · outline · secondary · ghost · destructiveGhost · link | sm · default · lg · icon | default · hovered · focused (focus-visible) · pressed · disabled · loading | `loading` shows a spinner + disables; `icon` is square; `DestructiveSecondary` is the quiet destructive pill, `DestructiveGhost` the transparent destructive icon action |
| `Input` | Foundation (`BasicTextField`) | (single) | sm · default · lg | default · focused · disabled · invalid | `invalid` driven by the field, not internal validation |
| `Textarea` | Foundation (`BasicTextField`, multiline) | (single) | (single) | default · focused · disabled · invalid | min/max rows are params |
| `Label` | Foundation | (single) | (single) | default · disabled | pairs with a field id for a11y |
| `Checkbox` | M3-wrapped | (single) | (single) | unchecked · checked · focused · disabled | two-state (`checked: Boolean`) |
| `Switch` | Foundation | (single) | (single) | off · on · focused · disabled | pill track + sliding circular thumb via `toggleable`/`Role.Switch` — Foundation so it reads as shadcn, not Material |
| `RadioGroup` / `RadioItem` | M3-wrapped | (single) | (single) | unselected · selected · focused · disabled | group owns selection |
| `Select` | M3-wrapped (menu semantics) | (single) | (single) | closed · open · focused · disabled | single-select; trigger + content |
| `DropdownMenu` | M3-wrapped (menu semantics) | (single) | (single) | closed · open; item: default · hovered · focused · disabled | supports separators, checkable items |
| `Combobox` | Foundation (`Popover` + `Command`) | (single) | (single) | closed · open · focused | composite — no 1:1 shadcn primitive |
| `Dialog` | Foundation (`Dialog`) | (single) | (single) | open · closed | parts: Header/Title/Description/Content/Footer |
| `Sheet` | Foundation (`Popup`/`Dialog`) | side: top · right · bottom · left | (single) | open · closed | slide-in panel |
| `Popover` | Foundation (`Popup`) | (single) | (single) | open · closed | anchored overlay |
| `Tooltip` | Foundation (`Popup`) | (single) | (single) | shown · hidden | hover/focus triggered; delay param |
| `Card` | Foundation | (single) | (single) | default | parts: Header/Title/Description/Content/Footer |
| `Badge` | Foundation | default · secondary · destructive · outline | (single) | default · selected (selectable) | selectable state (`selected` + `onClick`) covers single-select chip rows in place of a Toggle |
| `Alert` | Foundation | default · destructive | (single) | default | parts: Icon/Title/Description |
| `Separator` | Foundation | orientation: horizontal · vertical | (single) | default | decorative by default |
| `Skeleton` | Foundation | (single) | (single) | default (animated shimmer) | placeholder while loading |
| `Avatar` | Foundation | (single) | sm · default · lg | image · fallback | fallback = initials when no image |
| `Progress` | Foundation | (single) | (single) | determinate | value 0–100; for indeterminate/loading use `Spinner` |
| `Spinner` | M3-wrapped | (single) | sm · default · lg | indeterminate | circular loading indicator (shadcn Spinner); replaces `CircularProgressIndicator` |
| `Tabs` | Foundation | (single) | (single) | tab: selected · unselected · focused · disabled | parts: List/Trigger/Content |
| `Table` | Foundation | (single) | (single) | row: default · hovered · selected | parts: Header/Body/Row/Head/Cell/Caption |
| `ScrollArea` | Foundation | orientation: vertical · horizontal · both | (single) | default | styled scrollbar |
| `Slider` | M3-wrapped | (single) | (single) | default · focused · disabled · dragging | single + range |
| `Toast` | Foundation (`Popup`) | default · destructive | (single) | enter · visible · exit | modeled on shadcn's Sonner; queue + auto-dismiss |
| `Stepper` | Foundation | orientation: horizontal · vertical | (single) | step: completed · current · upcoming | numbered/labeled steps + connector line; drives multi-step flows (e.g. setup wizard) |

**Build status:** all catalogue rows built in `dashboard/src/components/ui/`. The catalogue is closed.

---

### Patterns (app composites — second tier)

Composites built **from** the components above for recurring dashboard needs. Same folder, same token/variant/
state rules, no raw colour/`dp`; each is one file. They are not shadcn primitives and never substitute for a
catalogued component that exists. The 23 shipped:

| Pattern | Built from | Purpose |
|---|---|---|
| `AppSelectField` | `DropdownMenu` + field chrome | labelled single-select field for free-form menu content |
| `AppTextField` | Foundation `BasicTextField` + field chrome | labelled text field, single/multiline, with optional icon and inset action |
| `ColorField` | `AppTextField` + swatch | hex colour input with live swatch |
| `ConfirmDialog` | `Dialog` + `Button` | destructive-action confirmation (`message`, confirm/cancel) |
| `CopyButton` | `Button`(icon) + `Tooltip` | copy-to-clipboard with confirmation |
| `CopyLinkButton` | `CopyButton` | copy a URL (tokens/overlay links) |
| `EntityPickerField` | `AppTextField` + `DropdownMenu` | pick a server entity (pipeline, reward, …) by search |
| `FieldPair` | Foundation `Row`/`Column` | two related fields side by side, stacked on Compact, with an optional trailing action |
| `FileTree` | Foundation lazy list | multi-file project tree for the code/widget editor |
| `GlyphButton` | `Button`(icon) | icon-only button over `IconKey` (`imageVector`) |
| `InlineError` | `Text` + `destructive` token | persistent section-scoped load/preview failure, no auto-hide |
| `LimitedCreateAction` | `Button` + `ResourceUsage` | the one definition of "approaching a limit" (`LimitBanding`) for every limited-resource create action |
| `LinkedText` | Foundation text | inline links/mentions in prose |
| `ManageGate` | wrapper | disables (never hides) children below the manage floor with a reason tooltip |
| `MetricChart` | Foundation canvas | time-series chart for analytics tiles |
| `PageHeader` | text + `Button` slot | page title/description + primary action |
| `PipelineBindPicker` | `EntityPickerField` + `AppTextField` | bind one pipeline to a trigger, with inline create-and-bind |
| `ResizableSplit` | Foundation | draggable two-pane split (editor + preview) |
| `ResourcePickerField` | `AppTextField` + option list | backend-sourced rich picker (label, secondary text, image) for pipeline step resource fields |
| `RevealableSecretField` | `AppTextField` + `GlyphButton` | masked secret with reveal toggle |
| `SearchPickerField` | `AppTextField` + list | typeahead picker over a remote search |
| `ShieldModeToggle` | `Button` + `ManageGate` | the one Shield Mode control every moderation and chat surface renders |
| `TemplateHelpersDialog` | `Dialog` + `AppTextField` | "All helpers" link + dialog that inserts a template placeholder from the backend helper registry |

---

### Adding a component (the closed-growth rule)

A new component is added when a screen needs it (Rule of Three over speculative ports), by appending a
**fully-filled row** here and creating `dashboard/src/components/ui/<name>/` with its variant/size
definitions. Row parity between this file and the folder is a review rule; no tool checks it.

## ia

**Status:** Implementable. Build the dashboard shell from this directly. Sections 3 to 16 come from the
approved restructure paper `ui-restructure-research-2026-10-11.md` (owner clearance 2026-10-11). The
placement ledger `ui-placement-ledger-2026-10-11.md` and the wireframes `ui-page-drawings-2026-10-11.md`
back it.
**Subsystem:** The navigation *semantics* of the Vue dashboard: the groups, pages and tabs, the
floors, the pins, the Deck, the profile menu, the Settings surface and the unlockable platform **Admin**
area. Siblings: `frontend-vue-foundation.md` (stack, folders, routing), `frontend-vue-components.md`
(components), `frontend-design-system.md` (style). **Single-home rule:** routes live in
`dashboard/src/router/`. This spec names pages and tabs.

### Grounding & locked decisions (binding)

- **One app, two planes of navigation.** The same dashboard client serves both the per-channel **management
  dashboard** (Plane B) and — only when the connected principal holds a platform-IAM role — the
  cross-tenant **Admin** area (Plane C). One codebase, one design system, one query engine; the Admin
  area is a gated graph, not a second app. (Owner decision.)
- **Feature/Setup split, first-class pages.** Every backend-rich feature gets its own page; the sidebar
  groups them into labelled sections split into **daily-driver FEATURE workspaces** (the top, scrolling) and a
  pinned **SETUP** owner area (the bottom — configure-once). No feature is buried as an unlabeled tab inside
  another; **feature pages carry NO wire-up controls** — provider/credential setup lives in SETUP. (Owner decision.)
- **One shell, three rungs — role-gated, never role-forked.** The streamer, a delegated Mod/LeadModerator/Editor,
  and a role-less viewer all use the **same** shell; the resolved rung just selects the page set and which
  controls are live. A non-null `ManagementRole` (Plane B) gets the management rungs (nav items + actions
  show/hide/disable per role, §7); a **null** management role is the **PARTICIPANT rung (Rung 0)** — a real,
  non-empty viewer surface gated by Plane-A community standing (§3a), never a dead-end. There is no separate
  "managing someone else's channel" UI and no separate viewer app.
- **Sidebar = what you manage; profile menu = who you are + which backend + app prefs.** The sidebar is
  channel-scoped feature workspaces; the profile block holds identity, the connection switcher, My data, theme,
  language, and the Admin switch.
- **Plane A standing gates the participant rung; it never renders a management dashboard.** Community standing
  (`Everyone`…`Broadcaster`) decides the participant page set and viewer-facing actions only. The roles
  vocabulary is `roles-permissions.md` (canonical).

---

### 1. The three planes → three nav surfaces

| Plane | Vocabulary (`roles-permissions.md`) | Nav surface | Who |
|---|---|---|---|
| **A — Community** | `CommunityStanding`: `Everyone` `Subscriber` `Vip` `Artist` `Moderator` (sub tier = separate `SubTier` column, not enum values) | **none** (gates only) | viewers — read-only standing inferred from Twitch |
| **B — Management** | `ManagementRole`: `Moderator`(10) `LeadModerator`(20) `Editor`(30) `Broadcaster`(40) | **Main shell** (§2–§5) | the streamer + anyone they delegate a `ManagementRole` (or an active `PermitGrant`, or a Plane-C `tenant:access`) |
| **C — Platform IAM** | `IamRole`: `platform-super-admin` `platform-iam-admin` `platform-analyst` | **Admin area** (§6) | NoMercy Labs staff / service principals (SaaS only; self-host = `OwnerIsFullIamService` no-op) |

**Entry resolution (in the shell, after the first-run and sign-in gate in `frontend-vue-foundation.md` §6):**
1. The signed-in principal's **Plane-B `ManagementRole`** for the active channel decides which shell pages
   and actions are visible (§7). A SaaS admin with `tenant:access` enters a channel shell at an effective
   `Broadcaster` floor via break-glass (audited, §6).
2. If the principal additionally holds **any Plane-C `IamRole`**, the profile menu shows **"Switch to Admin"**
   (§4) which routes to the Admin graph (§6). Absent a Plane-C role the item does not render.

---

### 2. Shell layout

The main shell is one persistent frame around the content `RouterView` (`dashboard/src/router/`):

```
┌──────────────┬───────────────────────────────────────────────┐
│  Sidebar     │  Top bar: page title · active-channel chip ·   │
│  (grouped,   │           HubState dot · Ctrl+K search (3.6)  │
│  collapsible)├───────────────────────────────────────────────┤
│              │                                                │
│  §3 groups   │            content NavHost (the page)          │
│              │                                                │
│              │                                                │
│ ─ profile ── │                                                │
│  block (§4)  │                                                │
└──────────────┴───────────────────────────────────────────────┘
```

- **Sidebar** — grouped sections (§3), each a label + its items; collapsible to an icon rail (state persisted
  in app prefs). Built from the design-system primitives; icons from the `IconKey` pack (`frontend-design-system.md`).
- **Top bar** — current page title, the **active-channel chip**, the SignalR `HubState` indicator dot
  (`dashboard/src/realtime/hubStatus.ts`), and the Ctrl+K search (section 3.6). The chip is the **channel switcher**: it lists every
  channel the user can reach on this server (their own channels and the channels they moderate) and enters a
  moderated channel. Ctrl+K offers the same list.
- **Profile block** — pinned bottom-of-sidebar (`NavUser` pattern): avatar + name + role badge; opens the
  profile menu (§4).
- **Web only:** the dashboard is single-origin (it talks to the bot that served it), so there is no
  server picker. The channel switcher and the Admin switch work as described above.

---

### 3. Sidebar groups, pages and tabs (management rungs)

This section replaces the S072 group list (Home, Chat, Moderation, Loyalty, Music, Stream, Community,
Connect, Setup). The source is `ui-restructure-research-2026-10-11.md` sections 3 and 11. The placement
ledger `ui-placement-ledger-2026-10-11.md` gives the place of every feature. The wireframes are in
`ui-page-drawings-2026-10-11.md`.

This spec names pages and tabs. It does not name routes. Routes live in `dashboard/src/router/` (section 13).

#### 3.1 The rule that places every feature

Each feature goes to the group of the job the user does when they need it.

- **Live**: things you use while the stream runs, with chat open.
- **Build**: things you make once. The bot then runs them by itself.
- **People**: everything about a person in your chat: who they are, what they did, what they may do.
- **Loyalty**: what viewers earn and spend.
- **Music & Voice**: what plays and what speaks.
- **Connect**: other services that send things in or receive things out.
- **Setup**: things you set once for the whole channel.

A tie goes to the job that happens most often. Example: the OBS scene switch happens on every stream, so
OBS control is in Live. The OBS connection happens once, so it is in Setup, Integrations.

#### 3.2 Floors

"Read" is the lowest role that sees the page. "Manage" is the lowest role that changes it. The names are
the role names the user sees. Users never see numbered permission levels.

Floors are defaults, not the effective gate. Section 7 explains the effective gate.

Owner decisions that set floors (2026-10-11, verbatim):

- "moderators get granted the permission to manage stream and channel behaviors"
  Arc's reading: every page that shapes how the stream and the channel behave has a Moderator manage
  floor: Live (Stream, OBS, VTube Studio, editing the Deck), Build (all of it), Loyalty, and Music & Voice
  (the TTS Provider tab stays Editor). Setup, Connect, and People (Rules, role assignment) keep the floors
  in the tables below. A broadcaster can still raise any action for their channel (`ChannelActionOverride`,
  `ActionDefinitionSeeder.cs:131-132`).
- "we will leave the risky items to the channel manager and up"
  Arc's reading: the channel manager is the Editor role. Content labels, branded content, ads and raids
  stay at Editor. In the server these are `channel:ccl`, `channel:brandedcontent`, `live-ops:ads` and
  `live-ops:raids`. The Deck raid and ad buttons need Editor.

#### 3.3 The groups

##### Home (no group header)

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Home | Streamer: Prep (offline) and Live (on air); Moderator: Mod home; Viewer: My channels | Everyone | per card | One page, shaped by role and by stream state (section 10.3). |

##### Live

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Chat | One channel (Shield mode toggle in header); All my channels | Moderator | Moderator | "All my channels" was Multi-Chat. The Shield mode toggle sits in the header (owner 2026-09-08: "chat also needs a shield mode toggle for direct access."). Platform chips filter Twitch, Kick, YouTube and X. |
| Deck | Grid; Edit | Moderator | Moderator (each button has its own floor) | New page. Section 9. |
| Stream | Info & presets; Interactions; Schedule | Moderator | Moderator (content labels, branded content, ads, raids: Editor) | Info & presets: title, category, tags, per platform, with "All platforms". Interactions: polls, predictions, raids, ads, markers, clips, goals, hype train, charity, Guest Star. Schedule was its own page. |
| OBS | Live control; Advanced | Moderator | Moderator | Scenes, sources, recording, replay. The connection moves to Integrations. Without a connection, the page shows the connect step inline. |
| VTube Studio | Hotkeys; Expressions | Moderator | Moderator | The same inline-connect pattern. |
| Analytics | Stream; Chat; Growth | Moderator | read-only | |

##### Build

One place to make a command, an overlay or an action. This answers the owner ask of 2026-09-08 (section 8).

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Commands | Custom; Built-in | Moderator | Moderator | Built-in: the 36 built-in commands, each with its own floor. |
| Event Responses | by event type | Moderator | Moderator | Absorbs Alerts (Alerts absorbed). One page answers every stream event: follow, sub, raid, cheer, reward, donation. The ledger lists the event groups. |
| Triggers & Timers | Chat triggers; Voice triggers; Timers | Moderator | Moderator | Three small pages become three tabs. |
| Pipelines | List; Editor | Moderator | Moderator | |
| Scripts | the editor itself (no list page) | Moderator | Moderator | Opens straight into the code editor. The file list and the test helpers are inside it (owner 2026-09-08). The Outbound hosts panel in the editor lists the hosts a script may call (Editor). The server already lets a Moderator write scripts (`ActionDefinitionSeeder.cs:174-179`). |
| Overlays | Gallery; My overlays | Moderator | Moderator | Was Widgets. The 23 overlay kinds. Each overlay shows its OBS URL and a test button. |
| Library | Sounds; Files; Random responses; Quotes | Moderator | Moderator | Sounds was Sound Clips. Files was Assets. Random responses was Pick Lists. Every picker in Build can upload inline. |
| Gallery | Templates; Bundles; Import | Moderator | Moderator | Bundles moves here from Setup. Every create flow also offers "Start from a template". Import brings in legacy bot data and StreamElements; the StreamElements import is also a first-run step. |

##### People

One page (slice S-USER-HUB, built by S-IA-PEOPLE). The tabs are the old Community, Moderation and Roles pages.

| Tab | Read | Manage | Notes |
|---|---|---|---|
| Overview | Moderator | read-only | Standing of the chat, actions needed, active holds, mass-ban batches. |
| Queue | Moderator | Moderator | One queue for held messages, reports, appeals and unban requests. |
| Viewers | Moderator | Moderator | Was Community. The viewer card: identity on every linked platform, history, notes, points, roles, per-user settings (owner 2026-09-08). |
| History | Moderator | read-only | Every moderation action: by whom, on which platform. |
| Rules | Moderator | Lead Moderator | AutoMod, blocked terms, spam defense, mass-ban settings and opt-in. Spam policy and Twitch AutoMod levels stay Broadcaster. |
| Roles (with Individual permissions) | Moderator | Broadcaster (assigning Moderator and VIP is Broadcaster) | Moved from Setup. "Individual permissions" are the per-user overrides. |

##### Loyalty

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Channel Points | Rewards; Redemptions | Moderator | Moderator | Was Rewards. |
| Economy | Currency; Store; Savings jars; Leaderboards | Moderator | Moderator | |
| Games | Games; Live sessions | Moderator | Moderator | A game start is also a Deck button. |
| Giveaways | Active; History | Moderator | Moderator | |

##### Music & Voice

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Music | Now playing; Song requests; Settings | Moderator | Moderator | Song requests was its own page. |
| TTS | Live; Voices; Rules; Provider | Moderator | Moderator (Provider tab: Editor) | Owner 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type." |
| Media Share | Queue; Settings | Moderator | Moderator | |

##### Connect

| Page | Sections | Read | Manage | Notes |
|---|---|---|---|---|
| Discord | - | Moderator | Lead Moderator | The label "Super Mod" is wrong. Use "Lead Moderator". |
| Webhooks | - | Broadcaster | Broadcaster | Generic webhooks only. Ko-fi moves to Supporters. |
| Custom Events | - | Moderator | Moderator | |
| Supporters | - | Moderator | Broadcaster | Owns Ko-fi and the other supporter feeds. |
| Federation | - | Broadcaster | Broadcaster | A peer opens its peer detail. |
| API & devices | API tokens; Stream Deck pairing; device codes | Editor | Broadcaster | Was Automation. |

##### Setup (pinned to the bottom, collapsed)

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Integrations | - | Broadcaster | Broadcaster | The one home of every credential: Twitch app credentials (3 places become 1), the bot account, Spotify, OBS, VTube Studio, Discord, YouTube, Kick, the TTS providers. |
| Features | - | Broadcaster | Broadcaster | Per-channel feature toggles. |
| Settings | General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone | Moderator | Broadcaster | Billing is a seventh tab in saas mode only. `saas` mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. |

##### Outside the sidebar

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| My data | - | Everyone | Everyone | In the profile menu. Every viewer owns their data. |
| Admin | 23 tabs unchanged; entering swaps the whole chrome | Platform admin | Platform admin | In the profile menu and in Ctrl+K, for platform admins only. Section 6. |

##### Viewer shell (kept separate from the operator shell)

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| My channels | cards, one per channel | Everyone | - | |
| Now playing | per channel | Everyone | - | |
| Leaderboards | per channel | Everyone | - | |
| Points and store | per channel | Everyone | - | |
| Games | per channel | Everyone | - | The first game in a channel shows the consent prompt. |
| Me | TTS voice, pronouns, linked accounts, my standing; My data also in the profile menu | Everyone | - | |

#### 3.4 Counts

- The broadcaster sees 29 sidebar rows: Home 1, Live 6, Build 8, People 1 (its 6 tabs are not rows),
  Loyalty 4, Music & Voice 3, Connect 6. Setup adds 3 rows when expanded. The most is 32, instead of 45 plus Admin.
- 11 old pages become tabs: Multi-Chat, Schedule, Alerts, Chat Triggers, Voice Triggers, Timers, Sound
  Clips, Assets, Pick Lists, Quotes, Song Requests.
- My Data and Admin leave the sidebar. Bundles joins Gallery. The 4 Moderation routes and Community
  become People tabs. Roles joins People.
- 2 pages are new: Deck and Gallery. Library replaces 4 pages.

#### 3.5 Pins

Each role gets 8 default pins at the top of the sidebar. The user can change them. The choice is stored on
the account, so it follows the user to every device. Pins start from these defaults. The restructure does
not carry old saved pins over (section 13).

| Role | Default pins |
|---|---|
| Broadcaster | Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music |
| Moderator | Home, Chat, People: Queue, People: Viewers, People: History, Music: Song requests, TTS, Deck |
| Lead Moderator | The Moderator pins, with People: Rules in place of TTS |
| Editor | Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat |

#### 3.6 Search (Ctrl+K)

One palette indexes:

- every page and every tab;
- every Deck button (run it from the palette);
- every command, overlay, pipeline and script, by name;
- every viewer, by name, on every platform;
- every channel the user can reach (switch channel);
- the Admin pages, for platform admins.

The palette respects floors. It never lists what the user cannot open.

### 3a. The participant rung (Rung 0)

Section 3.3 (Viewer shell) names the viewer pages of the restructure: My channels, Now playing, Leaderboards,
Points and store, Games, Me. Section 10.4 gives the rules.

A **null** `ManagementRole` is not a dead-end: the same shell renders the **participant surface**, gated by
Plane-A `CommunityStanding` rather than a management role (`ParticipantNav`). The base surface floors at
`Everyone` (every signed-in viewer sees it); a sub/VIP unlocks MORE within it. The page set below is the
**target**. `ParticipantNav.pages` ships six entries today: **My Channel**, **Now Playing**, **Leaderboards**,
**Points & Store**, **Games**, **Me** (all floor `Everyone`). **My Standing** and **My Data** are TARGET pages
and do not ship yet; `Me` ships pronouns, activity summary and participation footprint, while its own-TTS-voice
and linked-platforms sections are TARGET. The page set:

| Participant page | Floor | Purpose |
|---|---|---|
| **My Channel** | Everyone | the caller's own profile/standing/activity + the channel's public summary |
| **Now Playing** | Everyone | live now-playing + queue; submit a song request (`music:request:submit`) |
| **Leaderboards** | Everyone | the channel's leaderboards (read) + the caller's own opt-in/opt-out toggle |
| **Points & Store** | Everyone | the caller's balance, the catalog (read + purchase), community jars, points transfers |
| **Games** | Everyone | the channel's games: read, play, and the caller's own play history |
| **Me** | Everyone | the caller's own data: pronouns, activity summary, participation footprint (shipped); **own TTS voice** (`tts.md` per-viewer voice) and **linked platforms** (`UserIdentity` rows — link/unlink Twitch/Kick/YouTube/X, `platform-identity.md`) are TARGET |
| **My Standing** (TARGET) | Everyone | the caller's `CommunityStanding` on this channel (name only, never a level number), active permits, ban/timeout state across the channels they participate in |
| **My Data** (TARGET) | Everyone | `MyData` — GDPR export / erasure request, consent records (`gdpr-crypto.md`); the shipped route sits in Setup today and is re-homed here (D4 — a viewer right, not a Moderator-floor page) |

On SaaS a viewer signs in **free** and this rung spans every channel on the instance they participate in (D4); on
self-host it is the same surface for the operator's own viewers.

Progressive unlocks (a sub-only lane, sub leaderboards, higher pending limits) are decided **on the page**
from the caller's standing — never by hiding the whole page.

**Effective-level surfacing (broadcaster-lowered pages).** The participant rung is the default for a caller
who holds **no** management-page capability — out of the box a VIP clears only Quotes (`quotes:read`/`quotes:write`
seed at `Vip`) and a sub clears no management page (every other §3 default floors at `Moderator`), so nothing
else leaks. When the broadcaster **lowers** a management page's action to a level the caller's standing clears
(e.g. drops `timers:read` to `Vip` — it seeds with a `Vip` floor), that caller now holds that page's read capability, so the page **surfaces to
them** and its read works — the lowering has a visible effect. The rung fork is therefore on the caller's **effective held-capabilities**, not on holding a
`ManagementRole`: the shell renders the management rung when the caller can reach **≥1** management page
(showing exactly the pages they hold), else the participant rung. A caller with a real `ManagementRole`
(Moderator+/Editor/Broadcaster) is unchanged — they hold every page at/below their level, exactly as today.

---

### 4. Profile menu

Opened from the profile block. Contents, top to bottom:

- **Identity** — avatar, display name, the active channel and the caller's role badge.
- **My data** — the GDPR export and erasure page. Floor: Everyone.
- **Linked accounts** — link and unlink Twitch, Kick, YouTube and X.
- **Switch to Admin** — *only if the principal holds any Plane-C `IamRole`*; routes to the Admin graph (§6).
- **Theme** — Light / Dark / System (the dynamic chat-color accent still derives per `frontend-design-system.md`
  §8; this toggles only the light/dark base).
- **Language** — runtime switch (`frontend-vue-foundation.md` §6, i18n). The same control also appears in onboarding.
- **Exit impersonation** — *only while an admin impersonates a user*; the only control that shows the admin
  identity during impersonation.
- **Log out** — clears the active-connection token (`TokenVault.clear`) and returns to the Connect/Setup gate.
- **Sign out on all devices** — ends every session of the user, on every device.

The newer plan wins over the S080 profile menu contents (conflict table, section 14).

---

### 5. Settings

`Settings` is a tabbed page in Setup. Read floor: Moderator. Manage floor: Broadcaster.

| Tab | Contents |
|---|---|
| General | Channel basics: command prefix, default language, timezone (`onboarding-setup.md`). |
| Language & fonts | The interface language and the font for each language (owner 2026-09-08: "the ui should have a font for each language..."). |
| Notifications | Notification choices for the signed-in user. |
| Bot behavior | How the bot speaks and acts. The bot uses one voice per channel. |
| Privacy | Privacy and data choices for the channel. |
| Danger zone | Disconnect the bot, replay events, delete and restore the channel. |
| Billing | A seventh tab, in saas mode only. `saas` mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. |

Proposal, not settled: the paper names the six tabs but does not list the controls of each tab. The old
tabs (Bot basics, Bot Account, Appearance, Account, Billing, Danger zone) map to the new tabs as the
S-IA-SETUP slice decides. The bot account connection moves to Integrations (Bot account).

Integrations is the one home of every credential (`integrations-oauth.md`). It is a Setup page, not a
Settings tab. Roles moved to People (section 3.3).

---

### 6. Admin area (Plane C)

A nested graph reached via profile-menu **Switch to Admin**, gated on a Plane-C `IamRole`. Backed by
`AdminHub` (`/hubs/admin`) and the platform-IAM endpoints (`roles-permissions.md` §3.7, `stream-admin.md` §3.2).
It is **not** in the channel sidebar; entering it swaps the shell to the admin chrome (a distinct nav set) and
back via "Exit Admin". Pages:

| Admin page | Route | Min `IamRole` | Purpose |
|---|---|---|---|
| **Tenants** | `Admin` (root) | `platform-analyst` (read) | list/search channels (tenants), status, plan, health |
| **Tenant detail** | `AdminTenant(tenantId)` | `platform-super-admin` to act | suspend/resume; **break-glass access** into the channel shell (writes `IamAuditLog` with justification, `IPlatformIamService.AuthorizePlatformAsync`) |
| **Feature flags** | `AdminFeatureFlags` | `platform-super-admin` | staged-rollout flags (`FeatureFlagAdministeredEvent`) |
| **Billing** | `AdminBilling` | `platform-super-admin` | platform billing/metering view (`monetization-billing.md`) |
| **IAM — principals** | `AdminIamPrincipals` | `platform-iam-admin` | employee/service principals; `CreatePrincipalAsync` |
| **IAM — roles** | `AdminIamRoles` | `platform-iam-admin` | role/permission assignment |
| **Audit log** | `AdminAuditLog` | `platform-iam-admin` (`audit:read`) | the `IamAuditLog` stream (every privileged action, incl. break-glass) |
| **Platform analytics** | `AdminAnalytics` | `platform-analyst` | cross-tenant metrics (`platform:analytics:read`) |

Every admin mutation flows through `IPlatformIamService.AuthorizePlatformAsync` (authorize **and** audit in
one call — no decision un-audited). Self-host builds never reach this graph (the no-op IAM adapter denies the
Plane-C gate, so "Switch to Admin" never appears).

---

### 7. Role-gated visibility (Plane B)

One rule, applied everywhere: **resolve the caller's effective access once per active channel; gate nav and
actions off the capabilities it grants — not off the raw `ManagementRole` alone.** The resolver folds the
three planes (community standing, management role, permits) AND the broadcaster's per-action overrides into
one answer, so a lowered action reaches the UI. Mechanics:

- **Effective, not default.** Every page/action floor in §3 is a **default**. The binding gate is the
  action's **effective** required level = `clamp(override ?? default, floor, Broadcaster)`
  (`roles-permissions.md` §4). A caller "holds" a page/action when their resolved level clears its effective
  level OR they hold a direct permit for it. Out of the box (no override) the defaults ARE the effective
  levels, so behaviour is identical to a pure `ManagementRole` gate until a broadcaster lowers something.
- **Page visibility** — a sidebar item renders only if the caller **holds** that page (its read capability,
  effective). A `Moderator` sees the full shell except the Broadcaster-floored Setup pages (Integrations,
  Features) and the Broadcaster-only Settings tabs; a `Moderator` SEES Discord (read floor Moderator)
  but cannot mutate it (manage floor LeadModerator). A role-less VIP normally holds **no** management page (→
  participant rung, §3a); if the broadcaster lowers a page's action to the VIP's standing, that page — and
  only that page — surfaces to them.
- **Action gating** — within a visible page, mutating controls are **disabled with a reason tooltip** (not
  hidden) when the caller does not hold that action's **effective** manage capability — so a Mod browsing
  Commands sees the list but the "New command" button is disabled ("Requires Editor"). A page may carry
  **several action keys at different floors**: e.g. Quotes gates add/edit on `quotes:write` (Vip by
  default) but delete on `quotes:delete` (Moderator, a moderation-grade floor), so a VIP who adds quotes
  still cannot delete. Visibility-hide for
  *pages*, disable-with-reason for *actions* — consistent, never silent.
- **Source of truth** — the gate reads the caller's **resolved held-capability set** for the active channel
  from the unfloored `/effective/me` self-introspection (the same envelope that already carries the caller's
  `effectiveLevel` and permit capabilities). It lists the action keys the caller clears **after** overrides,
  so the frontend never has to fetch — nor is it allowed to, that matrix is `roles:read`/Moderator+ — the
  channel-wide override table to gate a participant. The backend re-checks every write (the frontend gate is
  UX, never the security boundary — `roles-permissions.md` enforces server-side).
- **Break-glass admins** — a Plane-C principal who entered via `tenant:access` operates at an effective
  `Broadcaster` floor; the active-channel chip shows a "platform access" marker so the context is never
  ambiguous.

---

### 8. Owner decisions that bind this layout (verbatim)

Each sentence below is binding input. Each is on disk in `ui-restructure-research-2026-10-11.md` section 2.

- 2026-09-08: "there should be a beter organization in navigating, in the sense that all stream features and behaviors are in one place, administative features for the bots behavior from a users perspecitve close together and so on. i currently feel that there is too much juggeling required to find features related to getitng a new command working or adding a custom overlay with special actions and so on."
- 2026-09-08: "chat also needs a shield mode toggle for direct access."
- 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type."
- 2026-09-08: "the main code script edit page should not exist, this should directly be the code editor with the testing helpers inside the editor..."
- 2026-10-10: "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states".
- 2026-06-23: "Use the same terminology as twitch does please so lead moderator and not super moderator."
- 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors".
- 2026-10-11: "we will leave the risky items to the channel manager and up".
- 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code".
- 2026-10-11, clearance for S-IA-SPEC: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute".
  Arc's reading: the layout passed the check in `ui-page-drawings-2026-10-11.md` section 10, after three
  fixes to Home Live. The plan runs. Nothing is pushed until the owner is happy with how it runs.

Settled rules this spec keeps:

- One shell, gated by role. Never a separate app per role.
- Hide a page when the user is below its read floor. Disable an action, with the reason, when the user is
  below its manage floor.
- Feature pages carry no connection (wire-up) controls. Integrations owns connections.
- The profile menu holds identity, theme, language, My data and the switch into Admin.
- Persona order: streamer first, then a moderator of many channels, then the viewer.
- Users see role names, never numbers.
- A consequence is shown before saving (blast radius).

### 9. The Deck: everything on stream, one tap away

The owner asked that everything is "right in front of you when you need it the most or when you want to
create some shenanigans on stream with all of its features". The Deck is a new page in Live.

#### 9.1 What a button can do

A Deck button is a generic primitive. It binds to one action from the existing action catalogue. No feature
gets a bespoke button type.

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

#### 9.2 Rules

- Each button carries its own floor. A Moderator sees the buttons at or below their role. A button above
  their role is not shown.
- Editing the Deck needs Moderator (owner 2026-10-11).
- A button with a risky action (ban wave, raid, ad) asks for a second tap. Raid and ad buttons need Editor
  (owner 2026-10-11: "we will leave the risky items to the channel manager and up").
- A button shows its live state from the event stream (for example "Shield on", the current scene, the song
  playing).
- The layout is stored per channel, with an optional private layout per user. It needs one small table in
  BOTH migration sets (Postgres and SQLite).
- No tile on the grid is the primary action. Every tile is equal by design. Edit mode holds the primary.

#### 9.3 Where the Deck shows

- Live, Deck: the full grid.
- Home, Live layout: the first 8 buttons.
- Phone: a full-screen grid, one tap per action.
- Desktop: a pop-out window for the second monitor. It replaces a TV layout.
- Stream Deck: the plugin from `spec/stream-deck.md` shows the same Deck. It calls
  `POST /automation/v1/invoke` and reads key state from the event stream. No new server table is needed
  beyond the layout.
- Ctrl+K: every button by name.

### 10. Who sees what

#### 10.1 The ladder

Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster. A higher role holds
everything a lower management role holds. Platform admin is a separate plane (IAM), not a channel role.
Users see the names, never numbers.

#### 10.2 What each role uses most (importance rank, 1 is highest)

The rank comes from the owner persona order, the benchmark (`benchmarks/dashboard-ia.md`) and the stream
state (live or offline).

- **Broadcaster, live:** 1 Chat, 2 Deck, 3 Home Live layout (stream health, attention inbox), 4 Stream:
  Interactions, 5 OBS, 6 Music, 7 People: Queue, 8 TTS Live.
- **Broadcaster, offline:** 1 Home Prep layout, 2 Commands, 3 Event Responses, 4 Overlays, 5 Pipelines,
  6 Library, 7 Analytics, 8 Integrations.
- **Moderator:** 1 Chat (with "All my channels" for moderators of many channels), 2 People: Queue,
  3 People: Viewers, 4 People: History, 5 Song requests, 6 TTS Live, 7 Deck (moderator buttons),
  8 Commands (read, simple replies).
- **Lead Moderator:** the Moderator list, plus People: Rules and Discord
  settings.
- **Editor:** 1 Commands, 2 Event Responses, 3 Overlays, 4 Pipelines, 5 Triggers & Timers, 6 Library,
  7 Stream: Info & presets, 8 Loyalty pages.
- **Viewer:** 1 chat commands in the streamer's chat (the main viewer UI), 2 the public commands page,
  3 the song request page, 4 points and store, 5 games, 6 leaderboards, 7 Me (TTS voice, pronouns, linked
  accounts, my standing), 8 My data.
- **Platform admin:** the Admin plane (23 tabs), entered from the profile menu.

#### 10.3 Role homes (the Home page)

Home is one page. The role and the stream state shape it.

- **Streamer, Live (on air).** Stream health sits in the header, one word per platform. A red card shows
  only on a problem. The attention inbox is top left and holds the one primary action. When nothing waits,
  the inbox shrinks to one line, "Nothing waits for you", with no button. The top 8 Deck buttons and the
  activity feed follow. Chat is a full-height column on the right.
  (Owner-approved fixes to Home Live, 2026-10-11: health in the header, a red card only on a problem; the
  empty inbox shrinks to one line; chat is a full-height column.)
- **Streamer, Prep (offline).** The Stream info editor (the same component as Live, Stream), the schedule
  and the checklist "Before you go live".
- **Moderator, Mod home.** Arc's reading: the paper names the Mod home but gives no layout. The Moderator
  ranking in 10.2 and the "Needs you" inbox decide its content.
- **Viewer, My channels.** One card per channel. The live channel gets the primary Open. The others are outline.

#### 10.4 The viewer side

- The viewer shell stays separate from the operator shell: My channels (cards), and per channel Now
  playing, Leaderboards, Points and store, Games, Me.
- My data is in the viewer profile menu too.
- Public pages that need no sign-in stay plain HTML served by the server, not the dashboard app: the channel
  commands page (`/c/<login>`), the song request page, the leaderboard.
- A viewer never sees a moderator tool. A viewer who is also a moderator in another channel sees the
  operator shell for that channel only.

#### 10.5 Differences laid out

This is the paper matrix, cell by cell.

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

The cells follow the floor rule in section 16. Section 15 lists how the five contradictions resolve.

### 11. Layout per screen size

- Wide (840 dp and up): sidebar with groups and pins. The viewer card opens in a side panel, so chat stays
  visible.
- Medium (600 to 839 dp): an icon rail. The viewer card opens in a sheet.
- Phone (under 600 dp): a bottom bar with 4 role-pinned items and "More". "More" opens a sheet with the
  full sidebar. The Deck is a full-screen grid.
- No TV layout. The Deck pop-out covers the second monitor.

### 12. More than one platform

- Chat and People have platform chips: Twitch, Kick, YouTube, X. "All" is the default.
- Stream: Info & presets edits each platform connection, with "All platforms" to set one title everywhere.
- A platform-specific action is disabled with the reason ("Not on Kick"). It is never hidden.
- The viewer card shows the person on every linked platform.

### 13. Moving from today to the new layout

- V0 (owner 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code"). The
  new routes replace the previous ones outright. There is no alias map, no redirect of old addresses and
  no mapping of saved pins. `scripts/check-no-compat.py` blocks such code at commit.
- The new address shape is `#/c/<login>/<page>[/<tab>]`, so a link always opens the right channel.
- Saved pins and expanded groups start from the role defaults (section 3.5). They are not carried over.
- No user is logged out (standing rule: never log out for a schema or scope change).
- A test proves that every page and tab in section 3.3 opens at its new address.
- Empty states: a feature page that needs a connection shows the connect step inline. Integrations stays
  the one home of the settings. Every create flow starts with "Start from a template" or "Start empty".
  A new channel gets starter content: a few commands, event responses and a starter Deck.
- This spec, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` change in the same slice.

### 14. Conflicts this spec settles

The left side loses.

| Conflict | Settled as | Why |
|---|---|---|
| Slice S072's sidebar groups vs the owner's 2026-09-08 navigation sentence | The new groups (section 3), with Build | The owner sentence is newer and names the pain. This spec replaces the S072 group list. |
| S106 (stream info on its own page) vs the usability finding H1c (stream info on Home) | Both: one Stream Info editor component, shown on Live, Stream and on Home Prep | No second editor. Two entry points for two moments. |
| Alerts page vs Event Responses page | Event Responses absorbs Alerts | One page per job: answer an event. |
| Sound Clips vs Assets | Library with tabs Sounds and Files | Same read key, same users. |
| Ko-fi on Webhooks and Supporters | Supporters | Ko-fi is a supporter feed. Webhooks stays generic. |
| Twitch app credentials in 3 places | Setup, Integrations only | The settled rule: Integrations owns connections. |
| My Data floor Moderator | Everyone, in the profile menu | Every viewer owns their data. |
| "Super Mod" label | "Lead Moderator" | Owner 2026-06-23. |
| Stream presets inside a dialog on Home | Live, Stream: Info & presets | The same component on Home Prep. |
| Templates page vs create flows | Gallery page plus "Start from a template" in every create flow | Templates are found where you create. |
| S080 profile menu contents vs the newer plan | The newer plan: identity, theme, language, My data, Admin | The newer decision wins. |
| OBS connection on the OBS page | Integrations, with the connect step inline on OBS when not connected | Feature pages carry no wire-up controls. |
| Commands manage floor Moderator today | Moderator for every command | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". The server already has `commands:write` at Moderator (`ActionDefinitionSeeder.cs:139`). |
| 35 server actions sit at Editor (stream presets and schedule, title, category, tags, language, extensions, content labels, branded content, predictions, raids, ads, music settings, economy and bundles) | Moderator for the stream and channel behavior actions (slice S-IA-MOD-FLOORS) | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". Connect wiring (webhooks, egress, integrations, API tokens, EventSub) stays at Editor. Content labels, branded content, ads and raids stay at Editor: "we will leave the risky items to the channel manager and up". |

### 16. Decisions (resolved)

- The sidebar has eight groups: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup. Setup
  is pinned at the bottom and starts collapsed.
- Admin and My data sit in the profile menu, not in the sidebar.
- Feature pages carry no wire-up controls. Setup, Integrations owns every credential.
- One shell, three rungs: participant (3a), management, Admin. Role-gated, never role-forked.
- Stream live operations are Deck buttons and Live, Stream. Home Live shows the first 8 Deck buttons.
- This spec maps pages and tabs to groups, floors and purpose. Routes live in `dashboard/src/router/`.
- Arc's reading: a page's view floor is the lowest read floor of its actions. Its manage floor is the lowest write floor. Each control is disabled below its own action floor, with the reason. A higher rung holds everything a lower rung holds. No server floor changes.
- Arc's reading: People, Rules. The page manage floor is Lead Moderator (`moderation:automod:write`, `moderation:shieldmode:write`, `spam:lockdown:manage`). Spam policy and Twitch AutoMod levels stay Broadcaster. The Editor edits, because the ladder puts Editor above Lead Moderator. The app gates Rules at Editor today: slice S-IA-MOD-FLOORS / S-IA-GUARD fixes it.
- Arc's reading: People, Roles. The manage floor is Broadcaster. Assigning Moderator and VIP is Broadcaster (`moderation:vip`, `moderation:moderator:write`). Lead Moderator and Editor read.
- Arc's reading: Discord. The manage floor is Lead Moderator (config, role and opt-in writes). Moderator reads. Editor holds the Lead Moderator set.
- Arc's reading: Custom Events. The manage floor is Moderator (`customdata:write`). Supporters: Moderator reads (`supporters:read`), config writes stay Broadcaster.
- Arc's reading: the Rules floor does not move on the server. Only the app gate changes, from Editor to Lead Moderator, so the owner's line that Rules keep their floors holds.

## vue-components

Stoney, 2026-10-13 (translated from Dutch): "Make sure everything is reusable, so that you do not keep making
new components. That it is well thought out. And that all the pages that are in the mockup now are finished."
And: "I hope that a tab view also simply becomes a component."

This file fixes the building blocks before any page is built (foundation plan V13, V21, V22, step 3 and 5).
Sources: the 17 mockup files in `.scratch/layout-mockups/` (their frame rules in `base/frame.css` comments and
`index.html:45-59`), the psychology check (`ui-page-drawings-2026-10-11.md` section 10), the IA
(`spec/frontend-ia.md`) and the research (`ui-restructure-research-2026-10-11.md`).

### 1. Rules every component carries

| # | Rule | Source |
|---|---|---|
| C1 | The window never scrolls. Only a panel body scrolls. | `frame.css:1-2`, V14 |
| C2 | One tab row per page, in the page header, never inside a panel. More than one screen of content becomes tabs. | `frame.css:78`, `index.html:45-48` |
| C3 | One primary action per group. Siblings are outline or ghost. A solid red button only for the final confirm in a delete dialog; other harm is red words on a plain edge. | `frame.css:101-127, 338`, sleak |
| C4 | Panel tiers: lead, default, quiet. Every tier keeps its card surface and edge. One lead panel per view. | `frame.css:326-337` |
| C5 | Status is a dot plus words, never a tinted pill. Pink is the one primary action; red is harm. | `frame.css:335`, memory visual-weight |
| C6 | Concentric radius: rows 12 in a panel of 20; popover rows 8. | `frame.css:99` |
| C7 | A panel keeps its size in the loading, empty and error states. A skeleton shows only after 150 ms. | `9-components.html:188`, V-budget |
| C8 | A risky action shows its consequences before it runs (blast list from the server), and an undoable action shows its result in place with Undo. | `9-components.html:135`, `inline-flow.js:14-26` |
| C9 | Done goes to a toast. Broken goes to the error inbox in the frame and links to its fix. | `9-components.html:254`, foundation step 3 |
| C10 | Every user name opens the profile dialog, on every page. | `profile.js:2` |
| C11 | Words come from the page's i18n file; every sentence maps to a stored field. A value with no source shows a dash with a reason, never a guess. | memory plain-words, `8-viewer.html:66` |
| C12 | Hit areas 24 / 32 / 44 px by density; the person's readability settings apply everywhere. | `frame.css:286-298`, `readability.js:1` |

### 2. Primitives (shadcn-vue, `components/ui/`, CLI output only)

alert-dialog, avatar, badge, breadcrumb, button, button-group, card, chart (Unovis), checkbox, collapsible,
command, dialog, dropdown-menu, empty, field, input, input-group, item, kbd, label, popover, progress,
radio-group, scroll-area, select, separator, sheet, sidebar, skeleton, slider, sonner, spinner, switch, table,
tabs, textarea, toggle, toggle-group, tooltip. Libraries beside them: TanStack Virtual (long lists), VueUse
(timers, storage, keys), Monaco (code editor, memory code-editor-vscode-web-real-sdk).

Some CLI parts carry English screen-reader labels. Our code never shows them (guard: `structure.spec.ts`):
`SheetContent` and `DialogContent` get `:show-close-button="false"` and a translated close button;
`SidebarTrigger`, `BreadcrumbEllipsis` and `DialogScrollContent` are not used. The shadcn `Sidebar` turns into
a sheet with an English title under 768 px, so the frame shows the sidebar from 1024 px only (Stoney, 2026-12-09: "A mobile menu should not squeeze the
page"); below that it uses the icon rail (600 to 1023) and the bottom bar of 4 plus More (under 600).

### 3. Our building blocks (`components/layout/`)

One file each. A page composes these; it never restyles a primitive.

| Component | Built on | Props and slots | Mockup source | Used by |
|---|---|---|---|---|
| `PageHeader` | none | `title`, `crumb?`; slots `status`, `actions` (one primary), `meta`, `tabs` | `frame.css:69-76` | every page |
| `PageTabs` | Tabs | `tabs: {value, label}[]`; the value lives in the route query `?view=`, so a link opens a tab and Back works | `frame.css:79-84`, `10-stream.html:63` | stream, analytics, tts, commands, people, overlays, scripts, workbench, settings |
| `BoardGrid` / `BoardCell` | CSS grid | 12 columns; cell `span`, `rows` | `1-board.html:9` | home, music, tts, stream, analytics, viewer |
| `ListDetail` | none | slots `list`, `detail`, `aside?`; widths from tokens; on a phone the detail opens over the list | `2-list-detail.html:9` | commands, overlays, scripts, people, settings, admin |
| `PanelCard` (exists) | Card | add `state: ready / loading / empty / error`, `emptyText`, `onRetry`; slots `actions`, `footer` | `frame.css:89-97, 332` | every page |
| `RowGroup` (exists) | Item group | one muted group with 1 px dividers (V22) | `frame.css:100` | every list |
| `SummaryRow` (exists) | Item | `title`, `detail`, `pick`, `selected`; slots `lead`, `trail` | `frame.css:100-105` | every list |
| `SettingRow` | Item + Switch | `title`, `description`, `modelValue`; the whole row toggles | `9-components.html:243` | settings, stream labels, tts, music rules |
| `StatusBadge` | Badge | `tone: ok / warn / bad / live / off`, label | `frame.css:144-148, 335` | home, stream, overlays, scripts, admin, settings |
| `StatTile` / `StatStrip` | none | `label`, `value`, `context?`; no icons | `9-components.html:202` | home, stream, analytics, viewer |
| `KeyValueList` | dl | `items: {label, value}[]` | `frame.css:223` | stream, admin, overlays, scripts |
| `FilterBar` | ToggleGroup / Select | 2-4 options become a segmented control, more become a select; `search?` | `9-components.html:217` | people, admin, overlays, scripts, analytics, commands |
| `SearchField` | InputGroup | `modelValue`, placeholder key; `/` focuses it | `12-overlays.html` `#q` | every list |
| `InlineFlow` + `useInlineFlow` | Button | kinds `confirm / apply / run / note`; shows the result in place with Undo; Esc backs out | `inline-flow.js:14-26` | home, stream, settings, music, workbench, scripts |
| `ConfirmDialog` + `BlastList` | AlertDialog | `title`, `consequences[]` (from the blast-radius endpoint), `action` label; Cancel outline left, red button names the action | `9-components.html:135`, `frame.css:234` | every delete, raid, ban, regenerate, view-as |
| `FormDialog` | Dialog | 5 fields or fewer; 6 or more become an editor page | `9-components.html:169` | new command, new script, pair device, poll |
| `ProfileDialog` + `UserName` | Dialog + Tabs | one instance in the frame; `UserName` opens it by user id; tabs Overview / Chat / Activity / Moderation; footer actions | `profile.js:99-275` | chat, people, home, analytics, music |
| `TemplateField` + `HelperPanel` | Textarea + Command | `{` suggests template helpers; the panel inserts at the cursor | `2-list-detail.html:196-199` | commands, timers, event responses, pipelines |
| `CodeEditor` | Monaco | files, problems, console, runs | `12-overlays.html:413`, `13-scripts.html:374` | scripts, overlays |
| `VirtualList` | TanStack Virtual | rows by key, sticky at the bottom for chat | V11 | chat, people, history |
| `Countdown` | VueUse `useNow` | target time; shows mm:ss; emits at zero | `10-stream.html:352` | home ads, stream ads, timers |
| `ChartPanel` | Chart (Unovis) | line, area, bar, grouped bar; a one-line takeaway above every chart | `11-analytics.html:150-197` | analytics, stream |

Frame parts (`layouts/` and `components/layout/`): `DashboardLayout` (Sidebar with groups that fold, the open
page's group stays open; `ChannelSwitch`; `ProfileMenu` holding Admin and My data; `ShieldToggle` in every
dashboard header; `ErrorInbox`), `ViewerLayout` (viewer sidebar, channel chip), `FocusLayout` (no sidebar, for
the setup wizard). Source: `shell.js:5-6, 60-62, 170-196`.

Composables (`composables/`): `useOptimisticSave` (V7), `useCurrentChannel`, `usePageView` (the `?view=` tab
state used by `PageTabs`), `useUndo`.

### 4. The pages

| Route | View folder | Layout | Mockup | Tabs |
|---|---|---|---|---|
| `/app` | `dashboard/home` | board | `1-board.html` | none; live and offline states |
| `/app/chat` | `dashboard/chat` | live split | `3-live-split.html` | One channel / All my channels |
| `/app/stream` | `dashboard/stream` | board | `10-stream.html` | Stream info / Run the stream / History |
| `/app/analytics` | `dashboard/analytics` | board | `11-analytics.html` | Overview / Cause and effect / What chat likes / One stream / Streams / Chat / Community |
| `/app/commands` | `dashboard/commands` | list-detail | `2-list-detail.html` | Custom / Built-in |
| `/app/pipelines/:id` | `dashboard/pipelines` | workbench | `5-workbench.html` | Steps / Runs |
| `/app/scripts` | `dashboard/scripts` | list-detail | `13-scripts.html` | All / On / Off / Failed |
| `/app/overlays` | `dashboard/overlays` | list-detail | `12-overlays.html` | All / On / Off / Has a problem |
| `/app/people` | `dashboard/people` | list-detail | `14-people.html` | All / Moderators / VIPs / Subscribers / Regulars / New |
| `/app/music` | `dashboard/music` | board | `15-music.html` | none |
| `/app/tts` | `dashboard/tts` | board | `16-tts.html` | Overview / Voices / Rules |
| `/app/settings` | `dashboard/settings` | settings | `4-settings.html` | Channel / This device |
| `/app/admin/channels` | `dashboard/admin` | table | `6-table.html` | none |
| `/setup` | `site/setup` | focus | `7-focus.html` | none; steps |
| `/me` | `viewer/home` | board | `8-viewer.html` | none |
| `/app/catalog` | `dashboard/catalog` | none | `9-components.html` | development builds only |

Route names are `dashboard-<slug>` from the view folder (`dashboard-home`, `dashboard-chat`,
`dashboard-admin-channels`); the sidebar shows an entry only when its route name exists. Each page is one slice: its view, its `api/<slug>.ts` queries and mutations from the generated client, its
`i18n/` words, its tests, and a live check signed in against the local bot. A mockup control with no endpoint
is not built as a fake: it shows the designed empty or "not recorded" state with its reason (C11).

### 5. Order

1. Primitives through the CLI, then remove the Google Fonts import the CLI adds (guard: `structure.spec.ts`).
2. The building blocks of section 3, each with a behavior test, shown together on `/app/catalog`.
3. `DashboardLayout` with the sidebar from the page list, the channel switch, sign-in guard and the role landing.
4. The pages, stream-facing first: home, chat, stream, tts, music, people, commands, then the rest.

## vue-foundation

The dashboard is Vue (owner decision 2026-10-13, words in `owner-words.md`). The HTML mockups stop here: what they decided lives in the components (V13, V21, V22), and the rest is decided page by page in the Vue app.

### 1. Server facts the dashboard builds on

- `server/openapi/v1.json` is the contract: 883 operations, 4 SignalR hubs (dashboard, overlay, obs, admin). The dashboard uses the dashboard and admin hubs.
- 33 dashboard pages, 56 routes, 6 viewer pages. Translation keys: 6911 per language, en and nl.

### 2. The decisions

Each row is one decision. My recommendation is in the row. Stoney signs the whole table.

| # | Area | Decision | Why |
|---|---|---|---|
| V1 | Framework | Vue 3 + TypeScript (strict) + Vite. Same Vue version as the widgets. | One Vue in the repo. TypeScript catches contract breaks at build time. |
| V2 | Folder | New `dashboard/` folder at the repo root. The server serves it. | One dashboard code base. |
| V3 | API calls | Types are generated from `server/openapi/v1.json` (`openapi-typescript`). Calls go through one typed fetch client (`openapi-fetch`). Nobody writes a URL or a DTO by hand. | A server change regenerates the types. Every call that breaks shows as a build error. That is the "never rewrite 100 calls" guard. |
| V4 | API calls, one place | Each area has one query file (`dashboard/src/api/<area>.ts`). Pages never call the client directly. A lint rule blocks it. | When an endpoint changes, one file changes. |
| V5 | Backend step before V3 | Declare JWT bearer in the OpenAPI document. Add a test that every operation has a tag. | The spec must say the truth about auth. |
| V6 | Speed engine | TanStack Query for Vue holds all server data. Cache first: a page shows the last known data at once, then refreshes in the background. | Pages open instantly on the second visit. |
| V7 | Instant clicks | Every save is optimistic: the screen changes at once; on an error it rolls back and shows the error. | A click reacts before the server answers. |
| V8 | Live updates | The official `@microsoft/signalr` client. One connection per hub. A hub event writes straight into the query cache. | Live data shows without a refetch. The hand-written Kotlin protocol is not needed in a browser. |
| V9 | Prefetch | Hovering a sidebar row or a summary row loads that page's code and data. | The next page is ready before the click. |
| V10 | Code split | One code chunk per page. The shell loads first. | The first load drops from 46 MB to a few hundred KB. |
| V11 | Long lists | Virtual lists (TanStack Virtual) for chat, people, history and logs. | 10,000 rows scroll as fast as 10. |
| V12 | Components | shadcn-vue (Reka UI primitives) + Tailwind 4. The tokens come from one CSS file, ported from the mockup `tokens.css`. | Same design source as before (shadcn new-york). Accessible primitives for free. |
| V13 | Our own components | Built once from the mockup patterns: page shell, board grid, panel, summary row, detail header with back, inline flow, profile dialog. | One change to a component changes every page. That ends the many-file edits. |
| V14 | Page layout rule | Overview with summary rows; a click opens the detail; advanced goes deeper. One view = one screen. The page never scrolls. | Stoney 2026-10-13 (translated from Dutch): "Too much on one page". |
| V15 | Routing | Vue Router, history mode, the same 33 page slugs and 56 routes. The server sends `index.html` for unknown dashboard paths. | Same links as today. The OAuth `#access_token` fragment no longer fights a hash router. |
| V16 | Auth | Same backend as today: access token in memory only; refresh token in the httpOnly cookie; `client=web`; OAuth returns in the fragment. | No backend change. No token in localStorage. |
| V17 | Translations | vue-i18n. A script converts the 6911 keys per language from the Compose XML to JSON, once, and counts them in and out. One language file loads at a time. | No text in code. Nothing lost in the move. |
| V18 | State outside server data | Pinia, only for UI state (open panels, chosen channel, readability). | Server data has one home (V6). |
| V19 | Desktop | A native webview window around the same web app (no CEF). The choice of shell (Tauri or Photino.NET) is made when the web app is complete. | The app does not depend on the shell. |
| V20 | Three areas, one app | One Vue app, three areas, each with its own layout and its own code chunks. **Site** (`/`): the public website, signed out, prerendered to plain HTML at build time so it loads at once and search engines read it; it replaces `server/.../Assets/landing`. **Viewer** (`/me/...`): the viewer's own view (D4), phone first: balance, TTS voice, pronouns, linked platforms, and per channel now playing, leaderboards, store, games. **Dashboard** (`/app/...`): streamers and moderators, desktop first, dense. Sign-in is shared; after it a streamer or moderator lands in `/app`, a viewer in `/me`. Areas share the API layer, auth, `components/ui`, tokens and translations, never each other's views. The server-HTML pages (voice listener, overlays, widgets) stay server pages. | Stoney 2026-10-13 (translated from Dutch): "we have to have a main website and a user optimized view". A visitor never downloads dashboard code. |
| V21 | Type roles | The shadcn new-york-v4 source sets every size. Card title 16 semibold. Section label, form label and item title 14 medium. Description 14 normal, muted. Page title 20. 12 only for badges, counts, captions and table headers. A title and its description differ by weight and colour, not by size. | Stoney 2026-10-13 (translated from Dutch): "UI rules ... that are standard across the whole internet". Sources: `card.tsx`, `item.tsx`, `field.tsx`. |
| V22 | Grouped lists | Items in one group sit on the muted surface, with a 1 px divider (foreground at 10 %) between them. The group is part of its card, never a floating block. Two inputs that set one thing (for example Limits) are one field with one label. | Stoney 2026-10-13 (translated from Dutch): "a neat divider everywhere and the hierarchy". One component (V13) carries it. |
| V23 | Page map first | Before any page is built, a script-built map puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view and one level (overview, detail, advanced). The map is the checklist for the page slices. | Stoney 2026-10-13 (translated from Dutch): "While you know up front where everything ends up." |
| V25 | Connect to any bot | Every client connects to every bot it can reach: a local self-contained bot, a bot on the home network, or the SaaS. The client keeps a list of saved bots and one active bot; the API client takes its base address from the active bot. The bot that serves the page is the first entry. A typed address is cleaned up (trim, no trailing `/`, `http://` when no scheme) and checked with `GET /api/v1/system/status` before it is saved. Sign-in options come from `GET /api/v1/auth/providers`: the OAuth redirect, or a device code that works on any client. How the session is kept sits behind one seam in `api/session/`: the HttpOnly refresh cookie on the web, the OS keychain in the native shell (the server already returns both tokens as JSON to native clients). Finding bots on the home network (`_nomnomz._tcp` mDNS) is native only; a browser cannot do it. An https page cannot reach an http bot (mixed content); the client says so in plain words and offers the bot's own address or the native app. | Stoney 2026-10-13 (translated from Dutch): "I want every client to be able to connect to every server that it can reach. So the native app must be able to connect to a local self-contained bot, a local network, or the SaaS." |
| V24 | Folder layout | Fixed before the first file, in section 2a. The generators set the base (create-vue, shadcn-vue `components.json`); we add only what they lack. | Stoney 2026-10-13 (translated from Dutch): "think carefully about the folder structure ... so that we do not constantly start swapping and switching and renaming and moving". |

### 2a. Folder layout (V24)

One name runs through every layer: the area and the page slug. The dashboard TTS page is route
`/app/tts`, folder `views/dashboard/tts/`, query file `api/tts.ts`, translation keys `dashboard.tts.*`.
Find one, and you find all. The three areas (V20) are `site`, `viewer` and `dashboard`; sign-in lives
in `views/site/login/`.

```
dashboard/
  index.html  package.json  vite.config.ts  tsconfig*.json  eslint.config.ts   (create-vue)
  components.json                        (shadcn-vue init)
  e2e/                                   (create-vue, Playwright)
    gates/       affordance, work, hover, fit, axe (section 4), run on every route
    speed/       the budgets of section 3
  src/
    main.ts  App.vue                     (create-vue)
    router/      index.ts joins the areas; site.ts, viewer.ts, dashboard.ts hold each area's routes,
                 one lazy import per view (V10, V15); guard.ts holds the sign-in guard
    layouts/     SiteLayout.vue, ViewerLayout.vue, DashboardLayout.vue: one per area (V20)
    views/       one folder per area, then one folder per page slug
      dashboard/
        tts/
          TtsView.vue      the page
          route.ts         the page's route constant
          i18n/            en.json, nl.json: only the keys `dashboard.tts.*`, loaded with the page
          components/      parts used by this page only
          __tests__/       (create-vue)
      viewer/    the same shape
      site/      the same shape; login/ lives here
    components/
      ui/        shadcn-vue output; changed only through its CLI
      layout/    our own building blocks (V13, V21, V22): PageShell, BoardGrid, Panel,
                 SummaryRow, DetailHeader, InlineFlow
      shared/    a part used by two or more views (moved here on the second user, not before)
    api/
      client.ts            the one openapi-fetch client
      queryClient.ts       the one TanStack QueryClient and its cache defaults (V6)
      auth.ts              sign-in, refresh, sign-out; the access token lives here, in memory only
      session/             how the refresh token is kept: cookie (web), keychain (native shell) (V25)
      schema.d.ts          generated from server/openapi/v1.json, never edited
      <slug>.ts            the queries and mutations of one area (V4, V6, V7)
    realtime/    dashboardHub.ts, adminHub.ts: hub events write into the query cache (V8)
    stores/      Pinia, UI state only (V18): connections.ts (saved bots, the active bot, V25),
                 channel.ts, panels.ts                         (create-vue)
    composables/ shared use* functions (current channel, optimistic save)
    i18n/        index.ts (loadPage); locales/en.json, nl.json hold only the shared words (`common.*`) (V17)
    styles/      tokens.css (from the mockup tokens), main.css
    lib/         utils.ts holds cn() only, as shadcn-vue requires; a plain function shared by two or
                 more areas gets one file named after its topic (duration.ts, currency.ts)
```

Placement rules:

- A file lives with the one page that uses it. On a second user it moves to `components/shared/`. That
  is the only planned move.
- No `utils`, `helpers` or `misc` file or folder. `lib/utils.ts` is shadcn's fixed name for `cn()`.
  `__tests__/structure.spec.ts` fails on a new one, and on a second export in `lib/utils.ts`.
- Each page owns its route constant in `views/<area>/<slug>/route.ts`. The area file in `router/`
  only lists them. Code names a route through its constant (`loginRoute.name`), never a string.
- Each page owns its words in `views/<area>/<slug>/i18n/`. They load with the page code (`loadPage`),
  so no locale file grows with the app. A word used by two or more areas moves to `common.*`.
  The structure test fails on a key of another page; ESLint (`@intlify/vue-i18n`) fails on a missing
  key and on text written in a template.
- Generated folders (`components/ui/`, `api/schema.d.ts`) are never edited by hand.
- A new top-level folder in `src/` needs a row in this table first.

### 3. Speed budgets (a test fails when one is broken)

| Budget | Limit |
|---|---|
| First load, shell JavaScript (gzip) | 200 KB |
| One page chunk (gzip) | 100 KB |
| Click to visible change (optimistic) | 100 ms |
| Open a page already in the cache | 100 ms to full content |
| Open a new page, first paint | 300 ms; a skeleton shows only after 150 ms |
| Dev loop: save a file to see the change (Vite hot reload, page state kept) | 1 s |
| Dev server cold start | 5 s |

A Playwright test measures these on every page in a production build. A size check runs on every build.

### 4. Gates carried from the mockups

The mockup guards become Playwright tests that run on every route:

- `affordance-check.js` (everything pressable looks pressable);
- `work-check.js` (every control does something);
- the hover check and the fit check (no view scrolls);
- axe accessibility.

The scripts are reused as they are. They are injected into the page.

### 5. Order of work

Each step is one validated slice.

1. Backend: auth scheme in the OpenAPI document (V5). Refresh `v1.json`.
2. `dashboard/` scaffold: Vite, TypeScript, lint rules, tokens, the generated client, the gates and the speed test. No pages yet.
3. Shell. Every building block a page needs exists before the first page, so no page invents its own:
   - sign-in, the refresh cookie, and a client middleware that refreshes once on a 401 and retries (V16);
   - the connect page (V25): saved bots (the serving bot and the official bot `https://api.nomnomz.bot`
     are always listed and cannot be forgotten), a typed address with its status check, the sign-in options of the
     chosen bot, the device code, and the "cannot reach" states;
   - server, for a dashboard on another origin than its bot (V25): OAuth may return to an allow-listed client
     origin (`Cors:Origins`), and the refresh cookie is `SameSite=None; Secure` only for such an origin;
   - TanStack Query wired in `main.ts`; sign-out clears the cache (V6);
   - `composables/useOptimisticSave`: change the cache at once, roll back and report on an error (V7);
   - `realtime/`: both hubs connected after sign-in, events written into the query cache (V8);
   - prefetch on hover: the route chunk and the page's first query (V9);
   - translation keys checked: ESLint fails on a key missing from the locale files (V17);
   - Pinia stores for the chosen channel and the open panels (V18);
   - the role landing: a streamer or moderator lands in `/app`, a viewer in `/me` (V20);
   - `DashboardLayout` with the sidebar from the page list and the channel switch; `ViewerLayout`; the site home;
   - the error inbox in the frame: every actionable error shows outside the page and links to its fix;
   - loading: a skeleton only after 150 ms; empty and error states as shared components.
4. Translations converted (V17), with a count check. The script writes each key into its page's `i18n/` file by the page map, and into `common.*` when two or more areas use it.
5. Shared components (V13, V21, V22), shown on one catalogue page that runs the same gates. The component set,
   the page-to-route map and the build order are in `frontend-vue-components.md`. Traps found so far:
   - every `shadcn-vue add` puts a Google Fonts import back into `main.css`; remove it (guard: `structure.spec.ts`);
   - CLI parts carry English screen-reader labels; callers hide them (same guard, rules in the components spec);
   - a `Select` item list needs a `SelectGroup` around its items;
   - sign-in from a plain-http LAN address has no secure context, so the client uses the device code flow there;
   - the Vite dev server forwards the API with `xfwd`, so the bot sees the browser's origin.
6. The page map (V23).
7. Pages, one slice each, stream-facing first: Home, Chat, Stream, TTS, Music, People, Commands, then the rest of the 33. Stoney walks each page in the running app; what does not feel right is fixed in the component, so every page gets it.
8. Desktop shell (V19), not started.

### 6. Client contract and first-run gate

- **Direct connect.** The dashboard talks REST (v1) and SignalR straight to the bot that served it. There is no broker, so a self-host bot needs no NoMercy infrastructure. `dashboard/src/stores/connections.ts` keeps the known bot origins (V25); `dashboard/src/api/client.ts` points every call at the chosen bot.
- **One typed client.** Screens call the backend only through `dashboard/src/api/*` and `dashboard/src/realtime/*` (V3, V4, V8). `npm run gen:api` regenerates `schema.d.ts`; the CI dashboard job fails on drift.
- Route guards for sign-in, channel scope and access floors: `dashboard/src/router/accessGuard.ts`, `rungGuard.ts`. i18n is `en` + `nl`, with no hardcoded user-facing string and no reload on a language switch. The Sleak skill loads before any UI work.
- **Public pages** (overlays, song request, OAuth landing) are served by the API host and are not the dashboard shell.
- **First-run gate.** The app asks the anonymous `GET /api/v1/system/status` (`SystemStatus { onboardingComplete, checks }`). `onboardingComplete == false` sends the user to the setup wizard before any sign-in. The wizard renders from `GET /api/v1/system/setup/wizard`, so a new backend step needs no client code. Anonymous during the first-run window: `PUT /system/setup/credentials/{provider}`, `POST /system/setup/credentials/twitch/use-shared`, `GET /system/setup/bot/oauth-url`, `GET /system/setup/bot/status`, `POST /system/setup/complete`. Client: `dashboard/src/api/setup.ts`, `system.ts`; view: `dashboard/src/views/site/setup/`. Otherwise a signed-in user lands on the dashboard and a signed-out user on sign-in.

## page-map

This file puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view and one level.
It is the checklist for the page slices. Decision V23 in `frontend-vue-foundation.md` asks for it.
The script `scripts/check-page-map.py` proves the coverage. Run it after every edit of this file.

### How to read it

- The feature is the bold page or tab name in a table of `FEATURES-BY-SIDEBAR.md`. It is copied word for word.
- The routes are the 16 routes of section 4 in `frontend-vue-components.md`.
- Level `overview` means the first thing you see when the route opens.
- Level `detail` means one click in: a tab, a panel or a dialog.
- Level `advanced` means behind a section, a nav row or a "more options" control.
- The mockup column names the file in `.scratch/layout-mockups/` and the element.
- "nav row, view not drawn" means the mockup lists the name in its side navigation, but no view is drawn for it yet.
- The endpoint column is the method and path from `server/openapi/v1.json`. It shows one endpoint that feeds the view. A page needs more calls than the one shown.
- "no endpoint" means `v1.json` has nothing for it. The page shows the designed empty state with its reason (C11). It is never faked.
- A feature that fits no route is in the last table, "Not placed".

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

No feature of `FEATURES-BY-SIDEBAR.md` lives here. Platform Admin is outside the management sidebar.
The mockup is `6-table.html`.

### /setup (First-time setup)

No feature of `FEATURES-BY-SIDEBAR.md` lives here. The setup wizard is outside the management sidebar.
The mockup is `7-focus.html`. The credentials it asks for belong to Integrations, which is placed on /app/settings.

### /me (Viewer home)

No feature of `FEATURES-BY-SIDEBAR.md` lives here. The viewer shell is outside the management sidebar.
The mockup is `8-viewer.html`.

### /app/catalogue (Component catalogue)

No feature lives here. Development builds only. The mockup is `9-components.html`.

### Not placed

These features have no route and no drawn page yet. The reason says what is missing.
The proposed home is where the page builder should put it once a mockup exists. Stoney decides.

| Feature | Reason | Proposed home | Endpoint |
|---|---|---|---|
| Deck | No mockup and no route. `1-board.html` "Quick actions" shows only a few buttons. The button layout has no storage endpoint. | New route /app/deck; Home shows the top 8 | no endpoint |
| OBS | No mockup and no route. Only the connection is drawn, in Integrations. | New route /app/obs | `GET /api/v{version}/channels/{channelId}/obs/state` |
| VTube Studio | No mockup and no route. | New route /app/vtube-studio | `GET /api/v{version}/channels/{channelId}/vts/inventory` |
| Event Responses | No mockup and no route. `1-board.html` shows only a count ("15 event responses on"). | New route /app/event-responses | `GET /api/v{version}/channels/{channelId}/event-responses` |
| Triggers & Timers | No mockup and no route. `1-board.html` has a timers dialog that only switches timers on and off. | New route /app/triggers | `GET /api/v{version}/channels/{channelId}/timers` |
| Library | No mockup and no route. `2-list-detail.html` draws only a sound picker inside the command editor. | New route /app/library | `GET /api/v{version}/sound-clips` |
| Gallery | No mockup and no route. Only `index.html` lists it. | New route /app/gallery | `GET /api/v{version}/channels/{channelId}/platform-templates` |
| Overview | The People mockup has no overview tab. `1-board.html` "Review queue" shows a small part. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/stats` |
| Queue | The People mockup has no queue tab. `1-board.html` "Review queue" shows the held messages. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/automod/queue` |
| History | The People mockup has no history tab. The viewer card shows one person only. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/history` |
| Rules | The People mockup has no rules tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/rules` |
| Roles (with Individual permissions) | The People mockup has no roles tab. `4-settings.html` has an old "Permissions" nav row. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/roles` |
| Channel Points | No mockup and no route. `1-board.html` has a rewards dialog that only switches rewards on and off. | New route /app/channel-points | `GET /api/v{version}/channels/{channelId}/rewards` |
| Economy | No mockup and no route. | New route /app/economy | `GET /api/v{version}/channels/{channelId}/economy/config` |
| Games | No mockup and no route. | New route /app/games | `GET /api/v{version}/channels/{channelId}/games/sessions` |
| Giveaways | No mockup and no route. | New route /app/giveaways | `GET /api/v{version}/giveaways` |
| Media Share | No mockup and no route. Only `index.html` lists it. | New route /app/media-share | `GET /api/v{version}/media-share/queue` |

## community-dashboard

Implementable spec for **two aggregation surfaces**: the **community/viewer** surface
(`CommunityController` — chatters/followers/subscribers/VIPs/moderators from real Twitch data, viewer detail
folding analytics + standing + role + recent activity) and the **dashboard home** surface
(`DashboardController` — live-stream summary, today's stats, recent activity feed, top viewers/earners, active
health signals). Both **own no schema, no domain events and no persisted writes** — they compose existing read models, live provider reads, and
the journal. The one action they carry, the dashboard's **activity replay** (§3.5), is presentation-only: it re-plays a past event's chat, TTS and overlay output and persists nothing. Code from this directly.

Source of truth: the read models these controllers aggregate are owned by their respective specs —
`twitch-helix.md` (live Helix chatters/followers/subs/VIPs/moderators reads), `analytics.md` (Domain **M**
projections: M.1 `ViewerProfiles`, M.7 `ViewerEngagementDaily`, M.8 `ChannelAnalyticsDaily`), `roles-permissions.md`
(B.2 `ChannelCommunityStandings`, B.1 `ChannelMemberships`), `event-store.md` (O.1 `EventJournal` filtered read),
`economy.md` (L.1–L.3 leaderboards). Library choices: `2026-06-16-stack-and-dependencies.md`. Conforms to the
resolved cross-cutting decisions in `2026-06-16-decisions-resolved.md`. These two controllers exist
today as thin shells; this spec gives them a typed service layer over the now-owned read models (replacing the
ad-hoc Helix/DbContext calls the legacy shells made).

### Binding conventions (every signature below obeys these)

- Namespace root `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait`).
- Fallible operations return `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`). Never null,
  never throw for expected failure. Error codes reuse `BaseController.ResultResponse`'s known set
  (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, `FEATURE_DISABLED`, `RATE_LIMITED`, …) plus the Helix-surfaced
  codes these services propagate unchanged from `ITwitchHelixClient` (`missing_scope`, `no_token`,
  `rate_limited`, `not_found`).
- **Tenant key `BroadcasterId` is `Guid`** (locked schema §1.1 — `ITenantScoped.BroadcasterId` widened
  `string`→`Guid`). Viewer/user ids are internal `Guid`; Twitch ids are indexed `string` attribute columns,
  never keys — surfaced on DTOs as `*TwitchUserId` strings.
- **No new schema, no new surrogate PKs.** Neither service persists anything (§1 states this explicitly); both
  are pure aggregation over read models owned elsewhere. No `IUnitOfWork` write, no soft-delete concern.
- Repository / `IApplicationDbContext` reads only; no raw `DbContext` in controllers — the read services hold
  the queries. List endpoints page via `PageRequestDto` → `PaginationParams` and return `PagedList<T>` from
  services (rendered as `PaginatedResponse<T>`). **Live Helix lists** (chatters/followers/subscribers) page
  through Twitch's own cursor — these services translate `PaginationParams` ↔ the Helix `TwitchPageRequest`
  cursor (§3.3) so the controller surface stays uniform.
- `[VC:enum]` read columns surface as their domain enum on the DTO (`CommunityStanding`, `ManagementRole`).
- Responses are `StatusResponseDto<T>` or `PaginatedResponse<T>`; serialized **Newtonsoft.Json**.
- Controllers: `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/...")]`, `[Authorize]`, inherit
  `BaseController`, return through `ResultResponse` / `GetPaginatedResponse`.
- DI via typed interfaces (NO MediatR, no Roslyn). The single injected clock is `TimeProvider`
  (`platform-conventions.md` §3.11) — drives the channel-local "today" boundary for the dashboard's daily
  stats; never `DateTimeOffset.UtcNow`.

---

### 1. Entities

**None new — both services own zero schema.** They persist nothing; everything they return is folded
from tables and read models owned by other specs, or read live from Helix. No table, column, PK, projection, or
soft-delete filter is introduced here. The complete set of read dependencies (never mutated by this subsystem):

| Read dependency | Owner spec | What this subsystem reads from it |
|---|---|---|
| Live chatters / followers / subscribers / VIPs / moderators — **target: provider-fanned** (Twitch Helix + Kick + YouTube), merged under one viewer identity (`UserIdentity`). **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** | `twitch-helix.md` §3.2–3.4 + the Kick/YouTube providers (`platform-identity.md`) | The community lists — Twitch leg (built): `ChatAssets.GetChattersAsync`, `Channels.GetChannelFollowersAsync`, `Subscriptions.GetBroadcasterSubscriptionsAsync`, `Moderators.GetVipsAsync`, `Moderators.GetModeratorsAsync`; Kick/YouTube legs via their provider clients (not built yet; real platform data only; **no seed/fake list, ever**) |
| Live channel/stream state | `twitch-helix.md` §3.2 | `GetChannelInformationAsync` / `GetStreamAsync` for the dashboard live-summary widget |
| **M.1 `ViewerProfiles`** (per-viewer aggregate) | `analytics.md` §3.2 | `IViewerAnalyticsService.GetProfileAsync` — the viewer detail's lifetime totals, first/last seen, follower/sub flags |
| **M.7 `ViewerEngagementDaily`** | `analytics.md` §3.2 | viewer-detail engagement series (optional drill-down range) |
| **M.8 `ChannelAnalyticsDaily`** | `analytics.md` §3.3 | `IChannelAnalyticsService.GetSummaryAsync` / `GetTopViewersAsync` — dashboard "today's stats" + top viewers |
| **B.2 `ChannelCommunityStandings`** | `roles-permissions.md` §3.5 | `ICommunityStandingService.GetStandingAsync` — viewer detail's `CommunityStanding` |
| **B.1 `ChannelMemberships`** | `roles-permissions.md` §3.4 | `IRoleResolver.ResolveAccessAsync` — viewer detail's `ManagementRole` (+ full plane breakdown) |
| **O.1 `EventJournal`** (filtered read) | `event-store.md` §3.1 | `IEventJournal.QueryAsync(EventJournalQuery)` → `PagedList<EventRecord>` — viewer recent-activity + dashboard recent-activity feed |
| **L.1–L.3 leaderboards** | `economy.md` §3.8 | `IEconomyLeaderboardService.GetRankingAsync` — dashboard "top earners" widget |

> The legacy `CommunityController`/`DashboardController` reached into `ITwitchApiService` and `DbContext`
> directly. This spec repoints them at the **owned** read services above; the controllers themselves never touch
> Helix or EF directly (the read services do).

---

### 2. Domain events

**None.** Both services are pure read-side aggregators — no state change, so nothing to emit (consistent with
`analytics.md` §2 and `event-store.md` §2: read surfaces do not invent per-action events). Live dashboard
freshness is pushed by the **existing** `DashboardHub` (SignalR), driven by the projections and event handlers
that already journal their own events — this subsystem neither owns nor extends that hub's event vocabulary; it
serves the REST read snapshot the dashboard loads on open and the hub keeps fresh.

---

### 3. Service interfaces

Interfaces in `NomNomzBot.Application/Contracts/Community/` and `NomNomzBot.Application/Contracts/Dashboard/`;
implementations in `NomNomzBot.Infrastructure/Services/Community/` and `.../Services/Dashboard/`. Every fallible
op returns `Result`/`Result<T>`. Neither service calls Helix or EF directly for anything another spec owns — they
**compose** the typed read services in §1. No method persists anything; the replay action (§3.5) is presentation-only.

#### 3.1 `ICommunityService` — viewer/community surface

```csharp
namespace NomNomzBot.Application.Contracts.Community;

public interface ICommunityService
{
    // Live present-viewer list (Helix chatters). Maps PaginationParams to the Helix cursor (§3.3); each item
    // is enriched with the local CommunityStanding/ManagementRole if the viewer is known locally (else
    // Everyone / null). missing_scope (moderator:read:chatters) propagates unchanged — NOT a silent empty list.
    Task<Result<PagedList<CommunityMemberDto>>> ListChattersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live followers (Helix), newest first, paged via the Helix cursor. Enriched as above.
    Task<Result<PagedList<CommunityMemberDto>>> ListFollowersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live subscribers (Helix). Requires channel:read:subscriptions — propagates missing_scope (closes the
    // "subscriber count always 0" silent-failure). Each item carries Tier/IsGift from the Helix DTO.
    Task<Result<PagedList<CommunitySubscriberDto>>> ListSubscribersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live VIPs (Helix GetVipsAsync — single page of up to 100, returned as one PagedList page).
    Task<Result<PagedList<CommunityMemberDto>>> ListVipsAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live moderators (Helix GetModeratorsAsync). Same shape as VIPs.
    Task<Result<PagedList<CommunityMemberDto>>> ListModeratorsAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // One viewer's full detail: the analytics ViewerProfile (M.1) + resolved CommunityStanding (B.2) +
    // ManagementRole / plane breakdown (B.1 via IRoleResolver) + the viewer's recent activity (EventJournal
    // rows where ActorUserId == viewer, newest first, capped). NOT_FOUND if the viewer never appeared in this
    // channel (no ViewerProfile anchor). Composes IViewerAnalyticsService + ICommunityStandingService +
    // IRoleResolver + IEventJournal — never re-derives any of them.
    Task<Result<ViewerDetailDto>> GetViewerAsync(Guid broadcasterId, Guid viewerUserId, int recentActivityLimit = 25, CancellationToken ct = default);
}
```

#### 3.2 `IDashboardService` — dashboard home aggregation

```csharp
namespace NomNomzBot.Application.Contracts.Dashboard;

public interface IDashboardService
{
    // The full dashboard-home snapshot in one call (the page-open payload): live-stream summary + today's
    // stats + recent activity feed + top viewers + top earners + active health signals. Each sub-section is best-effort
    // and degrades independently (§3.4): a missing-scope or rate-limited Helix leg yields a null LiveStream
    // with a Degraded note rather than failing the whole snapshot. Returns Result.Failure only on a hard
    // tenant/authorization fault.
    Task<Result<DashboardSnapshotDto>> GetSnapshotAsync(Guid broadcasterId, CancellationToken ct = default);

    // Just the live-stream + today's-stats header (cheap, polled more often than the full snapshot).
    Task<Result<DashboardSummaryDto>> GetSummaryAsync(Guid broadcasterId, CancellationToken ct = default);

    // The channel-wide recent activity feed (EventJournal rows for this tenant, newest first, paged).
    // Distinct from the viewer-scoped feed in ICommunityService.GetViewerAsync (which filters by ActorUserId).
    Task<Result<PagedList<ActivityItemDto>>> GetRecentActivityAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);
}
```

#### 3.3 Helix-cursor ↔ `PaginationParams` mapping (the one mechanical decision)

Helix list reads (`GetChattersAsync`, `GetChannelFollowersAsync`, `GetBroadcasterSubscriptionsAsync`) page by an **opaque cursor**
(`TwitchPageRequest.After`), not by `(page, pageSize)`. To keep the controller surface uniform with the locally
paged endpoints, `ICommunityService` treats `PaginationParams.PageSize` as the Helix `first` and accepts the
opaque Helix `After` cursor as the page token, surfacing the next cursor on the `PagedList` so the dashboard can
request the next page. `PagedList<T>.TotalCount` carries Helix's reported `Total` where Twitch provides it
(followers/subs) and is `-1` ("unknown, cursor-driven") for chatters (Twitch reports no total for the chatter
list). VIPs/moderators are bounded single-page Helix reads and return one `PagedList` page. This is the only
adaptation; no Helix call is re-implemented here (all go through `ITwitchHelixClient`, `twitch-helix.md`).

#### 3.4 Degradation & enrichment rules (binding behavior)

- **No fake data — hard rule.** Every community list comes from live provider reads — target: fanned across the channel's
  platform connections (Twitch Helix + Kick + YouTube) and merged under one viewer identity. **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** A provider failure
  surfaces as a `Result.Failure(ErrorCode)` (or, for the dashboard snapshot's best-effort legs, a `Degraded` note +
  null section) — **never** a fabricated viewer/subscriber/follower list. `missing_scope` is propagated, not masked.
- **Enrichment is a left-join, never a gate.** A Helix chatter/follower with no local `ViewerProfile`/standing
  row is still returned (standing `Everyone`, `ManagementRole` null) — the community list is the Twitch truth,
  decorated where local data exists, not filtered to locally-known users.
- **Dashboard snapshot is best-effort per section.** `GetSnapshotAsync` composes five independent reads; any one
  failing (Helix scope/rate-limit, an empty leaderboard) nulls that section with a typed `Degraded` reason and
  the rest still render. Only a tenant/authorization fault fails the whole call.
- **Recent activity is journal-sourced, display-safe.** Feed items are projected from `EventRecord` to a thin
  `ActivityItemDto` (type token, actor display snapshot, occurred-at, a short summary) — the raw `PayloadJson`
  and any `[PII-hash]`/encrypted payload fields are **never** surfaced through these read endpoints; only the
  already-display-safe snapshot fields the journal carries are mapped.

#### 3.5 Activity replay — `IActivityReplayService` (presentation-only)

`NomNomzBot.Application/Dashboard/Services/IActivityReplayService.cs`; implementation `NomNomzBot.Infrastructure/Dashboard/Replay/ActivityReplayService.cs`, bound by the `I<X>Service` convention. It lets a moderator re-run a past activity-feed event the way viewers experienced it (e.g. to re-test an alert, or to replay one a stream missed).

```csharp
namespace NomNomzBot.Application.Dashboard.Services;

public interface IActivityReplayService
{
    // NOT_FOUND when the event can neither be rebuilt from the event journal nor has a captured overlay alert.
    Task<Result<ActivityReplayResult>> ReplayAsync(Guid broadcasterId, string channelEventId, CancellationToken ct = default);
}

public sealed record ActivityReplayResult(int EventsReplayed, int ChatMessagesSent, int TtsQueued, int OverlaysShown, int WidgetsNotified);
```

Design (binding):

- **Source.** An activity row's id **is** the domain event's `EventId`, which the journal keeps as `EventJournal.EventId`. `JournaledDomainEventReader` rebuilds the event from its journal row.
- **It re-runs the full event response — chat + TTS + overlay.** The rebuilt event goes to the event type's alert handler through `IEventResponsePresenter.ReplayAsync`. That is the handler's own presentation half: the same variables, the same response key and the same `IEventResponseExecutor` the live event used. So the bot's chat reply, the queued TTS and the overlay response all run again. After that, `IRenderedAlertReplayer` re-sends the captured overlay alert payloads to the subscribed widgets. When the replayed response queued its own TTS, the captured utterance is skipped, so the line is spoken once.
- **Gift-bomb chains.** A `GiftSubscriptionEvent` replays as its whole chain: the gifter's line, then each named recipient's line in announcement order (`GiftBombChainResolver` finds the recipients). The steps run one after another, in the original order. `EventsReplayed` is 1, or 1 + the recipients.
- **It never runs currency, loyalty or reward services.** By construction it never publishes the event on the bus, never calls a handler's `HandleAsync` (which would log the activity row and run the handler's other work, e.g. the watch-streak upsert), and never reaches any currency, loyalty-point, reward-fulfilment, counter, stats or hype-train service. It writes no activity row and no journal row. The only side effects are the presentation outputs a viewer saw: real bot chat lines, queued TTS and overlay pushes.
- **Truthful counts.** Every count in `ActivityReplayResult` is real work done. `0` is a valid outcome (the response is disabled, or every subscribed widget was removed since the alert fired); it is never dressed up as a full success.
- **Gate.** `dashboard:replay` at the Moderator floor (`ActionDefinitionSeeder`), plus the `WriteExpensive` rate-limit policy, because a replay sends real chat and TTS.

---

### 4. DTOs / contracts

Responses in `NomNomzBot.Application/Contracts/Community/` and `.../Contracts/Dashboard/`, serialized
**Newtonsoft.Json**. Cross-spec types (`ViewerProfileDto`, `ResolvedAccessDto`, `LeaderboardEntryDto`,
`ChannelAnalyticsSummaryDto`, `TopViewerDto`, `TwitchSubscriberDto`) are **referenced, not redefined** — they
live in their owner specs.

#### Community responses

```csharp
namespace NomNomzBot.Application.Contracts.Community;

// One row in a community list (chatters/followers/VIPs/mods). Helix identity + local enrichment.
public sealed record CommunityMemberDto(
    Guid? UserId,                    // internal id when the viewer is known locally; null if Helix-only
    string TwitchUserId,             // Helix is the source of truth for identity
    string Login,
    string DisplayName,
    CommunityStanding Standing,      // resolved B.2 standing; Everyone when unknown locally
    ManagementRole? Role,            // resolved B.1 role; null when not a manager
    bool IsFollower,
    bool IsSubscriber);

// Subscriber list row — adds the Helix subscription facts.
public sealed record CommunitySubscriberDto(
    Guid? UserId,
    string TwitchUserId,
    string Login,
    string DisplayName,
    string Tier,                     // "1000" | "2000" | "3000"
    bool IsGift,
    string? GifterTwitchUserId,
    CommunityStanding Standing,
    ManagementRole? ManagementRole);

// The viewer-detail composite. Each block is the owner spec's type, referenced not redefined.
public sealed record ViewerDetailDto(
    ViewerProfileDto Profile,                          // analytics.md M.1
    CommunityStanding CommunityStanding,               // roles-permissions.md B.2
    ManagementRole? ManagementRole,                    // roles-permissions.md B.1
    ResolvedAccessDto Access,                          // roles-permissions.md — full plane breakdown
    IReadOnlyList<ActivityItemDto> RecentActivity);    // EventJournal rows for this viewer, newest first
```

#### Dashboard responses

```csharp
namespace NomNomzBot.Application.Contracts.Dashboard;

// A display-safe projection of one EventJournal row (event-store.md EventRecord) — never the raw payload.
public sealed record ActivityItemDto(
    Guid EventId,
    string EventType,                // e.g. "channel.follow", "reward.redeemed"
    string? ActorDisplayName,        // already-display-safe snapshot; null for system events
    string? ActorTwitchUserId,
    string Summary,                  // short human-readable line built from the type + safe snapshot fields
    DateTime OccurredAt);

// Live stream/channel header (from Helix; null section when Helix leg is degraded).
public sealed record LiveStreamSummaryDto(
    bool IsLive,
    string? Title,
    string? GameName,
    int ViewerCount,
    DateTime? StartedAt,
    int FollowerCount,
    int SubscriberCount);

// "Today's stats" — the channel-local current-day slice of M.8 (analytics.md ChannelAnalyticsSummaryDto folded
// to a single day). Referenced shape, surfaced as the dashboard's today block.
public sealed record DashboardSummaryDto(
    LiveStreamSummaryDto? LiveStream,                  // null + Degraded note if Helix leg failed
    ChannelAnalyticsSummaryDto? Today,                 // analytics.md — today's M.8 summary; null if unavailable
    IReadOnlyList<DashboardSectionNote> Degraded);     // per-section degradation reasons (empty = all healthy)

// The full page-open snapshot.
public sealed record DashboardSnapshotDto(
    LiveStreamSummaryDto? LiveStream,
    ChannelAnalyticsSummaryDto? Today,                 // analytics.md M.8 today summary
    IReadOnlyList<ActivityItemDto> RecentActivity,     // newest-first, capped
    IReadOnlyList<TopViewerDto> TopViewers,            // analytics.md — top viewers (today/range)
    IReadOnlyList<LeaderboardEntryDto> TopEarners,     // economy.md — currency leaderboard ranking
    IReadOnlyList<DashboardHealthSignalDto> HealthSignals,  // active health signals (see below)
    IReadOnlyList<DashboardSectionNote> Degraded);

// An active health signal surfaced on the dashboard — composed from existing health/connection signals, NOT a
// new store. Sourced from the integration-connection health the dashboard already observes (e.g. a Twitch
// needs_reauth / missing-scope state, a paused projection). Read-only; no health-signal table is introduced.
// (Not an "alert" — alerts are the on-air viewer-facing notifications produced by event responses.)
public sealed record DashboardHealthSignalDto(
    string Kind,                     // "twitch_reauth" | "missing_scope" | "projection_paused" | ...
    string Severity,                 // "info" | "warning" | "error"
    string Message,
    string? ActionHint);             // e.g. "Reconnect Twitch" — a UI affordance hint, not a route

public sealed record DashboardSectionNote(
    string Section,                  // "live_stream" | "today" | "top_earners" | ...
    string Reason);                  // e.g. "missing_scope", "rate_limited", "feature_disabled"

// The outcome of POST /activity/{eventId}/replay (§3.5) — what the replay actually re-performed. Declared on
// DashboardController and mapped from the service's ActivityReplayResult (same five fields).
public sealed record ReplayActivityResultDto(
    int EventsReplayed,              // 1, or 1 + each named recipient of a gift bomb
    int ChatMessagesSent,            // chat lines the bot sent through its normal send path
    int TtsQueued,                   // TTS utterances the replayed responses queued
    int OverlaysShown,               // overlay-type event responses pushed to the overlay
    int WidgetsNotified);            // widget pushes of the captured alert payloads
```

> `DashboardHealthSignalDto` composes signals the platform already produces (Twitch connection status from
> `IntegrationConnections`, paused/faulted projections from `IProjectionRunner` checkpoints); it owns **no**
> storage — the dashboard derives health signals on the fly from existing health reads.

---

### 5. Controller endpoints

Two controllers under `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, inherit `BaseController`,
`[Authorize]`, route through `ResultResponse`/`GetPaginatedResponse`. Channel `{channelId}` resolves to
`Guid broadcasterId` via tenant middleware + `IChannelAccessService` (Gate-1; caller must control the channel).

**Role gate** (schema B.3 `ActionDefinitions`). Both surfaces are **management**-plane dashboard data: every route
is a read except the presentation-only activity replay. **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2** =
`IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route
floor before the service call (403 `FORBIDDEN` below floor). Keys are seeded global `ActionDefinitions` (added to
`roles-permissions.md` §7.1 — see §7 deltas below); a broadcaster may raise a floor via `ChannelActionOverride`
but not below the seeded `FloorLevel`. Effective level = `MAX(community standing, management role, active permit
grant)`.

#### CommunityController — `api/v{version}/channels/{channelId}/community`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/chatters` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/followers` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/subscribers` | `PageRequestDto` | `PaginatedResponse<CommunitySubscriberDto>` | management / Moderator · `community:read` |
| GET | `/vips` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/moderators` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/viewers/{viewerUserId}` | `?recentActivityLimit=` | `StatusResponseDto<ViewerDetailDto>` | management / Moderator · `community:read` |

#### DashboardController — `api/v{version}/channels/{channelId}/dashboard`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<DashboardSnapshotDto>` | management / Moderator · `dashboard:read` |
| GET | `/summary` | — | `StatusResponseDto<DashboardSummaryDto>` | management / Moderator · `dashboard:read` |
| GET | `/activity` | `PageRequestDto` | `PaginatedResponse<ActivityItemDto>` | management / Moderator · `dashboard:read` |
| POST | `/activity/{eventId}/replay` | — | `StatusResponseDto<ReplayActivityResultDto>` | management / Moderator · `dashboard:replay` (write-expensive rate tier) |

`POST /activity/{eventId}/replay` re-runs one past activity event's full response (chat + TTS + overlay), including a gift bomb's whole chain, and never runs currency, loyalty or reward services (§3.5). `eventId` is the activity row's id (the journal `EventId`). It fails with `NOT_FOUND` when there is neither a stored event nor a captured alert to replay. As built, `DashboardController` is routed `api/v{version}/dashboard/{channelId}/…`, so the replay route is `POST api/v{version}/dashboard/{channelId}/activity/{eventId}/replay`.

A Helix-sourced read that hits a missing scope returns `403`/`409`/`429` problem-details by error code
(`missing_scope`→403, `no_token`→409, `rate_limited`→429, `not_found`→404) for the dedicated community list
endpoints; the **dashboard** snapshot/summary endpoints instead degrade per section (§3.4) and return `200` with
`Degraded` notes, because the page must render even when one widget's source is unavailable.

---

### 6. Pipeline actions

**None.** Both subsystems are HTTP aggregation surfaces (read-only apart from the presentation-only replay, §3.5) — they expose no pipeline action and no
template variable. (Community/standing data consumed inside pipelines is read via the owner services'
template-variable helpers, not added here.)

---

### 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`, "Application services" block — **scoped** (per-request,
read-only; they compose other scoped read services). No projection registration (these own no read model), no
`ICommandAction`, no deployment-profile adapter pair (pure read aggregation, identical on self-host and SaaS).

```csharp
// Community & Dashboard — read-only aggregation services (scoped: compose owned read services)
services.AddScoped<ICommunityService, CommunityService>();
services.AddScoped<IDashboardService, DashboardService>();
// IActivityReplayService (§3.5) is bound by the I<X>Service convention scan — no explicit line.
```

Both implementations constructor-inject the **already-registered** owner interfaces — `ITwitchHelixClient`
(`twitch-helix.md`), `IViewerAnalyticsService` / `IChannelAnalyticsService` (`analytics.md`),
`ICommunityStandingService` / `IRoleResolver` (`roles-permissions.md`), `IEventJournal` (`event-store.md`),
`IEconomyLeaderboardService` (`economy.md`) — and depend on interfaces only (SOLID; no concrete service, no raw
`DbContext`). No new registration is added to any other spec's block.

---

### 8. Dependencies (from the stack doc)

- **`ITwitchHelixClient`** (`twitch-helix.md`) — `ChatAssets.GetChattersAsync`, `Channels.GetChannelFollowersAsync`/
  `GetChannelInformationAsync`, `Moderators.GetVipsAsync`/`GetModeratorsAsync`, `Streams.GetStreamAsync`,
  `Subscriptions.GetBroadcasterSubscriptionsAsync`/`GetSubscriberCountAsync` — the Twitch leg of the provider fan-out;
  the Kick and YouTube provider clients (`platform-identity.md`) are the target's other legs, merged under one viewer identity (Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.).
  Live platform reads only (no seed data). Scope and rate-limit failures propagate as `Result.Failure(ErrorCode)`.
- **`IViewerAnalyticsService` / `IChannelAnalyticsService`** (`analytics.md`) — `ViewerProfileDto` (M.1) for
  viewer detail; `ChannelAnalyticsSummaryDto` (M.8) and `TopViewerDto` for the dashboard today/top-viewer blocks.
- **`ICommunityStandingService` / `IRoleResolver`** (`roles-permissions.md`) — `CommunityStanding` (B.2) and
  `ResolvedAccessDto`/`ManagementRole` (B.1) for the viewer detail + list enrichment.
- **`IEventJournal`** (`event-store.md`) — `QueryAsync(EventJournalQuery)` → `PagedList<EventRecord>` for the
  recent-activity feeds (viewer-scoped via `ActorUserId`, channel-wide via `BroadcasterId`). Read-only; this
  subsystem never appends.
- **`IEconomyLeaderboardService`** (`economy.md`) — `GetRankingAsync` → `LeaderboardEntryDto` for the
  top-earners widget.
- **`IActionAuthorizationService` / `IChannelAccessService`** (`roles-permissions.md`) — Gate-1 + Gate-2.
- **`TimeProvider`** — channel-local "today" boundary for the dashboard daily stats. Never
  `DateTimeOffset.UtcNow`.

**Net new dependency for this subsystem: zero** — it adds two read services that compose already-registered
interfaces.

---

### 9. Decisions (resolved)

1. **Both controllers are aggregators that own nothing persistent** — no schema, no persisted writes, no domain events, no
   pipeline actions, no DI adapter pairs. (The one action, activity replay, is presentation-only: §3.5.) They give the existing `CommunityController`/`DashboardController`
   shells a typed service layer (`ICommunityService`/`IDashboardService`) over read models owned by their proper
   specs, replacing the legacy ad-hoc Helix/`DbContext` calls.
2. **Community lists are live provider truth, enriched by left-join — never seeded.** **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** The list endpoints fan out
   across the channel's platform connections (target: Twitch Helix + Kick + YouTube), merge the real
   chatter/follower/subscriber/VIP/moderator data under one viewer identity, and decorate it with local
   standing/role where it exists; a provider scope/rate failure surfaces as an error code, never a fabricated list (the hard "no fake
   community data" rule). This also closes the legacy "subscriber count always 0" silent-empty behavior by
   propagating `missing_scope`.
3. **Viewer detail is a composite of owned read models** — `ViewerProfileDto` (analytics M.1) +
   `CommunityStanding` (B.2) + `ManagementRole`/`ResolvedAccessDto` (B.1) + recent `EventJournal` activity. Each
   block is the owner spec's type, referenced not redefined.
4. **Dashboard snapshot is best-effort per section** — five independent read legs, each degrading to a null
   section + typed `Degraded` note rather than failing the whole page; only a tenant/authorization fault fails
   the call. The dedicated community-list endpoints, by contrast, fail hard with the Helix error code (they have
   no fallback to degrade into).
5. **Recent-activity feed is journal-sourced and display-safe** — projected from `EventRecord` to a thin
   `ActivityItemDto`; raw payloads and `[PII-hash]`/encrypted fields are never surfaced through these read
   endpoints.
6. **Active health signals are derived, not stored** — `DashboardHealthSignalDto` composes existing connection-health and
   projection-checkpoint signals on the fly; no health-signal table is introduced.
7. **Three action keys, all `management` / Moderator(10)** — `community:read` and `dashboard:read` (Low,
   grantable), seeded in `roles-permissions.md` §7.1 (§7 deltas), and `dashboard:replay` for the presentation-only
   activity replay (§3.5), seeded by `ActionDefinitionSeeder`. Read-only dashboard data sits at the Moderator
   floor like every other read key in the management plane; replay sits at the same floor because it has no
   currency, loyalty or reward side effect.
8. **Activity replay re-runs the full event response and nothing else.** It replays chat + TTS + overlay through
   the alert handler's presentation half, including a gift bomb's whole chain, and never runs currency, loyalty or
   reward services, never publishes the event, and never writes an activity or journal row.

## onboarding-setup

**Status:** Implementable. Build the first-run flow from this directly.
**Subsystem:** First-run/setup state machine + the system-status surface the clients gate on. Owns `SystemController`'s setup endpoints, the `ISetupService` state machine, and the basics-configuration step (deployment finalization, guidance level, bot prefix/language/timezone). Closes gap **P1**. **One onboarding logic, three presentations** (web wizard · headless CLI) — all drive the *same* setup API; this spec owns that API, not the UI.

### Grounding & locked decisions (binding)

- **Setup status is the client entry-gate.** `frontend-vue-foundation.md` §6 (entry gate) routes to Setup wizard → Main based on a probe of `SystemController` setup-status. This spec defines that endpoint and its `SetupStatusDto`. It is reachable **before** a streamer is configured (the only pre-auth system surface besides `/health`).
- **Two surfaces, one logic**: web wizard (self-host local page / SaaS signup), headless CLI. The backend exposes one setup API; each surface renders it. No surface-specific business logic.
- **Adaptive guidance level** (`2026-06-16-deployment-profile.md`): the wizard asks **Simple vs Advanced** with no silent default; **Docker present = sophistication signal** → pre-select Advanced (`expert`), else Simple (`novice`). Persisted as `DeploymentProfile.DefaultGuidanceLevel` (seed) → live per-user `UserPreferences.GuidanceLevel` (adjustable anytime, whole-app). Bypassed/non-interactive setup falls back to Simple.
- **Deployment profile drives the DB recommendation** (self-host): Docker reachable → recommend **Postgres + Docker** (pre-selected); else **SQLite, no Docker**. The host-capability probe (CPU/memory → worker-pool/concurrency sizing) is owned by `platform-conventions.md §3.3` + `scaling-qos.md §9` — referenced here, not redefined.
- **Two-account bot model**: **shared bot** (default, free on SaaS) vs **custom bot name** (premium on SaaS via `IBillingTierService.AllowsCustomBotName`, always free + always custom on self-host). The OAuth flows themselves are owned by `identity-auth.md` (streamer + bot, progressive scopes); this spec only **sequences** them and reports status.
- **SaaS instant value:** on streamer-connect the bot joins chat immediately and responds to default-enabled built-ins (e.g. `!followage`) before any further config — setup completion is not a prerequisite for basic value.
- **AuthZ:** setup-status read is anonymous (no tenant yet); every *mutating* setup step requires the connected streamer principal (Broadcaster on their own channel) — first connect establishes that principal, subsequent steps gate on it. Self-host single-operator collapses to that one principal.
- Conventions: `NomNomzBot.*`, .NET 10, `Result<T>`, `Guid` keys, async-all-the-way, `StatusResponseDto<T>`, `[ApiVersion("1.0")]`.

---

### 1. Entities (schema deltas — apply to the living schema)

No new domain; small additive columns on existing tables (schema is a living artifact, one greenfield migration). Setup status is otherwise **derived** from existing state, not stored redundantly.

| Table | Schema ref | Delta |
|---|---|---|
| `DeploymentProfile` | P.12 | **add** `SetupCompletedAt timestamp Null` (null = setup incomplete; set once, monotonic). `DefaultGuidanceLevel string(10)` [VC:enum `novice`\|`expert`] already present per deployment-profile design; confirm/add. |
| `Channels` | A.2 | **confirm/add** the basics: `BotPrefix string(8)` (default `!`), `DefaultLanguage string(5)` [VC:enum `en`\|`nl`], `Timezone string(64)` (IANA, default `Etc/UTC`). If a `ChannelSettings` row already owns these, reference it instead — do not duplicate. |
| `UserPreferences` | (existing) | `GuidanceLevel string(10)` [VC:enum `novice`\|`expert`] — the **live** per-user value (seeded from `DeploymentProfile.DefaultGuidanceLevel`). Referenced, owned by identity-auth/platform. |

**Derived, not stored:** "streamer connected", "bot connected", "basics configured" are computed from `Channels` / `IntegrationConnections` (E.1) / `DeploymentProfile` at read time — only the terminal `SetupCompletedAt` marker is persisted.

**Read dependencies (owned elsewhere):** `IntegrationConnections` (E.1, streamer/bot OAuth state — identity-auth), `DeploymentProfile` (P.12 + `IDeploymentProfileService.Current` — platform-conventions), `BillingTier`/`TierLimit` (N.1 — `AllowsCustomBotName`), host-capability probe (platform-conventions §3.3).

---

### 2. Domain events

`NomNomzBot.Domain.Events`, `sealed record : DomainEventBase` (canonical base — inherits `EventId`/`BroadcasterId`/`OccurredAt`, never redeclared).

```csharp
namespace NomNomzBot.Domain.Events;

/// Raised when a setup step transitions to completed (audit + dashboard progress + SaaS analytics funnel).
public sealed record SetupStepCompletedEvent : DomainEventBase
{
    public required SetupStage Stage { get; init; }     // the step just completed
    public required SetupStage NextStage { get; init; } // resulting current stage
}

/// Raised once when the wizard finishes (SetupCompletedAt set). Drives "welcome to the dashboard" + funnel-complete.
public sealed record SetupCompletedEvent : DomainEventBase
{
    public required string DeploymentMode { get; init; } // saas | self_host_lite | self_host_full
    public required bool UsesCustomBot { get; init; }
}
```

Guidance-level changes are a `UserPreferences` update (identity-auth/platform owns that event), not re-emitted here. Streamer/bot connection events (`ChannelOnboardedEvent`, `BotAccountAuthorizedEvent`) are owned by `identity-auth.md §2` and consumed here to advance the state machine.

---

### 3. Service interfaces

`NomNomzBot.Application.Services.System`; impls in `NomNomzBot.Infrastructure/Services/System/`. Async, `Result`/`Result<T>`, repositories + `IUnitOfWork`.

#### 3.1 `ISetupService` — the first-run state machine

```csharp
namespace NomNomzBot.Application.Services.System;

public interface ISetupService
{
    // The entry-gate probe. Anonymous-reachable. Computes the current stage from live state (no auth required to read
    // whether the instance is set up). On a fresh instance returns Stage=NeedsStreamerAuth.
    Task<Result<SetupStatusDto>> GetStatusAsync(CancellationToken cancellationToken = default);

    // Recommended first-run defaults for the wizard to pre-select: detected DeploymentMode, Docker-present →
    // guidance=expert + db=postgres else novice + sqlite, host-capability summary (cores/mem), custom-bot allowance.
    // Pure read; drives "pre-select, always overridable".
    Task<Result<SetupRecommendationDto>> GetRecommendationAsync(CancellationToken cancellationToken = default);

    // Step: persist the guidance level (Simple→novice / Advanced→expert). Writes DeploymentProfile.DefaultGuidanceLevel
    // AND seeds the acting user's UserPreferences.GuidanceLevel. No silent default — the caller must pass an explicit choice.
    Task<Result<SetupStatusDto>> SetGuidanceLevelAsync(Guid broadcasterId, GuidanceLevel level, CancellationToken cancellationToken = default);

    // Step: configure basics (self-host: confirm/switch DB provider before first migration; all: bot prefix, default
    // language, timezone). Validates IANA timezone + language enum + prefix length. Idempotent (re-runnable until complete).
    Task<Result<SetupStatusDto>> ConfigureBasicsAsync(Guid broadcasterId, ConfigureBasicsRequest request, Guid actingUserId, CancellationToken cancellationToken = default);

    // Step: choose the bot identity. shared → bind the platform bot; custom → require AllowsCustomBotName (SaaS premium /
    // self-host always allowed) then hand off to identity-auth's bot OAuth. Returns the bot-OAuth start URL when custom.
    Task<Result<BotIdentityChoiceResultDto>> ChooseBotIdentityAsync(Guid broadcasterId, BotIdentityChoice choice, Guid actingUserId, CancellationToken cancellationToken = default);

    // Terminal step: mark setup complete (sets DeploymentProfile.SetupCompletedAt, emits SetupCompletedEvent). Fails if a
    // required prior stage is unmet (fail-closed: cannot complete without a connected streamer). Idempotent (no-op if already complete).
    Task<Result<SetupStatusDto>> CompleteAsync(Guid broadcasterId, Guid actingUserId, CancellationToken cancellationToken = default);
}

public enum SetupStage { NeedsStreamerAuth = 0, ConnectMorePlatforms = 1, NeedsBotIdentity = 2, NeedsBasics = 3, ReadyToComplete = 4, Complete = 5 }
public enum GuidanceLevel { Novice, Expert }
public enum BotIdentityChoice { Shared, Custom }
```

**State-machine rule (fail-closed, monotonic):** `GetStatusAsync` computes `Stage` as the **lowest unmet** requirement — `NeedsStreamerAuth` (no `PlatformConnection` on the channel yet — the first login on **any** provider from `ILoginProviderRegistry` (Twitch/Kick/YouTube/X, `PRODUCT-ALIGNMENT.md` D2) creates the channel + its first connection) → `ConnectMorePlatforms` (**non-blocking**: offers the remaining providers as additional `PlatformConnection`s via `auth/identities/{provider}/link` + platform connect; "skip" advances, and the stage stays revisitable from Settings → Platforms) → `NeedsBotIdentity` (no bot bound / not chosen) → `NeedsBasics` (`SetupCompletedAt` null AND basics unset) → `ReadyToComplete` (all met, not yet completed) → `Complete` (`SetupCompletedAt` set). Steps may be revisited until `Complete`; `Complete` is terminal. The first platform connect is always first (it establishes the gating principal and the channel).

---

### 4. DTOs / contracts

`NomNomzBot.Application/DTOs/System/`. App JSON = Newtonsoft.

```csharp
namespace NomNomzBot.Application.DTOs.System;

public sealed record SetupStatusDto(
    SetupStage Stage,
    bool StreamerConnected,
    bool BotConnected,
    bool BasicsConfigured,
    bool IsComplete,
    string DeploymentMode,          // saas | self_host_lite | self_host_full
    string GuidanceLevel,           // novice | expert (current default)
    string? StreamerDisplayName,    // null until connected
    string? BotDisplayName);        // null until bound

public sealed record SetupRecommendationDto(
    string DeploymentMode,
    bool DockerDetected,
    GuidanceLevel RecommendedGuidance,     // expert if Docker else novice
    string RecommendedDbProvider,          // postgres if Docker else sqlite (self-host); fixed postgres on saas
    int HostCpuCores,
    int HostMemoryMb,
    bool CustomBotAllowed,                 // AllowsCustomBotName for this tier/profile
    string SharedBotLogin);                // the platform bot login offered as the default

public sealed record ConfigureBasicsRequest(
    string? DbProvider,             // self-host only: "postgres" | "sqlite"; ignored on saas
    string BotPrefix,               // 1–8 chars, default "!"
    string DefaultLanguage,         // "en" | "nl"
    string Timezone);               // IANA, validated

public sealed record BotIdentityChoiceResultDto(
    BotIdentityChoice Choice,
    string? BotOAuthStartUrl,       // non-null only when Custom (hand-off to identity-auth bot OAuth)
    string? BoundBotLogin);         // non-null when Shared (already bound) 
```

---

### 5. Controller endpoints

`SystemController` (`NomNomzBot.Api/Controllers/V1/`), `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/system")]`, responses `StatusResponseDto<T>`. This spec owns the **setup** surface of `SystemController`; `/health*` is the health-check middleware (platform-conventions, not a controller action) and `tts-voices` is `TtsController`'s (tts.md) — they are **not** redefined here.

| Route | Verb | Request | Response | Auth |
|---|---|---|---|---|
| `/system/setup-status` | GET | — | `StatusResponseDto<SetupStatusDto>` | **Anonymous** (the client entry-gate; reveals only setup progress, no secrets) |
| `/system/setup/recommendation` | GET | — | `StatusResponseDto<SetupRecommendationDto>` | Anonymous (first-run defaults; self-host LAN / SaaS pre-auth) |
| `/system/setup/guidance` | PUT | `{ level }` | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer principal |
| `/system/setup/basics` | PUT | `ConfigureBasicsRequest` | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer · `setup:write` |
| `/system/setup/bot-identity` | POST | `{ choice }` | `StatusResponseDto<BotIdentityChoiceResultDto>` | `[Authorize]` streamer · `setup:write` |
| `/system/setup/complete` | POST | — | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer · `setup:write` |

> The streamer/bot **OAuth login + callback** endpoints are owned by `identity-auth.md §5` (`AuthController`) — the wizard links to them and then polls `setup-status`; they are not re-declared here. New management action key **`setup:write`** (`management`, Broadcaster 40, Low, non-grantable) is added to `roles-permissions.md §7.1` (self-host single-operator is Broadcaster by definition).

---

### 6. Pipeline actions

**None.** Setup is an instance-lifecycle concern, not a per-command step.

---

### 7. DI registration

`AddSystemSetup(this IServiceCollection)` from `AddInfrastructure`.

| Interface | Impl | Lifetime | Notes |
|---|---|---|---|
| `ISetupService` | `SetupService` | Scoped | Reads `IDeploymentProfileService.Current` + host-capability probe; writes `DeploymentProfile`/`Channels`/`UserPreferences` via `IUnitOfWork`; emits events via `IEventBus`. |
| `IEventHandler<ChannelOnboardedEvent>` | `SetupAdvanceOnStreamerConnectHandler` | Scoped | Recomputes/advances stage when identity-auth reports a streamer connect (SaaS instant-value: ensures the bot-join + default built-ins fire). |
| `IEventHandler<BotAccountAuthorizedEvent>` | `SetupAdvanceOnBotConnectHandler` | Scoped | Advances stage when a custom bot finishes OAuth. |

No deployment-profile adapter pair — the setup flow is identical across profiles; only the *recommendations* differ (computed from the live profile + probe).

---

### 8. Dependencies

In-box + existing primitives only — no new third-party. `IDeploymentProfileService` + host-capability probe (platform-conventions), `IIntegrationService`/OAuth (identity-auth), `IBillingTierService.AllowsCustomBotName` (monetization-billing), `IEventBus`, `IUnitOfWork`, `TimeProvider` (for `SetupCompletedAt`).

---

### 9. Decisions (resolved)

- **Setup status is the single client entry-gate**, anonymous-readable, computed (lowest-unmet-stage), with one persisted terminal marker (`DeploymentProfile.SetupCompletedAt`). No redundant per-step state table.
- **One setup API, three presentations** (desktop/web/CLI) — surfaces render the same `ISetupService` flow; no surface-specific logic.
- **Guidance level is an explicit Simple/Advanced choice** (Docker-pre-selected, never silent), seeded to `DeploymentProfile.DefaultGuidanceLevel` and the live per-user `UserPreferences.GuidanceLevel`.
- **Bot identity choice is sequenced here but OAuth is owned by identity-auth**; custom-bot allowance gates on `AllowsCustomBotName` (SaaS premium / self-host free).
- **Fail-closed completion** — cannot mark complete without a connected streamer; streamer connect is always step one (establishes the gating principal).

## editor-ux-rules

Binding for every slice of the 2026-10-06 editor overhaul (SHORTCOMINGS-EXECUTION-PLAN.md, section
"OWNER REQUEST 2026-10-06"). A slice names the rule numbers it serves; its Done-when includes the rule's
check. The Sleak skill and frontend-design-system.md still decide tokens and hierarchy.

Goal: "CodePen goes VS Code" for streamers who are not programmers, with power-user depth.
Rules ranked by impact. Each rule has a principle, a rule, and a check.
Check type: P = person walks through it, S = script or UI test can run it.

### Evidence status
Fetched and read this run:
- Nielsen 10 heuristics: https://www.nngroup.com/articles/ten-usability-heuristics/ (all 10 names confirmed)
- Bret Victor, Learnable Programming: https://worrydream.com/LearnableProgramming/ (read vocabulary, follow flow, see state, create by reacting, create by abstracting)
- Doherty threshold 400 ms (Doherty and Thadani, IBM Systems Journal 1982): https://lawsofux.com/doherty-threshold/
- Sleak skill files read: SKILL.md, ux.md, content-copy.md, components.md, principles.md (C:/Users/patri/.claude/skills/sleak/references/).
- frontend-design-system.md section 4 (catalogue) read. Existing patterns it lists: ConfirmDialog, InlineError, PipelineBindPicker, FileTree, ResizableSplit, TemplateHelpersDialog, Tooltip, Combobox, Skeleton, Toast (file lines 242-260).

Cited from known literature, NOT re-fetched this run (check before quoting):
- Hick 1952 / Hyman 1953 (Hick's law); Fitts 1954; Shneiderman 1983 "Direct manipulation" (IEEE Computer);
  Sweller 1988 cognitive load theory; Sweller and Cooper 1985 worked-example effect;
  Zeigarnik 1927; Hull 1932 goal-gradient; Kivetz et al. 2006 (goal gradient in loyalty cards);
  Miller 1956 (7 +/- 2, weak evidence, use Cowan 2001 "4 chunks" instead);
  Jakob's law (NN/G); Norman, "The Design of Everyday Things" (affordances, mapping, feedback).

### Ranked rules

#### Tier 1: first minute and feedback loop (highest impact)

1. Never show a blank editor. [Recognition over recall; Nielsen 6; Zeigarnik]
   Rule: a new or empty script/pipeline shows a starter picker (3 to 5 real starters, e.g. "Welcome new follower", "Shoutout on raid") plus "Start empty".
   Check (S): open the editor with an empty doc; assert the picker exists and no empty text area is focused. (P): a first-time user gets to a running starter in 2 clicks.

2. Every starter and every action card has a filled, runnable example. [Worked-example effect, Sweller; Victor "create by reacting"]
   Rule: picking a starter yields a working result that already does something visible; the user edits it, never writes from zero.
   Check (S): for each starter in the catalogue, run it against a test event; assert it produces output without edits.

3. Preview updates within 300 ms of a change. [Doherty 400 ms; Nielsen 1; Victor immediate connection]
   Rule: preview, validation and output refresh within 300 ms of the last keystroke or drag (debounce <= 150 ms). Slower work shows a progress state within 100 ms.
   Check (S): UI test types a char, measures time to preview repaint, p95 < 300 ms. Fail the test above 400 ms.

4. Edits, drags and toggles respond within 100 ms. [Doherty; Sleak ux.md rule 6; Shneiderman: rapid, incremental, reversible]
   Rule: pressed state, spinner or optimistic update on every action.
   Check (S): measure input-to-first-paint on every button and node drag; p95 < 100 ms.

5. An error points to the exact place and offers the fix. [Nielsen 9; Sleak content-copy rule 6]
   Rule: error text = what failed + what to do, in plain words, with the line (code) or the node (pipeline) highlighted. A one-click fix when one exists ("Add missing variable {user}"). No "Oops", no stack traces as the main message.
   Check (S): feed 10 known-bad scripts and 10 broken pipelines; assert each error has a location and a fix text, and no banned words. (P): read only the message; can you fix it?

6. Edits are reversible: undo/redo everywhere, and a safe test mode. [Nielsen 3 and 5; Shneiderman reversibility]
   Rule: Ctrl/Cmd+Z works for text, node moves, deletes, and property changes. "Test run" never posts to real chat unless the user picks "Run live". Delete shows undo toast, not a modal, for anything restorable.
   Check (S): do 20 mixed actions, undo 20, assert the doc equals the start. Run test mode, assert zero outbound chat calls.

7. Unsaved or lost work cannot happen silently. [Nielsen 5; Sleak ux.md rule 7]
   Rule: autosave draft locally every change; leaving with unsaved edits warns; an error never clears the editor; draft vs live is always visible ("Draft", "Live").
   Check (S): force a save error and a reload; assert content restored. (P): kill the tab; reopen; work is back.

#### Tier 2: structure and learnability

8. Plain words first, code words on demand. [Nielsen 2 match real world; Victor "read the vocabulary"]
   Rule: nodes and actions use streamer language ("When someone follows", "Say in chat"), not API names (channel.follow, SendMessage). The technical name sits behind a "show code" toggle.
   Check (S): lint every user-visible node/action label against a banned-term list (event ids, namespaces). (P): 5 non-coders name what each card does; 4 of 5 right.

9. One-line plain description on every action card and variable. [Recognition over recall; Nielsen 6 and 10]
   Rule: every card, trigger and template variable shows <= 1 line of plain description on hover and in the picker, with a live sample value ("{user} = Stoney_Eagle").
   Check (S): for every registered action/variable, assert description non-empty, <= 100 chars, and sample value present.

10. Pickers, not typing, for anything with a closed set. [Recognition over recall; Hick; existing Combobox/EntityPickerField]
    Rule: user names, rewards, sounds, scenes, commands, variables are picked from searchable lists, never typed as raw ids. Autocomplete on `{` shows variables. A typed value that is not in the set is flagged immediately.
    Check (S): scan editor property schemas; any string field bound to a known entity type must use a picker component. Grep for raw text fields with ids.

11. Progressive disclosure: simple view by default, full power one click away. [Progressive disclosure, Nielsen 7 and 8; Sweller cognitive load]
    Rule: three layers: (a) Simple form/blocks, (b) pipeline graph, (c) full code editor with VS Code features (find, multi-cursor, minimap, command palette). Switching layers keeps the same document. Advanced node options sit under "More options", collapsed.
    Check (S): default view of a new action shows <= 5 visible fields. (P): a power user reaches Ctrl+Shift+P and multi-cursor without leaving the page.

12. Limit choices per decision point. [Hick's law; Sleak "cap visible lists at five"]
    Rule: add-node menu shows <= 7 grouped categories, with search; each category <= 7 items before scrolling, with "Recent" and "Suggested next" on top. Toolbars: one primary action per group (Sleak core rule 1).
    Check (S): count top-level items in add menu and toolbar; fail above 7. Count filled-primary buttons per group; fail above 1.

13. Direct manipulation of the pipeline. [Shneiderman 1983; Victor "see the state"]
    Rule: drag to connect, drag to reorder, click a node to edit in place; the thing you touch is the thing that changes. Invalid connections refuse with a reason on hover, before drop (error prevention). Show the data on each link from the last test run.
    Check (S): UI test drags a valid and an invalid connection; assert valid connects, invalid shows reason without mutating the graph. (P): last test values visible on links.

14. Follow the flow: step-through of a test run. [Victor "follow the flow" and "see the state"]
    Rule: "Test" runs with a sample event; each node lights up in order and shows its input and output. A failing node stops the run and shows why.
    Check (S): run a 5-node test; assert 5 ordered node-status events and per-node input/output payloads recorded.

15. Dangerous actions are guarded in proportion to harm. [Nielsen 5; Sleak ux.md rule 2]
    Rule: ban, timeout, spend points, post to chat, delete are marked with a clear risk label on the card. Destructive buttons are demoted until the point of no return; the confirm names the action ("Delete pipeline 'Raid welcome'"). Mass-effect actions show blast radius (how many users/channels) before saving.
    Check (S): for each action flagged dangerous, assert risk label and confirm text contains the object name. (P): try to delete by accident; fail to.

#### Tier 3: onboarding and motivation

16. Goal-gradient setup checklist, not a tour. [Hull 1932 goal gradient; Kivetz 2006; Zeigarnik; Sleak "show don't tell"]
    Rule: first run shows a numbered checklist of at most 4 steps with visible progress ("2 of 4"), starting pre-completed where honest (e.g. step 1 done by picking a starter). No pop-over tour that blocks the editor. One next step at the end.
    Check (S): first-run state has <= 4 steps, a progress indicator, and no blocking modal. (P): time-to-first-working-automation under 3 minutes, measured with 5 new users.

17. Immediate first win: a first result visible before any setup. [Victor "create by reacting"; Doherty]
    Rule: preview/test works with sample data without any account link or channel setup; real data swaps in later.
    Check (S): with a fresh account and no integrations, a starter's Test shows output.

18. Create by abstracting: concrete first, variables later. [Victor "create by abstracting"; Sweller fading]
    Rule: user can type a literal ("Thanks Stoney!"), then click a word to turn it into a variable ({user}). Same for repeated nodes: "make this reusable".
    Check (P): replace a literal with a variable in <= 2 clicks. (S): UI test of the click-to-variable action.

19. Contextual help beats a docs page. [Nielsen 10; Sleak "help text <= 1 line"]
    Rule: every card has a "?" that opens a short example in place; the docs link opens the single-topic page for that card. Empty states explain what goes here and offer the first action.
    Check (S): every card type has a help example id; every empty state has a primary action button.

#### Tier 4: interaction mechanics and consistency

20. Large, close targets; keyboard for everything. [Fitts's law; Sleak components.md; Nielsen 7]
    Rule: pointer targets >= 32 px on desktop, >= 44 px on touch; gaps between adjacent buttons >= 8 px; the action sits beside the thing it acts on (node toolbar on the node). Every action reachable by keyboard; shortcuts shown in tooltips; command palette lists all actions.
    Check (S): measure hit boxes in UI test; run an a11y audit; assert each registered action has a palette entry.

21. Consistency and standard patterns. [Nielsen 4; Jakob's law]
    Rule: VS Code keybindings in the code editor (Ctrl+S, Ctrl+F, Ctrl+Z, Ctrl+/); node-editor conventions (space-drag pan, scroll zoom, Delete removes). Same component for the same job across both editors. Only shadcn catalogue components, no hardcoded colors or dp.
    Check (S): keybinding table test; the design-system enforcement test (spec section 8) passes. (P): a VS Code user needs no keybinding lookup.

22. Status is always visible. [Nielsen 1]
    Rule: a persistent status line shows saved/saving/error, draft/live, connected/disconnected, and run state. Layout does not shift when states change (reserve space).
    Check (S): screenshot diff of state transitions shows no layout shift; assert status element exists in every editor state.

23. Validation timing: on blur or pause, not per keystroke, except where inline helps. [Sleak ux.md forms; Nielsen 9]
    Rule: syntax squiggles after a 300-500 ms pause; field errors on blur; inline immediately only for character limits and name clashes. Errors keep the user's input.
    Check (S): type a half-written value; assert no error until pause/blur; assert input intact after the error.

24. Cognitive load: one thing in focus, chunks of about 4. [Cognitive load theory, Sweller 1988; Cowan 2001]
    Rule: the properties panel shows only the selected node; groups of related fields in chunks of <= 5; long pipelines can collapse into a named group; the canvas offers auto-layout. No more than 1 accent-filled element in view (Sleak scarce accent).
    Check (S): count visible fields per panel (<= 7 incl. collapsed headers) and accent-filled elements per screen (<= 1). (P): 5-node and 30-node pipeline both stay readable.

25. Action-first copy with concrete numbers. [Sleak content-copy; Nielsen 2]
    Rule: buttons are verb + object ("Save draft", "Test run"), headlines name the task, no filler words ("simply", "just"), no "Oops". Specific limits stated ("Max 500 characters").
    Check (S): lint all editor strings against banned list (Get started, Submit, Oops, Please, simply, just) and require verb-first on primary buttons.

### Handling the two audiences
- Streamers: rules 1, 2, 8, 9, 10, 13, 14, 16, 17 carry them. Default layer is (a) or (b).
- Power users: rules 11, 20, 21 carry them. Layer (c) must feel like VS Code: no capability removed by the simple layers.
- Never fork the document: one source of truth, three views (rule 11).

### Suggested acceptance script (one gate)
A single UI test suite "editor-ux-gates" covering the S checks: timing (3, 4), starter/example runs (1, 2), error shape (5), undo (6), label lint (8, 25), description coverage (9), picker coverage (10), add-menu counts (12), a11y and targets (20), design-system enforcement (21). P checks go in a one-page 5-person walkthrough run before each editor release.

### Not checked
- Whether the current editors already meet any rule (no code audit done in this task).
- The exact latency of the current Wasm preview path.
- Sources under "cited from known literature" were not re-fetched.
