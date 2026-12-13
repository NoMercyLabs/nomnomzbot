# Domain: giveaway (R2, R4 draft)

Built 2026-11-28 from the R1 dump and the two owner interfaces. Status: DRAFT. `?` is never `same`.

Owners: `IGiveawayService` (13 methods) and `IGiveawayCodePoolService` (7 methods), both under `Application/Giveaways/Services/`. REST: 19 routes under `giveaways`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| giveaway.create | do | CreateAsync | giveaways:write | S `POST giveaways` | M | M | M | M | M | ? |
| giveaway.update | do | UpdateAsync | giveaways:write | S `PUT giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.delete | do | DeleteAsync | giveaways:write | S `DELETE giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.list | get | ListAsync | giveaways:read | S `GET giveaways` | M | M | M | M | M | ? |
| giveaway.get | get | GetAsync | giveaways:read | S `GET giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.open | do | OpenAsync | giveaways:write | S `POST giveaways/{id}/open` | M | S `open_giveaway` | S `actions.invoke:open_giveaway` | M | M | ? |
| giveaway.close | do | CloseAsync | giveaways:write | S `POST giveaways/{id}/close` | M | M | M | M | M | ? |
| giveaway.enter | do | EnterAsync | none on REST | M | M | S `enter_giveaway` | S `actions.invoke:enter_giveaway` | M | M | ? |
| giveaway.entries | get | GetEntriesAsync | giveaways:read | S `GET giveaways/{id}/entries` | M | M | M | M | M | ? |
| giveaway.draw | do | DrawAsync | giveaways:write | S `POST giveaways/{id}/draw` | M | S `draw_giveaway` | S `actions.invoke:draw_giveaway` | M | M | ? |
| giveaway.redraw | do | RedrawAsync | giveaways:write | S `POST giveaways/{id}/winners/{winnerId}/redraw` | M | M | M | M | M | ? |
| giveaway.winners | get | GetWinnersAsync | giveaways:read | S `GET giveaways/{id}/winners` | M | M | M | M | M | ? |
| giveaway.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:read | S `GET giveaways/{id}/blast-radius` | M | M | M | M | M | ? |
| giveaway.code_pool.create | do | CreatePoolAsync | giveaways:codes:write | S `POST giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.add_codes | do | AddCodesAsync | giveaways:codes:write | S `POST .../code-pools/{poolId}/codes` | M | M | M | M | M | ? |
| giveaway.code_pool.list | get | ListPoolsAsync | giveaways:codes:write | S `GET giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.get | get | GetPoolAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete | do | DeletePoolAsync | giveaways:codes:write | S `DELETE .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}/blast-radius` | M | M | M | M | M | ? |
| giveaway.winner.reveal_code | get | RevealAssignedCodeAsync | giveaways:codes:write | S `GET .../winners/{winnerId}/code` | M | M | M | M | M | ? |

Counts: 20 rows from 20 owner methods. REST routes: 19 listed in the R1 dump, all matched to a row; `giveaway.enter` has none. Pipe same: 3 of 20. Script same: 3 of 20.

Notes:
- Chat: 0 built-in commands matched `giveaway` in `builtin-commands.json`, so viewers cannot enter by a built-in command. They enter through the `enter_giveaway` action, which a user wires to a trigger. Control: the filter returned the 3 actions from `actions.json` in the same run.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/giveaways/`, route `dashboardGiveawaysRoute` (`router/dashboard.ts:56`).
- `giveaway.winner.reveal_code` returns a secret (a prize code). Data class: secret. R6 must give it the strictest key and the privacy flag; it must never reach an overlay or a broadcast event.

## Events
- Three domain events: `giveaways.giveaway.changed`, `.drawn`, `.opened`. Missing: `closed`, `entered`, `winner redrawn`, `code revealed`. `changed` may cover close: `?` (read the publisher). Delivery on webhook, hub, script, overlay: `?`.

## Differences (R5 first pass)
1. **Pipeline and script reach 3 of 20.** Missing for the user: close, redraw, create, list, entries, winners and every code pool row. Severity: high (a "close giveaway" step after a timer is the natural flow).
2. **Close has no action and no event of its own** unless `changed` carries it. Severity: high.
3. **Enter has no REST route,** by design (viewer action). It needs a reason code for REST: "viewer-only, not an owner API", or a row for an owner-entered entry. Decision needed.
4. **Code-pool routes use the key `giveaways:codes:write` for reads too** (list, get, blast radius). Reads need a read key or an explicit reason. Severity: medium (R6).
5. **Two owner interfaces in one domain.** One id prefix `giveaway.*` and `giveaway.code_pool.*` keeps them in one domain.

## Arguments
- All three actions take `giveaway_id` only. A giveaway picker provider exists: `?`. Draw count and winner rules are not action arguments: missing.
