# R6: join table, pipeline actions (`actions.invoke:<type>`) against REST keys, by area

Built 2026-11-28. Source: Grep `ActionType\s*=>\s*"..."` over `server/src` (125 real hits plus one false hit in `PipelineActionFieldDescriptor.cs:262`). The earlier "126" is not reproduced by this pattern: one action may be declared another way (not found, `?`). `check-actions.mjs` recounts per area and fails if this table is out of date.

Rule for every row: script and overlay run the action under `pipelines:write` only (`R6-script-reach-correction.md`). The "REST key" is what the same capability needs on REST. If they differ, a user without the REST key can still do it from a script.

<!-- areas:start -->
| area (folder) | actions | REST key family for the same capability | script/overlay check today | gap |
|---|---|---|---|---|
| Billing | 1 | `billing:*` (tier gate; the action only reads a tier) | `pipelines:write` | none (read-only gate) |
| Chat | 4 | `chat:send`, `chat:announce`? | `pipelines:write` | key bypass for send, announce, whisper |
| Commands | 3 | `commands:*`, `pipelines:write` (schedule) | `pipelines:write` | counters: REST key `commands:write`? not read |
| CustomCode | 1 | `scripts:*`? | `pipelines:write` | `run_code` nests a script: check not read |
| Discord | 1 | `discord:*` | `pipelines:write` | key bypass |
| Economy | 5 | `economy:account:adjust`, `economy:transfer:write`, `economy:account:read` | `pipelines:write` | money moves under a pipeline key, not the economy key |
| Games | 2 | `games:session:*` | `pipelines:write` | key bypass |
| Giveaways | 3 | `giveaway:*` | `pipelines:write` | key bypass |
| Identity | 5 | `permit`, `whitelist`, `pronoun` keys | `pipelines:write` | permit and whitelist are moderation grants: key bypass |
| MediaShare | 2 | `mediashare:*` | `pipelines:write` | key bypass |
| Moderation | 3 | `moderation:ban`, `moderation:timeout`, `moderation:delete` | `pipelines:write` | ban, timeout, delete run without the moderation key |
| Music | 38 | `music:*` (queue, request, control, playlists) | `pipelines:write` | key bypass; 37 in the music draft, recounted 38 here |
| Obs | 21 | `obs:*` | `pipelines:write` | key bypass |
| PickLists | 1 | `picklist:*` | `pipelines:write` | key bypass |
| Platform (core flow) | 8 | none (flow control) | `pipelines:write` | none |
| Quotes | 1 | `quote:*` | `pipelines:write` | key bypass |
| Rewards | 2 | `reward:manage` | `pipelines:write` | refund and fulfil under a weaker key |
| Sound | 2 | `sounds:*` | `pipelines:write` | key bypass |
| Stage | 1 | `stage:*`? | `pipelines:write` | not read |
| Stream | 4 | `live-ops:*` (raid, shoutout, stream info) | `pipelines:write` | raid and title change under a weaker key |
| Tts | 6 | `tts:*` | `pipelines:write` | key bypass |
| ViewerData | 3 | `viewerdata:*` | `pipelines:write` | key bypass |
| Vts | 6 | `vts:*`? | `pipelines:write` | not read |
| Webhooks | 1 | `webhooks:outbound:*` | `pipelines:write` | can trigger any endpoint |
| Widgets | 1 | `widget:write` | `pipelines:write` | key bypass |
<!-- areas:end -->

Total: 125.

## Result
- **Every area except flow control and the billing gate has a key bypass on script and overlay calls.** Fix in option C: the single catalogue check runs the capability's key for the caller, on every surface.
- **Highest risk, in order:** moderation (3), economy (5), identity permit and whitelist (5), stream raid and title (4), webhooks (1).
- Areas with `?` need the REST key read from the ledger by capability id (R7). This table is by area on purpose; the per-action join needs the R7 names.

## Not done
Per-action rows (125). Automation-scope column. The 126th action.
