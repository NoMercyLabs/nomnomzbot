# R3 first pass: OBS WebSocket and Spotify

Fetched 2026-11-28. Master at 77c782a28. Candidates only: R1 reflection and a per-method read must confirm each.

## OBS WebSocket 5
Source: https://raw.githubusercontent.com/obsproject/obs-websocket/master/docs/generated/protocol.md
(the page text was cut at 100000 of 168057 characters; the tables of contents list all names).
- Vendor: 149 requests, 60 events.
- Code issues request names as plain strings (`ObsControlService.cs`, `ObsController.cs`), so a name grep is valid here. No OBS client library is used.
- Positive control: `GetVersion` (5 files), `GetStats` (7), `TriggerHotkeyByName` (1) are found.
- Requests with 0 hits in `server/src` (candidate gaps, 15 probed of 149):
  `BroadcastCustomEvent`, `GetPersistentData`, `SetPersistentData`, `SaveSourceScreenshot`, `GetCanvasList`,
  `SetSceneSceneTransitionOverride`, `GetInputPropertiesListPropertyItems`, `SetTBarPosition`, `SendStreamCaption`,
  `CreateRecordChapter`, `OpenVideoMixProjector`, `GetMonitorList`, `SetSceneItemBlendMode`, `GetOutputList`, `SetOutputSettings`.
- Events with 0 hits (candidate gaps, 9 probed of 60): `CustomEvent`, `CanvasCreated`, `ScreenshotSaved`, `MediaInputActionTriggered`, `SourceFilterListReindexed`.
- Not probed yet: the other 134 requests and 51 events. The full R1 reflection must list all of them.

## Spotify Web API
Source: https://developer.spotify.com/documentation/web-api/reference/get-current-users-profile (navigation).
- Vendor categories: Albums, Artists, Audiobooks, Categories, Chapters, Episodes, Genres, Library (new), Markets, Player, Playlists, Search, Shows, Tracks, Users.
- Probed path strings with 0 hits in `server/src`: `me/player/recently-played`, `recommendations`, `audio-features`, `audio-analysis`,
  `browse/categories`, `me/audiobooks`, `me/episodes`, `me/shows`, `me/albums`, `me/top`, `featured-playlists`, `related-artists`.
- Hits (positive controls): `me/player/queue`, `me/player/shuffle`, `me/player/repeat`, `me/player/seek`, `me/following`, `me/library`, `playlists`.
- Verify before any "skip" call: the vendor may have restricted or deprecated some of these for new apps (for example recommendations, audio features, related artists, featured playlists).
  Project rule: re-verify the live docs, then build with graceful degradation. Do not delete or skip.

## Still to fetch
Kick, YouTube, X Live, Discord, VTube Studio.
