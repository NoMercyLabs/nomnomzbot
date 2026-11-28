# R3b: Discord permission bit per operation, where the data lives

Checked 2026-11-28. Method: fetched the official OpenAPI document (`discord/discord-api-spec`, `specs/openapi.json`, 250 operations) and searched every operation's text for permission data.

## Finding
- The OpenAPI document carries no per-operation permission requirement. Each operation has only `operationId`, `responses` and `security`. Of 250 operations, 4 matched "permission", and all 4 are routes with "permissions" in the path (for example `GET /channels/{channel_id}/permissions/member/{user_id}`), not requirements.
- So the permission bit (for example `BAN_MEMBERS`, `MANAGE_CHANNELS`) cannot be generated from the spec. It is written in the prose of each endpoint page on docs.discord.com.
- Consequence for the plan: the permission column of the Discord rows is a per-operation read from the vendor page, done in the slice that adds the operation. It is not a bulk step now. Each such row must record the page URL it was read from.

## What the catalogue needs
Two different checks, kept apart in the capability row:
1. The NomNomzBot IAM key (who in the channel may fire it). This is our model (R6).
2. The Discord permission the bot itself needs in the guild (`BAN_MEMBERS` and so on). If the bot lacks it, the call fails upstream. The row needs a field `vendorPermission`, and the dashboard should show "the bot lacks X in this server" as an actionable error (project rule: errors surface globally).

## Not done
Reading the 13 implemented operations' pages for their bits (the smallest useful set). Do this with the first Discord slice.
