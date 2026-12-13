# R3b: YouTube Data API v3 (non-live resources), per-method diff

Checked 2026-11-28. Vendor: https://developers.google.com/youtube/v3/docs (fetched this turn). I counted 47 methods in groups by resource. Code: Grep of `YouTubeApiBase}/<resource>` and `HttpMethod` over `Music/YouTubeMusicProvider.cs` (every hit with its line), `Community/YouTubeClipUploadService.cs:42,220`, `Chat/YouTube/YouTubeLiveChatClient.cs:147`, `MediaShare/MediaSourceResolver.cs:129`. The live-streaming resources are in `R3-vendor-youtube-methods.md`.

## Implemented (16 of 47)
| method | where |
|---|---|
| playlists.list, insert, update, delete | `YouTubeMusicProvider.cs:611, 648, 716, 749` |
| playlistItems.list, insert, delete | `:816, 785, 896` |
| subscriptions.list, insert, delete | `:1141, 976, 1020` |
| videos.list | `:450` (and `MediaSourceResolver.cs:129`) |
| videos.rate, videos.getRating | `:1185, 1092` |
| videos.insert | `YouTubeClipUploadService.cs:42,220` (resumable upload) |
| channels.list | `YouTubeLiveChatClient.cs:147` |
| search.list | `YouTubeMusicProvider.cs:45` |

## Gaps (31 of 47)
activities.list; captions.list, insert, update, delete, download; channelBanners.insert; channelSections.list, insert, update, delete; channels.update; commentThreads.list, insert; comments.list, insert, update, delete, setModerationStatus; i18nLanguages.list; i18nRegions.list; members.list; membershipsLevels.list; playlistItems.update; thumbnails.set; videoAbuseReportReasons.list; videoCategories.list; videos.update, delete, reportAbuse; watermarks.set, unset.

## Why this matters for the plan
- Combined with the live set: 7 of 21 live methods plus 16 of 47 Data methods = 23 of 68 YouTube methods implemented (34%). 45 are gaps.
- Highest value gaps for the product: `comments.*` and `commentThreads.*` (community moderation), `members.list` and `membershipsLevels.list` (the YouTube counterpart of subscribers), `videos.update` (title and description of a stream VOD), `thumbnails.set`, `captions.*`. Value ordering is a view; the project rule adds all.
- Every implemented method here lives inside the music provider except 3. A capability catalogue must move the playlist and subscription methods out of the "music" owner into a platform owner, so a script can reach them without the music domain (R7 question).
- Quota: each method has a quota cost on the vendor page (search.list has its own 100-calls-a-day allocation, most reads cost 1; see `R3-vendor-youtube-quota.md`). R6 rate limits need the table. Not recorded here.

## Not done
Quota per method. Argument-level diff of the 16. Which gap methods need the extra `youtube.force-ssl` scope (OAuth scopes in code: not read).
