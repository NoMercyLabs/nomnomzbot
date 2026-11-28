# R3b: YouTube Live Streaming API, per-method diff

Checked 2026-11-28. Vendor: https://developers.google.com/youtube/v3/live/docs (fetched this turn, 21 methods across 6 resources). Code: Grep `Task<|liveChat/|liveBroadcasts|HttpMethod` over `Chat/YouTube/YouTubeLiveChatClient.cs` and `Platform/ChannelOps/YouTubePlatformApi.cs` (read as hits with line numbers). Owner: `YouTubeLiveChatClient`.

| vendor method | in code | where |
|---|---|---|
| liveBroadcasts.list | yes | `GetActiveLiveChatsAsync` (line 56), also the title lookup (line 311) |
| liveBroadcasts.update | yes | `UpdateActiveBroadcastTitleAsync` (PUT, line 338): title only |
| liveBroadcasts.insert | **gap** | |
| liveBroadcasts.delete | **gap** | |
| liveBroadcasts.bind | **gap** | |
| liveBroadcasts.transition | **gap** | go live, end stream |
| liveBroadcasts.cuepoint | **gap** | ad break |
| liveChatMessages.list | yes | `ListMessagesAsync` (line 95), polling |
| liveChatMessages.insert | yes | `SendMessageAsync` (line 172) |
| liveChatMessages.delete | yes | `DeleteMessageAsync` (line 277) |
| liveChatMessages.streamList | **gap** | server-streaming read; the code polls `list` instead |
| liveChatBans.insert | yes | `BanUserAsync` (line 207) |
| liveChatBans.delete | yes | `UnbanUserAsync` (line 264) |
| liveChatModerators.list | **gap** | |
| liveChatModerators.insert | **gap** | |
| liveChatModerators.delete | **gap** | |
| liveStreams.list | **gap** | |
| liveStreams.insert | **gap** | |
| liveStreams.update | **gap** | |
| liveStreams.delete | **gap** | |
| superChatEvents.list | **gap** | super chat history |

Result: 7 of 21 methods exist, 14 are gaps (matches the earlier "6 resources" count, now per method). The code also uses `channels` (own channel, line 142), `videos` (clip upload) and `search` (music), which are Data API and outside this list.

Notes:
1. `liveBroadcasts.update` is title only. The vendor method also sets description, scheduled times and privacy. Partial: counts as a gap in arguments (R3 rule: every argument).
2. `liveChatMessages.streamList` is an alternative transport for a method already implemented. Per the project rule it is still added (graceful use: the poll stays as fallback).
3. Which of the 14 exist in the pipeline or REST layer: none by the R2 ledger (no YouTube-specific routes were found for these). Each needs a capability id under a `youtube.*` domain or the shared `stream.*` ids with a platform argument (R7 question: one id per capability across platforms, with `platform` as a field).
4. Quota cost per method is on the vendor page; not recorded here. R6 rate limits need it.

## Not done
Data API resources (channels, videos, playlists, subscriptions, search, comments). Argument-level diff of the 7 implemented methods beyond note 1.
