# R7 to R9: proposal for Stoney (DRAFT, needs his decisions)

Written 2026-11-28 from the R1 to R6 files. Nothing here is built. Each part ends with the decision that only Stoney can make.

## R7: names and tree

Rule proposed: one id per capability, `domain.noun.verb`, snake_case, lower case. The domain is the product area a streamer sees, not the controller or the namespace.

Evidence that names diverge today (R2 reverse map, `R2-reverse-map.md`):
- 28 of 126 actions sit in a namespace with no REST domain of the same name: Economy (5 actions), Identity (5), Platform (8, the flow-control steps), Tts (6), Sound (2), Stage (1), CustomCode (1).
- 74 of 257 events have a prefix with no REST domain of that name (`economy.*`, `identity.*`, `customcode.*`, `automation.*`, `customevents.*`).
- 8 of 42 built-in commands: `!permit`, `!unpermit`, `!whitelist`, `!unwhitelist`, `!gdpr`, `!mydata`, `!forgetme`, `!voice`.
- REST ids come from controller names (`R2-rest-ledger.md`: 137 controller domains for 996 routes). 137 is too many for a tree a streamer reads. Several controllers belong to one domain (for example `platform_default`, `action_defaults_admin`).

Proposed top-level tree (about 25 domains): chat, command, timer, reward, quote, picklist, giveaway, economy, music, obs, stream, tts, sound, widget, overlay, pipeline, script, webhook, discord, platform_connection, moderation, community, viewer, billing, admin. Flow-control steps (`wait`, `break`, `set_variable`, `run_pipeline`) stay pipeline-only with the reason "flow control, not a capability".

Decision for Stoney: approve the tree, or name the domains to merge or split. The old names then migrate (no legacy aliases, per his 2026-10-28 decision).

## R8: design

Recommendation stays option C: one capability catalogue. An action and an SDK member both come from it. A REST route is a binding of the same capability. Reasons from the research:
- Routes outnumber actions 10 to 1 in most domains (R4: 93 of 113 REST domains have no action).
- Script and overlay reach is limited to actions (R1 SDK).
- The editor offers choices only through generated typings (R1b), so the catalogue must carry typed literal unions for option lists.

Spike proposed (one domain, `timer`, chosen because it has 6 owner methods, 6 REST routes, 0 actions and 0 grants): declare the 6 capabilities once, generate the pipeline actions, the script members and the typings, and show the parity test pass. Stop after the spike and report.

Decision for Stoney: A, B or C. Whether a timer firing is an event.

## R9: parity test, migration, slices

Parity test (one script, runs in CI like the contract guards): for every capability in the catalogue, check the 8 surface cells are `same`, `not possible` with one of the 4 reasons, or `withheld` with a written reason. Fail on `missing` or `?`. Start in report mode (counts only), then switch to fail mode per domain as each domain finishes.

Migration: saved scripts and pipelines use old names. Because there are no legacy aliases, ship a one-time migration that rewrites saved scripts and pipeline steps by a name map generated from the catalogue, with a dry-run count (N of M rewritten) before the real run. Outside callers of old names (API tokens, webhooks, Stream Deck profiles, Automation API users) are the open risk: count them from the token and webhook tables first.

Proposed slices (each vertical, one commit train):
1. S-CAP-1 catalogue model plus the timer spike.
2. S-CAP-2 parity test in report mode.
3. S-CAP-3 generator for pipeline actions and script members from the catalogue.
4. S-CAP-4 typed option unions in the generated typings (fixes editor choices for the 6 provider-less field kinds).
5. S-CAP-5 to S-CAP-n one slice per domain, in the order of the R4 gap size (economy, obs, billing, music, discord, tts).
6. S-CAP-MIG name migration with dry run.
7. S-CAP-EV missing events (timer fired, quote edited and deleted, giveaway closed, and the 17 Helix and 5 EventSub gaps from R3).

Decision for Stoney: approve the slice order, and what to do about outside callers of old names.
