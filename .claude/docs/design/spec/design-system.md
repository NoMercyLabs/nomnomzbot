# Spec: design system (shadcn new-york)

> Merged on 2026-12-13 from 3 files. Design system style guide, component catalogue and Figma rules. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/frontend-design-system.md` (2026-12-04)
- `design/spec/frontend-design-system.catalogue.md` (2026-09-30)
- `design/spec/figma-design-system-rules.md` (2026-10-28)

<!-- merged-from: design/spec/frontend-design-system.md | last change 2026-12-04 -->

# Frontend Design System — the style guide (zero improvisation)

**Status:** Implementable. This is the binding style guide for the NomNomzBot dashboard. Every visual
decision is decided here; a contributor never invents a color, radius, spacing, variant, or component.

**Area:** the design layer of the KMP + Compose Multiplatform dashboard — tokens, theming, the
component catalogue, and the rules that make UI generation **mechanical, not creative**. Sits under
`core/designsystem/`. Companion to `frontend.md` (locked interface spec), `frontend-structure.md`
(placement rulebook), and `frontend-data-layer.md` (query engine).

**Conventions:** `commonMain`-first with full `wasmJs` parity; explicit types; one public type per
file; package == folder path; PolyForm Noncommercial header on every `.kt`. Components read **tokens only** — never a
raw hex, `Color(0x…)`, or `.dp` literal (test-enforced, §8).

**Sleak applies.** The design system says which token; the `sleak` skill says which element wins attention. Both are the design bar (D7) — load `sleak` before writing any UI.

---

## 0. Decisions (binding)

- **DS1 — shadcn is the design source of truth.** The previous Figma file is discarded; we do **not**
  treat Figma as canonical. We port **shadcn/ui** to Compose 1:1: its token contract, its component
  set, its variant/size/state model. A fresh Figma may later be minted *from* this spec, never the
  reverse. (Supersedes CLAUDE.md's "Figma is the source of truth" for the dashboard.) Figma is
  **non-canonical**; `figma-design-system-rules.md` is a **reference note** for reading Figma input, not a
  spec.
- **DS2 — Style = New York.** shadcn's `default` style is deprecated; we use **new-york** (tighter
  padding, smaller radii, subtler shadows) — the right density for a data dashboard.
- **DS3 — Closed token contract, copied verbatim from shadcn.** The token set in §1 is exactly
  shadcn's (Tailwind v4 / **OKLCH**). No token is added, renamed, or dropped without editing this
  spec. Encoded as one immutable Compose `Tokens` object behind `LocalTokens`.
- **DS4 — Neutral base.** Static tokens use shadcn's published **Neutral** theme (achromatic,
  `oklch(L 0 0)`), generated from shadcn's canonical CSS and committed — never hand-tuned (§1.2).
- **DS5 — The accent is dynamic *and contextual*, derived from the current theme subject's Twitch chat
  color.** The **theme subject** is whoever the screen is about — the signed-in user by default, the
  viewed **broadcaster/viewer** on their page. A deterministic OKLCH function maps the subject's chat
  color onto the accent token family **app-wide** (the whole shell), kept a **subtle delight** by the
  chroma clamp; it **crossfades** on subject change and **reverts to the signed-in user on leave**.
  Pure function, same input → same output, fixed fallback (§2, §3).
- **DS6 — Light + dark, both, now.** Same token names overridden per scheme; runtime switch without
  restart; System / Light / Dark, persisted (§3).
- **DS7 — Component base chosen for correctness, per component.** Each component is built on whichever
  primitive is *most correct* — a themed **Material3** wrapper or raw **Compose Foundation** — and the
  choice is recorded in the catalogue manifest (§4). Visuals are bespoke via tokens; **accessibility
  and interaction correctness (focus, keyboard, semantics) are non-negotiable** and never traded for
  visual purity.
- **DS8 — Variants are data, not conditionals.** Every component exposes shadcn's exact variant/size
  enums; a **pure resolver** `resolve(variant, size, state, tokens) → Style` returns the exact token
  set. No `if (variant == …)` styling at call sites (§4.2).
- **DS9 — Closed catalogue, as-needed growth.** Components live in one folder, named exactly as
  shadcn. New components are added when a screen needs them (Rule of Three over speculative ports),
  each faithful to shadcn's spec. One component = one file (§4). The catalogue has two tiers:
  **Components** (shadcn 1:1) and **Patterns** (app composites built from components — same folder,
  same token/variant rules, listed in `catalogue.md` "Patterns").
- **DS10 — Icons are the designer's pack, set-agnostic at the call site.** Components reference a typed
  `IconKey` resolved by an injected `IconSet`. The **delivered designer pack** (4 styles × ~1,574
  24×24 stroke glyphs) is the primary set, **style = Line**; **Lucide** stays a fallback for any
  semantic gap. No component hardcodes an icon path; switching style is one registry line (§7).
- **DS11 — A test enforces the rules it can decide** (§8): `DesignSystemStyleGuardTest` (`jvmTest`) fails
  on new raw color/`dp` literals in feature screens and on raw Material3 controls that bypass the
  catalogue. Rules a static check cannot decide (hierarchy, copy, spacing choices) stay review rules.

---

## 1. Tokens — the contract

### 1.1 The closed token set (verbatim shadcn, Tailwind v4 / OKLCH)

Every token below exists in **both** `:root` (light) and `.dark`. Encoded as a Compose immutable
holder; components read them through `LocalTokens.current`.

| Group | Tokens | Role |
|---|---|---|
| Surface | `background` · `foreground` | app canvas + default text |
| Card | `card` · `card-foreground` | raised surfaces |
| Popover | `popover` · `popover-foreground` | overlays/menus |
| **Accent family (dynamic, §2)** | `primary` · `primary-foreground` · `ring` | primary actions + focus ring |
| Secondary | `secondary` · `secondary-foreground` | secondary buttons/badges |
| Muted | `muted` · `muted-foreground` | subdued surfaces + hint text |
| Accent (hover) | `accent` · `accent-foreground` | hover/active **surface** (stays neutral) |
| Destructive | `destructive` · `destructive-foreground` | dangerous actions |
| Lines | `border` · `input` | dividers + field outlines |
| Charts | `chart-1` … `chart-5` | data-viz series |
| Syntax | `syntax-comment` · `syntax-keyword` · `syntax-string` · `syntax-number` · `syntax-type` · `syntax-function` · `syntax-tag` · `syntax-attribute` | code editor token colors (below) |
| Sidebar | `sidebar` · `sidebar-foreground` · `sidebar-primary` · `sidebar-primary-foreground` · `sidebar-accent` · `sidebar-accent-foreground` · `sidebar-border` · `sidebar-ring` | left-nav shell |
| Radius | `radius` | base corner radius |

> **Dynamic vs static.** The **accent family** (`primary`, `primary-foreground`, `ring`,
> `sidebar-primary`, `sidebar-primary-foreground`, `sidebar-ring`) is produced by the chat-color
> function in §2. Everything else is **static neutral** (§1.2). The neutral `accent`/`accent-foreground`
> hover tokens deliberately stay neutral so color reads as an accent, not a wash (DS5).

**Syntax tokens (code editor).** The code editor paints code with these tokens only; plain code is
`card-foreground`. They are calm hues (chroma 0.13 or less in dark, 0.16 or less in light), never the
accent, and each is at least 4.5:1 on `card`, comments included. `components/code-editor/monaco/syntax-scopes.ts`
maps the TextMate scopes onto them; `syntax-scopes.spec.ts` fails when a token is missing from a theme.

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

### 1.2 Token values — generated, never transcribed

Static neutral values are **generated** from shadcn's published **Neutral** theme at the version pinned in
`gradle/libs.versions.toml` (key `shadcn`) — the `neutral` block of shadcn's `index.css` at that tag —
by a Gradle task **`generateDesignTokens`** into a committed `TokensNeutral.kt` (`// <auto-generated />`, **never hand-edited**) —
the same "generated from the canonical source, committed, not transcribed" rule the backend uses for
the Helix client. Representative values from shadcn (illustrative, not the authority):
`background: oklch(1 0 0)` (light) / `oklch(0.145 0 0)` (dark); `foreground: oklch(0.145 0 0)` /
`oklch(0.985 0 0)`; `primary: oklch(0.205 0 0)` ← **overridden at runtime by §2**.

OKLCH is not a native Compose color space, so a small pure util `oklch(l, c, h, a) → Color` converts
OKLCH → sRGB once at theme-build (OKLab → linear-sRGB → gamma). It lives in `core/designsystem/color/Oklch.kt` and **pins the exact pipeline** (so two implementers
produce identical colors): **Björn Ottosson's published OKLab↔linear-sRGB matrices** (the canonical
`M1`/`M2` constants), the **standard sRGB piecewise transfer function**
(`x ≤ 0.0031308 ? 12.92·x : 1.055·x^(1/2.4) − 0.055` — *not* a 2.2 approximation), an explicit
**out-of-gamut rule** (after `L`/`C`/`H` are set, if any linear-sRGB channel ∉ `[0,1]`, reduce `C`
toward 0 by bisection to tolerance `ε = 1e-4` until in gamut), and **8-bit channel rounding**.

**Contrast overrides (the only hand-set values).** `generateDesignTokens` applies one pinned override
list after it reads shadcn, so `TokensNeutral.kt` stays generated. Each entry carries the failing
contrast it fixes. Today it has one entry: light `muted-foreground` is `oklch(0.5 0 0)`, not shadcn's
`oklch(0.556 0 0)`. On the zebra row and `muted` fills, 0.556 gives about 4.4:1, under the WCAG AA 4.5:1
bar that axe-core enforces in the mockup gate (owner 2026-10-12: "make sure everything passes the a11y
quality bar").

### 1.3 Radius, spacing, typography — also pinned (no Tailwind to lean on)

shadcn ships only color + `--radius`; Tailwind supplied spacing/type. Since we have no Tailwind, those
scales are pinned here too, so nothing is improvised:

- **Radius:** base `radius = 0.625rem (10dp)`; derived `sm = radius−4`, `md = radius−2`, `lg = radius`,
  `xl = radius+4` (shadcn v4 calc set; offsets in **dp** — sm -4, md -2, lg +0, xl +4). Exposed as `Tokens.radius.{sm,md,lg,xl}`.
- **Spacing:** a fixed 4dp-based scale `Space.{s0,s0_5,s1,s1_5,s2,s3,s4,s6,s8,s12,s16,s24}` (legal Kotlin names; resolved dp: 0,2,4,6,8,12,16,24,32,48,64,96) (Tailwind's numbers
  ×4dp). No raw `.dp` in components — only `Space.*`.
- **Shell line:** the sidebar's top block and the page header are both `Space.s16` (64dp) tall, so their
  bottom borders form one unbroken divider line across the window. Anything added to either block
  (the admin way back, the channel switcher) fits inside that height or moves into the list below it.
- **Typography:** a fixed type scale (`xs 12/16`, `sm 14/20`, `base 16/24`, `lg 18/28`, `xl 20/28`,
  `2xl 24/32`, `3xl 30/36`, `4xl 36/40` — size & line-height both in `sp`, letter-spacing `0`, default weight `normal 400`) with weights `{normal 400, medium 500,
  semibold 600, bold 700}`. **Font = Inter** (bundled, open-source, wasm-safe) as the `FontFamily`
  token — swapped in one place only if the designer ships a brand font. Inter is Latin-only, so the
  same `FontFamily` also bundles five Noto Sans faces (core + Arabic/Thai/SC/KR, all SIL OFL 1.1) as a
  glyph-fallback cascade — chat text and viewer-entered content can be in any script regardless of the
  app's own `en`/`nl` UI language, and Skia/Wasm has no system fonts to fall back to otherwise (owner
  punch list §10; `appTypography()` in `core/designsystem/theme/Typography.kt`). The family also carries an **emoji face**, chosen live by the operator's persisted `EmojiStyle` preference (`core/emoji/`, picker in Settings): `Color` (default) = Twemoji COLR (`twemoji_color.ttf`); `Monochrome` = Noto Emoji (`noto_emoji.ttf`), the fallback for a browser/Skia build that cannot render COLR glyphs and would show colored emoji as boxes (`appTypography(colorEmoji)`). Exposed as
  `Typography.*`; no inline `TextStyle`.

---

## 2. Dynamic accent — the chat-color algorithm

The signature feature: the app quietly wears the **current theme subject's Twitch chat color** (§3) —
your own by default, a broadcaster's or viewer's on their page. Deterministic, accessible, subtle.
The function itself is **subject-agnostic** — it maps a hex to tokens; §3 decides whose hex feeds it.

```
accentFor(chatColorHex: String?, scheme: Scheme): AccentTokens
```

**Inputs.** The active theme subject's Twitch name color (Helix `GET chat/color`, resolved by user id
through a cached `useChatColor(userId)` query, §3) as a hex; `null` when the subject has no color set
(the §3 fallback chain handles it).

**Algorithm (pure, deterministic):**
1. Parse hex → sRGB → **OKLCH** `(L, C, H)`. Accept exactly `#?[0-9a-fA-F]{6}`
   (case-insensitive, optional leading `#`, trimmed); anything else (incl. `null`, empty, `#RGB` short
   form) is a **parse-fail**, resolved **upstream** by §3.1's fallback chain to a non-null hex *before*
   this function runs — `accentFor`'s own last-resort guard on a still-bad input is the Twitch-purple
   seed `#9146FF` (DS5 fallback).
2. **Subtlety clamp:** `C' = min(C, C_MAX)` — chroma ceiling keeps it elegant, never neon.
3. **Role + scheme lightness (fixed constants, not derived from input):** set `L` per token/scheme
   from the constants table so brand hue varies but contrast/brightness never wanders:

   Output hue **`H` = the input's `H`, unchanged** (the fallback path uses the hue of `#9146FF`); `H` is
   never clamped or quantized.

   | Token | Light `L` | Dark `L` | Chroma |
   |---|---|---|---|
   | `primary` | `L_PRIMARY_LIGHT` | `L_PRIMARY_DARK` | `C'` |
   | `ring` · `sidebar-ring` | `L_RING_LIGHT` | `L_RING_DARK` | `C'` |
   | `sidebar-primary` | = primary | = primary | `C'` |

4. **Foregrounds by contrast, not by guess:** the two candidates are **`oklch(0.985 0 0)`** (near-white)
   and **`oklch(0.205 0 0)`** (near-black). Compute the WCAG 2.x contrast ratio `(L1+0.05)/(L2+0.05)`
   (sRGB relative luminance) of each against the resolved `primary`; pick the side that clears
   **≥ 4.5:1**. If **both** clear → prefer near-white; if **neither** does (possible after the clamps) →
   pick the **higher-contrast** side. `primary-foreground` and `sidebar-primary-foreground` take this result.
5. Emit `AccentTokens`; the theme overlays them onto the §1 neutral set.

**Constants — locked defaults** (one table in `AccentConstants.kt`; the *algorithm* is fixed and these
are the canonical values — adjusting a number in that one file is a tuning, not a design change):
`C_MAX = 0.12`, `L_PRIMARY_LIGHT = 0.55`, `L_PRIMARY_DARK = 0.62`, `L_RING_LIGHT = 0.55`,
`L_RING_DARK = 0.62`, fallback seed `#9146FF`, WCAG contrast floor `4.5`.

**Determinism guarantees:** no randomness, no time; identical `(hex, scheme)` → identical tokens; the
function is unit-tested with a fixed table of input colors → expected OKLCH outputs and a contrast
assertion (the foreground always clears the floor).

**Recompute trigger:** the theme recomputes when **`ThemeSubjectStore.subject` changes, when the resolved subject color (`useChatColor`) settles, or when the scheme changes**
— a recomposition, not a restart.

---

## 3. Theming, the theme subject & scheme switching

- **`NomNomzTheme { content }`** is the single theme root. It builds the active `Tokens` from
  `(scheme, accentFor(subjectColor, scheme))` and provides `LocalTokens`, `LocalScheme`,
  `LocalSpacing`, `LocalTypography`. Screens never build a theme — the **whole app** wears one accent
  at a time.

### 3.1 The theme subject (contextual accent)

The accent's source is the **active theme subject** — whoever the current screen is about. Held by a
`ThemeSubjectStore` (global Koin `Store` singleton, `core/designsystem/theme/`) exposing
`val subject: StateFlow<String?>` (the subject user id; `null` = default), `fun push(userId)`, and
`fun clearIf(userId)`. The signed-in user id (the default subject + the fallback rung) comes from
`SessionStore.userId` (`core/connection`):

- **Default subject = the signed-in user.** Your dashboard, settings, and lists wear your color.
- **A subject-bearing screen overrides it.** A broadcaster page / viewer profile uses the
  `ThemeSubject(userId)` composable effect: on enter it `push(userId)`; on dispose it
  **`clearIf(userId)`** — resets only if the current subject still equals the one it set (avoids the
  enter-B-before-dispose-A nav race) → the
  accent **reverts to the signed-in user**. **One subject app-wide at a time** — a list of users does
  **not** per-item theme; opening an individual profile is what sets the subject.
- **Resolution.** `useChatColor(userId): Query<String?>` is a thin query hook (lives in
  `feature/community/data/` — it backs profiles) keyed `QueryKey.of("chat-color", userId)` with
  `QueryDefaults.static`, fetching Helix `GET chat/color` via the channel facade; it rides the
  QueryClient (`frontend-data-layer.md`), so revisiting a profile is instant.
- **Fallback chain** when a subject has no color: → the **signed-in user's** color → the Twitch-purple
  seed (§2). Never an abrupt neutral.
- **Whole-app scope, kept subtle.** The subject color flows into the accent family **including the
  sidebar accent tokens** (`primary`, `ring`, `sidebar-primary`, `sidebar-ring`); neutral surface
  tokens are unchanged (no surface tint — neutral surfaces stay neutral). The chroma clamp (§2) keeps even an app-wide reskin a *subtle delight*, not a flood.
- **Crossfade.** On subject change the accent token **colors animate** (`animateColorAsState`,
  **300 ms `FastOutSlowInEasing`** — one constant) so the app gently shifts hue; **reduced-motion → instant snap**
  (accessibility) — detected via an `expect fun prefersReducedMotion(): Boolean` seam (web:
  `matchMedia('(prefers-reduced-motion)')`; desktop: OS query, default `false`) in `core/designsystem`.
  The `*-foreground` tokens **snap** rather than fade (avoids low-contrast mid-colors).

### 3.2 Scheme switching

- **Scheme source:** `System` (follows OS) by default, overridable to `Light`/`Dark`; persisted in app
  prefs, applied at runtime (recompose, no restart) — verified on desktop **and** web (no
  `Locale.setDefault`-style global mutation; wasm-safe).
- **Material3 interop (DS7 wrapped components):** the theme derives an M3 `ColorScheme` from our tokens
  and wraps content in `MaterialTheme` so Material-based components inherit our tokens. Feature code
  still reads `LocalTokens`, never `MaterialTheme.colorScheme` directly (§8).

---

## 4. Component catalogue & taxonomy

### 4.1 Placement & faithfulness

- One component = **one file**, `core/designsystem/component/<Name>.kt`, **named exactly as shadcn**
  (`Button`, `Select`, `Dialog`, …). PolyForm Noncommercial header, explicit types, one public composable + its enums.
- Each component mirrors shadcn's **variants, sizes, and states** verbatim. The catalogue manifest
  (`catalogue.md` beside the components) is the closed list:

| Component | Variants | Sizes | States | Base (DS7) |
|---|---|---|---|---|
| Button | default · destructive · outline · secondary · ghost · link | sm · default · lg · icon | default · hover · focus-visible · active · disabled · loading | Foundation |
| Input | (single) | sm · default · lg | default · focus · disabled · invalid | Foundation (`BasicTextField`) |
| Checkbox · Switch · RadioGroup | (single) | default | default · checked · focus · disabled | M3-wrapped (a11y) |
| Select · DropdownMenu · Combobox¹ | (single) | default | open · focus · disabled | M3-wrapped (menu semantics) |
| Dialog · Sheet · Popover · Tooltip | (single) | — | open · closed | Foundation + `Popup`/`Dialog` |
| Card · Badge · Alert · Separator · Skeleton · Avatar · Progress | shadcn's | — | — | Foundation |
| Tabs · Table · ScrollArea · Slider · Toast² | shadcn's | — | per shadcn | mixed (recorded per row) |

> **`catalogue.md` is the authority** (ships with this spec as `frontend-design-system.catalogue.md`);
> the table above is a readable summary — the full per-component variant/size/state/base enumeration is
> in `catalogue.md`. ¹ `Combobox` = `Popover` + `Command` composite (modeled on shadcn — no 1:1
> primitive). ² `Toast` is modeled on shadcn's Sonner (no JS lib ported). The **Patterns** tier (the 23 shipped app
> composites — `AppSelectField`, `AppTextField`, `ColorField`, `ConfirmDialog`, `CopyButton`,
> `CopyLinkButton`, `EntityPickerField`, `FieldPair`, `FileTree`, `GlyphButton`, `InlineError`,
> `LimitedCreateAction`, `LinkedText`, `ManageGate`, `MetricChart`, `PageHeader`, `PipelineBindPicker`,
> `ResizableSplit`, `ResourcePickerField`, `RevealableSecretField`, `SearchPickerField`,
> `ShieldModeToggle`, `TemplateHelpersDialog`) is listed in `catalogue.md`; every catalogue row is built.
>
> **No ambiguity in the shorthand.** "shadcn's" = that component's **exact** published variant/size set
> in shadcn (a deterministic external source, transcribed verbatim, version-pinned); a base of
> "mixed / recorded per row" means the DS7 base (Foundation vs M3-wrapped) is **decided and written into
> `catalogue.md` before the component is built** — a component whose row is
> incomplete is a review defect. This is the **as-needed first batch** (covers setup, dashboard, commands, pipeline,
> community, moderation, rewards, timers, widgets, integrations, settings); rows are added — never
> invented ad hoc in a screen — and each grouped component gets its own fully-filled row on creation.

### 4.2 Variants as data (the CVA equivalent)

```kotlin
enum class ButtonVariant { Default, Destructive, Outline, Secondary, Ghost, Link }
enum class ButtonSize { Sm, Default, Lg, Icon }

// Pure lookup — variant/size/state in, exact token set out. No call-site conditionals.
internal object ButtonStyles {
    fun resolve(variant: ButtonVariant, size: ButtonSize, state: InteractionState, tokens: Tokens): ButtonStyle
}
```

`InteractionState` is the closed set derived from Compose's `InteractionSource` plus component flags —
`data class InteractionState(val hovered: Boolean = false, val focused: Boolean = false, val pressed: Boolean = false, val enabled: Boolean = true, val loading: Boolean = false, val invalid: Boolean = false, val selected: Boolean = false, val open: Boolean = false)`; a component passes only the flags it has. `ButtonStyle` (and each component's `*Style`) is a `data class` of resolved values (container/content/border colors, radius, padding, height).

The component composable consumes `ButtonStyle` and renders; **all** styling decisions live in the
resolver, so two call sites with the same `(variant, size)` are pixel-identical by construction.

### 4.3 Component contract (every component obeys)

- Stateless and token-driven: no data access, no Store/QueryClient reads, no business logic.
- Data in via params, events out via lambdas (UDF). A `Modifier` parameter, last, defaulted.
- Exposes only shadcn's surface; no bonus props "just in case" (YAGNI).
- **Pressable at rest** (owner 2026-10-12: "not everything is reflecting that it is a button or a link, this must be obvious to me"). Anything you can press shows it before hover: a hand cursor (`pointerHoverIcon(PointerIcon.Hand)`) and one cue — a solid fill at 3:1 or more, an edge at 3:1 or more (WCAG 1.4.11), or an underline. `Ghost` and `Link` text is full foreground tone with an underline; an icon-only `Ghost` gets the outline edge. `Outline`, `Input`, `Select`, `Switch` (off) and field edges use the `input` token, set so it reaches 3:1 on `background`, `card` and `muted` (dark `oklch(0.55 0 0)`, light `oklch(0.6 0 0)`); `border` stays for dividers. A list row hovers and takes the hand cursor only when pressing it selects or opens something; a card you can press carries a visible "Open …" link or chevron. Reference check: `.scratch/layout-mockups/base/affordance-check.js`.

---

## 5. Composition layering — components vs composables vs screens

Three tiers, one home each — the reuse/maintainability backbone the rest of the app builds on:

| Tier | Home | Knows about | Reused |
|---|---|---|---|
| **Primitive** (the catalogue) | `core/designsystem/component/` | tokens only | everywhere, all targets |
| **Pattern** (composites) | `core/designsystem/pattern/` | primitives + tokens | across features (e.g. `FormField` = Label+Input+error, `DataTable`, `EmptyState`) |
| **Feature composable** (screens/sections) | `feature/<x>/ui/` | patterns + primitives + **data** (query hooks, Stores, state-holders) | within its feature |

**Rules:** primitives and patterns **never** touch data — they receive it as parameters and raise
events as lambdas. Only feature composables (or their state-holders, per `frontend.md`'s no-ViewModel
model) read server state (`useQuery`) / global state (Stores) / local state (`remember`). This is what
makes the entire primitive + pattern layer **identical on desktop, web, and mobile**.

---

## 6. Responsive / multi-form-factor (the mobile-reuse guarantee)

- Primitives and patterns carry **no** form-factor assumptions (no fixed widths, no "phone vs
  desktop" branches). They size to their constraints.
- Screens branch layout on a **`WindowSizeClass`** with fixed width breakpoints — **Compact `< 600 dp`,
  Medium `600–839 dp`, Expanded `≥ 840 dp`** (Material's standard) — provided once at the shell. A
  screen picks a layout per size class; the components inside are unchanged.
- Consequence: shipping mobile later reuses 100% of the primitive + pattern layer and only adds
  `Compact` layouts to screens — no component rewrite. This is the "reusable for mobile" promise made
  concrete.

---

## 7. Icons

**The pack (delivered).** The designer's pack — `4 styles × 1,574 glyphs each (≈6,300 SVGs; the committed pack's file list is the exact authority — the `IconKey` enum is generated from it), all **24×24,
stroke 1.5, round caps/joins** (lucide/shadcn-class), across 59 semantic categories (`System`, `UI`,
`Arrows`, `User`, `Chat`, `Code`, `Charts`, `Player`, `Music`, `Emotes`, …) with kebab names
(`user-add`, `calendar-trash`). Source asset is committed at `app/composeApp/icons/svg/` (relocated from the delivered
`.claude/docs/design/icons.zip`); the `generateIcons` Gradle task reads it.

- **Style = Line** (the lucide/shadcn match). The four styles share one `IconKey` namespace, so
  switching to Solid/Duo/Sharp is a single line in the active `IconSet` — no call-site change. **All four
  styles expose the identical key set** — the `generateIcons` task validates parity and red-builds on a
  mismatch; any semantic gap falls through to the Lucide fallback.
- **Build-time pipeline (deterministic, committed) — the decided mechanism.** A Gradle codegen step
  converts the chosen style's SVGs → Compose **`ImageVector`**s into `core/designsystem/icon/generated/`
  (`// <auto-generated />`, never hand-edited), and **generates the `IconKey` enum from the pack's file
  list** — typo-proof and exhaustive. Codegen is the path on every target; CMP-native SVG resources are
  **not** relied upon.
- **Tinting.** Components render via the design-system `Icon(key, tint = <token>)`; the tint is applied
  as a render-time color filter, so the SVGs' **baked stroke color is overridden** — no per-file edits.
  Default tint is `foreground`; `muted-foreground` for de-emphasis; `primary` (the dynamic accent) only
  on active/selected affordances. Duo's two-path opacity renders as a one-color two-tone (the tint plus the SVG's per-path opacity);
  mapping its two layers to separate tokens is **out of scope**.
- **Resolution & fallback.** `IconSet.vector(key: IconKey): ImageVector`; the primary (designer/Line)
  set is composed over a **`LucideIconSet`** fallback so any unmapped key still resolves. **The fallback
  is built by running Lucide's open-source SVGs through the *same* codegen** (Lucide is 24×24 stroke —
  identical pipeline), so it needs **no runtime dependency** and is wasm-safe by construction. (The
  ready-made `com.composables:icons-lucide` CMP artifact is the off-the-shelf alternative; the codegen
  path is the decided one, per minimize-deps.) Components reference `IconKey` only — never a raw
  drawable or path.

---

## 8. Enforcement — a test, not a linter

There is no detekt, ktlint, CI lint step, or scaffold. The gate is `DesignSystemStyleGuardTest`
(`app/composeApp/src/jvmTest/.../core/designsystem/`), run with the other `jvmTest` tests. It fails on:

- a raw color (`Color(0x…`) or raw `N.dp` literal in `feature/**` — must use `LocalTokens` / `LocalSpacing` /
  `Typography.*`. Pre-existing literals are grandfathered per file in a baseline map: lower a number when
  you tokenize a file, never raise one;
- a raw Material3 control (`Button`, `Card`, `TextField`, `Checkbox`, `Switch`, `Slider`, `Chip`, …) imported
  in `commonMain` instead of its catalogue wrapper (the only exception is the catalogue's own `Slider.kt`
  seam);
- a `Card` nested directly inside a `Card` (Sleak concentric radius);
- a delete / ban / revoke-style button with no destructive treatment (`ButtonVariant.Destructive*`, a
  `tokens.destructive` label, or `TrashGlyph`).

Not enforced by any tool (review rules): direct `MaterialTheme.*` reads in feature code, hardcoded
strings, icons by raw path instead of `IconKey`, and component-vs-`catalogue.md` row parity.

---

## 9. Decisions (resolved)

All settled and binding:
- shadcn (new-york) is the design source of truth; Figma is not canonical (DS1, DS2).
- Closed OKLCH token contract copied verbatim from shadcn; neutral base generated + committed, never
  transcribed (DS3, DS4).
- Accent is a pure, deterministic, accessible function of the **current theme subject's** chat color,
  applied subtly **app-wide**, crossfading on subject change and reverting to the signed-in user on
  leave; fallback chain (DS5, §2, §3.1).
- Light + dark, runtime switch, System default (DS6, §3).
- Per-component base chosen for correctness and recorded; a11y/interaction non-negotiable (DS7).
- Variants are data via pure resolvers (DS8); closed catalogue, as-needed growth (DS9).
- Three-tier composition (primitive → pattern → feature); data only in the feature tier (§5).
- Form-factor-agnostic primitives + `WindowSizeClass` screens = mobile reuse (§6).
- Set-agnostic icons; designer pack primary, Lucide fallback (DS10, §7).
- What a static check can decide is enforced by `DesignSystemStyleGuardTest`; the rest is review (DS11, §8).

---

<!-- merged-from: design/spec/frontend-design-system.catalogue.md | last change 2026-09-30 -->

# Design-system component catalogue (authoritative manifest)

The **closed, authoritative list** of shadcn components ported to Compose, referenced by
`frontend-design-system.md` §4. This file is the manifest: a component may exist in
`core/designsystem/component/` only if it has a complete row here, and every row must be fully filled
(no blank variant/size/state/base cell) before the component is built (a review rule). The §4 table in the design-
system spec is a readable summary; **this file is the source of truth**.

**Conventions (per `frontend-design-system.md`):** one component = one file, named exactly as shadcn;
variants/sizes are shadcn's exact published set (new-york, version-pinned); the **base** is the
most-correct primitive (DS7); every component is a pure, token-driven, stateless composable whose style
comes from a `resolve(variant, size, state, tokens)` lookup. `InteractionState` is the closed flag set
in §4.2. Foundation = `androidx.compose.foundation`; M3 = a themed `androidx.compose.material3` wrapper;
`Popup`/`Dialog` = Compose's overlay primitives.

---

## First batch (as-needed: covers setup · dashboard · commands · pipeline · community · moderation · rewards · timers · widgets · integrations · settings)

| Component | Base | Variants | Sizes | States | Notes |
|---|---|---|---|---|---|
| `Button` | Foundation | default · destructive · destructiveSecondary · outline · secondary · ghost · destructiveGhost · link | sm · default · lg · icon | default · hovered · focused (focus-visible) · pressed · disabled · loading | `loading` shows a spinner + disables; `icon` is square; `DestructiveSecondary` is the quiet destructive pill, `DestructiveGhost` the transparent destructive icon action |
| `Input` | Foundation (`BasicTextField`) | (single) | sm · default · lg | default · focused · disabled · invalid | `invalid` driven by the field, not internal validation |
| `Textarea` | Foundation (`BasicTextField`, multiline) | (single) | (single) | default · focused · disabled · invalid | min/max rows are params |
| `Label` | Foundation | (single) | (single) | default · disabled | pairs with a field id for a11y |
| `Checkbox` | M3-wrapped | (single) | (single) | unchecked · checked · focused · disabled | two-state (`checked: Boolean`); lives in `SelectionControls.kt` beside `RadioButton` |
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

**Build status:** all catalogue rows built in `core/designsystem/component/` (`Checkbox` in `SelectionControls.kt`, `RadioGroup`/`RadioItem` in `RadioGroup.kt`). The catalogue is closed.

---

## Patterns (app composites — second tier)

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

## Adding a component (the closed-growth rule)

A new component is added when a screen needs it (Rule of Three over speculative ports), by appending a
**fully-filled row** here and creating `core/designsystem/component/<Name>.kt` with its variant/size
enums + `resolve()`. Row parity between this file and the folder is a review rule; no tool checks it.

---

<!-- merged-from: design/spec/figma-design-system-rules.md | last change 2026-10-28 -->

# NomNomzBot — Figma Design System Rules

> **Reference note, not a spec.** Figma is non-canonical (`frontend-design-system.md` DS1); this file only
> explains how to read Figma input against the real design system.
> Rules for implementing Figma designs in the KMP + Compose Multiplatform dashboard.
> Figma files are a **reference for direction, not a pixel-perfect spec** — the
> shadcn/ui (new-york) design system ported into Kotlin is the single source of truth.

---

## 1. Token System (Colors, Radii)

### Where tokens live

`app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/core/designsystem/theme/`

| File | Purpose |
|------|---------|
| `Tokens.kt` | 28-color `Tokens` data class + `Radii`; `LightTokens`, `DarkTokens`, `withAccent()` |
| `Spacing.kt` | `Spacing` data class — 12 spacing steps |
| `Typography.kt` | `Typography` data class — 8 type steps |
| `NomNomzTheme.kt` | Composition root; provides all four `CompositionLocal`s |
| `../color/Oklch.kt` (`core/designsystem/color/`) | `fun oklch(l, c, h, a)` OKLCH→sRGB converter |

### Color tokens (28)

```kotlin
data class Tokens(
    val background: Color,        // page background
    val foreground: Color,        // body text on background
    val card: Color,              // card/panel background
    val cardForeground: Color,    // text inside cards
    val popover: Color,           // popovers / dropdowns
    val popoverForeground: Color,
    val primary: Color,           // primary action fill
    val primaryForeground: Color, // text on primary
    val secondary: Color,         // secondary action fill
    val secondaryForeground: Color,
    val muted: Color,             // muted surfaces
    val mutedForeground: Color,   // muted / placeholder text
    val accent: Color,            // dynamic: 15% blend of the chatter's platform-provided name colour
    val accentForeground: Color,
    val destructive: Color,       // red: delete, ban, clear
    val destructiveForeground: Color,
    val border: Color,            // default border
    val input: Color,             // text-field border
    val ring: Color,              // focus ring
    val sidebarBackground: Color,
    val sidebarForeground: Color,
    val sidebarBorder: Color,
    val sidebarAccent: Color,     // hovered / focused nav item background
    val sidebarAccentForeground: Color, // icon + label on sidebarAccent
    val sidebarPrimary: Color,
    val sidebarPrimaryForeground: Color,
    val sidebarRing: Color,
    val radius: Radii,
)
```

Dark scheme key values (OKLCH):

```
background      oklch(0.145 0 0)       — near-black
card            oklch(0.205 0 0)       — card surface
primary         oklch(0.922 0 0)       — bright white
muted           oklch(0.269 0 0)       — subtle surface
mutedForeground oklch(0.708 0 0)       — secondary text
border          oklch(1 0 0 / 10%)     — hairline separator
ring            oklch(0.556 0 0)       — focus ring
sidebarBackground oklch(0.205 0 0)
sidebarAccent   oklch(0.269 0 0)
```

### Radii

```kotlin
data class Radii(val sm: Dp, val md: Dp, val lg: Dp, val xl: Dp)
// sm=6dp  md=8dp  lg=10dp  xl=14dp
```

Use `RoundedCornerShape(tokens.radius.lg)` for cards, dialogs.
Use `tokens.radius.md` for buttons, chips.
Use `tokens.radius.sm` for small elements (badges, tags).

### Dynamic accent

```kotlin
// In NomNomzTheme: the chatter's platform-provided name colour (hex, any provider) → 15% alpha blend onto background
fun Tokens.withAccent(hex: String): Tokens
```

The user's Twitch chat color tints the accent. Never hardcode an accent color.

### Accessing tokens in a Composable

```kotlin
val tokens = LocalTokens.current
val spacing = LocalSpacing.current
val typography = LocalTypography.current
```

**Never** read raw hex (`0xFF...`), `Color(...)` literals, or raw `dp` values inside a Composable.
**Always** read from the four `CompositionLocal`s above.

---

## 2. Spacing

```kotlin
data class Spacing(
    val s0: Dp,    // 0
    val s0_5: Dp,  // 2dp
    val s1: Dp,    // 4dp
    val s1_5: Dp,  // 6dp
    val s2: Dp,    // 8dp
    val s3: Dp,    // 12dp
    val s4: Dp,    // 16dp
    val s6: Dp,    // 24dp
    val s8: Dp,    // 32dp
    val s12: Dp,   // 48dp
    val s16: Dp,   // 64dp
    val s24: Dp,   // 96dp
)
```

### Mapping Figma spacing → Kotlin tokens

| Figma px | Token | dp |
|----------|-------|----|
| 4 | `s1` | 4 |
| 8 | `s2` | 8 |
| 12 | `s3` | 12 |
| 16 | `s4` | 16 |
| 24 | `s6` | 24 |
| 32 | `s8` | 32 |
| 48 | `s12` | 48 |

Column/Row padding: use `spacing.s4` (16dp) for page-level padding, `spacing.s2` (8dp) for card internal padding, `spacing.s1` (4dp) for tight gaps.

---

## 3. Typography

```kotlin
data class Typography(
    val xs:  TextStyle,  // 12sp / 16sp line-height / Normal
    val sm:  TextStyle,  // 14sp / 20sp / Normal
    val base:TextStyle,  // 16sp / 24sp / Normal
    val lg:  TextStyle,  // 18sp / 28sp / Normal
    val xl:  TextStyle,  // 20sp / 28sp / Medium
    val xl2: TextStyle,  // 24sp / 32sp / SemiBold
    val xl3: TextStyle,  // 30sp / 36sp / SemiBold
    val xl4: TextStyle,  // 36sp / 40sp / Bold
)
```

### Mapping Figma type → token

| Use case | Token |
|----------|-------|
| Page title / H1 | `xl2` or `xl3` |
| Section heading | `xl` or `xl2` |
| Card heading | `lg` |
| Body / table rows | `sm` or `base` |
| Muted caption, timestamp | `xs` |
| Stat tile number | `xl4` |
| Badge / chip label | `xs` |
| Button label | `sm` |

```kotlin
Text(text = title, style = typography.xl2, color = tokens.cardForeground)
Text(text = subtitle, style = typography.sm, color = tokens.mutedForeground)
```

---

## 4. Icon System

### Three icon libraries

| Library | File | Purpose | Stroke |
|---------|------|---------|--------|
| CommonGlyphs | `core/designsystem/icon/CommonGlyphs.kt` | Generic action icons (add, edit, trash…) | 1.5px |
| NavGlyphs | `feature/shell/ui/NavGlyphs.kt` | Navigation / feature icons | 1.5px |
| ShellGlyphs | `feature/shell/ui/ShellGlyphs.kt` | Accordion chevrons | 2px |

All icons: 24×24dp viewport, round caps + round joins, transparent fill (stroke-only), Line style.

### Naming convention

`{FeatureName}Glyph` — e.g. `DashboardGlyph`, `AddGlyph`, `TrashGlyph`, `SettingsGlyph`.

### Available CommonGlyphs (action icons)

```
AddGlyph         EditGlyph         EditLineGlyph    TrashGlyph
RemoveGlyph      CheckGlyph        CheckCircleGlyph PowerGlyph
CopyGlyph        PlayCircleGlyph   ArrowUpGlyph     ArrowDownGlyph
RefreshGlyph     DotsHorizontalGlyph DotsVerticalGlyph ChevronDownGlyph
```

### Available NavGlyphs (feature/nav icons)

```
DashboardGlyph   ChatGlyph         CommandsGlyph    EventResponsesGlyph
PipelinesGlyph   TimersGlyph       QuotesGlyph      CodeScriptsGlyph
ModerationGlyph  RewardsGlyph      EconomyGlyph     GamesGlyph
MusicGlyph       SongRequestsGlyph TtsGlyph         WidgetsGlyph
AlertsGlyph      AnalyticsGlyph    CommunityGlyph   DiscordGlyph
IntegrationsGlyph RolesGlyph       FeaturesGlyph    WebhooksGlyph
FederationGlyph  SettingsGlyph     AdminGlyph
```

### Defining a new icon

```kotlin
// In CommonGlyphs.kt
private fun icon(name: String, build: ImageVector.Builder.() -> Unit): ImageVector =
    ImageVector.Builder(name, 24.dp, 24.dp, 24f, 24f).apply(build).build()

val MyFeatureGlyph: ImageVector = icon("MyFeature") {
    strokePath(strokeLineWidth = 1.5f) {
        // SVG path commands
    }
}
```

### Using icons

```kotlin
Icon(
    imageVector = TrashGlyph,
    contentDescription = null,        // use GlyphButton for accessible icon-only buttons
    tint = tokens.destructive,
    modifier = Modifier.size(spacing.s4),
)
```

Tint = `tokens.sidebarAccentForeground` for selected nav items; `tokens.sidebarForeground` for idle.

---

## 5. Component Library

All components live in `core/designsystem/component/`. **Never create one-off styled elements when a component exists.**

### Component catalogue

| Component | File | Purpose |
|-----------|------|---------|
| `PageHeader` | `PageHeader.kt` | Screen title + optional subtitle + trailing slot + divider |
| `AppTextField` | `AppTextField.kt` | Single-line form input, all color slots from tokens |
| `GlyphButton` | `GlyphButton.kt` | Icon-only button with tooltip + accessible touch target |
| `ConfirmDialog` | `ConfirmDialog.kt` | Single dialog for all destructive confirms |
| `ManageGate` | `ManageGate.kt` | Write permission gate; disables controls with a11y reason |
| `ActionErrorBanner` | `ActionErrorBanner.kt` | Full-width error pill (destructive bg) |
| `CopyButton` | `CopyButton.kt` | Read-only value chip + clipboard copy with "copied" feedback |
| `Stepper` | `Stepper.kt` | Multi-step wizard progress indicator |
| `LinkedText` | `LinkedText.kt` | Auto-linked URLs inside body text |

### PageHeader

```kotlin
PageHeader(
    title = stringResource(Res.string.commands_title),
    subtitle = stringResource(Res.string.commands_subtitle),   // optional
    trailing = { /* action buttons */ },                       // optional
)
```

### AppTextField

```kotlin
AppTextField(
    value = name,
    onValueChange = { name = it },
    label = stringResource(Res.string.commands_field_name),
    isError = nameError != null,
    errorText = nameError,
    modifier = Modifier.fillMaxWidth(),
)
```

### GlyphButton

```kotlin
GlyphButton(
    imageVector = TrashGlyph,
    label = stringResource(Res.string.common_delete),  // tooltip + a11y name
    onClick = { showConfirm = true },
    tint = tokens.destructive,
)
```

### ConfirmDialog

```kotlin
if (showConfirm) {
    ConfirmDialog(
        title = stringResource(Res.string.common_confirm_delete_title),
        message = stringResource(Res.string.commands_delete_confirm_message),
        confirmLabel = stringResource(Res.string.common_delete),
        dismissLabel = stringResource(Res.string.common_cancel),
        onConfirm = { viewModel.delete(item.id) },
        onDismiss = { showConfirm = false },
        destructive = true,
    )
}
```

### ManageGate

```kotlin
ManageGate(decision = manage) { enabled ->
    Button(onClick = { viewModel.create() }, enabled = enabled) {
        Text(stringResource(Res.string.common_new))
    }
}
```

Every write control (create / edit / delete / toggle) must be wrapped in `ManageGate`. The `decision` comes from `ManageGate.decide(role, route, action)` in the shell layer.

---

## 6. Project / Feature Structure

```
app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/
├── core/
│   ├── designsystem/
│   │   ├── color/        Oklch.kt
│   │   ├── icon/         CommonGlyphs.kt
│   │   ├── component/    AppTextField.kt, GlyphButton.kt, …
│   │   └── theme/        Tokens.kt, Spacing.kt, Typography.kt, NomNomzTheme.kt
│   ├── network/          DashboardApi.kt, CommandsApi.kt, … (all API DTOs)
│   └── realtime/         HubEvent.kt, HubConnectionManager.kt
├── feature/
│   ├── shell/
│   │   ├── nav/          ShellNav.kt (9 NavGroups, 26 ShellRoutes)
│   │   └── ui/           ShellScreen.kt, NavGlyphs.kt, ShellGlyphs.kt
│   ├── home/ui/          HomeScreen.kt
│   ├── commands/ui/      CommandsScreen.kt
│   ├── chat/ui/          ChatScreen.kt
│   ├── moderation/ui/    ModerationScreen.kt
│   └── …                 one folder per feature
└── App.kt
```

### Feature screen pattern

Every feature screen follows the same structure:

```kotlin
// 1. Controller (state holder)
class CommandsController(private val api: CommandsApi) {
    val state: StateFlow<CommandsState> = …
    fun load() { … }
    fun create(dto: CreateCommandDto) { … }
    // …
}

// 2. State
sealed interface CommandsState {
    data object Loading : CommandsState
    data class Ready(val commands: List<CommandListItem>) : CommandsState
    data class Error(val message: String) : CommandsState
}

// 3. Screen (Composable)
@Composable
fun CommandsScreen(controller: CommandsController) {
    val tokens = LocalTokens.current
    val spacing = LocalSpacing.current
    val typography = LocalTypography.current
    val state by controller.state.collectAsState()
    // …
}
```

---

## 7. Implementing a Figma Frame

When a Figma frame is provided as a **reference**:

1. **Identify the feature route** in `ShellNav.kt` — which `ShellRoute` owns this screen.
2. **Check the spec** (`frontend-ia.md`, domain spec) — what data does the screen show; what actions does it expose; what permission floor applies.
3. **Check the API** — which `{Feature}Api.kt` methods exist; what DTOs are returned.
4. **Map Figma → tokens** — never copy a Figma hex; find the nearest token. Figma colors are a DIRECTION, tokens are the LAW.
5. **Map Figma spacing** — use the table in §2 above.
6. **Map Figma type** — use the table in §3 above.
7. **Gate writes** — every button/form that creates/updates/deletes must be inside `ManageGate`.
8. **Gate destructive confirms** — every irreversible action routes through `ConfirmDialog`.
9. **Add i18n strings** — add keys to both `values/strings.xml` (en) and `values-nl/strings.xml` (nl). Never hardcode visible text.

### Figma → Compose mapping quick-ref

| Figma element | Compose primitive |
|--------------|-------------------|
| Frame / section | `Column` or `Row` with `Modifier.padding(spacing.s4)` |
| Card | `Card(colors = CardDefaults.cardColors(containerColor = tokens.card))` |
| Divider | `HorizontalDivider(color = tokens.border)` |
| Chip / badge | `Surface(shape = RoundedCornerShape(tokens.radius.sm), color = tokens.muted)` |
| Primary button | `Button(colors = ButtonDefaults.buttonColors(containerColor = tokens.primary))` |
| Secondary button | `OutlinedButton` or `TextButton` |
| Destructive button | `Button(colors = …(containerColor = tokens.destructive))` |
| Text input | `AppTextField(…)` — always, never raw `TextField` |
| Icon button | `GlyphButton(…)` — always, never raw `IconButton` |
| Alert / error | `ActionErrorBanner(…)` |
| Dialog | `AlertDialog` with `containerColor = tokens.card` |
| Confirm dialog | `ConfirmDialog(destructive = true/false)` |

---

## 8. Hub (Real-Time) Events

Screens that show live data subscribe via the `HubEvent` sealed hierarchy:

```kotlin
// In a Screen or Controller
LaunchedEffect(Unit) {
    hubManager.events.collect { event ->
        when (event) {
            is HubEvent.ChatMessage       -> { /* append to feed */ }
            is HubEvent.StreamStatusChanged -> { /* update live badge */ }
            is HubEvent.MusicStateChanged  -> { /* refresh now-playing */ }
            is HubEvent.CommandExecuted   -> { /* increment use count */ }
            is HubEvent.RewardRedeemed    -> { /* add to queue */ }
            is HubEvent.ModAction         -> { /* prepend to mod log */ }
            is HubEvent.ChannelEvent      -> { /* update activity feed */ }
            is HubEvent.AlertTriggered    -> { /* shell-level toast */ }
            is HubEvent.PermissionChanged -> { /* reload role */ }
            is HubEvent.Unknown           -> Unit
        }
    }
}
```

---

## 9. Enforcement Checklist (per screen)

Before committing any new screen or component, verify:

- [ ] Zero raw hex, zero raw `dp`, zero hardcoded strings
- [ ] All colors from `LocalTokens.current`
- [ ] All spacing from `LocalSpacing.current`
- [ ] All type from `LocalTypography.current`
- [ ] Every write control wrapped in `ManageGate`
- [ ] Every destructive action guarded by `ConfirmDialog(destructive = true)`
- [ ] Every icon-only button wrapped in `GlyphButton` (tooltip + a11y name)
- [ ] All user-visible strings in both `strings.xml` (en) and `values-nl/strings.xml` (nl)
- [ ] Screen subscribes to relevant `HubEvent` types if it shows live data
- [ ] PolyForm Noncommercial license header at top of every new `.kt` file

---
