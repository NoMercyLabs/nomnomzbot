# R5 trace: `obs.switch_scene` (the clean case)

Built 2026-11-28 from reads of `ObsController.cs:205-213`, `ObsControlService.cs:36-46`, `ObsSceneActions.cs:18-49`, plus a Grep of `SwitchScene|switch_scene` over `server/src`.

## Path
- Owner: `IObsControlService.SwitchSceneAsync(broadcasterId, sceneName)`. It sends the OBS WebSocket request `SetCurrentProgramScene` through `IObsTransport`. One implementation.
- REST: `POST channels/{channelId}/obs/scene`, `[RequireAction("obs:control")]`, body `ObsSceneRequest { Scene }`. Calls the owner directly.
- Pipeline: action `obs_switch_scene`, field `scene` of kind `PipelineActionFieldKind.ObsScene` (a channel-data picker), required. Calls the owner directly (`ObsSceneActions.cs:45`).
- Script and overlay: `actions.invoke:obs_switch_scene` (no allowlist), under `pipelines:write`.
- Token and Stream Deck: `invoke` with the `obs_` prefix allowlist, so `obs_switch_scene` is reachable there too (`StreamDeckActions.cs:28`, read earlier). Token scope, not an IAM key.
- Seeded flows use it (`RaidStartFlowSeeder.cs:243,265`), so it is proven in real pipelines.

## Ten points
1. **One owner method:** S. Both doors call the same `SwitchSceneAsync`.
2. **Name:** D (`obs.switch_scene` route id, `obs_switch_scene` action, `SwitchScene` method). Spelling agrees; only the separator differs.
3. **Arguments:** S. One argument, the scene name, on both. The REST body names it `Scene`, the action field `scene`.
4. **Dropdown:** S where it matters: the action editor shows an `ObsScene` picker. The REST side has the list route (`obs.get_scenes`, in the ledger) as the same source. Whether the script and overlay SDK expose a scene picker: not read (`?`). That is the autocomplete gap for code files.
5. **Result shape:** `?`. REST returns `ResultResponse(Result)`. The action returns `Map(ctx, result, "switched to scene '<name>'")`. Same success or failure; the text differs.
6. **Permission:** D. REST `obs:control` (one key for all OBS control, coarse). Action: none inside; script and overlay `pipelines:write`; token a scope. The source comment in `ObsSceneActions.cs:18` says "Moderator floor": a floor tier on the action, separate from the key. Where that floor is enforced for a script call: not read (`?`).
7. **Rate limit:** `?`. The invoke path allows 60 a minute. REST: not read.
8. **Events:** `?`. Whether a scene change publishes an event when done through the owner (so overlays hear it): not read. OBS itself raises `CurrentProgramSceneChanged`, which the R3 vendor event list covers.
9. **Docs and help text:** the action has localized description and field help (`pipeline.obs_switch_scene.*`). REST has the OpenAPI summary "Switch the program scene." Two texts for one thing: D, low.
10. **Reachable on every surface:** REST yes, pipeline yes, script yes (invoke), overlay yes (invoke), token yes (prefix), Stream Deck yes, chat command no built-in (`?`), UI yes (OBS panel). This is the one capability studied so far that is close to done.

## Verdict
S on owner, arguments and reach. D on name, permission key and text. The fix is the option C catalogue: one id `obs.switch_scene`, one key, the action and the route generated from it. No behavior change needed.

## Pattern for the other 20 `obs_*` actions
`R4-action-table.md` maps 19 of them to routes the same way, and the OBS service has one method each. They probably follow this shape; each still needs its own read. The raw `obs_request`, `obs_request_batch` and `obs_call_vendor` actions give any script the whole OBS WebSocket vendor surface already (86 requests in `R3`), so OBS is the best candidate for the first pilot after `reward` (it shows the "same" state cleanly).

## Not read
`SendStatusAsync`, the transport, floor-tier enforcement, scene change event, rate limit on REST, the script and overlay SDK scene picker, chat built-ins.
