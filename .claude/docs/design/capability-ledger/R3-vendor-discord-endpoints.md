# R3b: Discord REST, per-endpoint diff

Checked 2026-11-28. Vendor: the official OpenAPI spec `discord/discord-api-spec` `specs/openapi.json` (v10, fetched by `scratch-r0/discord-ops.mjs`): 157 paths, 250 operations. Code: Grep `DiscordApiBase|discord.com/api|HttpMethod.(Put|Delete|Patch)` over `server/src`, plus the call-site Greps of `DiscordRestBotGateway.cs` and `DiscordOAuthController.cs`.

## Method note (a probe I rejected)
My first script guessed "used" from the last path segment. It said 80 of 250. That is too loose (a word like `commands` or `members` matches unrelated code). I did not use that number. The count below comes from reading each call site.

## Operations the code calls (13 of 250)
Gateway `DiscordRestBotGateway` (owner interface `IDiscordBotGateway`):
1. POST `/channels/{id}/messages` (line 977)
2. POST `/users/@me/channels` (open DM, line 269)
3. PUT `/channels/{id}/permissions/{overwrite}` (line 215)
4. PUT `/guilds/{g}/members/{u}/roles/{r}` (line 360)
5. DELETE `/guilds/{g}/members/{u}/roles/{r}` (line 376)
6. GET `/guilds/{g}` (line 391)
7. GET `/guilds/{g}/roles` (line 418)
8. GET `/guilds/{g}/members/search` (line 451)
9. GET `/guilds/{g}/members/{u}` (line 482, also line 762 for the bot)
10. GET `/guilds/{g}/channels` (lines 173, 519, 700)
11. POST `/channels/{id}/invites` (line 551)
12. GET `/users/@me` (line 750)
OAuth `DiscordOAuthController`:
13. GET `/users/@me/connections` (line 332). The OAuth authorize and token calls are not REST resources.

Result: 13 of 250 operations are implemented, 237 are not. That is about 5%.

## Not in code, by vendor area (path prefix, from the spec)
Counted from the spec paths; each area is a gap to ADD unless a fixed reason applies.
- Application commands (global and guild, with permissions): 14 operations. The code has no slash-command registration at all.
- Application emojis, entitlements, SKUs, subscriptions, role-connection metadata, activity instances, attachment: all absent.
- Channels beyond send: edit, delete, pins, bulk delete, crosspost, reactions (6 forms), threads, typing, followers, permissions delete: absent.
- Messages: get, edit, delete, list: absent (only send).
- Guild: ban and unban, kick, member edit, role create/edit/delete, scheduled events, auto moderation, stickers, emojis, templates, audit logs, welcome screen, onboarding, prune, vanity url, widget: absent.
- Webhooks (create, execute, edit, delete), polls, stage instances, soundboard, lobbies, voice state: absent.
- Invite get and delete: absent (create exists).
Exact per-operation list: rerun `scratch-r0/discord-ops.mjs`. It prints method, path and tag for all 250. I did not commit the 250-row table because my usage column was wrong; the next step is to commit a table with an exact column.

## Which gaps are possible for a bot
A bot token can call most of the above. User-only exceptions exist (for example some DM and relationship routes). Each reason `not possible: vendor does not offer it` must be set from the vendor page, not guessed. Status: `?` for every gap until read.

## Gateway events
Discord's push events (Gateway Events page) versus our 4 Discord domain events (R1): still not diffed. `?`.

## Not done
Exact 250-row table with a verified used column. Per-operation permission mapping (bot needs the Discord permission bit, so R6 needs the bit per operation). Gateway events diff.
