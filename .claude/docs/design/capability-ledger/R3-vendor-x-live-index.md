# R3b: X API index check for a live broadcast API

Checked 2026-11-28. Source: https://docs.x.com/llms.txt (top index) and https://docs.x.com/x-api/llms.txt (the full X API v2 page index, fetched this turn and searched for live, broadcast, periscope, spaces, stream, media).

## Finding
- No page documents creating, starting, ending or controlling a live VIDEO broadcast. No page path or title contains `live`, `broadcast` or `periscope`.
- Spaces (audio rooms): 7 read-only methods only (get by id, by ids, by creator ids, search, posts of a space, ticket buyers, plus intro pages). No create, start or end.
- Stream pages are data feeds (filtered stream, sampled stream, likes stream, compliance streams, stream rules, webhook stream links), not video.
- Media pages cover upload and metadata of files (images, video files, subtitles), not live ingest.
- Chat and direct-message media endpoints exist (upload, download).

## Rule check (plan lines 196-203)
The "X Live" platform row can be `not possible: vendor does not offer it` for broadcast control and for live chat. The evidence is the index above. Caveat: only the X API v2 index was searched; the Enterprise index (`/enterprise-api/llms.txt`) was not. Keep the row `?` for chat until that index is read and a chat read or write API is ruled out.

## What X does offer that maps to our capabilities (candidates, not diffed)
- Post create and delete, user lookup, follows, mutes, blocks, lists, bookmarks, likes, DMs, media upload, Spaces lookup, filtered stream, webhooks (X activity). The per-endpoint diff against our code is not done. First check whether our code has any X client at all: the earlier `R3-vendor-x-confirm.md` holds that answer.

## Not done
Enterprise index. Per-endpoint diff of the X API v2 pages. Whether the "X Live" platform in the product statement means chat (a Post stream) or video.
