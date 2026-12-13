# R6: pipeline actions per area against the REST key family

Counted by `check-actions.mjs` from `ActionType => "..."` in `server/src/NomNomzBot.Infrastructure`; the script fails when this table drifts. Scripts, pipelines and overlays run as the streamer and check no per-action key (owner decision 2026-11-29, `R9-slice-list.md`). The key column is only the REST twin, used by the name migration. `?` means the key was not read.

<!-- areas:start -->
| area (folder) | actions | REST key family for the same capability |
|---|---|---|
| Billing | 1 | `billing:*` (tier gate; the action only reads a tier) |
| Chat | 5 | `chat:send`, `chat:announce`? |
| Commands | 3 | `commands:*`, `pipelines:write` (schedule) |
| CustomCode | 1 | `scripts:*`? |
| Discord | 2 | `discord:*` |
| Economy | 5 | `economy:account:adjust`, `economy:transfer:write`, `economy:account:read` |
| Games | 2 | `games:session:*` |
| Giveaways | 3 | `giveaway:*` |
| Identity | 5 | `permit`, `whitelist`, `pronoun` keys |
| MediaShare | 2 | `mediashare:*` |
| Moderation | 3 | `moderation:ban`, `moderation:timeout`, `moderation:delete` |
| Music | 38 | `music:*` (queue, request, control, playlists) |
| Obs | 21 | `obs:*` |
| PickLists | 1 | `picklist:*` |
| Platform (core flow) | 8 | none (flow control) |
| Quotes | 1 | `quote:*` |
| Rewards | 2 | `reward:manage` |
| Sound | 2 | `sounds:*` |
| Stage | 1 | `stage:*`? |
| Stream | 4 | `live-ops:*` (raid, shoutout, stream info) |
| Tts | 6 | `tts:*` |
| ViewerData | 3 | `viewerdata:*` |
| Vts | 6 | `vts:*`? |
| Webhooks | 1 | `webhooks:outbound:*` |
| Widgets | 1 | `widget:write` |
<!-- areas:end -->

Total: 127.
