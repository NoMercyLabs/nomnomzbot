# R2 first cut: domains and where the entries sit

Made 2026-11-28 by script over the R1 dump (`R1-csharp-extract.md`). Grouping keys:
REST by the first IAM action-key prefix, else the endpoint name; events by `Domain/<Folder>/Events`; actions by `category`.
These are candidate domains for the R7 tree. Names are not final (R7 is a Stoney gate).

## Counts per domain (largest first; REST routes that carry an IAM prefix)

| Domain candidate | REST | Events | Pipeline actions | Reading |
|---|---|---|---|---|
| moderation | 96 | 32 | 3 | 93 routes have no action |
| economy | 48 | 17 | 5 | 43 routes have no action |
| obs | 44 | 7 | 21 | half covered |
| music | 33 | 13 | 38 | actions exceed routes (queue, devices, playback) |
| discord | 31 | 4 | 1 | |
| tts | 29 | 5 | 6 | |
| widget | 26 | 9 | 3 | |
| live-ops | 24 | (stream 18) | 4 (stream) | |
| reward | 20 | 17 | 2 | pilot: 2 of 19 owner methods have an action |
| webhooks | 19 | 5 | 1 | |
| commands | 19 | 4 | 0 (chat 4) | |
| giveaways | 19 | 3 | 3 | |
| pipelines | 15 | 0 | 0 (flow 9) | |
| billing | 14 | 9 | 1 | |
| code (scripts) | 14 | 2 | 1 | |
| chat | 14 | 16 | 4 | |
| dashboard | 14 | 0 | 0 | |
| community | 12 | 19 | 0 | |
| guest-star | 12 | (twitch) | 0 | |
| roles | 11 | (identity 32) | 0 (identity 5) | |
| integration | 11 | 6 | 0 | |
| setup, analytics, spam, customdata, media | 10 each | | | |
| timers | 8 | 0 | 0 | |
| eventresponses | 8 | 0 | 0 | |

Domains with events and no REST prefix of their own: Identity (32), Platform (6), Federation (6), Marketplace (1), Supporters (1, REST 4), Quotes (1, REST 6 and 1 action).
Pipeline action categories without a REST domain of the same name: counters (2), flow (9), pick_lists (1, REST `picklists` 7), sound (2, REST `sounds` 15), viewer_data (3, REST `viewerdata` 3).

## Headline for R4
- Routes outnumber actions in most domains by 10 to 1 or more. The two surfaces that reach the API through actions (script, overlay) therefore reach a small part of it.
  Total: 996 routes, 126 actions.
- Domains where REST has no action at all (0 actions): commands, pipelines, community, guest-star, roles, integration, timers, eventresponses, dashboard.
- 305 distinct REST groups appear by key or endpoint name. Many are one-route admin or auth endpoints. R7 folds them into the tree.

## Not done yet in R2 (the plan check: unmapped raw entries = 0)
- Mapping every one of the 996 + 75 + 257 + 126 + 93 + 912 + 42 + 153 + 175 entries to exactly one capability. Only the grouping above exists.
- The reverse walk (dashboard screens, chat commands, service interfaces).
- Duplicate and double-job records.
Run these domain by domain after the pilot rows are approved, using the `reward` row format.
