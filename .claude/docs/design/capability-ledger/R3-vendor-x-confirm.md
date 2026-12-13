# R3b: X (Twitter) confirmed

Checked 2026-11-28. Vendor indexes read this turn: https://docs.x.com/llms.txt, https://docs.x.com/x-api/llms.txt, https://docs.x.com/enterprise-api/llms.txt. Limit: the match is on page titles and URLs only. No page body was read.

## Plan row "X Live"
- Searched titles and URLs for live, broadcast, periscope, livestream, video: 0 matches in all three indexes.
- Closest surfaces: Spaces (live or scheduled audio rooms; 7 read-only endpoints: Get Space By Id, Get Spaces By Ids, Get Spaces By Creator Ids, Search Spaces, Get Space Posts, Get Space Ticket Buyers, plus the lookup and search guides), Stream (Posts and likes data feeds, filtered-stream rules), Chat (encrypted messaging: 15 endpoints, including send chat message and typing indicator, no live-broadcast link).
- Result: "X Live" as live video broadcast and live-stream chat is `not possible`, reason "vendor offers no such API" (on the evidence of the titles and URLs). Reopen if the X docs add a broadcast API.

## What X does offer that the code does not use
- Code state: the only X reference in `server/src` is `TwitterLoginProvider.cs` (sign-in, 2 hits). Control: the same Grep matched that file. There is no X API client.
- Candidates, all via the project rule "implement, never remove": Spaces lookup and search (7 endpoints, read-only), Filtered Stream (rules plus stream, for post events), Posts (create, read), Chat (15). Whether a streamer product needs each is a product decision for Stoney, not a vendor limit. Counts are of index entries, not read pages.

## Not done
No X endpoint page body read, so scopes, tiers and rate limits are `?`. Pricing tiers may restrict access: check before any row says "gap: add".
