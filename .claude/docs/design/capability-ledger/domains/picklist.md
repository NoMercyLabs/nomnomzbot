# Domain: picklist (R2, R4 draft)

Built 2026-11-28 from the R1 dump (`rest.json`, `actions.json`, `events.json`, `script-grants.json`, `builtin-commands.json`) and `IPickListService` (`Application/PickLists/Services/IPickListService.cs`, 8 methods). Status: DRAFT. `?` is never `same`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| picklist.list | get | ListAsync | picklists:read | S `GET picklists` | M | M | M | M | M | ? |
| picklist.get | get | GetAsync | picklists:read | S `GET picklists/{id}` | M | M | M | M | M | ? |
| picklist.get_by_name | get | GetByNameAsync | none | M | M | M | M | M | M | ? |
| picklist.create | do | CreateAsync | picklists:write | S `POST picklists` | M | M | M | M | M | ? |
| picklist.update | do | UpdateAsync | picklists:write | S `PUT picklists/{id}` | M | M | M | M | M | ? |
| picklist.delete | do | DeleteAsync | picklists:delete | S `DELETE picklists/{id}` | M | M | M | M | M | ? |
| picklist.pick | do | PickRandomAsync | picklists:read | S `GET picklists/{id}/pick` | M | D `pick_from_list[list,variable]` | D `actions.invoke:pick_from_list` | M | M | ? |
| picklist.delete_blast_radius | get | GetDeleteBlastRadiusAsync | picklists:read | S `GET picklists/{id}/blast-radius` | M | M | M | M | M | ? |

Notes:
- `pick` through REST is a GET with a side effect (a pick may advance state). Check `PickRandomAsync` for state change: `?`. A GET that changes state breaks the kind rule; flag for R5.
- `get_by_name` has no REST route. The pipeline action takes a name in `list`, so the action uses it internally.
- Events: 0 events with `pick` in the name (R1 `events.json`). Built-in chat commands: 0 (`builtin-commands.json`). Control for both filters: the same script returned giveaway entries from the same files.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/picklists/` and route `dashboardPickListsRoute` (`router/dashboard.ts:57`), so UI is at least partly present.

## Differences (R5 first pass)
1. **Pipeline has 1 of 8 and it returns a value only into a variable.** No create, edit or delete. Severity: high.
2. **Script has the same single grant.** Severity: high.
3. **No event** for create, change, delete or pick. Severity: medium.
4. **`pick` is a GET with a possible side effect.** Severity: needs check.
5. **Two folder spellings in the tree** (`Picklists/` and `PickLists/`). `git ls-files` lists only `PickLists/`. The other is a leftover on the Windows disk. Housekeeping, not a capability gap.

## Arguments
- `pick_from_list.list`: a list picker (`PickList` kind provider: `?`). `variable`: free text.
