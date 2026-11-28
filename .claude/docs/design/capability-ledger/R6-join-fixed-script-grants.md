# R6: join table, the 27 fixed script grants against REST keys (first slice)

Built 2026-11-28. Script side: `ScriptCapabilityBroker.cs:40-80` (read). REST side: keys from `R2-rest-ledger.md` (Grep this turn). Join is by hand, by what the grant does. `none` means I found no REST route for it. `?` means I could not decide without reading the owner service. Keys in the REST column are checked by `check-join.mjs` (they must exist in the ledger).

Tier column: the grant's tier in the broker (`low` or `tos`). SideEffect: the broker's flag.

| script grant | tier | side effect | REST route (id) | REST key | same key? | note |
|---|---|---|---|---|---|---|
| `chat.send` | tos | yes | `chat.send_message` | `chat:send` | D: two vocabularies | R5 chat trace: 4 implementations |
| `chat.reply` | tos | yes | `chat.send_message` (reply field?) | `chat:send` | ? | reply may be a field of the same route |
| `music.queue` | tos | yes | `music.add_to_queue` | `music:request:submit` | D | a request add, as the music draft says |
| `music.nowPlaying` | low | no | `music.get_now_playing` | `music:queue:read` | D | |
| `economy.read` | low | no | `currency.get_account` | `economy:account:read` | D | which of 3 account reads the grant uses: not read |
| `reward.get` | low | no | `rewards.get_reward` | `reward:read` | D | |
| `reward.update` | tos | yes | `rewards.patch_reward` | `reward:manage` | D | |
| `tts.speak` | low | yes | none | none | n/a | no plain speak route; only `tts_config.test_voice` (`tts:voice:test`) |
| `tts.speakSequence` | low | yes | none | none | n/a | same |
| `tts.voice.get` | low | no | `tts_config.get_user_voice` | `tts:voice:read` | D | |
| `tts.voice.set` | low | yes | `tts_config.set_user_voice` | `tts:uservoice:write` | D | |
| `tts.voice.list` | low | no | `tts_config.get_voices` | `tts:voice:read` | ? | |
| `widget.emit` | low | yes | `widget_test_event.fire` | `widget:write` | ? | test event is not the same as emit |
| `stats.viewer` | low | no | `viewer_profile.get_profile` | `chat:viewer:read` | ? | profile source "same as `{viewer.*}` stats" per broker comment |
| `stats.stream` | low | no | `dashboard.get_stream_stats` | `dashboard:read` | ? | the overlay copy is anonymous |
| `user.get` | low | no | `users.get_user` | none (no key) | D | open no-key route in `R6-no-key-routes.md` |
| `user.lookup` | low | no | none | none | n/a | Helix Get Users by login with the app token; no REST route |
| `template.render` | low | no | `templates.get_helpers` | `commands:read` | ? | helpers list is not the render |
| `schedule.pipeline` | low | yes | `pipelines.test_run_pipeline` | `pipelines:write` | ? | different thing: delayed run; no REST route for a delayed run found |
| `vars.read`, `vars.write`, `args.get` | low | read, write, read | none | none | n/a | script-local; no REST |
| `storage.get` | low | read | `overlay.get_script_storage_value` | anonymous | D | overlay-token read only |
| `storage.set` | low | write | none | none | n/a | no REST route |
| `storage.delete` | low | write | none | none | n/a | no REST route |
| `storage.list` | low | read | none | none | n/a | no REST route |
| `http.fetch` | tos | yes | none | none | n/a | outbound call; the `egress_allowlist` keys (`egress:allowlist:*`) govern it |

Count: 27 grants = 18 rows of one grant + vars/args 3 + storage 4 + 2 (the 3 `tts.voice.*` are counted in the 18). Check: 1 chat.send, 2 chat.reply, 3 music.queue, 4 music.nowPlaying, 5 economy.read, 6 reward.get, 7 reward.update, 8 tts.speak, 9 tts.speakSequence, 10-12 tts.voice x3, 13 widget.emit, 14 stats.viewer, 15 stats.stream, 16 user.get, 17 user.lookup, 18 template.render, 19 schedule.pipeline, 20-22 vars/args, 23-26 storage, 27 http.fetch = 27. ✓.

## Result
- **Same key on both sides: 0 of 27.** The two vocabularies never meet (REST `domain:noun:verb`, script `noun.verb`). This confirms R6's earlier "1 of 27 after normalizing" in a stricter form: even where I judged the route to be the same capability, the strings differ.
- **No REST counterpart for 10 grants:** `tts.speak`, `tts.speakSequence`, `user.lookup`, `vars.*`, `args.get`, `storage.set|delete|list`, `http.fetch`. For `tts.speak`, `user.lookup` and `storage.*` that is a gap in REST (a token or dashboard cannot do it). For `vars.*` and `args.get` it is correct (script-local).
- **Tier is a third vocabulary.** `low` and `tos` is a platform-safety tier, not a permission. The plan's permission model (R6) must say how it relates to the IAM key: proposal in `R7-R9-proposal.md` (unchanged).
- **Several grants guard a write under a read-style name** (`music.queue`, `economy.read` is honest). `widget.emit` has no true REST twin.

## Not done
Same join for the 126 `actions.invoke:<type>` grants against their REST keys (needs the capability ids from R7). Owner service reads for the rows marked `?`. The automation-scope column (token scopes) of the join.
