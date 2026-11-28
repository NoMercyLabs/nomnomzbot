# R6: script and overlay reach is every pipeline action (correction)

Built 2026-11-28 from three source reads this turn: `CustomCode/ScriptCapabilityBroker.cs:38-93`, `CustomCode/ScriptActionInvoker.cs:20-105`, `Commands/OwnerActionService.cs:27-109`.

## What the code does
1. The fixed script catalogue has 27 entries (lines 40-80): `vars.read`, `vars.write`, `args.get`, `user.get`, `user.lookup`, `chat.send`, `chat.reply`, `music.queue`, `music.nowPlaying`, `economy.read`, `http.fetch`, `storage.get|set|delete|list`, `tts.speak`, `tts.speakSequence`, `widget.emit`, `reward.get`, `reward.update`, `stats.viewer`, `stats.stream`, `template.render`, `tts.voice.get|set|list`, `schedule.pipeline`. Tiers: `low` or `tos` only. (An earlier Grep showed 24 because its pattern missed the three `tts.voice.*` keys, which have two dots. 24 + 3 = 27, matching R1.)
2. Any registered `ICommandAction` is reachable from a script. `ActionGate` (lines 87-93) builds a grant `actions.invoke:<type>` (tier `tos`) for each action type that is registered. There is no allowlist and no prefix filter. So a script can run `song_skip`, `ban`, `obs_*`, `start_raid`, and every other action.
3. `OwnerActionService.RunAsync` executes it. It finds the action by type (lines 56-62), then checks one key, `pipelines:write`, for the channel owner (line 37, 75-85). It does not check the action's own IAM key. Then it rate-limits to 60 invocations a minute per partition (line 44, 87-97) and times out at 45 seconds (line 47). A failed run publishes `OwnerActionFailedEvent` to the inbox, tagged `script` or `widget` (lines 115-137). Widgets use the same service, so an overlay reaches every action the same way.
4. The token surface is narrower: automation `invoke` and the Stream Deck use a prefix allowlist (`music_`, `obs_`). Script and overlay are not limited that way.

## What this corrects
My domain drafts wrote the script cell as `M` for most capabilities that have a pipeline action, and several said "script has 0 of N". That was wrong where an action exists. Rule from now on: **if a capability has a pipeline action, its script cell is `S via actions.invoke:<type>` and its overlay cell is `S via widget invoke`.** The gap is only where no action exists (reads, setup, management). The headline "script reach is tiny" must read: script reaches every action (126), but only 27 direct typed members, and nothing that has no action (about 940 REST routes have no action at all, and no read has one in most domains).

Affected lines, corrected in this commit: `domains/obs.md` finding 1, `domains/music.md` finding 3, `domains/tts.md` finding 1, `domains/moderation.md` finding 2, `R5-trace-music-skip.md` open point. Other drafts that say "Script M" next to a pipeline `S` or `D` cell have the same error. Not yet swept: `reward.md`, `timer.md`, `quote.md`, `picklist.md`, `giveaway.md`, `economy.md` already show `actions.invoke` in their cells; `chat.md`, `discord.md`, `community-stream-viewers.md` do not, and still need the rule applied (`?` list below).

## New findings from the read
1. **Permission mismatch (R6, high).** Script and overlay actions run under the owner's single `pipelines:write` key, not under the action's own key. A channel owner who has `pipelines:write` but lacks, say, `moderation:ban` still lets a script ban. Whether the action bodies re-check their own key: not read (`ExecuteAsync`, line 139 on). This is the case where "one capability, one key" is false today. It decides R6's join table: the grant for a script call must be the capability's key.
2. **The gate is per action type, not per capability.** A script that names `actions.invoke:ban` gets all of `ban`. Fine-grained scoping (ban only with a duration under N) does not exist. Not a gap for the plan; a note for R6.
3. **One key vocabulary gap stays:** direct typed members (`chat.send`, `music.queue`, `reward.update`) are separate grants from the same capability reached through `actions.invoke:send_message`. `chat.send` direct and `actions.invoke:send_message` are two routes to one owner method (matches the R5 chat trace).
4. **Rate limit of 60 a minute** applies to the invoke path only. The typed members (`chat.send`) have their own limits, not compared.

## Not read
`OwnerActionService.ExecuteAsync` (does the action re-check its key?), `IOwnerActionService` callers, the widget invoke controller, the overlay SDK's `actions.invoke` binding, whether an action marked "critical" is excluded anywhere (the broker comment says no critical capability reaches `run_code`, line 37, but `ActionGate` adds no tier filter: contradiction to resolve).

## Sweep list still to correct
`chat.md`, `discord.md`, `community-stream-viewers.md`, `widgets-overlay-sound.md`, `automation-webhooks-integrations.md` (webhook action `send_webhook`), `identity-access.md` (no actions: fine), `billing.md` (no actions: fine).
