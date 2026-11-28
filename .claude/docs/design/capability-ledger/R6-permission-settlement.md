# R6: permission settlement (DRAFT, follows the owner's 2026-10-13 rule)

Written 2026-11-28 from `R6-permission-first-cut.md` and a fresh count over the R1 dump (`rest.json`, `script-grants.json`, `actions.json`).

## Counts (script run this session)
- Distinct REST permission keys (policies plus action keys): 513.
- Script grants: 153. Of them 27 are fixed keys (`vars.read`, `chat.send`, `music.nowPlaying`, `economy.read`, `http.fetch`, ...) and 126 are `actions.invoke:<type>`, one for each of the 126 pipeline actions (0 actions without an invoke grant).
- Fixed grants whose key equals a REST key after normalizing `:` and `.`: 1 of 27. The two vocabularies are separate: REST uses `domain:verb` (`reward:manage`), scripts use `noun.verb` (`user.get`) and `actions.invoke:<type>`.
- Grant floor tiers: `low` 22, `tos` 131 (the `floorTier` field, values as extracted).
- Role gates on REST routes: the `roles` field is empty on every route, so role checks are done through policies, not a role list.

## Settlement of the open conflict
The first cut left one conflict: should a "critical" capability need an extra approval step beyond its permission key? The owner decided on 2026-10-13: "why are we asking? this is just a normal IAM permission or user role". So:
1. A capability has exactly one permission key. No separate approval flow. Danger shows as a tier on the key (used for the dashboard's role editor), not as an extra gate.
2. REST, script, pipeline, Automation API and Stream Deck all check that same key for the same capability. A script grant becomes the capability key, not a second vocabulary.
3. `actions.invoke:<type>` stays as a coarse switch only while an action has no capability id. When a capability exists, the grant is its key.

## Work this creates (R9 slices, not done)
- Join table `capability id -> REST key -> grant`, generated, with a failing check when one capability has two different keys.
- Rename plan for the 27 fixed grants onto the capability keys (part of the name migration, no aliases).
- A reason or a key for each of the 66 REST routes with no key and not anonymous (`R2-rest-ledger.md`, "no IAM key"). Candidates are authorize-only routes: each needs one of: add a key, or "any signed-in user" written as the reason.
- Privacy flag on secret-returning capabilities (for example `giveaway.winner.reveal_code`): the strictest key, never delivered to overlay or broadcast events.

## Not decided here
Whether the 22 `low` and 131 `tos` floors stay as extracted or fold into the key tiers. Needs the owner (it changes who may run scripts that call an action).
