# Domain: discord (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## discord` 31 routes, `discord_interactions` 1, `discord_oauth` 2), `R3-vendor-youtube-discord-confirm.md` and Grep reads this turn. Status: DRAFT, grouped rows. States: S same, D differs, M missing, ? not checked.

Owner: `IDiscordBotGateway` (`Application/Contracts/Discord/IDiscordBotGateway.cs`), 14 methods (Grep, lines 28-161): `PostMessageAsync`, `OpenDmChannelAsync`, `PostButtonMessageAsync`, `AddMemberRoleAsync`, `RemoveMemberRoleAsync`, `GetGuildAsync`, `GetGuildRolesAsync`, `SearchGuildMembersAsync`, `GetGuildMemberAsync`, `GetGuildChannelsAsync`, `ValidateRoleAssignableAsync`, `GetAssignableGuildRolesAsync`, `GetPostableGuildChannelsAsync`, `CreateChannelInviteAsync`. The config and connection routes use other services (not read).

Counts: REST 31 + 1 interactions callback (anonymous) + 2 OAuth routes (anonymous). Pipeline: 1 action, `send_discord_notification` (Grep of `ActionType =>` in `Infrastructure/Discord`, 1 hit). Script: 0 discord grants (not grepped by name in this turn: `?`, the earlier broker reads listed none). Automation, Deck: `?`/M by rule.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| post message / button message / DM | none as a REST route (gateway only) | D `send_discord_notification` (message only) | M |
| connection: list, get, disconnect, blast radius, guild, channels, postable channels | 7 routes (discord:connection:read, write) | M | M |
| consent and enable: approve / revoke server consent, set streamer enabled | 3 routes (discord:connection:write) | M | M |
| config (notification rules): create, update, delete, list, preview, triggers | 6 routes (discord:config:read, write) | M | M |
| live role: create, update, delete, get | 4 routes (discord:config:write, read) | M | M |
| roles: list, assignable list, create, update, delete | 5 routes (discord:role:read, write) | M | M |
| member role add / remove | gateway only; REST via `opt_in`, `opt_out` (discord:optin:write) | M | M |
| opt-in button post | `post_opt_in_button` (discord:role:write) | M | M |
| dispatch log, refresh presence | `get_dispatch_log` (discord:dispatch:read), `refresh_presence` (key `discord:connection:read` on a write-like verb) | M | M |
| interactions callback, OAuth start and callback | anonymous plumbing | n/a | n/a |

## Findings
1. **The gateway has 14 methods and the pipeline uses at most 1** (`send_discord_notification`). Role add and remove, member search, channel invite, DM and button post are not actions. High for "react to a Twitch event by giving a Discord role".
2. **REST config and role routes are management of the integration, not Discord actions.** The two vocabularies are unlike: REST manages bot setup; the gateway does vendor calls. R7 needs `discord.*` for vendor calls and a separate `discord.setup.*`. Medium.
3. **Vendor gap (R3b):** 12 resource areas and 4 channel areas of the Discord API have 0 hits in code. Whether a bot can do each is `?`. Per project rule, each gets added or recorded with a reason.
4. **`refresh_presence` is a `do` under a read key**; `disconnect` and `approve_server_consent` are `connection:write`. Low.
5. **Two key families:** `discord:connection|config|role|dispatch|optin`. Clear and consistent inside the domain.
6. **Events:** not read (member joined, role changed, opt-in done). `?`.

## Script column rule (applied 2026-11-28)
`send_discord_notification` is reachable from a script through `actions.invoke:send_discord_notification` (`R6-script-reach-correction.md`). The other 30 routes have no action, so their script cell stays `M`. Question to settle in R6: does the action re-check the Discord key? Not read.

## Not read
Config, connection and role service method lists, event classes, what `send_discord_notification` takes (channel, embed, mention), option sources (guild, channel and role pickers could be dropdowns from the REST reads: the autocomplete gap, `?` per field), script grants for Discord, chat built-ins, the per-endpoint vendor diff.
