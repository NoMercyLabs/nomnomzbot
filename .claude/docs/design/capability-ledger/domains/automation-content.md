# Domains: commands, builtins, pipelines, pipeline_*, event_responses, event_store, event_sub, code_scripts, chat_triggers, voice_triggers, custom_data_sources, bundles, templates, channel_* (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route names read this turn) and a Grep of `ScriptCapabilityBroker.cs`. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (ledger headings): `commands` 8, `builtins` 9, `pipelines` 11, `pipeline_executions` 2, `pipeline_options` 1, `event_responses` 8, `event_store` 6, `event_sub` 4, `code_scripts` 14, `chat_triggers` 4, `voice_triggers` 5, `custom_data_sources` 10, `bundles` 6, `templates` 1, `channel_action_run` 1, `channel_bot` 4, `channel_federation` 3 = 97 routes in 17 domains (sum checked: 8+9+11+2+1+8+6+4+14+4+5+10+6+1+1+4+3 = 97).

## Fact fix: the full fixed script grant list (Grep of `new("x.y"`, 25 hits)
`vars.read`, `vars.write`, `args.get`, `user.get`, `user.lookup`, `chat.send`, `chat.reply`, `music.queue`, `music.nowPlaying`, `economy.read`, `http.fetch`, `storage.get`, `storage.set`, `storage.delete`, `storage.list`, `tts.speak`, `tts.speakSequence`, `widget.emit`, `reward.get`, `reward.update`, `stats.viewer`, `stats.stream`, `template.render`, `schedule.pipeline`, plus the generic `actions.invoke` family counted before (R1: 27 fixed grants; my Grep pattern shows 25, two more may use another form: `?`).
Corrections to earlier drafts: the identity draft said no user read exists in script. `user.get` and `user.lookup` exist (a viewer read, so `users.get_user` is partly reached). The reward draft's script cells (`reward.get`, `reward.update`) match this list. The overlay draft's script cell for storage is right: `storage.*` exists, so the overlay's `get_script_storage_value` reads what scripts write. `schedule.pipeline` is a grant that starts a pipeline: script to pipeline reach exists in that one direction.

## Groups

| group | REST (routes) | Pipe | Script |
|---|---|---|---|
| commands: create, update, delete, get, list, presets, reset, blast radius | `commands` 8 | M | M |
| builtins (built-in commands and replies): list, get, enable, settings, reply set and reset, speak with TTS | `builtins` 9 | M | M |
| pipelines: CRUD, validate, test run, action catalogue, platform default | `pipelines` 11 | M (no action starts or edits a pipeline) | D `schedule.pipeline` (start later only) |
| pipeline runs: list, get, options | 3 | M | M |
| channel action run: run an action by name | `channel_action_run.run` 1 | n/a (this is the invoker) | D `actions.invoke` |
| event responses: list, get, upsert, reset, test, alert queue, overlay, catalog | `event_responses` 8 | M | M |
| event store: journal read, replay, rebuild, import, export | `event_store` 6 | M (operator-like) | M |
| EventSub subscriptions: list, create, delete, reconcile | `event_sub` 4 | M | M |
| code scripts: CRUD, versions, publish, test run, project | `code_scripts` 14 | M | M |
| chat triggers, voice triggers | 4 + 5 | M | M |
| custom data sources: CRUD, test, fetch test, search | 10 | M | D `http.fetch` (generic) |
| bundles (export, import, inspect, uninstall) | 6 | M | M |
| template helpers list | `templates.get_helpers` 1 | n/a | S `template.render` renders (list of helpers M) |
| channel bot: connect, disconnect, status, scopes | `channel_bot` 4 | M | M |
| channel federation | `channel_federation` 3 | M | M |

## Findings
1. **The pipeline editor is itself a capability set with no pipeline or script entry.** Create, update, delete, validate, run and list of pipelines (11 routes) and of commands, event responses, chat triggers, voice triggers, timers (earlier draft) and code scripts have no action. A script cannot create a command, a pipeline cannot enable a built-in, and nothing can run another pipeline now (only `schedule.pipeline` later). This is the plan's "every surface exposes every feature" at its widest gap. High. Default is expose under the IAM key.
2. **`actions.invoke` is the only generic bridge** from script to the 126 actions, and the Stream Deck/automation `invoke` has the prefix allowlist. Script `actions.invoke` has no allowlist: read 2026-11-28 (`R6-script-reach-correction.md`). The earlier "25 hits plus two" note on the grant list is resolved: 24 hits plus `tts.voice.get|set|list` (a pattern miss) = 27.
3. **Two test paths with different shapes**: `pipelines.test_run_pipeline`, `code_scripts.test_run`, `event_responses.test_event_response`, `custom_data_sources.test` and `test_fetch`, `widget_test_event.fire`: five "test run" routes, one idea (a dry run with sample data). One capability `*.test` with one result shape is the cleaner row. R7 question. Medium.
4. **Blast-radius reads recur** (`delete blast radius` in commands, bundles, code_scripts, custom_data_sources, pipelines): a get that previews a delete. A shared pattern: one capability family `*.delete.preview`. Rule of Three met. R7 item. Low.
5. **`event_store` import, replay, rebuild** are operator-grade. Candidate for the operator class from the platform draft; the keys of these 6 rows were not read (`?`).
6. **`event_sub.*` routes manage Twitch subscriptions** by hand: create, delete, reconcile. Per R3 the vendor surface (EventSub) is covered by the event ledger, not this one. Whether a user should create raw subscriptions: `?`, probably `not possible: wrong direction` for user surfaces, since the platform owns subscriptions. Needs a decision before closing.
7. **`code_scripts` has versions and publish** (14 routes), the richest lifecycle of any user object. The editor offers no dropdown values (R1b finding), so the argument and autocomplete directive hits this domain hardest. High for the arguments goal.

## Not read
Owner services (`ICommandService`, pipeline engine, script service), the argument names of the actions in this group, events (command created, pipeline failed, script published, event response fired), the keys on each row (not extracted per row in this turn), chat built-ins that manage commands (`!addcom`?), Stream Deck reach for `channel_action_run`.
