# R1c result: script SDK and overlay SDK (read from source)

Checked 2026-11-28 against master b5d30449f. Source: `Infrastructure/DevPlatform/SdkRuntimeSurface.cs` (generated types) and the R1 dump `script-grants.json`.

## Script SDK (Jint and Wasmtime)
- Declared roots: `nnz` (`:245`, to be dropped by the 10-28 decision), `bot` (`:720`), `console` (`:758`).
- Fixed grant keys: 27. By area:
  `vars.read|write`, `args.get`, `user.get|lookup`, `chat.send|reply`, `music.queue|nowPlaying`, `economy.read`, `http.fetch`,
  `storage.get|set|delete|list`, `tts.speak|speakSequence`, `widget.emit`, `reward.get|update`, `stats.viewer|stream`,
  `template.render`, `tts.voice.get|set|list`, `schedule.pipeline`.
- Dynamic keys: 126 `actions.invoke:<type>`, one per registered pipeline action.
- Reach: 153 keys against 996 REST routes. Every pipeline action is reachable, so the script SDK is only as complete as the 126 actions.
  A read (getter) that has no pipeline action is not reachable from a script. The pilot shows this for reward lists and redemption lists.
- 3 keys have no bridge handler: `vars.read`, `vars.write`, `args.get` (R1 dump).

## Overlay SDK (`NomNomz`)
- Events: all domain events through `AppendEventMethods` (typed `NnzWidgetEventMap`).
- Actions: `actions.invoke(actionType, params, variables)` for any action type (the 126), run as the channel owner within the owner's permissions. Plus `actions.claim(key)`.
- Reads (`NnzOverlayData`, 6): `nowPlaying`, `queue`, `storage`, `streamStats`, `dropPack`, `dropArt`. Plus `spotify.playbackToken`, `template.render`, `widget.id|name`, `settings`, `onSettings`, `defineSettings`, `image`, `reportError`, `reportYouTubePlayerState`, `reportMediaSharePlayerState`.
- Reach: 6 data getters against the many REST getters. The overlay cannot read a reward list, a command list, a viewer, or a timer list unless a pipeline action returns it.

## Result for R4
- Script and overlay share one reach rule: pipeline actions. The way to "full API from code files and overlays" is to make every getter and setter a capability that both an action and an SDK member come from (the plan's option C).
- The overlay has a separate read set (6) that differs from the script grants (`user.get`, `stats.*`, `economy.read`, `music.nowPlaying`). R5 point 2 and 7 must compare their output shapes.
