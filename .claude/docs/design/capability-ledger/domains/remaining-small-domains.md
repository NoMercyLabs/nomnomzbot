# Domains: analytics, channels, spam_defense, media_share, vts, marketplace, giveaway_code_pools and 13 small ones (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route names and keys read this turn). Status: DRAFT, grouped. Owner services, pipeline and script reach not grepped for this group (`?`). Earlier greps found no action for these names, but I did not search each name. States: S same, D differs, M missing, ? not checked.

20 domains, 107 routes (sum checked: analytics 14, channels 20, favorite_emotes 3, federation 7, giveaway_code_pools 7, import 1, invites 1, kick_webhook 1, marketplace 8, media_share 10, oauth_relay 2, player_buttons 2, public_song_request 4, read_aloud 2, render_manifest 1, sdk 2, spam_defense 10, viewer_chat 4, vts 6, you_tube_members 2 = 107).

Rule (plan lines 196-203): default is expose under the IAM key. `not possible` only with one of the four fixed reasons.

## Groups

| domain (routes) | keys | class | proposal |
|---|---|---|---|
| analytics (14) | `analytics:read`, `analytics:viewer:read`; 3 viewer routes `(none)` incl. `set_viewer_opt_out` | channel reads | Expose all reads on every surface (pipeline and script M today). The 3 no-key routes are viewer self-service (own data class). |
| channels (20) | `setup:write`, `dashboard:read`, `widget:*`; 4 routes `(none)`: `list_channels`, `onboard_channel`, `search_directory`, `get_moderated_channels` | channel settings and lifecycle | Reads and settings expose under key. `delete_channel`, `reset_channel`, `join`, `leave`: expose under `setup:write` (rule), blast-radius preview exists. `get_overlay_token`, `rotate_overlay_token`: token, reason 3 for script. The 4 no-key routes are the open ones in `R9-slice-list.md` (no-key routes). |
| spam_defense (10) | `spam:detections:*`, `spam:lockdown:*`, `spam:policy:*` | moderation family | Clear key family. Lockdown engage and end are the strongest pipeline use ("on raid, engage lockdown"). Expose. |
| media_share (10) | `media:read`, `media:write`, `media:moderate` | queue | Approve, reject, skip, reorder, mark played have no action: pipeline M. Matches the music queue gap. Expose. |
| vts (6) | `vts:config:*`, `vts:control` | integration | `control` is a clean pipeline and script candidate (VTube Studio hotkeys). Bridge token rotate: reason 3. |
| marketplace (8) | `bundles:read`, `bundles:import`, `bundles:publish` | content | Publisher token routes (3): reason 3. Search, get, install, publish: expose. |
| giveaway_code_pools (7) | `giveaways:codes:write` | giveaway | `reveal_winner_code` is a read of a secret under a write key: reason 3 for script and pipeline. Others expose. Fits the giveaway draft. |
| federation (7) | `audit:read`, `iam:manage` | operator-grade | Peer trust and keys: same class as the platform draft (operator console), peer keys reason 3. |
| viewer_chat (4) | `chat:viewer:read`, `chat:viewer:send` | viewer chat (a viewer reading and sending via the dashboard) | `send_message` is a fifth chat send route. Add to the R5 `chat.send` trace (not yet traced: `?`). |
| you_tube_members (2) | `community:read` | platform read | Expose. Only YouTube reads. |
| sdk (2) | `sdk:read` | catalogue | `get_event_catalog` and `get_types` are the existing catalogue endpoints. Source for dropdowns and autocomplete (script editor). Expose. Directly relevant to the plan: this is what option C extends. |
| player_buttons (2) | `music:queue:read`, `music:config:write` | music config | Fits the music draft (Deck buttons). Expose. |
| favorite_emotes (3) | `(none)` | own data | Own-data class. |
| import (1) | `commands:write` | one-off migration | `import_stream_elements`: expose under key; one-shot tool. Low. |
| anonymous plumbing (8 routes) | `invites.get_invite`, `kick_webhook.receive`, `oauth_relay` 2, `public_song_request` 4 (get page and submit by channel and by id), `read_aloud` 2 (speak, speak cached), `render_manifest` 1 (`(none)`) | public or vendor entry | Not user capabilities (entry points). `public_song_request.submit` and `read_aloud.speak` still map to capabilities (`music.queue.add`, `tts.speak`): reverse walk must point them at the music and tts owners, not create new ids. |

Added by the coverage check: `voice_listener_page.get` (GET `voice-listener`, anonymous) and `voice_trigger_report.report` (POST `overlay/voice-trigger/report`, anonymous). Both are plumbing for voice triggers: the page hosts the listener, the report posts a heard phrase. Plumbing flag, no user capability. The phrase report is the entry of the `voice_triggers` capability (see `automation-content.md`). These 2 routes bring the file to 109 routes in 22 domains.

## Coverage check (2026-11-28)
Command: for each of the 137 headings of `R2-rest-ledger.md`, `grep -F` the domain name in `domains/`. Positive control: the heading list sums to 996 routes, equal to the ledger total. Result: 134 of 137 match. The 3 misses: `pick_lists` (7 routes; it is the `picklist.md` draft under another spelling, matched by hand), `voice_listener_page` and `voice_trigger_report` (added above). Domain-level mapping is now 137 of 137. Route-level mapping (each of 996 routes to one capability id) is still not done.

## Findings
1. **Anonymous routes that carry a capability.** `public_song_request.submit`, `submit_by_channel` and `read_aloud.speak` are open entry points for a capability that is keyed elsewhere (`music.queue.add`, `tts.speak`). Same capability, different gate. R6 must record that the gate differs by entry and why. High.
2. **Viewer chat send** is another route into chat send (R5 trace had 4 implementations, this is a fifth). High.
3. **`reveal_winner_code` under a write key** reads a secret. Key tier too weak for the verb. Medium.
4. **`analytics` is read-only and fully keyed**, yet no script or pipeline reaches it. An "after stream, post top commands" pipeline is impossible today. Medium.
5. **`sdk` endpoints are the seed of the catalogue.** The catalogue (option C) can start by generating from them rather than a new store: reuse first. High for design.
6. **Count correction for the whole group lists:** 8 anonymous or plumbing routes in this file, plus those in earlier drafts, shrink the "user capability" population. The ledger should carry a `plumbing` flag so they are not counted as `missing`. R4 item.

## Not read
Owner services, pipeline and script reach per domain, events (spam detection, lockdown, media request approved, VTS hotkey fired), option sources, chat built-ins, the remaining `voice_*` and any domain not named in R2 headings (a final check that all 125 headings have a draft is the unmapped=0 step, not yet run).
