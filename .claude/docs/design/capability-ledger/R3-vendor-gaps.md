# R3: vendor coverage, open gaps and decisions

Distilled 2026-12-13 from the 2026-11-28 vendor surveys. Rule for every row: implement, never remove; restricted or beta surfaces ship with graceful degradation. A "not possible" row needs a vendor-page reason. Re-run the probe (`git grep` of the name in `server/src`) at the start of each vendor slice, because the lists below are from 2026-11-28. One drift is known: `liveChat/moderators` and `membershipsLevels` now appear in `server/src` (YouTube moderator roster work), so those two YouTube rows are partly built.

## Twitch
- Helix: 217 `*Async` facade methods (`Application/Contracts/Twitch`). Route-string greps give false gaps because routes sit behind the facade.
- 17 endpoints have no facade method: Get Extension Analytics, Get Game Analytics, Get Extension Transactions, Get/Update Drops Entitlements, Get/Update Extension Bits Product(s), Send Extension Chat Message, Get/Set Extension Configuration Segment, Get/Create Extension Secret, Get Extension Live Channels, Send Extension PubSub Message, Get Released Extensions, Set Extension Required Configuration, Get Authorization By User. The extension-owner group needs an extension JWT or app token: build with graceful degradation.
- EventSub: 83 vendor entries, 75 subscribed. Not subscribed: `conduit.shard.disabled`, `drop.entitlement.grant`, `extension.bits_transaction.create`, `user.authorization.grant`, `user.authorization.revoke`. `channel.raid.outgoing` is ours, keep it.

## Kick
- All 10 webhook events are covered by name. `IKickApiClient` has 10 methods (chat, moderation, subscriptions, channel get and update).
- Gaps: 7 channel-reward endpoints (a Kick platform cell on the `reward.*` rows, not a second domain), users 2, categories 3 (v2), livestreams 4 (v2 and stats), KICKs leaderboard 1, ads 3, drops 2 (restricted access). Deprecated v1 endpoints and token introspect stay out unless v2 fails to replace them. Organizations offer no API (not possible). Kick scopes the user grants feed the capability `needs` field.

## YouTube
- Live Streaming API: 21 methods, 7 built (broadcasts list and title update, chat list, insert, delete, bans insert and delete). Gaps: `liveBroadcasts` insert, delete, bind, transition, cuepoint; `liveChatMessages.streamList` (poll stays as fallback); `liveChatModerators` list, insert, delete; `liveStreams` list, insert, update, delete; `superChatEvents.list`. `liveBroadcasts.update` sets title only; description, schedule and privacy are argument gaps.
- Data API v3: 47 methods, 16 built (playlists, playlistItems, subscriptions, videos list, rate, getRating, insert, channels.list, search.list). 31 gaps; highest value: `comments`, `commentThreads`, `members.list`, `membershipsLevels.list`, `videos.update`, `thumbnails.set`, `captions.*`. Playlist and subscription methods live in the music provider; the catalogue moves them to a platform owner.
- Quota (vendor page of 2026-11-12): 10,000 units a day per project, reset at midnight Pacific. Reads cost 1, `liveChatMessages.list` and `streamList` 5, chat writes 20, most other writes 50, ban and moderator insert or delete 200, `captions.insert` 400, `captions.update` 450. `search.list` and `videos.insert` are separate buckets of 100 calls a day. Quota is shared by every channel, so the catalogue needs a `quotaCost` field and a per-channel budget (`IYouTubeQuotaBudget` exists).

## Discord
- Hand-written REST, no client library. 13 of 250 OpenAPI operations are called (messages, DM open, channel permissions, member roles, guild, roles, member search, channels, invite create, `users/@me`, connections). 237 are gaps: application commands (14), emojis, entitlements, SKUs, subscriptions, channel edit and pins and threads and reactions and typing, message get, edit, delete, guild bans, kicks, member edit, role create, edit, delete, scheduled events, auto moderation, stickers, templates, audit logs, onboarding, webhooks, polls, stage instances, soundboard, lobbies, voice.
- No gateway connection: 0 of 76 vendor domain events reach the event system. Privileged intents (message content, members, presence) need Discord approval above 100 servers: graceful degradation. Decision D8 in `R9-slice-list.md`: separate hosted service in the same process first.
- The OpenAPI document has no permission bit per operation. The bit is read from each endpoint page in the slice that adds the operation and recorded in a `vendorPermission` field, so the dashboard can say "the bot lacks X in this server". Regenerate the operation list from `discord/discord-api-spec` `specs/openapi.json`.

## Spotify
- Restricted for new apps by the vendor (2024-11-27): related artists, recommendations, audio features, audio analysis, featured playlists, category playlists, 30-second previews, editorial playlists. They stay as rows, withheld with graceful degradation.
- Gaps to add: `me/player/recently-played`, `me/top`, `me/albums`, `me/shows`, `me/episodes`, `me/audiobooks`, and the categories list. The other reference areas were not probed one by one. Regenerate the operation list from the official Spotify OpenAPI document.

## OBS and VTube Studio
- OBS WebSocket 5 (149 requests, 60 events): 63 requests and 24 events have a literal name in source. The other 86 requests are reachable raw through `ObsRequest` and `obs_request` but have no typed wrapper, picker or action. All 60 events are delivered as pipeline trigger `obs.<EventType>` (`ObsEventTriggerSource.cs:55`); the gap is typed fields per event and the script, overlay and webhook cells.
- VTube Studio: every documented request is reachable (`VtsRequestTypeOptionProvider`, raw `vts_request`). Events: 11 of 16 subscribed (`DirectVtsTransport.cs` event bit mask). Gaps: `ExpressionToggledEvent`, `Live2DCubismEditorConnectedEvent`, `ArtMeshTrackingEvent`, `ArtMeshOutlineEvent`; `TestEvent` is vendor plumbing.

## X
- No live video broadcast, broadcast chat or Periscope API exists in the X API v2 index or the Enterprise index (checked 2026-11-28, page titles and URLs). Decision D5: the "X Live" platform row stays `not possible: vendor does not offer it`; reopen if X ships one.
- Spaces (7 read-only methods), filtered stream, posts, DMs are possible additions; the only X code is sign-in (`TwitterLoginProvider.cs`). Scopes, tiers and rate limits were not read.
