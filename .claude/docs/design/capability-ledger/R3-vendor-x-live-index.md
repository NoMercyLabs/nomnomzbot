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

## Update: Enterprise index read (https://docs.x.com/enterprise-api/llms.txt, this turn)
- No `live`, `broadcast` or `periscope` page there either. Live video broadcast control: `not possible: vendor does not offer it`, now backed by both indexes.
- A Chat section exists (about 15 methods): send message, get conversations, create group, add members, keys, typing indicator, media upload and download. It is encrypted direct messaging, not an audience chat tied to a broadcast. So "X Live chat" has no vendor API; chat of that kind cannot be a live-stream chat surface. The X chat methods are still capabilities to add under messaging (project rule), separate from live chat.
- The "X Live" platform row is therefore `not possible` for broadcast and for live-stream chat. What remains is whether the product statement means that row at all: a decision for Stoney.

## Not done
(Enterprise index: done.) Per-endpoint diff of the X API v2 pages. Whether the "X Live" platform in the product statement means chat (a Post stream) or video.
