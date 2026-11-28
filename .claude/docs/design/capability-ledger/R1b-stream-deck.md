# R1b: Stream Deck action mapping

Checked 2026-11-28. Sources: `Infrastructure/AutomationApi/StreamDeckActions.cs`, `dashboard/src/lib/streamDeckActions.ts`, R1 dump `actions.json`.

## How a key reaches an action
- A key names a pipeline action. The automation API runs it as an action target (`StreamDeckActions.TargetFor`, `:37-48`). Each action field becomes a `{field}` placeholder that the key's settings fill.
- The server only accepts action names with an allowlisted prefix: `music_` and `obs_` (`StreamDeckActions.cs:28`). Any other action type is refused as a Stream Deck action.
- The dashboard list (`streamDeckActions.ts`, 25 entries by `type:` count) copies the plugin's tray keys. A test ties it to the plugin manifest.

## Reach
- Registered actions: 126. Matching the two prefixes: 43. The other 83 are not reachable from a key by this rule.
- Not matched although related: 14 `song_*` actions are music-category but have no `music_` prefix. Also unmatched: `vts_` 6, `tts_` 3, `scene_` 2, `redemption_` 2 (reward), `shoutout`, `widget`, `ban`, `timeout`, `delete` and the rest.
- So the prefix list, not the owner decision of 2026-10-13 ("every action reachable from any place"), decides Stream Deck reach today. The comment in the file says a new device family adds its prefix, so a new family is a code change.

## For R4 and R8
- Row cell `Deck` is `same` only for the 43 prefixed actions. All other capabilities are `missing` there.
- Under option C (one capability catalogue) the prefix allowlist goes away: a key picks any capability the user may run, with arguments from the same field descriptors.
- Getters: a key can only run actions, so reads (list, get) cannot be a key target. R4 must decide if a read result may show on a key title. This is a design question for R8.
