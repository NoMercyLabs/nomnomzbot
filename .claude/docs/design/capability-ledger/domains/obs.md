# Domain: obs (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (lines 991-1038), `R3-vendor-obs-probe.md` and source reads this turn. Status: DRAFT, row format of `reward.md`. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

Owner: `IObsControlService` (`Application/Obs/Services/IObsControlService.cs`), 43 methods (Grep of `Task<...> *Async(`, 43 hits at lines 26-295). The service talks to OBS through the generic request pass-through (`RequestAsync`, `RequestBatchAsync`, `CallVendorAsync`).

REST: 44 routes in the `obs` domain plus 1 in `obs_bridge_host`. Pipeline: 21 `obs_*` actions in 4 files (`ObsAudioMediaActions.cs` 7, `ObsOutputAndRawActions.cs` 7, `ObsSceneActions.cs` 5, `ObsSceneBuildActions.cs` 2). Script: 0 OBS grants (Grep `obs` in `CustomCode/`, 1 hit, `CodeScriptTriggerResolver.cs`, a trigger, not a grant). Stream Deck: `obs_` is on the allowlist (`StreamDeckActions.cs:28`), so all 21 actions are reachable from a key. Automation REST: 6 read routes (`automation/v1/obs/state|scenes|inputs|scene-items|scene-transitions|source-filters`, `R6-no-key-routes.md`) and no control route.

## Rows: do capabilities (REST `S` when a route exists; the pipeline cell names the action)

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.scene.switch | `SwitchSceneAsync` | S `POST obs/scene` | S `obs_switch_scene` | M | ? | S via `obs_` |
| obs.scene.preview.set | `SetPreviewSceneAsync` | S `POST obs/scene/preview` | S `obs_set_preview_scene` | M | ? | S |
| obs.source.visibility.set | `SetSourceVisibleAsync` | S `POST obs/scene-items/visibility` | S `obs_set_source` | M | ? | S |
| obs.scene_item.enabled.set | `SetSceneItemEnabledAsync` | S `POST obs/scene-items/enabled` | ? (`obs_set_source` fields not read) | M | ? | ? |
| obs.scene_item.locked.set | `SetSceneItemLockedAsync` | S `POST obs/scene-items/locked` | M | M | ? | M |
| obs.input.mute.set | `SetInputMuteAsync` (and `ToggleInputMuteAsync`) | S `POST obs/inputs/mute` | S `obs_input_mute` | M | ? | S |
| obs.input.volume.set | `SetInputVolumeAsync` | S `POST obs/inputs/volume` | S `obs_input_volume` | M | ? | S |
| obs.filter.enabled.set | `SetFilterEnabledAsync` | S `POST obs/source-filters/enabled` | S `obs_filter` | M | ? | S |
| obs.recording.set | `SetRecordingAsync` | S `POST obs/recording` (`obs:control:broadcast`) | S `obs_recording` | M | ? | S |
| obs.streaming.set | `SetStreamingAsync` | S `POST obs/streaming` (`obs:control:broadcast`) | S `obs_streaming` | M | ? | S |
| obs.replay_buffer.set / save | `SetReplayBufferAsync`, `SaveReplayBufferAsync` | S (2 routes) | S `obs_replay_buffer`, `obs_save_replay` | M | ? | S |
| obs.virtual_cam.set | `SetVirtualCamAsync` | S `POST obs/virtual-cam` | S `obs_virtual_cam` | M | ? | S |
| obs.transition.current.set | `SetCurrentTransitionAsync` | S `POST obs/scene-transitions/current` | S `obs_transition` | M | ? | S |
| obs.studio_mode.set | `SetStudioModeEnabledAsync` | S `POST obs/studio-mode` | M | M | ? | M |
| obs.studio_mode.transition | `TriggerStudioTransitionAsync` | S `POST obs/studio-mode/transition` | S `obs_transition` (second branch) | M | ? | S |
| obs.media.trigger | `TriggerMediaAsync` | S `POST obs/inputs/media` | S `obs_media` | M | ? | S |
| obs.hotkey.trigger | `TriggerHotkeyAsync` | S `POST obs/hotkeys/trigger` | S `obs_hotkey` | M | ? | S |
| obs.browser.refresh | `RefreshBrowserAsync` | S `POST obs/inputs/refresh-browser` | S `obs_refresh_browser` | M | ? | S |
| obs.screenshot | `ScreenshotAsync` | S `POST obs/source-screenshot` | S `obs_screenshot` | M | ? | S |
| obs.request.raw / batch / vendor | `RequestAsync`, `RequestBatchAsync`, `CallVendorAsync` | S (3 routes, `obs:control:broadcast`) | S `obs_request`, `obs_request_batch`, `obs_call_vendor` | M | ? | S |
| obs.scene.create | `CreateSceneAsync` | M (no route seen in the 44) | S `obs_create_scene` | M | ? | S |
| obs.browser_source.add | `UpsertBrowserSourceAsync`, `AddSceneItemAsync` | S `POST obs/overlays/install` (a different, larger operation) | S `obs_add_browser_source` | M | ? | S |
| obs.scene_collection.set | `SetSceneCollectionAsync` | S `POST obs/scene-collections/current` | M | M | ? | M |
| obs.profile.set | `SetProfileAsync` | S `POST obs/profiles/current` | M | M | ? | M |

## Rows: get capabilities

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.state.get | `GetStateAsync` | S `GET obs/state` | M | S `GET automation/v1/obs/state` | ? | M |
| obs.scene.list | `GetScenesAsync` | S `GET obs/scenes` | M | S | ? | M |
| obs.input.list | `GetInputsAsync` | S `GET obs/inputs` | M | S | ? | M |
| obs.scene_item.list | `GetSceneItemListAsync` | S `GET obs/scene-items` | M | S | ? | M |
| obs.transition.list | `GetSceneTransitionListAsync` | S `GET obs/scene-transitions` | M | S | ? | M |
| obs.filter.list | `GetSourceFilterListAsync` | S `GET obs/source-filters` | M | S | ? | M |
| obs.stats.get | `GetStatsAsync` | S `GET obs/stats` | M | M | ? | M |
| obs.virtual_cam.status | `GetVirtualCamStatusAsync` | S `GET obs/virtual-cam/status` | M | M | ? | M |
| obs.hotkey.list | `GetHotkeyListAsync` | S `GET obs/hotkeys` | M | M | ? | M |
| obs.scene_collection.list / profile.list | `GetSceneCollectionsAsync`, `GetProfilesAsync` | S (2 routes) | M | M | ? | M |
| obs.studio_mode.get | `GetStudioModeEnabledAsync` | S `GET obs/studio-mode` | M | M | ? | M |
| obs.connection.get / probe / bridge status | connection service (not read) | S | M | M | ? | M |

Setup and connection routes (`obs.upsert_connection`, `obs.get_bridge_setup`, `obs.rotate_bridge_token`, `obs.get_bridge_status`, `obs.install_overlays`): setup of the connection itself, `obs:config:*` keys. Candidate reason `withheld`: connection secrets. Needs a decision in R6.

## Events
OBS events arrive generically: `ObsEventTriggerSource.cs:55` dispatches every event as a pipeline trigger `obs.<EventType>` with flat variables (read in the R3b probe). Delivery to script, overlay and webhook: `?` (not checked). The trigger has no typed field list per event (arguments gap). Events with no literal name in code: 36 of 60 (`R3-vendor-obs-probe.md`), not a delivery gap.

## Differences (R5 first pass)
1. **Script has 0 direct members, but reaches all 21 `obs_*` actions through `actions.invoke:<type>`** (`R6-script-reach-correction.md`, read 2026-11-28: no allowlist, one `pipelines:write` check). What a script cannot reach is everything with no action: the reads, and the 86 vendor requests with no wrapper. Severity: high for reads, closed for the 21 actions.
2. **Pipeline has no `get` actions.** Reads (state, scenes, inputs, items, filters, stats) exist in REST and 6 in the automation API, but no pipeline action returns them. A pipeline cannot branch on OBS state (for example, "is the stream live in OBS"). Pipeline conditions were not checked: `?`. Severity: high.
3. **Automation REST reads, but cannot control.** 6 read routes, 0 control routes. Control goes only through Stream Deck action keys. Severity: medium.
4. **Permission tiers inside one domain**: `obs:scene:read` (reads), `obs:control` (control), `obs:control:broadcast` (start or stop stream and record, and raw requests), `obs:config:*` (setup). The REST side is consistent. The pipeline action cells: permission check `?`.
5. **86 of 149 vendor requests have no named wrapper** (R3b). They are reachable only as raw `obs_request`. No typed arguments, dropdown or autocomplete for them. Pairs with the plan's "missing arguments" directive. Severity: high for the arguments goal, none for reach.
6. **A duplicate shape**: toggle methods (`ToggleInputMuteAsync`) and set methods exist beside each other. One capability `obs.input.mute.set` with a tri-state (on, off, toggle) is the cleaner row. R7 question.
7. **No REST route for scene create**, but a pipeline action exists. A `do` that exists only in pipeline. Severity: low.

## Not read in this draft
Argument names and option sources per action (scene, input, filter and hotkey names could be dropdowns filled from the REST reads: this is the autocomplete gap, `?` per action). The Deck manifests. The chat built-ins for OBS (`?`). Overlay and webhook surfaces. Whether `obs_set_source` covers scene-item enabled.
