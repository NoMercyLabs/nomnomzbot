# R3b: Spotify candidates confirmed against the vendor

Checked 2026-11-28. Vendor source read this turn: https://developer.spotify.com/blog/2024-11-27-changes-to-the-web-api ("Effective today", 2024-11-27). It restricts these for new apps and for apps in development mode without a pending extension; apps with existing extended access are unaffected.

Restricted by the vendor (8 items): Related Artists, Recommendations, Audio Features, Audio Analysis, Get Featured Playlists, Get Category's Playlists, 30-second preview URLs, algorithmic and Spotify-owned editorial playlists (no path given). The post lists no later change.

Zero-hit probes from `R3-vendor-obs-spotify.md` (12), sorted:

| Probe (0 hits in `server/src`) | Vendor status | Ledger reason |
|---|---|---|
| `related-artists` | restricted for new apps | withheld: vendor restricted, graceful degradation, keep the row |
| `recommendations` | restricted | same |
| `audio-features` | restricted | same |
| `audio-analysis` | restricted | same |
| `featured-playlists` | restricted | same |
| `browse/categories` (category playlists) | the playlists endpoint is restricted; the categories list itself is not named | partial: categories list is a gap, category playlists withheld |
| `me/player/recently-played` | not restricted | gap: add |
| `me/top` | not restricted | gap: add |
| `me/albums` | not restricted | gap: add |
| `me/shows` | not restricted | gap: add |
| `me/episodes` | not restricted | gap: add |
| `me/audiobooks` | not restricted | gap: add |

Result: 6 gaps to add (`recently-played`, `top`, `albums`, `shows`, `episodes`, `audiobooks`), 5 restricted rows that stay in the ledger as withheld with graceful degradation, 1 partial (`browse/categories`).

Project rule applied: nothing is skipped or deleted (full external-API coverage). A restricted row ships with a "vendor restricted for new apps" degradation, so apps with extended access still work.

Not done: the other Spotify reference endpoints (Albums, Artists, Audiobooks, Chapters, Episodes, Genres, Markets, Search, Shows, Tracks, Users) were not probed one by one. The 12 probes were the first sample, so the Spotify result is partial.
