# Domains: automation_data, automation_pairing, automation_tokens, webhooks, inbound_webhook, integrations, integration_oauth (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (`automation_data` 19 routes, `automation_pairing` 3, `automation_tokens` 5, `webhooks` 19, `inbound_webhook` 1, `integrations` 6, `integration_oauth` 4 = 57 routes) and one Grep this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline: Grep of `ActionType =>` for `webhook|http|api|integration|automation|spotify|youtube` found 1 action, `send_webhook` (`Webhooks/PipelineActions/SendWebhookAction.cs:35`). Script: no direct member; `send_webhook` is reachable through `actions.invoke:send_webhook` (`R6-script-reach-correction.md`, read 2026-11-28). It sends to a configured endpoint, so a script holding that grant can trigger any of the channel's outbound endpoints.

## Rule check (plan lines 196-203)
`withheld` is not allowed on a user surface. Below, token create and rotate, webhook secret rotation and the Spotify credential routes are credentials: they become `not possible`, reason 3 (would send a secret to untrusted code), for script and pipeline only. Every other "withheld" in this file is expose under the IAM key.

## automation_data (19 routes): the token API, a second front door
Routes with IAM `(none)` because they use an automation token scope (see `R6-permission-settlement.md`, not re-read): send chat, list commands, event history, info, `invoke`, 3 music reads (devices, now playing, playlists), 6 OBS reads, list pipelines, refresh, plus 3 anonymous pairing routes (`redeem_pairing`, `init_device_pairing`, `poll_device_pairing`).
Findings:
1. **It is a hand-picked subset of the full API**: 1 chat write, 1 generic `invoke`, 9 reads, 2 list routes. The plan wants the full API reachable by tokens. Everything else (about 940 of 996 routes) is M here. The reach comes only through `invoke` (action keys on the Stream Deck allowlist `music_`, `obs_`), so a token cannot call `song_skip` or any non-allowlisted action. High.
2. **The OBS and music reads exist here and as REST**, so the same getter has two routes and two result shapes (not compared: `?`). Medium: one owner method, two adapters. Matches R5 `chat.send`.
3. **Permission model differs on purpose**: token scope, not IAM key. R6 join table must map each scope to the REST key (join table not yet built).

## automation_pairing and automation_tokens (8 routes)
Pairing: mint code, approve device, approve page (anonymous). Tokens: create, list, revoke, rotate, event catalog (`automation:tokens:read|write`). Findings:
1. Token management is REST only; a pipeline or script minting tokens is a secret and privilege path. Proposed `withheld`, reason "creates a credential". Needs R6 sign-off.
2. `get_event_catalog` lists the events a token may subscribe to: a read that a pipeline or script editor could use for dropdowns. Autocomplete source. Not read.

## webhooks (19 routes) and inbound_webhook (1)
Inbound (7 routes, `webhooks:inbound:*`): create, list, get, update, delete, rotate token, delete blast radius. `inbound_webhook.receive` is anonymous plumbing (a vendor or user posts a payload).
Outbound (12 routes, `webhooks:outbound:*`): create, list, get, update, delete, event catalogue, blast radius, delivery list, retry delivery, re-enable, rotate secret, test.
Findings:
1. **Pipeline has one outbound action, `send_webhook`. Read 2026-11-28 (`Infrastructure/Webhooks/PipelineActions/SendWebhookAction.cs:29-95`): it does not take a URL.** It takes an `endpoint` id of a configured outbound endpoint and calls `IOutboundWebhookDispatcher.EnqueueForEndpointAsync`. The endpoint renders its own body, signs it (Standard Webhooks) and uses the SSRF-hardened egress client (class comment, lines 22-27). So the earlier worry (raw URL bypasses log and allowlist) is closed: no bypass. It sends `ctx.Variables` and an `event_type` (default `pipeline.send_webhook`). Gap that remains: it can only send, never create or edit the endpoint (19 routes, 0 actions). R5 open point closed.
   Useful for the arguments goal: the action declares typed fields, `PipelineActionFieldKind.WebhookEndpoint` and `WebhookEventType` (lines 42-57). A field kind that the editor can turn into a dropdown already exists for this action. The extractor read attributes only, so the count of actions that use such field kinds is not known (`?`); it is the next R1b check.
2. **Webhook management has no pipeline or script path** (19 routes, 0 actions). Setup is a human task; proposed class "setup", reads open, writes under IAM key. Secret rotate routes: `withheld` (a secret). Needs R6.
3. **Events:** outbound webhooks are one delivery surface for events. How many of the 257 events reach outbound webhooks: `get_outbound_event_catalogue` knows; not read here. Central to the plan's event ledger (R4 events side).

## integrations (6 routes) and integration_oauth (4)
List, disconnect, blast radius, Spotify credentials get, set, clear; OAuth status, connect, disconnect, callback (anonymous). Keys `integration:read|write`.
Findings:
1. **Only Spotify credentials have named routes.** Whether YouTube, Discord and others use `integration_oauth.connect` with a provider argument: `?`. Gap if Spotify is special-cased.
2. **BYOK-like credential routes** (`set_spotify_credentials`): secret handling. Proposed `withheld` for script and pipeline.
3. **Reads worth exposing**: `integrations.list` and `integration_oauth.get_status` (is Spotify connected). A pipeline condition "if music is connected" needs it. Medium.

## Not read
Owner services, `invoke` internals and which actions it accepts, DTO shapes, `send_webhook` arguments, events for token created, webhook failed, integration disconnected, chat built-ins, option sources.
