# R3 first pass: VTube Studio and X

Fetched 2026-11-28. Candidates only.

## VTube Studio
Source: https://raw.githubusercontent.com/DenchiSoft/VTubeStudio/master/README.md (text cut at 100000 of 133949 characters; the Event API is on a separate page, not yet read).
Vendor request types read: 32 (state, auth, statistics, folders, models, hotkeys, expressions, ArtMeshes, tint, overlay, face, parameters, physics, NDI, items).
Probed 13 names in `server/src`: all 13 found (1 to 4 files each), including `HotkeyTriggerRequest`, `ColorTintRequest`, `ItemLoadRequest`, `InjectParameterDataRequest`, `NDIConfigRequest`, `ModelClickedEvent`.
Result: no gap among the probed names. The other 19 request types, the item sorting, ArtMesh selection, pinning and post-processing requests (table of contents only), and the Event API list are not yet checked.

## X
Source: https://docs.x.com/x-api/introduction (index: https://docs.x.com/llms.txt, not yet read).
The intro page documents no live-video broadcast or broadcast chat endpoint, and no Account Activity webhook.
Related surfaces: Spaces lookup, filtered stream (`POST /2/tweets/search/stream/rules`, `GET /2/tweets/search/stream`), direct messages.
Code: `api.x.com` appears in 1 file, `x.com/2` in 1 file.
Plan row "X Live": mark `not possible` only after the llms.txt index shows no broadcast API. Until then it is unconfirmed.

## R3 status
First pass done for Twitch (Helix, EventSub), Kick, YouTube, X, Spotify, Discord, OBS and VTube Studio.
R3b still to do: read the remaining vendor pages (Discord index, Kick users, categories, chat, ads, KICKs, drops, organizations, X llms.txt, VTS Event API and the cut tail), and replace each "candidate" with confirmed using the R1 reflection lists.
