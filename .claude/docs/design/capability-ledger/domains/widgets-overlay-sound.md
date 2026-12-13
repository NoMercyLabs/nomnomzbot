# Domains: widgets, widget_*, overlay*, sound_clips, assets, audio_mix, platform_audio_assets (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` and one Grep per surface this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (from the ledger headings): `widgets` 19, `widget_gallery` 5, `widget_preview_action` 1, `widget_test_event` 2, `overlay` 8, `overlay_drop_pack` 1, `overlay_host` 1, `overlay_images` 1, `overlay_sdk` 1, `overlay_theme` 2, `overlay_theme_color` 2, `overlay_ticket` 1, `overlay_vue_runtime` 1, `sound_clips` 9, `assets` 6, `audio_mix` 2, `platform_audio_assets` 3 = 65 routes.

Pipeline actions found (Grep of `ActionType =>` for widget, overlay, sound, audio, scene...): `widget_event` (`Widgets/PipelineActions/WidgetEventAction.cs:36`), `play_sound`, `stop_sound` (`Sound/PipelineActions/`). Also hits `scene_reserve`, `scene_release` (in `Tts/PipelineActions/`: TTS scene claim, not a widget) and 3 `obs_*` scene actions already in the obs draft. Script: 1 grant, `widget.emit` (`ScriptCapabilityBroker.cs:62`). No sound grant.

## Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| widget CRUD, project, versions, rollback, compile, settings schema, templates, required overlays | `widgets` 19 (widget:read, write, install, compile, rollback, version:read) | M | M |
| widget emit event to a live widget | `widget_test_event.fire` (widget:write, test only), `widget_preview_action.run` (widget:write) | S `widget_event` | S `widget.emit` |
| widget gallery: list, get, submit, review, pin | 5 (anonymous reads, `gallery:review`, submit `(none)`) | M | M |
| overlay token and host plumbing: bundle, manifest, theme stylesheet and font, SDK, Vue runtime, images, drop pack, host, ticket | 12 routes, all anonymous | n/a | n/a |
| overlay data snapshots: now playing, queue, stream stats, script storage value, Spotify playback token, render template | 6 routes, anonymous (overlay token auth) | M | M |
| overlay theme colour get, update | 2 (widget:read, write) | M | M |
| sound clips: list, get, upload, update, delete, preview, stop, stream, blast radius | 9 (sounds:read, write) | D `play_sound`, `stop_sound` (play and stop only) | M |
| assets and audio mix | `assets` 6, `audio_mix` 2 (sounds:read, write) | M | M |
| platform audio assets (admin) | 3 (content:read, content:author) | n/a | n/a |

## Findings
1. **The overlay is the one surface that hears events and shows output, and no user surface reaches its data.** The 6 snapshot routes are anonymous overlay-token reads (now playing, queue, stats, script storage). `overlay.get_script_storage_value` is a read of script storage: so script storage exists and an overlay can read it, but a script grant for it was not found (`?`). The user wants overlays to reach the full API ("i want to be able to reach the full api from code files and overlays"): this draft shows the overlay's own read set is 6 routes, fixed, with no generic call path. Not read: how the overlay SDK (`overlay_sdk.get`, `NnzWidget`) calls the API beyond these (`?`; see R1-sdk-surfaces).
**Script column rule (applied 2026-11-28):** `widget_event`, `play_sound` and `stop_sound` are reachable from a script through `actions.invoke:<type>` (`R6-script-reach-correction.md`), so "No sound grant" in the header means no direct member only. An overlay reaches the same actions through the widget invoke path (same `OwnerActionService`).

2. **Widget management has 0 pipeline and 0 script entries** (19 routes). Creating or compiling a widget from a script is arguably out of scope (setup). Reads (list, get, settings schema) could feed dropdowns: autocomplete source. Not read.
3. **Sound is reachable as play and stop only.** A pipeline cannot upload or list clips to pick one by name; `play_sound` takes a name or id (arguments not read: `?`). The clip list is the dropdown source (`GET sound_clips` exists: autocomplete gap `?`). Medium.
4. **`sound_clips.get_delete_blast_radius` uses the write key** and `assets.get_delete_blast_radius` too (read-only check under `sounds:write`). Key stronger than the verb. Low, R6 item. The same shape appears in `widgets.get_widget_delete_blast_radius` (widget:write).
5. **Two sound stores:** `assets` (6 routes) and `sound_clips` (9 routes) share the key `sounds:*` and both upload, list and delete. Are they one capability with two front doors? Not read: `?`. R7 candidate for merge; R2 reverse walk will tell.
6. **`widget_test_event.fire` and `widget_preview_action.run`** are test and preview tools, while `widget_event` and `widget.emit` are the real emits. R5 should trace whether they share one emit owner (`?`).
7. **`widget_gallery.submit_gallery_item` has IAM `(none)`**: any signed-in user can submit. One of the no-key routes needing a written reason (R6).

## Not read
Owner services (`IWidgetService`, sound and asset services), the arguments of `widget_event`, `play_sound`, `stop_sound`, `widget.emit` (grant tier not captured), events (widget saved, clip played, overlay connected) and their delivery, per-widget settings schemas as option sources, chat built-ins (`!sound`), Stream Deck reach (no prefix, so M by rule).
