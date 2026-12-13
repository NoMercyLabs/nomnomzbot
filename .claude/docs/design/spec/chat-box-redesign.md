# Chat Box redesign (for Stoney's approval)

Status: **built in the repo, not rolled out.** Nothing was written to a live database and nothing was deployed.
The live rollout is the gated step 5 and waits for Stoney to approve this look.

## What changed

| Before | After |
| --- | --- |
| Two theme settings that fought: `theme` (dark, transparent) and `overlayTheme` (sticker, ink, print, classic) | One: `overlayTheme`. The `theme` field, its default and its `theme-*` CSS are gone |
| Page zoomed to the source (1.45 x scale x fit), so text shrank or grew with the source | `pageFit` is off for Chat Box: no page zoom, no card zoom. Text is the `fontSize` setting in real pixels |
| Default 16 px (about 23 px after zoom, 12 px pronouns, 10 px badges) | Default 24 px, minimum 24. Every smaller part is an em of it, never under 0.8em (19.2 px) |
| Panel 82% opaque, setting could go to 0 | Panel 95% opaque (classic), the others solid. `backgroundOpacity` default 0.95, minimum 0.92 |
| Content centred or sized by calc against the zoom | Flex list pinned to the anchor, 9 anchors, default `bottom-left` |
| More messages grew the OBS source (done in step 3b) and clipped half lines | Lines that do not fit are dropped oldest first by the widget; text never shrinks. Overflow is measured by geometry (`offsetTop + offsetHeight` of the last line against the content box), not `scrollHeight`, which Chromium leaves equal to `clientHeight` for a bottom-packed flex list. The list always runs top to bottom; a bottom or middle anchor takes its free space with an auto margin on the first line, so overflow is always past the bottom edge. Flow `down` draws the newest first by reversing the lines. The drop loop is bounded (200 per pass), always removes the oldest line and never the last one. |

## The look of a line

| Part | Sticker, Ink, Print | Classic (the first chat box) |
| --- | --- | --- |
| Card | The theme's outline and shadow, at the weight a zoomed widget shows | Plain dark panel, **no border**, 15 px radius |
| Name and pronouns | One filled name tag in the chatter's color, text black or white by contrast. A 7TV paint is drawn as 7TV defines it | No tag. The name wears the color, mixed 70/30 toward the text color |
| Avatar | 1.9em, the theme's finish | 1.25em, round |
| Role | Twitch badges. No role stripe and no colored edge | The same |

The finishes: Sticker has a dark outline on the tag and avatar. Print adds a hard shadow to the tag. Ink has a pill tag, a round avatar and one lime dot.

## Render check (real browser)

`dashboard/scripts/chat-box-render-check.mjs` compiles the real `chat_box.vue` with the dashboard's Vite and Vue, puts it on the real `overlay-theme.css` in headless Chromium, and renders 5, 8 and 12 messages at 1920x1080 and at a 660x796 source, for 5 anchors (bottom-left, top-left, center, bottom-right, top-right) and all 4 themes. It asserts body and name text at least 24 px and constant, no text under 18 px, no line clipped, only the newest lines in order shown, and the anchor edge (bottom, top or centre) fixed within 1.5 px. Run from `dashboard`: set `PWEXE` to a chrome(-headless-shell) executable if the default lookup finds none, then `node scripts/chat-box-render-check.mjs`. Screenshots go to `%TEMP%\chatbox-shots` (override with `SHOTS`). Flow `down` and `top` are not rendered by the script yet.

## Legacy `theme` value

The old Chat Box `theme` (dark, light, transparent) maps to classic, sticker and ink. Real saved bags hold both `theme` and `overlayTheme`, so the legacy value counts when `overlayTheme` is missing or still its untouched default (`sticker`, the first theme). A theme chosen on purpose (any other `overlayTheme`) wins. A streamer who deliberately picked `sticker` on top of an old `theme` value cannot be told apart from the default.

## Tokens and sizes

All sizes are CSS px on a 1920 x 1080 canvas (1 source px = 1 canvas px, the page is not zoomed).

| Part | Size |
| --- | --- |
| Chat text, names (`.body`, `.name`) | `fontSize`: **24 px** default and minimum |
| Pronouns, timestamps, role badge, platform tag, bits chip, reply preview, requested-by | 0.8em = **19.2 px** |
| Link card subtitle | 0.85em = 20.4 px |
| A large bot line (`data-size=large`) | 1.35em = 32.4 px |
| Line gap / padding | 16 px (classic 12 px) / 12 x 18 px (+14 px inside the source edge, plus the edge or margin setting) |

## Colours (from `Content/Widgets/Theme/overlay-theme.css`)

Contrast is the worst case over a black and a white stream behind the panel (`ChatBoxRedesignTests`, helper `ThemeContrast`).

| Theme | Panel | Text | Quiet text | Bits chip | Panel opacity |
| --- | --- | --- | --- | --- | --- |
| sticker | `#ffffff` | `#121212` | 18,18,18 @ 0.68 | white on `#121212` | 1.00 |
| ink | `#121212` | `#ffffff` | 255 @ 0.72 | `#121212` on white | 1.00 |
| print | `#d4ff3a` | `#121212` | 18,18,18 @ 0.74 | lime on `#121212` | 1.00 |
| classic | `rgba(12,12,18,0.95)` | `#ffffff` | 255 @ 0.70 | white on `#9146ff` | **0.95** (was 0.82) |

All text and chip pairs are asserted at least 4.5:1. A background the streamer picks still gets black or white text by contrast, with its opacity clamped to 0.92 or more.

## Anchor behaviour

* The list fills the browser source (`width/height: 100%`) and pins to the `anchor` setting: top anchors use `flex-start`, bottom anchors `flex-end`, left/centre/right centre vertically; left/right anchors set `align-items`.
* New lines grow away from the anchor. The anchor edge does not move when messages are added or settings change.
* `flow = down` (newest on top) and `flow = top` keep their own order and override the vertical pin.
* The OBS side (step 3a) keeps the source's anchor point fixed when its size changes.
* Saved `edgeOffset` and margins still work as the distance from the source edge.

## The six rules, asserted

| Rule | Asserted by |
| --- | --- |
| Anchor stays still | `The_list_is_pinned_to_its_anchor_on_all_nine_places_with_no_zoom`; `AnchorResizeCalculator` tests |
| More messages never shrink text | root font size reads only `fontSize`; no `zoom: var`, no `--nnz-z`; same em table at 5, 8, 12 messages |
| Chat and names at least 24 px, nothing under 18 px | default and field minimum 24; every `em` size x 24 is at least 18; no px size under 24 |
| Panels nearly solid, 4.5:1 | opacity at least 0.92 for every theme and the setting; contrast tests for text, quiet text and chip in all four themes |
| One theme setting | schema has `overlayTheme` only; the widget never reads `theme` |
| Saved settings keep working | old `theme` dark / light / transparent map to classic / sticker / ink in the overlay SDK when `overlayTheme` is missing; stale values fall back to sticker (Jint tests); a saved `fontSize` under 24 or opacity under 0.92 is clamped up |

## How `pageFit` reaches the page

The flag follows the widget **version**, not the gallery key.

* The fixed version declares itself: its source carries the marker `FirstPartyWidgetCatalogue.FixedOverlayMarker` (`nnz-fixed-overlay`, an HTML comment at the top of `chat_box.vue`). The gallery seeder copies that source into the gallery item, and an install or update stores it in the version's `FilesJson`.
* `WidgetService.EffectiveSettingsAsync` reads the files of the widget's **active** version. Only when a file holds the marker does it add `pageFit = false`, so the overlay SDK skips the page zoom.
* An installed Chat Box still on its old compiled bundle has no marker, so it keeps the page zoom that bundle relies on (`nnz-zoomed`, `--nnz-z`). Nothing changes for it at the next deploy.
* New installs and a widget moved to the new version get `pageFit = false`. Undo is repointing the widget's active version to the old one: the marker is gone from the active files, the zoom is back.
* It is not a form setting. Other widgets are untouched until their own fixed version carries the marker. Tests: `WidgetServiceFixedOverlayTests`.

## Rollout

Repo side only. Nothing here has been run against a database, and nothing is deployed.

### What carries the fix in the repo

* Only `chat_box.vue` carries `nnz-fixed-overlay`. `WidgetServiceFixedOverlayTests` pins that (`Only_the_fixed_first_party_source_carries_the_marker`) and checks that the seeded gallery row hands out the fixed source and bumps `SourceRevision` over an old row.
* New install: copies the gallery source into the first version. Update from gallery: compiles the gallery source as a **new** version, keeps old versions, never touches settings. Neither can undo the fix.
* An install already in the database keeps its old compiled version until the rollout (or the streamer's "update") moves it. That is why the scripts exist.

### Gating (all must hold before any `-Apply`)

1. Stoney has approved the Chat Box look (the open items above).
2. Only channels confirmed **offline** are touched (`-ChannelOffline`, listed by name).
3. A fresh backup: `backup.ps1 -Apply` within the last 60 minutes, plus a `pg_dump`. `rollout.ps1` re-checks the row counts and the age.
4. Deploy only on request. Nothing here deploys; the scripts only change rows in an already deployed database.

### Runbook (`scripts/widget-rollout/`, PowerShell and psql, dry-run by default)

1. `backup.ps1 -ConnectionString <url>` (dry-run), then with `-Apply`. Copies `Widgets` and `WidgetVersions` into schema `widget_rollout_backup` and checks the row counts. Note the printed `BackupStamp`.
2. Compile once per type: on a test channel, run "Update from gallery" for each first-party type in the phase. That writes one normal successful version per type. `rollout.ps1` finds it (success, has a bundle, source equals the gallery source) and reports `no-template <key>` for a type without one. It never compiles.
3. `rollout.ps1 -Phase 1 -BackupStamp <stamp>` (dry-run) lists the installs per key. Then add `-ChannelOffline a,b -Apply`.
4. Order: phase 1 Alerts and TTS Caption; phase 2 Media Share, Stage, Music Player; phase 3 Raid Recap, Drop Game and the rest. Check in the overlay after each phase before starting the next.
5. Per install it inserts a **new** `WidgetVersions` row (copy of the template, next `VersionNumber`) and repoints `Widgets.ActiveVersionId`, `CatalogueVersionNumber`, `InstalledSourceRevision`. All in one transaction with a row-count check. Each change is logged in `widget_rollout_backup.rollout_log`.
6. Undo: `undo.ps1 -RunId <id from the run>` (dry-run), then `-ChannelOffline ... -Apply`. It repoints to the old version, and only where the active version is still the one the run created, so later streamer edits are kept. Repointing also brings the old page zoom back.

Never touched: custom widgets, widgets with no first-party gallery link, widgets whose active version is not the catalogue baseline (streamer edited), soft-deleted widgets. Widget ids never change. Nothing is deleted.

### After the last phase is deployed and confirmed

* Remove the shared page shrink (`applyFit` in the overlay SDK) and the `pageFit` plumbing that only exists for it. **Not done yet:** installs still on old versions rely on it.
* Then re-check the six rules (see above) in a real browser source.

## Resizer notes (step 3a)

* Flipped items (negative scale), zero or non-finite scales, rotated items and bounding-box items are skipped, logged as a warning, and the other scenes still move.
* Shared classic theme: `--nnz-surface` went from 0.82 to 0.95 alpha in `overlay-theme.css`. The file is served live, so this changes **every** classic-theme widget at the next deploy, not only Chat Box.

## Not verified / open

* Stoney has not yet approved this look.
* One message taller than its source is cut at the bottom, because the last line is never dropped. Measured on 2026-11-29: 48 px text in a 420 x 600 source, with avatar, badge and pronouns, is 591 px tall where 564 px fit. The name, the pronouns and the message each take their own row there.
* Role badge colours are Twitch's own (white on green is about 3:1). The badge is off by default and is not message text; left as is.
* The default OBS source size for Chat Box (660 x 796) was left alone; at 24 px it fits about five one or two line messages.
* `nnz-chip` (13 px) and the shared `.nnz-sub` / `.nnz-row` sizes in the theme still serve other widgets and are not changed here.
