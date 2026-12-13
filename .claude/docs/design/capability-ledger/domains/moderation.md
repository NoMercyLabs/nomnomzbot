# Domain: moderation (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## moderation`, 80 routes, lines 856-939) and Grep reads this turn. Status: DRAFT, coarse grain: rows are groups of REST routes, not one row per owner method. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Counts: 80 REST routes (about 45 `do`, 35 `get`). Pipeline actions found by Grep of `ActionType =>`: `ban`, `timeout`, `delete_message` (in `Moderation/PipelineActions/`) and `shoutout` (in `Stream/PipelineActions/`). That is 4. Script: 0 grants (Grep `moderation|shoutout|mod.` in `ScriptCapabilityBroker.cs`, 0 hits; the same file matched `chat.` and `music.` in other greps). Automation REST: `R9-slice-list.md` (no-key routes) lists none for moderation (not rechecked here: `?`). Deck: no prefix.

Note: `ban` and `timeout` name only two of the many REST verbs. My action Grep for `unban|warn|clear_chat|shield|nuke|...` found only `shoutout`. Absence needs a positive control: the same pattern form matched `shoutout`, so the form works.

## Rule check (plan lines 196-203)
Finding 5 proposes "W" (withheld) for mass ban and nuke. The plan forbids `withheld` on a user surface. Correct reading: expose under the IAM keys (`moderation:ban`, `moderation:nuke`) on every surface, and keep the product rules that already guard them (mass ban opt-in only, live-only bans, dangerous caps per user). The R6 safety review checks those guards; it does not remove the capability.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script | Auto |
|---|---|---|---|---|
| ban / unban / timeout / warn | `ban_user`, `perform_action`, `unban_user`, `unban_user_scoped`, `warn_user` (moderation:ban, unban, warn) | D `ban`, `timeout`; M `unban`, `warn` | M | ? |
| mass ban and its opt-ins | `mass_ban`, `preview_mass_ban`, `list_mass_ban_batches`, 3 opt-in routes, `get/set_mass_ban_opt_in` (9 routes) | M | M | ? |
| nuke | `nuke`, `revert_nuke`, `list_nuke_batches` (3) | M | M | ? |
| clear chat, delete message | `clear_chat` (moderation:delete_message), `chat.delete_message` | M `clear_chat`; S `delete_message` | M | ? |
| shield mode | `get_shield_mode`, `set_shield_mode` | M | M | ? |
| shoutout (7 routes: shoutout, auto-shoutout get/set, overrides get/set/delete, suggestions get/dismiss, template get/set) | key `moderation:shoutout` and `moderation:read` | D `shoutout` (the act only; config M) | M | ? |
| automod (own config and queue) | `get/save_automod_config`, `list_auto_mod_queue`, `resolve_auto_mod_queue_item` (4) | M | M | ? |
| Twitch AutoMod settings | `get/update_twitch_auto_mod_settings` (2) | M | M | ? |
| blocked terms | `add/remove_blocked_term`, `..._everywhere` (2), `get_blocked_terms` (5) | M | M | ? |
| rules (filters) | `create/list/update/delete_rule` (4) | M | M | ? |
| escalation policy | `get/upsert_escalation_policy`, `reset_escalation` (3) | M | M | ? |
| history, notes, user context | `get_history`, `get_history_for_user`, `add_history_note`, `add/update/delete/list_user_note`, `get_user_context` (8) | M | M | ? |
| standing and suspicious status | `set/clear_suspicious_status`, `set/clear_moderation_standing` (4, key `suspicioususer:write`) | M | M | ? |
| reports and unban requests | `file_report`, `list_reports`, `resolve_report`, `get_unban_requests`, `resolve_unban_request` (5) | M | M | ? |
| moderators | `add/remove_moderator`, `get_moderators` (3) | M | M | ? |
| shared bans and network block | `get/save_shared_ban_settings`, 2 trusted-channel routes, `get/set_network_block_opt_in` (6) | M | M | ? |
| stats, mod log, protection status, banned users, own-name spam | `get_stats`, `get_mod_log`, `get_protection_status`, `get_banned_users`, `get/set_own_name_spam_removal`, `list_actions` (7) | M | M | ? |

## Findings
1. **4 of about 80 routes have a pipeline action** (5%). A pipeline can ban, time out, delete a message and shout out. It cannot unban, warn, clear chat, turn on shield mode, nuke, add a blocked term, or add a note. High: moderation is where "react to an event" matters most (for example, "on raid, turn on shield mode").
2. **Script has 0 direct members, but reaches `ban`, `timeout`, `delete_message` and `shoutout` through `actions.invoke:<type>`** (`R9-slice-list.md` D10). The other 76 routes have no action, so no script path. High. Note the permission mismatch there: the invoke checks the owner's `pipelines:write`, not `moderation:ban`.
3. **Permission vocabulary is the richest in the system**: about 35 distinct `moderation:*` keys (ban, unban, warn, nuke, shoutout, automod:read, automod:twitch:manage, blocklist:write, filter:*, escalation:*, history:*, note:write, queue:*, report:*, sharedban:*, shieldmode:*, suspicioususer:write, unbanrequest:*, usercontext:read, ...). The R6 join must carry each. `moderation:ban` also guards read-only own-name-spam routes (`get_own_name_spam_removal`): key too strong for the verb. Low.
4. **Duplicates by scope:** `unban_user` and `unban_user_scoped`; `add_blocked_term` and `add_blocked_term_everywhere`; `perform_action` against `ban_user`. Is `perform_action` a generic form of ban, timeout and unban? Not read: `?`. R7 decides one id each with a scope argument.
5. **Mass ban, nuke and network block are dangerous caps.** Memory rules apply: mass ban is opt-in only and bans happen live only. Any non-REST surface must keep the opt-in and the dangerous-cap-per-user rule. Proposal: ban-class capabilities on script and pipeline keep IAM keys, no special gate (2026-10-13 rule), but mass ban and nuke need the R6 safety review first. W until then.
6. **`clear_chat` is under key `moderation:delete_message`**, a weaker key than its blast radius suggests. R6 item.
7. **Twitch AutoMod settings vs own automod config**: two config surfaces for one idea. Not read: `?`.

## Not read
Owner services (`IModerationService` and siblings), what `perform_action` accepts, option sources (reason lists, duration presets, blocked-term lists), events (ban, timeout, unban, automod hold, shield mode toggled) and their delivery, chat built-ins (`BanSongBuiltin`, others), and automation reach.
