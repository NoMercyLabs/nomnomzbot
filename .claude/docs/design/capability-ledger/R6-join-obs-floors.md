# R6 join, OBS: key tier and floor versus what an action enforces

Checked 2026-11-28. Reads: `ActionDefinitionSeeder.cs:373-389` and `:184`, `ObsController.cs` (Grep of `RequireAction("obs:control:broadcast")`: lines 501, 511, 563, 574, 585), `Obs/PipelineActions/*.cs` (Grep of `ActionType`, `ctx.BroadcasterId` and floor comments). This answers two open R6 questions for OBS only. Other areas are not read.

## What the keys say (REST)
| key | default role | tier | grantable |
|---|---|---|---|
| `obs:config:read` | Broadcaster | - | yes |
| `obs:config:write` | Broadcaster | Critical | no |
| `obs:control` | Editor, floor lowerable to Mod (`MFloor`) | Critical | yes |
| `obs:scene:read` | Mod | - | yes |
| `obs:control:broadcast` | Broadcaster | Critical | yes |
`obs:control:broadcast` guards 5 REST routes (start and stop stream and recording, raw requests; seeder comment line 375 says "start/stop stream & recording, raw requests ... broadcaster-only").
`pipelines:write` is a Mod key (`:184`).

## What the actions enforce
- Source comments call the scene, audio and build actions "Moderator floor" and the output and raw actions "Broadcaster floor in the palette" (`ObsOutputAndRawActions.cs:21`). The Grep found no role or key check inside any OBS action body: each calls the owner with `ctx.BroadcasterId`. So the "floor" is a label for the action palette, not a runtime check. (Not proven for the palette code itself: `?`. I did not read the palette filter.)
- `obs_request`, `obs_request_batch` and `obs_call_vendor` pass any OBS WebSocket request to the owner (`ObsOutputAndRawActions.cs:167,239,318`).

## Mismatch (answers the open contradiction)
1. Floor tiers do not fold into key tiers. A key carries a tier and a floor on REST. A pipeline action carries neither.
2. A script or overlay reaches every action through `actions.invoke:<type>`, gated by `pipelines:write` (Mod). So a Mod-level writer can run `obs_request` with `StartStream` or `StopRecord`, which REST gives only to `obs:control:broadcast` (Broadcaster, Critical). The broker comment "no critical capability reaches `run_code`" is true for keys it mints by name, but `ActionGate` has no tier filter, so Critical OBS control is reachable.
3. Not proven by running it: I read the code path, I did not invoke `obs_request` from a script. A runtime proof needs a test that calls the invoke path with a Mod user and `obs_request`. That test is the first slice check (it must fail today).
4. This is the plan's default made concrete: "risk is handled by permission". The fix under option C is that the capability's key (with tier and floor) is checked on every surface, including the action and the invoke path, with no per-surface key.

## Count
OBS action types in the R4 table: 22 (21 named plus the raw group). Of these, 3 raw actions plus the output actions map to a broadcaster-only REST key and carry no runtime check: exact count of output actions needs the action table column; the table lists the route twin but not the key. Add a `key` and `floor` column to `gen-action-table.mjs` as the next step.

## Not done
The palette filter that applies the floor label. The same join for the other 24 action areas (music, tts, moderation, currency and so on). Whether `OwnerActionService` could carry the acting user so the key check can run.
