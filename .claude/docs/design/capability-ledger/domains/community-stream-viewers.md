# Domains: community, stream, live_ops, guest_star, game_sessions, viewer_*, supporters, clips, engagement, pronouns and 4 small ones (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` and Grep reads this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (ledger headings): `community` 14, `stream` 8, `stream_playlist` 1, `supporters` 4, `clips` 2, `engagement` 3, `guest_star` 12, `live_ops` 22, `game_sessions` 5, `viewer_data` 3, `viewer_profile` 1, `viewer_self` 5, `raid_assessments` 1, `poll_prediction_history` 1, `pronouns` 3 = 85 routes in 15 domains (sum checked: 14+8+1+4+2+3+12+22+5+3+1+5+1+1+3 = 85).

Pipeline actions found (Grep of `ActionType =>` in `Stream/` plus a name-pattern Grep over `src`): `set_stream_info`, `shoutout`, `start_raid`, `wait_until_raid_fires` (stream); `start_live_game`, `cancel_live_game` (games); `play_game` (economy); `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data` (viewer data). 10 actions. Script grants for these domains: none known (`?`).

## Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| stream info, title, game, tags: update | `update_stream_info`, `update_title`, `update_game`, `update_tags` (channel:title:write, game:write, tags:write) | D `set_stream_info` (one action for 4 routes; field coverage not read) | M |
| stream reads: info, status, search categories, search channels | 4 (stream:read) | M | M |
| raids: start, cancel, scoring rules get and update; raid assessments | `start_raid`, `cancel_raid`, 2 rules, `list_assessments` (live-ops:raids:*, moderation:queue:read) | D `start_raid`, `wait_until_raid_fires`; cancel M | M |
| polls and predictions: create, end, list, history | 7 (live-ops:polls:*, predictions:*) | M | M |
| ads: start commercial, schedule get, snooze | 3 (live-ops:ads:*) | M | M |
| clips and markers: create clip, create marker, get clips, upload to YouTube | 4 (live-ops:clips:write, marker:create) | M | M |
| schedule: get, iCalendar, subscribe, segment create, update, delete, settings | 7 (live-ops:schedule:*, one anonymous) | M | M |
| community: members, bans, search, stats, profile, detail, person emotes, platform lookup | 9 reads (community:read) | M | M |
| community acts: ban, unban, trust level, add VIP, remove VIP | 5 (moderation:ban, unban, vip; community:trust:write) | M (ban is in `moderation`: `ban` action) | M |
| my standing, pronouns me, viewer self (5) | 7 routes, key (none) | M | M |
| pronouns catalog get, put me | 2 | M | M |
| viewer data (per-viewer key and value): list, set, delete | 3 (viewerdata:read, write) | S `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data`; list M | M |
| viewer profile | 1 (chat:viewer:read) | M | M |
| guest star: session, invites, slots, settings | 12 (guest-star:*) | M | M |
| game sessions (live games): list, start, active, catalog, cancel | 5 (games:session:*) | S `start_live_game`, `cancel_live_game`; list, active, catalog M | M |
| supporters: connections, events | 4 (supporters:*) | M | M |
| engagement config | 3 (engagement:read, write) | M | M |
| stream playlist | 1, anonymous plumbing | n/a | n/a |

## Findings
1. **Polls, predictions, ads, clips, markers and schedule: 21 `live_ops` routes with no pipeline action and no script grant.** These are the most natural "react to an event" actions on a stream ("on a raid, create a clip and a marker"; "every hour, start a poll"). High. The vendor (Twitch) methods exist, so per the project rule they must be exposed everywhere, not removed.
2. **`start_raid` exists but `cancel_raid` does not**, and `wait_until_raid_fires` has no REST counterpart (a pipeline-only helper). Medium.
3. **`set_stream_info` is one action for four routes** (title, game, tags, info). Same capability family, differing grain: REST has four, pipeline one. R7 decides one id per field or one with optional fields. The REST keys are separate (`channel:title:write`, `game:write`, `tags:write`) while the action's permission check was not read (`?`).
4. **Viewer data is the best-covered area**: 3 of 3 writes have pipeline actions, but the list read has none. A pipeline can set and adjust a per-viewer value but cannot read it back except through template variables (not read: `?`). Medium.
5. **Community acts duplicate moderation**: `community.ban_user`, `unban_user`, `add_vip`, `remove_vip` use `moderation:*` keys and look like second routes to the moderation owner. `moderation.ban_user` and `community.ban_user` for one capability: R2 reverse walk to confirm one owner method. High for the "one id" rule.
6. **VIP add and remove: only REST.** No pipeline action found by name (the pattern included `vip`). Twitch Helix has the methods. Gap to add.
7. **`live_ops.subscribe_schedule_icalendar` is anonymous** by design (calendar feed). Plumbing. The `get_schedule_icalendar` read is keyed.
8. **`clips.get_clips` and `clips.upload_to_you_tube` share the write key `live-ops:clips:write`**: a read under a write key. Low.
9. **Key families:** `live-ops:*` (about 14 keys), `guest-star:*`, `games:session:*`, `community:*`, `viewerdata:*`, `supporters:*`, `engagement:*`. Clear per area; the join to script grants and automation scopes is the R6 table (not built).
10. **Self routes** (`viewer_self` 5, `community.get_my_standing`, `pronouns.get_me`) have no key: viewer's own data. Need written reasons as a class "own data".

## Script column rule (applied 2026-11-28)
The 10 actions in this group are reachable from a script through `actions.invoke:<type>` (`R6-script-reach-correction.md`). Read every `S` or `D` in the Pipe column as `S via actions.invoke` in the Script column. The "no script grant" in finding 1 is true as written: those 21 routes have no action, so no script path.

## Not read
Owner services, `set_stream_info` arguments, `start_raid` arguments, events (raid, poll ended, prediction resolved, clip created, ad started, guest joined; many are Twitch EventSub and belong to the event ledger), chat built-ins (`!title`, `!game`, `!so`), `supporters` vendor (which service), YouTube clip upload through script, option sources (category search could feed a game dropdown through `stream.search_categories`: autocomplete gap `?`).
