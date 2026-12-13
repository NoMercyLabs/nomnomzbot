# Benchmark: pipeline editor

Date 2026-10-07, trimmed 2026-12-13. Streamer.bot, Firebot, Zapier, n8n, Make, Mix It Up, Node-RED, Apple Shortcuts and IFTTT facts come from the pages linked below. Rows for features we already have are removed (the research is done). What is left is the open backlog: each row names its plan slice in `SHORTCOMINGS-EXECUTION-PLAN.md`. "Missing" means no matching code in `dashboard/src/views/dashboard/pipelines/` when the row was written. Partial rows were measured on the removed KMP editor, so re-check the cell against the Vue editor before building the slice.

## Products

- Streamer.bot https://docs.streamer.bot/guide/core/actions
- Firebot https://docs.firebot.app/v5/core/effects
- Mix It Up https://mixitup.bot/docs/reference/special-identifiers
- Zapier https://help.zapier.com/hc/en-us/articles/18811411817741-Test-Zap-steps
- Make.com https://help.make.com/
- n8n https://docs.n8n.io/data/data-pinning/
- Node-RED https://nodered.org/docs/user-guide/editor/
- Apple Shortcuts https://support.apple.com/guide/shortcuts/welcome/ios
- IFTTT https://help.ifttt.com/hc/en-us/articles/37696590075547-How-do-I-check-my-Applet-activity-and-troubleshoot-issues

## Open features

| Feature | Seen in | Source | Status | Slice |
|---|---|---|---|---|
| Building: drag and drop to reorder or move a step into a group | Streamer.bot | https://docs.streamer.bot/guide/core/actions | partial | S-PIPE-UNDO-DUPLICATE |
| Building: several triggers on one action, shown in the editor | Streamer.bot | https://docs.streamer.bot/guide/core/triggers | partial (no trigger panel) | S-PIPE-TRIGGER-PANEL |
| Building: switch a single step off to find a fault | Streamer.bot | https://docs.streamer.bot/guide/core/actions | missing | S-PIPE-STEP-TOGGLE |
| Building: copy and paste steps | Streamer.bot | https://docs.streamer.bot/guide/core/actions | missing | S-PIPE-UNDO-DUPLICATE |
| Building: action queues, pause and resume | Streamer.bot, Firebot | https://docs.streamer.bot/guide/core/actions | missing | S-PIPE-QUEUES |
| Building: search for a step or pipeline | Node-RED | https://nodered.org/docs/user-guide/editor/ | missing | S-PIPE-FOLDERS |
| Building: reusable variable expressions with arguments (macros) | Firebot | https://docs.firebot.app/v5/core/variables | missing | S-PIPE-MACROS |
| Building: queue modes (sequential, custom) with priority items that jump the queue | Firebot | https://docs.firebot.app/v5/core/effect-queues | missing | S-PIPE-QUEUES |
| Building: runs of one type go one at a time, with per-group cooldown scopes | Mix It Up | https://mixitup.bot/docs/commands | missing | S-PIPE-RUN-LOCKS |
| Explaining: help panel for each block (what it does) | Node-RED | https://nodered.org/docs/user-guide/editor/ | partial (help text per field only) | S-PIPE-BLOCK-HELP |
| Explaining: reference list of all variables | Mix It Up | https://mixitup.bot/docs/reference/special-identifiers | partial | S-PIPE-BLOCK-HELP |
| Data: argument stack of all values at a step | Streamer.bot | https://docs.streamer.bot/guide/variables | partial | S-PIPE-STEP-IO |
| Data: text functions on a variable (lower, upper, length) | Mix It Up | https://mixitup.bot/docs/actions/special-identifier-action | partial | S-PIPE-BLOCK-HELP |
| Data: map fields from the real output of a tested step | Zapier, Make.com | https://help.zapier.com/hc/en-us/articles/8496343026701-Send-data-between-steps-by-mapping-fields | missing | S-PIPE-STEP-IO |
| Testing: pin sample data so later runs reuse it | n8n | https://docs.n8n.io/data/data-pinning/ | missing | S-PIPE-TEST-CASES |
| Testing: edit the sample data and save named test cases | n8n | https://community.n8n.io/t/pin-to-the-node-input-data-with-the-ability-to-manually-edit-the-input-data/128226 | partial (nothing saved) | S-PIPE-TEST-CASES |
| Testing: send a simulated real event | Streamer.bot | https://docs.streamer.bot/guide/core/triggers | missing | S-PIPE-SIMULATE-EVENT |
| Testing: simulate any event type with placeholder data you fill in, then run the effects | Firebot | https://docs.firebot.app/v5/core/events | missing | S-PIPE-SIMULATE-EVENT |
| Testing: per-step data in and data out | Zapier | https://help.zapier.com/hc/en-us/articles/18811411817741-Test-Zap-steps | partial | S-PIPE-STEP-IO |
| Testing: inspect variables of a past run | Streamer.bot | https://docs.streamer.bot/faq/view-variables | partial | S-PIPE-STEP-IO |
| Testing: re-run a past execution with its data | n8n | https://docs.n8n.io/workflows/executions/debug/ | missing | S-PIPE-RERUN |
| Testing: Play button on every command in the list | Mix It Up | https://mixitup.bot/docs/commands | partial (inside the open editor only) | S-PIPE-PLAY-BUTTON |
| Testing: button on the trigger runs the flow by hand | Node-RED | https://nodered.org/docs/user-guide/nodes | partial (dry-run only) | S-PIPE-PLAY-BUTTON |
| Testing: debug panel with filter by step, pause, clear | Node-RED | https://nodered.org/docs/user-guide/editor/sidebar/debug | partial | S-PIPE-DEBUG-PANEL |
| Errors: per-step error route (retry, ignore, fallback) | Make.com | https://help.make.com/error-handling | partial (try block only) | S-PIPE-ERROR-ROUTE |
| Errors: clear message while editing that says how to fix it | IFTTT | https://help.ifttt.com/hc/en-us/articles/43254066003099-How-to-troubleshoot-errors-when-editing-an-Applet | partial | S-PIPE-EDIT-ERRORS |
| Organising: duplicate a pipeline | Streamer.bot, Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | missing | S-PIPE-UNDO-DUPLICATE |
| Organising: undo and redo | n8n | https://docs.n8n.io/build/keyboard-shortcuts | missing | S-PIPE-UNDO-DUPLICATE |
| Organising: folders or groups | Apple Shortcuts, Streamer.bot, Node-RED | https://support.apple.com/guide/shortcuts/welcome/ios | missing | S-PIPE-FOLDERS |
| Sharing: export and import a pipeline | Streamer.bot, Node-RED | https://docs.streamer.bot/guide/core/actions | missing | S-PIPE-EXPORT |
| Sharing: community gallery of shared pipelines | Streamer.bot, Apple Shortcuts | https://docs.streamer.bot/guide/core/actions | missing | S-PIPE-EXPORT |
| Sharing: download and upload pipelines made by others | Mix It Up | https://mixitup.bot/docs/commands | missing | S-PIPE-EXPORT |
| Sharing: export chosen pipelines, events, queues and counters as one file with name, description and version | Firebot | https://docs.firebot.app/v5/core/setups | missing | S-PIPE-SETUPS |

Decided not to do: run from voice, widget or watch (Apple Shortcuts; the bot runs on the server for chat events, so no device surface applies). Cloud sync of personal shortcuts (pipelines already live on the server per channel).

## Ranking (open slices only)

1. S-PIPE-BLOCK-HELP: a help panel with a plain example per block answers "what does this do" at the moment of doubt (Node-RED).
2. S-PIPE-TEST-CASES: saved named sample events make testing repeatable without typing key=value lines (n8n pinned data).
3. S-PIPE-SIMULATE-EVENT: one click that fakes a real follow or raid shows the true result with real fields (Streamer.bot Test Trigger).
4. S-PIPE-STEP-IO: showing data in and data out per step tells the streamer which step went wrong and why (Zapier).
5. S-PIPE-UNDO-DUPLICATE: copying a working pipeline is how non-coders make variants safely; undo removes the fear of trying things (Streamer.bot, Shortcuts, n8n).
6. S-PIPE-STEP-TOGGLE: switching one step off finds a fault without deleting work (Streamer.bot).
