# R3b: YouTube and Discord candidates, confirmed against code

Checked 2026-11-28. Method: Grep tool over `server/src/**/*.cs` (YouTube) and `NomNomzBot.Infrastructure/Discord*` (Discord resource probes), each with a positive control that hit. Vendor method lists come from `R3-vendor-youtube-discord.md` (read from the vendor pages that day). Discord resource index read this turn: https://docs.discord.com/llms.txt.

## YouTube Live Streaming API
- Control: `liveChat/messages|liveBroadcasts` hit 10 times in 4 files (`IYouTubeLiveChatClient.cs`, `YouTubeChatPlatform.cs`, `YouTubeLiveChatClient.cs`, `YouTubePlatformApi.cs`).
- Probe `liveStreams|liveChat/moderators|superChatEvents|cuepoint|liveBroadcasts/bind|streamList`: 0 hits.
- Confirmed gaps: 6 resources or methods of the vendor's 22 (liveStreams x4 methods, liveChatModerators x3, superChatEvents.list, cuepoint, bind, streamList). The counting of the exact method total (13 methods inside those names) is `?` until the per-method diff runs.
- Not covered by the vendor list: Data API resources (channels, videos, playlists, subscriptions). Still to add in a later pass.

## Discord
- No client library: hand-written REST (R3 first pass). Owner interface `IDiscordBotGateway` has 14 methods (`IDiscordBotGateway.cs`): post message, open DM, post button message, add and remove member role, get guild, guild roles, search members, get member, guild channels, validate role assignable, assignable roles, postable channels, create channel invite.
- Vendor resource pages (23, index read): Application Identity Profile, Application Role Connection Metadata, Application, Audit Logs, Auto Moderation, Channels, Emoji, Entitlement, Guild, Guild Scheduled Event, Guild Template, Invite, Lobby, Message, Poll, SKU, Soundboard, Stage Instance, Sticker, Subscription, User, Voice, Webhook. Plus interactions and gateway pages (Gateway, Gateway Events).
- Channel endpoint probes with 0 hits: `/voice-status`, `/threads`, `thread-members`, `/typing`. Control for this probe: `/invites` and `/permissions/` hit in 7 files across `server/src`.
- Resource-path probes inside `NomNomzBot.Infrastructure/Discord*`, 0 hits each: `scheduled-events`, `auto-moderation`, `/polls`, `stage-instances`, `soundboard`, `/webhooks`, `/emojis`, `audit-logs`, `/stickers`, `/bans`, `/reactions`, `/pins`. Controls in the same folders: `/members/` and `guilds/` hit once each.
- Result: candidate gaps in at least 12 vendor resource areas plus 4 channel areas. Which gaps are possible for a bot (some are user-only) is `?`: each needs a vendor-page read before the reason `not possible` is set.
- Gateway events (Discord's push events) versus our domain events (4 Discord events in R1): not diffed. `?`.

## Not done
X (Spaces and Streams pages not yet read). The per-method YouTube diff. The per-endpoint Discord diff (it needs 23 pages).
