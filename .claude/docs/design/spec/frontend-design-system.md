# Frontend Design System — the style guide (zero improvisation)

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

## 0. Decisions (binding)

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

## 1. Tokens — the contract

### 1.1 The closed token set (verbatim shadcn, Tailwind v4 / OKLCH)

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

### 1.2 Contrast override (the only hand-set neutral)

Light `muted-foreground` is `oklch(0.5 0 0)`, not shadcn's `oklch(0.556 0 0)`. On the zebra row and `muted` fills, 0.556 gives about 4.4:1, under the WCAG AA 4.5:1 bar that axe enforces (owner 2026-10-12: "make sure everything passes the a11y quality bar").

### 1.3 Radius, spacing, typography

- **Radius:** base `radius = 0.625rem`; `sm = radius-4px`, `md = radius-2px`, `lg = radius`, `xl = radius+4px` (shadcn v4 set). Nested rounded containers follow the Sleak concentric rule.
- **Spacing and type:** Tailwind's scales. Type roles are fixed in `frontend-vue-foundation.md` V21. No arbitrary pixel values in components.
- **Shell line:** the sidebar's top block and the page header are both 64px tall, so their bottom borders form one unbroken line. Anything added to either block fits inside that height or moves below it.

---

## 2. Theming and scheme switching

- The accent source is the **theme subject**: the signed-in user's channel color by default, the viewed broadcaster or viewer on their page. One subject app-wide at a time; a list of users does not theme per item. On leaving a subject page the accent reverts to the signed-in user.
- Fallback chain when a subject has no color: the signed-in user's color, then the default `#FF014F`.
- Neutral surfaces are never tinted.
- On subject change the accent colors crossfade; `prefers-reduced-motion` snaps instead. Foreground tokens snap rather than fade.
- Scheme: System by default, overridable to Light/Dark, persisted, applied at runtime without restart.

---

## 3. Component catalogue

- `components/ui/` holds shadcn-vue output, named as shadcn, changed only through its CLI. Each component mirrors shadcn's variants, sizes and states. `frontend-design-system.catalogue.md` is the closed list; this file does not repeat it.
- Components are stateless and token-driven: no data access, no query reads. Data in via props, events out via emits.
- Only shadcn's surface is exposed; no bonus props.
- **Pressable at rest** (owner 2026-10-12: "not everything is reflecting that it is a button or a link, this must be obvious to me"). Anything you can press shows it before hover: a pointer cursor and one cue: a solid fill at 3:1 or more, an edge at 3:1 or more (WCAG 1.4.11), or an underline. `Ghost` and `Link` text is full foreground tone with an underline; an icon-only `Ghost` gets the outline edge. `Outline`, `Input`, `Select`, `Switch` (off) and field edges use the `input` token, set so it reaches 3:1 on `background`, `card` and `muted` (dark `oklch(0.55 0 0)`, light `oklch(0.6 0 0)`); `border` stays for dividers. A list row hovers and takes the pointer only when pressing it selects or opens something; a card you can press carries a visible "Open ..." link or chevron. Gate: the affordance Playwright check (`frontend-vue-foundation.md` section 4).

### Composition tiers

| Tier | Home | Knows about |
|---|---|---|
| Primitive | `components/ui/` | tokens only |
| Pattern | `components/layout/`, `components/shared/` | primitives + tokens |
| View | `views/<area>/<slug>/` | patterns + primitives + data (queries, stores) |

Primitives and patterns never touch data. Only views and their composables read server state (TanStack Query) or UI state (Pinia).

### Responsive

Primitives carry no form-factor assumptions. Screens branch on Tailwind breakpoints and the `phone` variant (`max-width: 767px` with a coarse pointer), defined in `main.css`.

---

## 4. Icons

The designer's pack: 4 styles (Solid, Line, Duo, Sharp) of about 1,574 glyphs each, 24x24, stroke 1.5, round caps, kebab names (`user-add`, `calendar-trash`). Source zip: `.claude/docs/design/icons.zip`; the committed set is `dashboard/src/assets/icons/`.

- **Style = Line.** Switching style is one change in the icon registry, not at call sites.
- Icons tint with `currentColor`: `foreground` by default, `muted-foreground` for de-emphasis, `primary` only on active or selected affordances.
- Designer icons only. A gap is reported, not filled with an invented glyph.

---

## 5. Enforcement

Tests in `dashboard/src/__tests__/` and the Playwright gates in `dashboard/e2e/` enforce what a check can decide: structure rules (`structure.spec.ts`), the affordance, work, hover, fit and axe gates on every route. ESLint (with `eslint-rules/`) fails on missing translation keys and on text written in a template. Hierarchy, copy and spacing choices stay review rules.

---

## 6. Decisions (resolved)

- shadcn (new-york) is the design source of truth; Figma is not canonical (DS1, DS2).
- Closed OKLCH token contract, verbatim from shadcn (DS3, DS4).
- The accent is a pure function of the theme subject's channel color, subtle, app-wide, with a fallback chain (DS5, section 2).
- Light + dark with a runtime switch (DS6).
- Variants are data; the catalogue is closed with as-needed growth (DS7, DS8).
- Three tiers: primitive, pattern, view. Data only in the view tier.
- Designer icon pack, style Line (DS9).
