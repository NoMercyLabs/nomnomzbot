# R5 trace: music.skip (second ten-point trace)

Built 2026-11-28 from source reads this turn. Proof is file reads only; no test was run. A point with no read is `?`.

Owner method: `IMusicService.SkipAsync(broadcasterId, skippedByUserId, skippedByPlatform, ct)` (`Music/MusicService.cs:421`). It sends `OwnerSkip` to the playback director and returns the director's answer. Point 1 holds for every caller found below.

Callers found (Grep `SkipAsync`, control: `MusicService.cs:421` itself hit):
- REST `POST channels/{id}/music/skip`: `MusicController.cs:481-490`, `[RequireAction("music:queue:moderate")]`.
- Pipeline `song_skip`: `Music/PipelineActions/SongSkipAction.cs:46-66`.
- Pipeline `music_next`: `Music/PipelineActions/MusicControlActions.cs:241-253`.
- Chat built-in `!skip`: `Commands/Builtins/MusicBuiltins.cs:78-121`.
- Also internal callers: `BanSongBuiltin.cs:105`, `SongBanAction.cs:93`, `SongWrongAction.cs:407`, `MusicService.cs:2375`.
- Automation REST: no skip route. The only music hits in `AutomationApi/` are the Stream Deck prefix list and a pipeline scan (`AutomationCommandService.cs:734`, `:741`, `StreamDeckActions.cs:27`).
- Script: no `music` grant in `CustomCode/` (Grep, 0 hits for `music_next|song_skip|music.skip`). Whether `actions.invoke` reaches `song_skip` or `music_next`: yes, read 2026-11-28. `ScriptCapabilityBroker.ActionGate` (lines 87-93) grants `actions.invoke:<type>` for every registered action with no allowlist, and `OwnerActionService.RunAsync` runs it under the owner's `pipelines:write` key (`R6-script-reach-correction.md`).

## Result: point 1 is the same on all 4 present entries; the other points differ

| # | Point | REST | Pipeline `song_skip` | Pipeline `music_next` | Chat `!skip` |
|---|---|---|---|---|---|
| 1 | Service method | `SkipAsync` | `SkipAsync` | `SkipAsync` | `SkipAsync` |
| 2 | Inputs | none | none | none | none |
| 3 | Validation | none beyond route id | none | none | viewer may skip only their own request |
| 4 | Templates | n/a | hard-coded line | none | composed from translation slots |
| 5 | Permission | key `music:queue:moderate` | none at action level read | same | moderator, or owner of the song |
| 6 | Caller context | `NameIdentifier` claim, platform `null` | trigger user and platform | trigger user and platform | trigger user and platform |
| 7 | Output | `{message:"Skipped to next track."}` | `ActionResult` "skipped" | `ActionResult` "skipped" | chat reply |
| 8 | Errors | `ResultResponse(result)` | failure text from the result | failure text from the result | `SkipFailureReplyAsync`, translated |
| 9 | Side effects | none besides the skip | sends English chat line `"Skipped to the next track."` | none | moderator cooldown set; chat reply |
| 10 | Limits | none read | none | none | moderator cooldown window; viewer own-song rule |

## Differences, with severity
1. **Two pipeline actions do one job.** `song_skip` and `music_next` both call `SkipAsync` with the same arguments. Only `song_skip` posts to chat. Per the plan this is a duplicate: one id, one owner, one written reason or one removed. Medium.
2. **Hard-coded English chat line in `song_skip`** (`SongSkipAction.cs:62`). The chat built-in uses translation slots. The pipeline line cannot be translated or changed by the streamer. Medium. Candidate for the rule "translations never in code".
3. **Stream Deck reaches `music_next` but not `song_skip`.** The allowlist is the prefixes `music_` and `obs_` (`StreamDeckActions.cs:28`), so `song_skip` and every other `song_*` action are out of reach. This is the allowlist gap from R1b, now shown on a real capability. High for the "every surface" goal.
4. **No automation REST route for skip.** A token holder cannot skip except through the Stream Deck action path. Medium. (The `invoke` route exists; whether it runs `music_next`: the prefix list says yes for a Deck key.)
5. **The rule for who may skip differs by entry.** REST needs `music:queue:moderate`. Chat lets a viewer skip their own request. Pipeline checks nothing at action level, so the permission depends on who may trigger the pipeline. Two permission models for one capability. High; R6 join.
6. **Caller platform lost on REST.** REST passes `null` as the platform, the others pass the real one. Low `?`: effect on credit or logs not read.
7. **No event for a skip.** Not read: whether `SkipAsync` emits a domain event. `?`. Check before the event ledger says "missing".

## Proof state
- "same" cells: point 1 only, on 4 of 4 present entries (shared trace: the four call sites above).
- Open: the script path (`actions.invoke`), the webhook and overlay surfaces, `SongRequestQueueReconciler` side effects, events.

## What this adds to the chat.send trace
`music.skip` shows the better case: one owner method already exists and every caller uses it. The problems here are at the edges (duplicates, permission model, reach limits, untranslated text), not at the owner. Option C fixes the edges once; it does not need a new owner for this capability.
