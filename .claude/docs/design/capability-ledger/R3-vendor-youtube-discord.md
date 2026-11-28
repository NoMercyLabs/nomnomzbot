# R3 first pass: YouTube, Discord, Kick livestreams

Fetched 2026-11-28. Candidates only. R1 reflection and a per-method read must confirm each.

## Kick livestreams (addition to R3-vendor-kick.md)
Source: https://docs.kick.com/apis/livestreams.md
`GET /public/v2/livestreams`, `GET /public/v1/livestreams` (deprecated), `GET /public/v1/users/livestreams`, `GET /public/v1/livestreams/stats`.
Code: no livestream route string in `server/src`. Positive control from the Kick file: `moderation/bans` is found. Candidate gap: 4 endpoints.

## YouTube Live Streaming API
Source: https://developers.google.com/youtube/v3/live/docs. Base `https://www.googleapis.com/youtube/v3`.
Vendor: liveBroadcasts (bind, delete, insert, list, transition, update, cuepoint), liveChatBans (delete, insert),
liveChatMessages (delete, insert, list, streamList), liveChatModerators (delete, insert, list), liveStreams (delete, insert, list, update), superChatEvents (list).
That is 6 resources and 22 methods.
Code route strings found: `liveBroadcasts` (3 files), `liveChat/messages` (3), `liveChat/bans` (3), `/transition` (1).
Candidate gaps (0 hits): `liveStreams`, `liveChat/moderators`, `superChatEvents`, `cuepoint`, `/bind`, `streamList`.
Not covered by this list: the core Data API resources a channel dashboard may need (channels, videos, playlists, subscriptions). Add them in R3b from the Data API reference.

## Discord
Source: https://docs.discord.com/developers/resources/channel (26 channel endpoints read). Index for the full list: https://docs.discord.com/llms.txt (not yet read).
Code: no Discord client library in the csproj files (grep `Discord.Net`, `NetCord`, `DSharpPlus`: 0 hits), so calls are hand-written REST.
Channel endpoints with no route string in `server/src` (candidate gaps): `/voice-status`, `/threads` (all thread methods), `thread-members`, `/typing`.
Found: `/invites` (7 files), `/permissions/` (1 file).
The other resource pages (guild, user, message, interaction, scheduled events, webhooks, voice, Gateway events) are not yet listed. R3b reads the index and every page.
Graceful degradation applies. A bot cannot do some user-only actions: mark those `not possible` with a vendor-page reason.
